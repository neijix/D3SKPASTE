using System.Runtime.CompilerServices;
using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Rendering;

namespace D3skPaste.Core.Tests.Rendering;

public class SingleRendererTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static JiraIssue Issue(StatusCategory category = StatusCategory.InProgress) => new(
        "ABC-1",
        "https://jira.example.com/browse/ABC-1",
        "Fix <b>login</b> & more",
        "Bug",
        null,
        "In Progress",
        category,
        "High",
        null,
        null,
        null);

    private static JiraFormat Of(params FormatField[] fields) =>
        FormatDefaults.Single with { Fields = fields };

    private static string Golden(string name, [CallerFilePath] string source = "")
    {
        // The output may live outside the checkout, so this source file's own location is the way up to the repo.
        var dir = new DirectoryInfo(Path.GetDirectoryName(source)!);
        while (!File.Exists(Path.Combine(dir.FullName, "D3skPaste.slnx")))
        {
            dir = dir.Parent ?? throw new DirectoryNotFoundException("D3skPaste.slnx not found");
        }

        return File.ReadAllText(Path.Combine(dir.FullName, "tests", "fixtures", "rendering", "single", name))
            .Replace("\r\n", "\n").TrimEnd('\n');
    }

    [Fact]
    public void Default_format_matches_the_golden_html_and_text()
    {
        var r = SingleRenderer.Render(Issue(), FormatDefaults.Single);

        Assert.Equal(Golden("default.html"), r.Html);
        Assert.Equal(Golden("default.txt"), r.Text);
        Assert.Equal(1, r.Shown);
        Assert.Null(r.CutNote);
    }

    [Fact]
    public void Bold_italic_color_and_text_around_a_field_match_the_golden_files()
    {
        var format = Of(
            new FormatField(FieldIds.Key, Bold: true, Italic: true, Color: "#AA0000", TextBefore: "[", TextAfter: "]"),
            new FormatField(FieldIds.Priority, TextBefore: "Prio: "));

        var r = SingleRenderer.Render(Issue(), format);

        Assert.Equal(Golden("styled.html"), r.Html);
        Assert.Equal(Golden("styled.txt"), r.Text);
    }

    [Fact]
    public void Each_option_changes_the_output()
    {
        var plain = SingleRenderer.Render(Issue(), Of(new FormatField(FieldIds.Priority)));
        var variants = new[]
        {
            new FormatField(FieldIds.Priority, Bold: true),
            new FormatField(FieldIds.Priority, Italic: true),
            new FormatField(FieldIds.Priority, Color: "#112233"),
            new FormatField(FieldIds.Priority, TextBefore: "<"),
            new FormatField(FieldIds.Priority, TextAfter: ">"),
        };

        foreach (var variant in variants)
        {
            Assert.NotEqual(plain.Html, SingleRenderer.Render(Issue(), Of(variant)).Html);
        }

        Assert.NotEqual(plain.Text, SingleRenderer.Render(Issue(), Of(variants[3])).Text);
        Assert.NotEqual(plain.Text, SingleRenderer.Render(Issue(), Of(variants[4])).Text);
    }

    [Fact]
    public void Field_order_is_the_formats_order()
    {
        var r = SingleRenderer.Render(Issue(), Of(new FormatField(FieldIds.Status), new FormatField(FieldIds.Key)));

        Assert.Equal("In Progress ABC-1", r.Text);
    }

    [Fact]
    public void Icon_is_embedded_when_on_and_given_else_the_type_text()
    {
        var icon = new IssueIcon("image/png", Convert.ToBase64String(Png));
        var format = Of(new FormatField(FieldIds.IssueType));

        var withIcon = SingleRenderer.Render(Issue(), format, icon);
        var iconsOff = SingleRenderer.Render(Issue(), format with { Icons = false }, icon);
        var noIcon = SingleRenderer.Render(Issue(), format, null);

        Assert.Contains("<img src=\"data:image/png;base64," + icon.Base64 + "\" alt=\"Bug\">", withIcon.Html);
        Assert.DoesNotContain("<img", iconsOff.Html);
        Assert.Contains(">Bug<", iconsOff.Html);
        Assert.DoesNotContain("<img", noIcon.Html);
        Assert.Equal("Bug", withIcon.Text);
    }

    [Fact]
    public void An_icon_that_is_not_an_image_or_not_base64_falls_back_to_the_text()
    {
        var format = Of(new FormatField(FieldIds.IssueType));
        var svg = new IssueIcon("image/svg+xml", Convert.ToBase64String("<svg onload=alert(1)/>"u8.ToArray()));
        var junk = new IssueIcon("image/png", "***not base64***");

        foreach (var icon in new[] { svg, junk })
        {
            var html = SingleRenderer.Render(Issue(), format, icon).Html;
            Assert.DoesNotContain("<img", html);
            Assert.DoesNotContain("<svg", html);
            Assert.Contains(">Bug<", html);
        }
    }

    [Fact]
    public void Status_color_follows_the_category_and_the_flag()
    {
        var format = Of(new FormatField(FieldIds.Status));

        Assert.Contains("#42526E", SingleRenderer.Render(Issue(StatusCategory.ToDo), format).Html);
        Assert.Contains("#0052CC", SingleRenderer.Render(Issue(StatusCategory.InProgress), format).Html);
        Assert.Contains("#006644", SingleRenderer.Render(Issue(StatusCategory.Done), format).Html);

        var off = SingleRenderer.Render(Issue(StatusCategory.Done), format with { StatusColors = false }).Html;
        Assert.DoesNotContain("#006644", off);
        Assert.Contains("#172B4D", off);
    }

    [Fact]
    public void Own_color_beats_the_status_color()
    {
        var html = SingleRenderer.Render(Issue(StatusCategory.Done), Of(new FormatField(FieldIds.Status, Color: "#123456"))).Html;

        Assert.Contains("#123456", html);
        Assert.DoesNotContain("#006644", html);
    }

    [Fact]
    public void Jira_text_is_encoded_in_html_and_left_as_is_in_text()
    {
        var r = SingleRenderer.Render(Issue(), Of(new FormatField(FieldIds.Summary)));

        Assert.Contains("Fix &lt;b&gt;login&lt;/b&gt; &amp; more", r.Html);
        Assert.DoesNotContain("<b>login", r.Html);
        Assert.Equal("Fix <b>login</b> & more", r.Text);
    }

    [Fact]
    public void Text_before_and_after_are_encoded_too()
    {
        var r = SingleRenderer.Render(Issue(), Of(new FormatField(FieldIds.Key, TextBefore: "<script>", TextAfter: "\"x\"")));

        Assert.DoesNotContain("<script>", r.Html);
        Assert.Contains("&lt;script&gt;", r.Html);
        Assert.Contains("&quot;x&quot;", r.Html);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData("not a url")]
    public void A_non_http_issue_link_is_never_an_href(string url)
    {
        var r = SingleRenderer.Render(Issue() with { Url = url }, Of(new FormatField(FieldIds.Key)));

        Assert.DoesNotContain("href", r.Html);
        Assert.Contains("ABC-1", r.Html);
    }

    [Fact]
    public void A_bad_color_is_not_written_as_markup()
    {
        var r = SingleRenderer.Render(Issue(), Of(new FormatField(FieldIds.Priority, Color: "red\"><script>")));

        Assert.DoesNotContain("<script>", r.Html);
        Assert.DoesNotContain("red", r.Html);
    }

    [Fact]
    public void Missing_values_show_a_dash_and_tabs_or_breaks_in_text_become_spaces()
    {
        var issue = Issue() with { Summary = "a\tb\r\nc" };

        var r = SingleRenderer.Render(issue, Of(new FormatField(FieldIds.Assignee), new FormatField(FieldIds.Summary)));

        Assert.Equal("- a b c", r.Text);
        Assert.Contains(">-<", r.Html);
    }
}
