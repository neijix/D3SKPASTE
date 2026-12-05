using System.Net.Http.Json;
using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Settings;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace D3skPaste.Web.Tests.Formats;

/// <summary>A host with a real settings store (in memory, or in a folder) and a signed-in client.</summary>
internal sealed class FormatsRig : IDisposable
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private readonly WebApplication _app;
    private readonly CallerHandler _caller;

    private FormatsRig(WebApplication app, SettingsStore store, HttpClient client, CallerHandler caller)
    {
        _app = app;
        Store = store;
        Client = client;
        _caller = caller;
    }

    public SettingsStore Store { get; }

    public HttpClient Client { get; }

    public static async Task<FormatsRig> StartAsync(string? folder = null, bool signedIn = true)
    {
        var store = new SettingsStore(new SettingsLocation(folder));
        var sessions = new PageSessions(Identity.Current.Port);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        WebModule.AddServices(builder.Services);
        builder.Services.AddSingleton(sessions);
        builder.Services.AddSingleton(store);
        var app = builder.Build();
        WebModule.Configure(app);
        await app.StartAsync(CancellationToken.None);
        var caller = new CallerHandler(app.GetTestServer().CreateHandler());
        var client = new HttpClient(caller) { BaseAddress = new Uri("http://localhost") };
        var rig = new FormatsRig(app, store, client, caller);
        if (signedIn)
        {
            await rig.SignInAsync(sessions);
        }

        return rig;
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        return Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Options, TestContext.Current.CancellationToken))!;

    public void Dispose()
    {
        Client.Dispose();
        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private async Task SignInAsync(PageSessions sessions)
    {
        var exchange = new HttpRequestMessage(HttpMethod.Post, "/api/session")
        {
            Content = JsonContent.Create(new SessionExchangeRequest(sessions.IssueToken())),
        };
        using var response = await Client.SendAsync(exchange, TestContext.Current.CancellationToken);
        var cookie = response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        var secret = (await ReadAsync<SessionExchangeResponse>(response)).TabSecret;
        _caller.Sign(cookie, secret);
    }

    /// <summary>Adds the loopback Host and Origin to every call, and the session once it exists.</summary>
    private sealed class CallerHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private string? _cookie;
        private string? _secret;

        public void Sign(string cookie, string secret) => (_cookie, _secret) = (cookie, secret);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var host = $"127.0.0.1:{Identity.Current.Port}";
            request.Headers.Host = host;
            request.Headers.Add("Origin", "http://" + host);
            if (_cookie is not null && _secret is not null)
            {
                request.Headers.Add("Cookie", _cookie);
                request.Headers.Add(ApiHeaders.TabSecret, _secret);
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}
