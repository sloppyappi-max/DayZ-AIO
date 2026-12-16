using System.Text;
using System.Xml.Linq;

namespace DayZAIO.Core.RealMap;

/// <summary>
/// Loot tiers and loot areas of a generated map, and DayZ's areaflags.map that holds them for the central economy.
/// <para>
/// DayZ only spawns an item with a tier (types.xml &lt;value name="Tier3"/&gt;) in a building that stands in an area
/// painted with that tier, so the tiers decide where the good loot is. The map maker works them out by itself (the
/// land nearest the coast and the player spawns is Tier 1, then Tier 2 and Tier 3 further in, military areas Tier 4) and the user
/// can paint over them.
/// </para>
/// <para>
/// areaflags.map: a 24-byte header (grid width, grid height, world size X, world size Z, bits per usage cell, 0, all
/// little-endian uint32), then the usage layer, then the value (tier) layer. Each layer is a 4096 × 4096 grid stored
/// from the south-west corner, a row at a time from south to north. A cell holds one bit per flag, in the order of the
/// flags in the mission's cfglimitsdefinition.xml: 32 bits for the 17 usage flags, 8 bits for the 5 value flags (and
/// two cells to a byte, low half first, when there are 4 or fewer).
/// </para>
/// </summary>
public static class LootTiers
{
    /// <summary>Cells across the zone grid the tiers are worked out and painted on (north at the top, like the preview).</summary>
    public const int N = 512;
    /// <summary>Cells across areaflags.map, like DayZ's own maps.</summary>
    public const int FlagGrid = 4096;
    public const string DataFile = "loot.dat";
    public const string FlagsFile = "areaflags.map";

    // what is on a zone cell (our own bits; Sea isn't a DayZ flag)
    public const byte Sea = 1, Military = 2, Coast = 4, Town = 8, Village = 16, Farm = 32, Industrial = 64, Hunting = 128;
    /// <summary>The DayZ usage flag for each of our area bits.</summary>
    public static readonly (byte Bit, string Flag)[] Areas =
    {
        (Military, "Military"), (Coast, "Coast"), (Town, "Town"), (Village, "Village"), (Farm, "Farm"), (Industrial, "Industrial"), (Hunting, "Hunting"),
    };

    // painted cells: 0 = worked out by the app, 1–4 = that tier, NoLoot = no tiered loot at all
    public const byte Auto = 0, NoLoot = 5;
    public static readonly string[] TierFlags = { "Tier1", "Tier2", "Tier3", "Tier4" };

    // how the app draws the boundaries between Tier 1, 2 and 3
    public const string ByShare = "share", ByCoast = "coast", BySpawns = "spawns";
    public const int MaxRegions = 200, MaxRegionPoints = 400;

    /// <summary>
    /// How the app works out the tiers. Mode "share": Tier1 and Tier2 are percentages of the land, from the coast and the
    /// spawns inland. Mode "coast" or "spawns": Tier 1 up to Dist1 metres from the coast (or from the nearest player
    /// spawn), Tier 2 up to Dist2, Tier 3 beyond, and Tier 4 from Dist4 on (0: only military areas). Regions are tier
    /// zones the user drew, laid over that in order; what was painted goes on top of everything.
    /// </summary>
    public sealed class Settings
    {
        public int Tier1 { get; set; } = 30;
        public int Tier2 { get; set; } = 35;
        /// <summary>Military areas get Tier 4 (Tier 3 when they are in the Tier 1 land).</summary>
        public bool MilitaryTier4 { get; set; } = true;
        /// <summary>Where two tiers meet, a thin band gets both, so the change isn't a hard line (DayZ's maps do this too).</summary>
        public bool Blend { get; set; } = true;
        public string Mode { get; set; } = ByShare;
        public int Dist1 { get; set; } = 1500;
        public int Dist2 { get; set; } = 4000;
        public int Dist4 { get; set; }
        public List<Region> Regions { get; set; } = new();

        public Settings Clamped()
        {
            int t1 = Math.Clamp(Tier1, 0, 100);
            int d1 = Math.Clamp(Dist1, 0, 100_000);
            return new Settings
            {
                Tier1 = t1, Tier2 = Math.Clamp(Tier2, 0, 100 - t1), MilitaryTier4 = MilitaryTier4, Blend = Blend,
                Mode = Mode is ByCoast or BySpawns ? Mode : ByShare,
                Dist1 = d1, Dist2 = Math.Clamp(Dist2, d1, 100_000), Dist4 = Math.Clamp(Dist4, 0, 100_000),
                Regions = (Regions ?? new()).Where(r => r != null).Take(MaxRegions).Select(r => r.Clamped()).Where(r => r.Points.Count >= 6).ToList(),
            };
        }
    }

    /// <summary>A tier zone the user drew: everything inside gets Tier (1–4, or NoLoot). Points: x, z, x, z… in metres.</summary>
    public sealed class Region
    {
        public string Name { get; set; } = "";
        public int Tier { get; set; } = 4;
        public bool On { get; set; } = true;
        public List<double> Points { get; set; } = new();

        public Region Clamped()
        {
            var pts = (Points ?? new()).Take(MaxRegionPoints * 2).Select(v => double.IsFinite(v) ? Math.Clamp(v, -1e6, 1e6) : 0).ToList();
            if (pts.Count % 2 == 1) pts.RemoveAt(pts.Count - 1);
            var name = (Name ?? "").Trim();
            return new Region { Name = name.Length > 60 ? name[..60] : name, Tier = Math.Clamp(Tier, 1, NoLoot), On = On, Points = pts };
        }
    }

    /// <summary>The zone grid of one map: how far each cell is from the spawns, what is on it and what the user painted.</summary>
    public sealed class Zones
    {
        public int Size { get; init; }
        /// <summary>0–254: the share of the land that is nearer the coast and the spawns than this cell (255 for sea).</summary>
        public byte[] Score { get; init; } = new byte[N * N];
        public byte[] Usage { get; init; } = new byte[N * N];
        public byte[] Paint { get; set; } = new byte[N * N];
        /// <summary>Metres from the coast (from the spawn band when the map has no sea), and from the nearest player spawn. Null in maps made before v2.7.</summary>
        public ushort[]? Coast { get; init; }
        public ushort[]? Spawn { get; init; }
        public double Cell => Size / (double)N;
    }

    // ------------------------------------------------------------------ working them out
    /// <summary>Works out the zones of a generated map.</summary>
    public static Zones Make(World w)
    {
        int size = w.L.Size;
        var z = new Zones { Size = size };
        double cell = z.Cell;
        var towns = w.Names.Where(p => p.Type is "Capital" or "City").Select(p => p.Pos).ToList();

        // what is on each cell: nine looks at the land cover
        Parallel.For(0, N, r =>
        {
            for (int c = 0; c < N; c++)
            {
                int sea = 0, mil = 0, res = 0, farm = 0, ind = 0, wild = 0;
                for (int k = 0; k < 9; k++)
                {
                    double x = (c + (k % 3 + 0.5) / 3) * cell, zz = size - (r + (k / 3 + 0.5) / 3) * cell;
                    switch (w.CoverAt(x, zz))
                    {
                        case Cover.Sea: sea++; break;
                        case Cover.Military: mil++; break;
                        case Cover.Residential or Cover.Commercial: res++; break;
                        case Cover.Farm or Cover.Farmyard or Cover.Orchard: farm++; break;
                        case Cover.Industrial: ind++; break;
                        case Cover.Forest or Cover.Scrub or Cover.Wetland: wild++; break;
                    }
                }
                byte u = 0;
                if (sea >= 5) u |= Sea;
                else
                {
                    if (mil >= 2) u |= Military;
                    if (ind >= 3) u |= Industrial;
                    if (farm >= 3) u |= Farm;
                    if (wild >= 5) u |= Hunting;
                    if (res >= 3)
                    {
                        var p = new P2((c + 0.5) * cell, size - (r + 0.5) * cell);
                        u |= towns.Any(t => (t - p).Length < 1500) ? Town : Village;
                    }
                }
                z.Usage[r * N + c] = u;
            }
        });

        // the coast: land within about 300 m of the sea
        bool anySea = z.Usage.Any(u => (u & Sea) != 0);
        var seaDist = anySea ? Chamfer(z.Usage, cell) : null;
        if (seaDist != null)
            for (int i = 0; i < seaDist.Length; i++) if ((z.Usage[i] & Sea) == 0 && seaDist[i] <= 300) z.Usage[i] |= Coast;

        // how far in: from the sea (or the map edge when there is none), and from the player spawns, as a share of the land.
        // Both together make bands that follow the coast, a bit further in where nobody starts.
        var spawns = w.Spawns.Count > 0 ? w.Spawns.ToList() : new List<P2> { new(size / 2.0, size / 2.0) };
        var far = new float[N * N];
        var coastM = new ushort[N * N];
        var spawnM = new ushort[N * N];
        Parallel.For(0, N, r =>
        {
            for (int c = 0; c < N; c++)
            {
                var p = new P2((c + 0.5) * cell, size - (r + 0.5) * cell);
                double best = double.MaxValue;
                foreach (var s in spawns) best = Math.Min(best, (s - p).Length);
                // with no sea, players start in a band about 450 m in from the edge (WorldGen.Spawns): that band is the "coast"
                double inland = seaDist != null ? seaDist[r * N + c] : Math.Max(0, Math.Min(Math.Min(p.X, p.Z), Math.Min(size - p.X, size - p.Z)) - 450);
                far[r * N + c] = (float)(0.6 * inland + 0.4 * best);
                coastM[r * N + c] = (ushort)Math.Clamp(Math.Round(inland), 0, ushort.MaxValue);
                spawnM[r * N + c] = (ushort)Math.Clamp(Math.Round(best), 0, ushort.MaxValue);
            }
        });
        // rounder bands: soften the bumps around each spawn (about 250 m)
        far = FloatGrid.Blur(far, N, Math.Max(1, (int)Math.Round(250 / cell)), 2);
        Rank(far, z.Usage, z.Score);
        return new Zones { Size = size, Score = z.Score, Usage = z.Usage, Paint = z.Paint, Coast = coastM, Spawn = spawnM };
    }

    /// <summary>Metres from every zone cell to the nearest sea cell (a two-pass chamfer distance, close to straight-line).</summary>
    internal static float[] Chamfer(byte[] usage, double cell)
    {
        const float A = 1f, B = 1.4142f;
        var d = new float[N * N];
        for (int i = 0; i < d.Length; i++) d[i] = (usage[i] & Sea) != 0 ? 0 : float.MaxValue / 4;
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                int i = r * N + c; float v = d[i];
                if (c > 0) v = Math.Min(v, d[i - 1] + A);
                if (r > 0)
                {
                    v = Math.Min(v, d[i - N] + A);
                    if (c > 0) v = Math.Min(v, d[i - N - 1] + B);
                    if (c < N - 1) v = Math.Min(v, d[i - N + 1] + B);
                }
                d[i] = v;
            }
        for (int r = N - 1; r >= 0; r--)
            for (int c = N - 1; c >= 0; c--)
            {
                int i = r * N + c; float v = d[i];
                if (c < N - 1) v = Math.Min(v, d[i + 1] + A);
                if (r < N - 1)
                {
                    v = Math.Min(v, d[i + N] + A);
                    if (c < N - 1) v = Math.Min(v, d[i + N + 1] + B);
                    if (c > 0) v = Math.Min(v, d[i + N - 1] + B);
                }
                d[i] = v;
            }
        for (int i = 0; i < d.Length; i++) d[i] = (float)(d[i] * cell);
        return d;
    }

    /// <summary>Turns distances into 0–254 by their place among the land cells (sea is 255).</summary>
    internal static void Rank(float[] far, byte[] usage, byte[] score)
    {
        var land = Enumerable.Range(0, far.Length).Where(i => (usage[i] & Sea) == 0).OrderBy(i => far[i]).ToArray();
        Array.Fill(score, (byte)255);
        for (int k = 0; k < land.Length; k++) score[land[k]] = (byte)Math.Min(254, 255L * k / Math.Max(1, land.Length));
    }

    /// <summary>
    /// The tier of every zone cell (0 = no tiered loot, 1–4): worked out (by share of the land or by distance), then the
    /// tier zones in order, then what the user painted on top.
    /// </summary>
    public static byte[] Tiers(Zones z, Settings s)
    {
        s = s.Clamped();
        double t1 = s.Tier1 * 2.55, t2 = (s.Tier1 + s.Tier2) * 2.55;
        var dist = s.Mode == ByCoast ? z.Coast : s.Mode == BySpawns ? z.Spawn : null;
        var regions = RegionTiers(z, s.Regions);
        var t = new byte[N * N];
        for (int i = 0; i < t.Length; i++)
        {
            byte p = z.Paint[i];
            if (p is >= 1 and <= 4) { t[i] = p; continue; }
            if (p == NoLoot || (z.Usage[i] & Sea) != 0) continue;
            byte tier;
            if (dist != null)
            {
                int d = dist[i];
                tier = d < s.Dist1 ? (byte)1 : d < s.Dist2 ? (byte)2 : (byte)3;
                if (s.Dist4 > 0 && d >= s.Dist4) tier = 4;
            }
            else tier = z.Score[i] < t1 ? (byte)1 : z.Score[i] < t2 ? (byte)2 : (byte)3;
            if (s.MilitaryTier4 && (z.Usage[i] & Military) != 0) tier = tier == 1 ? (byte)3 : (byte)4;
            if (regions != null && regions[i] != 0) tier = regions[i] == NoLoot ? (byte)0 : regions[i];
            t[i] = tier;
        }
        return t;
    }

    /// <summary>The tier zones on the zone grid (0 where there is none; a later zone covers an earlier one). Null with no zones.</summary>
    public static byte[]? RegionTiers(Zones z, IEnumerable<Region>? regions)
    {
        var list = (regions ?? Enumerable.Empty<Region>()).Where(r => r is { On: true } && r.Points.Count >= 6).ToList();
        if (list.Count == 0) return null;
        var mask = new byte[N * N];
        double cell = z.Cell;
        foreach (var reg in list)
        {
            int k = reg.Points.Count / 2;
            // in zone cells: columns from the west, rows from the north
            var xs = new double[k]; var ys = new double[k];
            for (int j = 0; j < k; j++) { xs[j] = reg.Points[2 * j] / cell; ys[j] = (z.Size - reg.Points[2 * j + 1]) / cell; }
            int r0 = Math.Max(0, (int)Math.Floor(ys.Min())), r1 = Math.Min(N - 1, (int)Math.Ceiling(ys.Max()));
            byte tier = (byte)Math.Clamp(reg.Tier, 1, NoLoot);
            var cross = new List<double>();
            for (int r = r0; r <= r1; r++)
            {
                double yc = r + 0.5;
                cross.Clear();
                for (int a = 0, b = k - 1; a < k; b = a++)
                    if ((ys[a] > yc) != (ys[b] > yc)) cross.Add(xs[a] + (yc - ys[a]) / (ys[b] - ys[a]) * (xs[b] - xs[a]));
                cross.Sort();
                for (int q = 0; q + 1 < cross.Count; q += 2)
                    for (int c = Math.Max(0, (int)Math.Ceiling(cross[q] - 0.5)); c <= Math.Min(N - 1, (int)Math.Floor(cross[q + 1] - 0.5)); c++)
                        mask[r * N + c] = tier;
            }
        }
        return mask;
    }

    /// <summary>How much of the land has each tier: [none, Tier1 … Tier4] in percent.</summary>
    public static double[] Shares(Zones z, byte[] tiers)
    {
        var n = new int[5];
        int land = 0;
        for (int i = 0; i < tiers.Length; i++)
        {
            if ((z.Usage[i] & Sea) != 0 && tiers[i] == 0) continue;
            land++; n[Math.Min(4, (int)tiers[i])]++;
        }
        return n.Select(v => land == 0 ? 0 : Math.Round(100.0 * v / land, 1)).ToArray();
    }

    // ------------------------------------------------------------------ the map's own copy
    // version 1: score, usage, paint. Version 2 adds the coast and spawn distances (ushort metres).
    public static void Save(string file, Zones z)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        bool dist = z.Coast is { Length: N * N } && z.Spawn is { Length: N * N };
        using var bw = new BinaryWriter(File.Create(file));
        bw.Write(Encoding.ASCII.GetBytes("DZLT"));
        bw.Write(dist ? 2 : 1); bw.Write(N); bw.Write(z.Size);
        bw.Write(z.Score); bw.Write(z.Usage); bw.Write(z.Paint);
        if (!dist) return;
        foreach (var v in z.Coast!) bw.Write(v);
        foreach (var v in z.Spawn!) bw.Write(v);
    }

    public static Zones? Load(string file)
    {
        if (!File.Exists(file)) return null;
        using var br = new BinaryReader(File.OpenRead(file));
        if (Encoding.ASCII.GetString(br.ReadBytes(4)) != "DZLT") return null;
        int version = br.ReadInt32();
        if (version is not (1 or 2) || br.ReadInt32() != N) return null;
        int size = br.ReadInt32();
        var score = br.ReadBytes(N * N); var usage = br.ReadBytes(N * N); var paint = br.ReadBytes(N * N);
        if (paint.Length != N * N) return null;
        ushort[]? coast = null, spawn = null;
        if (version == 2)
        {
            coast = new ushort[N * N]; spawn = new ushort[N * N];
            try
            {
                for (int i = 0; i < coast.Length; i++) coast[i] = br.ReadUInt16();
                for (int i = 0; i < spawn.Length; i++) spawn[i] = br.ReadUInt16();
            }
            catch (EndOfStreamException) { coast = spawn = null; }
        }
        return new Zones { Size = size, Score = score, Usage = usage, Paint = paint, Coast = coast, Spawn = spawn };
    }

    /// <summary>A distance layer as bytes for the page (little-endian ushort), or "" when the map has none.</summary>
    public static string DistBase64(ushort[]? d)
    {
        if (d == null) return "";
        var b = new byte[d.Length * 2];
        Buffer.BlockCopy(d, 0, b, 0, b.Length);
        if (!BitConverter.IsLittleEndian)
            for (int i = 0; i < b.Length; i += 2) (b[i], b[i + 1]) = (b[i + 1], b[i]);
        return Convert.ToBase64String(b);
    }

    /// <summary>
    /// The zone cells of the loot buildings in a mission's mapgrouppos.xml (one entry per building; the page counts them
    /// per tier). Empty when the file is missing or unreadable.
    /// </summary>
    public static int[] BuildingCells(string posFile, int size)
    {
        if (!File.Exists(posFile) || size <= 0) return Array.Empty<int>();
        var cells = new List<int>();
        double cell = size / (double)N;
        try
        {
            foreach (var line in File.ReadLines(posFile))
            {
                int at = line.IndexOf(" pos=\"", StringComparison.Ordinal);
                if (at < 0 || !line.Contains("<group", StringComparison.Ordinal)) continue;
                int start = at + 6, end = line.IndexOf('"', start);
                if (end < 0) continue;
                var p = line[start..end].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 3 || !double.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
                    || !double.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var zz)) continue;
                if (x < 0 || zz < 0 || x >= size || zz >= size) continue;
                int c = Math.Clamp((int)(x / cell), 0, N - 1), r = Math.Clamp((int)((size - zz) / cell), 0, N - 1);
                cells.Add(r * N + c);
            }
        }
        catch (IOException) { return Array.Empty<int>(); }
        return cells.ToArray();
    }

    // ------------------------------------------------------------------ areaflags.map
    /// <summary>The usage and value flags of a mission, in order (their place is their bit).</summary>
    public static (List<string> Usage, List<string> Value) FlagNames(string limitsFile)
    {
        var usage = new List<string>(); var value = new List<string>();
        if (File.Exists(limitsFile))
        {
            var doc = XDocument.Load(limitsFile);
            usage.AddRange(doc.Descendants("usageflags").Elements("usage").Select(e => (string?)e.Attribute("name") ?? "").Where(n => n.Length > 0));
            value.AddRange(doc.Descendants("valueflags").Elements("value").Select(e => (string?)e.Attribute("name") ?? "").Where(n => n.Length > 0));
        }
        if (usage.Count == 0)
            usage.AddRange(new[] { "Military", "Police", "Medic", "Firefighter", "Industrial", "Farm", "Coast", "Town", "Village", "Hunting", "Office", "School", "Prison", "Lunapark", "SeasonalEvent", "ContaminatedArea", "Historical" });
        if (value.Count == 0) value.AddRange(new[] { "Tier1", "Tier2", "Tier3", "Tier4", "Unique" });
        return (usage, value);
    }

    /// <summary>Bits a cell needs for this many flags: 4, 8, 16 or 32.</summary>
    public static int BitsFor(int flags) => flags <= 4 ? 4 : flags <= 8 ? 8 : flags <= 16 ? 16 : 32;

    /// <summary>
    /// Writes areaflags.map into a mission folder from the zones and settings, with the flag order of the mission's
    /// cfglimitsdefinition.xml. Returns the tier shares written.
    /// </summary>
    public static double[] WriteFlags(string missionDir, Zones z, Settings s, string? template = null)
    {
        var tiers = Tiers(z, s);
        var (usageNames, valueNames) = FlagNames(Path.Combine(missionDir, "cfglimitsdefinition.xml"));
        // what to write for each zone cell
        var usageOf = new uint[256];
        // only the small places DayZ's own maps mark (bases, factories, the coast): kinds of land marked over much of the
        // map crash DayZ Server ("Integer division by zero")
        for (int u = 0; u < 256; u++)
            foreach (var (bit, flag) in Areas)
                if ((u & bit) != 0 && MarkedUsage.Contains(flag) && usageNames.IndexOf(flag) is int k and >= 0 and < 32) usageOf[u] |= 1u << k;
        var tierBit = new uint[5];
        for (int t = 1; t <= 4; t++) if (valueNames.IndexOf(TierFlags[t - 1]) is int k and >= 0 and < 32) tierBit[t] = 1u << k;
        var value = new uint[N * N];
        for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                int i = r * N + c;
                uint v = tierBit[tiers[i]];
                if (s.Blend && v != 0)
                {
                    // a cell next to another tier gets that one too
                    if (c > 0) v |= tierBit[tiers[i - 1]];
                    if (c < N - 1) v |= tierBit[tiers[i + 1]];
                    if (r > 0) v |= tierBit[tiers[i - N]];
                    if (r < N - 1) v |= tierBit[tiers[i + N]];
                }
                value[i] = v;
            }
        int usageBits = BitsFor(usageNames.Count), valueBits = BitsFor(valueNames.Count), grid = FlagGrid;
        // the header's last number: the bits of a value cell (a 0 there made DayZ Server divide by zero)
        uint sixth = (uint)valueBits;
        // laid out like DayZ's own file of a map that loads (Chernarus's): its cells across, cell sizes and header
        if (template != null && FormatOf(template) is FlagFormat tf)
        {
            usageBits = Math.Max(usageBits, tf.UsageBits);
            valueBits = Math.Max(valueBits, tf.ValueBits);
            if (tf.Width == tf.Height && tf.Width is >= 256 and <= 16384 && tf.Width % 2 == 0) grid = tf.Width;
            sixth = tf.Sixth == (uint)tf.ValueBits ? (uint)valueBits : tf.Sixth;
        }
        var file = Path.Combine(missionDir, FlagsFile);
        var tmp = file + ".tmp";
        using (var bw = new BinaryWriter(new BufferedStream(File.Create(tmp), 1 << 20)))
        {
            foreach (var h in new uint[] { (uint)grid, (uint)grid, (uint)z.Size, (uint)z.Size, (uint)usageBits, sixth }) bw.Write(h);
            var zoneCol = new int[grid];
            for (int c = 0; c < grid; c++) zoneCol[c] = Math.Min(N - 1, c * N / grid);
            WriteLayer(bw, grid, usageBits, (row, col) => usageOf[z.Usage[row * N + zoneCol[col]]]);
            WriteLayer(bw, grid, valueBits, (row, col) => value[row * N + zoneCol[col]]);
        }
        File.Move(tmp, file, true);
        return Shares(z, tiers);
    }

    /// <summary>One layer, south row first; zone rows are north first, so they are read bottom up.</summary>
    private static void WriteLayer(BinaryWriter bw, int grid, int bits, Func<int, int, uint> cell)
    {
        for (int r = 0; r < grid; r++)
        {
            int zoneRow = N - 1 - Math.Min(N - 1, r * N / grid);
            switch (bits)
            {
                case 32: for (int c = 0; c < grid; c++) bw.Write(cell(zoneRow, c)); break;
                case 16: for (int c = 0; c < grid; c++) bw.Write((ushort)cell(zoneRow, c)); break;
                case 8: for (int c = 0; c < grid; c++) bw.Write((byte)cell(zoneRow, c)); break;
                default: for (int c = 0; c < grid; c += 2) bw.Write((byte)((cell(zoneRow, c) & 15) | ((cell(zoneRow, c + 1) & 15) << 4))); break;
            }
        }
    }

    /// <summary>
    /// An areaflags.map's layout from its header and length: cells across and down, the world size, the header's 5th and
    /// 6th numbers, and the bits of a usage and a value cell.
    /// </summary>
    public sealed record FlagFormat(int Width, int Height, int SizeX, int SizeZ, uint Fifth, uint Sixth, int UsageBits, int ValueBits)
    {
        public override string ToString() => $"{Width}×{Height} cells, {SizeX}×{SizeZ} m, header ends {Fifth} {Sixth} ({UsageBits}-bit usage, {ValueBits}-bit value cells)";
    }

    /// <summary>The layout of an areaflags.map, or null when it isn't there or its header and length don't fit together.</summary>
    public static FlagFormat? FormatOf(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            using var f = File.OpenRead(file);
            if (f.Length < 24) return null;
            using var r = new BinaryReader(f);
            var h = Enumerable.Range(0, 6).Select(_ => r.ReadUInt32()).ToArray();
            if (h[0] is 0 or > 65536 || h[1] is 0 or > 65536 || h[2] is < 500 or > 100_000 || h[3] is < 500 or > 100_000) return null;
            long cells = (long)h[0] * h[1], bits = (f.Length - 24) * 8;
            if (bits % cells != 0) return null;
            int total = (int)(bits / cells), ub = (int)h[4], vb = total - ub;
            if (ub is not (4 or 8 or 16 or 32) || vb is not (4 or 8 or 16 or 32)) return null;
            return new FlagFormat((int)h[0], (int)h[1], (int)h[2], (int)h[3], h[4], h[5], ub, vb);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Whether an areaflags.map laid out like DayZ's file (template) has another 6th header number than it; with fix, that
    /// number is set to the template's. A file laid out another way can't be fixed like this (the map is made again).
    /// </summary>
    public static bool FixHeader(string file, string template, bool fix)
    {
        if (FormatOf(file) is not FlagFormat a || FormatOf(template) is not FlagFormat t) return false;
        if (a.Width != t.Width || a.Height != t.Height || a.UsageBits != t.UsageBits || a.ValueBits != t.ValueBits || a.Sixth == t.Sixth) return false;
        if (fix)
        {
            using var f = new FileStream(file, FileMode.Open, FileAccess.Write);
            f.Position = 20;
            f.Write(BitConverter.GetBytes(t.Sixth));
        }
        return true;
    }

    /// <summary>
    /// The map's size in metres from an areaflags.map's header (its world size X), or null when the file isn't there or
    /// doesn't look like one. Every map's mission has one, so this says how big a modded map is.
    /// </summary>
    public static int? WorldSizeOf(string file)
    {
        try
        {
            if (!File.Exists(file)) return null;
            using var f = File.OpenRead(file);
            if (f.Length < 24) return null;
            using var r = new BinaryReader(f);
            uint gw = r.ReadUInt32(), gh = r.ReadUInt32(), sx = r.ReadUInt32(), sz = r.ReadUInt32();
            if (gw is 0 or > 65536 || gh is 0 or > 65536 || sx is < 500 or > 100_000 || sz is < 500 or > 100_000) return null;
            return (int)sx;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // ------------------------------------------------------------------ every flag somewhere on the map
    private static uint[] ReadLayer(BinaryReader br, long cells, int bits)
    {
        var l = new uint[cells];
        switch (bits)
        {
            case 32: for (long i = 0; i < cells; i++) l[i] = br.ReadUInt32(); break;
            case 16: for (long i = 0; i < cells; i++) l[i] = br.ReadUInt16(); break;
            case 8: for (long i = 0; i < cells; i++) l[i] = br.ReadByte(); break;
            default: for (long i = 0; i < cells; i += 2) { byte b = br.ReadByte(); l[i] = (uint)(b & 15); if (i + 1 < cells) l[i + 1] = (uint)(b >> 4); } break;
        }
        return l;
    }

    private static void WriteLayer(BinaryWriter bw, uint[] l, int bits)
    {
        switch (bits)
        {
            case 32: foreach (var c in l) bw.Write(c); break;
            case 16: foreach (var c in l) bw.Write((ushort)c); break;
            case 8: foreach (var c in l) bw.Write((byte)c); break;
            default: for (long i = 0; i < l.Length; i += 2) bw.Write((byte)((l[i] & 15) | ((i + 1 < l.Length ? l[i + 1] & 15 : 0) << 4))); break;
        }
    }

    /// <summary>An areaflags.map read whole: its layout, its 24 header bytes and its two layers (rows as in the file, south first).</summary>
    public sealed record FlagLayers(FlagFormat Format, byte[] Header, uint[] Usage, uint[] Value);

    public static FlagLayers? ReadLayers(string file)
    {
        if (FormatOf(file) is not FlagFormat f) return null;
        using var br = new BinaryReader(new BufferedStream(File.OpenRead(file), 1 << 20));
        long cells = (long)f.Width * f.Height;
        var header = br.ReadBytes(24);
        var u = ReadLayer(br, cells, f.UsageBits);
        var v = ReadLayer(br, cells, f.ValueBits);
        return new FlagLayers(f, header, u, v);
    }

    public static void WriteLayers(string file, FlagLayers l)
    {
        var tmp = file + ".tmp";
        using (var bw = new BinaryWriter(new BufferedStream(File.Create(tmp), 1 << 20)))
        {
            bw.Write(l.Header);
            WriteLayer(bw, l.Usage, l.Format.UsageBits);
            WriteLayer(bw, l.Value, l.Format.ValueBits);
        }
        File.Move(tmp, file, true);
    }

    /// <summary>
    /// What an areaflags.map holds, in a line for the report: the share of the map with each value and usage flag, the
    /// most common sets of values in a cell, and the cells with none. Null when it can't be read.
    /// </summary>
    public static string? Describe(string file, string limitsFile)
    {
        if (ReadLayers(file) is not FlagLayers l) return null;
        var (un, vn) = FlagNames(limitsFile);
        double n = l.Usage.Length;
        string Pct(long k) => $"{100 * k / n:0.##}%";
        string Name(IReadOnlyList<string> names, int b) => b < names.Count ? names[b] : "bit " + b;
        string Bits(uint[] layer, int bits, IReadOnlyList<string> names)
        {
            var count = new long[bits];
            long none = 0;
            foreach (var c in layer) { if (c == 0) none++; for (int b = 0; b < bits; b++) if ((c >> b & 1) != 0) count[b]++; }
            return string.Join(", ", Enumerable.Range(0, bits).Where(b => count[b] > 0).Select(b => $"{Name(names, b)} {Pct(count[b])}")) + $", none {Pct(none)}";
        }
        var sets = l.Value.GroupBy(c => c).Select(g => (Set: g.Key, N: g.LongCount())).OrderByDescending(x => x.N).Take(8)
            .Select(x => $"{(x.Set == 0 ? "none" : string.Join("+", Enumerable.Range(0, 32).Where(b => (x.Set >> b & 1) != 0).Select(b => Name(vn, b))))} {Pct(x.N)}");
        return $"values: {Bits(l.Value, l.Format.ValueBits, vn)}; most common value sets: {string.Join(", ", sets)}; places: {Bits(l.Usage, l.Format.UsageBits, un)}.";
    }

    /// <summary>How many cells of an areaflags.map have each usage and each value flag (by bit), or null when it can't be read.</summary>
    public static (long[] Usage, long[] Value)? CountFlags(string file)
    {
        if (FormatOf(file) is not FlagFormat f) return null;
        using var br = new BinaryReader(new BufferedStream(File.OpenRead(file), 1 << 20));
        br.BaseStream.Position = 24;
        long cells = (long)f.Width * f.Height;
        static long[] Count(uint[] l, int bits) { var n = new long[bits]; foreach (var c in l) for (int b = 0; b < bits; b++) if ((c >> b & 1) != 0) n[b]++; return n; }
        var u = ReadLayer(br, cells, f.UsageBits);
        var v = ReadLayer(br, cells, f.ValueBits);
        return (Count(u, f.UsageBits), Count(v, f.ValueBits));
    }

    /// <summary>The usage and value flags of the mission's cfglimitsdefinition.xml that no cell of an areaflags.map has (for the check).</summary>
    public static List<string> MissingFlags(string file, string limitsFile)
    {
        var missing = new List<string>();
        if (ReadLayers(file) is not FlagLayers l) return missing;
        var (usageNames, valueNames) = FlagNames(limitsFile);
        uint uAll = 0, vAll = 0;
        foreach (var c in l.Usage) uAll |= c;
        foreach (var c in l.Value) vAll |= c;
        missing.AddRange(Enumerable.Range(0, Math.Min(usageNames.Count, l.Format.UsageBits)).Where(k => (uAll >> k & 1) == 0).Select(k => usageNames[k]));
        missing.AddRange(Enumerable.Range(0, Math.Min(valueNames.Count, l.Format.ValueBits)).Where(k => (vAll >> k & 1) == 0).Select(k => valueNames[k]));
        return missing;
    }

    /// <summary>The usage flags DayZ's own loot tiers files mark: small places (bases, factories, the coast), not kinds of land.</summary>
    public static readonly string[] MarkedUsage = { "Military", "Industrial", "Coast" };

    /// <summary>Kinds of land older versions marked over much of the map (DayZ's own files mark them on well under 1%).</summary>
    private static readonly string[] LandUsage = { "Farm", "Hunting", "Village", "Town" };

    /// <summary>Flags version 2.13.5 put on every town cell (and Unique on every Tier 4 cell) when they were nowhere on the map.</summary>
    private static readonly string[] FilledUsage = { "Police", "Medic", "Firefighter", "Coast", "Office", "School", "Prison", "Lunapark", "SeasonalEvent", "ContaminatedArea", "Historical" };

    /// <summary>
    /// Takes out of a map's areaflags.map what older versions of the app marked and DayZ's own maps don't: kinds of land
    /// (Farm, Hunting, Village, Town) over much of the map (when they are on more than 5% of it), and the flags 2.13.5
    /// put on every town cell. DayZ Server crashed with "Integer division by zero" on Tuzla's Hunting cells in its
    /// north-east corner. The loot tiers (values) stay. A file like DayZ's own isn't changed. Returns what was (or with
    /// fix false, would be) taken out.
    /// </summary>
    public static List<string> ThinUsage(string file, string limitsFile, bool fix)
    {
        var done = new List<string>();
        if (ReadLayers(file) is not FlagLayers l) return done;
        var (usageNames, valueNames) = FlagNames(limitsFile);
        uint Mask(IEnumerable<string> names, List<string> all) =>
            names.Select(n => all.IndexOf(n)).Where(k => k is >= 0 and < 32).Aggregate(0u, (a, k) => a | 1u << k);
        uint land = Mask(LandUsage, usageNames), filled = Mask(FilledUsage, usageNames);
        uint unique = Mask(new[] { "Unique" }, valueNames), tier4 = Mask(new[] { "Tier4" }, valueNames);
        long cells = l.Usage.Length, landCells = 0, filledCells = 0;
        foreach (var c in l.Usage)
        {
            if ((c & land) != 0) landCells++;
            if (filled != 0 && System.Numerics.BitOperations.PopCount(filled) >= 5 && (c & filled) == filled) filledCells++;
        }
        bool thinLand = land != 0 && landCells > cells / 20, unfill = filledCells > 0;
        if (!thinLand && !unfill) return done;
        if (thinLand) done.Add($"{string.Join(", ", LandUsage.Where(n => usageNames.Contains(n)))} marked on {100.0 * landCells / cells:0}% of the map");
        if (unfill) done.Add($"{string.Join(", ", FilledUsage.Where(n => usageNames.Contains(n)))} marked on every town cell");
        if (!fix) return done;
        for (long i = 0; i < cells; i++)
        {
            uint c = l.Usage[i];
            if (unfill && (c & filled) == filled) c &= ~filled;
            if (thinLand) c &= ~land;
            l.Usage[i] = c;
        }
        if (unfill && unique != 0 && tier4 != 0)
            for (long i = 0; i < cells; i++) if ((l.Value[i] & tier4) != 0) l.Value[i] &= ~unique; // Unique went on every Tier 4 cell
        WriteLayers(file, l);
        return done;
    }

    /// <summary>Reads one cell of an areaflags.map (for checks): its usage and value bits at a place on the map.</summary>
    public static (uint Usage, uint Value) ReadCell(string file, double x, double z)
    {
        using var br = new BinaryReader(File.OpenRead(file));
        var h = Enumerable.Range(0, 6).Select(_ => br.ReadUInt32()).ToArray();
        int w = (int)h[0], hgt = (int)h[1], ub = (int)h[4];
        int c = Math.Clamp((int)(x / h[2] * w), 0, w - 1), r = Math.Clamp((int)(z / h[3] * hgt), 0, hgt - 1);
        long usageBytes = (long)w * hgt * ub / 8;
        long valueBytes = br.BaseStream.Length - 24 - usageBytes;
        int vb = (int)(valueBytes * 8 / ((long)w * hgt));
        long cellNo = (long)r * w + c;
        br.BaseStream.Position = 24 + cellNo * ub / 8;
        uint usage = ub == 32 ? br.ReadUInt32() : br.ReadUInt16();
        br.BaseStream.Position = 24 + usageBytes + cellNo * vb / 8;
        uint value = br.ReadByte();
        if (vb == 4) value = (cellNo & 1) == 0 ? value & 15 : value >> 4;
        return (usage, value);
    }
}
