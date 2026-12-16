using System.IO;
using System.Text.Json;
using DayZAIO.Core;
using DayZAIO.Core.RealMap;
using Microsoft.Win32;

namespace DayZAIO.Desktop;

/// <summary>
/// The "Files on this PC" page: everything DayZ AIO keeps or put on the PC, where it is and how big, a check of each
/// mod it installed against its build, the clean-ups, removing an old build or an old copy of a mod, and a copy of
/// the signing keys. When the app starts it tidies its own leftovers by itself (see <see cref="AppFiles.AutoTidy"/>).
/// </summary>
internal sealed partial class Bridge
{
    private AppFiles.Where FileWhere() => new(
        _settings.EffectiveOutputDir, AppSettings.DefaultFolder, App.LocalDir, Path.GetTempPath(),
        SteamLocator.IsServerDir(_settings.ServerDir) ? _settings.ServerDir : null,
        SteamLocator.IsGameDir(_settings.DayZDir) ? _settings.DayZDir : null,
        Directory.Exists(MapPacker.WorkDrive) ? MapPacker.WorkDrive : null);

    private async Task<object?> HandleFiles(string cmd, JsonElement a)
    {
        switch (cmd)
        {
            case "files.scan":
                return await Task.Run(FilesReport);
            case "files.clean":
            {
                var id = Str(a, "id") ?? throw new ArgumentException("Which clean-up?");
                RequireNoJob();
                var log = await Task.Run(() =>
                {
                    var tidies = AppFiles.Scan(FileWhere()).Tidies;
                    var list = id == "all" ? tidies.Where(t => t.Id is AppFiles.Leftovers or AppFiles.OldBackups or AppFiles.OldLogs).ToList()
                        : tidies.Where(t => t.Id == id).ToList();
                    if (list.Count == 0) throw new ArgumentException("Unknown clean-up.");
                    return list.SelectMany(AppFiles.Clean).ToList();
                });
                return new { log, report = await Task.Run(FilesReport) };
            }
            case "files.remove":
            {
                var path = Str(a, "path") ?? throw new ArgumentException("What should be removed?");
                RequireNoJob();
                var log = await Task.Run(() =>
                {
                    // only something the page lists as removable, found again now
                    var item = AppFiles.Scan(FileWhere()).Places.SelectMany(p => p.Items)
                        .FirstOrDefault(i => i.Removable && string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidOperationException("That can't be removed from here (it isn't there any more, or DayZ AIO didn't make it).");
                    if (item.Kind == "report") File.Delete(item.Path);
                    else SafeFiles.DeleteFolder(item.Path, $"{item.Name} wasn't removed because a program has one of its files open. Close DayZ, DayZ Server or DayZ Tools (and any window showing that folder), then try again.");
                    return new List<string> { $"Removed {item.Name} ({AppFiles.FormatSize(item.Size)})." };
                });
                return new { log, report = await Task.Run(FilesReport) };
            }
            case "files.backupKeys":
            {
                var dlg = new OpenFolderDialog { Title = "Where should the copy of your signing keys go? (a USB stick or cloud folder is best)" };
                if (dlg.ShowDialog(_win) != true) return null;
                var dest = await Task.Run(() => AppFiles.BackupKeys(SigningKeys.Folder, dlg.FolderName));
                _settings.KeysBackedUp = DateTime.Now;
                TrySaveSettings();
                return new { log = new[] { $"Copied your signing keys to {dest}." }, dest, report = await Task.Run(FilesReport) };
            }
            default:
                throw new ArgumentException($"Unknown command: {cmd}");
        }
    }

    /// <summary>Nothing may be cleaned or removed while a job (making or packing a map, a scan, Repair map) has files out.</summary>
    private void RequireNoJob()
    {
        if (_mapJob != null) throw new InvalidOperationException($"The map maker is busy ({_mapJobName}). Wait for it to finish first.");
        if (_findJob != null) throw new InvalidOperationException("Repair map is busy on the Debug page. Wait for it to finish first.");
    }

    private object FilesReport()
    {
        var w = FileWhere();
        var r = AppFiles.Scan(w);
        var keysChanged = AppFiles.KeysChanged(SigningKeys.Folder);
        return new
        {
            places = r.Places.Select(p => new
            {
                p.Id, p.Title, p.Path, p.What, p.Found, p.Size,
                items = p.Items.Select(i => new { i.Name, i.Path, i.Kind, i.What, i.Size, i.Count, changed = i.Changed?.ToString("d MMM yyyy, HH:mm"), i.State, i.Note, i.Removable, i.Files }),
            }),
            tidies = r.Tidies.Select(t => new
            {
                t.Id, t.Title, t.What, t.Safe, t.Size, count = t.Paths.Count,
                paths = t.Paths.Take(30).Select(p => Shorten(p, w)),
            }),
            keys = new
            {
                folder = SigningKeys.Folder,
                count = keysChanged == null ? 0 : Directory.GetFiles(SigningKeys.Folder, "*.biprivatekey").Length,
                backedUp = _settings.KeysBackedUp?.ToString("d MMM yyyy"),
                needsCopy = keysChanged != null && (_settings.KeysBackedUp == null || keysChanged > _settings.KeysBackedUp),
            },
            associated = IsAssociated(),
            total = r.Places.Sum(p => p.Size),
        };
    }

    /// <summary>A path as the page shows it: from the folder it's in (the server folder, the temp folder...).</summary>
    private static string Shorten(string path, AppFiles.Where w)
    {
        foreach (var (root, label) in new[] { (w.ServerDir, "DayZ Server"), (w.GameDir, "DayZ"), (w.OutputDir, "DayZ AIO"), (w.AppData, "AppData"), (w.LocalData, "LocalAppData"), (w.TempDir, "Temp") })
            if (root != null && path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return label + "\\" + Path.GetRelativePath(root, path);
        return path;
    }

    /// <summary>The app's own tidying when it starts: leftovers of stopped jobs (a day old) and old backups of server files.</summary>
    private List<string> AutoTidyFiles()
    {
        try { return AppFiles.AutoTidy(FileWhere()); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new(); }
    }
}
