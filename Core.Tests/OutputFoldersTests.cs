using DayZAIO.Core;
using Xunit;

namespace DayZAIO.Core.Tests;

public class OutputFoldersTests
{
    private static string Mk(string root, params string[] parts)
    {
        var p = Path.Combine(new[] { root }.Concat(parts).ToArray());
        Directory.CreateDirectory(p);
        return p;
    }

    [Fact]
    public void MovesOldBuildsAndMapsIntoTheirFolders()
    {
        using var t = new TempDir();
        var root = t.Path;
        Mk(root, "MyMod", "@MyMod", "addons");
        File.WriteAllText(Path.Combine(root, "MyMod", "@MyMod", "addons", "MyMod.pbo"), "pbo");
        Mk(root, "Maps", "@Maps");                 // an old build of a mod called Maps
        Mk(root, "Real maps", "Tuzla", "mission");
        Mk(root, "Projects");
        File.WriteAllText(Path.Combine(root, "Projects", "a.dzmod"), "{}");
        Mk(root, "Holiday photos");                // not ours: left alone

        var log = OutputFolders.Organize(root, @"C:\AppData\DayZAIO");

        Assert.True(File.Exists(Path.Combine(root, "Mods", "MyMod", "@MyMod", "addons", "MyMod.pbo")));
        Assert.True(Directory.Exists(Path.Combine(root, "Mods", "Maps", "@Maps")));
        Assert.True(Directory.Exists(Path.Combine(root, "Maps", "Tuzla", "mission")));
        Assert.False(Directory.Exists(Path.Combine(root, "Real maps")));
        Assert.False(Directory.Exists(Path.Combine(root, "MyMod")));
        Assert.True(File.Exists(Path.Combine(root, "Projects", "a.dzmod")));
        Assert.True(Directory.Exists(Path.Combine(root, "Holiday photos")));
        Assert.Contains("C:\\AppData\\DayZAIO", File.ReadAllText(Path.Combine(root, OutputFolders.ReadMe)));
        Assert.Equal(3, log.Count);

        Assert.Equal(Path.Combine(root, "Mods", "MyMod"), OutputFolders.ModDir(root, "MyMod"));
        Assert.Equal(Path.Combine(root, "Maps"), OutputFolders.MapsDir(root));
        Assert.Empty(OutputFolders.Organize(root, "x")); // nothing left to move
    }

    [Fact]
    public void UsesTheOldPlacesWhileTheyCantBeMoved()
    {
        using var t = new TempDir();
        var root = t.Path;
        Mk(root, "MyMod", "@MyMod");
        Mk(root, "Real maps", "Tuzla");
        // not organized yet (or the move failed): the old places are still found
        Assert.Equal(Path.Combine(root, "MyMod"), OutputFolders.ModDir(root, "MyMod"));
        Assert.Equal(Path.Combine(root, "Real maps"), OutputFolders.MapsDir(root));
        // a mod never built: the new place
        Assert.Equal(Path.Combine(root, "Mods", "Other"), OutputFolders.ModDir(root, "Other"));
    }
}
