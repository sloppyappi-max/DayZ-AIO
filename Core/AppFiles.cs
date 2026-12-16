using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace DayZAIO.Core;

/// <summary>
/// Everything DayZ AIO keeps or puts on the PC, found where it is (for the "Files on this PC" page): the app's own
/// folders, the builds, maps and projects, and what it put in the DayZ Server, DayZ and P: folders, with sizes, a check
/// of each mod it installed against its build, and the clean-ups it can do: leftovers of jobs that were stopped,
/// old backups of server files, old server logs, the map downloads and old mod settings backups.
/// Nothing that isn't the app's own (or that it can't tell is its own) is ever offered for removal.
/// </summary>
public static partial class AppFiles
{
    /// <summary>The folders to look in. Server, game and work drive are null when they aren't set or there.</summary>
    public sealed record Where(string OutputDir, string AppData, string LocalData, string TempDir, string? ServerDir, string? GameDir, string? WorkDrive);

    /// <summary>One thing in a place: a folder or a file (or a group of files, like the server's logs).</summary>
    public sealed record Item(string Name, string Path, string Kind, string What, long Size, int Count, DateTime? Changed)
    {
        /// <summary>"ok", "warn" or "info" with <see cref="Note"/>: how it compares with your build, or a hint.</summary>
        public string? State { get; init; }
        public string? Note { get; init; }
        /// <summary>Can be removed from the page (an old build, a mod the app installed, a map's copy on P:, a debug report).</summary>
        public bool Removable { get; init; }
        /// <summary>The names inside, for small folders (keys, projects).</summary>
        public List<string>? Files { get; init; }
    }

    public sealed record Place(string Id, string Title, string Path, string What, bool Found, List<Item> Items)
    {
        public long Size => Items.Sum(i => i.Size);
    }

    /// <summary>A clean-up: what it removes, how much, and whether the app does it by itself when it starts.</summary>
    public sealed record Tidy(string Id, string Title, string What, List<string> Paths, long Size, bool Safe);

    public sealed record Report(List<Place> Places, List<Tidy> Tidies);

    public const string Leftovers = "leftovers", OldBackups = "backups", OldLogs = "logs", Downloads = "downloads", OldSettingsBackups = "modbackups";
    public const int LogDays = 7, SettingsBackupDays = 30;
    public const string DownloadsFolder = "map downloads", SettingsBackupsFolder = "settings backups", KeysFolder = "keys";

    // the names the app's jobs give what they put in the server and game folders for a while (see TempItems)
    [GeneratedRegex(@"^dzaio_(scan|find|navmesh|nav)_\d{12}[0-9a-f]{4}(\.[A-Za-z0-9_]+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex JobItem();
    [GeneratedRegex(@"^(DayZAIO-paa-[0-9a-f]{32}|dzaio_check_[0-9a-f]{8}|dzaio_flags_[0-9a-f]{32}\.map)$", RegexOptions.IgnoreCase)]
    private static partial Regex TempItem();
    [GeneratedRegex(@"^Debug report \d{4}-\d{2}-\d{2} \d{4}\.txt$")]
    private static partial Regex DebugReport();

    // ------------------------------------------------------------------ finding
    public static Report Scan(Where w, DateTime? now = null)
    {
        var at = now ?? DateTime.Now;
        var places = new List<Place> { Output(w), AppData(w), Local(w) };
        if (w.ServerDir != null) places.Add(Server(w, at));
        if (w.GameDir != null) places.Add(Game(w));
        if (w.WorkDrive != null && Directory.Exists(w.WorkDrive)) places.Add(WorkDrive(w));
        places.Add(Temp(w));
        return new Report(places, Tidies(w, at));
    }

    private static Place Output(Where w)
    {
        var root = w.OutputDir;
        var items = new List<Item>();
        var mods = OutputFolders.ModsDir(root);
        foreach (var d in Dirs(mods))
        {
            var name = Path.GetFileName(d);
            if (name.Contains(SafeFiles.AsideMark)) continue;
            var (size, count, changed) = Stats(d);
            bool build = Directory.Exists(Path.Combine(d, "@" + name));
            items.Add(new Item(name, d, "build", build ? $"The build of {name}: the mod itself (@{name}), its source and its server files." : "A folder in Mods that isn't a build.",
                size, count, changed) { Removable = build });
        }
        var maps = OutputFolders.MapsDir(root);
        foreach (var d in Dirs(maps))
        {
            var name = Path.GetFileName(d);
            if (name.Contains(SafeFiles.AsideMark)) continue;
            var (size, count, changed) = Stats(d);
            items.Add(new Item(name, d, "map", "A real-world map: the map mod, its files, the server mission and the 3D editor's changes.", size, count, changed));
        }
        var projects = OutputFolders.ProjectsDir(root);
        if (Directory.Exists(projects))
        {
            var (size, count, changed) = Stats(projects);
            var names = FilesIn(projects, "*.dzmod").Select(Path.GetFileName).OfType<string>().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            items.Add(new Item(OutputFolders.Projects, projects, "projects", "The projects you saved (.dzmod). Double-click one to open it.", size, count, changed) { Files = names.Take(40).ToList() });
        }
        foreach (var f in FilesIn(root, "*"))
        {
            var name = Path.GetFileName(f);
            var info = new FileInfo(f);
            if (name == OutputFolders.ReadMe) items.Add(new Item(name, f, "file", "Says what each folder here is.", info.Length, 1, info.LastWriteTime));
            else if (DebugReport().IsMatch(name)) items.Add(new Item(name, f, "report", "A debug report you saved on the Debug page.", info.Length, 1, info.LastWriteTime) { Removable = true });
            else items.Add(new Item(name, f, "other", "Not something DayZ AIO made.", info.Length, 1, info.LastWriteTime));
        }
        foreach (var d in Dirs(root))
        {
            var name = Path.GetFileName(d);
            if (name is OutputFolders.Mods or OutputFolders.Maps or OutputFolders.Projects || d == maps || name.Contains(SafeFiles.AsideMark)) continue;
            var (size, count, changed) = Stats(d);
            items.Add(new Item(name, d, "other", "Not something DayZ AIO made.", size, count, changed));
        }
        return new Place("output", "Your mods, maps and projects", root, "Everything you make: builds, maps and saved projects.", Directory.Exists(root), items);
    }

    private static Place AppData(Where w)
    {
        var root = w.AppData;
        var items = new List<Item>();
        var known = new Dictionary<string, (string Kind, string What)>(StringComparer.OrdinalIgnoreCase)
        {
            ["settings.json"] = ("settings", "Your folders, choices and recent projects."),
            [Diagnostics.ErrorFile] = ("log", "Problems the app ran into (the Debug page shows them)."),
            [KeysFolder] = ("keys", "Your signing keys. Servers only accept your mods and maps signed with these, so keep a copy somewhere safe."),
            [DownloadsFolder] = ("downloads", "Heights, map data and satellite pictures, kept so a map is quicker to make again. Safe to clear: it downloads again when needed."),
            [SettingsBackupsFolder] = ("modbackups", "Mod settings files from before you changed them on the Mod settings page (for its Undo)."),
            ["dayz_buildings.json"] = ("scan", "DayZ's buildings, measured by \"Scan DayZ buildings\" on the Real-world map page."),
        };
        foreach (var e in Entries(root))
        {
            var name = Path.GetFileName(e);
            var (size, count, changed) = Stats(e);
            if (known.TryGetValue(name, out var k))
            {
                List<string>? files = k.Kind == "keys" ? FilesIn(e, "*").Select(Path.GetFileName).OfType<string>().OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList() : null;
                items.Add(new Item(name, e, k.Kind, k.What, size, count, changed) { Files = files });
            }
            else items.Add(new Item(name, e, "other", name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ? "A file the app was writing." : "Kept by the app.", size, count, changed));
        }
        return new Place("app", "The app's settings and keys", root, "The app's own files: your settings, signing keys and downloads.", Directory.Exists(root), items);
    }

    private static Place Local(Where w)
    {
        var root = w.LocalData;
        var items = new List<Item>();
        foreach (var e in Entries(root))
        {
            var name = Path.GetFileName(e);
            var (size, count, changed) = Stats(e);
            var (kind, what) = name.ToLowerInvariant() switch
            {
                "ui" => ("ui", "The app's screens, unpacked from DayZAIO.exe (made again with each update)."),
                "webview2" => ("window", "The window's own data, with the autosave of the project you have open."),
                _ => ("other", "Kept by the app."),
            };
            items.Add(new Item(name, e, kind, what, size, count, changed));
        }
        return new Place("local", "The app's window", root, "What the app's window needs: its screens and your autosave.", Directory.Exists(root), items);
    }

    private static Place Server(Where w, DateTime now)
    {
        var root = w.ServerDir!;
        var items = new List<Item>();
        items.AddRange(Installed(root, w));
        // Workshop mods linked in (Modded server page)
        foreach (var d in Dirs(root).Where(d => Path.GetFileName(d).StartsWith('@')))
        {
            if (!SafeFiles.IsLink(new DirectoryInfo(d))) continue;
            string target;
            try { target = new DirectoryInfo(d).LinkTarget ?? ""; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { target = ""; }
            items.Add(new Item(Path.GetFileName(d), d, "link", "A Workshop mod, linked to Steam's copy (nothing was copied)." + (target.Length > 0 ? $" It points to {target}." : ""), 0, 0, null));
        }
        var keys = Path.Combine(root, "keys");
        var keyFiles = FilesIn(keys, "*.bikey").Where(k => !Path.GetFileName(k).Equals("dayz.bikey", StringComparison.OrdinalIgnoreCase)).ToList();
        if (keyFiles.Count > 0)
            items.Add(new Item("keys", keys, "serverkeys", "The keys the server checks mods with (your mods' and your Workshop mods'). DayZ's own dayz.bikey isn't counted.",
                keyFiles.Sum(Length), keyFiles.Count, keyFiles.Max(File.GetLastWriteTime)) { Files = keyFiles.Select(Path.GetFileName).OfType<string>().ToList() });
        var bat = Path.Combine(root, "start_server.bat");
        if (File.Exists(bat) && ReadHead(bat).Contains("DayZ AIO", StringComparison.OrdinalIgnoreCase))
            items.Add(new Item("start_server.bat", bat, "file", "Starts your modded server (Modded server page).", Length(bat), 1, File.GetLastWriteTime(bat)));
        foreach (var cfg in FilesIn(root, "dzmm_*.cfg"))
            items.Add(new Item(Path.GetFileName(cfg), cfg, "file", "Your serverDZ.cfg with a real-world map's mission, to start the server on that map.", Length(cfg), 1, File.GetLastWriteTime(cfg)));
        var missions = Path.Combine(root, "mpmissions");
        foreach (var m in Dirs(missions))
        {
            var mname = Path.GetFileName(m);
            if (JobItem().IsMatch(mname) || mname.Contains(SafeFiles.AsideMark)) continue;
            if (File.Exists(Path.Combine(m, RealMap.MapPacker.Marker)))
            {
                var (size, count, changed) = Stats(m);
                items.Add(new Item(mname, m, "mission", "The server mission of one of your real-world maps (with its saved world).", size, count, changed));
                continue;
            }
            foreach (var ce in Dirs(m).Where(d => File.Exists(Path.Combine(d, ModFiles.CeMarker))))
            {
                var (size, count, changed) = Stats(ce);
                items.Add(new Item($"{mname}\\{Path.GetFileName(ce)}", ce, "ce", "Your mod's loot files, listed in that mission's cfgeconomycore.xml.", size, count, changed));
            }
        }
        // what your mods save while the server runs
        var profiles = Logs.ServerProfileDir(root);
        var ours = new HashSet<string>(Built(w), StringComparer.OrdinalIgnoreCase);
        foreach (var d in Dirs(profiles))
        {
            var name = Path.GetFileName(d);
            var baseName = name.EndsWith("_Test", StringComparison.OrdinalIgnoreCase) ? name[..^5] : name;
            if (!ours.Contains(baseName)) continue;
            var (size, count, changed) = Stats(d);
            items.Add(new Item($"profiles\\{name}", d, "saved", name.Length != baseName.Length
                ? "What you built and changed with the in-game Test menu (changes.json), read back into the project."
                : "What your mod saves while the server runs (settings.json, admins.txt).", size, count, changed));
        }
        var logs = ServerLogs(root);
        if (logs.Count > 0)
        {
            int old = logs.Count(f => File.GetLastWriteTime(f) < now.AddDays(-LogDays));
            items.Add(new Item("profiles (logs)", profiles, "logs", "DayZ Server's logs and crash files. The Debug page reads the newest.", logs.Sum(Length), logs.Count, logs.Max(File.GetLastWriteTime))
            {
                State = old > 0 ? "info" : null,
                Note = old > 0 ? $"{old} are older than {LogDays} days." : null,
            });
        }
        var backups = ServerBackupFiles(root);
        if (backups.Count > 0)
            items.Add(new Item("Backups of server files", root, "backups", "Copies of serverDZ.cfg and the mission files from before DayZ AIO changed them. \"Undo server changes\" on the Test in DayZ page puts them back.",
                backups.Sum(Length), backups.Count, backups.Max(File.GetLastWriteTime)) { Files = backups.Select(b => Path.GetRelativePath(root, b)).Take(40).ToList() });
        return new Place("server", "Your DayZ Server folder", root, "Only what DayZ AIO put here: the rest is DayZ Server's own.", Directory.Exists(root), items);
    }

    private static Place Game(Where w)
    {
        var root = w.GameDir!;
        return new Place("game", "Your DayZ folder", root, "Only what DayZ AIO put here, so DayZ can load your mods and maps.", Directory.Exists(root), Installed(root, w).ToList());
    }

    private static Place WorkDrive(Where w)
    {
        var root = w.WorkDrive!;
        var items = new List<Item>();
        foreach (var d in Dirs(root))
        {
            if (!File.Exists(Path.Combine(d, RealMap.MapPacker.Marker))) continue;
            var (size, count, changed) = Stats(d);
            items.Add(new Item(Path.GetFileName(d), d, "workdrive", "A real-world map's files for DayZ Tools, copied here each time you pack the map (and its navmesh).", size, count, changed) { Removable = true });
        }
        return new Place("workdrive", "The P: drive (DayZ Tools)", root, "Only your maps' folders: DayZ Tools needs them here to pack a map.", true, items);
    }

    private static Place Temp(Where w)
    {
        var items = TempLeftovers(w.TempDir).Select(p =>
        {
            var (size, count, changed) = Stats(p);
            return new Item(Path.GetFileName(p), p, "leftover", "Left by a job that was stopped part way (Clean up removes it).", size, count, changed);
        }).ToList();
        return new Place("temp", "Windows' temporary folder", w.TempDir, "The app only uses it for a moment (converting pictures, checks) and removes what it made.", true, items);
    }

    /// <summary>The @folders the app installed (its marker, or a PBO it made), each checked against its build.</summary>
    private static IEnumerable<Item> Installed(string root, Where w)
    {
        foreach (var d in Dirs(root))
        {
            var folder = Path.GetFileName(d);
            if (!folder.StartsWith('@') || folder.Length < 2 || SafeFiles.IsLink(new DirectoryInfo(d))) continue;
            var name = folder[1..];
            if (!ModFiles.ValidModName(name) || !ModFiles.ModFolderIsOurs(d, name)) continue;
            var (size, count, changed) = Stats(d);
            var test = name.EndsWith("_Test", StringComparison.OrdinalIgnoreCase) && name.Length > 5;
            var owner = test ? name[..^5] : name;
            var map = Path.Combine(OutputFolders.MapsDir(w.OutputDir), name);
            var build = Directory.Exists(Path.Combine(map, "@" + name)) ? map : OutputFolders.ModDir(w.OutputDir, owner);
            var builtPbo = Path.Combine(build, "@" + name, "addons", name + ".pbo");
            var pbo = Path.Combine(d, "addons", name + ".pbo");
            bool isMap = build == map;
            string what = test ? $"The in-game Test menu of {owner} (only for testing)." : isMap ? $"Your real-world map {name}." : $"Your mod {name}.";
            string state, note;
            bool removable = false;
            if (!File.Exists(builtPbo)) { state = "info"; note = $"There's no build of {name} in your DayZ AIO folder any more, so this is an old copy."; removable = true; }
            else if (!File.Exists(pbo)) { state = "warn"; note = "Its .pbo is missing. Install it again."; }
            else if (SameFile(pbo, builtPbo)) { state = "ok"; note = "The same as your latest build."; }
            else { state = "warn"; note = "Not the same as your latest build. Install it again to update it."; }
            yield return new Item(folder, d, "installed", what, size, count, changed) { State = state, Note = note, Removable = removable };
        }
    }

    // ------------------------------------------------------------------ clean-ups
    private static List<Tidy> Tidies(Where w, DateTime now)
    {
        var list = new List<Tidy>();
        var left = AllLeftovers(w).ToList();
        list.Add(new Tidy(Leftovers, "Leftovers of stopped jobs",
            "Files a map scan, navmesh or check put in your folders for a while and couldn't remove because it was stopped, and folders an update couldn't finish removing.",
            left, left.Sum(SizeOf), true));
        var extra = w.ServerDir == null ? new List<string>() : ServerBackupGroups(w.ServerDir).SelectMany(f => ConfigPatcher.ExtraBackups(f)).ToList();
        list.Add(new Tidy(OldBackups, "Old backups of server files",
            $"Keeps the first backup of each file (how it was before DayZ AIO changed it) and the newest {ConfigPatcher.KeepBackups}.", extra, extra.Sum(SizeOf), true));
        var logs = w.ServerDir == null ? new List<string>() : ServerLogs(w.ServerDir).Where(f => File.GetLastWriteTime(f) < now.AddDays(-LogDays)).ToList();
        list.Add(new Tidy(OldLogs, $"Server logs older than {LogDays} days", "DayZ Server writes new logs each time it starts. The newest are kept for the Debug page.", logs, logs.Sum(SizeOf), false));
        var dl = Path.Combine(w.AppData, DownloadsFolder);
        list.Add(new Tidy(Downloads, "Map downloads", "Heights, map data and satellite pictures. They're downloaded again the next time you make a map, which takes longer.",
            Directory.Exists(dl) ? new List<string> { dl } : new List<string>(), Directory.Exists(dl) ? SizeOf(dl) : 0, false));
        var sb = Path.Combine(w.AppData, SettingsBackupsFolder);
        var oldSb = AllFiles(sb).Where(f => File.GetLastWriteTime(f) < now.AddDays(-SettingsBackupDays)).ToList();
        list.Add(new Tidy(OldSettingsBackups, $"Mod settings backups older than {SettingsBackupDays} days", "Undo on the Mod settings page can't go back further than the backups that are left.",
            oldSb, oldSb.Sum(SizeOf), false));
        return list;
    }

    /// <summary>Removes what a clean-up lists (each one checked again first). Returns what it did.</summary>
    public static List<string> Clean(Tidy t)
    {
        int done = 0, failed = 0;
        long freed = 0;
        foreach (var p in t.Paths)
        {
            long size = SizeOf(p);
            bool ok;
            if (Directory.Exists(p)) ok = SafeFiles.TryDeleteFolder(p, 3);
            else
            {
                try { if (File.Exists(p)) File.Delete(p); ok = true; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ok = false; }
            }
            if (ok) { done++; freed += size; } else failed++;
        }
        var log = new List<string>();
        if (done > 0) log.Add($"{t.Title}: removed {done} ({FormatSize(freed)}).");
        if (failed > 0) log.Add($"{t.Title}: {failed} couldn't be removed because a program has them open (DayZ Server, DayZ or DayZ Tools). Close it and clean up again.");
        if (done == 0 && failed == 0) log.Add($"{t.Title}: nothing to remove.");
        if (t.Id == OldSettingsBackups) RemoveEmptyFolders(Path.GetDirectoryName(t.Paths.FirstOrDefault() ?? "") ?? "");
        return log;
    }

    /// <summary>
    /// What the app tidies by itself when it starts: leftovers older than a day (so nothing a job is using right now)
    /// and old backups of server files. Returns what it removed, never throws.
    /// </summary>
    public static List<string> AutoTidy(Where w, DateTime? now = null)
    {
        var log = new List<string>();
        try
        {
            var at = now ?? DateTime.Now;
            var report = Tidies(w, at);
            foreach (var t in report.Where(t => t.Safe && t.Paths.Count > 0))
            {
                var paths = t.Id == Leftovers ? t.Paths.Where(p => Changed(p) < at.AddDays(-1)).ToList() : t.Paths;
                if (paths.Count == 0) continue;
                log.AddRange(Clean(t with { Paths = paths }).Where(l => !l.EndsWith("nothing to remove.")));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        return log;
    }

    /// <summary>Copies the signing keys into folder\DayZ AIO keys yyyy-MM-dd (a new folder each time). Returns that folder.</summary>
    public static string BackupKeys(string keysDir, string folder, DateTime? now = null)
    {
        var keys = FilesIn(keysDir, "*.biprivatekey").Concat(FilesIn(keysDir, "*.bikey")).ToList();
        if (keys.Count == 0) throw new InvalidOperationException("There are no signing keys yet: one is made the first time a mod or map is signed.");
        var full = Path.GetFullPath(folder);
        if (full.StartsWith(Path.GetFullPath(keysDir), StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Pick a folder outside the keys folder.");
        var at = now ?? DateTime.Now;
        var dest = Path.Combine(full, $"DayZ AIO keys {at:yyyy-MM-dd}");
        for (int n = 2; Directory.Exists(dest); n++) dest = Path.Combine(full, $"DayZ AIO keys {at:yyyy-MM-dd} ({n})");
        Directory.CreateDirectory(dest);
        foreach (var k in keys) File.Copy(k, Path.Combine(dest, Path.GetFileName(k)));
        File.WriteAllText(Path.Combine(dest, "Read me.txt"),
            "A copy of DayZ AIO's signing keys.\r\n\r\n" +
            "Each mod and map is signed with its name.biprivatekey; servers accept it with the matching name.bikey.\r\n" +
            "If you set up Windows again or use another PC, put these files back in DayZ AIO's keys folder\r\n" +
            "(Files on this PC → The app's settings and keys → keys → Open), so your servers keep accepting your mods.\r\n" +
            "Never share the .biprivatekey files: anyone with them can sign mods as you.\r\n");
        return dest;
    }

    /// <summary>The newest time a key file changed (to tell whether the last copy has every key).</summary>
    public static DateTime? KeysChanged(string keysDir)
    {
        var keys = FilesIn(keysDir, "*.biprivatekey").ToList();
        return keys.Count == 0 ? null : keys.Max(File.GetLastWriteTime);
    }

    // ------------------------------------------------------------------ the parts
    /// <summary>Job leftovers in the server and game folders, folders moved aside to be deleted, and the temp folder's.</summary>
    public static IEnumerable<string> AllLeftovers(Where w)
    {
        foreach (var root in new[] { w.ServerDir, w.GameDir }.OfType<string>())
        {
            foreach (var e in Entries(root).Concat(Entries(Path.Combine(root, "mpmissions"))))
                if (JobItem().IsMatch(Path.GetFileName(e)) || IsAside(e)) yield return e;
        }
        foreach (var dir in new[] { OutputFolders.ModsDir(w.OutputDir), OutputFolders.MapsDir(w.OutputDir), Path.Combine(w.LocalData, "ui"), w.WorkDrive }.OfType<string>())
            foreach (var d in Dirs(dir))
                if (IsAside(d)) yield return d;
        foreach (var t in TempLeftovers(w.TempDir)) yield return t;
    }

    private static bool IsAside(string path) => Directory.Exists(path) && Path.GetFileName(path).Contains(SafeFiles.AsideMark, StringComparison.Ordinal);

    private static IEnumerable<string> TempLeftovers(string temp) => Entries(temp).Where(e => TempItem().IsMatch(Path.GetFileName(e)));

    /// <summary>The server files the app makes backups of (that have any): serverDZ.cfg, start_server.bat and each mission's.</summary>
    public static List<string> ServerBackupGroups(string server)
    {
        var dirs = new List<string> { server };
        foreach (var m in Dirs(Path.Combine(server, "mpmissions"))) { dirs.Add(m); dirs.Add(Path.Combine(m, "db")); }
        return dirs.SelectMany(d => FilesIn(d, "*.bak-*"))
            .Select(b => b[..b.LastIndexOf(".bak-", StringComparison.Ordinal)])
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<string> ServerBackupFiles(string server) => ServerBackupGroups(server).SelectMany(ConfigPatcher.Backups).ToList();

    private static readonly string[] LogExt = { ".rpt", ".adm", ".log", ".mdmp" };

    /// <summary>DayZ Server's logs: the log files right in its profiles folder (mods keep theirs in folders, which aren't counted).</summary>
    private static List<string> ServerLogs(string server) =>
        FilesIn(Logs.ServerProfileDir(server), "*").Where(f => LogExt.Contains(Path.GetExtension(f).ToLowerInvariant())).ToList();

    /// <summary>The names of the mods and maps you have builds of.</summary>
    private static IEnumerable<string> Built(Where w) =>
        Dirs(OutputFolders.ModsDir(w.OutputDir)).Concat(Dirs(OutputFolders.MapsDir(w.OutputDir))).Select(Path.GetFileName).OfType<string>();

    /// <summary>Whether two files are the same: same size and, for files up to 64 MB, the same bytes (bigger: the same time too).</summary>
    public static bool SameFile(string a, string b)
    {
        try
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            if (fa.Length > 64L * 1024 * 1024) return Math.Abs((fa.LastWriteTimeUtc - fb.LastWriteTimeUtc).TotalSeconds) < 3;
            using var sa = fa.OpenRead();
            using var sb = fb.OpenRead();
            return SHA256.HashData(sa).AsSpan().SequenceEqual(SHA256.HashData(sb));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static string FormatSize(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} bytes",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024.0 * 1024):0.#} MB",
        _ => $"{bytes / (1024.0 * 1024 * 1024):0.##} GB",
    };

    // ------------------------------------------------------------------ file helpers (never through a link, never throw)
    /// <summary>Size, number of files and newest change of a file or a folder (links count as nothing).</summary>
    public static (long Size, int Count, DateTime? Changed) Stats(string path)
    {
        try
        {
            if (File.Exists(path)) { var f = new FileInfo(path); return (f.Length, 1, f.LastWriteTime); }
            if (!Directory.Exists(path)) return (0, 0, null);
            long size = 0;
            int count = 0;
            DateTime? newest = null;
            foreach (var f in AllFileInfos(path))
            {
                size += f.Length;
                count++;
                if (newest == null || f.LastWriteTime > newest) newest = f.LastWriteTime;
            }
            return (size, count, newest ?? Directory.GetLastWriteTime(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (0, 0, null); }
    }

    private static long SizeOf(string path) => Stats(path).Size;

    private static DateTime Changed(string path)
    {
        try { return Directory.Exists(path) ? Stats(path).Changed ?? Directory.GetLastWriteTime(path) : File.GetLastWriteTime(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DateTime.MaxValue; }
    }

    private static IEnumerable<FileInfo> AllFileInfos(string dir)
    {
        var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 };
        var todo = new Stack<DirectoryInfo>();
        var top = new DirectoryInfo(dir);
        if (SafeFiles.IsLink(top)) yield break;
        todo.Push(top);
        while (todo.Count > 0)
        {
            var d = todo.Pop();
            List<FileSystemInfo> list;
            try { list = d.EnumerateFileSystemInfos("*", opts).ToList(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var e in list)
            {
                if (SafeFiles.IsLink(e)) continue;
                if (e is DirectoryInfo sub) todo.Push(sub);
                else if (e is FileInfo f) yield return f;
            }
        }
    }

    private static List<string> AllFiles(string dir) => Directory.Exists(dir) ? AllFileInfos(dir).Select(f => f.FullName).ToList() : new();

    private static void RemoveEmptyFolders(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var d in Dirs(dir))
        {
            if (SafeFiles.IsLink(new DirectoryInfo(d))) continue;
            RemoveEmptyFolders(d);
            try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static List<string> Dirs(string? dir)
    {
        try { return dir != null && Directory.Exists(dir) ? Directory.GetDirectories(dir).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList() : new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    private static List<string> FilesIn(string? dir, string pattern)
    {
        try { return dir != null && Directory.Exists(dir) ? Directory.GetFiles(dir, pattern).OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList() : new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    private static List<string> Entries(string? dir) => Dirs(dir).Concat(FilesIn(dir, "*")).ToList();

    private static long Length(string f)
    {
        try { return new FileInfo(f).Length; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 0; }
    }

    private static string ReadHead(string f)
    {
        try
        {
            using var r = new StreamReader(f);
            var buf = new char[2048];
            int n = r.Read(buf, 0, buf.Length);
            return new string(buf, 0, n);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }
}
