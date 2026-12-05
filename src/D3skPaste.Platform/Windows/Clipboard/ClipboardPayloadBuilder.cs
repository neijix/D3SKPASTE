using System.Text;

namespace D3skPaste.Platform.Windows.Clipboard;

/// <summary>Pure byte builders for the two Windows clipboard formats.</summary>
public static class ClipboardPayloadBuilder
{
    private const string StartMarker = "<!--StartFragment-->";
    private const string EndMarker = "<!--EndFragment-->";
    private const string Prefix = "<html><body>\r\n";
    private const string Suffix = "\r\n</body></html>";

    private static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>
    /// CF_HTML ("HTML Format"): a UTF-8 header whose four offsets are byte counts from the start of
    /// the buffer, so non-ASCII text moves them. The buffer ends with a null byte.
    /// </summary>
    public static byte[] BuildCfHtml(string htmlFragment)
    {
        ArgumentNullException.ThrowIfNull(htmlFragment);

        // The header has a fixed width (ten-digit offsets), so its length is known before the numbers are.
        var headerLength = Utf8.GetByteCount(Header(0, 0, 0, 0));
        var startHtml = headerLength;
        var startFragment = startHtml + Utf8.GetByteCount(Prefix + StartMarker);
        var endFragment = startFragment + Utf8.GetByteCount(htmlFragment);
        var endHtml = endFragment + Utf8.GetByteCount(EndMarker + Suffix);

        var document = Header(startHtml, endHtml, startFragment, endFragment)
            + Prefix + StartMarker + htmlFragment + EndMarker + Suffix;
        var bytes = new byte[Utf8.GetByteCount(document) + 1];
        Utf8.GetBytes(document, 0, document.Length, bytes, 0);
        return bytes;
    }

    /// <summary>CF_UNICODETEXT: UTF-16 little endian, line breaks as CRLF, a null character at the end.</summary>
    public static byte[] BuildUnicodeText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var crlf = text.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Replace("\n", "\r\n", StringComparison.Ordinal);
        var bytes = new byte[(crlf.Length + 1) * 2];
        Encoding.Unicode.GetBytes(crlf, 0, crlf.Length, bytes, 0);
        return bytes;
    }

    private static string Header(int startHtml, int endHtml, int startFragment, int endFragment) =>
        $"Version:0.9\r\nStartHTML:{startHtml:D10}\r\nEndHTML:{endHtml:D10}\r\n"
        + $"StartFragment:{startFragment:D10}\r\nEndFragment:{endFragment:D10}\r\n";
}
