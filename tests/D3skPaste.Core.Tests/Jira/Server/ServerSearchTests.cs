using System.Text.Json;
using System.Web;
using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Server;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Jira.Server;

public class ServerSearchTests
{
    private const string Token = "PAT-SECRET-77c1";

    private static readonly JiraServer Dc = new("s1", "DC", ServerKind.Server, "https://jira.example.com/jira", null, false, false);

    // Found from this source file, so the test also runs from a build folder outside the repository.
    private static string Fixture(string name, [System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "fixtures", "jira-server", "10.3.29", name));

    private static (ServerSearch Search, FakeHttp Http) Make()
    {
        var http = new FakeHttp();
        var store = new InMemorySecretStore();
        store.Write(Dc.Id, Token);
        return (new ServerSearch(new JiraTransport(http, store)), http);
    }

    private static async Task<AppError> Fail(ServerSearch s, JiraServer server, string jql = "project = X")
    {
        var ex = await Assert.ThrowsAsync<AppException>(() => s.SearchAsync(server, jql, CancellationToken.None));
        return ex.Error;
    }

    // A generated Server answer: the issues from startAt on, at most `page` of them, out of `total`.
    private static string Page(HttpRequest request, int total, int page)
    {
        var q = HttpUtility.ParseQueryString(request.Url.Query);
        var start = int.Parse(q["startAt"]!);
        var count = Math.Max(0, Math.Min(Math.Min(page, int.Parse(q["maxResults"]!)), total - start));
        var issues = Enumerable.Range(start, count).Select(i =>
            $"{{\"key\":\"G-{i + 1}\",\"fields\":{{\"summary\":\"s{i}\",\"issuetype\":{{\"name\":\"Task\"}},\"status\":{{\"name\":\"Open\",\"statusCategory\":{{\"key\":\"new\"}}}}}}}}");
        return $"{{\"startAt\":{start},\"maxResults\":{page},\"total\":{total},\"issues\":[{string.Join(",", issues)}]}}";
    }

    [Fact]
    public async Task Fixture_pages_are_read_with_startAt_and_the_context_path()
    {
        var (s, http) = Make();
        http.Handler = r => HttpUtility.ParseQueryString(r.Url.Query)["startAt"] switch
        {
            "0" => FakeHttp.Json(200, Fixture("search-page-1.json")),
            "2" => FakeHttp.Json(200, Fixture("search-page-2.json")),
            _ => FakeHttp.Json(200, Fixture("search-empty.json")),
        };

        // total in the fixture is 51953, so the walk continues until the empty page ends it.
        var result = await s.SearchAsync(Dc, "project = SAMPLE ORDER BY created", CancellationToken.None);

        Assert.Equal(["SAMPLE-1", "SAMPLE-2"], result.Issues.Select(i => i.Key).Take(2));
        Assert.Equal(4, result.Issues.Count);
        Assert.Equal(51953, result.Total);
        Assert.True(result.Cut);
        Assert.All(http.Requests, r =>
        {
            Assert.Equal("/jira/rest/api/2/search", r.Url.AbsolutePath);
            Assert.Equal("Bearer " + Token, r.Headers["Authorization"]);
        });
        Assert.Equal("project = SAMPLE ORDER BY created", HttpUtility.ParseQueryString(http.Requests[0].Url.Query)["jql"]);
        Assert.Equal(["0", "2", "4"], http.Requests.Select(r => HttpUtility.ParseQueryString(r.Url.Query)["startAt"]));
    }

    [Fact]
    public async Task First_fixture_issue_is_mapped()
    {
        var (s, http) = Make();
        http.Handler = r => HttpUtility.ParseQueryString(r.Url.Query)["startAt"] == "0"
            ? FakeHttp.Json(200, Fixture("search-page-1.json"))
            : FakeHttp.Json(200, Fixture("search-empty.json"));

        var issue = (await s.SearchAsync(Dc, "x = 1", CancellationToken.None)).Issues[0];

        Assert.Equal("SAMPLE-1", issue.Key);
        Assert.Equal("https://jira.example.com/jira/browse/SAMPLE-1", issue.Url);
        Assert.Equal("Sample summary with \"quotes\" & an ampersand", issue.Summary);
        Assert.Equal("Bug", issue.IssueType);
        Assert.Equal("Closed", issue.Status);
        Assert.Equal(StatusCategory.Done, issue.StatusCategory);
        Assert.Equal("Low", issue.Priority);
        Assert.NotNull(issue.Reporter);
        Assert.Equal(new DateTimeOffset(2025, 3, 3, 9, 9, 29, TimeSpan.Zero), issue.Updated);
        Assert.StartsWith("https://jira.example.com/", issue.IssueTypeIconUrl);
    }

    [Fact]
    public async Task Empty_answer_is_an_empty_result_not_cut()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, Fixture("search-empty.json"));

        var result = await s.SearchAsync(Dc, "project = NOPE", CancellationToken.None);

        Assert.Empty(result.Issues);
        Assert.Equal(0, result.Total);
        Assert.False(result.Cut);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task An_empty_page_ends_the_walk_even_when_total_promises_more()
    {
        var (s, http) = Make();
        http.Handler = r => FakeHttp.Json(200, Page(r, total: 10, page: 3).Replace("\"total\":10", "\"total\":999"));
        // pages of 3 until the data runs out at 10; the empty 4th page ends it
        var result = await s.SearchAsync(Dc, "x = 1", CancellationToken.None);

        Assert.Equal(10, result.Issues.Count);
        Assert.True(result.Cut);
        Assert.Equal(5, http.Requests.Count);
    }

    [Fact]
    public async Task List_is_cut_at_500_with_the_total()
    {
        var (s, http) = Make();
        http.Handler = r => FakeHttp.Json(200, Page(r, total: 1234, page: 100));

        var result = await s.SearchAsync(Dc, "x = 1", CancellationToken.None);

        Assert.Equal(Constants.MaxIssuesPerList, result.Issues.Count);
        Assert.Equal(1234, result.Total);
        Assert.True(result.Cut);
        Assert.Equal(5, http.Requests.Count);
    }

    [Fact]
    public async Task Exactly_500_is_not_cut()
    {
        var (s, http) = Make();
        http.Handler = r => FakeHttp.Json(200, Page(r, total: 500, page: 100));

        var result = await s.SearchAsync(Dc, "x = 1", CancellationToken.None);

        Assert.Equal(500, result.Issues.Count);
        Assert.False(result.Cut);
        Assert.Equal(500, result.Total);
    }

    [Fact]
    public async Task Invalid_jql_is_typed_with_jiras_message()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(400, Fixture("error-400-invalid-jql.json"));

        var error = await Fail(s, Dc, "= broken");

        Assert.Equal(ErrorCode.InvalidJql, error.Code);
        Assert.Contains("Expecting either a value", error.Message);
    }

    [Fact]
    public async Task Unknown_project_is_invalid_jql()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(400, Fixture("error-400-unknown-project.json"));

        Assert.Equal(ErrorCode.InvalidJql, (await Fail(s, Dc)).Code);
    }

    [Fact]
    public async Task Refused_token_is_typed()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(401, Fixture("error-401-anonymous.json"));

        Assert.Equal(ErrorCode.TokenRefused, (await Fail(s, Dc)).Code);
    }

    [Fact]
    public async Task A_page_that_is_not_a_search_answer_is_a_bad_response()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(200, "{\"nothing\":1}");

        Assert.Equal(ErrorCode.BadResponse, (await Fail(s, Dc)).Code);
    }

    [Fact]
    public async Task A_cloud_server_is_refused_before_any_request()
    {
        var (s, http) = Make();

        var error = await Fail(s, Samples.Cloud());

        Assert.Equal(ErrorCode.InvalidInput, error.Code);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Token_is_in_no_error_and_no_url()
    {
        var (s, http) = Make();
        http.Handler = _ => FakeHttp.Json(400, "{\"errorMessages\":[\"bad " + Token + "\"]}");

        var error = await Fail(s, Dc);

        Assert.DoesNotContain(Token, JsonSerializer.Serialize(error));
        Assert.DoesNotContain(Token, http.Requests[0].Url.AbsoluteUri);
    }
}
