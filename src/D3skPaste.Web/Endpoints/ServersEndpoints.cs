using D3skPaste.Contracts;
using D3skPaste.Core.Jira;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Servers;
using D3skPaste.Core.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace D3skPaste.Web.Endpoints;

/// <summary>
/// The Servers page API. No answer holds a token: it is write-only and lives in the keychain. A test with a typed
/// token uses an in-memory store that holds only that token, and a saved token is used only for the address it
/// was saved for (<see cref="ServersService.ResolveToken"/>).
/// </summary>
public static class ServersEndpoints
{
    public static RouteGroupBuilder MapServersEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/servers").WithTags("Servers");

        group.MapGet("/", ([FromServices] ServersService servers, [FromServices] SettingsStore settings) =>
                Results.Ok(new ServersState(servers.List(), settings.Notice)))
            .WithName("listServers")
            .Produces<ServersState>()
            .ProducesApiProblems();

        group.MapPost("/", (ServerInput input, [FromServices] ServersService servers) =>
            {
                var saved = servers.Save(input with { Id = null });
                return Results.Created($"/api/servers/{saved.Id}", saved);
            })
            .WithName("addServer")
            .Produces<JiraServer>(StatusCodes.Status201Created)
            .ProducesApiProblems(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        group.MapPut("/{id}", (string id, ServerInput input, [FromServices] ServersService servers) =>
                Results.Ok(servers.Save(input with { Id = id })))
            .WithName("editServer")
            .Produces<JiraServer>()
            .ProducesApiProblems(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        group.MapDelete("/{id}", (string id, [FromServices] ServersService servers) =>
            {
                servers.Remove(id);
                return Results.NoContent();
            })
            .WithName("removeServer")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesApiProblems(StatusCodes.Status404NotFound, StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{id}/default", (string id, [FromServices] ServersService servers) =>
            {
                servers.SetDefault(id);
                return Results.NoContent();
            })
            .WithName("setDefaultServer")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesApiProblems(StatusCodes.Status404NotFound);

        group.MapPost("/{id}/test", (string id, [FromServices] ServersService servers, [FromServices] IHttp http, CancellationToken cancellation) =>
                TestSavedAsync(id, servers, http, cancellation))
            .WithName("testSavedServer")
            .Produces<ServerTestResult>()
            .ProducesApiProblems(StatusCodes.Status404NotFound);

        // Tests a server that is not saved yet; a blank token with an id uses the stored one.
        group.MapPost("/test", (ServerInput input, [FromServices] ServersService servers, [FromServices] IHttp http, CancellationToken cancellation) =>
                TestInputAsync(input, servers, http, cancellation))
            .WithName("testServerInput")
            .Produces<ServerTestResult>()
            .ProducesApiProblems(StatusCodes.Status400BadRequest);

        return group;
    }

    private static async Task<IResult> TestSavedAsync(string id, ServersService servers, IHttp http, CancellationToken cancellation)
    {
        var server = servers.List().FirstOrDefault(s => s.Id == id) ?? throw new AppException(ErrorCode.UnknownServer);
        return await RunAsync(server, servers.ResolveToken(id, server.BaseUrl, null), http, cancellation);
    }

    private static async Task<IResult> TestInputAsync(ServerInput input, ServersService servers, IHttp http, CancellationToken cancellation)
    {
        var errors = ServerAddress.Check(input);
        if (input.Id is null && string.IsNullOrWhiteSpace(input.Token))
        {
            errors.Add(new FieldError("token", "Enter the token."));
        }

        if (errors.Count > 0)
        {
            throw new AppException(AppErrors.Of(ErrorCode.InvalidSettings, fieldErrors: errors));
        }

        var url = ServerAddress.Normalize(input.BaseUrl)!;
        var token = servers.ResolveToken(input.Id, url, input.Token);
        var server = new JiraServer(input.Id ?? "typed", input.Name.Trim(), input.Kind, url, input.Email?.Trim(), input.AllowHttp, false);
        return await RunAsync(server, token, http, cancellation);
    }

    // The token lives in a store of its own for this one call: nothing is written to the keychain.
    private static async Task<IResult> RunAsync(JiraServer server, string token, IHttp http, CancellationToken cancellation)
    {
        var transport = new JiraTransport(http, new SingleSecret(server.Id, token));
        var result = await new ConnectionTest(transport).TestAsync(server, cancellation);
        return Results.Ok(new ServerTestResult(result.Ok, result.Account, result.Error));
    }

    private sealed class SingleSecret(string name, string secret) : ISecretStore
    {
        public string? Read(string key) => key == name ? secret : null;

        public void Write(string key, string value) => throw new InvalidOperationException("The test store is read-only.");

        public void Delete(string key) => throw new InvalidOperationException("The test store is read-only.");
    }
}
