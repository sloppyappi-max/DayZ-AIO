// Mod settings page: the settings files of the server's mods, with a form for JSON files (switches, numbers, lists)
// and a text editor for everything else. The desktop app finds, checks, backs up and saves the files (modsettings.*).
(function () {
  'use strict';
  let ctx = null, root = null;
  let list = null;          // modsettings.list result
  let listErr = '';
  let fileFilter = '';
  let cur = null;           // the open file: { root, rel, name, kind, orig, text, data, mode, backups, dirty, problem, path, why, note }
  let search = '';
  let busy = false;
  let paths = [];           // data-p index → path in cur.data
  const opened = new Set(); // sections the user opened (by path key)

  const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const $ = (s) => (root ? root.querySelector(s) : null);
  const kb = (n) => (n < 1024 ? n + ' B' : n < 1048576 ? (n / 1024).toFixed(1) + ' KB' : (n / 1048576).toFixed(1) + ' MB');

  // ------------------------------------------------------------ JSON helpers
  /** "m_MaxPlayerCount" → "Max player count"; "enableAI" → "Enable AI"; "loot_tier" → "Loot tier". */
  function label(key) {
    if (typeof key === 'number') return '#' + (key + 1);
    let k = String(key).replace(/^m_/, '').replace(/_/g, ' ');
    k = k.replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/([A-Z]+)([A-Z][a-z])/g, '$1 $2').trim();
    if (!k) return String(key);
    const words = k.split(/\s+/).map((w, i) => (/^[A-Z0-9]{2,}$/.test(w) ? w : i === 0 ? w[0].toUpperCase() + w.slice(1).toLowerCase() : w.toLowerCase()));
    return words.join(' ');
  }
  /** A 0/1 number that is really a switch (Enabled, UseX, IsX…). */
  const SWITCHY = /^(m_)?(enable|disable|is|use|show|allow|can|has|should|force|do|keep|auto|spawn|hide|require|block|prevent|toggle)[A-Z_]|enabled$|active$/i;
  const isSwitch = (key, v) => typeof v === 'boolean' || (typeof v === 'number' && (v === 0 || v === 1) && typeof key === 'string' && SWITCHY.test(key));
  /** Numbers too long for JavaScript to keep exactly (64-bit IDs): those files are only edited as text. */
  const LONG_NUMBER = /[:[,]\s*-?\d{16,}(?![\d"])/;
  function parse(text) {
    const t = text.replace(/^﻿/, '');
    if (LONG_NUMBER.test(t)) return { why: 'This file has numbers too long for the form to keep exactly, so it opens as text.' };
    try { return { data: JSON.parse(t) }; } catch (e) { return { why: 'This file isn\'t valid JSON, so it opens as text: ' + e.message }; }
  }
  function serialize(data, orig) {
    const m = /\n([ \t]+)["{[]/.exec(orig || '');
    const indent = m ? m[1] : '    ';
    let out = JSON.stringify(data, null, indent);
    if (/\r\n/.test(orig || '')) out = out.replace(/\n/g, '\r\n');
    if (/\n$/.test(orig || '')) out += /\r\n$/.test(orig) ? '\r\n' : '\n';
    return out;
  }
  function get(path) { let v = cur.data; for (const k of path) v = v[k]; return v; }
  function set(path, v) { if (!path.length) { cur.data = v; return; } const p = get(path.slice(0, -1)); p[path[path.length - 1]] = v; }
  const pkey = (path) => path.join('\u0001');
  function pid(path) { paths.push(path); return paths.length - 1; }
  /** A short name for a list item: its name, class name or id. */
  function itemName(v, i) {
    if (v && typeof v === 'object' && !Array.isArray(v)) {
      for (const k of ['DisplayName', 'displayName', 'Name', 'name', 'm_Name', 'ClassName', 'className', 'Classname', 'm_ClassName', 'Type', 'type', 'ID', 'Id', 'id', 'Title', 'title'])
        if (typeof v[k] === 'string' || typeof v[k] === 'number') return `${i + 1}. ${v[k]}`;
    }
    return '#' + (i + 1);
  }
  function leaves(v) { if (v === null || typeof v !== 'object') return 1; let n = 0; for (const k in v) n += leaves(v[k]); return n; }

  // ------------------------------------------------------------ form
  function leafHtml(path, key, v) {
    const id = pid(path), name = label(key), raw = typeof key === 'string' ? `<code>${esc(key)}</code>` : '';
    if (isSwitch(key, v)) {
      return `<label class="ms-f ms-sw"><input type="checkbox" data-p="${id}" data-t="${typeof v === 'boolean' ? 'bool' : 'bit'}" ${v === true || v === 1 ? 'checked' : ''}><span>${esc(name)}</span>${raw}</label>`;
    }
    if (typeof v === 'number') return `<label class="ms-f"><span>${esc(name)}</span>${raw}<input data-p="${id}" data-t="num" inputmode="decimal" value="${esc(String(v))}" spellcheck="false"></label>`;
    if (v === null) return `<label class="ms-f"><span>${esc(name)}</span>${raw}<input data-p="${id}" data-t="null" placeholder="(empty)" spellcheck="false"></label>`;
    const s = String(v);
    if (s.length > 70 || s.includes('\n')) return `<label class="ms-f wide"><span>${esc(name)}</span>${raw}<textarea data-p="${id}" data-t="str" rows="${Math.min(8, 2 + Math.floor(s.length / 90))}" spellcheck="false">${esc(s)}</textarea></label>`;
    return `<label class="ms-f"><span>${esc(name)}</span>${raw}<input data-p="${id}" data-t="str" value="${esc(s)}" spellcheck="false"></label>`;
  }
  function sectionHtml(path, key, v, depth, title) {
    const id = pid(path), open = opened.has(pkey(path)) || (depth === 1 && leaves(cur.data) <= 200);
    const n = Array.isArray(v) ? v.length : Object.keys(v).length;
    const count = Array.isArray(v) ? `${n} ${n === 1 ? 'item' : 'items'}` : `${n} ${n === 1 ? 'setting' : 'settings'}`;
    const inList = typeof key === 'number';
    const tools = inList ? `<span class="ms-tools"><button type="button" class="small ghost" data-ms="up" data-p="${id}" aria-label="Move up" ${key ? '' : 'disabled'}>↑</button><button type="button" class="small ghost" data-ms="down" data-p="${id}" aria-label="Move down">↓</button><button type="button" class="small ghost" data-ms="dup" data-p="${id}" title="Add a copy below">Copy</button><button type="button" class="small danger" data-ms="del" data-p="${id}" aria-label="Remove">✕</button></span>` : '';
    return `<details class="ms-sec" data-p="${id}" ${open ? 'open' : ''}><summary><b>${esc(title || label(key))}</b>${typeof key === 'string' ? ` <code>${esc(key)}</code>` : ''} <small class="hint">${count}</small>${tools}</summary>
      <div class="ms-body">${open ? bodyHtml(path, v, depth) : ''}</div></details>`;
  }
  function bodyHtml(path, v, depth) {
    if (Array.isArray(v)) {
      const id = pid(path);
      const items = v.map((x, i) => {
        if (x !== null && typeof x === 'object') return sectionHtml(path.concat(i), i, x, depth + 1, itemName(x, i));
        return `<div class="ms-li">${leafHtml(path.concat(i), i, x)}<button type="button" class="small danger" data-ms="del" data-p="${pid(path.concat(i))}" aria-label="Remove item ${i + 1}">✕</button></div>`;
      }).join('');
      return `${items || '<p class="hint">Empty list.</p>'}<div class="row"><button type="button" class="small" data-ms="add" data-p="${id}">+ Add${v.length ? ' (a copy of the last)' : ''}</button></div>`;
    }
    const keys = Object.keys(v);
    const flat = keys.filter((k) => v[k] === null || typeof v[k] !== 'object'), deep = keys.filter((k) => v[k] !== null && typeof v[k] === 'object');
    return (flat.length ? `<div class="ms-grid">${flat.map((k) => leafHtml(path.concat(k), k, v[k])).join('')}</div>` : '') +
      deep.map((k) => sectionHtml(path.concat(k), k, v[k], depth + 1)).join('') ||
      '<p class="hint">Nothing in here.</p>';
  }
  /** With a search: every setting whose name, path or value has the words, as one flat list. */
  function foundHtml() {
    const q = search.toLowerCase(), out = [];
    (function walk(v, path, trail) {
      if (out.length >= 300) return;
      if (v !== null && typeof v === 'object') {
        for (const k of Object.keys(v)) {
          const x = v[k], name = Array.isArray(v) ? itemName(x, +k) : label(k);
          walk(x, path.concat(Array.isArray(v) ? +k : k), trail.concat(name));
        }
        return;
      }
      const key = path[path.length - 1];
      const hay = (trail.join(' ') + ' ' + path.join(' ') + ' ' + String(v)).toLowerCase();
      if (hay.includes(q)) out.push(`<div class="ms-hit"><small class="hint">${esc(trail.slice(0, -1).join(' › ') || 'Top')}</small>${leafHtml(path, key, v)}</div>`);
    })(cur.data, [], []);
    return out.length ? out.join('') + (out.length >= 300 ? '<p class="hint">Showing the first 300. Type more to narrow it down.</p>' : '') : '<p class="hint">No setting has those words.</p>';
  }

  // ------------------------------------------------------------ settings.json of a mod made with DayZ AIO
  /** profiles/<mod>/settings.json from a mod with in-game settings: { About, Settings: [{ Key, Name, Value, Default, Allowed }] }. */
  function isOurs(d) {
    return !!d && typeof d === 'object' && !Array.isArray(d) && typeof d.About === 'string' && Array.isArray(d.Settings) && d.Settings.length > 0 &&
      d.Settings.every((e) => e && typeof e === 'object' && typeof e.Key === 'string' && typeof e.Value === 'string' && typeof e.Default === 'string');
  }
  /** What a setting takes, from the words the mod wrote in Allowed. */
  function kindOf(e) {
    const a = String(e.Allowed || '');
    if (a === 'on or off') return { t: 'bool' };
    let m = /^a number from (-?[\d.]+(?:e[+-]?\d+)?) to (-?[\d.]+(?:e[+-]?\d+)?)$/i.exec(a);
    if (m) return { t: 'num', min: +m[1], max: +m[2] };
    m = /^one of: (.+)$/.exec(a);
    if (m) return { t: 'choice', options: m[1].split(/,\s*/).filter(Boolean) };
    if (/with \| between/.test(a)) return { t: 'list' };
    return { t: 'text' };
  }
  const parts = (v) => String(v).split('|').map((x) => x.trim()).filter(Boolean);
  function showVal(k, v) {
    if (k.t === 'bool') return v === '1' ? 'on' : v === '0' ? 'off' : v;
    if (k.t === 'list') return parts(v).join(' · ') || '(nothing)';
    return v === '' ? '(empty)' : v;
  }
  // the problem with a value the game would turn down or change ('' when it's fine)
  function oursProblem(k, v) {
    if (k.t === 'num') {
      const t = v.trim().replace(',', '.');
      if (t === '' || !Number.isFinite(Number(t))) return 'Type a number';
      if (+t < k.min || +t > k.max) return `From ${k.min} to ${k.max}: the game makes it ${+t < k.min ? k.min : k.max}`;
    }
    if (k.t === 'choice' && !k.options.includes(v)) return 'Pick one of: ' + k.options.join(', ');
    return '';
  }
  function oursRow(e, i, name) {
    const k = kindOf(e), v = e.Value, changed = v !== e.Default, bad = oursProblem(k, v);
    let input;
    if (k.t === 'bool') input = `<label class="ms-sw"><input type="checkbox" data-s="${i}" ${v === '1' ? 'checked' : ''}><span>${v === '1' ? 'On' : 'Off'}</span></label>`;
    else if (k.t === 'choice') input = `<select data-s="${i}">${(k.options.includes(v) ? k.options : [v].concat(k.options)).map((o) => `<option ${o === v ? 'selected' : ''}>${esc(o)}</option>`).join('')}</select>`;
    else if (k.t === 'list') input = `<textarea data-s="${i}" rows="${Math.min(6, Math.max(2, parts(v).length + 1))}" spellcheck="false" placeholder="One per line">${esc(parts(v).join('\n'))}</textarea>`;
    else if (k.t === 'num') input = `<input data-s="${i}" inputmode="decimal" value="${esc(v)}" class="${bad ? 'bad' : ''}" spellcheck="false"><small class="hint">${k.min} to ${k.max}</small>`;
    else input = v.length > 70 ? `<textarea data-s="${i}" rows="3" spellcheck="false">${esc(v)}</textarea>` : `<input data-s="${i}" value="${esc(v)}" spellcheck="false">`;
    return `<div class="ms-set${changed ? ' changed' : ''}" data-row="${i}">
      <div class="ms-set-n"><b>${esc(name)}</b><code>${esc(e.Key)}</code></div>
      <div class="ms-set-v">${input}<small class="ms-bad" ${bad ? '' : 'hidden'}>${esc(bad)}</small></div>
      <div class="ms-set-d"><small class="hint" title="The value in DayZ AIO">Mod: ${esc(showVal(k, e.Default))}</small>
        <button type="button" class="small ghost" data-ms="sreset" data-v="${i}" ${changed ? '' : 'hidden'}>Reset</button></div></div>`;
  }
  function oursHtml() {
    const d = cur.data, q = search.trim().toLowerCase(), groups = new Map();
    d.Settings.forEach((e, i) => {
      const full = String(e.Name || e.Key), cut = full.indexOf(': ');
      const g = cut > 0 ? full.slice(0, cut) : 'Settings', name = cut > 0 ? full.slice(cut + 2) : full;
      if (q && !(full + ' ' + e.Key + ' ' + e.Value).toLowerCase().includes(q)) return;
      if (!groups.has(g)) groups.set(g, []);
      groups.get(g).push(oursRow(e, i, name));
    });
    const changed = d.Settings.filter((e) => e.Value !== e.Default).length;
    return `<div class="msg">This mod was made with DayZ AIO. Admins can change these in game too; the server reads this file when it starts and writes it when they do.</div>
      <div class="row ms-ours-top"><small class="hint" id="msChanged">${changed ? `${changed} changed from the mod's own value${changed > 1 ? 's' : ''}` : 'All as the mod made them'}</small><span style="flex:1"></span>
        <button type="button" class="small ghost" data-ms="sresetall" ${changed ? '' : 'disabled'}>Reset all</button></div>
      ${[...groups].map(([g, rows]) => `<section class="ms-ours"><h4>${esc(g)} <span class="n">${rows.length}</span></h4>${rows.join('')}</section>`).join('') || '<p class="hint">No setting has those words.</p>'}`;
  }
  /** A setting changed in the form: store it, then show if it differs from the mod's value. */
  function oursInput(el) {
    const i = +el.dataset.s, e = cur.data.Settings[i];
    if (!e) return;
    const k = kindOf(e);
    if (k.t === 'bool') { e.Value = el.checked ? '1' : '0'; const sp = el.nextElementSibling; if (sp) sp.textContent = el.checked ? 'On' : 'Off'; }
    else if (k.t === 'list') e.Value = el.value.split(/\r?\n/).map((x) => x.trim()).filter(Boolean).join(' | ');
    else e.Value = k.t === 'num' ? el.value.trim().replace(',', '.') : el.value;
    const row = el.closest('.ms-set'), bad = oursProblem(k, e.Value);
    if (row) {
      row.classList.toggle('changed', e.Value !== e.Default);
      const r = row.querySelector('[data-ms="sreset"]'); if (r) r.hidden = e.Value === e.Default;
      const b = row.querySelector('.ms-bad'); if (b) { b.hidden = !bad; b.textContent = bad; }
      el.classList.toggle('bad', !!bad && k.t === 'num');
    }
    const n = cur.data.Settings.filter((x) => x.Value !== x.Default).length;
    const c = $('#msChanged'); if (c) c.textContent = n ? `${n} changed from the mod's own value${n > 1 ? 's' : ''}` : 'All as the mod made them';
    const ra = $('[data-ms="sresetall"]'); if (ra) ra.disabled = !n;
    cur.dirty = true;
    paintState();
  }

  // ------------------------------------------------------------ page
  function html(c) {
    ctx = c;
    const own = ctx.own ? ctx.own() : null;
    const ownCard = own ? `<div class="card wide"><h3>Your mod <span class="n">@${esc(own.name)}</span></h3>
      <p class="hint">Your own mod's settings are on these pages. Change them there and build again (or use <b>Quick test</b>).</p>
      <div class="ms-own">${own.pages.map(([id, name, n]) => `<button class="small" data-ms="go" data-v="${esc(id)}">${esc(name)}${n ? ` <span class="n">${esc(n)}</span>` : ''}</button>`).join('')}</div></div>` : '';
    if (!ctx.DESKTOP) {
      return `<div id="msRoot">${ownCard}<div class="card wide"><h3>Your server's mods</h3><p class="hint">Changing the settings of the mods on your server needs the Windows app (DayZAIO.exe): it finds each mod's settings files in your server folder and shows them as switches, numbers and lists.</p></div></div>`;
    }
    return `<div id="msRoot">${ownCard}
      <div class="ms-top">
        <div class="card ms-files" id="msFiles"></div>
        <div class="card ms-edit" id="msEdit"></div>
      </div></div>`;
  }

  function filesHtml() {
    if (listErr) return `<h3>Settings files</h3><div class="msg w">${esc(listErr)}</div><div class="row"><button class="small" data-ms="reload">Look again</button></div>`;
    if (!list) return '<h3>Settings files</h3><p class="hint">Looking in your server folder…</p>';
    const q = fileFilter.toLowerCase();
    const groups = list.groups.map((g) => ({ g, files: g.files.filter((f) => !q || (g.label + ' ' + (g.mod || '') + ' ' + f.rel).toLowerCase().includes(q)) })).filter((x) => x.files.length);
    const total = list.groups.reduce((n, g) => n + g.files.length, 0);
    return `<h3>Settings files <span class="n">${total}</span></h3>
      <input id="msFilter" class="ms-filter" type="search" placeholder="Find a mod or file" value="${esc(fileFilter)}" aria-label="Find a mod or file">
      <div class="ms-groups">${groups.map(({ g, files }) => `<details class="ms-g" ${q || list.groups.length <= 6 || (cur && cur.group === g.id) ? 'open' : ''}><summary><b>${esc(g.label)}</b>${g.mod ? ` <small class="hint">${esc(g.mod)}</small>` : ''} <span class="n">${files.length}</span></summary>
        ${files.map((f) => `<button class="ms-file" data-ms="open" data-g="${esc(g.id)}" data-root="${esc(g.root)}" data-rel="${esc(f.rel)}" ${cur && cur.root === g.root && cur.rel === f.rel ? 'aria-current="true"' : ''}>
          <span>${esc(g.folder && f.rel.startsWith(g.folder + '/') ? f.rel.slice(g.folder.length + 1) : f.rel)}</span><small>${kb(f.size)} · ${esc(new Date(f.changed).toLocaleDateString())}</small></button>`).join('')}</details>`).join('') ||
        `<p class="hint">${total ? 'Nothing matches.' : 'No settings files yet. Most mods write theirs the first time the server starts with them: set the mods up on <b>Modded server</b>, start the server once, stop it, then look again.'}</p>`}</div>
      <p class="hint" style="margin-top:10px">In <code>${esc(list.profiles)}</code>${list.missionDir ? ` and the mission <code>${esc(list.mission)}</code>` : ''}.</p>
      <div class="row"><button class="small" data-ms="reload">Look again</button><button class="small ghost" data-ms="folder" data-v="${esc(list.profiles)}">Open the profile folder</button></div>`;
  }

  function editHtml() {
    if (!cur) {
      return `<h3>Change a mod's settings</h3>
        <p class="hint">Pick a file on the left. Settings files in JSON open as a form: switches for on and off, boxes for numbers and words, and lists you can add to. Everything else opens as text.</p>
        <ul class="hint"><li>Stop the server before you save: mods write their settings when it starts and stops.</li><li>Every save keeps the old version, so <b>Undo my last save</b> puts it back.</li><li>Files are checked before they're saved, so a broken file never reaches the server.</li></ul>`;
    }
    paths = [];
    const running = list && list.serverRunning;
    const canForm = cur.kind === 'json' && cur.data !== undefined;
    const head = `<div class="ms-head"><div><h3>${esc(cur.name)}${cur.dirty ? ' <span class="status">● not saved</span>' : ''}</h3><small class="hint">${esc(cur.path)}</small></div>
      <div class="row">${cur.kind === 'json' ? `<button class="small" data-ms="mode" data-v="form" aria-pressed="${cur.mode === 'form'}" ${canForm ? '' : 'disabled'}>Form</button><button class="small" data-ms="mode" data-v="text" aria-pressed="${cur.mode === 'text'}">Text</button>` : ''}</div></div>
      ${running ? `<div class="msg w">Your DayZ Server is running. Stop it before saving: mods write their settings when it stops. <button class="small" data-ms="stop">Stop server</button></div>` : ''}
      ${cur.why ? `<div class="msg w">${esc(cur.why)}</div>` : ''}
      ${cur.note ? `<p class="hint">${esc(cur.note)}</p>` : ''}
      ${cur.root === 'mission' && cur.rel === 'cfggameplay.json' ? '<p class="hint">DayZ only reads cfggameplay.json when your serverDZ.cfg has <code>enableCfgGameplayFile = 1;</code></p>' : ''}`;
    const body = cur.mode === 'form' && canForm
      ? `<input id="msSearch" class="ms-filter" type="search" placeholder="Find a setting (name or value)" value="${esc(search)}" aria-label="Find a setting">
         <div class="ms-form">${isOurs(cur.data) ? oursHtml() : search.trim() ? foundHtml() : cur.data !== null && typeof cur.data === 'object' ? bodyHtml([], cur.data, 0) : leafHtml([], 'value', cur.data)}</div>`
      : `<textarea id="msText" class="ms-text" spellcheck="false" aria-label="${esc(cur.name)}">${esc(cur.text)}</textarea>
         <div id="msProblem">${cur.problem ? `<div class="msg e">${esc(cur.problem)}</div>` : ''}</div>`;
    const foot = `<div class="row ms-foot"><button class="primary" data-ms="save" ${cur.dirty && !busy ? '' : 'disabled'}>Save</button>
      <button class="small ghost" data-ms="revert" ${cur.dirty ? '' : 'disabled'}>Forget my changes</button>
      <button class="small ghost" data-ms="undo" ${cur.backups && !busy ? '' : 'disabled'} title="${cur.backups ? cur.backups + ' older versions kept' : 'One is kept each time you save here'}">Undo my last save</button>
      <span style="flex:1"></span><button class="small ghost" data-ms="folder" data-v="${esc(cur.path.replace(/[\\/][^\\/]*$/, ''))}">Open its folder</button></div>`;
    return head + body + foot;
  }

  function paintFiles() { const el = $('#msFiles'); if (el) el.innerHTML = filesHtml(); }
  function paintEdit() {
    const el = $('#msEdit');
    if (!el) return;
    const keep = document.activeElement && document.activeElement.id === 'msSearch' ? document.activeElement.selectionStart : null;
    el.innerHTML = editHtml();
    if (keep != null) { const s = $('#msSearch'); if (s) { s.focus(); s.setSelectionRange(keep, keep); } }
  }
  /** After a value changes: only the title and the buttons (typing keeps its place). */
  function paintState() {
    const el = $('#msEdit');
    if (!el || !cur) return;
    const h = el.querySelector('.ms-head h3');
    if (h) h.innerHTML = `${esc(cur.name)}${cur.dirty ? ' <span class="status">● not saved</span>' : ''}`;
    const sv = el.querySelector('[data-ms="save"]'); if (sv) sv.disabled = !cur.dirty || busy;
    const rv = el.querySelector('[data-ms="revert"]'); if (rv) rv.disabled = !cur.dirty;
    const un = el.querySelector('[data-ms="undo"]'); if (un) un.disabled = !cur.backups || busy;
  }

  async function load() {
    if (!ctx.DESKTOP) return;
    try { list = await ctx.call('modsettings.list', { mods: ctx.mods ? ctx.mods() : [] }); listErr = ''; } catch (e) { list = null; listErr = e.message; }
    paintFiles();
    paintEdit();
  }

  async function openFile(rootId, rel, group) {
    if (cur && cur.dirty && !(await ctx.ask(`Your changes to ${cur.name} aren't saved. Open the other file anyway (they're lost)?`))) return;
    try {
      const r = await ctx.call('modsettings.read', { root: rootId, rel });
      const p = r.kind === 'json' ? parse(r.text) : {};
      cur = { root: rootId, rel, group, name: rel.split('/').pop(), kind: r.kind, orig: r.text, text: r.text, data: p.data, why: p.why || '', note: r.note || '', mode: p.data !== undefined ? 'form' : 'text', backups: r.backups, dirty: false, problem: '', path: r.path };
      search = ''; opened.clear();
      paintFiles(); paintEdit();
    } catch (e) { ctx.notify(e.message, 'e'); }
  }

  function currentText() { return cur.mode === 'form' && cur.data !== undefined ? serialize(cur.data, cur.orig) : cur.text; }
  function problemOf(text) {
    if (cur.kind !== 'json') return '';
    try { JSON.parse(text.replace(/^﻿/, '')); return ''; } catch (e) { return 'Not valid JSON yet: ' + e.message; }
  }

  const ACT = {
    go: (v) => ctx.go && ctx.go(v),
    reload: () => load(),
    folder: (v) => ctx.call('shell.open', { path: v }).catch((e) => ctx.notify(e.message, 'e')),
    open: (v, b) => openFile(b.dataset.root, b.dataset.rel, b.dataset.g),
    stop: async () => { try { (await ctx.call('server.stop')).forEach((t) => ctx.toast(t)); } catch (e) { ctx.notify(e.message, 'e'); } load(); },
    mode: (v) => {
      if (v === cur.mode) return;
      if (v === 'form') {
        const p = parse(cur.text);
        if (p.data === undefined) { ctx.notify(p.why, 'w'); return; }
        cur.data = p.data; cur.why = '';
      } else cur.text = currentText();
      cur.mode = v; paintEdit();
    },
    revert: () => { const p = cur.kind === 'json' ? parse(cur.orig) : {}; cur.text = cur.orig; cur.data = p.data; cur.dirty = false; cur.problem = ''; paintEdit(); },
    save: async () => {
      if (cur.mode === 'form' && isOurs(cur.data)) {
        const wrong = cur.data.Settings.find((e) => kindOf(e).t === 'num' && /number/.test(oursProblem(kindOf(e), e.Value)));
        if (wrong) { ctx.notify(`${String(wrong.Name || wrong.Key).replace(/^[^:]*: /, '')}: type a number first.`, 'e'); return; }
      }
      const text = currentText(), bad = problemOf(text);
      if (bad) { cur.problem = bad; paintEdit(); ctx.notify(bad, 'e'); return; }
      if (busy) return;
      busy = true; paintState();
      try {
        const r = await ctx.call('modsettings.save', { root: cur.root, rel: cur.rel, text });
        r.log.forEach((t) => ctx.notify(t));
        cur.orig = text; cur.text = text; cur.dirty = false; cur.backups = r.backups;
      } catch (e) { ctx.notify(e.message, 'e'); }
      busy = false; paintEdit();
    },
    undo: async () => {
      if (busy || !(await ctx.ask(`Put back ${cur.name} as it was before your last save here?${cur.dirty ? ' Your unsaved changes are lost.' : ''}`))) return;
      busy = true; paintState();
      try {
        const r = await ctx.call('modsettings.undo', { root: cur.root, rel: cur.rel });
        r.log.forEach((t) => ctx.notify(t));
        const p = cur.kind === 'json' ? parse(r.text) : {};
        Object.assign(cur, { orig: r.text, text: r.text, data: p.data, dirty: false, problem: '', backups: r.backups, why: p.why || '' });
        if (p.data === undefined) cur.mode = 'text';
      } catch (e) { ctx.notify(e.message, 'e'); }
      busy = false; paintEdit();
    },
    add: (v) => {
      const path = paths[+v], arr = get(path);
      const last = arr[arr.length - 1];
      arr.push(last === undefined ? '' : JSON.parse(JSON.stringify(last)));
      opened.add(pkey(path)); opened.add(pkey(path.concat(arr.length - 1)));
      cur.dirty = true; paintEdit();
    },
    del: (v) => {
      const path = paths[+v], i = path[path.length - 1], parent = get(path.slice(0, -1));
      if (Array.isArray(parent)) parent.splice(i, 1); else delete parent[i];
      cur.dirty = true; paintEdit();
    },
    dup: (v) => {
      const path = paths[+v], i = path[path.length - 1], parent = get(path.slice(0, -1));
      parent.splice(i + 1, 0, JSON.parse(JSON.stringify(parent[i])));
      opened.add(pkey(path.slice(0, -1).concat(i + 1)));
      cur.dirty = true; paintEdit();
    },
    sreset: (v) => { const e = cur.data.Settings[+v]; if (!e) return; e.Value = e.Default; cur.dirty = true; paintEdit(); },
    sresetall: async () => {
      if (!(await ctx.ask('Put every setting back to the value the mod was made with?'))) return;
      cur.data.Settings.forEach((e) => { e.Value = e.Default; });
      cur.dirty = true; paintEdit();
    },
    up: (v) => move(paths[+v], -1),
    down: (v) => move(paths[+v], 1),
  };
  function move(path, d) {
    const i = path[path.length - 1], parent = get(path.slice(0, -1)), j = i + d;
    if (j < 0 || j >= parent.length) return;
    [parent[i], parent[j]] = [parent[j], parent[i]];
    cur.dirty = true; paintEdit();
  }

  function bind() {
    root.addEventListener('click', (e) => {
      const b = e.target.closest('[data-ms]');
      if (!b || b.disabled) return;
      if (b.closest('summary')) e.preventDefault(); // list item buttons shouldn't open or close the section
      const f = ACT[b.dataset.ms];
      if (f) f(b.dataset.v != null ? b.dataset.v : b.dataset.p, b);
    });
    // a section's settings are drawn when it is first opened (big files stay quick)
    root.addEventListener('toggle', (e) => {
      const d = e.target;
      if (!(d instanceof HTMLDetailsElement) || !d.classList.contains('ms-sec') || !cur) return;
      const path = paths[+d.dataset.p];
      if (!path) return;
      if (d.open) {
        opened.add(pkey(path));
        const body = d.querySelector(':scope > .ms-body');
        if (body && !body.childElementCount) body.innerHTML = bodyHtml(path, get(path), path.length);
      } else opened.delete(pkey(path));
    }, true);
    root.addEventListener('input', (e) => {
      const el = e.target;
      if (el.id === 'msFilter') { fileFilter = el.value; const pos = el.selectionStart; paintFiles(); const f = $('#msFilter'); if (f) { f.focus(); f.setSelectionRange(pos, pos); } return; }
      if (el.id === 'msSearch') { search = el.value; paintEdit(); return; }
      if (el.id === 'msText') {
        cur.text = el.value; cur.dirty = cur.text !== cur.orig;
        clearTimeout(bind.t);
        bind.t = setTimeout(() => { cur.problem = problemOf(cur.text); const p = $('#msProblem'); if (p) p.innerHTML = cur.problem ? `<div class="msg e">${esc(cur.problem)}</div>` : ''; }, 400);
        paintState();
        return;
      }
      if (el.dataset.s != null && cur && isOurs(cur.data)) { oursInput(el); return; }
      if (el.dataset.p == null || !cur) return;
      const path = paths[+el.dataset.p];
      const t = el.dataset.t;
      if (t === 'bool') set(path, el.checked);
      else if (t === 'bit') set(path, el.checked ? 1 : 0);
      else if (t === 'num') {
        const n = Number(el.value.trim().replace(',', '.'));
        const ok = el.value.trim() !== '' && Number.isFinite(n);
        el.classList.toggle('bad', !ok);
        if (!ok) return;
        set(path, n);
      } else if (t === 'null') { if (el.value !== '') { set(path, el.value); el.dataset.t = 'str'; } }
      else set(path, el.value);
      cur.dirty = true;
      paintState();
    });
  }

  function mount(el, c) {
    root = el; ctx = c || ctx;
    if (!root) return;
    bind();
    paintFiles(); paintEdit();
    load();
  }

  /** What isn't saved on this page, for the warning when the app closes ('' when nothing). */
  const unsaved = () => (cur && cur.dirty ? `your changes to ${cur.name} on the Mod settings page` : '');

  window.DZModSettings = { html, mount, label, isSwitch, serialize, parse, isOurs, kindOf, unsaved };
})();
