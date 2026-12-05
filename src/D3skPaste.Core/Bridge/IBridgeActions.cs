namespace D3skPaste.Core.Bridge;

/// <summary>What the bridge asks of the running app besides copying: open a page, quit. Implemented by the host (App); Core never references it.</summary>
public interface IBridgeActions
{
    /// <summary>Opens the preview page: empty when <paramref name="previewId"/> is null, else that stored preview.</summary>
    void OpenPreview(string? previewId);

    /// <summary>Asks the app to quit; called after the answer was produced.</summary>
    void Quit();
}
