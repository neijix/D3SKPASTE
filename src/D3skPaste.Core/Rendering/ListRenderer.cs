using System.Globalization;
using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Jira.Fields;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Rendering.Html;
using D3skPaste.Core.Rendering.Text;

namespace D3skPaste.Core.Rendering;

/// <summary>
/// Renders an issue list with the list format: header cells, alternate rows, a footer that counts the
/// issues and links the query, and a visible cut note. All markup comes from <see cref="HtmlBlocks"/>;
/// the renderer does no I/O (icons arrive already fetched, keyed by the issue's type icon URL).
/// </summary>
public static class ListRenderer
{
    public static RenderedResult Render(
        SearchResult result,
        JiraServer server,
        string jql,
        JiraFormat format,
        IReadOnlyDictionary<string, IssueIcon>? icons = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(format);
        var all = result.Issues ?? [];
        if (all.Count == 0)
        {
            throw new AppException(ErrorCode.NoIssueMatches);
        }

        var issues = all.Take(Constants.MaxIssuesPerList).ToList();
        var cut = result.Cut || all.Count > issues.Count;
        var note = cut ? CutNote(issues.Count, server.Kind == ServerKind.Server ? result.Total : null) : null;
        var columns = Math.Max(1, format.Fields.Count);

        var html = new List<IReadOnlyList<string>> { HeaderRow(format) };
        var text = new List<IEnumerable<string?>> { format.Fields.Select(f => HeaderName(f)) };
        for (var i = 0; i < issues.Count; i++)
        {
            var background = i % 2 == 0 ? FormatLook.RowOf(format) : FormatLook.AlternateRowOf(format);
            html.Add([.. format.Fields.Select(f => HtmlBlocks.Cell(Content(issues[i], f, format, icons), background, FormatLook.Text, false))]);
            text.Add([.. format.Fields.Select(f => ValueText(issues[i], f))]);
        }

        if (format.Footer)
        {
            var footer = FooterText(issues.Count, cut, server, result.Total);
            var url = QueryUrl(server, jql);
            var color = FormatLook.FooterOf(format);
            html.Add([Spanned(HtmlBlocks.Cell(HtmlBlocks.Link(url, footer, color), null, color, false), columns)]);
            text.Add([footer, url]);
        }

        if (note is not null)
        {
            html.Add([Spanned(HtmlBlocks.Cell(HtmlBlocks.Text(note), null, FormatLook.Text, false), columns)]);
            text.Add([note]);
        }

        return new RenderedResult(HtmlBlocks.Table(html, FormatLook.Border), PlainText.Table(text), issues.Count, note);
    }

    private static string CutNote(int shown, int? total) =>
        total is { } t
            ? $"Showing {Number(shown)} of {Number(t)} issues."
            : $"Showing the first {Number(shown)} issues; more match.";

    private static string FooterText(int shown, bool cut, JiraServer server, int? total)
    {
        if (!cut)
        {
            return shown == 1 ? "1 issue" : $"{Number(shown)} issues";
        }

        return server.Kind == ServerKind.Server && total is { } t
            ? $"{Number(shown)} of {Number(t)} issues"
            : $"first {Number(shown)} issues";
    }

    private static string QueryUrl(JiraServer server, string jql) =>
        server.BaseUrl.TrimEnd('/') + "/issues/?jql=" + Uri.EscapeDataString(jql ?? "");

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string HeaderName(FormatField field) =>
        string.IsNullOrWhiteSpace(field.ColumnName) ? FieldCatalog.Label(field.Field) : field.ColumnName;

    private static List<string> HeaderRow(JiraFormat format) =>
    [
        .. format.Fields.Select(f => HtmlBlocks.Cell(HtmlBlocks.Text(HeaderName(f)), FormatLook.HeaderOf(format), FormatLook.HeaderText, true)),
    ];

    private static string ValueText(JiraIssue issue, FormatField field)
    {
        var value = FieldCatalog.Text(issue, field.Field);
        return value == FieldCatalog.Missing ? value : field.TextBefore + value + field.TextAfter;
    }

    private static string Content(JiraIssue issue, FormatField field, JiraFormat format, IReadOnlyDictionary<string, IssueIcon>? icons)
    {
        if (field.Field == FieldIds.IssueType && format.Icons && Icon(issue, icons) is { } image)
        {
            return image;
        }

        var value = ValueText(issue, field);
        var own = HtmlBlocks.IsColor(field.Color) ? field.Color : null;
        var inner = field.Field == FieldIds.Key && issue.Url is { Length: > 0 }
            ? HtmlBlocks.Link(issue.Url, value, own ?? FormatLook.Link)
            : HtmlBlocks.Colored(value, own ?? Default(issue, field, format));
        if (field.Italic)
        {
            inner = "<i>" + inner + "</i>";
        }

        return field.Bold ? "<b>" + inner + "</b>" : inner;
    }

    private static string Default(JiraIssue issue, FormatField field, JiraFormat format) =>
        field.Field == FieldIds.Status && format.StatusColors
            ? FormatLook.StatusColor(issue.StatusCategory)
            : FormatLook.Text;

    private static string? Icon(JiraIssue issue, IReadOnlyDictionary<string, IssueIcon>? icons)
    {
        if (icons is null || issue.IssueTypeIconUrl is not { Length: > 0 } url || !icons.TryGetValue(url, out var icon) || icon is null)
        {
            return null;
        }

        try
        {
            var html = HtmlBlocks.Image(Convert.FromBase64String(icon.Base64), issue.IssueType);
            return html.StartsWith("<img ", StringComparison.Ordinal) ? html : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Adds a colspan (an integer computed here) to a finished <c>td</c>.</summary>
    private static string Spanned(string td, int colSpan) =>
        colSpan > 1
            ? new StringBuilder("<td colspan=\"").Append(Number(colSpan)).Append('"').Append(td, "<td".Length, td.Length - "<td".Length).ToString()
            : td;
}
