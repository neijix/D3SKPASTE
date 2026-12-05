using System.Text;
using System.Text.Json;
using D3skPaste.Contracts;
using D3skPaste.Core.Bridge;
using D3skPaste.Core.Copy;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Jira.Cloud;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Jira.Server;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Settings;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Bridge;

public class BridgeHandlerTests
{
    private const string SecretToken = "TOKEN-SECRET-9f3a";
    private const string Marker = "ZZMARKERZZ";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Actions : IBridgeActions
    {
        public List<string?> Opened { get; } = [];

        public TaskCompletionSource Quit_ { get; } = new();

        public void OpenPreview(string? previewId) => Opened.Add(previewId);

        public void Quit() => Quit_.TrySetResult();
    }

    private sealed class Rig
    {
        public FakeClipboard Clipboard { get; } = new();

        public Actions Actions { get; } = new();

        public List<string> Log { get; } = [];

        public PreviewStore Previews { get; } = new();

        public BridgeHandler Handler { get; }

        public Rig(params JiraServer[] servers)
        {
            var http = new FakeHttp
            {
                Handler = _ => FakeHttp.Json(200, "{\"issues\":[{\"key\":\"ABC-1\",\"fields\":{\"summary\":\"S\",\"issuetype\":{\"name\":\"Bug\"},\"status\":{\"name\":\"Open\",\"statusCategory\":{\"key\":\"new\"}}}}],\"isLast\":true}"),
            };
            var secrets = new InMemorySecretStore();
            foreach (var s in servers)
            {
                secrets.Write(s.Id, SecretToken);
            }

            var settings = new SettingsStore(new SettingsLocation(null));
            settings.Save(new SettingsData(servers, FormatDefaults.Set));
            var transport = new JiraTransport(http, secrets);
            var copy = new CopyService(settings, new CloudSearch(transport), new ServerSearch(transport), new IssueIconService(http, secrets), Clipboard, Previews);
            Handler = new BridgeHandler(copy, settings, Actions, new BridgeStatus("dev", "0.1.0"), Log.Add, TimeSpan.Zero);
        }

        public async Task<(BridgeResponse Answer, string Raw)> SendAsync(object request)
        {
            var raw = Encoding.UTF8.GetString(await Handler.HandleAsync(JsonSerializer.SerializeToUtf8Bytes(request, Web), Ct));
            return (JsonSerializer.Deserialize<BridgeResponse>(raw, Web)!, raw);
        }
    }

    private static Rig Default() => new(
        Samples.Cloud("cloud", "https://acme.atlassian.net", isDefault: true),
        Samples.Server("server", "https://jira.example.com/jira"),
        Samples.Cloud("again", "https://acme.atlassian.net/other"));

    private static BridgeRequest Request(string action, BridgeClick? click = null) => new(BridgeProtocol.Version, action, click);

    private static BridgeClick Click(string? selection = null, string? link = null, BridgeTableError? error = null) =>
        new("https://acme.atlassian.net/browse/ABC-9", selection, link, null, error);

    [Fact]
    public async Task Status_answers_identity_and_version()
    {
        var (answer, _) = await Default().SendAsync(Request(BridgeActions.Status));

        Assert.True(answer.Ok);
        Assert.Equal(new BridgeStatus("dev", "0.1.0"), answer.Status);
    }

    [Fact]
    public async Task Origins_holds_only_distinct_origins_no_token_no_settings_no_names()
    {
        var (answer, raw) = await Default().SendAsync(Request(BridgeActions.Origins));

        Assert.True(answer.Ok);
        Assert.Equal(["https://acme.atlassian.net", "https://jira.example.com"], answer.Origins);
        Assert.DoesNotContain(SecretToken, raw, StringComparison.Ordinal);
        Assert.DoesNotContain("Acme", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("user@example.com", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com/jira", raw, StringComparison.Ordinal);
        using var doc = JsonDocument.Parse(raw);
        var names = doc.RootElement.EnumerateObject().Where(p => p.Value.ValueKind != JsonValueKind.Null).Select(p => p.Name).Order().ToArray();
        Assert.Equal(["ok", "origins", "version"], names);
    }

    [Fact]
    public async Task Copy_writes_the_clipboard_from_the_decided_item_and_reports_shown()
    {
        var rig = Default();

        var (answer, _) = await rig.SendAsync(Request(BridgeActions.Copy, Click(selection: "note", link: "https://acme.atlassian.net/browse/ABC-1")));

        Assert.True(answer.Ok);
        Assert.Equal(1, answer.Shown);
        Assert.Single(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task Copy_with_nothing_usable_is_a_typed_error_and_the_clipboard_is_unwritten()
    {
        var rig = Default();

        var (nothing, _) = await rig.SendAsync(Request(BridgeActions.Copy, Click()));
        var (frame, _) = await rig.SendAsync(Request(BridgeActions.Copy, Click(error: new BridgeTableError(ErrorCode.FrameNotReadable, "https://gadgets.example.net"))));
        var (noClick, _) = await rig.SendAsync(Request(BridgeActions.Copy));

        Assert.Equal(ErrorCode.NothingToCopy, nothing.Error?.Code);
        Assert.Equal(ErrorCode.FrameNotReadable, frame.Error?.Code);
        Assert.Equal(ErrorCode.MalformedMessage, noClick.Error?.Code);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task Open_preview_without_a_click_opens_an_empty_preview()
    {
        var rig = Default();

        var (answer, _) = await rig.SendAsync(Request(BridgeActions.OpenPreview));

        Assert.True(answer.Ok);
        Assert.Equal([null], rig.Actions.Opened);
    }

    [Fact]
    public async Task Open_preview_with_a_click_opens_the_stored_preview_by_id_and_leaves_the_clipboard()
    {
        var rig = Default();

        var (answer, _) = await rig.SendAsync(Request(BridgeActions.OpenPreview, Click(link: "https://acme.atlassian.net/browse/ABC-1")));

        Assert.True(answer.Ok);
        var id = Assert.Single(rig.Actions.Opened);
        Assert.NotNull(id);
        Assert.Equal(1, rig.Previews.Get(id).Result.Shown);
        Assert.Equal(1, answer.Shown);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task Open_preview_with_nothing_usable_opens_no_page_and_answers_the_error()
    {
        var rig = Default();

        var (answer, _) = await rig.SendAsync(Request(BridgeActions.OpenPreview, Click()));

        Assert.Equal(ErrorCode.NothingToCopy, answer.Error?.Code);
        Assert.Empty(rig.Actions.Opened);
    }

    [Fact]
    public async Task Quit_answers_then_asks_the_app_to_quit()
    {
        var rig = Default();

        var (answer, _) = await rig.SendAsync(Request(BridgeActions.Quit));
        await rig.Actions.Quit_.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.True(answer.Ok);
    }

    [Fact]
    public async Task Unknown_version_unknown_action_and_malformed_payloads_are_refused_and_do_nothing()
    {
        var rig = Default();

        var (version, _) = await rig.SendAsync(new BridgeRequest(99, BridgeActions.Quit));
        var (action, _) = await rig.SendAsync(Request("format-disk"));
        var raw = await rig.Handler.HandleAsync("{not json"u8.ToArray(), Ct);
        var bad = JsonSerializer.Deserialize<BridgeResponse>(raw, Web)!;
        var big = JsonSerializer.Deserialize<BridgeResponse>(await rig.Handler.HandleAsync(new byte[Constants.MaxBrowserRequestBytes + 1], Ct), Web)!;

        Assert.Equal(ErrorCode.UnsupportedVersion, version.Error?.Code);
        Assert.Equal(ErrorCode.UnknownAction, action.Error?.Code);
        Assert.Equal(ErrorCode.MalformedMessage, bad.Error?.Code);
        Assert.Equal(ErrorCode.MessageTooLarge, big.Error?.Code);
        Assert.False(rig.Actions.Quit_.Task.IsCompleted);
        Assert.Empty(rig.Actions.Opened);
    }

    [Fact]
    public async Task No_answer_and_no_log_echoes_the_content_of_a_click()
    {
        var rig = Default();
        var secretPath = "https://other.example.org/" + Marker + "?q=" + Marker;
        var clicks = new[]
        {
            Click(selection: Marker + " words", link: secretPath),
            Click(selection: "project = " + Marker, link: secretPath),
            Click(link: secretPath),
            Click(selection: Marker),
        };

        foreach (var click in clicks)
        {
            foreach (var action in new[] { BridgeActions.Copy, BridgeActions.OpenPreview })
            {
                var (_, raw) = await rig.SendAsync(Request(action, click));
                Assert.DoesNotContain(Marker, raw, StringComparison.Ordinal);
            }
        }

        Assert.DoesNotContain(rig.Log, line => line.Contains(Marker, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unexpected_failure_is_an_internal_error_that_names_only_the_type_in_the_log()
    {
        var rig = Default();
        rig.Clipboard.Failure = null;
        var throwing = new BridgeHandler(null!, new SettingsStore(new SettingsLocation(null)), rig.Actions, new BridgeStatus("dev", "1"), rig.Log.Add);

        var raw = await throwing.HandleAsync(JsonSerializer.SerializeToUtf8Bytes(Request(BridgeActions.Copy, Click(selection: "project = " + Marker)), Web), Ct);

        var answer = JsonSerializer.Deserialize<BridgeResponse>(raw, Web)!;
        Assert.Equal(ErrorCode.Internal, answer.Error?.Code);
        Assert.DoesNotContain(Marker, Encoding.UTF8.GetString(raw), StringComparison.Ordinal);
        Assert.DoesNotContain(rig.Log, line => line.Contains(Marker, StringComparison.Ordinal));
    }
}
