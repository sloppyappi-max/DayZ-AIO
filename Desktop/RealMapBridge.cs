using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using DayZAIO.Core;
using DayZAIO.Core.RealMap;

namespace DayZAIO.Desktop;

/// <summary>
/// The real-world map maker (realmap.*): find a place, make the map from real heights and OpenStreetMap, measure DayZ's
/// buildings once with the server, pack the map with DayZ Tools and play it on the local server.
/// Long jobs send { event: "realmap.progress", job, fraction, text } while they run; one job runs at a time.
/// </summary>
internal sealed partial class Bridge
{
    private CancellationTokenSource? _mapJob;
    private string? _mapJobName;
    private bool _scanLoaded;

    /// <summary>Folder names on P: that belong to DayZ or DayZ Tools.</summary>

    private const string MapFile = "map.json";

    private async Task<object?> HandleRealMap(string cmd, JsonElement a)
    {
        LoadScan();
        switch (cmd)
        {
            case "realmap.state":
                return MapState();
            case "realmap.search":
            {
                var q = (Str(a, "query") ?? "").Trim();
                if (q.Length < 2) return new List<object>();
                using var gc = NewGeo();
                try
                {
                    var found = await gc.SearchAsync(q);
                    return found.Select(p => new { name = p.Name, detail = p.Detail, lat = p.Lat, lon = p.Lon, box = p.Box }).ToList();
                }
                catch (HttpRequestException e)
                {
                    throw new InvalidOperationException($"Searching didn't work ({e.Message}). Check your internet connection, or click the globe instead.");
                }
            }
            case "realmap.peek":
            {
                // a quick look at the real heights of a square before making it
                var (lat, lon, size) = PlaceArg(a);
                var proj = new LocalProjection(lat, lon, size);
                using var gc = NewGeo();
                HeightSource hs;
                try { hs = await gc.LoadHeightsAsync(proj, Peek.Cell(size), null, CancellationToken.None); }
                catch (HttpRequestException e) { throw new InvalidOperationException($"Couldn't download the heights for a look ({e.Message}). Check your internet connection."); }
                var look = await Task.Run(() => Peek.Make(hs, proj));
                return new
                {
                    lat, lon, size,
                    image = "data:image/png;base64," + Convert.ToBase64String(look.Png),
                    lowest = look.Lowest, highest = look.Highest, sea = look.SeaPercent, missing = hs.MissingTiles,
                };
            }
            case "realmap.cancel":
                if (_mapJob == null) return new[] { "Nothing is running." };
                _mapJob.Cancel();
                return new[] { "Stopping…" };
            case "realmap.build":
                return await BuildMap(MapOptions(a));
            case "realmap.open":
                return OpenMap(MapNameArg(a));
            case "realmap.delete":
            {
                var name = MapNameArg(a);
                if (_mapJob != null && _mapJobName == name) throw new InvalidOperationException("That map is busy. Stop it first.");
                var dir = MapDir(name);
                SafeFiles.DeleteFolder(dir, $"{name} wasn't deleted because a program has one of its files open. Close it (DayZ Tools or a window showing the map's folder), then try again.");
                return MapState();
            }
            case "realmap.edit3d":
                return await OpenEditor(MapNameArg(a));
            case "realmap.save3d":
                return await SaveEditor(MapNameArg(a), a);
            case "realmap.reset3d":
                return await ResetEditor(MapNameArg(a));
            case "realmap.loot":
                return LootData(MapNameArg(a));
            case "realmap.lootSave":
                return await SaveLoot(MapNameArg(a), a);
            case "realmap.scan":
                return await ScanBuildings();
            case "realmap.pack":
                return await PackMap(MapNameArg(a));
            case "realmap.navmesh":
                return await MakeNavmesh(MapNameArg(a));
            case "realmap.server":
            {
                var name = MapNameArg(a);
                var server = RequireServer();
                if (ServerProcesses(server).Count > 0) throw new InvalidOperationException("Your DayZ Server is already running. Stop it first.");
                var cfg = MapCfg(name);
                if (!Directory.Exists(Path.Combine(server, "@" + name)) || !File.Exists(Path.Combine(server, cfg)))
                    throw new InvalidOperationException("Pack the map first: it isn't on your server yet.");
                // missions made by older versions: an event switched on with no spots crashes the server (division by zero)
                var fixedNote = new List<string>();
                var mapInfo = ReadInfo(MapDir(name));
                if (mapInfo?.Mission is string tierMission)
                {
                    try
                    {
                        if (await Task.Run(() => RewriteFlags(server, name, mapInfo, tierMission)))
                            fixedNote.Add("Wrote the map's loot tiers (areaflags.map) again, laid out like DayZ's own file: the old layout made DayZ Server crash with \"Integer division by zero\".");
                    }
                    catch (IOException) { } // the server is started anyway
                    catch (UnauthorizedAccessException) { }
                }
                if (mapInfo?.Mission is string mission)
                    foreach (var md in new[] { Path.Combine(server, "mpmissions", mission), Path.Combine(MapDir(name), "mission", mission) })
                    {
                        try
                        {
                            var off = Directory.Exists(md) ? MissionWriter.Repair(md, Path.Combine(server, "mpmissions", MissionWriter.BaseMission)) : new List<string>();
                            if (off.Count > 0 && fixedNote.Count == 0)
                                fixedNote.Add($"Repaired the map's mission so DayZ Server doesn't crash with \"Integer division by zero\": switched off or fixed {string.Join(", ", off)}.");
                        }
                        catch (IOException) { } // the server is started anyway
                        catch (UnauthorizedAccessException) { }
                    }
                StartServer(new ProcessStartInfo(Path.Combine(server, "DayZServer_x64.exe"),
                    Launcher.ServerArgs(new[] { "@" + name }, Array.Empty<string>(), config: cfg))
                {
                    WorkingDirectory = server, UseShellExecute = true,
                }, server);
                return fixedNote.Concat(new[]
                {
                    $"Started DayZ Server on your map ({cfg}). The first start of a new map takes longer than usual; its window shows when it's ready.",
                    "Then click Join.",
                }).ToArray();
            }
            case "realmap.join":
            {
                var name = MapNameArg(a);
                if (GameRunning()) throw new InvalidOperationException("DayZ is still open. Close it completely first (Exit in its main menu), then click Join again.");
                var game = _settings.DayZDir;
                if (!SteamLocator.IsGameDir(game)) throw new InvalidOperationException("Set your DayZ game folder first.");
                if (!Directory.Exists(Path.Combine(game!, "@" + name))) throw new InvalidOperationException("Pack the map first: your DayZ game folder doesn't have it yet.");
                return new[] { StartGame(game!, Launcher.GameArgs(new[] { "@" + name }), Launcher.Port, "DayZ with your map") };
            }
            default:
                throw new ArgumentException($"Unknown command: {cmd}");
        }
    }

    // ------------------------------------------------------------------ making a map
    private async Task<object> BuildMap(RealMapOptions o)
    {
        var server = _settings.ServerDir;
        var baseMission = SteamLocator.IsServerDir(server) ? Path.Combine(server!, "mpmissions", MissionWriter.BaseMission) : null;
        var dir = MapDir(o.Name);
        var ct = StartJob(o.Name);
        var progress = MapProgress("build");
        try
        {
            return await Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                var L = MapLayout.For(o.Size, o.HighDetail);
                var proj = new LocalProjection(o.Lat, o.Lon, o.Size);
                using var gc = NewGeo();
                HeightSource hs;
                string json;
                try
                {
                    hs = await gc.LoadHeightsAsync(proj, L.Cell, Stage(progress, 0, 0.08), ct);
                    json = await gc.LoadOsmAsync(proj, Stage(progress, 0.08, 0.17), ct);
                }
                catch (HttpRequestException e)
                {
                    var advice = e.Message.StartsWith("OpenStreetMap's servers", StringComparison.Ordinal) ? "" : " Check your internet connection and try again.";
                    throw new InvalidOperationException($"Downloading the real-world data didn't work. {e.Message}{advice} What was already downloaded is kept, so trying again carries on from there.");
                }
                var osm = OsmData.Parse(json, proj);
                // the satellite picture, for trees where it shows them: the map is made without it if it can't be had
                Imagery? sat = null;
                if (o.Forests && o.SatelliteTrees || o.SatelliteColours)
                {
                    using var store = new MapTiles(Path.Combine(AppSettings.DefaultFolder, "map downloads"));
                    sat = await Imagery.LoadAsync(store, proj, Stage(progress, 0.17, 0.08), ct);
                }
                var w = WorldGen.Build(o, hs, osm, Stage(progress, 0.25, 0.45), ct, sat);
                if ((o.Forests && o.SatelliteTrees || o.SatelliteColours) && sat == null)
                    w.Notes.Add("The satellite picture couldn't be downloaded (EOX's server didn't answer), so trees are only where OpenStreetMap has woods drawn and the ground's colours come from the land use. Make the map again later to add them.");
                else if (sat != null) w.Notes.Add("The ground's colours and trees come from the satellite picture: Sentinel-2 cloudless by EOX (contains modified Copernicus Sentinel data). Say so if you share the map.");
                Directory.CreateDirectory(dir);
                // keep the map as made for the 3D editor, and put the changes made in 3D back on it
                var made = Guid.NewGuid().ToString("N");
                w.Notes.AddRange(MapEditor.AfterMake(w, dir, made));
                var output = TerrainWriter.Write(w, dir, Stage(progress, 0.7, 0.27), ct);
                var log = new List<string>();
                if (hs.MissingTiles > 0) w.Notes.Add($"{hs.MissingTiles} height tiles couldn't be downloaded, so parts of the map are flat. Make the map again to retry them.");
                progress.Report(new Progress("mission", 0.98, $"Writing the server mission ({MissionWriter.MissionName(o.Name)}): loot tiers, spawn points and the map's settings"));
                var missionDir = Path.Combine(dir, "mission", MissionWriter.MissionName(o.Name));
                // loot tiers: worked out again; what was painted stays if the map is the same place and size
                var old = ReadInfo(dir);
                var zones = LootTiers.Make(w);
                var oldZones = LootTiers.Load(Path.Combine(dir, LootTiers.DataFile));
                bool samePlace = old?.Options is { } oo && oo.Lat == o.Lat && oo.Lon == o.Lon && oo.Size == o.Size;
                if (samePlace && oldZones != null) zones.Paint = oldZones.Paint;
                var lootSettings = samePlace && old?.Loot != null ? old.Loot : new LootTiers.Settings();
                LootTiers.Save(Path.Combine(dir, LootTiers.DataFile), zones);
                if (baseMission != null && Directory.Exists(baseMission))
                {
                    log.AddRange(MissionWriter.Write(w, baseMission, missionDir, zones, lootSettings));
                    // the fix Repair map (Debug page) put in and checked: in again
                    if (CrashFinder.LoadFix(Path.Combine(dir, CrashFinder.FixFile)) is { } fix)
                        log.AddRange(CrashFinder.ApplyFix(missionDir, baseMission, fix).Select(x => "Repair map's fix: " + x));
                }
                else
                {
                    SafeFiles.DeleteFolder(missionDir);
                    w.Notes.Add($"No server mission was made: set your DayZ Server folder (it has the {MissionWriter.BaseMission} mission to start from), then make the map again.");
                }
                var stats = w.Stats.ToDictionary(k => k.Key, k => k.Value);
                var info = new MapInfo
                {
                    Options = o, Made = DateTime.Now, Seconds = Math.Round(sw.Elapsed.TotalSeconds),
                    Stats = stats, Notes = w.Notes.ToList(), Log = log, Textures = output.Textures.Count, Materials = output.Materials,
                    HeightZoom = hs.Zoom, Mission = Directory.Exists(missionDir) ? MissionWriter.MissionName(o.Name) : null,
                    Loot = lootSettings, Generated = made,
                };
                File.WriteAllText(Path.Combine(dir, MapFile), JsonSerializer.Serialize(info, MapJson));
                progress.Report(new Progress("done", 1, "Map made"));
                return OpenMap(o.Name);
            }, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException("Stopped. Nothing was lost: downloads are kept for next time.");
        }
        finally { EndJob(); }
    }

    private object OpenMap(string name)
    {
        var dir = MapDir(name);
        var info = ReadInfo(dir) ?? throw new FileNotFoundException($"There's no map called {name} yet.");
        var preview = Path.Combine(dir, "preview.png");
        return new
        {
            name,
            dir,
            info,
            preview = File.Exists(preview) ? "data:image/png;base64," + Convert.ToBase64String(File.ReadAllBytes(preview)) : null,
            status = MapStatus(name, dir),
        };
    }

    // ------------------------------------------------------------------ loot tiers
    private object LootData(string name)
    {
        var dir = MapDir(name);
        var info = ReadInfo(dir) ?? throw new FileNotFoundException($"There's no map called {name} yet.");
        var z = LootTiers.Load(Path.Combine(dir, LootTiers.DataFile))
                ?? throw new FileNotFoundException("This map was made with an older version, before loot tiers. Make it again (Make the map) to get them.");
        var s = info.Loot ?? new LootTiers.Settings();
        return new
        {
            n = LootTiers.N, size = z.Size,
            score = Convert.ToBase64String(z.Score), usage = Convert.ToBase64String(z.Usage), paint = Convert.ToBase64String(z.Paint),
            // metres from the coast and from the spawns ("" for maps made before v2.7: no distance boundaries for them)
            coast = LootTiers.DistBase64(z.Coast), spawn = LootTiers.DistBase64(z.Spawn),
            settings = s,
            mission = info.Mission,
            // where the loot buildings are (zone cells), to count them per tier
            buildings = info.Mission == null ? Array.Empty<int>() : LootTiers.BuildingCells(Path.Combine(dir, "mission", info.Mission, "mapgrouppos.xml"), z.Size),
            shares = LootTiers.Shares(z, LootTiers.Tiers(z, s)),
        };
    }

    /// <summary>Saves what was painted and the settings, and writes areaflags.map into the map's mission (and the server's copy of it).</summary>
    private async Task<object> SaveLoot(string name, JsonElement a)
    {
        var dir = MapDir(name);
        var info = ReadInfo(dir) ?? throw new FileNotFoundException($"There's no map called {name} yet.");
        var file = Path.Combine(dir, LootTiers.DataFile);
        var z = LootTiers.Load(file) ?? throw new FileNotFoundException("Make the map again first: it has no loot tiers yet.");
        byte[] paint;
        try { paint = Convert.FromBase64String(Str(a, "paint") ?? ""); }
        catch (FormatException) { throw new ArgumentException("The painted tiers didn't arrive whole. Try again."); }
        if (paint.Length != LootTiers.N * LootTiers.N || paint.Any(p => p > LootTiers.NoLoot)) throw new ArgumentException("The painted tiers didn't arrive whole. Try again.");
        var s = a.TryGetProperty("settings", out var se) && se.ValueKind == JsonValueKind.Object ? LootSettingsArg(se) : new LootTiers.Settings();
        if (s.Mode != LootTiers.ByShare && (z.Coast == null || z.Spawn == null))
            throw new InvalidOperationException("Tiers by distance need the map made again with this version (Make the map): it has no distances yet.");
        z.Paint = paint;
        var server = SteamLocator.IsServerDir(_settings.ServerDir) ? _settings.ServerDir : null;
        var log = await Task.Run(() =>
        {
            var l = new List<string>();
            LootTiers.Save(file, z);
            info.Loot = s;
            File.WriteAllText(Path.Combine(dir, MapFile), JsonSerializer.Serialize(info, MapJson));
            var mission = info.Mission;
            var missionDir = mission == null ? null : Path.Combine(dir, "mission", mission);
            if (missionDir == null || !Directory.Exists(missionDir))
            {
                l.Add("Saved the tiers. The map has no server mission yet (set your DayZ Server folder and make the map again), so there is no areaflags.map to write.");
                return l;
            }
            var template = server == null ? null : Path.Combine(server, "mpmissions", MissionWriter.BaseMission, LootTiers.FlagsFile);
            l.Add(MissionWriter.TierLine(LootTiers.WriteFlags(missionDir, z, s, template)));
            var onServer = server == null ? null : Path.Combine(server, "mpmissions", mission!);
            if (onServer != null && Directory.Exists(onServer))
            {
                File.Copy(Path.Combine(missionDir, LootTiers.FlagsFile), Path.Combine(onServer, LootTiers.FlagsFile), true);
                l.Add($"Updated {Path.Combine(onServer, LootTiers.FlagsFile)}. Restart the server on this map to use them.");
            }
            else l.Add("Pack and install the map to put them on your server.");
            return l;
        });
        return new { log, shares = LootTiers.Shares(z, LootTiers.Tiers(z, s)) };
    }

    // ------------------------------------------------------------------ measuring DayZ's buildings
    /// <summary>
    /// Starts the DayZ Server once for each DayZ map it has (Chernarus, Livonia, Sakhal, Nasdara...) with a small
    /// mission that measures every DayZ building, then looks over the whole map: how deep Bohemia sets each building
    /// into the ground, every kind of tree and bush, and the things placed around buildings. It stops the server after
    /// each map, then puts the maps together, so the map maker can use every map's buildings, plants and yards.
    /// </summary>
    private async Task<object> ScanBuildings()
    {
        var server = RequireServer();
        if (ServerProcesses(server).Count > 0) throw new InvalidOperationException("Stop your DayZ Server first: the scan starts it by itself for a while.");
        var worlds = BuildingScan.Worlds(server);
        if (worlds.Count == 0) worlds.Add("chernarusplus");
        var ct = StartJob("scan");
        var progress = MapProgress("scan");
        var results = new List<ScanResult>();
        var log = new List<string>();
        try
        {
            for (int k = 0; k < worlds.Count; k++)
            {
                var world = worlds[k];
                string title = BuildingScan.WorldTitle(world);
                string head = worlds.Count > 1 ? $"Map {k + 1} of {worlds.Count} ({title}): " : "";
                void Report(double f, string text) => progress.Report(new Progress("scan", (k + Math.Clamp(f, 0, 1)) / worlds.Count, head + text));
                try
                {
                    var text = await ScanWorld(server, world, title, Report, ct);
                    var r = BuildingScan.ParseAll(text);
                    if (r.Worlds.Count == 0) r.Worlds.Add(world);
                    if (r.Models.Count == 0) throw new InvalidDataException("the scan finished but measured no buildings");
                    results.Add(r);
                    log.Add($"{title}: measured {r.Models.Count} buildings, {r.Models.Count(m => m.Ground != null)} of them standing on the map, {r.Plants.Select(p => p.Model).Distinct().Count()} kinds of trees and plants, {r.Dressing.Count} things around buildings.");
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log.Add($"{title}: not scanned ({e.Message}). The other maps go on.");
                }
            }
            if (results.Count == 0) throw new InvalidOperationException("No map could be scanned. " + string.Join(" ", log));
            var all = BuildingScan.Merge(results);
            BuildingScan.Save(AppSettings.DefaultFolder, all);
            int usable = BuildingScan.Apply(all);
            progress.Report(new Progress("done", 1, "Scan done"));
            var sets = DayZModels.Buildings().GroupBy(m => DayZModels.SetOf(m.Path)).Select(g => $"{g.Count()} from {DayZModels.SetTitle(g.Key)}");
            log.Add($"{usable} buildings can stand in for real buildings ({string.Join(", ", sets)}). The rest are parts, ruins, odd sizes or not placed on any map scanned, so how deep they go into the ground isn't known.");
            log.Add($"{DayZModels.ScannedPlants().Count} kinds of trees, bushes and plants, and {DayZModels.DressingCount} things Bohemia placed around {DayZModels.DressedBuildings().Count} kinds of building.");
            log.Add($"Saved in {BuildingScan.SavedPath(AppSettings.DefaultFolder)}: you only need to scan again after a DayZ update adds buildings.");
            log.Add("Make your map again to use them.");
            return new { log, state = MapState() };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException("Stopped the scan.");
        }
        finally
        {
            EndJob();
        }
    }

    /// <summary>Runs the scan mission on one DayZ map and returns what it wrote.</summary>
    private async Task<string> ScanWorld(string server, string world, string title, Action<double, string> report, CancellationToken ct)
    {
        Process? proc = null;
        BuildingScan.Setup? setup = null;
        bool failed = false;
        try
        {
            setup = await Task.Run(() => BuildingScan.Prepare(server, world), ct); // copies the map's mission: off the window's thread
            var (args, output) = (setup.Args, setup.Output);
            var partial = Path.Combine(Path.GetDirectoryName(output)!, Path.ChangeExtension(BuildingScan.OutputFile, ".tmp"));
            report(0.02, $"Starting DayZ Server with the scan mission on {title}…");
            proc = Process.Start(new ProcessStartInfo(Path.Combine(server, "DayZServer_x64.exe"), args)
            {
                WorkingDirectory = server, UseShellExecute = true, WindowStyle = ProcessWindowStyle.Minimized,
            });
            var running = proc;
            return await Task.Run(async () =>
            {
                var sw = Stopwatch.StartNew();
                while (true)
                {
                    ct.ThrowIfCancellationRequested();
                    var done = ReadShared(output);
                    if (done != null && BuildingScan.Complete(done)) return done;
                    var part = ReadShared(partial);
                    if (part != null)
                    {
                        var lines = part.Split('\n');
                        int total = lines.Length > 0 && lines[0].StartsWith("DZMM_BUILDINGS", StringComparison.Ordinal) && int.TryParse(lines[0].Split(' ').Last().Trim(), out var t) ? t : 0;
                        int measured = lines.Count(l => l.StartsWith("Land_", StringComparison.OrdinalIgnoreCase) && l.Contains('|'));
                        // then a look over the whole map: how high Bohemia put each building above the ground, its plants and yards
                        var areas = lines.FirstOrDefault(l => l.StartsWith("AREAS ", StringComparison.Ordinal));
                        int allAreas = areas != null && int.TryParse(areas[6..].Trim(), out var aa) ? aa : 0;
                        var lastArea = lines.LastOrDefault(l => l.StartsWith("AREA ", StringComparison.Ordinal));
                        int doneAreas = lastArea != null && int.TryParse(lastArea[5..].Trim(), out var da) ? da : 0;
                        if (allAreas > 0)
                            report(0.6 + 0.38 * Math.Min(1, doneAreas / (double)allAreas),
                                $"Looking over {title}: how deep each building sits, its trees and what stands around buildings: {100 * doneAreas / allAreas}%");
                        else
                            report(total > 0 ? 0.3 + 0.3 * Math.Min(1, measured / (double)total) : 0.3,
                                total > 0 && measured > 0 ? $"Measuring DayZ's buildings: {measured} of {total}" : $"Measuring DayZ's buildings ({total} to do)…");
                    }
                    else report(0.05 + 0.25 * Math.Min(1, sw.Elapsed.TotalSeconds / 150), $"Waiting for DayZ Server to load {title} ({sw.Elapsed.TotalSeconds:F0} s)…");
                    if (running == null || running.HasExited)
                    {
                        await Task.Delay(1000, ct);
                        done = ReadShared(output);
                        if (done != null && BuildingScan.Complete(done)) return done;
                        throw new InvalidOperationException($"DayZ Server closed before the scan of {title} was done. Its logs are in {setup.Profile}.");
                    }
                    if (sw.Elapsed > TimeSpan.FromMinutes(40))
                        throw new TimeoutException($"The scan of {title} took more than 40 minutes, so it was stopped. The server's logs are in {setup.Profile}.");
                    await Task.Delay(1500, ct);
                }
            }, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            failed = true; // keeps the server's logs for finding out why
            throw;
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
                // only what this scan made goes (the server has only just stopped, so locked files get a few tries)
                if (setup != null) { if (failed) setup.Items.Keep(setup.Profile); setup.Items.Clean(); }
            });
        }
    }

    // ------------------------------------------------------------------ packing and installing
    /// <summary>
    /// Before a long pack: the map's @Name folder in the server and game folders must be the map's own (or not there yet).
    /// Installing refuses another mod's folder anyway, but only after the packing.
    /// </summary>
    private static void RequireOwnModFolders(string name, params string?[] targets)
    {
        foreach (var target in targets.OfType<string>())
        {
            var folder = Path.Combine(target, "@" + name);
            if (!ModFiles.ModFolderIsOurs(folder, name))
                throw new InvalidOperationException($"{folder} is another mod's folder (DayZ AIO didn't put it there), so nothing was changed. Make this map again under another name.");
        }
    }

    private async Task<object> PackMap(string name)
    {
        var dir = MapDir(name);
        if (ReadInfo(dir) == null) throw new FileNotFoundException($"Make the map {name} first.");
        var toolsDir = RequireTools();
        if (MapPacker.WorkDriveProblem() is string why) throw new InvalidOperationException(why);
        var server = SteamLocator.IsServerDir(_settings.ServerDir) ? _settings.ServerDir : null;
        var game = SteamLocator.IsGameDir(_settings.DayZDir) ? _settings.DayZDir : null;
        var keys = SigningKeys.Folder;
        // before the long part: never replace a mission (and its saved world) that isn't this map's
        if (server != null && ReadInfo(dir)?.Mission is string mission && !MissionWriter.MayReplace(server, mission, name))
            throw new InvalidOperationException(NotOurMission(server, mission));
        RequireOwnModFolders(name, server, game);
        var ct = StartJob(name);
        var progress = MapProgress("pack");
        try
        {
            var log = await Task.Run(() => PackSync(name, dir, toolsDir, server, game, keys, progress, ct), ct);
            progress.Report(new Progress("done", 1, "Packed"));
            return new { log, map = OpenMap(name) };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException("Stopped packing.");
        }
        finally { EndJob(); }
    }

    /// <summary>Converts, packs, signs and installs a map (on any thread). Returns what it did.</summary>
    private static List<string> PackSync(string name, string dir, string toolsDir, string? server, string? game, string keys, IProgress<Progress> progress, CancellationToken ct)
    {
        var info = ReadInfo(dir) ?? throw new FileNotFoundException($"Make the map {name} first.");
        var l = new List<string>();
        var tools = new DayZTools(toolsDir);
        var textures = TerrainWriter.TexturesIn(dir, name);
        int n = MapPacker.ConvertTextures(tools, dir, textures, progress, ct);
        l.Add($"Converted {n} textures to .paa with ImageToPAA.");
        l.AddRange(MapPacker.Pack(toolsDir, dir, name, progress, ct));
        progress.Report(new Progress("pack", 0.92, "Signing the map with your key (DSSignFile), so servers with signature checks accept it"));
        l.AddRange(tools.Sign(dir, name, keys));
        progress.Report(new Progress("pack", 0.95, "Copying the packed map (@" + name + ") into your DayZ Server and DayZ folders"));
        if (server != null)
        {
            l.AddRange(ModFiles.InstallToServer(dir, name, server, null));
            var mission = info.Mission;
            var missionSrc = mission == null ? null : Path.Combine(dir, "mission", mission);
            if (missionSrc != null && Directory.Exists(missionSrc))
            {
                var dest = Path.Combine(server, "mpmissions", mission!);
                if (!MissionWriter.MayReplace(server, mission!, name)) throw new InvalidOperationException(NotOurMission(server, mission!));
                // a new map: the old saved world doesn't fit it, but it's backed up first (the newest three are kept)
                if (MissionWriter.Backup(dest, Path.Combine(dir, "backups")) is string bak) l.Add($"Backed up the server's old copy of the mission (with its saved world) to {bak}.");
                SafeFiles.DeleteFolder(dest, $"{dest} is in use, so the map wasn't installed. Stop DayZ Server, then try again.");
                MissionWriter.Repair(missionSrc, Path.Combine(server, "mpmissions", MissionWriter.BaseMission)); // made by an older version: events with nothing on the map crash the server
                ModFiles.CopyDirectory(missionSrc, dest);
                MissionWriter.Mark(dest, name);
                l.Add($"Copied the mission to {dest}.");
                l.Add(WriteMapCfg(server, name, mission!));
            }
            else l.Add("The map has no server mission yet: set your DayZ Server folder, make the map again and pack it again.");
        }
        else l.Add("Set your DayZ Server folder to put the map on your server.");
        if (game != null) l.Add($"Copied @{name} to {ModFiles.InstallModFolder(dir, name, game)}");
        else l.Add("Set your DayZ game folder so the game gets the map too.");
        var updated = ReadInfo(dir) ?? info;
        updated.Packed = DateTime.Now;
        File.WriteAllText(Path.Combine(dir, MapFile), JsonSerializer.Serialize(updated, MapJson));
        return l;
    }

    /// <summary>The map's own copy of serverDZ.cfg: everything the same, but its mission. serverDZ.cfg isn't changed.</summary>
    private static string WriteMapCfg(string server, string name, string mission)
    {
        var src = Path.Combine(server, "serverDZ.cfg");
        if (!File.Exists(src)) throw new FileNotFoundException("serverDZ.cfg was not found in the server folder.", src);
        var text = File.ReadAllText(src);
        if (ConfigPatcher.GetCfgValue(text, "template") == null) throw new InvalidDataException("serverDZ.cfg has no template line (class Missions → class DayZ).");
        text = ConfigPatcher.SetCfgValue(text, "template", $"\"{mission}\"");
        var cfg = MapCfg(name);
        File.WriteAllText(Path.Combine(server, cfg), text);
        return $"Wrote {cfg} (your serverDZ.cfg with this map's mission). serverDZ.cfg itself is unchanged.";
    }

    private static string MapCfg(string name) => MissionWriter.ServerCfg(name);

    /// <summary>
    /// Writes the map's areaflags.map again from its saved tiers (loot.dat) when it isn't laid out like DayZ's own file
    /// (Chernarus's on the server): cells across, cell sizes and the header's last number. Older versions wrote a 0
    /// there, which made DayZ Server crash with "Integer division by zero". Returns whether it wrote it.
    /// </summary>
    private bool RewriteFlags(string server, string name, MapInfo info, string mission)
    {
        var template = Path.Combine(server, "mpmissions", MissionWriter.BaseMission, LootTiers.FlagsFile);
        var onServer = Path.Combine(server, "mpmissions", mission);
        var missionDir = Path.Combine(MapDir(name), "mission", mission);
        if (LootTiers.FormatOf(template) is not LootTiers.FlagFormat t || !Directory.Exists(missionDir)) return false;
        bool Fits(string dir) => LootTiers.FormatOf(Path.Combine(dir, LootTiers.FlagsFile)) is LootTiers.FlagFormat f
            && f.Width == t.Width && f.Height == t.Height && f.UsageBits >= t.UsageBits && f.ValueBits >= t.ValueBits && (f.Sixth == t.Sixth || f.Sixth == f.ValueBits && t.Sixth == t.ValueBits);
        if (Fits(missionDir) && (!Directory.Exists(onServer) || Fits(onServer))) return false;
        if (LootTiers.Load(Path.Combine(MapDir(name), LootTiers.DataFile)) is not LootTiers.Zones z) return false;
        LootTiers.WriteFlags(missionDir, z, info.Loot ?? new LootTiers.Settings(), template);
        if (Directory.Exists(onServer)) File.Copy(Path.Combine(missionDir, LootTiers.FlagsFile), Path.Combine(onServer, LootTiers.FlagsFile), true);
        return true;
    }

    private static string NotOurMission(string server, string mission) =>
        $"Your server already has a mission named {mission} ({Path.Combine(server, "mpmissions", mission)}) that DayZ AIO didn't make. " +
        "Packing would replace it and its saved world, so nothing was changed. Make this map again under another name.";

    // ------------------------------------------------------------------ state
    private object MapState()
    {
        var root = MapsDir();
        var maps = Directory.GetDirectories(root)
            .Select(d => (Dir: d, Info: ReadInfo(d)))
            .Where(x => x.Info?.Options != null)
            .OrderByDescending(x => x.Info!.Made)
            .Select(x => new
            {
                name = x.Info!.Options!.Name,
                title = x.Info.Options.Title,
                lat = x.Info.Options.Lat,
                lon = x.Info.Options.Lon,
                size = x.Info.Options.Size,
                mission = x.Info.Mission ?? MissionWriter.MissionName(x.Info.Options.Name),
                made = x.Info.Made,
                dir = x.Dir,
                status = MapStatus(x.Info.Options.Name, x.Dir),
            })
            .ToList();
        var scanFile = BuildingScan.SavedPath(AppSettings.DefaultFolder);
        var s = _settings;
        return new
        {
            busy = _mapJobName,
            sizes = MapLayout.Sizes,
            folder = root,
            maps,
            scan = new
            {
                buildings = DayZModels.MeasuredCount, old = DayZModels.OldScan,
                worlds = DayZModels.ScannedWorlds.Select(BuildingScan.WorldTitle).ToList(),
                serverWorlds = SteamLocator.IsServerDir(s.ServerDir) ? BuildingScan.Worlds(s.ServerDir!).Select(BuildingScan.WorldTitle).ToList() : new List<string>(),
                plants = DayZModels.ScannedPlants().Count, dressing = DayZModels.DressingCount,
                when = File.Exists(scanFile) ? File.GetLastWriteTime(scanFile) : (DateTime?)null },
            server = SteamLocator.IsServerDir(s.ServerDir),
            serverRunning = SteamLocator.IsServerDir(s.ServerDir) && ServerProcesses(s.ServerDir!).Count > 0,
            game = SteamLocator.IsGameDir(s.DayZDir),
            tools = SteamLocator.IsToolsDir(s.ToolsDir),
            workDrive = MapPacker.WorkDriveProblem(),
        };
    }

    private object MapStatus(string name, string dir)
    {
        var server = SteamLocator.IsServerDir(_settings.ServerDir) ? _settings.ServerDir : null;
        var game = SteamLocator.IsGameDir(_settings.DayZDir) ? _settings.DayZDir : null;
        var pbo = Path.Combine(dir, "@" + name, "addons", name + ".pbo");
        return new
        {
            packed = File.Exists(pbo),
            navmesh = File.Exists(Path.Combine(dir, "source", name, "navmesh", name.ToLowerInvariant() + ".nm"))
                      || File.Exists(Path.Combine(MapPacker.WorkDrive, name, "navmesh", name.ToLowerInvariant() + ".nm")),
            onServer = server != null && Directory.Exists(Path.Combine(server, "@" + name)) && File.Exists(Path.Combine(server, MapCfg(name))),
            onGame = game != null && Directory.Exists(Path.Combine(game, "@" + name)),
            cfg = MapCfg(name),
            edits3d = File.Exists(MapEditor.FileOf(dir, MapEditor.EditsFile)) || File.Exists(MapEditor.FileOf(dir, MapEditor.TerrainFile)),
        };
    }

    // ------------------------------------------------------------------ helpers
    private sealed class MapInfo
    {
        public RealMapOptions? Options { get; set; }
        public DateTime Made { get; set; }
        public DateTime? Packed { get; set; }
        public double Seconds { get; set; }
        public Dictionary<string, double> Stats { get; set; } = new();
        public List<string> Notes { get; set; } = new();
        public List<string> Log { get; set; } = new();
        public int Textures { get; set; }
        public int Materials { get; set; }
        public int HeightZoom { get; set; }
        public string? Mission { get; set; }
        /// <summary>How the loot tiers are worked out (what was painted is in loot.dat).</summary>
        public LootTiers.Settings? Loot { get; set; }
        /// <summary>When the navigation mesh was made by the app.</summary>
        public DateTime? Navmesh { get; set; }
        /// <summary>Which making of the map the 3D editor's copy of it (editor\generated.dat) belongs to.</summary>
        public string? Generated { get; set; }
        /// <summary>When changes from the 3D editor were last saved into the map's files.</summary>
        public DateTime? Edited { get; set; }
    }

    private static readonly JsonSerializerOptions MapJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    private static MapInfo? ReadInfo(string dir)
    {
        var f = Path.Combine(dir, MapFile);
        if (!File.Exists(f)) return null;
        try { return JsonSerializer.Deserialize<MapInfo>(File.ReadAllText(f), MapJson); }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
    }

    /// <summary>Maps live in the output folder under Maps (or the old "Real maps" while it couldn't be moved).</summary>
    private string MapsDir()
    {
        var dir = OutputFolders.MapsDir(_settings.EffectiveOutputDir);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private string MapDir(string name) => Path.Combine(MapsDir(), name);

    private static GeoClient NewGeo() => new(Path.Combine(AppSettings.DefaultFolder, "map downloads"));

    private static string MapNameArg(JsonElement a)
    {
        var name = Str(a, "name") ?? "";
        if (!TerrainWriter.ValidName(name)) throw new ArgumentException("The map name must start with a letter and use only letters, numbers and _ (32 at most).");
        if (MissionWriter.ReservedNames.Contains(name))
            throw new ArgumentException($"\"{name}\" is a name DayZ itself uses (one of its own maps, or a folder of the game). Pick another map name, like {name}Map.");
        return name;
    }

    private static double Num(JsonElement a, string name, double fallback) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : fallback;

    /// <summary>The loot tier settings from the page, checked: boundaries, modes and the tier zones the user drew.</summary>
    private static LootTiers.Settings LootSettingsArg(JsonElement se)
    {
        var regions = new List<LootTiers.Region>();
        if (se.TryGetProperty("regions", out var rs) && rs.ValueKind == JsonValueKind.Array)
            foreach (var r in rs.EnumerateArray().Take(LootTiers.MaxRegions))
            {
                if (r.ValueKind != JsonValueKind.Object) continue;
                var pts = r.TryGetProperty("points", out var pv) && pv.ValueKind == JsonValueKind.Array
                    ? pv.EnumerateArray().Take(LootTiers.MaxRegionPoints * 2).Select(x => x.ValueKind == JsonValueKind.Number && x.TryGetDouble(out var d) && double.IsFinite(d) ? d : double.NaN).ToList()
                    : new List<double>();
                if (pts.Any(double.IsNaN)) throw new ArgumentException("A tier zone didn't arrive whole. Try again.");
                regions.Add(new LootTiers.Region { Name = Str(r, "name") ?? "", Tier = Int(r, "tier", 4), On = BoolOr(r, "on", true), Points = pts });
            }
        return new LootTiers.Settings
        {
            Tier1 = Int(se, "tier1", 30), Tier2 = Int(se, "tier2", 35), MilitaryTier4 = BoolOr(se, "militaryTier4", true), Blend = BoolOr(se, "blend", true),
            Mode = Str(se, "mode") ?? LootTiers.ByShare, Dist1 = Int(se, "dist1", 1500), Dist2 = Int(se, "dist2", 4000), Dist4 = Int(se, "dist4", 0),
            Regions = regions,
        }.Clamped();
    }

    private static bool BoolOr(JsonElement a, string name, bool fallback) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : fallback;

    private static (double Lat, double Lon, int Size) PlaceArg(JsonElement a)
    {
        double lat = Num(a, "lat", double.NaN), lon = Num(a, "lon", double.NaN);
        if (double.IsNaN(lat) || double.IsNaN(lon) || Math.Abs(lat) > 82 || Math.Abs(lon) > 180)
            throw new ArgumentException("Pick a place on the globe first (between 82° north and 82° south).");
        int size = Int(a, "size", 5120);
        if (!MapLayout.Sizes.Contains(size)) throw new ArgumentException("Pick one of the map sizes.");
        return (lat, lon, size);
    }

    private static RealMapOptions MapOptions(JsonElement a)
    {
        var name = MapNameArg(a);
        var (lat, lon, size) = PlaceArg(a);
        var title = new string((Str(a, "title") ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (title.Length > 60) title = title[..60].Trim();
        return new RealMapOptions
        {
            Name = name, Title = title.Length > 0 ? title : name, Lat = lat, Lon = lon, Size = size,
            HighDetail = Bool(a, "highDetail"),
            HeightScale = Math.Clamp(Num(a, "heightScale", 1), 0.25, 3),
            Roads = BoolOr(a, "roads", true), Trails = BoolOr(a, "trails", true), Buildings = BoolOr(a, "buildings", true),
            Forests = BoolOr(a, "forests", true), Water = BoolOr(a, "water", true), Walls = BoolOr(a, "walls", true), Power = BoolOr(a, "power", true),
            FillTowns = BoolOr(a, "fillTowns", true), SatelliteTrees = BoolOr(a, "satTrees", true), StreetDetails = BoolOr(a, "details", true),
            Dressing = BoolOr(a, "dressing", true), TownGround = BoolOr(a, "townGround", true),
            SatelliteColours = BoolOr(a, "satColours", true), Wrecks = BoolOr(a, "wrecks", true), UseLivonia = BoolOr(a, "livonia", true), UseSakhal = BoolOr(a, "sakhal", true), UseNasdara = BoolOr(a, "nasdara", true),
            TreeDensity = Math.Clamp(Num(a, "trees", 1), 0, 2),
            Seed = Math.Clamp(Int(a, "seed", 1), 1, 999_999),
        };
    }

    private void LoadScan()
    {
        if (_scanLoaded) return;
        _scanLoaded = true;
        var saved = BuildingScan.LoadAll(AppSettings.DefaultFolder);
        if (saved.Models.Count > 0) BuildingScan.Apply(saved);
    }

    private CancellationToken StartJob(string what)
    {
        if (_mapJob != null) throw new InvalidOperationException($"The map maker is still busy ({_mapJobName}). Wait for it, or click Stop.");
        _mapJob = new CancellationTokenSource();
        _mapJobName = what;
        return _mapJob.Token;
    }

    private void EndJob()
    {
        _mapJob?.Dispose();
        _mapJob = null;
        _mapJobName = null;
    }

    /// <summary>Progress for the page: made on the window's thread, so reports from any thread arrive there. At most ~8 a second.</summary>
    private IProgress<Progress> MapProgress(string job)
    {
        // at most about 8 messages a second, but the newest one always gets through (a moment later), so the
        // text never stays on an old step while a long one runs
        var sw = Stopwatch.StartNew();
        long last = -1000;
        Progress? waiting = null;
        bool flushing = false;
        void Send(Progress p)
        {
            last = sw.ElapsedMilliseconds;
            _web.PostWebMessageAsJson(JsonSerializer.Serialize(new { @event = "realmap.progress", job, step = p.Step, fraction = Math.Round(Math.Clamp(p.Fraction, 0, 1), 4), text = p.Text }, Json));
        }
        async void FlushLater(int ms)
        {
            flushing = true;
            try { await Task.Delay(ms); } catch (ObjectDisposedException) { }
            flushing = false;
            if (waiting is { } p) { waiting = null; Send(p); }
        }
        return new Progress<Progress>(p =>
        {
            long since = sw.ElapsedMilliseconds - last;
            if (since >= 120 || p.Fraction >= 1) { waiting = null; Send(p); return; }
            waiting = p;
            if (!flushing) FlushLater((int)(120 - since));
        });
    }

    /// <summary>One stage's 0–1 progress as a part of the whole job.</summary>
    private static IProgress<Progress> Stage(IProgress<Progress> to, double from, double span) => new StageProgress(to, from, span);

    private sealed class StageProgress(IProgress<Progress> to, double from, double span) : IProgress<Progress>
    {
        public void Report(Progress p) => to.Report(p with { Fraction = from + span * Math.Clamp(p.Fraction, 0, 1) });
    }

    private static string? ReadShared(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(fs);
            return r.ReadToEnd();
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }
}
