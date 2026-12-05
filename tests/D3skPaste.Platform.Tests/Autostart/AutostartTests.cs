using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Platform.Autostart;

namespace D3skPaste.Platform.Tests.Autostart;

public sealed class AutostartTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "d3skpaste-autostart-" + Guid.NewGuid().ToString("N"));

    private sealed class MemoryBackend : IAutostartBackend
    {
        public string? Value { get; set; }

        public string? Read() => Value;

        public void Write(string command) => Value = command;

        public void Delete() => Value = null;
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void Off_by_default_then_on_then_off()
    {
        var backend = new MemoryBackend();
        var service = new AutostartService(backend, @"C:\Example\Apps\D3skPaste.exe", StringComparison.OrdinalIgnoreCase);

        Assert.Equal(AutostartState.Off, service.GetState());
        service.SetEnabled(true);
        Assert.Equal(AutostartState.On, service.GetState());
        Assert.Equal(@"""C:\Example\Apps\D3skPaste.exe""", backend.Value);
        service.SetEnabled(false);
        Assert.Equal(AutostartState.Off, service.GetState());
        Assert.Null(backend.Value);
    }

    [Fact]
    public void A_moved_app_is_stale_and_turning_on_repairs_it()
    {
        var backend = new MemoryBackend { Value = @"""C:\Example\Old\D3skPaste.exe""" };
        var service = new AutostartService(backend, @"C:\Example\New\D3skPaste.exe", StringComparison.OrdinalIgnoreCase);

        Assert.Equal(AutostartState.Stale, service.GetState());
        service.SetEnabled(true);
        Assert.Equal(AutostartState.On, service.GetState());
        Assert.Equal(@"""C:\Example\New\D3skPaste.exe""", backend.Value);
    }

    [Fact]
    public void Windows_path_case_does_not_make_an_entry_stale()
    {
        var backend = new MemoryBackend { Value = @"""c:\Example\apps\d3skpaste.exe""" };
        var service = new AutostartService(backend, @"C:\Example\Apps\D3skPaste.exe", StringComparison.OrdinalIgnoreCase);

        Assert.Equal(AutostartState.On, service.GetState());
    }

    [Fact]
    public void Turning_off_when_absent_is_harmless()
    {
        var service = new AutostartService(new MemoryBackend(), "/Applications/D3SKPASTE.app/x", StringComparison.Ordinal);

        service.SetEnabled(false);

        Assert.Equal(AutostartState.Off, service.GetState());
    }

    [Fact]
    public void LaunchAgent_plist_round_trips_and_is_named_by_the_identity()
    {
        var label = AutostartModule.MacLabel(Identity.Dev);
        Assert.Equal("io.d3skpaste.login.dev", label);
        Assert.Equal("io.d3skpaste.login", AutostartModule.MacLabel(Identity.Installed));
        var service = new AutostartService(new MacLaunchAgentBackend(_dir, label), "/Users/example/a b/D3SKPASTE & co/app", StringComparison.Ordinal);

        service.SetEnabled(true);

        var text = File.ReadAllText(Path.Combine(_dir, label + ".plist"));
        Assert.Contains("<key>RunAtLoad</key>", text);
        Assert.Contains("D3SKPASTE &amp; co", text);
        Assert.Equal(AutostartState.On, service.GetState());

        var moved = new AutostartService(new MacLaunchAgentBackend(_dir, label), "/Applications/D3SKPASTE.app/app", StringComparison.Ordinal);
        Assert.Equal(AutostartState.Stale, moved.GetState());
        moved.SetEnabled(true);
        Assert.Equal(AutostartState.On, moved.GetState());

        moved.SetEnabled(false);
        Assert.False(File.Exists(Path.Combine(_dir, label + ".plist")));
    }

    [Fact]
    public void A_corrupt_plist_is_stale_not_a_crash()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "x.plist"), "<not xml");
        var service = new AutostartService(new MacLaunchAgentBackend(_dir, "x"), "/a/app", StringComparison.Ordinal);

        Assert.Equal(AutostartState.Stale, service.GetState());
    }

    [Fact]
    public void Windows_backend_uses_the_per_user_Run_key_not_a_machine_key()
    {
        Assert.Equal(@"Software\Microsoft\Windows\CurrentVersion\Run", AutostartModule.RunKeyPath);
        Assert.Equal("D3SKPASTE-dev", Identity.Dev.AutostartEntry);
    }
}
