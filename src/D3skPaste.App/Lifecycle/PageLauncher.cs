using System.Globalization;
using D3skPaste.Core.Seams;
using D3skPaste.Web.Session;

namespace D3skPaste.App.Lifecycle;

/// <summary>
/// Opens the app's pages in the default browser. Every open issues a fresh one-time token and puts it in the
/// address fragment only (<c>#token=...</c>): never in the path or query, never in a log. A fragment is not sent to
/// the server, so the page reads it and removes it (row 32).
/// </summary>
public sealed class PageLauncher(PageSessions sessions, IPageOpener opener, int port)
{
    public const string PreviewPath = "/preview";

    public const string SettingsPath = "/servers";

    /// <summary>Opens the preview page, or a stored preview when <paramref name="previewId"/> is given.</summary>
    public void OpenPreview(string? previewId = null) =>
        Open(previewId is null ? PreviewPath : PreviewPath + "?id=" + Uri.EscapeDataString(previewId));

    public void OpenSettings() => Open(SettingsPath);

    /// <summary>The address of a page, with a fresh token. <paramref name="pathAndQuery"/> must start with <c>/</c>.</summary>
    public Uri Open(string pathAndQuery)
    {
        if (!pathAndQuery.StartsWith('/') || pathAndQuery.Contains('#', StringComparison.Ordinal))
        {
            throw new ArgumentException("A page path starts with '/' and has no fragment.", nameof(pathAndQuery));
        }

        var token = sessions.IssueToken();
        var url = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{port}{pathAndQuery}#token={token}"));
        opener.Open(url);
        return url;
    }
}
