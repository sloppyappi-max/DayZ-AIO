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
        CopyMission(mapMission, outDir);
        Swap(outDir, vanilla, swapped);
        MissionWriter.Repair(outDir, vanilla);
    }

    /// <summary>Copies a mission's files into outDir, without its saved world (the storage_ folders).</summary>
    public static void CopyMission(string missionDir, string outDir)
    {
        Directory.CreateDirectory(outDir);
        foreach (var file in Directory.EnumerateFiles(missionDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(missionDir, file);
            var top = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (top.StartsWith("storage_", StringComparison.OrdinalIgnoreCase)) continue;
            var dest = Path.Combine(outDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, true);
        }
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
        // what each set of swapped parts did, so no set is tried twice
        var known = new Dictionary<string, Outcome>();
        string Key(IEnumerable<Part> l) => string.Join(",", l.Select(p => p.Key).OrderBy(k => k, StringComparer.Ordinal));
        known[Key(parts)] = Outcome.Loaded;
        async Task<Outcome> TryOnce(List<Part> swap, string label)
        {
            if (known.TryGetValue(Key(swap), out var o)) return o;
            return known[Key(swap)] = await Try(swap, label);
        }
        var c = parts.ToList();
        var loaded = parts.ToList(); // the smallest set seen to load
        int step = 0;
        while (c.Count > 1)
        {
            var a = c.Take(c.Count / 2).ToList();
            var b = c.Skip(c.Count / 2).ToList();
            var o = await TryOnce(a, $"Step {++step}: with Chernarus's {Short(a)}");
            if (o == Outcome.TooLong) return new Result(new(), runs, tooLong);
            if (o == Outcome.Loaded) { c = a; loaded = a; }
            else c = b; // the rest, then (if one part does it): it loaded with all of c
        }
        if (Key(c) != Key(loaded))
        {
            var o = await TryOnce(c, $"Check: with only Chernarus's {Short(c)}");
            if (o == Outcome.TooLong) return new Result(new(), runs, tooLong);
            if (o == Outcome.Loaded) loaded = c;
        }
        // the fewest parts that must be Chernarus's for it to load: each one of the set it loaded with that it still
        // loads without goes
        foreach (var p in loaded.ToList())
        {
            if (loaded.Count == 1) break;
            var without = loaded.Where(x => x != p).ToList();
            var o = await TryOnce(without, $"Check: with Chernarus's {Short(without)}, not its {Short(new[] { p })}");
            if (o == Outcome.TooLong) return new Result(new(), runs, tooLong);
            if (o == Outcome.Loaded) loaded = without;
        }
        if (loaded.Count == 1)
            return new Result(loaded, runs, $"Found it: DayZ Server crashes because of {Titles(loaded)}. With Chernarus's instead, it loads.");
        return new Result(loaded, runs, $"Found it: DayZ Server crashes because of {loaded.Count} of the map's files together: {Titles(loaded)}. " +
            "With Chernarus's instead of only one of them it still crashes; with Chernarus's instead of all of them, it loads.");
    }

    // ------------------------------------------------------------------ inside the loot tiers file
    /// <summary>A block of areaflags.map cells: columns C0 to C1 and rows R0 to R1 (end not included; row 0 is the south edge).</summary>
    public sealed record Area(int C0, int R0, int C1, int R1)
    {
        public int Cols => C1 - C0;
        public int Rows => R1 - R0;
    }

    /// <summary>One loot tiers file to try: DayZ's, with the map's own cells for these usage and value bits (in the area, or everywhere).</summary>
    public sealed record FlagTrial(uint UsageMask, uint ValueMask, Area? Region);

    /// <summary>
    /// The loot flag found (null when none was), where on the map (null when it isn't one place), what it means, the
    /// runs, and whether the map's own file (as the app repairs it) loaded with Chernarus's copies of the other files.
    /// </summary>
    public sealed record FlagResult(string? Flag, Area? Region, string Summary, List<Run> Runs, bool Loads = false);

    /// <summary>Writes DayZ's loot tiers file with the map's own cells for the trial's bits in its area.</summary>
    public static void MixFlags(LootTiers.FlagLayers ours, LootTiers.FlagLayers theirs, FlagTrial t, string outFile)
    {
        var f = theirs.Format;
        var u = (uint[])theirs.Usage.Clone();
        var v = (uint[])theirs.Value.Clone();
        var a = t.Region ?? new Area(0, 0, f.Width, f.Height);
        for (int r = a.R0; r < a.R1; r++)
            for (int c = a.C0; c < a.C1; c++)
            {
                long i = (long)r * f.Width + c;
                u[i] = (u[i] & ~t.UsageMask) | (ours.Usage[i] & t.UsageMask);
                v[i] = (v[i] & ~t.ValueMask) | (ours.Value[i] & t.ValueMask);
            }
        LootTiers.WriteLayers(outFile, theirs with { Usage = u, Value = v });
    }

    /// <summary>Whether two loot tiers files are laid out the same (cells across and down, cell sizes), so they can be mixed.</summary>
    public static bool Mixable(LootTiers.FlagLayers a, LootTiers.FlagLayers b) =>
        a.Format.Width == b.Format.Width && a.Format.Height == b.Format.Height && a.Format.UsageBits == b.Format.UsageBits && a.Format.ValueBits == b.Format.ValueBits;

    /// <summary>"x 9 600–10 560 m, z 3 840–4 800 m" for an area of cells.</summary>
    public static string Where(Area a, LootTiers.FlagFormat f) =>
        $"x {a.C0 * (double)f.SizeX / f.Width:0}–{a.C1 * (double)f.SizeX / f.Width:0} m, z {a.R0 * (double)f.SizeZ / f.Height:0}–{a.R1 * (double)f.SizeZ / f.Height:0} m (cells {a.C0}–{a.C1} across, rows {a.R0}–{a.R1})";

    /// <summary>
    /// Finds which loot flag of the map's loot tiers file makes the server crash, and where on the map: it starts from
    /// DayZ's own file (which loads) and puts in the map's own cells of some flags, by halves, then of that flag in
    /// half of the map, then half of that half, and so on.
    /// </summary>
    public static async Task<FlagResult> SearchFlags(LootTiers.FlagLayers ours, LootTiers.FlagLayers theirs, IReadOnlyList<string> usageNames, IReadOnlyList<string> valueNames,
        Func<FlagTrial, string, Task<(Outcome, string)>> run, CancellationToken ct = default, int maxSplits = 10)
    {
        var runs = new List<Run>();
        async Task<Outcome> Try(FlagTrial t, string label)
        {
            ct.ThrowIfCancellationRequested();
            var (o, detail) = await run(t, label);
            runs.Add(new Run(label, new List<string> { "areaflags" }, o, detail));
            return o;
        }
        FlagResult Done(string summary, string? flag = null, Area? region = null, bool loads = false) => new(flag, region, summary, runs, loads);
        const string tooLong = "DayZ Server took too long to load, so looking inside the loot tiers file stopped.";
        if (!Mixable(ours, theirs)) return Done("The map's loot tiers file isn't laid out like Chernarus's, so they can't be mixed.");

        uint du = 0, dv = 0;
        for (long i = 0; i < ours.Usage.Length; i++) { du |= ours.Usage[i] ^ theirs.Usage[i]; dv |= ours.Value[i] ^ theirs.Value[i]; }
        var items = new List<(uint U, uint V, string Name)>();
        for (int b = 0; b < ours.Format.UsageBits; b++)
            if ((du >> b & 1) != 0) items.Add((1u << b, 0, $"place {(b < usageNames.Count ? usageNames[b] : "bit " + b)}"));
        for (int b = 0; b < ours.Format.ValueBits; b++)
            if ((dv >> b & 1) != 0) items.Add((0, 1u << b, $"value {(b < valueNames.Count ? valueNames[b] : "bit " + b)}"));
        if (items.Count == 0) return Done("The map's loot tiers file is the same as Chernarus's.");
        FlagTrial Of(IEnumerable<(uint U, uint V, string Name)> l, Area? region = null) =>
            new(l.Aggregate(0u, (a, x) => a | x.U), l.Aggregate(0u, (a, x) => a | x.V), region);
        string Names(IEnumerable<(uint U, uint V, string Name)> l) => string.Join(", ", l.Select(x => x.Name));

        var start = await Try(new FlagTrial(0, 0, null), "Loot tiers: Chernarus's file");
        if (start == Outcome.TooLong) return Done(tooLong);
        if (start == Outcome.Crashed) return Done("With Chernarus's loot tiers file it crashes too now, so the cause isn't inside the loot tiers file.");
        var all = await Try(Of(items), "Loot tiers: Chernarus's file with every one of the map's own flags");
        if (all == Outcome.TooLong) return Done(tooLong);
        if (all == Outcome.Loaded) return Done("Chernarus's loot tiers file with every flag of the map's own put in loads (as the app repairs it now), so no flag was found.", loads: true);

        var c = items;
        bool tested = true;
        while (c.Count > 1)
        {
            var a = c.Take(c.Count / 2).ToList();
            var o = await Try(Of(a), $"Loot tiers: the map's own {Names(a)}");
            if (o == Outcome.TooLong) return Done(tooLong);
            if (o == Outcome.Crashed) { c = a; tested = true; }
            else { c = c.Skip(c.Count / 2).ToList(); tested = false; }
        }
        if (!tested)
        {
            var o = await Try(Of(c), $"Loot tiers: check, the map's own {Names(c)} only");
            if (o == Outcome.TooLong) return Done(tooLong);
            if (o != Outcome.Crashed) return Done("No single loot flag makes it crash: it takes more than one of the map's own flags together.");
        }
        var item = c[0];
        var f = ours.Format;
        var region = new Area(0, 0, f.Width, f.Height);
        tested = true;
        for (int k = 0; k < maxSplits && Math.Max(region.Cols, region.Rows) > 8; k++)
        {
            Area a, b;
            if (region.Cols >= region.Rows)
            {
                int mid = region.C0 + region.Cols / 2;
                a = region with { C1 = mid }; b = region with { C0 = mid };
            }
            else
            {
                int mid = region.R0 + region.Rows / 2;
                a = region with { R1 = mid }; b = region with { R0 = mid };
            }
            var o = await Try(Of(new[] { item }, a), $"Loot tiers: the map's own {item.Name} only at {Where(a, f)}");
            if (o == Outcome.TooLong) return Done(tooLong, item.Name);
            if (o == Outcome.Crashed && k == 0)
            {
                // and in the other half? then it isn't where, but that the map has it at all
                var other = await Try(Of(new[] { item }, b), $"Loot tiers: the map's own {item.Name} only at {Where(b, f)}");
                if (other == Outcome.Crashed)
                    return Done($"Found the loot flag: the map's own {item.Name} makes it crash, in either half of the map (so not because of one place).", item.Name);
            }
            if (o == Outcome.Crashed) { region = a; tested = true; }
            else { region = b; tested = false; }
        }
        if (!tested)
        {
            var o = await Try(Of(new[] { item }, region), $"Loot tiers: check, the map's own {item.Name} only at {Where(region, f)}");
            if (o != Outcome.Crashed)
                return Done($"Found the loot flag: the map's own {item.Name} makes it crash, but not because of one place on the map.", item.Name);
        }
        return Done($"Found the loot flag: the map's own {item.Name} makes it crash, at {Where(region, f)}.", item.Name, region);
    }

    // ------------------------------------------------------------------ inside the loot spots file
    /// <summary>
    /// The buildings (groups) of the map's mapgroupproto.xml that Chernarus's hasn't or has otherwise (like the loot
    /// spots borrowed from Livonia's, Sakhal's and Nasdara's missions), and its defaults when they differ. Names, in order.
    /// </summary>
    public static List<string> ProtoDiff(System.Xml.Linq.XDocument ours, System.Xml.Linq.XDocument theirs)
    {
        var l = new List<string>();
        var their = Groups(theirs);
        var ourDefaults = ours.Root?.Element("defaults");
        if (ourDefaults != null && !System.Xml.Linq.XNode.DeepEquals(ourDefaults, theirs.Root?.Element("defaults"))) l.Add("defaults");
        foreach (var (name, g) in Groups(ours))
            if (!their.TryGetValue(name, out var t) || !System.Xml.Linq.XNode.DeepEquals(g, t)) l.Add(name);
        return l;
    }

    private static Dictionary<string, System.Xml.Linq.XElement> Groups(System.Xml.Linq.XDocument d)
    {
        var map = new Dictionary<string, System.Xml.Linq.XElement>(StringComparer.Ordinal);
        foreach (var g in d.Root?.Elements("group") ?? Enumerable.Empty<System.Xml.Linq.XElement>())
            if ((string?)g.Attribute("name") is string n) map.TryAdd(n, g);
        return map;
    }

    /// <summary>Writes Chernarus's mapgroupproto.xml with the map's own copy of these groups (or defaults) in place of (or after) its.</summary>
    public static void MixProto(System.Xml.Linq.XDocument ours, System.Xml.Linq.XDocument theirs, IEnumerable<string> names, string outFile)
    {
        var d = new System.Xml.Linq.XDocument(theirs);
        var mine = Groups(ours);
        var there = Groups(d);
        foreach (var n in names)
        {
            if (n == "defaults")
            {
                var od = ours.Root?.Element("defaults");
                if (od == null) continue;
                if (d.Root!.Element("defaults") is { } td) td.ReplaceWith(new System.Xml.Linq.XElement(od));
                else d.Root.AddFirst(new System.Xml.Linq.XElement(od));
            }
            else if (mine.TryGetValue(n, out var g))
            {
                if (there.TryGetValue(n, out var t)) t.ReplaceWith(new System.Xml.Linq.XElement(g));
                else d.Root!.Add(new System.Xml.Linq.XElement(g));
            }
        }
        MissionWriter.Save(d, outFile);
    }

    /// <summary>
    /// Finds a building group of the map's mapgroupproto.xml that makes the server crash: from Chernarus's file (which
    /// loads) with the map's own copies of half of the groups that differ, then half of that half, and so on. Ends with
    /// the group and its loot spots, for the report.
    /// </summary>
    public static async Task<ProtoResult> SearchProto(System.Xml.Linq.XDocument ours, System.Xml.Linq.XDocument theirs,
        Func<IReadOnlyList<string>, string, Task<(Outcome, string)>> run, CancellationToken ct = default)
    {
        var runs = new List<Run>();
        async Task<Outcome> Try(IReadOnlyList<string> names, string label)
        {
            ct.ThrowIfCancellationRequested();
            var (o, detail) = await run(names, label);
            runs.Add(new Run(label, new List<string> { "proto" }, o, detail));
            return o;
        }
        static string Some(IReadOnlyList<string> l) => l.Count <= 4 ? string.Join(", ", l) : $"{string.Join(", ", l.Take(3))} and {l.Count - 3} more";
        const string tooLong = "DayZ Server took too long to load, so looking inside the loot spots file stopped.";
        var items = ProtoDiff(ours, theirs);
        if (items.Count == 0) return new(null, "The map's loot spots file has the same buildings as Chernarus's.", runs);
        var start = await Try(Array.Empty<string>(), "Loot spots: Chernarus's file");
        if (start == Outcome.TooLong) return new(null, tooLong, runs);
        if (start == Outcome.Crashed) return new(null, "With Chernarus's loot spots file it crashes too now, so the cause isn't inside the loot spots file.", runs);
        var all = await Try(items, $"Loot spots: Chernarus's file with all {items.Count} of the map's own buildings that differ");
        if (all == Outcome.TooLong) return new(null, tooLong, runs);
        if (all == Outcome.Loaded) return new(null, $"Chernarus's loot spots file with the map's own {items.Count} buildings that differ loads, so no building was found: the file written that way is the fix.", runs, Loads: true);
        var c = items;
        bool tested = true;
        while (c.Count > 1)
        {
            var a = c.Take(c.Count / 2).ToList();
            var o = await Try(a, $"Loot spots: the map's own {Some(a)}");
            if (o == Outcome.TooLong) return new(null, tooLong, runs);
            if (o == Outcome.Crashed) { c = a; tested = true; }
            else { c = c.Skip(c.Count / 2).ToList(); tested = false; }
        }
        if (!tested)
        {
            var o = await Try(c, $"Loot spots: check, the map's own {c[0]} only");
            if (o != Outcome.Crashed) return new(null, $"No single building of the {items.Count} that differ makes it crash: it takes more than one together.", runs);
        }
        var g = c[0] == "defaults" ? ours.Root?.Element("defaults") : Groups(ours).GetValueOrDefault(c[0]);
        var xml = g?.ToString(System.Xml.Linq.SaveOptions.DisableFormatting) ?? "";
        if (xml.Length > 1500) xml = xml[..1500] + "…";
        bool borrowed = c[0] != "defaults" && !Groups(theirs).ContainsKey(c[0]);
        return new(c[0], $"Found the building: the map's own loot spots of {c[0]}{(borrowed ? " (borrowed from another DayZ map; Chernarus's file hasn't it)" : "")} make it crash ({items.Count} buildings differ from Chernarus's). It reads: {xml}", runs);
    }

    /// <summary>
    /// The building group found (null when none was), what it means, the runs, and whether Chernarus's file with every
    /// one of the map's own buildings that differ loaded.
    /// </summary>
    public sealed record ProtoResult(string? Group, string Summary, List<Run> Runs, bool Loads = false);

    // ------------------------------------------------------------------ the fix (Repair map)
    /// <summary>
    /// What Repair map changes in a map's mission for what the search found, on top of the repair Start server makes:
    /// the loot flag taken out of the loot tiers file (in the place it crashed at, or everywhere), the loot spots file
    /// written as Chernarus's with the map's own buildings but the one that crashes, and the parts nothing more exact
    /// was found for, which use Chernarus's files.
    /// </summary>
    public sealed record Fix(string? Flag, Area? Region, bool Proto, string? Group, List<string> DayZ);

    /// <summary>The file in a map's folder with the fix the last search found, and the one with the fix Repair map put in.</summary>
    public const string FoundFile = "crash-found.json", FixFile = "crash-fix.json";

    /// <summary>The fix for the parts found and what the searches inside them found (null when none ran). Null when nothing was found.</summary>
    public static Fix? FixFor(IReadOnlyCollection<Part> cause, FlagResult? flags, ProtoResult? proto)
    {
        if (cause.Count == 0) return null;
        string? flag = null, group = null;
        Area? region = null;
        bool p = false;
        var dayz = new List<string>();
        foreach (var part in cause)
        {
            if (part.Key == "areaflags" && flags != null && (flags.Flag != null || flags.Loads)) { flag = flags.Flag; region = flags.Region; }
            else if (part.Key == "proto" && proto != null && (proto.Group != null || proto.Loads)) { p = true; group = proto.Group; }
            else dayz.Add(part.Key);
        }
        return new Fix(flag, region, p, group, dayz);
    }

    /// <summary>What the fix does, a line each, in plain words.</summary>
    public static List<string> Explain(Fix f)
    {
        var l = new List<string> { "Repairs the mission like Start server does (it takes out the kinds of land marked over much of the loot tiers file, which crashed DayZ Server)." };
        if (f.Flag != null) l.Add($"Takes the {f.Flag} out of the loot tiers file {(f.Region != null ? "in the place where it crashed" : "everywhere")}. The loot tiers stay.");
        if (f.Proto)
            l.Add(f.Group == null ? "Writes the loot spots file as Chernarus's with the map's own buildings in it (that loaded)."
                : f.Group == "defaults" ? "Writes the loot spots file with Chernarus's defaults and the map's own buildings."
                : $"Keeps the map's own loot spots, but {f.Group}'s (which crashed) come from Chernarus's file, or are left out if Chernarus hasn't that building.");
        var titles = Parts.Where(p => f.DayZ.Contains(p.Key)).ToList();
        if (titles.Count > 0) l.Add($"Uses Chernarus's {Short(titles)}: nothing more exact was found in {(titles.Count == 1 ? "it" : "them")}.");
        return l;
    }

    /// <summary>
    /// Puts the fix into a map's mission: the repair Start server makes, then the fix's own changes. Returns what it
    /// changed, a line each.
    /// </summary>
    public static List<string> ApplyFix(string missionDir, string vanilla, Fix fix)
    {
        var l = new List<string>();
        var repaired = MissionWriter.Repair(missionDir, vanilla);
        if (repaired.Count > 0) l.Add($"Repaired: {string.Join(", ", repaired)}.");
        var flags = Path.Combine(missionDir, LootTiers.FlagsFile);
        if (fix.Flag != null && File.Exists(flags) && ClearFlag(flags, Path.Combine(missionDir, "cfglimitsdefinition.xml"), fix.Flag, fix.Region))
            l.Add($"Took the {fix.Flag} out of the loot tiers file" +
                (fix.Region is { } r && LootTiers.FormatOf(flags) is { } f ? $" at {Where(r, f)}." : " everywhere."));
        var proto = Path.Combine(missionDir, "mapgroupproto.xml");
        var theirProto = Path.Combine(vanilla, "mapgroupproto.xml");
        if (fix.Proto && File.Exists(proto) && File.Exists(theirProto))
        {
            try
            {
                var ours = System.Xml.Linq.XDocument.Load(proto);
                var theirs = System.Xml.Linq.XDocument.Load(theirProto);
                var keep = ProtoDiff(ours, theirs).Where(n => n != fix.Group).ToList();
                MixProto(ours, theirs, keep, proto);
                l.Add(fix.Group == null ? $"Wrote the loot spots file as Chernarus's with the map's own {keep.Count} buildings that differ."
                    : $"Wrote the loot spots file as Chernarus's with the map's own {keep.Count} buildings that differ, but not {fix.Group}'s.");
            }
            catch (System.Xml.XmlException) { l.Add("The loot spots file couldn't be read, so it wasn't changed."); }
        }
        var parts = Parts.Where(p => fix.DayZ.Contains(p.Key)).ToList();
        if (parts.Count > 0)
        {
            Swap(missionDir, vanilla, parts);
            MissionWriter.Repair(missionDir, vanilla);
            l.Add($"Uses Chernarus's {Short(parts)}.");
        }
        return l;
    }

    /// <summary>
    /// Takes a flag ("place Hunting", "value Tier4", as the search names them) out of an areaflags.map, in an area of
    /// cells or everywhere. Returns whether a cell changed.
    /// </summary>
    public static bool ClearFlag(string file, string limitsFile, string flag, Area? region)
    {
        if (LootTiers.ReadLayers(file) is not { } l) return false;
        var (usageNames, valueNames) = LootTiers.FlagNames(limitsFile);
        int space = flag.IndexOf(' ');
        if (space < 0) return false;
        var kind = flag[..space];
        var name = flag[(space + 1)..];
        if (kind != "place" && kind != "value") return false;
        int bit = (kind == "place" ? usageNames : valueNames).IndexOf(name);
        if (bit < 0 && name.StartsWith("bit ", StringComparison.Ordinal) && int.TryParse(name[4..], out var b)) bit = b;
        if (bit is < 0 or > 31) return false;
        var layer = kind == "place" ? l.Usage : l.Value;
        var f = l.Format;
        var a = region ?? new Area(0, 0, f.Width, f.Height);
        uint m = 1u << bit;
        bool changed = false;
        for (int r = Math.Max(0, a.R0); r < Math.Min(f.Height, a.R1); r++)
            for (int c = Math.Max(0, a.C0); c < Math.Min(f.Width, a.C1); c++)
            {
                long i = (long)r * f.Width + c;
                if ((layer[i] & m) == 0) continue;
                layer[i] &= ~m;
                changed = true;
            }
        if (changed) LootTiers.WriteLayers(file, l);
        return changed;
    }

    public static void SaveFix(string file, Fix fix)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(fix, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    public static Fix? LoadFix(string file)
    {
        try { return File.Exists(file) ? System.Text.Json.JsonSerializer.Deserialize<Fix>(File.ReadAllText(file)) : null; }
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException or NotSupportedException) { return null; }
    }

    private static string Titles(IEnumerable<Part> parts) => string.Join(", ", parts.Select(p => p.Title));

    /// <summary>The titles without "the", to follow "Chernarus's".</summary>
    public static string Short(IEnumerable<Part> parts) =>
        string.Join(", ", parts.Select(p => p.Title.StartsWith("the ", StringComparison.Ordinal) ? p.Title[4..] : p.Title));
}
