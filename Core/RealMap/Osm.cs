using System.Text.Json;

namespace DayZModMaker.Core.RealMap;

public sealed class OsmLine
{
    public long Id { get; init; }
    public Dictionary<string, string> Tags { get; init; } = new();
    public P2[] Points { get; init; } = Array.Empty<P2>();
    public string Tag(string k) => Tags.TryGetValue(k, out var v) ? v : "";
}

public sealed class OsmArea
{
    public long Id { get; init; }
    public Dictionary<string, string> Tags { get; init; } = new();
    public List<P2[]> Outer { get; init; } = new();
    public List<P2[]> Inner { get; init; } = new();
    public string Tag(string k) => Tags.TryGetValue(k, out var v) ? v : "";
    public double Area => Outer.Sum(r => Math.Abs(GeoMath.SignedArea(r))) - Inner.Sum(r => Math.Abs(GeoMath.SignedArea(r)));
}

public sealed class OsmPoint
{
    public long Id { get; init; }
    public Dictionary<string, string> Tags { get; init; } = new();
    public P2 Pos { get; init; }
    public string Tag(string k) => Tags.TryGetValue(k, out var v) ? v : "";
}

/// <summary>OpenStreetMap data for one map, already flattened onto the map's metres.</summary>
public sealed class OsmData
{
    public List<OsmLine> Lines { get; } = new();
    public List<OsmArea> Areas { get; } = new();
    public List<OsmPoint> Points { get; } = new();

    // closed ways with these keys are areas, unless area=no
    private static readonly string[] AreaKeys = { "building", "landuse", "leisure", "amenity", "aeroway", "place", "man_made", "military", "tourism", "shop" };
    private static readonly HashSet<string> LineNatural = new() { "coastline", "tree_row", "cliff", "ridge", "arete", "valley", "gully" };

    public static OsmData Parse(string json, LocalProjection proj)
    {
        var d = new OsmData();
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 256 });
        if (!doc.RootElement.TryGetProperty("elements", out var els)) return d;
        foreach (var e in els.EnumerateArray())
        {
            var type = e.TryGetProperty("type", out var t) ? t.GetString() : null;
            long id = e.TryGetProperty("id", out var i) ? i.GetInt64() : 0;
            var tags = Tags(e);
            if (type == "node")
            {
                if (tags.Count == 0 || !e.TryGetProperty("lat", out var la) || !e.TryGetProperty("lon", out var lo)) continue;
                d.Points.Add(new OsmPoint { Id = id, Tags = tags, Pos = proj.ToWorld(la.GetDouble(), lo.GetDouble()) });
            }
            else if (type == "way")
            {
                var pts = Geometry(e, proj);
                if (pts.Length < 2 || tags.Count == 0) continue;
                bool closed = pts.Length >= 4 && pts[0] == pts[^1];
                if (closed && IsArea(tags)) d.Areas.Add(new OsmArea { Id = id, Tags = tags, Outer = { pts[..^1] } });
                else d.Lines.Add(new OsmLine { Id = id, Tags = tags, Points = pts });
            }
            else if (type == "relation")
            {
                var rtype = tags.TryGetValue("type", out var rt) ? rt : "";
                if (rtype != "multipolygon" && rtype != "boundary") continue;
                if (!e.TryGetProperty("members", out var mem)) continue;
                var outer = new List<P2[]>(); var inner = new List<P2[]>();
                foreach (var m in mem.EnumerateArray())
                {
                    if (!m.TryGetProperty("type", out var mt) || mt.GetString() != "way") continue;
                    var g = Geometry(m, proj);
                    if (g.Length < 2) continue;
                    var role = m.TryGetProperty("role", out var r) ? r.GetString() : "";
                    (role == "inner" ? inner : outer).Add(g);
                }
                var o = JoinRings(outer); var n = JoinRings(inner);
                if (o.Count == 0) continue;
                tags.Remove("type");
                d.Areas.Add(new OsmArea { Id = id, Tags = tags, Outer = o, Inner = n });
            }
        }
        return d;
    }

    private static bool IsArea(Dictionary<string, string> tags)
    {
        if (tags.TryGetValue("area", out var a)) return a != "no";
        if (tags.ContainsKey("highway") || tags.ContainsKey("barrier") || tags.ContainsKey("railway") || tags.ContainsKey("power")) return false;
        if (tags.TryGetValue("natural", out var nat)) return !LineNatural.Contains(nat);
        if (tags.TryGetValue("waterway", out var ww)) return ww is "riverbank" or "dock" or "boatyard";
        return AreaKeys.Any(tags.ContainsKey);
    }

    private static Dictionary<string, string> Tags(JsonElement e)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        if (e.TryGetProperty("tags", out var t) && t.ValueKind == JsonValueKind.Object)
            foreach (var p in t.EnumerateObject()) d[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.ToString();
        return d;
    }

    private static P2[] Geometry(JsonElement e, LocalProjection proj)
    {
        if (!e.TryGetProperty("geometry", out var g) || g.ValueKind != JsonValueKind.Array) return Array.Empty<P2>();
        var list = new List<P2>(g.GetArrayLength());
        foreach (var p in g.EnumerateArray())
        {
            if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("lat", out var la) || !p.TryGetProperty("lon", out var lo)) continue;
            var q = proj.ToWorld(la.GetDouble(), lo.GetDouble());
            if (list.Count == 0 || list[^1] != q) list.Add(q);
        }
        return list.ToArray();
    }

    /// <summary>Joins way pieces of a multipolygon end to end into closed rings.</summary>
    public static List<P2[]> JoinRings(List<P2[]> parts)
    {
        var rings = new List<P2[]>();
        var open = new List<List<P2>>();
        foreach (var p in parts)
        {
            if (p.Length >= 4 && Near(p[0], p[^1])) { rings.Add(p[..^1]); continue; }
            open.Add(p.ToList());
        }
        while (open.Count > 0)
        {
            var cur = open[0]; open.RemoveAt(0);
            bool grew = true;
            while (grew && !Near(cur[0], cur[^1]))
            {
                grew = false;
                for (int k = 0; k < open.Count; k++)
                {
                    var o = open[k];
                    if (Near(cur[^1], o[0])) { cur.AddRange(o.Skip(1)); }
                    else if (Near(cur[^1], o[^1])) { o.Reverse(); cur.AddRange(o.Skip(1)); }
                    else if (Near(cur[0], o[^1])) { cur.InsertRange(0, o.Take(o.Count - 1)); }
                    else if (Near(cur[0], o[0])) { o.Reverse(); cur.InsertRange(0, o.Take(o.Count - 1)); }
                    else continue;
                    open.RemoveAt(k); grew = true; break;
                }
            }
            if (cur.Count >= 4 && Near(cur[0], cur[^1])) rings.Add(cur.Take(cur.Count - 1).ToArray());
            else if (cur.Count >= 3) rings.Add(cur.ToArray()); // cut off by the download box: close it straight
        }
        return rings;
    }

    private static bool Near(P2 a, P2 b) => Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Z - b.Z) < 0.01;
}
