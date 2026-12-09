using D3skPaste.Contracts;
using D3skPaste.Core.Copy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace D3skPaste.Web.Endpoints;

/// <summary>
/// The Preview page API over <see cref="CopyService"/>: a pasted input becomes a stored preview; a read and a
/// Copy use that stored result and never render a second time. A typed error is an <see cref="ApiProblem"/>
/// whose status comes from <see cref="ApiProblems.StatusOf"/>; it points to the settings where the user can fix it.
/// </summary>
public static class PreviewEndpoints
{

    public static RouteGroupBuilder MapPreviewEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/previews").WithTags("Preview");

        group.MapPost("/", (PreviewRequest request, [FromServices] CopyService copy, CancellationToken cancellation) =>
                CreateAsync(request, copy, cancellation))
            .WithName("createPreview")
            .Produces<PreviewItem>(StatusCodes.Status201Created)
            .ProducesApiProblems(
                StatusCodes.Status400BadRequest,
                StatusCodes.Status404NotFound,
                StatusCodes.Status409Conflict,
                StatusCodes.Status502BadGateway);

        group.MapGet("/{id}", (string id, [FromServices] CopyService copy) =>
                Guarded(() => Task.FromResult(Results.Ok(Item(copy.GetPreview(id))))))
            .WithName("readPreview")
            .Produces<PreviewItem>()
            .ProducesApiProblems(StatusCodes.Status404NotFound);

        group.MapPost("/{id}/copy", (string id, [FromServices] CopyService copy, CancellationToken cancellation) =>
                Guarded(async () =>
                {
                    var written = await copy.CopyPreviewAsync(id, cancellation).ConfigureAwait(false);
                    return Results.Ok(new CopyResult(written.Shown, written.CutNote));
                }))
            .WithName("copyPreview")
            .Produces<CopyResult>()
            .ProducesApiProblems(StatusCodes.Status404NotFound, StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{id}/render", (string id, FormatSampleRequest request, [FromServices] CopyService copy) =>
                Guarded(() => Task.FromResult(Results.Ok(Render(copy.RenderPreview(id, request.Format))))))
            .WithName("renderPreview")
            .Produces<KeptPreviewRender>()
            .ProducesApiProblems(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound);

        return group;
    }

    /// <summary>The page where an error can be fixed, or null where the user can do nothing in the settings.</summary>
    internal static string? SettingsLinkOf(ErrorCode code) => code switch
    {
        ErrorCode.UnknownServer or ErrorCode.NoDefaultServer or ErrorCode.HttpNotAllowed or ErrorCode.TokenRefused
            or ErrorCode.ServerUnreachable or ErrorCode.BadResponse or ErrorCode.SecretStoreUnavailable => "/servers",
        _ => null,
    };

    private static Task<IResult> CreateAsync(PreviewRequest request, CopyService copy, CancellationToken cancellation) =>
        Guarded(async () =>
        {
            var stored = await copy.PreviewAsync(new CopyRequest(request.Input, null, null), cancellation).ConfigureAwait(false);
            return Results.Created($"/api/previews/{stored.Id}", Item(stored));
        });

    private static async Task<IResult> Guarded(Func<Task<IResult>> run)
    {
        try
        {
            return await run().ConfigureAwait(false);
        }
        catch (AppException e)
        {
            return ApiProblems.Result(e.Error, SettingsLinkOf(e.Error.Code));
        }
    }

    private static KeptPreviewRender Render(KeptRender kept) => new(kept.Kind, kept.Result);

    private static PreviewItem Item(StoredPreview stored) =>
        new(stored.Id, stored.ServerName, stored.Result);
}

