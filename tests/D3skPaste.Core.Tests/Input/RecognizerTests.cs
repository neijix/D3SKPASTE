using D3skPaste.Contracts;
using D3skPaste.Core.Input;

namespace D3skPaste.Core.Tests.Input;

public class RecognizerTests
{
    [Theory]
    [InlineData("https://site.atlassian.net/browse/ABC-1", "ABC-1")]
    [InlineData("https://site.atlassian.net/browse/ABC-1/", "ABC-1")]
    [InlineData("  https://site.atlassian.net/browse/ABC-12?focusedCommentId=5#c  \n", "ABC-12")]
    [InlineData("https://jira.example:8443/jira/browse/proj_2-7", "PROJ_2-7")]
    [InlineData("https://jira.example/a/b/browse/ABC-1/extra", "ABC-1")]
    public void Issue_link_becomes_a_key_query(string text, string key)
    {
        var result = Recognizer.Recognize(text);

        Assert.Equal(InputKind.Issue, result.Kind);
        Assert.Equal(key, result.IssueKey);
        Assert.Equal($"key = {key}", result.Jql);
        Assert.Null(result.FilterId);
        Assert.Equal(text.Trim(), result.SourceUrl);
    }

    [Theory]
    [InlineData("ABC-1", "ABC-1")]
    [InlineData("  abc-42 ", "ABC-42")]
    public void Bare_key_is_that_issue_without_a_source(string text, string key)
    {
        var result = Recognizer.Recognize(text);

        Assert.Equal(InputKind.Issue, result.Kind);
        Assert.Equal($"key = {key}", result.Jql);
        Assert.Equal(key, result.IssueKey);
        Assert.Null(result.SourceUrl);
    }

    [Theory]
    [InlineData("https://x.example/issues/?filter=10042")]
    [InlineData("https://x.example/issues?filter=10042")]
    [InlineData("https://x.example/jira/issues/?filter=10042&foo=1#frag")]
    public void Filter_link_becomes_a_filter_query(string url)
    {
        var result = Recognizer.Recognize(url);

        Assert.Equal(InputKind.Filter, result.Kind);
        Assert.Equal("filter = 10042", result.Jql);
        Assert.Equal("10042", result.FilterId);
        Assert.Null(result.IssueKey);
        Assert.Equal(url, result.SourceUrl);
    }

    [Theory]
    [InlineData("https://x.example/issues/?jql=project%20%3D%20ABC%20AND%20status%20%3D%20Open", "project = ABC AND status = Open")]
    [InlineData("https://x.example/issues/?jql=project+%3D+ABC", "project = ABC")]
    [InlineData("https://x.example/issues/?jql=assignee%20%3D%20%22Zo%C3%AB%20B%22%20ORDER%20BY%20created%20DESC", "assignee = \"Zoë B\" ORDER BY created DESC")]
    [InlineData("https://x.example/issues/?foo=1&jql=a%3Db%26c&bar=2", "a=b&c")]
    public void Jql_link_is_percent_decoded(string url, string jql)
    {
        var result = Recognizer.Recognize(url);

        Assert.Equal(InputKind.Jql, result.Kind);
        Assert.Equal(jql, result.Jql);
        Assert.Null(result.FilterId);
        Assert.Equal(url, result.SourceUrl);
    }

    [Theory]
    [InlineData("filter=7&jql=status%20%3D%20Open", "filter = 7 AND (status = Open)")]
    [InlineData("jql=status%20%3D%20Open&filter=7", "filter = 7 AND (status = Open)")]
    [InlineData("filter=7&jql=status%20%3D%20Open%20ORDER%20BY%20created%20DESC", "filter = 7 AND (status = Open) ORDER BY created DESC")]
    [InlineData("filter=7&jql=ORDER%20BY%20created%20DESC", "filter = 7 ORDER BY created DESC")]
    [InlineData("filter=7&jql=%20order%20by%20key", "filter = 7 order by key")]
    [InlineData("filter=7&jql=", "filter = 7")]
    [InlineData("filter=7&jql=summary%20~%20%22order%20by%20x%22", "filter = 7 AND (summary ~ \"order by x\")")]
    public void Filter_with_jql_keeps_the_order_by_last(string query, string expected)
    {
        var result = Recognizer.Recognize("https://x.example/issues/?" + query);

        Assert.Equal(InputKind.Filter, result.Kind);
        Assert.Equal(expected, result.Jql);
        Assert.Equal("7", result.FilterId);
    }

    [Theory]
    [InlineData("project = ABC AND status = Open")]
    [InlineData("  status in (Open, \"In Progress\") ORDER BY created ")]
    [InlineData("assignee is EMPTY")]
    [InlineData("assignee IS NOT EMPTY")]
    [InlineData("summary ~ \"x y\"")]
    [InlineData("priority>=High")]
    [InlineData("project != ABC")]
    [InlineData("cf[10010] = 5")]
    [InlineData("\"Epic Link\" = ABC-1")]
    [InlineData("(project = ABC) OR (project = DEF)")]
    [InlineData("NOT status = Done")]
    [InlineData("status changed after -1d")]
    [InlineData("labels not in (a, b)")]
    public void Bare_jql_needs_a_field_and_an_operator(string text)
    {
        var result = Recognizer.Recognize(text);

        Assert.Equal(InputKind.Jql, result.Kind);
        Assert.Equal(text.Trim(), result.Jql);
        Assert.Null(result.SourceUrl);
        Assert.Null(result.IssueKey);
        Assert.Null(result.FilterId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n\t")]
    [InlineData("hello")]
    [InlineData("ABC")]
    [InlineData("ABC-")]
    [InlineData("ABC-1 ABC-2")]
    [InlineData("project")]
    [InlineData("=")]
    [InlineData("= ABC")]
    [InlineData("ORDER BY created")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://x.example/browse/ABC-1")]
    [InlineData("file:///etc/passwd")]
    [InlineData("data:text/html,<b>x</b>")]
    [InlineData("mailto:a@b.c")]
    [InlineData("https://user:secret@x.example/browse/ABC-1")]
    [InlineData("https://user@x.example/browse/ABC-1")]
    [InlineData("https://x.example/")]
    [InlineData("https://x.example/browse/")]
    [InlineData("https://x.example/browse/notakey")]
    [InlineData("https://x.example/issues/")]
    [InlineData("https://x.example/issues/?filter=abc")]
    [InlineData("https://x.example/issues/?filter=12x")]
    [InlineData("https://x.example/issues/?jql=")]
    [InlineData("https://x.example/issues/?jql=hello")]
    [InlineData("https://x.example/dashboard.jspa")]
    [InlineData("https://x.example/browse/ABC-1 and more")]
    [InlineData("http://")]
    public void Anything_else_is_refused_with_a_reason(string? text)
    {
        var ok = Recognizer.TryRecognize(text, out var input, out var error);

        Assert.False(ok);
        Assert.Null(input);
        Assert.NotNull(error);
        Assert.Equal(ErrorCode.InvalidInput, error.Code);
        var thrown = Assert.Throws<AppException>(() => Recognizer.Recognize(text));
        Assert.Equal(ErrorCode.InvalidInput, thrown.Error.Code);
    }

    [Fact]
    public void A_refusal_names_what_was_wrong_and_never_echoes_credentials()
    {
        Recognizer.TryRecognize("https://user:secret@x.example/browse/ABC-1", out _, out var credentials);
        Recognizer.TryRecognize("ftp://x.example/browse/ABC-1", out _, out var scheme);
        Recognizer.TryRecognize("", out _, out var empty);

        Assert.DoesNotContain("secret", credentials!.Message, StringComparison.Ordinal);
        Assert.Contains("password", credentials.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("http", scheme!.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("empty", empty!.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_filter_in_the_path_style_of_an_issue_link_still_prefers_the_issue()
    {
        var result = Recognizer.Recognize("https://x.example/browse/ABC-1?filter=5");

        Assert.Equal(InputKind.Issue, result.Kind);
        Assert.Equal("key = ABC-1", result.Jql);
    }
}
