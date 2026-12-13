using System.Text;
using DayZAIO.Core;
using DayZAIO.Core.RealMap;

namespace DayZAIO.Core.Tests;

/// <summary>
/// Deleting folders, signing keys and DayZ Tools command lines. DayZ Tools' programs are stood in for by small
/// scripts that note how they were started and write what the real ones write (on Linux and macOS, where scripts can
/// stand in for an .exe; the tests on Windows skip those parts).
/// </summary>
public class SafetyTests
{
    private static bool Scripts => OperatingSystem.IsLinux() || OperatingSystem.IsMacOS();

    /// <summary>A stand-in program: a shell script at path (named like the real .exe), which runs body.</summary>
    private static void Stub(string path, string body)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "#!/bin/sh\n" + body + "\n");
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    // ---------------------------------------------------------------- deleting folders
    [Fact]
    public void DeletesFoldersWithReadOnlyFilesButNotWhatLinksPointTo()
    {
        using var t = new TempDir();
        var keep = t.Sub("outside");
        Directory.CreateDirectory(keep);
        File.WriteAllText(Path.Combine(keep, "precious.txt"), "keep me");
        var dir = t.Sub("work", "@Mod");
        Directory.CreateDirectory(Path.Combine(dir, "addons"));
        var ro = Path.Combine(dir, "addons", "mod.pbo");
        File.WriteAllText(ro, "x");
        File.SetAttributes(ro, FileAttributes.ReadOnly);
        if (Scripts) Directory.CreateSymbolicLink(Path.Combine(dir, "link"), keep);
        SafeFiles.DeleteFolder(dir);
        Assert.False(Directory.Exists(dir));
        Assert.True(File.Exists(Path.Combine(keep, "precious.txt")));
        Assert.Empty(Directory.GetDirectories(t.Sub("work"))); // nothing left beside it
        SafeFiles.DeleteFolder(dir); // not there: nothing to do

        // a folder moved aside earlier that couldn't be deleted then is removed the next time, others never
        var left = t.Sub("work", "@Mod" + SafeFiles.AsideMark + "1234abcd");
        var other = t.Sub("work", "@Other" + SafeFiles.AsideMark + "1234abcd");
        Directory.CreateDirectory(left); Directory.CreateDirectory(other);
        SafeFiles.DeleteFolder(dir);
        Assert.False(Directory.Exists(left));
        Assert.True(Directory.Exists(other));

        Assert.Throws<IOException>(() => SafeFiles.DeleteFolder(Path.GetPathRoot(t.Path)!));
        Assert.True(SafeFiles.TryDeleteFolder(t.Sub("nothing here")));
    }

    [Fact]
    public void TempItemsNeverTakeOverWhatWasThere()
    {
        using var t = new TempDir();
        var items = new TempItems();
        Directory.CreateDirectory(t.Sub("taken"));
        Assert.Throws<IOException>(() => items.NewFolder(t.Path, "taken"));
        File.WriteAllText(t.Sub("taken.cfg"), "mine");
        Assert.Throws<IOException>(() => items.NewFile(t.Path, "taken.cfg", "theirs"));
        Assert.Equal("mine", File.ReadAllText(t.Sub("taken.cfg")));
        var made = items.NewFolder(t.Path, "run_" + items.Id);
        var ensured = items.EnsureFolder(t.Sub("made", "here"));
        items.Clean();
        Assert.False(Directory.Exists(made));
        Assert.False(Directory.Exists(ensured));
        Assert.True(Directory.Exists(t.Sub("taken")));
        Assert.Matches("^[0-9a-f]+$", items.Id);
    }

    [Fact]
    public void BacksUpAMissionBeforeItIsReplaced()
    {
        using var t = new TempDir();
        var mission = t.Sub("server", "mpmissions", "dayzOffline.testmap");
        Directory.CreateDirectory(Path.Combine(mission, "storage_1"));
        File.WriteAllText(Path.Combine(mission, "storage_1", "players.db"), "saved world");
        var root = t.Sub("map", "backups");
        var first = MissionWriter.Backup(mission, root);
        Assert.NotNull(first);
        Assert.Equal("saved world", File.ReadAllText(Path.Combine(first!, "storage_1", "players.db")));
        for (int i = 0; i < 4; i++)
        {
            Directory.CreateDirectory(Path.Combine(root, $"dayzOffline.testmap-2000010{i}-000000"));
            MissionWriter.Backup(mission, root);
        }
        Assert.Equal(3, Directory.GetDirectories(root).Length); // only the newest three
        Assert.Contains(Directory.GetDirectories(root), d => d == first || string.CompareOrdinal(Path.GetFileName(d), Path.GetFileName(first)) >= 0);
        Assert.Null(MissionWriter.Backup(t.Sub("server", "mpmissions", "none"), root));
    }

    // ---------------------------------------------------------------- signing keys
    private static void Pair(string dir, string mod, string seed)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, mod + ".biprivatekey"), "private " + seed);
        File.WriteAllText(Path.Combine(dir, mod + ".bikey"), "public " + seed);
    }

    [Fact]
    public void MergesTheOldFoldersSigningKeys()
    {
        using var t = new TempDir();
        string keys = t.Sub("DayZAIO", "keys"), old = t.Sub("DayZModMaker", "keys"), server = t.Sub("server", "keys");
        Pair(old, "OnlyOld", "a");
        Pair(keys, "Same", "s"); Pair(old, "Same", "s");
        Pair(keys, "Mine", "new"); Pair(old, "Mine", "old");          // two keys, no server says which
        Pair(keys, "Served", "new"); Pair(old, "Served", "old");      // two keys, the server has the old one
        Directory.CreateDirectory(server);
        File.WriteAllText(Path.Combine(server, "Served.bikey"), "public old");

        var r = SigningKeys.Merge(keys, new[] { old, t.Sub("nowhere") }, server);
        Assert.Equal(new[] { "OnlyOld" }, r.Copied);
        Assert.Equal("private a", File.ReadAllText(Path.Combine(keys, "OnlyOld.biprivatekey")));
        Assert.Equal("public a", File.ReadAllText(Path.Combine(keys, "OnlyOld.bikey")));
        Assert.Equal(2, r.Warnings.Count);
        // the folder in use wins when no server says otherwise; the other key is kept, not lost
        Assert.Equal("private new", File.ReadAllText(Path.Combine(keys, "Mine.biprivatekey")));
        Assert.Equal("private old", File.ReadAllText(Path.Combine(keys, "Mine.biprivatekey.other-1")));
        // the key the server knows is used from now on; the other is kept
        Assert.Equal("private old", File.ReadAllText(Path.Combine(keys, "Served.biprivatekey")));
        Assert.Equal("public old", File.ReadAllText(Path.Combine(keys, "Served.bikey")));
        Assert.Equal("private new", File.ReadAllText(Path.Combine(keys, "Served.biprivatekey.other-1")));
        Assert.Contains(r.Warnings, w => w.Contains("Served") && w.Contains("used from now on"));
        // the old folder is left as it was
        Assert.Equal("private old", File.ReadAllText(Path.Combine(old, "Mine.biprivatekey")));
        // said once
        var again = SigningKeys.Merge(keys, new[] { old }, server);
        Assert.Empty(again.Copied);
        Assert.Empty(again.Warnings);
    }

    [Fact]
    public void SignsWithTheSameKeyEveryTime()
    {
        if (!Scripts) return;
        using var t = new TempDir();
        var tools = t.Sub("DayZ Tools");
        var calls = t.Sub("calls.txt");
        // DSCreateKey writes name.biprivatekey and name.bikey where it runs; DSSignFile writes pbo.name.bisign
        Stub(Path.Combine(tools, "Bin", "DsUtils", "DSCreateKey.exe"),
            $"echo \"create $1\" >> '{calls}'; printf 'private %s' \"$$\" > \"$1.biprivatekey\"; printf 'public %s' \"$$\" > \"$1.bikey\"");
        Stub(Path.Combine(tools, "Bin", "DsUtils", "DSSignFile.exe"),
            $"echo \"sign $1 $2\" >> '{calls}'; k=$(basename \"$1\" .biprivatekey); echo signed > \"$2.$k.bisign\"");
        var build = t.Sub("out", "MyMod");
        Directory.CreateDirectory(Path.Combine(build, "@MyMod", "addons"));
        File.WriteAllText(Path.Combine(build, "@MyMod", "addons", "MyMod.pbo"), "pbo");
        var keys = t.Sub("keys");
        var dz = new DayZTools(tools);

        var log = dz.Sign(build, "MyMod", keys);
        Assert.Contains(log, l => l.StartsWith("Made a new signing key"));
        var pub = File.ReadAllText(Path.Combine(keys, "MyMod.bikey"));
        Assert.Equal(pub, File.ReadAllText(Path.Combine(build, "@MyMod", "keys", "MyMod.bikey")));
        Assert.True(File.Exists(Path.Combine(build, "@MyMod", "addons", "MyMod.pbo.MyMod.bisign")));

        // signing again uses the same key; a lost .bikey comes back from the build instead of a new key being made
        File.Delete(Path.Combine(keys, "MyMod.bikey"));
        log = dz.Sign(build, "MyMod", keys);
        Assert.Contains(log, l => l.Contains("back"));
        Assert.Equal(pub, File.ReadAllText(Path.Combine(keys, "MyMod.bikey")));
        Assert.Single(File.ReadAllLines(calls), l => l.StartsWith("create"));
        Assert.All(File.ReadAllLines(calls).Where(l => l.StartsWith("sign")), l => Assert.Contains(Path.Combine(keys, "MyMod.biprivatekey"), l));

        // no copy anywhere: a clear message, and no new key that servers wouldn't know
        File.Delete(Path.Combine(keys, "MyMod.bikey"));
        File.Delete(Path.Combine(build, "@MyMod", "keys", "MyMod.bikey"));
        var e = Assert.Throws<InvalidOperationException>(() => dz.Sign(build, "MyMod", keys));
        Assert.Contains("MyMod.bikey", e.Message);
        Assert.Single(File.ReadAllLines(calls), l => l.StartsWith("create"));
    }

    // ---------------------------------------------------------------- packing a map with Addon Builder
    [Fact]
    public void PacksTheMapWithTheRightAddonBuilderCommand()
    {
        if (!Scripts) return;
        using var t = new TempDir();
        var tools = t.Sub("DayZ Tools");
        var argsFile = t.Sub("addonbuilder-args.txt");
        // Addon Builder: notes its arguments, uses the temp folder and writes addons\Name.pbo (2nd argument)
        Stub(MapPacker.AddonBuilder(tools),
            $"for a in \"$@\"; do echo \"$a\" >> '{argsFile}'; done\n" +
            "for a in \"$@\"; do case \"$a\" in -temp=*) mkdir -p \"${a#-temp=}/big\"; echo x > \"${a#-temp=}/big/binarized.wrp\";; esac; done\n" +
            "head -c 4096 /dev/zero > \"$2/TestMap.pbo\"; echo 'Build successful'");
        var drive = t.Sub("P") + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(Path.Combine(drive, "DZ", "structures"));
        Directory.CreateDirectory(Path.Combine(drive, "DZ", "plants"));
        var work = t.Sub("maps", "TestMap");
        var src = Path.Combine(work, "source", "TestMap");
        Directory.CreateDirectory(Path.Combine(src, "world"));
        File.WriteAllText(Path.Combine(src, "config.cpp"), "class CfgPatches {};");
        File.WriteAllText(Path.Combine(src, MapPacker.Marker), "made by the app");

        // a folder of the same name on P: that the app didn't make is never replaced
        Directory.CreateDirectory(Path.Combine(drive, "TestMap"));
        File.WriteAllText(Path.Combine(drive, "TestMap", "someone.txt"), "theirs");
        Assert.Throws<InvalidOperationException>(() => MapPacker.Pack(tools, work, "TestMap", null, CancellationToken.None, drive));
        Assert.True(File.Exists(Path.Combine(drive, "TestMap", "someone.txt")));
        Directory.Delete(Path.Combine(drive, "TestMap"), true);

        var log = MapPacker.Pack(tools, work, "TestMap", null, CancellationToken.None, drive);
        var args = File.ReadAllLines(argsFile);
        Assert.Equal(Path.Combine(drive, "TestMap"), args[0]);
        Assert.Equal(Path.Combine(work, "@TestMap", "addons"), args[1]);
        Assert.Contains("-clear", args);
        Assert.Contains($"-project={drive}", args);
        Assert.Contains("-prefix=TestMap", args);
        Assert.Contains($"-temp={Path.Combine(work, "temp")}", args);
        Assert.Contains($"-include={Path.Combine(work, "include.txt")}", args);
        Assert.Contains("*.nm", File.ReadAllText(Path.Combine(work, "include.txt")));
        Assert.True(File.Exists(Path.Combine(work, "@TestMap", "addons", "TestMap.pbo")));
        Assert.True(File.Exists(Path.Combine(drive, "TestMap", "config.cpp")));
        Assert.False(Directory.Exists(Path.Combine(work, "temp"))); // Addon Builder's temporary files are gone
        Assert.Contains(log, l => l.StartsWith("Packed TestMap.pbo"));

        // packing again replaces the app's own folder on P: and keeps a navmesh saved there
        Directory.CreateDirectory(Path.Combine(drive, "TestMap", "navmesh"));
        File.WriteAllBytes(Path.Combine(drive, "TestMap", "navmesh", "testmap.nm"), new byte[128]);
        File.Delete(argsFile);
        log = MapPacker.Pack(tools, work, "TestMap", null, CancellationToken.None, drive);
        Assert.Contains(log, l => l.Contains("navigation mesh"));
        Assert.True(File.Exists(Path.Combine(src, "navmesh", "testmap.nm")));
        Assert.Empty(Directory.GetDirectories(drive, "TestMap" + SafeFiles.AsideMark + "*"));
    }
}
