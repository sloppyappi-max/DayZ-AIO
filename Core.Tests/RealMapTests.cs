using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using DayZAIO.Core;
using DayZAIO.Core.RealMap;

namespace DayZAIO.Core.Tests;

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
    private static HeightSource Hills(LocalProjection proj, int zoom = 12, double amp = 1, double wave = 1)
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
                        double h = 450 + amp * (25 * Math.Sin(gx / (37.0 * wave)) + 18 * Math.Cos(gy / (51.0 * wave)));
                        double v = h + 32768;
                        img.Set(x, y, (byte)(v / 256), (byte)(v % 256), (byte)((v - Math.Floor(v)) * 256));
                    }
                tiles[(tx, ty)] = img;
            }
        return new HeightSource(zoom, tiles);
    }

    private static string Village(LocalProjection proj, bool streetThings = false, bool mainRoad = false)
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
        if (streetThings)
        {
            void Node(double x, double z, string k, string v) { var (a, b) = proj.ToLatLon(x, z); els.Add(new { type = "node", id = id++, lat = a, lon = b, tags = new Dictionary<string, string> { [k] = v } }); }
            Node(820, 1292, "highway", "bus_stop");          // on the street: goes beside it
            Node(1100, 1300, "amenity", "bench");
            Node(1500, 1268, "highway", "street_lamp");
            Way(new() { ["leisure"] = "playground" }, Rect(1150, 1360, 30, 24));
            Way(new() { ["amenity"] = "fuel" }, Rect(1700, 1300, 30, 20));
        }
        if (mainRoad)
        {
            // a main road across the hills and a car park beside the village
            Way(new() { ["highway"] = "primary", ["name"] = "Highway" }, (100, 2300), (900, 2240), (1700, 2320), (2460, 2260));
            Way(new() { ["amenity"] = "parking" }, Rect(1000, 1450, 60, 36));
        }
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
    public void EveryBuildingAndRoadPieceLiesOnTheGroundOfASteepBigMap()
    {
        // a 20 km map (a height point every 10 m) on steep hills: the hardest case for small houses
        const int big = 20480;
        var proj = new LocalProjection(Lat, Lon, big);
        var o = new RealMapOptions { Name = "Steep", Lat = Lat, Lon = Lon, Size = big, Forests = false };
        var w = WorldGen.Build(o, Hills(proj, 12, amp: 2.5, wave: 0.2), OsmData.Parse(Village(proj), proj));
        Assert.Equal(10, w.L.Cell);
        Assert.True(w.Buildings.Count >= 12, $"buildings: {w.Buildings.Count}");
        foreach (var b in w.Buildings)
        {
            var (u, v) = (new P2(Math.Cos(b.Heading * Math.PI / 180), -Math.Sin(b.Heading * Math.PI / 180)), new P2(Math.Sin(b.Heading * Math.PI / 180), Math.Cos(b.Heading * Math.PI / 180)));
            for (double a = -0.5; a <= 0.5; a += 0.125)
                for (double c = -0.5; c <= 0.5; c += 0.125)
                {
                    var p = b.Pos + u * (a * b.Model.SizeX) + v * (c * b.Model.SizeZ);
                    double ground = w.H(p.X, p.Z);
                    Assert.True(b.Y - b.Model.Foundation <= ground + 0.06, $"{b.Model.Name} floats {b.Y - b.Model.Foundation - ground:0.00} m at {p}");
                    Assert.True(ground <= b.Y + 0.31, $"{b.Model.Name} is buried {ground - b.Y:0.00} m at {p}");
                }
            Assert.Equal(b.Y + b.Model.CenterY, b.Obj!.Matrix[10], 3);
        }
        int pieces = 0;
        foreach (var r in w.Objects.Where(x => x.Model.Contains(@"\roads\parts\", StringComparison.OrdinalIgnoreCase)))
        {
            double len = r.Model.EndsWith("_25.p3d") ? 25 : r.Model.EndsWith("_12.p3d") ? 12.5 : 6.25;
            foreach (var k in new[] { -0.5, 0.5 })
            {
                double x = r.Matrix[9] + r.Matrix[6] * len * k, y = r.Matrix[10] + r.Matrix[7] * len * k, z = r.Matrix[11] + r.Matrix[8] * len * k;
                if (x < 1 || z < 1 || x > big - 1 || z > big - 1) continue;
                Assert.True(Math.Abs(y - w.H(x, z)) < 0.35, $"road piece end {y - w.H(x, z):0.00} m off the ground at {x:0}, {z:0}");
            }
            pieces++;
        }
        Assert.True(pieces > 50);
        // fences and walls: both ends of every piece on the ground
        int walls = 0;
        foreach (var f in w.Objects.Where(x => x.Model.Contains(@"\walls\", StringComparison.OrdinalIgnoreCase)))
        {
            var m = DayZModels.Find(f.Model)!;
            foreach (var k in new[] { -0.5, 0.5 })
            {
                double x = f.Matrix[9] + f.Matrix[0] * m.Long * k, y = f.Matrix[10] + f.Matrix[1] * m.Long * k - m.CenterY, z = f.Matrix[11] + f.Matrix[2] * m.Long * k;
                Assert.True(Math.Abs(y - w.H(x, z)) < 0.3, $"{m.Name} end {y - w.H(x, z):0.00} m off the ground at {x:0}, {z:0}");
            }
            walls++;
        }
        Assert.True(walls > 0, "no fences");
        Assert.True(w.Stats.GetValueOrDefault("houses filled in") > 0, "no houses filled in");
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
    public void ReadsTheMapSizeFromAreaflags()
    {
        using var t = new TempDir();
        var f = Path.Combine(t.Path, "areaflags.map");
        using (var bw = new BinaryWriter(File.Create(f)))
            foreach (var v in new uint[] { 4096, 4096, 20480, 20480, 32, 0, 0, 0 }) bw.Write(v);
        Assert.Equal(20480, LootTiers.WorldSizeOf(f));
        File.WriteAllText(f, "not a map");
        Assert.Null(LootTiers.WorldSizeOf(f));
        Assert.Null(LootTiers.WorldSizeOf(Path.Combine(t.Path, "missing.map")));
    }

    [Fact]
    public void PutsFruitTreesOnTheMapAndSwitchesOffKindsWithNone()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        w.Objects.Clear();
        w.Objects.Add(WrpObject.Upright(@"dz\plants\tree\t_pyruscommunis_3s.p3d", 100, 5, 200, 90));
        w.Objects.Add(WrpObject.Upright(@"dz\plants\tree\t_pyruscommunis_3s.p3d", 300, 5, 400, 0));
        w.Objects.Add(WrpObject.Upright(@"dz\plants\tree\t_betulapendula_3s.p3d", 50, 5, 50, 0)); // drops nothing
        var m = Path.Combine(t.Path, "dayzOffline.testmap");
        Directory.CreateDirectory(Path.Combine(m, "db"));
        File.WriteAllText(Path.Combine(m, "mapclusterproto.xml"), "<prototype><clusters>" +
            "<export name=\"PearTree1\" shape=\"dz\\plants\\tree\\t_PyrusCommunis_3s.p3d\" /><export name=\"AppleTree1\" shape=\"dz\\plants\\tree\\t_malusdomestica_1s.p3d\" /></clusters>" +
            "<cluster name=\"PearTree1\"><de name=\"TrajectoryPear\" /></cluster><cluster name=\"AppleTree1\"><de name=\"TrajectoryApple\" /></cluster></prototype>");
        File.WriteAllText(Path.Combine(m, "mapgroupproto.xml"), "<prototype>\r\n\t<defaults>\r\n" +
            "\t\t<default name=\"clusterMatrix\" de=\"TrajectoryApple\" width=\"12\" height=\"12\"/>\r\n" +
            "\t\t<default name=\"clusterMatrix\" de=\"TrajectoryPear\" width=\"12\" height=\"12\"/>\r\n\t</defaults>\r\n</prototype>\r\n");
        File.WriteAllText(Path.Combine(m, "db", "events.xml"), "<events>" +
            "<event name=\"TrajectoryApple\"><nominal>140</nominal><position>player</position><active>1</active></event>" +
            "<event name=\"TrajectoryPear\"><nominal>140</nominal><position>player</position><active>1</active></event></events>");
        File.WriteAllText(Path.Combine(m, "mapgroupcluster.xml"), "<map><group name=\"AppleTree1\" pos=\"1 2 3\" a=\"0\" /></map>"); // Chernarus'
        File.WriteAllText(Path.Combine(m, "mapgroupcluster01.xml"), "<map></map>");

        Assert.Equal(2, MissionWriter.WriteClusters(w, m));
        var groups = Directory.GetFiles(m, "mapgroupcluster*.xml").SelectMany(f => XDocument.Load(f).Root!.Elements("group")).ToList();
        Assert.Equal(2, groups.Count);
        Assert.All(groups, g => Assert.Equal("PearTree1", (string)g.Attribute("name")!));
        var first = groups.First(g => ((string)g.Attribute("pos")!).StartsWith("100."));
        Assert.Equal(0, double.Parse((string)first.Attribute("a")!, Inv), 3); // heading 90 (east) is a = 0, like the buildings

        var protoBefore = File.ReadAllText(Path.Combine(m, "mapgroupproto.xml"));
        Assert.Equal(new[] { "TrajectoryApple" }, MissionWriter.FixClusters(m));
        // the spawn grids stay: DayZ Server crashes (an access violation) without them
        Assert.Equal(protoBefore, File.ReadAllText(Path.Combine(m, "mapgroupproto.xml")));
        var active = XDocument.Load(Path.Combine(m, "db", "events.xml")).Root!.Elements("event")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("active"));
        Assert.Equal("0", active["TrajectoryApple"]);
        Assert.Equal("1", active["TrajectoryPear"]);

        // an old mission with every cluster file emptied: all of them off
        foreach (var f in Directory.GetFiles(m, "mapgroupcluster*.xml")) File.WriteAllText(f, "<map>\r\n</map>\r\n");
        Assert.Equal(new[] { "TrajectoryPear" }, MissionWriter.Repair(m));

        // a mission made by 2.12–2.13.3 lost its Apple line: Repair puts back DayZ's own lines (not the commented-out one)
        var dayz = Path.Combine(t.Path, "dayzOffline.chernarusplus");
        Directory.CreateDirectory(dayz);
        File.WriteAllText(Path.Combine(dayz, "mapgroupproto.xml"), "<prototype>\r\n\t<defaults>\r\n" +
            "\t\t<default name=\"clusterMatrix\" de=\"TrajectoryApple\" width=\"12\" height=\"12\"/>\r\n" +
            "\t\t<default name=\"clusterMatrix\" de=\"TrajectoryPear\" width=\"12\" height=\"12\"/>\r\n" +
            "<!--\r\n\t\t<default name=\"clusterMatrix\" de=\"TrajectoryStumps\" width=\"12\" height=\"12\"/>\r\n-->\r\n\t</defaults>\r\n</prototype>\r\n");
        File.WriteAllText(Path.Combine(m, "mapgroupproto.xml"), "<prototype>\r\n\t<defaults>\r\n" +
            "\t\t<default name=\"clusterMatrix\" de=\"TrajectoryPear\" width=\"12\" height=\"12\"/>\r\n\t</defaults>\r\n\t<group name=\"Land_A\" />\r\n</prototype>\r\n");
        Assert.Contains(MissionWriter.Repair(m, dayz), r => r.Contains("clusterMatrix"));
        var restored = File.ReadAllText(Path.Combine(m, "mapgroupproto.xml"));
        var defaults = XDocument.Parse(restored).Root!.Element("defaults")!.Elements("default").Select(d => (string)d.Attribute("de")!).ToList();
        Assert.Equal(new[] { "TrajectoryPear", "TrajectoryApple" }, defaults);
        Assert.DoesNotContain("TrajectoryStumps", restored);
        Assert.Equal(0, MissionWriter.RestoreClusterMatrix(m, dayz)); // only once
    }

    [Fact]
    public void GivesEveryAnimalAreaEveryKindOfZone()
    {
        using var t = new TempDir();
        var m = Path.Combine(t.Path, "dayzOffline.tuzla");
        var b = Path.Combine(t.Path, "dayzOffline.chernarusplus");
        Directory.CreateDirectory(Path.Combine(m, "env"));
        Directory.CreateDirectory(Path.Combine(b, "env"));
        string Z(string n, double x) => $"<zone name=\"{n}\" smin=\"0\" smax=\"0\" dmin=\"2\" dmax=\"4\" x=\"{x}\" z=\"100\" r=\"50\"/>";
        File.WriteAllText(Path.Combine(b, "env", "cattle_territories.xml"), $"<territory-type><territory color=\"5\">{Z("Graze", 1)}{Z("Rest", 1)}{Z("Water", 1)}</territory></territory-type>");
        File.WriteAllText(Path.Combine(m, "env", "cattle_territories.xml"), $"<territory-type><territory color=\"5\">{Z("Graze", 500)}{Z("Rest", 500)}</territory></territory-type>");
        File.WriteAllText(Path.Combine(m, "env", "wolf_territories.xml"), "<territory-type></territory-type>");
        File.WriteAllText(Path.Combine(b, "env", "wolf_territories.xml"), $"<territory-type><territory color=\"7\">{Z("HuntingGround", 1)}{Z("Rest", 1)}{Z("Water", 1)}</territory></territory-type>");
        File.WriteAllText(Path.Combine(m, "env", "zombie_territories.xml"), $"<territory-type><territory color=\"1\">{Z("InfectedCity", 900)}</territory></territory-type>");

        Assert.Equal(2, MissionWriter.FixTerritories(m, b));
        var cattle = XDocument.Load(Path.Combine(m, "env", "cattle_territories.xml")).Root!.Elements("territory").Single();
        Assert.Equal(new[] { "Graze", "Rest", "Water" }, cattle.Elements("zone").Select(z => (string)z.Attribute("name")!).OrderBy(n => n));
        Assert.InRange(double.Parse((string)cattle.Elements("zone").Last().Attribute("x")!, Inv), 500, 700); // next to the herd's own
        var wolf = XDocument.Load(Path.Combine(m, "env", "wolf_territories.xml")).Root!.Elements("territory").Single();
        Assert.Equal(3, wolf.Elements("zone").Count()); // an empty file gets an area
        Assert.Single(XDocument.Load(Path.Combine(m, "env", "zombie_territories.xml")).Root!.Descendants("zone")); // infected left alone
        Assert.Equal(0, MissionWriter.FixTerritories(m, b));
    }

    [Fact]
    public void SwitchesOffEventsWithNoSpotsInOldMissions()
    {
        using var t = new TempDir();
        var m = Path.Combine(t.Path, "dayzOffline.tuzla");
        Directory.CreateDirectory(Path.Combine(m, "db"));
        File.WriteAllText(Path.Combine(m, "cfgeventspawns.xml"),
            "<eventposdef><event name=\"VehicleBoat\"/><event name=\"ItemPlanks\"></event><event name=\"Loot\"/>" +
            "<event name=\"VehicleSedan02\"><pos x=\"1\" z=\"2\" a=\"0\"/></event><event name=\"InfectedCity\"/><event name=\"AnimalDeer\"/></eventposdef>");
        File.WriteAllText(Path.Combine(m, "db", "events.xml"), "<events>" +
            "<event name=\"VehicleBoat\"><nominal>17</nominal><position>fixed</position><active>1</active></event>" +
            "<event name=\"ItemPlanks\"><nominal>50</nominal><position>fixed</position><active>1</active></event>" +
            "<event name=\"Loot\"><nominal>0</nominal><position>fixed</position><active>1</active></event>" +
            "<event name=\"VehicleSedan02\"><nominal>5</nominal><position>fixed</position><active>1</active></event>" +
            "<event name=\"InfectedCity\"><nominal>50</nominal><position>player</position><active>1</active></event>" +
            "<event name=\"AnimalDeer\"><nominal>9</nominal><position>fixed</position><active>1</active></event></events>");
        Assert.Equal(new[] { "VehicleBoat", "ItemPlanks" }, MissionWriter.FixEvents(m));
        var active = XDocument.Load(Path.Combine(m, "db", "events.xml")).Root!.Elements("event")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("active"));
        Assert.Equal("0", active["VehicleBoat"]);
        Assert.Equal("0", active["ItemPlanks"]);
        Assert.Equal("1", active["Loot"]);           // nothing to spawn: left as DayZ has it
        Assert.Equal("1", active["VehicleSedan02"]); // has a spot
        Assert.Equal("1", active["InfectedCity"]);   // spawns around players, not at spots
        Assert.Equal("1", active["AnimalDeer"]);     // spawns in its areas: no spots in DayZ's own files either
        Assert.Empty(MissionWriter.FixEvents(m));    // already fixed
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
        File.WriteAllText(Path.Combine(baseMission, "db", "events.xml"),
            "<events><event name=\"VehicleCivilianSedan\"><nominal>5</nominal><active>1</active></event>" +
            "<event name=\"VehicleBoat\"><nominal>17</nominal><active>1</active></event>" +
            "<event name=\"StaticTrain\"><nominal>3</nominal></event>" +
            "<event name=\"InfectedCity\"><nominal>50</nominal><active>1</active></event></events>");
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
        // no sea and no Chernarus trains: out of the spots file and switched off, else DayZ Server divides by zero spots
        Assert.False(ev.ContainsKey("VehicleBoat"));
        Assert.False(ev.ContainsKey("StaticTrain"));
        Assert.True(ev.ContainsKey("InfectedCity")); // uses areas, not spots
        Assert.All(ev.Where(e => e.Key != "InfectedCity"), e => Assert.NotEmpty(e.Value.Elements("pos")));
        var active = XDocument.Load(Path.Combine(outDir, "db", "events.xml")).Root!.Elements("event")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("active"));
        Assert.Equal("0", active["VehicleBoat"]);
        Assert.Equal("0", active["StaticTrain"]);
        Assert.Equal("1", active["VehicleCivilianSedan"]);
        Assert.Equal("1", active["InfectedCity"]);
        Assert.Contains(log, l => l.StartsWith("Switched off 2 events"));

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
            Assert.Equal(new uint[] { 4096, 4096, (uint)Size, (uint)Size, 32, 8 }, Enumerable.Range(0, 6).Select(_ => br.ReadUInt32()).ToArray());
        Assert.Equal(new LootTiers.FlagFormat(4096, 4096, Size, Size, 32, 8, 32, 8), LootTiers.FormatOf(file));
        // places marked like DayZ's own maps: small ones (bases, factories, the coast), not kinds of land over much of
        // the map (Tuzla's Hunting on 40% of it crashed DayZ Server), and nothing put in just to be somewhere
        var counts = LootTiers.CountFlags(file)!.Value;
        var marked = new[] { 0, 4, 6 }; // Military, Industrial, Coast
        Assert.All(Enumerable.Range(0, 32).Where(b => !marked.Contains(b)), b => Assert.Equal(0, counts.Usage[b]));
        Assert.Equal(0, counts.Value[4]); // no Unique put on Tier 4
        Assert.Empty(LootTiers.ThinUsage(file, Path.Combine(mission, "cfglimitsdefinition.xml"), fix: false));
        Assert.Equal(8u, LootTiers.ReadCell(file, 1200, 1200).Value & 8u); // Tier4 is the 4th value flag
        Assert.Equal(0u, LootTiers.ReadCell(file, spawn.X, spawn.Z).Value);
        Assert.Equal(0u, LootTiers.ReadCell(file, 1900, 1950).Usage); // the forest: Hunting isn't marked
        Assert.Equal(0u, LootTiers.ReadCell(file, 1900, 600).Usage); // nor Farm
        var farX = (far % LootTiers.N + 0.5) * z.Cell; var farZ = Size - (far / LootTiers.N + 0.5) * z.Cell;
        Assert.Equal(4u, LootTiers.ReadCell(file, farX, farZ).Value & 4u); // Tier3

        // a mission with four tiers: two cells to a byte
        File.WriteAllText(Path.Combine(mission, "cfglimitsdefinition.xml"), Limits("Tier1", "Tier2", "Tier3", "Unique"));
        LootTiers.WriteFlags(mission, z, s);
        Assert.Equal(24 + cells * 4 + cells / 2, new FileInfo(file).Length);
        Assert.Equal(4u, LootTiers.ReadCell(file, farX, farZ).Value & 4u);

        // laid out like DayZ's own file when there is one: its cells across, its cell sizes and its header's last number
        var dayz = Path.Combine(t.Path, "dayz.map");
        void Template(uint grid, uint usage, uint sixth, int valueBits)
        {
            using var bw = new BinaryWriter(File.Create(dayz));
            foreach (var h in new uint[] { grid, grid, 15360, 15360, usage, sixth }) bw.Write(h);
            bw.Write(new byte[(long)grid * grid * (usage + valueBits) / 8]);
        }
        File.WriteAllText(Path.Combine(mission, "cfglimitsdefinition.xml"), Limits("Tier1", "Tier2", "Tier3", "Tier4", "Unique"));
        Template(2048, 32, 0, 16);
        LootTiers.WriteFlags(mission, z, s, dayz);
        Assert.Equal(new LootTiers.FlagFormat(2048, 2048, Size, Size, 32, 0, 32, 16), LootTiers.FormatOf(file));
        Assert.Equal(8u, LootTiers.ReadCell(file, 1200, 1200).Value & 8u);
        Template(2048, 32, 16, 16);
        LootTiers.WriteFlags(mission, z, s, dayz);
        Assert.Equal(16u, LootTiers.FormatOf(file)!.Sixth);

        // an older file with a 0 at the end of its header, laid out like DayZ's: Repair sets it
        using (var f = new FileStream(file, FileMode.Open, FileAccess.Write)) { f.Position = 20; f.Write(BitConverter.GetBytes(0u)); }
        Assert.True(LootTiers.FixHeader(file, dayz, fix: false));
        Assert.Equal(0u, LootTiers.FormatOf(file)!.Sixth);
        Assert.True(LootTiers.FixHeader(file, dayz, fix: true));
        Assert.Equal(16u, LootTiers.FormatOf(file)!.Sixth);
        Assert.False(LootTiers.FixHeader(file, dayz, fix: true));
        Template(4096, 16, 8, 8); // laid out another way: not patched
        Assert.False(LootTiers.FixHeader(file, dayz, fix: false));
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

    private sealed class Conn(IPEndPoint local, IPEndPoint remote, TcpState state) : TcpConnectionInformation
    {
        public override IPEndPoint LocalEndPoint => local;
        public override IPEndPoint RemoteEndPoint => remote;
        public override TcpState State => state;
    }

    [Fact]
    public void SeesWhenTheNavmeshDataServerIsOpenAndInUse()
    {
        Assert.Equal(36533, NavMesh.DataServerPort);
        // a port that really listens shows up in the list the app reads (it never connects to the data server itself)
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Assert.True(NavMesh.Listening(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners(), port));
        }
        finally { listener.Stop(); }
        Assert.False(NavMesh.Listening(new[] { new IPEndPoint(IPAddress.Any, 2302) }, NavMesh.DataServerPort));
        Assert.True(NavMesh.Listening(new[] { new IPEndPoint(IPAddress.Any, 2302), new IPEndPoint(IPAddress.Any, 36533) }, NavMesh.DataServerPort));

        // NavMeshGenerator connected: an open connection from this PC to the data server's port
        var me = new IPEndPoint(IPAddress.Loopback, 50000);
        Assert.True(NavMesh.ConnectedTo(new[] { new Conn(me, new IPEndPoint(IPAddress.Loopback, 36533), TcpState.Established) }, 36533));
        Assert.False(NavMesh.ConnectedTo(new[] { new Conn(me, new IPEndPoint(IPAddress.Loopback, 36533), TcpState.TimeWait) }, 36533));
        Assert.False(NavMesh.ConnectedTo(new[] { new Conn(me, new IPEndPoint(IPAddress.Loopback, 2302), TcpState.Established) }, 36533));
        Assert.False(NavMesh.ConnectedTo(new[] { new Conn(me, new IPEndPoint(IPAddress.Parse("203.0.113.5"), 36533), TcpState.Established) }, 36533));
        Assert.False(NavMesh.ConnectedTo(Array.Empty<TcpConnectionInformation>(), 36533));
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

        // an empty mission, a config that loads it and a profile folder, all named for this run only
        var s = NavMesh.Prepare(game, "TestMap");
        Assert.Matches(@"^dzaio_nav_[0-9a-f]+\.testmap$", s.Mission);
        var init = File.ReadAllText(Path.Combine(game, "mpmissions", s.Mission, "init.c"));
        Assert.Contains("void main()", init);
        Assert.Single(Directory.GetFiles(Path.Combine(game, "mpmissions", s.Mission)));
        var cfg = File.ReadAllText(s.Config);
        Assert.Equal($"\"{s.Mission}\"", ConfigPatcher.GetCfgValue(cfg, "template"));
        Assert.Contains("-server", s.Args);
        Assert.Contains("\"-mod=@TestMap\"", s.Args);
        Assert.Contains($"-config={Path.GetFileName(s.Config)}", s.Args);
        Assert.Contains($"-profiles={Path.GetFileName(s.Profile)}", s.Args);
        Assert.Contains($"-port={NavMesh.Port}", s.Args);
        Assert.Contains("-startNavmeshDataServer", s.Args); // without it NavMeshGenerator says "Data Server not found"
        Assert.True(Directory.Exists(s.Profile));
        // a second run at the same time gets other names; cleaning one leaves the other and everything else alone
        var other = NavMesh.Prepare(game, "TestMap");
        Assert.NotEqual(s.Mission, other.Mission);
        File.WriteAllText(Path.Combine(game, "mpmissions", "mine.txt"), "the user's");
        s.Items.Clean();
        Assert.False(Directory.Exists(Path.Combine(game, "mpmissions", s.Mission)));
        Assert.False(File.Exists(s.Config));
        Assert.False(Directory.Exists(s.Profile));
        Assert.True(Directory.Exists(Path.Combine(game, "mpmissions", other.Mission)));
        Assert.True(File.Exists(other.Config));
        other.Items.Keep(other.Profile); // its logs, after something went wrong
        other.Items.Clean();
        Assert.True(Directory.Exists(other.Profile));
        Assert.True(File.Exists(Path.Combine(game, "mpmissions", "mine.txt"))); // mpmissions stays: it isn't empty
        Assert.True(File.Exists(Path.Combine(game, NavMesh.DiagExe)));
        File.Delete(Path.Combine(game, "mpmissions", "mine.txt"));
        var third = NavMesh.Prepare(game, "TestMap");
        third.Items.Clean();
        Assert.True(Directory.Exists(Path.Combine(game, "mpmissions"))); // it was there before this run

        // with the map's own mission: a copy of it with an empty init.c, without its saved world
        var own = Path.Combine(t.Path, "map", "mission", "dayzOffline.testmap");
        Directory.CreateDirectory(Path.Combine(own, "db"));
        Directory.CreateDirectory(Path.Combine(own, "storage_1", "data"));
        File.WriteAllText(Path.Combine(own, "init.c"), "void main() { CreateHive(); }");
        File.WriteAllText(Path.Combine(own, "db", "types.xml"), "<types/>");
        File.WriteAllText(Path.Combine(own, "cfgeconomycore.xml"), "<economycore/>");
        File.WriteAllText(Path.Combine(own, "storage_1", "data", "dynamic_000.bin"), "saved");
        var copied = NavMesh.Prepare(game, "TestMap", own);
        var cm = Path.Combine(game, "mpmissions", copied.Mission);
        Assert.Equal("<types/>", File.ReadAllText(Path.Combine(cm, "db", "types.xml")));
        Assert.True(File.Exists(Path.Combine(cm, "cfgeconomycore.xml")));
        Assert.False(Directory.Exists(Path.Combine(cm, "storage_1")));
        Assert.DoesNotContain("CreateHive", File.ReadAllText(Path.Combine(cm, "init.c")));
        Assert.Contains("void main()", File.ReadAllText(Path.Combine(cm, "init.c")));
        Assert.Contains("CreateHive", File.ReadAllText(Path.Combine(own, "init.c"))); // the map's own mission is left as it was
        copied.Items.Clean();
        Assert.False(Directory.Exists(cm));
        Assert.True(File.Exists(Path.Combine(own, "storage_1", "data", "dynamic_000.bin")));
        // a mission folder that isn't there: the plain empty mission
        var none = NavMesh.Prepare(game, "TestMap", Path.Combine(t.Path, "nothing"));
        Assert.Single(Directory.GetFiles(Path.Combine(game, "mpmissions", none.Mission), "*", SearchOption.AllDirectories));
        none.Items.Clean();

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
        var expected = Path.Combine(t.Path, "P", "TestMap", "navmesh", "testmap.nm");
        var sinceUtc = since.ToUniversalTime();
        Assert.Null(NavMesh.FindSaved(expected, new[] { (docs, 1), (Path.Combine(t.Path, "nowhere"), 1) }, sinceUtc));
        // too small to be a navmesh: not taken
        File.WriteAllBytes(Path.Combine(docs, "half.nm"), new byte[10]);
        Assert.Null(NavMesh.FindSaved(expected, new[] { (docs, 1) }, sinceUtc));
        // another map's navmesh saved meanwhile isn't taken, nor one deeper than asked
        File.WriteAllBytes(Path.Combine(docs, "othermap.nm"), new byte[4096]);
        Directory.CreateDirectory(Path.Combine(docs, "maps", "deep"));
        File.WriteAllBytes(Path.Combine(docs, "maps", "deep", "testmap.nm"), new byte[4096]);
        Assert.Null(NavMesh.FindSaved(expected, new[] { (docs, 1) }, sinceUtc));
        // saved a folder down (the Save dialog's last folder): found there
        File.WriteAllBytes(Path.Combine(docs, "maps", "testmap.NM"), new byte[4096]);
        var saved = NavMesh.FindSaved(expected, new[] { (docs, 1) }, sinceUtc);
        Assert.EndsWith("testmap.NM", saved);
        // the file the app asked for wins over any other
        Directory.CreateDirectory(Path.GetDirectoryName(expected)!);
        File.WriteAllBytes(expected, new byte[2048]);
        File.SetLastWriteTimeUtc(expected, DateTime.UtcNow.AddSeconds(-30));
        Assert.Equal(expected, NavMesh.FindSaved(expected, new[] { (docs, 1) }, sinceUtc));
        File.Delete(expected);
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
                   "NotABuilding|dz\\x.p3d|0 0 0|1 1 1\r\n" +
                   "Land_House_2|dz\\structures\\residential\\houses\\house_2.p3d|-4 -3 -5|4 3 5\r\n" +           // not on Chernarus: left out
                   "Land_BusStop_Village|dz\\structures\\residential\\misc\\busstop_village.p3d|-2 -1.2 -1|2 1.2 1\r\n" +
                   "AREAS 4\r\nAREA 4\r\n" +
                   "GROUND|dz\\structures\\residential\\houses\\house_1w01.p3d|1.31 1.2 1.25 9.5 1.22\r\n" +
                   "GROUND|dz\\structures\\residential\\misc\\busstop_village.p3d|1.1\r\n";
        Assert.False(BuildingScan.Complete(text));
        Assert.True(BuildingScan.Complete(text + "END\r\n"));
        var list = BuildingScan.Parse(text);
        Assert.Equal(4, list.Count);
        Assert.Equal(1.25, list[0].Ground);                 // the middle of its placements on Chernarus
        Assert.Equal(5, list[0].GroundSamples);
        Assert.Null(list[2].Ground);
        Assert.False(BuildingScan.IsOld(list));
        Assert.True(BuildingScan.IsOld(list.Select(m => m with { Ground = null }).ToList()));
        var bus = Assert.Single(BuildingScan.Props(list));
        Assert.Equal("busstop", bus.Kind);
        Assert.Equal(@"dz\structures\residential\houses\house_1w01.p3d", list[0].Model);
        Assert.Equal(-6, list[0].MinZ);
        Assert.Equal(@"dz\structures\x\house.p3d", BuildingScan.NormModel("/DZ/Structures/X/House"));
        var models = BuildingScan.Models(list);
        var house = Assert.Single(models); // the pipe is a part, not a building; house_2's ground line isn't known
        Assert.Equal(9, house.SizeX);
        Assert.Equal(8, house.Height);
        Assert.Equal(1.25, house.CenterY);                  // so its foundation (0.85 m) goes into the ground
        Assert.Equal(0.85, house.Foundation, 6);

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

    private const string Birch = @"dz\plants_bliss\tree\t_betulapendula_2s.p3d";
    private const string WoodPile = @"dz\structures\residential\misc\misc_woodpile.p3d";

    /// <summary>A scan of one map: a Livonia house, the ground lines of the app's houses, plants, and things around every house.</summary>
    private static string MapScan(string world, double ground, bool livonia)
    {
        var sb = new System.Text.StringBuilder();
        string L(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        sb.Append("DZMM_BUILDINGS 2 3\r\nWORLD ").Append(world).Append("\r\n");
        sb.Append("Land_House_1W01|dz\\structures\\residential\\houses\\house_1w01.p3d|-4.5 -2.1 -6|4.5 5.9 6\r\n");
        if (livonia) sb.Append("Land_Bliss_House|dz\\structures_bliss\\residential\\houses\\house_bliss_1.p3d|-5 -2 -6|5 6 6\r\n");
        sb.Append("AREAS 4\r\nAREA 4\r\n");
        sb.Append("GROUND|dz\\structures\\residential\\houses\\house_1w01.p3d|").Append(L(ground)).Append(' ').Append(L(ground)).Append("\r\n");
        if (livonia) sb.Append("GROUND|dz\\structures_bliss\\residential\\houses\\house_bliss_1.p3d|1.5 1.4 1.6\r\n");
        sb.Append("PLANT|").Append(Birch).Append("|-0.1|-3 0 -3|3 18 3\r\nPLANTS|").Append(Birch).Append("|900\r\n");
        sb.Append("PLANT|dz\\plants_sakhal\\tree\\t_piceaabies_3s.p3d|0|-3 0 -3|3 25 3\r\n");
        sb.Append("PLANT|dz\\plants\\tree\\t_stump_1.p3d|0|-1 0 -1|1 1 1\r\n");
        // things around every house the app has (as if Bohemia placed them): a wood pile beside it, something inside it
        // (must not be placed), a birch, a fence in front and a Nasdara oven (not in Europe)
        foreach (var m in DayZModels.Buildings().Where(m => m.Kind is "house" or "garage" or "shed"))
        {
            double hx = m.SizeX / 2, hz = m.SizeZ / 2;
            string pre = "NEAR|" + m.Path + "|0|";
            sb.Append(pre).Append(WoodPile).Append('|').Append(L(hx + 3)).Append(" 0|0 1|0.4|-1 -0.5 -0.6|1 0.5 0.6|1\r\n");
            sb.Append(pre).Append("dz\\structures\\residential\\misc\\misc_inside.p3d|0.5 0.5|1 0|0.3|-0.5 -0.3 -0.5|0.5 0.3 0.5|1\r\n");
            sb.Append(pre).Append(Birch).Append('|').Append(L(-hx - 5)).Append(" 2|0 1|-0.1|-3 0 -3|3 18 3|1\r\n");
            sb.Append(pre).Append("dz\\structures\\walls\\wall_wood1_5.p3d|0 ").Append(L(-hz - 4)).Append("|0 1|-0.02|-2.5 -1 -0.06|2.5 1 0.06|1\r\n");
            sb.Append(pre).Append("dz\\structures_takistan\\misc\\mud_oven.p3d|").Append(L(hx + 3)).Append(" 5|0 1|0.5|-1 -0.5 -1|1 0.5 1|1\r\n");
        }
        return sb.Append("END\r\n").ToString();
    }

    [Fact]
    public void ScansOfEveryMapArePutTogetherSavedAndRead()
    {
        var ch = BuildingScan.ParseAll(MapScan("chernarusplus", 1.2, false));
        var en = BuildingScan.ParseAll(MapScan("enoch", 1.4, true));
        Assert.Equal(new[] { "chernarusplus" }, ch.Worlds);
        Assert.Equal(900, ch.Plants.First(p => p.Model == Birch).Count);
        Assert.NotEmpty(ch.Dressing);
        Assert.All(en.Dressing, d => Assert.Equal("enoch", d.World));
        var all = BuildingScan.Merge(new[] { ch, en });
        Assert.Equal(new[] { "chernarusplus", "enoch" }, all.Worlds);
        var house = all.Models.Single(m => m.Class == "Land_House_1W01");
        Assert.Equal(4, house.GroundSamples);                     // its places on both maps
        Assert.Contains(all.Models, m => m.Class == "Land_Bliss_House");
        Assert.Equal(1800, all.Plants.First(p => p.Model == Birch).Count);
        // each map's sets around a building stay apart
        Assert.Equal(2, all.Dressing.Where(d => d.Model == WoodPile).Select(d => (d.Building, d.Set)).GroupBy(x => x.Building).First().Count());

        Assert.Equal("livonia", DayZModels.SetOf(@"dz\structures_bliss\residential\houses\house_bliss_1.p3d"));
        Assert.Equal("sakhal", DayZModels.SetOf(@"dz\plants_sakhal\tree\t_piceaabies_3s.p3d"));
        Assert.Equal("nasdara", DayZModels.SetOf(@"DZ/Structures_Takistan/misc/mud_oven.p3d"));
        Assert.Equal("chernarus", DayZModels.SetOf(WoodPile));
        Assert.Equal("leaftree", DayZModels.KindOf(Birch));
        Assert.Equal("conifer", DayZModels.KindOf(@"dz\plants_sakhal\tree\t_piceaabies_3s.p3d"));
        Assert.Equal("bush", DayZModels.KindOf(@"dz\plants_takistan\bush\b_tamarix_1s.p3d"));
        Assert.Equal("Livonia", BuildingScan.WorldTitle("enoch"));

        var dir = Path.Combine(Path.GetTempPath(), "dzaio_scan_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            BuildingScan.Save(dir, all);
            var back = BuildingScan.LoadAll(dir);
            Assert.Equal(all.Models.Count, back.Models.Count);
            Assert.Equal(all.Dressing.Count, back.Dressing.Count);
            Assert.Equal(all.Plants.Count, back.Plants.Count);
            Assert.Equal(all.Worlds, back.Worlds);
            // a scan saved by an older version (a list of buildings) is still read
            File.WriteAllText(BuildingScan.SavedPath(dir), System.Text.Json.JsonSerializer.Serialize(ch.Models));
            Assert.Equal(ch.Models.Count, BuildingScan.LoadAll(dir).Models.Count);
            Assert.Equal(ch.Models.Count, BuildingScan.Load(dir).Count);

            var mp = Path.Combine(dir, "mpmissions");
            foreach (var m in new[] { "dayzOffline.sakhal", "dayzOffline.chernarusplus", "dayzOffline.enoch", "dayzOffline.bad name", "other" }) Directory.CreateDirectory(Path.Combine(mp, m));
            Assert.Equal(new[] { "chernarusplus", "enoch", "sakhal" }, BuildingScan.Worlds(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void YardsAndPlantsFromEveryMapStandOnTheGround()
    {
        var all = BuildingScan.Merge(new[] { BuildingScan.ParseAll(MapScan("chernarusplus", 1.2, false)), BuildingScan.ParseAll(MapScan("enoch", 1.4, true)) });
        try
        {
            BuildingScan.Apply(all);
            Assert.Equal(new[] { "chernarusplus", "enoch" }, DayZModels.ScannedWorlds);
            var o = new RealMapOptions { Name = "Yards", Lat = Lat, Lon = Lon, Size = Size };
            // the trees: Livonia's birch here, never Sakhal's spruce this far south, never a stump
            var flora = WorldGen.FloraFor(o);
            Assert.Contains(Birch, flora.LeafTrees);
            Assert.DoesNotContain(flora.Conifers, p => p.Contains("sakhal"));
            Assert.DoesNotContain(flora.LeafTrees.Concat(flora.Bushes), p => p.Contains("stump"));
            Assert.DoesNotContain(Birch, WorldGen.FloraFor(new RealMapOptions { Lat = Lat, Lon = Lon, UseLivonia = false }).LeafTrees);
            Assert.Contains(@"dz\plants_sakhal\tree\t_piceaabies_3s.p3d", WorldGen.FloraFor(new RealMapOptions { Lat = 60, Lon = 30 }).Conifers);
            // Nasdara's look: in dry lands, not in the Alps
            var oven = new ModelInfo(@"dz\structures_takistan\residential\houses\mud_house.p3d", 8, 8, 4, 1, "house");
            Assert.True(WorldGen.StyleCost(o, oven) >= 1);
            Assert.Equal(0, WorldGen.StyleCost(new RealMapOptions { Lat = 34.5, Lon = 69.2 }, oven));
            Assert.True(WorldGen.StyleCost(new RealMapOptions { Lat = 34.5, Lon = 69.2 }, DayZModels.Find(@"dz\structures\residential\houses\house_1w01.p3d")!) > 0);

            var proj = new LocalProjection(Lat, Lon, Size);
            var w = WorldGen.Build(o, Hills(proj, 12, amp: 1.5, wave: 0.4), OsmData.Parse(Village(proj), proj));
            Assert.True(w.Stats.GetValueOrDefault("things around buildings (like on Bohemia's maps)") > 10, string.Join(", ", w.Stats.Select(kv => kv.Key + "=" + kv.Value)));
            Assert.DoesNotContain(w.Objects, x => x.Model.Contains("misc_inside") || x.Model.Contains("mud_oven"));
            Assert.Contains(w.Objects, x => x.Model == Birch);
            var piles = w.Objects.Where(x => x.Model == WoodPile).ToList();
            Assert.NotEmpty(piles);
            foreach (var x in piles)
            {
                double px = x.Matrix[9], y = x.Matrix[10], pz = x.Matrix[11], bottom = y - 0.5;
                // the side of the pile, along its own axes
                var (ax, az, fx, fz) = (x.Matrix[0], x.Matrix[2], x.Matrix[6], x.Matrix[8]);
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (var (a, f) in new[] { (-1.0, -0.6), (1.0, -0.6), (-1.0, 0.6), (1.0, 0.6), (0.0, 0.0) })
                {
                    double g = w.H(px + ax * a + fx * f, pz + az * a + fz * f);
                    lo = Math.Min(lo, g); hi = Math.Max(hi, g);
                }
                Assert.True(bottom <= lo + 0.06, $"a wood pile floats {bottom - lo:0.00} m");
                Assert.True(hi - bottom <= 0.6, $"a wood pile is buried {hi - bottom:0.00} m");
                // never in a building
                foreach (var b in w.Buildings)
                {
                    var d = new P2(px, pz) - b.Pos;
                    var (u, v) = (new P2(Math.Cos(b.Heading * Math.PI / 180), -Math.Sin(b.Heading * Math.PI / 180)), new P2(Math.Sin(b.Heading * Math.PI / 180), Math.Cos(b.Heading * Math.PI / 180)));
                    Assert.False(Math.Abs(d.Dot(u)) < b.Model.SizeX / 2 * 0.9 && Math.Abs(d.Dot(v)) < b.Model.SizeZ / 2 * 0.9, $"a wood pile in {b.Model.Name}");
                }
            }
            // the same settings make the same map
            var again = WorldGen.Build(o, Hills(proj, 12, amp: 1.5, wave: 0.4), OsmData.Parse(Village(proj), proj));
            Assert.Equal(w.Objects.Count, again.Objects.Count);
            // turned off: no yards
            var bare = WorldGen.Build(new RealMapOptions { Name = "Bare", Lat = Lat, Lon = Lon, Size = Size, Dressing = false }, Hills(proj, 12, amp: 1.5, wave: 0.4), OsmData.Parse(Village(proj), proj));
            Assert.DoesNotContain(bare.Objects, x => x.Model == WoodPile);
        }
        finally { DayZModels.ClearMeasured(); }
        Assert.Empty(DayZModels.ScannedPlants());
        Assert.Equal(0, DayZModels.DressingCount);
    }

    [Fact]
    public void OtherMapsBuildingsGetTheirLootSpotsFromThoseMapsMissions()
    {
        var dir = Path.Combine(Path.GetTempPath(), "dzaio_loot_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var proto = Path.Combine(dir, "mapgroupproto.xml");
            var limits = Path.Combine(dir, "cfglimitsdefinition.xml");
            var enoch = Path.Combine(dir, "enoch_proto.xml");
            File.WriteAllText(proto, "<?xml version=\"1.0\"?><prototype><group name=\"Land_House_1W01\"><usage name=\"Town\"/><container name=\"lootFloor\"><point pos=\"1 1 1\"/></container></group></prototype>");
            File.WriteAllText(limits, "<lists><categories><category name=\"tools\"/></categories><tags><tag name=\"floor\"/></tags><usageflags><usage name=\"Town\"/></usageflags><valueflags/></lists>");
            File.WriteAllText(enoch, "<prototype>" +
                "<group name=\"Land_House_Bliss_1\" lootmax=\"6\"><usage name=\"Town\"/><usage name=\"Lunapark\"/><container name=\"lootFloor\"><category name=\"tools\"/><tag name=\"floor\"/><category name=\"Unknown\"/><point pos=\"2 0.5 1\" range=\"0.5\" height=\"1\"/></container></group>" +
                "<group name=\"Land_House_1W01\"><usage name=\"Village\"/><container name=\"x\"><point pos=\"9 9 9\"/></container></group>" +
                "<group name=\"Land_NoPoints\"><usage name=\"Town\"/></group>" +
                "<group name=\"Land_NotOnTheMap\"><container name=\"x\"><point pos=\"1 1 1\"/></container></group></prototype>");
            var models = new[] { @"dz\structures\residential\houses\house_1w01.p3d", @"dz\structures_bliss\residential\houses\house_bliss_1.p3d", @"dz\structures_bliss\x\nopoints.p3d" };
            Assert.Equal(1, MissionWriter.BorrowLoot(models, proto, limits, new[] { enoch, Path.Combine(dir, "missing.xml") }));
            var names = MissionWriter.ProtoNames(proto);
            Assert.Contains("Land_House_Bliss_1", names.Keys);
            Assert.DoesNotContain("Land_NotOnTheMap", names.Keys);
            Assert.DoesNotContain("Land_NoPoints", names.Keys);
            var doc = System.Xml.Linq.XDocument.Load(proto);
            var g = doc.Root!.Elements("group").Single(e => (string?)e.Attribute("name") == "Land_House_Bliss_1");
            Assert.Equal(new[] { "Town" }, g.Elements("usage").Select(e => (string?)e.Attribute("name")));   // Lunapark isn't known here
            Assert.Equal(new[] { "tools" }, g.Descendants("category").Select(e => (string?)e.Attribute("name")));
            Assert.Single(doc.Root!.Elements("group"), e => (string?)e.Attribute("name") == "Land_House_1W01");  // Chernarus' own stays
            Assert.Equal(0, MissionWriter.BorrowLoot(models, proto, limits, new[] { enoch }));                  // done once
            Assert.Equal((byte)'<', File.ReadAllBytes(proto)[0]); // no BOM first: DayZ's own files never have one
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void StreetThingsStandBesideTheRoadsOnTheGround()
    {
        ScannedModel Prop(string cls, string model, double hx, double hy, double hz) =>
            new(cls, model, -hx, -0.1, -hz, hx, hy, hz) { Ground = 0.1, GroundSamples = 3 };
        var scan = new List<ScannedModel>
        {
            Prop("Land_BusStop_Village", @"dz\structures\residential\misc\busstop_village.p3d", 2, 2.5, 1),
            Prop("Land_Bench_1", @"dz\structures\residential\misc\bench_1.p3d", 1, 0.9, 0.4),
            Prop("Land_Playground_Swing", @"dz\structures\residential\misc\playground_swing.p3d", 1.5, 2.2, 1),
            Prop("Land_FuelStation_Feed", @"dz\structures\industrial\fuelstation\fuelstation_feed.p3d", 0.6, 1.8, 0.4),
            Prop("Land_Dumpster_1", @"dz\structures\residential\misc\dumpster_1.p3d", 1, 1.2, 0.7),
        };
        try
        {
            BuildingScan.Apply(scan);
            var proj = new LocalProjection(Lat, Lon, Size);
            var o = new RealMapOptions { Name = "Street", Lat = Lat, Lon = Lon, Size = Size };
            var w = WorldGen.Build(o, Hills(proj, 12, amp: 1.5, wave: 0.4), OsmData.Parse(Village(proj, streetThings: true), proj));
            string stats = string.Join(", ", w.Stats.Select(kv => kv.Key + "=" + kv.Value));
            Assert.True(w.Stats.GetValueOrDefault("street lamps") > 10, stats);
            Assert.Equal(1, w.Stats.GetValueOrDefault("street things: bus stops"));
            Assert.Equal(1, w.Stats.GetValueOrDefault("street things: benches"));
            Assert.True(w.Stats.GetValueOrDefault("street things: playground toys") >= 2, stats);
            Assert.Equal(2, w.Stats.GetValueOrDefault("street things: fuel pumps"));
            var street = new[] { new P2(200, 1280), new P2(900, 1290), new P2(1600, 1270), new P2(2360, 1280) };
            double ToStreet(double x, double z) => Enumerable.Range(0, street.Length - 1).Min(i => GeoMath.SegDist(new P2(x, z), street[i], street[i + 1]));
            var bus = Assert.Single(w.Objects, x => x.Model.Contains("busstop"));
            Assert.InRange(ToStreet(bus.X, bus.Z), 4.0, 10);    // beside the street (8 m wide), not on it
            // it faces the street: its front (model Z) points at it
            var front = new P2(bus.Matrix[6], bus.Matrix[8]);
            var toward = (new P2(900, 1290) - new P2(bus.X, bus.Z));
            Assert.True(Math.Abs(front.Dot(new P2(0, Math.Sign(toward.Z)))) > 0.9 && Math.Sign(front.Z) == Math.Sign(toward.Z), $"bus stop front {front}");
            foreach (var x in w.Objects.Where(x => x.Model.Contains("_lamp") || x.Model.Contains("busstop") || x.Model.Contains("bench") || x.Model.Contains("playground") || x.Model.Contains("fuelstation")))
            {
                var m = DayZModels.Find(x.Model)!;
                double line = x.Y - m.CenterY, lo = double.MaxValue;
                for (double a = -0.5; a <= 0.5; a += 0.5)
                    for (double b = -0.5; b <= 0.5; b += 0.5)
                        lo = Math.Min(lo, w.H(x.X + x.Matrix[0] * a * m.SizeX + x.Matrix[6] * b * m.SizeZ, x.Z + x.Matrix[2] * a * m.SizeX + x.Matrix[8] * b * m.SizeZ));
                Assert.True(line <= lo + 0.03, $"{m.Name} floats {line - lo:0.00} m");
                Assert.True(ToStreet(x.X, x.Z) > 4.0 || Math.Abs(x.Z - 1280) > 60, $"{m.Name} on the street at {x.X:0}, {x.Z:0}");
            }
            // the town's ground: pavements along the main street, driveways to the houses, never over the road
            Assert.True(w.Stats.GetValueOrDefault("streets with pavements") >= 1, stats);
            Assert.True(w.Stats.GetValueOrDefault("driveways") > 10, stats);
            int paved = 0, onRoad = 0;
            for (double x = 300; x < 2300; x += 1)
            {
                double zc = x < 900 ? 1280 + (x - 200) / 70 : x < 1600 ? 1290 - (x - 900) / 35 : 1270 + (x - 1600) / 76;
                if (w.CoverAt(x, zc) != Cover.Residential) continue;
                if (w.DetailAt(x, zc + 5) == Detail.Paved || w.DetailAt(x, zc - 5) == Detail.Paved) paved++;
                if (w.DetailAt(x, zc) != Detail.Asphalt) onRoad++;
            }
            Assert.True(paved > 300, $"pavement along {paved} m");
            Assert.True(onRoad < 20, $"{onRoad} m of the street lost its asphalt");
            var bare = WorldGen.Build(new RealMapOptions { Name = "Bare", Lat = Lat, Lon = Lon, Size = Size, StreetDetails = false, TownGround = false }, Hills(proj, 12, amp: 1.5, wave: 0.4), OsmData.Parse(Village(proj, streetThings: true), proj));
            Assert.DoesNotContain(bare.Objects, x => x.Model.Contains("_lamp") || x.Model.Contains("busstop"));
            Assert.False(bare.Stats.ContainsKey("driveways"));
        }
        finally { DayZModels.ClearMeasured(); }
    }

    /// <summary>A made-up satellite picture: meadow everywhere, a wood (dark green) where wood(x, z) says.</summary>
    private static Imagery Picture(LocalProjection proj, Func<double, double, bool> wood) =>
        Painted(proj, (x, z) => wood(x, z) ? ((byte)18, (byte)36, (byte)15) : ((byte)48, (byte)60, (byte)33));

    private static Imagery Painted(LocalProjection proj, Func<double, double, (byte R, byte G, byte B)> colour)
    {
        var tiles = new Dictionary<(int X, int Y), byte[]>();
        foreach (var (tx, ty) in Imagery.TilesFor(proj))
        {
            var px = new byte[256 * 256 * 3];
            for (int r = 0; r < 256; r++)
                for (int c = 0; c < 256; c++)
                {
                    var (la, lo) = WebMercator.LatLon(tx + (c + 0.5) / 256, ty + (r + 0.5) / 256, Imagery.Zoom);
                    var p = proj.ToWorld(la, lo);
                    var (R, G, B) = colour(p.X, p.Z);
                    int i = (r * 256 + c) * 3;
                    px[i] = R; px[i + 1] = G; px[i + 2] = B;
                }
            tiles[(tx, ty)] = px;
        }
        return new Imagery(proj, Imagery.Zoom, tiles);
    }

    [Fact]
    public void GroundTakesItsColourFromTheSatellitePicture()
    {
        var proj = new LocalProjection(Lat, Lon, Size);
        // bare brown soil in the west, green grass in the east, a white roof (as bright as a cloud) at 1800, 500
        var sat = Painted(proj, (x, z) => Math.Abs(x - 1800) < 30 && Math.Abs(z - 500) < 30 ? ((byte)250, (byte)250, (byte)250)
            : x < 1200 ? ((byte)95, (byte)70, (byte)45) : ((byte)40, (byte)66, (byte)28));
        // blends from one pixel to the next, also across tiles
        var a = sat.Smooth(600, 300)!.Value;
        Assert.InRange(a.R, 94.9, 95.1);
        var edge = sat.Smooth(1200, 300)!.Value;
        Assert.InRange(edge.R, 40.5, 94.5);
        var o = new RealMapOptions { Name = "Colours", Lat = Lat, Lon = Lon, Size = Size, Forests = false };
        var w = WorldGen.Build(o, Hills(proj), OsmData.Parse(Village(proj), proj), null, default, sat);
        var plain = WorldGen.Build(new RealMapOptions { Name = "Colours", Lat = Lat, Lon = Lon, Size = Size, Forests = false, SatelliteColours = false }, Hills(proj), OsmData.Parse(Village(proj), proj), null, default, sat);
        Assert.NotNull(w.Sat);
        Assert.Null(plain.Sat);
        (double R, double G, double B) Mean(World world, double x0, double x1, double z0, double z1, bool roads)
        {
            double r = 0, g = 0, b = 0; int n = 0;
            for (double x = x0; x < x1; x += 7)
                for (double z = z0; z < z1; z += 7)
                {
                    bool road = world.DetailAt(x, z) is Detail.Asphalt or Detail.Gravel or Detail.Dirt or Detail.Paved or Detail.Building;
                    if (road != roads) continue;
                    var c = TerrainWriter.SatColour(world, world.SGrid.Col(x), world.SGrid.Row(z));
                    r += c.R; g += c.G; b += c.B; n++;
                }
            Assert.True(n > 20);
            return (r / n, g / n, b / n);
        }
        // the fields and meadows take the picture's colour: brown in the west, green in the east
        var west = Mean(w, 200, 1000, 200, 1000, false);
        var east = Mean(w, 1500, 2300, 1500, 2300, false);
        Assert.True(west.R - west.G > 8, $"west {west}");
        Assert.True(east.G - east.R > 12, $"east {east}");
        var pw = Mean(plain, 200, 1000, 200, 1000, false);
        Assert.True(west.R - west.G > pw.R - pw.G + 8, $"west {west} without {pw}");
        // the white roof doesn't make a patch of snow
        var roof = TerrainWriter.SatColour(w, w.SGrid.Col(1800), w.SGrid.Row(500));
        Assert.True(roof.R < 200 && roof.G < 200 && roof.B < 200, $"roof {roof}");
        // the roads keep their own colour: the same with or without the picture, near enough
        var road = Mean(w, 200, 1000, 1240, 1320, true);
        var proad = Mean(plain, 200, 1000, 1240, 1320, true);
        Assert.InRange(road.R - proad.R, -12, 12);
        Assert.InRange(road.G - proad.G, -12, 12);
    }

    [Fact]
    public void CarWrecksLieOnTheGroundBesideTheRoads()
    {
        const string Sedan = @"dz\structures\wrecks\cars\wreck_sedan_02_red.p3d", Heli = @"dz\structures\wrecks\aircraft\wreck_mi8.p3d";
        string L(double v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var sb = new System.Text.StringBuilder("DZMM_BUILDINGS 2 3\r\nWORLD chernarusplus\r\n");
        sb.Append("Land_House_1W01|dz\\structures\\residential\\houses\\house_1w01.p3d|-4.5 -2.1 -6|4.5 5.9 6\r\nAREAS 4\r\nAREA 4\r\n");
        // a car Bohemia left near two houses (its origin 0.6 m above the ground) and a helicopter wreck (not a car)
        foreach (var (dy, at) in new[] { (0.55, 8.0), (0.65, 10.0), (0.6, 12.0) })
            sb.Append("NEAR|dz\\structures\\residential\\houses\\house_1w01.p3d|0|").Append(Sedan).Append('|').Append(L(at)).Append(" 0|0 1|").Append(L(dy)).Append("|-0.95 -0.6 -2.3|0.95 0.9 2.3|1\r\n");
        sb.Append("NEAR|dz\\structures\\residential\\houses\\house_1w01.p3d|0|").Append(Heli).Append("|20 0|0 1|1|-3 -1 -9|3 3 9|1\r\n");
        try
        {
            BuildingScan.Apply(BuildingScan.ParseAll(sb.Append("END\r\n").ToString()));
            var cars = DayZModels.Wrecks();
            var car = Assert.Single(cars);
            Assert.Equal(Sedan, car.Path);
            Assert.Equal(0.6, car.CenterY);
            var proj = new LocalProjection(Lat, Lon, Size);
            var o = new RealMapOptions { Name = "Wrecks", Lat = Lat, Lon = Lon, Size = Size };
            var w = WorldGen.Build(o, Hills(proj, 12, amp: 1.5, wave: 0.4), OsmData.Parse(Village(proj, mainRoad: true), proj));
            string stats = string.Join(", ", w.Stats.Select(kv => kv.Key + "=" + kv.Value));
            // the ones along the roads and in car parks (the dressing may also leave one beside a house, as Bohemia did)
            var placed = w.LootExtras.Where(b => b.Model.Path == Sedan).Select(b => b.Obj!).ToList();
            Assert.True(placed.Count >= 2, stats);
            Assert.Equal(placed.Count, (int)w.Stats.GetValueOrDefault("car wrecks"));
            Assert.All(placed, x => Assert.Contains(x, w.Objects));
            Assert.True(w.Stats.GetValueOrDefault("car wrecks: on roads") >= 3, stats);
            Assert.True(w.Stats.GetValueOrDefault("car wrecks: in car parks") >= 1, stats);
            Assert.DoesNotContain(w.Objects, x => x.Model == Heli);
            foreach (var x in placed)
            {
                double px = x.Matrix[9], y = x.Matrix[10], pz = x.Matrix[11];
                // its axes: the length (model Z) along the ground, the up axis square to it
                var (fx, fy, fz) = (x.Matrix[6], x.Matrix[7], x.Matrix[8]);
                var (ux, uy, uz) = (x.Matrix[3], x.Matrix[4], x.Matrix[5]);
                Assert.InRange(fx * ux + fy * uy + fz * uz, -1e-3, 1e-3);
                Assert.True(uy > 0.9);
                double fl = Math.Sqrt(fx * fx + fz * fz);
                // its middle stands where Bohemia stands it over the ground, near enough (the ground slopes)
                double ground = w.H(px, pz);
                Assert.InRange(y - ground, 0.6 - 0.3, 0.6 + 0.06);
                // its ends neither float nor sink: 2.3 m along its length
                foreach (var s2 in new[] { -1.0, 1.0 })
                {
                    double ex = px + fx / fl * 2.3 * s2, ez = pz + fz / fl * 2.3 * s2;
                    double ey = y - 0.6 + fy / Math.Sqrt(fx * fx + fy * fy + fz * fz) * 2.3 * s2;
                    Assert.InRange(ey - w.H(ex, ez), -0.35, 0.15);
                }
                Assert.False(w.DetailAt(px, pz) is Detail.Building, "a wreck on a building's ground");
                Assert.NotEqual(Cover.Water, w.CoverAt(px, pz));
                foreach (var b in w.Buildings)
                {
                    var d = new P2(px, pz) - b.Pos;
                    var (u, v) = (new P2(Math.Cos(b.Heading * Math.PI / 180), -Math.Sin(b.Heading * Math.PI / 180)), new P2(Math.Sin(b.Heading * Math.PI / 180), Math.Cos(b.Heading * Math.PI / 180)));
                    Assert.False(Math.Abs(d.Dot(u)) < b.Model.SizeX / 2 && Math.Abs(d.Dot(v)) < b.Model.SizeZ / 2, $"a wreck in {b.Model.Name}");
                }
            }
            // the same settings make the same wrecks; turned off, none
            var again = WorldGen.Build(o, Hills(proj, 12, amp: 1.5, wave: 0.4), OsmData.Parse(Village(proj, mainRoad: true), proj));
            Assert.Equal(placed.Count, again.LootExtras.Count);
            var off = WorldGen.Build(new RealMapOptions { Name = "Wrecks", Lat = Lat, Lon = Lon, Size = Size, Wrecks = false }, Hills(proj, 12, amp: 1.5, wave: 0.4), OsmData.Parse(Village(proj, mainRoad: true), proj));
            Assert.Empty(off.LootExtras);
            Assert.Equal(0, off.Stats.GetValueOrDefault("car wrecks"));
        }
        finally { DayZModels.ClearMeasured(); }
        Assert.Empty(DayZModels.Wrecks());
    }

    [Fact]
    public void TreesGrowWhereTheSatellitePictureShowsThem()
    {
        // the colours measured on Sentinel-2 cloudless: woods, meadows, a town, water
        Assert.True(Imagery.CanopyOf(18, 36, 15) > 0.9);
        Assert.True(Imagery.CanopyOf(16, 32, 14) > 0.9);
        Assert.Equal(0, Imagery.CanopyOf(48, 60, 33));
        Assert.Equal(0, Imagery.CanopyOf(77, 69, 44));
        Assert.Equal(0, Imagery.CanopyOf(20, 26, 34));
        Assert.Null(Imagery.Decode(new byte[] { 1, 2, 3 }));

        var proj = new LocalProjection(Lat, Lon, Size);
        // a wood OpenStreetMap hasn't drawn (300 to 700 by 1700 to 2200), a row of trees along a field (x 1000) and
        // garden trees in the village (every 40 m at z 1200)
        static bool Garden(double x, double z) => x is > 600 and < 1400 && Math.Abs(z - 1200) < 6 && Math.Abs((x - 600) % 40 - 20) < 6;
        // and a wood inside the farmland (1600 to 2200 by 350 to 850) that OpenStreetMap drew as one big field
        var sat = Picture(proj, (x, z) => x is > 300 and < 700 && z is > 1700 and < 2200 || Math.Abs(x - 1000) < 5 && z is > 300 and < 900 || Garden(x, z)
            || x is > 1700 and < 1900 && z is > 450 and < 750);
        Assert.Equal((18, 36, 15), sat.At(500, 1950)!.Value);
        Assert.Equal((48, 60, 33), sat.At(1500, 300)!.Value);
        var o = new RealMapOptions { Name = "Sat", Lat = Lat, Lon = Lon, Size = Size };
        var w = WorldGen.Build(o, Hills(proj), OsmData.Parse(Village(proj), proj), null, default, sat);
        string stats = string.Join(", ", w.Stats.Select(kv => kv.Key + "=" + kv.Value));
        Assert.InRange(w.Stats.GetValueOrDefault("woods from the satellite picture (ha)"), 20, 27);   // 400 × 500 m = 20 ha, and 6 ha in the farmland
        Assert.Equal(Cover.Forest, w.CoverAt(500, 1950));
        Assert.NotEqual(Cover.Forest, w.CoverAt(1500, 300));
        // the wood in the farmland becomes forest; the fields around it stay fields
        Assert.Equal(Cover.Forest, w.CoverAt(1800, 600));
        Assert.Equal(Cover.Farm, w.CoverAt(2050, 600));
        Assert.InRange(w.Stats.GetValueOrDefault("woods from the satellite picture: in farmland (ha)"), 4.5, 6.5);   // 200 × 300 m = 6 ha
        bool Plant(WrpObject x) => DayZModels.KindOf(x.Model) is "conifer" or "leaftree" or "bush";
        Assert.True(w.Objects.Count(x => Plant(x) && x.X is > 320 and < 680 && x.Z is > 1720 and < 2180) > 500, stats);
        // the tree row becomes a strip of wood; the garden trees stay in the village's gardens
        Assert.True(w.Objects.Count(x => Plant(x) && Math.Abs(x.X - 1000) < 12 && x.Z is > 300 and < 900) > 20, stats);
        Assert.Equal(Cover.Residential, w.CoverAt(620, 1200));
        Assert.True(w.Stats.GetValueOrDefault("trees from the satellite picture") + w.Stats.GetValueOrDefault("bushes from the satellite picture") >= 3, stats);
        // never on a road
        foreach (var x in w.Objects.Where(Plant))
            Assert.NotEqual(Detail.Asphalt, w.DetailAt(x.X, x.Z));
        // without the picture (or with the option off) none of it
        var off = WorldGen.Build(o, Hills(proj), OsmData.Parse(Village(proj), proj), null, default, null);
        Assert.NotEqual(Cover.Forest, off.CoverAt(500, 1950));
        var no = WorldGen.Build(new RealMapOptions { Name = "Sat", Lat = Lat, Lon = Lon, Size = Size, SatelliteTrees = false }, Hills(proj), OsmData.Parse(Village(proj), proj), null, default, sat);
        Assert.NotEqual(Cover.Forest, no.CoverAt(500, 1950));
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
        {
            Assert.True(statement.Split('+').Length - 1 <= 10, statement);
            // Enforce works a sum out in the type it's put into: % in a float sum is "Unknown operator '%'", and / divides
            // as decimals there, so whole-number sums go into an int first
            if (System.Text.RegularExpressions.Regex.IsMatch(statement, @"^\s*float\s+\w+\s*="))
                Assert.DoesNotContain("%", statement);
        }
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
        // an old scan mission of the user's with the name earlier versions used is never touched
        var oldScan = Path.Combine(t.Path, "mpmissions", "dzmm_scan.chernarusplus");
        Directory.CreateDirectory(oldScan);
        var s = BuildingScan.Prepare(t.Path);
        Assert.Matches(@"^-config=dzaio_scan_[0-9a-f]+\.cfg ", s.Args);
        Assert.Contains("-port=" + BuildingScan.Port, s.Args);
        Assert.Contains("-profiles=" + Path.GetFileName(s.Profile), s.Args);
        Assert.Equal(Path.Combine(s.Profile, BuildingScan.OutputFile), s.Output);
        var mission = Path.Combine(t.Path, "mpmissions", s.Mission);
        Assert.Equal(BuildingScan.InitC(), File.ReadAllText(Path.Combine(mission, "init.c")));
        Assert.True(File.Exists(Path.Combine(mission, "cfgeconomycore.xml")));
        Assert.False(Directory.Exists(Path.Combine(mission, "storage_1")));
        var config = Assert.Single(s.Items.Files);
        Assert.Equal($"\"{s.Mission}\"", ConfigPatcher.GetCfgValue(File.ReadAllText(config), "template"));
        Assert.Contains("dayzOffline.chernarusplus", File.ReadAllText(Path.Combine(t.Path, "serverDZ.cfg"))); // the real one is untouched
        s.Items.Clean();
        Assert.False(Directory.Exists(mission));
        Assert.False(File.Exists(config));
        Assert.False(Directory.Exists(s.Profile));
        Assert.True(Directory.Exists(oldScan));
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

    // ---------------------------------------------------------------- the 3D editor
    private static float[] Mat(MapWorld gen, int i) => gen.Matrix.Skip(i * 12).Take(12).ToArray();

    private static void Near(float[] want, float[] got, double tol = 1e-3)
    {
        Assert.Equal(want.Length, got.Length);
        for (int k = 0; k < want.Length; k++) Assert.True(Math.Abs(want[k] - got[k]) <= tol, $"[{k}] want {want[k]}, got {got[k]}");
    }

    /// <summary>The page's save: one building deleted, one tree moved, a rock placed and the ground raised 3 m in one block.</summary>
    private static (PageEdits P, int House, int Tree, float[] Moved, int Bx, int By) SomeChanges(MapWorld gen)
    {
        int house = Enumerable.Range(0, gen.Count).First(i => DayZModels.IsBuilding(gen.ModelOf(i)));
        int tree = Enumerable.Range(0, gen.Count).First(i => DayZModels.KindOf(gen.ModelOf(i)) is "conifer" or "leaftree");
        var moved = Mat(gen, tree);
        moved[9] += 7; moved[11] -= 3; moved[10] = (float)gen.H(moved[9], moved[11]) + 2.5f;
        var rock = WrpObject.Upright(DayZModels.Rocks[0], 1500, gen.H(1500, 1500) + 1, 1500, 30).Matrix;
        const int B = 32; int bx = 10, by = 12;
        var block = new float[B * B];
        for (int r = 0; r < B; r++) for (int c = 0; c < B; c++) block[r * B + c] = gen.Heights[(by * B + r) * gen.Grid + bx * B + c] + 3;
        var p = new PageEdits
        {
            Removed = new[] { house },
            ChangedIndex = new[] { tree }, ChangedModel = new[] { gen.ModelOf(tree) }, ChangedMatrix = moved,
            AddedId = new[] { 0 }, AddedModel = new[] { DayZModels.Rocks[0] }, AddedMatrix = rock,
            Block = B, TerrainBlocks = new[] { bx, by }, TerrainData = block,
        };
        return (p, house, tree, moved, bx, by);
    }

    [Fact]
    public void TheEditorsChangesStayWhenTheMapIsMadeAgain()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        Assert.Empty(MapEditor.AfterMake(w, t.Path, "first"));
        var gen = MapWorld.Load(MapEditor.FileOf(t.Path, MapEditor.GeneratedFile));
        Assert.Equal("first", gen.Stamp);
        Assert.Equal(w.Objects.Count, gen.Count);
        Assert.Equal(w.Heights, gen.Heights);
        Assert.Equal(w.L.Cell, gen.Cell);

        var (p, house, tree, moved, bx, by) = SomeChanges(gen);
        var (e, terrain, ids) = MapEditor.FromPage(gen, null, w.Options, p);
        Assert.Equal(new[] { 1 }, ids);
        Assert.Single(e.Removed); Assert.Single(e.Moved); Assert.Single(e.Added);
        Assert.Equal(2, e.NextId);
        Assert.NotNull(terrain);
        Assert.Equal(32 * 32, terrain!.Count(v => !float.IsNaN(v)));
        MapEditor.SaveEdits(t.Path, e);
        MapEditor.SaveTerrain(t.Path, terrain);

        var a = MapEditor.Apply(gen, MapEditor.LoadEdits(t.Path)!, MapEditor.LoadTerrain(t.Path, gen.Grid));
        Assert.Equal(gen.Count, a.Objects.Count); // one deleted, one placed
        Assert.Equal(new[] { house }, a.RemovedIndex);
        Assert.Equal(Enumerable.Range(0, a.Objects.Count), a.Objects.Select(o => o.Id));
        Near(moved, a.Objects[a.Origin.IndexOf(tree)].Matrix);
        Assert.True(a.Changed[a.Origin.IndexOf(tree)]);
        Assert.Equal(-1, a.Origin[^1]);
        Assert.Equal(DayZModels.Rocks[0], a.Objects[^1].Model);
        // the map maker's objects in the raised block went up with the ground; the others stayed
        double x0 = bx * 32 * gen.Cell, z0 = by * 32 * gen.Cell, span = 31 * gen.Cell;
        var inBlock = Enumerable.Range(0, a.Objects.Count).Where(k => a.Origin[k] >= 0 && !a.Changed[k])
            .Where(k => a.Objects[k].X > x0 + gen.Cell && a.Objects[k].X < x0 + span - gen.Cell && a.Objects[k].Z > z0 + gen.Cell && a.Objects[k].Z < z0 + span - gen.Cell).ToList();
        Assert.True(inBlock.Count > 10, $"objects in the raised block: {inBlock.Count}");
        foreach (var k in inBlock) Assert.Equal(gen.Matrix[a.Origin[k] * 12 + 10] + 3, a.Objects[k].Y, 2);
        var outside = Enumerable.Range(0, a.Objects.Count).First(k => a.Origin[k] >= 0 && !a.Changed[k] && a.Objects[k].X > x0 + 400);
        Assert.Equal(gen.Matrix[a.Origin[outside] * 12 + 10], a.Objects[outside].Y);

        // the map made again (same place and settings): the same changes on it
        var w2 = MakeWorld();
        var notes = MapEditor.AfterMake(w2, t.Path, "second");
        Assert.Contains(notes, n => n.StartsWith("Your 3D changes are on the new map: 1 deleted, 1 moved, 1 placed, ground changed"));
        Assert.Equal(w.Objects.Count, w2.Objects.Count);
        Assert.DoesNotContain(w2.Objects, o => o.Model == gen.ModelOf(house) && Math.Abs(o.X - gen.X(house)) < 0.01 && Math.Abs(o.Z - gen.Z(house)) < 0.01);
        Assert.Contains(w2.Objects, o => o.Model == gen.ModelOf(tree) && Math.Abs(o.X - moved[9]) < 0.01 && Math.Abs(o.Z - moved[11]) < 0.01);
        Assert.Contains(w2.Objects, o => o.Model == DayZModels.Rocks[0] && Math.Abs(o.X - 1500) < 0.01);
        Assert.Equal(w.Buildings.Count - 1, w2.Buildings.Count);
        int cell = (by * 32 + 5) * gen.Grid + bx * 32 + 5;
        Assert.Equal(gen.Heights[cell] + 3, w2.Heights[cell], 3);
        // generated.dat is the new map as made, and the changes were written again for it
        var gen2 = MapWorld.Load(MapEditor.FileOf(t.Path, MapEditor.GeneratedFile));
        Assert.Equal("second", gen2.Stamp);
        Assert.Equal(gen.Heights, gen2.Heights);
        var e2 = MapEditor.LoadEdits(t.Path)!;
        Assert.Single(e2.Removed); Assert.Single(e2.Moved); Assert.Single(e2.Added);
        Assert.Equal(1, e2.Added[0].Id);
        // buildings found again from the objects have the made place, heading and height
        var b0 = MapEditor.BuildingsOf(w.Objects).First();
        var wb = w.Buildings.First(b => Math.Abs(b.Pos.X - b0.Pos.X) < 0.01 && Math.Abs(b.Pos.Z - b0.Pos.Z) < 0.01);
        Assert.Equal(wb.Model.Path, b0.Model.Path);
        Assert.Equal(GeoMath.NormHeading(wb.Heading), b0.Heading, 2);
        Assert.Equal(wb.Y, b0.Y, 2);
    }

    [Fact]
    public void ChangesForAnotherPlaceOrHillHeightAreLeftOut()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        MapEditor.AfterMake(w, t.Path, "a");
        var gen = MapWorld.Load(MapEditor.FileOf(t.Path, MapEditor.GeneratedFile));
        var (p, _, _, _, _, _) = SomeChanges(gen);
        var (e, terrain, _) = MapEditor.FromPage(gen, null, w.Options, p);

        // other hill heights: the ground changes don't fit any more, the objects do
        e.HeightScale = 1.5;
        MapEditor.SaveEdits(t.Path, e);
        MapEditor.SaveTerrain(t.Path, terrain);
        var w2 = MakeWorld();
        var notes = MapEditor.AfterMake(w2, t.Path, "b");
        Assert.Contains(notes, n => n.Contains("another hill height"));
        Assert.Equal(gen.Heights, w2.Heights);
        Assert.False(File.Exists(MapEditor.FileOf(t.Path, MapEditor.TerrainFile)));
        Assert.Contains(w2.Objects, o => o.Model == DayZModels.Rocks[0]);

        // another place: nothing of it is used, and the changes are kept aside
        var e2 = MapEditor.LoadEdits(t.Path)!;
        e2.Lat += 0.5;
        MapEditor.SaveEdits(t.Path, e2);
        var w3 = MakeWorld();
        notes = MapEditor.AfterMake(w3, t.Path, "c");
        Assert.Contains(notes, n => n.Contains("another place"));
        Assert.DoesNotContain(w3.Objects, o => o.Model == DayZModels.Rocks[0] && Math.Abs(o.X - 1500) < 0.01);
        Assert.False(File.Exists(MapEditor.FileOf(t.Path, MapEditor.EditsFile)));
        Assert.Single(Directory.GetFiles(MapEditor.EditorDir(t.Path), "edits-other-place-*.json"));
    }

    [Fact]
    public void ChecksWhatTheEditorPageSends()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        MapEditor.AfterMake(w, t.Path, "a");
        var gen = MapWorld.Load(MapEditor.FileOf(t.Path, MapEditor.GeneratedFile));
        int tree = Enumerable.Range(0, gen.Count).First(i => DayZModels.KindOf(gen.ModelOf(i)) == "conifer");
        var place = WrpObject.Upright(DayZModels.Rocks[1], 900, 500, 900, 0).Matrix;
        PageEdits Add(string model, float[] m, int id = 0) => new() { AddedId = new[] { id }, AddedModel = new[] { model }, AddedMatrix = m };

        Assert.Throws<ArgumentException>(() => MapEditor.FromPage(gen, null, w.Options, Add(@"dz\nothing\madeup.p3d", place)));
        Assert.Throws<ArgumentException>(() => MapEditor.FromPage(gen, null, w.Options, Add(@"..\..\evil.p3d", place)));
        var outside = (float[])place.Clone(); outside[9] = Size + 500;
        Assert.Throws<ArgumentException>(() => MapEditor.FromPage(gen, null, w.Options, Add(DayZModels.Rocks[1], outside)));
        var broken = (float[])place.Clone(); broken[4] = float.NaN;
        Assert.Throws<ArgumentException>(() => MapEditor.FromPage(gen, null, w.Options, Add(DayZModels.Rocks[1], broken)));
        Assert.Throws<ArgumentException>(() => MapEditor.FromPage(gen, null, w.Options, new PageEdits { Removed = new[] { gen.Count } }));
        Assert.Throws<ArgumentException>(() => MapEditor.FromPage(gen, null, w.Options, new PageEdits { Block = 32, TerrainBlocks = new[] { 0, 0 }, TerrainData = new float[10] }));

        // a tree "moved" back to where it was isn't a change; one turned into a bush is deleted and placed again
        var same = new PageEdits { ChangedIndex = new[] { tree }, ChangedModel = new[] { gen.ModelOf(tree) }, ChangedMatrix = Mat(gen, tree) };
        var (e1, terr, _) = MapEditor.FromPage(gen, null, w.Options, same);
        Assert.True(e1.Empty);
        Assert.Null(terr);
        var swap = new PageEdits { ChangedIndex = new[] { tree }, ChangedModel = new[] { DayZModels.Bushes[0] }, ChangedMatrix = Mat(gen, tree) };
        var (e2, _, _) = MapEditor.FromPage(gen, null, w.Options, swap);
        Assert.Single(e2.Removed);
        Assert.Equal(DayZModels.Bushes[0], Assert.Single(e2.Added).M);

        // placed objects keep their ids, new ones (and a repeated id) get the next ones
        var old = new MapEdits { NextId = 8 };
        var many = new PageEdits
        {
            AddedId = new[] { 5, 0, 5, 12 }, AddedModel = Enumerable.Repeat(DayZModels.Rocks[1], 4).ToArray(),
            AddedMatrix = Enumerable.Range(0, 4).SelectMany(k => WrpObject.Upright(DayZModels.Rocks[1], 900 + k * 10, 500, 900, 0).Matrix).ToArray(),
        };
        var (e3, _, ids) = MapEditor.FromPage(gen, old, w.Options, many);
        Assert.Equal(new[] { 5, 13, 14, 12 }, ids);
        Assert.Equal(15, e3.NextId);
        Assert.Equal(ids, e3.Added.Select(x => x.Id));
        // the ground under a placed object is kept with it, so it stays on the ground if the ground changes
        Assert.Equal(gen.H(900, 900), e3.Added[0].G, 3);
    }

    [Fact]
    public void WritesTheEditorsWorldAndGround()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        TerrainWriter.Write(w, t.Path);
        MapEditor.AfterMake(w, t.Path, "a");
        var gen = MapWorld.Load(MapEditor.FileOf(t.Path, MapEditor.GeneratedFile));
        var (p, house, tree, _, _, _) = SomeChanges(gen);
        var (e, terrain, _) = MapEditor.FromPage(gen, null, w.Options, p);
        var a = MapEditor.Apply(gen, e, terrain);
        var file = MapEditor.FileOf(t.Path, MapEditor.WorldFile);
        var models = MapEditor.WriteWorld(file, gen, a);

        using (var r = new BinaryReader(File.OpenRead(file)))
        {
            Assert.Equal("DZE1", Encoding.ASCII.GetString(r.ReadBytes(4)));
            Assert.Equal(1, r.ReadInt32());
            Assert.Equal(gen.Grid, r.ReadInt32());
            Assert.Equal((float)gen.Cell, r.ReadSingle());
            Assert.Equal(Size, r.ReadInt32());
            Assert.Equal(1, r.ReadInt32()); // the ground was changed: both heights follow
            int n = r.ReadInt32(), removed = r.ReadInt32();
            Assert.Equal(a.Objects.Count, n);
            Assert.Equal(1, removed);
            var now = Enumerable.Range(0, gen.Grid * gen.Grid).Select(_ => r.ReadSingle()).ToArray();
            var made = Enumerable.Range(0, gen.Grid * gen.Grid).Select(_ => r.ReadSingle()).ToArray();
            Assert.Equal(a.Heights, now);
            Assert.Equal(gen.Heights, made);
            var model = Enumerable.Range(0, n).Select(_ => r.ReadInt32()).ToArray();
            var origin = Enumerable.Range(0, n).Select(_ => r.ReadInt32()).ToArray();
            var flags = Enumerable.Range(0, n).Select(_ => r.ReadInt32()).ToArray();
            Assert.All(model, m => Assert.InRange(m, 0, models.Count - 1));
            Assert.Equal(a.Origin, origin);
            Assert.Equal(2, flags.Count(f => f == 1)); // the moved tree and the placed rock
            Assert.Equal(DayZModels.Rocks[0], models[model[n - 1]]);
            var m0 = Enumerable.Range(0, 12).Select(_ => r.ReadSingle()).ToArray();
            Assert.Equal(a.Objects[0].Matrix, m0);
            r.BaseStream.Seek(32 + 2L * gen.Grid * gen.Grid * 4 + 3L * n * 4 + 48L * n, SeekOrigin.Begin);
            Assert.Equal(house, r.ReadInt32());
            Assert.Equal(r.BaseStream.Length, r.BaseStream.Position);
        }

        // the ground texture is the satellite tiles put together (row 0 north); smaller ones are averages
        var full = MapEditor.Ground(t.Path, w.L)!.Value;
        Assert.Equal(w.L.SatPx, full.N);
        var t00 = Png.Decode(File.ReadAllBytes(Path.Combine(t.Path, "png", "data", "layers", "s_000_000_lco.png")));
        var t10 = Png.Decode(File.ReadAllBytes(Path.Combine(t.Path, "png", "data", "layers", "s_001_000_lco.png")));
        byte[] Px(Image8 img, int x, int y) => img.Data.Skip((y * 512 + x) * img.Channels).Take(3).ToArray();
        byte[] At(int x, int y) => full.Rgb.Skip((y * full.N + x) * 3).Take(3).ToArray();
        Assert.Equal(Px(t00, 116, 116), At(100, 100));
        Assert.Equal(Px(t10, 36, 26), At(500, 10));
        var small = MapEditor.Ground(t.Path, w.L, 640)!.Value;
        Assert.Equal(640, small.N);
        Assert.Equal(MapEditor.Shrink(full.Rgb, full.N, 640), small.Rgb);
    }

    [Fact]
    public void SavesTheChangesIntoTheMapsFiles()
    {
        using var t = new TempDir();
        var w = MakeWorld();
        TerrainWriter.Write(w, t.Path);
        MapEditor.AfterMake(w, t.Path, "a");
        var gen = MapWorld.Load(MapEditor.FileOf(t.Path, MapEditor.GeneratedFile));
        var mission = MissionWriter.MissionName("TestMap");
        var md = Path.Combine(t.Path, "mission", mission);
        Directory.CreateDirectory(Path.Combine(md, "env"));
        var classes = w.Buildings.Select(b => "Land_" + Path.GetFileNameWithoutExtension(b.Model.Path.Replace('\\', '/'))).Distinct();
        File.WriteAllText(Path.Combine(md, "mapgroupproto.xml"), "<prototype>" + string.Concat(classes.Select(c => $"<group name=\"{c}\" lootmax=\"5\"><usage name=\"Town\"/></group>")) + "</prototype>");
        File.WriteAllText(Path.Combine(md, "env", "zombie_territories.xml"),
            "<territory-type><territory color=\"1\"><zone name=\"InfectedVillage\" smin=\"0\" smax=\"0\" dmin=\"1\" dmax=\"3\" x=\"1\" z=\"1\" r=\"50\"/></territory></territory-type>");
        File.WriteAllText(Path.Combine(md, "env", "cattle_territories.xml"),
            "<territory-type><territory color=\"2\"><zone name=\"Graze\" smin=\"0\" smax=\"0\" dmin=\"2\" dmax=\"4\" x=\"7\" z=\"7\" r=\"60\"/></territory></territory-type>");
        var cattleBefore = File.ReadAllText(Path.Combine(md, "env", "cattle_territories.xml"));
        var previewBefore = File.ReadAllBytes(Path.Combine(t.Path, "preview.png"));

        var (p, house, _, _, _, _) = SomeChanges(gen);
        var (e, terrain, _) = MapEditor.FromPage(gen, null, w.Options, p);
        var a = MapEditor.Apply(gen, e, terrain);
        var log = MapEditor.WriteMap(t.Path, w.Options, mission, null, a, gen, groundChanged: true);
        Assert.Contains(log, l => l.StartsWith("Saved the world file"));
        Assert.Contains(log, l => l.StartsWith("Loot:"));
        Assert.Contains(log, l => l.StartsWith("Infected:"));

        var wrp = WrpFile.Load(Path.Combine(t.Path, "source", "TestMap", "world", "testmap.wrp"));
        Assert.Equal(a.Objects.Count, wrp.Objects.Count);
        Assert.Equal(a.Heights, wrp.Heights);
        Assert.Equal(w.L.Land * w.L.Land, wrp.Cells.Length);
        Assert.NotEmpty(wrp.Materials);
        Assert.DoesNotContain(wrp.Objects, o => o.Model == gen.ModelOf(house) && Math.Abs(o.X - gen.X(house)) < 0.01 && Math.Abs(o.Z - gen.Z(house)) < 0.01);
        Assert.Empty(WrpFile.Load(Path.Combine(t.Path, "source", "TestMap", "world", "testmap.wrp"), objects: false).Objects);

        var groups = XDocument.Load(Path.Combine(md, "mapgrouppos.xml")).Root!.Elements("group").ToList();
        Assert.Equal(w.Buildings.Count - 1, groups.Count);
        Assert.DoesNotContain(groups, g => ((string)g.Attribute("pos")!).StartsWith(gen.X(house).ToString("0.000000", Inv) + " "));
        Assert.NotEmpty(XDocument.Load(Path.Combine(md, "env", "zombie_territories.xml")).Root!.Elements("territory"));
        Assert.Equal(cattleBefore, File.ReadAllText(Path.Combine(md, "env", "cattle_territories.xml"))); // animals stay as they were
        Assert.NotEqual(previewBefore, File.ReadAllBytes(Path.Combine(t.Path, "preview.png")));
    }
}
