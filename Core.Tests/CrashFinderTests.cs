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
