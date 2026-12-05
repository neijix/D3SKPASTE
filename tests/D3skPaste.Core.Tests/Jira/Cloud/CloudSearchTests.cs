using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Cloud;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Jira.Cloud;

public class CloudSearchTests
{
    private static readonly JiraServer Server = Samples.Cloud("c1", "https://example.atlassian.net");

    private static string Sample(string name) =>
        File.ReadAllText(Path.Combine(RepoPaths.Fixtures, "jira-cloud", "rest-api-3", name));

    private static (CloudSearch Search, FakeHttp Http) Make()
    {
        var http = new FakeHttp();
        var store = new InMemorySecretStore();
        store.Write(Server.Id, "tok");
        return (new CloudSearch(new JiraTransport(http, store)), http);
    }

    private static string PageOf(int count, int from, string? token)
    {
        var issues = Enumerable.Range(from, count).Select(i =>
            $"{{\"key\":\"DEMO-{i}\",\"fields\":{{\"summary\":\"S{i}\"}}}}");
        var next = token is null ? "\"isLast\":true" : $"\"nextPageToken\":\"{token}\",\"isLast\":false";
        return $"{{\"issues\":[{string.Join(",", issues)}],{next}}}";
    }

    private static string Query(HttpRequest r, string name) =>
        System.Web.HttpUtility.ParseQueryString(r.Url.Query)[name] ?? "";

    [Fact]
    public async Task Reads_the_fields_of_a_recorded_page()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, Sample("search-page-1.json").Replace("\"isLast\": false", "\"isLast\": true"));

        var result = await s.SearchAsync(Server, "project = DEMO", CancellationToken.None);

        var issue = result.Issues[0];
        Assert.Equal("DEMO-1", issue.Key);
        Assert.Equal("https://example.atlassian.net/browse/DEMO-1", issue.Url);
        Assert.Equal("Sample summary with \"quotes\" & an ampersand", issue.Summary);
        Assert.Equal("Bug", issue.IssueType);
        Assert.StartsWith("https://example.atlassian.net/", issue.IssueTypeIconUrl);
        Assert.Equal("Done", issue.Status);
        Assert.Equal(StatusCategory.Done, issue.StatusCategory);
        Assert.Equal("Sample User 2", issue.Assignee);
        Assert.Equal("Sample User 1", issue.Reporter);
        Assert.Equal(new DateTimeOffset(2025, 2, 24, 3, 19, 38, 303, TimeSpan.FromHours(-6)), issue.Updated);
        Assert.False(result.Cut);
        Assert.Null(result.Total);
    }

    [Fact]
    public async Task Uses_the_search_jql_endpoint_with_the_query_and_fields()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, Sample("search-empty.json"));

        var result = await s.SearchAsync(Server, "project = \"A&B\" ORDER BY key", CancellationToken.None);

        Assert.Empty(result.Issues);
        var req = Assert.Single(http.Requests);
        Assert.Equal("/rest/api/3/search/jql", req.Url.AbsolutePath);
        Assert.Equal("project = \"A&B\" ORDER BY key", Query(req, "jql"));
        Assert.Contains("summary", Query(req, "fields"));
        Assert.Contains("status", Query(req, "fields"));
        Assert.Equal(Constants.JiraPageSize.ToString(), Query(req, "maxResults"));
        Assert.Equal("", Query(req, "nextPageToken"));
    }

    [Fact]
    public async Task Follows_the_page_token_until_the_last_page()
    {
        var (s, http) = Make();
        http.Handler = r => Query(r, "nextPageToken") switch
        {
            "" => FakeHttp.Json(200, PageOf(2, 1, "t2")),
            "t2" => FakeHttp.Json(200, PageOf(1, 3, null)),
            _ => FakeHttp.Json(404, "{}"),
        };

        var result = await s.SearchAsync(Server, "x = y", CancellationToken.None);

        Assert.Equal(["DEMO-1", "DEMO-2", "DEMO-3"], result.Issues.Select(i => i.Key));
        Assert.Equal(2, http.Requests.Count);
        Assert.False(result.Cut);
    }

    [Fact]
    public async Task Stops_at_the_cap_and_says_it_was_cut_without_a_total()
    {
        var (s, http) = Make();
        http.Handler = r =>
        {
            var n = Query(r, "nextPageToken") is { Length: > 0 } t ? int.Parse(t) : 0;
            return FakeHttp.Json(200, PageOf(100, n * 100, "" + (n + 1)));
        };

        var result = await s.SearchAsync(Server, "x = y", CancellationToken.None);

        Assert.Equal(Constants.MaxIssuesPerList, result.Issues.Count);
        Assert.True(result.Cut);
        Assert.Null(result.Total);
        Assert.Equal(5, http.Requests.Count);
    }

    [Fact]
    public async Task Exactly_the_cap_on_the_last_page_is_not_cut()
    {
        var (s, http) = Make();
        http.Handler = r =>
        {
            var n = Query(r, "nextPageToken") is { Length: > 0 } t ? int.Parse(t) : 0;
            return FakeHttp.Json(200, PageOf(100, n * 100, n == 4 ? null : "" + (n + 1)));
        };

        var result = await s.SearchAsync(Server, "x = y", CancellationToken.None);

        Assert.Equal(500, result.Issues.Count);
        Assert.False(result.Cut);
    }

    [Fact]
    public async Task A_repeated_page_token_ends_without_a_loop()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, Sample("search-page-2.json"));

        var result = await s.SearchAsync(Server, "x = y", CancellationToken.None);

        Assert.True(http.Requests.Count <= 3);
        Assert.NotEmpty(result.Issues);
        Assert.True(result.Cut);
        Assert.Null(result.Total);
    }

    [Fact]
    public async Task A_missing_token_on_a_not_last_page_ends_the_search()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, "{\"issues\":[{\"key\":\"DEMO-1\",\"fields\":{}}],\"isLast\":false}");

        var result = await s.SearchAsync(Server, "x = y", CancellationToken.None);

        Assert.Single(http.Requests);
        Assert.Single(result.Issues);
        Assert.True(result.Cut);
        Assert.Null(result.Total);
    }

    [Theory]
    [InlineData("\"isLast\":true")]
    [InlineData("\"x\":1")]
    public async Task A_missing_token_with_isLast_true_or_absent_is_not_cut(string tail)
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, "{\"issues\":[{\"key\":\"DEMO-1\",\"fields\":{}}]," + tail + "}");

        var result = await s.SearchAsync(Server, "x = y", CancellationToken.None);

        Assert.Single(result.Issues);
        Assert.False(result.Cut);
    }

    [Fact]
    public async Task Missing_optional_fields_are_null()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, "{\"issues\":[{\"key\":\"DEMO-9\",\"fields\":{\"assignee\":null}}],\"isLast\":true}");

        var issue = Assert.Single((await s.SearchAsync(Server, "x = y", CancellationToken.None)).Issues);

        Assert.Null(issue.Assignee);
        Assert.Null(issue.Priority);
        Assert.Null(issue.Updated);
        Assert.Null(issue.IssueTypeIconUrl);
        Assert.Equal(StatusCategory.Unknown, issue.StatusCategory);
    }

    [Fact]
    public async Task An_icon_on_another_origin_is_dropped()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200,
            "{\"issues\":[{\"key\":\"D-1\",\"fields\":{\"issuetype\":{\"name\":\"Bug\",\"iconUrl\":\"https://evil.example/i.png\"}}}],\"isLast\":true}");

        var issue = Assert.Single((await s.SearchAsync(Server, "x = y", CancellationToken.None)).Issues);

        Assert.Null(issue.IssueTypeIconUrl);
    }

    [Fact]
    public async Task Invalid_jql_carries_jiras_message()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(400, Sample("error-400-invalid-jql.json"));

        var ex = await Assert.ThrowsAsync<AppException>(() => s.SearchAsync(Server, "=", CancellationToken.None));

        Assert.Equal(ErrorCode.InvalidJql, ex.Error.Code);
        Assert.Contains("Error in JQL Query", ex.Error.Message);
    }

    [Fact]
    public async Task A_refused_token_is_typed()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(401, Sample("error-401-unauthorized.json"));

        var ex = await Assert.ThrowsAsync<AppException>(() => s.SearchAsync(Server, "x = y", CancellationToken.None));

        Assert.Equal(ErrorCode.TokenRefused, ex.Error.Code);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"issues\":{}}")]
    [InlineData("{\"issues\":[{\"fields\":{}}],\"isLast\":true}")]
    public async Task An_answer_of_the_wrong_shape_is_a_bad_response(string body)
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, body);

        var ex = await Assert.ThrowsAsync<AppException>(() => s.SearchAsync(Server, "x = y", CancellationToken.None));

        Assert.Equal(ErrorCode.BadResponse, ex.Error.Code);
    }

    [Fact]
    public async Task An_empty_page_ends_the_search_even_with_a_fresh_token()
    {
        var (s, http) = Make();
        var n = 0;
        http.Handler = _ => FakeHttp.Json(200, PageOf(n == 0 ? 2 : 0, 1, "t" + n++));

        var result = await s.SearchAsync(Server, "project = DEMO", CancellationToken.None);

        Assert.Equal(2, result.Issues.Count);
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public async Task An_empty_page_with_a_token_and_no_is_last_is_reported_cut()
    {
        var (s, http) = Make();
        var n = 0;
        http.Handler = _ => FakeHttp.Json(200, n++ == 0
            ? PageOf(2, 1, null).Replace("\"isLast\":true", "\"nextPageToken\":\"t0\"")
            : "{\"issues\":[],\"nextPageToken\":\"t1\"}");

        var result = await s.SearchAsync(Server, "project = DEMO", CancellationToken.None);

        Assert.Equal(2, result.Issues.Count);
        Assert.True(result.Cut);
    }

    [Fact]
    public async Task An_ordinary_last_page_is_not_cut_with_or_without_is_last()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, "{\"issues\":[{\"key\":\"DEMO-1\",\"fields\":{\"summary\":\"S\"}}]}");

        Assert.False((await s.SearchAsync(Server, "project = DEMO", CancellationToken.None)).Cut);

        http.Handler = _ => FakeHttp.Json(200, PageOf(1, 1, null));

        Assert.False((await s.SearchAsync(Server, "project = DEMO", CancellationToken.None)).Cut);
    }
}
