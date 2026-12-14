using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using DayZAIO.Core;
using DayZAIO.Core.RealMap;

namespace DayZAIO.Desktop;

/// <summary>
/// The Debug page: what DayZ Server was doing when it stopped, its crash files, DayZ's script errors, the app's own
/// errors, a check (and repair) of a server mission, and a report to copy. Also watches the server the app starts and
/// tells the page when it closes while still loading.
/// </summary>
internal sealed partial class Bridge
{
    private bool _stoppingServer;

    /// <summary>Starts DayZ Server and watches it: if it closes before it has finished loading, the page is told why.</summary>
    private Process? StartServer(ProcessStartInfo psi, string serverDir)
    {
        _stoppingServer = false;
        var started = DateTime.Now;
        var p = Process.Start(psi);
        _server = p;
        if (p == null) return null;
        try
        {
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) =>
            {
                int code;
                try { code = p.ExitCode; } catch (InvalidOperationException) { code = 0; }
                if (_stoppingServer) return;
                var log = Diagnostics.ReadServer(Logs.ServerProfileDir(serverDir));
                bool fresh = log.When != null && log.When >= started.AddSeconds(-5);
                bool crashed = code != 0 || (fresh && !log.Loaded);
                if (!crashed) return;
                var what = code == unchecked((int)0xC0000094) ? "with \"Integer division by zero\""
                    : code == unchecked((int)0xC0000005) ? "with an access violation (a crash)"
                    : code != 0 ? $"with error code 0x{code:X8}" : "before it finished loading";
                var text = $"DayZ Server closed {what}. It got to: {log.Stage}. Open the Debug page to see why, and copy the report from there.";
                Diagnostics.LogError(AppSettings.DefaultFolder, "DayZ Server", text, log.File);
                _win.Dispatcher.BeginInvoke(() =>
                {
                    try { _web.PostWebMessageAsJson(JsonSerializer.Serialize(new { @event = "server.crashed", text, stage = log.Stage, code }, Json)); }
                    catch (Exception) { /* the window is closing */ }
                });
            };
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } // can't watch it: it still runs
        return p;
    }

    private async Task<object?> HandleDebug(string cmd, JsonElement a)
    {
        switch (cmd)
        {
            case "debug.state":
            {
                var server = SteamLocator.IsServerDir(_settings.ServerDir) ? _settings.ServerDir : null;
                return await Task.Run(() => new
                {
                    server = server == null ? null : Diagnostics.ReadServer(Logs.ServerProfileDir(server)),
                    profiles = server == null ? null : Logs.ServerProfileDir(server),
                    client = SafeReadLog(Logs.ClientLogDir),
                    clientDir = Logs.ClientLogDir,
                    errors = Diagnostics.ReadErrors(AppSettings.DefaultFolder),
                    errorFile = Path.Combine(AppSettings.DefaultFolder, Diagnostics.ErrorFile),
                    missions = server == null ? new List<string>() : SteamLocator.Missions(server),
                    mission = _settings.Mission,
                    running = server != null && ServerProcesses(server).Count > 0,
                });
            }
            case "debug.check":
            {
                var (dir, mission, ours) = DebugMission(a);
                var baseMission = Path.Combine(RequireServer(), "mpmissions", MissionWriter.BaseMission);
                var found = await Task.Run(() => Diagnostics.CheckMission(dir, Directory.Exists(baseMission) && !SamePath(baseMission, dir) ? baseMission : null));
                return new { mission, ours, findings = found };
            }
            case "debug.repair":
            {
                var (dir, mission, ours) = DebugMission(a);
                if (!ours) throw new InvalidOperationException($"{mission} wasn't made by DayZ AIO, so it isn't changed here. The check shows what to fix in its files.");
                var server = RequireServer();
                if (ServerProcesses(server).Count > 0) throw new InvalidOperationException("Stop DayZ Server first, then repair.");
                var baseMission = Path.Combine(server, "mpmissions", MissionWriter.BaseMission);
                var done = await Task.Run(() => MissionWriter.Repair(dir, Directory.Exists(baseMission) ? baseMission : null));
                return done.Count == 0 ? new[] { $"Nothing to repair in {mission}." } : new[] { $"Repaired {mission}: switched off or fixed {string.Join(", ", done)}." };
            }
            case "debug.report":
            {
                var server = SteamLocator.IsServerDir(_settings.ServerDir) ? _settings.ServerDir : null;
                var mission = a.ValueKind == JsonValueKind.Object ? Str(a, "mission") : null;
                return await Task.Run(() =>
                {
                    var log = server == null
                        ? new Diagnostics.ServerLog(null, null, false, "No server folder", "Set your DayZ Server folder on the Test in DayZ page.", new(), new(), new(), new())
                        : Diagnostics.ReadServer(Logs.ServerProfileDir(server));
                    List<Diagnostics.Finding>? check = null;
                    if (server != null && !string.IsNullOrWhiteSpace(mission) && SteamLocator.Missions(server).Contains(mission!, StringComparer.OrdinalIgnoreCase))
                    {
                        var baseMission = Path.Combine(server, "mpmissions", MissionWriter.BaseMission);
                        var dir = Path.Combine(server, "mpmissions", mission!);
                        check = Diagnostics.CheckMission(dir, Directory.Exists(baseMission) && !SamePath(baseMission, dir) ? baseMission : null);
                    }
                    var client = Logs.Newest(Logs.ClientLogDir) is FileInfo f ? Logs.Problems(SafeTail(f.FullName), null, 60) : new List<string>();
                    var s = _settings;
                    var folders = new (string, string?, bool)[]
                    {
                        ("DayZ", s.DayZDir, SteamLocator.IsGameDir(s.DayZDir)), ("DayZ Server", s.ServerDir, SteamLocator.IsServerDir(s.ServerDir)),
                        ("DayZ Tools", s.ToolsDir, SteamLocator.IsToolsDir(s.ToolsDir)), ("Output", s.EffectiveOutputDir, Directory.Exists(s.EffectiveOutputDir)),
                        ("Server mission (Test page)", s.Mission, true),
                    };
                    var version = typeof(Bridge).Assembly.GetName().Version?.ToString(3) ?? "?";
                    return new { text = Diagnostics.Report(version, folders, log, client, Diagnostics.ReadErrors(AppSettings.DefaultFolder), mission, check) };
                });
            }
            case "debug.copy":
                Clipboard.SetText(Str(a, "text") ?? "");
                return null;
            case "debug.save":
            {
                var dir = _settings.EffectiveOutputDir;
                Directory.CreateDirectory(dir);
                var file = Path.Combine(dir, $"Debug report {DateTime.Now:yyyy-MM-dd HHmm}.txt");
                await File.WriteAllTextAsync(file, Str(a, "text") ?? "");
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file}\"") { UseShellExecute = true });
                return new { file };
            }
            case "debug.log":
                // an error the page caught (a click that failed, a script error on the page)
                Diagnostics.LogError(AppSettings.DefaultFolder, Str(a, "what") ?? "page", Str(a, "message") ?? "", Str(a, "detail"));
                return null;
            case "debug.clear":
            {
                var f = Path.Combine(AppSettings.DefaultFolder, Diagnostics.ErrorFile);
                if (File.Exists(f)) File.Delete(f);
                return null;
            }
            default:
                throw new ArgumentException($"Unknown command: {cmd}");
        }
    }

    /// <summary>The mission named in the command: its folder on the server, its name, and whether DayZ AIO made it.</summary>
    private (string Dir, string Mission, bool Ours) DebugMission(JsonElement a)
    {
        var server = RequireServer();
        var mission = Str(a, "mission") ?? "";
        if (!SteamLocator.Missions(server).Contains(mission, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Pick one of your server's missions.");
        var dir = Path.Combine(server, "mpmissions", mission);
        return (dir, mission, File.Exists(Path.Combine(dir, MapPacker.Marker)));
    }

    private static bool SamePath(string x, string y) =>
        string.Equals(Path.GetFullPath(x).TrimEnd('\\', '/'), Path.GetFullPath(y).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private static string SafeTail(string file)
    {
        try { return Logs.Tail(file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    private static object? SafeReadLog(string dir)
    {
        try { return ReadLog(dir, null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
