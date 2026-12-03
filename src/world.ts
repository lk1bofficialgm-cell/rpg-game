// The 3D world: terrain, water, trees, rocks, grass, the village and the arena.
import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';

/** The grim, rusty look is the game's look now. ?look=old brings back the earlier bright world. */
export const GRIM = new URLSearchParams(location.search).get('look') !== 'old';
/** Pick the colour for the look that is on: grim first, the earlier bright one second. */
const pick = <T>(grim: T, old: T): T => (GRIM ? grim : old);

export const SIZE = 240;
export const WATER_Y = -0.5;
export const VILLAGE = { x: 0, z: 78 };
export const ARENA = { x: 0, z: -86, r: 20 };
export const BRIDGE = { x0: -2.4, x1: 2.4, z0: 10.5, z1: 29.5, y: 0.45 };

export const smooth = (a: number, b: number, x: number) => {
  const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
  return t * t * (3 - 2 * t);
};
export const lerp = (a: number, b: number, t: number) => a + (b - a) * t;

// ---------- Noise ----------
function hash(x: number, y: number) {
  let h = (Math.imul(x | 0, 374761393) + Math.imul(y | 0, 668265263)) | 0;
  h = Math.imul(h ^ (h >>> 13), 1274126177);
  h ^= h >>> 16;
  return (h >>> 0) / 4294967295;
}
function vnoise(x: number, y: number) {
  const xi = Math.floor(x), yi = Math.floor(y);
  const xf = x - xi, yf = y - yi;
  const u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf);
  const a = hash(xi, yi), b = hash(xi + 1, yi), c = hash(xi, yi + 1), d = hash(xi + 1, yi + 1);
  return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
}
export function fbm(x: number, y: number) {
  return vnoise(x, y) * 0.55 + vnoise(x * 2.1, y * 2.1) * 0.3 + vnoise(x * 4.3, y * 4.3) * 0.15;
}
export function seeded(seed: number) {
  return () => {
    seed |= 0;
    seed = (seed + 0x6d2b79f5) | 0;
    let t = Math.imul(seed ^ (seed >>> 15), 1 | seed);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

// ---------- Layout ----------
export function pathX(z: number) {
  return Math.sin(z * 0.045) * 4 * smooth(8, 24, Math.abs(z - 20));
}
export function pathDist(x: number, z: number) {
  let d = Infinity;
  if (z > -74 && z < 68) d = Math.abs(x - pathX(z));
  const vr = Math.hypot(x - VILLAGE.x, z - VILLAGE.z);
  return Math.min(d, Math.abs(vr - 12));
}
export function riverZ(x: number) {
  return 20 + Math.sin(x * 0.05) * 3 * smooth(4, 14, Math.abs(x));
}

export function height(x: number, z: number): number {
  let h = (fbm(x * 0.035 + 10, z * 0.035 + 3) - 0.36) * 4.6;

  // Mountains in the north, with a pass and the arena carved out
  const north = smooth(-40, -66, z);
  const corridor = (1 - smooth(5, 11, Math.abs(x - pathX(z)))) * (1 - smooth(-66, -72, z));
  const arenaD = Math.hypot(x - ARENA.x, z - ARENA.z);
  const arenaOpen = 1 - smooth(ARENA.r - 2, ARENA.r + 4, arenaD);
  const open = Math.max(corridor, arenaOpen);
  h += north * (1 - open) * (10 + fbm(x * 0.06, z * 0.06) * 24);

  // Walls around the edge of the world
  const e = Math.max(Math.abs(x), Math.abs(z));
  h += smooth(96, 116, e) * (14 + fbm(x * 0.08, z * 0.08) * 12);

  // Flat village and arena floor
  h = lerp(0.2, h, smooth(18, 30, Math.hypot(x - VILLAGE.x, z - VILLAGE.z)));
  h = lerp(0.4, h, smooth(ARENA.r - 3, ARENA.r + 1, arenaD));

  // Smooth the path
  const pd = pathDist(x, z);
  h = lerp(Math.min(h, 0.2 + h * 0.25), h, smooth(1.5, 4.5, pd));

  // River
  const rd = Math.abs(z - riverZ(x));
  h = lerp(-2.4, h, smooth(3.5, 8.5, rd));
  return h;
}

export function onBridge(x: number, z: number) {
  return x > BRIDGE.x0 && x < BRIDGE.x1 && z > BRIDGE.z0 && z < BRIDGE.z1;
}
export function groundY(x: number, z: number) {
  if (onBridge(x, z)) return BRIDGE.y;
  return height(x, z);
}
export function walkable(x: number, z: number) {
  if (Math.abs(x) > 108 || Math.abs(z) > 108) return false;
  if (onBridge(x, z)) return true;
  const h = height(x, z);
  return h > WATER_Y + 0.05 && h < 2.9;
}

// ---------- Colliders ----------
interface Circle { x: number; z: number; r: number }
interface Box { x0: number; x1: number; z0: number; z1: number }
const circles: Circle[] = [];
const boxes: Box[] = [];
const grid = new Map<string, Circle[]>();
const CELL = 4;
function addCircle(x: number, z: number, r: number) {
  const c = { x, z, r };
  circles.push(c);
  const k = `${Math.floor(x / CELL)},${Math.floor(z / CELL)}`;
  if (!grid.has(k)) grid.set(k, []);
  grid.get(k)!.push(c);
}
function addBox(cx: number, cz: number, w: number, d: number) {
  boxes.push({ x0: cx - w / 2, x1: cx + w / 2, z0: cz - d / 2, z1: cz + d / 2 });
}

/** Push a circle at p (radius r) out of trees, rocks and buildings. */
export function collide(p: { x: number; z: number }, r: number) {
  const cx = Math.floor(p.x / CELL), cz = Math.floor(p.z / CELL);
  for (let i = -1; i <= 1; i++) for (let j = -1; j <= 1; j++) {
    const list = grid.get(`${cx + i},${cz + j}`);
    if (!list) continue;
    for (const c of list) {
      const dx = p.x - c.x, dz = p.z - c.z;
      const d = Math.hypot(dx, dz), min = r + c.r;
      if (d < min && d > 0.0001) { p.x = c.x + (dx / d) * min; p.z = c.z + (dz / d) * min; }
    }
  }
  for (const b of boxes) {
    const qx = Math.max(b.x0, Math.min(p.x, b.x1)), qz = Math.max(b.z0, Math.min(p.z, b.z1));
    const dx = p.x - qx, dz = p.z - qz;
    const d = Math.hypot(dx, dz);
    if (d < r) {
      if (d > 0.0001) { p.x = qx + (dx / d) * r; p.z = qz + (dz / d) * r; }
      else {
        const opts = [[p.x - b.x0, -1, 0], [b.x1 - p.x, 1, 0], [p.z - b.z0, 0, -1], [b.z1 - p.z, 0, 1]];
        opts.sort((a, c) => a[0] - c[0]);
        const [, sx, sz] = opts[0];
        if (sx) p.x = sx < 0 ? b.x0 - r : b.x1 + r;
        if (sz) p.z = sz < 0 ? b.z0 - r : b.z1 + r;
      }
    }
  }
}

// ---------- Building helpers ----------
const std = (color: THREE.ColorRepresentation, extra: THREE.MeshStandardMaterialParameters = {}) =>
  new THREE.MeshStandardMaterial({ color, flatShading: true, roughness: 0.85, ...extra });

function mesh(geo: THREE.BufferGeometry, mat: THREE.Material, x = 0, y = 0, z = 0, parent?: THREE.Object3D) {
  const m = new THREE.Mesh(geo, mat);
  m.position.set(x, y, z);
  m.castShadow = true;
  m.receiveShadow = true;
  parent?.add(m);
  return m;
}

export interface World {
  update(t: number): void;
  /** n: 0 day .. 1 night; fog: the current fog colour (the low mist takes its tint from it). */
  setNight(n: number, fog?: THREE.Color): void;
  /** w: 0 dry .. 1 soaked: the ground darkens and turns glossy, the clouds sink lower and blacker (call after setNight). */
  setWet(w: number): void;
  /** Grim look: a warm light pool on the ground (a lantern or fire set down outside world.ts). */
  addPool(x: number, z: number, r: number): void;
  setSeeThrough(hero: THREE.Vector3, cam: THREE.Vector3): void;
  minimap: HTMLCanvasElement;
}

/** A tiling grain texture for the ground (blotches + speckles), so it never looks like flat plastic. */
function groundDetail() {
  const N = 256, cv = document.createElement('canvas');
  cv.width = cv.height = N;
  const x = cv.getContext('2d')!;
  const img = x.createImageData(N, N);
  const r = seeded(77);
  // tileable value noise at two scales + speckles
  const g = (sz: number) => { const a = Array.from({ length: sz * sz }, () => r()); return (u: number, v: number) => {
    const fx = u * sz, fy = v * sz, ix = Math.floor(fx), iy = Math.floor(fy), tx = fx - ix, ty = fy - iy;
    const at = (i: number, j: number) => a[((j % sz + sz) % sz) * sz + ((i % sz + sz) % sz)];
    const sx = tx * tx * (3 - 2 * tx), sy = ty * ty * (3 - 2 * ty);
    return (at(ix, iy) * (1 - sx) + at(ix + 1, iy) * sx) * (1 - sy) + (at(ix, iy + 1) * (1 - sx) + at(ix + 1, iy + 1) * sx) * sy; }; };
  const big = g(8), mid = g(32);
  // grim look: rougher, blotchier earth (mud and dead grass), with a faint warm/cold drift between the blotches
  const blot = GRIM ? g(16) : null, fine = GRIM ? g(64) : null;
  for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) {
    const u = i / N, v = j / N;
    let k = 0.88 + big(u, v) * 0.08 + mid(u, v) * 0.08;
    let tr = 1, tb = 1;
    if (blot && fine) {
      const bl = blot(u, v);
      k = 0.68 + big(u, v) * 0.14 + bl * 0.2 + mid(u, v) * 0.1 + fine(u, v) * 0.08;
      tr = 1.03 - bl * 0.06; tb = 0.92 + bl * 0.12;
      if (r() < 0.05) k -= 0.2; else if (r() < 0.025) k += 0.14;
    } else if (r() < 0.04) k -= 0.12; else if (r() < 0.03) k += 0.08;
    const o = (j * N + i) * 4, b = k * 255, cl = (q: number) => Math.max(0, Math.min(255, Math.round(q)));
    img.data[o] = cl(b * tr); img.data[o + 1] = cl(b); img.data[o + 2] = cl(b * tb); img.data[o + 3] = 255;
  }
  x.putImageData(img, 0, 0);
  const tex = new THREE.CanvasTexture(cv);
  tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
  tex.repeat.set(SIZE / 6, SIZE / 6);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.anisotropy = 4;
  return tex;
}

/** A bare, crooked dead tree: a bent trunk with forked branches, merged into one low-poly mesh with the bark shades baked in. */
function deadTreeGeo(seed: number) {
  const r = seeded(seed);
  const parts: THREE.BufferGeometry[] = [];
  const up = new THREE.Vector3(0, 1, 0), a = new THREE.Vector3(), b = new THREE.Vector3(), d = new THREE.Vector3();
  const q = new THREE.Quaternion(), m = new THREE.Matrix4(), one = new THREE.Vector3(1, 1, 1);
  type P3 = [number, number, number];
  const seg = (p0: P3, p1: P3, r0: number, r1: number, shade: number, sides: number) => {
    a.fromArray(p0); b.fromArray(p1); d.subVectors(b, a);
    const g = new THREE.CylinderGeometry(r1, r0, d.length(), sides, 1, true).toNonIndexed();
    q.setFromUnitVectors(up, d.normalize());
    g.applyMatrix4(m.compose(a.add(b).multiplyScalar(0.5), q, one));
    const n = g.attributes.position.count, col = new Float32Array(n * 3);
    for (let i = 0; i < n; i += 3) { // one shade per facet
      const k = shade * (0.8 + r() * 0.4);
      for (let j = 0; j < 3; j++) col.set([k, k * 0.96, k * 0.9], (i + j) * 3);
    }
    g.setAttribute('color', new THREE.BufferAttribute(col, 3));
    g.deleteAttribute('uv');
    parts.push(g);
  };
  const H = 2.7 + r() * 1.1, lean = () => (r() - 0.5) * 0.55;
  const t0: P3 = [0, -0.25, 0], t1: P3 = [lean() * 0.5, H * 0.42, lean() * 0.5];
  const t2: P3 = [t1[0] + lean(), H * 0.76, t1[2] + lean()], t3: P3 = [t2[0] + lean(), H, t2[2] + lean()];
  seg(t0, t1, 0.34, 0.23, 0.78, 6); seg(t1, t2, 0.23, 0.16, 0.9, 5); seg(t2, t3, 0.16, 0.1, 1, 5);
  const nb = 4 + Math.floor(r() * 3), a0 = r() * 6;
  for (let i = 0; i < nb; i++) {
    const from = i < 2 ? t3 : i < 4 ? t2 : t1;
    const ang = a0 + i * 2.4 + r() * 0.8, out = 0.9 + r() * 0.9, rise = 0.5 + r() * 1.0;
    const e: P3 = [from[0] + Math.cos(ang) * out, from[1] + rise, from[2] + Math.sin(ang) * out];
    seg(from, e, 0.11, 0.07, 1.05, 4);
    for (let k = 0; k < 2; k++) {
      const a2 = ang + (k ? 0.75 : -0.65) + (r() - 0.5) * 0.4, o2 = 0.5 + r() * 0.7;
      seg(e, [e[0] + Math.cos(a2) * o2, e[1] + 0.35 + r() * 0.8, e[2] + Math.sin(a2) * o2], 0.065, 0.035, 1.18, 4);
    }
  }
  return mergeGeometries(parts, false)!;
}

export function buildWorld(scene: THREE.Object3D, clearings: Array<[number, number, number]> = []): World {
  const rand = seeded(1234);
  const timeU = { value: 0 };
  const seeP = { value: new THREE.Vector3(0, -999, 0) };
  const seeC = { value: new THREE.Vector3(0, -998, 0) };

  // ---------- Terrain ----------
  const SEG = 150;
  const geo: THREE.BufferGeometry = new THREE.PlaneGeometry(SIZE, SIZE, SEG, SEG);
  geo.rotateX(-Math.PI / 2);
  const pos = geo.attributes.position;
  for (let i = 0; i < pos.count; i++) pos.setY(i, height(pos.getX(i), pos.getZ(i)));
  geo.computeVertexNormals();
  // Painted ground: smooth shading, colors blended per vertex from several noise layers (no big flat facets)
  const colors = new Float32Array(pos.count * 3);
  const c = new THREE.Color(), t = new THREE.Color();
  // Grim look: dead yellow-grey grass, mud, ash and dark wet rock. (Second colour of each pair: the earlier bright world.)
  const K = (grim: string, old: string) => new THREE.Color(pick(grim, old));
  // grim values: grass sits mid-dark and cool, paths are clearly lighter bone-grey earth, the bank is a dark wet line
  const grassDark = K('#3d4035', '#3f7a2e'), grassMid = K('#555846', '#5f9e3b'), grassSun = K('#69684f', '#93c255');
  const forest = K('#2a3028', '#2e5a26'), meadow = K('#6f6a4f', '#b3a84c'), clay = K('#463c33', '#7d6545');
  const dirtA = K('#857a69', '#8a6a45'), dirtB = K('#9c907c', '#a5835a');
  const rockA = K('#45454a', '#6f6860'), rockB = K('#5e5d5f', '#8b847b');
  const sand = K('#2b2824', '#c9b384'), snow = K('#a9adb4', '#e9ecf2');
  const ash = new THREE.Color('#85878a'), mud = new THREE.Color('#3b352f'), packed = new THREE.Color('#6a6256'), bankWet = new THREE.Color('#4a443a');
  const arenaA = new THREE.Color('#4f4e4b'), arenaB = new THREE.Color('#67655f');
  const nrm = geo.attributes.normal;
  for (let i = 0; i < pos.count; i++) {
    const x = pos.getX(i), y = pos.getY(i), z = pos.getZ(i);
    const steep = 1 - nrm.getY(i); // 0 flat .. 1 wall
    const n = fbm(x * 0.08, z * 0.08), n2 = fbm(x * 0.35 + 17, z * 0.35 - 9);
    const arenaD = Math.hypot(x - ARENA.x, z - ARENA.z);
    // grass: dark in hollows, sunny on rises, patchy
    c.copy(grassDark).lerp(grassMid, n).lerp(grassSun, Math.max(0, n2 - 0.45) * 0.9);
    const f = fbm(x * 0.03 + 50, z * 0.03);
    if (f > 0.5) c.lerp(forest, Math.min(0.75, (f - 0.5) * 3));
    const m = fbm(x * 0.045 + 200, z * 0.045 - 80);
    if (m > 0.62) c.lerp(meadow, Math.min(0.35, (m - 0.62) * 3));
    if (m < 0.28) c.lerp(clay, Math.min(0.25, (0.28 - m) * 2.5));
    const pd = pathDist(x, z);
    if (GRIM) {
      // drifts of pale ash, and in the village: a lighter trodden plaza, dark trampled mud out by the houses and fence
      const a = fbm(x * 0.06 + 300, z * 0.06 + 40);
      if (a > 0.58) c.lerp(ash, Math.min(0.7, (a - 0.58) * 4.5));
      const vd = Math.hypot(x - VILLAGE.x, z - VILLAGE.z);
      if (vd < 24) {
        const damp = fbm(x * 0.22 + 9, z * 0.22 - 4); // dark damp blotches break up the square
        c.lerp(mud, (0.55 + n2 * 0.3) * (1 - smooth(16, 24, vd)));
        c.lerp(t.copy(packed).lerp(mud, Math.max(0, damp - 0.45) * 1.6), 0.85 * (1 - smooth(6, 11, vd)));
      }
      // a darker rut line along both edges of every path, so the road reads as a road
      if (pd > 1.9 && pd < 3.6) c.multiplyScalar(1 - 0.2 * (1 - Math.abs(pd - 2.6) / 1.0));
    }
    // dirt paths with soft edges
    if (pd < 2.1) c.lerp(t.copy(dirtA).lerp(dirtB, n2), Math.min(1, (2.1 - pd) / 0.7));
    // sand by the water (grim look: a dark wet bank line, then damp earth above it)
    if (GRIM && y < WATER_Y + 1.4 && y >= WATER_Y + 0.5) c.lerp(bankWet, Math.min(0.7, (WATER_Y + 1.4 - y) / 0.9 * 0.7));
    if (y < WATER_Y + 0.6) c.lerp(sand, Math.min(1, (WATER_Y + 0.6 - y) / 0.4));
    // stone arena floor (grim look: neutral cold stone, not purple)
    if (arenaD < ARENA.r) c.lerp(GRIM ? t.copy(arenaA).lerp(arenaB, n2) : t.copy(rockA).lerp(rockB, n2), Math.min(1, (ARENA.r - arenaD) / 2));
    // rock on slopes and heights, snow on peaks
    const rock = Math.max(Math.min(1, (steep - 0.18) * 4), Math.min(1, (y - 3) / 2));
    if (rock > 0) c.lerp(t.copy(rockA).lerp(rockB, n), rock);
    if (y > 12) c.lerp(snow, Math.min(1, (y - 12) / 2));
    // fake ambient occlusion: darker in valleys and at the foot of slopes
    c.multiplyScalar(0.86 + 0.14 * Math.min(1, Math.max(0, (y + 1.5) / 4)) - steep * 0.08);
    colors.set([c.r, c.g, c.b], i * 3);
  }
  geo.setAttribute('color', new THREE.BufferAttribute(colors, 3));
  const terrainMat = new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.96, map: groundDetail(), envMapIntensity: 0.35 });
  const terrain = new THREE.Mesh(geo, terrainMat);
  terrain.receiveShadow = true;
  scene.add(terrain);
  /** Grim look: darken the painted ground in a soft disc (grass under trees, mud at the foot of walls). */
  const colAttr = geo.attributes.color as THREE.BufferAttribute, STEP = SIZE / SEG;
  const shade = (x: number, z: number, r: number, k: number) => {
    if (!GRIM) return;
    const c0 = Math.max(0, Math.floor((x - r + SIZE / 2) / STEP)), c1 = Math.min(SEG, Math.ceil((x + r + SIZE / 2) / STEP));
    const r0 = Math.max(0, Math.floor((z - r + SIZE / 2) / STEP)), r1 = Math.min(SEG, Math.ceil((z + r + SIZE / 2) / STEP));
    for (let row = r0; row <= r1; row++) for (let col = c0; col <= c1; col++) {
      const i = row * (SEG + 1) + col;
      const d = Math.hypot(pos.getX(i) - x, pos.getZ(i) - z);
      if (d >= r) continue;
      const f = 1 - k * smooth(0, 1, 1 - d / r);
      colAttr.setXYZ(i, colAttr.getX(i) * f, colAttr.getY(i) * f, colAttr.getZ(i) * f);
    }
  };

  // ---------- Water ----------
  const waterMat = new THREE.MeshStandardMaterial({ color: pick('#0e181d', '#155f82'), transparent: true, opacity: 0.9, roughness: pick(0.34, 0.22), metalness: 0.05, envMapIntensity: pick(0.45, 0.22) });
  const waterOpacity = pick(0.93, 0.76);
  const glintU = { value: 0.25 };
  waterMat.onBeforeCompile = (sh) => {
    sh.uniforms.uTime = timeU;
    sh.uniforms.uGlint = glintU;
    sh.vertexShader = 'uniform float uTime;\nvarying vec3 vWPos;\n' + sh.vertexShader.replace('#include <begin_vertex>', `#include <begin_vertex>
      transformed.z += sin(position.x * 0.35 + uTime * 1.3) * 0.09 + cos(position.y * 0.3 + uTime * 1.1) * 0.09;
      vWPos = (modelMatrix * vec4(transformed, 1.0)).xyz;`);
    if (!GRIM) return;
    // grim look: cold dark water with thin pale glints drifting downstream (no texture, no extra pass)
    sh.fragmentShader = 'uniform float uTime;\nuniform float uGlint;\nvarying vec3 vWPos;\n' + sh.fragmentShader.replace('#include <emissivemap_fragment>', `#include <emissivemap_fragment>
      {
        vec2 p = vWPos.xz;
        float bands = sin(p.y * 2.1 + sin(p.x * 0.23 + uTime * 0.5) * 2.2 + sin(p.x * 0.07) * 3.0);
        float drift = sin(p.x * 0.42 - uTime * 1.1 + p.y * 0.9) * 0.5 + 0.5;
        float flick = sin(p.x * 1.7 + p.y * 3.1 - uTime * 2.3) * 0.5 + 0.5;
        float g = smoothstep(0.82, 0.98, bands) * smoothstep(0.45, 0.95, drift) * (0.55 + 0.45 * flick);
        totalEmissiveRadiance += vec3(0.42, 0.52, 0.58) * g * uGlint;
      }`);
  };
  const water = new THREE.Mesh(new THREE.PlaneGeometry(SIZE, SIZE, 120, 120), waterMat);
  water.rotation.x = -Math.PI / 2;
  water.position.y = WATER_Y;
  scene.add(water);

  // ---------- Wind shader for grass and leaves ----------
  // Trees sway in the wind, and turn see-through where they block the view of the hero.
  const windy = (m: THREE.MeshStandardMaterial, amount: number) => {
    m.onBeforeCompile = (s) => {
      s.uniforms.uTime = timeU;
      s.uniforms.uSeeP = seeP;
      s.uniforms.uSeeC = seeC;
      s.vertexShader = 'uniform float uTime;\nvarying vec3 vSeeW;\n' + s.vertexShader.replace('#include <begin_vertex>', `#include <begin_vertex>
        vec4 wp = instanceMatrix * vec4(0.0, 0.0, 0.0, 1.0);
        float k = max(position.y, 0.0);
        transformed.x += sin(uTime * 1.8 + wp.x * 0.4 + wp.z * 0.3) * ${amount.toFixed(3)} * k;
        transformed.z += cos(uTime * 1.5 + wp.z * 0.4) * ${(amount * 0.6).toFixed(3)} * k;
        vSeeW = (modelMatrix * instanceMatrix * vec4(transformed, 1.0)).xyz;`);
      s.fragmentShader = 'uniform vec3 uSeeP;\nuniform vec3 uSeeC;\nvarying vec3 vSeeW;\n' + s.fragmentShader.replace('void main() {', `void main() {
        {
          vec3 seg = uSeeP - uSeeC;
          float t = clamp(dot(vSeeW - uSeeC, seg) / max(dot(seg, seg), 0.001), 0.0, 1.0);
          float d = length(vSeeW - (uSeeC + seg * t));
          if (t < 0.985 && d < 3.4) {
            // ordered 4x4 dither: a clean see-through hole that fades at the edge
            const float B4[16] = float[16](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);
            ivec2 q = ivec2(mod(floor(gl_FragCoord.xy), 4.0));
            float bayer = (B4[q.x + q.y * 4] + 0.5) / 16.0;
            float keep = smoothstep(2.3, 3.4, d) * 0.85 + 0.12;
            if (bayer > keep) discard;
          }
        }`);
    };
    return m;
  };

  // ---------- Trees ----------
  const MAXT = 900;
  const trunkGeo = new THREE.CylinderGeometry(0.16, 0.24, 1.2, 6).translate(0, 0.6, 0);
  const pineGeo = new THREE.ConeGeometry(1, 2.2, 7).translate(0, 1.1, 0);
  const roundGeo = new THREE.IcosahedronGeometry(1, 0).translate(0, 0.6, 0);
  const trunks = new THREE.InstancedMesh(trunkGeo, windy(std(pick('#33291f', '#6b4a2b')), 0), MAXT);
  const pineLo = new THREE.InstancedMesh(pineGeo, windy(std('#ffffff'), 0.04), MAXT);
  const pineHi = new THREE.InstancedMesh(pineGeo, windy(std('#ffffff'), 0.06), MAXT);
  const rounds = new THREE.InstancedMesh(roundGeo, windy(std('#ffffff'), 0.08), GRIM ? 1 : MAXT * 3);
  const pineTop = new THREE.InstancedMesh(pineGeo, windy(std('#ffffff'), 0.08), MAXT);
  // Grim look: the leafy round trees are bare, dead ones (three crooked shapes)
  const deadMat = windy(std('#ffffff', { vertexColors: true, roughness: 0.95 }), 0.012);
  const deads = GRIM ? [11, 23, 37].map((sd) => new THREE.InstancedMesh(deadTreeGeo(sd), deadMat, MAXT)) : [];
  for (const m of [trunks, pineLo, pineHi, rounds, pineTop, ...deads]) { m.castShadow = true; m.receiveShadow = true; m.count = 0; }
  const M = new THREE.Matrix4(), Q = new THREE.Quaternion(), S = new THREE.Vector3(), V = new THREE.Vector3(), E = new THREE.Euler();
  const put = (im: THREE.InstancedMesh, x: number, y: number, z: number, sx: number, sy: number, sz: number, ry: number, col?: THREE.Color) => {
    Q.setFromEuler(E.set(0, ry, 0));
    M.compose(V.set(x, y, z), Q, S.set(sx, sy, sz));
    im.setMatrixAt(im.count, M);
    if (col) im.setColorAt(im.count, col);
    im.count++;
  };
  const treeOK = (x: number, z: number) => {
    const h = height(x, z);
    if (h < 0 || h > 9) return false;
    if (pathDist(x, z) < 4) return false;
    if (Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 27) return false;
    if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r + 3) return false;
    if (Math.abs(z - riverZ(x)) < 7) return false;
    // monster fields are open clearings so fights are easy to read (a few trees stay)
    for (const [cx, cz, cr] of clearings) if (Math.hypot(x - cx, z - cz) < cr && (((Math.sin(x * 12.9898 + z * 78.233) * 43758.5453) % 1) + 1) % 1 > 0.12) return false;
    return true;
  };
  // Both looks roll the same dice in the same order (`rand`), so every tree, rock and tuft stands in the same place
  // whichever look is on; the grim look takes its own colours and shapes from a second set of dice (`lr`).
  const lr = seeded(4321);
  let nTrees = 0;
  for (let i = 0; i < 6000 && nTrees < MAXT; i++) {
    const x = (rand() - 0.5) * 220, z = (rand() - 0.5) * 220;
    const dense = fbm(x * 0.03 + 50, z * 0.03) > 0.55;
    if (rand() > (dense ? 0.9 : 0.12) || !treeOK(x, z)) continue;
    const y = height(x, z) - 0.1;
    const s = 0.8 + rand() * 0.7;
    const ry = rand() * Math.PI * 2;
    nTrees++;
    const tint = new THREE.Color().setHSL(0.27 + rand() * 0.08, 0.5, 0.25 + rand() * 0.1);
    const isPine = rand() < 0.55;
    let t2 = tint;
    if (!isPine) {
      // Round trees come in seasons: green, autumn gold and red, and pink blossom near the village
      const r = rand();
      const nearVillage = Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 55;
      t2 = nearVillage && r < 0.25 ? new THREE.Color('#f0a2c4').offsetHSL(0, 0, (rand() - 0.5) * 0.08)
        : r < 0.16 ? new THREE.Color('#d9822b').offsetHSL((rand() - 0.5) * 0.03, 0, (rand() - 0.5) * 0.1)
        : r < 0.26 ? new THREE.Color('#e3b43a').offsetHSL(0, 0, (rand() - 0.5) * 0.08)
        : r < 0.33 ? new THREE.Color('#b8432f').offsetHSL(0, 0, (rand() - 0.5) * 0.08)
        : tint.clone().offsetHSL(-0.04, 0.1, 0.08);
    }
    if (GRIM && isPine) {
      // gaunt, dark needle pines on a tall bare trunk; a few are dying and rust-brown
      const dying = lr() < 0.14;
      const needle = dying ? new THREE.Color().setHSL(0.06 + lr() * 0.03, 0.35, 0.06 + lr() * 0.025) : new THREE.Color().setHSL(0.38 + lr() * 0.1, 0.25, 0.03 + lr() * 0.022);
      const w = 0.82 + lr() * 0.2;
      put(trunks, x, y, z, s * 0.9, s * 2.3, s * 0.9, ry);
      if (!dying || lr() < 0.5) put(pineLo, x, y + 1.6 * s, z, 1.2 * s * w, 1.25 * s, 1.2 * s * w, ry, needle);
      put(pineHi, x, y + 2.8 * s, z, 0.9 * s * w, 1.1 * s, 0.9 * s * w, ry + 0.5, needle.clone().offsetHSL(0, 0, 0.008));
      put(pineTop, x, y + 3.9 * s, z, 0.58 * s * w, 1.0 * s, 0.58 * s * w, ry + 1, needle.clone().offsetHSL(0, 0, 0.016));
    } else if (GRIM) {
      // bare dead trees: grey, cracked bark
      const bark = new THREE.Color().setHSL(0.07 + lr() * 0.04, 0.1 + lr() * 0.08, 0.13 + lr() * 0.1);
      const k = s * (0.95 + lr() * 0.35);
      put(deads[Math.floor(lr() * deads.length)], x, y, z, k, k * (0.9 + lr() * 0.3), k, ry, bark);
    } else if (isPine) {
      put(trunks, x, y, z, s, s, s, ry);
      put(pineLo, x, y + 1.0 * s, z, 1.4 * s, 1.3 * s, 1.4 * s, ry, tint);
      put(pineHi, x, y + 2.3 * s, z, 1.05 * s, 1.0 * s, 1.05 * s, ry + 0.5, tint.clone().offsetHSL(0, 0, 0.04));
      put(pineTop, x, y + 3.4 * s, z, 0.7 * s, 0.85 * s, 0.7 * s, ry + 1, tint.clone().offsetHSL(0, 0, 0.08));
    } else {
      put(trunks, x, y, z, s, s, s, ry);
      put(rounds, x, y + 1.7 * s, z, 1.35 * s, 1.15 * s, 1.35 * s, ry, t2);
      put(rounds, x + 0.7 * s, y + 1.35 * s, z + 0.3 * s, 0.9 * s, 0.8 * s, 0.9 * s, ry + 1, t2.clone().offsetHSL(0, 0, -0.04));
      put(rounds, x - 0.5 * s, y + 2.25 * s, z - 0.4 * s, 0.85 * s, 0.75 * s, 0.85 * s, ry + 2, t2.clone().offsetHSL(0.02, 0, 0.05));
    }
    if (height(x, z) < 2.9) addCircle(x, z, 0.5 * s);
    shade(x, z, isPine ? 3.4 * s : 2.4 * s, isPine ? 0.34 : 0.2);
  }
  scene.add(trunks, pineLo, pineHi, rounds, pineTop, ...deads);

  // ---------- Rocks ----------
  const rocks = new THREE.InstancedMesh(new THREE.DodecahedronGeometry(1, 0), std('#ffffff'), 260);
  rocks.castShadow = true; rocks.receiveShadow = true; rocks.count = 0;
  for (let i = 0; i < 3000 && rocks.count < 260; i++) {
    const x = (rand() - 0.5) * 220, z = (rand() - 0.5) * 220;
    const h = height(x, z);
    if (h < 0 || pathDist(x, z) < 3 || Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 24) continue;
    if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r - 1) continue;
    if (rand() > (h > 3 ? 0.5 : 0.06)) continue;
    const s = 0.4 + rand() * (h > 3 ? 1.8 : 0.9);
    Q.setFromEuler(E.set(rand() * 3, rand() * 3, rand() * 3));
    M.compose(V.set(x, h, z), Q, S.set(s * (1 + rand() * 0.5), s * 0.8, s));
    rocks.setMatrixAt(rocks.count, M);
    const rk = rand(); // dark, wet rock in the grim look
    rocks.setColorAt(rocks.count, GRIM ? new THREE.Color().setHSL(0.6, 0.08, 0.07 + rk * 0.07) : new THREE.Color().setHSL(0.08, 0.06, 0.42 + rk * 0.15));
    rocks.count++;
    if (h < 2.9 && s > 0.5) addCircle(x, z, s * 0.9);
    if (h < 3) shade(x, z, s * 1.9, 0.28);
  }
  scene.add(rocks);

  // ---------- Grass tufts & flowers ----------
  const tuftGeo = new THREE.ConeGeometry(0.06, 0.62, 3).translate(0, 0.31, 0);
  {
    const tp = tuftGeo.attributes.position;
    const tc = new Float32Array(tp.count * 3);
    for (let i = 0; i < tp.count; i++) { const k = 0.45 + 0.75 * Math.min(1, tp.getY(i) / 0.7); tc.set([k, k, k * 0.9], i * 3); }
    tuftGeo.setAttribute('color', new THREE.BufferAttribute(tc, 3));
  }
  const TUFTS = Math.round((matchMedia('(pointer: coarse)').matches ? 9000 : 16000) * pick(0.6, 1));
  const tufts = new THREE.InstancedMesh(tuftGeo, windy(std('#ffffff', { roughness: 1, vertexColors: true }), 0.25), TUFTS);
  tufts.count = 0;
  const flowers = new THREE.InstancedMesh(new THREE.IcosahedronGeometry(0.12, 0), std('#ffffff'), 900);
  flowers.count = 0;
  const flowerCols = pick(['#b9b19b', '#8f8a78', '#c7bfa8', '#7f7a5c', '#a49a7c'], ['#f4d03f', '#ec7063', '#f5f5f5', '#af7ac5', '#5dade2']).map((x) => new THREE.Color(x));
  for (let i = 0; i < 90000 && tufts.count < TUFTS; i++) {
    const x = (rand() - 0.5) * 210, z = (rand() - 0.5) * 210;
    const h = height(x, z);
    if (h < WATER_Y + 0.4 || h > 2.6 || pathDist(x, z) < 1.8) continue;
    if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r) continue;
    const vd = Math.hypot(x - VILLAGE.x, z - VILLAGE.z);
    if (GRIM) {
      // sparse and weedy: dry stalks in patches (most pale as straw, some dead and dark), a few bone-pale weeds in the village
      if (fbm(x * 0.11 + 7, z * 0.11 + 3) < 0.43) continue;
      if (vd < 20 && flowers.count < 900 && lr() < 0.07) { put(flowers, x, h + 0.07, z, 0.7, 0.6, 0.7, 0, flowerCols[Math.floor(lr() * 5)]); continue; }
      for (let k = 0; k < 3; k++) {
        const s = 0.6 + lr() * 1.0, pale = lr() < 0.7;
        put(tufts, x + (lr() - 0.5) * 0.8, h, z + (lr() - 0.5) * 0.8, s, s * (0.8 + lr() * 0.8), s, lr() * 6,
          new THREE.Color().setHSL(0.1 + lr() * 0.06, 0.18 + lr() * 0.12, pale ? 0.22 + lr() * 0.14 : 0.07 + lr() * 0.05));
      }
      continue;
    }
    if (vd < 20 && flowers.count < 900 && rand() < 0.3) {
      put(flowers, x, h + 0.12, z, 1, 1, 1, 0, flowerCols[Math.floor(rand() * 5)]);
      continue;
    }
    for (let k = 0; k < 4; k++) {
      const s = 0.6 + rand() * 0.9;
      put(tufts, x + (rand() - 0.5) * 0.7, h, z + (rand() - 0.5) * 0.7, s, s * (0.8 + rand() * 0.6), s, rand() * 6,
        new THREE.Color().setHSL(0.22 + rand() * 0.07, 0.45, 0.22 + rand() * 0.14));
    }
  }
  scene.add(tufts, flowers);

  // ---------- Bridge ----------
  const wood = std(pick('#4f4236', '#8b5e34')), darkWood = std(pick('#2b221b', '#5e3d20'));
  // (grim look: the plank bridge is built below, once the shared village materials exist)
  if (!GRIM) mesh(new THREE.BoxGeometry(BRIDGE.x1 - BRIDGE.x0 + 0.4, 0.3, BRIDGE.z1 - BRIDGE.z0), wood, 0, BRIDGE.y - 0.15, (BRIDGE.z0 + BRIDGE.z1) / 2, scene);
  for (let z = BRIDGE.z0 + 0.5; z < BRIDGE.z1 && !GRIM; z += 2.4) {
    for (const x of [BRIDGE.x0 - 0.1, BRIDGE.x1 + 0.1]) {
      mesh(new THREE.BoxGeometry(0.2, 1.2, 0.2), darkWood, x, BRIDGE.y + 0.4, z, scene);
      mesh(new THREE.BoxGeometry(0.2, 3, 0.2), darkWood, x, BRIDGE.y - 1.5, z, scene);
    }
  }
  if (!GRIM) for (const x of [BRIDGE.x0 - 0.1, BRIDGE.x1 + 0.1]) mesh(new THREE.BoxGeometry(0.12, 0.12, BRIDGE.z1 - BRIDGE.z0), wood, x, BRIDGE.y + 0.95, (BRIDGE.z0 + BRIDGE.z1) / 2, scene);
  /** Grim look: a plank deck with gaps and uneven boards on two dark stringers, posts and a sagging rail, all in three meshes. */
  function bridgeGrim() {
    const b = batch(), zc = (BRIDGE.z0 + BRIDGE.z1) / 2, L = BRIDGE.z1 - BRIDGE.z0, W = BRIDGE.x1 - BRIDGE.x0 + 0.5;
    const pl = [std('#5a4a3b'), std('#4a3d31'), std('#66543f'), std('#3c3129')];
    for (const sx of [-1, 1]) b.box(0.34, 0.42, L + 0.6, G.beam, sx * (W / 2 - 0.35), BRIDGE.y - 0.36, zc);
    let k = 0;
    for (let z = BRIDGE.z0 + 0.2; z < BRIDGE.z1 - 0.1; z += 0.62) {
      const r1 = lr(), r2 = lr(), r3 = lr();
      if (r1 < 0.03 && z > BRIDGE.z0 + 3 && z < BRIDGE.z1 - 3) continue; // one board missing
      b.box(W + (r2 - 0.5) * 0.35, 0.12, 0.52, pl[k++ % 4], (r3 - 0.5) * 0.18, BRIDGE.y - 0.06 + (r2 - 0.5) * 0.03, z, 0, (r1 - 0.5) * 0.06, (r3 - 0.5) * 0.03);
    }
    for (let z = BRIDGE.z0 + 0.3; z < BRIDGE.z1; z += 3.15) {
      for (const sx of [-1, 1]) {
        const x = sx * (W / 2 + 0.05), tilt = (lr() - 0.5) * 0.08;
        b.box(0.24, 1.35, 0.24, G.beam, x, BRIDGE.y + 0.55, z, tilt, 0, sx * 0.04);
        b.box(0.3, 3.2, 0.3, G.beam, x, BRIDGE.y - 1.7, z);
        b.add(new THREE.ConeGeometry(0.2, 0.22, 4).rotateY(Math.PI / 4), G.beam, x, BRIDGE.y + 1.33, z);
      }
    }
    for (const sx of [-1, 1]) {
      const x = sx * (W / 2 + 0.05);
      // the hand rail sags between the posts; a lower rail runs straight
      for (let z = BRIDGE.z0 + 0.3; z < BRIDGE.z1 - 3; z += 3.15) {
        b.box(0.12, 0.14, 1.65, pl[1], x, BRIDGE.y + 1.1, z + 0.8, 0.07, 0, 0);
        b.box(0.12, 0.14, 1.65, pl[1], x, BRIDGE.y + 1.1, z + 2.35, -0.07, 0, 0);
        b.box(0.1, 0.1, 3.15, pl[3], x, BRIDGE.y + 0.5, z + 1.575);
      }
    }
    b.build(scene);
  }

  // ---------- Village ----------
  const windowMat = new THREE.MeshStandardMaterial({ color: pick('#ffc878', '#ffd27a'), emissive: pick('#ff9a3a', '#ffb347'), emissiveIntensity: 0.1, flatShading: true });
  const lampMat = new THREE.MeshStandardMaterial({ color: pick('#ffd9a0', '#fff1c1'), emissive: pick('#ff9c3c', '#ffcc66'), emissiveIntensity: 0.2 });
  /** Gathers shapes per material and bakes each material's pieces into one mesh, so a detailed building costs only a few draw calls. */
  const batch = () => {
    const lists = new Map<THREE.Material, THREE.BufferGeometry[]>();
    const tm = new THREE.Matrix4(), tq = new THREE.Quaternion(), te = new THREE.Euler(), tv = new THREE.Vector3(), one = new THREE.Vector3(1, 1, 1);
    const add = (geo: THREE.BufferGeometry, mat: THREE.Material, x = 0, y = 0, z = 0, rx = 0, ry = 0, rz = 0) => {
      const g = geo.index ? geo.toNonIndexed() : geo;
      g.deleteAttribute('uv');
      g.applyMatrix4(tm.compose(tv.set(x, y, z), tq.setFromEuler(te.set(rx, ry, rz)), one));
      if (!lists.has(mat)) lists.set(mat, []);
      lists.get(mat)!.push(g);
    };
    return {
      add,
      box: (w: number, h: number, d: number, mat: THREE.Material, x = 0, y = 0, z = 0, rx = 0, ry = 0, rz = 0) => add(new THREE.BoxGeometry(w, h, d), mat, x, y, z, rx, ry, rz),
      build(parent: THREE.Object3D) {
        for (const [mat, list] of lists) { const m = new THREE.Mesh(mergeGeometries(list, false)!, mat); m.castShadow = true; m.receiveShadow = true; parent.add(m); }
      },
    };
  };
  // Weathered materials shared by everything in the grim village
  const G = {
    stone: std('#45433f'), stoneDark: std('#34322f'), beam: std('#241c16'), plank: std('#4a3b2e'), plankDark: std('#33281f'),
    soot: std('#1e1c1b'), iron: std('#2b2a2b', { metalness: 0.45, roughness: 0.6 }), rust: std('#5b3523', { metalness: 0.3, roughness: 0.8 }),
    slate: std('#33363c'), canvas: std('#7b715e'), oxblood: std('#5b211c'),
  };
  /** A triangular gable block: the triangle faces front and back (z), w wide, h tall, d deep. */
  const gableGeo = (w: number, h: number, d: number) => {
    const x = w / 2, z = d / 2;
    const p = [-x, 0, z, x, 0, z, 0, h, z, x, 0, -z, -x, 0, -z, 0, h, -z,
      x, 0, z, x, 0, -z, 0, h, -z, x, 0, z, 0, h, -z, 0, h, z, -x, 0, -z, -x, 0, z, 0, h, z, -x, 0, -z, 0, h, z, 0, h, -z];
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.Float32BufferAttribute(p, 3));
    g.computeVertexNormals();
    return g;
  };
  /** Grim look: a crooked timber-framed hovel with a steep slate roof. The only warm colour is the light in its windows. */
  const grimHouse = (x: number, z: number, faceSouth: boolean, wall: string, roof: string, boarded = false) => {
    const g = new THREE.Group();
    g.position.set(x, 0.2, z);
    g.rotation.y = faceSouth ? 0 : Math.PI;
    const b = batch(), wallM = std(wall), roofM = std(roof), F = 2.04; // F: just proud of the front wall
    b.box(5.5, 0.8, 4.5, G.stone, 0, 0.4, 0);
    b.box(5, 2.9, 4, wallM, 0, 2.2, 0);
    b.add(gableGeo(5, 3.2, 4), wallM, 0, 3.65, 0);
    // timber frame: corner posts, plates, door posts, braces, and the gable's king post and collar
    for (const sx of [-1, 1]) for (const sz of [-1, 1]) b.box(0.32, 2.9, 0.32, G.beam, sx * 2.44, 2.2, sz * 1.94);
    for (const sz of [-1, 1]) { b.box(5.2, 0.26, 0.12, G.beam, 0, 3.6, sz * F); b.box(5.2, 0.2, 0.12, G.beam, 0, 0.88, sz * F); b.box(0.2, 2.4, 0.1, G.beam, 0, 5.2, sz * F); b.box(2.5, 0.2, 0.1, G.beam, 0, 5.15, sz * F); }
    for (const sx of [-1, 1]) {
      b.box(0.12, 0.24, 4.1, G.beam, sx * 2.54, 3.6, 0); b.box(0.12, 0.2, 4.1, G.beam, sx * 2.54, 2.15, 0);
      b.box(0.2, 2.7, 0.12, G.beam, sx * 0.78, 2.25, F);
      b.box(0.16, 1.7, 0.1, G.beam, sx * 1.75, 1.5, F, 0, 0, sx * 0.72);
      b.box(0.16, 1.7, 0.1, G.beam, sx * 0.95, 4.4, F, 0, 0, sx * 0.826);
      // the steep roof: two thick slate slabs that overhang the walls, and a darker lower course
      b.box(4.95, 0.22, 4.9, roofM, sx * 1.5, 5.02, 0, 0, 0, sx * -0.907);
      b.box(1.3, 0.1, 5.0, G.soot, sx * 2.72, 3.6, 0, 0, 0, sx * -0.907);
    }
    b.box(0.3, 0.3, 5.1, G.beam, 0, 6.98, 0);
    // chimney, a little crooked, with a sooty cap
    b.box(0.75, 2.7, 0.75, G.stoneDark, 1.35, 5.7, -0.7, 0, 0.3, 0.04);
    b.box(0.9, 0.22, 0.9, G.soot, 1.4, 7.1, -0.7, 0, 0.3, 0.04);
    // door with iron bands, under a heavy lintel
    b.box(1.15, 2.0, 0.14, G.plankDark, 0, 1.8, 2.0);
    b.box(1.6, 0.26, 0.16, G.beam, 0, 2.93, F);
    for (const y of [1.3, 2.25]) b.box(1.15, 0.09, 0.17, G.iron, 0, y, 2.0);
    b.box(0.12, 0.12, 0.2, G.rust, 0.38, 1.75, 2.02);
    // windows: lit panes behind leaded bars, a sill, and one shutter hanging loose
    const pane = boarded ? G.soot : windowMat;
    for (const sx of [-1, 1]) {
      b.box(0.85, 0.8, 0.1, pane, sx * 1.62, 2.4, 2.0);
      b.box(0.07, 0.8, 0.14, G.beam, sx * 1.62, 2.4, 2.0); b.box(0.85, 0.07, 0.14, G.beam, sx * 1.62, 2.4, 2.0);
      b.box(1.1, 0.12, 0.2, G.beam, sx * 1.62, 1.95, F);
      b.box(0.28, 0.86, 0.07, G.plank, sx * 1.03, 2.37, F, 0, 0, sx * 0.07);
      if (boarded) { b.box(1.2, 0.16, 0.08, G.plank, sx * 1.62, 2.55, F + 0.04, 0, 0, 0.2); b.box(1.2, 0.16, 0.08, G.plank, sx * 1.62, 2.25, F + 0.04, 0, 0, -0.14); }
      b.box(0.1, 0.7, 0.8, pane, sx * 2.5, 2.4, 0.2);
      b.box(0.14, 0.7, 0.07, G.beam, sx * 2.5, 2.4, 0.2); b.box(0.14, 0.07, 0.8, G.beam, sx * 2.5, 2.4, 0.2);
    }
    if (!boarded) b.box(0.5, 0.55, 0.1, windowMat, 0, 4.25, 2.0);
    b.box(0.07, 0.55, 0.14, G.beam, 0, 4.25, 2.0);
    b.build(g);
    scene.add(g);
    addBox(x, z, 5.4, 4.4);
    shade(x - 1.6, z, 4.6, 0.32); shade(x + 1.6, z, 4.6, 0.32); // dark trampled mud and soot at the foot of the walls
  };
  const house = (x: number, z: number, faceSouth: boolean, wall: string, roof: string) => {
    const g = new THREE.Group();
    g.position.set(x, 0.2, z);
    g.rotation.y = faceSouth ? 0 : Math.PI;
    mesh(new THREE.BoxGeometry(5.4, 0.5, 4.4), std('#8d8a83'), 0, 0.25, 0, g);
    mesh(new THREE.BoxGeometry(5, 3, 4), std(wall), 0, 2, 0, g);
    for (const bx of [-2.45, 2.45]) for (const bz of [-1.95, 1.95]) mesh(new THREE.BoxGeometry(0.3, 3, 0.3), std('#6b4a2b'), bx, 2, bz, g);
    const r = mesh(new THREE.ConeGeometry(4.2, 2.4, 4), std(roof), 0, 4.7, 0, g);
    r.rotation.y = Math.PI / 4;
    r.scale.set(1, 1, 0.8);
    mesh(new THREE.BoxGeometry(0.6, 1.6, 0.6), std('#7a6e66'), 1.4, 5.2, -0.6, g);
    mesh(new THREE.BoxGeometry(1.1, 1.9, 0.12), std('#5e3d20'), 0, 1.45, 2.02, g);
    for (const wx of [-1.6, 1.6]) {
      mesh(new THREE.BoxGeometry(0.9, 0.8, 0.1), windowMat, wx, 2.3, 2.02, g);
      mesh(new THREE.BoxGeometry(1.1, 0.12, 0.16), std('#5e3d20'), wx, 1.85, 2.05, g);
    }
    mesh(new THREE.BoxGeometry(0.1, 0.8, 0.9), windowMat, 2.52, 2.3, 0, g);
    mesh(new THREE.BoxGeometry(0.1, 0.8, 0.9), windowMat, -2.52, 2.3, 0, g);
    scene.add(g);
    addBox(x, z, 5.4, 4.4);
  };
  if (GRIM) {
    grimHouse(-12, 66, true, '#7a6f5e', '#33363c');
    grimHouse(12, 66, true, '#6c6456', '#2f2e30');
    grimHouse(-12, 90, false, '#746754', '#3a3431');
    grimHouse(12, 90, false, '#665f54', '#30353a');
  } else {
    house(-12, 66, true, '#e8d6ae', '#b0413e');
    house(12, 66, true, '#dcc9a0', '#3e6fb0');
    house(-12, 90, false, '#e2d2b0', '#4f8a3e');
    house(12, 90, false, '#e8d6ae', '#8e44ad');
  }

  // Well
  const well = new THREE.Group();
  well.position.set(VILLAGE.x, 0.2, VILLAGE.z);
  mesh(new THREE.CylinderGeometry(1.3, 1.4, 0.9, 10, 1, true), std(pick('#45433f', '#8d8a83'), { side: THREE.DoubleSide }), 0, 0.45, 0, well);
  mesh(new THREE.CircleGeometry(1.2, 10).rotateX(-Math.PI / 2), std(pick('#0f1a20', '#2f6fb0'), GRIM ? { roughness: 0.3 } : {}), 0, 0.5, 0, well);
  for (const sx of [-1.1, 1.1]) mesh(new THREE.BoxGeometry(0.15, 2.2, 0.15), pick(G.beam, std('#6b4a2b')), sx, 1.5, 0, well);
  const wr = mesh(new THREE.ConeGeometry(1.8, 0.9, 4), pick(G.slate, std('#b0413e')), 0, 2.9, 0, well);
  wr.rotation.y = Math.PI / 4;
  if (GRIM) {
    // windlass, rope and bucket
    mesh(new THREE.CylinderGeometry(0.09, 0.09, 2.2, 6).rotateZ(Math.PI / 2), G.plank, 0, 2.2, 0, well);
    mesh(new THREE.BoxGeometry(0.04, 1.0, 0.04), G.canvas, 0.2, 1.7, 0, well);
    mesh(new THREE.CylinderGeometry(0.2, 0.16, 0.3, 7), G.plankDark, 0.2, 1.1, 0, well);
  }
  scene.add(well);
  addCircle(VILLAGE.x, VILLAGE.z, 1.5);

  // Lanterns
  const lamps: Array<[number, number]> = [[-6, 71], [6, 71], [-6, 85], [6, 85], [3, 60], [-3, 96]];
  for (const [lx, lz] of lamps) {
    mesh(new THREE.CylinderGeometry(0.08, 0.1, 2.6, 6), pick(G.iron, std('#3a2a1a')), lx, 1.5, lz, scene);
    mesh(new THREE.BoxGeometry(0.4, 0.45, 0.4), lampMat, lx, 2.95, lz, scene);
    if (GRIM) {
      // an iron cage and cap around the flame, so it reads as a lantern and not a glowing cube
      const cage = batch();
      cage.add(new THREE.ConeGeometry(0.42, 0.34, 4).rotateY(Math.PI / 4), G.iron, lx, 3.36, lz);
      cage.box(0.56, 0.07, 0.56, G.iron, lx, 2.7, lz);
      for (const sx of [-1, 1]) for (const sz of [-1, 1]) cage.box(0.06, 0.5, 0.06, G.iron, lx + sx * 0.22, 2.95, lz + sz * 0.22);
      cage.build(scene);
    }
    addCircle(lx, lz, 0.25);
  }

  // Shop stall
  const stall = new THREE.Group();
  stall.position.set(-6.5, 0.2, 82);
  if (GRIM) {
    // a patched canvas awning (dirty linen and faded oxblood, ragged at the front) over a rough plank counter
    const sb = batch();
    sb.box(3.4, 0.9, 1, G.plank, 0, 0.45, 0); sb.box(3.6, 0.12, 1.15, G.plankDark, 0, 0.96, 0);
    for (const sx of [-1.6, 1.6]) { sb.box(0.15, 2.7, 0.15, G.beam, sx, 1.35, 0.8); sb.box(0.12, 2.2, 0.12, G.beam, sx, 1.1, -0.45); }
    [2.0, 1.75, 2.05, 1.6, 1.9].forEach((len, i) => sb.box(0.7, 0.09, len, i % 2 ? G.canvas : G.oxblood, -1.4 + i * 0.7, 2.5 + (i % 2) * 0.02, 0.15 + len / 2 - 0.55, 0.32, 0, 0));
    for (let i = 0; i < 4; i++) sb.add(new THREE.IcosahedronGeometry(0.15, 0), i % 2 ? G.rust : G.oxblood, -1 + i * 0.6, 1.14, 0.05);
    sb.box(0.5, 0.3, 0.4, G.canvas, 1.2, 1.17, -0.1, 0, 0.3, 0);
    sb.build(stall);
  } else {
  mesh(new THREE.BoxGeometry(3.4, 1, 1), std('#8b5e34'), 0, 0.5, 0, stall);
  for (const sx of [-1.6, 1.6]) mesh(new THREE.BoxGeometry(0.15, 2.6, 0.15), std('#5e3d20'), sx, 1.3, 0.8, stall);
  for (let i = 0; i < 5; i++) mesh(new THREE.BoxGeometry(0.7, 0.12, 2.0), std(i % 2 ? '#f5f5f5' : '#d64541'), -1.4 + i * 0.7, 2.65, 0.6, stall);
  for (let i = 0; i < 4; i++) mesh(new THREE.IcosahedronGeometry(0.16, 0), std('#e74c3c', { emissive: '#801010', emissiveIntensity: 0.4 }), -1 + i * 0.6, 1.15, 0, stall);
  }
  scene.add(stall);
  addBox(-6.5, 82, 3.6, 1.2);

  // Forge
  const forge = new THREE.Group();
  forge.position.set(7, 0.2, 83.5);
  mesh(new THREE.BoxGeometry(1.8, 1.4, 1.6), pick(G.stoneDark, std('#6e6a66')), 1.4, 0.7, 0, forge);
  mesh(new THREE.BoxGeometry(1.2, 0.3, 1.0), new THREE.MeshStandardMaterial({ color: '#ff7a1a', emissive: '#ff5a00', emissiveIntensity: 1.2 }), 1.4, 1.45, 0, forge);
  mesh(new THREE.BoxGeometry(0.4, 0.5, 0.4), pick(G.plankDark, std('#3a3a3a')), -0.6, 0.25, 0, forge);
  mesh(new THREE.BoxGeometry(1.0, 0.3, 0.45), std(pick('#35353a', '#4a4a4f'), { metalness: 0.6, roughness: pick(0.55, 0.4) }), -0.6, 0.65, 0, forge);
  if (GRIM) { // a sooty stone flue behind the coals
    mesh(new THREE.BoxGeometry(1.8, 1.5, 0.5), G.stoneDark, 1.4, 2.0, -0.55, forge);
    mesh(new THREE.BoxGeometry(1.0, 1.3, 0.5), G.soot, 1.4, 3.3, -0.55, forge);
  }
  scene.add(forge);
  addBox(7.4, 83.5, 3.6, 1.8);

  // Banners that wave in the wind
  const bannerMat = new THREE.MeshStandardMaterial({ color: pick('#5e1f1b', '#a3212a'), side: THREE.DoubleSide, flatShading: true, roughness: pick(0.95, 0.8) });
  bannerMat.onBeforeCompile = (sh) => {
    sh.uniforms.uTime = timeU;
    sh.vertexShader = 'uniform float uTime;\n' + sh.vertexShader.replace('#include <begin_vertex>', `#include <begin_vertex>
      float k = (1.2 - position.y) * 0.5;
      transformed.z += sin(uTime * 3.0 + position.y * 3.0 + position.x * 2.0) * 0.12 * k;`);
  };
  const goldTrim = GRIM ? std('#7a6740', { metalness: 0.35, roughness: 0.7 }) : std('#e5b13a', { metalness: 0.6, roughness: 0.35 });
  const poleMat = std(pick('#2b221b', '#4a3220'));
  for (const [bx, bz, ry] of [[-5, 59, 0], [5, 59, 0], [-15, 78, Math.PI / 2], [15, 78, Math.PI / 2], [-5, 97, 0], [5, 97, 0]] as Array<[number, number, number]>) {
    const g = new THREE.Group();
    g.position.set(bx, height(bx, bz), bz);
    g.rotation.y = ry;
    mesh(new THREE.CylinderGeometry(0.08, 0.1, 4.6, 6), poleMat, 0, 2.3, 0, g);
    mesh(new THREE.BoxGeometry(1.4, 0.08, 0.08), poleMat, 0, 4.3, 0, g);
    const cloth = mesh(new THREE.PlaneGeometry(1.2, 2.4, 4, 8), bannerMat, 0, 3.05, 0.02, g);
    cloth.castShadow = false;
    mesh(new THREE.BoxGeometry(0.5, 0.5, 0.04), goldTrim, 0, 3.4, 0.06, g).rotation.z = Math.PI / 4;
    mesh(new THREE.IcosahedronGeometry(0.12, 0), goldTrim, 0, 4.75, 0, g);
    scene.add(g);
    addCircle(bx, bz, 0.25);
  }
  // Barrels, crates and hay bales
  const barrelMat = std(pick('#4a392a', '#7a5230')), ringMat = std(pick('#29292b', '#3a3a40'), { metalness: 0.6 }), crateMat = std(pick('#5b4935', '#a07a48')), hayMat = std(pick('#84754a', '#d8b85a'), { roughness: 1 });
  const props: Array<[string, number, number]> = [
    ['barrel', -9.5, 69.5], ['barrel', -8.7, 70.3], ['crate', -15, 70], ['crate', -15, 71.2], ['hay', 15.5, 70.5],
    ['barrel', 9.6, 86.5], ['crate', 15.2, 87], ['hay', -15.5, 86.5], ['barrel', -4.6, 83.6], ['crate', -8.8, 83.4],
    ['barrel', 10.2, 82.2], ['hay', 3, 99],
  ];
  for (const [kind, px, pz] of props) {
    const y = height(px, pz);
    if (kind === 'barrel') {
      mesh(new THREE.CylinderGeometry(0.42, 0.42, 1.0, 10), barrelMat, px, y + 0.5, pz, scene);
      for (const ry of [0.18, 0.82]) mesh(new THREE.CylinderGeometry(0.44, 0.44, 0.07, 10), ringMat, px, y + ry, pz, scene);
      addCircle(px, pz, 0.45);
    } else if (kind === 'crate') {
      const c = mesh(new THREE.BoxGeometry(0.95, 0.95, 0.95), crateMat, px, y + 0.47, pz, scene);
      c.rotation.y = px * 0.7;
      addCircle(px, pz, 0.6);
    } else {
      const h = mesh(new THREE.CylinderGeometry(0.6, 0.6, 1.3, 10), hayMat, px, y + 0.6, pz, scene);
      h.rotation.z = Math.PI / 2;
      addCircle(px, pz, 0.75);
    }
  }
  // Fences around the edge of the village (with gaps for the roads)
  const fenceMat = std(pick('#43392f', '#8b6a44'));
  const fb = batch(); // grim look: the whole fence is one mesh, and it is falling apart
  for (let a = 0; a < Math.PI * 2; a += 0.14) {
    const gapN = Math.abs(a - Math.PI * 1.5) < 0.25, gapS = Math.abs(a - Math.PI * 0.5) < 0.25;
    if (gapN || gapS) continue;
    const r = 23;
    const fx = VILLAGE.x + Math.cos(a) * r, fz = VILLAGE.z + Math.sin(a) * r;
    const fy = height(fx, fz);
    if (fy < 0) continue;
    if (GRIM) {
      const d1 = lr(), d2 = lr(), d3 = lr();
      shade(fx, fz, 1.8, 0.2);
      if (d1 < 0.1) continue; // a stretch has rotted away
      fb.box(0.16, 1.2 - d2 * 0.25, 0.16, fenceMat, fx, fy + 0.5, fz, (d2 - 0.5) * 0.3, -a, (d3 - 0.5) * 0.3);
      if (d1 > 0.22) fb.box(0.08, 0.1, r * 0.145, fenceMat, fx, fy + 0.8, fz, (d3 - 0.5) * 0.12, -a, 0);
      if (d1 < 0.85) fb.box(0.08, 0.1, r * 0.145, fenceMat, fx, fy + 0.45, fz, (d2 - 0.5) * 0.1, -a, 0);
      else fb.box(0.08, 0.1, r * 0.13, fenceMat, fx, fy + 0.2, fz, 0.32, -a, 0); // a rail hanging by one end
      continue;
    }
    mesh(new THREE.BoxGeometry(0.14, 1.1, 0.14), fenceMat, fx, fy + 0.55, fz, scene);
    const rail = mesh(new THREE.BoxGeometry(0.08, 0.1, r * 0.145), fenceMat, fx, fy + 0.8, fz, scene);
    rail.rotation.y = -a;
    const rail2 = mesh(new THREE.BoxGeometry(0.08, 0.1, r * 0.145), fenceMat, fx, fy + 0.45, fz, scene);
    rail2.rotation.y = -a;
  }
  if (GRIM) fb.build(scene);

  // Signpost north of the village
  const sign = new THREE.Group();
  sign.position.set(2.5, height(2.5, 58), 58);
  mesh(new THREE.BoxGeometry(0.15, 2, 0.15), std(pick('#2b221b', '#5e3d20')), 0, 1, 0, sign);
  mesh(new THREE.BoxGeometry(1.4, 0.4, 0.08), std(pick('#4f4033', '#a0703c')), 0.4, 1.7, 0, sign);
  scene.add(sign);

  // ---------- Arena standing stones ----------
  const runeMat = new THREE.MeshStandardMaterial({ color: pick('#3a3a40', '#5a5a66'), emissive: pick('#ff5a14', '#ff7a1a'), emissiveIntensity: pick(0.9, 0.4), flatShading: true });
  const pillarMat = std(pick('#3d3c42', '#6e6a70'));
  for (let i = 0; i < 12; i++) {
    const a = (i / 12) * Math.PI * 2;
    if (Math.abs(Math.sin(a)) < 0.01 && Math.cos(a) < 0) continue;
    if (Math.abs(a - Math.PI / 2) < 0.4) continue; // entrance (south side)
    const x = ARENA.x + Math.cos(a) * (ARENA.r - 1.5), z = ARENA.z + Math.sin(a) * (ARENA.r - 1.5);
    const p = mesh(new THREE.BoxGeometry(1.2, 4 + (i % 3), 1), pillarMat, x, 0.4 + 2, z, scene);
    p.rotation.y = -a;
    mesh(new THREE.BoxGeometry(0.3, 0.8, 0.05), runeMat, x - Math.cos(a) * 0.52, 2.8, z - Math.sin(a) * 0.52, scene).rotation.y = -a + Math.PI / 2;
    addCircle(x, z, 0.8);
  }
  const ring = new THREE.Mesh(new THREE.RingGeometry(ARENA.r - 6, ARENA.r - 5.6, 48).rotateX(-Math.PI / 2), runeMat);
  ring.position.set(ARENA.x, 0.43, ARENA.z);
  scene.add(ring);

  // ---------- Grim look: worn stone, puddles, light pools, mist, ash and a landmark silhouette in every area ----------
  const glow = { pools: null as THREE.InstancedMesh | null, mist: null as THREE.MeshBasicMaterial | null, nPools: 0 };
  const poolAt: Array<[number, number, number]> = [];
  if (GRIM) {
    bridgeGrim();
    const LM = batch(); // every landmark shape below is baked into a handful of meshes (one per material)
    const bone = std('#a89f8b'), mudM = std('#2e2924');
    const okGround = (x: number, z: number) => { const h = height(x, z); return h > WATER_Y + 0.1 && h < 2.6; };
    // worn flagstones: around the well, before the stall and the forge, on every doorstep, and over the boss arena
    const slabs = new THREE.InstancedMesh(new THREE.BoxGeometry(1, 0.1, 1), std('#ffffff', { roughness: 0.9 }), 900);
    slabs.receiveShadow = true; slabs.count = 0;
    const slab = (x: number, z: number, w: number, d: number, y: number, cA: string, cB: string) => {
      Q.setFromEuler(E.set((lr() - 0.5) * 0.03, (lr() - 0.5) * 0.35, (lr() - 0.5) * 0.03));
      M.compose(V.set(x, y + 0.01 + lr() * 0.025, z), Q, S.set(w, 1, d));
      slabs.setMatrixAt(slabs.count, M);
      slabs.setColorAt(slabs.count, new THREE.Color(cA).lerp(new THREE.Color(cB), lr()));
      slabs.count++;
    };
    for (let r = 1.9; r < 6.2; r += 0.95) {
      const n = Math.round((r * Math.PI * 2) / 1.0);
      for (let i = 0; i < n; i++) {
        if (lr() < (r - 2.2) / 5) continue; // the paving wears away toward the edge
        const a = (i / n) * Math.PI * 2 + r;
        slab(VILLAGE.x + Math.cos(a) * r, VILLAGE.z + Math.sin(a) * r, 0.6 + lr() * 0.45, 0.6 + lr() * 0.4, 0.2, '#4e4a44', '#69645b');
      }
    }
    for (const [sx, sz, w, d] of [[-6.5, 83.6, 4.4, 1.8], [7.2, 85.3, 4.4, 1.8]] as Array<[number, number, number, number]>)
      for (let i = -w / 2; i < w / 2; i += 0.95) for (let j = -d / 2; j < d / 2; j += 0.95) if (lr() > 0.18) slab(sx + i + 0.45, sz + j + 0.45, 0.82, 0.82, 0.2, '#504c46', '#706a60');
    for (const [hx, hz, s] of [[-12, 66, 1], [12, 66, 1], [-12, 90, -1], [12, 90, -1]]) for (let k = 0; k < 4; k++) if (k < 2 || lr() > 0.35) slab(hx + (lr() - 0.5) * 0.4, hz + s * (2.8 + k * 0.95), 1.1 - k * 0.1, 0.8, 0.2, '#4f4b45', '#6c675e');
    for (let x = -ARENA.r; x <= ARENA.r; x += 1.85) for (let z = -ARENA.r; z <= ARENA.r; z += 1.85) {
      const d = Math.hypot(x, z);
      if (d > ARENA.r - 3 || (d > 13.2 && d < 15.2) || lr() < 0.1) continue; // keep the rune ring clear; some slabs are gone
      slab(ARENA.x + x + (lr() - 0.5) * 0.15, ARENA.z + z + (lr() - 0.5) * 0.15, 1.72, 1.72, 0.4, '#4d4c4a', '#69675f');
    }
    scene.add(slabs);

    // puddles: small dark mirrors in the ruts of the roads and the village square
    const puddles = new THREE.InstancedMesh(new THREE.CircleGeometry(1, 10).rotateX(-Math.PI / 2),
      new THREE.MeshStandardMaterial({ color: '#283037', roughness: 0.14, metalness: 0.1, envMapIntensity: 1.1, polygonOffset: true, polygonOffsetFactor: -2 }), 60);
    puddles.receiveShadow = true; puddles.count = 0;
    for (let i = 0; i < 600 && puddles.count < 60; i++) {
      const village = i % 3 === 0;
      let x: number, z: number;
      if (village) { const a = lr() * Math.PI * 2, r = 6 + lr() * 9; x = VILLAGE.x + Math.cos(a) * r; z = VILLAGE.z + Math.sin(a) * r; }
      else { z = -70 + lr() * 136; x = pathX(z) + (lr() - 0.5) * 2.6; }
      const h = height(x, z);
      if (h < WATER_Y + 0.4 || onBridge(x, z) || Math.abs(z - riverZ(x)) < 9) continue;
      put(puddles, x, h + 0.03, z, 0.3 + lr() * 0.55, 1, 0.2 + lr() * 0.3, lr() * 6);
    }
    scene.add(puddles);

    // a graveyard of leaning markers around the Mossy Crypt's mouth (the entrance stands near (-58, 50) and faces the village)
    const grave = (x: number, z: number, kind: number) => {
      const y = height(x, z), ry = lr() * 0.8 - 0.4, lean = (lr() - 0.5) * 0.5, lean2 = (lr() - 0.5) * 0.3;
      LM.box(1.0, 0.22, 1.9, mudM, x, y + 0.05, z + 0.9, 0, ry, 0); // the grave mound
      if (kind === 0) { LM.box(0.7, 1.05, 0.16, lr() < 0.5 ? G.stone : G.stoneDark, x, y + 0.45, z, lean, ry, lean2); LM.box(0.5, 0.18, 0.18, G.stoneDark, x, y + 1.0, z, lean, ry, lean2); }
      else if (kind === 1) { LM.box(0.13, 1.45, 0.13, G.beam, x, y + 0.6, z, lean, ry, lean2); LM.box(0.75, 0.12, 0.12, G.beam, x, y + 0.95, z, lean, ry, lean2); }
      else LM.add(new THREE.CylinderGeometry(0.35, 0.42, 0.9, 5), G.stoneDark, x, y + 0.4, z, lean, ry, lean2);
    };
    for (let i = 0, n = 0; i < 200 && n < 16; i++) {
      const a = lr() * Math.PI * 2, r = 5 + lr() * 8;
      const x = -58 + Math.cos(a) * r, z = 50 + Math.sin(a) * r;
      if (Math.cos(a - 1.12) > 0.55 || !okGround(x, z)) continue; // leave the way in (toward the village) open
      grave(x, z, n % 3); addCircle(x, z, 0.45); n++;
    }
    // a sagging graveyard wall and a crooked lych post
    for (let i = 0; i < 9; i++) {
      const a = 2.3 + i * 0.22, x = -58 + Math.cos(a) * 14, z = 50 + Math.sin(a) * 14;
      if (!okGround(x, z) || i === 4) continue;
      const hgt = 0.5 + lr() * 0.7;
      LM.box(0.55, hgt, 3.0, i % 2 ? G.stone : G.stoneDark, x, height(x, z) + hgt / 2, z, (lr() - 0.5) * 0.1, -a, 0);
      addCircle(x, z, 1.2);
    }

    // the road: a broken cart in the ditch, wayside crosses, and an iron gibbet past the bridge
    const cart = (x: number, z: number, ry: number) => {
      const y = height(x, z);
      const c = Math.cos(ry), s = Math.sin(ry), at = (lx: number, lz: number): [number, number] => [x + lx * c + lz * s, z - lx * s + lz * c];
      let [px, pz] = at(0, 0);
      LM.box(2.4, 0.16, 1.3, G.plank, px, y + 0.55, pz, 0.05, ry, 0.22);
      for (const sd of [-1, 1]) { [px, pz] = at(0, sd * 0.62); LM.box(2.4, 0.45, 0.1, G.plankDark, px, y + 0.8, pz, 0.05, ry, 0.22); }
      [px, pz] = at(-0.5, 0.75); LM.add(new THREE.CylinderGeometry(0.55, 0.55, 0.12, 8).rotateX(Math.PI / 2), G.beam, px, y + 0.55, pz, 0, ry, 0);
      [px, pz] = at(0.9, -0.9); LM.add(new THREE.CylinderGeometry(0.55, 0.55, 0.12, 8), G.beam, px, y + 0.07, pz, 0, ry, 0); // the broken wheel lies flat
      [px, pz] = at(2.1, 0); LM.box(1.9, 0.1, 0.1, G.beam, px, y + 0.15, pz, 0, ry, 0.1);
      LM.box(0.7, 0.5, 0.6, G.canvas, px - 1.6 * c, y + 0.85, pz + 1.6 * s, 0, ry + 0.4, 0.2);
      addCircle(x, z, 1.4);
    };
    cart(pathX(42) - 5.2, 42, 0.5);
    cart(pathX(-24) + 5.5, -24, 2.4);
    for (const [z, side] of [[48, 1], [50.5, 1], [-50, -1]] as Array<[number, number]>) {
      const x = pathX(z) + side * 4.2, y = height(x, z), lean = (lr() - 0.5) * 0.4;
      LM.box(0.14, 1.6, 0.14, G.beam, x, y + 0.7, z, lean, 0, lean * 0.5); LM.box(0.8, 0.12, 0.12, G.beam, x, y + 1.05, z, lean, 0, lean * 0.5);
      LM.add(new THREE.DodecahedronGeometry(0.35, 0), G.stoneDark, x + 0.3, y + 0.15, z + 0.2);
    }
    {
      const z = 4, x = pathX(z) + 4.6, y = height(x, z);
      LM.box(0.3, 5.2, 0.3, G.beam, x, y + 2.5, z); LM.box(1.9, 0.24, 0.24, G.beam, x - 0.85, y + 4.9, z); LM.box(0.14, 1.2, 0.14, G.beam, x - 0.4, y + 4.4, z, 0, 0, 0.8);
      LM.box(0.04, 0.9, 0.04, G.iron, x - 1.6, y + 4.4, z);
      for (let i = 0; i < 8; i++) { const a = (i / 8) * Math.PI * 2; LM.box(0.05, 1.5, 0.05, G.iron, x - 1.6 + Math.cos(a) * 0.38, y + 3.15, z + Math.sin(a) * 0.38); }
      for (const yy of [2.4, 3.9]) LM.add(new THREE.TorusGeometry(0.38, 0.04, 4, 10).rotateX(Math.PI / 2), G.iron, x - 1.6, y + yy, z);
      LM.add(new THREE.IcosahedronGeometry(0.16, 0), bone, x - 1.55, y + 2.6, z + 0.05);
      addCircle(x, z, 0.4);
    }

    // the meadows: a ruined field wall and a scarecrow at the edge of each slime field
    for (const [mx, mz, a0] of [[-34, 46, 3.6], [34, 48, 5.6]]) {
      for (let i = 0; i < 10; i++) {
        const a = a0 + i * 0.13, x = mx + Math.cos(a) * 15, z = mz + Math.sin(a) * 15;
        if (!okGround(x, z) || (i > 3 && i < 6)) continue;
        const hgt = 0.35 + lr() * (i % 3 === 0 ? 1.3 : 0.6), y = height(x, z);
        LM.box(0.7, hgt, 1.85, i % 2 ? G.stone : G.stoneDark, x, y + hgt / 2 - 0.05, z, (lr() - 0.5) * 0.08, -a, (lr() - 0.5) * 0.08);
        if (lr() < 0.5) LM.add(new THREE.DodecahedronGeometry(0.3, 0), G.stoneDark, x + (lr() - 0.5) * 2, y + 0.1, z + (lr() - 0.5) * 2);
        addCircle(x, z, 0.9);
      }
      const sx = mx + Math.cos(a0 + 0.65) * 11, sz = mz + Math.sin(a0 + 0.65) * 11, y = height(sx, sz);
      LM.box(0.13, 2.9, 0.13, G.beam, sx, y + 1.35, sz, 0.12, 0, 0.1);
      LM.box(1.8, 0.11, 0.11, G.beam, sx + 0.18, y + 2.2, sz - 0.25, 0.12, 0.3, 0.1);
      LM.add(new THREE.IcosahedronGeometry(0.3, 0), G.canvas, sx + 0.27, y + 2.75, sz - 0.33);
      LM.box(0.8, 1.1, 0.25, G.oxblood, sx + 0.18, y + 1.75, sz - 0.25, 0.12, 0.3, 0.1);
      LM.box(0.3, 0.9, 0.08, G.canvas, sx + 0.95, y + 1.8, sz - 0.05, 0.1, 0.3, 0.3);
      addCircle(sx, sz, 0.3);
    }

    // the spider woods: pale egg sacs, bones and torn webs between the trees
    const webTex = (() => {
      const cv = document.createElement('canvas'); cv.width = cv.height = 128;
      const x = cv.getContext('2d')!; x.strokeStyle = 'rgba(225,225,215,0.9)'; x.lineWidth = 1.4;
      for (let i = 0; i < 9; i++) { const a = (i / 9) * Math.PI * 2; x.beginPath(); x.moveTo(64, 64); x.lineTo(64 + Math.cos(a) * 64, 64 + Math.sin(a) * 64); x.stroke(); }
      for (let r = 8; r < 62; r += 7) { x.beginPath(); for (let i = 0; i <= 9; i++) { const a = (i / 9) * Math.PI * 2, rr = r * (0.9 + ((i * 7) % 3) * 0.06); i ? x.lineTo(64 + Math.cos(a) * rr, 64 + Math.sin(a) * rr) : x.moveTo(64 + Math.cos(a) * rr, 64 + Math.sin(a) * rr); } x.stroke(); }
      const t = new THREE.CanvasTexture(cv); t.colorSpace = THREE.SRGBColorSpace; return t;
    })();
    const webMat = new THREE.MeshBasicMaterial({ map: webTex, transparent: true, alphaTest: 0.3, side: THREE.DoubleSide, color: '#8d8c86' });
    const sacMat = std('#9a9584', { roughness: 0.5 });
    for (const [wx, wz] of [[-62, -4], [62, 30]]) {
      for (let k = 0; k < 7; k++) {
        const a = lr() * Math.PI * 2, r = 4 + lr() * 8, x = wx + Math.cos(a) * r, z = wz + Math.sin(a) * r;
        if (!okGround(x, z)) continue;
        const y = height(x, z);
        for (let j = 0; j < 4; j++) LM.add(new THREE.IcosahedronGeometry(0.22 + lr() * 0.22, 0), sacMat, x + (lr() - 0.5) * 1.2, y + 0.18, z + (lr() - 0.5) * 1.2);
        if (k % 2) { LM.box(0.7, 0.08, 0.08, bone, x + 1.2, y + 0.05, z, 0, lr() * 3, 0); LM.add(new THREE.IcosahedronGeometry(0.15, 0), bone, x + 1.5, y + 0.12, z + 0.3); }
      }
      for (let k = 0; k < 4; k++) {
        const a = lr() * Math.PI * 2, r = 9 + lr() * 4, x = wx + Math.cos(a) * r, z = wz + Math.sin(a) * r;
        if (!okGround(x, z)) continue;
        const w = new THREE.Mesh(new THREE.PlaneGeometry(3.4, 3.4), webMat);
        w.position.set(x, height(x, z) + 2.1, z); w.rotation.set((lr() - 0.5) * 0.4, a + Math.PI / 2, (lr() - 0.5) * 0.4);
        scene.add(w);
      }
    }

    // the war camp (Malgrath's camp centre is about (-78, 58), see MALGRATH_CAMP in main.ts): skulls on pikes around it
    for (let i = 0; i < 7; i++) {
      const a = 0.4 + i * 0.75, x = -78 + Math.cos(a) * 11, z = 58 + Math.sin(a) * 11;
      if (!okGround(x, z)) continue;
      const y = height(x, z), lean = (lr() - 0.5) * 0.3;
      LM.box(0.11, 2.8, 0.11, G.beam, x, y + 1.3, z, lean, 0, lean);
      LM.add(new THREE.IcosahedronGeometry(0.2, 0), bone, x + Math.sin(lean) * 1.3, y + 2.75, z - Math.sin(lean) * 1.3);
      addCircle(x, z, 0.25);
    }

    // a fallen pillar in the arena, and the lanterns at both ends of the bridge
    LM.box(1.2, 1.0, 4.4, std('#3d3c42'), ARENA.x - 11, 0.85, ARENA.z - 6, 0.1, 0.7, 1.5);
    for (const [lx, lz] of [[3.2, 9.6], [-3.2, 30.4]]) {
      const y = height(lx, lz);
      LM.box(0.16, 2.6, 0.16, G.beam, lx, y + 1.3, lz);
      LM.box(0.6, 0.1, 0.1, G.beam, lx - Math.sign(lx) * 0.25, y + 2.55, lz);
      LM.box(0.34, 0.4, 0.34, lampMat, lx - Math.sign(lx) * 0.5, y + 2.2, lz);
      LM.add(new THREE.ConeGeometry(0.34, 0.26, 4).rotateY(Math.PI / 4), G.iron, lx - Math.sign(lx) * 0.5, y + 2.52, lz);
      addCircle(lx, lz, 0.25);
      poolAt.push([lx - Math.sign(lx) * 0.5, lz, 3.6]);
    }
    LM.build(scene);

    // reeds along the dark river banks
    const reeds = new THREE.InstancedMesh(tuftGeo, windy(std('#ffffff', { roughness: 1, vertexColors: true }), 0.18), 900);
    reeds.count = 0;
    for (let i = 0; i < 20000 && reeds.count < 900; i++) {
      const x = (lr() - 0.5) * 200, z = riverZ(x) + (lr() - 0.5) * 16, h = height(x, z);
      if (h < WATER_Y - 0.15 || h > WATER_Y + 0.7 || onBridge(x, z) || Math.abs(x) < 3.5) continue;
      for (let k = 0; k < 3; k++) put(reeds, x + (lr() - 0.5) * 0.5, h - 0.1, z + (lr() - 0.5) * 0.5, 0.9, 1.6 + lr() * 1.2, 0.9, lr() * 6, new THREE.Color().setHSL(0.13 + lr() * 0.05, 0.2, 0.05 + lr() * 0.05));
    }
    scene.add(reeds);

    // warm light pools under every lantern and window: flat additive glows on the ground (no real lights, no extra pass)
    for (const [lx, lz] of lamps) poolAt.push([lx, lz, 3.4]);
    for (const [hx, hz, fs] of [[-12, 66, 1], [12, 66, 1], [-12, 90, -1], [12, 90, -1]]) {
      for (const sx of [-1, 1]) { poolAt.push([hx + sx * 1.62 * fs, hz + 3.1 * fs, 1.9]); poolAt.push([hx + sx * 3.4, hz + 0.2 * fs, 1.6]); }
    }
    poolAt.push([7 + 1.4, 83.5 + 1.6, 3.2]); // the forge mouth
    const pc = document.createElement('canvas'); pc.width = pc.height = 64;
    const px = pc.getContext('2d')!, gr = px.createRadialGradient(32, 32, 0, 32, 32, 32);
    gr.addColorStop(0, 'rgba(255,255,255,1)'); gr.addColorStop(0.35, 'rgba(255,255,255,0.55)'); gr.addColorStop(1, 'rgba(255,255,255,0)');
    px.fillStyle = gr; px.fillRect(0, 0, 64, 64);
    const poolTex = new THREE.CanvasTexture(pc);
    glow.pools = new THREE.InstancedMesh(new THREE.PlaneGeometry(2, 2).rotateX(-Math.PI / 2),
      new THREE.MeshBasicMaterial({ map: poolTex, color: '#ff8a3a', transparent: true, opacity: 0.3, blending: THREE.AdditiveBlending, depthWrite: false, fog: false, polygonOffset: true, polygonOffsetFactor: -4 }), 48);
    glow.pools.count = 0; glow.pools.renderOrder = 2;
    scene.add(glow.pools);

    // low mist lying on the river and in the hollows
    const mc = document.createElement('canvas'); mc.width = mc.height = 64;
    const mx2 = mc.getContext('2d')!, mg = mx2.createRadialGradient(32, 32, 0, 32, 32, 32);
    mg.addColorStop(0, 'rgba(255,255,255,0.9)'); mg.addColorStop(0.5, 'rgba(255,255,255,0.45)'); mg.addColorStop(1, 'rgba(255,255,255,0)');
    mx2.fillStyle = mg; mx2.fillRect(0, 0, 64, 64);
    glow.mist = new THREE.MeshBasicMaterial({ map: new THREE.CanvasTexture(mc), color: '#8a8f94', transparent: true, opacity: 0.3, depthWrite: false });
    const mist = new THREE.InstancedMesh(new THREE.PlaneGeometry(1, 1).rotateX(-Math.PI / 2), glow.mist, 40);
    mist.count = 0; mist.renderOrder = 1;
    for (let x = -100; x <= 100; x += 9) if (Math.abs(x) > 7) put(mist, x + (lr() - 0.5) * 4, WATER_Y + 0.5, riverZ(x) + (lr() - 0.5) * 3, 11 + lr() * 6, 1, 7 + lr() * 3, lr() * 0.4);
    for (let i = 0; i < 4000 && mist.count < 40; i++) {
      const x = (lr() - 0.5) * 200, z = (lr() - 0.5) * 200, h = height(x, z);
      if (h > -0.1 || h < WATER_Y + 0.2 || Math.abs(z - riverZ(x)) < 10 || Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 26) continue;
      put(mist, x, h + 0.6, z, 9 + lr() * 6, 1, 9 + lr() * 6, lr() * 6);
    }
    scene.add(mist);

    // drifting ash around the hero: one point cloud, moved entirely in the vertex shader
    const AN = matchMedia('(pointer: coarse)').matches ? 220 : 380, ap = new Float32Array(AN * 3);
    for (let i = 0; i < AN * 3; i++) ap[i] = lr();
    const ashGeo = new THREE.BufferGeometry(); ashGeo.setAttribute('position', new THREE.BufferAttribute(ap, 3));
    const ashMat = new THREE.PointsMaterial({ color: '#a7a29a', size: 2.2, sizeAttenuation: false, transparent: true, opacity: 0.55, depthWrite: false });
    ashMat.onBeforeCompile = (s) => {
      s.uniforms.uTime = timeU; s.uniforms.uSeeP = seeP;
      s.vertexShader = 'uniform float uTime;\nuniform vec3 uSeeP;\n' + s.vertexShader.replace('#include <begin_vertex>', `#include <begin_vertex>
        vec3 box = vec3(44.0, 14.0, 44.0);
        vec3 q = position * box + vec3(uTime * 0.9, -uTime * 0.55, uTime * 0.35) + vec3(sin(uTime * 0.7 + position.y * 20.0) * 0.6, 0.0, cos(uTime * 0.5 + position.x * 20.0) * 0.6);
        transformed = mod(q - uSeeP, box) + uSeeP - box * vec3(0.5, 0.0, 0.5) - vec3(0.0, 1.0, 0.0);`);
    };
    const ashPts = new THREE.Points(ashGeo, ashMat);
    ashPts.frustumCulled = false;
    scene.add(ashPts);
  }
  const tmpMist = new THREE.Color();
  const addPool = (x: number, z: number, r: number) => {
    const p = glow.pools;
    if (!p || p.count >= 48) return;
    put(p, x, height(x, z) + 0.12, z, r, 1, r, 0);
  };
  for (const [x, z, r] of poolAt) addPool(x, z, r);

  // ---------- Clouds ----------
  const clouds = new THREE.Group();
  const cloudMat = new THREE.MeshStandardMaterial({ color: '#ffffff', flatShading: true, transparent: true, opacity: pick(0.8, 0.9) });
  const cloudDay = new THREE.Color(pick('#565b63', '#ffffff')); // grim look: a low, heavy overcast
  for (let i = 0; i < 18; i++) {
    const cg = new THREE.Group();
    for (let k = 0; k < 4; k++) {
      const s = 2 + rand() * 3;
      const m = new THREE.Mesh(new THREE.IcosahedronGeometry(s, 0), cloudMat);
      m.position.set(k * 3 - 4, rand() * 1.5, rand() * 3);
      m.scale.y = pick(0.3, 0.55);
      if (GRIM) m.scale.x = m.scale.z = 1.7;
      cg.add(m);
    }
    cg.position.set((rand() - 0.5) * 260, 38 + rand() * 12, (rand() - 0.5) * 260);
    clouds.add(cg);
  }
  scene.add(clouds);

  // ---------- Stars ----------
  const starGeo = new THREE.BufferGeometry();
  const sp: number[] = [];
  for (let i = 0; i < 700; i++) {
    const t = rand() * Math.PI * 2, u = rand() * 0.9 + 0.1;
    const r = 400;
    sp.push(Math.cos(t) * Math.sqrt(1 - u * u) * r, u * r, Math.sin(t) * Math.sqrt(1 - u * u) * r);
  }
  starGeo.setAttribute('position', new THREE.Float32BufferAttribute(sp, 3));
  const starMat = new THREE.PointsMaterial({ color: '#ffffff', size: 1.6, sizeAttenuation: false, transparent: true, opacity: 0, fog: false });
  const stars = new THREE.Points(starGeo, starMat);
  scene.add(stars);

  // ---------- Minimap picture ----------
  const minimap = document.createElement('canvas');
  minimap.width = minimap.height = 120;
  const mctx = minimap.getContext('2d')!;
  const img = mctx.createImageData(120, 120);
  for (let j = 0; j < 120; j++) for (let i = 0; i < 120; i++) {
    const x = (i / 120 - 0.5) * SIZE, z = (j / 120 - 0.5) * SIZE;
    const h = height(x, z);
    let col: [number, number, number];
    if (GRIM) {
      // an old parchment map: ink-dark water, bone paths, dull moss ground
      if (h < WATER_Y) col = [38, 58, 70];
      else if (h > 3) col = h > 13 ? [150, 152, 156] : [74, 71, 68];
      else if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r) col = [112, 106, 98];
      else if (pathDist(x, z) < 2) col = [176, 158, 124];
      else if (fbm(x * 0.03 + 50, z * 0.03) > 0.55) col = [62, 66, 50];
      else col = [98, 94, 66];
    } else if (h < WATER_Y) col = [60, 130, 210];
    else if (h > 3) col = h > 13 ? [235, 235, 240] : [120, 112, 104];
    else if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r) col = [150, 145, 135];
    else if (pathDist(x, z) < 2) col = [190, 150, 100];
    else if (fbm(x * 0.03 + 50, z * 0.03) > 0.55) col = [50, 110, 50];
    else col = [90, 160, 70];
    const o = (j * 120 + i) * 4;
    img.data.set([...col, 255], o);
  }
  mctx.putImageData(img, 0, 0);

  return {
    minimap,
    update(t: number) {
      timeU.value = t;
      clouds.children.forEach((cg, i) => {
        cg.position.x += 0.02 * (1 + (i % 3) * 0.3);
        if (cg.position.x > 140) cg.position.x = -140;
      });
      waterMat.opacity = waterOpacity + Math.sin(t * 0.8) * 0.03;
    },
    /** Where the hero and camera are, so trees in between turn see-through. */
    setSeeThrough(hero: THREE.Vector3, cam: THREE.Vector3) {
      seeP.value.copy(hero);
      seeC.value.copy(cam);
    },
    addPool,
    setWet(w: number) {
      terrainMat.roughness = 0.96 - w * 0.42;
      terrainMat.envMapIntensity = 0.35 + w * 0.9;
      terrainMat.color.setScalar(1 - w * 0.22);
      cloudMat.color.multiplyScalar(1 - w * 0.55);
    },
    setNight(n: number, fog?: THREE.Color) {
      // grim look: windows and lanterns burn all day in the gloom (the only warm colour in the village)
      windowMat.emissiveIntensity = pick(0.75, 0.1) + n * pick(1.5, 1.6);
      lampMat.emissiveIntensity = pick(1.1, 0.2) + n * pick(2.2, 2.5);
      starMat.opacity = n * pick(0.4, 1);
      cloudMat.color.copy(cloudDay).multiplyScalar(1 - n * pick(0.75, 0.65));
      glintU.value = 0.3 - n * 0.18;
      if (glow.pools) (glow.pools.material as THREE.MeshBasicMaterial).opacity = 0.12 + n * 0.42;
      if (glow.mist) { if (fog) glow.mist.color.copy(fog).lerp(tmpMist.set('#c9ccd0'), 0.35 * (1 - n)); glow.mist.opacity = 0.32 - n * 0.12; }
    },
  };
}
