// Low-poly characters and monsters built from simple shapes.
import * as THREE from 'three';
import type { Knight } from './knight';

export interface Model {
  root: THREE.Group;
  mats: THREE.MeshStandardMaterial[];
  parts: Record<string, THREE.Object3D>;
  anim?: Knight;
  /** Claude Design monster: its own idle/attack animation and joints */
  /** height of the health bar above the feet (AI-made characters) */
  top?: number;
  /** skeleton-free AI creature, animated in its shader */
  beast?: import('./aimodels').Beast;
  cd?: { id: string; update: (mode: string, t: number) => void; rig: Record<string, THREE.Object3D> };
}

function maker() {
  const mats: THREE.MeshStandardMaterial[] = [];
  const mat = (color: THREE.ColorRepresentation, extra: THREE.MeshStandardMaterialParameters = {}) => {
    const m = new THREE.MeshStandardMaterial({ color, flatShading: true, roughness: 0.75, ...extra });
    m.userData.baseEmissive = (m.emissive as THREE.Color).clone();
    m.userData.baseIntensity = m.emissiveIntensity;
    mats.push(m);
    return m;
  };
  const add = (parent: THREE.Object3D, geo: THREE.BufferGeometry, m: THREE.Material, x = 0, y = 0, z = 0) => {
    const mesh = new THREE.Mesh(geo, m);
    mesh.position.set(x, y, z);
    mesh.castShadow = true;
    parent.add(mesh);
    return mesh;
  };
  const box = (parent: THREE.Object3D, w: number, h: number, d: number, m: THREE.Material, x = 0, y = 0, z = 0) =>
    add(parent, new THREE.BoxGeometry(w, h, d), m, x, y, z);
  const pivot = (parent: THREE.Object3D, x: number, y: number, z: number) => {
    const g = new THREE.Group();
    g.position.set(x, y, z);
    parent.add(g);
    return g;
  };
  return { mats, mat, add, box, pivot };
}

/** Flash a model a color (for hits and wind-ups). amount 0 = normal. */
export function tint(m: Model, color: THREE.ColorRepresentation, amount: number) {
  const c = new THREE.Color(color);
  for (const mat of m.mats) {
    if (amount <= 0) {
      mat.emissive.copy(mat.userData.baseEmissive);
      mat.emissiveIntensity = mat.userData.baseIntensity;
    } else {
      mat.emissive.copy(c);
      mat.emissiveIntensity = amount;
    }
  }
}

export interface HumanOpts {
  skin?: string; shirt: string; pants: string; hair?: string; boots?: string;
  hat?: 'helmet' | 'hood' | 'wizard' | 'bandana' | 'none'; hatColor?: string;
  beard?: string; cape?: string; apron?: string; scale?: number; eyes?: string; ears?: boolean;
}

export function humanoid(o: HumanOpts): Model {
  const { mats, mat, add, box, pivot } = maker();
  const root = new THREE.Group();
  const body = pivot(root, 0, 0, 0);
  const skin = mat(o.skin ?? '#f1c27d');
  const shirt = mat(o.shirt);
  const pants = mat(o.pants);
  const boots = mat(o.boots ?? '#3a2a1a');

  const legL = pivot(body, -0.17, 0.78, 0);
  const legR = pivot(body, 0.17, 0.78, 0);
  for (const leg of [legL, legR]) {
    box(leg, 0.24, 0.6, 0.26, pants, 0, -0.3, 0);
    box(leg, 0.27, 0.22, 0.34, boots, 0, -0.68, 0.04);
  }
  const torso = pivot(body, 0, 0.78, 0);
  box(torso, 0.66, 0.72, 0.4, shirt, 0, 0.36, 0);
  box(torso, 0.7, 0.1, 0.44, mat('#3a2a1a'), 0, 0.05, 0);
  if (o.apron) box(torso, 0.5, 0.8, 0.05, mat(o.apron), 0, 0.2, 0.22);
  if (o.cape) {
    const capePivot = pivot(torso, 0, 0.7, -0.22);
    box(capePivot, 0.62, 1.05, 0.05, mat(o.cape, { side: THREE.DoubleSide }), 0, -0.52, 0);
    root.userData.cape = capePivot;
  }
  const armL = pivot(torso, -0.44, 0.66, 0);
  const armR = pivot(torso, 0.44, 0.66, 0);
  for (const arm of [armL, armR]) {
    box(arm, 0.2, 0.58, 0.22, shirt, 0, -0.27, 0);
    box(arm, 0.19, 0.17, 0.2, skin, 0, -0.62, 0);
  }
  const head = pivot(torso, 0, 0.74, 0);
  box(head, 0.48, 0.46, 0.46, skin, 0, 0.23, 0);
  const eye = mat(o.eyes ?? '#1a1a1a', o.eyes ? { emissive: o.eyes, emissiveIntensity: 0.8 } : {});
  box(head, 0.08, 0.1, 0.03, eye, -0.11, 0.25, 0.235);
  box(head, 0.08, 0.1, 0.03, eye, 0.11, 0.25, 0.235);
  if (o.ears) {
    box(head, 0.3, 0.1, 0.08, skin, -0.33, 0.28, 0).rotation.z = 0.4;
    box(head, 0.3, 0.1, 0.08, skin, 0.33, 0.28, 0).rotation.z = -0.4;
  }
  if (o.hair) {
    const hair = mat(o.hair);
    box(head, 0.52, 0.14, 0.5, hair, 0, 0.5, 0);
    box(head, 0.52, 0.34, 0.12, hair, 0, 0.32, -0.21);
  }
  if (o.beard) box(head, 0.44, 0.26, 0.1, mat(o.beard), 0, 0.06, 0.24);
  const hatC = o.hatColor ?? '#777';
  if (o.hat === 'helmet') {
    const metal = mat(hatC, { metalness: 0.6, roughness: 0.35 });
    box(head, 0.56, 0.4, 0.54, metal, 0, 0.36, 0);
    box(head, 0.44, 0.06, 0.04, mat('#111'), 0, 0.27, 0.275);
    box(head, 0.08, 0.3, 0.4, mat('#c0392b'), 0, 0.7, -0.05);
  } else if (o.hat === 'hood') {
    box(head, 0.56, 0.5, 0.54, mat(hatC), 0, 0.33, -0.04);
  } else if (o.hat === 'wizard') {
    const h = mat(hatC);
    add(head, new THREE.CylinderGeometry(0.45, 0.45, 0.06, 8), h, 0, 0.5, 0);
    add(head, new THREE.ConeGeometry(0.28, 0.7, 7), h, 0, 0.85, 0).rotation.z = 0.15;
  } else if (o.hat === 'bandana') {
    box(head, 0.52, 0.12, 0.5, mat(hatC), 0, 0.42, 0);
  }
  root.scale.setScalar(o.scale ?? 1);
  return { root, mats, parts: { body, torso, head, armL, armR, legL, legR } };
}

export function knight(): Model {
  const m = humanoid({ shirt: '#5b7aa6', pants: '#3b4252', hat: 'helmet', hatColor: '#c8ccd4', cape: '#b3262e', boots: '#2a2a33' });
  const { mat, box, add, pivot } = maker();
  const steel = mat('#dfe6ee', { metalness: 0.8, roughness: 0.25 });
  const gold = mat('#e5b13a', { metalness: 0.7, roughness: 0.3 });
  // Sword in right hand, blade pointing forward
  const sword = pivot(m.parts.armR, 0, -0.64, 0.02);
  sword.rotation.x = Math.PI / 2;
  box(sword, 0.08, 0.3, 0.08, mat('#4a2e1a'), 0, -0.05, 0);
  box(sword, 0.42, 0.07, 0.1, gold, 0, 0.12, 0);
  const blade = box(sword, 0.1, 1.15, 0.035, steel, 0, 0.72, 0);
  add(sword, new THREE.ConeGeometry(0.07, 0.18, 4), steel, 0, 1.38, 0).rotation.y = Math.PI / 4;
  // Shield on left arm
  const shield = pivot(m.parts.armL, -0.14, -0.38, 0.06);
  box(shield, 0.07, 0.62, 0.5, mat('#3e5f8a', { metalness: 0.3 }), 0, 0, 0);
  box(shield, 0.09, 0.2, 0.2, gold, -0.01, 0, 0);
  // Shoulder pads
  box(m.parts.armL, 0.3, 0.14, 0.32, steel, 0, 0.02, 0);
  box(m.parts.armR, 0.3, 0.14, 0.32, steel, 0, 0.02, 0);
  // Share the new materials with the model so they flash too
  m.root.traverse((o) => {
    if (o instanceof THREE.Mesh && o.material instanceof THREE.MeshStandardMaterial && !m.mats.includes(o.material)) {
      o.material.userData.baseEmissive ??= o.material.emissive.clone();
      o.material.userData.baseIntensity ??= o.material.emissiveIntensity;
      m.mats.push(o.material);
    }
  });
  m.parts.sword = sword;
  m.parts.blade = blade;
  return m;
}

export function slime(color = '#3ec46d'): Model {
  const { mats, mat, add } = maker();
  const root = new THREE.Group();
  const body = new THREE.Group();
  root.add(body);
  const jelly = new THREE.MeshPhysicalMaterial({ color, transparent: true, opacity: 0.82, roughness: 0.12, clearcoat: 1, clearcoatRoughness: 0.1, flatShading: false });
  jelly.userData.baseEmissive = jelly.emissive.clone();
  jelly.userData.baseIntensity = 1;
  mats.push(jelly);
  const blob = add(body, new THREE.SphereGeometry(0.7, 28, 20), jelly, 0, 0.5, 0);
  blob.scale.set(1, 0.78, 1);
  add(body, new THREE.IcosahedronGeometry(0.28, 0), mat(new THREE.Color(color).multiplyScalar(0.6)), 0, 0.45, 0);
  const eye = mat('#111');
  add(body, new THREE.SphereGeometry(0.1, 6, 5), eye, -0.22, 0.65, 0.55);
  add(body, new THREE.SphereGeometry(0.1, 6, 5), eye, 0.22, 0.65, 0.55);
  add(body, new THREE.SphereGeometry(0.06, 5, 4), mat('#ffffff', { emissive: '#ffffff', emissiveIntensity: 0.5 }), -0.3, 0.9, 0.35);
  return { root, mats, parts: { body } };
}

export function wolf(): Model {
  const { mats, mat, box, add, pivot } = maker();
  const root = new THREE.Group();
  const body = pivot(root, 0, 0, 0);
  const fur = mat('#7d838c'), dark = mat('#5a5f66'), light = mat('#b8bdc4');
  box(body, 0.6, 0.55, 1.35, fur, 0, 0.85, 0);
  box(body, 0.66, 0.5, 0.5, dark, 0, 0.95, 0.35);
  const head = pivot(body, 0, 1.0, 0.75);
  box(head, 0.46, 0.42, 0.5, fur, 0, 0.05, 0.1);
  box(head, 0.26, 0.22, 0.35, light, 0, -0.04, 0.48);
  box(head, 0.1, 0.08, 0.06, mat('#111'), 0, 0.04, 0.66);
  const eye = mat('#ffcc00', { emissive: '#ffaa00', emissiveIntensity: 1 });
  box(head, 0.08, 0.06, 0.04, eye, -0.13, 0.13, 0.36);
  box(head, 0.08, 0.06, 0.04, eye, 0.13, 0.13, 0.36);
  add(head, new THREE.ConeGeometry(0.09, 0.24, 4), dark, -0.14, 0.34, 0);
  add(head, new THREE.ConeGeometry(0.09, 0.24, 4), dark, 0.14, 0.34, 0);
  const legs: THREE.Group[] = [];
  for (const [x, z] of [[-0.2, 0.5], [0.2, 0.5], [-0.2, -0.5], [0.2, -0.5]]) {
    const l = pivot(body, x, 0.62, z);
    box(l, 0.16, 0.62, 0.18, dark, 0, -0.3, 0);
    legs.push(l);
  }
  const tail = pivot(body, 0, 1.0, -0.68);
  box(tail, 0.14, 0.14, 0.6, fur, 0, 0, -0.28).rotation.x = 0.4;
  return { root, mats, parts: { body, head, tail, l0: legs[0], l1: legs[1], l2: legs[2], l3: legs[3] } };
}

export function goblin(): Model {
  const m = humanoid({ skin: '#7bb05a', shirt: '#7b5230', pants: '#4a3420', hat: 'bandana', hatColor: '#8e2b2b', scale: 0.82, eyes: '#ffe14a', ears: true });
  const club = new THREE.Group();
  club.position.set(0, -0.64, 0.02);
  club.rotation.x = Math.PI / 2;
  const wood = new THREE.MeshStandardMaterial({ color: '#8b6a3e', flatShading: true });
  wood.userData.baseEmissive = wood.emissive.clone();
  wood.userData.baseIntensity = 1;
  const handle = new THREE.Mesh(new THREE.CylinderGeometry(0.06, 0.08, 0.9, 6), wood);
  handle.position.y = 0.35;
  const head = new THREE.Mesh(new THREE.DodecahedronGeometry(0.24, 0), wood);
  head.position.y = 0.85;
  handle.castShadow = head.castShadow = true;
  club.add(handle, head);
  m.parts.armR.add(club);
  m.mats.push(wood);
  return m;
}

export function warden(): Model {
  const { mats, mat, add, pivot } = maker();
  const root = new THREE.Group();
  const body = pivot(root, 0, 0, 0);
  const stone = mat('#6e6e78'), stone2 = mat('#85858f'), moss = mat('#4f7a3a');
  const glow = mat('#ff8c1a', { emissive: '#ff6a00', emissiveIntensity: 2 });
  const dodec = (r: number) => new THREE.DodecahedronGeometry(r, 0);
  add(body, dodec(1.7), stone, 0, 3.2, 0).scale.set(1.15, 1, 0.9);
  add(body, dodec(0.6), moss, 0.9, 4.3, -0.5);
  add(body, dodec(0.5), moss, -1.1, 2.6, 0.4);
  const core = add(body, new THREE.IcosahedronGeometry(0.45, 0), glow, 0, 3.2, 1.35);
  const head = pivot(body, 0, 4.9, 0.2);
  add(head, dodec(0.85), stone2, 0, 0, 0);
  add(head, new THREE.BoxGeometry(0.28, 0.14, 0.1), glow, -0.3, 0.05, 0.75);
  add(head, new THREE.BoxGeometry(0.28, 0.14, 0.1), glow, 0.3, 0.05, 0.75);
  const arms: THREE.Group[] = [];
  for (const s of [-1, 1]) {
    const a = pivot(body, s * 2.0, 4.0, 0);
    add(a, dodec(0.75), stone2, 0, -0.4, 0);
    add(a, dodec(0.62), stone, 0, -1.4, 0);
    add(a, dodec(0.95), stone2, 0, -2.5, 0.1);
    arms.push(a);
  }
  const legs: THREE.Group[] = [];
  for (const s of [-1, 1]) {
    const l = pivot(body, s * 0.85, 1.7, 0);
    add(l, new THREE.BoxGeometry(0.95, 1.6, 1.0), stone, 0, -0.8, 0);
    legs.push(l);
  }
  return { root, mats, parts: { body, head, core, armL: arms[0], armR: arms[1], legL: legs[0], legR: legs[1] } };
}

/** A floating "!" or "?" marker for quest givers. */
export function marker(text: string, color: string) {
  const c = document.createElement('canvas');
  c.width = c.height = 64;
  const g = c.getContext('2d')!;
  g.fillStyle = color;
  g.beginPath();
  g.arc(32, 32, 26, 0, Math.PI * 2);
  g.fill();
  g.lineWidth = 4;
  g.strokeStyle = '#3a2a00';
  g.stroke();
  g.fillStyle = '#3a2a00';
  g.font = 'bold 40px sans-serif';
  g.textAlign = 'center';
  g.textBaseline = 'middle';
  g.fillText(text, 32, 34);
  const s = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(c), depthTest: false }));
  s.scale.set(0.7, 0.7, 0.7);
  s.renderOrder = 10;
  return s;
}

export function chest(): Model {
  const { mats, mat, box, pivot } = maker();
  const root = new THREE.Group();
  const wood = mat('#8b5a2b'), gold = mat('#e5b13a', { metalness: 0.7, roughness: 0.3 });
  box(root, 1.0, 0.55, 0.7, wood, 0, 0.28, 0);
  box(root, 1.04, 0.08, 0.74, gold, 0, 0.5, 0);
  const lid = pivot(root, 0, 0.55, -0.35);
  box(lid, 1.0, 0.25, 0.7, wood, 0, 0.12, 0.35);
  box(lid, 0.16, 0.2, 0.06, gold, 0, 0.05, 0.71);
  return { root, mats, parts: { lid } };
}

/** A skeleton warrior. Bigger versions are used as dungeon mini-bosses. */
export function skeleton(o: { scale?: number; eyes?: string; armor?: string; helmet?: boolean } = {}): Model {
  const m = humanoid({
    skin: '#e8e2d0', shirt: o.armor ?? '#d9d2bf', pants: '#cfc8b5', boots: '#9a9384',
    eyes: o.eyes ?? '#5ff3ff', hat: o.helmet ? 'helmet' : 'none', hatColor: '#5a5a66', scale: o.scale ?? 1,
  });
  const bone = new THREE.MeshStandardMaterial({ color: '#3a3428', flatShading: true });
  bone.userData.baseEmissive = bone.emissive.clone();
  bone.userData.baseIntensity = 1;
  m.mats.push(bone);
  for (let i = 0; i < 3; i++) {
    const rib = new THREE.Mesh(new THREE.BoxGeometry(0.68, 0.05, 0.42), bone);
    rib.position.set(0, 0.25 + i * 0.16, 0);
    m.parts.torso.add(rib);
  }
  const jaw = new THREE.Mesh(new THREE.BoxGeometry(0.3, 0.05, 0.03), bone);
  jaw.position.set(0, 0.08, 0.235);
  m.parts.head.add(jaw);
  // Rusty sword
  const steel = new THREE.MeshStandardMaterial({ color: '#9aa0a8', metalness: 0.6, roughness: 0.5, flatShading: true });
  steel.userData.baseEmissive = steel.emissive.clone();
  steel.userData.baseIntensity = 1;
  m.mats.push(steel);
  const sword = new THREE.Group();
  sword.position.set(0, -0.64, 0.02);
  sword.rotation.x = Math.PI / 2;
  const blade = new THREE.Mesh(new THREE.BoxGeometry(0.09, 1.0, 0.03), steel);
  blade.position.y = 0.55;
  const guard = new THREE.Mesh(new THREE.BoxGeometry(0.34, 0.06, 0.08), bone);
  guard.position.y = 0.05;
  blade.castShadow = true;
  sword.add(blade, guard);
  m.parts.armR.add(sword);
  return m;
}

/** A giant cave spider: eight jointed legs, glowing eyes and a red hourglass. */
export function spider(): Model {
  const { mats, mat, add, pivot } = maker();
  const root = new THREE.Group();
  const body = pivot(root, 0, 0, 0);
  const shell = mat('#2b2433', { roughness: 0.45, metalness: 0.2 });
  const shell2 = mat('#3d3248', { roughness: 0.5 });
  const red = mat('#c0182a', { emissive: '#ff1a2a', emissiveIntensity: 0.9 });
  const eye = new THREE.MeshBasicMaterial({ color: new THREE.Color('#ff3a3a').multiplyScalar(3), toneMapped: false });
  const abdomen = add(body, new THREE.SphereGeometry(0.62, 12, 9), shell, 0, 0.85, -0.6);
  abdomen.scale.set(1, 0.82, 1.25);
  add(body, new THREE.OctahedronGeometry(0.16, 0), red, 0, 1.36, -0.62).scale.set(1, 0.4, 1.6);
  add(body, new THREE.SphereGeometry(0.36, 10, 8), shell2, 0, 0.72, 0.18);
  const head = pivot(body, 0, 0.7, 0.52);
  add(head, new THREE.SphereGeometry(0.24, 10, 8), shell, 0, 0, 0);
  for (const [x, y] of [[-0.08, 0.1], [0.08, 0.1], [-0.15, 0.04], [0.15, 0.04], [-0.05, 0.18], [0.05, 0.18]]) add(head, new THREE.SphereGeometry(0.035, 6, 5), eye, x, y, 0.21);
  for (const sx of [-1, 1]) add(head, new THREE.ConeGeometry(0.04, 0.22, 5), mat('#d8d0bc'), sx * 0.08, -0.16, 0.18).rotation.x = Math.PI * 0.85;
  const legs: THREE.Group[] = [];
  const zs = [0.42, 0.22, 0.0, -0.22];
  for (const sx of [-1, 1]) {
    zs.forEach((z, i) => {
      const hip = pivot(body, sx * 0.28, 0.75, z + 0.1);
      hip.rotation.y = sx * (Math.PI / 2) - sx * (i - 1.5) * 0.45;
      const upper = pivot(hip, 0, 0, 0);
      upper.rotation.z = 0; // swing axis stays on the hip
      const seg1 = add(upper, new THREE.CylinderGeometry(0.05, 0.065, 0.8, 5), shell2, 0, 0.25, 0.32);
      seg1.rotation.x = Math.PI / 2 - 0.65;
      const knee = pivot(upper, 0, 0.5, 0.64);
      const seg2 = add(knee, new THREE.CylinderGeometry(0.025, 0.05, 1.05, 5), shell, 0, -0.4, 0.28);
      seg2.rotation.x = -0.6;
      legs.push(hip);
    });
  }
  const parts: Record<string, THREE.Object3D> = { body, head, abdomen };
  legs.forEach((l, i) => { parts[`l${i}`] = l; });
  return { root, mats, parts };
}
