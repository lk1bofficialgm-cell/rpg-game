// The owner's Claude Design monsters and props, wrapped for the game:
// draw-call merging, hit-flash data, and a Model with the joints the game animates.
import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import type { Model } from './models';
import { buildMob, MOBS } from './cd/mobs';
import { buildProp } from './cd/props';

export type CdId = 'orc' | 'goblin' | 'skeleton' | 'ghoul' | 'spider' | 'wolf' | 'knight' | 'imp' | 'slime' | 'cultist';
export const CD_MOBS = MOBS as { id: CdId; name: string; h: number }[];

/** Join static meshes that share a material inside each moving joint (never the joints themselves). */
function mergeStatic(root: THREE.Object3D, keep: Set<THREE.Object3D>) {
  root.updateMatrixWorld(true);
  const isPivot = (o: THREE.Object3D) => o === root || keep.has(o);
  const owner = (o: THREE.Object3D) => { let p = o.parent; while (p && !isPivot(p)) p = p.parent; return p; };
  const buckets = new Map<string, { g: THREE.Object3D; mat: THREE.Material; list: THREE.Mesh[] }>();
  root.traverse((o) => {
    const m = o as THREE.Mesh;
    if (!m.isMesh || keep.has(m) || Array.isArray(m.material)) return;
    const g = owner(m); if (!g) return;
    const key = g.uuid + '|' + m.material.uuid;
    if (!buckets.has(key)) buckets.set(key, { g, mat: m.material, list: [] });
    buckets.get(key)!.list.push(m);
  });
  const inv = new THREE.Matrix4(), mm = new THREE.Matrix4();
  for (const { g, mat, list } of buckets.values()) {
    if (list.length < 2) continue;
    inv.copy(g.matrixWorld).invert();
    const geos = list.map((o) => { mm.multiplyMatrices(inv, o.matrixWorld); return (o.geometry.index ? o.geometry.toNonIndexed() : o.geometry.clone()).applyMatrix4(mm); });
    const sig = (x: THREE.BufferGeometry) => Object.keys(x.attributes).sort().join();
    if (geos.some((x) => sig(x) !== sig(geos[0]))) continue;
    const merged = mergeGeometries(geos, false);
    if (!merged) continue;
    for (const o of list) o.removeFromParent();
    const one = new THREE.Mesh(merged, mat); one.castShadow = true; g.add(one);
  }
}

function finish(root: THREE.Object3D) {
  const mats: THREE.MeshStandardMaterial[] = [];
  root.traverse((o) => {
    const m = o as THREE.Mesh;
    if (!m.isMesh) return;
    m.castShadow = true;
    const mt = m.material as THREE.MeshStandardMaterial;
    if (!mats.includes(mt)) mats.push(mt);
  });
  // the game's hit flash restores these (every material needs them)
  for (const m of mats) { m.userData.baseEmissive = m.emissive.clone(); m.userData.baseIntensity = m.emissiveIntensity; }
  return mats;
}

/** A Claude Design monster at game size. `tint` recolors the slime gel (cave variant). */
export function cdMob(id: CdId, scale = 0.92, tint?: string): Model {
  const inner = buildMob(THREE, id) as THREE.Group;
  const rig = inner.userData.rig as Record<string, THREE.Object3D>;
  const keep = new Set<THREE.Object3D>(Object.values(rig));
  mergeStatic(inner, keep);
  if (tint) inner.traverse((o) => { const m = (o as THREE.Mesh).material as THREE.MeshStandardMaterial | undefined; if (m && /slime_(gel|core|pustule|acid)/.test(m.name)) { const c = m.clone(); c.color.lerp(new THREE.Color(tint), 0.75); (o as THREE.Mesh).material = c; } });
  const root = new THREE.Group();
  inner.scale.multiplyScalar(scale);
  root.add(inner);
  const mats = finish(root);
  const update = inner.userData.update as (mode: string, t: number) => void;
  return { root, mats, parts: { ...rig, cdInner: inner }, cd: { id, update, rig } } as Model & { cd: { id: CdId; update: typeof update; rig: typeof rig } };
}

/** A Claude Design prop (trees, rocks, fences, camp things). */
export function cdProp(id: string, scale = 1) {
  const g = buildProp(THREE, id) as THREE.Group;
  mergeStatic(g, new Set());
  g.scale.setScalar(scale);
  g.traverse((o) => { const m = o as THREE.Mesh; if (m.isMesh) { m.castShadow = true; m.receiveShadow = true; } });
  return g;
}
