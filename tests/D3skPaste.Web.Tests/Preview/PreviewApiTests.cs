using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Copy;
using D3skPaste.Core.Seams;
using D3skPaste.Tests.Shared;
using D3skPaste.Web.Endpoints;

namespace D3skPaste.Web.Tests.Preview;

/// <summary>AC1 and AC10: the Preview page API: typed errors as problems, one stored result for read and copy.</summary>
public class PreviewApiTests
{
    private const string Base = "https://jira.example.com";

    private static readonly JiraServer Main = Samples.Server("main", Base, isDefault: true);

    public static TheoryData<string, string> Routes => new()
    {
        { "POST", "/api/previews" },
        { "GET", "/api/previews/abc" },
        { "POST", "/api/previews/abc/copy" },
    };

    private static HttpResponse Found(params string[] keys) =>
        FakeHttp.Json(200, "{\"total\":" + keys.Length + ",\"issues\":[" + string.Join(',', keys.Select(k =>
            "{\"key\":\"" + k + "\",\"fields\":{\"summary\":\"Summary " + k + "\",\"issuetype\":{\"name\":\"Bug\"},\"status\":{\"name\":\"Open\",\"statusCategory\":{\"key\":\"new\"}}}}")) + "]}");

    private static async Task<PreviewRig> RigAsync(HttpResponse? answer = null)
    {
        var rig = await PreviewRig.StartAsync(Main);
        rig.Http.Handler = _ => answer ?? Found("ABC-1", "ABC-2");
        return rig;
    }

    private static object Input(string text) => new PreviewRequest(text);

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task Every_route_is_refused_without_a_session_and_resolves_and_writes_nothing(string method, string path)
    {
        await using var rig = await RigAsync();

        var (status, _) = await rig.CallAsync(new HttpMethod(method), path, method == "POST" && path.EndsWith("s", StringComparison.Ordinal) ? Input("project = ABC") : null, withSession: false);

        Assert.Equal(401, status);
        Assert.Empty(rig.Http.Requests);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task A_pasted_query_is_stored_and_answered_with_the_server_name_and_the_rendered_result()
    {
        await using var rig = await RigAsync();

        var (status, body) = await rig.CallAsync(HttpMethod.Post, "/api/previews", Input("project = ABC"));

        Assert.Equal(201, status);
        Assert.False(string.IsNullOrEmpty(body.GetProperty("id").GetString()));
        Assert.Equal(Main.Name, body.GetProperty("serverName").GetString());
        Assert.Equal(2, body.GetProperty("result").GetProperty("shown").GetInt32());
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task A_preview_stored_directly_answers_with_the_server_its_page_url_routed_to_and_a_table_with_none()
    {
        var other = Samples.Cloud("cloud", "https://acme.atlassian.net");
        await using var rig = await PreviewRig.StartAsync(Main, other);
        rig.Http.Handler = _ => Found("ABC-1");
        var page = other.BaseUrl + "/browse/ABC-1";
        var routed = await rig.Copy.PreviewAsync(new CopyRequest("project = ABC", null, page), TestContext.Current.CancellationToken);
        var table = await rig.Copy.PreviewAsync(new CopyRequest(null, Samples.Table(), null), TestContext.Current.CancellationToken);

        var (_, named) = await rig.CallAsync(HttpMethod.Get, $"/api/previews/{routed.Id}");
        var (_, unnamed) = await rig.CallAsync(HttpMethod.Get, $"/api/previews/{table.Id}");

        Assert.Equal(other.Name, named.GetProperty("serverName").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, unnamed.GetProperty("serverName").ValueKind);
    }

    [Fact]
    public async Task A_stored_preview_read_and_copied_is_the_same_result_and_Copy_writes_it()
    {
        await using var rig = await RigAsync();
        var (_, created) = await rig.CallAsync(HttpMethod.Post, "/api/previews", Input("project = ABC"));
        var id = created.GetProperty("id").GetString()!;
        var requestsAfterPreview = rig.Http.Requests.Count;

        var (readStatus, read) = await rig.CallAsync(HttpMethod.Get, $"/api/previews/{id}");
        var (copyStatus, copied) = await rig.CallAsync(HttpMethod.Post, $"/api/previews/{id}/copy");

        Assert.Equal(200, readStatus);
        Assert.Equal(created.GetRawText(), read.GetRawText());
        Assert.Equal(200, copyStatus);
        Assert.Equal(2, copied.GetProperty("shown").GetInt32());
        var written = Assert.Single(rig.Clipboard.Writes);
        Assert.Equal(created.GetProperty("result").GetProperty("html").GetString(), written.Html);
        Assert.Equal(created.GetProperty("result").GetProperty("text").GetString(), written.Text);
        Assert.Equal(requestsAfterPreview, rig.Http.Requests.Count);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task An_unknown_id_is_a_404_PreviewNotFound_and_writes_nothing(string method)
    {
        await using var rig = await RigAsync();

        var (status, body) = await rig.CallAsync(new HttpMethod(method), method == "GET" ? "/api/previews/nope" : "/api/previews/nope/copy");

        Assert.Equal(404, status);
        Assert.Equal("PreviewNotFound", body.GetProperty("code").GetString());
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task An_expired_id_is_a_404_for_read_and_copy()
    {
        await using var rig = await RigAsync();
        var (_, created) = await rig.CallAsync(HttpMethod.Post, "/api/previews", Input("project = ABC"));
        var id = created.GetProperty("id").GetString()!;
        rig.Clock.Advance(Constants.PreviewMaxAge + TimeSpan.FromSeconds(1));

        var (readStatus, read) = await rig.CallAsync(HttpMethod.Get, $"/api/previews/{id}");
        var (copyStatus, _) = await rig.CallAsync(HttpMethod.Post, $"/api/previews/{id}/copy");

        Assert.Equal(404, readStatus);
        Assert.Equal("PreviewNotFound", read.GetProperty("code").GetString());
        Assert.Equal(404, copyStatus);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Theory]
    [InlineData("not a jira thing", 400, "InvalidInput", false)]
    [InlineData("https://other.example.net/browse/ABC-1", 404, "UnknownServer", true)]
    public async Task Routing_errors_carry_their_status_code_and_a_settings_link_only_where_it_helps(string input, int status, string code, bool linked)
    {
        await using var rig = await RigAsync();

        var (got, body) = await rig.CallAsync(HttpMethod.Post, "/api/previews", Input(input));

        Assert.Equal(status, got);
        Assert.Equal(code, body.GetProperty("code").GetString());
        Assert.Equal(linked ? "/servers" : null, body.TryGetProperty("settingsLink", out var link) ? link.GetString() : null);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Theory]
    [InlineData(401, "TokenRefused", 502, "/servers")]
    [InlineData(400, "InvalidJql", 400, null)]
    public async Task Jira_errors_carry_their_status_code_and_a_settings_link_only_where_it_helps(int jira, string code, int status, string? linkTo)
    {
        await using var rig = await RigAsync(FakeHttp.Json(jira, "{\"errorMessages\":[\"The query is wrong\"]}"));

        var (got, body) = await rig.CallAsync(HttpMethod.Post, "/api/previews", Input("project = ABC"));

        Assert.Equal(status, got);
        Assert.Equal(code, body.GetProperty("code").GetString());
        Assert.Equal(linkTo, body.TryGetProperty("settingsLink", out var link) ? link.GetString() : null);
        Assert.DoesNotContain("TOKEN-main", body.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_issue_key_nobody_can_see_is_a_404_NotFound()
    {
        await using var rig = await RigAsync(Found());

        var (status, body) = await rig.CallAsync(HttpMethod.Post, "/api/previews", Input("ABC-9"));

        Assert.Equal(404, status);
        Assert.Equal("NotFound", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_busy_clipboard_is_a_503_ClipboardUnavailable_and_the_preview_stays()
    {
        await using var rig = await RigAsync();
        var (_, created) = await rig.CallAsync(HttpMethod.Post, "/api/previews", Input("project = ABC"));
        var id = created.GetProperty("id").GetString()!;
        rig.Clipboard.Failure = new AppException(ErrorCode.ClipboardUnavailable);

        var (status, body) = await rig.CallAsync(HttpMethod.Post, $"/api/previews/{id}/copy");
        var (readStatus, _) = await rig.CallAsync(HttpMethod.Get, $"/api/previews/{id}");

        Assert.Equal(503, status);
        Assert.Equal("ClipboardUnavailable", body.GetProperty("code").GetString());
        Assert.False(body.TryGetProperty("settingsLink", out var link) && link.ValueKind == System.Text.Json.JsonValueKind.String);
        Assert.Equal(200, readStatus);
    }
}
