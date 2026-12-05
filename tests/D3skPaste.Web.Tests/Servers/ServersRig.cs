using System.Net.Http.Json;
using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Servers;
using D3skPaste.Core.Settings;
using D3skPaste.Tests.Shared;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace D3skPaste.Web.Tests.Servers;

/// <summary>The web host over a real <see cref="ServersService"/> with an in-memory keychain and a recording fake HTTP.</summary>
internal sealed class ServersRig : IAsyncDisposable
{
    private static readonly string Host = $"127.0.0.1:{Identity.Current.Port}";

    private readonly WebApplication _app;
    private HttpClient _client = null!;
    private string _cookie = string.Empty;
    private string _tab = string.Empty;

    private ServersRig()
    {
        var settings = new SettingsStore(new SettingsLocation(null));
        var sessions = new PageSessions(Identity.Current.Port);
        Sessions = sessions;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        WebModule.AddServices(builder.Services);
        builder.Services.AddSingleton(sessions);
        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton<ISecretStore>(Secrets);
        builder.Services.AddSingleton<IHttp>(Http);
        builder.Services.AddSingleton(new ServersService(settings, Secrets));
        _app = builder.Build();
        WebModule.Configure(_app);
    }

    /// <summary>Every response body seen so far, to prove none holds a token.</summary>
    public List<string> Bodies { get; } = [];

    public InMemorySecretStore Secrets { get; } = new();

    public FakeHttp Http { get; } = new();

    private PageSessions Sessions { get; }

    public static async Task<ServersRig> StartAsync()
    {
        var rig = new ServersRig();
        await rig._app.StartAsync(CancellationToken.None);
        rig._client = rig._app.GetTestClient();
        using var exchange = await rig.SendAsync(HttpMethod.Post, "/api/session", new SessionExchangeRequest(rig.Sessions.IssueToken()), signedIn: false);
        rig._cookie = exchange.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=', 2)[1];
        rig._tab = JsonDocument.Parse(rig.Bodies[^1]).RootElement.GetProperty("tabSecret").GetString()!;
        rig.Bodies.Clear();
        return rig;
    }

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, bool signedIn = true)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Host = Host;
        request.Headers.Add("Origin", "http://" + Host);
        if (signedIn)
        {
            request.Headers.Add("Cookie", $"{Identity.Current.SessionCookieName}={_cookie}");
            request.Headers.Add(ApiHeaders.TabSecret, _tab);
        }

        request.Content = body is null ? null : JsonContent.Create(body, body.GetType());
        var response = await _client.SendAsync(request, TestContext.Current.CancellationToken);
        Bodies.Add(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return response;
    }

    /// <summary>Sends and returns the status with the parsed body.</summary>
    public async Task<(int Status, JsonElement Body)> CallAsync(HttpMethod method, string path, object? body = null)
    {
        using var response = await SendAsync(method, path, body);
        var text = Bodies[^1];
        return ((int)response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }
}
