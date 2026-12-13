// Settings in game: the values of a mod's features (welcome text, airdrop timer, safe zones...) as live settings.
// The mod always gets <mod>_Config with the values from the project. With "Settings in game" on, admins can
// change them while the server runs: chat commands (/settings, /get, /set) and, if players have the mod, a window
// (F9 by default). The server checks the admin's Steam64 ID, applies the change at once and saves it in
// profiles\<mod>\settings.json, so it stays after a restart.
(function (root) {
  'use strict';
  const es = (s) => '"' + String(s ?? '').replace(/\\/g, '\\\\').replace(/"/g, '\\"').replace(/\r?\n/g, ' ') + '"';
  const KEYS = [['F9', 'F9'], ['F10', 'F10'], ['F11', 'F11'], ['HOME', 'Home'], ['END', 'End'], ['INSERT', 'Insert'], ['PRIOR', 'Page Up'], ['NEXT', 'Page Down'], ['PAUSE', 'Pause']];
  const keyName = (k) => (KEYS.find((x) => x[0] === k) || KEYS[0])[1];
  const keyCode = (k) => (KEYS.find((x) => x[0] === k) || KEYS[0])[0];
  // DayZ plays a gesture for F1 to F12: the menu key mustn't start one too
  const gestureKey = (k) => /^F\d+$/.test(keyCode(k));

  function hash(s) {
    let h = 11;
    for (const ch of String(s)) h = (h * 31 + ch.charCodeAt(0)) >>> 0;
    return h;
  }
  // two RPC ids per mod, apart from the Test menu's (48230000-48330000)
  function rpcBase(mod) { return 48400000 + (hash(mod) % 50000) * 2; }
  const numLit = (n) => { const v = Number(n); return Number.isFinite(v) ? String(v) : '0'; };

  // ---------------------------------------------------------------- 3_Game: the settings themselves
  // defs: [{ group, key, name, kind: bool|int|float|text|list|choice, def, min, max, help, options }]
  // o: { name, enabled, menu, key, live (bool: the mod has <mod>_Live) }
  function registry(mod, defs, o) {
    const live = o.live;
    let s = `// ${mod}'s settings, with the values from your project in DayZ Mod Maker.
// ${o.enabled ? `Admins can change them while the server runs (${o.menu ? keyName(o.key) + ' or ' : ''}/settings in chat). Changes are saved in profiles\\${mod}\\settings.json.` : 'They don\'t change while the server runs (turn on "Settings in game" in DayZ Mod Maker for that).'}
class ${mod}_Setting
{
	string Group;
	string Key;
	string Name;
	string Kind;
	string Default;
	string Value;
	float Min;
	float Max;
	string Help;
	string Options;

	void ${mod}_Setting(string group, string key, string name, string kind, string def, float min, float max, string help, string options)
	{
		Group = group;
		Key = key;
		Name = name;
		Kind = kind;
		Default = def;
		Value = def;
		Min = min;
		Max = max;
		Help = help;
		Options = options;
	}
}
${o.enabled ? `
// One line of profiles\\${mod}\\settings.json
class ${mod}_SettingsEntry
{
	string Key;
	string Name;
	string Value;
	string Default;
	string Allowed;
}

class ${mod}_SettingsFile
{
	string About;
	ref array<ref ${mod}_SettingsEntry> Settings;

	void ${mod}_SettingsFile()
	{
		Settings = new array<ref ${mod}_SettingsEntry>;
	}
}
` : ''}
class ${mod}_Config
{
${o.enabled ? `	static const string FOLDER = "$profile:${mod}";
	static const string FILE = "$profile:${mod}/settings.json";
	protected static ref ScriptInvoker s_Changed;
` : ''}	protected static ref array<ref ${mod}_Setting> s_All;
	static int s_Version;

	static array<ref ${mod}_Setting> All()
	{
		if (!s_All)
			Defaults();
		return s_All;
	}

	protected static void Add(string group, string key, string name, string kind, string def, float min, float max, string help, string options)
	{
		s_All.Insert(new ${mod}_Setting(group, key, name, kind, def, min, max, help, options));
	}

	// the values from DayZ Mod Maker
	static void Defaults()
	{
		s_All = new array<ref ${mod}_Setting>;
${defs.map((d) => `\t\tAdd(${es(d.group)}, ${es(d.key)}, ${es(d.name)}, ${es(d.kind)}, ${es(d.def)}, ${numLit(d.min)}, ${numLit(d.max)}, ${es(d.help)}, ${es(d.options || '')});\n`).join('')}	}

	static ${mod}_Setting Find(string key)
	{
		foreach (${mod}_Setting s : All())
		{
			if (s.Key == key)
				return s;
		}
		return null;
	}

	static string Get(string key)
	{
		${mod}_Setting s = Find(key);
		if (!s)
			return "";
		return s.Value;
	}

	static int Int(string key)
	{
		string v = Get(key);
		return v.ToInt();
	}

	static float Float(string key)
	{
		string v = Get(key);
		return v.ToFloat();
	}

	static bool Bool(string key)
	{
		return Get(key) == "1";
	}

	// a list setting: the parts between | with the spaces around them taken off
	static array<string> List(string key)
	{
		array<string> parts = new array<string>;
		string v = Get(key);
		v.Split("|", parts);
		array<string> items = new array<string>;
		foreach (string part : parts)
		{
			string item = part.Trim();
			if (item != "")
				items.Insert(item);
		}
		return items;
	}

	// whole numbers in a text setting, for example "30, 15, 5, 1"
	static array<int> Numbers(string key)
	{
		string v = Get(key);
		v.Replace(",", " ");
		array<string> parts = new array<string>;
		v.Split(" ", parts);
		array<int> numbers = new array<int>;
		foreach (string part : parts)
		{
			if (part != "" && part.ToInt() > 0)
				numbers.Insert(part.ToInt());
		}
		return numbers;
	}

	static array<string> Groups()
	{
		array<string> groups = new array<string>;
		foreach (${mod}_Setting s : All())
		{
			if (groups.Find(s.Group) < 0)
				groups.Insert(s.Group);
		}
		return groups;
	}

	// a value the way people read it
	static string ShowValue(${mod}_Setting s, string value)
	{
		if (s.Kind == "bool")
		{
			if (value == "1")
				return "on";
			return "off";
		}
		if (value == "")
			return "(nothing)";
		return value;
	}

	static string Show(${mod}_Setting s)
	{
		return ShowValue(s, s.Value);
	}

	static string Allowed(${mod}_Setting s)
	{
		if (s.Kind == "bool")
			return "on or off";
		if (s.Kind == "int" || s.Kind == "float")
			return "a number from " + s.Min.ToString() + " to " + s.Max.ToString();
		if (s.Kind == "choice")
		{
			string options = s.Options;
			options.Replace("|", ", ");
			return "one of: " + options;
		}
		if (s.Kind == "list")
			return "text, with | between the parts";
		return "any text";
	}

	// what this game was told by the server (no checks: the server did them)
	static void Store(string key, string value)
	{
		${mod}_Setting s = Find(key);
		if (!s)
			return;
		s.Value = value;
		s_Version++;
		Apply(s);
	}

	// switches ("....on") drive ${mod}'s live feature switches
	static void Apply(${mod}_Setting s)
	{
${live ? `		int n = s.Key.Length();
		if (s.Kind == "bool" && n > 3 && s.Key.Substring(n - 3, 3) == ".on")
			${mod}_Live.Set(s.Key.Substring(0, n - 3), s.Value == "1");
` : ''}	}
${o.enabled ? `
	// told when a setting changes on the server ("*" = all of them): MissionServer moves its timers
	static ScriptInvoker Changed()
	{
		if (!s_Changed)
			s_Changed = new ScriptInvoker();
		return s_Changed;
	}

	static bool IsNumber(string v)
	{
		string digits = "0123456789";
		int count = 0;
		int dots = 0;
		for (int i = 0; i < v.Length(); i++)
		{
			string c = v.Get(i);
			if (c == "-" && i == 0)
				continue;
			if (c == ".")
			{
				dots++;
				continue;
			}
			if (!digits.Contains(c))
				return false;
			count++;
		}
		return count > 0 && dots <= 1;
	}

	// a new value made tidy, or problem says what's wrong with it. Numbers outside the range are moved into it.
	static string Clean(${mod}_Setting s, string value, out string problem)
	{
		problem = "";
		string v = value.Trim();
		if (s.Kind == "bool")
		{
			string low = v;
			low.ToLower();
			if (low == "1" || low == "on" || low == "yes" || low == "true")
				return "1";
			if (low == "0" || low == "off" || low == "no" || low == "false")
				return "0";
			problem = s.Name + ": type on or off.";
			return s.Value;
		}
		if (s.Kind == "int" || s.Kind == "float")
		{
			v.Replace(",", ".");
			if (!IsNumber(v))
			{
				problem = s.Name + ": type " + Allowed(s) + ".";
				return s.Value;
			}
			float f = Math.Clamp(v.ToFloat(), s.Min, s.Max);
			if (s.Kind == "int")
			{
				int whole = Math.Round(f);
				return whole.ToString();
			}
			return f.ToString();
		}
		if (s.Kind == "choice")
		{
			array<string> options = new array<string>;
			s.Options.Split("|", options);
			string want = v;
			want.ToLower();
			if (options.Find(want) >= 0)
				return want;
			problem = s.Name + ": pick " + Allowed(s) + ".";
			return s.Value;
		}
		if (v.Length() > 600)
			v = v.Substring(0, 600);
		return v;
	}

	// Checks a new value and uses it at once. Returns "" when it's done, or what's wrong.
	static string Set(string key, string value)
	{
		${mod}_Setting s = Find(key);
		if (!s)
			return "There is no setting called " + key + ".";
		string problem;
		string clean = Clean(s, value, problem);
		if (problem != "")
			return problem;
		s.Value = clean;
		s_Version++;
		Apply(s);
		Save();
		Changed().Invoke(key);
		return "";
	}

	static void ResetAll()
	{
		foreach (${mod}_Setting s : All())
		{
			s.Value = s.Default;
			Apply(s);
		}
		s_Version++;
		Save();
		Changed().Invoke("*");
	}

	// Server start: the values saved in game. One whose value from DayZ Mod Maker has changed since is
	// dropped, so a new value from your project (after a rebuild) always wins.
	static void Load()
	{
		All();
		if (!FileExist(FILE))
		{
			ApplyAll();
			Save();
			return;
		}
		${mod}_SettingsFile data;
		string error;
		if (!JsonFileLoader<${mod}_SettingsFile>.LoadFile(FILE, data, error) || !data || !data.Settings)
		{
			// the file is kept as it is (it's saved again only when a setting changes)
			Print("[${mod}] Settings: could not read " + FILE + " (" + error + "). Using the values from DayZ Mod Maker.");
			ApplyAll();
			return;
		}
		int used = 0;
		foreach (${mod}_SettingsEntry e : data.Settings)
		{
			if (!e)
				continue;
			${mod}_Setting s = Find(e.Key);
			if (!s)
				continue;
			if (e.Default != s.Default)
			{
				Print("[${mod}] Settings: " + e.Key + " changed in DayZ Mod Maker, so the value saved in game is not used.");
				continue;
			}
			string problem;
			string clean = Clean(s, e.Value, problem);
			if (problem != "")
			{
				Print("[${mod}] Settings: " + problem + " Using " + Show(s) + ".");
				continue;
			}
			if (clean != s.Value)
				used++;
			s.Value = clean;
		}
		ApplyAll();
		s_Version++;
		Print("[${mod}] Settings: " + used.ToString() + " changed in game.");
		Save();
	}

	static void ApplyAll()
	{
		foreach (${mod}_Setting s : All())
		{
			Apply(s);
		}
	}

	static void Save()
	{
		if (!GetGame().IsServer())
			return;
		MakeDirectory(FOLDER);
		${mod}_SettingsFile data = new ${mod}_SettingsFile();
		data.About = ${es(`Settings for ${o.name || mod}, made with DayZ Mod Maker. Admins change them in game (${o.menu ? keyName(o.key) + ', or ' : ''}/settings in chat). You can change Value here while the server is stopped. Default is the value from DayZ Mod Maker: when you change it there and rebuild the mod, the new value is used instead of the one here.`)};
		foreach (${mod}_Setting s : All())
		{
			${mod}_SettingsEntry e = new ${mod}_SettingsEntry();
			e.Key = s.Key;
			e.Name = s.Group + ": " + s.Name;
			e.Value = s.Value;
			e.Default = s.Default;
			e.Allowed = Allowed(s);
			data.Settings.Insert(e);
		}
		string error;
		if (!JsonFileLoader<${mod}_SettingsFile>.SaveFile(FILE, data, error))
			Print("[${mod}] Settings: could not save " + FILE + " (" + error + ")");
	}
` : ''}}
`;
    return s;
  }

  // ---------------------------------------------------------------- 4_World: who may change them, chat commands
  // o.sync: players have the mod (for the window, or for other features), so their games learn the values too
  function serverC(mod, o, rpc) {
    const ids = o.ids || [];
    const menu = o.menu;
    const sync = menu || o.sync;
    return `// ${mod}: settings in game. Admins (Steam64 IDs) change them with ${menu ? keyName(o.key) + ' or ' : ''}chat commands:
//   /settings            ${menu ? 'opens the settings window' : 'how it works'}
//   /get                 the groups;  /get welcome  every welcome setting and its value
//   /set name value      changes one, for example /set welcome.seconds 20;  /set name default  puts it back
// More admins: profiles\\${mod}\\admins.txt on the server, one Steam64 ID per line (read at server start).
${sync ? `const int ${mod}_RPC_SET = ${rpc};
const int ${mod}_RPC_GOT = ${rpc + 1};
` : ''}
class ${mod}_SettingsServer
{
	static const string ADMINS = "$profile:${mod}/admins.txt";
	protected static ref array<string> s_Admins;
${sync ? '\tprotected static ref map<string, int> s_Hello;\n' : ''}
	static void Start()
	{
		${mod}_Config.Load();
		LoadAdmins();
		Print("[${mod}] Settings: " + s_Admins.Count().ToString() + " admins can change them in game.");
	}

	static void LoadAdmins()
	{
		s_Admins = new array<string>;
${ids.map((id) => `\t\ts_Admins.Insert(${es(id)});\n`).join('')}		if (!FileExist(ADMINS))
		{
			MakeDirectory("$profile:${mod}");
			FileHandle fw = OpenFile(ADMINS, FileMode.WRITE);
			if (fw != 0)
			{
				FPrintln(fw, "Steam64 IDs of more admins who can change ${mod}'s settings in game, one per line. Anything after the number is a note.");
				FPrintln(fw, "The admins from DayZ Mod Maker can always. Restart the server after changing this file.");
				CloseFile(fw);
			}
			return;
		}
		FileHandle fr = OpenFile(ADMINS, FileMode.READ);
		if (fr == 0)
			return;
		string line;
		while (FGets(fr, line) >= 0)
		{
			string id = FirstId(line);
			if (id != "" && s_Admins.Find(id) < 0)
				s_Admins.Insert(id);
		}
		CloseFile(fr);
	}

	// the first 17-digit number starting 7656119 in a line
	static string FirstId(string line)
	{
		string digits = "0123456789";
		string run = "";
		for (int i = 0; i <= line.Length(); i++)
		{
			string c = "";
			if (i < line.Length())
				c = line.Get(i);
			if (c != "" && digits.Contains(c))
			{
				run = run + c;
				continue;
			}
			if (run.Length() == 17 && run.Substring(0, 7) == "7656119")
				return run;
			run = "";
		}
		return "";
	}

	static bool Allowed(PlayerIdentity identity)
	{
		if (!identity || !s_Admins)
			return false;
		return s_Admins.Find(identity.GetPlainId()) >= 0;
	}

	static void Tell(PlayerBase player, string text)
	{
		if (player)
			NotificationSystem.SendNotificationToPlayerExtended(player, 8, "Settings", text);
	}
${sync ? `
	static void Send(PlayerBase player, string kind, string key, string value)
	{
		if (player && player.GetIdentity())
			GetGame().RPCSingleParam(player, ${mod}_RPC_GOT, new Param3<string, string, string>(kind, key, value), true, player.GetIdentity());
	}

	static void SendAll(PlayerBase player, bool changedOnly)
	{
		foreach (${mod}_Setting s : ${mod}_Config.All())
		{
			if (!changedOnly || s.Value != s.Default)
				Send(player, "val", s.Key, s.Value);
		}
	}

	// a new player: their game learns the values changed in game${menu ? ', and an admin\'s game that the window key is theirs' : ''}
	static void OnConnect(PlayerBase player)
	{
		SendAll(player, true);
${menu ? `		if (Allowed(player.GetIdentity()))
			Send(player, "admin", "", "1");
` : ''}	}

	// from a player's game: "hello" when it gets its character${menu ? ' (anyone), or the settings window\'s commands (admins)' : ''}
	static void Command(PlayerBase player, PlayerIdentity sender, string cmd, string key, string value)
	{
		if (!player || !sender || !player.GetIdentity() || player.GetIdentity().GetId() != sender.GetId())
			return;
		if (cmd == "hello")
		{
			// once every few seconds per player is plenty
			if (!s_Hello)
				s_Hello = new map<string, int>;
			int now = GetGame().GetTime();
			string id = sender.GetId();
			if (s_Hello.Contains(id) && now - s_Hello.Get(id) < 3000)
				return;
			s_Hello.Set(id, now);
			OnConnect(player);
			return;
		}
${menu ? `		if (!Allowed(sender))
		{
			Tell(player, "Only admins can change these settings.");
			return;
		}
		if (cmd == "open")
		{
			SendAll(player, false);
			Send(player, "open", "", "");
			return;
		}
		Send(player, "msg", "", Change(player, cmd, key, value));
` : ''}	}
` : ''}
	// every game learns a new value (key "*": all of them)
	static void Sync(string key)
	{
${sync ? `		array<Man> players = new array<Man>;
		GetGame().GetPlayers(players);
		${mod}_Setting one = ${mod}_Config.Find(key);
		foreach (Man m : players)
		{
			PlayerBase pb = PlayerBase.Cast(m);
			if (!pb)
				continue;
			if (key == "*")
				SendAll(pb, false);
			else if (one)
				Send(pb, "val", one.Key, one.Value);
		}
` : ''}	}

	// set, reset (one back to the value from DayZ Mod Maker) or resetall. Returns what happened.
	static string Change(PlayerBase player, string cmd, string key, string value)
	{
		string who = player.GetIdentity().GetName() + " (" + player.GetIdentity().GetPlainId() + ")";
		if (cmd == "resetall")
		{
			${mod}_Config.ResetAll();
			Print("[${mod}] Settings: " + who + " put every setting back to the value from DayZ Mod Maker.");
			Sync("*");
			return "Every setting is back to the value from DayZ Mod Maker.";
		}
		${mod}_Setting s = ${mod}_Config.Find(key);
		if (!s)
			return "There is no setting called " + key + ". Type /get to see them.";
		string problem;
		if (cmd == "reset")
			problem = ${mod}_Config.Set(key, s.Default);
		else if (cmd == "set")
			problem = ${mod}_Config.Set(key, value);
		else
			return "";
		if (problem != "")
			return problem;
		Print("[${mod}] Settings: " + who + " set " + s.Key + " to " + s.Value);
		Sync(s.Key);
		return s.Group + ", " + s.Name + ": " + ${mod}_Config.Show(s);
	}

	// the first part of each key ("welcome", "airdrop"...)
	static string GroupKeys()
	{
		array<string> seen = new array<string>;
		foreach (${mod}_Setting s : ${mod}_Config.All())
		{
			string g = s.Key;
			int dot = s.Key.IndexOf(".");
			if (dot > 0)
				g = s.Key.Substring(0, dot);
			if (seen.Find(g) < 0)
				seen.Insert(g);
		}
		string text = "";
		foreach (string x : seen)
		{
			if (text != "")
				text = text + ", ";
			text = text + x;
		}
		return text;
	}

	// a chat line without its "/". True when it was a settings command from an admin.
	static bool ChatCommand(PlayerBase player, string line)
	{
		array<string> args = new array<string>;
		line.Split(" ", args);
		for (int i = args.Count() - 1; i >= 0; i--)
		{
			if (args[i] == "")
				args.Remove(i);
		}
		if (args.Count() == 0)
			return false;
		string cmd = args[0];
		cmd.ToLower();
		if (cmd != "settings" && cmd != "set" && cmd != "get")
			return false;
		if (!player || !Allowed(player.GetIdentity()))
			return false;
		if (cmd == "settings")
		{
${menu ? `			SendAll(player, false);
			Send(player, "open", "", "");
` : ''}			Tell(player, ${es(`${menu ? `The window is on ${keyName(o.key)} too. ` : ''}Type /get to see the settings, /set name value to change one.`)});
			return true;
		}
		if (args.Count() < 2)
		{
			if (cmd == "get")
				Tell(player, "Settings: " + GroupKeys() + ". Type /get and one of them, for example /get " + ${mod}_Config.All()[0].Key + ".");
			else
				Tell(player, "Type /set name value, for example /set " + ${mod}_Config.All()[0].Key + " " + ${mod}_Config.All()[0].Value + ". /set name default puts one back.");
			return true;
		}
		string key = args[1];
		key.ToLower();
		if (cmd == "get")
		{
			string list = "";
			foreach (${mod}_Setting s : ${mod}_Config.All())
			{
				if (s.Key != key && s.Key.IndexOf(key + ".") != 0)
					continue;
				if (list != "")
					list = list + ",  ";
				list = list + s.Key + " = " + ${mod}_Config.Show(s);
			}
			if (list == "")
				list = "There is no setting called " + key + ". Type /get to see them.";
			Tell(player, list);
			return true;
		}
		string value = "";
		for (int j = 2; j < args.Count(); j++)
		{
			if (j > 2)
				value = value + " ";
			value = value + args[j];
		}
		string low = value;
		low.ToLower();
		if (low == "default")
			Tell(player, Change(player, "reset", key, ""));
		else
			Tell(player, Change(player, "set", key, value));
		return true;
	}
}
`;
  }

  // Hello: this game got its character (joined, respawned or reconnected). Values from an earlier visit can be
  // stale (scripts stay loaded between servers), so they go back to the mod's own, and the server sends its changes.
  function selectC(mod, menu) {
    return `
	static void Hello(PlayerBase player)
	{
		${mod}_Config.Defaults();
		${mod}_Config.ApplyAll();
${menu ? '\t\ts_Admin = false;\n' : ''}		s_Version++;
		GetGame().RPCSingleParam(player, ${mod}_RPC_SET, new Param3<string, string, string>("hello", "", ""), true);
	}
`;
  }

  // ---------------------------------------------------------------- 4_World: the game side
  // With the window: the values, the key and what the server says. Without (o.menu false): only the values, for
  // features that run in the players' games too (unlimited stamina).
  function clientC(mod, o) {
    const K = keyCode(o.key);
    if (!o.menu) {
      return `// ${mod}: the settings changed in game, as this game learns them from the server.
class ${mod}_SettingsClient
{
	static int s_Version;

	static void Receive(string kind, string key, string value)
	{
		if (kind == "val")
		{
			${mod}_Config.Store(key, value);
			s_Version++;
		}
	}

${selectC(mod, false)}}

modded class PlayerBase
{
	override void OnSelectPlayer()
	{
		super.OnSelectPlayer();
		if (GetInstanceType() == DayZPlayerInstanceType.INSTANCETYPE_CLIENT)
			${mod}_SettingsClient.Hello(this);
	}

	override void OnRPC(PlayerIdentity sender, int rpc_type, ParamsReadContext ctx)
	{
		super.OnRPC(sender, rpc_type, ctx);
		if (rpc_type != ${mod}_RPC_GOT || GetGame().IsServer())
			return;
		Param3<string, string, string> data = new Param3<string, string, string>("", "", "");
		if (ctx.Read(data))
			${mod}_SettingsClient.Receive(data.param1, data.param2, data.param3);
	}
}
`;
    }
    return `// ${mod}: what this game knows about the settings window. ${keyName(o.key)} opens it for admins (the server checks again).
class ${mod}_SettingsClient
{
	static int s_Version;
	static string s_Status = "";
	static bool s_Open;
	static int s_OpenTime;
	static int s_KeyTime;
	// the server said this player is an admin: only then is ${keyName(o.key)} the window's key${gestureKey(o.key) ? ' (everyone else keeps the gesture)' : ''}
	static bool s_Admin;

	static void Receive(string kind, string key, string value)
	{
		if (kind == "val")
		{
			${mod}_Config.Store(key, value);
			s_Version++;
		}
		else if (kind == "admin")
		{
			s_Admin = true;
		}
		else if (kind == "open")
		{
			s_Admin = true;
			s_Open = true;
			s_OpenTime = GetGame().GetTime();
		}
		else if (kind == "msg")
		{
			s_Status = value;
			s_Version++;
		}
	}

	static void Send(string cmd, string key, string value)
	{
		PlayerBase player = PlayerBase.Cast(GetGame().GetPlayer());
		if (player)
			GetGame().RPCSingleParam(player, ${mod}_RPC_SET, new Param3<string, string, string>(cmd, key, value), true);
	}
${selectC(mod, true)}
	// an admin's menu key is down or was just pressed
	static bool KeyDown()
	{
		if (!s_Admin)
			return false;
		if (KeyState(KeyCode.KC_${K}))
			return true;
		return GetGame().GetTime() - s_KeyTime < 600;
	}
}

modded class PlayerBase
{
	override void OnSelectPlayer()
	{
		super.OnSelectPlayer();
		if (GetInstanceType() == DayZPlayerInstanceType.INSTANCETYPE_CLIENT)
			${mod}_SettingsClient.Hello(this);
	}

	override void OnRPC(PlayerIdentity sender, int rpc_type, ParamsReadContext ctx)
	{
		super.OnRPC(sender, rpc_type, ctx);
		if (rpc_type != ${mod}_RPC_SET && rpc_type != ${mod}_RPC_GOT)
			return;
		Param3<string, string, string> data = new Param3<string, string, string>("", "", "");
		if (!ctx.Read(data))
			return;
		if (rpc_type == ${mod}_RPC_SET)
		{
			if (GetGame().IsServer())
				${mod}_SettingsServer.Command(this, sender, data.param1, data.param2, data.param3);
			return;
		}
		if (!GetGame().IsServer())
			${mod}_SettingsClient.Receive(data.param1, data.param2, data.param3);
	}
}
${gestureKey(o.key) ? `
// ${keyName(o.key)} is one of DayZ's gesture keys: it opens the settings window instead
modded class EmoteManager
{
	override bool CanPlayEmoteClientCheck(int id)
	{
		if (id > 0 && ${mod}_SettingsClient.KeyDown())
			return false;
		return super.CanPlayEmoteClientCheck(id);
	}
}
` : ''}`;
  }

  // ---------------------------------------------------------------- 5_Mission: the key and the window
  function menuC(mod, o) {
    const K = keyCode(o.key);
    return `// ${mod}: ${keyName(o.key)} (or /settings in chat) opens the settings window for admins.
modded class MissionGameplay
{
	protected ref ${mod}_SettingsMenu m_${mod}_SettingsMenu;

	override void OnUpdate(float timeslice)
	{
		super.OnUpdate(timeslice);
		${mod}_SettingsUpdate();
	}

	void ${mod}_SettingsUpdate()
	{
		if (!GetGame().GetPlayer() || !${mod}_SettingsClient.s_Admin)
			return;
		UIScriptedMenu top = GetGame().GetUIManager().GetMenu();
		bool mine = top && m_${mod}_SettingsMenu && top == m_${mod}_SettingsMenu;
		if (KeyState(KeyCode.KC_${K}) && !(mine && m_${mod}_SettingsMenu.Typing()))
		{
			ClearKey(KeyCode.KC_${K});
			${mod}_SettingsClient.s_KeyTime = GetGame().GetTime();
			if (mine)
				m_${mod}_SettingsMenu.Close();
			else if (!top)
				${mod}_SettingsClient.Send("open", "", "");
		}
		if (!${mod}_SettingsClient.s_Open)
			return;
		if (GetGame().GetTime() - ${mod}_SettingsClient.s_OpenTime > 5000)
		{
			${mod}_SettingsClient.s_Open = false;
			return;
		}
		if (top)
			return;
		${mod}_SettingsClient.s_Open = false;
		m_${mod}_SettingsMenu = new ${mod}_SettingsMenu();
		GetGame().GetUIManager().ShowScriptedMenu(m_${mod}_SettingsMenu, null);
	}
}

class ${mod}_SettingsMenu extends UIScriptedMenu
{
	protected TextListboxWidget m_Groups;
	protected TextListboxWidget m_List;
	protected EditBoxWidget m_Value;
	protected TextWidget m_Info;
	protected TextWidget m_Status;
	protected Widget m_Toggle;
	protected ref array<string> m_GroupNames;
	protected ref array<string> m_Keys;
	protected int m_Group;
	protected int m_Seen = -1;
	protected string m_SeenStatus = "";
	protected string m_ShownKey = "";
	protected int m_AllTime;

	override Widget Init()
	{
		layoutRoot = GetGame().GetWorkspace().CreateWidgets("${mod}/gui/${mod}_settings.layout");
		m_Groups = TextListboxWidget.Cast(layoutRoot.FindAnyWidget("groups"));
		m_List = TextListboxWidget.Cast(layoutRoot.FindAnyWidget("list"));
		m_Value = EditBoxWidget.Cast(layoutRoot.FindAnyWidget("value"));
		m_Info = TextWidget.Cast(layoutRoot.FindAnyWidget("info"));
		m_Status = TextWidget.Cast(layoutRoot.FindAnyWidget("status"));
		m_Toggle = layoutRoot.FindAnyWidget("togglebtn");
		m_Keys = new array<string>;
		m_GroupNames = ${mod}_Config.Groups();
		foreach (string g : m_GroupNames)
		{
			m_Groups.AddItem(g, null, 0);
		}
		if (m_GroupNames.Count() > 0)
			m_Groups.SelectRow(0);
		m_Seen = ${mod}_SettingsClient.s_Version;
		m_SeenStatus = ${mod}_SettingsClient.s_Status;
		Fill();
		return layoutRoot;
	}

	override void OnShow()
	{
		super.OnShow();
		GetGame().GetMission().PlayerControlDisable(INPUT_EXCLUDE_ALL);
	}

	override void OnHide()
	{
		super.OnHide();
		GetGame().GetMission().PlayerControlEnable(false);
	}

	void SetStatus(string text)
	{
		if (m_Status)
			m_Status.SetText(text);
	}

	// the value box has the keyboard
	bool Typing()
	{
		return m_Value && GetFocus() == m_Value;
	}

	void Fill()
	{
		int row = m_List.GetSelectedRow();
		m_List.ClearItems();
		m_Keys.Clear();
		if (m_Group < 0 || m_Group >= m_GroupNames.Count())
			return;
		string group = m_GroupNames[m_Group];
		foreach (${mod}_Setting s : ${mod}_Config.All())
		{
			if (s.Group != group)
				continue;
			string line = s.Name + ":  " + ${mod}_Config.Show(s);
			int at = m_List.AddItem(line, null, 0);
			// changed in game: amber
			if (s.Value != s.Default)
				m_List.SetItemColor(at, 0, ARGB(255, 255, 196, 90));
			m_Keys.Insert(s.Key);
		}
		if (row < 0 || row >= m_List.GetNumItems())
			row = 0;
		if (m_List.GetNumItems() > 0)
			m_List.SelectRow(row);
		ShowInfo();
	}

	${mod}_Setting Selected()
	{
		int row = m_List.GetSelectedRow();
		if (row < 0 || row >= m_Keys.Count())
			return null;
		return ${mod}_Config.Find(m_Keys[row]);
	}

	void ShowInfo()
	{
		${mod}_Setting s = Selected();
		if (!s)
		{
			m_Info.SetText("");
			m_ShownKey = "";
			m_Toggle.Show(false);
			return;
		}
		string text = s.Group + ": " + s.Name + "\\n\\n" + s.Help;
		text = text + "\\n\\nNow: " + ${mod}_Config.Show(s);
		text = text + "\\nFrom DayZ Mod Maker: " + ${mod}_Config.ShowValue(s, s.Default);
		text = text + "\\nAllowed: " + ${mod}_Config.Allowed(s);
		text = text + "\\n\\nIn chat: /set " + s.Key + " ...";
		m_Info.SetText(text);
		m_Toggle.Show(s.Kind == "bool");
		// a new pick: its value goes in the box. The same one: what's typed stays.
		if (m_ShownKey == s.Key)
			return;
		m_ShownKey = s.Key;
		if (s.Kind == "bool")
			m_Value.SetText(${mod}_Config.Show(s));
		else
			m_Value.SetText(s.Value);
	}

	void PickGroup()
	{
		m_Group = m_Groups.GetSelectedRow();
		m_List.SelectRow(0);
		Fill();
	}

	void Toggle(${mod}_Setting s)
	{
		if (s.Value == "1")
			${mod}_SettingsClient.Send("set", s.Key, "0");
		else
			${mod}_SettingsClient.Send("set", s.Key, "1");
	}

	override bool OnClick(Widget w, int x, int y, int button)
	{
		if (!w)
			return false;
		if (w == m_Groups)
		{
			PickGroup();
			return true;
		}
		if (w == m_List)
		{
			ShowInfo();
			return true;
		}
		string name = w.GetName();
		if (name == "closebtn")
		{
			Close();
			return true;
		}
		if (name == "resetallbtn")
		{
			if (m_AllTime == 0 || GetGame().GetTime() - m_AllTime > 4000)
			{
				m_AllTime = GetGame().GetTime();
				SetStatus("Press again to put every setting back to the value from DayZ Mod Maker.");
				return true;
			}
			m_AllTime = 0;
			${mod}_SettingsClient.Send("resetall", "", "");
			return true;
		}
		${mod}_Setting s = Selected();
		if (!s)
			return false;
		if (name == "setbtn")
		{
			${mod}_SettingsClient.Send("set", s.Key, m_Value.GetText());
			return true;
		}
		if (name == "togglebtn")
		{
			Toggle(s);
			return true;
		}
		if (name == "resetbtn")
		{
			${mod}_SettingsClient.Send("reset", s.Key, "");
			return true;
		}
		return false;
	}

	override bool OnDoubleClick(Widget w, int x, int y, int button)
	{
		if (w != m_List)
			return false;
		${mod}_Setting s = Selected();
		if (s && s.Kind == "bool")
			Toggle(s);
		return true;
	}

	override bool OnItemSelected(Widget w, int x, int y, int row, int column, int oldRow, int oldColumn)
	{
		if (w == m_Groups)
		{
			PickGroup();
			return true;
		}
		if (w == m_List)
		{
			ShowInfo();
			return true;
		}
		return false;
	}

	override void Update(float timeslice)
	{
		super.Update(timeslice);
		if (KeyState(KeyCode.KC_ESCAPE))
		{
			ClearKey(KeyCode.KC_ESCAPE);
			Close();
			return;
		}
		// Enter in the value box: Set
		if ((KeyState(KeyCode.KC_RETURN) || KeyState(KeyCode.KC_NUMPADENTER)) && GetFocus() == m_Value)
		{
			ClearKey(KeyCode.KC_RETURN);
			ClearKey(KeyCode.KC_NUMPADENTER);
			${mod}_Setting s = Selected();
			if (s)
				${mod}_SettingsClient.Send("set", s.Key, m_Value.GetText());
		}
		if (m_SeenStatus != ${mod}_SettingsClient.s_Status)
		{
			m_SeenStatus = ${mod}_SettingsClient.s_Status;
			SetStatus(m_SeenStatus);
		}
		if (m_Seen != ${mod}_SettingsClient.s_Version)
		{
			m_Seen = ${mod}_SettingsClient.s_Version;
			m_ShownKey = "";
			Fill();
		}
	}
}
`;
  }

  // ---------------------------------------------------------------- gui/<mod>_settings.layout
  function layout(mod, title) {
    const U = root.DZTest && root.DZTest.ui;
    if (!U) throw new Error('testmenu.js must load before settingsmenu.js is used');
    const { node, rel, panel, text, multi, button, list, edit } = U;
    const kids = [
      text('title', rel(0.015, 0.015, 0.8, 0.05), 20, title),
      button('closebtn', rel(0.9, 0.015, 0.085, 0.05), 'Close', '0.35 0.12 0.12 1'),
      list('groups', rel(0.015, 0.085, 0.25, 0.69)),
      list('list', rel(0.275, 0.085, 0.4, 0.69)),
      panel('infobg', rel(0.685, 0.085, 0.3, 0.69), '0.02 0.03 0.04 0.9', [multi('info', rel(0.04, 0.025, 0.92, 0.95), 15)]),
      text('value_label', rel(0.015, 0.79, 0.1, 0.055), 16, 'Value'),
      edit('value', rel(0.12, 0.79, 0.555, 0.055)),
      button('setbtn', rel(0.685, 0.79, 0.145, 0.055), 'Set', '0.16 0.32 0.2 1'),
      button('togglebtn', rel(0.84, 0.79, 0.145, 0.055), 'On / off'),
      button('resetbtn', rel(0.015, 0.86, 0.22, 0.055), 'Back to default'),
      button('resetallbtn', rel(0.245, 0.86, 0.3, 0.055), 'Everything back to default', '0.4 0.24 0.08 1'),
      text('hint', rel(0.555, 0.86, 0.43, 0.055), 14, 'Amber = changed in game. Saved on the server.', 'right'),
      text('status', rel(0.015, 0.93, 0.97, 0.05), 16, ''),
    ];
    return node('FrameWidgetClass', mod + '_settings', rel(0, 0, 1, 1), [panel('window', rel(0.14, 0.1, 0.72, 0.8), '0.05 0.06 0.08 0.96', kids)], 0);
  }

  root.DZSettings = { registry, serverC, clientC, menuC, layout, rpcBase, KEYS, keyName, keyCode, gestureKey };
})(typeof window !== 'undefined' ? window : globalThis);
