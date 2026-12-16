using DayZAIO.Core;


namespace DayZAIO.Core.Tests;

public class AppFilesTests
{
    private static AppFiles.Where Folders(TempDir t, bool server = true, bool game = true) => new(
        t.Sub("Documents", "DayZ AIO"), t.Sub("Roaming", "DayZAIO"), t.Sub("Local", "DayZAIO"), t.Sub("Temp"),
        server ? t.Sub("Server") : null, game ? t.Sub("Game") : null, null);

    private static void Write(string path, string text = "x")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void FindsWhatTheAppMadeAndChecksInstalledMods()
    {
        using var t = new TempDir();
        var w = Folders(t);
        foreach (var d in new[] { w.TempDir, w.ServerDir!, w.GameDir! }) Directory.CreateDirectory(d);
        // a build, and copies of it in the server (the same) and the game (an older one)
        Write(Path.Combine(w.OutputDir, "Mods", "MyMod", "@MyMod", "addons", "MyMod.pbo"), "new build");
        Write(Path.Combine(w.ServerDir!, "@MyMod", "addons", "MyMod.pbo"), "new build");
        Write(Path.Combine(w.ServerDir!, "@MyMod", ModFiles.InstallMarker));
        Write(Path.Combine(w.GameDir!, "@MyMod", "addons", "MyMod.pbo"), "old build");
        Write(Path.Combine(w.GameDir!, "@MyMod", ModFiles.InstallMarker));
        // a mod installed long ago that has no build any more, and someone else's mod
        Write(Path.Combine(w.ServerDir!, "@Gone", "addons", "Gone.pbo"), "made with DayZ AIO");
        Write(Path.Combine(w.ServerDir!, "@SomeoneElse", "addons", "SomeoneElse.pbo"), "other");
        Write(Path.Combine(w.OutputDir, "Projects", "MyMod.dzmod"), "{}");
        Write(Path.Combine(w.OutputDir, "Debug report 2026-12-16 1804.txt"));
        Write(Path.Combine(w.AppData, "keys", "MyMod.biprivatekey"));
        Write(Path.Combine(w.AppData, "keys", "MyMod.bikey"));
        Write(Path.Combine(w.AppData, "settings.json"), "{}");

        var r = AppFiles.Scan(w);
        var server = r.Places.Single(p => p.Id == "server");
        var mine = server.Items.Single(i => i.Name == "@MyMod");
        Assert.Equal("ok", mine.State);
        Assert.False(mine.Removable);
        var gone = server.Items.Single(i => i.Name == "@Gone");
        Assert.True(gone.Removable);
        Assert.DoesNotContain(server.Items, i => i.Name == "@SomeoneElse");
        Assert.Equal("warn", r.Places.Single(p => p.Id == "game").Items.Single().State);

        var output = r.Places.Single(p => p.Id == "output");
        Assert.True(output.Items.Single(i => i.Kind == "build").Removable);
        Assert.Equal(new[] { "MyMod.dzmod" }, output.Items.Single(i => i.Kind == "projects").Files);
        Assert.True(output.Items.Single(i => i.Kind == "report").Removable);
        var keys = r.Places.Single(p => p.Id == "app").Items.Single(i => i.Kind == "keys");
        Assert.Equal(2, keys.Count);
        Assert.Contains("MyMod.biprivatekey", keys.Files!);
    }

    [Fact]
    public void BackupsKeepTheOriginalAndTheNewest()
    {
        using var t = new TempDir();
        var f = t.Sub("serverDZ.cfg");
        File.WriteAllText(f, "original");
        var first = ConfigPatcher.Backup(f);
        for (int i = 0; i < 9; i++) { File.WriteAllText(f, "change " + i); ConfigPatcher.Backup(f); }
        var left = ConfigPatcher.Backups(f);
        Assert.Equal(1 + ConfigPatcher.KeepBackups, left.Count);
        Assert.Equal(first, left[0]);
        Assert.Equal("original", File.ReadAllText(left[0]));
        Assert.Equal("change 8", File.ReadAllText(left[^1]));

        // A newer name already there (the clock moved back, or a free name between two kept ones): the next one still goes last.
        File.WriteAllText($"{f}.bak-{DateTime.Now.AddHours(1):yyyyMMdd-HHmmss-fff}", "later");
        File.WriteAllText(f, "after");
        var next = ConfigPatcher.Backup(f);
        Assert.Equal(next, ConfigPatcher.Backups(f)[^1]);
        Assert.Equal("original", File.ReadAllText(ConfigPatcher.Backups(f)[0]));
    }

    [Fact]
    public void CleansOldBackupsMadeByOlderVersions()
    {
        using var t = new TempDir();
        var w = Folders(t, game: false);
        var cfg = Path.Combine(w.ServerDir!, "serverDZ.cfg");
        Write(cfg, "now");
        for (int i = 0; i < 10; i++) Write($"{cfg}.bak-2025010{i % 10}-00000{i}", "v" + i);
        var globals = Path.Combine(w.ServerDir!, "mpmissions", "dayzOffline.chernarusplus", "db", "globals.xml");
        Write(globals);
        Write(globals + ".bak-20250101-000000");
        Write(Path.Combine(w.ServerDir!, "start_server.bat.bak-notours")); // not a backup's name: left alone

        var tidy = AppFiles.Scan(w).Tidies.Single(x => x.Id == AppFiles.OldBackups);
        Assert.Equal(10 - 1 - ConfigPatcher.KeepBackups, tidy.Paths.Count);
        AppFiles.Clean(tidy);
        var left = ConfigPatcher.Backups(cfg);
        Assert.Equal(1 + ConfigPatcher.KeepBackups, left.Count);
        Assert.Equal("v0", File.ReadAllText(left[0]));
        Assert.Single(ConfigPatcher.Backups(globals));
        Assert.True(File.Exists(Path.Combine(w.ServerDir!, "start_server.bat.bak-notours")));
    }

    [Fact]
    public void FindsLeftoversAndOnlyTidiesOldOnesByItself()
    {
        using var t = new TempDir();
        var w = Folders(t);
        var oldScan = Path.Combine(w.ServerDir!, "mpmissions", "dzaio_scan_2512010101011a2b.chernarusplus");
        Write(Path.Combine(oldScan, "init.c"));
        var oldCfg = Path.Combine(w.ServerDir!, "dzaio_scan_2512010101011a2b.cfg");
        Write(oldCfg);
        var nav = Path.Combine(w.GameDir!, "dzaio_navmesh_2612161804001a2b");
        Write(Path.Combine(nav, "log.txt"));
        var paa = Path.Combine(w.TempDir, "DayZAIO-paa-" + new string('a', 32));
        Write(Path.Combine(paa, "x.png"));
        var aside = Path.Combine(w.OutputDir, "Mods", "Old" + SafeFiles.AsideMark + "1234abcd");
        Write(Path.Combine(aside, "f"));
        // look-alikes that aren't the app's
        var mine = Path.Combine(w.ServerDir!, "mpmissions", "dzaio_scan_mine.chernarusplus");
        Write(Path.Combine(mine, "init.c"));
        Write(Path.Combine(w.TempDir, "DayZAIO-notes.txt"));
        var old = DateTime.Now.AddDays(-3);
        foreach (var f in Directory.EnumerateFiles(t.Path, "*", SearchOption.AllDirectories)) File.SetLastWriteTime(f, old);
        File.SetLastWriteTime(Path.Combine(nav, "log.txt"), DateTime.Now); // a navmesh running right now

        var tidy = AppFiles.Scan(w).Tidies.Single(x => x.Id == AppFiles.Leftovers);
        Assert.Equal(new[] { oldScan, oldCfg, nav, aside, paa }.OrderBy(p => p), tidy.Paths.OrderBy(p => p));
        AppFiles.AutoTidy(w);
        Assert.False(Directory.Exists(oldScan));
        Assert.False(File.Exists(oldCfg));
        Assert.False(Directory.Exists(paa));
        Assert.False(Directory.Exists(aside));
        Assert.True(Directory.Exists(nav));
        Assert.True(Directory.Exists(mine));
        Assert.True(File.Exists(Path.Combine(w.TempDir, "DayZAIO-notes.txt")));
    }

    [Fact]
    public void OldServerLogsButNotModFolders()
    {
        using var t = new TempDir();
        var w = Folders(t, game: false);
        var profiles = Path.Combine(w.ServerDir!, "profiles");
        Write(Path.Combine(profiles, "DayZServer_x64_old.RPT"));
        Write(Path.Combine(profiles, "script_new.log"));
        Write(Path.Combine(profiles, "MyMod", "settings.json"));
        File.SetLastWriteTime(Path.Combine(profiles, "DayZServer_x64_old.RPT"), DateTime.Now.AddDays(-10));
        File.SetLastWriteTime(Path.Combine(profiles, "MyMod", "settings.json"), DateTime.Now.AddDays(-10));
        var tidy = AppFiles.Scan(w).Tidies.Single(x => x.Id == AppFiles.OldLogs);
        Assert.Equal(new[] { Path.Combine(profiles, "DayZServer_x64_old.RPT") }, tidy.Paths);
        Assert.False(tidy.Safe);
        AppFiles.AutoTidy(w); // logs only go when asked
        Assert.True(File.Exists(Path.Combine(profiles, "DayZServer_x64_old.RPT")));
        AppFiles.Clean(tidy);
        Assert.False(File.Exists(Path.Combine(profiles, "DayZServer_x64_old.RPT")));
        Assert.True(File.Exists(Path.Combine(profiles, "script_new.log")));
        Assert.True(File.Exists(Path.Combine(profiles, "MyMod", "settings.json")));
    }

    [Fact]
    public void BacksUpKeysToANewFolder()
    {
        using var t = new TempDir();
        var keys = t.Sub("keys");
        Write(Path.Combine(keys, "MyMod.biprivatekey"), "secret");
        Write(Path.Combine(keys, "MyMod.bikey"), "public");
        var at = new DateTime(2026, 12, 16);
        var a = AppFiles.BackupKeys(keys, t.Sub("USB"), at);
        var b = AppFiles.BackupKeys(keys, t.Sub("USB"), at);
        Assert.NotEqual(a, b);
        Assert.Equal("secret", File.ReadAllText(Path.Combine(a, "MyMod.biprivatekey")));
        Assert.True(File.Exists(Path.Combine(b, "MyMod.bikey")));
        Assert.Throws<InvalidOperationException>(() => AppFiles.BackupKeys(keys, Path.Combine(keys, "inside"), at));
        Assert.Throws<InvalidOperationException>(() => AppFiles.BackupKeys(t.Sub("none"), t.Sub("USB"), at));
    }
}
