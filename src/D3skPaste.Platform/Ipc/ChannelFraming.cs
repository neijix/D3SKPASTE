using System.Buffers.Binary;
using D3skPaste.Contracts;

namespace D3skPaste.Platform.Ipc;

/// <summary>One message = a 4-byte little-endian length, then that many bytes; never above the channel limit.</summary>
internal static class ChannelFraming
{
    public static async Task WriteAsync(Stream stream, byte[] payload, int maxBytes, CancellationToken ct)
    {
        if (payload.Length > maxBytes)
        {
            throw new AppException(ErrorCode.MessageTooLarge);
        }

        var buffer = new byte[4 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, payload.Length);
        payload.CopyTo(buffer, 4);
        await stream.WriteAsync(buffer, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Reads one frame; a stream that ends in the middle of it, or before it, is a <c>MalformedMessage</c>.</summary>
    public static async Task<byte[]> ReadAsync(Stream stream, int maxBytes, CancellationToken ct) =>
        await TryReadAsync(stream, maxBytes, ct).ConfigureAwait(false)
        ?? throw new AppException(ErrorCode.MalformedMessage, "the channel closed before a message");

    /// <summary>
    /// Reads one frame, or returns null when the stream ends before its first byte (a probe, not a message).
    /// A length above the limit is refused before any byte of it is read; a cut after the first byte throws.
    /// </summary>
    public static async Task<byte[]?> TryReadAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        var header = new byte[4];
        if (!await ReadExactAsync(stream, header, allowEmpty: true, ct).ConfigureAwait(false))
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length < 0 || length > maxBytes)
        {
            throw new AppException(ErrorCode.MessageTooLarge);
        }

        var payload = new byte[length];
        await ReadExactAsync(stream, payload, allowEmpty: false, ct).ConfigureAwait(false);
        return payload;
    }

    /// <summary>Fills the buffer; false only when <paramref name="allowEmpty"/> and the stream ended before any byte.</summary>
    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, bool allowEmpty, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), ct).ConfigureAwait(false);
            if (n == 0)
            {
                if (read == 0 && allowEmpty)
                {
                    return false;
                }

                throw new AppException(ErrorCode.MalformedMessage, "the channel closed in the middle of a message");
            }

            read += n;
        }

        return true;
    }
}
