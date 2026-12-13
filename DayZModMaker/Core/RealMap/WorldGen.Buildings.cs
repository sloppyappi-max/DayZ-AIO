namespace DayZModMaker.Core.RealMap;

public static partial class WorldGen
{
    private static readonly Dictionary<string, string[]> KindsFor = new()
    {
        ["house"] = new[] { "house" },
        ["apartment"] = new[] { "apartment", "office", "house" },
        ["shop"] = new[] { "shop", "office", "apartment", "house" },
        ["office"] = new[] { "office", "apartment", "shop", "house" },
        ["school"] = new[] { "school", "office", "apartment", "military" },
        ["hospital"] = new[] { "hospital", "office", "apartment" },
        ["civic"] = new[] { "civic", "office", "house" },
        ["church"] = new[] { "church", "ruin" },
        ["industrial"] = new[] { "industrial", "farm", "garage", "hangar", "military" },
        ["farm"] = new[] { "farm", "industrial", "shed", "house" },
        ["garage"] = new[] { "garage", "shed", "industrial" },
        ["shed"] = new[] { "shed", "garage", "prop" },
        ["military"] = new[] { "military", "tower", "hangar", "industrial" },
        ["hangar"] = new[] { "hangar", "industrial", "farm" },
        ["ruin"] = new[] { "ruin", "house" },
        ["tower"] = new[] { "tower", "lighthouse" },
        ["lighthouse"] = new[] { "lighthouse", "tower" },
    };

    /// <summary>What kind of DayZ building suits a real building, from its tags, size and the land around it.</summary>
    internal static string WantOf(IReadOnlyDictionary<string, string> t, byte cover, double area, int levels)
    {
        string T(string k) => t.TryGetValue(k, out var v) ? v : "";
        var b = T("building"); var am = T("amenity");
        if (b == "lighthouse" || T("man_made") == "lighthouse") return "lighthouse";
        if (am == "place_of_worship" || b is "church" or "chapel" or "cathedral" or "mosque" or "temple" or "synagogue" or "shrine" or "monastery" or "religious") return "church";
        if (b is "school" or "kindergarten" or "university" or "college" || am is "school" or "kindergarten" or "college" or "university") return "school";
        if (b is "hospital" or "clinic" || am is "hospital" or "clinic" or "doctors") return "hospital";
        if (am is "police" or "fire_station" or "townhall" or "courthouse" or "post_office" || b is "fire_station" or "public" or "civic" or "government" or "townhall") return "civic";
        if (b is "ruins" || T("ruins") == "yes" || T("abandoned") == "yes") return "ruin";
        if (b is "hangar" || T("aeroway") == "hangar") return "hangar";
        if (b is "bunker" or "military" or "barracks" || cover == Cover.Military) return "military";
        if (b is "tower" || T("man_made") is "tower" or "water_tower") return "tower";
        if (b is "garage" or "garages" or "carport") return "garage";
        if (b is "barn" or "farm_auxiliary" or "cowshed" or "stable" or "sty" or "greenhouse" or "silo" or "hayloft" or "livestock") return "farm";
        if (b is "industrial" or "warehouse" or "factory" or "manufacture" or "service" or "storage_tank" or "digester" or "transformer_tower" or "train_station" or "transportation") return "industrial";
        if (b is "apartments" or "dormitory" or "hotel") return "apartment";
        if (b is "commercial" or "retail" or "supermarket" or "kiosk" or "shop" || T("shop").Length > 0) return area > 900 ? "industrial" : "shop";
        if (b is "office" || T("office").Length > 0) return "office";
        if (b is "shed" or "hut" or "cabin" or "allotment_house" or "outbuilding") return area < 45 ? "shed" : "house";
        if (b is "house" or "detached" or "semidetached_house" or "terrace" or "residential" or "farm" or "bungalow" or "static_caravan" or "villa")
            return (levels >= 3 || b == "residential") && area > 320 ? "apartment" : "house";
        return cover switch
        {
            Cover.Industrial => area < 60 ? "garage" : "industrial",
            Cover.Commercial => area < 700 ? "shop" : "industrial",
            Cover.Farmyard => area < 35 ? "shed" : area < 160 ? "house" : "farm",
            Cover.Residential => area < 32 ? "shed" : (area > 420 || levels >= 3) ? "apartment" : "house",
            _ => area < 32 ? "shed" : area > 650 ? "farm" : "house",
        };
    }

    /// <summary>DayZ buildings that could stand in for a real one, best first.</summary>
    internal static List<(ModelInfo M, double Cost)> Match(List<ModelInfo> models, string want, double length, double width, int levels)
    {
        var kinds = KindsFor.TryGetValue(want, out var k) ? k : KindsFor["house"];
        var o = new List<(ModelInfo, double)>();
        foreach (var m in models)
        {
            int ki = Array.IndexOf(kinds, m.Kind);
            if (ki < 0) continue;
            double cost = Math.Abs(Math.Log(length / m.Long)) + 0.8 * Math.Abs(Math.Log(Math.Max(1.5, width) / m.Short)) + 0.35 * ki;
            if (levels > 0) cost += 0.3 * Math.Abs(Math.Log((levels * 3.2 + 2.5) / Math.Max(2, m.Height)));
            if (m.Long > length * 1.45 + 3) cost += 0.6; // much bigger than the real thing
            if (cost < 1.7) o.Add((m, cost));
        }
        return o.OrderBy(x => x.Item2).ToList();
    }

    private sealed class Footprints
    {
        private readonly Dictionary<(int, int), List<(P2 C, P2 U, P2 V, double Hu, double Hv)>> _cells = new();
        private const double S = 48;

        public static (P2 U, P2 V) Axes(double heading)
        {
            double h = heading * Math.PI / 180;
            return (new P2(Math.Cos(h), -Math.Sin(h)), new P2(Math.Sin(h), Math.Cos(h))); // model X (aside), model Z (dir)
        }

        public bool Hits(P2 c, double heading, double sx, double sz)
        {
            var (u, v) = Axes(heading);
            double hu = sx / 2 * 0.92, hv = sz / 2 * 0.92, rad = Math.Sqrt(hu * hu + hv * hv);
            int x0 = (int)Math.Floor((c.X - rad) / S), x1 = (int)Math.Floor((c.X + rad) / S), z0 = (int)Math.Floor((c.Z - rad) / S), z1 = (int)Math.Floor((c.Z + rad) / S);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (_cells.TryGetValue((x, z), out var l))
                        foreach (var o in l)
                            if (Overlap(c, u, v, hu, hv, o.C, o.U, o.V, o.Hu, o.Hv)) return true;
            return false;
        }

        public void Add(P2 c, double heading, double sx, double sz)
        {
            var (u, v) = Axes(heading);
            double hu = sx / 2 * 0.92, hv = sz / 2 * 0.92, rad = Math.Sqrt(hu * hu + hv * hv);
            int x0 = (int)Math.Floor((c.X - rad) / S), x1 = (int)Math.Floor((c.X + rad) / S), z0 = (int)Math.Floor((c.Z - rad) / S), z1 = (int)Math.Floor((c.Z + rad) / S);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                {
                    if (!_cells.TryGetValue((x, z), out var l)) _cells[(x, z)] = l = new();
                    l.Add((c, u, v, hu, hv));
                }
        }

        private static bool Overlap(P2 c1, P2 u1, P2 v1, double a1, double b1, P2 c2, P2 u2, P2 v2, double a2, double b2)
        {
            var d = c2 - c1;
            foreach (var ax in new[] { u1, v1, u2, v2 })
            {
                double r1 = a1 * Math.Abs(u1.Dot(ax)) + b1 * Math.Abs(v1.Dot(ax));
                double r2 = a2 * Math.Abs(u2.Dot(ax)) + b2 * Math.Abs(v2.Dot(ax));
                if (Math.Abs(d.Dot(ax)) > r1 + r2) return false;
            }
            return true;
        }
    }

    /// <summary>
    /// Every real building becomes the DayZ building closest to it in kind and size, turned the same way, standing on a
    /// levelled pad. Long buildings (terraces, sheds, factories) are made of several.
    /// </summary>
    private static void Buildings(World w, OsmData osm)
    {
        var models = DayZModels.Buildings();
        if (models.Count == 0) return;
        var taken = new Footprints();
        int skipped = 0;
        var list = osm.Areas.Where(a => a.Tags.ContainsKey("building") && a.Tag("building") is not ("no" or "roof" or "construction" or "proposed" or "demolished" or "collapsed"))
            .Select(a => (A: a, Ring: a.Outer.OrderByDescending(r => Math.Abs(GeoMath.SignedArea(r))).First()))
            .Where(x => x.Ring.Length >= 3)
            .Select(x => (x.A, x.Ring, Rect: GeoMath.MinRect(x.Ring), Area: Math.Abs(GeoMath.SignedArea(x.Ring))))
            .Where(x => w.OnMap(x.Rect.Center, 12))
            // landmarks first, then big buildings, so they get their place before small sheds
            .OrderByDescending(x => x.A.Tag("amenity").Length > 0 || x.A.Tag("building") is "church" or "school" or "hospital")
            .ThenByDescending(x => x.Area)
            .ToList();
        int n = 0;
        foreach (var (a, ring, rect, area) in list)
        {
            if (area < 14 || rect.Length < 3.2) { skipped++; continue; }
            int levels = int.TryParse(a.Tag("building:levels"), out var lv) ? Math.Clamp(lv, 0, 40) : (ParseMetres(a.Tag("height")) is double hm ? (int)Math.Round(hm / 3.2) : 0);
            var want = WantOf(a.Tags, w.CoverAt(rect.Center.X, rect.Center.Z), area, levels);
            var matches = Match(models, want, rect.Length, rect.Width, levels);
            double biggest = models.Where(m => (KindsFor.TryGetValue(want, out var ks) ? ks : KindsFor["house"]).Contains(m.Kind)).Select(m => m.Long).DefaultIfEmpty(20).Max();
            // long real buildings: several DayZ buildings in a row
            int parts = rect.Length > biggest * 1.5 ? (int)Math.Ceiling(rect.Length / Math.Max(12, biggest * 0.9)) : 1;
            parts = Math.Clamp(parts, 1, 8);
            var along = new P2(Math.Sin(rect.Heading * Math.PI / 180), Math.Cos(rect.Heading * Math.PI / 180));
            bool any = false;
            for (int p = 0; p < parts; p++)
            {
                double plen = rect.Length / parts;
                var pc = rect.Center + along * ((p + 0.5) * plen - rect.Length / 2);
                // models that fit about as well take turns, so a town isn't one house over and over
                var cands = (parts == 1 ? matches : Match(models, want, plen, rect.Width, levels))
                    .OrderBy(x => x.Cost + 0.3 * Noise.Rand((int)(a.Id & 0x7FFFFFFF), StableHash(x.M.Path), 9)).ToList();
                foreach (var (m, _) in cands)
                {
                    // the model's long side follows the building's long side; a coin toss turns it round
                    bool flip = (Noise.Hash((int)(a.Id & 0x7FFFFFFF), p, 3) & 1) == 1;
                    double heading = (m.SizeZ >= m.SizeX ? rect.Heading : rect.Heading - 90) + (flip ? 180 : 0);
                    if (rect.Length < rect.Width * 1.15) heading += (Noise.Hash((int)a.Id, p, 5) & 1) * 90; // nearly square: either way round
                    if (taken.Hits(pc, heading, m.SizeX, m.SizeZ)) continue;
                    if (OnRoadOrWater(w, pc, heading, m.SizeX, m.SizeZ)) continue;
                    double y = Pad(w, pc, heading, m.SizeX, m.SizeZ);
                    PaintFootprint(w, pc, heading, m.SizeX + 1.5, m.SizeZ + 1.5);
                    w.Objects.Add(WrpObject.Upright(m.Path, pc.X, y + m.CenterY, pc.Z, heading));
                    w.Buildings.Add(new PlacedBuilding(m, pc, heading, want, y));
                    taken.Add(pc, heading, m.SizeX, m.SizeZ);
                    w.Add("buildings: " + m.Kind);
                    any = true; n++;
                    break;
                }
            }
            if (!any) skipped++;
        }
        w.Stats["buildings placed"] = n;
        w.Stats["real buildings left out"] = skipped;
        if (DayZModels.MeasuredCount == 0)
            w.Notes.Add("Only the buildings whose sizes come with the app were used. Click \"Scan buildings\" under Put it in DayZ once (it measures every DayZ building), then make the map again for apartment blocks, shops, offices, churches, schools and more.");
    }

    /// <summary>The same number for the same text in every run (string.GetHashCode changes between runs).</summary>
    internal static int StableHash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (var ch in s) { h ^= ch; h *= 16777619; }
            return (int)(h & 0x7FFFFFFF);
        }
    }

    /// <summary>Marks the ground under a building (bare ground there, and no trees or poles inside it).</summary>
    private static void PaintFootprint(World w, P2 c, double heading, double sx, double sz)
    {
        var (u, v) = Footprints.Axes(heading);
        double hu = sx / 2, hv = sz / 2, rad = Math.Sqrt(hu * hu + hv * hv);
        var g = w.SGrid;
        int c0 = Math.Max(0, g.Col(c.X - rad)), c1 = Math.Min(g.N - 1, g.Col(c.X + rad));
        int ra = g.Row(c.Z - rad), rb = g.Row(c.Z + rad);
        int r0 = Math.Max(0, Math.Min(ra, rb)), r1 = Math.Min(g.N - 1, Math.Max(ra, rb));
        for (int r = r0; r <= r1; r++)
            for (int col = c0; col <= c1; col++)
            {
                var d = new P2(g.X(col), g.Z(r)) - c;
                if (Math.Abs(d.Dot(u)) > hu || Math.Abs(d.Dot(v)) > hv) continue;
                int i = g.Index(col, r);
                byte det = (byte)(w.Cov[i] >> 4), cov = (byte)(w.Cov[i] & 15);
                if (det is Detail.None or Detail.Trail && cov is not (Cover.Water or Cover.Sea)) w.SetDetail(i, Detail.Building);
            }
    }

    private static IEnumerable<P2> FootprintSamples(P2 c, double heading, double sx, double sz, double shrink)
    {
        var (u, v) = Footprints.Axes(heading);
        for (int i = -2; i <= 2; i++)
            for (int j = -2; j <= 2; j++)
                yield return c + u * (sx / 2 * shrink * i / 2) + v * (sz / 2 * shrink * j / 2);
    }

    private static bool OnRoadOrWater(World w, P2 c, double heading, double sx, double sz)
    {
        foreach (var p in FootprintSamples(c, heading, sx, sz, 0.85))
        {
            if (!w.OnMap(p, 2)) return true;
            int i = w.SIndex(p.X, p.Z);
            if (i < 0) return true;
            byte det = (byte)(w.Cov[i] >> 4), cov = (byte)(w.Cov[i] & 15);
            if (det is Detail.Asphalt or Detail.Gravel or Detail.Dirt or Detail.Rail or Detail.Riverbed || cov is Cover.Water or Cover.Sea) return true;
        }
        return false;
    }

    /// <summary>Levels the ground under a building (leaving roads alone) and returns the floor height.</summary>
    private static double Pad(World w, P2 c, double heading, double sx, double sz)
    {
        double sum = 0; int k = 0;
        foreach (var p in FootprintSamples(c, heading, sx, sz, 1)) { sum += w.H(p.X, p.Z); k++; }
        double level = sum / k;
        var (u, v) = Footprints.Axes(heading);
        double hu = sx / 2 + 1.0, hv = sz / 2 + 1.0, blend = 3.5, rad = Math.Sqrt(hu * hu + hv * hv) + blend;
        var g = w.HGrid;
        int c0 = Math.Max(0, g.Col(c.X - rad)), c1 = Math.Min(g.N - 1, g.Col(c.X + rad) + 1);
        int r0 = Math.Max(0, g.Row(c.Z - rad)), r1 = Math.Min(g.N - 1, g.Row(c.Z + rad) + 1);
        for (int r = r0; r <= r1; r++)
            for (int col = c0; col <= c1; col++)
            {
                int i = g.Index(col, r);
                if (w.Locked[i]) continue;
                var d = new P2(g.X(col), g.Z(r)) - c;
                double out1 = Math.Max(Math.Abs(d.Dot(u)) - hu, Math.Abs(d.Dot(v)) - hv);
                double wt = out1 <= 0 ? 1 : 1 - Smooth(out1 / blend);
                if (wt <= 0) continue;
                w.Heights[i] = (float)(w.Heights[i] + (level - w.Heights[i]) * wt);
                if (out1 <= 0) w.Locked[i] = true; // later pads nearby must not tilt this one
            }
        return level;
    }
}
