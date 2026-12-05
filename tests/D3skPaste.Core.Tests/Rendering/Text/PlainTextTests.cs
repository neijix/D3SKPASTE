using D3skPaste.Contracts;
using D3skPaste.Core.Rendering.Text;

namespace D3skPaste.Core.Tests.Rendering.Text;

public class PlainTextTests
{
    [Theory]
    [InlineData("a\tb", "a b")]
    [InlineData("a\nb", "a b")]
    [InlineData("a\r\nb", "a b")]
    [InlineData("a\rb", "a b")]
    [InlineData("a\u2028b", "a b")]
    [InlineData("plain", "plain")]
    public void Value_turns_tabs_and_line_breaks_into_one_space(string input, string expected) =>
        Assert.Equal(expected, PlainText.Value(input));

    [Fact]
    public void Value_of_null_is_empty() => Assert.Equal("", PlainText.Value(null));

    [Fact]
    public void Cell_shows_a_link_by_its_text_not_its_address()
    {
        var runs = new[]
        {
            new CellRun(RunKind.Text, "see "),
            new CellRun(RunKind.Link, "ABC-1", "https://x.example/browse/ABC-1"),
        };

        Assert.Equal("see ABC-1", PlainText.Cell(runs));
    }

    [Fact]
    public void Cell_shows_an_image_by_its_alt_text_and_never_its_data()
    {
        var runs = new[] { new CellRun(RunKind.Image, "Bug", ImageData: "data:image/png;base64,AAAA") };

        Assert.Equal("Bug", PlainText.Cell(runs));
    }

    [Fact]
    public void Cell_cleans_whitespace_inside_runs()
    {
        var runs = new[] { new CellRun(RunKind.Text, "a\tb\nc") };

        Assert.Equal("a b c", PlainText.Cell(runs));
    }

    [Fact]
    public void Table_puts_tabs_between_cells_and_newlines_between_rows()
    {
        var rows = new[] { new[] { "Key", "Summary" }, new[] { "ABC-1", "Fix\tit\nnow" } };

        Assert.Equal("Key\tSummary\nABC-1\tFix it now", PlainText.Table(rows));
    }

    [Fact]
    public void Table_without_rows_is_empty() => Assert.Equal("", PlainText.Table([]));

    [Fact]
    public void Row_keeps_empty_cells_so_columns_line_up() =>
        Assert.Equal("a\t\tc", PlainText.Row(["a", "", "c"]));
}
