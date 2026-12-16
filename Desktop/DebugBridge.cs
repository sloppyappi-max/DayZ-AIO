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
                // a mission the app made: repaired at once, the way Start server repairs it
                var mission = MissionOfStart(serverDir, psi.Arguments);
                var missionDir = mission == null ? null : Path.Combine(serverDir, "mpmissions", mission);
                bool ours = missionDir != null && File.Exists(Path.Combine(missionDir, MapPacker.Marker));
                var repaired = new List<string>();
                if (ours)
                {
                    var vanilla = Path.Combine(serverDir, "mpmissions", MissionWriter.BaseMission);
                    try { repaired = MissionWriter.Repair(missionDir!, Directory.Exists(vanilla) ? vanilla : null); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Xml.XmlException) { }
                }
                var text = $"DayZ Server closed {what}. It got to: {log.Stage}. " + (repaired.Count > 0
                    ? $"The app fixed {mission} by itself ({string.Join(", ", repaired)}). Start it again."
                    : ours ? "Open the Debug page and click Find and fix: it finds what crashes it and fixes it by itself."
                    : "Open the Debug page to see why, and copy the report from there.");
                Diagnostics.LogError(AppSettings.DefaultFolder, "DayZ Server", text, log.File);
                _win.Dispatcher.BeginInvoke(() =>
                {
                    try { _web.PostWebMessageAsJson(JsonSerializer.Serialize(new { @event = "server.crashed", text, stage = log.Stage, code, mission, ours, repaired }, Json)); }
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
            case "debug.find":
                return await FindCrash(Str(a, "mission") ?? "");
            case "debug.findStop":
                if (_findJob == null) return new[] { "Nothing is running." };
                _findJob.Cancel();
                return new[] { "Stopping…" };
            case "debug.useDayZ":
                return await UseDayZFiles(Str(a, "mission") ?? "", a);
            case "debug.repairMap":
                return await RepairMap(Str(a, "mission") ?? "");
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

    // ------------------------------------------------------------------ finding what crashes a map
    private CancellationTokenSource? _findJob;

    /// <summary>The map DayZ AIO made whose mission this is: its name, or null.</summary>
    private string? MapOfMission(string mission)
    {
        try
        {
            foreach (var d in Directory.GetDirectories(MapsDir()))
                if (string.Equals(ReadInfo(d)?.Mission, mission, StringComparison.OrdinalIgnoreCase)) return Path.GetFileName(d);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    private void FindProgress(double fraction, string text)
    {
        _win.Dispatcher.BeginInvoke(() =>
        {
            try { _web.PostWebMessageAsJson(JsonSerializer.Serialize(new { @event = "debug.progress", fraction = Math.Round(Math.Clamp(fraction, 0, 1), 3), text }, Json)); }
            catch (Exception) { /* the window is closing */ }
        });
    }

    /// <summary>
    /// Starts DayZ Server on copies of a map's mission, swapping some of its files for Chernarus's each time, until it
    /// knows which file makes the server crash (see CrashFinder). The map's own mission isn't changed.
    /// </summary>
    private async Task<object> FindCrash(string mission)
    {
        var server = RequireServer();
        if (!SteamLocator.Missions(server).Contains(mission, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Pick one of your server's missions.");
        var name = MapOfMission(mission) ?? throw new InvalidOperationException($"{mission} isn't the mission of a map made by DayZ AIO on this PC, so its map's mod isn't known.");
        if (!Directory.Exists(Path.Combine(server, "@" + name)) || !File.Exists(Path.Combine(server, MapCfg(name))))
            throw new InvalidOperationException($"Pack the map {name} first: it isn't on your server yet.");
        var vanilla = Path.Combine(server, "mpmissions", MissionWriter.BaseMission);
        if (!Directory.Exists(vanilla)) throw new InvalidOperationException($"Your server has no {MissionWriter.BaseMission} mission to compare with. Verify DayZ Server's files in Steam.");
        if (ServerProcesses(server).Count > 0) throw new InvalidOperationException("Stop DayZ Server first: this starts it by itself several times.");
        if (_mapJob != null) throw new InvalidOperationException($"The map maker is busy ({_mapJobName}). Wait for it, or stop it.");
        if (_findJob != null) throw new InvalidOperationException("It is already looking. Wait for it, or click Stop.");
        var mapMission = Path.Combine(server, "mpmissions", mission);
        var world = Path.GetExtension(mission).TrimStart('.');
        _findJob = new CancellationTokenSource();
        var ct = _findJob.Token;
        try
        {
            var parts = await Task.Run(() => { var l = CrashFinder.Swappable(mapMission, vanilla, out var n); return (l, n); }, ct);
            int done = 0, guess = 2 + (int)Math.Ceiling(Math.Log2(Math.Max(1, parts.l.Count))) + 1;
            var result = await CrashFinder.Search(parts.l, async (swap, label) =>
            {
                var r = await CrashRun(server, name, mapMission, vanilla, world, swap, f => FindProgress((done + f) / guess, $"Try {done + 1}: {label}. " + (f < 0.05 ? "Getting it ready…" : "Waiting for DayZ Server…")), ct);
                done++;
                guess = Math.Max(guess, done + 1);
                return r;
            }, ct);
            var allRuns = result.Runs.ToList();
            var summary = result.Summary;
            CrashFinder.FlagResult? flags = null;
            CrashFinder.ProtoResult? proto = null;
            // the loot tiers file: which of its flags, and where on the map
            if (result.Cause.Any(p => p.Key == "areaflags"))
            {
                // with Chernarus's copies of the other files that crash it, so only the loot tiers' own cause is left
                var others = result.Cause.Where(p => p.Key != "areaflags").ToList();
                flags = await FlagsSearch(server, name, mapMission, vanilla, world, others, () => done, d => { done = d; }, () => guess, g => { guess = g; }, ct);
                if (flags != null) { allRuns.AddRange(flags.Runs); summary += " " + flags.Summary; }
            }
            if (result.Cause.Any(p => p.Key == "proto"))
            {
                var others = result.Cause.Where(p => p.Key != "proto").ToList();
                proto = await ProtoSearch(server, name, mapMission, vanilla, world, others, () => done, d => { done = d; }, () => guess, g => { guess = g; }, ct);
                if (proto != null) { allRuns.AddRange(proto.Runs); summary += " " + proto.Summary; }
            }
            FindProgress(1, "Done");
            var lines = allRuns.Select(r => $"{r.Label}: {(r.Result == CrashFinder.Outcome.Loaded ? "loaded" : r.Result == CrashFinder.Outcome.Crashed ? "crashed" : "took too long")} ({r.Detail})").ToList();
            Diagnostics.LogError(AppSettings.DefaultFolder, "Find what crashes " + mission, summary, string.Join(" | ", lines.Concat(parts.n)));
            // what Repair map would change, kept in the map's folder for it
            var fix = CrashFinder.FixFor(result.Cause, flags, proto);
            var found = Path.Combine(MapDir(name), CrashFinder.FoundFile);
            if (fix != null) CrashFinder.SaveFix(found, fix);
            else if (File.Exists(found)) File.Delete(found);
            return new
            {
                mission, summary, notes = parts.n, runs = lines,
                cause = result.Cause.Select(p => new { key = p.Key, title = p.Title }).ToList(),
                fix = fix == null ? null : CrashFinder.Explain(fix),
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException("Stopped looking.");
        }
        finally
        {
            _findJob.Dispose();
            _findJob = null;
        }
    }

    /// <summary>
    /// Looks inside the map's loot tiers file (see CrashFinder.SearchFlags): the server is started on test copies of the
    /// mission with Chernarus's loot tiers file, some of whose flags are the map's own. Null when the files can't be mixed.
    /// </summary>
    private async Task<CrashFinder.FlagResult?> FlagsSearch(string server, string name, string mapMission, string vanilla, string world,
        IReadOnlyList<CrashFinder.Part> others, Func<int> getDone, Action<int> setDone, Func<int> getGuess, Action<int> setGuess, CancellationToken ct)
    {
        var limits = Path.Combine(mapMission, "cfglimitsdefinition.xml");
        var (ours, theirs) = await Task.Run(() =>
        {
            // the map's file as a start of the server repairs it
            var tmp = Path.Combine(Path.GetTempPath(), $"dzaio_flags_{Guid.NewGuid():N}.map");
            try
            {
                File.Copy(Path.Combine(mapMission, LootTiers.FlagsFile), tmp);
                LootTiers.FixHeader(tmp, Path.Combine(vanilla, LootTiers.FlagsFile), fix: true);
                LootTiers.ThinUsage(tmp, limits, fix: true);
                return (LootTiers.ReadLayers(tmp), LootTiers.ReadLayers(Path.Combine(vanilla, LootTiers.FlagsFile)));
            }
            finally { try { File.Delete(tmp); } catch (IOException) { } }
        }, ct);
        if (ours == null || theirs == null || !CrashFinder.Mixable(ours, theirs)) return null;
        var (usageNames, valueNames) = LootTiers.FlagNames(limits);
        setGuess(getDone() + 20);
        return await CrashFinder.SearchFlags(ours, theirs, usageNames, valueNames, async (trial, label) =>
        {
            int done = getDone();
            var r = await CrashRun(server, name, mapMission, vanilla, world, others,
                f => FindProgress((done + f) / getGuess(), $"Try {done + 1}: {label}. " + (f < 0.05 ? "Getting it ready…" : "Waiting for DayZ Server…")), ct,
                dir => CrashFinder.MixFlags(ours, theirs, trial, Path.Combine(dir, LootTiers.FlagsFile)));
            setDone(done + 1);
            setGuess(Math.Max(getGuess(), done + 2));
            return r;
        }, ct);
    }

    /// <summary>Looks inside the map's loot spots file (see CrashFinder.SearchProto), with Chernarus's copies of the other files that crash it.</summary>
    private async Task<CrashFinder.ProtoResult?> ProtoSearch(string server, string name, string mapMission, string vanilla, string world,
        IReadOnlyList<CrashFinder.Part> others, Func<int> getDone, Action<int> setDone, Func<int> getGuess, Action<int> setGuess, CancellationToken ct)
    {
        System.Xml.Linq.XDocument ours, theirs;
        try
        {
            ours = await Task.Run(() => System.Xml.Linq.XDocument.Load(Path.Combine(mapMission, "mapgroupproto.xml")), ct);
            theirs = await Task.Run(() => System.Xml.Linq.XDocument.Load(Path.Combine(vanilla, "mapgroupproto.xml")), ct);
        }
        catch (System.Xml.XmlException) { return null; }
        setGuess(getDone() + 12);
        return await CrashFinder.SearchProto(ours, theirs, async (names, label) =>
        {
            int done = getDone();
            var r = await CrashRun(server, name, mapMission, vanilla, world, others,
                f => FindProgress((done + f) / getGuess(), $"Try {done + 1}: {label}. " + (f < 0.05 ? "Getting it ready…" : "Waiting for DayZ Server…")), ct,
                dir => CrashFinder.MixProto(ours, theirs, names, Path.Combine(dir, "mapgroupproto.xml")));
            setDone(done + 1);
            setGuess(Math.Max(getGuess(), done + 2));
            return r;
        }, ct);
    }

    /// <summary>
    /// One start of DayZ Server on a test copy of the mission, with these parts from Chernarus (and prepare's changes to
    /// the copy). Everything it made goes again.
    /// </summary>
    private static async Task<(CrashFinder.Outcome, string)> CrashRun(string server, string name, string mapMission, string vanilla, string world,
        IReadOnlyList<CrashFinder.Part> swap, Action<double> report, CancellationToken ct, Action<string>? prepare = null)
    {
        var t = new TempItems();
        Process? proc = null;
        try
        {
            report(0);
            var missionName = $"dzaio_find_{t.Id}.{world}";
            var dir = t.NewFolder(t.EnsureFolder(Path.Combine(server, "mpmissions")), missionName);
            await Task.Run(() => { CrashFinder.Build(mapMission, vanilla, swap, dir); prepare?.Invoke(dir); }, ct);
            var text = await File.ReadAllTextAsync(Path.Combine(server, MapCfg(name)), ct);
            text = ConfigPatcher.SetCfgValue(text, "template", $"\"{missionName}\"");
            text = ConfigPatcher.SetCfgValue(text, "hostname", "\"DayZ AIO crash test\"");
            text = ConfigPatcher.SetCfgValue(text, "password", $"\"test{t.Id}\"");
            var cfg = t.NewFile(server, $"dzaio_find_{t.Id}.cfg", text);
            var profileName = $"dzaio_find_{t.Id}";
            var profile = t.NewFolder(server, profileName);
            proc = Process.Start(new ProcessStartInfo(Path.Combine(server, "DayZServer_x64.exe"),
                $"-config={Path.GetFileName(cfg)} -port={Launcher.Port} -profiles={profileName} \"-mod=@{name}\" -dologs -freezecheck")
            {
                WorkingDirectory = server, UseShellExecute = true, WindowStyle = ProcessWindowStyle.Minimized,
            }) ?? throw new InvalidOperationException("DayZ Server didn't start.");
            var running = proc;
            return await Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                TimeSpan? crashFileAt = null;
                while (true)
                {
                    await Task.Delay(3000, ct);
                    var log = Diagnostics.ReadServer(profile);
                    if (log.Loaded) return (CrashFinder.Outcome.Loaded, $"loaded in {sw.Elapsed.TotalSeconds:F0} s");
                    if (running.HasExited)
                    {
                        int code;
                        try { code = running.ExitCode; } catch (InvalidOperationException) { code = 0; }
                        var how = code == unchecked((int)0xC0000094) ? "Integer division by zero" : code == unchecked((int)0xC0000005) ? "access violation" : $"code 0x{code:X8}";
                        return (CrashFinder.Outcome.Crashed, $"closed with {how} at: {log.Stage}");
                    }
                    // a crash that leaves its window open: its crash file is there, and it doesn't load
                    if (log.CrashFiles.Count > 0) crashFileAt ??= sw.Elapsed;
                    if (crashFileAt is TimeSpan c && sw.Elapsed - c > TimeSpan.FromSeconds(20))
                        return (CrashFinder.Outcome.Crashed, $"crashed (it left a crash file) at: {log.Stage}");
                    if (sw.Elapsed > TimeSpan.FromMinutes(25)) return (CrashFinder.Outcome.TooLong, $"still not loaded after 25 minutes, at: {log.Stage}");
                    report(0.05 + 0.9 * Math.Min(1, sw.Elapsed.TotalSeconds / 240));
                }
            }, ct);
        }
        finally
        {
            await Task.Run(() =>
            {
                try
                {
                    if (proc != null && !proc.HasExited)
                    {
                        proc.CloseMainWindow();
                        if (!proc.WaitForExit(8000)) { proc.Kill(); proc.WaitForExit(8000); }
                    }
                }
                catch (InvalidOperationException) { } // already gone
                catch (System.ComponentModel.Win32Exception) { }
                proc?.Dispose();
                t.Clean();
            });
        }
    }

    /// <summary>
    /// Repair map: puts the fix for what the last search found into a test copy of the map's mission and starts DayZ
    /// Server on it once. Only when it loads is the fix put into the map's mission (on the server and in the map's
    /// folder, after a backup), and kept so making the map again puts it in again.
    /// </summary>
    private async Task<object> RepairMap(string mission)
    {
        var server = RequireServer();
        if (!SteamLocator.Missions(server).Contains(mission, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Pick one of your server's missions.");
        var name = MapOfMission(mission) ?? throw new InvalidOperationException($"{mission} wasn't made by DayZ AIO on this PC, so it isn't changed here.");
        var foundFile = Path.Combine(MapDir(name), CrashFinder.FoundFile);
        var fix = CrashFinder.LoadFix(foundFile) ?? throw new InvalidOperationException("Click Find what crashes first: Repair map puts in the fix for what it finds.");
        if (!Directory.Exists(Path.Combine(server, "@" + name)) || !File.Exists(Path.Combine(server, MapCfg(name))))
            throw new InvalidOperationException($"Pack the map {name} first: it isn't on your server yet.");
        var vanilla = Path.Combine(server, "mpmissions", MissionWriter.BaseMission);
        if (!Directory.Exists(vanilla)) throw new InvalidOperationException($"Your server has no {MissionWriter.BaseMission} mission to compare with. Verify DayZ Server's files in Steam.");
        if (ServerProcesses(server).Count > 0) throw new InvalidOperationException("Stop DayZ Server first: this starts it by itself once to check the fix.");
        if (_mapJob != null) throw new InvalidOperationException($"The map maker is busy ({_mapJobName}). Wait for it, or stop it.");
        if (_findJob != null) throw new InvalidOperationException("It is already busy. Wait for it, or click Stop.");
        var mapMission = Path.Combine(server, "mpmissions", mission);
        var world = Path.GetExtension(mission).TrimStart('.');
        _findJob = new CancellationTokenSource();
        var ct = _findJob.Token;
        try
        {
            var (outcome, detail) = await CrashRun(server, name, mapMission, vanilla, world, Array.Empty<CrashFinder.Part>(),
                f => FindProgress(f, "Checking the repaired map: " + (f < 0.05 ? "getting a test copy ready…" : "waiting for DayZ Server…")), ct,
                dir => CrashFinder.ApplyFix(dir, vanilla, fix));
            FindProgress(1, "Done");
            Diagnostics.LogError(AppSettings.DefaultFolder, "Repair map " + mission, outcome == CrashFinder.Outcome.Loaded ? "the repaired copy loaded" : "the repaired copy didn't load", detail);
            if (outcome != CrashFinder.Outcome.Loaded)
                return new
                {
                    ok = false,
                    lines = new[]
                    {
                        $"With the fix, DayZ Server still didn't load the map: it {detail}. Nothing was changed.",
                        "Click Find what crashes again (it looks at the map as it is now), or use Chernarus's files with the other button. Copy the report and send it.",
                    },
                };
            var backup = Path.Combine(MapDir(name), "backups", $"{mission}-before-repair-{DateTime.Now:yyyyMMdd-HHmmss}");
            var l = await Task.Run(() =>
            {
                var notes = new List<string> { $"Checked first: DayZ Server loaded the repaired map ({detail})." };
                foreach (var (md, where) in new[] { (mapMission, "server"), (Path.Combine(MapDir(name), "mission", mission), "map folder") })
                {
                    if (!Directory.Exists(md)) continue;
                    CrashFinder.CopyMission(md, Path.Combine(backup, where));
                    var changed = CrashFinder.ApplyFix(md, vanilla, fix);
                    if (where == "server") notes.AddRange(changed);
                }
                CrashFinder.SaveFix(Path.Combine(MapDir(name), CrashFinder.FixFile), fix);
                File.Delete(foundFile);
                notes.Add($"Repaired {mission} on the server and in the map's folder. The files before are in {backup}. Making the map again puts this fix in again.");
                return notes;
            });
            return new { ok = true, lines = l };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException("Stopped. Nothing was changed.");
        }
        finally
        {
            _findJob.Dispose();
            _findJob = null;
        }
    }

    /// <summary>Puts Chernarus's files for the parts found into the map's mission (on the server and in the map's folder), with a backup.</summary>
    private async Task<object> UseDayZFiles(string mission, JsonElement a)
    {
        var server = RequireServer();
        if (!SteamLocator.Missions(server).Contains(mission, StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Pick one of your server's missions.");
        var name = MapOfMission(mission) ?? throw new InvalidOperationException($"{mission} wasn't made by DayZ AIO on this PC, so it isn't changed here.");
        if (ServerProcesses(server).Count > 0) throw new InvalidOperationException("Stop DayZ Server first.");
        var keys = a.TryGetProperty("parts", out var pe) && pe.ValueKind == JsonValueKind.Array
            ? pe.EnumerateArray().Select(e => e.GetString() ?? "").ToHashSet() : new HashSet<string>();
        var parts = CrashFinder.Parts.Where(p => keys.Contains(p.Key)).ToList();
        if (parts.Count == 0) throw new ArgumentException("Find what crashes it first.");
        var vanilla = Path.Combine(server, "mpmissions", MissionWriter.BaseMission);
        var backup = Path.Combine(MapDir(name), "backups", $"{mission}-before-dayz-files-{DateTime.Now:yyyyMMdd-HHmmss}");
        return await Task.Run(() =>
        {
            var l = new List<string>();
            foreach (var md in new[] { Path.Combine(server, "mpmissions", mission), Path.Combine(MapDir(name), "mission", mission) })
            {
                if (!Directory.Exists(md)) continue;
                var saved = CrashFinder.UseDayZFiles(md, vanilla, parts, Path.Combine(backup, l.Count == 0 ? "server" : "map folder"));
                l.Add($"{md}: now uses Chernarus's {CrashFinder.Short(parts)} ({saved.Count} files backed up).");
            }
            l.Add($"The map's own files are in {backup}. Making the map again writes its own files again.");
            return l.ToArray();
        });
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
