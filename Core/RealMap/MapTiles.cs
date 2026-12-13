using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace DayZAIO.Core.RealMap;

/// <summary>
/// The satellite pictures and heights the Real-world map page's globe shows in the Windows app. The page asks the app
/// for them (https://tiles.dayzaio/satellite/{z}/{row}/{column}.jpg and https://tiles.dayzaio/terrain/{z}/{x}/{y}.png),
/// and this downloads them from EOX (Sentinel-2 cloudless 2024) and the AWS Terrain Tiles and keeps a copy in the map
/// downloads folder: the heights for good, where the map maker reads them too (so a place looked at in 3D is quicker
/// to make), the pictures for 90 days. Only these two kinds of tile, at the zoom levels they exist at, are downloaded:
/// any other address is refused. Sends no personal details, only the app's name.
/// </summary>
public sealed class MapTiles : IDisposable
{
    public const string Host = "tiles.dayzaio";
    public const string SatelliteUrl = "https://tiles.maps.eox.at/wmts/1.0.0/s2cloudless-2024_3857/default/g/{0}/{1}/{2}.jpg"; // zoom, row, column
    public const int SatelliteMaxZoom = 14, TerrainMaxZoom = 15;
    public static readonly TimeSpan KeepPictures = TimeSpan.FromDays(90);
    private const int Parallel = 8, MaxBytes = 4 << 20;

    /// <summary>An answer for the page: the HTTP status, its reason, the content type and the picture (null when there's none).</summary>
    public sealed record Answer(int Status, string Reason, string ContentType, byte[]? Body);

    private static readonly Regex Address = new(@"^https://tiles\.dayzaio/(satellite|terrain)/([0-9]{1,2})/([0-9]{1,6})/([0-9]{1,6})\.(jpg|png)$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private readonly HttpClient _http;
    private readonly string _cache;
    private readonly Dictionary<string, Task<Answer>> _running = new();
    // downloads: a few at a time, the newest first (the ones of a place the page has moved away from wait)
    private readonly object _gate = new();
    private readonly Stack<TaskCompletionSource> _waiting = new();
    private int _active;

    public MapTiles(string cacheDir, HttpMessageHandler? handler = null)
    {
        _cache = cacheDir;
        _http = handler == null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(30);
        _http.MaxResponseContentBufferSize = MaxBytes;
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(GeoClient.UserAgent);
    }

    public void Dispose() => _http.Dispose();

    /// <summary>What an address asks for (x the column, y the row), or null when it isn't a tile this gives.</summary>
    public static (string Kind, int Z, int X, int Y)? Parse(string? uri)
    {
        var m = uri == null ? null : Address.Match(uri);
        if (m == null || !m.Success) return null;
        var kind = m.Groups[1].Value.ToLowerInvariant();
        if (kind == "satellite" != m.Groups[5].Value.Equals("jpg", StringComparison.OrdinalIgnoreCase)) return null;
        int z = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        int a = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture), b = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
        var (x, y) = kind == "satellite" ? (b, a) : (a, b);
        if (z > (kind == "satellite" ? SatelliteMaxZoom : TerrainMaxZoom) || x >= 1 << z || y >= 1 << z) return null;
        return (kind, z, x, y);
    }

    /// <summary>The tile at uri: from the copy on disk, else downloaded (and kept). Never throws for a network problem.</summary>
    public Task<Answer> GetAsync(string? uri)
    {
        var t = Parse(uri);
        if (t == null) return Task.FromResult(new Answer(404, "Not Found", "text/plain", null));
        var (kind, z, x, y) = t.Value;
        var inv = CultureInfo.InvariantCulture;
        var key = Path.Combine(kind, z.ToString(inv), x.ToString(inv), y.ToString(inv) + (kind == "satellite" ? ".jpg" : ".png"));
        lock (_running)
        {
            // asked again while it downloads (the page let go of it and wants it back): the same download
            if (_running.TryGetValue(key, out var job) && !job.IsCompleted) return job;
            var mine = Task.Run(() => FetchAsync(kind, z, x, y, key));
            _running[key] = mine;
            mine.ContinueWith(_ =>
            {
                lock (_running) if (_running.TryGetValue(key, out var now) && now == mine) _running.Remove(key);
            }, TaskScheduler.Default);
            return mine;
        }
    }

    private async Task<Answer> FetchAsync(string kind, int z, int x, int y, string key)
    {
        var sat = kind == "satellite";
        var file = Path.Combine(_cache, key);
        byte[]? old = null;
        try
        {
            if (File.Exists(file))
            {
                old = await File.ReadAllBytesAsync(file);
                if (!LooksLike(old, sat)) old = null;
                else if (!sat || File.GetLastWriteTimeUtc(file) > DateTime.UtcNow - KeepPictures) return Ok(old, sat);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { old = null; }

        var inv = CultureInfo.InvariantCulture;
        var url = sat ? string.Format(inv, SatelliteUrl, z, y, x) : string.Format(inv, GeoClient.TerrainUrl, z, x, y);
        await EnterAsync();
        try
        {
            using var resp = await _http.GetAsync(url);
            if (resp.StatusCode == HttpStatusCode.NotFound) return old != null ? Ok(old, sat) : new Answer(404, "Not Found", "text/plain", null);
            if (!resp.IsSuccessStatusCode) return old != null ? Ok(old, sat) : new Answer(502, "Bad Gateway", "text/plain", null);
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            if (!LooksLike(bytes, sat)) return old != null ? Ok(old, sat) : new Answer(502, "Bad Gateway", "text/plain", null);
            Keep(file, bytes);
            return Ok(bytes, sat);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException)
        {
            // offline, or the service is slow: the old copy if there is one
            return old != null ? Ok(old, sat) : new Answer(504, "Gateway Timeout", "text/plain", null);
        }
        finally { Leave(); }
    }

    private static Answer Ok(byte[] body, bool sat) => new(200, "OK", sat ? "image/jpeg" : "image/png", body);

    /// <summary>Whether bytes start like a JPEG (the pictures) or a PNG (the heights), not an error page.</summary>
    public static bool LooksLike(byte[] b, bool jpeg) => jpeg
        ? b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF
        : b.Length > 8 && b[0] == 0x89 && b[1] == (byte)'P' && b[2] == (byte)'N' && b[3] == (byte)'G';

    private static void Keep(string file, byte[] bytes)
    {
        var tmp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(tmp, bytes);
            File.Move(tmp, file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a full disk or a file in use: shown anyway, just not kept
            try { File.Delete(tmp); } catch (Exception f) when (f is IOException or UnauthorizedAccessException) { }
        }
    }

    private Task EnterAsync()
    {
        lock (_gate)
        {
            if (_active < Parallel) { _active++; return Task.CompletedTask; }
            var wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting.Push(wait);
            return wait.Task;
        }
    }

    private void Leave()
    {
        TaskCompletionSource? next = null;
        lock (_gate)
        {
            if (_waiting.Count > 0) next = _waiting.Pop(); // its turn: the place stays taken
            else _active--;
        }
        next?.SetResult();
    }
}
