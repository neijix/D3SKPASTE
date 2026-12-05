using System.Text;
using D3skPaste.Contracts;
using D3skPaste.Core.Seams;
using D3skPaste.Platform.Windows.Clipboard;

namespace D3skPaste.Platform.Tests.Windows.Clipboard;

public class ClipboardTests
{
    private const uint Html = 49999;

    [Fact]
    public void CfHtml_offsets_are_utf8_byte_counts_for_non_ascii_text()
    {
        var bytes = ClipboardPayloadBuilder.BuildCfHtml("<b>Zażółć gęślą jaźń ✓</b>");
        var all = Encoding.UTF8.GetString(bytes);

        int Offset(string name) => int.Parse(all.Split(name + ":")[1][..10]);

        Assert.Equal(0, bytes[^1]);
        Assert.Equal("<html>", Encoding.UTF8.GetString(bytes, Offset("StartHTML"), 6));
        Assert.Equal(bytes.Length - 1, Offset("EndHTML"));
        var fragment = Encoding.UTF8.GetString(bytes, Offset("StartFragment"), Offset("EndFragment") - Offset("StartFragment"));
        Assert.Equal("<b>Zażółć gęślą jaźń ✓</b>", fragment);
        Assert.True(bytes.Length - 1 > all.Length - 1, "multi-byte characters make bytes exceed chars");
    }

    [Fact]
    public void CfHtml_of_ascii_text_has_matching_offsets()
    {
        var bytes = ClipboardPayloadBuilder.BuildCfHtml("<i>x</i>");
        var text = Encoding.UTF8.GetString(bytes);
        var start = int.Parse(text.Split("StartFragment:")[1][..10]);

        Assert.StartsWith("<i>x</i><!--EndFragment-->", text[start..]);
        Assert.StartsWith("Version:0.9\r\nStartHTML:", text);
    }

    [Fact]
    public void UnicodeText_is_utf16_crlf_and_null_terminated()
    {
        var bytes = ClipboardPayloadBuilder.BuildUnicodeText("a\nł");

        Assert.Equal("a\r\nł\0", Encoding.Unicode.GetString(bytes));
    }

    [Fact]
    public async Task Writes_both_formats_in_one_open_close_and_empties_first()
    {
        var api = new FakeApi();

        await Writer(api).WriteAsync(new ClipboardPayload("<b>x</b>", "x"), CancellationToken.None);

        Assert.Equal(["open", "empty", $"set {Html}", "set 13", "close"], api.Calls);
        Assert.Empty(api.Freed);
    }

    [Fact]
    public async Task Busy_clipboard_is_retried_then_succeeds()
    {
        var api = new FakeApi { OpenFailures = 3 };
        var delays = new List<TimeSpan>();

        await Writer(api, delays).WriteAsync(new ClipboardPayload("h", "t"), CancellationToken.None);

        Assert.Equal(3, delays.Count);
        Assert.All(delays, d => Assert.Equal(TimeSpan.FromMilliseconds(50), d));
    }

    [Fact]
    public async Task Busy_clipboard_after_the_retries_is_a_typed_error_and_nothing_is_cleared()
    {
        var api = new FakeApi { OpenFailures = int.MaxValue };
        var delays = new List<TimeSpan>();

        var error = await Assert.ThrowsAsync<AppException>(
            () => Writer(api, delays).WriteAsync(new ClipboardPayload("h", "t"), CancellationToken.None));

        Assert.Equal(ErrorCode.ClipboardUnavailable, error.Error.Code);
        Assert.Equal(10, delays.Count);
        Assert.DoesNotContain("empty", api.Calls);
        Assert.Equal(2, api.Freed.Count);
    }

    [Fact]
    public async Task Allocation_failure_leaves_the_clipboard_closed_and_untouched()
    {
        var api = new FakeApi { AllocationsFail = true };

        var error = await Assert.ThrowsAsync<AppException>(
            () => Writer(api).WriteAsync(new ClipboardPayload("h", "t"), CancellationToken.None));

        Assert.Equal(ErrorCode.ClipboardUnavailable, error.Error.Code);
        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task Refused_format_closes_the_clipboard_and_frees_the_unowned_memory()
    {
        var api = new FakeApi { RefuseFormat = 13 };

        var error = await Assert.ThrowsAsync<AppException>(
            () => Writer(api).WriteAsync(new ClipboardPayload("h", "t"), CancellationToken.None));

        Assert.Equal(ErrorCode.ClipboardUnavailable, error.Error.Code);
        Assert.Equal("close", api.Calls[^1]);
        Assert.Single(api.Freed);
    }

    private static ClipboardWriter Writer(FakeApi api, List<TimeSpan>? delays = null) =>
        new(api, Html, 10, (d, _) =>
        {
            delays?.Add(d);
            return Task.CompletedTask;
        }, TimeSpan.FromMilliseconds(50));

    private sealed class FakeApi : IClipboardApi
    {
        private nint _next = 100;

        public List<string> Calls { get; } = [];

        public List<nint> Freed { get; } = [];

        public int OpenFailures { get; set; }

        public bool AllocationsFail { get; set; }

        public uint RefuseFormat { get; set; }

        public nint Allocate(byte[] data) => AllocationsFail ? 0 : _next++;

        public void Free(nint handle) => Freed.Add(handle);

        public bool TryOpen()
        {
            if (OpenFailures > 0)
            {
                OpenFailures--;
                return false;
            }

            Calls.Add("open");
            return true;
        }

        public bool Empty()
        {
            Calls.Add("empty");
            return true;
        }

        public bool SetData(uint format, nint handle)
        {
            Calls.Add($"set {format}");
            return format != RefuseFormat;
        }

        public void Close() => Calls.Add("close");
    }
}
