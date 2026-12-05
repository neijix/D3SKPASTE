using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Jira.Fields;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Rendering.Html;
using D3skPaste.Core.Rendering.Text;

namespace D3skPaste.Core.Rendering;

/// <summary>
/// Renders one issue with the single-link format: the chosen fields in order on one line, each with its own
/// bold, italic, color and text before and after. Key and summary link to the issue, the status takes its
/// category color, the issue type is an icon when one is given. All markup comes from <see cref="HtmlBlocks"/>;
/// the renderer does no I/O (the icon arrives already fetched, or null for the type's text).
/// </summary>
public static class SingleRenderer
{
    public static RenderedResult Render(JiraIssue issue, JiraFormat format, IssueIcon? icon = null)
    {
        ArgumentNullException.ThrowIfNull(issue);
        ArgumentNullException.ThrowIfNull(format);
        var html = new List<string>();
        var text = new List<string>();
        foreach (var field in format.Fields)
        {
            var value = FieldCatalog.Text(issue, field.Field);
            html.Add(HtmlField(issue, format, field, value, icon));
            text.Add(PlainText.Value(field.TextBefore + value + field.TextAfter));
        }

        return new RenderedResult(string.Join(' ', html), string.Join(' ', text), 1, null);
    }

    private static string HtmlField(JiraIssue issue, JiraFormat format, FormatField field, string value, IssueIcon? icon)
    {
        var linked = field.Field is FieldIds.Key or FieldIds.Summary;
        var color = Color(issue, format, field, linked);
        var inner = field.Field == FieldIds.IssueType && format.Icons && Bytes(icon) is { } bytes
            ? HtmlBlocks.Image(bytes, value)
            : "";
        if (!inner.StartsWith("<img ", StringComparison.Ordinal))
        {
            inner = linked ? HtmlBlocks.Link(issue.Url, value, color) : HtmlBlocks.Colored(value, color);
        }

        var sb = new StringBuilder()
            .Append(Affix(field.TextBefore, color))
            .Append(inner)
            .Append(Affix(field.TextAfter, color))
            .ToString();
        if (field.Italic)
        {
            sb = "<i>" + sb + "</i>";
        }

        return field.Bold ? "<b>" + sb + "</b>" : sb;
    }

    private static string Affix(string text, string color) =>
        string.IsNullOrEmpty(text) ? "" : HtmlBlocks.Colored(text, color);

    /// <summary>An own color wins; else the status category color (when on), the link color, the text color.</summary>
    private static string Color(JiraIssue issue, JiraFormat format, FormatField field, bool linked)
    {
        if (HtmlBlocks.IsColor(field.Color))
        {
            return field.Color!;
        }

        if (field.Field == FieldIds.Status && format.StatusColors)
        {
            return FormatLook.StatusColor(issue.StatusCategory);
        }

        return linked ? FormatLook.Link : FormatLook.Text;
    }

    private static byte[]? Bytes(IssueIcon? icon)
    {
        if (icon is null || string.IsNullOrEmpty(icon.Base64))
        {
            return null;
        }

        var buffer = new byte[icon.Base64.Length];
        return Convert.TryFromBase64String(icon.Base64, buffer, out var written) ? buffer[..written] : null;
    }
}
