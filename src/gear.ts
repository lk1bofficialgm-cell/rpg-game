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
  round: { art: 'round', len: 0.8, depth: 0.03, bevel: 0.035 },
  kite: { art: 'kite', len: 1.22, depth: 0.03, bevel: 0.035 },
};

/**
 * Where a prop sits in its socket. Weapons: `twist` turns the blade about its own length, `tilt` leans it (x, z).
 * Shields: where the centre sits in the left grip socket, which socket direction is the shield's top, `spin` about its face, `lean` tips the top back.
 * Exposed so the look can be tuned from the debug console.
 */
export const GEAR_TUNE = {
  lift: 0.5, // how much of the paint glows by itself, same idea as the hero's `lift`
  weapon: { twist: -0.5, tiltX: 0, tiltZ: 0, y: 0 }, // a slight twist shows more of the flat to the high gameplay camera
  // the borrowed knight clips carry the shield with its face along the left socket's +Y and its top along `up` (measured in Idle, Walk, Run, Block, Slash, Roll)
  shield: { pos: [-0.03, 0.1, 0.04] as [number, number, number], up: [0.64, 0, -0.77] as [number, number, number], lean: 0, spin: 0 },
};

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

function materials(kind: WeaponKind | ShieldKind): THREE.Material[] {
  const had = mats.get(kind);
  if (had) return had;
  const s = SPEC[kind], m = meta![s.art];
  const map = texture(`${s.tex ?? s.art}.png`);
  const hot = s.glow && m.glow; // glowing cracks / cold edge: an emissive map with the hot parts at full strength
  const eMap = hot ? texture(`${s.art}_e.png`) : map;
  const mk = (shade: number, lift: number) => {
    const mt = new THREE.MeshStandardMaterial({ map, color: new THREE.Color(shade, shade, shade), metalness: 0, roughness: 0.85, emissiveMap: eMap });
    mt.emissive.setScalar(hot ? lift / 0.25 : lift); // the emissive map holds the paint at quarter strength, so its hot parts come out over-bright and bloom
    mt.userData.baseEmissive = mt.emissive.clone();
    mt.userData.baseIntensity = 1;
    return mt;
  };
  const k = GEAR_TUNE.lift;
  const shield = kind === 'round' || kind === 'kite';
  let rim: THREE.MeshStandardMaterial;
  if (shield) rim = mk(0.6, k * 0.6); // the painted iron band wraps over the thick edge
  else { // weapons: one dark colour sampled from the paint's own edge, so the slab reads as a clean inked outline
    const c = new THREE.Color().setRGB(m.rim[0] / 255, m.rim[1] / 255, m.rim[2] / 255, THREE.SRGBColorSpace).multiplyScalar(1.5);
    rim = new THREE.MeshStandardMaterial({ color: c, metalness: 0, roughness: 0.85, emissive: c.clone().multiplyScalar(k * 0.6) });
    rim.userData.baseEmissive = rim.emissive.clone(); rim.userData.baseIntensity = 1;
  }
  const face = mk(1, shield ? k * 1.3 : k);
  const out = [face, shield ? mk(0.5, k * 0.45) : face, rim];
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
const _q = new THREE.Quaternion(), _w = new THREE.Quaternion();

/** The props one character holds. Call `set` again after the character's model was rebuilt or the equipment changed. */
export class GearRig {
  weapon: WeaponKind | null = null;
  shield: ShieldKind | null = null;
  private right = new THREE.Group();
  private left = new THREE.Group();
  constructor() { this.right.name = 'gear-right'; this.left.name = 'gear-left'; }

  /** Put `weapon` in the right fist and `shield` on the left of `model` (a hero with grip sockets). Returns false if it has none. */
  set(model: THREE.Object3D, weapon: WeaponKind | null, shield: ShieldKind | null): boolean {
    const gR = model.getObjectByName('gripR'), gL = model.getObjectByName('gripL');
    this.right.removeFromParent(); this.left.removeFromParent();
    this.right.clear(); this.left.clear(); this.right.quaternion.identity();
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
        this.left.add(sh); gL.add(this.left); this.shield = shield;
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
    const hold = this.right, sock = hold.parent;
    if (!sock || !this.weapon) return;
    sock.updateWorldMatrix(true, false);
    sock.matrixWorld.decompose(_p, _q, _s);
    const reach = reachOf(this.weapon) * _s.y, h = _p.y - (groundY + 0.04);
    _d.set(0, 1, 0).applyQuaternion(_q); // where the blade points before any correction
    const floor = h >= reach ? -1 : Math.max(-1, h / -reach); // lowest allowed vertical part of the blade direction
    if (_d.y >= floor) { hold.quaternion.identity(); return; }
    _h.set(_d.x, 0, _d.z);
    if (_h.lengthSq() < 1e-6) _h.set(0, 0, 1).applyQuaternion(_q).setY(0); // pointing straight down: fall toward the back of the hand
    _h.normalize();
    _t.copy(_h).multiplyScalar(Math.sqrt(1 - floor * floor)).setY(floor);
    _w.setFromUnitVectors(_d, _t); // world-space swing
    hold.quaternion.copy(_q).invert().multiply(_w).multiply(_q);
  }
  /** The weapon mesh in hand, if any. */
  get blade(): THREE.Mesh | null { return (this.right.children[0] as THREE.Mesh) ?? null; }
}
