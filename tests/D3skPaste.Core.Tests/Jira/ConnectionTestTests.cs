using D3skPaste.Contracts;
using D3skPaste.Core.Jira;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Jira;

public class ConnectionTestTests
{
    private const string Token = "TOKEN-SECRET-7c1d";

    private static (ConnectionTest Test, FakeHttp Http) Make(JiraServer server, string? token = Token)
    {
        var http = new FakeHttp();
        var store = new InMemorySecretStore();
        if (token is not null)
        {
            store.Write(server.Id, token);
        }

        return (new ConnectionTest(new JiraTransport(http, store)), http);
    }

    // Relative to this source file, so it also works when the binaries are built outside the repository.
    private static string Fixture(string kind, string name, [System.Runtime.CompilerServices.CallerFilePath] string here = "") =>
        File.ReadAllText(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "fixtures", kind, name)));

    [Fact]
    public async Task Cloud_success_names_the_account()
    {
        var server = Samples.Cloud();
        var (test, http) = Make(server);
        http.Handler = _ => FakeHttp.Json(200, Fixture("jira-cloud/rest-api-3", "account.json"));

        var result = await test.TestAsync(server, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal("Sample User 1", result.Account);
        Assert.Contains("Sample User 1", result.Message);
        Assert.Null(result.Error);
        Assert.Equal("https://acme.atlassian.net/rest/api/3/myself", Assert.Single(http.Requests).Url.AbsoluteUri);
    }

    [Fact]
    public async Task Server_success_names_the_account_on_api_2_below_the_context_path()
    {
        var server = Samples.Server(baseUrl: "https://jira.example.com/jira");
        var (test, http) = Make(server);
        http.Handler = _ => FakeHttp.Json(200, Fixture("jira-server/10.3.29", "account.json"));

        var result = await test.TestAsync(server, CancellationToken.None);

        Assert.True(result.Ok);
        Assert.Equal("Sample User 1", result.Account);
        Assert.Equal("https://jira.example.com/jira/rest/api/2/myself", Assert.Single(http.Requests).Url.AbsoluteUri);
    }

    [Theory]
    [InlineData(401, ErrorCode.TokenRefused)]
    [InlineData(403, ErrorCode.TokenRefused)]
    [InlineData(404, ErrorCode.NotFound)]
    [InlineData(500, ErrorCode.BadResponse)]
    public async Task Http_failures_give_their_typed_message(int status, ErrorCode code)
    {
        var server = Samples.Cloud();
        var (test, http) = Make(server);
        http.Handler = _ => FakeHttp.Json(status, "{}");

        var result = await test.TestAsync(server, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Null(result.Account);
        Assert.Equal(code, result.Error!.Code);
        Assert.Equal(result.Error.Message, result.Message);
        Assert.False(string.IsNullOrWhiteSpace(result.Error.Action));
    }

    [Fact]
    public async Task Unreachable_server_gives_its_message()
    {
        var server = Samples.Cloud();
        var (test, http) = Make(server);
        http.Handler = _ => throw new AppException(ErrorCode.ServerUnreachable);

        var result = await test.TestAsync(server, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCode.ServerUnreachable, result.Error!.Code);
    }

    [Fact]
    public async Task Missing_token_http_without_opt_in_and_secret_store_failure_are_reported()
    {
        var server = Samples.Cloud();
        var (noToken, _) = Make(server, token: null);
        Assert.Equal(ErrorCode.TokenRefused, (await noToken.TestAsync(server, CancellationToken.None)).Error!.Code);

        var plain = Samples.Server(baseUrl: "http://jira.example.com");
        var (http, _) = Make(plain);
        Assert.Equal(ErrorCode.HttpNotAllowed, (await http.TestAsync(plain, CancellationToken.None)).Error!.Code);

        var fake = new FakeHttp();
        var store = new InMemorySecretStore { Failure = new AppException(ErrorCode.SecretStoreUnavailable) };
        var broken = new ConnectionTest(new JiraTransport(fake, store));
        Assert.Equal(ErrorCode.SecretStoreUnavailable, (await broken.TestAsync(server, CancellationToken.None)).Error!.Code);
        Assert.Empty(fake.Requests);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"displayName\":\"  \"}")]
    public async Task An_answer_without_an_account_is_a_bad_response(string body)
    {
        var server = Samples.Cloud();
        var (test, http) = Make(server);
        http.Handler = _ => FakeHttp.Json(200, body);

        var result = await test.TestAsync(server, CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Equal(ErrorCode.BadResponse, result.Error!.Code);
    }

    [Fact]
    public async Task The_token_is_never_in_the_result_even_when_the_server_echoes_it()
    {
        var server = Samples.Cloud();
        var (test, http) = Make(server);
        http.Handler = _ => FakeHttp.Json(400, "{\"errorMessages\":[\"bad " + Token + " here\"]}");

        var result = await test.TestAsync(server, CancellationToken.None);

        Assert.DoesNotContain(Token, result.Message);
        Assert.DoesNotContain(Token, result.Error!.Message + result.Error.Action);
        Assert.DoesNotContain(Token, result.ToString());
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed()
    {
        var server = Samples.Cloud();
        var (test, http) = Make(server);
        http.Handler = _ => throw new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => test.TestAsync(server, CancellationToken.None));
    }
}
