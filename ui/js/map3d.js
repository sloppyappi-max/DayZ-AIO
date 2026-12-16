// The 3D map editor: a map from the Real-world map maker in 3D, to change it the way Bohemia's Buldozer does, but
// easier. Select, move, turn and size objects with handles; place DayZ models from a searchable list; paint trees;
// shape the ground; undo anything. Saving puts the changes into the map's own files (the desktop app, MapEdits.cs).
(function () {
  'use strict';
  const D2R = Math.PI / 180;
  const NEW = -0x7fffffff;          // origin of an object placed since the last save
  const F_CHANGED = 1, F_DELETED = 2;
  const CELL = 128;                 // metres per cell: drawing and finding objects go by cells
  const STORE = 'dzmm.map3d.v1';
  const FOV = 60 * D2R;
  const TOOLS = [
    ['select', 'Select', 'Q', 'Click an object to select it, then drag it to move it over the ground. Drag anywhere else to select a box of them.'],
    ['move', 'Move', 'W', 'Drag the arrows to move along one direction (green is up), the square to move over the ground.'],
    ['rotate', 'Turn', 'E', 'Drag round the ring to turn the selection. Ctrl turns in free steps when snapping is on.'],
    ['scale', 'Size', 'R', 'Drag the handle left or right to make the selection smaller or bigger. Buildings keep their real size.'],
    ['place', 'Place', 'P', 'Pick a model in the list on the left, then click the ground to place it. [ and ] turn it, Esc stops.'],
    ['trees', 'Trees', 'B', 'Paint trees, bushes or rocks with the left button; hold Alt (or turn on Erase) to take them away.'],
    ['ground', 'Ground', 'T', 'Shape the ground: raise, lower, smooth, flatten or put back the map maker\'s ground. Objects stay on it.'],
  ];
  const TERRAIN_MODES = [['raise', 'Raise'], ['lower', 'Lower'], ['smooth', 'Smooth'], ['flatten', 'Flatten'], ['restore', 'Put back']];
  const TREE_SETS = [['mixed', 'Mixed forest'], ['conifer', 'Conifers'], ['leaftree', 'Leaf trees'], ['bush', 'Bushes'], ['rock', 'Rocks']];
  const NATURE = new Set(['conifer', 'leaftree', 'bush', 'reeds']);

  const S = Object.assign({
    dist: 1500, snap: true, grid: 1, angle: 15, gridLines: 0, fog: true, light: 'day', shadows: true, showChanged: true, speed: 1, hide: 0, lock: 0,
    brushR: 20, brushK: 0.5, tmode: 'raise', tset: 'mixed', spacing: 8, erase: false, randomTurn: true, slope: false, tab: 'place', cat: -1,
  }, load());
  function load() { try { return JSON.parse(localStorage.getItem(STORE) || '{}'); } catch (e) { return {}; } }
  function store() { try { localStorage.setItem(STORE, JSON.stringify(S)); } catch (e) { /* full */ } }

  let ctx = null, root = null, R = null, W = null, gl3 = null;
  let cv = null, ov = null, o2 = null;
  let tool = 'select', running = false, raf = 0, dirty = true, saving = false;
  let openSeq = 0; // counts closes: a map still loading when the editor was closed (or opened again) is dropped
  let cam = { x: 0, y: 0, z: 0, yaw: 0, pitch: -0.5 };
  let view = null;                 // { vp, f, r, u, w, h, tan } of the last frame
  const keys = new Set();
  let ptr = null;                  // what the pointer is doing (look, pan, orbit, marquee, drag, gizmo, paint, sculpt)
  let mouse = { x: -1, y: -1, in: false };
  let hover = -1, sel = new Set(), ghost = null, placeModel = -1, placeTurn = 0;
  let history = [], hpos = 0, savedPos = 0;
  let clip = null, fps = 0, frames = 0, fpsT = 0, lastT = 0, walk = false;
  let looseDirty = true, bakeTimer = 0, hoverT = 0, hit = null, stats = null, minimap = null, groundImg = null;

  const $ = (s) => root && root.querySelector(s);
  const esc = (s) => String(s == null ? '' : s).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
  const fmt = (v, d = 1) => (Number.isFinite(v) ? (Math.abs(v) < 0.5 * 10 ** -d ? 0 : v).toFixed(d) : '');
  const say = (t) => (ctx && ctx.toast ? ctx.toast(t) : console.log(t));

  // ------------------------------------------------------------ maths
  /** An upright object's matrix: aside, up, dir, position (DayZ's own order). Heading in degrees, 0 = north. */
  function upright(x, y, z, heading, s) {
    const h = heading * D2R, c = Math.cos(h) * s, n = Math.sin(h) * s;
    return [c, 0, -n, 0, s, 0, n, 0, c, x, y, z];
  }
  /** A matrix from heading (degrees, clockwise from north), pitch (nose up), roll, scale and position. */
  function fromEuler(hd, pd, rd, s, x, y, z) {
    const h = hd * D2R, p = pd * D2R, r = rd * D2R;
    const ch = Math.cos(h), sh = Math.sin(h), cp = Math.cos(p), sp = Math.sin(p), cr = Math.cos(r), sr = Math.sin(r);
    const rx = (v) => [v[0], v[1] * cp + v[2] * sp, -v[1] * sp + v[2] * cp];
    const ry = (v) => [v[0] * ch + v[2] * sh, v[1], -v[0] * sh + v[2] * ch];
    const a = ry(rx([cr, sr, 0])), u = ry(rx([-sr, cr, 0])), d = ry(rx([0, 0, 1]));
    return [a[0] * s, a[1] * s, a[2] * s, u[0] * s, u[1] * s, u[2] * s, d[0] * s, d[1] * s, d[2] * s, x, y, z];
  }
  /** Heading, pitch, roll (degrees) and scale of a matrix. */
  function eulerOf(m) {
    const s = Math.hypot(m[6], m[7], m[8]) || 1;
    const h = Math.atan2(m[6], m[8]), p = Math.asin(clamp(m[7] / s, -1, 1));
    const ch = Math.cos(h), sh = Math.sin(h);
    const ax = (m[0] * ch - m[2] * sh) / s, ux = (m[3] * ch - m[5] * sh) / s;
    const r = Math.atan2(-ux, ax);
    let hd = h / D2R; if (hd < 0) hd += 360;
    return { h: hd, p: p / D2R, r: r / D2R, s };
  }
  /** Turns a matrix's axes by a heading change (degrees) round the vertical. */
  function turnAxes(m, deg) {
    const a = deg * D2R, c = Math.cos(a), s = Math.sin(a);
    for (let k = 0; k < 9; k += 3) { const x = m[k], z = m[k + 2]; m[k] = x * c + z * s; m[k + 2] = -x * s + z * c; }
  }
  /** Height of the ground at a place (as the map maker and the game work it out). */
  function hAt(x, z, H) {
    H = H || W.H;
    const n = W.grid, fx = clamp(x / W.cell, 0, n - 1.000001), fz = clamp(z / W.cell, 0, n - 1.000001);
    const i = fx | 0, j = fz | 0, ax = fx - i, az = fz - j, i1 = Math.min(n - 1, i + 1), j1 = Math.min(n - 1, j + 1);
    return H[j * n + i] * (1 - ax) * (1 - az) + H[j * n + i1] * ax * (1 - az) + H[j1 * n + i] * (1 - ax) * az + H[j1 * n + i1] * ax * az;
  }
  function normalAt(x, z) {
    const d = W.cell;
    const gx = (hAt(x + d, z) - hAt(x - d, z)) / (2 * d), gz = (hAt(x, z + d) - hAt(x, z - d)) / (2 * d);
    const l = Math.hypot(gx, 1, gz);
    return [-gx / l, 1 / l, -gz / l];
  }
  function b64(ta) {
    const b = new Uint8Array(ta.buffer, ta.byteOffset, ta.byteLength);
    let s = '';
    for (let i = 0; i < b.length; i += 0x8000) s += String.fromCharCode.apply(null, b.subarray(i, i + 0x8000));
    return btoa(s);
  }

  // ------------------------------------------------------------ the world
  /** Reads world.bin (see MapEditor.WriteWorld). */
  function parseWorld(buf, models) {
    const dv = new DataView(buf);
    if (String.fromCharCode(dv.getUint8(0), dv.getUint8(1), dv.getUint8(2), dv.getUint8(3)) !== 'DZE1') throw new Error('The map\'s 3D file is damaged. Close the editor and open it again.');
    const grid = dv.getInt32(8, true), cell = dv.getFloat32(12, true), size = dv.getInt32(16, true), flags = dv.getInt32(20, true);
    const n = dv.getInt32(24, true), nr = dv.getInt32(28, true);
    let off = 32;
    const H = new Float32Array(buf.slice(off, off + grid * grid * 4)); off += grid * grid * 4;
    let G = H.slice();
    if (flags & 1) { G = new Float32Array(buf.slice(off, off + grid * grid * 4)); off += grid * grid * 4; }
    const cap = n + 4096;
    const w = {
      grid, cell, size, H, G, n, cap, models,
      mdl: new Int32Array(cap), org: new Int32Array(cap), flg: new Uint8Array(cap), mat: new Float32Array(cap * 12),
      bake: new Int32Array(cap).fill(-2), slot: new Int32Array(cap).fill(-1), loose: new Set(),
    };
    w.mdl.set(new Int32Array(buf, off, n)); off += n * 4;
    w.org.set(new Int32Array(buf, off, n)); off += n * 4;
    const fl = new Int32Array(buf, off, n); off += n * 4;
    for (let i = 0; i < n; i++) w.flg[i] = fl[i] & 1 ? F_CHANGED : 0;
    w.mat.set(new Float32Array(buf, off, n * 12)); off += n * 48;
    w.removed = new Int32Array(buf.slice(off, off + nr * 4));
    w.gN = Math.max(1, Math.ceil(size / CELL));
    for (let i = 0; i < n; i++) if (w.mdl[i] < 0 || w.mdl[i] >= models.length) w.mdl[i] = 0;
    return w;
  }
  function grow() {
    const cap = W.cap * 2;
    const g = (A, old, k = 1, fill) => { const a = new A(cap * k); if (fill != null) a.fill(fill); a.set(old); return a; };
    W.mdl = g(Int32Array, W.mdl); W.org = g(Int32Array, W.org); W.flg = g(Uint8Array, W.flg); W.mat = g(Float32Array, W.mat, 12);
    W.bake = g(Int32Array, W.bake, 1, -2); W.slot = g(Int32Array, W.slot, 1, -1);
    W.cap = cap;
  }
  const live = (i) => !(W.flg[i] & F_DELETED);
  const model = (i) => W.models[W.mdl[i]];
  function cellOf(i) {
    const c = clamp(Math.floor(W.mat[i * 12 + 9] / CELL), 0, W.gN - 1), r = clamp(Math.floor(W.mat[i * 12 + 11] / CELL), 0, W.gN - 1);
    return r * W.gN + c;
  }
  function stateOf(i) {
    if (!live(i)) return 1;
    if (sel.has(i)) return 2;
    if (hover === i) return 3;
    if ((W.flg[i] & F_CHANGED) || W.org[i] < 0) return 5;
    return 0;
  }
  function writeInst(arr, o, i, st) {
    const m = W.mat, k = i * 12;
    arr[o] = m[k]; arr[o + 1] = m[k + 1]; arr[o + 2] = m[k + 2]; arr[o + 3] = m[k + 9];
    arr[o + 4] = m[k + 3]; arr[o + 5] = m[k + 4]; arr[o + 6] = m[k + 5]; arr[o + 7] = m[k + 10];
    arr[o + 8] = m[k + 6]; arr[o + 9] = m[k + 7]; arr[o + 10] = m[k + 8]; arr[o + 11] = m[k + 11];
    arr[o + 12] = W.mdl[i]; arr[o + 13] = st; arr[o + 14] = i;
  }
  /** Sorts every object into cells: the drawing lists (by shape, then cell) and the lists to find them by. */
  function bake() {
    clearTimeout(bakeTimer); bakeTimer = 0;
    const G = gl3, cells = W.gN * W.gN, n = W.n, SH = G.SHAPES, ST = G.STRIDE;
    const key = new Int32Array(n), cnt = new Int32Array(SH * cells + 1), pc = new Int32Array(cells + 1);
    let alive = 0;
    for (let i = 0; i < n; i++) {
      if (!live(i)) { key[i] = -1; W.bake[i] = -2; W.slot[i] = -1; continue; }
      const k = cellOf(i);
      W.bake[i] = k;
      key[i] = model(i).shape * cells + k;
      cnt[key[i] + 1]++; pc[k + 1]++; alive++;
    }
    for (let k = 1; k < cnt.length; k++) cnt[k] += cnt[k - 1];
    for (let k = 1; k < pc.length; k++) pc[k] += pc[k - 1];
    const fill = cnt.slice(), pf = pc.slice(), data = new Float32Array(alive * ST), items = new Int32Array(alive);
    for (let i = 0; i < n; i++) {
      if (key[i] < 0) continue;
      const s = fill[key[i]]++;
      W.slot[i] = s;
      writeInst(data, s * ST, i, stateOf(i));
      items[pf[W.bake[i]]++] = i;
    }
    W.cellStart = pc; W.cellItems = items;
    W.loose.clear();
    const starts = [];
    for (let s = 0; s < SH; s++) starts.push(cnt.subarray(s * cells, s * cells + cells + 1));
    R.setStatic(data, starts, W.gN);
    looseDirty = true; dirty = true;
  }
  function scheduleBake() {
    if (W.loose.size < 4000) return;
    clearTimeout(bakeTimer);
    bakeTimer = setTimeout(() => { if (!ptr && W) bake(); }, 700);
  }
  /** After an object changed (place, model, state): its drawing follows. */
  function refresh(i) {
    const s = W.slot[i];
    if (s >= 0) {
      if (live(i) && cellOf(i) !== W.bake[i]) { writeInst(R.static.data, s * gl3.STRIDE, i, 1); R.touchStatic(s); W.slot[i] = -1; W.loose.add(i); looseDirty = true; }
      else { writeInst(R.static.data, s * gl3.STRIDE, i, stateOf(i)); R.touchStatic(s); }
    } else { W.loose.add(i); looseDirty = true; }
    dirty = true;
  }
  function rebuildLoose() {
    looseDirty = false;
    const G = gl3, ST = G.STRIDE, by = Array.from({ length: G.SHAPES }, () => []);
    for (const i of W.loose) if (live(i)) by[model(i).shape].push(i);
    const g = ghost ? ghost.items : [];
    let total = g.length;
    by.forEach((l) => { total += l.length; });
    const data = new Float32Array(total * ST), counts = new Array(G.SHAPES).fill(0);
    let o = 0;
    for (let s = 0; s < G.SHAPES; s++) {
      for (const i of by[s]) { writeInst(data, o * ST, i, stateOf(i)); o++; counts[s]++; }
      for (let k = 0; k < g.length; k++) {
        const gi = g[k];
        if (W.models[gi.m].shape !== s) continue;
        data.set([gi.t[0], gi.t[1], gi.t[2], gi.t[9], gi.t[3], gi.t[4], gi.t[5], gi.t[10], gi.t[6], gi.t[7], gi.t[8], gi.t[11], gi.m, 4, W.n + k], o * ST);
        o++; counts[s]++;
      }
    }
    R.setLoose(data, counts);
    scheduleBake();
  }
  /** Calls fn(i) for every live object whose place is within r of (x, z) (cells round it, and the loose ones). */
  function near(x, z, r, fn) {
    const c0 = clamp(Math.floor((x - r) / CELL), 0, W.gN - 1), c1 = clamp(Math.floor((x + r) / CELL), 0, W.gN - 1);
    const r0 = clamp(Math.floor((z - r) / CELL), 0, W.gN - 1), r1 = clamp(Math.floor((z + r) / CELL), 0, W.gN - 1);
    const rr = r * r, m = W.mat;
    for (let row = r0; row <= r1; row++) for (let col = c0; col <= c1; col++) {
      const k = row * W.gN + col;
      for (let p = W.cellStart[k]; p < W.cellStart[k + 1]; p++) {
        const i = W.cellItems[p];
        if (W.slot[i] < 0 || !live(i)) continue;
        const dx = m[i * 12 + 9] - x, dz = m[i * 12 + 11] - z;
        if (dx * dx + dz * dz <= rr) fn(i);
      }
    }
    for (const i of W.loose) {
      if (!live(i)) continue;
      const dx = m[i * 12 + 9] - x, dz = m[i * 12 + 11] - z;
      if (dx * dx + dz * dz <= rr) fn(i);
    }
  }

  // ------------------------------------------------------------ changes and undo
  const snapshot = (i) => ({ m: W.mdl[i], f: W.flg[i], t: W.mat.slice(i * 12, i * 12 + 12) });
  function restore(i, s) { W.mdl[i] = s.m; W.flg[i] = s.f; W.mat.set(s.t, i * 12); if (!live(i)) { sel.delete(i); if (hover === i) hover = -1; } refresh(i); }
  /** A change being made: begin() keeps how the objects were, end() keeps how they are and adds it to the undo list. */
  function begin(label) { return { label, before: new Map(), after: new Map(), ground: [] }; }
  function touch(c, i) { if (!c.before.has(i)) c.before.set(i, i < W.n ? snapshot(i) : { m: 0, f: F_DELETED, t: new Float32Array(12) }); }
  function end(c) {
    for (const i of c.before.keys()) c.after.set(i, snapshot(i));
    for (const [i, b] of c.before) { const a = c.after.get(i); if (a.m === b.m && a.f === b.f && a.t.every((v, k) => v === b.t[k])) { c.before.delete(i); c.after.delete(i); } }
    if (!c.before.size && !c.ground.length) return false;
    history.length = hpos;
    if (savedPos > hpos) savedPos = -1;
    history.push(c); hpos++;
    if (history.length > 300) { history.shift(); hpos--; savedPos--; }
    paintSide(); paintStatus();
    return true;
  }
  /** Adds an object (a change must be open): returns its number. */
  function addObject(c, m, t) {
    if (W.n >= W.cap) grow();
    const i = W.n++;
    c.before.set(i, { m, f: F_DELETED, t: new Float32Array(t) });
    W.mdl[i] = m; W.org[i] = NEW; W.flg[i] = F_CHANGED; W.mat.set(t, i * 12);
    W.bake[i] = -2; W.slot[i] = -1;
    refresh(i);
    return i;
  }
  function undo() { if (hpos <= 0 || ptr) return; const c = history[--hpos]; apply(c, 'before'); say('Undone: ' + c.label); }
  function redo() { if (hpos >= history.length || ptr) return; const c = history[hpos++]; apply(c, 'after'); say('Done again: ' + c.label); }
  function apply(c, which) {
    for (const g of c.ground) setGround(g.c0, g.r0, g.w, g.h, g[which], null);
    for (const [i, s] of c[which]) restore(i, s);
    paintSide(); paintStatus(); dirty = true;
  }
  const unsavedCount = () => (savedPos === hpos ? 0 : Math.max(1, Math.abs(hpos - savedPos)));

  /**
   * Heights of a rectangle of cells (row 0 south, vals w × h). Objects there stay on the ground (they move up or down
   * with it), except those in keep.
   */
  function setGround(c0, r0, w, h, vals, keep) {
    const x0 = (c0 - 1) * W.cell, x1 = (c0 + w) * W.cell, z0 = (r0 - 1) * W.cell, z1 = (r0 + h) * W.cell;
    const cx = (x0 + x1) / 2, cz = (z0 + z1) / 2, rad = Math.hypot(x1 - x0, z1 - z0) / 2;
    const list = [];
    near(cx, cz, rad, (i) => {
      const x = W.mat[i * 12 + 9], z = W.mat[i * 12 + 11];
      if (x >= x0 && x <= x1 && z >= z0 && z <= z1 && !(keep && keep.has(i))) list.push([i, hAt(x, z)]);
    });
    for (let r = 0; r < h; r++) W.H.set(vals.subarray(r * w, r * w + w), (r0 + r) * W.grid + c0);
    for (const [i, h0] of list) {
      const dy = hAt(W.mat[i * 12 + 9], W.mat[i * 12 + 11]) - h0;
      if (dy) { W.mat[i * 12 + 10] += dy; refresh(i); }
    }
    R.heightsChanged(c0, r0, w, h);
    dirty = true;
  }
  function groundRect(c0, r0, w, h) {
    c0 = clamp(c0, 0, W.grid - 1); r0 = clamp(r0, 0, W.grid - 1);
    w = clamp(w, 1, W.grid - c0); h = clamp(h, 1, W.grid - r0);
    const v = new Float32Array(w * h);
    for (let r = 0; r < h; r++) v.set(W.H.subarray((r0 + r) * W.grid + c0, (r0 + r) * W.grid + c0 + w), r * w);
    return { c0, r0, w, h, v };
  }

  // ------------------------------------------------------------ camera
  function camVectors() {
    const cp = Math.cos(cam.pitch), f = [Math.sin(cam.yaw) * cp, Math.sin(cam.pitch), Math.cos(cam.yaw) * cp];
    const r = [Math.cos(cam.yaw), 0, -Math.sin(cam.yaw)];
    const u = [f[1] * r[2] - f[2] * r[1], f[2] * r[0] - f[0] * r[2], f[0] * r[1] - f[1] * r[0]];
    return { f, r, u };
  }
  function keepCamera() {
    cam.x = clamp(cam.x, -3000, W.size + 3000); cam.z = clamp(cam.z, -3000, W.size + 3000);
    const g = Math.max(0, hAt(cam.x, cam.z));
    if (walk) cam.y = g + 1.8;
    cam.y = clamp(cam.y, g + 1.2, 12000);
    cam.pitch = clamp(cam.pitch, -1.55, 1.3);
  }
  function home() {
    walk = false;
    cam = { x: W.size / 2, y: hAt(W.size / 2, W.size * 0.15) + W.size * 0.45, z: W.size * 0.02, yaw: 0, pitch: -0.62 };
    keepCamera(); dirty = true;
  }
  function lookAt(px, py, pz, dist) {
    const { f } = camVectors();
    cam.x = px - f[0] * dist; cam.y = py - f[1] * dist; cam.z = pz - f[2] * dist;
    keepCamera(); dirty = true;
  }
  function frameSelection() {
    if (!sel.size) return say('Select something first (F frames the selection).');
    const b = selBounds();
    if (cam.pitch > -0.2) cam.pitch = -0.45;
    lookAt(b.cx, b.cy, b.cz, Math.max(12, b.r / Math.tan(FOV / 2) * 1.3));
  }
  function selBounds() {
    let x0 = Infinity, x1 = -Infinity, z0 = Infinity, z1 = -Infinity, y0 = Infinity, y1 = -Infinity, k = 0;
    for (const i of sel) {
      const m = model(i), x = W.mat[i * 12 + 9], y = W.mat[i * 12 + 10], z = W.mat[i * 12 + 11], rr = Math.max(m.x, m.z) / 2;
      x0 = Math.min(x0, x - rr); x1 = Math.max(x1, x + rr); z0 = Math.min(z0, z - rr); z1 = Math.max(z1, z + rr);
      y0 = Math.min(y0, y - m.c); y1 = Math.max(y1, y - m.c + m.h);
      if (++k > 20000) break;
    }
    return { cx: (x0 + x1) / 2, cy: (y0 + y1) / 2, cz: (z0 + z1) / 2, r: Math.max(4, Math.hypot(x1 - x0, y1 - y0, z1 - z0) / 2), w: x1 - x0 };
  }
  function pivot() {
    if (sel.size === 1) { const i = sel.values().next().value; return [W.mat[i * 12 + 9], W.mat[i * 12 + 10], W.mat[i * 12 + 11]]; }
    const b = selBounds();
    return [b.cx, hAt(b.cx, b.cz), b.cz];
  }

  // ------------------------------------------------------------ rays and picking
  function ray(px, py) {
    const v = view, nx = (2 * px) / v.w - 1, ny = 1 - (2 * py) / v.h, t = v.tan, a = v.w / v.h;
    const d = [v.f[0] + v.r[0] * nx * t * a + v.u[0] * ny * t, v.f[1] + v.r[1] * nx * t * a + v.u[1] * ny * t, v.f[2] + v.r[2] * nx * t * a + v.u[2] * ny * t];
    const l = Math.hypot(d[0], d[1], d[2]);
    return { o: [cam.x, cam.y, cam.z], d: [d[0] / l, d[1] / l, d[2] / l] };
  }
  function project(x, y, z) {
    const m = view.vp;
    const cw = m[3] * x + m[7] * y + m[11] * z + m[15];
    if (cw <= 0.05) return null;
    return [((m[0] * x + m[4] * y + m[8] * z + m[12]) / cw * 0.5 + 0.5) * view.w, (1 - ((m[1] * x + m[5] * y + m[9] * z + m[13]) / cw * 0.5 + 0.5)) * view.h, cw];
  }
  /** Where a ray meets the ground (distance along it), or Infinity. */
  function hitGround(o, d, max = 40000) {
    let t = 0, step = Math.max(0.5, W.cell * 0.5), prev = 0;
    for (let k = 0; k < 4000 && t < max; k++) {
      const x = o[0] + d[0] * t, y = o[1] + d[1] * t, z = o[2] + d[2] * t;
      if (y < hAt(x, z)) {
        let a = prev, b = t;
        for (let j = 0; j < 22; j++) { const m = (a + b) / 2; if (o[1] + d[1] * m < hAt(o[0] + d[0] * m, o[2] + d[2] * m)) b = m; else a = m; }
        return (a + b) / 2;
      }
      if (d[1] > 0 && y > 12000) break;
      prev = t;
      t += Math.max(step, t * 0.004);
    }
    return Infinity;
  }
  function hitBox(i, o, d) {
    const m = W.mat, k = i * 12, md = model(i);
    const px = o[0] - m[k + 9], py = o[1] - m[k + 10], pz = o[2] - m[k + 11];
    const ax = [m[k], m[k + 1], m[k + 2]], ux = [m[k + 3], m[k + 4], m[k + 5]], dx = [m[k + 6], m[k + 7], m[k + 8]];
    const A2 = ax[0] * ax[0] + ax[1] * ax[1] + ax[2] * ax[2], U2 = ux[0] * ux[0] + ux[1] * ux[1] + ux[2] * ux[2], D2 = dx[0] * dx[0] + dx[1] * dx[1] + dx[2] * dx[2];
    const lo = [(px * ax[0] + py * ax[1] + pz * ax[2]) / A2, (px * ux[0] + py * ux[1] + pz * ux[2]) / U2, (px * dx[0] + py * dx[1] + pz * dx[2]) / D2];
    const ld = [(d[0] * ax[0] + d[1] * ax[1] + d[2] * ax[2]) / A2, (d[0] * ux[0] + d[1] * ux[1] + d[2] * ux[2]) / U2, (d[0] * dx[0] + d[1] * dx[1] + d[2] * dx[2]) / D2];
    const shrink = NATURE.has(md.k) ? 0.7 : 1, hh = Math.max(md.h, 0.6);
    const mn = [-md.x / 2 * shrink, md.h < 0.3 ? -0.3 : -md.c, -md.z / 2 * shrink], mx = [md.x / 2 * shrink, md.h < 0.3 ? 0.3 : hh - md.c, md.z / 2 * shrink];
    let t0 = -Infinity, t1 = Infinity;
    for (let a = 0; a < 3; a++) {
      if (Math.abs(ld[a]) < 1e-12) { if (lo[a] < mn[a] || lo[a] > mx[a]) return Infinity; continue; }
      let ta = (mn[a] - lo[a]) / ld[a], tb = (mx[a] - lo[a]) / ld[a];
      if (ta > tb) { const s = ta; ta = tb; tb = s; }
      t0 = Math.max(t0, ta); t1 = Math.min(t1, tb);
      if (t0 > t1) return Infinity;
    }
    return t1 < 0 ? Infinity : Math.max(0, t0);
  }
  const pickable = (i) => live(i) && !((S.hide | S.lock) & (1 << model(i).cat));
  /** The nearest object under a screen point: { i, t } or null. */
  function pickObject(px, py) {
    const { o, d } = ray(px, py);
    const tg = hitGround(o, d, S.dist * 1.5);
    let best = null;
    const test = (i) => {
      if (!pickable(i)) return;
      const dx = W.mat[i * 12 + 9] - cam.x, dz = W.mat[i * 12 + 11] - cam.z;
      if (dx * dx + dz * dz > S.dist * S.dist) return;
      const t = hitBox(i, o, d);
      if (t < Infinity && t <= tg + 2 && (!best || t < best.t)) best = { i, t };
    };
    for (const i of W.loose) test(i);
    // walk the cells under the ray (and those next to them: big objects reach into them)
    const seen = new Set(), maxT = Math.min(tg + 60, S.dist * 1.5);
    for (let t = 0; t <= maxT; t += CELL / 2) {
      if (best && t > best.t + CELL * 1.5) break;
      const c = Math.floor((o[0] + d[0] * t) / CELL), r = Math.floor((o[2] + d[2] * t) / CELL);
      for (let rr = r - 1; rr <= r + 1; rr++) for (let cc = c - 1; cc <= c + 1; cc++) {
        if (cc < 0 || rr < 0 || cc >= W.gN || rr >= W.gN) continue;
        const k = rr * W.gN + cc;
        if (seen.has(k)) continue;
        seen.add(k);
        for (let p = W.cellStart[k]; p < W.cellStart[k + 1]; p++) { const i = W.cellItems[p]; if (W.slot[i] >= 0) test(i); }
      }
    }
    return best;
  }
  function groundPoint(px, py) {
    const { o, d } = ray(px, py);
    const t = hitGround(o, d);
    return t < Infinity ? [o[0] + d[0] * t, o[1] + d[1] * t, o[2] + d[2] * t] : null;
  }

  // ------------------------------------------------------------ selection
  function setSel(list, mode) {
    const before = new Set(sel);
    if (mode === 'add') list.forEach((i) => sel.add(i));
    else if (mode === 'toggle') list.forEach((i) => (sel.has(i) ? sel.delete(i) : sel.add(i)));
    else if (mode === 'remove') list.forEach((i) => sel.delete(i));
    else sel = new Set(list);
    for (const i of before) if (!sel.has(i)) refresh(i);
    for (const i of sel) if (!before.has(i)) refresh(i);
    paintSide(); paintStatus();
  }
  const selMode = (e) => (e.shiftKey ? 'add' : e.ctrlKey || e.metaKey ? 'toggle' : 'set');
  function marqueeSelect(x0, y0, x1, y1, mode) {
    const a = Math.min(x0, x1), b = Math.max(x0, x1), c = Math.min(y0, y1), d = Math.max(y0, y1);
    const found = [], m = W.mat;
    const test = (i) => {
      if (!pickable(i)) return;
      const md = model(i), k = i * 12;
      const dx = m[k + 9] - cam.x, dz = m[k + 11] - cam.z;
      if (dx * dx + dz * dz > S.dist * S.dist) return;
      const yc = (md.h / 2 - md.c);
      const p = project(m[k + 9] + m[k + 3] * yc, m[k + 10] + m[k + 4] * yc, m[k + 11] + m[k + 5] * yc);
      if (p && p[0] >= a && p[0] <= b && p[1] >= c && p[1] <= d) found.push(i);
    };
    near(cam.x, cam.z, S.dist, test);
    setSel(found, mode === 'set' ? 'set' : mode === 'toggle' ? 'remove' : 'add');
    if (found.length) say(`${found.length.toLocaleString()} selected`);
  }
  function selectLike() {
    if (!sel.size) return;
    const want = new Set([...sel].map((i) => W.mdl[i])), list = [];
    for (let i = 0; i < W.n; i++) if (live(i) && want.has(W.mdl[i])) list.push(i);
    setSel(list, 'set');
    say(`${list.length.toLocaleString()} objects with the same model selected`);
  }

  // ------------------------------------------------------------ actions on the selection
  function delSel() {
    if (!sel.size) return;
    const c = begin(`deleted ${sel.size} object(s)`);
    for (const i of sel) { touch(c, i); W.flg[i] |= F_DELETED; }
    const list = [...sel];
    sel.clear();
    list.forEach(refresh);
    end(c);
  }
  /** Puts the selected objects' bottoms on the ground. */
  function snapGround() {
    if (!sel.size) return;
    const c = begin('put on the ground');
    for (const i of sel) {
      touch(c, i);
      const k = i * 12, md = model(i), s = Math.hypot(W.mat[k + 3], W.mat[k + 4], W.mat[k + 5]);
      W.mat[k + 10] = hAt(W.mat[k + 9], W.mat[k + 11]) + md.c * s;
      W.flg[i] |= F_CHANGED; refresh(i);
    }
    end(c);
  }
  /** Levels the ground under every selected object to its bottom, with a gentle slope round it. */
  function levelGround() {
    if (!sel.size) return;
    if (sel.size > 400) return say('Level the ground under fewer objects at a time (400 at most).');
    const c = begin('levelled the ground');
    const pads = [];
    let c0 = Infinity, r0 = Infinity, c1 = -Infinity, r1 = -Infinity;
    for (const i of sel) {
      const k = i * 12, md = model(i), s = Math.hypot(W.mat[k + 3], W.mat[k + 4], W.mat[k + 5]);
      const e = eulerOf(W.mat.subarray(k, k + 12));
      const pad = { x: W.mat[k + 9], z: W.mat[k + 11], y: W.mat[k + 10] - md.c * s, hx: md.x * e.s / 2 + 1, hz: md.z * e.s / 2 + 1, a: e.h * D2R, fall: 6 };
      pads.push(pad);
      const rad = Math.hypot(pad.hx, pad.hz) + pad.fall;
      c0 = Math.min(c0, Math.floor((pad.x - rad) / W.cell)); c1 = Math.max(c1, Math.ceil((pad.x + rad) / W.cell));
      r0 = Math.min(r0, Math.floor((pad.z - rad) / W.cell)); r1 = Math.max(r1, Math.ceil((pad.z + rad) / W.cell));
      touch(c, i); W.flg[i] |= F_CHANGED;
    }
    const g = groundRect(c0, r0, c1 - c0 + 1, r1 - r0 + 1), before = g.v.slice(), v = g.v;
    for (let r = 0; r < g.h; r++) for (let q = 0; q < g.w; q++) {
      const x = (g.c0 + q) * W.cell, z = (g.r0 + r) * W.cell;
      let best = 0, target = 0;
      for (const p of pads) {
        const dx = x - p.x, dz = z - p.z, ca = Math.cos(p.a), sa = Math.sin(p.a);
        const lx = Math.abs(dx * ca - dz * sa), lz = Math.abs(dx * sa + dz * ca);
        const out = Math.hypot(Math.max(0, lx - p.hx), Math.max(0, lz - p.hz));
        const wgt = out <= 0 ? 1 : out >= p.fall ? 0 : 0.5 + 0.5 * Math.cos(Math.PI * out / p.fall);
        if (wgt > best) { best = wgt; target = p.y; }
      }
      if (best > 0) v[r * g.w + q] += (target - v[r * g.w + q]) * best;
    }
    setGround(g.c0, g.r0, g.w, g.h, v, sel);
    c.ground.push({ c0: g.c0, r0: g.r0, w: g.w, h: g.h, before, after: v.slice() });
    for (const i of sel) refresh(i);
    end(c);
  }
  function turnSel(deg) {
    if (!sel.size) return;
    const c = begin('turned');
    const p = pivot();
    for (const i of sel) touch(c, i);
    rotateFrom(c, p, deg);
    end(c);
  }
  /** Turns the objects of change c (from how they were) round point p by deg. */
  function rotateFrom(c, p, deg) {
    const a = deg * D2R, cs = Math.cos(a), sn = Math.sin(a);
    for (const [i, b] of c.before) {
      if (!sel.has(i)) continue;
      const t = Float32Array.from(b.t);
      turnAxes(t, deg);
      const dx = b.t[9] - p[0], dz = b.t[11] - p[2];
      t[9] = p[0] + dx * cs + dz * sn; t[11] = p[2] - dx * sn + dz * cs;
      t[10] = b.t[10] + (hAt(t[9], t[11]) - hAt(b.t[9], b.t[11]));
      W.mat.set(t, i * 12); W.flg[i] |= F_CHANGED; refresh(i);
    }
  }
  function copySel() {
    if (!sel.size) return;
    const p = pivot();
    clip = [...sel].slice(0, 20000).map((i) => {
      const t = W.mat.slice(i * 12, i * 12 + 12);
      const above = t[10] - hAt(t[9], t[11]);
      t[9] -= p[0]; t[11] -= p[2];
      return { m: W.mdl[i], t, above };
    });
    say(`Copied ${clip.length} object(s). Ctrl+V puts them where the mouse is.`);
  }
  function paste(at) {
    if (!clip || !clip.length) return say('Copy something first (Ctrl+C).');
    const g = at || (mouse.in ? groundPoint(mouse.x, mouse.y) : null) || [cam.x, 0, cam.z];
    const c = begin(`placed ${clip.length} copied object(s)`);
    const made = [];
    for (const it of clip) {
      const t = Float32Array.from(it.t);
      t[9] = clamp(t[9] + g[0], 0, W.size); t[11] = clamp(t[11] + g[2], 0, W.size);
      t[10] = hAt(t[9], t[11]) + it.above;
      made.push(addObject(c, it.m, t));
    }
    end(c);
    setSel(made, 'set');
  }
  function duplicate() {
    if (!sel.size) return;
    const b = selBounds();
    const p = pivot();
    copySel();
    paste([p[0] + b.w + 2, 0, p[2]]);
  }

  // ------------------------------------------------------------ placing
  function ghostAt(px, py) {
    if (placeModel < 0) { ghost = null; looseDirty = true; return; }
    const g = groundPoint(px, py);
    if (!g) { ghost = null; looseDirty = true; return; }
    let x = g[0], z = g[2];
    if (snapOn()) { x = Math.round(x / S.grid) * S.grid; z = Math.round(z / S.grid) * S.grid; }
    x = clamp(x, 0, W.size); z = clamp(z, 0, W.size);
    const md = W.models[placeModel];
    let t;
    const isBuilding = md.cat === 0;
    if (S.slope && !isBuilding && md.k !== 'road') {
      const n = normalAt(x, z), h = placeTurn * D2R;
      // up follows the ground, the front keeps the heading
      let d = [Math.sin(h), 0, Math.cos(h)];
      const dot = d[0] * n[0] + d[1] * n[1] + d[2] * n[2];
      d = [d[0] - n[0] * dot, d[1] - n[1] * dot, d[2] - n[2] * dot];
      const l = Math.hypot(d[0], d[1], d[2]); d = d.map((v) => v / l);
      const a = [n[1] * d[2] - n[2] * d[1], n[2] * d[0] - n[0] * d[2], n[0] * d[1] - n[1] * d[0]];
      t = [a[0], a[1], a[2], n[0], n[1], n[2], d[0], d[1], d[2], x, hAt(x, z) + md.c, z];
    } else t = upright(x, hAt(x, z) + md.c, z, placeTurn, 1);
    ghost = { items: [{ m: placeModel, t }] };
    looseDirty = true; dirty = true;
  }
  function placeHere() {
    if (!ghost) return;
    const c = begin('placed ' + W.models[placeModel].name);
    const i = addObject(c, placeModel, ghost.items[0].t);
    end(c);
    setSel([i], 'set');
    if (S.randomTurn) placeTurn = Math.round(Math.random() * 360);
    ghostAt(mouse.x, mouse.y);
  }
  function choose(m) {
    placeModel = m; setTool('place');
    if (S.randomTurn) placeTurn = Math.round(Math.random() * 360);
    paintSide();
  }

  // ------------------------------------------------------------ brushes
  function treeModels() {
    const want = S.tset;
    const l = [];
    W.models.forEach((m, i) => {
      if (!m.known) return;
      if (want === 'mixed' ? (m.k === 'conifer' || m.k === 'leaftree' || m.k === 'bush') : want === 'rock' ? (m.k === 'rock' && m.x < 15) : m.k === want) l.push(i);
    });
    return l;
  }
  function hash(a, b, s) { let h = (a * 374761393 + b * 668265263 + s * 2147483647) | 0; h = Math.imul(h ^ (h >>> 13), 1274126177); return ((h ^ (h >>> 16)) >>> 0) / 4294967296; }
  /** One dab of the tree brush at (x, z): places on a jittered grid, so painting twice doesn't stack. */
  function paintTrees(c, x, z, erase) {
    const r = S.brushR;
    if (erase) {
      const kinds = S.tset === 'rock' ? new Set(['rock', 'stone']) : NATURE;
      // never what is hidden (it can't be seen going) or locked
      near(x, z, r, (i) => { if (kinds.has(model(i).k) && pickable(i)) { touch(c, i); W.flg[i] |= F_DELETED; sel.delete(i); refresh(i); } });
      return;
    }
    const list = treeModels();
    if (!list.length) return;
    const sp = S.spacing, g0 = Math.floor((x - r) / sp), g1 = Math.floor((x + r) / sp), h0 = Math.floor((z - r) / sp), h1 = Math.floor((z + r) / sp);
    for (let gz = h0; gz <= h1; gz++) for (let gx = g0; gx <= g1; gx++) {
      if (hash(gx, gz, 3) > S.brushK + 0.15) continue;
      const px = (gx + 0.15 + 0.7 * hash(gx, gz, 1)) * sp, pz = (gz + 0.15 + 0.7 * hash(gx, gz, 2)) * sp;
      if ((px - x) ** 2 + (pz - z) ** 2 > r * r || px < 0 || pz < 0 || px > W.size || pz > W.size) continue;
      const gh = hAt(px, pz);
      if (gh < 0.5) continue;
      const n = normalAt(px, pz);
      if (n[1] < 0.7) continue; // too steep
      let free = true;
      near(px, pz, Math.max(sp * 0.6, 36), (i) => {
        if (!free) return;
        const md = model(i);
        if (NATURE.has(md.k) || md.k === 'rock' || md.k === 'stone') { if (Math.hypot(W.mat[i * 12 + 9] - px, W.mat[i * 12 + 11] - pz) < sp * 0.6) free = false; }
        else if (inFootprint(i, px, pz, 2)) free = false;
      });
      if (!free) continue;
      const m = list[Math.floor(hash(gx, gz, 5) * list.length) % list.length], md = W.models[m];
      const s = S.tset === 'rock' ? 0.6 + 0.6 * hash(gx, gz, 6) : 0.85 + 0.3 * hash(gx, gz, 6);
      addObject(c, m, upright(px, gh + md.c * s, pz, hash(gx, gz, 7) * 360, s));
    }
  }
  /** Whether (x, z) is on an object's ground plan, or within margin metres of it. */
  function inFootprint(i, x, z, margin) {
    const m = W.mat, k = i * 12, md = model(i);
    const dx = x - m[k + 9], dz = z - m[k + 11];
    const la = Math.hypot(m[k], m[k + 2]) || 1, ld = Math.hypot(m[k + 6], m[k + 8]) || 1;
    const lx = (dx * m[k] + dz * m[k + 2]) / la, lz = (dx * m[k + 6] + dz * m[k + 8]) / ld;
    return Math.abs(lx) <= md.x * la / 2 + margin && Math.abs(lz) <= md.z * ld / 2 + margin;
  }
  /** One step of the ground brush at (x, z), dt seconds long. */
  function sculpt(x, z, dt) {
    const r = S.brushR, rc = Math.ceil(r / W.cell) + 1;
    const cc = Math.round(x / W.cell), rr = Math.round(z / W.cell);
    const g = groundRect(cc - rc, rr - rc, 2 * rc + 1, 2 * rc + 1), v = g.v, old = v.slice();
    const k = S.brushK, rate = (2 + r * 0.12) * (0.25 + k * 1.75);
    const target = ptr.flat;
    let any = false;
    for (let q = 0; q < g.h; q++) for (let p = 0; p < g.w; p++) {
      const wx = (g.c0 + p) * W.cell, wz = (g.r0 + q) * W.cell, d = Math.hypot(wx - x, wz - z);
      if (d > r) continue;
      const f = 0.5 + 0.5 * Math.cos(Math.PI * d / r), j = q * g.w + p;
      let h = old[j];
      switch (S.tmode) {
        case 'raise': h += rate * f * dt; break;
        case 'lower': h -= rate * f * dt; break;
        case 'smooth': {
          let s = 0, n = 0;
          for (let b = -1; b <= 1; b++) for (let a = -1; a <= 1; a++) {
            const pp = p + a, qq = q + b;
            if (pp < 0 || qq < 0 || pp >= g.w || qq >= g.h) continue;
            s += old[qq * g.w + pp]; n++;
          }
          h += (s / n - h) * Math.min(1, f * dt * (2 + 10 * k)); break;
        }
        case 'flatten': h += (target - h) * Math.min(1, f * dt * (1 + 8 * k)); break;
        case 'restore': h += (W.G[(g.r0 + q) * W.grid + g.c0 + p] - h) * Math.min(1, f * dt * (1 + 8 * k)); break;
      }
      h = clamp(h, -200, 3500);
      if (h !== v[j]) { v[j] = h; any = true; }
    }
    if (!any) return;
    setGround(g.c0, g.r0, g.w, g.h, v, null);
    const u = ptr.rect;
    u.c0 = Math.min(u.c0, g.c0); u.r0 = Math.min(u.r0, g.r0); u.c1 = Math.max(u.c1, g.c0 + g.w - 1); u.r1 = Math.max(u.r1, g.r0 + g.h - 1);
  }
  function endSculpt() {
    const u = ptr.rect;
    if (u.c1 < u.c0) return;
    const w = u.c1 - u.c0 + 1, h = u.r1 - u.r0 + 1, before = new Float32Array(w * h), after = new Float32Array(w * h);
    for (let r = 0; r < h; r++) {
      before.set(ptr.start.subarray((u.r0 + r) * W.grid + u.c0, (u.r0 + r) * W.grid + u.c0 + w), r * w);
      after.set(W.H.subarray((u.r0 + r) * W.grid + u.c0, (u.r0 + r) * W.grid + u.c0 + w), r * w);
    }
    const c = begin('shaped the ground (' + TERRAIN_MODES.find((m) => m[0] === S.tmode)[1].toLowerCase() + ')');
    c.ground.push({ c0: u.c0, r0: u.r0, w, h, before, after });
    end(c);
  }

  // ------------------------------------------------------------ handles (move, turn, size)
  const snapOn = () => (S.snap !== !!keys.has('Control'));
  function gizmo() {
    if (!sel.size || !['move', 'rotate', 'scale'].includes(tool)) return null;
    const p = pivot(), sp = project(p[0], p[1], p[2]);
    if (!sp) return null;
    const len = sp[2] * view.tan * 2 * 70 / view.h; // metres that look 70 px long here
    const ends = { x: project(p[0] + len, p[1], p[2]), y: project(p[0], p[1] + len, p[2]), z: project(p[0], p[1], p[2] + len) };
    return { p, sp, len, ends };
  }
  function gizmoHit(gz, x, y) {
    if (!gz) return null;
    if (tool === 'move') {
      if (Math.abs(x - gz.sp[0]) < 9 && Math.abs(y - gz.sp[1]) < 9) return 'free';
      let best = null, bd = 9;
      for (const a of ['x', 'y', 'z']) {
        const e = gz.ends[a];
        if (!e) continue;
        const d = segDist(x, y, gz.sp[0], gz.sp[1], e[0], e[1]);
        if (d < bd) { bd = d; best = a; }
      }
      return best;
    }
    if (tool === 'rotate') {
      const ring = ringPoints(gz);
      for (let k = 0; k + 1 < ring.length; k++) if (ring[k] && ring[k + 1] && segDist(x, y, ring[k][0], ring[k][1], ring[k + 1][0], ring[k + 1][1]) < 9) return 'ring';
      return null;
    }
    if (tool === 'scale') {
      const e = gz.ends.x;
      if (e && Math.abs(x - e[0]) < 10 && Math.abs(y - e[1]) < 10) return 'size';
      if (Math.abs(x - gz.sp[0]) < 10 && Math.abs(y - gz.sp[1]) < 10) return 'size';
    }
    return null;
  }
  function ringPoints(gz) {
    const pts = [];
    for (let k = 0; k <= 48; k++) { const a = (k / 48) * Math.PI * 2; pts.push(project(gz.p[0] + Math.sin(a) * gz.len, gz.p[1], gz.p[2] + Math.cos(a) * gz.len)); }
    return pts;
  }
  function segDist(px, py, ax, ay, bx, by) {
    const dx = bx - ax, dy = by - ay, l = dx * dx + dy * dy;
    const t = l ? clamp(((px - ax) * dx + (py - ay) * dy) / l, 0, 1) : 0;
    return Math.hypot(px - ax - dx * t, py - ay - dy * t);
  }

  // ------------------------------------------------------------ pointer
  function onDown(e) {
    if (!W || saving) return;
    cv.focus();
    const x = e.offsetX, y = e.offsetY;
    mouse = { x, y, in: true };
    cv.setPointerCapture(e.pointerId);
    if (e.button === 2) { ptr = { kind: 'look', x, y }; return; }
    if (e.button === 1 || (e.button === 0 && e.altKey && !['trees', 'ground'].includes(tool))) {
      const g = groundPoint(view.w / 2, view.h / 2);
      ptr = { kind: e.altKey ? 'orbit' : 'pan', x, y, piv: sel.size && e.altKey ? pivot() : g || [cam.x, hAt(cam.x, cam.z), cam.z] };
      ptr.dist = Math.hypot(ptr.piv[0] - cam.x, ptr.piv[1] - cam.y, ptr.piv[2] - cam.z);
      e.preventDefault();
      return;
    }
    if (e.button !== 0) return;
    if (tool === 'place') { placeHere(); return; }
    if (tool === 'trees') {
      const g = groundPoint(x, y);
      ptr = { kind: 'paint', x, y, c: begin(e.altKey || S.erase ? 'took trees away' : 'painted ' + TREE_SETS.find((t) => t[0] === S.tset)[1].toLowerCase()), erase: e.altKey || S.erase, last: null };
      if (g) { paintTrees(ptr.c, g[0], g[2], ptr.erase); ptr.last = g; }
      return;
    }
    if (tool === 'ground') {
      const g = groundPoint(x, y);
      if (!g) return;
      ptr = { kind: 'sculpt', x, y, at: g, flat: hAt(g[0], g[2]), start: W.H.slice(), rect: { c0: Infinity, r0: Infinity, c1: -Infinity, r1: -Infinity } };
      return;
    }
    const gz = gizmo(), gh = gizmoHit(gz, x, y);
    if (gh) { startTransform(gh, x, y, gz); return; }
    // dragging moves what is already selected; any other drag selects a box (so a stray drag never moves a tree)
    const p = pickObject(x, y);
    if (p && sel.has(p.i) && !e.shiftKey && !e.ctrlKey && !e.metaKey) { ptr = { kind: 'maybeDrag', x, y, i: p.i }; return; }
    ptr = { kind: 'maybeBox', x, y, mode: selMode(e), click: p ? p.i : -1 };
  }
  function startTransform(kind, x, y, gz) {
    const c = begin(kind === 'ring' ? 'turned' : kind === 'size' ? 'resized' : 'moved');
    for (const i of sel) touch(c, i);
    const g = groundPoint(x, y);
    ptr = { kind: 'xf', axis: kind, x, y, c, gz: gz || gizmo(), g0: g, p: pivot(), a0: gz ? Math.atan2(y - gz.sp[1], x - gz.sp[0]) : 0, warned: false };
  }
  function onMove(e) {
    if (!W) return;
    const x = e.offsetX, y = e.offsetY, dx = x - mouse.x, dy = y - mouse.y;
    mouse = { x, y, in: true };
    if (!ptr) {
      if (tool === 'place') ghostAt(x, y);
      dirty = true;
      return;
    }
    switch (ptr.kind) {
      case 'look': cam.yaw += dx * 0.0035; cam.pitch -= dy * 0.0035; keepCamera(); dirty = true; break;
      case 'pan': {
        const { r, u } = camVectors(), k = ptr.dist * view.tan * 2 / view.h;
        cam.x -= (r[0] * dx - u[0] * dy) * k; cam.y -= (r[1] * dx - u[1] * dy) * k; cam.z -= (r[2] * dx - u[2] * dy) * k;
        keepCamera(); dirty = true; break;
      }
      case 'orbit': {
        cam.yaw += dx * 0.005; cam.pitch = clamp(cam.pitch - dy * 0.005, -1.5, 0.3);
        lookAt(ptr.piv[0], ptr.piv[1], ptr.piv[2], ptr.dist); break;
      }
      case 'maybeDrag':
        if (Math.hypot(x - ptr.x, y - ptr.y) > 4) startTransform('free', ptr.x, ptr.y, null);
        break;
      case 'maybeBox':
        if (Math.hypot(x - ptr.x, y - ptr.y) > 4) ptr.kind = 'box';
        dirty = true; break;
      case 'box': dirty = true; break;
      case 'xf': transform(x, y, e); break;
      case 'paint': {
        const g = groundPoint(x, y);
        if (g && (!ptr.last || Math.hypot(g[0] - ptr.last[0], g[2] - ptr.last[2]) > Math.max(2, S.brushR * 0.3))) { paintTrees(ptr.c, g[0], g[2], ptr.erase); ptr.last = g; paintStatus(); }
        break;
      }
      case 'sculpt': { const g = groundPoint(x, y); if (g) ptr.at = g; break; }
    }
  }
  function transform(x, y, e) {
    const c = ptr.c, axis = ptr.axis;
    if (axis === 'free' || axis === 'x' || axis === 'z' || axis === 'y') {
      let ox = 0, oy = 0, oz = 0;
      if (axis === 'free') {
        if (e.altKey) oy = -(y - ptr.y) * (ptr.gz ? ptr.gz.len / 70 : 0.05);
        else {
          const g = groundPoint(x, y);
          if (!g || !ptr.g0) return;
          ox = g[0] - ptr.g0[0]; oz = g[2] - ptr.g0[2];
        }
      } else {
        const gz = ptr.gz, e2 = gz.ends[axis];
        if (!e2) return;
        const sx = e2[0] - gz.sp[0], sy = e2[1] - gz.sp[1], l2 = sx * sx + sy * sy || 1;
        const t = ((x - ptr.x) * sx + (y - ptr.y) * sy) / l2 * gz.len;
        if (axis === 'x') ox = t; else if (axis === 'z') oz = t; else oy = t;
      }
      if (snapOn()) {
        const p = ptr.p, gs = S.grid;
        if (ox || axis === 'x' || axis === 'free') ox = Math.round((p[0] + ox) / gs) * gs - p[0];
        if (oz || axis === 'z' || axis === 'free') oz = Math.round((p[2] + oz) / gs) * gs - p[2];
        if (axis === 'y') oy = Math.round(oy / Math.min(gs, 0.25)) * Math.min(gs, 0.25);
      }
      for (const [i, b] of c.before) {
        const t = Float32Array.from(b.t);
        t[9] = clamp(b.t[9] + ox, 0, W.size); t[11] = clamp(b.t[11] + oz, 0, W.size);
        // over the ground, objects keep their height above it
        t[10] = b.t[10] + oy + (axis === 'y' || (axis === 'free' && e.altKey) ? 0 : hAt(t[9], t[11]) - hAt(b.t[9], b.t[11]));
        W.mat.set(t, i * 12); W.flg[i] |= F_CHANGED; refresh(i);
      }
    } else if (axis === 'ring') {
      const gz = ptr.gz;
      let deg = (Math.atan2(y - gz.sp[1], x - gz.sp[0]) - ptr.a0) / D2R;
      if (snapOn()) deg = Math.round(deg / S.angle) * S.angle;
      rotateFrom(c, ptr.p, deg);
      ptr.deg = deg;
    } else if (axis === 'size') {
      let f = Math.exp((x - ptr.x) / 160);
      if (snapOn()) f = Math.max(0.05, Math.round(f * 20) / 20);
      for (const [i, b] of c.before) {
        if (model(i).cat === 0) { if (!ptr.warned) { ptr.warned = true; say('Buildings keep their real size: doors, ladders and loot need it.'); } continue; }
        const t = Float32Array.from(b.t), s0 = Math.hypot(b.t[3], b.t[4], b.t[5]);
        const s1 = clamp(s0 * f, 0.05, 20) / s0;
        for (let k = 0; k < 9; k++) t[k] = b.t[k] * s1;
        const md = model(i);
        t[10] = b.t[10] - md.c * s0 + md.c * s0 * s1; // the bottom stays where it was
        W.mat.set(t, i * 12); W.flg[i] |= F_CHANGED; refresh(i);
      }
      ptr.f = f;
    }
    paintStatus();
    paintInspector();
  }
  function onUp(e) {
    if (!ptr) return;
    const p = ptr;
    ptr = null;
    try { cv.releasePointerCapture(e.pointerId); } catch (err) { /* already */ }
    switch (p.kind) {
      case 'maybeDrag': if (!e.shiftKey && !e.ctrlKey && sel.size > 1) setSel([p.i], 'set'); break;
      case 'maybeBox': if (p.click >= 0) setSel([p.click], p.mode); else if (p.mode === 'set') setSel([], 'set'); break;
      case 'box': marqueeSelect(p.x, p.y, e.offsetX, e.offsetY, p.mode); break;
      case 'xf': end(p.c); break;
      case 'paint': end(p.c); break;
      case 'sculpt': ptr = p; endSculpt(); ptr = null; break;
    }
    scheduleBake();
    paintSide(); dirty = true;
  }
  function onWheel(e) {
    if (!W) return;
    e.preventDefault();
    if (tool === 'place' && e.shiftKey) { placeTurn = (placeTurn + (e.deltaY > 0 ? 15 : -15) + 360) % 360; ghostAt(mouse.x, mouse.y); return; }
    if ((tool === 'trees' || tool === 'ground') && e.ctrlKey) { S.brushR = clamp(Math.round(S.brushR * (e.deltaY > 0 ? 0.88 : 1.14)), 2, 250); store(); paintSide(); dirty = true; return; }
    const { o, d } = ray(e.offsetX, e.offsetY);
    let t = hitGround(o, d);
    const ob = pickObject(e.offsetX, e.offsetY);
    if (ob && ob.t < t) t = ob.t;
    if (!Number.isFinite(t)) t = Math.max(50, cam.y - hAt(cam.x, cam.z)) * 2;
    const k = e.deltaY < 0 ? 0.22 : -0.28;
    const move = clamp(t * k, -3000, t - 2);
    cam.x += d[0] * move; cam.y += d[1] * move; cam.z += d[2] * move;
    keepCamera(); dirty = true;
  }

  // ------------------------------------------------------------ keys
  function typing(e) { return /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName) && e.target.type !== 'range' && e.target.type !== 'checkbox'; }
  function onKey(e) {
    if (!root || !W) return;
    if (!root.contains(document.activeElement)) cv.focus(); // keys belong to the editor while it is open
    const k = e.key, ctrl = e.ctrlKey || e.metaKey;
    if (k === 'Control') keys.add('Control');
    if (ctrl && k.toLowerCase() === 's') { e.preventDefault(); e.stopPropagation(); save(); return; }
    if (typing(e)) { if (k === 'Escape') e.target.blur(); e.stopPropagation(); return; }
    e.stopPropagation();
    const look = ptr && ptr.kind === 'look';
    if (look || ['ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'PageUp', 'PageDown'].includes(k)) {
      if ('wasdqeWASDQE'.includes(k) || k.startsWith('Arrow') || k.startsWith('Page')) { keys.add(k.toLowerCase()); e.preventDefault(); return; }
    }
    if (k === 'Shift') { keys.add('shift'); return; }
    if (ctrl) {
      const l = k.toLowerCase();
      if (l === 'z') { e.preventDefault(); if (e.shiftKey) redo(); else undo(); }
      else if (l === 'y') { e.preventDefault(); redo(); }
      else if (l === 'c') { e.preventDefault(); copySel(); }
      else if (l === 'v') { e.preventDefault(); paste(); }
      else if (l === 'd') { e.preventDefault(); duplicate(); }
      else if (l === 'a') { e.preventDefault(); marqueeSelect(0, 0, view.w, view.h, 'set'); }
      return;
    }
    const tl = TOOLS.find((t) => t[2].toLowerCase() === k.toLowerCase());
    if (tl) { setTool(tl[0]); return; }
    if (/^[1-7]$/.test(k)) { setTool(TOOLS[+k - 1][0]); return; }
    switch (k) {
      case 'Delete': case 'Backspace': e.preventDefault(); delSel(); break;
      case 'Escape':
        if (ptr && ptr.kind === 'xf') { for (const [i, b] of ptr.c.before) restore(i, b); ptr = null; break; }
        if (tool === 'place') { setTool('select'); break; }
        if (!$('.m3-help').hidden) { toggleHelp(false); break; }
        setSel([], 'set'); break;
      case 'f': case 'F': frameSelection(); break;
      case 'Home': home(); break;
      case 'g': case 'G': snapGround(); break;
      case 'l': case 'L': levelGround(); break;
      case 'v': case 'V': walk = !walk; if (walk) { cam.pitch = 0; } keepCamera(); say(walk ? 'Walking: right mouse button and W A S D, V to fly again.' : 'Flying.'); dirty = true; break;
      case '[': case ']': {
        const deg = (k === ']' ? 1 : -1) * (e.shiftKey ? 90 : S.angle);
        if (tool === 'place') { placeTurn = (placeTurn + deg + 360) % 360; ghostAt(mouse.x, mouse.y); } else turnSel(deg);
        break;
      }
      case 'F1': case '?': e.preventDefault(); toggleHelp(); break;
      default: return;
    }
  }
  function onKeyUp(e) {
    const k = e.key.toLowerCase();
    keys.delete(k); keys.delete(e.key);
    if (e.key === 'Shift') keys.delete('shift');
    if (e.key === 'Control') keys.delete('Control');
  }
  function flyKeys(dt) {
    if (!keys.size) return false;
    const { f, r } = camVectors();
    const alt = Math.max(5, cam.y - hAt(cam.x, cam.z));
    let sp = (walk ? 6 : clamp(alt * 1.2, 15, 1500)) * S.speed * (keys.has('shift') ? 4 : 1) * dt;
    let mx = 0, my = 0, mz = 0;
    const fl = walk ? [Math.sin(cam.yaw), 0, Math.cos(cam.yaw)] : f;
    if (keys.has('w') || keys.has('arrowup')) { mx += fl[0]; my += fl[1]; mz += fl[2]; }
    if (keys.has('s') || keys.has('arrowdown')) { mx -= fl[0]; my -= fl[1]; mz -= fl[2]; }
    if (keys.has('d') || keys.has('arrowright')) { mx += r[0]; mz += r[2]; }
    if (keys.has('a') || keys.has('arrowleft')) { mx -= r[0]; mz -= r[2]; }
    if (keys.has('e') || keys.has('pageup')) my += 1;
    if (keys.has('q') || keys.has('pagedown')) my -= 1;
    if (!mx && !my && !mz) return false;
    const l = Math.hypot(mx, my, mz) || 1;
    cam.x += mx / l * sp; cam.y += my / l * sp; cam.z += mz / l * sp;
    keepCamera();
    return true;
  }

  // ------------------------------------------------------------ drawing
  function frame(t) {
    if (!running) return;
    raf = requestAnimationFrame(frame);
    const dt = Math.min(0.1, (t - (lastT || t)) / 1000);
    lastT = t;
    if (!W || !R) return;
    if (R.lost()) { $('.m3-load').hidden = false; $('.m3-load').textContent = 'The graphics were reset by Windows. Close the editor and open it again (save first if you can).'; return; }
    if (flyKeys(dt)) dirty = true;
    if (ptr && ptr.kind === 'sculpt' && ptr.at) { sculpt(ptr.at[0], ptr.at[2], dt); paintStatus(); }
    if (!ptr && mouse.in && t - hoverT > 60 && ['select', 'move', 'rotate', 'scale'].includes(tool)) {
      hoverT = t;
      const p = pickObject(mouse.x, mouse.y), h = p ? p.i : -1;
      if (h !== hover) { const old = hover; hover = h; if (old >= 0) refresh(old); if (h >= 0) refresh(h); }
      hit = groundPoint(mouse.x, mouse.y);
      paintStatus();
    } else if (mouse.in && t - hoverT > 60) { hoverT = t; hit = groundPoint(mouse.x, mouse.y); paintStatus(); }
    if (looseDirty) rebuildLoose();
    resize();
    if (!dirty && !(ptr && ptr.kind === 'sculpt')) return;
    dirty = false;
    const { f, r, u } = camVectors(), w = cv.width, h = cv.height;
    const alt = Math.max(1, cam.y - Math.max(0, hAt(cam.x, cam.z)));
    const near = clamp(alt * 0.05, 0.25, 40);
    const vp = gl3.M4.mul(gl3.M4.perspective(FOV, w / h, near, 60000), gl3.M4.view([cam.x, cam.y, cam.z], f, r, u));
    view = { vp, f, r, u, w: cv.clientWidth, h: cv.clientHeight, tan: Math.tan(FOV / 2) };
    const brushOn = (tool === 'trees' || tool === 'ground') && hit && mouse.in;
    const bc = tool === 'ground' ? [0.95, 0.75, 0.35] : (S.erase || keys.has('alt')) ? [0.95, 0.4, 0.3] : [0.5, 0.95, 0.45];
    R.draw({
      vp, eye: [cam.x, cam.y, cam.z], look: { f, r, u, tan: Math.tan(FOV / 2), aspect: w / h }, light: S.light, shadows: S.shadows,
      fog: S.fog ? 0.55 / S.dist : 0.00002, cellSize: CELL,
      dist: S.dist, hide: S.hide, brush: brushOn ? [hit[0], hit[2], S.brushR, 1] : [0, 0, 0, 0], brushCol: bc,
      gridStep: S.gridLines, showChanged: S.showChanged,
      cells: {
        c0: clamp(Math.floor((cam.x - S.dist) / CELL), 0, W.gN - 1), c1: clamp(Math.floor((cam.x + S.dist) / CELL), 0, W.gN - 1),
        r0: clamp(Math.floor((cam.z - S.dist) / CELL), 0, W.gN - 1), r1: clamp(Math.floor((cam.z + S.dist) / CELL), 0, W.gN - 1),
      },
    });
    drawOverlay();
    drawMinimap();
    frames++;
    if (t - fpsT > 1000) { fps = Math.round(frames * 1000 / (t - fpsT)); frames = 0; fpsT = t; paintStatus(); }
  }
  function resize() {
    const dpr = Math.min(2, window.devicePixelRatio || 1), w = Math.round(cv.clientWidth * dpr), h = Math.round(cv.clientHeight * dpr);
    if (w && h && (cv.width !== w || cv.height !== h)) { cv.width = w; cv.height = h; dirty = true; }
    const ow = Math.round(ov.clientWidth * dpr), oh = Math.round(ov.clientHeight * dpr);
    if (ow && oh && (ov.width !== ow || ov.height !== oh)) { ov.width = ow; ov.height = oh; dirty = true; }
  }
  function drawOverlay() {
    const dpr = ov.width / Math.max(1, ov.clientWidth);
    o2.setTransform(dpr, 0, 0, dpr, 0, 0);
    o2.clearRect(0, 0, ov.clientWidth, ov.clientHeight);
    // outlines of what is selected
    o2.lineWidth = 1.5; o2.strokeStyle = '#ffb066';
    let n = 0;
    for (const i of sel) { if (++n > 1500) break; box2d(i); }
    if (hover >= 0 && !sel.has(hover)) { o2.strokeStyle = 'rgba(255,240,190,.8)'; o2.lineWidth = 1; box2d(hover); }
    // handles
    const gz = gizmo();
    if (gz && !(ptr && ptr.kind === 'xf' && ptr.axis === 'free')) {
      const act = ptr && ptr.kind === 'xf' ? ptr.axis : null;
      if (tool === 'move') {
        [['x', '#e5533d'], ['z', '#4f8ef0'], ['y', '#62c35a']].forEach(([a, c]) => { if (gz.ends[a]) arrow(gz.sp, gz.ends[a], act === a ? '#fff3c4' : c, a === 'x' ? 'E' : a === 'z' ? 'N' : 'up'); });
        o2.fillStyle = act === 'free' ? '#fff3c4' : 'rgba(255,220,140,.9)'; o2.fillRect(gz.sp[0] - 6, gz.sp[1] - 6, 12, 12);
      } else if (tool === 'rotate') {
        const pts = ringPoints(gz);
        o2.strokeStyle = act === 'ring' ? '#fff3c4' : '#f2c14e'; o2.lineWidth = 3;
        o2.beginPath(); let first = true;
        for (const p of pts) { if (!p) { first = true; continue; } if (first) o2.moveTo(p[0], p[1]); else o2.lineTo(p[0], p[1]); first = false; }
        o2.stroke();
        if (act === 'ring' && ptr.deg != null) label(gz.sp[0] + 14, gz.sp[1] - 14, `${ptr.deg > 0 ? '+' : ''}${Math.round(ptr.deg)}°`);
      } else if (tool === 'scale' && gz.ends.x) {
        o2.strokeStyle = '#f2c14e'; o2.lineWidth = 2;
        o2.beginPath(); o2.moveTo(gz.sp[0], gz.sp[1]); o2.lineTo(gz.ends.x[0], gz.ends.x[1]); o2.stroke();
        o2.fillStyle = act === 'size' ? '#fff3c4' : '#f2c14e'; o2.fillRect(gz.ends.x[0] - 7, gz.ends.x[1] - 7, 14, 14); o2.fillRect(gz.sp[0] - 5, gz.sp[1] - 5, 10, 10);
        if (act === 'size' && ptr.f) label(gz.sp[0] + 14, gz.sp[1] - 14, `× ${ptr.f.toFixed(2)}`);
      }
    }
    // the box being dragged out
    if (ptr && ptr.kind === 'box') {
      o2.strokeStyle = '#f2c14e'; o2.fillStyle = 'rgba(242,193,78,.12)'; o2.lineWidth = 1;
      const x = Math.min(ptr.x, mouse.x), y = Math.min(ptr.y, mouse.y), w = Math.abs(mouse.x - ptr.x), h = Math.abs(mouse.y - ptr.y);
      o2.fillRect(x, y, w, h); o2.strokeRect(x + 0.5, y + 0.5, w, h);
    }
    // what the mouse is on
    if (hover >= 0 && !ptr && mouse.in) label(mouse.x + 14, mouse.y + 20, model(hover).name + (model(hover).loot ? '  · loot' : ''));
    // compass
    const rp = $('.m3-right'), tp = $('.m3-top'), rr = ov.getBoundingClientRect();
    const cx = (rp ? rp.getBoundingClientRect().left - rr.left : ov.clientWidth) - 40, cy = (tp ? tp.getBoundingClientRect().bottom - rr.top : 0) + 42;
    o2.fillStyle = 'rgba(21,25,16,.7)'; o2.beginPath(); o2.arc(cx, cy, 24, 0, Math.PI * 2); o2.fill();
    const a = -cam.yaw;
    o2.strokeStyle = '#e5533d'; o2.lineWidth = 3; o2.beginPath(); o2.moveTo(cx, cy); o2.lineTo(cx + Math.sin(a) * 18, cy - Math.cos(a) * 18); o2.stroke();
    o2.fillStyle = '#ece6d2'; o2.font = '600 12px Segoe UI, sans-serif'; o2.textAlign = 'center'; o2.textBaseline = 'middle';
    o2.fillText('N', cx + Math.sin(a) * 33, cy - Math.cos(a) * 33);
    o2.textAlign = 'left'; o2.textBaseline = 'alphabetic';
  }
  function label(x, y, text) {
    o2.font = '13px Segoe UI, sans-serif';
    const w = o2.measureText(text).width + 12;
    o2.fillStyle = 'rgba(21,25,16,.85)'; o2.fillRect(x, y - 15, w, 21);
    o2.fillStyle = '#ece6d2'; o2.fillText(text, x + 6, y);
  }
  function arrow(a, b, color, text) {
    o2.strokeStyle = color; o2.fillStyle = color; o2.lineWidth = 3;
    o2.beginPath(); o2.moveTo(a[0], a[1]); o2.lineTo(b[0], b[1]); o2.stroke();
    const ang = Math.atan2(b[1] - a[1], b[0] - a[0]);
    o2.beginPath(); o2.moveTo(b[0] + Math.cos(ang) * 10, b[1] + Math.sin(ang) * 10);
    o2.lineTo(b[0] + Math.cos(ang + 2.5) * 9, b[1] + Math.sin(ang + 2.5) * 9); o2.lineTo(b[0] + Math.cos(ang - 2.5) * 9, b[1] + Math.sin(ang - 2.5) * 9); o2.fill();
    o2.font = '600 11px Segoe UI, sans-serif'; o2.fillText(text, b[0] + Math.cos(ang) * 16 - 4, b[1] + Math.sin(ang) * 16 + 4);
  }
  function box2d(i) {
    const m = W.mat, k = i * 12, md = model(i);
    const hx = md.x / 2, hz = md.z / 2, y0 = -md.c, y1 = Math.max(md.h, 0.3) - md.c;
    const P = [];
    for (const [x, y, z] of [[-hx, y0, -hz], [hx, y0, -hz], [hx, y0, hz], [-hx, y0, hz], [-hx, y1, -hz], [hx, y1, -hz], [hx, y1, hz], [-hx, y1, hz]])
      P.push(project(m[k] * x + m[k + 3] * y + m[k + 6] * z + m[k + 9], m[k + 1] * x + m[k + 4] * y + m[k + 7] * z + m[k + 10], m[k + 2] * x + m[k + 5] * y + m[k + 8] * z + m[k + 11]));
    o2.beginPath();
    for (const [a, b] of [[0, 1], [1, 2], [2, 3], [3, 0], [4, 5], [5, 6], [6, 7], [7, 4], [0, 4], [1, 5], [2, 6], [3, 7]]) {
      if (!P[a] || !P[b]) continue;
      o2.moveTo(P[a][0], P[a][1]); o2.lineTo(P[b][0], P[b][1]);
    }
    o2.stroke();
  }
  function drawMinimap() {
    const mc = $('.m3-mini canvas');
    if (!mc) return;
    const g = mc.getContext('2d'), n = mc.width;
    if (groundImg) g.drawImage(groundImg, 0, 0, n, n); else { g.fillStyle = '#3a4528'; g.fillRect(0, 0, n, n); }
    const s = n / W.size, px = cam.x * s, py = n - cam.z * s;
    g.strokeStyle = 'rgba(242,193,78,.9)'; g.lineWidth = 1.5;
    const r = Math.max(6, S.dist * s);
    g.beginPath(); g.moveTo(px, py);
    g.arc(px, py, r, -Math.PI / 2 + cam.yaw - FOV * 0.8, -Math.PI / 2 + cam.yaw + FOV * 0.8);
    g.closePath(); g.stroke();
    g.fillStyle = '#e0702f'; g.beginPath(); g.arc(px, py, 4, 0, Math.PI * 2); g.fill();
    g.fillStyle = '#ffb066';
    let k = 0;
    for (const i of sel) { if (++k > 2000) break; g.fillRect(W.mat[i * 12 + 9] * s - 1, n - W.mat[i * 12 + 11] * s - 1, 3, 3); }
  }

  // ------------------------------------------------------------ panels
  function setTool(t) {
    tool = t;
    if (t !== 'place') { ghost = null; looseDirty = true; }
    if (t === 'place' && placeModel < 0) { S.tab = 'place'; say('Pick a model in the list on the left first.'); }
    if (t === 'trees' || t === 'ground') S.tab = 'brush';
    store();
    root.querySelectorAll('[data-m3tool]').forEach((b) => b.classList.toggle('on', b.dataset.m3tool === tool));
    cv.style.cursor = t === 'place' || t === 'trees' || t === 'ground' ? 'crosshair' : 'default';
    paintSide(); paintStatus(); dirty = true;
  }
  function counts() {
    const c = new Array(gl3.CATS.length).fill(0), per = new Map();
    for (let i = 0; i < W.n; i++) if (live(i)) { c[model(i).cat]++; per.set(W.mdl[i], (per.get(W.mdl[i]) || 0) + 1); }
    return { c, per };
  }
  function paintSide() {
    if (!root || !W) return;
    root.querySelectorAll('[data-m3tab]').forEach((b) => b.classList.toggle('on', b.dataset.m3tab === S.tab));
    const box = $('.m3-left .m3-body');
    if (S.tab === 'place') paintPalette(box);
    else if (S.tab === 'brush') box.innerHTML = brushHtml();
    else box.innerHTML = layersHtml();
    paintInspector();
    const sb = $('[data-m3="save"]');
    if (sb) { const u = unsavedCount(); sb.textContent = saving ? 'Saving…' : u ? 'Save' : 'Saved'; sb.classList.toggle('primary', !!u); sb.disabled = saving; }
    const ub = $('[data-m3="undo"]'), rb = $('[data-m3="redo"]');
    if (ub) { ub.disabled = hpos <= 0; ub.title = hpos > 0 ? 'Undo: ' + history[hpos - 1].label + ' (Ctrl+Z)' : 'Nothing to undo'; }
    if (rb) { rb.disabled = hpos >= history.length; rb.title = hpos < history.length ? 'Redo: ' + history[hpos].label + ' (Ctrl+Y)' : 'Nothing to redo'; }
    const sn = $('[data-m3="snap"]'); if (sn) sn.classList.toggle('on', S.snap);
  }
  function paintPalette(box) {
    if (!box.querySelector('.m3-search')) {
      box.innerHTML = `<input class="m3-search" type="search" placeholder="Search models: house, pine, wall…" aria-label="Search models" data-tip="Find a model by name or kind (house, pine, wall…), then click it and click the ground to place it.">
        <div class="m3-chips">${[[-1, 'All']].concat(gl3.CATS.map((c, i) => [i, c[1]])).map(([i, l]) => `<button class="small ghost" data-m3cat="${i}">${esc(l)}</button>`).join('')}</div>
        <div class="m3-list" role="listbox" aria-label="Models"></div>`;
      box.querySelector('.m3-search').value = paintPalette.q || '';
    }
    box.querySelectorAll('[data-m3cat]').forEach((b) => b.classList.toggle('on', +b.dataset.m3cat === S.cat));
    const q = (paintPalette.q || '').toLowerCase().trim();
    const per = stats ? stats.per : new Map();
    const list = W.models.map((m, i) => ({ m, i })).filter(({ m }) => m.known && (S.cat < 0 || m.cat === S.cat) && (!q || (m.p + ' ' + m.k).toLowerCase().includes(q)));
    list.sort((a, b) => (a.m.cat - b.m.cat) || a.m.name.localeCompare(b.m.name));
    box.querySelector('.m3-list').innerHTML = list.slice(0, 400).map(({ m, i }) => `<button class="m3-item${i === placeModel ? ' on' : ''}" data-m3model="${i}" role="option" aria-selected="${i === placeModel}" title="${esc(m.p)}">
        <span class="sw" style="background:${gl3.COLORS[m.k] || gl3.COLORS.other}"></span>
        <span class="nm">${esc(m.name)}${m.loot ? ' <span class="tag">loot</span>' : ''}</span>
        <small>${esc(m.k)} · ${m.x.toFixed(0)}×${m.z.toFixed(0)} m${per.get(i) ? ' · ' + per.get(i).toLocaleString() + ' on map' : ''}</small></button>`).join('')
      + (list.length > 400 ? `<p class="hint">${list.length - 400} more: search to find them.</p>` : '')
      + (!list.length ? '<p class="hint">No model matches. Measure DayZ\'s buildings on the map page to get all of them.</p>' : '');
  }
  function brushHtml() {
    const r = (id, label, min, max, step, val, unit) => `<label class="m3-range"><span>${label} <b>${val}${unit}</b></span><input type="range" data-m3k="${id}" min="${min}" max="${max}" step="${step}" value="${val}"></label>`;
    return `<h4>Brush</h4>
      ${r('brushR', 'Size', 2, 250, 1, S.brushR, ' m')}
      ${r('brushK', 'Strength', 0.05, 1, 0.05, S.brushK, '')}
      <p class="hint">Ctrl + mouse wheel changes the size.</p>
      <h4>Ground <button class="small ${tool === 'ground' ? 'on' : 'ghost'}" data-m3tool="ground">Use (T)</button></h4>
      <div class="m3-seg">${TERRAIN_MODES.map(([k, l]) => `<button class="small ${S.tmode === k ? 'on' : 'ghost'}" data-m3tmode="${k}">${l}</button>`).join('')}</div>
      <p class="hint">${({ raise: 'Hold the left button to raise the ground.', lower: 'Hold the left button to lower the ground (below 0 m is sea).', smooth: 'Smooths bumps and sharp edges.', flatten: 'Makes the ground as high as where you started.', restore: 'Puts back the ground as the map maker made it.' })[S.tmode]} Objects stay on the ground; roads don't bend, so keep the ground under them even.</p>
      <h4>Trees and rocks <button class="small ${tool === 'trees' ? 'on' : 'ghost'}" data-m3tool="trees">Use (B)</button></h4>
      <select data-m3k="tset" aria-label="What to paint">${TREE_SETS.map(([k, l]) => `<option value="${k}"${S.tset === k ? ' selected' : ''}>${l}</option>`).join('')}</select>
      ${r('spacing', 'Spacing', 3, 30, 1, S.spacing, ' m')}
      <label class="m3-check"><input type="checkbox" data-m3k="erase"${S.erase ? ' checked' : ''}> Erase (or hold Alt)</label>
      <p class="hint">Trees keep away from buildings, roads and each other, and don't grow on steep ground or in water. Strength is how full the forest is.</p>
      <h4>Placing</h4>
      <label class="m3-check"><input type="checkbox" data-m3k="randomTurn"${S.randomTurn ? ' checked' : ''}> Turn each placed object a random way</label>
      <label class="m3-check"><input type="checkbox" data-m3k="slope"${S.slope ? ' checked' : ''}> Tilt with the ground (not buildings)</label>`;
  }
  function layersHtml() {
    const c = stats ? stats.c : [];
    return `<h4>Layers</h4><p class="hint">Hide a kind of object, or lock it so clicks go through it.</p>
      <div class="m3-layers">${gl3.CATS.map(([, l], i) => `<div class="m3-layer"><span>${esc(l)} <small>${(c[i] || 0).toLocaleString()}</small></span>
        <button class="small ${S.hide & (1 << i) ? 'ghost' : 'on'}" data-m3hide="${i}" aria-pressed="${!(S.hide & (1 << i))}" title="Show or hide">${S.hide & (1 << i) ? 'Hidden' : 'Shown'}</button>
        <button class="small ${S.lock & (1 << i) ? 'on' : 'ghost'}" data-m3lock="${i}" aria-pressed="${!!(S.lock & (1 << i))}" title="Lock so it can't be selected">${S.lock & (1 << i) ? 'Locked' : 'Lock'}</button></div>`).join('')}</div>
      <h4>View</h4>
      <label class="m3-range"><span>Draw objects to <b>${S.dist} m</b></span><input type="range" data-m3k="dist" min="300" max="5000" step="100" value="${S.dist}"></label>
      <label class="m3-range"><span>Flying speed <b>${S.speed}×</b></span><input type="range" data-m3k="speed" min="0.25" max="4" step="0.25" value="${S.speed}"></label>
      <label>Light <select data-m3k="light">${Object.entries(gl3.LIGHTS).map(([k, l]) => `<option value="${k}"${S.light === k ? ' selected' : ''}>${l.name}</option>`).join('')}</select></label>
      <label class="m3-check"><input type="checkbox" data-m3k="shadows"${S.shadows ? ' checked' : ''}${R && !R.canShadow ? ' disabled' : ''}> Shadows from the sun</label>
      <label class="m3-check"><input type="checkbox" data-m3k="fog"${S.fog ? ' checked' : ''}> Haze in the distance</label>
      <label class="m3-check"><input type="checkbox" data-m3k="showChanged"${S.showChanged ? ' checked' : ''}> Show what I changed in blue</label>
      <label>Metre grid on the ground <select data-m3k="gridLines">${[[0, 'Off'], [1, '1 m'], [5, '5 m'], [10, '10 m'], [50, '50 m'], [100, '100 m']].map(([v, l]) => `<option value="${v}"${S.gridLines === v ? ' selected' : ''}>${l}</option>`).join('')}</select></label>
      <h4>Snapping</h4>
      <label>Move in steps of <select data-m3k="grid">${[0.1, 0.25, 0.5, 1, 2, 5, 10].map((v) => `<option value="${v}"${S.grid === v ? ' selected' : ''}>${v} m</option>`).join('')}</select></label>
      <label>Turn in steps of <select data-m3k="angle">${[1, 5, 15, 45, 90].map((v) => `<option value="${v}"${S.angle === v ? ' selected' : ''}>${v}°</option>`).join('')}</select></label>
      <p class="hint">Snapping is the magnet button at the top; hold Ctrl to do the opposite for a moment.</p>
      <h4>Start again</h4>
      <button class="small danger" data-m3="reset">Undo all my 3D changes…</button>
      <p class="hint">Puts the whole map back as the map maker made it (your changes are kept in a file in the map's editor folder).</p>`;
  }
  function paintInspector() {
    const box = $('.m3-insp');
    if (!box || !W) return;
    if (document.activeElement && box.contains(document.activeElement) && document.activeElement.tagName === 'INPUT') return;
    if (!sel.size) {
      const u = unsavedCount();
      box.innerHTML = `<h4>Nothing selected</h4>
        <p class="hint">Click an object, or drag a box over several. Right mouse button + W A S D flies, the wheel zooms to the mouse, the middle button pans, Alt + drag turns round.</p>
        <p class="hint">${(W.n - (stats ? 0 : 0)).toLocaleString()} objects on ${esc(W.title || W.name)}. ${u ? '<b>Not saved yet.</b>' : 'Everything is saved.'}</p>
        <button class="small ghost" data-m3="help">All keys and mouse buttons (F1)</button>`;
      return;
    }
    const btns = `<div class="m3-btns">
      <button class="small ghost" data-m3="ground" title="G">On the ground</button>
      <button class="small ghost" data-m3="level" title="L">Level the ground under it</button>
      <button class="small ghost" data-m3="frame" title="F">Show it</button>
      <button class="small ghost" data-m3="like">Select all like this</button>
      <button class="small ghost" data-m3="dup" title="Ctrl+D">Copy beside</button>
      ${placeModel >= 0 ? `<button class="small ghost" data-m3="swap" title="Replace with the model picked in the list">Make it a ${esc(W.models[placeModel].name)}</button>` : ''}
      <button class="small danger" data-m3="del" title="Delete">Delete</button></div>`;
    if (sel.size > 1) {
      const kinds = new Map();
      for (const i of sel) { const l = gl3.CATS[model(i).cat][1]; kinds.set(l, (kinds.get(l) || 0) + 1); }
      box.innerHTML = `<h4>${sel.size.toLocaleString()} selected</h4><p class="hint">${[...kinds].map(([k, n]) => `${n.toLocaleString()} ${esc(k.toLowerCase())}`).join(', ')}</p>
        <div class="row"><button class="small ghost" data-m3="turnL">Turn −${S.angle}°</button><button class="small ghost" data-m3="turnR">Turn +${S.angle}°</button></div>${btns}`;
      return;
    }
    const i = sel.values().next().value, m = model(i), t = W.mat.subarray(i * 12, i * 12 + 12), e = eulerOf(t);
    const above = t[10] - m.c * e.s - hAt(t[9], t[11]);
    const num = (k, label, v, d, dis) => `<label class="m3-num"><span>${label}</span><input type="number" step="any" data-m3f="${k}" value="${fmt(v, d)}"${dis ? ' disabled' : ''}></label>`;
    box.innerHTML = `<h4>${esc(m.name)}${m.loot ? ' <span class="tag">loot</span>' : ''}</h4>
      <p class="hint"><code>${esc(m.p)}</code><br>${esc(gl3.CATS[m.cat][1])} · ${W.org[i] >= 0 ? 'made by the map maker' : 'placed by you'}${W.flg[i] & F_CHANGED && W.org[i] >= 0 ? ', changed' : ''}</p>
      <div class="m3-grid">
        ${num('x', 'East (x)', t[9], 2)}${num('z', 'North (z)', t[11], 2)}${num('y', 'Height (y)', t[10], 2)}${num('above', 'Above ground', above, 2)}
        ${num('h', 'Heading °', e.h, 1)}${num('s', 'Size ×', e.s, 2, m.cat === 0)}${num('p', 'Pitch °', e.p, 1)}${num('r', 'Roll °', e.r, 1)}
      </div>${btns}`;
  }
  function inspectorChange(el) {
    if (sel.size !== 1) return;
    const i = sel.values().next().value, m = model(i), k = i * 12, v = parseFloat(el.value);
    if (!Number.isFinite(v)) return paintInspector();
    const t = W.mat.slice(k, k + 12), e = eulerOf(t);
    const c = begin('changed ' + m.name);
    touch(c, i);
    let n = null;
    switch (el.dataset.m3f) {
      case 'x': case 'z': {
        const x = el.dataset.m3f === 'x' ? clamp(v, 0, W.size) : t[9], z = el.dataset.m3f === 'z' ? clamp(v, 0, W.size) : t[11];
        n = t; n[10] += hAt(x, z) - hAt(t[9], t[11]); n[9] = x; n[11] = z; break;
      }
      case 'y': n = t; n[10] = v; break;
      case 'above': n = t; n[10] = hAt(t[9], t[11]) + m.c * e.s + v; break;
      case 'h': n = fromEuler(v, e.p, e.r, e.s, t[9], t[10], t[11]); break;
      case 'p': n = fromEuler(e.h, clamp(v, -89, 89), e.r, e.s, t[9], t[10], t[11]); break;
      case 'r': n = fromEuler(e.h, e.p, clamp(v, -180, 180), e.s, t[9], t[10], t[11]); break;
      case 's': { const s = clamp(v, 0.05, 20); n = fromEuler(e.h, e.p, e.r, s, t[9], t[10] - m.c * e.s + m.c * s, t[11]); break; }
    }
    if (n) { W.mat.set(n, k); W.flg[i] |= F_CHANGED; refresh(i); }
    end(c);
    paintInspector();
  }
  function swapSel() {
    if (placeModel < 0 || !sel.size) return;
    const nm = W.models[placeModel];
    const c = begin('replaced with ' + nm.name);
    for (const i of sel) {
      touch(c, i);
      const k = i * 12, s = Math.hypot(W.mat[k + 3], W.mat[k + 4], W.mat[k + 5]), om = model(i);
      W.mat[k + 10] += (nm.c - om.c) * s;
      if (nm.cat === 0 && Math.abs(s - 1) > 1e-3) { const e = eulerOf(W.mat.subarray(k, k + 12)); W.mat.set(fromEuler(e.h, e.p, e.r, 1, W.mat[k + 9], W.mat[k + 10] - nm.c * s + nm.c, W.mat[k + 11]), k); }
      W.mdl[i] = placeModel; W.flg[i] |= F_CHANGED; refresh(i);
    }
    end(c);
    stats = counts();
  }
  function paintStatus() {
    const el = $('.m3-status');
    if (!el || !W) return;
    const u = unsavedCount(), tl = TOOLS.find((t) => t[0] === tool);
    el.innerHTML = `<span>${hit ? `x ${fmt(hit[0], 1)} · z ${fmt(hit[2], 1)} · ground ${fmt(hit[1], 1)} m` : '&nbsp;'}</span>
      <span>${sel.size ? sel.size.toLocaleString() + ' selected' : ''}</span>
      <span>${walk ? 'walking' : 'flying'} ${fmt(cam.y - hAt(cam.x, cam.z), 0)} m up</span>
      <span class="${u ? 'warn' : ''}">${u ? 'not saved' : 'saved'}</span>
      <span>${fps} fps</span>
      <span class="m3-tip">${esc(tl ? tl[3] : '')}</span>`;
  }
  function toggleHelp(show) {
    const h = $('.m3-help');
    h.hidden = show == null ? !h.hidden : !show;
  }
  function helpHtml() {
    const row = (k, t) => `<tr><th>${k}</th><td>${t}</td></tr>`;
    return `<div class="m3-helpbox" role="dialog" aria-label="Keys and mouse buttons"><h3>The 3D editor</h3>
      <p class="hint">Like Bohemia's Buldozer (Terrain Builder's 3D view), but inside DayZ AIO, with handles, a model list, brushes and undo for everything. Changes go into the map's files when you click Save; pack the map again to have them in DayZ.</p>
      <div class="m3-cols"><table>
        <tr><td colspan="2"><b>Looking round</b></td></tr>
        ${row('Right button + drag', 'look round')}${row('Right button + W A S D', 'fly (Q down, E up, Shift faster)')}
        ${row('Arrow keys', 'fly without the mouse')}${row('Mouse wheel', 'zoom to where the mouse is')}
        ${row('Middle button + drag', 'pan')}${row('Alt + left drag', 'turn round the selection or the middle of the view')}
        ${row('F', 'show the selection')}${row('Home', 'the whole map')}${row('V', 'walk on the ground / fly')}
      </table><table>
        <tr><td colspan="2"><b>Changing things</b></td></tr>
        ${row('Q W E R', 'select, move, turn, size')}${row('P B T', 'place, trees, ground')}
        ${row('Click, Shift / Ctrl + click', 'select, add, add or remove')}${row('Drag', 'select everything in a box')}
        ${row('Drag a selected object', 'move it over the ground (Alt: up and down)')}${row('[ ]', 'turn by the snap step (Shift: 90°)')}
        ${row('G / L', 'put on the ground / level the ground under it')}${row('Delete', 'delete')}
        ${row('Ctrl+C, Ctrl+V, Ctrl+D', 'copy, paste at the mouse, copy beside')}${row('Ctrl+Z, Ctrl+Y', 'undo, redo')}
        ${row('Ctrl (held)', 'snapping off (or on) while held')}${row('Ctrl+S', 'save')}${row('Esc', 'stop, or select nothing')}
      </table></div>
      <p class="hint">Blue objects are ones you changed (Layers can turn that off). Buildings keep their real size, and their loot spots and infected move with them when you save.</p>
      <div class="row"><button class="primary" data-m3="helpclose">Got it</button></div></div>`;
  }

  // ------------------------------------------------------------ open, save, close
  function shell() {
    const el = document.createElement('div');
    el.className = 'm3';
    el.setAttribute('role', 'dialog'); el.setAttribute('aria-label', '3D editor');
    el.innerHTML = `<canvas class="m3-gl" tabindex="0" aria-label="The map in 3D"></canvas><canvas class="m3-ov" aria-hidden="true"></canvas>
      <header class="m3-top">
        <div class="m3-title"><b>3D editor</b> <span></span></div>
        <div class="m3-tools" role="toolbar" aria-label="Tools">${TOOLS.map(([k, l, key, tip]) => `<button class="small" data-m3tool="${k}" title="${esc(tip)} (${key})">${l} <kbd>${key}</kbd></button>`).join('')}</div>
        <div class="m3-tools"><button class="small" data-m3="snap" title="Snap to the grid and angle steps (hold Ctrl to switch for a moment)">Snap</button>
          <button class="small ghost" data-m3="undo">Undo</button><button class="small ghost" data-m3="redo">Redo</button></div>
        <div class="m3-grow"></div>
        <button class="small ghost" data-m3="help" title="Keys and mouse buttons (F1)">Help</button>
        <button class="small" data-m3="save" title="Save into the map's files (Ctrl+S)">Save</button>
        <button class="small ghost" data-m3="close" title="Close the 3D editor">Close</button>
      </header>
      <aside class="m3-left"><div class="m3-tabs" role="tablist"><button data-m3tab="place" role="tab">Models</button><button data-m3tab="brush" role="tab">Brushes</button><button data-m3tab="layers" role="tab">View</button></div><div class="m3-body"></div></aside>
      <aside class="m3-right"><div class="m3-insp"></div><div class="m3-mini"><canvas width="200" height="200" aria-label="Map overview: click to go there"></canvas></div></aside>
      <footer class="m3-status" aria-live="off"></footer>
      <div class="m3-load" role="status">Opening the map in 3D…</div>
      <div class="m3-help" hidden>${helpHtml()}</div>`;
    return el;
  }
  function bind() {
    cv.addEventListener('pointerdown', onDown);
    cv.addEventListener('pointermove', onMove);
    cv.addEventListener('pointerup', onUp);
    cv.addEventListener('pointercancel', onUp);
    cv.addEventListener('pointerleave', () => { mouse.in = false; if (hover >= 0) { const o = hover; hover = -1; refresh(o); } ghost = null; looseDirty = true; dirty = true; });
    cv.addEventListener('wheel', onWheel, { passive: false });
    cv.addEventListener('contextmenu', (e) => e.preventDefault());
    cv.addEventListener('auxclick', (e) => e.preventDefault());
    root.addEventListener('click', (e) => {
      const b = e.target.closest('[data-m3],[data-m3tool],[data-m3tab],[data-m3cat],[data-m3model],[data-m3tmode],[data-m3hide],[data-m3lock]');
      if (!b || b.disabled) return;
      const d = b.dataset;
      if (d.m3tool) return setTool(d.m3tool);
      if (d.m3tab) { S.tab = d.m3tab; store(); return paintSide(); }
      if (d.m3cat) { S.cat = +d.m3cat; store(); return paintSide(); }
      if (d.m3model) return choose(+d.m3model);
      if (d.m3tmode) { S.tmode = d.m3tmode; store(); if (tool !== 'ground') setTool('ground'); return paintSide(); }
      if (d.m3hide) { S.hide ^= 1 << +d.m3hide; store(); dirty = true; return paintSide(); }
      if (d.m3lock) { S.lock ^= 1 << +d.m3lock; store(); return paintSide(); }
      const a = ACT[d.m3];
      if (a) a();
    });
    root.addEventListener('input', (e) => {
      const el = e.target;
      if (el.classList.contains('m3-search')) { paintPalette.q = el.value; paintPalette($('.m3-left .m3-body')); return; }
      const k = el.dataset.m3k;
      if (!k) return;
      if (el.type === 'checkbox') S[k] = el.checked;
      else if (el.tagName === 'SELECT') S[k] = k === 'tset' || k === 'light' ? el.value : +el.value;
      else S[k] = +el.value;
      store(); dirty = true;
      if (el.type === 'range') { const b = el.parentElement.querySelector('b'); if (b) b.textContent = S[k] + (k === 'speed' ? '×' : k === 'brushK' ? '' : ' m'); }
    });
    root.addEventListener('change', (e) => { if (e.target.dataset.m3f) inspectorChange(e.target); });
    const mini = $('.m3-mini canvas');
    const jump = (e) => {
      const r = mini.getBoundingClientRect(), x = (e.clientX - r.left) / r.width * W.size, z = (1 - (e.clientY - r.top) / r.height) * W.size;
      const alt = cam.y - hAt(cam.x, cam.z), back = cam.pitch < -0.1 ? alt / Math.tan(-cam.pitch) : 0;
      cam.x = x - Math.sin(cam.yaw) * back; cam.z = z - Math.cos(cam.yaw) * back; cam.y = hAt(cam.x, cam.z) + alt;
      keepCamera(); dirty = true;
    };
    mini.addEventListener('pointerdown', (e) => { jump(e); mini.setPointerCapture(e.pointerId); mini.onpointermove = jump; });
    mini.addEventListener('pointerup', () => { mini.onpointermove = null; });
    window.addEventListener('keydown', onKey, true);
    window.addEventListener('keyup', onKeyUp, true);
    window.addEventListener('blur', clearKeys);
  }
  function clearKeys() { keys.clear(); }
  function unbind() {
    window.removeEventListener('keydown', onKey, true);
    window.removeEventListener('keyup', onKeyUp, true);
    window.removeEventListener('blur', clearKeys);
  }
  const ACT = {
    save: () => save(), close: () => close(), undo, redo, help: () => toggleHelp(), helpclose: () => toggleHelp(false),
    snap: () => { S.snap = !S.snap; store(); paintSide(); say(S.snap ? `Snapping on: ${S.grid} m and ${S.angle}° steps.` : 'Snapping off.'); },
    ground: snapGround, level: levelGround, frame: frameSelection, like: selectLike, dup: duplicate, del: delSel, swap: swapSel,
    turnL: () => turnSel(-S.angle), turnR: () => turnSel(S.angle),
    reset: async () => {
      if (!W || saving) return;
      if (!(await ctx.ask(`Undo all your 3D changes to ${W.name}? The whole map goes back to how the map maker made it, also what you saved before. (Your changes are kept in a file in the map's editor folder.)`))) return;
      if (!W || saving) return;
      saving = true; paintSide();
      let r;
      try { r = await ctx.call('realmap.reset3d', { name: W.name }); }
      catch (e) { saving = false; paintSide(); say(e.message); return; }
      (r.log || []).forEach((l) => ctx.notify && ctx.notify(l));
      if (ctx.onSaved) ctx.onSaved(r.map);
      const name = W.name;
      history = []; hpos = 0; savedPos = 0; saving = false;
      try { if (await openMap(name)) say('The map is back as the map maker made it.'); }
      catch (e) { loadFailed(e, openSeq); }
    },
  };

  /** What the page sends when it saves (MapEditor.FromPage): everything changed, by the map maker's object numbers. */
  function payload() {
    const removed = Array.from(W.removed), ci = [], cm = [], ct = [], ai = [], am = [], at = [], order = [];
    for (let i = 0; i < W.n; i++) {
      const o = W.org[i], f = W.flg[i];
      if (f & F_DELETED) { if (o >= 0) removed.push(o); continue; }
      if (o >= 0) { if (f & F_CHANGED) { ci.push(o); cm.push(W.mdl[i]); for (let k = 0; k < 12; k++) ct.push(W.mat[i * 12 + k]); } }
      else { ai.push(o === NEW ? 0 : -o); am.push(W.mdl[i]); for (let k = 0; k < 12; k++) at.push(W.mat[i * 12 + k]); order.push(i); }
    }
    // changed ground: blocks of 32 × 32 heights where it isn't as made (NaN where it is)
    const B = 32, nb = Math.ceil(W.grid / B), blocks = [], data = [];
    for (let by = 0; by < nb; by++) for (let bx = 0; bx < nb; bx++) {
      let any = false;
      for (let r = by * B; r < Math.min(W.grid, by * B + B) && !any; r++) for (let c = bx * B; c < Math.min(W.grid, bx * B + B); c++) if (Math.abs(W.H[r * W.grid + c] - W.G[r * W.grid + c]) > 1e-4) { any = true; break; }
      if (!any) continue;
      blocks.push(bx, by);
      const v = new Float32Array(B * B).fill(NaN);
      for (let r = 0; r < B; r++) for (let c = 0; c < B; c++) {
        const gr = by * B + r, gc = bx * B + c;
        if (gr < W.grid && gc < W.grid && Math.abs(W.H[gr * W.grid + gc] - W.G[gr * W.grid + gc]) > 1e-4) v[r * B + c] = W.H[gr * W.grid + gc];
      }
      data.push(v);
    }
    const flat = new Float32Array(data.length * B * B);
    data.forEach((v, k) => flat.set(v, k * B * B));
    return {
      args: {
        name: W.name, models: W.models.map((m) => m.p), removed: b64(new Int32Array(removed)),
        changed: { i: b64(new Int32Array(ci)), m: b64(new Int32Array(cm)), t: b64(new Float32Array(ct)) },
        added: { id: b64(new Int32Array(ai)), m: b64(new Int32Array(am)), t: b64(new Float32Array(at)) },
        terrain: { block: B, blocks: b64(new Int32Array(blocks)), data: b64(flat) },
      },
      order,
    };
  }
  async function save() {
    if (!W || saving || ptr) return;
    const { args, order } = payload();
    saving = true; paintSide();
    const at = hpos;
    try {
      const r = await ctx.call('realmap.save3d', args);
      (r.addedIds || []).forEach((id, k) => { if (order[k] != null) W.org[order[k]] = -id; });
      savedPos = at;
      say(`Saved (${r.changes}). Pack the map again to have the changes in DayZ.`);
      (r.log || []).forEach((l) => ctx.notify && ctx.notify(l));
      if (ctx.onSaved && r.map) ctx.onSaved(r.map);
    } catch (e) {
      say('Not saved: ' + e.message);
      if (ctx.notify) ctx.notify('3D editor: not saved: ' + e.message, 'e');
    } finally { saving = false; paintSide(); paintStatus(); }
  }

  /** Loads a map into the open editor. False when the editor was closed (or opened again) before it had loaded. */
  async function openMap(name) {
    const my = openSeq, gone = () => my !== openSeq || !root;
    $('.m3-load').hidden = false;
    $('.m3-load').textContent = `Opening ${name} in 3D…`;
    const info = await ctx.call('realmap.edit3d', { name });
    if (gone()) return false;
    $('.m3-load').textContent = 'Loading the objects and the ground…';
    let res;
    try { res = await fetch(info.world, { cache: 'no-store' }); } catch (e) {
      throw new Error('The app couldn\'t hand the map\'s 3D file (world.bin) to this page (' + e.message + '). Close the app, open it again and try once more.');
    }
    if (!res.ok) throw new Error('The map\'s 3D file could not be read (' + res.status + ').');
    const buf = await res.arrayBuffer();
    let ground = null;
    if (info.ground) {
      const g = await fetch(info.ground.url, { cache: 'no-store' }).catch(() => null); // without it, plain ground colours
      if (g && g.ok) ground = new Uint8Array(await g.arrayBuffer());
      if (ground && ground.length !== info.ground.n * info.ground.n * 3) ground = null;
    }
    if (gone()) return false;
    const models = info.models.map((m) => Object.assign({}, m, {
      shape: gl3.shapeOf(m.k), cat: gl3.catOf(m.k), name: m.p.split('\\').pop().replace(/\.p3d$/i, ''),
    }));
    W = parseWorld(buf, models);
    W.name = info.name; W.title = info.title;
    sel = new Set(); hover = -1; ghost = null; placeModel = -1; history = []; hpos = 0; savedPos = 0;
    R.setWorld({ grid: W.grid, cell: W.cell, size: W.size, H: W.H });
    R.setGround(ground, info.ground ? info.ground.n : 0);
    R.setModels(models);
    bake();
    stats = counts();
    groundImg = null;
    if (ground) {
      const n = info.ground.n, m = 200, cnv = document.createElement('canvas');
      cnv.width = m; cnv.height = m;
      const g2 = cnv.getContext('2d'), img = g2.createImageData(m, m);
      for (let y = 0; y < m; y++) for (let x = 0; x < m; x++) {
        const s = (Math.floor(y * n / m) * n + Math.floor(x * n / m)) * 3, d = (y * m + x) * 4;
        img.data[d] = ground[s]; img.data[d + 1] = ground[s + 1]; img.data[d + 2] = ground[s + 2]; img.data[d + 3] = 255;
      }
      g2.putImageData(img, 0, 0);
      groundImg = cnv;
    }
    $('.m3-title span').textContent = `${info.title || info.name} · @${info.name} · ${(info.size / 1000).toFixed(1)} km · ${W.n.toLocaleString()} objects`;
    home();
    $('.m3-load').hidden = true;
    (info.notes || []).forEach((n) => ctx.notify && ctx.notify(n, 'w'));
    if (info.changes && info.changes !== 'none') say(`Your saved 3D changes are on the map (${info.changes}).`);
    if (!localStorage.getItem(STORE + '.seen')) { localStorage.setItem(STORE + '.seen', '1'); toggleHelp(true); }
    paintSide(); paintStatus(); dirty = true;
    return true;
  }
  /** A map that couldn't be loaded: the reason, and a way out (nothing when the editor was closed meanwhile). */
  function loadFailed(e, my) {
    if (my !== openSeq || !root) return;
    W = null;
    const el = $('.m3-load');
    el.hidden = false;
    el.innerHTML = `${esc(e.message)} <button class="small" data-m3="close">Close</button>`;
  }

  /** Opens a made map in the 3D editor. c: { call, ask, toast, notify, onSaved(map) }. */
  async function open(name, c) {
    if (root) return;
    ctx = c;
    root = shell();
    document.body.appendChild(root);
    document.body.classList.add('m3-open');
    cv = $('.m3-gl'); ov = $('.m3-ov'); o2 = ov.getContext('2d');
    gl3 = window.DZ3DGL;
    try { R = gl3 && gl3.create(cv); } catch (e) { R = null; console.error(e); }
    if (!R) { $('.m3-load').innerHTML = 'The 3D editor needs WebGL 2, which this PC\'s graphics don\'t offer. Updating the graphics driver usually helps. <button class="small" data-m3="close">Close</button>'; bindClose(); return; }
    bind();
    running = true;
    raf = requestAnimationFrame(frame);
    setTool('select');
    const my = openSeq;
    try { await openMap(name); }
    catch (e) { loadFailed(e, my); }
  }
  function bindClose() { root.addEventListener('click', (e) => { if (e.target.closest('[data-m3="close"]')) close(true); }); }
  async function close(force) {
    if (!root) return;
    if (saving) { say('Wait for the map to be saved, then close the 3D editor.'); return; }
    if (!force && W && unsavedCount() && !(await ctx.ask('Close the 3D editor without saving? Your changes since the last save are lost.'))) return;
    if (!root || saving) return;
    openSeq++;
    running = false; cancelAnimationFrame(raf); clearTimeout(bakeTimer);
    unbind();
    const gl = R && R.gl;
    if (gl) { const ext = gl.getExtension('WEBGL_lose_context'); if (ext) ext.loseContext(); }
    root.remove(); root = null; R = null; W = null; ptr = null; keys.clear(); sel = new Set();
    document.body.classList.remove('m3-open');
  }
  /** What isn't saved, for the warning when the app closes ('' when nothing). */
  const unsaved = () => (W && root && unsavedCount() ? `your 3D changes to ${W.name}` : '');

  window.DZMap3D = {
    open, close, unsaved, isOpen: () => !!root,
    // for the tests
    _t: {
      upright, fromEuler, eulerOf, turnAxes, b64, payload: () => payload().args, act: ACT, setTool, choose,
      state: () => ({ W, sel, tool, cam, history, hpos, savedPos, unsaved: unsavedCount() }),
      project: (x, y, z) => (view ? project(x, y, z) : null), redraw: () => { dirty = true; }, hAt: (x, z) => hAt(x, z),
    },
  };
})();
