// The 3D world: terrain, water, trees, rocks, grass, the village and the arena.
import * as THREE from 'three';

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
  setNight(n: number): void;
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
  for (let j = 0; j < N; j++) for (let i = 0; i < N; i++) {
    const u = i / N, v = j / N;
    let k = 0.88 + big(u, v) * 0.08 + mid(u, v) * 0.08;
    if (r() < 0.04) k -= 0.12; else if (r() < 0.03) k += 0.08;
    const o = (j * N + i) * 4, b = Math.max(0, Math.min(255, Math.round(k * 255)));
    img.data[o] = b; img.data[o + 1] = b; img.data[o + 2] = b; img.data[o + 3] = 255;
  }
  x.putImageData(img, 0, 0);
  const tex = new THREE.CanvasTexture(cv);
  tex.wrapS = tex.wrapT = THREE.RepeatWrapping;
  tex.repeat.set(SIZE / 6, SIZE / 6);
  tex.colorSpace = THREE.SRGBColorSpace;
  tex.anisotropy = 4;
  return tex;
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
  const grassDark = new THREE.Color('#3f7a2e'), grassMid = new THREE.Color('#5f9e3b'), grassSun = new THREE.Color('#93c255');
  const forest = new THREE.Color('#2e5a26'), meadow = new THREE.Color('#b3a84c'), clay = new THREE.Color('#7d6545');
  const dirtA = new THREE.Color('#8a6a45'), dirtB = new THREE.Color('#a5835a');
  const rockA = new THREE.Color('#6f6860'), rockB = new THREE.Color('#8b847b');
  const sand = new THREE.Color('#c9b384'), snow = new THREE.Color('#e9ecf2');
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
    // dirt paths with soft edges
    const pd = pathDist(x, z);
    if (pd < 2.1) c.lerp(t.copy(dirtA).lerp(dirtB, n2), Math.min(1, (2.1 - pd) / 0.7));
    // sand by the water
    if (y < WATER_Y + 0.6) c.lerp(sand, Math.min(1, (WATER_Y + 0.6 - y) / 0.4));
    // stone arena floor
    if (arenaD < ARENA.r) c.lerp(t.copy(rockA).lerp(rockB, n2), Math.min(1, (ARENA.r - arenaD) / 2));
    // rock on slopes and heights, snow on peaks
    const rock = Math.max(Math.min(1, (steep - 0.18) * 4), Math.min(1, (y - 3) / 2));
    if (rock > 0) c.lerp(t.copy(rockA).lerp(rockB, n), rock);
    if (y > 12) c.lerp(snow, Math.min(1, (y - 12) / 2));
    // fake ambient occlusion: darker in valleys and at the foot of slopes
    c.multiplyScalar(0.86 + 0.14 * Math.min(1, Math.max(0, (y + 1.5) / 4)) - steep * 0.08);
    colors.set([c.r, c.g, c.b], i * 3);
  }
  geo.setAttribute('color', new THREE.BufferAttribute(colors, 3));
  const terrain = new THREE.Mesh(geo, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.96, map: groundDetail(), envMapIntensity: 0.35 }));
  terrain.receiveShadow = true;
  scene.add(terrain);

  // ---------- Water ----------
  const waterMat = new THREE.MeshStandardMaterial({ color: '#155f82', transparent: true, opacity: 0.9, roughness: 0.22, metalness: 0.05, envMapIntensity: 0.22 });
  waterMat.onBeforeCompile = (sh) => {
    sh.uniforms.uTime = timeU;
    sh.vertexShader = 'uniform float uTime;\n' + sh.vertexShader.replace('#include <begin_vertex>', `#include <begin_vertex>
      transformed.z += sin(position.x * 0.35 + uTime * 1.3) * 0.09 + cos(position.y * 0.3 + uTime * 1.1) * 0.09;`);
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
  const trunks = new THREE.InstancedMesh(trunkGeo, windy(std('#6b4a2b'), 0), MAXT);
  const pineLo = new THREE.InstancedMesh(pineGeo, windy(std('#ffffff'), 0.04), MAXT);
  const pineHi = new THREE.InstancedMesh(pineGeo, windy(std('#ffffff'), 0.06), MAXT);
  const rounds = new THREE.InstancedMesh(roundGeo, windy(std('#ffffff'), 0.08), MAXT * 3);
  const pineTop = new THREE.InstancedMesh(pineGeo, windy(std('#ffffff'), 0.08), MAXT);
  for (const m of [trunks, pineLo, pineHi, rounds, pineTop]) { m.castShadow = true; m.receiveShadow = true; m.count = 0; }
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
  for (let i = 0; i < 6000 && trunks.count < MAXT; i++) {
    const x = (rand() - 0.5) * 220, z = (rand() - 0.5) * 220;
    const dense = fbm(x * 0.03 + 50, z * 0.03) > 0.55;
    if (rand() > (dense ? 0.9 : 0.12) || !treeOK(x, z)) continue;
    const y = height(x, z) - 0.1;
    const s = 0.8 + rand() * 0.7;
    const ry = rand() * Math.PI * 2;
    put(trunks, x, y, z, s, s, s, ry);
    const tint = new THREE.Color().setHSL(0.27 + rand() * 0.08, 0.5, 0.25 + rand() * 0.1);
    if (rand() < 0.55) {
      put(pineLo, x, y + 1.0 * s, z, 1.4 * s, 1.3 * s, 1.4 * s, ry, tint);
      put(pineHi, x, y + 2.3 * s, z, 1.05 * s, 1.0 * s, 1.05 * s, ry + 0.5, tint.clone().offsetHSL(0, 0, 0.04));
      put(pineTop, x, y + 3.4 * s, z, 0.7 * s, 0.85 * s, 0.7 * s, ry + 1, tint.clone().offsetHSL(0, 0, 0.08));
    } else {
      // Round trees come in seasons: green, autumn gold and red, and pink blossom near the village
      const r = rand();
      const nearVillage = Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 55;
      const t2 = nearVillage && r < 0.25 ? new THREE.Color('#f0a2c4').offsetHSL(0, 0, (rand() - 0.5) * 0.08)
        : r < 0.16 ? new THREE.Color('#d9822b').offsetHSL((rand() - 0.5) * 0.03, 0, (rand() - 0.5) * 0.1)
        : r < 0.26 ? new THREE.Color('#e3b43a').offsetHSL(0, 0, (rand() - 0.5) * 0.08)
        : r < 0.33 ? new THREE.Color('#b8432f').offsetHSL(0, 0, (rand() - 0.5) * 0.08)
        : tint.clone().offsetHSL(-0.04, 0.1, 0.08);
      put(rounds, x, y + 1.7 * s, z, 1.35 * s, 1.15 * s, 1.35 * s, ry, t2);
      put(rounds, x + 0.7 * s, y + 1.35 * s, z + 0.3 * s, 0.9 * s, 0.8 * s, 0.9 * s, ry + 1, t2.clone().offsetHSL(0, 0, -0.04));
      put(rounds, x - 0.5 * s, y + 2.25 * s, z - 0.4 * s, 0.85 * s, 0.75 * s, 0.85 * s, ry + 2, t2.clone().offsetHSL(0.02, 0, 0.05));
    }
    if (height(x, z) < 2.9) addCircle(x, z, 0.5 * s);
  }
  scene.add(trunks, pineLo, pineHi, rounds, pineTop);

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
    rocks.setColorAt(rocks.count, new THREE.Color().setHSL(0.08, 0.06, 0.42 + rand() * 0.15));
    rocks.count++;
    if (h < 2.9 && s > 0.5) addCircle(x, z, s * 0.9);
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
  const TUFTS = matchMedia('(pointer: coarse)').matches ? 9000 : 16000;
  const tufts = new THREE.InstancedMesh(tuftGeo, windy(std('#ffffff', { roughness: 1, vertexColors: true }), 0.25), TUFTS);
  tufts.count = 0;
  const flowers = new THREE.InstancedMesh(new THREE.IcosahedronGeometry(0.12, 0), std('#ffffff'), 900);
  flowers.count = 0;
  const flowerCols = ['#f4d03f', '#ec7063', '#f5f5f5', '#af7ac5', '#5dade2'].map((x) => new THREE.Color(x));
  for (let i = 0; i < 90000 && tufts.count < TUFTS; i++) {
    const x = (rand() - 0.5) * 210, z = (rand() - 0.5) * 210;
    const h = height(x, z);
    if (h < WATER_Y + 0.4 || h > 2.6 || pathDist(x, z) < 1.8) continue;
    if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r) continue;
    const vd = Math.hypot(x - VILLAGE.x, z - VILLAGE.z);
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
  const wood = std('#8b5e34'), darkWood = std('#5e3d20');
  mesh(new THREE.BoxGeometry(BRIDGE.x1 - BRIDGE.x0 + 0.4, 0.3, BRIDGE.z1 - BRIDGE.z0), wood, 0, BRIDGE.y - 0.15, (BRIDGE.z0 + BRIDGE.z1) / 2, scene);
  for (let z = BRIDGE.z0 + 0.5; z < BRIDGE.z1; z += 2.4) {
    for (const x of [BRIDGE.x0 - 0.1, BRIDGE.x1 + 0.1]) {
      mesh(new THREE.BoxGeometry(0.2, 1.2, 0.2), darkWood, x, BRIDGE.y + 0.4, z, scene);
      mesh(new THREE.BoxGeometry(0.2, 3, 0.2), darkWood, x, BRIDGE.y - 1.5, z, scene);
    }
  }
  for (const x of [BRIDGE.x0 - 0.1, BRIDGE.x1 + 0.1]) mesh(new THREE.BoxGeometry(0.12, 0.12, BRIDGE.z1 - BRIDGE.z0), wood, x, BRIDGE.y + 0.95, (BRIDGE.z0 + BRIDGE.z1) / 2, scene);

  // ---------- Village ----------
  const windowMat = new THREE.MeshStandardMaterial({ color: '#ffd27a', emissive: '#ffb347', emissiveIntensity: 0.1, flatShading: true });
  const lampMat = new THREE.MeshStandardMaterial({ color: '#fff1c1', emissive: '#ffcc66', emissiveIntensity: 0.2 });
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
  house(-12, 66, true, '#e8d6ae', '#b0413e');
  house(12, 66, true, '#dcc9a0', '#3e6fb0');
  house(-12, 90, false, '#e2d2b0', '#4f8a3e');
  house(12, 90, false, '#e8d6ae', '#8e44ad');

  // Well
  const well = new THREE.Group();
  well.position.set(VILLAGE.x, 0.2, VILLAGE.z);
  mesh(new THREE.CylinderGeometry(1.3, 1.4, 0.9, 10, 1, true), std('#8d8a83', { side: THREE.DoubleSide }), 0, 0.45, 0, well);
  mesh(new THREE.CircleGeometry(1.2, 10).rotateX(-Math.PI / 2), std('#2f6fb0'), 0, 0.5, 0, well);
  for (const sx of [-1.1, 1.1]) mesh(new THREE.BoxGeometry(0.15, 2.2, 0.15), std('#6b4a2b'), sx, 1.5, 0, well);
  const wr = mesh(new THREE.ConeGeometry(1.8, 0.9, 4), std('#b0413e'), 0, 2.9, 0, well);
  wr.rotation.y = Math.PI / 4;
  scene.add(well);
  addCircle(VILLAGE.x, VILLAGE.z, 1.5);

  // Lanterns
  const lamps: Array<[number, number]> = [[-6, 71], [6, 71], [-6, 85], [6, 85], [3, 60], [-3, 96]];
  for (const [lx, lz] of lamps) {
    mesh(new THREE.CylinderGeometry(0.08, 0.1, 2.6, 6), std('#3a2a1a'), lx, 1.5, lz, scene);
    mesh(new THREE.BoxGeometry(0.4, 0.45, 0.4), lampMat, lx, 2.95, lz, scene);
    addCircle(lx, lz, 0.25);
  }

  // Shop stall
  const stall = new THREE.Group();
  stall.position.set(-6.5, 0.2, 82);
  mesh(new THREE.BoxGeometry(3.4, 1, 1), std('#8b5e34'), 0, 0.5, 0, stall);
  for (const sx of [-1.6, 1.6]) mesh(new THREE.BoxGeometry(0.15, 2.6, 0.15), std('#5e3d20'), sx, 1.3, 0.8, stall);
  for (let i = 0; i < 5; i++) mesh(new THREE.BoxGeometry(0.7, 0.12, 2.0), std(i % 2 ? '#f5f5f5' : '#d64541'), -1.4 + i * 0.7, 2.65, 0.6, stall);
  for (let i = 0; i < 4; i++) mesh(new THREE.IcosahedronGeometry(0.16, 0), std('#e74c3c', { emissive: '#801010', emissiveIntensity: 0.4 }), -1 + i * 0.6, 1.15, 0, stall);
  scene.add(stall);
  addBox(-6.5, 82, 3.6, 1.2);

  // Forge
  const forge = new THREE.Group();
  forge.position.set(7, 0.2, 83.5);
  mesh(new THREE.BoxGeometry(1.8, 1.4, 1.6), std('#6e6a66'), 1.4, 0.7, 0, forge);
  mesh(new THREE.BoxGeometry(1.2, 0.3, 1.0), new THREE.MeshStandardMaterial({ color: '#ff7a1a', emissive: '#ff5a00', emissiveIntensity: 1.2 }), 1.4, 1.45, 0, forge);
  mesh(new THREE.BoxGeometry(0.4, 0.5, 0.4), std('#3a3a3a'), -0.6, 0.25, 0, forge);
  mesh(new THREE.BoxGeometry(1.0, 0.3, 0.45), std('#4a4a4f', { metalness: 0.6, roughness: 0.4 }), -0.6, 0.65, 0, forge);
  scene.add(forge);
  addBox(7.4, 83.5, 3.6, 1.8);

  // Banners that wave in the wind
  const bannerMat = new THREE.MeshStandardMaterial({ color: '#a3212a', side: THREE.DoubleSide, flatShading: true, roughness: 0.8 });
  bannerMat.onBeforeCompile = (sh) => {
    sh.uniforms.uTime = timeU;
    sh.vertexShader = 'uniform float uTime;\n' + sh.vertexShader.replace('#include <begin_vertex>', `#include <begin_vertex>
      float k = (1.2 - position.y) * 0.5;
      transformed.z += sin(uTime * 3.0 + position.y * 3.0 + position.x * 2.0) * 0.12 * k;`);
  };
  const goldTrim = std('#e5b13a', { metalness: 0.6, roughness: 0.35 });
  for (const [bx, bz, ry] of [[-5, 59, 0], [5, 59, 0], [-15, 78, Math.PI / 2], [15, 78, Math.PI / 2], [-5, 97, 0], [5, 97, 0]] as Array<[number, number, number]>) {
    const g = new THREE.Group();
    g.position.set(bx, height(bx, bz), bz);
    g.rotation.y = ry;
    mesh(new THREE.CylinderGeometry(0.08, 0.1, 4.6, 6), std('#4a3220'), 0, 2.3, 0, g);
    mesh(new THREE.BoxGeometry(1.4, 0.08, 0.08), std('#4a3220'), 0, 4.3, 0, g);
    const cloth = mesh(new THREE.PlaneGeometry(1.2, 2.4, 4, 8), bannerMat, 0, 3.05, 0.02, g);
    cloth.castShadow = false;
    mesh(new THREE.BoxGeometry(0.5, 0.5, 0.04), goldTrim, 0, 3.4, 0.06, g).rotation.z = Math.PI / 4;
    mesh(new THREE.IcosahedronGeometry(0.12, 0), goldTrim, 0, 4.75, 0, g);
    scene.add(g);
    addCircle(bx, bz, 0.25);
  }
  // Barrels, crates and hay bales
  const barrelMat = std('#7a5230'), ringMat = std('#3a3a40', { metalness: 0.6 }), crateMat = std('#a07a48'), hayMat = std('#d8b85a', { roughness: 1 });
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
  const fenceMat = std('#8b6a44');
  for (let a = 0; a < Math.PI * 2; a += 0.14) {
    const gapN = Math.abs(a - Math.PI * 1.5) < 0.25, gapS = Math.abs(a - Math.PI * 0.5) < 0.25;
    if (gapN || gapS) continue;
    const r = 23;
    const fx = VILLAGE.x + Math.cos(a) * r, fz = VILLAGE.z + Math.sin(a) * r;
    const fy = height(fx, fz);
    if (fy < 0) continue;
    mesh(new THREE.BoxGeometry(0.14, 1.1, 0.14), fenceMat, fx, fy + 0.55, fz, scene);
    const rail = mesh(new THREE.BoxGeometry(0.08, 0.1, r * 0.145), fenceMat, fx, fy + 0.8, fz, scene);
    rail.rotation.y = -a;
    const rail2 = mesh(new THREE.BoxGeometry(0.08, 0.1, r * 0.145), fenceMat, fx, fy + 0.45, fz, scene);
    rail2.rotation.y = -a;
  }

  // Signpost north of the village
  const sign = new THREE.Group();
  sign.position.set(2.5, height(2.5, 58), 58);
  mesh(new THREE.BoxGeometry(0.15, 2, 0.15), std('#5e3d20'), 0, 1, 0, sign);
  mesh(new THREE.BoxGeometry(1.4, 0.4, 0.08), std('#a0703c'), 0.4, 1.7, 0, sign);
  scene.add(sign);

  // ---------- Arena standing stones ----------
  const runeMat = new THREE.MeshStandardMaterial({ color: '#5a5a66', emissive: '#ff7a1a', emissiveIntensity: 0.4, flatShading: true });
  for (let i = 0; i < 12; i++) {
    const a = (i / 12) * Math.PI * 2;
    if (Math.abs(Math.sin(a)) < 0.01 && Math.cos(a) < 0) continue;
    if (Math.abs(a - Math.PI / 2) < 0.4) continue; // entrance (south side)
    const x = ARENA.x + Math.cos(a) * (ARENA.r - 1.5), z = ARENA.z + Math.sin(a) * (ARENA.r - 1.5);
    const p = mesh(new THREE.BoxGeometry(1.2, 4 + (i % 3), 1), std('#6e6a70'), x, 0.4 + 2, z, scene);
    p.rotation.y = -a;
    mesh(new THREE.BoxGeometry(0.3, 0.8, 0.05), runeMat, x - Math.cos(a) * 0.52, 2.8, z - Math.sin(a) * 0.52, scene).rotation.y = -a + Math.PI / 2;
    addCircle(x, z, 0.8);
  }
  const ring = new THREE.Mesh(new THREE.RingGeometry(ARENA.r - 6, ARENA.r - 5.6, 48).rotateX(-Math.PI / 2), runeMat);
  ring.position.set(ARENA.x, 0.43, ARENA.z);
  scene.add(ring);

  // ---------- Clouds ----------
  const clouds = new THREE.Group();
  const cloudMat = new THREE.MeshStandardMaterial({ color: '#ffffff', flatShading: true, transparent: true, opacity: 0.9 });
  for (let i = 0; i < 18; i++) {
    const cg = new THREE.Group();
    for (let k = 0; k < 4; k++) {
      const s = 2 + rand() * 3;
      const m = new THREE.Mesh(new THREE.IcosahedronGeometry(s, 0), cloudMat);
      m.position.set(k * 3 - 4, rand() * 1.5, rand() * 3);
      m.scale.y = 0.55;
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
    if (h < WATER_Y) col = [60, 130, 210];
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
      waterMat.opacity = 0.76 + Math.sin(t * 0.8) * 0.03;
    },
    /** Where the hero and camera are, so trees in between turn see-through. */
    setSeeThrough(hero: THREE.Vector3, cam: THREE.Vector3) {
      seeP.value.copy(hero);
      seeC.value.copy(cam);
    },
    setNight(n: number) {
      windowMat.emissiveIntensity = 0.1 + n * 1.6;
      lampMat.emissiveIntensity = 0.2 + n * 2.5;
      starMat.opacity = n;
      cloudMat.color.setScalar(1 - n * 0.65);
    },
  };
}
