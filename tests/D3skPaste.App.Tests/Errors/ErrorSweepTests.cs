using D3skPaste.App.Tests.Leaks;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;
using D3skPaste.Tests.Shared;
using D3skPaste.Web.Endpoints;

namespace D3skPaste.App.Tests.Errors;

/// <summary>AC10: every error of the design reaches the user with its message, and the clipboard keeps what it held.</summary>
public class ErrorSweepTests
{
    public static TheoryData<ErrorCode> ApiKinds => [.. ErrorCases.Api.Keys];

    public static TheoryData<ErrorCode> BridgeKinds => [.. ErrorCases.Bridge.Keys];

    [Fact]
    public void Every_error_kind_is_driven_here_or_names_the_test_that_covers_it()
    {
        var named = ErrorCases.Api.Keys.Concat(ErrorCases.Bridge.Keys).Concat(ErrorCases.Elsewhere.Keys).ToList();

        Assert.Equal(Enum.GetValues<ErrorCode>().OrderBy(c => c), named.OrderBy(c => c));
        Assert.Equal(named.Count, named.Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(ApiKinds))]
    public async Task A_page_error_shows_its_message_and_action_and_the_clipboard_is_unchanged(ErrorCode code)
    {
        await using var app = await ReadyAsync();
        var before = app.Clipboard.Writes.ToList();

        var answer = await ErrorCases.Api[code](app);

        var expected = AppErrors.Of(code);
        Assert.Equal(ApiProblems.StatusOf(code), answer.Status);
        Assert.StartsWith("application/problem+json", ContentType(answer), StringComparison.Ordinal);
        Assert.Equal(code.ToString(), answer.Json.GetProperty("code").GetString());
        Assert.StartsWith(expected.Message.TrimEnd('.'), answer.Json.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(expected.Action, answer.Json.GetProperty("action").GetString());
        Assert.Equal(ErrorCases.SettingsLink(code), SettingsLinkOf(answer));
        Assert.DoesNotContain("   at ", answer.Body, StringComparison.Ordinal);
        Assert.Equal(before, app.Clipboard.Writes);
    }

    [Theory]
    [MemberData(nameof(BridgeKinds))]
    public async Task A_bridge_error_carries_its_message_and_the_clipboard_is_unchanged(ErrorCode code)
    {
        await using var app = await ReadyAsync();
        var before = app.Clipboard.Writes.ToList();

        var answer = await app.BridgeAsync(ErrorCases.Bridge[code]);

        var expected = AppErrors.Of(code);
        Assert.False(answer.Ok);
        Assert.Equal(code, answer.Error!.Code);
        Assert.StartsWith(expected.Message.TrimEnd('.'), answer.Error.Message, StringComparison.Ordinal);
        Assert.Equal(expected.Action, answer.Error.Action);
        Assert.Equal(before, app.Clipboard.Writes);
    }

    [Fact]
    public async Task A_server_error_on_a_copy_from_the_bridge_leaves_the_clipboard_and_names_the_fix()
    {
        await using var app = await ReadyAsync();
        var before = app.Clipboard.Writes.ToList();
        app.Jira.Handler = _ => FakeHttp.Json(401, "{}");
        var click = new BridgeClick(ErrorCases.CloudUrl + "/jira", null, ErrorCases.CloudUrl + "/browse/ABC-1", null, null);

        var answer = await app.BridgeAsync(new BridgeRequest(1, BridgeActions.Copy, click));

        Assert.Equal(ErrorCode.TokenRefused, answer.Error!.Code);
        Assert.Equal(AppErrors.Of(ErrorCode.TokenRefused).Message, answer.Error.Message);
        Assert.Equal(before, app.Clipboard.Writes);
    }

    [Fact]
    public async Task A_wrong_server_edit_and_a_wrong_format_show_field_errors_and_change_nothing()
    {
        await using var app = await ReadyAsync();
        var formats = await app.ApiAsync(HttpMethod.Get, "/api/formats");
        var broken = formats.Json.GetProperty("formats").GetRawText().Replace("\"color\":null", "\"color\":\"red\"");

        var saved = await app.ApiAsync(HttpMethod.Put, "/api/formats", System.Text.Json.JsonDocument.Parse(broken).RootElement);
        var after = await app.ApiAsync(HttpMethod.Get, "/api/formats");

        Assert.Equal(400, saved.Status);
        Assert.Equal("InvalidSettings", saved.Json.GetProperty("code").GetString());
        Assert.NotEmpty(saved.Json.GetProperty("fieldErrors").EnumerateArray());
        Assert.Equal(formats.Body, after.Body);
    }

    [Fact]
    public async Task A_keychain_failure_on_adding_a_server_says_why_and_saves_no_server()
    {
        await using var app = await ReadyAsync();
        app.Secrets.Failure = new AppException(ErrorCode.SecretStoreUnavailable);

        var added = await app.ApiAsync(HttpMethod.Post, "/api/servers", ErrorCases.Server("Other", "tok-2") with { BaseUrl = "https://second.atlassian.net" });
        var list = await app.ApiAsync(HttpMethod.Get, "/api/servers");

        Assert.Equal(503, added.Status);
        Assert.StartsWith(AppErrors.Of(ErrorCode.SecretStoreUnavailable).Message.TrimEnd('.'), added.Json.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Single(list.Json.GetProperty("servers").EnumerateArray());
    }

    private static string? ContentType(Answer answer) =>
        answer.Headers.Split('\n').FirstOrDefault(h => h.StartsWith("Content-Type:", StringComparison.OrdinalIgnoreCase))?["Content-Type:".Length..].Trim();

    private static string? SettingsLinkOf(Answer answer) =>
        answer.Json.TryGetProperty("settingsLink", out var link) && link.ValueKind == System.Text.Json.JsonValueKind.String ? link.GetString() : null;

    // A default server with a token, and one earlier successful copy so "unchanged" means something.
    private static async Task<SignedInApp> ReadyAsync()
    {
        var app = new SignedInApp();
        app.Jira.Handler = FakeJira.Honest;
        await app.StartAsync();
        await app.ApiAsync(HttpMethod.Post, "/api/servers", ErrorCases.Server("Cloud", "tok-1"));
        var click = new BridgeClick(ErrorCases.CloudUrl + "/jira", null, ErrorCases.CloudUrl + "/browse/ABC-1", null, null);
        var copied = await app.BridgeAsync(new BridgeRequest(1, BridgeActions.Copy, click));
        Assert.True(copied.Ok);
        Assert.Single(app.Clipboard.Writes);
        return app;
    }
}
