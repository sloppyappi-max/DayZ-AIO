using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using DayZAIO.Core;
using DayZAIO.Core.RealMap;

namespace DayZAIO.Desktop;

/// <summary>
/// realmap.navmesh: makes a map's navigation mesh by itself. Starts DayZDiag as a server on the map with an empty
/// mission and its navmesh data server, waits until that server is open, opens NavMeshGenerator from DayZ Tools and
/// clicks "Connect Data Server" (and OK), "Generate" and "Save NavMesh" in it with Windows UI Automation, waits for the
/// .nm file, puts it in the map and packs the map again.
/// When a click can't be done, the progress line says which menu to click; the job carries on when the file is saved.
/// </summary>
internal sealed partial class Bridge
{
    private async Task<object> MakeNavmesh(string name)
    {
        var dir = MapDir(name);
        var info = ReadInfo(dir) ?? throw new FileNotFoundException($"Make the map {name} first.");
        var game = _settings.DayZDir;
        if (!SteamLocator.IsGameDir(game)) throw new InvalidOperationException("Set your DayZ game folder first: the navmesh is made with DayZ's own diag build.");
        if (!Directory.Exists(Path.Combine(game!, "@" + name))) throw new InvalidOperationException("Pack and install the map first: DayZ has to load it to make the navmesh.");
        var diag = NavMesh.FindDiag(game) ?? throw new FileNotFoundException(
            $"{NavMesh.DiagExe} isn't in your DayZ folder. In Steam, right-click DayZ → Properties → Installed Files → Verify integrity, then try again.");
        var toolsDir = RequireTools();
        var generator = NavMesh.FindGenerator(toolsDir) ?? throw new FileNotFoundException(
            "NavMeshGenerator wasn't found in DayZ Tools (Bin\\NavMeshGenerator). Update DayZ Tools in Steam, then try again.");
        if (MapPacker.WorkDriveProblem() is string why) throw new InvalidOperationException(why);
        // the map is packed and installed again at the end: never over a mission (and saved world) that isn't this map's
        var server = SteamLocator.IsServerDir(_settings.ServerDir) ? _settings.ServerDir : null;
        if (server != null && info.Mission is string mission && !MissionWriter.MayReplace(server, mission, name))
            throw new InvalidOperationException(NotOurMission(server, mission));
        RequireOwnModFolders(name, server, game);
        if (Process.GetProcessesByName("DayZDiag_x64").Length > 0) throw new InvalidOperationException("DayZDiag is already running. Close it first.");
        if (Process.GetProcessesByName(Path.GetFileNameWithoutExtension(generator)).Length > 0) throw new InvalidOperationException("NavMeshGenerator is already open. Close it first.");
        if (NavMesh.DataServerUp()) throw new InvalidOperationException(
            $"Something on this PC already uses port {NavMesh.DataServerPort}, the navmesh data server's port (a DayZ server started with -startNavmeshDataServer?). Close it first.");
        var ownMission = info.Mission is string m && Directory.Exists(Path.Combine(dir, "mission", m)) ? Path.Combine(dir, "mission", m) : null;

        var target = NavMesh.OnWorkDrive(name);
        // the app types this path into NavMeshGenerator's Save dialog; if the dialog went elsewhere, these are the folders
        // it usually opens (only a file with the map's navmesh name counts there; P: itself only at its top)
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var folders = new (string, int)[]
        {
            (Path.Combine(MapPacker.WorkDrive, name), 3), (Path.GetDirectoryName(generator)!, 2), (docs, 1),
            (Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), 0),
            (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"), 0), (MapPacker.WorkDrive, 0),
        };
        var keys = SigningKeys.Folder;
        var ct = StartJob(name);
        var progress = MapProgress("navmesh");
        Process? diagProc = null, genProc = null;
        NavMesh.Setup? setup = null;
        bool failed = false;
        try
        {
            return await Task.Run(async () =>
            {
                var log = new List<string>();
                var since = DateTime.UtcNow.AddSeconds(-2); // file times compared in UTC: no clock change in between matters
                void Say(double f, string text) => progress.Report(new Progress("navmesh", f, text));

                Say(0.02, "Writing an empty mission for the navmesh…");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                setup = NavMesh.Prepare(game!, name, ownMission);
                Say(0.04, "Starting DayZ's diag server on your map…");
                diagProc = Process.Start(new ProcessStartInfo(diag, setup.Args)
                {
                    WorkingDirectory = game!, UseShellExecute = true, WindowStyle = ProcessWindowStyle.Minimized,
                }) ?? throw new InvalidOperationException("DayZDiag didn't start.");
                await WaitForDataServer(setup.Profile, diagProc, (f, t) => Say(0.04 + 0.14 * f, t), ct);
                log.Add($"DayZDiag loaded the map and opened the navmesh data server (port {NavMesh.DataServerPort}).");

                Say(0.19, "Opening NavMeshGenerator…");
                genProc = Process.Start(new ProcessStartInfo(generator) { WorkingDirectory = Path.GetDirectoryName(generator)!, UseShellExecute = true })
                          ?? throw new InvalidOperationException("NavMeshGenerator didn't start.");
                var driver = new GeneratorDriver(genProc);
                string manual = $"In NavMeshGenerator click Generation → Connect Data Server and press OK (the address is 127.0.0.1), then Generation → Generate, and when it's done File → Save NavMesh as {target}. The app carries on by itself when the file is saved.";
                bool auto = await driver.WaitForWindow(TimeSpan.FromSeconds(60), ct);
                if (auto)
                {
                    Say(0.21, "Clicking Generation → Connect Data Server…");
                    auto = await driver.Connect(ct);
                    if (auto) { log.Add("NavMeshGenerator: connected to the map's data server."); await Task.Delay(5000, ct); }
                    else log.Add("NavMeshGenerator didn't connect to the data server by itself.");
                }
                if (auto)
                {
                    Say(0.23, "Clicking Generation → Generate…");
                    auto = await driver.Click(new[] { "Generation", "Generate" }, ct);
                }
                if (auto)
                {
                    // done when its progress bar (or "Generated Tiles: n/n") is full; when those can't be read, when it
                    // has been quiet for a while
                    var sw = Stopwatch.StartNew();
                    bool read = await driver.WaitUntilGenerated(TimeSpan.FromHours(8),
                        done => Say(0.24 + 0.3 * (done ?? Math.Min(1, sw.Elapsed.TotalMinutes / 30)),
                            $"NavMeshGenerator is generating{(done is double d ? $": {d:P0}" : "")} ({sw.Elapsed:h\\:mm\\:ss}). Big maps take a long time; leave both windows open."), ct);
                    if (!read)
                        await driver.WaitUntilQuiet(TimeSpan.FromSeconds(25), TimeSpan.FromMinutes(120),
                            busyFor => Say(0.24 + 0.3 * Math.Min(1, sw.Elapsed.TotalMinutes / 30), $"NavMeshGenerator is generating ({sw.Elapsed:h\\:mm\\:ss}). Big maps take a long time; leave both windows open."), ct);
                    Say(0.55, "Saving the navmesh…");
                    auto = await driver.SaveAs(new[] { "File", "Save NavMesh" }, target, ct);
                    if (auto) log.Add($"NavMeshGenerator: generated and saved {target}.");
                }
                if (!auto) Say(0.3, "Couldn't click in NavMeshGenerator by itself. " + manual);

                // wait for the file (saved by the app's clicks or by hand)
                string? saved = null;
                var wait = Stopwatch.StartNew();
                while (saved == null)
                {
                    ct.ThrowIfCancellationRequested();
                    saved = NavMesh.FindSaved(target, folders, since);
                    if (saved != null)
                    {
                        // still being written?
                        long a = new FileInfo(saved).Length; await Task.Delay(3000, ct);
                        if (new FileInfo(saved).Length != a) { saved = null; continue; }
                        break;
                    }
                    if (genProc.HasExited) throw new InvalidOperationException("NavMeshGenerator was closed before a navmesh was saved.");
                    if (wait.Elapsed > TimeSpan.FromHours(3)) throw new TimeoutException("No navmesh was saved in 3 hours, so the app stopped waiting.");
                    if (!auto) Say(0.3, manual);
                    else if (wait.Elapsed > TimeSpan.FromSeconds(60)) Say(0.56, "The navmesh hasn't been saved yet. If NavMeshGenerator is done, click File → Save NavMesh and save it as " + target + ".");
                    await Task.Delay(2000, ct);
                }

                Say(0.58, "Putting the navmesh in the map…");
                log.AddRange(NavMesh.Install(saved, dir, name));
                var updated = ReadInfo(dir) ?? info;
                updated.Navmesh = DateTime.Now;
                File.WriteAllText(Path.Combine(dir, MapFile), System.Text.Json.JsonSerializer.Serialize(updated, MapJson));
                StopQuietly(genProc); genProc = null;
                StopQuietly(diagProc); diagProc = null;

                Say(0.6, "Packing the map again with the navmesh…");
                log.AddRange(PackSync(name, dir, toolsDir, server, game, keys, Stage(progress, 0.6, 0.4), ct));
                progress.Report(new Progress("done", 1, "Navmesh made"));
                return (object)new { log, map = OpenMap(name) };
            }, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException("Stopped making the navigation mesh.");
        }
        catch (Exception)
        {
            failed = true; // keeps the diag server's logs for finding out why
            throw;
        }
        finally
        {
            await Task.Run(() =>
            {
                StopQuietly(genProc);
                StopQuietly(diagProc);
                // only what this run made goes; the diag server's logs stay when something went wrong
                if (setup != null) { if (failed) setup.Items.Keep(setup.Profile); setup.Items.Clean(); }
            });
            EndJob();
        }
    }

    /// <summary>
    /// Waits until DayZDiag has loaded the map and opened its navmesh data server (the port is listening). Big maps
    /// take a while; it gives up after 20 minutes, or at once when DayZDiag closes.
    /// </summary>
    private static async Task WaitForDataServer(string profile, Process proc, Action<double, string> say, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (!NavMesh.DataServerUp())
        {
            ct.ThrowIfCancellationRequested();
            proc.Refresh();
            if (proc.HasExited) throw new InvalidOperationException($"DayZDiag closed while loading the map, before its navmesh data server opened. Its logs are in {profile}.");
            if (sw.Elapsed > TimeSpan.FromMinutes(20)) throw new TimeoutException(
                $"DayZDiag didn't open its navmesh data server (port {NavMesh.DataServerPort}) in 20 minutes. Its logs are in {profile}.");
            double secs = sw.Elapsed.TotalSeconds;
            say(Math.Min(0.95, secs / 180), $"DayZ's diag server is loading your map ({secs:F0} s). NavMeshGenerator opens when the map is ready…");
            await Task.Delay(1500, ct);
        }
        await Task.Delay(3000, ct); // the port opens as the server finishes starting
    }

    private static void StopQuietly(Process? p)
    {
        if (p == null) return;
        try
        {
            if (!p.HasExited)
            {
                p.CloseMainWindow();
                if (!p.WaitForExit(6000)) { p.Kill(true); p.WaitForExit(6000); }
            }
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
        finally { p.Dispose(); }
    }

    /// <summary>Clicks menus and fills the save dialog of a program through Windows UI Automation.</summary>
    private sealed class GeneratorDriver(Process proc)
    {
        private AutomationElement? _main;

        public async Task<bool> WaitForWindow(TimeSpan timeout, CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed < timeout)
            {
                ct.ThrowIfCancellationRequested();
                proc.Refresh();
                if (proc.HasExited) return false;
                if (proc.MainWindowHandle != IntPtr.Zero)
                {
                    try { _main = AutomationElement.FromHandle(proc.MainWindowHandle); await Task.Delay(2500, ct); return true; }
                    catch (ElementNotAvailableException) { }
                }
                await Task.Delay(500, ct);
            }
            return false;
        }

        private static string Norm(string s) => s.Replace("&", "").Replace("...", "").Replace("…", "").Split('\t')[0].Trim().ToLowerInvariant();

        /// <summary>All the program's top-level windows (menus open as windows of their own).</summary>
        private List<AutomationElement> Windows()
        {
            var cond = new PropertyCondition(AutomationElement.ProcessIdProperty, proc.Id);
            var l = AutomationElement.RootElement.FindAll(TreeScope.Children, cond).Cast<AutomationElement>().ToList();
            if (_main != null && !l.Contains(_main)) l.Insert(0, _main);
            return l;
        }

        private AutomationElement? FindMenuItem(string name)
        {
            var want = Norm(name);
            var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.MenuItem);
            AutomationElement? starts = null;
            foreach (var w in Windows())
            {
                AutomationElementCollection items;
                try { items = w.FindAll(TreeScope.Descendants, cond); }
                catch (ElementNotAvailableException) { continue; }
                foreach (AutomationElement it in items)
                {
                    string n;
                    try { n = Norm(it.Current.Name ?? ""); } catch (ElementNotAvailableException) { continue; }
                    if (n == want) return it;
                    if (starts == null && n.StartsWith(want, StringComparison.Ordinal)) starts = it;
                }
            }
            return starts;
        }

        /// <summary>
        /// Clicks an element. A menu item that opens a modal box (Connect to Data Server, Save) can keep the click
        /// waiting until the box closes, so after 3 seconds the click counts as done.
        /// </summary>
        private static bool Press(AutomationElement e)
        {
            var click = Task.Run(() => PressNow(e));
            return !click.Wait(TimeSpan.FromSeconds(3)) || click.Result;
        }

        private static bool PressNow(AutomationElement e)
        {
            try
            {
                if (e.TryGetCurrentPattern(InvokePattern.Pattern, out var inv)) { ((InvokePattern)inv).Invoke(); return true; }
                if (e.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out var ex)) { ((ExpandCollapsePattern)ex).Expand(); return true; }
                if (e.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var sel)) { ((SelectionItemPattern)sel).Select(); return true; }
            }
            catch (InvalidOperationException) { }
            catch (ElementNotAvailableException) { }
            return false;
        }

        /// <summary>Opens each menu in turn and clicks the last item, e.g. Generation → Generate.</summary>
        public async Task<bool> Click(string[] path, CancellationToken ct)
        {
            foreach (var step in path)
            {
                AutomationElement? item = null;
                for (int k = 0; k < 20 && item == null; k++)
                {
                    ct.ThrowIfCancellationRequested();
                    item = FindMenuItem(step);
                    if (item == null) await Task.Delay(300, ct);
                }
                if (item == null || !Press(item)) return false;
                await Task.Delay(700, ct);
            }
            return true;
        }

        /// <summary>
        /// Generation → Connect Data Server, OK in the box that asks for the address (127.0.0.1 if it's empty), then
        /// waits until the generator really is connected to the data server. Tries three times.
        /// </summary>
        public async Task<bool> Connect(CancellationToken ct)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (attempt > 0) await Task.Delay(5000, ct);
                if (!await Click(new[] { "Generation", "Connect Data Server" }, ct)) return false;
                if (!await PressOk(ct)) return false;
                var sw = Stopwatch.StartNew();
                while (sw.Elapsed < TimeSpan.FromSeconds(30))
                {
                    ct.ThrowIfCancellationRequested();
                    proc.Refresh();
                    if (proc.HasExited) return false;
                    if (NavMesh.DataServerInUse()) return true;
                    await Task.Delay(1000, ct);
                }
            }
            return false;
        }

        /// <summary>Presses OK in the "Connect to Data Server" box, putting 127.0.0.1 in its address box when that's empty.</summary>
        private async Task<bool> PressOk(CancellationToken ct)
        {
            var button = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
            for (int k = 0; k < 30; k++)
            {
                ct.ThrowIfCancellationRequested();
                foreach (var w in Windows().Concat(Boxes()))
                {
                    try
                    {
                        if (!Norm(w.Current.Name ?? "").Contains("data server")) continue;
                        var ok = w.FindAll(TreeScope.Descendants, button).Cast<AutomationElement>()
                                  .FirstOrDefault(b => Norm(b.Current.Name ?? "") == "ok");
                        if (ok == null) continue;
                        var address = w.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit));
                        if (address != null && address.TryGetCurrentPattern(ValuePattern.Pattern, out var vp)
                            && string.IsNullOrWhiteSpace(((ValuePattern)vp).Current.Value) && !((ValuePattern)vp).Current.IsReadOnly)
                            ((ValuePattern)vp).SetValue("127.0.0.1");
                        return Press(ok);
                    }
                    catch (ElementNotAvailableException) { }
                    catch (InvalidOperationException) { }
                }
                await Task.Delay(300, ct);
            }
            return false;
        }

        /// <summary>Boxes the program opened inside its own window (some open their dialogs as child windows).</summary>
        private IEnumerable<AutomationElement> Boxes()
        {
            if (_main == null) return Array.Empty<AutomationElement>();
            try { return _main.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window)).Cast<AutomationElement>().ToList(); }
            catch (ElementNotAvailableException) { return Array.Empty<AutomationElement>(); }
        }

        /// <summary>
        /// Waits until generating is done: the progress bar is full, or "Generated Tiles: n/n" with n above 0, after
        /// it was seen working. False when neither could be read in the first two minutes (then the caller waits for
        /// the program to go quiet instead).
        /// </summary>
        public async Task<bool> WaitUntilGenerated(TimeSpan max, Action<double?> tick, CancellationToken ct)
        {
            var sw = Stopwatch.StartNew();
            bool seen = false, working = false;
            int full = 0;
            double? last = null;
            var still = Stopwatch.StartNew(); // since the progress last changed or the generator last worked
            proc.Refresh();
            var cpu = proc.TotalProcessorTime;
            while (sw.Elapsed < max)
            {
                await Task.Delay(2000, ct);
                proc.Refresh();
                if (proc.HasExited) return true; // the wait for the saved file says what happened
                var nowCpu = proc.TotalProcessorTime;
                bool busy = (nowCpu - cpu).TotalMilliseconds > 2000 * 0.04;
                cpu = nowCpu;
                var (bar, tiles) = ReadProgress();
                if (bar != null || tiles != null) seen = true;
                else if (!seen && sw.Elapsed > TimeSpan.FromMinutes(2)) return false;
                double? done = tiles is (int n, int all) && all > 0 ? (double)n / all : bar;
                if (done is double f && f > 0 && f < 0.999) working = true;
                if (tiles is (_, > 0)) working = true;
                tick(done);
                if (busy || done != last) still.Restart();
                last = done;
                // full twice in a row, so a bar that jumps to full for a moment at the start doesn't count
                full = working && done is >= 0.999 ? full + 1 : 0;
                if (full >= 2) { await Task.Delay(3000, ct); return true; }
                // it worked, then the progress stopped moving and the generator has been idle: done (a bar that
                // empties again at the end)
                if (working && still.Elapsed > TimeSpan.FromMinutes(3)) return true;
            }
            return true;
        }

        private static readonly System.Text.RegularExpressions.Regex TilesText =
            new(@"Generated\s*Tiles\s*:\s*(\d+)\s*/\s*(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>The progress bar's fill (0 to 1) and the generated tile count, where they can be read.</summary>
        private (double? Bar, (int Done, int All)? Tiles) ReadProgress()
        {
            if (_main == null) return (null, null);
            double? bar = null; (int, int)? tiles = null;
            try
            {
                foreach (AutomationElement p in _main.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ProgressBar)))
                {
                    if (!p.TryGetCurrentPattern(RangeValuePattern.Pattern, out var rv)) continue;
                    var r = ((RangeValuePattern)rv).Current;
                    if (r.Maximum > r.Minimum) { bar = Math.Clamp((r.Value - r.Minimum) / (r.Maximum - r.Minimum), 0, 1); break; }
                }
                foreach (AutomationElement t in _main.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text)))
                {
                    var m = TilesText.Match(t.Current.Name ?? "");
                    if (m.Success && int.TryParse(m.Groups[1].Value, out var a) && int.TryParse(m.Groups[2].Value, out var b)) { tiles = (a, b); break; }
                }
            }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
            return (bar, tiles);
        }

        /// <summary>Waits until the program has used almost no processor time for a while.</summary>
        public async Task WaitUntilQuiet(TimeSpan quietFor, TimeSpan max, Action<TimeSpan> tick, CancellationToken ct)
        {
            var sw = Stopwatch.StartNew(); var quiet = Stopwatch.StartNew();
            proc.Refresh();
            var last = proc.TotalProcessorTime;
            bool wasBusy = false;
            while (sw.Elapsed < max)
            {
                await Task.Delay(2000, ct);
                proc.Refresh();
                if (proc.HasExited) return;
                var now = proc.TotalProcessorTime;
                bool busy = (now - last).TotalMilliseconds > 2000 * 0.04; // more than 4% of one core
                last = now;
                if (busy) { wasBusy = true; quiet.Restart(); }
                tick(sw.Elapsed);
                if (quiet.Elapsed >= quietFor && (wasBusy || sw.Elapsed > TimeSpan.FromMinutes(2))) return;
            }
        }

        /// <summary>Clicks a save menu and types the file name into the save dialog.</summary>
        public async Task<bool> SaveAs(string[] menu, string file, CancellationToken ct)
        {
            if (!await Click(menu, ct)) return false;
            for (int k = 0; k < 30; k++)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(500, ct);
                foreach (var w in Windows())
                {
                    try
                    {
                        // the common file dialog: file name box 1001 (inside combo 1148), Save button 1
                        var edit = w.FindFirst(TreeScope.Descendants, new AndCondition(
                                       new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Edit),
                                       new PropertyCondition(AutomationElement.AutomationIdProperty, "1001")));
                        if (edit == null || !edit.TryGetCurrentPattern(ValuePattern.Pattern, out var vp)) continue;
                        ((ValuePattern)vp).SetValue(file);
                        var save = w.FindFirst(TreeScope.Descendants, new AndCondition(
                                       new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                                       new PropertyCondition(AutomationElement.AutomationIdProperty, "1")));
                        if (save == null || !Press(save)) return false;
                        await Task.Delay(1200, ct);
                        // "already exists, replace it?"
                        foreach (var c in Windows())
                        {
                            var yes = c.FindFirst(TreeScope.Descendants, new AndCondition(
                                          new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                                          new PropertyCondition(AutomationElement.AutomationIdProperty, "6")));
                            if (yes != null) Press(yes);
                        }
                        return true;
                    }
                    catch (ElementNotAvailableException) { }
                }
            }
            return false;
        }
    }
}
