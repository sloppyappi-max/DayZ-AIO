using System.Globalization;
using System.Text;

namespace DayZAIO.Core.RealMap;

/// <summary>
/// Writes a generated map as the source of a DayZ terrain mod: the folder that goes on the P: drive (config.cpp, the
/// world file, ground materials) plus PNG textures that DayZ Tools' ImageToPAA turns into the .paa files the
/// materials point at. Layout follows Terrain Builder's own output: 512 px ground tiles with a 16 px overlap, a
/// satellite colour tile and a surface mask tile each, and one material per land cell listing the surfaces in it.
/// </summary>
public static class TerrainWriter
{
    /// <summary>A texture to convert: the PNG written here and the .paa path (inside the source folder) the game uses.</summary>
    public sealed record Texture(string Png, string Paa);

    public sealed record Output(string SourceDir, List<Texture> Textures, int Materials, int Tiles, string WrpPath, string PreviewPath);

    /// <summary>The textures a written map still needs converted: every PNG under workDir\png, with its .paa path.</summary>
    public static List<Texture> TexturesIn(string workDir, string name)
    {
        var png = Path.Combine(workDir, "png");
        if (!Directory.Exists(png)) return new();
        return Directory.EnumerateFiles(png, "*.png", SearchOption.AllDirectories)
            .Select(f => new Texture(f, name + "\\" + Path.ChangeExtension(Path.GetRelativePath(png, f), ".paa").Replace('/', '\\')))
            .OrderBy(t => t.Paa, StringComparer.Ordinal).ToList();
    }

    /// <summary>World, mod and folder names: a letter first, then letters, digits or _ (at most 32).</summary>
    public static bool ValidName(string name) => System.Text.RegularExpressions.Regex.IsMatch(name ?? "", "^[A-Za-z][A-Za-z0-9_]{0,31}$");

    private const int TilePx = 512, Step = 480, Overlap = 16;

    // ------------------------------------------------------------------ surfaces
    /// <summary>The DayZ ground surface for a satellite pixel (grass, dirt, rock…): what you walk on, hear and see up close.</summary>
    public static byte SurfaceOf(byte cov, byte det)
    {
        switch (det)
        {
            case Detail.Asphalt: case Detail.Gravel: case Detail.Rail: case Detail.Riverbed: return Surf.Gravel;
            case Detail.Dirt: case Detail.Trail: case Detail.Building: return Surf.Dirt;
            case Detail.Paved: return Surf.Concrete;
        }
        return cov switch
        {
            Cover.Meadow or Cover.Scrub or Cover.Wetland or Cover.Farm => Surf.Tall,
            Cover.Forest => Surf.Forest,
            Cover.Commercial or Cover.Industrial => Surf.Gravel,
            Cover.Farmyard or Cover.Sand or Cover.Water or Cover.Sea => Surf.Dirt,
            Cover.Rock => Surf.Rock,
            _ => Surf.Grass, // grass, residential, military, orchard
        };
    }

    /// <summary>When a tile has more than four surfaces, the rarest ones become the most alike of those left.</summary>
    private static readonly byte[][] Alike =
    {
        new[] { Surf.Tall, Surf.Forest, Surf.Dirt },        // grass
        new[] { Surf.Grass, Surf.Forest, Surf.Dirt },       // tall grass
        new[] { Surf.Tall, Surf.Grass, Surf.Dirt },         // forest floor
        new[] { Surf.Gravel, Surf.Grass, Surf.Concrete },   // dirt
        new[] { Surf.Dirt, Surf.Concrete, Surf.Rock },      // gravel
        new[] { Surf.Gravel, Surf.Dirt },                   // concrete
        new[] { Surf.Gravel, Surf.Dirt, Surf.Grass },       // rock
    };

    /// <summary>Mask colours of the four surface slots of a tile (Terrain Builder's order).</summary>
    private static readonly (byte R, byte G, byte B)[] SlotColour = { (0, 0, 0), (255, 0, 0), (0, 255, 0), (0, 0, 255) };

    // ------------------------------------------------------------------ satellite colours
    private static (double R, double G, double B) Mix((double R, double G, double B) a, (double R, double G, double B) b, double t) =>
        (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

    /// <summary>The colour of the ground seen from above at one satellite pixel (row 0 north), with light and shade.</summary>
    public static (byte R, byte G, byte B) SatColour(World w, int col, int row)
    {
        var sg = w.SGrid;
        col = Math.Clamp(col, 0, sg.N - 1); row = Math.Clamp(row, 0, sg.N - 1);
        int i = row * sg.N + col;
        byte cov = (byte)(w.Cov[i] & 15), det = (byte)(w.Cov[i] >> 4), tint = (byte)(w.Tint[i] & 63), leaf = (byte)(w.Tint[i] >> 6);
        double x = sg.X(col), z = sg.Z(row);
        double n1 = Noise.Fbm(x / 47, z / 47, 11), n2 = Noise.Value(x / 6.5, z / 6.5, 13), tv = (tint / 63.0 - 0.5);
        (double R, double G, double B) c = cov switch
        {
            Cover.Meadow => (114, 120, 68),
            Cover.Farm => Field(x, z, tint),
            Cover.Forest => leaf == 1 ? (48, 62, 38) : leaf == 2 ? (62, 80, 42) : (54, 70, 40),
            Cover.Scrub => (84, 96, 56),
            Cover.Residential => (102, 108, 70),
            Cover.Commercial => (126, 122, 110),
            Cover.Industrial => (118, 114, 102),
            Cover.Military => (106, 108, 80),
            Cover.Sand => (190, 176, 140),
            Cover.Rock => (126, 122, 114),
            Cover.Wetland => (76, 92, 62),
            Cover.Orchard => (90, 108, 58),
            Cover.Farmyard => (120, 110, 86),
            Cover.Water or Cover.Sea => (70, 82, 76),
            _ => (96, 110, 62),
        };
        if (cov is Cover.Residential or Cover.Farmyard)
        {
            // gardens: vegetable beds and lawns darker, trodden and bare patches lighter
            double n3 = Noise.Value(x / 11, z / 11, 29);
            if (n3 > 0.68) c = Mix(c, (78, 94, 46), (n3 - 0.68) / 0.32 * 0.8);
            else if (n3 < 0.2) c = Mix(c, (124, 114, 86), (0.2 - n3) / 0.2 * 0.7);
        }
        double k = 0.88 + 0.2 * n1 + 0.08 * (n2 - 0.5) + 0.12 * tv;
        if (cov == Cover.Forest) k *= 0.85 + 0.3 * Noise.Value(x / 2.6, z / 2.6, 17); // tree crowns
        c = (c.R * k, c.G * k, c.B * k);
        if (cov is Cover.Water or Cover.Sea)
        {
            double depth = Math.Clamp(-w.H(x, z) / 18.0, 0, 1);
            c = Mix(c, (40, 54, 58), depth);
        }
        double dk = 0.94 + 0.1 * n2;
        switch (det)
        {
            case Detail.Asphalt: c = (70 * dk, 70 * dk, 68 * dk); break;
            case Detail.Gravel: c = (132 * dk, 125 * dk, 112 * dk); break;
            case Detail.Dirt: c = (120 * dk, 105 * dk, 82 * dk); break;
            case Detail.Trail: c = Mix(c, (118, 104, 80), 0.6); break;
            case Detail.Rail: c = (94 * dk, 88 * dk, 82 * dk); break;
            case Detail.Building: c = (100 * dk, 94 * dk, 84 * dk); break;
            case Detail.Riverbed: c = (74 * dk, 82 * dk, 72 * dk); break;
            case Detail.Paved: c = (112 * dk, 112 * dk, 108 * dk); break;
        }
        // the real colours from the satellite picture, over the land use's: Sentinel-2 is darker than DayZ's ground,
        // so it's brightened first. Roads, paths, rails and building pads keep their own colour, so they stay sharp.
        bool real = false;
        if (w.Sat?.Smooth(x, z) is var (sr, sgr, sb))
        {
            double a = det switch
            {
                Detail.Asphalt or Detail.Rail or Detail.Paved or Detail.Building => 0.15,
                Detail.Gravel or Detail.Dirt or Detail.Trail or Detail.Riverbed => 0.35,
                _ => cov is Cover.Water or Cover.Sea ? 0.35 : 0.62,
            };
            (double r, double g, double b) sat = (14 + sr * 1.5, 14 + sgr * 1.5, 12 + sb * 1.5);
            // bright roofs, greenhouses and clouds in the picture would read as snow on the ground:
            // hold the borrowed colour to the brightness of sunlit dry grass or bare soil
            double lum = 0.3 * sat.r + 0.59 * sat.g + 0.11 * sat.b;
            if (lum > 150) { double dim = 150 / lum; sat = (sat.r * dim, sat.g * dim, sat.b * dim); a *= 0.6; }
            c = Mix(c, sat, a);
            real = true;
        }
        // light from the north-west, gently: the game lights the ground as well
        double d = w.L.Cell;
        double gx = (w.H(x + d, z) - w.H(x - d, z)) / (2 * d), gz = (w.H(x, z + d) - w.H(x, z - d)) / (2 * d);
        double len = Math.Sqrt(gx * gx + gz * gz + 1);
        double lit = (-gx * -0.5 + -gz * 0.5 + 0.7071) / len; // normal · light, light = (-0.5, 0.7071, 0.5)
        // (the satellite picture has the real sun's shade already)
        double shade = Math.Clamp(1 + (real ? 0.25 : 0.45) * (lit - 0.7071), 0.72, 1.14);
        return (B(c.R * shade), B(c.G * shade), B(c.B * shade));
    }

    private static byte B(double v) => (byte)Math.Clamp((int)Math.Round(v), 0, 255);

    /// <summary>Fields: crop rows along a direction of their own, in green, yellow or brown.</summary>
    private static (double, double, double) Field(double x, double z, byte tint)
    {
        double a = tint * 2.85 * Math.PI / 180;
        double s = x * Math.Cos(a) + z * Math.Sin(a);
        double stripe = Math.Sin(s * Math.PI / 2.2) > 0 ? 1.06 : 0.94;
        (double R, double G, double B) baseC = (tint % 3) switch { 0 => (112, 124, 64), 1 => (164, 150, 94), _ => (128, 110, 80) };
        return (baseC.R * stripe, baseC.G * stripe, baseC.B * stripe);
    }

    // ------------------------------------------------------------------ writing
    /// <summary>
    /// Writes everything into <paramref name="workDir"/>: source\&lt;Name&gt;\… (config.cpp, world, materials) and png\… (textures to convert).
    /// </summary>
    public static Output Write(World w, string workDir, IProgress<Progress>? progress = null, CancellationToken ct = default)
    {
        var o = w.Options;
        if (!ValidName(o.Name)) throw new ArgumentException("The map name must start with a letter and use only letters, digits and _ (32 at most).");
        var L = w.L;
        string name = o.Name, low = name.ToLowerInvariant();
        string src = Path.Combine(workDir, "source", name);
        string png = Path.Combine(workDir, "png");
        const string busy = "Close the program that has one of the map's files open (Terrain Builder, an image viewer or a window showing that folder), then make the map again.";
        SafeFiles.DeleteFolder(src, $"The map's files in {src} are in use. {busy}");
        SafeFiles.DeleteFolder(png, $"The map's textures in {png} are in use. {busy}");
        foreach (var d in new[] { Path.Combine(src, "world"), Path.Combine(src, "data", "layers"), Path.Combine(src, "navmesh"), Path.Combine(png, "data", "layers") })
            Directory.CreateDirectory(d);
        var textures = new List<Texture>();
        string Game(string rel) => name + "\\" + rel.Replace('/', '\\');
        Texture Tex(string rel)
        {
            var t = new Texture(Path.Combine(png, rel.Replace('\\', Path.DirectorySeparatorChar)), Game(Path.ChangeExtension(rel, ".paa")));
            lock (textures) textures.Add(t);
            return t;
        }

        // ---- ground tiles: satellite colours, surface masks and the land cells they own
        int tiles = L.Tiles, cp = (int)Math.Round(L.LandCell / L.SatRes);
        var flat = Tex(@"data\layers\n_flat_nohq.png");
        var flatImg = new Image8(64, 64, 3);
        for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) flatImg.Set(x, y, 128, 128, 255);
        Png.Write(flat.Png, flatImg);
        var tileSlots = new byte[tiles * tiles][];
        var cellMasks = new Dictionary<int, int>[tiles * tiles]; // land cell index (row 0 north) -> slots present
        int doneTiles = 0;
        Parallel.For(0, tiles * tiles, new ParallelOptions { CancellationToken = ct }, t =>
        {
            int ti = t % tiles, tj = t / tiles;
            int gx0 = Step * ti - Overlap, gy0 = Step * tj - Overlap;
            var surf = new byte[TilePx * TilePx];
            var sat = new Image8(TilePx, TilePx, 3);
            var counts = new int[Surf.Names.Length];
            for (int ly = 0; ly < TilePx; ly++)
                for (int lx = 0; lx < TilePx; lx++)
                {
                    int gc = Math.Clamp(gx0 + lx, 0, L.SatPx - 1), gr = Math.Clamp(gy0 + ly, 0, L.SatPx - 1);
                    int gi = gr * L.SatPx + gc;
                    byte s = SurfaceOf((byte)(w.Cov[gi] & 15), (byte)(w.Cov[gi] >> 4));
                    surf[ly * TilePx + lx] = s; counts[s]++;
                    var (r, g, b) = SatColour(w, gc, gr);
                    sat.Set(lx, ly, r, g, b);
                }
            // at most four surfaces in a tile
            var map = Enumerable.Range(0, counts.Length).Select(x => (byte)x).ToArray();
            while (counts.Count(c => c > 0) > 4)
            {
                int rare = Enumerable.Range(0, counts.Length).Where(x => counts[x] > 0).OrderBy(x => counts[x]).First();
                int to = Alike[rare].Select(x => (int)x).FirstOrDefault(x => counts[x] > 0, -1);
                if (to < 0) to = Enumerable.Range(0, counts.Length).Where(x => x != rare && counts[x] > 0).OrderByDescending(x => counts[x]).First();
                counts[to] += counts[rare]; counts[rare] = 0;
                for (int k = 0; k < map.Length; k++) if (map[k] == rare) map[k] = (byte)to;
            }
            var slots = Enumerable.Range(0, counts.Length).Where(x => counts[x] > 0).Select(x => (byte)x).ToArray();
            var slotOf = new int[counts.Length];
            for (int k = 0; k < slots.Length; k++) slotOf[slots[k]] = k;
            var mask = new Image8(TilePx, TilePx, 4);
            for (int p = 0; p < surf.Length; p++)
            {
                surf[p] = (byte)slotOf[map[surf[p]]];
                var c = SlotColour[surf[p]];
                mask.Set(p % TilePx, p / TilePx, c.R, c.G, c.B, 255);
            }
            // the land cells this tile owns, and which of its surfaces each one shows (2 px margin for blending)
            var cells = new Dictionary<int, int>();
            for (int cy = 0; cy < L.Land; cy++)
            {
                if (L.TileOf(cy) != tj) continue;
                for (int cx = 0; cx < L.Land; cx++)
                {
                    if (L.TileOf(cx) != ti) continue;
                    int present = 0;
                    for (int py = cy * cp - 2; py < (cy + 1) * cp + 2; py++)
                        for (int px = cx * cp - 2; px < (cx + 1) * cp + 2; px++)
                        {
                            int lx = Math.Clamp(px, 0, L.SatPx - 1) - gx0, ly = Math.Clamp(py, 0, L.SatPx - 1) - gy0;
                            if (lx < 0 || ly < 0 || lx >= TilePx || ly >= TilePx) continue;
                            present |= 1 << surf[ly * TilePx + lx];
                        }
                    if (present == 0) present = 1;
                    cells[cy * L.Land + cx] = present;
                }
            }
            tileSlots[t] = slots;
            cellMasks[t] = cells;
            Png.Write(Tex($@"data\layers\s_{ti:000}_{tj:000}_lco.png").Png, sat, System.IO.Compression.CompressionLevel.Fastest);
            Png.Write(Tex($@"data\layers\m_{ti:000}_{tj:000}_lca.png").Png, mask, System.IO.Compression.CompressionLevel.Fastest);
            int dn = Interlocked.Increment(ref doneTiles);
            progress?.Report(new Progress("write", 0.05 + 0.6 * dn / (tiles * tiles), $"Writing the ground textures: tile {dn} of {tiles * tiles} (satellite colour and surface mask PNGs)"));
        });
        ct.ThrowIfCancellationRequested();

        // ---- one material per tile and set of surfaces; every land cell points at one
        var materials = new List<string>();
        var matIndex = new Dictionary<(int, int), int>();
        var cellsSouthUp = new ushort[L.Land * L.Land];
        for (int t = 0; t < tiles * tiles; t++)
        {
            int ti = t % tiles, tj = t / tiles;
            var slots = tileSlots[t];
            foreach (var (cell, present) in cellMasks[t].OrderBy(kv => kv.Key))
            {
                if (!matIndex.TryGetValue((t, present), out var mi))
                {
                    var parts = slots.Select((s, k) => (present & (1 << k)) != 0 ? $"l{s:00}" : "n");
                    var file = $"p_{ti:000}-{tj:000}_{string.Join("_", parts)}.rvmat";
                    File.WriteAllText(Path.Combine(src, "data", "layers", file), Rvmat(w, name, ti, tj, slots, present), new UTF8Encoding(false));
                    materials.Add(Game(@"data\layers\" + file));
                    mi = materials.Count; // 0 is "no material"
                    matIndex[(t, present)] = mi;
                }
                int cx = cell % L.Land, cyNorth = cell / L.Land;
                cellsSouthUp[(L.Land - 1 - cyNorth) * L.Land + cx] = (ushort)mi;
            }
        }

        // ---- whole-map textures: outside the map, mid-distance detail, grass shading
        progress?.Report(new Progress("write", 0.7, "Writing the map-wide textures: the land outside the map, distant detail and ground shading"));
        WriteOutside(w, Tex($@"data\{low}_outside_co.png").Png);
        WriteMiddle(Tex($@"data\{low}_middle_mco.png").Png, o.Seed);
        WriteGlobalNormal(w, Tex($@"data\{low}_global_nohq.png").Png);

        // ---- the world file
        progress?.Report(new Progress("write", 0.8, $"Writing the world file ({low}.wrp): {w.Heights.Length:#,0} height points, {materials.Count:#,0} ground materials, {w.Objects.Count:#,0} objects"));
        var wrpPath = Path.Combine(src, "world", low + ".wrp");
        new WrpFile
        {
            LandX = L.Land, LandY = L.Land, TerrainX = L.Grid, TerrainY = L.Grid, CellSize = (float)L.LandCell,
            Heights = w.Heights, Cells = cellsSouthUp, Materials = materials, Objects = w.Objects,
        }.Save(wrpPath);

        // ---- config.cpp
        File.WriteAllText(Path.Combine(src, "config.cpp"), Config(w), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(src, "navmesh", "README.txt"),
            $"Put {low}.nm here (made with DayZDiag: see the map maker's \"Navigation mesh\" steps), then pack the map again.\r\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(src, MapPacker.Marker),
            $"Made by DayZ AIO's real-world map maker: {o.Title} ({o.Lat.ToString("0.#####", CultureInfo.InvariantCulture)}, {o.Lon.ToString("0.#####", CultureInfo.InvariantCulture)}), {L.Size} m.\r\n", new UTF8Encoding(false));

        progress?.Report(new Progress("write", 0.9, "Drawing the preview picture"));
        var preview = Path.Combine(workDir, "preview.png");
        WritePreview(w, preview, 768);
        progress?.Report(new Progress("write", 1, "Map files written"));
        return new Output(src, textures, materials.Count, tiles, wrpPath, preview);
    }

    private static string F(double v) => ((float)v).ToString("R", CultureInfo.InvariantCulture);

    /// <summary>A land cell's material: satellite and mask of its tile, then the textures of the surfaces it shows.</summary>
    public static string Rvmat(World w, string name, int ti, int tj, byte[] slots, int present)
    {
        var L = w.L;
        double k = 1.0 / (TilePx * L.SatRes);
        string Tile(string kind, string suffix) => $@"{name}\data\layers\{kind}_{ti:000}_{tj:000}_{suffix}.paa";
        var sb = new StringBuilder();
        void Line(string s) => sb.Append(s).Append("\r\n");
        Line("ambient[]={0.9,0.9,0.9,1};");
        Line("diffuse[]={0.9,0.9,0.9,1};");
        Line("forcedDiffuse[]={0.02,0.02,0.02,1};");
        Line("emmisive[]={0,0,0,0};");
        Line("specular[]={0,0,0,0};");
        Line("specularPower=0;");
        Line("PixelShaderID=\"TerrainSNX\";");
        Line("VertexShaderID=\"Terrain\";");
        void Stage(int n, string tex, int texGen) { Line($"class Stage{n}"); Line("{"); Line($"\ttexture=\"{tex}\";"); Line($"\ttexGen={texGen};"); Line("};"); }
        void TexGen(int n, string source, double[] aside, double[] up, double[] dir, double[] pos)
        {
            string V(double[] v) => "{" + string.Join(",", v.Select(F)) + "}";
            Line($"class TexGen{n}"); Line("{"); Line($"\tuvSource=\"{source}\";"); Line("\tclass uvTransform"); Line("\t{");
            Line($"\t\taside[]={V(aside)};"); Line($"\t\tup[]={V(up)};"); Line($"\t\tdir[]={V(dir)};"); Line($"\t\tpos[]={V(pos)};");
            Line("\t};"); Line("};");
        }
        double x0 = L.TileX0(ti), zTop = L.TileZTop(tj);
        double[] tileAside = { k, 0, 0 }, tileUp = { 0, 0, k }, tileDir = { 0, -k, 0 }, tilePos = { -x0 * k, zTop * k, 0 };
        Stage(0, Tile("s", "lco"), 3);
        Stage(1, Tile("m", "lca"), 4);
        TexGen(3, "worldPos", tileAside, tileUp, tileDir, tilePos);
        TexGen(4, "worldPos", tileAside, tileUp, tileDir, tilePos);
        TexGen(0, "tex", new double[] { 1, 0, 0 }, new double[] { 0, 1, 0 }, new double[] { 0, 0, 1 }, new double[] { 0, 0, 0 });
        TexGen(1, "tex", new double[] { 10, 0, 0 }, new double[] { 0, 10, 0 }, new double[] { 0, 0, 10 }, new double[] { 0, 0, 0 });
        TexGen(2, "tex", new double[] { 10, 0, 0 }, new double[] { 0, 10, 0 }, new double[] { 0, 0, 10 }, new double[] { 0, 0, 0 });
        Stage(2, "#(rgb,1,1,1)color(0.5,0.5,0.5,1,cdt)", 0);
        for (int s = 0; s < slots.Length; s++)
        {
            bool on = (present & (1 << s)) != 0;
            string surf = Surf.Names[slots[s]];
            Stage(3 + 2 * s, on ? $@"dz\surfaces\data\terrain\{surf}_nopx.paa" : "", 1);
            Stage(4 + 2 * s, on ? $@"dz\surfaces\data\terrain\{surf}_ca.paa" : "", 2);
        }
        Stage(14, $@"{name}\data\layers\n_flat_nohq.paa", 3);
        return sb.ToString();
    }

    private static void WriteOutside(World w, string path)
    {
        int n = 1024; var img = new Image8(n, n, 3); var sg = w.SGrid;
        Parallel.For(0, n, y =>
        {
            for (int x = 0; x < n; x++)
            {
                var (r, g, b) = SatColour(w, (int)((x + 0.5) * sg.N / n), (int)((y + 0.5) * sg.N / n));
                img.Set(x, y, r, g, b);
            }
        });
        Png.Write(path, img);
    }

    /// <summary>Seamless grey noise that breaks up the satellite colours at middle distances.</summary>
    private static void WriteMiddle(string path, int seed)
    {
        int n = 1024; var img = new Image8(n, n, 3);
        double Wrap(double x, double y, int period, int s)
        {
            // value noise on a lattice that repeats every period cells, so the texture tiles without seams
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            double fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int M(int v) => ((v % period) + period) % period;
            double a = Noise.Rand(M(xi), M(yi), s), b = Noise.Rand(M(xi + 1), M(yi), s), c = Noise.Rand(M(xi), M(yi + 1), s), d = Noise.Rand(M(xi + 1), M(yi + 1), s);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }
        Parallel.For(0, n, y =>
        {
            for (int x = 0; x < n; x++)
            {
                double v = 0, amp = 0.5, norm = 0;
                for (int oct = 0, period = 8; oct < 5; oct++, period *= 2) { v += Wrap(x * period / (double)n, y * period / (double)n, period, seed + oct * 31) * amp; norm += amp; amp *= 0.55; }
                byte g = B(128 + (v / norm - 0.5) * 230);
                img.Set(x, y, g, g, g);
            }
        });
        Png.Write(path, img);
    }

    /// <summary>
    /// Slope of the whole map for grass shading: red and green lean with the ground (east and north), blue is 0.
    /// Row 0 is the south edge, as in Bohemia's terrain sample.
    /// </summary>
    private static void WriteGlobalNormal(World w, string path) => WriteGlobalNormal(w.Heights, w.L.Grid, w.L.Cell, w.L.Size, path);

    /// <summary>The grass shading texture from a height grid (row 0 south), e.g. after the ground was changed in the 3D editor.</summary>
    public static void WriteGlobalNormal(float[] heights, int grid, double cell, int size, string path)
    {
        double H(double x, double z) => FloatGrid.Sample(heights, grid, cell, x, z);
        int n = size >= 10240 ? 2048 : 1024; var img = new Image8(n, n, 4);
        double px = size / (double)n, d = Math.Max(px, cell);
        Parallel.For(0, n, y =>
        {
            double z = (y + 0.5) * px;
            for (int x = 0; x < n; x++)
            {
                double xx = (x + 0.5) * px;
                double gx = (H(xx + d, z) - H(xx - d, z)) / (2 * d), gz = (H(xx, z + d) - H(xx, z - d)) / (2 * d);
                double len = Math.Sqrt(gx * gx + gz * gz + 1);
                img.Set(x, y, B(127.5 - 120 * gx / len), B(127.5 - 120 * gz / len), 0, 255);
            }
        });
        Png.Write(path, img);
    }

    /// <summary>A picture of the map for the app: ground colours with buildings in red and roads dark.</summary>
    public static void WritePreview(World w, string path, int n)
    {
        var img = new Image8(n, n, 3); var sg = w.SGrid;
        Parallel.For(0, n, y =>
        {
            for (int x = 0; x < n; x++)
            {
                var (r, g, b) = SatColour(w, (int)((x + 0.5) * sg.N / n), (int)((y + 0.5) * sg.N / n));
                img.Set(x, y, r, g, b);
            }
        });
        double s = n / (double)w.L.Size;
        foreach (var b in w.Buildings)
        {
            int cx = (int)(b.Pos.X * s), cy = (int)((w.L.Size - b.Pos.Z) * s);
            int rad = Math.Max(1, (int)Math.Round(Math.Min(b.Model.SizeX, b.Model.SizeZ) * s / 2));
            for (int yy = cy - rad; yy <= cy + rad; yy++)
                for (int xx = cx - rad; xx <= cx + rad; xx++)
                    if (xx >= 0 && yy >= 0 && xx < n && yy < n) img.Set(xx, yy, 200, 64, 52);
        }
        Png.Write(path, img);
    }

    // ------------------------------------------------------------------ config.cpp
    private static string Q(string s) => s.Replace("\"", "'").Replace("\r", " ").Replace("\n", " ");

    public static string Config(World w)
    {
        var o = w.Options; var L = w.L;
        string name = o.Name, low = name.ToLowerInvariant();
        string title = string.IsNullOrWhiteSpace(o.Title) ? name : o.Title.Trim();
        var spawn = w.Spawns.Count > 0 ? w.Spawns[0] : new P2(L.Size / 2.0, L.Size / 2.0);
        var look = w.Names.FirstOrDefault()?.Pos ?? new P2(L.Size / 2.0, L.Size / 2.0);
        var dir = (look - spawn).Length > 1 ? (look - spawn).Normalized() : new P2(0, 1);
        double sy = w.H(spawn.X, spawn.Z);
        var sb = new StringBuilder();
        void Line(string s = "") => sb.Append(s).Append("\r\n");
        Line($"// {Q(title)}: a real-world DayZ map made with DayZ AIO from OpenStreetMap (© OpenStreetMap contributors, ODbL)");
        Line($"// and AWS Terrain Tiles heights. Centre: {o.Lat.ToString("0.#####", CultureInfo.InvariantCulture)}, {o.Lon.ToString("0.#####", CultureInfo.InvariantCulture)}; {L.Size} m across.");
        Line("class CfgPatches");
        Line("{");
        Line($"\tclass {name}");
        Line("\t{");
        Line("\t\tunits[] = {};");
        Line("\t\tweapons[] = {};");
        Line("\t\trequiredVersion = 0.1;");
        Line("\t\trequiredAddons[] = {\"DZ_Data\"};");
        Line("\t};");
        Line("};");
        Line("class CfgCharacterScenes");
        Line("{");
        Line($"\tclass {low}");
        Line("\t{");
        Line("\t\tclass loc1");
        Line("\t\t{");
        Line($"\t\t\ttarget[] = {{{F(spawn.X + dir.X * 40)}, {F(spawn.Z + dir.Z * 40)}, {F(sy + 2)}}};");
        Line($"\t\t\tposition[] = {{{F(spawn.X)}, {F(spawn.Z)}, 1.1}};");
        Line("\t\t\tfov = 0.5236;");
        Line("\t\t\tdate[] = {2026, 6, 20, 10, 30};");
        Line("\t\t\tovercast = 0.2;");
        Line("\t\t\train = 0.0;");
        Line("\t\t\tfog = 0.0;");
        Line("\t\t};");
        Line("\t};");
        Line("};");
        Line("class CfgMissions");
        Line("{");
        Line("\tclass Cutscenes");
        Line("\t{");
        Line($"\t\tclass {name}_Menu");
        Line("\t\t{");
        Line($"\t\t\tdirectory = \"\\intro.{low}\";");
        Line("\t\t};");
        Line("\t};");
        Line("};");
        Line("class CfgWorlds");
        Line("{");
        Line("\tclass CAWorld;");
        Line($"\tclass {name}: CAWorld");
        Line("\t{");
        Line($"\t\tdescription = \"{Q(title)}\";");
        Line($"\t\tworldName = \"{name}\\world\\{low}.wrp\";");
        Line($"\t\tlongitude = {F(o.Lon)};\t// east is positive");
        Line($"\t\tlatitude = {F(-o.Lat)};\t// south is positive");
        Line($"\t\tcutscenes[] = {{\"{name}_Menu\"}};");
        Line("\t\tclass Navmesh");
        Line("\t\t{");
        Line($"\t\t\tnavmeshName = \"{name}\\navmesh\\{low}.nm\";");
        Line("\t\t\tfilterIsolatedIslandsOnLoad = true;");
        Line("\t\t\tvisualiseOffset = 0.0;");
        Line("\t\t\tclass GenParams");
        Line("\t\t\t{");
        Line("\t\t\t\ttileWidth = 50.0;");
        Line("\t\t\t\tcellSize1 = 0.25;");
        Line("\t\t\t\tcellSize2 = 0.1;");
        Line("\t\t\t\tcellSize3 = 0.1;");
        Line("\t\t\t\tfilterIsolatedIslands = true;");
        Line($"\t\t\t\tseedPosition[] = {{{F(spawn.X)}, {F(sy)}, {F(spawn.Z)}}};");
        Line("\t\t\t\tclass Agent");
        Line("\t\t\t\t{");
        Line("\t\t\t\t\tdiameter = 0.6;");
        Line("\t\t\t\t\tstandHeight = 1.5;");
        Line("\t\t\t\t\tcrouchHeight = 1.0;");
        Line("\t\t\t\t\tproneHeight = 0.5;");
        Line("\t\t\t\t\tmaxStepHeight = 0.45;");
        Line("\t\t\t\t\tmaxSlope = 60.0;");
        Line("\t\t\t\t};");
        Line("\t\t\t\tclass Links");
        Line("\t\t\t\t{");
        // infected climb over low walls and fences
        foreach (var (cls, length, height, centre) in new[] { ("Fence_Low", 1.6, 0.6, 0.3), ("Fence_Mid", 2.4, 1.2, 0.8), ("Fence_High", 3.0, 1.8, 1.3) })
        {
            Line($"\t\t\t\t\tclass {cls}");
            Line("\t\t\t\t\t{");
            Line($"\t\t\t\t\t\tjumpLength = {F(length)};");
            Line($"\t\t\t\t\t\tjumpHeight = {F(height)};");
            Line($"\t\t\t\t\t\tminCenterHeight = {F(centre)};");
            Line("\t\t\t\t\t\tjumpDropdownMin = 0.5;");
            Line("\t\t\t\t\t\tjumpDropdownMax = -0.5;");
            Line("\t\t\t\t\t\tareaType = \"jump0\";");
            Line("\t\t\t\t\t\tflags[] = {\"jumpOver\"};");
            Line("\t\t\t\t\t\tcolor = 0x66ff8800;");
            Line("\t\t\t\t\t};");
        }
        Line("\t\t\t\t};");
        Line("\t\t\t};");
        Line("\t\t};");
        Line("\t\tstartTime = \"10:30\";");
        Line("\t\tstartDate = \"20/06/2026\";");
        Line($"\t\tcenterPosition[] = {{{F(L.Size / 2.0)}, {F(L.Size / 2.0)}, 300.0}};");
        Line("\t\tclutterGrid = 1.0;");
        Line("\t\tclutterDist = 125.0;");
        Line("\t\tnoDetailDist = 65.0;");
        Line("\t\tfullDetailDist = 10.0;");
        Line("\t\tvolFogOffset = 0;");
        Line("\t\tclass UsedTerrainMaterials");
        Line("\t\t{");
        for (int i = 0; i < Surf.Names.Length; i++) Line($"\t\t\tmaterial{i + 1} = \"dz\\surfaces\\data\\terrain\\{Surf.Names[i]}.rvmat\";");
        Line("\t\t};");
        Line($"\t\tmidDetailTexture = \"{name}\\data\\{low}_middle_mco.paa\";");
        Line($"\t\tterrainNormalTexture = \"{name}\\data\\{low}_global_nohq.paa\";");
        Line("\t\tclass OutsideTerrain");
        Line("\t\t{");
        Line($"\t\t\tsatellite = \"{name}\\data\\{low}_outside_co.paa\";");
        Line("\t\t\tenableTerrainSynth = false;");
        Line("\t\t\tclass Layers");
        Line("\t\t\t{");
        Line("\t\t\t\tclass Layer0");
        Line("\t\t\t\t{");
        Line("\t\t\t\t\tnopx = \"dz\\surfaces\\data\\terrain\\cp_grass_nopx.paa\";");
        Line("\t\t\t\t\ttexture = \"dz\\surfaces\\data\\terrain\\cp_grass_ca.paa\";");
        Line("\t\t\t\t};");
        Line("\t\t\t};");
        Line("\t\t};");
        Line("\t\tclass Names");
        Line("\t\t{");
        int ni = 0;
        foreach (var p in w.Names)
        {
            Line($"\t\t\tclass Place_{ni++}");
            Line("\t\t\t{");
            Line($"\t\t\t\tname = \"{Q(p.Name)}\";");
            Line($"\t\t\t\tposition[] = {{{F(p.Pos.X)}, {F(p.Pos.Z)}}};");
            Line($"\t\t\t\ttype = \"{p.Type}\";");
            Line("\t\t\t};");
        }
        Line("\t\t};");
        Line("\t\tclass Grid");
        Line("\t\t{");
        Line("\t\t\toffsetX = 0.0;");
        Line("\t\t\toffsetY = 0.0;");
        foreach (var (zoom, max, fmt, step) in new[] { (1, "0.15", "000", "100.0"), (2, "0.85", "00", "1000.0"), (3, "1e+030", "0", "10000.0") })
        {
            Line($"\t\t\tclass Zoom{zoom}");
            Line("\t\t\t{");
            Line($"\t\t\t\tzoomMax = {max};");
            Line("\t\t\t\tformat = \"XY\";");
            Line($"\t\t\t\tformatX = \"{fmt}\";");
            Line($"\t\t\t\tformatY = \"{fmt}\";");
            Line($"\t\t\t\tstepX = {step};");
            Line($"\t\t\t\tstepY = {step};");
            Line("\t\t\t};");
        }
        Line("\t\t};");
        Line("\t\tmapDisplayNameKey = \"#STR_CfgVehicles_ChernarusMap0\";");
        Line("\t\tmapDescriptionKey = \"#STR_CfgVehicles_ChernarusMap1\";");
        Line("\t\tmapTextureClosed = \"dz\\gear\\navigation\\data\\map_chernarus_co.paa\";");
        Line("\t\tmapTextureOpened = \"dz\\structures\\signs\\tourist\\data\\karta_co.paa\";");
        Line("\t\tmapTextureLegend = \"dz\\structures\\signs\\tourist\\data\\karta_side_co.paa\";");
        Line("\t\tuserMapPath = \"dz\\gear\\navigation\\data\\usermap\";");
        Line("\t\tminTreesInForestSquare = 10;");
        Line("\t\tminRocksInRockSquare = 5;");
        Line("\t\tsoundMapAttenCoef = 0.01;");
        Line("\t\tclass SoundMapValues");
        Line("\t\t{");
        Line("\t\t\ttreehard = 0.03;");
        Line("\t\t\ttreesoft = 0.03;");
        Line("\t\t\tbushhard = 0.0;");
        Line("\t\t\tbushsoft = 0.0;");
        Line("\t\t\tforest = 1.0;");
        Line("\t\t\thouse = 0.3;");
        Line("\t\t\tchurch = 0.5;");
        Line("\t\t};");
        Line("\t\tclass Sounds");
        Line("\t\t{");
        Line("\t\t\tsounds[] = {};");
        Line("\t\t};");
        Line("\t\tclass Ambient {};");
        Line("\t};");
        Line("};");
        return sb.ToString();
    }
}
