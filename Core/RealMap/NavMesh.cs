using System.Text;

namespace DayZModMaker.Core.RealMap;

/// <summary>
/// The parts of making a map's navigation mesh that don't need Windows: Bohemia's NavMeshGenerator (DayZ Tools) reads
/// the map from a running DayZ diag server that has the map and a completely empty mission loaded
/// ("Generation → Connect Data Server", then "Generate", then "File → Save NavMesh"). This sets up that server: the
/// empty mission, its config and start line, and puts the saved .nm where the map's config looks for it.
/// </summary>
public static class NavMesh
{
    /// <summary>The server port while the navmesh is made (away from 2302, so a normal server can keep running).</summary>
    public const int Port = 2502;
    public const string ConfigFile = "dzmm_navmesh.cfg";
    public const string ProfilesFolder = "dzmm_navmesh_profile";
    public const string DiagExe = "DayZDiag_x64.exe";

    public static string MissionName(string mapName) => "empty." + mapName.ToLowerInvariant();

    /// <summary>Where the map's config (CfgWorlds → Navmesh) looks for the navmesh, inside the map's own folder.</summary>
    public static string FileName(string mapName) => mapName.ToLowerInvariant() + ".nm";
    public static string InSource(string workDir, string mapName) => Path.Combine(workDir, "source", mapName, "navmesh", FileName(mapName));
    public static string OnWorkDrive(string mapName, string drive = MapPacker.WorkDrive) => Path.Combine(drive, mapName, "navmesh", FileName(mapName));

    /// <summary>NavMeshGenerator in a DayZ Tools folder, or null.</summary>
    public static string? FindGenerator(string? toolsDir)
    {
        if (toolsDir == null || !Directory.Exists(toolsDir)) return null;
        foreach (var known in new[] { Path.Combine("Bin", "NavMeshGenerator", "NavMeshGenerator.exe"), Path.Combine("Bin", "NavMeshGen", "NavMeshGenerator.exe") })
        {
            var p = Path.Combine(toolsDir, known);
            if (File.Exists(p)) return p;
        }
        try
        {
            var bin = Path.Combine(toolsDir, "Bin");
            if (!Directory.Exists(bin)) return null;
            return Directory.EnumerateFiles(bin, "NavMesh*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true })
                .OrderBy(f => f.Length).FirstOrDefault();
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    /// <summary>DayZ's diagnostic build in the game folder (it can run as a server), or null.</summary>
    public static string? FindDiag(string? gameDir)
    {
        if (gameDir == null) return null;
        var p = Path.Combine(gameDir, DiagExe);
        return File.Exists(p) ? p : null;
    }

    /// <summary>
    /// Writes the empty mission (mpmissions\empty.name with an empty init.c) and its server config into the game folder,
    /// where DayZDiag runs from. Returns the config's file name.
    /// </summary>
    public static string Prepare(string gameDir, string mapName)
    {
        var mission = Path.Combine(gameDir, "mpmissions", MissionName(mapName));
        if (Directory.Exists(mission)) Directory.Delete(mission, true);
        Directory.CreateDirectory(mission);
        File.WriteAllText(Path.Combine(mission, "init.c"), "// Made by DayZ Mod Maker to generate the navigation mesh: a completely empty mission.\r\nvoid main()\r\n{\r\n}\r\n");
        var cfg = new StringBuilder();
        cfg.Append("// Made by DayZ Mod Maker while it makes the navigation mesh of ").Append(mapName).Append(". Removed when it's done.\r\n");
        cfg.Append("hostname = \"DayZ Mod Maker navmesh\";\r\npassword = \"\";\r\npasswordAdmin = \"\";\r\nmaxPlayers = 1;\r\n");
        cfg.Append("verifySignatures = 2;\r\nforceSameBuild = 1;\r\ndisableVoN = 1;\r\nguaranteedUpdates = 1;\r\n");
        cfg.Append("loginQueueConcurrentPlayers = 1;\r\nloginQueueMaxPlayers = 1;\r\ninstanceId = 99;\r\nstorageAutoFix = 1;\r\n");
        cfg.Append("class Missions\r\n{\r\n\tclass DayZ\r\n\t{\r\n\t\ttemplate = \"").Append(MissionName(mapName)).Append("\";\r\n\t};\r\n};\r\n");
        File.WriteAllText(Path.Combine(gameDir, ConfigFile), cfg.ToString());
        return ConfigFile;
    }

    /// <summary>The diag server's start line: the map's mod, the empty mission's config, its own port and profile.</summary>
    public static string ServerArgs(string mapName) =>
        $"-server -config={ConfigFile} -port={Port} \"-mod=@{mapName}\" -profiles={ProfilesFolder} -dologs -adminlog -freezecheck";

    /// <summary>Removes the empty mission, the config and the profile again.</summary>
    public static void Clean(string gameDir, string mapName)
    {
        foreach (var d in new[] { Path.Combine(gameDir, "mpmissions", MissionName(mapName)), Path.Combine(gameDir, ProfilesFolder) })
            try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        try { File.Delete(Path.Combine(gameDir, ConfigFile)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        var missions = Path.Combine(gameDir, "mpmissions");
        try { if (Directory.Exists(missions) && !Directory.EnumerateFileSystemEntries(missions).Any()) Directory.Delete(missions); } catch (IOException) { }
    }

    /// <summary>The newest .nm file saved in any of these folders since a time (a finished one: not still growing).</summary>
    public static string? FindSaved(IEnumerable<string> folders, DateTime since)
    {
        string? best = null; DateTime bestTime = since;
        foreach (var dir in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(dir)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir, "*.nm", new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = true }).ToList(); }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            foreach (var f in files)
            {
                var fi = new FileInfo(f);
                if (fi.Length > 0 && fi.LastWriteTime > bestTime) { best = f; bestTime = fi.LastWriteTime; }
            }
        }
        return best;
    }

    /// <summary>Puts a saved navmesh where the map's config looks for it: in the map's source and on the work drive.</summary>
    public static List<string> Install(string nmFile, string workDir, string mapName, string drive = MapPacker.WorkDrive)
    {
        var log = new List<string>();
        var fi = new FileInfo(nmFile);
        if (!fi.Exists || fi.Length < 64) throw new InvalidDataException($"{nmFile} is empty: NavMeshGenerator didn't save a navigation mesh.");
        var dest = InSource(workDir, mapName);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        if (!string.Equals(Path.GetFullPath(nmFile), Path.GetFullPath(dest), StringComparison.OrdinalIgnoreCase)) File.Copy(nmFile, dest, true);
        log.Add($"Navigation mesh ({fi.Length / 1048576.0:0.0} MB) saved in the map as {mapName}\\navmesh\\{FileName(mapName)}.");
        var onP = OnWorkDrive(mapName, drive);
        if (Directory.Exists(Path.Combine(drive, mapName)) && !string.Equals(Path.GetFullPath(nmFile), Path.GetFullPath(onP), StringComparison.OrdinalIgnoreCase))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(onP)!);
            File.Copy(nmFile, onP, true);
        }
        return log;
    }
}
