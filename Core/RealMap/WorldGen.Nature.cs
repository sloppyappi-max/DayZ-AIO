namespace DayZAIO.Core.RealMap;

public static partial class WorldGen
{
    // ------------------------------------------------------------------ railways
    private static void Railways(World w, OsmData osm)
    {
        double km = 0;
        foreach (var l in osm.Lines)
        {
            var rw = l.Tag("railway");
            if (rw is not ("rail" or "light_rail" or "narrow_gauge" or "disused" or "abandoned" or "preserved")) continue;
            if (l.Tag("tunnel") is "yes" or "building_passage") continue;
            // DayZ has no railway bridge to place here, so a bridge leaves the ground under it as it is
            if (l.Tag("bridge") is not ("" or "no")) continue;
            var pts = Resample(l.Points, 5);
            if (pts.Count < 2) continue;
            var raw = pts.Select(p => w.H(Math.Clamp(p.X, 0, w.L.Size), Math.Clamp(p.Z, 0, w.L.Size))).ToArray();
            var prof = new double[raw.Length];
            for (int k = 0; k < raw.Length; k++)
            {
                double s = 0, n = 0;
                for (int j = Math.Max(0, k - 12); j <= Math.Min(raw.Length - 1, k + 12); j++) { double wt = 13 - Math.Abs(j - k); s += raw[j] * wt; n += wt; }
                prof[k] = Math.Max(0.8, s / n);
            }
            w.HGrid.Stroke(pts, 8, (c, r, d, t) =>
            {
                int i = w.HGrid.Index(c, r);
                if (w.Sea[i] || (w.Locked[i] && d > 3)) return;
                double wt = d <= 3 ? 1 : 1 - Smooth((d - 3) / 5);
                w.Heights[i] = (float)(w.Heights[i] + (Interp(prof, t, 5) - w.Heights[i]) * wt);
                if (wt >= 0.5) w.Locked[i] = true;
            });
            w.SGrid.Stroke(pts, 2.3, (c, r, _, _) =>
            {
                int i = w.SGrid.Index(c, r);
                if ((w.Cov[i] & 15) == Cover.Sea || (w.Cov[i] >> 4) == Detail.Asphalt) return;
                w.SetDetail(i, Detail.Rail);
            });
            LockCellsAlong(w, pts, 2.5);
            km += GeoMath.PolylineLength(pts) / 1000;
        }
        if (km > 0) w.Stats["railway km"] = Math.Round(km, 1);
    }

    // ------------------------------------------------------------------ trees and bushes
    private static string Pick(string[] list, double r) => list[Math.Min(list.Length - 1, (int)(r * list.Length))];

    private static void PlacePlant(World w, string path, P2 p, double scale, double heading)
    {
        var m = DayZModels.Find(path);
        if (m == null) return;
        // on a slope the trunk goes a little into the ground, so its downhill side doesn't show a gap
        double sink = Math.Min(0.6, w.Slope(p.X, p.Z) * 0.5);
        w.Objects.Add(WrpObject.Upright(path, p.X, w.H(p.X, p.Z) - sink + m.CenterY * scale, p.Z, heading, scale));
    }

    private static void Vegetation(World w, OsmData osm, CancellationToken ct)
    {
        var sg = w.SGrid; int seed = w.Options.Seed;
        double dens = Math.Clamp(w.Options.TreeDensity, 0.2, 2.0);
        long forestPx = 0;
        for (int i = 0; i < w.Cov.Length; i++) if ((w.Cov[i] & 15) == Cover.Forest && (w.Cov[i] >> 4) == Detail.None) forestPx++;
        double forestM2 = forestPx * w.L.SatRes * w.L.SatRes;
        double spacing = 7.5 / Math.Sqrt(dens);
        const double MaxTrees = 900_000;
        double est = forestM2 / (spacing * spacing);
        if (est > MaxTrees) { spacing *= Math.Sqrt(est / MaxTrees); w.Notes.Add($"Forests are thinned a little to keep the map under {MaxTrees:N0} trees."); }
        double conifer = Math.Abs(w.Options.Lat) switch { > 55 => 0.75, > 45 => 0.55, > 35 => 0.4, _ => 0.25 };
        int trees = 0, bushes = 0, reeds = 0, rocks = 0;
        int nx = (int)(w.L.Size / spacing);
        for (int gz = 0; gz < nx; gz++)
        {
            if ((gz & 31) == 0) ct.ThrowIfCancellationRequested();
            for (int gx = 0; gx < nx; gx++)
            {
                double r1 = Noise.Rand(gx, gz, seed), r2 = Noise.Rand(gx, gz, seed + 1), r3 = Noise.Rand(gx, gz, seed + 2), r4 = Noise.Rand(gx, gz, seed + 3);
                var p = new P2((gx + 0.1 + 0.8 * r1) * spacing, (gz + 0.1 + 0.8 * r2) * spacing);
                int i = w.SIndex(p.X, p.Z);
                if (i < 0) continue;
                byte cov = (byte)(w.Cov[i] & 15), det = (byte)(w.Cov[i] >> 4);
                if (det != Detail.None) continue;
                double heading = r3 * 360, scale = 0.78 + 0.37 * r4;
                switch (cov)
                {
                    case Cover.Forest:
                    {
                        bool edge = false;
                        foreach (var (dx, dz) in new[] { (spacing, 0.0), (-spacing, 0.0), (0.0, spacing), (0.0, -spacing) })
                            if (w.CoverAt(p.X + dx, p.Z + dz) != Cover.Forest) { edge = true; break; }
                        double rb = Noise.Rand(gx, gz, seed + 4);
                        if (edge && rb < 0.35 || rb < 0.06) { PlacePlant(w, Pick(w.Flora.Bushes, r3), p, 0.8 + 0.5 * r4, heading); bushes++; break; }
                        int leaf = w.Tint[i] >> 6;
                        double share = leaf == 1 ? 0.95 : leaf == 2 ? 0.04 : conifer;
                        double rs = Noise.Rand(gx, gz, seed + 5);
                        if (rs < share)
                            PlacePlant(w, rb < 0.2 ? Pick(w.Flora.YoungConifers, r4) : Pick(w.Flora.Conifers, Noise.Rand(gx, gz, seed + 6)), p, scale, heading);
                        else
                            PlacePlant(w, Pick(w.Flora.LeafTrees, Noise.Rand(gx, gz, seed + 6)), p, scale, heading);
                        trees++;
                        break;
                    }
                    case Cover.Scrub:
                        if (r4 < 0.5) { PlacePlant(w, Pick(w.Flora.Bushes, r3), p, 0.8 + 0.6 * r1, heading); bushes++; }
                        else if (r4 < 0.6) { PlacePlant(w, Pick(w.Flora.YoungConifers, r3), p, 0.9 + 0.4 * r1, heading); trees++; }
                        break;
                    case Cover.Wetland:
                        if (r4 < 0.4) { PlacePlant(w, DayZModels.Reeds, p, 0.8 + 0.4 * r1, heading); reeds++; }
                        else if (r4 < 0.46) { PlacePlant(w, Pick(w.Flora.Bushes, r3), p, 0.9, heading); bushes++; }
                        break;
                    case Cover.Orchard:
                        if (r4 < 0.6) { PlacePlant(w, Pick(w.Flora.OrchardTrees, r3), p, 0.85 + 0.3 * r1, heading); trees++; }
                        break;
                    case Cover.Residential:
                    case Cover.Farmyard:
                        // gardens
                        if (r4 < 0.035) { PlacePlant(w, Pick(w.Flora.LeafTrees, r3), p, 0.7 + 0.3 * r1, heading); trees++; }
                        else if (r4 < 0.06) { PlacePlant(w, Pick(w.Flora.Bushes, r3), p, 0.9, heading); bushes++; }
                        break;
                    case Cover.Meadow:
                    case Cover.Grass:
                    case Cover.Farm:
                        // the odd lone tree or bush; fields stay open
                        double lone = cov == Cover.Farm ? 0.0008 : cov == Cover.Meadow ? 0.006 : 0.004;
                        if (r4 < lone) { PlacePlant(w, Pick(w.Flora.LeafTrees, r3), p, 0.8 + 0.3 * r1, heading); trees++; }
                        else if (r4 < lone * 2) { PlacePlant(w, Pick(w.Flora.Bushes, r3), p, 1.0, heading); bushes++; }
                        break;
                    case Cover.Rock:
                        if (r4 < 0.03 && w.Slope(p.X, p.Z) < 1.2) { PlacePlant(w, Pick(DayZModels.Rocks, r3), p, 0.6 + 0.5 * r1, heading); rocks++; }
                        break;
                }
            }
        }
        // single trees and rows of trees mapped one by one
        foreach (var pt in osm.Points.Where(p => p.Tag("natural") == "tree" && w.OnMap(p.Pos, 2)))
        {
            if (w.DetailAt(pt.Pos.X, pt.Pos.Z) != Detail.None) continue;
            var r = Noise.Rand((int)(pt.Id & 0x7FFFFFFF), 1, seed);
            PlacePlant(w, pt.Tag("leaf_type") == "needleleaved" ? Pick(w.Flora.Conifers, r) : Pick(w.Flora.LeafTrees, r), pt.Pos, 0.85 + 0.25 * r, r * 360);
            trees++;
        }
        foreach (var l in osm.Lines.Where(l => l.Tag("natural") == "tree_row"))
            foreach (var p in Resample(l.Points, 8).Where(p => w.OnMap(p, 2) && w.DetailAt(p.X, p.Z) == Detail.None))
            {
                var r = Noise.Rand((int)p.X, (int)p.Z, seed);
                PlacePlant(w, Pick(w.Flora.LeafTrees, r), p, 0.8 + 0.3 * r, r * 360);
                trees++;
            }
        w.Stats["trees"] = trees; w.Stats["bushes"] = bushes;
        if (reeds > 0) w.Stats["reeds"] = reeds;
        if (rocks > 0) w.Stats["rocks"] = rocks;
    }

    // ------------------------------------------------------------------ walls, fences, hedges
    private static void Walls(World w, OsmData osm)
    {
        int pieces = 0;
        foreach (var l in osm.Lines)
        {
            if (!l.Tags.ContainsKey("barrier")) continue;
            var mid = l.Points[l.Points.Length / 2];
            if (l.Tag("barrier") == "hedge")
            {
                foreach (var p in Resample(l.Points, 2.8).Where(p => w.OnMap(p, 1) && w.DetailAt(p.X, p.Z) is Detail.None or Detail.Trail))
                {
                    var r = Noise.Rand((int)(p.X * 3), (int)(p.Z * 3), 11);
                    PlacePlant(w, Pick(w.Flora.Bushes, r), p, 0.8 + 0.3 * r, r * 360);
                    pieces++;
                }
                continue;
            }
            var landuse = w.OnMap(mid) ? w.CoverAt(mid.X, mid.Z) switch { Cover.Industrial or Cover.Commercial => "industrial", Cover.Military => "military", _ => "" } : "";
            var (path, plen) = DayZModels.WallFor(l.Tags, landuse);
            var m = path.Length > 0 ? DayZModels.Find(path) : null;
            if (m == null) continue;
            for (int s = 0; s + 1 < l.Points.Length; s++)
            {
                var a = l.Points[s]; var b = l.Points[s + 1]; var d = b - a; double len = d.Length;
                if (len < plen * 0.35) continue;
                var dir = d.Normalized();
                int k = Math.Max(1, (int)Math.Round(len / plen));
                for (int i = 0; i < k; i++)
                {
                    double start = Math.Min(i * plen, Math.Max(0, len - plen));
                    var c = a + dir * (start + plen / 2);
                    if (!w.OnMap(c, 1)) continue;
                    if (w.DetailAt(c.X, c.Z) is Detail.Asphalt or Detail.Gravel or Detail.Dirt or Detail.Rail) continue; // gateways
                    PlaceWallPiece(w, m, c, dir, plen);
                    pieces++;
                }
            }
        }
        if (pieces > 0) w.Stats["wall, fence and hedge pieces"] = pieces;
    }

    /// <summary>A wall or fence piece centred at c along dir, tilted with the slope so both its ends stand on the ground.</summary>
    internal static void PlaceWallPiece(World w, ModelInfo m, P2 c, P2 dir, double plen)
    {
        var e0 = c - dir * (plen / 2); var e1 = c + dir * (plen / 2);
        double h0 = w.H(e0.X, e0.Z), h1 = w.H(e1.X, e1.Z), hc = w.H(c.X, c.Z);
        double hy = Math.Min(hc, (h0 + h1) / 2);
        var side = new P2(-dir.Z, dir.X); // the model's front faces across the wall (its heading is the wall's - 90)
        double k = (h1 - h0) / plen;
        w.Objects.Add(WrpObject.Tilted(m.Path, c.X, hy + m.CenterY, c.Z, (side.X, 0, side.Z), (-k * dir.X, 1, -k * dir.Z)));
    }

    // ------------------------------------------------------------------ power lines
    private static void PowerLines(World w, OsmData osm)
    {
        int poles = 0;
        foreach (var l in osm.Lines)
        {
            var pw = l.Tag("power");
            if (pw is not ("line" or "minor_line")) continue;
            var m = DayZModels.Find(pw == "line" ? DayZModels.PoleConcrete : DayZModels.PoleWood)!;
            // a power line's points are its poles; long gaps get poles in between
            var pts = new List<(P2 P, P2 Dir)>();
            for (int i = 0; i < l.Points.Length; i++)
            {
                var prev = i > 0 ? (l.Points[i] - l.Points[i - 1]).Normalized() : new P2(0, 0);
                var next = i + 1 < l.Points.Length ? (l.Points[i + 1] - l.Points[i]).Normalized() : new P2(0, 0);
                var dir = (prev + next).Length > 0.1 ? (prev + next).Normalized() : (next.Length > 0 ? next : prev);
                pts.Add((l.Points[i], dir));
                if (i + 1 < l.Points.Length)
                {
                    double len = (l.Points[i + 1] - l.Points[i]).Length;
                    int extra = (int)Math.Floor(len / 70);
                    for (int k = 1; k <= extra; k++) pts.Add((l.Points[i] + (l.Points[i + 1] - l.Points[i]) * (k / (extra + 1.0)), next));
                }
            }
            foreach (var (p, dir) in pts)
            {
                if (!w.OnMap(p, 2)) continue;
                var det = w.DetailAt(p.X, p.Z);
                if (det is Detail.Asphalt or Detail.Gravel or Detail.Dirt or Detail.Rail or Detail.Building) continue;
                if (w.CoverAt(p.X, p.Z) is Cover.Water or Cover.Sea) continue;
                w.Objects.Add(WrpObject.Upright(m.Path, p.X, w.H(p.X, p.Z) - Math.Min(0.4, w.Slope(p.X, p.Z) * 0.3) + m.CenterY, p.Z, dir.Heading));
                poles++;
            }
        }
        if (poles > 0) w.Stats["power poles"] = poles;
    }

    // ------------------------------------------------------------------ names on the map
    private static string? NiceName(IReadOnlyDictionary<string, string> t)
    {
        foreach (var k in new[] { "name:en", "int_name", "name" })
            if (t.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v) && v.All(ch => ch < 0x530 || char.IsWhiteSpace(ch) || char.IsPunctuation(ch)))
                return v.Trim().Replace("\"", "'");
        return null;
    }

    private static void Names(World w, OsmData osm)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in osm.Points.OrderBy(p => p.Tag("place") switch { "city" => 0, "town" => 1, "village" => 2, "suburb" => 3, _ => 4 }))
        {
            string type = p.Tag("place") switch
            {
                "city" => "Capital", "town" => "City", "village" or "suburb" => "Village",
                "hamlet" or "quarter" or "neighbourhood" or "locality" or "isolated_dwelling" or "farm" => "Local",
                _ => p.Tag("natural") == "peak" ? "Hill" : "",
            };
            if (type.Length == 0 || !w.OnMap(p.Pos, 20)) continue;
            var name = NiceName(p.Tags);
            if (name == null || !seen.Add(name)) continue;
            w.Names.Add(new PlaceName(name, type, p.Pos));
        }
        foreach (var a in osm.Areas.Where(a => a.Tag("place") is "island" or "islet" or "square" || a.Tag("natural") == "water" && a.Area > 40000))
        {
            var name = NiceName(a.Tags);
            var c = GeoMath.Centroid(a.Outer[0]);
            if (name == null || !w.OnMap(c, 20) || !seen.Add(name)) continue;
            w.Names.Add(new PlaceName(name, a.Tag("natural") == "water" ? "Marine" : "Local", c));
        }
        w.Stats["place names"] = w.Names.Count;
    }

    // ------------------------------------------------------------------ where players start
    private static void Spawns(World w)
    {
        int size = w.L.Size;
        var cands = new List<(P2 P, double Score)>();
        bool anySea = w.Sea.Any(s => s);
        for (double z = 150; z < size - 150; z += 90)
            for (double x = 150; x < size - 150; x += 90)
            {
                var p = new P2(x, z);
                double edge = Math.Min(Math.Min(x, z), Math.Min(size - x, size - z));
                var cov = w.CoverAt(x, z);
                if (cov is Cover.Sea or Cover.Water or Cover.Rock || w.DetailAt(x, z) is Detail.Building or Detail.Rail) continue;
                if (w.Slope(x, z) > 0.3 || w.H(x, z) < 1) continue;
                double score = 0;
                if (anySea)
                {
                    // DayZ players start along the coast
                    double near = double.MaxValue;
                    for (double a = 0; a < Math.PI * 2; a += Math.PI / 4)
                        for (double d = 60; d <= 420; d += 60)
                            if (w.CoverAt(x + Math.Cos(a) * d, z + Math.Sin(a) * d) == Cover.Sea) { near = Math.Min(near, d); break; }
                    if (near == double.MaxValue) continue;
                    score = 1000 - near;
                }
                else
                {
                    // no coast: start in a band a few hundred metres in from the map edge
                    if (edge > 900) continue;
                    score = 1000 - Math.Abs(edge - 450);
                }
                if (cov is Cover.Residential or Cover.Commercial or Cover.Industrial) score -= 300;
                cands.Add((p, score));
            }
        if (cands.Count == 0) cands.Add((new P2(size / 2.0, size / 2.0), 0));
        var best = cands.OrderByDescending(c => c.Score).Take(Math.Max(40, cands.Count / 3)).Select(c => c.P).ToList();
        var pick = new List<P2> { best[0] };
        while (pick.Count < Math.Min(14, best.Count))
        {
            var far = best.OrderByDescending(c => pick.Min(p => (p - c).Length)).First();
            if (pick.Min(p => (p - far).Length) < 250) break;
            pick.Add(far);
        }
        w.Spawns.AddRange(pick);
        w.Stats["spawn areas"] = pick.Count;
    }
}
