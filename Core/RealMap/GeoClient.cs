using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace DayZAIO.Core.RealMap;

public sealed record Progress(string Step, double Fraction, string Text);

public sealed record PlaceResult(string Name, string Detail, double Lat, double Lon, double[]? Box);

/// <summary>
/// Downloads the real-world data a map is made from, and keeps a copy on disk so the same area never downloads twice:
/// heights from the free AWS Terrain Tiles, roads/buildings/water/forests from OpenStreetMap (Overpass API), and place
/// search from OpenStreetMap's Nominatim. Sends no personal details, only the app's name.
/// </summary>
public sealed class GeoClient : IDisposable
{
    public const string UserAgent = "DayZAIO/2.12 (DayZ map maker desktop app)";
    public const string TerrainUrl = "https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{0}/{1}/{2}.png";
    /// <summary>Public Overpass servers (OpenStreetMap data), tried in this order.</summary>
    public static readonly string[] OverpassUrls =
    {
        "https://overpass-api.de/api/interpreter",
        "https://overpass.private.coffee/api/interpreter",
        "https://maps.mail.ru/osm/tools/overpass/api/interpreter",
    };
    public const string NominatimUrl = "https://nominatim.openstreetmap.org/search";

    private readonly HttpClient _http;
    private readonly string _cache;
    private static readonly SemaphoreSlim SearchGate = new(1, 1);
    private static DateTime _lastSearch = DateTime.MinValue;
    /// <summary>How long to wait before asking a busy server again (shorter in tests).</summary>
    public TimeSpan BusyWait { get; set; } = TimeSpan.FromSeconds(15);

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
        int done = 0, fromCache = 0;
        long bytesDown = 0;
        progress?.Report(new Progress("heights", 0, $"Real ground heights: getting {count} height tiles (zoom {z}) from AWS Terrain Tiles"));
        var jobs = new List<(int X, int Y)>();
        for (int ty = ty0; ty <= ty1; ty++) for (int tx = tx0; tx <= tx1; tx++) jobs.Add((tx, ty));
        using var gate = new SemaphoreSlim(6);
        var tasks = jobs.Select(async j =>
        {
            await gate.WaitAsync(ct);
            try
            {
                int wrapX = ((j.X % (1 << z)) + (1 << z)) % (1 << z);
                var key = Path.Combine("terrain", z.ToString(), wrapX.ToString(), j.Y + ".png");
                bool saved = File.Exists(Path.Combine(_cache, key));
                byte[]? bytes;
                try { bytes = await GetCachedAsync(string.Format(TerrainUrl, z, wrapX, j.Y), key, allowMissing: true, ct); }
                catch (HttpRequestException ex) { throw new HttpRequestException($"Height tile {j.X}, {j.Y} from s3.amazonaws.com (AWS Terrain Tiles) didn't download after 4 tries: {ex.Message}", ex); }
                if (saved) Interlocked.Increment(ref fromCache);
                else if (bytes != null) Interlocked.Add(ref bytesDown, bytes.Length);
                Image8? img = null;
                if (bytes != null) { try { img = Png.Decode(bytes); } catch (InvalidDataException) { img = null; } }
                lock (tiles) tiles[(j.X, j.Y)] = img;
                var d = Interlocked.Increment(ref done);
                int c = Volatile.Read(ref fromCache);
                progress?.Report(new Progress("heights", (double)d / count,
                    $"Real ground heights: {d} of {count} height tiles ({(c > 0 ? $"{c} saved from last time, " : "")}{Interlocked.Read(ref bytesDown) / 1048576.0:F1} MB downloaded from AWS Terrain Tiles, 6 at a time)"));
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
        // 512 MB is the servers' usual limit: asking for more makes a busy server turn the request down
        return "[out:json][timeout:180][maxsize:536870912];(" +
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
            $"node[\"highway\"~\"^(bus_stop|street_lamp)$\"]{bb};" +
            $"node[\"amenity\"~\"^(bench|fuel|waste_basket|recycling)$\"]{bb};" +
            $"node[\"leisure\"=\"playground\"]{bb};" +
            ");out geom qt;";
    }

    /// <summary>Downloads the map's OpenStreetMap data (or reads it from the cache).</summary>
    public async Task<string> LoadOsmAsync(LocalProjection proj, IProgress<Progress>? progress, CancellationToken ct)
    {
        var (s, w, n, e) = proj.Bounds(60);
        var file = OsmCacheFile(OverpassQuery(s, w, n, e));
        if (File.Exists(file) && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddDays(-30))
        {
            progress?.Report(new Progress("osm", 1, "Map data from OpenStreetMap: using the copy saved last time"));
            return await File.ReadAllTextAsync(file, ct);
        }
        var text = await LoadOsmAreaAsync(s, w, n, e, 0, "", progress, 0, 1, ct);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, text, ct);
        progress?.Report(new Progress("osm", 1, $"Map data from OpenStreetMap: {text.Length / 1048576.0:F1} MB"));
        return text;
    }

    private string OsmCacheFile(string query) => Path.Combine(_cache, "osm", Hash(query) + ".json");

    /// <summary>One area from the first server that sends it; split into four parts when it's too much at once.</summary>
    private async Task<string> LoadOsmAreaAsync(double s, double w, double n, double e, int depth, string part,
        IProgress<Progress>? progress, double from, double span, CancellationToken ct)
    {
        var q = OverpassQuery(s, w, n, e);
        var file = OsmCacheFile(q);
        string lead = part.Length > 0 ? part + ": " : "";
        if (depth > 0 && File.Exists(file) && File.GetLastWriteTimeUtc(file) > DateTime.UtcNow.AddDays(-30))
        {
            progress?.Report(new Progress("osm", from + span, lead + "using the copy saved last time"));
            return await File.ReadAllTextAsync(file, ct);
        }
        var problems = new List<string>();
        bool tooBig = false, reached = false;
        for (int u = 0; u < OverpassUrls.Length; u++)
        {
            var host = new Uri(OverpassUrls[u]).Host;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var r = await TryOverpassAsync(OverpassUrls[u], q, attempt, u, lead, progress, from, span, ct);
                if (r.Text != null)
                {
                    if (depth > 0) { Directory.CreateDirectory(Path.GetDirectoryName(file)!); await File.WriteAllTextAsync(file, r.Text, ct); }
                    return r.Text;
                }
                problems.Add($"{host} {r.Problem}");
                tooBig |= r.TooBig;
                reached |= r.Reached;
                if (!r.Retry || r.TooBig) break;
                if (attempt == 0)
                {
                    var wait = r.RetryAfter ?? BusyWait;
                    for (var left = wait; left > TimeSpan.Zero; left -= TimeSpan.FromSeconds(1))
                    {
                        progress?.Report(new Progress("osm", from + span * 0.05, $"{lead}{host} {r.Problem}. Asking it again in {Math.Ceiling(left.TotalSeconds):F0} s…"));
                        await Task.Delay(left < TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1), ct);
                    }
                }
            }
            if (tooBig) break;
        }
        // too much for one request: the same data in four smaller parts, put back together
        if (tooBig && depth < 2 && (n - s) * 111_000 > 1200)
        {
            double ms = (s + n) / 2, mw = (w + e) / 2;
            var boxes = new[] { (ms, w, n, mw), (ms, mw, n, e), (s, w, ms, mw), (s, mw, ms, e) };
            var parts = new List<string>();
            for (int i = 0; i < 4; i++)
            {
                var name = (part.Length > 0 ? part + ", " : "") + $"part {i + 1} of 4";
                progress?.Report(new Progress("osm", from + span * i / 4, $"Too much for OpenStreetMap's server in one go: downloading the map in four parts. {name}…"));
                var (bs, bw, bn, be) = boxes[i];
                parts.Add(await LoadOsmAreaAsync(bs, bw, bn, be, depth + 1, name, progress, from + span * i / 4, span / 4, ct));
            }
            progress?.Report(new Progress("osm", from + span, lead + "putting the four parts together"));
            return MergeOsm(parts);
        }
        var said = string.Join("; ", problems.Distinct());
        var advice = !reached
            ? "Check your internet connection, and that a firewall or antivirus isn't blocking DayZAIO.exe."
            : tooBig ? "The area has too much in it for OpenStreetMap's servers: try a smaller map size, or again later."
            : "OpenStreetMap's servers are busy or having trouble: try again in a few minutes.";
        throw new HttpRequestException($"OpenStreetMap's servers didn't send the map data ({lead}{said}). {advice}");
    }

    private sealed record OverpassTry(string? Text, string Problem, bool Retry, bool TooBig, bool Reached, TimeSpan? RetryAfter = null);

    private async Task<OverpassTry> TryOverpassAsync(string url, string q, int attempt, int server, string lead,
        IProgress<Progress>? progress, double from, double span, CancellationToken ct)
    {
        var host = new Uri(url).Host;
        var sw = Stopwatch.StartNew();
        string ask = $"{lead}asking {host}{(server > 0 ? $" (OpenStreetMap server {server + 1} of {OverpassUrls.Length})" : "")}{(attempt > 0 ? ", second try" : "")} for the roads, buildings, water and forests";
        using var tick = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void Waiting() => progress?.Report(new Progress("osm", from + span * 0.05,
            $"{Cap(ask)}: waiting for it to answer, {Clock(sw.Elapsed)} so far. It gathers everything first, which can take a few minutes for a big map."));
        Waiting();
        var ticker = Task.Run(async () =>
        {
            while (!tick.IsCancellationRequested)
            {
                try { await Task.Delay(1000, tick.Token); } catch (OperationCanceledException) { break; }
                Waiting();
            }
        });
        async Task Stop() { tick.Cancel(); await ticker; }
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("data", q) }) };
            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            int code = (int)resp.StatusCode;
            if (!resp.IsSuccessStatusCode)
            {
                var body = await ReadUpTo(resp, 64 * 1024, ct);
                await Stop();
                var says = ServerSays(body);
                var after = resp.Headers.RetryAfter?.Delta is TimeSpan ra && ra > TimeSpan.Zero ? (TimeSpan?)(ra > TimeSpan.FromSeconds(60) ? TimeSpan.FromSeconds(60) : ra) : null;
                var kind = Classify(body);
                if (kind == "big") return new(null, $"said it's too much at once (error {code}{says})", true, true, true);
                return code switch
                {
                    429 => new(null, $"is busy: too many requests right now (error 429{says})", true, false, true, after),
                    502 or 503 => new(null, $"is busy or down for a moment (error {code}{says})", true, false, true, after),
                    504 => new(null, $"ran out of time (error 504{says})", true, true, true, after),
                    400 => new(null, $"didn't accept the request (error 400{says})", false, false, true),
                    403 => new(null, $"refused the request (error 403{says})", false, false, true),
                    _ => new(null, $"answered with error {code}{says}", true, false, true, after),
                };
            }
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            var buf = new byte[1 << 16]; int r; long total = 0; bool first = true;
            var dl = Stopwatch.StartNew();
            long lastSay = -1000;
            while ((r = await stream.ReadAsync(buf, ct)) > 0)
            {
                if (first) { first = false; await Stop(); dl.Restart(); }
                ms.Write(buf, 0, r); total += r;
                if (dl.ElapsedMilliseconds - lastSay >= 250)
                {
                    lastSay = dl.ElapsedMilliseconds;
                    double mb = total / 1048576.0, rate = mb / Math.Max(0.25, dl.Elapsed.TotalSeconds);
                    // the size isn't known ahead, so the bar creeps on towards the end of this step
                    progress?.Report(new Progress("osm", from + span * (0.1 + 0.85 * (1 - Math.Exp(-mb / 40))),
                        Cap($"{lead}downloading the map data from {host}: {mb:F1} MB so far, {rate:F1} MB/s ({Clock(sw.Elapsed)})")));
                }
            }
            await Stop();
            var text = System.Text.Encoding.UTF8.GetString(ms.ToArray());
            if (!text.TrimStart().StartsWith("{"))
            {
                var says = ServerSays(text);
                return Classify(text) switch
                {
                    "big" => new(null, $"said it's too much at once{says}", true, true, true),
                    "busy" => new(null, $"is busy{says}", true, false, true),
                    _ => new(null, $"sent back a web page instead of map data{(says.Length > 0 ? says : $" ({total} bytes)")}", true, false, true),
                };
            }
            var remark = Remark(text);
            if (remark != null && remark.Contains("runtime error", StringComparison.OrdinalIgnoreCase))
            {
                bool big = Classify(remark) == "big";
                return new(null, big ? $"ran out of time or memory for this area: \"{Short(remark)}\"" : $"had a problem: \"{Short(remark)}\"", true, big, true);
            }
            return new(text, "", false, false, true);
        }
        catch (HttpRequestException ex)
        {
            await Stop();
            return new(null, $"couldn't be reached ({ex.Message})", true, false, false);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            await Stop();
            return new(null, $"didn't answer within {_http.Timeout.TotalMinutes:F0} minutes", true, true, true);
        }
        finally { tick.Cancel(); }
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
    public static string Clock(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    private static string Short(string s) => s.Length > 220 ? s[..220] + "…" : s;

    private static async Task<string> ReadUpTo(HttpResponseMessage resp, int max, CancellationToken ct)
    {
        try
        {
            await using var stream = await resp.Content.ReadAsStreamAsync(ct);
            var buf = new byte[max]; int total = 0, r;
            while (total < max && (r = await stream.ReadAsync(buf.AsMemory(total, max - total), ct)) > 0) total += r;
            return System.Text.Encoding.UTF8.GetString(buf, 0, total);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException) { return ""; }
    }

    /// <summary>"big" when the server ran out of time or memory for the area, "busy" when it had no room for us, else "".</summary>
    public static string Classify(string text)
    {
        var t = text.ToLowerInvariant();
        if (t.Contains("rate_limited") || t.Contains("request_read_and_idx::timeout") || t.Contains("too busy") || t.Contains("server is busy")) return "busy";
        if (t.Contains("query timed out") || t.Contains("out of memory") || t.Contains("run out of memory")) return "big";
        return "";
    }

    /// <summary>What an Overpass error page says, in one short line (": \"…\"", or "" when it says nothing useful).</summary>
    public static string ServerSays(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "";
        var t = System.Text.RegularExpressions.Regex.Replace(body, @"<(script|style)[^>]*>.*?</\1>", " ", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        string? title = null;
        var tm = System.Text.RegularExpressions.Regex.Match(t, @"<title[^>]*>(.*?)</title>", System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (tm.Success) title = WebUtility.HtmlDecode(tm.Groups[1].Value).Trim();
        t = System.Text.RegularExpressions.Regex.Replace(t, "<[^>]+>", " ");
        t = System.Text.RegularExpressions.Regex.Replace(WebUtility.HtmlDecode(t), @"\s+", " ").Trim();
        // Overpass pages: "<strong>Error</strong>: runtime error: …"
        var em = System.Text.RegularExpressions.Regex.Match(t, @"\bError\s*:\s*");
        string pick = em.Success ? "Error: " + t[(em.Index + em.Length)..] : !string.IsNullOrEmpty(title) && !title.Contains("OSM3S", StringComparison.OrdinalIgnoreCase) ? title : t;
        pick = pick.Trim();
        return pick.Length == 0 ? "" : $": \"{Short(pick)}\"";
    }

    private static string? Remark(string json)
    {
        // the remark comes after the elements, so look at the end only
        int at = json.LastIndexOf("\"remark\"", StringComparison.Ordinal);
        if (at < 0) return null;
        var m = System.Text.RegularExpressions.Regex.Match(json[at..], "\"remark\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
        if (!m.Success) return null;
        try { return JsonSerializer.Deserialize<string>("\"" + m.Groups[1].Value + "\""); } catch (JsonException) { return m.Groups[1].Value; }
    }

    /// <summary>Puts parts of the map's OpenStreetMap data back together, each road, building or area once.</summary>
    public static string MergeOsm(IEnumerable<string> parts)
    {
        var seen = new HashSet<(string, long)>();
        using var ms = new MemoryStream();
        using (var wr = new Utf8JsonWriter(ms))
        {
            wr.WriteStartObject();
            wr.WriteStartArray("elements");
            foreach (var p in parts)
            {
                using var doc = JsonDocument.Parse(p);
                if (!doc.RootElement.TryGetProperty("elements", out var els) || els.ValueKind != JsonValueKind.Array) continue;
                foreach (var el in els.EnumerateArray())
                {
                    var type = el.TryGetProperty("type", out var tp) ? tp.GetString() ?? "" : "";
                    long id = el.TryGetProperty("id", out var ip) && ip.TryGetInt64(out var v) ? v : 0;
                    if (seen.Add((type, id))) el.WriteTo(wr);
                }
            }
            wr.WriteEndArray();
            wr.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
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
