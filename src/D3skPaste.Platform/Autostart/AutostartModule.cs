using System.Runtime.Versioning;
using D3skPaste.Core;
using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Autostart;

/// <summary>Start at login: the per-user Run value on Windows, a LaunchAgent on macOS. Registered once in <see cref="PlatformModule"/>.</summary>
public sealed class AutostartModule : IModule
{
    /// <summary>The per-user (never machine) Run key.</summary>
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public string Name => "Autostart";

    /// <summary>The LaunchAgent label, named by the identity (the host name's sibling).</summary>
    public static string MacLabel(Identity identity) => identity.HostName.Replace(".host", ".login", StringComparison.Ordinal);

    public void Register(IModuleServices services)
    {
        var path = Environment.ProcessPath;
        if (path is null)
        {
            return;
        }

        var identity = Identity.Current;
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<IAutostart>(_ => OperatingSystem.IsWindows() ? WindowsService(identity, path) : throw new PlatformNotSupportedException());
        }
        else if (OperatingSystem.IsMacOS())
        {
            services.AddSingleton<IAutostart>(_ => new AutostartService(
                new MacLaunchAgentBackend(MacLaunchAgentBackend.DefaultDirectory(), MacLabel(identity)), path, StringComparison.Ordinal));
        }
    }

    [SupportedOSPlatform("windows")]
    private static AutostartService WindowsService(Identity identity, string path) =>
        new(new WindowsRunKeyBackend(identity.AutostartEntry), path, StringComparison.OrdinalIgnoreCase);
}
