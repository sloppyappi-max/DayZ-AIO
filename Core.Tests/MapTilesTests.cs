using System.Net;
using DayZAIO.Core.RealMap;

namespace DayZAIO.Core.Tests;

/// <summary>The satellite pictures and heights the globe gets through the Windows app, on a made-up network.</summary>
public class MapTilesTests
{
    private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4 };
    private static readonly byte[] Png = { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 9, 9 };

    private sealed class FakeNet : HttpMessageHandler
    {
        public readonly List<string> Asked = new();
        public readonly List<string> Agents = new();
        public Func<string, Task<HttpResponseMessage>> Answer = (url) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(url.EndsWith(".jpg") ? Jpeg : Png) });

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            lock (Asked) { Asked.Add(r.RequestUri!.ToString()); Agents.Add(r.Headers.UserAgent.ToString()); }
            return Answer(r.RequestUri!.ToString());
        }
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dzaio-tiles-" + Guid.NewGuid().ToString("N"));
        public TempDir() => Directory.CreateDirectory(Path);
        public void Dispose() { try { Directory.Delete(Path, true); } catch (IOException) { } }
    }

    [Theory]
    [InlineData("https://tiles.dayzaio/satellite/12/1400/2200.jpg", "satellite", 12, 2200, 1400)]
    [InlineData("https://tiles.dayzaio/terrain/15/17000/11000.png", "terrain", 15, 17000, 11000)]
    [InlineData("https://tiles.dayzaio/terrain/0/0/0.png", "terrain", 0, 0, 0)]
    public void ReadsTheTilesAddress(string uri, string kind, int z, int x, int y)
    {
        Assert.Equal((kind, z, x, y), MapTiles.Parse(uri));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://tiles.dayzaio/satellite/12/1400/2200.png")]      // pictures are JPEGs
    [InlineData("https://tiles.dayzaio/terrain/12/1400/2200.jpg")]        // heights are PNGs
    [InlineData("https://tiles.dayzaio/satellite/15/1/1.jpg")]            // deeper than the pictures go
    [InlineData("https://tiles.dayzaio/terrain/16/1/1.png")]              // deeper than the heights go
    [InlineData("https://tiles.dayzaio/terrain/3/8/0.png")]               // only 8 columns at zoom 3
    [InlineData("https://tiles.dayzaio/satellite/3/8/0.jpg")]             // only 8 rows at zoom 3
    [InlineData("https://tiles.dayzaio/terrain/12/1400/2200.png?x=1")]
    [InlineData("https://tiles.dayzaio/terrain/12/../../2200.png")]
    [InlineData("https://tiles.dayzaio/terrain/12/١٤/2200.png")]           // digits that aren't 0-9
    [InlineData("https://tiles.dayzaio.evil.com/terrain/1/0/0.png")]
    [InlineData("http://tiles.dayzaio/terrain/1/0/0.png")]
    [InlineData("https://tiles.dayzaio/osm/1/0/0.png")]
    [InlineData("https://tiles.dayzaio/terrain/1/0/0.png/x")]
    public void RefusesAnythingElse(string? uri)
    {
        Assert.Null(MapTiles.Parse(uri));
    }

    [Fact]
    public async Task DownloadsATileOnceAndKeepsIt()
    {
        using var t = new TempDir();
        var net = new FakeNet();
        using var tiles = new MapTiles(t.Path, net);

        var a = await tiles.GetAsync("https://tiles.dayzaio/satellite/12/1400/2200.jpg");
        Assert.Equal(200, a.Status);
        Assert.Equal("image/jpeg", a.ContentType);
        Assert.Equal(Jpeg, a.Body);
        // EOX's address has the row before the column
        Assert.Equal("https://tiles.maps.eox.at/wmts/1.0.0/s2cloudless-2024_3857/default/g/12/1400/2200.jpg", Assert.Single(net.Asked));
        Assert.StartsWith("DayZAIO/", net.Agents[0]);
        Assert.True(File.Exists(Path.Combine(t.Path, "satellite", "12", "2200", "1400.jpg")));

        var b = await tiles.GetAsync("https://tiles.dayzaio/satellite/12/1400/2200.jpg");
        Assert.Equal(Jpeg, b.Body);
        Assert.Single(net.Asked); // from the copy

        // the heights are kept where the map maker reads them (GeoClient's terrain/{z}/{x}/{y}.png)
        var h = await tiles.GetAsync("https://tiles.dayzaio/terrain/13/4400/2900.png");
        Assert.Equal("image/png", h.ContentType);
        Assert.Equal(string.Format(GeoClient.TerrainUrl, 13, 4400, 2900), net.Asked[1]);
        Assert.Equal(Png, File.ReadAllBytes(Path.Combine(t.Path, "terrain", "13", "4400", "2900.png")));
        Assert.Empty(Directory.GetFiles(t.Path, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task UsesTheMapMakersHeightsAndRefreshesOldPictures()
    {
        using var t = new TempDir();
        var net = new FakeNet();
        using var tiles = new MapTiles(t.Path, net);
        var height = Path.Combine(t.Path, "terrain", "10", "500", "300.png");
        Directory.CreateDirectory(Path.GetDirectoryName(height)!);
        File.WriteAllBytes(height, Png);
        File.SetLastWriteTimeUtc(height, DateTime.UtcNow.AddYears(-3)); // heights don't change
        Assert.Equal(Png, (await tiles.GetAsync("https://tiles.dayzaio/terrain/10/500/300.png")).Body);
        Assert.Empty(net.Asked);

        var pic = Path.Combine(t.Path, "satellite", "10", "500", "300.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(pic)!);
        var older = new byte[] { 0xFF, 0xD8, 0xFF, 0xE1, 7, 7 };
        File.WriteAllBytes(pic, older);
        File.SetLastWriteTimeUtc(pic, DateTime.UtcNow - MapTiles.KeepPictures - TimeSpan.FromDays(1));
        // offline: the old picture is better than none
        net.Answer = _ => throw new HttpRequestException("offline");
        Assert.Equal(older, (await tiles.GetAsync("https://tiles.dayzaio/satellite/10/300/500.jpg")).Body);
        // online again: a new one
        net.Answer = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Jpeg) });
        Assert.Equal(Jpeg, (await tiles.GetAsync("https://tiles.dayzaio/satellite/10/300/500.jpg")).Body);
        Assert.Equal(Jpeg, File.ReadAllBytes(pic));
    }

    [Fact]
    public async Task AnswersProblemsWithoutKeepingThem()
    {
        using var t = new TempDir();
        var net = new FakeNet();
        using var tiles = new MapTiles(t.Path, net);
        Assert.Equal(404, (await tiles.GetAsync("https://tiles.dayzaio/osm/1/0/0.png")).Status);
        Assert.Empty(net.Asked); // not even asked

        net.Answer = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>Service busy</html>") });
        var a = await tiles.GetAsync("https://tiles.dayzaio/satellite/5/10/10.jpg");
        Assert.Equal(502, a.Status);
        Assert.Null(a.Body);
        net.Answer = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        Assert.Equal(404, (await tiles.GetAsync("https://tiles.dayzaio/satellite/5/11/10.jpg")).Status);
        net.Answer = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        Assert.Equal(502, (await tiles.GetAsync("https://tiles.dayzaio/satellite/5/12/10.jpg")).Status);
        net.Answer = _ => throw new HttpRequestException("offline");
        Assert.Equal(504, (await tiles.GetAsync("https://tiles.dayzaio/satellite/5/13/10.jpg")).Status);
        net.Answer = _ => throw new TaskCanceledException("timed out");
        Assert.Equal(504, (await tiles.GetAsync("https://tiles.dayzaio/terrain/5/13/10.png")).Status);
        Assert.Empty(Directory.GetFiles(t.Path, "*", SearchOption.AllDirectories));

        // a broken copy on disk is downloaded again
        var pic = Path.Combine(t.Path, "satellite", "6", "1", "2.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(pic)!);
        File.WriteAllText(pic, "not a picture");
        net.Answer = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Jpeg) });
        Assert.Equal(Jpeg, (await tiles.GetAsync("https://tiles.dayzaio/satellite/6/2/1.jpg")).Body);
        Assert.Equal(Jpeg, File.ReadAllBytes(pic));
    }

    [Fact]
    public async Task DownloadsAFewAtATimeTheNewestFirst()
    {
        using var t = new TempDir();
        var net = new FakeNet();
        var hold = new Dictionary<string, TaskCompletionSource>();
        var started = new SemaphoreSlim(0);
        net.Answer = async url =>
        {
            TaskCompletionSource? h;
            lock (hold) hold.TryGetValue(url, out h);
            started.Release();
            if (h != null) await h.Task;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Jpeg) };
        };
        static string Eox(int row, int col) => $"https://tiles.maps.eox.at/wmts/1.0.0/s2cloudless-2024_3857/default/g/14/{row}/{col}.jpg";
        for (int i = 0; i < 8; i++) hold[Eox(1, i)] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var tiles = new MapTiles(t.Path, net);

        var first = Enumerable.Range(0, 8).Select(i => tiles.GetAsync($"https://tiles.dayzaio/satellite/14/1/{i}.jpg")).ToList();
        for (int i = 0; i < 8; i++) Assert.True(await started.WaitAsync(TimeSpan.FromSeconds(10)));
        // the same tile again while it downloads: the same download
        Assert.Same(first[0], tiles.GetAsync("https://tiles.dayzaio/satellite/14/1/0.jpg"));
        // more while 8 download: they wait
        var older = tiles.GetAsync("https://tiles.dayzaio/satellite/14/5/5.jpg");
        await Task.Delay(150);
        var newest = tiles.GetAsync("https://tiles.dayzaio/satellite/14/9/9.jpg");
        await Task.Delay(250);
        lock (net.Asked) Assert.Equal(8, net.Asked.Count);
        Assert.False(older.IsCompleted);

        // one place free: the last one asked for goes first (the page has moved on from the older one)
        lock (hold) hold[Eox(1, 3)].SetResult();
        Assert.True(await started.WaitAsync(TimeSpan.FromSeconds(10)));
        lock (net.Asked) Assert.Equal(Eox(9, 9), net.Asked[8]);
        Assert.Equal(Jpeg, (await newest).Body);
        Assert.True(await started.WaitAsync(TimeSpan.FromSeconds(10)));
        lock (net.Asked) Assert.Equal(Eox(5, 5), net.Asked[9]);

        lock (hold) foreach (var h in hold.Values) h.TrySetResult();
        await Task.WhenAll(first.Append(older));
        lock (net.Asked) Assert.Equal(10, net.Asked.Count);
        Assert.Equal(Jpeg, (await tiles.GetAsync("https://tiles.dayzaio/satellite/14/1/0.jpg")).Body);
        lock (net.Asked) Assert.Equal(10, net.Asked.Count);
    }
}
