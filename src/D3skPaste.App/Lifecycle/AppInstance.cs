using D3skPaste.Contracts;
using D3skPaste.Platform.Ipc;

namespace D3skPaste.App.Lifecycle;

/// <summary>
/// The one running app of a user and identity. Holding the channel is the single-instance lock: the second start
/// finds it taken (<c>PortInUse</c>), asks the first to open the preview and leaves. Disposing releases the channel
/// and then the page server's port.
/// </summary>
public sealed class AppInstance : IAsyncDisposable
{
    private readonly LocalChannelServer _channel;
    private readonly IAsyncDisposable? _pageServer;

    private AppInstance(LocalChannelServer channel, IAsyncDisposable? pageServer)
    {
        _channel = channel;
        _pageServer = pageServer;
    }

    /// <summary>
    /// Takes the instance lock. Null when another instance of this user holds it: it has then been asked to open
    /// the preview. <paramref name="handler"/> serves the channel (see <see cref="LifecycleChannel.Handler"/>);
    /// <paramref name="pageServer"/> is the page host, disposed with the instance.
    /// <paramref name="askFirst"/> false (a start by the native host) leaves without asking the first to open anything.
    /// </summary>
    public static async Task<AppInstance?> TryStartAsync(
        string channelName, ChannelHandler handler, IAsyncDisposable? pageServer = null, bool askFirst = true)
    {
        try
        {
            return new AppInstance(LocalChannelServer.Start(channelName, handler), pageServer);
        }
        catch (AppException e) when (e.Error.Code is ErrorCode.PortInUse)
        {
            if (askFirst)
            {
                await LifecycleChannel.AskToOpenPreviewAsync(channelName).ConfigureAwait(false);
            }

            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _channel.DisposeAsync().ConfigureAwait(false);
        if (_pageServer is not null)
        {
            await _pageServer.DisposeAsync().ConfigureAwait(false);
        }
    }
}
