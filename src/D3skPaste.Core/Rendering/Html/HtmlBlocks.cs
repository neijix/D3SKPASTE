using System.Net;
using System.Text;

namespace D3skPaste.Core.Rendering.Html;

/// <summary>
/// Safe building blocks for the Outlook/Teams HTML. Every text is encoded, links are http(s) only,
/// colors are <c>#RRGGBB</c> only, styles are inline and images are checked base64 data. Nothing from a
/// page or from Jira reaches the output as markup; callers pass text and get markup back.
/// </summary>
public static class HtmlBlocks
{
    private const string CellPadding = "padding:8px 12px";

    /// <summary>Text as HTML-safe content (also safe inside a quoted attribute).</summary>
    public static string Text(string? value) =>
        string.IsNullOrEmpty(value) ? "" : WebUtility.HtmlEncode(value);

    /// <summary>True for exactly <c>#RRGGBB</c>.</summary>
    public static bool IsColor(string? value)
    {
        if (value is not { Length: 7 } || value[0] != '#')
        {
            return false;
        }

        for (var i = 1; i < 7; i++)
        {
            if (!Uri.IsHexDigit(value[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Text in a color, as both a <c>span</c> style and a <c>font</c> tag; plain text when the color is bad.</summary>
    public static string Colored(string? text, string? color) => ColoredMarkup(Text(text), color);

    /// <summary>A link to an http(s) URL, colored; the encoded text alone for any other URL.</summary>
    public static string Link(string? url, string? text, string? color)
    {
        var href = SafeHttpUrl(url);
        var inner = Colored(text, color);
        return href is null ? inner : $"<a href=\"{Text(href)}\">{inner}</a>";
    }

    /// <summary>
    /// A <c>td</c> (headers too: Outlook and Teams drop <c>th</c> styling) with the color on the cell,
    /// as a <c>span</c> style and as a <c>font</c> tag. <paramref name="contentHtml"/> is markup built by this class.
    /// </summary>
    public static string Cell(string contentHtml, string? background, string? textColor, bool header)
    {
        var style = new StringBuilder(CellPadding);
        var attrs = new StringBuilder();
        if (IsColor(background))
        {
            style.Append(";background-color:").Append(background);
            attrs.Append(" bgcolor=\"").Append(background).Append('"');
        }

        if (IsColor(textColor))
        {
            style.Append(";color:").Append(textColor);
        }

        var body = header ? "<b>" + contentHtml + "</b>" : contentHtml;
        return $"<td{attrs} style=\"{style}\">{ColoredMarkup(body, textColor)}</td>";
    }

    /// <summary>A table of rows; each row is a list of finished cells.</summary>
    public static string Table(IEnumerable<IReadOnlyList<string>> rows, string? borderColor)
    {
        var border = IsColor(borderColor) ? $"border:1px solid {borderColor};" : "";
        var sb = new StringBuilder();
        sb.Append("<table cellspacing=\"0\" cellpadding=\"0\" style=\"border-collapse:collapse;")
            .Append(border).Append("\">");
        foreach (var row in rows)
        {
            sb.Append("<tr>");
            foreach (var cell in row)
            {
                sb.Append(cell);
            }

            sb.Append("</tr>");
        }

        return sb.Append("</table>").ToString();
    }

    /// <summary>
    /// An embedded image when the bytes are a PNG, GIF or JPEG (by content) within the size limit;
    /// otherwise the encoded alt text. SVG and anything else never becomes an image.
    /// </summary>
    public static string Image(byte[]? bytes, string? alt)
    {
        var mime = Sniff(bytes);
        if (mime is null || bytes!.Length > Constants.MaxImageBytes)
        {
            return Text(alt);
        }

        return $"<img src=\"data:{mime};base64,{Convert.ToBase64String(bytes)}\" alt=\"{Text(alt)}\">";
    }

    private static string ColoredMarkup(string markup, string? color) =>
        IsColor(color)
            ? $"<span style=\"color:{color}\"><font color=\"{color}\">{markup}</font></span>"
            : markup;

    private static string? SafeHttpUrl(string? url)
    {
        if (string.IsNullOrEmpty(url) || url.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
        {
            return null;
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || uri.Host.Length == 0)
        {
            return null;
        }

        return uri.AbsoluteUri;
    }

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] Gif87 = "GIF87a"u8.ToArray();
    private static readonly byte[] Gif89 = "GIF89a"u8.ToArray();
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    private static string? Sniff(byte[]? b)
    {
        if (b is null || b.Length < 6)
        {
            return null;
        }

        ReadOnlySpan<byte> head = b;
        if (head.StartsWith(PngSignature))
        {
            return "image/png";
        }

        if (head.StartsWith(Gif87) || head.StartsWith(Gif89))
        {
            return "image/gif";
        }

        return head.StartsWith(JpegSignature) ? "image/jpeg" : null;
    }
}
