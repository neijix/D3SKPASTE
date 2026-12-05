using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Windows.Clipboard;

/// <summary>Registers the Win32 clipboard on Windows only. Listed once in <see cref="PlatformModule"/>.</summary>
public sealed class WindowsClipboardModule : IModule
{
    public string Name => "WindowsClipboard";

    public void Register(IModuleServices services)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        services.AddSingleton<IClipboard>(_ =>
            ClipboardWriter.Create(new NativeClipboardApi(), NativeClipboardApi.RegisterHtmlFormat()));
    }
}
