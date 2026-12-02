// The rust-knight hero's hands. The model was generated with flat, open hands and has no finger bones, and the
// borrowed knight animations swing the wrist as if it held a sword, which left the open hands sticking out sideways.
// closeFists() reshapes the hand geometry once, in the rest pose, into closed gauntlet fists that are turned to suit
// those animations, and adds two grip sockets for held gear.
import * as THREE from 'three';

type Side = 'Left' | 'Right';

/**
 * How the fist is built. Lengths are in game units for the 2.45 tall hero (they scale with the model).
 * Hand space: s runs from the wrist along the fingers, t toward the thumb, n out of the palm.
 */
export const HAND_TUNE = {
  size: 0.97, // the gauntlets come out a little large
  palmLen: 0.82, // squeeze the palm along its length
  thick: 0.78, // and through its thickness
  knuckle: 0.15, // where the fingers start (before any scaling)
  fingerLen: 0.72, // shorten the fingers
  fingerThick: 0.8,
  fingerGather: 0.86, // pull the splayed fingers together
  joints: [[0, 88], [0.04, 92], [0.076, 55]] as [number, number][], // distance past the knuckle, bend in degrees
  jointBlend: 0.011, // half-width of each bend
  pivot: 0.026, // bends hinge on a line this far to the palm side
  thumbFrom: 0.058, thumbTo: 0.08, // t range over which the thumb takes over from the palm
  thumbFold: 78, // swing the thumb across the front of the fist
  thumbCurl: 35,
  thumbLen: 0.85,
  // The knight's clips define, in the rest pose, the direction a held blade points (world +Z) and roughly where the
  // forearm comes from. `turn` is the angle of the fingers around the blade axis (0 = straight down, toward +X positive)
  // and `lean` is how far the fist is pushed toward the thumb side so the wrist looks cocked, as in a sword grip.
  turn: { Right: 25, Left: -50 } as Record<Side, number>,
  lean: { Right: 0.045, Left: 0.02 } as Record<Side, number>,
  grip: [0.118, 0.0, 0.034] as [number, number, number], // (s, t, n) of the centre of the closed fist, after scaling
};

const smooth = (a: number, b: number, x: number) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };
const DEG = Math.PI / 180;

/** Plain, editable copy of a (possibly packed, interleaved) vertex attribute. */
function unpack(g: THREE.BufferGeometry, key: string) {
  const at = g.getAttribute(key);
  const f = new Float32Array(at.count * 3);
  for (let i = 0; i < at.count; i++) { f[i * 3] = at.getX(i); f[i * 3 + 1] = at.getY(i); f[i * 3 + 2] = at.getZ(i); }
  const out = new THREE.BufferAttribute(f, 3);
  g.setAttribute(key, out);
  return out;
}

/** Reshape both hands of a freshly loaded hero (rest pose). Adds empty Object3Ds named 'gripR' and 'gripL' under the hand bones. */
export function closeFists(inner: THREE.Object3D): void {
  const C = HAND_TUNE;
  inner.updateMatrixWorld(true);
  const meshes: THREE.SkinnedMesh[] = [];
  inner.traverse((ob) => { if ((ob as THREE.SkinnedMesh).isSkinnedMesh) meshes.push(ob as THREE.SkinnedMesh); });

  for (const side of ['Right', 'Left'] as Side[]) {
    const bone = inner.getObjectByName(`${side}Hand`) as THREE.Bone | undefined;
    if (!bone || bone.getObjectByName(side === 'Right' ? 'gripR' : 'gripL')) continue;
    const O = new THREE.Vector3().setFromMatrixPosition(bone.matrixWorld);
    const elbow = inner.getObjectByName(`${side}ForeArm`);
    const k = elbow ? O.distanceTo(new THREE.Vector3().setFromMatrixPosition(elbow.matrixWorld)) / 0.329 : 1; // model scale (1 for the 2.45 tall hero)

    // ---- gather the hand's vertices (rest-pose world positions and how much they belong to the hand bone)
    type V = { sm: THREE.SkinnedMesh; i: number; w: number; q: THREE.Vector3 };
    const verts: V[] = [];
    const toRaw = new Map<THREE.SkinnedMesh, THREE.Matrix4>();
    const bones = new Map<THREE.SkinnedMesh, number>();
    for (const sm of meshes) {
      const bi = sm.skeleton.bones.indexOf(bone);
      const g = sm.geometry, si = g.getAttribute('skinIndex'), sw = g.getAttribute('skinWeight');
      if (bi < 0 || !si || !sw) continue;
      // in the rest pose every bone moves a vertex the same way: world = A × stored position
      sm.skeleton.update();
      const A = new THREE.Matrix4().fromArray(sm.skeleton.boneMatrices, bi * 16).multiply(sm.bindMatrix).premultiply(sm.bindMatrixInverse).premultiply(sm.matrixWorld);
      toRaw.set(sm, A.clone().invert());
      const pos = g.getAttribute('position');
      const p = new THREE.Vector3();
      for (let i = 0; i < pos.count; i++) {
        let w = 0;
        for (let c = 0; c < 4; c++) if (si.getComponent(i, c) === bi) w += sw.getComponent(i, c);
        if (w < 0.004) continue;
        p.fromBufferAttribute(pos, i).applyMatrix4(A);
        verts.push({ sm, i, w: Math.min(1, w), q: p.clone().sub(O) });
      }
      bones.set(sm, bi);
    }
    const solid = verts.filter((v) => v.w > 0.9);
    if (solid.length < 20) continue;

    // ---- the open hand's own axes: F along the fingers, T toward the thumb, N out of the palm
    const far = [...solid].sort((a, b) => b.q.lengthSq() - a.q.lengthSq()).slice(0, Math.ceil(solid.length * 0.15));
    const F = far.reduce((s, v) => s.add(v.q), new THREE.Vector3()).normalize();
    const a = new THREE.Vector3(0, 0, 1).addScaledVector(F, -F.z).normalize(), b = new THREE.Vector3().crossVectors(F, a);
    let ma = 0, mb = 0;
    for (const v of solid) { ma += v.q.dot(a); mb += v.q.dot(b); }
    ma /= solid.length; mb /= solid.length;
    let caa = 0, cab = 0, cbb = 0;
    for (const v of solid) { const x = v.q.dot(a) - ma, y = v.q.dot(b) - mb; caa += x * x; cab += x * y; cbb += y * y; }
    const th = 0.5 * Math.atan2(2 * cab, caa - cbb); // the wide direction of the flat hand
    const T = a.clone().multiplyScalar(Math.cos(th)).addScaledVector(b, Math.sin(th)).normalize();
    let lo = 0, hi = 0;
    for (const v of solid) { const t = v.q.dot(T); lo = Math.min(lo, t); hi = Math.max(hi, t); }
    if (-lo > hi) T.negate(); // the thumb sticks out further than the little finger's edge
    const N = side === 'Right' ? new THREE.Vector3().crossVectors(T, F) : new THREE.Vector3().crossVectors(F, T);

    // ---- where the closed fist should sit so the borrowed animations look right
    const turn = C.turn[side] * DEG;
    const Tg = new THREE.Vector3(0, 0, 1);
    const Fg = new THREE.Vector3(Math.sin(turn), -Math.cos(turn), 0);
    const Ng = side === 'Right' ? new THREE.Vector3().crossVectors(Tg, Fg) : new THREE.Vector3().crossVectors(Fg, Tg);
    const from = new THREE.Matrix4().makeBasis(F, T, N), to = new THREE.Matrix4().makeBasis(Fg, Tg, Ng);
    const R = new THREE.Quaternion().setFromRotationMatrix(to.multiply(from.transpose()));
    const ident = new THREE.Quaternion();

    // ---- bend every vertex
    const sK = C.knuckle * k, hw = C.jointBlend * k, piv = C.pivot * k;
    const out = new THREE.Vector3(), rq = new THREE.Quaternion();
    const moved = new Map<THREE.SkinnedMesh, Map<number, THREE.Vector3>>();
    for (const v of verts) {
      let s = v.q.dot(F), t = v.q.dot(T), n = v.q.dot(N);
      if (v.w < 1 && s > 0.05 * k) {
        // a few finger and palm vertices were left partly on the forearm, which tears them off when the wrist turns
        const si = v.sm.geometry.getAttribute('skinIndex'), sw = v.sm.geometry.getAttribute('skinWeight');
        si.setXYZW(v.i, bones.get(v.sm)!, 0, 0, 0); sw.setXYZW(v.i, 1, 0, 0, 0);
        si.needsUpdate = true; sw.needsUpdate = true;
        v.w = 1;
      }
      const thumb = smooth(C.thumbFrom * k, C.thumbTo * k, t) * smooth(0.05 * k, 0.085 * k, s);
      const u0 = (s - sK) * (1 - thumb); // distance past the knuckles (fingers only)
      // palm proportions
      if (thumb > 0) {
        // the thumb: shorten, swing it over the front of the fist about a line along the hand, then hook the tip
        const t0 = C.thumbFrom * k, dt = (t - t0) * (1 - thumb + thumb * C.thumbLen);
        const fold = C.thumbFold * DEG * thumb;
        const tt = t0 + dt * Math.cos(fold) - n * Math.sin(fold), nn = dt * Math.sin(fold) + n * Math.cos(fold);
        t = tt; n = nn;
        const curl = C.thumbCurl * DEG * thumb * smooth(0.01 * k, 0.05 * k, dt);
        const s0 = 0.12 * k, ds = s - s0, dn = n - 0.03 * k;
        s = s0 + ds * Math.cos(curl) + dn * Math.sin(curl); n = 0.03 * k - ds * Math.sin(curl) + dn * Math.cos(curl);
      }
      if (u0 > -hw) {
        const u = u0 * C.fingerLen;
        const fin = smooth(-hw, hw, u0);
        n *= 1 - fin * (1 - C.fingerThick);
        t *= 1 - smooth(0, 0.05 * k, u0) * (1 - C.fingerGather);
        s = sK + (u0 > 0 ? u : u0);
        for (let j = C.joints.length - 1; j >= 0; j--) { // fingertip first
          const uj = C.joints[j][0] * k, ang = C.joints[j][1] * DEG * smooth(uj - hw, uj + hw, u);
          if (ang <= 0) continue;
          const ds = s - (sK + uj), dn = n - piv, c = Math.cos(ang), sn = Math.sin(ang);
          s = sK + uj + ds * c - dn * sn; n = piv + ds * sn + dn * c;
        }
      }
      s = (s - sK) + sK * C.palmLen; // the palm shortens toward the wrist; the fingers ride along
      if (s < sK * C.palmLen) s = (s + sK * (1 - C.palmLen)) * C.palmLen;
      n *= C.thick;
      const sc = C.size;
      // cock the wrist: slide the body of the fist toward the thumb side
      const lean = C.lean[side] * k * smooth(0, 0.08 * k, v.q.dot(F));
      out.set(0, 0, 0).addScaledVector(F, s * sc).addScaledVector(T, t * sc + lean).addScaledVector(N, n * sc);
      // cuff vertices shared with the forearm only go part of the way round
      rq.copy(ident).slerp(R, v.w);
      out.applyQuaternion(rq);
      if (v.w < 1) out.lerp(v.q.clone().applyQuaternion(rq), 1 - v.w);
      let m = moved.get(v.sm);
      if (!m) moved.set(v.sm, (m = new Map()));
      m.set(v.i, out.clone().add(O));
    }

    // ---- write the new positions and smooth normals back
    for (const [sm, m] of moved) {
      const g = sm.geometry;
      if (!g.userData.fistEdit) { // meshes share nothing yet: this copy belongs to this hero
        unpack(g, 'position');
        if (g.getAttribute('normal')) unpack(g, 'normal');
        g.userData.fistEdit = true;
      }
      const pos = g.getAttribute('position') as THREE.BufferAttribute, nor = g.getAttribute('normal') as THREE.BufferAttribute | undefined;
      const inv = toRaw.get(sm)!;
      const p = new THREE.Vector3();
      for (const [i, wp] of m) { p.copy(wp).applyMatrix4(inv); pos.setXYZ(i, p.x, p.y, p.z); }
      pos.needsUpdate = true;
      if (nor && g.index) {
        const key = (i: number) => `${Math.round(pos.getX(i) * 2e4)},${Math.round(pos.getY(i) * 2e4)},${Math.round(pos.getZ(i) * 2e4)}`;
        const acc = new Map<string, THREE.Vector3>();
        const ix = g.index, pa = new THREE.Vector3(), pb = new THREE.Vector3(), pc = new THREE.Vector3(), fn = new THREE.Vector3();
        for (let f = 0; f < ix.count; f += 3) {
          const ia = ix.getX(f), ib = ix.getX(f + 1), ic = ix.getX(f + 2);
          if (!m.has(ia) && !m.has(ib) && !m.has(ic)) continue;
          pa.fromBufferAttribute(pos, ia); pb.fromBufferAttribute(pos, ib); pc.fromBufferAttribute(pos, ic);
          fn.subVectors(pb, pa).cross(pc.sub(pa)); // length = twice the area, so big faces count for more
          for (const i of [ia, ib, ic]) {
            if (!m.has(i)) continue;
            const kk = key(i);
            const s = acc.get(kk);
            if (s) s.add(fn); else acc.set(kk, fn.clone());
          }
        }
        for (const i of m.keys()) {
          const s = acc.get(key(i));
          if (!s || s.lengthSq() === 0) continue;
          fn.copy(s).normalize();
          nor.setXYZ(i, fn.x, fn.y, fn.z);
        }
        nor.needsUpdate = true;
      }
      g.computeBoundingSphere();
      g.computeBoundingBox();
    }

    // ---- the grip socket: +Y is the way a held blade points (out of the thumb side), +Z points out of the back of the hand
    const socket = new THREE.Object3D();
    socket.name = side === 'Right' ? 'gripR' : 'gripL';
    const gc = new THREE.Vector3().addScaledVector(Fg, C.grip[0] * k * C.size).addScaledVector(Tg, (C.grip[1] + C.lean[side]) * k).addScaledVector(Ng, C.grip[2] * k * C.size).add(O);
    const basis = new THREE.Matrix4().makeBasis(new THREE.Vector3().crossVectors(Tg, Ng.clone().negate()), Tg, Ng.clone().negate());
    const world = new THREE.Matrix4().compose(gc, new THREE.Quaternion().setFromRotationMatrix(basis), new THREE.Vector3(1, 1, 1));
    new THREE.Matrix4().copy(bone.matrixWorld).invert().multiply(world).decompose(socket.position, socket.quaternion, socket.scale);
    bone.add(socket);
    socket.updateMatrixWorld(true);
  }
}
