using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using D3skPaste.App.Tests.Tray;
using D3skPaste.App.Tray;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;

[assembly: AvaloniaTestApplication(typeof(TrayMenuTestApp))]

namespace D3skPaste.App.Tests.Tray;

/// <summary>Builds the real <see cref="App"/> (its XAML tray menu) the way Program does: the view model is set first.</summary>
public static class TrayMenuTestApp
{
    public static RecordingTrayActions Actions { get; } = new();

    public static TrayViewModel Tray { get; } = new(Actions, new OffAutostart(), "1.2.3");

    public static AppBuilder BuildAvaloniaApp()
    {
        App.Tray = Tray;
        return AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    public sealed class RecordingTrayActions : ITrayActions
    {
        public List<string> Calls { get; } = [];

        public void OpenPreview() => Calls.Add("preview");

        public void OpenSettings() => Calls.Add("settings");

        public void Quit() => Calls.Add("quit");
    }

    private sealed class OffAutostart : IAutostart
    {
        public AutostartState GetState() => AutostartState.Off;

        public void SetEnabled(bool enabled)
        {
        }
    }
}

public class TrayMenuTests
{
    private static NativeMenuItem Item(string header)
    {
        var icons = TrayIcon.GetIcons(Application.Current!);
        Assert.NotNull(icons);
        var menu = Assert.Single(icons).Menu;
        Assert.NotNull(menu);
        return menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == header);
    }

    [AvaloniaFact]
    public void Menu_items_are_bound_to_the_tray_commands()
    {
        Assert.Same(TrayMenuTestApp.Tray.PreviewCommand, Item("Preview").Command);
        Assert.Same(TrayMenuTestApp.Tray.SettingsCommand, Item("Settings").Command);
        Assert.Same(TrayMenuTestApp.Tray.ToggleStartAtLoginCommand, Item("Start at login").Command);
        Assert.Same(TrayMenuTestApp.Tray.QuitCommand, Item("Quit").Command);
    }

    [AvaloniaFact]
    public void Clicking_preview_reaches_the_app()
    {
        TrayMenuTestApp.Actions.Calls.Clear();

        var item = Item("Preview");
        Assert.NotNull(item.Command);
        Assert.True(item.Command.CanExecute(null));
        item.Command.Execute(null);

        Assert.Equal(["preview"], TrayMenuTestApp.Actions.Calls);
    }
}
