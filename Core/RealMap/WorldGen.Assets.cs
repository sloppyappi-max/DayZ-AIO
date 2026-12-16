namespace DayZAIO.Core.RealMap;

/// <summary>The trees and bushes a map is planted with: the ones that come with the app plus the scanned ones that suit the place.</summary>
public sealed class Flora
{
    public string[] Conifers { get; init; } = DayZModels.Conifers;
    public string[] YoungConifers { get; init; } = DayZModels.YoungConifers;
    public string[] LeafTrees { get; init; } = DayZModels.LeafTrees;
    public string[] OrchardTrees { get; init; } = DayZModels.OrchardTrees;
    public string[] Bushes { get; init; } = DayZModels.Bushes;
    public int Scanned { get; init; }
}

public static partial class WorldGen
{
    // ------------------------------------------------------------------ which maps' models to use
    /// <summary>Dry lands where Nasdara's mud-brick and stone buildings belong: North Africa, the Middle East, Central Asia.</summary>
    internal static bool Arid(RealMapOptions o) =>
        o.Lat is >= 12 and <= 42 && o.Lon is >= -18 and <= 78 && !(o.Lat > 36 && o.Lon < 28);

    /// <summary>Cold, northern lands where Sakhal's buildings and plants belong.</summary>
    internal static bool Cold(RealMapOptions o) => Math.Abs(o.Lat) > 52;

    /// <summary>Whether a model's map is one the person chose to use.</summary>
    internal static bool SetAllowed(RealMapOptions o, string path) => DayZModels.SetOf(path) switch
    {
        "livonia" => o.UseLivonia,
        "sakhal" => o.UseSakhal,
        "nasdara" => o.UseNasdara,
        _ => true,
    };

    private static bool Snowy(string path)
    {
        var n = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        return n.Contains("snow") || n.Contains("winter") || n.Contains("frozen") || n.Contains("_ice");
    }

    /// <summary>
    /// How well a model's look suits the place, added to how well it fits the real building (0 = suits it): Chernarus and
    /// Livonia are Eastern Europe, Sakhal a cold Russian island, Nasdara a dry Central Asian land.
    /// </summary>
    internal static double StyleCost(RealMapOptions o, ModelInfo m)
    {
        bool arid = Arid(o), cold = Cold(o);
        return DayZModels.SetOf(m.Path) switch
        {
            "nasdara" => arid ? 0 : 1.2,
            "sakhal" => cold ? 0.05 : 0.3,
            _ => arid ? 0.35 : 0,
        } + (Snowy(m.Path) && !cold ? 2 : 0);
    }

    /// <summary>The buildings that may be used for this map (the maps chosen, nothing snowy in warm places).</summary>
    private static List<ModelInfo> BuildingsFor(RealMapOptions o) =>
        DayZModels.Buildings().Where(m => SetAllowed(o, m.Path) && StyleCost(o, m) < 1.7).ToList();

    private static readonly string[] DeadPlant = { "stump", "fallen", "dead", "dry", "log", "root", "branch", "trunk", "latefall", "burnt", "broken" };
    private static readonly string[] Fruit = { "malus", "prunus", "pyrus", "olea", "ficus", "citrus", "punica", "juglans", "morus" };

    /// <summary>
    /// The trees and bushes for this map: the ones that come with the app, plus the scanned ones from the maps chosen
    /// that suit the place (Sakhal's only in the north, Nasdara's only in dry lands), never dead or fallen ones.
    /// </summary>
    internal static Flora FloraFor(RealMapOptions o)
    {
        bool arid = Arid(o), cold = Cold(o);
        var scanned = DayZModels.ScannedPlants()
            .Where(p => SetAllowed(o, p.Path))
            .Where(p => DayZModels.SetOf(p.Path) switch { "sakhal" => cold, "nasdara" => arid, _ => true })
            .Where(p => !(Snowy(p.Path) && !cold))
            .Where(p => !p.Path.ToLowerInvariant().Contains(@"\dark\") && !DeadPlant.Any(p.Name.ToLowerInvariant().Contains))
            .OrderBy(p => p.Path, StringComparer.OrdinalIgnoreCase).ToList();
        bool IsFruit(ModelInfo m) => Fruit.Any(m.Name.ToLowerInvariant().Contains);
        string[] With(string[] own, IEnumerable<ModelInfo> more) => own.Concat(more.Select(m => m.Path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var conifers = scanned.Where(m => m.Kind == "conifer").ToList();
        var leaf = scanned.Where(m => m.Kind == "leaftree").ToList();
        return new Flora
        {
            Conifers = With(DayZModels.Conifers, conifers.Where(m => m.Height >= 10)),
            YoungConifers = With(DayZModels.YoungConifers, conifers.Where(m => m.Height is >= 1.5 and < 10)),
            LeafTrees = With(DayZModels.LeafTrees, leaf.Where(m => m.Height >= 7 && !IsFruit(m))),
            OrchardTrees = With(DayZModels.OrchardTrees, leaf.Where(m => m.Height is >= 3 and < 16 && IsFruit(m))),
            Bushes = With(DayZModels.Bushes, scanned.Where(m => m.Kind == "bush" && m.Height is >= 0.6 and < 7)),
            Scanned = scanned.Count,
        };
    }

    // ------------------------------------------------------------------ yards like Bohemia's
    private static readonly HashSet<string> NoDressing = new() { "ruin", "road", "pond", "power", "pole", "lighthouse", "hangar", "tower", "military" };
    private static readonly string[] OddDressing = { "decal", "underground", "invisible", "sound", "_fx", "proxy", "ladder", "lightning", "spawn" };

    /// <summary>
    /// What Bohemia placed around each building on its maps (fences, sheds, wood piles, wrecks, garden trees, bins...)
    /// is put around the same building here, in the same places around it. A building no scanned map has things around
    /// borrows them from one of the same kind and nearly the same size. Each thing is only placed where it stands on
    /// the map, off roads and water, clear of every building and of the next building's yard, and on the ground: never
    /// floating, never buried deeper than Bohemia buries it.
    /// </summary>
    private static int DressBuildings(World w, Footprints taken)
    {
        if (DayZModels.DressingCount == 0 || w.Buildings.Count == 0) return 0;
        var o = w.Options;
        const int Max = 150_000;
        var dressed = DayZModels.DressedBuildings().Select(DayZModels.Find).Where(m => m != null).Select(m => m!).ToList();
        var borrow = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string? Source(ModelInfo m)
        {
            if (borrow.TryGetValue(m.Path, out var s)) return s;
            if (DayZModels.DressingFor(m.Path).Count > 0) s = m.Path;
            else
                s = dressed.Where(d => d.Kind == m.Kind && Math.Abs(Math.Log(d.Long / m.Long)) < 0.2 && Math.Abs(Math.Log(d.Short / m.Short)) < 0.2)
                    .OrderBy(d => Math.Abs(Math.Log(d.Long / m.Long)) + Math.Abs(Math.Log(d.Short / m.Short))).Select(d => d.Path).FirstOrDefault();
            return borrow[m.Path] = s;
        }
        var yards = new Footprints();
        int n = 0, plants = 0, borrowed = 0, bi = 0;
        foreach (var b in w.Buildings.ToList())
        {
            bi++;
            if (n >= Max) break;
            if (NoDressing.Contains(b.Model.Kind) || Source(b.Model) is not string src) continue;
            var sets = DayZModels.DressingFor(src);
            if (sets.Count == 0) continue;
            var set = sets[(int)((uint)Noise.Hash((int)(b.Pos.X * 7), (int)(b.Pos.Z * 7), o.Seed + 41) % (uint)sets.Count)];
            var (u, v) = Footprints.Axes(b.Heading);
            var mine = new List<(P2 C, double H, double Sx, double Sz)>();
            foreach (var d in set)
            {
                var path = d.Model;
                var file = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                string kind = DayZModels.KindOf(path);
                bool plant = kind is "conifer" or "leaftree" or "bush" or "reeds" or "plant";
                if (NoDressing.Contains(kind) || OddDressing.Any(file.Contains) || !SetAllowed(o, path) || StyleCost(o, new ModelInfo(path, 1, 1, 1, 0, kind)) >= 1) continue;
                if (plant && !o.Forests) continue;
                if (kind == "wall" && !o.Walls) continue;
                double sx = d.MaxX - d.MinX, sz = d.MaxZ - d.MinZ, h = d.MaxY - d.MinY;
                if (h < 0.05 || sx < 0.05 || sz < 0.05) continue;
                var c = b.Pos + u * d.Aside + v * d.Ahead;
                var fdir = u * d.DirAside + v * d.DirAhead;
                if (fdir.Length < 0.1) continue;
                double heading = Math.Atan2(fdir.X, fdir.Z) * 180 / Math.PI;
                // the box around the point it's placed at (a tree only by its trunk)
                double bx = plant ? 1.2 : 2 * Math.Max(-d.MinX, d.MaxX), bz = plant ? 1.2 : 2 * Math.Max(-d.MinZ, d.MaxZ);
                if (!w.OnMap(c, Math.Max(bx, bz) + 2)) continue;
                if (taken.Hits(c, heading, bx, bz) || yards.Hits(c, heading, bx, bz) || OnRoadOrWater(w, c, heading, bx, bz)) continue;
                // on the ground: the lowest corner touches it, and it goes no deeper into the ground than Bohemia puts it
                var (cu, cv) = Footprints.Axes(heading);
                double gMin = double.MaxValue, gMax = double.MinValue;
                foreach (var (fx, fz) in new[] { (d.MinX, d.MinZ), (d.MaxX, d.MinZ), (d.MinX, d.MaxZ), (d.MaxX, d.MaxZ), (0.0, 0.0) })
                {
                    var q = plant ? c : c + cu * fx + cv * fz;
                    double g = w.H(q.X, q.Z);
                    gMin = Math.Min(gMin, g); gMax = Math.Max(gMax, g);
                }
                double gc = w.H(c.X, c.Z);
                if (kind == "wall" && sx > 1.5)
                {
                    // a fence or wall follows the slope like the others on the map
                    double wl = sx;
                    if (gMax - gMin > 0.35 * wl + 0.5) continue;
                    var wm = DayZModels.Find(path) ?? new ModelInfo(path, sx, sz, h, d.Dy, "wall", Bottom: d.MinY);
                    PlaceWallPiece(w, wm with { CenterY = d.Dy }, c, cu, wl);
                }
                else
                {
                    double y = gc + d.Dy, bottom = d.MinY;
                    double buried = Math.Max(0, -(d.Dy + bottom));
                    if (!plant)
                    {
                        if (y + bottom > gMin + 0.04) y = gMin + 0.04 - bottom;
                        if (gMax - (y + bottom) > buried + Math.Min(0.4, 0.25 * h + 0.1)) continue;
                    }
                    else y -= Math.Min(0.6, w.Slope(c.X, c.Z) * 0.5);
                    w.Objects.Add(WrpObject.Upright(path, c.X, y, c.Z, heading));
                }
                mine.Add((c, heading, bx, bz));
                n++;
                if (plant) plants++;
            }
            foreach (var m in mine) yards.Add(m.C, m.H, m.Sx, m.Sz);
            if (mine.Count > 0 && src != b.Model.Path) borrowed++;
        }
        if (n > 0)
        {
            w.Stats["things around buildings (like on Bohemia's maps)"] = n;
            if (plants > 0) w.Stats["garden trees and bushes (like on Bohemia's maps)"] = plants;
            if (borrowed > 0) w.Stats["buildings dressed like a similar one"] = borrowed;
        }
        return n;
    }
}

public static partial class WorldGen
{
    // ------------------------------------------------------------------ trees from the satellite picture
    /// <summary>
    /// Woods the satellite picture shows where OpenStreetMap has only grass, meadow, scrub or wetland drawn become
    /// forest (planted with the other forests). So do woods inside farmland: OpenStreetMap's farmland is often drawn
    /// as one big shape over fields and the woods between them. A field of tall green crops can look a little like
    /// trees, so farmland needs the picture to be surely woods. The picture is looked at every 3.5 m and smoothed a
    /// little, so single dark pixels don't make specks of wood.
    /// </summary>
    private static void SatelliteWoods(World w, Imagery sat)
    {
        var sg = w.SGrid;
        int step = Math.Max(1, (int)Math.Round(3.5 / w.L.SatRes));
        int nb = (sg.N + step - 1) / step;
        var can = new float[nb * nb];
        Parallel.For(0, nb, r =>
        {
            for (int c = 0; c < nb; c++)
                can[r * nb + c] = (float)sat.Canopy(sg.X(Math.Min(sg.N - 1, c * step + step / 2)), sg.Z(Math.Min(sg.N - 1, r * step + step / 2)));
        });
        long px = 0, farm = 0;
        object lk = new();
        Parallel.For(0, nb, r =>
        {
            long mine = 0, fields = 0;
            for (int c = 0; c < nb; c++)
            {
                double s = 0; int n = 0;
                for (int dr = -1; dr <= 1; dr++)
                    for (int dc = -1; dc <= 1; dc++)
                    {
                        int rr = r + dr, cc = c + dc;
                        if (rr < 0 || cc < 0 || rr >= nb || cc >= nb) continue;
                        s += can[rr * nb + cc] * (dr == 0 && dc == 0 ? 2 : 1); n += dr == 0 && dc == 0 ? 2 : 1;
                    }
                double mean = s / n;
                if (mean < 0.5) continue;
                for (int y = r * step; y < Math.Min(sg.N, (r + 1) * step); y++)
                    for (int x = c * step; x < Math.Min(sg.N, (c + 1) * step); x++)
                    {
                        int i = sg.Index(x, y);
                        if ((w.Cov[i] >> 4) != Detail.None) continue;
                        byte cov = (byte)(w.Cov[i] & 15);
                        if (cov is Cover.Grass or Cover.Meadow or Cover.Scrub or Cover.Wetland)
                        { w.SetCover(i, Cover.Forest); mine++; }
                        else if (cov == Cover.Farm && mean >= 0.75)
                        { w.SetCover(i, Cover.Forest); mine++; fields++; }
                    }
            }
            lock (lk) { px += mine; farm += fields; }
        });
        double ha = px * w.L.SatRes * w.L.SatRes / 10_000, fha = farm * w.L.SatRes * w.L.SatRes / 10_000;
        if (ha >= 0.1) w.Stats["woods from the satellite picture (ha)"] = Math.Round(ha, 1);
        if (fha >= 0.1) w.Stats["woods from the satellite picture: in farmland (ha)"] = Math.Round(fha, 1);
    }

    /// <summary>
    /// Single trees and small groups where the satellite picture shows trees outside the woods: tree rows along
    /// fields and roads, gardens, parks and river banks. Not on roads, water or buildings, nor right next to a building.
    /// </summary>
    private static void SatelliteTrees(World w, Imagery sat)
    {
        int seed = w.Options.Seed, trees = 0, bushes = 0;
        double spacing = 9 / Math.Sqrt(Math.Clamp(w.Options.TreeDensity, 0.2, 2.0));
        double conifer = Math.Abs(w.Options.Lat) switch { > 55 => 0.6, > 45 => 0.35, > 35 => 0.25, _ => 0.15 };
        int nx = (int)(w.L.Size / spacing);
        bool Clear(P2 p)
        {
            foreach (var (dx, dz) in new[] { (0.0, 0.0), (3.0, 0.0), (-3.0, 0.0), (0.0, 3.0), (0.0, -3.0) })
            {
                int i = w.SIndex(p.X + dx, p.Z + dz);
                if (i < 0) return false;
                byte det = (byte)(w.Cov[i] >> 4), cov = (byte)(w.Cov[i] & 15);
                if (det != Detail.None || cov is Cover.Water or Cover.Sea or Cover.Forest or Cover.Rock or Cover.Sand) return false;
            }
            return true;
        }
        for (int gz = 0; gz < nx; gz++)
            for (int gx = 0; gx < nx; gx++)
            {
                double r1 = Noise.Rand(gx, gz, seed + 91), r2 = Noise.Rand(gx, gz, seed + 92), r3 = Noise.Rand(gx, gz, seed + 93), r4 = Noise.Rand(gx, gz, seed + 94);
                var p = new P2((gx + 0.15 + 0.7 * r1) * spacing, (gz + 0.15 + 0.7 * r2) * spacing);
                if (!w.OnMap(p, 3)) continue;
                double can = sat.Canopy(p.X, p.Z);
                if (can < 0.3 || r3 > can * 0.85 || !Clear(p)) continue;
                double heading = r4 * 360;
                if (can < 0.5 && r4 < 0.45) { PlacePlant(w, Pick(w.Flora.Bushes, r1), p, 0.9 + 0.3 * r2, heading); bushes++; continue; }
                bool town = w.CoverAt(p.X, p.Z) is Cover.Residential or Cover.Farmyard or Cover.Commercial;
                string tree = town && r4 < 0.3 ? Pick(w.Flora.OrchardTrees, r1)
                    : r4 < conifer ? Pick(w.Flora.Conifers, r1) : Pick(w.Flora.LeafTrees, r1);
                PlacePlant(w, tree, p, 0.75 + 0.35 * r2, heading);
                trees++;
            }
        if (trees > 0) w.Stats["trees from the satellite picture"] = trees;
        if (bushes > 0) w.Stats["bushes from the satellite picture"] = bushes;
    }
}
