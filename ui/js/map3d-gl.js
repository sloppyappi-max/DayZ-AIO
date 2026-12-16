// The 3D editor's renderer (WebGL 2, no libraries), made to look like DayZ: a hazy sky with clouds, sun and shadows,
// the ground from the height grid with the map's own satellite texture and close-up grass, every object as a simple
// shape of its real size (houses with tiled roofs and windows, spruces, leafy trees), the sea, the brush and a grid.
(function () {
  'use strict';

  // ------------------------------------------------------------ what each kind of model looks like
  const SHAPE = { box: 0, cone: 1, crown: 2, dome: 3, rock: 4, road: 5, water: 6, gable: 7, barn: 8, flat: 9, vault: 10, tower: 11 };
  const SHAPES = 12;
  const KIND_SHAPE = {
    conifer: 1, leaftree: 2, bush: 3, reeds: 3, plant: 3, rock: 4, stone: 4, road: 5, pond: 6,
    house: 7, shed: 7, civic: 7, farm: 8, church: 8,
    apartment: 9, office: 9, shop: 9, school: 9, hospital: 9, industrial: 9, garage: 9, military: 9, tower: 9, ruin: 9,
    hangar: 10, lighthouse: 11,
  };
  const CATS = [
    ['buildings', 'Buildings'], ['trees', 'Trees'], ['plants', 'Bushes and reeds'], ['rocks', 'Rocks'],
    ['walls', 'Walls and fences'], ['roads', 'Roads'], ['power', 'Power lines'], ['water', 'Water'], ['other', 'Other'],
  ];
  const BUILDING_KINDS = ['house', 'apartment', 'office', 'shop', 'school', 'hospital', 'civic', 'shed', 'garage', 'farm', 'industrial', 'church', 'military', 'hangar', 'tower', 'ruin', 'lighthouse'];
  function catOf(kind) {
    if (BUILDING_KINDS.includes(kind)) return 0;
    switch (kind) {
      case 'conifer': case 'leaftree': return 1;
      case 'bush': case 'reeds': case 'plant': return 2;
      case 'rock': case 'stone': return 3;
      case 'wall': return 4;
      case 'road': return 5;
      case 'pole': case 'power': return 6;
      case 'pond': return 7;
      default: return 8;
    }
  }
  // walls (and the colour in the model list)
  const COLORS = {
    house: '#b9a68b', apartment: '#a19c93', office: '#959ca4', shop: '#b39a7d', school: '#b28f74', hospital: '#d2cdc2', civic: '#a8977f',
    church: '#d2c8b4', farm: '#8a6a4e', industrial: '#8b8a82', garage: '#8f877a', shed: '#7d6a52', military: '#6f7657', hangar: '#6c735f',
    tower: '#7f7f72', ruin: '#857d72', lighthouse: '#e6e0d3', conifer: '#2b4429', leaftree: '#4a6634', bush: '#5a7539', reeds: '#8a8c55', plant: '#6b7d42',
    rock: '#85827b', stone: '#8c8981', wall: '#8f897c', road: '#47474a', pond: '#3d5c68', pole: '#5d4e3c', power: '#77776f', prop: '#9a8668', other: '#8d8478',
  };
  // roofs: tiles on houses, tar and tin on the rest
  const ROOFS = {
    house: '#7b3b2b', shed: '#5a4f45', civic: '#6e3a2c', farm: '#5c574e', church: '#56635c', apartment: '#3d3d3b', office: '#3e3f40',
    shop: '#41403d', school: '#3e3d3b', hospital: '#4b4b49', industrial: '#5a5852', garage: '#484742', military: '#4c5242', tower: '#46463f',
    ruin: '#4a4640', hangar: '#5d6353', lighthouse: '#8c2b22',
  };
  // how the surface is drawn: 1 house (painted walls, tiled roof, windows), 2 block (rows of windows), 3 industrial (high
  // windows, tin), 4 wood or ruin (no glass), 5 plants, 6 rock, 7 road, 8 wall
  const STYLES = {
    house: 1, civic: 2, apartment: 2, office: 2, shop: 2, school: 2, hospital: 2, church: 2, tower: 2,
    industrial: 3, garage: 3, military: 3, hangar: 3, farm: 4, shed: 4, ruin: 4,
    conifer: 5, leaftree: 5, bush: 5, reeds: 5, plant: 5, rock: 6, stone: 6, road: 7, wall: 8,
  };
  const rgb = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255);

  // ------------------------------------------------------------ the light: DayZ's hazy daylight, an overcast day, dawn and dusk
  const LIGHTS = {
    day: { name: 'Day', sun: [0.34, 0.72, -0.6], sunCol: [0.832, 0.776, 0.672], ambS: [0.36, 0.414, 0.477], ambG: [0.261, 0.252, 0.216], zen: [0.32, 0.46, 0.62], hor: [0.71, 0.76, 0.78], cloud: [0.44, 0.76, 0.85], cloudCol: [0.94, 0.94, 0.93], fog: 1, shadow: 0.85, disc: 1 },
    overcast: { name: 'Overcast', sun: [0.25, 0.86, -0.45], sunCol: [0.32, 0.32, 0.32], ambS: [0.54, 0.558, 0.576], ambG: [0.36, 0.36, 0.342], zen: [0.5, 0.54, 0.58], hor: [0.67, 0.69, 0.7], cloud: [0.22, 0.62, 0.97], cloudCol: [0.71, 0.72, 0.74], fog: 1.5, shadow: 0.3, disc: 0 },
    morning: { name: 'Morning mist', sun: [0.82, 0.24, -0.52], sunCol: [0.88, 0.656, 0.464], ambS: [0.36, 0.42, 0.51], ambG: [0.234, 0.216, 0.198], zen: [0.3, 0.42, 0.6], hor: [0.8, 0.75, 0.68], cloud: [0.52, 0.84, 0.7], cloudCol: [0.98, 0.87, 0.77], fog: 1.7, shadow: 0.8, disc: 1 },
    evening: { name: 'Evening', sun: [-0.83, 0.19, -0.52], sunCol: [0.92, 0.56, 0.336], ambS: [0.288, 0.306, 0.414], ambG: [0.216, 0.189, 0.171], zen: [0.24, 0.31, 0.5], hor: [0.86, 0.67, 0.51], cloud: [0.5, 0.82, 0.72], cloudCol: [1, 0.78, 0.62], fog: 1.3, shadow: 0.8, disc: 1 },
  };
  const norm3 = (v) => { const l = Math.hypot(v[0], v[1], v[2]) || 1; return [v[0] / l, v[1] / l, v[2] / l]; };

  // ------------------------------------------------------------ unit meshes: x and z from -0.5 to 0.5, y from 0 to 1
  // every vertex: x, y, z, material (0 the walls or leaves, 1 the roof, 2 bark, 3 brick) and a normal (0 0 0: flat)
  function mesh() { return { p: [], n: [], i: [] }; }
  function vert(m, x, y, z, mat, nx, ny, nz) { m.p.push(x, y, z, mat || 0); m.n.push(nx || 0, ny || 0, nz || 0); return m.p.length / 4 - 1; }
  function quad(m, a, b, c, d) { m.i.push(a, b, c, a, c, d); }
  function poly(m, mat, pts) { const v = pts.map((q) => vert(m, q[0], q[1], q[2], mat)); for (let k = 1; k + 1 < v.length; k++) m.i.push(v[0], v[k], v[k + 1]); }
  /** A box; mats: [sides, top]; the bottom is left out when open is set. */
  function box(m, x0, y0, z0, x1, y1, z1, mat, top, open) {
    const f = (mt, pts) => poly(m, mt, pts);
    mat = mat || 0; top = top == null ? mat : top;
    f(mat, [[x0, y0, z1], [x1, y0, z1], [x1, y1, z1], [x0, y1, z1]]); f(mat, [[x1, y0, z0], [x0, y0, z0], [x0, y1, z0], [x1, y1, z0]]);
    f(mat, [[x1, y0, z1], [x1, y0, z0], [x1, y1, z0], [x1, y1, z1]]); f(mat, [[x0, y0, z0], [x0, y0, z1], [x0, y1, z1], [x0, y1, z0]]);
    f(top, [[x0, y1, z1], [x1, y1, z1], [x1, y1, z0], [x0, y1, z0]]);
    if (!open) f(mat, [[x0, y0, z0], [x1, y0, z0], [x1, y0, z1], [x0, y0, z1]]);
  }
  const jit = (i, k, seed) => (((i * 7 + k * 13 + seed * 31) * 2654435761 >>> 0) % 1000) / 1000;
  /** A surface of revolution round (cx, cz): rings of [y, radius]; rj(i, k) scales a vertex's radius. Smooth normals. */
  function lathe(m, rings, sides, rj, mat, cx, cz, flat) {
    cx = cx || 0; cz = cz || 0;
    const base = m.p.length / 4;
    rings.forEach(([y, r], k) => {
      const a = rings[Math.max(0, k - 1)], b = rings[Math.min(rings.length - 1, k + 1)];
      let ny = -(b[1] - a[1]), nr = b[0] - a[0];
      const l = Math.hypot(ny, nr) || 1; ny /= l; nr /= l;
      for (let i = 0; i < sides; i++) {
        const t = (i / sides) * Math.PI * 2, rr = r * (rj ? rj(i, k) : 1);
        if (flat) vert(m, cx + Math.cos(t) * rr, y, cz + Math.sin(t) * rr, mat);
        else vert(m, cx + Math.cos(t) * rr, y, cz + Math.sin(t) * rr, mat, Math.cos(t) * nr, ny, Math.sin(t) * nr);
      }
    });
    for (let k = 0; k + 1 < rings.length; k++)
      for (let i = 0; i < sides; i++) {
        const j = (i + 1) % sides;
        quad(m, base + k * sides + i, base + k * sides + j, base + (k + 1) * sides + j, base + (k + 1) * sides + i);
      }
  }
  /** A lumpy ball of leaves: centre, radius across and up. */
  function blob(m, cx, cy, cz, rx, ry, seed, mat) {
    const rings = [];
    for (let k = 0; k <= 6; k++) { const a = -Math.PI / 2 + (k / 6) * Math.PI; rings.push([cy + Math.sin(a) * ry, Math.max(0.001, Math.cos(a) * rx)]); }
    lathe(m, rings, 10, (i, k) => (k === 0 || k === 6 ? 1 : 0.84 + 0.3 * jit(i, k, seed)), mat || 0, cx, cz);
  }
  /** A pitched roof house: walls to wall, the ridge along x at 1, eaves over the walls. */
  function gabled(m, wall, chimney) {
    box(m, -0.5, 0, -0.5, 0.5, wall, 0.5, 0, 0, true);
    poly(m, 0, [[0.5, wall, -0.5], [0.5, wall, 0.5], [0.5, 1, 0]]);
    poly(m, 0, [[-0.5, wall, 0.5], [-0.5, wall, -0.5], [-0.5, 1, 0]]);
    const e = 0.035, ey = wall - e * (1 - wall) / 0.5;
    poly(m, 1, [[-0.5 - e, ey, -0.5 - e], [0.5 + e, ey, -0.5 - e], [0.5 + e, 1, 0], [-0.5 - e, 1, 0]]);
    poly(m, 1, [[0.5 + e, ey, 0.5 + e], [-0.5 - e, ey, 0.5 + e], [-0.5 - e, 1, 0], [0.5 + e, 1, 0]]);
    if (chimney) box(m, 0.18, wall + 0.1, 0.12, 0.27, 1.04, 0.21, 3, 3, true);
  }
  function shapes() {
    const out = [];
    const b = mesh(); box(b, -0.5, 0, -0.5, 0.5, 1, 0.5); out[SHAPE.box] = b;
    // a spruce: a thin trunk and four drooping tiers
    const c = mesh();
    lathe(c, [[0, 0.05], [0.4, 0.035], [0.9, 0.015]], 6, null, 2);
    [[0.1, 0.5, 0.48], [0.3, 0.42, 0.66], [0.49, 0.32, 0.83], [0.66, 0.21, 1]].forEach(([y0, r, top], t) =>
      lathe(c, [[y0, 0.01], [y0 + 0.02, r], [y0 + (top - y0) * 0.45, r * 0.58], [top, 0.004]], 9, (i, k) => (k === 1 ? 0.85 + 0.3 * jit(i, t, 5) : 1), 0));
    out[SHAPE.cone] = c;
    // a leaf tree: trunk and a crown of lumps
    const t = mesh();
    lathe(t, [[0, 0.065], [0.42, 0.045], [0.62, 0.025]], 6, null, 2);
    blob(t, 0, 0.66, 0, 0.4, 0.31, 1); blob(t, 0.16, 0.55, 0.13, 0.3, 0.22, 2); blob(t, -0.17, 0.59, -0.11, 0.3, 0.24, 3); blob(t, 0.03, 0.83, -0.05, 0.26, 0.16, 4);
    out[SHAPE.crown] = t;
    const d = mesh(); blob(d, 0, 0.55, 0, 0.42, 0.45, 6); blob(d, 0.14, 0.38, 0.12, 0.34, 0.36, 7); blob(d, -0.15, 0.42, -0.1, 0.33, 0.4, 8); out[SHAPE.dome] = d;
    const r = mesh(); lathe(r, [0, 1, 2, 3, 4].map((k) => { const a = -0.2 + (k / 4) * (Math.PI / 2 + 0.2); return [Math.max(0, Math.sin(a)), Math.max(0.001, Math.cos(a) * 0.5)]; }), 7,
      (i, k) => 0.82 + 0.36 * jit(i, k, 0), 0, 0, 0, true); out[SHAPE.rock] = r;
    const q = mesh(); quad(q, vert(q, -0.5, 0, -0.5), vert(q, -0.5, 0, 0.5), vert(q, 0.5, 0, 0.5), vert(q, 0.5, 0, -0.5)); out[SHAPE.road] = q;
    const w = mesh(); quad(w, vert(w, -0.5, 0, -0.5), vert(w, -0.5, 0, 0.5), vert(w, 0.5, 0, 0.5), vert(w, 0.5, 0, -0.5)); out[SHAPE.water] = w;
    const g = mesh(); gabled(g, 0.6, true); out[SHAPE.gable] = g;
    const bn = mesh(); gabled(bn, 0.45, false); out[SHAPE.barn] = bn;
    const f = mesh(); box(f, -0.5, 0, -0.5, 0.5, 1, 0.5, 0, 1, true); box(f, 0.12, 0.999, -0.22, 0.32, 1.06, 0.02, 0, 1, true); out[SHAPE.flat] = f;
    // a hangar: a vault along x
    const v = mesh(), arc = [];
    for (let k = 0; k <= 10; k++) { const a = (k / 10) * Math.PI; arc.push([-Math.cos(a) * 0.5, Math.sin(a)]); }
    for (let k = 0; k < 10; k++) {
      const [z0, y0] = arc[k], [z1, y1] = arc[k + 1];
      poly(v, 1, [[-0.5, y0, z0], [0.5, y0, z0], [0.5, y1, z1], [-0.5, y1, z1]]);
    }
    poly(v, 0, arc.map(([z, y]) => [0.5, y, z])); poly(v, 0, arc.slice().reverse().map(([z, y]) => [-0.5, y, z]));
    out[SHAPE.vault] = v;
    const tw = mesh(); lathe(tw, [[0, 0.5], [0.82, 0.36]], 12, null, 0); lathe(tw, [[0.82, 0.001], [0.83, 0.46], [0.9, 0.42], [1, 0.001]], 12, null, 1); out[SHAPE.tower] = tw;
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
  // the sky, the haze and the colour grade every surface shares
  const LIGHT_GLSL = `
uniform vec3 uEye; uniform vec3 uSun; uniform vec3 uSunCol; uniform vec3 uAmbS; uniform vec3 uAmbG;
uniform vec3 uZen; uniform vec3 uHor; uniform vec3 uCloud; uniform vec3 uCloudCol; uniform float uDisc; uniform float uFog;
float hash2(vec2 p) { vec3 q = fract(vec3(p.xyx) * 0.1031); q += dot(q, q.yzx + 33.33); return fract((q.x + q.y) * q.z); }
float noise2(vec2 x) {
  vec2 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash2(i), hash2(i + vec2(1.0, 0.0)), f.x), mix(hash2(i + vec2(0.0, 1.0)), hash2(i + vec2(1.0, 1.0)), f.x), f.y);
}
float fbm2(vec2 p) { float s = 0.0, a = 0.5; for (int i = 0; i < 4; i++) { s += a * noise2(p); p = p * 2.03 + 17.1; a *= 0.5; } return s; }
float noise3(vec3 x) {
  vec3 i = floor(x), f = fract(x); f = f * f * (3.0 - 2.0 * f);
  vec2 o = i.xy + i.z * vec2(37.0, 17.0);
  float a = mix(mix(hash2(o), hash2(o + vec2(1.0, 0.0)), f.x), mix(hash2(o + vec2(0.0, 1.0)), hash2(o + vec2(1.0, 1.0)), f.x), f.y);
  o += vec2(37.0, 17.0);
  float b = mix(mix(hash2(o), hash2(o + vec2(1.0, 0.0)), f.x), mix(hash2(o + vec2(0.0, 1.0)), hash2(o + vec2(1.0, 1.0)), f.x), f.y);
  return mix(a, b, f.z);
}
vec3 skyAt(vec3 d, bool clouds) {
  float y = max(d.y, 0.0);
  vec3 c = mix(uHor, uZen, pow(y, 0.55));
  if (d.y < 0.0) c = mix(uHor, uHor * vec3(0.86, 0.88, 0.86), clamp(-d.y * 3.0, 0.0, 1.0));
  float s = max(dot(d, uSun), 0.0);
  c += uSunCol * (pow(s, 8.0) * 0.22 + pow(s, 2.0) * 0.05);
  if (clouds && d.y > 0.005) {
    vec2 p = d.xz / (d.y + 0.07) * 0.9 + uEye.xz * 0.00004;
    float k = smoothstep(uCloud.x, uCloud.y, fbm2(p * 1.7) * 0.75 + fbm2(p * 5.3) * 0.25);
    vec3 cc = mix(uCloudCol * 0.72, uCloudCol, smoothstep(0.0, 0.6, fbm2(p * 3.1 + 4.0)));
    cc += uSunCol * pow(s, 5.0) * 0.25;
    c = mix(c, cc, k * uCloud.z * smoothstep(0.0, 0.2, d.y));
  }
  c += uSunCol * pow(s, 900.0) * 6.0 * uDisc;
  return c;
}
vec3 fogAt(vec3 c, vec3 w) {
  vec3 v = w - uEye; float d = length(v);
  float f = 1.0 - exp(-d * uFog);
  f *= mix(1.0, 0.55, smoothstep(0.0, 600.0, w.y - min(uEye.y, 150.0)));
  vec3 fc = uHor + uSunCol * pow(max(dot(v / max(d, 0.001), uSun), 0.0), 6.0) * 0.28;
  return mix(c, fc, clamp(f, 0.0, 1.0));
}
vec3 grade(vec3 c) {
  c = max(c, vec3(0.0));
  float l = dot(c, vec3(0.299, 0.587, 0.114));
  c = mix(vec3(l), c, 0.84);
  c = c / (1.0 + 0.12 * c);
  c = mix(c, c * c * (3.0 - 2.0 * c), 0.35);
  return c * vec3(0.985, 1.0, 1.015);
}
vec3 light(vec3 n, float sh, float wrap) {
  float d = (dot(n, uSun) + wrap) / (1.0 + wrap);
  return mix(uAmbG, uAmbS, n.y * 0.5 + 0.5) + uSunCol * max(d, 0.0) * sh;
}`;
  const SHADOW_GLSL = `
uniform highp sampler2DShadow uShadow; uniform mat4 uShVP; uniform float uShOn; uniform float uShTexel; uniform float uShBias;
float shadowAt(vec3 w, vec3 n) {
  if (uShOn <= 0.0) return 1.0;
  vec4 p = uShVP * vec4(w + n * uShBias, 1.0);
  vec3 q = p.xyz / p.w * 0.5 + 0.5;
  vec2 e = min(q.xy, 1.0 - q.xy);
  if (min(e.x, e.y) <= 0.0 || q.z >= 1.0) return 1.0;
  float s = 0.0;
  for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) s += texture(uShadow, vec3(q.xy + vec2(float(i), float(j)) * uShTexel, q.z - 0.00012));
  return mix(1.0, s / 9.0, uShOn * smoothstep(0.0, 0.06, min(e.x, e.y)));
}`;

  const SKY_VS = `#version 300 es
precision highp float;
layout(location=0) in vec2 aP;
out vec2 vN;
void main() { vN = aP; gl_Position = vec4(aP, 1.0, 1.0); }`;
  const SKY_FS = `#version 300 es
precision highp float;
in vec2 vN;
uniform vec3 uF; uniform vec3 uR; uniform vec3 uU; uniform vec2 uTan;
${LIGHT_GLSL}
out vec4 o;
void main() { vec3 d = normalize(uF + vN.x * uTan.x * uR + vN.y * uTan.y * uU); o = vec4(grade(skyAt(d, true)), 1.0); }`;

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
uniform sampler2D uGround;
uniform vec4 uBrush; uniform vec3 uBrushCol; uniform float uGridStep; uniform float uSize;
${LIGHT_GLSL}
${SHADOW_GLSL}
out vec4 o;
void main() {
  vec3 n = normalize(vN);
  vec3 c = texture(uGround, vUV).rgb;
  float dist = distance(vW, uEye);
  // big patches, rock on steep slopes, sand on the shore and a darker sea bed
  c *= 0.9 + 0.2 * noise2(vW.xz * 0.021);
  float rock = smoothstep(0.24, 0.46, 1.0 - n.y);
  c = mix(c, vec3(0.44, 0.42, 0.38) * (0.8 + 0.4 * noise2(vW.xz * 0.27)), rock * 0.8);
  c = mix(c, vec3(0.6, 0.56, 0.45) * (0.9 + 0.2 * noise2(vW.xz * 0.6)), (1.0 - smoothstep(0.2, 1.8, vW.y)) * (1.0 - rock) * 0.65);
  if (vW.y < 0.0) c *= mix(vec3(1.0), vec3(0.52, 0.64, 0.66), clamp(-vW.y / 5.0, 0.0, 1.0));
  // close up: grass, dry tufts and earth
  float near = 1.0 - smoothstep(40.0, 420.0, dist);
  if (near > 0.0) {
    float g = noise2(vW.xz * 0.8) * 0.55 + noise2(vW.xz * 2.9) * 0.3 + noise2(vW.xz * 9.0) * 0.15;
    c *= mix(1.0, 0.74 + 0.5 * g, near);
    c = mix(c, c * vec3(1.14, 1.08, 0.8), near * smoothstep(0.55, 0.85, noise2(vW.xz * 0.16)) * 0.55);
    float fine = 1.0 - smoothstep(0.04, 0.12, fwidth(vW.x * 7.0));
    c *= mix(1.0, 0.76 + 0.5 * noise2(vW.xz * vec2(7.0, 11.0)) * (0.6 + 0.4 * noise2(vW.xz * 23.0)), fine * near);
  }
  float sh = shadowAt(vW, n);
  c *= light(n, sh, 0.0);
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
  o = vec4(grade(fogAt(c, vW)), 1.0);
}`;

  const OBJECT_VS = `#version 300 es
precision highp float; precision highp int;
layout(location=0) in vec4 aP; layout(location=5) in vec3 aN;
layout(location=1) in vec4 iA; layout(location=2) in vec4 iU; layout(location=3) in vec4 iD; layout(location=4) in vec3 iI;
uniform mat4 uVP; uniform vec3 uEye; uniform float uDist; uniform int uHide; uniform int uDrape; uniform int uShowChanged; uniform int uShape;
uniform highp sampler2D uModels;
${HEIGHT_GLSL}
out vec3 vW; out vec3 vC; out vec3 vL; out vec3 vN; out float vY;
flat out int vS; flat out int vSt; flat out int vMat; flat out vec4 vD; flat out float vTop; flat out float vSeed;
const vec3 WALLS[7] = vec3[7](vec3(0.8, 0.74, 0.62), vec3(0.7, 0.71, 0.69), vec3(0.75, 0.64, 0.52), vec3(0.66, 0.71, 0.64), vec3(0.79, 0.67, 0.6), vec3(0.63, 0.67, 0.72), vec3(0.55, 0.44, 0.33));
const vec3 TILES[6] = vec3[6](vec3(0.48, 0.23, 0.17), vec3(0.55, 0.3, 0.22), vec3(0.3, 0.3, 0.3), vec3(0.38, 0.28, 0.22), vec3(0.45, 0.32, 0.24), vec3(0.33, 0.4, 0.36));
float seedOf(float s, float k) { uint h = uint(s) * 747796405u + uint(k) * 2891336453u; h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; h ^= h >> 16; return float(h & 0xffffu) / 65535.0; }
void main() {
  int m = int(iI.x + 0.5), st = int(iI.y + 0.5);
  vec4 d = texelFetch(uModels, ivec2(m, 0), 0);
  vec4 col = texelFetch(uModels, ivec2(m, 1), 0);
  vec4 roof = texelFetch(uModels, ivec2(m, 2), 0);
  int cat = int(col.a + 0.5), sty = int(roof.a + 0.5), mat = int(aP.w + 0.5);
  vec3 pos = vec3(iA.w, iU.w, iD.w);
  if (st == 1 || ((uHide >> cat) & 1) == 1 || (st != 2 && st != 4 && distance(pos.xz, uEye.xz) > uDist)) { gl_Position = vec4(2.0, 2.0, 2.0, 1.0); return; }
  vec3 p = aP.xyz, nn = aN;
  // a roof's ridge runs along the longer side
  if ((uShape == 7 || uShape == 8 || uShape == 10) && d.z > d.x) { p = vec3(-p.z, p.y, p.x); nn = vec3(-nn.z, nn.y, nn.x); }
  float hy = max(d.y, 0.06);
  vec3 l = vec3(p.x * d.x, p.y * hy - d.w, p.z * d.z);
  vec3 w = iA.xyz * l.x + iU.xyz * l.y + iD.xyz * l.z + pos;
  if (uDrape == 1) w.y = hAt(w.xz) + 0.14;
  vN = vec3(0.0);
  if (dot(nn, nn) > 0.0) { vec3 q = nn / vec3(max(d.x, 0.05), hy, max(d.z, 0.05)); vN = normalize(iA.xyz * q.x + iU.xyz * q.y + iD.xyz * q.z); }
  float h1 = seedOf(iI.z, 1.0), h2 = seedOf(iI.z, 2.0), h3 = seedOf(iI.z, 3.0);
  vec3 c = col.rgb;
  if (mat == 1) c = sty == 1 ? mix(roof.rgb, TILES[int(h1 * 5.99)], 0.7) : roof.rgb * (0.88 + 0.24 * h2);
  else if (mat == 2) c = vec3(0.3, 0.24, 0.18) * (0.85 + 0.3 * h2);
  else if (mat == 3) c = vec3(0.46, 0.29, 0.23);
  else if (sty == 1) c = mix(c, WALLS[int(h2 * 6.99)], 0.75) * (0.92 + 0.16 * h3);
  else if (sty == 5) c = mix(c * (0.78 + 0.4 * h1), c * vec3(1.16, 1.06, 0.72), h2 * 0.4);
  else c *= 0.9 + 0.2 * h1;
  vC = c; vW = w; vL = vec3(l.x, l.y + d.w, l.z); vY = p.y; vD = d; vSt = sty; vMat = mat; vSeed = h3;
  vTop = (uShape == 7 ? 0.6 : uShape == 8 ? 0.45 : uShape == 10 ? 0.0 : 1.0) * hy;
  vS = st == 5 && uShowChanged == 0 ? 0 : st;
  gl_Position = uVP * vec4(w, 1.0);
}`;
  const OBJECT_FS = `#version 300 es
precision highp float; precision highp int;
in vec3 vW; in vec3 vC; in vec3 vL; in vec3 vN; in float vY;
flat in int vS; flat in int vSt; flat in int vMat; flat in vec4 vD; flat in float vTop; flat in float vSeed;
uniform float uWater;
${LIGHT_GLSL}
${SHADOW_GLSL}
out vec4 o;
float band(float x, float a, float b, float w) { return smoothstep(a - w, a + w, x) - smoothstep(b - w, b + w, x); }
void main() {
  vec3 n = normalize(cross(dFdx(vW), dFdy(vW)));
  if (dot(n, uEye - vW) < 0.0) n = -n;
  bool smooth_ = dot(vN, vN) > 0.0;
  if (smooth_) n = normalize(vN);
  vec3 c = vC;
  float wrap = 0.0, dist = distance(vW, uEye);
  vec3 ln = normalize(cross(dFdx(vL), dFdy(vL)));
  float y = vL.y;
  if (vSt >= 1 && vSt <= 4) {
    if (vMat == 0 && abs(ln.y) < 0.35) {
      bool xf = abs(ln.x) > abs(ln.z);
      float along = xf ? vL.z : vL.x, half_ = (xf ? vD.z : vD.x) * 0.5;
      float aa = max(fwidth(along), fwidth(y)), fade = 1.0 - smoothstep(0.12, 0.5, aa);
      if (vSt == 4) c *= 0.9 + 0.12 * band(fract(along * 2.2), 0.0, 0.5, aa * 2.2);
      else {
        float fh = 3.0, wa = 0.9, wb = 2.1, per = 2.6, ww = 1.0;
        if (vSt == 2) { wa = 0.8; wb = 2.2; per = 3.0; ww = 1.5; }
        float fy = mod(y, fh), fi = floor(y / fh);
        if (vSt == 3) { fy = y - max(vTop - 1.7, 0.0); fi = 0.0; wa = 0.0; wb = 0.9; per = 4.0; ww = 2.6; }
        float u = mod(along + per * 0.5, per) - per * 0.5;
        float inside = step(abs(along), half_ - 0.7) * step(fi * fh + wb, vTop - 0.15) * step(0.0, fy);
        float win = band(u, -ww * 0.5, ww * 0.5, aa) * band(fy, wa, wb, aa) * inside;
        float frame = band(u, -ww * 0.5 - 0.09, ww * 0.5 + 0.09, aa) * band(fy, wa - 0.09, wb + 0.09, aa) * inside;
        vec3 glass = vSt == 3 ? vec3(0.2, 0.22, 0.22) : mix(vec3(0.1, 0.11, 0.12), uHor * 0.62, 0.22 + 0.25 * vSeed + 0.2 * smoothstep(wa, wb, fy));
        float sill = band(u, -ww * 0.5 - 0.14, ww * 0.5 + 0.14, aa) * band(fy, wa - 0.16, wa - 0.04, aa) * inside;
        c = mix(c, c * 1.1 + 0.05, (frame - win) * fade);
        c = mix(c, c * 0.62, sill * fade);
        c = mix(c, glass, win * fade);
      }
      c *= mix(0.72, 1.0, smoothstep(0.35, 0.5, y));        // the plinth
      c *= 0.6 + 0.4 * smoothstep(0.0, 1.8, y);              // dark where it meets the ground
    }
    if (vMat == 1) c *= 0.87 + 0.13 * smoothstep(0.3, 0.7, fract(y / 0.24)) * (1.0 - smoothstep(0.05, 0.3, fwidth(y / 0.24)));
    c *= 0.88 + 0.24 * noise3(vW * 0.55);
  } else if (vSt == 5) {
    if (vMat == 0) { c *= 0.72 + 0.5 * noise3(vW * 1.9); c *= 0.5 + 0.5 * vY; wrap = 0.5; }
    else c *= 0.8 + 0.4 * noise3(vW * vec3(4.0, 0.6, 4.0));
  } else if (vSt == 6) {
    c *= 0.78 + 0.4 * noise3(vW * 0.9);
    c = mix(c, vec3(0.32, 0.38, 0.24), smoothstep(0.6, 0.9, n.y) * 0.45 * noise3(vW * 0.4 + 3.0));
  } else if (vSt == 7) {
    float across = vD.x < vD.z ? vL.x : vL.z, half_ = min(vD.x, vD.z) * 0.5;
    c *= 0.86 + 0.22 * noise2(vW.xz * 1.3) * (0.7 + 0.3 * noise2(vW.xz * 0.11));
    c = mix(c, vec3(0.42, 0.38, 0.31), smoothstep(half_ - 0.7, half_, abs(across)) * 0.7);
  } else if (vSt == 8) {
    c *= 0.82 + 0.3 * noise3(vW * vec3(1.2, 2.5, 1.2));
    c *= 0.65 + 0.35 * smoothstep(0.0, 0.8, y);
  } else c *= 0.88 + 0.24 * noise3(vW * 0.7);
  float sh = shadowAt(vW, n);
  if (uWater > 0.5) {
    vec3 v = normalize(uEye - vW);
    float fr = 0.04 + 0.96 * pow(1.0 - max(v.y, 0.0), 5.0);
    c = mix(vec3(0.09, 0.15, 0.15) * (uAmbS + uSunCol * 0.5), skyAt(reflect(-v, vec3(0.0, 1.0, 0.0)), false), fr);
  } else c *= light(n, sh, wrap);
  if (vS == 2) c = mix(c, vec3(1.0, 0.52, 0.2), 0.55) + vec3(0.08, 0.04, 0.0);
  else if (vS == 3) c = mix(c, vec3(1.0, 0.92, 0.6), 0.35);
  else if (vS == 4) c = mix(c, vec3(0.45, 0.85, 1.0), 0.55);
  else if (vS == 5) c = mix(c, vec3(0.5, 0.75, 1.0), 0.35);
  o = vec4(grade(fogAt(c, vW)), uWater > 0.5 ? 0.85 : 1.0);
}`;
  const SHADOW_FS = `#version 300 es
precision mediump float;
void main() {}`;

  const SEA_VS = `#version 300 es
precision highp float;
layout(location=0) in vec2 aP;
uniform mat4 uVP; uniform float uSize;
out vec3 vW;
void main() { vec3 w = vec3(-6000.0 + aP.x * (uSize + 12000.0), 0.0, -6000.0 + aP.y * (uSize + 12000.0)); vW = w; gl_Position = uVP * vec4(w, 1.0); }`;
  const SEA_FS = `#version 300 es
precision highp float;
in vec3 vW;
${HEIGHT_GLSL}
${LIGHT_GLSL}
${SHADOW_GLSL}
out vec4 o;
void main() {
  vec3 v = normalize(uEye - vW);
  vec2 q = vW.xz;
  vec2 g = vec2(noise2(q * 0.06) - 0.5, noise2(q * 0.06 + 31.0) - 0.5) * 0.16 + vec2(noise2(q * 0.27) - 0.5, noise2(q * 0.27 + 7.0) - 0.5) * 0.08;
  g *= 1.0 - smoothstep(120.0, 1400.0, distance(vW, uEye));
  vec3 n = normalize(vec3(g.x, 1.0, g.y));
  float depth = max(0.0, -hAt(q));
  if (q.x < 0.0 || q.y < 0.0 || q.x > float(uGrid - 1) * uCell || q.y > float(uGrid - 1) * uCell) depth = 30.0;
  float fr = 0.03 + 0.97 * pow(1.0 - max(dot(n, v), 0.0), 5.0);
  vec3 body = mix(vec3(0.17, 0.3, 0.28), vec3(0.05, 0.12, 0.15), smoothstep(0.0, 9.0, depth)) * (uAmbS * 0.9 + uSunCol * 0.45);
  float sh = shadowAt(vW, vec3(0.0, 1.0, 0.0));
  vec3 c = mix(body, skyAt(reflect(-v, n), true), fr * 0.85);
  c += uSunCol * pow(max(dot(reflect(-uSun, n), v), 0.0), 180.0) * 1.6 * sh * uDisc;
  float foam = (1.0 - smoothstep(0.0, 0.6, depth)) * (0.5 + 0.5 * noise2(q * 0.9));
  c = mix(c, vec3(0.85, 0.87, 0.85) * (uAmbS + uSunCol * 0.6), foam * 0.35);
  float a = max(mix(0.45, 0.95, smoothstep(0.0, 3.5, depth)), fr);
  o = vec4(grade(fogAt(c, vW)), a);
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
    ortho(l, r, b, t, n, f) {
      return new Float32Array([2 / (r - l), 0, 0, 0, 0, 2 / (t - b), 0, 0, 0, 0, -2 / (f - n), 0, -(r + l) / (r - l), -(t + b) / (t - b), -(f + n) / (f - n), 1]);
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
  const STRIDE = 15;         // floats per object instance: aside+x, up+y, dir+z, model, state, seed (its own colours)
  const SHADOW_N = 2048;     // the sun's shadow map

  function create(canvas) {
    const gl = canvas.getContext('webgl2', { antialias: true, alpha: false, preserveDrawingBuffer: false, powerPreference: 'high-performance' });
    if (!gl) return null;
    const progT = compile(gl, TERRAIN_VS, TERRAIN_FS), progO = compile(gl, OBJECT_VS, OBJECT_FS), progS = compile(gl, SEA_VS, SEA_FS);
    const progK = compile(gl, SKY_VS, SKY_FS), progD = compile(gl, OBJECT_VS, SHADOW_FS);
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
      gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 4, gl.FLOAT, false, 0, 0);
      const nb = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, nb); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(m.n), gl.STATIC_DRAW);
      gl.enableVertexAttribArray(5); gl.vertexAttribPointer(5, 3, gl.FLOAT, false, 0, 0);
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
    // ---- sky: one triangle over the whole screen
    const kVao = gl.createVertexArray(); gl.bindVertexArray(kVao);
    const kBuf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, kBuf); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 2, gl.FLOAT, false, 0, 0);
    gl.bindVertexArray(null);

    // ---- the sun's shadows: a depth map round where the camera looks (lost quietly if the graphics card can't)
    const shN = Math.min(SHADOW_N, maxTex);
    let shTex = null, shFbo = null;
    try {
      shTex = gl.createTexture(); gl.activeTexture(gl.TEXTURE3); gl.bindTexture(gl.TEXTURE_2D, shTex);
      gl.texStorage2D(gl.TEXTURE_2D, 1, gl.DEPTH_COMPONENT24, shN, shN);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_COMPARE_MODE, gl.COMPARE_REF_TO_TEXTURE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_COMPARE_FUNC, gl.LEQUAL);
      shFbo = gl.createFramebuffer(); gl.bindFramebuffer(gl.FRAMEBUFFER, shFbo);
      gl.framebufferTexture2D(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.TEXTURE_2D, shTex, 0);
      gl.drawBuffers([gl.NONE]); gl.readBuffer(gl.NONE);
      if (gl.checkFramebufferStatus(gl.FRAMEBUFFER) !== gl.FRAMEBUFFER_COMPLETE) { gl.deleteFramebuffer(shFbo); shFbo = null; }
      gl.bindFramebuffer(gl.FRAMEBUFFER, null);
    } catch (e) { shFbo = null; }
    R.canShadow = !!shFbo;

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

    /** The model table, three texels per model: sizes (x, height, z, centre height), colour and layer, roof colour and style. */
    R.setModels = (models) => {
      if (R.mTex) gl.deleteTexture(R.mTex);
      R.mTex = texture(2);
      const n = Math.max(1, models.length), d = new Float32Array(n * 12);
      models.forEach((m, i) => {
        d.set([m.x, m.h, m.z, m.c], i * 4);
        const c = rgb(COLORS[m.k] || COLORS.other), r = rgb(ROOFS[m.k] || '#45443f');
        d.set([c[0], c[1], c[2], catOf(m.k)], (n + i) * 4);
        d.set([r[0], r[1], r[2], STYLES[m.k] || 0], (2 * n + i) * 4);
      });
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.NEAREST); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.NEAREST);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA32F, n, 3, 0, gl.RGBA, gl.FLOAT, d);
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
      gl.vertexAttribPointer(4, 3, gl.FLOAT, false, st, b + 48);
      gl.drawElementsInstanced(gl.TRIANGLES, m.n, gl.UNSIGNED_SHORT, 0, count);
      R.stats.instances += count; R.stats.calls++;
    }

    function lightUniforms(U, v, L) {
      gl.uniform3fv(U.uEye, v.eye); gl.uniform3fv(U.uSun, L.sunN); gl.uniform3fv(U.uSunCol, L.sunCol);
      gl.uniform3fv(U.uAmbS, L.ambS); gl.uniform3fv(U.uAmbG, L.ambG); gl.uniform3fv(U.uZen, L.zen); gl.uniform3fv(U.uHor, L.hor);
      gl.uniform3fv(U.uCloud, L.cloud); gl.uniform3fv(U.uCloudCol, L.cloudCol); gl.uniform1f(U.uDisc, L.disc); gl.uniform1f(U.uFog, v.fog * L.fog);
    }
    function shadowUniforms(U, sh) {
      gl.uniform1i(U.uShadow, 3);
      gl.uniformMatrix4fv(U.uShVP, false, sh ? sh.vp : new Float32Array(16));
      gl.uniform1f(U.uShOn, sh ? sh.on : 0); gl.uniform1f(U.uShTexel, 1 / shN); gl.uniform1f(U.uShBias, sh ? sh.texel * 1.5 : 0);
    }
    /** Where the sun's shadows are drawn this frame: a square round the ground the camera looks at, or null. */
    function shadowView(v, L) {
      if (!v.shadows || !shFbo || L.shadow <= 0) return null;
      const e = v.eye, f = v.look ? v.look.f : [0, -1, 0];
      const ground = R.H ? R.H[Math.min(R.grid - 1, Math.max(0, Math.round(e[2] / R.cell))) * R.grid + Math.min(R.grid - 1, Math.max(0, Math.round(e[0] / R.cell)))] : 0;
      const alt = Math.max(1, e[1] - Math.max(0, ground));
      if (alt > 2500) return null;
      const rad = Math.min(1100, 160 + alt * 1.6);
      const fl = Math.hypot(f[0], f[2]) || 1, ahead = Math.min(rad * 0.6, alt / Math.max(0.15, -f[1]) || rad * 0.6);
      let cx = e[0] + (f[0] / fl) * ahead, cz = e[2] + (f[2] / fl) * ahead, cy = Math.max(0, ground);
      const sd = L.sunN, fw = [-sd[0], -sd[1], -sd[2]];
      const rt = norm3([fw[2], 0, -fw[0]]), up = [rt[1] * fw[2] - rt[2] * fw[1], rt[2] * fw[0] - rt[0] * fw[2], rt[0] * fw[1] - rt[1] * fw[0]];
      // whole texels only, so the shadows don't crawl as the camera moves
      const texel = (2 * rad) / shN, lx = rt[0] * cx + rt[2] * cz, ly = up[0] * cx + up[1] * cy + up[2] * cz;
      const dx = Math.round(lx / texel) * texel - lx, dy = Math.round(ly / texel) * texel - ly;
      cx += rt[0] * dx + up[0] * dy; cy += up[1] * dy; cz += rt[2] * dx + up[2] * dy;
      const back = 1600, eye = [cx + sd[0] * back, cy + sd[1] * back, cz + sd[2] * back];
      const vp = M4.mul(M4.ortho(-rad, rad, -rad, rad, 1, back * 2.2), M4.view(eye, fw, rt, up));
      return { vp, texel, on: L.shadow, x: cx, z: cz, rad };
    }

    /**
     * One frame. v: { vp, eye, look:{f,r,u,tan,aspect}, light, shadows, fog, dist, hide, brush:[x,z,r,on], brushCol, gridStep,
     * showChanged, cells:{c0,c1,r0,r1}, cellSize }.
     */
    R.draw = (v) => {
      R.stats = { instances: 0, calls: 0, tiles: 0, shadow: 0 };
      const L = Object.assign({}, LIGHTS[v.light] || LIGHTS.day);
      L.sunN = norm3(L.sun);
      const w = canvas.width, h = canvas.height;
      if (!R.hTex) { gl.viewport(0, 0, w, h); gl.clearColor(L.hor[0], L.hor[1], L.hor[2], 1); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT); return; }
      flushStatic();
      gl.activeTexture(gl.TEXTURE3); gl.bindTexture(gl.TEXTURE_2D, null);
      gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, R.hTex);
      gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, R.gTex);
      gl.activeTexture(gl.TEXTURE2); gl.bindTexture(gl.TEXTURE_2D, R.mTex);
      const st = R.static, c = v.cells, O = progO.u;

      /** Draws every object of the cells in range (and the loose ones) with the program in use. */
      function objects(U, range, skip) {
        for (let s = 0; s < SHAPES; s++) {
          if (s === SHAPE.water || (skip && skip.includes(s))) continue;
          gl.uniform1i(U.uDrape, s === SHAPE.road ? 1 : 0); gl.uniform1i(U.uShape, s);
          if (U.uWater) gl.uniform1f(U.uWater, 0);
          if (st.starts && range) {
            const a = st.starts[s];
            for (let r = range.r0; r <= range.r1; r++) {
              const from = a[r * st.gN + range.c0], to = a[r * st.gN + range.c1 + 1];
              drawInstances(staticBuf, s, from, to - from);
            }
          }
          drawInstances(looseBuf, s, R.loose.offsets[s], R.loose.counts[s]);
        }
      }
      function objectUniforms(U, vp) {
        gl.uniformMatrix4fv(U.uVP, false, vp);
        gl.uniform1i(U.uH, 0); gl.uniform1i(U.uModels, 2);
        gl.uniform1f(U.uCell, R.cell); gl.uniform1i(U.uGrid, R.grid);
        gl.uniform3fv(U.uEye, v.eye);
        gl.uniform1f(U.uDist, v.dist); gl.uniform1i(U.uHide, v.hide); gl.uniform1i(U.uShowChanged, v.showChanged ? 1 : 0);
      }

      // ---- the sun's shadow map (objects only)
      const sh = shadowView(v, L);
      if (sh) {
        gl.bindFramebuffer(gl.FRAMEBUFFER, shFbo);
        gl.viewport(0, 0, shN, shN);
        gl.clear(gl.DEPTH_BUFFER_BIT);
        gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL); gl.disable(gl.CULL_FACE); gl.disable(gl.BLEND);
        gl.enable(gl.POLYGON_OFFSET_FILL); gl.polygonOffset(2.5, 4);
        gl.useProgram(progD.p);
        objectUniforms(progD.u, sh.vp);
        const cs = v.cellSize || (st.gN ? R.size / st.gN : 128), gN = st.gN || 1;
        const cl = (x) => Math.min(gN - 1, Math.max(0, Math.floor(x / cs)));
        const range = c && {
          c0: Math.max(c.c0, cl(sh.x - sh.rad)), c1: Math.min(c.c1, cl(sh.x + sh.rad)),
          r0: Math.max(c.r0, cl(sh.z - sh.rad)), r1: Math.min(c.r1, cl(sh.z + sh.rad)),
        };
        const before = R.stats.instances;
        if (range && range.c0 <= range.c1 && range.r0 <= range.r1) objects(progD.u, range, [SHAPE.road]);
        else objects(progD.u, null, [SHAPE.road]);
        R.stats.shadow = R.stats.instances - before;
        gl.disable(gl.POLYGON_OFFSET_FILL);
        gl.bindFramebuffer(gl.FRAMEBUFFER, null);
      }
      gl.activeTexture(gl.TEXTURE3); gl.bindTexture(gl.TEXTURE_2D, shTex);

      gl.viewport(0, 0, w, h);
      gl.clearColor(L.hor[0], L.hor[1], L.hor[2], 1);
      gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
      gl.disable(gl.BLEND);

      // ---- sky
      if (v.look) {
        gl.disable(gl.DEPTH_TEST); gl.depthMask(false); gl.disable(gl.CULL_FACE);
        gl.useProgram(progK.p);
        const K = progK.u;
        lightUniforms(K, v, L);
        gl.uniform3fv(K.uF, v.look.f); gl.uniform3fv(K.uR, v.look.r); gl.uniform3fv(K.uU, v.look.u);
        gl.uniform2f(K.uTan, v.look.tan * v.look.aspect, v.look.tan);
        gl.bindVertexArray(kVao);
        gl.drawArrays(gl.TRIANGLES, 0, 3);
        gl.depthMask(true);
      }
      gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL);

      // ---- ground
      gl.disable(gl.CULL_FACE); // skirts face both ways
      gl.useProgram(progT.p);
      const U = progT.u;
      gl.uniformMatrix4fv(U.uVP, false, v.vp);
      gl.uniform1i(U.uH, 0); gl.uniform1i(U.uGround, 1);
      gl.uniform1f(U.uCell, R.cell); gl.uniform1i(U.uGrid, R.grid); gl.uniform1f(U.uSize, R.size);
      lightUniforms(U, v, L); shadowUniforms(U, sh);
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
      objectUniforms(O, v.vp);
      lightUniforms(O, v, L); shadowUniforms(O, sh);
      objects(O, c, null);

      // ---- the sea (DayZ's water is everywhere at 0 m), then ponds, both see-through
      gl.disable(gl.CULL_FACE);
      gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
      gl.depthMask(false);
      gl.useProgram(progS.p);
      gl.uniformMatrix4fv(progS.u.uVP, false, v.vp); gl.uniform1f(progS.u.uSize, R.size);
      gl.uniform1i(progS.u.uH, 0); gl.uniform1f(progS.u.uCell, R.cell); gl.uniform1i(progS.u.uGrid, R.grid);
      lightUniforms(progS.u, v, L); shadowUniforms(progS.u, sh);
      gl.bindVertexArray(sVao);
      gl.drawArrays(gl.TRIANGLES, 0, 6);
      gl.useProgram(progO.p);
      gl.uniform1i(O.uDrape, 0); gl.uniform1i(O.uShape, SHAPE.water); gl.uniform1f(O.uWater, 1);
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
    R.stats = { instances: 0, calls: 0, tiles: 0, shadow: 0 };
    return R;
  }

  const shapeOf = (kind) => (KIND_SHAPE[kind] != null ? KIND_SHAPE[kind] : SHAPE.box);
  window.DZ3DGL = { create, M4, SHAPE, SHAPES, STRIDE, CATS, catOf, shapeOf, COLORS, BUILDING_KINDS, LIGHTS };
})();
