namespace DayZAIO.Core.RealMap;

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
        ["church"] = new[] { "church", "civic" },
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
        if (b is "ruins" || T("ruins") == "yes") return "ruin";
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
    internal static List<(ModelInfo M, double Cost)> Match(List<ModelInfo> models, string want, double length, double width, int levels, Func<ModelInfo, double>? style = null)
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
            if (style != null) cost += style(m); // a look that suits the place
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
    private static void Buildings(World w, OsmData osm, Footprints taken)
    {
        var models = BuildingsFor(w.Options);
        if (models.Count == 0) return;
        double Style(ModelInfo m) => StyleCost(w.Options, m);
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
            var matches = Match(models, want, rect.Length, rect.Width, levels, Style);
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
                var cands = (parts == 1 ? matches : Match(models, want, plen, rect.Width, levels, Style))
                    .OrderBy(x => x.Cost + 0.3 * Noise.Rand((int)(a.Id & 0x7FFFFFFF), StableHash(x.M.Path), 9)).ToList();
                foreach (var (m, _) in cands)
                {
                    // the model's long side follows the building's long side; a coin toss turns it round
                    bool flip = (Noise.Hash((int)(a.Id & 0x7FFFFFFF), p, 3) & 1) == 1;
                    double heading = (m.SizeZ >= m.SizeX ? rect.Heading : rect.Heading - 90) + (flip ? 180 : 0);
                    if (rect.Length < rect.Width * 1.15) heading += (Noise.Hash((int)a.Id, p, 5) & 1) * 90; // nearly square: either way round
                    // where it really is, else moved up to 3 m (about how exact OpenStreetMap is) to where it can
                    // stand level: next to a sloping road the ground under it can't always be levelled
                    P2? at = null; double y = 0;
                    var (ux, vz) = Footprints.Axes(heading);
                    foreach (var off in Nudges)
                    {
                        var q = pc + ux * off.X + vz * off.Z;
                        if (taken.Hits(q, heading, m.SizeX, m.SizeZ) || OnRoadOrWater(w, q, heading, m.SizeX, m.SizeZ)) continue;
                        if (Pad(w, m, q, heading) is not double fy) continue;
                        at = q; y = fy; break;
                    }
                    if (at is not P2 pq) continue;
                    if (pq != pc) w.Add("buildings moved a little to stand level");
                    PaintFootprint(w, pq, heading, m.SizeX + 1.5, m.SizeZ + 1.5);
                    var obj = WrpObject.Upright(m.Path, pq.X, y + m.CenterY, pq.Z, heading);
                    w.Objects.Add(obj);
                    w.Buildings.Add(new PlacedBuilding(m, pq, heading, want, y, obj));
                    taken.Add(pq, heading, m.SizeX, m.SizeZ);
                    w.Add("buildings: " + m.Kind);
                    any = true; n++;
                    break;
                }
            }
            if (!any) skipped++;
        }
        // the bus stops, benches, playgrounds and fuel pumps OpenStreetMap has get their places before the houses filled in
        if (w.Options.StreetDetails) StreetDetails(w, osm, taken, lampsAlongStreets: false);
        int filled = w.Options.FillTowns ? FillStreets(w, osm, models, taken) : 0;
        if (filled > 0) w.Stats["houses filled in"] = filled;
        if (w.Options.TownGround) TownGround(w, osm);
        if (w.Options.StreetDetails) StreetDetails(w, osm, taken, lampsAlongStreets: true);
        if (w.Options.Wrecks) Wrecks(w, osm, taken);
        if (w.Options.Dressing) DressBuildings(w, taken);
        var sets = w.Buildings.GroupBy(b => DayZModels.SetOf(b.Model.Path)).Where(g => g.Key != "chernarus").ToList();
        foreach (var g in sets) w.Stats["buildings from " + DayZModels.SetTitle(g.Key)] = g.Count();
        w.Stats["buildings placed"] = n + filled;
        w.Stats["real buildings left out"] = skipped;
        if (DayZModels.OldScan)
            w.Notes.Add("Your building scan is from an older version, which didn't measure how deep each building goes into the ground (so buildings could float). Click \"Scan buildings\" under Put it in DayZ again, then make the map again: until then only the buildings that come with the app are used.");
        else if (DayZModels.MeasuredCount == 0)
            w.Notes.Add("Only the buildings whose sizes come with the app were used. Click \"Scan buildings\" under Put it in DayZ once (it measures every DayZ building), then make the map again for apartment blocks, shops, offices, churches, schools and more.");
    }

    /// <summary>Where to try a building, in its own axes: its place first, then a little to each side, then further.</summary>
    private static readonly P2[] Nudges =
    {
        new(0, 0), new(1.5, 0), new(-1.5, 0), new(0, 1.5), new(0, -1.5), new(3, 0), new(-3, 0), new(0, 3), new(0, -3),
        new(2, 2), new(-2, 2), new(2, -2), new(-2, -2),
    };

    private static readonly HashSet<string> HouseStreets = new() { "residential", "living_street", "unclassified", "tertiary", "secondary", "primary" };

    /// <summary>
    /// Houses on plots along the streets of housing areas where OpenStreetMap has no buildings drawn (many towns are
    /// only partly drawn): one plot every 17 to 26 m on each side, the house set back from the street with its long
    /// side along it, sometimes a shed behind it, a fruit or garden tree, and a fence along the street with a gate.
    /// A plot is only used where no real building is near, the ground isn't steep and the house stands level.
    /// </summary>
    private static int FillStreets(World w, OsmData osm, List<ModelInfo> models, Footprints taken)
    {
        int seed = w.Options.Seed, n = 0, sheds = 0;
        const int Max = 40_000;
        // houses with the look that suits the place best (Nasdara's in dry lands, Chernarus' and Livonia's elsewhere)
        static List<ModelInfo> Suited(World w, List<ModelInfo> l)
        {
            if (l.Count == 0) return l;
            double best = l.Min(m => StyleCost(w.Options, m));
            return l.Where(m => StyleCost(w.Options, m) <= best + 0.1).ToList();
        }
        var houses = Suited(w, models.Where(m => m.Kind == "house" && m.Long < 22 && m.Short > 5).ToList());
        var shedModels = Suited(w, models.Where(m => m.Kind is "shed" or "garage" && m.Long < 9).ToList());
        if (houses.Count == 0) return 0;
        var fence = w.Options.Walls ? DayZModels.Find(@"dz\structures\walls\wall_vilvar1_6.p3d") : null;
        var woodFence = w.Options.Walls ? DayZModels.Find(@"dz\structures\walls\wall_wood1_5.p3d") : null;
        bool Yard(P2 p) => w.OnMap(p, 15) && w.CoverAt(p.X, p.Z) is Cover.Residential or Cover.Farmyard;
        foreach (var l in osm.Lines)
        {
            if (n >= Max) break;
            if (!HouseStreets.Contains(l.Tag("highway")) || l.Tag("tunnel") is "yes" || l.Tag("bridge") is not ("" or "no")) continue;
            var fam = DayZModels.RoadFor(l.Tags, inTown: true);
            if (fam == null) continue;
            double half = fam.Width / 2;
            var line = Resample(l.Points, 2);
            if (line.Count < 4) continue;
            double len = GeoMath.PolylineLength(line);
            int plot = 0;
            for (double s = 10; s < len - 10 && n < Max; plot++)
            {
                double r = Noise.Rand((int)(l.Id & 0x7FFFFFFF), plot, seed + 21);
                double width = 17 + 9 * r;
                double at = s + width / 2;
                s += width;
                var (pt, dir) = PointAt(line, at);
                // straight enough here for a row of plots
                var (pa, da) = PointAt(line, Math.Max(0, at - width / 2)); var (pb, db) = PointAt(line, Math.Min(len, at + width / 2));
                if (da.Dot(db) < 0.94) continue;
                var nrm = new P2(dir.Z, -dir.X);
                foreach (int side in new[] { 1, -1 })
                {
                    double rs = Noise.Rand((int)(l.Id & 0x7FFFFFFF), plot * 2 + (side > 0 ? 1 : 0), seed + 22);
                    if (!Yard(pt + nrm * (side * (half + 12)))) continue;
                    // a house that fits the plot, a different one from plot to plot
                    var cands = houses.Where(m => m.Long <= width - 3)
                        .OrderBy(m => Noise.Rand(StableHash(m.Path), plot * 2 + side, seed + 23)).Take(6).ToList();
                    foreach (var m in cands)
                    {
                        bool alongZ = m.SizeZ >= m.SizeX; // its long side along the street
                        double depth = alongZ ? m.SizeX : m.SizeZ;
                        bool flip = rs < 0.5;
                        double heading = (alongZ ? dir.Heading : dir.Heading - 90) + (flip ? 180 : 0);
                        double setback = half + 3.5 + 4 * rs + depth / 2;
                        var c = pt + nrm * (side * setback);
                        if (!Yard(c) || w.Slope(c.X, c.Z) > 0.3) continue;
                        // keep away from real buildings and other plots: a yard around the house
                        if (taken.Hits(c, heading, m.SizeX + 7, m.SizeZ + 7)) continue;
                        if (OnRoadOrWater(w, c, heading, m.SizeX + 2, m.SizeZ + 2)) continue;
                        if (Pad(w, m, c, heading) is not double y) continue;
                        PaintFootprint(w, c, heading, m.SizeX + 1.5, m.SizeZ + 1.5);
                        var obj = WrpObject.Upright(m.Path, c.X, y + m.CenterY, c.Z, heading);
                        w.Objects.Add(obj);
                        w.Buildings.Add(new PlacedBuilding(m, c, heading, "house", y, obj));
                        taken.Add(c, heading, m.SizeX + 4, m.SizeZ + 4);
                        w.Add("buildings: house");
                        n++;
                        // behind the house: a shed now and then, and a garden tree
                        double back = setback + depth / 2 + 5;
                        if (shedModels.Count > 0 && rs > 0.55)
                        {
                            var sm = shedModels[(int)(rs * 1000) % shedModels.Count];
                            var sc = pt + nrm * (side * (back + sm.Short / 2)) + dir * ((rs - 0.75) * 10);
                            double sh = dir.Heading + (sm.SizeZ >= sm.SizeX ? 0 : 90);
                            if (Yard(sc) && !taken.Hits(sc, sh, sm.SizeX + 2, sm.SizeZ + 2) && !OnRoadOrWater(w, sc, sh, sm.SizeX + 1, sm.SizeZ + 1)
                                && Pad(w, sm, sc, sh) is double sy)
                            {
                                PaintFootprint(w, sc, sh, sm.SizeX + 1, sm.SizeZ + 1);
                                var so = WrpObject.Upright(sm.Path, sc.X, sy + sm.CenterY, sc.Z, sh);
                                w.Objects.Add(so);
                                w.Buildings.Add(new PlacedBuilding(sm, sc, sh, "shed", sy, so));
                                taken.Add(sc, sh, sm.SizeX + 2, sm.SizeZ + 2);
                                sheds++;
                            }
                        }
                        if (w.Options.Forests)
                        {
                            var tp = pt + nrm * (side * (back + 6)) + dir * ((0.5 - rs) * width * 0.6);
                            if (Yard(tp) && w.DetailAt(tp.X, tp.Z) == Detail.None && !taken.Hits(tp, 0, 3, 3))
                            {
                                PlacePlant(w, rs < 0.35 ? Pick(w.Flora.OrchardTrees, rs * 2) : Pick(w.Flora.LeafTrees, rs), tp, 0.7 + 0.3 * rs, rs * 360);
                                w.Add("garden trees");
                            }
                        }
                        // the fence along the street, with a gate in the middle
                        var fm = rs < 0.6 ? fence : woodFence;
                        if (fm != null)
                        {
                            double fl = fm.Long, off = half + 1.6;
                            int pieces = Math.Max(0, (int)Math.Floor((width - 4) / fl));
                            for (int k = 0; k < pieces; k++)
                            {
                                double along = -width / 2 + 0.5 + fl / 2 + k * fl;
                                if (Math.Abs(along) < 2.2) continue; // the gate
                                var fc = pt + dir * along + nrm * (side * off);
                                if (!Yard(fc) || w.DetailAt(fc.X, fc.Z) is Detail.Asphalt or Detail.Gravel or Detail.Dirt or Detail.Rail or Detail.Building) continue;
                                PlaceWallPiece(w, fm, fc, dir, fl);
                                w.Add("wall, fence and hedge pieces");
                            }
                        }
                        break;
                    }
                }
            }
        }
        if (sheds > 0) w.Stats["sheds filled in"] = sheds;
        if (n > 0) w.Notes.Add($"{n} houses were added along streets where OpenStreetMap has a housing area but no buildings drawn (turn off \"Fill in missing houses\" to leave those streets empty).");
        return n;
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

    /// <summary>
    /// The height points of every ground triangle under a footprint: DayZ's ground between two points is a straight
    /// slope, so a building only stands flat when all of these are level. With points 5 to 10 m apart (big maps) that
    /// reaches past the walls.
    /// </summary>
    internal static List<int> PointsUnder(World w, P2 c, double heading, double sx, double sz)
    {
        var (u, v) = Footprints.Axes(heading);
        double hu = sx / 2, hv = sz / 2, rad = Math.Sqrt(hu * hu + hv * hv);
        var g = w.HGrid; double cell = g.Cell;
        int i0 = Math.Max(0, (int)Math.Floor((c.X - rad) / cell)), i1 = Math.Min(g.N - 2, (int)Math.Floor((c.X + rad) / cell));
        int j0 = Math.Max(0, (int)Math.Floor((c.Z - rad) / cell)), j1 = Math.Min(g.N - 2, (int)Math.Floor((c.Z + rad) / cell));
        var set = new HashSet<int>();
        var ax = new P2(1, 0); var az = new P2(0, 1);
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                // does the square cell (i, j) overlap the turned footprint? (separating axes)
                var cc = new P2((i + 0.5) * cell, (j + 0.5) * cell);
                var d = cc - c; bool apart = false;
                foreach (var a in new[] { u, v, ax, az })
                {
                    double r1 = hu * Math.Abs(u.Dot(a)) + hv * Math.Abs(v.Dot(a));
                    double r2 = cell / 2 * (Math.Abs(a.X) + Math.Abs(a.Z));
                    if (Math.Abs(d.Dot(a)) > r1 + r2) { apart = true; break; }
                }
                if (apart) continue;
                set.Add(g.Index(i, j)); set.Add(g.Index(i + 1, j)); set.Add(g.Index(i, j + 1)); set.Add(g.Index(i + 1, j + 1));
            }
        return set.ToList();
    }

    /// <summary>How far a model goes into the ground below its ground line (its foundation): the bottom of its box.</summary>
    internal static double Foundation(ModelInfo m) => m.Foundation;

    /// <summary>How far the ground may come up a building's walls before it looks buried (and blocks doors).</summary>
    internal const double MaxBuried = 0.3;
    /// <summary>How much of a building's bottom may show above the ground before it looks like it floats.</summary>
    internal const double MaxGap = 0.05;

    /// <summary>
    /// The floor height that keeps a building on ground between low and high (the lowest and highest height points
    /// under it): its foundation must reach the lowest ground and the highest ground mustn't bury it. Null when no height does both.
    /// </summary>
    internal static double? FloorFor(ModelInfo m, double low, double high, double want)
    {
        double lo = high - MaxBuried, hi = low + Foundation(m) + MaxGap;
        if (lo > hi + 1e-6) return null;
        return Math.Clamp(want, lo, hi);
    }

    /// <summary>
    /// Levels the ground under a building (leaving roads and other buildings' pads alone) and returns its floor height,
    /// or null when it can't stand there without floating or sinking (nothing is changed then).
    /// </summary>
    private static double? Pad(World w, ModelInfo m, P2 c, double heading)
    {
        var flat = PointsUnder(w, c, heading, m.SizeX, m.SizeZ);
        if (flat.Count == 0) return null;
        // the level: the height the road (or a building next door) fixed, else the middle of the ground there
        var fixedH = flat.Where(i => w.Locked[i]).Select(i => (double)w.Heights[i]).ToList();
        double level = fixedH.Count > 0 ? fixedH.Average() : flat.Average(i => (double)w.Heights[i]);
        double low = fixedH.Count > 0 ? Math.Min(fixedH.Min(), level) : level, high = fixedH.Count > 0 ? Math.Max(fixedH.Max(), level) : level;
        if (FloorFor(m, low, high, level) is not double floor) return null;

        var set = new HashSet<int>(flat);
        var g = w.HGrid; double cell = g.Cell;
        foreach (var i in flat)
            if (!w.Locked[i]) { w.Heights[i] = (float)floor; w.Locked[i] = true; } // later pads nearby must not tilt this one
        // ease the ground around it back to the slope
        var (u, v) = Footprints.Axes(heading);
        double blend = Math.Max(4, cell * 1.6);
        double hu = m.SizeX / 2 + cell, hv = m.SizeZ / 2 + cell, rad = Math.Sqrt(hu * hu + hv * hv) + blend;
        int c0 = Math.Max(0, g.Col(c.X - rad)), c1 = Math.Min(g.N - 1, g.Col(c.X + rad) + 1);
        int r0 = Math.Max(0, g.Row(c.Z - rad)), r1 = Math.Min(g.N - 1, g.Row(c.Z + rad) + 1);
        for (int r = r0; r <= r1; r++)
            for (int col = c0; col <= c1; col++)
            {
                int i = g.Index(col, r);
                if (w.Locked[i] || set.Contains(i)) continue;
                var d = new P2(g.X(col), g.Z(r)) - c;
                double out1 = Math.Max(Math.Abs(d.Dot(u)) - hu, Math.Abs(d.Dot(v)) - hv);
                double wt = 1 - Smooth(Math.Max(0, out1) / blend);
                if (wt <= 0) continue;
                w.Heights[i] = (float)(w.Heights[i] + (floor - w.Heights[i]) * wt);
            }
        return floor;
    }

    /// <summary>
    /// The last check before the map is written: every building must still stand on the ground (no gap under it, not
    /// buried). Any that doesn't is taken off the map, so none floats. Returns how many were taken off.
    /// </summary>
    internal static int SettleBuildings(World w)
    {
        var gone = new HashSet<WrpObject>();
        var keep = new List<PlacedBuilding>();
        foreach (var b in w.Buildings)
        {
            var pts = PointsUnder(w, b.Pos, b.Heading, b.Model.SizeX, b.Model.SizeZ);
            bool ok = pts.Count > 0;
            if (ok)
            {
                double low = pts.Min(i => (double)w.Heights[i]), high = pts.Max(i => (double)w.Heights[i]);
                ok = b.Y >= high - MaxBuried - 1e-3 && b.Y <= low + Foundation(b.Model) + MaxGap + 1e-3;
            }
            if (ok) keep.Add(b);
            else if (b.Obj != null) gone.Add(b.Obj);
        }
        if (gone.Count == 0 && keep.Count == w.Buildings.Count) return 0;
        int n = w.Buildings.Count - keep.Count;
        w.Buildings.Clear(); w.Buildings.AddRange(keep);
        w.Objects.RemoveAll(gone.Contains);
        return n;
    }
}
