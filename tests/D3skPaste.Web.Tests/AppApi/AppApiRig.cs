using System.Net.Http.Json;
using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace D3skPaste.Web.Tests.AppApi;

internal sealed class FakeAutostart(AutostartState state = AutostartState.Off) : IAutostart
{
    public AutostartState State { get; private set; } = state;

    public bool Fails { get; set; }

    public List<bool> Calls { get; } = [];

    public AutostartState GetState() => State;

    public void SetEnabled(bool enabled)
    {
        Calls.Add(enabled);
        if (Fails)
        {
            throw new AppException(ErrorCode.InvalidSettings);
        }

        State = enabled ? AutostartState.On : AutostartState.Off;
    }
}

internal sealed class FakeUpdater(UpdateState state) : IUpdater
{
    public UpdateState State { get; set; } = state;

    public int Checks { get; private set; }

    public int Installs { get; private set; }

    public event Action<UpdateState>? StateChanged
    {
        add { }
        remove { }
    }

    public Task<UpdateState> CheckAsync(CancellationToken cancellationToken)
    {
        Checks++;
        State = State with { Status = UpdateStatus.UpToDate };
        return Task.FromResult(State);
    }

    public Task InstallAsync(CancellationToken cancellationToken)
    {
        Installs++;
        State = State with { Status = UpdateStatus.Downloading, Progress = 0 };
        return Task.CompletedTask;
    }
}

/// <summary>A host with fake seams and a signed-in caller; <see cref="Anonymous"/> sends nothing of a session.</summary>
internal sealed class AppApiRig : IDisposable
{
    private static readonly string Host = $"127.0.0.1:{Identity.Current.Port}";
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private readonly WebApplication _app;
    private string _cookie = string.Empty;
    private string _secret = string.Empty;

    private AppApiRig(WebApplication app, PageSessions sessions)
    {
        _app = app;
        Sessions = sessions;
        Client = app.GetTestClient();
    }

    public PageSessions Sessions { get; }

    public HttpClient Client { get; }

    public static async Task<AppApiRig> StartAsync(IAutostart autostart, IUpdater updater, AppFacts? facts = null)
    {
        var sessions = new PageSessions(Identity.Current.Port);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        WebModule.AddServices(builder.Services);
        builder.Services.AddSingleton(sessions);
        builder.Services.AddSingleton(autostart);
        builder.Services.AddSingleton(updater);
        if (facts is not null)
        {
            builder.Services.AddSingleton(facts);
        }

        var app = builder.Build();
        WebModule.Configure(app);
        await app.StartAsync(CancellationToken.None);
        var rig = new AppApiRig(app, sessions);
        await rig.SignInAsync();
        return rig;
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, bool signedIn = true)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Host = Host;
        request.Headers.Add("Origin", "http://" + Host);
        if (signedIn)
        {
            request.Headers.Add("Cookie", $"{Identity.Current.SessionCookieName}={_cookie}");
            request.Headers.Add(ApiHeaders.TabSecret, _secret);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        return Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(Options, TestContext.Current.CancellationToken))!;

    public async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken));

    public void Dispose()
    {
        Client.Dispose();
        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private async Task SignInAsync()
    {
        var exchange = new HttpRequestMessage(HttpMethod.Post, "/api/session")
        {
            Content = JsonContent.Create(new SessionExchangeRequest(Sessions.IssueToken())),
        };
        exchange.Headers.Host = Host;
        exchange.Headers.Add("Origin", "http://" + Host);
        using var response = await Client.SendAsync(exchange, TestContext.Current.CancellationToken);
        _cookie = response.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=', 2)[1];
        _secret = (await ReadAsync<SessionExchangeResponse>(response)).TabSecret;
    }
}
