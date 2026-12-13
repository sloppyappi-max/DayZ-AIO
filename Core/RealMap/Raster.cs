namespace DayZModMaker.Core.RealMap;

/// <summary>
/// A square grid laid over the map. Image grids (<see cref="NorthUp"/>) have pixel centres at (c+0.5)·Cell with
/// row 0 at the north edge. Height grids have their samples on the corners, x = c·Cell, with row 0 at the south edge.
/// </summary>
public sealed class GridSpec
{
    public int N { get; }
    public double Cell { get; }
    public bool NorthUp { get; }
    /// <summary>Map size in metres.</summary>
    public double Size { get; }
    private readonly double _off;

    public GridSpec(int n, double cell, bool northUp)
    {
        N = n; Cell = cell; NorthUp = northUp; Size = n * cell; _off = northUp ? 0.5 : 0;
    }

    public double X(int c) => (c + _off) * Cell;
    public double Z(int r) => NorthUp ? Size - (r + _off) * Cell : (r + _off) * Cell;
    public int Col(double x) => (int)Math.Floor(x / Cell - _off);
    public int Row(double z) => NorthUp ? (int)Math.Floor((Size - z) / Cell - _off) : (int)Math.Floor(z / Cell - _off);
    public bool Inside(int c, int r) => c >= 0 && r >= 0 && c < N && r < N;
    public int Index(int c, int r) => r * N + c;

    /// <summary>Calls plot(c, r) for every cell whose centre is inside the rings (even-odd, so inner rings are holes).</summary>
    public void Fill(IReadOnlyList<IReadOnlyList<P2>> rings, Action<int, int> plot)
    {
        double minZ = double.MaxValue, maxZ = double.MinValue;
        foreach (var ring in rings) foreach (var p in ring) { minZ = Math.Min(minZ, p.Z); maxZ = Math.Max(maxZ, p.Z); }
        if (minZ > maxZ) return;
        int r0 = Row(NorthUp ? maxZ : minZ), r1 = Row(NorthUp ? minZ : maxZ) + 1;
        r0 = Math.Max(0, r0); r1 = Math.Min(N - 1, r1);
        var xs = new List<double>();
        for (int r = r0; r <= r1; r++)
        {
            double z = Z(r);
            xs.Clear();
            foreach (var ring in rings)
            {
                int n = ring.Count;
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    var a = ring[j]; var b = ring[i];
                    if ((a.Z > z) != (b.Z > z)) xs.Add(a.X + (z - a.Z) * (b.X - a.X) / (b.Z - a.Z));
                }
            }
            if (xs.Count < 2) continue;
            xs.Sort();
            for (int k = 0; k + 1 < xs.Count; k += 2)
            {
                int c0 = (int)Math.Ceiling(xs[k] / Cell - _off), c1 = (int)Math.Floor(xs[k + 1] / Cell - _off);
                c0 = Math.Max(0, c0); c1 = Math.Min(N - 1, c1);
                for (int c = c0; c <= c1; c++) plot(c, r);
            }
        }
    }

    /// <summary>
    /// Calls plot(c, r, distance, along) for every cell centre within <paramref name="reach"/> metres of the line.
    /// "along" is the distance along the line to the nearest point. A cell near two segments gets the nearer one.
    /// </summary>
    public void Stroke(IReadOnlyList<P2> line, double reach, Action<int, int, double, double> plot)
    {
        if (line.Count < 2) return;
        // nearest segment per cell, so bends don't plot a cell twice with different values
        var best = new Dictionary<int, (double D, double T)>();
        double along = 0;
        for (int s = 0; s + 1 < line.Count; s++)
        {
            var a = line[s]; var b = line[s + 1]; var ab = b - a; double len = ab.Length;
            if (len < 1e-6) continue;
            double minX = Math.Min(a.X, b.X) - reach, maxX = Math.Max(a.X, b.X) + reach;
            double minZ = Math.Min(a.Z, b.Z) - reach, maxZ = Math.Max(a.Z, b.Z) + reach;
            int c0 = Math.Max(0, Col(minX)), c1 = Math.Min(N - 1, Col(maxX) + 1);
            int ra = Row(minZ), rb = Row(maxZ);
            int r0 = Math.Max(0, Math.Min(ra, rb)), r1 = Math.Min(N - 1, Math.Max(ra, rb) + 1);
            for (int r = r0; r <= r1; r++)
            {
                double z = Z(r);
                for (int c = c0; c <= c1; c++)
                {
                    var p = new P2(X(c), z);
                    double t = Math.Clamp((p - a).Dot(ab) / (len * len), 0, 1);
                    double d = (p - (a + ab * t)).Length;
                    if (d > reach) continue;
                    int key = Index(c, r);
                    if (!best.TryGetValue(key, out var cur) || d < cur.D) best[key] = (d, along + t * len);
                }
            }
            along += len;
        }
        foreach (var (key, v) in best) plot(key % N, key / N, v.D, v.T);
    }
}

/// <summary>Small helpers for float grids (height maps).</summary>
public static class FloatGrid
{
    public static double Sample(float[] g, int n, double cell, double x, double z)
    {
        double fx = Math.Clamp(x / cell, 0, n - 1.000001), fz = Math.Clamp(z / cell, 0, n - 1.000001);
        int i = (int)fx, j = (int)fz; double ax = fx - i, az = fz - j;
        int i1 = Math.Min(n - 1, i + 1), j1 = Math.Min(n - 1, j + 1);
        return g[j * n + i] * (1 - ax) * (1 - az) + g[j * n + i1] * ax * (1 - az) + g[j1 * n + i] * (1 - ax) * az + g[j1 * n + i1] * ax * az;
    }

    /// <summary>Separable Gaussian-ish blur (repeated box blur), radius in cells.</summary>
    public static float[] Blur(float[] g, int n, int radius, int passes = 2)
    {
        var a = (float[])g.Clone(); var b = new float[a.Length];
        for (int p = 0; p < passes; p++)
        {
            BoxH(a, b, n, radius); BoxV(b, a, n, radius);
        }
        return a;
    }

    private static void BoxH(float[] src, float[] dst, int n, int r)
    {
        Parallel.For(0, n, j =>
        {
            int o = j * n; double sum = 0; int cnt = 0;
            for (int i = 0; i <= Math.Min(n - 1, r); i++) { sum += src[o + i]; cnt++; }
            for (int i = 0; i < n; i++)
            {
                dst[o + i] = (float)(sum / cnt);
                int add = i + r + 1, rem = i - r;
                if (add < n) { sum += src[o + add]; cnt++; }
                if (rem >= 0) { sum -= src[o + rem]; cnt--; }
            }
        });
    }

    private static void BoxV(float[] src, float[] dst, int n, int r)
    {
        Parallel.For(0, n, i =>
        {
            double sum = 0; int cnt = 0;
            for (int j = 0; j <= Math.Min(n - 1, r); j++) { sum += src[j * n + i]; cnt++; }
            for (int j = 0; j < n; j++)
            {
                dst[j * n + i] = (float)(sum / cnt);
                int add = j + r + 1, rem = j - r;
                if (add < n) { sum += src[add * n + i]; cnt++; }
                if (rem >= 0) { sum -= src[rem * n + i]; cnt--; }
            }
        });
    }
}

/// <summary>Repeatable pseudo-random numbers and smooth noise, so the same place always makes the same map.</summary>
public static class Noise
{
    public static uint Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B1u ^ (uint)x * 0x85EBCA77u ^ (uint)y * 0xC2B2AE3Du;
            h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
            return h;
        }
    }

    public static double Rand(int x, int y, int seed) => Hash(x, y, seed) / 4294967296.0;

    /// <summary>Smooth value noise in [0,1].</summary>
    public static double Value(double x, double y, int seed)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        double a = Rand(xi, yi, seed), b = Rand(xi + 1, yi, seed), c = Rand(xi, yi + 1, seed), d = Rand(xi + 1, yi + 1, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    public static double Fbm(double x, double y, int seed, int octaves = 3)
    {
        double sum = 0, amp = 0.5, norm = 0;
        for (int o = 0; o < octaves; o++) { sum += Value(x, y, seed + o * 131) * amp; norm += amp; amp *= 0.5; x *= 2.03; y *= 2.03; }
        return sum / norm;
    }
}
