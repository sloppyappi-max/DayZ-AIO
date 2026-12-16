using DayZAIO.Core.RealMap;
using Xunit;

namespace DayZAIO.Core.Tests;

public class CrashFinderTests
{
    private static CrashFinder.Part P(string key) => CrashFinder.Parts.First(p => p.Key == key);

    /// <summary>A server that crashes while any of these parts is the map's own (not swapped).</summary>
    private static Func<IReadOnlyList<CrashFinder.Part>, string, Task<(CrashFinder.Outcome, string)>> CrashesWith(params string[] keys) =>
        (swap, _) => Task.FromResult(keys.All(k => swap.Any(p => p.Key == k))
            ? (CrashFinder.Outcome.Loaded, "loaded") : (CrashFinder.Outcome.Crashed, "Integer division by zero"));

    [Fact]
    public async Task FindsTheOneFileThatCrashesTheServer()
    {
        foreach (var culprit in CrashFinder.Parts.Select(p => p.Key))
        {
            var r = await CrashFinder.Search(CrashFinder.Parts, CrashesWith(culprit));
            Assert.Equal(new[] { culprit }, r.Cause.Select(p => p.Key));
            Assert.StartsWith("Found it", r.Summary);
            // as it is, all swapped, then halves (and a check when the last half wasn't tried on its own)
            Assert.InRange(r.Runs.Count, 5, 6);
            Assert.Equal(CrashFinder.Outcome.Crashed, r.Runs[0].Result);
            Assert.Equal(CrashFinder.Outcome.Loaded, r.Runs[1].Result);
            Assert.Equal(CrashFinder.Outcome.Loaded, r.Runs.Last().Result);
        }
    }

    [Fact]
    public async Task SaysSoWhenTheFilesArentTheCause()
    {
        var loads = await CrashFinder.Search(CrashFinder.Parts, (_, _) => Task.FromResult((CrashFinder.Outcome.Loaded, "")));
        Assert.Empty(loads.Cause);
        Assert.Single(loads.Runs);
        Assert.Contains("didn't crash", loads.Summary);

        var always = await CrashFinder.Search(CrashFinder.Parts, (_, _) => Task.FromResult((CrashFinder.Outcome.Crashed, "")));
        Assert.Empty(always.Cause);
        Assert.Equal(2, always.Runs.Count);
        Assert.Contains("terrain mod", always.Summary);

        // two files together (like the loot tiers and the loot spots): both found, with no try made twice
        foreach (var pair in new[] { ("areaflags", "proto"), ("areaflags", "spawns"), ("pos", "gas"), ("proto", "events") })
        {
            var two = await CrashFinder.Search(CrashFinder.Parts, CrashesWith(pair.Item1, pair.Item2));
            Assert.Equal(new[] { pair.Item1, pair.Item2 }.OrderBy(k => k), two.Cause.Select(p => p.Key).OrderBy(k => k));
            Assert.Contains("2 of the map's files together", two.Summary);
            Assert.Equal(two.Runs.Count, two.Runs.Select(r => string.Join(",", r.Swapped.OrderBy(k => k))).Distinct().Count());
            Assert.True(two.Runs.Count <= 16, $"{two.Runs.Count} tries");
        }
    }

    private static LootTiers.FlagLayers Layers(int w, Func<int, int, uint> usage, Func<int, int, uint> value)
    {
        var f = new LootTiers.FlagFormat(w, w, 15360, 15360, 32, 0, 32, 8);
        var header = new uint[] { (uint)w, (uint)w, 15360, 15360, 32, 0 }.SelectMany(BitConverter.GetBytes).ToArray();
        var u = new uint[w * w];
        var v = new uint[w * w];
        for (int r = 0; r < w; r++) for (int c = 0; c < w; c++) { u[r * w + c] = usage(c, r); v[r * w + c] = value(c, r); }
        return new LootTiers.FlagLayers(f, header, u, v);
    }

    [Fact]
    public async Task FindsTheLootFlagAndThePlaceThatCrashTheServer()
    {
        const int W = 64;
        var dayz = Layers(W, (c, r) => 1u << 8, (c, r) => 1u);                                // Village, Tier1 everywhere
        var ours = Layers(W, (c, r) => (1u << 8) | (c < 32 ? 1u << 7 : 0), (c, r) => c == 40 && r == 21 ? 8u : 2u); // Town in the west; Tier2, one Tier4 cell
        var usage = new[] { "Military", "Police", "Medic", "Firefighter", "Industrial", "Farm", "Coast", "Town", "Village" };
        var value = new[] { "Tier1", "Tier2", "Tier3", "Tier4", "Unique" };
        // the server: crashes when the map's own Tier4 cell is in the file
        Task<(CrashFinder.Outcome, string)> Server(CrashFinder.FlagTrial t, string _)
        {
            var a = t.Region ?? new CrashFinder.Area(0, 0, W, W);
            bool bad = (t.ValueMask & 8) != 0 && a.C0 <= 40 && 40 < a.C1 && a.R0 <= 21 && 21 < a.R1;
            return Task.FromResult(bad ? (CrashFinder.Outcome.Crashed, "") : (CrashFinder.Outcome.Loaded, ""));
        }
        var r = await CrashFinder.SearchFlags(ours, dayz, usage, value, Server);
        Assert.Equal("value Tier4", r.Flag);
        Assert.NotNull(r.Region);
        Assert.InRange(40, r.Region!.C0, r.Region.C1 - 1);
        Assert.InRange(21, r.Region.R0, r.Region.R1 - 1);
        Assert.True(r.Region.Cols <= 8 && r.Region.Rows <= 8);
        Assert.Contains("x 9", r.Summary); // cell 40 of 64 is 9600 m

        // a flag that crashes it wherever it is: said so after one extra try
        Task<(CrashFinder.Outcome, string)> Anywhere(CrashFinder.FlagTrial t, string _) =>
            Task.FromResult((t.UsageMask & (1u << 7)) != 0 ? (CrashFinder.Outcome.Crashed, "") : (CrashFinder.Outcome.Loaded, ""));
        var any = await CrashFinder.SearchFlags(ours, dayz, usage, value, Anywhere);
        Assert.Equal("place Town", any.Flag);
        Assert.Null(any.Region);
        Assert.Contains("either half", any.Summary);

        // the mixed file: DayZ's cells, with the map's own Town bit in the west half only
        using var t = new TempDir();
        var file = Path.Combine(t.Path, "areaflags.map");
        CrashFinder.MixFlags(ours, dayz, new CrashFinder.FlagTrial(1u << 7, 0, new CrashFinder.Area(0, 0, 16, W)), file);
        var mixed = LootTiers.ReadLayers(file)!;
        Assert.Equal((1u << 8) | (1u << 7), mixed.Usage[5 * W + 3]);
        Assert.Equal(1u << 8, mixed.Usage[5 * W + 20]);
        Assert.Equal(1u, mixed.Value[21 * W + 40]);
        Assert.Equal(24 + W * W * 5, new FileInfo(file).Length);
    }

    private static System.Xml.Linq.XDocument Proto(params (string Name, string Usage)[] groups) =>
        new(new System.Xml.Linq.XElement("prototype",
            new System.Xml.Linq.XElement("defaults", new System.Xml.Linq.XElement("default", new System.Xml.Linq.XAttribute("name", "group"), new System.Xml.Linq.XAttribute("lootmax", "6"))),
            groups.Select(g => new System.Xml.Linq.XElement("group", new System.Xml.Linq.XAttribute("name", g.Name),
                new System.Xml.Linq.XElement("usage", new System.Xml.Linq.XAttribute("name", g.Usage)),
                new System.Xml.Linq.XElement("container", new System.Xml.Linq.XAttribute("name", "lootFloor"),
                    new System.Xml.Linq.XElement("point", new System.Xml.Linq.XAttribute("pos", "0 0 0"), new System.Xml.Linq.XAttribute("range", "1"), new System.Xml.Linq.XAttribute("height", "1")))))));

    [Fact]
    public async Task FindsTheBuildingWhoseLootSpotsCrashTheServer()
    {
        var dayz = Proto(("Land_A", "Town"), ("Land_B", "Town"), ("Land_C", "Farm"));
        // the map's: B otherwise, and three borrowed from other maps
        var ours = Proto(("Land_A", "Town"), ("Land_B", "Village"), ("Land_C", "Farm"), ("Land_D", "Military"), ("Land_E", "Industrial"), ("Land_F", "Coast"));
        Assert.Equal(new[] { "Land_B", "Land_D", "Land_E", "Land_F" }, CrashFinder.ProtoDiff(ours, dayz));
        var tried = new List<string>();
        Task<(CrashFinder.Outcome, string)> Server(IReadOnlyList<string> names, string label)
        {
            tried.Add(label);
            return Task.FromResult(names.Contains("Land_E") ? (CrashFinder.Outcome.Crashed, "access violation") : (CrashFinder.Outcome.Loaded, ""));
        }
        var r = await CrashFinder.SearchProto(ours, dayz, Server);
        Assert.Equal("Land_E", r.Group);
        Assert.False(r.Loads);
        Assert.Contains("borrowed", r.Summary);
        Assert.Contains("Industrial", r.Summary); // the group's own lines, for the report
        Assert.Equal(tried.Count, r.Runs.Count);
        Assert.True(r.Runs.Count <= 6, $"{r.Runs.Count} tries");

        // with all of the map's own it loads: no building, and that file is the fix
        var none = await CrashFinder.SearchProto(ours, dayz, (_, _) => Task.FromResult((CrashFinder.Outcome.Loaded, "")));
        Assert.Null(none.Group);
        Assert.True(none.Loads);

        // the mixed file: Chernarus's, with the map's own B and D
        using var t = new TempDir();
        var file = Path.Combine(t.Path, "mapgroupproto.xml");
        CrashFinder.MixProto(ours, dayz, new[] { "Land_B", "Land_D" }, file);
        var mixed = System.Xml.Linq.XDocument.Load(file).Root!.Elements("group").ToDictionary(g => (string)g.Attribute("name")!, g => (string)g.Element("usage")!.Attribute("name")!);
        Assert.Equal(new[] { "Land_A", "Land_B", "Land_C", "Land_D" }, mixed.Keys);
        Assert.Equal("Village", mixed["Land_B"]);
    }

    [Fact]
    public async Task RepairMapPutsInTheFixForWhatWasFound()
    {
        // what the searches found becomes the fix: the flag and place, the building, and Chernarus's files for the rest
        var region = new CrashFinder.Area(48, 48, 64, 64);
        var flags = new CrashFinder.FlagResult("place Hunting", region, "", new());
        var proto = new CrashFinder.ProtoResult("Land_E", "", new());
        var fix = CrashFinder.FixFor(new[] { P("areaflags"), P("proto"), P("spawns") }, flags, proto)!;
        Assert.Equal("place Hunting", fix.Flag);
        Assert.Equal(region, fix.Region);
        Assert.True(fix.Proto);
        Assert.Equal("Land_E", fix.Group);
        Assert.Equal(new[] { "spawns" }, fix.DayZ);
        Assert.Contains(CrashFinder.Explain(fix), l => l.Contains("Land_E"));
        Assert.Contains(CrashFinder.Explain(fix), l => l.Contains("player spawns"));
        Assert.Null(CrashFinder.FixFor(Array.Empty<CrashFinder.Part>(), null, null));
        // nothing exact found inside a file: Chernarus's copy of it
        var rough = CrashFinder.FixFor(new[] { P("areaflags"), P("proto") }, new CrashFinder.FlagResult(null, null, "", new()), null)!;
        Assert.Equal(new[] { "areaflags", "proto" }, rough.DayZ);
        // the map's own loot tiers file, as repaired, loaded: nothing more to change in it
        var loads = CrashFinder.FixFor(new[] { P("areaflags") }, new CrashFinder.FlagResult(null, null, "", new(), Loads: true), null)!;
        Assert.Null(loads.Flag);
        Assert.Empty(loads.DayZ);

        using var t = new TempDir();
        var saved = Path.Combine(t.Path, "map", CrashFinder.FoundFile);
        CrashFinder.SaveFix(saved, fix);
        var back = CrashFinder.LoadFix(saved)!;
        Assert.Equal((fix.Flag, fix.Region, fix.Proto, fix.Group), (back.Flag, back.Region, back.Proto, back.Group));
        Assert.Equal(fix.DayZ, back.DayZ);
        Assert.Null(CrashFinder.LoadFix(Path.Combine(t.Path, "none.json")));

        // a map's mission and Chernarus's
        string map = Path.Combine(t.Path, "dayzOffline.tuzla"), dayz = Path.Combine(t.Path, "dayzOffline.chernarusplus");
        Directory.CreateDirectory(map);
        Directory.CreateDirectory(dayz);
        const int W = 64;
        // Hunting in the north-east corner (under 5% of the map, so the repair alone leaves it), Military in the west
        var layers = Layers(W, (c, r) => (c >= 56 && r >= 60 ? 1u << 9 : 0) | (c < 4 ? 1u : 0), (c, r) => 1u);
        LootTiers.WriteLayers(Path.Combine(map, LootTiers.FlagsFile), layers);
        Proto(("Land_A", "Town"), ("Land_B", "Village"), ("Land_E", "Industrial")).Save(Path.Combine(map, "mapgroupproto.xml"));
        Proto(("Land_A", "Town"), ("Land_B", "Town")).Save(Path.Combine(dayz, "mapgroupproto.xml"));
        File.WriteAllText(Path.Combine(map, "cfgplayerspawnpoints.xml"), "<playerspawnpoints>map</playerspawnpoints>");
        File.WriteAllText(Path.Combine(dayz, "cfgplayerspawnpoints.xml"), "<playerspawnpoints>dayz</playerspawnpoints>");

        File.WriteAllBytes(Path.Combine(map, "cfgweather.xml"), new byte[] { 0xEF, 0xBB, 0xBF }.Concat(System.Text.Encoding.UTF8.GetBytes("<weather/>")).ToArray());
        // saved by .NET like older versions saved the loot spots file: both start with the 3 bytes
        Assert.Equal(new[] { "cfgweather.xml", "mapgroupproto.xml" }, MissionWriter.StripBoms(map, fix: false).OrderBy(x => x));

        var done = CrashFinder.ApplyFix(map, dayz, fix);
        Assert.Contains(done, l => l.Contains("2 XML files that started with 3 hidden bytes"));
        Assert.Equal("<weather/>", File.ReadAllText(Path.Combine(map, "cfgweather.xml"), new System.Text.UTF8Encoding(false)));
        Assert.Equal((byte)'<', File.ReadAllBytes(Path.Combine(map, "mapgroupproto.xml"))[0]); // written like DayZ's own files
        Assert.Empty(MissionWriter.StripBoms(map, fix: false));
        Assert.Contains(done, l => l.StartsWith("Took the place Hunting out of the loot tiers file at x"));
        Assert.Contains(done, l => l.Contains("but not Land_E's"));
        Assert.Contains(done, l => l.Contains("player spawns"));
        var after = LootTiers.ReadLayers(Path.Combine(map, LootTiers.FlagsFile))!;
        Assert.All(after.Usage, u => Assert.Equal(0u, u & (1u << 9)));
        Assert.Equal(1u, after.Usage[10 * W + 2]); // Military stays
        Assert.All(after.Value, v => Assert.Equal(1u, v)); // and the tiers
        var groups = System.Xml.Linq.XDocument.Load(Path.Combine(map, "mapgroupproto.xml")).Root!.Elements("group")
            .ToDictionary(g => (string)g.Attribute("name")!, g => (string)g.Element("usage")!.Attribute("name")!);
        Assert.Equal(new[] { "Land_A", "Land_B" }, groups.Keys); // the one that crashed is out
        Assert.Equal("Village", groups["Land_B"]); // the map's own copy of the rest
        Assert.Contains("dayz", File.ReadAllText(Path.Combine(map, "cfgplayerspawnpoints.xml")));

        // a value flag everywhere
        var file = Path.Combine(t.Path, "v.map");
        LootTiers.WriteLayers(file, Layers(W, (c, r) => 0, (c, r) => c == 5 ? 8u | 1u : 1u));
        Assert.True(CrashFinder.ClearFlag(file, Path.Combine(t.Path, "none.xml"), "value Tier4", null));
        Assert.All(LootTiers.ReadLayers(file)!.Value, v => Assert.Equal(1u, v));
        Assert.False(CrashFinder.ClearFlag(file, Path.Combine(t.Path, "none.xml"), "value Tier4", null)); // nothing left to take out
        Assert.False(CrashFinder.ClearFlag(file, Path.Combine(t.Path, "none.xml"), "place Nowhere", null));
        await Task.CompletedTask;
    }

    [Fact]
    public void RepairTakesOutTheKindsOfLandAndTheFill()
    {
        using var t = new TempDir();
        const int W = 64;
        var limits = Path.Combine(t.Path, "none.xml"); // DayZ's flag order
        var names = new[] { "Military", "Police", "Medic", "Firefighter", "Industrial", "Farm", "Coast", "Town", "Village", "Hunting", "Office", "School", "Prison", "Lunapark", "SeasonalEvent", "ContaminatedArea", "Historical" };
        uint Bit(string n) => 1u << Array.IndexOf(names, n);
        uint fill = new[] { "Police", "Medic", "Firefighter", "Coast", "Office", "School", "Prison", "Lunapark", "SeasonalEvent", "ContaminatedArea", "Historical" }.Aggregate(0u, (a, n) => a | Bit(n));
        // like Tuzla's: Hunting on half the map, Farm on a quarter, 2.13.5's fill on the town cells and Unique on Tier 4
        var file = Path.Combine(t.Path, "areaflags.map");
        LootTiers.WriteLayers(file, Layers(W,
            (c, r) => (r < 32 ? Bit("Hunting") : 0) | (c < 16 ? Bit("Farm") : 0) | (c == 40 && r == 40 ? Bit("Town") | fill : 0) | (c == 63 ? Bit("Military") : 0),
            (c, r) => c == 40 ? 8u | 16u : 2u));
        var would = LootTiers.ThinUsage(file, limits, fix: false);
        Assert.Equal(2, would.Count);
        Assert.Equal(Bit("Hunting"), LootTiers.ReadLayers(file)!.Usage[0] & Bit("Hunting")); // only said, not done
        Assert.Equal(2, LootTiers.ThinUsage(file, limits, fix: true).Count);
        var l = LootTiers.ReadLayers(file)!;
        for (int r = 0; r < W; r++)
            for (int c = 0; c < W; c++)
            {
                Assert.Equal(c == 63 ? Bit("Military") : 0u, l.Usage[r * W + c]); // Military stays, the rest goes
                Assert.Equal(c == 40 ? 8u : 2u, l.Value[r * W + c]); // tiers stay, the Unique put on Tier 4 goes
            }
        // a file like DayZ's own: a few small places, left alone
        LootTiers.WriteLayers(file, Layers(W, (c, r) => c == 3 && r < 3 ? Bit("Hunting") : c == 10 ? Bit("Coast") : 0, (c, r) => 1u));
        Assert.Empty(LootTiers.ThinUsage(file, limits, fix: true));
        Assert.Equal(Bit("Hunting"), LootTiers.ReadLayers(file)!.Usage[3]);
    }

    [Fact]
    public void TestMissionHasDayZsFilesForTheSwappedPartsOnly()
    {
        using var t = new TempDir();
        string map = Path.Combine(t.Path, "dayzOffline.tuzla"), dayz = Path.Combine(t.Path, "dayzOffline.chernarusplus"), test = Path.Combine(t.Path, "test.tuzla");
        foreach (var (dir, who) in new[] { (map, "map"), (dayz, "dayz") })
        {
            Directory.CreateDirectory(Path.Combine(dir, "env"));
            Directory.CreateDirectory(Path.Combine(dir, "db"));
            File.WriteAllText(Path.Combine(dir, "mapgrouppos.xml"), who);
            File.WriteAllText(Path.Combine(dir, "env", "fox_territories.xml"), who);
            File.WriteAllText(Path.Combine(dir, "cfgenvironment.xml"), who);
            File.WriteAllText(Path.Combine(dir, "mapgroupcluster01.xml"), who);
        }
        File.WriteAllText(Path.Combine(map, "mapgroupcluster05.xml"), "map"); // one Chernarus hasn't: it goes when swapped
        File.WriteAllText(Path.Combine(dayz, "env", "bear_territories.xml"), "dayz");
        Directory.CreateDirectory(Path.Combine(map, "storage_1"));
        File.WriteAllText(Path.Combine(map, "storage_1", "players.db"), "saved world");

        var parts = CrashFinder.Swappable(map, dayz, out _);
        Assert.Contains(parts, p => p.Key == "areas");
        Assert.DoesNotContain(parts, p => p.Key == "events"); // Chernarus has no such files here

        CrashFinder.Build(map, dayz, new[] { P("areas"), P("clusters") }, test);

        Assert.Equal("map", File.ReadAllText(Path.Combine(test, "mapgrouppos.xml")));
        Assert.Equal("dayz", File.ReadAllText(Path.Combine(test, "env", "fox_territories.xml")));
        Assert.Equal("dayz", File.ReadAllText(Path.Combine(test, "env", "bear_territories.xml")));
        Assert.Equal("dayz", File.ReadAllText(Path.Combine(test, "cfgenvironment.xml")));
        Assert.Equal("dayz", File.ReadAllText(Path.Combine(test, "mapgroupcluster01.xml")));
        Assert.False(File.Exists(Path.Combine(test, "mapgroupcluster05.xml")));
        Assert.False(Directory.Exists(Path.Combine(test, "storage_1")));
        Assert.Equal("map", File.ReadAllText(Path.Combine(map, "env", "fox_territories.xml"))); // the map's own mission isn't touched

        var saved = CrashFinder.UseDayZFiles(map, dayz, new[] { P("pos") }, Path.Combine(t.Path, "backup"));
        Assert.Equal(new[] { "mapgrouppos.xml" }, saved);
        Assert.Equal("dayz", File.ReadAllText(Path.Combine(map, "mapgrouppos.xml")));
        Assert.Equal("map", File.ReadAllText(Path.Combine(t.Path, "backup", "mapgrouppos.xml")));
    }
}
