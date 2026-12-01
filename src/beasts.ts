// Monsters rebuilt in the same style as the owner's Claude Design models (Malgrath):
// sculpted low-poly pieces, flat shading, then a weathering pass (dirt, dents, per-facet tone).
// Each keeps the exact parts the game animates (body, head, tail, l0..l7).
import * as THREE from 'three';
import type { Model } from './models';
import { weather, merge } from './malgrath';

const UP = new THREE.Vector3(0, 1, 0);
const V = (a: number[]) => new THREE.Vector3(a[0], a[1], a[2]);

function kit() {
  const mats: THREE.MeshStandardMaterial[] = [];
  const mat = (name: string, color: THREE.ColorRepresentation, o: THREE.MeshStandardMaterialParameters = {}) => {
    const m = new THREE.MeshStandardMaterial({ name, color, flatShading: true, roughness: 0.85, ...o });
    m.userData.baseEmissive = m.emissive.clone();
    m.userData.baseIntensity = m.emissiveIntensity;
    mats.push(m);
    return m;
  };
  const add = (p: THREE.Object3D, g: THREE.BufferGeometry, m: THREE.Material, pos = [0, 0, 0], rot = [0, 0, 0], sc = [1, 1, 1]) => {
    const o = new THREE.Mesh(g, m); o.position.set(pos[0], pos[1], pos[2]); o.rotation.set(rot[0], rot[1], rot[2]); o.scale.set(sc[0], sc[1], sc[2]); o.castShadow = true; p.add(o); return o;
  };
  const pivot = (p: THREE.Object3D, pos = [0, 0, 0]) => { const g = new THREE.Group(); g.position.set(pos[0], pos[1], pos[2]); p.add(g); return g; };
  /** a tapered limb from a to b */
  const seg = (p: THREE.Object3D, a: number[], b: number[], r1: number, r2: number, m: THREE.Material, sides = 6) => {
    const A = V(a), B = V(b), d = B.clone().sub(A);
    const o = add(p, new THREE.CylinderGeometry(r2, r1, d.length(), sides), m);
    o.position.copy(A).add(B).multiplyScalar(0.5); o.quaternion.setFromUnitVectors(UP, d.normalize()); return o;
  };
  const lump = (p: THREE.Object3D, pos: number[], r: number, sc: number[], m: THREE.Material, rot = [0, 0, 0]) => add(p, new THREE.DodecahedronGeometry(r, 0), m, pos, rot, sc);
  /** a spike pointing along dir */
  const spike = (p: THREE.Object3D, pos: number[], dir: number[], r: number, h: number, m: THREE.Material, sides = 4) => {
    const g = new THREE.ConeGeometry(r, h, sides); g.translate(0, h / 2, 0);
    const o = add(p, g, m, pos); o.quaternion.setFromUnitVectors(UP, V(dir).normalize()); return o;
  };
  return { mats, mat, add, pivot, seg, lump, spike };
}

function finish(root: THREE.Group, mats: THREE.MeshStandardMaterial[], parts: Record<string, THREE.Object3D>, wear: Record<string, unknown>) {
  weather(root, wear);
  merge(root, new Set([root, ...Object.values(parts)]));
  // weather() turned on vertex colors and may have swapped materials' geometry: keep the hit-flash data
  for (const m of mats) { m.userData.baseEmissive = m.emissive.clone(); m.userData.baseIntensity = m.emissiveIntensity; }
  return { root, mats, parts } as Model;
}

// ---------------------------------------------------------------------------
/** Dire wolf: shaggy mane, long snout with fangs, bushy tail, battle-worn fur. Faces +z. */
export function direWolf(): Model {
  const { mats, mat, add, pivot, seg, lump, spike } = kit();
  const fur = mat('fur_grey', '#6f737a'), fur2 = mat('fur_dark', '#41444b'), belly = mat('fur_light', '#a9a59b');
  const nose = mat('nose', '#141214', { roughness: 0.4 }), fang = mat('bone', '#e6dcc4', { roughness: 0.5 }), mouth = mat('mouth_dark', '#3a1014');
  const eye = mat('eye_glow', '#ffd23f', { emissive: '#ffb300', emissiveIntensity: 2.2 });
  const root = new THREE.Group();
  const body = pivot(root);
  // torso: deep chest, tucked waist, haunch
  lump(body, [0, 0.95, 0.32], 0.42, [0.95, 0.95, 1.05], fur);
  lump(body, [0, 0.92, -0.18], 0.36, [0.85, 0.82, 1.15], fur);
  lump(body, [0, 0.9, -0.55], 0.33, [0.95, 0.9, 0.9], fur2);
  lump(body, [0, 0.74, 0.15], 0.3, [0.7, 0.55, 1.4], belly);
  // shaggy mane: ring of spikes around the neck and back
  // ruff: two rows of fur tufts swept back along the neck and shoulders
  for (let row = 0; row < 2; row++) for (let i = 0; i < 9; i++) {
    const a = (i / 8) * Math.PI * 1.1 - Math.PI * 0.55;
    spike(body, [Math.sin(a) * (0.34 - row * 0.04), 1.08 + Math.cos(a) * 0.16 - row * 0.02, 0.55 - row * 0.2], [Math.sin(a) * 0.45, 0.35 + Math.cos(a) * 0.25, -1], 0.085, 0.3 - row * 0.05, (i + row) % 2 ? fur2 : fur);
  }
  // hackles along the spine
  for (let i = 0; i < 6; i++) spike(body, [0, 1.24 - i * 0.04, 0.2 - i * 0.15], [0, 0.45, -1], 0.06, 0.2, fur2);
  // head with long snout and open jaw
  const head = pivot(body, [0, 1.12, 0.72]);
  lump(head, [0, 0.05, 0], 0.27, [1, 0.9, 1.05], fur);
  seg(head, [0, 0.0, 0.12], [0, -0.04, 0.55], 0.17, 0.09, fur, 6);
  lump(head, [0, 0.02, 0.58], 0.07, [1.1, 0.9, 1], nose);
  const jaw = pivot(head, [0, -0.1, 0.14]);
  jaw.rotation.x = 0.22;
  seg(jaw, [0, 0, 0], [0, -0.02, 0.36], 0.11, 0.06, fur2, 5);
  add(jaw, new THREE.BoxGeometry(0.12, 0.03, 0.28), mouth, [0, 0.04, 0.18]);
  for (const sx of [-1, 1]) {
    spike(head, [sx * 0.06, -0.08, 0.44], [0, -1, 0.1], 0.022, 0.1, fang, 3);
    spike(jaw, [sx * 0.05, 0.02, 0.3], [0, 1, 0.1], 0.018, 0.08, fang, 3);
    spike(head, [sx * 0.15, 0.22, -0.05], [sx * 0.35, 1, -0.25], 0.08, 0.28, fur2, 4); // ears
    add(head, new THREE.OctahedronGeometry(0.045, 0), eye, [sx * 0.12, 0.1, 0.24], [0, 0, 0], [1.3, 0.7, 0.6]);
    spike(head, [sx * 0.2, -0.02, 0.05], [sx, -0.2, -0.6], 0.07, 0.22, fur); // cheek tufts
  }
  // legs: hip pivots swing on x; two tapered segments and a paw
  const legs: THREE.Group[] = [];
  for (const [x, z, front] of [[-0.22, 0.38, 1], [0.22, 0.38, 1], [-0.22, -0.52, 0], [0.22, -0.52, 0]] as const) {
    const l = pivot(body, [x, 0.86, z]);
    if (front) { seg(l, [0, 0, 0], [0, -0.42, 0.04], 0.11, 0.07, fur); seg(l, [0, -0.42, 0.04], [0, -0.8, 0.02], 0.065, 0.05, fur2); }
    else { seg(l, [0, 0.02, 0], [0, -0.36, -0.14], 0.14, 0.08, fur); seg(l, [0, -0.36, -0.14], [0, -0.8, -0.04], 0.07, 0.05, fur2); }
    lump(l, [0, -0.82, front ? 0.07 : 0.0], 0.08, [1, 0.55, 1.4], fur2);
    legs.push(l);
  }
  // bushy tail: stacked cones
  const tail = pivot(body, [0, 1.0, -0.82]);
  seg(tail, [0, 0, 0], [0, -0.12, -0.32], 0.1, 0.13, fur, 6);
  seg(tail, [0, -0.12, -0.32], [0, -0.3, -0.62], 0.13, 0.04, fur2, 6);
  for (let i = 0; i < 4; i++) spike(tail, [0, -0.1 - i * 0.06, -0.25 - i * 0.1], [0, 0.4, -1], 0.08, 0.22, i % 2 ? fur : fur2);
  return finish(root, mats, { body, head, tail, l0: legs[0], l1: legs[1], l2: legs[2], l3: legs[3] }, { seed: 13, dirt: 0.55, dent: 0.4, blood: 0.18, ground: 0.9, tint: [0.36, 0.3, 0.22] });
}

// ---------------------------------------------------------------------------
/** Slime: faceted glossy jelly with a dark core, floating bubbles and a little face. */
export function gelSlime(color = '#3ec46d'): Model {
  const { mats, mat, add, pivot } = kit();
  const base = new THREE.Color(color);
  const root = new THREE.Group();
  const body = pivot(root);
  const jelly = mat('slime_jelly', base, { transparent: true, opacity: 0.8, roughness: 0.15, metalness: 0.05, emissive: base.clone().multiplyScalar(0.18), emissiveIntensity: 1 });
  const core = mat('slime_core', base.clone().multiplyScalar(0.45), { roughness: 0.6 });
  const bub = mat('slime_bubble', base.clone().lerp(new THREE.Color('#ffffff'), 0.6), { transparent: true, opacity: 0.7, roughness: 0.1 });
  const ink = mat('eye_dark', '#121014', { roughness: 0.3 }), shine = mat('eye_shine', '#ffffff', { emissive: '#ffffff', emissiveIntensity: 0.8 });
  const blob = add(body, new THREE.IcosahedronGeometry(0.72, 2), jelly, [0, 0.52, 0], [0, 0, 0], [1, 0.78, 1]);
  blob.castShadow = true;
  add(body, new THREE.IcosahedronGeometry(0.3, 0), core, [0.05, 0.42, -0.05], [0.3, 0.5, 0]);
  for (const [x, y, z, r] of [[-0.25, 0.3, 0.1, 0.07], [0.3, 0.55, -0.2, 0.05], [0.1, 0.72, 0.2, 0.04], [-0.15, 0.6, -0.3, 0.06]]) add(body, new THREE.IcosahedronGeometry(r, 0), bub, [x, y, z]);
  // a drip skirt at the base
  for (let i = 0; i < 9; i++) { const a = (i / 9) * Math.PI * 2; add(body, new THREE.IcosahedronGeometry(0.16, 0), jelly, [Math.cos(a) * 0.62, 0.12, Math.sin(a) * 0.62], [0, a, 0], [1, 0.55, 1]); }
  // face: big glossy eyes + small mouth
  for (const sx of [-1, 1]) {
    add(body, new THREE.SphereGeometry(0.12, 8, 6), ink, [sx * 0.22, 0.66, 0.56], [0, 0, 0], [1, 1.15, 0.6]);
    add(body, new THREE.SphereGeometry(0.04, 5, 4), shine, [sx * 0.22 - 0.04, 0.72, 0.62]);
  }
  add(body, new THREE.TorusGeometry(0.06, 0.018, 4, 8, Math.PI), ink, [0, 0.5, 0.62], [Math.PI, 0, 0]);
  // no weathering on jelly: keep it clean and shiny
  merge(root, new Set([root, body]));
  for (const m of mats) { m.userData.baseEmissive = m.emissive.clone(); m.userData.baseIntensity = m.emissiveIntensity; }
  return { root, mats, parts: { body } };
}

// ---------------------------------------------------------------------------
/** Giant spider: armored faceted shell with a red hourglass, bristles and jointed legs. */
export function caveSpider(): Model {
  const { mats, mat, add, pivot, seg, lump, spike } = kit();
  const shell = mat('chitin', '#2a2330', { roughness: 0.5, metalness: 0.15 }), shell2 = mat('chitin_light', '#4a3d55', { roughness: 0.6 });
  const hair = mat('bristle_hair', '#1b161f'), red = mat('mark_red', '#b0141f', { emissive: '#ff2030', emissiveIntensity: 1.2 });
  const eye = mat('eye_glow', '#ff3030', { emissive: '#ff2020', emissiveIntensity: 3 }), fang = mat('bone', '#d8ccb0', { roughness: 0.5 });
  const root = new THREE.Group();
  const body = pivot(root);
  const abdomen = lump(body, [0, 0.9, -0.62], 0.6, [1, 0.85, 1.25], shell);
  lump(body, [0, 1.25, -0.6], 0.2, [0.6, 0.25, 1.1], red); // hourglass
  for (let i = 0; i < 10; i++) { const a = (i / 10) * Math.PI * 2; spike(body, [Math.cos(a) * 0.5, 0.9 + Math.sin(a) * 0.38, -0.62], [Math.cos(a), Math.sin(a) + 0.4, -0.3], 0.03, 0.2, hair, 3); }
  lump(body, [0, 0.72, 0.18], 0.34, [1.05, 0.8, 1], shell2);
  const head = pivot(body, [0, 0.72, 0.5]);
  lump(head, [0, 0, 0], 0.24, [1, 0.85, 1], shell);
  for (const [x, y, r] of [[-0.08, 0.11, 0.045], [0.08, 0.11, 0.045], [-0.16, 0.05, 0.03], [0.16, 0.05, 0.03], [-0.05, 0.19, 0.025], [0.05, 0.19, 0.025]]) add(head, new THREE.OctahedronGeometry(r, 0), eye, [x, y, 0.21]);
  for (const sx of [-1, 1]) spike(head, [sx * 0.08, -0.1, 0.16], [sx * 0.2, -1, 0.5], 0.045, 0.26, fang, 4);
  const legs: THREE.Group[] = [];
  const zs = [0.42, 0.22, 0.0, -0.22];
  for (const sx of [-1, 1]) {
    zs.forEach((z, i) => {
      const hip = pivot(body, [sx * 0.28, 0.75, z + 0.1]);
      hip.rotation.y = sx * (Math.PI / 2) - sx * (i - 1.5) * 0.45;
      const knee = [0, 0.5, 0.62], foot = [0, -0.75, 1.0];
      seg(hip, [0, 0, 0], knee, 0.06, 0.045, shell2, 5);
      seg(hip, knee, foot, 0.045, 0.02, shell, 5);
      lump(hip, knee, 0.06, [1, 1, 1], shell);
      for (let k = 0; k < 2; k++) spike(hip, [0, 0.25 + k * 0.12, 0.3 + k * 0.15], [0, 1, 0.3], 0.015, 0.1, hair, 3);
      legs.push(hip);
    });
  }
  const parts: Record<string, THREE.Object3D> = { body, head, abdomen };
  legs.forEach((l, i) => { parts[`l${i}`] = l; });
  return finish(root, mats, parts, { seed: 29, dirt: 0.45, dent: 0.35, blood: 0.1, ground: 0.6, tint: [0.3, 0.26, 0.22] });
}
