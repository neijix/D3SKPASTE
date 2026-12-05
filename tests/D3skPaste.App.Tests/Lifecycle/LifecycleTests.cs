using D3skPaste.App.Lifecycle;
using D3skPaste.Core.Seams;
using D3skPaste.Platform.Ipc;
using D3skPaste.Tests.Shared;
using D3skPaste.Web.Session;

namespace D3skPaste.App.Tests.Lifecycle;

public class LifecycleTests
{
    private const int Port = 4871;

    private sealed class Disposed : IAsyncDisposable
    {
        public int Count { get; private set; }

        public ValueTask DisposeAsync()
        {
            Count++;
            return ValueTask.CompletedTask;
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string NewChannel() => "d3skpaste-test-" + Guid.NewGuid().ToString("N");

    private static (PageLauncher Launcher, FakePageOpener Opener, PageSessions Sessions) NewLauncher()
    {
        var opener = new FakePageOpener();
        var sessions = new PageSessions(Port);
        return (new PageLauncher(sessions, opener, Port), opener, sessions);
    }

    private static string Token(Uri url) => url.Fragment["#token=".Length..];

    [Fact]
    public void Preview_opens_with_the_token_in_the_fragment_only()
    {
        var (launcher, opener, sessions) = NewLauncher();

        launcher.OpenPreview();

        var url = Assert.Single(opener.Opened);
        Assert.Equal("http://127.0.0.1:4871/preview", url.GetLeftPart(UriPartial.Path));
        Assert.Equal(string.Empty, url.Query);
        Assert.StartsWith("#token=", url.Fragment, StringComparison.Ordinal);
        Assert.DoesNotContain(Token(url), url.AbsolutePath, StringComparison.Ordinal);
        Assert.NotNull(sessions.Exchange(Token(url), null));
    }

    [Fact]
    public void Stored_preview_and_settings_open_their_pages_and_each_open_has_a_fresh_token()
    {
        var (launcher, opener, _) = NewLauncher();

        launcher.OpenPreview("p 1");
        launcher.OpenSettings();
        launcher.OpenSettings();

        Assert.Equal("/preview", opener.Opened[0].AbsolutePath);
        Assert.Equal("?id=p%201", opener.Opened[0].Query);
        Assert.Equal("/servers", opener.Opened[1].AbsolutePath);
        Assert.Equal(3, opener.Opened.Select(Token).Distinct().Count());
    }

    [Fact]
    public void A_path_with_a_fragment_is_refused_so_no_token_can_land_elsewhere()
    {
        var (launcher, opener, _) = NewLauncher();

        Assert.Throws<ArgumentException>(() => launcher.Open("/preview#x"));
        Assert.Throws<ArgumentException>(() => launcher.Open("preview"));
        Assert.Empty(opener.Opened);
    }

    [Fact]
    public async Task A_second_start_asks_the_first_to_open_the_preview_and_gets_no_instance()
    {
        var channel = NewChannel();
        var (launcher, opener, _) = NewLauncher();
        await using var first = await AppInstance.TryStartAsync(channel, LifecycleChannel.Handler(launcher, () => { }));

        var second = await AppInstance.TryStartAsync(channel, LifecycleChannel.Handler(launcher, () => { }));

        Assert.NotNull(first);
        Assert.Null(second);
        Assert.Equal("/preview", Assert.Single(opener.Opened).AbsolutePath);
    }

    [Fact]
    public async Task A_second_start_that_must_not_ask_leaves_without_opening_anything()
    {
        var channel = NewChannel();
        var (launcher, opener, _) = NewLauncher();
        await using var first = await AppInstance.TryStartAsync(channel, LifecycleChannel.Handler(launcher, () => { }));

        var second = await AppInstance.TryStartAsync(channel, LifecycleChannel.Handler(launcher, () => { }), askFirst: false);

        Assert.NotNull(first);
        Assert.Null(second);
        Assert.Empty(opener.Opened);
    }

    [Fact]
    public async Task Quit_is_answered_then_asks_the_app_to_end()
    {
        var channel = NewChannel();
        var (launcher, _, _) = NewLauncher();
        var quit = new TaskCompletionSource();
        await using var app = await AppInstance.TryStartAsync(channel, LifecycleChannel.Handler(launcher, () => quit.TrySetResult()));

        var result = await LifecycleChannel.QuitAsync(channel, Ct);

        Assert.Equal(QuitResult.Quit, result);
        await quit.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
    }

    [Fact]
    public async Task Quit_reports_not_running_when_nobody_listens()
    {
        Assert.Equal(QuitResult.NotRunning, await LifecycleChannel.QuitAsync(NewChannel(), Ct));
    }

    [Fact]
    public async Task Quit_reports_refused_when_the_answer_is_not_ok_or_not_readable()
    {
        var unknown = NewChannel();
        await using var refusing = LocalChannelServer.Start(unknown, (_, _) => Task.FromResult("""{"version":1,"ok":false}"""u8.ToArray()));
        await using var garbage = LocalChannelServer.Start(unknown + "g", (_, _) => Task.FromResult("nope"u8.ToArray()));

        Assert.Equal(QuitResult.Refused, await LifecycleChannel.QuitAsync(unknown, Ct));
        Assert.Equal(QuitResult.Refused, await LifecycleChannel.QuitAsync(unknown + "g", Ct));
    }

    [Fact]
    public async Task Other_actions_go_to_the_bridge_handler_or_are_refused()
    {
        var channel = NewChannel();
        var (launcher, _, _) = NewLauncher();
        await using var app = await AppInstance.TryStartAsync(channel, LifecycleChannel.Handler(launcher, () => { }));
        var status = """{"version":1,"action":"status"}"""u8.ToArray();
        var bad = """{"version":9,"action":"status"}"""u8.ToArray();

        var unknown = System.Text.Encoding.UTF8.GetString(await LocalChannelClient.SendAsync(channel, status, ct: Ct));
        var version = System.Text.Encoding.UTF8.GetString(await LocalChannelClient.SendAsync(channel, bad, ct: Ct));

        Assert.Contains("UnknownAction", unknown, StringComparison.Ordinal);
        Assert.Contains("UnsupportedVersion", version, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Open_preview_with_a_click_goes_to_the_bridge_handler_or_is_refused_never_an_empty_preview()
    {
        var (launcher, opener, _) = NewLauncher();
        var request = """{"version":1,"action":"openPreview","click":{"pageUrl":"https://jira.example.com/","selection":"ABC-1","link":null,"table":null,"tableError":null}}"""u8.ToArray();
        var withOther = NewChannel();
        var without = NewChannel();
        var forwarded = false;
        await using var a = await AppInstance.TryStartAsync(withOther, LifecycleChannel.Handler(launcher, () => { }, (_, _) =>
        {
            forwarded = true;
            return Task.FromResult("""{"version":1,"ok":true}"""u8.ToArray());
        }));
        await using var b = await AppInstance.TryStartAsync(without, LifecycleChannel.Handler(launcher, () => { }));

        await LocalChannelClient.SendAsync(withOther, request, ct: Ct);
        var refused = System.Text.Encoding.UTF8.GetString(await LocalChannelClient.SendAsync(without, request, ct: Ct));

        Assert.True(forwarded);
        Assert.Contains("UnknownAction", refused, StringComparison.Ordinal);
        Assert.Contains("\"ok\":false", refused, StringComparison.Ordinal);
        Assert.Empty(opener.Opened);
    }

    [Fact]
    public async Task Disposing_releases_the_channel_and_the_page_server()
    {
        var channel = NewChannel();
        var (launcher, _, _) = NewLauncher();
        var server = new Disposed();
        var app = await AppInstance.TryStartAsync(channel, LifecycleChannel.Handler(launcher, () => { }), server);

        await app!.DisposeAsync();

        Assert.Equal(1, server.Count);
        Assert.False(await LifecycleChannel.AskToOpenPreviewAsync(channel, Ct));
        await using var again = await AppInstance.TryStartAsync(channel, LifecycleChannel.Handler(launcher, () => { }));
        Assert.NotNull(again);
    }
}
