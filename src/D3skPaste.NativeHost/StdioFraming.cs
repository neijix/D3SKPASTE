using System.Buffers.Binary;
using D3skPaste.Contracts;

namespace D3skPaste.NativeHost;

/// <summary>Native messaging frames: a 4-byte length (little-endian on every supported machine), then that many bytes.</summary>
internal static class StdioFraming
{
    /// <summary>Reads one frame. A length over the limit is refused before any byte of it is read.</summary>
    public static async Task<byte[]> ReadAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        var header = new byte[4];
        await ReadExactAsync(stream, header, ct).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length < 0 || length > maxBytes)
        {
            throw new AppException(ErrorCode.MessageTooLarge);
        }

        var payload = new byte[length];
        await ReadExactAsync(stream, payload, ct).ConfigureAwait(false);
        return payload;
    }

    public static async Task WriteAsync(Stream stream, byte[] payload, CancellationToken ct)
    {
        var buffer = new byte[4 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(buffer, payload.Length);
        payload.CopyTo(buffer, 4);
        await stream.WriteAsync(buffer, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    private static async Task ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read), ct).ConfigureAwait(false);
            if (n == 0)
            {
                throw new AppException(ErrorCode.MalformedMessage, "the request ended in the middle of a message");
            }

            read += n;
        }
    }
}
