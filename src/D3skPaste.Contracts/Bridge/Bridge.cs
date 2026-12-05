namespace D3skPaste.Contracts;

/// <summary>The version of the extension-to-app message schema. An unknown version is refused with <see cref="ErrorCode.UnsupportedVersion"/>.</summary>
public static class BridgeProtocol
{
    public const int Version = 1;
}

/// <summary>The actions of a bridge request; anything else is refused with <see cref="ErrorCode.UnknownAction"/>.</summary>
public static class BridgeActions
{
    public const string Status = "status";
    public const string Origins = "origins";
    public const string Copy = "copy";
    public const string OpenPreview = "openPreview";
    public const string Quit = "quit";

    public static readonly IReadOnlyList<string> All = [Status, Origins, Copy, OpenPreview, Quit];
}

/// <summary>Why the page gave no table: read in the frame that was clicked.</summary>
/// <param name="Code"><see cref="ErrorCode.FrameNotReadable"/>, <see cref="ErrorCode.TableTooLarge"/> or <see cref="ErrorCode.NoTable"/>.</param>
/// <param name="Origin">Origin of the frame, named in the message; null when unknown.</param>
public sealed record BridgeTableError(ErrorCode Code, string? Origin);

/// <summary>What the click offers, unjudged: the app decides (selection, then link, then table).</summary>
/// <param name="PageUrl">URL of the page (the top frame) the click happened on; routes bare JQL and keys to a server.</param>
/// <param name="Selection">Selected text, or null.</param>
/// <param name="Link">Absolute URL of the link under the cursor, or null.</param>
/// <param name="Table">The captured table, or null.</param>
/// <param name="TableError">Why there is no table, or null; never set together with <paramref name="Table"/>.</param>
public sealed record BridgeClick(
    string PageUrl,
    string? Selection,
    string? Link,
    CapturedTable? Table,
    BridgeTableError? TableError);

/// <summary>One request of the extension, carried by one native message.</summary>
/// <param name="Version"><see cref="BridgeProtocol.Version"/>.</param>
/// <param name="Action">One of <see cref="BridgeActions"/>.</param>
/// <param name="Click">Required by <c>copy</c>; optional for <c>openPreview</c> (none = an empty preview); null otherwise.</param>
public sealed record BridgeRequest(int Version, string Action, BridgeClick? Click = null);

/// <summary>The app's answer to <c>status</c>.</summary>
/// <param name="Identity"><c>installed</c> or <c>dev</c>.</param>
/// <param name="AppVersion">Version of the running app.</param>
public sealed record BridgeStatus(string Identity, string AppVersion);

/// <summary>The answer to one request: an error, or the fields of the action that succeeded.</summary>
/// <param name="Ok">True when the action was done; the error is then null.</param>
/// <param name="Status">Answer to <c>status</c>.</param>
/// <param name="Origins">Answer to <c>origins</c>: the exact origins of the configured servers; never a token or a setting.</param>
/// <param name="Shown">Answer to <c>copy</c>: how many issues or rows were copied.</param>
/// <param name="CutNote">Answer to <c>copy</c>: the visible cut note, or null.</param>
public sealed record BridgeResponse(
    int Version,
    bool Ok,
    AppError? Error = null,
    BridgeStatus? Status = null,
    IReadOnlyList<string>? Origins = null,
    int? Shown = null,
    string? CutNote = null);
