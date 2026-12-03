// The Blender prop pack (blender/assets/*.py -> public/models/blender/*.glb): load once, place many.
// prop() returns an empty group right away and fills it when the model arrives, so callers never wait.
import * as THREE from 'three';
import { GLTFLoader, type GLTF } from 'three/examples/jsm/loaders/GLTFLoader.js';

const loader = new GLTFLoader();
const base = `${import.meta.env.BASE_URL}models/blender/`;
const cache = new Map<string, Promise<GLTF>>();
const mixers: THREE.AnimationMixer[] = [];

function load(name: string) {
  let p = cache.get(name);
  if (!p) {
    p = loader.loadAsync(`${base}${name}.glb`);
    p.then((g) => g.scene.traverse((o) => {
      const m = o as THREE.Mesh;
      if (m.isMesh) { m.castShadow = true; m.receiveShadow = true; }
    })).catch(() => {});
    cache.set(name, p);
  }
  return p;
}
/** start fetching models before they are needed */
export function preloadProps(names: string[]) { for (const n of names) void load(n); }

export interface PropOpts {
  scale?: number; rotY?: number; tint?: number;
  /** called once the model is in, with the model's own root (for animation or tweaks) */
  onLoad?: (root: THREE.Object3D, gltf: GLTF) => void;
}
/** place a prop: x, y, z in world space (or the parent's space) */
export function prop(name: string, parent: THREE.Object3D, x: number, y: number, z: number, o: PropOpts = {}): THREE.Group {
  const g = new THREE.Group();
  g.position.set(x, y, z);
  g.rotation.y = o.rotY ?? 0;
  g.scale.setScalar(o.scale ?? 1);
  parent.add(g);
  load(name).then((gltf) => {
    const root = gltf.scene.clone(true);
    if (o.tint !== undefined && o.tint !== 1) {
      // the grim look: darken bright props so they sit in the gloom (materials are cloned so others keep theirs)
      root.traverse((ob) => {
        const m = ob as THREE.Mesh;
        if (!m.isMesh) return;
        const mat = (m.material as THREE.MeshStandardMaterial).clone();
        if (!mat.emissiveMap && mat.emissive.getHex() === 0) mat.color.multiplyScalar(o.tint!);
        m.material = mat;
      });
    }
    g.add(root);
    o.onLoad?.(root, gltf);
  }).catch(() => { /* missing model: leave the spot empty */ });
  return g;
}

/** an animated prop (chest lid, door): returns play(clip) once loaded; `snapToEnd` shows the finished pose */
export function animProp(name: string, parent: THREE.Object3D, x: number, y: number, z: number, o: PropOpts = {}) {
  const state: { mixer: THREE.AnimationMixer | null; clips: THREE.AnimationClip[]; pending: string | null; snap: boolean } = { mixer: null, clips: [], pending: null, snap: false };
  const play = (clip: string, snapToEnd = false) => {
    if (!state.mixer) { state.pending = clip; state.snap = snapToEnd; return; }
    const c = state.clips.find((k) => k.name === clip);
    if (!c) return;
    const a = state.mixer.clipAction(c);
    a.setLoop(THREE.LoopOnce, 1); a.clampWhenFinished = true; a.reset().play();
    if (snapToEnd) state.mixer.setTime(c.duration);
  };
  const group = prop(name, parent, x, y, z, {
    ...o,
    onLoad: (root, gltf) => {
      state.mixer = new THREE.AnimationMixer(root);
      state.clips = gltf.animations;
      mixers.push(state.mixer);
      if (state.pending) play(state.pending, state.snap);
      o.onLoad?.(root, gltf);
    },
  });
  return { group, play };
}
export function updateProps(dt: number) { for (const m of mixers) m.update(dt); }
