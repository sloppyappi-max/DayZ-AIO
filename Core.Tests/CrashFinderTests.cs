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

        var two = await CrashFinder.Search(CrashFinder.Parts, CrashesWith("areaflags", "spawns"));
        Assert.Empty(two.Cause);
        Assert.Contains("more than one", two.Summary);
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
