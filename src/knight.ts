// Loads the rigged Royal Knight model and makes animated, recolorable copies of it.
import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { MeshoptDecoder } from 'three/examples/jsm/libs/meshopt_decoder.module.js';
import { clone as cloneSkinned } from 'three/examples/jsm/utils/SkeletonUtils.js';
import type { Model } from './models';

export interface KnightAsset { scene: THREE.Object3D; clips: Map<string, THREE.AnimationClip> }

export async function loadKnight(onProgress: (k: number) => void, file = 'knight'): Promise<KnightAsset> {
  const base = `${import.meta.env.BASE_URL}models/`;
  // Normally the .glb file; hosts that can't serve .glb get a base64 text copy instead.
  let bytes = await fetchBytes(`${base}${file}.glb`, onProgress);
  if (!bytes) {
    const text = await fetchBytes(`${base}${file}.b64.txt`, onProgress);
    if (!text) throw new Error('Knight model not found');
    const bin = atob(new TextDecoder().decode(text));
    const out = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
    bytes = out.buffer;
  }
  // knight.glb is meshopt-compressed (about 1 MB instead of 5.5 MB), so the loader needs the decoder.
  const gltf = await new GLTFLoader().setMeshoptDecoder(MeshoptDecoder).parseAsync(bytes, base);
  const drop: THREE.Object3D[] = [];
  gltf.scene.traverse((o) => {
    if (!(o as THREE.Mesh).isMesh) return;
    const m = o as THREE.Mesh;
    m.castShadow = true;
    m.receiveShadow = true;
    m.frustumCulled = false;
    const name = (m.material as THREE.Material).name;
    // The model ships standing on a display pedestal. Remove it.
    if (name === 'stone' || name === 'stone2') drop.push(m);
    if (name === 'gold') removeBelowFloor(m.geometry);
  });
  for (const m of drop) m.removeFromParent();
  const clips = new Map(gltf.animations.map((c) => [c.name, c]));
  // The armor-tier models call the sword swing "Combo"; the game asks for "Slash".
  const combo = clips.get('Combo');
  if (!clips.has('Slash') && combo) clips.set('Slash', combo);
  return { scene: gltf.scene, clips };
}

/** Per-material overrides, keyed by the model's material names (steel, gold, red, plume, blue...). */
export type Palette = Record<string, string | { color?: string; emissive?: string; ei?: number; metalness?: number; roughness?: number }>;

export const PALETTES: Record<string, Palette> = {
  hero: {},
  cursed: {
    steel: '#5d554b', steel2: '#3b342e', gold: '#6e5a3a', red: '#2b2230', red2: '#1a141e', blue: '#2e2a26', navy: '#1c1a18',
    plume: { color: '#5ff3ff', emissive: '#2fd3ff', ei: 1.4 }, plume2: '#1f8fa8', ruby: { color: '#5ff3ff', emissive: '#5ff3ff', ei: 2.5 },
  },
  brigand: {
    steel: '#6b5a48', steel2: '#4a3d30', gold: '#8a7448', red: '#3c5a2a', red2: '#22361a', plume: '#86c25a', plume2: '#4a7a3a',
    blue: '#5a3a20', navy: '#3a2614', ruby: { color: '#ffe14a', emissive: '#ffcc00', ei: 1.5 },
  },
  boneKnight: {
    steel: '#2c2c33', steel2: '#18181c', gold: '#8a1a1a', red: '#1a0a0a', red2: '#0a0505', blue: '#2a0a0a', navy: '#140505',
    plume: { color: '#ff3a2a', emissive: '#ff2a10', ei: 1.6 }, plume2: '#801010', ruby: { color: '#ff3020', emissive: '#ff2010', ei: 3 },
  },
  guardian: {
    steel: '#4a4470', steel2: '#2e2a4a', gold: '#b18cff', red: '#2a1a4a', red2: '#170e2a', blue: '#1a1440', navy: '#0e0a26',
    plume: { color: '#b18cff', emissive: '#8a5cff', ei: 1.6 }, plume2: '#4a2a8a', ruby: { color: '#c9a8ff', emissive: '#a87cff', ei: 3 },
  },
  elder: {
    steel: { color: '#ece6d8', metalness: 0.55, roughness: 0.35 }, steel2: '#c9c2b0', red: '#5a3a8a', red2: '#3a2460', plume: '#f4f4f4', plume2: '#c8c8d0', blue: '#5a3a8a', navy: '#2a1a4a',
  },
  healer: { steel: { color: '#e4edf5', metalness: 0.6, roughness: 0.3 }, steel2: '#b8c8d8', red: '#eef0f6', red2: '#b8c0d0', plume: '#7fd3ff', plume2: '#3f8cff', blue: '#3f8cff', navy: '#1a3a7a', gold: '#d8e4f0' },
  merchant: { steel: '#8a7050', steel2: '#5a4a34', red: '#2e8b57', red2: '#1a5a36', plume: '#f4d03f', plume2: '#c89a20', blue: '#2e8b57', navy: '#1a4a30' },
  smith: { steel: '#3d3d44', steel2: '#26262a', gold: { color: '#ff8c1a', emissive: '#ff5a00', ei: 0.4 }, red: '#4a3a2a', red2: '#2a2018', plume: '#ff6a00', plume2: '#a33a00', blue: '#4a3a2a', navy: '#2a2018' },
  guard: { red: '#2a4a8a', red2: '#1a2a5a', plume: '#3f6fd0', plume2: '#1f3f90', blue: '#8a1a1a', navy: '#4a0a0a' },
  kid: { red: '#e67e22', red2: '#a3561a', plume: '#f1c40f', plume2: '#c49a0a', blue: '#2c3e50', navy: '#1a2530' },
};

/** Looping gaits whose cycles line up (moves.ts starts every walk and run with the left foot landing). */
const LOCO = new Set(['Walk', 'Run', 'walk', 'run']);

// The model faces +Z, the same way as the rest of the game's characters.
export const KNIGHT_YAW = 0;

export class Knight {
  root = new THREE.Group();
  model: THREE.Object3D;
  mixer: THREE.AnimationMixer;
  mats: THREE.MeshStandardMaterial[] = [];
  byName = new Map<string, THREE.MeshStandardMaterial>();
  private actions = new Map<string, THREE.AnimationAction>();
  current = '';

  private palette: Palette;
  private outfit: Outfit;
  /** Some clips run longer than the game expects (e.g. "Combo" standing in for "Slash"); play them faster to fit. */
  private stretch = new Map<string, number>();

  constructor(asset: KnightAsset, palette: Palette = {}, scale = 1, outfit: Outfit = 'none') {
    this.palette = palette;
    this.outfit = outfit;
    this.model = this.build(asset);
    this.root.scale.setScalar(scale);
    this.mixer = new THREE.AnimationMixer(this.model);
    this.bindClips(asset);
  }

  /** Swap to another model with the same rig (e.g. a new armor tier), keeping position, scale and the current animation. */
  setAsset(asset: KnightAsset) {
    const playing = this.current;
    this.mixer.stopAllAction();
    this.root.remove(this.model);
    this.mats.length = 0;
    this.byName.clear();
    this.actions.clear();
    this.model = this.build(asset);
    this.mixer = new THREE.AnimationMixer(this.model);
    this.bindClips(asset);
    this.current = '';
    if (playing) this.play(playing);
  }

  private bindClips(asset: KnightAsset) {
    this.stretch.clear();
    for (const [name, clip] of asset.clips) {
      this.actions.set(name, this.mixer.clipAction(clip));
      if (clip.name !== name && name === 'Slash') this.stretch.set(name, clip.duration / 1.7);
    }
  }

  private build(asset: KnightAsset): THREE.Object3D {
    const model = cloneSkinned(asset.scene);
    model.rotation.y = KNIGHT_YAW;
    this.root.add(model);
    const palette = this.palette;
    const seen = new Map<THREE.Material, THREE.MeshStandardMaterial>();
    model.traverse((o) => {
      const mesh = o as THREE.Mesh;
      if (!mesh.isMesh) return;
      const src = mesh.material as THREE.MeshStandardMaterial;
      let mat = seen.get(src);
      if (!mat) {
        mat = src.clone();
        const p = palette[src.name];
        if (typeof p === 'string') mat.color.set(p);
        else if (p) {
          if (p.color) mat.color.set(p.color);
          if (p.emissive) { mat.emissive.set(p.emissive); mat.emissiveIntensity = p.ei ?? 1; }
          if (p.metalness !== undefined) mat.metalness = p.metalness;
          if (p.roughness !== undefined) mat.roughness = p.roughness;
        }
        mat.userData.baseEmissive = mat.emissive.clone();
        mat.userData.baseIntensity = mat.emissiveIntensity;
        seen.set(src, mat);
        this.mats.push(mat);
        this.byName.set(src.name, mat);
      }
      mesh.material = mat;
    });
    this.model = model;
    if (this.outfit !== 'none') dress(this, this.outfit);
    return model;
  }

  /** Cross-fade to an animation. `once` plays it a single time and holds the last frame. */
  play(name: string, o: { fade?: number; speed?: number; once?: boolean; restart?: boolean } = {}) {
    const a = this.actions.get(name);
    if (!a) return;
    a.timeScale = (o.speed ?? 1) * (this.stretch.get(name) ?? 1);
    if (name === this.current && !o.restart) return;
    const prev = this.actions.get(this.current);
    let fade = o.fade ?? 0.15;
    a.reset();
    a.setLoop(o.once ? THREE.LoopOnce : THREE.LoopRepeat, Infinity);
    a.clampWhenFinished = !!o.once;
    a.enabled = true;
    a.setEffectiveWeight(1);
    if (prev && prev !== a) {
      // walk <-> run: keep the stride phase (both cycles start as the left foot lands), so the feet do not jump
      if (LOCO.has(name) && LOCO.has(this.current)) a.time = (prev.time / prev.getClip().duration) * a.getClip().duration;
      // out of a moving loop into a one-shot: a 3-4 frame blend at least, or the legs pop
      else if (o.once && prev.loop === THREE.LoopRepeat && prev.getEffectiveWeight() > 0.5) fade = Math.max(fade, 0.1);
    }
    a.play();
    if (prev && prev !== a) prev.crossFadeTo(a, fade, false);
    else if (prev === a) a.fadeIn(0.05);
    this.current = name;
  }
  speed(s: number) { const a = this.actions.get(this.current); if (a) a.timeScale = s * (this.stretch.get(this.current) ?? 1); }
  has(name: string) { return this.actions.has(name); }
  progress() { const a = this.actions.get(this.current); return a ? a.time / a.getClip().duration : 0; }
  action(name: string) { return this.actions.get(name); }
  update(dt: number) { this.mixer.update(dt); }

  bone(name: string): THREE.Object3D | null {
    let found: THREE.Object3D | null = null;
    this.model.traverse((o) => { if (!found && o.name === name && (o as THREE.Bone).isBone) found = o; });
    return found;
  }
  /** Attach a prop placed in rest-pose model space (y up, facing +z) to a bone, so it follows animations. */
  attach(boneName: string, obj: THREE.Object3D) {
    const b = this.bone(boneName);
    if (!b) return;
    this.root.add(obj);
    this.root.updateMatrixWorld(true);
    b.attach(obj);
  }
  hide(names: string[]) {
    this.model.traverse((o) => {
      const m = o as THREE.Mesh;
      if (m.isMesh && names.includes((m.material as THREE.Material).name)) m.visible = false;
    });
  }
  private customBlade: THREE.Object3D | null = null;
  /**
   * Replace the sword's blade with `make(len, width)` (built along +Y from the guard).
   * The original blade is hidden; the new one is fitted to where it was and follows the hand.
   */
  swapBlade(make: (len: number, width: number) => THREE.Object3D, scale = 1.25) {
    if (this.customBlade) { this.customBlade.parent?.remove(this.customBlade); this.customBlade = null; }
    let blade: THREE.Mesh | null = null;
    this.model.traverse((o) => {
      const m = o as THREE.Mesh;
      if (!blade && m.isMesh && (m.material as THREE.Material).name === 'blade') blade = m;
    });
    if (!blade) return false;
    const bm = blade as THREE.Mesh;
    bm.geometry.computeBoundingBox();
    const box = bm.geometry.boundingBox!.clone();
    bm.updateWorldMatrix(true, false);
    // into model space (the space attach() expects)
    this.model.updateWorldMatrix(true, false);
    const toModel = new THREE.Matrix4().copy(this.model.matrixWorld).invert().multiply(bm.matrixWorld);
    box.applyMatrix4(toModel);
    const size = box.getSize(new THREE.Vector3());
    const axis = size.x >= size.y && size.x >= size.z ? 'x' : size.y >= size.z ? 'y' : 'z';
    const len = size[axis];
    const width = Math.max(0.02, [size.x, size.y, size.z].filter((_, i) => 'xyz'[i] !== axis).sort((a, b) => b - a)[0]);
    // the end nearest the hand is the guard
    const hand = new THREE.Vector3(HAND_R.x, HAND_R.y, HAND_R.z);
    const lo = box.min.clone(), hi = box.max.clone();
    const c = box.getCenter(new THREE.Vector3());
    const endA = c.clone(); endA[axis] = lo[axis];
    const endB = c.clone(); endB[axis] = hi[axis];
    const [base, tip] = endA.distanceTo(hand) < endB.distanceTo(hand) ? [endA, endB] : [endB, endA];
    const dir = tip.clone().sub(base).normalize();
    // anime blades are chunky: at least ~11% as wide as they are long
    const obj = make(len * scale, Math.max(width * 1.8, len * scale * 0.11));
    const holder = new THREE.Group();
    holder.add(obj);
    holder.position.copy(base);
    // blade's local +Y runs to the tip, local Z is the old blade's thin side (so the flat matches)
    const dims = [size.x, size.y, size.z];
    const thinI = dims.indexOf(Math.min(...dims));
    const thinV = new THREE.Vector3(thinI === 0 ? 1 : 0, thinI === 1 ? 1 : 0, thinI === 2 ? 1 : 0);
    const zA = thinV.sub(dir.clone().multiplyScalar(thinV.dot(dir))).normalize();
    const xA = new THREE.Vector3().crossVectors(dir, zA).normalize();
    holder.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(xA, dir, zA));
    // turn the flat of the blade toward the top-down camera so the shape reads
    obj.rotation.y = Math.PI / 2;
    bm.visible = false;
    this.attach('handR', holder);
    this.customBlade = holder;
    return true;
  }
  get blade() { return this.customBlade; }

  /** Remove the sword and/or shield by trimming triangles around the hands (shared, cached geometry). */
  strip(sword: boolean, shield: boolean) {
    this.model.traverse((o) => {
      const m = o as THREE.Mesh;
      if (!m.isMesh) return;
      m.geometry = trimmed(m.geometry, sword, shield);
    });
  }
  addMat(m: THREE.MeshStandardMaterial) {
    m.userData.baseEmissive = m.emissive.clone();
    m.userData.baseIntensity = m.emissiveIntensity;
    this.mats.push(m);
    return m;
  }

  /** Wrap as a Model so the existing flash/tint code works on knights too. */
  asModel(): Model & { anim: Knight } {
    return { root: this.root, mats: this.mats, parts: {}, anim: this };
  }
}

/** Drop triangles that sit entirely below the floor (the pedestal's gold trim). */
function removeBelowFloor(geo: THREE.BufferGeometry) {
  const pos = geo.attributes.position;
  const idx = geo.index;
  if (!idx) return;
  const keep: number[] = [];
  for (let i = 0; i < idx.count; i += 3) {
    const a = idx.getX(i), b = idx.getX(i + 1), c = idx.getX(i + 2);
    if (Math.max(pos.getY(a), pos.getY(b), pos.getY(c)) < 0.004) continue;
    keep.push(a, b, c);
  }
  geo.setIndex(keep);
}

/** Download a file with progress. Returns null if it is missing or isn't a real .glb/text file. */
async function fetchBytes(url: string, onProgress: (k: number) => void): Promise<ArrayBuffer | null> {
  try {
    const res = await fetch(url);
    if (!res.ok || !res.body) return null;
    const total = Number(res.headers.get('content-length')) || 0;
    const reader = res.body.getReader();
    const chunks: Uint8Array[] = [];
    let got = 0;
    for (;;) {
      const { done, value } = await reader.read();
      if (done) break;
      chunks.push(value);
      got += value.length;
      onProgress(total ? Math.min(1, got / total) : Math.min(0.95, got / 7.4e6));
    }
    const all = new Uint8Array(got);
    let o = 0;
    for (const c of chunks) { all.set(c, o); o += c.length; }
    if (url.endsWith('.glb') && !(all[0] === 0x67 && all[1] === 0x6c && all[2] === 0x54 && all[3] === 0x46)) return null; // not 'glTF'
    return all.buffer;
  } catch {
    return null;
  }
}

// ---------------------------------------------------------------------
// Outfits: give villagers and enemies their own silhouettes
// ---------------------------------------------------------------------
export type Outfit = 'none' | 'elder' | 'healer' | 'merchant' | 'smith' | 'guard' | 'kid' | 'brigand' | 'wraith' | 'boneKnight' | 'guardian';

const trimCache = new Map<string, THREE.BufferGeometry>();
function trimmed(geo: THREE.BufferGeometry, sword: boolean, shield: boolean) {
  const key = `${geo.uuid}:${sword}:${shield}`;
  const hit = trimCache.get(key);
  if (hit) return hit;
  const pos = geo.attributes.position, idx = geo.index;
  if (!idx) return geo;
  const keep: number[] = [];
  for (let i = 0; i < idx.count; i += 3) {
    const a = idx.getX(i), b = idx.getX(i + 1), c = idx.getX(i + 2);
    const x = (pos.getX(a) + pos.getX(b) + pos.getX(c)) / 3;
    const y = (pos.getY(a) + pos.getY(b) + pos.getY(c)) / 3;
    const z = (pos.getZ(a) + pos.getZ(b) + pos.getZ(c)) / 3;
    if (shield && x > 0.5) continue;
    if (sword && x < -0.33 && z > 0.13 && y > 0.95 && y < 1.32) continue;
    keep.push(a, b, c);
  }
  const g = new THREE.BufferGeometry();
  for (const [name, attr] of Object.entries(geo.attributes)) g.setAttribute(name, attr);
  g.setIndex(keep);
  g.boundingSphere = geo.boundingSphere;
  trimCache.set(key, g);
  return g;
}

const HAND_R = { x: -0.43, y: 1.13, z: 0.06 };

function dress(k: Knight, outfit: Outfit) {
  const mat = (color: string, extra: THREE.MeshStandardMaterialParameters = {}) =>
    k.addMat(new THREE.MeshStandardMaterial({ color, flatShading: true, roughness: 0.75, ...extra }));
  const glow = (color: string) => new THREE.MeshBasicMaterial({ color: new THREE.Color(color).multiplyScalar(3), toneMapped: false });
  const mesh = (geo: THREE.BufferGeometry, m: THREE.Material, x: number, y: number, z: number, rx = 0, ry = 0, rz = 0) => {
    const o = new THREE.Mesh(geo, m);
    o.position.set(x, y, z);
    o.rotation.set(rx, ry, rz);
    o.castShadow = true;
    return o;
  };
  const group = (...items: THREE.Object3D[]) => { const g = new THREE.Group(); g.add(...items); return g; };
  const plume = ['plume', 'plume2'];
  const HR = { x: -0.43, y: 1.13, z: 0.06 }, HL = { x: 0.43, y: 1.13, z: 0.06 };

  const robe = (color: string, trim: string, len = 1.15) => {
    k.attach('hips', group(
      mesh(new THREE.CylinderGeometry(0.33, 0.62, len, 14, 1, true), mat(color, { side: THREE.DoubleSide }), 0, 1.2 - len / 2 - 0.02, 0),
      mesh(new THREE.TorusGeometry(0.6, 0.035, 5, 18), mat(trim, { metalness: 0.6, roughness: 0.35 }), 0, 1.2 - len + 0.02, 0, Math.PI / 2),
    ));
  };
  const eyes = (color: string) => {
    const m = glow(color);
    k.attach('head', group(mesh(new THREE.SphereGeometry(0.032, 6, 5), m, -0.065, 2.065, 0.215), mesh(new THREE.SphereGeometry(0.032, 6, 5), m, 0.065, 2.065, 0.215)));
  };
  const horns = (color: string, size = 1) => {
    const m = mat(color, { roughness: 0.5 });
    for (const sx of [-1, 1]) {
      const h = group(
        mesh(new THREE.ConeGeometry(0.07 * size, 0.28 * size, 6), m, 0, 0.14 * size, 0),
        mesh(new THREE.ConeGeometry(0.045 * size, 0.24 * size, 6), m, sx * 0.07 * size, 0.33 * size, 0, 0, 0, -sx * 0.7),
      );
      h.position.set(sx * 0.2, 2.18, 0.0);
      h.rotation.z = -sx * 0.9;
      k.attach('head', h);
    }
  };
  const hood = (color: string) => {
    const h = mesh(new THREE.SphereGeometry(0.31, 12, 9, 0, Math.PI * 2, 0, Math.PI * 0.62), mat(color, { side: THREE.DoubleSide }), 0, 2.02, -0.03);
    h.scale.set(1, 1.15, 1.1);
    k.attach('head', h);
    k.attach('chest', mesh(new THREE.ConeGeometry(0.42, 0.5, 12, 1, true), mat(color, { side: THREE.DoubleSide }), 0, 1.72, -0.02));
  };

  switch (outfit) {
    case 'elder': {
      k.hide([...plume, 'blue']);
      k.strip(true, true);
      robe('#5a3a8a', '#e5b13a', 1.2);
      const hatM = mat('#4a2f7a');
      k.attach('head', group(
        mesh(new THREE.CylinderGeometry(0.44, 0.46, 0.05, 12), hatM, 0, 2.22, 0),
        mesh(new THREE.ConeGeometry(0.27, 0.75, 9), hatM, 0.03, 2.6, -0.06, -0.2, 0, -0.12),
        mesh(new THREE.TorusGeometry(0.27, 0.03, 5, 14), mat('#e5b13a', { metalness: 0.7, roughness: 0.3 }), 0, 2.27, 0, Math.PI / 2),
      ));
      k.attach('head', mesh(new THREE.ConeGeometry(0.15, 0.55, 8), mat('#eeeeee'), 0, 1.78, 0.2, Math.PI));
      k.attach('handR', group(
        mesh(new THREE.CylinderGeometry(0.035, 0.045, 2.1, 6), mat('#6b4423'), HR.x, HR.y, HR.z),
        mesh(new THREE.IcosahedronGeometry(0.12, 0), glow('#7fd3ff'), HR.x, HR.y + 1.1, HR.z),
      ));
      break;
    }
    case 'healer': {
      k.hide([...plume, 'blue']);
      k.strip(true, true);
      robe('#dbe8f5', '#7fb8ff', 1.2);
      hood('#f2f5fa');
      k.attach('handL', mesh(new THREE.IcosahedronGeometry(0.11, 1), glow('#9dffb8'), HL.x, HL.y + 0.05, HL.z + 0.12));
      break;
    }
    case 'merchant': {
      k.hide([...plume, 'red', 'red2']);
      k.strip(true, true);
      const straw = mat('#d9b25c');
      k.attach('head', group(
        mesh(new THREE.CylinderGeometry(0.55, 0.58, 0.04, 14), straw, 0, 2.22, 0),
        mesh(new THREE.CylinderGeometry(0.25, 0.3, 0.22, 12), straw, 0, 2.33, 0),
        mesh(new THREE.TorusGeometry(0.29, 0.03, 5, 14), mat('#c0392b'), 0, 2.26, 0, Math.PI / 2),
      ));
      k.attach('chest', mesh(new THREE.BoxGeometry(0.5, 0.6, 0.3), mat('#7a5230'), 0, 1.45, -0.32));
      k.attach('hips', mesh(new THREE.BoxGeometry(0.52, 0.75, 0.05), mat('#efe2c0'), 0, 0.95, 0.2));
      k.attach('hips', mesh(new THREE.SphereGeometry(0.1, 8, 6), mat('#e5b13a', { metalness: 0.6 }), 0.3, 1.0, 0.12));
      break;
    }
    case 'smith': {
      k.hide([...plume, 'red', 'red2']);
      k.strip(true, true);
      k.attach('chest', mesh(new THREE.BoxGeometry(0.62, 1.3, 0.06), mat('#4a3424', { roughness: 0.9 }), 0, 1.0, 0.22));
      k.attach('handR', group(
        mesh(new THREE.CylinderGeometry(0.035, 0.04, 0.75, 6), mat('#6b4423'), HR.x, HR.y + 0.2, HR.z),
        mesh(new THREE.BoxGeometry(0.32, 0.16, 0.16), mat('#3a3a40', { metalness: 0.8, roughness: 0.3 }), HR.x, HR.y + 0.57, HR.z),
      ));
      break;
    }
    case 'guard': {
      k.strip(true, false);
      k.attach('handR', group(
        mesh(new THREE.CylinderGeometry(0.03, 0.035, 2.6, 6), mat('#6b4423'), HR.x, HR.y + 0.3, HR.z),
        mesh(new THREE.ConeGeometry(0.07, 0.35, 4), mat('#d8dde6', { metalness: 0.8, roughness: 0.25 }), HR.x, HR.y + 1.75, HR.z),
      ));
      break;
    }
    case 'kid': {
      k.hide([...plume, 'red', 'red2', 'blue']);
      k.strip(true, true);
      k.attach('head', group(
        mesh(new THREE.SphereGeometry(0.3, 12, 8, 0, Math.PI * 2, 0, Math.PI / 2), mat('#e67e22'), 0, 2.12, 0),
        mesh(new THREE.CylinderGeometry(0.2, 0.2, 0.03, 10, 1, false, -Math.PI / 2, Math.PI), mat('#c0392b'), 0, 2.13, 0.2),
      ));
      k.attach('handR', mesh(new THREE.BoxGeometry(0.06, 0.6, 0.04), mat('#a0703c'), HR.x, HR.y + 0.2, HR.z));
      break;
    }
    case 'brigand': {
      k.hide(plume);
      k.strip(false, true);
      hood('#2f4a2a');
      k.attach('head', mesh(new THREE.BoxGeometry(0.34, 0.14, 0.06), mat('#1a1a14'), 0, 1.98, 0.21));
      eyes('#ffd23f');
      k.attach('handL', group(
        mesh(new THREE.CylinderGeometry(0.03, 0.035, 0.8, 6), mat('#5a3a20'), HL.x, HL.y + 0.15, HL.z),
        mesh(new THREE.BoxGeometry(0.05, 0.28, 0.26), mat('#9aa0a8', { metalness: 0.7, roughness: 0.3 }), HL.x, HL.y + 0.48, HL.z + 0.1),
      ));
      break;
    }
    case 'wraith': {
      k.hide(plume);
      horns('#d8d0bc');
      eyes('#5ff3ff');
      break;
    }
    case 'boneKnight': {
      k.hide(plume);
      horns('#2a0a0a', 1.6);
      eyes('#ff3020');
      const spike = mat('#5a1010', { metalness: 0.5, roughness: 0.4 });
      for (const [bn, sx] of [['pauldL', 1], ['pauldR', -1]] as const) {
        k.attach(bn, group(
          mesh(new THREE.ConeGeometry(0.06, 0.32, 5), spike, sx * 0.36, 1.95, 0, 0, 0, -sx * 0.5),
          mesh(new THREE.ConeGeometry(0.05, 0.26, 5), spike, sx * 0.3, 1.95, -0.12, 0, 0, -sx * 0.3),
        ));
      }
      break;
    }
    case 'guardian': {
      k.hide(plume);
      eyes('#c9a8ff');
      const gold = mat('#e5b13a', { metalness: 0.8, roughness: 0.25 });
      const crown = group(mesh(new THREE.CylinderGeometry(0.2, 0.22, 0.12, 10, 1, true), gold, 0, 2.28, 0));
      for (let i = 0; i < 6; i++) {
        const a = (i / 6) * Math.PI * 2;
        crown.add(mesh(new THREE.ConeGeometry(0.035, 0.16, 4), gold, Math.sin(a) * 0.2, 2.4, Math.cos(a) * 0.2));
      }
      crown.add(mesh(new THREE.TorusGeometry(0.42, 0.025, 6, 32), glow('#b18cff'), 0, 2.62, -0.1, Math.PI / 2 - 0.3));
      k.attach('head', crown);
      break;
    }
  }
}
