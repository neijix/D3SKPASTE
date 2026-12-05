using D3skPaste.Contracts;
using D3skPaste.Core.Seams;
using D3skPaste.Platform.Mac.Clipboard;

namespace D3skPaste.Platform.Tests.Mac.Clipboard;

public class MacClipboardTests
{
    private sealed class FakePasteboard(params bool[] answers) : IPasteboard
    {
        public List<IReadOnlyList<PasteboardEntry>> Writes { get; } = [];

        public bool TryWrite(IReadOnlyList<PasteboardEntry> entries)
        {
            Writes.Add(entries);
            var answer = answers.Length == 0 ? true : answers[Math.Min(Writes.Count - 1, answers.Length - 1)];
            return answer;
        }
    }

    private static MacClipboard Make(IPasteboard pasteboard, int attempts = 3) =>
        new(pasteboard, attempts, TimeSpan.Zero, TimeProvider.System);

    [Fact]
    public void Entries_hold_html_and_text_together_html_first()
    {
        var entries = MacClipboard.BuildEntries(new ClipboardPayload("<b>x</b>", "x"));

        Assert.Equal(
            [new PasteboardEntry("public.html", "<b>x</b>"), new PasteboardEntry("public.utf8-plain-text", "x")],
            entries);
    }

    [Fact]
    public async Task One_write_carries_both_formats()
    {
        var pasteboard = new FakePasteboard();

        await Make(pasteboard).WriteAsync(new ClipboardPayload("<i>é</i>", "é"), CancellationToken.None);

        var write = Assert.Single(pasteboard.Writes);
        Assert.Equal(2, write.Count);
    }

    [Fact]
    public async Task A_refusal_is_retried_then_succeeds()
    {
        var pasteboard = new FakePasteboard(false, false, true);

        await Make(pasteboard).WriteAsync(new ClipboardPayload("<b>x</b>", "x"), CancellationToken.None);

        Assert.Equal(3, pasteboard.Writes.Count);
    }

    [Fact]
    public async Task A_refusal_on_every_attempt_is_a_typed_error()
    {
        var pasteboard = new FakePasteboard(false);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            Make(pasteboard).WriteAsync(new ClipboardPayload("<b>x</b>", "x"), CancellationToken.None));

        Assert.Equal(ErrorCode.ClipboardUnavailable, ex.Error.Code);
        Assert.Equal(3, pasteboard.Writes.Count);
    }

    [Fact]
    public async Task A_missing_native_runtime_is_a_typed_error_without_retry()
    {
        var pasteboard = new ThrowingPasteboard(new DllNotFoundException("libobjc"));

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            Make(pasteboard).WriteAsync(new ClipboardPayload("<b>x</b>", "x"), CancellationToken.None));

        Assert.Equal(ErrorCode.ClipboardUnavailable, ex.Error.Code);
        Assert.Equal(1, pasteboard.Calls);
    }

    [Fact]
    public async Task A_cancelled_token_stops_before_writing()
    {
        var pasteboard = new FakePasteboard();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Make(pasteboard).WriteAsync(new ClipboardPayload("<b>x</b>", "x"), cts.Token));

        Assert.Empty(pasteboard.Writes);
    }

    [Fact]
    public async Task Module_registers_nothing_off_a_mac()
    {
        var services = new CountingServices();

        new MacClipboardModule().Register(services);

        Assert.Equal(OperatingSystem.IsMacOS() ? 1 : 0, services.Count);
        await Task.CompletedTask;
    }

    private sealed class ThrowingPasteboard(Exception error) : IPasteboard
    {
        public int Calls { get; private set; }

        public bool TryWrite(IReadOnlyList<PasteboardEntry> entries)
        {
            Calls++;
            throw error;
        }
    }

    private sealed class CountingServices : IModuleServices
    {
        public int Count { get; private set; }

        public void AddSingleton<TService>(Func<IServiceProvider, TService> factory)
            where TService : class => Count++;
    }
}
