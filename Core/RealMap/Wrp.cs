using System.Text;

namespace DayZAIO.Core.RealMap;

/// <summary>One object placed on the map: a model and its 4×3 matrix (aside, up, dir, position).</summary>
public sealed class WrpObject
{
    public string Model { get; set; } = "";
    public float[] Matrix { get; set; } = new float[12];
    public int Id { get; set; }

    public float X => Matrix[9];
    public float Y => Matrix[10];
    public float Z => Matrix[11];

    /// <summary>
    /// An upright object turned to a compass heading (degrees, 0 = north, 90 = east) and scaled, with its model
    /// origin at (x, y, z).
    /// </summary>
    public static WrpObject Upright(string model, double x, double y, double z, double heading, double scale = 1)
    {
        double h = heading * Math.PI / 180, c = Math.Cos(h) * scale, s = Math.Sin(h) * scale;
        return new WrpObject
        {
            Model = model,
            Matrix = new[] { (float)c, 0f, (float)-s, 0f, (float)scale, 0f, (float)s, 0f, (float)c, (float)x, (float)y, (float)z },
        };
    }

    /// <summary>An object tilted so its up axis follows <paramref name="up"/> and its front points along <paramref name="dir"/>.</summary>
    public static WrpObject Tilted(string model, double x, double y, double z, (double X, double Y, double Z) dir, (double X, double Y, double Z) up, double scale = 1)
    {
        var d = Norm(dir);
        // make up perpendicular to dir
        var dot = up.X * d.X + up.Y * d.Y + up.Z * d.Z;
        var u = Norm((up.X - d.X * dot, up.Y - d.Y * dot, up.Z - d.Z * dot));
        // aside = up × dir
        var a = (u.Y * d.Z - u.Z * d.Y, u.Z * d.X - u.X * d.Z, u.X * d.Y - u.Y * d.X);
        float S(double v) => (float)(v * scale);
        return new WrpObject
        {
            Model = model,
            Matrix = new[] { S(a.Item1), S(a.Item2), S(a.Item3), S(u.X), S(u.Y), S(u.Z), S(d.X), S(d.Y), S(d.Z), (float)x, (float)y, (float)z },
        };
    }

    private static (double X, double Y, double Z) Norm((double X, double Y, double Z) v)
    {
        var l = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
        return l > 1e-12 ? (v.X / l, v.Y / l, v.Z / l) : (0, 1, 0);
    }
}

/// <summary>
/// Terrain Builder's editable world file (8WVR): heights, the ground material of every land cell and every
/// placed object. DayZ Tools' Addon Builder turns it into the game's binarized world when it packs the map.
/// </summary>
public sealed class WrpFile
{
    /// <summary>Number of land (material) cells across and down.</summary>
    public int LandX { get; set; }
    public int LandY { get; set; }
    /// <summary>Number of height samples across and down.</summary>
    public int TerrainX { get; set; }
    public int TerrainY { get; set; }
    /// <summary>Size of one land cell in metres.</summary>
    public float CellSize { get; set; }
    /// <summary>Heights in metres above sea level; row 0 is the south edge.</summary>
    public float[] Heights { get; set; } = Array.Empty<float>();
    /// <summary>Material of each land cell (row 0 south): 0 = none, n = Materials[n-1].</summary>
    public ushort[] Cells { get; set; } = Array.Empty<ushort>();
    /// <summary>Ground material (.rvmat) paths.</summary>
    public List<string> Materials { get; set; } = new();
    public List<WrpObject> Objects { get; set; } = new();

    public void Write(Stream s)
    {
        if (Heights.Length != TerrainX * TerrainY) throw new InvalidOperationException("Height grid is the wrong size.");
        if (Cells.Length != LandX * LandY) throw new InvalidOperationException("Material grid is the wrong size.");
        if (Materials.Count + 1 > ushort.MaxValue) throw new InvalidOperationException("Too many ground materials.");
        using var w = new BinaryWriter(s, Encoding.ASCII, leaveOpen: true);
        w.Write(Encoding.ASCII.GetBytes("8WVR"));
        w.Write(LandX); w.Write(LandY); w.Write(TerrainX); w.Write(TerrainY); w.Write(CellSize);
        foreach (var hgt in Heights) w.Write(hgt);
        foreach (var c in Cells) w.Write(c);
        w.Write(Materials.Count + 1);
        w.Write(0); // material 0: none
        foreach (var m in Materials)
        {
            var b = Encoding.ASCII.GetBytes(m);
            w.Write(b.Length); w.Write(b);
            w.Write(0); // no second texture
        }
        foreach (var o in Objects)
        {
            if (o.Matrix.Length != 12) throw new InvalidOperationException("An object matrix needs 12 numbers.");
            foreach (var f in o.Matrix) w.Write(f);
            w.Write(o.Id);
            var b = Encoding.ASCII.GetBytes(o.Model);
            w.Write(b.Length); w.Write(b);
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        using (var f = File.Create(tmp)) Write(f);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>Reads a world file; with <paramref name="objects"/> false only its ground (heights, cells, materials).</summary>
    public static WrpFile Read(Stream s, bool objects = true)
    {
        using var r = new BinaryReader(s, Encoding.ASCII, leaveOpen: true);
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "8WVR") throw new InvalidDataException("Not an editable (8WVR) world file.");
        var f = new WrpFile { LandX = r.ReadInt32(), LandY = r.ReadInt32(), TerrainX = r.ReadInt32(), TerrainY = r.ReadInt32(), CellSize = r.ReadSingle() };
        if (f.LandX <= 0 || f.LandY <= 0 || f.TerrainX <= 0 || f.TerrainY <= 0 || (long)f.TerrainX * f.TerrainY > 1 << 28) throw new InvalidDataException("World file has a bad size.");
        f.Heights = new float[f.TerrainX * f.TerrainY];
        for (int i = 0; i < f.Heights.Length; i++) f.Heights[i] = r.ReadSingle();
        f.Cells = new ushort[f.LandX * f.LandY];
        for (int i = 0; i < f.Cells.Length; i++) f.Cells[i] = r.ReadUInt16();
        int n = r.ReadInt32();
        for (int i = 0; i < n; i++)
        {
            int len = r.ReadInt32();
            var name = Encoding.ASCII.GetString(r.ReadBytes(len));
            if (len > 0) r.ReadBytes(r.ReadInt32());
            if (i > 0) f.Materials.Add(name);
        }
        while (objects && s.Position < s.Length)
        {
            var o = new WrpObject();
            for (int k = 0; k < 12; k++) o.Matrix[k] = r.ReadSingle();
            o.Id = r.ReadInt32();
            o.Model = Encoding.ASCII.GetString(r.ReadBytes(r.ReadInt32()));
            f.Objects.Add(o);
        }
        return f;
    }

    public static WrpFile Load(string path, bool objects = true)
    {
        using var s = new BufferedStream(File.OpenRead(path), 1 << 20);
        return Read(s, objects);
    }
}
