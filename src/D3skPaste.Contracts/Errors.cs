using System.Text.Json.Serialization;

namespace D3skPaste.Contracts;

/// <summary>Every typed error of the app. The code is stable (API, bridge, tests); the message is for people.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ErrorCode>))]
public enum ErrorCode
{
    InvalidInput,
    UnknownServer,
    NoDefaultServer,
    HttpNotAllowed,
    TokenRefused,
    ServerUnreachable,
    BadResponse,
    ResponseTooLarge,
    InvalidJql,
    NotFound,
    NoIssueMatches,
    NothingToCopy,
    FrameNotReadable,
    TableTooLarge,
    NoTable,
    ClipboardUnavailable,
    SecretStoreUnavailable,
    PortInUse,
    AppNotRunning,
    ChannelRefused,
    MessageTooLarge,
    UnsupportedVersion,
    UnknownAction,
    MalformedMessage,
    DuplicateServer,
    InvalidSettings,
    PreviewNotFound,
    SessionRequired,
    NotInThisBuild,
    UpdateRefused,
    Internal,
}

/// <summary>A problem with one input field (format or server settings).</summary>
/// <param name="Path">The field, for example <c>fields[2].color</c>.</param>
public sealed record FieldError(string Path, string Message);

/// <summary>A typed error: what happened, and what to do about it. It never holds a token.</summary>
public sealed record AppError(ErrorCode Code, string Message, string Action, IReadOnlyList<FieldError>? FieldErrors = null);

/// <summary>Carries an <see cref="AppError"/> through code that cannot return it.</summary>
public sealed class AppException : Exception
{
    public AppException(AppError error)
        : base((error ?? throw new ArgumentNullException(nameof(error))).Message) => Error = error;

    public AppException(ErrorCode code, string? detail = null)
        : this(AppErrors.Of(code, detail))
    {
    }

    public AppError Error { get; }
}

/// <summary>The one place that words the errors.</summary>
public static class AppErrors
{
    private static readonly Dictionary<ErrorCode, (string Message, string Action)> Words = new()
    {
        [ErrorCode.InvalidInput] = ("That is not a Jira link, a JQL query or an issue key.", "Paste an issue or filter link, a JQL query such as project = ABC AND status = Open, or a key such as ABC-1."),
        [ErrorCode.UnknownServer] = ("No configured Jira server matches this address.", "Add the server in settings, then try again."),
        [ErrorCode.NoDefaultServer] = ("No default Jira server is set.", "Choose a default server in settings, or paste a full link."),
        [ErrorCode.HttpNotAllowed] = ("This server uses plain http, which is not allowed.", "Use https, or allow http for this server in settings."),
        [ErrorCode.TokenRefused] = ("The server refused the token.", "Check the email and token of this server in settings, then test it."),
        [ErrorCode.ServerUnreachable] = ("The Jira server could not be reached.", "Check the server address and your network, then try again."),
        [ErrorCode.BadResponse] = ("The Jira server sent an answer this app cannot read.", "Check that the server kind (Cloud or Server) is right in settings."),
        [ErrorCode.ResponseTooLarge] = ("The Jira server's answer is too large.", "Narrow the query and try again."),
        [ErrorCode.InvalidJql] = ("Jira rejected the JQL query.", "Fix the query and try again."),
        [ErrorCode.NotFound] = ("Not found, or your account cannot see it.", "Check the key and the server, and that your account can open the issue."),
        [ErrorCode.NoIssueMatches] = ("No issue matches.", "Change the query or the filter and try again."),
        [ErrorCode.NothingToCopy] = ("There is nothing to copy here.", "Right-click a table, an issue or filter link, or select some JQL."),
        [ErrorCode.FrameNotReadable] = ("The table is in a frame this extension cannot read.", "Open the frame's page on its own, or copy from a page of a configured server."),
        [ErrorCode.TableTooLarge] = ("The table is too large to copy.", "Copy a smaller table."),
        [ErrorCode.NoTable] = ("No table was found under the cursor.", "Right-click inside a table."),
        [ErrorCode.ClipboardUnavailable] = ("The clipboard could not be written; it was left unchanged.", "Close the program that holds the clipboard and try again."),
        [ErrorCode.SecretStoreUnavailable] = ("The system keychain is not available; nothing was changed.", "Unlock or start the keychain, then try again."),
        [ErrorCode.PortInUse] = ("The local port of the app is already in use.", "Quit the program or the other copy of D3SKPASTE that uses it, then start again."),
        [ErrorCode.AppNotRunning] = ("D3SKPASTE is not running.", "Start D3SKPASTE from the Start menu or the Applications folder, then try again."),
        [ErrorCode.ChannelRefused] = ("The app refused the request.", "Run the browser and the app under the same user account."),
        [ErrorCode.MessageTooLarge] = ("The request is too large.", "Select less and try again."),
        [ErrorCode.UnsupportedVersion] = ("The extension and the app do not speak the same version.", "Update the app and the extension to the same version."),
        [ErrorCode.UnknownAction] = ("The app does not know that request.", "Update the app and the extension to the same version."),
        [ErrorCode.MalformedMessage] = ("The request was not understood.", "Reload the extension and try again."),
        [ErrorCode.DuplicateServer] = ("A server with that address already exists.", "Edit the existing server instead."),
        [ErrorCode.InvalidSettings] = ("Some settings are not valid.", "Fix the marked fields."),
        [ErrorCode.PreviewNotFound] = ("That preview is no longer available.", "Run the copy or the preview again."),
        [ErrorCode.SessionRequired] = ("This page is not signed in.", "Open it from the D3SKPASTE tray menu."),
        [ErrorCode.NotInThisBuild] = ("Updates are not part of this build.", "Install a released version to get updates."),
        [ErrorCode.UpdateRefused] = ("The update was refused.", "The release is unsigned, signed with another key or damaged; it was not installed."),
        [ErrorCode.Internal] = ("Something went wrong.", "Try again; if it keeps failing, restart the app."),
    };

    /// <summary>The error for a code; a detail (an origin, Jira's own message) is appended to the message.</summary>
    public static AppError Of(ErrorCode code, string? detail = null, IReadOnlyList<FieldError>? fieldErrors = null)
    {
        var (message, action) = Words[code];
        if (!string.IsNullOrWhiteSpace(detail))
        {
            message = $"{message.TrimEnd('.')}: {detail.Trim()}";
        }

        return new AppError(code, message, action, fieldErrors);
    }
}
