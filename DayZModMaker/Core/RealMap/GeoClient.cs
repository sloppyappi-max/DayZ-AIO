using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace DayZModMaker.Core.RealMap;

public sealed record Progress(string Step, double Fraction, string Text);

public sealed record PlaceResult(string Name, string Detail, double Lat, double Lon, double[]? Box);

/// <summary>
/// Downloads the real-world data a map is made from, and keeps a copy on disk so the same area never downloads twice:
/// heights from the free AWS Terrain Tiles, roads/buildings/water/forests from OpenStreetMap (Overpass API), and place
/// search from OpenStreetMap's Nominatim. Sends no personal details, only the app's name.
/// </summary>
public sealed class GeoClient : IDisposable
{
    public const string UserAgent = "DayZModMaker/2.5 (DayZ map maker desktop app)";
    public const string TerrainUrl = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{0}/{1}/{2}.png";
    public static readonly string[] OverpassUrls = { "https://overpass-api.de/api/interpreter", "https://overpass.kumi.systems/api/interpreter" };
    public const string NominatimUrl = "https://nominatim.openstreetmap.org/search";

    private readonly HttpClient _http;
    private readonly string _cache;
    private static readonly SemaphoreSlim SearchGate = new(1, 1);
    private static DateTime _lastSearch = DateTime.MinValue;

    public GeoClient(string cacheDir, HttpMessageHandler? handler = null)
    {
        _cache = cacheDir;
        _http = handler == null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromMinutes(6);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
        _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));
    }

    public void Dispose() => _http.Dispose();

    // ---------------------------------------------------------------- place search
    public async Task<List<PlaceResult>> SearchAsync(string query, CancellationToken ct = default)
    {
        query = (query ?? "").Trim();
        if (query.Length == 0) return new();
        // Nominatim asks for at most one request a second
        await SearchGate.WaitAsync(ct);
        try
        {
            var wait = _lastSearch.AddSeconds(1.1) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            var url = $"{NominatimUrl}?format=jsonv2&limit=8&q={Uri.EscapeDataString(query)}";
            using var resp = await _http.GetAsync(url, ct);
            _lastSearch = DateTime.UtcNow;
            if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"Place search failed ({(int)resp.StatusCode}). Try again in a moment.");
            return ParseSearch(await resp.Content.ReadAsStringAsync(ct));
        }
        finally { SearchGate.Release(); }
    }

    public static List<PlaceResult> ParseSearch(string json)
    {
        var list = new List<PlaceResult>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            if (!double.TryParse(e.TryGetProperty("lat", out var la) ? la.GetString() : null, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lat)) continue;
            if (!double.TryParse(e.TryGetProperty("lon", out var lo) ? lo.GetString() : null, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var lon)) continue;
            var full = e.TryGetProperty("display_name", out var dn) ? dn.GetString() ?? "" : "";
            var name = e.TryGetProperty("name", out var n) && !string.IsNullOrWhiteSpace(n.GetString()) ? n.GetString()! : full.Split(',')[0];
            var kind = e.TryGetProperty("type", out var t) ? t.GetString() ?? "" : "";
            double[]? box = null;
            if (e.TryGetProperty("boundingbox", out var bb) && bb.ValueKind == JsonValueKind.Array && bb.GetArrayLength() == 4)
            {
                var v = bb.EnumerateArray().Select(x => double.TryParse(x.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : double.NaN).ToArray();
                if (v.All(double.IsFinite)) box = v; // south, north, west, east
            }
            list.Add(new PlaceResult(name, (kind.Length > 0 ? kind.Replace('_', ' ') + " · " : "") + full, lat, lon, box));
        }
        return list;
    }

    // ---------------------------------------------------------------- heights
    /// <summary>The zoom level whose pixels are about as fine as the height grid (max 15, where the tiles stop).</summary>
    public static int ZoomFor(double lat, double cell)
    {
        for (int z = 10; z <= 15; z++) if (WebMercator.MetresPerPixel(lat, z) <= cell * 1.2) return z;
        return 15;
    }

    /// <summary>Downloads (or reads from the cache) every terrain tile the map needs, and returns a height sampler.</summary>
    public async Task<HeightSource> LoadHeightsAsync(LocalProjection proj, double cell, IProgress<Progress>? progress, CancellationToken ct)
    {
        int z = ZoomFor(proj.Lat, cell);
        var (s, w, n, e) = proj.Bounds(cell * 4 + 50);
        var (x0, y0) = WebMercator.Tile(n, w, z);
        var (x1, y1) = WebMercator.Tile(s, e, z);
        int tx0 = (int)Math.Floor(x0), ty0 = (int)Math.Floor(y0), tx1 = (int)Math.Floor(x1), ty1 = (int)Math.Floor(y1);
        int count = (tx1 - tx0 + 1) * (ty1 - ty0 + 1);
        if (count > 900) throw new InvalidOperationException("That area needs too many height tiles. Pick a smaller map size.");
        var tiles = new Dictionary<(int, int), Image8?>();
        int done = 0;
        var jobs = new List<(int X, int Y)>();
        for (int ty = ty0; ty <= ty1; ty++) for (int tx = tx0; tx <= tx1; tx++) jobs.Add((tx, ty));
        using var gate = new SemaphoreSlim(6);
        var tasks = jobs.Select(async j =>
        {
            await gate.WaitAsync(ct);
            try
            {
                int wrapX = ((j.X % (1 << z)) + (1 << z)) % (1 << z);
                var bytes = await GetCachedAsync(string.Format(TerrainUrl, z, wrapX, j.Y), Path.Combine("terrain", z.ToString(), wrapX.ToString(), j.Y + ".png"), allowMissing: true, ct);
                Image8? img = null;
                if (bytes != null) { try { img = Png.Decode(bytes); } catch (InvalidDataException) { img = null; } }
                lock (tiles) tiles[(j.X, j.Y)] = img;
                var d = Interlocked.Increment(ref done);
                progress?.Report(new Progress("heights", (double)d / count, $"Height tiles {d} of {count}"));
            }
            finally { gate.Release(); }
        });
        await Task.WhenAll(tasks);
        return new HeightSource(z, tiles);
    }

    // ---------------------------------------------------------------- OpenStreetMap
    public static string OverpassQuery(double s, double w, double n, double e)
    {
        var bb = FormattableString.Invariant($"({s:F6},{w:F6},{n:F6},{e:F6})");
        return "[out:json][timeout:240][maxsize:1073741824];(" +
            $"way[\"highway\"]{bb};" +
            $"way[\"railway\"~\"^(rail|light_rail|narrow_gauge|tram|disused|abandoned|preserved)$\"]{bb};" +
            $"way[\"waterway\"]{bb};" +
            $"way[\"natural\"]{bb};relation[\"natural\"]{bb};" +
            $"way[\"landuse\"]{bb};relation[\"landuse\"]{bb};" +
            $"way[\"leisure\"]{bb};relation[\"leisure\"]{bb};" +
            $"way[\"building\"]{bb};relation[\"building\"]{bb};" +
            $"way[\"barrier\"~\"^(wall|fence|hedge|retaining_wall|city_wall|guard_rail)$\"]{bb};" +
            $"way[\"power\"~\"^(line|minor_line)$\"]{bb};" +
            $"way[\"man_made\"~\"^(pier|breakwater|groyne|embankment|dyke)$\"]{bb};" +
            $"way[\"amenity\"~\"^(parking|school|hospital|place_of_worship|fuel|police|fire_station|grave_yard|marketplace)$\"]{bb};" +
            $"way[\"aeroway\"~\"^(runway|taxiway|apron|helipad)$\"]{bb};" +
            $"way[\"place\"]{bb};" +
            $"node[\"place\"~\"^(city|town|village|hamlet|suburb|quarter|neighbourhood|locality|isolated_dwelling|farm)$\"]{bb};" +
            $"node[\"natural\"~\"^(tree|peak|rock|stone)$\"]{bb};" +
            $"node[\"power\"~\"^(tower|pole)$\"]{bb};" +
            $"node[\"man_made\"~\"^(tower|water_tower|lighthouse|chimney|mast)$\"]{bb};" +
            ");out geom qt;";
    }

    /// <summary>Downloads the map's OpenStreetMap data (or reads it from the cache).</summary>
    public async Task<string> LoadOsmAsync(LocalProjection proj, IProgress<Progress>? progress, CancellationToken ct)
    {
        var (s, w, n, e) = proj.Bounds(60);
        var q = OverpassQuery(s, w, n, e);
        var key = Path.Combine("osm", Hash(q) + ".json");
        var file = Path.Combine(_cache, key);
        if (File.Exists(file) && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddDays(-30))
        {
            progress?.Report(new Progress("osm", 1, "Map data (saved copy)"));
            return await File.ReadAllTextAsync(file, ct);
        }
        Exception? last = null;
        foreach (var url in OverpassUrls)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    progress?.Report(new Progress("osm", 0.05, "Asking OpenStreetMap for roads, buildings, water and forests…"));
                    using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", q) }) };
                    using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
                    if (resp.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.GatewayTimeout or HttpStatusCode.ServiceUnavailable)
                    {
                        last = new HttpRequestException($"OpenStreetMap's server is busy ({(int)resp.StatusCode}).");
                        await Task.Delay(TimeSpan.FromSeconds(8 * (attempt + 1)), ct);
                        continue;
                    }
                    if (!resp.IsSuccessStatusCode) { last = new HttpRequestException($"OpenStreetMap data download failed ({(int)resp.StatusCode})."); break; }
                    await using var body = await resp.Content.ReadAsStreamAsync(ct);
                    using var ms = new MemoryStream();
                    var buf = new byte[1 << 16]; int r; long total = 0;
                    while ((r = await body.ReadAsync(buf, ct)) > 0)
                    {
                        ms.Write(buf, 0, r); total += r;
                        progress?.Report(new Progress("osm", 0.5, $"Downloading map data… {total / 1048576.0:F1} MB"));
                    }
                    var text = System.Text.Encoding.UTF8.GetString(ms.ToArray());
                    if (!text.TrimStart().StartsWith("{")) { last = new HttpRequestException("OpenStreetMap sent back an error instead of map data."); break; }
                    if (text.Contains("\"remark\"") && text.Contains("runtime error")) { last = new HttpRequestException("OpenStreetMap's server ran out of time for this area. Try a smaller map or again later."); break; }
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    await File.WriteAllTextAsync(file, text, ct);
                    progress?.Report(new Progress("osm", 1, $"Map data {total / 1048576.0:F1} MB"));
                    return text;
                }
                catch (HttpRequestException ex) { last = ex; }
                catch (TaskCanceledException ex) when (!ct.IsCancellationRequested) { last = new HttpRequestException("OpenStreetMap took too long to answer.", ex); }
            }
        }
        throw new HttpRequestException((last?.Message ?? "OpenStreetMap data download failed.") + " Check your internet connection and try again.", last);
    }

    // ---------------------------------------------------------------- cache
    public async Task<byte[]?> GetCachedAsync(string url, string key, bool allowMissing, CancellationToken ct)
    {
        var file = Path.Combine(_cache, key);
        if (File.Exists(file)) return await File.ReadAllBytesAsync(file, ct);
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var resp = await _http.GetAsync(url, ct);
                if (resp.StatusCode == HttpStatusCode.NotFound && allowMissing) return null;
                resp.EnsureSuccessStatusCode();
                var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                var tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
                await File.WriteAllBytesAsync(tmp, bytes, ct);
                File.Move(tmp, file, overwrite: true);
                return bytes;
            }
            catch (HttpRequestException) when (attempt < 3) { await Task.Delay(1000 * (attempt + 1), ct); }
            catch (TaskCanceledException) when (attempt < 3 && !ct.IsCancellationRequested) { await Task.Delay(1000 * (attempt + 1), ct); }
        }
    }

    public static string Hash(string s)
    {
        var h = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s));
        return Convert.ToHexString(h, 0, 12).ToLowerInvariant();
    }
}

/// <summary>Real ground heights (and sea depths) from terrain tiles, read at any place.</summary>
public sealed class HeightSource
{
    private readonly int _z;
    private readonly Dictionary<(int, int), Image8?> _tiles;
    public int Zoom => _z;
    public int MissingTiles => _tiles.Values.Count(t => t == null);

    public HeightSource(int zoom, Dictionary<(int, int), Image8?> tiles) { _z = zoom; _tiles = tiles; }

    private double Px(int gx, int gy)
    {
        int tx = (int)Math.Floor(gx / 256.0), ty = (int)Math.Floor(gy / 256.0);
        if (!_tiles.TryGetValue((tx, ty), out var t) || t == null) return 0;
        int x = gx - tx * 256, y = gy - ty * 256, i = (y * 256 + x) * t.Channels;
        return t.Data[i] * 256.0 + t.Data[i + 1] + t.Data[i + 2] / 256.0 - 32768.0;
    }

    /// <summary>Height in metres above sea level (negative = under the sea).</summary>
    public double At(double lat, double lon)
    {
        var (fx, fy) = WebMercator.Tile(lat, lon, _z);
        double px = fx * 256 - 0.5, py = fy * 256 - 0.5;
        int x = (int)Math.Floor(px), y = (int)Math.Floor(py);
        double ax = px - x, ay = py - y;
        return Px(x, y) * (1 - ax) * (1 - ay) + Px(x + 1, y) * ax * (1 - ay) + Px(x, y + 1) * (1 - ax) * ay + Px(x + 1, y + 1) * ax * ay;
    }
}
