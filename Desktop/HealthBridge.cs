using System.Diagnostics;
using System.IO;
using System.Text.Json;
using DayZAIO.Core;
using DayZAIO.Core.RealMap;

namespace DayZAIO.Desktop;

/// <summary>
/// The app's own check-up: what would stop a build, a test or a map from working (a DayZ program that isn't found, no
/// server mission picked, the P: drive for maps, a map mission made by an older version, a server start that
/// crashed), fixing by itself what it safely can and saying what's left with a button that fixes it. Also closes DayZ
/// or the navmesh tools when something needs them closed.
/// </summary>
internal sealed partial class Bridge
{
    private const string SteamDayZ = "221100", SteamServer = "223350", SteamTools = "830640";

    private async Task<object?> HandleHealth(string cmd, JsonElement a)
    {
        switch (cmd)
        {
            case "health.check":
                return await Task.Run(() => HealthCheck(Bool(a, "fix"), Bool(a, "deep")));
            case "game.close":
                return await Task.Run(() => CloseProgram(Str(a, "which") ?? "game"));
            default:
                throw new ArgumentException($"Unknown command: {cmd}");
        }
    }

    /// <summary>
    /// What's wrong, and with fix what was fixed: folders searched for in Steam, a server mission picked, and (deep)
    /// the map missions on the server repaired. A problem has a text, and a Steam link to install or verify, or a page.
    /// </summary>
    private object HealthCheck(bool fix, bool deep)
    {
        var s = _settings;
        var done = new List<string>();
        var problems = new List<object>();

        // the DayZ programs: searched for in Steam when one isn't found
        bool game = SteamLocator.IsGameDir(s.DayZDir), server = SteamLocator.IsServerDir(s.ServerDir), tools = SteamLocator.IsToolsDir(s.ToolsDir);
        if (fix && !(game && server && tools))
        {
            SteamLocator.Detect(s, SteamPath());
            TrySaveSettings();
            if (!game && SteamLocator.IsGameDir(s.DayZDir)) done.Add($"Found DayZ: {s.DayZDir}");
            if (!server && SteamLocator.IsServerDir(s.ServerDir)) done.Add($"Found DayZ Server: {s.ServerDir}");
            if (!tools && SteamLocator.IsToolsDir(s.ToolsDir)) done.Add($"Found DayZ Tools: {s.ToolsDir}");
            game = SteamLocator.IsGameDir(s.DayZDir); server = SteamLocator.IsServerDir(s.ServerDir); tools = SteamLocator.IsToolsDir(s.ToolsDir);
        }
        if (!game) problems.Add(Problem("dayz", "DayZ wasn't found on this PC.", "Install DayZ", url: "steam://install/" + SteamDayZ, pick: "dayz"));
        if (!server) problems.Add(Problem("server", "DayZ Server wasn't found. It's free in Steam (Library → Tools) and runs your mods and maps on this PC.", "Install DayZ Server", url: "steam://install/" + SteamServer, pick: "server"));
        if (!tools) problems.Add(Problem("tools", "DayZ Tools wasn't found. It's free in Steam (Library → Tools) and signs mods and packs maps.", "Install DayZ Tools", url: "steam://install/" + SteamTools, pick: "tools"));

        if (server)
        {
            var dir = s.ServerDir!;
            var missions = SteamLocator.Missions(dir);
            if (missions.Count == 0)
                problems.Add(Problem("missions", "Your DayZ Server has no missions (mpmissions is empty). Steam can put its files back.", "Verify in Steam", url: "steam://validate/" + SteamServer));
            else if (string.IsNullOrWhiteSpace(s.Mission) || !missions.Contains(s.Mission, StringComparer.OrdinalIgnoreCase))
            {
                var pick = missions.FirstOrDefault(m => m.Equals(MissionWriter.BaseMission, StringComparison.OrdinalIgnoreCase))
                    ?? missions.FirstOrDefault(m => m.StartsWith("dayzOffline.", StringComparison.OrdinalIgnoreCase)) ?? missions[0];
                if (fix)
                {
                    s.Mission = pick;
                    TrySaveSettings();
                    done.Add($"Picked the server mission {pick} for loot settings.");
                }
                else problems.Add(Problem("mission", $"No server mission is picked for loot settings ({pick} would be).", "Pick it", fix: "mission"));
            }
            if (!File.Exists(Path.Combine(dir, "serverDZ.cfg")))
                problems.Add(Problem("cfg", "serverDZ.cfg is missing from your DayZ Server folder. Steam can put it back.", "Verify in Steam", url: "steam://validate/" + SteamServer));
            if (!Directory.Exists(Path.Combine(dir, "mpmissions", MissionWriter.BaseMission)))
                problems.Add(Problem("base", $"Your DayZ Server has no {MissionWriter.BaseMission} mission, which maps and loot settings start from. Steam can put it back.", "Verify in Steam", url: "steam://validate/" + SteamServer));
            // missions of maps made by older versions crash the server: repaired the way Start server repairs them
            if (deep && fix && ServerProcesses(dir).Count == 0) done.AddRange(RepairMapMissions(dir));
            // the last start crashed (and nothing has run since)
            if (ServerProcesses(dir).Count == 0)
            {
                var log = Diagnostics.ReadServer(Logs.ServerProfileDir(dir));
                if (log.File != null && !log.Loaded && log.When is DateTime w && w > DateTime.Now.AddDays(-3) && log.CrashFiles.Any(c => c.When >= w.AddMinutes(-1)))
                    problems.Add(Problem("crash", $"The last start of DayZ Server crashed ({log.Stage}).", "Find and fix", page: "debug"));
            }
        }

        // the P: drive, when there is a map to pack
        if (tools && HasMaps() && MapPacker.WorkDriveProblem() is string why)
            problems.Add(Problem("workdrive", "Packing maps: " + why, "Open DayZ Tools", url: "steam://rungameid/" + SteamTools));

        return new { @fixed = done, problems, checkedAt = DateTime.Now.ToString("HH:mm") };
    }

    private static object Problem(string id, string text, string label, string? url = null, string? fix = null, string? page = null, string? pick = null) =>
        new { id, text, label, url, fix, page, pick };

    private bool HasMaps()
    {
        try { return Directory.GetDirectories(MapsDir()).Any(d => File.Exists(Path.Combine(d, MapFile))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Closes DayZ (game), DayZDiag (diag) or NavMeshGenerator (navmesh): asked nicely first, then made to.</summary>
    private string[] CloseProgram(string which)
    {
        var names = which switch
        {
            "game" => new[] { "DayZ_x64", "DayZ_BE" },
            "diag" => new[] { "DayZDiag_x64" },
            "navmesh" => new[] { "NavMeshGenerator" },
            _ => throw new ArgumentException("Unknown program."),
        };
        int n = 0;
        foreach (var name in names)
            foreach (var p in Process.GetProcessesByName(name))
            {
                using (p)
                {
                    try
                    {
                        p.CloseMainWindow();
                        if (!p.WaitForExit(8000)) { p.Kill(true); p.WaitForExit(8000); }
                        n++;
                    }
                    catch (InvalidOperationException) { } // already gone
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
        var title = which switch { "game" => "DayZ", "diag" => "DayZDiag", _ => "NavMeshGenerator" };
        return new[] { n > 0 ? $"Closed {title}." : $"{title} wasn't open." };
    }

    /// <summary>The mission a server start loads: the template line of the config it was started with.</summary>
    private static string? MissionOfStart(string serverDir, string arguments)
    {
        try
        {
            var m = System.Text.RegularExpressions.Regex.Match(arguments, "-config=(\"[^\"]+\"|\\S+)");
            var cfg = Path.Combine(serverDir, m.Success ? m.Groups[1].Value.Trim('"') : "serverDZ.cfg");
            if (!File.Exists(cfg)) return null;
            var t = ConfigPatcher.GetCfgValue(File.ReadAllText(cfg), "template")?.Trim().Trim('"');
            return string.IsNullOrWhiteSpace(t) ? null : t;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
