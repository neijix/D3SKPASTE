using System.Net;
using D3skPaste.App.Lifecycle;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Platform.HostRegistration;
using D3skPaste.Tests.Shared;

namespace D3skPaste.App.Tests.Composition;

/// <summary>AC9, AC13: host registration, autostart repair, shipped folders, the quit path and the HTTP adapter.</summary>
public class StartupTests
{
    private sealed class FakeRegistration : IHostRegistration
    {
        public List<string> Registered { get; } = [];

        public bool Register(string hostExePath)
        {
            Registered.Add(hostExePath);
            return true;
        }

        public bool IsRegistered(string hostExePath) => false;

        public void Remove(string hostExePath)
        {
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_launch_flag_is_the_one_the_native_host_passes() =>
        Assert.Equal("--from-host", Program.FromHostArgument);

    [Fact]
    public async Task A_second_start_with_the_launch_flag_leaves_quietly_and_asks_nothing_of_the_first()
    {
        await using var rig = new CompositionRig();
        await using var first = await AppRuntime.StartAsync(rig.Options, Ct);
        using var other = new CompositionRig();

        var second = await AppRuntime.StartAsync(other.Options with { ChannelName = rig.Channel }, Ct, fromHost: true);

        Assert.NotNull(first);
        Assert.Null(second);
        Assert.Empty(rig.Opener.Opened);
        Assert.Empty(other.Opener.Opened);
    }

    [Fact]
    public async Task A_second_start_by_the_user_still_opens_the_preview()
    {
        await using var rig = new CompositionRig();
        await using var first = await AppRuntime.StartAsync(rig.Options, Ct);
        using var other = new CompositionRig();

        var second = await AppRuntime.StartAsync(other.Options with { ChannelName = rig.Channel }, Ct, fromHost: false);

        Assert.Null(second);
        Assert.Equal("/preview", Assert.Single(rig.Opener.Opened).AbsolutePath);
    }

    [Fact]
    public async Task A_first_start_with_the_launch_flag_runs_normally_and_releases_the_channel()
    {
        await using var rig = new CompositionRig();

        var runtime = await AppRuntime.StartAsync(rig.Options, Ct, fromHost: true);

        Assert.NotNull(runtime);
        await runtime.DisposeAsync();
        Assert.Equal(QuitResult.NotRunning, await LifecycleChannel.QuitAsync(rig.Channel, Ct));
    }

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, true)]
    public void The_host_is_registered_unless_the_windows_setup_owns_the_keys(bool windows, bool installed, bool expected)
    {
        using var folder = new TempFolder();
        var host = folder.File("D3skPasteHost", "x");
        var registration = new FakeRegistration();

        var called = StartupTasks.RegisterHost(installed ? Identity.Installed : Identity.Dev, windows, registration, host);

        Assert.Equal(expected, called);
        Assert.Equal(expected ? 1 : 0, registration.Registered.Count);
    }

    [Fact]
    public void A_missing_host_is_not_registered()
    {
        var registration = new FakeRegistration();

        Assert.False(StartupTasks.RegisterHost(Identity.Dev, false, registration, Path.Combine(Path.GetTempPath(), "no-such-host")));
        Assert.Empty(registration.Registered);
    }

    [Theory]
    [InlineData(AutostartState.Stale, true, AutostartState.On)]
    [InlineData(AutostartState.Off, false, AutostartState.Off)]
    [InlineData(AutostartState.On, false, AutostartState.On)]
    public void Only_a_stale_start_entry_is_repaired(AutostartState before, bool repaired, AutostartState after)
    {
        var autostart = new FakeAutostart { State = before };

        Assert.Equal(repaired, StartupTasks.RepairAutostart(autostart));
        Assert.Equal(after, autostart.State);
    }

    [Fact]
    public void Mirroring_copies_new_and_changed_files_and_drops_the_rest()
    {
        using var folder = new TempFolder();
        var source = Path.Combine(folder.Path, "src");
        var target = Path.Combine(folder.Path, "dst");
        folder.File("src/manifest.json", "v2");
        folder.File("src/icons/a.png", "a");
        folder.File("dst/manifest.json", "v1");
        folder.File("dst/old.js", "gone");

        StartupTasks.MirrorFolder(source, target);

        Assert.Equal("v2", File.ReadAllText(Path.Combine(target, "manifest.json")));
        Assert.Equal("a", File.ReadAllText(Path.Combine(target, "icons", "a.png")));
        Assert.False(File.Exists(Path.Combine(target, "old.js")));
    }

    [Fact]
    public void Shipped_folders_come_from_beside_the_app_then_the_checkout_and_macos_uses_its_data_folder()
    {
        using var folder = new TempFolder();
        folder.File("app/web/index.html", "x");
        folder.File("app/extension/manifest.json", "{}");
        folder.File("repo/dist/web/index.html", "x");
        folder.File("repo/dist/extension/dev/manifest.json", "{}");
        var app = Path.Combine(folder.Path, "app");
        var repo = Path.Combine(folder.Path, "repo");

        Assert.Equal(Path.Combine(app, "web"), ShippedLocations.PagesFolder(app, repo));
        Assert.Equal(Path.Combine(repo, "dist", "web"), ShippedLocations.PagesFolder(Path.Combine(folder.Path, "bare"), repo));
        Assert.Null(ShippedLocations.PagesFolder(Path.Combine(folder.Path, "bare"), null));
        Assert.Equal(Path.Combine(repo, "dist", "extension", "dev"), ShippedLocations.ExtensionFolder(Path.Combine(folder.Path, "bare"), Identity.Dev, repo));
        Assert.Equal(Path.Combine(folder.Path, "Library", "Application Support", "D3SKPASTE-dev", "extension"),
            ShippedLocations.Facts(Identity.Dev, app, repo, mac: true, folder.Path).ExtensionFolder);
        Assert.Equal(Path.Combine(app, "extension"), ShippedLocations.Facts(Identity.Dev, app, repo, mac: false, folder.Path).ExtensionFolder);
    }

    [Fact]
    public void A_quit_before_the_loop_exists_runs_when_it_attaches_and_only_once()
    {
        var signal = new ShutdownSignal();
        var runs = 0;

        signal.Request();
        signal.Request();
        signal.Attach(() => runs++);
        signal.Request();

        Assert.True(signal.Requested);
        Assert.Equal(1, runs);
    }

    [Theory]
    [InlineData(QuitResult.Quit, 0)]
    [InlineData(QuitResult.NotRunning, 1)]
    [InlineData(QuitResult.Refused, 2)]
    public void Quit_results_map_to_exit_codes(QuitResult result, int code) =>
        Assert.Equal(code, Program.QuitExitCode(result));

    [Fact]
    public async Task The_http_adapter_never_follows_a_redirect_caps_the_answer_and_hides_failures()
    {
        using var http = new SystemHttp();
        var port = CompositionRig.FreePort();
        using var server = new LoopbackServer(port);
        var headers = new Dictionary<string, string> { ["Authorization"] = "Bearer secret-marker" };
        HttpRequest Get(string path, long max = 1024) =>
            new(HttpMethod.Get, new Uri($"http://127.0.0.1:{port}{path}"), headers, TimeSpan.FromSeconds(10), max);

        var redirect = await http.SendAsync(Get("/redirect"), Ct);
        var big = await Assert.ThrowsAsync<AppException>(() => http.SendAsync(Get("/big", 10), Ct));
        var closed = CompositionRig.FreePort();
        var down = await Assert.ThrowsAsync<AppException>(() =>
            http.SendAsync(new HttpRequest(HttpMethod.Get, new Uri($"http://127.0.0.1:{closed}/"), headers, TimeSpan.FromSeconds(5), 10), Ct));

        Assert.Equal(302, redirect.Status);
        Assert.Equal("/elsewhere", redirect.Headers["Location"]);
        Assert.DoesNotContain("/elsewhere-was-requested", server.Requested);
        Assert.Equal(ErrorCode.ResponseTooLarge, big.Error.Code);
        Assert.Equal(ErrorCode.ServerUnreachable, down.Error.Code);
        Assert.Contains("refused", down.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", down.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-marker", down.ToString(), StringComparison.Ordinal);
        Assert.Equal("Bearer secret-marker", server.LastAuthorization);
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "d3skpaste-st-" + Guid.NewGuid().ToString("N"));

        public string File(string relative, string content)
        {
            var path = System.IO.Path.Combine(Path, relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllText(path, content);
            return path;
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
