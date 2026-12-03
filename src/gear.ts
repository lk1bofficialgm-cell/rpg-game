// Held gear for the rust-look hero: painted weapons and shields turned into solid low-poly props.
// Each prop is a painted cut-out (public/models/gear/<kind>.png) whose traced outline (gear.json, written by the
// cut-out script) is extruded to a small thickness: the painting on both faces, a dark rim, chunky texels.
// Props hang from the grip sockets that herohands.ts adds to the hero's hands ('gripR', 'gripL').

import * as THREE from 'three';

export type WeaponKind = 'short' | 'long' | 'great' | 'ember' | 'axe' | 'star' | 'staff' | 'scythe';
export type ShieldKind = 'round' | 'kite';
type Art = 'short' | 'long' | 'great' | 'staff' | 'axe' | 'star' | 'round' | 'kite' | 'scythe';
type Meta = { grip: [number, number]; gw: number; w: number; h: number; outline: [number, number][]; holes: [number, number][][]; rim: number[]; glow: boolean };

/** How each prop is built. `len` is the full painted length in hero units (the hero is 2.45 tall); `depth` the slab thickness. */
const SPEC: Record<WeaponKind | ShieldKind, { art: Art; len: number; depth: number; bevel: number; glow?: boolean; tex?: string }> = {
  short: { art: 'short', len: 1.12, depth: 0.03, bevel: 0.012 },
  long: { art: 'long', len: 1.62, depth: 0.03, bevel: 0.012 },
  great: { art: 'great', len: 2.2, depth: 0.045, bevel: 0.016, tex: 'great_c' }, // the same slab gone cold: cracks sooted over
  ember: { art: 'great', len: 2.2, depth: 0.045, bevel: 0.016, glow: true },
  axe: { art: 'axe', len: 1.55, depth: 0.05, bevel: 0.014 },
  star: { art: 'star', len: 1.72, depth: 0.03, bevel: 0.012, glow: true },
  staff: { art: 'staff', len: 2.3, depth: 0.05, bevel: 0.012, glow: true },
  scythe: { art: 'scythe', len: 2.6, depth: 0.05, bevel: 0.012, glow: true }, // the Gravewarden's two-handed scythe (cut with tools/gearcut.py add)
  round: { art: 'round', len: 0.68, depth: 0.03, bevel: 0.03 }, // was 0.8: from the front it hid the whole torso
  kite: { art: 'kite', len: 1.02, depth: 0.03, bevel: 0.03 },
};

/**
 * Where a prop sits in its socket. Weapons: `twist` turns the blade about its own length, `tilt` leans it (x, z).
 * Shields: where the centre sits in the left grip socket, which socket direction is the shield's top, `spin` about its face, `lean` tips the top back.
 * Exposed so the look can be tuned from the debug console.
 */
export const GEAR_TUNE = {
  lift: 0.5, // how much of the paint glows by itself, same idea as the hero's `lift`
  // twist: at the gameplay camera the blade turns a little to show its flat; up close it stays square to the knuckles
  weapon: { twist: -0.5, tiltX: 0, tiltZ: 0, y: 0 },
  // the clips carry the shield with its face along the left socket's +Y and its top along `up`. The left fist sits in front of
  // the chest in Idle, Walk, Run and Block alike, so the carry is done here: at rest the shield rides low on the outside of the
  // forearm, its face turned out (`out`, about the socket's X), and the body shows; blocking brings it forward over the chest.
  shield: {
    pos: [-0.03, 0.1, 0.04] as [number, number, number], up: [0.64, 0, -0.77] as [number, number, number], lean: 0, spin: 0,
    rest: { pos: [-0.2, 0.02, 0.2] as [number, number, number], out: 0.75, size: 0.9 },
    guard: { pos: [-0.1, 0.2, 0.02] as [number, number, number], out: 0.05, size: 1.08 },
  },
  /** at the gameplay camera: extra width and thickness for weapons (on top of GEAR_VIEW.scale), extra glow */
  far: { width: 1.4, depth: 2.4, glow: 1.45 },
  /** body clearance (hero units): a held weapon is swung clear of a capsule round the spine this thick */
  body: 0.24,
};

/**
 * Set every frame by herolook.ts. `far` 0 up close .. 1 at the gameplay camera; `scale` the prop size; `guard` 0 at rest .. 1 blocking.
 * At the gameplay camera a sword is 1-3 px wide, so props are drawn up to ~24% bigger there and true size in close-ups.
 */
export const GEAR_VIEW = { far: 0, scale: 1, guard: 0 };

/** Which painted weapon stands for the equipped weapon (loot base name / legendary power) or, without one, the forged sword. */
export function weaponFor(weaponName: string | undefined, power: string | undefined, tier: number): WeaponKind {
  if (power === 'emberfall') return 'ember';
  const n = (weaponName ?? '').toLowerCase();
  if (n.includes('sabre')) return 'long';
  if (n.includes('broadsword')) return 'great';
  if (n.includes('war blade')) return 'axe';
  if (n.includes('runeblade')) return 'star';
  if (n.includes('longsword')) return 'long';
  if (n.includes('staff')) return 'staff';
  return (['short', 'long', 'ember', 'star'] as const)[Math.max(0, Math.min(3, tier))];
}
export const shieldFor = (armorTier: number): ShieldKind => (armorTier >= 2 ? 'kite' : 'round');

const BASE = `${import.meta.env.BASE_URL}models/gear/`;
let meta: Record<Art, Meta> | null = null;
let loading: Promise<boolean> | null = null;
const tex = new Map<string, THREE.Texture>();
const geos = new Map<string, THREE.BufferGeometry>();
const mats = new Map<string, THREE.Material[]>();

function texture(file: string): THREE.Texture {
  let t = tex.get(file);
  if (!t) {
    t = new THREE.TextureLoader().load(BASE + file);
    t.colorSpace = THREE.SRGBColorSpace;
    t.magFilter = THREE.NearestFilter; // crunchy texels, like the hero
    t.minFilter = THREE.NearestMipmapLinearFilter;
    tex.set(file, t);
  }
  return t;
}

/** Fetch the outlines (and warm the textures). Resolves false when the files are missing: the hero then simply holds nothing. */
export function loadGear(): Promise<boolean> {
  loading ??= fetch(`${BASE}gear.json`).then((r) => (r.ok ? r.json() : Promise.reject(new Error('no gear')))).then((j) => {
    meta = j as Record<Art, Meta>;
    return true;
  }).catch(() => false);
  return loading;
}
export const gearReady = () => !!meta;

/**
 * The solid shape: outline extruded along Z, grip point at the origin, length along +Y.
 * Triangles are sorted into three groups: 0 front face, 1 back face, 2 rim (bevel and wall).
 */
function geometry(kind: WeaponKind | ShieldKind): THREE.BufferGeometry {
  const s = SPEC[kind], m = meta![s.art];
  const key = `${s.art}:${s.len}`;
  const had = geos.get(key);
  if (had) return had;
  const L = s.len, WL = (L * m.w) / m.h;
  const pt = ([u, v]: [number, number]) => new THREE.Vector2((u - m.grip[0]) * WL, (v - m.grip[1]) * L);
  const shape = new THREE.Shape(m.outline.map(pt));
  for (const h of m.holes) shape.holes.push(new THREE.Path(h.map(pt)));
  const ex = new THREE.ExtrudeGeometry(shape, { depth: s.depth, bevelEnabled: true, bevelThickness: s.bevel, bevelSize: s.bevel, bevelOffset: -s.bevel, bevelSegments: 1, curveSegments: 1 });
  ex.translate(0, 0, -s.depth / 2);
  const src = ex.index ? ex.toNonIndexed() : ex;
  const P = src.getAttribute('position') as THREE.BufferAttribute;
  const tri = P.count / 3;
  const order: number[][] = [[], [], []];
  const a = new THREE.Vector3(), b = new THREE.Vector3(), c = new THREE.Vector3(), n = new THREE.Vector3();
  const zFace = s.depth / 2 + s.bevel - 1e-5;
  for (let i = 0; i < tri; i++) {
    a.fromBufferAttribute(P, i * 3); b.fromBufferAttribute(P, i * 3 + 1); c.fromBufferAttribute(P, i * 3 + 2);
    const flat = Math.abs(a.z) >= zFace && Math.abs(a.z + b.z) >= zFace * 2 - 1e-4 && Math.abs(a.z + c.z) >= zFace * 2 - 1e-4;
    n.crossVectors(b.sub(a), c.sub(a));
    if (n.lengthSq() < 1e-14) continue; // slivers
    order[flat ? (a.z > 0 ? 0 : 1) : 2].push(i);
  }
  const count = order[0].length + order[1].length + order[2].length;
  const pos = new Float32Array(count * 9), uv = new Float32Array(count * 6);
  const g = new THREE.BufferGeometry();
  let o = 0;
  order.forEach((list, gi) => {
    g.addGroup(o * 3, list.length * 3, gi);
    for (const i of list) {
      for (let k = 0; k < 3; k++) {
        const x = P.getX(i * 3 + k), y = P.getY(i * 3 + k);
        pos.set([x, y, P.getZ(i * 3 + k)], o * 9 + k * 3);
        // the painting is projected straight through the slab, so the rim takes the colour of the paint's own edge
        uv.set([x / WL + m.grip[0], y / L + m.grip[1]], o * 6 + k * 2);
      }
      o++;
    }
  });
  g.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  g.setAttribute('uv', new THREE.BufferAttribute(uv, 2));
  g.computeVertexNormals(); // non-indexed: flat facets
  g.computeBoundingSphere();
  ex.dispose();
  geos.set(key, g);
  return g;
}

const loadImg = (file: string) => new Promise<HTMLImageElement>((ok, no) => { const i = new Image(); i.onload = () => ok(i); i.onerror = no; i.src = BASE + file; });
const lin2s = (o: number) => Math.round(255 * (o <= 0.0031308 ? o * 12.92 : 1.055 * Math.pow(o, 1 / 2.4) - 0.055));
const s2lin = (c: number) => { c /= 255; return c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4); };
const canvasTex = (c: HTMLCanvasElement, like: THREE.Texture) => {
  const t = new THREE.CanvasTexture(c);
  t.colorSpace = THREE.SRGBColorSpace; t.magFilter = THREE.NearestFilter; t.minFilter = like.minFilter;
  return t;
};

/**
 * The weapon's glow layer, drawn once in a canvas: the paint at quarter strength (or the painted hot parts, for glowing
 * weapons) plus a thin pale glint along both edges of the blade, so the blade reads as steel against dark ground even
 * when it is two pixels wide. The material multiplies it by 4×lift, so the glint comes out as a clear pale line.
 */
function glintMap(kind: WeaponKind, into: THREE.MeshStandardMaterial) {
  const s = SPEC[kind], m = meta![s.art], hot = !!(s.glow && m.glow);
  const blade = kind !== 'staff'; // the staff has no edge: its lantern glows instead
  Promise.all([loadImg(`${s.tex ?? s.art}.png`), hot ? loadImg(`${s.art}_e.png`) : Promise.resolve(null)]).then(([img, eImg]) => {
    const w = img.width, h = img.height;
    const cv = document.createElement('canvas'); cv.width = w; cv.height = h;
    const g = cv.getContext('2d', { willReadFrequently: true });
    if (!g) return;
    g.drawImage(img, 0, 0);
    const paint = g.getImageData(0, 0, w, h).data;
    let glow: Uint8ClampedArray | null = null;
    if (eImg) { g.clearRect(0, 0, w, h); g.drawImage(eImg, 0, 0, w, h); glow = g.getImageData(0, 0, w, h).data; }
    const out = g.createImageData(w, h), o = out.data;
    const R = Math.max(2, Math.round(h / 170)); // edge width in texels (3 on the 512-tall paintings)
    const top = Math.round((1 - m.grip[1] - 0.1) * h); // rows above this (in the image) are blade: the grip and guard get no glint
    const op = (x: number, y: number) => x >= 0 && y >= 0 && x < w && y < h && paint[(y * w + x) * 4 + 3] > 110;
    for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
      const i = (y * w + x) * 4;
      if (glow) { o[i] = glow[i]; o[i + 1] = glow[i + 1]; o[i + 2] = glow[i + 2]; }
      else for (let k = 0; k < 3; k++) o[i + k] = lin2s(s2lin(paint[i + k]) * 0.25);
      o[i + 3] = 255;
      if (!blade || y >= top || !op(x, y)) continue;
      let edge = false;
      for (let d = 1; d <= R && !edge; d++) edge = !op(x - d, y) || !op(x + d, y) || !op(x, y - d) || !op(x, y + d);
      if (!edge) continue;
      // pale steel, a touch warmer on rust; cold blue on the star-steel blade
      const c = kind === 'star' ? [0.42, 0.55, 0.62] : [0.36, 0.34, 0.3];
      for (let k = 0; k < 3; k++) o[i + k] = Math.max(o[i + k], lin2s(c[k]));
    }
    g.putImageData(out, 0, 0);
    into.emissiveMap = canvasTex(cv, into.map!);
    into.needsUpdate = true;
  }).catch(() => { /* keeps the plain paint as its glow */ });
}

/** The back of a shield: plain dark planks, an iron band round the edge, two leather straps and the boss plate's back. */
function shieldBack(kind: ShieldKind, into: THREE.MeshStandardMaterial) {
  const m = meta![SPEC[kind].art];
  const w = m.w, h = m.h;
  const cv = document.createElement('canvas'); cv.width = w; cv.height = h;
  const g = cv.getContext('2d');
  if (!g) return;
  g.fillStyle = '#2a2019'; g.fillRect(0, 0, w, h);
  // planks with seams and a little grain
  const pw = w / 6;
  let seed = 11;
  const rnd = () => ((seed = (seed * 16807) % 2147483647) / 2147483647);
  for (let i = 0; i < 7; i++) {
    const v = 0.85 + rnd() * 0.3;
    g.fillStyle = `rgb(${Math.round(44 * v)},${Math.round(33 * v)},${Math.round(25 * v)})`;
    g.fillRect(i * pw, 0, pw, h);
    g.fillStyle = '#120d0a'; g.fillRect(i * pw - 1, 0, 3, h);
    for (let k = 0; k < 14; k++) { g.fillStyle = `rgba(16,11,8,${0.25 + rnd() * 0.3})`; g.fillRect(i * pw + rnd() * pw, rnd() * h, 2, 8 + rnd() * 40); }
  }
  const P = m.outline.map(([u, v]) => [u * w, (1 - v) * h] as [number, number]);
  const path = () => { g.beginPath(); P.forEach(([x, y], i) => (i ? g.lineTo(x, y) : g.moveTo(x, y))); g.closePath(); };
  // the iron band
  path(); g.lineJoin = 'round'; g.strokeStyle = '#1f1d1b'; g.lineWidth = w * 0.1; g.stroke();
  path(); g.strokeStyle = '#3a342e'; g.lineWidth = w * 0.035; g.stroke();
  // straps across the middle, with studs
  const cy = (1 - m.grip[1]) * h;
  for (const dy of [-0.13, 0.13]) {
    const y = cy + dy * h;
    g.fillStyle = '#3d2a1b'; g.fillRect(w * 0.22, y - h * 0.035, w * 0.56, h * 0.07);
    g.fillStyle = '#5a412b'; g.fillRect(w * 0.22, y - h * 0.035, w * 0.56, h * 0.012);
    g.fillStyle = '#4d4842';
    for (const x of [0.25, 0.75]) { g.beginPath(); g.arc(w * x, y, w * 0.018, 0, Math.PI * 2); g.fill(); }
  }
  // back of the boss plate (round) / the grip bar (kite)
  g.fillStyle = '#1c1a18'; g.beginPath(); g.arc(w * 0.5, cy, w * (kind === 'round' ? 0.12 : 0.07), 0, Math.PI * 2); g.fill();
  into.map = canvasTex(cv, into.map!);
  into.emissiveMap = into.map;
  into.color.setScalar(1);
  into.needsUpdate = true;
}

function materials(kind: WeaponKind | ShieldKind): THREE.Material[] {
  const had = mats.get(kind);
  if (had) return had;
  const s = SPEC[kind], m = meta![s.art];
  const map = texture(`${s.tex ?? s.art}.png`);
  const hot = s.glow && m.glow; // glowing cracks / cold edge: an emissive map with the hot parts at full strength
  const eMap = hot ? texture(`${s.art}_e.png`) : map;
  const shield = kind === 'round' || kind === 'kite';
  const mk = (shade: number, lift: number, quarter: boolean) => {
    const mt = new THREE.MeshStandardMaterial({ map, color: new THREE.Color(shade, shade, shade), metalness: 0, roughness: 0.85, emissiveMap: quarter ? eMap : map });
    mt.emissive.setScalar(quarter ? lift / 0.25 : lift); // the emissive map holds the paint at quarter strength, so its hot parts come out over-bright and bloom
    mt.userData.baseEmissive = mt.emissive.clone();
    mt.userData.baseIntensity = 1;
    return mt;
  };
  const k = GEAR_TUNE.lift;
  let rim: THREE.MeshStandardMaterial;
  if (shield) rim = mk(0.6, k * 0.6, false); // the painted iron band wraps over the thick edge
  else { // weapons: one dark colour sampled from the paint's own edge, so the slab reads as a clean inked outline
    const c = new THREE.Color().setRGB(m.rim[0] / 255, m.rim[1] / 255, m.rim[2] / 255, THREE.SRGBColorSpace).multiplyScalar(1.5);
    rim = new THREE.MeshStandardMaterial({ color: c, metalness: 0, roughness: 0.85, emissive: c.clone().multiplyScalar(k * 0.6) });
    rim.userData.baseEmissive = rim.emissive.clone(); rim.userData.baseIntensity = 1;
  }
  let face: THREE.MeshStandardMaterial, back: THREE.MeshStandardMaterial;
  if (shield) {
    face = mk(1, k * 1.3, false);
    back = mk(0.8, k * 0.5, false);
    shieldBack(kind as ShieldKind, back);
  } else {
    face = back = mk(1, k, true); // quarter-strength glow layer (the painted hot parts, or the paint) until the glint map is drawn
    glintMap(kind as WeaponKind, face);
  }
  const out = [face, back, rim];
  mats.set(kind, out);
  return out;
}

/** A fresh mesh of one prop (geometry and materials are shared). Null until loadGear() has finished. */
export function makeProp(kind: WeaponKind | ShieldKind): THREE.Mesh | null {
  if (!meta || !meta[SPEC[kind].art]) return null;
  const mesh = new THREE.Mesh(geometry(kind), materials(kind));
  mesh.name = `gear-${kind}`;
  mesh.castShadow = true;
  mesh.frustumCulled = false; // rides a skinned hand: the rest-pose bounds are meaningless
  return mesh;
}
export const propLength = (kind: WeaponKind | ShieldKind) => SPEC[kind].len;
/** How far the weapon reaches past the fist, in hero units. */
export const reachOf = (kind: WeaponKind) => SPEC[kind].len * (1 - (meta?.[SPEC[kind].art].grip[1] ?? 0.2));

const _p = new THREE.Vector3(), _s = new THREE.Vector3(), _d = new THREE.Vector3(), _h = new THREE.Vector3(), _t = new THREE.Vector3();
const _q = new THREE.Quaternion(), _w = new THREE.Quaternion(), _w2 = new THREE.Quaternion();
const _a = new THREE.Vector3(), _b = new THREE.Vector3(), _o = new THREE.Vector3(), _q2 = new THREE.Vector3(), _x = new THREE.Vector3(1, 0, 0), _c = new THREE.Vector3();
function closestOnSeg(a: THREE.Vector3, b: THREE.Vector3, p: THREE.Vector3) {
  const ab = _c.copy(b).sub(a), t = THREE.MathUtils.clamp(p.clone().sub(a).dot(ab) / Math.max(1e-8, ab.lengthSq()), 0, 1);
  return ab.multiplyScalar(t).add(a);
}

/** The props one character holds. Call `set` again after the character's model was rebuilt or the equipment changed. */
export class GearRig {
  weapon: WeaponKind | null = null;
  shield: ShieldKind | null = null;
  private right = new THREE.Group();
  private left = new THREE.Group();
  private carry = new THREE.Group();
  private hips: THREE.Object3D | null = null;
  private neck: THREE.Object3D | null = null;
  constructor() { this.right.name = 'gear-right'; this.left.name = 'gear-left'; this.left.add(this.carry); }

  /** Put `weapon` in the right fist and `shield` on the left of `model` (a hero with grip sockets). Returns false if it has none. */
  set(model: THREE.Object3D, weapon: WeaponKind | null, shield: ShieldKind | null): boolean {
    const gR = model.getObjectByName('gripR'), gL = model.getObjectByName('gripL');
    this.right.removeFromParent(); this.left.removeFromParent();
    this.right.clear(); this.carry.clear(); this.right.quaternion.identity();
    this.hips = model.getObjectByName('Hips') ?? null;
    this.neck = model.getObjectByName('neck') ?? model.getObjectByName('Neck') ?? model.getObjectByName('Head') ?? null;
    this.weapon = this.shield = null;
    if (!meta || (!gR && !gL)) return false;
    const T = GEAR_TUNE;
    if (gR && weapon) {
      const w = makeProp(weapon);
      if (w) {
        w.rotation.set(T.weapon.tiltX, T.weapon.twist, T.weapon.tiltZ, 'YXZ');
        w.position.y = T.weapon.y;
        this.right.add(w); gR.add(this.right); this.weapon = weapon;
      }
    }
    if (gL && shield) {
      const sh = makeProp(shield);
      if (sh) {
        sh.position.set(...T.shield.pos);
        const N = new THREE.Vector3(0, 1, 0), U = new THREE.Vector3(...T.shield.up).normalize();
        sh.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(new THREE.Vector3().crossVectors(U, N), U, N));
        sh.rotateX(T.shield.lean); sh.rotateZ(T.shield.spin);
        this.carry.add(sh); gL.add(this.left); this.shield = shield;
        this.pose();
      }
    }
    return true;
  }
  /**
   * Call once per frame after the character's animation was updated. The borrowed clips carry the sword low and pointing down,
   * which would bury a long blade in the earth: when the tip would dip under `groundY` (world), the weapon is swung up about
   * the fist just far enough that the tip rests on the ground instead (a greatsword ends up trailing its point in the dirt).
   */
  update(groundY: number) {
    this.pose();
    const hold = this.right, sock = hold.parent;
    if (!sock || !this.weapon) return;
    sock.updateWorldMatrix(true, false);
    sock.matrixWorld.decompose(_p, _q, _s);
    const reach = reachOf(this.weapon) * _s.y * GEAR_VIEW.scale, h = _p.y - (groundY + 0.04);
    _d.set(0, 1, 0).applyQuaternion(_q); // where the blade points before any correction
    _w.identity();
    // keep the blade out of the body (the roll tucks the sword arm in): swing it about the fist until it clears the spine
    if (this.hips && this.neck) {
      const a = _a.setFromMatrixPosition(this.hips.matrixWorld), b = _b.setFromMatrixPosition(this.neck.matrixWorld);
      const r = GEAR_TUNE.body * _s.y, dir = _t.copy(_d);
      const hit = (dd: THREE.Vector3, out?: THREE.Vector3) => {
        let worst = Infinity;
        for (const f of [0.3, 0.5, 0.7, 0.9]) {
          _q2.copy(dd).multiplyScalar(reach * f).add(_p); // a point on the blade
          const c = closestOnSeg(a, b, _q2);
          const dist = _q2.distanceTo(c);
          if (dist < worst) { worst = dist; if (out) out.copy(_q2).sub(c); }
        }
        return worst < r;
      };
      if (hit(dir, _o)) {
        if (_o.lengthSq() < 1e-8) _o.copy(_p).sub(closestOnSeg(a, b, _p));
        _o.normalize();
        for (const k of [0.35, 0.7, 1.1, 1.7, 2.6, 4]) {
          _t.copy(_d).addScaledVector(_o, k).normalize();
          if (!hit(_t)) break;
        }
        _w.setFromUnitVectors(_d, _t);
        _d.copy(_t);
      }
    }
    const floor = h >= reach ? -1 : Math.max(-1, h / -reach); // lowest allowed vertical part of the blade direction
    if (_d.y < floor) {
      _h.set(_d.x, 0, _d.z);
      if (_h.lengthSq() < 1e-6) _h.set(0, 0, 1).applyQuaternion(_q).setY(0); // pointing straight down: fall toward the back of the hand
      _h.normalize();
      _t.copy(_h).multiplyScalar(Math.sqrt(1 - floor * floor)).setY(floor);
      _w.premultiply(_w2.setFromUnitVectors(_d, _t)); // world-space swing
    }
    hold.quaternion.copy(_q).invert().multiply(_w).multiply(_q);
  }

  /** Size and carry for the camera distance and the guard (GEAR_VIEW), every frame. */
  private pose() {
    const V = GEAR_VIEW, T = GEAR_TUNE, w = this.blade;
    if (w && this.weapon) {
      const far = V.far;
      if (this.weapon !== 'scythe') w.rotation.set(T.weapon.tiltX, T.weapon.twist * far, T.weapon.tiltZ, 'YXZ');
      // longer by `scale`, and wider and thicker still, so a blade pointing at the camera does not vanish
      w.scale.set(V.scale * (1 + (T.far.width - 1) * far), V.scale, 1 + (T.far.depth - 1) * far);
      const mt = (w.material as THREE.MeshStandardMaterial[])[0];
      const base = mt.userData.baseEmissive as THREE.Color | undefined;
      if (base && mt.emissive.r !== 0) mt.emissive.copy(base).multiplyScalar(1 + (T.far.glow - 1) * far);
    }
    if (this.shield) {
      const g = V.guard, R = T.shield.rest, G = T.shield.guard;
      this.carry.position.set(R.pos[0] + (G.pos[0] - R.pos[0]) * g, R.pos[1] + (G.pos[1] - R.pos[1]) * g, R.pos[2] + (G.pos[2] - R.pos[2]) * g);
      this.carry.quaternion.setFromAxisAngle(_x, R.out + (G.out - R.out) * g);
      this.carry.scale.setScalar((R.size + (G.size - R.size) * g) * (1 + (V.scale - 1) * 0.3));
    }
  }
  /** The weapon mesh in hand, if any. */
  get blade(): THREE.Mesh | null { return (this.right.children[0] as THREE.Mesh) ?? null; }
}
