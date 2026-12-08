using D3skPaste.Core;
using D3skPaste.Platform.HostRegistration;
using D3skPaste.Platform.Ipc;

namespace D3skPaste.NativeHost;

/// <summary>
/// Everything the host takes from outside. Internal on purpose: a test builds its own (a unique channel
/// name, a fake launcher), while a running host has only <see cref="Production"/>; no argument or
/// environment variable can redirect it.
/// </summary>
internal sealed record HostSettings(
    string ChannelName,
    IReadOnlyList<string> AllowedOrigins,
    bool AllowParentWindow,
    IAppLauncher Launcher,
    TimeSpan WaitForApp,
    TimeSpan PollInterval,
    ChannelLimits Limits)
{
    public static HostSettings Production() => new(
        LocalChannelServer.DefaultName,
        HostManifest.AllowedOrigins(Identity.Current),
        OperatingSystem.IsWindows(),
        new BesideHostLauncher(AppContext.BaseDirectory),
        Constants.HostWaitForApp,
        TimeSpan.FromMilliseconds(200),
        ChannelLimits.Default);
}
