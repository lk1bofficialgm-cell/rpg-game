// Loads the rigged Royal Knight model and makes animated, recolorable copies of it.
import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { clone as cloneSkinned } from 'three/examples/jsm/utils/SkeletonUtils.js';
import type { Model } from './models';

export interface KnightAsset { scene: THREE.Object3D; clips: Map<string, THREE.AnimationClip> }

export async function loadKnight(onProgress: (k: number) => void): Promise<KnightAsset> {
  const base = `${import.meta.env.BASE_URL}models/`;
  // Normally the .glb file; hosts that can't serve .glb get a base64 text copy instead.
  let bytes = await fetchBytes(`${base}knight.glb`, onProgress);
  if (!bytes) {
    const text = await fetchBytes(`${base}knight.b64.txt`, onProgress);
    if (!text) throw new Error('Knight model not found');
    const bin = atob(new TextDecoder().decode(text));
    const out = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
    bytes = out.buffer;
  }
  const gltf = await new GLTFLoader().parseAsync(bytes, base);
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
  return { scene: gltf.scene, clips: new Map(gltf.animations.map((c) => [c.name, c])) };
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

  constructor(asset: KnightAsset, palette: Palette = {}, scale = 1) {
    this.model = cloneSkinned(asset.scene);
    this.model.rotation.y = KNIGHT_YAW;
    this.root.add(this.model);
    this.root.scale.setScalar(scale);
    const seen = new Map<THREE.Material, THREE.MeshStandardMaterial>();
    this.model.traverse((o) => {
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
    this.mixer = new THREE.AnimationMixer(this.model);
    for (const [name, clip] of asset.clips) this.actions.set(name, this.mixer.clipAction(clip));
  }

  /** Cross-fade to an animation. `once` plays it a single time and holds the last frame. */
  play(name: string, o: { fade?: number; speed?: number; once?: boolean; restart?: boolean } = {}) {
    const a = this.actions.get(name);
    if (!a) return;
    a.timeScale = o.speed ?? 1;
    if (name === this.current && !o.restart) return;
    const prev = this.actions.get(this.current);
    a.reset();
    a.setLoop(o.once ? THREE.LoopOnce : THREE.LoopRepeat, Infinity);
    a.clampWhenFinished = !!o.once;
    a.enabled = true;
    a.setEffectiveWeight(1);
    a.play();
    if (prev && prev !== a) prev.crossFadeTo(a, o.fade ?? 0.15, false);
    else if (prev === a) a.fadeIn(0.05);
    this.current = name;
  }
  speed(s: number) { const a = this.actions.get(this.current); if (a) a.timeScale = s; }
  progress() { const a = this.actions.get(this.current); return a ? a.time / a.getClip().duration : 0; }
  action(name: string) { return this.actions.get(name); }
  update(dt: number) { this.mixer.update(dt); }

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
