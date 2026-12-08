using System.Diagnostics;
using System.Net;
using D3skPaste.App.Lifecycle;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Bridge;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;
using D3skPaste.Platform;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Hosting;
using D3skPaste.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace D3skPaste.App;

/// <summary>What one run of the app is built from. A test gives its own port, channel name and services; the app gives the identity's.</summary>
/// <param name="Port">The loopback port of the page server; the session gate and the opened addresses use it.</param>
/// <param name="ChannelName">The local channel's name (also the single-instance lock).</param>
/// <param name="Quit">The one quit path: the tray, the channel, the bridge and the updater all end here.</param>
/// <param name="Pages">The built pages; none means the API answers and every page path is a 404.</param>
/// <param name="Facts">Version, identity and extension folder shown on the General page; the shipped layout when null.</param>
/// <param name="IncludeUpdater">False builds the "not in this build" state even where the updater is compiled in.</param>
/// <param name="Override">Runs last, so a test can replace any seam (clipboard, keychain, opener, settings).</param>
public sealed record CompositionOptions(
    int Port,
    string ChannelName,
    Action Quit,
    PageAssets? Pages = null,
    AppFacts? Facts = null,
    bool IncludeUpdater = Composition.BuildHasUpdater,
    Action<IServiceCollection>? Override = null);

/// <summary>
/// The composition root: every Core and Platform module, the web module through <see cref="PageHost"/>, and the
/// adapters only the app can supply (HTTP, the browser, the lifecycle actions, the updater). Nothing here starts a
/// server or touches the system: services are built when first used.
/// </summary>
public static class Composition
{
    /// <summary>True when this build compiled the updater in (<c>Updater.props</c>); the public build has none.</summary>
    public const bool BuildHasUpdater =
#if D3SK_UPDATER
        true;
#else
        false;
#endif

    /// <summary>Every module the app registers. Each list is kept once, in its own module file.</summary>
    public static IReadOnlyList<IModule> Modules { get; } = [new CoreModule(), new PlatformModule()];

    /// <summary>Builds the page host (not started) with everything registered.</summary>
    public static WebApplication Build(CompositionOptions options) =>
        PageHost.Build(options.Pages, options.Port, builder => Configure(builder, options));

    /// <summary>The updater of this build: the real one when compiled in and asked for, else the "not in this build" state.</summary>
    public static IUpdater CreateUpdater(bool include, AppFacts facts, Action quit)
    {
#if D3SK_UPDATER
        if (include)
        {
            return Updater.UpdaterModule.Create(facts.Identity, facts.Version, quit);
        }
#endif
        _ = (include, quit);
        return new NullUpdater(facts.Version);
    }

    private static void Configure(WebApplicationBuilder builder, CompositionOptions options)
    {
        // The native host redirects this process's stdio and never reads it: nothing may write to it.
        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();
        builder.Services.AddSingleton<IHostLifetime, DetachedLifetime>();

        var services = builder.Services;
        var adapter = new ModuleServices(services);
        foreach (var module in Modules)
        {
            module.Register(adapter);
        }

        var facts = options.Facts ?? ShippedLocations.DefaultFacts();
        services.AddSingleton<IHttp>(_ => new SystemHttp());
        services.AddSingleton<IPageOpener>(_ => new BrowserOpener());
        services.AddSingleton(facts);
        services.AddSingleton(new BridgeStatus(facts.Identity.Name, facts.Version));
        services.AddSingleton<Action<string>>(_ => message => Debug.WriteLine(message));
        services.AddSingleton(_ => new PageSessions(options.Port));
        services.AddSingleton(_ => new PageGate());
        services.AddSingleton(sp => new PageLauncher(
            sp.GetRequiredService<PageSessions>(),
            new GuardedOpener(sp.GetRequiredService<IPageOpener>(), sp.GetRequiredService<PageGate>()),
            options.Port));
        services.AddSingleton(sp => new AppActions(sp.GetRequiredService<PageLauncher>(), options.Quit));
        services.AddSingleton<IBridgeActions>(sp => sp.GetRequiredService<AppActions>());
        services.AddSingleton(_ => CreateUpdater(options.IncludeUpdater, facts, options.Quit));
        options.Override?.Invoke(services);
    }

    private sealed class ModuleServices(IServiceCollection services) : IModuleServices
    {
        public void AddSingleton<TService>(Func<IServiceProvider, TService> factory)
            where TService : class =>
            services.AddSingleton(factory);
    }

    /// <summary>The server's lifetime is the app's: Ctrl+C of a parent shell must not stop the pages under a running tray.</summary>
    private sealed class DetachedLifetime : IHostLifetime
    {
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

/// <summary>Set when the page server could not start: nothing may then open a page, because its port belongs to someone else.</summary>
public sealed class PageGate
{
    public AppError? Unavailable { get; set; }
}

/// <summary>
/// Refuses to open a page while the page server is down. A fresh token goes in the address, and a port held by
/// another program must never receive one just because it is on this machine.
/// </summary>
public sealed class GuardedOpener(IPageOpener inner, PageGate gate) : IPageOpener
{
    public void Open(Uri url)
    {
        if (gate.Unavailable is { } error)
        {
            throw new AppException(error);
        }

        inner.Open(url);
    }
}

/// <summary>Opens the app's own loopback address in the default browser: no shell, no search of PATH, nothing logged.</summary>
public sealed class BrowserOpener : IPageOpener
{
    public void Open(Uri url)
    {
        if (url.Scheme != Uri.UriSchemeHttp || url.Host != IPAddress.Loopback.ToString())
        {
            throw new ArgumentException("Only the app's own loopback address is opened.", nameof(url));
        }

        try
        {
            using var started = Process.Start(OperatingSystem.IsMacOS()
                ? new ProcessStartInfo("/usr/bin/open") { ArgumentList = { url.AbsoluteUri }, UseShellExecute = false }
                : new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            // No detail: the address holds a one-time token.
            throw new AppException(ErrorCode.Internal, "the browser could not be opened");
        }
    }
}

/// <summary>
/// HTTP for Jira over <see cref="HttpClient"/>: no redirect is followed (a 3xx comes back, so the token is never sent
/// along), cookies are off, the answer is read only up to the limit, and a failure carries no header or address.
/// </summary>
public sealed class SystemHttp : IHttp, IDisposable
{
    private readonly HttpClient _client;

    public SystemHttp()
        : this(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            AutomaticDecompression = DecompressionMethods.All,
        })
    {
    }

    public SystemHttp(HttpMessageHandler handler) =>
        _client = new HttpClient(handler, disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };

    public async Task<HttpResponse> SendAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(request.Timeout);
        try
        {
            using var message = new HttpRequestMessage(request.Method, request.Url);
            foreach (var (name, value) in request.Headers)
            {
                message.Headers.TryAddWithoutValidation(name, value);
            }

            using var response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (response.Content.Headers.ContentLength > request.MaxResponseBytes)
            {
                throw new AppException(ErrorCode.ResponseTooLarge);
            }

            var body = await ReadAsync(response.Content, request.MaxResponseBytes, limit.Token).ConfigureAwait(false);
            return new HttpResponse((int)response.StatusCode, HeadersOf(response), body);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new AppException(ErrorCode.ServerUnreachable, $"no answer within {request.Timeout.TotalSeconds:0} seconds");
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            throw new AppException(ErrorCode.ServerUnreachable, UnreachableDetail(e));
        }
    }

    // The cause in fixed words: the exception text can hold the address, so it is never passed on.
    internal static string? UnreachableDetail(Exception e) => (e as HttpRequestException)?.HttpRequestError switch
    {
        HttpRequestError.NameResolutionError => "the server name was not found (DNS); a company server may need the VPN",
        HttpRequestError.ConnectionError => "the connection was refused or dropped",
        HttpRequestError.SecureConnectionError => "the secure connection (TLS) failed; the server certificate may not be trusted",
        HttpRequestError.ProxyTunnelError => "the proxy refused the connection",
        HttpRequestError.InvalidResponse or HttpRequestError.ResponseEnded => "the server closed the connection or answered in a broken way",
        _ => null,
    };

    public void Dispose() => _client.Dispose();

    private static async Task<byte[]> ReadAsync(HttpContent content, long max, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > max)
            {
                throw new AppException(ErrorCode.ResponseTooLarge);
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static Dictionary<string, string> HeadersOf(HttpResponseMessage response)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, values) in response.Headers.Concat(response.Content.Headers))
        {
            headers[name] = string.Join(", ", values);
        }

        return headers;
    }
}

/// <summary>Where the published layout puts the pages and the extension, and what the app tells about them.</summary>
public static class ShippedLocations
{
    /// <summary>The folder with <c>index.html</c>: <c>web/</c> beside the app, else a checkout's <c>dist/web</c> (a source run).</summary>
    public static string? PagesFolder(string baseDirectory, string? checkoutRoot) => FirstWith(
        "index.html",
        Path.Combine(baseDirectory, "web"),
        checkoutRoot is null ? null : Path.Combine(checkoutRoot, "dist", "web"));

    /// <summary>The folder with the extension's <c>manifest.json</c> of this identity's variant, beside the app or in a checkout's <c>dist</c>.</summary>
    public static string? ExtensionFolder(string baseDirectory, Identity identity, string? checkoutRoot) => FirstWith(
        "manifest.json",
        Path.Combine(baseDirectory, "extension"),
        checkoutRoot is null ? null : Path.Combine(checkoutRoot, "dist", "extension", identity.Name));

    /// <summary>macOS keeps the app inside a bundle a browser's file dialog cannot browse: the extension is copied here.</summary>
    public static string MacDataFolder(Identity identity, string home) =>
        Path.Combine(home, "Library", "Application Support", identity.KeychainPrefix, "extension");

    /// <summary>What the General page shows: the version, the identity and the folder to load in the browser.</summary>
    public static AppFacts Facts(Identity identity, string baseDirectory, string? checkoutRoot, bool mac, string home) => new(
        AppFacts.Default.Version,
        identity,
        mac
            ? MacDataFolder(identity, home)
            : ExtensionFolder(baseDirectory, identity, checkoutRoot) ?? Path.Combine(baseDirectory, "extension"));

    public static AppFacts DefaultFacts() => Facts(
        Identity.Current,
        AppContext.BaseDirectory,
        SettingsLocation.FindCheckoutRoot(AppContext.BaseDirectory),
        OperatingSystem.IsMacOS(),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>The pages of this run, or null when none were built (the API still answers).</summary>
    public static PageAssets? DefaultPages()
    {
        var folder = PagesFolder(AppContext.BaseDirectory, SettingsLocation.FindCheckoutRoot(AppContext.BaseDirectory));
        return folder is null ? null : new PageAssets(new PhysicalFileProvider(folder));
    }

    private static string? FirstWith(string file, params string?[] folders) =>
        folders.FirstOrDefault(f => f is not null && File.Exists(Path.Combine(f, file)));
}
