namespace DayZModMaker.Core.RealMap;

/// <summary>A point on the map in metres: X east, Z north, (0,0) is the south-west corner (DayZ's own axes).</summary>
public readonly record struct P2(double X, double Z)
{
    public static P2 operator +(P2 a, P2 b) => new(a.X + b.X, a.Z + b.Z);
    public static P2 operator -(P2 a, P2 b) => new(a.X - b.X, a.Z - b.Z);
    public static P2 operator *(P2 a, double k) => new(a.X * k, a.Z * k);
    public double Length => Math.Sqrt(X * X + Z * Z);
    public double Dot(P2 o) => X * o.X + Z * o.Z;
    public double Cross(P2 o) => X * o.Z - Z * o.X;
    public P2 Normalized() { var l = Length; return l > 1e-12 ? new(X / l, Z / l) : new(0, 0); }
    /// <summary>Compass heading in degrees of this direction: 0 = north (+Z), 90 = east (+X).</summary>
    public double Heading => Math.Atan2(X, Z) * 180 / Math.PI;
}

/// <summary>
/// Flattens the area around a real place onto a square DayZ map. Spherical transverse Mercator centred on the
/// map, so distances and angles stay true to well under 0.1% across a 20 km map.
/// </summary>
public sealed class LocalProjection
{
    public const double EarthRadius = 6371008.8;
    private const double D2R = Math.PI / 180, R2D = 180 / Math.PI;
    private readonly double _phi0, _lam0;

    public double Lat { get; }
    public double Lon { get; }
    /// <summary>Map size (width and height) in metres.</summary>
    public double Size { get; }

    public LocalProjection(double lat, double lon, double size)
    {
        if (lat is < -84 or > 84) throw new ArgumentOutOfRangeException(nameof(lat), "Pick a place between 84° south and 84° north.");
        Lat = lat; Lon = NormLon(lon); Size = size;
        _phi0 = lat * D2R; _lam0 = Lon * D2R;
    }

    public P2 ToWorld(double lat, double lon)
    {
        double phi = lat * D2R, dl = NormLon(lon - Lon) * D2R;
        double b = Math.Cos(phi) * Math.Sin(dl);
        b = Math.Clamp(b, -0.999999999, 0.999999999);
        double x = 0.5 * EarthRadius * Math.Log((1 + b) / (1 - b));
        double y = EarthRadius * (Math.Atan2(Math.Tan(phi), Math.Cos(dl)) - _phi0);
        return new P2(x + Size / 2, y + Size / 2);
    }

    public (double Lat, double Lon) ToLatLon(double x, double z)
    {
        double u = (x - Size / 2) / EarthRadius, v = (z - Size / 2) / EarthRadius;
        double d = v + _phi0;
        double phi = Math.Asin(Math.Clamp(Math.Sin(d) / Math.Cosh(u), -1, 1));
        double lam = _lam0 + Math.Atan2(Math.Sinh(u), Math.Cos(d));
        return (phi * R2D, NormLon(lam * R2D));
    }

    /// <summary>Latitude/longitude box holding the map plus a margin in metres (south, west, north, east).</summary>
    public (double S, double W, double N, double E) Bounds(double margin = 0)
    {
        double s = double.MaxValue, w = double.MaxValue, n = double.MinValue, e = double.MinValue;
        for (int i = 0; i <= 8; i++)
            foreach (var (x, z) in new[] { (i / 8.0, 0.0), (i / 8.0, 1.0), (0.0, i / 8.0), (1.0, i / 8.0) })
            {
                var (la, lo) = ToLatLon(-margin + x * (Size + 2 * margin), -margin + z * (Size + 2 * margin));
                lo = Lon + NormLon(lo - Lon); // keep one side of the date line
                s = Math.Min(s, la); n = Math.Max(n, la); w = Math.Min(w, lo); e = Math.Max(e, lo);
            }
        return (s, w, n, e);
    }

    public static double NormLon(double lon)
    {
        lon %= 360;
        if (lon > 180) lon -= 360;
        if (lon <= -180) lon += 360;
        return lon;
    }
}

/// <summary>Web Mercator tile maths (the scheme web map tiles use).</summary>
public static class WebMercator
{
    public const double MaxLat = 85.05112878;

    /// <summary>Fractional tile coordinates of a place at zoom z.</summary>
    public static (double X, double Y) Tile(double lat, double lon, int z)
    {
        lat = Math.Clamp(lat, -MaxLat, MaxLat);
        double n = 1 << z, phi = lat * Math.PI / 180;
        double x = (LocalProjection.NormLon(lon) + 180) / 360 * n;
        double y = (1 - Math.Log(Math.Tan(phi) + 1 / Math.Cos(phi)) / Math.PI) / 2 * n;
        return (x, y);
    }

    public static (double Lat, double Lon) LatLon(double x, double y, int z)
    {
        double n = 1 << z;
        double lon = x / n * 360 - 180;
        double lat = Math.Atan(Math.Sinh(Math.PI * (1 - 2 * y / n))) * 180 / Math.PI;
        return (lat, lon);
    }

    /// <summary>Ground size of one pixel of a 256 px tile at this latitude and zoom, in metres.</summary>
    public static double MetresPerPixel(double lat, int z) =>
        2 * Math.PI * LocalProjection.EarthRadius * Math.Cos(lat * Math.PI / 180) / (256.0 * (1 << z));
}

public static class GeoMath
{
    /// <summary>Area of a ring (positive when counter-clockwise with X east and Z north).</summary>
    public static double SignedArea(IReadOnlyList<P2> r)
    {
        double a = 0;
        for (int i = 0, j = r.Count - 1; i < r.Count; j = i++) a += (r[j].X * r[i].Z) - (r[i].X * r[j].Z);
        return a / 2;
    }

    public static P2 Centroid(IReadOnlyList<P2> r)
    {
        double a = 0, cx = 0, cz = 0;
        for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
        {
            var f = r[j].X * r[i].Z - r[i].X * r[j].Z;
            a += f; cx += (r[j].X + r[i].X) * f; cz += (r[j].Z + r[i].Z) * f;
        }
        if (Math.Abs(a) < 1e-9)
        {
            double sx = 0, sz = 0;
            foreach (var p in r) { sx += p.X; sz += p.Z; }
            return new P2(sx / Math.Max(1, r.Count), sz / Math.Max(1, r.Count));
        }
        return new P2(cx / (3 * a), cz / (3 * a));
    }

    public static bool InRing(IReadOnlyList<P2> r, P2 p)
    {
        bool c = false;
        for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
            if ((r[i].Z > p.Z) != (r[j].Z > p.Z) && p.X < (r[j].X - r[i].X) * (p.Z - r[i].Z) / (r[j].Z - r[i].Z) + r[i].X) c = !c;
        return c;
    }

    public static double PolylineLength(IReadOnlyList<P2> pts)
    {
        double l = 0;
        for (int i = 1; i < pts.Count; i++) l += (pts[i] - pts[i - 1]).Length;
        return l;
    }

    /// <summary>Distance from p to the segment a–b.</summary>
    public static double SegDist(P2 p, P2 a, P2 b)
    {
        var ab = b - a; var l2 = ab.Dot(ab);
        var t = l2 > 0 ? Math.Clamp((p - a).Dot(ab) / l2, 0, 1) : 0;
        return (p - (a + ab * t)).Length;
    }

    /// <summary>Convex hull (counter-clockwise), Andrew's monotone chain.</summary>
    public static List<P2> Hull(IEnumerable<P2> points)
    {
        var p = points.Distinct().OrderBy(q => q.X).ThenBy(q => q.Z).ToList();
        if (p.Count < 3) return p;
        var h = new List<P2>(p.Count * 2);
        foreach (var q in p) { while (h.Count >= 2 && (h[^1] - h[^2]).Cross(q - h[^2]) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
        int lower = h.Count + 1;
        for (int i = p.Count - 2; i >= 0; i--) { var q = p[i]; while (h.Count >= lower && (h[^1] - h[^2]).Cross(q - h[^2]) <= 0) h.RemoveAt(h.Count - 1); h.Add(q); }
        h.RemoveAt(h.Count - 1);
        return h;
    }

    /// <summary>
    /// Smallest rectangle around a footprint, at any angle. Returns its centre, its long side, short side and the
    /// compass heading (0–180°) of the long side.
    /// </summary>
    public static (P2 Center, double Length, double Width, double Heading) MinRect(IReadOnlyList<P2> ring)
    {
        var h = Hull(ring);
        if (h.Count < 3)
        {
            var c = h.Count > 0 ? h[0] : new P2(0, 0);
            var l = h.Count == 2 ? (h[1] - h[0]).Length : 0;
            var hd = h.Count == 2 ? NormHeading((h[1] - h[0]).Heading) : 0;
            return (h.Count == 2 ? (h[0] + h[1]) * 0.5 : c, l, 0, hd);
        }
        double bestArea = double.MaxValue; (P2, double, double, double) best = default;
        for (int i = 0; i < h.Count; i++)
        {
            var e = (h[(i + 1) % h.Count] - h[i]).Normalized();
            if (e.Length < 0.5) continue;
            var n = new P2(-e.Z, e.X);
            double minU = double.MaxValue, maxU = double.MinValue, minV = double.MaxValue, maxV = double.MinValue;
            foreach (var q in h)
            {
                var u = q.Dot(e); var v = q.Dot(n);
                minU = Math.Min(minU, u); maxU = Math.Max(maxU, u); minV = Math.Min(minV, v); maxV = Math.Max(maxV, v);
            }
            var area = (maxU - minU) * (maxV - minV);
            if (area < bestArea - 1e-9)
            {
                bestArea = area;
                var cu = (minU + maxU) / 2; var cv = (minV + maxV) / 2;
                var center = e * cu + n * cv;
                double lu = maxU - minU, lv = maxV - minV;
                best = lu >= lv ? (center, lu, lv, NormHeading(e.Heading)) : (center, lv, lu, NormHeading(n.Heading));
            }
        }
        return best;
    }

    /// <summary>Heading folded into 0–180° (a rectangle looks the same turned half way round).</summary>
    public static double NormHeading(double h)
    {
        h %= 180;
        if (h < 0) h += 180;
        return h;
    }
}
