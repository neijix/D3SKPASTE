using System.Runtime.CompilerServices;
using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Rendering;

namespace D3skPaste.Core.Tests.Rendering;

public class TableRendererTests
{
    private static readonly JiraFormat Format = FormatDefaults.List;

    private static CellRun T(string text) => new(RunKind.Text, text);

    private static CellRun L(string text, string href) => new(RunKind.Link, text, href);

    private static TableCell C(params CellRun[] runs) => new(runs);

    private static TableCell H(params CellRun[] runs) => new(runs, IsHeader: true);

    private static TableRow R(params TableCell[] cells) => new(cells);

    private static CapturedTable Sample() => new(
        "My <b>gadget</b>",
        "https://jira.example.com/secure/Dashboard.jspa?selectPageId=1",
        [
            R(H(L("Key", "https://jira.example.com/k")), H(T("Done"))),
            R(H(L("ABC-1", "https://jira.example.com/browse/ABC-1")), new TableCell([T("x")], Progress: 45)),
            R(C(), C(T("a"), L("b", "javascript:alert(1)"))),
        ]);

    private static string Golden(string name, [CallerFilePath] string source = "")
    {
        // The output may live outside the checkout, so this source file's own location is the way up to the repo.
        var dir = new DirectoryInfo(Path.GetDirectoryName(source)!);
        while (!File.Exists(Path.Combine(dir.FullName, "D3skPaste.slnx")))
        {
            dir = dir.Parent ?? throw new DirectoryNotFoundException("D3skPaste.slnx not found");
        }

        return File.ReadAllText(Path.Combine(dir.FullName, "tests", "fixtures", "rendering", "table", name))
            .Replace("\r\n", "\n").TrimEnd('\n');
    }

    [Fact]
    public void Matches_the_golden_html_and_text()
    {
        var r = TableRenderer.Render(Sample(), Format);

        Assert.Equal(Golden("basic.html"), r.Html);
        Assert.Equal(Golden("basic.txt"), r.Text);
        Assert.Equal(3, r.Shown);
        Assert.Null(r.CutNote);
    }

    [Fact]
    public void Title_is_encoded_and_spans_all_columns()
    {
        var html = TableRenderer.Render(Sample(), Format).Html;

        Assert.Contains("My &lt;b&gt;gadget&lt;/b&gt;", html);
        Assert.DoesNotContain("<b>gadget", html);
        Assert.Contains("colspan=\"2\"", html);
    }

    [Fact]
    public void Links_are_dropped_in_row_zero_and_kept_in_header_cells_of_data_rows()
    {
        var html = TableRenderer.Render(Sample(), Format).Html;

        Assert.DoesNotContain("href=\"https://jira.example.com/k\"", html);
        Assert.Contains("href=\"https://jira.example.com/browse/ABC-1\"", html);
    }

    [Fact]
    public void Non_http_link_becomes_text()
    {
        var html = TableRenderer.Render(Sample(), Format).Html;

        Assert.DoesNotContain("javascript", html.Replace("javascript:alert(1)", "").Replace(">b<", ""));
        Assert.DoesNotContain("href=\"javascript", html);
    }

    [Fact]
    public void Progress_is_a_twenty_character_bar()
    {
        var html = TableRenderer.Render(Sample(), Format).Html;

        Assert.Contains(new string('\u25AA', 9), html);
        Assert.Contains(new string('\u25AB', 11), html);
        Assert.Contains("#0052CC", html);
        Assert.Contains("#B3BAC5", html);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 20)]
    [InlineData(250, 20)]
    [InlineData(-5, 0)]
    public void Progress_is_clamped(double value, int filled)
    {
        var t = new CapturedTable(null, null, [R(C(T("h"))), R(new TableCell([], Progress: value))]);

        var text = TableRenderer.Render(t, Format).Text;

        Assert.Contains(new string('\u25AA', filled) + new string('\u25AB', 20 - filled), text);
    }

    [Fact]
    public void Empty_cell_shows_a_dash()
    {
        var r = TableRenderer.Render(Sample(), Format);

        Assert.Contains("\n-\ta", r.Text);
    }

    [Fact]
    public void Source_row_links_the_dashboard_over_all_columns()
    {
        var r = TableRenderer.Render(Sample(), Format);

        Assert.Contains("href=\"https://jira.example.com/secure/Dashboard.jspa?selectPageId=1\"", r.Html);
        Assert.EndsWith("Source\thttps://jira.example.com/secure/Dashboard.jspa?selectPageId=1", r.Text);
    }

    [Fact]
    public void Spans_are_kept()
    {
        var t = new CapturedTable(null, null,
            [R(new TableCell([T("wide")], IsHeader: true, ColSpan: 2)), R(new TableCell([T("tall")], RowSpan: 2), C(T("b")))]);

        var html = TableRenderer.Render(t, Format).Html;

        Assert.Contains("colspan=\"2\"", html);
        Assert.Contains("rowspan=\"2\"", html);
    }

    [Fact]
    public void Rows_over_the_limit_are_cut_with_a_visible_note()
    {
        var rows = Enumerable.Range(0, Constants.MaxCapturedRows + 7).Select(i => R(C(T("r" + i)))).ToList();

        var r = TableRenderer.Render(new CapturedTable(null, null, rows), Format);

        Assert.Equal(Constants.MaxCapturedRows, r.Shown);
        Assert.NotNull(r.CutNote);
        Assert.Contains(r.CutNote!, r.Html);
        Assert.Contains(r.CutNote!, r.Text);
        Assert.DoesNotContain("r" + Constants.MaxCapturedRows + "<", r.Html);
    }

    [Fact]
    public void No_cells_is_a_typed_error()
    {
        foreach (var t in new[]
                 {
                     new CapturedTable("t", null, []),
                     new CapturedTable("t", null, [R()]),
                 })
        {
            var ex = Assert.Throws<AppException>(() => TableRenderer.Render(t, Format));
            Assert.Equal(ErrorCode.NoTable, ex.Error.Code);
        }
    }

    [Fact]
    public void Image_run_embeds_checked_data_and_bad_data_falls_back_to_alt()
    {
        var png = Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]);
        var t = new CapturedTable(null, null,
        [
            R(C(T("h"))),
            R(C(new CellRun(RunKind.Image, "icon", ImageData: "data:image/png;base64," + png)),
              C(new CellRun(RunKind.Image, "bad<", ImageData: "data:image/svg+xml;base64,PHN2Zy8+"))),
        ]);

        var html = TableRenderer.Render(t, Format).Html;

        Assert.Contains("<img src=\"data:image/png;base64," + png, html);
        Assert.Contains("bad&lt;", html);
        Assert.DoesNotContain("svg+xml", html);
    }

    [Fact]
    public void Cells_carry_the_color_as_span_and_font()
    {
        var html = TableRenderer.Render(Sample(), Format).Html;

        Assert.Contains("<font color=\"#172B4D\">", html);
        Assert.Contains("<span style=\"color:#172B4D\">", html);
        Assert.Contains("bgcolor=\"#DEEBFF\"", html);
    }
}
