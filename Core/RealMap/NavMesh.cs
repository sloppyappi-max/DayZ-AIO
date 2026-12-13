using System.Net;
using System.Net.NetworkInformation;
using System.Text;

namespace DayZAIO.Core.RealMap;

/// <summary>
/// The parts of making a map's navigation mesh that don't need Windows: Bohemia's NavMeshGenerator (DayZ Tools) reads
/// the map from a running DayZ diag server that has the map and a completely empty mission loaded and was started with
/// -startNavmeshDataServer, which opens the data server on <see cref="DataServerPort"/> ("Generation → Connect Data
/// Server", OK, then "Generate", then "File → Save NavMesh"). This sets up that server: the empty mission, its config
/// and start line, and puts the saved .nm where the map's config looks for it.
/// </summary>
public static class NavMesh
{
    /// <summary>The server port while the navmesh is made (away from 2302, so a normal server can keep running).</summary>
    public const int Port = 2502;
    public const string DiagExe = "DayZDiag_x64.exe";

    /// <summary>
    /// Where DayZDiag's navmesh data server listens once the map has loaded (only with -startNavmeshDataServer).
    /// It serves one program at a time, so the app only looks at the list of open ports and never connects to it itself.
    /// </summary>
    public const int DataServerPort = 36533;

    /// <summary>Whether something on this PC listens on the data server's port.</summary>
    public static bool DataServerUp() => Listening(SafeListeners(), DataServerPort);

    /// <summary>Whether a program on this PC is connected to the data server (NavMeshGenerator, after Connect Data Server).</summary>
    public static bool DataServerInUse() => ConnectedTo(SafeConnections(), DataServerPort);

    public static bool Listening(IEnumerable<IPEndPoint> listeners, int port) => listeners.Any(l => l.Port == port);

    public static bool ConnectedTo(IEnumerable<TcpConnectionInformation> connections, int port) =>
        connections.Any(c => c.State == TcpState.Established && c.RemoteEndPoint.Port == port && IPAddress.IsLoopback(c.RemoteEndPoint.Address));

    private static IPEndPoint[] SafeListeners()
    {
        try { return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners(); }
        catch (NetworkInformationException) { return Array.Empty<IPEndPoint>(); }
    }

    private static TcpConnectionInformation[] SafeConnections()
    {
        try { return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections(); }
        catch (NetworkInformationException) { return Array.Empty<TcpConnectionInformation>(); }
    }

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

    /// <summary>What one navmesh run put in the game folder, each named for this run only, and the diag server's start line.</summary>
    public sealed record Setup(TempItems Items, string Mission, string Config, string Profile, string Args);

    /// <summary>
    /// Writes an empty mission (mpmissions\dzaio_nav_ID.name with an empty init.c), its server config and a profile
    /// folder into the game folder, where DayZDiag runs from. Nothing that is already there is changed.
    /// With the map's own mission (missionFrom), the empty mission is a copy of it with only init.c emptied: DayZDiag
    /// has been seen to close a few seconds after starting on a mission that has nothing but init.c.
    /// </summary>
    public static Setup Prepare(string gameDir, string mapName, string? missionFrom = null)
    {
        var t = new TempItems();
        var mission = MissionName(mapName, t.Id);
        var missions = t.EnsureFolder(Path.Combine(gameDir, "mpmissions"));
        var dir = t.NewFolder(missions, mission);
        if (missionFrom != null && Directory.Exists(missionFrom)) CopyMission(missionFrom, dir);
        File.WriteAllText(Path.Combine(dir, "init.c"), "// Made by DayZ AIO to generate the navigation mesh: a completely empty mission.\r\nvoid main()\r\n{\r\n}\r\n");
        var cfgName = $"dzaio_navmesh_{t.Id}.cfg";
        var cfg = new StringBuilder();
        cfg.Append("// Made by DayZ AIO while it makes the navigation mesh of ").Append(mapName).Append(". Removed when it's done.\r\n");
        cfg.Append("hostname = \"DayZ AIO navmesh\";\r\npassword = \"\";\r\npasswordAdmin = \"\";\r\nmaxPlayers = 1;\r\n");
        cfg.Append("verifySignatures = 2;\r\nforceSameBuild = 1;\r\ndisableVoN = 1;\r\nguaranteedUpdates = 1;\r\n");
        cfg.Append("loginQueueConcurrentPlayers = 1;\r\nloginQueueMaxPlayers = 1;\r\ninstanceId = 99;\r\nstorageAutoFix = 1;\r\n");
        cfg.Append("class Missions\r\n{\r\n\tclass DayZ\r\n\t{\r\n\t\ttemplate = \"").Append(mission).Append("\";\r\n\t};\r\n};\r\n");
        var config = t.NewFile(gameDir, cfgName, cfg.ToString());
        var profileName = $"dzaio_navmesh_{t.Id}";
        var profile = t.NewFolder(gameDir, profileName);
        var args = $"-server -startNavmeshDataServer -config={cfgName} -port={Port} \"-mod=@{mapName}\" -profiles={profileName} -dologs -adminlog -freezecheck";
        return new Setup(t, mission, config, profile, args);
    }

    /// <summary>The map's mission without its saved world (storage_*) or its init.c (the navmesh mission's own is empty).</summary>
    private static void CopyMission(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
        {
            var rel = Path.GetRelativePath(from, file);
            if (rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0].StartsWith("storage_", StringComparison.OrdinalIgnoreCase)) continue;
            if (rel.Equals("init.c", StringComparison.OrdinalIgnoreCase)) continue;
            var dest = Path.Combine(to, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, false);
        }
    }

    public static string MissionName(string mapName, string id) => $"dzaio_nav_{id}.{mapName.ToLowerInvariant()}";

    /// <summary>A navmesh smaller than this is a file that was never written (or is still being written).</summary>
    public const int MinSize = 64;

    /// <summary>
    /// The navigation mesh NavMeshGenerator saved since a time (UTC): the file the app asked it to save (expected) when
    /// it's there; else, in case the Save dialog went to another folder, the newest file with that same name (the map's
    /// name.nm, never any other .nm) in the folders the dialog usually opens, each looked through Depth folders down.
    /// Only a finished file: big enough and not open for writing any more (null while it's still being written).
    /// </summary>
    public static string? FindSaved(string expected, IEnumerable<(string Dir, int Depth)> folders, DateTime sinceUtc)
    {
        if (Saved(expected, sinceUtc)) return Finished(expected) ? expected : null;
        string? best = null; DateTime bestTime = sinceUtc;
        foreach (var (dir, depth) in folders.GroupBy(f => Path.GetFullPath(f.Dir), StringComparer.OrdinalIgnoreCase).Select(g => (g.Key, g.Max(f => f.Depth))))
        {
            if (!Directory.Exists(dir)) continue;
            var opts = new EnumerationOptions
            {
                RecurseSubdirectories = depth > 0, MaxRecursionDepth = Math.Max(0, depth), IgnoreInaccessible = true,
                // not ReparsePoint: OneDrive marks every file it syncs as one (Documents and Desktop often are); the
                // depth is small, and the old "My Music" style links in Documents are System ones
                AttributesToSkip = FileAttributes.System, MatchCasing = MatchCasing.CaseInsensitive,
            };
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir, Path.GetFileName(expected), opts))
                {
                    var fi = new FileInfo(f);
                    if (fi.Length >= MinSize && fi.LastWriteTimeUtc > bestTime) { best = f; bestTime = fi.LastWriteTimeUtc; }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return best != null && Finished(best) ? best : null;
    }

    private static bool Saved(string f, DateTime sinceUtc)
    {
        try { var fi = new FileInfo(f); return fi.Exists && fi.Length >= MinSize && fi.LastWriteTimeUtc > sinceUtc; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>Whether nothing is writing the file any more (it can be opened without letting others write).</summary>
    private static bool Finished(string f)
    {
        try { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>Puts a saved navmesh where the map's config looks for it: in the map's source and on the work drive.</summary>
    public static List<string> Install(string nmFile, string workDir, string mapName, string drive = MapPacker.WorkDrive)
    {
        var log = new List<string>();
        var fi = new FileInfo(nmFile);
        if (!fi.Exists || fi.Length < MinSize) throw new InvalidDataException($"{nmFile} is empty: NavMeshGenerator didn't save a navigation mesh.");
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
