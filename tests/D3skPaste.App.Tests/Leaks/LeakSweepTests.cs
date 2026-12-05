using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;
using D3skPaste.Tests.Shared;

namespace D3skPaste.App.Tests.Leaks;

/// <summary>AC6: a marker token stored through the real path never shows in a file, a log, an API or bridge answer, or the clipboard.</summary>
public class LeakSweepTests
{
    private const string Marker = "jt/Zq7+Kp3xW9=leakmarker";
    private const string Email = "user@example.com";
    private const string CloudUrl = "https://acme.atlassian.net";
    private const string ServerUrl = "https://jira.example.com";
    private static readonly MarkerScan Scan = new(Marker);

    [Fact]
    public void The_scan_finds_every_form_of_the_marker_so_a_clean_result_means_something()
    {
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{Marker}"));
        var shifted = Convert.ToBase64String(Encoding.UTF8.GetBytes($"ab:{Marker}"));

        Assert.Contains("plain", Scan.FindIn($"x {Marker} y"));
        Assert.Contains("url-encoded", Scan.FindIn("token=" + Uri.EscapeDataString(Marker)));
        Assert.Contains("form-encoded", Scan.FindIn("token=" + System.Net.WebUtility.UrlEncode(Marker)));
        Assert.NotEmpty(Scan.FindIn("Authorization: Basic " + basic));
        Assert.NotEmpty(Scan.FindIn(shifted));
        Assert.NotEmpty(Scan.FindIn(Convert.ToBase64String(Encoding.UTF8.GetBytes(Marker))));
        Assert.Empty(Scan.FindIn("a clean answer"));
    }

    [Fact]
    public async Task The_token_is_stored_in_the_keychain_fake_only_and_the_server_answers_name_none()
    {
        await using var app = await StartedAsync(FakeJira.Honest);

        var saved = await AddServerAsync(app, "Cloud", ServerKind.Cloud, CloudUrl);
        var list = await app.ApiAsync(HttpMethod.Get, "/api/servers");

        Assert.Equal(201, saved.Status);
        Assert.Contains(app.Secrets.Entries.Values, v => v == Marker);
        Assert.Equal(200, list.Status);
        AssertClean(app);
    }

    [Fact]
    public async Task Every_endpoint_and_the_bridge_answer_without_the_token_while_the_token_goes_to_the_server()
    {
        await using var app = await StartedAsync(FakeJira.Honest);
        await AddServerAsync(app, "Cloud", ServerKind.Cloud, CloudUrl);
        await AddServerAsync(app, "Server", ServerKind.Server, ServerUrl);

        await DriveEveryEndpointAsync(app);

        Assert.Contains(app.Jira.Requests, r => r.Headers.GetValueOrDefault("Authorization", "").Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Email}:{Marker}")), StringComparison.Ordinal));
        Assert.NotEmpty(app.Clipboard.Writes);
        AssertClean(app);
    }

    [Theory]
    [InlineData("token-echo")]
    [InlineData("header-echo")]
    [InlineData("unreachable")]
    [InlineData("refused")]
    [InlineData("garbage")]
    public async Task A_server_that_echoes_the_credentials_or_fails_leaves_no_token_in_any_error_answer_or_log(string mode)
    {
        await using var app = await StartedAsync(request => Hostile(mode, request));
        await AddServerAsync(app, "Cloud", ServerKind.Cloud, CloudUrl);

        var preview = await app.ApiAsync(HttpMethod.Post, "/api/previews", new { input = $"{CloudUrl}/browse/ABC-1" });
        var jql = await app.ApiAsync(HttpMethod.Post, "/api/previews", new { input = "project = ABC AND status = Open" });
        var test = await app.ApiAsync(HttpMethod.Post, "/api/servers/test", TypedServer());
        var bridge = await app.BridgeAsync(new BridgeRequest(1, BridgeActions.Copy, Click()));

        Assert.False(bridge.Ok);
        Assert.All(new[] { preview, jql }, a => Assert.True(a.Status >= 400));
        Assert.Equal(200, test.Status);
        Assert.Empty(app.Clipboard.Writes);
        AssertClean(app);
    }

    private static async Task DriveEveryEndpointAsync(SignedInApp app)
    {
        var servers = (await app.ApiAsync(HttpMethod.Get, "/api/servers")).Json.GetProperty("servers");
        var id = servers[0].GetProperty("id").GetString();
        var made = await app.ApiAsync(HttpMethod.Post, "/api/previews", new { input = $"{CloudUrl}/browse/ABC-1" });
        var previewId = made.Json.GetProperty("id").GetString();
        await app.ApiAsync(HttpMethod.Get, $"/api/previews/{previewId}");
        await app.ApiAsync(HttpMethod.Post, $"/api/previews/{previewId}/copy");
        await app.ApiAsync(HttpMethod.Post, "/api/previews", new { input = $"{ServerUrl}/issues/?jql=project%20%3D%20ABC" });
        await app.ApiAsync(HttpMethod.Post, $"/api/servers/{id}/test");
        await app.ApiAsync(HttpMethod.Post, "/api/servers/test", TypedServer());
        await app.ApiAsync(HttpMethod.Put, $"/api/servers/{id}", new ServerInput(id, "Renamed", ServerKind.Cloud, CloudUrl, Email, false, true, null));
        await app.ApiAsync(HttpMethod.Post, $"/api/servers/{id}/default");
        await app.ApiAsync(HttpMethod.Get, "/api/formats");
        await app.ApiAsync(HttpMethod.Get, "/api/app");
        await app.UnsignedAsync("/api/servers");
        await app.BridgeAsync(new BridgeRequest(1, BridgeActions.Status));
        await app.BridgeAsync(new BridgeRequest(1, BridgeActions.Origins));
        await app.BridgeAsync(new BridgeRequest(1, BridgeActions.Copy, Click()));
        await app.BridgeAsync(new BridgeRequest(1, BridgeActions.OpenPreview, Click()));
    }

    private static void AssertClean(SignedInApp app)
    {
        var surfaces = new List<(string Where, string Text)>();
        surfaces.AddRange(app.Transcript.Select((t, i) => ($"answer {i}", t)));
        surfaces.AddRange(app.Logs.Select((t, i) => ($"log line {i}", t)));
        surfaces.AddRange(app.WrittenFiles().Select((t, i) => ($"settings file {i}", t)));
        surfaces.AddRange(app.Clipboard.Writes.Select((w, i) => ($"clipboard write {i}", w.Html + w.Text)));
        surfaces.AddRange(app.Opener.Opened.Select((u, i) => ($"opened address {i}", u.ToString())));

        var leaks = surfaces.SelectMany(s => Scan.FindIn(s.Text).Select(form => $"{s.Where} ({form})")).ToList();

        Assert.Empty(leaks);
        Assert.NotEmpty(app.Transcript);
    }

    private static async Task<SignedInApp> StartedAsync(Func<HttpRequest, HttpResponse> jira)
    {
        var app = new SignedInApp();
        app.Jira.Handler = jira;
        await app.StartAsync();
        return app;
    }

    private static Task<Answer> AddServerAsync(SignedInApp app, string name, ServerKind kind, string url) =>
        app.ApiAsync(HttpMethod.Post, "/api/servers", new ServerInput(null, name, kind, url, kind == ServerKind.Cloud ? Email : null, false, name == "Cloud", Marker));

    private static ServerInput TypedServer() =>
        new(null, "Typed", ServerKind.Cloud, "https://typed.atlassian.net", Email, false, false, Marker);

    private static BridgeClick Click() =>
        new($"{CloudUrl}/jira", null, $"{CloudUrl}/browse/ABC-1", null, null);

    // A hostile or broken server: it repeats what it was sent (the header, the token) in every error text it can.
    private static HttpResponse Hostile(string mode, HttpRequest request)
    {
        var auth = request.Headers.GetValueOrDefault("Authorization", "");
        var echo = mode == "token-echo" ? Marker : $"{auth} {Marker} {Uri.EscapeDataString(Marker)}";
        return mode switch
        {
            "token-echo" or "header-echo" => FakeHttp.Json(400, "{\"errorMessages\":[\"Bad request " + echo + "\"]}"),
            "unreachable" => throw new AppException(ErrorCode.ServerUnreachable),
            "refused" => FakeHttp.Json(401, "{\"message\":\"" + echo + "\"}"),
            _ => FakeHttp.Json(200, "<html>" + echo + "</html>"),
        };
    }
}
