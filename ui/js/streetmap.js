// The Real-world map page's detailed globe: OpenStreetMap's roads, tracks, footpaths, buildings and places
// (OpenFreeMap's vector tiles), satellite pictures (EOX's Sentinel-2 cloudless, 10 m) and real 3D terrain (the free
// AWS Terrain Tiles, which the map maker downloads its heights from), drawn by MapLibre GL JS (js/vendor).
// realmap.js keeps its simple globe for when this can't run: no WebGL 2, no internet, or the page opened as a file.
// In the Windows app the satellite pictures and heights come through the app (https://tiles.dayzaio), which keeps
// them on disk; in a browser they come straight from EOX and AWS.
(function () {
  'use strict';
  const HERE = document.currentScript ? document.currentScript.src : '';
  const STYLE = 'https://tiles.openfreemap.org/styles/liberty';
  const APP_TILES = 'https://tiles.dayzaio';
  const SAT_WEB = 'https://tiles.maps.eox.at/wmts/1.0.0/s2cloudless-2024_3857/default/g/{z}/{y}/{x}.jpg';
  const DEM_WEB = 'https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{z}/{x}/{y}.png';
  const SAT_CREDIT = 'Satellite: <a href="https://cloudless.eox.at" target="_blank" rel="noopener">EOxCloudless 2024</a> by EOX IT Services GmbH (contains modified Copernicus Sentinel data 2024)';
  const DEM_CREDIT = 'Heights: <a href="https://registry.opendata.aws/terrain-tiles/" target="_blank" rel="noopener">Terrain Tiles</a> (Mapzen, AWS Open Data)';
  const SAT_MAX = 14, DEM_MAX = 15, MAX_ZOOM = 18.5;
  // the style's layers that cover the ground: hidden over the satellite pictures (roads, tracks, paths, railways,
  // rivers, borders and names stay on top of them)
  const COVER = /^(background|natural_earth|park|park_outline|landuse_|landcover_|water$|aeroway_fill|road_area_pattern|building)/;
  const D = Math.PI / 180;
  const EMPTY = { type: 'FeatureCollection', features: [] };

  /** '' when the detailed globe may work here, else why it can't (checked without loading anything). */
  function can() {
    if (!/^https?:/.test(HERE)) return 'the page was opened as a file';
    return '';
  }

  let lib = null, loading = null;
  /** Loads MapLibre (once). Rejects with the reason when it can't run here. */
  function load() {
    if (lib) return Promise.resolve(lib);
    if (!loading) {
      loading = (async () => {
        if (can()) throw new Error(can());
        const probe = document.createElement('canvas').getContext('webgl2');
        if (!probe) throw new Error('this PC\'s graphics don\'t offer WebGL 2');
        const lose = probe.getExtension('WEBGL_lose_context');
        if (lose) lose.loseContext();
        const m = await import(new URL('vendor/maplibre-gl.js', HERE).href);
        m.setWorkerUrl(new URL('vendor/maplibre-gl-worker.js', HERE).href);
        lib = m;
        return m;
      })();
      loading.catch(() => { loading = null; });
    }
    return loading;
  }

  // the simple globe's zoom (1: the Earth is 88% of the shorter side across) to MapLibre's at a latitude, and back
  // (MapLibre's globe has the scale of its flat map at the middle of the view)
  const toMl = (z, lat, px) => Math.log2(Math.max(1e-9, px * 0.44 * z * 2 * Math.PI * Math.max(0.05, Math.cos(lat * D)) / 512));
  const fromMl = (z, lat, px) => (512 * Math.pow(2, z)) / (2 * Math.PI * Math.max(0.05, Math.cos(lat * D)) * px * 0.44);

  /** The style with the satellite pictures, heights, trails and the map's square added, on a globe. */
  function styleWith(next, desktop) {
    const s = JSON.parse(JSON.stringify(next));
    s.projection = { type: 'globe' };
    s.sky = {
      'sky-color': '#0e1309', 'horizon-color': '#3a4a2c', 'fog-color': '#1d2416',
      'sky-horizon-blend': 0.6, 'horizon-fog-blend': 0.5, 'fog-ground-blend': 0.6,
      'atmosphere-blend': ['interpolate', ['linear'], ['zoom'], 0, 1, 5, 1, 8, 0],
    };
    const dem = desktop ? APP_TILES + '/terrain/{z}/{x}/{y}.png' : DEM_WEB;
    s.sources['dz-sat'] = { type: 'raster', tiles: [desktop ? APP_TILES + '/satellite/{z}/{y}/{x}.jpg' : SAT_WEB], tileSize: 256, maxzoom: SAT_MAX, attribution: SAT_CREDIT };
    s.sources['dz-dem'] = { type: 'raster-dem', tiles: [dem], tileSize: 256, maxzoom: DEM_MAX, encoding: 'terrarium', attribution: DEM_CREDIT };
    s.sources['dz-hills'] = { type: 'raster-dem', tiles: [dem], tileSize: 256, maxzoom: DEM_MAX, encoding: 'terrarium' };
    s.sources['dz-square'] = { type: 'geojson', data: EMPTY };
    const after = s.layers.findIndex((l) => l.id === 'background') + 1;
    s.layers.splice(after, 0,
      { id: 'dz-sat', type: 'raster', source: 'dz-sat', layout: { visibility: 'none' }, paint: { 'raster-fade-duration': 150 } });
    const water = s.layers.findIndex((l) => l.id === 'water');
    s.layers.splice(water >= 0 ? water : after + 1, 0,
      { id: 'dz-hills', type: 'hillshade', source: 'dz-hills', layout: { visibility: 'none' },
        paint: { 'hillshade-exaggeration': 0.45, 'hillshade-shadow-color': '#3b3a2c', 'hillshade-highlight-color': '#fffdf2', 'hillshade-accent-color': '#5a5440' } });
    // every footpath and track, a zoom level before the style draws them, and brighter over the pictures
    for (const l of s.layers) if (/path_pedestrian/.test(l.id) && (l.minzoom || 0) > 13) l.minzoom = 13;
    const labels = s.layers.findIndex((l) => l.type === 'symbol');
    s.layers.splice(labels >= 0 ? labels : s.layers.length, 0,
      { id: 'dz-trails', type: 'line', source: 'openmaptiles', 'source-layer': 'transportation', minzoom: 12,
        filter: ['match', ['get', 'class'], ['path', 'track'], true, false],
        layout: { visibility: 'none', 'line-cap': 'round', 'line-join': 'round' },
        paint: { 'line-color': '#f6d77e', 'line-opacity': 0.95, 'line-dasharray': [2, 1.2],
          'line-width': ['interpolate', ['linear'], ['zoom'], 12, 0.9, 15, 1.8, 18, 3.2] } });
    s.layers.push(
      { id: 'dz-square-fill', type: 'fill', source: 'dz-square', paint: { 'fill-color': '#ec5a50', 'fill-opacity': 0.12 } },
      { id: 'dz-square-line', type: 'line', source: 'dz-square', layout: { 'line-join': 'round' }, paint: { 'line-color': '#ec5a50', 'line-width': 2.4 } });
    return s;
  }

  /**
   * Makes the detailed globe in el. o: { desktop, view {lat, lon, zoom (the simple globe's)}, mode ('satellite' or
   * 'map'), terrain, onPick(lat, lon), onHover({lat, lon} | null), onView(view), onFail(reason), onReady(), onNote(text) }.
   * Resolves to its controls; calls onFail (and cleans up) if the map can't be shown.
   */
  async function create(el, o) {
    const ml = await load();
    let map, ready = false, gone = false, mode = o.mode === 'map' ? 'map' : 'satellite', terrain = !!o.terrain;
    let place = null, peek = null, results = [], resultMarks = [];
    const orig = {};
    const side = () => Math.max(100, Math.min(el.clientWidth || 600, el.clientHeight || 500));
    const reduced = !!(window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches);
    const v = o.view || { lat: 30, lon: 10, zoom: 1 };
    try {
      map = new ml.Map({
        container: el, style: STYLE, center: [v.lon, v.lat], zoom: Math.min(MAX_ZOOM, toMl(v.zoom, v.lat, side())),
        maxZoom: MAX_ZOOM, maxPitch: terrain ? 75 : 0, renderWorldCopies: false, attributionControl: false,
        dragRotate: terrain, pitchWithRotate: terrain, touchPitch: terrain, fadeDuration: 200, reduceMotion: reduced,
        transformStyle: (prev, next) => styleWith(next, !!o.desktop),
      });
    } catch (e) {
      throw new Error('the map couldn\'t start (' + (e && e.message || e) + ')');
    }
    if (!terrain) { map.touchZoomRotate.disableRotation(); map.keyboard.disableRotation(); }
    const nav = new ml.NavigationControl({ showZoom: false, visualizePitch: true });
    map.addControl(nav, 'top-right');
    map.addControl(new ml.AttributionControl({ compact: true }), 'bottom-left');
    const canvas = map.getCanvas();
    canvas.setAttribute('aria-label', 'Detailed globe. Drag to move, scroll to zoom, click to pick the centre of your map. Arrow keys move it, + and - zoom, Enter picks the middle.' + (terrain ? ' Drag with the right mouse button to tilt and turn the 3D terrain.' : ''));

    // the map's square: a label at its north-west corner, and a target while it is too small to see
    const label = document.createElement('div'); label.className = 'sm-label';
    const target = document.createElement('div'); target.className = 'sm-target';
    const labelMark = new ml.Marker({ element: label, anchor: 'top-left', offset: [6, 4] });
    const targetMark = new ml.Marker({ element: target });

    let failed = false;
    function fail(why) {
      if (failed || gone) return;
      failed = true;
      api.destroy();
      if (o.onFail) o.onFail(why);
    }
    const startTimer = setTimeout(() => { if (!ready) fail('it didn\'t load in time (is the internet connected?)'); }, 15000);
    let satErrors = 0, satOk = 0, satWarned = false, satBroken = false;
    map.on('error', (e) => {
      // the style or its fonts and symbols failing before the first picture: no street map; a tile failing is just a gap
      if (!ready && !(e && e.sourceId)) { fail('it couldn\'t be downloaded (is the internet connected?)'); return; }
      if (e && e.sourceId === 'dz-sat') {
        satErrors++;
        if (!satWarned && satErrors >= 8 && satOk === 0 && mode === 'satellite') {
          // the street map's ground under the roads instead of black
          satWarned = true; satBroken = true;
          applyMode();
          if (o.onNote) o.onNote('The satellite pictures couldn\'t be downloaded just now, so the street map shows instead. Click Satellite to try again.');
        }
      }
      // anything else (a tile that doesn't exist, a short drop of the connection) just isn't drawn
    });
    map.on('sourcedata', (e) => { if (e.sourceId === 'dz-sat' && e.tile) satOk++; });
    map.on('load', () => {
      if (gone) return;
      ready = true;
      clearTimeout(startTimer);
      for (const l of map.getStyle().layers) orig[l.id] = (l.layout && l.layout.visibility) || 'visible';
      applyMode(); applyTerrain(false); paintPlace(); paintResults(); paintPeek();
      if (o.onReady) o.onReady();
    });
    map.on('click', (e) => { if (o.onPick) o.onPick(e.lngLat.lat, e.lngLat.lng); });
    map.on('mousemove', (e) => { if (o.onHover) o.onHover({ lat: e.lngLat.lat, lon: e.lngLat.lng }); });
    canvas.addEventListener('mouseleave', () => { if (o.onHover) o.onHover(null); });
    map.on('move', overlays);
    map.on('moveend', () => { if (o.onView && !gone) o.onView(view()); });
    el.addEventListener('keydown', (e) => {
      if (e.key !== 'Enter' || e.target !== canvas) return;
      const c = map.getCenter();
      e.preventDefault();
      if (o.onPick) o.onPick(c.lat, c.lng);
    });
    const ro = window.ResizeObserver ? new ResizeObserver(() => { if (!gone) map.resize(); }) : null;
    if (ro) ro.observe(el);

    function vis(id, on) { if (map.getLayer(id)) map.setLayoutProperty(id, 'visibility', on ? 'visible' : 'none'); }
    function applyMode() {
      if (!ready) return;
      const sat = mode === 'satellite' && !satBroken;
      for (const l of map.getStyle().layers) {
        if (l.id.startsWith('dz-') || !COVER.test(l.id)) continue;
        map.setLayoutProperty(l.id, 'visibility', sat ? 'none' : orig[l.id] || 'visible');
      }
      vis('dz-sat', sat); vis('dz-trails', sat); vis('dz-hills', !sat);
    }
    function applyTerrain(animate) {
      if (!ready) return;
      if (terrain) {
        map.setTerrain({ source: 'dz-dem', exaggeration: 1.35 });
        map.setMaxPitch(75);
        map.dragRotate.enable(); map.touchPitch.enable(); map.touchZoomRotate.enableRotation(); map.keyboard.enableRotation();
      } else {
        map.setTerrain(null);
        map.dragRotate.disable(); map.touchPitch.disable(); map.touchZoomRotate.disableRotation(); map.keyboard.disableRotation();
        if (map.getPitch() || map.getBearing()) map.easeTo({ pitch: 0, bearing: 0, duration: animate && !reduced ? 500 : 0 });
        map.once('moveend', () => { if (!terrain && !gone) map.setMaxPitch(0); });
        if (!map.getPitch() && !map.getBearing()) map.setMaxPitch(0);
      }
      el.classList.toggle('sm-3d', terrain);
    }
    function paintPlace() {
      if (!ready) return;
      map.getSource('dz-square').setData(place ? { type: 'Feature', properties: {}, geometry: { type: 'Polygon', coordinates: [place.corners.concat([place.corners[0]])] } } : EMPTY);
      if (place) {
        label.textContent = place.label || '';
        labelMark.setLngLat(place.corners[0]).addTo(map);
        targetMark.setLngLat(place.center).addTo(map);
      } else { labelMark.remove(); targetMark.remove(); }
      overlays();
    }
    // the square's label only when there's room for it, the target only while the square is too small to see
    function overlays() {
      if (!place || !ready) return;
      const a = map.project(place.corners[0]), b = map.project(place.corners[1]);
      const across = Math.hypot(b.x - a.x, b.y - a.y);
      label.style.visibility = across > 70 ? 'visible' : 'hidden';
      target.style.visibility = across < 40 ? 'visible' : 'hidden';
    }
    function paintResults() {
      resultMarks.forEach((m) => m.remove());
      resultMarks = [];
      if (!ready) return;
      results.forEach((r, i) => {
        const d = document.createElement('div');
        d.className = 'sm-result';
        d.appendChild(document.createElement('i'));
        if (i < 6) { const s = document.createElement('span'); s.textContent = String(r.name || '').split(',')[0]; d.appendChild(s); }
        resultMarks.push(new ml.Marker({ element: d, anchor: 'left', offset: [-5, 0] }).setLngLat([r.lon, r.lat]).addTo(map));
      });
    }
    function paintPeek() {
      if (!ready) return;
      if (map.getLayer('dz-peek')) map.removeLayer('dz-peek');
      if (map.getSource('dz-peek')) map.removeSource('dz-peek');
      if (!peek) return;
      const c = document.createElement('canvas');
      c.width = peek.img.naturalWidth || peek.img.width; c.height = peek.img.naturalHeight || peek.img.height;
      c.getContext('2d').drawImage(peek.img, 0, 0);
      map.addSource('dz-peek', { type: 'canvas', canvas: c, coordinates: peek.corners, animate: false });
      map.addLayer({ id: 'dz-peek', type: 'raster', source: 'dz-peek', paint: { 'raster-opacity': 0.9, 'raster-fade-duration': 0 } }, 'dz-square-fill');
    }
    function view() {
      const c = map.getCenter();
      return { lat: +c.lat.toFixed(5), lon: +c.lng.toFixed(5), zoom: +fromMl(map.getZoom(), c.lat, side()).toFixed(4) };
    }

    const api = {
      get mode() { return mode; },
      get terrain() { return terrain; },
      setMode(m) { mode = m === 'map' ? 'map' : 'satellite'; satWarned = false; satBroken = false; satErrors = 0; satOk = 0; applyMode(); },
      setTerrain(on) {
        terrain = !!on;
        canvas.setAttribute('aria-label', canvas.getAttribute('aria-label').replace(/ Drag with the right mouse button.*$/, '') + (terrain ? ' Drag with the right mouse button to tilt and turn the 3D terrain.' : ''));
        applyTerrain(true);
      },
      /** The map's square: { center [lon, lat], corners [[lon, lat] × 4] (north-west first, clockwise), label }, or null. */
      setPlace(p) { place = p; paintPlace(); },
      setResults(list) { results = list || []; paintResults(); },
      /** The look at the real heights: { img (loaded image), corners (as setPlace's) }, or null. */
      setPeek(p) { peek = p; paintPeek(); },
      /** Flies to a place; zoom in the simple globe's units. */
      flyTo(lat, lon, zoom) {
        map.flyTo({ center: [lon, lat], zoom: Math.min(MAX_ZOOM, toMl(zoom, lat, side())), duration: reduced ? 0 : 1600, essential: false });
      },
      /** Shows a place at once; zoom in the simple globe's units. */
      jump(lat, lon, zoom) { map.jumpTo({ center: [lon, lat], zoom: Math.min(MAX_ZOOM, toMl(zoom, lat, side())) }); },
      zoomBy(f) { map.easeTo({ zoom: Math.max(0, Math.min(MAX_ZOOM, map.getZoom() + Math.log2(f))), duration: reduced ? 0 : 300 }); },
      view,
      focus() { canvas.focus(); },
      destroy() {
        if (gone) return;
        gone = true;
        clearTimeout(startTimer);
        if (ro) ro.disconnect();
        resultMarks.forEach((m) => m.remove());
        try { map.remove(); } catch (e) { /* already gone */ }
      },
    };
    return api;
  }

  window.DZStreetMap = { can, load, create, toMl, fromMl, hosts: { style: STYLE, app: APP_TILES, satellite: SAT_WEB, heights: DEM_WEB } };
})();
