// DayZ AIO UI
(function () {
  'use strict';
  const C = window.DZCatalog, G = window.DZGen, K = window.DZPack;
  const $ = (s, r = document) => r.querySelector(s);
  const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  // line icons (24×24, drawn in the text colour): one for each page in the menu, and the top bar's buttons
  const ICONS = {
    mod: 'M12 3l8 4.5v9L12 21l-8-4.5v-9z M4 7.5l8 4.5 8-4.5 M12 12v9',
    items: 'M9.5 5.5V5a2.5 2.5 0 0 1 5 0v.5 M6 9.5A4 4 0 0 1 10 5.5h4a4 4 0 0 1 4 4V19a1.5 1.5 0 0 1-1.5 1.5h-9A1.5 1.5 0 0 1 6 19z M6 12h12 M10 15.5h4',
    tweaks: 'M14.7 6.3a4 4 0 0 0-5.3 5.3L4 17v3h3l5.4-5.4a4 4 0 0 0 5.3-5.3l-2.5 2.5-2.6-.4-.4-2.6z',
    crafting: 'M13.5 3.5l7 7-2.8 2.8-7-7z M12.2 9.6L4 17.8 6.2 20l8.2-8.2',
    scripts: 'M8 7l-5 5 5 5 M16 7l5 5-5 5 M13.5 4.5l-3 15',
    assets: 'M4 5h16v14H4z M4 16l5-5 4.5 4.5 2.5-2.5L20 17 M17 9a1.5 1.5 0 1 1-3 0a1.5 1.5 0 1 1 3 0',
    gameplay: 'M3 12h4l2.2-5.5 4.3 11L15.8 12H21',
    loadout: 'M9 4l3 2 3-2 5 3-2 4.2-2-1V20H8V10.2l-2 1L4 7z',
    vehicles: 'M5 11.5l1.5-4.3A2 2 0 0 1 8.4 6h7.2a2 2 0 0 1 1.9 1.2l1.5 4.3 M4 11.5h16V17H4z M6 17v2.5 M18 17v2.5 M7.5 14.3h1 M15.5 14.3h1',
    admin: 'M12 3l7 3v5.2c0 4.6-3 8.2-7 9.8-4-1.6-7-5.2-7-9.8V6z M9 12l2 2 4-4',
    loot: 'M3.5 10h17v9.5h-17z M5 10l1.8-4.5h10.4L19 10 M10 14h4',
    events: 'M12 3c.8 3.6 5 5.4 5 10a5 5 0 0 1-10 0c0-2.4 1.3-4 2.5-5.2.4 1.9 1.4 3 2.6 3.2-.3-2.8-.9-5.2-.1-8z',
    server: 'M4 4h16v7H4z M4 13h16v7H4z M7.5 7.5h.01 M7.5 16.5h.01 M11 7.5h6 M11 16.5h6',
    modded: 'M12 3l9 4.5-9 4.5-9-4.5z M3 12l9 4.5 9-4.5 M3 16.5l9 4.5 9-4.5',
    modsettings: 'M4 7h9 M17 7h3 M4 17h3 M11 17h9 M15 5v4 M9 15v4 M4 12h12 M20 12h0',
    world: 'M3 6.5l6-2.5 6 2.5 6-2.5v13.5l-6 2.5-6-2.5-6 2.5z M9 4v13.5 M15 6.5V20',
    realmap: 'M21 12a9 9 0 1 1-18 0a9 9 0 1 1 18 0z M3.5 9h17 M3.5 15h17 M12 3c-2.6 3-3.5 6-3.5 9s.9 6 3.5 9 M12 3c2.6 3 3.5 6 3.5 9s-.9 6-3.5 9',
    build: 'M12 3.5v10 M7.5 9.5l4.5 4.5 4.5-4.5 M4 14.5v4.5a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-4.5',
    test: 'M21 12a9 9 0 1 1-18 0a9 9 0 1 1 18 0z M10 8.3l5.6 3.7-5.6 3.7z',
    debug: 'M9 8.5h6a3 3 0 0 1 3 3V14a6 6 0 0 1-12 0v-2.5a3 3 0 0 1 3-3z M9.2 8.5a2.8 2.8 0 0 1 5.6 0 M12 11.5V20 M6 13H3 M21 13h-3 M6.6 17.6L4.2 19.5 M17.4 17.6l2.4 1.9 M6.6 9.6L4.2 7.8 M17.4 9.6l2.4-1.8',
    undo: 'M9 14L4 9l5-5 M4 9h10.5a5.5 5.5 0 0 1 0 11H11',
    redo: 'M15 14l5-5-5-5 M20 9H9.5a5.5 5.5 0 0 0 0 11H13',
    open: 'M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z',
    save: 'M5 4h11l3 3v12a1 1 0 0 1-1 1H6a1 1 0 0 1-1-1z M8 4v4.5h7V4 M8 20v-6h8v6',
    files: 'M6 3h8l4 4v14H6z M14 3v4h4 M9 12h6 M9 16h6',
    storage: 'M3 13.5h18V19a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1z M3 13.5L6.2 5h11.6L21 13.5 M7 16.8h.01 M11 16.8h6',
  };
  const ico = (name) => (ICONS[name] ? `<svg class="ico" viewBox="0 0 24 24" aria-hidden="true"><path d="${ICONS[name]}"/></svg>` : '');
  const STORE = 'dzmm.project.v1', STORE_ASSETS = 'dzmm.assets.v1';
  const assets = new Map(); // asset path -> Uint8Array
  const ui = { sec: 'mod', item: 0, ov: 0, rec: 0, file: '',
    mapTool: 'move', mapCls: '', mapRmCls: '', mapRmR: 3, mapClearR: 30, mapZoneR: 100, mapView: {}, mapViewFor: '', mapSel: null };
  const STORE_DOC = 'dzmm.doc.v1', STORE_TYPES = 'dzmm.types.v1', STORE_EVENTS = 'dzmm.events.v1';
  // the mod's files beside the page: hidden until you click Files (remembered)
  const STORE_FILES = 'dzaio.files.shown';
  try { ui.files = localStorage.getItem(STORE_FILES) === '1'; } catch (e) { ui.files = false; }
  let appVersion = ''; // the Windows app's version, shown under the menu
  let P = load();
  let last = null;
  let lootDb = null; // a loaded types.xml: { file, list, map }
  let known = null;  // lower-case class names the game knows (from types.xml), for spelling checks
  let steamId = null; // this PC's Steam user (desktop), allowed to use the in-game Test menu
  const gen = () => G.generate(P, assets, known, DESKTOP ? { ownerIds: steamId ? [steamId] : [] } : undefined);
  // flags for installing and starting a local test: the Test menu loads both mods on both sides
  const testArgs = (r) => ({ client: !!(r && r.client), test: !!(r && r.test) });

  // ------------------------------------------------------------ desktop bridge
  // Inside DayZAIO.exe the page talks to Windows through WebView2 messages.
  const WV = window.chrome && window.chrome.webview;
  const DESKTOP = !!WV;
  const pending = new Map();
  let rpcId = 0;
  function rawCall(cmd, args) {
    return new Promise((resolve, reject) => {
      const id = ++rpcId;
      pending.set(id, { resolve, reject });
      WV.postMessage({ id, cmd, args: args || {} });
    });
  }
  // ------------------------------------------------------------ fixing what it can by itself
  // Every step goes through call(). When one fails for a reason the app knows how to fix (a DayZ folder not found, the
  // server still running, DayZ still open, the internet hiccupping…), it fixes that, says so, and tries the step once
  // more. A fix that closes something of the user's asks first.
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
  const NO_RETRY = new Set(['ui.ask', 'debug.log', 'app.state', 'app.close', 'server.stop', 'server.status', 'game.close', 'paths.detect',
    'paths.choose', 'health.check', 'shell.url', 'shell.open', 'realmap.state', 'realmap.cancel', 'debug.findStop', 'debug.copy',
    'files.scan', 'files.clean', 'files.remove', 'files.backupKeys']);
  const PROGRAM = { dayz: 'DayZ', server: 'DayZ Server', tools: 'DayZ Tools' };
  // a wait for something the user does (mounting P: in DayZ Tools…) ends early when they click Stop
  let waitGen = 0;
  const stopWaiting = () => { waitGen++; };
  async function waitFor(test, seconds, what) {
    const end = Date.now() + seconds * 1000, gen0 = waitGen;
    let said = 0;
    while (Date.now() < end && waitGen === gen0) {
      try { if (await test()) return true; } catch (e) { /* not yet */ }
      if (what && Date.now() - said > 60000) {
        said = Date.now();
        toast(what);
        if (window.DZRealMap && window.DZRealMap.note) window.DZRealMap.note(what); // the top bar's job line, on the map page
      }
      await sleep(4000);
    }
    return false;
  }
  const FIXES = [
    { re: /Set your DayZ (game |Server )?folder|This needs DayZ Tools|DayZ Tools not found|ImageToPAA was not found|Publisher\.exe was not found/i,
      fix: async () => {
        const before = paths;
        const p = await rawCall('paths.detect');
        const found = Object.keys(PROGRAM).filter((k) => p && p[k] && p[k].ok && !(before && before[k] && before[k].ok));
        if (p) { paths = p; renderHealthSoon(); }
        return found.length ? `found ${found.map((k) => PROGRAM[k]).join(', ')} in Steam` : null;
      } },
    { re: /Stop (your )?DayZ Server first|Your DayZ Server is already running\. Stop it first/i,
      ask: 'Your DayZ Server is running, and it has to stop for this. Stop it now and carry on? (Anyone playing on it is disconnected.)',
      fix: async () => {
        await rawCall('server.stop');
        if (!(await waitFor(async () => !(await rawCall('server.status')).running, 40))) return null;
        serverRunning = false;
        return 'stopped DayZ Server first';
      } },
    { re: /Pick your server's mission/i,
      fix: async () => {
        const list = (paths && paths.missions) || [];
        const m = list.find((x) => /^dayzOffline\.chernarusplus$/i.test(x)) || list.find((x) => /^dayzOffline\./i.test(x)) || list[0];
        if (!m) return null;
        paths = await rawCall('paths.setMission', { mission: m });
        return `picked the server mission ${m}`;
      } },
    { re: /DayZ is still open/i, ask: 'DayZ is still open, and it has to start again for this. Close DayZ now and carry on?',
      fix: async () => { await rawCall('game.close', { which: 'game' }); await sleep(1500); return 'closed DayZ first'; } },
    { re: /DayZDiag is already running/i, ask: 'DayZDiag (DayZ\'s diag build) is still open. Close it now and carry on?',
      fix: async () => { await rawCall('game.close', { which: 'diag' }); await sleep(1500); return 'closed DayZDiag first'; } },
    { re: /NavMeshGenerator is already open/i, ask: 'NavMeshGenerator is still open. Close it now and carry on?',
      fix: async () => { await rawCall('game.close', { which: 'navmesh' }); await sleep(1500); return 'closed NavMeshGenerator first'; } },
    { re: /check your internet connection|Downloading the real-world data didn't work|Couldn't download|timed out|took too long to answer|No such host|connection (was )?(reset|refused|closed)|An error occurred while sending the request/i,
      fix: async () => { await sleep(5000); return 'waited a moment and tried again (the connection dropped)'; } },
    { re: /The P: work drive isn't mounted|P: is mounted but DayZ's game data isn't on it/i,
      ask: 'Packing a map needs DayZ Tools\' work drive (P:) with the game data on it. Open DayZ Tools now? In it, click Work Drive → Mount, then Extract Game Data. The app notices when P: is ready and carries on by itself.',
      fix: async () => {
        await rawCall('shell.url', { url: 'steam://rungameid/830640' });
        const ok = await waitFor(async () => !(await rawCall('realmap.state')).workDrive, 60 * 60, 'Waiting for the P: drive: in DayZ Tools, mount the work drive and extract the game data.');
        return ok ? 'the P: drive is ready' : null;
      } },
    { re: /being used by another process|The process cannot access the file/i,
      ask: 'A file the app needs is in use, most likely by DayZ or DayZ Server. Close DayZ and stop DayZ Server now, then try again?',
      fix: async () => {
        const did = [];
        try { if ((await rawCall('server.status')).running) { await rawCall('server.stop'); await waitFor(async () => !(await rawCall('server.status')).running, 40); serverRunning = false; did.push('stopped DayZ Server'); } } catch (e) { /* carry on */ }
        try { const r = await rawCall('game.close', { which: 'game' }); if (r && /^Closed/.test(r[0])) did.push('closed DayZ'); } catch (e) { /* not open */ }
        await sleep(2000);
        return did.length ? did.join(' and ') : 'waited for the file';
      } },
    { re: /^Build the mod first|That folder doesn't exist yet\. Build the mod first/i,
      fix: async () => ((await build()) ? 'built the mod first' : null) },
    { re: /Install the mod on the server (first|again)/i,
      fix: async () => { notifyResult(await rawCall('install.server', { mod: mod(), test: !!(last && last.test) })); return 'installed the mod on your server first'; } },
    { re: /Copy the mod to your DayZ game folder/i,
      fix: async () => { notifyResult(await rawCall('install.game', { mod: mod(), test: !!(last && last.test) })); return 'copied the mod to your DayZ folder first'; } },
  ];
  async function call(cmd, args) {
    try { return await rawCall(cmd, args); } catch (err) {
      const msg = (err && err.message) || '';
      if (NO_RETRY.has(cmd) || /^Stopp/.test(msg)) throw err;
      const f = FIXES.find((x) => x.re.test(msg));
      if (!f) throw err;
      if (f.ask) {
        let yes = false;
        try { yes = await rawCall('ui.ask', { text: f.ask }); } catch (e) { yes = false; }
        if (!yes) throw err;
      }
      let did = null;
      try { did = await f.fix(cmd, args, err); } catch (e) { did = null; }
      if (!did) throw err;
      notify(`Fixed it by itself: ${did}. Trying again…`);
      return rawCall(cmd, args);
    }
  }
  if (DESKTOP) {
    WV.addEventListener('message', (e) => {
      const m = e.data || {};
      if (m.id && pending.has(m.id)) {
        const p = pending.get(m.id);
        pending.delete(m.id);
        if (m.ok) p.resolve(m.result); else p.reject(new Error(m.error || 'Something went wrong'));
        setTimeout(otherWork, 0); // a save on another page may have just finished
      } else if (m.event === 'realmap.progress') {
        if (window.DZRealMap) window.DZRealMap.progress(m);
      } else if (m.event === 'debug.progress') {
        // finding what crashes a map: the try it is on
        dbgFind.text = m.text; dbgFind.fraction = m.fraction;
        const bar = document.getElementById('dbgFindBar'), t = document.getElementById('dbgFindText');
        if (bar && t) { bar.style.width = Math.round(m.fraction * 100) + '%'; t.textContent = m.text; } else if (ui.sec === 'debug') renderEditor();
      } else if (m.event === 'server.crashed') {
        // DayZ Server closed while it was still loading: the app has repaired the mission if it made it; say so, and
        // point at the Debug page (Find and fix) when that wasn't enough
        dbgCrash = m;
        dbg = null;
        crashedAt = Date.now();
        serverRunning = false;
        notify(m.text, m.repaired && m.repaired.length ? 'w' : 'e');
        renderNav();
        renderHealthSoon();
        if (ui.sec === 'debug') renderEditor();
      } else if (m.event === 'saveAndClose') {
        saveProject(false).then((ok) => { if (ok) call('app.close'); });
      }
    });
  }
  // the Debug page: what went wrong (filled from the desktop app), and errors on the page itself
  let dbg = null, dbgCrash = null, dbgCheck = null, dbgBusy = false;
  let fsr = null, fsBusy = false, fsLog = []; // Files on this PC: the last look through the folders, and what the clean-ups did
  const dbgFind = { running: false, repairing: false, text: '', fraction: 0, result: null, repair: null };
  const pageErrors = [];
  function pageError(what, err) {
    const message = (err && err.message) || String(err);
    pageErrors.unshift({ at: new Date().toLocaleTimeString(), what, message });
    pageErrors.length = Math.min(pageErrors.length, 30);
    if (DESKTOP) call('debug.log', { what, message, detail: err && err.stack ? String(err.stack).split('\n').slice(0, 3).join(' | ') : '' }).catch(() => {});
  }
  window.addEventListener('error', (e) => pageError('page', e.error || e.message));
  window.addEventListener('unhandledrejection', (e) => pageError('page', e.reason));
  // runs a desktop action, shows its error as a message instead of failing silently
  async function act(fn) {
    try { return await fn(); } catch (err) { notify(err.message, 'e'); return null; }
  }
  const doc = loadDoc(); // { path, dirty } of the open project file
  function loadDoc() { try { return Object.assign({ path: null, dirty: false }, JSON.parse(localStorage.getItem(STORE_DOC) || '{}')); } catch (e) { return { path: null, dirty: false }; } }
  function setDoc(path, dirty) {
    if (path !== undefined) doc.path = path;
    doc.dirty = dirty;
    try { localStorage.setItem(STORE_DOC, JSON.stringify(doc)); } catch (e) { /* ignore */ }
    updateTitle();
    if (typeof renderNext === 'function' && !dirty) setTimeout(renderNext, 0); // saved: the note may move on
  }
  function fileName(p) { return p ? p.split(/[\\/]/).pop() : ''; }
  // unsaved work outside the project (a settings file, loot tiers): the window warns before closing
  let otherUnsaved = '';
  function otherWork() {
    const s = [window.DZModSettings, window.DZRealMap, window.DZMap3D].map((m) => (m && m.unsaved ? m.unsaved() : '')).filter(Boolean).join(' and ');
    if (s !== otherUnsaved) { otherUnsaved = s; updateTitle(); }
  }
  if (DESKTOP) ['input', 'change', 'click', 'pointerup', 'keyup'].forEach((t) => document.addEventListener(t, () => setTimeout(otherWork, 0), true));
  function updateTitle() {
    const name = doc.path ? fileName(doc.path).replace(/\.dzmod(\.json)?$|\.json$/i, '') : (P.meta.name || 'Untitled') + ' (not saved)';
    if (DESKTOP) call('app.state', { title: name, dirty: doc.dirty, other: otherUnsaved }).catch(() => {});
    else document.title = (doc.dirty ? '● ' : '') + name + ' – DayZ AIO';
  }
  let paths = null;   // DayZ / server / tools folders (desktop)
  let built = null;   // last build written to disk (desktop): { dir, mod, client, at, edits }
  let edits = 0;      // changes to the project, to tell whether the last build is out of date
  let logs = null;    // last log read (desktop)
  const actionLog = []; // messages from install / sign / launch
  function notify(text, kind) {
    actionLog.unshift({ text, kind: kind || 'ok', at: new Date().toLocaleTimeString() });
    actionLog.length = Math.min(actionLog.length, 40);
    if (kind === 'e') toast(text);
    const box = $('#actionLog');
    if (box) box.innerHTML = actionLogHtml();
  }
  function actionLogHtml() {
    return actionLog.length ? actionLog.map((m) => `<div class="msg ${m.kind}"><small class="hint">${esc(m.at)}</small> ${esc(m.text)}</div>`).join('') : '<p class="hint">Results of each step show here.</p>';
  }
  async function ask(text) {
    if (DESKTOP) return act(() => call('ui.ask', { text }));
    return confirm(text);
  }

  // ------------------------------------------------------------ storage
  // (function declarations: load() runs before the rest of this file)
  function isObj(x) { return !!x && typeof x === 'object' && !Array.isArray(x); }
  // fills in settings added by newer versions and keeps everything the project already has
  function withDefaults(def, val) {
    if (val === undefined || val === null) return def;
    if (isObj(def)) {
      if (!isObj(val)) return def;
      const out = {};
      for (const k of Object.keys(def)) out[k] = withDefaults(def[k], val[k]);
      for (const k of Object.keys(val)) if (!(k in out)) out[k] = val[k];
      return out;
    }
    if (Array.isArray(def) && !Array.isArray(val)) return def;
    return val;
  }
  function newOverride() { return { cls: '', parent: '', section: 'CfgVehicles', addon: '', props: '', spawn: Object.assign(C.spawnDefaults('tools'), { enabled: false }) }; }
  function migrate(p) {
    const out = withDefaults(C.blankProject(), p);
    out.items = out.items.map((it) => withDefaults(C.makeItem(C.baseOf(it.base) || C.BASES[0], it.cls), it));
    out.overrides = out.overrides.map((o) => withDefaults(newOverride(), o));
    out.features.zones.list = out.features.zones.list.map((z) => withDefaults({ name: '', pos: '', radius: 100 }, z));
    out.removals = out.removals.map((r) => withDefaults({ type: '', pos: '', radius: 30, what: '' }, r));
    out.modded.mods = out.modded.mods.map((m) => withDefaults({ name: '', id: '', client: true, on: true }, m));
    out.vehicles = out.vehicles.map((v) => withDefaults({ type: '', pos: '', ori: '0', parts: '' }, v));
    return out;
  }
  function load() {
    try {
      const s = localStorage.getItem(STORE);
      if (s) {
        const p = migrate(JSON.parse(s));
        const a = JSON.parse(localStorage.getItem(STORE_ASSETS) || '{}');
        for (const [k, v] of Object.entries(a)) assets.set(k, fromB64(v));
        p.assets = p.assets.filter((x) => assets.has(x.path));
        return p;
      }
    } catch (e) { /* storage unavailable */ }
    return C.TEMPLATES['Blank mod']();
  }
  let saveTimer = 0;
  function save() {
    clearTimeout(saveTimer);
    saveTimer = setTimeout(() => {
      const write = () => {
        localStorage.setItem(STORE, JSON.stringify(P));
        let total = 0;
        const a = {};
        for (const x of P.assets) {
          const v = assets.get(x.path);
          if (!v) continue;
          total += v.length;
          if (total < 3e6) a[x.path] = toB64(v);
        }
        localStorage.setItem(STORE_ASSETS, JSON.stringify(a));
      };
      try { write(); } catch (e) {
        // storage full: drop the cached loot table and try again
        try { localStorage.removeItem(STORE_TYPES); write(); } catch (e2) { /* the Save button still works */ }
      }
    }, 300);
  }
  function toB64(u8) { let s = ''; for (let i = 0; i < u8.length; i += 0x8000) s += String.fromCharCode.apply(null, u8.subarray(i, i + 0x8000)); return btoa(s); }
  function fromB64(b) { const s = atob(b); const u = new Uint8Array(s.length); for (let i = 0; i < s.length; i++) u[i] = s.charCodeAt(i); return u; }

  function projectJson() {
    const a = {};
    for (const x of P.assets) if (assets.has(x.path)) a[x.path] = toB64(assets.get(x.path));
    return JSON.stringify({ app: 'DayZ AIO', project: P, assetData: a }, null, 1);
  }
  function openProject(text, path) {
    const j = JSON.parse(text);
    const p = migrate(j.project || j);
    assets.clear();
    for (const [k, v] of Object.entries(j.assetData || {})) assets.set(k, fromB64(v));
    P = p;
    built = null;
    Object.assign(ui, { item: 0, ov: 0, rec: 0, sec: 'mod', mapSel: null });
    setDoc(path || null, false);
    resetHistory();
    renderAll();
    toast('Opened ' + (fileName(path) || 'project'));
  }

  // ------------------------------------------------------------ undo / redo
  // Snapshots of the project (without file bytes, which stay in `assets`).
  const hist = { stack: [], i: -1, timer: 0, size: 0 };
  function resetHistory() {
    clearTimeout(hist.timer);
    hist.stack = [JSON.stringify(P)];
    hist.i = 0;
    hist.size = hist.stack[0].length;
    updateUndo();
  }
  function record() {
    clearTimeout(hist.timer);
    hist.timer = 0;
    const snap = JSON.stringify(P);
    if (snap === hist.stack[hist.i]) return;
    hist.stack.length = hist.i + 1;
    hist.stack.push(snap);
    hist.size = hist.stack.reduce((n, x) => n + x.length, 0);
    while (hist.stack.length > 2 && (hist.stack.length > 150 || hist.size > 3e7)) hist.size -= hist.stack.shift().length;
    hist.i = hist.stack.length - 1;
    updateUndo();
  }
  function recordSoon() { clearTimeout(hist.timer); hist.timer = setTimeout(record, 500); }
  function undo() {
    record();
    if (hist.i <= 0) return toast('Nothing to undo');
    hist.i--;
    restore('Undone');
  }
  function redo() {
    record();
    if (hist.i >= hist.stack.length - 1) return toast('Nothing to redo');
    hist.i++;
    restore('Redone');
  }
  function restore(msg) {
    P = JSON.parse(hist.stack[hist.i]);
    renderNav();
    renderEditor();
    if (!doc.dirty) setDoc(undefined, true);
    changed(true);
    updateUndo();
    toast(msg);
  }
  function updateUndo() {
    const u = $('#undoBtn'), r = $('#redoBtn');
    if (u) u.disabled = hist.i <= 0;
    if (r) r.disabled = hist.i >= hist.stack.length - 1;
  }
  const textField = (el) => !!el && (el.tagName === 'TEXTAREA' ||
    (el.tagName === 'INPUT' && !['checkbox', 'radio', 'button', 'file'].includes(el.type)));

  // ------------------------------------------------------------ loot table (types.xml)
  function setLootDb(text, file, fromCache) {
    const list = G.parseTypes(text);
    if (!list.length) throw new Error('No loot entries (<type name=...>) found in that file.');
    lootDb = { file, list, map: new Map(list.map((e) => [e.name, e])) };
    known = new Set([...C.CLASS_NAMES, ...list.map((e) => e.name)].map((n) => n.toLowerCase()));
    if (!fromCache) {
      try { localStorage.removeItem(STORE_TYPES); if (text.length < 1.5e6) localStorage.setItem(STORE_TYPES, JSON.stringify({ file, text })); } catch (e) { /* too big to cache */ }
    }
    classKey = '';
  }
  function loadCachedTypes() {
    try {
      const c = JSON.parse(localStorage.getItem(STORE_TYPES) || 'null');
      if (c && c.text) setLootDb(c.text, c.file, true);
    } catch (e) { /* no cache */ }
  }
  const lootUi = { q: '', cat: '', usage: '', changed: false, page: 0 };
  const LOOT_PAGE = 60;
  const lootGet = (name) => P.loot[name] || (lootDb && lootDb.map.get(name)) || {};
  function lootRows() {
    const names = new Set(lootDb ? lootDb.list.map((e) => e.name) : []);
    Object.keys(P.loot).forEach((n) => names.add(n));
    const q = lootUi.q.trim().toLowerCase();
    return [...names].filter((n) => {
      if (lootUi.changed && !P.loot[n]) return false;
      if (q && !n.toLowerCase().includes(q)) return false;
      const e = lootGet(n);
      if (lootUi.cat && e.category !== lootUi.cat) return false;
      if (lootUi.usage && !(e.usage || []).includes(lootUi.usage)) return false;
      return true;
    }).sort((a, b) => a.localeCompare(b));
  }
  // starts a change from the server's own values
  function lootEntry(name) {
    if (!P.loot[name]) {
      const base = lootDb && lootDb.map.get(name);
      if (!base) return null;
      const copy = JSON.parse(JSON.stringify(base));
      delete copy.name;
      P.loot[name] = copy;
    }
    return P.loot[name];
  }
  function lootEdit(name, f, value) {
    const e = lootEntry(name);
    if (!e) return;
    if (f === 'usage' || f === 'value') e[f] = value.split(',').map((x) => x.trim()).filter(Boolean);
    else e[f] = value === '' ? '' : Number(value);
  }

  // class names for autocomplete: your items, then the loaded loot table (or a built-in list)
  let classKey = '';
  function updateClassList() {
    const own = P.items.map((i) => i.cls).filter(Boolean);
    const key = own.join(' ') + '|' + (lootDb ? lootDb.list.length : 0);
    if (key === classKey) return;
    classKey = key;
    const all = [...new Set([...own, ...(lootDb ? lootDb.list.map((e) => e.name) : []), ...C.CLASS_NAMES])].sort((a, b) => a.localeCompare(b));
    $('#classList').innerHTML = all.map((n) => `<option value="${esc(n)}">`).join('');
  }

  // ------------------------------------------------------------ paths
  function getPath(o, k) { return k.split('.').reduce((a, x) => (a == null ? a : a[x]), o); }
  function setPath(o, k, v) {
    const ks = k.split('.');
    const leaf = ks.pop();
    const t = ks.reduce((a, x) => a[x], o);
    t[leaf] = v;
  }

  // ------------------------------------------------------------ widgets
  function fld(label, key, val, o = {}) {
    const a = `data-k="${key}" ${o.rl ? 'data-rl="1"' : ''} ${o.list ? `list="${o.list}"` : ''} placeholder="${esc(o.ph || '')}" ${o.on ? `data-on="${o.on}"` : ''}`;
    const input = o.area
      ? `<textarea ${a} ${o.mono ? 'class="mono" spellcheck="false"' : ''}>${esc(val)}</textarea>`
      : `<input type="${o.num ? 'number' : 'text'}" ${o.num ? 'step="any"' : ''} ${a} value="${esc(val)}" spellcheck="false">`;
    return `<label class="field ${o.wide ? 'wide' : ''}"><span>${label}</span>${input}${o.hint ? `<small class="hint">${o.hint}</small>` : ''}</label>`;
  }
  function chk(key, val, title, sub, rr) {
    return `<label class="check"><input type="checkbox" data-k="${key}" data-t="bool" ${val ? 'checked' : ''} ${rr ? 'data-rr="1"' : ''}><span><b>${title}</b>${sub ? `<small>${sub}</small>` : ''}</span></label>`;
  }
  function sel(label, key, val, options, o = {}) {
    const opts = options.map((x) => (Array.isArray(x) ? x : [x, x])).map(([v, l]) => `<option value="${esc(v)}" ${String(v) === String(val) ? 'selected' : ''}>${esc(l)}</option>`).join('');
    return `<label class="field ${o.wide ? 'wide' : ''}"><span>${label}</span><select data-k="${key}" ${o.rr ? 'data-rr="1"' : ''} ${o.rl ? 'data-rl="1"' : ''}>${opts}</select>${o.hint ? `<small class="hint">${o.hint}</small>` : ''}</label>`;
  }
  function chips(key, arr, options) {
    return `<div class="chips">${options.map((v) => `<label><input type="checkbox" data-k="${key}" data-t="set" data-v="${esc(v)}" ${(arr || []).includes(v) ? 'checked' : ''}>${esc(v)}</label>`).join('')}</div>`;
  }
  function linesArea(label, key, arr, o = {}) {
    return `<label class="field ${o.half ? '' : 'wide'}"><span>${label}</span><textarea data-k="${key}" data-t="lines" ${o.mono ? 'class="mono" style="min-height:150px"' : ''} placeholder="${esc(o.ph || '')}" spellcheck="false">${esc((arr || []).join('\n'))}</textarea>${o.hint ? `<small class="hint">${o.hint}</small>` : ''}</label>`;
  }
  // a page's title, with the part of the menu it's in above it
  const head = (title, text) => {
    const group = (NAV_GROUPS.find(([, ids]) => ids.includes(ui.sec)) || [''])[0];
    return `<header>${group ? `<small class="kicker">${group}</small>` : ''}<h1>${title}</h1>${text ? `<p>${text}</p>` : ''}</header>`;
  };
  const empty = (title, text, btn) => `<div class="empty"><b>${title}</b><p>${text}</p>${btn}</div>`;

  const filled = (a) => (a || []).filter((x) => String(x).trim());
  function spawnEd(prefix, s, title) {
    const withHtml = `<details ${filled(s.attach).length || filled(s.cargo).length ? 'open' : ''} style="margin-top:12px"><summary>Spawns with attachments or things inside (cfgspawnabletypes.xml)</summary>
      <div class="grid two" style="margin-top:8px">
        ${linesArea('Attached', prefix + '.attach', s.attach, { half: 1, ph: 'Mag_AKM_30Rnd, 50\nAK_WoodBttstck', hint: 'One per line. Add a chance in %: <code>ClassName, 50</code>. No number = always.' })}
        ${linesArea('In its cargo', prefix + '.cargo', s.cargo, { half: 1, ph: 'BandageDressing, 30\nApple, 20' })}
      </div></details>`;
    return `<div class="card"><h3>Loot spawns (types.xml)</h3>
      ${chk(prefix + '.enabled', s.enabled, title || 'Spawn as loot on the map', 'Writes an entry in server/types.xml. Instructions to add it to your server are in README.txt.', true)}
      ${s.enabled ? `<div class="grid">
        ${fld('How many on the map', prefix + '.nominal', s.nominal, { num: 1, hint: 'nominal' })}
        ${fld('Respawn when fewer than', prefix + '.min', s.min, { num: 1, hint: 'min' })}
        ${fld('Stays on the ground (seconds)', prefix + '.lifetime', s.lifetime, { num: 1, hint: '14400 = 4 hours' })}
        ${fld('Restock delay (seconds)', prefix + '.restock', s.restock, { num: 1 })}
        ${fld('Min quantity %', prefix + '.quantmin', s.quantmin, { num: 1, hint: '-1 = default' })}
        ${fld('Max quantity %', prefix + '.quantmax', s.quantmax, { num: 1, hint: '-1 = default' })}
        ${sel('Loot category', prefix + '.category', s.category, C.CATEGORIES)}
        ${fld('Priority (cost)', prefix + '.cost', s.cost, { num: 1 })}
      </div>
      <p class="hint" style="margin-top:12px">Where it spawns</p>${chips(prefix + '.usage', s.usage, C.USAGES)}
      <p class="hint" style="margin-top:12px">Map tier (Tier1 = coast, Tier4 = far north-west). None ticked = any tier.</p>${chips(prefix + '.value', s.value, C.VALUES)}` : ''}
      ${withHtml}
    </div>`;
  }

  // ------------------------------------------------------------ sections
  // the menu, in groups; each page: [id, label, count or '!' shown next to it]
  const NAV_GROUPS = [
    ['Mod', ['mod', 'items', 'tweaks', 'crafting', 'scripts', 'assets']],
    ['Server', ['gameplay', 'loadout', 'vehicles', 'admin', 'loot', 'events', 'server', 'modded', 'modsettings']],
    ['Map', ['world', 'realmap']],
    ['Finish', ['build', 'test', 'debug', 'storage']],
  ];
  const SECTIONS = [
    ['mod', 'Mod details', () => ''],
    ['items', 'New items', () => P.items.length],
    ['tweaks', 'Change vanilla', () => P.overrides.length],
    ['loot', 'Loot editor', () => Object.keys(P.loot).length || ''],
    ['crafting', 'Crafting', () => P.recipes.length],
    ['loadout', 'Spawn loadout', () => (P.loadout.enabled ? 'on' : '')],
    ['gameplay', 'Gameplay', () => {
      const f = P.features;
      return [f.noStamina, f.noVitals, f.killfeed, f.joinLeave, f.baseNoDamage, f.tentsNoDamage, f.weather !== 'dynamic', f.time.mode !== 'normal',
        f.restart.enabled, f.zones.enabled, f.welcome.enabled, f.broadcast.enabled, f.airdrop.enabled].filter(Boolean).length || '';
    }],
    ['vehicles', 'Vehicles', () => P.vehicles.length || ''],
    ['admin', 'Admin tools', () => (P.admin.enabled ? G.adminIds(P).length || '!' : '')],
    ['events', 'Events', () => Object.keys(P.events).length || ''],
    ['server', 'Server settings', () => (G.SERVER_SETTINGS.filter(([k, t]) => G.cfgValue(t, P.server[k]) != null).length +
      G.GLOBALS.filter((g) => String(P.globals[g.name] ?? '').trim() !== '').length) || ''],
    ['modded', 'Modded server', () => (P.modded.enabled ? P.modded.mods.filter((m) => m.on !== false && String(m.name).trim()).length || 'on' : '')],
    ['modsettings', 'Mod settings', () => ''],
    ['world', 'Map editor', () => P.objects.length + P.removals.length || ''],
    ['realmap', 'Real-world map', () => ''],
    ['scripts', 'Custom code', () => ['game', 'world', 'mission'].filter((k) => P.scripts[k].trim()).length || ''],
    ['assets', 'Files & textures', () => P.assets.length],
    ['build', 'Build & export', () => (last && last.errors.length ? '!' : '')],
    ['test', 'Test in DayZ', () => (paths && !(paths.dayz.ok && paths.server.ok) ? '!' : '')],
    ['debug', 'Debug', () => (dbgCrash ? '!' : '')],
    ['storage', 'Files on this PC', () => (fsr && !fsr.failed && fsProblems(fsr).some((x) => x.kind !== 'ok') ? '!' : '')],
  ];

  const R = {};

  R.mod = () => `${head('Make a DayZ mod', 'Fill in the parts you want and leave the rest empty. Click <b>Files</b> at the top to see the real mod files as you go. When you\'re done, click <b>Build mod</b> to get a ready-to-use @mod folder with a packed .pbo' + (DESKTOP ? ', then test it in DayZ from the <b>Test in DayZ</b> page.' : '.'))}
    <div class="card"><h3>Your mod</h3><div class="grid two">
      ${fld('Mod name', 'meta.name', P.meta.name, { hint: 'Letters, numbers and _ only. Used as the folder and class prefix.', on: 'name' })}
      ${fld('Author', 'meta.author', P.meta.author)}
      ${fld('Version', 'meta.version', P.meta.version)}
      ${fld('Description', 'meta.description', P.meta.description, { area: 1, wide: 1 })}
    </div></div>
    <div class="card"><h3>What do you want your mod to do?</h3><div class="grid two">
      ${[['items', 'Add new items', 'Clothing, backpacks, weapons, food, tools and containers with your own names, stats and textures.'],
        ['tweaks', 'Change vanilla items', 'Stack sizes, weights, cargo sizes, or guns that spawn with a magazine.'],
        ['loot', 'Change loot spawns', 'Load your server\'s types.xml and change how much of anything spawns, in bulk.'],
        ['crafting', 'Add crafting recipes', 'Combine two items to make something new.'],
        ['loadout', 'Spawn loadout', 'What fresh spawns start with, and where they spawn.'],
        ['gameplay', 'Gameplay', 'Safe zones, kill feed, raid protection, restart warnings, unlimited stamina, locked time and weather.'],
        ['server', 'Server settings', 'Server name, slots, first person only, day and night speed (serverDZ.cfg).'],
        ['world', 'Edit the map', 'Place buildings and props, remove trees, rocks and buildings, drag safe zones and spawn points on a zoomable map.'],
        ['modded', 'Run a modded server', 'Workshop mods in load order, the map, keys and a start_server.bat, set up for you.'],
        ['scripts', 'Anything else', 'Write your own Enforce Script with ready-made starting points.']]
        .map(([s, t, d]) => `<button class="it" data-act="go" data-v="${s}" style="text-align:left"><b>${t}</b><br><small class="hint">${d}</small></button>`).join('')}
    </div></div>
    <div class="card"><h3>Advanced</h3>
      <p class="hint">Addons your mod loads after (worked out from your items): <code>${esc(G.requiredAddons(P).join(', '))}</code></p>
      <div class="grid two">${fld('Extra required addons', 'meta.extraAddons', P.meta.extraAddons, { ph: 'e.g. DZ_Vehicles_Wheeled, CF', hint: 'Other mods or vanilla addons yours depends on, comma separated.' })}</div>
    </div>
    ${DESKTOP ? `<div class="card"><h3>Recent projects</h3><div id="recent" class="list" style="position:static;max-height:none"></div>
      ${associated ? '' : '<div class="row" style="margin-top:12px"><button class="small" data-act="associate">Open .dzmod files with DayZ AIO</button><small class="hint">Then double-click a project file to open it here.</small></div>'}</div>` : ''}`;

  function baseSelect(it, i) {
    const groups = {};
    C.BASES.forEach((b) => { (groups[b.group] = groups[b.group] || []).push(b); });
    const opts = Object.entries(groups).map(([g, bs]) => `<optgroup label="${esc(g)}">${bs.map((b) => `<option value="${b.base}" ${!it.custom && it.base === b.base ? 'selected' : ''}>${esc(b.label)} (${b.base})</option>`).join('')}</optgroup>`).join('');
    return `<div class="field wide"><span>Based on</span>
      <input type="search" data-on="basefilter" placeholder="Search ${C.BASES.length} items: jacket, AKM, beans… (Enter picks the first)" aria-label="Search base items" spellcheck="false">
      <select data-on="base" data-i="${i}" aria-label="Based on">${opts}<option value="__custom" ${it.custom ? 'selected' : ''}>Other vanilla or modded class (type it)…</option></select>
      <small class="hint">Your item copies the model and behaviour of this item, then you change what you want.</small></div>`;
  }

  R.items = () => {
    const h = head('New items', 'Every new item copies an existing one (its model and how it works) and changes its name, stats, textures and loot spawns.');
    if (!P.items.length) return h + empty('No items yet', 'Add your first item: a retextured hoodie, a bigger backpack, a new food…', '<button class="primary" data-act="add-item">Add an item</button>');
    ui.item = Math.min(ui.item, P.items.length - 1);
    const i = ui.item, it = P.items[i], k = `items.${i}`;
    const food = it.kind === 'food' || it.kind === 'drink';
    return h + `<div class="split"><div class="list" id="list">${itemList()}</div><div>
      <div class="card"><h3>Basics</h3><div class="grid two">
        ${baseSelect(it, i)}
        ${it.custom ? `${fld('Base class', k + '.base', it.base, { ph: 'e.g. Raincoat_ColorBase', rl: 1, list: 'classList' })}
          ${sel('Config section', k + '.section', it.section, C.SECTIONS, { hint: 'Weapons use CfgWeapons, magazines/ammo CfgMagazines, everything else CfgVehicles.' })}
          ${fld('Comes from addon', k + '.addon', it.addon, { ph: 'e.g. DZ_Characters_Tops', hint: 'The CfgPatches name of the vanilla/mod addon that defines the base class.' })}
          ${sel('Kind of item', k + '.kind', it.kind, C.KINDS, { rr: 1 })}` : ''}
        ${fld('Class name', k + '.cls', it.cls, { rl: 1, hint: 'Unique ID used in types.xml, loadouts and admin tools.' })}
        ${fld('Name in game', k + '.displayName', it.displayName, { rl: 1, ph: 'Camo Hoodie' })}
        ${fld('Description', k + '.description', it.description, { area: 1, wide: 1 })}
      </div></div>
      <div class="card"><h3>Stats</h3><p class="hint">Leave a box empty to keep the base item's value.</p><div class="grid">
        ${fld('Weight (grams)', k + '.weight', it.weight, { num: 1 })}
        ${fld('Inventory width', k + '.sizeW', it.sizeW, { num: 1 })}
        ${fld('Inventory height', k + '.sizeH', it.sizeH, { num: 1 })}
        ${fld('Storage width (cargo)', k + '.cargoW', it.cargoW, { num: 1, hint: 'For bags, clothes, containers' })}
        ${fld('Storage height (cargo)', k + '.cargoH', it.cargoH, { num: 1 })}
        ${fld('Health (hitpoints)', k + '.health', it.health, { num: 1 })}
        ${it.kind === 'clothing' || it.kind === 'backpack' ? fld('Warmth (heat isolation 0-1)', k + '.heat', it.heat, { num: 1 }) : ''}
        ${fld('Max quantity / stack', k + '.quantMax', it.quantMax, { num: 1, hint: 'Ammo, rags, liquids…' })}
      </div>${num(it.quantMax) ? chk(k + '.stackable', it.stackable, 'Can be split into smaller stacks') : ''}</div>
      ${food ? `<div class="card"><h3>Food values (per full item)</h3><div class="grid">
        ${fld('Energy (kcal)', k + '.nutrition.energy', it.nutrition.energy, { num: 1 })}
        ${fld('Water (ml)', k + '.nutrition.water', it.nutrition.water, { num: 1 })}
        ${fld('Stomach fill', k + '.nutrition.fullness', it.nutrition.fullness, { num: 1, hint: 'Higher fills you up faster' })}
        ${fld('Toxicity', k + '.nutrition.toxicity', it.nutrition.toxicity, { num: 1, hint: '0 = safe' })}
      </div></div>
      <div class="card"><h3>Effects when eaten or drunk</h3><p class="hint">Scaled by how much is eaten: the whole item gives the full amount. Negative numbers hurt.</p><div class="grid">
        ${fld('Health', k + '.effects.health', it.effects.health, { num: 1, hint: 'Players have 100' })}
        ${fld('Blood (ml)', k + '.effects.blood', it.effects.blood, { num: 1, hint: 'Players have 5000' })}
        ${fld('Shock', k + '.effects.shock', it.effects.shock, { num: 1, hint: 'Positive = less shock' })}
      </div>
      ${chk(k + '.effects.cure', it.effects.cure, 'Cures sickness', 'Removes every disease and infection (cholera, salmonella, flu, wound infection…).')}
      ${chk(k + '.effects.bleeding', it.effects.bleeding, 'Stops bleeding')}</div>` : ''}
      <div class="card"><h3>Textures</h3>
        <p class="hint">One box per texture slot of the base model. Upload .paa files on <b>Files &amp; textures</b> and pick them here. Vanilla textures work too, like <code>dz\\characters\\tops\\data\\hoodie_black_co.paa</code>.</p>
        <div class="grid two">${(it.textures || []).map((t, n) => fld('Slot ' + (n + 1), `${k}.textures.${n}`, t, { list: 'assetList', ph: 'data/my_texture_co.paa' })).join('')}</div>
        <div class="row" style="margin-top:10px"><button class="small" data-act="tex-add">Add slot</button><button class="small" data-act="tex-del" ${!(it.textures || []).length ? 'disabled' : ''}>Remove slot</button><button class="small" data-act="tex-fill">Copy slot 1 to all</button></div>
      </div>
      ${spawnEd(k + '.spawn', it.spawn)}
      <div class="card"><h3>Colour variants</h3>
        <p class="hint">Makes a copy of this item for each colour, with its own class name, name and texture. Put <code>{color}</code> in the texture path where the colour goes.</p>
        <div class="grid two">
          <label class="field"><span>Colours, comma separated</span><input id="varNames" placeholder="Black, Green, Tan" spellcheck="false"></label>
          <label class="field"><span>Texture path (all slots)</span><input id="varTex" list="assetList" placeholder="data/hoodie_{color}_co.paa" spellcheck="false"></label>
        </div>
        <div class="row" style="margin-top:10px"><button data-act="variants">Make variants</button><small class="hint">Creates ${esc(it.cls || 'Item')}_Black, ${esc(it.cls || 'Item')}_Green…</small></div>
      </div>
      <div class="card"><h3>Extra config lines</h3>
        ${fld('Anything else for this class (raw config.cpp)', k + '.extra', it.extra, { area: 1, mono: 1, wide: 1, ph: 'repairableWithKits[] = {5, 2};\nrepairCosts[] = {30, 25};\ninventorySlot[] = {"Body"};' })}
      </div>
      <div class="row"><button data-act="dup-item">Duplicate item</button><button class="danger" data-act="del-item">Delete item</button></div>
    </div></div>`;
  };
  function num(v) { return v === '' || v == null ? null : Number(v); }
  function itemList() {
    return P.items.map((it, n) => `<button class="it" data-act="sel-item" data-v="${n}" aria-current="${n === ui.item}">${esc(it.displayName || it.cls || 'New item')}<small>${esc(it.cls)} · ${esc(it.base)}</small></button>`).join('') + '<button data-act="add-item">+ Add item</button>';
  }

  R.tweaks = () => {
    const h = head('Change vanilla items', 'Change config values of items already in the game (stack size, weight, cargo), or how often they spawn as loot.');
    if (!P.overrides.length) return h + empty('Nothing changed yet', 'Pick a vanilla item by its class name, then change its config or its loot settings.', '<button class="primary" data-act="add-ov">Change a vanilla item</button>');
    ui.ov = Math.min(ui.ov, P.overrides.length - 1);
    const i = ui.ov, o = P.overrides[i], k = `overrides.${i}`;
    const quick = [['Stack size', 'varQuantityMax = 20;'], ['Weight', 'weight = 500;'], ['Cargo space', 'itemsCargoSize[] = {6, 6};'], ['Inventory size', 'itemSize[] = {2, 2};'], ['Can\'t be spawned (scope 1)', 'scope = 1;']];
    return h + `<div class="split"><div class="list" id="list">${ovList()}</div><div>
      <div class="card"><h3>Which item</h3><div class="grid two">
        ${fld('Vanilla class name', k + '.cls', o.cls, { rl: 1, ph: 'e.g. Rag, Hatchet, AKM', list: 'classList' })}
        ${sel('Config section', k + '.section', o.section, C.SECTIONS)}
      </div></div>
      <div class="card"><h3>Change its config (optional)</h3>
        <p class="hint">DayZ needs the class's <b>real parent</b> and the <b>addon</b> it comes from, exactly as in the game's config (look it up in DayZ Tools → P: drive, or a config dump). A wrong parent stops the game from loading.</p>
        <div class="grid two">
          ${fld('Its parent class', k + '.parent', o.parent, { ph: 'e.g. Inventory_Base' })}
          ${fld('Comes from addon', k + '.addon', o.addon, { ph: 'e.g. DZ_Gear_Tools' })}
          ${fld('Values to change', k + '.props', o.props, { area: 1, mono: 1, wide: 1, ph: 'varQuantityMax = 20;\nweight = 300;' })}
        </div>
        <div class="row" style="margin-top:8px">${quick.map(([l, v]) => `<button class="small" data-act="ins-prop" data-v="${esc(v)}">+ ${l}</button>`).join('')}</div>
      </div>
      ${spawnEd(k + '.spawn', o.spawn, 'Change its loot spawns')}
      <p class="hint">Tip: the <b>Loot editor</b> changes loot spawns for many vanilla items at once.</p>
      <div class="row"><button class="danger" data-act="del-ov">Remove this change</button></div>
    </div></div>`;
  };
  function ovList() {
    return P.overrides.map((o, n) => `<button class="it" data-act="sel-ov" data-v="${n}" aria-current="${n === ui.ov}">${esc(o.cls || 'Vanilla item')}<small>${[o.props.trim() ? 'config' : '', o.spawn.enabled ? 'loot' : ''].filter(Boolean).join(' + ') || 'no changes yet'}</small></button>`).join('') + '<button data-act="add-ov">+ Change another</button>';
  }

  R.crafting = () => {
    const h = head('Crafting recipes', 'Players drag one ingredient onto the other (or combine them in hands) to craft the result.');
    if (!P.recipes.length) return h + empty('No recipes yet', 'Add a recipe: two ingredients in, one item out.', '<button class="primary" data-act="add-rec">Add a recipe</button>');
    ui.rec = Math.min(ui.rec, P.recipes.length - 1);
    const i = ui.rec, r = P.recipes[i], k = `recipes.${i}`;
    const uses = [['destroy', 'Used up (deleted)'], ['amount', 'Uses some of its quantity'], ['keep', 'Kept (a tool)']];
    const ing = (n) => `<div class="card"><h3>Ingredient ${n + 1}</h3><div class="grid two">
        ${fld('Item class names', `${k}.ing.${n}.items`, r.ing[n].items, { wide: 1, ph: 'Rag, BandageDressing', hint: 'Separate with commas: any of them will work.' })}
        ${sel('What happens to it', `${k}.ing.${n}.use`, r.ing[n].use, uses, { rr: 1 })}
        ${r.ing[n].use === 'amount' ? fld('Amount used', `${k}.ing.${n}.amount`, r.ing[n].amount, { num: 1 }) : ''}
      </div></div>`;
    return h + `<div class="split"><div class="list" id="list">${recList()}</div><div>
      <div class="card"><h3>Recipe</h3><div class="grid two">
        ${fld('Name shown in game', k + '.name', r.name, { rl: 1, wide: 1, ph: 'Craft torch' })}
      </div></div>
      ${ing(0)}${ing(1)}
      <div class="card"><h3>Result</h3><div class="grid">
        ${fld('Result class name', k + '.result', r.result, { rl: 1, ph: 'Torch', hint: 'Can be one of your own new items.', list: 'classList' })}
        ${fld('How many', k + '.count', r.count, { num: 1 })}
        ${fld('Crafting time (seconds)', k + '.seconds', r.seconds, { num: 1 })}
      </div>${chk(k + '.instant', r.instant, 'Instant (no crafting animation)')}<p class="hint">Results are placed on the ground next to the player.</p></div>
      <div class="row"><button class="danger" data-act="del-rec">Delete recipe</button></div>
    </div></div>`;
  };
  function recList() {
    return P.recipes.map((r, n) => `<button class="it" data-act="sel-rec" data-v="${n}" aria-current="${n === ui.rec}">${esc(r.name || 'Recipe ' + (n + 1))}<small>→ ${esc(r.result || '?')}</small></button>`).join('') + '<button data-act="add-rec">+ Add recipe</button>';
  }

  R.loadout = () => {
    const lo = P.loadout;
    return head('Spawn loadout', 'What fresh spawns start with. Works with any mission\'s init.c, because it runs after the mission\'s own starting gear.') +
      `<div class="card">${chk('loadout.enabled', lo.enabled, 'Give fresh spawns a custom loadout', '', true)}
      ${lo.enabled ? `${chk('loadout.clear', lo.clear, 'Remove the default spawn clothes first', 'Otherwise your items are added to what they already have.')}
      ${chk('loadout.fullStats', lo.fullStats, 'Start fed and hydrated', 'Fresh spawns begin with full food and water.')}
      <div class="grid two">
        ${linesArea('Items, one per line', 'loadout.items', lo.items, { mono: 1, ph: 'TShirt_Black\nJeans_Blue\nMountainBag_Green: BandageDressing, Apple', hint: 'To put things inside or on an item: <code>Item: Thing1, Thing2</code>. Clothes are worn automatically when the slot is free.' })}
        <div class="field wide"><span>Add an item</span><div class="row"><input id="loAdd" list="classList" placeholder="Start typing a class name, then Enter" spellcheck="false" style="flex:1"><button class="small" data-act="lo-add">Add</button></div></div>
        ${fld('In hands', 'loadout.hands', lo.hands, { wide: 1, list: 'classList', ph: 'M4A1: Mag_STANAG_30Rnd, M4_OEBttstck, M4_PlasticHndgrd', hint: 'Weapon or item to hold, with attachments after a colon.' })}
      </div>
      <p class="hint" style="margin-top:10px">Presets:</p><div class="row">${Object.keys(C.LOADOUT_PRESETS).map((n) => `<button class="small" data-act="preset" data-v="${esc(n)}">${esc(n)}</button>`).join('')}</div>` : ''}
      </div>
      ${lo.enabled ? `<div class="card"><h3>Spawn points</h3>
        ${linesArea('Where fresh spawns appear, one per line', 'loadout.points', lo.points, { mono: 1, ph: '11800 12400\n6500 2500', hint: 'Map coordinates <code>x z</code> (or <code>x y z</code> copied from an admin tool or iZurvive). Each new player gets one at random, placed on the ground. Leave empty for the map\'s normal spawns.' })}
      </div>` : ''}`;
  };

  R.gameplay = () => {
    const f = P.features, z = f.zones, rs = f.restart;
    return head('Gameplay', 'Common server features, ready to switch on. For serverDZ.cfg settings (name, slots, day length) see <b>Server settings</b>.') +
      `<div class="card"><h3>Players</h3>
        ${chk('features.noStamina', f.noStamina, 'Unlimited stamina', 'Sprint forever. Players need the mod too (client + server).')}
        ${chk('features.noVitals', f.noVitals, 'No hunger or thirst', 'Food and water stay full.')}
        ${chk('features.killfeed', f.killfeed, 'Kill feed', 'Tells everyone who killed who, with what weapon and from how far.')}
        ${chk('features.joinLeave', f.joinLeave, 'Join and leave messages', 'Tells everyone when a player connects or leaves.')}
      </div>
      <div class="card"><h3>Safe zones</h3>
        ${chk('features.zones.enabled', z.enabled, 'Add safe zones', 'Round areas such as a trader or a spawn town. Checked every 2 seconds.', true)}
        ${z.enabled ? `${chk('features.zones.god', z.god, 'Players can\'t be hurt inside')}
          ${chk('features.zones.message', z.message, 'Tell players when they enter or leave')}
          ${chk('features.zones.clearAI', z.clearAI, 'Remove infected and animals inside', 'Checked every 10 seconds.')}
          ${z.list.length ? `<div class="scroll"><table><thead><tr><th>Name</th><th>Centre (x z)</th><th>Radius (m)</th><th></th></tr></thead><tbody>
            ${z.list.map((x, n) => `<tr><td><input data-k="features.zones.list.${n}.name" value="${esc(x.name)}" aria-label="Zone name" placeholder="Green Mountain trader"></td>
              <td><input data-k="features.zones.list.${n}.pos" value="${esc(x.pos)}" aria-label="Centre" placeholder="3700 6000" spellcheck="false"></td>
              <td style="width:120px"><input type="number" step="any" data-k="features.zones.list.${n}.radius" value="${esc(x.radius)}" aria-label="Radius"></td>
              <td style="width:50px"><button class="small danger" data-act="del-zone" data-v="${n}" aria-label="Remove zone">✕</button></td></tr>`).join('')}
          </tbody></table></div>` : ''}
          <div class="row" style="margin-top:10px"><button data-act="add-zone">+ Add zone</button></div>
          <p class="hint" style="margin-top:8px">Positions are map coordinates (x and z) from iZurvive or an admin tool.</p>` : ''}
      </div>
      <div class="card"><h3>Bases</h3>
        ${chk('features.baseNoDamage', f.baseNoDamage, 'Walls, gates and watchtowers can\'t be destroyed', 'No raiding by force. Players can still dismantle their own builds.')}
        ${chk('features.tentsNoDamage', f.tentsNoDamage, 'Tents can\'t be destroyed')}
      </div>
      <div class="card"><h3>Time and weather</h3><div class="grid two">
        ${sel('Weather', 'features.weather', f.weather, [['dynamic', 'Normal (changes over time)'], ['clear', 'Always clear and sunny'], ['overcast', 'Always cloudy, no rain'], ['rain', 'Always raining'], ['fog', 'Always foggy']])}
        ${sel('Time of day', 'features.time.mode', f.time.mode, [['normal', 'Normal day and night'], ['fixed', 'Always the same time']], { rr: 1 })}
        ${f.time.mode === 'fixed' ? fld('Hour (0-23)', 'features.time.hour', f.time.hour, { num: 1, hint: '12 = midday. The clock is set back every 10 minutes.' }) : ''}
      </div><p class="hint" style="margin-top:8px">Newer servers may also have a weather.json in the mission folder. If the weather still changes, remove or edit that file.</p></div>
      <div class="card"><h3>Restart warnings</h3>
        ${chk('features.restart.enabled', rs.enabled, 'Warn everyone before a restart', 'Counted from when the server starts. Your host or restart tool still does the restart itself.', true)}
        ${rs.enabled ? `<div class="grid two">
          ${fld('Server restarts every (hours)', 'features.restart.hours', rs.hours, { num: 1 })}
          ${fld('Warn this many minutes before', 'features.restart.warnings', rs.warnings, { ph: '30, 15, 5, 1' })}
        </div>` : ''}
      </div>
      <div class="card"><h3>Welcome message</h3>
        ${chk('features.welcome.enabled', f.welcome.enabled, 'Show a message when a player joins', '', true)}
        ${f.welcome.enabled ? `<div class="grid two">
          ${fld('Title', 'features.welcome.title', f.welcome.title)}
          ${fld('Seconds on screen', 'features.welcome.seconds', f.welcome.seconds, { num: 1 })}
          ${fld('Message', 'features.welcome.text', f.welcome.text, { area: 1, wide: 1, hint: '<code>{name}</code> becomes the player\'s name.' })}
        </div>` : ''}
      </div>
      ${airdropCard()}
      <div class="card"><h3>Server messages</h3>
        ${chk('features.broadcast.enabled', f.broadcast.enabled, 'Show rotating messages to everyone', 'Rules, Discord link, restart times…', true)}
        ${f.broadcast.enabled ? `<div class="grid two">
          ${fld('Title', 'features.broadcast.title', f.broadcast.title)}
          ${fld('Every (minutes)', 'features.broadcast.minutes', f.broadcast.minutes, { num: 1 })}
          ${linesArea('Messages, one per line', 'features.broadcast.messages', f.broadcast.messages, { ph: 'Join our Discord: discord.gg/yourcode\nNo KOS in safe zones.' })}
        </div>` : ''}
      </div>`;
  };

  R.loot = () => {
    const h = head('Loot editor', 'Change how much of anything spawns, where, and for how long. Load your server\'s types.xml, change what you want, and only the items you change are written to your mod\'s types.xml (it overrides the server\'s own entries).');
    const n = Object.keys(P.loot).length;
    const loadBtns = DESKTOP
      ? `<button data-act="loot-server" ${paths && paths.server.ok ? '' : 'disabled title="Set your DayZ Server folder on Test in DayZ first"'}>${lootDb ? 'Reload' : 'Load'} from my server</button><button data-act="loot-pick">Open a types.xml…</button>`
      : '<button data-act="loot-pick">Open types.xml…</button>';
    const src = lootDb
      ? `<p class="hint">${lootDb.list.length} item${lootDb.list.length === 1 ? '' : 's'} from <code>${esc(lootDb.file)}</code>. ${n} changed.</p>`
      : `<p class="hint">Load a types.xml to see every lootable item. ${DESKTOP ? 'It\'s in your server\'s <code>mpmissions\\&lt;mission&gt;\\db</code> folder.' : 'Find it in your server\'s <code>mpmissions/&lt;mission&gt;/db</code> folder.'}${n ? ` Your project already changes ${n} item${n > 1 ? 's' : ''}:` : ''}</p>`;
    if (!lootDb && !n) return h + `<div class="card wide"><h3>Loot table</h3>${src}<div class="row">${loadBtns}</div></div>`;
    const cats = [...new Set([...C.CATEGORIES, ...(lootDb ? lootDb.list.map((e) => e.category).filter(Boolean) : [])])].sort();
    return h + `<div class="card wide"><h3>Loot table</h3>${src}<div class="row">${loadBtns}</div>
      <div class="row" style="margin:14px 0 6px">
        <input type="search" data-on="lootq" value="${esc(lootUi.q)}" placeholder="Search class names" aria-label="Search class names" spellcheck="false" style="flex:1;min-width:180px">
        <select data-on="lootcat" aria-label="Category" style="width:auto"><option value="">All categories</option>${cats.map((c) => `<option ${c === lootUi.cat ? 'selected' : ''}>${esc(c)}</option>`).join('')}</select>
        <select data-on="lootusage" aria-label="Where it spawns" style="width:auto"><option value="">Anywhere</option>${C.USAGES.map((u) => `<option ${u === lootUi.usage ? 'selected' : ''}>${esc(u)}</option>`).join('')}</select>
        <label class="check" style="padding:0"><input type="checkbox" data-on="lootchanged" ${lootUi.changed ? 'checked' : ''}><span>Only changed</span></label>
      </div>
      <div id="lootTable">${lootTable()}</div></div>
      <div class="card wide"><h3>Change everything listed</h3>
        <p class="hint">Applies to the <b id="lootCount">${lootRows().length}</b> items that match your search and filters. Undo with Ctrl+Z.</p>
        <div class="row end">
          <label class="field" style="width:150px"><span>Multiply amount by</span><input id="bulkMul" type="number" step="any" value="2"></label><button data-act="loot-mul">Apply</button>
          <label class="field" style="width:170px;margin-left:12px"><span>Lifetime (seconds)</span><input id="bulkLife" type="number" step="1" value="3600"></label><button data-act="loot-life">Set</button>
        </div>
        <div class="row" style="margin-top:12px"><button data-act="loot-off">Stop them spawning</button><button class="danger" data-act="loot-reset-all">Undo my changes to them</button></div>
      </div>`;
  };
  function lootResetBtn(name) { return P.loot[name] ? `<button class="small ghost" data-act="loot-reset" data-v="${esc(name)}" title="Back to the server's value">Reset</button>` : ''; }
  function lootTable() {
    const rows = lootRows();
    const pages = Math.max(1, Math.ceil(rows.length / LOOT_PAGE));
    lootUi.page = Math.max(0, Math.min(lootUi.page, pages - 1));
    const show = rows.slice(lootUi.page * LOOT_PAGE, (lootUi.page + 1) * LOOT_PAGE);
    const input = (name, f, v, orig, type) => {
      const was = orig == null ? null : Array.isArray(orig) ? orig.join(', ') : orig;
      const now = Array.isArray(v) ? v.join(', ') : v;
      const diff = was != null && String(was) !== String(now);
      return `<input ${type === 'num' ? 'type="number" step="1"' : 'spellcheck="false"'} data-loot="${esc(name)}" data-f="${f}" value="${esc(now ?? '')}" aria-label="${f} of ${esc(name)}" class="${diff ? 'chg' : ''}" ${diff ? `title="Server's value: ${esc(was)}"` : ''}>`;
    };
    const pager = pages > 1 ? `<div class="row" style="margin-top:10px"><button class="small" data-act="loot-page" data-v="${lootUi.page - 1}" ${lootUi.page ? '' : 'disabled'}>← Previous</button>
      <span class="hint">Page ${lootUi.page + 1} of ${pages}</span><button class="small" data-act="loot-page" data-v="${lootUi.page + 1}" ${lootUi.page < pages - 1 ? '' : 'disabled'}>Next →</button></div>` : '';
    if (!rows.length) return '<p class="hint">Nothing matches.</p>';
    return `<div class="scroll"><table class="loot"><thead><tr><th>Class name</th><th title="How many the server keeps on the map">Amount</th><th title="Respawn when fewer than this">Min</th>
      <th title="Seconds it stays on the ground">Lifetime (s)</th><th title="Seconds before it can respawn">Restock (s)</th><th>Where</th><th>Tier</th><th></th></tr></thead><tbody>
      ${show.map((name) => {
        const e = lootGet(name), v = lootDb && lootDb.map.get(name), ch = !!P.loot[name];
        const o = (f) => (ch && v ? v[f] : null);
        return `<tr class="${ch ? 'changed' : ''}"><td><b>${esc(name)}</b><small class="hint">${esc(e.category || '')}${!v && lootDb ? ' · not in the loaded file' : ''}</small></td>
          ${['nominal', 'min', 'lifetime', 'restock'].map((f) => `<td>${input(name, f, e[f], o(f), 'num')}</td>`).join('')}
          <td>${input(name, 'usage', e.usage || [], o('usage'), 'txt')}</td><td>${input(name, 'value', e.value || [], o('value'), 'txt')}</td>
          <td class="rb">${lootResetBtn(name)}</td></tr>`;
      }).join('')}
    </tbody></table></div>
    <p class="hint" style="margin-top:6px">${rows.length} item${rows.length === 1 ? '' : 's'}. Where and Tier are comma separated, e.g. <code>Town, Village</code>.</p>${pager}`;
  }
  function refreshLoot() {
    const t = $('#lootTable');
    if (t) t.innerHTML = lootTable();
    const c = $('#lootCount');
    if (c) c.textContent = lootRows().length;
  }
  async function lootBulk(label, fn) {
    const rows = lootRows();
    if (!rows.length) return toast('Nothing listed');
    if (rows.length > 100 && !(await ask(`${label} for ${rows.length} items?`))) return;
    const n = rows.filter((name) => fn(name) !== false).length;
    refreshLoot(); renderNav(); touch(); changed();
    toast(`${label}: ${n} item${n === 1 ? '' : 's'} changed`);
  }

  R.server = () => {
    const s = P.server, ok = paths && paths.server.ok;
    const fields = G.SERVER_SETTINGS.map(([k, t, label]) => (t === 'bool'
      ? sel(label, 'server.' + k, s[k] ?? '', [['', 'Don\'t change'], ['1', 'Yes'], ['0', 'No']], { hint: `<code>${k}</code>` })
      : fld(label, 'server.' + k, s[k] ?? '', { num: t !== 'text', hint: `<code>${k}</code>` }))).join('');
    return head('Server settings', 'Settings from your server\'s serverDZ.cfg. Fill in the ones you want to change and leave the rest empty.') +
      `<div class="card"><h3>serverDZ.cfg</h3><div class="grid two">${fields}</div>
        <p class="hint" style="margin-top:12px">They're written to <code>server/serverDZ_settings.cfg</code> in your build${DESKTOP ? ', or straight into your server with the button below (a backup is made first)' : ': copy the lines into your server\'s serverDZ.cfg'}. Passwords are saved in your project file, so don't share a project with real passwords in it.</p>
        <div class="row">${DESKTOP ? `<button data-act="cfg-load" ${ok ? '' : 'disabled'}>Load from my server</button><button class="primary" data-act="cfg-save" ${ok ? '' : 'disabled'}>Save to my server</button>` : ''}<button class="small ghost" data-act="cfg-clear">Clear all</button></div>
        ${DESKTOP && !ok ? '<p class="hint" style="margin-top:8px">Set your DayZ Server folder on <b>Test in DayZ</b> to load and save directly.</p>' : ''}
      </div>
      ${economyCard()}
      <div class="card"><h3>Tips</h3><ul class="hint" style="margin:0;padding-left:20px">
        <li>Day speed <b>4</b> makes a full in-game day last 6 real hours. Night speed multiplies on top, so <b>4</b> and <b>8</b> give short nights.</li>
        <li>"Keep time across restarts" stops the clock jumping back to the start time after each restart.</li>
        <li>For always-day, pair <b>Time of day: Always the same time</b> on the Gameplay page with a slow day speed.</li>
      </ul></div>`;
  };

  // ------------------------------------------------------------ airdrops (Gameplay page)
  function airdropCard() {
    const a = P.features.airdrop;
    const pts = G.dropPoints(a.points).length;
    return `<div class="card"><h3>Airdrops</h3>
      ${chk('features.airdrop.enabled', a.enabled, 'Drop supply crates', 'On a timer, a crate full of loot lands at one of your drop points with red smoke, and everyone is told where.', true)}
      ${a.enabled ? `<div class="grid two">
        ${fld('Every (minutes)', 'features.airdrop.minutes', a.minutes, { num: 1, hint: 'Counted from when the server starts.' })}
        ${fld('Items in each crate', 'features.airdrop.count', a.count, { num: 1, hint: 'Picked at random from the list below.' })}
        ${fld('Crate stays (minutes)', 'features.airdrop.lifetime', a.lifetime, { num: 1 })}
        ${fld('Crate', 'features.airdrop.container', a.container, { list: 'classList', ph: 'SeaChest', hint: 'Any container: SeaChest, WoodenCrate, Barrel_Green…' })}
        ${fld('Announcement', 'features.airdrop.message', a.message, { wide: 1, hint: 'The drop point\'s name is added at the end.' })}
        ${linesArea(`Drop points${pts ? ` (${pts})` : ''}`, 'features.airdrop.points', a.points, { half: 1, ph: '4600 10300 NWAF\n4950 2450 Balota airstrip', hint: 'One per line: <code>x z name</code>. Or click them on the <b>Map editor</b> with the Airdrop point tool.' })}
        ${linesArea('What can be in a crate', 'features.airdrop.items', a.items, { half: 1, ph: 'M4A1\nMag_STANAG_30Rnd', hint: 'One class name per line. Put one twice to make it more likely.' })}
      </div>
      ${chk('features.airdrop.smoke', a.smoke, 'Red smoke next to the crate')}
      <div class="row" style="margin-top:8px"><span class="hint">Fill the crate list with:</span>${Object.keys(C.AIRDROP_PRESETS).map((k) => `<button class="small" data-act="ad-preset" data-v="${esc(k)}">${esc(k)}</button>`).join('')}</div>` : ''}
    </div>`;
  }

  // ------------------------------------------------------------ economy settings (Server settings page)
  function economyCard() {
    const ok = paths && paths.server.ok;
    const fields = G.GLOBALS.map((g) => fld(g.label, 'globals.' + g.name, P.globals[g.name] ?? '', { num: 1, ph: String(g.def), hint: `<code>${g.name}</code>` })).join('');
    return `<div class="card"><h3>Economy (globals.xml)</h3>
      <p class="hint">From your mission's <code>db\\globals.xml</code>: how many infected and animals, login and logout timers, how long bodies and ruined items stay, flag timers. Empty boxes keep the server's value; the grey number is the game's default.</p>
      <div class="grid two">${fields}</div>
      <p class="hint" style="margin-top:12px">Written to <code>server/globals_changes.xml</code> in your build${DESKTOP ? '. <b>Install to my server</b> or the button below change your server\'s globals.xml (a backup is made first).' : ': change those lines in your server\'s globals.xml.'}</p>
      <div class="row">${DESKTOP ? `<button data-act="glob-load" ${ok ? '' : 'disabled'}>Load from my server</button><button class="primary" data-act="glob-save" ${ok ? '' : 'disabled'}>Save to my server</button>` : ''}<button class="small ghost" data-act="glob-clear">Clear all</button></div>
    </div>`;
  }

  // ------------------------------------------------------------ vehicles
  const vehName = (t) => { const v = G.VEHICLES.find((x) => x.type.toLowerCase() === String(t || '').trim().toLowerCase()); return v ? v.name : ''; };
  const vehPreset = (t) => G.VEHICLES.find((x) => x.type.toLowerCase() === String(t || '').trim().toLowerCase());
  const yawOf = (ori) => { const n = Number(String(ori ?? '').trim().split(/[\s,]+/)[0]); return Number.isFinite(n) ? n : 0; };
  const vehList = () => `<datalist id="vehList">${G.VEHICLES.map((v) => `<option value="${v.type}">${esc(v.name)}</option>`).join('')}</datalist>`;
  function showOnMap(kind, i) {
    const m = mapMarkers().find((x) => x.kind === kind && x.i === i);
    if (!m) return toast('Give it a position first (x z)');
    ui.mapSel = { kind, i };
    ui.mapView = { scale: Math.max(ui.mapView.scale || 0, 0.6), cx: m.x, cz: m.z };
    ui.mapViewFor = picKey();
    go('world');
  }
  R.vehicles = () => {
    const rows = P.vehicles.map((v, n) => {
      const pre = vehPreset(v.type), own = String(v.parts || '').trim();
      return `<tr><td><input data-k="vehicles.${n}.type" value="${esc(v.type)}" list="vehList" spellcheck="false" placeholder="OffroadHatchback" aria-label="Vehicle class name">${pre ? `<small class="hint">${esc(pre.name)}</small>` : ''}</td>
        <td><input data-k="vehicles.${n}.pos" value="${esc(v.pos)}" spellcheck="false" placeholder="6500 2500" aria-label="Position (x z)"></td>
        <td style="width:110px"><input type="number" step="any" data-k="vehicles.${n}.ori" value="${esc(yawOf(v.ori))}" aria-label="Facing (degrees)"></td>
        <td><details><summary>${own ? `${G.vehicleParts(own).length} parts` : pre ? 'Every part' : 'None'}</summary>
          <textarea class="mono" data-k="vehicles.${n}.parts" spellcheck="false" placeholder="${esc(pre ? pre.parts.join('\n') : 'Wheel x4')}" aria-label="Parts">${esc(v.parts)}</textarea></details></td>
        <td class="rb"><button class="small ghost" data-act="veh-map" data-v="${n}" title="Show on the map" aria-label="Show on the map">⌖</button><button class="small danger" data-act="del-veh" data-v="${n}" aria-label="Remove">✕</button></td></tr>`;
    }).join('');
    const cmd = P.admin.enabled && P.admin.commands.car !== false;
    return head('Vehicles', 'Ready-to-drive cars and trucks at spots you choose: every wheel, door and part fitted, and fuel, oil, coolant and brake fluid full. A minute after the server starts, each spot without one gets a new vehicle.') + vehList() +
      `<div class="card wide"><h3>Add a vehicle</h3>
        <div class="row">${G.VEHICLES.map((v) => `<button data-act="add-veh" data-v="${v.type}">+ ${esc(v.name)}</button>`).join('')}</div>
        <p class="hint" style="margin-top:8px">Quickest: <b>Map editor</b> → <b>Vehicle</b>, click where it should stand, then press Q or E to turn it.</p>
      </div>
      <div class="card wide"><h3>Your vehicles <span class="n">${P.vehicles.length}</span></h3>
        ${P.vehicles.length ? `<div class="scroll"><table class="vtop"><thead><tr><th>Vehicle (class name)</th><th>Position (x z)</th><th>Facing (°)</th><th>Parts</th><th></th></tr></thead><tbody>${rows}</tbody></table></div>
          <p class="hint" style="margin-top:6px">Facing: 0 = north, 90 = east. Parts: leave empty for every part; or list your own, one per line, <code>ClassName x4</code> for four. Modded vehicles work too: type their class name and list their parts.</p>`
        : '<p class="hint">No vehicles yet. Add one above or with the Vehicle tool on the Map editor.</p>'}
      </div>
      <div class="card wide"><h3>Good to know</h3><ul class="hint" style="margin:0;padding-left:20px">
        <li>Vehicles are saved like everything else, so one that's driven away stays where it's left; its spot gets a new one at the next restart.</li>
        <li>The server's own random vehicles come from events.xml: change how many on the <b>Events</b> page.</li>
        <li>${cmd ? 'Admins can also spawn one in front of them with <code>/car sedan</code> (Admin tools).' : 'Turn on <b>Admin tools</b> to spawn vehicles in front of you with <code>/car</code>.'}</li>
      </ul></div>`;
  };

  // ------------------------------------------------------------ admin tools
  function adminCountHtml() {
    const n = G.adminIds(P).length;
    return n ? `<b>${n}</b> admin${n > 1 ? 's' : ''}.` : '<span class="bad">No admins yet: add a Steam64 ID.</span>';
  }
  R.admin = () => {
    const a = P.admin;
    const rows = G.ADMIN_COMMANDS.map((c) => `<tr><td style="width:44px"><input type="checkbox" data-k="admin.commands.${c.id}" data-t="bool" ${a.commands[c.id] !== false ? 'checked' : ''} aria-label="${esc(c.usage)}"></td><td style="width:34%"><code>${esc(c.usage)}</code></td><td>${esc(c.what)}</td></tr>`).join('');
    return head('Admin tools', 'Chat commands for you and your admins: heal, teleport, spawn items and cars, change the time and weather, message everyone. Type them in the game\'s chat. Only the Steam IDs you list can use them, and players don\'t need to download anything.') +
      `<div class="card"><h3>Admins</h3>
        ${chk('admin.enabled', a.enabled, 'Turn on admin commands', 'Runs on the server only.', true)}
        ${a.enabled ? `${linesArea('Steam64 IDs, one per line', 'admin.ids', a.ids, { ph: '76561198012345678  me\n76561198087654321  Sam', hint: 'The 17-digit number that starts with 7656119. Find yours in Steam: your name → Account details, or on your profile page link. Anything after the number is a note.' })}
          <p class="hint" style="margin-top:8px" id="adminCount">${adminCountHtml()}</p>` : ''}
      </div>
      ${a.enabled ? `<div class="card"><h3>Commands</h3>
        <div class="scroll"><table><thead><tr><th>On</th><th>Type in chat</th><th>What it does</th></tr></thead><tbody>${rows}</tbody></table></div>
        <p class="hint" style="margin-top:8px">A name can be part of a player's name when only one player matches. Positions for <code>/tp</code> are the x z numbers the Map editor shows under the mouse (or type <code>/pos</code> in game).</p>
      </div>
      <div class="card"><h3>Safe by design</h3><ul class="hint" style="margin:0;padding-left:20px">
        <li>Commands check the Steam ID of whoever typed them, so changing your name to an admin's does nothing.</li>
        <li>Every command used is written to the server's script log with the admin's name and Steam ID.</li>
      </ul></div>` : ''}
      ${settingsCard()}`;
  };

  // ------------------------------------------------------------ settings in game (settingsmenu.js)
  function settingsCard() {
    const st = P.settings || {};
    const SM = window.DZSettings;
    if (!SM) return '';
    const r = gen();
    const set = r.settings || { defs: [], ids: [] };
    const defs = set.defs || [];
    const menu = st.menu !== false;
    const key = SM.keyName(st.key);
    const groups = [];
    for (const d of defs) {
      let g = groups.find((x) => x.name === d.group);
      if (!g) groups.push(g = { name: d.group, prefix: d.key.split('.')[0], list: [] });
      g.list.push(d.name);
    }
    const ids = G.settingsIds(P);
    const mine = DESKTOP && steamId && !ids.includes(steamId)
      ? `<button class="small" data-act="settings-me">Add my Steam ID (${esc(steamId)})</button>` : '';
    return `<div class="card"><h3>Settings in game <small class="hint">${st.enabled ? (menu ? esc(key) + ' or ' : '') + '/settings' : 'for your admins'}</small></h3>
      ${chk('settings.enabled', st.enabled, 'Let admins change your mod\'s settings while the server runs', 'Welcome message, server messages, airdrops, safe zones, restart warnings, time of day, weather and the on/off switch of each feature. Changes work at once and are still there after a restart.', true)}
      ${st.enabled ? `
        ${chk('settings.menu', menu, `A settings window in game (press ${esc(key)})`, 'Players then need your mod in their mod list (the launcher downloads it). Off: chat commands only, which adds nothing for players to download.', true)}
        ${menu ? `<div class="grid two">${sel('Key that opens the window', 'settings.key', st.key || 'F9', SM.KEYS, { rr: 1, hint: SM.gestureKey(st.key) ? 'An F key also plays a gesture in DayZ: for admins your mod opens the window instead. Everyone else keeps the gesture.' : '' })}</div>` : ''}
        ${defs.length ? `<div class="scroll" style="margin-top:10px"><table><thead><tr><th>Setting group</th><th>What admins can change</th><th>In chat</th></tr></thead><tbody>
          ${groups.map((g) => `<tr><td><b>${esc(g.name)}</b></td><td>${esc(g.list.join(', '))}</td><td style="white-space:nowrap"><code>/get ${esc(g.prefix)}</code></td></tr>`).join('')}
        </tbody></table></div>
        <p class="hint" style="margin-top:6px">${defs.length} settings from your features. Their values in DayZ AIO are the defaults.</p>`
        : '<div class="msg w">None of your features has settings yet. Turn some on on the Gameplay page (welcome message, server messages, airdrops, safe zones, fixed time...).</div>'}
        <div class="tm-ids">${fld('Who can change them: Steam64 IDs, one per line', 'settings.ids', st.ids || '', { area: true, mono: true, hint: `Admins from the commands list above can too${ids.length ? ` (${ids.length} in all)` : ''}. More can be added on the server, one per line in <code>profiles\\${esc(r.mod)}\\admins.txt</code>.` })}</div>
        ${mine ? `<div class="row">${mine}</div>` : ''}
        ${!ids.length ? '<div class="msg w">No admin yet: nobody can change settings until you add a Steam64 ID (here, on the commands list above, or in admins.txt on the server).</div>' : ''}
        <details class="tm-prev"${menu ? '' : ' open'}><summary>Chat commands</summary><div class="scroll"><table><tbody>
          <tr><td style="width:40%"><code>/settings</code></td><td>${menu ? 'Opens the settings window.' : 'How it works.'}</td></tr>
          <tr><td><code>/get</code></td><td>The groups of settings.</td></tr>
          <tr><td><code>/get ${esc((groups[0] || { prefix: 'welcome' }).prefix)}</code></td><td>Every setting in a group, with its value.</td></tr>
          <tr><td><code>/set ${esc((defs[0] || { key: 'welcome.seconds' }).key)} ${esc(defs[0] ? (defs[0].kind === 'bool' ? 'off' : defs[0].def) : '20')}</code></td><td>Changes one. Numbers outside the allowed range are moved into it.</td></tr>
          <tr><td><code>/set name default</code></td><td>Back to the value from DayZ AIO.</td></tr>
        </tbody></table></div></details>
        ${menu && r.pboFiles.some((f) => f.path === `gui/${r.mod}_settings.layout`) ? `<details class="tm-prev"><summary>What the window looks like in game</summary>${settingsPreview(r, defs, groups)}</details>` : ''}
        <ul class="hint" style="margin:10px 0 0;padding-left:20px">
          <li>Saved on the server in <code>profiles\\${esc(r.mod)}\\settings.json</code>. You can also change it on the <button class="small ghost" data-act="go" data-v="modsettings">Mod settings</button> page while the server is stopped.</li>
          <li>Change a value here and build again: the new value replaces the one changed in game.</li>
          <li>Every change is written to the server's script log with the admin's name and Steam ID.</li>
        </ul>` : ''}
    </div>`;
  }
  function settingsPreview(r, defs, groups) {
    const lay = (r.pboFiles.find((f) => f.path === `gui/${r.mod}_settings.layout`) || {}).data || '';
    // the group with the most settings shows best
    const g = groups.reduce((a, x) => (x.list.length > a.list.length ? x : a), groups[0]);
    const rows = defs.filter((d) => d.group === g.name);
    const show = (d) => (d.kind === 'bool' ? (d.def === '1' ? 'on' : 'off') : d.def || '(nothing)');
    const pick = rows[Math.min(1, rows.length - 1)];
    const allowed = pick.kind === 'bool' ? 'on or off' : pick.kind === 'int' || pick.kind === 'float' ? `a number from ${pick.min} to ${pick.max}` : pick.kind === 'choice' ? 'one of: ' + String(pick.options).split('|').join(', ') : 'any text';
    const sample = {
      groups: groups.map((x) => x.name), list: rows.map((d) => `${d.name}:  ${show(d)}`), sel: { groups: groups.indexOf(g), list: Math.min(1, rows.length - 1) },
      info: `${pick.group}: ${pick.name}\n\n${pick.help}\n\nNow: ${show(pick)}\nFrom DayZ AIO: ${show(pick)}\nAllowed: ${allowed}\n\nIn chat: /set ${pick.key} ...`,
      value: pick.kind === 'bool' ? show(pick) : pick.def, status: `${pick.group}, ${pick.name}: ${show(pick)}`,
      hide: pick.kind === 'bool' ? [] : ['togglebtn'],
    };
    return `<div class="tm-screen">${layoutHtml(parseLayout(lay), sample)}</div>`;
  }

  // ------------------------------------------------------------ events (events.xml)
  let evDb = null; // the server's events.xml: { file, list, map }
  const evUi = { q: '', group: '', changed: false };
  const EV_GROUPS = [['Vehicle', 'Vehicles'], ['Static', 'Crashes & wrecks'], ['Infected', 'Infected'], ['Animal', 'Animals'], ['', 'Other']];
  const evGroup = (n) => (EV_GROUPS.find(([pre]) => pre && n.startsWith(pre)) || EV_GROUPS[EV_GROUPS.length - 1])[1];
  function setEvents(text, file, fromCache) {
    const list = G.parseEvents(text);
    evDb = { file, list, map: new Map(list.map((e) => [e.name, e])) };
    if (!fromCache) {
      try { localStorage.removeItem(STORE_EVENTS); if (text.length < 1e6) localStorage.setItem(STORE_EVENTS, JSON.stringify({ file, text })); } catch (e) { /* too big to cache */ }
    }
  }
  function loadCachedEvents() {
    try {
      const c = JSON.parse(localStorage.getItem(STORE_EVENTS) || 'null');
      if (c && c.text) setEvents(c.text, c.file, true);
    } catch (e) { /* no cache */ }
  }
  const evGet = (n) => P.events[n] || (evDb && evDb.map.get(n)) || {};
  function evRows() {
    const names = new Set(evDb ? evDb.list.map((e) => e.name) : []);
    Object.keys(P.events).forEach((n) => names.add(n));
    const q = evUi.q.trim().toLowerCase();
    return [...names].filter((n) => {
      if (evUi.changed && !P.events[n]) return false;
      if (evUi.group && evGroup(n) !== evUi.group) return false;
      if (q && !n.toLowerCase().includes(q) && !(evGet(n).children || []).some((c) => c.toLowerCase().includes(q))) return false;
      return true;
    }).sort((a, b) => a.localeCompare(b));
  }
  function evEntry(n) {
    if (!P.events[n]) {
      const b = evDb && evDb.map.get(n);
      if (!b) return null;
      P.events[n] = JSON.parse(JSON.stringify(b));
    }
    return P.events[n];
  }
  const evResetBtn = (n) => (P.events[n] ? `<button class="small ghost" data-act="ev-reset" data-v="${esc(n)}" title="Back to the server's value">Reset</button>` : '');
  function evTable() {
    const rows = evRows();
    if (!rows.length) return '<p class="hint">Nothing matches.</p>';
    const num = (n, f, v, orig) => {
      const diff = orig != null && v != null && Number(orig) !== Number(v);
      return `<input type="number" step="1" data-ev="${esc(n)}" data-f="${f}" value="${v ?? ''}" aria-label="${f} of ${esc(n)}" class="${diff ? 'chg' : ''}" ${diff ? `title="Server's value: ${orig}"` : ''}>`;
    };
    return `<div class="scroll"><table class="loot"><thead><tr><th>Event</th><th title="How many the server keeps going">Amount</th><th title="Respawn when fewer than this">Min</th><th title="Most at once">Max</th>
      <th title="Seconds before it despawns">Lifetime (s)</th><th title="Seconds before a new one can spawn">Restock (s)</th><th>On</th><th></th></tr></thead><tbody>
      ${rows.map((n) => {
        const e = evGet(n), ch = !!P.events[n], v = ch && evDb ? evDb.map.get(n) : null;
        const kids = e.children || [];
        return `<tr class="${ch ? 'changed' : ''}"><td><b>${esc(n)}</b><small class="hint">${esc(evGroup(n))}${kids.length ? ' · ' + esc(kids.slice(0, 3).join(', ')) + (kids.length > 3 ? ` +${kids.length - 3}` : '') : ''}</small></td>
          ${['nominal', 'min', 'max', 'lifetime', 'restock'].map((f) => `<td>${num(n, f, e[f], v ? v[f] : null)}</td>`).join('')}
          <td style="width:56px"><input type="checkbox" data-ev="${esc(n)}" data-f="active" ${Number(e.active) ? 'checked' : ''} aria-label="${esc(n)} on"></td>
          <td class="rb">${evResetBtn(n)}</td></tr>`;
      }).join('')}
    </tbody></table></div><p class="hint" style="margin-top:6px">${rows.length} event${rows.length === 1 ? '' : 's'}.</p>`;
  }
  function refreshEvents() {
    const t = $('#evTable');
    if (t) t.innerHTML = evTable();
    const c = $('#evCount');
    if (c) c.textContent = evRows().length;
  }
  function evBulk(label, fn) {
    const rows = evRows();
    if (!rows.length) return toast('Nothing listed');
    const n = rows.filter((name) => fn(name) !== false).length;
    refreshEvents(); renderNav();
    toast(`${label}: ${n} event${n === 1 ? '' : 's'} changed`);
  }
  R.events = () => {
    const h = head('Events', 'Events spawn what isn\'t regular loot: vehicles, helicopter crashes, police and military wrecks, infected hordes, animals and more. Load your server\'s events.xml, change the numbers, and your mod\'s events.xml overrides just the events you change.');
    const n = Object.keys(P.events).length;
    const loadBtns = DESKTOP
      ? `<button data-act="ev-server" ${paths && paths.server.ok ? '' : 'disabled title="Set your DayZ Server folder on Test in DayZ first"'}>${evDb ? 'Reload' : 'Load'} from my server</button><button data-act="ev-pick">Open an events.xml…</button>`
      : '<button data-act="ev-pick">Open events.xml…</button>';
    const file = '<input type="file" id="evFile" accept=".xml,text/xml" data-on="evfile" hidden>';
    const src = evDb
      ? `<p class="hint">${evDb.list.length} events from <code>${esc(evDb.file)}</code>. ${n} changed.</p>`
      : `<p class="hint">Load an events.xml to see every event. It's in your server's <code>mpmissions\\&lt;mission&gt;\\db</code> folder.${n ? ` Your project already changes ${n} event${n > 1 ? 's' : ''}:` : ''}</p>`;
    if (!evDb && !n) return h + `<div class="card wide"><h3>Events</h3>${src}<div class="row">${loadBtns}</div>${file}</div>`;
    return h + `<div class="card wide"><h3>Events</h3>${src}<div class="row">${loadBtns}</div>${file}
      <div class="row" style="margin:14px 0 6px">
        <input type="search" data-on="evq" value="${esc(evUi.q)}" placeholder="Search events or what they spawn" aria-label="Search events" spellcheck="false" style="flex:1;min-width:180px">
        <select data-on="evgroup" aria-label="Kind of event" style="width:auto"><option value="">All kinds</option>${EV_GROUPS.map(([, g]) => `<option ${g === evUi.group ? 'selected' : ''}>${esc(g)}</option>`).join('')}</select>
        <label class="check" style="padding:0"><input type="checkbox" data-on="evchanged" ${evUi.changed ? 'checked' : ''}><span>Only changed</span></label>
      </div>
      <div id="evTable">${evTable()}</div></div>
      <div class="card wide"><h3>Change everything listed</h3>
        <p class="hint">Applies to the <b id="evCount">${evRows().length}</b> events that match your search and filter. Pick "Vehicles" above to change every kind of car at once. Undo with Ctrl+Z.</p>
        <div class="row end">
          <label class="field" style="width:150px"><span>Multiply amount by</span><input id="evMul" type="number" step="any" value="2"></label><button data-act="ev-mul">Apply</button>
          <button data-act="ev-on" style="margin-left:12px">Turn them on</button><button data-act="ev-off">Turn them off</button><button class="danger" data-act="ev-reset-all">Undo my changes to them</button>
        </div>
      </div>`;
  };

  // ------------------------------------------------------------ map editor
  let mapCtl = null;
  const mapImages = {}; // picture key -> Image, or false when there is none
  const mapTool = () => ui.mapTool || 'move';
  function mapInfo() { return C.MAPS.find((m) => m.id === P.world.map) || C.MAPS[C.MAPS.length - 1]; }
  function mapSize() { return Number(P.world.size) || mapInfo().size; }
  function picKey() { return P.world.map === 'custom' ? 'custom:' + String(P.world.mission || '').trim().toLowerCase() : P.world.map; }
  function posXZ(s) {
    const n = String(s || '').trim().split(/[\s,]+/).map(Number).filter((v) => Number.isFinite(v));
    return n.length === 2 ? { x: n[0], z: n[1] } : n.length >= 3 ? { x: n[0], z: n[2] } : null;
  }
  // what can be on the map, where it lives in the project, and its position field
  const MARK = {
    object: { list: () => P.objects, key: (i) => `objects.${i}.pos`, name: 'Placed object', xyz: true },
    removal: { list: () => P.removals, key: (i) => `removals.${i}.pos`, name: 'Removal', xyz: true },
    zone: { list: () => P.features.zones.list, key: (i) => `features.zones.list.${i}.pos`, name: 'Safe zone' },
    point: { list: () => P.loadout.points || (P.loadout.points = []), key: (i) => `loadout.points.${i}`, name: 'Spawn point' },
    vehicle: { list: () => P.vehicles, key: (i) => `vehicles.${i}.pos`, name: 'Vehicle', ori: (i) => `vehicles.${i}.ori` },
    // airdrop points are "x z name" lines: moving one keeps its name
    drop: { list: () => P.features.airdrop.points, key: (i) => `features.airdrop.points.${i}`, name: 'Airdrop point', fmt: (old, x, z) => `${x} ${z}${dropName(old) ? ' ' + dropName(old) : ''}` },
  };
  MARK.object.ori = (i) => `objects.${i}.ori`;
  function dropName(line) { const d = G.dropPoints([line])[0]; return d ? d.name : ''; }
  function mapMarkers() {
    const out = [];
    const add = (kind, i, pos, extra) => { const c = posXZ(pos); if (c) out.push(Object.assign({ kind, i, x: c.x, z: c.z }, extra)); };
    P.objects.forEach((o, i) => add('object', i, o.pos, { label: G.isModel(o.type || '') ? String(o.type).split(/[\\/]/).pop() : (o.type || 'Object'), yaw: yawOf(o.ori) }));
    P.vehicles.forEach((v, i) => add('vehicle', i, v.pos, { label: vehName(v.type) || v.type || 'Vehicle', yaw: yawOf(v.ori) }));
    if (P.features.airdrop.enabled) (P.features.airdrop.points || []).forEach((l, i) => { const d = G.dropPoints([l])[0]; if (d) out.push({ kind: 'drop', i, x: d.x, z: d.z, label: d.name || 'Airdrop' }); });
    P.removals.forEach((r, i) => add('removal', i, r.pos, { r: Number(r.radius) || 0, label: r.type ? 'Remove ' + r.type : `Clear ${Number(r.radius) || 0} m` }));
    if (P.features.zones.enabled) P.features.zones.list.forEach((z, i) => add('zone', i, z.pos, { r: Number(z.radius) || 0, label: z.name || 'Safe zone' }));
    if (P.loadout.enabled) (P.loadout.points || []).forEach((p, i) => add('point', i, p, { label: 'Spawn point' }));
    return out;
  }
  // keeps every box showing the same setting up to date (the table and the selected-marker panel)
  function syncInputs(k, v, except) {
    editor.querySelectorAll('[data-k]').forEach((el) => { if (el !== except && el.dataset.k === k && el.value !== String(v)) el.value = v; });
  }
  function mapPlace(x, z) {
    const t = mapTool();
    const r = (v, d) => (Number(v) > 0 ? Number(v) : d);
    let sel = null;
    if (t === 'place') {
      const type = String(ui.mapCls || '').trim();
      if (!type) { toast('Type the class name of the object to place first'); const i = $('#mapOpts input'); if (i) i.focus({ preventScroll: true }); return; }
      P.objects.push({ type, pos: `${x} 0 ${z}`, ori: '0 0 0' });
      sel = { kind: 'object', i: P.objects.length - 1 };
    } else if (t === 'remove') {
      const type = String(ui.mapRmCls || '').trim();
      if (!type) { toast('Type the class name of the map object to remove first'); const i = $('#mapOpts input'); if (i) i.focus({ preventScroll: true }); return; }
      P.removals.push({ type, pos: `${x} 0 ${z}`, radius: r(ui.mapRmR, 3) });
      sel = { kind: 'removal', i: P.removals.length - 1 };
    } else if (t === 'clear') {
      P.removals.push({ type: '', pos: `${x} 0 ${z}`, radius: r(ui.mapClearR, 30) });
      sel = { kind: 'removal', i: P.removals.length - 1 };
    } else if (t === 'zone') {
      const zs = P.features.zones;
      if (!zs.enabled) { zs.enabled = true; toast('Safe zones turned on (Gameplay page)'); }
      zs.list.push({ name: `Safe zone ${zs.list.length + 1}`, pos: `${x} ${z}`, radius: r(ui.mapZoneR, 100) });
      sel = { kind: 'zone', i: zs.list.length - 1 };
    } else if (t === 'point') {
      if (!P.loadout.enabled) { P.loadout.enabled = true; toast('Spawn loadout turned on, so players spawn at your points'); }
      P.loadout.points = filled(P.loadout.points).concat(`${x} ${z}`);
      sel = { kind: 'point', i: P.loadout.points.length - 1 };
    } else if (t === 'vehicle') {
      P.vehicles.push({ type: ui.mapCar || G.VEHICLES[0].type, pos: `${x} ${z}`, ori: '0', parts: '' });
      sel = { kind: 'vehicle', i: P.vehicles.length - 1 };
    } else if (t === 'drop') {
      const ad = P.features.airdrop;
      if (!ad.enabled) { ad.enabled = true; toast('Airdrops turned on (Gameplay page)'); }
      if (!filled(ad.items).length) ad.items = C.AIRDROP_PRESETS.Military.slice();
      ad.points = filled(ad.points);
      const name = String(ui.mapDropName || '').trim() || `Drop ${ad.points.length + 1}`;
      ad.points.push(`${x} ${z} ${name}`);
      ui.mapDropName = '';
      const box = $('#mapOpts input');
      if (box) box.value = '';
      sel = { kind: 'drop', i: ad.points.length - 1 };
    }
    ui.mapSel = sel;
    mapChanged();
  }
  function mapMove(m, x, z, done) {
    const M = MARK[m.kind], k = M.key(m.i);
    const v = M.fmt ? M.fmt(getPath(P, k), x, z) : M.xyz ? `${x} 0 ${z}` : `${x} ${z}`; // moved objects sit on the ground
    setPath(P, k, v);
    syncInputs(k, v);
    if (done) { touch(); changed(); }
  }
  function mapSelect(m) {
    ui.mapSel = m ? { kind: m.kind, i: m.i } : null;
    const box = $('#mapSel');
    if (box) box.innerHTML = mapSelHtml();
  }
  function mapDelete(m) {
    MARK[m.kind].list().splice(m.i, 1);
    ui.mapSel = null;
    mapChanged();
  }
  // after adding or deleting a marker: redraw the map and the lists, keep the map where it is
  function mapChanged() {
    touch(); changed();
    const t = $('#mapTables'), b = $('#mapSel');
    if (t) t.innerHTML = mapTablesHtml();
    if (b) b.innerHTML = mapSelHtml();
    if (mapCtl) mapCtl.select(ui.mapSel);
  }
  // Q / E on the map, or the turn buttons: objects and vehicles
  function mapRotate(m, deg) {
    const M = MARK[m.kind];
    if (!M || !M.ori) return;
    const k = M.ori(m.i), old = String(getPath(P, k) ?? '').trim().split(/[\s,]+/);
    const yaw = ((Math.round((yawOf(old[0]) + deg) * 10) / 10) % 360 + 360) % 360;
    const v = m.kind === 'object' ? [yaw, Number(old[1]) || 0, Number(old[2]) || 0].join(' ') : String(yaw);
    setPath(P, k, v);
    syncInputs(k, v);
    if (mapCtl) mapCtl.draw();
    touch(); changed();
  }
  // Ctrl+D or the Duplicate button: a copy 5 m east of the original
  function mapDuplicate(m) {
    const M = MARK[m.kind], list = M && M.list();
    if (!list || list[m.i] === undefined) return;
    const item = JSON.parse(JSON.stringify(list[m.i]));
    const k = M.key(m.i), c = posXZ(getPath(P, k));
    const nx = c ? Math.round((c.x + 5) * 10) / 10 : null;
    let copy = item;
    if (c) {
      const v = M.fmt ? M.fmt(getPath(P, k), nx, c.z) : M.xyz ? `${nx} 0 ${c.z}` : `${nx} ${c.z}`;
      if (typeof item === 'string') copy = v; else item.pos = v;
    }
    if (m.kind === 'zone' && copy.name) copy.name += ' (copy)';
    list.splice(m.i + 1, 0, copy);
    ui.mapSel = { kind: m.kind, i: m.i + 1 };
    mapChanged();
    toast('Duplicated: drag the copy into place');
  }
  function mapGo() {
    const c = posXZ($('#mapGo').value);
    if (!c || !mapCtl) return toast('Type a position like 6500 2500 (x z) or 6500 10 2500 (x y z)');
    mapCtl.zoomTo(c.x, c.z, Math.max(ui.mapView.scale || 0, 0.5));
  }
  function mountMap() {
    if (mapCtl) { mapCtl.destroy(); mapCtl = null; }
    const cv = $('#mapCanvas');
    if (!cv || !window.DZMap) return;
    const key = picKey();
    if (ui.mapViewFor !== key) { ui.mapView = {}; ui.mapViewFor = key; }
    mapCtl = DZMap.mount(cv, {
      size: mapSize, view: ui.mapView, image: mapImages[key] || null, markers: mapMarkers, tool: mapTool,
      onPlace: mapPlace, onMove: mapMove, onSelect: mapSelect, onDelete: mapDelete, onRotate: mapRotate, onDuplicate: mapDuplicate,
      onMeasure: (d) => { const el = $('#mapDist'); if (el) el.textContent = d == null ? 'Click a start point, then an end point.' : `Distance: ${d >= 1000 ? (d / 1000).toFixed(2) + ' km' : Math.round(d) + ' m'}`; },
      onHover: (x, z) => { const el = $('#mapXY'); if (el) el.textContent = `x ${x.toFixed(1)}   z ${z.toFixed(1)}`; },
    });
    if (ui.mapSel) mapCtl.select(ui.mapSel);
    if (mapImages[key] === undefined) {
      mapImages[key] = false;
      DZMap.loadPicture(key).then((img) => {
        if (!img) return;
        mapImages[key] = img;
        if (ui.sec === 'world' && picKey() === key) renderEditor();
      });
    }
  }

  const MAP_TOOLS = [
    ['move', 'Move', 'Drag the map to look around, scroll to zoom. Drag a marker to move it, click it to edit it below. Selected: Q / E turn it (Shift for 1°), Ctrl+D duplicates it, Delete removes it.'],
    ['place', 'Place object', 'Click the map to place this object, then drag it into the right spot. It spawns on the ground every time the server starts.'],
    ['remove', 'Remove object', 'Click on a map building, tree, rock or wreck to take it away. Needs its class name: DayZ Editor shows it when you select the object.'],
    ['clear', 'Clear area', 'Click to clear every tree, bush, rock and building in a circle, for a base, a trader or a race track.'],
    ['zone', 'Safe zone', 'Click to add a safe zone. Drag it to move it; set its size below.'],
    ['point', 'Spawn point', 'Click to add a place where fresh players spawn.'],
    ['vehicle', 'Vehicle', 'Click to park a ready-to-drive vehicle there. Press Q or E to turn it; the white line shows which way it faces.'],
    ['drop', 'Airdrop point', 'Click to add a place where supply crates can land. Its name is in the announcement players see.'],
    ['measure', 'Measure', 'Click two points to see how far apart they are. Esc clears it.'],
  ];
  function mapOptsHtml() {
    const t = mapTool();
    const inp = (f, label, val, o = {}) => `<label class="field" style="${o.w ? 'width:' + o.w : 'flex:1 1 260px;max-width:420px'}"><span>${label}</span><input ${o.num ? 'type="number" step="any" min="0"' : ''} data-on="mapopt" data-f="${f}" value="${esc(val)}" ${o.num ? '' : 'list="classList"'} spellcheck="false" placeholder="${esc(o.ph || '')}"></label>`;
    const opts = t === 'place' ? inp('mapCls', 'Object to place', ui.mapCls, { ph: 'Land_Mil_Tent_Big1_1' })
      : t === 'remove' ? inp('mapRmCls', 'Class name to remove', ui.mapRmCls, { ph: 'Land_House_1W01' }) + inp('mapRmR', 'Search radius (m)', ui.mapRmR, { num: 1, w: '150px' })
        : t === 'clear' ? inp('mapClearR', 'Radius (m)', ui.mapClearR, { num: 1, w: '150px' })
          : t === 'zone' ? inp('mapZoneR', 'Radius (m)', ui.mapZoneR, { num: 1, w: '150px' })
            : t === 'vehicle' ? `<label class="field" style="width:240px"><span>Vehicle</span><select data-on="mapopt" data-f="mapCar">${G.VEHICLES.map((v) => `<option value="${v.type}" ${(ui.mapCar || G.VEHICLES[0].type) === v.type ? 'selected' : ''}>${esc(v.name)} (${v.type})</option>`).join('')}</select></label>`
              : t === 'drop' ? `<label class="field" style="flex:1 1 260px;max-width:420px"><span>Name (in the announcement)</span><input data-on="mapopt" data-f="mapDropName" value="${esc(ui.mapDropName || '')}" spellcheck="false" placeholder="Green Mountain"></label>`
                : t === 'measure' ? '<p class="hint" id="mapDist" style="margin:0;font-weight:600">Click a start point, then an end point.</p>' : '';
    return `${opts ? `<div class="row end">${opts}</div>` : ''}<p class="hint" style="margin:6px 0 0">${MAP_TOOLS.find((x) => x[0] === t)[2]}</p>`;
  }
  function mapSelHtml() {
    const s = ui.mapSel;
    if (!s || !MARK[s.kind] || MARK[s.kind].list()[s.i] === undefined) return '<p class="hint" style="margin:0">Click a marker on the map to edit it here.</p>';
    const i = s.i;
    let body;
    if (s.kind === 'object') {
      const k = `objects.${i}`, o = P.objects[i];
      body = fld('Class name', k + '.type', o.type, { list: 'classList' }) + fld('Position (x y z)', k + '.pos', o.pos) + fld('Rotation (yaw pitch roll)', k + '.ori', o.ori);
    } else if (s.kind === 'removal') {
      const k = `removals.${i}`, r = P.removals[i];
      body = fld('Class name (empty = everything)', k + '.type', r.type, { list: 'classList' }) + fld('Centre (x y z)', k + '.pos', r.pos) + fld('Radius (m)', k + '.radius', r.radius, { num: 1 });
    } else if (s.kind === 'zone') {
      const k = `features.zones.list.${i}`, z = P.features.zones.list[i];
      body = fld('Name', k + '.name', z.name) + fld('Centre (x z)', k + '.pos', z.pos) + fld('Radius (m)', k + '.radius', z.radius, { num: 1 });
    } else if (s.kind === 'vehicle') {
      const k = `vehicles.${i}`, v = P.vehicles[i];
      body = fld('Vehicle (class name)', k + '.type', v.type, { list: 'vehList' }) + fld('Position (x z)', k + '.pos', v.pos) + fld('Facing (°, 0 = north)', k + '.ori', yawOf(v.ori), { num: 1 });
    } else if (s.kind === 'drop') {
      body = fld('Position and name (x z name)', `features.airdrop.points.${i}`, P.features.airdrop.points[i]);
    } else {
      body = fld('Position (x z)', `loadout.points.${i}`, P.loadout.points[i]);
    }
    const turn = MARK[s.kind].ori ? '<button class="small" data-act="map-rot" data-v="-15" title="Q">⟲ 15°</button><button class="small" data-act="map-rot" data-v="15" title="E">⟳ 15°</button>' : '';
    return `<div class="row" style="justify-content:space-between;margin-bottom:8px"><b>${MARK[s.kind].name} ${i + 1}</b><span class="row" style="gap:6px">${turn}<button class="small" data-act="map-dup" title="Ctrl+D">Duplicate</button><button class="small danger" data-act="map-del">Delete</button></span></div><div class="grid">${body}</div>`;
  }
  function mapTablesHtml() {
    const show = (kind, n) => `<button class="small ghost" data-act="map-show" data-v="${kind}:${n}" title="Show on the map" aria-label="Show on the map">⌖</button>`;
    const objs = P.objects.length ? `<div class="scroll"><table><thead><tr><th>Class name or rock/tree model</th><th>Position (x y z)</th><th>Rotation (yaw pitch roll)</th><th>Size</th><th title="Keep the exact height (sunk into the ground or floating) instead of standing on the ground">Exact height</th><th></th></tr></thead><tbody>
        ${P.objects.map((o, n) => `<tr><td><input data-k="objects.${n}.type" value="${esc(o.type)}" list="classList" spellcheck="false" aria-label="Class name or model" title="${esc(o.type)}"></td>
          <td><input data-k="objects.${n}.pos" value="${esc(o.pos)}" spellcheck="false" aria-label="Position"></td>
          <td><input data-k="objects.${n}.ori" value="${esc(o.ori)}" spellcheck="false" aria-label="Rotation"></td>
          <td style="width:80px"><input type="number" step="any" min="0.05" max="20" data-k="objects.${n}.scale" value="${esc(o.scale == null ? 1 : o.scale)}" aria-label="Size"></td>
          <td style="width:70px;text-align:center"><input type="checkbox" data-t="bool" data-k="objects.${n}.exact" ${o.exact ? 'checked' : ''} aria-label="Exact height"></td>
          <td class="rb">${show('object', n)}<button class="small danger" data-act="del-obj" data-v="${n}" aria-label="Remove">✕</button></td></tr>`).join('')}
      </tbody></table></div>
      <p class="hint">Rocks, cliffs, trees and bushes go in by their model file (like <code>DZ\\rocks\\stone5.p3d</code>); DayZ only lets mods place models from its rocks and plants folders. Build them in game with the Test menu (F8 → Build) and they land here.</p>` : '<p class="hint">Nothing placed yet. Pick <b>Place object</b> and click the map, add a row, import from DayZ Editor, or build in game with the Test menu (F8 → Build).</p>';
    const rms = P.removals.length ? `<div class="scroll"><table><thead><tr><th>Class name or model <small class="hint">(empty = everything)</small></th><th>Centre (x y z)</th><th>Radius (m)</th><th>What goes (when empty)</th><th></th></tr></thead><tbody>
        ${P.removals.map((r, n) => `<tr><td><input data-k="removals.${n}.type" value="${esc(r.type)}" list="classList" spellcheck="false" placeholder="everything" aria-label="Class name" title="${esc(r.type)}"></td>
          <td><input data-k="removals.${n}.pos" value="${esc(r.pos)}" spellcheck="false" aria-label="Centre"></td>
          <td style="width:120px"><input type="number" step="any" min="0" data-k="removals.${n}.radius" value="${esc(r.radius)}" aria-label="Radius"></td>
          <td style="width:200px"><select data-k="removals.${n}.what" aria-label="What goes" ${String(r.type || '').trim() ? 'disabled' : ''}><option value="" ${r.what === 'nature' ? '' : 'selected'}>Everything</option><option value="nature" ${r.what === 'nature' ? 'selected' : ''}>Trees, bushes, rocks</option></select></td>
          <td class="rb">${show('removal', n)}<button class="small danger" data-act="del-rm" data-v="${n}" aria-label="Remove">✕</button></td></tr>`).join('')}
      </tbody></table></div>` : '<p class="hint">Nothing removed. Use <b>Remove object</b> or <b>Clear area</b> on the map.</p>';
    return `<div class="card wide"><h3>Placed objects <span class="n">${P.objects.length}</span></h3>${objs}
        <div class="row" style="margin-top:10px"><button data-act="add-obj">+ Add object</button>${P.objects.length ? '<button class="danger small" data-act="clear-obj">Remove all</button>' : ''}</div>
      </div>
      <div class="card wide"><h3>Removed from the map <span class="n">${P.removals.length}</span></h3>
        <p class="hint">Takes away buildings, trees, rocks and wrecks that are part of the map. With a class name, only that kind of object inside the radius goes. With it empty, everything natural or built inside the circle goes; players, loot, vehicles and player bases stay. Players need your mod for this too, so it becomes a client + server mod.</p>
        ${rms}
        <div class="row" style="margin-top:10px"><button data-act="add-rm">+ Add removal</button>${P.removals.length ? '<button class="danger small" data-act="clear-rm">Put everything back</button>' : ''}</div>
      </div>`;
  }
  // the maps made on the Real-world map page ({ name, title, size, mission }), asked once on the desktop, for the map
  // list and the Modded server's map check
  let madeMaps = null;
  function loadMadeMaps() {
    if (!DESKTOP || madeMaps) return;
    madeMaps = [];
    call('realmap.state').then((st) => {
      madeMaps = ((st && st.maps) || []).filter((m) => m && m.name);
      if (madeMaps.length && (ui.sec === 'modded' || editor.querySelector('[data-on="map"]'))) renderEditor();
    }).catch(() => {});
  }
  /**
   * Maps besides the built-in ones whose size is known, so picking one fills in its mission and size: your own made maps,
   * then the other missions on your server (their size comes from their areaflags.map).
   */
  function otherMaps() {
    const builtin = new Set(C.MAPS.map((m) => (m.mission || '').toLowerCase()).filter(Boolean));
    const out = new Map();
    for (const m of madeMaps || []) {
      const key = String(m.mission || '').toLowerCase();
      if (key && m.size > 0 && !out.has(key)) out.set(key, { mission: m.mission, size: m.size, name: `${m.title || m.name} (your map)` });
    }
    for (const [mission, size] of Object.entries((paths && paths.missionSizes) || {})) {
      const key = mission.toLowerCase();
      if (builtin.has(key) || out.has(key) || key.startsWith('dzaio_') || !(size > 0)) continue;
      out.set(key, { mission, size, name: mission });
    }
    return [...out.values()];
  }
  function knownMap(mission) {
    const k = String(mission || '').trim().toLowerCase();
    return k ? otherMaps().find((m) => m.mission.toLowerCase() === k) || null : null;
  }
  const kmText = (size) => `${+(size / 1000).toFixed(2)} km`;
  /**
   * A modded map's mission only runs with the map's own mod loaded ("No world with name 'tuzla'" otherwise).
   * The world is the part after the mission's last dot. Returns the warning's HTML, or ''.
   */
  function mapModWarning() {
    const w = P.world;
    if (w.map !== 'custom' || !w.mission) return '';
    const world = String(w.mission).split('.').pop().toLowerCase();
    const loaded = P.modded.mods.filter((m) => m.on && m.name);
    const made = (madeMaps || []).map((m) => m.name).find((n) => n.toLowerCase() === world);
    if (made) {
      const folder = '@' + made;
      const row = P.modded.mods.find((m) => (m.name || '').toLowerCase() === folder.toLowerCase());
      if (row && row.on) return '';
      return `<div class="msg e" role="alert"><b>${esc(folder)} isn't loaded.</b> <code>${esc(w.mission)}</code> is the mission of your map ${esc(made)}, and DayZ Server stops with "No world with name '${esc(world)}'" unless the map's mod loads too.
        <div class="row" style="margin-top:8px"><button class="primary small" data-act="mod-addmap" data-v="${esc(made)}">${row ? 'Load' : 'Add'} ${esc(folder)}</button><small class="hint">Then click <b>Set up my server</b> again. Pack and install the map on the Real-world map page first if you haven't.</small></div></div>`;
    }
    if (!loaded.length) return `<div class="msg w">A modded map needs its mod in the list below (the folder with the map, e.g. <code>@Namalsk Island</code>), or DayZ Server stops with "No world with name '${esc(world)}'".</div>`;
    return '';
  }

  function mapSelectHtml() {
    loadMadeMaps();
    const w = P.world;
    const others = otherMaps();
    const cur = w.map === 'custom' ? knownMap(w.mission) : null;
    const value = cur ? 'm:' + cur.mission : w.map;
    const opt = (v, l) => `<option value="${esc(v)}" ${v === value ? 'selected' : ''}>${esc(l)}</option>`;
    const list = C.MAPS.filter((m) => m.id !== 'custom').map((m) => opt(m.id, `${m.name}, ${kmText(m.size)}`)).join('')
      + (others.length ? `<optgroup label="Your maps and your server's other maps">${others.map((m) => opt('m:' + m.mission, `${m.name}, ${kmText(m.size)}`)).join('')}</optgroup>` : '')
      + opt('custom', 'Another map (type it in)');
    const size = Number(w.size) || 0;
    const extra = cur
      ? `<small class="hint" style="align-self:center">Mission <code>${esc(cur.mission)}</code>, ${cur.size} × ${cur.size} metres: filled in for you.</small>`
      : w.map === 'custom'
        ? `${fld('Mission folder', 'world.mission', w.mission, { ph: 'dayzOffline.namalsk', hint: 'The map size fills itself in if this mission is on your server.' })}${fld('Map size (metres)', 'world.size', w.size, { num: 1 })}`
        : `<small class="hint" style="align-self:center">${size} × ${size} metres.</small>`;
    return `<label class="field" style="width:260px"><span>Map</span><select data-on="map" aria-label="Map">${list}</select></label>${extra}`;
  }

  // the real-world map maker: its own page script (js/realmap.js), not part of the mod project
  const rmCtx = {
    DESKTOP,
    call: (cmd, args) => (DESKTOP ? call(cmd, args) : Promise.reject(new Error('This needs the Windows app (DayZAIO.exe).'))),
    notify: (t, k) => notify(t, k), toast: (t) => toast(t), ask: (t) => ask(t),
    waitServer: (secs, onStage, alive) => waitServerLoaded(secs, onStage, alive),
    health: () => renderHealthSoon(),
    lastCrash: () => dbgCrash,
    stopWaiting: () => stopWaiting(),
    // the Debug page's Find and fix, for a mission that crashes DayZ Server while it loads
    findAndFix: (mission) => { go('debug'); return A['dbg-find'](mission); },
  };
  // the settings of the server's mods: its own page script (js/modsettings.js)
  const MS_PAGES = ['gameplay', 'loadout', 'admin', 'loot', 'events', 'vehicles', 'server', 'items', 'tweaks', 'crafting'];
  const msCtx = Object.assign({}, rmCtx, {
    mods: () => P.modded.mods.map((m) => String(m.name || '').trim()).filter(Boolean).concat('@' + P.meta.name),
    own: () => ({ name: P.meta.name, pages: MS_PAGES.map((id) => SECTIONS.find((x) => x[0] === id)).filter(Boolean).map(([id, name, n]) => [id, name, n()]) }),
    go: (sec) => go(sec),
  });
  R.modsettings = () => head('Mod settings', 'Change the settings of the mods on your server: each mod\'s settings files, found in your server folder and shown as switches, numbers and lists. Saving checks the file and keeps the old version.') +
    (window.DZModSettings ? window.DZModSettings.html(msCtx) : '<p class="hint">The settings page didn\'t load.</p>');
  R.realmap = () => head('Real-world map', 'Pick any place on Earth and get a DayZ map of it: the real hills and coast, roads and trails where they really are, DayZ buildings standing in for the real ones, and real woods, rivers and lakes. Choose a place and a size; the app does the rest.') +
    (window.DZRealMap ? window.DZRealMap.html(rmCtx) : '<p class="hint">The map maker didn\'t load.</p>');

  R.world = () => {
    const key = picKey(), pic = !!mapImages[key];
    return head('Map editor', 'Change the map itself: place buildings and props, remove trees, rocks and buildings that are in the way, park vehicles, and drag safe zones, spawn points and airdrop points around. Everything is applied each time the server starts, so the map files stay untouched.') + vehList() +
    `<div class="card wide"><div class="row end">${mapSelectHtml()}</div>
      <div class="tools" role="toolbar" aria-label="Map tools">${MAP_TOOLS.map(([id, label]) => `<button class="small" data-act="map-tool" data-v="${id}" aria-pressed="${mapTool() === id}">${label}</button>`).join('')}</div>
      <div id="mapOpts">${mapOptsHtml()}</div>
      <div class="mapwrap">
        <canvas id="mapCanvas" tabindex="0" aria-label="Map of ${esc(mapInfo().name)}. Scroll to zoom, drag to move, arrow keys to pan." style="cursor:${mapTool() === 'move' ? 'grab' : 'crosshair'}"></canvas>
        <div class="maplegend"><span><i class="lg-obj"></i>Placed</span><span><i class="lg-rm"></i>Removed</span><span><i class="lg-zone"></i>Safe zone</span><span><i class="lg-pt"></i>Spawn point</span><span><i class="lg-veh"></i>Vehicle</span><span><i class="lg-drop"></i>Airdrop</span></div>
        <div class="mapxy" id="mapXY">x –   z –</div>
      </div>
      <div class="row" style="margin-top:10px">
        <input id="mapGo" placeholder="Go to x z" aria-label="Go to position" spellcheck="false" style="width:170px"><button class="small" data-act="map-go">Go</button>
        <button class="small" data-act="map-fit">Whole map</button>
        <span style="flex:1"></span>
        <button class="small" data-act="map-pic">${pic ? 'Change map picture…' : 'Add a map picture…'}</button>${pic ? '<button class="small ghost" data-act="map-pic-del">Remove picture</button>' : ''}
        <input type="file" id="mapPic" accept="image/*" data-on="mappic" hidden>
      </div>
      ${pic ? '' : `<p class="hint" style="margin-top:6px">A picture of the whole ${esc(mapInfo().name)} map (top-down, north up, edge to edge) makes placing easy. Any map screenshot works; it stays on this PC.</p>`}
      <div id="mapSel" class="mapsel">${mapSelHtml()}</div>
      <p class="hint" style="margin:10px 0 0">Safe zones and airdrop points (Gameplay page) and spawn points (Spawn loadout page) show on the map while they are turned on. Positions are in metres: x west to east, z south to north, the same as iZurvive, admin tools and DayZ Editor.</p>
    </div>
    <div id="mapTables">${mapTablesHtml()}</div>
    <div class="card wide"><h3>Import from DayZ Editor</h3>
      <p class="hint">Build in DayZ Editor, then <b>File → Export</b>. Paste an init.c or .json export for placed objects. For removed map objects, paste the .json export (its <code>DeletedObjects</code>) or lines like <code>Land_House_1W01 6560 6 2440</code>.</p>
      <textarea id="importText" class="mono" style="min-height:120px" placeholder='SpawnObject("Land_Mil_Tent_Big1_1", "6560 6 2440", "0 0 0");'></textarea>
      <div class="row" style="margin-top:8px"><button data-act="import-obj">Import placed objects</button><button data-act="import-rm">Import removed objects</button>
        <span style="flex:1"></span><button data-act="map-initc">Copy placed objects as init.c</button></div>
    </div>`;
  };

  // ------------------------------------------------------------ modded server
  let wsFound = null; // Workshop mods found on this PC (desktop)
  function notifyResult(res) {
    if (res && !Array.isArray(res) && typeof res === 'object' && res.log) {
      if (res.paths) paths = res.paths;
      res = res.log;
    }
    (Array.isArray(res) ? res : [res]).forEach((t) => notify(String(t)));
  }
  // the lists and settings the desktop app needs to set up, start and join a modded server
  function moddedLaunch(r) {
    if (!P.modded.enabled) return null;
    const port = Math.round(Number(P.modded.port)) || 2302;
    const cpu = Math.max(0, Math.round(Number(P.modded.cpu)) || 0);
    const idOf = (name) => (r.mods.workshop.find((w) => w.name === name) || {}).id || '';
    const bat = r.files.find((f) => f.path === 'server/start_server.bat');
    let mods = r.mods.client.slice();
    let serverOnly = r.mods.server.slice();
    if (r.test) {
      // the Test menu needs your mod in the game too, then itself last
      const own = '@' + r.mod;
      serverOnly = serverOnly.filter((m) => m !== own);
      if (!mods.includes(own)) mods.push(own);
      mods = [...mods, '@' + r.test.name];
    }
    return {
      setup: { mods: r.mods.workshop.map((w) => ({ name: w.name, id: w.id })), bat: bat ? bat.data : '', mission: String(P.world.mission || '').trim() },
      server: { mods, serverMods: serverOnly, port, cpu },
      game: { mods: mods.map((name) => ({ name, id: idOf(name) })), port },
      test: !!r.test,
    };
  }
  function launchText(r) {
    if (!r || !P.modded.enabled) return '';
    const port = Math.round(Number(P.modded.port)) || 2302;
    const cpu = Number(P.modded.cpu) > 0 ? ` -cpuCount=${Math.round(Number(P.modded.cpu))}` : '';
    return `DayZServer_x64.exe -config=serverDZ.cfg -port=${port} -profiles=profiles${cpu} ${r.launch}`;
  }
  async function serverSetup() {
    const r = gen();
    if (r.errors.length) { go('build'); return toast('Fix the red items first'); }
    if (!(await build())) return;
    const md = moddedLaunch(r);
    const steps = [['install.server', { test: !!r.test }], ['server.installMods', md.setup]];
    if ((r.client || r.test) && paths && paths.dayz.ok) steps.push(['install.game', { test: !!r.test }]);
    for (const [cmd, args] of steps) {
      const res = await act(() => call(cmd, Object.assign({ mod: mod() }, args)));
      if (!res) break;
      notifyResult(res);
    }
    renderEditor();
  }

  R.modded = () => {
    const md = P.modded, r = gen();
    loadMadeMaps();
    const h = head('Modded server', 'Run a DayZ server with Workshop mods (Community Framework, admin tools, traders, vehicles, maps…) together with your own mod. Pick the map and the mods; ' +
      (DESKTOP ? 'DayZ AIO puts them in your server folder with their keys and writes a start_server.bat.' : 'your build gets a start_server.bat and step-by-step instructions.'));
    const on = `<div class="card">${chk('modded.enabled', md.enabled, 'Make a modded server', 'Adds <code>server/start_server.bat</code> to your build' + (DESKTOP ? ' and loads these mods in Quick test.' : '.'), true)}</div>`;
    if (!md.enabled) {
      return h + on + `<div class="card"><h3>How it works</h3><ol class="hint" style="margin:0;padding-left:20px">
        <li>Turn it on, pick the map and add the mods: paste a Workshop link${DESKTOP ? ', or pick from the mods you\'ve downloaded in Steam' : ''}.</li>
        <li>Put them in load order: frameworks such as CF first, the mods that need them after. Your own mod loads last.</li>
        <li>${DESKTOP ? 'Click <b>Set up my server</b>: each mod is linked into your server folder (so Workshop updates reach the server), keys are copied, the map is set and start_server.bat is written.' : 'Build: the zip has start_server.bat and the steps to copy the mods and keys into your server.'}</li>
        <li>Start it and play on it${DESKTOP ? ' from here' : ''}. Players subscribe to the mods marked "Players need it".</li></ol></div>`;
    }
    const n = md.mods.length;
    const rows = md.mods.map((m, i) => `<tr class="${m.on === false ? 'off' : ''}">
        <td class="num">${i + 1}</td>
        <td><input data-k="modded.mods.${i}.name" value="${esc(m.name)}" placeholder="@ModName" spellcheck="false" aria-label="Folder name"></td>
        <td><input data-k="modded.mods.${i}.id" data-ws="1" value="${esc(m.id)}" placeholder="ID or Workshop link" spellcheck="false" aria-label="Workshop ID"></td>
        <td class="c"><input type="checkbox" data-k="modded.mods.${i}.client" data-t="bool" data-rr="1" ${m.client ? 'checked' : ''} aria-label="Players need it"></td>
        <td class="c"><input type="checkbox" data-k="modded.mods.${i}.on" data-t="bool" data-rr="1" ${m.on !== false ? 'checked' : ''} aria-label="Load it"></td>
        <td class="rb">
          <button class="small ghost" data-act="mod-up" data-v="${i}" ${i ? '' : 'disabled'} aria-label="Load earlier" title="Load earlier">↑</button><button class="small ghost" data-act="mod-down" data-v="${i}" ${i < n - 1 ? '' : 'disabled'} aria-label="Load later" title="Load later">↓</button>
          <button class="small ghost" data-act="mod-link" data-v="${esc(String(m.id).trim())}" ${/^\d+$/.test(String(m.id).trim()) ? '' : 'disabled'} title="Open its Workshop page" aria-label="Open its Workshop page">↗</button><button class="small danger" data-act="mod-del" data-v="${i}" aria-label="Remove">✕</button></td></tr>`).join('');
    const own = `<tr class="own"><td class="num">${n + 1}</td><td><b>@${esc(r.mod)}</b> <small class="hint">your mod</small></td><td><small class="hint">built by DayZ AIO</small></td>
        <td class="c">${r.client ? '✓' : '<small class="hint">no</small>'}</td><td class="c">✓</td><td></td></tr>`;
    const ws = DESKTOP ? `<div class="card wide"><h3>Workshop mods on this PC</h3>
        <p class="hint">Mods you've subscribed to in Steam. Subscribe on the Steam Workshop first, let Steam download them, then add them here.</p>
        <div class="row"><button data-act="ws-find">${wsFound ? 'Look again' : 'Find my Workshop mods'}</button></div>
        ${wsFound ? (wsFound.length ? `<div class="scroll" style="margin-top:10px"><table><thead><tr><th>Mod</th><th>Folder</th><th>Workshop ID</th><th>Keys</th><th></th></tr></thead><tbody>
          ${wsFound.map((w) => {
            const added = md.mods.some((m) => String(m.id).trim() === w.id);
            return `<tr><td><b>${esc(w.name)}</b></td><td><code>${esc(w.folder)}</code></td><td>${esc(w.id)}</td><td>${w.keys.length ? w.keys.length : '<span class="bad">none</span>'}</td>
              <td class="rb">${added ? '<span class="okt">Added</span>' : `<button class="small" data-act="ws-add" data-v="${esc(w.id)}">Add</button>`}</td></tr>`;
          }).join('')}</tbody></table></div>` : '<p class="hint" style="margin-top:10px">No Workshop mods downloaded yet. Subscribe to some in Steam, wait for the download, then look again.</p>') : ''}
      </div>` : '';
    const pth = paths || { server: {}, dayz: {} };
    const port = Math.round(Number(md.port)) || 2302;
    const status = `<span class="status ${serverRunning ? 'on' : ''}" id="srvStatus">${serverRunning ? '● Server running' : '○ Server stopped'}</span>`;
    const server = DESKTOP ? `<div class="card"><h3>Your server</h3>
        ${pth.server.ok ? '' : '<div class="msg w">Set your DayZ Server folder on the <b>Test in DayZ</b> page first.</div>'}
        <ol class="steps">
          <li><div><b>Set up my server</b><br><small class="hint">Builds your mod, then puts it and every mod above into your server folder (Workshop mods are linked, so updates reach the server), copies their keys, sets the map and writes start_server.bat. Run it again after you change the list.</small></div><button class="primary" data-act="srv-setup" ${pth.server.ok && !r.errors.length ? '' : 'disabled'}>Set up my server</button></li>
          <li><div><b>Start it</b><br><small class="hint">Starts it with the mods above, like start_server.bat does. Its window shows when it's ready.</small></div><div class="row"><button data-act="stop-server" ${pth.server.ok ? '' : 'disabled'}>Stop</button><button data-act="srv-start" ${pth.server.ok ? '' : 'disabled'}>Start modded server</button></div></li>
          <li><div><b>Play on it</b><br><small class="hint">Starts DayZ with the mods players need (straight from your Workshop downloads) and joins on port ${port}.</small></div><button class="primary" data-act="srv-play" ${pth.dayz.ok ? '' : 'disabled'}>Play</button></li>
        </ol>
        <div class="row" style="margin-bottom:8px">${status}</div>
        <div id="actionLog">${actionLogHtml()}</div>
        <p class="hint" style="margin-top:10px">Friends joining over the internet: forward UDP ports ${port}–${port + 3} and 27016 on your router to this PC and allow DayZServer_x64.exe through Windows Firewall. If your server checks signatures (<code>verifySignatures = 2</code>), sign your mod on <b>Build &amp; export</b> first; Workshop mods are already signed.</p>
      </div>` : `<div class="card"><h3>Set it up</h3><p class="hint">Build, then follow <b>MODDED SERVER</b> in README.txt: copy each mod into your server folder with the folder names above, copy their .bikey files into <code>keys</code>, add your @${esc(r.mod)} and start_server.bat, then double-click start_server.bat. The desktop app does all of this for you.</p></div>`;
    return h + on +
      `<div class="card"><h3>Map</h3><div class="row end">${mapSelectHtml()}</div><div id="mapWarn">${mapModWarning()}</div>
        <p class="hint" style="margin-top:8px">Sets <code>template = "${esc(P.world.mission || '…')}";</code> in serverDZ.cfg. A modded map (Namalsk, Deer Isle…) also needs its mod in the list below and its mission folder in the server's mpmissions: pick <b>Another map</b> and type that folder's name.</p></div>
      <div class="card wide"><h3>Mods, in load order</h3>
        <div class="scroll"><table class="mods"><thead><tr><th></th><th>Folder</th><th>Workshop ID</th><th class="c">Players need it</th><th class="c">Load</th><th></th></tr></thead><tbody>${rows}${own}</tbody></table></div>
        <div class="row" style="margin-top:10px"><button data-act="mod-add">+ Add mod</button><small class="hint">Paste a Workshop link into the ID box and it becomes the ID. Untick "Players need it" for server-only mods.</small></div>
      </div>
      ${ws}
      <div class="card"><h3>Start-up</h3><div class="grid two">
        ${fld('Port', 'modded.port', md.port, { num: 1, hint: 'Default 2302. Two servers on one PC need ports at least 100 apart.' })}
        ${fld('CPU cores', 'modded.cpu', md.cpu, { num: 1, ph: 'all', hint: 'Leave empty to use them all.' })}
      </div>
        ${chk('modded.autoRestart', md.autoRestart, 'Start it again if it stops or crashes', 'start_server.bat waits 15 seconds, then starts it again.')}
        ${chk('modded.scheduled', md.scheduled, 'Restart it on a schedule', 'Matches the restart warnings on the Gameplay page.', true)}
        ${md.scheduled ? `<div class="grid two">${fld('Restart every (hours)', 'features.restart.hours', P.features.restart.hours, { num: 1 })}</div>` : ''}
        <p class="hint" style="margin:12px 0 4px">Start command</p><pre class="log" id="modLaunch" style="white-space:pre-wrap">${esc(launchText(r))}</pre>
        <div class="row"><button class="small" data-act="show-file" data-v="server/start_server.bat">Show start_server.bat</button></div>
      </div>
      ${server}`;
  };

  R.scripts = () => {
    const box = (key, title, desc) => `<div class="card"><h3>${title}</h3><p class="hint">${desc}</p>
      <div class="row" style="margin-bottom:8px"><select id="snip-${key}" style="flex:1">${C.SNIPPETS[key].map(([n], i) => `<option value="${i}">${esc(n)}</option>`).join('')}</select><button data-act="snip" data-v="${key}">Insert example</button></div>
      <textarea data-k="scripts.${key}" class="mono" data-tab="1" spellcheck="false" placeholder="// Enforce Script goes here">${esc(P.scripts[key])}</textarea></div>`;
    return head('Custom code', 'Anything the other pages don\'t cover: write it in Enforce Script (DayZ\'s C#-like language). Use <code>{MOD}</code> and it becomes your mod\'s name. Pair it with items, recipes and loadouts to build any mod you can imagine.') +
      box('game', '3_Game', 'Loads first. Settings classes, constants, enums, input/keybinds.') +
      box('world', '4_World', 'Items, players, actions, recipes, vehicles: most gameplay code goes here. <code>modded class PlayerBase</code>, <code>modded class ItemBase</code>…') +
      box('mission', '5_Mission', 'Server start-up, player connect/disconnect, UI menus. <code>modded class MissionServer</code> (server) and <code>MissionGameplay</code> (client).');
  };

  R.assets = () => head('Files & textures', 'Add your textures (.paa), materials (.rvmat), models (.p3d), sounds (.ogg) or any other file. They are packed into the mod\'s PBO.') +
    `<div class="card"><label class="drop" id="drop"><input type="file" id="assetInput" multiple hidden><b>Drop files here</b> or click to choose.<br><small class="hint">Textures must be .paa. Name colour textures ending in <code>_co.paa</code>.</small></label>
    ${DESKTOP ? `<div class="row" style="margin-top:12px"><button data-act="convert">Convert PNG / TGA / JPG to .paa…</button><small class="hint">Uses ImageToPAA from DayZ Tools. Image sizes must be powers of two: 512×512, 1024×1024, 2048×2048…</small></div>` : '<p class="hint" style="margin-top:10px">Convert .png/.tga with DayZ Tools → ImageToPAA, or use the DayZ AIO desktop app, which converts for you.</p>'}</div>
    ${P.assets.length ? `<div class="card"><table><thead><tr><th>Path in your mod</th><th>Size</th><th></th></tr></thead><tbody>
      ${P.assets.map((a, n) => `<tr><td><input value="${esc(a.path)}" data-on="rename" data-i="${n}" aria-label="Path" spellcheck="false"></td><td style="white-space:nowrap">${(a.size / 1024).toFixed(1)} KB</td>
      <td><button class="small danger" data-act="del-asset" data-v="${n}">Remove</button></td></tr>`).join('')}
    </tbody></table><p class="hint" style="margin-top:8px">In config these become <code>${esc(G.modId(P))}\\data\\file.paa</code>. Pick them in an item's texture slots.</p></div>` : ''}`;

  function checksHtml(r) {
    const e = r.errors.map((x) => `<div class="msg e">${esc(x)}</div>`).join('');
    const w = r.warnings.map((x) => `<div class="msg w">${esc(x)}</div>`).join('');
    return `<div class="card"><h3>Checks</h3>${e}${w}${!e && !w ? '<div class="msg ok">Everything looks good.</div>' : ''}</div>`;
  }

  R.build = () => {
    const r = gen();
    const summary = `<p><b>${P.items.length}</b> new items · <b>${P.overrides.length}</b> vanilla changes · <b>${P.recipes.length}</b> recipes · <b>${P.objects.length}</b> world objects${P.vehicles.length ? ` · <b>${P.vehicles.length}</b> vehicles` : ''}${Object.keys(P.events).length ? ` · <b>${Object.keys(P.events).length}</b> events` : ''} · <b>${r.pboFiles.length}</b> files in the PBO</p>
        <p>Start the server with <code>${esc(r.launch)}</code>${r.client ? ' and players load the mod too.' : '. This mod only runs on the server; players don\'t need to download it.'}</p>`;
    if (!DESKTOP) {
      return head('Build & export', 'You get a zip with a ready @mod folder (packed .pbo), the editable source, server loot files, signing scripts and step-by-step instructions.') +
        checksHtml(r) + `<div class="card"><h3>Summary</h3>${summary}
        <div class="row"><button class="primary big" data-act="build" ${r.errors.length ? 'disabled' : ''}>Build mod (.zip)</button><button data-act="save">Save project</button></div>
        <p class="hint" style="margin-top:10px">The PBO is unsigned. That's fine for testing and for servers with <code>verifySignatures = 0</code>. For public servers, run <code>sign_mod.bat</code> from the zip (needs DayZ Tools from Steam).</p>
      </div>`;
    }
    const out = paths ? paths.output : '';
    const isBuilt = built && built.mod === r.mod;
    return head('Build & export', 'Builds a ready @mod folder (packed .pbo) on your PC, with the editable source, server loot files and instructions.') +
      checksHtml(r) +
      `<div class="card"><h3>Build</h3>${summary}
        <p class="hint">Builds go to <code>${esc(out)}\\Mods\\${esc(r.mod)}</code> <button class="small" data-act="choose-output">Change folder…</button></p>
        <div class="row"><button class="primary big" data-act="build" ${r.errors.length ? 'disabled' : ''}>Build mod</button><button data-act="save">Save project</button></div>
      </div>
      ${isBuilt ? `<div class="card"><h3>Built at ${esc(built.at)}</h3>
        <p><code>${esc(built.dir)}</code></p>
        <div class="row">
          <button data-act="open-build">Open folder</button>
          <button data-act="sign" ${paths && paths.tools.ok ? '' : 'disabled title="Needs DayZ Tools"'}>Sign for public servers</button>
          <button data-act="export-zip">Export as .zip…</button>
          <button data-act="publish" ${paths && paths.tools.ok ? '' : 'disabled title="Needs DayZ Tools"'}>Publish to Steam Workshop…</button>
          <button class="primary" data-act="go" data-v="test">Test it in DayZ →</button>
        </div>
        ${paths && !paths.tools.ok ? '<p class="hint" style="margin-top:8px">Signing needs DayZ Tools (free in Steam → Library → Tools). Set its folder on the <b>Test in DayZ</b> page.</p>' : `<p class="hint" style="margin-top:8px">Signing keeps your private key in <code>${esc(paths ? paths.keys : '')}</code>, outside the mod, so it's never shared. Rebuilding makes the PBO unsigned again: sign after each build you publish. Publishing opens the DayZ Tools Publisher: point it at the @${esc(r.mod)} folder above.</p>`}
      </div>` : ''}
      <div class="card"><h3>Messages</h3><div id="actionLog">${actionLogHtml()}</div></div>`;
  };

  // a part folded away under a line to click; it stays open or closed when the page is drawn again
  const folds = {};
  function fold(id, summary, body, open) {
    return `<details class="more" id="${id}" ${(id in folds ? folds[id] : open) ? 'open' : ''}><summary>${summary}</summary>${body}</details>`;
  }
  function folderRow(key, label, info, help) {
    return `<tr><td><b>${label}</b><br><small class="hint">${help}</small></td>
      <td>${info && info.ok ? `<code>${esc(info.path)}</code>` : '<span class="bad">Not found</span>'}</td>
      <td><button class="small" data-act="choose-path" data-v="${key}">${info && info.ok ? 'Change…' : 'Find…'}</button></td></tr>`;
  }
  function logsHtml() {
    const lg = (title, l) => !l ? `<h4>${title}</h4><p class="hint">No log found yet.</p>` :
      `<h4>${title} <small class="hint">${esc(fileName(l.file))} · ${esc(l.modified)}</small> <button class="small" data-act="open-file" data-v="${esc(l.file)}">Show file</button></h4>
       ${(l.hints || []).map((h) => `<div class="msg w">${esc(h)}</div>`).join('')}
       ${l.problems.length ? `<pre class="log">${esc(l.problems.join('\n'))}</pre>` : '<div class="msg ok">No errors found in this log.</div>'}
       <details><summary>Whole log (end)</summary><pre class="log">${esc(l.tail)}</pre></details>`;
    return logs ? lg('Game', logs.client) + lg('Server', logs.server) : '';
  }
  function quickHtml() {
    const pth = paths || { dayz: {}, server: {} };
    const ready = pth.server.ok && pth.dayz.ok && last && !last.errors.length;
    const status = `<span class="status ${serverRunning ? 'on' : ''}" id="srvStatus">${serverRunning ? '● Server running' : '○ Server stopped'}</span>`;
    if (!quick) {
      return `<div class="row"><button class="primary big" data-act="quick" ${ready ? '' : 'disabled'}>▶ Quick test</button>
        <button data-act="stop-server" ${pth.server.ok ? '' : 'disabled'}>Stop server</button>${status}</div>
        ${!pth.server.ok || !pth.dayz.ok ? `<p class="hint" style="margin-top:8px">Needs ${!pth.dayz.ok && !pth.server.ok ? 'DayZ and DayZ Server' : !pth.dayz.ok ? 'DayZ' : 'DayZ Server'}: set ${!pth.dayz.ok && !pth.server.ok ? 'their folders' : 'its folder'} below, or install ${!pth.dayz.ok && !pth.server.ok ? 'them' : 'it'} from Steam.</p>`
          : last && last.errors.length ? '<p class="hint" style="margin-top:8px">Fix the red items on the <a href="#" data-act="go" data-v="build">Build</a> page first.</p>' : ''}`;
    }
    if (quick.left != null) {
      return `<div class="msg ok live"><span class="spin" aria-hidden="true"></span> The server is loading (${esc(quick.stage || 'starting')}, ${quick.left} s). DayZ starts and joins as soon as it's ready.</div>
        <div class="row"><button class="primary" data-act="quick-join">Start DayZ now</button><button data-act="quick-cancel">Don't start DayZ</button>${status}</div>`;
    }
    return `<div class="msg">${esc(quick.step)}</div>`;
  }
  function renderQuick() { const b = $('#quickBox'); if (b) b.innerHTML = quickHtml(); renderNext(); }
  function testMenuCard(r) {
    const tm = P.testMenu || {};
    const on = tm.enabled !== false;
    const key = (window.DZTest && window.DZTest.KEY) || 'F8';
    const flyKey = (window.DZTest && window.DZTest.FLY_KEY) || 'F7';
    const buildKey = (window.DZTest && window.DZTest.BUILD_KEY) || 'F6';
    const ids = r.test ? r.test.allowed : G.testIds(P, DESKTOP ? { ownerIds: steamId ? [steamId] : [] } : null);
    const who = !DESKTOP ? '' : steamId
      ? `<div class="msg ok">Your Steam account (${esc(steamId)}) can use it${ids.length > 1 ? `, plus ${ids.length - 1} more ID${ids.length > 2 ? 's' : ''}` : ''}.</div>`
      : `<div class="msg w">Your Steam ID wasn't found on this PC, so ${ids.length ? 'only the IDs below' : 'everyone who joins your test server'} can use it. Add yours below (steamid.io shows it).</div>`;
    return `<div class="card"><h3>In-game Test menu <small class="hint">press ${key} in DayZ</small></h3>
      ${chk('testMenu.enabled', on, 'Add the Test menu when I test', `A separate test-only mod (@${esc(r.mod)}_Test). Quick test and the steps below load it next to your mod. Never put it on a public server.`, true)}
      ${on ? `${fold('t-tm-tabs', 'What\'s in it: Spawn, Build, Edit item, Player &amp; world, Your mod, Reset, Stats, Damage log', `<div class="tm-grid">
        <div><b>Spawn</b><small>Every item, weapon, vehicle, infected and animal in the game, your mod's items first. In your hands, inventory, on the ground or where you look.</small></div>
        <div><b>Build</b><small>Bunkers, buildings, walls, wrecks, rocks and trees from every map. <b>Build mode (${buildKey})</b>: you fly and can't be hurt, and the mouse places, turns, moves and copies. Grid, line up, slope, undo. Saved for your mod.</small></div>
        <div><b>Edit item</b><small>Colours, textures and condition of what you hold or look at, live. Config values like weight and size for your mod's items.</small></div>
        <div><b>Player &amp; world</b><small>Heal, god mode, <b>fly (${flyKey})</b>, hunger, blood, legs, time of day, weather, teleport (also to your zones and drop points), repair or delete what you look at.</small></div>
        <div><b>Your mod</b><small>Switch your mod's features on and off while the server runs, or all off to compare with vanilla. Run timed features (airdrops, messages) now.</small></div>
        <div><b>Reset</b><small>Deletes what you spawned, time and weather back to normal, heals you, all features back on. No restart.</small></div>
        <div><b>Stats</b><small>Exact server numbers: your health, blood, shock, food, water, stamina, sickness, every body part; the health of every part of what you look at, quantity, temperature, fuel and more.</small></div>
        <div><b>Damage log</b><small>Every hit you deal or take: body part, weapon, ammo, damage, distance, health left. The last hits also show on screen.</small></div>
      </div>`)}
      ${who}
      <div class="tm-ids">${fld('More Steam64 IDs that can use it (one per line)', 'testMenu.ids', tm.ids || '', { area: true, mono: true, hint: 'Your admin IDs (Admin page) are added too.' })}</div>
      <p class="hint">Changes to items, textures and other config still need a server restart. Build again after changing these settings.</p>
      ${r.test ? `<details class="tm-prev more" id="t-tm-prev" ${folds['t-tm-prev'] ? 'open' : ''}><summary>What it looks like in game</summary>${testPreview(r)}</details>` : ''}` : ''}
    </div>`;
  }

  // ---- a picture of the in-game menu and overlay, drawn from the generated .layout files with sample numbers
  function parseLayout(text) {
    const L = String(text).split('\n').map((l) => l.trim()).filter(Boolean);
    let i = 0;
    const node = () => {
      const m = /^(\w+)\s+(\w+)\s*\{$/.exec(L[i++]) || [];
      const n = { type: m[1] || '', name: m[2] || '', p: {}, kids: [] };
      while (i < L.length) {
        const l = L[i];
        if (l === '}') { i++; break; }
        if (l === '{') { i++; while (i < L.length && L[i] !== '}') n.kids.push(node()); i++; continue; }
        const pm = /^("[^"]*"|\S+)\s+(.*)$/.exec(l);
        if (pm) n.p[pm[1].replace(/"/g, '')] = pm[2].replace(/^"(.*)"$/, '$1');
        i++;
      }
      return n;
    };
    return node();
  }
  function layoutHtml(n, sample) {
    const p = n.p;
    const num = (v) => String(v || '').split(/\s+/).map(Number);
    const [x, y] = num(p.position || '0 0');
    const [w, h] = num(p.size || '1 1');
    // exact sizes are pixels on a 1920 x 1080 screen; the picture scales with its width
    const u = (v, exact) => (exact === '1' ? `calc(${v} * 100cqw / 1920)` : `${v * 100}%`);
    const left = p.halign === 'right_ref' ? `right:${u(x, p.hexactpos)}`
      : p.halign === 'center_ref' ? `left:calc(50% + ${u(x, p.hexactpos)} - ${u(w, p.hexactsize)} / 2)` : `left:${u(x, p.hexactpos)}`;
    const top = p.valign === 'bottom_ref' ? `bottom:${u(y, p.vexactpos)}`
      : p.valign === 'center_ref' ? `top:calc(50% + ${u(y, p.vexactpos)} - ${u(h, p.vexactsize)} / 2)` : `top:${u(y, p.vexactpos)}`;
    const st = [left, top, `width:${u(w, p.hexactsize)}`, `height:${u(h, p.vexactsize)}`];
    const bg = (sample.bg || {})[n.name];
    if (bg) st.push(`background:${bg}`);
    else if (p.color && n.type === 'PanelWidgetClass') {
      const [r, g, b, a] = num(p.color);
      st.push(`background:rgba(${Math.round(r * 255)},${Math.round(g * 255)},${Math.round(b * 255)},${a})`);
    }
    if (p['exact text size']) st.push(`font-size:calc(${p['exact text size']} * 100cqw / 1920)`);
    if (p['text halign'] === 'center') st.push('justify-content:center;text-align:center');
    if ((p.visible === '0' && !(sample.show || []).includes(n.name)) || (sample.hide || []).includes(n.name)) st.push('display:none');
    const s = sample[n.name];
    let inner = '';
    if (n.type === 'TextListboxWidgetClass') inner = (s || []).map((row, k) => `<div class="${k === (sample.sel || {})[n.name] ? 'sel' : ''}">${esc(row)}</div>`).join('');
    else if (n.type === 'MapWidgetClass' && s) {
      // a drawing of what the Map tab shows: km grid with numbers, you (arrow), the marker, the line and the mouse box
      const nums = Array.from({ length: s.cells }, (_, i) => String(i).padStart(2, '0'));
      inner = `<div class="mgrid" style="--cells:${s.cells}"></div>
        ${nums.map((t, i) => `<b class="mnum top" style="left:${(i + 0.5) * 100 / s.cells}%">${t}</b>`).join('')}
        ${nums.map((t, i) => `<b class="mnum side" style="top:${(i + 0.5) * 100 / s.cells}%">${t}</b>`).join('')}
        <svg class="mline" viewBox="0 0 100 100" preserveAspectRatio="none"><line x1="${s.you.x}" y1="${s.you.y}" x2="${s.mark.x}" y2="${s.mark.y}" /></svg>
        <i class="mk mark" style="left:${s.mark.x}%;top:${s.mark.y}%"></i>
        <i class="mk you" style="left:${s.you.x}%;top:${s.you.y}%;transform:translate(-50%,-50%) rotate(${s.you.deg}deg)"></i>
        <b class="mmouse" style="left:${s.mouse.x}%;top:${s.mouse.y}%">${esc(s.mouse.t)}</b>`;
    }
    else if (/^(Text|MultilineText|EditBox)WidgetClass$/.test(n.type)) inner = `<span>${esc(s != null ? s : p.text || '')}</span>`;
    return `<div class="lw ${n.type.replace('WidgetClass', '').toLowerCase()}" style="${st.join(';')}">${inner}${n.kids.map((c) => layoutHtml(c, sample)).join('')}</div>`;
  }
  function testPreview(r) {
    const T = r.test.name;
    const buildKey = (window.DZTest && window.DZTest.BUILD_KEY) || 'F6';
    const lay = (n) => (r.test.pboFiles.find((f) => f.path === `gui/${T}_${n}.layout`) || {}).data || '';
    const own = (P.items || []).map((i) => i.cls).filter(Boolean);
    const menu = {
      cats: ['Your mod', 'Weapons', 'Magazines & ammo', 'Clothing', 'Food & drink', 'Items & tools', 'Vehicles', 'Infected', 'Animals', 'Buildings & objects', 'Everything'],
      list: own.length ? own.map((c) => `${c}   (${c})`) : ['KA-M   (AKM)', 'M4-A1   (M4A1)', 'Mosin 91/30   (Mosin9130)', 'SVD   (SVD)', 'Blaze   (B95)', 'FX-45   (FNX45)', 'Sporter 22   (Ruger1022)', 'BK-133   (Mp133Shotgun)', 'Vaiga   (Saiga)'],
      sel: { cats: own.length ? 0 : 1, list: 0 },
      bg: { tab0_bg: 'rgb(52,92,150)' },
      search: '', btn0_t: 'In hands', btn1_t: 'In inventory', btn2_t: 'On the ground', btn3_t: 'Where I look',
      info: 'Pick something, then a button below. Double-click puts it in your hands (or on the ground).\n\nVehicles come with every part and full fluids. Infected and animals appear in front of you.\n\nReset deletes everything you spawned.',
      status: own.length ? `Spawned ${own[0]} in your hands. Reset removes it.` : 'Spawned KA-M (AKM) in your hands. Reset removes it.',
    };
    const hud = {
      you_text: 'YOU   (F8: Test menu)\nSurvivor\nHealth 100 / 100    Blood 5000 / 5000    Shock 100 / 100\nFood 1543 / 20000    Water 2310 / 5000    Stamina 100 / 100\nHeat comfort 0.2    Wet 0    Bleeding 0    Legs OK\nSick: none    God mode: off    Fly: off\nIn hands: KA-M (AKM)  100 / 100  chamber loaded  magazine 30 / 30\nPosition 4521.3 / 10213.8  height 341.2',
      target_text: 'LOOKING AT\nInfected  (ZmbM_HermitSkinny_Beige)\nDistance 23.4 m\nHealth 40 / 100  (Damaged)\nAiming at Head  0 / 100\nAttachments 2    Items inside 3',
      log_text: 'LAST HITS\n14:02:11  You hit Infected (ZmbM_HermitSkinny_Beige) in Head with KA-M [Bullet_762x39]: -60 health, -0 blood, -100 shock, 23.4 m. Left 40\n14:01:58  Infected (ZmbM_HermitSkinny_Beige) hit you in Torso with bare hands: -4.5 health, -50 blood, -10 shock, 1.2 m. Left 95.5',
      hide: ['build_bg'],
    };
    const building = {
      target_text: 'LOOKING AT\nRock  (stone5)\nModel DZ\\rocks\\stone5.p3d\nDistance 18.2 m',
      build_text: 'BUILD MODE   (F6 ends it)     flying: W A S D go where you look, Shift is fast, F7 walks\nPlaced stone5. Saved for your mod (3 changes). Undo takes it back.\nPLACING stone5, following the crosshair     turn 135   tilt 12   lean 0   height -2.40 m   size 340%   grid off\nClick: place     Right click or Delete: put it away     Wheel: turn 15 (Shift: 1)     Middle click: build what you look at instead\nArrows: turn and raise     Ctrl + arrows: move one step     [ ]: tilt     ; \': lean     - =: size     End: straighten     Shift: slower\nHome: follow / line up / hold     Page Up / Down: recent things (2)     Backspace: undo     F8: objects, grid and settings',
      hide: ['you_bg', 'log_bg'],
    };
    const tabs = (window.DZTest && window.DZTest.TABS) || [];
    const order = (window.DZTest && window.DZTest.ORDER) || tabs.map((t, i) => i);
    const buildTab = order.indexOf(tabs.indexOf('Build'));
    const bt = window.DZTestBuild || {};
    const buildMenu = buildTab < 0 ? null : {
      cats: bt.BUILD_CATS || [], sel: { cats: 1, list: 0 }, bg: { [`tab${tabs.indexOf('Build')}_bg`]: 'rgb(52,92,150)' },
      list: ['Bunker   (Land_Underground_Entrance)   [Livonia]', 'Military tent   (Land_Mil_Tent_Big1_1)', 'Guard tower   (Land_Mil_Tower_Small)', 'Barracks   (Land_Mil_Barracks1)', 'Concrete wall   (Land_Mil_WallConcrete_2m)', 'Check point   (Land_Mil_CheckPoint)'],
      search: 'bunker', btn0_t: 'Build it', btn1_t: 'Move what I look at', btn2_t: 'Delete what I look at', btn3_t: 'Undo',
      info: 'Buildings and objects from every map, Livonia and Sakhal included.\n\nBuild it starts Build mode (F6): you fly, can\'t be hurt, and a see-through copy follows your aim. Click places it, the wheel turns it, right click puts it away. Each one is saved for your mod.',
      status: 'Placed Land_Underground_Entrance. Saved for your mod (3 changes). Undo takes it back.',
    };
    if (buildMenu) for (let k = 0; k < tabs.length; k++) if (k !== tabs.indexOf('Build')) buildMenu.bg[`tab${k}_bg`] = '';
    const mapTab = tabs.indexOf('Map');
    const tools = ((window.DZTest && window.DZTest.MAP_TOOLS) || []).map((t) => t[0]);
    const mapMenu = mapTab < 0 ? null : {
      bg: Object.fromEntries(tabs.map((t, k) => [`tab${k}_bg`, k === mapTab ? 'rgb(52,92,150)' : ''])),
      show: ['map', 'mapbar', ...tools], hide: ['cats', 'list', 'infobg', 'search', 'search_label', 'btn0', 'btn1', 'btn2', 'btn3', 'hudbtn', 'resetbtn'],
      map: { you: { x: 44, y: 55, deg: 58 }, mark: { x: 66, y: 30 }, mouse: { x: 30, y: 74, t: '3187.42 / 8263.90    1.6 km' }, cells: 16 },
      mapinfo: 'You  4521 / 10213    grid 045 051    341 m up    facing 58 NE        Marker  3.2 km away, 47 NE',
      mapfollow_t: 'Follow me: off',
      status: 'Teleported to 7480 / 12890.',
    };
    return `<p class="hint">Drawn from the menu's layout files with sample numbers. DayZ draws it with its own fonts, so it looks a little different in game.</p>
      <div class="tm-screen">${layoutHtml(parseLayout(lay('menu')), menu)}</div>
      <p class="hint">The stats overlay while the menu is closed:</p>
      <div class="tm-screen game">${layoutHtml(parseLayout(lay('hud')), hud)}</div>
      ${buildMenu ? `<p class="hint">The Build tab, and Build mode (${esc(buildKey)}): you fly, the mouse builds, and a see-through copy follows your aim until you click.</p>
      <div class="tm-screen">${layoutHtml(parseLayout(lay('menu')), buildMenu)}</div>
      <div class="tm-screen game">${layoutHtml(parseLayout(lay('hud')), building)}</div>` : ''}
      ${mapMenu ? `<p class="hint">The Map tab: the map you are playing, with you in red. Click puts a marker, double-click teleports there, drag and the wheel move and zoom.</p>
      <div class="tm-screen">${layoutHtml(parseLayout(lay('menu')), mapMenu)}</div>` : ''}`;
  }

  R.debug = () => {
    const h = head('Debug', 'When something goes wrong (DayZ Server closes while loading, the game stops with a script error, a button in this app fails), this page shows what happened and where. <b>Copy report</b> puts all of it in one text to send.');
    if (!DESKTOP) {
      return h + `<div class="card"><h3>Errors on this page</h3>${pageErrors.length ? pageErrors.map((e) => `<div class="msg e"><small class="hint">${esc(e.at)}</small> ${esc(e.message)}</div>`).join('') : '<p class="hint">None.</p>'}
        <p class="hint">The server and game logs are read by the desktop app (DayZ AIO for Windows).</p></div>`;
    }
    if (!dbg) {
      if (!dbgBusy) { dbgBusy = true; call('debug.state').then((r) => { dbg = r; }).catch((e) => { dbg = { failed: e.message }; }).finally(() => { dbgBusy = false; if (ui.sec === 'debug') renderEditor(); }); }
      return h + '<div class="card"><p class="hint">Reading the logs…</p></div>';
    }
    if (dbg.failed) return h + `<div class="msg e">Couldn't read the logs: ${esc(dbg.failed)}</div><button data-act="dbg-refresh">Try again</button>`;
    const sv = dbg.server;
    const lines = (l) => `<pre class="mono" style="white-space:pre-wrap;max-height:260px;overflow:auto;margin:6px 0">${esc((l || []).join('\n'))}</pre>`;
    const fixedIt = dbgCrash && dbgCrash.repaired && dbgCrash.repaired.length;
    const crash = !dbgCrash ? '' : `<div class="msg ${fixedIt ? 'w' : 'e'} banner" role="alert"><div class="grow"><b>${esc(dbgCrash.text)}</b></div>
        ${!fixedIt && dbgCrash.ours && dbgCrash.mission && !dbgFind.running ? `<button class="primary" data-act="dbg-find" data-v="${esc(dbgCrash.mission)}">Find and fix it</button>` : ''}</div>`;
    const server = !sv ? '<p class="hint">Set your DayZ Server folder on the <b>Test in DayZ</b> page first.</p>' : `
        <p><b>Got to:</b> ${esc(sv.stage)} ${sv.loaded ? '<span class="status on">● the loot system loaded</span>' : sv.file ? '<span class="status bad">● the loot system never finished loading</span>' : ''}</p>
        <p class="hint">${esc(sv.explanation)}</p>
        ${(sv.hints || []).map((x) => `<div class="msg w">${esc(x)}</div>`).join('')}
        <p class="hint">Log: ${sv.file ? `<code>${esc(sv.file)}</code> (${esc(new Date(sv.when).toLocaleString())})` : 'none yet'} ${dbg.running ? '<span class="status on">● DayZ Server is running</span>' : ''}</p>
        ${sv.crashFiles && sv.crashFiles.length ? `<p><b>Crash files</b> (send these with the report if you can):</p><ul>${sv.crashFiles.map((c) => `<li><code>${esc(c.name)}</code> <small class="hint">${esc(new Date(c.when).toLocaleString())}, ${Math.round(c.size / 1024)} KB</small></li>`).join('')}</ul>` : ''}
        ${sv.problems && sv.problems.length ? `<details><summary>Problem lines (${sv.problems.length})</summary>${lines(sv.problems)}</details>` : ''}
        ${sv.lastLines && sv.lastLines.length ? `<details ${sv.loaded ? '' : 'open'}><summary>The last lines it wrote</summary>${lines(sv.lastLines)}</details>` : ''}
        <div class="row">${dbg.profiles ? `<button class="small" data-act="open-file" data-v="${esc(dbg.profiles)}">Open the server's log folder</button>` : ''}</div>`;
    const missions = dbg.missions || [];
    const fr = dbgFind.result;
    // the mission picked: the one being looked at, else the one that just crashed, else the server's own
    const pick = [dbgCheck && dbgCheck.mission, fr && fr.mission, dbgCrash && dbgCrash.mission, dbg.mission].find((m) => m && missions.includes(m)) || missions[0] || '';
    const kinds = { e: 'e', w: 'w', ok: 'ok' };
    const checked = !dbgCheck ? '' : (dbgCheck.repaired ? `<div class="msg ok" role="status">Fixed by itself: ${dbgCheck.repaired.map((x) => esc(x)).join('<br>')}</div>` : '') +
      dbgCheck.findings.map((f) => `<div class="msg ${kinds[f.kind] || 'w'}">${f.file ? `<code>${esc(f.file)}</code> ` : ''}${esc(f.text)}</div>`).join('') +
      (dbgCheck.findings.some((f) => f.kind === 'w') ? (dbgCheck.ours ? '<div class="row"><button class="small" data-act="dbg-repair">Fix these again</button></div>'
        : '<p class="hint">This mission wasn\'t made by DayZ AIO, so the app doesn\'t change it: fix those files by hand (or ask its maker).</p>') : '');
    const finding = !(dbgFind.running || fr) ? '' : (dbgFind.running ? `<div class="bar" role="progressbar" aria-label="${dbgFind.repairing ? 'Checking the fix' : 'Finding what crashes it'}"><i id="dbgFindBar" style="width:${Math.round(dbgFind.fraction * 100)}%"></i></div>
          <div class="row"><p id="dbgFindText" class="grow">${esc(dbgFind.text || 'Starting…')}</p><button class="ghost small" data-act="dbg-find-stop">Stop</button></div>` : '') +
        (fr ? `<div class="msg ${fr.cause.length ? 'ok' : 'w'}"><b>${esc(fr.mission)}:</b> ${esc(fr.summary)}</div>
          ${(fr.notes || []).map((x) => `<div class="msg w">${esc(x)}</div>`).join('')}
          ${dbgFind.repair ? `<div class="msg ${dbgFind.repair.ok ? 'ok' : 'w'}" role="status">${dbgFind.repair.lines.map((x) => esc(x)).join('<br>')}</div>` : ''}
          ${fr.cause.length && !dbgFind.running && !(dbgFind.repair && dbgFind.repair.ok) ? `${fr.fix ? `<div class="row"><button class="primary" data-act="dbg-repair-map">Try the fix again</button></div>
            <details><summary>What the fix changes</summary><ul class="hint">${fr.fix.map((x) => `<li>${esc(x)}</li>`).join('')}</ul></details>` : ''}
            <div class="row"><button ${fr.fix ? 'class="ghost"' : ''} data-act="dbg-use-dayz">Use Chernarus's ${esc(fr.cause.map((c) => c.title.replace(/^the /, '')).join(', '))} in ${esc(fr.mission)}</button></div>
            <p class="hint">${fr.fix ? 'If the fix doesn\'t work: ' : ''}lets you play the map now: those files come from Chernarus instead (the map's own go to a backup first). They don't fit your map exactly${fr.cause.some((c) => c.key === 'areaflags') ? ' (the loot tiers would follow Chernarus\'s towns, not yours)' : ''}. Click <b>Copy report</b> and send it too, so the real cause gets fixed in the app.</p>` : ''}
          <details><summary>Every try (${fr.runs.length})</summary><ul>${fr.runs.map((x) => `<li>${esc(x)}</li>`).join('')}</ul></details>` : '');
    const fix = !missions.length ? '<p class="hint">Your DayZ Server has no missions yet (or its folder isn\'t set).</p>' : `
        <div class="row end"><label class="field" style="width:320px"><span>Mission</span><select id="dbgMission">${missions.map((m) => `<option ${m === pick ? 'selected' : ''}>${esc(m)}</option>`).join('')}</select></label>
          <button data-act="dbg-check" ${dbgFind.running ? 'disabled' : ''} title="Reads every file of the mission (loot, events, areas, spawns) and finds what would stop DayZ Server. A map made here is fixed by itself. Takes a few seconds.">Check and fix</button>
          <button class="primary" data-act="dbg-find" ${dbgFind.running ? 'disabled' : ''} title="For a map made here that crashes DayZ Server while it loads. It starts DayZ Server by itself a few times to find the file that causes the crash, fixes just that, and checks the server loads it. A backup is made first.">Find and fix a crash</button></div>
        <p class="hint"><b>Check and fix</b> takes seconds. <b>Find and fix a crash</b> takes a few minutes per try: it starts DayZ Server by itself, so leave its windows alone.</p>
        ${checked}${finding}`;
    const cl = dbg.client;
    const client = !cl ? '<p class="hint">No DayZ script log yet (it\'s written when you play).</p>' : `
        <p class="hint">Log: <code>${esc(cl.file)}</code> (${esc(cl.modified)})</p>
        ${(cl.hints || []).map((x) => `<div class="msg w">${esc(x)}</div>`).join('')}
        ${cl.problems && cl.problems.length ? `<details><summary>Problem lines (${cl.problems.length})</summary>${lines(cl.problems.slice(-80))}</details>` : '<p class="hint">No errors in it.</p>'}
        <button class="small" data-act="open-file" data-v="${esc(dbg.clientDir)}">Open DayZ's log folder</button>`;
    const errs = (dbg.errors || []).concat(pageErrors.map((e) => ({ at: e.at, what: e.what, message: e.message })));
    const appErr = errs.length ? `<div class="scroll" style="max-height:300px;overflow:auto"><table class="stack"><thead><tr><th>When</th><th>Doing</th><th>What went wrong</th></tr></thead><tbody>
        ${errs.slice(0, 60).map((e) => `<tr><td><small>${esc(e.at)}</small></td><td><code>${esc(e.what)}</code></td><td>${esc(e.message)}${e.detail ? `<br><small class="hint">${esc(e.detail)}</small>` : ''}</td></tr>`).join('')}</tbody></table></div>
        <div class="row"><button class="small" data-act="open-file" data-v="${esc(dbg.errorFile)}">Show the error file</button><button class="small ghost" data-act="dbg-clear">Clear the list</button></div>`
      : '<p class="hint">No errors yet.</p>';
    return h + crash +
      `<div class="card"><h3>Fix a mission</h3>${fix}</div>
      <div class="card"><h3>Send a report</h3><div class="row"><button class="primary" data-act="dbg-copy">Copy report</button><button data-act="dbg-save">Save it as a file</button><button class="ghost" data-act="dbg-refresh">Read the logs again</button></div>
        <p class="hint">Your folders, where DayZ Server stopped, the mission check, DayZ's script errors and this app's errors, in one text to paste into your message.</p></div>
      <div class="card"><h3>DayZ Server: where it stopped</h3>${server}</div>
      <div class="card"><h3>DayZ (the game): script errors</h3>${client}</div>
      <div class="card"><h3>This app's errors</h3>${appErr}</div>`;
  };

  R.test = () => {
    const r = gen();
    const pth = paths || { dayz: {}, server: {}, tools: {}, missions: [] };
    const isBuilt = built && built.mod === r.mod;
    const allFound = pth.dayz.ok && pth.server.ok && pth.tools.ok;
    const folders = `<div class="scroll"><table class="stack"><thead><tr><th>Program</th><th>Folder</th><th></th></tr></thead><tbody>
          ${folderRow('dayz', 'DayZ', pth.dayz, 'The game')}
          ${folderRow('server', 'DayZ Server', pth.server, 'Free in Steam → Library → Tools')}
          ${folderRow('tools', 'DayZ Tools', pth.tools, 'Free in Steam → Library → Tools. For signing and .paa textures')}
        </tbody></table></div>
        <div class="row" style="margin-top:10px">
          ${pth.missions.length ? `<label class="field" style="min-width:260px"><span>Server mission (for loot settings)</span><select data-on="mission">${pth.missions.map((m) => `<option ${m === pth.mission ? 'selected' : ''}>${esc(m)}</option>`).join('')}</select></label>` : ''}
          <button data-act="detect">Search Steam again</button>
        </div>`;
    return head('Test in DayZ', 'Try your mod on your own PC: one click builds it, puts it on a local DayZ Server and joins it with the game.') +
      `<div class="card hero"><h3>Quick test</h3>
        <div id="quickBox">${quickHtml()}</div>
        <p class="hint">Builds the mod, installs it on your server${r.client ? ' and in your game' : ''}, sets the server up for local testing, starts it, and joins as soon as it has loaded. If something is in the way (DayZ still open, the server running, a folder not found), the app fixes it, or asks first.</p>
        ${P.modded.enabled ? `<div class="msg ok">Modded server is on: Quick test also sets up and loads ${r.mods.workshop.length} other mod${r.mods.workshop.length === 1 ? '' : 's'} on port ${esc(P.modded.port || 2302)}. <button class="small" data-act="go" data-v="modded">Change</button></div>` : ''}
      </div>
      <div class="card"><h3>Your DayZ folders</h3>
        ${allFound ? `<p class="okline"><span class="status on">✓ DayZ, DayZ Server and DayZ Tools found</span>${pth.mission ? ` <small class="hint">Server mission: <b>${esc(pth.mission)}</b></small>` : ''}</p>
          ${fold('t-folders', 'Show or change the folders', folders)}` : folders}
      </div>
      ${testMenuCard(r)}
      ${gameChangesCard()}
      <div class="card"><h3>More</h3>
        ${fold('t-steps', 'Step by step (each part of the quick test on its own)', `<ol class="steps">
          <li><div><b>Build it</b>${isBuilt ? ` <span class="okt">done at ${esc(built.at)}</span>` : ''}</div><button data-act="build" ${r.errors.length ? 'disabled' : ''}>${isBuilt ? 'Build again' : 'Build mod'}</button></li>
          <li><div><b>Install it on your server</b><br><small class="hint">Copies @${esc(r.mod)}${r.client ? '' : ' (server only)'}, its key if signed${last && last.files.some((f) => f.path === 'server/types.xml') ? ', and your loot settings into the mission' : ''}.</small></div><button data-act="install-server" ${pth.server.ok ? '' : 'disabled'}>Install on server</button></li>
          ${r.client || r.test ? `<li><div><b>Copy it to your game</b><br><small class="hint">${r.client ? 'Players need it too. ' : 'Your game needs it for the Test menu. '}This copies @${esc(r.mod)}${r.test ? ` and @${esc(r.test.name)}` : ''} into your DayZ folder.</small></div><button data-act="install-game" ${pth.dayz.ok ? '' : 'disabled'}>Copy to DayZ</button></li>` : ''}
          <li><div><b>Set the server up for local testing</b> <small class="hint">(once)</small><br><small class="hint">Turns off signature checks (verifySignatures = 0 in serverDZ.cfg) so your unsigned test mod can join. A backup is made. Undo it before opening the server to players.</small></div><button data-act="prepare" ${pth.server.ok ? '' : 'disabled'}>Set up</button></li>
          <li><div><b>Start the server</b><br><small class="hint">Wait until its window says it's ready (a minute or two). Stop it before starting a new build.</small></div><div class="row"><button data-act="stop-server" ${pth.server.ok ? '' : 'disabled'}>Stop</button><button data-act="launch-server" ${pth.server.ok ? '' : 'disabled'}>Start server</button></div></li>
          <li><div><b>Start DayZ and join</b><br><small class="hint">Starts DayZ with BattlEye, the same way the DayZ Launcher does, and joins your server. Close DayZ first if it's open.</small></div><button class="primary" data-act="launch-game" ${pth.dayz.ok ? '' : 'disabled'}>Play</button></li>
        </ol>`)}
        ${fold('t-logs', 'Logs: script errors of the game and the server', `<p class="hint">Lines mentioning <code>${esc(r.mod)}</code> or errors are listed first.</p>
          <div class="row"><button data-act="logs">Read newest logs</button><label class="check" style="padding:0"><input type="checkbox" data-on="livelogs" ${liveLogs ? 'checked' : ''}><span>Refresh every 5 seconds</span></label></div>
          <div id="logBox">${logsHtml()}</div>`, !!logs)}
        ${fold('t-plain', 'Plain DayZ, with no mods', `<p class="hint">Check that your server and game work on their own: no mods and no Test menu. Play starts DayZ with BattlEye, the way the DayZ Launcher does. Stop the server before going back to testing your mod.</p>
          <div class="row"><button data-act="launch-server-plain" ${pth.server.ok ? '' : 'disabled'}>Start server with no mods</button><button data-act="stop-server" ${pth.server.ok ? '' : 'disabled'}>Stop server</button><button class="primary" data-act="launch-game-plain" ${pth.dayz.ok ? '' : 'disabled'}>Play with no mods</button></div>`)}
        ${fold('t-undo', 'Undo server changes', `<p class="hint">Puts back the newest backups of serverDZ.cfg and your mission's cfgeconomycore.xml that DayZ AIO made. Run it again to go back further. Your mod folders are left alone.</p>
          <div class="row"><button data-act="restore-server" ${pth.server.ok ? '' : 'disabled'}>Undo server changes…</button></div>`)}
        <div id="actionLog">${actionLogHtml()}</div>
      </div>`;
  };

  // ------------------------------------------------------------ render
  const nav = $('#nav'), editor = $('#editor');

  // ------------------------------------------------------------ Files on this PC
  const fmtSize = (b) => (b < 1024 ? `${b} bytes` : b < 1048576 ? `${(b / 1024).toFixed(b < 10240 ? 1 : 0)} KB` : b < 1073741824 ? `${(b / 1048576).toFixed(b < 10485760 ? 1 : 0)} MB` : `${(b / 1073741824).toFixed(2)} GB`);
  /** What the page should point out first: [{ kind: 'w'|'ok'|'e', text, act?, label? }] */
  function fsProblems(r) {
    const out = [];
    const items = r.places.flatMap((p) => p.items.map((i) => Object.assign({ place: p.title.charAt(0).toLowerCase() + p.title.slice(1) }, i)));
    if (r.keys.count && r.keys.needsCopy) {
      out.push({ kind: 'w', text: r.keys.backedUp ? `You have a new signing key since your last copy (${r.keys.backedUp}). Copy them again so a new PC can still sign your mods.`
        : `Your ${r.keys.count === 1 ? 'signing key has' : r.keys.count + ' signing keys have'} no copy anywhere else yet. If this PC breaks, servers won't accept new builds of your mods without it.`, act: 'fs-keys', label: 'Back up my keys…' });
    } else if (r.keys.count) out.push({ kind: 'ok', text: `Your signing keys were copied on ${r.keys.backedUp}.` });
    items.filter((i) => i.state === 'warn').forEach((i) => out.push({ kind: 'w', text: `${i.name} in ${i.place}: ${i.note}`, act: 'go', v: 'test', label: 'Test in DayZ' }));
    const left = r.tidies.find((t) => t.id === 'leftovers');
    if (left && left.count) out.push({ kind: 'w', text: `${left.count} leftover${left.count === 1 ? '' : 's'} of stopped jobs (${fmtSize(left.size)}).`, act: 'fs-clean', v: 'leftovers', label: 'Remove them' });
    const orphans = items.filter((i) => i.kind === 'installed' && i.removable);
    if (orphans.length) {
      const one = orphans.length === 1;
      out.push({ kind: 'w', text: `${orphans.map((i) => `${i.name} (in ${i.place})`).join(', ')}: ${one ? 'an old copy of a mod' : 'old copies of mods'} you no longer have a build of. Remove ${one ? 'it' : 'them'} below if you don't use ${one ? 'it' : 'them'} any more.` });
    }
    if (!out.some((x) => x.kind !== 'ok')) out.push({ kind: 'ok', text: 'Everything looks tidy: no leftovers, and every mod the app installed is the same as its build.' });
    return out;
  }
  function loadFiles() {
    if (fsBusy) return;
    fsBusy = true;
    call('files.scan').then((r) => { fsr = r; }).catch((e) => { fsr = { failed: e.message }; })
      .finally(() => { fsBusy = false; renderNav(); if (ui.sec === 'storage') renderEditor(); });
  }
  const KIND_ICON = { build: 'build', map: 'realmap', projects: 'open', keys: 'admin', downloads: 'realmap', installed: 'mod', link: 'modded', logs: 'debug', backups: 'save', mission: 'world', ce: 'loot', saved: 'scripts', workdrive: 'world', leftover: 'debug' };
  function fsItem(i) {
    const st = i.state ? `<small class="fs-state ${esc(i.state)}">${i.state === 'ok' ? '✓ ' : i.state === 'warn' ? '! ' : ''}${esc(i.note)}</small>` : '';
    const files = i.files && i.files.length ? `<details class="fs-files"><summary>${i.files.length === i.count || !i.count ? i.files.length : i.files.length + ' of ' + i.count} file${i.files.length === 1 ? '' : 's'}</summary><ul>${i.files.map((f) => `<li><code>${esc(f)}</code></li>`).join('')}</ul></details>` : '';
    const when = i.changed ? `<small class="hint">${esc(i.changed)}</small>` : '';
    return `<div class="fs-row">${ico(KIND_ICON[i.kind] || 'files')}<div class="fs-nm"><b>${esc(i.name).replace(/\\/g, '\\<wbr>')}</b>${when}</div>
      <div class="fs-wh"><span>${esc(i.what)}</span>${st}${files}</div>
      <div class="fs-sz">${i.kind === 'link' ? '' : fmtSize(i.size)}${i.count > 1 ? `<small>${i.count.toLocaleString()} files</small>` : ''}</div>
      <div class="fs-bt"><button class="small ghost" data-act="open-file" data-v="${esc(i.path)}">Open</button>${i.removable ? `<button class="small ghost danger" data-act="fs-remove" data-v="${esc(i.path)}">Remove</button>` : ''}</div></div>`;
  }
  R.storage = () => {
    const h = head('Files on this PC', 'Everything DayZ AIO keeps or has put on your PC: where it is, how big it is, and whether the mods it installed match your builds. <b>Open</b> shows a folder in File Explorer. The app removes its own leftovers by itself; the clean-ups below free more space.');
    if (!DESKTOP) return h + '<div class="card"><h3>In the browser</h3><p class="hint">The web version puts nothing on your PC: your project stays in this browser, and the only files are the .zip files you download. The Windows app has this page to show everything it keeps.</p></div>';
    if (!fsr) { loadFiles(); return h + '<div class="card"><p class="hint">Looking through the folders…</p></div>'; }
    if (fsr.failed) return h + `<div class="msg e">Couldn't look through the folders: ${esc(fsr.failed)}</div><button data-act="fs-refresh">Try again</button>`;
    const r = fsr;
    const checks = fsProblems(r).map((x) => `<div class="msg ${x.kind}"><span class="grow">${esc(x.text)}</span>${x.act ? `<button class="small ${x.act === 'fs-keys' ? 'primary' : ''}" data-act="${x.act}" ${x.v ? `data-v="${esc(x.v)}"` : ''}>${esc(x.label)}</button>` : ''}</div>`).join('');
    const tidies = r.tidies.map((t) => `<div class="fs-row tidy"><div class="fs-nm"><b>${esc(t.title)}</b>${t.safe ? '<small class="hint">also done by itself</small>' : ''}</div>
      <div class="fs-wh"><span>${esc(t.what)}</span>${t.paths && t.paths.length ? `<details class="fs-files"><summary>What it removes</summary><ul>${t.paths.map((x) => `<li><code>${esc(x)}</code></li>`).join('')}${t.count > t.paths.length ? `<li>…and ${t.count - t.paths.length} more</li>` : ''}</ul></details>` : ''}</div>
      <div class="fs-sz">${t.count ? fmtSize(t.size) : ''}<small>${t.count ? t.count.toLocaleString() + (t.id === 'downloads' ? ' folder' : ' item' + (t.count === 1 ? '' : 's')) : 'nothing'}</small></div>
      <div class="fs-bt"><button class="small" data-act="fs-clean" data-v="${esc(t.id)}" ${t.count ? '' : 'disabled'}>${t.id === 'downloads' ? 'Clear' : 'Clean up'}</button></div></div>`).join('');
    const safeCount = r.tidies.filter((t) => ['leftovers', 'backups', 'logs'].includes(t.id)).reduce((a, t) => a + t.count, 0);
    const places = r.places.map((p) => `<div class="card fs-place"><h3>${esc(p.title)} <span class="n">${fmtSize(p.size)}</span></h3>
      <div class="fs-where"><code>${esc(p.path)}</code>${p.found ? `<button class="small ghost" data-act="open-file" data-v="${esc(p.path)}">Open</button>` : '<small class="hint">not made yet</small>'}</div>
      <p class="hint">${esc(p.what)}</p>
      ${p.items.length ? p.items.map(fsItem).join('') : '<p class="hint">Nothing here.</p>'}
      ${p.id === 'output' && p.items.some((i) => i.kind === 'map') ? '<p class="hint">Delete a map on the <b>Real-world map</b> page (it knows when one is busy).</p>' : ''}</div>`).join('');
    return h + `<div class="card fs-check"><h3>Check</h3>${checks}
        <div class="row"><button class="small ghost" data-act="fs-refresh">Look again</button><button class="small ghost" data-act="fs-keys">Back up my keys…</button>
        <small class="hint grow" style="text-align:right">${r.places.length} places, ${fmtSize(r.total)} in all</small></div></div>
      <div class="card"><h3>Clean up</h3>
        <div class="row"><button class="primary" data-act="fs-clean" data-v="all" ${safeCount ? '' : 'disabled'}>Clean up leftovers, old backups and old logs</button><span class="hint">Your mods, maps, projects and keys are never touched.</span></div>
        ${fsLog.length ? `<div class="msg ok" role="status">${fsLog.map((x) => esc(x)).join('<br>')}</div>` : ''}
        ${tidies}</div>
      ${places}
      <div class="card"><h3>Windows settings</h3><p class="hint">${r.associated ? 'Double-clicking a .dzmod project opens it in DayZ AIO (a setting for your Windows user only, nothing else).' : 'Nothing: DayZ AIO doesn\'t change Windows settings, start with Windows or install anything.'}</p>
        ${r.associated ? '' : '<div class="row"><button class="small" data-act="associate">Open .dzmod files with DayZ AIO</button></div>'}</div>`;
  };

  function renderNav() {
    const btn = ([id, label, n]) => {
      const c = n();
      return `<button data-sec="${id}" aria-current="${ui.sec === id}">${ico(id)}<span class="nl">${label}</span>${c !== '' && c !== 0 ? `<span class="n ${c === '!' ? 'bad' : ''}">${c}</span>` : ''}</button>`;
    };
    nav.innerHTML = NAV_GROUPS.map(([group, ids]) => {
      const list = ids.filter((id) => DESKTOP || !['test', 'storage'].includes(id)).map((id) => SECTIONS.find((s) => s[0] === id)).filter(Boolean);
      return list.length ? `<div class="navh">${group}</div>${list.map(btn).join('')}` : '';
    }).join('') + (appVersion ? `<div class="navfoot">DayZ AIO ${esc(appVersion)}</div>` : '');
  }
  // ------------------------------------------------------------ what to do next (a short note at the top of each page)
  const NEXT_OFF = 'dzmm.nextstep.off';
  const nextOff = () => { try { return localStorage.getItem(NEXT_OFF) === '1'; } catch (e) { return false; } };
  // how many parts of the mod are filled in (the menu's counts, without the pages that aren't part of the mod)
  const contentCount = () => SECTIONS.filter(([id]) => !['mod', 'build', 'test', 'realmap', 'modsettings', 'debug', 'storage'].includes(id))
    .map(([, , n]) => n()).filter((c) => c !== '' && c !== 0 && c !== '!').length;
  /** { text, label, act, v } for the page shown, or null when there's nothing to suggest. */
  function nextStep() {
    const sec = ui.sec, n = contentCount(), errors = last && last.errors.length;
    const page = {
      items: !P.items.length && { text: 'Make your first item: click Add an item and pick what it\'s based on.', label: 'Add an item', act: 'add-item' },
      tweaks: !P.overrides.length && { text: 'Pick a DayZ item to change, like a gun\'s magazine or a backpack\'s size.', label: 'Change a vanilla item', act: 'add-ov' },
      crafting: !P.recipes.length && { text: 'Add a recipe: two items that make something new.', label: 'Add a recipe', act: 'add-rec' },
      loot: !lootDb && (DESKTOP && paths && paths.server.ok
        ? { text: 'Load your server\'s types.xml to see and change what spawns.', label: 'Load from my server', act: 'loot-server' }
        : { text: 'Open a types.xml file (from your server\'s mission folder) to see and change what spawns.', label: 'Open a types.xml…', act: 'loot-pick' }),
      events: !evDb && (DESKTOP && paths && paths.server.ok
        ? { text: 'Load your server\'s events.xml to change how many cars, crashes and animals there are.', label: 'Load from my server', act: 'ev-server' }
        : { text: 'Open an events.xml file (from your server\'s mission folder) to change it.', label: 'Open an events.xml…', act: 'ev-pick' }),
      modsettings: DESKTOP && paths && !paths.server.ok && { text: 'First tell the app where your DayZ Server is, on Test in DayZ.', label: 'Go there', act: 'go', v: 'test' },
    }[sec];
    if (page) return page;
    if (sec === 'realmap' || sec === 'modsettings' || sec === 'storage') return null; // they guide you themselves
    if (!n) return sec === 'mod'
      ? { text: 'Start here: name your mod, then click below what it should do. Or start from an example under New from template (at the top).' }
      : sec === 'build' || sec === 'test' ? { text: 'Your mod doesn\'t do anything yet. Choose what it should do on Mod details first.', label: 'Mod details', act: 'go', v: 'mod' } : null;
    if (errors) return sec === 'build' ? { text: 'Fix the red items below; then the mod can be built.' }
      : { text: `There's ${errors === 1 ? 'one thing' : errors + ' things'} to fix before the mod can be built.`, label: 'Show me', act: 'go', v: 'build' };
    if (!DESKTOP) return built && built.edits === edits && !doc.dirty
      ? { text: `Done: unzip ${built.mod}.zip and follow its README.txt to install it. Change anything and build again to update it.` }
      : built && built.edits === edits
      ? { text: `Downloaded ${built.mod}.zip: unzip it and follow its README.txt. Save the project too, to change the mod later.`, label: 'Save project', act: 'save' }
      : { text: 'When you\'re done, click Build mod (.zip) to download your mod. Save the project too, to change it later.', label: 'Build mod (.zip)', act: 'build' };
    if (built && built.edits !== edits) return { text: 'You changed the mod since you built it. Build it again to use the changes in game.', label: 'Build mod', act: 'build' };
    if (!built) return sec === 'build' ? { text: 'Your mod has no problems. Build it: it goes into the folder shown below.', label: 'Build mod', act: 'build' }
      : { text: 'Your mod has no problems. When you\'re done with it, build it (you can still change it after).', label: 'Build mod', act: 'build' };
    if (paths && !(paths.dayz.ok && paths.server.ok)) return sec === 'test' ? { text: 'Tell the app where DayZ and DayZ Server are (below), or click Search Steam again.' }
      : { text: 'Built. To try it in game, tell the app where DayZ and DayZ Server are.', label: 'Test in DayZ', act: 'go', v: 'test' };
    if (sec === 'test') return quick ? null : { text: 'Quick test builds the mod, installs it and starts the server and DayZ for you.', label: '▶ Quick test', act: 'quick' };
    if (doc.dirty) return { text: 'Built. Save the project to keep your work, then try the mod in game.', label: 'Save project', act: 'save' };
    return { text: 'Built. Try it in game: Quick test starts a local server and DayZ with your mod.', label: 'Test in DayZ', act: 'go', v: 'test' };
  }
  function nextHtml() {
    if (nextOff()) return ui.sec === 'mod' ? '<div id="nextStep" class="next off"><button class="small ghost" data-act="next-on" data-tip="Show a note at the top of each page with what to do next.">Show what to do next</button></div>' : '<div id="nextStep" hidden></div>';
    const n = nextStep();
    if (!n) return '<div id="nextStep" hidden></div>';
    return `<div id="nextStep" class="next" role="status"><b>Next</b><p>${esc(n.text)}</p>${n.label ? `<button class="small primary" data-act="${n.act}" ${n.v ? `data-v="${esc(n.v)}"` : ''}>${esc(n.label)}</button>` : ''}<button class="small ghost x" data-act="next-off" aria-label="Hide these notes" data-tip="Hide these notes about what to do next. Turn them on again on Mod details.">✕</button></div>`;
  }
  function renderNext() { const el = $('#nextStep'); if (el) el.outerHTML = nextHtml(); }

  function renderEditor() {
    const y = window.scrollY;
    // the mod's files show beside the page when you ask for them (Files), except on pages that don't change them
    document.body.classList.toggle('wide', !ui.files || NO_FILES.includes(ui.sec));
    updateFilesBtn();
    editor.innerHTML = R[ui.sec]();
    const h = editor.querySelector(':scope > header');
    if (h) h.insertAdjacentHTML('afterend', nextHtml()); else editor.insertAdjacentHTML('afterbegin', nextHtml());
    window.scrollTo(0, y);
    bindDrop();
    mountMap();
    if (window.DZRealMap) window.DZRealMap.mount(ui.sec === 'realmap' ? $('#rmRoot') : null, rmCtx);
    if (window.DZModSettings && ui.sec === 'modsettings') window.DZModSettings.mount($('#msRoot'), msCtx);
    if (ui.sec === 'mod' && DESKTOP) renderRecent();
    // first visit to the Loot editor on the desktop: read the server's types.xml
    if (ui.sec === 'loot' && DESKTOP && !lootDb && !lootTried && paths && paths.server.ok && paths.mission) { lootTried = true; A['loot-server'](); }
  }
  let lootTried = false;
  const NO_FILES = ['realmap', 'modsettings', 'test', 'debug', 'storage'];
  function updateFilesBtn() {
    const b = $('#filesBtn');
    if (!b) return;
    const none = NO_FILES.includes(ui.sec);
    b.disabled = none;
    b.setAttribute('aria-pressed', String(!none && ui.files));
    b.dataset.tip = none ? 'This page doesn\'t change your mod\'s files, so there are none to show here.'
      : ui.files ? 'Hide your mod\'s files.' : 'Show the files your mod is made of (config.cpp, types.xml and the rest) next to the page, updated as you change things.';
  }
  function setFiles(on) {
    ui.files = !!on;
    try { if (ui.files) localStorage.setItem(STORE_FILES, '1'); else localStorage.removeItem(STORE_FILES); } catch (e) { /* ignore */ }
    renderEditor();
  }
  function renderList() {
    const l = $('#list');
    if (!l) return;
    l.innerHTML = ui.sec === 'items' ? itemList() : ui.sec === 'tweaks' ? ovList() : recList();
  }
  function renderAll() { renderNav(); renderEditor(); changed(true); }
  function go(sec) { ui.sec = sec; renderNav(); renderEditor(); editor.focus({ preventScroll: true }); window.scrollTo(0, 0); }
  async function renderRecent() {
    const box = $('#recent');
    if (!box) return;
    const list = await act(() => call('project.recent'));
    if (!list || !$('#recent')) return;
    box.innerHTML = list.length ? list.map((r) => `<div class="recent"><button class="it" data-act="open-recent" data-v="${esc(r.path)}" ${r.exists ? '' : 'disabled'}>${esc(r.name)}<small>${esc(r.folder)}${r.modified ? ' · ' + esc(r.modified) : ' · missing'}</small></button><button class="small ghost" data-act="forget" data-v="${esc(r.path)}" aria-label="Remove from list">✕</button></div>`).join('')
      : '<p class="hint">Projects you save or open show here.</p>';
  }

  let genTimer = 0;
  function changed(now) {
    clearTimeout(genTimer);
    const run = () => {
      last = gen();
      updateClassList();
      $('#modLabel').textContent = '@' + last.mod + (doc.path ? ' · ' + fileName(doc.path) : '');
      renderNav();
      renderPreview();
      updateAssetList();
      const ml = $('#modLaunch');
      if (ml) ml.textContent = launchText(last);
      renderNext();
      save();
    };
    if (now) run(); else genTimer = setTimeout(run, 120);
  }
  function touch() { edits++; if (!doc.dirty) setDoc(undefined, true); recordSoon(); }

  function previewFiles() {
    const r = last;
    const list = r.files.map((f) => ({ path: f.path, text: typeof f.data === 'string' ? f.data : `(${f.data.length} bytes)` }));
    list.splice(1, 0, { path: `@${r.mod}/addons/${r.mod}.pbo`, text: `Packed when you click Build. It will contain:\n\n${r.pboFiles.map((f) => '  ' + f.path.replace(/\//g, '\\')).join('\n')}\n\nwith prefix "${r.mod}".` });
    return list;
  }
  function renderPreview() {
    const files = previewFiles();
    if (!files.find((f) => f.path === ui.file)) ui.file = files.find((f) => f.path.endsWith('config.cpp')).path;
    $('#tree').innerHTML = files.map((f) => `<button data-file="${esc(f.path)}" aria-current="${f.path === ui.file}" title="${esc(f.path)}">${esc(f.path)}</button>`).join('');
    $('#code').textContent = files.find((f) => f.path === ui.file).text;
  }
  function updateAssetList() {
    $('#assetList').innerHTML = P.assets.map((a) => `<option value="${esc(a.path)}">`).join('');
  }

  // ------------------------------------------------------------ actions
  function uniqueCls(base) {
    const mod = G.modId(P);
    let n = P.items.length + 1, c;
    do { c = `${mod}_${base}${n}`; n++; } while (P.items.some((i) => i.cls === c));
    return c;
  }
  const mod = () => G.modId(P);
  async function runStep(cmd, args, render) {
    const res = await act(() => call(cmd, Object.assign({ mod: mod() }, args)));
    if (res) notifyResult(res);
    if (render !== false) renderEditor();
    return res;
  }
  const A = {
    'fs-refresh': () => { fsr = null; fsLog = []; renderEditor(); },
    'fs-clean': async (v) => {
      const t = fsr && fsr.tidies ? fsr.tidies.find((x) => x.id === v) : null;
      if (v === 'downloads' && !(await ask(`Clear the map downloads (${fmtSize(t ? t.size : 0)})? The next map you make downloads its heights, map data and pictures again, which takes longer.`))) return;
      const r = await act(() => call('files.clean', { id: v }));
      if (!r) return;
      fsr = r.report; fsLog = r.log;
      toast(r.log[0] || 'Cleaned up');
      renderNav(); renderEditor();
    },
    'fs-remove': async (v) => {
      const it = fsr && fsr.places ? fsr.places.flatMap((p) => p.items).find((i) => i.path === v) : null;
      const name = it ? `${it.name} (${fmtSize(it.size)})` : v;
      if (!(await ask(`Remove ${name}?\n\n${v}\n\nIt goes for good (not to the Recycle Bin).`))) return;
      const r = await act(() => call('files.remove', { path: v }));
      if (!r) return;
      fsr = r.report; fsLog = r.log;
      toast(r.log[0]);
      renderNav(); renderEditor();
    },
    'fs-keys': async () => {
      const r = await act(() => call('files.backupKeys'));
      if (!r) return;
      fsr = r.report; fsLog = r.log;
      notify(r.log[0]); toast('Copied your signing keys');
      renderNav(); if (ui.sec === 'storage') renderEditor();
    },
    'dbg-refresh': () => { dbg = null; dbgCrash = null; renderEditor(); renderNav(); },
    'dbg-check': async () => {
      const m = (editor.querySelector('#dbgMission') || {}).value;
      if (!m) return;
      toast('Checking ' + m + '…');
      let r = await act(() => call('debug.check', { mission: m }));
      if (!r) return;
      // a mission the app made: what would crash it is repaired straight away, then it is checked again
      if (r.ours && r.findings.some((f) => f.kind === 'w')) {
        const fixed = await act(() => call('debug.repair', { mission: m }));
        if (fixed) { fixed.forEach((t) => notify(t)); toast('Fixed by itself: ' + fixed[0]); r = (await act(() => call('debug.check', { mission: m }))) || r; r.repaired = fixed; }
      }
      dbgCheck = r;
      renderEditor();
    },
    'dbg-repair': async () => {
      if (!dbgCheck) return;
      const r = await act(() => call('debug.repair', { mission: dbgCheck.mission }));
      if (r) { r.forEach((t) => notify(t)); toast(r[0]); const c = await act(() => call('debug.check', { mission: dbgCheck.mission })); if (c) dbgCheck = c; renderEditor(); }
    },
    'dbg-find': async (v) => {
      // Find and fix: finds what crashes the mission, then puts in the fix for it and checks that the server loads
      const m = v || (editor.querySelector('#dbgMission') || {}).value;
      if (!m || dbgFind.running) return;
      Object.assign(dbgFind, { running: true, repairing: false, text: '', fraction: 0, result: null, repair: null });
      renderEditor();
      const r = await act(() => call('debug.find', { mission: m }));
      dbgFind.running = false;
      if (r) {
        dbgFind.result = r;
        notify(r.summary, r.cause.length ? 'ok' : 'w');
        if (r.fix) { dbg = null; return A['dbg-repair-map'](); }
      }
      dbg = null; // the logs changed
      if (ui.sec === 'debug') renderEditor();
    },
    'dbg-find-stop': async () => { await act(() => call('debug.findStop')); },
    'dbg-repair-map': async () => {
      const fr = dbgFind.result;
      if (!fr || !fr.fix || dbgFind.running) return;
      Object.assign(dbgFind, { running: true, repairing: true, text: '', fraction: 0, repair: null });
      renderEditor();
      const r = await act(() => call('debug.repairMap', { mission: fr.mission }));
      Object.assign(dbgFind, { running: false, repairing: false });
      if (r) {
        dbgFind.repair = r;
        notify(r.lines[0], r.ok ? 'ok' : 'w');
        toast(r.ok ? 'Map repaired and checked: DayZ Server loads it.' : 'The fix didn\'t work: nothing was changed.');
        if (r.ok && dbgCrash && dbgCrash.mission === fr.mission) { dbgCrash = null; renderNav(); renderHealthSoon(); }
      }
      dbg = null; dbgCheck = null; // the logs and the mission changed
      if (ui.sec === 'debug') renderEditor();
    },
    'dbg-use-dayz': async () => {
      const fr = dbgFind.result;
      if (!fr || !fr.cause.length) return;
      const r = await act(() => call('debug.useDayZ', { mission: fr.mission, parts: fr.cause.map((c) => c.key) }));
      if (r) { r.forEach((t) => notify(t)); toast(r[0]); }
    },
    'dbg-copy': async () => {
      const r = await act(() => call('debug.report', { mission: dbgCheck ? dbgCheck.mission : (editor.querySelector('#dbgMission') || {}).value }));
      if (!r) return;
      const text = r.text + (pageErrors.length ? '\n== Errors on the page\n' + pageErrors.map((e) => `${e.at}  ${e.what}: ${e.message}`).join('\n') : '');
      if (await act(() => call('debug.copy', { text })) !== undefined) toast('Report copied: paste it into your message.');
    },
    'dbg-save': async () => {
      const r = await act(() => call('debug.report', { mission: dbgCheck ? dbgCheck.mission : (editor.querySelector('#dbgMission') || {}).value }));
      if (!r) return;
      const f = await act(() => call('debug.save', { text: r.text }));
      if (f) toast('Saved ' + f.file);
    },
    'dbg-clear': async () => { await act(() => call('debug.clear')); pageErrors.length = 0; dbg = null; renderEditor(); },
    go: (v) => go(v),
    'add-item': () => { P.items.push(C.makeItem(C.BASES[1], uniqueCls('Item'))); ui.item = P.items.length - 1; renderEditor(); },
    'sel-item': (v) => { ui.item = +v; renderEditor(); },
    'dup-item': () => { const c = JSON.parse(JSON.stringify(P.items[ui.item])); c.cls = uniqueCls('Item'); P.items.splice(ui.item + 1, 0, c); ui.item++; renderEditor(); },
    'del-item': async () => { if (await ask('Delete this item?')) { P.items.splice(ui.item, 1); ui.item = Math.max(0, ui.item - 1); renderEditor(); touch(); changed(); } },
    'tex-add': () => { P.items[ui.item].textures.push(''); renderEditor(); },
    'tex-del': () => { P.items[ui.item].textures.pop(); renderEditor(); },
    'tex-fill': () => { const t = P.items[ui.item].textures; t.fill(t[0] || ''); renderEditor(); },
    'add-ov': () => { P.overrides.push(newOverride()); ui.ov = P.overrides.length - 1; renderEditor(); },
    'sel-ov': (v) => { ui.ov = +v; renderEditor(); },
    'del-ov': () => { P.overrides.splice(ui.ov, 1); ui.ov = Math.max(0, ui.ov - 1); renderEditor(); },
    'ins-prop': (v) => { const o = P.overrides[ui.ov]; o.props = (o.props.trim() ? o.props.replace(/\s*$/, '\n') : '') + v; renderEditor(); },
    'add-rec': () => { P.recipes.push({ name: '', instant: false, seconds: 3, result: '', count: 1, ing: [{ items: '', use: 'destroy', amount: 1 }, { items: '', use: 'keep', amount: 1 }] }); ui.rec = P.recipes.length - 1; renderEditor(); },
    'sel-rec': (v) => { ui.rec = +v; renderEditor(); },
    'del-rec': () => { P.recipes.splice(ui.rec, 1); ui.rec = Math.max(0, ui.rec - 1); renderEditor(); },
    preset: (v) => { P.loadout.items = C.LOADOUT_PRESETS[v].slice(); P.loadout.hands = C.LOADOUT_HANDS[v] || ''; renderEditor(); },
    'add-obj': () => { P.objects.push({ type: '', pos: '', ori: '0 0 0' }); renderEditor(); },
    'del-obj': (v) => { P.objects.splice(+v, 1); renderEditor(); },
    'clear-obj': async () => { if (await ask('Remove all world objects?')) { P.objects = []; renderEditor(); touch(); changed(); } },
    'import-obj': () => {
      const got = G.parseEditorExport($('#importText').value);
      if (!got.length) return toast('No objects found in that text');
      P.objects.push(...got); mapChanged(); if (mapCtl) mapCtl.draw(); toast(`Imported ${got.length} objects`);
    },
    'import-rm': () => {
      const got = G.parseRemovals($('#importText').value);
      if (!got.length) return toast('No removed objects found in that text');
      P.removals.push(...got); mapChanged(); if (mapCtl) mapCtl.draw(); toast(`Imported ${got.length} removals`);
    },
    'add-rm': () => { P.removals.push({ type: '', pos: '', radius: 30 }); renderEditor(); },
    'del-rm': (v) => { P.removals.splice(+v, 1); renderEditor(); },
    'clear-rm': async () => { if (await ask('Put back everything you removed from the map?')) { P.removals = []; ui.mapSel = null; renderEditor(); touch(); changed(); } },
    // map editor
    'map-tool': (v) => {
      ui.mapTool = v;
      editor.querySelectorAll('[data-act=map-tool]').forEach((b) => b.setAttribute('aria-pressed', b.dataset.v === v));
      $('#mapOpts').innerHTML = mapOptsHtml();
      const c = $('#mapCanvas');
      if (c) c.style.cursor = v === 'move' ? 'grab' : 'crosshair';
      const first = $('#mapOpts input');
      if (first && !first.value) first.focus({ preventScroll: true });
    },
    'map-fit': () => { if (mapCtl) mapCtl.fit(); },
    'map-go': () => mapGo(),
    'map-show': (v) => {
      const [kind, i] = v.split(':');
      const m = mapMarkers().find((x) => x.kind === kind && x.i === +i);
      if (!m || !mapCtl) return toast('That one has no position yet');
      mapSelect(m);
      mapCtl.zoomTo(m.x, m.z, Math.max(ui.mapView.scale || 0, 0.6));
      mapCtl.select(m);
      $('#mapCanvas').scrollIntoView({ block: 'center', behavior: 'smooth' });
    },
    'map-del': () => { if (ui.mapSel) mapDelete(ui.mapSel); },
    'map-rot': (v) => { if (ui.mapSel) mapRotate(ui.mapSel, Number(v)); },
    'map-dup': () => { if (ui.mapSel) mapDuplicate(ui.mapSel); },
    'map-initc': async () => {
      const text = G.objectsInitC(P.objects);
      if (!text) return toast('No placed objects with a class name and position');
      $('#importText').value = text;
      try { await navigator.clipboard.writeText(text); toast('Copied: paste it into DayZ Editor (File → Import) or a mission\'s init.c'); } catch (e) { toast('It\'s in the box below: select it and press Ctrl+C'); }
    },
    // vehicles
    'add-veh': (v) => { P.vehicles.push({ type: v, pos: '', ori: '0', parts: '' }); renderEditor(); const b = editor.querySelectorAll('[data-k$=".pos"]'); if (b.length) b[b.length - 1].focus(); },
    'del-veh': (v) => { P.vehicles.splice(+v, 1); renderEditor(); },
    'veh-map': (v) => showOnMap('vehicle', +v),
    // airdrops
    'ad-preset': (v) => { P.features.airdrop.items = C.AIRDROP_PRESETS[v].slice(); renderEditor(); toast(`Crates now hold ${v.toLowerCase()} loot`); },
    // events
    'ev-server': async () => {
      const r = await act(() => call('loot.readTypes', { name: 'events.xml' }));
      if (!r) return;
      try { setEvents(r.text, r.file); } catch (err) { return notify(err.message, 'e'); }
      renderEditor(); renderNav();
      toast(`Loaded ${evDb.list.length} events`);
    },
    'ev-pick': async () => {
      if (!DESKTOP) return $('#evFile').click();
      const r = await act(() => call('loot.readTypes', { name: 'events.xml', pick: true }));
      if (!r) return;
      try { setEvents(r.text, r.file); } catch (err) { return notify(err.message, 'e'); }
      renderEditor(); renderNav();
      toast(`Loaded ${evDb.list.length} events`);
    },
    'ev-reset': (v) => { delete P.events[v]; refreshEvents(); },
    'ev-mul': () => {
      const x = Number($('#evMul').value);
      if (!(x >= 0)) return toast('Type a number, e.g. 2 or 0.5');
      evBulk(`Amount × ${x}`, (n) => {
        const e = evGet(n);
        const scaled = (f) => (e[f] == null ? null : Math.round(Number(e[f]) * x));
        const nominal = scaled('nominal'), max = scaled('max');
        const min = e.min == null ? null : Math.min(nominal ?? Infinity, scaled('min'));
        if (nominal === e.nominal && min === e.min && max === e.max) return false;
        if (!evEntry(n)) return false;
        Object.assign(P.events[n], { nominal, min, max: max == null ? null : Math.max(max, nominal ?? 0) });
      });
    },
    'ev-on': () => evBulk('Turned on', (n) => { if (Number(evGet(n).active) === 1 || !evEntry(n)) return false; P.events[n].active = 1; }),
    'ev-off': () => evBulk('Turned off', (n) => { if (Number(evGet(n).active) === 0 || !evEntry(n)) return false; P.events[n].active = 0; }),
    'ev-reset-all': () => evBulk('Reset', (n) => { if (!P.events[n]) return false; delete P.events[n]; }),
    // economy settings
    'glob-load': async () => {
      const r = await act(() => call('loot.readTypes', { name: 'globals.xml' }));
      if (!r) return;
      const vars = {};
      for (const m of r.text.matchAll(/<var\s+name\s*=\s*"([A-Za-z0-9_]+)"[^>]*?value\s*=\s*"([^"]*)"/g)) vars[m[1].toLowerCase()] = m[2];
      let n = 0;
      G.GLOBALS.forEach((g) => { const v = vars[g.name.toLowerCase()]; if (v !== undefined) { P.globals[g.name] = v; n++; } });
      renderEditor(); renderNav(); touch(); changed();
      toast(n ? `Loaded ${n} economy settings from globals.xml` : 'No economy settings found in that globals.xml');
    },
    'glob-save': async () => {
      const values = {};
      G.GLOBALS.forEach((g) => {
        const v = Number(P.globals[g.name]);
        if (String(P.globals[g.name] ?? '').trim() === '' || !Number.isFinite(v)) return;
        values[g.name] = g.type === 0 ? String(Math.round(v)) : String(Math.round(v * 1e6) / 1e6);
      });
      const n = Object.keys(values).length;
      if (!n) return toast('Fill in at least one economy setting first');
      if (!(await ask(`Write ${n} economy setting${n > 1 ? 's' : ''} into your server's globals.xml? A backup is made first.`))) return;
      const res = await runStep('server.writeGlobals', { values }, false);
      if (res) toast(res[0]);
    },
    'glob-clear': async () => { if (await ask('Clear all economy settings in this project?')) { P.globals = {}; renderEditor(); renderNav(); touch(); changed(); } },
    'map-pic': () => $('#mapPic').click(),
    'map-pic-del': async () => {
      const key = picKey();
      await DZMap.savePicture(key, null).catch(() => {});
      mapImages[key] = false;
      renderEditor();
    },
    // modded server
    'mod-add': () => { P.modded.mods.push({ name: '', id: '', client: true, on: true }); renderEditor(); const ins = editor.querySelectorAll('[data-k$=".name"]'); if (ins.length) ins[ins.length - 1].focus(); },
    // a map made on the Real-world map page: its @mod first in the load order (maps load before the mods that use them)
    'mod-addmap': (v) => {
      const folder = '@' + v, l = P.modded.mods;
      const i = l.findIndex((m) => (m.name || '').toLowerCase() === folder.toLowerCase());
      const row = i >= 0 ? l.splice(i, 1)[0] : { name: folder, id: '', client: true };
      row.on = true; row.client = true;
      l.unshift(row);
      renderEditor(); toast(`Added ${folder}. Click Set up my server again.`);
    },
    'mod-del': (v) => { P.modded.mods.splice(+v, 1); renderEditor(); },
    'mod-up': (v) => { const l = P.modded.mods, n = +v; if (n > 0) { [l[n - 1], l[n]] = [l[n], l[n - 1]]; renderEditor(); } },
    'mod-down': (v) => { const l = P.modded.mods, n = +v; if (n < l.length - 1) { [l[n + 1], l[n]] = [l[n], l[n + 1]]; renderEditor(); } },
    'mod-link': (v) => {
      const url = 'https://steamcommunity.com/sharedfiles/filedetails/?id=' + v;
      if (DESKTOP) act(() => call('shell.url', { url })); else window.open(url, '_blank', 'noopener');
    },
    'ws-find': async () => {
      const list = await act(() => call('workshop.list'));
      if (!list) return;
      wsFound = list;
      renderEditor();
      toast(list.length ? `Found ${list.length} Workshop mod${list.length > 1 ? 's' : ''}` : 'No Workshop mods downloaded yet');
    },
    'ws-add': (v) => {
      const w = (wsFound || []).find((x) => x.id === v);
      if (!w || P.modded.mods.some((m) => String(m.id).trim() === w.id)) return;
      P.modded.mods.push({ name: w.folder, id: w.id, client: true, on: true });
      P.modded.enabled = true;
      renderEditor();
    },
    'show-file': (v) => { ui.file = v; if (!ui.files) setFiles(true); renderPreview(); toast('Showing ' + v.split('/').pop() + ' on the right'); },
    'srv-setup': () => serverSetup(),
    'srv-start': async () => { const md = moddedLaunch(gen()); if (!md) return; await runStep('launch.server', md.server); pollServer(); },
    'srv-play': () => { const md = moddedLaunch(gen()); if (md) runStep('launch.game', md.game); },
    snip: (key) => {
      const [, code] = C.SNIPPETS[key][+$('#snip-' + key).value];
      P.scripts[key] = (P.scripts[key].trim() ? P.scripts[key].replace(/\s*$/, '\n\n') : '') + code;
      renderEditor();
    },
    'del-asset': (v) => { P.assets.splice(+v, 1); renderEditor(); }, // bytes stay in memory so undo can bring the file back
    variants: () => {
      const it = P.items[ui.item];
      const names = $('#varNames').value.split(',').map((x) => x.trim()).filter(Boolean);
      if (!names.length) { $('#varNames').focus(); return toast('Type at least one colour'); }
      const tex = $('#varTex').value.trim();
      const made = [];
      names.forEach((name) => {
        const word = name.replace(/[^A-Za-z0-9]+/g, '');
        if (!word) return;
        const cls = `${it.cls || 'Item'}_${word[0].toUpperCase()}${word.slice(1)}`;
        if (P.items.some((x) => x.cls === cls)) return;
        const c = JSON.parse(JSON.stringify(it));
        c.cls = cls;
        c.displayName = `${it.displayName || it.cls} (${name})`;
        if (tex) c.textures = (c.textures.length ? c.textures : ['']).map(() => tex.replace(/\{colou?r\}/gi, word.toLowerCase()));
        made.push(c);
      });
      if (!made.length) return toast('Those variants already exist');
      P.items.splice(ui.item + 1, 0, ...made);
      renderEditor();
      toast(`Made ${made.length} variant${made.length > 1 ? 's' : ''}`);
    },
    'lo-add': () => {
      const box = $('#loAdd');
      const v = box.value.trim();
      if (!v) return;
      P.loadout.items = filled(P.loadout.items).concat(v);
      renderEditor();
      $('#loAdd').focus();
    },
    'add-zone': () => { P.features.zones.list.push({ name: '', pos: '', radius: 100 }); renderEditor(); },
    'settings-me': () => {
      if (!steamId) return;
      const now = String(P.settings.ids || '').replace(/\s+$/, '');
      P.settings.ids = (now ? now + '\n' : '') + steamId + '  me';
      renderEditor();
    },
    'del-zone': (v) => { P.features.zones.list.splice(+v, 1); renderEditor(); },
    // loot editor
    'loot-server': async () => {
      const r = await act(() => call('loot.readTypes'));
      if (!r) return;
      try { setLootDb(r.text, r.file); } catch (err) { return notify(err.message, 'e'); }
      changed(true);
      if (ui.sec === 'loot') renderEditor();
      toast(`Loaded ${lootDb.list.length} loot items`);
    },
    'loot-pick': async () => {
      if (!DESKTOP) return $('#typesFile').click();
      const r = await act(() => call('loot.readTypes', { pick: true }));
      if (!r) return;
      try { setLootDb(r.text, r.file); } catch (err) { return notify(err.message, 'e'); }
      changed(true); renderEditor();
      toast(`Loaded ${lootDb.list.length} loot items`);
    },
    'loot-page': (v) => { lootUi.page = +v; refreshLoot(); $('#lootTable').scrollIntoView({ block: 'start' }); },
    'loot-reset': (v) => { delete P.loot[v]; refreshLoot(); },
    'loot-mul': () => {
      const x = Number($('#bulkMul').value);
      if (!(x >= 0)) return toast('Type a number, e.g. 2 or 0.5');
      lootBulk(`Amount × ${x}`, (n) => {
        const e = lootGet(n);
        const nominal = Math.round((Number(e.nominal) || 0) * x);
        const min = Math.min(nominal, Math.round((Number(e.min) || 0) * x));
        if (nominal === Number(e.nominal) && min === Number(e.min)) return false;
        if (!lootEntry(n)) return false;
        Object.assign(P.loot[n], { nominal, min });
      });
    },
    'loot-life': () => {
      const x = Math.round(Number($('#bulkLife').value));
      if (!(x >= 0)) return toast('Type the lifetime in seconds');
      lootBulk(`Lifetime ${x} s`, (n) => {
        if (Number(lootGet(n).lifetime) === x || !lootEntry(n)) return false;
        P.loot[n].lifetime = x;
      });
    },
    'loot-off': () => lootBulk('Stopped spawning', (n) => {
      const e = lootGet(n);
      if ((Number(e.nominal) === 0 && Number(e.min) === 0) || !lootEntry(n)) return false;
      Object.assign(P.loot[n], { nominal: 0, min: 0 });
    }),
    'loot-reset-all': () => lootBulk('Reset', (n) => { if (!P.loot[n]) return false; delete P.loot[n]; }),
    // server settings
    'cfg-load': async () => {
      const r = await act(() => call('server.readCfg', { keys: G.SERVER_SETTINGS.map((x) => x[0]) }));
      if (!r) return;
      let n = 0;
      G.SERVER_SETTINGS.forEach(([k, t]) => {
        const v = Object.keys(r.values).find((x) => x.toLowerCase() === k.toLowerCase());
        if (v === undefined) return;
        P.server[k] = t === 'bool' ? (Number(r.values[v]) ? '1' : '0') : r.values[v];
        n++;
      });
      renderEditor(); renderNav(); touch(); changed();
      toast(`Loaded ${n} settings from serverDZ.cfg`);
    },
    'cfg-save': async () => {
      const values = {};
      G.SERVER_SETTINGS.forEach(([k, t]) => { const v = G.cfgValue(t, P.server[k]); if (v != null) values[k] = v; });
      const n = Object.keys(values).length;
      if (!n) return toast('Fill in at least one setting first');
      if (!(await ask(`Write ${n} setting${n > 1 ? 's' : ''} into your server's serverDZ.cfg? A backup is made first.`))) return;
      const res = await runStep('server.writeCfg', { values }, false);
      if (res) toast(res[0]);
    },
    'cfg-clear': async () => { if (await ask('Clear all server settings in this project?')) { P.server = {}; renderEditor(); renderNav(); touch(); changed(); } },
    build: () => build(),
    'next-off': () => { try { localStorage.setItem(NEXT_OFF, '1'); } catch (e) { /* ignore */ } renderNext(); toast('Notes about what to do next are off. Turn them on again on Mod details.'); },
    'next-on': () => { try { localStorage.removeItem(NEXT_OFF); } catch (e) { /* ignore */ } renderEditor(); },
    save: () => saveProject(false),
    // desktop
    'open-recent': (v) => openFromDisk(v),
    forget: async (v) => { await act(() => call('project.forget', { path: v })); renderRecent(); },
    'choose-output': async () => { const r = await act(() => call('build.chooseOutput')); if (r) { paths = r; built = null; renderEditor(); } },
    'open-build': () => act(() => call('shell.open', { path: built.dir })),
    'open-file': (v) => act(() => call('shell.open', { path: v })),
    sign: () => runStep('tools.sign'),
    'export-zip': async () => {
      const r = gen();
      const zip = zipBytes(r);
      const res = await act(() => call('build.exportZip', { name: r.mod + '.zip', b64: toB64(zip) }));
      if (res) notify('Exported ' + res.path);
    },
    'choose-path': async (v) => { const r = await act(() => call('paths.choose', { which: v })); if (r) { paths = r; renderEditor(); } },
    detect: async () => { const r = await act(() => call('paths.detect')); if (r) { paths = r; renderEditor(); toast('Searched your Steam libraries'); } },
    'gc-check': () => { gameChanges = null; const b = $('#gcBox'); if (b) b.innerHTML = gcHtml(); refreshGc(); },
    'gc-add': async () => { await act(() => pullGameChanges(false)); if (ui.sec === 'test') renderEditor(); },
    'gc-discard': async () => {
      const g = gameChanges;
      if (!g || !g.data || !(await ask('Throw away what you built and edited in game since the last import? It stays in the running game until the server restarts, but it won\'t be added to your mod.'))) return;
      await runStep('test.imported', { done: { session: String(g.data.session || ''), seq: Number(g.data.seq) || 0, ids: [], rows: [], remap: null } }, false);
      gameChanges = null;
      if (ui.sec === 'test') renderEditor();
    },
    'install-server': () => runStep('install.server', { test: !!(last && last.test) }),
    'install-game': () => runStep('install.game', { test: !!(last && last.test) }),
    prepare: async () => { if (await ask('Change serverDZ.cfg for local testing (verifySignatures = 0, so unsigned test mods can join)? A backup is made first.')) runStep('test.prepare'); },
    'launch-server': async () => { const md = moddedLaunch(gen()); await runStep('launch.server', md ? md.server : testArgs(last)); pollServer(); },
    'stop-server': async () => { await runStep('server.stop', {}, false); await pollServer(); if (ui.sec === 'test' || ui.sec === 'modded') renderEditor(); },
    'restore-server': async () => {
      if (await ask('Put back the newest backups of serverDZ.cfg, cfgeconomycore.xml and globals.xml?')) runStep('server.restoreBackups');
    },
    quick: () => quickTest(),
    'quick-join': () => quickJoin(),
    'quick-cancel': () => { clearInterval(quick && quick.timer); quick = null; renderQuick(); notify('Didn\'t start DayZ. The server keeps running.'); },
    publish: () => runStep('tools.publisher'),
    associate: async () => {
      const r = await act(() => call('app.associate'));
      if (r) { associated = r.associated; if (fsr && !fsr.failed) fsr.associated = r.associated; renderEditor(); toast('.dzmod files now open in DayZ AIO'); }
    },
    'launch-server-plain': async () => { await runStep('launch.server', { vanilla: true }); pollServer(); },
    'launch-game-plain': () => runStep('launch.game', { vanilla: true }),
    'launch-game': () => { const md = moddedLaunch(gen()); runStep('launch.game', md ? md.game : testArgs(last)); },
    logs: () => readLogs(true),
    convert: async () => {
      const list = await act(() => call('tools.convert'));
      if (!list || !list.length) return;
      for (const f of list) {
        const path = 'data/' + f.name.replace(/[^\w.\-]/g, '_');
        const data = fromB64(f.b64);
        const existing = P.assets.find((a) => a.path === path);
        if (existing) existing.size = data.length; else P.assets.push({ path, size: data.length });
        assets.set(path, data);
      }
      renderEditor(); touch(); changed();
      toast(`Converted ${list.length} image${list.length > 1 ? 's' : ''} to .paa`);
    },
  };
  // actions that don't change the project
  const VIEW_ONLY = new Set(['next-off', 'next-on', 'go', 'sel-item', 'sel-ov', 'sel-rec', 'build', 'save', 'open-recent', 'forget', 'choose-output', 'open-build',
    'open-file', 'sign', 'export-zip', 'choose-path', 'detect', 'install-server', 'install-game', 'prepare', 'launch-server', 'launch-game', 'launch-server-plain', 'launch-game-plain',
    'logs', 'convert', 'del-item', 'clear-obj', 'loot-server', 'loot-pick', 'loot-page', 'loot-mul', 'loot-life', 'loot-off', 'loot-reset-all',
    'cfg-load', 'cfg-save', 'cfg-clear', 'stop-server', 'restore-server', 'quick', 'quick-join', 'quick-cancel', 'publish', 'associate',
    'fs-refresh', 'fs-clean', 'fs-remove', 'fs-keys', 'clear-rm', 'map-tool', 'map-fit', 'map-go', 'map-show', 'map-del', 'map-pic', 'map-pic-del', 'mod-link', 'ws-find', 'show-file',
    'srv-setup', 'srv-start', 'srv-play', 'map-initc', 'veh-map', 'ev-server', 'ev-pick', 'glob-load', 'glob-save', 'glob-clear', 'gc-check', 'gc-add', 'gc-discard']);

  editor.addEventListener('click', (e) => {
    const b = e.target.closest('[data-act]');
    if (!b || b.disabled) return;
    if (b.tagName === 'A') e.preventDefault();
    const name = b.dataset.act;
    A[name](b.dataset.v);
    // the Debug page's buttons look at DayZ and the server, not at the project
    if (!VIEW_ONLY.has(name) && !name.startsWith('dbg-')) { touch(); changed(); }
  });
  // long explanations show two lines and a More link, so pages are quicker to read (opened ones stay open)
  const longHints = new Set();
  let hintRaf = 0;
  function clampHints() {
    hintRaf = 0;
    editor.querySelectorAll('p.hint:not([data-clamp])').forEach((p) => {
      const text = p.textContent;
      if (text.length < 230 || p.closest('.msg, .tm-grid, .next, details') || p.querySelector('button, input, select, textarea')) return;
      p.dataset.clamp = '1';
      const key = text.slice(0, 80);
      const b = document.createElement('button');
      b.type = 'button'; b.className = 'more-btn';
      const show = (open) => { p.classList.toggle('clamp', !open); b.textContent = open ? 'Less' : 'More'; b.setAttribute('aria-expanded', String(open)); };
      p.classList.add('clamp');
      if (p.scrollHeight <= p.clientHeight + 2) { p.classList.remove('clamp'); return; } // fits in two lines anyway
      show(longHints.has(key));
      b.addEventListener('click', () => { const open = p.classList.contains('clamp'); if (open) longHints.add(key); else longHints.delete(key); show(open); });
      p.after(b);
    });
  }
  new MutationObserver(() => { if (!hintRaf) hintRaf = requestAnimationFrame(clampHints); }).observe(editor, { childList: true, subtree: true });
  // folded parts stay open or closed when the page is drawn again ('toggle' doesn't bubble: listen while it goes down)
  editor.addEventListener('toggle', (e) => { const d = e.target; if (d.tagName === 'DETAILS' && d.id) folds[d.id] = d.open; }, true);
  editor.addEventListener('input', (e) => {
    const el = e.target;
    if (el.dataset.loot) {
      lootEdit(el.dataset.loot, el.dataset.f, el.value);
      const tr = el.closest('tr');
      tr.classList.add('changed');
      tr.querySelector('.rb').innerHTML = lootResetBtn(el.dataset.loot);
      renderNav(); touch(); changed();
      return;
    }
    if (el.dataset.ev) {
      const e = evEntry(el.dataset.ev);
      if (!e) return;
      const f = el.dataset.f;
      e[f] = el.type === 'checkbox' ? (el.checked ? 1 : 0) : el.value === '' ? null : Number(el.value);
      const tr = el.closest('tr');
      tr.classList.add('changed');
      tr.querySelector('.rb').innerHTML = evResetBtn(el.dataset.ev);
      renderNav(); touch(); changed();
      return;
    }
    const on = el.dataset.on;
    if (on === 'basefilter') return filterBases(el);
    if (on === 'evq' || on === 'evgroup' || on === 'evchanged') {
      if (on === 'evq') evUi.q = el.value;
      else if (on === 'evgroup') evUi.group = el.value;
      else evUi.changed = el.checked;
      return refreshEvents();
    }
    if (on === 'lootq' || on === 'lootcat' || on === 'lootusage' || on === 'lootchanged') {
      if (on === 'lootq') lootUi.q = el.value;
      else if (on === 'lootcat') lootUi.cat = el.value;
      else if (on === 'lootusage') lootUi.usage = el.value;
      else lootUi.changed = el.checked;
      lootUi.page = 0;
      return refreshLoot();
    }
    if (on === 'livelogs') { liveLogs = el.checked; if (liveLogs) readLogs(false); return; }
    if (on === 'mapopt') { ui[el.dataset.f] = el.value; return; }
    if (on) return;
    // a pasted Workshop link becomes its ID
    if (el.dataset.ws) { const m = /[?&]id=(\d+)/.exec(el.value); if (m) el.value = m[1]; }
    const k = el.dataset.k;
    if (!k) return;
    let v;
    if (el.dataset.t === 'bool') v = el.checked;
    else if (el.dataset.t === 'lines') v = el.value.split('\n');
    else if (el.dataset.t === 'set') {
      const arr = getPath(P, k) || [];
      v = el.checked ? [...new Set([...arr, el.dataset.v])] : arr.filter((x) => x !== el.dataset.v);
    } else v = el.value;
    setPath(P, k, v);
    // a mission typed in for "Another map": its size, when the app knows it
    if (k === 'world.mission' && P.world.map === 'custom') {
      const known = knownMap(v);
      if (known && Number(P.world.size) !== known.size) {
        P.world.size = known.size;
        editor.querySelectorAll('[data-k="world.size"]').forEach((i) => { i.value = known.size; });
        toast(`${known.mission} is ${known.size} × ${known.size} metres: the map size is filled in.`);
      }
    }
    if (ui.sec === 'world' && el.type !== 'checkbox') { syncInputs(k, v, el); if (mapCtl) mapCtl.draw(); }
    if (ui.sec === 'modded' && (k === 'world.mission' || k.startsWith('modded.mods'))) { const w = editor.querySelector('#mapWarn'); if (w) w.innerHTML = mapModWarning(); }
    if (ui.sec === 'admin' && k === 'admin.ids') { const c = editor.querySelector('#adminCount'); if (c) c.innerHTML = adminCountHtml(); }
    if (el.dataset.rr) renderEditor();
    else if (el.dataset.rl) renderList();
    touch();
    changed();
    if (k === 'meta.name' && !doc.path) updateTitle();
  });
  editor.addEventListener('change', (e) => {
    const el = e.target;
    if (el.dataset.on === 'base') {
      const it = P.items[+el.dataset.i];
      if (el.value === '__custom') it.custom = true;
      else {
        const b = C.baseOf(el.value);
        Object.assign(it, { custom: false, base: b.base, section: b.section, addon: b.addon, kind: b.kind });
        const t = it.textures || [];
        it.textures = Array.from({ length: b.tex }, (_, n) => t[n] || '');
        it.spawn.category = C.KIND_CATEGORY[b.kind] || it.spawn.category;
      }
      renderEditor(); touch(); changed();
    } else if (el.dataset.on === 'rename') {
      const a = P.assets[+el.dataset.i];
      const np = el.value.trim().replace(/\\/g, '/').replace(/^\/+/, '');
      if (!np || P.assets.some((x) => x !== a && x.path === np)) { el.value = a.path; return toast('That path is empty or already used'); }
      const data = assets.get(a.path); assets.delete(a.path); a.path = np; assets.set(np, data);
      touch(); changed();
    } else if (el.dataset.on === 'mission') {
      act(() => call('paths.setMission', { mission: el.value })).then((r) => { if (r) paths = r; });
    } else if (el.dataset.on === 'map') {
      const other = el.value.startsWith('m:') ? knownMap(el.value.slice(2)) : null;
      const m = other ? null : C.MAPS.find((x) => x.id === el.value);
      if (!m && !other) return;
      if (other) {
        P.world.map = 'custom'; P.world.mission = other.mission; P.world.size = other.size;
        // on the Modded server page, your own map's mod goes in the list too: the server needs it to load the map
        const made = (madeMaps || []).find((x) => String(x.mission || '').toLowerCase() === other.mission.toLowerCase());
        const row = made && P.modded.mods.find((x) => (x.name || '').toLowerCase() === ('@' + made.name).toLowerCase());
        if (made && ui.sec === 'modded' && !(row && row.on)) { A['mod-addmap'](made.name); touch(); changed(); return; }
      }
      else {
        // "Another map": start from an empty mission folder, so it isn't taken for the map picked before
        if (m.id === 'custom' && (P.world.map !== 'custom' || knownMap(P.world.mission))) P.world.mission = '';
        P.world.map = m.id;
        if (m.id !== 'custom') { P.world.mission = m.mission; P.world.size = m.size; }
      }
      ui.mapSel = null;
      renderEditor(); touch(); changed();
    } else if (el.dataset.on === 'evfile') {
      const f = el.files[0];
      el.value = '';
      if (!f) return;
      f.text().then((t) => {
        try { setEvents(t, f.name); } catch (err) { return toast(err.message); }
        renderEditor(); renderNav();
        toast(`Loaded ${evDb.list.length} events`);
      });
    } else if (el.dataset.on === 'mappic') {
      const f = el.files[0];
      el.value = '';
      if (!f) return;
      const key = picKey();
      DZMap.toImage(f).then((img) => {
        if (!img) return toast('That picture could not be opened');
        mapImages[key] = img;
        DZMap.savePicture(key, f).catch(() => toast('The picture is shown but could not be kept for next time'));
        renderEditor();
        toast('Map picture added');
      });
    }
  });
  function filterBases(input) {
    const q = input.value.trim().toLowerCase();
    const s = input.parentElement.querySelector('select');
    s.querySelectorAll('optgroup').forEach((g) => {
      let any = false;
      g.querySelectorAll('option').forEach((o) => {
        const hit = !q || o.textContent.toLowerCase().includes(q) || g.label.toLowerCase().includes(q);
        o.hidden = !hit;
        any = any || hit;
      });
      g.hidden = !any;
    });
  }
  editor.addEventListener('keydown', (e) => {
    if (e.key === 'Enter' && e.target.dataset.on === 'basefilter') {
      e.preventDefault();
      const s = e.target.parentElement.querySelector('select');
      const o = [...s.querySelectorAll('optgroup:not([hidden]) option:not([hidden])')][0];
      if (!o) return toast('No base item matches');
      s.value = o.value;
      s.dispatchEvent(new Event('change', { bubbles: true }));
      return;
    }
    if (e.key === 'Enter' && e.target.id === 'loAdd') { e.preventDefault(); A['lo-add'](); touch(); changed(); return; }
    if (e.key === 'Enter' && e.target.id === 'mapGo') { e.preventDefault(); mapGo(); return; }
    if (e.key === 'Tab' && e.target.dataset.tab && !e.shiftKey) {
      e.preventDefault();
      const t = e.target, s = t.selectionStart;
      t.setRangeText('\t', s, t.selectionEnd, 'end');
      t.dispatchEvent(new Event('input', { bubbles: true }));
    }
  });
  nav.addEventListener('click', (e) => { const b = e.target.closest('[data-sec]'); if (b) go(b.dataset.sec); });
  $('#tree').addEventListener('click', (e) => { const b = e.target.closest('[data-file]'); if (b) { ui.file = b.dataset.file; renderPreview(); } });
  $('#copyBtn').addEventListener('click', async () => {
    try { await navigator.clipboard.writeText($('#code').textContent); toast('Copied'); } catch (err) { toast('Copy was blocked: select the text and press Ctrl+C'); }
  });

  // assets
  function addFiles(list) {
    const files = [...list];
    let left = files.length;
    if (!left) return;
    files.forEach((f) => {
      const r = new FileReader();
      r.onload = () => {
        const path = 'data/' + f.name.replace(/[^\w.\-]/g, '_');
        const existing = P.assets.find((a) => a.path === path);
        if (existing) existing.size = f.size; else P.assets.push({ path, size: f.size });
        assets.set(path, new Uint8Array(r.result));
        if (--left === 0) { renderEditor(); touch(); changed(); toast(`Added ${files.length} file${files.length > 1 ? 's' : ''}`); }
      };
      r.readAsArrayBuffer(f);
    });
  }
  function bindDrop() {
    const d = $('#drop');
    if (!d) return;
    $('#assetInput').addEventListener('change', (e) => addFiles(e.target.files));
    d.addEventListener('dragover', (e) => { e.preventDefault(); d.classList.add('on'); });
    d.addEventListener('dragleave', () => d.classList.remove('on'));
    d.addEventListener('drop', (e) => { e.preventDefault(); d.classList.remove('on'); addFiles(e.dataTransfer.files); });
  }

  // ------------------------------------------------------------ build / save / open
  function download(name, data, type) {
    const blob = new Blob([data], { type: type || 'application/octet-stream' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url; a.download = name;
    document.body.appendChild(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 5000);
  }
  function buildFiles(r) {
    const pbo = K.buildPbo(r.pboFiles, { prefix: r.mod });
    const out = [...r.files, { path: `@${r.mod}/addons/${r.mod}.pbo`, data: pbo }, { path: `${r.mod}.dzmod`, data: projectJson() }];
    if (r.test) out.push({ path: `@${r.test.name}/addons/${r.test.name}.pbo`, data: K.buildPbo(r.test.pboFiles, { prefix: r.test.name }) });
    return out;
  }
  function zipBytes(r) {
    return K.buildZip(buildFiles(r).map((f) => ({ path: `${r.mod}/${f.path}`, data: f.data })));
  }
  let building = false;
  async function build() {
    // what was built and edited in game goes into the mod first
    if (DESKTOP && !building) await pullGameChanges(true);
    const r = gen();
    if (r.errors.length) { go('build'); toast('Fix the red items first'); return false; }
    if (!DESKTOP) {
      download(`${r.mod}.zip`, zipBytes(r), 'application/zip');
      toast(`Built ${r.mod}.zip. Unzip it and read README.txt`);
      built = { zip: true, mod: r.mod, edits };
      renderNext();
      return true;
    }
    if (building) return false;
    building = true;
    try {
      const files = buildFiles(r).map((f) => (typeof f.data === 'string' ? { path: f.path, text: f.data } : { path: f.path, b64: toB64(f.data) }));
      const res = await act(() => call('build.write', { mod: r.mod, files }));
      if (!res) return false;
      built = { dir: res.dir, mod: r.mod, at: res.built, edits };
      notify(`Built @${r.mod} (${res.files} files) in ${res.dir}`);
      toast('Mod built');
      if (quick) return true;
      if (ui.sec !== 'test' && ui.sec !== 'modded') go('build'); else renderEditor();
      return true;
    } finally { building = false; }
  }

  // ------------------------------------------------------------ changes made in game (Test menu: Build and Edit item tabs)
  // The test server saves them to profiles\<mod>_Test\changes.json; they're added to the project here.
  let gameChanges = null;   // { running, waiting, data, count } or null when not read yet
  let gcReading = false;
  const TB = window.DZTestBuild;
  function gcAlready(d) {
    const last = (P.testMenu && P.testMenu.imported) || {};
    return !!last.session && last.session === d.session && Number(d.seq) <= Number(last.seq);
  }
  function gcCounts(d) {
    const objs = d.objects || [];
    return {
      added: objs.filter((o) => !(o.src >= 0)).length, moved: objs.filter((o) => o.src >= 0).length,
      deleted: (d.deleted || []).length, removed: (d.removed || []).length, edits: (d.edits || []).length,
    };
  }
  async function readGameChanges() {
    if (!DESKTOP || !(paths && paths.server.ok) || !P.testMenu.enabled) { gameChanges = null; return null; }
    try {
      const r = await call('test.changes', { mod: mod() });
      let data = null;
      try { data = r && r.text ? JSON.parse(r.text) : null; } catch (e) { data = null; }
      if (data && String(data.mod || '').toLowerCase() !== mod().toLowerCase()) data = null;
      const c = data && !gcAlready(data) ? gcCounts(data) : null;
      const count = c ? c.added + c.moved + c.deleted + c.removed + c.edits : 0;
      gameChanges = { running: !!(r && r.running), waiting: !!(r && r.waiting), data, counts: c, count };
    } catch (e) {
      gameChanges = { running: false, waiting: false, data: null, counts: null, count: 0, error: e.message };
    }
    return gameChanges;
  }
  // adds the in-game changes to the project; auto: quietly, before a build
  async function pullGameChanges(auto) {
    const g = await readGameChanges();
    if (!g || !g.data) return false;
    if (g.waiting) {
      if (!auto) notify('Your test server is still taking in the last changes. Try again in a few seconds.', 'w');
      return false;
    }
    if (!g.count) {
      // nothing new: a stopped server's old save file can go
      if (!g.running) { try { await call('test.imported', { mod: mod() }); } catch (e) { /* not important */ } }
      return false;
    }
    const res = TB.mergeChanges(P, g.data, { mod: mod(), newOverride, last: P.testMenu.imported });
    if (!res.ok) { notify(res.why, 'w'); return false; }
    P.testMenu.imported = { session: String(g.data.session || ''), seq: Number(g.data.seq) || 0 };
    touch();
    changed(true);
    try {
      const out = await call('test.imported', { mod: mod(), done: res.done });
      if (!auto) notifyResult(out);
    } catch (e) { notify(e.message, 'e'); }
    notify(`Added what you changed in game to ${mod()}: ${res.lines.join('; ')}.`);
    toast(`Added ${res.count} change${res.count === 1 ? '' : 's'} from the game`);
    gameChanges = null;
    if (mapCtl) mapCtl.draw();
    return true;
  }
  function gcHtml() {
    const g = gameChanges;
    if (!paths || !paths.server.ok) return '<p class="hint">Set your DayZ Server folder above first.</p>';
    if (!g) return '<p class="hint">Checking your test server…</p>';
    if (g.error) return `<div class="msg w">${esc(g.error)}</div>`;
    const check = '<button class="small" data-act="gc-check">Check again</button>';
    if (!g.count) {
      return `<p class="hint">Nothing new yet. What you build, move, delete or edit in game (F8 → <b>Build</b> and <b>Edit item</b>) is saved on your server and shows here.</p><div class="row">${check}</div>`;
    }
    const c = g.counts;
    const part = (n, one, many) => (n ? `<li><b>${n}</b> ${n === 1 ? one : many}</li>` : '');
    return `<p>Saved on your server${g.data.saved ? ` at ${esc(g.data.saved)}` : ''}${g.data.world ? ` (${esc(g.data.world)})` : ''}:</p>
      <ul class="gc">${part(c.added, 'new object (building, rock or tree)', 'new objects (buildings, rocks, trees)')}${part(c.moved, 'of your mod\'s objects moved, turned or resized', 'of your mod\'s objects moved, turned or resized')}${part(c.deleted, 'of your mod\'s objects deleted', 'of your mod\'s objects deleted')}${part(c.removed, 'map object removal or cleared area', 'map object removals and cleared areas')}${part(c.edits, 'item setting (looks, weight, size…)', 'item settings (looks, weight, size…)')}</ul>
      ${g.waiting ? '<div class="msg w">The server is still taking in the last changes; wait a few seconds.</div>' : ''}
      <div class="row"><button class="primary" data-act="gc-add" ${g.waiting ? 'disabled' : ''}>Add to my mod</button><button data-act="gc-discard">Discard</button>${check}</div>`;
  }
  function refreshGc() {
    if (gcReading) return;
    gcReading = true;
    readGameChanges().finally(() => {
      gcReading = false;
      const box = $('#gcBox');
      if (box) box.innerHTML = gcHtml();
    });
  }
  function gameChangesCard() {
    if (!P.testMenu.enabled) return '';
    // shows what was read last, and reads the server's file again
    setTimeout(refreshGc, 0);
    return `<div class="card"><h3>Changes made in game</h3>
      <div id="gcBox">${gcHtml()}</div>
      <p class="hint">New objects go to the Map editor, removed map objects to its removals, item looks and settings to your items or to Change vanilla. Quick test and Build add them for you. The ground's own shape (height, rivers, roads) is part of the map, so it can't be changed by a mod.</p>
    </div>`;
  }

  // ------------------------------------------------------------ the check-up (desktop)
  // At the start and when the app comes back into view: finds DayZ's programs in Steam, picks a server mission,
  // repairs the missions of maps made by older versions, and lists what's left (with a button that fixes each).
  let health = null;         // { fixed, problems, checkedAt }
  let healthAt = 0, healthTimer = 0, crashedAt = 0;
  async function checkHealth(deep) {
    if (!DESKTOP) return;
    let h;
    try { h = await rawCall('health.check', { fix: true, deep: !!deep }); } catch (e) { return; }
    if (!h) return;
    health = h;
    healthAt = Date.now();
    if (h.fixed && h.fixed.length) {
      h.fixed.forEach((t) => notify('Fixed by itself: ' + t));
      toast(h.fixed.length === 1 ? 'Fixed by itself: ' + h.fixed[0] : `Fixed ${h.fixed.length} things by itself (see the check-up at the top)`);
      try { paths = await rawCall('paths.get'); } catch (e) { /* keep the old ones */ }
      if (['test', 'build', 'realmap', 'debug', 'modded', 'server'].includes(ui.sec)) renderEditor();
    }
    renderHealth();
  }
  function renderHealthSoon() { if (!DESKTOP) return; clearTimeout(healthTimer); healthTimer = setTimeout(() => checkHealth(false), 900); }
  function renderHealth() {
    const b = $('#healthBtn'), pnl = $('#healthPanel');
    if (!b || !pnl || !health) return;
    const list = health.problems || [];
    b.hidden = false;
    b.className = 'health ' + (list.length ? 'warn' : 'ok');
    b.textContent = list.length ? `⚠ ${list.length} to fix` : '✓ Ready';
    b.dataset.tip = list.length ? 'Things that would stop a build, a test or a map from working. Click to fix them.' : 'The app checked DayZ, DayZ Server, DayZ Tools and your server: everything it needs is in place.';
    pnl.innerHTML = `<div class="hp-head"><h3>${list.length ? 'What needs you' : 'Everything is ready'}</h3><button class="small ghost x" data-hp="close" aria-label="Close">✕</button></div>
      ${list.length ? list.map((p) => `<div class="hp"><p>${esc(p.text)}</p><div class="row">
          ${p.url ? `<button class="small primary" data-hp="url" data-v="${esc(p.url)}">${esc(p.label)}</button>` : ''}
          ${p.page ? `<button class="small primary" data-hp="page" data-v="${esc(p.page)}">${esc(p.label)}</button>` : ''}
          ${p.fix ? `<button class="small primary" data-hp="fix" data-v="${esc(p.fix)}">${esc(p.label)}</button>` : ''}
          ${p.pick ? `<button class="small" data-hp="pick" data-v="${esc(p.pick)}">It's installed: show me where</button>` : ''}</div></div>`).join('')
        : '<p class="hint">DayZ, DayZ Server and DayZ Tools were found, a server mission is picked and your maps\' missions are repaired.</p>'}
      <p class="hint hp-foot">Checked at ${esc(health.checkedAt || '')}. The app checks again by itself when you come back to it, and fixes what it can.</p>
      <div class="row"><button class="small" data-hp="again">Check again</button></div>`;
  }
  function healthPanel(open) {
    const pnl = $('#healthPanel'), b = $('#healthBtn');
    if (!pnl || !b) return;
    pnl.hidden = open === undefined ? !pnl.hidden : !open;
    b.setAttribute('aria-expanded', String(!pnl.hidden));
  }
  if (DESKTOP) {
    document.addEventListener('click', async (e) => {
      if (e.target.closest('#healthBtn')) { healthPanel(); return; }
      const hb = e.target.closest('[data-hp]');
      if (!hb) { if (!e.target.closest('#healthPanel')) healthPanel(false); return; }
      const v = hb.dataset.v;
      switch (hb.dataset.hp) {
        case 'close': healthPanel(false); break;
        case 'again': toast('Checking…'); await checkHealth(true); break;
        case 'url': await act(() => call('shell.url', { url: v })); toast('Steam opens it. The app notices when it\'s done.'); break;
        case 'page': healthPanel(false); go(v); break;
        case 'pick': { const p = await act(() => call('paths.choose', { which: v })); if (p) { paths = p; await checkHealth(false); renderEditor(); } break; }
        case 'fix': await checkHealth(true); break;
        default: break;
      }
    });
    document.addEventListener('keydown', (e) => { if (e.key === 'Escape') healthPanel(false); });
    // back from Steam (installing DayZ Server, DayZ Tools…) or DayZ Tools: looked at again
    window.addEventListener('focus', () => { if (Date.now() - healthAt > 20000) checkHealth(false); });
  }

  // ------------------------------------------------------------ quick test, server status, live logs (desktop)
  let quick = null;          // { step } while running, { left, timer } while counting down to starting DayZ
  let serverRunning = false;
  let liveLogs = false;
  let associated = true;
  const QUICK_WAIT = 600;    // at most this many seconds for the server to load; DayZ starts as soon as it has
  /**
   * Waits for DayZ Server to finish loading (its log says the loot system loaded): 'loaded', 'crashed' (it closed or
   * crashed while loading), 'stopped' or 'timeout'. onStage hears where it has got to.
   */
  async function waitServerLoaded(seconds, onStage, alive) {
    const t0 = Date.now(), crash0 = crashedAt;
    while (Date.now() - t0 < seconds * 1000) {
      if (alive && !alive()) return 'stopped';
      if (crashedAt !== crash0) return 'crashed';
      let st = null;
      try { st = await rawCall('server.status'); } catch (e) { st = null; }
      if (st) {
        if (st.loaded) return 'loaded';
        if (!st.running && Date.now() - t0 > 15000) return crashedAt !== crash0 ? 'crashed' : 'stopped';
        if (onStage) onStage(st.stage || 'Starting…', Math.round((Date.now() - t0) / 1000));
      }
      await sleep(3000);
    }
    return 'timeout';
  }
  async function quickTest() {
    if (quick) return;
    const r0 = gen();
    const client = !!r0.client;
    const test = !!r0.test;
    const md = moddedLaunch(r0);
    quick = { step: 'Building…' };
    renderQuick();
    try {
      if (!(await build())) throw new Error('The build didn\'t finish, so the quick test stopped.');
      const steps = [['Installing on your server…', 'install.server', { test }], ...(client || test ? [['Copying to your DayZ folder…', 'install.game', { test }]] : []),
        ...(md ? [['Setting up the modded server…', 'server.installMods', md.setup]] : []),
        ['Setting the server up for local testing…', 'test.prepare']];
      if ((await call('server.status')).running) steps.push(['Stopping the old server…', 'server.stop']);
      const start = ['Starting the server…', 'launch.server', md ? md.server : { client, test }];
      steps.push(start);
      for (const [label, cmd, args] of steps) {
        quick.step = label;
        renderQuick();
        notifyResult(await call(cmd, Object.assign({ mod: mod() }, args || {})));
      }
      // DayZ starts as soon as the server has loaded (not after a guess). If the server crashes while loading and the
      // app could fix the mission by itself, it starts the server once more
      for (let tries = 0; ; tries++) {
        serverRunning = true;
        const me = quick = { left: 0, stage: 'Starting…' };
        renderQuick();
        const how = await waitServerLoaded(QUICK_WAIT, (stage, secs) => { if (quick === me) { me.stage = stage; me.left = secs; renderQuick(); } }, () => quick === me);
        if (quick !== me) return; // started DayZ already, or cancelled
        if (how === 'loaded' || how === 'timeout') { if (how === 'timeout') notify('The server is taking a long time to load; starting DayZ anyway.', 'w'); quickJoin(); return; }
        if (how === 'crashed' && tries === 0 && dbgCrash && dbgCrash.repaired && dbgCrash.repaired.length) {
          notify('Fixed it by itself: ' + dbgCrash.repaired[0] + ' Starting the server again…', 'ok');
          quick = { step: 'Starting the server again…' };
          renderQuick();
          const [, cmd, args] = start;
          notifyResult(await call(cmd, Object.assign({ mod: mod() }, args)));
          continue;
        }
        quick = null;
        renderQuick();
        if (how === 'stopped') notify('DayZ Server closed before it finished loading, so DayZ wasn\'t started. The Debug page shows why.', 'e');
        if (how === 'crashed') go('debug');
        return;
      }
    } catch (err) {
      notify(err.message, 'e');
      quick = null;
      renderQuick();
    }
  }
  async function quickJoin() {
    if (!quick) return;
    clearInterval(quick.timer);
    quick = null;
    renderQuick();
    const md = moddedLaunch(gen());
    await runStep('launch.game', md ? md.game : testArgs(last), false);
    if (ui.sec === 'test') renderEditor();
  }
  async function pollServer() {
    if (!DESKTOP || !paths || !paths.server.ok) return;
    try {
      const s = await call('server.status');
      if (s.running === serverRunning) return;
      serverRunning = s.running;
      const el = $('#srvStatus');
      if (el) { el.textContent = serverRunning ? '● Server running' : '○ Server stopped'; el.classList.toggle('on', serverRunning); }
    } catch (e) { /* ignore */ }
  }
  async function readLogs(full) {
    const r = await act(() => call('logs.read', { mod: mod() }));
    if (!r) return;
    logs = r;
    if (full || !$('#logBox')) return renderEditor();
    const box = $('#logBox');
    const open = [...box.querySelectorAll('details')].map((d) => d.open);
    box.innerHTML = logsHtml();
    box.querySelectorAll('details').forEach((d, n) => { d.open = !!open[n]; });
    box.querySelectorAll('pre.log').forEach((p) => { p.scrollTop = p.scrollHeight; });
  }
  setInterval(() => {
    if (!DESKTOP || ui.sec !== 'test') return;
    pollServer();
    if (liveLogs) readLogs(false);
  }, 5000);
  async function saveProject(saveAs) {
    if (!DESKTOP) {
      download(`${G.modId(P)}.dzmod`, projectJson(), 'application/json');
      setDoc(undefined, false);
      toast('Project saved');
      return true;
    }
    const res = await act(() => call('project.save', { path: saveAs ? null : doc.path, text: projectJson(), name: G.modId(P) }));
    if (!res) return false;
    setDoc(res.path, false);
    changed(true);
    toast('Saved ' + res.name);
    return true;
  }
  async function confirmDiscard() {
    if (!doc.dirty) return true;
    return ask('You have unsaved changes. Continue without saving them?');
  }
  async function openFromDisk(path) {
    if (!(await confirmDiscard())) return;
    const res = await act(() => call('project.open', { path: path || null }));
    if (!res) return;
    try { openProject(res.text, res.path); } catch (err) { notify('That file is not a DayZ AIO project.', 'e'); }
  }

  $('#buildBtn').addEventListener('click', build);
  $('#filesBtn').addEventListener('click', () => setFiles(!ui.files));
  $('#filesClose').addEventListener('click', () => setFiles(false));
  document.querySelectorAll('[data-ico]').forEach((el) => el.insertAdjacentHTML('afterbegin', ico(el.dataset.ico)));
  // the menu and the files stick under the top bar, whatever its height (it grows while a job runs)
  const topBar = $('.top');
  const setTop = () => document.documentElement.style.setProperty('--top', topBar.offsetHeight + 'px');
  if (window.ResizeObserver) new ResizeObserver(setTop).observe(topBar);
  setTop();
  $('#undoBtn').addEventListener('click', undo);
  $('#redoBtn').addEventListener('click', redo);
  $('#typesFile').addEventListener('change', (e) => {
    const f = e.target.files[0];
    if (!f) return;
    f.text().then((t) => {
      try { setLootDb(t, f.name); } catch (err) { return toast(err.message); }
      changed(true); renderEditor();
      toast(`Loaded ${lootDb.list.length} loot items`);
    });
    e.target.value = '';
  });
  $('#saveBtn').addEventListener('click', () => saveProject(false));
  $('#openBtn').addEventListener('click', () => (DESKTOP ? openFromDisk() : $('#openFile').click()));
  $('#openFile').addEventListener('change', (e) => {
    const f = e.target.files[0];
    if (!f) return;
    f.text().then((t) => { try { openProject(t); } catch (err) { toast('That file is not a DayZ AIO project'); } });
    e.target.value = '';
  });
  const tpl = $('#template');
  tpl.innerHTML += Object.keys(C.TEMPLATES).map((n) => `<option>${esc(n)}</option>`).join('');
  tpl.addEventListener('change', async () => {
    const n = tpl.value;
    tpl.value = '';
    if (!n) return;
    if (!(await confirmDiscard())) return;
    P = migrate(C.TEMPLATES[n]()); // templates set only what they need; fill in the rest
    assets.clear();
    built = null;
    Object.assign(ui, { item: 0, ov: 0, rec: 0, sec: 'mod', mapSel: null });
    setDoc(null, false);
    resetHistory();
    renderAll();
    toast('New mod from "' + n + '"');
  });
  document.addEventListener('keydown', (e) => {
    if (!(e.ctrlKey || e.metaKey)) return;
    const k = e.key.toLowerCase();
    if (k === 'z' && !textField(e.target)) { e.preventDefault(); if (e.shiftKey) redo(); else undo(); }
    else if (k === 'y' && !textField(e.target)) { e.preventDefault(); redo(); }
    else if (k === 's') { e.preventDefault(); saveProject(e.shiftKey); }
    else if (k === 'o') { e.preventDefault(); $('#openBtn').click(); }
    else if (k === 'b') { e.preventDefault(); build(); }
    else if (k === 'n') { e.preventDefault(); tpl.focus(); }
  });

  let toastTimer = 0;
  function toast(t) {
    const el = $('#toast');
    el.textContent = t; el.classList.add('show');
    clearTimeout(toastTimer); toastTimer = setTimeout(() => el.classList.remove('show'), 3200);
  }

  async function start() {
    loadCachedTypes();
    loadCachedEvents();
    resetHistory();
    if (DESKTOP) {
      document.documentElement.classList.add('desktop');
      $('#openBtn .bl').textContent = 'Open…';
      $('#saveBtn .bl').textContent = 'Save';
      $('#openBtn').title = 'Open a project you saved before (Ctrl+O)';
      $('#saveBtn').title = 'Save this project (Ctrl+S; Ctrl+Shift+S: save as)';
      $('#buildBtn .bl').textContent = 'Build mod';
      $('#buildBtn').title = 'Check the mod and build it (Ctrl+B)';
      const s = await act(() => call('app.startup'));
      checkHealth(true);
      if (s) {
        appVersion = s.version || '';
        paths = s.paths;
        associated = s.associated !== false;
        steamId = s.steamId || null;
        if (s.openError) notify(s.openError, 'e');
        // signing keys found in DayZ Mod Maker's old folder: say what happened (two different keys for a mod: loudly)
        (s.keyNotes || []).forEach((n) => { notify(n.text, n.kind); if (n.kind === 'w') toast('Signing keys: see the messages on the Build & export page'); });
        // a double-clicked .dzmod file; don't silently replace unsaved work from last time
        if (s.open && (!doc.dirty || (await ask(`Your last project has unsaved changes. Open ${s.open.name} anyway? Choose No to keep working on the last project.`)))) {
          try { openProject(s.open.text, s.open.path); return; } catch (err) { notify('Could not open ' + s.open.name, 'e'); }
        }
      }
    }
    renderAll();
    updateTitle();
  }
  start();
})();
