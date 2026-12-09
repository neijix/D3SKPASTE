using System.Text.Json;
using System.Text.Json.Nodes;
using D3skPaste.Contracts;
using D3skPaste.Core.Copy;
using D3skPaste.Core.Formats;
using D3skPaste.Tests.Shared;
using D3skPaste.Web.Endpoints;

namespace D3skPaste.Web.Tests.Preview;

/// <summary>AC3: rendering a kept preview with a draft format over the API, never touching Jira again.</summary>
public class PreviewRenderApiTests
{
    private static readonly JiraServer Main = Samples.Server("main", "https://jira.example.com", isDefault: true);

    private static async Task<(PreviewRig Rig, string Id)> KeepAsync()
    {
        var rig = await PreviewRig.StartAsync(Main);
        rig.Http.Handler = _ => FakeHttp.Json(200,
            "{\"total\":1,\"issues\":[{\"key\":\"ABC-1\",\"fields\":{\"summary\":\"S\",\"issuetype\":{\"name\":\"Bug\"},\"status\":{\"name\":\"Open\",\"statusCategory\":{\"key\":\"new\"}}}}]}");
        var stored = await rig.Copy.PreviewAsync(new CopyRequest("project = ABC", null, null), TestContext.Current.CancellationToken);
        return (rig, stored.Id);
    }

    private static string Path(string id) => $"/api/previews/{id}/render";

    [Fact]
    public async Task A_changed_draft_gives_changed_html_and_the_kind_of_the_kept_source_with_no_Jira_call()
    {
        var (rig, id) = await KeepAsync();
        await using var _ = rig;
        var calls = rig.Http.Requests.Count;

        var (plainStatus, plain) = await rig.CallAsync(HttpMethod.Post, Path(id), new FormatSampleRequest(FormatDefaults.List));
        var (status, body) = await rig.CallAsync(HttpMethod.Post, Path(id), new FormatSampleRequest(FormatDefaults.List with { HeaderColor = "#336699" }));

        Assert.Equal(200, plainStatus);
        Assert.Equal(200, status);
        Assert.Equal("List", body.GetProperty("kind").GetString());
        Assert.DoesNotContain("#336699", plain.GetProperty("result").GetProperty("html").GetString(), StringComparison.Ordinal);
        Assert.Contains("#336699", body.GetProperty("result").GetProperty("html").GetString(), StringComparison.Ordinal);
        Assert.Equal(calls, rig.Http.Requests.Count);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task A_draft_of_the_other_kind_is_accepted_and_the_kind_answered_is_the_sources()
    {
        var (rig, id) = await KeepAsync();
        await using var _ = rig;

        var (status, body) = await rig.CallAsync(HttpMethod.Post, Path(id), new FormatSampleRequest(FormatDefaults.Single));

        Assert.Equal(200, status);
        Assert.Equal("List", body.GetProperty("kind").GetString());
    }

    [Fact]
    public async Task An_unknown_or_expired_id_is_a_404_PreviewNotFound()
    {
        var (rig, id) = await KeepAsync();
        await using var _ = rig;
        var (unknownStatus, unknown) = await rig.CallAsync(HttpMethod.Post, Path("nope"), new FormatSampleRequest(FormatDefaults.List));
        rig.Clock.Advance(D3skPaste.Core.Constants.PreviewMaxAge + TimeSpan.FromSeconds(1));

        var (expiredStatus, expired) = await rig.CallAsync(HttpMethod.Post, Path(id), new FormatSampleRequest(FormatDefaults.List));

        Assert.Equal(404, unknownStatus);
        Assert.Equal("PreviewNotFound", unknown.GetProperty("code").GetString());
        Assert.Equal(404, expiredStatus);
        Assert.Equal("PreviewNotFound", expired.GetProperty("code").GetString());
    }

    [Fact]
    public async Task An_invalid_draft_is_a_400_with_bare_field_errors()
    {
        var (rig, id) = await KeepAsync();
        await using var _ = rig;

        var (status, body) = await rig.CallAsync(HttpMethod.Post, Path(id), new FormatSampleRequest(FormatDefaults.List with { HeaderColor = "#12" }));

        Assert.Equal(400, status);
        var paths = body.GetProperty("fieldErrors").EnumerateArray().Select(e => e.GetProperty("path").GetString()).ToList();
        Assert.Contains("headerColor", paths);
    }

    [Fact]
    public async Task The_route_is_refused_with_401_without_the_session_cookie_and_tab_secret()
    {
        var (rig, id) = await KeepAsync();
        await using var _ = rig;

        var (status, body) = await rig.CallAsync(HttpMethod.Post, Path(id), new FormatSampleRequest(FormatDefaults.List), withSession: false);

        Assert.Equal(401, status);
        Assert.Equal("SessionRequired", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_route_is_refused_with_401_for_a_valid_session_cookie_without_the_tab_secret()
    {
        var (rig, id) = await KeepAsync();
        await using var _ = rig;

        var (status, body) = await rig.CallAsync(HttpMethod.Post, Path(id), new FormatSampleRequest(FormatDefaults.List), withTabSecret: false);

        Assert.Equal(401, status);
        Assert.Equal("SessionRequired", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_route_is_refused_with_401_for_a_valid_session_and_tab_secret_from_a_wrong_Origin()
    {
        var (rig, id) = await KeepAsync();
        await using var _ = rig;

        var (status, body) = await rig.CallAsync(HttpMethod.Post, Path(id), new FormatSampleRequest(FormatDefaults.List), origin: "http://evil.example.com");

        Assert.Equal(401, status);
        Assert.Equal("SessionRequired", body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task The_PreviewItem_schema_has_exactly_id_serverName_and_result()
    {
        var path = System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "web", "openapi.json");
        var document = JsonNode.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))!;

        var properties = document["components"]!["schemas"]!["PreviewItem"]!["properties"]!.AsObject().Select(p => p.Key).Order().ToList();

        Assert.Equal(["id", "result", "serverName"], properties);
    }
}
