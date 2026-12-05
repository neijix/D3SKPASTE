using D3skPaste.App.Tests.Leaks;
using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;
using D3skPaste.Tests.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace D3skPaste.App.Tests.Errors;

/// <summary>
/// For each error kind a user can meet, the smallest real input that causes it, given to the running app. The
/// cases that only the native host or the start-up can raise are named in <see cref="Elsewhere"/>.
/// </summary>
internal static class ErrorCases
{
    public const string CloudUrl = "https://acme.atlassian.net";

    /// <summary>Kinds this app's pages and bridge raise, each with how.</summary>
    public static readonly IReadOnlyDictionary<ErrorCode, Func<SignedInApp, Task<Answer>>> Api = new Dictionary<ErrorCode, Func<SignedInApp, Task<Answer>>>
    {
        [ErrorCode.InvalidInput] = app => Preview(app, "hello there"),
        [ErrorCode.UnknownServer] = app => Preview(app, "https://other.example.net/browse/ABC-1"),
        [ErrorCode.NoDefaultServer] = async app => { NoDefault(app); return await Preview(app, "project = ABC AND status = Open"); },
        [ErrorCode.HttpNotAllowed] = async app => { PlainHttpServer(app); return await Preview(app, "http://plain.example.org/browse/ABC-1"); },
        [ErrorCode.TokenRefused] = app => Failing(app, _ => FakeHttp.Json(401, "{}")),
        [ErrorCode.ServerUnreachable] = app => Failing(app, _ => throw new AppException(ErrorCode.ServerUnreachable)),
        [ErrorCode.BadResponse] = app => Failing(app, _ => FakeHttp.Json(200, "<html>not json</html>")),
        [ErrorCode.ResponseTooLarge] = app => Failing(app, _ => throw new AppException(ErrorCode.ResponseTooLarge)),
        [ErrorCode.InvalidJql] = app => Failing(app, _ => FakeHttp.Json(400, "{\"errorMessages\":[\"Field 'nope' does not exist.\"]}"), "project = ABC AND nope = 1"),
        [ErrorCode.NotFound] = app => Failing(app, _ => FakeJira.Empty(cloud: true)),
        [ErrorCode.NoIssueMatches] = app => Failing(app, _ => FakeJira.Empty(cloud: true), "project = ABC AND status = Open"),
        [ErrorCode.ClipboardUnavailable] = ClipboardBusy,
        [ErrorCode.PreviewNotFound] = app => app.ApiAsync(HttpMethod.Get, "/api/previews/no-such-preview"),
        [ErrorCode.SessionRequired] = app => app.UnsignedAsync("/api/servers"),
        [ErrorCode.DuplicateServer] = app => app.ApiAsync(HttpMethod.Post, "/api/servers", Server("Again", "tok-2")),
        [ErrorCode.InvalidSettings] = app => app.ApiAsync(HttpMethod.Post, "/api/servers", Server(string.Empty, "tok-2") with { BaseUrl = "https://second.atlassian.net" }),
        [ErrorCode.SecretStoreUnavailable] = async app => { app.Secrets.Failure = new AppException(ErrorCode.SecretStoreUnavailable); return await Preview(app, CloudUrl + "/browse/ABC-1"); },
        [ErrorCode.NotInThisBuild] = app => app.ApiAsync(HttpMethod.Post, "/api/app/update/check"),
        [ErrorCode.Internal] = app => Failing(app, _ => throw new InvalidOperationException("boom: a stack trace must not leave the app")),
    };

    /// <summary>The same for the bridge: the click or the message that the extension could send.</summary>
    public static readonly IReadOnlyDictionary<ErrorCode, BridgeRequest> Bridge = new Dictionary<ErrorCode, BridgeRequest>
    {
        [ErrorCode.NothingToCopy] = new(1, BridgeActions.Copy, new BridgeClick(CloudUrl + "/jira", null, null, null, null)),
        [ErrorCode.FrameNotReadable] = Table(ErrorCode.FrameNotReadable),
        [ErrorCode.TableTooLarge] = Table(ErrorCode.TableTooLarge),
        [ErrorCode.NoTable] = Table(ErrorCode.NoTable),
        [ErrorCode.UnsupportedVersion] = new(99, BridgeActions.Status),
        [ErrorCode.UnknownAction] = new(1, "bogus"),
        [ErrorCode.MalformedMessage] = new(1, BridgeActions.Copy),
        [ErrorCode.MessageTooLarge] = new(1, BridgeActions.Copy, new BridgeClick(CloudUrl, new string('x', Constants.MaxBrowserRequestBytes + 1), null, null, null)),
    };

    /// <summary>Kinds raised only before a page or the bridge can be reached, each with the test that covers it.</summary>
    public static readonly IReadOnlyDictionary<ErrorCode, string> Elsewhere = new Dictionary<ErrorCode, string>
    {
        [ErrorCode.PortInUse] = "Composition: A_taken_port_is_the_typed_error_and_no_page_is_opened_so_no_token_leaves",
        [ErrorCode.AppNotRunning] = "NativeHost.Tests: the host answers it when the pipe is absent",
        [ErrorCode.ChannelRefused] = "NativeHost.Tests and Platform.Tests/Ipc: a peer of another identity is refused",
        [ErrorCode.UpdateRefused] = "updater tests: an unsigned or wrongly signed release; the dev build answers NotInThisBuild here",
    };

    /// <summary>The page where the user can fix the error (the API's settings link), none for the others.</summary>
    public static string? SettingsLink(ErrorCode code) => code switch
    {
        ErrorCode.UnknownServer or ErrorCode.NoDefaultServer or ErrorCode.HttpNotAllowed or ErrorCode.TokenRefused
            or ErrorCode.ServerUnreachable or ErrorCode.BadResponse or ErrorCode.SecretStoreUnavailable => "/servers",
        _ => null,
    };

    public static ServerInput Server(string name, string token) =>
        new(null, name, ServerKind.Cloud, CloudUrl, "user@example.com", false, true, token);

    private static BridgeRequest Table(ErrorCode code) =>
        new(1, BridgeActions.Copy, new BridgeClick(CloudUrl + "/jira", null, null, null, new BridgeTableError(code, "https://gadgets.example.net")));

    private static Task<Answer> Preview(SignedInApp app, string input) =>
        app.ApiAsync(HttpMethod.Post, "/api/previews", new { input });

    private static Task<Answer> Failing(SignedInApp app, Func<HttpRequest, HttpResponse> jira, string input = CloudUrl + "/browse/ABC-1")
    {
        app.Jira.Handler = jira;
        return Preview(app, input);
    }

    private static async Task<Answer> ClipboardBusy(SignedInApp app)
    {
        var made = await Preview(app, CloudUrl + "/browse/ABC-1");
        app.Clipboard.Failure = new AppException(ErrorCode.ClipboardUnavailable);
        return await app.ApiAsync(HttpMethod.Post, $"/api/previews/{made.Json.GetProperty("id").GetString()}/copy");
    }

    private static void NoDefault(SignedInApp app) =>
        app.Services.GetRequiredService<SettingsStore>().Update(d => d with { Servers = d.Servers.Select(s => s with { IsDefault = false }).ToList() });

    private static void PlainHttpServer(SignedInApp app) =>
        app.Services.GetRequiredService<SettingsStore>().Update(d => d with
        {
            Servers = [.. d.Servers, new JiraServer("plain", "Plain", ServerKind.Server, "http://plain.example.org", null, false, false)],
        });
}
