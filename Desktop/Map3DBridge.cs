using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using DayZAIO.Core;
using DayZAIO.Core.RealMap;
using Microsoft.Web.WebView2.Core;

namespace DayZAIO.Desktop;

/// <summary>
/// The 3D map editor (realmap.edit3d / save3d / reset3d): opens a made map in 3D, saves what was changed into the map's
/// files, or puts the map back as the map maker made it. The page reads the big files (world.bin, ground.rgb) of the
/// open map's editor folder at https://map3d.dayzaio/, which the app answers itself (like the globe's tiles).
/// </summary>
internal sealed partial class Bridge
{
    private const string EditorHost = "map3d.dayzaio";
    /// <summary>The editor folder of the map open in 3D: the only folder https://map3d.dayzaio/ serves from.</summary>
    private volatile string? _editorDir;

    /// <summary>
    /// Answers the page's requests for the open map's 3D files. A folder mapped to a second host name isn't always
    /// readable by fetch from the app's page (some WebView2 versions refuse it: "Failed to fetch"), so the app hands
    /// the files over itself, saying the page may read them. Only world.bin and ground.rgb, only by GET.
    /// </summary>
    private void ServeEditorFiles()
    {
        _web.AddWebResourceRequestedFilter($"https://{EditorHost}/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        _web.WebResourceRequested += OnEditorFileRequested;
    }

    private async void OnEditorFileRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs a)
    {
        if (!Uri.TryCreate(a.Request.Uri, UriKind.Absolute, out var uri) || !uri.Host.Equals(EditorHost, StringComparison.OrdinalIgnoreCase)) return;
        var deferral = a.GetDeferral();
        try
        {
            string file = uri.AbsolutePath.TrimStart('/');
            string? dir = _editorDir;
            string cors = $"Access-Control-Allow-Origin: https://{MainWindow.Host}\r\nCache-Control: no-store";
            if (a.Request.Method != "GET")
                a.Response = _web.Environment.CreateWebResourceResponse(null, 405, "Method Not Allowed", cors);
            else if (dir == null || !(file.Equals(MapEditor.WorldFile, StringComparison.OrdinalIgnoreCase) || file.Equals(MapEditor.GroundFile, StringComparison.OrdinalIgnoreCase)))
                a.Response = _web.Environment.CreateWebResourceResponse(null, 404, "Not Found", cors);
            else
            {
                var path = Path.Combine(dir, file);
                byte[]? body = await Task.Run(() => File.Exists(path) ? File.ReadAllBytes(path) : null);
                a.Response = body == null
                    ? _web.Environment.CreateWebResourceResponse(null, 404, "Not Found", cors)
                    : _web.Environment.CreateWebResourceResponse(new MemoryStream(body, false), 200, "OK", "Content-Type: application/octet-stream\r\n" + cors);
            }
        }
        catch (Exception)
        {
            try { a.Response = _web.Environment.CreateWebResourceResponse(null, 500, "Internal Server Error", $"Access-Control-Allow-Origin: https://{MainWindow.Host}\r\nCache-Control: no-store"); }
            catch (Exception) { /* the window is closing */ }
        }
        finally
        {
            try { deferral.Complete(); } catch (Exception) { /* gone */ }
        }
    }

    private async Task<object> OpenEditor(string name)
    {
        var dir = MapDir(name);
        var info = ReadInfo(dir) ?? throw new FileNotFoundException($"There's no map called {name} yet.");
        var o = info.Options ?? throw new InvalidDataException("The map's settings (map.json) are missing. Make the map again.");
        if (_mapJob != null && _mapJobName == name) throw new InvalidOperationException("The map maker is busy with this map. Wait for it, then open it in 3D.");
        var result = await Task.Run(() =>
        {
            var notes = new List<string>();
            var gen = MadeWorld(dir, info, notes);
            var e = ReadEdits(dir, notes);
            if (e != null && !e.SamePlace(o))
            {
                notes.Add($"Changes saved for another place or size of map were set aside ({MapEditor.SetAside(dir, "other-place")}).");
                e = null;
            }
            float[]? terrain = null;
            if (e != null && e.SameGround(o)) terrain = MapEditor.LoadTerrain(dir, gen.Grid);
            else MapEditor.SaveTerrain(dir, null);
            e ??= new MapEdits { Lat = o.Lat, Lon = o.Lon, Size = o.Size, HeightScale = o.HeightScale };
            var a = MapEditor.Apply(gen, e, terrain);
            if (a.Dropped > 0 || a.Orphans > 0)
            {
                MapEditor.SaveEdits(dir, a.Normalized);
                if (a.Dropped > 0) notes.Add($"{a.Dropped} deleted object(s) aren't on the map any more.");
                if (a.Orphans > 0) notes.Add($"{a.Orphans} moved object(s) aren't made by the map maker any more; they are kept where you put them.");
            }
            var used = MapEditor.WriteWorld(MapEditor.FileOf(dir, MapEditor.WorldFile), gen, a);
            var ground = EditorGround(dir, o);

            // the models: the map's own first (world.bin numbers them), then everything else the app can place
            var proto = info.Mission == null ? new Dictionary<string, string>() : MissionWriter.ProtoNames(Path.Combine(dir, "mission", info.Mission, "mapgroupproto.xml"));
            var all = used.ToList();
            var have = new HashSet<string>(used, StringComparer.OrdinalIgnoreCase);
            foreach (var m in DayZModels.All()) if (have.Add(m.Path)) all.Add(m.Path);
            var models = all.Select(p => ModelEntry(p, proto)).ToList();
            var stamp = DateTime.Now.Ticks;
            return new
            {
                name, title = o.Title, size = o.Size, grid = gen.Grid, cell = gen.Cell,
                world = $"https://{EditorHost}/{MapEditor.WorldFile}?v={stamp}",
                ground = ground == 0 ? null : new { url = $"https://{EditorHost}/{MapEditor.GroundFile}?v={stamp}", n = ground },
                models,
                changes = MapEditor.Changes(e, terrain != null),
                saved = e.Saved,
                packed = info.Packed,
                mission = info.Mission != null,
                notes,
            };
        });
        // the page fetches the files from the map's editor folder, which OnEditorFileRequested hands over
        _editorDir = MapEditor.EditorDir(dir);
        return result;
    }

    private async Task<object> SaveEditor(string name, JsonElement a)
    {
        var dir = MapDir(name);
        var info = ReadInfo(dir) ?? throw new FileNotFoundException($"There's no map called {name} yet.");
        var o = info.Options ?? throw new InvalidDataException("The map's settings (map.json) are missing. Make the map again.");
        var page = PageEditsArg(a);
        var server = SteamLocator.IsServerDir(_settings.ServerDir) ? _settings.ServerDir : null;
        StartJob(name);
        try
        {
            return await Task.Run(() =>
            {
                var notes = new List<string>();
                var gen = MadeWorld(dir, info, notes);
                var old = ReadEdits(dir, notes);
                var (e, terrain, ids) = MapEditor.FromPage(gen, old, o, page);
                bool hadGround = File.Exists(MapEditor.FileOf(dir, MapEditor.TerrainFile));
                var applied = MapEditor.Apply(gen, e, terrain);
                MapEditor.SaveEdits(dir, e);
                MapEditor.SaveTerrain(dir, terrain);
                var log = MapEditor.WriteMap(dir, o, info.Mission, BaseEnv(server), applied, gen, hadGround || terrain != null);
                log.InsertRange(0, notes);
                var file = MapEditor.FileOf(dir, MapEditor.WorldFile);
                if (File.Exists(file)) File.Delete(file); // made again when the editor opens next
                var updated = ReadInfo(dir) ?? info;
                updated.Edited = DateTime.Now;
                File.WriteAllText(Path.Combine(dir, MapFile), JsonSerializer.Serialize(updated, MapJson));
                return (object)new { addedIds = ids, log, changes = MapEditor.Changes(e, terrain != null), saved = e.Saved, map = OpenMap(name) };
            });
        }
        finally { EndJob(); }
    }

    /// <summary>Puts the map back as the map maker made it (the changes are kept aside in the editor folder, not deleted).</summary>
    private async Task<object> ResetEditor(string name)
    {
        var dir = MapDir(name);
        var info = ReadInfo(dir) ?? throw new FileNotFoundException($"There's no map called {name} yet.");
        var o = info.Options ?? throw new InvalidDataException("The map's settings (map.json) are missing. Make the map again.");
        var server = SteamLocator.IsServerDir(_settings.ServerDir) ? _settings.ServerDir : null;
        StartJob(name);
        try
        {
            return await Task.Run(() =>
            {
                var log = new List<string>();
                var gen = MadeWorld(dir, info, log);
                bool hadGround = File.Exists(MapEditor.FileOf(dir, MapEditor.TerrainFile));
                if (File.Exists(MapEditor.FileOf(dir, MapEditor.EditsFile)) || hadGround)
                    log.Add($"Your 3D changes were put aside in {MapEditor.SetAside(dir, "undone")}.");
                var applied = MapEditor.Apply(gen, new MapEdits(), null);
                log.AddRange(MapEditor.WriteMap(dir, o, info.Mission, BaseEnv(server), applied, gen, hadGround));
                var file = MapEditor.FileOf(dir, MapEditor.WorldFile);
                if (File.Exists(file)) File.Delete(file);
                var updated = ReadInfo(dir) ?? info;
                updated.Edited = DateTime.Now;
                File.WriteAllText(Path.Combine(dir, MapFile), JsonSerializer.Serialize(updated, MapJson));
                return (object)new { log, map = OpenMap(name) };
            });
        }
        finally { EndJob(); }
    }

    private static string? BaseEnv(string? server)
    {
        if (server == null) return null;
        var env = Path.Combine(server, "mpmissions", MissionWriter.BaseMission, "env");
        return Directory.Exists(env) ? env : null;
    }

    private static MapEdits? ReadEdits(string dir, List<string> notes)
    {
        try { return MapEditor.LoadEdits(dir); }
        catch (InvalidDataException ex)
        {
            notes.Add(ex.Message + $" They were set aside ({MapEditor.SetAside(dir, "unreadable")}).");
            return null;
        }
    }

    /// <summary>
    /// The map as the map maker made it. Maps made before the 3D editor (or whose copy is missing) get it from their
    /// world file, which is still as made, unless 3D changes were saved into it: then those become part of the map as made.
    /// </summary>
    private static MapWorld MadeWorld(string dir, MapInfo info, List<string> notes)
    {
        var file = MapEditor.FileOf(dir, MapEditor.GeneratedFile);
        MapWorld? gen = null;
        if (File.Exists(file))
        {
            try { gen = MapWorld.Load(file); }
            catch (Exception ex) when (ex is InvalidDataException or IOException) { gen = null; }
        }
        if (gen != null && info.Generated != null && gen.Stamp == info.Generated) return gen;
        var name = info.Options!.Name;
        var wrpPath = Path.Combine(dir, "source", name, "world", name.ToLowerInvariant() + ".wrp");
        if (!File.Exists(wrpPath)) throw new FileNotFoundException("The map's world file is missing. Make the map again, then open it in 3D.", wrpPath);
        // the world file has the saved 3D changes in it (saving them, and making the map, put them there): read back
        // as the map as made, they mustn't be put on it a second time. That's when the map maker's copy is missing, and
        // when it's from a later make than map.json says (making the map again was stopped, or its last step failed)
        bool edits = File.Exists(MapEditor.FileOf(dir, MapEditor.EditsFile)) || File.Exists(MapEditor.FileOf(dir, MapEditor.TerrainFile));
        if (edits && info.Generated != null)
            notes.Add($"The map maker's copy of this map was {(gen == null ? "missing" : "from another make of it")}, so your saved 3D changes are now part of the map as made (the list of them was set aside: {MapEditor.SetAside(dir, "built-in")}).");
        var stamp = Guid.NewGuid().ToString("N");
        gen = MapWorld.From(WrpFile.Load(wrpPath), stamp);
        gen.Save(file);
        var updated = ReadInfo(dir) ?? info;
        updated.Generated = stamp;
        info.Generated = stamp;
        File.WriteAllText(Path.Combine(dir, MapFile), JsonSerializer.Serialize(updated, MapJson));
        return gen;
    }

    /// <summary>editor\ground.rgb (made once from the satellite tiles, else from the preview). Returns its size across, 0 if none.</summary>
    private static int EditorGround(string dir, RealMapOptions o)
    {
        if (MapEditor.CachedGround(dir) is { } c) return c.N;
        var g = MapEditor.Ground(dir, MapLayout.For(o.Size, o.HighDetail));
        if (g == null)
        {
            var preview = Path.Combine(dir, "preview.png");
            if (!File.Exists(preview)) return 0;
            try
            {
                var img = Png.Decode(File.ReadAllBytes(preview));
                if (img.Width != img.Height || img.Channels < 3) return 0;
                var rgb = new byte[img.Width * img.Width * 3];
                for (int i = 0; i < img.Width * img.Width; i++)
                    for (int k = 0; k < 3; k++) rgb[i * 3 + k] = img.Data[i * img.Channels + k];
                g = (rgb, img.Width);
            }
            catch (InvalidDataException) { return 0; }
        }
        File.WriteAllBytes(MapEditor.FileOf(dir, MapEditor.GroundFile), g.Value.Rgb);
        return g.Value.N;
    }

    private static object ModelEntry(string path, Dictionary<string, string> proto)
    {
        var m = DayZModels.Find(path);
        var kind = m?.Kind ?? DayZModels.KindOf(path);
        var (sx, sz, h, cy) = m != null ? (m.SizeX, m.SizeZ, m.Height, m.CenterY) : kind switch
        {
            "conifer" or "leaftree" => (6.0, 6.0, 15.0, 6.0),
            "bush" or "reeds" => (3.0, 3.0, 2.0, 0.8),
            "rock" or "stone" => (5.0, 5.0, 3.0, 1.0),
            "wall" => (5.0, 0.3, 2.0, 0.5),
            "road" => (6.0, 12.5, 0.0, 0.0),
            "pole" or "power" => (1.0, 1.0, 9.0, 3.5),
            "pond" => (50.0, 50.0, 0.0, 0.0),
            "prop" or "other" => (2.0, 2.0, 2.0, 0.5),
            _ => (10.0, 10.0, 7.0, 2.0),
        };
        bool loot = DayZModels.IsBuilding(path) && MissionWriter.ClassOf(path, proto) != null;
        return new { p = path, k = kind, x = sx, z = sz, h, c = cy, known = m != null, loot };
    }

    /// <summary>The page's changes: binary lists sent as base64 (little-endian Int32 and Float32).</summary>
    private static PageEdits PageEditsArg(JsonElement a)
    {
        var models = a.TryGetProperty("models", out var ml) && ml.ValueKind == JsonValueKind.Array
            ? ml.EnumerateArray().Select(x => x.GetString() ?? "").ToArray() : Array.Empty<string>();
        string[] Names(int[] idx) => idx.Select(i => (uint)i < (uint)models.Length ? models[i] : throw new ArgumentException("The changes didn't arrive whole. Try saving again.")).ToArray();
        JsonElement Obj(string n) => a.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Object ? v : default;
        var ch = Obj("changed"); var ad = Obj("added"); var te = Obj("terrain");
        return new PageEdits
        {
            Removed = Ints(Str(a, "removed")),
            ChangedIndex = Ints(Str(ch, "i")), ChangedModel = Names(Ints(Str(ch, "m"))), ChangedMatrix = Floats(Str(ch, "t")),
            AddedId = Ints(Str(ad, "id")), AddedModel = Names(Ints(Str(ad, "m"))), AddedMatrix = Floats(Str(ad, "t")),
            Block = Int(te, "block", 32), TerrainBlocks = Ints(Str(te, "blocks")), TerrainData = Floats(Str(te, "data")),
        };
    }

    private static byte[] B64(string? s)
    {
        if (string.IsNullOrEmpty(s)) return Array.Empty<byte>();
        try
        {
            var b = Convert.FromBase64String(s);
            if (b.Length % 4 != 0) throw new FormatException();
            return b;
        }
        catch (FormatException) { throw new ArgumentException("The changes didn't arrive whole. Try saving again."); }
    }

    private static int[] Ints(string? s) => MemoryMarshal.Cast<byte, int>(B64(s)).ToArray();
    private static float[] Floats(string? s) => MemoryMarshal.Cast<byte, float>(B64(s)).ToArray();
}
