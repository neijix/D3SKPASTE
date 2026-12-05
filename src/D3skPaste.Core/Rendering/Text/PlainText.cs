using System.Text;
using D3skPaste.Contracts;

namespace D3skPaste.Core.Rendering.Text;

/// <summary>Plain-text side of a paste: tabs between cells, newlines between rows, nothing from a value can break that layout.</summary>
public static class PlainText
{
    /// <summary>A value with every tab and line break (CRLF counts once) replaced by one space.</summary>
    public static string Value(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c == '\r' && i + 1 < value.Length && value[i + 1] == '\n')
            {
                i++;
                c = ' ';
            }
            else if (c is '\t' or '\r' or '\n' or '\u2028' or '\u2029' or '\u0085' or '\v' or '\f')
            {
                c = ' ';
            }

            sb.Append(c);
        }

        return sb.ToString();
    }

    /// <summary>The runs of one cell: links by their text, images by their alt text.</summary>
    public static string Cell(IEnumerable<CellRun> runs) =>
        Value(string.Concat(runs.Select(r => r.Text)));

    /// <summary>Cells of one row joined by tabs; each cell is cleaned.</summary>
    public static string Row(IEnumerable<string?> cells) => string.Join('\t', cells.Select(Value));

    /// <summary>Rows joined by newlines, no trailing newline.</summary>
    public static string Table(IEnumerable<IEnumerable<string?>> rows) => string.Join('\n', rows.Select(Row));
}
