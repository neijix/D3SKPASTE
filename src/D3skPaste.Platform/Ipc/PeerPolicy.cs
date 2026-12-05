using D3skPaste.Contracts;

namespace D3skPaste.Platform.Ipc;

/// <summary>The one decision both ends of the channel take about the other: same user or refused.</summary>
internal static class PeerPolicy
{
    /// <summary>Throws <c>ChannelRefused</c> unless the peer is exactly the expected user (an id the OS gave: SID or uid).</summary>
    public static void Require(string expectedUserId, string? peerUserId)
    {
        if (string.IsNullOrEmpty(expectedUserId))
        {
            throw new ArgumentException("The expected user id is required.", nameof(expectedUserId));
        }

        if (!string.Equals(expectedUserId, peerUserId, StringComparison.Ordinal))
        {
            throw new AppException(ErrorCode.ChannelRefused);
        }
    }

    public static bool Allows(string expectedUserId, string? peerUserId) =>
        !string.IsNullOrEmpty(expectedUserId) && string.Equals(expectedUserId, peerUserId, StringComparison.Ordinal);
}
