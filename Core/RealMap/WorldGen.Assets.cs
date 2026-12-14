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
