// Run: node tests/smoke.js
// Builds every template, packs the PBO and ZIP, then reads them back and checks the structure.
const fs = require('fs');
const path = require('path');
const vm = require('vm');
const ctx = { TextEncoder, TextDecoder, console };
ctx.globalThis = ctx;
vm.createContext(ctx);
for (const f of ['pack.js', 'catalog.js', 'generate.js', 'testbuild.js', 'testmenu.js', 'settingsmenu.js']) vm.runInContext(fs.readFileSync(path.join(__dirname, '..', 'ui', 'js', f), 'utf8'), ctx, { filename: f });
const { DZPack: K, DZCatalog: C, DZGen: G } = ctx;
const out = process.argv[2];
let failed = 0;
const assert = (ok, msg) => { if (!ok) { failed++; console.error('  FAIL', msg); } };

// SHA-1 known answers
const hex = (u) => Buffer.from(u).toString('hex');
assert(hex(K.sha1(new TextEncoder().encode('abc'))) === 'a9993e364706816aba3e25717850c26c9cd0d89d', 'sha1 abc');
assert(hex(K.sha1(new Uint8Array(0))) === 'da39a3ee5e6b4b0d3255bfef95601890afd80709', 'sha1 empty');
assert(K.crc32(new TextEncoder().encode('123456789')) === 0xcbf43926, 'crc32');

for (const name of Object.keys(C.TEMPLATES)) {
  const p = C.TEMPLATES[name]();
  // add a recipe and features to exercise every generator on the blank template
  if (name === 'Blank mod') {
    p.items.push(C.makeItem(C.BASES[0], 'MyFirstMod_Shirt'));
    p.features.noVitals = true; p.features.killfeed = true; p.features.weather = 'rain';
    p.scripts.world = 'modded class ItemBase\n{\n}\n';
  }
  const assets = new Map([['data/hoodie_camo_co.paa', new Uint8Array([1, 2, 3])]]);
  p.assets.push({ path: 'data/hoodie_camo_co.paa', size: 3 });
  const r = G.generate(p, assets);
  console.log(`${name}: ${r.pboFiles.length} pbo files, ${r.errors.length} errors, ${r.warnings.length} warnings, ${r.launch}`);
  r.warnings.forEach((w) => console.log('   warn:', w));
  assert(r.errors.length === 0, name + ' errors: ' + r.errors.join('; '));
  const pbo = K.buildPbo(r.pboFiles, { prefix: r.mod });
  const back = K.readPbo(pbo);
  assert(back.checksumOk, name + ' pbo checksum');
  assert(back.props.prefix === r.mod, name + ' prefix');
  assert(back.entries.length === r.pboFiles.length, name + ' entry count');
  assert(back.entries.some((e) => e.name === 'config.cpp'), name + ' has config.cpp');
  // brace balance of every generated text file
  for (const f of r.pboFiles) {
    if (typeof f.data !== 'string') continue;
    const s = f.data.replace(/"(?:[^"\\]|\\.|"")*"/g, '""');
    const o = (s.match(/\{/g) || []).length, c = (s.match(/\}/g) || []).length;
    assert(o === c, `${name} ${f.path} braces ${o}/${c}`);
  }
  // DayZ will not compile "int x = v[0];" (a vector part straight into an int): "Incompatible parameter"
  for (const f of [...r.pboFiles, ...((r.test && r.test.pboFiles) || [])]) {
    if (typeof f.data !== 'string' || !/\.c$/.test(f.path)) continue;
    const bad = f.data.match(/\bint\s+\w+\s*=\s*\w+\s*\[\s*[0-2]\s*\]\s*;/);
    assert(!bad, `${name} ${f.path}: ${bad && bad[0]}`);
    // methods named like a DayZ class get resolved to the class ("Too many parameters for 'PlayerStats' method")
    const clash = f.data.match(/^\s*(?:static\s+|override\s+|private\s+|protected\s+)*[\w<>,]+\s+(PlayerStats|Shape|Pos|Weather|Object|Man|Hit|Param)\s*\(/m);
    assert(!clash, `${name} ${f.path}: method named like a DayZ class: ${clash && clash[1]}`);
    // DayZ refuses one expression that joins too many pieces with + ("Formula too complex"; vanilla 1.30 never goes
    // past 15 plain pieces or 13 with calls): every statement stays at 11 pieces or fewer
    const plain = f.data.replace(/\/\/[^\n]*/g, '').replace(/"(?:[^"\\]|\\.)*"/g, 'S');
    let line = 1;
    for (const st of plain.split(/[;{}]/)) {
      const plus = (st.match(/(?<![+])\+(?![+=])/g) || []).length + (/\+=/.test(st) ? 1 : 0);
      assert(plus + 1 <= 11, `${name} ${f.path} near line ${line}: ${plus + 1} pieces joined with + in one statement (DayZ: "Formula too complex")`);
      line += (st.match(/\n/g) || []).length;
    }
  }
  if (out) {
    const files = [...r.files, { path: `@${r.mod}/addons/${r.mod}.pbo`, data: pbo }].map((f) => ({ path: `${r.mod}/${f.path}`, data: f.data }));
    fs.mkdirSync(out, { recursive: true });
    fs.writeFileSync(path.join(out, r.mod + '.zip'), K.buildZip(files));
    fs.writeFileSync(path.join(out, r.mod + '.pbo'), pbo);
  }
}
// loot table: read a types.xml, change entries, write them back out
const sample = `<?xml version="1.0"?>
<types>
  <!-- a comment with <type name="Nope"> inside -->
  <type name="AKM">
    <nominal>5</nominal><lifetime>28800</lifetime><restock>0</restock><min>3</min>
    <quantmin>-1</quantmin><quantmax>-1</quantmax><cost>100</cost>
    <flags count_in_cargo="0" count_in_hoarder="0" count_in_map="1" count_in_player="0" crafted="0" deloot="0"/>
    <category name="weapons"/><usage name="Military"/><value name="Tier3"/><value name="Tier4"/>
  </type>
  <type name="Apple &amp; Co">
    <nominal>40</nominal><lifetime>3600</lifetime><restock>0</restock><min>20</min>
    <quantmin>-1</quantmin><quantmax>-1</quantmax><cost>100</cost>
    <flags count_in_cargo="1" count_in_hoarder="0" count_in_map="1" count_in_player="0" crafted="0" deloot="0"/>
    <category name="food"/><usage name="Town"/><usage name="Village"/>
  </type>
  <type name="Empty"/>
</types>`;
const parsed = G.parseTypes(sample);
assert(parsed.length === 3, 'parseTypes count ' + parsed.length);
assert(parsed[0].name === 'AKM' && parsed[0].nominal === 5 && parsed[0].min === 3 && parsed[0].lifetime === 28800, 'parseTypes values');
assert(parsed[0].value.join() === 'Tier3,Tier4' && parsed[0].category === 'weapons', 'parseTypes tags');
assert(parsed[1].name === 'Apple & Co' && parsed[1].flags.count_in_cargo === 1 && parsed[1].usage.join() === 'Town,Village', 'parseTypes entities + flags');
const reparsed = G.parseTypes('<types>' + parsed.map((e) => G.typeEntry(e.name, e)).join('\n') + '</types>');
assert(JSON.stringify(reparsed.slice(0, 2)) === JSON.stringify(parsed.slice(0, 2)), 'types.xml round trip');
assert(reparsed[2].flags.count_in_map === 1, 'missing flags get the game defaults');

const lp = C.blankProject();
const akm = Object.assign({}, parsed[0], { nominal: 10, min: 6 });
delete akm.name;
lp.loot.AKM = akm;
lp.overrides.push({ cls: 'AKM', parent: '', section: 'CfgWeapons', addon: '', props: '', spawn: Object.assign(C.spawnDefaults('weapons'), { enabled: false, attach: ['Mag_AKM_30Rnd, 50', 'AK_WoodBttstck'], cargo: [] }) });
lp.server = { hostname: 'My "test" server; x', maxPlayers: '40', disable3rdPerson: '1', serverTimeAcceleration: '4.5', password: '' };
const lr = G.generate(lp, new Map());
const file = (n) => (lr.files.find((f) => f.path === n) || {}).data || '';
const types = G.parseTypes(file('server/types.xml'));
assert(types.length === 1 && types[0].nominal === 10 && types[0].min === 6 && types[0].value.join() === 'Tier3,Tier4', 'loot editor writes types.xml');
const sp = file('server/cfgspawnabletypes.xml');
assert(sp.includes('<type name="AKM">') && sp.includes('<attachments chance="0.50">') && sp.includes('<item name="AK_WoodBttstck" chance="1.00" />'), 'cfgspawnabletypes');
assert(file('server/cfgeconomycore_snippet.xml').includes('type="spawnabletypes"'), 'economycore snippet lists spawnabletypes');
const cfg = file('server/serverDZ_settings.cfg');
assert(cfg.includes('hostname = "My test server x";') && cfg.includes('maxPlayers = 40;') && cfg.includes('disable3rdPerson = 1;') && cfg.includes('serverTimeAcceleration = 4.5;'), 'server cfg lines');
assert(!cfg.includes('password'), 'empty settings are left out');
assert(G.chanceLine('Rag 25%').chance === 0.25 && G.chanceLine('Rag').chance === 1 && !G.chanceLine('two words here'), 'chanceLine');

// spelling check only once a real loot table is loaded
const known = new Set([...C.CLASS_NAMES, ...parsed.map((e) => e.name)].map((n) => n.toLowerCase()));
const sp2 = C.blankProject();
sp2.loadout.enabled = true;
sp2.loadout.items = ['TShirt_Blak'];
assert(G.generate(sp2, new Map(), known).warnings.some((w) => w.includes('TShirt_Blak')), 'unknown class name warning');
assert(!G.generate(sp2, new Map()).warnings.some((w) => w.includes('TShirt_Blak')), 'no spelling warning without a loot table');

// map edits: removed objects run on the server and in players' games
const mp = C.blankProject();
mp.meta.name = 'MapTest';
mp.removals = [{ type: 'Land_Mil_Barracks1', pos: '6560 12.5 2440', radius: 5 }, { type: '', pos: '7000 3000', radius: 40 }, { type: 'bad name', pos: '1 1', radius: 1 }];
const mr = G.generate(mp, new Map());
const mfile = (n) => (mr.pboFiles.find((f) => f.path.endsWith(n)) || {}).data || '';
assert(mr.client, 'map removals need the client');
assert(mfile('MapEdits.c').includes('Remove("Land_Mil_Barracks1", "6560 12.5 2440", 5);') && mfile('MapEdits.c').includes('Clear("7000 0 3000", 40);'), 'MapEdits.c entries');
assert(mfile('MissionGameplay.c').includes('MapTest_MapEdits.Apply();') && mfile('MissionServer.c').includes('MapTest_MapEdits.Apply();'), 'map edits applied on both sides');
assert(mr.errors.some((e) => e.includes('bad name')), 'bad removal class name is an error');
const rj = G.parseRemovals(JSON.stringify({ DeletedObjects: [{ Type: 'Land_Wreck_Volha', Position: [100, 5, 200] }, { Type: 'x y', Position: [1, 2, 3] }] }));
assert(rj.length === 1 && rj[0].pos === '100 5 200', 'removals from DayZ Editor JSON');
const rl = G.parseRemovals('Land_Wreck_Uaz 1200.5 33 4500\nLand_Tree 10 20\nnot a line');
assert(rl.length === 2 && rl[1].pos === '10 0 20', 'removals from text lines');

// rocks and trees by model file, size, exact height, nature-only clearing
const mo = C.blankProject();
mo.meta.name = 'Hills';
mo.objects = [
  { type: 'rocks/stone5.p3d', pos: '4510 300.5 10210', ori: '10 5 3', scale: 3, exact: true },
  { type: 'Land_Mil_Barracks1', pos: '4500 0 10200', ori: '45 0 0', scale: 1 },
  { type: 'DZ\\structures\\house.p3d', pos: '1 2 3', ori: '0 0 0' },
];
mo.removals = [{ type: 'DZ\\plants\\tree\\t_piceaabies_3f.p3d', pos: '10 0 20', radius: 2 }, { type: '', what: 'nature', pos: '50 0 60', radius: 30 }];
const mor = G.generate(mo, new Map());
const mofile = (n) => (mor.pboFiles.find((f) => f.path.endsWith(n)) || {}).data || '';
const moCode = mor.pboFiles.map((f) => f.data).join('\n');
assert(moCode.includes('Hills_SpawnObject("DZ\\\\rocks\\\\stone5.p3d", "4510 300.5 10210", "10 5 3", 3, true);'), 'rock placed by model, size and exact height');
assert(moCode.includes('Hills_SpawnObject("Land_Mil_Barracks1", "4500 0 10200", "45 0 0", 1, false);'), 'building placed by class name');
assert(moCode.includes('CreateStaticObjectUsingP3D(') && !moCode.includes('structures\\\\house'), 'models only from rocks and plants');
assert(mor.warnings.concat(mor.errors).some((w) => w.includes('house.p3d')), 'warning for a model DayZ will not place');
assert(mofile('MapEdits.c').includes('RemoveModel("DZ\\\\plants\\\\tree\\\\t_piceaabies_3f.p3d", "10 0 20", 2);') && mofile('MapEdits.c').includes('ClearNature("50 0 60", 30);'), 'model removal and nature clearing');
assert(G.modelOk('DZ\\rocks_bliss\\stone.p3d') && G.modelOk('plants_sakhal/tree.p3d') && !G.modelOk('DZ\\structures\\a.p3d') && G.modelPath('rocks/a.p3d') === 'DZ\\rocks\\a.p3d', 'model path helpers');
const pe = G.parseEditorExport('SpawnObject("DZ\\rocks\\stone5.p3d", "1 2 3", "0 0 0", 2.5);');
assert(pe.length === 1 && Number(pe[0].scale) === 2.5, 'editor import keeps the size');

// modded server: start_server.bat with the mods in load order
const ms = C.blankProject();
ms.meta.name = 'Pack';
ms.items.push(C.makeItem(C.BASES[0], 'Pack_Shirt'));
ms.modded = { enabled: true, port: 2402, cpu: 4, autoRestart: true, scheduled: false, mods: [
  { name: '@CF', id: '1559212036', client: true, on: true }, { name: '@ServerTool', id: '', client: false, on: true }, { name: '@Off', id: '', client: true, on: false }] };
const msr = G.generate(ms, new Map());
const bat = (msr.files.find((f) => f.path === 'server/start_server.bat') || {}).data || '';
assert(bat.includes('-port=2402') && bat.includes('-cpuCount=4') && bat.includes('"-mod=@CF;@Pack" "-servermod=@ServerTool"') && !bat.includes('@Off'), 'start_server.bat mods: ' + bat);
assert(bat.includes('/wait') && bat.includes('goto start') && bat.includes('\r\n'), 'auto restart loop with Windows line ends');
assert(msr.launch === '"-mod=@CF;@Pack" "-servermod=@ServerTool"', 'launch line ' + msr.launch);
ms.modded.mods.push({ name: '@CF', client: true, on: true }, { name: 'No At', client: true, on: true }, { name: '@Pack', client: true, on: true });
const bad = G.generate(ms, new Map()).errors.join(' | ');
assert(bad.includes('(@CF): this folder is in the list twice') && bad.includes('(No At): folder names start with @') && bad.includes("your own mod"), 'modded validation: ' + bad);

// vehicles, airdrops, admin commands, events and economy settings
const vp = C.TEMPLATES['Vehicles, airdrops & admin']();
vp.admin.ids = ['76561198000000001  my main', 'nope'];
vp.vehicles.push({ type: 'OffroadHatchback', pos: '100 200', ori: '0 0 0', parts: 'HatchbackWheel x2\nCarBattery' }, { type: 'bad car', pos: '', parts: '' });
const evText = '<events>\n<event name="VehicleCivilianSedan">\n<nominal>8</nominal>\n<min>5</min>\n<max>11</max>\n<lifetime>300</lifetime>\n<restock>0</restock>\n<active>1</active>\n<children><child type="CivilianSedan"/></children>\n</event>\n<event name="StaticHeliCrash"><nominal>3</nominal><min>1</min><max>3</max></event>\n</events>';
const evs = G.parseEvents(evText);
assert(evs.length === 2 && evs[0].nominal === 8 && evs[0].children.join() === 'CivilianSedan' && evs[1].lifetime === null, 'parseEvents');
let threw = false; try { G.parseEvents('<types/>'); } catch (e) { threw = true; }
assert(threw, 'parseEvents with no events throws');
vp.events = { VehicleCivilianSedan: Object.assign({}, evs[0], { nominal: 20, min: 30, max: 25 }) };
vp.globals.TimeLogout = 'abc';
const vr = G.generate(vp, new Map());
const vfile = (n) => (vr.pboFiles.find((f) => f.path.endsWith(n)) || {}).data || '';
const sfile = (n) => (vr.files.find((f) => f.path === n) || {}).data || '';
const ms5 = vfile('MissionServer.c');
assert(vfile('Vehicles.c').includes('static EntityAI Spawn(') && vfile('Vehicles.c').includes('static bool Preset('), 'Vehicles.c with presets for /car');
assert(ms5.includes('MyServerFun_Vehicles.Spawn("OffroadHatchback", "6620 0 2470", 90, parts0, true);') && ms5.includes('"CarRadiator"'), 'vehicles get the preset parts when none are listed');
assert(ms5.includes('{"HatchbackWheel", "HatchbackWheel", "CarBattery"}'), 'listed parts with x2');
assert(!ms5.includes('bad car'), 'invalid vehicle skipped');
assert(ms5.includes('CallLater(MyServerFun_AirdropTimer, MyServerFun_Config.Int("airdrop.minutes") * 60000, true)') && ms5.includes('if (MyServerFun_Live.On("airdrop"))') && ms5.includes('names.Insert("Balota airstrip");') && ms5.includes('SetLifetime(MyServerFun_Config.Int("airdrop.lifetime") * 60)'), 'airdrop timer, points, lifetime');
assert(vfile('Settings.c').includes('"airdrop.minutes", "Every (minutes)", "int", "45"') && vfile('Settings.c').includes('"airdrop.lifetime", "Crate stays (minutes)", "int", "45"'), 'airdrop minutes and lifetime are settings with the project\'s values');
assert(ms5.includes('array<string> admins = {"76561198000000001"};') && ms5.includes('ChatMessageEventTypeID') && ms5.includes('cmd == "car"'), 'admin commands');
vp.admin.commands = { car: false, kick: false };
const ms6 = (G.generate(vp, new Map()).pboFiles.find((f) => f.path.endsWith('MissionServer.c')) || {}).data || '';
assert(!ms6.includes('if (cmd == "car")') && !ms6.includes('if (cmd == "kick" &&') && ms6.includes('if (cmd == "heal")'), 'admin commands can be switched off');
assert(sfile('server/events.xml').includes('<nominal>20</nominal>') && sfile('server/events.xml').includes('<child type="CivilianSedan"/>'), 'events.xml keeps the rest of the event');
assert(sfile('server/cfgeconomycore_snippet.xml').includes('<file name="events.xml" type="events" />'), 'events in the cfgeconomycore snippet');
assert(vr.errors.some((e) => e.includes('TimeLogout')), 'non-number economy setting is an error');
assert(vr.errors.some((e) => e.includes('Vehicle 6 (bad car)')), 'bad vehicle class is an error');
assert(vr.warnings.some((w) => w.includes('"nope"')) && vr.warnings.some((w) => w.includes('min is higher than max')), 'admin id + event warnings: ' + vr.warnings.join(' | '));
vp.globals.TimeLogout = '7.6';
const gx = (G.generate(vp, new Map()).files.find((f) => f.path === 'server/globals_changes.xml') || {}).data || '';
assert(gx.includes('<var name="TimeLogout" type="0" value="8"/>') && gx.includes('<var name="ZombieMaxCount" type="0" value="1500"/>'), 'globals_changes.xml: ' + gx);
const dp = G.dropPoints(['100 200 Field one', '1 2 3 Hill', 'junk', '5,6']);
assert(dp.length === 3 && dp[0].name === 'Field one' && dp[1].z === 3 && dp[1].name === 'Hill' && dp[2].x === 5, 'drop points');

const ed = G.parseEditorExport('SpawnObject("Land_Wall", "1 2 3", "90 0 0");\nSpawnObject( "Land_Tower" , "4.5 6 7", "0 0 0", 1.0);');
assert(ed.length === 2 && ed[1].pos === '4.5 6 7', 'editor import');

// ---- the in-game Test menu (testmenu.js)
// rough Enforce checks: balanced braces and parentheses, nothing left over from the JS templates
function scriptOk(name, text) {
  const code = text.replace(/"(?:[^"\\]|\\.)*"/g, '""').replace(/\/\/.*$/gm, '');
  const n = (ch) => code.split(ch).length - 1;
  assert(n('{') === n('}') && n('(') === n(')'), `${name}: braces ${n('{')}/${n('}')}, parens ${n('(')}/${n(')')}`);
  assert(!/\$\{|undefined|NaN|\[object/.test(text), `${name}: template leftover`);
}
vp.admin.commands = {};
const tr = G.generate(vp, new Map(), null, { ownerIds: ['76561198000000099', 'junk'] });
assert(tr.test && tr.test.name === 'MyServerFun_Test', 'test menu built by default');
const tfile = (n) => (tr.test.pboFiles.find((f) => f.path.endsWith(n)) || {}).data || '';
for (const f of tr.test.pboFiles.filter((x) => /\.(c|cpp|layout)$/.test(x.path))) scriptOk('test ' + f.path, f.data);
for (const f of tr.pboFiles.filter((x) => /\.(c|cpp)$/.test(x.path))) scriptOk('main ' + f.path, f.data);
assert(tfile('config.cpp').includes('requiredAddons[] = {"DZ_Data", "DZ_Scripts", "MyServerFun"};'), 'test mod loads after the main mod');
assert(tr.test.allowed.join() === '76561198000000099,76561198000000001', 'allowed ids: owner + admins, junk dropped: ' + tr.test.allowed.join());
assert(tfile('Server.c').includes('m_Allowed.Insert("76561198000000099");'), 'owner id baked into the server side');
assert(tr.files.some((f) => f.path === '@MyServerFun_Test/README_TEST_MENU.txt') && tr.files.some((f) => f.path === 'source/MyServerFun_Test/gui/MyServerFun_Test_menu.layout'), 'test mod files in the build');
const live = tr.pboFiles.find((f) => f.path === 'scripts/3_Game/MyServerFun/Live.c');
assert(live && live.data.includes('class MyServerFun_Live'), 'Live.c switches in the main mod');
// every switch the menu offers is checked somewhere in the main mod, and every "Run now" method exists
const mainCode = tr.pboFiles.map((f) => f.data).join('\n');
const keys = [...tfile('Server.c').matchAll(/MyServerFun_Live\.On\("(\w+)"\)/g)].map((m) => m[1]);
assert(keys.length >= 2 && keys.every((k) => mainCode.includes(`MyServerFun_Live.On("${k}")`)), 'menu switches match the main mod: ' + keys.join());
const calls = [...tfile('MissionServer.c').matchAll(/ms\.(\w+)\(/g)].map((m) => m[1]);
assert(calls.includes('MyServerFun_Airdrop') && calls.every((c) => mainCode.includes(`void ${c}(`)), 'run-now calls exist: ' + calls.join());
assert(tfile('Menu.c').includes('Go to Balota airstrip') || tfile('Menu.c').includes('drop point Balota airstrip'), 'teleport places from the project');
assert(tfile('Server.c').includes('if (type == "OffroadHatchback")'), 'spawned vehicles get their parts');
const off = JSON.parse(JSON.stringify(vp)); off.testMenu = { enabled: false };
assert(!G.generate(off, new Map()).test, 'test menu can be switched off');
// a server-only mod keeps running server-only, even with the switches in 3_Game
const so = C.TEMPLATES['Blank mod'](); so.features.joinLeave = true;
const sr = G.generate(so, new Map());
assert(!sr.client && sr.pboFiles.some((f) => f.path.endsWith('/Live.c')) && sr.test, 'server-only mod with switches stays server-only');
assert(sr.test.pboFiles.find((f) => f.path.endsWith('Data.c')).data.includes('ApplyFlags'), 'game side follows the switches');
const bare = C.TEMPLATES['Blank mod']();
const br = G.generate(bare, new Map());
assert(!br.pboFiles.some((f) => f.path.endsWith('/Live.c')) && !br.test.pboFiles.find((f) => f.path.endsWith('Data.c')).data.includes('_Live'), 'no switches when nothing to switch');
assert(br.warnings.every((w) => !w.startsWith('Test menu')), 'no test menu warning in the browser');
assert(G.generate(bare, new Map(), null, { ownerIds: [] }).warnings.some((w) => w.startsWith('Test menu')), 'warning when the desktop app found no Steam ID');
// the Build and Edit item tabs
const tb = (n) => (tr.test.pboFiles.find((f) => f.path === n) || {}).data || '';
const buildC = tb('scripts/4_World/MyServerFun_Test/Build.c');
const builderC = tb('scripts/5_Mission/MyServerFun_Test/Builder.c');
assert(buildC.includes('class MyServerFun_Test_Build') && buildC.includes('"$profile:MyServerFun_Test/changes.json"') && buildC.includes('"$profile:MyServerFun_Test/imported.json"'), 'Build.c saves the in-game changes');
assert(builderC.includes('class MyServerFun_Test_Builder') && builderC.includes('class MyServerFun_Test_BuildTab') && builderC.includes('class MyServerFun_Test_EditTab'), 'Builder.c has the ghost, the Build tab and the Edit item tab');
assert(builderC.includes('Scan("DZ\\\\rocks_bliss", 6, 0);') && builderC.includes('Scan("DZ\\\\plants_sakhal", 7, 0);'), 'rocks and trees of every map');
assert(tfile('_menu.layout').includes('text "Build"') && tfile('_menu.layout').includes('text "Edit item"'), 'Build and Edit item tabs in the menu');
assert(tfile('Menu.c').includes('[Livonia]') && tfile('Menu.c').includes('[Sakhal]'), 'catalog tags items from Livonia and Sakhal');
assert(tfile('Server.c').includes('m_Build.Command(this, player, a);') && tfile('Server.c').includes('m_Build.Edit(this, player, a);'), 'server passes build and edit commands on');
assert(tfile('Gameplay.c').includes('MyServerFun_Test_Builder.Get().Update('), 'the ghost follows your aim every frame');
// objects the main mod places are known to the Build tab, so they can be moved
const vo = JSON.parse(JSON.stringify(vp));
vo.objects = [{ type: 'Land_Mil_Barracks1', pos: '4500 0 10200', ori: '45 0 0' }, { type: 'bad name', pos: '1 2 3' }, { type: 'rocks\\stone5.p3d', pos: '4510 300.5 10210', ori: '10 5 3', scale: 3, exact: true }];
const vor = G.generate(vo, new Map(), null, { ownerIds: ['76561198000000099'] });
const vb = vor.test.pboFiles.find((f) => f.path.endsWith('/Build.c')).data;
assert(vb.includes('Add(0, "Land_Mil_Barracks1", "4500 0 10200", "45 0 0", 1, false);') && vb.includes('Add(2, "DZ\\\\rocks\\\\stone5.p3d", "4510 300.5 10210", "10 5 3", 3, true);') && !vb.includes('bad name'), 'adopted objects keep their rows in the mod');
const textures = JSON.parse(JSON.stringify(vp));
textures.assets = [{ path: 'data/hoodie_camo_co.paa', name: 'hoodie_camo_co.paa', size: 10 }];
const tx = G.generate(textures, new Map(), null, { ownerIds: ['76561198000000099'] });
assert(tx.test.pboFiles.find((f) => f.path.endsWith('/Builder.c')).data.includes('hoodie_camo_co.paa'), 'mod textures offered in Edit item');
// adding the in-game save file (changes.json) to a project
const TB = ctx.DZTestBuild;
const mp2 = C.TEMPLATES['Clothing pack (retextures)']();
const own = mp2.items[0].cls;
mp2.objects = [{ type: 'Land_A', pos: '1 0 1', ori: '0 0 0' }, { type: 'Land_B', pos: '2 0 2', ori: '0 0 0' }, { type: 'Land_C', pos: '3 0 3', ori: '0 0 0' }];
const save = {
  version: 1, mod: G.modId(mp2), session: 's1', seq: 7, world: 'chernarusplus', saved: '2026-12-10 14:00:00',
  objects: [
    { id: 5, src: -1, type: 'DZ\\rocks\\stone5.p3d', pos: '4510.00 300.50 10210.00', ypr: '10.00 5.00 3.00', scale: 3.4 },
    { id: 0, src: 2, type: 'Land_C', pos: '30.00 1.00 30.00', ypr: '90.00 0.00 0.00', scale: 1 },
  ],
  deleted: [0],
  removed: [{ id: 1, seq: 3, type: 'Land_Wreck_Volha', what: '', pos: '100.00 5.00 200.00', radius: 0.5 }, { id: 2, seq: 4, type: '', what: 'nature', pos: '50.00 0.00 60.00', radius: 30 }],
  edits: [
    { id: 3, seq: 5, cls: own, parent: 'Hoodie_ColorBase', section: 'CfgVehicles', addon: 'DZ_Characters_Tops', key: 'weight', value: '1200' },
    { id: 4, seq: 5, cls: own, parent: 'Hoodie_ColorBase', section: 'CfgVehicles', addon: '-', key: 'hiddenSelectionsTextures[]', value: `{"${G.modId(mp2)}\\data\\a_co.paa","#(argb,8,8,3)color(0.6,0.05,0.05,1,CO)"}` },
    { id: 6, seq: 6, cls: own, parent: '-', section: 'CfgVehicles', addon: '-', key: 'varStackMax', value: '5' },
    { id: 7, seq: 6, cls: 'AKM', parent: 'Rifle_Base', section: 'CfgWeapons', addon: 'DZ_Weapons_Firearms_AKM', key: 'weight', value: '2500' },
    { id: 8, seq: 6, cls: 'AKM', parent: 'Rifle_Base', section: 'CfgWeapons', addon: 'DZ_Weapons_Firearms_AKM', key: 'itemSize[]', value: '{4,2}' },
    { id: 9, seq: 6, cls: 'AKM', parent: 'Rifle_Base', section: 'CfgWeapons', addon: '-', key: 'weight', value: '2600' },
  ],
};
const newOv = () => ({ cls: '', parent: '', section: 'CfgVehicles', addon: '', props: '', spawn: { enabled: false } });
const mres = TB.mergeChanges(mp2, save, { mod: G.modId(mp2), newOverride: newOv });
assert(mres.ok && mres.count === 11, 'changes merged: ' + mres.count + ' ' + mres.why);
assert(mp2.objects.length === 3 && mp2.objects[0].type === 'Land_B' && mp2.objects[1].pos === '30 1 30' && mp2.objects[1].ori === '90 0 0', 'moved and deleted rows');
assert(mp2.objects[2].type === 'DZ\\rocks\\stone5.p3d' && mp2.objects[2].pos === '4510 300.5 10210' && mp2.objects[2].scale === 3.4 && mp2.objects[2].exact === true, 'new rock row');
assert(JSON.stringify(mres.done) === JSON.stringify({ session: 's1', seq: 7, ids: [5], rows: [2], remap: [-1, 0, 1] }), 'answer for the server: ' + JSON.stringify(mres.done));
assert(mp2.removals.length === 2 && mp2.removals[0].type === 'Land_Wreck_Volha' && mp2.removals[1].what === 'nature' && mp2.removals[1].radius === 30, 'removals added');
const it0 = mp2.items[0];
assert(it0.weight === '1200' && it0.textures[0] === 'data/a_co.paa' && it0.textures[1].startsWith('#(argb') && /varStackMax = 5;/.test(it0.extra), 'own item edited');
const akm2 = mp2.overrides.find((o) => o.cls === 'AKM');
assert(akm2 && akm2.section === 'CfgWeapons' && akm2.parent === 'Rifle_Base' && akm2.addon === 'DZ_Weapons_Firearms_AKM' && akm2.props === 'weight = 2600;\nitemSize[] = {4,2};', 'vanilla change: ' + JSON.stringify(akm2 && akm2.props));
const mcfg = G.generate(mp2, new Map()).pboFiles.find((f) => f.path === 'config.cpp').data;
assert(mcfg.includes('class AKM: Rifle_Base') && mcfg.includes('weight = 2600;') && mcfg.includes('"DZ_Weapons_Firearms_AKM"') && mcfg.includes('varStackMax = 5;'), 'merged changes reach config.cpp');
assert(TB.mergeChanges(mp2, save, { mod: G.modId(mp2), newOverride: newOv, last: { session: 's1', seq: 7 } }).count === 0, 'the same save is not added twice');
assert(!TB.mergeChanges(mp2, Object.assign({}, save, { mod: 'Other' }), { mod: G.modId(mp2), newOverride: newOv }).ok, 'another mod\'s save file is refused');
for (const [name, want] of [['scripts', 'scriptsMod'], ['DZ', 'DZMod'], ['Core', 'CoreMod'], ['bin', 'binMod'], ['class', 'classMod'], ['DZ_Data', 'MyDZ_Data'], ['Trader', 'Trader'], ['MyScripts', 'MyScripts']])
  assert(G.modId({ meta: { name } }) === want, `mod name ${name} is used as ${G.modId({ meta: { name } })} (want ${want})`);
assert(TB.setLine('a = 1;\nweight = 3;', 'weight', '4') === 'a = 1;\nweight = 4;' && TB.setLine('', 'itemSize[]', '{1,2}') === 'itemSize[] = {1,2};', 'config line helper');
// a value set in extra config replaces the one made from the fields
const dup = C.TEMPLATES['Clothing pack (retextures)']();
dup.items[0].weight = '500';
dup.items[0].extra = 'weight = 900;';
const dcfg = G.generate(dup, new Map()).pboFiles.find((f) => f.path === 'config.cpp').data;
assert(dcfg.includes('weight = 900;') && !dcfg.includes('weight = 500;'), 'extra config wins over the fields');
const D = ctx.DZTest;
assert(D.rpcBase('A') !== D.rpcBase('B') && D.rpcBase('A') === D.rpcBase('A'), 'rpc ids per mod');
// fly (F7) and Build mode (F6)
assert(D.KEY === 'F8' && D.FLY_KEY === 'F7' && D.BUILD_KEY === 'F6', 'test keys: ' + [D.KEY, D.FLY_KEY, D.BUILD_KEY].join());
{
  const mg = tfile('MissionGameplay.c'), fly = tfile('Fly.c'), bld = tfile('Builder.c'), srv = tfile('Server.c');
  assert(['KC_F6', 'KC_F7', 'KC_F8'].every((k) => mg.includes(k)) && mg.includes('MyServerFun_Test_BuildMode.Update(') && mg.includes('override void OnMissionFinish()'), 'F6/F7/F8 keys and Build mode in MissionGameplay.c');
  assert(/class MyServerFun_Test_Fly extends HumanCommandScript/.test(fly) && fly.includes('override void OnDisconnect()') && fly.includes('override void OnReconnect()'), 'fly command lands you when you leave the game');
  assert(fly.includes('modded class EmoteManager') && fly.includes('CanPlayEmoteClientCheck'), 'F6/F7/F8 do not start gestures');
  assert(bld.includes('class MyServerFun_Test_BuildMode') && bld.includes('RaycastRVProxy') && bld.includes('ForceDisable(') && bld.includes('GetMouseState(MouseState.LEFT)'), 'Build mode: aim, blocked actions and the mouse');
  assert(srv.includes('"buildon"') && srv.includes('"buildoff"') && srv.includes('"fly"') && srv.includes('Send(player, "buildmode", "off")'), 'server side of fly and Build mode');
  assert(tr.test.pboFiles.some((f) => f.path === 'scripts/4_World/MyServerFun_Test/Fly.c'), 'Fly.c is packed');
  const rd = (tr.files.find((f) => f.path.endsWith('README_TEST_MENU.txt')) || {}).data || '';
  assert(rd.includes('profiles\\MyServerFun_Test\\changes.json') && rd.includes('Build mode: press F6') && rd.includes('Fly: press F7') && !/\$\{|undefined/.test(rd), 'README_TEST_MENU: save path, Build mode and fly');
}

// ---- found in a full error review: keep them from coming back
// the Test menu's "Save to mod" message: the fields the game sends, the count the server waits for, and SetValue's parameters agree
{
  const code = tr.test.pboFiles.filter((f) => /\.c$/.test(f.path)).map((f) => f.data).join('\n');
  // the message is built in two steps (DayZ refuses one line that joins too many pieces), then sent
  const send = /string msg = "set\|"([^;]*);\s*msg \+= ([^;]*);\s*\w+_Data\.Send\("edit", msg\);/.exec(code);
  const sent = send ? 2 + ((send[1] + ' + ' + send[2]).match(/"\|"/g) || []).length : 0; // "set", the first field, then one per separator
  const recv = /what == "set" && a\.Count\(\) >= (\d+)\)\s*SetValue\(([^;]*)\);/.exec(code);
  const decl = /void SetValue\(([^)]*)\)/.exec(code);
  const args = recv ? recv[2].split(',').length : -1;
  const params = decl ? decl[1].split(',').length : -2;
  assert(sent === 7 && recv && +recv[1] === sent && recv[2].includes(`a[${sent - 1}]`) && args === params,
    `"Save to mod" message: the game sends ${sent} fields, the server waits for ${recv && recv[1]}, SetValue gets ${args} of ${params}`);
}
// mod names that are script words, or DayZ's own DZ_ prefix
assert(G.modId({ meta: { name: 'class' } }) === 'classMod' && G.modId({ meta: { name: 'DZ_Data' } }) === 'MyDZ_Data', 'reserved mod names: ' + G.modId({ meta: { name: 'class' } }));
// globals_changes.xml is one well-formed <variables> block
assert(/^<!--[\s\S]*?-->\n<variables>\n(\t<var name="\w+" type="[01]" value="[\d.]+"\/>\n)+<\/variables>\n$/.test(gx), 'globals_changes.xml is well-formed: ' + gx);
// class names that would break config.cpp are errors, not a broken build
{
  const bad = C.TEMPLATES['Clothing pack (retextures)']();
  bad.overrides = [{ cls: 'AK-M', parent: 'Rifle Base', section: 'CfgWeapons', addon: 'DZ_Weapons_Firearms_AKM', props: 'weight = 1;' }];
  bad.items[0].custom = true;
  bad.items[0].base = 'Hoodie ColorBase';
  const be = G.generate(bad, new Map()).errors.join(' | ');
  assert(be.includes('AK-M: class names') && be.includes('AK-M: the parent class') && be.includes('the class it\'s based on'), 'bad class names are errors: ' + be);
  bad.modded = Object.assign({}, bad.modded, { enabled: true });
  bad.world = Object.assign({}, bad.world, { mission: 'my map & more' });
  assert(G.generate(bad, new Map()).errors.some((e) => e.includes('mission folder')), 'a mission folder name the server can\'t use is an error');
}
// text people type can't break the scripts or files: quotes, backslashes, |, tags and new lines
{
  const nasty = 'say "hi" \\ back | pipe; <b>&</b>\nnext line\r\nlast line';
  const np = C.TEMPLATES['Vehicles, airdrops & admin']();
  np.meta.author = nasty; np.meta.description = nasty;
  np.items.push(Object.assign(C.makeItem(C.BASES[0], 'MyServerFun_Shirt'), { displayName: nasty, description: nasty }));
  Object.assign(np.features, { welcome: { enabled: true, title: nasty, text: nasty, seconds: 10 }, broadcast: { enabled: true, minutes: 20, title: nasty, messages: [nasty] } });
  np.features.zones = { enabled: true, god: true, message: true, clearAI: false, list: [{ name: nasty, pos: '3700 5985', radius: 150 }] };
  np.features.airdrop.message = nasty;
  np.server = Object.assign({}, np.server, { hostname: nasty });
  const nr = G.generate(np, new Map(), null, { ownerIds: ['76561198000000099'] });
  assert(nr.errors.length === 0, 'odd text is allowed: ' + nr.errors.join(' | '));
  for (const f of [...nr.pboFiles, ...nr.test.pboFiles, ...nr.files]) {
    if (typeof f.data !== 'string' || /\.txt$/.test(f.path)) continue; // READMEs can keep the description's lines
    // a new line typed in a text box never starts a line of its own in a generated file
    assert(!/^(next line|last line)/m.test(f.data), `odd text leaks a raw new line into ${f.path}`);
    if (/\.c$/.test(f.path)) scriptOk('odd text ' + f.path, f.data);
  }
  const ncfg = nr.pboFiles.find((f) => f.path === 'config.cpp').data;
  assert(ncfg.includes('displayName = "say ""hi"" \\ back | pipe; <b>&</b> next line last line";'), 'config.cpp strings double their quotes');
  const nms = nr.pboFiles.find((f) => f.path.endsWith('5_Mission/MyServerFun/MissionServer.c')).data;
  assert(nms.includes('names.Insert("say \\"hi\\" \\\\ back | pipe; <b>&</b>\\nnext line\\nlast line");'), 'script strings escape quotes, backslashes and new lines');
  assert((nr.files.find((f) => f.path === 'server/serverDZ_settings.cfg') || {}).data.includes('hostname = "say hi \\ back | pipe <b>&</b>next linelast line";'), 'serverDZ.cfg text loses quotes, ; and new lines');
}
// ---- real-world map page: names it makes for DayZ, and the page's files are loaded
{
  const fs = require('fs'), path = require('path'), vm = require('vm');
  const ui = path.join(__dirname, '..', 'ui');
  const html = fs.readFileSync(path.join(ui, 'index.html'), 'utf8');
  const order = ['js/earth.js', 'js/realmap.js', 'js/app.js'].map((f) => html.indexOf(`<script src="${f}">`));
  assert(order.every((i) => i > 0) && order[0] < order[1] && order[1] < order[2], 'index.html loads earth.js and realmap.js before app.js');
  const sandbox = { window: {}, localStorage: { getItem: () => null, setItem: () => {} }, console };
  vm.createContext(sandbox);
  vm.runInContext(fs.readFileSync(path.join(ui, 'js', 'realmap.js'), 'utf8'), sandbox);
  const R = sandbox.window.DZRealMap;
  assert(R && typeof R.html === 'function' && typeof R.mount === 'function' && typeof R.progress === 'function', 'realmap.js sets up window.DZRealMap');
  assert(typeof R.unsaved === 'function' && R.unsaved() === '', 'the map page says when it has unsaved loot tiers (nothing yet)');
  const names = [['Bled, Upravna enota Radovljica, Slovenija', 'Bled'], ['São Tomé', 'SaoTome'], ['Kraków', 'Krakow'], ['München, Bayern', 'Munchen'],
    ['Ærø', 'Aero'], ['12 Apostles', 'Map12Apostles'], ['北京', 'RealMap'], ['', 'RealMap'], ['DZ', 'DZMap'], ['Enoch, Utah', 'EnochMap'], ['Livonia, Michigan', 'LivoniaMap'], ['Chernarus', 'ChernarusMap'], ['Llanfairpwllgwyngyllgogerychwyrndrobwllllantysiliogogogoch', 'Llanfairpwllgwyngyllgogerychwyrn']];
  for (const [label, want] of names) assert(R.nameFrom(label) === want, `map name from "${label}": ${R.nameFrom(label)} (want ${want})`);
  for (const [label] of names) assert(/^[A-Za-z][A-Za-z0-9_]{0,31}$/.test(R.nameFrom(label)), `map name from "${label}" is a valid world name`);
  const page = R.html({ DESKTOP: false, call: () => Promise.reject(new Error('no')), notify() {}, toast() {}, ask: async () => true });
  assert(page.includes('id="rmGlobe"') && page.includes('id="rmSide"'), 'the page has the globe and the options');
}
// ---- mod settings page: labels, switches and saving keep the file's own style
{
  const fs = require('fs'), path = require('path'), vm = require('vm');
  const ui = path.join(__dirname, '..', 'ui');
  const html = fs.readFileSync(path.join(ui, 'index.html'), 'utf8');
  const order = ['js/modsettings.js', 'js/app.js'].map((f) => html.indexOf(`<script src="${f}">`));
  assert(order.every((i) => i > 0) && order[0] < order[1], 'index.html loads modsettings.js before app.js');
  const sandbox = { window: {}, console };
  vm.createContext(sandbox);
  vm.runInContext(fs.readFileSync(path.join(ui, 'js', 'modsettings.js'), 'utf8'), sandbox);
  const M = sandbox.window.DZModSettings;
  assert(M && typeof M.html === 'function' && typeof M.mount === 'function', 'modsettings.js sets up window.DZModSettings');
  assert(typeof M.unsaved === 'function' && M.unsaved() === '', 'the settings page says when it has unsaved work (nothing yet)');
  for (const [k, want] of [['m_MaxPlayerCount', 'Max player count'], ['enableAI', 'Enable AI'], ['loot_tier', 'Loot tier'], ['HTTPPort', 'HTTP port'], ['x', 'X'], [3, '#4']])
    assert(M.label(k) === want, `label of ${k}: ${M.label(k)} (want ${want})`);
  assert(M.isSwitch('EnableTraders', 1) && M.isSwitch('UseCooldown', 0) && M.isSwitch('anything', true), '0/1 switches are switches');
  assert(!M.isSwitch('MaxPlayers', 1) && !M.isSwitch('EnableTraders', 2) && !M.isSwitch('Enabled', 'yes'), 'counts are not switches');
  const orig = '{\r\n\t"a": 1,\r\n\t"b": [1, 2]\r\n}\r\n';
  assert(M.serialize({ a: 2, b: [1, 2] }, orig) === '{\r\n\t"a": 2,\r\n\t"b": [\r\n\t\t1,\r\n\t\t2\r\n\t]\r\n}\r\n', 'saving keeps tabs, CRLF and the last new line');
  assert(M.serialize({ a: 1 }, '{\n  "a": 0\n}') === '{\n  "a": 1\n}', 'saving keeps two-space indents');
  assert(M.parse('{"id": 76561198000000099}').data === undefined && M.parse('{"id": "76561198000000099"}').data, '64-bit numbers open as text');
  assert(M.parse('\uFEFF{"a": 1}').data.a === 1 && M.parse('{a:1}').why, 'a byte order mark is fine, broken JSON opens as text');
  // settings.json of a mod made here: a form from the Allowed words (the same words as Settings.c writes)
  const ours = { About: 'x', Settings: [{ Key: 'a.on', Name: 'A: On', Value: '1', Default: '1', Allowed: 'on or off' }] };
  assert(M.isOurs(ours) && !M.isOurs({ About: 'x', Settings: [] }) && !M.isOurs({ Settings: [{ Key: 'a', Value: 1, Default: '1' }], About: '' }) && !M.isOurs([1]), 'our settings.json is told apart from other files');
  assert(M.kindOf({ Allowed: 'on or off' }).t === 'bool' && M.kindOf({ Allowed: 'any text' }).t === 'text' && M.kindOf({ Allowed: 'text, with | between the parts' }).t === 'list', 'switches, text and lists');
  const num = M.kindOf({ Allowed: 'a number from 0.5 to 240' }), ch = M.kindOf({ Allowed: 'one of: clear, overcast, rain, fog' });
  assert(num.t === 'num' && num.min === 0.5 && num.max === 240 && ch.t === 'choice' && ch.options.join() === 'clear,overcast,rain,fog', 'numbers keep their range, choices their options');
  const page = M.html({ DESKTOP: false, own: () => ({ name: 'MyMod', pages: [['gameplay', 'Gameplay', 2]] }) });
  assert(page.includes('id="msRoot"') && page.includes('data-v="gameplay"'), 'the page links to your own mod\'s pages');
}
// ---- settings in game (settingsmenu.js): values become settings, the window only when asked for
{
  const S = ctx.DZSettings;
  assert(S && typeof S.registry === 'function', 'settingsmenu.js sets up DZSettings');
  const html = fs.readFileSync(path.join(__dirname, '..', 'ui', 'index.html'), 'utf8');
  const order = ['js/testmenu.js', 'js/settingsmenu.js', 'js/app.js'].map((f) => html.indexOf(`<script src="${f}">`));
  assert(order.every((i) => i > 0) && order[0] < order[1] && order[1] < order[2], 'index.html loads settingsmenu.js after testmenu.js and before app.js');
  const make = (st, tweak) => {
    const p = C.TEMPLATES['Vehicles, airdrops & admin']();
    p.meta.name = 'SetMod';
    p.admin.enabled = true; p.admin.ids = ['76561198000000099'];
    p.features.welcome = { enabled: true, title: 'Hello', text: 'Hi {name}', seconds: 90 };
    p.features.broadcast = { enabled: true, minutes: 15, title: 'Server', messages: ['One', 'Two'] };
    p.features.time = { mode: 'fixed', hour: 6 };
    p.features.zones = { enabled: true, god: true, message: false, clearAI: false, list: [{ name: 'Hub', pos: '100 100', radius: 50 }] };
    if (tweak) tweak(p);
    p.settings = st;
    return G.generate(p, new Map());
  };
  const file = (r, n) => (r.pboFiles.find((f) => f.path.endsWith(n)) || {}).data || '';
  const off = make({ enabled: false, menu: true, key: 'F9', ids: '' });
  const reg = file(off, 'scripts/3_Game/SetMod/Settings.c');
  assert(reg.includes('class SetMod_Config') && !reg.includes('JsonFileLoader'), 'settings off: the values are in SetMod_Config, nothing is saved');
  assert(reg.includes('"welcome.seconds", "Seconds on screen", "int", "60", 3, 60'), 'values outside the range are moved into it (90 s -> 60)');
  assert(reg.includes('"zones.message", "Tell players when they enter or leave", "bool", "0"'), 'switches keep the project\'s choice');
  assert(!off.pboFiles.some((f) => /Settings(Server|Client|Menu)\.c$|_settings\.layout$/.test(f.path)), 'settings off: no server, window or layout files');
  assert(file(off, 'MissionServer.c').includes('SetMod_Config.Int("broadcast.minutes") * 60000'), 'timers read their settings');
  const chat = make({ enabled: true, menu: false, key: 'F9', ids: '76561198000000100 friend' });
  assert(file(chat, 'Settings.c').includes('JsonFileLoader<SetMod_SettingsFile>.SaveFile'), 'settings on: changes are saved');
  assert(['"on or off"', '"a number from "', '" to "', '"one of: "', '"text, with | between the parts"', '"any text"'].every((w) => file(chat, 'Settings.c').includes(w)), 'Settings.c writes the Allowed words the Mod settings page reads');
  assert(file(chat, 'SettingsServer.c').includes('s_Admins.Insert("76561198000000099")') && file(chat, 'SettingsServer.c').includes('s_Admins.Insert("76561198000000100")'), 'admins from the Admin page and the settings card');
  assert(!chat.pboFiles.some((f) => /SettingsClient\.c$|_settings\.layout$/.test(f.path)), 'chat only: no window');
  assert(file(chat, 'MissionServer.c').includes('SetMod_SettingsServer.ChatCommand(sender, line)') && file(chat, 'MissionServer.c').includes('SetMod_AdminChat(sender, line)'), 'one chat handler for settings and admin commands');
  const win = make({ enabled: true, menu: true, key: 'HOME', ids: '' });
  assert(win.client, 'the window makes it a mod players load too');
  assert(win.pboFiles.some((f) => f.path === 'gui/SetMod_settings.layout') && file(win, 'SettingsMenu.c').includes('KeyCode.KC_HOME'), 'the window: layout and the chosen key');
  assert(!file(win, 'SettingsClient.c').includes('modded class EmoteManager'), 'Home is not a gesture key');
  assert(file(make({ enabled: true, menu: true, key: 'F9', ids: '' }), 'SettingsClient.c').includes('modded class EmoteManager'), 'F9 is a gesture key: the gesture is stopped');
  // fixes from the 2.7.1 review
  const winS = file(win, 'SettingsServer.c'), winC = file(win, 'SettingsClient.c'), winM = file(win, 'SettingsMenu.c');
  assert(winS.includes('Send(player, "admin", "", "1")') && winC.includes('if (!s_Admin)\n\t\t\treturn false;') && winM.includes('!SetMod_SettingsClient.s_Admin'), 'only admins\' games treat the key as the window\'s (players keep their gesture)');
  assert(winM.includes('bool Typing()') && winM.includes('!(mine && m_SetMod_SettingsMenu.Typing())'), 'the key doesn\'t close the window while a value is typed (Home, End...)');
  assert(winC.includes('override void OnSelectPlayer()') && winC.includes('"hello"') && winS.includes('if (cmd == "hello")'), 'a game asks for the values when it gets its character (join, respawn, reconnect)');
  const load = file(win, 'Settings.c').split('static void Load()')[1].split('static void Save()')[0];
  assert((load.match(/ApplyAll\(\);/g) || []).length === 3, 'the switches follow the settings however the file loads (new, unreadable, read)');
  const stam = make({ enabled: true, menu: false, key: 'F9', ids: '' }, (p) => { p.features.noStamina = true; });
  const stamC = file(stam, 'SettingsClient.c');
  assert(stam.client && stamC.includes('static void Receive') && stamC.includes('static void Hello') && !stamC.includes('KeyDown') && !file(stam, 'SettingsMenu.c'), 'chat only, but players have the mod (stamina): their games still learn the values');
  assert(!file(stam, 'SettingsServer.c').includes('Only admins can change') && file(stam, 'MissionServer.c').includes('SetMod_SettingsServer.OnConnect(player)'), 'without the window, games only receive values');
  const ms = file(win, 'MissionServer.c');
  assert(ms.includes('pb.SetAllowDamage(inside < 0 && !(pb.GetIdentity() && m_SetMod_God.Find(pb.GetIdentity().GetPlainId()) >= 0));'), 'an admin with /god stays unhurt when leaving a safe zone');
  assert(ms.includes('m_SetMod_God.RemoveItem(identity.GetPlainId());') && ms.includes('admin.m_SetMod_Zone = -1;'), '/god is cleared for a new character, and a zone protects again after /god off');
  assert(S.rpcBase('SetMod') >= 48400000 && S.rpcBase('SetMod') < 48500000 && S.rpcBase('SetMod') % 2 === 0, 'RPC ids apart from the Test menu\'s');
  const p = C.TEMPLATES['Blank mod']();
  p.settings = { enabled: true, menu: true, key: 'F9', ids: '' };
  const blank = G.generate(p, new Map());
  assert(blank.warnings.some((w) => /none of your features has settings/.test(w)) && !blank.client, 'nothing to set: a warning, and no window');
  const readme = (chat.files.find((f) => f.path === 'README.txt') || {}).data || '';
  assert(readme.includes('SETTINGS IN GAME') && readme.includes('/set name value'), 'the README explains the chat commands');
}
// The page and the Windows app agree on the bridge: every command the page sends has a handler,
// and every event the page waits for is one the app sends.
{
  const root = path.join(__dirname, '..');
  const read = (dir, ext) => fs.readdirSync(path.join(root, dir)).filter((f) => f.endsWith(ext)).map((f) => fs.readFileSync(path.join(root, dir, f), 'utf8')).join('\n');
  const js = read('ui/js', '.js'), cs = read('Desktop', '.cs');
  const handled = new Set([...cs.matchAll(/case "([a-z0-9]+\.[a-zA-Z0-9]+)"/g)].map((m) => m[1]));
  const prefixes = new Set([...handled].map((c) => c.split('.')[0]));
  const events = new Set([...js.matchAll(/event === ['"]([a-z0-9.]+)['"]/g)].map((m) => m[1]));
  const sent = [...js.matchAll(/['"]([a-z0-9]+)\.([a-zA-Z0-9]+)['"]/g)].filter((m) => prefixes.has(m[1])).map((m) => m[1] + '.' + m[2]).filter((c) => !events.has(c));
  const missing = [...new Set(sent)].filter((c) => !handled.has(c));
  assert(sent.length > 40, 'the bridge check found the page\'s commands (' + sent.length + ')');
  assert(missing.length === 0, 'commands the page sends that the Windows app doesn\'t handle: ' + missing.join(', '));
  for (const e of events) assert(cs.includes('"' + e + '"'), 'the page waits for an event the Windows app never sends: ' + e);
  const dynamic = [...js.matchAll(/\bcall\((?!\s*['"])\s*([a-zA-Z_$][\w$]*)/g)].map((m) => m[1]);
  assert(dynamic.every((v) => ['cmd'].includes(v)), 'every call() names its command (or takes it from a list of named steps): ' + dynamic.join(', '));

  // The Windows app's page runs under a content security policy (Desktop/UiFiles.cs): nothing in the page may need
  // what it blocks, or that part would silently stop working in the app.
  const html = fs.readFileSync(path.join(root, 'ui/index.html'), 'utf8');
  const csp = [...(fs.readFileSync(path.join(root, 'Desktop/UiFiles.cs'), 'utf8').match(/const string Csp = ([\s\S]*?);\n/) || ['', ''])[1].matchAll(/"([^"]*)"/g)].map((m) => m[1]).join('');
  const rule = (name) => ((csp.split(';').map((s) => s.trim()).find((s) => s.startsWith(name + ' ')) || '').split(/\s+/).slice(1));
  assert(rule('script-src').join(' ') === "'self'" && rule('default-src').join(' ') === "'self'" && rule('object-src').join(' ') === "'none'", 'the app\'s policy allows only its own scripts: ' + csp);
  const editorHost = (cs.match(/EditorHost = "([^"]+)"/) || [])[1];
  assert(editorHost && rule('connect-src').includes('https://' + editorHost), 'the policy lets the 3D editor read its map files (https://' + editorHost + ')');
  const scripts = [...html.matchAll(/<script([^>]*)>([\s\S]*?)<\/script>/g)];
  assert(scripts.length > 5 && scripts.every((m) => /\ssrc="js\/[\w-]+\.js"/.test(m[1]) && !m[2].trim()), 'every script in index.html is one of the app\'s own files, none inline');
  assert(!/\son[a-z]+\s*=/i.test(html.replace(/<script[\s\S]*?<\/script>/g, '')), 'no onclick= style handlers in index.html');
  for (const f of fs.readdirSync(path.join(root, 'ui/js')).filter((f) => f.endsWith('.js'))) {
    let src = fs.readFileSync(path.join(root, 'ui/js', f), 'utf8');
    assert(!/<[a-z][^>]*\son[a-z]+\s*=/i.test(src), f + ': no onclick= style handlers in the HTML it makes');
    assert(!/\beval\(|new Function\(|javascript:|setTimeout\(\s*['"`]/.test(src), f + ': no code made from text (eval, new Function, javascript: links)');
    // the street map loads MapLibre (one of the app's files, js/vendor) as a module; links (<a href>) open in the browser
    if (f === 'streetmap.js') src = src.replace("import(new URL('vendor/maplibre-gl.js', HERE).href)", '');
    src = src.replace(/<a href="https:\/\/[^"]+" target="_blank" rel="noopener">/g, '');
    assert(!/(src|href)\s*=\s*['"`]https?:/.test(src) && !/\bfetch\(\s*['"`]https?:/.test(src) && !/\bimport\(/.test(src), f + ': loads nothing from the internet');
  }
  assert(!/https?:\/\/(?!community\.bistudio\.com\/)/.test(fs.readFileSync(path.join(root, 'ui/js/realmap.js'), 'utf8')), 'realmap.js names no web address but the wiki\'s (the street map\'s are in streetmap.js)');

  // The detailed globe: MapLibre is the package's own code (the hashes in js/vendor/README.txt), and the street map
  // asks only for tiles the policy lets it have, from the same places the map maker downloads from.
  const vendorDir = path.join(root, 'ui/js/vendor');
  const manifest = fs.readFileSync(path.join(vendorDir, 'README.txt'), 'utf8');
  const listed = [...manifest.matchAll(/^\s+(\S+)\s+from \S+\s+sha256 ([0-9a-f]{64})$/gm)];
  assert(listed.length === 3, 'js/vendor/README.txt lists MapLibre\'s three files');
  for (const [, rel, sum] of listed) {
    const real = require('crypto').createHash('sha256').update(fs.readFileSync(path.join(root, 'ui', rel))).digest('hex');
    assert(real === sum, rel + ' is the file js/vendor/README.txt names (sha256 ' + real + ')');
  }
  const named = new Set(listed.map((m) => path.basename(m[1])));
  assert(fs.readdirSync(vendorDir).every((f) => named.has(f) || f === 'README.txt' || f === 'LICENSE-maplibre-gl.txt'), 'js/vendor has nothing README.txt doesn\'t name');
  const worker = fs.readFileSync(path.join(vendorDir, 'maplibre-gl-worker.js'), 'utf8'), main = fs.readFileSync(path.join(vendorDir, 'maplibre-gl.js'), 'utf8');
  // the worker's import()s are in MapLibre's plugin loader, which runs only for a plugin the page registers: none
  const loader = /async function \w+\(e\)\{if\(e\.endsWith\(`\.mjs`\)\)\{await import\(/.exec(worker);
  const workerImports = [...worker.matchAll(/\bimport\s*\(/g)].map((m) => m.index);
  assert(!/^\s*import\s|\bimport\s*\(|sourceMappingURL/m.test(main) && !/sourceMappingURL|^\s*import\s/m.test(worker) && loader &&
    workerImports.every((i) => i > loader.index && i < loader.index + 700) && /export\s*\{[^}]*setWorkerUrl/.test(main),
    'MapLibre loads no other file (no imports but its plugin loader, no source maps) and lets the street map name its worker');
  const sm = fs.readFileSync(path.join(root, 'ui/js/streetmap.js'), 'utf8');
  assert(!/setRTLTextPlugin|importScriptInWorkers|addProtocol/.test(sm), 'the street map registers no MapLibre plugins (nothing more is loaded into its worker)');
  const tilesCs = fs.readFileSync(path.join(root, 'Core/RealMap/MapTiles.cs'), 'utf8'), geoCs = fs.readFileSync(path.join(root, 'Core/RealMap/GeoClient.cs'), 'utf8');
  const smConst = (n) => (sm.match(new RegExp('\\b' + n + " = '([^']+)'")) || [])[1];
  const tilesHost = (tilesCs.match(/const string Host = "([^"]+)"/) || [])[1];
  assert(tilesHost && smConst('APP_TILES') === 'https://' + tilesHost && rule('connect-src').includes('https://' + tilesHost) && rule('img-src').includes('https://' + tilesHost),
    'the street map asks the app for its satellite pictures and heights (https://' + tilesHost + '), and the policy lets it');
  assert(cs.includes('AddWebResourceRequestedFilter($"https://{Core.RealMap.MapTiles.Host}/*"') && /WebResourceRequested \+= .*OnTileRequested/.test(cs), 'the Windows app answers https://' + tilesHost + '/');
  const styleHost = new URL(smConst('STYLE')).origin;
  assert(rule('connect-src').includes(styleHost) && rule('img-src').includes(styleHost), 'the policy lets the street map read its style and tiles (' + styleHost + ')');
  assert(rule('worker-src').join(' ') === "'self'" && sm.includes("setWorkerUrl(new URL('vendor/maplibre-gl-worker.js', HERE).href)"), 'MapLibre\'s worker is the app\'s own file, and the only kind the policy allows');
  const csUrl = (src, n) => (src.match(new RegExp(n + ' = "([^"]+)"')) || [])[1];
  assert(csUrl(tilesCs, 'SatelliteUrl').replace('{0}', '{z}').replace('{1}', '{y}').replace('{2}', '{x}') === smConst('SAT_WEB'), 'the browser version and the Windows app show the same satellite pictures');
  assert(csUrl(geoCs, 'TerrainUrl').replace('{0}', '{z}').replace('{1}', '{x}').replace('{2}', '{y}') === smConst('DEM_WEB'), 'the globe\'s 3D terrain is the heights the map maker downloads');
  assert(+(tilesCs.match(/SatelliteMaxZoom = (\d+)/) || [])[1] === +(sm.match(/SAT_MAX = (\d+)/) || [])[1] && +(tilesCs.match(/TerrainMaxZoom = (\d+)/) || [])[1] === +(sm.match(/DEM_MAX = (\d+)/) || [])[1],
    'the street map asks for no deeper tiles than the app gives');
  const hosts = new Set([...sm.matchAll(/https:\/\/([a-z0-9.-]+)/g)].map((m) => m[1]));
  const allowedHosts = ['tiles.openfreemap.org', tilesHost, 'tiles.maps.eox.at', 's3.amazonaws.com', 'cloudless.eox.at', 'registry.opendata.aws'];
  assert([...hosts].every((h) => allowedHosts.includes(h)), 'streetmap.js names only its tile services and their credits: ' + [...hosts].join(', '));
  const ver = (fs.readFileSync(path.join(root, 'Desktop/DayZAIO.Desktop.csproj'), 'utf8').match(/<Version>(\d+)\.(\d+)\.\d+<\/Version>/) || []).slice(1).join('.');
  assert(ver && geoCs.includes(`UserAgent = "DayZAIO/${ver} `), 'downloads name the app\'s own version (' + ver + ')');
  assert(fs.existsSync(path.join(root, 'release-notes', 'v' + (fs.readFileSync(path.join(root, 'Desktop/DayZAIO.Desktop.csproj'), 'utf8').match(/<Version>([^<]+)<\/Version>/) || [])[1] + '.md')), 'the version has release notes');
  const links = html.match(/<link [^>]*>/g) || [];
  assert(links.length > 0 && links.every((l) => /^<link rel="stylesheet" href="css\/[\w-]+\.css">$/.test(l) || l === '<link rel="icon" href="icon.png">') && links.some((l) => l.includes('css/maplibre-gl.css')), 'index.html loads only the app\'s own styles, MapLibre\'s among them');
  const order = (n) => html.indexOf('src="js/' + n + '"');
  assert(order('streetmap.js') > 0 && order('streetmap.js') < order('realmap.js'), 'index.html loads the street map before the Real-world map page');
}
console.log(failed ? `${failed} check(s) failed` : 'All checks passed');
process.exit(failed ? 1 : 0);
