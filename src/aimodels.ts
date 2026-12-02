// AI-made characters (Higgsfield: Tripo meshes with Meshy skeletons).
// They ship with a skeleton but no animations, so we copy the Royal Knight's own clips onto them
// ("retargeting"): each bone repeats the world-space turn its matching knight bone makes away from
// the rest pose. That costs nothing and keeps every clip name and timing the game already uses.
import * as THREE from 'three';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { clone as cloneSkinned } from 'three/examples/jsm/utils/SkeletonUtils.js';
import type { KnightAsset } from './knight';

/** AI skeleton bone → knight bone */
const MAP: Record<string, string> = {
  Hips: 'hips', Spine02: 'spine', Spine: 'chest', Head: 'head',
  LeftArm: 'uarmL', LeftForeArm: 'farmL', LeftHand: 'handL',
  RightArm: 'uarmR', RightForeArm: 'farmR', RightHand: 'handR',
  LeftUpLeg: 'thighL', LeftLeg: 'shinL', LeftFoot: 'footL',
  RightUpLeg: 'thighR', RightLeg: 'shinR', RightFoot: 'footR',
};
/** Limbs whose rest direction is lined up with the knight's first (handles A-pose vs T-pose). */
const CHILD: Record<string, string> = {
  LeftArm: 'LeftForeArm', LeftForeArm: 'LeftHand', RightArm: 'RightForeArm', RightForeArm: 'RightHand',
  LeftUpLeg: 'LeftLeg', LeftLeg: 'LeftFoot', RightUpLeg: 'RightLeg', RightLeg: 'RightFoot',
};
const FPS = 30;

const wpos = (o: THREE.Object3D) => o.getWorldPosition(new THREE.Vector3());
const wquat = (o: THREE.Object3D) => o.getWorldQuaternion(new THREE.Quaternion());
const yawOf = (v: THREE.Vector3) => Math.atan2(v.x, v.z);

/** Copy `clips` from a knight-rigged scene onto the AI skeleton under `target` (which must sit at the origin). */
function retarget(srcScene: THREE.Object3D, clips: [string, THREE.AnimationClip][], target: THREE.Object3D, sword?: THREE.Quaternion) {
  const src = cloneSkinned(srcScene);
  src.updateMatrixWorld(true);
  target.updateMatrixWorld(true);
  const sBone = (n: string) => src.getObjectByName(n);
  const bones: THREE.Bone[] = [];
  target.traverse((o) => { if ((o as THREE.Bone).isBone) bones.push(o as THREE.Bone); }); // parents come first
  const byName = new Map(bones.map((b) => [b.name, b]));

  type Info = { b: THREE.Bone; s?: THREE.Object3D; restLocal: THREE.Quaternion; base?: THREE.Quaternion; sRestInv?: THREE.Quaternion; parentRest?: THREE.Quaternion };
  const info: Info[] = bones.map((b) => {
    const i: Info = { b, restLocal: b.quaternion.clone() };
    if (!(b.parent as THREE.Bone)?.isBone) i.parentRest = b.parent ? wquat(b.parent) : new THREE.Quaternion();
    const s = MAP[b.name] ? sBone(MAP[b.name]) : undefined;
    if (!s) return i;
    i.s = s;
    i.sRestInv = wquat(s).invert();
    // base = (line the limb up with the knight's limb) × the bone's own rest turn
    const c = new THREE.Quaternion();
    const kid = CHILD[b.name] && byName.get(CHILD[b.name]);
    const sKid = CHILD[b.name] && sBone(MAP[CHILD[b.name]]);
    if (kid && sKid) {
      const dt = wpos(kid).sub(wpos(b)).normalize(), ds = wpos(sKid).sub(wpos(s)).normalize();
      c.setFromUnitVectors(dt, ds);
    }
    if (b.name === 'RightHand' && sword) c.premultiply(sword);
    i.base = c.multiply(wquat(b));
    return i;
  });

  // root motion (the hips bob, crouch and fall), scaled to this character's leg length
  const hips = byName.get('Hips'), sHips = sBone('hips');
  const hipRest = hips ? hips.position.clone() : null;
  const sHipRest = sHips ? wpos(sHips) : null;
  const k = hips && sHipRest ? wpos(hips).y / Math.max(0.01, sHipRest.y) : 1;
  const toHipParent = hips?.parent ? new THREE.Matrix3().setFromMatrix4(new THREE.Matrix4().copy(hips.parent.matrixWorld).invert()) : new THREE.Matrix3();

  const mixer = new THREE.AnimationMixer(src);
  const out = new Map<string, THREE.AnimationClip>();
  const world = new Map<THREE.Object3D, THREE.Quaternion>();
  const done = new Map<THREE.AnimationClip, THREE.AnimationClip>();
  for (const [name, clip] of clips) {
    const made = done.get(clip);
    if (made) { out.set(name, made); continue; }
    mixer.stopAllAction();
    const action = mixer.clipAction(clip);
    action.play();
    const n = Math.max(2, Math.round(clip.duration * FPS) + 1);
    const times = new Float32Array(n);
    const rot = info.filter((i) => i.s).map((i) => ({ i, v: new Float32Array(n * 4), last: new THREE.Quaternion() }));
    const pos = new Float32Array(n * 3);
    for (let f = 0; f < n; f++) {
      const t = Math.min(clip.duration, (f / (n - 1)) * clip.duration);
      times[f] = t;
      mixer.setTime(Math.min(t, clip.duration - 1e-4));
      src.updateMatrixWorld(true);
      for (const i of info) {
        const pw = i.parentRest ?? world.get(i.b.parent!)!;
        const w = i.s ? wquat(i.s).multiply(i.sRestInv!).multiply(i.base!) : pw.clone().multiply(i.restLocal);
        world.set(i.b, w);
      }
      for (const r of rot) {
        const pw = r.i.parentRest ?? world.get(r.i.b.parent!)!;
        const local = pw.clone().invert().multiply(world.get(r.i.b)!);
        if (f > 0 && local.dot(r.last) < 0) local.set(-local.x, -local.y, -local.z, -local.w); // shortest way round
        r.last.copy(local);
        local.toArray(r.v, f * 4);
      }
      if (hips && sHips && hipRest && sHipRest) {
        const d = wpos(sHips).sub(sHipRest).multiplyScalar(k).applyMatrix3(toHipParent);
        hipRest.clone().add(d).toArray(pos, f * 3);
      }
    }
    const tracks: THREE.KeyframeTrack[] = rot.map((r) => new THREE.QuaternionKeyframeTrack(`${r.i.b.name}.quaternion`, times, r.v));
    if (hips) tracks.push(new THREE.VectorKeyframeTrack('Hips.position', times, pos));
    const made2 = new THREE.AnimationClip(clip.name, clip.duration, tracks);
    done.set(clip, made2);
    out.set(name, made2);
    mixer.uncacheClip(clip);
  }
  return out;
}

/** Put every bone back in the pose the mesh was skinned in (the files arrive with the bones left in some other pose). */
function bindPose(root: THREE.Object3D) {
  root.updateMatrixWorld(true);
  root.traverse((o) => {
    const sm = o as THREE.SkinnedMesh;
    if (!sm.isSkinnedMesh) return;
    const idx = new Map(sm.skeleton.bones.map((b, i) => [b as THREE.Object3D, i]));
    const m = new THREE.Matrix4();
    root.traverse((b) => { // parents first
      const i = idx.get(b);
      if (i === undefined) return;
      b.matrixWorld.copy(sm.skeleton.boneInverses[i]).invert();
      m.copy(b.parent!.matrixWorld).invert().multiply(b.matrixWorld);
      m.decompose(b.position, b.quaternion, b.scale);
    });
  });
  root.updateMatrixWorld(true);
}

/**
 * Held things (swords, staffs, spears, shields) come skinned to whatever bone was nearest in the T-pose, often a leg,
 * so they bend like rubber. In the T-pose everything out past the wrist is the hand and what it holds: lock that to the hand.
 */
type Side = 'Left' | 'Right';
/** Which hand holds something, per character file. Empty-handed characters are left alone (loose sleeves must stay soft). */
const HELD: Record<string, Side[]> = {
  hero0: ['Right'], hero1: ['Right'], hero2: ['Right'], hero3: ['Right'],
  guard: ['Right'], mira: ['Right'], lysa: ['Right'], bram: ['Right'], elder: ['Right'], boss: ['Right'], orc: ['Right'], archer: ['Left'],
};
function stiffenHeld(root: THREE.Object3D, height: number, sides: Side[]) {
  const hips = root.getObjectByName('Hips');
  if (!hips) return;
  const hx = wpos(hips).x;
  root.traverse((ob) => {
    const sm = ob as THREE.SkinnedMesh;
    if (!sm.isSkinnedMesh) return;
    const g = sm.geometry, pos = g.getAttribute('position'), si = g.getAttribute('skinIndex'), sw = g.getAttribute('skinWeight');
    if (!pos || !si || !sw) return;
    const idx = new Uint16Array(pos.count * 4), wt = new Float32Array(pos.count * 4);
    for (let i = 0; i < pos.count; i++) for (let k = 0; k < 4; k++) { idx[i * 4 + k] = si.getComponent(i, k); wt[i * 4 + k] = sw.getComponent(i, k); }
    const p = new THREE.Vector3();
    sm.skeleton.update();
    for (const side of sides) {
      const elbowB = root.getObjectByName(`${side}ForeArm`), handB = root.getObjectByName(`${side}Hand`);
      const bi = handB ? sm.skeleton.bones.indexOf(handB as THREE.Bone) : -1;
      if (!elbowB || !handB || bi < 0) continue;
      const e = wpos(elbowB), h = wpos(handB);
      const dir = Math.sign(e.x - hx) || 1, edge = h.x - dir * height * 0.085; // a little inside the wrist
      for (let i = 0; i < pos.count; i++) {
        sm.getVertexPosition(i, p).applyMatrix4(sm.matrixWorld); // where the renderer draws it in the rest pose
        if ((p.x - edge) * dir <= 0) continue; // not out past the wrist (capes and sleeves stay soft)
        idx[i * 4] = bi; wt[i * 4] = 1;
        for (let k = 1; k < 4; k++) { idx[i * 4 + k] = 0; wt[i * 4 + k] = 0; }
      }
    }
    g.setAttribute('skinIndex', new THREE.BufferAttribute(idx, 4));
    g.setAttribute('skinWeight', new THREE.BufferAttribute(wt, 4));
  });
}

export interface AiOpts {

  /** Height from the soles to the top of the head, in game units. */
  height: number;
  /** Extra turn for the sword hand (world space, in the rest pose), so a baked-in weapon points the way the knight holds his. */
  sword?: [number, number, number];
  /** Let the paint glow a little (0..1) so dark, rusty textures never sink into black; also gives crunchy texels. */
  lift?: number;
  /** Cache under this name instead of the file name, so one file can be loaded as several different looks. */
  key?: string;
  /** Runs once on the freshly loaded model in its rest pose (sized, facing forward, feet on the ground), before any animation is made. */
  post?: (inner: THREE.Object3D, wrap: THREE.Group) => void;
  /** Extra animation clips made for this model's own skeleton (rest pose, after `post`). Same-named clips replace the borrowed ones. */
  moves?: (inner: THREE.Object3D, wrap: THREE.Group) => Map<string, THREE.AnimationClip>;
}

const loader = new GLTFLoader();
const assets = new Map<string, Promise<KnightAsset>>();
const ready = new Map<string, KnightAsset>();
export const aiReady = (name: string) => ready.has(name);
export const aiAsset = (name: string) => ready.get(name)!;

/** Load an AI character and hand it back as a knight-style asset: same clips, same facing, feet on the ground. */
export function loadAi(name: string, sources: { scene: THREE.Object3D; clips: Map<string, THREE.AnimationClip> }[], o: AiOpts): Promise<KnightAsset> {
  const key = o.key ?? name;
  let p = assets.get(key);
  if (p) return p;
  p = (async () => {
    const gltf = await loader.loadAsync(`${import.meta.env.BASE_URL}models/ai/${name}.glb`);
    const inner = gltf.scene;
    const wrap = new THREE.Group();
    wrap.add(inner);
    bindPose(inner);
    const bone = (n: string) => inner.getObjectByName(n);
    const kn = sources[0].scene;
    kn.updateMatrixWorld(true);
    // face the way the knight faces (the meshes come out of the generator facing sideways)
    const tl = bone('LeftArm'), tr = bone('RightArm'), sl = kn.getObjectByName('uarmL'), sr = kn.getObjectByName('uarmR');
    if (tl && tr && sl && sr) inner.rotation.y = yawOf(wpos(sl).sub(wpos(sr))) - yawOf(wpos(tl).sub(wpos(tr)));
    inner.updateMatrixWorld(true);
    // size it by the skeleton (a spear or hat must not shrink the body), feet at y = 0, hips over the origin
    const top = bone('head_end') ?? bone('Head'), toe = bone('LeftToeBase') ?? bone('LeftFoot'), hips = bone('Hips');
    if (top && toe && hips) {
      const span = wpos(top).y - wpos(toe).y;
      inner.scale.multiplyScalar((o.height * 0.96) / Math.max(0.01, span));
      inner.updateMatrixWorld(true);
      const h = wpos(hips);
      inner.position.set(-h.x, -(wpos(toe).y - o.height * 0.035), -h.z);
    }
    inner.traverse((ob) => {
      const m = ob as THREE.Mesh;
      if (!m.isMesh) return;
      m.castShadow = true;
      m.frustumCulled = false;
      const mt = m.material as THREE.MeshStandardMaterial;
      mt.metalness = Math.min(mt.metalness, 0.6); // the game has little to reflect: full metal reads as black
      mt.roughness = Math.max(mt.roughness, 0.55);
      if (o.lift) { // dark, rusty textures: let the paint glow a little so the figure never sinks into black
        mt.metalness = 0; mt.emissiveMap = mt.map; mt.emissive.setScalar(o.lift);
        if (mt.map) { mt.map.magFilter = THREE.NearestFilter; mt.map.needsUpdate = true; } // crunchy texels, like an old console
      }
    });
    wrap.updateMatrixWorld(true);
    if (o.post) { o.post(inner, wrap); wrap.updateMatrixWorld(true); }
    if (HELD[name]) stiffenHeld(inner, o.height, HELD[name]);
    const sword = o.sword ? new THREE.Quaternion().setFromEuler(new THREE.Euler(...o.sword)) : undefined;
    const clips = new Map<string, THREE.AnimationClip>();
    for (const s of sources) for (const [n, c] of retarget(s.scene, [...s.clips].filter(([n]) => !clips.has(n)), wrap, sword)) clips.set(n, c);
    if (o.moves) for (const [n, c] of o.moves(inner, wrap)) clips.set(n, c); // hand-authored clips replace the borrowed ones of the same name
    const asset: KnightAsset = { scene: wrap, clips };
    ready.set(key, asset);
    ready.set(name, asset);
    return asset;
  })();
  assets.set(key, p);
  return p;
}

// ---------------------------------------------------------------------------------------------
// Creatures without a skeleton (wolf, spider, slime, imp): the mesh is bent on the graphics card.
// ---------------------------------------------------------------------------------------------
export type BeastKind = 'wolf' | 'spider' | 'slime' | 'imp';
export interface Beast { root: THREE.Group; mats: THREE.MeshStandardMaterial[]; uni: { uT: { value: number }; uMove: { value: number }; uAtk: { value: number } }; kind: BeastKind }
const beasts = new Map<string, { scene: THREE.Object3D; size: THREE.Vector3 }>();
export const beastReady = (name: string) => beasts.has(name);

export async function loadBeast(name: string, o: { length?: number; height?: number; yaw?: number }) {
  if (beasts.has(name)) return;
  const gltf = await loader.loadAsync(`${import.meta.env.BASE_URL}models/ai/${name}.glb`);
  const inner = gltf.scene;
  inner.rotation.y = o.yaw ?? -Math.PI / 2; // generator's +X → the game's +Z
  inner.updateMatrixWorld(true);
  const box = new THREE.Box3().setFromObject(inner);
  const size = box.getSize(new THREE.Vector3());
  const s = o.length ? o.length / size.z : (o.height ?? 1) / size.y;
  inner.scale.multiplyScalar(s);
  inner.updateMatrixWorld(true);
  box.setFromObject(inner);
  const c = box.getCenter(new THREE.Vector3());
  inner.position.set(-c.x, -box.min.y, -c.z);
  inner.updateMatrixWorld(true);
  // bake the placement into the vertices so the shader works in tidy model space (z = nose, y = up)
  inner.traverse((ob) => {
    const m = ob as THREE.Mesh;
    if (!m.isMesh) return;
    const g = m.geometry.clone();
    // the files store positions as packed integers; unpack to plain numbers before moving them
    for (const key of ['position', 'normal'] as const) {
      const at = g.getAttribute(key);
      if (!at) continue;
      const f = new Float32Array(at.count * 3);
      for (let i = 0; i < at.count; i++) { f[i * 3] = at.getX(i); f[i * 3 + 1] = at.getY(i); f[i * 3 + 2] = at.getZ(i); }
      g.setAttribute(key, new THREE.BufferAttribute(f, 3));
    }
    g.deleteAttribute('tangent');
    m.geometry = g.applyMatrix4(m.matrixWorld);
    m.position.set(0, 0, 0); m.quaternion.identity(); m.scale.set(1, 1, 1);
  });
  const flat = new THREE.Group();
  inner.traverse((ob) => { if ((ob as THREE.Mesh).isMesh) flat.add(ob.clone()); });
  beasts.set(name, { scene: flat, size: box.getSize(new THREE.Vector3()) });
}

const BEND: Record<BeastKind, string> = {
  // four legs: everything below the belly swings fore and aft, front and back pairs in opposite phase
  wolf: `
    float leg = smoothstep(uH * 0.52, uH * 0.05, p.y);
    float fore = step(0.0, p.z), side = step(0.0, p.x);
    float ph = uT * 9.0 + fore * 3.14159 + side * 3.14159;
    p.z += sin(ph) * leg * uH * 0.26 * uMove;
    p.y += max(0.0, cos(ph)) * leg * uH * 0.10 * uMove;
    p.y += sin(uT * 18.0) * uH * 0.015 * uMove + sin(uT * 2.0) * uH * 0.008;
    float head = smoothstep(uL * 0.15, uL * 0.5, p.z);
    p.y += head * (sin(uT * 2.2) * 0.02 - uAtk * 0.18) * uH;
    p.z += uAtk * (0.25 + head * 0.35) * uL * 0.5;
  `,
  // eight legs: the further from the body, the more a leg lifts and sweeps, neighbours alternate
  spider: `
    float r = length(p.xz);
    float leg = smoothstep(uL * 0.2, uL * 0.5, r);
    float ang = atan(p.x, p.z);
    float ph = uT * 14.0 + floor(ang * 1.2732 + 4.0) * 3.14159;
    p.y += max(0.0, sin(ph)) * leg * uH * 0.35 * uMove;
    p.z += cos(ph) * leg * uL * 0.07 * uMove;
    p.y += (1.0 - leg) * (sin(uT * 3.0) * 0.03 - uAtk * 0.25) * uH;
    p.z += (1.0 - leg) * uAtk * uL * 0.22;
  `,
  // jelly: squash and stretch around the base, a slow wobble that travels up the body
  slime: `
    float up = p.y / uH;
    float sq = sin(uT * 5.0) * (0.06 + 0.10 * uMove) - uAtk * 0.28;
    p.y *= 1.0 + sq;
    p.xz *= 1.0 - sq * 0.55;
    p.x += sin(uT * 3.0 + p.y * 3.0) * up * uH * 0.05;
    p.z += uAtk * up * uH * 0.5;
  `,
  // hovering imp: wings (far from the spine) flap, the body bobs and leans into a cast
  imp: `
    float wing = smoothstep(uH * 0.16, uH * 0.42, abs(p.x)) * smoothstep(uH * 0.35, uH * 0.6, p.y);
    p.z += sin(uT * 16.0) * wing * uH * 0.22;
    p.y += cos(uT * 16.0) * wing * uH * 0.10;
    p.y += sin(uT * 3.0) * uH * 0.05 + uH * 0.28;
    float up = p.y / uH;
    p.z += uAtk * up * uH * 0.3 + uMove * up * uH * 0.12;
  `,
};

const GRIM = new URLSearchParams(location.search).get('look') !== 'old';
const oozes = new Map<THREE.Texture, THREE.Texture>();
/** The slime's bright green paint redrawn as tar and bile: brightness kept, hue replaced (dark brown-black to dull ochre). */
function oozeMap(map: THREE.Texture | null): THREE.Texture | null {
  if (!map) return null;
  const had = oozes.get(map);
  if (had) return had;
  const img = map.image as (CanvasImageSource & { width: number; height: number }) | undefined;
  if (!img || !img.width) return null;
  const w = Math.min(512, img.width), h = Math.min(512, img.height);
  const cv = document.createElement('canvas'); cv.width = w; cv.height = h;
  const g = cv.getContext('2d', { willReadFrequently: true });
  if (!g) return null;
  g.drawImage(img, 0, 0, w, h);
  const d = g.getImageData(0, 0, w, h), px = d.data;
  const lo = [14, 12, 9], mid = [58, 46, 28], hi = [138, 112, 60];
  for (let i = 0; i < px.length; i += 4) {
    const l = Math.min(1, (0.3 * px[i] + 0.59 * px[i + 1] + 0.11 * px[i + 2]) / 255 * 1.15);
    for (let k = 0; k < 3; k++) px[i + k] = l < 0.55 ? lo[k] + (mid[k] - lo[k]) * (l / 0.55) : mid[k] + (hi[k] - mid[k]) * ((l - 0.55) / 0.45);
  }
  g.putImageData(d, 0, 0);
  const t = new THREE.CanvasTexture(cv);
  t.flipY = map.flipY; t.colorSpace = map.colorSpace; t.wrapS = map.wrapS; t.wrapT = map.wrapT;
  t.magFilter = THREE.NearestFilter; t.minFilter = map.minFilter; t.channel = map.channel;
  oozes.set(map, t);
  return t;
}
/** A fresh, independently animated copy of a loaded beast. */
export function makeBeast(name: string, kind: BeastKind, tintHex?: string): Beast {
  const a = beasts.get(name)!;
  const root = new THREE.Group();
  const uni = { uT: { value: Math.random() * 10 }, uMove: { value: 0 }, uAtk: { value: 0 } };
  const mats: THREE.MeshStandardMaterial[] = [];
  const seen = new Map<THREE.Material, THREE.MeshStandardMaterial>();
  for (const ch of a.scene.children) {
    const m = (ch as THREE.Mesh).clone();
    const src = m.material as THREE.MeshStandardMaterial;
    let mt = seen.get(src);
    if (!mt) {
      mt = src.clone();
      mt.metalness = Math.min(mt.metalness, 0.5);
      if (tintHex) mt.color.multiply(new THREE.Color(tintHex));
      if (kind === 'slime') { mt.transparent = true; mt.opacity = 0.9; mt.roughness = 0.25; }
      if (GRIM) {
        // grim look: no shine, chunky texels, a little self-light so dark fur does not sink into black; the slime turns to bile and rust
        mt.metalness = 0; mt.metalnessMap = null; mt.roughnessMap = null; mt.normalMap = null;
        mt.roughness = kind === 'slime' ? 0.55 : 0.92;
        if (mt.map) { mt.map.magFilter = THREE.NearestFilter; mt.map.needsUpdate = true; mt.emissiveMap = mt.map; mt.emissive.setScalar(0.38); mt.emissiveIntensity = 1; }
        if (kind === 'slime') { // no candy green: a dark tar ooze with a sick ochre sheen, its paint re-ramped by brightness
          const ooze = oozeMap(mt.map);
          if (ooze) { mt.map = ooze; mt.emissiveMap = ooze; }
          mt.emissive.setScalar(0.3); mt.opacity = 0.96;
        }
        else mt.color.multiply(new THREE.Color(kind === 'wolf' ? '#b8aca0' : '#b09a90'));
      }
      mt.userData.baseEmissive = mt.emissive.clone();
      mt.userData.baseIntensity = mt.emissiveIntensity;
      mt.onBeforeCompile = (sh) => {
        Object.assign(sh.uniforms, uni, { uH: { value: a.size.y }, uL: { value: a.size.z } });
        sh.vertexShader = sh.vertexShader
          .replace('#include <common>', '#include <common>\nuniform float uT, uMove, uAtk, uH, uL;')
          .replace('#include <begin_vertex>', `vec3 p = position;\n${BEND[kind]}\nvec3 transformed = p;`);
      };
      mt.customProgramCacheKey = () => `beast-${kind}`;
      seen.set(src, mt);
      mats.push(mt);
    }
    m.material = mt;
    m.castShadow = true;
    m.frustumCulled = false;
    root.add(m);
  }
  return { root, mats, uni, kind };
}
