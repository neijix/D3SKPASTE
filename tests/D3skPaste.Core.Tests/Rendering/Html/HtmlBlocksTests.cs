using D3skPaste.Core.Rendering.Html;

namespace D3skPaste.Core.Tests.Rendering.Html;

public class HtmlBlocksTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    [Fact]
    public void Text_is_encoded_so_page_markup_is_never_markup()
    {
        var html = HtmlBlocks.Text("<script>alert(1)</script> & \"x\" 'y'");

        Assert.DoesNotContain("<", html);
        Assert.DoesNotContain("\"", html);
        Assert.DoesNotContain("'", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("&amp;", html);
    }

    [Fact]
    public void Null_text_is_empty()
    {
        Assert.Equal("", HtmlBlocks.Text(null));
    }

    [Theory]
    [InlineData("https://jira.example.com/browse/A-1")]
    [InlineData("http://jira.example.com/browse/A-1")]
    [InlineData("HTTPS://jira.example.com/")]
    public void Http_and_https_links_are_kept(string url)
    {
        var html = HtmlBlocks.Link(url, "A-1", "#0052CC");

        Assert.StartsWith("<a href=\"", html);
        Assert.Contains("A-1", html);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JaVaScRiPt:alert(1)")]
    [InlineData(" javascript:alert(1)")]
    [InlineData("data:text/html,<b>x</b>")]
    [InlineData("file:///etc/passwd")]
    [InlineData("vbscript:x")]
    [InlineData("//evil.example/x")]
    [InlineData("/relative")]
    [InlineData("")]
    [InlineData("https://")]
    [InlineData("https://a b/")]
    public void Other_links_become_plain_encoded_text(string url)
    {
        var html = HtmlBlocks.Link(url, "<b>t</b>", "#0052CC");

        Assert.DoesNotContain("<a ", html);
        Assert.DoesNotContain("href", html);
        Assert.Contains("&lt;b&gt;t&lt;/b&gt;", html);
    }

    [Fact]
    public void Link_url_cannot_break_out_of_the_attribute()
    {
        var html = HtmlBlocks.Link("https://x.example/a\"onmouseover=\"alert(1)", "t", "#0052CC");

        Assert.DoesNotContain("\"onmouseover", html);
        Assert.Equal(1, html.Split("href=").Length - 1);
    }

    [Fact]
    public void Link_carries_its_color_both_ways()
    {
        var html = HtmlBlocks.Link("https://x.example/", "t", "#0052CC");

        Assert.Contains("color:#0052CC", html);
        Assert.Contains("<font color=\"#0052CC\"", html);
    }

    [Theory]
    [InlineData("#172B4D", true)]
    [InlineData("#abcdef", true)]
    [InlineData("#FFF", false)]
    [InlineData("red", false)]
    [InlineData("#12345G", false)]
    [InlineData("#172B4D;background:url(x)", false)]
    [InlineData("#172B4D\"", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Colors_are_only_rrggbb(string? color, bool valid)
    {
        Assert.Equal(valid, HtmlBlocks.IsColor(color));
    }

    [Fact]
    public void Colored_text_is_both_span_style_and_font_color()
    {
        var html = HtmlBlocks.Colored("a<b", "#006644");

        Assert.Contains("<span style=\"color:#006644\">", html);
        Assert.Contains("<font color=\"#006644\">", html);
        Assert.Contains("a&lt;b", html);
    }

    [Fact]
    public void A_bad_color_is_dropped_never_written()
    {
        var html = HtmlBlocks.Colored("t", "red;x:y\"><script>");

        Assert.DoesNotContain("red", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("style", html);
        Assert.Equal("t", html);
    }

    [Fact]
    public void Header_and_body_cells_are_both_td_with_color_on_the_cell_and_inside()
    {
        var head = HtmlBlocks.Cell("Key", "#DEEBFF", "#172B4D", header: true);
        var body = HtmlBlocks.Cell("A-1", "#FFFFFF", "#172B4D", header: false);

        foreach (var cell in new[] { head, body })
        {
            Assert.StartsWith("<td ", cell);
            Assert.DoesNotContain("<th", cell);
            Assert.Contains("color:#172B4D", cell);
            Assert.Contains("<font color=\"#172B4D\">", cell);
            Assert.Contains("<span style=\"color:#172B4D\">", cell);
        }

        Assert.Contains("background-color:#DEEBFF", head);
        Assert.Contains("bgcolor=\"#DEEBFF\"", head);
        Assert.Contains("<b>", head);
        Assert.DoesNotContain("<b>", body);
    }

    [Fact]
    public void Cell_content_is_markup_the_caller_built_and_is_not_encoded_twice()
    {
        var cell = HtmlBlocks.Cell(HtmlBlocks.Text("a&b"), "#FFFFFF", "#172B4D", header: false);

        Assert.Contains("a&amp;b", cell);
        Assert.DoesNotContain("&amp;amp;", cell);
    }

    [Fact]
    public void Output_uses_inline_styles_only()
    {
        var html = HtmlBlocks.Table([[HtmlBlocks.Cell("x", "#FFFFFF", "#172B4D", false)]], "#DFE1E6");

        Assert.DoesNotContain("<style", html);
        Assert.DoesNotContain("class=", html);
        Assert.DoesNotContain("<script", html);
        Assert.Contains("<table ", html);
        Assert.Contains("border-collapse:collapse", html);
        Assert.Contains("<tr>", html);
    }

    [Fact]
    public void A_checked_png_becomes_a_base64_image()
    {
        var html = HtmlBlocks.Image(Png, "<alt>");

        Assert.StartsWith("<img src=\"data:image/png;base64,", html);
        Assert.Contains(Convert.ToBase64String(Png), html);
        Assert.Contains("alt=\"&lt;alt&gt;\"", html);
    }

    [Fact]
    public void Gif_and_jpeg_are_recognized_by_content()
    {
        var gif = "GIF89a"u8.ToArray();
        var jpg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0 };

        Assert.Contains("data:image/gif;base64,", HtmlBlocks.Image(gif, "g"));
        Assert.Contains("data:image/jpeg;base64,", HtmlBlocks.Image(jpg, "j"));
    }

    [Fact]
    public void Svg_html_empty_and_oversized_images_give_the_alt_text()
    {
        var svg = "<svg xmlns='http://www.w3.org/2000/svg'><script>x</script></svg>"u8.ToArray();
        var html = "<html><script>x</script></html>"u8.ToArray();
        var big = new byte[Constants.MaxImageBytes + 1];
        Png.CopyTo(big, 0);
        var atLimit = new byte[Constants.MaxImageBytes];
        Png.CopyTo(atLimit, 0);

        foreach (var bad in new[] { svg, html, big, [], null! })
        {
            var result = HtmlBlocks.Image(bad, "Bug <1>");
            Assert.Equal("Bug &lt;1&gt;", result);
        }

        Assert.StartsWith("<img", HtmlBlocks.Image(atLimit, "ok"));
    }
}
