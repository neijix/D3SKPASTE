namespace D3skPaste.IconBuilder;

/// <summary>A tiny fixed-Huffman deflate (literals plus distance-4 runs): flat pixel art shrinks a lot and the bytes never depend on the runtime's zlib.</summary>
public static class Deflate
{
    private static readonly int[] LenBase = [3, 4, 5, 6, 7, 8, 9, 10, 11, 13, 15, 17, 19, 23, 27, 31, 35, 43, 51, 59, 67, 83, 99, 115, 131, 163, 195, 227, 258];
    private static readonly int[] LenExtra = [0, 0, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 0];

    public static byte[] Compress(byte[] data)
    {
        var w = new Bits();
        w.Put(1, 1); w.Put(1, 2); // final block, fixed Huffman
        int i = 0;
        while (i < data.Length)
        {
            int run = 0;
            if (i >= 4)
            {
                while (i + run < data.Length && run < 258 && data[i + run] == data[i + run - 4]) { run++; }
            }
            if (run >= 3)
            {
                int c = Array.FindLastIndex(LenBase, b => b <= run);
                Symbol(w, 257 + c);
                w.Put(run - LenBase[c], LenExtra[c]);
                w.PutMsb(3, 5); // distance code 3 = distance 4
                i += run;
            }
            else { Symbol(w, data[i++]); }
        }
        Symbol(w, 256);
        return w.Finish();
    }

    private static void Symbol(Bits w, int s)
    {
        if (s < 144) { w.PutMsb(0x30 + s, 8); }
        else if (s < 256) { w.PutMsb(0x190 + s - 144, 9); }
        else if (s < 280) { w.PutMsb(s - 256, 7); }
        else { w.PutMsb(0xC0 + s - 280, 8); }
    }

    private sealed class Bits
    {
        private readonly List<byte> _out = [];
        private int _acc, _n;

        public void Put(int value, int count)
        {
            for (int k = 0; k < count; k++) { Bit((value >> k) & 1); }
        }

        public void PutMsb(int value, int count)
        {
            for (int k = count - 1; k >= 0; k--) { Bit((value >> k) & 1); }
        }

        public byte[] Finish()
        {
            if (_n > 0) { _out.Add((byte)_acc); }
            return _out.ToArray();
        }

        private void Bit(int b)
        {
            _acc |= b << _n;
            if (++_n == 8) { _out.Add((byte)_acc); _acc = 0; _n = 0; }
        }
    }
}
