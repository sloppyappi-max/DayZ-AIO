using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using DayZModMaker.Core;
using DayZModMaker.Core.RealMap;

namespace DayZModMaker.Core.Tests;

/// <summary>
/// The real-world map maker on made-up data: a small hilly square with a village, a road, a track, woods and a lake.
/// One class, so the tests that change the known DayZ buildings don't run at the same time as the others.
/// </summary>
public class RealMapTests
{
    private const double Lat = 46.3683, Lon = 14.1146;
    private const int Size = 2560;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ---------------------------------------------------------------- made-up real world
    /// <summary>Terrain tiles (terrarium) with gentle hills around 450 m covering the map.</summary>
    private static HeightSource Hills(LocalProjection proj, int zoom = 12)
    {
        var (s, w, n, e) = proj.Bounds(400);
        var (x0, y0) = WebMercator.Tile(n, w, zoom);
        var (x1, y1) = WebMercator.Tile(s, e, zoom);
        var tiles = new Dictionary<(int, int), Image8?>();
        for (int ty = (int)y0; ty <= (int)y1; ty++)
            for (int tx = (int)x0; tx <= (int)x1; tx++)
            {
                var img = new Image8(256, 256, 3);
                for (int y = 0; y < 256; y++)
                    for (int x = 0; x < 256; x++)
                    {
                        double gx = tx * 256 + x, gy = ty * 256 + y;
                        double h = 450 + 25 * Math.Sin(gx / 37.0) + 18 * Math.Cos(gy / 51.0);
                        double v = h + 32768;
                        img.Set(x, y, (byte)(v / 256), (byte)(v % 256), (byte)((v - Math.Floor(v)) * 256));
                    }
                tiles[(tx, ty)] = img;
            }
        return new HeightSource(zoom, tiles);
    }

    private static string Village(LocalProjection proj)
    {
        var els = new List<object>();
        long id = 1;
        object Pt(double x, double z) { var (la, lo) = proj.ToLatLon(x, z); return new { lat = la, lon = lo }; }
        void Way(Dictionary<string, string> tags, params (double X, double Z)[] pts) =>
            els.Add(new { type = "way", id = id++, tags, geometry = pts.Select(p => Pt(p.X, p.Z)).ToArray() });
        (double, double)[] Rect(double cx, double cz, double w, double h) =>
            new[] { (cx - w / 2, cz - h / 2), (cx + w / 2, cz - h / 2), (cx + w / 2, cz + h / 2), (cx - w / 2, cz + h / 2), (cx - w / 2, cz - h / 2) };

        Way(new() { ["highway"] = "residential", ["name"] = "Main street" }, (200, 1280), (900, 1290), (1600, 1270), (2360, 1280));
        Way(new() { ["highway"] = "track" }, (1300, 300), (1310, 900), (1290, 1600), (1300, 2300));
        Way(new() { ["landuse"] = "residential" }, Rect(1000, 1280, 900, 260));
        for (int i = 0; i < 12; i++)
        {
            double x = 640 + i * 60;
            Way(new() { ["building"] = "house" }, Rect(x, 1240, 11, 9));
            Way(new() { ["building"] = i % 3 == 0 ? "garage" : "house" }, Rect(x + 15, 1322, 9, 8));
        }
        Way(new() { ["landuse"] = "forest" }, Rect(1900, 1950, 700, 600));
        Way(new() { ["natural"] = "water" }, Rect(600, 600, 300, 200));
        Way(new() { ["landuse"] = "farmland" }, Rect(1900, 600, 600, 500));
        var (pla, plo) = proj.ToLatLon(1000, 1300);
        els.Add(new { type = "node", id = id++, lat = pla, lon = plo, tags = new Dictionary<string, string> { ["place"] = "village", ["name"] = "Testvas" } });
        return JsonSerializer.Serialize(new { version = 0.6, elements = els });
    }

    private static World MakeWorld(string name = "TestMap")
    {
        var proj = new LocalProjection(Lat, Lon, Size);
        var o = new RealMapOptions { Name = name, Title = "Test \"village\"", Lat = Lat, Lon = Lon, Size = Size };
        return WorldGen.Build(o, Hills(proj), OsmData.Parse(Village(proj), proj));
    }

    // ---------------------------------------------------------------- tests
    [Fact]
    public void MakesTheWorldFromRealData()
    {
        var w = MakeWorld();
        Assert.True(w.Buildings.Count >= 12, $"buildings: {w.Buildings.Count}");
        Assert.Contains(w.Objects, o => o.Model.Contains(@"\roads\", StringComparison.OrdinalIgnoreCase));
        Assert.True(w.Stats["trees"] > 100);
        Assert.NotEmpty(w.RoadSpots);
        Assert.NotEmpty(w.Spawns);
        Assert.DoesNotContain(w.Objects, o => o.Matrix.Any(f => !float.IsFinite(f)));
        // the same settings make the same map
        var again = MakeWorld();
        Assert.Equal(w.Objects.Count, again.Objects.Count);
        Assert.Equal(w.Buildings.Select(b => b.Model.Path), again.Buildings.Select(b => b.Model.Path));
    }

    [Fact]
    public void WritesTheTerrainMod()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        var output = TerrainWriter.Write(w, t.Path);
        var src = Path.Combine(t.Path, "source", "TestMap");
        var config = File.ReadAllText(Path.Combine(src, "config.cpp"));
        Assert.Contains("class CfgWorlds", config);
        Assert.Contains("class TestMap: CAWorld", config.Replace("class TestMap : CAWorld", "class TestMap: CAWorld"));
        Assert.Contains(@"navmeshName = ""TestMap\navmesh\testmap.nm"";", config);
        Assert.Contains("description = \"Test 'village'\";", config); // quotes in the title can't break the config
        Assert.True(File.Exists(Path.Combine(src, MapPacker.Marker)));
        Assert.True(File.Exists(Path.Combine(t.Path, "preview.png")));

        using (var fs = File.OpenRead(output.WrpPath))
        {
            var back = WrpFile.Read(fs);
            Assert.Equal(w.L.Land, back.LandX);
            Assert.Equal(w.Objects.Count, back.Objects.Count);
            Assert.Equal(output.Materials, back.Materials.Count);
        }
        // every material's textures are in the list to convert, and the list can be found again from the files
        var again = TerrainWriter.TexturesIn(t.Path, "TestMap").Select(x => x.Paa).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Equal(output.Textures.Select(x => x.Paa.Replace('/', '\\')).OrderBy(x => x, StringComparer.Ordinal).ToList(), again);
        foreach (var rvmat in Directory.GetFiles(Path.Combine(src, "data", "layers"), "*.rvmat"))
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(rvmat), @"texture\s*=\s*""(TestMap\\[^""]+)"""))
                Assert.Contains(m.Groups[1].Value, again);
        Assert.All(output.Textures, x => Assert.True(File.Exists(x.Png), x.Png));
    }

    [Fact]
    public void WritesTheMissionFromTheServersOwn()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        var baseMission = Path.Combine(t.Path, "dayzOffline.chernarusplus");
        Directory.CreateDirectory(Path.Combine(baseMission, "storage_1", "data"));
        Directory.CreateDirectory(Path.Combine(baseMission, "env"));
        Directory.CreateDirectory(Path.Combine(baseMission, "db"));
        File.WriteAllText(Path.Combine(baseMission, "storage_1", "data", "events.bin"), "saved world");
        File.WriteAllText(Path.Combine(baseMission, "areaflags.map"), "tiers");
        File.WriteAllText(Path.Combine(baseMission, "init.c"), "void main() {}");
        File.WriteAllText(Path.Combine(baseMission, "db", "types.xml"), "<types></types>");
        File.WriteAllText(Path.Combine(baseMission, "mapgroupcluster01.xml"), "<map><group name=\"Land_Tree\" pos=\"1 2 3\"/></map>");
        File.WriteAllText(Path.Combine(baseMission, "cfgEffectArea.json"), "{\"Areas\":[{\"AreaName\":\"Chernarus\"}]}");
        var houses = string.Join("", w.Buildings.Select(b => Path.GetFileNameWithoutExtension(b.Model.Path.Replace('\\', '/'))).Distinct().Take(3).Select(f => $"<group name=\"Land_{f}\" lootmax=\"5\"><usage name=\"Town\"/></group>"));
        File.WriteAllText(Path.Combine(baseMission, "mapgroupproto.xml"), $"<prototype>{houses}</prototype>");
        File.WriteAllText(Path.Combine(baseMission, "cfgplayerspawnpoints.xml"),
            "<?xml version=\"1.0\"?><playerspawnpoints><fresh><generator_posbubbles><pos x=\"1\" z=\"2\"/></generator_posbubbles></fresh><hop><generator_posbubbles/></hop></playerspawnpoints>");
        File.WriteAllText(Path.Combine(baseMission, "cfgeventspawns.xml"),
            "<?xml version=\"1.0\"?><eventposdef>" +
            "<event name=\"VehicleCivilianSedan\">" + string.Concat(Enumerable.Range(0, 9).Select(i => $"<pos x=\"{i}\" z=\"1\" a=\"0\"/>")) + "</event>" +
            "<event name=\"VehicleBoat\"><pos x=\"5\" z=\"5\" a=\"0\"/></event>" +
            "<event name=\"StaticTrain\"><pos x=\"5\" z=\"5\" a=\"0\" group=\"Train\"/></event>" +
            "<event name=\"StaticHeliCrash\">" + string.Concat(Enumerable.Range(0, 12).Select(i => $"<pos x=\"{i}\" z=\"3\" a=\"-1\"/>")) + "</event>" +
            "<event name=\"InfectedCity\"/></eventposdef>");
        File.WriteAllText(Path.Combine(baseMission, "env", "zombie_territories.xml"),
            "<territory-type><territory color=\"1\"><zone name=\"InfectedVillage\" smin=\"0\" smax=\"0\" dmin=\"1\" dmax=\"3\" x=\"1\" z=\"1\" r=\"50\"/></territory></territory-type>");
        File.WriteAllText(Path.Combine(baseMission, "env", "cattle_territories.xml"),
            "<territory-type>" + string.Concat(Enumerable.Range(0, 40).Select(i => $"<territory color=\"2\"><zone name=\"Graze\" smin=\"0\" smax=\"0\" dmin=\"2\" dmax=\"4\" x=\"{i}\" z=\"1\" r=\"60\"/><zone name=\"Rest\" smin=\"0\" smax=\"0\" dmin=\"1\" dmax=\"2\" x=\"{i}\" z=\"1\" r=\"40\"/></territory>")) + "</territory-type>");

        var outDir = Path.Combine(t.Path, "out", MissionWriter.MissionName("TestMap"));
        Assert.EndsWith("dayzOffline.testmap", outDir);
        var log = MissionWriter.Write(w, baseMission, outDir, LootTiers.Make(w));
        Assert.NotEmpty(log);

        Assert.False(Directory.Exists(Path.Combine(outDir, "storage_1")));
        Assert.True(new FileInfo(Path.Combine(outDir, "areaflags.map")).Length > 1_000_000); // the map's own, not Chernarus'

        Assert.Contains(log, l => l.StartsWith("Loot tiers"));
        Assert.True(File.Exists(Path.Combine(outDir, "db", "types.xml")));
        Assert.DoesNotContain("Land_Tree", File.ReadAllText(Path.Combine(outDir, "mapgroupcluster01.xml")));
        Assert.DoesNotContain("Chernarus", File.ReadAllText(Path.Combine(outDir, "cfgEffectArea.json")));

        var pos = XDocument.Load(Path.Combine(outDir, "mapgrouppos.xml"));
        var groups = pos.Root!.Elements("group").ToList();
        Assert.True(groups.Count > 0, string.Join(" | ", log));
        foreach (var g in groups)
        {
            var p = ((string)g.Attribute("pos")!).Split(' ').Select(v => double.Parse(v, Inv)).ToArray();
            Assert.InRange(p[0], 0, Size); Assert.InRange(p[2], 0, Size);
            Assert.InRange(double.Parse((string)g.Attribute("a")!, Inv), -180, 180);
        }

        var spawns = XDocument.Load(Path.Combine(outDir, "cfgplayerspawnpoints.xml"));
        foreach (var bubbles in spawns.Descendants("generator_posbubbles"))
        {
            Assert.NotEmpty(bubbles.Elements("group"));
            Assert.Empty(bubbles.Elements("pos")); // Chernarus' own spots are gone
        }

        var ev = XDocument.Load(Path.Combine(outDir, "cfgeventspawns.xml")).Root!.Elements("event").ToDictionary(e => (string)e.Attribute("name")!);
        Assert.NotEmpty(ev["VehicleCivilianSedan"].Elements("pos"));
        Assert.All(ev["VehicleCivilianSedan"].Elements("pos"), p => Assert.InRange(double.Parse((string)p.Attribute("x")!, Inv), 0, Size));
        Assert.Empty(ev["VehicleBoat"].Elements("pos"));
        Assert.Empty(ev["StaticTrain"].Elements("pos"));

        var zombies = XDocument.Load(Path.Combine(outDir, "env", "zombie_territories.xml"));
        Assert.NotEmpty(zombies.Root!.Elements("territory"));
        var cattle = XDocument.Load(Path.Combine(outDir, "env", "cattle_territories.xml")).Root!.Elements("territory").Count();
        Assert.InRange(cattle, 0, 2); // 40 herds on Chernarus are one or two on a map this small
    }

    [Fact]
    public void WorksOutAndWritesTheLootTiers()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        var z = LootTiers.Make(w);
        Assert.Equal(Size, z.Size);
        int Zone(double x, double zz) => Math.Min(LootTiers.N - 1, (int)((Size - zz) / z.Cell)) * LootTiers.N + Math.Min(LootTiers.N - 1, (int)(x / z.Cell));
        Assert.NotEqual(0, z.Usage[Zone(1900, 1950)] & LootTiers.Hunting); // the forest
        Assert.NotEqual(0, z.Usage[Zone(1900, 600)] & LootTiers.Farm);
        Assert.NotEqual(0, z.Usage[Zone(1000, 1280)] & LootTiers.Village); // houses, and no town nearby

        // nearest the spawns is Tier 1, the farthest land Tier 3
        var s = new LootTiers.Settings();
        var tiers = LootTiers.Tiers(z, s);
        var spawn = w.Spawns[0] + new P2(1.1, 1.1); // off the cell edges
        Assert.Equal(1, tiers[Zone(spawn.X, spawn.Z)]);
        int far = Enumerable.Range(0, z.Score.Length).Where(i => z.Score[i] < 255).MaxBy(i => z.Score[i]);
        Assert.Equal(3, tiers[far]);
        var shares = LootTiers.Shares(z, tiers);
        Assert.InRange(shares[1], 25, 35);
        Assert.InRange(shares[1] + shares[2] + shares[3] + shares[4], 99.5, 100.5);

        // painting wins
        z.Paint[Zone(1200, 1200)] = 4;
        z.Paint[Zone(spawn.X, spawn.Z)] = LootTiers.NoLoot;
        tiers = LootTiers.Tiers(z, s);
        Assert.Equal(4, tiers[Zone(1200, 1200)]);
        Assert.Equal(0, tiers[Zone(spawn.X, spawn.Z)]);

        // the map's own copy
        var dat = Path.Combine(t.Path, "map", LootTiers.DataFile);
        LootTiers.Save(dat, z);
        var back = LootTiers.Load(dat)!;
        Assert.Equal(z.Score, back.Score); Assert.Equal(z.Usage, back.Usage); Assert.Equal(z.Paint, back.Paint);

        // areaflags.map with DayZ's flag order: 17 usage flags in 32 bits, 5 tiers in a byte
        var mission = Path.Combine(t.Path, "mission");
        Directory.CreateDirectory(mission);
        string Limits(params string[] values) => "<lists><usageflags>" + string.Concat(new[] { "Military", "Police", "Medic", "Firefighter", "Industrial", "Farm", "Coast", "Town", "Village", "Hunting", "Office", "School", "Prison", "Lunapark", "SeasonalEvent", "ContaminatedArea", "Historical" }.Select(u => $"<usage name=\"{u}\"/>")) +
            "</usageflags><valueflags>" + string.Concat(values.Select(v => $"<value name=\"{v}\"/>")) + "</valueflags></lists>";
        File.WriteAllText(Path.Combine(mission, "cfglimitsdefinition.xml"), Limits("Tier1", "Tier2", "Tier3", "Tier4", "Unique"));
        LootTiers.WriteFlags(mission, z, s);
        var file = Path.Combine(mission, LootTiers.FlagsFile);
        const long cells = 4096L * 4096;
        Assert.Equal(24 + cells * 4 + cells, new FileInfo(file).Length);
        using (var br = new BinaryReader(File.OpenRead(file)))
            Assert.Equal(new uint[] { 4096, 4096, (uint)Size, (uint)Size, 32, 0 }, Enumerable.Range(0, 6).Select(_ => br.ReadUInt32()).ToArray());
        Assert.Equal(8u, LootTiers.ReadCell(file, 1200, 1200).Value & 8u); // Tier4 is the 4th value flag
        Assert.Equal(0u, LootTiers.ReadCell(file, spawn.X, spawn.Z).Value);
        Assert.Equal(1u << 9, LootTiers.ReadCell(file, 1900, 1950).Usage & (1u << 9)); // Hunting is the 10th usage flag
        Assert.Equal(1u << 5, LootTiers.ReadCell(file, 1900, 600).Usage & (1u << 5)); // Farm
        var farX = (far % LootTiers.N + 0.5) * z.Cell; var farZ = Size - (far / LootTiers.N + 0.5) * z.Cell;
        Assert.Equal(4u, LootTiers.ReadCell(file, farX, farZ).Value & 4u); // Tier3

        // a mission with four tiers: two cells to a byte
        File.WriteAllText(Path.Combine(mission, "cfglimitsdefinition.xml"), Limits("Tier1", "Tier2", "Tier3", "Unique"));
        LootTiers.WriteFlags(mission, z, s);
        Assert.Equal(24 + cells * 4 + cells / 2, new FileInfo(file).Length);
        Assert.Equal(4u, LootTiers.ReadCell(file, farX, farZ).Value & 4u);
    }

    [Fact]
    public void DrawsTierBoundariesByDistanceAndTierZones()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        var z = LootTiers.Make(w);
        int Zone(double x, double zz) => Math.Min(LootTiers.N - 1, (int)((Size - zz) / z.Cell)) * LootTiers.N + Math.Min(LootTiers.N - 1, (int)(x / z.Cell));
        Assert.NotNull(z.Coast); Assert.NotNull(z.Spawn);
        var spawn = w.Spawns[0] + new P2(1.1, 1.1);
        Assert.InRange(z.Spawn![Zone(spawn.X, spawn.Z)], 0, (int)Math.Ceiling(z.Cell));

        // by distance from the spawns: Tier 1 up to 300 m, Tier 2 up to 900 m, Tier 3 beyond, Tier 4 from 1400 m
        var s = new LootTiers.Settings { Mode = LootTiers.BySpawns, Dist1 = 300, Dist2 = 900, Dist4 = 1400, MilitaryTier4 = false };
        var tiers = LootTiers.Tiers(z, s);
        for (int i = 0; i < tiers.Length; i++)
        {
            if ((z.Usage[i] & LootTiers.Sea) != 0) continue;
            int d = z.Spawn[i];
            Assert.Equal(d < 300 ? 1 : d < 900 ? 2 : d < 1400 ? 3 : 4, tiers[i]);
        }
        // the boundaries stay in order however they are typed
        var c = new LootTiers.Settings { Mode = "spawns", Dist1 = 2000, Dist2 = 500, Dist4 = -5 }.Clamped();
        Assert.Equal((2000, 2000, 0), (c.Dist1, c.Dist2, c.Dist4));
        Assert.Equal(LootTiers.ByShare, new LootTiers.Settings { Mode = "nonsense" }.Clamped().Mode);

        // a tier zone (a square around 1200 / 1200) covers the worked-out tiers; painting still wins over it
        s.Regions.Add(new LootTiers.Region { Name = "Base", Tier = 4, Points = new() { 1000, 1000, 1400, 1000, 1400, 1400, 1000, 1400 } });
        s.Regions.Add(new LootTiers.Region { Name = "Off", Tier = 1, On = false, Points = new() { 0, 0, 2560, 0, 2560, 2560 } });
        tiers = LootTiers.Tiers(z, s);
        Assert.Equal(4, tiers[Zone(1200, 1200)]);
        Assert.Equal(4, tiers[Zone(1010, 1390)]);
        int outside = z.Spawn[Zone(900, 1200)]; // just outside the zone: still by distance
        Assert.Equal(outside < 300 ? 1 : outside < 900 ? 2 : outside < 1400 ? 3 : 4, tiers[Zone(900, 1200)]);
        z.Paint[Zone(1200, 1200)] = 2;
        Assert.Equal(2, LootTiers.Tiers(z, s)[Zone(1200, 1200)]);
        // a later zone covers an earlier one; "no loot" zones clear the tier
        s.Regions.Add(new LootTiers.Region { Tier = LootTiers.NoLoot, Points = new() { 1100, 1100, 1300, 1100, 1300, 1300, 1100, 1300 } });
        Assert.Equal(0, LootTiers.Tiers(z, s)[Zone(1150, 1150)]);
        // bad zones are dropped or tidied
        var bad = new LootTiers.Settings { Regions = { new() { Points = new() { 1, 2, 3 } }, new() { Tier = 9, Name = new string('x', 99), Points = new() { 0, 0, 10, 0, 10, 10, double.NaN } } } }.Clamped();
        Assert.Single(bad.Regions);
        Assert.Equal((LootTiers.NoLoot, 60, 6), (bad.Regions[0].Tier, bad.Regions[0].Name.Length, bad.Regions[0].Points.Count));

        // distances are kept in the map's own copy; an older copy (version 1) still opens, without them
        var dat = Path.Combine(t.Path, LootTiers.DataFile);
        LootTiers.Save(dat, z);
        var back = LootTiers.Load(dat)!;
        Assert.Equal(z.Coast, back.Coast); Assert.Equal(z.Spawn, back.Spawn); Assert.Equal(z.Paint, back.Paint);
        LootTiers.Save(dat, new LootTiers.Zones { Size = z.Size, Score = z.Score, Usage = z.Usage, Paint = z.Paint });
        var old = LootTiers.Load(dat)!;
        Assert.Null(old.Coast);
        // without distances, a distance mode falls back to shares of the land
        Assert.Equal(LootTiers.Tiers(old, new LootTiers.Settings()), LootTiers.Tiers(old, new LootTiers.Settings { Mode = LootTiers.ByCoast }));
        Assert.Equal(z.Coast!.Length * 2, Convert.FromBase64String(LootTiers.DistBase64(z.Coast)).Length);
        Assert.Equal("", LootTiers.DistBase64(null));

        // the loot buildings of a mission, as zone cells
        var pos = Path.Combine(Path.GetTempPath(), "dzmm_pos_" + Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(pos, "<?xml version=\"1.0\"?>\r\n<map>\r\n    <group name=\"Land_House\" pos=\"100.5 30.2 50.25\" rpy=\"0 0 0\" a=\"0\" />\r\n" +
            "    <group name=\"Land_Barn\" pos=\"2047.9 12 2047.9\" rpy=\"0 0 0\" a=\"0\" />\r\n    <group name=\"Off\" pos=\"-5 0 10\" />\r\n    <group name=\"Bad\" pos=\"x y z\" />\r\n</map>\r\n");
        try
        {
            var cellsOf = LootTiers.BuildingCells(pos, 2048); // 4 m cells
            Assert.Equal(new[] { (int)((2048 - 50.25) / 4) * LootTiers.N + 25, 0 * LootTiers.N + 511 }, cellsOf);
            Assert.Empty(LootTiers.BuildingCells(pos + ".missing", 2048));
        }
        finally { File.Delete(pos); }
    }

    [Fact]
    public void SetsUpTheNavmeshServerAndTakesTheSavedMesh()
    {
        using var t = new TempDir();
        var game = Path.Combine(t.Path, "DayZ");
        Directory.CreateDirectory(game);
        File.WriteAllText(Path.Combine(game, NavMesh.DiagExe), "");
        Assert.Equal(Path.Combine(game, NavMesh.DiagExe), NavMesh.FindDiag(game));
        Assert.Null(NavMesh.FindDiag(t.Path));

        // an empty mission and a config that loads it
        Assert.Equal(NavMesh.ConfigFile, NavMesh.Prepare(game, "TestMap"));
        var init = File.ReadAllText(Path.Combine(game, "mpmissions", "empty.testmap", "init.c"));
        Assert.Contains("void main()", init);
        Assert.Single(Directory.GetFiles(Path.Combine(game, "mpmissions", "empty.testmap")));
        var cfg = File.ReadAllText(Path.Combine(game, NavMesh.ConfigFile));
        Assert.Equal("\"empty.testmap\"", ConfigPatcher.GetCfgValue(cfg, "template"));
        var args = NavMesh.ServerArgs("TestMap");
        Assert.Contains("-server", args);
        Assert.Contains("\"-mod=@TestMap\"", args);
        Assert.Contains($"-config={NavMesh.ConfigFile}", args);
        Assert.Contains($"-port={NavMesh.Port}", args);
        NavMesh.Clean(game, "TestMap");
        Assert.False(Directory.Exists(Path.Combine(game, "mpmissions")));
        Assert.False(File.Exists(Path.Combine(game, NavMesh.ConfigFile)));
        Assert.True(File.Exists(Path.Combine(game, NavMesh.DiagExe)));

        // DayZ Tools' NavMeshGenerator, wherever it is under Bin
        var tools = Path.Combine(t.Path, "DayZ Tools");
        Directory.CreateDirectory(Path.Combine(tools, "Bin", "NavMeshTool"));
        Assert.Null(NavMesh.FindGenerator(tools));
        File.WriteAllText(Path.Combine(tools, "Bin", "NavMeshTool", "NavMeshGenerator.exe"), "");
        Assert.EndsWith("NavMeshGenerator.exe", NavMesh.FindGenerator(tools));

        // the newest .nm saved since the job started goes into the map's source
        var docs = Path.Combine(t.Path, "Documents");
        Directory.CreateDirectory(docs);
        var since = DateTime.Now.AddMinutes(-1);
        File.WriteAllBytes(Path.Combine(docs, "old.nm"), new byte[100]);
        File.SetLastWriteTime(Path.Combine(docs, "old.nm"), since.AddMinutes(-5));
        Assert.Null(NavMesh.FindSaved(new[] { docs, Path.Combine(t.Path, "nowhere") }, since));
        File.WriteAllBytes(Path.Combine(docs, "testmap.nm"), new byte[4096]);
        var saved = NavMesh.FindSaved(new[] { docs }, since);
        Assert.EndsWith("testmap.nm", saved);
        var work = Path.Combine(t.Path, "work");
        var drive = Path.Combine(t.Path, "P") + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(Path.Combine(drive, "TestMap"));
        var log = NavMesh.Install(saved!, work, "TestMap", drive);
        Assert.Single(log);
        Assert.Equal(4096, new FileInfo(NavMesh.InSource(work, "TestMap")).Length);
        Assert.Equal(4096, new FileInfo(NavMesh.OnWorkDrive("TestMap", drive)).Length);
        File.WriteAllBytes(Path.Combine(docs, "empty.nm"), Array.Empty<byte>());
        Assert.Throws<InvalidDataException>(() => NavMesh.Install(Path.Combine(docs, "empty.nm"), work, "TestMap", drive));
    }

    [Fact]
    public void ReadsTheBuildingScan()
    {
        var text = "DZMM_BUILDINGS 1 5\r\n" +
                   "Land_House_1W01|DZ\\structures\\residential\\houses\\house_1w01.p3d|-4.5 -2.1 -6|4.5 5.9 6|-4.4 -2 -5.9|4.4 5.8 5.9\r\n" +
                   "Land_Pipe_Big|dz\\structures\\industrial\\pipes\\pipe_big_18m.p3d|-1 -1 -9|1 1 9\r\n" +
                   "Land_Broken|dz\\structures\\x\\broken.p3d|none\r\n" +
                   "Land_Bad|dz\\structures\\x\\bad.p3d|nan 0 0|1 1 1\r\n" +
                   "NotABuilding|dz\\x.p3d|0 0 0|1 1 1\r\n";
        Assert.False(BuildingScan.Complete(text));
        Assert.True(BuildingScan.Complete(text + "END\r\n"));
        var list = BuildingScan.Parse(text);
        Assert.Equal(2, list.Count);
        Assert.Equal(@"dz\structures\residential\houses\house_1w01.p3d", list[0].Model);
        Assert.Equal(-6, list[0].MinZ);
        Assert.Equal(@"dz\structures\x\house.p3d", BuildingScan.NormModel("/DZ/Structures/X/House"));
        var models = BuildingScan.Models(list);
        var house = Assert.Single(models); // the pipe is a part, not a building
        Assert.Equal(9, house.SizeX);
        Assert.Equal(8, house.Height);

        try
        {
            BuildingScan.Apply(list);
            Assert.Equal(1, DayZModels.MeasuredCount);
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Land_House_1W01"] = "Land_House_1W01" };
            Assert.Equal("Land_House_1W01", MissionWriter.ClassOf(@"dz\structures\residential\houses\house_1w01.p3d", names));
        }
        finally { DayZModels.ClearMeasured(); }
        Assert.Equal(0, DayZModels.MeasuredCount);
    }

    [Fact]
    public void TheScanScriptIsSafeForDayZ()
    {
        var c = BuildingScan.InitC();
        Assert.Contains("void main()", c);
        Assert.Contains("Mission CreateCustomMission(string path)", c);
        Assert.DoesNotContain("\r\r", c);
        Assert.DoesNotMatch("[^\r]\n", c);
        // DayZ refuses long chains of + in one statement ("Formula too complex")
        var code = System.Text.RegularExpressions.Regex.Replace(c, "\"(?:[^\"\\\\]|\\\\.)*\"", "\"\"");
        foreach (var statement in code.Split(';', '{', '}'))
            Assert.True(statement.Split('+').Length - 1 <= 10, statement);
    }

    [Fact]
    public void PreparesAndCleansTheScanServer()
    {
        using var t = new TempDir();
        var vanilla = Path.Combine(t.Path, "mpmissions", MissionWriter.BaseMission);
        Directory.CreateDirectory(Path.Combine(vanilla, "storage_1"));
        File.WriteAllText(Path.Combine(vanilla, "init.c"), "void main() { CreateHive(); }");
        File.WriteAllText(Path.Combine(vanilla, "cfgeconomycore.xml"), "<economycore/>");
        File.WriteAllText(Path.Combine(t.Path, "serverDZ.cfg"), "hostname = \"Mine\";\npassword = \"\";\nclass Missions\n{\n\tclass DayZ\n\t{\n\t\ttemplate=\"dayzOffline.chernarusplus\";\n\t};\n};\n");
        var (args, output) = BuildingScan.Prepare(t.Path);
        Assert.Contains("-config=" + BuildingScan.ConfigFile, args);
        Assert.Contains("-port=" + BuildingScan.Port, args);
        Assert.EndsWith(BuildingScan.OutputFile, output);
        var mission = Path.Combine(t.Path, "mpmissions", BuildingScan.Mission);
        Assert.Equal(BuildingScan.InitC(), File.ReadAllText(Path.Combine(mission, "init.c")));
        Assert.True(File.Exists(Path.Combine(mission, "cfgeconomycore.xml")));
        Assert.False(Directory.Exists(Path.Combine(mission, "storage_1")));
        var cfg = File.ReadAllText(Path.Combine(t.Path, BuildingScan.ConfigFile));
        Assert.Equal($"\"{BuildingScan.Mission}\"", ConfigPatcher.GetCfgValue(cfg, "template"));
        Assert.Contains("dayzOffline.chernarusplus", File.ReadAllText(Path.Combine(t.Path, "serverDZ.cfg"))); // the real one is untouched
        BuildingScan.Clean(t.Path);
        Assert.False(Directory.Exists(mission));
        Assert.False(File.Exists(Path.Combine(t.Path, BuildingScan.ConfigFile)));
        Assert.True(Directory.Exists(vanilla));
    }

    [Fact]
    public void LooksAtThePlaceFirst()
    {
        var proj = new LocalProjection(Lat, Lon, Size);
        var look = Peek.Make(Hills(proj), proj, 64);
        var img = Png.Decode(look.Png);
        Assert.Equal(64, img.Width);
        Assert.InRange(look.Lowest, 400, 500);
        Assert.InRange(look.Highest, look.Lowest, 500);
        Assert.Equal(0, look.SeaPercent);
        // nothing downloaded: all at sea level, shown as water
        var empty = Peek.Make(new HeightSource(12, new()), proj, 32);
        Assert.Equal(100, empty.SeaPercent);
    }

    [Fact]
    public void PackingNeedsTheWorkDriveAndLeavesOtherFoldersAlone()
    {
        using var t = new TempDir();
        var drive = Path.Combine(t.Path, "P");
        Directory.CreateDirectory(drive);
        Assert.Contains("isn't on it", MapPacker.WorkDriveProblem(drive));
        Assert.Contains("isn't mounted", MapPacker.WorkDriveProblem(Path.Combine(t.Path, "nope")));
        Directory.CreateDirectory(Path.Combine(drive, "DZ", "structures"));
        Directory.CreateDirectory(Path.Combine(drive, "DZ", "plants"));
        Assert.Null(MapPacker.WorkDriveProblem(drive));

        var tools = Path.Combine(t.Path, "Tools");
        Directory.CreateDirectory(Path.GetDirectoryName(MapPacker.AddonBuilder(tools))!);
        File.WriteAllText(MapPacker.AddonBuilder(tools), "");
        var work = Path.Combine(t.Path, "work");
        Directory.CreateDirectory(Path.Combine(work, "source", "TestMap"));
        File.WriteAllText(Path.Combine(work, "source", "TestMap", "config.cpp"), "class CfgPatches {};");
        // somebody's own folder on P: with the same name is never deleted
        Directory.CreateDirectory(Path.Combine(drive, "TestMap"));
        File.WriteAllText(Path.Combine(drive, "TestMap", "mine.txt"), "keep me");
        var e = Assert.Throws<InvalidOperationException>(() => MapPacker.Pack(tools, work, "TestMap", null, default, drive));
        Assert.Contains("didn't make", e.Message);
        Assert.True(File.Exists(Path.Combine(drive, "TestMap", "mine.txt")));
    }

    [Fact]
    public void StartsTheServerWithTheMapsOwnConfig()
    {
        var args = Launcher.ServerArgs(new[] { "@TestMap" }, Array.Empty<string>(), config: "dzmm_testmap.cfg");
        Assert.StartsWith("-config=dzmm_testmap.cfg -port=2302", args);
        Assert.Contains("\"-mod=@TestMap\"", args);
        Assert.StartsWith("-config=serverDZ.cfg", Launcher.ServerArgs(new[] { "@A" }, Array.Empty<string>()));
    }

    [Theory]
    [InlineData("TestMap", true)]
    [InlineData("Bled_2", true)]
    [InlineData("2Bled", false)]
    [InlineData("Bad name", false)]
    [InlineData("", false)]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefg", false)] // 33 letters
    public void ChecksMapNames(string name, bool ok) => Assert.Equal(ok, TerrainWriter.ValidName(name));
}
