using System.Text;
using System.Xml.Linq;

namespace DayZModMaker.Core.RealMap;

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

    /// <summary>How the app works out the tiers. Tier1 and Tier2 are percentages of the land, from the coast and the spawns inland.</summary>
    public sealed class Settings
    {
        public int Tier1 { get; set; } = 30;
        public int Tier2 { get; set; } = 35;
        /// <summary>Military areas get Tier 4 (Tier 3 when they are in the Tier 1 land).</summary>
        public bool MilitaryTier4 { get; set; } = true;
        /// <summary>Where two tiers meet, a thin band gets both, so the change isn't a hard line (DayZ's maps do this too).</summary>
        public bool Blend { get; set; } = true;

        public Settings Clamped()
        {
            int t1 = Math.Clamp(Tier1, 0, 100);
            return new Settings { Tier1 = t1, Tier2 = Math.Clamp(Tier2, 0, 100 - t1), MilitaryTier4 = MilitaryTier4, Blend = Blend };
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
            }
        });
        // rounder bands: soften the bumps around each spawn (about 250 m)
        far = FloatGrid.Blur(far, N, Math.Max(1, (int)Math.Round(250 / cell)), 2);
        Rank(far, z.Usage, z.Score);
        return z;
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

    /// <summary>The tier of every zone cell (0 = no tiered loot, 1–4): worked out, then what the user painted on top.</summary>
    public static byte[] Tiers(Zones z, Settings s)
    {
        s = s.Clamped();
        double t1 = s.Tier1 * 2.55, t2 = (s.Tier1 + s.Tier2) * 2.55;
        var t = new byte[N * N];
        for (int i = 0; i < t.Length; i++)
        {
            byte p = z.Paint[i];
            if (p is >= 1 and <= 4) { t[i] = p; continue; }
            if (p == NoLoot || (z.Usage[i] & Sea) != 0) continue;
            byte tier = z.Score[i] < t1 ? (byte)1 : z.Score[i] < t2 ? (byte)2 : (byte)3;
            if (s.MilitaryTier4 && (z.Usage[i] & Military) != 0) tier = tier == 1 ? (byte)3 : (byte)4;
            t[i] = tier;
        }
        return t;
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
    public static void Save(string file, Zones z)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        using var bw = new BinaryWriter(File.Create(file));
        bw.Write(Encoding.ASCII.GetBytes("DZLT"));
        bw.Write(1); bw.Write(N); bw.Write(z.Size);
        bw.Write(z.Score); bw.Write(z.Usage); bw.Write(z.Paint);
    }

    public static Zones? Load(string file)
    {
        if (!File.Exists(file)) return null;
        using var br = new BinaryReader(File.OpenRead(file));
        if (Encoding.ASCII.GetString(br.ReadBytes(4)) != "DZLT" || br.ReadInt32() != 1 || br.ReadInt32() != N) return null;
        int size = br.ReadInt32();
        var z = new Zones { Size = size, Score = br.ReadBytes(N * N), Usage = br.ReadBytes(N * N), Paint = br.ReadBytes(N * N) };
        return z.Paint.Length == N * N ? z : null;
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
    public static double[] WriteFlags(string missionDir, Zones z, Settings s)
    {
        var tiers = Tiers(z, s);
        var (usageNames, valueNames) = FlagNames(Path.Combine(missionDir, "cfglimitsdefinition.xml"));
        // what to write for each zone cell
        var usageOf = new uint[256];
        for (int u = 0; u < 256; u++)
            foreach (var (bit, flag) in Areas)
                if ((u & bit) != 0 && usageNames.IndexOf(flag) is int k and >= 0 and < 32) usageOf[u] |= 1u << k;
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
        int usageBits = BitsFor(usageNames.Count), valueBits = BitsFor(valueNames.Count);
        var file = Path.Combine(missionDir, FlagsFile);
        var tmp = file + ".tmp";
        using (var bw = new BinaryWriter(new BufferedStream(File.Create(tmp), 1 << 20)))
        {
            foreach (var h in new uint[] { FlagGrid, FlagGrid, (uint)z.Size, (uint)z.Size, (uint)usageBits, 0 }) bw.Write(h);
            var zoneCol = new int[FlagGrid];
            for (int c = 0; c < FlagGrid; c++) zoneCol[c] = Math.Min(N - 1, c * N / FlagGrid);
            WriteLayer(bw, usageBits, (row, col) => usageOf[z.Usage[row * N + zoneCol[col]]]);
            WriteLayer(bw, valueBits, (row, col) => value[row * N + zoneCol[col]]);
        }
        File.Move(tmp, file, true);
        return Shares(z, tiers);
    }

    /// <summary>One layer, south row first; zone rows are north first, so they are read bottom up.</summary>
    private static void WriteLayer(BinaryWriter bw, int bits, Func<int, int, uint> cell)
    {
        for (int r = 0; r < FlagGrid; r++)
        {
            int zoneRow = N - 1 - Math.Min(N - 1, r * N / FlagGrid);
            switch (bits)
            {
                case 32: for (int c = 0; c < FlagGrid; c++) bw.Write(cell(zoneRow, c)); break;
                case 16: for (int c = 0; c < FlagGrid; c++) bw.Write((ushort)cell(zoneRow, c)); break;
                case 8: for (int c = 0; c < FlagGrid; c++) bw.Write((byte)cell(zoneRow, c)); break;
                default: for (int c = 0; c < FlagGrid; c += 2) bw.Write((byte)((cell(zoneRow, c) & 15) | ((cell(zoneRow, c + 1) & 15) << 4))); break;
            }
        }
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
