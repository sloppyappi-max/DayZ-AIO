using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DayZAIO.Core.RealMap;

/// <summary>
/// The map exactly as the map maker made it, before any change in the 3D editor: its heights and objects. Kept in
/// editor\generated.dat, so the 3D changes can be put on top of it again, also when the map is made again.
/// </summary>
public sealed class MapWorld
{
    private const string Magic = "DZG1";

    /// <summary>Which making of the map this is (map.json says which one its files belong to).</summary>
    public string Stamp { get; init; } = "";
    /// <summary>Height samples across.</summary>
    public int Grid { get; init; }
    /// <summary>Metres between height samples.</summary>
    public double Cell { get; init; }
    public int Size { get; init; }
    /// <summary>Heights (Grid²), row 0 south.</summary>
    public float[] Heights { get; init; } = Array.Empty<float>();
    public List<string> Models { get; init; } = new();
    /// <summary>Each object's model (an index into Models).</summary>
    public int[] Model { get; init; } = Array.Empty<int>();
    /// <summary>12 numbers per object: aside, up, dir and position, as in the world file.</summary>
    public float[] Matrix { get; init; } = Array.Empty<float>();
    public int Count => Model.Length;

    public double H(double x, double z) => FloatGrid.Sample(Heights, Grid, Cell, x, z);
    public string ModelOf(int i) => Models[Model[i]];
    public float X(int i) => Matrix[i * 12 + 9];
    public float Z(int i) => Matrix[i * 12 + 11];

    public static MapWorld From(World w, string stamp) => Make(stamp, w.Heights, w.L.Grid, w.L.Size, w.Objects);

    /// <summary>From a world file this app wrote (maps made before the 3D editor: their world file is still as made).</summary>
    public static MapWorld From(WrpFile f, string stamp)
    {
        if (f.TerrainX != f.TerrainY || f.LandX != f.LandY || f.TerrainX < 2) throw new InvalidDataException("The map's world file isn't square.");
        return Make(stamp, f.Heights, f.TerrainX, (int)Math.Round(f.LandX * f.CellSize), f.Objects);
    }

    private static MapWorld Make(string stamp, float[] heights, int grid, int size, IReadOnlyList<WrpObject> objects)
    {
        if (heights.Length != grid * grid) throw new InvalidDataException("The height grid is the wrong size.");
        var models = new List<string>();
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var model = new int[objects.Count];
        var m = new float[objects.Count * 12];
        for (int i = 0; i < objects.Count; i++)
        {
            var o = objects[i];
            if (!index.TryGetValue(o.Model, out var k)) { k = models.Count; models.Add(o.Model); index[o.Model] = k; }
            model[i] = k;
            Array.Copy(o.Matrix, 0, m, i * 12, 12);
        }
        return new MapWorld { Stamp = stamp, Grid = grid, Cell = size / (double)grid, Size = size, Heights = (float[])heights.Clone(), Models = models, Model = model, Matrix = m };
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        using (var f = new BufferedStream(File.Create(tmp), 1 << 20))
        using (var w = new BinaryWriter(f, Encoding.UTF8))
        {
            w.Write(Encoding.ASCII.GetBytes(Magic));
            w.Write(Stamp);
            w.Write(Grid); w.Write(Size);
            w.Write(MemoryMarshal.AsBytes(Heights.AsSpan()));
            w.Write(Models.Count);
            foreach (var s in Models) w.Write(s);
            w.Write(Count);
            w.Write(MemoryMarshal.AsBytes(Model.AsSpan()));
            w.Write(MemoryMarshal.AsBytes(Matrix.AsSpan()));
        }
        File.Move(tmp, path, overwrite: true);
    }

    public static MapWorld Load(string path)
    {
        using var f = new BufferedStream(File.OpenRead(path), 1 << 20);
        using var r = new BinaryReader(f, Encoding.UTF8);
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != Magic) throw new InvalidDataException("Not a map maker world (generated.dat).");
        var stamp = r.ReadString();
        int grid = r.ReadInt32(), size = r.ReadInt32();
        if (grid < 2 || grid > 8192 || size <= 0 || size > 100_000) throw new InvalidDataException("generated.dat has a bad size.");
        var heights = new float[grid * grid];
        f.ReadExactly(MemoryMarshal.AsBytes(heights.AsSpan()));
        int nm = r.ReadInt32();
        if (nm < 0 || nm > 1_000_000) throw new InvalidDataException("generated.dat has a bad model list.");
        var models = new List<string>(nm);
        for (int i = 0; i < nm; i++) models.Add(r.ReadString());
        int n = r.ReadInt32();
        if (n < 0 || n > 50_000_000) throw new InvalidDataException("generated.dat has a bad object count.");
        var model = new int[n];
        var m = new float[n * 12];
        f.ReadExactly(MemoryMarshal.AsBytes(model.AsSpan()));
        f.ReadExactly(MemoryMarshal.AsBytes(m.AsSpan()));
        foreach (var k in model) if ((uint)k >= (uint)nm) throw new InvalidDataException("generated.dat names a model it doesn't have.");
        return new MapWorld { Stamp = stamp, Grid = grid, Cell = size / (double)grid, Size = size, Heights = heights, Models = models, Model = model, Matrix = m };
    }
}

/// <summary>
/// What was changed in the 3D editor, on top of the map as made (editor\edits.json; changed ground heights are in
/// editor\terrain.f32). Objects the map maker made are found again by their model and place, so the changes still fit
/// when the same map is made again.
/// </summary>
public sealed class MapEdits
{
    public int Version { get; set; } = 1;
    /// <summary>The place, size and hill height the changes were made on.</summary>
    public double Lat { get; set; }
    public double Lon { get; set; }
    public int Size { get; set; }
    public double HeightScale { get; set; } = 1;
    /// <summary>The id the next added object gets.</summary>
    public int NextId { get; set; } = 1;
    public DateTime? Saved { get; set; }
    /// <summary>Objects of the map maker that were deleted.</summary>
    public List<Gone> Removed { get; set; } = new();
    /// <summary>Objects of the map maker that were moved, turned, tilted or scaled.</summary>
    public List<Move> Moved { get; set; } = new();
    /// <summary>Objects placed in the 3D editor.</summary>
    public List<Place> Added { get; set; } = new();

    public bool Empty => Removed.Count == 0 && Moved.Count == 0 && Added.Count == 0;
    public bool SamePlace(RealMapOptions o) => Lat == o.Lat && Lon == o.Lon && Size == o.Size;
    public bool SameGround(RealMapOptions o) => SamePlace(o) && HeightScale == o.HeightScale;

    public sealed class Gone
    {
        /// <summary>Model and where the map maker put it.</summary>
        public string M { get; set; } = "";
        public float X { get; set; }
        public float Z { get; set; }
    }

    public sealed class Move
    {
        public string M { get; set; } = "";
        public float X { get; set; }
        public float Z { get; set; }
        /// <summary>Where it is now: the 12 numbers of its matrix.</summary>
        public float[] T { get; set; } = Array.Empty<float>();
        /// <summary>The ground height under it when it was saved (it keeps its height above the ground if the ground changes).</summary>
        public float G { get; set; }
    }

    public sealed class Place
    {
        public int Id { get; set; }
        public string M { get; set; } = "";
        public float[] T { get; set; } = Array.Empty<float>();
        public float G { get; set; }
    }
}

/// <summary>What the 3D editor page sends when it saves: the whole set of changes, by the map maker's object numbers.</summary>
public sealed class PageEdits
{
    /// <summary>The map maker's objects that are deleted.</summary>
    public int[] Removed { get; init; } = Array.Empty<int>();
    /// <summary>The map maker's objects that were moved (their number, model and 12 numbers each).</summary>
    public int[] ChangedIndex { get; init; } = Array.Empty<int>();
    public string[] ChangedModel { get; init; } = Array.Empty<string>();
    public float[] ChangedMatrix { get; init; } = Array.Empty<float>();
    /// <summary>Placed objects: their id (0 for new ones), model and 12 numbers each.</summary>
    public int[] AddedId { get; init; } = Array.Empty<int>();
    public string[] AddedModel { get; init; } = Array.Empty<string>();
    public float[] AddedMatrix { get; init; } = Array.Empty<float>();
    /// <summary>Changed ground in square blocks of Block × Block height samples: block column and row pairs, then their heights (NaN = as made).</summary>
    public int Block { get; init; } = 32;
    public int[] TerrainBlocks { get; init; } = Array.Empty<int>();
    public float[] TerrainData { get; init; } = Array.Empty<float>();
}

/// <summary>The 3D editor's files and the rules that put its changes on a map.</summary>
public static class MapEditor
{
    public const string Folder = "editor";
    public const string GeneratedFile = "generated.dat", EditsFile = "edits.json", TerrainFile = "terrain.f32", WorldFile = "world.bin", GroundFile = "ground.rgb";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly Regex ModelPath = new(@"^[A-Za-z0-9_\-\. ]+(\\[A-Za-z0-9_\-\. ]+)*\.p3d$", RegexOptions.CultureInvariant);

    public static string EditorDir(string mapDir) => Path.Combine(mapDir, Folder);
    public static string FileOf(string mapDir, string file) => Path.Combine(mapDir, Folder, file);

    // ------------------------------------------------------------------ edits on disk
    public static MapEdits? LoadEdits(string mapDir)
    {
        var f = FileOf(mapDir, EditsFile);
        if (!File.Exists(f)) return null;
        MapEdits? e;
        try { e = JsonSerializer.Deserialize<MapEdits>(File.ReadAllText(f), Json); }
        catch (JsonException ex) { throw new InvalidDataException($"Your 3D changes ({f}) can't be read: {ex.Message}"); }
        if (e == null) return null;
        e.Removed ??= new(); e.Moved ??= new(); e.Added ??= new();
        e.Removed.RemoveAll(g => g == null || g.M == null);
        e.Moved.RemoveAll(m => m == null || m.M == null || !ValidMatrix(m.T));
        e.Added.RemoveAll(a => a == null || a.M == null || !ValidMatrix(a.T));
        return e;
    }

    public static void SaveEdits(string mapDir, MapEdits e)
    {
        var f = FileOf(mapDir, EditsFile);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f + ".tmp", JsonSerializer.Serialize(e, Json));
        File.Move(f + ".tmp", f, overwrite: true);
    }

    /// <summary>Changed ground heights (absolute, NaN where the ground is as made), or null when the ground wasn't changed.</summary>
    public static float[]? LoadTerrain(string mapDir, int grid)
    {
        var f = FileOf(mapDir, TerrainFile);
        if (!File.Exists(f)) return null;
        var bytes = File.ReadAllBytes(f);
        if (bytes.Length != grid * grid * 4) return null; // another size of map: doesn't fit
        var t = new float[grid * grid];
        bytes.AsSpan().CopyTo(MemoryMarshal.AsBytes(t.AsSpan()));
        return t;
    }

    public static void SaveTerrain(string mapDir, float[]? t)
    {
        var f = FileOf(mapDir, TerrainFile);
        if (t == null) { if (File.Exists(f)) File.Delete(f); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllBytes(f + ".tmp", MemoryMarshal.AsBytes(t.AsSpan()).ToArray());
        File.Move(f + ".tmp", f, overwrite: true);
    }

    /// <summary>Moves the 3D changes out of the way (renamed, never deleted) and says where they are.</summary>
    public static string SetAside(string mapDir, string why)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
        string? kept = null;
        foreach (var name in new[] { EditsFile, TerrainFile })
        {
            var f = FileOf(mapDir, name);
            if (!File.Exists(f)) continue;
            var to = FileOf(mapDir, Path.GetFileNameWithoutExtension(name) + "-" + why + "-" + stamp + Path.GetExtension(name));
            File.Move(f, to, overwrite: true);
            kept ??= to;
        }
        return kept ?? EditorDir(mapDir);
    }

    // ------------------------------------------------------------------ checks
    public static bool ValidMatrix(float[]? t)
    {
        if (t == null || t.Length != 12) return false;
        foreach (var v in t) if (!float.IsFinite(v) || Math.Abs(v) > 1e6f) return false;
        // each axis between 1 cm and 100 times its size
        for (int a = 0; a < 3; a++)
        {
            double l = Math.Sqrt(t[a * 3] * t[a * 3] + t[a * 3 + 1] * t[a * 3 + 1] + t[a * 3 + 2] * t[a * 3 + 2]);
            if (l < 0.01 || l > 100) return false;
        }
        return true;
    }

    /// <summary>A model path the editor may put on a map: one the app knows (with its size), or one the map already has.</summary>
    public static bool AllowedModel(string? path, MapWorld gen) =>
        path != null && path.Length <= 260 && ModelPath.IsMatch(path)
        && (DayZModels.Find(path) != null || gen.Models.Contains(path, StringComparer.OrdinalIgnoreCase));

    // ------------------------------------------------------------------ putting the changes on the map
    /// <summary>The map with the changes on it: heights, objects (ids from 0) and, for the editor, where each object came from.</summary>
    public sealed class Applied
    {
        public float[] Heights { get; init; } = Array.Empty<float>();
        public List<WrpObject> Objects { get; init; } = new();
        /// <summary>Per object: the map maker's number for it, or -id for an object placed in the editor.</summary>
        public List<int> Origin { get; init; } = new();
        /// <summary>Per object: moved or placed in the editor.</summary>
        public List<bool> Changed { get; init; } = new();
        /// <summary>The map maker's objects that are deleted.</summary>
        public List<int> RemovedIndex { get; init; } = new();
        /// <summary>The changes again, as they fit this map (what no longer fits is left out or kept as placed objects).</summary>
        public MapEdits Normalized { get; init; } = new();
        /// <summary>Deletions of objects the map maker no longer makes.</summary>
        public int Dropped { get; set; }
        /// <summary>Moved objects the map maker no longer makes, kept where they were put.</summary>
        public int Orphans { get; set; }
    }

    private readonly record struct Key(int Model, long X, long Z);

    private static long Cm(float v) => (long)Math.Round(v * 100.0);

    public static Applied Apply(MapWorld gen, MapEdits e, float[]? terrain)
    {
        var h = (float[])gen.Heights.Clone();
        bool ground = terrain != null && terrain.Length == h.Length;
        if (ground) for (int i = 0; i < h.Length; i++) if (!float.IsNaN(terrain![i])) h[i] = terrain[i];
        double H(double x, double z) => FloatGrid.Sample(h, gen.Grid, gen.Cell, x, z);

        // the map maker's objects by model and place (several can share one: each is used once)
        var modelIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int k = 0; k < gen.Models.Count; k++) modelIndex.TryAdd(gen.Models[k], k);
        Dictionary<Key, int>? first = null;
        int[]? next = null;
        var used = new bool[gen.Count];
        int Match(string model, float x, float z)
        {
            if (!modelIndex.TryGetValue(model, out var mk)) return -1;
            if (first == null)
            {
                first = new Dictionary<Key, int>(gen.Count);
                next = new int[gen.Count];
                for (int i = gen.Count - 1; i >= 0; i--)
                {
                    var key = new Key(gen.Model[i], Cm(gen.X(i)), Cm(gen.Z(i)));
                    next[i] = first.TryGetValue(key, out var f) ? f : -1;
                    first[key] = i;
                }
            }
            for (int i = first.TryGetValue(new Key(mk, Cm(x), Cm(z)), out var f2) ? f2 : -1; i >= 0; i = next![i])
                if (!used[i]) { used[i] = true; return i; }
            return -1;
        }

        var norm = new MapEdits { Lat = e.Lat, Lon = e.Lon, Size = e.Size, HeightScale = e.HeightScale, Saved = e.Saved };
        var removed = new bool[gen.Count];
        var moved = new Dictionary<int, MapEdits.Move>();
        int dropped = 0;
        foreach (var g in e.Removed)
        {
            int i = Match(g.M, g.X, g.Z);
            if (i < 0) { dropped++; continue; }
            removed[i] = true;
            norm.Removed.Add(new MapEdits.Gone { M = gen.ModelOf(i), X = gen.X(i), Z = gen.Z(i) });
        }
        var orphans = new List<MapEdits.Move>();
        foreach (var mv in e.Moved)
        {
            if (!ValidMatrix(mv.T)) continue;
            int i = Match(mv.M, mv.X, mv.Z);
            if (i < 0) orphans.Add(mv); else moved[i] = mv;
        }
        // ids: kept as they are, unique; new ones after the highest
        var ids = new HashSet<int>();
        var added = new List<MapEdits.Place>();
        var renumber = new List<MapEdits.Place>();
        foreach (var a in e.Added)
        {
            if (!ValidMatrix(a.T)) continue;
            if (a.Id > 0 && ids.Add(a.Id)) added.Add(a); else renumber.Add(a);
        }
        norm.NextId = Math.Max(Math.Max(1, e.NextId), ids.Count > 0 ? ids.Max() + 1 : 1);
        foreach (var a in renumber) added.Add(new MapEdits.Place { Id = norm.NextId++, M = a.M, T = a.T, G = a.G });
        foreach (var mv in orphans) added.Add(new MapEdits.Place { Id = norm.NextId++, M = mv.M, T = mv.T, G = mv.G });

        var objects = new List<WrpObject>(gen.Count + added.Count);
        var origin = new List<int>(gen.Count + added.Count);
        var changed = new List<bool>(gen.Count + added.Count);
        var removedIndex = new List<int>();
        for (int i = 0; i < gen.Count; i++)
        {
            if (removed[i]) { removedIndex.Add(i); continue; }
            var t = new float[12];
            bool ch = false;
            if (moved.TryGetValue(i, out var mv))
            {
                Array.Copy(mv.T, t, 12);
                double g = H(t[9], t[11]);
                t[10] += (float)(g - mv.G);
                norm.Moved.Add(new MapEdits.Move { M = gen.ModelOf(i), X = gen.X(i), Z = gen.Z(i), T = (float[])t.Clone(), G = (float)g });
                ch = true;
            }
            else
            {
                Array.Copy(gen.Matrix, i * 12, t, 0, 12);
                // the map maker's objects stay on the ground where it was changed
                if (ground) t[10] += (float)(H(t[9], t[11]) - gen.H(t[9], t[11]));
            }
            objects.Add(new WrpObject { Model = gen.ModelOf(i), Matrix = t, Id = objects.Count });
            origin.Add(i);
            changed.Add(ch);
        }
        foreach (var a in added)
        {
            var t = (float[])a.T.Clone();
            double g = H(t[9], t[11]);
            t[10] += (float)(g - a.G);
            norm.Added.Add(new MapEdits.Place { Id = a.Id, M = a.M, T = (float[])t.Clone(), G = (float)g });
            objects.Add(new WrpObject { Model = a.M, Matrix = t, Id = objects.Count });
            origin.Add(-a.Id);
            changed.Add(true);
        }
        return new Applied
        {
            Heights = h, Objects = objects, Origin = origin, Changed = changed, RemovedIndex = removedIndex, Normalized = norm,
            Dropped = dropped, Orphans = orphans.Count,
        };
    }

    /// <summary>
    /// The changes the editor page sent, as edits of this map: checked, and with an id for every placed object (in the
    /// order sent). Also returns the changed ground (null if it is as made).
    /// </summary>
    public static (MapEdits Edits, float[]? Terrain, List<int> AddedIds) FromPage(MapWorld gen, MapEdits? old, RealMapOptions o, PageEdits p)
    {
        // ---- ground
        float[]? terrain = null;
        int b = p.Block;
        if (p.TerrainBlocks.Length > 0)
        {
            if (b is < 8 or > 256 || p.TerrainBlocks.Length % 2 != 0 || p.TerrainData.Length != p.TerrainBlocks.Length / 2 * b * b)
                throw new ArgumentException("The changed ground didn't arrive whole. Try saving again.");
            terrain = new float[gen.Grid * gen.Grid];
            Array.Fill(terrain, float.NaN);
            int changedCells = 0;
            for (int k = 0; k < p.TerrainBlocks.Length / 2; k++)
            {
                int bx = p.TerrainBlocks[2 * k], by = p.TerrainBlocks[2 * k + 1];
                if (bx < 0 || by < 0 || bx * b >= gen.Grid || by * b >= gen.Grid) throw new ArgumentException("The changed ground is outside the map. Try saving again.");
                for (int r = 0; r < b; r++)
                    for (int c = 0; c < b; c++)
                    {
                        int gc = bx * b + c, gr = by * b + r;
                        if (gc >= gen.Grid || gr >= gen.Grid) continue;
                        float v = p.TerrainData[(k * b + r) * b + c];
                        if (float.IsNaN(v)) continue;
                        if (!float.IsFinite(v) || v < -2000 || v > 10000) throw new ArgumentException("The changed ground has a height that can't be right (below -2000 m or above 10000 m).");
                        terrain[gr * gen.Grid + gc] = v;
                        changedCells++;
                    }
            }
            if (changedCells == 0) terrain = null;
        }
        var h = (float[])gen.Heights.Clone();
        if (terrain != null) for (int i = 0; i < h.Length; i++) if (!float.IsNaN(terrain[i])) h[i] = terrain[i];
        double H(double x, double z) => FloatGrid.Sample(h, gen.Grid, gen.Cell, x, z);

        void CheckPlace(float[] t, string what)
        {
            if (!ValidMatrix(t)) throw new ArgumentException($"{what} has a position or size that can't be right. Undo the last change and save again.");
            if (t[9] < -50 || t[11] < -50 || t[9] > gen.Size + 50 || t[11] > gen.Size + 50) throw new ArgumentException($"{what} is outside the map. Move it back onto the map and save again.");
        }
        float[] Slice(float[] all, int k, string what)
        {
            if (all.Length < (k + 1) * 12) throw new ArgumentException("The changes didn't arrive whole. Try saving again.");
            var t = new float[12];
            Array.Copy(all, k * 12, t, 0, 12);
            CheckPlace(t, what);
            return t;
        }
        string Model(string? m, string what)
        {
            if (!AllowedModel(m, gen)) throw new ArgumentException($"{what} uses a model the map maker doesn't know ({m}).");
            return m!;
        }

        var e = new MapEdits { Lat = o.Lat, Lon = o.Lon, Size = o.Size, HeightScale = o.HeightScale, NextId = Math.Max(1, old?.NextId ?? 1), Saved = DateTime.Now };
        // ---- deleted objects of the map maker
        var removed = new HashSet<int>();
        foreach (var i in p.Removed)
        {
            if ((uint)i >= (uint)gen.Count) throw new ArgumentException("The changes name an object the map doesn't have. Open the map in 3D again.");
            if (removed.Add(i)) e.Removed.Add(new MapEdits.Gone { M = gen.ModelOf(i), X = gen.X(i), Z = gen.Z(i) });
        }
        // ---- moved objects of the map maker
        if (p.ChangedModel.Length != p.ChangedIndex.Length) throw new ArgumentException("The changes didn't arrive whole. Try saving again.");
        var swapped = new List<(string M, float[] T)>();
        var seen = new HashSet<int>();
        for (int k = 0; k < p.ChangedIndex.Length; k++)
        {
            int i = p.ChangedIndex[k];
            if ((uint)i >= (uint)gen.Count) throw new ArgumentException("The changes name an object the map doesn't have. Open the map in 3D again.");
            var m = Model(p.ChangedModel[k], "A moved object");
            var t = Slice(p.ChangedMatrix, k, "A moved object");
            if (removed.Contains(i) || !seen.Add(i)) continue;
            if (!string.Equals(m, gen.ModelOf(i), StringComparison.OrdinalIgnoreCase))
            {
                // another model in its place: the old one goes, the new one is placed
                removed.Add(i);
                e.Removed.Add(new MapEdits.Gone { M = gen.ModelOf(i), X = gen.X(i), Z = gen.Z(i) });
                swapped.Add((m, t));
                continue;
            }
            if (SameAsMade(gen, i, t, terrain == null ? null : H)) continue;
            e.Moved.Add(new MapEdits.Move { M = gen.ModelOf(i), X = gen.X(i), Z = gen.Z(i), T = t, G = (float)H(t[9], t[11]) });
        }
        // ---- placed objects: the ids they had stay, new ones get the next
        if (p.AddedModel.Length != p.AddedId.Length) throw new ArgumentException("The changes didn't arrive whole. Try saving again.");
        var keep = new HashSet<int>();
        for (int k = 0; k < p.AddedId.Length; k++) if (p.AddedId[k] > 0) keep.Add(p.AddedId[k]);
        if (keep.Count > 0) e.NextId = Math.Max(e.NextId, keep.Max() + 1);
        var ids = new List<int>(p.AddedId.Length);
        var given = new HashSet<int>();
        for (int k = 0; k < p.AddedId.Length; k++)
        {
            var m = Model(p.AddedModel[k], "A placed object");
            var t = Slice(p.AddedMatrix, k, "A placed object");
            int id = p.AddedId[k] > 0 && given.Add(p.AddedId[k]) ? p.AddedId[k] : e.NextId++;
            given.Add(id);
            ids.Add(id);
            e.Added.Add(new MapEdits.Place { Id = id, M = m, T = t, G = (float)H(t[9], t[11]) });
        }
        foreach (var (m, t) in swapped) e.Added.Add(new MapEdits.Place { Id = e.NextId++, M = m, T = t, G = (float)H(t[9], t[11]) });
        return (e, terrain, ids);
    }

    /// <summary>Whether a matrix is the map maker's own for that object (after following changed ground).</summary>
    private static bool SameAsMade(MapWorld gen, int i, float[] t, Func<double, double, double>? h)
    {
        for (int k = 0; k < 12; k++)
        {
            double want = gen.Matrix[i * 12 + k];
            if (k == 10 && h != null) want += h(gen.X(i), gen.Z(i)) - gen.H(gen.X(i), gen.Z(i));
            if (Math.Abs(t[k] - want) > (k >= 9 ? 2e-3 : 1e-4)) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ the map maker
    /// <summary>
    /// After the map maker made a map: keeps the made world (editor\generated.dat) and puts the 3D changes back on it.
    /// The world then has the changes in its heights, objects and buildings. Returns what to tell the user.
    /// </summary>
    public static List<string> AfterMake(World w, string mapDir, string stamp)
    {
        var notes = new List<string>();
        Directory.CreateDirectory(EditorDir(mapDir));
        foreach (var f in new[] { WorldFile, GroundFile })
            if (File.Exists(FileOf(mapDir, f))) File.Delete(FileOf(mapDir, f));
        var gen = MapWorld.From(w, stamp);
        gen.Save(FileOf(mapDir, GeneratedFile));
        MapEdits? e;
        try { e = LoadEdits(mapDir); }
        catch (InvalidDataException ex)
        {
            notes.Add(ex.Message + $" The new map starts without them (the file is kept as {SetAside(mapDir, "unreadable")}).");
            return notes;
        }
        var terrain = LoadTerrain(mapDir, gen.Grid);
        if (e == null)
        {
            if (terrain != null) SaveTerrain(mapDir, null); // ground changes without their edits file can't be placed
            return notes;
        }
        if (!e.SamePlace(w.Options))
        {
            notes.Add($"Your 3D changes were made on another place or size of map, so the new map starts without them (they are kept in {SetAside(mapDir, "other-place")}).");
            return notes;
        }
        if (terrain != null && !e.SameGround(w.Options))
        {
            terrain = null;
            SaveTerrain(mapDir, null);
            notes.Add("Your 3D ground changes were made with another hill height, so they were left out. Your objects are kept and stay on the ground.");
        }
        if (e.Empty && terrain == null) return notes;
        var a = Apply(gen, e, terrain);
        Array.Copy(a.Heights, w.Heights, w.Heights.Length);
        w.Objects.Clear();
        w.Objects.AddRange(a.Objects);
        w.Buildings.Clear();
        w.Buildings.AddRange(BuildingsOf(a.Objects));
        w.Stats["objects"] = a.Objects.Count;
        var n = a.Normalized;
        n.Lat = w.Options.Lat; n.Lon = w.Options.Lon; n.Size = w.Options.Size; n.HeightScale = w.Options.HeightScale;
        SaveEdits(mapDir, n);
        notes.Add($"Your 3D changes are on the new map: {Changes(n, terrain != null)}.");
        if (a.Dropped > 0) notes.Add($"{a.Dropped} object(s) you deleted in 3D aren't made any more, so there was nothing to delete.");
        if (a.Orphans > 0) notes.Add($"{a.Orphans} object(s) you moved in 3D aren't made any more, so they were kept where you put them.");
        return notes;
    }

    /// <summary>"12 deleted, 3 moved, 40 placed, ground changed".</summary>
    public static string Changes(MapEdits e, bool ground)
    {
        var parts = new List<string>();
        if (e.Removed.Count > 0) parts.Add($"{e.Removed.Count:N0} deleted");
        if (e.Moved.Count > 0) parts.Add($"{e.Moved.Count:N0} moved");
        if (e.Added.Count > 0) parts.Add($"{e.Added.Count:N0} placed");
        if (ground) parts.Add("ground changed");
        return parts.Count > 0 ? string.Join(", ", parts) : "none";
    }

    /// <summary>The buildings among the objects (for loot spots, infected areas and the preview).</summary>
    public static IEnumerable<PlacedBuilding> BuildingsOf(IEnumerable<WrpObject> objects)
    {
        foreach (var o in objects)
        {
            if (!DayZModels.IsBuilding(o.Model)) continue;
            var m = DayZModels.Find(o.Model) ?? new ModelInfo(o.Model, 8, 8, 6, 0, DayZModels.KindOf(o.Model), false);
            var t = o.Matrix;
            double heading = GeoMath.NormHeading(Math.Atan2(t[6], t[8]) * 180 / Math.PI);
            yield return new PlacedBuilding(m, new P2(t[9], t[11]), heading, "", t[10] - m.CenterY);
        }
    }

    // ------------------------------------------------------------------ the editor page's files
    /// <summary>
    /// world.bin for the editor page (all numbers little-endian, 4 bytes): "DZE1", version, grid, cell (float), size, flags
    /// (1 = the map maker's heights follow), objects, deleted; heights now; [heights as made]; per object its model (an
    /// index into the returned list), origin (the map maker's number or -id), flags (1 = changed) and 12 matrix numbers;
    /// then the map maker's numbers of the deleted objects. Returns the models in the order the file numbers them.
    /// </summary>
    public static List<string> WriteWorld(string path, MapWorld gen, Applied a)
    {
        var models = new List<string>();
        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int n = a.Objects.Count;
        var model = new int[n];
        for (int i = 0; i < n; i++)
        {
            var m = a.Objects[i].Model;
            if (!index.TryGetValue(m, out var k)) { k = models.Count; models.Add(m); index[m] = k; }
            model[i] = k;
        }
        bool both = !a.Heights.AsSpan().SequenceEqual(gen.Heights);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        using (var f = new BufferedStream(File.Create(tmp), 1 << 20))
        using (var w = new BinaryWriter(f))
        {
            w.Write(Encoding.ASCII.GetBytes("DZE1"));
            w.Write(1); w.Write(gen.Grid); w.Write((float)gen.Cell); w.Write(gen.Size); w.Write(both ? 1 : 0); w.Write(n); w.Write(a.RemovedIndex.Count);
            w.Write(MemoryMarshal.AsBytes(a.Heights.AsSpan()));
            if (both) w.Write(MemoryMarshal.AsBytes(gen.Heights.AsSpan()));
            w.Write(MemoryMarshal.AsBytes(model.AsSpan()));
            foreach (var o in a.Origin) w.Write(o);
            foreach (var c in a.Changed) w.Write(c ? 1 : 0);
            foreach (var o in a.Objects) w.Write(MemoryMarshal.AsBytes(o.Matrix.AsSpan()));
            foreach (var r in a.RemovedIndex) w.Write(r);
        }
        File.Move(tmp, path, overwrite: true);
        return models;
    }

    /// <summary>
    /// The ground texture for the editor: the map's satellite tiles put together (row 0 north), at most max pixels
    /// across, as RGB bytes. Null when the map has no tiles (they are made with the map).
    /// </summary>
    public static (byte[] Rgb, int N)? Ground(string mapDir, MapLayout L, int max = 4096)
    {
        var layers = Path.Combine(mapDir, "png", "data", "layers");
        if (!Directory.Exists(layers) || !File.Exists(Path.Combine(layers, "s_000_000_lco.png"))) return null;
        int src = L.SatPx, n = Math.Min(src, max);
        double f = src / (double)n;
        var rows = new Dictionary<int, Image8?[]>();
        Image8?[] Row(int tj)
        {
            if (rows.TryGetValue(tj, out var r)) return r;
            r = new Image8?[L.Tiles];
            Parallel.For(0, L.Tiles, ti =>
            {
                var p = Path.Combine(layers, $"s_{ti:000}_{tj:000}_lco.png");
                try
                {
                    if (!File.Exists(p)) return;
                    var img = Png.Decode(File.ReadAllBytes(p));
                    if (img.Width == 512 && img.Height == 512 && img.Channels >= 3) r[ti] = img;
                }
                catch (InvalidDataException) { }
                catch (IOException) { }
            });
            rows[tj] = r;
            return r;
        }
        var rgb = new byte[n * n * 3];
        int y0 = 0;
        for (int tj = 0; tj < L.Tiles && y0 < n; tj++)
        {
            int y1 = tj == L.Tiles - 1 ? n : Math.Min(n, (int)Math.Ceiling(480.0 * (tj + 1) / f - 1e-9));
            foreach (var k in rows.Keys.Where(k => k < tj).ToList()) rows.Remove(k);
            var cur = Row(tj);
            var below = tj + 1 < L.Tiles ? Row(tj + 1) : cur;
            Parallel.For(y0, y1, y =>
            {
                int sy0 = (int)(y * f), sy1 = Math.Min(src, Math.Max(sy0 + 1, (int)((y + 1) * f)));
                for (int x = 0; x < n; x++)
                {
                    int sx0 = (int)(x * f), sx1 = Math.Min(src, Math.Max(sx0 + 1, (int)((x + 1) * f)));
                    int sr = 0, sg = 0, sb = 0, cnt = 0;
                    for (int sy = sy0; sy < sy1; sy++)
                    {
                        int tr = Math.Min(L.Tiles - 1, sy / 480);
                        var tiles = tr == tj ? cur : below;
                        int ly = sy - 480 * tr + 16;
                        for (int sx = sx0; sx < sx1; sx++)
                        {
                            int tc = Math.Min(L.Tiles - 1, sx / 480);
                            var img = tiles[tc];
                            if (img == null) { sr += 96; sg += 110; sb += 62; cnt++; continue; }
                            int lx = sx - 480 * tc + 16, i = (Math.Min(511, ly) * 512 + Math.Min(511, lx)) * img.Channels;
                            sr += img.Data[i]; sg += img.Data[i + 1]; sb += img.Data[i + 2]; cnt++;
                        }
                    }
                    int o = (y * n + x) * 3;
                    rgb[o] = (byte)(sr / cnt); rgb[o + 1] = (byte)(sg / cnt); rgb[o + 2] = (byte)(sb / cnt);
                }
            });
            y0 = y1;
        }
        return (rgb, n);
    }

    /// <summary>The editor's ground texture (editor\ground.rgb), or null if it isn't there or isn't square.</summary>
    public static (byte[] Rgb, int N)? CachedGround(string mapDir)
    {
        var f = FileOf(mapDir, GroundFile);
        if (!File.Exists(f)) return null;
        long len = new FileInfo(f).Length;
        int n = (int)Math.Round(Math.Sqrt(len / 3.0));
        if (n < 16 || (long)n * n * 3 != len) return null;
        return (File.ReadAllBytes(f), n);
    }

    /// <summary>An RGB square made smaller (each new pixel the average of the ones it covers).</summary>
    public static byte[] Shrink(byte[] rgb, int n, int m)
    {
        var o = new byte[m * m * 3];
        double f = n / (double)m;
        Parallel.For(0, m, y =>
        {
            int y0 = (int)(y * f), y1 = Math.Min(n, Math.Max(y0 + 1, (int)((y + 1) * f)));
            for (int x = 0; x < m; x++)
            {
                int x0 = (int)(x * f), x1 = Math.Min(n, Math.Max(x0 + 1, (int)((x + 1) * f)));
                int r = 0, g = 0, b = 0, c = 0;
                for (int yy = y0; yy < y1; yy++)
                    for (int xx = x0; xx < x1; xx++) { int i = (yy * n + xx) * 3; r += rgb[i]; g += rgb[i + 1]; b += rgb[i + 2]; c++; }
                int k = (y * m + x) * 3;
                o[k] = (byte)(r / c); o[k + 1] = (byte)(g / c); o[k + 2] = (byte)(b / c);
            }
        });
        return o;
    }

    /// <summary>The app's top-down preview again (ground with buildings in red), after the 3D editor changed the map.</summary>
    public static bool WritePreview(string mapDir, MapLayout L, IEnumerable<PlacedBuilding> buildings, int n = 768)
    {
        var cached = CachedGround(mapDir);
        var g = cached is { } c && c.N >= n ? (Shrink(c.Rgb, c.N, n), n) : Ground(mapDir, L, n);
        if (g == null) return false;
        var (rgb, size) = g.Value;
        var img = new Image8(size, size, 3, rgb);
        double s = size / (double)L.Size;
        foreach (var b in buildings)
        {
            int cx = (int)(b.Pos.X * s), cy = (int)((L.Size - b.Pos.Z) * s);
            int rad = Math.Max(1, (int)Math.Round(Math.Min(b.Model.SizeX, b.Model.SizeZ) * s / 2));
            for (int yy = cy - rad; yy <= cy + rad; yy++)
                for (int xx = cx - rad; xx <= cx + rad; xx++)
                    if (xx >= 0 && yy >= 0 && xx < size && yy < size) img.Set(xx, yy, 200, 64, 52);
        }
        Png.Write(Path.Combine(mapDir, "preview.png"), img);
        return true;
    }

    /// <summary>
    /// Writes a map with its 3D changes into its files: the world file (heights and objects), the grass shading if the
    /// ground changed, the loot spots and infected areas of its mission, and the preview. Returns what it did.
    /// </summary>
    public static List<string> WriteMap(string mapDir, RealMapOptions o, string? mission, string? baseEnvDir, Applied a, MapWorld gen, bool groundChanged)
    {
        var log = new List<string>();
        string name = o.Name, low = name.ToLowerInvariant();
        var wrpPath = Path.Combine(mapDir, "source", name, "world", low + ".wrp");
        if (!File.Exists(wrpPath)) throw new FileNotFoundException("The map's world file is missing. Make the map again, then open it in 3D.", wrpPath);
        var wrp = WrpFile.Load(wrpPath, objects: false);
        if (wrp.TerrainX != gen.Grid || wrp.TerrainY != gen.Grid) throw new InvalidDataException("The map's world file doesn't fit what the 3D editor has. Make the map again, then open it in 3D.");
        for (int i = 0; i < a.Objects.Count; i++) a.Objects[i].Id = i;
        wrp.Heights = a.Heights;
        wrp.Objects = a.Objects;
        wrp.Save(wrpPath);
        log.Add($"Saved the world file with {a.Objects.Count:N0} objects ({Path.GetFileName(wrpPath)}).");
        if (groundChanged)
        {
            var gn = Path.Combine(mapDir, "png", "data", low + "_global_nohq.png");
            if (Directory.Exists(Path.GetDirectoryName(gn)))
            {
                TerrainWriter.WriteGlobalNormal(a.Heights, gen.Grid, gen.Cell, gen.Size, gn);
                log.Add("Updated the grass shading for the changed ground.");
            }
        }
        var buildings = BuildingsOf(a.Objects).ToList();
        var missionDir = mission == null ? null : Path.Combine(mapDir, "mission", mission);
        if (missionDir != null && Directory.Exists(missionDir))
        {
            var (placed, missing) = MissionWriter.WriteLootBuildings(buildings, Path.Combine(missionDir, "mapgroupproto.xml"), Path.Combine(missionDir, "mapgrouppos.xml"));
            log.Add($"Loot: {placed:N0} buildings have loot spots ({missing:N0} have none in DayZ's loot setup).");
            int areas = MissionWriter.UpdateInfected(buildings, Path.Combine(missionDir, "env"), baseEnvDir);
            if (areas >= 0) log.Add($"Infected: {areas:N0} areas around the buildings.");
        }
        else log.Add("The map has no server mission yet, so there were no loot spots to update.");
        try { if (WritePreview(mapDir, MapLayout.For(o.Size, o.HighDetail), buildings)) log.Add("Updated the preview."); }
        catch (Exception ex) when (ex is IOException or InvalidDataException) { log.Add("The preview couldn't be updated (" + ex.Message + ")."); }
        return log;
    }
}
