using D3skPaste.Contracts;
using D3skPaste.Core.Seams;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Hosting;

namespace D3skPaste.Web.Endpoints;

/// <summary>
/// The General page API: version and start at login, how to load the extension, and the updater behind its seam.
/// Every route sits behind the session gate like the rest of <c>/api</c>.
/// </summary>
public static class AppEndpoints
{
    public static RouteGroupBuilder MapAppEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/app").WithTags("App");

        group.MapGet("/", ([FromServices] IAutostart autostart, [FromServices] AppFacts? facts) =>
                Results.Ok(Info(facts ?? AppFacts.Default, autostart)))
            .WithName("readApp")
            .Produces<AppInfo>()
            .ProducesApiProblems();

        group.MapPut("/autostart", (AutostartRequest request, [FromServices] IAutostart autostart, [FromServices] AppFacts? facts) =>
                SetAutostart(request, autostart, facts ?? AppFacts.Default))
            .WithName("setAutostart")
            .Produces<AppInfo>()
            .ProducesApiProblems(StatusCodes.Status400BadRequest);

        group.MapGet("/extension", ([FromServices] AppFacts? facts) => Results.Ok(AppExtensionSteps.For(facts ?? AppFacts.Default)))
            .WithName("readExtensionInstall")
            .Produces<ExtensionInstall>()
            .ProducesApiProblems();

        group.MapGet("/update", ([FromServices] IUpdater updater) => Results.Ok(Shown(updater.State)))
            .WithName("readUpdate")
            .Produces<UpdateState>()
            .ProducesApiProblems();

        group.MapPost("/update/check", async ([FromServices] IUpdater updater, CancellationToken cancellation) =>
                await CheckAsync(updater, cancellation))
            .WithName("checkUpdate")
            .Produces<UpdateState>()
            .ProducesApiProblems(StatusCodes.Status409Conflict);

        // 202: the install runs on; the page polls readUpdate for progress. 409 = not in this build / refused.
        group.MapPost("/update/install", ([FromServices] IUpdater updater, [FromServices] AppFacts? facts, [FromServices] IHostApplicationLifetime lifetime) =>
                Install(updater, facts ?? AppFacts.Default, lifetime.ApplicationStopping))
            .WithName("installUpdate")
            .Produces<UpdateState>(StatusCodes.Status202Accepted)
            .ProducesApiProblems(StatusCodes.Status409Conflict);

        return group;
    }

    private static AppInfo Info(AppFacts facts, IAutostart autostart) =>
        new(facts.Version, facts.Identity.Name, facts.Identity.CanApplyUpdate, autostart.GetState());

    private static IResult SetAutostart(AutostartRequest request, IAutostart autostart, AppFacts facts)
    {
        try
        {
            autostart.SetEnabled(request.Enabled);
        }
        catch (AppException e)
        {
            return ApiProblems.Result(e.Error);
        }

        return Results.Ok(Info(facts, autostart));
    }

    private static async Task<IResult> CheckAsync(IUpdater updater, CancellationToken cancellation)
    {
        if (updater.State.Status == UpdateStatus.NotInThisBuild)
        {
            return ApiProblems.Result(ErrorCode.NotInThisBuild);
        }

        try
        {
            return Results.Ok(Shown(await updater.CheckAsync(cancellation)));
        }
        catch (AppException e)
        {
            return ApiProblems.Result(e.Error);
        }
    }

    private static IResult Install(IUpdater updater, AppFacts facts, CancellationToken stopping)
    {
        var state = updater.State;
        if (state.Status == UpdateStatus.NotInThisBuild)
        {
            return ApiProblems.Result(ErrorCode.NotInThisBuild);
        }

        if (!facts.Identity.CanApplyUpdate)
        {
            return ApiProblems.Result(ErrorCode.UpdateRefused, "a copy run from source does not apply updates");
        }

        // An install already under way is not started twice; the page keeps polling.
        if (state.Status is UpdateStatus.Downloading or UpdateStatus.Verifying or UpdateStatus.Applying)
        {
            return Results.Json(Shown(state), statusCode: StatusCodes.Status202Accepted);
        }

        if (state.Status != UpdateStatus.Available)
        {
            return ApiProblems.Result(ErrorCode.UpdateRefused, "no update is available; check for updates first");
        }

        var running = updater.InstallAsync(stopping);
        if (running.IsFaulted && running.Exception?.InnerException is AppException refused)
        {
            return ApiProblems.Result(refused.Error);
        }

        // The updater reports a failure through its state; nobody awaits the task, so observe it here.
        _ = running.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        return Results.Json(Shown(updater.State), statusCode: StatusCodes.Status202Accepted);
    }

    /// <summary>The state as the page reads it: progress only while downloading, kept within 0 to 1.</summary>
    private static UpdateState Shown(UpdateState state) =>
        state with
        {
            Progress = state.Status == UpdateStatus.Downloading && state.Progress is { } p && double.IsFinite(p)
                ? Math.Clamp(p, 0, 1)
                : null,
        };
}
