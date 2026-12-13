using System.Net;
using System.Text;
using System.Text.Json;
using DayZAIO.Core.RealMap;

namespace DayZAIO.Core.Tests;

/// <summary>Downloading the OpenStreetMap data from Overpass servers that are busy, broken or overwhelmed (no network used).</summary>
public class OverpassTests
{
    private sealed class Fake(Func<string, string, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<(string Host, string Query)> Asked = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var form = await req.Content!.ReadAsStringAsync(ct);
            var q = WebUtility.UrlDecode(form.StartsWith("data=") ? form[5..] : form);
            lock (Asked) Asked.Add((req.RequestUri!.Host, q));
            return answer(req.RequestUri.Host, q);
        }
    }

    private sealed class Log : IProgress<Progress>
    {
        public readonly List<Progress> All = new();
        public void Report(Progress p) { lock (All) All.Add(p); }
    }

    private static HttpResponseMessage Text(HttpStatusCode code, string body, string type = "text/html") =>
        new(code) { Content = new StringContent(body, Encoding.UTF8, type) };

    private static string Json(params (string Type, long Id)[] els) =>
        "{\"version\":0.6,\"elements\":[" + string.Join(",", els.Select(e => $"{{\"type\":\"{e.Type}\",\"id\":{e.Id},\"tags\":{{\"highway\":\"track\"}}}}")) + "]}";

    private const string RateLimited = "<?xml version=\"1.0\"?><html><head><title>OSM3S Response</title></head><body>" +
        "<p>The data included in this document is from www.openstreetmap.org.</p>" +
        "<p><strong style=\"color:#FF0000\">Error</strong>: runtime error: open64: 0 Success /osm3s_osm_base Dispatcher_Client::request_read_and_idx::rate_limited. Please check /api/status for the quota of your IP address. </p></body></html>";

    private static readonly LocalProjection Proj = new(44.5393, 18.6749, 5120);

    [Fact]
    public async Task UsesTheNextServerWhenOneSendsAWebPageAndSaysWhatEachSaid()
    {
        using var t = new TempDir();
        var fake = new Fake((host, q) => host == "overpass-api.de"
            ? Text(HttpStatusCode.OK, "<html><head><title>Service maintenance</title></head><body>Back soon</body></html>")
            : Text(HttpStatusCode.OK, Json(("way", 1), ("way", 2)), "application/json"));
        using var gc = new GeoClient(t.Path, fake) { BusyWait = TimeSpan.FromMilliseconds(10) };
        var log = new Log();
        var json = await gc.LoadOsmAsync(Proj, log, default);
        Assert.Equal(2, JsonDocument.Parse(json).RootElement.GetProperty("elements").GetArrayLength());
        Assert.Equal(new[] { "overpass-api.de", "overpass-api.de", "overpass.private.coffee" }, fake.Asked.Select(a => a.Host));
        Assert.Contains(log.All, p => p.Text.Contains("overpass-api.de sent back a web page instead of map data: \"Service maintenance\""));
        Assert.Contains(log.All, p => p.Text.Contains("Asking it again in"));
        Assert.All(log.All, p => Assert.Equal("osm", p.Step));
        // saved: the second time nothing is asked
        await gc.LoadOsmAsync(Proj, log, default);
        Assert.Equal(3, fake.Asked.Count);
        Assert.Contains("copy saved last time", log.All[^1].Text);
    }

    [Fact]
    public async Task ShowsWhatTheServersSaidWhenAllAreBusy()
    {
        using var t = new TempDir();
        var fake = new Fake((host, q) => Text((HttpStatusCode)429, RateLimited));
        using var gc = new GeoClient(t.Path, fake) { BusyWait = TimeSpan.FromMilliseconds(10) };
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => gc.LoadOsmAsync(Proj, null, default));
        Assert.Equal(6, fake.Asked.Count); // every server twice, the area never split for a busy server
        Assert.Contains("overpass-api.de is busy: too many requests right now (error 429: \"Error: runtime error:", e.Message);
        Assert.Contains("rate_limited", e.Message);
        Assert.Contains("maps.mail.ru", e.Message);
        Assert.Contains("try again in a few minutes", e.Message);
        Assert.DoesNotContain("<", e.Message);
    }

    [Fact]
    public async Task SplitsTheMapIntoFourPartsWhenItIsTooMuchAtOnce()
    {
        using var t = new TempDir();
        var whole = GeoClient.OverpassQuery(Proj.Bounds(60).S, Proj.Bounds(60).W, Proj.Bounds(60).N, Proj.Bounds(60).E);
        int part = 0;
        var fake = new Fake((host, q) =>
        {
            if (q == whole) return Text(HttpStatusCode.OK, "{\"elements\":[],\"remark\":\"runtime error: Query timed out in \\\"query\\\" at line 1 after 181 seconds.\"}", "application/json");
            int i = Interlocked.Increment(ref part);
            // way 7 crosses every part: it must come out once
            return Text(HttpStatusCode.OK, Json(("way", 7), ("way", 100 + i), ("node", 100 + i)), "application/json");
        });
        using var gc = new GeoClient(t.Path, fake) { BusyWait = TimeSpan.FromMilliseconds(10) };
        var log = new Log();
        var json = await gc.LoadOsmAsync(Proj, log, default);
        var els = JsonDocument.Parse(json).RootElement.GetProperty("elements").EnumerateArray().Select(x => x.GetProperty("type").GetString() + x.GetProperty("id").GetInt64()).ToList();
        Assert.Equal(1, els.Count(x => x == "way7"));
        Assert.Equal(9, els.Count);
        Assert.Equal(5, fake.Asked.Count); // the whole map once (too big: no second try), then four parts
        Assert.Contains(log.All, p => p.Text.Contains("downloading the map in four parts"));
        Assert.Contains(log.All, p => p.Text.StartsWith("Part 4 of 4: asking overpass-api.de"));
        var fr = log.All.Select(p => p.Fraction).ToList();
        Assert.All(fr, f => Assert.InRange(f, 0, 1));
    }

    [Fact]
    public async Task SaysTheConnectionFailedWhenNoServerCanBeReached()
    {
        using var t = new TempDir();
        var fake = new Fake((host, q) => throw new HttpRequestException("No such host is known."));
        using var gc = new GeoClient(t.Path, fake) { BusyWait = TimeSpan.FromMilliseconds(10) };
        var e = await Assert.ThrowsAsync<HttpRequestException>(() => gc.LoadOsmAsync(Proj, null, default));
        Assert.Contains("overpass-api.de couldn't be reached (No such host is known.)", e.Message);
        Assert.Contains("firewall or antivirus", e.Message);
    }

    [Fact]
    public void ReadsOverpassErrorPages()
    {
        Assert.StartsWith(": \"Error: runtime error: open64", GeoClient.ServerSays(RateLimited));
        Assert.Equal("busy", GeoClient.Classify(RateLimited));
        Assert.Equal("big", GeoClient.Classify("runtime error: Query run out of memory using about 512 MB of RAM."));
        Assert.Equal("", GeoClient.ServerSays("  "));
        Assert.Equal("1:05", GeoClient.Clock(TimeSpan.FromSeconds(65)));
        Assert.Equal("1:00:03", GeoClient.Clock(TimeSpan.FromSeconds(3603)));
    }
}
