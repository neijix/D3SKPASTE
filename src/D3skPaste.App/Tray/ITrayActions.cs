namespace D3skPaste.App.Tray;

/// <summary>What the tray menu asks of the app; the composition (row 51) implements it over the lifecycle.</summary>
public interface ITrayActions
{
    /// <summary>Opens the preview page in the default browser with a fresh one-time token.</summary>
    void OpenPreview();

    /// <summary>Opens the settings page the same way.</summary>
    void OpenSettings();

    /// <summary>Ends the app and releases its port and channel.</summary>
    void Quit();
}
