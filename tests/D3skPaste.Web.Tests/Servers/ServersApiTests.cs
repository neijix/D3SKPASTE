using D3skPaste.Contracts;
using D3skPaste.Core.Seams;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Web.Tests.Servers;

/// <summary>AC6 and AC7: the Servers page API. No token in any answer, a saved token only for its own address.</summary>
public class ServersApiTests
{
    private const string Token = "tok-secret-1";
    private const string Url = "https://jira.example.com";

    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "/api/servers" },
        { "POST", "/api/servers" },
        { "PUT", "/api/servers/abc" },
        { "DELETE", "/api/servers/abc" },
        { "POST", "/api/servers/abc/default" },
        { "POST", "/api/servers/abc/test" },
        { "POST", "/api/servers/test" },
    };

    private static ServerInput Input(string? id = null, string url = Url, string? token = Token, string name = "Main", bool isDefault = false) =>
        new(id, name, ServerKind.Server, url, null, false, isDefault, token);

    private static void Me(ServersRig rig) =>
        rig.Http.Handler = _ => FakeHttp.Json(200, """{"displayName":"Ada Example"}""");

    private static async Task<string> AddAsync(ServersRig rig, ServerInput input)
    {
        var (status, body) = await rig.CallAsync(HttpMethod.Post, "/api/servers", input);
        Assert.Equal(201, status);
        return body.GetProperty("id").GetString()!;
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Every_route_is_refused_without_a_session_and_changes_nothing(string method, string path)
    {
        await using var rig = await ServersRig.StartAsync();

        using var response = await rig.SendAsync(new HttpMethod(method), path, method is "GET" or "DELETE" ? null : Input(), signedIn: false);

        Assert.Equal(401, (int)response.StatusCode);
        Assert.Empty(rig.Http.Requests);
        Assert.Empty(rig.Secrets.Entries);
    }

    [Fact]
    public async Task Add_edit_default_and_remove_work_and_no_answer_holds_a_token()
    {
        await using var rig = await ServersRig.StartAsync();
        var first = await AddAsync(rig, Input());
        var second = await AddAsync(rig, Input(url: "https://other.example.com", token: "tok-secret-2", name: "Other"));

        var (_, listed) = await rig.CallAsync(HttpMethod.Get, "/api/servers");
        Assert.Equal(2, listed.GetProperty("servers").GetArrayLength());
        Assert.True(listed.GetProperty("servers")[0].GetProperty("isDefault").GetBoolean());

        var (editStatus, edited) = await rig.CallAsync(HttpMethod.Put, "/api/servers/" + second, Input(second, "https://other.example.com", null, "Renamed"));
        Assert.Equal((200, "Renamed"), (editStatus, edited.GetProperty("name").GetString()));
        Assert.Equal("tok-secret-2", rig.Secrets.Read(second));

        Assert.Equal(204, (await rig.CallAsync(HttpMethod.Post, $"/api/servers/{second}/default")).Status);
        Assert.Equal(204, (await rig.CallAsync(HttpMethod.Delete, "/api/servers/" + first)).Status);
        Assert.Null(rig.Secrets.Read(first));
        var (_, after) = await rig.CallAsync(HttpMethod.Get, "/api/servers");
        Assert.Equal(second, after.GetProperty("servers").EnumerateArray().Single().GetProperty("id").GetString());

        Assert.All(rig.Bodies, body => Assert.DoesNotContain("tok-secret", body, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_bad_form_names_each_field_with_the_path_the_form_uses()
    {
        await using var rig = await ServersRig.StartAsync();
        var bad = new ServerInput(null, " ", ServerKind.Cloud, "not a url", null, false, false, null);

        var (status, body) = await rig.CallAsync(HttpMethod.Post, "/api/servers", bad);

        Assert.Equal(400, status);
        var paths = body.GetProperty("fieldErrors").EnumerateArray().Select(e => e.GetProperty("path").GetString()!).Order().ToArray();
        Assert.Equal(["baseUrl", "email", "name", "token"], paths);
        Assert.Empty(rig.Secrets.Entries);
    }

    [Fact]
    public async Task A_duplicate_address_is_409_and_an_unknown_id_is_404()
    {
        await using var rig = await ServersRig.StartAsync();
        await AddAsync(rig, Input());

        Assert.Equal(409, (await rig.CallAsync(HttpMethod.Post, "/api/servers", Input(url: Url + "/", name: "Twin"))).Status);
        Assert.Equal(404, (await rig.CallAsync(HttpMethod.Put, "/api/servers/nope", Input("nope"))).Status);
        Assert.Equal(404, (await rig.CallAsync(HttpMethod.Delete, "/api/servers/nope")).Status);
        Assert.Equal(404, (await rig.CallAsync(HttpMethod.Post, "/api/servers/nope/default")).Status);
        Assert.Equal(404, (await rig.CallAsync(HttpMethod.Post, "/api/servers/nope/test")).Status);
    }

    [Fact]
    public async Task Testing_a_typed_token_uses_it_once_and_never_writes_the_keychain()
    {
        await using var rig = await ServersRig.StartAsync();
        Me(rig);

        var (status, body) = await rig.CallAsync(HttpMethod.Post, "/api/servers/test", Input());

        Assert.Equal(200, status);
        Assert.True(body.GetProperty("succeeded").GetBoolean());
        Assert.Equal("Ada Example", body.GetProperty("account").GetString());
        Assert.Equal("Bearer " + Token, rig.Http.Requests.Single().Headers["Authorization"]);
        Assert.Empty(rig.Secrets.Entries);
    }

    [Fact]
    public async Task A_refused_token_is_a_failed_result_not_an_error_status_and_leaks_nothing()
    {
        await using var rig = await ServersRig.StartAsync();
        rig.Http.Handler = _ => FakeHttp.Json(401, "{}");

        var (status, body) = await rig.CallAsync(HttpMethod.Post, "/api/servers/test", Input());

        Assert.Equal(200, status);
        Assert.False(body.GetProperty("succeeded").GetBoolean());
        Assert.Equal("TokenRefused", body.GetProperty("error").GetProperty("code").GetString());
        Assert.DoesNotContain(Token, rig.Bodies[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Testing_a_saved_server_uses_its_saved_token_at_its_own_address()
    {
        await using var rig = await ServersRig.StartAsync();
        Me(rig);
        var id = await AddAsync(rig, Input());

        var (status, body) = await rig.CallAsync(HttpMethod.Post, $"/api/servers/{id}/test");

        Assert.Equal(200, status);
        Assert.True(body.GetProperty("succeeded").GetBoolean());
        var sent = rig.Http.Requests.Single();
        Assert.Equal(("jira.example.com", "Bearer " + Token), (sent.Url.Host, sent.Headers["Authorization"]));
    }

    [Fact]
    public async Task A_saved_token_is_never_sent_to_another_address()
    {
        await using var rig = await ServersRig.StartAsync();
        Me(rig);
        var id = await AddAsync(rig, Input());
        rig.Http.Requests.Clear();

        var (status, body) = await rig.CallAsync(HttpMethod.Post, "/api/servers/test", Input(id, "https://evil.example.net", null));

        Assert.Equal(400, status);
        Assert.Equal("token", body.GetProperty("fieldErrors")[0].GetProperty("path").GetString());
        Assert.Empty(rig.Http.Requests);
        var (editStatus, _) = await rig.CallAsync(HttpMethod.Put, "/api/servers/" + id, Input(id, "https://evil.example.net", null));
        Assert.Equal(400, editStatus);
        Assert.Equal(Token, rig.Secrets.Read(id));

        var (sameStatus, _) = await rig.CallAsync(HttpMethod.Post, "/api/servers/test", Input(id, Url + "/", null));
        Assert.Equal(200, sameStatus);
        Assert.Equal(Url, rig.Http.Requests.Single().Url.GetLeftPart(UriPartial.Authority));
        Assert.All(rig.Http.Requests, r => Assert.Equal("Bearer " + Token, r.Headers["Authorization"]));
    }

    [Fact]
    public async Task A_test_without_any_token_asks_for_it_and_sends_nothing()
    {
        await using var rig = await ServersRig.StartAsync();

        var (status, body) = await rig.CallAsync(HttpMethod.Post, "/api/servers/test", Input(token: null));

        Assert.Equal(400, status);
        Assert.Equal("token", body.GetProperty("fieldErrors")[0].GetProperty("path").GetString());
        Assert.Empty(rig.Http.Requests);
    }
}
