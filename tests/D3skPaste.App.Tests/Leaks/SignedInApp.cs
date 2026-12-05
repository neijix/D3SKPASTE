using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using D3skPaste.App.Lifecycle;
using D3skPaste.App.Tests.Composition;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;
using D3skPaste.Platform.Ipc;
using D3skPaste.Tests.Shared;
using D3skPaste.Web.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace D3skPaste.App.Tests.Leaks;

/// <summary>One answer of the app, kept whole so a sweep can scan its status, headers and body.</summary>
internal sealed record Answer(int Status, string Headers, string Body)
{
    public string Text => Headers + "\n" + Body;

    public JsonElement Json => JsonDocument.Parse(Body).RootElement;
}

/// <summary>
/// The composed app on a free port with a scripted Jira, a fake keychain and clipboard, a throwaway settings
/// folder and a capture of every log line, signed in like the page: one-time token, session cookie, tab secret.
/// </summary>
internal sealed class SignedInApp : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private readonly CompositionRig _rig = new();
    private readonly HttpClient _client;
    private readonly string _settingsFolder = Path.Combine(Path.GetTempPath(), "d3skpaste-sweep-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _transcript = [];
    private AppRuntime? _runtime;
    private string _cookie = string.Empty;
    private string _secret = string.Empty;

    public SignedInApp() =>
        _client = new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{_rig.Port}"),
        };

    public FakeHttp Jira { get; } = new();

    public InMemorySecretStore Secrets { get; } = new();

    public List<string> Logs { get; } = [];

    public FakeClipboard Clipboard => _rig.Clipboard;

    public FakePageOpener Opener => _rig.Opener;

    public string SettingsFolder => _settingsFolder;

    public IServiceProvider Services => _runtime!.Host.Services;

    /// <summary>Everything the app answered so far (API and bridge), one entry per answer.</summary>
    public IReadOnlyList<string> Transcript => _transcript;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async Task StartAsync()
    {
        var baseOptions = _rig.Options;
        var options = baseOptions with { Override = services => Replace(services, baseOptions.Override) };
        _runtime = await AppRuntime.StartAsync(options, Ct) ?? throw new InvalidOperationException("The app did not start.");
        await SignInAsync();
    }

    public async Task<Answer> ApiAsync(HttpMethod method, string path, object? body = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: Web) };
        request.Headers.Add("Cookie", $"{Identity.Current.SessionCookieName}={_cookie}");
        request.Headers.Add(ApiHeaders.TabSecret, _secret);
        return await Keep(request);
    }

    public async Task<BridgeResponse> BridgeAsync(BridgeRequest request)
    {
        var bytes = await LocalChannelClient.SendAsync(_rig.Channel, JsonSerializer.SerializeToUtf8Bytes(request, Web), ct: Ct);
        _transcript.Add(Encoding.UTF8.GetString(bytes));
        return JsonSerializer.Deserialize<BridgeResponse>(bytes, Web)!;
    }

    /// <summary>The same call without a session: what a stranger on this machine would get.</summary>
    public Task<Answer> UnsignedAsync(string path) => Keep(new HttpRequestMessage(HttpMethod.Get, path));

    /// <summary>The text of every file the app wrote under the settings folder.</summary>
    public IEnumerable<string> WrittenFiles() =>
        Directory.Exists(_settingsFolder)
            ? Directory.EnumerateFiles(_settingsFolder, "*", SearchOption.AllDirectories).Select(File.ReadAllText)
            : [];

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        if (_runtime is not null)
        {
            await _runtime.DisposeAsync();
        }

        await _rig.DisposeAsync();
        if (Directory.Exists(_settingsFolder))
        {
            Directory.Delete(_settingsFolder, recursive: true);
        }
    }

    private void Replace(IServiceCollection services, Action<IServiceCollection>? fakes)
    {
        fakes?.Invoke(services);
        services.AddSingleton<IHttp>(Jira);
        services.AddSingleton<ISecretStore>(Secrets);
        services.AddSingleton(new SettingsStore(new SettingsLocation(_settingsFolder)));
        services.AddSingleton<Action<string>>(Logs.Add);
        services.AddSingleton<ILoggerProvider>(new CapturedLogs(Logs));
        services.Configure<LoggerFilterOptions>(o => o.MinLevel = LogLevel.Trace);
    }

    private async Task SignInAsync()
    {
        _runtime!.Host.Services.GetRequiredService<AppActions>().OpenPreview();
        var token = _rig.Opener.Opened[^1].Fragment["#token=".Length..];
        var exchange = new HttpRequestMessage(HttpMethod.Post, "/api/session") { Content = JsonContent.Create(new { token }) };
        exchange.Headers.Add("Origin", $"http://127.0.0.1:{_rig.Port}");
        using var response = await _client.SendAsync(exchange, Ct);
        response.EnsureSuccessStatusCode();
        var cookie = response.Headers.GetValues("Set-Cookie").Single();
        _cookie = cookie.Split('=', 2)[1].Split(';')[0];
        _secret = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.GetProperty("tabSecret").GetString()!;
    }

    private async Task<Answer> Keep(HttpRequestMessage request)
    {
        request.Headers.TryAddWithoutValidation("Origin", $"http://127.0.0.1:{_rig.Port}");
        using var response = await _client.SendAsync(request, Ct);
        var headers = string.Join("\n", response.Headers.Concat(response.Content.Headers).Select(h => $"{h.Key}: {string.Join(',', h.Value)}"));
        var answer = new Answer((int)response.StatusCode, headers, await response.Content.ReadAsStringAsync(Ct));
        _transcript.Add(answer.Text);
        return answer;
    }
}

/// <summary>Collects every line the host's logging would write, at every level.</summary>
internal sealed class CapturedLogs(List<string> lines) : ILoggerProvider, ILogger
{
    public ILogger CreateLogger(string categoryName) => this;

    public void Dispose()
    {
    }

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        lines.Add($"{logLevel}: {formatter(state, exception)} {exception}");
}
