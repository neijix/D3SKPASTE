using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Hosting;
using D3skPaste.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace D3skPaste.Web.Tests.Hosting;

/// <summary>AC5, AC6: one loopback origin, pages with route fallback, typed errors, nothing sensitive logged.</summary>
public class PageHostTests
{
    private static readonly string Host = $"127.0.0.1:{Identity.Current.Port}";

    [Fact]
    public async Task Pages_are_served_with_the_csp_and_a_route_without_extension_gets_index()
    {
        using var rig = await Rig.StartAsync(Pages(("index.html", "<p>home</p>"), ("app.js", "go()")));

        var home = await rig.Get("/");
        var route = await rig.Get("/servers/new");
        var script = await rig.Get("/app.js");

        Assert.Equal("<p>home</p>", await home.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("<p>home</p>", await route.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("go()", await script.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("text/html", home.Content.Headers.ContentType!.MediaType);
        Assert.Contains("javascript", script.Content.Headers.ContentType!.MediaType, StringComparison.Ordinal);
        Assert.Equal("nosniff", script.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal(
            SessionModule.ContentSecurityPolicy,
            Assert.Single(route.Headers.GetValues("Content-Security-Policy")));
    }

    [Fact]
    public async Task A_missing_file_with_an_extension_and_a_traversal_are_404_never_index()
    {
        var pages = Pages(("index.html", "<p>home</p>"));
        var root = ((PhysicalFileProvider)pages.Files).Root;
        File.WriteAllText(Path.Combine(Directory.GetParent(root.TrimEnd(Path.DirectorySeparatorChar))!.FullName, "secret.txt"), "no");
        using var rig = await Rig.StartAsync(pages);

        foreach (var path in new[] { "/missing.js", "/..%2fsecret.txt", "/%2e%2e/secret.txt", "/a%5cb.txt" })
        {
            var response = await rig.Get(path);
            Assert.NotEqual("no", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await rig.Get("/missing.js")).StatusCode);
    }

    [Fact]
    public async Task Without_page_files_a_page_path_is_404_and_a_write_is_405()
    {
        using var rig = await Rig.StartAsync(null);

        var page = await rig.Get("/");
        var write = await rig.Send(HttpMethod.Post, "/anything");

        Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, write.StatusCode);
    }

    [Theory]
    [InlineData("/api")]
    [InlineData("/api/")]
    [InlineData("/api/nothing/here")]
    public async Task An_unknown_api_path_is_a_404_problem_never_the_page(string path)
    {
        using var rig = await Rig.StartAsync(Pages(("index.html", "<p>home</p>")));
        var (cookie, secret) = await rig.SignIn();

        var response = await rig.Get(path, cookie, secret);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains(nameof(ErrorCode.UnknownAction), body, StringComparison.Ordinal);
        Assert.DoesNotContain("<p>", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_path_with_a_wrong_host_is_refused_like_the_api()
    {
        using var rig = await Rig.StartAsync(Pages(("index.html", "<p>home</p>")));

        var response = await rig.Get("/", host: "evil.example:80");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task An_unhandled_error_is_a_problem_without_a_stack_and_the_log_holds_only_the_type()
    {
        var logs = new CapturingLogs();
        using var rig = await Rig.StartAsync(
            new PageAssets(new ThrowingFiles()),
            builder => builder.Logging.AddProvider(logs));

        var response = await rig.Get("/boom");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains(nameof(ErrorCode.Internal), body, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET-123", body, StringComparison.Ordinal);
        Assert.DoesNotContain("line 9", body, StringComparison.Ordinal);
        Assert.Contains(logs.Lines, line => line.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Lines, line => line.Contains("SECRET-123", StringComparison.Ordinal) || line.Contains(" at ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_host_listens_on_the_ipv4_loopback_only_and_a_taken_port_is_a_typed_error()
    {
        using var app = PageHost.Build(null, port: 0);
        await PageHost.StartAsync(app, TestContext.Current.CancellationToken);
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses;
        var address = new Uri(Assert.Single(addresses));
        Assert.Equal("127.0.0.1", address.Host);

        using var second = PageHost.Build(null, port: address.Port);
        var error = await Assert.ThrowsAsync<AppException>(() => PageHost.StartAsync(second, TestContext.Current.CancellationToken));

        Assert.Equal(ErrorCode.PortInUse, error.Error.Code);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public void The_default_port_is_the_identitys()
    {
        Assert.Equal(Identity.Current.Port, LoopbackBinding.DefaultPort);
    }

    private static PageAssets Pages(params (string Name, string Content)[] files)
    {
        var root = Directory.CreateDirectory(Path.Combine(Directory.CreateTempSubdirectory("d3skpaste-pages-").FullName, "site")).FullName;
        foreach (var (name, content) in files)
        {
            File.WriteAllText(Path.Combine(root, name), content);
        }

        return new PageAssets(new PhysicalFileProvider(root));
    }

    private sealed class ThrowingFiles : IFileProvider
    {
        public IFileInfo GetFileInfo(string subpath) => throw new InvalidOperationException("SECRET-123 in /a/b.cs:line 9");

        public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

        public Microsoft.Extensions.Primitives.IChangeToken Watch(string filter) => NullChangeToken.Singleton;
    }

    private sealed class CapturingLogs : ILoggerProvider, ILogger
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (_lines)
                {
                    return [.. _lines];
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => this;

        public void Dispose()
        {
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_lines)
            {
                _lines.Add(formatter(state, exception) + (exception is null ? string.Empty : "\n" + exception));
            }
        }
    }

    private sealed class Rig : IDisposable
    {
        private readonly WebApplication _app;

        private Rig(WebApplication app)
        {
            _app = app;
            Client = app.GetTestClient();
        }

        public HttpClient Client { get; }

        public static async Task<Rig> StartAsync(PageAssets? pages, Action<WebApplicationBuilder>? configure = null)
        {
            var app = PageHost.Build(pages, 0, builder =>
            {
                builder.WebHost.UseTestServer();
                configure?.Invoke(builder);
            });
            await app.StartAsync(TestContext.Current.CancellationToken);
            return new Rig(app);
        }

        public Task<HttpResponseMessage> Get(string path, string? cookie = null, string? secret = null, string? host = null) =>
            Send(HttpMethod.Get, path, cookie, secret, host);

        public Task<HttpResponseMessage> Send(HttpMethod method, string path, string? cookie = null, string? secret = null, string? host = null)
        {
            var request = new HttpRequestMessage(method, path);
            request.Headers.Host = host ?? Host;
            if (method != HttpMethod.Get)
            {
                request.Headers.Add("Origin", "http://" + Host);
            }

            if (cookie is not null)
            {
                request.Headers.Add("Cookie", $"{Identity.Current.SessionCookieName}={cookie}");
                request.Headers.Add(ApiHeaders.TabSecret, secret);
            }

            return Client.SendAsync(request, TestContext.Current.CancellationToken);
        }

        public async Task<(string Cookie, string Secret)> SignIn()
        {
            var token = _app.Services.GetRequiredService<PageSessions>().IssueToken();
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/session")
            {
                Content = new StringContent(JsonSerializer.Serialize(new { token }), Encoding.UTF8, "application/json"),
            };
            request.Headers.Host = Host;
            request.Headers.Add("Origin", "http://" + Host);
            using var response = await Client.SendAsync(request, TestContext.Current.CancellationToken);
            response.EnsureSuccessStatusCode();
            var setCookie = response.Headers.GetValues("Set-Cookie").Single();
            var cookie = setCookie[(setCookie.IndexOf('=') + 1)..setCookie.IndexOf(';')];
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            return (cookie, json.RootElement.GetProperty("tabSecret").GetString()!);
        }

        public void Dispose() => _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
