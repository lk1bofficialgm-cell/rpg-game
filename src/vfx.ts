// Combat effects for the hero classes: blade trails, ground rings and cracks, shards, bolts, fire pillars,
// blink trails, pull chains, cyclones, wards, plus the screen-shake and hit-stop hooks.
//
// Look: late-1990s console. Everything is flat-coloured, hard-edged triangles: no soft sprites, no alpha fades.
// An effect ends by thinning, shrinking or cooling to soot, never by going see-through.
//
// Cost: ALL effects are drawn into two pre-allocated triangle buffers ("air" and "ground") that are refilled every
// frame, so the whole module is two draw calls, never allocates while playing and adds no full-screen pass.
import * as THREE from 'three';

type RGB = readonly [number, number, number];
export interface Pal { main: string; hot: string; dark: string; pale: string }

const rgbCache = new Map<string, RGB>();
/** A hex colour as linear RGB (cached). */
export function rgb(hex: string): RGB {
  let c = rgbCache.get(hex);
  if (!c) { const k = new THREE.Color(hex); c = [k.r, k.g, k.b]; rgbCache.set(hex, c); }
  return c;
}
const mul = (c: RGB, k: number): RGB => [c[0] * k, c[1] * k, c[2] * k];
const mix = (a: RGB, b: RGB, k: number): RGB => [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k];
const clamp01 = (v: number) => Math.max(0, Math.min(1, v));
const easeOut = (k: number) => 1 - (1 - clamp01(k)) ** 3;
/** A cheap repeatable 0..1 number from an integer. */
const hash = (n: number) => { const s = Math.sin(n * 127.1 + 311.7) * 43758.5453; return s - Math.floor(s); };

/** Set by the game: effects call these for screen shake (0..1) and hit-stop (seconds). */
export const vfxHooks = { shake: (_v: number) => {}, stop: (_s: number) => {} };
/** One call for "this landed": light, heavy or huge. */
export function impact(level: 0 | 1 | 2 | 3) {
  vfxHooks.shake([0.12, 0.2, 0.32, 0.5][level]);
  vfxHooks.stop([0.035, 0.06, 0.09, 0.13][level]);
}

// ---------------------------------------------------------------------------------------------------------
// Triangle buffers
// ---------------------------------------------------------------------------------------------------------
class Batch {
  mesh: THREE.Mesh;
  private pos: Float32Array;
  private col: Float32Array;
  private n = 0;
  private readonly max: number;
  constructor(tris: number, ground: boolean) {
    this.max = tris * 3;
    this.pos = new Float32Array(this.max * 3);
    this.col = new Float32Array(this.max * 3);
    const g = new THREE.BufferGeometry();
    const pa = new THREE.BufferAttribute(this.pos, 3), ca = new THREE.BufferAttribute(this.col, 3);
    pa.setUsage(THREE.DynamicDrawUsage); ca.setUsage(THREE.DynamicDrawUsage);
    g.setAttribute('position', pa); g.setAttribute('color', ca);
    g.setDrawRange(0, 0);
    const mat = new THREE.MeshBasicMaterial({ vertexColors: true, side: THREE.DoubleSide, toneMapped: false, fog: true });
    if (ground) { mat.polygonOffset = true; mat.polygonOffsetFactor = -2; mat.polygonOffsetUnits = -4; mat.depthWrite = false; }
    this.mesh = new THREE.Mesh(g, mat);
    this.mesh.frustumCulled = false;
    this.mesh.renderOrder = ground ? 1 : 2;
    this.mesh.name = ground ? 'vfx-ground' : 'vfx-air';
  }
  begin() { this.n = 0; }
  end() {
    const g = this.mesh.geometry;
    g.setDrawRange(0, this.n);
    this.mesh.visible = this.n > 0;
    if (!this.n) return;
    const pa = g.getAttribute('position') as THREE.BufferAttribute, ca = g.getAttribute('color') as THREE.BufferAttribute;
    pa.clearUpdateRanges(); ca.clearUpdateRanges();
    pa.addUpdateRange(0, this.n * 3); ca.addUpdateRange(0, this.n * 3);
    pa.needsUpdate = true; ca.needsUpdate = true;
  }
  get tris() { return this.n / 3; }
  tri(ax: number, ay: number, az: number, bx: number, by: number, bz: number, cx: number, cy: number, cz: number, c: RGB) {
    if (this.n + 3 > this.max) return;
    const p = this.pos, k = this.col, o = this.n * 3;
    p[o] = ax; p[o + 1] = ay; p[o + 2] = az; p[o + 3] = bx; p[o + 4] = by; p[o + 5] = bz; p[o + 6] = cx; p[o + 7] = cy; p[o + 8] = cz;
    k[o] = k[o + 3] = k[o + 6] = c[0]; k[o + 1] = k[o + 4] = k[o + 7] = c[1]; k[o + 2] = k[o + 5] = k[o + 8] = c[2];
    this.n += 3;
  }
  quad(ax: number, ay: number, az: number, bx: number, by: number, bz: number, cx: number, cy: number, cz: number, dx: number, dy: number, dz: number, c: RGB) {
    this.tri(ax, ay, az, bx, by, bz, cx, cy, cz, c);
    this.tri(ax, ay, az, cx, cy, cz, dx, dy, dz, c);
  }
}

let air: Batch, ground: Batch;
let gy: (x: number, z: number) => number = () => 0;
let cam: THREE.Camera | null = null;
const camR = new THREE.Vector3(1, 0, 0), camU = new THREE.Vector3(0, 1, 0);
let clock = 0;

interface Fx { t: number; life: number; draw: (k: number, fx: Fx, dt: number) => void; dead?: boolean; /** survives clearVfx (things that belong to the hero, not to a moment) */ keep?: boolean }
const fxs: Fx[] = [];
/** Register an effect: `draw` runs every frame with k = 0..1 through its life. */
function add(life: number, draw: Fx['draw']): Fx {
  const f: Fx = { t: 0, life, draw };
  fxs.push(f);
  return f;
}

// ---------------------------------------------------------------------------------------------------------
// Shards: small flat diamonds with gravity (sparks, embers, soot, chips of stone)
// ---------------------------------------------------------------------------------------------------------
const SH_MAX = 420;
const sh = { n: 0, p: new Float32Array(SH_MAX * 3), v: new Float32Array(SH_MAX * 3), ax: new Float32Array(SH_MAX * 3), c: new Float32Array(SH_MAX * 3), life: new Float32Array(SH_MAX), max: new Float32Array(SH_MAX), size: new Float32Array(SH_MAX), grav: new Float32Array(SH_MAX), len: new Float32Array(SH_MAX) };
export interface ShardOpts { up?: number; grav?: number; dx?: number; dz?: number; spread?: number; len?: number; flat?: boolean }
/** Throw `n` shards from a point. With dx/dz they fly mostly that way (spread 0..1 opens the cone). */
export function shards(x: number, y: number, z: number, hex: string, n: number, speed: number, size: number, life: number, o: ShardOpts = {}) {
  const c = rgb(hex);
  const dl = Math.hypot(o.dx ?? 0, o.dz ?? 0);
  for (let i = 0; i < n && sh.n < SH_MAX; i++) {
    const j = sh.n++, j3 = j * 3;
    const a = Math.random() * Math.PI * 2, e = o.flat ? (Math.random() - 0.5) * 0.3 : Math.random() * 2 - 1, s = speed * (0.35 + Math.random() * 0.65);
    let vx = Math.cos(a) * Math.sqrt(1 - e * e), vy = e, vz = Math.sin(a) * Math.sqrt(1 - e * e);
    if (dl > 0) { const sp = o.spread ?? 0.5; vx = vx * sp + (o.dx! / dl); vz = vz * sp + (o.dz! / dl); vy *= sp; }
    sh.p[j3] = x; sh.p[j3 + 1] = y; sh.p[j3 + 2] = z;
    sh.v[j3] = vx * s; sh.v[j3 + 1] = vy * s + (o.up ?? 1.5); sh.v[j3 + 2] = vz * s;
    const b = Math.random() * Math.PI * 2, f = Math.random() * 2 - 1;
    sh.ax[j3] = Math.cos(b) * Math.sqrt(1 - f * f); sh.ax[j3 + 1] = f; sh.ax[j3 + 2] = Math.sin(b) * Math.sqrt(1 - f * f);
    const tone = 0.75 + Math.random() * 0.5;
    sh.c[j3] = c[0] * tone; sh.c[j3 + 1] = c[1] * tone; sh.c[j3 + 2] = c[2] * tone;
    sh.life[j] = sh.max[j] = life * (0.6 + Math.random() * 0.6);
    sh.size[j] = size * (0.6 + Math.random() * 0.8);
    sh.grav[j] = o.grav ?? -14;
    sh.len[j] = o.len ?? 2.4;
  }
}
const _c: [number, number, number] = [0, 0, 0];
function drawShards(dt: number) {
  for (let j = sh.n - 1; j >= 0; j--) {
    const j3 = j * 3;
    sh.life[j] -= dt;
    if (sh.life[j] <= 0) {
      const l = --sh.n, l3 = l * 3;
      if (l !== j) {
        for (const arr of [sh.p, sh.v, sh.ax, sh.c]) { arr[j3] = arr[l3]; arr[j3 + 1] = arr[l3 + 1]; arr[j3 + 2] = arr[l3 + 2]; }
        sh.life[j] = sh.life[l]; sh.max[j] = sh.max[l]; sh.size[j] = sh.size[l]; sh.grav[j] = sh.grav[l]; sh.len[j] = sh.len[l];
      }
      continue;
    }
    sh.v[j3 + 1] += sh.grav[j] * dt;
    const drag = Math.pow(0.12, dt);
    sh.v[j3] *= drag; sh.v[j3 + 2] *= drag;
    let x = (sh.p[j3] += sh.v[j3] * dt), y = (sh.p[j3 + 1] += sh.v[j3 + 1] * dt);
    const z = (sh.p[j3 + 2] += sh.v[j3 + 2] * dt);
    const floor = gy(x, z) + 0.04;
    if (y < floor && sh.grav[j] < 0) { y = sh.p[j3 + 1] = floor; sh.v[j3 + 1] *= -0.25; sh.v[j3] *= 0.5; sh.v[j3 + 2] *= 0.5; }
    x = sh.p[j3];
    const k = sh.life[j] / sh.max[j], s = sh.size[j] * (0.35 + 0.65 * k);
    // a diamond: long along the way it flies, wide along its own random axis
    let dx = sh.v[j3], dy = sh.v[j3 + 1], dz = sh.v[j3 + 2];
    const dl = Math.hypot(dx, dy, dz) || 1;
    const L = s * sh.len[j] * Math.min(1, 0.4 + dl * 0.12);
    dx = (dx / dl) * L; dy = (dy / dl) * L; dz = (dz / dl) * L;
    const wx = sh.ax[j3] * s, wy = sh.ax[j3 + 1] * s, wz = sh.ax[j3 + 2] * s;
    _c[0] = sh.c[j3] * (0.45 + 0.55 * k); _c[1] = sh.c[j3 + 1] * (0.45 + 0.55 * k); _c[2] = sh.c[j3 + 2] * (0.45 + 0.55 * k);
    air.quad(x + dx, y + dy, z + dz, x + wx, y + wy, z + wz, x - dx, y - dy, z - dz, x - wx, y - wy, z - wz, _c);
  }
}

// ---------------------------------------------------------------------------------------------------------
// Drawing helpers
// ---------------------------------------------------------------------------------------------------------
/** A flat ring on the ground (follows the slope). `jag` roughens the outer edge; `seed` keeps the roughness still. */
function ringGround(x: number, z: number, r: number, w: number, sides: number, c: RGB, rot = 0, jag = 0, seed = 0, lift = 0.07, a0 = 0, a1 = Math.PI * 2) {
  if (w <= 0.002 || r <= 0) return;
  let px = 0, py = 0, pz = 0, qx = 0, qy = 0, qz = 0;
  for (let i = 0; i <= sides; i++) {
    const a = rot + a0 + ((a1 - a0) * i) / sides;
    const j = jag ? 1 + jag * (hash(seed + (i % sides)) - 0.5) : 1;
    const ro = (r + w / 2) * j, ri = Math.max(0, r - w / 2);
    const ox = x + Math.sin(a) * ro, oz = z + Math.cos(a) * ro, ix = x + Math.sin(a) * ri, iz = z + Math.cos(a) * ri;
    const oy = gy(ox, oz) + lift, iy = ri > 0.3 ? gy(ix, iz) + lift : oy;
    if (i > 0) ground.quad(px, py, pz, ox, oy, oz, ix, iy, iz, qx, qy, qz, c);
    px = ox; py = oy; pz = oz; qx = ix; qy = iy; qz = iz;
  }
}
/** A filled flat polygon on the ground. */
function discGround(x: number, z: number, r: number, sides: number, c: RGB, rot = 0, jag = 0, seed = 0, lift = 0.06) {
  if (r <= 0.01) return;
  const cy = gy(x, z) + lift;
  let px = 0, py = 0, pz = 0;
  for (let i = 0; i <= sides; i++) {
    const a = rot + (i / sides) * Math.PI * 2, rr = r * (jag ? 1 + jag * (hash(seed + (i % sides)) - 0.5) : 1);
    const ox = x + Math.sin(a) * rr, oz = z + Math.cos(a) * rr, oy = gy(ox, oz) + lift;
    if (i > 0) ground.tri(x, cy, z, px, py, pz, ox, oy, oz, c);
    px = ox; py = oy; pz = oz;
  }
}
/** A strip on the ground from a to b, widths wa and wb. */
function stripGround(ax: number, az: number, bx: number, bz: number, wa: number, wb: number, c: RGB, lift = 0.06) {
  const dx = bx - ax, dz = bz - az, l = Math.hypot(dx, dz) || 1, nx = -dz / l, nz = dx / l;
  const ya = gy(ax, az) + lift, yb = gy(bx, bz) + lift;
  ground.quad(ax + nx * wa, ya, az + nz * wa, bx + nx * wb, yb, bz + nz * wb, bx - nx * wb, yb, bz - nz * wb, ax - nx * wa, ya, az - nz * wa, c);
}
/** A line in the air that shows from any side: two crossed quads. */
function beam(ax: number, ay: number, az: number, bx: number, by: number, bz: number, wa: number, wb: number, c: RGB) {
  const dx = bx - ax, dy = by - ay, dz = bz - az, l = Math.hypot(dx, dy, dz) || 1;
  // two directions square to the line
  let ux = -dz, uy = 0, uz = dx;
  const ul = Math.hypot(ux, uz);
  if (ul < 1e-4) { ux = 1; uz = 0; } else { ux /= ul; uz /= ul; }
  const vx = (dy * uz - dz * uy) / l, vy = (dz * ux - dx * uz) / l, vz = (dx * uy - dy * ux) / l;
  air.quad(ax + ux * wa, ay + uy * wa, az + uz * wa, bx + ux * wb, by + uy * wb, bz + uz * wb, bx - ux * wb, by - uy * wb, bz - uz * wb, ax - ux * wa, ay - uy * wa, az - uz * wa, c);
  air.quad(ax + vx * wa, ay + vy * wa, az + vz * wa, bx + vx * wb, by + vy * wb, bz + vz * wb, bx - vx * wb, by - vy * wb, bz - vz * wb, ax - vx * wa, ay - vy * wa, az - vz * wa, c);
}
/** A pointed prism from a to b: `sides` flat faces with stepped shading, closed with a point at b (and at a when `both`). */
function spike(ax: number, ay: number, az: number, bx: number, by: number, bz: number, r: number, sides: number, c: RGB, rot = 0, both = false, waist = 0.25) {
  const dx = bx - ax, dy = by - ay, dz = bz - az, l = Math.hypot(dx, dy, dz) || 1;
  let ux = -dz, uy = 0, uz = dx;
  const ul = Math.hypot(ux, uz);
  if (ul < 1e-4) { ux = 1; uz = 0; } else { ux /= ul; uz /= ul; }
  const vx = (dy * uz - dz * uy) / l, vy = (dz * ux - dx * uz) / l, vz = (dx * uy - dy * ux) / l;
  const mx = ax + dx * (both ? waist : 0), my = ay + dy * (both ? waist : 0), mz = az + dz * (both ? waist : 0);
  let px = 0, py = 0, pz = 0;
  for (let i = 0; i <= sides; i++) {
    const a = rot + (i / sides) * Math.PI * 2, ca = Math.cos(a) * r, sa = Math.sin(a) * r;
    const qx = mx + ux * ca + vx * sa, qy = my + uy * ca + vy * sa, qz = mz + uz * ca + vz * sa;
    if (i > 0) {
      const shade = mul(c, 0.62 + 0.38 * (((i * 2) % sides) / sides) + (i % 2) * 0.12);
      air.tri(px, py, pz, qx, qy, qz, bx, by, bz, shade);
      if (both) air.tri(qx, qy, qz, px, py, pz, ax, ay, az, mul(shade, 0.8));
    }
    px = qx; py = qy; pz = qz;
  }
}
/** Flame tongues standing on a circle: flat triangles with a hot inner triangle, flickering. */
function tongues(x: number, y: number, z: number, r: number, h: number, n: number, rot: number, seed: number, main: RGB, hot: RGB, wide = 0.9) {
  if (h <= 0.02) return;
  for (let i = 0; i < n; i++) {
    const a = rot + (i / n) * Math.PI * 2, s = Math.sin(a), c = Math.cos(a);
    const flick = 0.72 + 0.28 * Math.sin(clock * (17 + hash(seed + i) * 9) + i * 2.1);
    const hh = h * (0.55 + 0.45 * hash(seed + i * 7)) * flick;
    const bw = r > 0.05 ? Math.min(r * wide, (Math.PI * r) / n * 1.5) : wide * 0.2;
    const cx = x + s * r, cz = z + c * r, tx = c * bw, tz = -s * bw;
    const lean = 0.18 * Math.sin(clock * 11 + i * 1.7) * hh;
    const apx = cx + tx * 0.25 + s * lean * 0.3, apz = cz + tz * 0.25 + c * lean * 0.3;
    air.tri(cx - tx, y, cz - tz, cx + tx, y, cz + tz, apx, y + hh, apz, mul(main, 0.8 + 0.3 * hash(seed + i * 3)));
    const ox = s * 0.03, oz = c * 0.03;
    air.tri(cx - tx * 0.5 + ox, y, cz - tz * 0.5 + oz, cx + tx * 0.5 + ox, y, cz + tz * 0.5 + oz, apx + ox, y + hh * 0.58, apz + oz, hot);
    air.tri(cx - tx * 0.5 - ox, y, cz - tz * 0.5 - oz, cx + tx * 0.5 - ox, y, cz + tz * 0.5 - oz, apx - ox, y + hh * 0.58, apz - oz, hot);
  }
}
/** A four-point star that faces the camera (impact flash). */
function star(x: number, y: number, z: number, r: number, c: RGB, thin = 0.16, rot = 0) {
  if (r <= 0.01) return;
  const cr = Math.cos(rot), sr = Math.sin(rot);
  const ax = (camR.x * cr + camU.x * sr) * r, ay = (camR.y * cr + camU.y * sr) * r, az = (camR.z * cr + camU.z * sr) * r;
  const bx = (-camR.x * sr + camU.x * cr) * r, by = (-camR.y * sr + camU.y * cr) * r, bz = (-camR.z * sr + camU.z * cr) * r;
  air.quad(x + ax, y + ay, z + az, x + bx * thin, y + by * thin, z + bz * thin, x - ax, y - ay, z - az, x - bx * thin, y - by * thin, z - bz * thin, c);
  air.quad(x + bx, y + by, z + bz, x + ax * thin, y + ay * thin, z + az * thin, x - bx, y - by, z - bz, x - ax * thin, y - ay * thin, z - az * thin, c);
}

// ---------------------------------------------------------------------------------------------------------
// Set-up and the per-frame update
// ---------------------------------------------------------------------------------------------------------
export function initVfx(scene: THREE.Scene, groundY: (x: number, z: number) => number, camera: THREE.Camera) {
  air = new Batch(5200, false);
  ground = new Batch(3600, true);
  gy = groundY; cam = camera;
  scene.add(ground.mesh, air.mesh);
}
/** Step and redraw every effect. Call once per frame with the real frame time (effects keep moving during a hit-stop). */
export function updateVfx(dt: number) {
  if (!air) return;
  clock += dt;
  if (cam) { camR.setFromMatrixColumn(cam.matrixWorld, 0); camU.setFromMatrixColumn(cam.matrixWorld, 1); }
  air.begin(); ground.begin();
  for (let i = fxs.length - 1; i >= 0; i--) {
    const f = fxs[i];
    f.t += dt;
    if (f.dead || f.t >= f.life) { fxs.splice(i, 1); continue; }
    f.draw(f.t / f.life, f, dt);
  }
  for (const t of trails) t.draw(dt);
  if (aimT) { const c = rgb(aimHex), r = aimT.r + 0.45, spin = clock * 1.8; for (let i = 0; i < 4; i++) ringGround(aimT.x, aimT.z, r, 0.2, 3, c, spin + i * 1.5708, 0, 0, 0.12, 0, 0.8); aimT = null; }
  for (let i = 0; i < nowN; i++) { const o = i * 6; ringGround(nowRings[o], nowRings[o + 1], nowRings[o + 2], nowRings[o + 3], nowRings[o + 4], nowCols[i], nowRings[o + 5]); }
  nowN = 0;
  drawShards(dt);
  air.end(); ground.end();
}
/** Drop every effect at once (entering a dungeon, waking in the village). */
export function clearVfx() {
  for (let i = fxs.length - 1; i >= 0; i--) if (!fxs[i].keep) fxs.splice(i, 1);
  sh.n = 0;
  for (const t of trails) t.clear();
}
export const vfxStats = () => ({ fx: fxs.length, shards: sh.n, air: air?.tris ?? 0, ground: ground?.tris ?? 0 });

// ---------------------------------------------------------------------------------------------------------
// Blade trail: a ribbon that follows the weapon through a swing
// ---------------------------------------------------------------------------------------------------------
const trails: BladeTrail[] = [];
const TR_MAX = 40;
export class BladeTrail {
  private b = new Float32Array(TR_MAX * 3); // blade root, per sample
  private p = new Float32Array(TR_MAX * 3); // blade tip
  private age = new Float32Array(TR_MAX);
  private n = 0;
  private on = false;
  private main: RGB = [1, 1, 1];
  private pale: RGB = [1, 1, 1];
  /** seconds a slice of the ribbon lasts */
  fade = 0.2;
  constructor() { trails.push(this); }
  start(mainHex: string, paleHex: string, fade = 0.2) { this.main = rgb(mainHex); this.pale = rgb(paleHex); this.fade = fade; this.on = true; }
  stop() { this.on = false; }
  clear() { this.n = 0; this.on = false; }
  get active() { return this.on; }
  /** Feed the blade's root and tip (world space) once per frame while the swing is on. */
  sample(root: THREE.Vector3, tip: THREE.Vector3) {
    if (!this.on) return;
    if (this.n === TR_MAX) { this.b.copyWithin(0, 3); this.p.copyWithin(0, 3); this.age.copyWithin(0, 1); this.n--; }
    const o = this.n * 3;
    this.b[o] = root.x; this.b[o + 1] = root.y; this.b[o + 2] = root.z;
    this.p[o] = tip.x; this.p[o + 1] = tip.y; this.p[o + 2] = tip.z;
    this.age[this.n++] = 0;
  }
  private at(arr: Float32Array, i: number, u: number, out: [number, number, number]) {
    // Catmull-Rom through the samples, so a swing caught in a few frames still draws a round arc
    const n = this.n, i0 = Math.max(0, i - 1), i1 = i, i2 = Math.min(n - 1, i + 1), i3 = Math.min(n - 1, i + 2);
    const u2 = u * u, u3 = u2 * u;
    for (let k = 0; k < 3; k++) {
      const p0 = arr[i0 * 3 + k], p1 = arr[i1 * 3 + k], p2 = arr[i2 * 3 + k], p3 = arr[i3 * 3 + k];
      out[k] = 0.5 * (2 * p1 + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u2 + (-p0 + 3 * p1 - 3 * p2 + p3) * u3);
    }
  }
  draw(dt: number) {
    let drop = 0;
    for (let i = 0; i < this.n; i++) { this.age[i] += dt; if (this.age[i] > this.fade) drop = i + 1; }
    if (drop > 0) { // the oldest slices are gone
      this.b.copyWithin(0, drop * 3, this.n * 3); this.p.copyWithin(0, drop * 3, this.n * 3); this.age.copyWithin(0, drop, this.n); this.n -= drop;
    }
    if (this.n < 2) return;
    const SUB = 4;
    const r0: [number, number, number] = [0, 0, 0], t0: [number, number, number] = [0, 0, 0], r1: [number, number, number] = [0, 0, 0], t1: [number, number, number] = [0, 0, 0];
    let have = false, w0 = 0;
    for (let i = 0; i < this.n - 1; i++) {
      for (let s = 0; s < SUB; s++) {
        const u = s / SUB;
        if (!have) { this.at(this.b, i, u, r0); this.at(this.p, i, u, t0); w0 = 1 - (this.age[i] + (this.age[i + 1] - this.age[i]) * u) / this.fade; have = true; }
        const u1 = (s + 1) / SUB;
        this.at(this.b, i, u1, r1); this.at(this.p, i, u1, t1);
        const w1 = 1 - (this.age[i] + (this.age[i + 1] - this.age[i]) * u1) / this.fade;
        // the ribbon spans root..tip when fresh and shrinks toward the tip as it ages
        const a0 = clamp01(w0) ** 1.5, a1 = clamp01(w1) ** 1.5;
        const ix0 = t0[0] + (r0[0] - t0[0]) * a0, iy0 = t0[1] + (r0[1] - t0[1]) * a0, iz0 = t0[2] + (r0[2] - t0[2]) * a0;
        const ix1 = t1[0] + (r1[0] - t1[0]) * a1, iy1 = t1[1] + (r1[1] - t1[1]) * a1, iz1 = t1[2] + (r1[2] - t1[2]) * a1;
        const E = 0.26; // the pale edge at the tip
        const mx0 = t0[0] + (ix0 - t0[0]) * E, my0 = t0[1] + (iy0 - t0[1]) * E, mz0 = t0[2] + (iz0 - t0[2]) * E;
        const mx1 = t1[0] + (ix1 - t1[0]) * E, my1 = t1[1] + (iy1 - t1[1]) * E, mz1 = t1[2] + (iz1 - t1[2]) * E;
        const cm = mul(this.main, 0.55 + 0.45 * clamp01(w1));
        air.quad(ix0, iy0, iz0, ix1, iy1, iz1, mx1, my1, mz1, mx0, my0, mz0, cm);
        air.quad(mx0, my0, mz0, mx1, my1, mz1, t1[0], t1[1], t1[2], t0[0], t0[1], t0[2], this.pale);
        r0[0] = r1[0]; r0[1] = r1[1]; r0[2] = r1[2]; t0[0] = t1[0]; t0[1] = t1[1]; t0[2] = t1[2]; w0 = w1;
      }
    }
  }
}

// ---------------------------------------------------------------------------------------------------------
// Effects
// ---------------------------------------------------------------------------------------------------------
/** Sparks where a blow lands: an impact star and shards thrown the way the blow went. */
export function hitSpark(x: number, y: number, z: number, dx: number, dz: number, pal: Pal, big = false) {
  const hot = mul(rgb(pal.hot), 1.5), r = big ? 1.25 : 0.8, rot = Math.random() * Math.PI;
  add(big ? 0.14 : 0.1, (k) => { star(x, y, z, r * (0.5 + 0.5 * k) * (1 - k * k), hot, 0.14, rot); if (big) star(x, y, z, r * 0.6 * (1 - k), hot, 0.14, rot + 0.785); });
  shards(x, y, z, pal.pale, big ? 9 : 5, big ? 11 : 8, 0.085, 0.3, { dx, dz, spread: 0.55, up: 2.2, len: 3.2 });
  shards(x, y, z, pal.hot, big ? 5 : 2, big ? 8 : 6, 0.07, 0.26, { dx, dz, spread: 0.8, up: 3 });
}

export interface RingOpts { r0: number; r1: number; w0: number; w1?: number; life: number; color: string; edge?: string; sides?: number; jag?: number; spin?: number; delay?: number; ease?: boolean }
/** A ring on the ground that grows (or shrinks) from r0 to r1 while its band goes from w0 to w1 (default 0: it thins away). */
export function groundRing(x: number, z: number, o: RingOpts) {
  const c = rgb(o.color), e = o.edge ? rgb(o.edge) : null, seed = Math.random() * 1000, rot = Math.random() * 6.28;
  const delay = o.delay ?? 0;
  add(o.life + delay, (_k, f) => {
    if (f.t < delay) return;
    const k = (f.t - delay) / o.life, kk = o.ease === false ? k : easeOut(k);
    const r = o.r0 + (o.r1 - o.r0) * kk, w = o.w0 + ((o.w1 ?? 0) - o.w0) * k;
    ringGround(x, z, r, w, o.sides ?? 18, c, rot + (o.spin ?? 0) * f.t, o.jag ?? 0, seed);
    if (e) ringGround(x, z, r + w * 0.5, w * 0.3, o.sides ?? 18, e, rot + (o.spin ?? 0) * f.t, o.jag ?? 0, seed, 0.09);
  });
}

/** Cracks torn in the ground around a point, with a hot seam that cools to soot, then closes. */
export function groundCrack(x: number, z: number, radius: number, pal: Pal, life = 2.6, count = 8) {
  const dark = rgb('#0d0907'), hot = mul(rgb(pal.hot), 1.25), mainC = rgb(pal.main);
  const seed = Math.floor(Math.random() * 1000);
  // each crack: a zigzag of points going out from the middle
  const cracks: number[][] = [];
  for (let i = 0; i < count; i++) {
    const a = (i / count) * Math.PI * 2 + (hash(seed + i) - 0.5) * 0.5, L = radius * (0.62 + 0.38 * hash(seed + i * 3)), segs = 5;
    const pts: number[] = [];
    for (let s = 0; s <= segs; s++) {
      const d = 0.35 + (L - 0.35) * (s / segs), off = s === 0 ? 0 : (hash(seed + i * 11 + s) - 0.5) * 0.7 * (s === segs ? 0.4 : 1);
      pts.push(x + Math.sin(a) * d + Math.cos(a) * off, z + Math.cos(a) * d - Math.sin(a) * off);
    }
    cracks.push(pts);
    if (hash(seed + i * 5) > 0.55) { // a side branch
      const b = a + (hash(seed + i * 9) > 0.5 ? 0.7 : -0.7), j = 4, bx = pts[j], bz = pts[j + 1], bl = L * 0.4;
      cracks.push([bx, bz, bx + Math.sin(b) * bl * 0.5 + 0.15, bz + Math.cos(b) * bl * 0.5, bx + Math.sin(b) * bl, bz + Math.cos(b) * bl - 0.1]);
    }
  }
  add(life, (k, f) => {
    const grow = clamp01(f.t / 0.12), close = 1 - clamp01((k - 0.7) / 0.3), cool = clamp01(f.t / 0.9);
    const seam = mix(hot, mul(mainC, 0.35), cool);
    discGround(x, z, 0.75 * close * grow, 7, dark, 0.3, 0.5, seed);
    if (cool < 1) discGround(x, z, 0.42 * (1 - cool) * grow, 6, seam, 0.9, 0.5, seed + 5, 0.08);
    for (const pts of cracks) {
      const n = pts.length / 2 - 1;
      for (let s = 0; s < n; s++) {
        const u0 = s / n, u1 = (s + 1) / n;
        if (u0 > grow) break;
        const w0 = 0.17 * (1 - u0) * close + 0.02, w1 = s === n - 1 ? 0 : 0.17 * (1 - u1) * close + 0.02;
        stripGround(pts[s * 2], pts[s * 2 + 1], pts[s * 2 + 2], pts[s * 2 + 3], w0, w1, dark);
        if (cool < 1) stripGround(pts[s * 2], pts[s * 2 + 1], pts[s * 2 + 2], pts[s * 2 + 3], w0 * 0.3 * (1 - cool * 0.6), w1 * 0.3 * (1 - cool * 0.6), seam, 0.085);
      }
    }
  });
}

/** Slabs of earth that jump up in a ring and sink back (ground slam, leap cleave). */
export function rockSpikes(x: number, z: number, radius: number, count: number, hexA = '#9a8168', hexB = '#6b5644', life = 1.1) {
  const a = rgb(hexA), b = rgb(hexB), seed = Math.floor(Math.random() * 1000);
  add(life, (k, f) => {
    const up = easeOut(f.t / 0.09) * (1 - clamp01((k - 0.55) / 0.45) ** 2);
    for (let i = 0; i < count; i++) {
      const ang = (i / count) * Math.PI * 2 + hash(seed + i) * 0.6, d = radius * (0.5 + 0.5 * hash(seed + i * 3));
      const bx = x + Math.sin(ang) * d, bz = z + Math.cos(ang) * d, by = gy(bx, bz) - 0.05;
      const h = (0.4 + 0.7 * hash(seed + i * 7)) * up, lean = 0.5;
      spike(bx, by, bz, bx + Math.sin(ang) * h * lean, by + h, bz + Math.cos(ang) * h * lean, 0.2 + 0.16 * hash(seed + i * 13), 3, i % 2 ? a : b, hash(seed + i) * 6);
    }
  });
}

/** A dust streak left on the ground along a dash: feed it the runner's position; it thins away behind. */
export function groundTrail(pos: () => { x: number; z: number }, running: () => boolean, hex: string, width = 0.5, fade = 0.6) {
  const c = rgb(hex), pts: number[] = [];
  let last = 0;
  add(30, (_k, f) => {
    const on = running();
    if (on) {
      const p = pos();
      if (!pts.length || Math.hypot(p.x - pts[pts.length - 3], p.z - pts[pts.length - 2]) > 0.3) pts.push(p.x, p.z, f.t);
      last = f.t;
    } else if (f.t - last > fade) { f.dead = true; return; }
    for (let i = 0; i + 3 < pts.length; i += 3) {
      const w0 = width * (1 - clamp01((f.t - pts[i + 2]) / fade)), w1 = width * (1 - clamp01((f.t - pts[i + 5]) / fade));
      if (w0 <= 0 && w1 <= 0) continue;
      // two scuffed rails, like heels dragged through the dirt
      const dx = pts[i + 3] - pts[i], dz = pts[i + 4] - pts[i + 1], l = Math.hypot(dx, dz) || 1, nx = (-dz / l) * width * 0.55, nz = (dx / l) * width * 0.55;
      for (const s of [-1, 1]) stripGround(pts[i] + nx * s, pts[i + 1] + nz * s, pts[i + 3] + nx * s, pts[i + 4] + nz * s, Math.max(0, w0) * 0.3, Math.max(0, w1) * 0.3, c);
    }
  });
}

/** The warrior's whirl: short streaks of steel racing round him at several heights, an ember streak among them, and a rough ring of grit on the ground. */
export function cyclone(pos: () => { x: number; y: number; z: number }, life: number, radius: number, pal: Pal) {
  const steel = rgb(pal.main), pale = rgb(pal.pale), hot = rgb(pal.hot), dust = rgb('#7a6a57'), seed = Math.floor(Math.random() * 100);
  const N = 7;
  add(life, (k, f) => {
    const p = pos(), inn = easeOut(f.t / 0.1), out = 1 - clamp01((k - 0.72) / 0.28);
    const SEG = 9;
    for (let b = 0; b < N; b++) {
      const dir = 1, speed = 13 + hash(seed + b) * 7, rot = dir * f.t * speed + b * 2.4;
      const r = radius * (0.5 + 0.5 * hash(seed + b * 3)) * (0.6 + 0.4 * inn);
      const y0 = p.y + 0.35 + 1.75 * hash(seed + b * 5), arc = Math.PI * (0.45 + 0.4 * hash(seed + b * 7));
      const wide = (0.07 + 0.1 * hash(seed + b * 11)) * out * inn, tilt = (hash(seed + b * 13) - 0.5) * 0.5;
      const body = b === 2 ? hot : mul(steel, 0.55 + 0.45 * hash(seed + b * 17));
      let px = 0, py = 0, pz = 0, ph = 0;
      for (let i = 0; i <= SEG; i++) {
        const u = i / SEG, a = rot - dir * arc * u;
        const x = p.x + Math.sin(a) * r, z = p.z + Math.cos(a) * r, y = y0 + Math.sin(a) * tilt, h = wide * (1 - u) ** 0.6;
        if (i > 0) air.quad(px, py - ph, pz, x, y - h, z, x, y + h, z, px, py + ph, pz, i === 1 ? pale : mul(body, 1 - u * 0.45));
        px = x; py = y; pz = z; ph = h;
      }
    }
    ringGround(p.x, p.z, radius * (0.75 + 0.25 * inn), 0.26 * out, 16, dust, f.t * 5, 0.3, seed);
    ringGround(p.x, p.z, radius * (0.42 + 0.15 * inn), 0.1 * out, 12, mul(steel, 0.5), -f.t * 7, 0.2, seed + 9);
  });
}

/** The scythe's full circle: one great flat crescent sweeping round at blade height. */
export function reapRing(pos: () => { x: number; y: number; z: number }, life: number, radius: number, pal: Pal, face: number, turns = 1.15, dir = 1) {
  const main = rgb(pal.main), pale = mul(rgb(pal.hot), 1.2), dark = rgb(pal.dark);
  add(life, (k) => {
    const p = pos(), head = face + dir * Math.PI * 2 * turns * easeOut(k * 1.15), out = 1 - clamp01((k - 0.6) / 0.4);
    const arc = Math.PI * 1.5 * Math.min(1, k * 4), SEG = 20, y = p.y + 1.05;
    let px = 0, pz = 0, pw = 0;
    for (let i = 0; i <= SEG; i++) {
      const u = i / SEG, a = head - dir * arc * u, w = 1.15 * out * (1 - u) ** 0.7;
      const x = Math.sin(a), z = Math.cos(a);
      if (i > 0) {
        const pa = head - dir * arc * ((i - 1) / SEG), ox = Math.sin(pa), oz = Math.cos(pa);
        air.quad(p.x + ox * (radius - pw), y, p.z + oz * (radius - pw), p.x + x * (radius - w), y, p.z + z * (radius - w), p.x + x * (radius - w * 0.3), y, p.z + z * (radius - w * 0.3), p.x + ox * (radius - pw * 0.3), y, p.z + oz * (radius - pw * 0.3), mix(main, dark, u * 0.7));
        air.quad(p.x + ox * (radius - pw * 0.3), y, p.z + oz * (radius - pw * 0.3), p.x + x * (radius - w * 0.3), y, p.z + z * (radius - w * 0.3), p.x + x * radius, y, p.z + z * radius, p.x + ox * radius, y, p.z + oz * radius, pale);
      }
      px = x; pz = z; pw = w;
    }
    void px; void pz;
    ringGround(p.x, p.z, radius * (0.5 + 0.5 * easeOut(k)), 0.22 * out, 16, mul(main, 0.55), head, 0.15, 3);
  });
}

/** A flat fan on the ground: the area a cone skill covers (the hook's reach), drawn as an outline that snaps shut. */
export function groundFan(x: number, z: number, face: number, range: number, half: number, life: number, pal: Pal) {
  const c = rgb(pal.main), d = mul(rgb(pal.main), 0.45);
  add(life, (k) => {
    const r = range * easeOut(k * 2.2), w = 0.16 * (1 - k);
    ringGround(x, z, r, w * 2, 10, c, face - half, 0, 0, 0.07, 0, half * 2);
    for (const s of [-1, 1]) stripGround(x, z, x + Math.sin(face + s * half) * r, z + Math.cos(face + s * half) * r, w * 0.3, w, d);
  });
}

/** A taut chain between two moving points (the hook dragging an enemy in). */
export function pullChain(a: () => { x: number; y: number; z: number }, b: () => { x: number; y: number; z: number } | null, life: number, pal: Pal) {
  const pale = rgb(pal.pale), main = rgb(pal.main);
  add(life, (k, f) => {
    const A = a(), B = b();
    if (!B) { f.dead = true; return; }
    const dx = B.x - A.x, dy = B.y - A.y, dz = B.z - A.z, l = Math.hypot(dx, dy, dz);
    if (l < 0.2) return;
    const link = 0.34, gap = 0.1, n = Math.min(40, Math.floor(l / (link + gap)));
    const w = 0.055 * (1 - clamp01((k - 0.8) / 0.2));
    for (let i = 0; i < n; i++) {
      const u0 = (i * (link + gap)) / l, u1 = (i * (link + gap) + link) / l;
      beam(A.x + dx * u0, A.y + dy * u0, A.z + dz * u0, A.x + dx * u1, A.y + dy * u1, A.z + dz * u1, w, w, i % 2 ? pale : main);
    }
    // the hook itself, biting at the far end
    const ux = dx / l, uz = dz / l;
    air.tri(B.x, B.y + 0.32, B.z, B.x - ux * 0.5 - uz * 0.3, B.y, B.z - uz * 0.5 + ux * 0.3, B.x - ux * 0.12, B.y - 0.08, B.z - uz * 0.12, pale);
    air.tri(B.x, B.y + 0.32, B.z, B.x - ux * 0.5 + uz * 0.3, B.y, B.z - uz * 0.5 - ux * 0.3, B.x - ux * 0.12, B.y - 0.08, B.z - uz * 0.12, main);
  });
}

/** A small mote that flies from one point to a moving target (life drained toward the lantern). */
export function mote(x: number, y: number, z: number, to: () => { x: number; y: number; z: number }, life: number, hex: string, size = 0.16) {
  const c = mul(rgb(hex), 1.2);
  add(life, (k) => {
    const T = to(), e = k * k, px = x + (T.x - x) * e, py = y + (T.y - y) * e + Math.sin(k * Math.PI) * 0.9, pz = z + (T.z - z) * e;
    star(px, py, pz, size * (1 - k * 0.5), c, 0.35, k * 5);
  });
}

/** A handle on a flying bolt: the game moves it, the effect draws it. */
export interface BoltFx { x: number; y: number; z: number; dx: number; dz: number; size: number; end(): void }
/** A cinder bolt: a hot pointed core with three ragged fins behind it and embers falling off. */
export function boltFx(pal: Pal, size = 1): BoltFx {
  const hot = mix(rgb(pal.hot), rgb(pal.main), 0.25), main = rgb(pal.main), dark = mul(rgb(pal.main), 0.45), seed = Math.random() * 100;
  const h: BoltFx = { x: 0, y: 0, z: 0, dx: 0, dz: 1, size, end() { f.dead = true; } };
  let drip = 0;
  const f = add(12, (_k, fx, dt) => {
    const s = h.size, L = 0.62 * s, fx0 = h.x + h.dx * L, fz0 = h.z + h.dz * L;
    spike(h.x - h.dx * L * 0.5, h.y, h.z - h.dz * L * 0.5, fx0, h.y, fz0, 0.2 * s, 4, hot, fx.t * 14, true, 0.3);
    for (let i = 0; i < 3; i++) {
      const a = fx.t * 9 + i * 2.094, len = (1.5 + 0.6 * Math.sin(fx.t * 31 + i * 2 + seed)) * s, r = 0.34 * s;
      const ox = -h.dz * Math.cos(a) * r, oy = Math.sin(a) * r, oz = h.dx * Math.cos(a) * r;
      air.tri(h.x + ox, h.y + oy, h.z + oz, h.x - ox * 0.2, h.y - oy * 0.2, h.z - oz * 0.2, h.x - h.dx * len + ox * 0.5, h.y + oy * 0.5, h.z - h.dz * len + oz * 0.5, i === 0 ? main : i === 1 ? dark : mul(main, 0.75));
    }
    drip += dt;
    if (drip > 0.035) { drip = 0; shards(h.x - h.dx * 0.4, h.y, h.z - h.dz * 0.4, Math.random() < 0.6 ? pal.main : pal.dark, 1, 1.5, 0.07 * s, 0.32, { up: 0.6, grav: -5 }); }
  });
  return h;
}
/** A bolt bursting on what it hit. */
export function boltBurst(x: number, y: number, z: number, pal: Pal, radius: number, big: boolean) {
  const hot = mul(rgb(pal.hot), 1.4), main = rgb(pal.main);
  add(0.16, (k) => { star(x, y, z, radius * (0.45 + 0.75 * k) * (1 - k * k), hot, 0.2, 0.4); star(x, y, z, radius * 0.8 * (1 - k), main, 0.2, 1.18); });
  shards(x, y, z, pal.main, big ? 14 : 7, big ? 9 : 6, 0.1, 0.4, { up: 2.5 });
  shards(x, y, z, pal.dark, big ? 8 : 4, 4, 0.12, 0.6, { up: 2.5, grav: -6 });
  if (big) {
    groundRing(x, z, { r0: 0.4, r1: radius, w0: 0.5, life: 0.3, color: pal.main, edge: pal.hot, sides: 12, jag: 0.25 });
    const seed = Math.random() * 100;
    add(0.42, (k) => tongues(x, gy(x, z), z, radius * 0.55 * easeOut(k * 2), 1.5 * (1 - k), 7, 0.4, seed, main, hot));
  }
}

/** A warning on the ground for something about to land there: a rim, and a ring closing in on it. Lasts `tell` seconds. */
export function tellCircle(x: number, z: number, r: number, tell: number, pal: Pal) {
  const main = rgb(pal.main), dark = mul(rgb(pal.main), 0.4), seed = Math.random() * 100;
  add(tell, (k, f) => {
    ringGround(x, z, r, 0.1, 14, dark, 0.2);
    ringGround(x, z, r * (1.9 - 0.9 * k), 0.12 + 0.2 * k, 14, main, 0.2 + f.t * 1.5);
    for (let i = 0; i < 5; i++) { const a = (i / 5) * 6.283 - f.t * 2; stripGround(x + Math.sin(a) * r * 0.25, z + Math.cos(a) * r * 0.25, x + Math.sin(a) * r * (0.25 + 0.5 * k), z + Math.cos(a) * r * (0.25 + 0.5 * k), 0.07, 0.02, main); }
    tongues(x, gy(x, z), z, r * 0.35, 0.5 * k, 5, f.t * 2, seed, main, rgb(pal.hot));
  });
}
/** The pyre: a pillar of hard-edged flame over a scorched ring. */
export function firePillar(x: number, z: number, radius: number, life: number, pal: Pal, height = 6.5) {
  const main = rgb(pal.main), hot = mul(rgb(pal.hot), 1.35), deep = mul(rgb(pal.main), 0.5), seed = Math.floor(Math.random() * 100);
  const y = gy(x, z);
  add(life, (k, f) => {
    const rise = easeOut(f.t / 0.11), fall = 1 - clamp01((k - 0.62) / 0.38), h = height * rise * (0.25 + 0.75 * fall), r = radius * (0.55 + 0.1 * Math.sin(f.t * 30)) * fall;
    // the core: a hot six-sided column drawn out to a point
    spike(x, y - 0.1, z, x, y + h, z, r * 0.42, 5, hot, f.t * 6);
    tongues(x, y, z, r * 0.62, h * 0.82, 6, f.t * 3.2, seed, main, hot, 1.2);
    tongues(x, y, z, r * 1.0, h * 0.45, 8, -f.t * 2.4, seed + 20, deep, main, 1.0);
    tongues(x, y, z, radius * 0.95, 1.1 * fall, 11, f.t * 1.2, seed + 40, deep, main, 0.8);
    discGround(x, z, radius * 0.9 * Math.min(1, rise * 1.2), 10, rgb('#0d0907'), 0.2, 0.3, seed);
    ringGround(x, z, radius * 0.92, 0.2 * fall, 12, main, f.t * 2, 0.2, seed, 0.09);
  });
  groundRing(x, z, { r0: radius * 0.5, r1: radius * 1.5, w0: 0.6, life: 0.32, color: pal.main, edge: pal.hot, sides: 14, jag: 0.3 });
  shards(x, y + 0.5, z, pal.main, 22, 9, 0.12, 0.8, { up: 9, grav: -9 });
  shards(x, y + 0.3, z, pal.dark, 14, 6, 0.14, 1.0, { up: 6, grav: -6 });
}
/** A scorched patch that stays a while after fire: black with a cooling rim. */
export function scorch(x: number, z: number, r: number, life: number, pal: Pal) {
  const seed = Math.floor(Math.random() * 100), main = rgb(pal.main), dark = rgb('#0d0907');
  add(life, (k) => {
    const close = 1 - clamp01((k - 0.75) / 0.25);
    discGround(x, z, r * close, 9, dark, 0.2, 0.35, seed);
    if (k < 0.5) ringGround(x, z, r * 0.8, 0.12 * (1 - k * 2), 9, mul(main, 0.8 - k), 0.2, 0.35, seed, 0.085);
  });
}

/** The ash nova: a ring of flame tongues thrown outward. */
export function nova(x: number, z: number, radius: number, pal: Pal) {
  const main = rgb(pal.main), hot = mul(rgb(pal.hot), 1.3), seed = Math.floor(Math.random() * 100), y = gy(x, z);
  add(0.42, (k) => {
    const r = 0.6 + (radius - 0.6) * easeOut(k * 1.25);
    tongues(x, y, z, r, 2.1 * (1 - k) ** 0.7, 16, 0.3, seed, main, hot, 1.6);
    tongues(x, y, z, r * 0.7, 1.2 * (1 - k), 9, 1.1, seed + 30, mul(main, 0.55), main, 1.4);
  });
  groundRing(x, z, { r0: 0.6, r1: radius, w0: 0.9, w1: 0.05, life: 0.36, color: pal.main, edge: pal.hot, sides: 18, jag: 0.3 });
  groundRing(x, z, { r0: radius * 0.96, r1: radius, w0: 0.28, life: 1.3, color: '#0d0907', sides: 18, jag: 0.3, delay: 0.3 });
  shards(x, y + 0.4, z, pal.main, 26, 13, 0.11, 0.55, { up: 2.5, flat: true });
  shards(x, y + 0.4, z, pal.dark, 16, 9, 0.14, 0.9, { up: 3, grav: -6, flat: true });
}

/** The cinder lance: a long spear of fire that shoots out, holds a beat, and thins away over a burning seam. */
export function lance(x: number, y: number, z: number, dx: number, dz: number, len: number, pal: Pal) {
  const main = rgb(pal.main), hot = mul(rgb(pal.hot), 1.4), seed = Math.floor(Math.random() * 100);
  add(0.42, (k, f) => {
    const out = easeOut(f.t / 0.07), thin = 1 - clamp01((k - 0.35) / 0.65), L = len * out;
    spike(x, y, z, x + dx * L, y, z + dz * L, 0.4 * thin, 4, hot, 0.785, true, 0.06);
    for (let i = 0; i < 3; i++) {
      const a = i * 2.094 + f.t * 20, r = 0.75 * thin, ox = -dz * Math.cos(a) * r, oy = Math.sin(a) * r, oz = dx * Math.cos(a) * r, u = 0.08 + 0.1 * i;
      air.tri(x + dx * L * u + ox, y + oy, z + dz * L * u + oz, x + dx * L * u, y, z + dz * L * u, x + dx * L * (0.6 + 0.12 * i) + ox * 0.3, y + oy * 0.3, z + dz * L * (0.6 + 0.12 * i) + oz * 0.3, i === 1 ? mul(main, 0.6) : main);
    }
  });
  // the seam it burns into the ground
  add(1.5, (k, f) => {
    const w = 0.5 * (1 - k), n = Math.max(3, Math.floor(len / 1.1));
    stripGround(x + dx * 0.8, z + dz * 0.8, x + dx * len, z + dz * len, w, w * 0.4, rgb('#0d0907'));
    if (k < 0.6) stripGround(x + dx * 0.8, z + dz * 0.8, x + dx * len, z + dz * len, w * 0.4, w * 0.1, mul(main, 1 - k * 1.5), 0.085);
    for (let i = 0; i < n; i++) { const u = (i + 0.5) / n, px = x + dx * len * u, pz = z + dz * len * u; tongues(px, gy(px, pz), pz, 0.2, 1.3 * (1 - k) * Math.min(1, f.t * 12), 3, i * 1.3, seed + i * 4, main, hot, 1.8); }
  });
  shards(x + dx * 1.2, y, z + dz * 1.2, pal.main, 12, 14, 0.1, 0.4, { dx, dz, spread: 0.3, up: 1.5 });
}

/** Flames left burning along a line (the ember step's path). */
export function burnLine(x0: number, z0: number, x1: number, z1: number, life: number, pal: Pal) {
  const main = rgb(pal.main), hot = mul(rgb(pal.hot), 1.3), seed = Math.floor(Math.random() * 100);
  const len = Math.hypot(x1 - x0, z1 - z0), n = Math.max(2, Math.round(len / 0.75));
  add(life, (k, f) => {
    const w = 0.4 * (1 - k * k);
    stripGround(x0, z0, x1, z1, w * 0.6, w, rgb('#0d0907'));
    for (let i = 0; i < n; i++) {
      const u = (i + 0.5) / n, px = x0 + (x1 - x0) * u, pz = z0 + (z1 - z0) * u;
      const lit = clamp01((f.t - u * 0.08) * 14);
      tongues(px, gy(px, pz), pz, 0.16, 1.15 * lit * (1 - k) ** 0.6, 3, i * 1.9 + f.t, seed + i * 5, main, hot, 1.7);
    }
  });
}
/** Ember step: the body goes to cinders here... */
export function blinkOut(x: number, y: number, z: number, pal: Pal) {
  const main = rgb(pal.main), dark = rgb(pal.dark);
  add(0.22, (k) => { spike(x, y, z, x, y + 2.6 * (1 - k), z, 0.5 * (1 - k), 4, k < 0.4 ? main : dark, k * 9); });
  shards(x, y + 1.2, z, pal.dark, 16, 4, 0.13, 0.6, { up: 3, grav: -4 });
  shards(x, y + 1.0, z, pal.main, 10, 5, 0.09, 0.45, { up: 4, grav: -3 });
}
/** ...and comes back together there. */
export function blinkIn(x: number, y: number, z: number, pal: Pal) {
  groundRing(x, z, { r0: 1.7, r1: 0.3, w0: 0.1, w1: 0.4, life: 0.2, color: pal.main, sides: 10, ease: false });
  shards(x, y + 1.1, z, pal.main, 10, 6, 0.09, 0.4, { up: 2 });
  const hot = mul(rgb(pal.hot), 1.3);
  add(0.14, (k) => star(x, y + 1.2, z, 1.5 * (1 - k), hot, 0.12, 0.3));
}

/** A ring that stays under the hero while a buff runs (`left` returns the seconds remaining; the ring thins as it runs out). */
export function buffRing(pos: () => { x: number; y: number; z: number }, left: () => number, total: number, radius: number, pal: Pal, style: 'ember' | 'lantern' | 'cry') {
  const main = rgb(pal.main), hot = rgb(pal.hot), seed = Math.floor(Math.random() * 100);
  let emit = 0;
  add(total + 1, (_k, f, dt) => {
    const l = left();
    if (l <= 0) { f.dead = true; return; }
    const p = pos(), strength = Math.min(1, l / 1.2) * Math.min(1, f.t * 6);
    if (style === 'lantern') {
      // a wide cold ring with grave ticks, and a pulse that walks outward
      ringGround(p.x, p.z, radius, 0.13 * strength, 12, mul(main, 0.8), f.t * 0.5);
      for (let i = 0; i < 6; i++) { const a = f.t * 0.5 + (i / 6) * 6.283; stripGround(p.x + Math.sin(a) * (radius - 0.55), p.z + Math.cos(a) * (radius - 0.55), p.x + Math.sin(a) * (radius - 0.1), p.z + Math.cos(a) * (radius - 0.1), 0.07 * strength, 0.07 * strength, mul(main, 0.8)); }
      const u = (f.t * 1.1) % 1;
      ringGround(p.x, p.z, radius * u, 0.22 * (1 - u) * strength, 12, mul(hot, 0.7), f.t * 0.5);
      emit += dt;
      if (emit > 0.09) { emit = 0; const a = Math.random() * 6.283, d = Math.random() * radius * 0.5; shards(p.x + Math.sin(a) * d, p.y + 0.2, p.z + Math.cos(a) * d, pal.main, 1, 0.3, 0.07, 0.9, { up: 2.2, grav: 0.5 }); }
    } else if (style === 'ember') {
      ringGround(p.x, p.z, radius, 0.1 * strength, 10, main, -f.t * 1.6);
      tongues(p.x, p.y, p.z, radius, 0.55 * strength, 6, -f.t * 1.6, seed, mul(main, 0.8), hot, 0.5);
      emit += dt;
      if (emit > 0.07) { emit = 0; shards(p.x + (Math.random() - 0.5), p.y + 0.3 + Math.random() * 1.6, p.z + (Math.random() - 0.5), pal.main, 1, 0.5, 0.06, 0.6, { up: 2.8, grav: 1 }); }
    } else {
      const u = (f.t * 0.9) % 1;
      ringGround(p.x, p.z, radius, 0.09 * strength, 8, main, f.t);
      ringGround(p.x, p.z, radius + u * 0.9, 0.14 * (1 - u) * strength, 8, mul(main, 0.7), f.t);
    }
  });
}

/** Ash ward: plates of packed ash standing around the mage while he holds the block. */
export function wardPlates(pos: () => { x: number; y: number; z: number }, on: () => boolean, pal: Pal): { flash(): void } {
  const dark = rgb('#3b322c'), mid = rgb('#57493f'), edge = rgb(pal.main), hot = mul(rgb(pal.hot), 1.3);
  let up = 0, flashT = 0;
  const fx = add(1e9, (_k, _f, dt) => {
    up = clamp01(up + (on() ? dt * 9 : -dt * 7));
    flashT = Math.max(0, flashT - dt);
    if (up <= 0) return;
    const p = pos(), N = 6, R = 1.3, h = 1.55 * easeOut(up), spin = clock * 1.4;
    for (let i = 0; i < N; i++) {
      const a = spin + (i / N) * 6.283, s = Math.sin(a), c = Math.cos(a), hw = 0.36;
      const cx = p.x + s * R, cz = p.z + c * R, tx = c * hw, tz = -s * hw, y0 = p.y + 0.2 + 0.08 * Math.sin(clock * 3 + i), y1 = y0 + h;
      const body = flashT > 0 ? hot : i % 2 ? dark : mid;
      // a tall six-cornered plate
      air.quad(cx - tx, y0 + 0.2, cz - tz, cx + tx, y0 + 0.2, cz + tz, cx + tx, y1 - 0.25, cz + tz, cx - tx, y1 - 0.25, cz - tz, body);
      air.tri(cx - tx, y0 + 0.2, cz - tz, cx + tx, y0 + 0.2, cz + tz, cx, y0, cz, body);
      air.tri(cx - tx, y1 - 0.25, cz - tz, cx + tx, y1 - 0.25, cz + tz, cx, y1, cz, body);
      // an ember seam down the middle
      const ox = s * 0.02, oz = c * 0.02;
      air.quad(cx - tx * 0.12 + ox, y0 + 0.3, cz - tz * 0.12 + oz, cx + tx * 0.12 + ox, y0 + 0.3, cz + tz * 0.12 + oz, cx + tx * 0.12 + ox, y1 - 0.35, cz + tz * 0.12 + oz, cx - tx * 0.12 + ox, y1 - 0.35, cz - tz * 0.12 + oz, edge);
    }
    ringGround(p.x, p.z, R, 0.1 * up, 6, edge, spin + 0.52);
  });
  fx.keep = true;
  return { flash() { flashT = 0.12; } };
}

/** A burst of flat wedges thrown forward from a point (shield bash, a parry). */
export function bashBurst(x: number, y: number, z: number, face: number, pal: Pal, size = 1) {
  const pale = rgb(pal.pale), hot = mul(rgb(pal.hot), 1.2), seed = Math.random() * 100;
  add(0.16, (k) => {
    for (let i = 0; i < 5; i++) {
      const a = face + (i - 2) * 0.42, el = (hash(seed + i) - 0.3) * 0.6, r0 = 0.3 + 1.2 * k * size, r1 = (0.9 + 1.9 * easeOut(k)) * size, w = 0.2 * (1 - k) * size;
      const sx = Math.sin(a), sz = Math.cos(a);
      air.tri(x + sx * r0 - sz * w, y + el * r0, z + sz * r0 + sx * w, x + sx * r0 + sz * w, y + el * r0, z + sz * r0 - sx * w, x + sx * r1, y + el * r1, z + sz * r1, i % 2 ? hot : pale);
    }
  });
  shards(x, y, z, pal.pale, 8, 10, 0.09, 0.3, { dx: Math.sin(face), dz: Math.cos(face), spread: 0.7, up: 2 });
}

/** A hard-edged mark under the enemy a ranged skill will go for. Call every frame with the target (or null). */
export function aimMark(t: { x: number; z: number; r: number } | null, pal: Pal) {
  aimT = t ? { x: t.x, z: t.z, r: t.r } : null;
  aimHex = pal.main;
}
let aimT: { x: number; z: number; r: number } | null = null, aimHex = '#ffffff';
const nowRings = new Float32Array(16 * 6), nowCols: RGB[] = [];
let nowN = 0;
/** A ring drawn for one frame (aim previews). Call every frame while it should show. */
export function ringNow(x: number, z: number, r: number, w: number, hex: string, sides = 14, rot = 0) {
  if (nowN >= 16) return;
  nowRings.set([x, z, r, w, sides, rot], nowN * 6); nowCols[nowN++] = rgb(hex);
}
/** A short flash of flame tongues at a point (a kindled staff, a burning enemy). */
export function flare(x: number, y: number, z: number, r: number, h: number, life: number, pal: Pal, n = 5) {
  const main = rgb(pal.main), hot = mul(rgb(pal.hot), 1.3), seed = Math.floor(Math.random() * 100);
  add(life, (k) => tongues(x, y, z, r, h * (1 - k), n, k * 3, seed, main, hot, 1.2));
}
