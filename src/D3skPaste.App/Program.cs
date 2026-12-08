using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using D3skPaste.App.Lifecycle;
using D3skPaste.App.Tray;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Bridge;
using D3skPaste.Core.Seams;
using D3skPaste.Platform.HostRegistration;
using D3skPaste.Platform.Ipc;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace D3skPaste.App;

/// <summary>
/// The entry point. <c>--quit</c> asks the running app to quit and exits with <see cref="QuitExitCode"/>; any other start
/// is the tray app: one instance per user and identity (a second start asks the first to open the preview and leaves).
/// </summary>
public static class Program
{
    public const string QuitArgument = "--quit";
    /// <summary>The native host starts the app with this: a second instance then leaves quietly, it never opens a page.</summary>
    public const string FromHostArgument = "--from-host";

    [STAThread]
    public static int Main(string[] args)
    {
        // The native host starts this process with redirected stdio it never reads: a full pipe would block the app.
        Console.SetOut(TextWriter.Null);
        Console.SetError(TextWriter.Null);

        var channel = LocalChannelServer.DefaultName;
        if (args.Contains(QuitArgument, StringComparer.Ordinal))
        {
            return QuitExitCode(LifecycleChannel.QuitAsync(channel).GetAwaiter().GetResult());
        }

        return RunTray(args, channel);
    }

    /// <summary>0 when the running app quit, 1 when none was running, 2 when it or the channel refused.</summary>
    public static int QuitExitCode(QuitResult result) => result switch
    {
        QuitResult.Quit => 0,
        QuitResult.NotRunning => 1,
        _ => 2,
    };

    public static AppBuilder BuildAvaloniaApp(ShutdownSignal shutdown) =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .UseTrayOnly()
            .AfterSetup(builder =>
            {
                SetTrayIcon(builder.Instance);
                shutdown.Attach(() => Dispatcher.UIThread.Post(() =>
                    (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown()));
            });

    private static int RunTray(string[] args, string channel)
    {
        var shutdown = new ShutdownSignal();
        var options = new CompositionOptions(Identity.Current.Port, channel, shutdown.Request, ShippedLocations.DefaultPages());
        var fromHost = args.Contains(FromHostArgument, StringComparer.Ordinal);
        var runtime = AppRuntime.StartAsync(options, fromHost: fromHost).GetAwaiter().GetResult();
        if (runtime is null)
        {
            return 0;
        }

        try
        {
            var services = runtime.Host.Services;
            var tray = new TrayViewModel(
                services.GetRequiredService<AppActions>(),
                services.GetRequiredService<IAutostart>(),
                services.GetRequiredService<AppFacts>().Version);
            var problems = StartupTasks.RunAll(services, runtime.PageServerError);
            tray.ShowProblem(problems.FirstOrDefault());
            App.Tray = tray;
            StartupTasks.QuietUpdateCheck(services);
            BuildAvaloniaApp(shutdown).StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        }
        finally
        {
            runtime.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        return 0;
    }

    private static void SetTrayIcon(Application? app)
    {
        var icons = app is null ? null : TrayIcon.GetIcons(app);
        if (icons is { Count: > 0 })
        {
            icons[0].Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://D3skPaste/Assets/tray.png")));
        }
    }
}

/// <summary>What the tray and the bridge ask of the running app; both reach the one quit path.</summary>
public sealed class AppActions(PageLauncher launcher, Action quit) : ITrayActions, IBridgeActions
{
    public void OpenPreview() => launcher.OpenPreview();

    public void OpenPreview(string? previewId) => launcher.OpenPreview(previewId);

    public void OpenSettings() => launcher.OpenSettings();

    public void Quit() => quit();
}

/// <summary>
/// The one quit path. A request before the UI loop exists is kept and runs when the loop attaches; repeats do nothing.
/// </summary>
public sealed class ShutdownSignal
{
    private readonly object _gate = new();
    private Action? _shutdown;
    private bool _requested;

    public bool Requested
    {
        get
        {
            lock (_gate)
            {
                return _requested;
            }
        }
    }

    public void Request()
    {
        Action? run;
        lock (_gate)
        {
            if (_requested)
            {
                return;
            }

            _requested = true;
            run = _shutdown;
        }

        run?.Invoke();
    }

    public void Attach(Action shutdown)
    {
        bool runNow;
        lock (_gate)
        {
            _shutdown = shutdown;
            runNow = _requested;
        }

        if (runNow)
        {
            shutdown();
        }
    }
}

/// <summary>A running app: the instance lock (the channel), the page server and what a failed start left unsaid.</summary>
public sealed class AppRuntime : IAsyncDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly AppInstance _instance;

    private AppRuntime(WebApplication host, AppInstance instance, AppError? pageServerError)
    {
        Host = host;
        _instance = instance;
        PageServerError = pageServerError;
    }

    public WebApplication Host { get; }

    /// <summary>The typed <c>PortInUse</c> error when the pages could not start: the app runs on, no page is ever opened.</summary>
    public AppError? PageServerError { get; }

    /// <summary>
    /// Takes the instance lock, then starts the page server. Null: another instance of this user holds the lock and
    /// was asked to open the preview, unless <paramref name="fromHost"/>: the native host started this process, so it
    /// leaves without asking anything of the first.
    /// </summary>
    public static async Task<AppRuntime?> StartAsync(
        CompositionOptions options, CancellationToken cancellationToken = default, bool fromHost = false)
    {
        var host = Composition.Build(options);
        var services = host.Services;
        var handler = LifecycleChannel.Handler(
            services.GetRequiredService<PageLauncher>(),
            options.Quit,
            (request, ct) => Guarded(services.GetRequiredService<BridgeHandler>().HandleAsync, request, ct));
        var instance = await AppInstance.TryStartAsync(options.ChannelName, handler, host, askFirst: !fromHost).ConfigureAwait(false);
        if (instance is null)
        {
            await host.DisposeAsync().ConfigureAwait(false);
            return null;
        }

        AppError? problem = null;
        try
        {
            await PageHost.StartAsync(host, cancellationToken).ConfigureAwait(false);
        }
        catch (AppException e) when (e.Error.Code is ErrorCode.PortInUse)
        {
            problem = e.Error;
            services.GetRequiredService<PageGate>().Unavailable = e.Error;
        }
        catch
        {
            await instance.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        return new AppRuntime(host, instance, problem);
    }

    /// <summary>Releases the channel, then the page server and its port.</summary>
    public ValueTask DisposeAsync() => _instance.DisposeAsync();

    private static async Task<byte[]> Guarded(Func<byte[], CancellationToken, Task<byte[]>> inner, byte[] request, CancellationToken ct)
    {
        try
        {
            return await inner(request, ct).ConfigureAwait(false);
        }
        catch (AppException e)
        {
            return JsonSerializer.SerializeToUtf8Bytes(new BridgeResponse(BridgeProtocol.Version, false, e.Error), Json);
        }
    }
}

/// <summary>What the first instance does once at start; every step can fail without stopping the app.</summary>
public static class StartupTasks
{
    /// <summary>
    /// Windows: only a source run registers the native host; the installed copy never does, because the setup owns
    /// those keys. macOS: every copy registers, per user. False when nothing was called.
    /// </summary>
    public static bool RegisterHost(Identity identity, bool windows, IHostRegistration registration, string hostExePath)
    {
        if ((windows && identity.IsInstalled) || !File.Exists(hostExePath))
        {
            return false;
        }

        registration.Register(hostExePath);
        return true;
    }

    /// <summary>A start entry that points at another place (the app moved) is written again; off and on are left alone.</summary>
    public static bool RepairAutostart(IAutostart autostart)
    {
        if (autostart.GetState() != AutostartState.Stale)
        {
            return false;
        }

        autostart.SetEnabled(true);
        return true;
    }

    /// <summary>Makes <paramref name="target"/> a copy of <paramref name="source"/>: new and changed files written, others removed.</summary>
    public static void MirrorFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            var destination = Path.Combine(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if (!File.Exists(destination) || !File.ReadAllBytes(destination).AsSpan().SequenceEqual(File.ReadAllBytes(file)))
            {
                File.Copy(file, destination, overwrite: true);
            }
        }

        foreach (var file in Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories))
        {
            if (!File.Exists(Path.Combine(source, Path.GetRelativePath(target, file))))
            {
                File.Delete(file);
            }
        }
    }

    /// <summary>Runs the start steps and returns what the user should be told (a taken port first).</summary>
    public static IReadOnlyList<AppError> RunAll(IServiceProvider services, AppError? pageServerError)
    {
        var problems = new List<AppError>();
        if (pageServerError is not null)
        {
            problems.Add(pageServerError);
        }

        Step(problems, () => RepairAutostart(services.GetRequiredService<IAutostart>()));
        Step(problems, () => RegisterHostBesideApp(services));
        Step(problems, () => CopyExtensionOnMac(services));
        return problems;
    }

    /// <summary>The check at start-up, in the background; only a build with the updater, never a dev identity.</summary>
    public static void QuietUpdateCheck(IServiceProvider services)
    {
#if D3SK_UPDATER
        var updater = services.GetRequiredService<IUpdater>();
        _ = Task.Run(() => Updater.UpdaterModule.QuietCheckAsync(updater, Identity.Current, CancellationToken.None));
#else
        _ = services;
#endif
    }

    private static void RegisterHostBesideApp(IServiceProvider services)
    {
        var registration = services.GetService<IHostRegistration>();
        if (registration is null)
        {
            return;
        }

        var host = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "D3skPasteHost.exe" : "D3skPasteHost");
        RegisterHost(Identity.Current, OperatingSystem.IsWindows(), registration, host);
    }

    private static void CopyExtensionOnMac(IServiceProvider services)
    {
        // The store extension needs no folder; a copy an older version left is not touched.
        if (!OperatingSystem.IsMacOS() || Identity.Current.ExtensionStoreUrl is not null)
        {
            return;
        }

        var source = ShippedLocations.ExtensionFolder(
            AppContext.BaseDirectory, Identity.Current, Core.Settings.SettingsLocation.FindCheckoutRoot(AppContext.BaseDirectory));
        if (source is not null)
        {
            MirrorFolder(source, services.GetRequiredService<AppFacts>().ExtensionFolder);
        }
    }

    private static void Step(List<AppError> problems, Action step)
    {
        try
        {
            step();
        }
        catch (AppException e)
        {
            problems.Add(e.Error);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException)
        {
            // The exception text may name a path: the typed error says what to do.
            problems.Add(AppErrors.Of(ErrorCode.Internal));
        }
    }
}

/// <summary>Shows a start problem in the tray menu the way a failed command does.</summary>
public static class TrayProblems
{
    public static void ShowProblem(this TrayViewModel tray, AppError? error)
    {
        if (error is not null)
        {
            tray.ErrorMessage = $"{error.Message} {error.Action}";
        }
    }
}
