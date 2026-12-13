using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DayZAIO.Core;

/// <summary>
/// The settings files of the server's mods: most mods keep them in the server's profile folder (profiles\ModName\…),
/// some in the mission (mpmissions\…\expansion\…). Also the mission's cfggameplay.json, DayZ's own gameplay settings.
/// Lists them by mod, reads them, checks them before saving and keeps a backup of every version it replaces.
/// </summary>
public static class ModSettings
{
    public const string Profiles = "profiles", Mission = "mission";
    public static readonly string[] Extensions = { ".json", ".xml", ".cfg", ".txt", ".ini", ".csv", ".yml", ".yaml" };
    public const long MaxSize = 8 * 1024 * 1024;

    /// <summary>Folders with logs, caches, saved players or secrets, not settings.</summary>
    private static readonly HashSet<string> SkipFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "BattlEye", "DataCache", "Users", "Logs", "Log", "LogFiles", "Backups", "Backup", "Storage", "CrashLogs", "Crashes", "Cache", "PlayerData", "Players", "Database", "db", "env",
    };

    /// <summary>The mission's own DayZ files: the other pages edit these (cfggameplay.json is listed on its own).</summary>
    private static readonly Regex VanillaMissionFile = new(
        @"^(cfg(economycore|environment|eventgroups|eventspawns|ignorelist|limitsdefinition|limitsdefinitionuser|playerspawnpoints|randompresets|spawnabletypes|undergroundtriggers|weather|effectarea)\.(xml|json)|mapgroup.*\.xml|mapcluster.*\.xml|init\.c|areaflags\.map|globals_changes\.xml|events_changes\.xml)$",
        RegexOptions.IgnoreCase);

    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "dayz", "mod", "mods", "server", "client", "core", "the", "settings", "setting", "config", "configs", "and", "for", "edition", "pack", "data", "files", "profile",
    };

    public sealed record FileItem(string Rel, string Name, long Size, DateTime Changed, string Kind);
    public sealed record Group(string Id, string Label, string Root, string Folder, string? Mod, List<FileItem> Files);

    public static string KindOf(string file) => Path.GetExtension(file).TrimStart('.').ToLowerInvariant() switch
    {
        "json" => "json", "xml" => "xml", "yml" or "yaml" => "yaml", var e => e,
    };

    private static bool Listed(FileInfo f) =>
        Extensions.Contains(f.Extension, StringComparer.OrdinalIgnoreCase) && f.Length <= MaxSize && !f.Name.StartsWith("dzmm_", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<FileInfo> Files(string dir, int depth)
    {
        if (depth > 6 || !Directory.Exists(dir)) yield break;
        FileInfo[] files; DirectoryInfo[] subs;
        try { var di = new DirectoryInfo(dir); files = di.GetFiles(); subs = di.GetDirectories(); }
        catch (IOException) { yield break; }
        catch (UnauthorizedAccessException) { yield break; }
        foreach (var f in files.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)) if (Listed(f)) yield return f;
        foreach (var d in subs.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (SkipFolders.Contains(d.Name) || d.Name.StartsWith("dzmm_", StringComparison.OrdinalIgnoreCase) || d.Name.StartsWith('.')) continue;
            if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            foreach (var f in Files(d.FullName, depth + 1)) yield return f;
        }
    }

    /// <summary>
    /// The settings files in a profile folder (one group per top folder, which is normally one mod) and a mission
    /// (cfggameplay.json, and every folder a mod added). mods: the mod folder names (@Name), to say which mod a group belongs to.
    /// </summary>
    public static List<Group> Find(string? profilesDir, string? missionDir, IReadOnlyList<string> mods, int maxFiles = 3000)
    {
        var groups = new List<Group>();
        int count = 0;
        FileItem Item(string root, FileInfo f) => new(Path.GetRelativePath(root, f.FullName).Replace('\\', '/'), f.Name, f.Length, f.LastWriteTime, KindOf(f.Name));

        if (missionDir != null && Directory.Exists(missionDir))
        {
            var gameplay = new FileInfo(Path.Combine(missionDir, "cfggameplay.json"));
            if (gameplay.Exists)
                groups.Add(new Group("mission:cfggameplay", "DayZ gameplay (cfggameplay.json)", Mission, "", null, new List<FileItem> { Item(missionDir, gameplay) }));
            var loose = new DirectoryInfo(missionDir).GetFiles().Where(f => Listed(f) && !VanillaMissionFile.IsMatch(f.Name) && !f.Name.Equals("cfggameplay.json", StringComparison.OrdinalIgnoreCase)).ToList();
            if (loose.Count > 0)
                groups.Add(new Group("mission:", "Other files in the mission", Mission, "", null, loose.Select(f => Item(missionDir, f)).ToList()));
            foreach (var d in new DirectoryInfo(missionDir).GetDirectories().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (SkipFolders.Contains(d.Name) || d.Name.StartsWith("storage_", StringComparison.OrdinalIgnoreCase) || d.Name.StartsWith("dzmm_", StringComparison.OrdinalIgnoreCase)) continue;
                var files = Files(d.FullName, 1).Take(Math.Max(0, maxFiles - count)).Select(f => Item(missionDir, f)).ToList();
                count += files.Count;
                if (files.Count > 0) groups.Add(new Group("mission:" + d.Name, $"{d.Name} (in the mission)", Mission, d.Name, Match(d.Name, mods), files));
            }
        }
        if (profilesDir != null && Directory.Exists(profilesDir))
        {
            var root = new DirectoryInfo(profilesDir);
            var loose = root.GetFiles().Where(Listed).ToList();
            foreach (var d in root.GetDirectories().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                if (SkipFolders.Contains(d.Name) || d.Name.StartsWith("dzmm_", StringComparison.OrdinalIgnoreCase) || d.Name.StartsWith('.')) continue;
                var files = Files(d.FullName, 1).Take(Math.Max(0, maxFiles - count)).Select(f => Item(profilesDir, f)).ToList();
                count += files.Count;
                if (files.Count > 0) groups.Add(new Group("profiles:" + d.Name, d.Name, Profiles, d.Name, Match(d.Name, mods), files));
            }
            if (loose.Count > 0) groups.Add(new Group("profiles:", "Loose files in the profile folder", Profiles, "", null, loose.Select(f => Item(profilesDir, f)).ToList()));
        }
        return groups;
    }

    /// <summary>The words of a name: "@DayZ-Expansion-Core" → expansion; "VPPAdminTools" → vpp, admin, tools.</summary>
    public static List<string> Words(string name)
    {
        var spaced = Regex.Replace(name.TrimStart('@'), "([a-z0-9])([A-Z])", "$1 $2");
        spaced = Regex.Replace(spaced, "([A-Z]+)([A-Z][a-z])", "$1 $2");
        return Regex.Split(spaced.ToLowerInvariant(), "[^a-z0-9]+").Where(w => w.Length > 0 && !StopWords.Contains(w)).ToList();
    }

    /// <summary>The mod a settings folder most likely belongs to, or null.</summary>
    public static string? Match(string folder, IReadOnlyList<string> mods)
    {
        string Squash(string s) => Regex.Replace(s.TrimStart('@').ToLowerInvariant(), "[^a-z0-9]", "");
        var f = Squash(folder);
        var fw = Words(folder);
        string? best = null; int bestScore = 0;
        foreach (var m in mods)
        {
            var sm = Squash(m);
            int score = sm == f ? 100 : 0;
            if (score == 0 && f.Length >= 4 && sm.Contains(f)) score = 50;
            if (score == 0) score = Words(m).Intersect(fw).Where(w => w.Length >= 4 || fw.Count == 1).Sum(w => w.Length);
            if (score > bestScore) { best = m; bestScore = score; }
        }
        return bestScore >= 4 ? best : null;
    }

    /// <summary>The full path of a listed file, refusing anything outside the root or of another kind.</summary>
    public static string Resolve(string rootDir, string rel)
    {
        if (string.IsNullOrWhiteSpace(rel) || rel.Contains('\0') || Path.IsPathRooted(rel)) throw new ArgumentException("That isn't a settings file.");
        var root = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("That file is outside the server's settings folders.");
        if (!Extensions.Contains(Path.GetExtension(full), StringComparer.OrdinalIgnoreCase)) throw new ArgumentException("Only settings files (.json, .xml, .cfg, .txt, .ini…) can be opened here.");
        return full;
    }

    /// <summary>Null when the text is fine for its kind; otherwise what is wrong (with the line).</summary>
    public static string? Problem(string kind, string text)
    {
        try
        {
            if (kind == "json") { using var _ = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow }); }
            else if (kind == "xml") XDocument.Parse(text);
            return null;
        }
        catch (JsonException e) { return $"It isn't valid JSON (line {(e.LineNumber ?? 0) + 1}): {e.Message.Split(" Path:")[0].Split(" LineNumber:")[0]}"; }
        catch (System.Xml.XmlException e) { return $"It isn't valid XML (line {e.LineNumber}): {e.Message}"; }
    }

    /// <summary>
    /// The backup folder name of one settings folder: its kind and a short code of its full path, so two servers or
    /// two missions never share backups ("mission-dayzOffline.enoch-1a2b3c4d"). Undo then only puts back a file's own versions.
    /// </summary>
    public static string BackupKey(string root, string dir)
    {
        var full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var code = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(full.ToLowerInvariant())))[..8].ToLowerInvariant();
        var name = root == Mission ? Regex.Replace(Path.GetFileName(full), @"[^\w.-]", "_") + "-" : "";
        return $"{root}-{name}{code}";
    }

    /// <summary>Where the backups of one file go: backupsDir\key\rel.</summary>
    public static string BackupFolder(string backupsDir, string root, string rel) =>
        Path.Combine(backupsDir, root, Path.GetDirectoryName(rel.Replace('/', Path.DirectorySeparatorChar)) ?? "");

    /// <summary>The backups of a file, newest first (only its own: "a.json" doesn't pick up those of "a.json.old.json").</summary>
    public static List<string> Backups(string backupsDir, string root, string rel)
    {
        var dir = BackupFolder(backupsDir, root, rel);
        if (!Directory.Exists(dir)) return new List<string>();
        var name = Path.GetFileName(rel);
        var own = new Regex("^" + Regex.Escape(name) + @"\.\d{8}-\d{6}-\d{3}\.bak$", RegexOptions.IgnoreCase);
        return Directory.GetFiles(dir, name + ".*.bak").Where(f => own.IsMatch(Path.GetFileName(f)))
            .OrderByDescending(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>A settings file's text and how it is stored (see Decode).</summary>
    public static (string Text, Encoding Encoding) ReadText(string file) => Decode(File.ReadAllBytes(file));

    /// <summary>
    /// Text from a file's bytes, and the encoding to save it back with: UTF-8 (with a byte order mark only if it had one),
    /// UTF-16 when it starts with that mark, and otherwise (an old Windows code page) Latin-1, which gives back every byte
    /// that wasn't changed exactly, so accented letters in such files aren't lost by saving.
    /// </summary>
    public static (string Text, Encoding Encoding) Decode(byte[] b)
    {
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return (new UTF8Encoding(false).GetString(b, 3, b.Length - 3), new UTF8Encoding(true));
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return (Encoding.Unicode.GetString(b, 2, b.Length - 2), new UnicodeEncoding(false, true));
        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return (Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2), new UnicodeEncoding(true, true));
        try { return (new UTF8Encoding(false, true).GetString(b), new UTF8Encoding(false)); }
        catch (DecoderFallbackException) { return (Encoding.Latin1.GetString(b), Encoding.Latin1); }
    }

    /// <summary>True for a file kept in an old Windows code page (read as Latin-1).</summary>
    public static bool IsOldCodePage(Encoding e) => e.CodePage == Encoding.Latin1.CodePage;

    /// <summary>Saves a settings file after checking it; the old version goes to the backups first (the last 20 are kept).</summary>
    public static string Save(string file, string text, string backupsDir, string root, string rel)
    {
        var kind = KindOf(file);
        if (Problem(kind, text) is string why) throw new InvalidDataException(why + " Nothing was saved.");
        string? backup = null;
        Encoding encoding = new UTF8Encoding(false);
        if (File.Exists(file))
        {
            var old = File.ReadAllBytes(file);
            encoding = Decode(old).Encoding;
            var dir = BackupFolder(backupsDir, root, rel);
            Directory.CreateDirectory(dir);
            backup = Path.Combine(dir, $"{Path.GetFileName(rel)}.{DateTime.Now:yyyyMMdd-HHmmss-fff}.bak");
            File.WriteAllBytes(backup, old);
            foreach (var extra in Backups(backupsDir, root, rel).Skip(20)) File.Delete(extra);
        }
        // stored the way the file was (a byte order mark only if it had one)
        var tmp = file + ".dzmm-tmp";
        File.WriteAllText(tmp, text, encoding);
        File.Move(tmp, file, true);
        return backup ?? "";
    }

    /// <summary>Puts the newest backup back. Returns its text.</summary>
    public static string Restore(string file, string backupsDir, string root, string rel)
    {
        var last = Backups(backupsDir, root, rel).FirstOrDefault() ?? throw new FileNotFoundException("There's no backup of this file yet: one is made each time you save it here.");
        var bytes = File.ReadAllBytes(last);
        File.WriteAllBytes(file, bytes);
        File.Delete(last);
        return ReadText(file).Text;
    }
}
