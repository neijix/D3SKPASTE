namespace D3skPaste.IconBuilder;

/// <summary>The original mark: a clipboard sheet with three list rows on a teal tile. Unit square coordinates.</summary>
public static class Drawing
{
    private readonly record struct Layer(double X0, double Y0, double X1, double Y1, double Radius, uint Argb);

    private static readonly Layer[] Layers =
    [
        new(0.04, 0.04, 0.96, 0.96, 0.20, 0xFF0F766E), // tile
        new(0.25, 0.20, 0.75, 0.86, 0.06, 0xFFF8FAFC), // sheet
        new(0.36, 0.12, 0.64, 0.27, 0.05, 0xFF134E4A), // clip
        new(0.34, 0.37, 0.66, 0.46, 0.02, 0xFFF59E0B), // row 1 (accent)
        new(0.34, 0.52, 0.66, 0.61, 0.02, 0xFF0F766E), // row 2
        new(0.34, 0.67, 0.66, 0.76, 0.02, 0xFF0F766E), // row 3
    ];

    /// <summary>Straight-alpha RGBA, row by row, box-filtered from a fixed supersampling grid.</summary>
    public static byte[] Render(int size)
    {
        int ss = size <= 32 ? 8 : size <= 128 ? 4 : 2;
        var px = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                double a = 0, r = 0, g = 0, b = 0;
                for (int sy = 0; sy < ss; sy++)
                {
                    for (int sx = 0; sx < ss; sx++)
                    {
                        double u = (x + (sx + 0.5) / ss) / size, v = (y + (sy + 0.5) / ss) / size;
                        uint c = Sample(u, v);
                        if (c == 0) { continue; }
                        a += 1; r += (c >> 16) & 255; g += (c >> 8) & 255; b += c & 255;
                    }
                }
                int i = (y * size + x) * 4;
                if (a == 0) { continue; }
                px[i] = (byte)Math.Round(r / a); px[i + 1] = (byte)Math.Round(g / a); px[i + 2] = (byte)Math.Round(b / a);
                px[i + 3] = (byte)Math.Round(255 * a / (ss * ss));
            }
        }
        return px;
    }

    private static uint Sample(double u, double v)
    {
        uint hit = 0;
        foreach (var l in Layers)
        {
            if (Inside(l, u, v)) { hit = l.Argb; }
        }
        return hit;
    }

    private static bool Inside(Layer l, double u, double v)
    {
        if (u < l.X0 || u > l.X1 || v < l.Y0 || v > l.Y1) { return false; }
        double cx = Math.Clamp(u, l.X0 + l.Radius, l.X1 - l.Radius), cy = Math.Clamp(v, l.Y0 + l.Radius, l.Y1 - l.Radius);
        double dx = u - cx, dy = v - cy;
        return dx * dx + dy * dy <= l.Radius * l.Radius;
    }
}
