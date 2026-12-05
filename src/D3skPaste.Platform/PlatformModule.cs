using D3skPaste.Core.Seams;
using D3skPaste.Platform.Autostart;
using D3skPaste.Platform.HostRegistration;
using D3skPaste.Platform.Ipc;
using D3skPaste.Platform.Mac.Clipboard;
using D3skPaste.Platform.Mac.Keychain;
using D3skPaste.Platform.Windows.Clipboard;
using D3skPaste.Platform.Windows.Keychain;

namespace D3skPaste.Platform;

/// <summary>
/// Every Platform module, registered once here. A module of another OS registers nothing at run
/// time (its owner checks <see cref="OperatingSystem"/>). A row that owns a module replaces its own
/// stub file and never edits this list.
/// </summary>
public sealed class PlatformModule : IModule
{
    public static readonly IReadOnlyList<IModule> Parts =
    [
        new WindowsKeychainModule(),
        new MacKeychainModule(),
        new WindowsClipboardModule(),
        new MacClipboardModule(),
        new IpcModule(),
        new HostRegistrationModule(),
        new AutostartModule(),
    ];

    public string Name => "Platform";

    public void Register(IModuleServices services)
    {
        foreach (var part in Parts)
        {
            part.Register(services);
        }
    }
}
