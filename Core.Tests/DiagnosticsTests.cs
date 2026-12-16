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
    public void KeepsAListOfTheAppsErrors()
    {
        using var t = new TempDir();
        Diagnostics.LogError(t.Path, "realmap.server", "Access denied", "at X");
        var e = Assert.Single(Diagnostics.ReadErrors(t.Path));
        Assert.Equal("realmap.server", e.What);
        Assert.Equal("Access denied", e.Message);
    }
}
