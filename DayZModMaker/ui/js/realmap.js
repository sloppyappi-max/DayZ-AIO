// Real-world map page: a globe to pick a place, the options, and the steps that make it a DayZ map.
// The desktop app does the work (realmap.* commands); this page only shows it.
(function () {
  'use strict';
  const STORE = 'dzmm.realmap.v1';
  const D = Math.PI / 180, EARTH_R = 6371008.8;
  const SIZES = [2560, 5120, 7680, 10240, 15360, 20480];
  const SIZE_TEXT = {
    2560: ['2.5 km', 'A village and its fields. Quick to make and to pack.'],
    5120: ['5 km', 'A small town and the land around it. A good first map.'],
    7680: ['7.5 km', 'A town with villages around it.'],
    10240: ['10 km', 'A whole valley or a city district. Takes a while to make and pack.'],
    15360: ['15 km', 'As big as Chernarus. Making and packing take a long time.'],
    20480: ['20 km', 'Bigger than Chernarus. Needs a fast PC, lots of disk space and patience.'],
  };
  const PARTS = [
    ['roads', 'Roads', 'Asphalt, gravel and dirt roads, with junctions and bridges.'],
    ['trails', 'Trails and paths', 'Footpaths and tracks through fields and woods.'],
    ['buildings', 'Buildings', 'DayZ buildings in the real ones\' places, turned the same way.'],
    ['forests', 'Forests and trees', 'Real woods and tree rows, made of DayZ trees and bushes.'],
    ['water', 'Rivers, lakes and sea', 'Water surfaces, river beds and the coast.'],
    ['walls', 'Walls and fences', 'Real fences, walls and hedges.'],
    ['power', 'Power lines', 'Poles along the real power lines.'],
  ];
  const NAVMESH_WIKI = 'https://community.bistudio.com/wiki/DayZ:Generating_navigation_mesh';

  // ------------------------------------------------------------ state
  const S = Object.assign({
    place: null, name: 'RealMap', title: '', nameEdited: false, size: 5120, highDetail: false,
    heightScale: 1, trees: 1, seed: 1, roads: true, trails: true, buildings: true, forests: true, water: true, walls: true, power: true,
    view: { lon: 10, lat: 30, zoom: 1 },
    lootBrush: 1, lootSize: 6, lootMode: 'brush', lootView: 'tiers',
  }, loadState());
  let ctx = null, root = null, cv = null, raf = 0, ro = null;
  let st = null;          // what the desktop app says: folders, tools, scan, maps, busy
  let results = [];       // search results
  let job = null;         // { job, fraction, text } while something runs
  let opened = null;      // the map shown below (realmap.open result)
  let peek = null;        // { lat, lon, size, image, lowest, highest, sea }
  let peekImg = null;
  let log = [];
  let hover = null;
  let fly = null;
  let saveTimer = 0;

  function loadState() { try { return JSON.parse(localStorage.getItem(STORE) || '{}'); } catch (e) { return {}; } }
  function save() {
    const keep = Object.assign({}, S);
    try { localStorage.setItem(STORE, JSON.stringify(keep)); } catch (e) { /* ignore */ }
  }
  const esc = (s) => String(s ?? '').replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
  const $ = (s) => (root ? root.querySelector(s) : null);
  const km = (m) => SIZE_TEXT[m] ? SIZE_TEXT[m][0] : (m / 1000) + ' km';
  const fmtLL = (lat, lon) => `${Math.abs(lat).toFixed(5)}° ${lat >= 0 ? 'N' : 'S'}, ${Math.abs(lon).toFixed(5)}° ${lon >= 0 ? 'E' : 'W'}`;

  // a world name for DayZ from a place name: letters, digits and _, starting with a letter
  function nameFrom(label) {
    const first = String(label || '').split(',')[0];
    const plain = first.normalize('NFD').replace(/[\u0300-\u036f]/g, '').replace(/ß/g, 'ss').replace(/[øØ]/g, 'o').replace(/[æÆ]/g, 'ae').replace(/[łŁ]/g, 'l');
    let n = plain.split(/[^A-Za-z0-9]+/).filter(Boolean).map((w) => w[0].toUpperCase() + w.slice(1)).join('');
    if (!n) return 'RealMap';
    if (!/^[A-Za-z]/.test(n)) n = 'Map' + n;
    n = n.slice(0, 32);
    return /^[A-Za-z][A-Za-z0-9_]{0,31}$/.test(n) && !/^(dz|bin|core|temp|scripts|a3|ca|mods|missions)$/i.test(n) ? n : 'RealMap';
  }
  const validName = (n) => /^[A-Za-z][A-Za-z0-9_]{0,31}$/.test(n) && !/^(dz|bin|core|temp|scripts|a3|ca|mods|missions)$/i.test(n);

  // ------------------------------------------------------------ globe data (Natural Earth, delta-encoded)
  let LAND = null, BORDERS = null;
  function decode(list, q) {
    return list.map((a) => {
      const p = new Float32Array(a.length);
      let x = 0, y = 0, minX = 999, maxX = -999, minY = 999, maxY = -999;
      for (let i = 0; i < a.length; i += 2) {
        x += a[i]; y += a[i + 1];
        const lon = x * q, lat = y * q;
        p[i] = lon; p[i + 1] = lat;
        if (lon < minX) minX = lon; if (lon > maxX) maxX = lon; if (lat < minY) minY = lat; if (lat > maxY) maxY = lat;
      }
      // a circle around the ring (for skipping what is out of view)
      const cl = (minX + maxX) / 2, cp = (minY + maxY) / 2;
      let r = 0;
      for (let i = 0; i < p.length; i += 2) r = Math.max(r, angle(cp, cl, p[i + 1], p[i]));
      return { p, cl, cp, r };
    });
  }
  function angle(lat1, lon1, lat2, lon2) {
    const a = Math.sin(lat1 * D) * Math.sin(lat2 * D) + Math.cos(lat1 * D) * Math.cos(lat2 * D) * Math.cos((lon2 - lon1) * D);
    return Math.acos(Math.max(-1, Math.min(1, a))) / D;
  }
  function earth() {
    if (LAND || !window.EARTH) return;
    LAND = decode(window.EARTH.land, window.EARTH.q);
    BORDERS = decode(window.EARTH.borders, window.EARTH.q);
  }

  // ------------------------------------------------------------ projection (orthographic)
  const V = { w: 0, h: 0, cx: 0, cy: 0, R: 1, sp: 0, cp: 1, lam: 0 };
  function setView() {
    const v = S.view;
    V.R = Math.min(V.w, V.h) * 0.44 * v.zoom;
    V.cx = V.w / 2; V.cy = V.h / 2;
    V.sp = Math.sin(v.lat * D); V.cp = Math.cos(v.lat * D); V.lam = v.lon;
  }
  // [x, y, visible (cos of the distance from the centre)]
  function proj(lon, lat) {
    const l = (lon - V.lam) * D, p = lat * D;
    const cp = Math.cos(p), sp = Math.sin(p), cl = Math.cos(l);
    const c = V.sp * sp + V.cp * cp * cl;
    return [V.cx + V.R * cp * Math.sin(l), V.cy - V.R * (V.cp * sp - V.sp * cp * cl), c];
  }
  function unproj(px, py) {
    const x = (px - V.cx) / V.R, y = (V.cy - py) / V.R, rho = Math.hypot(x, y);
    if (rho > 1) return null;
    const c = Math.asin(rho), sc = Math.sin(c), cc = Math.cos(c);
    const lat = rho < 1e-12 ? S.view.lat : Math.asin(cc * V.sp + (y * sc * V.cp) / rho) / D;
    let lon = V.lam + Math.atan2(x * sc, rho * cc * V.cp - y * sc * V.sp) / D;
    lon = ((lon + 540) % 360) - 180;
    return { lat, lon };
  }
  // metres east/north of a place to latitude and longitude (fine for a map-sized square)
  function offset(lat, lon, east, north) {
    return { lat: lat + north / 111320, lon: lon + east / (111320 * Math.max(0.05, Math.cos(lat * D))) };
  }

  // ------------------------------------------------------------ drawing
  function draw() {
    raf = 0;
    if (!cv || !cv.isConnected) return;
    const dpr = window.devicePixelRatio || 1;
    const w = cv.clientWidth, h = cv.clientHeight;
    if (cv.width !== Math.round(w * dpr) || cv.height !== Math.round(h * dpr)) { cv.width = Math.round(w * dpr); cv.height = Math.round(h * dpr); }
    const g = cv.getContext('2d');
    g.setTransform(dpr, 0, 0, dpr, 0, 0);
    V.w = w; V.h = h; setView();
    g.clearRect(0, 0, w, h);
    earth();
    const R = V.R, cx = V.cx, cy = V.cy;
    // air around the globe
    if (R < Math.max(w, h) * 1.5) {
      const halo = g.createRadialGradient(cx, cy, R * 0.98, cx, cy, R * 1.12);
      halo.addColorStop(0, 'rgba(200,185,138,0.22)'); halo.addColorStop(1, 'rgba(200,185,138,0)');
      g.fillStyle = halo; g.beginPath(); g.arc(cx, cy, R * 1.12, 0, Math.PI * 2); g.fill();
    }
    // sea
    g.save();
    g.beginPath(); g.arc(cx, cy, R, 0, Math.PI * 2); g.clip();
    const sea = g.createRadialGradient(cx - R * 0.35, cy - R * 0.35, R * 0.1, cx, cy, R);
    sea.addColorStop(0, '#2c4a5c'); sea.addColorStop(1, '#16252f');
    g.fillStyle = sea; g.fillRect(0, 0, w, h);
    // what can be seen from here (degrees from the centre), to skip the rest
    const reach = Math.min(90, Math.asin(Math.min(1, Math.hypot(w, h) / 2 / R)) / D + 2);
    const ring = (r, close) => {
      if (angle(S.view.lat, S.view.lon, r.cp, r.cl) > reach + r.r) return false;
      const p = r.p;
      for (let i = 0; i < p.length; i += 2) {
        let [x, y, c] = proj(p[i], p[i + 1]);
        if (c < 0) { // behind the globe: onto its edge
          const dx = x - cx, dy = y - cy, l = Math.hypot(dx, dy) || 1;
          x = cx + (dx / l) * R; y = cy + (dy / l) * R;
        }
        if (i === 0) g.moveTo(x, y); else g.lineTo(x, y);
      }
      if (close) g.closePath();
      return true;
    };
    if (LAND) {
      g.beginPath();
      for (const r of LAND) ring(r, true);
      g.fillStyle = '#5b6b3a'; g.fill('evenodd');
      g.lineWidth = 0.8; g.strokeStyle = 'rgba(200,185,138,0.55)'; g.stroke();
      // borders: only the parts in front
      g.beginPath();
      for (const r of BORDERS) {
        if (angle(S.view.lat, S.view.lon, r.cp, r.cl) > reach + r.r) continue;
        const p = r.p;
        let on = false;
        for (let i = 0; i < p.length; i += 2) {
          const [x, y, c] = proj(p[i], p[i + 1]);
          if (c > 0) { if (on) g.lineTo(x, y); else g.moveTo(x, y); on = true; } else on = false;
        }
      }
      g.lineWidth = 0.7; g.strokeStyle = 'rgba(236,230,210,0.35)'; g.stroke();
    }
    // lines of latitude and longitude
    if (S.view.zoom < 40) {
      g.beginPath();
      const stepG = S.view.zoom > 8 ? 5 : 15;
      for (let lon = -180; lon < 180; lon += stepG) line(g, (t) => [lon, -85 + 170 * t]);
      for (let lat = -75; lat <= 75; lat += stepG) line(g, (t) => [-180 + 360 * t, lat]);
      g.lineWidth = 0.5; g.strokeStyle = 'rgba(236,230,210,0.08)'; g.stroke();
    }
    // the look at the real heights, on its square
    if (peekImg && peek && S.place && peek.lat === S.place.lat && peek.lon === S.place.lon && peek.size === S.size) drawPeek(g);
    // shade towards the edge: a round globe
    const sh = g.createRadialGradient(cx - R * 0.3, cy - R * 0.3, R * 0.2, cx, cy, R * 1.02);
    sh.addColorStop(0, 'rgba(255,255,240,0.06)'); sh.addColorStop(0.7, 'rgba(0,0,0,0)'); sh.addColorStop(1, 'rgba(0,0,0,0.45)');
    g.fillStyle = sh; g.fillRect(0, 0, w, h);
    g.restore();
    labels(g);
    // the map's square
    if (S.place) square(g);
  }
  function line(g, f) {
    let on = false;
    for (let i = 0; i <= 72; i++) {
      const [lon, lat] = f(i / 72);
      const [x, y, c] = proj(lon, lat);
      if (c > 0) { if (on) g.lineTo(x, y); else g.moveTo(x, y); on = true; } else on = false;
    }
  }
  function corners() {
    const half = S.size / 2, p = S.place;
    return [offset(p.lat, p.lon, -half, half), offset(p.lat, p.lon, half, half), offset(p.lat, p.lon, half, -half), offset(p.lat, p.lon, -half, -half)];
  }
  function square(g) {
    const p = S.place;
    const [x, y, c] = proj(p.lon, p.lat);
    if (c <= 0) return;
    const cs = corners().map((q) => proj(q.lon, q.lat));
    const side = Math.hypot(cs[1][0] - cs[0][0], cs[1][1] - cs[0][1]);
    g.save();
    if (side >= 6) {
      g.beginPath();
      cs.forEach(([qx, qy], i) => (i ? g.lineTo(qx, qy) : g.moveTo(qx, qy)));
      g.closePath();
      g.fillStyle = 'rgba(224,112,47,0.14)'; g.fill();
      g.lineWidth = 2; g.strokeStyle = '#e0702f'; g.stroke();
      if (side > 60) {
        g.font = '600 13px "Segoe UI", system-ui, sans-serif'; g.fillStyle = '#ece6d2'; g.textAlign = 'left';
        g.fillText(`${km(S.size)} × ${km(S.size)}`, cs[0][0] + 6, cs[0][1] + 17);
      }
    }
    if (side < 40) {
      // too small to see: a target
      g.beginPath(); g.arc(x, y, 9, 0, Math.PI * 2); g.lineWidth = 2; g.strokeStyle = '#e0702f'; g.stroke();
      g.beginPath(); g.moveTo(x - 15, y); g.lineTo(x - 5, y); g.moveTo(x + 5, y); g.lineTo(x + 15, y); g.moveTo(x, y - 15); g.lineTo(x, y - 5); g.moveTo(x, y + 5); g.lineTo(x, y + 15); g.stroke();
    }
    g.restore();
  }
  function drawPeek(g) {
    const cs = corners().map((q) => proj(q.lon, q.lat));
    if (cs.some((c) => c[2] <= 0)) return;
    const [a, b, , d] = cs, n = peekImg.width;
    if (Math.hypot(b[0] - a[0], b[1] - a[1]) < 12) return;
    // image corners: a (north-west), b (north-east), d (south-west); the canvas is scaled by the pixel ratio
    const k = window.devicePixelRatio || 1;
    g.save();
    g.globalAlpha = 0.92;
    g.setTransform(k * (b[0] - a[0]) / n, k * (b[1] - a[1]) / n, k * (d[0] - a[0]) / n, k * (d[1] - a[1]) / n, k * a[0], k * a[1]);
    g.drawImage(peekImg, 0, 0);
    g.restore();
  }
  function labels(g) {
    const z = S.view.zoom;
    g.save();
    g.textAlign = 'center'; g.textBaseline = 'middle';
    if (window.EARTH && z < 30) {
      g.font = '500 12px "Segoe UI", system-ui, sans-serif';
      for (const [n, lon, lat, size] of window.EARTH.names) {
        if (size * z * z < 60) continue;
        const [x, y, c] = proj(lon, lat);
        if (c < 0.25 || x < 0 || y < 0 || x > V.w || y > V.h) continue;
        g.fillStyle = 'rgba(21,25,16,0.6)'; g.fillText(n, x + 1, y + 1);
        g.fillStyle = 'rgba(236,230,210,0.8)'; g.fillText(n, x, y);
      }
    }
    // search results
    g.font = '600 12px "Segoe UI", system-ui, sans-serif';
    results.forEach((r, i) => {
      const [x, y, c] = proj(r.lon, r.lat);
      if (c <= 0) return;
      g.beginPath(); g.arc(x, y, 4, 0, Math.PI * 2); g.fillStyle = '#e8c35a'; g.fill();
      if (i < 6) { g.textAlign = 'left'; g.fillStyle = '#ece6d2'; g.fillText(r.name.split(',')[0], x + 7, y); }
    });
    g.restore();
  }
  const redraw = () => { if (!raf) raf = requestAnimationFrame(draw); };

  // fly the view to a place (shortest way round), zoomed so the map's square shows well
  function zoomFor(size) {
    const base = Math.min(V.w || 600, V.h || 500) * 0.44;
    return Math.max(1, Math.min(6000, (0.28 * Math.min(V.w || 600, V.h || 500) * EARTH_R) / (size * base)));
  }
  function flyTo(lat, lon, zoom) {
    const from = Object.assign({}, S.view);
    let dl = ((lon - from.lon + 540) % 360) - 180;
    const to = { lat, lon: from.lon + dl, zoom };
    if (window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches) { S.view = { lat, lon, zoom }; save(); redraw(); return; }
    const t0 = performance.now(), dur = 1100;
    const lz0 = Math.log(from.zoom), lz1 = Math.log(zoom);
    // zoom out a little on the way when going far
    const far = angle(from.lat, from.lon, lat, lon);
    const bump = Math.min(Math.log(Math.max(from.zoom, zoom)), far / 40);
    fly = () => {
      const t = Math.min(1, (performance.now() - t0) / dur), e = t < 0.5 ? 2 * t * t : 1 - Math.pow(-2 * t + 2, 2) / 2;
      S.view = { lat: from.lat + (to.lat - from.lat) * e, lon: ((from.lon + (to.lon - from.lon) * e + 540) % 360) - 180, zoom: Math.exp(lz0 + (lz1 - lz0) * e - bump * Math.sin(Math.PI * e)) };
      draw();
      if (t < 1 && fly) requestAnimationFrame(fly); else { fly = null; save(); }
    };
    requestAnimationFrame(fly);
  }

  // ------------------------------------------------------------ globe input
  function bindGlobe() {
    let drag = null;
    cv.addEventListener('pointerdown', (e) => {
      fly = null;
      cv.setPointerCapture(e.pointerId);
      drag = { x: e.clientX, y: e.clientY, moved: 0, lat: S.view.lat, lon: S.view.lon };
    });
    cv.addEventListener('pointermove', (e) => {
      const r = cv.getBoundingClientRect();
      hover = unproj(e.clientX - r.left, e.clientY - r.top);
      const xy = $('#rmXY');
      if (xy) xy.textContent = hover ? fmtLL(hover.lat, hover.lon) : 'Space';
      if (!drag) return;
      const dx = e.clientX - drag.x, dy = e.clientY - drag.y;
      drag.moved = Math.max(drag.moved, Math.abs(dx) + Math.abs(dy));
      const k = 1 / (V.R * D);
      S.view.lon = ((drag.lon - dx * k + 540) % 360) - 180;
      S.view.lat = Math.max(-85, Math.min(85, drag.lat + dy * k));
      redraw();
    });
    const end = (e) => {
      if (!drag) return;
      const click = drag.moved < 5;
      drag = null;
      save();
      if (click && e.type === 'pointerup') {
        const r = cv.getBoundingClientRect();
        const at = unproj(e.clientX - r.left, e.clientY - r.top);
        if (at) pick(at.lat, at.lon, null);
      }
    };
    cv.addEventListener('pointerup', end);
    cv.addEventListener('pointercancel', end);
    cv.addEventListener('pointerleave', () => { const xy = $('#rmXY'); if (xy) xy.textContent = 'Drag to turn · scroll to zoom · click to pick'; });
    cv.addEventListener('wheel', (e) => {
      e.preventDefault();
      fly = null;
      const r = cv.getBoundingClientRect(), mx = e.clientX - r.left, my = e.clientY - r.top;
      const before = unproj(mx, my);
      S.view.zoom = Math.max(0.8, Math.min(6000, S.view.zoom * Math.exp(-e.deltaY * 0.0016)));
      setView();
      const after = unproj(mx, my);
      // keep the point under the mouse where it was
      if (before && after) {
        S.view.lon = ((S.view.lon + before.lon - after.lon + 540) % 360) - 180;
        S.view.lat = Math.max(-85, Math.min(85, S.view.lat + before.lat - after.lat));
      }
      redraw();
      clearTimeout(saveTimer); saveTimer = setTimeout(save, 300);
    }, { passive: false });
    cv.addEventListener('dblclick', (e) => {
      const r = cv.getBoundingClientRect();
      const at = unproj(e.clientX - r.left, e.clientY - r.top);
      if (at) flyTo(at.lat, at.lon, Math.min(6000, S.view.zoom * 3));
    });
    cv.addEventListener('keydown', (e) => {
      const step = 60 / (V.R * D);
      if (e.key === 'ArrowLeft') S.view.lon -= step;
      else if (e.key === 'ArrowRight') S.view.lon += step;
      else if (e.key === 'ArrowUp') S.view.lat = Math.min(85, S.view.lat + step);
      else if (e.key === 'ArrowDown') S.view.lat = Math.max(-85, S.view.lat - step);
      else if (e.key === '+' || e.key === '=') S.view.zoom = Math.min(6000, S.view.zoom * 1.5);
      else if (e.key === '-') S.view.zoom = Math.max(0.8, S.view.zoom / 1.5);
      else if (e.key === 'Enter') { pick(S.view.lat, S.view.lon, null); e.preventDefault(); return; }
      else return;
      e.preventDefault();
      S.view.lon = ((S.view.lon + 540) % 360) - 180;
      redraw(); save();
    });
    if (window.ResizeObserver) { ro = new ResizeObserver(redraw); ro.observe(cv); }
  }

  function pick(lat, lon, label) {
    if (Math.abs(lat) > 82) { ctx.toast('Pick a place between 82° north and 82° south: there are no height data closer to the poles.'); return; }
    S.place = { lat: +lat.toFixed(6), lon: +lon.toFixed(6), label: label || '' };
    if (label && !S.nameEdited) { S.name = nameFrom(label); S.title = String(label).split(',')[0].trim().slice(0, 60); }
    if (!label && !S.nameEdited) S.title = '';
    peek = null; peekImg = null;
    save();
    paintSide();
    redraw();
  }

  // ------------------------------------------------------------ page
  function html(c) {
    ctx = c;
    return `<div id="rmRoot" class="rm">
      <div class="rm-top">
        <div class="card wide rm-globe">
          <div class="globewrap">
            <canvas id="rmGlobe" tabindex="0" aria-label="Globe. Drag to turn, scroll to zoom, click to pick the centre of your map. Arrow keys turn it, + and - zoom, Enter picks the middle."></canvas>
            <div class="rm-zoom"><button class="small" data-rm="zin" aria-label="Zoom in">+</button><button class="small" data-rm="zout" aria-label="Zoom out">−</button><button class="small" data-rm="world">Whole Earth</button><button class="small" data-rm="toplace">My place</button></div>
            <div class="mapxy" id="rmXY">Drag to turn · scroll to zoom · click to pick</div>
          </div>
        </div>
        <div id="rmSide" class="rm-side"></div>
      </div>
      <div id="rmJob"></div>
      <div id="rmResult"></div>
      <div id="rmLoot"></div>
      <div id="rmSteps"></div>
      <div id="rmMaps"></div>
    </div>`;
  }

  function sideHtml() {
    const p = S.place, d = ctx.DESKTOP;
    const t = SIZE_TEXT[S.size] || ['', ''];
    const peekOn = peek && p && peek.lat === p.lat && peek.lon === p.lon && peek.size === S.size;
    return `<div class="card">
        <h3>1. Where</h3>
        <div class="row rm-search"><input type="search" id="rmQuery" placeholder="Town, mountain, island, coordinates…" aria-label="Search for a place" spellcheck="false" ${d ? '' : 'disabled'}><button class="small" data-rm="search" ${d ? '' : 'disabled'}>Search</button></div>
        <div id="rmResults" class="rm-results">${resultsHtml()}</div>
        <p class="rm-place">${p ? `<b>${esc(p.label ? p.label.split(',').slice(0, 2).join(',') : 'Picked on the globe')}</b><br><small class="hint">${fmtLL(p.lat, p.lon)}</small>` : '<span class="hint">Search for a place, or click the globe where your map should be. Zoom in to place it exactly.</span>'}</p>
        <label class="field"><span>Map size</span><select data-rmk="size">${SIZES.map((s) => `<option value="${s}" ${s === S.size ? 'selected' : ''}>${km(s)} × ${km(s)}</option>`).join('')}</select><small class="hint">${esc(t[1])}</small></label>
        ${d ? `<div class="row" style="margin-top:10px"><button class="small" data-rm="peek" ${p ? '' : 'disabled'}>Look at the real heights</button>${peekOn ? `<small class="hint">${peek.lowest} m to ${peek.highest} m high${peek.sea > 0 ? `, ${peek.sea}% sea` : ''}. Shown on the globe.</small>` : '<small class="hint">See the hills, valleys and coast of the square first.</small>'}</div>` : ''}
      </div>
      <div class="card">
        <h3>2. Name it</h3>
        <div class="grid two">
          <label class="field"><span>World name</span><input type="text" data-rmk="name" value="${esc(S.name)}" spellcheck="false" maxlength="32"><small class="hint" id="rmNameHint">${validName(S.name) ? 'The mod (@' + esc(S.name) + '), world and mission name. Letters, numbers and _.' : '<span class="bad">Start with a letter; use only letters, numbers and _ (32 at most).</span>'}</small></label>
          <label class="field"><span>Name shown in game</span><input type="text" data-rmk="title" value="${esc(S.title)}" maxlength="60" placeholder="${esc(S.name)}"></label>
        </div>
      </div>
      <div class="card">
        <h3>3. What goes on it</h3>
        <div class="chips">${PARTS.map(([k, label, sub]) => `<label title="${esc(sub)}"><input type="checkbox" data-rmk="${k}" ${S[k] ? 'checked' : ''}>${label}</label>`).join('')}</div>
        <div class="grid two" style="margin-top:12px">
          <label class="field"><span>Trees: <b id="rmTreesV">${Math.round(S.trees * 100)}%</b></span><input type="range" min="0" max="2" step="0.1" value="${S.trees}" data-rmk="trees"><small class="hint">How thick the woods are. 100% is like DayZ's own forests.</small></label>
          <label class="field"><span>Hills: <b id="rmHillsV">${Math.round(S.heightScale * 100)}%</b></span><input type="range" min="0.25" max="3" step="0.05" value="${S.heightScale}" data-rmk="heightScale"><small class="hint">100% is the real height. More makes hills steeper.</small></label>
          <label class="field"><span>Variation</span><input type="number" min="1" max="999999" step="1" value="${S.seed}" data-rmk="seed"><small class="hint">Another number places trees, bushes and look-alike buildings differently.</small></label>
          ${S.size >= 10240 ? `<label class="check"><input type="checkbox" data-rmk="highDetail" ${S.highDetail ? 'checked' : ''}><span><b>Sharper ground</b><small>Twice the ground texture detail. Much bigger files and longer packing.</small></span></label>` : ''}
        </div>
      </div>
      <div class="card">
        <h3>4. Make it</h3>
        ${d ? `<div class="row"><button class="primary big" data-rm="build" ${p && validName(S.name) && !busy() ? '' : 'disabled'}>Make the map</button>${busy() ? '<button data-rm="cancel">Stop</button>' : ''}</div>
          <p class="hint" style="margin-top:8px">Downloads the real heights (AWS Terrain Tiles) and the roads, buildings, water and woods (OpenStreetMap), then builds the DayZ map from them. Downloads are kept, so making it again is faster.</p>`
        : '<p class="hint">Making maps needs the Windows app (DayZModMaker.exe): it downloads the real heights and map data and writes the map files on your PC. You can still look around the globe here.</p>'}
      </div>`;
  }
  function resultsHtml() {
    if (!results.length) return '';
    return results.slice(0, 8).map((r, i) => `<button class="it" data-rm="result" data-v="${i}">${esc(r.name.split(',')[0])}<small>${esc(r.name.split(',').slice(1).join(',').trim() || r.detail || '')}</small></button>`).join('');
  }
  function busy() { return !!(job || (st && st.busy)); }

  function jobHtml() {
    if (!job) return '';
    const pct = Math.round((job.fraction || 0) * 100);
    const what = { build: 'Making the map', pack: 'Packing the map', scan: 'Measuring DayZ\'s buildings', navmesh: 'Making the navigation mesh' }[job.job] || 'Working';
    return `<div class="card wide rm-job"><div class="row"><b>${what}</b><span class="hint" id="rmJobText">${esc(job.text || '')}</span><span style="flex:1"></span><button class="small" data-rm="cancel">Stop</button></div>
      <div class="bar" role="progressbar" aria-valuemin="0" aria-valuemax="100" aria-valuenow="${pct}"><i id="rmBar" style="width:${pct}%"></i></div></div>`;
  }

  const STAT_TILES = [['buildings placed', 'buildings'], ['trees', 'trees'], ['bushes', 'bushes'], ['road pieces', 'road pieces'], ['rivers and streams km', 'km of rivers'],
    ['railway km', 'km of railway'], ['wall, fence and hedge pieces', 'wall and fence pieces'], ['power poles', 'power poles'], ['place names', 'place names'],
    ['spawn areas', 'spawn areas'], ['highest m', 'm highest point'], ['sea %', '% sea'], ['objects', 'objects in all']];
  function resultHtml() {
    if (!opened) return '';
    const i = opened.info || {}, o = i.options || {}, s = i.stats || {};
    const kinds = Object.entries(s).filter(([k]) => k.startsWith('buildings: ')).sort((a, b) => b[1] - a[1]).map(([k, v]) => `${v} ${k.slice(11)}`).join(', ');
    const made = i.made ? new Date(i.made).toLocaleString() : '';
    return `<div class="card wide"><h3>${esc(o.title || opened.name)} <span class="n">${esc(km(o.size))} · @${esc(opened.name)}</span></h3>
      <div class="rm-res">
        ${opened.preview ? `<img src="${opened.preview}" alt="Top-down preview of ${esc(o.title || opened.name)}: ground colours, roads and buildings (red)" width="384" height="384">` : ''}
        <div>
          <div class="rm-stats">${STAT_TILES.filter(([k]) => s[k] != null && s[k] !== 0).map(([k, label]) => `<div><b>${Number(s[k]).toLocaleString()}</b><small>${label}</small></div>`).join('')}</div>
          ${kinds ? `<p class="hint" style="margin-top:8px">Buildings: ${esc(kinds)}.</p>` : ''}
          <p class="hint">Made ${esc(made)}${i.seconds ? ` in ${Math.round(i.seconds)} s` : ''}. ${i.textures || 0} textures, ${i.materials || 0} ground materials.</p>
          <div class="row"><button class="small" data-rm="folder">Open its folder</button><button class="small ghost" data-rm="again">Use these settings again</button></div>
        </div>
      </div>
      ${(i.notes || []).map((n) => `<div class="msg w">${esc(n)}</div>`).join('')}
      ${(i.log || []).length ? `<details><summary>What the mission got</summary>${i.log.map((l) => `<div class="msg ok">${esc(l)}</div>`).join('')}</details>` : ''}
      <p class="hint" style="margin-top:10px">Map data © OpenStreetMap contributors (ODbL); heights from AWS Terrain Tiles. If you share the map, say so in its description.</p>
    </div>`;
  }

  function stepsHtml() {
    if (!ctx.DESKTOP) return '';
    const s = st || {}, m = opened, name = m ? m.name : S.name, status = (m && m.status) || {}, info = (m && m.info) || {};
    // a navmesh made before the map was made again doesn't fit it
    const navOld = !!(status.navmesh && info.made && (!info.navmesh || new Date(info.navmesh) < new Date(info.made)));
    const scanN = s.scan ? s.scan.buildings : 0;
    const tick = (ok, yes, no) => `<span class="status ${ok ? 'on' : ''}">${ok ? '✓ ' + yes : no}</span>`;
    return `<div class="card wide"><h3>Put it in DayZ</h3>
      <ol class="steps">
        <li><div><b>Measure DayZ's buildings</b> (once) ${tick(scanN > 0, `${scanN} buildings measured${s.scan && s.scan.when ? ' on ' + new Date(s.scan.when).toLocaleDateString() : ''}`, 'not done yet')}<br>
          <small class="hint">${s.server ? '' : '<span class="bad">Set your DayZ Server folder on the Test in DayZ page first.</span> '}Starts your DayZ Server for a few minutes with a small mission that measures every DayZ building, then stops it. Without it the map only uses the buildings whose sizes come with the app${scanN ? '' : ', so towns look samey'}. Make the map again afterwards.</small></div>
          <button data-rm="scan" ${s.server && !busy() && !s.serverRunning ? '' : 'disabled'}>${scanN ? 'Scan again' : 'Scan buildings'}</button></li>
        <li><div><b>DayZ Tools and the P: drive</b> ${tick(s.tools && !s.workDrive, 'ready', s.tools ? 'P: not ready' : 'DayZ Tools not found')}<br>
          <small class="hint">${s.workDrive ? esc(s.workDrive) : 'Packing a map needs DayZ Tools (free in Steam → Library → Tools) with the work drive mounted and the game data extracted: open DayZ Tools, then Work Drive → Mount, then Extract Game Data. It takes a while the first time.'}</small></div>
          <button data-rm="recheck" class="ghost">Check again</button></li>
        <li><div><b>Pack and install</b> ${tick(status.packed, 'packed' + (status.onServer ? ', on your server' : '') + (status.onGame ? ' and game' : ''), m ? 'not packed yet' : 'make a map first')}<br>
          <small class="hint">Converts the textures, packs @${esc(name)} with Addon Builder (big maps take a long time), signs it with your key, and copies it and its mission to your DayZ Server and DayZ folders. Your serverDZ.cfg isn't changed: the map gets its own ${esc(status.cfg || 'dzmm_' + String(name).toLowerCase() + '.cfg')}.</small></div>
          <button class="primary" data-rm="pack" ${m && s.tools && !s.workDrive && !busy() ? '' : 'disabled'}>Pack and install</button></li>
        <li><div><b>Navigation mesh</b> (so infected and animals can find their way) ${tick(status.navmesh && !navOld, 'made' + (info.navmesh ? ' ' + new Date(info.navmesh).toLocaleDateString() : ''), navOld ? 'made for the old map: make it again' : m ? 'not made yet' : 'make a map first')}<br>
          <small class="hint">Done for you: starts DayZ's diag server with your map and an empty mission, opens NavMeshGenerator from DayZ Tools, clicks Connect Data Server, Generate and Save NavMesh in it, then packs the map again with the navmesh. Leave both windows alone until it's done (big maps take a long time). If a click doesn't work on your PC, the progress line says which menu to click yourself, and the app carries on when the file is saved. <a href="#" data-rm="navwiki">Bohemia's guide</a></small></div>
          <button class="primary" data-rm="navmesh" ${status.onGame && s.tools && !s.workDrive && !busy() ? '' : 'disabled'}>${status.navmesh && !navOld ? 'Make it again' : 'Make navmesh'}</button></li>
        <li><div><b>Play it</b><br><small class="hint">Starts your DayZ Server on the map, then DayZ joins it. The first start of a new map takes longer than usual.</small></div>
          <div class="row"><button data-rm="server" ${status.onServer && !s.serverRunning && !busy() ? '' : 'disabled'}>Start server</button><button data-rm="join" ${status.onGame && !busy() ? '' : 'disabled'}>Join</button></div></li>
      </ol>
      ${log.length ? `<div class="rm-log">${log.map((l) => `<div class="msg ${l.kind}">${esc(l.text)}</div>`).join('')}</div>` : ''}
    </div>`;
  }

  function mapsHtml() {
    if (!ctx.DESKTOP || !st || !st.maps || !st.maps.length) return '';
    return `<div class="card wide"><h3>Your maps <span class="n">${st.maps.length}</span></h3>
      <table><thead><tr><th>Map</th><th>Size</th><th>Made</th><th>State</th><th></th></tr></thead><tbody>
      ${st.maps.map((m) => `<tr><td><b>${esc(m.title || m.name)}</b><br><small class="hint">@${esc(m.name)} · ${fmtLL(m.lat, m.lon)}</small></td><td>${esc(km(m.size))}</td><td>${esc(new Date(m.made).toLocaleDateString())}</td>
        <td><small>${m.status.packed ? 'packed' : 'not packed'}${m.status.onServer ? ', on server' : ''}${m.status.navmesh ? ', navmesh' : ''}</small></td>
        <td class="rb"><button class="small" data-rm="open" data-v="${esc(m.name)}" ${opened && opened.name === m.name ? 'aria-pressed="true"' : ''}>Show</button><button class="small ghost danger" data-rm="delete" data-v="${esc(m.name)}" aria-label="Delete ${esc(m.name)}">Delete</button></td></tr>`).join('')}
      </tbody></table>
      <p class="hint" style="margin-top:8px">In ${esc(st.folder)}</p></div>`;
  }

  // ------------------------------------------------------------ loot tiers
  // The desktop app works the tiers out from the player spawns and the military areas; the user paints over them.
  // Zone grid: n × n cells, north at the top. paint: 0 = worked out, 1–4 = that tier, 5 = no tiered loot.
  const TIERS = [
    [1, 'Tier 1', '#58b368', 'Basic loot: near the spawns'],
    [2, 'Tier 2', '#e2c540', 'Better loot: further in'],
    [3, 'Tier 3', '#ec8a2f', 'Good loot: far from the spawns'],
    [4, 'Tier 4', '#d8393b', 'The best: military gear'],
    [5, 'No loot', '#6b7280', 'Only items without a tier spawn here'],
    [0, 'Worked out', '', 'Rubs out painting: back to what the app worked out'],
  ];
  const AREAS = [[2, 'Military', '#d8393b'], [64, 'Industrial', '#8a8f98'], [8, 'Town', '#9b59d0'], [16, 'Village', '#e07bb5'],
    [32, 'Farm', '#c9a227'], [128, 'Hunting', '#2e8b57'], [4, 'Coast', '#3a8fd8']];
  const SEA = 1, NOLOOT = 5;
  let loot = null;        // { name, n, size, score, usage, paint, settings, shares, saved, dirty }
  let lootUndo = [];
  let lootBusy = false;
  let lootBase = null;    // the preview image under the tiers

  function fromB64(s) { const b = atob(s || ''); const a = new Uint8Array(b.length); for (let i = 0; i < b.length; i++) a[i] = b.charCodeAt(i); return a; }
  function toB64(a) { let s = ''; for (let i = 0; i < a.length; i += 0x8000) s += String.fromCharCode.apply(null, a.subarray(i, i + 0x8000)); return btoa(s); }

  /** The tier of every zone cell (0 = none), like the desktop app's LootTiers.Tiers. */
  function lootTiers() {
    const L = loot, s = L.settings, out = new Uint8Array(L.n * L.n);
    const t1c = Math.max(0, Math.min(100, s.tier1)), t2c = Math.max(0, Math.min(100 - t1c, s.tier2));
    const t1 = t1c * 2.55, t2 = (t1c + t2c) * 2.55;
    for (let i = 0; i < out.length; i++) {
      const p = L.paint[i];
      if (p >= 1 && p <= 4) { out[i] = p; continue; }
      if (p === NOLOOT || (L.usage[i] & SEA)) continue;
      let t = L.score[i] < t1 ? 1 : L.score[i] < t2 ? 2 : 3;
      if (s.militaryTier4 && (L.usage[i] & 2)) t = t === 1 ? 3 : 4;
      out[i] = t;
    }
    return out;
  }
  function lootShares(tiers) {
    const n = [0, 0, 0, 0, 0]; let land = 0;
    for (let i = 0; i < tiers.length; i++) {
      if ((loot.usage[i] & SEA) && !tiers[i]) continue;
      land++; n[Math.min(4, tiers[i])]++;
    }
    return n.map((v) => (land ? Math.round(1000 * v / land) / 10 : 0));
  }

  async function loadLoot() {
    if (!ctx.DESKTOP || !opened || lootBusy) return;
    if (loot && loot.name === opened.name) return;
    lootBusy = true;
    try {
      const r = await ctx.call('realmap.loot', { name: opened.name });
      loot = { name: opened.name, n: r.n, size: r.size, score: fromB64(r.score), usage: fromB64(r.usage), paint: fromB64(r.paint), settings: r.settings, mission: r.mission, dirty: false, error: '' };
      lootUndo = [];
    } catch (e) { loot = { name: opened.name, error: e.message }; }
    lootBusy = false;
    paintLoot();
  }

  function lootHtml() {
    if (!ctx.DESKTOP || !opened) return '';
    const head = `<h3>Loot tiers <span class="n">where the good loot spawns</span>${loot && loot.dirty ? ' <span class="status">● not saved</span>' : ''}</h3>`;
    if (!loot || loot.name !== opened.name) return `<div class="card wide">${head}<p class="hint">Loading…</p></div>`;
    if (loot.error) return `<div class="card wide">${head}<div class="msg w">${esc(loot.error)}</div></div>`;
    const s = loot.settings, m = loot.size / loot.n;
    const shares = lootShares(lootTiers());
    const brush = TIERS.map(([v, label, col, tip]) => `<button class="small lt-b" data-rm="lbrush" data-v="${v}" aria-pressed="${S.lootBrush === v}" title="${esc(tip)}">${col ? `<i style="background:${col}"></i>` : '<i class="rub"></i>'}${label}</button>`).join('');
    const bar = TIERS.slice(0, 5).map(([v, label, col]) => { const p = shares[v === NOLOOT ? 0 : v]; return p ? `<i style="width:${p}%;background:${col}" title="${label}: ${p}%"></i>` : ''; }).join('');
    const legend = S.lootView === 'areas'
      ? AREAS.map(([, label, col]) => `<span><i style="background:${col}"></i>${label}</span>`).join('')
      : TIERS.slice(0, 5).map(([v, label, col]) => `<span><i style="background:${col}"></i>${label} <b>${shares[v === NOLOOT ? 0 : v]}%</b></span>`).join('');
    return `<div class="card wide">${head}
      <p class="hint">DayZ only spawns an item that has a tier (in types.xml, like <code>&lt;value name="Tier3"/&gt;</code>) in buildings that stand on land with that tier. So the tiers decide where the good loot is. The app worked them out from your map: the land nearest the coast (or the map edge) and the player spawns is Tier 1, then Tier 2 and Tier 3 further in, and military areas are Tier 4. Paint over them wherever you like, then click <b>Save loot tiers</b>.</p>
      <div class="rm-loot">
        <div class="lt-map"><canvas id="rmLootCv" width="${loot.n}" height="${loot.n}" role="img" aria-label="Loot tier map of ${esc(opened.name)}. Paint on it with the mouse."></canvas>
          <div class="mapxy" id="rmLootXY">${S.lootView === 'areas' ? 'What is where (the app works these out; they can\'t be painted)' : 'Paint with the mouse · hold Shift to rub out'}</div></div>
        <div class="lt-side">
          <div class="lt-group"><b>Paint</b><div class="lt-brush">${brush}</div></div>
          <div class="lt-group"><b>Tool</b><div class="row">
            <button class="small" data-rm="lmode" data-v="brush" aria-pressed="${S.lootMode !== 'fill'}">Brush</button>
            <button class="small" data-rm="lmode" data-v="fill" aria-pressed="${S.lootMode === 'fill'}" title="Draw around an area: everything inside gets the tier">Draw around an area</button></div>
            <label class="lt-slider">Brush size <input type="range" min="1" max="40" step="1" value="${S.lootSize}" data-lk="size" aria-label="Brush size"><output id="rmLootSize">${Math.round(S.lootSize * 2 * m)} m</output></label></div>
          <div class="lt-group"><b>Show</b><div class="row">
            <button class="small" data-rm="lview" data-v="tiers" aria-pressed="${S.lootView !== 'areas'}">Tiers</button>
            <button class="small" data-rm="lview" data-v="areas" aria-pressed="${S.lootView === 'areas'}">Areas (coast, towns, military…)</button></div></div>
          <div class="lt-group"><b>Worked out by the app</b>
            <label class="lt-slider">Tier 1 <input type="range" min="0" max="80" step="1" value="${s.tier1}" data-lk="tier1" aria-label="Tier 1 share of the land"><output id="rmLt1">${s.tier1}% of the land</output></label>
            <label class="lt-slider">Tier 2 <input type="range" min="0" max="80" step="1" value="${s.tier2}" data-lk="tier2" aria-label="Tier 2 share of the land"><output id="rmLt2">${s.tier2}%</output></label>
            <small class="hint">The rest is Tier 3. Counted from the coast and the spawns inland.</small>
            <label class="check"><input type="checkbox" data-lk="militaryTier4" ${s.militaryTier4 ? 'checked' : ''}><span>Military areas are Tier 4</span></label>
            <label class="check"><input type="checkbox" data-lk="blend" ${s.blend ? 'checked' : ''}><span>Soft edges (where two tiers meet, both spawn)</span></label>
            <div class="row lt-presets"><button class="small ghost" data-rm="lpreset" data-v="30,35">Like DayZ</button><button class="small ghost" data-rm="lpreset" data-v="15,30">More good loot</button><button class="small ghost" data-rm="lpreset" data-v="50,35">Hardcore</button></div></div>
          <div class="lt-share" aria-label="How much of the land has each tier">${bar}</div>
          <div class="lt-legend">${legend}</div>
          <div class="row" style="margin-top:10px"><button class="small" data-rm="lundo" ${lootUndo.length ? '' : 'disabled'}>Undo</button><button class="small ghost" data-rm="lclear">Rub out all painting</button><span style="flex:1"></span><button class="primary" data-rm="lsave" ${loot.dirty ? '' : 'disabled'}>Save loot tiers</button></div>
          <p class="hint" style="margin-top:8px">Saving writes <code>areaflags.map</code> into the map's mission${opened.status && opened.status.onServer ? ' and your server\'s copy of it' : ''}. Restart the server on this map to use it.</p>
        </div>
      </div></div>`;
  }

  function lootDraw() {
    const cv2 = $('#rmLootCv');
    if (!cv2 || !loot || !loot.n) return;
    const g = cv2.getContext('2d'), n = loot.n;
    g.clearRect(0, 0, n, n);
    if (lootBase) g.drawImage(lootBase, 0, 0, n, n);
    else { g.fillStyle = '#6d7f5a'; g.fillRect(0, 0, n, n); }
    const img = g.createImageData(n, n), d = img.data;
    const rgb = (h) => [parseInt(h.slice(1, 3), 16), parseInt(h.slice(3, 5), 16), parseInt(h.slice(5, 7), 16)];
    if (S.lootView === 'areas') {
      const cols = AREAS.map(([bit, , col]) => [bit, rgb(col)]);
      for (let i = 0; i < n * n; i++) {
        const u = loot.usage[i];
        if (u & SEA) continue;
        const hit = cols.find(([bit]) => u & bit);
        if (!hit) continue;
        const [r, gg, b] = hit[1];
        d[i * 4] = r; d[i * 4 + 1] = gg; d[i * 4 + 2] = b; d[i * 4 + 3] = 150;
      }
    } else {
      const tiers = lootTiers(), cols = [null, rgb(TIERS[0][2]), rgb(TIERS[1][2]), rgb(TIERS[2][2]), rgb(TIERS[3][2])], none = rgb(TIERS[4][2]);
      for (let i = 0; i < n * n; i++) {
        const t = tiers[i];
        if (!t && (loot.usage[i] & SEA)) continue;
        const c = t ? cols[t] : none, painted = loot.paint[i] !== 0;
        d[i * 4] = c[0]; d[i * 4 + 1] = c[1]; d[i * 4 + 2] = c[2]; d[i * 4 + 3] = painted ? 175 : 120;
      }
    }
    const o = document.createElement('canvas'); o.width = n; o.height = n;
    o.getContext('2d').putImageData(img, 0, 0);
    g.drawImage(o, 0, 0);
  }

  function lootCell(e, cv2) {
    const r = cv2.getBoundingClientRect(), n = loot.n;
    return { c: Math.floor((e.clientX - r.left) / r.width * n), r: Math.floor((e.clientY - r.top) / r.height * n) };
  }
  function lootStamp(c, r, v) {
    const n = loot.n, rad = S.lootSize, r2 = rad * rad;
    for (let y = Math.max(0, r - rad); y <= Math.min(n - 1, r + rad); y++)
      for (let x = Math.max(0, c - rad); x <= Math.min(n - 1, c + rad); x++)
        if ((x - c) * (x - c) + (y - r) * (y - r) <= r2) loot.paint[y * n + x] = v;
  }
  function lootFillPoly(pts, v) {
    const n = loot.n;
    if (pts.length < 3) return;
    let y0 = n, y1 = 0;
    pts.forEach((p) => { y0 = Math.min(y0, p.r); y1 = Math.max(y1, p.r); });
    for (let y = Math.max(0, y0); y <= Math.min(n - 1, y1); y++) {
      const yc = y + 0.5, xs = [];
      for (let i = 0, j = pts.length - 1; i < pts.length; j = i++) {
        const a = pts[i], b = pts[j];
        if ((a.r + 0.5 > yc) !== (b.r + 0.5 > yc)) xs.push(a.c + 0.5 + (yc - a.r - 0.5) / (b.r - a.r) * (b.c - a.c));
      }
      xs.sort((p, q) => p - q);
      for (let k = 0; k + 1 < xs.length; k += 2)
        for (let x = Math.max(0, Math.ceil(xs[k] - 0.5)); x <= Math.min(n - 1, Math.floor(xs[k + 1] - 0.5)); x++) loot.paint[y * n + x] = v;
    }
  }
  function lootSay(c, r) {
    const el = $('#rmLootXY');
    if (!el || !loot) return;
    if (c < 0 || r < 0 || c >= loot.n || r >= loot.n) { el.textContent = 'Paint with the mouse · hold Shift to rub out'; return; }
    const i = r * loot.n + c, u = loot.usage[i], t = lootTiers()[i];
    if (u & SEA) { el.textContent = 'Sea'; return; }
    const areas = AREAS.filter(([bit]) => u & bit).map(([, l]) => l);
    const m = loot.size / loot.n;
    el.textContent = `${t ? 'Tier ' + t : 'No tiered loot'}${loot.paint[i] ? ' (painted)' : ''}${areas.length ? ' · ' + areas.join(', ') : ''} · further in than ${Math.min(99, Math.round(loot.score[i] / 2.55))}% of the land · ${Math.round((c + 0.5) * m)} / ${Math.round(loot.size - (r + 0.5) * m)}`;
  }
  function lootChanged() {
    loot.dirty = true;
    lootDraw();
    lootRefresh();
  }
  /** Updates the numbers, the bar and the buttons, leaving the controls alone (a slider keeps its drag and focus). */
  function lootRefresh() {
    const card = $('#rmLoot');
    if (!card) return;
    const tmp = document.createElement('div');
    tmp.innerHTML = lootHtml();
    ['h3', '.lt-share', '.lt-legend'].forEach((q) => { const a = card.querySelector(q), b = tmp.querySelector(q); if (a && b) a.replaceWith(b); });
    ['lsave', 'lundo'].forEach((v) => { const a = card.querySelector(`[data-rm="${v}"]`), b = tmp.querySelector(`[data-rm="${v}"]`); if (a && b) a.disabled = b.disabled; });
  }
  /** Updates the side panel without touching the canvas (so a drag isn't broken). */
  function lootSide() {
    const card = $('#rmLoot');
    if (!card) return;
    const tmp = document.createElement('div');
    tmp.innerHTML = lootHtml();
    const side = card.querySelector('.lt-side'), fresh = tmp.querySelector('.lt-side');
    if (side && fresh) side.replaceWith(fresh);
    const h = card.querySelector('h3'), fh = tmp.querySelector('h3');
    if (h && fh) h.replaceWith(fh);
  }
  function bindLoot() {
    const cv2 = $('#rmLootCv');
    if (!cv2) return;
    let down = null, path = null;
    const brushOf = (e) => (e.shiftKey ? 0 : S.lootBrush);
    cv2.addEventListener('pointerdown', (e) => {
      if (S.lootView === 'areas') { ctx.toast('Switch Show to Tiers to paint'); return; }
      e.preventDefault();
      cv2.setPointerCapture(e.pointerId);
      lootUndo.push(loot.paint.slice());
      if (lootUndo.length > 25) lootUndo.shift();
      const p = lootCell(e, cv2);
      down = { p, v: brushOf(e) };
      if (S.lootMode === 'fill') path = [p];
      else { lootStamp(p.c, p.r, down.v); lootDraw(); }
    });
    cv2.addEventListener('pointermove', (e) => {
      const p = lootCell(e, cv2);
      lootSay(p.c, p.r);
      if (!down) return;
      if (path) {
        const last = path[path.length - 1];
        if (Math.abs(last.c - p.c) + Math.abs(last.r - p.r) < 2) return;
        path.push(p);
        lootDraw();
        const g = cv2.getContext('2d');
        g.strokeStyle = '#fff'; g.lineWidth = Math.max(1, loot.n / 256); g.setLineDash([4, 3]);
        g.beginPath(); path.forEach((q, k) => (k ? g.lineTo(q.c + 0.5, q.r + 0.5) : g.moveTo(q.c + 0.5, q.r + 0.5))); g.stroke();
        return;
      }
      // stamp along the way so fast strokes have no gaps
      const a = down.p, steps = Math.max(1, Math.ceil(Math.hypot(p.c - a.c, p.r - a.r) / Math.max(1, S.lootSize / 2)));
      for (let k = 1; k <= steps; k++) lootStamp(Math.round(a.c + (p.c - a.c) * k / steps), Math.round(a.r + (p.r - a.r) * k / steps), down.v);
      down.p = p;
      lootDraw();
    });
    const end = () => {
      if (!down) return;
      if (path) { lootFillPoly(path, down.v); path = null; }
      down = null;
      lootChanged();
    };
    cv2.addEventListener('pointerup', end);
    cv2.addEventListener('pointercancel', end);
    cv2.addEventListener('pointerleave', () => { if (!down) lootSay(-1, -1); });
  }
  function paintLoot() {
    const el = $('#rmLoot');
    if (!el) return;
    el.innerHTML = lootHtml();
    if (opened && opened.preview && (!lootBase || lootBase.dataset.src !== opened.name)) {
      const img = new Image();
      img.onload = () => { lootBase = img; lootDraw(); };
      img.dataset.src = opened.name;
      img.src = opened.preview;
    }
    lootDraw();
    bindLoot();
    if (opened && (!loot || loot.name !== opened.name)) loadLoot();
  }
  function lootInput(el) {
    const k = el.dataset.lk;
    if (k === 'size') { S.lootSize = +el.value; const o = $('#rmLootSize'); if (o && loot) o.textContent = Math.round(S.lootSize * 2 * loot.size / loot.n) + ' m'; save(); return; }
    if (!loot || !loot.settings) return;
    if (el.type === 'checkbox') loot.settings[k] = el.checked;
    else {
      loot.settings[k] = +el.value;
      if (loot.settings.tier1 + loot.settings.tier2 > 100) loot.settings[k === 'tier1' ? 'tier2' : 'tier1'] = 100 - loot.settings[k];
    }
    const o1 = $('#rmLt1'), o2 = $('#rmLt2');
    if (o1) o1.textContent = loot.settings.tier1 + '% of the land';
    if (o2) o2.textContent = loot.settings.tier2 + '%';
    // the other slider moves when the two add up to more than all the land
    const s1 = $('[data-lk="tier1"]'), s2 = $('[data-lk="tier2"]');
    if (s1 && s1 !== el) s1.value = loot.settings.tier1;
    if (s2 && s2 !== el) s2.value = loot.settings.tier2;
    lootChanged();
  }

  function paintSide() { const el = $('#rmSide'); if (el) el.innerHTML = sideHtml(); }
  function paintJob() { const el = $('#rmJob'); if (el) el.innerHTML = jobHtml(); }
  function paintRest() {
    const r = $('#rmResult'); if (r) r.innerHTML = resultHtml();
    paintLoot();
    const s = $('#rmSteps'); if (s) s.innerHTML = stepsHtml();
    const m = $('#rmMaps'); if (m) m.innerHTML = mapsHtml();
  }
  function paintAll() { paintSide(); paintJob(); paintRest(); }
  function say(text, kind) {
    log.unshift({ text, kind: kind || 'ok' });
    log.length = Math.min(log.length, 30);
    ctx.notify(text, kind);
  }

  async function refresh() {
    if (!ctx.DESKTOP) return;
    try { st = await ctx.call('realmap.state'); } catch (e) { say(e.message, 'e'); }
    if (st && !opened && st.maps && st.maps.length) {
      const want = st.maps.find((m) => m.name === S.name) || st.maps[0];
      try { opened = await ctx.call('realmap.open', { name: want.name }); } catch (e) { /* shown when asked */ }
    }
    if (st && st.busy && !job) job = { job: 'build', fraction: 0, text: 'Still working…' };
    if (st && !st.busy && job && !running) job = null;
    paintAll();
  }

  // ------------------------------------------------------------ actions
  let running = false;
  async function run(kind, fn) {
    if (running) return null;
    running = true;
    job = { job: kind, fraction: 0, text: 'Starting…' };
    paintAll();
    try { return await fn(); } catch (e) { say(e.message, /^Stopp/.test(e.message) ? 'w' : 'e'); return null; } finally { running = false; job = null; await refresh(); }
  }
  function options() {
    return {
      name: S.name, title: S.title || S.name, lat: S.place.lat, lon: S.place.lon, size: S.size, highDetail: S.size >= 10240 && S.highDetail,
      heightScale: S.heightScale, trees: S.trees, seed: Math.round(S.seed) || 1,
      roads: S.roads, trails: S.trails, buildings: S.buildings, forests: S.forests, water: S.water, walls: S.walls, power: S.power,
    };
  }
  const ACT = {
    zin: () => { S.view.zoom = Math.min(6000, S.view.zoom * 2); redraw(); save(); },
    zout: () => { S.view.zoom = Math.max(0.8, S.view.zoom / 2); redraw(); save(); },
    world: () => flyTo(S.view.lat * 0.3, S.view.lon, 1),
    toplace: () => { if (S.place) flyTo(S.place.lat, S.place.lon, zoomFor(S.size)); else ctx.toast('Pick a place first'); },
    search: async () => {
      const q = ($('#rmQuery') || {}).value || '';
      const ll = /^\s*(-?\d+(?:\.\d+)?)\s*[, ]\s*(-?\d+(?:\.\d+)?)\s*$/.exec(q);
      if (ll) { const lat = +ll[1], lon = +ll[2]; if (Math.abs(lat) <= 90 && Math.abs(lon) <= 180) { pick(lat, lon, null); flyTo(lat, lon, zoomFor(S.size)); return; } }
      if (q.trim().length < 2) { ctx.toast('Type a place to search for'); return; }
      try { results = await ctx.call('realmap.search', { query: q.trim() }); } catch (e) { say(e.message, 'e'); return; }
      if (!results.length) ctx.toast('Nothing found. Try another spelling, or a bigger place nearby.');
      const el = $('#rmResults'); if (el) el.innerHTML = resultsHtml();
      if (results.length === 1) ACT.result(0);
      redraw();
    },
    result: (v) => {
      const r = results[+v];
      if (!r) return;
      S.nameEdited = false;
      pick(r.lat, r.lon, r.name);
      flyTo(r.lat, r.lon, zoomFor(S.size));
    },
    peek: async () => {
      if (!S.place) return;
      const btn = root.querySelector('[data-rm="peek"]'); if (btn) { btn.disabled = true; btn.textContent = 'Downloading heights…'; }
      try {
        const r = await ctx.call('realmap.peek', { lat: S.place.lat, lon: S.place.lon, size: S.size });
        peek = r;
        const img = new Image();
        img.onload = () => { peekImg = img; redraw(); };
        img.src = r.image;
        if (r.missing) say(`${r.missing} height tiles couldn't be downloaded for the look.`, 'w');
        flyTo(S.place.lat, S.place.lon, zoomFor(S.size) * 2.2);
      } catch (e) { say(e.message, 'e'); }
      paintSide();
    },
    build: () => {
      if (!S.place) return ctx.toast('Pick a place first');
      if (!validName(S.name)) return ctx.toast('Fix the world name first');
      return run('build', async () => {
        const existing = st && st.maps && st.maps.find((m) => m.name.toLowerCase() === S.name.toLowerCase());
        if (existing && !(await ctx.ask(`There's already a map called ${existing.name}. Make it again from scratch (its files are replaced)?`))) return;
        opened = await ctx.call('realmap.build', options());
        loot = null; lootBase = null;
        say(`Made ${opened.info.options.title || opened.name}: ${(opened.info.stats['buildings placed'] || 0)} buildings, ${(opened.info.stats.trees || 0).toLocaleString()} trees. Next: pack and install it below.`);
        setTimeout(() => { const r = $('#rmResult'); if (r) r.scrollIntoView({ behavior: 'smooth', block: 'start' }); }, 50);
      });
    },
    cancel: async () => { try { (await ctx.call('realmap.cancel')).forEach((t) => ctx.toast(t)); } catch (e) { say(e.message, 'e'); } },
    scan: () => run('scan', async () => {
      if (!(await ctx.ask('Measure DayZ\'s buildings now? This starts your DayZ Server by itself for a few minutes (its window shows) and stops it when done.'))) return;
      const r = await ctx.call('realmap.scan');
      r.log.forEach((t) => say(t));
    }),
    recheck: () => refresh(),
    pack: () => {
      if (!opened) return;
      return run('pack', async () => {
        const r = await ctx.call('realmap.pack', { name: opened.name });
        r.log.forEach((t) => say(t));
        opened = r.map;
        say(`@${opened.name} is ready. Click Start server, then Join.`);
      });
    },
    server: async () => { if (!opened) return; try { (await ctx.call('realmap.server', { name: opened.name })).forEach((t) => say(t)); } catch (e) { say(e.message, 'e'); } refresh(); },
    join: async () => { if (!opened) return; try { (await ctx.call('realmap.join', { name: opened.name })).forEach((t) => say(t)); } catch (e) { say(e.message, 'e'); } },
    navwiki: () => ctx.call('shell.url', { url: NAVMESH_WIKI }).catch(() => {}),
    navmesh: () => {
      if (!opened) return;
      return run('navmesh', async () => {
        if (!(await ctx.ask('Make the navigation mesh now? DayZ\'s diag server and NavMeshGenerator open by themselves; leave them alone until it says it\'s done. Then the map is packed again.'))) return;
        const r = await ctx.call('realmap.navmesh', { name: opened.name });
        r.log.forEach((t) => say(t));
        opened = r.map;
        say(`The navigation mesh of @${opened.name} is in the map. Start the server and join to try it.`);
      });
    },
    folder: () => { if (opened) ctx.call('shell.open', { path: opened.dir }).catch((e) => say(e.message, 'e')); },
    open: async (v) => {
      if (loot && loot.dirty && loot.name !== v && !(await ctx.ask(`The loot tiers of ${loot.name} aren't saved. Show ${v} anyway (the painting is lost)?`))) return;
      try { opened = await ctx.call('realmap.open', { name: v }); paintRest(); } catch (e) { say(e.message, 'e'); }
    },
    lbrush: (v) => { S.lootBrush = +v; save(); lootSide(); },
    lmode: (v) => { S.lootMode = v; save(); lootSide(); },
    lview: (v) => { S.lootView = v; save(); paintLoot(); },
    lundo: () => { if (loot && lootUndo.length) { loot.paint = lootUndo.pop(); lootChanged(); lootSide(); } },
    lclear: async () => {
      if (!loot || !loot.paint || !loot.paint.some((v) => v)) { ctx.toast('Nothing is painted'); return; }
      if (!(await ctx.ask('Rub out all your painting, so every tier is the one the app worked out?'))) return;
      lootUndo.push(loot.paint.slice());
      loot.paint.fill(0);
      lootChanged(); lootSide();
    },
    lpreset: (v) => {
      if (!loot || !loot.settings) return;
      const [a, b] = String(v).split(',').map(Number);
      loot.settings.tier1 = a; loot.settings.tier2 = b;
      loot.dirty = true; lootDraw(); lootSide();
    },
    lsave: async () => {
      if (!loot || !loot.paint || lootBusy) return;
      lootBusy = true;
      const btn = $('[data-rm="lsave"]'); if (btn) { btn.disabled = true; btn.textContent = 'Saving…'; }
      try {
        const r = await ctx.call('realmap.lootSave', { name: loot.name, paint: toB64(loot.paint), settings: loot.settings });
        r.log.forEach((t) => say(t));
        loot.dirty = false;
      } catch (e) { say(e.message, 'e'); }
      lootBusy = false;
      lootSide();
    },
    again: () => {
      const o = opened && opened.info && opened.info.options;
      if (!o) return;
      Object.assign(S, { name: o.name, title: o.title, size: o.size, highDetail: !!o.highDetail, heightScale: o.heightScale, trees: o.treeDensity, seed: o.seed,
        roads: o.roads, trails: o.trails, buildings: o.buildings, forests: o.forests, water: o.water, walls: o.walls, power: o.power, nameEdited: true });
      S.place = { lat: o.lat, lon: o.lon, label: o.title };
      save(); paintSide(); flyTo(o.lat, o.lon, zoomFor(o.size));
    },
    delete: async (v) => {
      if (!(await ctx.ask(`Delete the map ${v} from this PC? (Copies already on your server or game folder stay.)`))) return;
      try { st = await ctx.call('realmap.delete', { name: v }); if (opened && opened.name === v) opened = null; paintAll(); } catch (e) { say(e.message, 'e'); }
    },
  };

  function bindPage() {
    root.addEventListener('click', (e) => {
      const b = e.target.closest('[data-rm]');
      if (!b || b.disabled) return;
      if (b.tagName === 'A') e.preventDefault();
      const f = ACT[b.dataset.rm];
      if (f) f(b.dataset.v);
    });
    root.addEventListener('input', (e) => {
      const el = e.target, k = el.dataset.rmk;
      if (el.dataset.lk) { lootInput(el); return; }
      if (!k) return;
      if (el.type === 'checkbox') S[k] = el.checked;
      else if (k === 'name') {
        S.name = el.value.trim(); S.nameEdited = true;
        const h = $('#rmNameHint');
        if (h) h.innerHTML = validName(S.name) ? 'The mod (@' + esc(S.name) + '), world and mission name. Letters, numbers and _.' : '<span class="bad">Start with a letter; use only letters, numbers and _ (32 at most).</span>';
        const b = root.querySelector('[data-rm="build"]'); if (b) b.disabled = !(S.place && validName(S.name) && !busy());
      } else if (k === 'title') { S.title = el.value; S.nameEdited = true; }
      else if (k === 'size') { S.size = +el.value; if (S.size < 10240) S.highDetail = false; paintSide(); redraw(); }
      else if (k === 'seed') S.seed = Math.max(1, Math.round(+el.value || 1));
      else {
        S[k] = +el.value;
        const out = $(k === 'trees' ? '#rmTreesV' : '#rmHillsV');
        if (out) out.textContent = Math.round(S[k] * 100) + '%';
      }
      save();
    });
    root.addEventListener('keydown', (e) => {
      if (e.key === 'Enter' && e.target.id === 'rmQuery') { e.preventDefault(); ACT.search(); }
    });
  }

  function mount(el, c) {
    if (ro) { ro.disconnect(); ro = null; }
    fly = null;
    root = el; ctx = c || ctx;
    if (!root) { cv = null; return; }
    cv = root.querySelector('#rmGlobe');
    paintAll();
    bindGlobe();
    bindPage();
    redraw();
    refresh();
  }

  // a progress message from the desktop app
  function progress(m) {
    if (!job) job = { job: m.job, fraction: 0, text: '' };
    job.job = m.job; job.fraction = m.fraction; job.text = m.text;
    const bar = $('#rmBar'), t = $('#rmJobText');
    if (bar && t) { bar.style.width = Math.round(m.fraction * 100) + '%'; bar.parentElement.setAttribute('aria-valuenow', Math.round(m.fraction * 100)); t.textContent = m.text; }
    else paintJob();
  }

  window.DZRealMap = { html, mount, progress, nameFrom };
})();
