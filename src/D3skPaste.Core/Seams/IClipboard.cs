namespace D3skPaste.Core.Seams;

/// <summary>Both formats of one paste.</summary>
public sealed record ClipboardPayload(string Html, string Text);

/// <summary>The OS clipboard. Writes both formats in one transaction.</summary>
public interface IClipboard
{
    /// <summary>
    /// Throws <see cref="D3skPaste.Contracts.AppException"/> (<c>ClipboardUnavailable</c>) after the
    /// retries of <see cref="Constants"/>; the old content is kept where the OS allows.
    /// </summary>
    Task WriteAsync(ClipboardPayload payload, CancellationToken cancellationToken);
}
