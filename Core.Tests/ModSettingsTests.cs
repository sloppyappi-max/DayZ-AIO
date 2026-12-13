using DayZAIO.Core;
using Xunit;

namespace DayZAIO.Core.Tests;

public class ModSettingsTests
{
    private static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void FindsEachModsSettingsAndSkipsLogsAndSecrets()
    {
        using var t = new TempDir();
        var profiles = Path.Combine(t.Path, "profiles");
        Write(Path.Combine(profiles, "ExpansionMod", "Settings", "GeneralSettings.json"), "{\"EnableGravecross\": 1}");
        Write(Path.Combine(profiles, "ExpansionMod", "Logs", "today.txt"), "log");
        Write(Path.Combine(profiles, "VPPAdminTools", "Permissions", "SuperAdmins.txt"), "76561198000000099");
        Write(Path.Combine(profiles, "BattlEye", "beserver_x64.cfg"), "RConPassword secret");
        Write(Path.Combine(profiles, "DayZServer_x64.RPT"), "log");
        Write(Path.Combine(profiles, "script_2026.log"), "log");
        Write(Path.Combine(profiles, "dzmm_scan_profile", "x.json"), "{}");
        Write(Path.Combine(profiles, "Users", "Survivor", "Survivor.DayZProfile"), "x");
        Write(Path.Combine(profiles, "MyStandalone.json"), "{}");
        var mission = Path.Combine(t.Path, "mpmissions", "dayzOffline.chernarusplus");
        Write(Path.Combine(mission, "cfggameplay.json"), "{\"version\": 122}");
        Write(Path.Combine(mission, "cfgeconomycore.xml"), "<economycore/>");
        Write(Path.Combine(mission, "db", "types.xml"), "<types/>");
        Write(Path.Combine(mission, "storage_1", "data", "x.json"), "{}");
        Write(Path.Combine(mission, "expansion", "settings", "MarketSettings.json"), "{}");

        var mods = new[] { "@CF", "@DayZ-Expansion-Core", "@VPPAdminTools", "@MyMod" };
        var groups = ModSettings.Find(profiles, mission, mods);
        var byId = groups.ToDictionary(g => g.Id);
        Assert.Equal(new[] { "mission:cfggameplay", "mission:expansion", "profiles:ExpansionMod", "profiles:VPPAdminTools", "profiles:" }, groups.Select(g => g.Id));
        Assert.Equal("ExpansionMod/Settings/GeneralSettings.json", byId["profiles:ExpansionMod"].Files.Single().Rel);
        Assert.Equal("@DayZ-Expansion-Core", byId["profiles:ExpansionMod"].Mod);
        Assert.Equal("@DayZ-Expansion-Core", byId["mission:expansion"].Mod);
        Assert.Equal("@VPPAdminTools", byId["profiles:VPPAdminTools"].Mod);
        Assert.Equal("cfggameplay.json", byId["mission:cfggameplay"].Files.Single().Rel);
        Assert.Equal("MyStandalone.json", byId["profiles:"].Files.Single().Rel);
        Assert.DoesNotContain(groups.SelectMany(g => g.Files), f => f.Rel.Contains("Logs") || f.Rel.Contains("BattlEye") || f.Rel.Contains("storage_") || f.Rel.Contains("dzmm_") || f.Rel.EndsWith(".log"));
    }

    [Theory]
    [InlineData("TraderPlus", "@TraderPlus")]
    [InlineData("VPPAdminTools", "@VPPAdminTools")]
    [InlineData("ExpansionMod", "@DayZ-Expansion-Core")]
    [InlineData("BaseBuildingPlus", "@BaseBuildingPlus")]
    [InlineData("Something", null)]
    public void MatchesFoldersToMods(string folder, string? mod) =>
        Assert.Equal(mod, ModSettings.Match(folder, new[] { "@CF", "@DayZ-Expansion-Core", "@VPPAdminTools", "@TraderPlus", "@BaseBuildingPlus", "@Code Lock" }));

    [Fact]
    public void OnlyOpensSettingsFilesInsideTheFolders()
    {
        using var t = new TempDir();
        var root = Path.Combine(t.Path, "profiles");
        Directory.CreateDirectory(root);
        Assert.EndsWith(Path.Combine("A", "b.json"), ModSettings.Resolve(root, "A/b.json"));
        Assert.Throws<ArgumentException>(() => ModSettings.Resolve(root, "../serverDZ.cfg"));
        Assert.Throws<ArgumentException>(() => ModSettings.Resolve(root, "A/../../x.json"));
        Assert.Throws<ArgumentException>(() => ModSettings.Resolve(root, Path.Combine(t.Path, "x.json")));
        Assert.Throws<ArgumentException>(() => ModSettings.Resolve(root, "A/run.exe"));
        Assert.Throws<ArgumentException>(() => ModSettings.Resolve(root, ""));
    }

    [Fact]
    public void ChecksBacksUpAndPutsBack()
    {
        using var t = new TempDir();
        var file = Path.Combine(t.Path, "profiles", "Mod", "s.json");
        var backups = Path.Combine(t.Path, "backups");
        File.WriteAllBytes(EnsureDir(file), new byte[] { 0xEF, 0xBB, 0xBF }.Concat(System.Text.Encoding.UTF8.GetBytes("{\"a\": 1}")).ToArray());

        Assert.NotNull(ModSettings.Problem("json", "{\"a\": 1,}"));
        Assert.NotNull(ModSettings.Problem("xml", "<a><b></a>"));
        Assert.Null(ModSettings.Problem("cfg", "anything goes"));
        var bad = Assert.Throws<InvalidDataException>(() => ModSettings.Save(file, "{\"a\": }", backups, "profiles", "Mod/s.json"));
        Assert.Contains("Nothing was saved", bad.Message);
        Assert.Empty(ModSettings.Backups(backups, "profiles", "Mod/s.json"));

        ModSettings.Save(file, "{\"a\": 2}", backups, "profiles", "Mod/s.json");
        var bytes = File.ReadAllBytes(file);
        Assert.Equal(0xEF, bytes[0]); // the byte order mark stays
        Assert.Contains("2", File.ReadAllText(file));
        Assert.Single(ModSettings.Backups(backups, "profiles", "Mod/s.json"));
        Thread.Sleep(5);
        ModSettings.Save(file, "{\"a\": 3}", backups, "profiles", "Mod/s.json");
        Assert.Equal(2, ModSettings.Backups(backups, "profiles", "Mod/s.json").Count);

        Assert.Contains("2", ModSettings.Restore(file, backups, "profiles", "Mod/s.json"));
        Assert.Contains("1", ModSettings.Restore(file, backups, "profiles", "Mod/s.json"));
        Assert.Throws<FileNotFoundException>(() => ModSettings.Restore(file, backups, "profiles", "Mod/s.json"));
        Assert.False(File.Exists(file + ".dzmm-tmp"));
    }

    [Fact]
    public void KeepsEachFoldersBackupsApart()
    {
        using var t = new TempDir();
        var chernarus = Path.Combine(t.Path, "server", "mpmissions", "dayzOffline.chernarusplus");
        var livonia = Path.Combine(t.Path, "server", "mpmissions", "dayzOffline.enoch");
        var a = ModSettings.BackupKey(ModSettings.Mission, chernarus);
        var b = ModSettings.BackupKey(ModSettings.Mission, livonia);
        Assert.NotEqual(a, b);
        Assert.StartsWith("mission-dayzOffline.chernarusplus-", a);
        Assert.Equal(a, ModSettings.BackupKey(ModSettings.Mission, chernarus + Path.DirectorySeparatorChar));
        Assert.NotEqual(ModSettings.BackupKey(ModSettings.Profiles, Path.Combine(t.Path, "one", "profiles")),
                        ModSettings.BackupKey(ModSettings.Profiles, Path.Combine(t.Path, "two", "profiles")));

        // a save in one mission can't be put back into the other
        var backups = Path.Combine(t.Path, "backups");
        var fa = Path.Combine(chernarus, "cfggameplay.json");
        var fb = Path.Combine(livonia, "cfggameplay.json");
        Write(fa, "{\"x\": 1}");
        Write(fb, "{\"x\": 5}");
        ModSettings.Save(fa, "{\"x\": 2}", backups, a, "cfggameplay.json");
        Assert.Single(ModSettings.Backups(backups, a, "cfggameplay.json"));
        Assert.Empty(ModSettings.Backups(backups, b, "cfggameplay.json"));
        Assert.Throws<FileNotFoundException>(() => ModSettings.Restore(fb, backups, b, "cfggameplay.json"));
        Assert.Contains("5", File.ReadAllText(fb));
    }

    [Fact]
    public void ABackupIsOnlyItsOwnFiles()
    {
        using var t = new TempDir();
        var backups = Path.Combine(t.Path, "backups");
        var dir = Path.Combine(t.Path, "profiles", "Mod");
        Write(Path.Combine(dir, "a.json"), "{\"v\": 1}");
        Write(Path.Combine(dir, "a.json.old.json"), "{\"v\": 9}");
        ModSettings.Save(Path.Combine(dir, "a.json.old.json"), "{\"v\": 10}", backups, "profiles", "Mod/a.json.old.json");
        Assert.Empty(ModSettings.Backups(backups, "profiles", "Mod/a.json"));
        Assert.Single(ModSettings.Backups(backups, "profiles", "Mod/a.json.old.json"));
    }

    [Fact]
    public void SavesAFileTheWayItWasStored()
    {
        using var t = new TempDir();
        var backups = Path.Combine(t.Path, "backups");

        // an old Windows code page: "café" in Windows-1252 isn't UTF-8, and the bytes that weren't changed come back exactly
        var cfg = Path.Combine(t.Path, "profiles", "Mod", "messages.txt");
        var oldBytes = new byte[] { (byte)'c', (byte)'a', (byte)'f', 0xE9, (byte)'\n', 0x80, (byte)'5', (byte)'\n' };
        File.WriteAllBytes(EnsureDir(cfg), oldBytes);
        var (text, enc) = ModSettings.ReadText(cfg);
        Assert.True(ModSettings.IsOldCodePage(enc));
        Assert.DoesNotContain('\uFFFD', text);
        ModSettings.Save(cfg, text + "more\n", backups, "profiles", "Mod/messages.txt");
        Assert.Equal(oldBytes.Concat("more\n"u8.ToArray()).ToArray(), File.ReadAllBytes(cfg));

        // UTF-8 without a mark stays without one, and its letters stay UTF-8
        var json = Path.Combine(t.Path, "profiles", "Mod", "s.json");
        File.WriteAllBytes(json, "{\"name\": \"café\"}"u8.ToArray());
        var (jt, je) = ModSettings.ReadText(json);
        Assert.False(ModSettings.IsOldCodePage(je));
        ModSettings.Save(json, jt.Replace("café", "crème"), backups, "profiles", "Mod/s.json");
        Assert.Equal("{\"name\": \"crème\"}"u8.ToArray(), File.ReadAllBytes(json));

        // UTF-16 keeps its mark and stays UTF-16
        var xml = Path.Combine(t.Path, "profiles", "Mod", "s.xml");
        File.WriteAllBytes(xml, new byte[] { 0xFF, 0xFE }.Concat(System.Text.Encoding.Unicode.GetBytes("<a>é</a>")).ToArray());
        var (xt, _) = ModSettings.ReadText(xml);
        Assert.Equal("<a>é</a>", xt);
        ModSettings.Save(xml, "<a>ü</a>", backups, "profiles", "Mod/s.xml");
        Assert.Equal(new byte[] { 0xFF, 0xFE }.Concat(System.Text.Encoding.Unicode.GetBytes("<a>ü</a>")).ToArray(), File.ReadAllBytes(xml));
        Assert.Equal("<a>é</a>", ModSettings.Restore(xml, backups, "profiles", "Mod/s.xml"));
    }

    private static string EnsureDir(string file) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); return file; }
}
