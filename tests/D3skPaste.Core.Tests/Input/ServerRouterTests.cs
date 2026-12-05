using D3skPaste.Contracts;
using D3skPaste.Core.Input;

namespace D3skPaste.Core.Tests.Input;

public class ServerRouterTests
{
    private static JiraServer S(string id, string url, bool isDefault = false) =>
        new(id, id, ServerKind.Server, url, null, false, isDefault);

    private static readonly JiraServer[] Servers =
    [
        S("cloud", "https://acme.atlassian.net", true),
        S("root", "https://jira.example"),
        S("ctx", "https://jira.example/jira"),
        S("deep", "https://jira.example/jira/team"),
        S("port", "http://dev.example:8080"),
    ];

    private static string Id(string? link, string? page = null) =>
        ServerRouter.Route(link, page, Servers).Server!.Id;

    [Theory]
    [InlineData("https://acme.atlassian.net/browse/A-1", "cloud")]
    [InlineData("HTTPS://ACME.atlassian.net:443/browse/A-1", "cloud")]
    [InlineData("https://jira.example/browse/A-1", "root")]
    [InlineData("https://jira.example/jira/browse/A-1", "ctx")]
    [InlineData("https://jira.example/jira", "ctx")]
    [InlineData("https://jira.example/jira/team/issues/?jql=x", "deep")]
    [InlineData("https://jira.example/jiraffe/browse/A-1", "root")]
    [InlineData("http://dev.example:8080/browse/A-1", "port")]
    public void Link_goes_to_exact_origin_and_longest_whole_segment_path(string url, string expected) =>
        Assert.Equal(expected, Id(url));

    [Theory]
    [InlineData("http://acme.atlassian.net/browse/A-1")]
    [InlineData("https://acme.atlassian.net:8443/browse/A-1")]
    [InlineData("http://dev.example/browse/A-1")]
    [InlineData("https://other.example/browse/A-1")]
    [InlineData("https://acme.atlassian.net.evil.example/browse/A-1")]
    public void Link_of_another_origin_is_an_unknown_server_even_with_a_default(string url)
    {
        var result = ServerRouter.Route(url, null, Servers);

        Assert.Null(result.Server);
        Assert.Equal(ErrorCode.UnknownServer, result.Error!.Code);
    }

    [Fact]
    public void Bare_input_uses_the_page_server_else_the_default()
    {
        Assert.Equal("ctx", Id(null, "https://jira.example/jira/secure/Dashboard.jspa"));
        Assert.Equal("cloud", Id("project = A", "https://unknown.example/x"));
        Assert.Equal("cloud", Id("A-1"));
    }

    [Fact]
    public void Bare_input_without_page_server_or_default_is_a_typed_error()
    {
        var result = ServerRouter.Route("A-1", "https://unknown.example/", [S("a", "https://a.example")]);

        Assert.Equal(ErrorCode.NoDefaultServer, result.Error!.Code);
        Assert.False(result.Ok);
    }
}
