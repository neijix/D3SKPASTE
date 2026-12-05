using System.Globalization;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace D3skPaste.Platform.Ipc;

internal static class UnixNative
{
    public static uint GetEffectiveUserId() => GetEuid();

    /// <summary>The uid of the process at the other end of a connected Unix socket (macOS and BSD).</summary>
    public static string PeerUserId(Socket socket)
    {
        if (GetPeerEid((int)socket.Handle, out var uid, out _) != 0)
        {
            throw new IOException("The peer of the channel could not be identified.");
        }

        return uid.ToString(CultureInfo.InvariantCulture);
    }

    [DllImport("libc", EntryPoint = "geteuid")]
    private static extern uint GetEuid();

    [DllImport("libc", EntryPoint = "getpeereid", SetLastError = true)]
    private static extern int GetPeerEid(int fd, out uint uid, out uint gid);
}
