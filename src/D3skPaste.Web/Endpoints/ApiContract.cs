using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;

namespace D3skPaste.Web.Endpoints;

// Request and response types of the page API, in one file: the endpoint rows (27-31) fill handlers and
// never add a type. No response type holds a Jira token; the one-time token only travels in a request.

/// <summary>The one-time token the tray put in the page address, sent once to start a session.</summary>
public sealed record SessionExchangeRequest(string Token)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Token = (hidden)");
        return true;
    }
}

/// <summary>
/// The answer of a successful exchange; the session cookie comes in <c>Set-Cookie</c>, never in the body.
/// The tab keeps the secret in <c>sessionStorage</c> and sends it in <see cref="ApiHeaders.TabSecret"/>.
/// </summary>
public sealed record SessionExchangeResponse(string TabSecret, DateTimeOffset ExpiresAt)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("TabSecret = (hidden), ExpiresAt = ").Append(ExpiresAt);
        return true;
    }
}

/// <summary>Answer of the session check: the caller has a valid session (cookie and tab secret).</summary>
public sealed record SessionStatus(DateTimeOffset ExpiresAt);

/// <summary>Configured servers, plus a notice when the settings file was damaged and defaults were used.</summary>
public sealed record ServersState(IReadOnlyList<JiraServer> Servers, string? Notice);

/// <summary>Result of a connection test: the account on success, the typed error otherwise.</summary>
public sealed record ServerTestResult(bool Succeeded, string? Account, AppError? Error);

/// <summary>The two formats, plus a notice when the settings file was damaged and defaults were used.</summary>
public sealed record FormatsState(FormatSet Formats, string? Notice);

/// <summary>Renders a format that may not be saved yet, over a built-in sample, with the same renderers as Copy.</summary>
public sealed record FormatSampleRequest(JiraFormat Format);

/// <summary>A pasted issue link, filter link, JQL or issue key.</summary>
public sealed record PreviewRequest(string Input);

/// <summary>A kept preview: the same rendered result that Copy writes.</summary>
/// <param name="ServerName">The server the input was routed to.</param>
public sealed record PreviewItem(string Id, string? ServerName, RenderedResult Result);

/// <summary>A kept preview's source rendered with a draft format: the source's kind and the result, never the source.</summary>
public sealed record KeptPreviewRender(FormatKind Kind, RenderedResult Result);

/// <summary>What the copy of a preview wrote.</summary>
public sealed record CopyResult(int Shown, string? CutNote);

/// <summary>What the General page shows about the app.</summary>
public sealed record AppInfo(string Version, string Identity, bool CanApplyUpdate, AutostartState Autostart);

public sealed record AutostartRequest(bool Enabled);

/// <summary>How to add the extension to one browser.</summary>
public sealed record BrowserSteps(string Browser, string ExtensionsPage, IReadOnlyList<string> Steps);

/// <summary>
/// The extension folder, its Chrome Web Store page (null when it is loaded unpacked) and the steps per browser.
/// </summary>
public sealed record ExtensionInstall(
    string Folder,
    string ExtensionName,
    string ExtensionId,
    string? StoreUrl,
    IReadOnlyList<BrowserSteps> Browsers);
