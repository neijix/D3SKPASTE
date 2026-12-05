using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using D3skPaste.App.Tray;

namespace D3skPaste.App;

/// <summary>The tray application: no window; it runs until Quit.</summary>
public sealed class App : Application
{
    /// <summary>Set by the composition before the Avalonia lifetime starts.</summary>
    public static TrayViewModel? Tray { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        DataContext = Tray;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
