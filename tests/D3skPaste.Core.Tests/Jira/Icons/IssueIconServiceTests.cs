using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Seams;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Jira.Icons;

public class IssueIconServiceTests
{
    private const string Token = "TOKEN-SECRET-9f3a";
    private const string IconUrl = "https://site.atlassian.net/rest/api/2/universal_avatar/view/type/issuetype/avatar/1";

    private static readonly JiraServer Cloud = new("c1", "Cloud", ServerKind.Cloud, "https://site.atlassian.net", "me@x.test", false, true);
    private static readonly JiraServer Dc = new("s1", "DC", ServerKind.Server, "https://jira.example.com/jira", null, false, false);

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private static readonly byte[] Gif = [.. "GIF89a"u8, 1, 2];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2];

    private static HttpResponse Image(byte[] body, int status = 200, string contentType = "image/png") =>
        new(status, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Content-Type"] = contentType }, body);

    private static (IssueIconService Service, FakeHttp Http) Make(JiraServer server, string? token = Token)
    {
        var http = new FakeHttp();
        var store = new InMemorySecretStore();
        if (token is not null)
        {
            store.Write(server.Id, token);
        }

        return (new IssueIconService(http, store), http);
    }

    [Theory]
    [InlineData("png")]
    [InlineData("gif")]
    [InlineData("jpeg")]
    public async Task Png_gif_and_jpeg_come_back_as_base64_typed_by_content(string kind)
    {
        var (service, http) = Make(Cloud);
        var body = kind switch { "png" => Png, "gif" => Gif, _ => Jpeg };
        // the declared type lies: the bytes decide
        http.Handler = _ => Image(body, contentType: "text/html");

        var icon = await service.GetAsync(Cloud, IconUrl, CancellationToken.None);

        Assert.NotNull(icon);
        Assert.Equal("image/" + kind, icon.MimeType);
        Assert.Equal(Convert.ToBase64String(body), icon.Base64);
    }

    [Fact]
    public async Task Cloud_icon_is_fetched_with_basic_auth_and_the_image_limit()
    {
        var (service, http) = Make(Cloud);
        http.Handler = _ => Image(Png);

        await service.GetAsync(Cloud, IconUrl, CancellationToken.None);

        var req = Assert.Single(http.Requests);
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("me@x.test:" + Token)), req.Headers["Authorization"]);
        Assert.Equal(IconUrl, req.Url.AbsoluteUri);
        Assert.Equal(Constants.MaxImageBytes, req.MaxResponseBytes);
        Assert.Equal(Constants.JiraRequestTimeout, req.Timeout);
    }

    [Fact]
    public async Task Server_icon_is_fetched_with_bearer()
    {
        var (service, http) = Make(Dc);
        http.Handler = _ => Image(Png);

        var icon = await service.GetAsync(Dc, "https://jira.example.com/jira/secure/viewavatar?avatarId=1", CancellationToken.None);

        Assert.NotNull(icon);
        Assert.Equal("Bearer " + Token, Assert.Single(http.Requests).Headers["Authorization"]);
    }

    [Theory]
    [InlineData("https://evil.example.net/a.png")]
    [InlineData("https://site.atlassian.net.evil.example.net/a.png")]
    [InlineData("https://site.atlassian.net:8443/a.png")]
    [InlineData("http://site.atlassian.net/a.png")]
    [InlineData("https://user:pw@site.atlassian.net/a.png")]
    [InlineData("//evil.example.net/a.png")]
    [InlineData("/rest/api/2/a.png")]
    [InlineData("data:image/png;base64,iVBORw0KGgo=")]
    [InlineData("file:///c:/Example/a.png")]
    [InlineData("not a url")]
    [InlineData("")]
    [InlineData(null)]
    public async Task Another_origin_or_a_odd_url_gets_no_request_and_no_icon(string? url)
    {
        var (service, http) = Make(Cloud);
        http.Handler = _ => Image(Png);

        Assert.Null(await service.GetAsync(Cloud, url, CancellationToken.None));
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task A_redirect_is_not_followed_and_the_token_goes_nowhere_else()
    {
        var (service, http) = Make(Cloud);
        http.Handler = req => req.Url.Host == "site.atlassian.net"
            ? new HttpResponse(302, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Location"] = "https://evil.example.net/a.png" }, [])
            : Image(Png);

        Assert.Null(await service.GetAsync(Cloud, IconUrl, CancellationToken.None));
        var req = Assert.Single(http.Requests);
        Assert.Equal("site.atlassian.net", req.Url.Host);
    }

    [Fact]
    public async Task Plain_http_needs_the_servers_opt_in()
    {
        var plain = Dc with { BaseUrl = "http://jira.example.com/jira" };
        var (service, http) = Make(plain);
        http.Handler = _ => Image(Png);

        Assert.Null(await service.GetAsync(plain, "http://jira.example.com/jira/a.png", CancellationToken.None));
        Assert.Empty(http.Requests);

        var allowed = plain with { AllowHttp = true };
        Assert.NotNull(await service.GetAsync(allowed, "http://jira.example.com/jira/a.png", CancellationToken.None));
    }

    [Fact]
    public async Task Svg_html_and_unknown_bytes_give_no_icon()
    {
        var (service, http) = Make(Cloud);
        foreach (var body in new[] { "<svg xmlns='http://www.w3.org/2000/svg'/>", "<html></html>", "", "GIF" })
        {
            http.Handler = _ => Image(Encoding.UTF8.GetBytes(body), contentType: "image/png");
            Assert.Null(await service.GetAsync(Cloud, IconUrl + "?" + body.Length, CancellationToken.None));
        }
    }

    [Fact]
    public async Task Over_the_limit_or_a_failed_answer_gives_no_icon()
    {
        var (service, http) = Make(Cloud);
        http.Handler = _ => Image([.. Png, .. new byte[Constants.MaxImageBytes]]);
        Assert.Null(await service.GetAsync(Cloud, IconUrl + "?big", CancellationToken.None));

        foreach (var status in new[] { 401, 403, 404, 500 })
        {
            http.Handler = _ => Image(Png, status);
            Assert.Null(await service.GetAsync(Cloud, IconUrl + "?s" + status, CancellationToken.None));
        }

        http.Handler = _ => throw new AppException(ErrorCode.ServerUnreachable);
        Assert.Null(await service.GetAsync(Cloud, IconUrl + "?down", CancellationToken.None));
        http.Handler = _ => throw new AppException(ErrorCode.ResponseTooLarge);
        Assert.Null(await service.GetAsync(Cloud, IconUrl + "?huge", CancellationToken.None));
    }

    [Fact]
    public async Task No_stored_token_means_no_request()
    {
        var (service, http) = Make(Cloud, token: null);
        http.Handler = _ => Image(Png);

        Assert.Null(await service.GetAsync(Cloud, IconUrl, CancellationToken.None));
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task A_cloud_server_without_an_email_sends_nothing()
    {
        var noEmail = Cloud with { Email = null };
        var (service, http) = Make(noEmail);
        http.Handler = _ => Image(Png);

        Assert.Null(await service.GetAsync(noEmail, IconUrl, CancellationToken.None));
        Assert.Empty(http.Requests);
    }

    [Fact]
    public async Task One_fetch_per_url_for_the_run_even_after_a_failure()
    {
        var (service, http) = Make(Cloud);
        http.Handler = _ => Image(Png);

        var first = await service.GetAsync(Cloud, IconUrl, CancellationToken.None);
        var second = await service.GetAsync(Cloud, IconUrl, CancellationToken.None);
        Assert.Same(first, second);
        Assert.Single(http.Requests);

        http.Handler = _ => Image(Png, 500);
        await service.GetAsync(Cloud, IconUrl + "?x", CancellationToken.None);
        await service.GetAsync(Cloud, IconUrl + "?x", CancellationToken.None);
        Assert.Equal(2, http.Requests.Count);
    }

    [Fact]
    public async Task Cancellation_is_not_cached_and_reaches_the_caller()
    {
        var (service, http) = Make(Cloud);
        http.Handler = _ => throw new OperationCanceledException();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetAsync(Cloud, IconUrl, CancellationToken.None));

        http.Handler = _ => Image(Png);
        Assert.NotNull(await service.GetAsync(Cloud, IconUrl, CancellationToken.None));
    }

    [Fact]
    public async Task The_cache_is_per_server()
    {
        var other = Cloud with { Id = "c2" };
        var http = new FakeHttp { Handler = _ => Image(Png) };
        var store = new InMemorySecretStore();
        store.Write("c1", Token);
        store.Write("c2", Token);
        var service = new IssueIconService(http, store);

        await service.GetAsync(Cloud, IconUrl, CancellationToken.None);
        await service.GetAsync(other, IconUrl, CancellationToken.None);

        Assert.Equal(2, http.Requests.Count);
    }
}
