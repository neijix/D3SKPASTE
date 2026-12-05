using D3skPaste.Core;

namespace D3skPaste.Platform.Ipc;

/// <summary>Names of the channel, from the identity and the user: an installed and a dev copy never share one.</summary>
internal static class ChannelNames
{
    /// <summary>The OS id of the current user: the SID on Windows, the uid elsewhere.</summary>
    public static string CurrentUserId() =>
        OperatingSystem.IsWindows()
            ? System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value
            : UnixNative.GetEffectiveUserId().ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The channel name of one user, for example <c>d3skpaste-dev-S-1-5-21-…</c>.</summary>
    public static string For(Identity identity, string userId) => identity.InstanceName(userId);

    /// <summary>The per-user folder (mode 0700) that holds the socket on Unix.</summary>
    public static string SocketFolder(string userId) =>
        Path.Combine(Path.GetTempPath(), "d3skpaste-" + userId);

    public static string SocketPath(string channelName, string userId) =>
        Path.Combine(SocketFolder(userId), channelName + ".sock");
}
