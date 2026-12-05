namespace D3skPaste.Platform.Mac.Clipboard;

/// <summary>One representation of the paste: a pasteboard type (UTI) and its text.</summary>
internal sealed record PasteboardEntry(string Type, string Value);

/// <summary>
/// The pasteboard as the clipboard sees it. One call is one transaction: every entry is set on a
/// single item before the pasteboard is cleared, so a refusal keeps the old content.
/// </summary>
internal interface IPasteboard
{
    /// <summary>False when the pasteboard refused. Throws when the native runtime is missing.</summary>
    bool TryWrite(IReadOnlyList<PasteboardEntry> entries);
}
