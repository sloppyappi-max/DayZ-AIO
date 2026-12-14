namespace DayZAIO.Core.RealMap;

public static partial class WorldGen
{
    // ------------------------------------------------------------------ street things
    /// <summary>The middle lines of the roads, by area, for finding the road next to a place.</summary>
    private sealed class RoadIndex
    {
        private const double S = 40;
        private readonly Dictionary<(int, int), List<(P2 A, P2 B, double Half, bool Paved, string Highway)>> _cells = new();

        public RoadIndex(World w, OsmData osm)
        {
            foreach (var l in osm.Lines)
            {
                if (l.Points.Length < 2 || l.Tag("tunnel") is "yes") continue;
                var mid = l.Points[l.Points.Length / 2];
                bool town = w.CoverAt(mid.X, mid.Z) is Cover.Residential or Cover.Commercial or Cover.Industrial;
                var fam = DayZModels.RoadFor(l.Tags, town);
                if (fam == null || fam.Key == "path") continue;
                for (int i = 0; i + 1 < l.Points.Length; i++)
                {
                    P2 a = l.Points[i], b = l.Points[i + 1];
                    int x0 = (int)Math.Floor(Math.Min(a.X, b.X) / S), x1 = (int)Math.Floor(Math.Max(a.X, b.X) / S);
                    int z0 = (int)Math.Floor(Math.Min(a.Z, b.Z) / S), z1 = (int)Math.Floor(Math.Max(a.Z, b.Z) / S);
                    if ((x1 - x0 + 1) * (z1 - z0 + 1) > 400) continue; // a broken, very long piece
                    for (int x = x0; x <= x1; x++)
                        for (int z = z0; z <= z1; z++)
                        {
                            if (!_cells.TryGetValue((x, z), out var c)) _cells[(x, z)] = c = new();
                            c.Add((a, b, fam.Width / 2, fam.Paved, l.Tag("highway")));
                        }
                }
            }
        }

        /// <summary>The nearest road within r: the nearest point on its middle line, its direction and half its width.</summary>
        public (P2 At, P2 Dir, double Half, bool Paved, string Highway)? Nearest(P2 p, double r)
        {
            (P2, P2, double, bool, string)? best = null; double bd = r;
            int x0 = (int)Math.Floor((p.X - r) / S), x1 = (int)Math.Floor((p.X + r) / S), z0 = (int)Math.Floor((p.Z - r) / S), z1 = (int)Math.Floor((p.Z + r) / S);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (_cells.TryGetValue((x, z), out var l))
                        foreach (var s in l)
                        {
                            var ab = s.B - s.A; double len2 = ab.Dot(ab);
                            if (len2 < 1e-6) continue;
                            double t = Math.Clamp((p - s.A).Dot(ab) / len2, 0, 1);
                            var q = s.A + ab * t;
                            double d = (p - q).Length;
                            if (d < bd) { bd = d; best = (q, ab.Normalized(), s.Half, s.Paved, s.Highway); }
                        }
            return best;
        }
    }

    /// <summary>
    /// A small thing (a lamp, bench, bus stop, toy, pump, bin) on the ground at c: clear of buildings, roads, water and
    /// the other things, standing on the lowest corner of the ground under it, so it never floats. Returns whether it was placed.
    /// </summary>
    private static bool PlaceSmall(World w, Footprints taken, ModelInfo m, P2 c, double heading, double pad = 0.3)
    {
        double sx = m.SizeX + pad, sz = m.SizeZ + pad;
        if (!w.OnMap(c, Math.Max(sx, sz) + 2) || taken.Hits(c, heading, sx, sz) || OnRoadOrWater(w, c, heading, m.SizeX, m.SizeZ)) return false;
        var (u, v) = Footprints.Axes(heading);
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (var (a, b) in new[] { (-0.5, -0.5), (0.5, -0.5), (-0.5, 0.5), (0.5, 0.5), (0.0, 0.0) })
        {
            var q = c + u * (a * m.SizeX) + v * (b * m.SizeZ);
            double g = w.H(q.X, q.Z);
            lo = Math.Min(lo, g); hi = Math.Max(hi, g);
        }
        double y = lo;
        // a sloping spot would bury one side deeper than the thing goes into the ground: the ground under it is
        // levelled like a building's (a pole only needs its foot on the ground)
        if (hi - lo > 0.35 + m.Foundation && !(m.Kind is "pole" or "lamp" && hi - lo < 1.2))
        {
            if (Pad(w, m, c, heading) is double floor) y = floor;
            // next to a sloping road the ground can't be levelled: a shelter or pump stands on its low side, its
            // concrete base in the ground on the high side (up to 0.6 m, like on Bohemia's maps)
            else if (!(m.Kind is "busstop" or "fuelpump" or "bin" && hi - lo <= 0.6 + m.Foundation)) return false;
        }
        w.Objects.Add(WrpObject.Upright(m.Path, c.X, y + m.CenterY, c.Z, heading));
        taken.Add(c, heading, m.SizeX, m.SizeZ);
        // the ground under it stays as it is now (a pad made later nearby can't lift it off)
        foreach (var i in PointsUnder(w, c, heading, m.SizeX, m.SizeZ)) w.Locked[i] = true;
        return true;
    }

    private static ModelInfo? PickProp(string kind, double r) { var l = DayZModels.PropsOf(kind); return l.Count == 0 ? null : l[Math.Min(l.Count - 1, (int)(r * l.Count))]; }

    private static readonly HashSet<string> LampStreets = new() { "residential", "living_street", "unclassified", "tertiary", "secondary", "primary", "trunk", "pedestrian" };

    /// <summary>
    /// Street things: the bus stops, benches, playgrounds, fuel pumps, street lamps and bins OpenStreetMap has, then
    /// street lamps along the streets of towns where it has none, about every 35 m, on alternate sides. Bus stops and
    /// benches face the road next to them; lamps stand at the road's edge.
    /// </summary>
    private static void StreetDetails(World w, OsmData osm, Footprints taken, bool lampsAlongStreets)
    {
        var roads = new RoadIndex(w, osm);
        int seed = w.Options.Seed, n = 0, lamps = 0;
        double R(long id, int k) => Noise.Rand((int)(id & 0x7FFFFFFF), k, seed + 77);
        var concLamp = DayZModels.Find(@"dz\structures\industrial\power\power_pole_conc4_lamp.p3d")!;
        var woodLamp = DayZModels.Find(@"dz\structures\industrial\power\power_pole_wood1_lamp.p3d")!;
        if (lampsAlongStreets) goto Lamps;

        // beside the road: the thing's front faces the road, at the road's edge plus a gap
        bool Beside(ModelInfo m, P2 p, double gap, double turn = 0)
        {
            if (roads.Nearest(p, 30) is not { } hit) return PlaceSmall(w, taken, m, p, R((long)(p.X * 13 + p.Z), 1) * 360);
            var (at, dir, half, _, _) = hit;
            var off = p - at;
            var side = new P2(-dir.Z, dir.X);
            double s = off.Dot(side) >= 0 ? 1 : -1;
            // where it is, else a little along the road (a DayZ house can be bigger than the real one next to it)
            foreach (var along in new[] { 0.0, 3, -3, 6, -6, 10, -10 })
                for (double extra = 0; extra <= 2; extra += 1)
                {
                    var c = at + dir * along + side * (s * (half + gap + extra + m.Short / 2));
                    if (PlaceSmall(w, taken, m, c, (side * -s).Heading + turn)) return true;
                }
            return false;
        }

        foreach (var pt in osm.Points)
        {
            var hw = pt.Tag("highway"); var am = pt.Tag("amenity"); var le = pt.Tag("leisure");
            if (!w.OnMap(pt.Pos, 4)) continue;
            if (hw == "bus_stop" || pt.Tag("public_transport") == "platform" && pt.Tag("bus") == "yes")
            {
                if (PickProp("busstop", R(pt.Id, 2)) is { } m && Beside(m, pt.Pos, 1.0)) { n++; w.Add("street things: bus stops");
                    if (PickProp("bin", R(pt.Id, 3)) is { } bin && Beside(bin, pt.Pos + new P2(3, 0), 0.6)) n++; }
            }
            else if (am == "bench")
            {
                if (PickProp("bench", R(pt.Id, 2)) is { } m && (roads.Nearest(pt.Pos, 12) != null ? Beside(m, pt.Pos, 1.5) : PlaceSmall(w, taken, m, pt.Pos, R(pt.Id, 4) * 360))) { n++; w.Add("street things: benches"); }
            }
            else if (am is "waste_basket" or "waste_disposal" or "recycling")
            {
                if (PickProp("bin", R(pt.Id, 2)) is { } m && PlaceSmall(w, taken, m, pt.Pos, R(pt.Id, 4) * 360)) n++;
            }
            else if (hw == "street_lamp")
            {
                var m = PickProp("lamp", R(pt.Id, 2)) ?? (roads.Nearest(pt.Pos, 20) is { Paved: false } ? woodLamp : concLamp);
                if (roads.Nearest(pt.Pos, 20) != null ? Beside(m, pt.Pos, 0.8, LampTurn(m)) : PlaceSmall(w, taken, m, pt.Pos, 0)) { n++; w.Add("street lamps"); }
            }
            else if (le == "playground") n += Playground(w, taken, new[] { pt.Pos }, null, pt.Id, seed);
            else if (am == "fuel") n += FuelPumps(w, taken, roads, pt.Pos, pt.Id, seed);
        }
        foreach (var a in osm.Areas)
        {
            if (a.Outer.Count == 0) continue;
            var ring = a.Outer.OrderByDescending(r => Math.Abs(GeoMath.SignedArea(r))).First();
            if (ring.Length < 3) continue;
            var c = GeoMath.Centroid(ring);
            if (!w.OnMap(c, 10)) continue;
            if (a.Tag("leisure") == "playground") n += Playground(w, taken, ring, ring, a.Id, seed);
            else if (a.Tag("amenity") == "fuel") n += FuelPumps(w, taken, roads, c, a.Id, seed);
        }

        if (n > 0) w.Stats["street things"] = n;
        if (DayZModels.PropsOf("busstop").Count == 0 && osm.Points.Any(p => p.Tag("highway") == "bus_stop"))
            w.Notes.Add("Bus stops, benches, playground toys and fuel pumps come from the building scan: scan buildings, then make the map again to get them.");
        return;

        // lamps along town streets where OpenStreetMap has none drawn (after the houses filled in, so they stand in front of them)
        Lamps:
        var drawn = osm.Points.Where(p => p.Tag("highway") == "street_lamp").Select(p => p.Pos).ToList();
        var near = new HashSet<(int, int)>(drawn.Select(p => ((int)Math.Floor(p.X / 60), (int)Math.Floor(p.Z / 60))));
        foreach (var l in osm.Lines)
        {
            if (lamps > 60_000) break;
            if (!LampStreets.Contains(l.Tag("highway")) || l.Tag("tunnel") is "yes" || l.Tag("bridge") is not ("" or "no")) continue;
            var pts = Resample(l.Points, 35);
            for (int i = 1; i + 1 < pts.Count; i++)
            {
                var p = pts[i];
                if (w.CoverAt(p.X, p.Z) is not (Cover.Residential or Cover.Commercial or Cover.Industrial)) continue;
                if (near.Contains(((int)Math.Floor(p.X / 60), (int)Math.Floor(p.Z / 60)))) continue;
                var dir = (pts[i + 1] - pts[i - 1]).Normalized();
                var fam = DayZModels.RoadFor(l.Tags, true);
                if (fam == null) continue;
                var side = new P2(-dir.Z, dir.X) * ((i & 1) == 0 ? 1 : -1);
                var m = PickProp("lamp", R(l.Id, i)) ?? (fam.Paved ? concLamp : woodLamp);
                for (double extra = 0; extra <= 1.6; extra += 0.8)
                {
                    var c = p + side * (fam.Width / 2 + 0.9 + extra + m.Short / 2);
                    if (PlaceSmall(w, taken, m, c, (side * -1).Heading + LampTurn(m), 0.1)) { lamps++; n++; break; }
                }
            }
        }
        if (lamps > 0) w.Stats["street lamps"] = lamps + w.Stats.GetValueOrDefault("street lamps");
        if (n > 0) w.Stats["street things"] = n + w.Stats.GetValueOrDefault("street things");
    }

    /// <summary>
    /// How much to turn a lamp from "front to the road" so its arm reaches over the road: the app's concrete lamp has
    /// its arm along its width (X), the wooden one along its depth (Z).
    /// </summary>
    private static double LampTurn(ModelInfo m) => m.SizeX > m.SizeZ * 1.5 ? 90 : 0;

    /// <summary>Two to four playground toys in a playground (its outline, or around its point), 4 m apart at least.</summary>
    private static int Playground(World w, Footprints taken, IReadOnlyList<P2> where, P2[]? ring, long id, int seed)
    {
        var toys = DayZModels.PropsOf("playground");
        if (toys.Count == 0) return 0;
        var c = ring != null ? GeoMath.Centroid(ring) : where[0];
        double size = ring != null ? Math.Sqrt(Math.Abs(GeoMath.SignedArea(ring))) : 16;
        int want = Math.Clamp((int)(size / 8), 2, 4), n = 0;
        for (int k = 0; k < 20 && n < want; k++)
        {
            double r1 = Noise.Rand((int)(id & 0x7FFFFFFF), k, seed + 81), r2 = Noise.Rand((int)(id & 0x7FFFFFFF), k, seed + 82);
            var p = c + new P2((r1 - 0.5) * size * 0.7, (r2 - 0.5) * size * 0.7);
            if (ring != null && !GeoMath.InRing(ring, p)) continue;
            var m = toys[(int)(Noise.Rand((int)(id & 0x7FFFFFFF), k, seed + 83) * toys.Count) % toys.Count];
            if (PlaceSmall(w, taken, m, p, r1 * 360, 2.5)) { n++; w.Add("street things: playground toys"); }
        }
        return n;
    }

    /// <summary>Two fuel pumps side by side at a filling station, along the road next to it.</summary>
    private static int FuelPumps(World w, Footprints taken, RoadIndex roads, P2 c, long id, int seed)
    {
        var pumps = DayZModels.PropsOf("fuelpump");
        if (pumps.Count == 0) return 0;
        var m = pumps[(int)(Noise.Rand((int)(id & 0x7FFFFFFF), 1, seed + 85) * pumps.Count) % pumps.Count];
        var dir = roads.Nearest(c, 40) is { } r ? r.Dir : new P2(0, 1);
        int n = 0;
        foreach (var k in new[] { -3.0, 3.0 })
            if (PlaceSmall(w, taken, m, c + dir * k, dir.Heading, 0.5)) n++;
        if (n > 0) w.Add("street things: fuel pumps", n);
        return n;
    }
    // ------------------------------------------------------------------ town ground
    private static readonly HashSet<string> SidewalkStreets = new() { "residential", "living_street", "tertiary", "secondary", "primary", "unclassified", "trunk" };

    /// <summary>
    /// The ground of towns, like a real one seen from above: a pavement along town streets, concrete around shops,
    /// offices, factories and blocks of flats (their forecourts and yards), and a driveway from each house to its
    /// street, dirt in villages and concrete in towns. Car parks and squares are already concrete. Never over a road,
    /// water or another building.
    /// </summary>
    private static void TownGround(World w, OsmData osm)
    {
        var g = w.SGrid;
        bool Free(int i) => (w.Cov[i] >> 4) is Detail.None or Detail.Trail && (w.Cov[i] & 15) is not (Cover.Water or Cover.Sea);
        static bool Town(byte c) => c is Cover.Residential or Cover.Commercial or Cover.Industrial;
        int walk = 0, yards = 0, drives = 0;
        // pavements, where the ground texture is fine enough to show them (2 m or less a pixel)
        if (w.L.SatRes <= 2)
            foreach (var l in osm.Lines)
            {
                if (!SidewalkStreets.Contains(l.Tag("highway")) || l.Tag("tunnel") is "yes" || l.Tag("bridge") is not ("" or "no") || l.Points.Length < 2) continue;
                var fam = DayZModels.RoadFor(l.Tags, true);
                if (fam is not { Paved: true }) continue;
                double half = fam.Width / 2, reach = half + Math.Max(1.6, w.L.SatRes);
                bool any = false;
                g.Stroke(l.Points, reach, (c, r, d, _) =>
                {
                    if (d < half) return;
                    int i = g.Index(c, r);
                    if (!Free(i) || !Town((byte)(w.Cov[i] & 15))) return;
                    w.SetDetail(i, Detail.Paved); any = true;
                });
                if (any) walk++;
            }
        var roads = new RoadIndex(w, osm);
        foreach (var b in w.Buildings)
        {
            byte cov = w.CoverAt(b.Pos.X, b.Pos.Z);
            var (u, v) = Footprints.Axes(b.Heading);
            // a concrete edge around town buildings (their forecourt to the street comes below)
            bool townBuilding = b.Model.Kind is "shop" or "office" or "industrial" or "apartment" or "school" or "hospital" or "civic"
                && cov is Cover.Commercial or Cover.Industrial or Cover.Residential && b.Model.Area >= 80; // not round a small shed
            if (townBuilding)
            {
                double ring = b.Model.Kind is "industrial" ? 4 : 2.5;
                double hu = b.Model.SizeX / 2 + ring, hv = b.Model.SizeZ / 2 + ring, rad = Math.Sqrt(hu * hu + hv * hv);
                int c0 = Math.Max(0, g.Col(b.Pos.X - rad)), c1 = Math.Min(g.N - 1, g.Col(b.Pos.X + rad));
                int ra = g.Row(b.Pos.Z - rad), rb = g.Row(b.Pos.Z + rad);
                for (int r = Math.Max(0, Math.Min(ra, rb)); r <= Math.Min(g.N - 1, Math.Max(ra, rb)); r++)
                    for (int c = c0; c <= c1; c++)
                    {
                        var d = new P2(g.X(c), g.Z(r)) - b.Pos;
                        // rounded corners, and a little ragged at the edge like real ground
                        double ou = Math.Max(0, Math.Abs(d.Dot(u)) - b.Model.SizeX / 2), ov = Math.Max(0, Math.Abs(d.Dot(v)) - b.Model.SizeZ / 2);
                        if (Math.Sqrt(ou * ou + ov * ov) > ring * (0.8 + 0.4 * Noise.Value(g.X(c) / 5, g.Z(r) / 5, 23))) continue;
                        int i = g.Index(c, r);
                        if (Free(i)) w.SetDetail(i, Detail.Paved);
                    }
            }
            // a driveway from a house, garage or farm to the street next to it; a town building's forecourt: concrete
            // from its front to the street, most of its width
            if ((townBuilding || b.Model.Kind is "house" or "garage" or "farm" && cov is Cover.Residential or Cover.Farmyard or Cover.Commercial)
                && roads.Nearest(b.Pos, townBuilding ? 45 : 35) is { } road)
            {
                var to = road.At;
                var dirTo = (to - b.Pos).Normalized();
                // from the side of the building that faces the road
                double reachU = Math.Abs(dirTo.Dot(u)) > 1e-6 ? b.Model.SizeX / 2 / Math.Abs(dirTo.Dot(u)) : double.MaxValue;
                double reachV = Math.Abs(dirTo.Dot(v)) > 1e-6 ? b.Model.SizeZ / 2 / Math.Abs(dirTo.Dot(v)) : double.MaxValue;
                var from = b.Pos + dirTo * Math.Min(reachU, reachV);
                double len = (to - from).Length;
                if (len < 1 || len > (townBuilding ? 40 : 30)) continue;
                byte det = townBuilding || cov == Cover.Commercial || road.Highway is "primary" or "secondary" ? Detail.Paved : Detail.Dirt;
                double face = Math.Abs(dirTo.Dot(u)) > Math.Abs(dirTo.Dot(v)) ? b.Model.SizeZ : b.Model.SizeX;
                double half = townBuilding ? Math.Clamp(face * 0.35, 3, 12) : Math.Max(1.4, w.L.SatRes * 0.6);
                // not across another building
                bool blocked = false;
                var across = new P2(-dirTo.Z, dirTo.X);
                for (double t = 1.5; t < len - road.Half && !blocked; t += 1)
                    for (double k = -half; k <= half && !blocked; k += Math.Max(1, half / 2))
                    {
                        var q = from + dirTo * t + across * k;
                        int i = w.SIndex(q.X, q.Z);
                        if (i < 0 || (w.Cov[i] >> 4) == Detail.Building || (w.Cov[i] & 15) is Cover.Water or Cover.Sea) blocked = true;
                    }
                if (blocked) continue;
                g.Stroke(new[] { from, to }, half, (c, r, _, _) => { int i = g.Index(c, r); if (Free(i)) w.SetDetail(i, det); });
                if (townBuilding) yards++; else drives++;
            }
        }
        if (walk > 0) w.Stats["streets with pavements"] = walk;
        if (yards > 0) w.Stats["concrete forecourts"] = yards;
        if (drives > 0) w.Stats["driveways"] = drives;
    }

    // ------------------------------------------------------------------ wrecks
    /// <summary>
    /// Abandoned cars, vans and trucks, like on Bohemia's maps: now and then at the edge of a road (more on the main
    /// roads), turned a little, and a few in car parks. Each lies on the ground, tilted with the slope under it, clear
    /// of buildings, water and everything else placed. They get the loot spots DayZ has for them.
    /// </summary>
    private static void Wrecks(World w, OsmData osm, Footprints taken)
    {
        var wrecks = DayZModels.Wrecks().Where(m => SetAllowed(w.Options, m.Path)).ToList();
        if (wrecks.Count == 0) return;
        int seed = w.Options.Seed, n = 0;
        const int Max = 3000;
        bool Put(ModelInfo m, P2 c, double heading)
        {
            if (m.SizeX > m.SizeZ) heading -= 90; // its long side along the road
            if (n >= Max || !w.OnMap(c, 10) || taken.Hits(c, heading, m.SizeX + 0.6, m.SizeZ + 0.6)) return false;
            var (u, v) = Footprints.Axes(heading);
            foreach (var (a, b) in new[] { (-0.5, -0.5), (0.5, -0.5), (-0.5, 0.5), (0.5, 0.5), (0.0, 0.0) })
            {
                var q = c + u * (a * m.SizeX) + v * (b * m.SizeZ);
                int i = w.SIndex(q.X, q.Z);
                if (i < 0 || (w.Cov[i] & 15) is Cover.Water or Cover.Sea || (w.Cov[i] >> 4) is Detail.Building or Detail.Riverbed) return false;
            }
            // lying on the ground: tilted like the ground under it (its length and its width)
            double hf = w.H(c.X + v.X * m.SizeZ / 2, c.Z + v.Z * m.SizeZ / 2), hb = w.H(c.X - v.X * m.SizeZ / 2, c.Z - v.Z * m.SizeZ / 2);
            double hr = w.H(c.X + u.X * m.SizeX / 2, c.Z + u.Z * m.SizeX / 2), hl = w.H(c.X - u.X * m.SizeX / 2, c.Z - u.Z * m.SizeX / 2);
            double kz = (hf - hb) / m.SizeZ, kx = (hr - hl) / m.SizeX;
            if (Math.Abs(kz) > 0.3 || Math.Abs(kx) > 0.3) return false;
            double y = Math.Min(w.H(c.X, c.Z), (hf + hb + hr + hl) / 4) + m.CenterY;
            var dir = (v.X, kz, v.Z);
            var up = (-kx * u.X - kz * v.X, 1.0, -kx * u.Z - kz * v.Z);
            var obj = WrpObject.Tilted(m.Path, c.X, y, c.Z, dir, up);
            w.Objects.Add(obj);
            w.LootExtras.Add(new PlacedBuilding(m, c, heading, "wreck", y - m.CenterY, obj));
            taken.Add(c, heading, m.SizeX, m.SizeZ);
            n++;
            return true;
        }
        ModelInfo Pick(double r) => wrecks[Math.Min(wrecks.Count - 1, (int)(r * wrecks.Count))];
        // along the roads, at the edge: on Chernarus about two or three a km on the main roads, fewer on lanes and tracks
        foreach (var l in osm.Lines)
        {
            if (l.Tag("tunnel") is "yes" || l.Tag("bridge") is not ("" or "no") || l.Points.Length < 2) continue;
            var fam = DayZModels.RoadFor(l.Tags, w.CoverAt(l.Points[0].X, l.Points[0].Z) is Cover.Residential or Cover.Commercial);
            if (fam == null || fam.Key is "path" or "mud") continue;
            double perKm = l.Tag("highway") switch
            {
                "motorway" or "trunk" or "primary" => 2.5,
                "secondary" or "tertiary" => 1.8,
                "residential" or "unclassified" or "living_street" or "service" => 1.2,
                _ => 0.4,
            };
            var pts = Resample(l.Points, 40);
            for (int i = 1; i + 1 < pts.Count; i++)
            {
                int id = (int)(l.Id & 0x7FFFFFFF);
                double r1 = Noise.Rand(id, i, seed + 61), r2 = Noise.Rand(id, i, seed + 62), r3 = Noise.Rand(id, i, seed + 63);
                if (r1 > perKm * 40 / 1000) continue;
                var dir = (pts[i + 1] - pts[i - 1]).Normalized();
                var side = new P2(-dir.Z, dir.X) * (r2 < 0.5 ? 1 : -1);
                var m = Pick(r3);
                // half on the road's edge, half off it, turned up to 20 degrees, either way
                var c = pts[i] + side * (fam.Width / 2 - 0.2 + m.Short * 0.3);
                double heading = dir.Heading + (r2 < 0.5 ? 0 : 180) + (r3 - 0.5) * 40;
                // a lamp, a fence or a house in the way: a little further along
                foreach (double slide in new[] { 0.0, 6, -6, 12, -12 })
                    if (Put(m, c + dir * slide, heading)) { w.Add("car wrecks: on roads"); break; }
            }
        }
        // car parks: about one for every 400 m², parked in rows
        foreach (var a in osm.Areas)
        {
            if (a.Tag("amenity") != "parking" || a.Outer.Count == 0) continue;
            var ring = a.Outer.OrderByDescending(r => Math.Abs(GeoMath.SignedArea(r))).First();
            if (ring.Length < 3) continue;
            var rect = GeoMath.MinRect(ring);
            double area = Math.Abs(GeoMath.SignedArea(ring));
            int want = Math.Min(12, (int)(area / 400 * Noise.Rand((int)(a.Id & 0x7FFFFFFF), 1, seed + 64) + 0.5));
            for (int k = 0, put = 0; k < want * 4 && put < want; k++)
            {
                int id = (int)(a.Id & 0x7FFFFFFF);
                double r1 = Noise.Rand(id, k, seed + 65), r2 = Noise.Rand(id, k, seed + 66);
                var (u, v) = Footprints.Axes(rect.Heading);
                var c = rect.Center + v * ((r1 - 0.5) * rect.Length * 0.8) + u * ((r2 - 0.5) * rect.Width * 0.8);
                if (!GeoMath.InRing(ring, c)) continue;
                // across the car park's long side, like parked cars, nose in or out
                if (Put(Pick(r1), c, rect.Heading + 90 + (r2 < 0.5 ? 0 : 180) + (r1 - 0.5) * 10)) { put++; w.Add("car wrecks: in car parks"); }
            }
        }
        if (n > 0) w.Stats["car wrecks"] = n;
    }
}
