using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Web;
using D3skPaste.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace D3skPaste.Web.Tests;

/// <summary>
/// The API contract: the OpenAPI document of the in-memory host is the committed <c>web/openapi.json</c>,
/// and the stubs fail closed. <c>D3SKPASTE_UPDATE_OPENAPI=1</c> rewrites the file.
/// </summary>
public class OpenApiDocumentTests
{
    private static readonly string[] Verbs = ["get", "put", "post", "delete", "patch"];

    [Fact]
    public async Task Committed_document_is_the_one_the_host_generates()
    {
        var generated = await GenerateAsync();
        var path = Path.Combine(RepoRoot(), "web", "openapi.json");

        if (Environment.GetEnvironmentVariable("D3SKPASTE_UPDATE_OPENAPI") == "1")
        {
            await File.WriteAllTextAsync(path, generated, TestContext.Current.CancellationToken);
        }

        Assert.True(File.Exists(path), "web/openapi.json is missing: run this test with D3SKPASTE_UPDATE_OPENAPI=1.");
        var committed = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Replace("\r\n", "\n");
        Assert.True(
            committed == generated,
            "web/openapi.json is stale: run this test with D3SKPASTE_UPDATE_OPENAPI=1, then 'npm run gen:api' in web/.");
    }

    [Fact]
    public async Task Document_is_the_same_on_every_machine()
    {
        var first = await GenerateAsync();
        var second = await GenerateAsync();
        var document = JsonNode.Parse(first)!;

        Assert.Equal(first, second);
        Assert.Null(document["servers"]);
        Assert.DoesNotContain("localhost", first, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("127.0.0.1", first, StringComparison.Ordinal);
        Assert.DoesNotContain(Environment.MachineName, first, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(RepoRoot(), first, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"\b[A-Za-z]:[\\/]", first);
    }

    [Fact]
    public async Task Every_operation_is_named_and_every_call_but_the_exchange_needs_the_tab_secret()
    {
        var document = JsonNode.Parse(await GenerateAsync())!;
        var names = new HashSet<string>();

        foreach (var (path, verb, operation) in Operations(document))
        {
            var id = operation["operationId"]?.GetValue<string>();
            Assert.False(string.IsNullOrEmpty(id), $"{verb} {path} has no operationId");
            Assert.True(names.Add(id), $"operationId {id} is used twice");

            var secured = operation["security"]?.AsArray().Any(r => r?.AsObject().ContainsKey("tabSecret") == true) == true;
            var isExchange = path == "/api/session" && verb == "post";
            Assert.Equal(!isExchange, secured);
        }

        var scheme = document["components"]!["securitySchemes"]!["tabSecret"]!;
        Assert.Equal("apiKey", scheme["type"]!.GetValue<string>());
        Assert.Equal("header", scheme["in"]!.GetValue<string>());
        Assert.Equal(ApiHeaders.TabSecret, scheme["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task No_response_type_carries_a_token_or_a_secret_but_the_tab_secret_of_the_exchange()
    {
        var document = JsonNode.Parse(await GenerateAsync())!;
        var schemas = document["components"]!["schemas"]!.AsObject();
        var leaks = new List<string>();

        foreach (var (path, verb, operation) in Operations(document))
        {
            foreach (var response in operation["responses"]!.AsObject())
            {
                var reachable = new HashSet<string>();
                Collect(response.Value, schemas, reachable);
                foreach (var name in reachable)
                {
                    foreach (var property in schemas[name]?["properties"]?.AsObject() ?? [])
                    {
                        var risky = property.Key.Contains("token", StringComparison.OrdinalIgnoreCase)
                            || property.Key.Contains("secret", StringComparison.OrdinalIgnoreCase)
                            || property.Key.Contains("password", StringComparison.OrdinalIgnoreCase);
                        var allowed = name == nameof(SessionExchangeResponse) && property.Key == "tabSecret";
                        if (risky && !allowed)
                        {
                            leaks.Add($"{verb} {path} -> {response.Key}: {name}.{property.Key}");
                        }
                    }
                }
            }
        }

        Assert.Empty(leaks);
    }

    [Fact]
    public async Task The_stubs_answer_a_typed_error_for_every_documented_error_shape()
    {
        var document = JsonNode.Parse(await GenerateAsync())!;
        var schemas = document["components"]!["schemas"]!.AsObject();

        Assert.True(schemas.ContainsKey(nameof(ApiProblem)));
        foreach (var (path, verb, operation) in Operations(document))
        {
            var errors = operation["responses"]!.AsObject().Where(r => r.Key.StartsWith('4') || r.Key.StartsWith('5')).ToList();
            Assert.True(errors.Count > 0, $"{verb} {path} documents no error response");
            foreach (var error in errors)
            {
                var content = error.Value!["content"]!.AsObject();
                Assert.Contains("application/problem+json", content.Select(c => c.Key));
            }
        }
    }

    [Fact]
    public async Task Every_api_route_is_refused_without_a_session_and_forged_credentials_never_let_one_in()
    {
        await using var host = await StartAsync();
        var routes = host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText!.StartsWith("/api", StringComparison.Ordinal))
            .ToList();
        Assert.True(routes.Count >= 20, "the API is missing endpoints");

        var client = host.GetTestClient();
        foreach (var route in routes)
        {
            var url = route.RoutePattern.RawText!.Replace("{id}", "x").Replace("{kind}", "Single").Replace("{**rest}", "nothing");
            foreach (var method in route.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? ["GET"])
            {
                // Without credentials, with a cookie only, with the header only, with both: always refused.
                foreach (var credentials in new[] { false, true })
                {
                    using var request = new HttpRequestMessage(new HttpMethod(method), url)
                    {
                        Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json"),
                    };
                    // The right Host and Origin, so only the missing or forged session can be the reason.
                    request.Headers.Host = $"127.0.0.1:{Identity.Current.Port}";
                    request.Headers.Add("Origin", $"http://127.0.0.1:{Identity.Current.Port}");
                    if (credentials)
                    {
                        request.Headers.Add("Cookie", $"{Identity.Current.SessionCookieName}=anything");
                        request.Headers.Add(ApiHeaders.TabSecret, "anything");
                    }

                    using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
                    var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

                    Assert.True(
                        response.StatusCode == System.Net.HttpStatusCode.Unauthorized,
                        $"{method} {url} answered {(int)response.StatusCode}");
                    Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
                    var problem = JsonSerializer.Deserialize<JsonObject>(body)!;
                    Assert.Equal("SessionRequired", problem["code"]!.GetValue<string>());
                    Assert.DoesNotContain("anything", body, StringComparison.Ordinal);
                }
            }
        }
    }

    [Fact]
    public async Task The_exchange_refuses_an_unknown_token_and_sets_no_cookie()
    {
        await using var host = await StartAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/session") { Content = JsonContent.Create(new SessionExchangeRequest("one-time")) };
        request.Headers.Host = $"127.0.0.1:{Identity.Current.Port}";
        request.Headers.Add("Origin", $"http://127.0.0.1:{Identity.Current.Port}");
        using var response = await host.GetTestClient().SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.DoesNotContain("one-time", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unknown_api_path_is_refused_before_routing_like_any_other()
    {
        await using var host = await StartAsync();
        using var response = await host.GetTestClient().GetAsync("/api/does-not-exist", TestContext.Current.CancellationToken);

        // Refused before routing: an unknown path tells an anonymous caller nothing.
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public void Tokens_stay_out_of_the_text_of_the_exchange_records()
    {
        Assert.DoesNotContain("one-time", new SessionExchangeRequest("one-time").ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("tab-secret", new SessionExchangeResponse("tab-secret", DateTimeOffset.UnixEpoch).ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_not_implemented_endpoint_has_a_typed_status()
    {
        var problem = ApiProblems.NotImplementedProblem();

        Assert.Equal(501, problem.Status);
        Assert.Equal(ErrorCode.Internal, problem.Code);
        Assert.NotEmpty(problem.Action);
    }

    [Theory]
    [InlineData(ErrorCode.SessionRequired, 401)]
    [InlineData(ErrorCode.InvalidSettings, 400)]
    [InlineData(ErrorCode.DuplicateServer, 409)]
    [InlineData(ErrorCode.PreviewNotFound, 404)]
    [InlineData(ErrorCode.NotFound, 404)]
    [InlineData(ErrorCode.TokenRefused, 502)]
    [InlineData(ErrorCode.ServerUnreachable, 502)]
    [InlineData(ErrorCode.ClipboardUnavailable, 503)]
    [InlineData(ErrorCode.Internal, 500)]
    public void Each_error_code_has_one_http_status(ErrorCode code, int status) =>
        Assert.Equal(status, ApiProblems.StatusOf(code));

    [Fact]
    public void Every_error_code_has_a_status_below_600_and_only_the_session_uses_401()
    {
        foreach (var code in Enum.GetValues<ErrorCode>())
        {
            var status = ApiProblems.StatusOf(code);
            Assert.InRange(status, 400, 599);
            Assert.Equal(code == ErrorCode.SessionRequired, status == 401);
        }
    }

    private static IEnumerable<(string Path, string Verb, JsonNode Operation)> Operations(JsonNode document)
    {
        foreach (var path in document["paths"]!.AsObject())
        {
            foreach (var verb in path.Value!.AsObject().Where(v => Verbs.Contains(v.Key)))
            {
                yield return (path.Key, verb.Key, verb.Value!);
            }
        }
    }

    private static void Collect(JsonNode? node, JsonObject schemas, HashSet<string> seen)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (key, value) in obj)
                {
                    if (key == "$ref" && value?.GetValue<string>() is { } reference
                        && reference.StartsWith("#/components/schemas/", StringComparison.Ordinal))
                    {
                        var name = reference["#/components/schemas/".Length..];
                        if (seen.Add(name))
                        {
                            Collect(schemas[name], schemas, seen);
                        }
                    }
                    else
                    {
                        Collect(value, schemas, seen);
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    Collect(item, schemas, seen);
                }

                break;
        }
    }

    private static async Task<string> GenerateAsync()
    {
        await using var host = await StartAsync();
        var provider = host.Services.GetRequiredKeyedService<IOpenApiDocumentProvider>("v1");
        var document = await provider.GetOpenApiDocumentAsync(CancellationToken.None);
        var json = await document.SerializeAsJsonAsync(OpenApiSpecVersion.OpenApi3_1, CancellationToken.None);
        return JsonNode.Parse(json)!.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Replace("\r\n", "\n") + "\n";
    }

    private static async Task<WebApplication> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        WebModule.AddServices(builder.Services);
        new WebModule().Register(new ServiceAdapter(builder.Services));
        var app = builder.Build();
        WebModule.Configure(app);
        await app.StartAsync(CancellationToken.None);
        return app;
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "D3skPaste.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (D3skPaste.slnx) was not found above the test binaries.");
    }

    private sealed class ServiceAdapter(IServiceCollection services) : IModuleServices
    {
        public void AddSingleton<TService>(Func<IServiceProvider, TService> factory)
            where TService : class => services.AddSingleton(factory);
    }
}
