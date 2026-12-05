namespace D3skPaste.Core.Seams;

/// <summary>Opens a page of the app's own loopback origin in the default browser.</summary>
public interface IPageOpener
{
    void Open(Uri url);
}
