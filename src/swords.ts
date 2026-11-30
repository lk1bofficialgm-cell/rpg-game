// Original anime-style sword blades. Each builder makes a blade along +Y
// starting at the guard (y = 0), sized by `len` and `w`.

import * as THREE from 'three';

export type BladeStyle = 'long' | 'sabre' | 'buster' | 'flame' | 'war' | 'rune';

export const BLADE_NAMES: Record<BladeStyle, string> = {
  long: 'Longsword', sabre: 'Sabre', buster: 'Buster blade', flame: 'Flame blade', war: 'War blade', rune: 'Crystal runeblade',
};

/** Pick a blade for the equipped weapon (loot base name / legendary) or the forge tier. */
export function bladeFor(weaponName: string | undefined, power: string | undefined, tier: number): BladeStyle {
  if (power === 'emberfall') return 'flame';
  const n = (weaponName ?? '').toLowerCase();
  if (n.includes('sabre')) return 'sabre';
  if (n.includes('broadsword')) return 'buster';
  if (n.includes('war blade')) return 'war';
  if (n.includes('runeblade')) return 'rune';
  if (n.includes('longsword')) return 'long';
  return (['long', 'sabre', 'flame', 'rune'] as const)[Math.max(0, Math.min(3, tier))];
}

const steel = (c = '#d9e1ec') => new THREE.MeshStandardMaterial({ color: c, metalness: 0.95, roughness: 0.18 });
const glowMat = (c: string, k = 2.2) => new THREE.MeshBasicMaterial({ color: new THREE.Color(c).multiplyScalar(k), toneMapped: false });

/** Flat blade from a 2D outline (x = width, y = length), beveled to a sharp edge. */
function bladeShape(pts: [number, number][], thick: number, mat: THREE.Material) {
  const s = new THREE.Shape(pts.map(([x, y]) => new THREE.Vector2(x, y)));
  const g = new THREE.ExtrudeGeometry(s, { depth: thick, bevelEnabled: true, bevelThickness: thick * 0.9, bevelSize: thick * 0.9, bevelSegments: 1, curveSegments: 6 });
  g.translate(0, 0, -thick / 2);
  const m = new THREE.Mesh(g, mat);
  m.castShadow = true;
  return m;
}

export function makeBlade(style: BladeStyle, len: number, w: number, glow = '#000000'): THREE.Group {
  const g = new THREE.Group();
  const L = len, W = w, T = W * 0.14;
  const lit = glow !== '#000000';
  const edge = (c: string) => glowMat(c, lit ? 2.4 : 1.4);
  switch (style) {
    case 'long': {
      // clean straight blade, central fuller, accent line
      g.add(bladeShape([[-W / 2, 0], [W / 2, 0], [W / 2, L * 0.86], [0, L], [-W / 2, L * 0.86]], T, steel()));
      const ful = new THREE.Mesh(new THREE.BoxGeometry(W * 0.18, L * 0.7, T * 2.6), lit ? edge(glow) : steel('#8c96a8'));
      ful.position.y = L * 0.42; g.add(ful);
      break;
    }
    case 'sabre': {
      // slim single-edge blade with a gentle curve and a pale temper line
      const pts: [number, number][] = [];
      const N = 12;
      for (let i = 0; i <= N; i++) { const t = i / N; pts.push([-W * 0.35 + Math.sin(t * 1.3) * W * 0.55, t * L]); }
      for (let i = N; i >= 0; i--) { const t = i / N; const ww = W * 0.62 * (1 - Math.pow(t, 4)); pts.push([-W * 0.35 + Math.sin(t * 1.3) * W * 0.55 + ww, t * L * (t > 0.95 ? 0.985 : 1)]); }
      g.add(bladeShape(pts, T * 0.7, steel('#e8edf5')));
      const line = new THREE.Mesh(new THREE.BoxGeometry(W * 0.06, L * 0.85, T * 2.2), edge(lit ? glow : '#bfe6ff'));
      line.position.set(W * 0.12, L * 0.43, 0); line.rotation.z = -0.08; g.add(line);
      break;
    }
    case 'buster': {
      // huge slab: twice as wide, squared tip, bolts and a glowing core slot
      const BW = W * 2.1;
      g.add(bladeShape([[-BW / 2, 0], [BW / 2, 0], [BW / 2, L * 0.9], [BW * 0.15, L], [-BW / 2, L * 0.94]], T * 1.8, steel('#aeb6c4')));
      const slot = new THREE.Mesh(new THREE.BoxGeometry(BW * 0.16, L * 0.55, T * 4.5), edge(lit ? glow : '#4ab3ff'));
      slot.position.y = L * 0.4; g.add(slot);
      for (const y of [0.12, 0.75]) for (const x of [-0.3, 0.3]) {
        const b = new THREE.Mesh(new THREE.CylinderGeometry(BW * 0.06, BW * 0.06, T * 4.5, 8), steel('#5a6170'));
        b.rotation.x = Math.PI / 2; b.position.set(x * BW, y * L, 0); g.add(b);
      }
      break;
    }
    case 'flame': {
      // jagged flame-shaped edges, glowing ember core
      const pts: [number, number][] = [[-W * 0.45, 0]];
      for (let i = 1; i <= 6; i++) pts.push([-W * (0.45 + (i % 2 ? 0.22 : 0)) * (1 - i / 8), (i / 7) * L]);
      pts.push([0, L * 1.04]);
      for (let i = 6; i >= 1; i--) pts.push([W * (0.45 + (i % 2 ? 0 : 0.22)) * (1 - i / 8), (i / 7) * L + L * 0.04]);
      pts.push([W * 0.45, 0]);
      g.add(bladeShape(pts, T, new THREE.MeshStandardMaterial({ color: '#3a1d14', metalness: 0.7, roughness: 0.35, emissive: '#ff4a00', emissiveIntensity: 0.5 })));
      const core = new THREE.Mesh(new THREE.BoxGeometry(W * 0.16, L * 0.86, T * 2.6), edge(lit ? glow : '#ff6a00'));
      core.position.y = L * 0.45; g.add(core);
      break;
    }
    case 'war': {
      // dark blade with a serrated back and a red edge
      const pts: [number, number][] = [[-W * 0.5, 0]];
      for (let i = 1; i <= 8; i++) pts.push([-W * (i % 2 ? 0.62 : 0.5), (i / 9) * L * 0.9]);
      pts.push([0, L], [W * 0.5, L * 0.82], [W * 0.5, 0]);
      g.add(bladeShape(pts, T, steel('#2b2f38')));
      const red = new THREE.Mesh(new THREE.BoxGeometry(W * 0.08, L * 0.8, T * 2.4), edge(lit ? glow : '#ff2a3a'));
      red.position.set(W * 0.44, L * 0.41, 0); g.add(red);
      break;
    }
    case 'rune': {
      // floating crystal shards over a thin glowing spine
      const c = lit ? glow : '#7fd3ff';
      const spine = new THREE.Mesh(new THREE.BoxGeometry(W * 0.12, L * 0.95, T * 1.6), edge(c));
      spine.position.y = L * 0.47; g.add(spine);
      const crystal = new THREE.MeshPhysicalMaterial({ color: c, roughness: 0.05, metalness: 0.1, transmission: 0.4, transparent: true, opacity: 0.85, emissive: c, emissiveIntensity: 0.35 });
      const n = 5;
      for (let i = 0; i < n; i++) {
        const h = (L / n) * 0.9;
        const shard = new THREE.Mesh(new THREE.OctahedronGeometry(1, 0), crystal);
        shard.scale.set(W * 0.55 * (1 - i * 0.12), h * 0.55, T * 2.5);
        shard.position.y = (i + 0.5) * (L / n);
        shard.userData.float = i;
        shard.castShadow = true;
        g.add(shard);
      }
      break;
    }
  }
  return g;
}

/** Little idle motion for blades that have it (floating rune shards). */
export function animateBlade(g: THREE.Group, t: number) {
  g.children.forEach((c) => {
    if (c.userData.float === undefined) return;
    const i = c.userData.float as number;
    c.position.x = Math.sin(t * 2 + i) * 0.012;
    c.rotation.y = t * 1.5 + i;
  });
}
