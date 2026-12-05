using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Principal;
using D3skPaste.Contracts;

namespace D3skPaste.Platform.Ipc;

/// <summary>A connection and its late peer check: a Windows pipe can be impersonated only after the first read, so the server calls <see cref="VerifyPeer"/> after reading the request and before acting on it.</summary>
internal sealed record AcceptedConnection(Stream Stream, Action VerifyPeer);

/// <summary>Accepts connections whose peer already passed the user check; a refused peer throws <c>ChannelRefused</c>.</summary>
internal interface IChannelListener : IAsyncDisposable
{
    Task<AcceptedConnection> AcceptAsync(CancellationToken ct);
}

/// <summary>The OS part of the channel: a current-user pipe on Windows, a socket in a 0700 folder on Unix.</summary>
internal static class ChannelTransport
{
    public static IChannelListener Listen(string channelName)
    {
        var userId = ChannelNames.CurrentUserId();
        return OperatingSystem.IsWindows()
            ? new PipeListener(channelName, new SecurityIdentifier(userId))
            : new SocketListener(ChannelNames.SocketPath(channelName, userId), userId);
    }

    /// <summary>Connects and checks the server's user; <c>AppNotRunning</c> when nobody listens.</summary>
    public static async Task<Stream> ConnectAsync(string channelName, CancellationToken ct)
    {
        var userId = ChannelNames.CurrentUserId();
        try
        {
            return OperatingSystem.IsWindows()
                ? await ConnectPipeAsync(channelName, ct).ConfigureAwait(false)
                : await ConnectSocketAsync(ChannelNames.SocketPath(channelName, userId), userId, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is TimeoutException or FileNotFoundException or DirectoryNotFoundException or SocketException)
        {
            throw new AppException(ErrorCode.AppNotRunning);
        }
        catch (UnauthorizedAccessException)
        {
            // The server belongs to another user (CurrentUserOnly) or the folder is not ours.
            throw new AppException(ErrorCode.ChannelRefused);
        }
    }

    [SupportedOSPlatform("windows")]
    private static async Task<Stream> ConnectPipeAsync(string channelName, CancellationToken ct)
    {
        var client = new NamedPipeClientStream(".", channelName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            await client.ConnectAsync(500, ct).ConfigureAwait(false);
            return client;
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<Stream> ConnectSocketAsync(string path, string userId, CancellationToken ct)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), ct).ConfigureAwait(false);
            PeerPolicy.Require(userId, UnixNative.PeerUserId(socket));
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    [SupportedOSPlatform("windows")]
    private sealed class PipeListener : IChannelListener
    {
        private readonly string _name;
        private readonly SecurityIdentifier _user;
        private readonly PipeSecurity _security;
        private NamedPipeServerStream? _next;

        public PipeListener(string name, SecurityIdentifier user)
        {
            _name = name;
            _user = user;
            _security = PipeAcl.CurrentUserOnly(user);
            try
            {
                // The first instance must be ours: a pipe of that name made earlier by another process is refused.
                _next = Create(PipeOptions.FirstPipeInstance);
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException)
            {
                throw new AppException(ErrorCode.PortInUse);
            }
        }

        public async Task<AcceptedConnection> AcceptAsync(CancellationToken ct)
        {
            var server = _next ?? throw new ObjectDisposedException(nameof(PipeListener));
            _next = Create(PipeOptions.None);
            try
            {
                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                return new AcceptedConnection(server, () => VerifyPeer(server));
            }
            catch
            {
                await server.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        private void VerifyPeer(NamedPipeServerStream server)
        {
            string? peer = null;
            server.RunAsClient(() => peer = WindowsIdentity.GetCurrent().User?.Value);
            PeerPolicy.Require(_user.Value, peer);
        }

        public async ValueTask DisposeAsync()
        {
            var next = Interlocked.Exchange(ref _next, null);
            if (next is not null)
            {
                await next.DisposeAsync().ConfigureAwait(false);
            }
        }

        private NamedPipeServerStream Create(PipeOptions extra) =>
            NamedPipeServerStreamAcl.Create(
                _name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | extra, 0, 0, _security);
    }

    [UnsupportedOSPlatform("windows")]
    private sealed class SocketListener : IChannelListener
    {
        private readonly Socket _listener;
        private readonly string _userId;
        private readonly string _path;

        public SocketListener(string path, string userId)
        {
            _path = path;
            _userId = userId;
            var folder = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if (File.GetUnixFileMode(folder) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute))
            {
                throw new AppException(ErrorCode.ChannelRefused, "the channel folder is not private to this user");
            }

            StaleSocket.Resolve(path, StaleSocket.Probe(path));
            _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _listener.Bind(new UnixDomainSocketEndPoint(path));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            _listener.Listen(16);
        }

        public async Task<AcceptedConnection> AcceptAsync(CancellationToken ct)
        {
            var socket = await _listener.AcceptAsync(ct).ConfigureAwait(false);
            try
            {
                PeerPolicy.Require(_userId, UnixNative.PeerUserId(socket));
                return new AcceptedConnection(new NetworkStream(socket, ownsSocket: true), static () => { });
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        public ValueTask DisposeAsync()
        {
            _listener.Dispose();
            File.Delete(_path);
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>What to do with a socket file found where the channel wants to listen: a live answer means another instance owns it, a refusal or nothing means a stale leftover.</summary>
internal static class StaleSocket
{
    /// <summary>True when something accepts a connection at <paramref name="path"/>.</summary>
    [UnsupportedOSPlatform("windows")]
    public static bool Probe(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint(path));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    /// <summary>A live answer throws <c>PortInUse</c>; otherwise the stale file is removed.</summary>
    public static void Resolve(string path, bool answered)
    {
        if (answered)
        {
            throw new AppException(ErrorCode.PortInUse);
        }

        File.Delete(path);
    }
}
