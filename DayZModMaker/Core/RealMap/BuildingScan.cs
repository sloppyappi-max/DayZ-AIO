using System.Globalization;
using System.Text.Json;

namespace DayZModMaker.Core.RealMap;

/// <summary>A building measured in game: its class, model and box (model space, metres).</summary>
public sealed record ScannedModel(string Class, string Model, double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ);

/// <summary>
/// "Scan DayZ buildings": a small server mission (no mods) that makes every Land_ building of the game once, measures
/// it and writes its class, model and size to a file, then stops the server. The map maker then knows hundreds of
/// buildings instead of the few in Bohemia's terrain sample, and their exact class names for loot.
/// </summary>
public static class BuildingScan
{
    public const string Mission = "dzmm_scan.chernarusplus";
    public const string ConfigFile = "dzmm_scan.cfg";
    public const string ProfilesFolder = "dzmm_scan_profiles";
    public const string OutputFile = "dzmm_buildings.txt";
    public const int Port = 2402;

    /// <summary>The mission script (init.c). It writes $profile:dzmm_buildings.txt and ends with a line "END".</summary>
    public static string InitC() => """
        // DayZ Mod Maker: measures DayZ's buildings for the real-world map maker, then stops the server.
        class DZMM_Scan
        {
        	static ref DZMM_Scan s_Scan;
        	ref array<string> m_Names = new array<string>;
        	int m_At;
        	FileHandle m_File;

        	static bool Wanted(string model)
        	{
        		if (!model.Contains("\\structures\\"))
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
        			if (Wanted(model))
        				m_Names.Insert(name);
        		}
        		m_File = OpenFile("$profile:dzmm_buildings.tmp", FileMode.WRITE);
        		if (m_File == 0)
        		{
        			GetGame().RequestExit(1);
        			return;
        		}
        		FPrintln(m_File, "DZMM_BUILDINGS 1 " + m_Names.Count().ToString());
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
        		FPrintln(m_File, "END");
        		CloseFile(m_File);
        		CopyFile("$profile:dzmm_buildings.tmp", "$profile:dzmm_buildings.txt");
        		GetGame().RequestExit(0);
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

    /// <summary>Reads the scan's file. Lines: class|model|min|max[|geoMin|geoMax], or class|model|none.</summary>
    public static List<ScannedModel> Parse(string text)
    {
        var list = new List<ScannedModel>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            var f = line.Split('|');
            if (f.Length < 4 || !f[0].StartsWith("Land_", StringComparison.OrdinalIgnoreCase)) continue;
            if (!Vec(f[2], out var a) || !Vec(f[3], out var b)) continue;
            list.Add(new ScannedModel(f[0], NormModel(f[1]), Math.Min(a[0], b[0]), Math.Min(a[1], b[1]), Math.Min(a[2], b[2]), Math.Max(a[0], b[0]), Math.Max(a[1], b[1]), Math.Max(a[2], b[2])));
        }
        return list;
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

    /// <summary>The scanned buildings worth placing: real buildings of a sensible size, not parts and pieces.</summary>
    public static List<ModelInfo> Models(IEnumerable<ScannedModel> scanned)
    {
        var list = new List<ModelInfo>();
        foreach (var s in scanned.GroupBy(s => s.Model).Select(g => g.First()))
        {
            double sx = s.MaxX - s.MinX, sz = s.MaxZ - s.MinZ, h = s.MaxY - s.MinY;
            var file = Path.GetFileNameWithoutExtension(s.Model.Replace('\\', '/'));
            if (OddParts.Any(file.Contains)) continue;
            if (h < 2.4 || sx * sz < 12 || sx > 160 || sz > 160 || h > 120) continue;
            list.Add(new ModelInfo(s.Model, Math.Round(sx, 2), Math.Round(sz, 2), Math.Round(h, 2), Math.Round(-s.MinY, 2), DayZModels.KindOf(s.Model)));
        }
        return list;
    }

    /// <summary>Gives the map maker what a scan found: building sizes and the class names of models.</summary>
    public static int Apply(IReadOnlyList<ScannedModel> scanned)
    {
        DayZModels.ClearMeasured();
        var models = Models(scanned);
        DayZModels.AddMeasured(models);
        DayZModels.SetClasses(scanned.Select(s => (s.Model, s.Class)));
        return DayZModels.MeasuredCount;
    }

    // ---------------------------------------------------------------- saved results
    public static string SavedPath(string appFolder) => Path.Combine(appFolder, "dayz_buildings.json");

    public static void Save(string appFolder, IReadOnlyList<ScannedModel> scanned)
    {
        Directory.CreateDirectory(appFolder);
        File.WriteAllText(SavedPath(appFolder), JsonSerializer.Serialize(scanned, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static List<ScannedModel> Load(string appFolder)
    {
        var p = SavedPath(appFolder);
        if (!File.Exists(p)) return new();
        try { return JsonSerializer.Deserialize<List<ScannedModel>>(File.ReadAllText(p)) ?? new(); }
        catch (JsonException) { return new(); }
    }

    // ---------------------------------------------------------------- server set-up
    /// <summary>
    /// Writes the scan mission and a copy of serverDZ.cfg that uses it, and removes an old result. Returns the server's
    /// command line and the file to wait for.
    /// </summary>
    public static (string Args, string Output) Prepare(string serverDir)
    {
        var mission = Path.Combine(serverDir, "mpmissions", Mission);
        // the server's own Chernarus mission (so the server finds every file it expects), with the scan as its script
        var vanilla = Path.Combine(serverDir, "mpmissions", MissionWriter.BaseMission);
        if (Directory.Exists(vanilla)) MissionWriter.CopyMission(vanilla, mission);
        else Directory.CreateDirectory(mission);
        File.WriteAllText(Path.Combine(mission, "init.c"), InitC());
        var cfg = Path.Combine(serverDir, "serverDZ.cfg");
        if (!File.Exists(cfg)) throw new FileNotFoundException("serverDZ.cfg was not found in the server folder.", cfg);
        var text = File.ReadAllText(cfg);
        if (ConfigPatcher.GetCfgValue(text, "template") == null) throw new InvalidDataException("serverDZ.cfg has no template line (class Missions → class DayZ).");
        text = ConfigPatcher.SetCfgValue(text, "template", $"\"{Mission}\"");
        text = ConfigPatcher.SetCfgValue(text, "hostname", "\"DayZ Mod Maker building scan\"");
        text = ConfigPatcher.SetCfgValue(text, "password", "\"dzmm-scan\"");
        File.WriteAllText(Path.Combine(serverDir, ConfigFile), text);
        var profiles = Path.Combine(serverDir, ProfilesFolder);
        Directory.CreateDirectory(profiles);
        var output = Path.Combine(profiles, OutputFile);
        if (File.Exists(output)) File.Delete(output);
        return ($"-config={ConfigFile} -port={Port} -profiles={ProfilesFolder} -dologs -freezecheck", output);
    }

    /// <summary>Removes the scan mission and its config again (the results stay in the app's folder).</summary>
    public static void Clean(string serverDir)
    {
        try { Directory.Delete(Path.Combine(serverDir, "mpmissions", Mission), true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        try { File.Delete(Path.Combine(serverDir, ConfigFile)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
