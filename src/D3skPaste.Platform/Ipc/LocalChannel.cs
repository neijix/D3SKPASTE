using D3skPaste.Contracts;
using D3skPaste.Core;

namespace D3skPaste.Platform.Ipc;

/// <summary>Answers one request with one answer; the bridge handler of row 25 is one.</summary>
public delegate Task<byte[]> ChannelHandler(byte[] request, CancellationToken ct);

/// <summary>Limits of one channel; the defaults are the table's.</summary>
public sealed record ChannelLimits(int MaxFrameBytes, TimeSpan RequestTimeout)
{
    public static ChannelLimits Default { get; } = new(Constants.ChannelFrameMaxBytes, Constants.ChannelRequestTimeout);
}

/// <summary>The app's end: listens on the current user's channel and serves one request per connection.</summary>
public sealed class LocalChannelServer : IAsyncDisposable
{
    private readonly IChannelListener _listener;
    private readonly ChannelHandler _handler;
    private readonly ChannelLimits _limits;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;

    private LocalChannelServer(IChannelListener listener, ChannelHandler handler, ChannelLimits limits)
    {
        _listener = listener;
        _handler = handler;
        _limits = limits;
        _loop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>The channel name of this build's identity for the current user.</summary>
    public static string DefaultName => ChannelNames.For(Identity.Current, ChannelNames.CurrentUserId());

    /// <summary>Starts listening. Throws <c>PortInUse</c> when another process already holds the name.</summary>
    public static LocalChannelServer Start(string channelName, ChannelHandler handler, ChannelLimits? limits = null) =>
        new(ChannelTransport.Listen(channelName), handler, limits ?? ChannelLimits.Default);

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        await _listener.DisposeAsync().ConfigureAwait(false);
        try
        {
            await _loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        _stop.Dispose();
    }

    private async Task AcceptLoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            AcceptedConnection connection;
            try
            {
                connection = await _listener.AcceptAsync(_stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (Exception e) when (e is AppException or IOException)
            {
                // A refused or broken peer: drop it, keep serving.
                continue;
            }

            _ = ServeAsync(connection);
        }
    }

    private async Task ServeAsync(AcceptedConnection connection)
    {
        var stream = connection.Stream;
        await using (stream.ConfigureAwait(false))
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            timeout.CancelAfter(_limits.RequestTimeout);
            try
            {
                var request = await ChannelFraming.TryReadAsync(stream, _limits.MaxFrameBytes, timeout.Token).ConfigureAwait(false);
                if (request is null)
                {
                    // Closed before its first byte (a probe): nothing to check, answer or report.
                    return;
                }

                connection.VerifyPeer();
                var answer = await _handler(request, timeout.Token).ConfigureAwait(false);
                await ChannelFraming.WriteAsync(stream, answer, _limits.MaxFrameBytes, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception e) when (e is AppException or IOException or OperationCanceledException or ObjectDisposedException)
            {
                // Over the limit, cut, or too slow: the connection closes without an answer.
            }
        }
    }
}

/// <summary>The native host's end: one request, one answer.</summary>
public static class LocalChannelClient
{
    /// <summary>
    /// Sends one frame to the channel of the current user and returns the answer frame. Throws
    /// <c>AppNotRunning</c> (nobody listens), <c>ChannelRefused</c> (the server is another user's),
    /// <c>MessageTooLarge</c>, or <c>MalformedMessage</c> (the server closed without a full answer).
    /// </summary>
    public static async Task<byte[]> SendAsync(string channelName, byte[] request, ChannelLimits? limits = null, CancellationToken ct = default)
    {
        limits ??= ChannelLimits.Default;
        if (request.Length > limits.MaxFrameBytes)
        {
            throw new AppException(ErrorCode.MessageTooLarge);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(limits.RequestTimeout);
        var stream = await ChannelTransport.ConnectAsync(channelName, timeout.Token).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            try
            {
                await ChannelFraming.WriteAsync(stream, request, limits.MaxFrameBytes, timeout.Token).ConfigureAwait(false);
                return await ChannelFraming.ReadAsync(stream, limits.MaxFrameBytes, timeout.Token).ConfigureAwait(false);
            }
            catch (IOException)
            {
                throw new AppException(ErrorCode.MalformedMessage, "the app closed the channel without an answer");
            }
        }
    }
}
