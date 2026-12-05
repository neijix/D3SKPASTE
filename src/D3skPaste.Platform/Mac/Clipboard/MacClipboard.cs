using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Mac.Clipboard;

/// <summary>Writes HTML and plain text to the macOS pasteboard together, retrying a refusal.</summary>
internal sealed class MacClipboard(IPasteboard pasteboard, int attempts, TimeSpan delay, TimeProvider time) : IClipboard
{
    internal const string HtmlType = "public.html";
    internal const string TextType = "public.utf8-plain-text";

    public MacClipboard(IPasteboard pasteboard)
        : this(pasteboard, Constants.ClipboardRetries, Constants.ClipboardRetryDelay, TimeProvider.System)
    {
    }

    /// <summary>The two representations, HTML first so a rich target prefers it.</summary>
    internal static IReadOnlyList<PasteboardEntry> BuildEntries(ClipboardPayload payload) =>
    [
        new PasteboardEntry(HtmlType, payload.Html),
        new PasteboardEntry(TextType, payload.Text),
    ];

    public async Task WriteAsync(ClipboardPayload payload, CancellationToken cancellationToken)
    {
        var entries = BuildEntries(payload);
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (TryOnce(entries))
            {
                return;
            }

            if (attempt < attempts)
            {
                await Task.Delay(delay, time, cancellationToken).ConfigureAwait(false);
            }
        }

        throw new AppException(ErrorCode.ClipboardUnavailable);
    }

    private bool TryOnce(IReadOnlyList<PasteboardEntry> entries)
    {
        try
        {
            return pasteboard.TryWrite(entries);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            // No Objective-C runtime here: retrying cannot help.
            throw new AppException(ErrorCode.ClipboardUnavailable);
        }
    }
}
