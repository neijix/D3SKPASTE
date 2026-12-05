using System.Runtime.CompilerServices;
using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Rendering;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Rendering;

public class ListRendererTests
{
    private const string Jql = "project = ABC AND status = Open";
    private static readonly JiraServer Server = Samples.Server();
    private static readonly JiraServer Cloud = Samples.Cloud();

    // A 1x1 PNG.
    private static readonly IssueIcon Png = new(
        "image/png",
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/q842iQAAAABJRU5ErkJggg==");

    private static JiraIssue Issue(string key, string status = "Open", StatusCategory category = StatusCategory.ToDo, string summary = "Fix <it>") =>
        Samples.Issue(key, Server.BaseUrl) with
        {
            Summary = summary,
            Status = status,
            StatusCategory = category,
            IssueType = "Bug",
            IssueTypeIconUrl = "https://jira.example.com/icon/bug.png",
            Assignee = null,
            Updated = new DateTimeOffset(2026, 3, 4, 5, 6, 0, TimeSpan.Zero),
        };

    private static SearchResult Two(bool cut = false, int? total = null) =>
        new([Issue("ABC-1"), Issue("ABC-2", "Done", StatusCategory.Done, "Second")], total, cut);

    private static SearchResult Many(int count, int? total, bool cut) =>
        new([.. Enumerable.Range(1, count).Select(i => Issue("ABC-" + i))], total, cut);

    private static JiraFormat With(Func<JiraFormat, JiraFormat> change) => change(FormatDefaults.List);

    private static string Golden(string name, [CallerFilePath] string source = "")
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(source)!);
        while (!File.Exists(Path.Combine(dir.FullName, "D3skPaste.slnx")))
        {
            dir = dir.Parent ?? throw new DirectoryNotFoundException("D3skPaste.slnx not found");
        }

        return File.ReadAllText(Path.Combine(dir.FullName, "tests", "fixtures", "rendering", "list", name))
            .Replace("\r\n", "\n").TrimEnd('\n');
    }

    private static RenderedResult Render(SearchResult r, JiraFormat? f = null, JiraServer? s = null, bool icons = false) =>
        ListRenderer.Render(r, s ?? Server, Jql, f ?? FormatDefaults.List, icons ? new Dictionary<string, IssueIcon> { ["https://jira.example.com/icon/bug.png"] = Png } : null);

    [Fact]
    public void Matches_the_golden_html_and_text()
    {
        var r = Render(Two(), icons: true);

        Assert.Equal(Golden("basic.html"), r.Html);
        Assert.Equal(Golden("basic.txt"), r.Text);
        Assert.Equal(2, r.Shown);
        Assert.Null(r.CutNote);
    }

    [Fact]
    public void Zero_issues_is_the_no_issue_matches_error()
    {
        var e = Assert.Throws<AppException>(() => Render(new SearchResult([], 0, false)));

        Assert.Equal(ErrorCode.NoIssueMatches, e.Error.Code);
    }

    [Fact]
    public void Footer_counts_the_issues_and_links_the_query()
    {
        var r = Render(Two());

        Assert.Contains("2 issues", r.Html);
        Assert.Contains("href=\"https://jira.example.com/issues/?jql=project%20%3D%20ABC%20AND%20status%20%3D%20Open\"", r.Html);
        Assert.EndsWith("2 issues\thttps://jira.example.com/issues/?jql=project%20%3D%20ABC%20AND%20status%20%3D%20Open", r.Text);
    }

    [Fact]
    public void One_issue_says_issue_in_the_singular()
    {
        Assert.Contains("1 issue<", Render(new SearchResult([Issue("ABC-1")], 1, false)).Html);
    }

    [Fact]
    public void Server_cut_says_500_of_total_and_shows_a_visible_note()
    {
        var r = Render(Many(500, 1234, true));

        Assert.Contains("500 of 1234 issues", r.Html);
        Assert.Equal("Showing 500 of 1234 issues.", r.CutNote);
        Assert.Contains("Showing 500 of 1234 issues.", r.Html);
        Assert.Contains("Showing 500 of 1234 issues.", r.Text);
        Assert.Equal(500, r.Shown);
    }

    [Fact]
    public void Cloud_cut_says_first_500_issues()
    {
        var r = Render(Many(500, null, true), s: Cloud);

        Assert.Contains("first 500 issues", r.Html);
        Assert.DoesNotContain(" of ", r.Text);
        Assert.Equal("Showing the first 500 issues; more match.", r.CutNote);
    }

    [Fact]
    public void Footer_off_drops_the_footer_but_keeps_the_cut_note()
    {
        var r = Render(Many(500, 1234, true), With(f => f with { Footer = false }));

        Assert.DoesNotContain("500 of 1234 issues<", r.Html);
        Assert.DoesNotContain("/issues/?jql", r.Html);
        Assert.Contains("Showing 500 of 1234 issues.", r.Html);
        Assert.DoesNotContain("href", Render(Two(), With(f => f with { Footer = false })).Html.Replace("href=\"https://jira.example.com/browse", ""));
    }

    [Fact]
    public void Footer_color_styles_the_footer_cell_and_defaults_to_the_text_color()
    {
        var custom = Render(Two(), With(f => f with { FooterColor = "#ABCDEF" })).Html;
        var plain = Render(Two()).Html;
        var customCell = custom[custom.LastIndexOf("<td", StringComparison.Ordinal)..];
        var plainCell = plain[plain.LastIndexOf("<td", StringComparison.Ordinal)..];

        Assert.Contains("color:#ABCDEF", customCell);
        Assert.Contains("<font color=\"#ABCDEF\">", customCell);
        Assert.DoesNotContain("#ABCDEF", plain);
        Assert.Contains("/issues/?jql", plainCell);
        Assert.Contains("color:" + FormatLook.Text, plainCell);
        Assert.Contains("<font color=\"" + FormatLook.Text + "\">", plainCell);
    }

    [Fact]
    public void Alternate_rows_use_the_row_and_alternate_colors()
    {
        var html = Render(Two(), With(f => f with { RowColor = "#111111", AlternateRowColor = "#222222" })).Html;

        Assert.Contains("background-color:#111111", html);
        Assert.Contains("background-color:#222222", html);
        Assert.True(html.IndexOf("#111111", StringComparison.Ordinal) < html.IndexOf("#222222", StringComparison.Ordinal));
    }

    [Fact]
    public void Header_uses_column_names_or_labels_and_the_header_color()
    {
        var fields = new[] { new FormatField(FieldIds.Key, ColumnName: "Ticket"), new FormatField(FieldIds.Summary) };
        var r = Render(Two(), With(f => f with { Fields = fields, HeaderColor = "#ABCDEF" }));

        Assert.StartsWith("Ticket\tSummary\n", r.Text);
        Assert.Contains("background-color:#ABCDEF", r.Html);
    }

    [Fact]
    public void Key_is_linked_to_the_issue_and_texts_are_encoded()
    {
        var html = Render(Two()).Html;

        Assert.Contains("<a href=\"https://jira.example.com/browse/ABC-1\">", html);
        Assert.Contains("Fix &lt;it&gt;", html);
        Assert.DoesNotContain("<it>", html);
    }

    [Fact]
    public void Status_is_colored_by_category_unless_turned_off()
    {
        var on = Render(Two()).Html;
        var off = Render(Two(), With(f => f with { StatusColors = false })).Html;

        Assert.Contains("<font color=\"#42526E\">Open</font>", on);
        Assert.Contains("<font color=\"#006644\">Done</font>", on);
        Assert.Contains("<font color=\"#172B4D\">Open</font>", off);
        Assert.DoesNotContain("#006644", off);
    }

    [Fact]
    public void Icons_embed_the_image_or_fall_back_to_the_type_text()
    {
        var with = Render(Two(), icons: true);
        var without = Render(Two(), icons: false);
        var off = Render(Two(), With(f => f with { Icons = false }), icons: true);

        Assert.Contains("<img src=\"data:image/png;base64,", with.Html);
        Assert.Equal(2, with.Html.Split("<img ").Length - 1);
        Assert.DoesNotContain("<img", without.Html);
        Assert.Contains(">Bug<", without.Html.Replace("</font>", "<"));
        Assert.DoesNotContain("<img", off.Html);
        Assert.Contains("Bug\tABC-1", with.Text);
    }

    [Fact]
    public void A_broken_icon_falls_back_to_text()
    {
        var icons = new Dictionary<string, IssueIcon> { ["https://jira.example.com/icon/bug.png"] = new("image/png", "not base64!") };

        var r = ListRenderer.Render(Two(), Server, Jql, FormatDefaults.List, icons);

        Assert.DoesNotContain("<img", r.Html);
    }

    [Fact]
    public void Field_options_bold_italic_color_and_texts_apply()
    {
        var fields = new[] { new FormatField(FieldIds.Summary, Bold: true, Italic: true, Color: "#123456", TextBefore: "[", TextAfter: "]") };
        var r = Render(Two(), With(f => f with { Fields = fields }));

        Assert.Contains("<b><i>", r.Html);
        Assert.Contains("<font color=\"#123456\">[Fix &lt;it&gt;]</font>", r.Html);
        Assert.Contains("[Fix <it>]", r.Text);
    }

    [Fact]
    public void A_bad_color_never_reaches_the_markup()
    {
        var fields = new[] { new FormatField(FieldIds.Summary, Color: "red\"><script>") };
        var html = Render(Two(), With(f => f with { Fields = fields, HeaderColor = "x\"", RowColor = "url(x)" })).Html;

        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("red", html);
        Assert.DoesNotContain("url(", html);
    }

    [Fact]
    public void Missing_values_show_a_dash_and_tabs_in_values_cannot_break_the_text_layout()
    {
        var odd = Issue("ABC-3", summary: "a\tb\nc");
        var r = Render(new SearchResult([odd], 1, false), With(f => f with { Fields = [new FormatField(FieldIds.Assignee), new FormatField(FieldIds.Summary)] }));

        Assert.Contains("-\ta b c\n", r.Text);
    }

    [Fact]
    public void A_base_url_with_a_context_path_is_kept_in_the_query_link()
    {
        var server = Samples.Server("s", "https://jira.example.com/jira");

        var r = Render(Two(), s: server);

        Assert.Contains("https://jira.example.com/jira/issues/?jql=", r.Html);
    }

    [Fact]
    public void Jql_text_is_percent_encoded_in_the_link()
    {
        var r = ListRenderer.Render(Two(), Server, "a=\"x\" & b", FormatDefaults.List);

        Assert.Contains("?jql=a%3D%22x%22%20%26%20b\"", r.Html);
    }

    [Fact]
    public void Icons_are_keyed_by_icon_url_so_equal_type_names_can_differ()
    {
        var a = Issue("ABC-1") with { IssueTypeIconUrl = "https://jira.example.com/icon/a.png" };
        var b = Issue("ABC-2") with { IssueTypeIconUrl = "https://jira.example.com/icon/b.png" };
        var none = Issue("ABC-3") with { IssueTypeIconUrl = null };
        var icons = new Dictionary<string, IssueIcon>
        {
            ["https://jira.example.com/icon/a.png"] = Png,
            ["https://jira.example.com/icon/b.png"] = new("image/gif", "R0lGODlhAQABAAAAACw="),
        };

        var html = ListRenderer.Render(new SearchResult([a, b, none], 3, false), Server, Jql, FormatDefaults.List, icons).Html;

        Assert.Contains("data:image/png;base64,iVBOR", html);
        Assert.Contains("data:image/gif;base64,R0lGOD", html);
        Assert.Equal(2, html.Split("<img ").Length - 1);
    }
}
