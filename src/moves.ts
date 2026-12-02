// Hand-authored combat and movement animation for the three hero classes (warrior, mage, reaper).
//
// The heroes share one 24-bone auto-rig but every model has its own rest pose and bone lengths, so nothing here
// stores bone rotations. A move is a short list of KEY POSES written in body terms:
//   - where the pelvis sits and how it leans, how far the spine bends and twists, where the head looks,
//   - which way each upper arm and forearm points and where the held weapon points (directions, not angles),
//   - where each foot stands on the ground (the legs are solved from the feet, so planted feet stay planted).
// heroMoves() measures the model it is given (rest pose), plays the key poses through that skeleton and bakes
// ordinary THREE.AnimationClips for it at load time.
//
// Body directions are written [out, up, fwd] for limbs ("out" = away from the body on that limb's own side) and
// [left, up, fwd] for the pelvis. Lengths are in hip heights (1 = the height of the hips above the ground).
// Lean triples are [forward, turn-left, tilt-left] in degrees.
//
// GRIP: a held weapon runs along the +Y axis of the hand's grip socket ('gripR' / 'gripL', made by herohands.ts;
// if a model has none, gripSocket() makes one with the same meaning). In the rest pose that axis is the
// character's forward (+Z) and the socket's +X (the cutting edge / scythe blade / shield bottom) points down.
import * as THREE from 'three';

export type HeroKind = 'warrior' | 'mage' | 'reaper';

/** Timing of one clip. `duration` and `hits` are in clip seconds; the clip is meant to be played at `speed` (real seconds = clip seconds / speed). */
export interface MoveTiming { duration: number; hits: number[]; loop: boolean; speed: number; note: string }

// ---------------------------------------------------------------------------------------------------------
// Pose language
// ---------------------------------------------------------------------------------------------------------
type V3 = [number, number, number];
type Ease = 'lin' | 'in' | 'out' | 'io' | 'in3' | 'out3' | 'in4' | 'out4' | 'back' | 'hold';
/** One arm. u/f: where the upper arm and forearm point. w: where the weapon (grip +Y) points; e: where its edge (grip +X) leans. Without w the wrist stays neutral. */
interface Arm {
  u: V3; f: V3; w?: V3; e?: V3;
  /** instead of u/f: where the hand is, measured from its own shoulder in arm lengths [out, up, fwd] (the elbow hangs down and back) */
  h?: V3;
  /** 1 = the directions are given relative to the chest (for tumbling bodies); otherwise relative to where the character faces */
  c?: number;
  /** two-handed: slide this hand onto the other hand's shaft, this far along it (hip heights, negative = toward the butt) */
  on?: number;
  /** 0..1 how firmly `on` holds */
  grab?: number;
}
/** One foot. p: offset from the rest footprint; yaw: toes out; pitch: heel up; ko: knee out; rel: 0 = on the ground (world), 1 = carried by the pelvis (jumps, rolls). */
interface Foot { p?: V3; yaw?: number; pitch?: number; ko?: number; rel?: number }
interface Key {
  t: number;
  /** how the body eases INTO this key from the one before */
  ease?: Ease;
  /** whole-body turn about the vertical (degrees, left is positive); may pass 360 */
  root?: number;
  /** pelvis offset [left, up, fwd] */
  hip?: V3;
  /** pelvis lean [fwd, turnL, tiltL] */
  pelvis?: V3;
  /** spine bend from pelvis to chest [fwd, turnL, tiltL] */
  spine?: V3;
  /** head, measured from straight ahead (not from the chest) [down, turnL, tiltL] */
  head?: V3;
  aR?: Arm; aL?: Arm; fR?: Foot; fL?: Foot;
  /** re-key these channels at their previous value (a hold) */
  hold?: Chan[];
}
type Chan = 'root' | 'hip' | 'pelvis' | 'spine' | 'head' | 'aR' | 'aL' | 'fR' | 'fL';
const CHANS: Chan[] = ['root', 'hip', 'pelvis', 'spine', 'head', 'aR', 'aL', 'fR', 'fL'];
/** A full pose: every channel present. */
type Pose = Required<Pick<Key, 'root' | 'hip' | 'pelvis' | 'spine' | 'head' | 'aR' | 'aL' | 'fR' | 'fL'>>;

interface Move {
  /** seconds, at real speed */
  dur: number;
  /** real seconds at which damage lands */
  hits?: number[];
  loop?: boolean;
  note: string;
  /** the pose the move starts from (and, with `back`, returns to) */
  from: Pose;
  /** return to this pose instead of `from` */
  to?: Pose;
  /** end by holding every channel until back[0], then easing it back to `from` by back[1] (seconds). Without it the last keys are held. */
  back?: [number, number];
  keys: Key[];
  /** also publish under these names, stretched for the speed the game plays them at: [name, speed, clip seconds] */
  as?: [string, number, number?][];
}

const EASE: Record<Ease, (k: number) => number> = {
  lin: (k) => k,
  in: (k) => k * k,
  out: (k) => 1 - (1 - k) * (1 - k),
  io: (k) => k * k * (3 - 2 * k),
  in3: (k) => k * k * k,
  out3: (k) => 1 - (1 - k) ** 3,
  in4: (k) => k ** 4,
  out4: (k) => 1 - (1 - k) ** 4,
  back: (k) => 1 + 2.2 * (k - 1) ** 3 + 1.2 * (k - 1) ** 2, // overshoots a little, then settles
  hold: (k) => (k < 1 ? 0 : 1),
};

// ---------------------------------------------------------------------------------------------------------
// Channels: every part of the pose is a flat list of numbers with its own key times, so parts can lead or trail.
// ---------------------------------------------------------------------------------------------------------
const DEG = Math.PI / 180;
const _a = new THREE.Vector3(), _b = new THREE.Vector3(), _c = new THREE.Vector3(), _m = new THREE.Matrix4();
const X = new THREE.Vector3(1, 0, 0), Y = new THREE.Vector3(0, 1, 0), Z = new THREE.Vector3(0, 0, 1), DOWN = new THREE.Vector3(0, -1, 0);

/** Rotation that takes "down" to `dir` and "forward" as near to `fwd` as it can. */
function frame(dir: THREE.Vector3, fwd: THREE.Vector3, out = new THREE.Quaternion()) {
  const y = _a.copy(dir).normalize().negate();
  const z = _b.copy(fwd).addScaledVector(y, -fwd.dot(y));
  if (z.lengthSq() < 1e-8) z.set(Math.abs(y.x) < 0.9 ? 1 : 0, 0, Math.abs(y.x) < 0.9 ? 0 : 1).addScaledVector(y, -(Math.abs(y.x) < 0.9 ? y.x : y.z));
  z.normalize();
  const x = _c.crossVectors(y, z);
  return out.setFromRotationMatrix(_m.makeBasis(x, y, z));
}
/** Lean triple [fwd, turnL, tiltL] in degrees → rotation (turn, then lean, then tilt). */
function lean(v: ArrayLike<number>, o = 0, out = new THREE.Quaternion(), k = 1) {
  return out.setFromEuler(new THREE.Euler(v[o] * DEG * k, v[o + 1] * DEG * k, -v[o + 2] * DEG * k, 'YXZ'));
}
const ELBOW_SOFT = 0.12;
const SPINE_SHARE = [0.25, 0.35, 0.4];
/** Upper arm and forearm rotations (from "hanging straight down, elbow folding forward") for the given directions. */
function armFrames(u: THREE.Vector3, f: THREE.Vector3, qu: THREE.Quaternion, qf: THREE.Quaternion) {
  // a straight arm has no bend plane: fall back on the roll the shortest swing from hanging would give
  const fb = new THREE.Vector3(0, 0, 1).applyQuaternion(new THREE.Quaternion().setFromUnitVectors(DOWN, u));
  const d = u.dot(f);
  const fu = new THREE.Vector3().copy(f).addScaledVector(u, -d).addScaledVector(fb, ELBOW_SOFT);
  const ff = new THREE.Vector3().copy(f).multiplyScalar(d).sub(u).addScaledVector(fb, ELBOW_SOFT);
  frame(u, fu, qu);
  frame(f, ff, qf);
}
/** Hand rotation that points the grip's +Y along w and its edge toward e. */
function handFrame(w: THREE.Vector3, e: THREE.Vector3, out = new THREE.Quaternion()) {
  const z = new THREE.Vector3().copy(w).normalize();
  const y = new THREE.Vector3().copy(e).addScaledVector(z, -e.dot(z));
  if (y.lengthSq() < 1e-8) y.set(0, -1, 0).addScaledVector(z, z.y);
  y.normalize().negate();
  return out.setFromRotationMatrix(_m.makeBasis(new THREE.Vector3().crossVectors(y, z), y, z));
}

// arm channel layout: u(3) f(3) wrist quaternion(4) on(1) grab(1)
function armValues(a: Arm, side: number, toChest: THREE.Quaternion | null): number[] {
  const v = (p: V3) => { const d = new THREE.Vector3(p[0] * side, p[1], p[2]).normalize(); return toChest && !a.c ? d.applyQuaternion(toChest) : d; };
  let u = v(a.u), f = v(a.f);
  if (a.h) {
    // place the hand: a two-bone reach with the elbow hanging down, out and back
    const d = Math.min(0.995, Math.max(0.15, Math.hypot(...a.h))), dir = v(a.h);
    const pole = v([0.5, -0.7, -0.5]);
    pole.addScaledVector(dir, -pole.dot(dir)).normalize();
    const l1 = 0.48, l2 = 0.52, x = (l1 * l1 - l2 * l2 + d * d) / (2 * d), up = Math.sqrt(Math.max(0, l1 * l1 - x * x));
    const elbow = dir.clone().multiplyScalar(x).addScaledVector(pole, up);
    u = elbow.clone().normalize();
    f = dir.multiplyScalar(d).sub(elbow).normalize();
  }
  const q = new THREE.Quaternion();
  if (a.w) {
    const qu = new THREE.Quaternion(), qf = new THREE.Quaternion();
    armFrames(u, f, qu, qf);
    const w = v(a.w);
    // edge: given, or carried on along the forearm (a hammer grip)
    const e = a.e ? v(a.e) : f.clone().addScaledVector(new THREE.Vector3(0, 0, 1).applyQuaternion(qf), -w.dot(f) * 0.6);
    q.copy(qf).invert().multiply(handFrame(w, e));
  }
  return [u.x, u.y, u.z, f.x, f.y, f.z, q.x, q.y, q.z, q.w, a.on ?? 0, a.grab ?? (a.on !== undefined ? 1 : 0)];
}
function footValues(f: Foot, prev?: number[]): number[] {
  const p = f.p ?? (prev ? [prev[0], prev[1], prev[2]] : [0, 0, 0]);
  return [p[0], p[1], p[2], f.yaw ?? prev?.[3] ?? 0, f.pitch ?? prev?.[4] ?? 0, f.ko ?? prev?.[5] ?? 0, f.rel ?? prev?.[6] ?? 0];
}
interface CKey { t: number; v: number[]; ease: Ease }
type Tracks = Record<Chan, CKey[]>;

function chanValues(c: Chan, k: Key, prev: number[] | undefined, toChest: () => THREE.Quaternion): number[] | null {
  switch (c) {
    case 'root': return k.root === undefined ? null : [k.root];
    case 'hip': case 'pelvis': case 'spine': case 'head': return k[c] ? [...k[c]!] : null;
    case 'aR': return k.aR ? armValues(k.aR, -1, k.aR.c ? null : toChest()) : null;
    case 'aL': return k.aL ? armValues(k.aL, 1, k.aL.c ? null : toChest()) : null;
    case 'fR': case 'fL': return k[c] ? footValues(k[c]!, prev) : null;
  }
}
/** The chest's lean (without the whole-body turn) for the given pelvis and spine values. */
function chestLean(pelvis: number[], spine: number[], out = new THREE.Quaternion()) {
  lean(pelvis, 0, out);
  for (const k of SPINE_SHARE) out.multiply(lean(spine, 0, _q1, k));
  return out;
}
function buildTracks(m: Move, scale: number, total: number): Tracks {
  const tr = {} as Tracks;
  const base: Key = { t: 0, ...m.from };
  const end: Key = { t: 0, ...(m.to ?? m.from) };
  const keys = [...m.keys].sort((a, b) => a.t - b.t);
  for (const c of CHANS) {
    // arms are written relative to where the character faces, but stored relative to the chest so they ride its twist between keys
    const toChest = (t: number) => () => chestLean(sample(tr.pelvis, t, false), sample(tr.spine, t, false)).invert();
    const list: CKey[] = [{ t: 0, v: chanValues(c, base, undefined, toChest(0))!, ease: 'lin' }];
    for (const k of keys) {
      const prev = list[list.length - 1];
      const t = k.t * scale;
      const v = k.hold?.includes(c) ? [...prev.v] : chanValues(c, k, prev.v, toChest(t));
      if (!v) continue;
      if (t <= prev.t + 1e-6) { prev.v = v; continue; }
      list.push({ t, v, ease: k.ease ?? 'io' });
    }
    const last = list[list.length - 1];
    if (m.loop) { if (last.t < total - 1e-6) list.push({ t: total, v: [...list[0].v], ease: 'io' }); else last.v = [...list[0].v]; }
    else if (m.back && (c === 'fR' || c === 'fL')) { /* the feet step home: see below */ }
    else if (m.back) {
      const th = m.back[0] * scale, tb = m.back[1] * scale;
      if (last.t < th - 1e-6) list.push({ t: th, v: [...last.v], ease: 'lin' });
      if (list[list.length - 1].t < tb - 1e-6) {
        const goal = m.to ? chanValues(c, end, undefined, toChest(tb))! : [...list[0].v];
        // turns come home the short way: a move that spun 720 degrees ends at 720, not unwinding back to 0
        if (c === 'root' || c === 'pelvis' || c === 'spine' || c === 'head') { const at = list[list.length - 1].v; for (let j = 0; j < goal.length; j++) goal[j] += 360 * Math.round((at[j] - goal[j]) / 360); }
        list.push({ t: tb, v: goal, ease: 'io' });
      }
    }
    tr[c] = list;
  }
  if (m.back && !m.loop) {
    // Feet do not slide home after a strike: the one that strayed furthest lifts and steps back first, the other follows.
    const th = m.back[0] * scale, tb = m.back[1] * scale;
    const goalOf = (c: Chan) => (m.to ? chanValues(c, end, undefined, () => new THREE.Quaternion())! : [...tr[c][0].v]);
    const away = (c: Chan) => { const a = tr[c][tr[c].length - 1].v, b = goalOf(c); return Math.hypot(a[0] - b[0], a[2] - b[2]); };
    const order: Chan[] = away('fR') >= away('fL') ? ['fR', 'fL'] : ['fL', 'fR'];
    order.forEach((c, i) => {
      const list = tr[c], last = list[list.length - 1], goal = goalOf(c), from = last.v;
      const t0 = Math.max(th, last.t), span = tb - t0;
      if (last.t < t0 - 1e-6) list.push({ t: t0, v: [...from], ease: 'lin' });
      if (span < 1e-3) return;
      const dist = Math.hypot(from[0] - goal[0], from[2] - goal[2]) + Math.abs(from[1] - goal[1]);
      if (dist < 0.05 || from[6] > 0.5) { list.push({ t: tb, v: goal, ease: 'io' }); return; }
      const s0 = t0 + span * (i === 0 ? 0 : 0.35), s1 = t0 + span * (i === 0 ? 0.65 : 1);
      if (s0 > t0 + 1e-6) list.push({ t: s0, v: [...from], ease: 'lin' });
      const mid = from.map((x, j) => (x + goal[j]) / 2);
      mid[1] = Math.max(from[1], goal[1]) + 0.03 + 0.18 * Math.min(0.5, dist);
      mid[4] = 12;
      list.push({ t: (s0 + s1) / 2, v: mid, ease: 'out' });
      list.push({ t: s1, v: goal, ease: 'in' });
      if (s1 < tb - 1e-6) list.push({ t: tb, v: [...goal], ease: 'lin' });
    });
  }
  return tr;
}
function slerpDir(out: number[], o: number, a: number[], b: number[], k: number) {
  _a.set(a[o], a[o + 1], a[o + 2]); _b.set(b[o], b[o + 1], b[o + 2]);
  const d = Math.min(1, Math.max(-1, _a.dot(_b))), th = Math.acos(d);
  if (th < 1e-4) { _a.lerp(_b, k); } else if (th > Math.PI - 1e-3) { _a.lerp(_b, k).add(_c.set(0, 0, 1e-3)); } else {
    const s = Math.sin(th);
    _a.multiplyScalar(Math.sin((1 - k) * th) / s).addScaledVector(_b, Math.sin(k * th) / s);
  }
  _a.normalize();
  out[o] = _a.x; out[o + 1] = _a.y; out[o + 2] = _a.z;
}
const _q1 = new THREE.Quaternion(), _q2 = new THREE.Quaternion();
function sample(list: CKey[], t: number, arm: boolean): number[] {
  if (t <= list[0].t) return list[0].v;
  const last = list[list.length - 1];
  if (t >= last.t) return last.v;
  let i = 1;
  while (list[i].t < t) i++;
  const a = list[i - 1], b = list[i];
  const k = EASE[b.ease]((t - a.t) / (b.t - a.t));
  const out = new Array<number>(a.v.length);
  if (!arm) { for (let j = 0; j < out.length; j++) out[j] = a.v[j] + (b.v[j] - a.v[j]) * k; return out; }
  slerpDir(out, 0, a.v, b.v, k);
  slerpDir(out, 3, a.v, b.v, k);
  _q1.fromArray(a.v, 6).slerp(_q2.fromArray(b.v, 6), k).toArray(out, 6);
  out[10] = a.v[10] + (b.v[10] - a.v[10]) * k;
  out[11] = a.v[11] + (b.v[11] - a.v[11]) * k;
  return out;
}

// ---------------------------------------------------------------------------------------------------------
// The skeleton, measured once per model in its rest pose
// ---------------------------------------------------------------------------------------------------------
interface BoneInfo { bone: THREE.Bone; parent: number; restQ: THREE.Quaternion; restPos: THREE.Vector3; canon: THREE.Quaternion; off: THREE.Vector3 }
interface Rig {
  bones: BoneInfo[]; idx: Record<string, number>;
  hipH: number; rootParentQ: THREE.Quaternion; toHipParent: THREE.Matrix3; hipLocal: THREE.Vector3;
  gripOff: [THREE.Vector3, THREE.Vector3]; // grip centre from the hand bone, in the canonical hand's frame (right, left)
  foot: [number, number]; // foot length (ankle to toe) per side
}
const NAMES = ['Hips', 'Spine02', 'Spine01', 'Spine', 'neck', 'Head', 'LeftShoulder', 'LeftArm', 'LeftForeArm', 'LeftHand', 'RightShoulder', 'RightArm', 'RightForeArm', 'RightHand',
  'LeftUpLeg', 'LeftLeg', 'LeftFoot', 'RightUpLeg', 'RightLeg', 'RightFoot'];

function measure(inner: THREE.Object3D): Rig | null {
  const top = inner.parent ?? inner;
  top.updateMatrixWorld(true);
  const toChar = inner.parent ? new THREE.Matrix4().copy(inner.parent.matrixWorld).invert() : new THREE.Matrix4();
  const find = (n: string) => { let f: THREE.Bone | null = null; inner.traverse((o) => { if (!f && o.name === n && (o as THREE.Bone).isBone) f = o as THREE.Bone; }); return f as THREE.Bone | null; };
  const charM = (o: THREE.Object3D) => new THREE.Matrix4().multiplyMatrices(toChar, o.matrixWorld);
  const quatOf = (m: THREE.Matrix4) => { const p = new THREE.Vector3(), q = new THREE.Quaternion(), s = new THREE.Vector3(); m.decompose(p, q, s); return { p, q }; };
  const idx: Record<string, number> = {};
  const bones: BoneInfo[] = [];
  for (const n of NAMES) {
    const bone = find(n);
    if (!bone) return null;
    const { p, q } = quatOf(charM(bone));
    idx[n] = bones.length;
    bones.push({ bone, parent: -1, restQ: q, restPos: p, canon: q.clone(), off: new THREE.Vector3() });
  }
  for (const b of bones) {
    const pn = b.bone.parent?.name;
    b.parent = pn !== undefined && idx[pn] !== undefined && bones[idx[pn]].bone === b.bone.parent ? idx[pn] : -1;
    if (b.parent >= 0) { const P = bones[b.parent]; b.off.copy(b.restPos).sub(P.restPos).applyQuaternion(P.restQ.clone().invert()); }
  }
  const B = (n: string) => bones[idx[n]];
  // limbs: the canonical pose has them hanging straight down
  const limb = (a: string, b: string) => {
    const dir = B(b).restPos.clone().sub(B(a).restPos).normalize();
    B(a).canon.copy(new THREE.Quaternion().setFromUnitVectors(dir, DOWN)).multiply(B(a).restQ);
    return dir;
  };
  const gripOff: [THREE.Vector3, THREE.Vector3] = [new THREE.Vector3(), new THREE.Vector3()];
  for (const [si, S] of (['Right', 'Left'] as const).entries()) {
    limb(`${S}Arm`, `${S}ForeArm`);
    const fdir = limb(`${S}ForeArm`, `${S}Hand`);
    limb(`${S}UpLeg`, `${S}Leg`);
    limb(`${S}Leg`, `${S}Foot`);
    // the hand: canonical = knuckles down, weapon forward
    const hand = B(`${S}Hand`);
    const sock = hand.bone.getObjectByName(S === 'Right' ? 'gripR' : 'gripL');
    let F = fdir.clone(), W = new THREE.Vector3(0, 0, 1), gp = hand.restPos.clone().addScaledVector(fdir, hand.restPos.distanceTo(B(`${S}ForeArm`).restPos) * 0.3);
    if (sock) {
      const { p, q } = quatOf(charM(sock));
      W = new THREE.Vector3(0, 1, 0).applyQuaternion(q);
      F = new THREE.Vector3(S === 'Right' ? 1 : -1, 0, 0).applyQuaternion(q);
      gp = p;
    }
    F.addScaledVector(W, -F.dot(W)).normalize();
    const from = new THREE.Matrix4().makeBasis(F, W, new THREE.Vector3().crossVectors(F, W));
    const to = new THREE.Matrix4().makeBasis(DOWN, Z, new THREE.Vector3().crossVectors(DOWN, Z));
    const G = new THREE.Quaternion().setFromRotationMatrix(to.multiply(from.transpose()));
    hand.canon.copy(G).multiply(hand.restQ);
    gripOff[si].copy(gp).sub(hand.restPos).applyQuaternion(G);
  }
  const hips = B('Hips');
  const par = hips.bone.parent!;
  const pm = charM(par);
  const toe = (S: string) => find(`${S}ToeBase`);
  const footLen = (S: string) => { const t = toe(S); return t ? quatOf(charM(t)).p.sub(B(`${S}Foot`).restPos).setY(0).length() : hips.restPos.y * 0.12; };
  return {
    bones, idx, hipH: hips.restPos.y, rootParentQ: quatOf(pm).q, toHipParent: new THREE.Matrix3().setFromMatrix4(pm.clone().invert()), hipLocal: hips.bone.position.clone(),
    gripOff, foot: [footLen('Right'), footLen('Left')],
  };
}

/**
 * The grip socket of a hand ('Right' holds the weapon). Returns the one herohands.ts made, or adds one with the same meaning:
 * +Y is the way a held weapon points (the character's forward in the rest pose), +X the way its edge points (down in the rest pose).
 */
export function gripSocket(inner: THREE.Object3D, side: 'Right' | 'Left' = 'Right'): THREE.Object3D | null {
  const name = side === 'Right' ? 'gripR' : 'gripL';
  const had = inner.getObjectByName(name);
  if (had) return had;
  const hand = inner.getObjectByName(`${side}Hand`), fore = inner.getObjectByName(`${side}ForeArm`);
  if (!hand || !fore) return null;
  (inner.parent ?? inner).updateMatrixWorld(true);
  const h = hand.getWorldPosition(new THREE.Vector3()), e = fore.getWorldPosition(new THREE.Vector3());
  const up = inner.parent ? new THREE.Vector3(0, 1, 0).transformDirection(inner.parent.matrixWorld) : new THREE.Vector3(0, 1, 0);
  const fw = inner.parent ? new THREE.Vector3(0, 0, 1).transformDirection(inner.parent.matrixWorld) : new THREE.Vector3(0, 0, 1);
  const s = side === 'Right' ? 1 : -1;
  const xa = up.clone().multiplyScalar(-s), ya = fw, za = new THREE.Vector3().crossVectors(xa, ya);
  const world = new THREE.Matrix4().makeBasis(xa, ya, za).setPosition(h.clone().addScaledVector(h.clone().sub(e), 0.3));
  const sock = new THREE.Object3D();
  sock.name = name;
  const sc = new THREE.Vector3();
  new THREE.Matrix4().copy(hand.matrixWorld).invert().multiply(world).decompose(sock.position, sock.quaternion, sc);
  hand.add(sock);
  sock.updateMatrixWorld(true);
  return sock;
}

// ---------------------------------------------------------------------------------------------------------
// Posing: channel values → a rotation for every bone
// ---------------------------------------------------------------------------------------------------------
const HEAD_MAX = 70 * DEG;
/** Out-of-reach notes for the test page (set globalThis.__MOVES_DEBUG = [] to collect them). */
const note = (s: string) => { const d = (globalThis as { __MOVES_DEBUG?: string[] }).__MOVES_DEBUG; if (d && d.length < 400) d.push(s); };

class Poser {
  world: THREE.Quaternion[]; pos: THREE.Vector3[];
  private rig: Rig;
  label = '';
  constructor(rig: Rig) {
    this.rig = rig;
    this.world = rig.bones.map(() => new THREE.Quaternion());
    this.pos = rig.bones.map(() => new THREE.Vector3());
  }
  /** Set bone `n`'s world rotation to delta × its canonical rotation and place it from its parent. */
  private put(n: string, delta: THREE.Quaternion) {
    const r = this.rig, i = r.idx[n], b = r.bones[i];
    this.world[i].copy(delta).multiply(b.canon);
    this.place(i);
  }
  private place(i: number) {
    const b = this.rig.bones[i];
    if (b.parent < 0) return;
    this.pos[i].copy(b.off).applyQuaternion(this.world[b.parent]).add(this.pos[b.parent]);
  }
  pose(v: Record<Chan, number[]>) {
    const r = this.rig, H = r.hipH, I = r.idx;
    const qRoot = new THREE.Quaternion().setFromAxisAngle(Y, v.root[0] * DEG);
    // pelvis
    const aHips = qRoot.clone().multiply(lean(v.pelvis));
    const hb = r.bones[I.Hips];
    this.pos[I.Hips].set(hb.restPos.x + v.hip[0] * H, hb.restPos.y + v.hip[1] * H, hb.restPos.z + v.hip[2] * H).applyQuaternion(qRoot);
    this.world[I.Hips].copy(aHips).multiply(hb.canon);
    // spine
    const a = aHips.clone();
    ['Spine02', 'Spine01', 'Spine'].forEach((n, k) => { a.multiply(lean(v.spine, 0, _q1, SPINE_SHARE[k])); this.put(n, a); });
    const aChest = a.clone();
    // head: aims at its own target, as far as the neck allows
    const rel = aChest.clone().invert().multiply(qRoot.clone().multiply(lean(v.head)));
    if (rel.w < 0) rel.set(-rel.x, -rel.y, -rel.z, -rel.w);
    const ang = 2 * Math.acos(Math.min(1, rel.w));
    if (ang > HEAD_MAX) rel.slerp(_q1.identity(), 1 - HEAD_MAX / ang);
    this.put('neck', aChest.clone().multiply(_q1.identity().slerp(rel, 0.45)));
    this.put('Head', aChest.clone().multiply(rel));
    // arms (right first: a two-handed grip hangs the left hand on the right hand's shaft)
    const shaft = { p: new THREE.Vector3(), d: new THREE.Vector3() };
    for (const [si, S] of (['Right', 'Left'] as const).entries()) {
      const s = si === 0 ? -1 : 1, av = si === 0 ? v.aR : v.aL;
      const u = new THREE.Vector3(av[0], av[1], av[2]), f = new THREE.Vector3(av[3], av[4], av[5]);
      const qw = new THREE.Quaternion(av[6], av[7], av[8], av[9]).normalize();
      // the collar rides up with a raised arm and forward with a reaching one
      const up = Math.min(1, Math.max(0, (u.y + 0.15) / 1.0)), fw = Math.max(-0.6, Math.min(1, u.z));
      const clav = new THREE.Quaternion().setFromEuler(new THREE.Euler(0, -s * fw * 12 * DEG, s * up * up * 24 * DEG));
      this.put(`${S}Shoulder`, aChest.clone().multiply(clav));
      const qu = new THREE.Quaternion(), qf = new THREE.Quaternion();
      const solve = () => {
        armFrames(u, f, qu, qf);
        this.put(`${S}Arm`, aChest.clone().multiply(qu));
        this.put(`${S}ForeArm`, aChest.clone().multiply(qf));
      };
      solve();
      let qh = qf.clone().multiply(qw);
      const grab = av[11];
      if (si === 1 && grab > 0.001) {
        // two-handed: reach for the point on the shaft, then blend toward it
        const toChest = aChest.clone().invert();
        const sh = this.pos[I[`${S}Arm`]];
        const l1 = r.bones[I[`${S}ForeArm`]].off.length(), l2 = r.bones[I[`${S}Hand`]].off.length();
        const dCh = shaft.d.clone().applyQuaternion(toChest);
        let qg = handFrame(dCh, f);
        const uk = u.clone(), fk = f.clone();
        for (let it = 0; it < 3; it++) {
          const tgt = shaft.p.clone().addScaledVector(shaft.d, av[10] * H).sub(r.gripOff[1].clone().applyQuaternion(aChest.clone().multiply(qg)));
          const to = tgt.sub(sh);
          let d = to.length();
          const max = (l1 + l2) * 0.995, min = Math.abs(l1 - l2) + 0.01;
          if (d > max) { if (it === 2 && grab > 0.95 && d > max * 1.12) note(`${this.label}: left hand ${(d / max).toFixed(2)}x out of reach of the shaft`); d = max; }
          d = Math.max(min, d);
          const dir = to.normalize().applyQuaternion(toChest);
          // elbow hangs down and out
          const pole = new THREE.Vector3(0.55, -0.75, -0.35);
          pole.addScaledVector(dir, -pole.dot(dir)).normalize();
          const x = (l1 * l1 - l2 * l2 + d * d) / (2 * d), h = Math.sqrt(Math.max(0, l1 * l1 - x * x));
          const elbow = dir.clone().multiplyScalar(x).addScaledVector(pole, h);
          uk.copy(elbow).normalize();
          fk.copy(dir).multiplyScalar(d).sub(elbow).normalize();
          qg = handFrame(dCh, fk);
        }
        slerpV(u, uk, grab); slerpV(f, fk, grab);
        solve();
        qh = qh.slerp(qg, grab);
      }
      this.put(`${S}Hand`, aChest.clone().multiply(qh));
      if (si === 0) {
        const hw = aChest.clone().multiply(qh);
        shaft.p.copy(r.gripOff[0]).applyQuaternion(hw).add(this.pos[I.RightHand]);
        shaft.d.set(0, 0, 1).applyQuaternion(hw);
      }
    }
    // legs: solved from the footprints
    for (const [si, S] of (['Right', 'Left'] as const).entries()) {
      const s = si === 0 ? -1 : 1, fv = si === 0 ? v.fR : v.fL;
      const fb = r.bones[I[`${S}Foot`]];
      const yaw = _q1.setFromAxisAngle(Y, s * fv[3] * DEG).clone(), pitch = new THREE.Quaternion().setFromAxisAngle(X, fv[4] * DEG);
      const offs = new THREE.Vector3(s * fv[0] * H, fv[1] * H, fv[2] * H);
      // heel up: the ankle rises over the ball of the foot
      const fl = r.foot[si] * 0.8, sp = Math.sin(Math.max(0, fv[4]) * DEG), cp = Math.cos(fv[4] * DEG);
      const lift = new THREE.Vector3(0, fl * sp, fl * (1 - cp)).applyQuaternion(yaw);
      const ground = fb.restPos.clone().add(offs).add(lift).applyQuaternion(qRoot);
      const gq = qRoot.clone().multiply(yaw).multiply(pitch);
      const rel = fv[6];
      let tgt = ground, fq = gq;
      if (rel > 0.001) {
        const carried = fb.restPos.clone().sub(hb.restPos).add(offs).applyQuaternion(aHips).add(this.pos[I.Hips]);
        tgt = ground.lerp(carried, rel);
        fq = gq.slerp(aHips.clone().multiply(yaw).multiply(pitch), rel);
      }
      const hi = I[`${S}UpLeg`], ki = I[`${S}Leg`], fi = I[`${S}Foot`];
      this.place(hi);
      const l1 = r.bones[ki].off.length(), l2 = r.bones[fi].off.length();
      const to = tgt.clone().sub(this.pos[hi]);
      let d = to.length();
      const max = (l1 + l2) * 0.998;
      if (d > max) { if (d > max * 1.06) note(`${this.label}: ${S} foot ${(d / max).toFixed(2)}x out of reach`); d = max; }
      d = Math.max(Math.abs(l1 - l2) + 0.01, d);
      const dir = to.normalize();
      // the knee points where the toes point (a little outward), carried round with the pelvis
      const pole = new THREE.Vector3(s * (0.12 + fv[5]), 0.1, 1).normalize().applyQuaternion(fq.clone().slerp(aHips, 0.35));
      pole.addScaledVector(dir, -pole.dot(dir));
      if (pole.lengthSq() < 1e-6) pole.set(0, 0, 1).applyQuaternion(aHips);
      pole.normalize();
      const x = (l1 * l1 - l2 * l2 + d * d) / (2 * d), h = Math.sqrt(Math.max(0, l1 * l1 - x * x));
      const knee = dir.clone().multiplyScalar(x).addScaledVector(pole, h);
      const shin = dir.clone().multiplyScalar(d).sub(knee);
      this.world[hi].copy(frame(knee, pole, _q2)).multiply(r.bones[hi].canon);
      this.place(ki);
      this.world[ki].copy(frame(shin, pole, _q2)).multiply(r.bones[ki].canon);
      this.place(fi);
      this.world[fi].copy(fq).multiply(fb.canon);
    }
  }
}
function slerpV(a: THREE.Vector3, b: THREE.Vector3, k: number) {
  const th = Math.acos(Math.min(1, Math.max(-1, a.dot(b))));
  if (th < 1e-4 || k <= 0) return a;
  if (k >= 1) return a.copy(b);
  const s = Math.sin(th);
  return a.multiplyScalar(Math.sin((1 - k) * th) / s).addScaledVector(b, Math.sin(k * th) / s).normalize();
}

const FPS = 60;
function bake(rig: Rig, name: string, m: Move, scale: number, total: number): THREE.AnimationClip {
  const tr = buildTracks(m, scale, total);
  const n = Math.max(2, Math.round(total * FPS / Math.max(1, scale * 0.5)) + 1);
  const times = new Float32Array(n);
  const rot = rig.bones.map(() => new Float32Array(n * 4));
  const hp = new Float32Array(n * 3);
  const poser = new Poser(rig);
  const last = rig.bones.map(() => new THREE.Quaternion());
  const local = new THREE.Quaternion(), pinv = new THREE.Quaternion(), d = new THREE.Vector3();
  const hips = rig.bones[rig.idx.Hips];
  for (let f = 0; f < n; f++) {
    const t = (f / (n - 1)) * total;
    times[f] = t;
    poser.label = `${name}@${(t / scale).toFixed(2)}`;
    const v = {} as Record<Chan, number[]>;
    for (const c of CHANS) v[c] = sample(tr[c], t, c === 'aR' || c === 'aL');
    poser.pose(v);
    rig.bones.forEach((b, i) => {
      pinv.copy(b.parent < 0 ? rig.rootParentQ : poser.world[b.parent]).invert();
      local.copy(pinv).multiply(poser.world[i]);
      if (f > 0 && local.dot(last[i]) < 0) local.set(-local.x, -local.y, -local.z, -local.w);
      last[i].copy(local);
      local.toArray(rot[i], f * 4);
    });
    d.copy(poser.pos[rig.idx.Hips]).sub(hips.restPos).applyMatrix3(rig.toHipParent).add(rig.hipLocal).toArray(hp, f * 3);
  }
  const tracks: THREE.KeyframeTrack[] = rig.bones.map((b, i) => new THREE.QuaternionKeyframeTrack(`${b.bone.name}.quaternion`, times, rot[i]));
  tracks.push(new THREE.VectorKeyframeTrack('Hips.position', times, hp));
  return new THREE.AnimationClip(name, total, tracks);
}

// ---------------------------------------------------------------------------------------------------------
// The moves
// ---------------------------------------------------------------------------------------------------------
/** An arm: upper arm, forearm, then (optionally) where the weapon points and where its edge leans. */
const A = (u: V3, f: V3, w?: V3, e?: V3): Arm => ({ u, f, w, e });

interface Gait { dur: number; stride: number; lift: number; stance: number; drop: number; bounce: number; sway: number; twist: number; width: number; kick: number; lean: [number, number]; fwd?: number;
  /** where the stance is centred, fore (+) or aft (-) of the hip, in hip heights: a runner pushes off well behind himself */
  off?: number }
/**
 * Stride (half the distance a planted foot travels) that keeps the feet from skating: `speed` is the ground speed in
 * metres per second the game moves the hero at while it plays this clip at speed 1, `H` an average hero hip height in metres.
 */
const strideFor = (speed: number, dur: number, stance: number, H = 1.2) => (speed * dur * stance) / (2 * H);
/**
 * A walk or run cycle: the feet are placed by the stride numbers, the pelvis bobs, sways and twists with them, and `upper`
 * adds the arms and head for each step of the cycle (ph = 0 when the left foot lands, 0.5 when the right one does).
 */
function gait(g: Gait, upper: (ph: number) => Partial<Key>, n = 12, t0 = 0, legsOnly = false): Key[] {
  const foot = (ph: number): Foot => {
    ph = ((ph % 1) + 1) % 1;
    if (ph < g.stance) {
      const s = ph / g.stance;
      return { p: [g.width, 0, (g.off ?? 0) + g.stride * (1 - 2 * s)], pitch: s < 0.15 ? -12 * (1 - s / 0.15) : s > 0.55 ? 42 * ((s - 0.55) / 0.45) ** 1.4 : 0, yaw: 6, rel: 0 };
    }
    const s = (ph - g.stance) / (1 - g.stance), e = s * s * (3 - 2 * s);
    return { p: [g.width, g.lift * Math.sin(Math.PI * Math.min(1, s * 1.1)), (g.off ?? 0) + g.stride * (-1 + 2 * e)], pitch: 42 + (-54) * e + g.kick * Math.sin(Math.PI * s) * (1 - s), yaw: 6, rel: 0 };
  };
  const keys: Key[] = [];
  for (let i = 0; i <= n; i++) {
    const ph = i / n, c = Math.cos(2 * Math.PI * ph), s = Math.sin(2 * Math.PI * (ph + 0.04));
    const k: Key = { t: t0 + ph * g.dur, ease: 'lin', fL: foot(ph), fR: foot(ph + 0.5) };
    if (!legsOnly) Object.assign(k, {
      hip: [g.sway * s, -g.drop + g.bounce * Math.cos(4 * Math.PI * (ph - g.stance - 0.06)), g.fwd ?? 0],
      pelvis: [g.lean[0], -g.twist * c, 2 * s],
      spine: [g.lean[1], g.twist * 1.7 * c, -3 * s],
    }, upper(ph));
    keys.push(k);
  }
  return keys;
}

// --- WARRIOR: sword in the right hand, shield on the left arm. Left foot leads, shield in front, sword low. ---
const W_GUARD: Pose = {
  root: 0,
  hip: [0, -0.1, 0],
  pelvis: [4, -22, 0],
  spine: [10, -8, 0],
  head: [4, 0, 0],
  aR: A([0.35, -0.9, -0.1], [0.1, -0.55, 0.8], [0.1, -0.35, 0.93]),
  aL: A([0.2, -0.8, 0.55], [-0.6, 0.25, 0.75], [0, 0.1, 1], [0, -1, 0]),
  fR: { p: [0.12, 0, -0.26], yaw: 40, pitch: 0, ko: 0, rel: 0 },
  fL: { p: [0.05, 0, 0.26], yaw: 5, pitch: 0, ko: 0, rel: 0 },
};
const SHIELD_FRONT = A([0.2, -0.8, 0.55], [-0.6, 0.25, 0.75], [0, 0.1, 1], [0, -1, 0]);

const WARRIOR: Record<string, Move> = {
  idle: {
    dur: 4.8, loop: true, note: 'guard stance, alive: breathing, the weight rolling onto the back leg and forward again, a restless regrip of the sword, the shield hitched up, a look left and a sharp glance right', from: W_GUARD, as: [['Idle', 1]],
    keys: [
      { t: 0.9, hip: [0.035, -0.125, -0.035], pelvis: [5, -26, -3], spine: [13, -10, 2] },
      { t: 1.7, hip: [0.05, -0.11, -0.045], pelvis: [4, -27, -4], spine: [9, -11, 1] },
      { t: 2.5, hip: [0.025, -0.135, -0.02], pelvis: [5, -24, -2], spine: [13, -8, 2] },
      { t: 3.3, hip: [-0.045, -0.125, 0.035], pelvis: [6, -16, 4], spine: [10, -3, -2] },
      { t: 4.1, hip: [-0.02, -0.1, 0.01], pelvis: [4, -20, 2], spine: [11, -7, 0] },
      { t: 1.45, aR: W_GUARD.aR },
      { t: 1.7, ease: 'out3', aR: A([0.45, -0.72, 0.2], [0.25, -0.05, 0.96], [0.3, 0.5, 0.8], [0.9, 0.2, 0]) },
      { t: 2.0, ease: 'io', aR: A([0.42, -0.76, 0.14], [0.22, -0.18, 0.95], [0.28, 0.32, 0.9], [-0.2, -0.9, 0.3]) },
      { t: 2.5, ease: 'io', aR: A([0.37, -0.9, -0.12], [0.12, -0.62, 0.75], [0.12, -0.45, 0.88]) },
      { t: 4.3, aR: A([0.36, -0.9, -0.06], [0.1, -0.56, 0.82], [0.1, -0.38, 0.92]) },
      { t: 1.9, aL: A([0.2, -0.87, 0.44], [-0.6, 0.08, 0.78], [0, 0, 1], [0, -1, 0]) },
      { t: 2.25, ease: 'out3', aL: A([0.2, -0.74, 0.62], [-0.6, 0.32, 0.74], [0, 0.15, 1], [0, -1, 0]) },
      { t: 2.65, aL: SHIELD_FRONT },
      { t: 2.8, head: [4, 0, 0] },
      { t: 3.1, ease: 'out3', head: [2, 40, 3] }, { t: 3.6, head: [3, 36, 2] },
      { t: 3.85, ease: 'out3', head: [6, -28, -3] }, { t: 4.25, head: [6, -24, -2] }, { t: 4.65, head: [4, 0, 0] },
    ],
  },
  walk: {
    dur: 0.9, loop: true, note: 'guarded advance: long purposeful steps behind the shield, sword arm swinging low (speed 1 = 2.4 m/s on the ground)', from: W_GUARD, as: [['Walk', 1]],
    keys: gait({ dur: 0.9, stride: strideFor(2.4, 0.9, 0.58), lift: 0.11, stance: 0.58, drop: 0.08, bounce: 0.025, sway: 0.03, twist: 9, width: 0.03, kick: 10, lean: [7, 10], off: -0.03 }, (ph) => {
      const c = Math.cos(2 * Math.PI * ph);
      return { head: [6, 0, 0], aR: A([0.35, -0.88, -0.1 + 0.22 * c], [0.15, -0.6, 0.78], [0.12, -0.42, 0.9]), aL: A([0.2, -0.8, 0.55 - 0.08 * c], [-0.6, 0.25, 0.75], [0, 0.1, 1], [0, -1, 0]) };
    }),
  },
  run: {
    dur: 0.66, loop: true, note: 'charging run: driving lean behind the shield, long strides with a flight phase, sword arm pumping, blade trailing behind (speed 1 = 7 m/s)', from: W_GUARD, as: [['Run', 1]],
    keys: gait({ dur: 0.66, stride: strideFor(7, 0.66, 0.3), lift: 0.26, stance: 0.3, drop: 0.17, bounce: 0.05, sway: 0.02, twist: 14, width: 0.01, kick: 50, lean: [18, 14], off: -0.1 }, (ph) => {
      const c = Math.cos(2 * Math.PI * ph);
      return {
        head: [6, 0, 0],
        aR: A([0.42, -0.7, -0.45 + 0.3 * c], [0.3, -0.55, -0.6 + 0.45 * c], [0.3, -0.32 + 0.1 * c, -0.9]),
        aL: A([0.25, -0.72, 0.6 - 0.22 * c], [-0.55, 0.3, 0.78], [0, 0.12, 1], [0, -1, 0]),
      };
    }),
  },
  slash1: {
    dur: 0.607, hits: [0.22], note: 'combo 1: diagonal slash from over the right shoulder down across the body, stepping in on the left foot', from: W_GUARD, back: [0.46, 0.607], as: [['Slash', 2.8, 1.7]],
    keys: [
      { t: 0.11, ease: 'out3', pelvis: [2, -38, 0], spine: [-2, -28, -5], hip: [-0.02, -0.1, -0.1], head: [4, -5, 0],
        aR: A([0.75, 0.35, -0.55], [-0.15, 0.85, -0.5], [0.25, 0.45, -0.85]), aL: A([0.15, -0.7, 0.7], [-0.5, 0.35, 0.8], [0, 0.1, 1], [0, -1, 0]),
        fL: { p: [0.05, 0.05, 0.2] } },
      { t: 0.22, ease: 'in3', pelvis: [8, 12, 0], spine: [14, 22, 5], hip: [0.02, -0.17, 0.16], head: [8, 0, 0],
        aR: A([0.25, -0.1, 0.95], [-0.1, -0.2, 0.97], [-0.15, -0.15, 0.98], [-0.7, -0.7, 0]), aL: A([0.7, -0.6, -0.2], [0.5, -0.3, 0.6], [0.6, 0, 0.8], [0, -1, 0]),
        fL: { p: [0.05, 0, 0.42], yaw: 0 }, fR: { p: [0.12, 0, -0.3], pitch: 35, yaw: 25 } },
      { t: 0.28, ease: 'out3', pelvis: [10, 28, 0], spine: [20, 36, 8], hip: [0.03, -0.2, 0.2],
        aR: A([-0.45, -0.5, 0.72], [-0.8, -0.4, 0.42], [-0.92, -0.3, 0.2], [-0.2, -0.8, -0.5]), aL: A([0.55, -0.7, -0.45], [0.3, -0.75, -0.55], [0.7, 0, -0.7], [0, -1, 0]) },
      { t: 0.44, ease: 'out', pelvis: [9, 25, 0], spine: [18, 33, 7], hold: ['aR', 'aL', 'hip', 'head', 'fL', 'fR'] },
    ],
  },
  slash2: {
    dur: 0.607, hits: [0.22], note: 'combo 2: backhand return, low left to high right, the right foot stepping up; the shield is thrown back out of the way in the wind-up so the blade reads', from: W_GUARD, back: [0.46, 0.607], as: [['Slash2', 2.8, 1.7]],
    keys: [
      { t: 0.11, ease: 'out3', pelvis: [8, 26, 0], spine: [16, 36, 8], hip: [0.03, -0.2, 0.08], head: [8, 8, 0],
        aR: A([-0.35, -0.75, 0.55], [-0.85, -0.45, 0.25], [-0.6, -0.4, -0.7], [-0.3, -0.6, -0.7]), aL: A([0.85, -0.25, -0.45], [0.6, 0.45, -0.65], [0.5, 0.6, -0.6], [0, -1, 0]),
        fR: { p: [0.14, 0.05, -0.1] }, fL: { p: [0.05, 0, 0.3] } },
      { t: 0.22, ease: 'in3', pelvis: [4, -14, 0], spine: [2, -22, -3], hip: [0, -0.16, 0.2], head: [6, 0, 0],
        aR: A([0.5, 0, 0.85], [0.25, 0.1, 0.95], [0.1, 0.2, 0.97], [0.9, 0.3, 0]), aL: A([0.6, -0.6, -0.4], [0.3, -0.2, 0.9], [0.4, 0.1, 0.9], [0, -1, 0]),
        fR: { p: [0.16, 0, 0.16], yaw: 20 } },
      { t: 0.28, ease: 'out3', pelvis: [0, -34, 0], spine: [-6, -42, -8], hip: [-0.02, -0.12, 0.22], head: [2, 0, 0],
        aR: A([0.92, 0.2, -0.3], [0.85, 0.35, -0.4], [0.8, 0.35, -0.5], [0.6, -0.1, 0.8]), aL: A([0.15, -0.8, 0.55], [-0.65, 0.3, 0.7], [-0.2, 0.1, 1], [0, -1, 0]) },
      { t: 0.44, ease: 'out', pelvis: [0, -30, 0], spine: [-5, -38, -7], hold: ['aR', 'aL', 'hip', 'head', 'fL', 'fR'] },
    ],
  },
  slash3: {
    dur: 0.607, hits: [0.22], note: 'combo 3 (finisher): overhead chop, rising onto the toes with the blade behind the head, then a clean long lunge on the right foot, back leg straight, the whole body folding over the blade', from: W_GUARD, back: [0.46, 0.607], as: [['Slash3', 2.8, 1.7]],
    keys: [
      { t: 0.12, ease: 'out3', pelvis: [-6, -10, 0], spine: [-16, -8, 0], hip: [0, 0.04, -0.06], head: [-4, 0, 0],
        aR: A([0.35, 0.88, -0.3], [-0.15, 0.35, -0.9], [-0.1, -0.4, -0.9], [0, -0.9, 0.4]), aL: A([0.55, -0.2, 0.8], [-0.2, 0.6, 0.75], [0, 0.4, 1], [0, -1, 0]),
        fR: { p: [0.06, 0.1, 0.0], yaw: 10, pitch: 20 }, fL: { p: [0.04, 0, 0.22], pitch: 30 } },
      { t: 0.22, ease: 'in3', pelvis: [16, 6, 0], spine: [26, 10, 0], hip: [0, -0.17, 0.18], head: [12, 0, 0],
        aR: A([0.15, -0.05, 0.99], [0, -0.3, 0.95], [0, -0.2, 0.98], [0, -1, 0]), aL: A([0.6, -0.5, -0.6], [0.7, -0.6, -0.2], [0.9, 0, -0.3], [0, -1, 0]),
        fR: { p: [0.06, 0, 0.52], yaw: 0, pitch: 0 }, fL: { p: [0.02, 0, -0.36], pitch: 38, yaw: 12 } },
      { t: 0.29, ease: 'out3', pelvis: [20, 9, 0], spine: [33, 12, 0], hip: [0, -0.2, 0.22], head: [16, 0, 0],
        aR: A([0.1, -0.6, 0.8], [-0.05, -0.8, 0.6], [0, -0.7, 0.7], [0, -0.7, -0.7]), fL: { pitch: 44 }, hold: ['aL'] },
      { t: 0.46, ease: 'out', pelvis: [19, 8, 0], spine: [31, 12, 0], hold: ['aR', 'aL', 'hip', 'head', 'fL', 'fR'] },
    ],
  },
  spin: {
    dur: 0.86, hits: [0.26, 0.42, 0.58], note: 'whirlwind: coil to the right, then TWO full turns on the left foot with the sword at full reach and the shield tucked, braced stop (three blows: 0.26, 0.42, 0.58)', from: W_GUARD, back: [0.74, 0.86], as: [['Spin', 2.6, 2.236]],
    keys: [
      { t: 0.13, ease: 'out3', pelvis: [10, -40, 0], spine: [12, -38, -6], hip: [-0.02, -0.26, -0.05], head: [8, -10, 0],
        aR: A([0.7, -0.3, -0.65], [0.6, -0.1, -0.8], [0.3, 0.1, -0.95]), aL: A([0.2, -0.8, 0.55], [-0.7, 0.2, 0.65], [0, 0.1, 1], [0, -1, 0]),
        fL: { p: [-0.02, 0, 0.1], yaw: 0 }, fR: { p: [0.2, 0, -0.25], pitch: 20 } },
      { t: 0.15, root: 0 },
      { t: 0.24, ease: 'in', pelvis: [6, 6, 0], spine: [6, 12, 4], hip: [0.03, -0.22, 0], head: [6, 15, 0],
        aR: A([0.97, 0.02, 0.22], [0.97, 0.08, 0.22], [0.96, 0.1, 0.22], [-0.2, 0, 0.98]), aL: A([0.6, -0.6, -0.5], [0.2, 0.4, -0.9], [0.5, 0, -0.85], [0, -1, 0]),
        fL: { p: [-0.08, 0, 0], pitch: 30 }, fR: { p: [0.32, 0.14, -0.05], pitch: 25 } },
      { t: 0.4, ease: 'in', root: 380 },
      { t: 0.58, hold: ['pelvis', 'spine', 'hip', 'head', 'aR', 'aL', 'fL', 'fR'] },
      { t: 0.62, ease: 'out', root: 732 },
      { t: 0.67, ease: 'out3', pelvis: [8, 25, 0], spine: [14, 30, 6], hip: [0.02, -0.26, 0.1], head: [8, 0, 0],
        aR: A([-0.3, -0.3, 0.9], [-0.6, -0.35, 0.7], [-0.85, -0.2, 0.5], [-0.5, -0.3, -0.8]), aL: A([0.7, -0.6, -0.3], [0.6, -0.4, 0.4], [0.8, 0, 0.6], [0, -1, 0]),
        fL: { p: [0.08, 0, 0.3], pitch: 0, yaw: 5 }, fR: { p: [0.25, 0, -0.3], yaw: 35, pitch: 0 } },
      { t: 0.72, ease: 'io', root: 720 },
      { t: 0.74, hold: ['pelvis', 'spine', 'hip', 'head', 'aR', 'aL', 'fL', 'fR'] },
    ],
  },
  charge: {
    dur: 0.448, note: 'shield charge: a crouched push-off, then two long bounding strides (both feet off the ground) behind the levelled shield, sword trailing, ending in a braced skid (damage on contact throughout)', from: W_GUARD, as: [['Charge', 3.2, 1.433]],
    keys: [
      { t: 0.05, ease: 'out3', pelvis: [28, -32, 0], spine: [18, -14, 0], hip: [0, -0.3, 0.06], head: [14, 0, 0],
        aL: A([0.05, -0.3, 0.95], [-0.75, 0.45, 0.5], [0, 0, 1], [0, -1, 0]), aR: A([0.4, -0.55, -0.72], [0.3, -0.4, -0.86], [0.2, -0.1, -0.97]),
        fL: { p: [0.04, 0, 0.34], pitch: 0 }, fR: { p: [0.12, 0, -0.42], pitch: 40, yaw: 20 } },
      { t: 0.13, ease: 'out', hip: [0, -0.14, 0.1], pelvis: [24, -30, 0], fL: { p: [0.04, 0.34, 0.32], pitch: 10, rel: 1 }, fR: { p: [0.1, 0.22, -0.5], pitch: 55, rel: 1 } },
      { t: 0.21, ease: 'in', hip: [0, -0.3, 0.08], fL: { p: [0.04, 0, 0.12], pitch: 0, rel: 0 }, fR: { p: [0.1, 0.25, -0.2], pitch: 40, rel: 1 } },
      { t: 0.29, ease: 'out', hip: [0, -0.14, 0.1], fR: { p: [0.1, 0.36, 0.3], pitch: 10, rel: 1 }, fL: { p: [0.04, 0.2, -0.5], pitch: 55, rel: 1 },
        aL: A([0.05, -0.22, 0.97], [-0.7, 0.45, 0.55], [0, 0, 1], [0, -1, 0]) },
      { t: 0.37, ease: 'in', hip: [0, -0.32, 0.16], pelvis: [20, -40, 0], spine: [14, -12, 0],
        fR: { p: [0.12, 0, -0.42], pitch: 30, yaw: 30, rel: 0 }, fL: { p: [0.04, 0, 0.46], pitch: -8, yaw: 0, rel: 0 } },
      { t: 0.448, ease: 'out', hip: [0, -0.3, 0.18], aL: A([0.05, -0.2, 0.98], [-0.6, 0.3, 0.75], [0, 0, 1], [0, -1, 0]) },
    ],
  },
  warcry: {
    dur: 1.0, hits: [0.42], note: 'war cry: sinks and gathers (fists in, head down, still tightening) until 0.32, BURSTS open at 0.42 (the shout: arms flung wide, chest up, head back), then roars with the chest heaving and the arms still driving wider; the game hands over to Idle around 0.72', from: W_GUARD, back: [0.8, 1.0], as: [['WarCry', 2, 2.0]],
    keys: [
      { t: 0.12, ease: 'out3', pelvis: [16, -14, 0], spine: [26, -8, 0], hip: [0, -0.24, -0.04], head: [30, 0, 0],
        aR: A([0.25, -0.8, 0.45], [-0.35, 0.15, 0.92], [-0.3, 0.6, 0.7]), aL: A([0.25, -0.8, 0.45], [-0.55, 0.25, 0.8], [0, 0, 1], [0, -1, 0]),
        fL: { p: [0.1, 0, 0.2], yaw: 10 }, fR: { p: [0.18, 0, -0.22], yaw: 40 } },
      { t: 0.33, ease: 'io', pelvis: [21, -12, 0], spine: [33, -6, 2], hip: [0, -0.31, -0.05], head: [38, 0, 0],
        aR: A([0.18, -0.85, 0.42], [-0.45, 0.1, 0.88], [-0.35, 0.55, 0.75]), aL: A([0.18, -0.85, 0.42], [-0.6, 0.2, 0.78], [0, 0, 1], [0, -1, 0]) },
      { t: 0.42, ease: 'out4', pelvis: [-8, 0, 0], spine: [-20, 0, 0], hip: [0, -0.18, 0.04], head: [-30, 0, 0],
        aR: A([0.85, -0.2, -0.35], [0.75, 0, 0.6], [0.6, 0.75, 0.25]), aL: A([0.85, -0.3, -0.35], [0.85, 0.1, 0.45], [0.9, 0.1, 0.4], [0, -1, 0]),
        fL: { p: [0.16, 0, 0.18], yaw: 15 }, fR: { p: [0.22, 0, -0.2], yaw: 35 } },
      { t: 0.51, spine: [-25, 3, -2], head: [-35, 5, 0], hip: [0, -0.2, 0.04] },
      { t: 0.6, spine: [-19, -3, 2], head: [-29, -4, 0] },
      { t: 0.7, spine: [-26, 2, -1], head: [-36, 2, 0], hip: [0, -0.21, 0.05],
        aR: A([0.9, -0.05, -0.42], [0.7, 0.22, 0.65], [0.5, 0.85, 0.2]), aL: A([0.9, -0.12, -0.42], [0.85, 0.3, 0.4], [0.9, 0.2, 0.35], [0, -1, 0]) },
      { t: 0.8, spine: [-21, 0, 0], head: [-28, 0, 0], hold: ['pelvis', 'hip', 'aR', 'aL', 'fL', 'fR'] },
    ],
  },
  block: {
    dur: 2.333, note: 'shield up: snaps into a deep guard by 0.2s and holds (the game freezes it at 0.5s); also the flinch when hurt', from: W_GUARD, back: [1.9, 2.333], as: [['Block', 1]],
    keys: [
      { t: 0.18, ease: 'out3', pelvis: [12, -42, 0], spine: [18, -10, 0], hip: [0, -0.3, -0.06], head: [16, 0, 0],
        aL: A([-0.15, -0.3, 0.94], [-0.5, 0.8, 0.3], [0, 0.25, 0.97], [0, -1, 0.2]), aR: A([0.5, -0.7, -0.5], [0.5, -0.75, -0.2], [0.3, -0.35, -0.9]),
        fL: { p: [0.05, 0, 0.34] }, fR: { p: [0.16, 0, -0.34], yaw: 50 } },
      { t: 0.5, ease: 'out', hip: [0, -0.33, -0.08] },
      { t: 1.2, hip: [0, -0.3, -0.07] },
      { t: 1.9, hip: [0, -0.33, -0.08] },
    ],
  },
  roll: {
    dur: 0.456, note: 'dodge roll: a low dive over the shoulder, knees tucked tight to the chest and the sword laid along the body, back up into a crouch and the guard', from: W_GUARD, as: [['Roll', 3, 1.367]],
    keys: [
      { t: 0.05, ease: 'out', pelvis: [40, -10, 0], spine: [45, 0, 0], head: [70, 0, 0], hip: [0, -0.32, 0.12],
        aR: { ...A([0.2, -0.5, 0.85], [-0.5, 0.5, 0.7], [-0.2, -0.3, -0.93]), c: 1 }, aL: { ...A([0.25, -0.5, 0.8], [-0.6, 0.45, 0.65], [0, 0, 1], [0, -1, 0]), c: 1 },
        fL: { p: [0.05, 0, 0.32] }, fR: { p: [0.1, 0.05, -0.22], pitch: 40 } },
      { t: 0.13, ease: 'lin', pelvis: [130, -6, 0], spine: [80, 0, 0], head: [205, 0, 0], hip: [0, -0.6, 0.06],
        fL: { p: [0.02, 0.62, 0.42], pitch: 60, rel: 1 }, fR: { p: [0.06, 0.6, 0.38], pitch: 60, rel: 1 }, hold: ['aR', 'aL'] },
      { t: 0.22, ease: 'lin', pelvis: [228, 0, 0], head: [305, 0, 0], hip: [0, -0.62, -0.04], hold: ['spine', 'aR', 'aL', 'fL', 'fR'] },
      { t: 0.31, ease: 'lin', pelvis: [318, -6, 0], spine: [55, 0, 0], head: [372, 0, 0], hip: [0, -0.46, 0],
        fL: { p: [0.05, 0, 0.18], pitch: 0, rel: 0 }, fR: { p: [0.12, 0, -0.2], pitch: 40, rel: 0 }, hold: ['aR', 'aL'] },
      { t: 0.39, ease: 'out', pelvis: [370, -18, 0], spine: [24, -6, 0], head: [368, 0, 0], hip: [0, -0.26, 0.02],
        aR: { ...A([0.5, -0.7, -0.4], [0.4, -0.6, 0.6], [0.3, -0.3, 0.9]) }, aL: SHIELD_FRONT },
      { t: 0.456, ease: 'io', root: 0, hip: W_GUARD.hip, pelvis: [364, -22, 0], spine: W_GUARD.spine, head: [364, 0, 0], aR: W_GUARD.aR, aL: W_GUARD.aL, fR: W_GUARD.fR, fL: W_GUARD.fL },
    ],
  },
  hit: {
    dur: 0.3, note: 'hit reaction: the chest snaps back and round, a half step back', from: W_GUARD, back: [0.14, 0.3],
    keys: [
      { t: 0.06, ease: 'out4', pelvis: [-8, -30, 0], spine: [-14, -14, -6], head: [-14, 14, 6], hip: [0, -0.08, -0.1],
        aR: A([0.6, -0.75, -0.3], [0.6, -0.6, 0.4], [0.7, -0.5, 0.5]), aL: A([0.4, -0.6, 0.6], [-0.3, 0.5, 0.8], [0.3, 0.3, 0.9], [0, -1, 0]), fR: { p: [0.14, 0, -0.36] } },
      { t: 0.14, hold: ['pelvis', 'spine', 'hip', 'aR', 'aL', 'fR'] },
    ],
  },
  death: {
    dur: 2.9, note: 'death: staggers, drops to the knees, plants the sword and hangs from it, head bowed (holds)', from: W_GUARD, as: [['Kneel', 1.3, 3.833]],
    keys: [
      { t: 0.12, ease: 'out3', pelvis: [-8, -15, 0], spine: [-16, -10, -4], head: [-18, 10, 0], hip: [0, -0.05, -0.08],
        aR: A([0.6, -0.7, -0.3], [0.5, -0.6, 0.5], [0.6, -0.5, 0.6]), aL: A([0.7, -0.6, -0.2], [0.6, -0.6, 0.4]) },
      { t: 0.5, ease: 'io', pelvis: [10, -10, 0], spine: [22, -4, 4], head: [20, 0, 0], hip: [0.02, -0.3, 0.05],
        fR: { p: [0.12, 0, -0.1], yaw: 20 }, fL: { p: [0.06, 0, 0] } },
      { t: 0.85, ease: 'in', hip: [0, -0.5, 0.36], pelvis: [6, -8, 0], spine: [20, 0, 0], head: [30, 0, 0],
        fL: { p: [0.06, 0, 0], pitch: 80 }, fR: { p: [0.12, 0, -0.1], pitch: 80 },
        aR: A([0.3, -0.3, 0.9], [0, 0.2, 0.98], [0, -0.9, 0.4]) },
      { t: 1.3, ease: 'out', spine: [40, 0, 5], head: [95, 0, 8], hip: [0, -0.52, 0.36],
        aR: A([0.2, 0.2, 0.95], [-0.1, 0.6, 0.8], [0, -1, 0.08]), aL: A([0.25, -0.95, 0.15], [0.1, -0.95, 0.3]) },
      { t: 1.9, ease: 'io', pelvis: [10, -6, 3], spine: [52, 0, 8], hip: [0.02, -0.54, 0.36], head: [110, 0, 10], hold: ['aR', 'aL'] },
    ],
  },
  ground_slam: {
    dur: 0.95, hits: [0.5], note: 'NEW leaping ground slam (area): crouch, leap with the sword behind the head, drive the blade into the ground', from: W_GUARD, back: [0.76, 0.95],
    keys: [
      { t: 0.16, ease: 'out3', hip: [0, -0.34, -0.04], pelvis: [16, -25, 0], spine: [18, -15, 0], head: [0, 0, 0],
        aR: A([0.5, -0.6, -0.6], [0.4, -0.2, -0.9], [0.2, 0.4, -0.9]), aL: A([0.3, -0.7, 0.6], [-0.5, 0.2, 0.8], [0, 0.1, 1], [0, -1, 0]) },
      { t: 0.34, ease: 'out3', hip: [0, 0.75, 0.1], pelvis: [-12, -10, 0], spine: [-22, -10, 0], head: [10, 0, 0],
        aR: A([0.25, 0.9, -0.2], [-0.1, 0.5, -0.85], [0, -0.2, -0.98], [0, -0.9, 0.3]), aL: A([0.3, 0.3, 0.9], [-0.2, 0.6, 0.75], [0, 0.3, 1], [0, -1, 0]),
        fL: { p: [0.05, 0.3, 0.25], pitch: 30, rel: 1 }, fR: { p: [0.1, 0.35, -0.3], pitch: 50, rel: 1 } },
      { t: 0.45, ease: 'in', hip: [0, 0.3, 0.12], pelvis: [14, 0, 0], spine: [4, 5, 0],
        aR: A([0.2, 0.75, 0.6], [0, 0.9, 0.3], [0, 0.8, -0.6], [0, 0.6, 0.8]), fL: { p: [0.05, 0.25, 0.4], pitch: 10, rel: 1 }, fR: { p: [0.1, 0.4, -0.2], pitch: 50, rel: 1 } },
      { t: 0.5, ease: 'in3', hip: [0, -0.42, 0.12], pelvis: [28, 8, 0], spine: [36, 10, 0], head: [22, 0, 0],
        aR: A([0.1, -0.55, 0.83], [-0.1, -0.65, 0.75], [0, -0.85, 0.5], [0, -0.5, -0.85]), aL: A([0.7, -0.4, -0.55], [0.8, -0.5, 0.1], [0.9, 0, 0.3], [0, -1, 0]),
        fL: { p: [0.08, 0, 0.55], pitch: 0, rel: 0 }, fR: { p: [0.14, 0, 0], pitch: 45, rel: 0 } },
      { t: 0.57, ease: 'out', hip: [0, -0.48, 0.12] },
      { t: 0.76, hip: [0, -0.44, 0.1], head: [8, 0, 0], hold: ['pelvis', 'spine', 'aR', 'aL', 'fL', 'fR'] },
    ],
  },
  shield_bash: {
    dur: 0.5, hits: [0.2], note: 'NEW shield bash: pull the shield to the hip, then punch it out at face height with a lunging step', from: W_GUARD, back: [0.36, 0.5],
    keys: [
      { t: 0.11, ease: 'out3', pelvis: [6, 18, 0], spine: [10, 22, 4], hip: [-0.02, -0.16, -0.1],
        aL: A([0.5, -0.7, -0.5], [0.1, 0, 0.99], [0.4, 0.1, 0.9], [0, -1, 0]), aR: A([0.3, -0.9, 0.2], [0.1, -0.6, 0.8], [0.2, -0.3, 0.93]), fL: { p: [0.05, 0.06, 0.2] } },
      { t: 0.2, ease: 'in3', pelvis: [14, -48, 0], spine: [10, -22, -4], hip: [0.02, -0.2, 0.26], head: [8, 0, 0],
        aL: A([-0.2, -0.05, 0.98], [-0.55, 0.25, 0.8], [0, 0.05, 1], [0, -1, 0]), aR: A([0.45, -0.6, -0.65], [0.4, -0.7, -0.3], [0.3, -0.3, -0.9]),
        fL: { p: [0.05, 0, 0.55] }, fR: { p: [0.14, 0, -0.3], pitch: 40 } },
      { t: 0.26, ease: 'out3', hip: [0.02, -0.2, 0.32], aL: A([-0.2, 0, 0.98], [-0.4, 0.3, 0.86], [0, 0.05, 1], [0, -1, 0]) },
      { t: 0.36, hold: ['pelvis', 'spine', 'hip', 'head', 'aL', 'aR', 'fL', 'fR'] },
    ],
  },
  uppercut: {
    dur: 0.72, hits: [0.24], note: 'NEW rising uppercut finisher: deep crouch, the blade rips from the ground to overhead and carries him off his feet', from: W_GUARD, back: [0.56, 0.72],
    keys: [
      { t: 0.14, ease: 'out3', hip: [0, -0.4, 0], pelvis: [22, -30, 0], spine: [26, -25, -6], head: [-5, 0, 0],
        aR: A([0.45, -0.8, -0.4], [0.3, -0.85, -0.4], [0.2, -0.55, -0.8]), aL: A([0.2, -0.75, 0.6], [-0.5, 0.3, 0.8], [0, 0.1, 1], [0, -1, 0]) },
      { t: 0.24, ease: 'in3', hip: [0, -0.02, 0.12], pelvis: [-2, 5, 0], spine: [-6, 10, 0], head: [-8, 0, 0],
        aR: A([0.2, 0.15, 0.97], [0.05, 0.6, 0.8], [0, 0.8, 0.6], [0, 0.6, -0.8]), aL: A([0.5, -0.8, 0.1], [0.3, -0.7, 0.6]), fL: { pitch: 40 }, fR: { pitch: 40 } },
      { t: 0.32, ease: 'out3', hip: [0, 0.5, 0.15], pelvis: [-12, 15, 0], spine: [-20, 18, 0], head: [-20, 0, 0],
        aR: A([0.15, 0.97, -0.1], [0.05, 0.95, -0.3], [0, 0.75, -0.65], [0, -0.65, -0.75]), aL: A([0.5, -0.7, -0.5], [0.4, -0.85, -0.2]),
        fL: { p: [0.05, 0.1, 0.1], pitch: 50, rel: 1 }, fR: { p: [0.1, 0.35, 0.2], pitch: 40, rel: 1 } },
      { t: 0.46, ease: 'in', hip: [0, 0.2, 0.12] },
      { t: 0.54, ease: 'in', hip: [0, -0.3, 0.1], pelvis: [12, -10, 0], spine: [14, -5, 0], head: [6, 0, 0],
        aR: A([0.5, -0.5, 0.6], [0.3, -0.2, 0.9], [0.3, 0.5, 0.8]), aL: SHIELD_FRONT,
        fL: { p: [0.06, 0, 0.2], pitch: 0, rel: 0 }, fR: { p: [0.14, 0, -0.2], pitch: 0, rel: 0 } },
    ],
  },
};

// --- MAGE: staff in the right hand (planted like a walking staff), left hand free to cast. Upright, narrow, proud. ---
const M_STAND: Pose = {
  root: 0,
  hip: [0.03, -0.02, -0.02],
  pelvis: [-2, 14, 3],
  spine: [-3, -8, -2],
  head: [-2, -2, 0],
  aR: A([0.3, -0.93, 0.15], [0.2, -0.85, 0.5], [0.02, 1, 0]),
  aL: A([0.25, -0.95, -0.05], [0.2, -0.85, 0.45]),
  fR: { p: [0.02, 0, -0.06], yaw: 28, pitch: 0, ko: 0, rel: 0 },
  fL: { p: [0, 0, 0.1], yaw: 8, pitch: 0, ko: 0, rel: 0 },
};
const M_FOLDED: Pose = {
  ...M_STAND, hip: [0, -0.42, 0.02], pelvis: [22, 6, 0], spine: [40, 4, 0], head: [38, 0, 0],
  aR: A([0.1, -0.8, 0.55], [-0.7, 0.5, 0.5], [-0.4, 0.9, 0]), aL: A([0.1, -0.6, 0.8], [-0.9, 0.2, 0.4]),
};

const MAGE: Record<string, Move> = {
  idle: {
    dur: 4.8, loop: true, note: 'staff held upright, weight on the back leg: breathing, the weight drifting forward and back, the staff rocked and re-gripped, the free hand rising palm-up as if weighing a flame and closing on it, a look over the shoulder', from: M_STAND, as: [['Idle', 1]],
    keys: [
      { t: 1.0, hip: [0.045, -0.035, -0.03], pelvis: [-2, 17, 4], spine: [-5, -10, -3] },
      { t: 2.0, hip: [0.02, -0.02, 0.0], pelvis: [-1, 12, 1], spine: [-2, -6, 0] },
      { t: 3.0, hip: [-0.01, -0.04, 0.02], pelvis: [0, 9, -2], spine: [-4, -4, 2] },
      { t: 4.0, hip: [0.03, -0.025, -0.02], pelvis: [-2, 13, 3], spine: [-3, -8, -2] },
      { t: 0.6, aR: M_STAND.aR },
      { t: 1.1, aR: A([0.3, -0.92, 0.2], [0.2, -0.82, 0.54], [0.06, 1, 0.12]) },
      { t: 1.6, aR: A([0.3, -0.94, 0.1], [0.2, -0.87, 0.46], [-0.02, 1, -0.06]) },
      { t: 2.1, aR: M_STAND.aR },
      { t: 3.6, aR: M_STAND.aR },
      { t: 3.8, ease: 'out3', aR: A([0.3, -0.9, 0.2], [0.18, -0.75, 0.62], [0.18, 1, 0.1]) },
      { t: 4.2, ease: 'io', aR: M_STAND.aR },
      { t: 1.2, aL: M_STAND.aL },
      { t: 1.8, ease: 'io', aL: A([0.38, -0.85, 0.2], [0.0, -0.1, 0.99], [0.7, 0.6, 0.4]) },
      { t: 2.4, aL: A([0.36, -0.82, 0.25], [-0.1, 0.05, 0.99], [0.5, 0.8, 0.3]) },
      { t: 2.7, ease: 'out3', aL: A([0.34, -0.86, 0.18], [0.05, -0.25, 0.96], [0.2, 0.2, 0.95]) },
      { t: 3.3, aL: M_STAND.aL },
      { t: 1.4, head: [-2, -2, 0] }, { t: 1.8, head: [12, -6, 0] }, { t: 2.6, head: [10, -4, 0] },
      { t: 3.0, ease: 'out3', head: [-4, 42, 4] }, { t: 3.6, head: [-3, 38, 3] }, { t: 4.2, head: [-2, -2, 0] },
    ],
  },
  walk: {
    dur: 0.95, loop: true, note: 'unhurried, upright walk; the staff swings forward with each step like a pilgrim staff, the free hand loose (speed 1 = 2.4 m/s)', from: M_STAND, as: [['Walk', 1]],
    keys: gait({ dur: 0.95, stride: strideFor(2.4, 0.95, 0.58), lift: 0.09, stance: 0.58, drop: 0.05, bounce: 0.02, sway: 0.03, twist: 8, width: -0.02, kick: 6, lean: [3, 2], off: -0.03 }, (ph) => {
      const c = Math.cos(2 * Math.PI * ph);
      return { head: [0, 0, 0], aR: A([0.3, -0.9, 0.15 + 0.16 * c], [0.2, -0.75, 0.6 + 0.1 * c], [0.02, 1, 0.12 * c]), aL: A([0.25, -0.95, -0.05 - 0.3 * c], [0.2, -0.85, 0.3 - 0.3 * c]) };
    }),
  },
  run: {
    dur: 0.68, loop: true, note: 'gliding run: long low strides, staff couched forward at the hip like a lance, the free arm swept back (speed 1 = 7 m/s)', from: M_STAND, as: [['Run', 1]],
    keys: gait({ dur: 0.68, stride: strideFor(7, 0.68, 0.3), lift: 0.22, stance: 0.3, drop: 0.13, bounce: 0.04, sway: 0.012, twist: 9, width: -0.03, kick: 42, lean: [14, 10], off: -0.1 }, (ph) => {
      const c = Math.cos(2 * Math.PI * ph);
      return { head: [6, 0, 0], aR: A([0.3, -0.85, -0.3 + 0.12 * c], [0.25, -0.6, 0.75], [0, 0.45, 0.89]), aL: A([0.4, -0.62, -0.68 - 0.12 * c], [0.35, -0.45, -0.82], [0.6, -0.2, -0.75]) };
    }),
  },
  cast_bolt: {
    dur: 0.4, hits: [0.14], note: 'quick cast: the free hand draws back to the ribs, then punches out flat as the staff whips behind', from: M_STAND, back: [0.28, 0.4], as: [['WarCry', 3, 2.733]],
    keys: [
      { t: 0.07, ease: 'out3', pelvis: [0, 30, 0], spine: [-4, 25, 0], hip: [0, -0.06, -0.06],
        aL: A([0.5, -0.6, -0.6], [0.2, 0.3, 0.93]), aR: A([0.3, -0.85, 0.4], [0, -0.3, 0.95], [0, 0.9, 0.4]) },
      { t: 0.14, ease: 'in3', pelvis: [4, -35, 0], spine: [6, -30, 0], hip: [0, -0.1, 0.12], head: [4, 0, 0],
        aL: A([-0.15, -0.05, 0.99], [-0.1, 0.05, 0.99], [0, 1, 0.1]), aR: A([0.5, -0.7, -0.5], [0.5, -0.5, -0.7], [0.3, 0.3, -0.9]),
        fL: { p: [0, 0, 0.3] }, fR: { pitch: 25 } },
      { t: 0.19, ease: 'out3', spine: [2, -32, 0], aL: A([-0.15, 0.05, 0.99], [-0.1, 0.2, 0.97], [0, 1, -0.1]) },
    ],
  },
  cast_nova: {
    dur: 0.8, hits: [0.35], note: 'nova: the staff goes up at full stretch, then its butt is slammed into the ground and the free arm sweeps the blast out', from: M_STAND, back: [0.6, 0.8], as: [['Spin', 2.6, 2.067]],
    keys: [
      { t: 0.2, ease: 'out3', hip: [0, 0.03, 0], pelvis: [-4, 0, 0], spine: [-12, 0, 0], head: [-15, 0, 0],
        aR: A([0.3, 0.75, 0.55], [0.1, 0.95, 0.2], [0, 1, 0]), aL: A([0.6, 0.3, 0.6], [0.3, 0.8, 0.5]), fL: { pitch: 20 }, fR: { pitch: 20 } },
      { t: 0.27, hip: [0, 0.045, 0], spine: [-14, 0, 0] },
      { t: 0.35, ease: 'in3', hip: [0, -0.26, 0.05], pelvis: [14, 0, 0], spine: [22, 0, 0], head: [12, 0, 0],
        aR: A([0.25, -0.5, 0.83], [0, -0.35, 0.94], [0, 1, 0.05]), aL: A([0.85, -0.4, 0.2], [0.9, -0.35, 0.2], [0.3, 0.9, 0.3]),
        fL: { p: [0.12, 0, 0.2], pitch: 0 }, fR: { p: [0.12, 0, -0.2], yaw: 35, pitch: 0 } },
      { t: 0.43, ease: 'out', hip: [0, -0.3, 0.05], aL: A([0.8, -0.45, -0.3], [0.85, -0.4, -0.3], [0.3, 0.9, 0]) },
    ],
  },
  blink_out: {
    dur: 0.22, note: 'blink away: snaps down into a crouch, cloak wrapped, staff and arm drawn in, feet planted (the game hides the model as it ends)', from: M_STAND,
    keys: [
      { t: 0.08, ease: 'out3', hip: [0, -0.2, 0], pelvis: [12, 10, 0], spine: [26, 8, 0], head: [28, 0, 0],
        aR: A([0.1, -0.8, 0.55], [-0.7, 0.5, 0.5], [-0.4, 0.9, 0]), aL: A([0.1, -0.6, 0.8], [-0.9, 0.2, 0.4]) },
      { t: 0.22, ease: 'in', hip: [0, -0.42, 0.02], pelvis: [22, 6, 0], spine: [40, 4, 0], head: [38, 0, 0], fL: { p: [0, 0, 0.08], pitch: 20 }, fR: { pitch: 30 } },
    ],
  },
  blink_in: {
    dur: 0.32, note: 'blink arrival: rises out of the crouch and snaps open, arms wide, then settles (feet planted)', from: M_FOLDED, to: M_STAND, back: [0.17, 0.32],
    keys: [
      { t: 0.11, ease: 'out3', hip: [0, 0.03, 0], pelvis: [-4, 5, 0], spine: [-12, 0, 0], head: [-10, 0, 0],
        aR: A([0.8, -0.3, 0.3], [0.6, 0.2, 0.75], [0, 1, 0]), aL: A([0.85, -0.2, 0.2], [0.8, 0.3, 0.4]), fL: { pitch: 0 }, fR: { pitch: 0 } },
    ],
  },
  channel_pyre: {
    dur: 1.4, hits: [0.4, 0.6, 0.8, 1.0], note: 'channel: both arms rise and hold, shaking with the strain (0.40-1.00 loops seamlessly), then throw the fire down', from: M_STAND, back: [1.22, 1.4],
    keys: [
      { t: 0.35, ease: 'out3', hip: [0, -0.08, 0], pelvis: [-2, 0, 0], spine: [-10, 0, 0], head: [-12, 0, 0],
        aR: A([0.7, 0.35, 0.6], [0.5, 0.8, 0.3], [0.25, 0.95, 0.15]), aL: A([0.7, 0.3, 0.6], [0.45, 0.8, 0.35]),
        fL: { p: [0.1, 0, 0.08] }, fR: { p: [0.1, 0, -0.08] } },
      { t: 0.4, hold: ['hip', 'pelvis', 'spine', 'head', 'aR', 'aL'] },
      { t: 0.55, spine: [-13, 4, 2], hip: [0, -0.06, 0], aR: A([0.68, 0.42, 0.58], [0.45, 0.85, 0.25], [0.2, 0.97, 0.1]), aL: A([0.72, 0.26, 0.62], [0.5, 0.76, 0.4]) },
      { t: 0.7, spine: [-9, -3, -1], hip: [0, -0.09, 0], aR: A([0.72, 0.3, 0.62], [0.52, 0.76, 0.36], [0.3, 0.93, 0.2]), aL: A([0.68, 0.36, 0.6], [0.42, 0.84, 0.3]) },
      { t: 0.85, spine: [-13, 2, -2], hip: [0, -0.06, 0], aR: A([0.69, 0.4, 0.59], [0.47, 0.83, 0.28], [0.22, 0.96, 0.12]), aL: A([0.71, 0.28, 0.61], [0.48, 0.78, 0.38]) },
      { t: 1.0, spine: [-10, 0, 0], hip: [0, -0.08, 0], aR: A([0.7, 0.35, 0.6], [0.5, 0.8, 0.3], [0.25, 0.95, 0.15]), aL: A([0.7, 0.3, 0.6], [0.45, 0.8, 0.35]) },
      { t: 1.14, ease: 'in3', hip: [0, -0.18, 0.05], spine: [18, 0, 0], head: [8, 0, 0], aR: A([0.4, -0.5, 0.75], [0.2, -0.3, 0.93], [0, 0.6, 0.8]), aL: A([0.4, -0.4, 0.8], [0.2, -0.4, 0.9]) },
    ],
  },
  staff_strike: {
    dur: 0.607, hits: [0.22], note: 'melee: a one-handed sweep of the staff head from behind the right shoulder across the front', from: M_STAND, back: [0.46, 0.607], as: [['Slash', 2.8, 1.7]],
    keys: [
      { t: 0.11, ease: 'out3', pelvis: [0, -35, 0], spine: [-4, -30, -4], hip: [0, -0.08, -0.08],
        aR: A([0.7, -0.2, -0.65], [0.75, 0.2, -0.6], [0.4, 0.35, -0.85]), aL: A([0.1, -0.4, 0.9], [-0.2, 0.1, 0.97]), fL: { p: [0, 0.04, 0.15] } },
      { t: 0.22, ease: 'in3', pelvis: [6, 15, 0], spine: [8, 25, 4], hip: [0, -0.14, 0.14], head: [4, 0, 0],
        aR: A([0.3, -0.15, 0.94], [0, -0.05, 1], [-0.2, 0.05, 0.98], [-1, 0, 0]), aL: A([0.6, -0.6, -0.5], [0.5, -0.3, 0.7]),
        fL: { p: [0, 0, 0.35] }, fR: { pitch: 30 } },
      { t: 0.28, ease: 'out3', pelvis: [8, 32, 0], spine: [12, 40, 6], aR: A([-0.5, -0.3, 0.8], [-0.85, -0.2, 0.45], [-0.9, 0.1, -0.4], [-0.4, -0.2, -0.9]) },
    ],
  },
  surge: {
    dur: 0.448, note: 'surging dash: a low push-off and two long gliding bounds with the staff levelled like a lance, robe streaming, braced skid at the end (damage on contact throughout)', from: M_STAND, as: [['Charge', 3.2, 1.433]],
    keys: [
      { t: 0.05, ease: 'out3', pelvis: [24, -30, 0], spine: [18, -10, 0], hip: [0, -0.26, 0.1], head: [14, 0, 0],
        aR: A([0.3, -0.5, 0.8], [0.05, -0.1, 0.99], [0, 0.1, 0.99]), aL: A([0.5, -0.5, -0.7], [0.4, -0.6, -0.7]),
        fL: { p: [0, 0, 0.32] }, fR: { p: [0.06, 0, -0.42], pitch: 40 } },
      { t: 0.13, ease: 'out', hip: [0, -0.12, 0.1], fL: { p: [0, 0.32, 0.3], pitch: 10, rel: 1 }, fR: { p: [0.06, 0.22, -0.5], pitch: 55, rel: 1 } },
      { t: 0.21, ease: 'in', hip: [0, -0.26, 0.08], fL: { p: [0, 0, 0.12], pitch: 0, rel: 0 }, fR: { p: [0.06, 0.25, -0.2], pitch: 40, rel: 1 } },
      { t: 0.29, ease: 'out', hip: [0, -0.12, 0.1], fR: { p: [0.06, 0.34, 0.3], pitch: 10, rel: 1 }, fL: { p: [0, 0.2, -0.5], pitch: 55, rel: 1 } },
      { t: 0.38, ease: 'in', hip: [0, -0.28, 0.18], fL: { p: [0, 0, 0.42], pitch: -8, yaw: 0, rel: 0 }, fR: { p: [0.06, 0, -0.4], pitch: 30, yaw: 30, rel: 0 } },
      { t: 0.448, ease: 'out', hip: [0, -0.26, 0.2] },
    ],
  },
  ward: {
    dur: 2.333, note: 'ward: drops into a wide low stance side-on, sweeps the staff across the front at a hard diagonal and drives the free palm out at face height, head down behind it; the ward pulses (held at 0.5s by the game); also the flinch when hurt', from: M_STAND, back: [1.9, 2.333], as: [['Block', 1]],
    keys: [
      { t: 0.08, ease: 'out3', hip: [0, -0.1, -0.04], pelvis: [0, 10, 0], spine: [-6, 14, 0], head: [0, 0, 0],
        aR: A([0.5, -0.4, 0.75], [0.2, 0.4, 0.9], [0.3, 0.9, 0.2]), aL: A([0.4, -0.7, -0.5], [0.1, 0.4, -0.9]) },
      { t: 0.18, ease: 'out3', hip: [0, -0.3, -0.06], pelvis: [8, -38, 0], spine: [12, -6, 4], head: [16, 0, 0],
        aR: A([0.15, -0.3, 0.94], [-0.55, 0.25, 0.8], [-0.72, 0.66, 0.2]), aL: A([0.1, 0.1, 1], [-0.05, 0.3, 0.95], [0, 0.95, -0.3]),
        fR: { p: [0.12, 0, -0.3], yaw: 50 }, fL: { p: [0.04, 0, 0.26] } },
      { t: 0.5, ease: 'out', hip: [0, -0.33, -0.07] }, { t: 1.2, hip: [0, -0.3, -0.06] }, { t: 1.9, hip: [0, -0.33, -0.07] },
    ],
  },
  dodge: {
    dur: 0.456, note: 'slide step: drops side-on and glides on the front foot, staff trailing level behind', from: M_STAND, back: [0.33, 0.456], as: [['Roll', 3, 1.367]],
    keys: [
      { t: 0.07, ease: 'out3', pelvis: [10, -50, 0], spine: [10, -20, -6], hip: [0, -0.3, 0.1], head: [6, 0, 0],
        aL: A([0.2, -0.6, 0.8], [-0.2, -0.5, 0.85]), aR: A([0.5, -0.7, -0.5], [0.4, -0.5, -0.75], [0.1, 0.15, -0.98]),
        fL: { p: [0.03, 0, 0.55], yaw: -10 }, fR: { p: [0.1, 0, -0.35], pitch: 30, yaw: 50 } },
      { t: 0.3, hip: [0, -0.36, 0.14] },
    ],
  },
  hit: {
    dur: 0.3, note: 'hit reaction: jolts back off the staff, free arm thrown up', from: M_STAND, back: [0.14, 0.3],
    keys: [
      { t: 0.06, ease: 'out4', pelvis: [-6, -20, 0], spine: [-16, -16, 6], head: [-12, 16, -6], hip: [0, -0.05, -0.1],
        aL: A([0.4, -0.5, 0.75], [-0.3, 0.7, 0.6]), aR: A([0.5, -0.8, 0.2], [0.3, -0.5, 0.8], [0.2, 0.9, -0.3]), fR: { p: [0.04, 0, -0.25] } },
    ],
  },
  death: {
    dur: 2.3, note: 'death: reels, sinks to his knees on the staff, then folds forward over it onto the ground (holds)', from: M_STAND, as: [['Kneel', 1.3, 3.833]],
    keys: [
      { t: 0.14, ease: 'out3', pelvis: [-10, 10, 0], spine: [-20, 10, 0], head: [-25, 0, 0], hip: [0, -0.04, -0.1],
        aR: A([0.7, -0.5, 0.3], [0.6, -0.2, 0.7], [0.2, 0.9, 0.3]), aL: A([0.7, -0.6, -0.2], [0.7, -0.4, 0.5]) },
      { t: 0.55, ease: 'io', hip: [0.03, -0.3, 0], pelvis: [6, 20, 4], spine: [16, 10, 6], head: [25, 10, 0],
        aR: A([0.3, -0.6, 0.75], [0, 0, 1], [0, 1, 0]), aL: A([0.3, -0.9, 0.2], [0.2, -0.9, 0.4]), fL: { p: [0.02, 0, 0] }, fR: { p: [0.04, 0, -0.06] } },
      { t: 0.95, ease: 'in', hip: [0.02, -0.52, 0.32], pelvis: [4, 15, 0], spine: [18, 5, 4], head: [35, 10, 0], fL: { pitch: 80 }, fR: { pitch: 80 },
        aR: A([0.3, -0.2, 0.93], [0, 0.4, 0.9], [0, 1, 0]) },
      { t: 1.3, hold: ['hip', 'pelvis', 'aR'], spine: [24, 5, 4], head: [60, 10, 0] },
      { t: 1.75, ease: 'in', hip: [0, -0.62, 0.22], pelvis: [55, 5, 0], spine: [45, 0, 6], head: [130, 20, 0],
        aR: A([0.3, -0.2, 0.93], [0.2, -0.4, 0.9], [0.3, 0.02, 0.95]), aL: A([0.5, -0.5, 0.7], [-0.2, -0.6, 0.8]) },
      { t: 1.9, ease: 'out', hip: [0, -0.64, 0.22], pelvis: [58, 5, 0] },
    ],
  },
};

// --- REAPER: two-handed scythe. The right hand is the grip (the weapon hangs from it); the left hand rides the shaft below it. ---
/** The left hand on the shaft, this far from the right hand (hip heights, negative = toward the butt). */
const ON = (on = -0.24): Arm => ({ u: [0.3, -0.8, 0.5], f: [-0.5, -0.2, 0.8], on });
/**
 * Both hands on the scythe: the right hand at `h` (arm lengths from the right shoulder), the shaft pointing along `w`
 * (toward the blade end), the blade itself toward `e`. c = 1 writes all three relative to the chest, so a swing can be
 * posed as "hands in front of the body" and the twist of the torso carries the blade round.
 */
const S2 = (h: V3, w: V3, e?: V3, c = 0, on?: number): { aR: Arm; aL: Arm } => ({ aR: { u: [0, -1, 0], f: [0, -1, 0], h, w, e, c }, aL: ON(on) });
const R_REST: Pose = {
  root: 0,
  hip: [0.05, -0.03, 0],
  pelvis: [-2, -10, -5],
  spine: [-4, 4, 6],
  head: [0, 4, -4],
  aR: A([0.25, -0.8, 0.55], [-0.15, 0.9, 0.4], [0.1, 0.72, -0.68], [0, -0.7, -0.7]),
  aL: A([0.35, -0.9, -0.15], [0.2, -0.75, 0.6]),
  fR: { p: [0.08, 0, 0.14], yaw: 30, pitch: 0, ko: 0, rel: 0 },
  fL: { p: [-0.04, 0, 0], yaw: 10, pitch: 0, ko: 0, rel: 0 },
};
const R_TRAIL = S2([0, -0.65, -0.5], [0.2, -0.3, -0.93], [0.3, 0.9, -0.3]); // scythe trailing low behind on the right
const R_COILED = S2([0.05, -0.75, 0.2], [0.99, 0.07, 0.13], [0, 0, 1], 1); // hands at the right hip, blade far round behind
const R_WRAPPED = S2([-0.85, -0.25, 0.35], [-0.94, 0.1, 0.34], [-0.34, 0, -0.94], 1); // swing finished: right arm across the chest, blade behind the left side

const REAPER: Record<string, Move> = {
  idle: {
    dur: 4.8, loop: true, note: 'scythe on the right shoulder, hip cocked: breathing, the weight swapping hips, the blade shrugged higher and rolled, a slow look over the left shoulder and back', from: R_REST, as: [['Idle', 1]],
    keys: [
      { t: 1.0, hip: [0.065, -0.05, 0], pelvis: [-2, -12, -7], spine: [-5, 5, 8] },
      { t: 2.0, hip: [0.04, -0.035, 0.01], pelvis: [-1, -8, -3], spine: [-3, 3, 4] },
      { t: 2.8, hip: [-0.02, -0.05, 0.02], pelvis: [-1, -4, 4], spine: [-4, 6, -3], fR: { p: [0.08, 0, 0.14], yaw: 30, pitch: 18 } },
      { t: 3.7, hip: [0.02, -0.04, 0.01], pelvis: [-2, -8, -2], spine: [-4, 5, 3], fR: { p: [0.08, 0, 0.14], yaw: 30, pitch: 0 } },
      { t: 1.3, aR: R_REST.aR },
      { t: 1.55, ease: 'out', aR: A([0.25, -0.74, 0.62], [-0.15, 0.96, 0.25], [0.12, 0.82, -0.56], [0, -0.55, -0.83]) },
      { t: 1.9, ease: 'io', aR: R_REST.aR },
      { t: 3.0, aR: R_REST.aR },
      { t: 3.3, ease: 'out3', aR: A([0.28, -0.78, 0.55], [-0.2, 0.92, 0.35], [0.15, 0.7, -0.7], [-0.3, -0.6, -0.75]) },
      { t: 3.8, ease: 'io', aR: R_REST.aR },
      { t: 0.8, aL: R_REST.aL },
      { t: 1.4, aL: A([0.4, -0.88, -0.1], [0.3, -0.8, 0.5]) },
      { t: 2.6, aL: A([0.3, -0.92, -0.2], [0.15, -0.7, 0.65]) },
      { t: 0.4, head: [0, 4, -4] },
      { t: 0.9, ease: 'out3', head: [-2, 32, -6] }, { t: 1.6, head: [0, 30, -5] },
      { t: 2.0, ease: 'io', head: [4, -6, 2] }, { t: 2.9, head: [6, -10, 4] },
      { t: 3.2, ease: 'out3', head: [-3, -30, 0] }, { t: 3.7, head: [-2, -26, 0] }, { t: 4.3, head: [0, 4, -4] },
    ],
  },
  walk: {
    dur: 0.95, loop: true, note: 'prowling walk, scythe on the shoulder, hips rolling (speed 1 = 2.4 m/s)', from: R_REST, as: [['Walk', 1]],
    keys: gait({ dur: 0.95, stride: strideFor(2.4, 0.95, 0.58), lift: 0.1, stance: 0.58, drop: 0.07, bounce: 0.02, sway: 0.04, twist: 10, width: -0.03, kick: 8, lean: [4, 4], off: -0.03 }, (ph) => {
      const c = Math.cos(2 * Math.PI * ph);
      return { head: [3, 0, 0], aR: R_REST.aR, aL: A([0.35, -0.9, -0.15 - 0.3 * c], [0.2, -0.85, 0.3 - 0.3 * c]) };
    }),
  },
  run: {
    dur: 0.62, loop: true, note: 'low sprint, bent far forward, long bounding strides, the scythe trailing behind with its blade just off the ground (speed 1 = 7 m/s)', from: R_REST, as: [['Run', 1]],
    keys: gait({ dur: 0.62, stride: strideFor(7, 0.62, 0.3), lift: 0.26, stance: 0.3, drop: 0.2, bounce: 0.045, sway: 0.015, twist: 10, width: -0.02, kick: 50, lean: [22, 18], off: -0.1 }, () => ({ head: [12, 0, 0], ...R_TRAIL })),
  },
  combo1: {
    dur: 0.607, hits: [0.22], note: 'combo 1: flat two-handed sweep at waist height, right to left, stepping in; ends wrapped round the left side', from: R_REST, back: [0.46, 0.607], as: [['Slash', 2.8, 1.7]],
    keys: [
      { t: 0.11, ease: 'out3', pelvis: [4, -45, 0], spine: [6, -40, -6], hip: [-0.02, -0.16, -0.08], head: [4, -6, 0], ...R_COILED, fL: { p: [0, 0.04, 0.1] }, fR: { p: [0.1, 0, -0.15], yaw: 40 } },
      { t: 0.22, ease: 'in3', pelvis: [8, 10, 0], spine: [10, 20, 4], hip: [0.02, -0.2, 0.12], head: [8, 0, 0],
        ...S2([-0.25, -0.55, 0.7], [0.5, -0.05, 0.87], [-0.87, 0, 0.5], 1), fL: { p: [0, 0, 0.36], yaw: 0 }, fR: { p: [0.1, 0, -0.2], pitch: 35 } },
      { t: 0.28, ease: 'out3', pelvis: [10, 35, 0], spine: [14, 45, 8], hip: [0.03, -0.22, 0.14], ...R_WRAPPED },
    ],
  },
  combo2: {
    dur: 0.607, hits: [0.22], note: 'combo 2: rising return cut from low on the left to high on the right, the body opening up', from: R_REST, back: [0.46, 0.607], as: [['Slash2', 2.8, 1.7]],
    keys: [
      { t: 0.11, ease: 'out3', pelvis: [12, 30, 0], spine: [18, 40, 8], hip: [0.03, -0.26, 0.05], head: [8, 6, 0],
        ...S2([-0.8, -0.5, 0.3], [-0.85, -0.4, 0.3], [0.3, 0.3, 0.9], 1), fL: { p: [0, 0, 0.2] }, fR: { p: [0.1, 0.04, 0] } },
      { t: 0.22, ease: 'in3', pelvis: [4, -10, 0], spine: [0, -15, -4], hip: [0, -0.12, 0.15], head: [4, 0, 0],
        ...S2([-0.3, -0.3, 0.8], [-0.4, 0.3, 0.87], [0.9, 0.3, 0.3], 1), fR: { p: [0.1, 0, 0.2], yaw: 20 }, fL: { pitch: 25 } },
      { t: 0.28, ease: 'out3', pelvis: [-2, -35, 0], spine: [-10, -45, -10], hip: [-0.02, -0.06, 0.12], head: [0, 0, 0],
        ...S2([0.45, 0.35, 0.6], [0.77, 0.57, 0.28], [0.3, -0.3, -0.9], 1) },
    ],
  },
  combo3: {
    dur: 0.72, hits: [0.26], note: 'combo 3: overhead reap, the blade coming down point-first into the ground ahead, then ripped back', from: R_REST, back: [0.58, 0.72], as: [['Slash3', 2.8, 2.016]],
    keys: [
      { t: 0.13, ease: 'out3', hip: [0, 0.02, -0.06], pelvis: [-8, -5, 0], spine: [-18, -5, 0], head: [0, 0, 0],
        ...S2([-0.3, 0.85, 0.15], [0, 0.8, -0.6], [0, 0.6, 0.8], 1), fL: { p: [0, 0.05, 0.15] } },
      { t: 0.26, ease: 'in3', hip: [0, -0.3, 0.15], pelvis: [22, 0, 0], spine: [34, 0, 0], head: [16, 0, 0],
        ...S2([-0.25, -0.25, 0.9], [0, -0.25, 0.97], [0, -1, -0.2]), fL: { p: [0, 0, 0.4] }, fR: { p: [0.1, 0, -0.3], pitch: 30 } },
      { t: 0.33, ease: 'out3', hip: [0, -0.36, 0.12], ...S2([-0.25, -0.55, 0.75], [0, -0.45, 0.9], [0, -0.9, -0.45]) },
      { t: 0.4, hold: ['hip', 'aR', 'aL', 'spine', 'pelvis'] },
      { t: 0.52, ease: 'io', hip: [0, -0.3, -0.06], spine: [20, 0, 0], pelvis: [14, 0, 0], ...S2([-0.2, -0.75, 0.35], [0, -0.3, 0.95], [0, -0.95, -0.3]) },
    ],
  },
  reap_spin: {
    dur: 0.795, hits: [0.34], note: 'reaping spin: coil, then a full turn on the left foot with the scythe at full reach skimming low, braced stop', from: R_REST, back: [0.7, 0.795], as: [['Spin', 2.6, 2.067]],
    keys: [
      { t: 0.14, ease: 'out3', pelvis: [10, -40, 0], spine: [12, -40, -6], hip: [-0.02, -0.26, -0.05], head: [8, -10, 0], ...R_COILED, fL: { p: [0.02, 0, 0.1], yaw: 0 }, fR: { p: [0.2, 0, -0.2], pitch: 20 } },
      { t: 0.16, root: 0 },
      { t: 0.33, ease: 'in', pelvis: [8, 10, 0], spine: [10, 16, 4], hip: [0.04, -0.24, 0], head: [8, 20, 0],
        ...S2([0, -0.6, 0.6], [0.9, -0.2, 0.4], [-0.4, 0, 0.9], 1), fL: { p: [-0.06, 0, 0], pitch: 35 }, fR: { p: [0.3, 0.06, -0.05], pitch: 20 } },
      { t: 0.5, ease: 'io', root: 360 },
      { t: 0.53, ease: 'out3', pelvis: [10, 30, 0], spine: [16, 40, 8], hip: [0.02, -0.3, 0.1], head: [8, 0, 0], ...R_WRAPPED,
        fL: { p: [0.06, 0, 0.3], pitch: 0, yaw: 5 }, fR: { p: [0.22, 0, -0.3], yaw: 35, pitch: 0 } },
      { t: 0.57, ease: 'out', root: 372 }, { t: 0.68, ease: 'io', root: 360 },
    ],
  },
  hook_pull: {
    dur: 0.7, hits: [0.2, 0.42], note: 'hook and pull: both hands wind the scythe back over the right shoulder, then a two-handed lunging throw drives the blade out at full reach past the target (bite 0.20), then she leans back and rips it home (pull 0.42)', from: R_REST, back: [0.56, 0.7],
    keys: [
      { t: 0.1, ease: 'out3', pelvis: [-4, -35, 0], spine: [-8, -28, -4], hip: [0, -0.12, -0.1], head: [4, 0, 0],
        ...S2([0.1, 0.35, -0.15], [0.2, 0.55, -0.8], [0, 0.7, 0.7], 1), fL: { p: [0, 0.05, 0.12] } },
      { t: 0.2, ease: 'in3', pelvis: [22, 22, 0], spine: [20, 26, 0], hip: [0, -0.3, 0.3], head: [12, 0, 0],
        ...S2([-0.2, -0.05, 0.95], [0.1, 0.05, 0.99], [0, -0.3, -0.95], 0, -0.3), fL: { p: [0, 0, 0.55] }, fR: { p: [0.1, 0, -0.35], pitch: 40 } },
      { t: 0.3, ease: 'out', ...S2([-0.2, -0.1, 0.97], [0.1, -0.05, 0.99], [0, -0.4, -0.9], 0, -0.3), hold: ['hip', 'pelvis', 'spine'] },
      { t: 0.42, ease: 'in3', pelvis: [-10, -22, 0], spine: [-16, -26, 0], hip: [0, -0.22, -0.16], head: [0, 0, 0],
        ...S2([-0.3, -0.6, 0.3], [0, 0.2, 0.98], [0, -0.6, -0.8], 0, -0.22), fL: { p: [0, 0, 0.32] }, fR: { p: [0.1, 0, -0.32], pitch: 0 } },
      { t: 0.48, ease: 'out', hip: [0, -0.24, -0.2], spine: [-18, -28, 0] },
    ],
  },
  leap_cleave: {
    dur: 0.95, hits: [0.5], note: 'leap and cleave: crouch, leap with the scythe laid back overhead, bury the blade in the ground on landing', from: R_REST, back: [0.76, 0.95],
    keys: [
      { t: 0.16, ease: 'out3', hip: [0, -0.36, -0.04], pelvis: [18, -20, 0], spine: [20, -15, 0], head: [0, 0, 0], ...S2([0.05, -0.7, -0.4], [0.3, -0.2, -0.93], [0, 1, 0]) },
      { t: 0.34, ease: 'out3', hip: [0, 0.8, 0.2], pelvis: [-14, 0, 0], spine: [-26, 0, 0], head: [10, 0, 0], ...S2([-0.3, 0.85, 0.15], [0, 0.8, -0.6], [0, 0.6, 0.8], 1),
        fL: { p: [0, 0.3, 0.3], pitch: 30, rel: 1 }, fR: { p: [0.05, 0.4, -0.3], pitch: 60, rel: 1 } },
      { t: 0.45, ease: 'in', hip: [0, 0.3, 0.3], pelvis: [10, 0, 0], spine: [0, 0, 0], ...S2([-0.3, 0.75, 0.5], [0, 0.95, 0.3], [0, -0.3, 0.95], 1) },
      { t: 0.5, ease: 'in3', hip: [0, -0.42, 0.3], pelvis: [26, 0, 0], spine: [38, 0, 0], head: [22, 0, 0], ...S2([-0.25, -0.5, 0.8], [0, -0.3, 0.95], [0, -0.95, -0.3]),
        fL: { p: [0.04, 0, 0.55], pitch: 0, rel: 0 }, fR: { p: [0.1, 0, 0], pitch: 45, rel: 0 } },
      { t: 0.57, ease: 'out', hip: [0, -0.48, 0.3] },
      { t: 0.76, hip: [0, -0.44, 0.28], head: [6, 0, 0] },
    ],
  },
  rush: {
    dur: 0.448, note: 'rush: a low push-off, two long bounding strides with the blade dragging behind, ending braced with the scythe swung round to the front (damage on contact throughout)', from: R_REST, as: [['Charge', 3.2, 1.433]],
    keys: [
      { t: 0.05, ease: 'out3', pelvis: [30, -20, 0], spine: [24, -14, 0], hip: [0, -0.32, 0.08], head: [16, 0, 0], ...R_TRAIL,
        fL: { p: [0, 0, 0.34] }, fR: { p: [0.1, 0, -0.42], pitch: 40 } },
      { t: 0.13, ease: 'out', hip: [0, -0.16, 0.1], fL: { p: [0, 0.34, 0.32], pitch: 10, rel: 1 }, fR: { p: [0.08, 0.22, -0.5], pitch: 55, rel: 1 } },
      { t: 0.21, ease: 'in', hip: [0, -0.32, 0.08], fL: { p: [0, 0, 0.12], pitch: 0, rel: 0 }, fR: { p: [0.08, 0.25, -0.2], pitch: 40, rel: 1 } },
      { t: 0.29, ease: 'out', hip: [0, -0.16, 0.1], fR: { p: [0.08, 0.36, 0.3], pitch: 10, rel: 1 }, fL: { p: [0, 0.2, -0.5], pitch: 55, rel: 1 } },
      { t: 0.31, hold: ['aR', 'aL', 'pelvis', 'spine'] },
      { t: 0.4, ease: 'in3', hip: [0, -0.32, 0.18], pelvis: [14, 15, 0], spine: [12, 20, 0], ...S2([-0.25, -0.55, 0.7], [0.3, -0.1, 0.95], [-0.95, 0, 0.3], 1),
        fL: { p: [0, 0, 0.44], pitch: -8, yaw: 0, rel: 0 }, fR: { p: [0.1, 0, -0.4], pitch: 30, yaw: 30, rel: 0 } },
      { t: 0.448, ease: 'out', hip: [0, -0.3, 0.2] },
    ],
  },
  howl: {
    dur: 1.0, hits: [0.42], note: 'howl: gathers low (head down, scythe pulled in, still tightening) until 0.32, then at 0.42 throws the scythe straight up one-handed, chest out, head back, and holds the cry with the body still rising and shaking; the game hands over to Idle around 0.72', from: R_REST, back: [0.8, 1.0], as: [['WarCry', 2, 2.0]],
    keys: [
      { t: 0.12, ease: 'out3', pelvis: [14, -10, 0], spine: [24, -5, 0], hip: [0, -0.2, 0], head: [25, 0, 0], aR: A([0.3, -0.8, 0.5], [-0.3, 0.3, 0.9], [0, 0.9, -0.4]), aL: A([0.3, -0.8, 0.4], [-0.4, 0.2, 0.9]) },
      { t: 0.33, ease: 'io', pelvis: [19, -12, 0], spine: [31, -6, 2], hip: [0, -0.28, -0.02], head: [36, 0, 0], aR: A([0.25, -0.85, 0.45], [-0.4, 0.25, 0.88], [0, 0.92, -0.38]), aL: A([0.25, -0.85, 0.42], [-0.5, 0.15, 0.85]) },
      { t: 0.42, ease: 'out4', pelvis: [-6, 10, 0], spine: [-18, 8, 0], hip: [0, -0.08, 0.03], head: [-28, 0, 0],
        aR: A([0.35, 0.9, 0.2], [0.15, 0.98, 0.05], [0, 1, -0.08], [-0.3, 0, 0.95]), aL: A([0.8, -0.45, -0.4], [0.8, -0.4, 0.2]),
        fL: { p: [0.1, 0, -0.1], yaw: 20 }, fR: { p: [0.14, 0, 0.14], yaw: 25 } },
      { t: 0.51, spine: [-23, 11, -2], head: [-34, 4, 0], hip: [0, -0.06, 0.03] },
      { t: 0.6, spine: [-17, 5, 2], head: [-29, -4, 0] },
      { t: 0.7, spine: [-24, 10, -1], head: [-36, 2, 0], aR: A([0.3, 0.94, 0.15], [0.1, 0.99, 0.05], [0, 1, -0.05], [-0.3, 0, 0.95]), aL: A([0.85, -0.35, -0.45], [0.85, -0.3, 0.2]) },
      { t: 0.8, spine: [-19, 8, 0], head: [-28, 0, 0], hold: ['pelvis', 'hip', 'aR', 'aL', 'fL', 'fR'] },
    ],
  },
  guard: {
    dur: 2.333, note: 'guard: the shaft snaps ACROSS the front of the body, level, both hands shoulder-width apart, blade up at the right; low wide stance (held at 0.5s by the game); also the flinch when hurt', from: R_REST, back: [1.9, 2.333], as: [['Block', 1]],
    keys: [
      { t: 0.16, ease: 'out3', hip: [0, -0.26, -0.05], pelvis: [8, -12, 0], spine: [12, 4, 0], head: [12, 0, 0],
        ...S2([-0.05, -0.18, 0.82], [0.97, 0.22, -0.05], [0, 1, 0.1], 0, -0.5), fR: { p: [0.14, 0, -0.22], yaw: 40 }, fL: { p: [0.04, 0, 0.24], yaw: 10 } },
      { t: 0.5, ease: 'out', hip: [0, -0.28, -0.06] }, { t: 1.2, hip: [0, -0.26, -0.05] }, { t: 1.9, hip: [0, -0.28, -0.06] },
    ],
  },
  dodge: {
    dur: 0.456, note: 'dodge: a low skimming dash, no spin: she drops almost to the ground, scythe pulled in tight, feet skidding wide, and comes up already turning back to the enemy (works whichever way the game moves her)', from: R_REST, back: [0.34, 0.456], as: [['Roll', 3, 1.367]],
    keys: [
      { t: 0.06, ease: 'out3', hip: [0, -0.42, 0.02], pelvis: [24, -18, 6], spine: [28, -10, 4], head: [18, 0, 0],
        aR: A([0.3, -0.75, 0.55], [-0.45, 0.55, 0.7], [-0.15, 0.85, -0.5], [0, -0.7, -0.7]), aL: A([0.3, -0.7, 0.6], [-0.6, 0.3, 0.7]),
        fL: { p: [-0.02, 0, 0.3], pitch: 0, yaw: 0 }, fR: { p: [0.26, 0, -0.26], pitch: 30, yaw: 45 } },
      { t: 0.2, ease: 'io', hip: [0.02, -0.46, 0.04], pelvis: [22, -14, 8], spine: [26, -6, 6], fR: { p: [0.3, 0.04, -0.3] } },
      { t: 0.32, ease: 'out', hip: [0.03, -0.22, 0], pelvis: [8, -12, 0], spine: [10, 0, 4], head: [6, 0, 0], fL: { p: [-0.04, 0, 0.16] }, fR: { p: [0.14, 0, -0.06], pitch: 0 } },
    ],
  },
  hit: {
    dur: 0.3, note: 'hit reaction: knocked off the shoulder-carry, the scythe jolting forward', from: R_REST, back: [0.14, 0.3],
    keys: [
      { t: 0.06, ease: 'out4', pelvis: [-8, 20, 0], spine: [-16, 16, -6], head: [-14, -14, 6], hip: [0, -0.06, -0.1],
        aR: A([0.4, -0.7, 0.6], [0.1, 0.5, 0.85], [0.2, 0.9, 0.3], [0, -0.3, -0.95]), aL: A([0.6, -0.7, -0.3], [0.5, -0.5, 0.6]), fL: { p: [-0.04, 0, -0.2] } },
    ],
  },
  death: {
    dur: 2.3, note: 'death: jolted upright and back, a reeling half step, the knees go, she catches herself on the scythe for a beat, then it slides out and she pitches forward onto her side, the scythe arm flung out (holds)', from: R_REST, as: [['Kneel', 1.3, 3.833]],
    keys: [
      { t: 0.12, ease: 'out4', pelvis: [-14, -18, 0], spine: [-24, -14, -6], head: [-35, 10, 0], hip: [0, -0.02, -0.12],
        aR: A([0.7, -0.4, 0.4], [0.5, 0.3, 0.8], [0.3, 0.9, 0.2], [0, -0.2, -0.98]), aL: A([0.8, -0.4, -0.3], [0.8, -0.2, 0.5]), fR: { p: [0.1, 0, -0.12] } },
      { t: 0.45, ease: 'io', hip: [0.02, -0.28, -0.04], pelvis: [8, -10, 4], spine: [18, -6, 6], head: [25, 0, 0],
        aR: A([0.35, -0.6, 0.7], [0.15, -0.3, 0.94], [0.1, 0.5, 0.86], [0, -0.86, 0.5]), aL: A([0.3, -0.9, 0.2], [0.2, -0.9, 0.4]), fL: { p: [0, 0, 0.05] }, fR: { p: [0.08, 0, -0.08] } },
      { t: 0.8, ease: 'in', hip: [0, -0.54, 0.3], pelvis: [6, -4, 4], spine: [16, 0, 6], head: [32, 0, 0], fL: { pitch: 80 }, fR: { pitch: 80 },
        aR: A([0.3, -0.3, 0.9], [0.1, 0.2, 0.97], [0.05, 0.4, 0.9], [0, -0.9, 0.4]) },
      { t: 1.15, hold: ['hip', 'pelvis', 'aR', 'aL'], spine: [20, 0, 8], head: [45, 6, 0] },
      { t: 1.55, ease: 'in', hip: [0.05, -0.72, 0.42], pelvis: [70, -10, 22], spine: [30, -8, 14], head: [70, -30, 30],
        aR: A([0.9, -0.2, 0.4], [0.9, -0.1, 0.4], [0.7, -0.2, 0.7], [0, -1, 0]), aL: A([0.4, -0.7, 0.6], [-0.1, -0.7, 0.7]) },
      { t: 1.7, ease: 'out', hip: [0.06, -0.74, 0.44], pelvis: [74, -10, 24] },
      { t: 1.9, ease: 'io', spine: [32, -8, 16], head: [75, -34, 32] },
    ],
  },
};

const MOVES: Record<HeroKind, Record<string, Move>> = { warrior: WARRIOR, mage: MAGE, reaper: REAPER };

function timing(set: Record<string, Move>): Record<string, MoveTiming> {
  const out: Record<string, MoveTiming> = {};
  for (const [name, m] of Object.entries(set)) {
    out[name] = { duration: m.dur, hits: m.hits ?? [], loop: !!m.loop, speed: 1, note: m.note };
    for (const [alias, speed, len] of m.as ?? []) {
      const r = (x: number) => Math.round(x * 1000) / 1000;
      out[alias] = { duration: r(len ?? m.dur * speed), hits: (m.hits ?? []).map((h) => r(h * speed)), loop: !!m.loop, speed, note: m.note };
    }
  }
  return out;
}
/**
 * Every clip heroMoves() makes, per class: length, the moments damage should land, whether it loops, what it shows.
 * Lower-case names run in real time (speed 1). Capitalised names are the ones the game already plays (Idle, Run, Slash...);
 * they are stretched to the old clips' time scale, so `speed` is the rate the game plays them at.
 */
export const MOVE_TIMING: Record<HeroKind, Record<string, MoveTiming>> = { warrior: timing(WARRIOR), mage: timing(MAGE), reaper: timing(REAPER) };

/** Build this class's clips for the model under `inner` (in its rest pose, as loadAi hands it to `moves`). */
export function heroMoves(kind: HeroKind, inner: THREE.Object3D): Map<string, THREE.AnimationClip> {
  const out = new Map<string, THREE.AnimationClip>();
  const rig = measure(inner);
  if (!rig) return out; // not the hero skeleton: keep the borrowed clips
  for (const [name, m] of Object.entries(MOVES[kind])) {
    out.set(name, bake(rig, name, m, 1, m.dur));
    for (const [alias, speed, len] of m.as ?? []) out.set(alias, bake(rig, alias, m, speed, len ?? m.dur * speed));
  }
  return out;
}
