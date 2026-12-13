using System.Diagnostics;
using System.IO;
using System.Windows.Automation;
using DayZAIO.Core;
using DayZAIO.Core.RealMap;

namespace DayZAIO.Desktop;

/// <summary>
/// realmap.navmesh: makes a map's navigation mesh by itself. Starts DayZDiag as a server on the map with an empty
/// mission, opens NavMeshGenerator from DayZ Tools and clicks "Connect Data Server", "Generate" and "Save NavMesh" in it
/// with Windows UI Automation, waits for the .nm file, puts it in the map and packs the map again.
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
                setup = NavMesh.Prepare(game!, name);
                Say(0.04, "Starting DayZ's diag server on your map…");
                diagProc = Process.Start(new ProcessStartInfo(diag, setup.Args)
                {
                    WorkingDirectory = game!, UseShellExecute = true, WindowStyle = ProcessWindowStyle.Minimized,
                }) ?? throw new InvalidOperationException("DayZDiag didn't start.");
                await WaitForMapServer(setup.Profile, diagProc, (f, t) => Say(0.04 + 0.14 * f, t), ct);

                Say(0.19, "Opening NavMeshGenerator…");
                genProc = Process.Start(new ProcessStartInfo(generator) { WorkingDirectory = Path.GetDirectoryName(generator)!, UseShellExecute = true })
                          ?? throw new InvalidOperationException("NavMeshGenerator didn't start.");
                var driver = new GeneratorDriver(genProc);
                string manual = $"In NavMeshGenerator click Generation → Connect Data Server, then Generation → Generate, and when it's done File → Save NavMesh as {target}. The app carries on by itself when the file is saved.";
                bool auto = await driver.WaitForWindow(TimeSpan.FromSeconds(60), ct);
                if (auto)
                {
                    Say(0.21, "Clicking Generation → Connect Data Server…");
                    auto = await driver.Click(new[] { "Generation", "Connect Data Server" }, ct);
                    if (auto) { log.Add("NavMeshGenerator: connected to the map's server."); await Task.Delay(8000, ct); }
                }
                if (auto)
                {
                    Say(0.23, "Clicking Generation → Generate…");
                    auto = await driver.Click(new[] { "Generation", "Generate" }, ct);
                }
                if (auto)
                {
                    // generating keeps the generator busy; when it has been quiet for a while it's done
                    var sw = Stopwatch.StartNew();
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

    /// <summary>Waits until DayZDiag has loaded the map: its logs stop growing for a while (or it has had four minutes).</summary>
    private static async Task WaitForMapServer(string profile, Process proc, Action<double, string> say, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        long lastSize = -1; var quiet = Stopwatch.StartNew();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (proc.HasExited) throw new InvalidOperationException($"DayZDiag closed while loading the map. Its logs are in {profile}.");
            long size = 0;
            try { if (Directory.Exists(profile)) size = Directory.EnumerateFiles(profile, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); }
            catch (IOException) { }
            if (size != lastSize) { lastSize = size; quiet.Restart(); }
            double secs = sw.Elapsed.TotalSeconds;
            if ((secs > 40 && size > 0 && quiet.Elapsed.TotalSeconds > 15) || secs > 240) return;
            say(Math.Min(1, secs / 120), $"DayZ's diag server is loading your map ({secs:F0} s)…");
            await Task.Delay(1500, ct);
        }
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

        private static bool Press(AutomationElement e)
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
