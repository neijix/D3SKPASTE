using System.Net;
using System.Net.Http.Json;
using D3skPaste.Core;
using D3skPaste.Web.Endpoints;
using D3skPaste.Web.Session;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace D3skPaste.Web.Tests.Session;

/// <summary>AC5: no API call without the cookie and the tab secret of one session, and only on the exact Host and Origin.</summary>
public class SessionGateTests
{
    private static readonly string Host = $"127.0.0.1:{Identity.Current.Port}";
    private static readonly string Origin = "http://" + Host;

    [Fact]
    public async Task Exchange_sets_an_http_only_strict_cookie_and_returns_the_tab_secret_only_in_the_body()
    {
        using var rig = await Rig.StartAsync();

        using var response = await rig.Exchange(rig.Sessions.IssueToken());
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith(Identity.Current.SessionCookieName + "=", cookie, StringComparison.Ordinal);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(CookieValue(cookie), body, StringComparison.Ordinal);
        Assert.Contains("tabSecret", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_token_works_once()
    {
        using var rig = await Rig.StartAsync();
        var token = rig.Sessions.IssueToken();

        using var first = await rig.Exchange(token);
        using var second = await rig.Exchange(token);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, second.StatusCode);
        Assert.False(second.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task A_token_dies_after_its_life_and_an_invented_one_never_works()
    {
        using var rig = await Rig.StartAsync();
        var token = rig.Sessions.IssueToken();
        rig.Time.Advance(Constants.OneTimeTokenLife + TimeSpan.FromSeconds(1));

        using var late = await rig.Exchange(token);
        using var invented = await rig.Exchange("invented");

        Assert.Equal(HttpStatusCode.Unauthorized, late.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, invented.StatusCode);
        Assert.False(late.Headers.Contains("Set-Cookie") || invented.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task A_call_needs_both_the_cookie_and_the_tab_secret()
    {
        using var rig = await Rig.StartAsync();
        var (cookie, secret) = await rig.SignIn();

        Assert.Equal(HttpStatusCode.OK, (await rig.Read(cookie, secret)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.Read(cookie, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.Read(null, secret)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.Read(null, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.Read(cookie, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.Read("wrong", secret)).StatusCode);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("evil.example")]
    [InlineData("127.0.0.1:1")]
    [InlineData("127.0.0.1.evil.example:4871")]
    [InlineData("localhost:4871")]
    [InlineData("[::1]:4871")]
    public async Task A_wrong_host_is_refused_even_with_a_valid_session(string host)
    {
        using var rig = await Rig.StartAsync();
        var (cookie, secret) = await rig.SignIn();

        using var response = await rig.Read(cookie, secret, host: host);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Theory]
    [InlineData("http://evil.example")]
    [InlineData("http://127.0.0.1:1")]
    [InlineData("https://127.0.0.1:4871")]
    [InlineData("null")]
    [InlineData("http://localhost:4871")]
    [InlineData("http://[::1]:4871")]
    public async Task A_wrong_origin_is_refused_on_reads_and_writes_and_does_not_spend_the_token(string origin)
    {
        using var rig = await Rig.StartAsync();
        var (cookie, secret) = await rig.SignIn();
        var token = rig.Sessions.IssueToken();

        using var read = await rig.Read(cookie, secret, origin: origin);
        using var exchange = await rig.Exchange(token, origin: origin);
        using var good = await rig.Exchange(token);

        Assert.Equal(HttpStatusCode.Unauthorized, read.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, exchange.StatusCode);
        Assert.Equal(HttpStatusCode.OK, good.StatusCode);
    }

    [Fact]
    public async Task A_write_without_an_origin_is_refused()
    {
        using var rig = await Rig.StartAsync();
        var token = rig.Sessions.IssueToken();

        using var exchange = await rig.Exchange(token, origin: null);
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/api/servers/x");
        request.Headers.Host = Host;
        using var delete = await rig.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, exchange.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, delete.StatusCode);
    }

    [Fact]
    public async Task A_second_tab_joins_the_session_and_the_first_keeps_working()
    {
        using var rig = await Rig.StartAsync();
        var (cookie, firstSecret) = await rig.SignIn();

        using var joined = await rig.Exchange(rig.Sessions.IssueToken(), cookie: cookie);
        var secondSecret = (await joined.Content.ReadFromJsonAsync<SessionExchangeResponse>(TestContext.Current.CancellationToken))!.TabSecret;

        Assert.Equal(HttpStatusCode.OK, joined.StatusCode);
        Assert.False(joined.Headers.Contains("Set-Cookie"));
        Assert.NotEqual(firstSecret, secondSecret);
        Assert.Equal(HttpStatusCode.OK, (await rig.Read(cookie, firstSecret)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.Read(cookie, secondSecret)).StatusCode);
    }

    [Fact]
    public async Task Without_a_live_cookie_an_exchange_starts_a_separate_session_and_secrets_do_not_cross()
    {
        using var rig = await Rig.StartAsync();
        var (cookieA, secretA) = await rig.SignIn();
        var (cookieB, secretB) = await rig.SignIn();

        Assert.NotEqual(cookieA, cookieB);
        Assert.Equal(HttpStatusCode.OK, (await rig.Read(cookieA, secretA)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await rig.Read(cookieB, secretB)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.Read(cookieA, secretB)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.Read(cookieB, secretA)).StatusCode);
    }

    [Fact]
    public async Task A_dead_cookie_does_not_join_and_starts_a_new_session()
    {
        using var rig = await Rig.StartAsync();

        using var response = await rig.Exchange(rig.Sessions.IssueToken(), cookie: "dead");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task A_session_ends_after_its_life()
    {
        using var rig = await Rig.StartAsync();
        var (cookie, secret) = await rig.SignIn();
        rig.Time.Advance(Constants.SessionLife + TimeSpan.FromSeconds(1));

        Assert.Equal(HttpStatusCode.Unauthorized, (await rig.Read(cookie, secret)).StatusCode);
    }

    [Fact]
    public async Task Refusals_say_nothing_about_which_check_failed_and_never_echo_a_credential()
    {
        using var rig = await Rig.StartAsync();
        var (cookie, _) = await rig.SignIn();

        using var response = await rig.Read(cookie, "tab-secret-probe", host: "evil.example");
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("SessionRequired", body, StringComparison.Ordinal);
        Assert.DoesNotContain("tab-secret-probe", body, StringComparison.Ordinal);
        Assert.DoesNotContain(cookie, body, StringComparison.Ordinal);
        Assert.DoesNotContain("evil.example", body, StringComparison.Ordinal);
    }

    [Fact]
    public void The_stores_stay_bounded()
    {
        var sessions = new PageSessions(4871);
        var first = sessions.IssueToken();
        for (var i = 0; i < PageSessions.MaxTokens; i++)
        {
            sessions.IssueToken();
        }

        Assert.Null(sessions.Exchange(first, null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"token\":5}")]
    public async Task A_missing_or_malformed_exchange_body_is_the_same_refusal(string body)
    {
        using var rig = await Rig.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/session") { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Host = Host;
        request.Headers.Add("Origin", Origin);

        using var response = await rig.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Theory]
    [InlineData("/", "127.0.0.1:4871")]
    [InlineData("/servers", "127.0.0.1:4871")]
    [InlineData("/assets/app.js", "127.0.0.1:4871")]
    [InlineData("/api/session", "127.0.0.1:4871")]
    [InlineData("/", "evil.example")]
    [InlineData("/assets/app.js", "localhost:4871")]
    [InlineData("/servers", "[::1]:4871")]
    public async Task Every_response_carries_the_exact_content_security_policy_refusals_included(string path, string host)
    {
        using var rig = await Rig.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = host;

        using var response = await rig.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(Csp, Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/servers")]
    [InlineData("/assets/app.js")]
    [InlineData("/index.html")]
    public async Task A_wrong_host_is_refused_on_every_path_before_anything_is_served(string path)
    {
        using var rig = await Rig.StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Host = "evil.example";

        using var response = await rig.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task No_cors_header_is_ever_sent_and_a_preflight_is_refused()
    {
        using var rig = await Rig.StartAsync();
        var (cookie, secret) = await rig.SignIn();

        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/session");
        preflight.Headers.Host = Host;
        preflight.Headers.Add("Origin", "http://evil.example");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        using var refused = await rig.Client.SendAsync(preflight, TestContext.Current.CancellationToken);
        using var ok = await rig.Read(cookie, secret, origin: Origin);

        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        foreach (var response in new[] { refused, ok })
        {
            Assert.DoesNotContain(response.Headers, h => h.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task Token_tab_secret_and_cookie_never_reach_a_log_at_any_level()
    {
        var logs = new CapturingLogs();
        using var rig = await Rig.StartAsync(logs);
        var token = rig.Sessions.IssueToken();

        using var response = await rig.Exchange(token);
        var cookie = CookieValue(response.Headers.GetValues("Set-Cookie").Single());
        var secret = (await response.Content.ReadFromJsonAsync<SessionExchangeResponse>(TestContext.Current.CancellationToken))!.TabSecret;
        using var refused = await rig.Read(cookie, "wrong-secret-probe", host: "evil.example");
        using var accepted = await rig.Read(cookie, secret);
        using var replay = await rig.Exchange(token);

        Assert.True(logs.Lines.Count > 0, "the capture saw nothing: the test proves nothing");
        foreach (var line in logs.Lines)
        {
            foreach (var secretValue in new[] { token, secret, cookie, "wrong-secret-probe" })
            {
                Assert.DoesNotContain(secretValue, line, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public async Task The_loopback_helper_listens_on_the_loopback_address_only()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.ConfigureKestrel(options => LoopbackBinding.Listen(options, 0));
        builder.Services.AddSingleton(new PageSessions(Identity.Current.Port));
        WebModule.AddServices(builder.Services);
        var app = builder.Build();
        WebModule.Configure(app);
        await app.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.ToList();
            var address = Assert.Single(addresses);
            var uri = new Uri(address);
            Assert.Equal("127.0.0.1", uri.Host);
            Assert.NotEqual(0, uri.Port);

            using var client = new HttpClient();
            using var response = await client.GetAsync(uri + "api/session", TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.DoesNotContain(response.Headers, h => h.Key.StartsWith("Access-Control-", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(Csp, Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        }
        finally
        {
            await app.StopAsync(CancellationToken.None);
            await app.DisposeAsync();
        }
    }

    [Fact]
    public void The_helper_defaults_to_the_identity_port()
    {
        Assert.Equal(LoopbackBinding.DefaultPort, Identity.Current.Port);
    }

    private sealed class CapturingLogs : ILoggerProvider
    {
        private readonly List<string> _lines = [];

        public IReadOnlyList<string> Lines
        {
            get
            {
                lock (_lines)
                {
                    return _lines.ToList();
                }
            }
        }

        public ILogger CreateLogger(string categoryName) => new Capture(this);

        public void Dispose()
        {
        }

        private sealed class Capture(CapturingLogs owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull
            {
                owner.Add(state.ToString() ?? string.Empty);
                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                {
                    owner.Add(string.Join(" ", pairs.Select(p => $"{p.Key}={p.Value}")));
                }

                return null;
            }

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                owner.Add(formatter(state, exception));
                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                {
                    owner.Add(string.Join(" ", pairs.Select(p => $"{p.Key}={p.Value}")));
                }

                if (exception is not null)
                {
                    owner.Add(exception.ToString());
                }
            }
        }

        private void Add(string line)
        {
            lock (_lines)
            {
                _lines.Add(line);
            }
        }
    }

    private const string Csp = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; style-src-attr 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    private static string CookieValue(string setCookie) => setCookie.Split(';')[0].Split('=', 2)[1];

    private sealed class FakeTime : TimeProvider
    {
        private DateTimeOffset _now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan span) => _now += span;
    }

    private sealed class Rig : IDisposable
    {
        private readonly WebApplication _app;

        private Rig(WebApplication app, PageSessions sessions, FakeTime time)
        {
            _app = app;
            Sessions = sessions;
            Time = time;
            Client = app.GetTestClient();
        }

        public PageSessions Sessions { get; }

        public FakeTime Time { get; }

        public HttpClient Client { get; }

        public static async Task<Rig> StartAsync(ILoggerProvider? logs = null)
        {
            var time = new FakeTime();
            var sessions = new PageSessions(Identity.Current.Port, time);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
            builder.WebHost.UseTestServer();
            if (logs is not null)
            {
                builder.Logging.ClearProviders();
                builder.Logging.SetMinimumLevel(LogLevel.Trace);
                builder.Logging.AddProvider(logs);
            }

            WebModule.AddServices(builder.Services);
            builder.Services.AddSingleton(sessions);
            var app = builder.Build();
            WebModule.Configure(app);
            await app.StartAsync(CancellationToken.None);
            return new Rig(app, sessions, time);
        }

        public Task<HttpResponseMessage> Exchange(string token, string? origin = "", string? cookie = null, string? host = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/session") { Content = JsonContent.Create(new SessionExchangeRequest(token)) };
            request.Headers.Host = host ?? Host;
            if (origin is not null)
            {
                request.Headers.Add("Origin", origin.Length == 0 ? Origin : origin);
            }

            if (cookie is not null)
            {
                request.Headers.Add("Cookie", $"{Identity.Current.SessionCookieName}={cookie}");
            }

            return Client.SendAsync(request, TestContext.Current.CancellationToken);
        }

        public async Task<(string Cookie, string Secret)> SignIn()
        {
            using var response = await Exchange(Sessions.IssueToken());
            var cookie = CookieValue(response.Headers.GetValues("Set-Cookie").Single());
            var secret = (await response.Content.ReadFromJsonAsync<SessionExchangeResponse>(TestContext.Current.CancellationToken))!.TabSecret;
            return (cookie, secret);
        }

        public Task<HttpResponseMessage> Read(string? cookie, string? secret, string? host = null, string? origin = null)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, "/api/session");
            request.Headers.Host = host ?? Host;
            if (origin is not null)
            {
                request.Headers.Add("Origin", origin);
            }

            if (cookie is not null)
            {
                request.Headers.Add("Cookie", $"{Identity.Current.SessionCookieName}={cookie}");
            }

            if (secret is not null)
            {
                request.Headers.Add(ApiHeaders.TabSecret, secret);
            }

            return Client.SendAsync(request, TestContext.Current.CancellationToken);
        }

        public void Dispose()
        {
            Client.Dispose();
            _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
