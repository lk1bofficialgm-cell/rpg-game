// Grip sockets for heroes whose hands are already modelled as closed fists (the mage, the scythe fighter).
// herohands.ts reshapes the warrior's open hands and adds his sockets; these models need no reshaping, so this
// only MEASURES each fist in the rest pose and adds the same two sockets under the hand bones:
//   'gripR' / 'gripL':  +Y = the way a held shaft points (out of the thumb side of the fist),
//                       +Z = out of the back of the hand,  origin = the middle of the tunnel the fingers make.
// Children of a socket are in hero units (the socket cancels the bone's own scale), as with the warrior.
// Also here: the cheap per-armour-tier look of these two models (their painted accents glow stronger).
import * as THREE from 'three';

/** Fine tuning, as fractions of the measured fist (exposed on the debug hook). */
export const GRIP_TUNE = {
  /** along the forearm line, 0 = wrist, 1 = knuckles */
  along: 0.56,
  /** toward the palm from the middle of the fist, as a share of its thickness */
  palm: 0.08,
  /** along the shaft, as a share of the fist's width (positive = toward the thumb) */
  shaft: 0,
};

const wpos = (o: THREE.Object3D) => o.getWorldPosition(new THREE.Vector3());

/** Add 'gripR' and 'gripL' to a hero in its rest pose (as loadAi hands it to `post`). Safe to call twice. */
export function addGrips(inner: THREE.Object3D): void {
  const top = inner.parent ?? inner;
  top.updateMatrixWorld(true);
  const fwd = new THREE.Vector3(0, 0, 1).transformDirection(top.matrixWorld);
  for (const side of ['Right', 'Left'] as const) {
    const name = side === 'Right' ? 'gripR' : 'gripL';
    const hand = inner.getObjectByName(`${side}Hand`), fore = inner.getObjectByName(`${side}ForeArm`);
    if (!hand || !fore || hand.getObjectByName(name)) continue;
    const O = wpos(hand), F = O.clone().sub(wpos(fore)).normalize();
    // the fist: every vertex that mostly follows the hand bone, in the rest pose
    const pts: THREE.Vector3[] = [];
    inner.traverse((ob) => {
      const sm = ob as THREE.SkinnedMesh;
      if (!sm.isSkinnedMesh) return;
      const bi = sm.skeleton.bones.indexOf(hand as THREE.Bone);
      const si = sm.geometry.getAttribute('skinIndex'), sw = sm.geometry.getAttribute('skinWeight');
      if (bi < 0 || !si || !sw) return;
      const p = new THREE.Vector3();
      for (let i = 0; i < si.count; i++) {
        let w = 0;
        for (let k = 0; k < 4; k++) if (si.getComponent(i, k) === bi) w += sw.getComponent(i, k);
        if (w < 0.6) continue;
        sm.getVertexPosition(i, p).applyMatrix4(sm.matrixWorld);
        pts.push(p.clone().sub(O));
      }
    });
    // the shaft runs across the knuckles: forward in the rest pose, squared up against the forearm
    const T = fwd.clone().addScaledVector(F, -fwd.dot(F));
    if (T.lengthSq() < 0.05) T.set(0, 1, 0).addScaledVector(F, -F.y); // arm pointing straight ahead: thumbs up
    T.normalize();
    if (pts.length > 12) {
      // if the fist is clearly longer one way across the forearm, trust the shape (the knuckle line) over the guess
      const A = T.clone(), Bv = new THREE.Vector3().crossVectors(F, T);
      let ca = 0, cb = 0, cab = 0, ma = 0, mb = 0;
      for (const q of pts) { ma += q.dot(A); mb += q.dot(Bv); }
      ma /= pts.length; mb /= pts.length;
      for (const q of pts) { const a = q.dot(A) - ma, b = q.dot(Bv) - mb; ca += a * a; cb += b * b; cab += a * b; }
      const th = 0.5 * Math.atan2(2 * cab, ca - cb);
      if (Math.abs(th) < 0.5) T.copy(A.multiplyScalar(Math.cos(th)).addScaledVector(Bv, Math.sin(th))).normalize();
    }
    const N = side === 'Right' ? new THREE.Vector3().crossVectors(T, F) : new THREE.Vector3().crossVectors(F, T); // palm side
    // the fist's box along the forearm (s), the shaft (t) and the palm normal (n)
    let s1 = 0, t0 = 0, t1 = 0, n0 = 0, n1 = 0;
    const len = O.distanceTo(wpos(fore));
    if (pts.length > 12) {
      s1 = -1e9; t0 = n0 = 1e9; t1 = n1 = -1e9;
      for (const q of pts) {
        const s = q.dot(F);
        if (s < 0) continue;
        const t = q.dot(T), n = q.dot(N);
        s1 = Math.max(s1, s); t0 = Math.min(t0, t); t1 = Math.max(t1, t); n0 = Math.min(n0, n); n1 = Math.max(n1, n);
      }
    }
    if (s1 <= 0) { s1 = len * 0.45; t0 = -len * 0.16; t1 = len * 0.16; n0 = -len * 0.13; n1 = len * 0.13; }
    const C = GRIP_TUNE;
    const centre = O.clone()
      .addScaledVector(F, s1 * C.along)
      .addScaledVector(T, (t0 + t1) / 2 + (t1 - t0) * C.shaft)
      .addScaledVector(N, (n0 + n1) / 2 + (n1 - n0) * C.palm);
    const back = N.clone().negate();
    const basis = new THREE.Matrix4().makeBasis(new THREE.Vector3().crossVectors(T, back), T, back);
    const world = new THREE.Matrix4().compose(centre, new THREE.Quaternion().setFromRotationMatrix(basis), new THREE.Vector3(1, 1, 1));
    const socket = new THREE.Object3D();
    socket.name = name;
    // world → the hero's own space (the wrapper sits at the origin here) → the hand bone
    const toHero = new THREE.Matrix4().copy(top.matrixWorld).invert().multiply(world);
    const handInHero = new THREE.Matrix4().copy(top.matrixWorld).invert().multiply(hand.matrixWorld);
    handInHero.invert().multiply(toHero).decompose(socket.position, socket.quaternion, socket.scale);
    socket.userData.fist = { length: s1, width: t1 - t0, thick: n1 - n0, verts: pts.length };
    hand.add(socket);
    socket.updateMatrixWorld(true);
  }
}

/**
 * Armour tiers for the mage and the scythe fighter. The warrior's plate is repainted per tier (herotiers.ts); these two
 * keep their paint, and the accents already painted on them (the mage's ember-orange runes, her cold-teal lantern and
 * stitching) glow stronger with each tier. Tier 0 changes nothing.
 */
export function accentTier(inner: THREE.Object3D, accent: 'none' | 'ember' | 'teal', tier: number): void {
  const k = [0, 0.9, 1.9, 3.2][Math.max(0, Math.min(3, tier))];
  if (!k || accent === 'none') return;
  const done = new Map<THREE.Texture, THREE.Texture>();
  inner.traverse((ob) => {
    const m = ob as THREE.Mesh;
    if (!m.isMesh) return;
    const mt = m.material as THREE.MeshStandardMaterial;
    const map = mt.map;
    const img = map?.image as (CanvasImageSource & { width: number; height: number }) | undefined;
    if (!map || !img || !img.width) return;
    let e = done.get(map);
    if (!e) {
      const cv = document.createElement('canvas');
      cv.width = img.width; cv.height = img.height;
      const g = cv.getContext('2d', { willReadFrequently: true });
      if (!g) return;
      g.drawImage(img, 0, 0);
      const d = g.getImageData(0, 0, cv.width, cv.height), px = d.data;
      for (let i = 0; i < px.length; i += 4) {
        const r = px[i] / 255, gr = px[i + 1] / 255, b = px[i + 2] / 255;
        // how much this texel belongs to the painted accent
        const hot = accent === 'ember'
          ? Math.min(1, Math.max(0, (r - 0.42) * 4)) * Math.min(1, Math.max(0, (r - b * 1.8) * 4)) * Math.min(1, Math.max(0, (r - gr * 1.22) * 6))
          : Math.min(1, Math.max(0, (Math.min(gr, b) - r - 0.04) * 10)) * Math.min(1, Math.max(0, (gr + b - 0.5) * 3));
        const add = hot * k;
        const c = accent === 'ember' ? [1, 0.45, 0.1] : [0.4, 0.95, 0.85];
        // the emissive map carries the paint at half strength so the accents have headroom to go over-bright
        px[i] = Math.min(255, (r * 0.5 + c[0] * add * 0.5) * 255);
        px[i + 1] = Math.min(255, (gr * 0.5 + c[1] * add * 0.5) * 255);
        px[i + 2] = Math.min(255, (b * 0.5 + c[2] * add * 0.5) * 255);
      }
      g.putImageData(d, 0, 0);
      e = new THREE.CanvasTexture(cv);
      e.flipY = map.flipY; e.colorSpace = map.colorSpace; e.wrapS = map.wrapS; e.wrapT = map.wrapT;
      e.magFilter = THREE.NearestFilter; e.minFilter = map.minFilter;
      e.channel = map.channel;
      done.set(map, e);
    }
    mt.emissiveMap = e;
    mt.emissive.multiplyScalar(2); // the map is at half strength
  });
}
