using Avalonia;

namespace D3skPaste.App.Tray;

public static class TraySetup
{
    /// <summary>
    /// A tray-only app: no Dock icon on macOS, hidden at run time because the release tool cannot set
    /// <c>LSUIElement</c>. Windows has no window to hide; the lifetime shuts down only on Quit (see <see cref="App"/>).
    /// </summary>
    public static AppBuilder UseTrayOnly(this AppBuilder builder) =>
        builder.With(new MacOSPlatformOptions { ShowInDock = false });
}
