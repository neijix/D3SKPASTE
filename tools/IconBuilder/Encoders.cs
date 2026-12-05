using System.Buffers.Binary;
using System.Text;

namespace D3skPaste.IconBuilder;

/// <summary>PNG, ICO and ICNS writers with no library: the fixed-Huffman Deflate class keeps the bytes identical on every runtime.</summary>
public static class Encoders
{
    public static byte[] Png(int size, byte[] rgba)
    {
        using var raw = new MemoryStream();
        for (int y = 0; y < size; y++)
        {
            raw.WriteByte(0);
            raw.Write(rgba, y * size * 4, size * 4);
        }
        var data = raw.ToArray();
        using var z = new MemoryStream();
        z.WriteByte(0x78); z.WriteByte(0x01);
        z.Write(Deflate.Compress(data));
        uint a = 1, b = 0;
        foreach (var d in data) { a = (a + d) % 65521; b = (b + a) % 65521; }
        WriteBe(z, (b << 16) | a);

        using var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(ihdr, (uint)size);
        BinaryPrimitives.WriteUInt32BigEndian(ihdr.AsSpan(4), (uint)size);
        ihdr[8] = 8; ihdr[9] = 6;
        Chunk(png, "IHDR", ihdr);
        Chunk(png, "IDAT", z.ToArray());
        Chunk(png, "IEND", []);
        return png.ToArray();
    }

    public static byte[] Ico(IReadOnlyList<(int Size, byte[] Png)> images)
    {
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m);
        w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)images.Count);
        int offset = 6 + 16 * images.Count;
        foreach (var (size, png) in images)
        {
            w.Write((byte)(size >= 256 ? 0 : size)); w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)0); w.Write((byte)0); w.Write((ushort)1); w.Write((ushort)32);
            w.Write(png.Length); w.Write(offset);
            offset += png.Length;
        }
        foreach (var (_, png) in images) { w.Write(png); }
        return m.ToArray();
    }

    public static byte[] Icns(IReadOnlyList<(string Type, byte[] Png)> entries)
    {
        using var m = new MemoryStream();
        m.Write(Encoding.ASCII.GetBytes("icns"));
        WriteBe(m, (uint)(8 + entries.Sum(e => 8 + e.Png.Length)));
        foreach (var (type, png) in entries)
        {
            m.Write(Encoding.ASCII.GetBytes(type));
            WriteBe(m, (uint)(8 + png.Length));
            m.Write(png);
        }
        return m.ToArray();
    }

    private static void Chunk(Stream s, string type, byte[] body)
    {
        var t = Encoding.ASCII.GetBytes(type);
        WriteBe(s, (uint)body.Length);
        s.Write(t); s.Write(body);
        uint crc = 0xFFFFFFFF;
        foreach (var d in t.Concat(body)) { crc = CrcTable[(crc ^ d) & 255] ^ (crc >> 8); }
        WriteBe(s, ~crc);
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int k = 0; k < 8; k++) { c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; }
        return c;
    }).ToArray();

    private static void WriteBe(Stream s, uint v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(b, v);
        s.Write(b);
    }
}
