namespace DayZModMaker.Core.RealMap;

public static partial class WorldGen
{
    private static bool IsWaterArea(OsmArea a) =>
        a.Tag("natural") == "water" || a.Tag("landuse") is "reservoir" or "basin" or "salt_pond" || a.Tag("waterway") is "riverbank" or "dock";

    /// <summary>Lakes, ponds and river areas get a carved bed and DayZ water surfaces; river and stream lines get a channel.</summary>
    private static void Water(World w, OsmData osm)
    {
        var hg = w.HGrid;
        var stamp = new int[w.Heights.Length];
        int id = 0, planes = 0;
        var pond = DayZModels.Find(DayZModels.Pond)!;

        foreach (var a in osm.Areas.Where(IsWaterArea).OrderByDescending(a => a.Area))
        {
            if (a.Area < 120 || a.Outer.Count == 0) continue;
            var centre = GeoMath.Centroid(a.Outer.OrderByDescending(r => Math.Abs(GeoMath.SignedArea(r))).First());
            if (!a.Outer.Any(r => r.Any(p => w.OnMap(p)))) continue;
            if (w.OnMap(centre) && w.CoverAt(centre.X, centre.Z) == Cover.Sea) continue; // part of the sea already
            id++;

            // the shoreline's heights decide the water level
            var shore = new List<(P2 P, double H)>();
            foreach (var ring in a.Outer.Concat(a.Inner))
                for (int k = 0; k < ring.Length; k++)
                {
                    var p0 = ring[k]; var p1 = ring[(k + 1) % ring.Length];
                    double len = (p1 - p0).Length; int steps = Math.Max(1, (int)(len / 6));
                    for (int s = 0; s < steps; s++)
                    {
                        var p = p0 + (p1 - p0) * (s / (double)steps);
                        if (w.OnMap(p)) shore.Add((p, w.H(p.X, p.Z)));
                    }
                }
            if (shore.Count < 3) continue;
            var sorted = shore.Select(s => s.H).OrderBy(h => h).ToList();
            double p10 = sorted[(int)(sorted.Count * 0.1)], p90 = sorted[(int)(sorted.Count * 0.9)];
            bool flat = p90 - p10 <= 2.5;
            double flatLevel = Math.Max(0.35, p10 - 0.15);
            var level = flat ? (Func<P2, double>)(_ => flatLevel) : LocalLevel(shore);

            var inside = new List<int>();
            var rings = Rings(a);
            hg.Fill(rings, (c, r) => { int i = hg.Index(c, r); stamp[i] = id; inside.Add(i); });
            if (inside.Count == 0) continue;
            var shoreDist = new Dictionary<int, double>();
            foreach (var ring in a.Outer.Concat(a.Inner))
            {
                var closed = ring.Append(ring[0]).ToArray();
                hg.Stroke(closed, 20, (c, r, d, _) =>
                {
                    int i = hg.Index(c, r);
                    if (stamp[i] == id) { if (!shoreDist.TryGetValue(i, out var e) || d < e) shoreDist[i] = d; }
                    else if (d <= 6 && stamp[i] == 0)
                    {
                        var lv = level(new P2(hg.X(c), hg.Z(r)));
                        if (w.Heights[i] < lv + 0.25) w.Heights[i] = (float)(lv + 0.25); // a dry bank around the water
                    }
                });
            }
            foreach (var i in inside)
            {
                var p = new P2(hg.X(i % hg.N), hg.Z(i / hg.N));
                double d = shoreDist.TryGetValue(i, out var e) ? e : 20;
                double bed = level(p) - Math.Min(3.0, 0.4 + 0.13 * d);
                if (w.Heights[i] > bed) w.Heights[i] = (float)bed;
            }
            w.SGrid.Fill(rings, (c, r) => w.SetCover(w.SGrid.Index(c, r), Cover.Water));

            // water surfaces: 52 m DayZ pond planes, split into quarters along the shore
            double minX = a.Outer.SelectMany(r => r).Min(p => p.X), maxX = a.Outer.SelectMany(r => r).Max(p => p.X);
            double minZ = a.Outer.SelectMany(r => r).Min(p => p.Z), maxZ = a.Outer.SelectMany(r => r).Max(p => p.Z);
            minX = Math.Max(0, minX); minZ = Math.Max(0, minZ); maxX = Math.Min(w.L.Size, maxX); maxZ = Math.Min(w.L.Size, maxZ);
            bool In(P2 p)
            {
                int c = Math.Clamp((int)Math.Round(p.X / hg.Cell), 0, hg.N - 1), r = Math.Clamp((int)Math.Round(p.Z / hg.Cell), 0, hg.N - 1);
                return stamp[hg.Index(c, r)] == id;
            }
            void Square(double x0, double z0, double size)
            {
                var ctr = new P2(x0 + size / 2, z0 + size / 2);
                double lv = level(ctr);
                int inCount = 0; bool ok = true;
                for (int gx = 0; gx <= 2 && ok; gx++)
                    for (int gz = 0; gz <= 2; gz++)
                    {
                        var p = new P2(x0 + size * gx / 2, z0 + size * gz / 2);
                        if (In(p)) inCount++;
                        else if (!w.OnMap(p) || w.H(p.X, p.Z) < lv + 0.05) { ok = false; break; }
                    }
                if (inCount == 0) return;
                if (ok)
                {
                    w.Objects.Add(WrpObject.Upright(pond.Path, ctr.X, lv + pond.CenterY, ctr.Z, 0, size / pond.SizeX));
                    planes++;
                }
                else if (size > 14)
                {
                    double hs = size / 2;
                    Square(x0, z0, hs); Square(x0 + hs, z0, hs); Square(x0, z0 + hs, hs); Square(x0 + hs, z0 + hs, hs);
                }
            }
            for (double x = minX; x < maxX; x += pond.SizeX)
                for (double z = minZ; z < maxZ; z += pond.SizeZ)
                    Square(x, z, pond.SizeX);
            w.Add(flat ? "lakes and ponds" : "river areas");
        }
        w.Stats["water surfaces"] = planes;

        // rivers, streams and ditches drawn as lines
        double riverKm = 0;
        foreach (var l in osm.Lines)
        {
            var ww = l.Tag("waterway");
            if (ww is not ("river" or "stream" or "canal" or "drain" or "ditch" or "brook" or "tidal_channel")) continue;
            if (l.Tag("tunnel") is "culvert" or "yes" || l.Tag("intermittent") == "yes" && ww is "ditch" or "drain") continue;
            double width = ParseMetres(l.Tag("width")) ?? ww switch { "river" => 14, "canal" => 9, "stream" or "brook" or "tidal_channel" => 3, _ => 2 };
            width = Math.Clamp(width, 1.5, 60);
            double depth = ww switch { "river" => 2.6, "canal" => 2.2, "stream" or "brook" or "tidal_channel" => 1.1, _ => 0.7 };
            var pts = Resample(l.Points, 5);
            if (pts.Count < 2) continue;
            // water runs downhill: a river's bed never climbs in the direction it is drawn
            var bed = new double[pts.Count];
            for (int k = 0; k < pts.Count; k++)
            {
                double h = w.OnMap(pts[k]) ? w.H(pts[k].X, pts[k].Z) : (k > 0 ? bed[k - 1] + depth : 10);
                bed[k] = (k == 0 ? h : Math.Min(h, bed[k - 1] + depth)) - depth;
                if (k > 0 && bed[k] > bed[k - 1]) bed[k] = bed[k - 1];
            }
            double BedAt(double t) { int k = Math.Clamp((int)(t / 5), 0, pts.Count - 2); double f = Math.Clamp(t / 5 - k, 0, 1); return bed[k] * (1 - f) + bed[k + 1] * f; }
            double half = width / 2, reach = half + Math.Max(3, width * 0.6);
            hg.Stroke(pts, reach, (c, r, d, t) =>
            {
                int i = hg.Index(c, r);
                if (w.Sea[i]) return;
                double target = d <= half ? BedAt(t) : BedAt(t) + (d - half) * (depth + 0.8) / (reach - half);
                if (w.Heights[i] > target) w.Heights[i] = (float)target;
            });
            w.SGrid.Stroke(pts, half + 0.8, (c, r, d, _) =>
            {
                int i = w.SGrid.Index(c, r);
                if ((w.Cov[i] & 15) == Cover.Sea) return;
                if (width >= 6) w.SetCover(i, Cover.Water); else w.SetDetail(i, Detail.Riverbed);
            });
            if (width >= 8)
            {
                double scale = Math.Clamp(width / pond.SizeX, 0.15, 1.2), step = pond.SizeX * scale;
                double len = 0;
                for (int k = 0; k + 1 < pts.Count; k++) len += (pts[k + 1] - pts[k]).Length;
                for (double t = step / 2; t < len; t += step)
                {
                    var (p, dir) = PointAt(pts, t);
                    if (!w.OnMap(p, 2)) continue;
                    int c = Math.Clamp((int)Math.Round(p.X / hg.Cell), 0, hg.N - 1), r = Math.Clamp((int)Math.Round(p.Z / hg.Cell), 0, hg.N - 1);
                    if (stamp[hg.Index(c, r)] != 0 || w.Sea[hg.Index(c, r)]) continue; // the lake or sea already has water here
                    w.Objects.Add(WrpObject.Upright(pond.Path, p.X, BedAt(t) + depth * 0.7 + pond.CenterY, p.Z, dir.Heading, scale));
                    w.Add("water surfaces");
                }
            }
            riverKm += GeoMath.PolylineLength(pts) / 1000;
        }
        w.Stats["rivers and streams km"] = Math.Round(riverKm, 1);
    }

    /// <summary>Water level along a sloping river area: the low shore heights nearby.</summary>
    private static Func<P2, double> LocalLevel(List<(P2 P, double H)> shore)
    {
        const double B = 60;
        var buckets = new Dictionary<(int, int), List<double>>();
        foreach (var (p, h) in shore)
        {
            var k = ((int)Math.Floor(p.X / B), (int)Math.Floor(p.Z / B));
            if (!buckets.TryGetValue(k, out var l)) buckets[k] = l = new List<double>();
            l.Add(h);
        }
        var cache = new Dictionary<(int, int), double>();
        double global = shore.Select(s => s.H).OrderBy(h => h).ElementAt(shore.Count / 10);
        return p =>
        {
            var key = ((int)Math.Floor(p.X / 20), (int)Math.Floor(p.Z / 20));
            if (cache.TryGetValue(key, out var v)) return v;
            int bx = (int)Math.Floor(p.X / B), bz = (int)Math.Floor(p.Z / B);
            var hs = new List<double>();
            for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (buckets.TryGetValue((bx + dx, bz + dz), out var l)) hs.AddRange(l);
            if (hs.Count < 3) v = global - 0.15;
            else { hs.Sort(); v = hs[(int)(hs.Count * 0.1)] - 0.15; }
            v = Math.Max(0.35, Math.Round(v * 10) / 10);
            cache[key] = v;
            return v;
        };
    }

    internal static double? ParseMetres(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim().ToLowerInvariant().Replace(',', '.');
        double mul = 1;
        if (s.EndsWith("ft") || s.EndsWith("'")) { mul = 0.3048; s = s.TrimEnd('f', 't', '\'', ' '); }
        else s = s.Replace("m", "").Trim();
        return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v * mul : null;
    }

    /// <summary>Points every <paramref name="step"/> metres along a line (keeping its ends).</summary>
    internal static List<P2> Resample(IReadOnlyList<P2> line, double step)
    {
        var o = new List<P2>();
        if (line.Count == 0) return o;
        o.Add(line[0]);
        double carry = 0;
        for (int i = 0; i + 1 < line.Count; i++)
        {
            var a = line[i]; var b = line[i + 1]; double len = (b - a).Length;
            if (len < 1e-9) continue;
            double t = step - carry;
            while (t <= len) { o.Add(a + (b - a) * (t / len)); t += step; }
            carry = len - (t - step);
        }
        if ((o[^1] - line[^1]).Length > 0.01) o.Add(line[^1]);
        return o;
    }

    /// <summary>The point and direction at distance t along a line.</summary>
    internal static (P2 P, P2 Dir) PointAt(IReadOnlyList<P2> line, double t)
    {
        for (int i = 0; i + 1 < line.Count; i++)
        {
            var a = line[i]; var b = line[i + 1]; double len = (b - a).Length;
            if (t <= len || i + 2 == line.Count) { var f = len > 0 ? Math.Clamp(t / len, 0, 1) : 0; return (a + (b - a) * f, (b - a).Normalized()); }
            t -= len;
        }
        return (line[^1], new P2(0, 1));
    }
}
