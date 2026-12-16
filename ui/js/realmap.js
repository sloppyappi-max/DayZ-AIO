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
    ['fillTowns', 'Fill in missing houses', 'Where OpenStreetMap has the streets of a housing area but no houses drawn, houses are put along them like real plots (with sheds, garden trees and fences).'],
    ['satTrees', 'Trees from the satellite picture', 'Woods, tree rows, gardens and river banks where the satellite picture shows trees, also where OpenStreetMap has no wood drawn. Downloads the picture of the map (Sentinel-2 cloudless by EOX, about 7 to 10 m a pixel, the same as the globe\'s).'],
    ['satColours', 'Real colours from the satellite picture', 'The ground\'s colours from the satellite picture of the place: fields, meadows, woods and towns as they really look from above (what you see in the distance and from the air). Roads and paths keep their own colour. Downloads the picture (Sentinel-2 cloudless by EOX).'],
    ['wrecks', 'Abandoned car wrecks', 'Now and then a wrecked car, van or truck at the edge of a road (more on main roads) and a few in car parks, lying on the ground with DayZ\'s loot spots in them. Uses the wrecks the building scan found on Bohemia\'s maps.'],
    ['details', 'Street lamps, bus stops and more', 'Street lamps along town streets, and the bus stops, benches, playgrounds, fuel pumps and bins OpenStreetMap has (bus stops, benches, toys and pumps need the building scan). They stand beside the road on the ground, never on it.'],
    ['townGround', 'Pavements, yards and driveways', 'Pavements along town streets, concrete around shops, offices, factories and blocks of flats, and a driveway from each house to its street (dirt in villages). Car parks and squares are concrete as well.'],
    ['dressing', 'Yards like Bohemia\'s', 'Around each building, the fences, sheds, wood piles, wrecks, bins and garden trees Bohemia put around the same building on its own maps (needs the building scan). Nothing is put on roads, water or other buildings, or floating.'],
    ['livonia', 'Livonia\'s buildings and trees', 'Use the buildings, trees and bushes of Livonia too (from the building scan). Livonia looks like Chernarus: Eastern Europe.'],
    ['sakhal', 'Sakhal\'s buildings and trees', 'Use the buildings of Sakhal too (from the building scan). They are picked less often south of the far north, and Sakhal\'s trees are only used in the north, nothing snowy in warm places.'],
    ['nasdara', 'Nasdara\'s buildings and trees (Takistan style)', 'Use Nasdara\'s Takistan-style mud-brick and stone buildings and dry-land plants (from the building scan). They are used in dry lands (North Africa, the Middle East, Central Asia), where they are picked before the European ones.'],
  ];
  const NAVMESH_WIKI = 'https://community.bistudio.com/wiki/DayZ:Generating_navigation_mesh';

  // ------------------------------------------------------------ state
  const S = Object.assign({
    place: null, name: 'RealMap', title: '', nameEdited: false, size: 5120, highDetail: false,
    heightScale: 1, trees: 1, seed: 1, roads: true, trails: true, buildings: true, forests: true, water: true, walls: true, power: true, fillTowns: true, satTrees: true, details: true,
    dressing: true, townGround: true, satColours: true, wrecks: true, livonia: true, sakhal: true, nasdara: true,
    view: { lon: 10, lat: 30, zoom: 1 }, globeLook: 'satellite', terrain3d: true,
    lootBrush: 1, lootSize: 6, lootMode: 'brush', lootView: 'tiers', lootLines: true, lootHouses: true, playNav: true,
  }, loadState());
  let ctx = null, root = null, cv = null, raf = 0, ro = null;
  let st = null;          // what the desktop app says: folders, tools, scan, maps, busy
  let results = [];       // search results
  let job = null;         // { job, fraction, text } while something runs
  let jobEnd = null;      // { job, bad, text, fraction, step } after a job failed or was stopped, until closed (or the next job)
  let jobEndTimer = 0;
  let opened = null;      // the map shown below (realmap.open result)
  let peek = null;        // { lat, lon, size, image, lowest, highest, sea }
  let peekImg = null;
  let log = [];
  let hover = null;
  let partsOpen = false;  // '3. What goes on it' opened
  let playing = false, playWaiting = false, playStop = false; // Play it in DayZ: running, waiting for the server, Stop clicked
  let fly = null;
  let saveTimer = 0;
  // the detailed globe (js/streetmap.js) over the simple one, once it has drawn; the simple one when it can't be shown
  let street = null, streetShown = false, streetSeq = 0, synced = {}, streetBroke = '';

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
    if (RESERVED.test(n)) n = n + 'Map';
    return validName(n) ? n : 'RealMap';
  }
  // DayZ's own maps (a map's mission, dayzOffline.<name>, would replace theirs) and folder names DayZ uses: as MissionWriter.ReservedNames
  const RESERVED = /^(chernarusplus|chernarus|enoch|livonia|sakhal|empty|dz|bin|core|temp|scripts|a3|ca|mods|missions)$/i;
  const validName = (n) => /^[A-Za-z][A-Za-z0-9_]{0,31}$/.test(n) && !RESERVED.test(n);
  const nameHint = (n) => validName(n) ? 'The mod (@' + esc(n) + '), world and mission name. Letters, numbers and _.'
    : RESERVED.test(n) ? '<span class="bad">DayZ itself uses that name (one of its maps, or a folder of the game). Pick another, like ' + esc(n) + 'Map.</span>'
      : '<span class="bad">Start with a letter; use only letters, numbers and _ (32 at most).</span>';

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
    V.w = w; V.h = h;
    if (street) syncStreet();
    if (streetShown) return;
    const g = cv.getContext('2d');
    g.setTransform(dpr, 0, 0, dpr, 0, 0);
    setView();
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
    return Math.max(1, Math.min(6000, (0.28 * EARTH_R) / (size * 0.44)));
  }
  function flyTo(lat, lon, zoom) {
    if (streetShown) { street.flyTo(lat, lon, zoom); return; }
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
    cv.addEventListener('pointerleave', () => { const xy = $('#rmXY'); if (xy) xy.textContent = xyHint(); });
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

  // ------------------------------------------------------------ the detailed globe
  const lookable = () => !!(window.DZStreetMap && !window.DZStreetMap.can());
  const xyHint = () => streetShown ? 'Click to pick' + (S.terrain3d ? ' · right-drag to tilt' : '') : 'Drag to turn · scroll to zoom · click to pick';
  function stopStreet() {
    streetSeq++;
    if (street) street.destroy();
    street = null; synced = {};
    showStreet(false);
  }
  async function startStreet() {
    stopStreet();
    streetBroke = '';
    const host = $('#rmStreet');
    if (!host || S.globeLook === 'simple' || !lookable()) { paintLook(); return; }
    const my = streetSeq;
    let sm = null;
    paintLook();
    try {
      sm = await window.DZStreetMap.create(host, {
        desktop: !!ctx.DESKTOP, view: S.view, mode: S.globeLook, terrain: S.terrain3d,
        onPick: (lat, lon) => pick(lat, lon, null),
        onHover: (at) => { const xy = $('#rmXY'); if (xy) xy.textContent = at ? fmtLL(at.lat, at.lon) : xyHint(); },
        onView: (v) => { if (my !== streetSeq || !streetShown) return; S.view = v; clearTimeout(saveTimer); saveTimer = setTimeout(save, 300); },
        // shown once it has drawn, where the simple globe is now
        onReady: () => { if (my !== streetSeq || !street) return; street.jump(S.view.lat, S.view.lon, S.view.zoom); showStreet(true); },
        onFail: (why) => streetFailed(my, why),
        onNote: (t) => ctx.toast(t),
      });
    } catch (e) { streetFailed(my, e.message); return; }
    if (my !== streetSeq || !root) { sm.destroy(); return; }
    street = sm;
    syncStreet();
  }
  function streetFailed(my, why) {
    if (my !== streetSeq) return;
    stopStreet();
    streetBroke = why;
    paintLook();
    if (root) ctx.toast(`The detailed globe can't be shown: ${why}. This is the simple globe; click Satellite or Street map to try again.`);
  }
  function showStreet(on) {
    streetShown = on;
    const host = $('#rmStreet');
    if (host) host.classList.toggle('on', on);
    if (cv) cv.style.visibility = on ? 'hidden' : '';
    const xy = $('#rmXY'); if (xy) xy.textContent = xyHint();
    paintLook();
    if (!on) { S.view.zoom = Math.max(0.8, Math.min(6000, S.view.zoom)); redraw(); }
  }
  // the map's square, the search results and the look at the heights, on the detailed globe (only what changed)
  function syncStreet() {
    const p = S.place;
    const placeKey = p ? [p.lat, p.lon, S.size].join() : '';
    if (synced.place !== placeKey) {
      synced.place = placeKey;
      street.setPlace(p ? { center: [p.lon, p.lat], corners: corners().map((q) => [q.lon, q.lat]), label: `${km(S.size)} × ${km(S.size)}` } : null);
    }
    if (synced.results !== results) { synced.results = results; street.setResults(results); }
    const pk = peekImg && peek && p && peek.lat === p.lat && peek.lon === p.lon && peek.size === S.size ? peekImg : null;
    if (synced.peek !== pk) { synced.peek = pk; street.setPeek(pk ? { img: pk, corners: corners().map((q) => [q.lon, q.lat]) } : null); }
  }
  function lookHtml() {
    if (!lookable()) return '';
    const now = S.globeLook === 'simple' || streetBroke ? 'simple' : S.globeLook;
    const b = (v, label, tip) => `<button class="small" data-rm="look" data-v="${v}" aria-pressed="${now === v}" title="${esc(tip)}">${label}</button>`;
    return b('satellite', 'Satellite', 'Satellite pictures of the whole Earth (10 m per pixel), with every road, track and footpath on top') +
      b('map', 'Street map', 'The OpenStreetMap street map: roads, tracks, footpaths, buildings, woods, water and place names') +
      b('simple', 'Simple globe', 'A plain globe with coasts and borders. Needs no internet') +
      `<button class="small" data-rm="terrain" aria-pressed="${!!S.terrain3d}" ${now === 'simple' ? 'disabled' : ''} title="Real hills and valleys in 3D. Drag with the right mouse button (or two fingers) to tilt and turn the view">3D terrain</button>`;
  }
  function paintLook() { const el = $('#rmLook'); if (el) el.innerHTML = lookHtml(); }

  function pick(lat, lon, label) {
    if (Math.abs(lat) > 82) { ctx.toast('Pick a place between 82° north and 82° south: there are no height data closer to the poles.'); return; }
    S.place = { lat: +lat.toFixed(6), lon: +lon.toFixed(6), label: label || '' };
    if (label && !S.nameEdited) { S.name = nameFrom(label); S.title = String(label).split(',')[0].trim().slice(0, 60); }
    if (!label && !S.nameEdited) S.title = '';
    peek = null; peekImg = null;
    save();
    paintNext();
    paintSide();
    redraw();
  }

  // ------------------------------------------------------------ page
  function html(c) {
    ctx = c;
    return `<div id="rmRoot" class="rm">
      <div id="rmNext"></div>
      <div class="rm-top">
        <div class="card wide rm-globe">
          <div class="globewrap">
            <canvas id="rmGlobe" tabindex="0" aria-label="Globe. Drag to turn, scroll to zoom, click to pick the centre of your map. Arrow keys turn it, + and - zoom, Enter picks the middle."></canvas>
            <div id="rmStreet" class="rm-street"></div>
            <div id="rmLook" class="rm-look" role="group" aria-label="How the globe looks"></div>
            <div class="rm-zoom"><button class="small" data-rm="zin" aria-label="Zoom in" title="Zoom in">+</button><button class="small" data-rm="zout" aria-label="Zoom out" title="Zoom out">−</button><button class="small" data-rm="world" title="Zoom out to see the whole Earth">Whole Earth</button><button class="small" data-rm="toplace" title="Fly to the place you picked for your map">My place</button></div>
            <div class="mapxy" id="rmXY">Drag to turn · scroll to zoom · click to pick</div>
          </div>
        </div>
        <div id="rmSide" class="rm-side"></div>
      </div>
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
          <label class="field"><span>World name</span><input type="text" data-rmk="name" value="${esc(S.name)}" spellcheck="false" maxlength="32"><small class="hint" id="rmNameHint">${nameHint(S.name)}</small></label>
          <label class="field"><span>Name shown in game</span><input type="text" data-rmk="title" value="${esc(S.title)}" maxlength="60" placeholder="${esc(S.name)}"></label>
        </div>
      </div>
      <div class="card">
        <h3>3. What goes on it</h3>
        <div class="grid two">
          <label class="field"><span>Trees: <b id="rmTreesV">${Math.round(S.trees * 100)}%</b></span><input type="range" min="0" max="2" step="0.1" value="${S.trees}" data-rmk="trees"><small class="hint">How thick the woods are. 100% is like DayZ's own forests.</small></label>
          <label class="field"><span>Hills: <b id="rmHillsV">${Math.round(S.heightScale * 100)}%</b></span><input type="range" min="0.25" max="3" step="0.05" value="${S.heightScale}" data-rmk="heightScale"><small class="hint">100% is the real height. More makes hills steeper.</small></label>
        </div>
        <details id="rmParts" class="more" ${partsOpen ? 'open' : ''}><summary>${partsText()}</summary>
          <div class="chips">${PARTS.map(([k, label, sub]) => `<label title="${esc(sub)}"><input type="checkbox" data-rmk="${k}" ${S[k] ? 'checked' : ''}>${label}</label>`).join('')}</div>
          <div class="grid two" style="margin-top:12px">
            <label class="field"><span>Variation</span><input type="number" min="1" max="999999" step="1" value="${S.seed}" data-rmk="seed"><small class="hint">Another number places trees, bushes and look-alike buildings differently.</small></label>
            ${S.size >= 10240 ? `<label class="check"><input type="checkbox" data-rmk="highDetail" ${S.highDetail ? 'checked' : ''}><span><b>Sharper ground</b><small>Twice the ground texture detail. Much bigger files and longer packing.</small></span></label>` : ''}
          </div>
        </details>
      </div>
      <div class="card">
        <h3>4. Make it</h3>
        ${d ? `<div class="row"><button class="primary big" data-rm="build" ${p && validName(S.name) && !busy() ? '' : 'disabled'}>Make the map</button>${busy() ? '<button data-rm="cancel">Stop</button>' : ''}</div>
          <p class="hint" style="margin-top:8px">Downloads the real heights (AWS Terrain Tiles) and the roads, buildings, water and woods (OpenStreetMap), then builds the DayZ map from them. Downloads are kept, so making it again is faster.</p>`
        : '<p class="hint">Making maps needs the Windows app (DayZAIO.exe): it downloads the real heights and map data and writes the map files on your PC. You can still look around the globe here.</p>'}
      </div>`;
  }
  /** '3. What goes on it' folded: how many of the switches are on, and which are off. */
  function partsText() {
    const off = PARTS.filter(([k]) => !S[k]).map(([, label]) => label);
    return `<span>${off.length ? `${PARTS.length - off.length} of ${PARTS.length} things are on. Off: ${esc(off.join(', '))}.`
      : `Everything is on (${PARTS.length} things: roads, buildings, woods, water, yards…).`} <span class="link">Change</span></span>`;
  }
  function resultsHtml() {
    if (!results.length) return '';
    return results.slice(0, 8).map((r, i) => `<button class="it" data-rm="result" data-v="${i}">${esc(r.name.split(',')[0])}<small>${esc(r.name.split(',').slice(1).join(',').trim() || r.detail || '')}</small></button>`).join('');
  }
  function busy() { return !!(job || (st && st.busy)); }

  const JOB_WHAT = { build: 'Making the map', pack: 'Packing the map', scan: 'Measuring DayZ\'s buildings', navmesh: 'Making the navigation mesh', play: 'Starting your map' };
  // the steps of each job, by the step name the desktop app sends
  const JOB_STEPS = {
    build: [['heights', 'Real ground heights'], ['osm', 'Roads, buildings and forests from OpenStreetMap'], ['build', 'Building the world'], ['write', 'Writing the map files'], ['mission', 'Server mission']],
    pack: [['pack', 'Packing']],
  };
  function stepLabel(kind, step) {
    const list = JOB_STEPS[kind] || [];
    const i = list.findIndex((x) => x[0] === step);
    return i < 0 ? '' : list.length > 1 ? `Step ${i + 1} of ${list.length}: ${list[i][1]}` : list[i][1];
  }
  function clock(ms) {
    const t = Math.max(0, Math.floor(ms / 1000)), h = Math.floor(t / 3600), m = Math.floor((t % 3600) / 60), sec = String(t % 60).padStart(2, '0');
    return h ? `${h}:${String(m).padStart(2, '0')}:${sec}` : `${m}:${sec}`;
  }
  let clockTimer = 0;
  function tickClock() {
    const c = document.getElementById('rmJobClock');
    if (!job || !c) { clearInterval(clockTimer); clockTimer = 0; return; }
    c.textContent = clock(Date.now() - job.started);
  }
  function jobEndHtml() {
    const e = jobEnd, pct = Math.round((e.fraction || 0) * 100);
    const what = JOB_WHAT[e.job] || 'The job';
    const head = e.bad ? `${what} failed` : `${what}: stopped`;
    const where = [e.stepName, e.took ? `after ${e.took}` : ''].filter(Boolean).join(', ');
    const full = `${head} at ${pct}%${where ? ` (${where})` : ''}${e.step ? `, while: ${e.step}` : ''}. ${e.text}`;
    return `<div class="tj-row"><b class="tj-head">${esc(head)}</b><span class="tj-pct">at ${pct}%</span>${where ? `<span class="tj-step">${esc(where)}</span>` : ''}<span style="flex:1"></span>
      ${e.bad ? '<button class="small" data-tj="copy" data-tip="Copies the error, with how far it got, so you can paste it into a message.">Copy</button>' : ''}
      <button class="small" data-tj="close" aria-label="Close" data-tip="Hides this message.">✕</button></div>
      <div class="tj-msg" id="rmJobText" title="${esc(full)}">${esc(e.text)}</div>
      <div class="bar" role="progressbar" aria-label="${esc(head)}" aria-valuemin="0" aria-valuemax="100" aria-valuenow="${pct}"><i style="width:${pct}%"></i></div>`;
  }
  function jobHtml() {
    if (!job) return jobEnd ? jobEndHtml() : '';
    const pct = Math.round((job.fraction || 0) * 100);
    const what = JOB_WHAT[job.job] || 'Working';
    // shown in the top bar, so it stays in view while the page scrolls (and on other pages)
    const sl = stepLabel(job.job, job.step);
    return `<div class="tj-row"><b>${what}</b><span class="tj-pct" id="rmJobPct">${pct}%</span><span class="tj-step" id="rmJobStep">${esc(sl)}</span><span style="flex:1"></span>
      <span class="tj-clock" id="rmJobClock" data-tip="How long it has been running.">${clock(Date.now() - job.started)}</span>
      <button class="small" data-tj="cancel" data-tip="Stops what's running. Anything it had finished is kept.">Stop</button></div>
      <div class="tj-msg" id="rmJobText" title="${esc(job.text || '')}">${esc(job.text || '')}</div>
      <div class="bar" role="progressbar" aria-label="${what}" aria-valuemin="0" aria-valuemax="100" aria-valuenow="${pct}"><i id="rmBar" style="width:${pct}%"></i></div>`;
  }

  const STAT_TILES = [['buildings placed', 'buildings'], ['trees', 'trees'], ['bushes', 'bushes'], ['road pieces', 'road pieces'], ['rivers and streams km', 'km of rivers'],
    ['railway km', 'km of railway'], ['wall, fence and hedge pieces', 'wall and fence pieces'], ['power poles', 'power poles'], ['houses filled in', 'houses filled in'], ['trees from the satellite picture', 'trees from the satellite picture'], ['woods from the satellite picture (ha)', 'ha of woods from the satellite picture'], ['street things', 'lamps, bus stops and more'], ['driveways', 'driveways'], ['car wrecks', 'car wrecks'], ['things around buildings (like on Bohemia\'s maps)', 'things in yards'], ['kinds of trees and bushes', 'kinds of trees and bushes'],
    ['buildings from Livonia', 'buildings from Livonia'], ['buildings from Sakhal', 'buildings from Sakhal'], ['buildings from Nasdara (Takistan style)', 'buildings from Nasdara'], ['place names', 'place names'],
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
          ${ctx.DESKTOP ? `<div class="rm-3d"><button class="primary" data-rm="edit3d" ${busy() || !window.DZMap3D ? 'disabled' : ''} title="Fly over the map in 3D and move, turn, add or delete buildings, trees and anything else, paint forests and shape the ground">Edit in 3D</button>
            <small class="hint">${(opened.status || {}).edits3d ? `Your 3D changes are in this map${i.edited ? ' (saved ' + esc(new Date(i.edited).toLocaleString()) + ')' : ''}; they stay when you make the map again.` : 'Move, add or delete objects and shape the ground, like Bohemia\'s Buldozer but easier.'}</small></div>` : ''}
          <div class="row"><button class="small" data-rm="folder">Open its folder</button><button class="small ghost" data-rm="again">Use these settings again</button></div>
        </div>
      </div>
      ${(i.notes || []).map((n) => `<div class="msg w">${esc(n)}</div>`).join('')}
      ${(i.log || []).length ? `<details><summary>What the mission got</summary>${i.log.map((l) => `<div class="msg ok">${esc(l)}</div>`).join('')}</details>` : ''}
      <p class="hint" style="margin-top:10px">Map data © OpenStreetMap contributors (ODbL); heights from AWS Terrain Tiles${(o.satelliteTrees !== false && o.forests !== false) || o.satelliteColours !== false ? '; ground colours and trees from Sentinel-2 cloudless by EOX (contains modified Copernicus Sentinel data)' : ''}. If you share the map, say so in its description.</p>
    </div>`;
  }

  /** What a map still needs before it can be played: packing (and installing), and its navigation mesh. */
  function mapNeeds(m) {
    const status = (m && m.status) || {}, info = (m && m.info) || {};
    // a navmesh made before the map was made again doesn't fit it
    const navOld = !!(status.navmesh && info.made && (!info.navmesh || new Date(info.navmesh) < new Date(info.made)));
    // changes saved in the 3D editor since the map was last packed (or its navmesh made) aren't in DayZ yet
    const packOld = !!(status.packed && info.edited && (!info.packed || new Date(info.packed) < new Date(info.edited)));
    const navEdited = !!(status.navmesh && !navOld && info.edited && info.navmesh && new Date(info.navmesh) < new Date(info.edited));
    return { navOld, packOld, navEdited, pack: !status.packed || packOld || !status.onServer || !status.onGame, nav: !status.navmesh || navOld || navEdited };
  }
  /** What Play it in DayZ is going to do, in words. */
  function playPlan(m) {
    const n = mapNeeds(m), nav = n.nav && S.playNav !== false;
    return [n.pack && 'pack the map and install it on your server and in DayZ', nav && 'make its navigation mesh', 'start your DayZ Server on it',
      'join it with DayZ as soon as it has loaded'].filter(Boolean);
  }
  const sentence = (list) => (list.length > 1 ? list.slice(0, -1).join(', ') + ' and ' + list[list.length - 1] : list[0] || '');

  function stepsHtml() {
    if (!ctx.DESKTOP) return '';
    const s = st || {}, m = opened, name = m ? m.name : S.name, status = (m && m.status) || {}, info = (m && m.info) || {};
    const { navOld, packOld, navEdited } = mapNeeds(m);
    const scanN = s.scan ? s.scan.buildings : 0;
    const scanW = (s.scan && s.scan.worlds) || [], serverW = (s.scan && s.scan.serverWorlds) || [];
    // a scan of only some of the server's maps (or from before every map was scanned)
    const scanMissing = scanN > 0 && serverW.filter((x) => !scanW.includes(x));
    const scanMaps = serverW.length ? serverW.join(', ') : 'every DayZ map your server has (Chernarus, Livonia, Sakhal, Nasdara)';
    const item = (state, title, detail, btn) => `<li class="ck-${state}"><span class="ck-i" aria-hidden="true">${state === 'ok' ? '✓' : state === 'bad' ? '!' : '○'}</span>
        <div class="ck-t"><b>${title}</b><small>${detail}</small></div>${btn || ''}</li>`;
    const free = !busy();
    const plan = m ? playPlan(m) : [];
    const why = !s.server ? 'Set your DayZ Server folder on the <b>Test in DayZ</b> page first.' : !m ? 'Make a map first (above).' : `One click: the app will ${esc(sentence(plan))}. What's already done is skipped.`;
    const scanState = s.scan && s.scan.old ? 'bad' : scanN > 0 ? 'ok' : 'todo';
    const scanText = s.scan && s.scan.old ? 'Your scan is from an older version (buildings could float): scan again, then make the map again.'
      : scanN > 0 ? `${scanN} buildings measured${scanW.length ? ' from ' + esc(scanW.join(', ')) : ''}${scanMissing && scanMissing.length ? `. Scan again to add ${esc(scanMissing.join(', '))}` : ''}.`
        : 'Not done yet: without it the map only uses the buildings whose sizes come with the app.';
    const toolsOk = s.tools && !s.workDrive;
    return `<div class="card wide"><h3>Put it in DayZ</h3>
      <div class="play">
        <button class="primary big" data-rm="play" ${m && s.server && free ? '' : 'disabled'} data-tip="Does every step below that isn't done yet, then starts your DayZ Server on the map and joins it.">▶ Play it in DayZ</button>
        <div class="play-t"><p>${why}</p>
          ${m && mapNeeds(m).nav ? `<label class="check"><input type="checkbox" data-rmk="playNav" ${S.playNav !== false ? 'checked' : ''}><span><b>Make the navigation mesh too</b><small>So infected and animals can walk the map. It opens DayZ's diag server and NavMeshGenerator by itself: leave them alone until it's done.</small></span></label>` : ''}</div>
      </div>
      <ul class="checklist">
        ${item(scanState, 'DayZ\'s buildings measured', scanText, `<button class="small ghost" data-rm="scan" ${s.server && free && !s.serverRunning ? '' : 'disabled'} data-tip="Starts your DayZ Server on each of its maps in turn (10 to 30 minutes each) and measures every building, tree and bush, so buildings stand exactly on the ground. Make the map again afterwards.">${scanN ? 'Scan again' : 'Scan'}</button>`)}
        ${item(toolsOk ? 'ok' : 'bad', 'DayZ Tools and the P: drive', toolsOk ? 'Ready.' : s.workDrive ? esc(s.workDrive) : 'DayZ Tools isn\'t installed (free in Steam → Library → Tools).', `<button class="small ghost" data-rm="recheck" data-tip="Looks again for DayZ Tools and the P: drive.">Check again</button>`)}
        ${item(status.packed && !packOld && status.onServer && status.onGame ? 'ok' : packOld ? 'bad' : 'todo', 'Packed and installed', packOld ? 'Your 3D changes aren\'t in it yet.' : status.packed ? `Packed${status.onServer ? ', on your server' : ''}${status.onGame ? ' and in DayZ' : ''}. It has its own ${esc(status.cfg || 'dzmm_' + String(name).toLowerCase() + '.cfg')}; your serverDZ.cfg isn't changed.` : m ? 'Not yet.' : 'Make a map first.',
          `<button class="small ghost" data-rm="pack" ${m && toolsOk && free ? '' : 'disabled'} data-tip="Converts the textures, packs @${esc(name)} with Addon Builder, signs it and copies it and its mission to your DayZ Server and DayZ folders.">${status.packed ? 'Pack again' : 'Pack'}</button>`)}
        ${item(status.navmesh && !navOld && !navEdited ? 'ok' : navOld || navEdited ? 'bad' : 'todo', 'Navigation mesh', status.navmesh && !navOld && !navEdited ? 'Made' + (info.navmesh ? ' ' + esc(new Date(info.navmesh).toLocaleDateString()) : '') + '.' : navOld ? 'Made for the old map: make it again.' : navEdited ? 'Made before your 3D changes: make it again.' : m ? 'Not made yet: infected and animals can\'t walk the map without it.' : 'Make a map first.',
          `<button class="small ghost" data-rm="navmesh" ${status.onGame && toolsOk && free ? '' : 'disabled'} data-tip="Starts DayZ's diag server with your map, opens NavMeshGenerator, clicks through it and packs the map again with the navmesh.">${status.navmesh && !navOld ? 'Make again' : 'Make'}</button>`)}
        ${item(s.serverRunning ? 'ok' : 'todo', 'Your DayZ Server', s.serverRunning ? 'Running.' : 'Stopped.',
          `<span class="btns"><button class="small ghost" data-rm="server" ${status.onServer && !s.serverRunning && free ? '' : 'disabled'}>Start</button><button class="small ghost" data-rm="join" ${status.onGame && free ? '' : 'disabled'}>Join</button></span>`)}
      </ul>
      <details class="more"><summary>What each step does</summary>
        <p class="hint"><b>Measuring DayZ's buildings</b> (once) starts your DayZ Server on each of its maps in turn (${esc(scanMaps)}; 10 to 30 minutes each) with a small mission that measures every DayZ building, how deep Bohemia sets it into the ground, every kind of tree and bush, and what Bohemia put around buildings, so every building stands exactly on the ground and towns look lived in, then stops it.</p>
        <p class="hint"><b>DayZ Tools</b> is free in Steam → Library → Tools. Packing needs its work drive mounted with the game data on it: in DayZ Tools, click Work Drive → Mount, then Extract Game Data (it takes a while the first time). Play asks to open DayZ Tools for you if P: isn't ready, and carries on by itself when it is.</p>
        <p class="hint"><b>Packing</b> converts the textures, packs @${esc(name)} with Addon Builder (big maps take a long time), signs it with your key, and copies it and its mission to your DayZ Server and DayZ folders.</p>
        <p class="hint"><b>The navigation mesh</b> starts DayZ's diag server with your map, an empty mission and its navmesh data server, waits until the map has loaded, opens NavMeshGenerator from DayZ Tools, clicks Connect Data Server (and OK), Generate and Save NavMesh in it, then packs the map again with the navmesh. If a click doesn't work on your PC, the progress line says which menu to click yourself, and the app carries on when the file is saved. <a href="#" data-rm="navwiki">Bohemia's guide</a></p>
        <p class="hint"><b>Playing</b> starts your DayZ Server on the map and waits until it has really loaded (the first start of a new map takes longer). If the server crashes while loading, the app repairs the map and starts it again; if that isn't enough, it offers to find what crashes it and fix that.</p>
      </details>
      ${log.length ? `<div class="rm-log">${log.slice(0, 6).map((l) => `<div class="msg ${l.kind}">${esc(l.text)}</div>`).join('')}${log.length > 6 ? `<details><summary>Older messages (${log.length - 6})</summary>${log.slice(6).map((l) => `<div class="msg ${l.kind}">${esc(l.text)}</div>`).join('')}</details>` : ''}</div>` : ''}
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
  let loot = null;        // { name, n, size, score, usage, paint, coast, spawn, settings, mission, dirty }
  let lootUndo = [];      // { paint, regions (JSON) } before each change
  let lootBusy = false;
  let lootBase = null;    // the preview image under the tiers
  let lootSel = -1;       // the tier zone picked in the list or on the map
  let lootNew = null;     // the points of a tier zone being drawn: [x, z, x, z…] in metres
  let lootLast = null;    // the tiers drawn last, for the readout under the mouse
  let lootCache = null;   // the tier map drawn last, without the zones' outlines
  const BOUND_DEFAULTS = { mode: 'share', dist1: 1500, dist2: 4000, dist4: 0, regions: [] };
  const clampInt = (v, lo, hi) => Math.max(lo, Math.min(hi, Math.round(+v || 0)));
  const dkm = (m) => (m >= 10000 ? Math.round(m / 1000) : Math.round(m / 100) / 10) + ' km';

  function fromB64(s) { const b = atob(s || ''); const a = new Uint8Array(b.length); for (let i = 0; i < b.length; i++) a[i] = b.charCodeAt(i); return a; }
  function toB64(a) { let s = ''; for (let i = 0; i < a.length; i += 0x8000) s += String.fromCharCode.apply(null, a.subarray(i, i + 0x8000)); return btoa(s); }

  /** The tier of every zone cell (0 = none), like the desktop app's LootTiers.Tiers: worked out, then the tier zones, then painting. */
  function lootTiers() {
    const L = loot, s = L.settings, out = new Uint8Array(L.n * L.n);
    const t1c = Math.max(0, Math.min(100, s.tier1)), t2c = Math.max(0, Math.min(100 - t1c, s.tier2));
    const t1 = t1c * 2.55, t2 = (t1c + t2c) * 2.55;
    const dist = s.mode === 'coast' ? L.coast : s.mode === 'spawns' ? L.spawn : null;
    const d1 = clampInt(s.dist1, 0, 100000), d2 = clampInt(s.dist2, d1, 100000), d4 = clampInt(s.dist4, 0, 100000);
    const reg = lootRegions();
    for (let i = 0; i < out.length; i++) {
      const p = L.paint[i];
      if (p >= 1 && p <= 4) { out[i] = p; continue; }
      if (p === NOLOOT || (L.usage[i] & SEA)) continue;
      let t;
      if (dist) {
        const d = dist[i];
        t = d < d1 ? 1 : d < d2 ? 2 : 3;
        if (d4 > 0 && d >= d4) t = 4;
      } else t = L.score[i] < t1 ? 1 : L.score[i] < t2 ? 2 : 3;
      if (s.militaryTier4 && (L.usage[i] & 2)) t = t === 1 ? 3 : 4;
      if (reg && reg[i]) t = reg[i] === NOLOOT ? 0 : reg[i];
      out[i] = t;
    }
    lootLast = out;
    return out;
  }
  // the tier zones on the grid (0 where there is none, a later zone over an earlier one), like LootTiers.RegionTiers
  let regionKey = '', regionMask = null;
  function lootRegions() {
    const L = loot, list = (L.settings.regions || []).filter((r) => r && r.on !== false && r.points && r.points.length >= 6);
    const key = L.n + '|' + L.size + '|' + JSON.stringify(list);
    if (key === regionKey) return regionMask;
    regionKey = key;
    if (!list.length) return (regionMask = null);
    const n = L.n, cell = L.size / n, mask = new Uint8Array(n * n);
    for (const reg of list) {
      const k = reg.points.length >> 1, xs = [], ys = [];
      for (let j = 0; j < k; j++) { xs.push(reg.points[2 * j] / cell); ys.push((L.size - reg.points[2 * j + 1]) / cell); }
      const r0 = Math.max(0, Math.floor(Math.min(...ys))), r1 = Math.min(n - 1, Math.ceil(Math.max(...ys)));
      const tier = Math.max(1, Math.min(NOLOOT, Math.round(+reg.tier || 0)));
      for (let r = r0; r <= r1; r++) {
        const yc = r + 0.5, cross = [];
        for (let a = 0, b = k - 1; a < k; b = a++) if ((ys[a] > yc) !== (ys[b] > yc)) cross.push(xs[a] + (yc - ys[a]) / (ys[b] - ys[a]) * (xs[b] - xs[a]));
        cross.sort((p, q) => p - q);
        for (let q = 0; q + 1 < cross.length; q += 2)
          for (let c = Math.max(0, Math.ceil(cross[q] - 0.5)); c <= Math.min(n - 1, Math.floor(cross[q + 1] - 0.5)); c++) mask[r * n + c] = tier;
      }
    }
    return (regionMask = mask);
  }
  // is a point (metres) inside a zone's outline
  function inZone(reg, x, z) {
    const p = reg.points, k = p.length >> 1;
    let inside = false;
    for (let a = 0, b = k - 1; a < k; b = a++) {
      const xa = p[2 * a], za = p[2 * a + 1], xb = p[2 * b], zb = p[2 * b + 1];
      if ((za > z) !== (zb > z) && x < xa + (z - za) / (zb - za) * (xb - xa)) inside = !inside;
    }
    return inside;
  }
  function lootSnap() { return { paint: loot.paint.slice(), regions: JSON.stringify(loot.settings.regions || []) }; }
  function lootPush() { lootUndo.push(lootSnap()); if (lootUndo.length > 25) lootUndo.shift(); }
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
      const u16 = (b64) => { if (!b64) return null; const b = fromB64(b64); return new Uint16Array(b.buffer, b.byteOffset, b.length >> 1); };
      const settings = Object.assign({}, BOUND_DEFAULTS, r.settings || {});
      settings.regions = (settings.regions || []).filter((g) => g && Array.isArray(g.points)).map((g) => ({ name: String(g.name || ''), tier: g.tier || 4, on: g.on !== false, points: g.points.slice() }));
      // a map file without distances (made again by an older version) can only use shares: Save would refuse the rest
      if (!(r.coast && r.spawn)) settings.mode = 'share';
      loot = { name: opened.name, n: r.n, size: r.size, score: fromB64(r.score), usage: fromB64(r.usage), paint: fromB64(r.paint), coast: u16(r.coast), spawn: u16(r.spawn), buildings: Array.isArray(r.buildings) ? r.buildings : [], settings, mission: r.mission, dirty: false, error: '' };
      lootUndo = []; lootSel = -1; lootNew = null;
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
    const tiersNow = lootTiers(), shares = lootShares(tiersNow);
    const brush = TIERS.map(([v, label, col, tip]) => `<button class="small lt-b" data-rm="lbrush" data-v="${v}" aria-pressed="${S.lootBrush === v}" title="${esc(tip)}">${col ? `<i style="background:${col}"></i>` : '<i class="rub"></i>'}${label}</button>`).join('');
    const bar = TIERS.slice(0, 5).map(([v, label, col]) => { const p = shares[v === NOLOOT ? 0 : v]; return p ? `<i style="width:${p}%;background:${col}" title="${label}: ${p}%"></i>` : ''; }).join('');
    const legend = S.lootView === 'areas'
      ? AREAS.map(([, label, col]) => `<span><i style="background:${col}"></i>${label}</span>`).join('')
      : TIERS.slice(0, 5).map(([v, label, col]) => `<span><i style="background:${col}"></i>${label} <b>${shares[v === NOLOOT ? 0 : v]}%</b></span>`).join('');
    return `<div class="card wide">${head}
      <p class="hint">DayZ only spawns an item that has a tier (in types.xml, like <code>&lt;value name="Tier3"/&gt;</code>) in buildings that stand on land with that tier. So the tiers decide where the good loot is. The app worked them out from your map: the land nearest the coast (or the map edge) and the player spawns is Tier 1, then Tier 2 and Tier 3 further in, and military areas are Tier 4. Change how it draws the boundaries, draw tier zones of your own or paint over them wherever you like, then click <b>Save loot tiers</b>.</p>
      <div class="rm-loot">
        <div class="lt-map"><canvas id="rmLootCv" width="${loot.n}" height="${loot.n}" role="img" aria-label="Loot tier map of ${esc(opened.name)}. Paint on it with the mouse."></canvas>
          <div class="mapxy" id="rmLootXY">${S.lootView === 'areas' ? 'What is where (the app works these out; they can\'t be painted)' : lootHint()}</div></div>
        <div class="lt-side">
          <div class="lt-group"><b>Paint</b><div class="lt-brush">${brush}</div></div>
          <div class="lt-group"><b>Tool</b><div class="row">
            <button class="small" data-rm="lmode" data-v="brush" aria-pressed="${S.lootMode === 'brush'}">Brush</button>
            <button class="small" data-rm="lmode" data-v="fill" aria-pressed="${S.lootMode === 'fill'}" title="Draw around an area: everything inside gets the tier">Draw around an area</button>
            <button class="small" data-rm="lmode" data-v="zones" aria-pressed="${S.lootMode === 'zones'}" title="Zones with a name and a tier, drawn point by point, that you can change later">Tier zones</button></div>
            ${S.lootMode === 'zones' ? '' : `<label class="lt-slider">Brush size <input type="range" min="1" max="40" step="1" value="${S.lootSize}" data-lk="size" aria-label="Brush size"><output id="rmLootSize">${Math.round(S.lootSize * 2 * m)} m</output></label>`}</div>
          ${S.lootMode === 'zones' ? zonesHtml() : (s.regions || []).length ? `<p class="hint">${s.regions.length} tier zone${s.regions.length > 1 ? 's' : ''} on the map. Pick the Tier zones tool to change ${s.regions.length > 1 ? 'them' : 'it'}.</p>` : ''}
          <div class="lt-group"><b>Show</b><div class="row">
            <button class="small" data-rm="lview" data-v="tiers" aria-pressed="${S.lootView !== 'areas'}">Tiers</button>
            <button class="small" data-rm="lview" data-v="areas" aria-pressed="${S.lootView === 'areas'}">Areas (coast, towns, military…)</button></div>
            <label class="check"><input type="checkbox" data-lk="lines" ${S.lootLines !== false ? 'checked' : ''}><span>Lines where the tiers meet</span></label>
            ${loot.buildings.length ? `<label class="check"><input type="checkbox" data-lk="houses" ${S.lootHouses !== false ? 'checked' : ''}><span>Loot buildings (dots)</span></label>` : ''}</div>
          ${boundsHtml()}
          <div class="lt-share" aria-label="How much of the land has each tier">${bar}</div>
          <div class="lt-legend">${legend}</div>
          ${housesHtml(tiersNow)}
          <div class="row" style="margin-top:10px"><button class="small" data-rm="lundo" ${lootUndo.length ? '' : 'disabled'}>Undo</button><button class="small ghost" data-rm="lclear">Rub out all painting</button><span style="flex:1"></span><button class="primary" data-rm="lsave" ${loot.dirty ? '' : 'disabled'}>Save loot tiers</button></div>
          <p class="hint" style="margin-top:8px">Saving writes <code>areaflags.map</code> into the map's mission${opened.status && opened.status.onServer ? ' and your server\'s copy of it' : ''}. Restart the server on this map to use it.</p>
        </div>
      </div></div>`;
  }

  // how many loot buildings stand in each tier: a tier without buildings has nowhere to spawn its loot
  function housesHtml(tiers) {
    const b = loot.buildings;
    if (!b.length) return '';
    const n = [0, 0, 0, 0, 0];
    for (const i of b) n[Math.min(4, tiers[i] || 0)]++;
    const empty = [1, 2, 3, 4].filter((t) => !n[t]);
    return `<div class="lt-houses"><b>Loot buildings</b> <span>${[1, 2, 3, 4].map((t) => `<span><i style="background:${TIERS[t - 1][2]}"></i>Tier ${t} <b>${n[t]}</b></span>`).join('')}${n[0] ? `<span><i style="background:${TIERS[4][2]}"></i>No tier <b>${n[0]}</b></span>` : ''}</span>
      ${empty.length ? `<small class="lt-warn">${empty.map((t) => `Tier ${t}`).join(', ')} ${empty.length > 1 ? 'have' : 'has'} no loot buildings, so ${empty.length > 1 ? 'their' : 'its'} loot can't spawn anywhere. Paint the tier over some buildings${empty.includes(4) ? ' (for Tier 4, military ones are best)' : ''}.</small>` : ''}</div>`;
  }

  // how the app draws the boundaries between Tier 1, 2 and 3
  function boundsHtml() {
    const s = loot.settings, dist = !!(loot.coast && loot.spawn);
    const mode = dist && (s.mode === 'coast' || s.mode === 'spawns') ? s.mode : 'share';
    const no = dist ? '' : 'disabled title="Make the map again with this version to get distances"';
    // the sliders go as far as the land does
    const arr = mode === 'spawns' ? loot.spawn : loot.coast;
    let far = 0;
    if (arr) for (let i = 0; i < arr.length; i++) if (!(loot.usage[i] & SEA) && arr[i] > far) far = arr[i];
    const max = Math.max(1000, Math.ceil(far / 100) * 100);
    const slider = (k, label, v, extra) => `<label class="lt-slider">${label} <input type="range" min="0" max="${max}" step="50" value="${Math.min(max, v)}" data-lk="${k}" aria-label="${label}"><output id="rmLd${k.slice(-1)}">${extra && !v ? extra : dkm(v)}</output></label>`;
    return `<div class="lt-group"><b>Boundaries the app works out</b><div class="row">
        <button class="small" data-rm="lbound" data-v="share" aria-pressed="${mode === 'share'}" title="Shares of the land, counted from the coast and the spawns inland">Share of the land</button>
        <button class="small" data-rm="lbound" data-v="coast" aria-pressed="${mode === 'coast'}" ${no}>Distance from the coast</button>
        <button class="small" data-rm="lbound" data-v="spawns" aria-pressed="${mode === 'spawns'}" ${no}>Distance from the spawns</button></div>
      ${mode === 'share' ? `
        <label class="lt-slider">Tier 1 <input type="range" min="0" max="80" step="1" value="${s.tier1}" data-lk="tier1" aria-label="Tier 1 share of the land"><output id="rmLt1">${s.tier1}% of the land</output></label>
        <label class="lt-slider">Tier 2 <input type="range" min="0" max="80" step="1" value="${s.tier2}" data-lk="tier2" aria-label="Tier 2 share of the land"><output id="rmLt2">${s.tier2}%</output></label>
        <small class="hint">The rest is Tier 3. Counted from the coast and the spawns inland.</small>
        <div class="row lt-presets"><button class="small ghost" data-rm="lpreset" data-v="30,35">Like DayZ</button><button class="small ghost" data-rm="lpreset" data-v="15,30">More good loot</button><button class="small ghost" data-rm="lpreset" data-v="50,35">Hardcore</button></div>` : `
        ${slider('dist1', 'Tier 1 to', s.dist1)}
        ${slider('dist2', 'Tier 2 to', s.dist2)}
        ${slider('dist4', 'Tier 4 from', s.dist4, 'off')}
        <small class="hint">From the ${mode === 'coast' ? 'coast (on a map without sea: from where the players start, near the edge)' : 'nearest player spawn'}: Tier 1 up to the first line, Tier 2 up to the second, Tier 3 beyond, and Tier 4 from the third (all the way left: off).</small>`}
      ${dist ? '' : '<small class="hint">Distances need the map made again with this version.</small>'}
      <label class="check"><input type="checkbox" data-lk="militaryTier4" ${s.militaryTier4 ? 'checked' : ''}><span>Military areas are Tier 4</span></label>
      <label class="check"><input type="checkbox" data-lk="blend" ${s.blend ? 'checked' : ''}><span>Soft edges (where two tiers meet, both spawn)</span></label></div>`;
  }
  function zonesHtml() {
    const list = loot.settings.regions || [];
    const opts = (v) => TIERS.slice(0, 5).map(([t, label]) => `<option value="${t}" ${t === v ? 'selected' : ''}>${label}</option>`).join('');
    return `<div class="lt-group"><b>Tier zones <span class="n">${list.length}</span></b>
      <small class="hint">${lootNew ? `Drawing: click to add corners (${lootNew.length / 2} so far; right-click takes the last one back). Click the first corner, double-click or press Finish to close it. Esc cancels.`
        : 'Click on the map to start a zone and add its corners one by one. Click a zone to pick it, drag its corners to move them, right-click a corner to remove it. Zones go over the worked-out tiers; painting goes over zones.'}</small>
      <div class="row">${lootNew ? `<button class="small primary" data-rm="lzfinish" ${lootNew.length >= 6 ? '' : 'disabled'}>Finish zone</button><button class="small" data-rm="lzcancel">Cancel</button>`
        : '<button class="small" data-rm="lznew">+ New zone</button>'}</div>
      ${list.length ? `<div class="lt-zones">${list.map((g, k) => `<div class="lt-zone${k === lootSel ? ' sel' : ''}">
          <input type="checkbox" data-lz="on" data-i="${k}" ${g.on !== false ? 'checked' : ''} aria-label="Zone ${k + 1} on" title="On / off">
          <i style="background:${(TIERS.find((x) => x[0] === g.tier) || TIERS[3])[2]}"></i>
          <input data-lz="name" data-i="${k}" value="${esc(g.name)}" placeholder="Zone ${k + 1}" aria-label="Zone name" spellcheck="false">
          <select data-lz="tier" data-i="${k}" aria-label="Tier of the zone">${opts(g.tier)}</select>
          <button class="small ghost" data-rm="lzsel" data-v="${k}" aria-pressed="${k === lootSel}" title="Show its corners">Pick</button>
          <button class="small ghost" data-rm="lzdel" data-v="${k}" aria-label="Delete zone ${k + 1}">✕</button></div>`).join('')}</div>` : ''}
      <small class="hint">New zones get the tier picked under Paint (Tier 4 when that's "Worked out").</small></div>`;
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
      // a dark line where two tiers meet (not along the sea)
      if (S.lootLines !== false) {
        const sea = (i) => !tiers[i] && (loot.usage[i] & SEA);
        for (let r = 0; r < n; r++)
          for (let c = 0; c < n; c++) {
            const i = r * n + c;
            if (sea(i)) continue;
            const t = tiers[i];
            if ((c < n - 1 && tiers[i + 1] !== t && !sea(i + 1)) || (r < n - 1 && tiers[i + n] !== t && !sea(i + n))) {
              d[i * 4] = 18; d[i * 4 + 1] = 20; d[i * 4 + 2] = 24; d[i * 4 + 3] = 215;
            }
          }
      }
    }
    const o = document.createElement('canvas'); o.width = n; o.height = n;
    o.getContext('2d').putImageData(img, 0, 0);
    g.drawImage(o, 0, 0);
    if (S.lootView !== 'areas' && S.lootHouses !== false && loot.buildings.length) {
      g.fillStyle = 'rgba(10,12,16,.85)';
      for (const i of loot.buildings) g.fillRect((i % n) - 0.5, Math.floor(i / n) - 0.5, 2, 2);
      g.fillStyle = 'rgba(255,255,255,.9)';
      for (const i of loot.buildings) g.fillRect(i % n, Math.floor(i / n), 1, 1);
    }
    // kept, so moving a corner or drawing a zone only draws the outlines again
    if (!lootCache || lootCache.width !== n) { lootCache = document.createElement('canvas'); lootCache.width = n; lootCache.height = n; }
    const cg = lootCache.getContext('2d'); cg.clearRect(0, 0, n, n); cg.drawImage(cv2, 0, 0);
    if (S.lootView !== 'areas') drawZones(g);
  }
  // the last drawn tiers with the zones' outlines over them (fast: for dragging and drawing)
  function lootOverlay(cursor) {
    const cv2 = $('#rmLootCv');
    if (!cv2 || !lootCache) { lootDraw(); return; }
    const g = cv2.getContext('2d');
    g.clearRect(0, 0, cv2.width, cv2.height);
    g.drawImage(lootCache, 0, 0);
    drawZones(g, cursor);
  }
  // the tier zones' outlines; the picked one with its corners, the one being drawn as a dotted line
  function drawZones(g, cursor) {
    const n = loot.n, m = loot.size / n, list = loot.settings.regions || [];
    const at = (x, z) => [x / m, (loot.size - z) / m];
    const path = (p, close) => {
      g.beginPath();
      for (let j = 0; j < p.length; j += 2) { const [px, py] = at(p[j], p[j + 1]); if (j) g.lineTo(px, py); else g.moveTo(px, py); }
      if (close) g.closePath();
    };
    const lw = Math.max(1, n / 380);
    g.save();
    list.forEach((reg, k) => {
      if (!reg.points || reg.points.length < 6) return;
      const sel = k === lootSel && !lootNew;
      path(reg.points, true);
      g.setLineDash(reg.on === false ? [lw * 4, lw * 3] : []);
      g.lineWidth = lw * (sel ? 3 : 2); g.strokeStyle = 'rgba(0,0,0,.6)'; g.stroke();
      g.lineWidth = lw * (sel ? 1.6 : 1); g.strokeStyle = sel ? '#ffd84a' : '#fff'; g.stroke();
      if (reg.name && reg.on !== false) {
        let cx = 0, cz = 0; const k2 = reg.points.length / 2;
        for (let j = 0; j < reg.points.length; j += 2) { cx += reg.points[j]; cz += reg.points[j + 1]; }
        const [tx, ty] = at(cx / k2, cz / k2);
        g.setLineDash([]); g.font = `600 ${Math.round(n / 42)}px system-ui, sans-serif`; g.textAlign = 'center'; g.textBaseline = 'middle';
        g.lineWidth = lw * 3; g.strokeStyle = 'rgba(0,0,0,.7)'; g.strokeText(reg.name, tx, ty); g.fillStyle = '#fff'; g.fillText(reg.name, tx, ty);
      }
      if (sel) {
        g.setLineDash([]);
        for (let j = 0; j < reg.points.length; j += 2) {
          const [px, py] = at(reg.points[j], reg.points[j + 1]), h = lw * 3.2;
          g.fillStyle = '#ffd84a'; g.fillRect(px - h, py - h, 2 * h, 2 * h); g.strokeStyle = '#000'; g.lineWidth = lw; g.strokeRect(px - h, py - h, 2 * h, 2 * h);
        }
      }
    });
    if (lootNew && lootNew.length) {
      const p = cursor ? lootNew.concat(cursor) : lootNew;
      path(p, false);
      g.setLineDash([lw * 4, lw * 3]); g.lineWidth = lw * 1.6; g.strokeStyle = '#ffd84a'; g.stroke();
      g.setLineDash([]);
      for (let j = 0; j < lootNew.length; j += 2) {
        const [px, py] = at(lootNew[j], lootNew[j + 1]), h = lw * (j ? 2.6 : 4);
        g.fillStyle = j ? '#ffd84a' : '#fff'; g.fillRect(px - h, py - h, 2 * h, 2 * h); g.strokeStyle = '#000'; g.lineWidth = lw; g.strokeRect(px - h, py - h, 2 * h, 2 * h);
      }
    }
    g.restore();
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
  // what the mouse does now
  function lootHint() {
    if (S.lootMode !== 'zones') return 'Paint with the mouse · hold Shift to rub out';
    if (lootNew) return 'Click to add corners (right-click takes the last back) · click the first one, double-click or Enter to finish · Esc cancels';
    return 'Click a zone to pick it, or click elsewhere to start a new one';
  }
  function lootSay(c, r) {
    const el = $('#rmLootXY');
    if (!el || !loot) return;
    if (c < 0 || r < 0 || c >= loot.n || r >= loot.n) { el.textContent = lootHint(); return; }
    const i = r * loot.n + c, u = loot.usage[i], t = (lootLast || lootTiers())[i];
    if (u & SEA) { el.textContent = 'Sea'; return; }
    const areas = AREAS.filter(([bit]) => u & bit).map(([, l]) => l);
    const m = loot.size / loot.n, x = (c + 0.5) * m, z = loot.size - (r + 0.5) * m;
    const zone = (loot.settings.regions || []).filter((g) => g.on !== false && g.points.length >= 6 && inZone(g, x, z)).pop();
    const where = loot.coast && loot.spawn ? `${dkm(loot.coast[i])} from the coast · ${dkm(loot.spawn[i])} from a spawn` : `further in than ${Math.min(99, Math.round(loot.score[i] / 2.55))}% of the land`;
    el.textContent = `${t ? 'Tier ' + t : 'No tiered loot'}${loot.paint[i] ? ' (painted)' : zone ? ` (zone ${zone.name || ''})`.replace(' )', ')') : ''}${areas.length ? ' · ' + areas.join(', ') : ''} · ${where} · ${Math.round(x)} / ${Math.round(z)}`;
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
    ['h3', '.lt-share', '.lt-legend', '.lt-houses'].forEach((q) => { const a = card.querySelector(q), b = tmp.querySelector(q); if (a && b) a.replaceWith(b); });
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
    let down = null, path = null, drag = null;
    const brushOf = (e) => (e.shiftKey ? 0 : S.lootBrush);
    // the tier zones tool: where the mouse is, in metres and in zone cells
    const pos = (e) => {
      const r = cv2.getBoundingClientRect(), fx = (e.clientX - r.left) / r.width, fy = (e.clientY - r.top) / r.height;
      return { x: Math.round(Math.max(0, Math.min(1, fx)) * loot.size), z: Math.round(loot.size - Math.max(0, Math.min(1, fy)) * loot.size), px: fx * loot.n, py: fy * loot.n, near: 9 / (r.width / loot.n) };
    };
    const corner = (reg, q) => {
      const m = loot.size / loot.n;
      for (let j = 0; j < reg.points.length; j += 2) if (Math.hypot(reg.points[j] / m - q.px, (loot.size - reg.points[j + 1]) / m - q.py) <= q.near) return j;
      return -1;
    };
    cv2.addEventListener('contextmenu', (e) => { if (S.lootMode === 'zones') e.preventDefault(); });
    let lastClick = -1e9;
    cv2.addEventListener('pointerdown', (e) => {
      if (S.lootView === 'areas') { ctx.toast('Switch Show to Tiers to paint'); return; }
      e.preventDefault();
      if (S.lootMode === 'zones') {
        const q = pos(e), list = loot.settings.regions, sel = list[lootSel];
        if (lootNew) {
          // right-click takes the last corner away again
          if (e.button === 2) { if (lootNew.length > 2) { lootNew.splice(-2, 2); lootOverlay(); lootSide(); } return; }
          if (e.button !== 0) return;
          const cm = loot.size / loot.n, L = lootNew.length;
          const near = (j) => Math.hypot(lootNew[j] / cm - q.px, (loot.size - lootNew[j + 1]) / cm - q.py) <= q.near;
          // the first corner again, or a double-click on the last one, closes the zone
          if (L >= 6 && near(0)) { ACT.lzfinish(); return; }
          if (L >= 6 && near(L - 2) && e.timeStamp - lastClick < 450) { ACT.lzfinish(); return; }
          lastClick = e.timeStamp;
          if (L >= 2 && near(L - 2)) return;
          if (L >= 800) { ctx.toast('That\'s the most corners a zone can have (400)'); return; }
          lootNew.push(q.x, q.z); lootOverlay(); lootSide();
          return;
        }
        const j = sel ? corner(sel, q) : -1;
        if (j >= 0 && e.button === 2) {
          if (sel.points.length <= 6) { ctx.toast('A zone needs at least 3 corners: delete the zone instead'); return; }
          lootPush(); sel.points.splice(j, 2); lootChanged(); return;
        }
        if (e.button !== 0) return;
        if (j >= 0) { lootPush(); drag = { reg: sel, j }; cv2.setPointerCapture(e.pointerId); return; }
        for (let k = list.length - 1; k >= 0; k--) if (list[k].points.length >= 6 && inZone(list[k], q.x, q.z)) { lootSel = k; lootOverlay(); lootSide(); return; }
        // outside every zone: the first click lets go of the picked one, the next starts a new zone
        if (lootSel >= 0) { lootSel = -1; lootOverlay(); lootSide(); return; }
        lootNew = [q.x, q.z]; lastClick = e.timeStamp; lootOverlay(); lootSide();
        return;
      }
      cv2.setPointerCapture(e.pointerId);
      lootPush();
      const p = lootCell(e, cv2);
      down = { p, v: brushOf(e) };
      if (S.lootMode === 'fill') path = [p];
      else { lootStamp(p.c, p.r, down.v); lootDraw(); }
    });
    cv2.addEventListener('pointermove', (e) => {
      const p = lootCell(e, cv2);
      lootSay(p.c, p.r);
      if (drag) {
        const q = pos(e);
        drag.reg.points[drag.j] = q.x; drag.reg.points[drag.j + 1] = q.z;
        drag.moved = true;
        lootOverlay();
        return;
      }
      if (lootNew && S.lootMode === 'zones') {
        const q = pos(e);
        lootOverlay([q.x, q.z]);
        return;
      }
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
      if (drag) { const moved = drag.moved; drag = null; if (moved) lootChanged(); else { lootUndo.pop(); lootOverlay(); } return; }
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
    if (k === 'lines') { S.lootLines = el.checked; save(); lootDraw(); return; }
    if (k === 'houses') { S.lootHouses = el.checked; save(); lootDraw(); return; }
    if (!loot || !loot.settings) return;
    if (k === 'dist1' || k === 'dist2' || k === 'dist4') {
      const s = loot.settings;
      s[k] = Math.round(+el.value);
      // the boundaries stay in order: Tier 1 before Tier 2
      if (k === 'dist1' && s.dist2 < s.dist1) s.dist2 = s.dist1;
      if (k === 'dist2' && s.dist1 > s.dist2) s.dist1 = s.dist2;
      for (const d of ['dist1', 'dist2', 'dist4']) {
        const o = $('#rmLd' + d.slice(-1)), sl = $(`[data-lk="${d}"]`);
        if (o) o.textContent = d === 'dist4' && !s[d] ? 'off' : dkm(s[d]);
        if (sl && sl !== el) sl.value = s[d];
      }
      lootChanged();
      return;
    }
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

  // a tier zone's name, tier or on/off from the list
  function lootZoneInput(el) {
    const reg = loot && loot.settings.regions[+el.dataset.i];
    if (!reg) return;
    const k = el.dataset.lz;
    if (k === 'name') { reg.name = el.value.slice(0, 60); loot.dirty = true; lootDraw(); lootRefresh(); return; }
    lootPush();
    if (k === 'on') reg.on = el.checked;
    else if (k === 'tier') reg.tier = +el.value;
    lootSel = +el.dataset.i;
    lootChanged();
    lootSide();
  }

  function paintSide() { const el = $('#rmSide'); if (el) el.innerHTML = sideHtml(); }
  function paintJob() {
    const el = document.getElementById('topJob');
    if (!el) return;
    el.hidden = !job && !jobEnd;
    el.classList.toggle('bad', !job && !!jobEnd && jobEnd.bad);
    el.classList.toggle('stopped', !job && !!jobEnd && !jobEnd.bad);
    el.setAttribute('role', !job && jobEnd && jobEnd.bad ? 'alert' : 'status');
    el.innerHTML = jobHtml();
    if (job && !clockTimer) clockTimer = setInterval(tickClock, 1000);
    if (!el.dataset.bound) {
      el.dataset.bound = '1';
      el.addEventListener('click', async (e) => {
        const b = e.target.closest('[data-tj]');
        if (!b) return;
        if (b.dataset.tj === 'cancel') ACT.cancel();
        if (b.dataset.tj === 'close') { jobEnd = null; paintJob(); }
        if (b.dataset.tj === 'copy' && jobEnd) {
          const t = document.getElementById('rmJobText');
          try { await navigator.clipboard.writeText(t ? t.title : jobEnd.text); ctx.toast('Copied the error'); } catch (err) { ctx.toast('Copy was blocked: hover over the message to read all of it'); }
        }
      });
    }
  }
  function paintRest() {
    const r = $('#rmResult'); if (r) r.innerHTML = resultHtml();
    paintLoot();
    const s = $('#rmSteps'); if (s) s.innerHTML = stepsHtml();
    const m = $('#rmMaps'); if (m) m.innerHTML = mapsHtml();
  }
  // what to do next, from where the map is (the same note as the app's other pages; hidden with them)
  function nextHtml() {
    try { if (localStorage.getItem('dzmm.nextstep.off') === '1') return ''; } catch (e) { /* ignore */ }
    if (busy()) return '';
    const d = ctx.DESKTOP, made = opened && S.place && opened.name.toLowerCase() === S.name.toLowerCase() ? opened : null, s = made && made.status || {};
    let n;
    if (!S.place) n = { text: 'Search for a place, or click the globe where the middle of your map should be. Zoom in to place it exactly.' };
    else if (!d) n = { text: 'Making the map needs the Windows app (DayZAIO.exe). Here you can look around the globe.' };
    else if (!made) n = { text: 'Check the size, the name and what goes on the map, then make it. Downloads are kept, so making it again is quicker.', label: 'Make the map', rm: 'build', off: !validName(S.name) };
    else if (!st || !st.server) n = { text: 'Your map is made. Set your DayZ Server folder on the Test in DayZ page, then play it.' };
    else n = { text: `Your map is made. Play it: the app will ${sentence(playPlan(made))}.`, label: '▶ Play it in DayZ', rm: 'play' };
    return `<div class="next" role="status"><b>Next</b><p>${esc(n.text)}</p>${n.label ? `<button class="small primary" data-rm="${n.rm}" ${n.off ? 'disabled' : ''}>${esc(n.label)}</button>` : ''}<button class="small ghost x" data-rm="nextoff" aria-label="Hide these notes" data-tip="Hide these notes about what to do next. Turn them on again on Mod details.">✕</button></div>`;
  }
  function paintNext() { const el = $('#rmNext'); if (el) el.innerHTML = nextHtml(); }
  function paintAll() { paintNext(); paintSide(); paintJob(); paintRest(); }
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
    if (st && st.busy && !job) job = { job: 'build', fraction: 0, text: 'Still working…', step: '', started: Date.now() };
    if (st && !st.busy && job && !running) job = null;
    paintAll();
  }

  // ------------------------------------------------------------ actions
  let running = false;
  async function run(kind, fn) {
    if (running) return null;
    running = true;
    job = { job: kind, fraction: 0, text: 'Starting…', step: '', started: Date.now() };
    jobEnd = null; clearTimeout(jobEndTimer);
    paintAll();
    try { return await fn(); } catch (e) {
      const stopped = /^Stopp/.test(e.message);
      say(e.message, stopped ? 'w' : 'e');
      // the top bar keeps showing what went wrong (an error until it's closed, a stop for a few seconds)
      jobEnd = { job: kind, bad: !stopped, text: e.message || 'Something went wrong.', fraction: job ? job.fraction : 0, step: job && job.text !== 'Starting…' ? job.text : '',
        stepName: job ? stepLabel(kind, job.step) : '', took: job && job.started ? clock(Date.now() - job.started) : '' };
      if (stopped) jobEndTimer = setTimeout(() => { if (jobEnd && !jobEnd.bad) { jobEnd = null; paintJob(); } }, 8000);
      return null;
    } finally { running = false; job = null; await refresh(); }
  }
  function options() {
    return {
      name: S.name, title: S.title || S.name, lat: S.place.lat, lon: S.place.lon, size: S.size, highDetail: S.size >= 10240 && S.highDetail,
      heightScale: S.heightScale, trees: S.trees, seed: Math.round(S.seed) || 1,
      roads: S.roads, trails: S.trails, buildings: S.buildings, forests: S.forests, water: S.water, walls: S.walls, power: S.power, fillTowns: S.fillTowns, satTrees: S.satTrees, details: S.details,
      dressing: S.dressing, townGround: S.townGround, satColours: S.satColours, wrecks: S.wrecks, livonia: S.livonia, sakhal: S.sakhal, nasdara: S.nasdara,
    };
  }
  /**
   * Play it in DayZ: packs and installs the map if it needs it, makes its navigation mesh (if asked), starts DayZ Server
   * on it, waits until the server has really loaded it, then joins. Steps already done are skipped. If the server crashes
   * while loading, the app has repaired the map (DebugBridge): it starts the server once more. Returns { crashed } when
   * that wasn't enough.
   */
  async function playMap(m) {
    playing = true; playStop = false; playWaiting = false;
    try {
      const title = (m.info && m.info.options && m.info.options.title) || m.name;
      const need = mapNeeds(m), nav = need.nav && S.playNav !== false;
      if ((need.pack || nav) && !(await ctx.ask(`Play ${title} in DayZ? The app will ${sentence(playPlan(m))}.${nav ? ' While the navigation mesh is made, DayZ\'s diag server and NavMeshGenerator open by themselves: leave them alone.' : ''}`))) return null;
      if (need.pack) {
        job.job = 'pack'; paintJob();
        const r = await ctx.call('realmap.pack', { name: m.name });
        r.log.forEach((t) => say(t));
        opened = m = r.map; paintRest();
      }
      if (playStop) throw new Error('Stopped.');
      if (nav) {
        Object.assign(job, { job: 'navmesh', fraction: 0, text: 'Starting…', step: '' }); paintJob();
        const r = await ctx.call('realmap.navmesh', { name: m.name });
        r.log.forEach((t) => say(t));
        opened = m = r.map; paintRest();
      }
      for (let tries = 0; ; tries++) {
        if (playStop) throw new Error('Stopped.');
        Object.assign(job, { job: 'play', fraction: 0.02, text: tries ? 'Starting DayZ Server again…' : 'Starting DayZ Server on your map…', step: '' }); paintJob();
        (await ctx.call('realmap.server', { name: m.name })).filter((t) => !/^Then click Join/.test(t)).forEach((t) => say(t));
        playWaiting = true;
        const how = await ctx.waitServer(900, (stage, secs) => {
          if (!job) return;
          job.text = `DayZ Server is loading the map: ${stage} (${secs} s). DayZ starts as soon as it's ready.`;
          job.fraction = Math.min(0.95, 0.05 + secs / 400);
          progressText();
        }, () => !playStop);
        playWaiting = false;
        if (playStop) throw new Error('Stopped. DayZ wasn\'t started; your DayZ Server is still running (close its window to stop it).');
        if (how === 'loaded' || how === 'timeout') {
          if (how === 'timeout') say('DayZ Server is taking a long time to load the map; starting DayZ anyway.', 'w');
          break;
        }
        const c = ctx.lastCrash();
        if (how === 'crashed' && tries === 0 && c && c.repaired && c.repaired.length) { say('Fixed it by itself: ' + c.repaired.join(' ') + ' Starting the server again…'); continue; }
        if (how === 'crashed') return { crashed: (c && c.mission) || (m.info && m.info.mission) || '', title };
        throw new Error('DayZ Server closed before it finished loading the map, so DayZ wasn\'t started. The Debug page shows where it stopped.');
      }
      Object.assign(job, { job: 'play', fraction: 1, text: 'Starting DayZ…' }); paintJob();
      (await ctx.call('realmap.join', { name: m.name })).forEach((t) => say(t));
      ctx.toast(`Starting DayZ on ${title}…`);
      return null;
    } finally { playing = false; playWaiting = false; ctx.health(); }
  }
  /** Updates the top bar's text and bar from job without drawing it again. */
  function progressText() {
    const bar = document.getElementById('rmBar'), t = document.getElementById('rmJobText'), p = document.getElementById('rmJobPct');
    const pct = Math.round((job.fraction || 0) * 100);
    if (bar && t && p) { bar.style.width = pct + '%'; bar.parentElement.setAttribute('aria-valuenow', pct); t.textContent = job.text; t.title = job.text; p.textContent = pct + '%'; } else paintJob();
  }
  const ACT = {
    nextoff: () => { try { localStorage.setItem('dzmm.nextstep.off', '1'); } catch (e) { /* ignore */ } paintNext(); ctx.toast('Notes about what to do next are off. Turn them on again on Mod details.'); },
    zin: () => { if (streetShown) { street.zoomBy(2); return; } S.view.zoom = Math.min(6000, S.view.zoom * 2); redraw(); save(); },
    zout: () => { if (streetShown) { street.zoomBy(0.5); return; } S.view.zoom = Math.max(0.8, S.view.zoom / 2); redraw(); save(); },
    look: (v) => {
      if (!['satellite', 'map', 'simple'].includes(v)) return;
      S.globeLook = v; save();
      if (v === 'simple') { stopStreet(); paintLook(); } else if (street) { street.setMode(v); paintLook(); } else startStreet();
    },
    terrain: () => {
      S.terrain3d = !S.terrain3d; save();
      if (street) street.setTerrain(S.terrain3d);
      paintLook();
      const xy = $('#rmXY'); if (xy) xy.textContent = xyHint();
    },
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
        say(`Made ${opened.info.options.title || opened.name}: ${(opened.info.stats['buildings placed'] || 0)} buildings, ${(opened.info.stats.trees || 0).toLocaleString()} trees. Next: click Play it in DayZ below.`);
        setTimeout(() => { const r = $('#rmResult'); if (r) r.scrollIntoView({ behavior: 'smooth', block: 'start' }); }, 50);
      });
    },
    cancel: async () => {
      if (playing) playStop = true;
      if (ctx.stopWaiting) ctx.stopWaiting(); // a fix waiting for the user (the P: drive) gives up too
      if (playWaiting) { ctx.toast('Stopping…'); return; } // nothing of the desktop app's is running: Play is waiting for the server
      try { (await ctx.call('realmap.cancel')).forEach((t) => ctx.toast(t)); } catch (e) { say(e.message, 'e'); }
    },
    play: async () => {
      if (!opened) return ctx.toast('Make a map first');
      const r = await run('play', () => playMap(opened));
      // the server crashed while loading the map and repairing it wasn't enough: offer to find what crashes it
      if (r && r.crashed) {
        if (await ctx.ask(`DayZ Server crashed while loading ${r.title}, and repairing it by itself wasn't enough. Find what crashes it and fix that now? The app starts DayZ Server by itself a few times (a few minutes each, leave its windows alone), then changes only what crashes it, after a backup.`))
          ctx.findAndFix(r.crashed);
      }
    },
    scan: () => run('scan', async () => {
      if (!(await ctx.ask('Measure DayZ\'s buildings now? This starts your DayZ Server by itself on each of its maps in turn, 10 to 30 minutes for each map (its window shows), and stops it when done.'))) return;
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
        say(`@${opened.name} is packed and installed. Click Play it in DayZ to start it.`);
      });
    },
    server: async () => { if (!opened) return; try { (await ctx.call('realmap.server', { name: opened.name })).forEach((t) => say(t)); } catch (e) { say(e.message, 'e'); } refresh(); ctx.health(); },
    join: async () => { if (!opened) return; try { (await ctx.call('realmap.join', { name: opened.name })).forEach((t) => say(t)); } catch (e) { say(e.message, 'e'); } },
    navwiki: () => ctx.call('shell.url', { url: NAVMESH_WIKI }).catch(() => {}),
    navmesh: () => {
      if (!opened) return;
      return run('navmesh', async () => {
        if (!(await ctx.ask('Make the navigation mesh now? DayZ\'s diag server and NavMeshGenerator open by themselves; leave them alone until it says it\'s done. Then the map is packed again.'))) return;
        const r = await ctx.call('realmap.navmesh', { name: opened.name });
        r.log.forEach((t) => say(t));
        opened = r.map;
        say(`The navigation mesh of @${opened.name} is in the map. Click Play it in DayZ to try it.`);
      });
    },
    folder: () => { if (opened) ctx.call('shell.open', { path: opened.dir }).catch((e) => say(e.message, 'e')); },
    edit3d: async () => {
      if (!opened || !window.DZMap3D || busy()) return;
      if (loot && loot.dirty && !(await ctx.ask(`The loot tiers of ${loot.name} aren't saved. Open the 3D editor anyway? (Save the loot tiers first to keep them.)`))) return;
      window.DZMap3D.open(opened.name, {
        call: ctx.call, ask: ctx.ask, toast: ctx.toast,
        notify: (t, k) => say(t, k),
        onSaved: (map) => { if (map && opened && map.name === opened.name) { opened = map; paintRest(); } },
      });
    },
    open: async (v) => {
      if (loot && loot.dirty && loot.name !== v && !(await ctx.ask(`The loot tiers of ${loot.name} aren't saved. Show ${v} anyway (the painting is lost)?`))) return;
      try { opened = await ctx.call('realmap.open', { name: v }); paintRest(); } catch (e) { say(e.message, 'e'); }
    },
    lbrush: (v) => { S.lootBrush = +v; save(); lootSide(); },
    lmode: (v) => { S.lootMode = v; if (v !== 'zones') { lootNew = null; lootSel = -1; } save(); lootSide(); lootDraw(); },
    lview: (v) => { S.lootView = v; save(); paintLoot(); },
    lundo: () => {
      if (!loot || !lootUndo.length) return;
      const u = lootUndo.pop();
      loot.paint = u.paint;
      loot.settings.regions = JSON.parse(u.regions);
      if (lootSel >= loot.settings.regions.length) lootSel = -1;
      lootChanged(); lootSide();
    },
    lclear: async () => {
      if (!loot || !loot.paint || !loot.paint.some((v) => v)) { ctx.toast('Nothing is painted'); return; }
      if (!(await ctx.ask('Rub out all your painting? Every place gets the tier the app worked out again (or its tier zone\'s). Your tier zones stay.'))) return;
      lootPush();
      loot.paint.fill(0);
      lootChanged(); lootSide();
    },
    lbound: (v) => {
      if (!loot) return;
      if (v !== 'share' && !(loot.coast && loot.spawn)) { ctx.toast('Make the map again with this version to get distances'); return; }
      loot.settings.mode = v;
      lootChanged(); lootSide();
    },
    lznew: () => { if (!loot) return; S.lootMode = 'zones'; lootSel = -1; lootNew = []; lootDraw(); lootSide(); ctx.toast('Click on the map to add the corners'); },
    lzcancel: () => { lootNew = null; lootDraw(); lootSide(); },
    lzfinish: () => {
      if (!loot || !lootNew) return;
      if (lootNew.length < 6) { ctx.toast('A zone needs at least 3 corners'); return; }
      const list = loot.settings.regions;
      if (list.length >= 200) { ctx.toast('That\'s the most tier zones a map can have (200)'); return; }
      lootPush();
      const tier = S.lootBrush >= 1 && S.lootBrush <= NOLOOT ? S.lootBrush : 4;
      list.push({ name: `Zone ${list.length + 1}`, tier, on: true, points: lootNew });
      lootSel = list.length - 1;
      lootNew = null;
      lootChanged(); lootSide();
    },
    lzsel: (v) => { lootSel = lootSel === +v ? -1 : +v; lootNew = null; if (S.lootMode !== 'zones') S.lootMode = 'zones'; lootDraw(); lootSide(); },
    lzdel: async (v) => {
      const reg = loot && loot.settings.regions[+v];
      if (!reg || !(await ctx.ask(`Delete the tier zone ${reg.name || +v + 1}?`))) return;
      lootPush();
      loot.settings.regions.splice(+v, 1);
      lootSel = -1;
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
        roads: o.roads, trails: o.trails, buildings: o.buildings, forests: o.forests, water: o.water, walls: o.walls, power: o.power, fillTowns: o.fillTowns !== false, satTrees: o.satelliteTrees !== false, details: o.streetDetails !== false,
        dressing: o.dressing !== false, townGround: o.townGround !== false, satColours: o.satelliteColours !== false, wrecks: o.wrecks !== false, livonia: o.useLivonia !== false, sakhal: o.useSakhal !== false, nasdara: o.useNasdara !== false, nameEdited: true });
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
      if (el.dataset.lz) { lootZoneInput(el); return; }
      if (!k) return;
      if (el.type === 'checkbox') {
        S[k] = el.checked;
        const sum = el.closest('#rmParts') && $('#rmParts > summary');
        if (sum) sum.innerHTML = partsText();
        if (k === 'playNav') { const n = $('#rmNext'); if (n) paintNext(); const pt = $('.play-t > p'); if (pt && opened) pt.innerHTML = `One click: the app will ${esc(sentence(playPlan(opened)))}. What's already done is skipped.`; }
      }
      else if (k === 'name') {
        S.name = el.value.trim(); S.nameEdited = true;
        const h = $('#rmNameHint');
        if (h) h.innerHTML = nameHint(S.name);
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
    // 'toggle' doesn't bubble: listen while it goes down
    root.addEventListener('toggle', (e) => { if (e.target.id === 'rmParts') partsOpen = e.target.open; }, true);
    // Esc stops drawing a tier zone, Enter finishes it (one listener, however often the page is shown)
    if (!bindPage.keys) {
      bindPage.keys = true;
      document.addEventListener('keydown', (e) => {
        if (!lootNew || !root || !root.isConnected || /^(INPUT|TEXTAREA|SELECT)$/.test(e.target.tagName)) return;
        if (e.key === 'Escape') { e.preventDefault(); ACT.lzcancel(); }
        if (e.key === 'Enter') { e.preventDefault(); ACT.lzfinish(); }
      });
    }
  }

  function mount(el, c) {
    if (ro) { ro.disconnect(); ro = null; }
    fly = null;
    stopStreet();
    root = el; ctx = c || ctx;
    if (!root) { cv = null; return; }
    cv = root.querySelector('#rmGlobe');
    paintAll();
    bindGlobe();
    bindPage();
    redraw();
    startStreet();
    refresh();
  }

  // a progress message from the desktop app
  function progress(m) {
    if (!job) job = { job: m.job, fraction: 0, text: '', step: '', started: Date.now() };
    job.job = m.job; job.fraction = m.fraction; job.text = m.text;
    if (m.step && m.step !== 'done') job.step = m.step;
    const bar = document.getElementById('rmBar'), t = document.getElementById('rmJobText'), p = document.getElementById('rmJobPct'), sl = document.getElementById('rmJobStep');
    const pct = Math.round((m.fraction || 0) * 100);
    if (bar && t && p && sl) {
      bar.style.width = pct + '%'; bar.parentElement.setAttribute('aria-valuenow', pct); t.textContent = m.text; t.title = m.text; p.textContent = pct + '%';
      sl.textContent = stepLabel(job.job, job.step);
    } else paintJob();
  }

  /** What isn't saved on this page, for the warning when the app closes ('' when nothing). */
  const unsaved = () => (loot && loot.dirty ? `the loot tiers of ${loot.name} on the Real-world map page` : '');

  /** A line for the top bar while a job waits on something (the P: drive being mounted). */
  function note(text) { if (job) { job.text = text; progressText(); } }

  window.DZRealMap = { html, mount, progress, nameFrom, unsaved, note };
})();
