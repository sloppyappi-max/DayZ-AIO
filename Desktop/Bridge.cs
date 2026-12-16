using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using DayZAIO.Core;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace DayZAIO.Desktop;

/// <summary>
/// Handles requests from the editor UI: { id, cmd, args } in, { id, ok, result | error } out.
/// Everything that touches the PC (dialogs, files, Steam folders, DayZ Tools, starting DayZ) lives here.
/// </summary>
internal sealed partial class Bridge
{
    private readonly MainWindow _win;
    private readonly CoreWebView2 _web;
    private readonly AppSettings _settings = AppSettings.Load();
    private string? _startupFile;

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private const string ProjectFilter = "DayZ AIO project (*.dzmod)|*.dzmod;*.dzmod.json|JSON files (*.json)|*.json";
    private const string ProgId = "DayZAIO.Project";
    private Process? _server;

    public Bridge(MainWindow win, CoreWebView2 web, string? startupFile)
    {
        _win = win;
        _web = web;
        _startupFile = startupFile;
        ServeEditorFiles();
        if (SteamLocator.Detect(_settings, SteamPath())) TrySaveSettings();
    }

    public void SendEvent(string name) => _web.PostWebMessageAsJson(JsonSerializer.Serialize(new { @event = name }, Json));

    public async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // only the app's own page may ask for anything (it is the only page the window loads, but check anyway)
        if (!MainWindow.IsAppPage(e.Source)) return;
        int id = 0;
        object? result = null;
        string? error = null;
        string cmdName = "?";
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            id = root.GetProperty("id").GetInt32();
            var cmd = root.GetProperty("cmd").GetString() ?? "";
            cmdName = cmd;
            var args = root.TryGetProperty("args", out var a) ? a.Clone() : default;
            result = await Handle(cmd, args);
        }
        catch (Exception ex)
        {
            error = ex.Message;
            // every failed action goes into errors.log, for the Debug page (with where it came from for unexpected ones)
            bool expected = ex is InvalidOperationException or ArgumentException or FileNotFoundException or DirectoryNotFoundException;
            Diagnostics.LogError(AppSettings.DefaultFolder, cmdName, ex.Message, expected ? null : $"{ex.GetType().Name} {ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}");
        }
        _web.PostWebMessageAsJson(JsonSerializer.Serialize(new { id, ok = error == null, result, error }, Json));
    }

    // ------------------------------------------------------------------ commands
    private async Task<object?> Handle(string cmd, JsonElement a)
    {
        switch (cmd)
        {
            case "app.startup":
            {
                object? open = null;
                string? openError = null;
                if (_startupFile != null)
                {
                    // a double-clicked file that can't be read mustn't stop the rest of the start (folders, Steam ID)
                    try { open = ReadProject(_startupFile); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                    { openError = $"Couldn't open {Path.GetFileName(_startupFile)}: {ex.Message}"; }
                    _startupFile = null;
                }
                // the output folder in order (Mods, Maps, Projects), with what older versions put elsewhere moved in
                var moved = await Task.Run(OrganizeOutput);
                var notes = MergeKeys().ToList();
                // the app's own leftovers (stopped jobs) and old backups of server files go by themselves
                var tidied = await Task.Run(AutoTidyFiles);
                if (tidied.Count > 0) notes.Add(new { text = "Tidied up: " + string.Join(" ", tidied) + " (Files on this PC shows everything the app keeps.)", kind = "ok" });
                if (moved.Count > 0)
                    notes.Add(new { text = $"Tidied your DayZ AIO folder ({_settings.EffectiveOutputDir}): builds are in Mods, maps in Maps, projects in Projects. {string.Join(" ", moved)}", kind = "ok" });
                return new { version = typeof(Bridge).Assembly.GetName().Version?.ToString(3), paths = PathsInfo(), open, openError, associated = IsAssociated(), steamId = SteamLocator.CurrentUserId(SteamPath()), keyNotes = notes };
            }
            case "app.state":
                _win.SetDocState(Str(a, "title") ?? "Untitled", a.TryGetProperty("dirty", out var d) && d.ValueKind == JsonValueKind.True, Str(a, "other") ?? "");
                return null;
            case "app.close":
                _win.CloseWithoutAsking();
                return null;
            case "app.associate":
                Associate();
                return new { associated = IsAssociated() };
            case "ui.ask":
                return MessageBox.Show(_win, Str(a, "text") ?? "", "DayZ AIO", MessageBoxButton.YesNo, MessageBoxImage.Question)
                       == MessageBoxResult.Yes;

            // ---- projects
            case "project.open":
            {
                var path = Str(a, "path");
                if (path == null)
                {
                    var dlg = new OpenFileDialog { Filter = ProjectFilter, Title = "Open a DayZ AIO project", InitialDirectory = ProjectsDir() };
                    if (dlg.ShowDialog(_win) != true) return null;
                    path = dlg.FileName;
                }
                if (!File.Exists(path)) throw new FileNotFoundException("That project file no longer exists.", path);
                return ReadProject(path);
            }
            case "project.save":
            {
                var path = Str(a, "path");
                var text = Str(a, "text") ?? throw new ArgumentException("Nothing to save.");
                if (path == null)
                {
                    var dlg = new SaveFileDialog
                    {
                        Filter = ProjectFilter, Title = "Save project", InitialDirectory = ProjectsDir(),
                        FileName = (Str(a, "name") ?? "MyMod") + ".dzmod", DefaultExt = ".dzmod", AddExtension = true,
                    };
                    if (dlg.ShowDialog(_win) != true) return null;
                    path = dlg.FileName;
                }
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var tmp = path + ".saving";
                    File.WriteAllText(tmp, text, new UTF8Encoding(false));
                    File.Move(tmp, path, overwrite: true);
                });
                _settings.AddRecent(path);
                TrySaveSettings();
                return new { path, name = Path.GetFileName(path) };
            }
            case "project.recent":
                return _settings.Recent.Select(p => new
                {
                    path = p, name = Path.GetFileName(p), folder = Path.GetDirectoryName(p), exists = File.Exists(p),
                    modified = File.Exists(p) ? File.GetLastWriteTime(p).ToString("d MMM yyyy, HH:mm") : null,
                }).ToList();
            case "project.forget":
                _settings.Recent.RemoveAll(p => string.Equals(p, Str(a, "path"), StringComparison.OrdinalIgnoreCase));
                TrySaveSettings();
                return null;

            // ---- building
            case "build.write":
            {
                var mod = Str(a, "mod") ?? "";
                var files = a.GetProperty("files").EnumerateArray().Select(f =>
                    (Path: f.GetProperty("path").GetString()!,
                     Data: f.TryGetProperty("b64", out var b) ? Convert.FromBase64String(b.GetString()!) : Encoding.UTF8.GetBytes(f.GetProperty("text").GetString() ?? ""))).ToList();
                var modsRoot = Path.GetDirectoryName(OutputFolders.ModDir(_settings.EffectiveOutputDir, mod))!;
                var dir = await Task.Run(() => ModFiles.WriteBuild(modsRoot, mod, files));
                return new { dir, files = files.Count, built = DateTime.Now.ToString("HH:mm:ss") };
            }
            case "build.chooseOutput":
            {
                var dlg = new OpenFolderDialog { Title = "Where should built mods go?", InitialDirectory = _settings.EffectiveOutputDir };
                if (dlg.ShowDialog(_win) != true) return null;
                _settings.OutputDir = dlg.FolderName;
                TrySaveSettings();
                OrganizeOutput();
                return PathsInfo();
            }
            case "build.exportZip":
            {
                var dlg = new SaveFileDialog { Filter = "Zip file (*.zip)|*.zip", FileName = Str(a, "name") ?? "mod.zip", Title = "Export mod as .zip" };
                if (dlg.ShowDialog(_win) != true) return null;
                var bytes = Convert.FromBase64String(Str(a, "b64")!);
                await File.WriteAllBytesAsync(dlg.FileName, bytes);
                return new { path = dlg.FileName };
            }

            // ---- folders and tools
            case "paths.get":
                return PathsInfo();
            case "paths.detect":
                if (!SteamLocator.IsGameDir(_settings.DayZDir)) _settings.DayZDir = null;
                if (!SteamLocator.IsServerDir(_settings.ServerDir)) _settings.ServerDir = null;
                if (!SteamLocator.IsToolsDir(_settings.ToolsDir)) _settings.ToolsDir = null;
                SteamLocator.Detect(_settings, SteamPath());
                TrySaveSettings();
                return PathsInfo();
            case "paths.choose":
            {
                var which = Str(a, "which");
                var (title, check, error) = which switch
                {
                    "dayz" => ("Pick your DayZ game folder (with DayZ_x64.exe)", (Func<string, bool>)SteamLocator.IsGameDir, "DayZ_x64.exe isn't in that folder."),
                    "server" => ("Pick your DayZ Server folder (with DayZServer_x64.exe)", SteamLocator.IsServerDir, "DayZServer_x64.exe isn't in that folder."),
                    "tools" => ("Pick your DayZ Tools folder (with a Bin folder)", SteamLocator.IsToolsDir, "That doesn't look like DayZ Tools (no Bin folder)."),
                    _ => throw new ArgumentException("Unknown folder."),
                };
                var dlg = new OpenFolderDialog { Title = title };
                if (dlg.ShowDialog(_win) != true) return null;
                if (!check(dlg.FolderName)) throw new InvalidOperationException(error);
                if (which == "dayz") _settings.DayZDir = dlg.FolderName;
                else if (which == "server") { _settings.ServerDir = dlg.FolderName; _settings.Mission = null; SteamLocator.Detect(_settings, null); }
                else _settings.ToolsDir = dlg.FolderName;
                TrySaveSettings();
                return PathsInfo();
            }
            case "paths.setMission":
                _settings.Mission = Str(a, "mission");
                TrySaveSettings();
                return PathsInfo();
            case "shell.open":
            {
                var p = Str(a, "path");
                if (p == null || !(Directory.Exists(p) || File.Exists(p))) throw new FileNotFoundException("That folder doesn't exist yet. Build the mod first.");
                Process.Start(new ProcessStartInfo("explorer.exe", File.Exists(p) ? $"/select,\"{p}\"" : $"\"{p}\"") { UseShellExecute = true });
                return null;
            }
            case "shell.url":
            {
                // web pages only (the Workshop and the DayZ wiki): never a program, a file or another app's link
                var u = Str(a, "url") ?? "";
                if (Uri.TryCreate(u, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps && !url.IsFile && url.IsDefaultPort)
                    Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
                return null;
            }

            case "tools.sign":
            {
                var mod = ModArg(a);
                var tools = new DayZTools(RequireTools());
                var keys = SigningKeys.Folder;
                var buildDir = BuildDir(mod);
                return await Task.Run(() => tools.Sign(buildDir, mod, keys));
            }
            case "tools.convert":
            {
                var tools = new DayZTools(RequireTools());
                var dlg = new OpenFileDialog
                {
                    Title = "Pick images to convert to .paa", Multiselect = true,
                    Filter = "Images (*.png;*.tga;*.jpg;*.jpeg;*.bmp)|*.png;*.tga;*.jpg;*.jpeg;*.bmp",
                };
                if (dlg.ShowDialog(_win) != true) return null;
                var work = Path.Combine(Path.GetTempPath(), "DayZAIO-paa-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var names = dlg.FileNames;
                    return await Task.Run(() => names.Select(f => new
                    {
                        name = Path.GetFileNameWithoutExtension(f) + ".paa",
                        b64 = Convert.ToBase64String(tools.ConvertToPaa(f, work)),
                    }).ToList());
                }
                finally
                {
                    SafeFiles.TryDeleteFolder(work);
                }
            }

            // ---- testing on this PC
            case "install.server":
            {
                var mod = ModArg(a);
                var server = RequireServer();
                var buildDir = BuildDir(mod);
                var mission = _settings.Mission;
                var test = Bool(a, "test");
                return await Task.Run(() => ModFiles.InstallToServer(buildDir, mod, server, mission, test));
            }
            case "install.game":
            {
                var mod = ModArg(a);
                var game = _settings.DayZDir;
                if (!SteamLocator.IsGameDir(game)) throw new InvalidOperationException("Set your DayZ game folder first.");
                var buildDir = BuildDir(mod);
                var test = Bool(a, "test");
                return await Task.Run(() =>
                {
                    var log = new List<string> { $"Copied @{mod} to {ModFiles.InstallModFolder(buildDir, mod, game!)}" };
                    if (test) log.Add(ModFiles.InstallTestMenu(buildDir, mod, game!));
                    return log;
                });
            }
            case "test.prepare":
                return Launcher.PrepareTestServer(RequireServer());
            // what was built and edited with the in-game Test menu (profiles\<mod>_Test\changes.json)
            case "test.changes":
            {
                var mod = ModArg(a);
                var server = _settings.ServerDir;
                if (!SteamLocator.IsServerDir(server)) return new { text = (string?)null, running = false, waiting = false, path = "" };
                return new
                {
                    text = GameChanges.Read(server!, mod),
                    running = ServerProcesses(server!).Count > 0,
                    // the server hasn't read the answer to the last import yet
                    waiting = File.Exists(GameChanges.ImportedPath(server!, mod)),
                    path = GameChanges.ChangesPath(server!, mod),
                };
            }
            // the changes are in the project now: tell the running server, or remove the file when it's stopped
            case "test.imported":
            {
                var mod = ModArg(a);
                var server = RequireServer();
                if (ServerProcesses(server).Count > 0)
                {
                    if (!a.TryGetProperty("done", out var done) || done.ValueKind != JsonValueKind.Object)
                        throw new ArgumentException("Missing what was imported.");
                    return new[] { GameChanges.WriteImported(server, mod, done.GetRawText()) };
                }
                return GameChanges.Clear(server, mod);
            }
            case "launch.server":
            {
                if (Bool(a, "vanilla"))
                {
                    // plain DayZ: no mods at all, to check the server itself works
                    var plain = RequireServer();
                    if (ServerProcesses(plain).Count > 0) throw new InvalidOperationException("Your DayZ Server is already running. Stop it first.");
                    StartServer(new ProcessStartInfo(Path.Combine(plain, "DayZServer_x64.exe"), Launcher.ServerArgs(Array.Empty<string>(), Array.Empty<string>()))
                    {
                        WorkingDirectory = plain, UseShellExecute = true,
                    }, plain);
                    return new[] { "Started DayZ Server with no mods. It takes a minute or two to load; its window shows when it's ready." };
                }
                var mod = ModArg(a);
                var server = RequireServer();
                if (!Directory.Exists(Path.Combine(server, "@" + mod))) throw new InvalidOperationException("Install the mod on the server first.");
                if (ServerProcesses(server).Count > 0) throw new InvalidOperationException("Your DayZ Server is already running. Stop it first, then start it again to load the new build.");
                string args;
                if (a.TryGetProperty("mods", out _))
                {
                    // a modded server: every mod in load order
                    var mods = Folders(a, "mods");
                    var serverMods = Folders(a, "serverMods");
                    var missing = mods.Concat(serverMods).Where(m => !Directory.Exists(Path.Combine(server, m))).ToList();
                    if (missing.Count > 0) throw new InvalidOperationException($"Not in your server folder yet: {string.Join(", ", missing)}. Use \"Set up my server\" on the Modded server page.");
                    args = Launcher.ServerArgs(mods, serverMods, Int(a, "port", Launcher.Port), Int(a, "cpu", 0));
                }
                else
                {
                    var test = Bool(a, "test");
                    if (test && !Directory.Exists(Path.Combine(server, "@" + Launcher.TestMod(mod)))) throw new InvalidOperationException("Install the mod on the server again: the Test menu isn't there yet.");
                    args = Launcher.ServerArgs(mod, Bool(a, "client"), test);
                }
                var repaired = RepairMapMissions(server);
                StartServer(new ProcessStartInfo(Path.Combine(server, "DayZServer_x64.exe"), args)
                {
                    WorkingDirectory = server, UseShellExecute = true,
                }, server);
                return repaired.Append("Started DayZ Server. It takes a minute or two to load; its window shows when it's ready.").ToArray();
            }
            case "workshop.list":
            {
                var libs = SteamLocator.Libraries(SteamPath());
                return await Task.Run(() => Workshop.Find(libs).Select(m => new { id = m.Id, name = m.Name, folder = m.FolderName, path = m.Path, keys = m.Keys }).ToList());
            }
            case "server.installMods":
            {
                var server = RequireServer();
                var mods = a.TryGetProperty("mods", out var ml) && ml.ValueKind == JsonValueKind.Array
                    ? ml.EnumerateArray().Select(m => (Name: Str(m, "name") ?? "", Id: Str(m, "id"))).ToList()
                    : new List<(string Name, string? Id)>();
                var bat = Str(a, "bat");
                var mission = Str(a, "mission");
                var libs = SteamLocator.Libraries(SteamPath());
                var log = await Task.Run(() =>
                {
                    var l = Workshop.InstallOnServer(libs, server, mods);
                    if (!string.IsNullOrWhiteSpace(bat)) l.Add(ModFiles.WriteServerFile(server, "start_server.bat", bat.Replace("\r\n", "\n").Replace("\n", "\r\n")));
                    if (!string.IsNullOrWhiteSpace(mission)) l.Add(Launcher.SetMission(server, mission));
                    l.AddRange(RepairMapMissions(server)); // start_server.bat starts it without the app
                    return l;
                });
                if (!string.IsNullOrWhiteSpace(mission) && Directory.Exists(Path.Combine(server, "mpmissions", mission)))
                {
                    _settings.Mission = mission;
                    TrySaveSettings();
                }
                return new { log, paths = PathsInfo() };
            }
            case "server.status":
            {
                var server = _settings.ServerDir;
                var list = SteamLocator.IsServerDir(server) ? ServerProcesses(server!) : new List<Process>();
                if (list.Count == 0) return new { running = false, loaded = false, stage = (string?)null };
                // loaded: the server's log since it started says the loot system has loaded, so players can join
                DateTime since;
                try { since = list.Min(p => p.StartTime); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { since = DateTime.Now.AddMinutes(-30); }
                var log = await Task.Run(() => Diagnostics.ReadServer(Logs.ServerProfileDir(server!)));
                bool fresh = log.When is DateTime w && w >= since.AddSeconds(-5);
                return new { running = true, loaded = fresh && log.Loaded, stage = fresh ? log.Stage : null };
            }
            case "server.stop":
            {
                var server = RequireServer();
                var running = ServerProcesses(server);
                if (running.Count == 0) return new[] { "The server isn't running." };
                _stoppingServer = true; // closed on purpose: not a crash
                await Task.Run(() =>
                {
                    foreach (var p in running)
                    {
                        try
                        {
                            p.CloseMainWindow();
                            if (!p.WaitForExit(5000)) { p.Kill(); p.WaitForExit(5000); }
                        }
                        catch (InvalidOperationException) { } // already gone
                    }
                });
                _server = null;
                return new[] { "Stopped DayZ Server." };
            }
            case "server.readCfg":
            {
                var server = RequireServer();
                var cfg = Path.Combine(server, "serverDZ.cfg");
                if (!File.Exists(cfg)) throw new FileNotFoundException("serverDZ.cfg was not found in the server folder.", cfg);
                var keys = a.TryGetProperty("keys", out var k) ? k.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : new List<string>();
                return new { file = cfg, values = ConfigPatcher.ReadCfgValues(await File.ReadAllTextAsync(cfg), keys) };
            }
            case "server.writeCfg":
            {
                var server = RequireServer();
                var cfg = Path.Combine(server, "serverDZ.cfg");
                if (!File.Exists(cfg)) throw new FileNotFoundException("serverDZ.cfg was not found in the server folder.", cfg);
                var pairs = a.GetProperty("values").EnumerateObject().Select(p => (Key: p.Name, Value: p.Value.GetString() ?? "")).ToList();
                foreach (var (key, value) in pairs)
                    if (!ConfigPatcher.IsSafeCfgPair(key, value)) throw new ArgumentException($"{key} has a value the server can't read: {value}");
                var text = await File.ReadAllTextAsync(cfg);
                var updated = pairs.Aggregate(text, (t, p) => ConfigPatcher.SetCfgValue(t, p.Key, p.Value));
                if (updated == text) return new[] { "serverDZ.cfg already has these settings." };
                var bak = ConfigPatcher.Backup(cfg);
                await File.WriteAllTextAsync(cfg, updated);
                return new[] { $"Saved {pairs.Count} settings to serverDZ.cfg (backup: {Path.GetFileName(bak)}).", "Restart the server for them to take effect." };
            }
            case "server.writeGlobals":
            {
                var server = RequireServer();
                if (string.IsNullOrWhiteSpace(_settings.Mission)) throw new InvalidOperationException("Pick your server's mission on the Test in DayZ page first.");
                var file = Path.Combine(server, "mpmissions", _settings.Mission, "db", "globals.xml");
                if (!File.Exists(file)) throw new FileNotFoundException($"{file} was not found.", file);
                var values = a.GetProperty("values").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "", StringComparer.OrdinalIgnoreCase);
                foreach (var (k, v) in values)
                    if (!ConfigPatcher.IsSafeGlobal(k, v)) throw new ArgumentException($"{k} needs a number, not \"{v}\".");
                // the same <var> lines the build writes to globals_changes.xml
                var vars = string.Concat(values.Select(v => $"<var name=\"{v.Key}\" type=\"0\" value=\"{v.Value}\"/>\n"));
                var mission = _settings.Mission;
                var log = await Task.Run(() => ModFiles.ApplyGlobals(server, mission, vars));
                if (log.Any(l => l.StartsWith("Saved"))) log.Add("Restart the server for them to take effect.");
                return log;
            }
            case "server.restoreBackups":
            {
                var server = RequireServer();
                var mission = _settings.Mission;
                return await Task.Run(() => ModFiles.RestoreServerBackups(server, mission));
            }
            case "loot.readTypes":
            {
                string? file = null;
                if (Bool(a, "pick"))
                {
                    var pickName = Str(a, "name") ?? "types.xml";
                    var dlg = new OpenFileDialog { Title = $"Pick a {pickName}", Filter = $"{pickName}|*.xml" };
                    if (dlg.ShowDialog(_win) != true) return null;
                    file = dlg.FileName;
                }
                else
                {
                    // types.xml (loot), events.xml (vehicles, crash sites, infected) or globals.xml (economy settings)
                    var name = Str(a, "name") ?? "types.xml";
                    if (name is not ("types.xml" or "events.xml" or "globals.xml")) throw new ArgumentException("Unknown mission file.");
                    var server = RequireServer();
                    if (string.IsNullOrWhiteSpace(_settings.Mission)) throw new InvalidOperationException("Pick your server's mission on the Test in DayZ page first.");
                    file = Path.Combine(server, "mpmissions", _settings.Mission, "db", name);
                    if (!File.Exists(file)) throw new FileNotFoundException($"{file} was not found.", file);
                }
                return new { file, text = await File.ReadAllTextAsync(file) };
            }
            case "tools.publisher":
            {
                var tools = new DayZTools(RequireTools());
                if (!File.Exists(tools.Publisher)) throw new FileNotFoundException("Publisher.exe was not found in DayZ Tools\\Bin\\Publisher.", tools.Publisher);
                var mod = ModArg(a);
                var folder = Path.Combine(OutputFolders.ModDir(_settings.EffectiveOutputDir, mod), "@" + mod);
                Process.Start(new ProcessStartInfo(tools.Publisher) { WorkingDirectory = Path.GetDirectoryName(tools.Publisher), UseShellExecute = true });
                return new[]
                {
                    "Opened the DayZ Tools Publisher.",
                    Directory.Exists(folder) ? $"Point it at the mod folder: {folder}" : "Build the mod first, then point the Publisher at its @ folder.",
                };
            }
            case "launch.game":
            {
                // BattlEye only loads when DayZ starts, so a DayZ that was kicked (or started without it) must be closed first
                if (GameRunning()) throw new InvalidOperationException("DayZ is still open. Close it completely first (Exit in its main menu): BattlEye only loads when DayZ starts, so joining again from the same DayZ gets the same kick. Then click Play again.");
                if (Bool(a, "vanilla"))
                {
                    var dir = _settings.DayZDir;
                    if (!SteamLocator.IsGameDir(dir)) throw new InvalidOperationException("Set your DayZ game folder first.");
                    return new[] { StartGame(dir!, Launcher.GameArgs(Array.Empty<string>()), Launcher.Port, "DayZ with no mods") };
                }
                var mod = ModArg(a);
                var client = Bool(a, "client");
                var testMenu = Bool(a, "test");
                var game = _settings.DayZDir;
                if (!SteamLocator.IsGameDir(game)) throw new InvalidOperationException("Set your DayZ game folder first.");
                if ((client || testMenu) && !Directory.Exists(Path.Combine(game!, "@" + mod))) throw new InvalidOperationException("Copy the mod to your DayZ game folder first.");
                if (testMenu && !Directory.Exists(Path.Combine(game!, "@" + Launcher.TestMod(mod)))) throw new InvalidOperationException("Copy the mod to your DayZ game folder again: the Test menu isn't there yet.");
                string args;
                var port = Launcher.Port;
                if (a.TryGetProperty("mods", out var list) && list.ValueKind == JsonValueKind.Array)
                {
                    // a modded server: Workshop mods load straight from Steam's download folder, others from the game folder
                    var libs = SteamLocator.Libraries(SteamPath());
                    var paths = new List<string>();
                    var missing = new List<string>();
                    foreach (var m in list.EnumerateArray())
                    {
                        var name = Str(m, "name") ?? "";
                        if (!Workshop.ValidFolderName(name)) throw new ArgumentException($"Bad mod folder name: {name}");
                        var ws = Workshop.FindById(libs, Str(m, "id") ?? "");
                        if (ws != null) paths.Add(ws);
                        else if (Directory.Exists(Path.Combine(game!, name))) paths.Add(name);
                        else missing.Add(name);
                    }
                    if (missing.Count > 0) throw new InvalidOperationException($"Your game doesn't have: {string.Join(", ", missing)}. Subscribe to them on the Steam Workshop (or copy them into your DayZ folder).");
                    port = Int(a, "port", Launcher.Port);
                    args = Launcher.GameArgs(paths, port);
                }
                else args = Launcher.GameArgs(mod, client, testMenu);
                return new[] { StartGame(game!, args, port, "DayZ") };
            }
            case "logs.read":
            {
                var mod = Str(a, "mod");
                var server = _settings.ServerDir;
                return await Task.Run(() => new
                {
                    client = ReadLog(Logs.ClientLogDir, mod),
                    server = SteamLocator.IsServerDir(server) ? ReadLog(Logs.ServerProfileDir(server!), mod) : null,
                });
            }
            case var ms when ms.StartsWith("modsettings.", StringComparison.Ordinal):
                return await HandleModSettings(cmd, a);
            case var map when map.StartsWith("realmap.", StringComparison.Ordinal):
                return await HandleRealMap(cmd, a);
            case var dbg when dbg.StartsWith("debug.", StringComparison.Ordinal):
                return await HandleDebug(cmd, a);
            case var f when f.StartsWith("files.", StringComparison.Ordinal):
                return await HandleFiles(cmd, a);
            case var h when h.StartsWith("health.", StringComparison.Ordinal) || h == "game.close":
                return await HandleHealth(cmd, a);
            default:
                throw new ArgumentException($"Unknown command: {cmd}");
        }
    }

    // ------------------------------------------------------------------ helpers
    private static bool GameRunning()
    {
        var list = Process.GetProcessesByName("DayZ_x64");
        foreach (var p in list) p.Dispose();
        return list.Length > 0;
    }

    /// <summary>DayZ Server processes started from this server folder.</summary>
    private static List<Process> ServerProcesses(string serverDir)
    {
        var exe = Path.GetFullPath(Path.Combine(serverDir, "DayZServer_x64.exe"));
        var list = new List<Process>();
        foreach (var p in Process.GetProcessesByName("DayZServer_x64"))
        {
            try
            {
                if (string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) list.Add(p);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        }
        return list;
    }

    private static string OpenCommand => $"\"{Environment.ProcessPath}\" \"%1\"";

    private static bool IsAssociated() =>
        Registry.GetValue($@"HKEY_CURRENT_USER\Software\Classes\{ProgId}\shell\open\command", "", null) as string == OpenCommand &&
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Classes\.dzmod", "", null) as string == ProgId;

    /// <summary>Makes .dzmod files open in this program (for the current Windows user only).</summary>
    private static void Associate()
    {
        // the file type as DayZ Mod Maker (before 2.8) registered it
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\DayZModMaker.Project", false);
        using (var ext = Registry.CurrentUser.CreateSubKey(@"Software\Classes\.dzmod")) ext.SetValue("", ProgId);
        using (var prog = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ProgId}"))
        {
            prog.SetValue("", "DayZ AIO project");
            using (var icon = prog.CreateSubKey("DefaultIcon")) icon.SetValue("", $"\"{Environment.ProcessPath}\",0");
            using (var cmd = prog.CreateSubKey(@"shell\open\command")) cmd.SetValue("", OpenCommand);
        }
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
    private static string? Str(JsonElement a, string name) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int Int(JsonElement a, string name, int fallback) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : fallback;

    /// <summary>A list of mod folder names (@Name) from the editor, checked so they can't point outside the server folder.</summary>
    private static List<string> Folders(JsonElement a, string name)
    {
        if (a.ValueKind != JsonValueKind.Object || !a.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.Array) return new();
        var list = v.EnumerateArray().Select(x => x.GetString() ?? "").ToList();
        foreach (var f in list) if (!Workshop.ValidFolderName(f)) throw new ArgumentException($"Bad mod folder name: {f}");
        return list;
    }

    private static bool Bool(JsonElement a, string name) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static string ModArg(JsonElement a)
    {
        var mod = Str(a, "mod") ?? "";
        if (!ModFiles.ValidModName(mod)) throw new ArgumentException("The mod name can only use letters, numbers and _.");
        return mod;
    }

    private string BuildDir(string mod)
    {
        var dir = OutputFolders.ModDir(_settings.EffectiveOutputDir, mod);
        if (!Directory.Exists(Path.Combine(dir, "@" + mod))) throw new InvalidOperationException("Build the mod first.");
        return dir;
    }

    private string RequireServer() => SteamLocator.IsServerDir(_settings.ServerDir)
        ? _settings.ServerDir!
        : throw new InvalidOperationException("Set your DayZ Server folder first (install \"DayZ Server\" from Steam → Library → Tools).");

    private string RequireTools() => SteamLocator.IsToolsDir(_settings.ToolsDir)
        ? _settings.ToolsDir!
        : throw new InvalidOperationException("This needs DayZ Tools (free on Steam → Library → Tools). Install it, then set its folder on the Test in DayZ page.");

    private string ProjectsDir()
    {
        var dir = OutputFolders.ProjectsDir(_settings.EffectiveOutputDir);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private object ReadProject(string path)
    {
        var text = File.ReadAllText(path);
        _settings.AddRecent(path);
        TrySaveSettings();
        return new { path, name = Path.GetFileName(path), text };
    }

    private static object? ReadLog(string dir, string? mod)
    {
        var f = Logs.Newest(dir);
        if (f == null) return null;
        var text = Logs.Tail(f.FullName);
        return new
        {
            file = f.FullName,
            modified = f.LastWriteTime.ToString("d MMM, HH:mm:ss"),
            problems = Logs.Problems(text, mod),
            hints = Logs.Hints(text),
            tail = text.Length > 30_000 ? text[^30_000..] : text,
        };
    }

    /// <summary>Copies signing keys that are only in the app's other keys folder (DayZ Mod Maker's) into the one in use; what the page should say.</summary>
    private object[] MergeKeys()
    {
        try
        {
            var keys = SigningKeys.Folder;
            var serverKeys = SteamLocator.IsServerDir(_settings.ServerDir) ? Path.Combine(_settings.ServerDir!, "keys") : null;
            var r = SigningKeys.Merge(keys, SigningKeys.OtherFolders(keys), serverKeys);
            var notes = new List<object>();
            if (r.Copied.Count > 0)
                notes.Add(new { text = $"Copied your signing key(s) for {string.Join(", ", r.Copied)} into {keys} from the app's other keys folder (DayZ Mod Maker's, left as it was), so servers that have their .bikey keep accepting those mods.", kind = "ok" });
            notes.AddRange(r.Warnings.Select(w => (object)new { text = w, kind = "w" }));
            return notes.ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new object[] { new { text = "Couldn't check the signing keys in the app's other keys folder (DayZ Mod Maker's): " + ex.Message, kind = "w" } };
        }
    }

    /// <summary>
    /// Repairs every map mission DayZ AIO made on the server (made by an older version, they crash DayZ Server with
    /// "Integer division by zero"). Returns a line for each one changed. Never stops the server from starting.
    /// </summary>
    private static List<string> RepairMapMissions(string server)
    {
        var notes = new List<string>();
        try
        {
            var root = Path.Combine(server, "mpmissions");
            if (!Directory.Exists(root)) return notes;
            var vanilla = Path.Combine(root, DayZAIO.Core.RealMap.MissionWriter.BaseMission);
            foreach (var dir in Directory.GetDirectories(root))
            {
                if (!File.Exists(Path.Combine(dir, DayZAIO.Core.RealMap.MapPacker.Marker))) continue;
                try
                {
                    var fixedOnes = DayZAIO.Core.RealMap.MissionWriter.Repair(dir, vanilla);
                    if (fixedOnes.Count > 0)
                        notes.Add($"Repaired {Path.GetFileName(dir)} so DayZ Server doesn't crash with \"Integer division by zero\": switched off or fixed {string.Join(", ", fixedOnes)}.");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return notes;
    }

    /// <summary>Lays out the output folder (Mods, Maps, Projects, Read me.txt), moving what older versions put elsewhere.</summary>
    private List<string> OrganizeOutput()
    {
        try { return OutputFolders.Organize(_settings.EffectiveOutputDir, AppSettings.DefaultFolder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new List<string>(); }
    }

    private object PathsInfo()
    {
        var s = _settings;
        var missions = SteamLocator.IsServerDir(s.ServerDir) ? SteamLocator.Missions(s.ServerDir!) : new List<string>();
        return new
        {
            dayz = new { path = s.DayZDir, ok = SteamLocator.IsGameDir(s.DayZDir) },
            server = new { path = s.ServerDir, ok = SteamLocator.IsServerDir(s.ServerDir) },
            tools = new { path = s.ToolsDir, ok = SteamLocator.IsToolsDir(s.ToolsDir) },
            output = s.EffectiveOutputDir,
            mission = s.Mission,
            missions,
            // each mission's map size in metres, from its areaflags.map, so the map size fills itself in
            missionSizes = SteamLocator.IsServerDir(s.ServerDir)
                ? missions.Select(m => (m, size: DayZAIO.Core.RealMap.LootTiers.WorldSizeOf(Path.Combine(s.ServerDir!, "mpmissions", m, "areaflags.map"))))
                    .Where(x => x.size != null).ToDictionary(x => x.m, x => x.size!.Value, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase),
            keys = SigningKeys.Folder,
        };
    }

    /// <summary>
    /// Starts DayZ with BattlEye, the way the DayZ Launcher does: DayZ_BE.exe 0 1 1 -exe DayZ_x64.exe and the game
    /// arguments. A DayZ server always runs BattlEye and kicks a game started without it ("Game restart required").
    /// Without DayZ_BE.exe it goes through Steam's Play, and as a last resort starts DayZ_x64.exe (no BattlEye).
    /// </summary>
    private static string StartGame(string game, string args, int port, string what)
    {
        var be = Path.Combine(game, Launcher.BattlEyeStarter);
        if (File.Exists(be))
        {
            try
            {
                Process.Start(new ProcessStartInfo(be, Launcher.BattlEyeGameArgs(args)) { WorkingDirectory = game, UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223)
            {
                throw new InvalidOperationException("Windows asked whether BattlEye may start, and the answer was No. Click Play again and choose Yes: the server only lets DayZ in with BattlEye.");
            }
            return $"Started {what} with BattlEye, the same way the DayZ Launcher does (DayZ_BE.exe). It joins your local server on port {port}. " +
                   "A small BattlEye window may show first; if Windows asks whether BattlEye may make changes, click Yes.";
        }
        var root = SteamPath();
        var steam = root == null ? null : Path.Combine(root, "steam.exe");
        var steamGame = SteamLocator.FindApp(SteamLocator.Libraries(root), SteamLocator.GameFolder, "DayZ_x64.exe");
        bool sameFolder = steamGame != null && string.Equals(Path.GetFullPath(steamGame).TrimEnd('\\'), Path.GetFullPath(game).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        if (steam != null && File.Exists(steam) && sameFolder)
        {
            Process.Start(new ProcessStartInfo(steam, Launcher.SteamGameArgs(args)) { UseShellExecute = true });
            return $"Your DayZ folder has no {Launcher.BattlEyeStarter}, so DayZ was started through Steam instead. It joins your local server on port {port}. " +
                   "If BattlEye kicks you, check the DayZ files in Steam (DayZ > Properties > Installed Files > Verify).";
        }
        Process.Start(new ProcessStartInfo(Path.Combine(game, "DayZ_x64.exe"), args) { WorkingDirectory = game, UseShellExecute = true });
        return $"Started {what} without BattlEye: your DayZ folder has no {Launcher.BattlEyeStarter}. The server will kick it (\"Game restart required\"). " +
               "Check the DayZ files in Steam (DayZ > Properties > Installed Files > Verify), then click Play again.";
    }

    private static string? SteamPath()
    {
        var p = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        return p?.Replace('/', '\\');
    }

    private void TrySaveSettings()
    {
        try { _settings.Save(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
