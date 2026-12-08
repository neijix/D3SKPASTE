using System.Text.Json;
using System.Text.RegularExpressions;
using D3skPaste.Core;
using D3skPaste.Platform.HostRegistration;

namespace D3skPaste.Platform.Tests.HostRegistration;

public sealed class HostRegistrationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "d3skpaste-host-" + Guid.NewGuid().ToString("N"));

    private sealed class MemoryKeys : IHostKeyStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        public string? Get(string subKey) => Values.GetValueOrDefault(subKey);

        public void Set(string subKey, string value) => Values[subKey] = value;

        public void Delete(string subKey) => Values.Remove(subKey);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private string HostExe(string folder) => Path.Combine(_dir, folder, "D3skPaste.NativeHost.exe");

    [Fact]
    public void Manifest_allows_exactly_the_fixed_extension_ids()
    {
        foreach (var identity in new[] { Identity.Installed, Identity.Dev })
        {
            using var json = JsonDocument.Parse(HostManifest.Build(identity, "host.exe"));
            var origins = json.RootElement.GetProperty("allowed_origins").EnumerateArray().Select(e => e.GetString()!).ToArray();
            Assert.Equal(identity.ExtensionIds.Select(id => $"chrome-extension://{id}/"), origins);
            Assert.Equal($"chrome-extension://{identity.ExtensionId}/", origins[0]);
            Assert.Equal(identity.HostName, json.RootElement.GetProperty("name").GetString());
            Assert.Equal("stdio", json.RootElement.GetProperty("type").GetString());
            Assert.DoesNotContain('*', HostManifest.Build(identity, "host.exe"));
        }
    }

    [Fact]
    public void Dev_and_installed_never_collide_on_name_manifest_or_key()
    {
        Assert.NotEqual(Identity.Dev.HostName, Identity.Installed.HostName);
        Assert.NotEqual(Identity.Dev.ExtensionId, Identity.Installed.ExtensionId);
        foreach (var browser in HostManifest.Browsers)
        {
            Assert.NotEqual(HostManifest.WindowsKeyPath(browser, Identity.Dev), HostManifest.WindowsKeyPath(browser, Identity.Installed));
        }

        var exe = HostExe("same");
        Assert.NotEqual(WindowsHostRegistration.ManifestPath(Identity.Dev, exe), WindowsHostRegistration.ManifestPath(Identity.Installed, exe));
    }

    [Fact]
    public void Host_names_equal_the_ones_the_extension_calls()
    {
        var text = File.ReadAllText(Path.Combine(FindRoot(), "extension", "src", "background", "host.ts"));
        Assert.Equal(Identity.Installed.HostName, Constant(text, "INSTALLED_HOST"));
        Assert.Equal(Identity.Dev.HostName, Constant(text, "DEV_HOST"));
        Assert.Equal(Identity.Installed.ExtensionId, Constant(text, "INSTALLED_ID"));
        Assert.Equal(Identity.Dev.ExtensionId, Constant(text, "DEV_ID"));
    }

    [Fact]
    public void Windows_writes_a_relative_path_manifest_and_a_key_for_each_of_the_three_browsers()
    {
        var keys = new MemoryKeys();
        var registration = new WindowsHostRegistration(Identity.Dev, keys);
        var exe = HostExe("bin");

        Assert.True(registration.Register(exe));

        var manifest = WindowsHostRegistration.ManifestPath(Identity.Dev, exe);
        Assert.Equal(Path.Combine(_dir, "bin", "io.d3skpaste.host.dev.json"), manifest);
        using var json = JsonDocument.Parse(File.ReadAllText(manifest));
        Assert.Equal("D3skPaste.NativeHost.exe", json.RootElement.GetProperty("path").GetString());
        Assert.Equal(3, keys.Values.Count);
        Assert.Equal(
            [@"BraveSoftware\Brave-Browser\NativeMessagingHosts\io.d3skpaste.host.dev", @"Google\Chrome\NativeMessagingHosts\io.d3skpaste.host.dev", @"Microsoft\Edge\NativeMessagingHosts\io.d3skpaste.host.dev"],
            keys.Values.Keys.Order().ToArray());
        Assert.All(keys.Values.Values, v => Assert.Equal(manifest, v));
        Assert.True(registration.IsRegistered(exe));
        Assert.False(registration.Register(exe));
    }

    [Fact]
    public void Removing_the_dev_registration_leaves_the_installed_one()
    {
        var keys = new MemoryKeys();
        var installedExe = HostExe("installed");
        var devExe = HostExe("dev");
        var installed = new WindowsHostRegistration(Identity.Installed, keys);
        var dev = new WindowsHostRegistration(Identity.Dev, keys);
        installed.Register(installedExe);
        dev.Register(devExe);

        dev.Remove(devExe);

        Assert.False(dev.IsRegistered(devExe));
        Assert.False(File.Exists(WindowsHostRegistration.ManifestPath(Identity.Dev, devExe)));
        Assert.True(installed.IsRegistered(installedExe));
        Assert.Equal(3, keys.Values.Count);
        Assert.All(keys.Values.Keys, k => Assert.EndsWith("io.d3skpaste.host", k));
    }

    [Fact]
    public void Windows_repairs_a_key_that_points_elsewhere()
    {
        var keys = new MemoryKeys();
        var registration = new WindowsHostRegistration(Identity.Dev, keys);
        var exe = HostExe("bin");
        registration.Register(exe);
        keys.Values[HostManifest.WindowsKeyPath(HostManifest.Browsers[1], Identity.Dev)] = @"C:\Example\old\x.json";

        Assert.False(registration.IsRegistered(exe));
        Assert.True(registration.Register(exe));
        Assert.True(registration.IsRegistered(exe));
    }

    [Fact]
    public void Mac_writes_an_absolute_path_manifest_for_each_browser_and_follows_a_moved_app()
    {
        var registration = new MacHostRegistration(Identity.Installed, _dir);
        var first = Path.Combine(_dir, "Apps", "one", "D3skPaste.NativeHost");
        var second = Path.Combine(_dir, "Apps", "two", "D3skPaste.NativeHost");

        Assert.True(registration.Register(first));
        Assert.False(registration.Register(first));
        var paths = HostManifest.Browsers.Select(registration.ManifestPath).ToArray();
        Assert.Contains(paths, p => p.EndsWith(Path.Combine("Microsoft Edge", "NativeMessagingHosts", "io.d3skpaste.host.json"), StringComparison.Ordinal));
        Assert.All(paths, p => Assert.Equal(Path.GetFullPath(first), JsonDocument.Parse(File.ReadAllText(p)).RootElement.GetProperty("path").GetString()));

        Assert.False(registration.IsRegistered(second));
        Assert.True(registration.Register(second));
        Assert.All(paths, p => Assert.Equal(Path.GetFullPath(second), JsonDocument.Parse(File.ReadAllText(p)).RootElement.GetProperty("path").GetString()));

        registration.Remove(second);
        Assert.All(paths, p => Assert.False(File.Exists(p)));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void The_real_registry_store_round_trips_under_a_throwaway_key()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows registry");
        const string Root = @"Software\D3SKPASTE-test";
        try
        {
            var registration = new WindowsHostRegistration(Identity.Dev, new RegistryHostKeyStore(Root));
            var exe = HostExe("slow");

            Assert.True(registration.Register(exe));
            Assert.True(registration.IsRegistered(exe));
            registration.Remove(exe);
            Assert.False(registration.IsRegistered(exe));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(Root, throwOnMissingSubKey: false);
        }
    }

    private static string Constant(string text, string name) =>
        Regex.Match(text, "export const " + name + @" = '([^']+)'").Groups[1].Value;

    private static string FindRoot([System.Runtime.CompilerServices.CallerFilePath] string source = "")
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(source)!);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "extension", "src", "background", "host.ts")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
