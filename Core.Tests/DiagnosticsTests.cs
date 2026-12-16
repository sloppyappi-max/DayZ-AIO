using DayZAIO.Core;
using Xunit;

namespace DayZAIO.Core.Tests;

public class DiagnosticsTests
{
    [Fact]
    public void SaysWhereTheServerStoppedAndWhy()
    {
        using var t = new TempDir();
        File.WriteAllText(Path.Combine(t.Path, "DayZServer_x64_2026-12-13_14-22-40.RPT"),
            "14:22:41 Dedicated host created.\n14:22:49 [CE][LoadPrototype] :: last group name: Rail9 ...\n");
        File.WriteAllText(Path.Combine(t.Path, "crash_2026-12-13.mdmp"), "x");

        var log = Diagnostics.ReadServer(t.Path);

        Assert.False(log.Loaded);
        Assert.Contains("mapgroupproto", log.Explanation + log.Stage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(log.LastLines, l => l.Contains("Rail9"));
        Assert.Single(log.CrashFiles);
        Assert.True(Diagnostics.Stage("[CE][Hive] :: Init sequence finished").Loaded);
    }

    [Fact]
    public void FindsUnreadableFilesAndWhatWouldCrashTheServer()
    {
        using var t = new TempDir();
        var m = t.Path;
        Directory.CreateDirectory(Path.Combine(m, "db"));
        File.WriteAllText(Path.Combine(m, "init.c"), "void main() {}");
        File.WriteAllText(Path.Combine(m, "db", "types.xml"), "<types>\n<type name=\"Apple\">\n</types>");   // not closed
        var proto = "<prototype>\n<defaults>\n<default name=\"clusterMatrix\" de=\"TrajectoryX\" width=\"12\" height=\"12\"/>\n</defaults>\n</prototype>";
        File.WriteAllText(Path.Combine(m, "mapgroupproto.xml"), proto);
        File.WriteAllText(Path.Combine(m, "mapclusterproto.xml"), "<prototype><cluster name=\"AppleTree1\"><de name=\"TrajectoryX\" /></cluster></prototype>");
        File.WriteAllText(Path.Combine(m, "db", "events.xml"), "<events><event name=\"TrajectoryX\"><nominal>140</nominal><active>1</active></event></events>");

        var found = Diagnostics.CheckMission(m, null);

        Assert.Contains(found, f => f.Kind == "e" && f.File.Contains("types.xml") && f.Text.Contains("line"));
        Assert.Contains(found, f => f.Kind == "w");
        Assert.Equal(proto, File.ReadAllText(Path.Combine(m, "mapgroupproto.xml")));   // only checked, not changed
    }

    [Fact]
    public void SaysWhereALootFileDiffersFromDayZs()
    {
        using var t = new TempDir();
        string a = Path.Combine(t.Path, "a.xml"), b = Path.Combine(t.Path, "b.xml");
        File.WriteAllText(a, "<prototype>\n  <defaults>\n\t<x/>\n  </defaults>\n<group name=\"Land_A\"/>\n</prototype>\n");
        File.WriteAllText(b, "<prototype>\n<defaults>\n<x/>\n<y/>\n</defaults>\n\n</prototype>\n");
        var d = Diagnostics.CompareLines(a, b);
        Assert.Contains("1 lines only here, 1 only in Chernarus's", d);
        Assert.Contains("5: <group name=\"Land_A\"/>", d);
        Assert.Contains("4: <y/>", d);
        Assert.Equal("The same as Chernarus's.", Diagnostics.CompareLines(a, a));
    }

    [Fact]
    public void KeepsAListOfTheAppsErrors()
    {
        using var t = new TempDir();
        Diagnostics.LogError(t.Path, "realmap.server", "Access denied", "at X");
        var e = Assert.Single(Diagnostics.ReadErrors(t.Path));
        Assert.Equal("realmap.server", e.What);
        Assert.Equal("Access denied", e.Message);
    }
}
