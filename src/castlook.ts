// Makes the older, cuter villager and monster models sit in the grim rust look.
//
// Three things happen to each model, once, in its rest pose (before any animation is made for it):
//   1. reshape  – the proportions are changed through the skeleton (smaller head, longer legs, narrower limbs) and the
//                 result is baked into the mesh and into a new rest pose, so animations only ever turn the bones.
//   2. repaint  – the colour texture is redrawn in a canvas: candy colours are pulled to rust, iron, bone, soot and navy,
//                 everything is darkened, and dirt creeps up from the feet. Skin stays readable.
//   3. material – the same treatment the hero has: no metal shine, chunky texels, and a little self-light.
import * as THREE from 'three';

const wpos = (o: THREE.Object3D) => o.getWorldPosition(new THREE.Vector3());
const sstep = (a: number, b: number, x: number) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };

// ---------------------------------------------------------------------------------------------------------
// What each character gets
// ---------------------------------------------------------------------------------------------------------
interface Shape {
  /** head size, hair and hat with it (1 = as made) */
  head?: number;
  /** neck length */
  neck?: number;
  /** torso length */
  torso?: number;
  /** torso width and depth */
  chest?: number;
  /** pelvis width */
  hips?: number;
  /** shoulder width */
  shoulders?: number;
  /** leg length */
  legs?: number;
  /** arm length */
  arms?: number;
  /** arm and leg thickness */
  limbs?: number;
  /** hand size */
  hands?: number;
  /** foot size */
  feet?: number;
}
/** One entry per 30° of hue, starting at red: [new hue in degrees, colourfulness ×, brightness ×]. */
type HueRow = [number, number, number];
interface Paint {
  /** overall brightness × */
  dark?: number;
  /** overall colourfulness × */
  sat?: number;
  /** dirt creeping up from the feet (0..1) */
  grime?: number;
  /** rust blooming on grey metal (0..1) */
  rust?: number;
  /** self-light, so the figure never sinks into black */
  lift?: number;
  /** changes to the hue table, by row (0 = red, 1 = orange, 2 = yellow, 3 = lime, 4 = green, 5 = sea, 6 = cyan, 7 = azure, 8 = blue, 9 = violet, 10 = magenta, 11 = rose) */
  hue?: Record<number, HueRow>;
  /** white and pale cloth: brightness × */
  white?: number;
  /** skin: [colourfulness ×, brightness ×] */
  skin?: [number, number];
  /** hot orange paint (lava cracks, ember eyes) keeps glowing this strongly (0 = no glow) */
  glow?: number;
}
interface Look { shape?: Shape; paint?: Paint }

// Default hue table for the grim palette: reds go to dull crimson, oranges to rust, yellows to bone and ochre,
// greens to drab olive, teals to cold steel, blues to deep navy, purples to wine.
const HUES: HueRow[] = [
  [5, 0.8, 0.72], [21, 0.72, 0.78], [38, 0.5, 0.82], [62, 0.4, 0.62], [80, 0.36, 0.52], [150, 0.25, 0.55],
  [200, 0.26, 0.6], [215, 0.42, 0.52], [224, 0.48, 0.46], [250, 0.34, 0.48], [330, 0.4, 0.52], [350, 0.6, 0.62],
];

const VILLAGER: Paint = { dark: 0.9, sat: 1, grime: 0.7, rust: 0.5, lift: 0.4, white: 0.74, skin: [0.8, 0.92] };
const MONSTER: Paint = { dark: 0.85, sat: 0.9, grime: 0.5, rust: 0.6, lift: 0.42, white: 0.8, skin: [0.6, 0.8] };

const LOOKS: Record<string, Look> = {
  // villagers
  elder: { shape: { head: 0.86, legs: 1.06, limbs: 0.94 }, paint: VILLAGER },
  lysa: { shape: { head: 0.8, legs: 1.1, limbs: 0.94 }, paint: { ...VILLAGER, white: 0.45, dark: 0.82 } },
  // pip, wren, juno, mira and the guard were the four-and-one the cast pass left too cute: pushed further (smaller heads,
  // longer legs, thinner limbs), their candy colours drained and grime laid on thicker
  pip: { shape: { head: 0.68, legs: 1.38, chest: 0.8, hips: 0.8, limbs: 0.86, arms: 1.08, hands: 0.85, feet: 0.85 }, paint: { ...VILLAGER, white: 0.4, dark: 0.72, sat: 0.7, grime: 0.95, skin: [0.6, 0.72] } },
  bram: { shape: { head: 0.92, legs: 1.08 }, paint: VILLAGER },
  guard: { shape: { head: 0.72, legs: 1.14, limbs: 0.92, shoulders: 1.06 }, paint: { ...VILLAGER, dark: 0.8, sat: 0.75, rust: 1, grime: 0.85, hue: { 2: [34, 0.42, 0.55], 7: [212, 0.2, 0.34], 8: [220, 0.22, 0.3] } } },
  wren: { shape: { head: 0.68, legs: 1.26, torso: 1.14, limbs: 0.88, hands: 0.85 }, paint: { ...VILLAGER, white: 0.45, dark: 0.74, sat: 0.75, grime: 0.95, skin: [0.65, 0.8] } },
  kaito: { shape: { head: 0.95 }, paint: { ...VILLAGER, dark: 1.15, lift: 0.5, grime: 0.45, skin: [0.7, 0.72], white: 0.6 } },
  mira: { shape: { head: 0.8, legs: 1.08, limbs: 0.92 }, paint: { ...VILLAGER, dark: 0.76, sat: 0.7, grime: 0.8, hue: { 7: [222, 0.3, 0.42], 8: [228, 0.32, 0.38], 9: [258, 0.26, 0.4] } } },
  juno: { shape: { head: 0.72, legs: 1.16, limbs: 0.9 }, paint: { ...VILLAGER, white: 0.36, dark: 0.74, sat: 0.72, grime: 0.9, skin: [0.65, 0.76], hue: { 0: [2, 0.55, 0.55], 1: [16, 0.5, 0.5] } } },
  // monsters
  cultist: { shape: { head: 0.92 }, paint: MONSTER },
  skeleton: { shape: { head: 0.94 }, paint: MONSTER },
  boss: { shape: { head: 0.95 }, paint: MONSTER },
  orc: { shape: { head: 0.95 }, paint: MONSTER },
  archer: { shape: { head: 0.92 }, paint: MONSTER },
  ghoul: { paint: MONSTER },
  imp: { paint: { ...MONSTER, glow: 1 } },
};

/** Which hand holds something baked into the mesh (same list the loader uses to stiffen held gear). */
const HELD: Record<string, ('Left' | 'Right')[]> = {
  guard: ['Right'], mira: ['Right'], lysa: ['Right'], bram: ['Right'], elder: ['Right'], boss: ['Right'], orc: ['Right'], archer: ['Left'],
};

// ---------------------------------------------------------------------------------------------------------
// 1. Proportions
// ---------------------------------------------------------------------------------------------------------
/** Change the proportions in the rest pose and bake the result into the mesh and the skeleton. */
function reshape(inner: THREE.Object3D, s: Shape, held: ('Left' | 'Right')[]) {
  inner.updateMatrixWorld(true);
  const meshes: THREE.SkinnedMesh[] = [], bones: THREE.Bone[] = [];
  inner.traverse((o) => { // parents come first
    if ((o as THREE.SkinnedMesh).isSkinnedMesh) meshes.push(o as THREE.SkinnedMesh);
    else if ((o as THREE.Bone).isBone) bones.push(o as THREE.Bone);
  });
  const by = new Map(bones.map((b) => [b.name, b]));
  const need = ['Hips', 'Head', 'LeftArm', 'RightArm', 'LeftUpLeg', 'LeftFoot'];
  if (!meshes.length || need.some((n) => !by.has(n))) return;
  const top = by.get('head_end') ?? by.get('Head')!, toe = by.get('LeftToeBase') ?? by.get('LeftFoot')!;

  // the body's own directions: side (towards its left hand), up, forward
  const S = wpos(by.get('LeftArm')!).sub(wpos(by.get('RightArm')!)); S.y = 0; S.normalize();
  const U = new THREE.Vector3(0, 1, 0), F = new THREE.Vector3().crossVectors(S, U).normalize();
  /** A stretch of a along the side axis, b along up, c along forward. */
  const lin = (a: number, b: number, c: number) => {
    const m = new THREE.Matrix3().set(0, 0, 0, 0, 0, 0, 0, 0, 0), e = m.elements;
    for (const [v, k] of [[S, a], [U, b], [F, c]] as [THREE.Vector3, number][]) {
      const q = [v.x, v.y, v.z];
      for (let col = 0; col < 3; col++) for (let row = 0; row < 3; row++) e[col * 3 + row] += k * q[row] * q[col];
    }
    return m;
  };
  const head = s.head ?? 1, neck = s.neck ?? 1, torso = s.torso ?? 1, chest = s.chest ?? 1, hips = s.hips ?? 1, sh = s.shoulders ?? 1;
  const legs = s.legs ?? 1, arms = s.arms ?? 1, limbs = s.limbs ?? 1, hands = s.hands ?? 1, feet = s.feet ?? 1;
  const linFor = (n: string): THREE.Matrix3 => {
    if (n === 'Hips') return lin(hips, 1, chest);
    if (n.startsWith('Spine')) return lin(chest, torso, chest);
    if (n === 'neck') return lin(1, neck, 1);
    if (n === 'Head' || n === 'headfront' || n === 'head_end') return lin(head, head, head);
    if (n.endsWith('Shoulder')) return lin(sh, 1, 1);
    if (n.endsWith('ForeArm') || n.endsWith('Arm')) return lin(arms, limbs, limbs);
    if (n.endsWith('Hand')) return lin(hands, hands, hands);
    if (n.endsWith('UpLeg') || n.endsWith('Leg')) return lin(limbs, legs, limbs);
    if (n.endsWith('Foot') || n.endsWith('ToeBase')) return lin(feet, feet, feet);
    return lin(1, 1, 1);
  };

  // where every joint was, where it goes, and the stretch of the flesh around it
  const oldP = new Map<THREE.Bone, THREE.Vector3>(), newP = new Map<THREE.Bone, THREE.Vector3>(), L = new Map<THREE.Bone, THREE.Matrix3>();
  for (const b of bones) oldP.set(b, wpos(b));
  for (const b of bones) {
    const p = b.parent as THREE.Bone;
    if (!p?.isBone || !newP.has(p)) newP.set(b, oldP.get(b)!.clone());
    else newP.set(b, oldP.get(b)!.clone().sub(oldP.get(p)!).applyMatrix3(L.get(p)!).add(newP.get(p)!));
    L.set(b, linFor(b.name));
  }
  const span0 = wpos(top).y - wpos(toe).y;

  // move the flesh: every vertex follows the joints it hangs on
  const footBone = (n: string) => n.endsWith('Foot') || n.endsWith('ToeBase');
  let sole0 = Infinity, sole1 = Infinity;
  const hipsX = oldP.get(by.get('Hips')!)!.dot(S);
  const v = new THREE.Vector3(), nv = new THREE.Vector3(), acc = new THREE.Vector3(), nacc = new THREE.Vector3(), t = new THREE.Vector3();
  const olds = new Map<THREE.Skeleton, THREE.Matrix4[]>();
  for (const sm of meshes) {
    const sk = sm.skeleton, g = sm.geometry;
    const pos = g.getAttribute('position'), nor = g.getAttribute('normal'), si = g.getAttribute('skinIndex'), sw = g.getAttribute('skinWeight');
    if (!pos || !si || !sw || !sk.bones.length) continue;
    // bind space → the world as it stands now (every bone gives the same answer in the rest pose)
    const M = new THREE.Matrix4().multiplyMatrices(sk.bones[0].matrixWorld, sk.boneInverses[0]);
    if (!olds.has(sk)) olds.set(sk, sk.bones.map((b, i) => new THREE.Matrix4().multiplyMatrices(b.matrixWorld, sk.boneInverses[i])));
    const toWorld = M.clone().multiply(sm.bindMatrix), fromWorld = toWorld.clone().invert();
    const nTo = new THREE.Matrix3().getNormalMatrix(toWorld), nFrom = new THREE.Matrix3().getNormalMatrix(fromWorld);
    const Linv = sk.bones.map((b) => { const m = L.get(b as THREE.Bone); return m ? m.clone().invert().transpose() : new THREE.Matrix3(); });
    // held gear: everything out past the wrist goes with the hand in one piece
    const grips = held.map((side) => {
      const e = by.get(`${side}ForeArm`), h = by.get(`${side}Hand`);
      if (!e || !h) return null;
      const dir = Math.sign(oldP.get(e)!.dot(S) - hipsX) || 1;
      return { dir, edge: oldP.get(h)!.dot(S) - dir * (span0 / 0.96) * 0.085, bi: sk.bones.indexOf(h) };
    }).filter((x): x is { dir: number; edge: number; bi: number } => !!x && x.bi >= 0);
    const out = new Float32Array(pos.count * 3), nout = nor ? new Float32Array(pos.count * 3) : null;
    for (let i = 0; i < pos.count; i++) {
      v.fromBufferAttribute(pos, i).applyMatrix4(toWorld);
      if (nor) nv.fromBufferAttribute(nor, i).applyMatrix3(nTo);
      let grip = -1;
      for (const gr of grips) if ((v.dot(S) - gr.edge) * gr.dir > 0) grip = gr.bi;
      acc.set(0, 0, 0); nacc.set(0, 0, 0);
      let tw = 0, fw = 0;
      for (let k = 0; k < 4; k++) {
        const w = grip >= 0 ? (k === 0 ? 1 : 0) : sw.getComponent(i, k);
        if (w <= 0) continue;
        const bi = grip >= 0 ? grip : si.getComponent(i, k), b = sk.bones[bi] as THREE.Bone;
        const o = oldP.get(b), n = newP.get(b), l = L.get(b);
        if (!o || !n || !l) { acc.addScaledVector(v, w); if (nor) nacc.addScaledVector(nv, w); tw += w; continue; }
        acc.addScaledVector(t.copy(v).sub(o).applyMatrix3(l).add(n), w);
        if (nor) nacc.addScaledVector(t.copy(nv).applyMatrix3(Linv[bi]), w);
        tw += w;
        if (footBone(b.name)) fw += w;
      }
      if (tw > 0) acc.multiplyScalar(1 / tw); else acc.copy(v);
      if (fw > tw * 0.6) { sole0 = Math.min(sole0, v.y); sole1 = Math.min(sole1, acc.y); }
      acc.applyMatrix4(fromWorld).toArray(out, i * 3);
      if (nor && nout) nacc.applyMatrix3(nFrom).normalize().toArray(nout, i * 3);
    }
    g.setAttribute('position', new THREE.BufferAttribute(out, 3));
    if (nout) g.setAttribute('normal', new THREE.BufferAttribute(nout, 3));
    g.deleteAttribute('tangent');
    g.boundingBox = null; g.boundingSphere = null;
  }

  // move the joints, then make this the new rest pose
  for (const b of bones) {
    const p = b.parent!;
    b.position.copy(p.worldToLocal(newP.get(b)!.clone()));
    b.updateMatrix();
    b.matrixWorld.multiplyMatrices(p.matrixWorld, b.matrix);
  }
  for (const [sk, old] of olds) sk.bones.forEach((b, i) => sk.boneInverses[i].copy(b.matrixWorld).invert().multiply(old[i]));
  inner.updateMatrixWorld(true);

  // same height as before (head to toe on the skeleton), soles back on the ground, hips over the middle
  const span1 = wpos(top).y - wpos(toe).y, f = span0 / Math.max(1e-6, span1);
  inner.scale.multiplyScalar(f);
  inner.position.multiplyScalar(f);
  if (sole0 < Infinity && sole1 < Infinity) inner.position.y += sole0 - sole1 * f;
  inner.updateMatrixWorld(true);
  const h = wpos(by.get('Hips')!);
  inner.position.x -= h.x; inner.position.z -= h.z;
  inner.updateMatrixWorld(true);
}

// ---------------------------------------------------------------------------------------------------------
// 2. Paint
// ---------------------------------------------------------------------------------------------------------
function hash(ix: number, iy: number, iz: number): number {
  let n = (Math.imul(ix, 374761393) + Math.imul(iy, 668265263) + Math.imul(iz, 1274126177)) | 0;
  n = Math.imul(n ^ (n >>> 13), 1274126177);
  return (n ^ (n >>> 16)) >>> 0;
}
/** Smooth 3D noise, 0..1 (in body space, so stains run straight across texture seams). */
function vnoise(x: number, y: number, z: number): number {
  const ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z);
  let fx = x - ix, fy = y - iy, fz = z - iz;
  fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
  const h = (a: number, b: number, c: number) => (hash(ix + a, iy + b, iz + c) & 0xffff) / 65535;
  const x00 = h(0, 0, 0) + (h(1, 0, 0) - h(0, 0, 0)) * fx, x10 = h(0, 1, 0) + (h(1, 1, 0) - h(0, 1, 0)) * fx;
  const x01 = h(0, 0, 1) + (h(1, 0, 1) - h(0, 0, 1)) * fx, x11 = h(0, 1, 1) + (h(1, 1, 1) - h(0, 1, 1)) * fx;
  const y0 = x00 + (x10 - x00) * fy, y1 = x01 + (x11 - x01) * fy;
  return y0 + (y1 - y0) * fz;
}

/** The mesh drawn into its own texture atlas: every texel learns where on the body it sits. */
interface Raster { src: Int32Array; head: Float32Array; pos: Float32Array }
function rasterise(mesh: THREE.SkinnedMesh, w: number, h: number, flipY: boolean): Raster | null {
  const geo = mesh.geometry, uv = geo.attributes.uv, si = geo.attributes.skinIndex, sw = geo.attributes.skinWeight, idx = geo.index;
  if (!uv || !si || !sw || !idx || !mesh.skeleton) return null;
  const n = uv.count;
  const headBone = mesh.skeleton.bones.map((b) => /^(head|head_end|headfront)$/i.test(b.name));
  const vh = new Float32Array(n), vp = new Float32Array(n * 3), px = new Float32Array(n), py = new Float32Array(n);
  const v = new THREE.Vector3();
  let y0 = Infinity, y1 = -Infinity;
  for (let i = 0; i < n; i++) {
    let hw = 0, tw = 0;
    for (let k = 0; k < 4; k++) { const wk = sw.getComponent(i, k); tw += wk; if (headBone[si.getComponent(i, k)]) hw += wk; }
    vh[i] = tw > 0 ? hw / tw : 0;
    mesh.getVertexPosition(i, v).applyMatrix4(mesh.matrixWorld);
    vp[i * 3] = v.x; vp[i * 3 + 1] = v.y; vp[i * 3 + 2] = v.z;
    if (v.y < y0) y0 = v.y; if (v.y > y1) y1 = v.y;
    px[i] = uv.getX(i) * w - 0.5;
    py[i] = (flipY ? 1 - uv.getY(i) : uv.getY(i)) * h - 0.5;
  }
  const sc = 1 / Math.max(1e-6, y1 - y0); // body space: feet 0, top of the hair 1
  for (let i = 0; i < n; i++) { vp[i * 3] *= sc; vp[i * 3 + 1] = (vp[i * 3 + 1] - y0) * sc; vp[i * 3 + 2] *= sc; }

  const N = w * h;
  const ins = new Float32Array(N).fill(-1e9), head = new Float32Array(N), pos = new Float32Array(N * 3);
  for (let t = 0; t < idx.count; t += 3) {
    const a = idx.getX(t), b = idx.getX(t + 1), c = idx.getX(t + 2);
    const ax = px[a], ay = py[a], bx = px[b], by = py[b], cx = px[c], cy = py[c];
    const area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
    if (Math.abs(area) < 1e-7) continue;
    const ha = Math.abs(area) / Math.hypot(cx - bx, cy - by), hb = Math.abs(area) / Math.hypot(ax - cx, ay - cy), hc = Math.abs(area) / Math.hypot(bx - ax, by - ay);
    const xa = Math.max(0, Math.floor(Math.min(ax, bx, cx) - 1)), xb = Math.min(w - 1, Math.ceil(Math.max(ax, bx, cx) + 1));
    const ya = Math.max(0, Math.floor(Math.min(ay, by, cy) - 1)), yb = Math.min(h - 1, Math.ceil(Math.max(ay, by, cy) + 1));
    for (let y = ya; y <= yb; y++) for (let x = xa; x <= xb; x++) {
      let wa = ((bx - x) * (cy - y) - (cx - x) * (by - y)) / area, wb = ((cx - x) * (ay - y) - (ax - x) * (cy - y)) / area, wc = 1 - wa - wb;
      const d = Math.min(wa * ha, wb * hb, wc * hc);
      const i = y * w + x;
      if (d < -0.75 || d <= ins[i]) continue; // the texel most deeply inside a triangle wins; a small rim outside counts too
      ins[i] = d;
      wa = Math.max(0, wa); wb = Math.max(0, wb); wc = Math.max(0, wc);
      const s = 1 / (wa + wb + wc);
      wa *= s; wb *= s; wc *= s;
      head[i] = vh[a] * wa + vh[b] * wb + vh[c] * wc;
      for (let k = 0; k < 3; k++) pos[i * 3 + k] = vp[a * 3 + k] * wa + vp[b * 3 + k] * wb + vp[c * 3 + k] * wc;
    }
  }
  // texels in the gutters between islands take after the nearest painted texel
  const src = new Int32Array(N).fill(-1), dist = new Uint16Array(N).fill(65535);
  for (let i = 0; i < N; i++) if (ins[i] > -1e8) { src[i] = i; dist[i] = 0; }
  const relax = (i: number, j: number, cost: number) => { const dj = dist[j] + cost; if (dj < dist[i]) { dist[i] = dj; src[i] = src[j]; } };
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const i = y * w + x;
    if (dist[i] === 0) continue;
    if (x > 0) relax(i, i - 1, 2);
    if (y > 0) { relax(i, i - w, 2); if (x > 0) relax(i, i - w - 1, 3); if (x < w - 1) relax(i, i - w + 1, 3); }
  }
  for (let y = h - 1; y >= 0; y--) for (let x = w - 1; x >= 0; x--) {
    const i = y * w + x;
    if (dist[i] === 0) continue;
    if (x < w - 1) relax(i, i + 1, 2);
    if (y < h - 1) { relax(i, i + w, 2); if (x < w - 1) relax(i, i + w + 1, 3); if (x > 0) relax(i, i + w - 1, 3); }
  }
  return { src, head, pos };
}

const toLin = (c: number) => (c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4));
const toSrgb = (o: number) => (o <= 0.0031308 ? o * 12.92 : 1.055 * Math.pow(o, 1 / 2.4) - 0.055);

/** Redraw the colour texture in the grim palette. Returns the self-light the material should use. */
function repaint(sm: THREE.SkinnedMesh, p: Paint, name: string): void {
  const mt = sm.material as THREE.MeshStandardMaterial, old = mt.map;
  const img = old?.image as (CanvasImageSource & { width: number; height: number }) | undefined;
  if (!old || !img || !img.width) return;
  const w = Math.min(1024, img.width), h = Math.min(1024, img.height);
  const cv = document.createElement('canvas');
  cv.width = w; cv.height = h;
  const ctx = cv.getContext('2d', { willReadFrequently: true });
  if (!ctx) return;
  ctx.drawImage(img, 0, 0, w, h);
  const id = ctx.getImageData(0, 0, w, h), px = id.data;
  const ra = rasterise(sm, w, h, old.flipY);
  const N = w * h;
  const rows = HUES.map((r, i) => p.hue?.[i] ?? r);
  const dark = p.dark ?? 1, satK = p.sat ?? 1, grime = p.grime ?? 0, rust = p.rust ?? 0, white = p.white ?? 0.8, skin = p.skin ?? [0.8, 0.92];
  const lift = p.lift ?? 0.4, glowK = p.glow ?? 0;
  const glow = glowK > 0 ? ctx.createImageData(w, h) : null;
  const seed = [...name].reduce((a, c) => a + c.charCodeAt(0), 0) * 0.37; // every character gets his own stains
  for (let i = 0; i < N; i++) {
    const o = i * 4, j = ra ? (ra.src[i] < 0 ? i : ra.src[i]) : i;
    const r = px[o] / 255, g = px[o + 1] / 255, b = px[o + 2] / 255;
    const mx = Math.max(r, g, b), mn = Math.min(r, g, b), d = mx - mn;
    let hue = 0;
    if (d > 1e-5) {
      if (mx === r) hue = ((g - b) / d + 6) % 6; else if (mx === g) hue = (b - r) / d + 2; else hue = (r - g) / d + 4;
      hue *= 60;
    }
    const s = mx > 1e-5 ? d / mx : 0, val = mx;
    const hd = ra ? ra.head[j] : 0, x = ra ? ra.pos[j * 3] : 0, y = ra ? ra.pos[j * 3 + 1] : 0.5, z = ra ? ra.pos[j * 3 + 2] : 0;

    // the hue table, blended between its rows
    const hf = hue / 30, i0 = Math.floor(hf) % 12, i1 = (i0 + 1) % 12, ft = hf - Math.floor(hf);
    const a0 = rows[i0], a1 = rows[i1];
    let h1 = a1[0]; if (h1 < a0[0]) h1 += 360;
    let nh = (a0[0] + (h1 - a0[0]) * ft) % 360, ns = s * (a0[1] + (a1[1] - a0[1]) * ft) * satK, nv = val * (a0[2] + (a1[2] - a0[2]) * ft);
    // colourless paint has no hue to go by: whites go to dirty bone, greys to cold iron
    const grey = 1 - sstep(0.1, 0.28, s);
    if (grey > 0) {
      const wv = val * (1 - (1 - white) * sstep(0.45, 0.8, val));
      nv += (wv - nv) * grey;
      const th = val > 0.5 ? 36 : 215, ts = val > 0.5 ? 0.2 : 0.16; // bone above, cold iron below
      nh = grey > 0.5 ? th : nh; ns += (ts - ns) * grey;
    }
    // skin keeps its warmth so faces stay readable
    const sk = sstep(4, 10, hue) * (1 - sstep(34, 44, hue)) * sstep(0.14, 0.24, s) * (1 - sstep(0.6, 0.75, s)) * sstep(0.5, 0.68, val);
    if (sk > 0) { nh += (hue - nh) * sk; ns += (s * skin[0] - ns) * sk; nv += (val * skin[1] - nv) * sk; }
    nv *= dark;

    // back to red, green, blue
    const c = nv * ns, hp = nh / 60, xx = c * (1 - Math.abs((hp % 2) - 1)), m = nv - c;
    let nr = m, ng = m, nb = m;
    if (hp < 1) { nr += c; ng += xx; } else if (hp < 2) { nr += xx; ng += c; } else if (hp < 3) { ng += c; nb += xx; } else if (hp < 4) { ng += xx; nb += c; } else if (hp < 5) { nr += xx; nb += c; } else { nr += c; nb += xx; }

    // rust blooms on grey metal, more of it low down; never on the face
    const prot = sstep(0.35, 0.65, hd);
    if (rust > 0 && ra) {
      const metal = grey * sstep(0.12, 0.3, val) * (1 - prot);
      const n1 = vnoise(x * 9 + seed, y * 9 + 3.1, z * 9 + 7.7) * 0.65 + vnoise(x * 26 + 1.7, y * 26 + seed, z * 26) * 0.35;
      const k = metal * rust * sstep(0.46, 0.7, n1 + 0.12 * (1 - sstep(0.1, 0.6, y)));
      const lum = 0.35 + nv * 0.9;
      nr += (0.5 * lum - nr) * k; ng += (0.25 * lum - ng) * k; nb += (0.13 * lum - nb) * k;
    }
    // dirt: mottled all over, thick towards the feet
    if (grime > 0 && ra) {
      const n2 = vnoise(x * 6 + 11.3, y * 6 + seed, z * 6 + 2.9) * 0.6 + vnoise(x * 19 + seed, y * 19 + 5.5, z * 19 + 8.1) * 0.4;
      const low = 1 - sstep(0.02, 0.5, y);
      const k = Math.min(1, grime * (low * (0.45 + 0.75 * n2) + sstep(0.5, 0.78, n2) * 0.35)) * (1 - prot);
      nr = nr * (1 - 0.5 * k) + 0.16 * k * 0.5; ng = ng * (1 - 0.5 * k) + 0.115 * k * 0.5; nb = nb * (1 - 0.5 * k) + 0.085 * k * 0.5;
    }
    px[o] = Math.round(255 * Math.min(1, Math.max(0, nr))); px[o + 1] = Math.round(255 * Math.min(1, Math.max(0, ng))); px[o + 2] = Math.round(255 * Math.min(1, Math.max(0, nb)));
    if (glow) {
      // hot orange paint (lava cracks, ember eyes) goes on glowing; the rest carries the usual gentle lift
      const hot = sstep(0.55, 0.85, val) * sstep(0.5, 0.75, s) * (1 - sstep(38, 55, hue)) * glowK;
      const gd = glow.data;
      for (let k = 0; k < 3; k++) {
        const base = toSrgb(toLin(px[o + k] / 255) * lift), fire = [1, 0.5, 0.12][k] * (0.5 + 0.5 * val);
        gd[o + k] = Math.round(255 * Math.max(base, fire * hot));
      }
      gd[o + 3] = 255;
      if (hot > 0) { px[o] += (255 - px[o]) * hot * 0.6; px[o + 1] += (120 - px[o + 1]) * hot * 0.6; px[o + 2] += (30 - px[o + 2]) * hot * 0.6; }
    }
  }
  ctx.putImageData(id, 0, 0);
  const like = (c: HTMLCanvasElement) => {
    const t = new THREE.CanvasTexture(c);
    t.flipY = old.flipY; t.colorSpace = old.colorSpace; t.wrapS = old.wrapS; t.wrapT = old.wrapT;
    t.minFilter = old.minFilter; t.anisotropy = old.anisotropy; t.generateMipmaps = old.generateMipmaps;
    t.magFilter = THREE.NearestFilter; // crunchy texels, like an old console
    t.channel = old.channel; t.name = `${name}-grim`;
    t.needsUpdate = true;
    return t;
  };
  const paint = like(cv);
  mt.map = paint;
  if (glow) {
    const gc = document.createElement('canvas');
    gc.width = w; gc.height = h;
    gc.getContext('2d')!.putImageData(glow, 0, 0);
    mt.emissiveMap = like(gc);
    mt.emissive.setScalar(1);
  } else {
    mt.emissiveMap = paint;
    mt.emissive.setScalar(lift);
  }
  old.dispose();
}

// ---------------------------------------------------------------------------------------------------------
/** Runs once on each freshly loaded villager or humanoid monster model (rest pose). `name` is the model file name, e.g. 'pip', 'orc'. */
export function grimCast(inner: THREE.Object3D, name: string): void {
  const look = LOOKS[name] ?? { paint: MONSTER };
  try {
    if (look.shape) reshape(inner, look.shape, HELD[name] ?? []);
  } catch (err) {
    console.warn('cast reshape failed', name, err); // the model keeps the proportions it was made with
  }
  inner.traverse((o) => {
    const sm = o as THREE.SkinnedMesh;
    if (!sm.isMesh) return;
    const mt = sm.material as THREE.MeshStandardMaterial;
    // no shine, no fine bumps: flat old-console paint
    mt.metalness = 0; mt.roughness = 0.92;
    mt.metalnessMap = null; mt.roughnessMap = null; mt.normalMap = null;
    try {
      if (sm.isSkinnedMesh && mt.map) repaint(sm, look.paint ?? MONSTER, name);
    } catch (err) {
      console.warn('cast repaint failed', name, err); // the model keeps the colours it was made with
    }
    mt.needsUpdate = true;
  });
}

// ---------------------------------------------------------------------------------------------------------
/**
 * The Stone Warden is still the old hand-built golem (stacked dodecahedra). It cannot be made good without a new model,
 * but it can stop being pale pink-grey on the new ground: soot-dark basalt with rust bleeding out of the cracks,
 * near-black moss, no shine, and its ember core left glowing. Pass the model `warden()` returns; returns it.
 */
export function grimWarden<M extends { mats: THREE.Material[] }>(m: M): M {
  for (const mat of m.mats) {
    const mt = mat as THREE.MeshStandardMaterial;
    if (!mt.isMeshStandardMaterial) continue;
    mt.metalness = 0; mt.roughness = 0.95;
    if (mt.emissiveIntensity > 0.5 && mt.emissive.r > 0.3) continue; // the ember core and eyes keep burning
    const c = mt.color, l = c.r * 0.3 + c.g * 0.59 + c.b * 0.11;
    if (c.g > c.r * 1.2) c.set('#1f2418'); // moss → near-black olive
    else c.setRGB(0.05 + l * 0.12, 0.042 + l * 0.09, 0.036 + l * 0.07); // stone → basalt, warm soot
    mt.emissive.copy(c).multiplyScalar(0.35); // a little self-light, like the rest of the cast
    mt.userData.baseEmissive = mt.emissive.clone();
    mt.userData.baseIntensity = mt.emissiveIntensity = 1;
    mt.flatShading = true;
    mt.needsUpdate = true;
  }
  return m;
}
