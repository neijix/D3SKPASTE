using D3skPaste.Contracts;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Jira.Fields;
using D3skPaste.Core.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace D3skPaste.Web.Endpoints;

/// <summary>
/// The Formats page API: read, save (400 with <c>single.</c>/<c>list.</c> field errors), reset one format, the
/// field catalog, and the live sample (400 with bare field errors). Failures are <see cref="AppException"/>s that
/// the host's error handler turns into the typed problem.
/// </summary>
public static class FormatsEndpoints
{
    public static RouteGroupBuilder MapFormatsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/formats").WithTags("Formats");

        group.MapGet("/", ([FromServices] SettingsStore store) => Results.Ok(State(store)))
            .WithName("readFormats")
            .Produces<FormatsState>()
            .ProducesApiProblems();

        // 400 carries the field errors of the format.
        group.MapPut("/", (FormatSet formats, [FromServices] SettingsStore store) => Save(store, formats))
            .WithName("saveFormats")
            .Produces<FormatsState>()
            .ProducesApiProblems(StatusCodes.Status400BadRequest);

        group.MapPost("/{kind}/reset", (FormatKind kind, [FromServices] SettingsStore store) => Reset(store, kind))
            .WithName("resetFormat")
            .Produces<FormatsState>()
            .ProducesApiProblems(StatusCodes.Status400BadRequest);

        group.MapGet("/fields", () => Results.Ok(FieldCatalog.All))
            .WithName("listFormatFields")
            .Produces<IReadOnlyList<FieldDefinition>>()
            .ProducesApiProblems();

        group.MapPost("/sample", (FormatSampleRequest request) => Results.Ok(FormatsSample.Render(request.Format)))
            .WithName("renderFormatSample")
            .Produces<RenderedResult>()
            .ProducesApiProblems(StatusCodes.Status400BadRequest);

        return group;
    }

    private static FormatsState State(SettingsStore store) => new(store.Data.Formats, store.Notice);

    // The store validates and prefixes the paths ("single.fields[0].color"); the change is computed from the
    // data it hands over, so servers saved at the same time stay.
    private static IResult Save(SettingsStore store, FormatSet formats) =>
        Results.Ok(new FormatsState(store.Update(data => data with { Formats = formats }).Formats, store.Notice));

    private static IResult Reset(SettingsStore store, FormatKind kind) =>
        Results.Ok(new FormatsState(
            store.Update(data => data with
            {
                Formats = kind == FormatKind.Single
                    ? data.Formats with { Single = FormatDefaults.Single }
                    : data.Formats with { List = FormatDefaults.List },
            }).Formats,
            store.Notice));
}
