using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Jira.Transport;

public class JiraTransportTests
{
    private const string Token = "TOKEN-SECRET-9f3a";

    private static readonly JiraServer Cloud = new("c1", "Cloud", ServerKind.Cloud, "https://site.atlassian.net", "me@x.test", false, true);
    private static readonly JiraServer Dc = new("s1", "DC", ServerKind.Server, "https://jira.example/jira", null, false, false);

    private static (JiraTransport Transport, FakeHttp Http) Make(JiraServer server, string? token = Token)
    {
        var http = new FakeHttp();
        var store = new InMemorySecretStore();
        if (token is not null)
        {
            store.Write(server.Id, token);
        }

        return (new JiraTransport(http, store), http);
    }

    private static async Task<AppError> Fail(JiraTransport t, JiraServer s, string url = "/rest/api/2/serverInfo")
    {
        var ex = await Assert.ThrowsAsync<AppException>(() => t.GetJsonAsync(s, url, CancellationToken.None));
        return ex.Error;
    }

    [Fact]
    public async Task Cloud_sends_basic_email_and_token()
    {
        var (t, http) = Make(Cloud);
        http.Handler = _ => FakeHttp.Json(200, "{\"ok\":true}");

        using var doc = await t.GetJsonAsync(Cloud, "/rest/api/3/myself", CancellationToken.None);

        var req = Assert.Single(http.Requests);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("me@x.test:" + Token)), req.Headers["Authorization"]);
        Assert.Equal("https://site.atlassian.net/rest/api/3/myself", req.Url.AbsoluteUri);
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Server_sends_bearer_and_keeps_the_context_path_and_limits()
    {
        var (t, http) = Make(Dc);
        http.Handler = _ => FakeHttp.Json(200, "{}");

        using var _ = await t.GetJsonAsync(Dc, "/rest/api/2/search?jql=a%20b", CancellationToken.None);

        var req = Assert.Single(http.Requests);
        Assert.Equal("Bearer " + Token, req.Headers["Authorization"]);
        Assert.Equal("https://jira.example/jira/rest/api/2/search?jql=a%20b", req.Url.AbsoluteUri);
        Assert.Equal(Constants.JiraRequestTimeout, req.Timeout);
        Assert.Equal(Constants.JiraMaxAnswerBytes, req.MaxResponseBytes);
    }

    [Fact]
    public async Task Plain_http_is_refused_without_the_opt_in_and_sends_nothing()
    {
        var server = Dc with { BaseUrl = "http://jira.example/jira" };
        var (t, http) = Make(server);

        Assert.Equal(ErrorCode.HttpNotAllowed, (await Fail(t, server)).Code);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task Plain_http_works_with_the_opt_in()
    {
        var server = Dc with { BaseUrl = "http://jira.example", AllowHttp = true };
        var (t, http) = Make(server);
        http.Handler = _ => FakeHttp.Json(200, "{}");

        using var _ = await t.GetJsonAsync(server, "/rest/api/2/serverInfo", CancellationToken.None);

        Assert.Single(http.Requests);
    }

    [Theory]
    [InlineData("https://evil.test/rest/api/2/x")]
    [InlineData("//evil.test/rest/api/2/x")]
    [InlineData("rest/api/2/x")]
    [InlineData("/../other/x")]
    [InlineData("/%2e%2e/other/x")]
    public async Task A_url_leaving_the_server_is_refused_and_sends_nothing(string url)
    {
        var (t, http) = Make(Dc);

        var error = await Fail(t, Dc, url);

        Assert.Equal(ErrorCode.InvalidInput, error.Code);
        Assert.Empty(http.Requests);
    }

    [Theory]
    [InlineData(301)]
    [InlineData(302)]
    [InlineData(307)]
    public async Task A_redirect_is_not_followed(int status)
    {
        var (t, http) = Make(Cloud);
        http.Handler = _ => new HttpResponse(status, new Dictionary<string, string> { ["Location"] = "https://evil.test/" }, []);

        var error = await Fail(t, Cloud);

        Assert.Equal(ErrorCode.BadResponse, error.Code);
        Assert.Single(http.Requests);
        Assert.DoesNotContain("evil.test", error.Message);
    }

    [Theory]
    [InlineData("https://login.microsoftonline.com/tenant/oauth2/authorize?state=x", true)]
    [InlineData("https://acme.okta.com/login", true)]
    [InlineData("https://login.microsoftonline.com.evil.test/", false)]
    [InlineData("/jira/login.jsp", false)]
    public async Task A_redirect_to_a_sign_in_page_says_so_without_echoing_the_target(string location, bool signIn)
    {
        var (t, http) = Make(Dc);
        http.Handler = _ => new HttpResponse(302, new Dictionary<string, string> { ["Location"] = location }, []);

        var error = await Fail(t, Dc);

        Assert.Equal(ErrorCode.BadResponse, error.Code);
        Assert.Equal(signIn, error.Message.Contains("sign-in page", StringComparison.Ordinal));
        Assert.Equal(signIn, error.Action.Contains("VPN", StringComparison.Ordinal));
        Assert.DoesNotContain("microsoftonline", error.Message + error.Action, StringComparison.Ordinal);
        Assert.DoesNotContain("okta", error.Message + error.Action, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bad_request_carries_jiras_own_message()
    {
        var (t, http) = Make(Cloud);
        http.Handler = _ => FakeHttp.Json(400, "{\"errorMessages\":[\"Field 'foo' does not exist or you do not have permission to view it.\"],\"errors\":{}}");

        var error = await Fail(t, Cloud);

        Assert.Equal(ErrorCode.InvalidJql, error.Code);
        Assert.Contains("Field 'foo' does not exist", error.Message);
    }

    [Fact]
    public async Task Bad_request_with_errors_map_uses_its_values()
    {
        var (t, http) = Make(Dc);
        http.Handler = _ => FakeHttp.Json(400, "{\"errorMessages\":[],\"errors\":{\"jql\":\"Error in the JQL Query\"}}");

        Assert.Contains("Error in the JQL Query", (await Fail(t, Dc)).Message);
    }

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task Refused_token_is_typed(int status)
    {
        var (t, http) = Make(Cloud);
        http.Handler = _ => FakeHttp.Json(status, "{}");

        Assert.Equal(ErrorCode.TokenRefused, (await Fail(t, Cloud)).Code);
    }

    [Fact]
    public async Task Not_found_is_typed()
    {
        var (t, http) = Make(Cloud);
        http.Handler = _ => FakeHttp.Json(404, "{\"errorMessages\":[\"Issue does not exist\"]}");

        Assert.Equal(ErrorCode.NotFound, (await Fail(t, Cloud)).Code);
    }

    [Theory]
    [InlineData(500, "{}")]
    [InlineData(200, "<html>login</html>")]
    [InlineData(200, "")]
    public async Task Server_error_or_unreadable_answer_is_bad_response(int status, string body)
    {
        var (t, http) = Make(Cloud);
        http.Handler = _ => FakeHttp.Json(status, body);

        Assert.Equal(ErrorCode.BadResponse, (await Fail(t, Cloud)).Code);
    }

    [Theory]
    [InlineData(ErrorCode.ServerUnreachable)]
    [InlineData(ErrorCode.ResponseTooLarge)]
    public async Task Errors_of_the_http_seam_pass_through(ErrorCode code)
    {
        var (t, http) = Make(Cloud);
        http.Handler = _ => throw new AppException(code);

        Assert.Equal(code, (await Fail(t, Cloud)).Code);
    }

    [Fact]
    public async Task Missing_token_or_email_is_refused_without_a_request()
    {
        var (t, http) = Make(Cloud, token: null);
        Assert.Equal(ErrorCode.TokenRefused, (await Fail(t, Cloud)).Code);

        var noEmail = Cloud with { Email = " " };
        var (t2, _) = Make(noEmail);
        Assert.Equal(ErrorCode.TokenRefused, (await Fail(t2, noEmail)).Code);
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task No_error_holds_the_token_even_when_jira_echoes_it()
    {
        var (t, http) = Make(Cloud);
        http.Handler = _ => FakeHttp.Json(400, "{\"errorMessages\":[\"bad value " + Token + " in query\"]}");

        var error = await Fail(t, Cloud);

        Assert.DoesNotContain(Token, error.Message + error.Action);
        Assert.DoesNotContain(Token, error.ToString());
    }

    [Theory]
    [InlineData("cloud")]
    [InlineData("server")]
    [InlineData("url-encoded")]
    [InlineData("form-encoded")]
    public async Task No_error_holds_any_form_of_the_credentials_jira_echoes(string form)
    {
        const string Odd = "tok en/+&=9f3a";
        var server = form == "server" ? Dc : Cloud;
        var (t, http) = Make(server, Odd);
        var echoed = form switch
        {
            "url-encoded" => Uri.EscapeDataString(Odd),
            "form-encoded" => System.Net.WebUtility.UrlEncode(Odd),
            _ => JiraTransport.AuthorizationValue(server, Odd),
        };
        http.Handler = _ => FakeHttp.Json(400, "{\"errorMessages\":[\"Bad request " + echoed + " " + Odd + "\"]}");

        var message = (await Fail(t, server)).Message;

        Assert.DoesNotContain(Odd, message);
        Assert.DoesNotContain(Uri.EscapeDataString(Odd), message);
        Assert.DoesNotContain(System.Net.WebUtility.UrlEncode(Odd), message);
        Assert.DoesNotContain(echoed, message);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes("me@x.test:" + Odd))[8..^8], message);
        Assert.Contains("Bad request", message);
    }

    [Fact]
    public async Task A_long_message_is_cut()
    {
        var (t, http) = Make(Cloud);
        http.Handler = _ => FakeHttp.Json(400, "{\"errorMessages\":[\"" + new string('x', 5000) + "\"]}");

        Assert.True((await Fail(t, Cloud)).Message.Length < 600);
    }
}
