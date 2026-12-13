// The 3D editor's renderer (WebGL 2, no libraries): the ground from the height grid with the map's own satellite
// texture, every object as a simple shape of its real size, the sea, the brush and a metre grid.
(function () {
  'use strict';

  // ------------------------------------------------------------ what each kind of model looks like
  const SHAPE = { box: 0, cone: 1, crown: 2, dome: 3, rock: 4, road: 5, water: 6 };
  const SHAPES = 7;
  const KIND_SHAPE = { conifer: 1, leaftree: 2, bush: 3, reeds: 3, rock: 4, stone: 4, road: 5, pond: 6 };
  const CATS = [
    ['buildings', 'Buildings'], ['trees', 'Trees'], ['plants', 'Bushes and reeds'], ['rocks', 'Rocks'],
    ['walls', 'Walls and fences'], ['roads', 'Roads'], ['power', 'Power lines'], ['water', 'Water'], ['other', 'Other'],
  ];
  const BUILDING_KINDS = ['house', 'apartment', 'office', 'shop', 'school', 'hospital', 'civic', 'shed', 'garage', 'farm', 'industrial', 'church', 'military', 'hangar', 'tower', 'ruin', 'lighthouse'];
  function catOf(kind) {
    if (BUILDING_KINDS.includes(kind)) return 0;
    switch (kind) {
      case 'conifer': case 'leaftree': return 1;
      case 'bush': case 'reeds': return 2;
      case 'rock': case 'stone': return 3;
      case 'wall': return 4;
      case 'road': return 5;
      case 'pole': case 'power': return 6;
      case 'pond': return 7;
      default: return 8;
    }
  }
  const COLORS = {
    house: '#b9a68b', apartment: '#a8a39b', office: '#98a0aa', shop: '#b79b7b', school: '#bb8d70', hospital: '#dcd6cc', civic: '#8c98aa',
    church: '#d4c9b2', farm: '#9d6d4c', industrial: '#8e8e86', garage: '#918778', shed: '#8c7c64', military: '#717858', hangar: '#6e7562',
    tower: '#7f7f72', ruin: '#8c847a', lighthouse: '#eae4d8', conifer: '#2f4b2d', leaftree: '#4f6d37', bush: '#62803e', reeds: '#8c8f50',
    rock: '#8c8982', stone: '#918e86', wall: '#9c9586', road: '#3f3f3c', pond: '#3d5c68', pole: '#6d5c46', power: '#7c7c7c', prop: '#a28e6e', other: '#9c7ca2',
  };
  const rgb = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255);

  // ------------------------------------------------------------ unit meshes: x and z from -0.5 to 0.5, y from 0 to 1
  function mesh() { return { p: [], i: [] }; }
  function vert(m, x, y, z) { m.p.push(x, y, z); return m.p.length / 3 - 1; }
  function quad(m, a, b, c, d) { m.i.push(a, b, c, a, c, d); }
  function box(m, x0, y0, z0, x1, y1, z1) {
    const f = (pts) => { const v = pts.map((q) => vert(m, q[0], q[1], q[2])); quad(m, v[0], v[1], v[2], v[3]); };
    f([[x0, y0, z1], [x1, y0, z1], [x1, y1, z1], [x0, y1, z1]]); f([[x1, y0, z0], [x0, y0, z0], [x0, y1, z0], [x1, y1, z0]]);
    f([[x1, y0, z1], [x1, y0, z0], [x1, y1, z0], [x1, y1, z1]]); f([[x0, y0, z0], [x0, y0, z1], [x0, y1, z1], [x0, y1, z0]]);
    f([[x0, y1, z1], [x1, y1, z1], [x1, y1, z0], [x0, y1, z0]]); f([[x0, y0, z0], [x1, y0, z0], [x1, y0, z1], [x0, y0, z1]]);
  }
  /** A surface of revolution: rings of [y, radius], sides around (radius may be jittered by rj(i, k)). */
  function lathe(m, rings, sides, rj) {
    const base = m.p.length / 3;
    rings.forEach(([y, r], k) => {
      for (let i = 0; i < sides; i++) {
        const a = (i / sides) * Math.PI * 2, rr = r * (rj ? rj(i, k) : 1);
        vert(m, Math.cos(a) * rr, y, Math.sin(a) * rr);
      }
    });
    for (let k = 0; k + 1 < rings.length; k++)
      for (let i = 0; i < sides; i++) {
        const j = (i + 1) % sides;
        quad(m, base + k * sides + i, base + k * sides + j, base + (k + 1) * sides + j, base + (k + 1) * sides + i);
      }
  }
  function shapes() {
    const out = [];
    const b = mesh(); box(b, -0.5, 0, -0.5, 0.5, 1, 0.5); out[SHAPE.box] = b;
    const c = mesh(); lathe(c, [[0, 0.07], [0.2, 0.07]], 6); lathe(c, [[0.14, 0.001], [0.14, 0.5], [0.55, 0.3], [1, 0.0]], 8); out[SHAPE.cone] = c;
    const t = mesh(); lathe(t, [[0, 0.06], [0.5, 0.06]], 6);
    lathe(t, [0, 1, 2, 3, 4, 5, 6].map((k) => { const a = -Math.PI / 2 + (k / 6) * Math.PI; return [0.64 + Math.sin(a) * 0.36, Math.max(0.001, Math.cos(a) * 0.5)]; }), 9); out[SHAPE.crown] = t;
    const d = mesh(); lathe(d, [0, 1, 2, 3, 4].map((k) => { const a = (k / 4) * Math.PI / 2; return [Math.sin(a), Math.max(0.001, Math.cos(a) * 0.5)]; }), 9); out[SHAPE.dome] = d;
    const r = mesh(); lathe(r, [0, 1, 2, 3, 4].map((k) => { const a = -0.2 + (k / 4) * (Math.PI / 2 + 0.2); return [Math.max(0, Math.sin(a)), Math.max(0.001, Math.cos(a) * 0.5)]; }), 7,
      (i, k) => 0.82 + 0.36 * (((i * 7 + k * 13) * 2654435761 >>> 0) % 1000) / 1000); out[SHAPE.rock] = r;
    const q = mesh(); quad(q, vert(q, -0.5, 0, -0.5), vert(q, -0.5, 0, 0.5), vert(q, 0.5, 0, 0.5), vert(q, 0.5, 0, -0.5)); out[SHAPE.road] = q;
    const w = mesh(); quad(w, vert(w, -0.5, 0, -0.5), vert(w, -0.5, 0, 0.5), vert(w, 0.5, 0, 0.5), vert(w, 0.5, 0, -0.5)); out[SHAPE.water] = w;
    return out;
  }

  // ------------------------------------------------------------ shaders
  const HEIGHT_GLSL = `
uniform highp sampler2D uH; uniform float uCell; uniform int uGrid;
float hAt(vec2 p) {
  vec2 f = clamp(p / uCell, vec2(0.0), vec2(float(uGrid) - 1.001));
  ivec2 i = ivec2(floor(f)); vec2 a = f - vec2(i);
  float h00 = texelFetch(uH, i, 0).r, h10 = texelFetch(uH, i + ivec2(1, 0), 0).r;
  float h01 = texelFetch(uH, i + ivec2(0, 1), 0).r, h11 = texelFetch(uH, i + ivec2(1, 1), 0).r;
  return mix(mix(h00, h10, a.x), mix(h01, h11, a.x), a.y);
}`;
  const FOG_GLSL = `
uniform vec3 uSky; uniform float uFog;
vec3 fog(vec3 c, float d) { return mix(c, uSky, 1.0 - exp(-d * uFog)); }`;

  const TERRAIN_VS = `#version 300 es
precision highp float; precision highp int;
layout(location=0) in vec3 aV; // grid column, row (inside the tile), 1 on the skirt
uniform mat4 uVP; uniform ivec3 uTile; // first column, first row, step
uniform float uSize;
${HEIGHT_GLSL}
out vec3 vW; out vec3 vN; out vec2 vUV;
float hc(ivec2 c) { return texelFetch(uH, clamp(c, ivec2(0), ivec2(uGrid - 1)), 0).r; }
void main() {
  ivec2 c = clamp(uTile.xy + ivec2(aV.xy), ivec2(0), ivec2(uGrid - 1));
  float h = hc(c);
  int s = uTile.z;
  float hl = hc(c - ivec2(s, 0)), hr = hc(c + ivec2(s, 0)), hd = hc(c - ivec2(0, s)), hu = hc(c + ivec2(0, s));
  vN = normalize(vec3(hl - hr, 2.0 * float(s) * uCell, hd - hu));
  vec3 w = vec3(float(c.x) * uCell, h - aV.z * (6.0 + 3.0 * float(s)), float(c.y) * uCell);
  vW = w; vUV = vec2(w.x / uSize, 1.0 - w.z / uSize);
  gl_Position = uVP * vec4(w, 1.0);
}`;
  const TERRAIN_FS = `#version 300 es
precision highp float;
in vec3 vW; in vec3 vN; in vec2 vUV;
uniform sampler2D uGround; uniform vec3 uEye; uniform vec3 uSun;
uniform vec4 uBrush; uniform vec3 uBrushCol; uniform float uGridStep; uniform float uSize;
${FOG_GLSL}
out vec4 o;
void main() {
  vec3 n = normalize(vN);
  vec3 c = texture(uGround, vUV).rgb;
  float lit = 0.62 + 0.5 * max(dot(n, uSun), 0.0);
  c *= lit;
  if (uGridStep > 0.0) {
    vec2 g = abs(fract(vW.xz / uGridStep + 0.5) - 0.5) / fwidth(vW.xz / uGridStep);
    float line = 1.0 - min(min(g.x, g.y), 1.0);
    c = mix(c, vec3(0.93, 0.9, 0.8), line * 0.45);
  }
  if (uBrush.z > 0.0) {
    float d = distance(vW.xz, uBrush.xy), w = max(fwidth(d) * 1.5, uBrush.z * 0.012);
    float ring = 1.0 - smoothstep(0.0, w, abs(d - uBrush.z));
    float inside = 1.0 - smoothstep(uBrush.z - w, uBrush.z, d);
    c = mix(c, uBrushCol, inside * 0.12 + ring * 0.85);
  }
  // the map's edge
  vec2 e = min(vW.xz, uSize - vW.xz);
  if (min(e.x, e.y) < 0.0) c *= 0.55;
  o = vec4(fog(c, distance(vW, uEye)), 1.0);
}`;

  const OBJECT_VS = `#version 300 es
precision highp float; precision highp int;
layout(location=0) in vec3 aP;
layout(location=1) in vec4 iA; layout(location=2) in vec4 iU; layout(location=3) in vec4 iD; layout(location=4) in vec2 iI;
uniform mat4 uVP; uniform vec3 uEye; uniform float uDist; uniform int uHide; uniform int uDrape; uniform int uShowChanged;
uniform highp sampler2D uModels;
${HEIGHT_GLSL}
out vec3 vW; out vec3 vC; flat out int vS;
void main() {
  int m = int(iI.x + 0.5), st = int(iI.y + 0.5);
  vec4 d = texelFetch(uModels, ivec2(m, 0), 0);
  vec4 col = texelFetch(uModels, ivec2(m, 1), 0);
  int cat = int(col.a + 0.5);
  vec3 pos = vec3(iA.w, iU.w, iD.w);
  if (st == 1 || ((uHide >> cat) & 1) == 1 || (st != 2 && st != 4 && distance(pos.xz, uEye.xz) > uDist)) { gl_Position = vec4(2.0, 2.0, 2.0, 1.0); return; }
  vec3 l = vec3(aP.x * d.x, aP.y * max(d.y, 0.06) - d.w, aP.z * d.z);
  vec3 w = iA.xyz * l.x + iU.xyz * l.y + iD.xyz * l.z + pos;
  if (uDrape == 1) w.y = hAt(w.xz) + 0.14;
  vW = w; vC = col.rgb; vS = st == 5 && uShowChanged == 0 ? 0 : st;
  gl_Position = uVP * vec4(w, 1.0);
}`;
  const OBJECT_FS = `#version 300 es
precision highp float; precision highp int;
in vec3 vW; in vec3 vC; flat in int vS;
uniform vec3 uEye; uniform vec3 uSun; uniform float uWater;
${FOG_GLSL}
out vec4 o;
void main() {
  vec3 n = normalize(cross(dFdx(vW), dFdy(vW)));
  if (dot(n, uEye - vW) < 0.0) n = -n;
  vec3 c = vC * (0.55 + 0.55 * max(dot(n, uSun), 0.0) + 0.08 * n.y);
  if (vS == 2) c = mix(c, vec3(1.0, 0.52, 0.2), 0.55) + vec3(0.08, 0.04, 0.0);
  else if (vS == 3) c = mix(c, vec3(1.0, 0.92, 0.6), 0.35);
  else if (vS == 4) c = mix(c, vec3(0.45, 0.85, 1.0), 0.55);
  else if (vS == 5) c = mix(c, vec3(0.5, 0.75, 1.0), 0.35);
  o = vec4(fog(c, distance(vW, uEye)), uWater > 0.5 ? 0.8 : 1.0);
}`;

  const SEA_VS = `#version 300 es
precision highp float;
layout(location=0) in vec2 aP;
uniform mat4 uVP; uniform float uSize;
out vec3 vW;
void main() { vec3 w = vec3(-6000.0 + aP.x * (uSize + 12000.0), 0.0, -6000.0 + aP.y * (uSize + 12000.0)); vW = w; gl_Position = uVP * vec4(w, 1.0); }`;
  const SEA_FS = `#version 300 es
precision highp float;
in vec3 vW; uniform vec3 uEye;
${FOG_GLSL}
out vec4 o;
void main() {
  float view = clamp(abs(uEye.y - vW.y) / max(distance(uEye, vW), 1.0), 0.0, 1.0);
  vec3 c = mix(vec3(0.34, 0.45, 0.48), vec3(0.16, 0.29, 0.35), view);
  o = vec4(fog(c, distance(vW, uEye)), mix(0.92, 0.62, view));
}`;

  function compile(gl, vs, fs) {
    const sh = (type, src) => {
      const s = gl.createShader(type); gl.shaderSource(s, src); gl.compileShader(s);
      if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error('Shader: ' + gl.getShaderInfoLog(s));
      return s;
    };
    const p = gl.createProgram();
    gl.attachShader(p, sh(gl.VERTEX_SHADER, vs)); gl.attachShader(p, sh(gl.FRAGMENT_SHADER, fs));
    gl.linkProgram(p);
    if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error('Program: ' + gl.getProgramInfoLog(p));
    const u = {};
    const n = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS);
    for (let i = 0; i < n; i++) { const info = gl.getActiveUniform(p, i); u[info.name] = gl.getUniformLocation(p, info.name); }
    return { p, u };
  }

  // ------------------------------------------------------------ matrices (column-major, as WebGL wants)
  const M4 = {
    perspective(fov, aspect, near, far) {
      const f = 1 / Math.tan(fov / 2), nf = 1 / (near - far);
      return new Float32Array([f / aspect, 0, 0, 0, 0, f, 0, 0, 0, 0, (far + near) * nf, -1, 0, 0, 2 * far * near * nf, 0]);
    },
    /** View matrix from the eye and its forward, right and up directions. */
    view(e, f, r, u) {
      return new Float32Array([r[0], u[0], -f[0], 0, r[1], u[1], -f[1], 0, r[2], u[2], -f[2], 0,
        -(r[0] * e[0] + r[1] * e[1] + r[2] * e[2]), -(u[0] * e[0] + u[1] * e[1] + u[2] * e[2]), f[0] * e[0] + f[1] * e[1] + f[2] * e[2], 1]);
    },
    mul(a, b) {
      const o = new Float32Array(16);
      for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++) {
        let s = 0; for (let k = 0; k < 4; k++) s += a[k * 4 + r] * b[c * 4 + k];
        o[c * 4 + r] = s;
      }
      return o;
    },
    /** The six planes (a, b, c, d) of the view: a point is inside when a·x + b·y + c·z + d >= 0 for all. */
    planes(m) {
      const row = (r) => [m[r], m[4 + r], m[8 + r], m[12 + r]];
      const r0 = row(0), r1 = row(1), r2 = row(2), r3 = row(3);
      return [[1, r0], [-1, r0], [1, r1], [-1, r1], [1, r2], [-1, r2]].map(([s, r]) => r3.map((v, i) => v + s * r[i]));
    },
  };

  // ------------------------------------------------------------ the renderer
  const TILE = 128;          // height cells per ground tile
  const STRIDE = 14;         // floats per object instance: aside+x, up+y, dir+z, model, state

  function create(canvas) {
    const gl = canvas.getContext('webgl2', { antialias: true, alpha: false, preserveDrawingBuffer: false, powerPreference: 'high-performance' });
    if (!gl) return null;
    const progT = compile(gl, TERRAIN_VS, TERRAIN_FS), progO = compile(gl, OBJECT_VS, OBJECT_FS), progS = compile(gl, SEA_VS, SEA_FS);
    const aniso = gl.getExtension('EXT_texture_filter_anisotropic');
    const maxTex = gl.getParameter(gl.MAX_TEXTURE_SIZE);
    const R = { gl, maxTex, grid: 0, cell: 1, size: 1, tiles: [], lods: [], hTex: null, gTex: null, mTex: null, models: 0 };

    // ---- ground tiles: one vertex grid (plus a skirt round it) for every tile, an index list per level of detail
    const tv = [];
    for (let j = 0; j <= TILE; j++) for (let i = 0; i <= TILE; i++) tv.push(i, j, 0);
    const edge = [];
    for (let k = 0; k <= TILE; k++) edge.push([k, 0], [TILE, k], [TILE - k, TILE], [0, TILE - k]);
    const skirtBase = tv.length / 3;
    const skirtOf = new Map();
    edge.forEach(([i, j]) => { const key = i + ',' + j; if (!skirtOf.has(key)) { skirtOf.set(key, tv.length / 3); tv.push(i, j, 1); } });
    void skirtBase;
    const tVao = gl.createVertexArray();
    gl.bindVertexArray(tVao);
    const tBuf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, tBuf); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(tv), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0);
    const id = (i, j) => j * (TILE + 1) + i;
    for (let s = 1; s <= 32; s *= 2) {
      const ix = [];
      for (let j = 0; j < TILE; j += s) for (let i = 0; i < TILE; i += s) ix.push(id(i, j), id(i + s, j), id(i + s, j + s), id(i, j), id(i + s, j + s), id(i, j + s));
      const side = (pts) => { for (let k = 0; k + 1 < pts.length; k++) { const [a, b] = [pts[k], pts[k + 1]]; const sa = skirtOf.get(a.join(',')), sb = skirtOf.get(b.join(',')); ix.push(id(a[0], a[1]), sa, sb, id(a[0], a[1]), sb, id(b[0], b[1])); } };
      const run = (f) => { const l = []; for (let k = 0; k <= TILE; k += s) l.push(f(k)); return l; };
      side(run((k) => [k, 0])); side(run((k) => [TILE, k])); side(run((k) => [TILE - k, TILE])); side(run((k) => [0, TILE - k]));
      const b = gl.createBuffer(); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, b); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint32Array(ix), gl.STATIC_DRAW);
      R.lods.push({ s, buf: b, n: ix.length });
    }
    gl.bindVertexArray(null);

    // ---- object meshes, each with its own vertex array; instances are pointed at for every draw
    const meshes = shapes().map((m) => {
      const vao = gl.createVertexArray(); gl.bindVertexArray(vao);
      const vb = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, vb); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(m.p), gl.STATIC_DRAW);
      gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0);
      const ib = gl.createBuffer(); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint16Array(m.i), gl.STATIC_DRAW);
      for (let a = 1; a <= 4; a++) { gl.enableVertexAttribArray(a); gl.vertexAttribDivisor(a, 1); }
      gl.bindVertexArray(null);
      return { vao, n: m.i.length };
    });
    const staticBuf = gl.createBuffer(), looseBuf = gl.createBuffer();
    R.static = { count: 0, starts: null, gN: 0, pages: new Set(), data: null };
    R.loose = { counts: new Array(SHAPES).fill(0), offsets: new Array(SHAPES).fill(0) };

    // ---- sea
    const sVao = gl.createVertexArray(); gl.bindVertexArray(sVao);
    const sBuf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, sBuf); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([0, 0, 1, 0, 1, 1, 0, 0, 1, 1, 0, 1]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    gl.bindVertexArray(null);

    function texture(unit) { const t = gl.createTexture(); gl.activeTexture(gl.TEXTURE0 + unit); gl.bindTexture(gl.TEXTURE_2D, t); return t; }

    /** The height grid (row 0 south). */
    R.setWorld = (w) => {
      R.grid = w.grid; R.cell = w.cell; R.size = w.size; R.H = w.H;
      if (R.hTex) gl.deleteTexture(R.hTex);
      R.hTex = texture(0);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.R32F, w.grid, w.grid, 0, gl.RED, gl.FLOAT, w.H);
      R.tiles = [];
      const nt = Math.ceil((w.grid - 1) / TILE);
      for (let tj = 0; tj < nt; tj++) for (let ti = 0; ti < nt; ti++) R.tiles.push({ c: ti * TILE, r: tj * TILE, lo: 0, hi: 0 });
      R.tileN = nt;
      R.heightsChanged(0, 0, w.grid, w.grid, true);
    };
    /** After the editor changed heights in a rectangle of cells: the texture and the tiles' height ranges. */
    R.heightsChanged = (c0, r0, cw, rh, skipUpload) => {
      c0 = Math.max(0, c0); r0 = Math.max(0, r0); cw = Math.min(R.grid - c0, cw); rh = Math.min(R.grid - r0, rh);
      if (cw <= 0 || rh <= 0) return;
      if (!skipUpload) {
        gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, R.hTex);
        gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1);
        gl.pixelStorei(gl.UNPACK_ROW_LENGTH, R.grid); gl.pixelStorei(gl.UNPACK_SKIP_PIXELS, c0); gl.pixelStorei(gl.UNPACK_SKIP_ROWS, r0);
        gl.texSubImage2D(gl.TEXTURE_2D, 0, c0, r0, cw, rh, gl.RED, gl.FLOAT, R.H);
        gl.pixelStorei(gl.UNPACK_ROW_LENGTH, 0); gl.pixelStorei(gl.UNPACK_SKIP_PIXELS, 0); gl.pixelStorei(gl.UNPACK_SKIP_ROWS, 0);
      }
      const t0 = Math.floor(Math.max(0, c0 - 1) / TILE), t1 = Math.floor(Math.min(R.grid - 1, c0 + cw) / TILE);
      const u0 = Math.floor(Math.max(0, r0 - 1) / TILE), u1 = Math.floor(Math.min(R.grid - 1, r0 + rh) / TILE);
      for (let tj = u0; tj <= Math.min(R.tileN - 1, u1); tj++) for (let ti = t0; ti <= Math.min(R.tileN - 1, t1); ti++) {
        const t = R.tiles[tj * R.tileN + ti];
        let lo = Infinity, hi = -Infinity;
        for (let r = t.r; r <= Math.min(R.grid - 1, t.r + TILE); r++) for (let c = t.c; c <= Math.min(R.grid - 1, t.c + TILE); c++) { const h = R.H[r * R.grid + c]; if (h < lo) lo = h; if (h > hi) hi = h; }
        t.lo = lo - 40; t.hi = hi;
      }
    };

    /** The ground's colours: RGB bytes, n × n, row 0 north. */
    R.setGround = (bytes, n) => {
      if (R.gTex) gl.deleteTexture(R.gTex);
      R.gTex = texture(1);
      gl.pixelStorei(gl.UNPACK_ALIGNMENT, 1);
      if (!bytes || n > maxTex) { gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGB8, 1, 1, 0, gl.RGB, gl.UNSIGNED_BYTE, new Uint8Array([96, 110, 62])); n = 1; }
      else gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGB8, n, n, 0, gl.RGB, gl.UNSIGNED_BYTE, bytes);
      gl.generateMipmap(gl.TEXTURE_2D);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      if (aniso) gl.texParameterf(gl.TEXTURE_2D, aniso.TEXTURE_MAX_ANISOTROPY_EXT, Math.min(8, gl.getParameter(aniso.MAX_TEXTURE_MAX_ANISOTROPY_EXT)));
    };

    /** The model table: sizes (x, height, z, centre height) and colour plus layer, two texels per model. */
    R.setModels = (models) => {
      if (R.mTex) gl.deleteTexture(R.mTex);
      R.mTex = texture(2);
      const n = Math.max(1, models.length), d = new Float32Array(n * 8);
      models.forEach((m, i) => {
        d.set([m.x, m.h, m.z, m.c], i * 4);
        const c = rgb(COLORS[m.k] || COLORS.other);
        d.set([c[0], c[1], c[2], catOf(m.k)], (n + i) * 4);
      });
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA32F, n, 2, 0, gl.RGBA, gl.FLOAT, d);
      R.models = n;
    };

    /**
     * The objects, sorted by shape and then by cell (gN × gN cells, row-major): data has STRIDE floats each;
     * starts[s] has gN² + 1 numbers, where shape s's objects of cell k begin and end.
     */
    R.setStatic = (data, starts, gN) => {
      gl.bindBuffer(gl.ARRAY_BUFFER, staticBuf);
      gl.bufferData(gl.ARRAY_BUFFER, data.byteLength ? data : new Float32Array(STRIDE), gl.DYNAMIC_DRAW);
      R.static = { count: data.length / STRIDE, starts, gN, pages: new Set(), data };
    };
    const PAGE = 2048;
    /** An object in the static list changed (its numbers are already in data): uploaded before the next frame. */
    R.touchStatic = (slot) => R.static.pages.add((slot / PAGE) | 0);
    function flushStatic() {
      const s = R.static;
      if (!s.pages.size) return;
      gl.bindBuffer(gl.ARRAY_BUFFER, staticBuf);
      for (const p of s.pages) {
        const from = p * PAGE * STRIDE, to = Math.min(s.data.length, from + PAGE * STRIDE);
        if (to > from) gl.bufferSubData(gl.ARRAY_BUFFER, from * 4, s.data, from, to - from);
      }
      s.pages.clear();
    }
    /** Objects drawn wherever they are (moved far, placed, selected): data sorted by shape, counts per shape. */
    R.setLoose = (data, counts) => {
      gl.bindBuffer(gl.ARRAY_BUFFER, looseBuf);
      gl.bufferData(gl.ARRAY_BUFFER, data.byteLength ? data : new Float32Array(STRIDE), gl.DYNAMIC_DRAW);
      let off = 0;
      for (let s = 0; s < SHAPES; s++) { R.loose.offsets[s] = off; R.loose.counts[s] = counts[s]; off += counts[s]; }
    };

    function drawInstances(buf, shape, first, count) {
      if (count <= 0) return;
      const m = meshes[shape];
      gl.bindVertexArray(m.vao);
      gl.bindBuffer(gl.ARRAY_BUFFER, buf);
      const b = first * STRIDE * 4, st = STRIDE * 4;
      gl.vertexAttribPointer(1, 4, gl.FLOAT, false, st, b);
      gl.vertexAttribPointer(2, 4, gl.FLOAT, false, st, b + 16);
      gl.vertexAttribPointer(3, 4, gl.FLOAT, false, st, b + 32);
      gl.vertexAttribPointer(4, 2, gl.FLOAT, false, st, b + 48);
      gl.drawElementsInstanced(gl.TRIANGLES, m.n, gl.UNSIGNED_SHORT, 0, count);
      R.stats.instances += count; R.stats.calls++;
    }

    /**
     * One frame. v: { vp, eye, sun, sky, fog, dist, hide, brush:[x,z,r,on], brushCol, gridStep, showChanged, cells:{c0,c1,r0,r1} }.
     */
    R.draw = (v) => {
      R.stats = { instances: 0, calls: 0, tiles: 0 };
      const w = canvas.width, h = canvas.height;
      gl.viewport(0, 0, w, h);
      gl.clearColor(v.sky[0], v.sky[1], v.sky[2], 1);
      gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
      gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL);
      gl.enable(gl.CULL_FACE); gl.cullFace(gl.BACK); gl.frontFace(gl.CCW);
      gl.disable(gl.BLEND);
      if (!R.hTex) return;
      flushStatic();
      gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, R.hTex);
      gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, R.gTex);
      gl.activeTexture(gl.TEXTURE2); gl.bindTexture(gl.TEXTURE_2D, R.mTex);

      // ---- ground
      gl.disable(gl.CULL_FACE); // skirts face both ways
      gl.useProgram(progT.p);
      const U = progT.u;
      gl.uniformMatrix4fv(U.uVP, false, v.vp);
      gl.uniform1i(U.uH, 0); gl.uniform1i(U.uGround, 1);
      gl.uniform1f(U.uCell, R.cell); gl.uniform1i(U.uGrid, R.grid); gl.uniform1f(U.uSize, R.size);
      gl.uniform3fv(U.uEye, v.eye); gl.uniform3fv(U.uSun, v.sun); gl.uniform3fv(U.uSky, v.sky); gl.uniform1f(U.uFog, v.fog);
      gl.uniform4fv(U.uBrush, v.brush); gl.uniform3fv(U.uBrushCol, v.brushCol); gl.uniform1f(U.uGridStep, v.gridStep);
      gl.bindVertexArray(tVao);
      const planes = M4.planes(v.vp), span = TILE * R.cell;
      for (const t of R.tiles) {
        const x0 = t.c * R.cell, z0 = t.r * R.cell, x1 = x0 + span, z1 = z0 + span;
        let out = false;
        for (const p of planes) {
          const x = p[0] >= 0 ? x1 : x0, y = p[1] >= 0 ? t.hi : t.lo, z = p[2] >= 0 ? z1 : z0;
          if (p[0] * x + p[1] * y + p[2] * z + p[3] < 0) { out = true; break; }
        }
        if (out) continue;
        const cx = Math.min(Math.max(v.eye[0], x0), x1), cz = Math.min(Math.max(v.eye[2], z0), z1), cy = Math.min(Math.max(v.eye[1], t.lo), t.hi);
        const d = Math.hypot(cx - v.eye[0], cy - v.eye[1], cz - v.eye[2]);
        let k = Math.floor(Math.log2(Math.max(1, d / (R.cell * 48))));
        k = Math.max(0, Math.min(R.lods.length - 1, k));
        const lod = R.lods[k];
        gl.uniform3i(U.uTile, t.c, t.r, lod.s);
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, lod.buf);
        gl.drawElements(gl.TRIANGLES, lod.n, gl.UNSIGNED_INT, 0);
        R.stats.tiles++;
      }
      gl.bindVertexArray(null);

      // ---- objects
      gl.disable(gl.CULL_FACE); // x east, z north and y up is a left-handed world: draw both sides
      gl.useProgram(progO.p);
      const O = progO.u;
      gl.uniformMatrix4fv(O.uVP, false, v.vp);
      gl.uniform1i(O.uH, 0); gl.uniform1i(O.uModels, 2);
      gl.uniform1f(O.uCell, R.cell); gl.uniform1i(O.uGrid, R.grid);
      gl.uniform3fv(O.uEye, v.eye); gl.uniform3fv(O.uSun, v.sun); gl.uniform3fv(O.uSky, v.sky); gl.uniform1f(O.uFog, v.fog);
      gl.uniform1f(O.uDist, v.dist); gl.uniform1i(O.uHide, v.hide); gl.uniform1i(O.uShowChanged, v.showChanged ? 1 : 0);
      const st = R.static, c = v.cells;
      for (let s = 0; s < SHAPES; s++) {
        if (s === SHAPE.water) continue;
        gl.uniform1i(O.uDrape, s === SHAPE.road ? 1 : 0); gl.uniform1f(O.uWater, 0);
        if (st.starts && c) {
          const a = st.starts[s];
          for (let r = c.r0; r <= c.r1; r++) {
            const from = a[r * st.gN + c.c0], to = a[r * st.gN + c.c1 + 1];
            drawInstances(staticBuf, s, from, to - from);
          }
        }
        drawInstances(looseBuf, s, R.loose.offsets[s], R.loose.counts[s]);
      }

      // ---- the sea (DayZ's water is everywhere at 0 m), then ponds, both see-through
      gl.disable(gl.CULL_FACE);
      gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
      gl.depthMask(false);
      gl.useProgram(progS.p);
      gl.uniformMatrix4fv(progS.u.uVP, false, v.vp); gl.uniform1f(progS.u.uSize, R.size);
      gl.uniform3fv(progS.u.uEye, v.eye); gl.uniform3fv(progS.u.uSky, v.sky); gl.uniform1f(progS.u.uFog, v.fog);
      gl.bindVertexArray(sVao);
      gl.drawArrays(gl.TRIANGLES, 0, 6);
      gl.useProgram(progO.p);
      gl.uniform1i(O.uDrape, 0); gl.uniform1f(O.uWater, 1);
      if (st.starts && c) {
        const a = st.starts[SHAPE.water];
        for (let r = c.r0; r <= c.r1; r++) drawInstances(staticBuf, SHAPE.water, a[r * st.gN + c.c0], a[r * st.gN + c.c1 + 1] - a[r * st.gN + c.c0]);
      }
      drawInstances(looseBuf, SHAPE.water, R.loose.offsets[SHAPE.water], R.loose.counts[SHAPE.water]);
      gl.depthMask(true);
      gl.disable(gl.BLEND);
      gl.bindVertexArray(null);
    };

    R.lost = () => gl.isContextLost();
    R.stats = { instances: 0, calls: 0, tiles: 0 };
    return R;
  }

  const shapeOf = (kind) => (KIND_SHAPE[kind] != null ? KIND_SHAPE[kind] : SHAPE.box);
  window.DZ3DGL = { create, M4, SHAPE, SHAPES, STRIDE, CATS, catOf, shapeOf, COLORS, BUILDING_KINDS };
})();
