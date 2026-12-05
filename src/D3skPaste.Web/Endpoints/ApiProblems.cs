using D3skPaste.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace D3skPaste.Web.Endpoints;

/// <summary>Header that carries the per-tab secret on every API call, beside the session cookie.</summary>
public static class ApiHeaders
{
    public const string TabSecret = "X-D3skPaste-Tab";
}

/// <summary>
/// The body of every API error (<c>application/problem+json</c>): the typed error, its status and where to
/// fix it. It never holds a token or a stack trace.
/// </summary>
/// <param name="Status">The HTTP status, repeated in the body for the page.</param>
/// <param name="Title">The error code's short name.</param>
/// <param name="SettingsLink">A page path (for example <c>/servers</c>) where the user can fix it, or null.</param>
public sealed record ApiProblem(
    int Status,
    string Title,
    ErrorCode Code,
    string Message,
    string Action,
    IReadOnlyList<FieldError>? FieldErrors = null,
    string? SettingsLink = null);

/// <summary>Builds the problem answers and declares them in the OpenAPI document.</summary>
public static class ApiProblems
{
    public const string MediaType = "application/problem+json";

    /// <summary>The one HTTP status of an error code. Only a missing session is 401: the page signs out on it.</summary>
    public static int StatusOf(ErrorCode code) => code switch
    {
        ErrorCode.SessionRequired => StatusCodes.Status401Unauthorized,
        ErrorCode.NotFound or ErrorCode.NoIssueMatches or ErrorCode.PreviewNotFound or ErrorCode.UnknownServer
            => StatusCodes.Status404NotFound,
        ErrorCode.DuplicateServer or ErrorCode.NoDefaultServer or ErrorCode.NotInThisBuild or ErrorCode.UpdateRefused
            => StatusCodes.Status409Conflict,
        ErrorCode.TokenRefused or ErrorCode.ServerUnreachable or ErrorCode.BadResponse or ErrorCode.ResponseTooLarge
            => StatusCodes.Status502BadGateway,
        ErrorCode.ClipboardUnavailable or ErrorCode.SecretStoreUnavailable or ErrorCode.AppNotRunning
            => StatusCodes.Status503ServiceUnavailable,
        ErrorCode.PortInUse or ErrorCode.Internal => StatusCodes.Status500InternalServerError,
        _ => StatusCodes.Status400BadRequest,
    };

    public static ApiProblem From(AppError error, string? settingsLink = null) =>
        new(StatusOf(error.Code), error.Code.ToString(), error.Code, error.Message, error.Action, error.FieldErrors, settingsLink);

    /// <summary>The answer of an endpoint nobody has implemented yet: closed, never a made-up success.</summary>
    public static ApiProblem NotImplementedProblem() =>
        new(
            StatusCodes.Status501NotImplemented,
            nameof(ErrorCode.Internal),
            ErrorCode.Internal,
            AppErrors.Of(ErrorCode.Internal, "this endpoint is not implemented yet").Message,
            AppErrors.Of(ErrorCode.Internal).Action);

    public static IResult Result(ApiProblem problem) =>
        TypedResults.Json(problem, statusCode: problem.Status, contentType: MediaType);

    public static IResult Result(AppError error, string? settingsLink = null) => Result(From(error, settingsLink));

    public static IResult Result(ErrorCode code, string? detail = null, string? settingsLink = null) =>
        Result(AppErrors.Of(code, detail), settingsLink);

    public static IResult NotImplemented() => Result(NotImplementedProblem());

    /// <summary>Declares the error statuses of an endpoint, each with the <see cref="ApiProblem"/> body.</summary>
    public static RouteHandlerBuilder ProducesApiProblems(this RouteHandlerBuilder builder, params int[] statuses)
    {
        foreach (var status in statuses.Append(StatusCodes.Status401Unauthorized).Append(StatusCodes.Status500InternalServerError).Distinct())
        {
            builder.Produces<ApiProblem>(status, MediaType);
        }

        return builder;
    }
}
