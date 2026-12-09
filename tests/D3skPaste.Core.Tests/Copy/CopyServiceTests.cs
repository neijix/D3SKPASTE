using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Copy;
using D3skPaste.Core.Formats;
using D3skPaste.Core.Jira.Cloud;
using D3skPaste.Core.Jira.Icons;
using D3skPaste.Core.Jira.Server;
using D3skPaste.Core.Jira.Transport;
using D3skPaste.Core.Seams;
using D3skPaste.Core.Settings;
using D3skPaste.Tests.Shared;

namespace D3skPaste.Core.Tests.Copy;

public class CopyServiceTests
{
    private const string CloudBase = "https://acme.atlassian.net";
    private const string ServerBase = "https://jira.example.com";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private sealed class Rig
    {
        public FakeHttp Http { get; } = new();

        public FakeClipboard Clipboard { get; } = new();

        public ManualClock Clock { get; } = new();

        public SettingsStore Settings { get; } = new(new SettingsLocation(null));

        public CopyService Service { get; private set; } = null!;

        public static Rig Make(Func<HttpRequest, HttpResponse> handler, params JiraServer[] servers)
        {
            var rig = new Rig();
            var secrets = new InMemorySecretStore();
            foreach (var s in servers)
            {
                secrets.Write(s.Id, "TOKEN-" + s.Id);
            }

            rig.Settings.Save(new SettingsData(servers, FormatDefaults.Set));
            rig.Http.Handler = handler;
            var transport = new JiraTransport(rig.Http, secrets);
            rig.Service = new CopyService(
                rig.Settings,
                new CloudSearch(transport),
                new ServerSearch(transport),
                new IssueIconService(rig.Http, secrets),
                rig.Clipboard,
                new PreviewStore(rig.Clock));
            return rig;
        }

        public void Format(Func<FormatSet, FormatSet> change) =>
            Settings.Save(Settings.Data with { Formats = change(Settings.Data.Formats) });
    }

    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private static string IssueJson(string key, string baseUrl, int type = 1) =>
        "{\"key\":\"" + key + "\",\"fields\":{\"summary\":\"S " + key + "\",\"issuetype\":{\"name\":\"Bug\",\"iconUrl\":\"" + baseUrl + "/icons/type" + type + ".png\"},\"status\":{\"name\":\"Open\",\"statusCategory\":{\"key\":\"new\"}}}}";

    private static HttpResponse Search(string baseUrl, bool cloud, params string[] keys) =>
        FakeHttp.Json(200, "{\"issues\":[" + string.Join(',', keys.Select((k, i) => IssueJson(k, baseUrl, (i % 2) + 1))) + "]," +
            (cloud ? "\"isLast\":true}" : $"\"total\":{keys.Length}}}"));

    private static HttpResponse IconOrSearch(HttpRequest r, string baseUrl, bool cloud, params string[] keys) =>
        r.Url.AbsolutePath.StartsWith("/icons/", StringComparison.Ordinal)
            ? new HttpResponse(200, new Dictionary<string, string>(), Png)
            : Search(baseUrl, cloud, keys);

    private static CopyRequest Text(string text, string? page = null) => new(text, null, page);

    private static JiraServer Cloud() => Samples.Cloud("cloud", CloudBase, isDefault: true);

    private static JiraServer Server(bool isDefault = true) => Samples.Server("server", ServerBase, isDefault);

    [Fact]
    public async Task A_stored_preview_names_the_server_the_resolve_used_and_a_table_preview_names_none()
    {
        var rig = Rig.Make(r => r.Url.Host == "jira.example.com" ? Search(ServerBase, false, "ABC-1") : Search(CloudBase, true, "ABC-1"), Cloud(), Server(false));

        var routed = await rig.Service.PreviewAsync(Text("project = ABC", page: ServerBase + "/browse/ABC-1"), Ct);
        var table = await rig.Service.PreviewAsync(new CopyRequest(null, Samples.Table(), null), Ct);

        Assert.Equal(Samples.Server("server", ServerBase).Name, rig.Service.GetPreview(routed.Id).ServerName);
        Assert.Null(rig.Service.GetPreview(table.Id).ServerName);
    }

    [Fact]
    public async Task Preview_and_copy_write_the_very_same_rendered_result()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1", "ABC-2"), Cloud());
        var request = Text("project = ABC");

        var preview = await rig.Service.PreviewAsync(request, Ct);
        Assert.Empty(rig.Clipboard.Writes);
        var copied = await rig.Service.CopyPreviewAsync(preview.Id, Ct);
        var direct = await rig.Service.CopyAsync(request, Ct);

        Assert.Same(preview.Result, copied);
        Assert.Equal(preview.Result.Html, rig.Clipboard.Writes[0].Html);
        Assert.Equal(preview.Result.Text, rig.Clipboard.Writes[0].Text);
        Assert.Equal(preview.Result.Html, direct.Html);
        Assert.Equal(preview.Result.Text, rig.Clipboard.Writes[1].Text);
        Assert.Same(preview.Result, rig.Service.GetPreview(preview.Id).Result);
    }

    [Fact]
    public async Task An_issue_key_uses_the_single_format_and_a_filter_or_jql_the_list_format()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1"), Cloud());

        var single = await rig.Service.ResolveAsync(Text("ABC-1"), Ct);
        var list = await rig.Service.ResolveAsync(Text("project = ABC"), Ct);
        var filter = await rig.Service.ResolveAsync(Text(CloudBase + "/issues/?filter=10"), Ct);

        Assert.DoesNotContain("<table", single.Html, StringComparison.Ordinal);
        Assert.Contains("<table", list.Html, StringComparison.Ordinal);
        Assert.Contains("<table", filter.Html, StringComparison.Ordinal);
        Assert.Equal(1, list.Shown);
        Assert.Contains(Uri.EscapeDataString("key = ABC-1"), rig.Http.Requests[0].Url.Query, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("cloud")]
    [InlineData("server")]
    public async Task A_400_on_the_app_built_key_search_is_not_found_but_a_400_on_the_users_jql_stays_invalid(string kind)
    {
        var jira = kind == "cloud" ? Cloud() : Server();
        var rig = Rig.Make(_ => FakeHttp.Json(400, """{"errorMessages":["bad"],"errors":{}}"""), jira);

        var key = await Assert.ThrowsAsync<AppException>(() => rig.Service.CopyAsync(Text("ABC-1"), Ct));
        var link = await Assert.ThrowsAsync<AppException>(() => rig.Service.CopyAsync(Text(jira.BaseUrl + "/browse/ABC-1"), Ct));
        var jql = await Assert.ThrowsAsync<AppException>(() => rig.Service.CopyAsync(Text("project = NOPE"), Ct));

        Assert.Equal(ErrorCode.NotFound, key.Error.Code);
        Assert.Equal(ErrorCode.NotFound, link.Error.Code);
        Assert.Equal(ErrorCode.InvalidJql, jql.Error.Code);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Theory]
    [InlineData("ABC-1", "cloud", ErrorCode.NotFound)]
    [InlineData("ABC-1", "server", ErrorCode.NotFound)]
    [InlineData("project = ABC", "cloud", ErrorCode.NoIssueMatches)]
    [InlineData("project = ABC", "server", ErrorCode.NoIssueMatches)]
    public async Task An_empty_search_is_a_typed_error_and_the_clipboard_is_unwritten(string text, string kind, ErrorCode expected)
    {
        var jira = kind == "cloud" ? Cloud() : Server();
        var rig = Rig.Make(_ => Search(jira.BaseUrl, kind == "cloud"), jira);

        var e = await Assert.ThrowsAsync<AppException>(() => rig.Service.CopyAsync(Text(text), Ct));

        Assert.Equal(expected, e.Error.Code);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Theory]
    [InlineData("not jira at all", null, ErrorCode.InvalidInput)]
    [InlineData("https://other.example.net/browse/ABC-1", null, ErrorCode.UnknownServer)]
    [InlineData("project = ABC", null, ErrorCode.NoDefaultServer)]
    [InlineData("   ", null, ErrorCode.NothingToCopy)]
    public async Task Input_and_routing_errors_leave_the_clipboard_unwritten(string text, string? page, ErrorCode expected)
    {
        var calls = 0;
        var jira = expected == ErrorCode.NoDefaultServer ? Cloud() with { IsDefault = false } : Cloud();
        var rig = Rig.Make(_ => { calls++; return Search(CloudBase, true, "ABC-1"); }, jira);

        var e = await Assert.ThrowsAsync<AppException>(() => rig.Service.CopyAsync(Text(text, page), Ct));

        Assert.Equal(expected, e.Error.Code);
        Assert.Empty(rig.Clipboard.Writes);
        Assert.Equal(0, calls);
    }

    [Theory]
    [InlineData(401, ErrorCode.TokenRefused)]
    [InlineData(500, ErrorCode.BadResponse)]
    public async Task A_jira_failure_is_typed_and_the_clipboard_is_unwritten(int status, ErrorCode expected)
    {
        var rig = Rig.Make(_ => FakeHttp.Json(status, "{}"), Cloud());

        var e = await Assert.ThrowsAsync<AppException>(() => rig.Service.CopyAsync(Text("project = ABC"), Ct));

        Assert.Equal(expected, e.Error.Code);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task An_unreachable_server_is_typed_and_a_clipboard_failure_surfaces_unchanged()
    {
        var down = Rig.Make(_ => throw new AppException(ErrorCode.ServerUnreachable), Cloud());
        var e = await Assert.ThrowsAsync<AppException>(() => down.Service.CopyAsync(Text("project = ABC"), Ct));
        Assert.Equal(ErrorCode.ServerUnreachable, e.Error.Code);
        Assert.Empty(down.Clipboard.Writes);

        var busy = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1"), Cloud());
        busy.Clipboard.Failure = new AppException(ErrorCode.ClipboardUnavailable);
        var c = await Assert.ThrowsAsync<AppException>(() => busy.Service.CopyAsync(Text("project = ABC"), Ct));
        Assert.Equal(ErrorCode.ClipboardUnavailable, c.Error.Code);
    }

    [Fact]
    public async Task A_bare_query_goes_to_the_server_of_its_page_else_the_default()
    {
        var rig = Rig.Make(r => r.Url.Host == "jira.example.com" ? Search(ServerBase, false, "ABC-1") : Search(CloudBase, true, "ABC-1"), Cloud(), Server(false));

        await rig.Service.ResolveAsync(Text("project = ABC", ServerBase + "/dashboard"), Ct);
        await rig.Service.ResolveAsync(Text("project = ABC"), Ct);

        Assert.Equal("jira.example.com", rig.Http.Requests[0].Url.Host);
        Assert.Equal("acme.atlassian.net", rig.Http.Requests[^1].Url.Host);
    }

    [Fact]
    public async Task A_captured_table_is_rendered_with_the_list_format_and_cut_at_500_rows_with_the_note()
    {
        var rig = Rig.Make(_ => throw new InvalidOperationException("no call for a table"), Cloud());

        var small = await rig.Service.CopyAsync(new CopyRequest(null, Samples.Table(), null), Ct);
        var big = await rig.Service.PreviewAsync(new CopyRequest(null, Samples.Table(Constants.MaxCapturedRows + 2), null), Ct);

        Assert.Contains("Open bugs", small.Html, StringComparison.Ordinal);
        Assert.Equal(Constants.MaxCapturedRows, big.Result.Shown);
        Assert.NotNull(big.Result.CutNote);
        Assert.Contains(big.Result.CutNote, big.Result.Text, StringComparison.Ordinal);
        Assert.Single(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task Nothing_to_copy_without_text_or_table()
    {
        var rig = Rig.Make(_ => Search(CloudBase, true), Cloud());

        var e = await Assert.ThrowsAsync<AppException>(() => rig.Service.CopyAsync(new CopyRequest(null, null, null), Ct));

        Assert.Equal(ErrorCode.NothingToCopy, e.Error.Code);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task Only_the_newest_previews_are_kept()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1"), Cloud());
        var first = await rig.Service.PreviewAsync(Text("ABC-1"), Ct);
        for (var i = 1; i < Constants.PreviewsKept; i++)
        {
            await rig.Service.PreviewAsync(Text("ABC-1"), Ct);
        }

        Assert.Equal(first.Id, rig.Service.GetPreview(first.Id).Id);
        await rig.Service.PreviewAsync(Text("ABC-1"), Ct);

        var gone = Assert.Throws<AppException>(() => rig.Service.GetPreview(first.Id));
        Assert.Equal(ErrorCode.PreviewNotFound, gone.Error.Code);
        var e = await Assert.ThrowsAsync<AppException>(() => rig.Service.CopyPreviewAsync(first.Id, Ct));
        Assert.Equal(ErrorCode.PreviewNotFound, e.Error.Code);
        Assert.Empty(rig.Clipboard.Writes);
    }

    [Fact]
    public async Task A_preview_expires_after_its_maximum_age()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1"), Cloud());
        var item = await rig.Service.PreviewAsync(Text("ABC-1"), Ct);

        rig.Clock.Advance(Constants.PreviewMaxAge - TimeSpan.FromSeconds(1));
        Assert.Equal(item.Id, rig.Service.GetPreview(item.Id).Id);
        rig.Clock.Advance(TimeSpan.FromSeconds(1));

        var e = Assert.Throws<AppException>(() => rig.Service.GetPreview(item.Id));
        Assert.Equal(ErrorCode.PreviewNotFound, e.Error.Code);
        Assert.Throws<AppException>(() => rig.Service.GetPreview("unknown"));
        Assert.Throws<AppException>(() => rig.Service.GetPreview(null));
    }

    [Fact]
    public async Task Icons_are_fetched_once_per_distinct_url_and_embedded()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1", "ABC-2", "ABC-3", "ABC-4"), Cloud());

        var result = await rig.Service.CopyAsync(Text("project = ABC"), Ct);

        var icons = rig.Http.Requests.Where(r => r.Url.AbsolutePath.StartsWith("/icons/", StringComparison.Ordinal)).Select(r => r.Url.AbsolutePath).ToList();
        Assert.Equal(["/icons/type1.png", "/icons/type2.png"], icons.Order().ToList());
        Assert.Contains("data:image/png;base64," + Convert.ToBase64String(Png), result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_single_issue_fetches_its_one_icon()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1"), Cloud());

        var result = await rig.Service.CopyAsync(Text("ABC-1"), Ct);

        Assert.Single(rig.Http.Requests, r => r.Url.AbsolutePath.StartsWith("/icons/", StringComparison.Ordinal));
        Assert.Contains("data:image/png;base64,", result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_icon_is_requested_when_the_format_does_not_want_one()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1"), Cloud());
        rig.Format(f => new FormatSet(f.Single with { Icons = false }, f.List with { Fields = [.. f.List.Fields.Where(x => x.Field != FieldIds.IssueType)] }));

        await rig.Service.CopyAsync(Text("ABC-1"), Ct);
        await rig.Service.CopyAsync(Text("project = ABC"), Ct);
        rig.Format(f => new FormatSet(f.Single, f.List with { Icons = false, Fields = FormatDefaults.List.Fields }));
        await rig.Service.CopyAsync(Text("project = ABC"), Ct);

        Assert.DoesNotContain(rig.Http.Requests, r => r.Url.AbsolutePath.StartsWith("/icons/", StringComparison.Ordinal));
        Assert.Equal(3, rig.Clipboard.Writes.Count);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(404)]
    public async Task A_failed_icon_never_fails_the_copy(int status)
    {
        var rig = Rig.Make(
            r => r.Url.AbsolutePath.StartsWith("/icons/", StringComparison.Ordinal) ? FakeHttp.Json(status, "{}") : Search(CloudBase, true, "ABC-1"),
            Cloud());

        var one = await rig.Service.CopyAsync(Text("ABC-1"), Ct);
        var many = await rig.Service.CopyAsync(Text("project = ABC"), Ct);

        Assert.Contains("ABC-1", one.Text, StringComparison.Ordinal);
        Assert.Contains("ABC-1", many.Text, StringComparison.Ordinal);
        Assert.Equal(2, rig.Clipboard.Writes.Count);
        Assert.Contains("Bug", Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(many.Text)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_kept_preview_keeps_the_source_that_renders_to_its_stored_result()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1", "ABC-2"), Cloud());
        var format = rig.Settings.Data.Formats;

        var single = await rig.Service.PreviewAsync(Text("ABC-1"), Ct);
        var list = await rig.Service.PreviewAsync(Text("project = ABC"), Ct);
        var table = await rig.Service.PreviewAsync(new CopyRequest(null, Samples.Table(), null), Ct);

        var one = Assert.IsType<IssuePreviewSource>(single.Source);
        Assert.Equal(FormatKind.Single, one.Kind);
        Assert.Equal("ABC-1", one.Issue.Key);
        Assert.NotNull(one.Icon);
        Assert.Equal(single.Result, one.Render(format.Single));
        var search = Assert.IsType<SearchPreviewSource>(list.Source);
        Assert.Equal(FormatKind.List, search.Kind);
        Assert.Equal("project = ABC", search.Jql);
        Assert.Equal(Cloud().Name, search.Server.Name);
        Assert.Equal(list.Result, search.Render(format.List));
        var captured = Assert.IsType<TablePreviewSource>(table.Source);
        Assert.Equal(FormatKind.List, captured.Kind);
        Assert.Equal(table.Result, captured.Render(format.List));
    }

    [Fact]
    public async Task A_preview_fetches_icons_the_saved_format_hides_and_copy_now_does_not()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1", "ABC-2"), Cloud());
        rig.Format(f => new FormatSet(f.Single with { Icons = false }, f.List with { Icons = false }));
        var icons = () => rig.Http.Requests.Count(r => r.Url.AbsolutePath.StartsWith("/icons/", StringComparison.Ordinal));

        await rig.Service.CopyAsync(Text("ABC-1"), Ct);
        await rig.Service.CopyAsync(Text("project = ABC"), Ct);
        Assert.Equal(0, icons());

        var single = await rig.Service.PreviewAsync(Text("ABC-1"), Ct);
        Assert.Equal(1, icons());
        var list = await rig.Service.PreviewAsync(Text("project = ABC"), Ct);
        Assert.Equal(2, icons()); // type1 is cached by the icon service

        Assert.NotNull(Assert.IsType<IssuePreviewSource>(single.Source).Icon);
        Assert.Equal(2, Assert.IsType<SearchPreviewSource>(list.Source).Icons.Count);
        var shown = rig.Settings.Data.Formats.Single with { Icons = true };
        Assert.Contains("data:image/png;base64,", single.Source.Render(shown).Html, StringComparison.Ordinal);
        Assert.DoesNotContain("data:image", single.Result.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_icon_never_fails_the_preview()
    {
        var rig = Rig.Make(
            r => r.Url.AbsolutePath.StartsWith("/icons/", StringComparison.Ordinal) ? FakeHttp.Json(500, "{}") : Search(CloudBase, true, "ABC-1"),
            Cloud());

        var single = await rig.Service.PreviewAsync(Text("ABC-1"), Ct);
        var list = await rig.Service.PreviewAsync(Text("project = ABC"), Ct);

        Assert.Null(Assert.IsType<IssuePreviewSource>(single.Source).Icon);
        Assert.Empty(Assert.IsType<SearchPreviewSource>(list.Source).Icons);
        Assert.Contains("ABC-1", list.Result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_kept_preview_renders_with_a_draft_without_any_request_or_change_to_the_stored_result()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1", "ABC-2"), Cloud());
        var single = await rig.Service.PreviewAsync(Text("ABC-1"), Ct);
        var table = await rig.Service.PreviewAsync(new CopyRequest(null, Samples.Table(), null), Ct);
        var calls = rig.Http.Requests.Count;
        var draft = rig.Settings.Data.Formats.Single with { Icons = true, Fields = [new FormatField(FieldIds.Key)] };

        var changed = rig.Service.RenderPreview(single.Id, draft);
        var same = rig.Service.RenderPreview(single.Id, rig.Settings.Data.Formats.Single);
        var other = rig.Service.RenderPreview(table.Id, draft); // a draft of the other kind is not an error

        Assert.Equal(FormatKind.Single, changed.Kind);
        Assert.NotEqual(single.Result.Html, changed.Result.Html);
        Assert.Equal(single.Result, same.Result);
        Assert.Equal(FormatKind.List, other.Kind);
        Assert.Equal(calls, rig.Http.Requests.Count);
        Assert.Empty(rig.Clipboard.Writes);
        Assert.Same(single.Result, rig.Service.GetPreview(single.Id).Result);
    }

    [Fact]
    public async Task Rendering_a_kept_preview_refuses_an_unknown_id_and_an_invalid_draft()
    {
        var rig = Rig.Make(r => IconOrSearch(r, CloudBase, true, "ABC-1"), Cloud());
        var item = await rig.Service.PreviewAsync(Text("ABC-1"), Ct);

        var unknown = Assert.Throws<AppException>(() => rig.Service.RenderPreview("nope", FormatDefaults.Single));
        Assert.Equal(ErrorCode.PreviewNotFound, unknown.Error.Code);
        var bad = Assert.Throws<AppException>(() => rig.Service.RenderPreview(item.Id, FormatDefaults.Single with { HeaderColor = "red" }));
        Assert.Equal(ErrorCode.InvalidSettings, bad.Error.Code);
        Assert.Equal("headerColor", Assert.Single(bad.Error.FieldErrors!).Path);
    }
}
