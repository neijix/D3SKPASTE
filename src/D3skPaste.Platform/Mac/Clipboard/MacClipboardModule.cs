using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Mac.Clipboard;

/// <summary>Registers the macOS pasteboard as <see cref="IClipboard"/>; nothing on another OS.</summary>
public sealed class MacClipboardModule : IModule
{
    public string Name => "MacClipboard";

    public void Register(IModuleServices services)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        services.AddSingleton<IClipboard>(_ => new MacClipboard(new ObjcPasteboard()));
    }
}
