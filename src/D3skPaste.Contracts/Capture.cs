using System.Text.Json.Serialization;

namespace D3skPaste.Contracts;

[JsonConverter(typeof(JsonStringEnumConverter<RunKind>))]
public enum RunKind
{
    Text,
    Link,
    Image,
}

/// <summary>A piece of cell content. Structured text only; page HTML never crosses.</summary>
/// <param name="Text">Visible text; for an image its alt text.</param>
/// <param name="Href">Absolute link of a Link run; the renderer refuses anything but http(s).</param>
/// <param name="ImageData">Image run: a base64 <c>data:</c> URI of a PNG, GIF or JPEG within the image limit; null for text only.</param>
public sealed record CellRun(RunKind Kind, string Text, string? Href = null, string? ImageData = null);

/// <summary>One table cell. <paramref name="Progress"/> is a 0-100 value when the cell is a progress bar.</summary>
public sealed record TableCell(
    IReadOnlyList<CellRun> Runs,
    bool IsHeader = false,
    double? Progress = null,
    int ColSpan = 1,
    int RowSpan = 1);

public sealed record TableRow(IReadOnlyList<TableCell> Cells);

/// <summary>A table read from the page: row 0 may be the header row. Rows are cut at the captured-row limit by the app.</summary>
/// <param name="Title">Gadget title, or null.</param>
/// <param name="SourceUrl">The dashboard or page it was captured from (the Source row links it).</param>
public sealed record CapturedTable(string? Title, string? SourceUrl, IReadOnlyList<TableRow> Rows);
