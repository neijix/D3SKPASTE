using D3skPaste.Contracts;
using D3skPaste.Core;
using D3skPaste.Core.Seams;

namespace D3skPaste.Platform.Windows.Clipboard;

/// <summary>The few Win32 clipboard calls the writer needs, so the retry logic is testable without the OS.</summary>
public interface IClipboardApi
{
    /// <summary>Copies the bytes to movable global memory; zero when the allocation fails.</summary>
    nint Allocate(byte[] data);

    void Free(nint handle);

    bool TryOpen();

    bool Empty();

    /// <summary>On success the clipboard owns the handle; on failure the caller still does.</summary>
    bool SetData(uint format, nint handle);

    void Close();
}

/// <summary>
/// Writes CF_HTML and CF_UNICODETEXT between one open and one close. Memory is allocated before the
/// clipboard is opened, so a failed allocation or a busy clipboard leaves the old content alone; it is
/// emptied only when both blocks are ready.
/// </summary>
public sealed class ClipboardWriter(
    IClipboardApi api,
    uint htmlFormat,
    int retries,
    Func<TimeSpan, CancellationToken, Task> delay,
    TimeSpan retryDelay) : IClipboard
{
    public const uint UnicodeTextFormat = 13;

    public async Task WriteAsync(ClipboardPayload payload, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payload);

        var html = api.Allocate(ClipboardPayloadBuilder.BuildCfHtml(payload.Html));
        var text = api.Allocate(ClipboardPayloadBuilder.BuildUnicodeText(payload.Text));
        try
        {
            if (html == 0 || text == 0)
            {
                throw new AppException(ErrorCode.ClipboardUnavailable, "out of memory");
            }

            await OpenWithRetriesAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!api.Empty())
                {
                    throw new AppException(ErrorCode.ClipboardUnavailable, "it could not be cleared");
                }

                Store(htmlFormat, ref html, "HTML");
                Store(UnicodeTextFormat, ref text, "text");
            }
            finally
            {
                api.Close();
            }
        }
        finally
        {
            // Whatever the clipboard did not take over is still ours.
            Release(html);
            Release(text);
        }
    }

    private async Task OpenWithRetriesAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            if (api.TryOpen())
            {
                return;
            }

            if (attempt >= retries)
            {
                throw new AppException(ErrorCode.ClipboardUnavailable, "another program holds it");
            }

            await delay(retryDelay, cancellationToken).ConfigureAwait(false);
        }
    }

    private void Store(uint format, ref nint handle, string what)
    {
        if (!api.SetData(format, handle))
        {
            throw new AppException(ErrorCode.ClipboardUnavailable, $"the {what} format was refused");
        }

        handle = 0;
    }

    private void Release(nint handle)
    {
        if (handle != 0)
        {
            api.Free(handle);
        }
    }

    /// <summary>The production writer: Constants' retry count and delay, real timers.</summary>
    public static ClipboardWriter Create(IClipboardApi api, uint htmlFormat) =>
        new(api, htmlFormat, Constants.ClipboardRetries, Task.Delay, Constants.ClipboardRetryDelay);
}
