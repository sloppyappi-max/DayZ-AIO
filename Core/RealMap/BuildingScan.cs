using System.Globalization;
using System.Text.Json;

namespace DayZAIO.Core.RealMap;

/// <summary>A building measured in game: its class, model and box (model space, metres).</summary>
public sealed record ScannedModel(string Class, string Model, double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)
{
    /// <summary>
    /// How high Bohemia puts the model's centre above the ground on Chernarus (the middle of its placements there), or
    /// null when the scan didn't find it on Chernarus (or the scan is from before 2.10.2). This is the height that makes
    /// the building stand on the ground: most buildings have a foundation that goes into the ground, so the bottom of
    /// the model is lower than the ground line.
    /// </summary>
    public double? Ground { get; init; }
    /// <summary>How many placements <see cref="Ground"/> comes from.</summary>
    public int GroundSamples { get; init; }
    /// <summary>Every height found (all the maps scanned), so scans of several maps can be put together.</summary>
    public List<double>? Samples { get; init; }
}

/// <summary>A kind of tree, bush or other plant seen on a DayZ map: its box and how deep it stands in the ground.</summary>
public sealed record ScannedPlant(string Model, double Dy, double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)
{
    /// <summary>How many of it the maps have.</summary>
    public int Count { get; init; }
    public string World { get; init; } = "";
}

/// <summary>
/// Something Bohemia placed near a building on one of its maps (a fence, a shed, a wood pile, a wreck, a garden tree...),
/// in the building's own directions: Aside (its X) and Ahead (its Z), and which way it faces in those directions.
/// Dy is how high its centre stands above the ground there; UpY how upright it is (1 = straight up).
/// </summary>
public sealed record ScannedNear(string Building, int Set, string Model, double Aside, double Ahead, double DirAside, double DirAhead, double Dy,
    double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ, double UpY)
{
    public string World { get; init; } = "";
}

/// <summary>Everything a scan found, from one map or several put together.</summary>
public sealed class ScanResult
{
    public List<string> Worlds { get; set; } = new();
    public List<ScannedModel> Models { get; set; } = new();
    public List<ScannedNear> Dressing { get; set; } = new();
    public List<ScannedPlant> Plants { get; set; } = new();
}

/// <summary>
/// "Scan DayZ buildings": a small server mission (no mods) that makes every Land_ building of the game once, measures
/// it and writes its class, model and size to a file, then stops the server. The map maker then knows hundreds of
/// buildings instead of the few in Bohemia's terrain sample, and their exact class names for loot.
/// </summary>
public static class BuildingScan
{
    public const string OutputFile = "dzmm_buildings.txt";
    public const int Port = 2402;

    /// <summary>The mission script (init.c). It writes $profile:dzmm_buildings.txt and ends with a line "END".</summary>
    public static string InitC() => """
        // DayZ AIO: measures DayZ's buildings for the real-world map maker, then looks over this map: how deep Bohemia
        // set each building into the ground, what stands around it (fences, sheds, wood piles, wrecks...) and every kind
        // of tree and bush. Then it stops the server.
        class DZMM_Scan
        {
        	static ref DZMM_Scan s_Scan;
        	ref array<string> m_Names = new array<string>;
        	ref map<string, string> m_ModelOf = new map<string, string>;
        	ref map<string, ref array<float>> m_Ground = new map<string, ref array<float>>;
        	ref map<string, int> m_Dressed = new map<string, int>;
        	ref map<string, int> m_Plants = new map<string, int>;
        	int m_At;
        	int m_Cell;
        	int m_Cells;
        	float m_Step;
        	FileHandle m_File;

        	static bool Wanted(string model)
        	{
        		// \structures\ (Chernarus), \structures_bliss\ (Livonia), \structures_sakhal\, \structures_takistan\ (Nasdara)...
        		if (!model.Contains("\\structures"))
        			return false;
        		array<string> skip = {"\\walls\\", "\\roads\\", "\\signs\\", "\\wrecks\\", "\\furniture\\", "\\proxy\\", "\\underground\\", "\\interior\\"};
        		foreach (string s : skip)
        		{
        			if (model.Contains(s))
        				return false;
        		}
        		return true;
        	}

        	void Start()
        	{
        		int n = GetGame().ConfigGetChildrenCount("CfgVehicles");
        		for (int i = 0; i < n; i++)
        		{
        			string name;
        			GetGame().ConfigGetChildName("CfgVehicles", i, name);
        			if (name.IndexOf("Land_") != 0)
        				continue;
        			string model;
        			if (!GetGame().ConfigGetText("CfgVehicles " + name + " model", model))
        				continue;
        			model.ToLower();
        			// every class goes in the list of models (for the look around the map), the wanted ones are measured
        			m_ModelOf.Set(name, model);
        			if (Wanted(model))
        				m_Names.Insert(name);
        		}
        		m_File = OpenFile("$profile:dzmm_buildings.tmp", FileMode.WRITE);
        		if (m_File == 0)
        		{
        			GetGame().RequestExit(1);
        			return;
        		}
        		FPrintln(m_File, "DZMM_BUILDINGS 2 " + m_Names.Count().ToString());
        		FPrintln(m_File, "WORLD " + GetGame().GetWorldName());
        		GetGame().GetCallQueue(CALL_CATEGORY_SYSTEM).CallLater(Next, 200, false);
        	}

        	void Next()
        	{
        		int end = Math.Min(m_At + 25, m_Names.Count());
        		while (m_At < end)
        		{
        			Measure(m_Names[m_At]);
        			m_At++;
        		}
        		if (m_At < m_Names.Count())
        		{
        			GetGame().GetCallQueue(CALL_CATEGORY_SYSTEM).CallLater(Next, 20, false);
        			return;
        		}
        		// then a look over the whole map, square by square
        		m_Step = 250;
        		int size = GetGame().GetWorld().GetWorldSize();
        		m_Cells = size / 250 + 1;
        		m_Cell = 0;
        		FPrintln(m_File, "AREAS " + (m_Cells * m_Cells).ToString());
        		GetGame().GetCallQueue(CALL_CATEGORY_SYSTEM).CallLater(Survey, 20, false);
        	}

        	void Survey()
        	{
        		int end = Math.Min(m_Cell + 4, m_Cells * m_Cells);
        		while (m_Cell < end)
        		{
        			SurveyCell(m_Cell);
        			m_Cell++;
        		}
        		if (m_Cell % 120 == 0)
        			FPrintln(m_File, "AREA " + m_Cell.ToString());
        		if (m_Cell < m_Cells * m_Cells)
        		{
        			GetGame().GetCallQueue(CALL_CATEGORY_SYSTEM).CallLater(Survey, 10, false);
        			return;
        		}
        		for (int i = 0; i < m_Ground.Count(); i++)
        		{
        			array<float> list = m_Ground.GetElement(i);
        			string line = "GROUND|" + m_Ground.GetKey(i) + "|";
        			for (int k = 0; k < list.Count(); k++)
        			{
        				if (k > 0)
        					line += " ";
        				line += list[k].ToString();
        			}
        			FPrintln(m_File, line);
        		}
        		for (int j = 0; j < m_Plants.Count(); j++)
        			FPrintln(m_File, "PLANTS|" + m_Plants.GetKey(j) + "|" + m_Plants.GetElement(j).ToString());
        		FPrintln(m_File, "END");
        		CloseFile(m_File);
        		CopyFile("$profile:dzmm_buildings.tmp", "$profile:dzmm_buildings.txt");
        		GetGame().RequestExit(0);
        	}

        	// the map's own objects: buildings and plain objects (trees, rocks, fences...), not items, cars or animals
        	static bool OfTheMap(Object o)
        	{
        		if (Building.Cast(o))
        			return true;
        		return !EntityAI.Cast(o);
        	}

        	void SurveyCell(int cell)
        	{
        		// whole numbers first: Enforce works a sum out in the type it's put into, and % is only for whole numbers
        		int col = cell % m_Cells;
        		int row = cell / m_Cells;
        		float x0 = col * m_Step;
        		float z0 = row * m_Step;
        		array<Object> found = new array<Object>;
        		array<CargoBase> cargo = new array<CargoBase>;
        		GetGame().GetObjectsAtPosition(Vector(x0 + m_Step * 0.5, 0, z0 + m_Step * 0.5), m_Step * 0.71, found, cargo);
        		foreach (Object o : found)
        		{
        			vector p = o.GetPosition();
        			// each placement once: only in the square it stands in
        			if (p[0] < x0 || p[0] >= x0 + m_Step || p[2] < z0 || p[2] >= z0 + m_Step)
        				continue;
        			if (!OfTheMap(o))
        				continue;
        			string shape = o.GetShapeName();
        			shape.ToLower();
        			if (shape.Contains("\\plants"))
        			{
        				NotePlant(o, shape, p);
        				continue;
        			}
        			if (!Building.Cast(o))
        				continue;
        			string model;
        			if (!m_ModelOf.Find(o.GetType(), model))
        				continue;
        			// upright placements only: a tilted one tells nothing about the ground line
        			vector up = o.GetDirectionUp();
        			if (up[1] < 0.996)
        				continue;
        			array<float> list;
        			if (!m_Ground.Find(model, list))
        			{
        				list = new array<float>;
        				m_Ground.Set(model, list);
        			}
        			if (list.Count() < 31)
        				list.Insert(p[1] - GetGame().SurfaceY(p[0], p[2]));
        			int dressed = 0;
        			m_Dressed.Find(model, dressed);
        			if (dressed < 2)
        			{
        				m_Dressed.Set(model, dressed + 1);
        				Dress(o, model, dressed);
        			}
        		}
        	}

        	// a kind of tree or bush: its size and how deep it stands in the ground (the first few seen), and how many
        	void NotePlant(Object o, string shape, vector p)
        	{
        		int n = 0;
        		m_Plants.Find(shape, n);
        		m_Plants.Set(shape, n + 1);
        		if (n >= 4)
        			return;
        		vector box[2];
        		o.ClippingInfo(box);
        		float dy = p[1] - GetGame().SurfaceY(p[0], p[2]);
        		FPrintln(m_File, "PLANT|" + shape + "|" + dy.ToString() + "|" + box[0].ToString(false) + "|" + box[1].ToString(false));
        	}

        	// what stands around a building, in the building's own directions (aside, ahead)
        	void Dress(Object b, string model, int n)
        	{
        		vector bp = b.GetPosition();
        		vector dir = b.GetDirection();
        		float l = Math.Sqrt(dir[0] * dir[0] + dir[2] * dir[2]);
        		if (l < 0.01)
        			return;
        		dir = Vector(dir[0] / l, 0, dir[2] / l);
        		vector side = Vector(dir[2], 0, -dir[0]);
        		vector bb[2];
        		b.ClippingInfo(bb);
        		float hx = Math.Max(-bb[0][0], bb[1][0]);
        		float hz = Math.Max(-bb[0][2], bb[1][2]);
        		float rad = Math.Sqrt(hx * hx + hz * hz) + 12;
        		if (rad > 45)
        			return;
        		array<Object> near = new array<Object>;
        		array<CargoBase> cargo = new array<CargoBase>;
        		GetGame().GetObjectsAtPosition(bp, rad, near, cargo);
        		int k = 0;
        		foreach (Object o : near)
        		{
        			if (o == b || !OfTheMap(o))
        				continue;
        			string shape = o.GetShapeName();
        			shape.ToLower();
        			if (shape == "" || shape.Contains("\\roads\\") || shape.Contains("proxy"))
        				continue;
        			vector ob[2];
        			o.ClippingInfo(ob);
        			float ox = Math.Max(-ob[0][0], ob[1][0]);
        			float oz = Math.Max(-ob[0][2], ob[1][2]);
        			// not the next house: small things only
        			if (ox > 14 || oz > 14 || ox * oz > 40)
        				continue;
        			vector op = o.GetPosition();
        			vector od = o.GetDirection();
        			float dx = op[0] - bp[0];
        			float dz = op[2] - bp[2];
        			float dy = op[1] - GetGame().SurfaceY(op[0], op[2]);
        			vector up = o.GetDirectionUp();
        			string line = "NEAR|" + model + "|" + n.ToString() + "|" + shape;
        			line += "|" + (dx * side[0] + dz * side[2]).ToString() + " " + (dx * dir[0] + dz * dir[2]).ToString();
        			line += "|" + (od[0] * side[0] + od[2] * side[2]).ToString() + " " + (od[0] * dir[0] + od[2] * dir[2]).ToString();
        			line += "|" + dy.ToString() + "|" + ob[0].ToString(false) + "|" + ob[1].ToString(false) + "|" + up[1].ToString();
        			FPrintln(m_File, line);
        			k++;
        			if (k >= 45)
        				break;
        		}
        	}

        	void Measure(string name)
        	{
        		string model;
        		GetGame().ConfigGetText("CfgVehicles " + name + " model", model);
        		Object o = GetGame().CreateObjectEx(name, "200 0 200", ECE_NONE);
        		if (!o)
        		{
        			FPrintln(m_File, name + "|" + model + "|none");
        			return;
        		}
        		vector box[2];
        		o.ClippingInfo(box);
        		string line = name + "|" + model + "|" + box[0].ToString(false) + "|" + box[1].ToString(false);
        		vector geo[2];
        		if (o.GetCollisionBox(geo))
        			line += "|" + geo[0].ToString(false) + "|" + geo[1].ToString(false);
        		FPrintln(m_File, line);
        		GetGame().ObjectDelete(o);
        	}
        }

        void main()
        {
        	DZMM_Scan.s_Scan = new DZMM_Scan();
        	DZMM_Scan.s_Scan.Start();
        }

        Mission CreateCustomMission(string path)
        {
        	return new MissionServer();
        }

        """.Replace("\r\n", "\n").Replace("\n", "\r\n");

    /// <summary>Reads the buildings of a scan's file (see <see cref="ParseAll"/>).</summary>
    public static List<ScannedModel> Parse(string text) => ParseAll(text).Models;

    private static double D(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : double.NaN;

    /// <summary>
    /// Reads a scan's file. Lines: class|model|min|max[|geoMin|geoMax] (or class|model|none) for the buildings measured,
    /// WORLD name, GROUND|model|heights, PLANT|model|dy|min|max and PLANTS|model|count for the trees and bushes,
    /// NEAR|building|set|model|aside ahead|dirAside dirAhead|dy|min|max|upY for what stands around buildings.
    /// </summary>
    public static ScanResult ParseAll(string text)
    {
        var r = new ScanResult();
        var list = r.Models;
        var ground = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        string world = "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("WORLD ", StringComparison.Ordinal)) { world = line[6..].Trim().ToLowerInvariant(); r.Worlds.Add(world); continue; }
            var f = line.Split('|');
            if (f.Length == 3 && f[0] == "GROUND")
            {
                var vals = f[2].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(D).Where(d => !double.IsNaN(d) && Math.Abs(d) < 200).ToList();
                if (vals.Count > 0) ground[NormModel(f[1])] = vals;
                continue;
            }
            if (f.Length == 3 && f[0] == "PLANTS") { if (int.TryParse(f[2], out var c)) counts[NormModel(f[1])] = c; continue; }
            if (f.Length == 5 && f[0] == "PLANT")
            {
                double dy = D(f[2]);
                if (double.IsNaN(dy) || Math.Abs(dy) > 100 || !Vec(f[3], out var pa) || !Vec(f[4], out var pb)) continue;
                r.Plants.Add(new ScannedPlant(NormModel(f[1]), dy, Math.Min(pa[0], pb[0]), Math.Min(pa[1], pb[1]), Math.Min(pa[2], pb[2]), Math.Max(pa[0], pb[0]), Math.Max(pa[1], pb[1]), Math.Max(pa[2], pb[2])) { World = world });
                continue;
            }
            if (f.Length == 10 && f[0] == "NEAR")
            {
                var pos = f[4].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(D).ToArray();
                var dir = f[5].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(D).ToArray();
                double dy = D(f[6]), up = D(f[9]);
                if (pos.Length != 2 || dir.Length != 2 || pos.Concat(dir).Any(double.IsNaN) || double.IsNaN(dy) || double.IsNaN(up) || !int.TryParse(f[2], out var set)) continue;
                if (!Vec(f[7], out var na) || !Vec(f[8], out var nb) || Math.Abs(dy) > 100 || Math.Abs(pos[0]) > 60 || Math.Abs(pos[1]) > 60) continue;
                r.Dressing.Add(new ScannedNear(NormModel(f[1]), set, NormModel(f[3]), pos[0], pos[1], dir[0], dir[1], dy,
                    Math.Min(na[0], nb[0]), Math.Min(na[1], nb[1]), Math.Min(na[2], nb[2]), Math.Max(na[0], nb[0]), Math.Max(na[1], nb[1]), Math.Max(na[2], nb[2]), up) { World = world });
                continue;
            }
            if (f.Length < 4 || !f[0].StartsWith("Land_", StringComparison.OrdinalIgnoreCase)) continue;
            if (!Vec(f[2], out var a) || !Vec(f[3], out var b)) continue;
            list.Add(new ScannedModel(f[0], NormModel(f[1]), Math.Min(a[0], b[0]), Math.Min(a[1], b[1]), Math.Min(a[2], b[2]), Math.Max(a[0], b[0]), Math.Max(a[1], b[1]), Math.Max(a[2], b[2])));
        }
        for (int i = 0; i < list.Count; i++)
            if (ground.TryGetValue(list[i].Model, out var g)) list[i] = WithSamples(list[i], g);
        r.Plants = r.Plants.Select(p => p with { Count = counts.TryGetValue(p.Model, out var c) ? c : 1 }).ToList();
        return r;
    }

    private static ScannedModel WithSamples(ScannedModel m, List<double> samples)
    {
        var sorted = samples.OrderBy(v => v).ToList();
        return m with { Ground = Math.Round(sorted[sorted.Count / 2], 3), GroundSamples = sorted.Count, Samples = sorted };
    }

    /// <summary>
    /// Puts the scans of several maps together: each building once (its ground line from all of its placements on
    /// every map), everything that stands around buildings on every map, and every kind of plant.
    /// </summary>
    public static ScanResult Merge(IEnumerable<ScanResult> scans)
    {
        var all = scans.ToList();
        var r = new ScanResult { Worlds = all.SelectMany(x => x.Worlds).Distinct().ToList() };
        var samples = new Dictionary<string, List<double>>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in all.SelectMany(x => x.Models))
            if (m.Samples != null)
            {
                if (!samples.TryGetValue(m.Model, out var l)) samples[m.Model] = l = new();
                if (l.Count < 90) l.AddRange(m.Samples);
            }
        foreach (var m in all.SelectMany(x => x.Models).GroupBy(m => m.Class, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
            r.Models.Add(samples.TryGetValue(m.Model, out var l) ? WithSamples(m, l) : m with { Ground = null, GroundSamples = 0, Samples = null });
        // each map's sets around a building stay apart: set numbers per map
        for (int i = 0; i < all.Count; i++) r.Dressing.AddRange(all[i].Dressing.Select(d => d with { Set = d.Set + 100 * i }));
        foreach (var g in all.SelectMany(x => x.Plants).GroupBy(p => p.Model, StringComparer.OrdinalIgnoreCase))
        {
            int count = g.GroupBy(p => p.World).Sum(w => w.First().Count);
            r.Plants.AddRange(g.Take(4).Select(p => p with { Count = count }));
        }
        return r;
    }

    public static bool Complete(string text) => text.Contains("DZMM_BUILDINGS") && text.TrimEnd().EndsWith("END", StringComparison.Ordinal);

    private static bool Vec(string s, out double[] v)
    {
        v = new double[3];
        var p = s.Trim().Trim('<', '>').Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 3) return false;
        for (int i = 0; i < 3; i++)
            if (!double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]) || double.IsNaN(v[i]) || Math.Abs(v[i]) > 1000) return false;
        return true;
    }

    /// <summary>"\DZ\Structures\x.p3d" → "dz\structures\x.p3d".</summary>
    public static string NormModel(string m)
    {
        m = m.Trim().Replace('/', '\\').TrimStart('\\').ToLowerInvariant();
        return m.EndsWith(".p3d") ? m : m + ".p3d";
    }

    private static readonly string[] OddParts = { "pipe", "bridge", "dam_", "ramp", "stairs", "conveyor", "crane", "chimney", "pier", "platform", "lamp", "tunnel", "part", "proxy", "_end", "_corner", "roof", "debris", "scaffold" };

    /// <summary>
    /// The height of a scanned model's centre above the ground: where Bohemia puts it on Chernarus. Null when it isn't
    /// known or doesn't make sense (the model would float, or most of it would be under the ground).
    /// </summary>
    public static double? GroundOf(ScannedModel s)
    {
        if (s.Ground is not double g) return null;
        double below = -(g + s.MinY), above = g + s.MaxY; // how far the model goes into the ground, and above it
        if (below < -0.35 || below > 8 || above < 0.4) return null;
        return g;
    }

    /// <summary>
    /// The scanned buildings worth placing: real buildings of a sensible size, not parts and pieces, whose ground line
    /// is known (see <see cref="ScannedModel.Ground"/>): without it a building would float or sink.
    /// </summary>
    public static List<ModelInfo> Models(IEnumerable<ScannedModel> scanned)
    {
        var list = new List<ModelInfo>();
        foreach (var s in scanned.GroupBy(s => s.Model).Select(g => g.First()))
        {
            // the box around the point the map places: wider than the model when its centre isn't that point, so the
            // ground is levelled under all of it
            double sx = 2 * Math.Max(-s.MinX, s.MaxX), sz = 2 * Math.Max(-s.MinZ, s.MaxZ), h = s.MaxY - s.MinY;
            var file = Path.GetFileNameWithoutExtension(s.Model.Replace('\\', '/'));
            if (OddParts.Any(file.Contains)) continue;
            if (h < 2.4 || sx * sz < 12 || sx > 160 || sz > 160 || h > 120) continue;
            if (GroundOf(s) is not double g) continue;
            list.Add(new ModelInfo(s.Model, Math.Round(sx, 2), Math.Round(sz, 2), Math.Round(h, 2), Math.Round(g, 2), DayZModels.KindOf(s.Model), Bottom: Math.Round(s.MinY, 2)));
        }
        return list;
    }

    /// <summary>Small things for towns found by the scan (bus stops, benches, playground toys…), with a known ground line.</summary>
    public static List<ModelInfo> Props(IEnumerable<ScannedModel> scanned)
    {
        var list = new List<ModelInfo>();
        foreach (var s in scanned.GroupBy(s => s.Model).Select(g => g.First()))
        {
            var file = Path.GetFileNameWithoutExtension(s.Model.Replace('\\', '/'));
            if (DayZModels.PropKind(file) is not { } kind || GroundOf(s) is not double g) continue;
            // the box around the point the map places: wider than the model when its centre isn't that point, so the
            // ground is levelled under all of it
            double sx = 2 * Math.Max(-s.MinX, s.MaxX), sz = 2 * Math.Max(-s.MinZ, s.MaxZ), h = s.MaxY - s.MinY;
            if (sx > 30 || sz > 30 || h > 15) continue;
            list.Add(new ModelInfo(s.Model, Math.Round(sx, 2), Math.Round(sz, 2), Math.Round(h, 2), Math.Round(g, 2), kind, Bottom: Math.Round(s.MinY, 2)));
        }
        return list;
    }

    /// <summary>Whether a saved scan is from before the ground line was measured (so it has to be done again).</summary>
    public static bool IsOld(IReadOnlyCollection<ScannedModel> scanned) => scanned.Count > 0 && scanned.All(s => s.Ground == null);

    /// <summary>Gives the map maker what a scan found: building sizes and the class names of models.</summary>
    public static int Apply(IReadOnlyList<ScannedModel> scanned) => Apply(new ScanResult { Models = scanned.ToList() });

    /// <summary>Gives the map maker everything a scan found: buildings, town things, what stands around buildings, plants.</summary>
    public static int Apply(ScanResult scan)
    {
        DayZModels.ClearMeasured();
        DayZModels.AddMeasured(Models(scan.Models));
        DayZModels.AddProps(Props(scan.Models));
        DayZModels.SetClasses(scan.Models.Select(s => (s.Model, s.Class)));
        DayZModels.SetDressing(scan.Dressing);
        DayZModels.SetPlants(scan.Plants);
        DayZModels.ScannedWorlds = scan.Worlds.ToList();
        DayZModels.OldScan = IsOld(scan.Models);
        return DayZModels.MeasuredCount;
    }

    // ---------------------------------------------------------------- saved results
    public static string SavedPath(string appFolder) => Path.Combine(appFolder, "dayz_buildings.json");

    public static void Save(string appFolder, ScanResult scan)
    {
        Directory.CreateDirectory(appFolder);
        var tmp = SavedPath(appFolder) + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(scan));
        File.Move(tmp, SavedPath(appFolder), overwrite: true);
    }

    public static void Save(string appFolder, IReadOnlyList<ScannedModel> scanned) => Save(appFolder, new ScanResult { Models = scanned.ToList() });

    /// <summary>The saved scan (a scan from before 2.10.2 is a list of buildings only).</summary>
    public static ScanResult LoadAll(string appFolder)
    {
        var p = SavedPath(appFolder);
        if (!File.Exists(p)) return new();
        try
        {
            var text = File.ReadAllText(p);
            if (text.TrimStart().StartsWith('[')) return new ScanResult { Models = JsonSerializer.Deserialize<List<ScannedModel>>(text) ?? new() };
            return JsonSerializer.Deserialize<ScanResult>(text) ?? new();
        }
        catch (JsonException) { return new(); }
    }

    public static List<ScannedModel> Load(string appFolder) => LoadAll(appFolder).Models;

    /// <summary>
    /// The maps the server can be scanned on, from its missions (dayzOffline.chernarusplus, dayzOffline.enoch,
    /// dayzOffline.sakhal...): Chernarus first.
    /// </summary>
    public static List<string> Worlds(string serverDir)
    {
        var dir = Path.Combine(serverDir, "mpmissions");
        if (!Directory.Exists(dir)) return new();
        return Directory.GetDirectories(dir, "dayzOffline.*")
            .Select(d => Path.GetFileName(d)!["dayzOffline.".Length..])
            .Where(w => w.Length > 0 && w.All(c => char.IsLetterOrDigit(c) || c == '_'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(w => w.Equals("chernarusplus", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(w => w, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>A map's name as players know it.</summary>
    public static string WorldTitle(string world) => world.ToLowerInvariant() switch
    {
        "chernarusplus" => "Chernarus", "enoch" => "Livonia", "sakhal" => "Sakhal", "nasdara" => "Nasdara", "takistan" => "Takistan",
        var x => x.Length > 0 ? char.ToUpperInvariant(x[0]) + x[1..] : x,
    };

    // ---------------------------------------------------------------- server set-up
    /// <summary>What one scan put in the server folder (each named for this run only), its start line and the file to wait for.</summary>
    public sealed record Setup(TempItems Items, string Mission, string Profile, string Args, string Output);

    /// <summary>
    /// Writes a scan mission (a copy of the server's Chernarus mission with the scan as its script), a copy of
    /// serverDZ.cfg that uses it and a profile folder, all with names of their own: nothing already in the server folder
    /// is changed or removed.
    /// </summary>
    public static Setup Prepare(string serverDir, string world = "chernarusplus")
    {
        var cfg = Path.Combine(serverDir, "serverDZ.cfg");
        if (!File.Exists(cfg)) throw new FileNotFoundException("serverDZ.cfg was not found in the server folder.", cfg);
        var text = File.ReadAllText(cfg);
        if (ConfigPatcher.GetCfgValue(text, "template") == null) throw new InvalidDataException("serverDZ.cfg has no template line (class Missions → class DayZ).");
        var t = new TempItems();
        var missionName = $"dzaio_scan_{t.Id}.{world}";
        var mission = t.NewFolder(t.EnsureFolder(Path.Combine(serverDir, "mpmissions")), missionName);
        // the server's own mission of that map (so the server finds every file it expects), with the scan as its script
        var vanilla = Path.Combine(serverDir, "mpmissions", "dayzOffline." + world);
        if (Directory.Exists(vanilla)) MissionWriter.CopyMission(vanilla, mission);
        File.WriteAllText(Path.Combine(mission, "init.c"), InitC());
        text = ConfigPatcher.SetCfgValue(text, "template", $"\"{missionName}\"");
        text = ConfigPatcher.SetCfgValue(text, "hostname", "\"DayZ AIO building scan\"");
        text = ConfigPatcher.SetCfgValue(text, "password", $"\"scan{t.Id}\"");
        var config = t.NewFile(serverDir, $"dzaio_scan_{t.Id}.cfg", text);
        var profileName = $"dzaio_scan_{t.Id}";
        var profile = t.NewFolder(serverDir, profileName);
        return new Setup(t, missionName, profile, $"-config={Path.GetFileName(config)} -port={Port} -profiles={profileName} -dologs -freezecheck",
            Path.Combine(profile, OutputFile));
    }
}
