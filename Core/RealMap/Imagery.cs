using System.Globalization;
using StbImageSharp;

namespace DayZAIO.Core.RealMap;

/// <summary>
/// The satellite picture of a map (Sentinel-2 cloudless by EOX, the same pictures as the globe, about 7 to 10 m a pixel),
/// for finding where trees really grow: woods OpenStreetMap hasn't drawn, tree rows, gardens and river banks.
/// </summary>
public sealed class Imagery
{
    public const int Zoom = MapTiles.SatelliteMaxZoom;
    private readonly Dictionary<(int X, int Y), byte[]> _tiles;
    private readonly LocalProjection _proj;
    private readonly int _zoom;

    public Imagery(LocalProjection proj, int zoom, Dictionary<(int X, int Y), byte[]> tiles) { _proj = proj; _zoom = zoom; _tiles = tiles; }

    /// <summary>How many tiles it has, and how many the map needed.</summary>
    public int Tiles => _tiles.Count;
    public int Wanted { get; init; }

    /// <summary>The picture's colour at a place on the map (metres), or null where there's no picture.</summary>
    public (byte R, byte G, byte B)? At(double x, double z)
    {
        var (la, lo) = _proj.ToLatLon(x, z);
        var (tx, ty) = WebMercator.Tile(la, lo, _zoom);
        int ix = (int)Math.Floor(tx), iy = (int)Math.Floor(ty);
        if (!_tiles.TryGetValue((ix, iy), out var px)) return null;
        int c = Math.Clamp((int)((tx - ix) * 256), 0, 255), r = Math.Clamp((int)((ty - iy) * 256), 0, 255);
        int i = (r * 256 + c) * 3;
        return (px[i], px[i + 1], px[i + 2]);
    }

    /// <summary>The picture's colour at a place, blended between its pixels (so it isn't blocky up close), or null.</summary>
    public (double R, double G, double B)? Smooth(double x, double z)
    {
        var (la, lo) = _proj.ToLatLon(x, z);
        var (tx, ty) = WebMercator.Tile(la, lo, _zoom);
        double fx = tx * 256 - 0.5, fy = ty * 256 - 0.5;
        long x0 = (long)Math.Floor(fx), y0 = (long)Math.Floor(fy);
        double ax = fx - x0, ay = fy - y0;
        double r = 0, g = 0, b = 0, wsum = 0;
        for (int dy = 0; dy <= 1; dy++)
            for (int dx = 0; dx <= 1; dx++)
            {
                long px = x0 + dx, py = y0 + dy;
                if (!_tiles.TryGetValue(((int)(px >> 8), (int)(py >> 8)), out var t)) continue;
                double wt = (dx == 0 ? 1 - ax : ax) * (dy == 0 ? 1 - ay : ay);
                int i = ((int)(py & 255) * 256 + (int)(px & 255)) * 3;
                r += t[i] * wt; g += t[i + 1] * wt; b += t[i + 2] * wt; wsum += wt;
            }
        return wsum < 1e-6 ? null : (r / wsum, g / wsum, b / wsum);
    }

    /// <summary>
    /// How surely a colour is tree crowns (0 to 1): seen from above in summer, woods and tree groups are dark and
    /// clearly green; meadows and fields are lighter, towns grey, red or brown, water dark but not green.
    /// Measured on Sentinel-2 cloudless pictures: woods about (18, 36, 15), meadows (48, 60, 33), towns (75, 72, 45).
    /// </summary>
    public static double CanopyOf(byte r, byte g, byte b)
    {
        double l = (r + g + b) / 3.0;
        double dark = Math.Clamp((40 - l) / 12, 0, 1), overRed = Math.Clamp((g - r - 4) / 10.0, 0, 1), overBlue = Math.Clamp((g - b - 4) / 10.0, 0, 1);
        return dark * overRed * overBlue;
    }

    /// <summary>How surely there are trees at a place (0 where there's no picture).</summary>
    public double Canopy(double x, double z) => At(x, z) is var (r, g, b) ? CanopyOf(r, g, b) : 0;

    /// <summary>The tiles a map needs (with a margin).</summary>
    public static List<(int X, int Y)> TilesFor(LocalProjection proj, int zoom = Zoom)
    {
        var (s, w, n, e) = proj.Bounds(200);
        var (x0, y0) = WebMercator.Tile(n, w, zoom);
        var (x1, y1) = WebMercator.Tile(s, e, zoom);
        var list = new List<(int, int)>();
        for (int y = (int)Math.Floor(y0); y <= (int)Math.Floor(y1); y++)
            for (int x = (int)Math.Floor(x0); x <= (int)Math.Floor(x1); x++)
                list.Add((((x % (1 << zoom)) + (1 << zoom)) % (1 << zoom), y));
        return list;
    }

    /// <summary>
    /// Gets the map's satellite picture through the app's tile store (the copy kept from the globe when there is one).
    /// Tiles that can't be had are left out; returns null when most are missing.
    /// </summary>
    public static async Task<Imagery?> LoadAsync(MapTiles store, LocalProjection proj, IProgress<Progress>? progress, CancellationToken ct)
    {
        var want = TilesFor(proj);
        var got = new Dictionary<(int, int), byte[]>();
        int done = 0;
        var inv = CultureInfo.InvariantCulture;
        using var gate = new SemaphoreSlim(8);
        var jobs = want.Select(async t =>
        {
            await gate.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                var a = await store.GetAsync(string.Format(inv, "https://{0}/satellite/{1}/{2}/{3}.jpg", MapTiles.Host, Zoom, t.Y, t.X));
                if (a.Status == 200 && a.Body != null)
                {
                    var rgb = Decode(a.Body);
                    if (rgb != null) lock (got) got[t] = rgb;
                }
            }
            finally
            {
                gate.Release();
                int d = Interlocked.Increment(ref done);
                progress?.Report(new Progress("sat", d / (double)want.Count, $"Satellite picture (Sentinel-2 cloudless by EOX), for where trees grow: {d} of {want.Count} tiles"));
            }
        });
        await Task.WhenAll(jobs);
        if (got.Count < want.Count / 2) return null;
        return new Imagery(proj, Zoom, got) { Wanted = want.Count };
    }

    /// <summary>A 256 × 256 JPEG tile as RGB bytes, or null if it isn't one.</summary>
    public static byte[]? Decode(byte[] jpeg)
    {
        try
        {
            var img = ImageResult.FromMemory(jpeg, ColorComponents.RedGreenBlue);
            return img.Width == 256 && img.Height == 256 ? img.Data : null;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IndexOutOfRangeException or NullReferenceException) { return null; }
    }
}
