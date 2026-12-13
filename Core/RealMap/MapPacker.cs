namespace DayZAIO.Core.RealMap;

/// <summary>
/// Turns a written map into a DayZ mod with Bohemia's DayZ Tools: ImageToPAA for the textures, then Addon Builder,
/// which binarizes the world file and packs everything into @Name\addons\Name.pbo. Addon Builder needs the work drive
/// (P:) with DayZ's game data extracted, because binarizing a world reads every model placed on it.
/// </summary>
public static class MapPacker
{
    public const string WorkDrive = @"P:\";
    /// <summary>Marks a source folder as one this app wrote, so a folder of the same name on P: is only replaced if it is ours.</summary>
    public const string Marker = "dzmm_map.txt";

    public static string AddonBuilder(string toolsDir) => Path.Combine(toolsDir, "Bin", "AddonBuilder", "AddonBuilder.exe");

    /// <summary>Null when P: is mounted with DayZ's data extracted; otherwise what is missing.</summary>
    public static string? WorkDriveProblem(string drive = WorkDrive)
    {
        if (!Directory.Exists(drive))
            return "The P: work drive isn't mounted. Open DayZ Tools, mount the work drive (P:) and extract the game data, then try again.";
        if (!Directory.Exists(Path.Combine(drive, "DZ", "structures")) || !Directory.Exists(Path.Combine(drive, "DZ", "plants")))
            return "P: is mounted but DayZ's game data isn't on it (P:\\DZ\\structures is missing). In DayZ Tools, use \"Extract Game Data\", then try again.";
        return null;
    }

    /// <summary>Converts every PNG texture of the map to the .paa its materials use (several at once).</summary>
    public static int ConvertTextures(DayZTools tools, string workDir, IReadOnlyList<TerrainWriter.Texture> textures, IProgress<Progress>? progress, CancellationToken ct)
    {
        if (!File.Exists(tools.ImageToPaa)) throw new FileNotFoundException("ImageToPAA was not found. Is DayZ Tools installed?", tools.ImageToPaa);
        int done = 0;
        var errors = new List<string>();
        Parallel.ForEach(textures, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6), CancellationToken = ct }, t =>
        {
            var dest = Path.Combine(workDir, "source", t.Paa);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            var tmp = Path.ChangeExtension(t.Png, ".paa");
            if (File.Exists(tmp)) File.Delete(tmp);
            var (code, output) = DayZTools.Run(tools.ImageToPaa, $"{DayZTools.Quote(t.Png)} {DayZTools.Quote(tmp)}", Path.GetDirectoryName(t.Png)!, 300_000);
            if (!File.Exists(tmp)) { lock (errors) errors.Add($"{Path.GetFileName(t.Png)}: {(output.Length > 0 ? output : "exit code " + code)}"); return; }
            File.Move(tmp, dest, true);
            int d = Interlocked.Increment(ref done);
            progress?.Report(new Progress("pack", 0.02 + 0.45 * d / textures.Count, $"Converting textures to .paa with ImageToPAA: {d} of {textures.Count} ({Path.GetFileName(t.Paa)})"));
        });
        if (errors.Count > 0) throw new InvalidOperationException($"ImageToPAA could not convert {errors.Count} texture(s). First: {errors[0]}");
        return done;
    }

    /// <summary>
    /// Copies the map's source to P:\Name and packs it with Addon Builder into workDir\@Name\addons. Returns what it did.
    /// </summary>
    public static List<string> Pack(string toolsDir, string workDir, string name, IProgress<Progress>? progress, CancellationToken ct, string drive = WorkDrive)
    {
        var log = new List<string>();
        var builder = AddonBuilder(toolsDir);
        if (!File.Exists(builder)) throw new FileNotFoundException("Addon Builder was not found. Is DayZ Tools installed?", builder);
        if (WorkDriveProblem(drive) is string why) throw new InvalidOperationException(why);
        var source = Path.Combine(workDir, "source", name);
        if (!File.Exists(Path.Combine(source, "config.cpp"))) throw new FileNotFoundException("Make the map first: its source folder is missing.", source);

        // the source on the work drive, where binarizing finds it and DayZ's own files
        progress?.Report(new Progress("pack", 0.5, $"Copying the map's files to the work drive ({drive}{name}) for Addon Builder"));
        var onP = Path.Combine(drive, name);
        if (Directory.Exists(onP))
        {
            if (!File.Exists(Path.Combine(onP, Marker)))
                throw new InvalidOperationException($"{onP} already has files that this app didn't make. Give the map another name, or move that folder away.");
            // keep a navigation mesh made on the work drive
            var nm = Path.Combine(onP, "navmesh", name.ToLowerInvariant() + ".nm");
            var mine = Path.Combine(source, "navmesh", name.ToLowerInvariant() + ".nm");
            if (File.Exists(nm) && !File.Exists(mine)) { Directory.CreateDirectory(Path.GetDirectoryName(mine)!); File.Copy(nm, mine); log.Add("Kept the navigation mesh from the work drive."); }
            SafeFiles.DeleteFolder(onP, $"{onP} is in use, so it was left as it was. Close Terrain Builder, Buldozer, Addon Builder or NavMeshGenerator (and any window showing that folder), then pack again.");
        }
        ModFiles.CopyDirectory(source, onP);
        log.Add($"Copied the map's files to {onP}.");
        ct.ThrowIfCancellationRequested();

        var addons = Path.Combine(workDir, "@" + name, "addons");
        Directory.CreateDirectory(addons);
        var pbo = Path.Combine(addons, name + ".pbo");
        if (File.Exists(pbo)) File.Delete(pbo);
        var temp = Path.Combine(workDir, "temp");
        Directory.CreateDirectory(temp);
        var include = Path.Combine(workDir, "include.txt");
        File.WriteAllText(include, "*.paa;*.nm;*.txt;*.xml;*.json");
        var args = $"{DayZTools.Quote(onP)} {DayZTools.Quote(addons)} -clear -project={drive} -prefix={name} -temp={DayZTools.Quote(temp)} -include={DayZTools.Quote(include)}";
        int code; string output;
        // Addon Builder says nothing until it's done: show how long it has been at it and how much it has written
        var sw = System.Diagnostics.Stopwatch.StartNew();
        void Tick(object? _)
        {
            long bytes = FolderBytes(temp) + (File.Exists(pbo) ? new FileInfo(pbo).Length : 0);
            var t = sw.Elapsed;
            var clock = t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
            progress?.Report(new Progress("pack", 0.55 + 0.33 * (1 - Math.Exp(-t.TotalMinutes / 20)),
                $"Addon Builder is binarizing the world and packing {name}.pbo: {clock} so far, {bytes / 1048576.0:F0} MB written. Big maps can take an hour; it shows nothing until it's done."));
        }
        Tick(null);
        using (new Timer(Tick, null, 2000, 2000))
        {
            try { (code, output) = DayZTools.Run(builder, args, Path.GetDirectoryName(builder)!, 3 * 60 * 60_000); }
            finally { SafeFiles.TryDeleteFolder(temp); } // Addon Builder's binarized copies: gigabytes for big maps
        }
        File.WriteAllText(Path.Combine(workDir, "addonbuilder.log"), output);
        // Addon Builder's exit code doesn't say much: the packed file does
        if (!File.Exists(pbo) || new FileInfo(pbo).Length < 1024)
        {
            var tail = string.Join(" ", output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).TakeLast(6));
            throw new InvalidOperationException($"Addon Builder did not make {name}.pbo (exit code {code}). Its log is in {Path.Combine(workDir, "addonbuilder.log")}. Last lines: {tail}");
        }
        log.Add($"Packed {name}.pbo ({new FileInfo(pbo).Length / 1048576.0:F0} MB) with Addon Builder.");
        progress?.Report(new Progress("pack", 0.9, $"Packed {name}.pbo ({new FileInfo(pbo).Length / 1048576.0:F0} MB) in {sw.Elapsed.TotalMinutes:F0} min"));
        return log;
    }

    private static long FolderBytes(string dir)
    {
        try { return Directory.Exists(dir) ? new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => { try { return f.Length; } catch (IOException) { return 0L; } }) : 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }
}
