using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace DayZAIO.Core.RealMap;

/// <summary>
/// Makes the server mission for a generated map from the server's own Chernarus mission: the loot, item and event
/// setup stays, and everything tied to places on Chernarus is made again for the new map (loot buildings, player
/// spawns, vehicle and crash sites, infected and animal areas).
/// </summary>
public static class MissionWriter
{
    public const string BaseMission = "dayzOffline.chernarusplus";

    public static string MissionName(string mapName) => "dayzOffline." + mapName.ToLowerInvariant();

    /// <summary>
    /// World names a map can't have: DayZ's own maps (their missions are dayzOffline.&lt;name&gt;, which a map's mission
    /// would replace) and folder names DayZ itself uses.
    /// </summary>
    public static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "chernarusplus", "chernarus", "enoch", "livonia", "sakhal", "empty",
        "DZ", "Bin", "Core", "Temp", "Scripts", "A3", "CA", "Mods", "Missions",
    };

    /// <summary>The copy of serverDZ.cfg that starts the server on a map (in the server folder).</summary>
    public static string ServerCfg(string mapName) => "dzmm_" + mapName.ToLowerInvariant() + ".cfg";

    /// <summary>
    /// Whether serverDir\mpmissions\mission may be replaced by a map's mission: it isn't there, or DayZ AIO put it there
    /// (its marker, or for maps packed before the marker, the server .cfg written with it that starts that mission).
    /// Any other mission of that name, with its saved world, is someone else's and must be left alone.
    /// </summary>
    public static bool MayReplace(string serverDir, string mission, string mapName)
    {
        var dest = Path.Combine(serverDir, "mpmissions", mission);
        if (!Directory.Exists(dest) || File.Exists(Path.Combine(dest, MapPacker.Marker))) return true;
        var cfg = Path.Combine(serverDir, ServerCfg(mapName));
        return File.Exists(cfg) && string.Equals(ConfigPatcher.GetCfgValue(File.ReadAllText(cfg), "template")?.Trim('"'), mission, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Marks a mission folder as one of DayZ AIO's map missions (see <see cref="MayReplace"/>).</summary>
    public static void Mark(string missionDir, string mapName) =>
        File.WriteAllText(Path.Combine(missionDir, MapPacker.Marker),
            $"The server mission of the map {mapName}, made by DayZ AIO's real-world map maker. Packing the map again replaces this folder.\r\n");

    private static string F(double v) => v.ToString("0.000000", CultureInfo.InvariantCulture);
    private static string F1(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>Copies the base mission into outDir (old files removed) and rewrites the map-bound files. Returns what it did.</summary>
    public static List<string> Write(World w, string baseMission, string outDir, LootTiers.Zones? zones = null, LootTiers.Settings? loot = null)
    {
        var log = new List<string>();
        CopyMission(baseMission, outDir);
        Mark(outDir, w.Options.Name);
        log.Add($"Copied the {Path.GetFileName(baseMission)} mission (loot, items and events stay as they are).");

        // fruit trees, bushes and other loot clusters: Chernarus' own are on Chernarus' objects, so they're replaced by
        // the trees and stones placed on this map; kinds with none on it are switched off (DayZ Server divides by zero)
        log.Add($"Fruit, mushrooms and stones: {WriteClusters(w, outDir)} trees, bushes and stones on the map drop them.");
        var noClusters = FixClusters(outDir);
        if (noClusters.Count > 0) log.Add($"Switched off {string.Join(", ", noClusters)}: no tree or stone on this map drops them.");
        // contaminated areas are on Chernarus
        foreach (var f in Directory.GetFiles(outDir, "*.json").Where(f => Path.GetFileName(f).Equals("cfgEffectArea.json", StringComparison.OrdinalIgnoreCase)))
            File.WriteAllText(f, "{\r\n    \"Areas\": [],\r\n    \"SafePositions\": []\r\n}\r\n");

        var proto = Path.Combine(outDir, "mapgroupproto.xml");
        // buildings from Livonia, Sakhal or Nasdara: their loot spots come from that map's own mission
        var others = Directory.Exists(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(baseMission)))
            ? Directory.GetDirectories(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(baseMission))!, "dayzOffline.*")
                .Where(d => !Path.GetFileName(d).Equals(Path.GetFileName(Path.TrimEndingDirectorySeparator(baseMission)), StringComparison.OrdinalIgnoreCase))
                .OrderBy(d => d, StringComparer.OrdinalIgnoreCase).ToList()
            : new List<string>();
        int borrowed = BorrowLoot(w.Buildings.Concat(w.LootExtras).Select(b => b.Model.Path), proto, Path.Combine(outDir, "cfglimitsdefinition.xml"), others.Select(d => Path.Combine(d, "mapgroupproto.xml")));
        if (borrowed > 0) log.Add($"Loot: {borrowed} kinds of building from other DayZ maps got their loot spots from those maps' missions.");
        var (n, missing) = WriteLootBuildings(w, proto, Path.Combine(outDir, "mapgrouppos.xml"));
        log.Add($"Loot: {n} buildings have loot spots ({missing} map buildings have none in DayZ's loot setup).");
        var spawnFile = Path.Combine(outDir, "cfgplayerspawnpoints.xml");
        WriteSpawns(w, spawnFile);
        log.Add($"Player spawns: {w.Spawns.Count} areas.");
        var events = Path.Combine(outDir, "cfgeventspawns.xml");
        if (File.Exists(events))
        {
            log.Add(WriteEventSpawns(w, events, out var empty));
            var off = DisableEvents(Path.Combine(outDir, "db", "events.xml"), empty);
            if (off.Count > 0) log.Add($"Switched off {off.Count} events this map has no spots for ({string.Join(", ", off)}): DayZ Server crashes with \"Integer division by zero\" when a switched-on event has nowhere to spawn.");
        }
        var env = Path.Combine(outDir, "env");
        if (Directory.Exists(env)) log.Add(WriteTerritories(w, env));
        if (zones != null) log.Add(TierLine(LootTiers.WriteFlags(outDir, zones, loot ?? new LootTiers.Settings(), Path.Combine(baseMission, LootTiers.FlagsFile))));
        return log;
    }

    /// <summary>"Loot tiers: Tier 1 on 30% of the land, …" for the log.</summary>
    public static string TierLine(double[] shares)
    {
        var parts = Enumerable.Range(1, 4).Where(t => shares[t] > 0).Select(t => $"Tier {t} on {shares[t]:0.#}%").ToList();
        if (shares[0] > 0) parts.Add($"no tiered loot on {shares[0]:0.#}%");
        return "Loot tiers (areaflags.map): " + (parts.Count > 0 ? string.Join(", ", parts) : "none") + " of the land.";
    }

    /// <summary>
    /// Copies a mission folder (with its saved world) to backupRoot\name-time before it is replaced, and keeps only the
    /// newest few backups of it. Returns the backup's folder, or null when there was nothing to back up.
    /// </summary>
    public static string? Backup(string missionDir, string backupRoot, int keep = 3)
    {
        if (!Directory.Exists(missionDir) || !Directory.EnumerateFileSystemEntries(missionDir).Any()) return null;
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(missionDir));
        Directory.CreateDirectory(backupRoot);
        var dest = Path.Combine(backupRoot, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}");
        for (int k = 2; Directory.Exists(dest); k++) dest = Path.Combine(backupRoot, $"{name}-{DateTime.Now:yyyyMMdd-HHmmss}-{k}");
        ModFiles.CopyDirectory(missionDir, dest);
        foreach (var old in Directory.GetDirectories(backupRoot, name + "-*").OrderByDescending(d => d, StringComparer.Ordinal).Skip(Math.Max(1, keep)))
            SafeFiles.TryDeleteFolder(old, 2);
        return dest;
    }

    /// <summary>
    /// Copies a mission folder into outDir (old files removed), without its saved world (storage_*) and without
    /// areaflags.map, the loot tiers painted on Chernarus (the map gets its own, see <see cref="LootTiers"/>).
    /// </summary>
    public static void CopyMission(string baseMission, string outDir)
    {
        if (!Directory.Exists(baseMission)) throw new DirectoryNotFoundException($"The server has no {BaseMission} mission folder to start from ({baseMission}).");
        SafeFiles.DeleteFolder(outDir, $"The map's mission folder ({outDir}) is in use. Close the program that has a file in it open, then make the map again.");
        Directory.CreateDirectory(outDir);
        foreach (var file in Directory.EnumerateFiles(baseMission, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(baseMission, file);
            var top = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (top.StartsWith("storage_", StringComparison.OrdinalIgnoreCase)) continue;
            if (Path.GetFileName(rel).Equals("areaflags.map", StringComparison.OrdinalIgnoreCase)) continue;
            var dest = Path.Combine(outDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, true);
        }
    }

    // ------------------------------------------------------------------ loot buildings
    /// <summary>The loot setup's name for a building model: a class the scan found for it, or Land_ and its file name (case doesn't matter).</summary>
    public static string? ClassOf(string model, Dictionary<string, string> protoNames)
    {
        foreach (var c in DayZModels.ClassesFor(model))
            if (protoNames.TryGetValue(c, out var exact)) return exact;
        return null;
    }

    /// <summary>
    /// Adds to mapgroupproto.xml the loot spots of the buildings it has none for that other DayZ maps' missions have
    /// (Livonia's, Sakhal's, Nasdara's buildings), keeping only the usage, category, tag and value names this
    /// mission's cfglimitsdefinition.xml knows. Returns how many buildings got loot spots.
    /// </summary>
    public static int BorrowLoot(IEnumerable<string> models, string protoFile, string limitsFile, IEnumerable<string> otherProtos)
    {
        if (!File.Exists(protoFile)) return 0;
        var have = ProtoNames(protoFile);
        var want = models.Distinct(StringComparer.OrdinalIgnoreCase).Where(m => ClassOf(m, have) == null)
            .SelectMany(DayZModels.ClassesFor).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (want.Count == 0) return 0;
        XDocument doc;
        try { doc = XDocument.Load(protoFile); } catch (System.Xml.XmlException) { return 0; }
        if (doc.Root == null) return 0;
        // the names this mission's loot setup knows
        var known = new Dictionary<string, HashSet<string>>();
        try
        {
            var lim = File.Exists(limitsFile) ? XDocument.Load(limitsFile) : null;
            foreach (var kind in new[] { "category", "tag", "usage", "value" })
                known[kind] = lim == null ? new(StringComparer.OrdinalIgnoreCase)
                    : lim.Descendants(kind).Select(e => (string?)e.Attribute("name")).Where(n => n != null).Select(n => n!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch (System.Xml.XmlException) { return 0; }
        int added = 0;
        foreach (var file in otherProtos.Where(File.Exists))
        {
            XDocument other;
            try { other = XDocument.Load(file); } catch (System.Xml.XmlException) { continue; }
            foreach (var g in other.Root?.Elements("group") ?? Enumerable.Empty<XElement>())
            {
                var name = (string?)g.Attribute("name");
                if (name == null || !want.Contains(name) || have.ContainsKey(name)) continue;
                var copy = new XElement(g);
                foreach (var e in copy.Descendants().Where(e => known.ContainsKey(e.Name.LocalName)).ToList())
                    if (!known[e.Name.LocalName].Contains((string?)e.Attribute("name") ?? "")) e.Remove();
                if (!copy.Descendants("point").Any()) continue;
                doc.Root.Add(copy);
                have[name] = name;
                added++;
            }
        }
        if (added > 0)
        {
            var tmp = protoFile + ".tmp";
            Save(doc, tmp);
            File.Move(tmp, protoFile, overwrite: true);
        }
        return added;
    }

    /// <summary>The names of every building the loot setup knows, by lower case.</summary>
    public static Dictionary<string, string> ProtoNames(string protoFile)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(protoFile)) return d;
        var text = File.ReadAllText(protoFile);
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "<group\\s+name=\"([^\"]+)\""))
            d.TryAdd(m.Groups[1].Value, m.Groups[1].Value);
        return d;
    }

    public static (int Placed, int Missing) WriteLootBuildings(World w, string protoFile, string posFile) => WriteLootBuildings(w.Buildings.Concat(w.LootExtras), protoFile, posFile);

    /// <summary>mapgrouppos.xml: where every building with loot spots stands (the loot setup's own name for it, its place and heading).</summary>
    public static (int Placed, int Missing) WriteLootBuildings(IEnumerable<PlacedBuilding> buildings, string protoFile, string posFile)
    {
        var names = ProtoNames(protoFile);
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>\r\n<map>\r\n");
        int n = 0, missing = 0;
        foreach (var b in buildings)
        {
            if (ClassOf(b.Model.Path, names) is not string cls) { missing++; continue; }
            double h = GeoMath.NormHeading(b.Heading);
            if (h > 180) h -= 360;
            double a = 90 - h;
            while (a > 180) a -= 360;
            while (a <= -180) a += 360;
            sb.Append($"    <group name=\"{cls}\" pos=\"{F(b.Pos.X)} {F(b.Y + b.Model.CenterY)} {F(b.Pos.Z)}\" rpy=\"0.000000 0.000000 {F(h)}\" a=\"{F(a)}\" />\r\n");
            n++;
        }
        sb.Append("</map>\r\n");
        File.WriteAllText(posFile, sb.ToString());
        return (n, missing);
    }

    // ------------------------------------------------------------------ player spawns
    /// <summary>A few places on open, dry, gentle ground around a spot.</summary>
    private static List<P2> Around(World w, P2 c, int count, double reach, int seed)
    {
        var l = new List<P2>();
        for (int k = 0; k < 60 && l.Count < count; k++)
        {
            var p = k == 0 ? c : c + new P2(Noise.Rand(k, seed, 3) * 2 - 1, Noise.Rand(k, seed, 4) * 2 - 1) * reach;
            if (!w.OnMap(p, 30)) continue;
            var cov = w.CoverAt(p.X, p.Z);
            if (cov is Cover.Sea or Cover.Water || w.H(p.X, p.Z) < 1 || w.Slope(p.X, p.Z) > 0.35) continue;
            if (w.DetailAt(p.X, p.Z) is Detail.Building or Detail.Rail) continue;
            if (l.Any(q => (q - p).Length < 25)) continue;
            l.Add(p);
        }
        return l;
    }

    public static void WriteSpawns(World w, string file)
    {
        XDocument doc;
        try { doc = File.Exists(file) ? XDocument.Load(file) : new XDocument(); }
        catch (System.Xml.XmlException) { doc = new XDocument(); }
        var root = doc.Root;
        if (root == null || root.Name.LocalName != "playerspawnpoints")
        {
            root = new XElement("playerspawnpoints",
                new XElement("fresh",
                    new XElement("spawn_params", El("min_dist_infected", "30"), El("max_dist_infected", "70"), El("min_dist_player", "65"), El("max_dist_player", "150"), El("min_dist_static", "0"), El("max_dist_static", "2")),
                    new XElement("generator_params", El("grid_density", "4"), El("grid_width", "200"), El("grid_height", "200"), El("min_dist_static", "0"), El("max_dist_static", "2"), El("min_steepness", "-45"), El("max_steepness", "45")),
                    new XElement("generator_posbubbles")));
            doc = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root);
        }
        var groups = new List<XElement>();
        for (int i = 0; i < w.Spawns.Count; i++)
        {
            var g = new XElement("group", new XAttribute("name", $"Spawn{i + 1}"));
            foreach (var p in Around(w, w.Spawns[i], 4, 90, i)) g.Add(new XElement("pos", new XAttribute("x", F(p.X)), new XAttribute("z", F(p.Z))));
            if (g.HasElements) groups.Add(g);
        }
        // never no spawn spots at all (an empty list crashes DayZ Server): a few on dry land near the middle of the map
        if (groups.Count == 0)
        {
            var mid = new P2(w.L.Size / 2.0, w.L.Size / 2.0);
            var at = Nearest(w, mid, w.L.Size / 2.0, c => c is not (Cover.Water or Cover.Sea), 7) ?? mid;
            var g = new XElement("group", new XAttribute("name", "Spawn1"));
            for (int k = 0; k < 4; k++) g.Add(new XElement("pos", new XAttribute("x", F(at.X + 20 * k)), new XAttribute("z", F(at.Z))));
            groups.Add(g);
        }
        foreach (var section in root.Elements())
        {
            var bubbles = section.Element("generator_posbubbles");
            if (bubbles == null) continue;
            bubbles.RemoveNodes();
            foreach (var g in groups) bubbles.Add(new XElement(g));
        }
        Save(doc, file);
    }

    private static XElement El(string name, string value) => new(name, value);

    /// <summary>Saves a mission's XML file like DayZ's own: UTF-8 without the 3 bytes (BOM) .NET puts first otherwise.</summary>
    public static void Save(XDocument doc, string file)
    {
        var settings = new System.Xml.XmlWriterSettings { Indent = true, IndentChars = "    ", Encoding = new UTF8Encoding(false), NewLineChars = "\r\n" };
        using var x = System.Xml.XmlWriter.Create(file, settings);
        doc.Save(x);
    }

    // ------------------------------------------------------------------ vehicles, crashes and other events
    public static string WriteEventSpawns(World w, string file) => WriteEventSpawns(w, file, out _);

    /// <summary>
    /// Moves the events' spots (cars, crash sites…) onto the new map. Events that had spots on Chernarus but get none here
    /// (boats with no sea, trains, more cars than there are roads) are taken out of the file and named in <paramref name="empty"/>,
    /// to be switched off in events.xml: the server divides by the number of spots when it picks one.
    /// </summary>
    public static string WriteEventSpawns(World w, string file, out List<string> empty)
    {
        empty = new List<string>();
        XDocument doc;
        try { doc = XDocument.Load(file); }
        catch (System.Xml.XmlException) { return "cfgeventspawns.xml could not be read, so it was left as it is."; }
        var emptied = empty;
        var root = doc.Root!;
        var roads = w.RoadSpots.Where(s => w.OnMap(s.Pos, 30)).ToList();
        var open = new List<P2>();
        for (double z = 120; z < w.L.Size - 120; z += 140)
            for (double x = 120; x < w.L.Size - 120; x += 140)
            {
                var p = new P2(x + (Noise.Rand((int)x, (int)z, 21) - 0.5) * 100, z + (Noise.Rand((int)x, (int)z, 22) - 0.5) * 100);
                if (!w.OnMap(p, 60)) continue;
                var cov = w.CoverAt(p.X, p.Z);
                if (cov is Cover.Meadow or Cover.Farm or Cover.Grass && w.DetailAt(p.X, p.Z) == Detail.None && w.Slope(p.X, p.Z) < 0.15 && w.H(p.X, p.Z) > 1) open.Add(p);
            }
        int used = 0, roadUsed = 0, cars = 0, crashes = 0, planks = 0;
        foreach (var ev in root.Elements("event").ToList())
        {
            var name = (string?)ev.Attribute("name") ?? "";
            var old = ev.Elements("pos").ToList();
            if (old.Count == 0) continue; // infected, animals and loot events use areas, not spots
            foreach (var p in old) p.Remove();
            Place();
            if (!ev.Elements("pos").Any()) { ev.Remove(); emptied.Add(name); }

            void Place()
            {
                bool onRoad = (name.StartsWith("Vehicle", StringComparison.OrdinalIgnoreCase) && !name.Contains("Boat", StringComparison.OrdinalIgnoreCase))
                    || name is "StaticPoliceCar" or "StaticPoliceSituation" or "StaticMilitaryConvoy";
                bool inField = name is "StaticHeliCrash" or "StaticAirplaneCrate" or "StaticSantaCrash" or "StaticBonfire" or "ItemPlanks";
                if (old.Any(p => p.Attribute("group") != null)) return; // object groups placed for Chernarus (trains and such)
                if (onRoad && roads.Count > 0)
                {
                    int want = Math.Clamp(old.Count / 3, 2, 12);
                    for (int k = 0; k < want && roads.Count > 0; k++)
                    {
                        int pick = (int)(Noise.Hash(used++, name.Length, 31) % (uint)roads.Count);
                        var s = roads[pick]; roads.RemoveAt(pick);
                        double a = GeoMath.NormHeading(s.Heading + ((Noise.Hash(used, 7, 32) & 1) == 1 ? 180 : 0));
                        ev.Add(new XElement("pos", new XAttribute("x", F(s.Pos.X)), new XAttribute("z", F(s.Pos.Z)), new XAttribute("a", F(a))));
                        roadUsed++;
                        if (name.StartsWith("Vehicle", StringComparison.OrdinalIgnoreCase)) cars++;
                    }
                }
                else if (inField && open.Count > 0)
                {
                    int want = name == "ItemPlanks" ? Math.Clamp(old.Count / 10, 2, 30) : Math.Clamp(old.Count / 4, 2, 16);
                    for (int k = 0; k < want && open.Count > 0; k++)
                    {
                        int pick = (int)(Noise.Hash(used++, name.Length, 33) % (uint)open.Count);
                        var p = open[pick]; open.RemoveAt(pick);
                        ev.Add(new XElement("pos", new XAttribute("x", F(p.X)), new XAttribute("z", F(p.Z)), new XAttribute("a", "-1")));
                        if (name != "ItemPlanks") crashes++; else planks++;
                    }
                }
            }
        }
        Save(doc, file);
        return $"Events: {cars} car spots on roads, {roadUsed - cars} police and convoy spots, {crashes} crash and camp sites, {planks} plank piles."
            + (empty.Count > 0 ? $" No spots on this map for: {string.Join(", ", empty)}." : "");
    }

    /// <summary>
    /// Repairs a map's mission made by an older version, so DayZ Server doesn't crash with "Integer division by zero":
    /// events with no spots and fruit, mushroom and stone events with no trees or stones are switched off. Returns them.
    /// </summary>
    public static List<string> Repair(string missionDir, string? baseMissionDir = null)
    {
        int boms = StripBoms(missionDir, fix: true).Count;
        var off = FixEvents(missionDir);
        var clusters = FixClusters(missionDir);
        off.AddRange(clusters.Where(n => !off.Contains(n)));
        int matrix = RestoreClusterMatrix(missionDir, baseMissionDir);
        if (matrix > 0) off.Add($"{matrix} fruit, mushroom or stone spawn grids (clusterMatrix lines in mapgroupproto.xml) that were missing (now put back)");
        if (baseMissionDir != null && LootTiers.FixHeader(Path.Combine(missionDir, LootTiers.FlagsFile), Path.Combine(baseMissionDir, LootTiers.FlagsFile), fix: true))
            off.Add("the loot tiers file's header (areaflags.map), now like DayZ's own");
        var thinned = LootTiers.ThinUsage(Path.Combine(missionDir, LootTiers.FlagsFile), Path.Combine(missionDir, "cfglimitsdefinition.xml"), fix: true);
        if (thinned.Count > 0) off.Add($"loot places in areaflags.map that DayZ's own maps don't mark ({string.Join("; ", thinned)}), now taken out (the loot tiers stay)");
        if (FixSpawns(missionDir)) off.Add("an empty player spawn list (spots added by the infected areas)");
        int areas = FixTerritories(missionDir, baseMissionDir);
        if (areas > 0) off.Add($"{areas} animal areas missing a kind of zone (now added)");
        if (boms > 0) off.Add($"{boms} XML files that started with 3 hidden bytes (a UTF-8 BOM) DayZ's own files don't have, now taken out");
        return off;
    }

    /// <summary>
    /// The mission's XML files that start with a UTF-8 BOM (3 bytes DayZ's own files never start with; older versions
    /// saved the loot spots file that way), as paths relative to it. With fix, the bytes are taken out.
    /// </summary>
    public static List<string> StripBoms(string missionDir, bool fix)
    {
        var l = new List<string>();
        if (!Directory.Exists(missionDir)) return l;
        foreach (var f in Directory.EnumerateFiles(missionDir, "*.xml", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(missionDir, f);
            if (rel.StartsWith("storage_", StringComparison.OrdinalIgnoreCase)) continue;
            var head = new byte[3];
            using (var fs = File.OpenRead(f))
                if (fs.Read(head, 0, 3) < 3 || head[0] != 0xEF || head[1] != 0xBB || head[2] != 0xBF) continue;
            l.Add(rel.Replace(Path.DirectorySeparatorChar, '/'));
            if (!fix) continue;
            var bytes = File.ReadAllBytes(f);
            var tmp = f + ".tmp";
            File.WriteAllBytes(tmp, bytes[3..]);
            File.Move(tmp, f, overwrite: true);
        }
        return l;
    }

    /// <summary>
    /// A cfgplayerspawnpoints.xml section with no spawn spot at all gets a few, by the first infected area (a town):
    /// an empty list crashes DayZ Server. Returns whether it changed.
    /// </summary>
    public static bool FixSpawns(string missionDir)
    {
        var file = Path.Combine(missionDir, "cfgplayerspawnpoints.xml");
        var zfile = Path.Combine(missionDir, "env", "zombie_territories.xml");
        if (!File.Exists(file) || !File.Exists(zfile)) return false;
        XDocument doc, zd;
        try { doc = XDocument.Load(file); zd = XDocument.Load(zfile); } catch (System.Xml.XmlException) { return false; }
        var z = zd.Descendants("zone").FirstOrDefault();
        if (z == null || !double.TryParse((string?)z.Attribute("x"), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
            || !double.TryParse((string?)z.Attribute("z"), NumberStyles.Float, CultureInfo.InvariantCulture, out var zz)) return false;
        bool changed = false;
        foreach (var bubbles in doc.Descendants("generator_posbubbles"))
        {
            if (bubbles.Descendants("pos").Any()) continue;
            bubbles.RemoveNodes();
            var g = new XElement("group", new XAttribute("name", "Spawn1"));
            for (int k = 0; k < 4; k++) g.Add(new XElement("pos", new XAttribute("x", F(x + 30 + 20 * k)), new XAttribute("z", F(zz + 30))));
            bubbles.Add(g);
            changed = true;
        }
        if (changed) Save(doc, file);
        return changed;
    }

    /// <summary>
    /// Every animal area (env\*_territories.xml) gets every kind of zone its herd uses (Graze, Rest, Water…), and a file
    /// with no areas gets one: DayZ's own files always have them, and DayZ Server divides by zero on a missing kind. The
    /// kinds and their sizes come from the same file in <paramref name="baseMissionDir"/> (the server's Chernarus mission)
    /// when it's there, else from the file itself. Infected areas are left as they are. Returns how many areas changed.
    /// </summary>
    public static int FixTerritories(string missionDir, string? baseMissionDir = null)
    {
        var env = Path.Combine(missionDir, "env");
        if (!Directory.Exists(env)) return 0;
        int changed = 0;
        P2? anywhere = null; // a place on the map for a file with no areas: the first zone of any file
        var docs = new List<(string File, XDocument Doc)>();
        foreach (var file in Directory.GetFiles(env, "*.xml"))
        {
            try { docs.Add((file, XDocument.Load(file))); } catch (System.Xml.XmlException) { }
        }
        foreach (var (_, doc) in docs)
            foreach (var z in doc.Descendants("zone"))
                if (anywhere == null && double.TryParse((string?)z.Attribute("x"), NumberStyles.Float, CultureInfo.InvariantCulture, out var zx)
                    && double.TryParse((string?)z.Attribute("z"), NumberStyles.Float, CultureInfo.InvariantCulture, out var zz)) anywhere = new P2(zx, zz);
        foreach (var (file, doc) in docs)
        {
            var root = doc.Root;
            if (root == null || root.Name.LocalName != "territory-type") continue;
            XDocument? template = null;
            var baseFile = baseMissionDir == null ? null : Path.Combine(baseMissionDir, "env", Path.GetFileName(file));
            if (baseFile != null && File.Exists(baseFile)) { try { template = XDocument.Load(baseFile); } catch (System.Xml.XmlException) { } }
            var kinds = new Dictionary<string, XElement>(StringComparer.Ordinal);
            foreach (var z in (template ?? doc).Descendants("zone"))
                if ((string?)z.Attribute("name") is { Length: > 0 } nm && !kinds.ContainsKey(nm)) kinds[nm] = z;
            if (kinds.Count == 0 || kinds.Keys.Any(k => k.StartsWith("Infected", StringComparison.OrdinalIgnoreCase))) continue;
            var color = (string?)root.Elements("territory").FirstOrDefault()?.Attribute("color")
                ?? (string?)template?.Root?.Elements("territory").FirstOrDefault()?.Attribute("color") ?? "0";
            bool dirty = false;
            if (!root.Elements("territory").Any() && anywhere is P2 at)
            {
                root.Add(new XElement("territory", new XAttribute("color", color)));
                var first = kinds.Values.First();
                root.Elements("territory").First().Add(ZoneLike(first, at));
                dirty = true;
            }
            foreach (var t in root.Elements("territory"))
            {
                var zones = t.Elements("zone").ToList();
                var have = zones.Select(z => (string?)z.Attribute("name") ?? "").ToHashSet(StringComparer.Ordinal);
                var near = zones.Select(z => (double.TryParse((string?)z.Attribute("x"), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                    && double.TryParse((string?)z.Attribute("z"), NumberStyles.Float, CultureInfo.InvariantCulture, out var zz)) ? new P2(x, zz) : (P2?)null)
                    .FirstOrDefault(p => p != null) ?? anywhere;
                if (near is not P2 n) continue;
                int k = 0;
                bool added = false;
                foreach (var (name, z) in kinds)
                    if (!have.Contains(name)) { t.Add(ZoneLike(z, n + new P2(40 * ++k, 0))); added = true; }
                if (added) { changed++; dirty = true; }
            }
            if (dirty) Save(doc, file);
        }
        return changed;

        static XElement ZoneLike(XElement z, P2 p)
        {
            double r = double.TryParse((string?)z.Attribute("r"), NumberStyles.Float, CultureInfo.InvariantCulture, out var rv) ? rv : 80;
            return ZoneEl((string?)z.Attribute("name") ?? "", (string?)z.Attribute("smin") ?? "0", (string?)z.Attribute("smax") ?? "0",
                (string?)z.Attribute("dmin") ?? "0", (string?)z.Attribute("dmax") ?? "0", p, r);
        }
    }

    private const string ClusterHead = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\" ?>\r\n<map>\r\n";

    /// <summary>The cluster kinds of a mission's mapclusterproto.xml: model file (lower case) to name, and name to the events it drops.</summary>
    private static (Dictionary<string, string> ByModel, Dictionary<string, List<string>> Events) ClusterKinds(string missionDir)
    {
        var byModel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var events = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var file = Path.Combine(missionDir, "mapclusterproto.xml");
        if (!File.Exists(file)) return (byModel, events);
        XDocument doc;
        try { doc = XDocument.Load(file); } catch (System.Xml.XmlException) { return (byModel, events); }
        foreach (var e in doc.Descendants("export"))
            if ((string?)e.Attribute("name") is { Length: > 0 } n && (string?)e.Attribute("shape") is { Length: > 0 } shape)
                byModel.TryAdd(shape.Replace('/', '\\'), n);
        foreach (var c in doc.Descendants("cluster"))
            if ((string?)c.Attribute("name") is { Length: > 0 } n)
                events[n] = c.Elements("de").Select(d => (string?)d.Attribute("name") ?? "").Where(d => d.Length > 0).ToList();
        return (byModel, events);
    }

    /// <summary>
    /// Writes the mission's mapgroupcluster*.xml from the trees, bushes and stones placed on the map that drop fruit,
    /// mushrooms, firewood or stones (the models in mapclusterproto.xml), at most 50000 to a file, in the files the
    /// mission already has. Returns how many were written.
    /// </summary>
    public static int WriteClusters(World w, string missionDir)
    {
        var (byModel, _) = ClusterKinds(missionDir);
        var files = Directory.GetFiles(missionDir, "mapgroupcluster*.xml").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        if (files.Count == 0) files.Add(Path.Combine(missionDir, "mapgroupcluster.xml"));
        var found = new List<(string Name, WrpObject O)>();
        foreach (var o in w.Objects)
            if (byModel.TryGetValue(o.Model.Replace('/', '\\'), out var name) && w.OnMap(new P2(o.X, o.Z), 1)) found.Add((name, o));
        const int PerFile = 50000;
        int room = PerFile * files.Count;
        // too many: every k-th, spread over the map
        var keep = found.Count <= room ? found : Enumerable.Range(0, room).Select(i => found[(int)((long)i * found.Count / room)]).ToList();
        for (int f = 0; f < files.Count; f++)
        {
            var sb = new StringBuilder(ClusterHead);
            foreach (var (name, o) in keep.Skip(f * PerFile).Take(PerFile))
            {
                double h = Math.Atan2(o.Matrix[6], o.Matrix[8]) * 180 / Math.PI; // the compass heading Upright turned it to
                double a = 90 - h;
                while (a > 180) a -= 360;
                while (a <= -180) a += 360;
                sb.Append($"    <group name=\"{name}\" pos=\"{F(o.X)} {F(w.H(o.X, o.Z))} {F(o.Z)}\" a=\"{F(a)}\" />\r\n");
            }
            sb.Append("</map>\r\n");
            File.WriteAllText(files[f], sb.ToString());
        }
        return keep.Count;
    }

    /// <summary>
    /// The fruit, mushroom, firewood and stone events (Trajectory…) that no tree, bush or stone in the mission's
    /// mapgroupcluster*.xml drops: their clusterMatrix line comes out of mapgroupproto.xml and they are switched off in
    /// db\events.xml. DayZ Server crashes with "Integer division by zero" on a kind with nothing on the map. Returns the
    /// events switched off.
    /// </summary>
    public static List<string> FixClusters(string missionDir)
    {
        var (_, events) = ClusterKinds(missionDir);
        if (events.Count == 0) return new List<string>();
        var have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Directory.GetFiles(missionDir, "mapgroupcluster*.xml"))
            foreach (var line in File.ReadLines(f))
            {
                int i = line.IndexOf("name=\"", StringComparison.Ordinal);
                if (i < 0 || !line.Contains("<group", StringComparison.Ordinal)) continue;
                int j = line.IndexOf('"', i + 6);
                if (j > i && events.TryGetValue(line[(i + 6)..j], out var des)) foreach (var d in des) have.Add(d);
            }
        var none = events.Values.SelectMany(d => d).Where(d => !have.Contains(d)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (none.Count == 0) return new List<string>();
        // their clusterMatrix lines stay in mapgroupproto.xml: without them DayZ Server crashes (an access violation)
        return DisableEvents(Path.Combine(missionDir, "db", "events.xml"), none.OrderBy(n => n, StringComparer.Ordinal).ToList());
    }

    private static readonly System.Text.RegularExpressions.Regex ClusterMatrixLine =
        new(@"<default\s+name=""clusterMatrix""\s+de=""([^""]+)""[^>]*/>", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// Puts back into a mission's mapgroupproto.xml the clusterMatrix lines DayZ's own mission (baseMissionDir) has and it
    /// hasn't: versions 2.12 to 2.13.3 took out the ones of fruit and stones with none on the map, and without them DayZ
    /// Server crashes while it loads the loot setup. Returns how many were put back.
    /// </summary>
    public static int RestoreClusterMatrix(string missionDir, string? baseMissionDir)
    {
        var proto = Path.Combine(missionDir, "mapgroupproto.xml");
        var baseProto = baseMissionDir == null ? null : Path.Combine(baseMissionDir, "mapgroupproto.xml");
        if (!File.Exists(proto) || baseProto == null || !File.Exists(baseProto) || SamePath(proto, baseProto)) return 0;
        static string NoComments(string t) => System.Text.RegularExpressions.Regex.Replace(t, "<!--.*?-->", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        var text = File.ReadAllText(proto);
        var have = ClusterMatrixLine.Matches(NoComments(text)).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = ClusterMatrixLine.Matches(NoComments(File.ReadAllText(baseProto))).Where(m => !have.Contains(m.Groups[1].Value)).Select(m => m.Value).ToList();
        int at = text.IndexOf("</defaults>", StringComparison.Ordinal);
        if (missing.Count == 0 || at < 0) return 0;
        var nl = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        int lineStart = text.LastIndexOf('\n', at) + 1;
        var lines = string.Concat(missing.Select(l => "\t\t\t\t" + l + nl));
        File.WriteAllText(proto, text.Insert(lineStart, lines));
        return missing.Count;
    }

    private static bool SamePath(string x, string y) =>
        string.Equals(Path.GetFullPath(x), Path.GetFullPath(y), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Repairs a mission made before events with no spots were switched off: every car, boat, crash site, train or plank
    /// event (<see cref="SpotEvent"/>) that is on, has a count above 0 and has no spot in cfgeventspawns.xml is switched off
    /// in db\events.xml. Returns the ones switched off.
    /// </summary>
    public static List<string> FixEvents(string missionDir)
    {
        var spots = Path.Combine(missionDir, "cfgeventspawns.xml");
        var eventsFile = Path.Combine(missionDir, "db", "events.xml");
        if (!File.Exists(spots) || !File.Exists(eventsFile)) return new List<string>();
        XDocument sp, evs;
        try { sp = XDocument.Load(spots); evs = XDocument.Load(eventsFile); } catch (System.Xml.XmlException) { return new List<string>(); }
        var none = sp.Root?.Elements("event").Where(e => !e.Elements("pos").Any()).Select(e => (string?)e.Attribute("name") ?? "")
            .ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
        var names = (evs.Root?.Elements("event") ?? Enumerable.Empty<XElement>())
            .Where(e => none.Contains((string?)e.Attribute("name") ?? "")
                // only the kinds placed at spots: animals, infected, loot and fruit spawn from areas, with no spots in DayZ's own files
                && SpotEvent((string?)e.Attribute("name") ?? "")
                && string.Equals(((string?)e.Element("position"))?.Trim(), "fixed", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(((string?)e.Element("nominal"))?.Trim(), out var nominal) && nominal > 0)
            .Select(e => (string)e.Attribute("name")!).ToList();
        return DisableEvents(eventsFile, names);
    }

    /// <summary>Events that spawn at the spots of cfgeventspawns.xml: cars, boats, crash sites, trains, planks.</summary>
    public static bool SpotEvent(string name) =>
        name.StartsWith("Vehicle", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Static", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("Item", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Switches off (active 0) the named events in an events.xml. Returns the ones that were on. A switched-on event with
    /// no spots crashes DayZ Server with "Integer division by zero".
    /// </summary>
    public static List<string> DisableEvents(string eventsFile, IReadOnlyCollection<string> names)
    {
        var off = new List<string>();
        if (names.Count == 0 || !File.Exists(eventsFile)) return off;
        XDocument doc;
        try { doc = XDocument.Load(eventsFile); } catch (System.Xml.XmlException) { return off; }
        var set = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        foreach (var ev in doc.Root?.Elements("event") ?? Enumerable.Empty<XElement>())
        {
            var name = (string?)ev.Attribute("name") ?? "";
            if (!set.Contains(name)) continue;
            var active = ev.Element("active");
            if (active == null) ev.Add(active = new XElement("active", "0"));
            else if (active.Value.Trim() == "0") continue;
            active.Value = "0";
            off.Add(name);
        }
        if (off.Count > 0) Save(doc, eventsFile);
        return off;
    }

    // ------------------------------------------------------------------ infected and animal areas
    private sealed record Zone(string Name, string Smin, string Smax, string Dmin, string Dmax, double R);

    /// <summary>Rewrites every env\*_territories.xml: the same kinds of areas, put where they fit on the new map.</summary>
    public static string WriteTerritories(World w, string envDir)
    {
        double scale = (double)w.L.Size * w.L.Size / (15360.0 * 15360.0);
        int zombieZones = 0, herds = 0, ambient = 0;
        foreach (var file in Directory.GetFiles(envDir, "*.xml"))
        {
            XDocument doc;
            try { doc = XDocument.Load(file); } catch (System.Xml.XmlException) { continue; }
            var root = doc.Root;
            if (root == null || root.Name.LocalName != "territory-type") continue;
            var territories = root.Elements("territory").ToList();
            if (territories.Count == 0) continue;
            var color = (string?)territories[0].Attribute("color") ?? "0";
            // a template of each kind of zone (its sizes and numbers), in the order they first appear
            var kinds = new Dictionary<string, Zone>();
            foreach (var z in root.Descendants("zone"))
            {
                var nm = (string?)z.Attribute("name") ?? "";
                if (nm.Length == 0 || kinds.ContainsKey(nm)) continue;
                double r = double.TryParse((string?)z.Attribute("r"), NumberStyles.Float, CultureInfo.InvariantCulture, out var rv) ? rv : 80;
                kinds[nm] = new Zone(nm, (string?)z.Attribute("smin") ?? "0", (string?)z.Attribute("smax") ?? "0", (string?)z.Attribute("dmin") ?? "0", (string?)z.Attribute("dmax") ?? "0", r);
            }
            root.RemoveNodes();
            bool infected = kinds.Keys.Any(k => k.StartsWith("Infected", StringComparison.OrdinalIgnoreCase));
            if (infected)
            {
                foreach (var (zone, pos, count) in InfectedZones(w.Buildings, kinds))
                {
                    var t = new XElement("territory", new XAttribute("color", color));
                    int dmin = Math.Clamp(count / 3, 1, 12), dmax = Math.Clamp(dmin + Math.Max(1, dmin / 2), 2, 18);
                    t.Add(ZoneEl(zone.Name, zone.Smin, zone.Smax, dmin.ToString(CultureInfo.InvariantCulture), dmax.ToString(CultureInfo.InvariantCulture), pos, zone.R));
                    root.Add(t);
                    zombieZones++;
                }
            }
            else
            {
                int want = Math.Max(1, (int)Math.Round(territories.Count * scale));
                var spots = AnimalSpots(w, kinds.Keys.ToList(), want, Path.GetFileNameWithoutExtension(file));
                foreach (var spot in spots)
                {
                    var t = new XElement("territory", new XAttribute("color", color));
                    foreach (var (zone, pos) in spot) t.Add(ZoneEl(zone.Name, zone.Smin, zone.Smax, zone.Dmin, zone.Dmax, pos, zone.R));
                    root.Add(t);
                }
                if (kinds.Keys.Any(k => k is "Graze" or "HuntingGround")) herds += spots.Count; else ambient += spots.Count;
                List<List<(Zone, P2)>> AnimalSpots(World w2, List<string> names, int count, string seedName)
                {
                    var res = new List<List<(Zone, P2)>>();
                    int seed = seedName.Aggregate(17, (h, ch) => h * 31 + ch);
                    var homes = Habitat(w2, seedName, count * 4, seed);
                    // never a file with no areas: one on dry land near the middle of the map
                    if (homes.Count == 0)
                    {
                        var mid = new P2(w2.L.Size / 2.0, w2.L.Size / 2.0);
                        homes.Add(Nearest(w2, mid, w2.L.Size / 2.0, c => c is not (Cover.Water or Cover.Sea), seed) ?? mid);
                    }
                    foreach (var home in homes)
                    {
                        if (res.Count >= count) break;
                        if (res.Any(r => (r[0].Item2 - home).Length < 500)) continue;
                        // every kind of zone in every area, like DayZ's own files: a herd sent to a kind its area doesn't
                        // have crashes DayZ Server ("Integer division by zero"). No water near: its water zone is by the herd.
                        var zones = new List<(Zone, P2)>();
                        foreach (var nm in names)
                        {
                            var z = kinds[nm];
                            P2 at = nm switch
                            {
                                "Water" => Nearest(w2, home, 900, c => c is Cover.Water || c == Cover.Sea, seed)
                                    ?? Nearest(w2, home, 2500, c => c is Cover.Water || c == Cover.Sea, seed) ?? home + new P2(60, 0),
                                "Rest" => Nearest(w2, home, 700, c => c is Cover.Forest or Cover.Scrub, seed) ?? home + new P2(0, 60),
                                _ => home,
                            };
                            zones.Add((z, at));
                        }
                        if (zones.Count > 0) res.Add(zones);
                    }
                    return res;
                }
            }
            Save(doc, file);
        }
        return $"Areas: {zombieZones} infected areas around towns and buildings, {herds} animal herds, {ambient} spots for small animals.";
    }

    private static XElement ZoneEl(string name, string smin, string smax, string dmin, string dmax, P2 p, double r) =>
        new("zone", new XAttribute("name", name), new XAttribute("smin", smin), new XAttribute("smax", smax), new XAttribute("dmin", dmin),
            new XAttribute("dmax", dmax), new XAttribute("x", F1(p.X)), new XAttribute("z", F1(p.Z)), new XAttribute("r", F1(r)));

    /// <summary>
    /// The infected areas again, after buildings were moved, added or removed (in the 3D editor): only the territory files
    /// with infected in them change. The zone kinds and sizes come from the server's own mission when it is there
    /// (<paramref name="baseEnvDir"/>), else from the file itself. Returns how many areas there are, or -1 if no file has infected.
    /// </summary>
    public static int UpdateInfected(IReadOnlyList<PlacedBuilding> buildings, string envDir, string? baseEnvDir = null)
    {
        if (!Directory.Exists(envDir)) return -1;
        int areas = -1;
        foreach (var file in Directory.GetFiles(envDir, "*.xml"))
        {
            var template = baseEnvDir == null ? null : Path.Combine(baseEnvDir, Path.GetFileName(file));
            XDocument doc;
            try { doc = XDocument.Load(template != null && File.Exists(template) ? template : file); } catch (System.Xml.XmlException) { continue; }
            var root = doc.Root;
            if (root == null || root.Name.LocalName != "territory-type") continue;
            var territories = root.Elements("territory").ToList();
            if (territories.Count == 0) continue;
            var kinds = new Dictionary<string, Zone>();
            foreach (var z in root.Descendants("zone"))
            {
                var nm = (string?)z.Attribute("name") ?? "";
                if (nm.Length == 0 || kinds.ContainsKey(nm)) continue;
                double r = double.TryParse((string?)z.Attribute("r"), NumberStyles.Float, CultureInfo.InvariantCulture, out var rv) ? rv : 80;
                kinds[nm] = new Zone(nm, (string?)z.Attribute("smin") ?? "0", (string?)z.Attribute("smax") ?? "0", (string?)z.Attribute("dmin") ?? "0", (string?)z.Attribute("dmax") ?? "0", r);
            }
            if (!kinds.Keys.Any(k => k.StartsWith("Infected", StringComparison.OrdinalIgnoreCase))) continue;
            var color = (string?)territories[0].Attribute("color") ?? "0";
            root.RemoveNodes();
            areas = Math.Max(areas, 0);
            foreach (var (zone, pos, count) in InfectedZones(buildings, kinds))
            {
                var t = new XElement("territory", new XAttribute("color", color));
                int dmin = Math.Clamp(count / 3, 1, 12), dmax = Math.Clamp(dmin + Math.Max(1, dmin / 2), 2, 18);
                t.Add(ZoneEl(zone.Name, zone.Smin, zone.Smax, dmin.ToString(CultureInfo.InvariantCulture), dmax.ToString(CultureInfo.InvariantCulture), pos, zone.R));
                root.Add(t);
                areas++;
            }
            Save(doc, file);
        }
        return areas;
    }

    /// <summary>Infected where the buildings are: one area per group of buildings, of the kind most of them are.</summary>
    private static IEnumerable<(Zone Zone, P2 Pos, int Count)> InfectedZones(IEnumerable<PlacedBuilding> buildings, Dictionary<string, Zone> kinds)
    {
        Zone? Kind(params string[] names)
        {
            foreach (var n in names) if (kinds.TryGetValue(n, out var z)) return z;
            return null;
        }
        const double cell = 160;
        foreach (var g in buildings.GroupBy(b => ((int)Math.Floor(b.Pos.X / cell), (int)Math.Floor(b.Pos.Z / cell))))
        {
            var list = g.ToList();
            var c = new P2(list.Average(b => b.Pos.X), list.Average(b => b.Pos.Z));
            var top = list.GroupBy(b => b.Model.Kind).OrderByDescending(x => x.Count()).First().Key;
            Zone? z = top switch
            {
                "military" or "tower" or "hangar" => Kind("InfectedArmy", "InfectedVillage"),
                "industrial" or "garage" or "farm" when list.Count >= 3 => Kind("InfectedIndustrial", "InfectedVillage"),
                "hospital" => Kind("InfectedMedic", "InfectedCity", "InfectedVillage"),
                "church" => Kind("InfectedReligious", "InfectedVillage"),
                "civic" => Kind("InfectedPolice", "InfectedCity", "InfectedVillage"),
                _ when list.Count >= 14 => Kind("InfectedCity", "InfectedVillage"),
                _ when list.Count >= 3 => Kind("InfectedVillage", "InfectedVillageTier1"),
                _ => Kind("InfectedSolitude", "InfectedVillage"),
            };
            if (z == null) continue;
            double r = Math.Clamp(Math.Sqrt(list.Max(b => (b.Pos - c).Length * (b.Pos - c).Length)) + 20, 40, 110);
            yield return (z with { R = r }, c, list.Count);
        }
    }

    /// <summary>Good places for an animal: herds of deer and boar at the edge of the woods, farm animals near farms, and so on.</summary>
    private static List<P2> Habitat(World w, string file, int count, int seed)
    {
        file = file.ToLowerInvariant();
        bool farm = file.Contains("cattle") || file.Contains("sheep") || file.Contains("pig") || file.Contains("domestic") || file.Contains("hen");
        bool woods = file.Contains("wolf") || file.Contains("bear") || file.Contains("fox") || file.Contains("boar");
        var spots = new List<(P2 P, double Score)>();
        for (int k = 0; k < count * 40 && spots.Count < count * 6; k++)
        {
            var p = new P2(Noise.Rand(k, seed, 41) * w.L.Size, Noise.Rand(k, seed, 42) * w.L.Size);
            if (!w.OnMap(p, 80) || w.H(p.X, p.Z) < 1 || w.Slope(p.X, p.Z) > 0.4) continue;
            var cov = w.CoverAt(p.X, p.Z);
            if (cov is Cover.Sea or Cover.Water || w.DetailAt(p.X, p.Z) != Detail.None) continue;
            double score = Noise.Rand(k, seed, 43);
            if (farm) score += cov is Cover.Farm or Cover.Farmyard or Cover.Meadow ? 2 : cov == Cover.Residential ? 1 : 0;
            else if (woods) score += cov is Cover.Forest or Cover.Scrub ? 2 : cov is Cover.Meadow ? 1 : 0;
            else score += cov is Cover.Meadow or Cover.Grass or Cover.Farm ? 2 : cov is Cover.Forest ? 1 : 0;
            if (!farm && cov is Cover.Residential or Cover.Commercial or Cover.Industrial) score -= 2;
            spots.Add((p, score));
        }
        return spots.OrderByDescending(s => s.Score).Select(s => s.P).ToList();
    }

    private static P2? Nearest(World w, P2 from, double reach, Func<byte, bool> ok, int seed)
    {
        for (double d = 40; d <= reach; d += 40)
            for (int a = 0; a < 12; a++)
            {
                double ang = (a * 30 + Noise.Rand((int)d, a, seed) * 20) * Math.PI / 180;
                var p = from + new P2(Math.Sin(ang), Math.Cos(ang)) * d;
                if (w.OnMap(p, 10) && ok(w.CoverAt(p.X, p.Z))) return p;
            }
        return null;
    }
}
