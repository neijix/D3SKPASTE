using D3skPaste.Contracts;
using D3skPaste.Core.Seams;
using D3skPaste.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace D3skPaste.Web.Hosting;

/// <summary>
/// The host's own behavior: an unhandled error becomes a typed problem without a stack (and is logged by type
/// only), an unknown <c>/api</c> path a typed 404, and every other GET serves a page file or, for a route without
/// a file extension, the app's <c>index.html</c> so the page's router can take over. Pages are served as endpoints,
/// behind the session module's Host check and CSP.
/// </summary>
public sealed class HostingModule : IModule, IWebPart
{
    private static readonly FileExtensionContentTypeProvider ContentTypes = new();

    public string Name => "Hosting";

    public void Register(IModuleServices services)
    {
    }

    public void UseMiddleware(IApplicationBuilder app) =>
        app.UseExceptionHandler(errors => errors.Run(context =>
        {
            var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
            if (error is not null and not AppException)
            {
                // The type only: a message or a stack could hold a request's content.
                context.RequestServices.GetService<ILoggerFactory>()?.CreateLogger("D3skPaste.Hosting")
                    .LogError("Unhandled {ExceptionType} in a request", error.GetType().Name);
            }

            return (error is AppException app
                ? ApiProblems.Result(app.Error)
                : ApiProblems.Result(ErrorCode.Internal)).ExecuteAsync(context);
        }));

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.Map("/api/{**rest}", (string? rest) => UnknownApi()).ExcludeFromDescription();
        routes.MapFallback("{**path}", (HttpContext context, string? path) => ServePage(context, path)).ExcludeFromDescription();
    }

    private static IResult UnknownApi() =>
        ApiProblems.Result(ApiProblems.From(AppErrors.Of(ErrorCode.UnknownAction)) with { Status = StatusCodes.Status404NotFound });

    private static IResult ServePage(HttpContext context, string? path)
    {
        var relative = (path ?? string.Empty).Trim('/');
        if (relative.Equals("api", StringComparison.OrdinalIgnoreCase))
        {
            return UnknownApi();
        }

        if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
        {
            return Results.StatusCode(StatusCodes.Status405MethodNotAllowed);
        }

        var assets = context.RequestServices.GetService<PageAssets>();
        if (assets is null || relative.Contains("..", StringComparison.Ordinal) || relative.AsSpan().IndexOfAny('\\', '\0') >= 0)
        {
            return Results.NotFound();
        }

        var file = relative.Length > 0 ? assets.Files.GetFileInfo(relative) : null;
        if (file is not { Exists: true, IsDirectory: false })
        {
            // A path with an extension is a missing file; any other path is a page route of the app.
            if (Path.HasExtension(relative))
            {
                return Results.NotFound();
            }

            file = assets.Files.GetFileInfo("index.html");
            relative = "index.html";
            if (!file.Exists)
            {
                return Results.NotFound();
            }
        }

        if (!ContentTypes.TryGetContentType(relative, out var contentType))
        {
            contentType = "application/octet-stream";
        }

        context.Response.Headers.CacheControl = "no-cache";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        return Results.Stream(file.CreateReadStream(), contentType);
    }
}
