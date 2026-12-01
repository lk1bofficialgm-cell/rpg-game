// @ts-nocheck
// Malgrath, Orc Warlord: a boss colossus that drags a chained ship anchor.
// Model made by the owner in Claude Design (low-poly, flat-shaded, battle-worn).
// Ported as-is; the game merges its many parts so it draws fast.
import * as THREE from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import type { Model } from './models';

function weather(root, o = {}) {
  const { seed = 1, dirt = 1, rust = 0, dent = 1, blood = .5, ground = 0, tint = [.4, .31, .22] } = o;
  const hs = (a, b, c, s) => { let h = Math.imul(a | 0, 374761393) ^ Math.imul((b | 0) + 1013, 668265263) ^ Math.imul((c | 0) + 7919, 2246822519) ^ Math.imul(s + 1, 3266489917); h = Math.imul(h ^ (h >>> 15), 2246822519); h ^= h >>> 13; h = Math.imul(h, 3266489917); h ^= h >>> 16; return (h >>> 0) / 4294967295; };
  const sm = (t) => t * t * (3 - 2 * t);
  const noise = (x, y, z, s) => { const ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z), fx = sm(x - ix), fy = sm(y - iy), fz = sm(z - iz); let r = 0; for (let k = 0; k < 8; k++) { const a = k & 1, b = (k >> 1) & 1, c = (k >> 2) & 1; r += hs(ix + a, iy + b, iz + c, s) * (a ? fx : 1 - fx) * (b ? fy : 1 - fy) * (c ? fz : 1 - fz); } return r; };
  const cl = (x) => Math.min(1, Math.max(0, x));
  const mix = (c, t, tg) => c * (1 - t) + c * tg * t;
  root.updateMatrixWorld(true);
  const meshes = []; root.traverse((m) => m.isMesh && meshes.push(m));
  const v = new THREE.Vector3(), W = [new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3()];
  for (const mesh of meshes) {
    const mat = mesh.material;
    if (!mat.isMeshStandardMaterial || mat.emissiveIntensity > 0 || mesh.userData.decal) continue;
    mat.vertexColors = true; mat.needsUpdate = true;
    const fab = /cloth|cape|plume|tabard|leather|under|skin|loin|membrane|wrap|grip|padding|char|wood|fur|hair|paint/.test(mat.name);
    const dK = mat.userData.dirtK ?? 1;
    const g = mesh.geometry.index ? mesh.geometry.toNonIndexed() : mesh.geometry;
    const pos = g.attributes.position, n = pos.count;
    g.computeBoundingBox(); const sz = g.boundingBox.getSize(v); const amp = Math.min(.012, Math.max(sz.x, sz.y, sz.z) * .035) * dent * (fab ? .5 : 1);
    if (amp > 0) for (let i = 0; i < n; i++) {
      const x = pos.getX(i), y = pos.getY(i), z = pos.getZ(i), qx = Math.round(x * 400), qy = Math.round(y * 400), qz = Math.round(z * 400);
      pos.setXYZ(i, x + (hs(qx, qy, qz, seed) - .5) * 2 * amp, y + (hs(qx, qy, qz, seed + 1) - .5) * 2 * amp, z + (hs(qx, qy, qz, seed + 2) - .5) * 2 * amp);
    }
    g.computeVertexNormals();
    const col = new Float32Array(n * 3);
    for (let t = 0; t < n / 3; t++) {
      let cx = 0, cy = 0, cz = 0;
      for (let k = 0; k < 3; k++) { W[k].fromBufferAttribute(pos, t * 3 + k).applyMatrix4(mesh.matrixWorld); cx += W[k].x / 3; cy += W[k].y / 3; cz += W[k].z / 3; }
      const f = 1 + (hs(t, seed, 7, seed) - .5) * (fab ? .18 : .3); let r = f, gg = f, b = f;
      const nz = noise(cx * 6, cy * 6, cz * 6, seed + 3);
      const d = Math.min(.9, dK * (dirt * (.15 + .65 * nz * nz) + dirt * ground * Math.max(0, (.55 - cy) / .55) * .95));
      r = mix(r, d, tint[0]); gg = mix(gg, d, tint[1]); b = mix(b, d, tint[2]);
      const B = cl((noise(cx * 9 + 3, cy * 9, cz * 9, seed + 13) - .68) / .1) * blood;
      if (!fab) {
        const R = cl((noise(cx * 14 + 5, cy * 2.2, cz * 14, seed + 9) - .55) / .2) * rust;
        r = mix(r, R, 1.0); gg = mix(gg, R, .42); b = mix(b, R, .18);
        if (hs(t, 3, 5, seed) < .09) { const s = dK < 1 ? 1.5 : 1.3; r *= s; gg *= s; b *= s; }
        r = mix(r, B * .8, .5); gg = mix(gg, B * .8, .12); b = mix(b, B * .8, .1);
      } else {
        r = mix(r, B, .55); gg = mix(gg, B, .13); b = mix(b, B, .1);
      }
      for (let k = 0; k < 3; k++) { col[(t * 3 + k) * 3] = r; col[(t * 3 + k) * 3 + 1] = gg; col[(t * 3 + k) * 3 + 2] = b; }
    }
    g.setAttribute('color', new THREE.BufferAttribute(col, 3));
    mesh.geometry = g;
  }
  return root;
}


// Malgrath — orc/troll warlord colossus. Low-poly, flat-shaded. Faces +z, y-up, meters, 10 m tall.
function buildDemon() {
  const PI = Math.PI;
  const mk = (name, color, rough = .85, metal = 0, em = 0, ei = 0) => new THREE.MeshStandardMaterial({ name, color, roughness: rough, metalness: metal, emissive: em, emissiveIntensity: ei, flatShading: true, side: THREE.DoubleSide });
  const m = {
    skin: mk('skin_green', 0x6b7a34), skin2: mk('skin_green_deep', 0x4a5724), skin3: mk('skin_green_ridge', 0x84923f), lip: mk('skin_lip', 0x353d17),
    paint: mk('paint_war_red', 0x9a2414, .9), paintW: mk('paint_bone_white', 0xcfc39a, .9),
    tusk: mk('tusk_ivory', 0xddcfa4, .5), bone: mk('bone', 0xc8b88e, .6), socket: mk('eye_socket', 0x0b0806, 1),
    eye: mk('eye_glow', 0xffe08a, .3, 0, 0xffaa18, 5), mouth: mk('mouth_dark', 0x1c0d08, 1), hair: mk('hair_black', 0x15120e, .95),
    fur: mk('fur_mantle', 0x4f3924, 1), fur2: mk('fur_mantle_dark', 0x2b1f15, 1),
    leather: mk('leather_strap', 0x3e2816, .9), wrap: mk('leather_wrap', 0x5a3c22, .9),
    iron: mk('iron_rusted', 0x5d4434, .75, .45), iron2: mk('iron_dark', 0x36322d, .6, .55), rust: mk('rust', 0x80461f, .95, .2),
    chain: mk('chain_iron', 0x4a443b, .55, .6), rivet: mk('rivet', 0x24201c, .5, .6), nail: mk('claw_nail', 0x2a241a, .5),
  };
  const root = new THREE.Group(); root.name = 'malgrath_orc_warlord';
  const UP = new THREE.Vector3(0, 1, 0), V = (a) => (a.isVector3 ? a.clone() : new THREE.Vector3(...a));
  const add = (p, g, mat, name, pos = [0, 0, 0], rot = [0, 0, 0], sc = [1, 1, 1]) => { const o = new THREE.Mesh(g, mat); o.name = name; o.position.set(...pos); o.rotation.set(...rot); o.scale.set(...sc); p.add(o); return o; };
  const grp = (p, name, pos = [0, 0, 0], rot = [0, 0, 0]) => { const g = new THREE.Group(); g.name = name; g.position.set(...pos); g.rotation.set(...rot); p.add(g); return g; };
  const box = (x, y, z) => new THREE.BoxGeometry(x, y, z);
  const cone = (r, h, s = 4) => { const g = new THREE.ConeGeometry(r, h, s); g.translate(0, h / 2, 0); return g; };
  const lump = (p, pos, r, sc, mat, name, rot = [0, 0, 0]) => add(p, new THREE.DodecahedronGeometry(r, 0), mat, name, pos, rot, sc);
  const seg = (p, a, b, r1, r2, mat, name, sides = 7) => { a = V(a); b = V(b); const d = b.clone().sub(a); const o = add(p, new THREE.CylinderGeometry(r2, r1, d.length(), sides), mat, name); o.position.copy(a).add(b).multiplyScalar(.5); o.quaternion.setFromUnitVectors(UP, d.normalize()); return o; };
  const at = (a, b, t) => V(a).lerp(V(b), t);
  const band = (p, a, b, r1, r2, t, w, mat, name, grow = .02) => seg(p, at(a, b, t - w), at(a, b, t + w), r1 + (r2 - r1) * t + grow, r1 + (r2 - r1) * t + grow, mat, name);
  const point = (p, pos, dir, r, h, mat, name, s = 4) => { const o = add(p, cone(r, h, s), mat, name, pos); o.quaternion.setFromUnitVectors(UP, V(dir).normalize()); return o; };
  const linkG = new THREE.TorusGeometry(1, .32, 3, 6); linkG.scale(1, 1.6, 1);
  const links = (p, pts, s, name) => {
    const c = new THREE.CatmullRomCurve3(pts.map(V)), n = Math.max(2, Math.round(c.getLength() / (s * 2.3)));
    for (let i = 0; i <= n; i++) { const o = add(p, linkG, m.chain, `${name}_${i}`); o.scale.setScalar(s); o.position.copy(c.getPointAt(i / n)); o.quaternion.setFromUnitVectors(UP, c.getTangentAt(i / n)); if (i % 2) o.rotateY(PI / 2); }
  };
  const rivets = (p, w, h, z, name) => { for (const [a, b] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) add(p, new THREE.SphereGeometry(.022, 4, 3), m.rivet, name, [a * w, b * h, z]); };
  const skull = (p, pos, rot, s, name) => {
    const g = grp(p, name, pos, rot); g.scale.setScalar(s);
    lump(g, [0, .05, 0], .1, [1, .95, 1.1], m.bone, `${name}_cranium`);
    add(g, box(.12, .07, .08), m.bone, `${name}_face`, [0, -.03, .07]);
    for (const x of [-1, 1]) add(g, box(.04, .035, .02), m.socket, `${name}_eye`, [x * .03, .01, .11]);
    add(g, box(.02, .025, .02), m.socket, `${name}_nose`, [0, -.03, .115]);
    add(g, box(.09, .025, .06), m.bone, `${name}_jaw`, [0, -.08, .06], [.2, 0, 0]);
    return g;
  };

  // ---------- legs ----------
  for (const s of [-1, 1]) {
    const sd = s < 0 ? 'R' : 'L', A = [s * .36, 1.38, 0], K = [s * .52, .78, .16], An = [s * .5, .17, -.02];
    seg(root, A, K, .31, .23, m.skin, `thigh_${sd}`);
    lump(root, [s * .46, 1.1, .17], .2, [.9, 1.5, .75], m.skin3, `quad_${sd}`, [.2, 0, s * .2]);
    lump(root, [s * .56, 1.06, -.08], .18, [.8, 1.4, .8], m.skin2, `hamstring_${sd}`);
    band(root, A, K, .31, .23, .42, .025, m.paint, `thigh_paint_${sd}0`);
    band(root, A, K, .31, .23, .54, .02, m.paint, `thigh_paint_${sd}1`);
    lump(root, K, .17, [1, .9, 1], m.skin2, `knee_${sd}`);
    seg(root, K, An, .22, .15, m.skin, `shin_${sd}`);
    lump(root, [s * .52, .55, -.1], .16, [1, 1.7, .9], m.skin, `calf_${sd}`);
    const gv = grp(root, `greave_${sd}`, [s * .515, .5, .2], [-.12, s * .1, 0]);
    add(gv, box(.3, .44, .05), m.iron, `greave_plate_${sd}`); add(gv, box(.12, .14, .052), m.rust, `greave_rust_${sd}`, [s * .06, -.1, .005], [0, 0, .4]); rivets(gv, .12, .18, .03, `greave_rivet_${sd}`);
    band(root, K, An, .22, .15, .35, .025, m.leather, `greave_strap_${sd}0`, .035); band(root, K, An, .22, .15, .72, .025, m.leather, `greave_strap_${sd}1`, .035);
    add(root, box(.36, .17, .5), m.skin2, `foot_${sd}`, [s * .5, .085, .1]);
    for (let i = 0; i < 3; i++) { const x = s * .5 + (i - 1) * .11; add(root, box(.1, .12, .14), m.skin2, `toe_${sd}${i}`, [x, .06, .38]); point(root, [x, .06, .44], [0, -.3, 1], .035, .12, m.nail, `toe_claw_${sd}${i}`); }
    for (let i = 0; i < 9; i++) { const a = (i / 9) * PI * 2; point(root, [s * .5 + Math.sin(a) * .16, .3, -.02 + Math.cos(a) * .16], [Math.sin(a) * .5, -1, Math.cos(a) * .5], .07, .24, i % 2 ? m.fur : m.fur2, `ankle_fur_${sd}${i}`); }
  }

  // ---------- hips ----------
  add(root, new THREE.CylinderGeometry(.56, .5, .42, 8), m.skin2, 'pelvis', [0, 1.42, 0], [0, 0, 0], [1, 1, .72]);
  add(root, new THREE.CylinderGeometry(.6, .6, .14, 10, 1, true), m.leather, 'belt', [0, 1.56, 0], [0, 0, 0], [1, 1, .74]);
  const flap = (w, h, n) => { const s = new THREE.Shape(); s.moveTo(-w, 0); s.lineTo(w, 0); for (let i = 0; i <= n; i++) { const x = w - (2 * w * i) / n; s.lineTo(x * .85, -h * (i % 2 ? .72 : 1) - (i % 3) * .06); } s.closePath(); return new THREE.ExtrudeGeometry(s, { depth: .03, bevelEnabled: false }); };
  add(root, flap(.34, .62, 7), m.fur, 'loin_fur_front', [0, 1.52, .4], [-.12, 0, 0]);
  add(root, flap(.42, .7, 8), m.leather, 'loin_leather_back', [0, 1.52, -.4], [.12, PI, 0]);
  for (const s of [-1, 1]) add(root, flap(.22, .5, 5), m.fur2, `loin_side_${s}`, [s * .55, 1.52, 0], [0, s * PI / 2, s * .15]);
  skull(root, [0, 1.56, .48], [0, 0, 0], 1.9, 'belt_skull');
  for (const [x, z, y] of [[-.45, .3, 1.28], [-.35, .38, 1.22], [.48, .28, 1.3], [.4, .36, 1.18]]) {
    seg(root, [x, 1.5, z], [x, y + .1, z + .02], .008, .008, m.leather, 'trophy_cord');
    skull(root, [x, y, z + .04], [.2, x * .5, 0], 1.1, 'trophy_skull');
  }

  // ---------- upper body: hunched forward, twisted toward the anchor ----------
  const U = grp(root, 'upper_body', [0, 1.5, 0], [.3, .16, 0]);
  const B = grp(U, 'upper_offset', [0, -1.5, 0]);
  add(B, new THREE.CylinderGeometry(.54, .5, .46, 8), m.skin, 'abdomen', [0, 1.8, .02], [0, 0, 0], [1, 1, .74]);
  lump(B, [0, 1.74, .2], .3, [1.2, .95, .62], m.skin, 'gut');
  for (let r = 0; r < 2; r++) for (const s of [-1, 1]) add(B, box(.15, .1, .06), m.skin3, `ab_${r}_${s}`, [s * .09, 1.98 - r * .11, .4 - r * .01], [-.15, s * .12, 0]);
  const belly = grp(B, 'belly_plate', [0, 1.7, .44], [.08, 0, 0]);
  add(belly, box(.56, .26, .05), m.iron2, 'belly_plate_iron'); add(belly, box(.18, .1, .052), m.rust, 'belly_rust', [-.14, -.04, .003], [0, 0, .3]); rivets(belly, .24, .09, .03, 'belly_rivet');
  add(B, new THREE.CylinderGeometry(1.02, .58, .74, 8), m.skin, 'chest', [0, 2.3, 0], [0, 0, 0], [1, 1, .62]);
  add(B, new THREE.CylinderGeometry(.34, .82, .38, 6), m.skin2, 'trapezius', [0, 2.84, -.08], [0, 0, 0], [1, 1, .62]);
  for (const s of [-1, 1]) {
    const pec = add(B, box(.52, .34, .16), m.skin3, `pec_${s}`, [s * .28, 2.38, .5], [-.22, s * .26, s * .1]);
    add(B, box(.48, .06, .12), m.skin2, `pec_shadow_${s}`, [s * .28, 2.2, .45], [-.2, s * .26, s * .1]);
    for (let i = 0; i < 3; i++) add(B, box(.12, .08, .12), m.skin2, `serratus_${s}${i}`, [s * (.66 - i * .03), 2.18 - i * .11, .3], [0, s * .6, s * .4]);
    lump(B, [s * .7, 2.35, -.3], .3, [1, 1.4, .7], m.skin2, `lat_${s}`);
    if (s < 0) for (let i = 0; i < 3; i++) add(pec, box(.05, .3, .01), m.paint, `chest_paint_claw_${i}`, [-.12 + i * .1, 0, .085], [0, 0, .35]);
  }
  add(B, box(.06, .5, .02), m.paint, 'chest_paint_center', [0, 2.2, .53], [-.25, 0, 0]);
  seg(B, [0, 2.7, .12], [0, 2.95, .32], .28, .24, m.skin2, 'neck');
  // crude chest plate on the left, strapped across the back
  const cp = grp(B, 'chest_plate', [.4, 2.32, .6], [-.18, .4, .08]);
  add(cp, box(.46, .42, .05), m.iron, 'chest_plate_iron'); add(cp, box(.2, .16, .052), m.rust, 'chest_plate_rust', [.08, .1, .003], [0, 0, -.3]); rivets(cp, .19, .17, .03, 'chest_plate_rivet');
  add(cp, box(.4, .012, .056), m.socket, 'chest_plate_gouge', [-.02, -.05, 0], [0, 0, .5]);
  seg(B, [.62, 2.45, .5], [.85, 2.6, -.2], .03, .03, m.leather, 'chest_strap_top', 4);
  seg(B, [.18, 2.15, .62], [-.6, 2.0, .3], .03, .03, m.leather, 'chest_strap_low', 4);
  // tooth necklace
  for (let i = 0; i < 11; i++) { const a = (i / 10 - .5) * 2.2; point(B, [Math.sin(a) * .46, 2.66 - Math.cos(a) * .1, .5 + Math.cos(a) * .12], [0, -1, .2], .03, .13, i % 2 ? m.tusk : m.bone, `necklace_tooth_${i}`); }
  skull(B, [0, 2.48, .66], [-.2, 0, 0], 1.2, 'necklace_skull');

  // ---------- fur mantle ----------
  add(B, new THREE.TorusGeometry(.66, .18, 4, 12), m.fur, 'mantle_roll', [0, 2.84, -.06], [PI / 2, 0, 0], [1.25, .8, 1]);
  for (let L = 0; L < 2; L++) for (let i = 0; i < 20; i++) {
    const a = (i / 19 - .5) * PI * 1.5 + L * .08, R = .86 - L * .14;
    if (Math.abs(a) < .25 && L) continue;
    point(B, [Math.sin(a) * R * 1.1, 2.86 - L * .14 + Math.sin(i * 3.7) * .04, -Math.cos(a) * R * .62 - .06], [Math.sin(a) * .7, -1, -Math.cos(a) * .7], .13, .5 + (i % 3) * .1, (i + L) % 2 ? m.fur : m.fur2, `mantle_fur_${L}_${i}`);
  }

  // ---------- arms ----------
  const handPos = {};
  for (const s of [-1, 1]) {
    const sd = s < 0 ? 'R' : 'L', S = [s * .98, 2.5, 0], E = [s * 1.22, 1.82, .12], W = s < 0 ? [s * 1.32, 1.12, .48] : [s * 1.34, 1.1, .36];
    lump(B, S, .38, [1, 1.05, 1.05], m.skin, `deltoid_${sd}`);
    seg(B, S, E, .3, .24, m.skin, `upperarm_${sd}`);
    lump(B, [s * 1.12, 2.12, .2], .2, [.9, 1.5, .9], m.skin3, `bicep_${sd}`);
    lump(B, [s * 1.18, 2.12, -.12], .19, [.9, 1.5, .9], m.skin2, `tricep_${sd}`);
    band(B, S, E, .3, .24, .62, .02, m.paint, `arm_paint_${sd}0`); band(B, S, E, .3, .24, .72, .02, m.paint, `arm_paint_${sd}1`);
    lump(B, E, .2, [1, .9, 1], m.skin2, `elbow_${sd}`);
    seg(B, E, W, .3, .21, m.skin, `forearm_${sd}`);
    lump(B, at(E, W, .25).add(V([s * .1, 0, .04])), .19, [.9, 1.5, .9], m.skin3, `forearm_bulge_${sd}`);
    const br = seg(B, at(E, W, .48), at(E, W, .84), .29, .25, m.iron, `bracer_${sd}`, 8); br.scale.x = br.scale.z = 1.06;
    band(B, E, W, .3, .21, .52, .02, m.leather, `bracer_strap_${sd}0`, .04); band(B, E, W, .3, .21, .8, .02, m.leather, `bracer_strap_${sd}1`, .04);
    const dW = V(W).sub(V(E)).normalize(), out = new THREE.Vector3(s, 0, 0).addScaledVector(dW, -s * dW.x).normalize();
    for (let i = 0; i < 3; i++) point(B, at(E, W, .55 + i * .11).addScaledVector(out, .27), out.clone().addScaledVector(dW, -.3), .045, .22 - i * .03, m.iron2, `bracer_spike_${sd}${i}`);
    const hand = grp(B, `hand_${sd}`, W); hand.quaternion.setFromUnitVectors(UP, dW);
    add(hand, box(.34, .3, .26), m.skin2, `palm_${sd}`, [0, .14, 0]);
    const fist = s < 0;
    for (let i = 0; i < 4; i++) {
      const f = grp(hand, `finger_${sd}${i}`, [(i - 1.5) * .082, .28, .04], [fist ? 1.5 : .5, 0, fist ? 0 : (i - 1.5) * .18]);
      add(f, box(.075, .16, .085), m.skin2, `phalanx_${sd}${i}`, [0, .08, 0]);
      const k = grp(f, `fingertip_${sd}${i}`, [0, .16, 0], [fist ? 1.3 : .6, 0, 0]);
      add(k, box(.068, .1, .078), m.skin2, `phalanx2_${sd}${i}`, [0, .05, 0]);
      add(k, cone(.03, .1, 4), m.nail, `claw_${sd}${i}`, [0, .1, .01], [.3, 0, 0], [1, 1, .6]);
    }
    const th = grp(hand, `thumb_${sd}`, [-s * .15, .14, .08], [.9, 0, s * .7]);
    add(th, box(.08, .17, .08), m.skin2, `thumb_${sd}`, [0, .08, 0]);
    add(th, cone(.03, .1, 4), m.nail, `thumb_claw_${sd}`, [0, .17, 0], [.3, 0, 0], [1, 1, .6]);
    if (!fist) for (let i = 0; i < 3; i++) add(hand, cone(.03, .09, 4), m.iron2, `knuckle_spike_${i}`, [(i - 1) * .1, .3, .14], [PI / 2, 0, 0]);

    // skull pauldron
    const pg = grp(B, `pauldron_${sd}`, [s * 1.0, 2.7, -.02], [0, 0, -s * .42]);
    add(pg, new THREE.SphereGeometry(.5, 8, 4, 0, PI * 2, 0, PI / 2), m.iron, `pauldron_shell_${sd}`, [0, 0, 0], [0, 0, 0], [1, .62, 1.05]);
    add(pg, new THREE.TorusGeometry(.5, .04, 3, 10), m.rust, `pauldron_rim_${sd}`, [0, 0, 0], [PI / 2, 0, 0], [1, 1.05, 1]);
    for (let i = 0; i < 8; i++) { const a = (i / 8) * PI * 2; add(pg, new THREE.SphereGeometry(.03, 4, 3), m.rivet, `pauldron_rivet_${sd}`, [Math.cos(a) * .46, .06, Math.sin(a) * .48]); }
    const bs = grp(pg, `beast_skull_${sd}`, [s * .05, .28, .05], [-.1, s * .55, 0]);
    lump(bs, [0, 0, 0], .2, [1, .8, 1.2], m.bone, `beast_cranium_${sd}`);
    add(bs, box(.22, .14, .3), m.bone, `beast_snout_${sd}`, [0, -.05, .24], [.15, 0, 0]);
    for (const x of [-1, 1]) {
      add(bs, box(.07, .06, .04), m.socket, `beast_eye_${sd}`, [x * .09, .03, .2]);
      add(bs, box(.035, .025, .02), m.socket, `beast_nostril_${sd}`, [x * .04, -.02, .395]);
      point(bs, [x * .1, -.12, .3], [0, -1, .2], .025, .12, m.tusk, `beast_fang_${sd}`);
      const h1 = [x * .14, .08, -.02], h2 = [x * .36, .2, -.16], h3 = [x * .44, .44, -.12];
      seg(bs, h1, h2, .07, .045, m.bone, `beast_horn_a_${sd}`, 5); seg(bs, h2, h3, .045, .01, m.bone, `beast_horn_b_${sd}`, 5);
    }
    for (let i = 0; i < 3; i++) point(pg, [s * (.18 + i * .1), .22 - i * .06, -.26 + i * .05], [s * .6, 1, -.4], .05, .36 - i * .06, m.bone, `pauldron_spike_${sd}${i}`);
    handPos[sd] = { E, W, dW };
  }

  // ---------- head ----------
  const head = grp(B, 'head', [0, 2.94, .5], [.16, -.12, 0]); head.scale.setScalar(1.25);
  lump(head, [0, .13, -.05], .24, [1.05, .82, 1.05], m.skin, 'cranium');
  for (const s of [-1, 1]) {
    add(head, box(.24, .09, .15), m.skin2, `brow_${s}`, [s * .11, .16, .17], [-.3, s * .15, s * .32]);
    add(head, box(.09, .045, .03), m.socket, `eye_socket_${s}`, [s * .09, .1, .205], [0, s * .2, s * .25]);
    add(head, new THREE.OctahedronGeometry(.026, 0), m.eye, `eye_${s}`, [s * .09, .1, .222], [0, s * .2, s * .25], [1.5, .55, .4]);
    add(head, box(.1, .03, .05), m.skin2, `eye_bag_${s}`, [s * .09, .065, .2], [0, s * .2, 0]);
    add(head, box(.1, .07, .1), m.skin3, `cheekbone_${s}`, [s * .15, .04, .15], [0, s * .4, 0]);
    add(head, cone(.08, .34, 4), m.skin2, `ear_${s}`, [s * .2, .1, -.04], [-.35, 0, -s * 1.3], [1, 1, .35]);
    add(head, new THREE.TorusGeometry(.025, .007, 3, 6), m.iron2, `ear_ring_${s}`, [s * .32, .13, -.07], [0, PI / 2, 0]);
    add(head, box(.18, .025, .015), m.paint, `face_paint_${s}`, [s * .1, .1, .215], [0, s * .2, s * .25]);
  }
  add(head, box(.15, .09, .11), m.skin2, 'nose', [0, .035, .25], [.35, 0, 0]);
  for (const s of [-1, 1]) add(head, box(.03, .02, .02), m.socket, `nostril_${s}`, [s * .035, .0, .3]);
  add(head, new THREE.TorusGeometry(.03, .008, 3, 6), m.iron2, 'nose_ring', [0, -.02, .3]);
  add(head, box(.3, .1, .2), m.skin, 'muzzle', [0, -.04, .17]);
  add(head, box(.006, .12, .01), m.socket, 'cheek_scar', [-.13, .02, .2], [0, -.3, .5]);
  add(head, box(.24, .06, .12), m.mouth, 'mouth', [0, -.11, .19]);
  const jaw = grp(head, 'jaw', [0, -.08, 0], [.18, 0, 0]);
  add(jaw, box(.38, .15, .3), m.skin2, 'jaw_bone', [0, -.07, .1]);
  add(jaw, box(.18, .08, .08), m.skin2, 'chin', [0, -.12, .23]);
  for (let i = 0; i < 3; i++) add(jaw, box(.018, .1, .01), m.paintW, `chin_paint_${i}`, [(i - 1) * .05, -.1, .272]);
  for (let i = 0; i < 5; i++) add(jaw, cone(.016, .04, 4), m.tusk, `low_tooth_${i}`, [(i - 2) * .04, .005, .245]);
  for (const s of [-1, 1]) {
    add(jaw, cone(.05, .2, 5), m.tusk, `tusk_${s}`, [s * .13, -.01, .22], [-.3, 0, -s * .28]);
    add(jaw, cone(.026, .1, 4), m.tusk, `tusk_tip_${s}`, [s * .175, .17, .285], [-.55, 0, -s * .5]);
    add(jaw, cone(.022, .08, 4), m.tusk, `tusk_small_${s}`, [s * .06, .0, .245], [-.2, 0, 0]);
  }
  for (let i = 0; i < 6; i++) add(head, cone(.05 - i * .003, .2 - i * .015, 4), m.hair, `mohawk_${i}`, [0, .3 - i * .015, .1 - i * .07], [-.4 - i * .2, 0, 0], [.6, 1, 1]);
  const tk = [[0, .26, -.28], [0, .1, -.4], [0, -.2, -.44], [0, -.5, -.42]];
  for (let i = 0; i < 3; i++) seg(head, tk[i], tk[i + 1], .045 - i * .008, .04 - i * .008, m.hair, `braid_${i}`, 5);
  add(head, new THREE.TorusGeometry(.05, .014, 3, 6), m.bone, 'braid_ring', tk[2], [PI / 2, 0, 0]);
  const eyeL = new THREE.PointLight(0xffaa30, .6, 1.2); eyeL.name = 'eye_light'; eyeL.position.set(0, .1, .45); head.add(eyeL);

  // ---------- chained anchor ----------
  root.updateMatrixWorld(true);
  const hR = handPos.R, grip = B.localToWorld(V(hR.W).addScaledVector(hR.dW, .16));
  const anc = grp(root, 'anchor', [grip.x - .08, 0, grip.z + .06], [.06, 0, .08]);
  add(anc, box(.2, 2.6, .2), m.iron, 'anchor_shank', [0, 1.5, 0]);
  add(anc, box(1.1, .14, .14), m.iron2, 'anchor_stock', [0, 2.5, 0], [0, PI / 2, 0]);
  for (const z of [-1, 1]) add(anc, new THREE.OctahedronGeometry(.1, 0), m.iron2, 'anchor_stock_knob', [0, 2.5, z * .56]);
  add(anc, new THREE.TorusGeometry(.24, .06, 4, 8), m.iron, 'anchor_ring', [0, 3.02, 0], [0, PI / 2, 0]);
  add(anc, new THREE.TorusGeometry(.78, .11, 4, 10, PI), m.iron, 'anchor_arms', [0, .98, 0], [0, 0, PI]);
  add(anc, cone(.12, .22, 4), m.iron2, 'anchor_crown', [0, .22, 0], [PI, 0, 0]);
  for (const x of [-1, 1]) add(anc, cone(.24, .42, 3), m.iron, `anchor_fluke_${x}`, [x * .78, .9, 0], [0, 0, -x * .45], [1, 1, .3]);
  for (const [y, x] of [[.7, .05], [1.3, -.06], [1.9, .05], [2.3, -.04]]) lump(anc, [x * 2, y, .09], .07, [1, 1.4, .5], m.rust, 'anchor_rust');
  for (const [x, y] of [[-.5, .5], [.55, .42], [-.2, .28]]) lump(anc, [x, y, .08], .05, [1, .7, .7], m.bone, 'anchor_barnacle');
  root.updateMatrixWorld(true);
  const ring = anc.localToWorld(V([0, 3.02, 0]));
  const { E, W, dW } = hR, ax = dW.clone(), u = ax.clone().cross(new THREE.Vector3(0, 0, 1)).normalize(), w = ax.clone().cross(u).normalize();
  const helix = []; for (let j = 0; j <= 28; j++) { const t = .12 + .32 * j / 28, a = j / 28 * PI * 4.5, r = .3 + (.21 - .3) * t + .05; helix.push(B.localToWorld(V(E).lerp(V(W), t).addScaledVector(u, Math.cos(a) * r).addScaledVector(w, Math.sin(a) * r))); }
  const h0 = helix[0], h1 = helix[helix.length - 1];
  links(root, [ring, V([(ring.x + h0.x) / 2 - .25, Math.min(ring.y, h0.y) - .35, (ring.z + h0.z) / 2 + .1]), h0], .055, 'anchor_chain');
  links(root, helix, .05, 'arm_chain');
  links(root, [h1, at(h1, grip, .5).add(V([0, -.12, .06])), grip], .05, 'grip_chain');
  links(root, [B.localToWorld(V([-.85, 2.75, .25])), B.localToWorld(V([-.38, 2.42, .66])), B.localToWorld(V([.05, 2.05, .6])), B.localToWorld(V([.4, 1.78, .5])), B.localToWorld(V([.58, 1.58, .4]))], .05, 'body_chain');
  const hL = handPos.L, wl = B.localToWorld(V(hL.W).addScaledVector(hL.dW, -.12));
  links(root, [wl, wl.clone().add(V([.04, -.3, .02])), wl.clone().add(V([.02, -.55, .06]))], .04, 'wrist_chain');

  weather(root, { seed: 71, dirt: .75, rust: .7, dent: .6, blood: .35, ground: 1.1, tint: [.36, .3, .2] });
  const bb = new THREE.Box3().setFromObject(root);
  root.scale.setScalar(10 / (bb.max.y - bb.min.y));
  root.userData.height = 10;
  return root;
}


/** Join meshes that share a material inside each moving part, so the boss costs a few draw calls instead of hundreds. */
function merge(root, pivots) {
  root.updateMatrixWorld(true);
  const owner = (o) => { let p = o.parent; while (p && !pivots.has(p)) p = p.parent; return p; };
  const buckets = new Map();
  root.traverse((o) => {
    if (!o.isMesh) return;
    const g = owner(o); if (!g) return;
    const key = g.uuid + '|' + o.material.uuid;
    if (!buckets.has(key)) buckets.set(key, { g, mat: o.material, list: [] });
    buckets.get(key).list.push(o);
  });
  const inv = new THREE.Matrix4(), m = new THREE.Matrix4();
  for (const { g, mat, list } of buckets.values()) {
    if (list.length < 2) continue;
    inv.copy(g.matrixWorld).invert();
    const geos = list.map((o) => { m.multiplyMatrices(inv, o.matrixWorld); const c = (o.geometry.index ? o.geometry.toNonIndexed() : o.geometry.clone()).applyMatrix4(m); if (!c.attributes.color && mat.vertexColors) return null; return c; });
    if (geos.some((x) => !x)) continue;
    const keys = Object.keys(geos[0].attributes).sort().join();
    if (geos.some((x) => Object.keys(x.attributes).sort().join() !== keys)) continue;
    const merged = mergeGeometries(geos, false);
    if (!merged) continue;
    for (const o of list) o.parent.remove(o);
    const one = new THREE.Mesh(merged, mat); one.name = mat.name + '_merged';
    g.add(one);
  }
}

/** Malgrath at game size (about 6 m tall), with parts the game animates. */
export function malgrath(height = 6): Model {
  const root = buildDemon();
  root.scale.multiplyScalar(height / 10);
  const wrap = new THREE.Group();
  wrap.add(root);
  const upper = root.getObjectByName('upper_body');
  const head = root.getObjectByName('head');
  const jaw = root.getObjectByName('jaw');
  const anchor = root.getObjectByName('anchor');
  merge(root, new Set([root, upper, head, jaw, anchor].filter(Boolean)));
  const mats = [];
  root.getObjectByName('eye_light')?.removeFromParent(); // no extra lights in the game: they slow every frame
  wrap.traverse((o) => { if (o.isMesh) { o.castShadow = true; if (!mats.includes(o.material)) mats.push(o.material); } });
  // The game's hit flash (tint) restores these: every material needs them or the game loop crashes.
  for (const m of mats) { m.userData.baseEmissive = m.emissive.clone(); m.userData.baseIntensity = m.emissiveIntensity; }
  return { root: wrap, mats, parts: { body: root, upper, head, jaw, anchor } };
}

export { weather, merge };
