namespace DayZAIO.Core.RealMap;

public static partial class WorldGen
{
    private sealed class RoadWay
    {
        public required RoadFamily Family { get; init; }
        public required List<P2> Points { get; set; }
        public bool Bridge { get; init; }
        public int Rank => Family.Key switch { "asf1" => 7, "asf2" => 6, "city" => 5, "asf3" => 5, "grav" => 4, "mud" => 3, _ => 1 };
    }

    private static string NodeKey(P2 p) => $"{Math.Round(p.X * 20)}:{Math.Round(p.Z * 20)}";

    /// <summary>
    /// Real roads and trails: the ground is levelled along each road (bridges ramp straight across), DayZ road
    /// pieces follow the road line, and the ground texture shows the road surface under them.
    /// </summary>
    private static void Roads(World w, OsmData osm)
    {
        var o = w.Options;
        if (!o.Roads && !o.Trails) return;
        var ways = new List<RoadWay>();
        foreach (var l in osm.Lines)
        {
            if (!l.Tags.ContainsKey("highway") || l.Tag("area") == "yes") continue;
            if (l.Tag("tunnel") is "yes" or "building_passage" or "culvert" || l.Tag("highway") is "construction" or "proposed" or "platform" or "raceway" or "corridor" or "elevator" or "bus_stop") continue;
            if (int.TryParse(l.Tag("layer"), out var layer) && layer < 0) continue;
            var mid = l.Points[l.Points.Length / 2];
            var cov = w.OnMap(mid) ? w.CoverAt(mid.X, mid.Z) : Cover.Grass;
            bool town = cov is Cover.Residential or Cover.Commercial or Cover.Industrial;
            var fam = DayZModels.RoadFor(l.Tags, town);
            if (fam == null) continue;
            if (fam.Key == "path" ? !o.Trails : !o.Roads) continue;
            ways.Add(new RoadWay { Family = fam, Points = l.Points.ToList(), Bridge = l.Tag("bridge") is not ("" or "no") });
        }
        if (ways.Count == 0) return;

        var chains = JoinRoads(ways);
        // level the ground: minor roads first so main roads win where they meet
        var target = new float[w.Heights.Length];
        var weight = new float[w.Heights.Length];
        foreach (var r in chains.OrderBy(r => r.Rank))
        {
            var pts = Resample(r.Points, 4);
            if (pts.Count < 2) continue;
            var prof = Profile(w, pts, r);
            double half = r.Family.Width / 2 + 0.6, reach = half + (r.Family.Paved ? 5 : 3);
            if (r.Family.Key == "path") { half = 1.4; reach = 3.5; }
            w.HGrid.Stroke(pts, reach, (c, row, d, t) =>
            {
                int i = w.HGrid.Index(c, row);
                if (w.Sea[i]) return;
                float wt = d <= half ? 1f : (float)(1 - Smooth((d - half) / (reach - half)));
                if (r.Family.Key == "path") wt *= 0.6f; // trails only soften the ground
                if (wt >= weight[i])
                {
                    weight[i] = wt;
                    target[i] = (float)Interp(prof, t, 4);
                }
            });
        }
        for (int i = 0; i < w.Heights.Length; i++)
            if (weight[i] > 0)
            {
                w.Heights[i] = w.Heights[i] + (target[i] - w.Heights[i]) * weight[i];
                if (weight[i] >= 0.5f) w.Locked[i] = true;
            }
        // every height point of every ground triangle a road crosses stays as it is from now on: with points 7.5 to 10 m
        // apart on big maps, a building's levelling next to the road would otherwise tilt the road (its pieces float)
        foreach (var r in chains)
        {
            if (r.Family.Key == "path") continue;
            LockCellsAlong(w, Resample(r.Points, 2), r.Family.Width / 2 + 0.3);
        }

        // paint the road surfaces: trails, then dirt, then paved roads on top
        foreach (var r in chains.OrderBy(r => r.Rank))
        {
            byte det = r.Family.Key switch { "path" => Detail.Trail, "mud" => Detail.Dirt, "grav" => Detail.Gravel, _ => Detail.Asphalt };
            double half = r.Family.Key == "path" ? 1.1 : r.Family.Width / 2 + 0.3;
            w.SGrid.Stroke(r.Points, half, (c, row, _, _) =>
            {
                int i = w.SGrid.Index(c, row);
                if ((w.Cov[i] & 15) == Cover.Sea) return;
                if (det == Detail.Trail && (w.Cov[i] >> 4) is not (Detail.None or Detail.Riverbed)) return;
                w.SetDetail(i, det);
            });
            w.Add($"road km: {r.Family.Label}", Math.Round(GeoMath.PolylineLength(r.Points) / 1000, 2));
        }

        // DayZ road pieces
        var trims = Trims(chains);
        int pieces = 0;
        for (int k = 0; k < chains.Count; k++)
        {
            var r = chains[k];
            if (!r.Family.Objects) continue;
            var line = Trim(r.Points, trims[k].Start, trims[k].End);
            if (line.Count < 2) continue;
            pieces += PlacePieces(w, r, line);
        }
        w.Stats["road pieces"] = pieces;
    }

    private static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    private static double Interp(double[] prof, double t, double step)
    {
        double f = t / step; int k = Math.Clamp((int)f, 0, prof.Length - 2); f = Math.Clamp(f - k, 0, 1);
        return prof[k] * (1 - f) + prof[k + 1] * f;
    }

    /// <summary>The road's height along its length: the ground smoothed out, or a straight ramp for bridges.</summary>
    private static double[] Profile(World w, List<P2> pts, RoadWay r)
    {
        var raw = pts.Select(p => w.OnMap(p) ? w.H(p.X, p.Z) : w.H(Math.Clamp(p.X, 0, w.L.Size), Math.Clamp(p.Z, 0, w.L.Size))).ToArray();
        if (r.Bridge && raw.Length >= 2)
        {
            // bridges run straight from one end to the other (DayZ gets an embankment instead of a gap)
            double a = raw[0], b = raw[^1];
            return raw.Select((_, k) => Math.Max(0.8, a + (b - a) * k / (raw.Length - 1.0))).ToArray();
        }
        int win = r.Family.Key switch { "asf1" or "asf2" => 9, "asf3" or "city" => 6, "grav" or "mud" => 4, _ => 2 }; // samples each side (4 m apart)
        var o = new double[raw.Length];
        for (int k = 0; k < raw.Length; k++)
        {
            double s = 0, n = 0;
            for (int j = Math.Max(0, k - win); j <= Math.Min(raw.Length - 1, k + win); j++) { double wt = win + 1 - Math.Abs(j - k); s += raw[j] * wt; n += wt; }
            o[k] = Math.Max(0.7, s / n);
        }
        return o;
    }

    /// <summary>Joins road pieces that carry on through a node into longer roads, so the road pieces flow.</summary>
    private static List<RoadWay> JoinRoads(List<RoadWay> ways)
    {
        var ends = new Dictionary<string, List<(int Way, bool AtStart)>>();
        for (int i = 0; i < ways.Count; i++)
        {
            var pts = ways[i].Points;
            Add(NodeKey(pts[0]), (i, true)); Add(NodeKey(pts[^1]), (i, false));
        }
        void Add(string k, (int, bool) v) { if (!ends.TryGetValue(k, out var l)) ends[k] = l = new(); l.Add(v); }

        var next = new Dictionary<(int, bool), (int, bool)>();
        foreach (var (key, list) in ends)
        {
            var free = list.ToList();
            while (free.Count >= 2)
            {
                // best pair: same family, heading on in nearly the same direction
                double best = double.MaxValue; (int, int) pick = (-1, -1);
                for (int a = 0; a < free.Count; a++)
                    for (int b = a + 1; b < free.Count; b++)
                    {
                        var ra = ways[free[a].Way]; var rb = ways[free[b].Way];
                        if (ra.Family.Key != rb.Family.Key || free[a].Way == free[b].Way) continue;
                        var da = OutDir(ra.Points, free[a].AtStart); var db = OutDir(rb.Points, free[b].AtStart);
                        double cos = da.Dot(db); // -1 = straight on
                        if (cos > -0.55) continue;
                        if (cos < best) { best = cos; pick = (a, b); }
                    }
                if (pick.Item1 < 0) break;
                var ea = free[pick.Item1]; var eb = free[pick.Item2];
                next[ea] = eb; next[eb] = ea;
                free.RemoveAt(pick.Item2); free.RemoveAt(pick.Item1);
            }
        }
        var used = new bool[ways.Count];
        var chains = new List<RoadWay>();
        for (int i = 0; i < ways.Count; i++)
        {
            if (used[i]) continue;
            // start from way i and extend both ways
            var pts = ways[i].Points.ToList();
            used[i] = true;
            Extend(pts, i, false);
            pts.Reverse(); Extend(pts, i, true); pts.Reverse();
            chains.Add(new RoadWay { Family = ways[i].Family, Points = pts, Bridge = ways[i].Bridge });

            void Extend(List<P2> line, int way, bool atStart)
            {
                var end = (way, atStart);
                while (next.TryGetValue(end, out var other) && !used[other.Item1] && !ways[other.Item1].Bridge && !ways[i].Bridge)
                {
                    used[other.Item1] = true;
                    var add = ways[other.Item1].Points.ToList();
                    if (!other.Item2) add.Reverse(); // joined at its end: walk it backwards
                    line.AddRange(add.Skip(1));
                    end = (other.Item1, !other.Item2);
                }
            }
        }
        return chains;
    }

    private static P2 OutDir(List<P2> pts, bool atStart)
    {
        if (pts.Count < 2) return new P2(0, 1);
        return atStart ? (pts[Math.Min(2, pts.Count - 1)] - pts[0]).Normalized() : (pts[Math.Max(0, pts.Count - 3)] - pts[^1]).Normalized();
    }

    /// <summary>How far to shorten each road's ends where it meets a wider road, so pieces don't overlap.</summary>
    private static List<(double Start, double End)> Trims(List<RoadWay> chains)
    {
        var at = new Dictionary<string, List<(int Chain, bool End)>>();
        for (int i = 0; i < chains.Count; i++)
        {
            var pts = chains[i].Points;
            for (int k = 0; k < pts.Count; k++)
            {
                var key = NodeKey(pts[k]);
                if (!at.TryGetValue(key, out var l)) at[key] = l = new();
                l.Add((i, k == 0 || k == pts.Count - 1));
            }
        }
        var o = new List<(double, double)>();
        for (int i = 0; i < chains.Count; i++)
        {
            var pts = chains[i].Points;
            double T(P2 p)
            {
                var others = at[NodeKey(p)].Where(e => e.Chain != i && chains[e.Chain].Family.Objects).ToList();
                if (others.Count == 0) return 0;
                double wmax = others.Max(e => chains[e.Chain].Family.Width);
                bool otherPassesThrough = others.Any(e => !e.End);
                if (!otherPassesThrough && others.All(e => chains[e.Chain].Rank < chains[i].Rank)) return 0; // this is the main road
                return wmax / 2 + 0.25;
            }
            o.Add(chains[i].Family.Objects ? (T(pts[0]), T(pts[^1])) : (0, 0));
        }
        return o;
    }

    private static List<P2> Trim(List<P2> pts, double start, double end)
    {
        double len = GeoMath.PolylineLength(pts);
        if (len - start - end < 3) return new List<P2>();
        var o = new List<P2>();
        double acc = 0;
        o.Add(PointAt(pts, start).P);
        for (int i = 1; i < pts.Count - 1; i++)
        {
            acc += (pts[i] - pts[i - 1]).Length;
            if (acc > start && acc < len - end) o.Add(pts[i]);
        }
        o.Add(PointAt(pts, len - end).P);
        return o;
    }

    /// <summary>Locks the four height points of every ground cell that a band of half-width half along the line touches.</summary>
    internal static void LockCellsAlong(World w, IReadOnlyList<P2> line, double half)
    {
        var g = w.HGrid; double cell = g.Cell;
        double reach = half + cell * 0.7072; // a cell touches the band when its centre is this close to the line
        for (int s = 0; s + 1 < line.Count; s++)
        {
            var a = line[s]; var b = line[s + 1]; var ab = b - a; double len2 = ab.Dot(ab);
            if (len2 < 1e-9) continue;
            int i0 = Math.Max(0, (int)Math.Floor((Math.Min(a.X, b.X) - reach) / cell)), i1 = Math.Min(g.N - 2, (int)Math.Floor((Math.Max(a.X, b.X) + reach) / cell));
            int j0 = Math.Max(0, (int)Math.Floor((Math.Min(a.Z, b.Z) - reach) / cell)), j1 = Math.Min(g.N - 2, (int)Math.Floor((Math.Max(a.Z, b.Z) + reach) / cell));
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var p = new P2((i + 0.5) * cell, (j + 0.5) * cell);
                    double t = Math.Clamp((p - a).Dot(ab) / len2, 0, 1);
                    if ((p - (a + ab * t)).Length > reach) continue;
                    w.Locked[g.Index(i, j)] = w.Locked[g.Index(i + 1, j)] = w.Locked[g.Index(i, j + 1)] = w.Locked[g.Index(i + 1, j + 1)] = true;
                }
        }
    }

    /// <summary>Lays 25 m, 12.5 m and 6.25 m straight road pieces along a line, shorter ones where it bends.</summary>
    private static int PlacePieces(World w, RoadWay r, List<P2> line)
    {
        double len = GeoMath.PolylineLength(line);
        int n = 0; double s = 0;
        var lengths = new[] { (25.0, "25"), (12.5, "12"), (6.25, "6") };
        while (len - s > 1.0)
        {
            double rem = len - s;
            (double L, string Name) pick = lengths[^1];
            foreach (var cand in lengths)
            {
                if (cand.Item1 > rem + 0.5) continue;
                var a = PointAt(line, s).P; var b = PointAt(line, s + cand.Item1).P; var m = PointAt(line, s + cand.Item1 / 2).P;
                if (GeoMath.SegDist(m, a, b) <= (cand.Item1 >= 25 ? 0.45 : 0.7)) { pick = cand; break; }
            }
            double start = s;
            if (pick.L > rem) start = Math.Max(0, len - pick.L); // the last bit: overlap backwards rather than stick out
            var p0 = PointAt(line, start).P; var p1 = PointAt(line, start + pick.L).P;
            var ctr = (p0 + p1) * 0.5; var dir = (p1 - p0);
            if (dir.Length < 0.5) break;
            if (w.OnMap(ctr, 3))
            {
                var model = r.Family.Piece(pick.Name);
                // tilted along the road so both ends lie on the ground (a level 25 m piece floats on a slope)
                double h0 = w.H(Math.Clamp(p0.X, 0, w.L.Size), Math.Clamp(p0.Z, 0, w.L.Size)), h1 = w.H(Math.Clamp(p1.X, 0, w.L.Size), Math.Clamp(p1.Z, 0, w.L.Size));
                double hc = w.H(ctr.X, ctr.Z);
                w.Objects.Add(WrpObject.Tilted(model, ctr.X, Math.Min(hc, (h0 + h1) / 2) , ctr.Z, (dir.X, h1 - h0, dir.Z), (0, 1, 0)));
                n++;
                if (r.Family.Paved && n % 6 == 0) w.RoadSpots.Add((ctr, dir.Heading, r.Family.Key));
            }
            s = start + pick.L;
        }
        return n;
    }
}
