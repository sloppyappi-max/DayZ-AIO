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
        var log = MissionWriter.Write(w, baseMission, outDir);
        Assert.NotEmpty(log);

        Assert.False(Directory.Exists(Path.Combine(outDir, "storage_1")));
        Assert.False(File.Exists(Path.Combine(outDir, "areaflags.map")));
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
