using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace DayZAIO.Core;

/// <summary>
/// What the Debug page shows when something goes wrong: where DayZ Server stopped while loading and what it was doing
/// there, the crash files it left, the app's own errors, and a check of a server mission's files.
/// </summary>
public static class Diagnostics
{
    // ------------------------------------------------------------------ the app's own errors
    public const string ErrorFile = "errors.log";

    /// <summary>Adds an error to errors.log in the app's folder (kept under about 200 KB). Never throws.</summary>
    public static void LogError(string appFolder, string what, string message, string? detail = null)
    {
        try
        {
            Directory.CreateDirectory(appFolder);
            var file = Path.Combine(appFolder, ErrorFile);
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{Flat(what)}\t{Flat(message)}" + (string.IsNullOrWhiteSpace(detail) ? "" : "\t" + Flat(detail!)) + "\r\n";
            if (File.Exists(file) && new FileInfo(file).Length > 200_000)
            {
                var keep = File.ReadAllLines(file);
                File.WriteAllLines(file, keep.Skip(keep.Length / 2));
            }
            File.AppendAllText(file, line);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string Flat(string s) => s.Replace("\r", " ").Replace("\n", " ⏎ ").Replace("\t", " ");

    public sealed record AppError(string At, string What, string Message, string? Detail);

    /// <summary>The newest errors in errors.log, newest first.</summary>
    public static List<AppError> ReadErrors(string appFolder, int max = 60)
    {
        var file = Path.Combine(appFolder, ErrorFile);
        if (!File.Exists(file)) return new();
        try
        {
            return File.ReadAllLines(file).Reverse().Take(max).Select(l => l.Split('\t'))
                .Where(p => p.Length >= 3).Select(p => new AppError(p[0], p[1], p[2], p.Length > 3 ? p[3] : null)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    // ------------------------------------------------------------------ DayZ Server's log
    public sealed record CrashFile(string Name, string Path, DateTime When, long Size);

    public sealed record ServerLog(string? File, DateTime? When, bool Loaded, string Stage, string Explanation,
        List<string> Problems, List<string> Hints, List<string> LastLines, List<CrashFile> CrashFiles);

    /// <summary>Reads the newest server .RPT in the profiles folder, and the crash files next to it.</summary>
    public static ServerLog ReadServer(string profilesDir)
    {
        var crashes = CrashFiles(profilesDir);
        FileInfo? rpt = null;
        try
        {
            if (Directory.Exists(profilesDir))
                rpt = new DirectoryInfo(profilesDir).GetFiles("*.RPT").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (rpt == null)
            return new ServerLog(null, null, false, "No server log yet", "DayZ Server hasn't written a log in its profiles folder yet. Start it once (from this app, so it writes its log there).",
                new(), new(), new(), crashes);
        string text;
        try { text = Logs.Tail(rpt.FullName, 400_000); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return new ServerLog(rpt.FullName, rpt.LastWriteTime, false, "Can't read the log", e.Message, new(), new(), new(), crashes);
        }
        var (stage, explain, loaded) = Stage(text);
        var lines = text.Replace("\r", "").Split('\n').Where(l => l.Trim().Length > 0).ToList();
        return new ServerLog(rpt.FullName, rpt.LastWriteTime, loaded, stage, explain, ServerProblems(text), Hints(text),
            lines.Skip(Math.Max(0, lines.Count - 40)).ToList(), crashes);
    }

    /// <summary>Crash files DayZ Server leaves in its profiles folder (newest first, at most 8).</summary>
    public static List<CrashFile> CrashFiles(string profilesDir)
    {
        try
        {
            if (!Directory.Exists(profilesDir)) return new();
            return new DirectoryInfo(profilesDir).GetFiles()
                .Where(f => f.Extension.Equals(".mdmp", StringComparison.OrdinalIgnoreCase) || f.Extension.Equals(".bidmp", StringComparison.OrdinalIgnoreCase)
                    || f.Name.StartsWith("crash", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc).Take(8)
                .Select(f => new CrashFile(f.Name, f.FullName, f.LastWriteTime, f.Length)).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }

    // the server's loading steps, last one first: the line it last wrote says what it was doing when it stopped
    private static readonly (string Find, string Stage, string Explain)[] Steps =
    {
        ("Init sequence finished", "Loaded the loot system",
            "The loot system loaded fine. If the server stopped after this, look at the lines below for a script error (a mod), or at the crash file."),
        ("[CE][LoadPrototype] :: last group name", "Loading the loot setup",
            "It had read the buildings' loot spots (mapgroupproto.xml) and the fruit and stone kinds (mapclusterproto.xml). Next it reads, without writing anything to the log: " +
            "the buildings on the map (mapgrouppos.xml), the fruit trees and stones (mapgroupcluster*.xml) with their spawn grids (the clusterMatrix lines in mapgroupproto.xml), " +
            "the loot tiers (areaflags.map), the animal and infected areas (env\\*.xml, cfgenvironment.xml), the events (db\\events.xml, cfgeventspawns.xml) and the player spawns " +
            "(cfgplayerspawnpoints.xml). A crash here comes from one of those files: an empty list or a number that doesn't fit. Use \"Check a mission\" below."),
        ("[CE][LoadPrototype]", "Loading the buildings' loot spots", "Reading mapgroupproto.xml (where loot lies in each building) and mapclusterproto.xml."),
        ("[CE][RegisterConfig]", "Loading the item list", "Reading types.xml and the items' config classes."),
        ("[CE][TypeSetup]", "Loading the item list", "Reading db\\types.xml, cfgspawnabletypes.xml and cfgrandompresets.xml."),
        ("[CE][IgnoreList]", "Loading the item list", "Reading cfgignorelist.xml, then db\\types.xml."),
        ("[CE][CoreData]", "Loading the loot settings", "Reading cfgeconomycore.xml and the mods' loot folders it lists."),
        ("[StorageDirs]", "Opening the saved world", "Opening storage_1 (the saved world: player bases, cars, tents)."),
        ("[CE][Hive] :: Initializing", "Starting the loot system", "init.c ran and is starting the loot system (Central Economy)."),
        ("Reading mission", "Reading the mission", "Loading the map (its world and the map's mod) and running the mission's init.c."),
        ("Roles assigned", "Reading the mission", "About to load the map and the mission."),
        ("SteamGameServer_Init", "Starting up", "Connected to Steam; next it reads the mission."),
        ("BattlEye Server", "Starting up", "Starting BattlEye."),
        ("Dedicated host created", "Starting up", "Loading DayZ's and the mods' configs."),
    };

    /// <summary>Where the server got to in its log: (short stage, what that means, whether the loot system loaded).</summary>
    public static (string Stage, string Explain, bool Loaded) Stage(string text)
    {
        bool loaded = text.Contains("Init sequence finished", StringComparison.Ordinal);
        int best = -1;
        (string, string, string)? at = null;
        foreach (var s in Steps)
        {
            int i = text.LastIndexOf(s.Find, StringComparison.Ordinal);
            if (i > best) { best = i; at = s; }
        }
        if (at is not var (_, stage, explain) || best < 0) return ("Unknown", "The log doesn't show a step this app knows.", loaded);
        return (stage, explain, loaded);
    }

    private static readonly (string Find, string Hint)[] ServerHints =
    {
        ("No world with name", "The map's mod isn't loaded: the server's -mod= list must have the map (@Tuzla for a map called Tuzla)."),
        ("Can't compile", "A script didn't compile: the file and line are in the problem lines. It's in one of the loaded mods."),
        ("Cannot open file", "A file the server needs is missing: its name is in the problem lines."),
        ("Mission file", "The mission (template = in the server's .cfg) wasn't found in mpmissions."),
        ("XML", "A loot file couldn't be read: \"Check a mission\" below finds which and where."),
        ("Signature check timed out", "A mod's signature check failed: copy the mod's .bikey into the server's keys folder."),
    };

    private static List<string> Hints(string text) =>
        ServerHints.Where(h => text.Contains(h.Find, StringComparison.OrdinalIgnoreCase)).Select(h => h.Hint).Distinct().ToList();

    private static List<string> ServerProblems(string text)
    {
        var skip = new[] { "Attempt to insert input twice" }; // DayZ's own, on every start
        return Logs.Problems(text, null, 80).Concat(text.Replace("\r", "").Split('\n').Where(l => l.Contains("!!!", StringComparison.Ordinal)))
            .Where(l => !skip.Any(s => l.Contains(s, StringComparison.Ordinal))).Distinct().TakeLast(80).ToList();
    }

    // ------------------------------------------------------------------ a mission's files
    public sealed record Finding(string Kind, string File, string Text);

    /// <summary>
    /// Checks a server mission: every .xml and .json must read, the loot tiers file must look right, and nothing the
    /// server would divide by zero on (see <see cref="RealMap.MissionWriter.Repair"/>, run here on a copy, so nothing
    /// changes). Kind is "e" (an error), "w" (would be repaired) or "ok".
    /// </summary>
    public static List<Finding> CheckMission(string missionDir, string? baseMissionDir)
    {
        var res = new List<Finding>();
        if (!Directory.Exists(missionDir)) { res.Add(new("e", missionDir, "This mission folder doesn't exist.")); return res; }
        int files = 0;
        foreach (var f in MissionFiles(missionDir))
        {
            var rel = Path.GetRelativePath(missionDir, f);
            var ext = Path.GetExtension(f).ToLowerInvariant();
            try
            {
                if (ext == ".xml") { XDocument.Load(f); files++; }
                else if (ext == ".json") { using var _ = JsonDocument.Parse(File.ReadAllText(f), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }); files++; }
            }
            catch (XmlException e) { res.Add(new("e", rel, $"Can't be read: line {e.LineNumber}, position {e.LinePosition}: {e.Message}")); }
            catch (JsonException e) { res.Add(new("e", rel, $"Can't be read: line {(e.LineNumber ?? 0) + 1}: {e.Message}")); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { res.Add(new("e", rel, "Can't be opened: " + e.Message)); }
        }
        if (!File.Exists(Path.Combine(missionDir, "init.c"))) res.Add(new("e", "init.c", "Missing: the server runs this file to start the mission."));
        if (!File.Exists(Path.Combine(missionDir, "db", "types.xml"))) res.Add(new("e", "db\\types.xml", "Missing: the list of every item that spawns."));
        var flags = Path.Combine(missionDir, RealMap.LootTiers.FlagsFile);
        if (File.Exists(flags) && RealMap.LootTiers.WorldSizeOf(flags) == null) res.Add(new("e", RealMap.LootTiers.FlagsFile, "Doesn't look like a loot tiers file (its header is wrong)."));
        var baseFlags = baseMissionDir == null ? null : Path.Combine(baseMissionDir, RealMap.LootTiers.FlagsFile);
        if (File.Exists(flags) && baseFlags != null && File.Exists(baseFlags))
        {
            var mine = RealMap.LootTiers.FormatOf(flags);
            var theirs = RealMap.LootTiers.FormatOf(baseFlags);
            var both = $"This one: {mine?.ToString() ?? "can't be read"}. Chernarus's: {theirs?.ToString() ?? "can't be read"}.";
            if (RealMap.LootTiers.FixHeader(flags, baseFlags, fix: false))
                res.Add(new("w", RealMap.LootTiers.FlagsFile, $"Would crash the server: its header's last number isn't like DayZ's own. \"Repair\" fixes it. {both}"));
            else if (mine != null && theirs != null && (mine.Width != theirs.Width || mine.UsageBits != theirs.UsageBits || mine.ValueBits != theirs.ValueBits))
                res.Add(new("e", RealMap.LootTiers.FlagsFile, $"Laid out differently from DayZ's own, which can crash the server: make the map again (or save its loot tiers again) with this version. {both}"));
            else res.Add(new("ok", RealMap.LootTiers.FlagsFile, both));
        }
        if (File.Exists(flags))
        {
            var limits = Path.Combine(missionDir, "cfglimitsdefinition.xml");
            var thin = RealMap.LootTiers.ThinUsage(flags, limits, fix: false);
            if (thin.Count > 0)
                res.Add(new("w", RealMap.LootTiers.FlagsFile, $"Would crash the server: it marks loot places DayZ's own maps don't ({string.Join("; ", thin)}). \"Repair\" takes them out; the loot tiers stay."));
            var nowhere = RealMap.LootTiers.MissingFlags(flags, limits);
            var dayzNowhere = baseFlags != null && File.Exists(baseFlags) ? RealMap.LootTiers.MissingFlags(baseFlags, limits) : null;
            res.Add(new("ok", RealMap.LootTiers.FlagsFile, (nowhere.Count == 0 ? "Every loot flag is somewhere on the map." : $"No part of the map has: {string.Join(", ", nowhere)}.") +
                (dayzNowhere == null ? "" : dayzNowhere.Count == 0 ? " Chernarus's has every one somewhere." : $" Chernarus's has none of: {string.Join(", ", dayzNowhere)}.")));
            if (RealMap.LootTiers.Describe(flags, limits) is string mine)
                res.Add(new("ok", RealMap.LootTiers.FlagsFile, "This one holds " + mine));
            if (baseFlags != null && File.Exists(baseFlags) && RealMap.LootTiers.Describe(baseFlags, limits) is string dayz)
                res.Add(new("ok", RealMap.LootTiers.FlagsFile, "Chernarus's holds " + dayz));
        }
        foreach (var rel in RealMap.MissionWriter.StripBoms(missionDir, fix: false))
            res.Add(new("w", rel.Replace('/', '\\'), "Starts with 3 hidden bytes (a UTF-8 BOM) that DayZ's own files never start with, which may stop DayZ Server reading it. \"Repair\" takes them out."));
        // the loot setup files a map keeps from Chernarus: where they differ from the server's own
        if (baseMissionDir != null)
            foreach (var name in new[] { "mapgroupproto.xml", "mapclusterproto.xml", "cfglimitsdefinition.xml", "cfglimitsdefinitionuser.xml", "cfgeconomycore.xml" })
            {
                string a = Path.Combine(missionDir, name), b = Path.Combine(baseMissionDir, name);
                if (File.Exists(a) && File.Exists(b)) res.Add(new("ok", name, CompareLines(a, b)));
            }

        // what the repair would change, on a copy
        var tmp = Path.Combine(Path.GetTempPath(), "dzaio_check_" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            foreach (var f in MissionFiles(missionDir))
            {
                if (Path.GetFileName(f).Equals(RealMap.LootTiers.FlagsFile, StringComparison.OrdinalIgnoreCase)) continue;
                var dest = Path.Combine(tmp, Path.GetRelativePath(missionDir, f));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(f, dest);
            }
            foreach (var what in RealMap.MissionWriter.Repair(tmp, baseMissionDir))
                res.Add(new("w", "", $"Would crash the server: {what}. \"Repair\" fixes it."));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException) { res.Add(new("e", "", "Couldn't check the loot setup: " + e.Message)); }
        finally { try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

        if (!res.Any(r => r.Kind != "ok")) res.Add(new("ok", "", $"All {files} files read fine, and nothing in the loot setup is known to crash the server."));
        return res;
    }

    /// <summary>
    /// How a text file differs from DayZ's copy, line by line (spaces at the ends and empty lines don't count): the lines
    /// only in it, with their line numbers, and the lines only in DayZ's, at most 25 of each.
    /// </summary>
    public static string CompareLines(string file, string dayz, int most = 25)
    {
        try
        {
            var mine = File.ReadAllLines(file).Select((l, i) => (Line: l.Trim(), No: i + 1)).Where(x => x.Line.Length > 0).ToList();
            var theirs = File.ReadAllLines(dayz).Select((l, i) => (Line: l.Trim(), No: i + 1)).Where(x => x.Line.Length > 0).ToList();
            List<(string Line, int No)> Only(List<(string Line, int No)> a, List<(string Line, int No)> b)
            {
                var left = b.GroupBy(x => x.Line, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
                var l = new List<(string, int)>();
                foreach (var x in a)
                    if (left.TryGetValue(x.Line, out var k) && k > 0) left[x.Line] = k - 1;
                    else l.Add(x);
                return l;
            }
            var here = Only(mine, theirs);
            var there = Only(theirs, mine);
            if (here.Count == 0 && there.Count == 0) return "The same as Chernarus's.";
            static string Cut(string t) => t.Length > 160 ? t[..160] + "…" : t;
            string List(List<(string Line, int No)> l) => string.Join(" | ", l.Take(most).Select(x => $"{x.No}: {Cut(x.Line)}")) + (l.Count > most ? $" | … {l.Count - most} more" : "");
            return $"Differs from Chernarus's: {here.Count} lines only here, {there.Count} only in Chernarus's." +
                (here.Count > 0 ? " Only here: " + List(here) + "." : "") + (there.Count > 0 ? " Only in Chernarus's: " + List(there) + "." : "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "Couldn't compare it with Chernarus's: " + e.Message; }
    }

    /// <summary>The mission's own files, without the saved world (storage_*).</summary>
    private static IEnumerable<string> MissionFiles(string missionDir) =>
        Directory.EnumerateFiles(missionDir, "*", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(missionDir, f).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0].StartsWith("storage_", StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ the report to send
    /// <summary>Everything on the Debug page as plain text, to paste into a message.</summary>
    public static string Report(string appVersion, IEnumerable<(string Name, string? Path, bool Ok)> folders, ServerLog server,
        IEnumerable<string> clientProblems, IEnumerable<AppError> errors, string? mission, IEnumerable<Finding>? check)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"DayZ AIO {appVersion} debug report, {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"Windows {Environment.OSVersion.Version}");
        sb.AppendLine();
        sb.AppendLine("== Folders");
        foreach (var (name, path, ok) in folders) sb.AppendLine($"{name}: {(path ?? "(not set)")}{(ok ? "" : "  <- not found")}");
        sb.AppendLine();
        sb.AppendLine("== DayZ Server");
        sb.AppendLine($"Log: {server.File ?? "(none)"} {server.When:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Got to: {server.Stage}{(server.Loaded ? "" : " (the loot system never finished loading)")}");
        sb.AppendLine(server.Explanation);
        foreach (var h in server.Hints) sb.AppendLine("Hint: " + h);
        foreach (var c in server.CrashFiles) sb.AppendLine($"Crash file: {c.Name} ({c.When:yyyy-MM-dd HH:mm}, {c.Size / 1024} KB)");
        if (server.Problems.Count > 0) { sb.AppendLine("Problem lines:"); foreach (var l in server.Problems) sb.AppendLine("  " + l); }
        if (server.LastLines.Count > 0) { sb.AppendLine("Last lines:"); foreach (var l in server.LastLines) sb.AppendLine("  " + l); }
        sb.AppendLine();
        if (mission != null && check != null)
        {
            sb.AppendLine($"== Mission check: {mission}");
            foreach (var f in check) sb.AppendLine($"[{f.Kind}] {(f.File.Length > 0 ? f.File + ": " : "")}{f.Text}");
            sb.AppendLine();
        }
        var cp = clientProblems.ToList();
        if (cp.Count > 0) { sb.AppendLine("== DayZ (game) script log problems"); foreach (var l in cp.TakeLast(60)) sb.AppendLine("  " + l); sb.AppendLine(); }
        var er = errors.ToList();
        sb.AppendLine("== DayZ AIO errors (newest first)");
        if (er.Count == 0) sb.AppendLine("(none)");
        foreach (var e in er.Take(30)) sb.AppendLine($"{e.At}  {e.What}: {e.Message}{(e.Detail != null ? "  [" + e.Detail + "]" : "")}");
        return sb.ToString();
    }
}
