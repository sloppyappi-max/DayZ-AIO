using DayZModMaker.Core;
using Xunit;

namespace DayZModMaker.Core.Tests;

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

    private static string EnsureDir(string file) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); return file; }
}
