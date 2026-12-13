namespace DayZModMaker.Core.RealMap;

/// <summary>A quick look at a place before the map is made: its real heights, shaded and coloured by height.</summary>
public static class Peek
{
    /// <summary>The height data have no bathymetry in many seas (they read 0 there), so anything this low counts as water.</summary>
    private const double SeaLevel = 0.5;

    /// <summary>SeaPercent: the part of the square at or below sea level.</summary>
    public sealed record Result(byte[] Png, double Lowest, double Highest, double SeaPercent);

    /// <summary>Heights to download for a look: about <paramref name="px"/> samples across the map.</summary>
    public static double Cell(int size, int px = 256) => size / (double)px;

    public static Result Make(HeightSource hs, LocalProjection proj, int px = 256)
    {
        double size = proj.Size, cell = size / px;
        var h = new double[px * px];
        for (int y = 0; y < px; y++)
            for (int x = 0; x < px; x++)
            {
                var (lat, lon) = proj.ToLatLon((x + 0.5) * cell, size - (y + 0.5) * cell); // row 0 is north
                h[y * px + x] = hs.At(lat, lon);
            }
        double lo = double.MaxValue, hi = double.MinValue;
        int sea = 0;
        foreach (var v in h) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); if (v < SeaLevel) sea++; }
        var img = new Image8(px, px, 3);
        // flat land gets its relief made stronger, high mountains softer; light from the north-west, fairly high
        double Ex = Math.Clamp(400 / Math.Max(1, hi - lo), 0.6, 2.5);
        const double K = 1.2;
        for (int y = 0; y < px; y++)
            for (int x = 0; x < px; x++)
            {
                double v = h[y * px + x];
                double gx = Ex * (h[y * px + Math.Min(px - 1, x + 1)] - h[y * px + Math.Max(0, x - 1)]) / (2 * cell);
                double gz = Ex * (h[Math.Max(0, y - 1) * px + x] - h[Math.Min(px - 1, y + 1) * px + x]) / (2 * cell); // rising to the north
                // the ground's normal is (-gx, 1, -gz); the light comes from (-1, K, 1): west, up, north
                double lit = (gx - gz + K) / (Math.Sqrt(gx * gx + 1 + gz * gz) * K); // 1 on flat ground
                double shade = Math.Clamp(0.45 + 0.55 * lit, 0.5, 1.3);
                (double r, double g, double b) c;
                if (v < SeaLevel)
                {
                    double d = Math.Clamp(-v / 60, 0, 1);
                    c = (48 - 20 * d, 92 - 30 * d, 128 - 25 * d);
                    shade = 1;
                }
                else c = Colour(v);
                img.Set(x, y, B(c.r * shade), B(c.g * shade), B(c.b * shade));
            }
        return new Result(Png.Encode(img), Math.Round(lo, 1), Math.Round(hi, 1), Math.Round(100.0 * sea / h.Length, 1));
    }

    // colours by real height: green lowland, olive and brown hills, grey rock, snow on the highest mountains
    private static readonly (double H, double R, double G, double B)[] Bands =
    {
        (0, 92, 118, 62), (250, 108, 126, 66), (700, 138, 134, 82), (1300, 150, 132, 98), (2100, 138, 124, 108), (3000, 156, 152, 146), (4200, 214, 214, 210), (6000, 240, 240, 240),
    };

    private static (double, double, double) Colour(double v)
    {
        for (int i = 1; i < Bands.Length; i++)
            if (v <= Bands[i].H)
            {
                var (h0, r0, g0, b0) = Bands[i - 1];
                var (h1, r1, g1, b1) = Bands[i];
                return Mix((r0, g0, b0), (r1, g1, b1), (v - h0) / (h1 - h0));
            }
        var l = Bands[^1];
        return (l.R, l.G, l.B);
    }

    private static (double, double, double) Mix((double R, double G, double B) a, (double R, double G, double B) b, double t) =>
        (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

    private static byte B(double v) => (byte)Math.Clamp((int)Math.Round(v), 0, 255);
}
