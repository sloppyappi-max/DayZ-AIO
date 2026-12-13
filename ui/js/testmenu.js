// The in-game Test menu: a separate, test-only mod (@<mod>_Test) loaded next to your mod on your own test server.
// In game press F8: spawn anything, change time and weather, teleport, switch your mod's features on and off,
// reset everything without a restart. A stats overlay shows exact numbers for you and what you look at,
// and a damage log lists every hit. The server checks every command against the allowed Steam64 IDs.
(function (root) {
  'use strict';
  const trim = (s) => String(s ?? '').trim();
  const validCls = (s) => /^[A-Za-z_][A-Za-z0-9_]*$/.test(s);
  const es = (s) => '"' + String(s ?? '').replace(/\\/g, '\\\\').replace(/"/g, '\\"').replace(/\r?\n/g, ' ') + '"';
  const cstr = (s) => '"' + String(s ?? '').replace(/"/g, '""').replace(/\r?\n/g, ' ') + '"';
  const KEY = 'F8';
  const FLY_KEY = 'F7';
  const BUILD_KEY = 'F6';

  function hash(s) {
    let h = 7;
    for (const ch of String(s)) h = (h * 31 + ch.charCodeAt(0)) >>> 0;
    return h;
  }
  // two RPC ids per mod, the same on server and game, unlikely to clash with other mods
  function rpcBase(mod) { return 48230000 + (hash(mod) % 50000) * 2; }
  function testName(mod) { return mod + '_Test'; }

  // ---------------------------------------------------------------- layouts
  // Widget layout text in the format DayZ's .layout files use.
  function node(type, name, props, kids, d) {
    const pad = ' '.repeat(d);
    let s = `${pad}${type} ${name} {\n`;
    for (const [k, v] of props) s += `${pad} ${k} ${v}\n`;
    if (kids && kids.length) s += `${pad} {\n${kids.map((k) => k(d + 2)).join('')}${pad} }\n`;
    return s + `${pad}}\n`;
  }
  const rel = (x, y, w, h) => [['position', `${x} ${y}`], ['size', `${w} ${h}`], ['hexactpos', 0], ['vexactpos', 0], ['hexactsize', 0], ['vexactsize', 0]];
  const exact = (x, y, w, h) => [['position', `${x} ${y}`], ['size', `${w} ${h}`], ['hexactpos', 1], ['vexactpos', 1], ['hexactsize', 1], ['vexactsize', 1]];
  const FONT = '"gui/fonts/sdf_MetronLight24"';
  const textProps = (size, text, align) => [['font', FONT], ['"exact text"', 1], ['"exact text size"', size], ['text', cstr(text)],
    ['"text halign"', align || 'left'], ['"text valign"', 'center']];
  const panel = (name, pos, color, kids, extra) => (d) => node('PanelWidgetClass', name, [...pos, ['color', color], ['style', 'rover_sim_colorable'], ...(extra || [])], kids, d);
  const text = (name, pos, size, label, align, extra) => (d) => node('TextWidgetClass', name, [['ignorepointer', 1], ...pos, ...textProps(size, label, align), ...(extra || [])], null, d);
  const multi = (name, pos, size) => (d) => node('MultilineTextWidgetClass', name, [['ignorepointer', 1], ...pos, ['style', 'DayZNormal'],
    ['font', FONT], ['"exact text"', 1], ['"exact text size"', size], ['text', '""'], ['"text halign"', 'left'], ['"text valign"', 'top'], ['wrap', 1]], null, d);
  const button = (name, pos, label, color, extra) => (d) => node('ButtonWidgetClass', name, [['ignorepointer', 0], ...pos, ...(extra || [])], [
    panel(name + '_bg', [['ignorepointer', 1], ...rel(0, 0, 1, 1)], color || '0.16 0.2 0.27 1'),
    text(name + '_t', rel(0, 0, 1, 1), 16, label, 'center'),
  ], d);
  const list = (name, pos) => (d) => node('TextListboxWidgetClass', name, [...pos, ['style', 'Editor'], ['lines', 20], ['font', FONT], ['"exact text"', 1], ['"exact text size"', 16]], null, d);
  const edit = (name, pos) => (d) => node('EditBoxWidgetClass', name, [...pos, ['text', '""'], ['"exact text"', 1], ['"no focus"', 0], ['font', '"gui/fonts/Metron"'], ['style', 'Editor']], null, d);

  // tab numbers stay the same; ORDER is how they're shown, left to right
  const TABS = ['Spawn', 'Player & world', 'Your mod', 'Reset', 'Stats', 'Damage log', 'Build', 'Edit item', 'Map'];
  const ORDER = [0, 8, 6, 7, 1, 2, 3, 4, 5];
  // the Map tab: where the map sits in the window, its tool buttons (top right, like iZurvive) and the km labels
  const MAP_RECT = rel(0.012, 0.135, 0.976, 0.785);
  const MAP_TOOLS = [['mapzin', '+   Zoom in'], ['mapzout', '-   Zoom out'], ['mapme', 'Centre on me'], ['mapfollow', 'Follow me: on'], ['mapgo', 'Go to the marker'], ['mapclear', 'Remove the marker']];
  const GRID_LABELS = 26;
  function menuLayout(T, title) {
    const kids = [
      text('title', rel(0.012, 0.012, 0.8, 0.045), 20, title),
      button('closebtn', rel(0.93, 0.012, 0.058, 0.045), 'Close', '0.35 0.12 0.12 1'),
      ...ORDER.map((t, slot) => button('tab' + t, rel((0.012 + slot * 0.1088).toFixed(4), 0.07, 0.1035, 0.05), TABS[t])),
      list('cats', rel(0.012, 0.135, 0.17, 0.71)),
      text('search_label', rel(0.19, 0.135, 0.075, 0.045), 16, 'Search'),
      edit('search', rel(0.27, 0.135, 0.37, 0.045)),
      list('list', rel(0.19, 0.19, 0.45, 0.655)),
      panel('infobg', rel(0.65, 0.135, 0.338, 0.71), '0.02 0.03 0.04 0.9', [multi('info', rel(0.03, 0.02, 0.94, 0.96), 15)]),
      ...[0, 1, 2, 3].map((i) => button('btn' + i, rel((0.19 + i * 0.114).toFixed(3), 0.86, 0.108, 0.055), '')),
      button('hudbtn', rel(0.65, 0.86, 0.165, 0.055), 'Stats overlay: on'),
      button('resetbtn', rel(0.823, 0.86, 0.165, 0.055), 'Reset everything', '0.4 0.24 0.08 1'),
      text('status', rel(0.012, 0.93, 0.976, 0.05), 16, ''),
      // the Map tab: DayZ's own map of the terrain you're on, with you on it (hidden on the other tabs)
      (d) => node('MapWidgetClass', 'map', [['visible', 0], ['ignorepointer', 0], ['clipchildren', 1], ...MAP_RECT], null, d),
      // you, the marker, the line between them and the km grid are drawn on this; clicks go through to the map
      (d) => node('CanvasWidgetClass', 'mapdraw', [['visible', 0], ['ignorepointer', 1], ['clipchildren', 1], ...MAP_RECT], null, d),
      // the km numbers along the top and left edges, and the coordinates next to the mouse (placed in pixels each frame)
      (d) => node('FrameWidgetClass', 'mapgrid', [['visible', 0], ['ignorepointer', 1], ['clipchildren', 1], ...MAP_RECT], [
        ...['gx', 'gz'].flatMap((a) => Array.from({ length: GRID_LABELS }, (_, i) =>
          panel(a + i, [['ignorepointer', 1], ...exact(0, 0, 30, 20)], '0.06 0.07 0.09 0.8', [text(a + i + '_t', rel(0, 0, 1, 1), 14, '', 'center')]))),
        panel('mapmouse', [['ignorepointer', 1], ...exact(0, 0, 240, 26)], '0.06 0.07 0.09 0.88', [text('mapmouse_t', rel(0, 0, 1, 1), 15, '', 'center')]),
      ], d),
      ...MAP_TOOLS.map(([n, label], i) => button(n, rel(0.872, (0.18 + i * 0.052).toFixed(3), 0.105, 0.045), label, '0.08 0.1 0.13 0.92', [['visible', 0]])),
      panel('mapbar', rel(0.012, 0.875, 0.976, 0.045), '0 0 0 0.75', [
        text('mapinfo', rel(0.008, 0, 0.64, 1), 15, ''),
        text('maphelp', rel(0.65, 0, 0.343, 1), 14, 'Click: marker   Right-click: remove   Double-click: go there   Drag: move   Wheel: zoom', 'right'),
      ], [['visible', 0], ['ignorepointer', 1]]),
    ];
    return node('FrameWidgetClass', T + '_menu', rel(0, 0, 1, 1), [panel('window', rel(0.05, 0.06, 0.9, 0.88), '0.05 0.06 0.08 0.95', kids)], 0);
  }
  function hudLayout(T) {
    const box = (name, pos, extra) => panel(name + '_bg', [['ignorepointer', 1], ...pos, ...(extra || [])], '0 0 0 0.55', [multi(name + '_text', rel(0.025, 0.045, 0.95, 0.91), 14)]);
    return node('FrameWidgetClass', T + '_hud', [['ignorepointer', 1], ...rel(0, 0, 1, 1)], [
        box('you', exact(10, 10, 420, 250)),
        box('log', exact(10, 270, 640, 170)),
        box('target', exact(10, 110, 440, 360), [['halign', 'right_ref']]),
        box('build', exact(0, 30, 1180, 172), [['halign', 'center_ref'], ['valign', 'bottom_ref']]),
      ], 0);
  }

  // ---------------------------------------------------------------- 4_World: shared data, RPC, hit hooks
  function dataC(T, mod, rpc, live) {
    return `// ${T}: the in-game Test menu for ${mod}, made with DayZ AIO.
// ONLY for your own test server. Never put @${T} on a public server.

const int ${T}_RPC_CMD = ${rpc};
const int ${T}_RPC_DATA = ${rpc + 1};

// What this game has received from the server for the Test menu and the stats overlay.
class ${T}_Data
{
	static string s_You = "";
	static string s_Target = "";
	static string s_Flags = "";
	static string s_Status = "Press ${KEY} for the Test menu.";
	static string s_LookType = "";
	static string s_View = "";
	static int s_FlagsVersion;
	static int s_LogVersion;
	static bool s_Hud = true;
	static bool s_Paused;
	static ref array<string> s_Log;
	static Object s_LookObj;
	static string s_Ghost = "";
	static int s_GhostVersion;
	static string s_Built = "";
	static int s_BuiltVersion;
	static string s_BuildHelp = "";
	static bool s_Building;
	static bool s_BuildModeOff;
	static int s_KeyTime;

	static void Receive(string kind, string text)
	{
		if (kind == "you")
		{
			s_You = text;
		}
		else if (kind == "target")
		{
			s_Target = text;
		}
		else if (kind == "msg")
		{
			s_Status = text;
		}
		else if (kind == "flags")
		{
			s_Flags = text;
			s_FlagsVersion++;
${live ? '\t\t\tApplyFlags(text);\n' : ''}		}
		else if (kind == "log")
		{
			if (!s_Paused)
				AddLog(text);
		}
		else if (kind == "clearlog")
		{
			s_Log = new array<string>;
			s_LogVersion++;
		}
		else if (kind == "ghost")
		{
			s_Ghost = text;
			s_GhostVersion++;
		}
		else if (kind == "buildmode")
		{
			s_BuildModeOff = text == "off";
		}
		else if (kind == "built")
		{
			s_Built = text;
			s_BuiltVersion++;
		}
		else if (kind == "hide" || kind == "clear" || kind == "tex")
			MapChange(kind, text);
	}

	// the server changed the map or an item's looks: do the same in this game
	static void MapChange(string kind, string text)
	{
		array<string> a = new array<string>;
		text.Split("|", a);
		if (kind == "hide" && a.Count() >= 2)
		{
			string at = a[0];
			${T}_World.RemoveAt(P(at), a[1], 0.75, true);
		}
		else if (kind == "clear" && a.Count() >= 3)
		{
			string centre = a[0];
			string radius = a[1];
			${T}_World.Clear(P(centre), radius.ToFloat() / 100, a[2] == "1", true);
		}
		else if (kind == "tex" && a.Count() >= 4)
		{
			string low = a[0];
			string high = a[1];
			string index = a[2];
			EntityAI e = EntityAI.Cast(GetGame().GetObjectByNetworkId(low.ToInt(), high.ToInt()));
			if (e)
				e.SetObjectTexture(index.ToInt(), a[3]);
		}
	}

	// a Test menu key is down or was just pressed. DayZ plays a gesture for each of F1 to F11, so those don't.
	static bool TestKeyDown()
	{
		if (KeyState(KeyCode.KC_${BUILD_KEY}) || KeyState(KeyCode.KC_${FLY_KEY}) || KeyState(KeyCode.KC_${KEY}))
			return true;
		return GetGame().GetTime() - s_KeyTime < 600;
	}

	// positions and angles travel as whole centimetres (hundredths of a degree), so nothing is rounded away
	static string V(vector v)
	{
		int x = Math.Round(v[0] * 100);
		int y = Math.Round(v[1] * 100);
		int z = Math.Round(v[2] * 100);
		return x.ToString() + " " + y.ToString() + " " + z.ToString();
	}

	static vector P(string s)
	{
		array<string> n = new array<string>;
		s.Split(" ", n);
		if (n.Count() < 3)
			return vector.Zero;
		string a = n[0];
		string b = n[1];
		string c = n[2];
		return Vector(a.ToFloat() / 100, b.ToFloat() / 100, c.ToFloat() / 100);
	}

	static void AddLog(string line)
	{
		if (!s_Log)
			s_Log = new array<string>;
		s_Log.Insert(line);
		if (s_Log.Count() > 300)
			s_Log.RemoveOrdered(0);
		s_LogVersion++;
	}
${live ? `
	// "key=1=Label;key=0=Label": some of ${mod}'s features run in the game too, so the game follows the server's switches.
	static void ApplyFlags(string text)
	{
		array<string> items = new array<string>;
		text.Split(";", items);
		foreach (string item : items)
		{
			array<string> parts = new array<string>;
			item.Split("=", parts);
			if (parts.Count() >= 2)
				${mod}_Live.Set(parts[0], parts[1] == "1");
		}
	}
` : ''}
	static void Send(string cmd, string arg)
	{
		PlayerBase player = PlayerBase.Cast(GetGame().GetPlayer());
		if (!player)
			return;
		GetGame().RPCSingleParam(player, ${T}_RPC_CMD, new Param2<string, string>(cmd, arg), true);
	}

	// "hud" (overlay), "full" (Stats tab) or "off": how much the server sends.
	static void SetView(string view)
	{
		if (view == s_View)
			return;
		s_View = view;
		Send("view", view);
	}

	// Where the camera points: the first thing hit within the distance, or the end of the line.
	static vector AimPos(float distance)
	{
		vector from = GetGame().GetCurrentCameraPosition();
		vector to = from + (GetGame().GetCurrentCameraDirection() * distance);
		vector hitPos;
		vector hitDir;
		int comp;
		if (DayZPhysics.RaycastRV(from, to, hitPos, hitDir, comp, null, null, GetGame().GetPlayer()))
			return hitPos;
		return to;
	}

	static string Pos2(vector v)
	{
		float x = v[0];
		float z = v[2];
		return x.ToString() + "|" + z.ToString();
	}
}

modded class PlayerBase
{
	override void OnRPC(PlayerIdentity sender, int rpc_type, ParamsReadContext ctx)
	{
		super.OnRPC(sender, rpc_type, ctx);
		if (rpc_type != ${T}_RPC_CMD && rpc_type != ${T}_RPC_DATA)
			return;
		Param2<string, string> data = new Param2<string, string>("", "");
		if (!ctx.Read(data))
			return;
		if (rpc_type == ${T}_RPC_CMD)
		{
			if (GetGame().IsServer() && ${T}_Server.s_Me)
				${T}_Server.s_Me.Command(this, sender, data.param1, data.param2);
			return;
		}
		if (!GetGame().IsServer())
			${T}_Data.Receive(data.param1, data.param2);
	}

	override void EEHitBy(TotalDamageResult damageResult, int damageType, EntityAI source, int component, string dmgZone, string ammo, vector modelPos, float speedCoef)
	{
		super.EEHitBy(damageResult, damageType, source, component, dmgZone, ammo, modelPos, speedCoef);
		if (GetGame().IsServer() && ${T}_Server.s_Me)
			${T}_Server.s_Me.OnHit(this, damageResult, source, dmgZone, ammo);
	}
}
${['ZombieBase', 'AnimalBase', 'CarScript'].map((c) => `
modded class ${c}
{
	override void EEHitBy(TotalDamageResult damageResult, int damageType, EntityAI source, int component, string dmgZone, string ammo, vector modelPos, float speedCoef)
	{
		super.EEHitBy(damageResult, damageType, source, component, dmgZone, ammo, modelPos, speedCoef);
		if (GetGame().IsServer() && ${T}_Server.s_Me)
			${T}_Server.s_Me.OnHit(this, damageResult, source, dmgZone, ammo);
	}
}
`).join('')}`;
  }

  // ---------------------------------------------------------------- 4_World: the server side
  function serverC(T, mod, info) {
    const ids = info.ownerIds;
    const live = info.live;
    const W = info.weather;
    const cars = info.vehicles;
    return `// ${T}: server side of the Test menu. Runs the menu's commands, sends exact stats and the damage log.
// Only the Steam64 IDs below can use it${ids.length ? '' : ' (none listed: everyone on this server can)'}.
class ${T}_Server
{
	static ref ${T}_Server s_Me;

	protected ref array<string> m_Allowed;
	protected ref map<string, string> m_View;
	protected ref map<string, Object> m_Look;
	protected ref map<string, int> m_LookComp;
	protected ref map<string, vector> m_Back;
	protected ref array<Object> m_Spawned;
	protected ref array<string> m_God;
	protected ref array<string> m_BuildGod;
	protected bool m_DateSaved;
	protected int m_Year;
	protected int m_Month;
	protected int m_Day;
	protected int m_Hour;
	protected int m_Minute;
	protected bool m_Storm;
	protected ref ${T}_Build m_Build;

	void ${T}_Server()
	{
		m_Build = new ${T}_Build();
		m_Allowed = new array<string>;
${ids.map((id) => `\t\tm_Allowed.Insert(${es(id)});\n`).join('')}		m_View = new map<string, string>;
		m_Look = new map<string, Object>;
		m_LookComp = new map<string, int>;
		m_Back = new map<string, vector>;
		m_Spawned = new array<Object>;
		m_God = new array<string>;
		m_BuildGod = new array<string>;
		GetGame().GetCallQueue(CALL_CATEGORY_GAMEPLAY).CallLater(Tick, 500, true);
	}

	bool Allowed(PlayerIdentity identity)
	{
		if (!identity)
			return false;
		if (m_Allowed.Count() == 0)
			return true;
		return m_Allowed.Find(identity.GetPlainId()) >= 0;
	}

	bool IsUser(PlayerBase p)
	{
		return p && p.GetIdentity() && m_View.Contains(p.GetIdentity().GetPlainId());
	}

	void Send(PlayerBase player, string kind, string text)
	{
		if (player && player.GetIdentity())
			GetGame().RPCSingleParam(player, ${T}_RPC_DATA, new Param2<string, string>(kind, text), true, player.GetIdentity());
	}

	void Tell(PlayerBase player, string text)
	{
		Send(player, "msg", text);
	}

	void OnConnect(PlayerBase player, PlayerIdentity identity)
	{
		SendFlags(player);
		// a new body: it can be hurt and isn't flying, whatever the last one was doing
		if (identity)
		{
			m_God.RemoveItem(identity.GetPlainId());
			m_BuildGod.RemoveItem(identity.GetPlainId());
		}
		if (player && Allowed(identity))
		{
			m_View.Set(identity.GetPlainId(), "hud");
			Tell(player, "Test menu ready: press ${KEY}.");
		}
	}

	// ------------------------------------------------ commands from the menu
	void Command(PlayerBase player, PlayerIdentity sender, string cmd, string arg)
	{
		if (!player || !sender || !player.GetIdentity() || player.GetIdentity().GetId() != sender.GetId())
			return;
		// every game copies the map objects removed this session, whoever uses the menu
		if (cmd == "hello" && arg == "game")
			m_Build.OnConnect(this, player);
		if (!Allowed(sender))
		{
			Tell(player, "This Test menu only works for the Steam IDs it was built for.");
			return;
		}
		string id = sender.GetPlainId();
		array<string> a = new array<string>;
		arg.Split("|", a);
		if (cmd == "build")
			m_Build.Command(this, player, a);
		else if (cmd == "edit")
			m_Build.Edit(this, player, a);
		else if (cmd == "hello")
		{
			if (!m_View.Contains(id))
				m_View.Set(id, "hud");
			SendFlags(player);
		}
		else if (cmd == "view")
			m_View.Set(id, arg);
		else if (cmd == "flyvel")
			player.${T}_SetFlyVel(a);
		else if (cmd == "look")
			Look(id, a);
		else if (cmd == "spawn")
			Spawn(player, a);
		else if (cmd == "me")
			Me(player, id, arg);
		else if (cmd == "time")
			SetTime(player, arg);
		else if (cmd == "weather")
			SetWeather(player, arg);
		else if (cmd == "tp")
			Teleport(player, id, a);
		else if (cmd == "target")
			Target(player, id, arg);
		else if (cmd == "area")
			Area(player, arg);
		else if (cmd == "flag")
			Flag(player, a);
		else if (cmd == "run")
			RunModAction(player, arg);
		else if (cmd == "reset")
			Reset(player, id, arg);
	}

	void Look(string id, array<string> a)
	{
		if (a.Count() < 3)
			return;
		string lowText = a[0];
		string highText = a[1];
		string compText = a[2];
		int low = lowText.ToInt();
		int high = highText.ToInt();
		Object obj;
		if (low != 0 || high != 0)
			obj = GetGame().GetObjectByNetworkId(low, high);
		m_Look.Set(id, obj);
		m_LookComp.Set(id, compText.ToInt());
	}

	// "type|hands", "type|inv", "type|ground" or "type|look|x|z"
	void Spawn(PlayerBase player, array<string> a)
	{
		if (a.Count() < 2)
			return;
		string type = a[0];
		string mode = a[1];
		if (!GetGame().ConfigIsExisting("CfgVehicles " + type) && !GetGame().ConfigIsExisting("CfgWeapons " + type) && !GetGame().ConfigIsExisting("CfgMagazines " + type))
		{
			Tell(player, "There's no class called " + type + ".");
			return;
		}
		bool isAI = GetGame().IsKindOf(type, "DZ_LightAI");
		bool isCar = GetGame().IsKindOf(type, "CarScript");
		bool isItem = GetGame().IsKindOf(type, "Inventory_Base") || GetGame().ConfigIsExisting("CfgWeapons " + type) || GetGame().ConfigIsExisting("CfgMagazines " + type);
		EntityAI ent;
		string where = "";
		if (isItem && mode == "hands")
		{
			if (!player.GetItemInHands())
			{
				ent = player.GetHumanInventory().CreateInHands(type);
				where = "in your hands";
			}
		}
		if (!ent && isItem && (mode == "hands" || mode == "inv"))
		{
			ent = player.GetInventory().CreateInInventory(type);
			where = "in your inventory";
		}
		if (!ent)
		{
			vector pos = player.GetPosition() + (player.GetDirection() * 2);
			if (isAI || isCar)
				pos = player.GetPosition() + (player.GetDirection() * 6);
			if (mode == "look" && a.Count() >= 4)
			{
				string xText = a[2];
				string zText = a[3];
				pos = Vector(xText.ToFloat(), 0, zText.ToFloat());
			}
			pos[1] = GetGame().SurfaceY(pos[0], pos[2]);
			int flags = ECE_PLACE_ON_SURFACE;
			if (isAI)
				flags = ECE_PLACE_ON_SURFACE | ECE_INITAI | ECE_EQUIP;
			ent = EntityAI.Cast(GetGame().CreateObjectEx(type, pos, flags));
			where = "on the ground";
			if (mode == "hands" || mode == "inv")
				where = "on the ground (no room)";
		}
		if (!ent)
		{
			Tell(player, "Couldn't spawn " + type + ".");
			return;
		}
		if (isCar)
			FitCar(ent);
		m_Spawned.Insert(ent);
		Tell(player, "Spawned " + ent.GetDisplayName() + " (" + type + ") " + where + ". Reset removes it.");
	}

	// Vehicles from the menu come ready to drive: every part fitted, every fluid full.
	void FitCar(EntityAI car)
	{
		array<string> parts = new array<string>;
		string type = car.GetType();
${cars.map((v, i) => `\t\t${i ? 'else if' : 'if'} (type == ${es(v.type)})\n\t\t{\n${v.parts.map((pt) => `\t\t\tparts.Insert(${es(pt)});\n`).join('')}\t\t}\n`).join('')}		foreach (string part : parts)
		{
			car.GetInventory().CreateAttachment(part);
		}
		Car c = Car.Cast(car);
		if (c)
		{
			c.Fill(CarFluid.FUEL, c.GetFluidCapacity(CarFluid.FUEL));
			c.Fill(CarFluid.OIL, c.GetFluidCapacity(CarFluid.OIL));
			c.Fill(CarFluid.BRAKE, c.GetFluidCapacity(CarFluid.BRAKE));
			c.Fill(CarFluid.COOLANT, c.GetFluidCapacity(CarFluid.COOLANT));
		}
	}

	void Heal(PlayerBase p)
	{
		p.SetHealth("", "", p.GetMaxHealth("", ""));
		p.SetHealth("", "Blood", p.GetMaxHealth("", "Blood"));
		p.SetHealth("", "Shock", p.GetMaxHealth("", "Shock"));
		array<string> zones = new array<string>;
		p.GetDamageZones(zones);
		foreach (string zone : zones)
		{
			p.SetHealth(zone, "Health", p.GetMaxHealth(zone, "Health"));
		}
		if (p.GetStatEnergy())
			p.GetStatEnergy().Set(p.GetStatEnergy().GetMax());
		if (p.GetStatWater())
			p.GetStatWater().Set(p.GetStatWater().GetMax());
		if (p.GetBleedingManagerServer())
			p.GetBleedingManagerServer().RemoveAllSources();
		p.RemoveAllAgents();
		if (p.GetBrokenLegs() != eBrokenLegs.NO_BROKEN_LEGS)
			p.SetBrokenLegs(eBrokenLegs.NO_BROKEN_LEGS);
	}

	void Me(PlayerBase p, string id, string what)
	{
		if (what == "heal")
		{
			Heal(p);
			Tell(p, "Healed: health, blood, shock, every body part, food, water, bleeding, sickness and legs.");
		}
		else if (what == "god")
		{
			bool god = m_God.Find(id) < 0;
			if (god)
				m_God.Insert(id);
			else
				m_God.RemoveItem(id);
			p.SetAllowDamage(!god);
			if (god)
				Tell(p, "God mode on: you can't be hurt.");
			else
				Tell(p, "God mode off: you can be hurt again.");
		}
		else if (what == "buildon")
		{
			// Build mode: flying and god mode on; god mode goes back off at the end only if Build mode turned it on
			if (m_God.Find(id) < 0)
			{
				m_God.Insert(id);
				if (m_BuildGod.Find(id) < 0)
					m_BuildGod.Insert(id);
			}
			p.SetAllowDamage(false);
			if (!p.${T}_FlyWanted())
				p.${T}_SetFly(true);
			Tell(p, "Build mode on: you fly and can't be hurt. Pick something in ${KEY} > Build, ${BUILD_KEY} ends it.");
		}
		else if (what == "buildoff")
		{
			if (m_BuildGod.Find(id) >= 0)
			{
				m_BuildGod.RemoveItem(id);
				m_God.RemoveItem(id);
				p.SetAllowDamage(true);
			}
			if (p.${T}_FlyWanted())
				p.${T}_SetFly(false);
			Tell(p, "Build mode off: you're on the ground below you.");
		}
		else if (what == "fly")
		{
			bool fly = !p.${T}_FlyWanted();
			p.${T}_SetFly(fly);
			if (fly)
				Tell(p, "Fly on: W A S D fly where you look (look up to climb), Shift is fast. ${FLY_KEY} again lands you.");
			else
				Tell(p, "Fly off: you're on the ground below you.");
		}
		else if (what == "bleed")
		{
			if (p.GetBleedingManagerServer())
				p.GetBleedingManagerServer().RemoveAllSources();
			Tell(p, "Bleeding stopped.");
		}
		else if (what == "cure")
		{
			p.RemoveAllAgents();
			Tell(p, "All sickness removed.");
		}
		else if (what == "feed" || what == "starve")
		{
			float share = 1;
			if (what == "starve")
				share = 0.1;
			if (p.GetStatEnergy())
				p.GetStatEnergy().Set(p.GetStatEnergy().GetMax() * share);
			if (p.GetStatWater())
				p.GetStatWater().Set(p.GetStatWater().GetMax() * share);
			if (what == "feed")
				Tell(p, "Food and water full.");
			else
				Tell(p, "Food and water at 10%.");
		}
		else if (what == "hurt")
		{
			p.AddHealth("", "Health", -25);
			Tell(p, "Took 25 health.");
		}
		else if (what == "blood")
		{
			p.AddHealth("", "Blood", -1000);
			Tell(p, "Took 1000 blood.");
		}
		else if (what == "legs")
		{
			if (p.GetBrokenLegs() != eBrokenLegs.NO_BROKEN_LEGS)
				p.SetBrokenLegs(eBrokenLegs.NO_BROKEN_LEGS);
			Tell(p, "Legs fixed.");
		}
		else if (what == "clearinv")
		{
			array<EntityAI> carried = new array<EntityAI>;
			p.GetInventory().EnumerateInventory(InventoryTraversalType.POSTORDER, carried);
			foreach (EntityAI e : carried)
			{
				if (e && e != p)
					GetGame().ObjectDelete(e);
			}
			Tell(p, "Deleted everything you carried.");
		}
		else if (what == "kill")
		{
			p.SetAllowDamage(true);
			m_God.RemoveItem(id);
			p.SetHealth("", "", 0);
		}
	}

	void SaveDate()
	{
		if (m_DateSaved)
			return;
		GetGame().GetWorld().GetDate(m_Year, m_Month, m_Day, m_Hour, m_Minute);
		m_DateSaved = true;
	}

	void RestoreDate()
	{
		if (!m_DateSaved)
			return;
		GetGame().GetWorld().SetDate(m_Year, m_Month, m_Day, m_Hour, m_Minute);
		m_DateSaved = false;
	}

	void SetTime(PlayerBase player, string arg)
	{
		int year;
		int month;
		int day;
		int hour;
		int minute;
		GetGame().GetWorld().GetDate(year, month, day, hour, minute);
		int h = arg.ToInt();
		if (arg == "+1")
			h = (hour + 1) % 24;
		else if (arg == "-1")
			h = (hour + 23) % 24;
		if (h < 0 || h > 23)
		{
			Tell(player, "Pick an hour from 0 to 23.");
			return;
		}
		SaveDate();
		GetGame().GetWorld().SetDate(year, month, day, h, 0);
		Tell(player, "Time set to " + h.ToString() + ":00. Reset puts it back.");
	}

	void SetWeather(PlayerBase player, string kind)
	{
		Weather w = GetGame().GetWeather();
		if (kind == "normal")
		{
			NormalWeather();
			Tell(player, "Weather is back to normal.");
			return;
		}
		if (kind == "freeze")
		{
			w.SetWeatherUpdateFreeze(!w.GetWeatherUpdateFrozen());
			if (w.GetWeatherUpdateFrozen())
				Tell(player, "Weather frozen: it stays as it is now.");
			else
				Tell(player, "Weather unfrozen: it changes on its own again.");
			return;
		}
		float overcast = 0;
		float rain = 0;
		float fog = 0;
		float snow = 0;
		if (kind == "cloudy")
			overcast = 0.5;
		else if (kind == "overcast")
			overcast = 0.8;
		else if (kind == "rain")
		{
			overcast = 0.85;
			rain = 0.5;
		}
		else if (kind == "heavyrain")
		{
			overcast = 1;
			rain = 1;
		}
		else if (kind == "fog")
		{
			overcast = 0.4;
			fog = 0.8;
		}
		else if (kind == "snow")
		{
			overcast = 0.9;
			snow = 0.8;
		}
		w.GetOvercast().SetLimits(0, 1);
		w.GetRain().SetLimits(0, 1);
		w.GetFog().SetLimits(0, 1);
		w.GetOvercast().Set(overcast, 5, 3600);
		w.GetRain().Set(rain, 5, 3600);
		w.GetFog().Set(fog, 5, 3600);
		if (w.GetSnowfall())
		{
			w.GetSnowfall().SetLimits(0, 1);
			w.GetSnowfall().Set(snow, 5, 3600);
		}
		m_Storm = kind == "heavyrain";
		if (m_Storm)
			w.SetStorm(1, 0.7, 20);
		else
			w.SetStorm(0, 1, 120);
		w.SetWeatherUpdateFreeze(true);
		Tell(player, "Weather set (" + kind + "). It stays like this until Normal weather or Reset.");
	}

	void NormalWeather()
	{
		Weather w = GetGame().GetWeather();
		w.SetWeatherUpdateFreeze(false);
		if (m_Storm)
			w.SetStorm(0, 1, 120);
		m_Storm = false;
${W ? `		// ${mod} locks the weather: lock it again the same way
		w.MissionWeather(true);
		w.GetOvercast().SetLimits(${W[0]}, ${W[0]});
		w.GetOvercast().Set(${W[0]}, 5, 0);
		w.GetRain().SetLimits(${W[1]}, ${W[1]});
		w.GetRain().Set(${W[1]}, 5, 0);
		w.GetFog().SetLimits(${W[2]}, ${W[2]});
		w.GetFog().Set(${W[2]}, 5, 0);
` : `		w.GetOvercast().SetLimits(0, 1);
		w.GetRain().SetLimits(0, 1);
		w.GetFog().SetLimits(0, 1);
`}	}

	// "back", "x|z" (on the ground) or "x|y|z"
	void Teleport(PlayerBase player, string id, array<string> a)
	{
		if (player.IsInVehicle())
		{
			Tell(player, "Get out of the vehicle first.");
			return;
		}
		vector pos;
		if (a.Count() == 1 && a[0] == "back")
		{
			if (!m_Back.Contains(id))
			{
				Tell(player, "You haven't teleported yet.");
				return;
			}
			pos = m_Back.Get(id);
		}
		else if (a.Count() >= 2)
		{
			string xText = a[0];
			string zText = a[a.Count() - 1];
			pos = Vector(xText.ToFloat(), 0, zText.ToFloat());
			float ground = GetGame().SurfaceY(pos[0], pos[2]);
			pos[1] = ground;
			if (a.Count() >= 3)
			{
				string yText = a[1];
				float y = yText.ToFloat();
				if (y > ground)
					pos[1] = y;
			}
		}
		else
			return;
		if (pos[0] <= 0 || pos[2] <= 0 || pos[0] > 30000 || pos[2] > 30000)
		{
			Tell(player, "Those coordinates are off the map.");
			return;
		}
		m_Back.Set(id, player.GetPosition());
		player.SetPosition(pos);
		int px = Math.Round(pos[0]);
		int pz = Math.Round(pos[2]);
		Tell(player, "Teleported to " + px.ToString() + " / " + pz.ToString() + ".");
	}

	void Repair(Object obj)
	{
		obj.SetHealth("", "", obj.GetMaxHealth("", ""));
		array<string> zones = new array<string>;
		obj.GetDamageZones(zones);
		foreach (string zone : zones)
		{
			obj.SetHealth(zone, "Health", obj.GetMaxHealth(zone, "Health"));
		}
		EntityAI e = EntityAI.Cast(obj);
		if (e && e.IsInherited(CarScript))
		{
			for (int i = 0; i < e.GetInventory().AttachmentCount(); i++)
			{
				EntityAI part = e.GetInventory().GetAttachmentFromIndex(i);
				if (part)
					part.SetHealth("", "", part.GetMaxHealth("", ""));
			}
		}
	}

	void Target(PlayerBase player, string id, string what)
	{
		Object obj = m_Look.Get(id);
		if (!obj)
		{
			Tell(player, "Look at something first (it must be a loose object, not part of the map).");
			return;
		}
		string name = obj.GetDisplayName() + " (" + obj.GetType() + ")";
		PlayerBase other = PlayerBase.Cast(obj);
		CarScript car = CarScript.Cast(obj);
		ItemBase item = ItemBase.Cast(obj);
		if (what == "delete")
		{
			if (other && other.GetIdentity())
			{
				Tell(player, "That's a player. Players can't be deleted.");
				return;
			}
			GetGame().ObjectDelete(obj);
			Tell(player, "Deleted " + name + ".");
		}
		else if (what == "repair")
		{
			if (other)
				Heal(other);
			else
				Repair(obj);
			Tell(player, "Repaired " + name + ".");
		}
		else if (what == "damage")
		{
			obj.AddHealth("", "", -obj.GetMaxHealth("", "") * 0.25);
			Tell(player, "Took 25% of " + name + "'s health.");
		}
		else if (what == "ruin")
		{
			if (other)
				other.SetAllowDamage(true);
			obj.SetHealth("", "", 0);
			Tell(player, "Ruined " + name + ".");
		}
		else if (what == "fill")
		{
			if (car)
				FitCarFluids(car);
			else if (item && item.GetQuantityMax() > 0)
				item.SetQuantity(item.GetQuantityMax());
			Tell(player, "Filled " + name + ".");
		}
		else if (what == "empty")
		{
			if (car)
			{
				car.LeakAll(CarFluid.FUEL);
				car.LeakAll(CarFluid.COOLANT);
			}
			else if (item && item.GetQuantityMax() > 0)
				item.SetQuantity(0);
			Tell(player, "Emptied " + name + ".");
		}
		else if (what == "engine")
		{
			if (!car)
			{
				Tell(player, "That isn't a vehicle.");
				return;
			}
			if (car.EngineIsOn())
				car.EngineStop();
			else
				car.EngineStart();
			Tell(player, "Engine switched.");
		}
	}

	void FitCarFluids(CarScript c)
	{
		c.Fill(CarFluid.FUEL, c.GetFluidCapacity(CarFluid.FUEL));
		c.Fill(CarFluid.OIL, c.GetFluidCapacity(CarFluid.OIL));
		c.Fill(CarFluid.BRAKE, c.GetFluidCapacity(CarFluid.BRAKE));
		c.Fill(CarFluid.COOLANT, c.GetFluidCapacity(CarFluid.COOLANT));
	}

	void Area(PlayerBase player, string what)
	{
		float radius = 100;
		if (what == "items" || what == "vehicles")
			radius = 30;
		array<Object> found = new array<Object>;
		GetGame().GetObjectsAtPosition(player.GetPosition(), radius, found, null);
		int count = 0;
		foreach (Object o : found)
		{
			if (!o || o == player)
				continue;
			bool remove = false;
			if (what == "infected")
				remove = o.IsInherited(DayZInfected);
			else if (what == "animals")
				remove = o.IsInherited(AnimalBase);
			else if (what == "vehicles")
				remove = o.IsInherited(CarScript);
			else if (what == "items")
			{
				ItemBase loose = ItemBase.Cast(o);
				remove = loose && !loose.GetHierarchyParent();
			}
			else if (what == "bodies")
			{
				EntityAI body = EntityAI.Cast(o);
				PlayerBase corpse = PlayerBase.Cast(o);
				remove = body && !body.IsAlive() && (o.IsInherited(DayZInfected) || o.IsInherited(AnimalBase) || (corpse && !corpse.GetIdentity()));
			}
			if (remove)
			{
				GetGame().ObjectDelete(o);
				count++;
			}
		}
		Tell(player, "Deleted " + count.ToString() + " near you.");
	}

	// ------------------------------------------------ your mod's switches
	void SendFlags(PlayerBase player)
	{
		Send(player, "flags", FlagsText());
	}

	void BroadcastFlags()
	{
		array<Man> players = new array<Man>;
		GetGame().GetPlayers(players);
		foreach (Man m : players)
		{
			SendFlags(PlayerBase.Cast(m));
		}
	}

	string FlagsText()
	{
		string s = "";
${live.map((f) => `\t\ts += ${es(f.key + '=')} + Bit(${mod}_Live.On(${es(f.key)})) + ${es('=' + f.label + ';')};\n`).join('')}		return s;
	}

	static string Bit(bool on)
	{
		if (on)
			return "1";
		return "0";
	}

	void Flag(PlayerBase player, array<string> a)
	{
${live.length ? `		if (a.Count() < 2)
			return;
		string key = a[0];
		bool on = a[1] == "1";
		array<string> keys = {${live.map((f) => es(f.key)).join(', ')}};
		if (key == "all")
		{
			foreach (string k : keys)
			{
				${mod}_Live.Set(k, on);
			}
		}
		else if (keys.Find(key) >= 0)
			${mod}_Live.Set(key, on);
		else
			return;
		BroadcastFlags();
		if (on)
			Tell(player, "Switched on. Takes effect right away.");
		else
			Tell(player, "Switched off. Takes effect right away.");
` : `		Tell(player, "${mod} has no script features to switch.");
`}	}

	// The "Run now" actions call ${mod}'s own MissionServer code, so they're filled in by the 5_Mission part.
	void RunModAction(PlayerBase player, string key)
	{
		Tell(player, "Nothing to run.");
	}

	// ------------------------------------------------ reset
	int DeleteSpawned()
	{
		int count = 0;
		foreach (Object o : m_Spawned)
		{
			if (o)
			{
				GetGame().ObjectDelete(o);
				count++;
			}
		}
		m_Spawned.Clear();
		return count;
	}

	void Reset(PlayerBase player, string id, string what)
	{
		bool all = what == "all";
		string done = "";
		if (all || what == "spawns")
		{
			int removedSpawns = DeleteSpawned();
			done += "Removed " + removedSpawns.ToString() + " spawned things. ";
		}
		if (all || what == "world")
		{
			RestoreDate();
			NormalWeather();
			done += "Time and weather back to normal. ";
		}
		if (all || what == "me")
		{
			Heal(player);
			player.SetAllowDamage(true);
			m_God.RemoveItem(id);
			m_BuildGod.RemoveItem(id);
			if (player.${T}_FlyWanted())
				player.${T}_SetFly(false);
			Send(player, "buildmode", "off");
			done += "You're healed, can be hurt again, aren't flying and Build mode is off. ";
		}
${live.length ? `		if (all || what == "flags")
		{
			${mod}_Live.AllOn();
			BroadcastFlags();
			done += "All of ${mod}'s features are on. ";
		}
` : ''}		if (all)
		{
			m_Back.Remove(id);
			Send(player, "clearlog", "");
		}
		Tell(player, done);
	}

	// ------------------------------------------------ stats
	void Tick()
	{
		if (m_View.Count() == 0)
			return;
		array<Man> players = new array<Man>;
		GetGame().GetPlayers(players);
		foreach (Man m : players)
		{
			PlayerBase p = PlayerBase.Cast(m);
			if (!p || !p.GetIdentity())
				continue;
			string id = p.GetIdentity().GetPlainId();
			if (!m_View.Contains(id))
				continue;
			string view = m_View.Get(id);
			if (view == "off")
				continue;
			bool full = view == "full";
			Send(p, "you", StatsText(p, full));
			Send(p, "target", TargetStats(p, m_Look.Get(id), m_LookComp.Get(id), full));
		}
	}

	static string N(float v)
	{
		float r = Math.Round(v * 10) / 10;
		return r.ToString();
	}

	static string HP(Object o, string zone, string type)
	{
		return N(o.GetHealth(zone, type)) + " / " + N(o.GetMaxHealth(zone, type));
	}

	static string Level(int level)
	{
		if (level == 0)
			return "Pristine";
		if (level == 1)
			return "Worn";
		if (level == 2)
			return "Damaged";
		if (level == 3)
			return "Badly damaged";
		return "Ruined";
	}

	static string OnOff(bool on)
	{
		if (on)
			return "on";
		return "off";
	}

	string Legs(PlayerBase p)
	{
		int legs = p.GetBrokenLegs();
		if (legs == eBrokenLegs.BROKEN_LEGS)
			return "broken";
		if (legs == eBrokenLegs.BROKEN_LEGS_SPLINT)
			return "splinted";
		return "OK";
	}

	string Agents(PlayerBase p)
	{
		string s = "";
		for (int bit = 0; bit < 16; bit++)
		{
			int agent = 1 << bit;
			int count = p.GetSingleAgentCount(agent);
			if (count <= 0)
				continue;
			if (s != "")
				s += ", ";
			s += typename.EnumToString(eAgents, agent) + " " + count.ToString();
		}
		if (s == "")
			return "none";
		return s;
	}

	string Effects(PlayerBase p)
	{
		ModifiersManager mm = p.GetModifiersManager();
		if (!mm || !mm.m_ModifierList)
			return "-";
		string s = "";
		for (int i = 0; i < mm.m_ModifierList.Count(); i++)
		{
			ModifierBase mdf = mm.m_ModifierList.GetElement(i);
			if (!mdf || !mdf.IsActive())
				continue;
			string name = typename.EnumToString(eModifiers, mm.m_ModifierList.GetKey(i));
			name.Replace("MDF_", "");
			if (s != "")
				s += ", ";
			s += name;
		}
		if (s == "")
			return "none";
		return s;
	}

	string Zones(Object o)
	{
		array<string> zones = new array<string>;
		o.GetDamageZones(zones);
		string s = "";
		foreach (string zone : zones)
		{
			s += zone + "  " + HP(o, zone, "Health") + "\\n";
		}
		return s;
	}

	string Ammo(EntityAI e)
	{
		Weapon_Base w = Weapon_Base.Cast(e);
		if (w)
		{
			int muzzle = w.GetCurrentMuzzle();
			string s = "  chamber loaded";
			if (w.IsChamberEmpty(muzzle))
				s = "  chamber empty";
			Magazine mag = w.GetMagazine(muzzle);
			if (mag)
			{
				int inMag = mag.GetAmmoCount();
				int magMax = mag.GetAmmoMax();
				s += "  magazine " + inMag.ToString() + " / " + magMax.ToString();
			}
			return s;
		}
		Magazine m = Magazine.Cast(e);
		if (m)
		{
			int count = m.GetAmmoCount();
			int max = m.GetAmmoMax();
			return "  rounds " + count.ToString() + " / " + max.ToString();
		}
		return "";
	}

	string Hands(PlayerBase p)
	{
		ItemBase item = p.GetItemInHands();
		if (!item)
			return "nothing";
		return item.GetDisplayName() + " (" + item.GetType() + ")  " + HP(item, "", "Health") + Ammo(item);
	}

	string StatsText(PlayerBase p, bool full)
	{
		string s = "";
		if (p.GetIdentity())
			s += p.GetIdentity().GetName() + "\\n";
		s += "Health " + HP(p, "", "Health") + "    Blood " + HP(p, "", "Blood") + "    Shock " + HP(p, "", "Shock") + "\\n";
		string food = "-";
		if (p.GetStatEnergy())
			food = N(p.GetStatEnergy().Get()) + " / " + N(p.GetStatEnergy().GetMax());
		string water = "-";
		if (p.GetStatWater())
			water = N(p.GetStatWater().Get()) + " / " + N(p.GetStatWater().GetMax());
		string stamina = "-";
		if (p.GetStaminaHandler())
			stamina = N(p.GetStaminaHandler().GetStamina()) + " / " + N(p.GetStaminaHandler().GetStaminaCap());
		s += "Food " + food + "    Water " + water + "    Stamina " + stamina + "\\n";
		string heat = "-";
		if (p.GetStatHeatComfort())
			heat = N(p.GetStatHeatComfort().Get());
		string wet = "-";
		if (p.GetStatWet())
		{
			int wetValue = p.GetStatWet().Get();
			wet = wetValue.ToString();
		}
		int bleeding = p.GetBleedingSourceCount();
		s += "Heat comfort " + heat + "    Wet " + wet + "    Bleeding " + bleeding.ToString() + "    Legs " + Legs(p) + "\\n";
		s += "Sick: " + Agents(p) + "    God mode: " + OnOff(!p.GetAllowDamage()) + "    Fly: " + OnOff(p.${T}_IsFlying()) + "\\n";
		s += "In hands: " + Hands(p) + "\\n";
		vector pos = p.GetPosition();
		s += "Position " + N(pos[0]) + " / " + N(pos[2]) + "  height " + N(pos[1]);
		if (!full)
			return s;
		s += "\\n\\nMore";
		if (p.GetStatHeatBuffer())
			s += "\\nHeat buffer " + N(p.GetStatHeatBuffer().Get());
		if (p.GetStatToxicity())
			s += "\\nToxicity " + N(p.GetStatToxicity().Get());
		if (p.GetStatTremor())
			s += "\\nTremor " + N(p.GetStatTremor().Get());
		if (p.GetStatDiet())
			s += "\\nDiet " + N(p.GetStatDiet().Get());
		if (p.GetStatSpecialty())
			s += "\\nSpecialty " + N(p.GetStatSpecialty().Get());
		if (p.GetStatBloodType())
		{
			int bloodType = p.GetStatBloodType().Get();
			string bloodName;
			bool positive;
			s += "\\nBlood type " + BloodTypes.GetBloodTypeName(bloodType, bloodName, positive);
		}
		s += "\\nUnconscious " + OnOff(p.IsUnconscious());
		s += "\\nActive effects: " + Effects(p);
		s += "\\n\\nBody parts\\n" + Zones(p);
		return s;
	}

	string Fluid(CarScript car, CarFluid fluid)
	{
		float cap = car.GetFluidCapacity(fluid);
		return N(car.GetFluidFraction(fluid) * cap) + " / " + N(cap) + " l";
	}

	string Details(EntityAI e, bool full)
	{
		string s = "";
		CarScript car = CarScript.Cast(e);
		if (car)
		{
			string engine = "off";
			if (car.EngineIsOn())
				engine = "on, " + N(car.EngineGetRPM()) + " rpm";
			s += "Engine " + engine + "    Speed " + N(car.GetSpeedometer()) + " km/h\\n";
			s += "Fuel " + Fluid(car, CarFluid.FUEL) + "    Oil " + Fluid(car, CarFluid.OIL) + "\\n";
			s += "Brake fluid " + Fluid(car, CarFluid.BRAKE) + "    Coolant " + Fluid(car, CarFluid.COOLANT) + "\\n";
		}
		ItemBase item = ItemBase.Cast(e);
		if (item)
		{
			int qmax = item.GetQuantityMax();
			if (qmax > 0)
				s += "Quantity " + N(item.GetQuantity()) + " / " + qmax.ToString() + "\\n";
			s += "Temperature " + N(item.GetTemperature()) + " C    Wet " + N(item.GetWet()) + "\\n";
			Edible_Base food = Edible_Base.Cast(item);
			if (food && food.GetFoodStage())
				s += "Food stage " + typename.EnumToString(FoodStageType, food.GetFoodStageType()) + "\\n";
			string ammo = Ammo(item);
			if (ammo != "")
				s += ammo.Trim() + "\\n";
		}
		float life = e.GetLifetime();
		if (life > 0)
			s += "Despawns in " + N(life / 60) + " min\\n";
		int attachments = e.GetInventory().AttachmentCount();
		int cargo = 0;
		if (e.GetInventory().GetCargo())
			cargo = e.GetInventory().GetCargo().GetItemCount();
		if (attachments > 0 || cargo > 0)
			s += "Attachments " + attachments.ToString() + "    Items inside " + cargo.ToString() + "\\n";
		if (full && attachments > 0)
		{
			s += "\\nAttachments\\n";
			for (int i = 0; i < attachments; i++)
			{
				EntityAI att = e.GetInventory().GetAttachmentFromIndex(i);
				if (att)
					s += att.GetDisplayName() + " (" + att.GetType() + ")  " + HP(att, "", "Health") + "\\n";
			}
		}
		return s;
	}

	string TargetStats(PlayerBase viewer, Object obj, int comp, bool full)
	{
		if (!obj)
			return "";
		string s = obj.GetDisplayName() + "  (" + obj.GetType() + ")\\n";
		s += "Distance " + N(vector.Distance(viewer.GetPosition(), obj.GetPosition())) + " m\\n";
		PlayerBase other = PlayerBase.Cast(obj);
		if (other)
			return s + StatsText(other, full);
		s += "Health " + HP(obj, "", "Health") + "  (" + Level(obj.GetHealthLevel("")) + ")";
		if (obj.GetMaxHealth("", "Blood") > 0)
			s += "    Blood " + HP(obj, "", "Blood");
		if (obj.GetMaxHealth("", "Shock") > 0)
			s += "    Shock " + HP(obj, "", "Shock");
		s += "\\n";
		if (comp >= 0)
		{
			string aimed = obj.GetDamageZoneNameByComponentIndex(comp);
			if (aimed != "")
				s += "Aiming at " + aimed + "  " + HP(obj, aimed, "Health") + "\\n";
		}
		EntityAI e = EntityAI.Cast(obj);
		if (e)
		{
			if (!e.IsAlive())
				s += "Dead / ruined\\n";
			s += Details(e, full);
		}
		if (full)
			s += "\\nDamage zones\\n" + Zones(obj);
		return s;
	}

	// ------------------------------------------------ damage log
	static string Two(int v)
	{
		if (v < 10)
			return "0" + v.ToString();
		return v.ToString();
	}

	static string Name(EntityAI e)
	{
		if (!e)
			return "something";
		PlayerBase p = PlayerBase.Cast(e);
		if (p && p.GetIdentity())
			return p.GetIdentity().GetName();
		return e.GetDisplayName() + " (" + e.GetType() + ")";
	}

	void OnHit(EntityAI victim, TotalDamageResult damage, EntityAI source, string zone, string ammo)
	{
		if (!victim || m_View.Count() == 0)
			return;
		PlayerBase attacker;
		if (source)
			attacker = PlayerBase.Cast(source.GetHierarchyRootPlayer());
		PlayerBase hurt = PlayerBase.Cast(victim);
		bool toAttacker = attacker && IsUser(attacker);
		bool toVictim = hurt && hurt != attacker && IsUser(hurt);
		if (!toAttacker && !toVictim)
			return;
		float hp = 0;
		float blood = 0;
		float shock = 0;
		if (damage)
		{
			hp = damage.GetHighestDamage("Health");
			blood = damage.GetHighestDamage("Blood");
			shock = damage.GetHighestDamage("Shock");
		}
		string weapon = "bare hands";
		if (source && source != attacker)
			weapon = source.GetDisplayName();
		vector from = victim.GetPosition();
		if (attacker)
			from = attacker.GetPosition();
		else if (source)
			from = source.GetPosition();
		float dist = vector.Distance(from, victim.GetPosition());
		string part = zone;
		if (part == "")
			part = "body";
		string what = part + " with " + weapon;
		if (ammo != "")
			what += " [" + ammo + "]";
		int h;
		int mi;
		int sec;
		GetHourMinuteSecond(h, mi, sec);
		string clock = Two(h) + ":" + Two(mi) + ":" + Two(sec) + "  ";
		string numbers = ": -" + N(hp) + " health, -" + N(blood) + " blood, -" + N(shock) + " shock, " + N(dist) + " m. Left " + N(victim.GetHealth("", "Health"));
		if (!victim.IsAlive())
			numbers += " (dead)";
		if (toAttacker)
			Send(attacker, "log", clock + "You hit " + Name(victim) + " in " + what + numbers);
		if (toVictim)
		{
			string by = "Something";
			if (attacker)
				by = Name(attacker);
			else if (source)
				by = Name(source);
			Send(hurt, "log", clock + by + " hit you in " + what + numbers);
		}
	}
}
`;
  }

  // ---------------------------------------------------------------- 5_Mission: server hooks and "Run now"
  // a sync juncture id per mod, 150-198: vanilla uses 0-26 and 200, DayZ Expansion 100
  function flyJuncture(mod) { return 150 + (hash(mod) % 49); }

  function flyC(T, mod) {
    return `// ${T}: flying, switched on and off with ${FLY_KEY} or the Test menu (Player & world).
// The server switches it with a sync juncture, so your game and the server start and stop flying on the same frame.
// While flying, W A S D fly where you look (look up to climb, down to dive), Shift is fast. Your game reads the keys
// and the camera (${T}_FlyInput) and sends the speed to the server. The server moves you every frame by setting your
// position, the same way a teleport does, and DayZ brings your game along: since DayZ 1.28 the server corrects any
// movement your game makes by itself in a scripted command, so moving you in the command alone left you stuck.
// The command itself only holds you in the air (no falling, no walking animation).
// Switching it off puts you on the roof, floor, ground or water right below you: no fall damage.
class ${T}_Fly extends HumanCommandScript
{
	static const int JUNCTURE = ${flyJuncture(mod)};

	protected PlayerBase m_Player;
	protected HumanInputController m_Input;
	protected int m_SpeedVar;
	// ${T}_FlyInput: 15 m/s, 70 with Shift
	protected vector m_Start;

	void ${T}_Fly(PlayerBase player)
	{
		m_Player = player;
		m_Input = player.GetInputController();
		m_SpeedVar = player.GetAnimInterface().BindVariableFloat("MovementSpeed");
	}

	override void PreAnimUpdate(float pDt)
	{
		m_Start = m_Player.PhysicsGetPositionWS();
		// stand still in the air, facing where you look
		PreAnim_SetFloat(m_SpeedVar, 0);
		if (m_Input)
			SetHeading(m_Input.GetHeadingAngle());
	}

	override void PrePhysUpdate(float pDt)
	{
		PrePhys_SetTranslation(vector.Zero);
	}

	override bool PostPhysUpdate(float pDt)
	{
		if (!m_Player.${T}_IsFlying())
		{
			PostPhys_SetPosition(LandingSpot(m_Player, m_Start));
			return false;
		}
		// stay where the server last put you
		vector pos = m_Start;
		float lowest = GetGame().SurfaceY(pos[0], pos[2]) + 0.05;
		if (pos[1] < lowest)
			pos[1] = lowest;
		PostPhys_SetPosition(pos);
		return true;
	}

	// where you land: the first roof, floor or ground below, or the sea if that's higher
	static vector LandingSpot(PlayerBase player, vector pos)
	{
		float groundY = GetGame().SurfaceY(pos[0], pos[2]);
		if (GetGame().SurfaceIsSea(pos[0], pos[2]))
			groundY = Math.Max(groundY, GetGame().SurfaceGetSeaLevel());
		vector spot = Vector(pos[0], groundY, pos[2]);
		vector hitPos;
		vector hitDir;
		int hitPart;
		if (pos[1] > groundY + 0.1 && DayZPhysics.RaycastRV(pos + "0 0.5 0", spot, hitPos, hitDir, hitPart, null, null, player, false, false, ObjIntersectGeom))
		{
			if (hitPos[1] > spot[1])
				spot = hitPos;
		}
		return spot;
	}
}

// your game: what W A S D, Shift and the camera ask for while flying, in metres per second; sent to the server when it
// changes (and now and then while you move), so the server moves you the same way
class ${T}_FlyInput
{
	static vector s_Vel;
	protected static vector s_Sent;
	protected static int s_SentAt;

	// a movement key, by its DayZ binding or the plain key
	static float Held(string input, int key)
	{
		if (KeyState(key))
			return 1;
		UAInput ua = GetUApi().GetInputByName(input);
		if (!ua)
			return 0;
		return Math.Clamp(ua.LocalValue(), 0, 1);
	}

	protected static int s_LoggedAt;

	static void Update(PlayerBase player, bool menuOpen)
	{
		vector vel = vector.Zero;
		bool flying = player && player.${T}_IsFlying();
		int t = GetGame().GetTime();
		if (flying && t - s_LoggedAt > 2000)
		{
			// in your game's script log, to see what fly mode reads if it doesn't move you
			s_LoggedAt = t;
			Print("[${T}] fly (game): speed " + s_Vel.ToString() + "  at " + player.GetPosition().ToString() + "  menu open " + menuOpen.ToString());
		}
		if (flying && !menuOpen)
		{
			float ahead = Held("UAMoveForward", KeyCode.KC_W) - Held("UAMoveBack", KeyCode.KC_S);
			float side = Held("UAMoveRight", KeyCode.KC_D) - Held("UAMoveLeft", KeyCode.KC_A);
			if (ahead != 0 || side != 0)
			{
				float mps = 15;
				if (Held("UATurbo", KeyCode.KC_LSHIFT) > 0)
					mps = 70;
				vector look = GetGame().GetCurrentCameraDirection();
				vector right = Vector(look[2], 0, -look[0]);
				right.Normalize();
				vel = (look * ahead) + (right * side);
				vel.Normalize();
				vel = vel * mps;
			}
		}
		s_Vel = vel;
		int now = GetGame().GetTime();
		int since = now - s_SentAt;
		bool changed = vector.Distance(vel, s_Sent) > 0.5;
		bool moving = vel.Length() > 0;
		bool send = false;
		if (changed && since >= 50)
			send = true;
		if (moving && since >= 250)
			send = true;
		if (!send)
			return;
		s_Sent = vel;
		s_SentAt = now;
		${T}_Data.Send("flyvel", vel[0].ToString() + "|" + vel[1].ToString() + "|" + vel[2].ToString());
	}
}

modded class PlayerBase
{
	protected bool m_${T}_Fly;
	protected bool m_${T}_FlyWanted;
	protected vector m_${T}_FlyVel;
	protected int m_${T}_FlyVelAt;
	protected int m_${T}_FlyLogAt;

	// server: the speed the player's game sent ("x|y|z" in m/s), only while flying and never faster than Shift
	void ${T}_SetFlyVel(array<string> a)
	{
		m_${T}_FlyVel = vector.Zero;
		if (!m_${T}_FlyWanted || a.Count() < 3)
			return;
		vector v = Vector(a.Get(0).ToFloat(), a.Get(1).ToFloat(), a.Get(2).ToFloat());
		float len = v.Length();
		if (len > 75)
			v = v * (75 / len);
		m_${T}_FlyVel = v;
		m_${T}_FlyVelAt = GetGame().GetTime();
	}

	// server, every frame: moves a flying player the speed their game last sent, by setting the position (like a
	// teleport, which DayZ sends on to the player's game). Stops if the game stops sending (the window lost focus).
	void ${T}_FlyServerStep(float dt)
	{
		if (!m_${T}_FlyWanted)
			return;
		int now = GetGame().GetTime();
		if (now - m_${T}_FlyLogAt > 2000)
		{
			m_${T}_FlyLogAt = now;
			Print("[${T}] fly (server): flying " + m_${T}_Fly.ToString() + "  speed " + m_${T}_FlyVel.ToString() + "  at " + GetPosition().ToString());
		}
		if (!m_${T}_Fly || IsInVehicle())
			return;
		if (now - m_${T}_FlyVelAt > 1000)
			m_${T}_FlyVel = vector.Zero;
		if (m_${T}_FlyVel.Length() < 0.01)
			return;
		vector pos = GetPosition() + m_${T}_FlyVel * Math.Min(dt, 0.1);
		float lowest = GetGame().SurfaceY(pos[0], pos[2]) + 0.05;
		if (pos[1] < lowest)
			pos[1] = lowest;
		SetPosition(pos);
	}

	bool ${T}_IsFlying()
	{
		return m_${T}_Fly;
	}

	// server: what flying was last switched to
	bool ${T}_FlyWanted()
	{
		return m_${T}_FlyWanted;
	}

	// server only: flying on or off, on the same frame here and in the player's game
	void ${T}_SetFly(bool on)
	{
		m_${T}_FlyWanted = on;
		m_${T}_FlyVel = vector.Zero;
		ScriptJunctureData ctx = new ScriptJunctureData;
		ctx.Write(on);
		SendSyncJuncture(${T}_Fly.JUNCTURE, ctx);
	}

	override void OnSyncJuncture(int pJunctureID, ParamsReadContext pCtx)
	{
		if (pJunctureID == ${T}_Fly.JUNCTURE)
		{
			bool on;
			if (pCtx.Read(on))
				m_${T}_Fly = on;
			return;
		}
		super.OnSyncJuncture(pJunctureID, pCtx);
	}

	// leaving the game while flying: land first, so the server saves you on the ground, not in the air
	override void OnDisconnect()
	{
		if (m_${T}_Fly || m_${T}_FlyWanted)
		{
			m_${T}_Fly = false;
			m_${T}_FlyWanted = false;
			SetPosition(${T}_Fly.LandingSpot(this, GetPosition()));
		}
		super.OnDisconnect();
	}

	// back in the same body before it logged out: land, so your game and the server agree again
	override void OnReconnect()
	{
		super.OnReconnect();
		if (m_${T}_FlyWanted)
			${T}_SetFly(false);
	}

	// starts flying from walking, falling or swimming; other moves (ladders, vehicles, actions) finish first
	override bool ModCommandHandlerInside(float pDt, int pCurrentCommandID, bool pCurrentCommandFinished)
	{
		if (super.ModCommandHandlerInside(pDt, pCurrentCommandID, pCurrentCommandFinished))
			return true;
		if (!m_${T}_Fly)
			return false;
		if (pCurrentCommandID == DayZPlayerConstants.COMMANDID_SCRIPT && ${T}_Fly.Cast(GetCommand_Script()))
			return true;
		if (pCurrentCommandID == DayZPlayerConstants.COMMANDID_MOVE || pCurrentCommandID == DayZPlayerConstants.COMMANDID_FALL || pCurrentCommandID == DayZPlayerConstants.COMMANDID_SWIM)
		{
			StartCommand_Script(new ${T}_Fly(this));
			return true;
		}
		return false;
	}
}

// DayZ plays a gesture for each of F1 to F11. None plays from a Test menu key, in Build mode, or while flying:
// a gesture would stop flying and drop you.
modded class EmoteManager
{
	override bool CanPlayEmoteClientCheck(int id)
	{
		if (id > 0 && (${T}_Data.TestKeyDown() || ${T}_Data.s_Building || (m_Player && m_Player.${T}_IsFlying())))
			return false;
		return super.CanPlayEmoteClientCheck(id);
	}
}
`;
  }

  function missionServerC(T, mod, info) {
    return `// ${T}: starts the Test menu's server side and fills in ${mod}'s "Run now" actions.
modded class MissionServer
{
	override void OnInit()
	{
		super.OnInit();
		${T}_Server.s_Me = new ${T}_ServerMission();
		Print("[${T}] Test menu is on. Never put @${T} on a public server.");
	}

	override void InvokeOnConnect(PlayerBase player, PlayerIdentity identity)
	{
		super.InvokeOnConnect(player, identity);
		if (${T}_Server.s_Me)
			${T}_Server.s_Me.OnConnect(player, identity);
	}

	protected ref array<Man> m_${T}_Men = new array<Man>;

	// flying players move here, every server frame
	override void OnUpdate(float timeslice)
	{
		super.OnUpdate(timeslice);
		m_${T}_Men.Clear();
		GetGame().GetPlayers(m_${T}_Men);
		foreach (Man man : m_${T}_Men)
		{
			PlayerBase pb = PlayerBase.Cast(man);
			if (pb)
				pb.${T}_FlyServerStep(timeslice);
		}
	}
}

class ${T}_ServerMission extends ${T}_Server
{
	override void RunModAction(PlayerBase player, string key)
	{
		MissionServer ms = MissionServer.Cast(GetGame().GetMission());
		if (!ms)
			return;
${info.run.map((r, i) => `\t\t${i ? 'else if' : 'if'} (key == ${es(r.key)})\n\t\t{\n\t\t\tms.${r.code}\n\t\t\tTell(player, ${es('Done: ' + r.label + '.')});\n\t\t}\n`).join('')}${info.run.length ? '\t\telse\n\t' : ''}		Tell(player, "Nothing to run.");
	}
}
`;
  }

  // ---------------------------------------------------------------- 5_Mission: game side (menu, overlay, key)
  function gameplayC(T) {
    return `// ${T}: ${KEY} opens the Test menu. Sends what you look at so the server can send its exact stats.
modded class MissionGameplay
{
	protected ref ${T}_Hud m_${T}_Hud;
	protected ref ${T}_Menu m_${T}_Menu;
	protected float m_${T}_Timer;
	protected string m_${T}_LookKey = "";
	protected bool m_${T}_Hello;

	override void OnUpdate(float timeslice)
	{
		super.OnUpdate(timeslice);
		${T}_OnUpdate(timeslice);
	}

	void ${T}_OnUpdate(float timeslice)
	{
		PlayerBase player = PlayerBase.Cast(GetGame().GetPlayer());
		if (!m_${T}_Hud)
			m_${T}_Hud = new ${T}_Hud();
		if (!player)
		{
			m_${T}_Hud.Update(true);
			return;
		}
		if (!m_${T}_Hello)
		{
			m_${T}_Hello = true;
			${T}_Data.Send("hello", "game");
		}
		if (KeyState(KeyCode.KC_${KEY}))
		{
			ClearKey(KeyCode.KC_${KEY});
			${T}_Data.s_KeyTime = GetGame().GetTime();
			${T}_ToggleMenu();
		}
		if (KeyState(KeyCode.KC_${FLY_KEY}))
		{
			ClearKey(KeyCode.KC_${FLY_KEY});
			${T}_Data.s_KeyTime = GetGame().GetTime();
			if (!GetGame().GetUIManager().GetMenu())
				${T}_Data.Send("me", "fly");
		}
		if (KeyState(KeyCode.KC_${BUILD_KEY}))
		{
			ClearKey(KeyCode.KC_${BUILD_KEY});
			${T}_Data.s_KeyTime = GetGame().GetTime();
			if (!GetGame().GetUIManager().GetMenu())
				${T}_BuildMode.Toggle();
		}
		m_${T}_Timer += timeslice;
		if (m_${T}_Timer >= 0.25)
		{
			m_${T}_Timer = 0;
			${T}_SendLook(player);
		}
		bool menuOpen = GetGame().GetUIManager().GetMenu() != null;
		${T}_FlyInput.Update(player, menuOpen);
		if (!menuOpen)
		{
			if (${T}_Data.s_Hud)
				${T}_Data.SetView("hud");
			else
				${T}_Data.SetView("off");
		}
		${T}_BuildMode.Update(timeslice, menuOpen);
		${T}_Builder.Get().Update(timeslice, menuOpen);
		m_${T}_Hud.Update(menuOpen);
	}

	// leaving the server: the mouse buttons Build mode turned off work again
	override void OnMissionFinish()
	{
		${T}_BuildMode.Off(false);
		super.OnMissionFinish();
	}

	void ${T}_ToggleMenu()
	{
		UIScriptedMenu top = GetGame().GetUIManager().GetMenu();
		if (top && m_${T}_Menu && top == m_${T}_Menu)
		{
			m_${T}_Menu.Close();
			return;
		}
		if (top)
			return;
		m_${T}_Menu = new ${T}_Menu();
		GetGame().GetUIManager().ShowScriptedMenu(m_${T}_Menu, null);
	}

	void ${T}_SendLook(PlayerBase player)
	{
		vector from = GetGame().GetCurrentCameraPosition();
		vector to = from + (GetGame().GetCurrentCameraDirection() * 80);
		vector hitPos;
		vector hitDir;
		int comp = -1;
		set<Object> hits = new set<Object>;
		Object target;
		if (DayZPhysics.RaycastRV(from, to, hitPos, hitDir, comp, hits, null, player, false, false, ObjIntersectView, 0.05))
		{
			for (int i = 0; i < hits.Count(); i++)
			{
				Object o = hits.Get(i);
				if (!o || o == player || o == ${T}_Builder.Get().Ghost())
					continue;
				EntityAI ent = EntityAI.Cast(o);
				if (ent && ent.GetHierarchyRootPlayer() == player)
					continue;
				target = o;
				break;
			}
		}
		int low = 0;
		int high = 0;
		string type = "";
		if (target)
		{
			target.GetNetworkID(low, high);
			type = target.GetType();
			if (type == "")
				type = ${T}_World.Label(target.GetShapeName());
		}
		${T}_Data.s_LookType = type;
		${T}_Data.s_LookObj = target;
		string key = low.ToString() + "|" + high.ToString() + "|" + comp.ToString();
		if (key == m_${T}_LookKey)
			return;
		m_${T}_LookKey = key;
		${T}_Data.Send("look", key);
	}
}

// The stats overlay: you (top left), what you look at (top right), the last hits (left).
class ${T}_Hud
{
	protected Widget m_Root;
	protected Widget m_TargetBox;
	protected TextWidget m_You;
	protected TextWidget m_Target;
	protected TextWidget m_Log;
	protected Widget m_BuildBox;
	protected TextWidget m_Build;
	protected int m_LogVersion = -1;

	void ${T}_Hud()
	{
		m_Root = GetGame().GetWorkspace().CreateWidgets("${T}/gui/${T}_hud.layout");
		if (!m_Root)
			return;
		m_TargetBox = m_Root.FindAnyWidget("target_bg");
		m_You = TextWidget.Cast(m_Root.FindAnyWidget("you_text"));
		m_Target = TextWidget.Cast(m_Root.FindAnyWidget("target_text"));
		m_Log = TextWidget.Cast(m_Root.FindAnyWidget("log_text"));
		m_BuildBox = m_Root.FindAnyWidget("build_bg");
		m_Build = TextWidget.Cast(m_Root.FindAnyWidget("build_text"));
	}

	void ~${T}_Hud()
	{
		if (m_Root)
			m_Root.Unlink();
	}

	void Update(bool hidden)
	{
		if (!m_Root)
			return;
		// the building keys show even with the stats overlay off
		string help = ${T}_Data.s_BuildHelp;
		bool building = help != "" && !hidden;
		bool show = ${T}_Data.s_Hud && !hidden;
		m_Root.Show(show || building);
		if (m_BuildBox)
			m_BuildBox.Show(building);
		if (m_Build && building)
			m_Build.SetText(help);
		Widget youBox = m_Root.FindAnyWidget("you_bg");
		Widget logBox = m_Root.FindAnyWidget("log_bg");
		if (youBox)
			youBox.Show(show);
		if (logBox)
			logBox.Show(show);
		if (!show)
		{
			if (m_TargetBox)
				m_TargetBox.Show(false);
			return;
		}
		if (m_You)
			m_You.SetText("YOU   (${KEY}: Test menu)\\n" + ${T}_Data.s_You);
		string target = ${T}_Data.s_Target;
		if (target == "" && ${T}_Data.s_LookType != "")
			target = ${T}_Data.s_LookType + "\\nPart of the map: no live stats.";
		if (m_TargetBox)
			m_TargetBox.Show(target != "");
		if (m_Target)
			m_Target.SetText("LOOKING AT\\n" + target);
		if (m_Log && m_LogVersion != ${T}_Data.s_LogVersion)
		{
			m_LogVersion = ${T}_Data.s_LogVersion;
			string text = "LAST HITS\\n";
			if (${T}_Data.s_Log)
			{
				int first = ${T}_Data.s_Log.Count() - 6;
				if (first < 0)
					first = 0;
				for (int i = ${T}_Data.s_Log.Count() - 1; i >= first; i--)
				{
					text += ${T}_Data.s_Log[i] + "\\n";
				}
			}
			m_Log.SetText(text);
		}
	}
}
`;
  }

  const CATS = [['Your mod', 'Weapons', 'Magazines & ammo', 'Clothing', 'Food & drink', 'Items & tools', 'Vehicles', 'Infected', 'Animals', 'Buildings & objects', 'Everything'],
    ['Me', 'Time', 'Weather', 'Teleport', 'What I look at', 'Area'], ['Features', 'Run now'], ['Reset'], ['Me', 'What I look at'], ['All hits', 'Hits I dealt', 'Hits I took']];
  function menuC(T, mod, info) {
    const items = info.items.filter(validCls);
    const runRows = info.run.map((r) => `\t\t\t\tAddRow(${es(r.label)}, ${es('run|' + r.key)});\n`).join('');
    const places = info.places.map((pl) => `\t\t\t\tAddRow(${es('Go to ' + pl.name)}, ${es(`tp|${pl.x}|${pl.z}`)});\n`).join('');
    return `// ${T}: the Test menu window and the list of everything you can spawn.

// Every public (scope 2) item, weapon, vehicle and creature in the game's config, sorted into the Spawn categories.
class ${T}_Catalog
{
	static ref array<string> s_Class;
	static ref array<string> s_Label;
	static ref array<string> s_Search;
	static ref array<int> s_Cat;
	static ref array<int> s_Build;

	static void Build()
	{
		if (s_Class)
			return;
		s_Class = new array<string>;
		s_Label = new array<string>;
		s_Search = new array<string>;
		s_Cat = new array<int>;
		s_Build = new array<int>;
		Add("CfgWeapons", 1);
		Add("CfgMagazines", 2);
		Add("CfgVehicles", -1);
	}

	static void Add(string root, int cat)
	{
		int count = GetGame().ConfigGetChildrenCount(root);
		for (int i = 0; i < count; i++)
		{
			string cls;
			GetGame().ConfigGetChildName(root, i, cls);
			string path = root + " " + cls;
			int scope = GetGame().ConfigGetInt(path + " scope");
			if (scope < 1)
				continue;
			int c = cat;
			if (c < 0)
				c = Kind(path);
			if (c < 0)
				continue;
			// buildings and map objects are often scope 1; items need scope 2 to be spawnable
			string model = "";
			GetGame().ConfigGetText(path + " model", model);
			if (scope < 2 && (c != 9 || model == ""))
				continue;
			string name = "";
			GetGame().ConfigGetText(path + " displayName", name);
			if (name == "")
				name = cls;
			string lowModel = model;
			lowModel.ToLower();
			string where = "";
			if (lowModel.Contains("_bliss") || lowModel.Contains("enoch"))
				where = "   [Livonia]";
			else if (lowModel.Contains("_sakhal"))
				where = "   [Sakhal]";
			string search = name + " " + cls + where;
			search.ToLower();
			s_Class.Insert(cls);
			s_Label.Insert(name + "   (" + cls + ")" + where);
			s_Search.Insert(search);
			s_Cat.Insert(c);
			s_Build.Insert(Group(c, cls));
		}
	}

	// Build tab groups for buildings and objects: 1 bunkers & military, 2 buildings, 3 walls & fences, 4 wrecks, 5 other
	static int Group(int c, string cls)
	{
		if (c != 9)
			return 0;
		string low = cls;
		low.ToLower();
		array<string> military = {"bunker", "underground", "pillbox", "dugout", "trench", "mil_", "military", "hbarrier", "tank", "sandbag", "camonet", "guardhouse", "watchtower", "barracks"};
		foreach (string m : military)
		{
			if (low.Contains(m))
				return 1;
		}
		if (low.Contains("wreck"))
			return 4;
		if (low.Contains("wall") || low.Contains("fence") || low.Contains("gate"))
			return 3;
		if (low.IndexOf("land_") == 0)
			return 2;
		return 5;
	}

	// 3 clothing, 4 food & drink, 5 items & tools, 6 vehicles, 7 infected, 8 animals, 9 buildings & objects, -1 skip
	static int Kind(string path)
	{
		TStringArray parents = new TStringArray;
		GetGame().ConfigGetFullPath(path, parents);
		foreach (string parent : parents)
		{
			string p = parent;
			p.ToLower();
			if (p == "survivorbase")
				return -1;
			if (p == "zombiebase")
				return 7;
			if (p == "animalbase")
				return 8;
			if (p == "carscript")
				return 6;
			if (p == "clothing_base")
				return 3;
			if (p == "edible_base" || p == "bottle_base")
				return 4;
			if (p == "inventory_base")
				return 5;
		}
		return 9;
	}
}

class ${T}_Menu extends UIScriptedMenu
{
	protected TextListboxWidget m_Cats;
	protected TextListboxWidget m_List;
	protected EditBoxWidget m_Search;
	protected TextWidget m_SearchLabel;
	protected TextWidget m_Info;
	protected TextWidget m_Status;
	protected ref array<string> m_Rows;
	protected int m_Tab;
	protected int m_Cat;
	protected float m_Refresh;
	protected int m_SeenLog = -1;
	protected int m_SeenFlags = -1;
	protected string m_SeenStatus = "";
	protected string m_SeenStats = "";
	protected int m_SeenBuilt = -1;
	// the Map tab
	protected MapWidget m_Map;
	protected CanvasWidget m_MapDraw;
	protected Widget m_MapGrid;
	protected Widget m_MapBar;
	protected Widget m_MapMouse;
	protected TextWidget m_MapInfo;
	protected Widget m_InfoBg;
	protected ref array<Widget> m_GX;
	protected ref array<Widget> m_GZ;
	protected ref array<Widget> m_MapTools;
	// kept while the game runs, so the map opens as you left it
	static vector s_Mark;
	static bool s_HasMark;
	static float s_MapScale;
	static bool s_Follow = true;
	protected bool m_LeftWas;
	protected bool m_RightWas;
	protected bool m_DownInside;
	protected bool m_Dragged;
	protected int m_DownX;
	protected int m_DownY;
	// the tab the menu was on when it closed: it opens there again
	static int s_LastTab;

	override Widget Init()
	{
		layoutRoot = GetGame().GetWorkspace().CreateWidgets("${T}/gui/${T}_menu.layout");
		m_Cats = TextListboxWidget.Cast(layoutRoot.FindAnyWidget("cats"));
		m_List = TextListboxWidget.Cast(layoutRoot.FindAnyWidget("list"));
		m_Search = EditBoxWidget.Cast(layoutRoot.FindAnyWidget("search"));
		m_SearchLabel = TextWidget.Cast(layoutRoot.FindAnyWidget("search_label"));
		m_Info = TextWidget.Cast(layoutRoot.FindAnyWidget("info"));
		m_Status = TextWidget.Cast(layoutRoot.FindAnyWidget("status"));
		m_Map = MapWidget.Cast(layoutRoot.FindAnyWidget("map"));
		m_MapInfo = TextWidget.Cast(layoutRoot.FindAnyWidget("mapinfo"));
		m_MapDraw = CanvasWidget.Cast(layoutRoot.FindAnyWidget("mapdraw"));
		m_MapGrid = layoutRoot.FindAnyWidget("mapgrid");
		m_MapBar = layoutRoot.FindAnyWidget("mapbar");
		m_MapMouse = layoutRoot.FindAnyWidget("mapmouse");
		m_GX = new array<Widget>;
		m_GZ = new array<Widget>;
		for (int g = 0; g < ${GRID_LABELS}; g++)
		{
			m_GX.Insert(layoutRoot.FindAnyWidget("gx" + g.ToString()));
			m_GZ.Insert(layoutRoot.FindAnyWidget("gz" + g.ToString()));
		}
		m_MapTools = new array<Widget>;
${MAP_TOOLS.map(([n]) => `\t\tm_MapTools.Insert(layoutRoot.FindAnyWidget(${es(n)}));\n`).join('')}
		m_InfoBg = layoutRoot.FindAnyWidget("infobg");
		m_Rows = new array<string>;
		${T}_Catalog.Build();
		${T}_Data.Send("hello", "menu");
		ShowTab(s_LastTab);
		HudLabel();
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

	void Label(string widget, string text)
	{
		TextWidget t = TextWidget.Cast(layoutRoot.FindAnyWidget(widget));
		if (t)
			t.SetText(text);
	}

	void Buttons(string b0, string b1, string b2, string b3)
	{
		SetButton(0, b0);
		SetButton(1, b1);
		SetButton(2, b2);
		SetButton(3, b3);
	}

	void SetButton(int index, string label)
	{
		Widget b = layoutRoot.FindAnyWidget("btn" + index.ToString());
		if (b)
			b.Show(label != "");
		Label("btn" + index.ToString() + "_t", label);
	}

	void HudLabel()
	{
		if (${T}_Data.s_Hud)
			Label("hudbtn_t", "Stats overlay: on");
		else
			Label("hudbtn_t", "Stats overlay: off");
	}

	void Info(string text)
	{
		if (m_Info)
			m_Info.SetText(text);
	}

	void AddRow(string label, string value)
	{
		m_List.AddItem(label, null, 0);
		m_Rows.Insert(value);
	}

	int RowCount()
	{
		return m_Rows.Count();
	}

	void AddModItem(string cls)
	{
		int i = ${T}_Catalog.s_Class.Find(cls);
		if (i >= 0)
			AddRow(${T}_Catalog.s_Label[i], cls);
		else
			AddRow(cls, cls);
	}

	void ShowTab(int tab)
	{
		m_Tab = tab;
		s_LastTab = tab;
		m_Cat = 0;
		bool onMap = tab == 8;
		m_Cats.Show(!onMap);
		m_List.Show(!onMap);
		if (m_InfoBg)
			m_InfoBg.Show(!onMap);
		if (m_Map)
			m_Map.Show(onMap);
		if (m_MapDraw)
			m_MapDraw.Show(onMap);
		if (m_MapGrid)
			m_MapGrid.Show(onMap);
		if (m_MapBar)
			m_MapBar.Show(onMap);
		foreach (Widget tool : m_MapTools)
		{
			if (tool)
				tool.Show(onMap);
		}
		Widget hudb = layoutRoot.FindAnyWidget("hudbtn");
		if (hudb)
			hudb.Show(!onMap);
		Widget resetb = layoutRoot.FindAnyWidget("resetbtn");
		if (resetb)
			resetb.Show(!onMap);
		if (!onMap && m_Map)
			s_MapScale = m_Map.GetScale();
		if (onMap)
			OpenMap();
		for (int i = 0; i < 9; i++)
		{
			Widget bg = layoutRoot.FindAnyWidget("tab" + i.ToString() + "_bg");
			if (!bg)
				continue;
			if (i == tab)
				bg.SetColor(ARGB(255, 52, 92, 150));
			else
				bg.SetColor(ARGB(255, 41, 51, 69));
		}
		m_Cats.ClearItems();
${CATS.map((list, t) => list.map((c) => `\t\tif (tab == ${t})\n\t\t\tm_Cats.AddItem(${es(c)}, null, 0);\n`).join('')).join('')}		if (tab == 6)
			${T}_BuildTab.Cats(m_Cats);
		if (tab == 7)
		{
			${T}_EditTab.Cats(m_Cats);
			${T}_EditTab.Target(false);
		}
		m_Cats.SelectRow(0);
		bool search = tab == 0 || tab == 1 || tab == 5 || tab == 6 || tab == 7;
		m_Search.Show(search);
		m_SearchLabel.Show(search);
		if (tab == 1 || tab == 7)
			m_SearchLabel.SetText("Value");
		else
			m_SearchLabel.SetText("Search");
		m_Search.SetText("");
		if (tab == 6)
		{
			Buttons("Build it", "Move what I look at", "Delete what I look at", "Undo");
			${T}_Data.Send("build", "list");
		}
		else if (tab == 7)
			Buttons("Use it / Change it", "Use what I look at", "Use what's in my hands", "");
		else if (tab == 0)
			Buttons("In hands", "In inventory", "On the ground", "Where I look");
		else if (tab == 1 || tab == 3)
			Buttons("Do it", "", "", "");
		else if (tab == 2)
			Buttons("Switch on / off", "All on", "All off", "");
		else if (tab == 4)
			Buttons("Copy", "", "", "");
		else if (tab == 8)
		{
			Buttons("", "", "", "");
			MapButtons();
		}
		else if (${T}_Data.s_Paused)
			Buttons("Clear", "Resume", "Copy", "");
		else
			Buttons("Clear", "Pause", "Copy", "");
		Fill();
	}

	void Fill()
	{
		m_List.ClearItems();
		m_Rows.Clear();
		m_SeenStats = "";
		string q = m_Search.GetText();
		q.ToLower();
		if (m_Tab == 6)
		{
			m_SeenBuilt = ${T}_Data.s_BuiltVersion;
			${T}_BuildTab.Fill(this, m_Cat, q);
			return;
		}
		if (m_Tab == 8)
			return;
		if (m_Tab == 7)
		{
			${T}_EditTab.Fill(this, m_Cat, q);
			return;
		}
		if (m_Tab == 0)
		{
			if (m_Cat == 0)
			{
${items.length ? items.map((c) => `\t\t\t\tAddModItem(${es(c)});\n`).join('') : '\t\t\t\tInfo("Your mod has no new items. Pick a category on the left.");\n'}				return;
			}
			if (m_Cat == 10 && q == "")
			{
				Info("Type in Search to find anything in the game.");
				return;
			}
			for (int i = 0; i < ${T}_Catalog.s_Class.Count(); i++)
			{
				if (m_Cat != 10 && ${T}_Catalog.s_Cat[i] != m_Cat)
					continue;
				string s = ${T}_Catalog.s_Search[i];
				if (q != "" && !s.Contains(q))
					continue;
				AddRow(${T}_Catalog.s_Label[i], ${T}_Catalog.s_Class[i]);
				if (m_Rows.Count() >= 500)
					break;
			}
			int shown = m_Rows.Count();
			Info("Pick something, then a button below. Double-click puts it in your hands (or on the ground).\\n\\nEverything in the game's files is here, also what's normally only on Livonia or Sakhal.\\n\\nVehicles come with every part and full fluids. Infected and animals appear in front of you.\\n\\nReset deletes everything you spawned.\\n\\nShowing " + shown.ToString() + " (at most 500: type to narrow it down).");
			return;
		}
		if (m_Tab == 1)
		{
			if (m_Cat == 0)
			{
				AddRow("Heal fully (health, blood, shock, food, water, bleeding, sickness)", "me|heal");
				AddRow("God mode on / off", "me|god");
				AddRow("Fly on / off (or ${FLY_KEY}): fly where you look, Shift is fast", "me|fly");
				AddRow("Stop bleeding", "me|bleed");
				AddRow("Cure all sickness", "me|cure");
				AddRow("Fill food and water", "me|feed");
				AddRow("Make me hungry and thirsty (10%)", "me|starve");
				AddRow("Lose 25 health", "me|hurt");
				AddRow("Lose 1000 blood", "me|blood");
				AddRow("Fix broken legs", "me|legs");
				AddRow("Delete everything I carry", "me|clearinv");
				AddRow("Kill me (test respawning and loadouts)", "me|kill");
			}
			else if (m_Cat == 1)
			{
				array<int> hours = {0, 3, 6, 8, 12, 15, 18, 20, 22};
				foreach (int hr : hours)
				{
					AddRow(${T}_Server.Two(hr) + ":00", "time|" + hr.ToString());
				}
				AddRow("One hour later", "time|+1");
				AddRow("One hour earlier", "time|-1");
				AddRow("The hour typed in Value (0-23)", "timebox");
			}
			else if (m_Cat == 2)
			{
				AddRow("Clear sky", "weather|clear");
				AddRow("Cloudy", "weather|cloudy");
				AddRow("Overcast", "weather|overcast");
				AddRow("Rain", "weather|rain");
				AddRow("Storm (heavy rain and lightning)", "weather|heavyrain");
				AddRow("Fog", "weather|fog");
				AddRow("Snow (on maps that have snow)", "weather|snow");
				AddRow("Freeze / unfreeze the weather", "weather|freeze");
				AddRow("Normal weather again", "weather|normal");
			}
			else if (m_Cat == 3)
			{
				AddRow("Where I'm looking", "tplook");
				AddRow("The coordinates typed in Value (x z)", "tpbox");
				AddRow("Back to where I was", "tp|back");
${places}			}
			else if (m_Cat == 4)
			{
				AddRow("Repair it / heal it fully", "target|repair");
				AddRow("Take 25% of its health", "target|damage");
				AddRow("Ruin it / kill it", "target|ruin");
				AddRow("Delete it", "target|delete");
				AddRow("Fill it (fuel, oil, coolant, water, quantity)", "target|fill");
				AddRow("Empty it", "target|empty");
				AddRow("Start / stop the engine", "target|engine");
				AddRow("Copy its class name", "copytype");
			}
			else
			{
				AddRow("Delete infected within 100 m", "area|infected");
				AddRow("Delete animals within 100 m", "area|animals");
				AddRow("Delete dead bodies within 100 m", "area|bodies");
				AddRow("Delete loose items within 30 m", "area|items");
				AddRow("Delete vehicles within 30 m", "area|vehicles");
			}
			Info("Pick an action and press Do it (or double-click it).\\n\\nWhat I look at: aim at something with the crosshair first. It works on loose things (items, vehicles, infected, animals, players), not on parts of the map.\\n\\nTime and weather go back to normal with Reset.");
			return;
		}
		if (m_Tab == 2)
		{
			if (m_Cat == 0)
			{
				m_SeenFlags = ${T}_Data.s_FlagsVersion;
				array<string> flags = new array<string>;
				${T}_Data.s_Flags.Split(";", flags);
				foreach (string flag : flags)
				{
					array<string> f = new array<string>;
					flag.Split("=", f);
					if (f.Count() < 3)
						continue;
					string state = "OFF";
					string next = "1";
					if (f[1] == "1")
					{
						state = "ON ";
						next = "0";
					}
					AddRow(state + "   " + f[2], "flag|" + f[0] + "|" + next);
				}
				if (m_Rows.Count() == 0)
					Info("${mod} has no features that can be switched while the server runs.\\n\\nItems, recipes and other config changes need a restart.");
				else
					Info("Switch ${mod}'s features on and off while the server runs. Switch everything off to compare with vanilla DayZ.\\n\\nSome features only show the change next time (for example a loadout on your next spawn).\\n\\nItems, recipes and other config changes need a restart.");
			}
			else
			{
${runRows || `\t\t\t\tInfo("Nothing to run now: ${mod} has no timed features (airdrops, server messages, restart warnings, vehicles).");\n`}${runRows ? `\t\t\t\tInfo("Run ${mod}'s timed features right now instead of waiting for them.");\n` : ''}			}
			return;
		}
		if (m_Tab == 3)
		{
			AddRow("Reset everything", "reset|all");
			AddRow("Delete everything I spawned", "reset|spawns");
			AddRow("Time and weather back to normal", "reset|world");
			AddRow("Heal me, turn god mode and flying off", "reset|me");
${info.live.length ? `\t\t\tAddRow("Turn all of ${mod}'s features back on", "reset|flags");\n` : ''}			AddRow("Clear the damage log", "clearlog");
			Info("Reset everything, without a restart:\\n- deletes everything spawned from this menu\\n- time and weather back to normal\\n- heals you, turns god mode off and lands you\\n${info.live.length ? `- turns all of ${mod}'s features back on\\n` : ''}- clears the damage log\\n\\nChanges to items, textures and other config need a server restart.");
			return;
		}
		if (m_Tab == 4)
		{
			ShowStats();
			return;
		}
		ShowLog(q);
	}

	void ShowStats()
	{
		string text = ${T}_Data.s_You;
		if (m_Cat == 1)
			text = ${T}_Data.s_Target;
		if (text == m_SeenStats && m_List.GetNumItems() > 0)
			return;
		m_SeenStats = text;
		int row = m_List.GetSelectedRow();
		m_List.ClearItems();
		m_Rows.Clear();
		if (text == "")
		{
			if (m_Cat == 1 && ${T}_Data.s_LookType != "")
				AddRow(${T}_Data.s_LookType + ": part of the map, no live stats", "");
			else
				AddRow("Waiting for the server... (aim at something for What I look at)", "");
		}
		array<string> lines = new array<string>;
		text.Split("\\n", lines);
		foreach (string line : lines)
		{
			AddRow(line, line);
		}
		if (row >= 0 && row < m_List.GetNumItems())
			m_List.SelectRow(row);
		Info("Exact numbers from the server, updated twice a second.\\n\\nThe overlay (top left and top right of the screen) shows the short version while this menu is closed.");
	}

	void ShowLog(string q)
	{
		m_SeenLog = ${T}_Data.s_LogVersion;
		m_List.ClearItems();
		m_Rows.Clear();
		if (${T}_Data.s_Log)
		{
			for (int i = ${T}_Data.s_Log.Count() - 1; i >= 0; i--)
			{
				string line = ${T}_Data.s_Log[i];
				if (m_Cat == 1 && !line.Contains("You hit"))
					continue;
				if (m_Cat == 2 && !line.Contains(" hit you"))
					continue;
				string low = line;
				low.ToLower();
				if (q != "" && !low.Contains(q))
					continue;
				AddRow(line, line);
			}
		}
		Info("Every hit you deal or take: body part, weapon and ammo, health, blood and shock taken, distance, and health left.\\n\\nNewest first. The last 6 also show on the overlay.");
	}

	string Selected()
	{
		int row = m_List.GetSelectedRow();
		if (row < 0 || row >= m_Rows.Count())
			return "";
		return m_Rows[row];
	}

	void Status(string text)
	{
		${T}_Data.s_Status = text;
	}

	// ---------------------------------------------------------------- the Map tab
	// first time: zoomed in around you; after that it stays where you left it, centred on you again
	void OpenMap()
	{
		if (!m_Map)
			return;
		if (s_MapScale <= 0)
			s_MapScale = 0.12;
		m_Map.SetScale(s_MapScale);
		CentreOnMe();
		// a button held while the tab opened is not a click on the map
		m_LeftWas = true;
		m_RightWas = true;
		MapButtons();
		DrawMap();
	}

	void MapButtons()
	{
		if (s_Follow)
			Label("mapfollow_t", "Follow me: on");
		else
			Label("mapfollow_t", "Follow me: off");
		if (m_Tab != 8)
			return;
		Widget go = layoutRoot.FindAnyWidget("mapgo");
		if (go)
			go.Show(s_HasMark);
		Widget clear = layoutRoot.FindAnyWidget("mapclear");
		if (clear)
			clear.Show(s_HasMark);
	}

	// the buttons over the map, top right
	bool MapTool(string name)
	{
		if (name == "mapzin")
			Zoom(0.6);
		else if (name == "mapzout")
			Zoom(1.6);
		else if (name == "mapme")
		{
			s_Follow = true;
			CentreOnMe();
		}
		else if (name == "mapfollow")
		{
			s_Follow = !s_Follow;
			if (s_Follow)
				CentreOnMe();
		}
		else if (name == "mapgo")
		{
			if (s_HasMark)
				TeleportTo(s_Mark);
		}
		else if (name == "mapclear")
			s_HasMark = false;
		else
			return false;
		// the click was on a button, not on the map
		m_LeftWas = true;
		m_DownInside = false;
		MapButtons();
		return true;
	}

	void CentreOnMe()
	{
		Man me = GetGame().GetPlayer();
		if (m_Map && me)
			m_Map.SetMapPos(me.GetPosition());
	}

	// zooms on the middle of what you see
	void Zoom(float by)
	{
		if (!m_Map)
			return;
		vector middle = m_Map.GetMapPos();
		m_Map.SetScale(Math.Clamp(m_Map.GetScale() * by, 0.005, 1.5));
		m_Map.SetMapPos(middle);
		s_MapScale = m_Map.GetScale();
	}

	void TeleportTo(vector pos)
	{
		int x = Math.Round(pos[0]);
		int z = Math.Round(pos[2]);
		${T}_Data.Send("tp", x.ToString() + "|" + z.ToString());
	}

	static string Metres(vector pos)
	{
		int x = Math.Round(pos[0]);
		int z = Math.Round(pos[2]);
		return x.ToString() + " / " + z.ToString();
	}

	static string Far(float m)
	{
		if (m >= 1000)
		{
			float km = Math.Round(m / 100) / 10;
			return km.ToString() + " km";
		}
		int whole = Math.Round(m);
		return whole.ToString() + " m";
	}

	// 0 = north, clockwise, and N, NE, E...
	static string Bearing(float dx, float dz)
	{
		float deg = Math.Atan2(dx, dz) * Math.RAD2DEG;
		if (deg < 0)
			deg += 360;
		int sector = Math.Round(deg / 45);
		array<string> names = {"N", "NE", "E", "SE", "S", "SW", "W", "NW", "N"};
		int d = Math.Round(deg);
		return d.ToString() + " " + names.Get(sector);
	}

	// the 6-figure grid reference DayZ's own map and iZurvive use (100 m squares)
	static string Grid(vector pos)
	{
		float size = GetGame().ConfigGetFloat("CfgWorlds " + GetGame().GetWorldName() + " Grid Zoom1 stepX");
		if (size <= 0)
			size = 100;
		int gx;
		int gz;
		GetGame().GetWorld().GetGridCoords(pos, size, gx, gz);
		gx = Math.AbsInt(gx);
		gz = Math.AbsInt(gz);
		return gx.ToStringLen(3) + " " + gz.ToStringLen(3);
	}

	// one line, with a dark edge so it shows on any part of the map
	void Line(float x1, float y1, float x2, float y2, float width, int color)
	{
		m_MapDraw.DrawLine(x1, y1, x2, y2, width + 3, ARGB(170, 0, 0, 0));
		m_MapDraw.DrawLine(x1, y1, x2, y2, width, color);
	}

	// where a place is on the drawing layer, in its pixels
	vector OnCanvas(vector world)
	{
		vector at = m_Map.MapToScreen(world);
		float cx;
		float cy;
		m_MapDraw.GetScreenPos(cx, cy);
		return Vector(at[0] - cx, at[1] - cy, 0);
	}

	// an arrow at (x, y) pointing along (dx, dy)
	void Arrow(float x, float y, float dx, float dy, float size, int color)
	{
		float px = -dy;
		float py = dx;
		float tipX = x + dx * size;
		float tipY = y + dy * size;
		float lX = x - dx * size * 0.7 + px * size * 0.75;
		float lY = y - dy * size * 0.7 + py * size * 0.75;
		float rX = x - dx * size * 0.7 - px * size * 0.75;
		float rY = y - dy * size * 0.7 - py * size * 0.75;
		float nX = x - dx * size * 0.3;
		float nY = y - dy * size * 0.3;
		// a dark outline first, then filled with lines from the tip
		m_MapDraw.DrawLine(tipX, tipY, lX, lY, 6, ARGB(200, 0, 0, 0));
		m_MapDraw.DrawLine(tipX, tipY, rX, rY, 6, ARGB(200, 0, 0, 0));
		m_MapDraw.DrawLine(lX, lY, nX, nY, 6, ARGB(200, 0, 0, 0));
		m_MapDraw.DrawLine(rX, rY, nX, nY, 6, ARGB(200, 0, 0, 0));
		for (int i = 0; i <= 8; i++)
		{
			float k = i / 8.0;
			float bX = lX + (nX - lX) * k * 2;
			float bY = lY + (nY - lY) * k * 2;
			if (k > 0.5)
			{
				bX = nX + (rX - nX) * (k - 0.5) * 2;
				bY = nY + (rY - nY) * (k - 0.5) * 2;
			}
			m_MapDraw.DrawLine(tipX, tipY, bX, bY, 3, color);
		}
	}

	void Ring(float x, float y, float r, float width, int color)
	{
		float lastX = x + r;
		float lastY = y;
		for (int i = 1; i <= 16; i++)
		{
			float a = i * Math.PI2 / 16;
			float nx = x + Math.Cos(a) * r;
			float ny = y + Math.Sin(a) * r;
			m_MapDraw.DrawLine(lastX, lastY, nx, ny, width, color);
			lastX = nx;
			lastY = ny;
		}
	}

	static bool Inside(float x, float y, float w, float h, float margin)
	{
		return x >= margin && y >= margin && x <= w - margin && y <= h - margin;
	}

	// thin km lines over the map, with their numbers (00, 01, 02...) along the top and left edges, like iZurvive
	void DrawGrid(float w, float h)
	{
		float size = GetGame().GetWorld().GetWorldSize();
		if (size <= 0)
			return;
		float step = 1000;
		while (size / step > ${GRID_LABELS})
			step = step * 2;
		int cells = Math.Ceil(size / step);
		int lineColor = ARGB(90, 20, 20, 20);
		for (int i = 0; i <= cells; i++)
		{
			vector vx = OnCanvas(Vector(i * step, 0, 0));
			if (vx[0] >= 0 && vx[0] <= w)
				m_MapDraw.DrawLine(vx[0], 0, vx[0], h, 1, lineColor);
			vector hz = OnCanvas(Vector(0, 0, size - i * step));
			if (hz[1] >= 0 && hz[1] <= h)
				m_MapDraw.DrawLine(0, hz[1], w, hz[1], 1, lineColor);
		}
		for (int g = 0; g < m_GX.Count(); g++)
		{
			int km = Math.Round(g * step / 1000);
			string label = km.ToStringLen(2);
			Widget gx = m_GX.Get(g);
			Widget gz = m_GZ.Get(g);
			bool used = g < cells;
			if (gx)
			{
				vector cx = OnCanvas(Vector((g + 0.5) * step, 0, 0));
				bool showX = used && cx[0] >= 50 && cx[0] <= w - 20;
				gx.Show(showX);
				if (showX)
				{
					gx.SetPos(cx[0] - 15, 4);
					Label("gx" + g.ToString() + "_t", label);
				}
			}
			if (gz)
			{
				vector cz = OnCanvas(Vector(0, 0, size - (g + 0.5) * step));
				bool showZ = used && cz[1] >= 32 && cz[1] <= h - 20;
				gz.Show(showZ);
				if (showZ)
				{
					gz.SetPos(4, cz[1] - 10);
					Label("gz" + g.ToString() + "_t", label);
				}
			}
		}
	}

	// every frame: the grid, you (a red arrow pointing where you face), the marker and a dashed line between them
	void DrawMap()
	{
		if (!m_Map || !m_MapDraw)
			return;
		m_MapDraw.Clear();
		float w;
		float h;
		m_MapDraw.GetScreenSize(w, h);
		Man me = GetGame().GetPlayer();
		vector pos;
		if (me)
		{
			pos = me.GetPosition();
			if (s_Follow)
				m_Map.SetMapPos(pos);
		}
		DrawGrid(w, h);
		float meX = -1;
		float meY = -1;
		if (me)
		{
			vector c = OnCanvas(pos);
			vector look = me.GetDirection();
			vector ahead = OnCanvas(pos + Vector(look[0], 0, look[2]) * 50);
			float dx = ahead[0] - c[0];
			float dy = ahead[1] - c[1];
			float len = Math.Sqrt(dx * dx + dy * dy);
			if (len < 0.001)
			{
				dx = 0;
				dy = -1;
			}
			else
			{
				dx = dx / len;
				dy = dy / len;
			}
			meX = c[0];
			meY = c[1];
			if (Inside(meX, meY, w, h, 16))
			{
				Ring(meX, meY, 16, 2, ARGB(140, 255, 60, 50));
				Arrow(meX, meY, dx, dy, 13, ARGB(255, 240, 40, 35));
			}
			else
			{
				// off the part you see: a small arrow on the edge points towards you
				float tx = meX - w / 2;
				float ty = meY - h / 2;
				float tl = Math.Sqrt(tx * tx + ty * ty);
				if (tl > 0.001)
				{
					float ex = Math.Clamp(meX, 16, w - 16);
					float ey = Math.Clamp(meY, 16, h - 16);
					Arrow(ex, ey, tx / tl, ty / tl, 9, ARGB(255, 255, 70, 60));
				}
			}
		}
		if (s_HasMark)
		{
			vector m = OnCanvas(s_Mark);
			float mx = m[0];
			float my = m[1];
			if (me)
			{
				// dashes from you to the marker, where they are on the map
				float lx = mx - meX;
				float ly = my - meY;
				float ll = Math.Sqrt(lx * lx + ly * ly);
				for (float t = 0; t < ll; t += 14)
				{
					float t2 = Math.Min(t + 8, ll);
					float x1 = meX + lx * t / ll;
					float y1 = meY + ly * t / ll;
					float x2 = meX + lx * t2 / ll;
					float y2 = meY + ly * t2 / ll;
					if (Inside(x1, y1, w, h, 0) && Inside(x2, y2, w, h, 0))
						Line(x1, y1, x2, y2, 2, ARGB(230, 255, 255, 255));
				}
			}
			if (Inside(mx, my, w, h, 10))
			{
				Ring(mx, my, 9, 6, ARGB(200, 0, 0, 0));
				Ring(mx, my, 9, 3, ARGB(255, 255, 205, 40));
				Line(mx - 4, my, mx + 4, my, 2, ARGB(255, 255, 205, 40));
				Line(mx, my - 4, mx, my + 4, 2, ARGB(255, 255, 205, 40));
			}
			else
				Ring(Math.Clamp(mx, 10, w - 10), Math.Clamp(my, 10, h - 10), 5, 4, ARGB(255, 255, 205, 40));
		}
		MapText(me, pos);
	}

	// the bar under the map, and the coordinates next to the mouse
	void MapText(Man me, vector pos)
	{
		string s = "";
		if (me)
		{
			int hgt = Math.Round(pos[1]);
			vector look = me.GetDirection();
			s = "You  " + Metres(pos) + "    grid " + Grid(pos) + "    " + hgt.ToString() + " m up    facing " + Bearing(look[0], look[2]);
			if (s_HasMark)
				s += "        Marker  " + Far(vector.Distance(Vector(pos[0], 0, pos[2]), Vector(s_Mark[0], 0, s_Mark[2]))) + " away, " + Bearing(s_Mark[0] - pos[0], s_Mark[2] - pos[2]);
		}
		if (m_MapInfo)
			m_MapInfo.SetText(s);
		if (!m_MapMouse)
			return;
		int mx;
		int my;
		GetMousePos(mx, my);
		bool show = OnMap(mx, my);
		m_MapMouse.Show(show);
		if (!show)
			return;
		vector cursor = m_Map.ScreenToMap(Vector(mx, my, 0));
		int cx = Math.Round(cursor[0] * 100);
		int cz = Math.Round(cursor[2] * 100);
		float fx = cx / 100.0;
		float fz = cz / 100.0;
		string at = fx.ToString() + " / " + fz.ToString();
		if (me)
			at += "    " + Far(vector.Distance(Vector(pos[0], 0, pos[2]), Vector(cursor[0], 0, cursor[2])));
		Label("mapmouse_t", at);
		float gx;
		float gy;
		m_MapGrid.GetScreenPos(gx, gy);
		float gw;
		float gh;
		m_MapGrid.GetScreenSize(gw, gh);
		float bx = Math.Clamp(mx - gx - 120, 2, gw - 242);
		float by = my - gy + 24;
		if (by > gh - 30)
			by = my - gy - 52;
		m_MapMouse.SetPos(bx, by);
	}

	bool InsideWidget(Widget wd, int x, int y)
	{
		if (!wd || !wd.IsVisible())
			return false;
		float wx;
		float wy;
		float ww;
		float wh;
		wd.GetScreenPos(wx, wy);
		wd.GetScreenSize(ww, wh);
		return x >= wx && y >= wy && x <= wx + ww && y <= wy + wh;
	}

	// on the map itself, not on a button or the bar over it
	bool OnMap(int x, int y)
	{
		if (!InsideWidget(m_Map, x, y) || InsideWidget(m_MapBar, x, y))
			return false;
		foreach (Widget tool : m_MapTools)
		{
			if (InsideWidget(tool, x, y))
				return false;
		}
		return true;
	}

	// a click (not a drag) puts the marker there; right-click removes it. Read from the mouse itself each frame,
	// because the map keeps the button events for its own dragging
	void MapMouse()
	{
		int x;
		int y;
		GetMousePos(x, y);
		bool left = (GetMouseState(MouseState.LEFT) & MB_PRESSED_MASK) != 0;
		bool right = (GetMouseState(MouseState.RIGHT) & MB_PRESSED_MASK) != 0;
		if ((left && !m_LeftWas) || (right && !m_RightWas))
		{
			m_DownInside = OnMap(x, y);
			m_Dragged = false;
			m_DownX = x;
			m_DownY = y;
		}
		if ((left || right) && m_DownInside && !m_Dragged && (Math.AbsInt(x - m_DownX) > 5 || Math.AbsInt(y - m_DownY) > 5))
		{
			m_Dragged = true;
			// you moved the map yourself: stop pulling it back to you
			if (left && s_Follow)
			{
				s_Follow = false;
				MapButtons();
			}
		}
		if (!left && m_LeftWas && m_DownInside && !m_Dragged && OnMap(x, y))
		{
			s_Mark = m_Map.ScreenToMap(Vector(x, y, 0));
			s_HasMark = true;
			MapButtons();
		}
		if (!right && m_RightWas && m_DownInside && !m_Dragged && s_HasMark)
		{
			s_HasMark = false;
			MapButtons();
		}
		m_LeftWas = left;
		m_RightWas = right;
		s_MapScale = m_Map.GetScale();
	}

	void Run(int button)
	{
		string value = Selected();
		if (m_Tab == 8)
			return;
		if (m_Tab == 6)
		{
			${T}_BuildTab.Run(this, button, value, m_Search.GetText());
			return;
		}
		if (m_Tab == 7)
		{
			${T}_EditTab.Run(this, button, value, m_Search.GetText());
			return;
		}
		if (m_Tab == 0)
		{
			if (value == "")
			{
				Status("Pick something in the list first.");
				return;
			}
			string mode = "hands";
			if (button == 1)
				mode = "inv";
			else if (button == 2)
				mode = "ground";
			else if (button == 3)
				mode = "look|" + ${T}_Data.Pos2(${T}_Data.AimPos(300));
			${T}_Data.Send("spawn", value + "|" + mode);
			return;
		}
		if (m_Tab == 2 && button == 1)
		{
			${T}_Data.Send("flag", "all|1");
			return;
		}
		if (m_Tab == 2 && button == 2)
		{
			${T}_Data.Send("flag", "all|0");
			return;
		}
		if (m_Tab == 4)
		{
			GetGame().CopyToClipboard(${T}_Data.s_You + "\\n\\n" + ${T}_Data.s_Target);
			Status("Stats copied.");
			return;
		}
		if (m_Tab == 5)
		{
			if (button == 0)
			{
				${T}_Data.s_Log = new array<string>;
				${T}_Data.s_LogVersion++;
			}
			else if (button == 1)
			{
				${T}_Data.s_Paused = !${T}_Data.s_Paused;
				ShowTab(5);
			}
			else
			{
				string all = "";
				for (int i = 0; i < m_Rows.Count(); i++)
				{
					all += m_Rows[i] + "\\n";
				}
				GetGame().CopyToClipboard(all);
				Status("Damage log copied.");
			}
			return;
		}
		if (value == "")
		{
			Status("Pick something in the list first.");
			return;
		}
		Do(value);
	}

	// Runs a list row's action: "cmd|arg" goes to the server, a few are handled here.
	void Do(string value)
	{
		string box = m_Search.GetText();
		box.Replace(",", " ");
		box = box.Trim();
		if (value == "tplook")
		{
			${T}_Data.Send("tp", ${T}_Data.Pos2(${T}_Data.AimPos(1500)));
			return;
		}
		if (value == "tpbox")
		{
			array<string> nums = new array<string>;
			box.Split(" ", nums);
			if (nums.Count() < 2)
			{
				Status("Type coordinates in Value first, like 6500 2500.");
				return;
			}
			string joined = nums[0];
			for (int i = 1; i < nums.Count(); i++)
			{
				joined += "|" + nums[i];
			}
			${T}_Data.Send("tp", joined);
			return;
		}
		if (value == "timebox")
		{
			if (box == "")
			{
				Status("Type an hour (0-23) in Value first.");
				return;
			}
			${T}_Data.Send("time", box);
			return;
		}
		if (value == "copytype")
		{
			if (${T}_Data.s_LookType == "")
			{
				Status("Look at something first.");
				return;
			}
			GetGame().CopyToClipboard(${T}_Data.s_LookType);
			Status("Copied " + ${T}_Data.s_LookType + ".");
			return;
		}
		if (value == "clearlog")
		{
			${T}_Data.s_Log = new array<string>;
			${T}_Data.s_LogVersion++;
			Status("Damage log cleared.");
			return;
		}
		int bar = value.IndexOf("|");
		if (bar < 0)
			return;
		${T}_Data.Send(value.Substring(0, bar), value.Substring(bar + 1, value.Length() - bar - 1));
	}

	override bool OnClick(Widget w, int x, int y, int button)
	{
		if (!w)
			return false;
		string name = w.GetName();
		if (name == "closebtn")
		{
			Close();
			return true;
		}
		if (m_Tab == 8 && MapTool(name))
			return true;
		if (name == "hudbtn")
		{
			${T}_Data.s_Hud = !${T}_Data.s_Hud;
			HudLabel();
			return true;
		}
		if (name == "resetbtn")
		{
			${T}_Data.Send("reset", "all");
			${T}_Data.s_Log = new array<string>;
			${T}_Data.s_LogVersion++;
			return true;
		}
		for (int i = 0; i < 9; i++)
		{
			if (name == "tab" + i.ToString())
			{
				ShowTab(i);
				return true;
			}
		}
		for (int j = 0; j < 4; j++)
		{
			if (name == "btn" + j.ToString())
			{
				Run(j);
				return true;
			}
		}
		return false;
	}

	override bool OnDoubleClick(Widget w, int x, int y, int button)
	{
		if (m_Map && w == m_Map && m_Tab == 8)
		{
			s_Mark = m_Map.ScreenToMap(Vector(x, y, 0));
			s_HasMark = true;
			TeleportTo(s_Mark);
			MapButtons();
			return true;
		}
		if (w == m_List && m_Tab != 4 && m_Tab != 5)
		{
			if (m_Tab == 6 || m_Tab == 7)
				Run(0);
			else if (m_Tab == 0)
				Run(0);
			else if (m_Tab == 2 && m_Cat == 0)
				Do(Selected());
			else
				Run(0);
			return true;
		}
		return false;
	}

	override bool OnItemSelected(Widget w, int x, int y, int row, int column, int oldRow, int oldColumn)
	{
		if (w == m_Cats)
		{
			m_Cat = row;
			if (m_Tab == 6)
			{
				if (row == 8)
					m_SearchLabel.SetText("Value");
				else
					m_SearchLabel.SetText("Search");
				if (row == 0)
					${T}_Data.Send("build", "list");
			}
			Fill();
			return true;
		}
		if (w == m_List && m_Tab == 0)
		{
			string cls = Selected();
			if (cls != "")
				Info(cls + "\\n\\nIn hands: replaces nothing; if your hands are full it goes in your inventory, then on the ground.\\nWhere I look: up to 300 m away.\\n\\nReset deletes everything you spawned.");
		}
		return false;
	}

	override bool OnChange(Widget w, int x, int y, bool finished)
	{
		if (w == m_Search && (m_Tab == 0 || m_Tab == 5 || (m_Tab == 6 && m_Cat != 8)))
		{
			Fill();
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
		if (m_Tab == 4)
			${T}_Data.SetView("full");
		else
			${T}_Data.SetView("hud");
		if (m_Status && ${T}_Data.s_Status != m_SeenStatus)
		{
			m_SeenStatus = ${T}_Data.s_Status;
			m_Status.SetText(m_SeenStatus);
		}
		if (m_Tab == 8)
		{
			MapMouse();
			DrawMap();
		}
		m_Refresh += timeslice;
		if (m_Refresh < 0.5)
			return;
		m_Refresh = 0;
		if (m_Tab == 4)
			ShowStats();
		else if (m_Tab == 5 && m_SeenLog != ${T}_Data.s_LogVersion)
			ShowLog(m_Search.GetText());
		else if (m_Tab == 6 && m_Cat == 0 && m_SeenBuilt != ${T}_Data.s_BuiltVersion)
			Fill();
		else if (m_Tab == 2 && m_Cat == 0 && m_SeenFlags != ${T}_Data.s_FlagsVersion)
		{
			int row = m_List.GetSelectedRow();
			Fill();
			if (row >= 0 && row < m_List.GetNumItems())
				m_List.SelectRow(row);
		}
	}
}
`;
  }

  // ---------------------------------------------------------------- config.cpp, mod.cpp, readme
  function configCpp(T, mod, name) {
    return `// ${T} - the in-game Test menu for ${mod}, made with DayZ AIO.
// ONLY for your own test server. Never put @${T} on a public server.
class CfgPatches
{
	class ${T}
	{
		units[] = {};
		weapons[] = {};
		requiredVersion = 0.1;
		requiredAddons[] = {"DZ_Data", "DZ_Scripts", ${cstr(mod)}};
	};
};

class CfgMods
{
	class ${T}
	{
		dir = ${cstr(T)};
		name = ${cstr(name + ' - Test menu')};
		credits = "DayZ AIO";
		author = "DayZ AIO";
		authorID = "0";
		version = "1.0";
		extra = 0;
		type = "mod";
		dependencies[] = {"World", "Mission"};
		class defs
		{
			class worldScriptModule
			{
				value = "";
				files[] = {${cstr(T + '/scripts/4_World')}};
			};
			class missionScriptModule
			{
				value = "";
				files[] = {${cstr(T + '/scripts/5_Mission')}};
			};
		};
	};
};
`;
  }

  function readme(T, mod, info) {
    return `${T} - the in-game Test menu for ${mod}
${'='.repeat(T.length + 30)}

ONLY FOR YOUR OWN TEST SERVER. Never put @${T} on a public server and never upload it to the Workshop.

DayZ AIO adds it by itself when you use Quick test (Test page). To add it by hand:
  server:  -mod=@${mod};@${T}
  game:    -mod=@${mod};@${T}
Both sides need both mods, even if ${mod} is normally server-only.

In game press ${KEY}:
  Spawn          every item, weapon, vehicle, infected, animal and building in the game (from every map),
                 your mod's items first. In your hands, in your inventory, on the ground, or where you look.
  Map            the map you're playing on, like iZurvive: km grid with numbers, a red arrow for you and
                 where you face, coordinates by the mouse. Click puts a marker (yellow, with a line and the
                 distance), right-click removes it, double-click teleports you there. Drag and the wheel move
                 and zoom; Follow me keeps you in the middle.
  Build          bunkers, buildings, walls, wrecks, rocks and trees, placed in Build mode (below).
                 Move, copy or delete what you look at (also parts of the map), clear an area, undo.
                 Build mode & tools: Build mode on / off, grid, mouse wheel step, slope, natural variety.
  Edit item      what you hold or look at: colours and textures per part (live), condition (live),
                 and config values like weight, size and capacity for your mod.
  Player & world heal, god mode, fly, hunger, blood, legs, time of day, weather, teleport,
                 repair / damage / delete what you look at, clear an area.
  Your mod       switch ${mod}'s features on and off while the server runs${info.run.length ? ', run timed features now' : ''}.
  Reset          deletes everything you spawned, time and weather back to normal, heals you,
                 all features back on, clears the damage log. No restart.
  Stats          exact server numbers for you and for what you look at.
  Damage log     every hit you deal or take: body part, weapon, ammo, damage, distance.
The stats overlay (top left, top right) and the last hits stay on screen while the menu is closed.

Fly: press ${FLY_KEY} (or ${KEY} > Player & world > Fly on / off). W A S D fly where you look: look up to climb,
  down to dive. Shift is fast (70 m/s). Press ${FLY_KEY} again to land on whatever is right below you.

Build mode: press ${BUILD_KEY} (or ${KEY} > Build > Build mode & tools). Picking something to build starts it too.
  You fly and can't be hurt. Shooting, punching and raising your hands are off, so the mouse builds.
  Pick what to build in ${KEY} > Build: a see-through copy follows your aim (up to 300 m away) and sits
  on the ground, a floor or a roof.
  While placing:  click places it (click again for more), right click or Delete puts it away,
                  the wheel turns it (Shift + wheel: 1 degree), middle click swaps to what you look at.
                  Left/Right arrow turn, Up/Down arrow raise or sink into the ground, Ctrl + arrows move
                  one step, [ ] tilt, ; ' lean, - = size, End straighten, Shift slower, Insert places too.
                  Home: follow your aim / line up (right next to the last one: walls, fences) / hold still.
  Nothing picked: click or Insert moves what you look at, right or middle click builds more of it,
                  Delete deletes it.
  Any time:       Page Up / Page Down build the last things you placed again, Backspace undoes.
  Settings (${KEY} > Build > Build mode & tools): grid 0.5, 1, 2 or 5 m; wheel step 5, 15, 45 or 90 degrees;
  lean with the ground's slope; natural variety (a random turn and size after each one, for trees and rocks).
  Press ${BUILD_KEY} again to stop: you land on whatever is right below you.
  ${BUILD_KEY}, ${FLY_KEY} and ${KEY} are DayZ's gesture keys too: while this mod runs they don't start gestures.

Saving: everything you build, move, remove or change for your mod is saved on the server in
  profiles\\${T}\\changes.json. DayZ AIO adds it to your project (Test in DayZ page, and by itself
  before the next build). Until then the server builds it again at every start.

The ground itself (its height, rivers, roads) is part of the map file: no mod can change it while DayZ runs.
Hills and cliffs can be made from big rocks, tilted and sunk into the ground.

Who can use it: ${info.ownerIds.length ? info.ownerIds.join(', ') : 'everyone on the server (no Steam64 ID was known when it was built)'}.
Config changes (item stats, textures, recipes) still need a server restart.
`;
  }

  // ---------------------------------------------------------------- build
  // info: { name, live: [{key, label}], run: [{key, label, code}], ownerIds, places: [{name, x, z}], items, vehicles: [{type, parts}], weather,
  //         objects: [{src, type, pos, ori, scale, exact}] (what the mod places), textures: [{label, path}] (the mod's .paa files) }
  function build(p, mod, info) {
    const T = testName(mod);
    const rpc = rpcBase(mod);
    const inf = Object.assign({ live: [], run: [], ownerIds: [], places: [], items: [], vehicles: [], weather: null, name: mod, objects: [], textures: [] }, info || {});
    const B = root.DZTestBuild;
    if (!B) throw new Error('testbuild.js must load before testmenu.js');
    inf.ownerIds = [...new Set(inf.ownerIds.filter((id) => /^7656119\d{10}$/.test(id)))];
    const pboFiles = [
      { path: 'config.cpp', data: configCpp(T, mod, inf.name || mod) },
      { path: `scripts/4_World/${T}/Data.c`, data: dataC(T, mod, rpc, inf.live.length > 0) },
      { path: `scripts/4_World/${T}/Server.c`, data: serverC(T, mod, inf) },
      { path: `scripts/4_World/${T}/Build.c`, data: B.buildC(T, mod, inf) },
      { path: `scripts/4_World/${T}/Fly.c`, data: flyC(T, mod) },
      { path: `scripts/5_Mission/${T}/MissionServer.c`, data: missionServerC(T, mod, inf) },
      { path: `scripts/5_Mission/${T}/MissionGameplay.c`, data: gameplayC(T) },
      { path: `scripts/5_Mission/${T}/Menu.c`, data: menuC(T, mod, inf) },
      { path: `scripts/5_Mission/${T}/Builder.c`, data: B.builderC(T, mod, inf, KEY, FLY_KEY, BUILD_KEY) },
      { path: `gui/${T}_menu.layout`, data: menuLayout(T, `Test menu: ${inf.name || mod}    (${KEY} opens and closes)`) },
      { path: `gui/${T}_hud.layout`, data: hudLayout(T) },
    ];
    const files = [
      { path: `@${T}/mod.cpp`, data: [`name = ${cstr((inf.name || mod) + ' - Test menu')};`, 'picture = "";', 'logo = "";', 'logoSmall = "";', 'logoOver = "";',
        `tooltip = ${cstr('Test menu for ' + mod + ' (' + KEY + '). Only for your own test server.')};`, 'overview = "";', 'action = "";', 'author = "DayZ AIO";', 'version = "1.0";'].join('\n') + '\n' },
      { path: `@${T}/README_TEST_MENU.txt`, data: readme(T, mod, inf) },
    ];
    for (const f of pboFiles) files.push({ path: `source/${T}/${f.path}`, data: f.data });
    return { name: T, rpc, pboFiles, files, key: KEY, allowed: inf.ownerIds };
  }

  // the .layout helpers, for other in-game windows (settingsmenu.js)
  const ui = { node, rel, exact, panel, text, multi, button, list, edit };
  root.DZTest = { build, rpcBase, testName, menuLayout, hudLayout, TABS, ORDER, MAP_TOOLS, KEY, FLY_KEY, BUILD_KEY, flyJuncture, ui };
})(typeof window !== 'undefined' ? window : globalThis);
