using System.IO;
using System.Text.Json;
using DayZAIO.Core;

namespace DayZAIO.Desktop;

/// <summary>
/// modsettings.*: the settings files of the server's mods (profiles\…, and the mission's mod folders and
/// cfggameplay.json). The page edits them; saving checks the file and keeps a backup of the old one.
/// </summary>
internal sealed partial class Bridge
{
    private static string SettingsBackups => Path.Combine(AppSettings.DefaultFolder, "settings backups");

    private (string Server, string Profiles, string? Mission) SettingsRoots()
    {
        var server = RequireServer();
        var mission = _settings.Mission;
        var missionDir = !string.IsNullOrWhiteSpace(mission) && mission.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && !mission.Contains("..")
            ? Path.Combine(server, "mpmissions", mission) : null;
        return (server, Path.Combine(server, "profiles"), missionDir != null && Directory.Exists(missionDir) ? missionDir : null);
    }

    private (string File, string Key, string Rel) SettingsFileArg(JsonElement a)
    {
        var (_, profiles, mission) = SettingsRoots();
        var root = Str(a, "root") ?? "";
        var rel = Str(a, "rel") ?? "";
        var dir = root switch
        {
            ModSettings.Profiles => profiles,
            ModSettings.Mission => mission ?? throw new InvalidOperationException("Pick your server's mission on the Test in DayZ page first."),
            _ => throw new ArgumentException("That isn't a settings file."),
        };
        // backups are kept per folder (this server's profiles, this mission), so Undo never puts back another one's file
        return (ModSettings.Resolve(dir, rel), ModSettings.BackupKey(root, dir), rel);
    }

    private void RequireServerStopped(string server)
    {
        if (ServerProcesses(server).Count > 0)
            throw new InvalidOperationException("Stop your DayZ Server first. Mods write their settings files when the server starts and stops, which would undo your changes.");
    }

    private async Task<object?> HandleModSettings(string cmd, JsonElement a)
    {
        switch (cmd)
        {
            case "modsettings.list":
            {
                var (server, profiles, mission) = SettingsRoots();
                var mods = a.ValueKind == JsonValueKind.Object && a.TryGetProperty("mods", out var m) && m.ValueKind == JsonValueKind.Array
                    ? m.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : new List<string>();
                var groups = await Task.Run(() => ModSettings.Find(profiles, mission, mods));
                return new
                {
                    profiles, profilesFound = Directory.Exists(profiles),
                    mission = _settings.Mission, missionDir = mission,
                    serverRunning = ServerProcesses(server).Count > 0,
                    groups,
                };
            }
            case "modsettings.read":
            {
                var (file, key, rel) = SettingsFileArg(a);
                if (!File.Exists(file)) throw new FileNotFoundException("That file isn't there any more. Click Look again.", file);
                var fi = new FileInfo(file);
                if (fi.Length > ModSettings.MaxSize) throw new InvalidDataException("That file is too big to edit here.");
                var (text, encoding) = await Task.Run(() => ModSettings.ReadText(file));
                return new
                {
                    text, kind = ModSettings.KindOf(file), size = fi.Length, changed = fi.LastWriteTime, path = file,
                    backups = ModSettings.Backups(SettingsBackups, key, rel).Count,
                    note = ModSettings.IsOldCodePage(encoding)
                        ? "This file is saved in an old Windows text format, so letters with accents may look odd here. Saving keeps the ones you don't change exactly as they were; type new text in plain English letters."
                        : "",
                };
            }
            case "modsettings.save":
            {
                var (file, key, rel) = SettingsFileArg(a);
                RequireServerStopped(SettingsRoots().Server);
                var text = Str(a, "text") ?? throw new ArgumentException("Nothing to save.");
                var backup = await Task.Run(() => ModSettings.Save(file, text, SettingsBackups, key, rel));
                return new
                {
                    log = new[] { $"Saved {Path.GetFileName(file)}." + (backup.Length > 0 ? " The old version is kept: \"Undo my last save\" puts it back." : ""), "Start the server for the mod to use it." },
                    changed = File.GetLastWriteTime(file),
                    backups = ModSettings.Backups(SettingsBackups, key, rel).Count,
                };
            }
            case "modsettings.undo":
            {
                var (file, key, rel) = SettingsFileArg(a);
                RequireServerStopped(SettingsRoots().Server);
                var text = await Task.Run(() => ModSettings.Restore(file, SettingsBackups, key, rel));
                return new
                {
                    text, log = new[] { $"Put back {Path.GetFileName(file)} as it was before your last save here." },
                    changed = File.GetLastWriteTime(file),
                    backups = ModSettings.Backups(SettingsBackups, key, rel).Count,
                };
            }
            default:
                throw new ArgumentException($"Unknown command: {cmd}");
        }
    }
}
