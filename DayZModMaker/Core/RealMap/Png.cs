using System.IO.Compression;

namespace DayZModMaker.Core.RealMap;

/// <summary>An 8-bit image, rows top to bottom, Channels bytes per pixel (1 gray, 2 gray+alpha, 3 RGB, 4 RGBA).</summary>
public sealed class Image8
{
    public int Width { get; }
    public int Height { get; }
    public int Channels { get; }
    public byte[] Data { get; }

    public Image8(int width, int height, int channels, byte[]? data = null)
    {
        if (width <= 0 || height <= 0 || channels is < 1 or > 4) throw new ArgumentException("Bad image size.");
        Width = width; Height = height; Channels = channels;
        Data = data ?? new byte[width * height * channels];
        if (Data.Length != width * height * channels) throw new ArgumentException("Image data is the wrong size.");
    }

    public void Set(int x, int y, byte r, byte g, byte b, byte a = 255)
    {
        int i = (y * Width + x) * Channels;
        switch (Channels)
        {
            case 1: Data[i] = r; break;
            case 2: Data[i] = r; Data[i + 1] = a; break;
            case 3: Data[i] = r; Data[i + 1] = g; Data[i + 2] = b; break;
            default: Data[i] = r; Data[i + 1] = g; Data[i + 2] = b; Data[i + 3] = a; break;
        }
    }
}

/// <summary>Reads and writes PNG files (8-bit, not interlaced). Enough for map tiles and terrain textures.</summary>
public static class Png
{
    private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
    private static readonly uint[] CrcTable = MakeCrcTable();

    private static uint[] MakeCrcTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    public static uint Crc32(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        uint c = 0xFFFFFFFFu;
        foreach (var x in a) c = CrcTable[(c ^ x) & 0xFF] ^ (c >> 8);
        foreach (var x in b) c = CrcTable[(c ^ x) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }

    private static uint BE(ReadOnlySpan<byte> s) => (uint)(s[0] << 24 | s[1] << 16 | s[2] << 8 | s[3]);

    public static Image8 Decode(byte[] png)
    {
        if (png.Length < 33 || !png.AsSpan(0, 8).SequenceEqual(Signature)) throw new InvalidDataException("Not a PNG file.");
        int pos = 8, w = 0, h = 0, depth = 0, type = 0, interlace = 0;
        byte[]? palette = null, trns = null;
        using var idat = new MemoryStream();
        while (pos + 12 <= png.Length)
        {
            int len = (int)BE(png.AsSpan(pos)); var tag = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            if (len < 0 || pos + 12 + len > png.Length) throw new InvalidDataException("Broken PNG chunk.");
            var body = png.AsSpan(pos + 8, len);
            switch (tag)
            {
                case "IHDR":
                    w = (int)BE(body); h = (int)BE(body[4..]); depth = body[8]; type = body[9]; interlace = body[12];
                    break;
                case "PLTE": palette = body.ToArray(); break;
                case "tRNS": trns = body.ToArray(); break;
                case "IDAT": idat.Write(body); break;
            }
            pos += 12 + len;
            if (tag == "IEND") break;
        }
        if (w <= 0 || h <= 0) throw new InvalidDataException("PNG has no size.");
        if (depth != 8 || interlace != 0) throw new InvalidDataException("Only 8-bit, non-interlaced PNG files are supported.");
        int bpp = type switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new InvalidDataException("Unknown PNG colour type.") };
        int stride = w * bpp;
        var raw = new byte[h * stride];
        idat.Position = 0;
        using (var z = new ZLibStream(idat, CompressionMode.Decompress))
        {
            var prev = new byte[stride]; var cur = new byte[stride]; var f = new byte[1];
            for (int y = 0; y < h; y++)
            {
                if (z.ReadAtLeast(f, 1, false) < 1) throw new InvalidDataException("PNG image data ends early.");
                if (z.ReadAtLeast(cur, stride, false) < stride) throw new InvalidDataException("PNG image data ends early.");
                Unfilter(f[0], cur, prev, bpp);
                Buffer.BlockCopy(cur, 0, raw, y * stride, stride);
                (prev, cur) = (cur, prev);
            }
        }
        if (type != 3) return new Image8(w, h, bpp, raw);
        if (palette == null) throw new InvalidDataException("PNG palette missing.");
        bool alpha = trns != null;
        var outp = new Image8(w, h, alpha ? 4 : 3);
        for (int i = 0, o = 0; i < raw.Length; i++)
        {
            int k = raw[i];
            outp.Data[o++] = k * 3 + 2 < palette.Length ? palette[k * 3] : (byte)0;
            outp.Data[o++] = k * 3 + 2 < palette.Length ? palette[k * 3 + 1] : (byte)0;
            outp.Data[o++] = k * 3 + 2 < palette.Length ? palette[k * 3 + 2] : (byte)0;
            if (alpha) outp.Data[o++] = k < trns!.Length ? trns[k] : (byte)255;
        }
        return outp;
    }

    private static void Unfilter(byte f, byte[] cur, byte[] prev, int bpp)
    {
        int n = cur.Length;
        switch (f)
        {
            case 0: break;
            case 1: for (int i = bpp; i < n; i++) cur[i] += cur[i - bpp]; break;
            case 2: for (int i = 0; i < n; i++) cur[i] += prev[i]; break;
            case 3:
                for (int i = 0; i < n; i++) cur[i] += (byte)(((i >= bpp ? cur[i - bpp] : 0) + prev[i]) >> 1);
                break;
            case 4:
                for (int i = 0; i < n; i++) cur[i] += Paeth(i >= bpp ? cur[i - bpp] : (byte)0, prev[i], i >= bpp ? prev[i - bpp] : (byte)0);
                break;
            default: throw new InvalidDataException("Unknown PNG row filter.");
        }
    }

    private static byte Paeth(byte a, byte b, byte c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    public static byte[] Encode(Image8 img, CompressionLevel level = CompressionLevel.Optimal)
    {
        int w = img.Width, h = img.Height, bpp = img.Channels, stride = w * bpp;
        byte type = bpp switch { 1 => 0, 2 => 4, 3 => 2, _ => 6 };
        using var ms = new MemoryStream();
        ms.Write(Signature);
        var ihdr = new byte[13];
        WriteBE(ihdr, 0, (uint)w); WriteBE(ihdr, 4, (uint)h);
        ihdr[8] = 8; ihdr[9] = type; ihdr[10] = 0; ihdr[11] = 0; ihdr[12] = 0;
        Chunk(ms, "IHDR", ihdr);
        using (var comp = new MemoryStream())
        {
            using (var z = new ZLibStream(comp, level, leaveOpen: true))
            {
                var prev = new byte[stride];
                var cand = new byte[5][];
                for (int k = 0; k < 5; k++) cand[k] = new byte[stride + 1];
                for (int y = 0; y < h; y++)
                {
                    var row = new ReadOnlySpan<byte>(img.Data, y * stride, stride);
                    int bestK = 0; long bestScore = long.MaxValue;
                    for (int k = 0; k < 5; k++)
                    {
                        var c = cand[k]; c[0] = (byte)k; long score = 0;
                        for (int i = 0; i < stride; i++)
                        {
                            byte a = i >= bpp ? row[i - bpp] : (byte)0, b = prev[i], cc = i >= bpp ? prev[i - bpp] : (byte)0;
                            byte v = k switch
                            {
                                0 => row[i],
                                1 => (byte)(row[i] - a),
                                2 => (byte)(row[i] - b),
                                3 => (byte)(row[i] - ((a + b) >> 1)),
                                _ => (byte)(row[i] - Paeth(a, b, cc)),
                            };
                            c[i + 1] = v;
                            score += v < 128 ? v : 256 - v;
                        }
                        if (score < bestScore) { bestScore = score; bestK = k; }
                    }
                    z.Write(cand[bestK], 0, stride + 1);
                    row.CopyTo(prev);
                }
            }
            Chunk(ms, "IDAT", comp.ToArray());
        }
        Chunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    public static void Write(string path, Image8 img, CompressionLevel level = CompressionLevel.Optimal)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path, Encode(img, level));
    }

    private static void WriteBE(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static void Chunk(Stream s, string tag, byte[] body)
    {
        var len = new byte[4]; WriteBE(len, 0, (uint)body.Length); s.Write(len);
        var t = System.Text.Encoding.ASCII.GetBytes(tag); s.Write(t); s.Write(body);
        var crc = new byte[4]; WriteBE(crc, 0, Crc32(t, body)); s.Write(crc);
    }

    /// <summary>Uncompressed 32-bit TGA (top-left origin), for textures DayZ Tools converts to .paa.</summary>
    public static byte[] EncodeTga(Image8 img)
    {
        var o = new byte[18 + img.Width * img.Height * 4];
        o[2] = 2; o[12] = (byte)img.Width; o[13] = (byte)(img.Width >> 8); o[14] = (byte)img.Height; o[15] = (byte)(img.Height >> 8);
        o[16] = 32; o[17] = 0x28; // 8 alpha bits, top-left origin
        int p = 18;
        for (int i = 0; i < img.Width * img.Height; i++)
        {
            int s = i * img.Channels;
            byte r = img.Data[s], g = img.Channels >= 3 ? img.Data[s + 1] : r, b = img.Channels >= 3 ? img.Data[s + 2] : r;
            byte a = img.Channels == 4 ? img.Data[s + 3] : img.Channels == 2 ? img.Data[s + 1] : (byte)255;
            o[p++] = b; o[p++] = g; o[p++] = r; o[p++] = a;
        }
        return o;
    }
}
