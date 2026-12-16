namespace DayZAIO.Core.RealMap;

/// <summary>
/// Finds which of a map's mission files makes DayZ Server crash while it loads. It starts the server on copies of the
/// mission, each with some of the map's files swapped for DayZ's own (Chernarus's), and narrows down by halves: the
/// files whose swap lets it load are the cause. Nothing in the map's own mission is changed while it looks.
/// </summary>
public static class CrashFinder
{
    /// <summary>A set of mission files the map maker writes, swapped as one (relative paths; * matches in a file name).</summary>
    public sealed record Part(string Key, string Title, string[] Patterns);

    public static readonly Part[] Parts =
    {
        new("areaflags", "the loot tiers (areaflags.map)", new[] { "areaflags.map" }),
        new("proto", "the buildings' loot spots (mapgroupproto.xml)", new[] { "mapgroupproto.xml" }),
        new("pos", "the buildings with loot on the map (mapgrouppos.xml)", new[] { "mapgrouppos.xml" }),
        new("clusters", "the fruit trees and stones (mapgroupcluster*.xml)", new[] { "mapgroupcluster*.xml" }),
        new("areas", "the animal and infected areas (env folder, cfgenvironment.xml)", new[] { "env/*.xml", "cfgenvironment.xml" }),
        new("events", "the events (db/events.xml, cfgeventspawns.xml)", new[] { "db/events.xml", "cfgeventspawns.xml" }),
        new("spawns", "the player spawns (cfgplayerspawnpoints.xml)", new[] { "cfgplayerspawnpoints.xml" }),
        new("gas", "the gas areas (cfgeffectarea.json, cfgundergroundtriggers.json)", new[] { "cfgeffectarea.json", "cfgundergroundtriggers.json" }),
    };

    public enum Outcome { Loaded, Crashed, TooLong }

    /// <summary>One start of the server: which parts were DayZ's own, and what happened.</summary>
    public sealed record Run(string Label, List<string> Swapped, Outcome Result, string Detail);

    /// <summary>The parts found (none when it wasn't found), every run, and what it means in a few words.</summary>
    public sealed record Result(List<Part> Cause, List<Run> Runs, string Summary);

    /// <summary>The files of a part in a mission folder, as paths relative to it ('/' between folders).</summary>
    public static List<string> FilesOf(string missionDir, Part p)
    {
        var l = new List<string>();
        foreach (var pattern in p.Patterns)
        {
            var dir = Path.GetDirectoryName(pattern.Replace('/', Path.DirectorySeparatorChar)) ?? "";
            var full = Path.Combine(missionDir, dir);
            if (!Directory.Exists(full)) continue;
            foreach (var f in Directory.GetFiles(full, Path.GetFileName(pattern)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                l.Add(Path.GetRelativePath(missionDir, f).Replace(Path.DirectorySeparatorChar, '/'));
        }
        return l;
    }

    /// <summary>
    /// The parts that can be swapped: DayZ's mission has them. The loot tiers are left out when the two maps aren't the
    /// same size (a loot tier file of another size is wrong on its own).
    /// </summary>
    public static List<Part> Swappable(string mapMission, string vanilla, out List<string> notes)
    {
        notes = new List<string>();
        var l = new List<Part>();
        foreach (var p in Parts)
        {
            if (FilesOf(vanilla, p).Count == 0) continue;
            if (p.Key == "areaflags")
            {
                var a = LootTiers.WorldSizeOf(Path.Combine(mapMission, LootTiers.FlagsFile));
                var b = LootTiers.WorldSizeOf(Path.Combine(vanilla, LootTiers.FlagsFile));
                if (a != b)
                {
                    notes.Add($"The loot tiers (areaflags.map) aren't tried: the map is {a?.ToString() ?? "?"} m and Chernarus {b?.ToString() ?? "?"} m.");
                    continue;
                }
            }
            l.Add(p);
        }
        return l;
    }

    /// <summary>
    /// Writes a test copy of the map's mission into outDir (no saved world): the map's files, with the swapped parts'
    /// files from DayZ's mission instead. Then it is repaired the way the app repairs a map's mission before starting
    /// it, so a swap doesn't add a crash of its own (an event switched on with no spots).
    /// </summary>
    public static void Build(string mapMission, string vanilla, IEnumerable<Part> swapped, string outDir)
    {
        Directory.CreateDirectory(outDir);
        foreach (var file in Directory.EnumerateFiles(mapMission, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(mapMission, file);
            var top = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (top.StartsWith("storage_", StringComparison.OrdinalIgnoreCase)) continue;
            var dest = Path.Combine(outDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, true);
        }
        Swap(outDir, vanilla, swapped);
        MissionWriter.Repair(outDir, vanilla);
    }

    /// <summary>Puts DayZ's files of these parts into a mission in place of its own (its own files of a part go first).</summary>
    private static void Swap(string missionDir, string vanilla, IEnumerable<Part> parts)
    {
        foreach (var p in parts)
        {
            foreach (var rel in FilesOf(missionDir, p)) File.Delete(Path.Combine(missionDir, rel));
            foreach (var rel in FilesOf(vanilla, p))
            {
                var dest = Path.Combine(missionDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(Path.Combine(vanilla, rel), dest, true);
            }
        }
    }

    /// <summary>
    /// Uses DayZ's own files for these parts in a map's mission, after copying the mission's own files of them into
    /// backupDir. Returns the files backed up.
    /// </summary>
    public static List<string> UseDayZFiles(string missionDir, string vanilla, IReadOnlyCollection<Part> parts, string backupDir)
    {
        var saved = new List<string>();
        foreach (var p in parts)
            foreach (var rel in FilesOf(missionDir, p))
            {
                var dest = Path.Combine(backupDir, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(Path.Combine(missionDir, rel), dest, true);
                saved.Add(rel);
            }
        Swap(missionDir, vanilla, parts);
        MissionWriter.Repair(missionDir, vanilla);
        return saved;
    }

    /// <summary>
    /// The search. run starts the server on a test mission with these parts swapped and says what happened (it is called
    /// one at a time). First the map as it is, then with every part swapped, then halves until one part is left.
    /// </summary>
    public static async Task<Result> Search(IReadOnlyList<Part> parts, Func<IReadOnlyList<Part>, string, Task<(Outcome, string)>> run, CancellationToken ct = default)
    {
        var runs = new List<Run>();
        async Task<Outcome> Try(IReadOnlyList<Part> swap, string label)
        {
            ct.ThrowIfCancellationRequested();
            var (o, detail) = await run(swap, label);
            runs.Add(new Run(label, swap.Select(p => p.Key).ToList(), o, detail));
            return o;
        }
        const string tooLong = "DayZ Server took too long to load (it neither finished nor closed), so the search stopped. Look at its window or log for what it is waiting on.";
        var asIs = await Try(Array.Empty<Part>(), "The map as it is");
        if (asIs == Outcome.Loaded)
            return new Result(new(), runs, "DayZ Server loaded the map as it is: it didn't crash this time. If it still crashes when you start it, copy the report from the Debug page and send it.");
        if (asIs == Outcome.TooLong) return new Result(new(), runs, tooLong);
        if (parts.Count == 0) return new Result(new(), runs, "There's nothing to swap: the server has no Chernarus mission (mpmissions\\dayzOffline.chernarusplus).");
        var all = await Try(parts, "With all of Chernarus's files");
        if (all == Outcome.TooLong) return new Result(new(), runs, tooLong);
        if (all == Outcome.Crashed)
            return new Result(new(), runs, "It still crashes with Chernarus's files, so the cause isn't in the mission's files: it is in the map itself (its terrain mod) or in DayZ Server. Copy the report from the Debug page and send it.");
        var c = parts.ToList();
        bool tested = true; // whether c on its own was seen to load
        int step = 0;
        while (c.Count > 1)
        {
            var a = c.Take(c.Count / 2).ToList();
            var b = c.Skip(c.Count / 2).ToList();
            var o = await Try(a, $"Step {++step}: with Chernarus's {Short(a)}");
            if (o == Outcome.TooLong) return new Result(new(), runs, tooLong);
            if (o == Outcome.Loaded) { c = a; tested = true; }
            else { c = b; tested = false; } // the rest, then: it loaded with all of c
        }
        if (!tested)
        {
            var o = await Try(c, $"Check: with only Chernarus's {Short(c)}");
            if (o == Outcome.TooLong) return new Result(new(), runs, tooLong);
            if (o != Outcome.Loaded)
                return new Result(new(), runs, "It crashes unless more than one of the map's files is swapped, so no single file was found. Copy the report from the Debug page and send it: the runs below help.");
        }
        return new Result(c, runs, $"Found it: DayZ Server crashes because of {Titles(c)}. With Chernarus's instead, it loads.");
    }

    private static string Titles(IEnumerable<Part> parts) => string.Join(", ", parts.Select(p => p.Title));

    /// <summary>The titles without "the", to follow "Chernarus's".</summary>
    public static string Short(IEnumerable<Part> parts) =>
        string.Join(", ", parts.Select(p => p.Title.StartsWith("the ", StringComparison.Ordinal) ? p.Title[4..] : p.Title));
}
