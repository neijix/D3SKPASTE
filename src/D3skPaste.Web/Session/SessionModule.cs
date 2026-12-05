using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace D3skPaste.Web.Session;

/// <summary>
/// The page session gate. Every request needs the one exact <c>Host</c> (127.0.0.1 and the port) and every answer carries the CSP; on <c>/api</c> writes and the exchange
/// need an exact <c>Origin</c>; everything but the exchange needs the session cookie and a tab secret of that
/// session. Any failure is the same typed <c>SessionRequired</c> answer: a caller learns nothing about which
/// check failed. Localhost is not a trust boundary: another page on any local port fails the Origin and cookie checks.
/// </summary>
public sealed class SessionModule : IModule, IWebPart
{
    /// <summary>Set on every response: nothing but the page's own files, data images and its own API calls.</summary>
    public const string ContentSecurityPolicy =
        "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; style-src-attr 'unsafe-inline'; "
        + "img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";

    private const string ExpiryItem = "d3skpaste.session.expiry";

    public string Name => "Session";

    public void Register(IModuleServices services) =>
        services.AddSingleton(_ => new PageSessions(Identity.Current.Port));

    public void UseMiddleware(IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            // OnStarting runs even after the exception handler cleared the headers, so every answer carries the policy.
            context.Response.OnStarting(() =>
            {
                context.Response.Headers.ContentSecurityPolicy = ContentSecurityPolicy;
                return Task.CompletedTask;
            });

            var sessions = context.RequestServices.GetRequiredService<PageSessions>();
            var isApi = context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase);
            if (!HostAllowed(context, sessions))
            {
                await ApiProblems.Result(ErrorCode.SessionRequired).ExecuteAsync(context);
                return;
            }

            if (!isApi)
            {
                await next();
                return;
            }

            var isExchange = HttpMethods.IsPost(context.Request.Method)
                && context.Request.Path.Value?.TrimEnd('/').Equals("/api/session", StringComparison.OrdinalIgnoreCase) == true;
            var isRead = HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method);

            var ok = OriginAllowed(context, sessions, requireOrigin: !isRead);
            if (ok && !isExchange)
            {
                var expiry = sessions.Validate(
                    context.Request.Cookies[Identity.Current.SessionCookieName],
                    SingleHeader(context, ApiHeaders.TabSecret));
                context.Items[ExpiryItem] = expiry;
                ok = expiry is not null;
            }

            if (!ok)
            {
                await ApiProblems.Result(ErrorCode.SessionRequired).ExecuteAsync(context);
                return;
            }

            await next();
        });

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/session").WithTags("Session");

        // Anonymous by design: the one-time token is the credential. Sets the session cookie; the body has the tab secret.
        group.MapPost("/", async (HttpContext context, [FromServices] PageSessions sessions) =>
        {
            var name = Identity.Current.SessionCookieName;
            var started = sessions.Exchange(await ReadToken(context), sessions.LiveSessionId(context.Request.Cookies[name]));
            if (started is null)
            {
                return ApiProblems.Result(ErrorCode.SessionRequired);
            }

            context.Response.Headers.CacheControl = "no-store";
            if (started.SessionId is not null)
            {
                context.Response.Cookies.Append(name, started.SessionId, new CookieOptions
                {
                    HttpOnly = true,
                    SameSite = SameSiteMode.Strict,
                    Path = "/",
                    Expires = started.ExpiresAt,
                    IsEssential = true,
                });
            }

            return TypedResults.Json(new SessionExchangeResponse(started.TabSecret, started.ExpiresAt));
        })
            .Accepts<SessionExchangeRequest>("application/json")
            .WithName("exchangeSession")
            .Produces<SessionExchangeResponse>()
            .ProducesApiProblems();

        group.MapGet("/", (HttpContext context) =>
            context.Items[ExpiryItem] is DateTimeOffset expiry
                ? TypedResults.Json(new SessionStatus(expiry))
                : ApiProblems.Result(ErrorCode.SessionRequired))
            .WithName("readSession")
            .Produces<SessionStatus>()
            .ProducesApiProblems();
    }

    // A missing or malformed body is the same refusal as a wrong token, never a distinct answer.
    private static async Task<string?> ReadToken(HttpContext context)
    {
        try
        {
            return (await context.Request.ReadFromJsonAsync<SessionExchangeRequest>(context.RequestAborted))?.Token;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or BadHttpRequestException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string? SingleHeader(HttpContext context, string name) =>
        context.Request.Headers.TryGetValue(name, out var values) && values.Count == 1 ? values[0] : null;

    private static bool HostAllowed(HttpContext context, PageSessions sessions) =>
        context.Request.Headers.Host.Count == 1
        && string.Equals(context.Request.Headers.Host[0], sessions.Host, StringComparison.OrdinalIgnoreCase);

    private static bool OriginAllowed(HttpContext context, PageSessions sessions, bool requireOrigin)
    {
        if (!context.Request.Headers.TryGetValue("Origin", out var origin))
        {
            return !requireOrigin;
        }

        return origin.Count == 1 && origin[0] == sessions.Origin;
    }
}
