using System.Globalization;
using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Rendering.Html;
using D3skPaste.Core.Rendering.Text;

namespace D3skPaste.Core.Rendering;

/// <summary>
/// Renders a table captured from a page with the look of the list format: title, linked cells,
/// progress bars, header cells, a Source row and a visible cut note. All markup comes from <see cref="HtmlBlocks"/>.
/// </summary>
public static class TableRenderer
{
    public const int BarLength = 20;
    public const char BarFilled = '\u25AA';
    public const char BarEmpty = '\u25AB';
    public const string BarFilledColor = "#0052CC";
    public const string BarEmptyColor = "#B3BAC5";
    private const string EmptyCell = "-";
    private const int MaxSpan = 1000;

    public static RenderedResult Render(CapturedTable table, JiraFormat format)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(format);
        var all = table.Rows ?? [];
        if (all.Count == 0 || all.All(r => r.Cells.Count == 0))
        {
            throw new AppException(ErrorCode.NoTable);
        }

        var rows = all.Take(Constants.MaxCapturedRows).ToList();
        var cut = all.Count > rows.Count;
        var note = cut ? $"Showing the first {rows.Count} of {all.Count} rows." : null;
        var columns = Math.Max(1, rows.Max(r => r.Cells.Sum(c => Span(c.ColSpan))));

        var html = new List<IReadOnlyList<string>>();
        var text = new List<IEnumerable<string?>>();
        if (!string.IsNullOrWhiteSpace(table.Title))
        {
            html.Add([Spanned(HtmlBlocks.Cell(HtmlBlocks.Text(table.Title), FormatLook.HeaderOf(format), FormatLook.HeaderText, true), columns, 1)]);
            text.Add([table.Title]);
        }

        for (var i = 0; i < rows.Count; i++)
        {
            html.Add(HtmlRow(rows[i], i, format));
            text.Add(TextRow(rows[i]));
        }

        if (note is not null)
        {
            html.Add([Spanned(HtmlBlocks.Cell(HtmlBlocks.Text(note), null, FormatLook.Text, false), columns, 1)]);
            text.Add([note]);
        }

        if (!string.IsNullOrWhiteSpace(table.SourceUrl))
        {
            var link = HtmlBlocks.Link(table.SourceUrl, table.SourceUrl, FormatLook.Link);
            html.Add([Spanned(HtmlBlocks.Cell("Source: " + link, null, FormatLook.Text, false), columns, 1)]);
            text.Add(["Source", table.SourceUrl]);
        }

        return new RenderedResult(HtmlBlocks.Table(html, FormatLook.Border), PlainText.Table(text), rows.Count, note);
    }

    private static List<string> HtmlRow(TableRow row, int index, JiraFormat format)
    {
        var background = index % 2 == 0 ? FormatLook.RowOf(format) : FormatLook.AlternateRowOf(format);
        var cells = new List<string>();
        foreach (var cell in row.Cells)
        {
            var header = index == 0 ? cell.IsHeader || row.Cells.Any(c => c.IsHeader) : cell.IsHeader;
            var content = Content(cell, dropLinks: index == 0);
            var color = header ? FormatLook.HeaderText : FormatLook.Text;
            var fill = header ? FormatLook.HeaderOf(format) : background;
            cells.Add(Spanned(HtmlBlocks.Cell(content, fill, color, header), Span(cell.ColSpan), Span(cell.RowSpan)));
        }

        return cells;
    }

    private static List<string?> TextRow(TableRow row)
    {
        var cells = new List<string?>();
        foreach (var cell in row.Cells)
        {
            var value = cell.Progress is { } p ? Bar(p) : PlainText.Cell(cell.Runs ?? []);
            cells.Add(string.IsNullOrWhiteSpace(value) ? EmptyCell : value);
            for (var i = 1; i < Span(cell.ColSpan); i++)
            {
                cells.Add("");
            }
        }

        return cells;
    }

    private static string Content(TableCell cell, bool dropLinks)
    {
        if (cell.Progress is { } progress)
        {
            var filled = Filled(progress);
            return HtmlBlocks.Colored(new string(BarFilled, filled), BarFilledColor)
                + HtmlBlocks.Colored(new string(BarEmpty, BarLength - filled), BarEmptyColor);
        }

        var sb = new StringBuilder();
        var hasContent = false;
        foreach (var run in cell.Runs ?? [])
        {
            if (run.Kind == RunKind.Image)
            {
                sb.Append(HtmlBlocks.Image(DecodeImage(run.ImageData), run.Text));
                hasContent |= !string.IsNullOrWhiteSpace(run.Text) || run.ImageData is not null;
            }
            else if (run.Kind == RunKind.Link && !dropLinks)
            {
                sb.Append(HtmlBlocks.Link(run.Href, run.Text, FormatLook.Link));
                hasContent |= !string.IsNullOrWhiteSpace(run.Text);
            }
            else
            {
                sb.Append(HtmlBlocks.Colored(run.Text, FormatLook.Text));
                hasContent |= !string.IsNullOrWhiteSpace(run.Text);
            }
        }

        return hasContent ? sb.ToString() : HtmlBlocks.Colored(EmptyCell, FormatLook.Text);
    }

    private static string Bar(double progress)
    {
        var filled = Filled(progress);
        return new string(BarFilled, filled) + new string(BarEmpty, BarLength - filled);
    }

    private static int Filled(double progress) =>
        double.IsNaN(progress) ? 0 : (int)Math.Round(Math.Clamp(progress, 0, 100) / 100 * BarLength, MidpointRounding.AwayFromZero);

    private static int Span(int value) => Math.Clamp(value, 1, MaxSpan);

    /// <summary>Adds the span attributes (integers computed here) to a finished <c>td</c>.</summary>
    private static string Spanned(string td, int colSpan, int rowSpan)
    {
        var attrs = new StringBuilder();
        if (colSpan > 1)
        {
            attrs.Append(" colspan=\"").Append(colSpan.ToString(CultureInfo.InvariantCulture)).Append('"');
        }

        if (rowSpan > 1)
        {
            attrs.Append(" rowspan=\"").Append(rowSpan.ToString(CultureInfo.InvariantCulture)).Append('"');
        }

        return attrs.Length == 0 ? td : "<td" + attrs + td["<td".Length..];
    }

    private static byte[]? DecodeImage(string? dataUri)
    {
        const string marker = ";base64,";
        if (dataUri is null || !dataUri.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var at = dataUri.IndexOf(marker, StringComparison.Ordinal);
        if (at < 0 || dataUri.Length - at > Constants.MaxImageBytes * 4 / 3 + 16)
        {
            return null;
        }

        try
        {
            return Convert.FromBase64String(dataUri[(at + marker.Length)..]);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
