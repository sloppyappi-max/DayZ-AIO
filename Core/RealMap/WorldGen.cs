namespace DayZAIO.Core.RealMap;

/// <summary>What the user picked on the Real-world map page.</summary>
public sealed class RealMapOptions
{
    /// <summary>World class name: letters, numbers and _ (also the mod and mission name).</summary>
    public string Name { get; set; } = "RealMap";
    /// <summary>Name shown in game (the real place).</summary>
    public string Title { get; set; } = "";
    public double Lat { get; set; }
    public double Lon { get; set; }
    public int Size { get; set; } = 5120;
    public bool HighDetail { get; set; }
    public double HeightScale { get; set; } = 1.0;
    public bool Roads { get; set; } = true;
    public bool Trails { get; set; } = true;
    public bool Buildings { get; set; } = true;
    public bool Forests { get; set; } = true;
    public bool Water { get; set; } = true;
    public bool Walls { get; set; } = true;
    public bool Power { get; set; } = true;
    /// <summary>Houses along the streets of housing areas where OpenStreetMap has no buildings drawn.</summary>
    public bool FillTowns { get; set; } = true;
    /// <summary>Trees where the satellite picture shows them (needs the picture: see <see cref="WorldGen.Build"/>).</summary>
    public bool SatelliteTrees { get; set; } = true;
    /// <summary>Street lamps, bus stops, benches, playgrounds and fuel pumps.</summary>
    public bool StreetDetails { get; set; } = true;
    /// <summary>Fences, sheds, wood piles, wrecks and garden trees around buildings, as Bohemia placed them on its maps.</summary>
    public bool Dressing { get; set; } = true;
    /// <summary>Pavements along town streets, concrete yards around town buildings and driveways to the houses.</summary>
    public bool TownGround { get; set; } = true;
    /// <summary>Use Livonia's buildings and plants (from the building scan).</summary>
    public bool UseLivonia { get; set; } = true;
    /// <summary>Use Sakhal's buildings and plants (from the building scan; plants only in the north).</summary>
    public bool UseSakhal { get; set; } = true;
    /// <summary>Use Nasdara's Takistan-style buildings and plants (from the building scan; mostly in dry lands).</summary>
    public bool UseNasdara { get; set; } = true;
    /// <summary>The ground's colours from the satellite picture (fields, meadows, woods and towns as they really look from above).</summary>
    public bool SatelliteColours { get; set; } = true;
    /// <summary>Abandoned car wrecks along roads and in car parks (from the building scan).</summary>
    public bool Wrecks { get; set; } = true;
    public double TreeDensity { get; set; } = 1.0;
    public int Seed { get; set; } = 1;
}

/// <summary>The fixed numbers of a map size: height grid, land cells, ground texture resolution and tiles.</summary>
public sealed class MapLayout
{
    public static readonly int[] Sizes = { 2560, 5120, 7680, 10240, 15360, 20480 };

    public int Size { get; private init; }
    /// <summary>Height samples across (a power of two).</summary>
    public int Grid { get; private init; }
    /// <summary>Metres between height samples.</summary>
    public double Cell { get; private init; }
    /// <summary>Land (ground material) cells across.</summary>
    public int Land { get; private init; }
    public double LandCell { get; private init; }
    /// <summary>Metres per pixel of the ground texture.</summary>
    public double SatRes { get; private init; }
    public int SatPx { get; private init; }
    /// <summary>Ground texture tiles across (512 px each, 16 px overlap).</summary>
    public int Tiles { get; private init; }

    public static MapLayout For(int size, bool highDetail)
    {
        if (!Sizes.Contains(size)) throw new ArgumentException("Map size must be one of " + string.Join(", ", Sizes) + " metres.");
        int grid = size switch { 2560 => 512, 5120 => 1024, 7680 => 1024, _ => 2048 };
        double cell = size / (double)grid;
        double r = size switch { <= 7680 => 1, 10240 => 2, 15360 => 3, _ => 4 };
        if (highDetail && r > 1) r /= 2;
        int px = (int)Math.Round(size / r);
        return new MapLayout
        {
            Size = size, Grid = grid, Cell = cell, Land = grid / 4, LandCell = cell * 4, SatRes = r, SatPx = px,
            Tiles = (int)Math.Ceiling((px - 496) / 480.0) + 1,
        };
    }

    /// <summary>West edge (metres) of ground tile column i.</summary>
    public double TileX0(int i) => (480 * i - 16) * SatRes;
    /// <summary>North edge (metres) of ground tile row j (row 0 is the north edge of the map).</summary>
    public double TileZTop(int j) => Size + (16 - 480 * j) * SatRes;
    /// <summary>The tile that owns land cell column cx (from the west) or row k (from the north).</summary>
    public int TileOf(int cellFromWestOrNorth) => Math.Min(Tiles - 1, (int)Math.Floor(cellFromWestOrNorth * LandCell / (480 * SatRes) + 1e-9));
}

public static class Surf
{
    public const byte Grass = 0, Tall = 1, Forest = 2, Dirt = 3, Gravel = 4, Concrete = 5, Rock = 6;
    /// <summary>DayZ's own ground surfaces (as in Bohemia's terrain sample).</summary>
    public static readonly string[] Names = { "cp_grass", "cp_grass_tall", "cp_conifer_common1", "cp_dirt", "cp_gravel", "cp_concrete1", "cp_rock" };
    public static readonly string[] Labels = { "Grass", "Tall grass", "Forest floor", "Dirt", "Gravel", "Concrete", "Rock" };
}

/// <summary>Land cover from OpenStreetMap areas (low 4 bits of the cover raster).</summary>
public static class Cover
{
    public const byte Grass = 0, Meadow = 1, Farm = 2, Forest = 3, Scrub = 4, Residential = 5, Commercial = 6, Industrial = 7,
        Military = 8, Sand = 9, Rock = 10, Wetland = 11, Orchard = 12, Water = 13, Sea = 14, Farmyard = 15;
}

/// <summary>Things painted over the land cover (high 4 bits of the cover raster).</summary>
public static class Detail
{
    public const byte None = 0, Asphalt = 1, Gravel = 2, Dirt = 3, Trail = 4, Rail = 5, Building = 6, Riverbed = 7, Paved = 8;
}

public sealed record PlaceName(string Name, string Type, P2 Pos);
/// <summary>A building on the map: Y is its ground line (floor), Obj the object placed for it.</summary>
public sealed record PlacedBuilding(ModelInfo Model, P2 Pos, double Heading, string Want, double Y, WrpObject? Obj = null);

/// <summary>Everything that makes up a generated map.</summary>
public sealed class World
{
    public required RealMapOptions Options { get; init; }
    public required MapLayout L { get; init; }
    public required LocalProjection Proj { get; init; }
    public required GridSpec HGrid { get; init; }
    public required GridSpec SGrid { get; init; }
    /// <summary>Heights (L.Grid²), row 0 south.</summary>
    public required float[] Heights { get; init; }
    /// <summary>Cover (low 4 bits) and detail (high 4 bits) per ground texture pixel, row 0 north.</summary>
    public required byte[] Cov { get; init; }
    /// <summary>Per-area colour variation (low 6 bits) and leaf type (high 2 bits: 1 needle, 2 broad).</summary>
    public required byte[] Tint { get; init; }
    public bool[] Sea { get; set; } = Array.Empty<bool>();
    /// <summary>Height samples a road or railway levelled (building pads leave them alone).</summary>
    public bool[] Locked { get; set; } = Array.Empty<bool>();
    public List<WrpObject> Objects { get; } = new();
    /// <summary>The trees and bushes this map is planted with.</summary>
    public Flora Flora { get; set; } = new();
    /// <summary>The satellite picture the ground's colours come from (null: colours from the land use only).</summary>
    public Imagery? Sat { get; set; }
    /// <summary>Things with loot spots that aren't buildings standing on a pad: car wrecks.</summary>
    public List<PlacedBuilding> LootExtras { get; } = new();
    public List<PlaceName> Names { get; } = new();
    public List<PlacedBuilding> Buildings { get; } = new();
    public List<(P2 Pos, double Heading, string Family)> RoadSpots { get; } = new();
    public List<P2> Spawns { get; } = new();
    public SortedDictionary<string, double> Stats { get; } = new();
    public List<string> Notes { get; } = new();

    public double H(double x, double z) => FloatGrid.Sample(Heights, L.Grid, L.Cell, x, z);
    public byte CoverAt(double x, double z) { int i = SIndex(x, z); return i < 0 ? Cover.Grass : (byte)(Cov[i] & 15); }
    public byte DetailAt(double x, double z) { int i = SIndex(x, z); return i < 0 ? Detail.None : (byte)(Cov[i] >> 4); }
    public int SIndex(double x, double z)
    {
        int c = SGrid.Col(x), r = SGrid.Row(z);
        return SGrid.Inside(c, r) ? SGrid.Index(c, r) : -1;
    }
    public void SetCover(int i, byte cover) => Cov[i] = (byte)((Cov[i] & 0xF0) | cover);
    public void SetDetail(int i, byte detail) => Cov[i] = (byte)((Cov[i] & 0x0F) | (detail << 4));
    public void Add(string stat, double n = 1) => Stats[stat] = (Stats.TryGetValue(stat, out var v) ? v : 0) + n;

    /// <summary>Slope (rise over run) at a place.</summary>
    public double Slope(double x, double z)
    {
        double d = L.Cell;
        double dx = (H(x + d, z) - H(x - d, z)) / (2 * d), dz = (H(x, z + d) - H(x, z - d)) / (2 * d);
        return Math.Sqrt(dx * dx + dz * dz);
    }

    public bool OnMap(P2 p, double margin = 0) => p.X >= margin && p.Z >= margin && p.X <= L.Size - margin && p.Z <= L.Size - margin;
}

/// <summary>Turns real heights and OpenStreetMap data into a DayZ map: ground, water, roads, buildings, trees and more.</summary>
public static partial class WorldGen
{
    public static World Build(RealMapOptions o, HeightSource hs, OsmData osm, IProgress<Progress>? progress = null, CancellationToken ct = default, Imagery? sat = null)
    {
        bool satTrees = sat != null && o.Forests && o.SatelliteTrees;
        var L = MapLayout.For(o.Size, o.HighDetail);
        var w = new World
        {
            Options = o, L = L, Proj = new LocalProjection(o.Lat, o.Lon, L.Size),
            HGrid = new GridSpec(L.Grid, L.Cell, northUp: false),
            SGrid = new GridSpec(L.SatPx, L.SatRes, northUp: true),
            Heights = new float[L.Grid * L.Grid],
            Cov = new byte[L.SatPx * L.SatPx],
            Tint = new byte[L.SatPx * L.SatPx],
        };
        w.Locked = new bool[w.Heights.Length];
        w.Flora = FloraFor(o);
        if (o.SatelliteColours) w.Sat = sat;
        if (w.Flora.Scanned > 0) w.Stats["kinds of trees and bushes"] = w.Flora.Conifers.Length + w.Flora.YoungConifers.Length + w.Flora.LeafTrees.Length + w.Flora.OrchardTrees.Length + w.Flora.Bushes.Length;
        string made = "";
        void Step(string text, double f)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new Progress("build", f, made.Length > 0 ? $"{text}   (just done: {made})" : text));
        }
        string N(double v) => v.ToString("#,0.#", System.Globalization.CultureInfo.InvariantCulture);
        string Got(string key, string what) => w.Stats.TryGetValue(key, out var v) ? $"{N(v)} {what}" : $"no {what}";
        int Lines(string tag) => osm.Lines.Count(l => l.Tags.ContainsKey(tag));
        int roads = Lines("highway"), rails = Lines("railway"), rivers = Lines("waterway");
        int houses = osm.Areas.Count(a => a.Tags.ContainsKey("building"));
        int cover = osm.Areas.Count(a => !a.Tags.ContainsKey("building"));

        Step($"Shaping the ground from the real heights ({N(L.Grid)} × {N(L.Grid)} points, every {L.Cell:0.#} m)", 0.02); Terrain(w, hs);
        made = w.Stats.TryGetValue("highest m", out var hi) ? $"ground from {w.Stats.GetValueOrDefault("lowest m"):0} m to {hi:0} m" : "the ground";
        Step($"Painting the ground: fields, forests, towns, sand and rock from {N(cover)} OpenStreetMap areas", 0.12); LandCover(w, osm);
        made = "the ground textures";
        if (satTrees) { Step("Woods from the satellite picture: where it shows trees OpenStreetMap hasn't drawn", 0.18); SatelliteWoods(w, sat!); }
        if (o.Water) { Step($"Lakes, the sea and {N(rivers)} rivers and streams: cutting water into the ground", 0.2); Water(w, osm); made = Got("rivers and streams km", "km of rivers") + ", " + Got("water surfaces", "water surfaces"); }
        Step($"Roads: laying {N(roads)} roads and paths from OpenStreetMap and flattening the ground under them", 0.3); Roads(w, osm);
        made = Got("road pieces", "road pieces");
        Step($"Railways: laying {N(rails)} railway lines", 0.42); Railways(w, osm);
        made = Got("railway km", "km of railway");
        if (o.Buildings) { Step($"Buildings: picking a DayZ building for each of {N(houses)} real buildings and placing it", 0.48); Buildings(w, osm, new Footprints()); made = Got("buildings placed", "buildings placed"); }
        Step("Steep ground: rock and cliff textures where the ground is steep", 0.6); Slopes(w);
        made = "rock on the steep ground";
        if (o.Forests) { Step("Forests and trees: planting trees, bushes and rocks in the forests and fields", 0.66); Vegetation(w, osm, ct); made = Got("trees", "trees") + ", " + Got("bushes", "bushes"); }
        if (satTrees) { Step("Trees from the satellite picture: tree rows, gardens and river banks", 0.8); SatelliteTrees(w, sat!); }
        if (o.Walls) { Step("Walls, fences and hedges along the real ones", 0.82); Walls(w, osm); made = Got("wall, fence and hedge pieces", "wall and fence pieces"); }
        if (o.Power) { Step("Power lines: poles along the real lines", 0.86); PowerLines(w, osm); made = Got("power poles", "power poles"); }
        Step("Place names and spawn points: naming towns and villages, picking where players start", 0.9); Names(w, osm); Spawns(w);
        made = Got("place names", "place names") + ", " + Got("spawn areas", "spawn areas");
        if (o.Buildings)
        {
            Step("Checking that every building stands on the ground", 0.97);
            int off = SettleBuildings(w);
            w.Stats["buildings checked on the ground"] = w.Buildings.Count;
            if (off > 0) { w.Stats["buildings taken off (would float or sink)"] = off; w.Notes.Add($"{off} buildings were left out: the ground under them couldn't be made level enough, so they would have floated or sunk."); }
        }
        for (int i = 0; i < w.Objects.Count; i++) w.Objects[i].Id = i;
        w.Stats["objects"] = w.Objects.Count;
        Step($"The world is ready: {N(w.Objects.Count)} objects", 1);
        return w;
    }

    // ------------------------------------------------------------------ heights
    private static void Terrain(World w, HeightSource hs)
    {
        var L = w.L; var g = w.HGrid; double k = Math.Clamp(w.Options.HeightScale, 0.25, 4);
        Parallel.For(0, L.Grid, r =>
        {
            double z = g.Z(r);
            for (int c = 0; c < L.Grid; c++)
            {
                var (lat, lon) = w.Proj.ToLatLon(g.X(c), z);
                var h = hs.At(lat, lon);
                w.Heights[r * L.Grid + c] = (float)(h > 0 ? h * k : h);
            }
        });
        // the height data has a little noise; one light blur makes slopes smooth without losing hills
        var smooth = FloatGrid.Blur(w.Heights, L.Grid, 1, 1);
        Array.Copy(smooth, w.Heights, smooth.Length);

        // sea: low ground joined to the map edge. Everything else stays above the sea (DayZ's sea is everywhere at 0 m).
        var sea = new bool[w.Heights.Length];
        var q = new Queue<int>();
        void Seed(int i) { if (!sea[i] && w.Heights[i] < 0.3f) { sea[i] = true; q.Enqueue(i); } }
        for (int i = 0; i < L.Grid; i++) { Seed(i); Seed((L.Grid - 1) * L.Grid + i); Seed(i * L.Grid); Seed(i * L.Grid + L.Grid - 1); }
        while (q.Count > 0)
        {
            int i = q.Dequeue(), c = i % L.Grid, r = i / L.Grid;
            if (c > 0) Seed(i - 1);
            if (c < L.Grid - 1) Seed(i + 1);
            if (r > 0) Seed(i - L.Grid);
            if (r < L.Grid - 1) Seed(i + L.Grid);
        }
        int seaCells = 0;
        for (int i = 0; i < sea.Length; i++)
        {
            if (sea[i]) { seaCells++; if (w.Heights[i] > -1.2f) w.Heights[i] = -1.2f + (w.Heights[i] + 1.2f) * 0.25f; } // keep shallow water visibly under the sea
            else if (w.Heights[i] < 0.6f) w.Heights[i] = 0.6f;
        }
        w.Sea = sea;
        w.Stats["sea %"] = Math.Round(100.0 * seaCells / sea.Length, 1);
        float min = float.MaxValue, max = float.MinValue;
        foreach (var h in w.Heights) { min = Math.Min(min, h); max = Math.Max(max, h); }
        w.Stats["lowest m"] = Math.Round(min, 1); w.Stats["highest m"] = Math.Round(max, 1);
        if (hs.MissingTiles > 0) w.Notes.Add($"{hs.MissingTiles} height tiles were missing; those parts are flat.");
    }

    // ------------------------------------------------------------------ land cover
    private static readonly (string Key, string Value, byte Cover, int Order)[] CoverRules =
    {
        ("landuse", "farmland", Cover.Farm, 1), ("landuse", "meadow", Cover.Meadow, 1), ("landuse", "grass", Cover.Meadow, 1),
        ("landuse", "village_green", Cover.Meadow, 2), ("landuse", "recreation_ground", Cover.Meadow, 2), ("landuse", "greenfield", Cover.Meadow, 1),
        ("landuse", "cemetery", Cover.Meadow, 3), ("landuse", "religious", Cover.Meadow, 3), ("natural", "grassland", Cover.Meadow, 1),
        ("natural", "fell", Cover.Meadow, 1), ("natural", "heath", Cover.Scrub, 2), ("leisure", "park", Cover.Meadow, 3),
        ("leisure", "garden", Cover.Meadow, 3), ("leisure", "pitch", Cover.Meadow, 4), ("leisure", "golf_course", Cover.Meadow, 2),
        ("leisure", "playground", Cover.Meadow, 4), ("leisure", "common", Cover.Meadow, 2),
        ("landuse", "residential", Cover.Residential, 2), ("landuse", "commercial", Cover.Commercial, 2), ("landuse", "retail", Cover.Commercial, 2),
        ("landuse", "industrial", Cover.Industrial, 2), ("landuse", "railway", Cover.Industrial, 2), ("landuse", "construction", Cover.Industrial, 2),
        ("landuse", "brownfield", Cover.Industrial, 2), ("landuse", "garages", Cover.Industrial, 3), ("landuse", "depot", Cover.Industrial, 2),
        ("landuse", "port", Cover.Industrial, 2), ("landuse", "military", Cover.Military, 2), ("landuse", "farmyard", Cover.Farmyard, 3),
        ("landuse", "orchard", Cover.Orchard, 3), ("landuse", "vineyard", Cover.Orchard, 3), ("landuse", "plant_nursery", Cover.Orchard, 3),
        ("landuse", "allotments", Cover.Orchard, 3),
        ("landuse", "forest", Cover.Forest, 4), ("natural", "wood", Cover.Forest, 4), ("natural", "scrub", Cover.Scrub, 4),
        ("natural", "wetland", Cover.Wetland, 4),
        ("natural", "beach", Cover.Sand, 5), ("natural", "sand", Cover.Sand, 5), ("natural", "dune", Cover.Sand, 5), ("natural", "shingle", Cover.Sand, 5),
        ("natural", "bare_rock", Cover.Rock, 5), ("natural", "scree", Cover.Rock, 5), ("natural", "rock", Cover.Rock, 5), ("natural", "cliff", Cover.Rock, 5),
        ("landuse", "quarry", Cover.Rock, 5), ("landuse", "landfill", Cover.Sand, 5), ("natural", "glacier", Cover.Rock, 5),
    };

    private static byte? CoverOf(OsmArea a, out int order)
    {
        foreach (var (k, v, c, o) in CoverRules)
            if (a.Tags.TryGetValue(k, out var x) && x == v) { order = o; return c; }
        order = 0;
        return null;
    }

    private static void LandCover(World w, OsmData osm)
    {
        var areas = new List<(OsmArea A, byte C, int Order, double Area)>();
        foreach (var a in osm.Areas)
            if (CoverOf(a, out var ord) is byte c) areas.Add((a, c, ord, a.Area));
        // paint broad, low-priority areas first so smaller and more specific ones win
        foreach (var (a, c, _, _) in areas.OrderBy(x => x.Order).ThenByDescending(x => x.Area))
        {
            byte leaf = a.Tag("leaf_type") switch { "needleleaved" => 1, "broadleaved" => 2, _ => 0 };
            byte tint = (byte)(Noise.Hash((int)(a.Id & 0x7FFFFFFF), (int)(a.Id >> 31), 7) & 63);
            w.SGrid.Fill(Rings(a), (col, row) =>
            {
                int i = w.SGrid.Index(col, row);
                w.SetCover(i, c);
                w.Tint[i] = (byte)(tint | (leaf << 6));
            });
        }
        // paved places
        foreach (var a in osm.Areas)
        {
            bool paved = a.Tag("amenity") == "parking" || a.Tag("highway") is "pedestrian" or "footway" or "service" || a.Tag("place") == "square"
                || a.Tag("aeroway") is "apron" or "runway" or "taxiway" or "helipad" || a.Tag("leisure") == "track";
            if (paved) w.SGrid.Fill(Rings(a), (c, r) => w.SetDetail(w.SGrid.Index(c, r), Detail.Paved));
        }
        // the sea from the height map
        var hs = w.HGrid; var sg = w.SGrid;
        Parallel.For(0, sg.N, r =>
        {
            double z = sg.Z(r);
            for (int c = 0; c < sg.N; c++)
            {
                int hc = Math.Clamp((int)Math.Round(sg.X(c) / hs.Cell), 0, hs.N - 1), hr = Math.Clamp((int)Math.Round(z / hs.Cell), 0, hs.N - 1);
                if (w.Sea[hr * hs.N + hc]) w.SetCover(r * sg.N + c, Cover.Sea);
            }
        });
    }

    internal static List<IReadOnlyList<P2>> Rings(OsmArea a)
    {
        var l = new List<IReadOnlyList<P2>>(a.Outer.Count + a.Inner.Count);
        l.AddRange(a.Outer); l.AddRange(a.Inner);
        return l;
    }

    // ------------------------------------------------------------------ steep ground
    private static void Slopes(World w)
    {
        var sg = w.SGrid;
        Parallel.For(0, sg.N, r =>
        {
            double z = sg.Z(r);
            for (int c = 0; c < sg.N; c += 1)
            {
                int i = r * sg.N + c;
                byte cov = (byte)(w.Cov[i] & 15);
                if (cov is Cover.Sea or Cover.Water || (w.Cov[i] >> 4) != Detail.None) continue;
                if (w.Slope(sg.X(c), z) > 0.9) w.SetCover(i, Cover.Rock); // steeper than about 42°
            }
        });
    }
}
