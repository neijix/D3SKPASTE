namespace D3skPaste.IconBuilder;

/// <summary>
/// The D3SKPASTE mark (brand guide: packaging/brand): the family's slash, slanted like every D3SK symbol, followed by a
/// small slanted table (a header row, then two rows of two cells), white on a violet tile. Below 48 px the table alone,
/// larger, so it stays readable. Shapes are in the symbol's own units (x 0..137, y 15..100, corner radius 3).
/// </summary>
public static class Drawing
{
    private const uint Violet = 0xFF9B6BFF;
    private const uint White = 0xFFFFFFFF;
    private const double Tile0 = 0.04, Tile1 = 0.96, TileRadius = 0.22;
    private const double Corner = 3;

    private static readonly (double X, double Y)[] Slash = [(0, 100), (16, 100), (40.38, 15), (24.38, 15)];

    private static readonly (double X, double Y)[][] Table =
    [
        [(65.2172, 33), (131.2172, 33), (136.38, 15), (70.38, 15)],
        [(55.6086, 66.5), (81.6086, 66.5), (86.7714, 48.5), (60.7714, 48.5)],
        [(88.6086, 66.5), (121.6086, 66.5), (126.7714, 48.5), (93.7714, 48.5)],
        [(46, 100), (72, 100), (77.1628, 82), (51.1628, 82)],
        [(79, 100), (112, 100), (117.1628, 82), (84.1628, 82)],
    ];

    // Each shape shrunk by the corner radius: a point is inside the rounded shape when it lies within Corner of it.
    private static readonly (double X, double Y)[][] Full = [.. new[] { Slash }.Concat(Table).Select(Inset)];
    private static readonly (double X, double Y)[][] TableOnly = [.. Table.Select(Inset)];

    /// <summary>Straight-alpha RGBA, row by row, box-filtered from a fixed supersampling grid.</summary>
    public static byte[] Render(int size)
    {
        int ss = size <= 32 ? 8 : size <= 128 ? 4 : 2;
        bool small = size < 48;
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
                        uint c = Sample(u, v, small);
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

    private static uint Sample(double u, double v, bool small)
    {
        if (!InsideTile(u, v)) { return 0; }

        // Unit square -> the 100-unit badge of the SVG icons -> symbol units, as the brand SVGs place them:
        // full mark scale 0.5 centered on (68.5, 57.5); table alone scale 0.62 centered on (91.2, 57.5).
        double bx = (u - Tile0) / (Tile1 - Tile0) * 100, by = (v - Tile0) / (Tile1 - Tile0) * 100;
        var (scale, cx, shapes) = small ? (0.62, 91.2, TableOnly) : (0.5, 68.5, Full);
        double sxu = cx + (bx - 50) / scale, syu = 57.5 + (by - 50) / scale;
        foreach (var shape in shapes)
        {
            if (WithinCorner(shape, sxu, syu)) { return White; }
        }
        return Violet;
    }

    private static bool InsideTile(double u, double v)
    {
        if (u < Tile0 || u > Tile1 || v < Tile0 || v > Tile1) { return false; }
        double cx = Math.Clamp(u, Tile0 + TileRadius, Tile1 - TileRadius), cy = Math.Clamp(v, Tile0 + TileRadius, Tile1 - TileRadius);
        double dx = u - cx, dy = v - cy;
        return dx * dx + dy * dy <= TileRadius * TileRadius;
    }

    /// <summary>Inside the convex polygon, or no farther than <see cref="Corner"/> from its edges.</summary>
    private static bool WithinCorner((double X, double Y)[] poly, double x, double y)
    {
        if (Inside(poly, x, y)) { return true; }
        for (int i = 0; i < poly.Length; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Length];
            if (SegmentDistanceSquared(a, b, x, y) <= Corner * Corner) { return true; }
        }
        return false;
    }

    private static bool Inside((double X, double Y)[] poly, double x, double y)
    {
        int sign = 0;
        for (int i = 0; i < poly.Length; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Length];
            double cross = (b.X - a.X) * (y - a.Y) - (b.Y - a.Y) * (x - a.X);
            int s = Math.Sign(cross);
            if (s == 0) { continue; }
            if (sign == 0) { sign = s; } else if (s != sign) { return false; }
        }
        return true;
    }

    private static double SegmentDistanceSquared((double X, double Y) a, (double X, double Y) b, double x, double y)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double t = Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / (dx * dx + dy * dy), 0, 1);
        double ex = a.X + t * dx - x, ey = a.Y + t * dy - y;
        return ex * ex + ey * ey;
    }

    /// <summary>The convex polygon with every edge moved inward by <see cref="Corner"/>.</summary>
    private static (double X, double Y)[] Inset((double X, double Y)[] poly)
    {
        int n = poly.Length;
        double area = 0;
        for (int i = 0; i < n; i++) { area += poly[i].X * poly[(i + 1) % n].Y - poly[(i + 1) % n].X * poly[i].Y; }
        double inward = area > 0 ? 1 : -1;
        var lines = new (double Px, double Py, double Dx, double Dy)[n];
        for (int i = 0; i < n; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % n];
            double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
            double nx = -dy / len * inward, ny = dx / len * inward;
            lines[i] = (a.X + nx * Corner, a.Y + ny * Corner, dx, dy);
        }
        var result = new (double X, double Y)[n];
        for (int i = 0; i < n; i++)
        {
            var l1 = lines[(i + n - 1) % n];
            var l2 = lines[i];
            double det = l1.Dx * l2.Dy - l1.Dy * l2.Dx;
            double t = ((l2.Px - l1.Px) * l2.Dy - (l2.Py - l1.Py) * l2.Dx) / det;
            result[i] = (l1.Px + t * l1.Dx, l1.Py + t * l1.Dy);
        }
        return result;
    }
}
