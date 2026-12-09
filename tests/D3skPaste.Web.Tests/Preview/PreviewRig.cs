using System.Net.Http.Json;
using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Copy;
using D3skPaste.Core.Jira.Cloud;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Jira.Server;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;
using D3skPaste.Tests.Shared;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace D3skPaste.Web.Tests.Preview;

/// <summary>The web host over a real <see cref="CopyService"/>: fake HTTP for Jira, a fake clipboard, a controllable clock.</summary>
internal sealed class PreviewRig : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly PageSessions _sessions = new(Identity.Current.Port);
    private readonly Dictionary<string, string> _signedIn = new();

    private PreviewRig(IReadOnlyList<JiraServer> servers)
    {
        var settings = new SettingsStore(new SettingsLocation(null));
        settings.Save(new SettingsData(servers, Core.Formats.FormatDefaults.Set));
        var secrets = new InMemorySecretStore();
        foreach (var server in servers)
        {
            secrets.Write(server.Id, "TOKEN-" + server.Id);
        }

        var transport = new JiraTransport(Http, secrets);
        var copy = Copy = new CopyService(
            settings,
            new CloudSearch(transport),
            new ServerSearch(transport),
            new IssueIconService(Http, secrets),
            Clipboard,
            new PreviewStore(Clock));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        WebModule.AddServices(builder.Services);
        builder.Services.AddSingleton(_sessions);
        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton(copy);
        _app = builder.Build();
        WebModule.Configure(_app);
    }

    public CopyService Copy { get; private set; } = null!;

    public FakeHttp Http { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public ManualClock Clock { get; } = new();

    public static async Task<PreviewRig> StartAsync(params JiraServer[] servers)
    {
        var rig = new PreviewRig(servers);
        await rig._app.StartAsync(CancellationToken.None);
        await rig.SignInAsync();
        return rig;
    }

    /// <summary>
    /// Calls the API; <paramref name="withSession"/> false sends neither cookie nor tab secret, <paramref name="withTabSecret"/>
    /// false drops only the secret, <paramref name="origin"/> replaces the correct <c>Origin</c>.
    /// </summary>
    public async Task<(int Status, JsonElement Body)> CallAsync(
        HttpMethod method, string path, object? body = null, bool withSession = true, bool withTabSecret = true, string? origin = null)
    {
        using var client = _app.GetTestClient();
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, body.GetType()) };
        var authority = $"127.0.0.1:{Identity.Current.Port}";
        request.Headers.Host = authority;
        request.Headers.Add("Origin", origin ?? "http://" + authority);
        if (withSession)
        {
            request.Headers.Add("Cookie", $"{Identity.Current.SessionCookieName}={_signedIn["cookie"]}");
            if (withTabSecret)
            {
                request.Headers.Add(ApiHeaders.TabSecret, _signedIn["tab"]);
            }
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return ((int)response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private async Task SignInAsync()
    {
        using var client = _app.GetTestClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/session")
        {
            Content = JsonContent.Create(new SessionExchangeRequest(_sessions.IssueToken())),
        };
        request.Headers.Host = $"127.0.0.1:{Identity.Current.Port}";
        request.Headers.Add("Origin", "http://" + request.Headers.Host);
        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
        var setCookie = response.Headers.GetValues("Set-Cookie").Single();
        _signedIn["cookie"] = setCookie[(setCookie.IndexOf('=') + 1)..setCookie.IndexOf(';')];
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        _signedIn["tab"] = json.RootElement.GetProperty("tabSecret").GetString()!;
    }
}

internal sealed class ManualClock : TimeProvider
{
    private DateTimeOffset _now = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(TimeSpan by) => _now += by;
}
