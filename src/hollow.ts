// The Hollow: where every hero wakes, and where players meet.
// A cavern under the roots of the dead Ember Tree. Its heart is the Ember Shrine (rest, heal, set where you wake,
// travel to other shrines). One root tunnel climbs north toward daylight and opens onto a ledge above the valley.
//
// It sits far outside the valley's map (z ~ 320), so the overworld code (NPCs, talking, online players, saving)
// works in it unchanged; main.ts swaps the sky for cave light and routes walk/ground/collide here while inside.
import * as THREE from 'three';
import { prop } from './props3d';

export const HOLLOW = { x: 0, z: 320, r: 15 };
/** Bram's forge in the cavern, across the fire from Pip */
export const SMITH = { x: HOLLOW.x - 6.6, z: HOLLOW.z - 2.8 };
/** south of this line you are in the cavern; north of it, in the tunnel */
export const HOLLOW_RIM_Z = 305;
/** the tunnel's centre line, from the cavern's north rim up to the light */
const PATH: Array<[number, number]> = [[0, 306], [2.6, 297], [-1.8, 287], [2.2, 277], [0.4, 268], [0, 262]];
const HALF = 2.5; // tunnel half width
/** the tunnel, for the map */
export const HOLLOW_TUNNEL = { path: PATH, half: HALF };
export const HOLLOW_EXIT = { x: 0, z: 263 };
/** where a new hero wakes, and where you appear when you rest at the heart: just south of the shrine, facing it */
export const HOLLOW_WAKE = { x: 0, z: HOLLOW.z + 4.2, face: Math.PI };
/** where you appear walking back in from the valley: near the top of the tunnel, facing down it */
export const HOLLOW_ENTRY = { x: 0.3, z: 268.5, face: 0 };
export const HEART = { x: HOLLOW.x, z: HOLLOW.z };

export const inHollow = (_x: number, z: number) => z > 200;

function segDist(px: number, pz: number, ax: number, az: number, bx: number, bz: number) {
  const dx = bx - ax, dz = bz - az, l = dx * dx + dz * dz;
  const t = l ? Math.max(0, Math.min(1, ((px - ax) * dx + (pz - az) * dz) / l)) : 0;
  return Math.hypot(px - (ax + dx * t), pz - (az + dz * t));
}
function pathDist(x: number, z: number) {
  let d = Infinity;
  for (let i = 0; i < PATH.length - 1; i++) d = Math.min(d, segDist(x, z, PATH[i][0], PATH[i][1], PATH[i + 1][0], PATH[i + 1][1]));
  return d;
}
/** the tunnel climbs as it goes north: 0 at the cavern, 1.8 at the mouth */
export function hollowGround(_x: number, z: number) {
  if (z >= 306) return 0;
  const k = Math.min(1, (306 - z) / 44);
  return k * k * (3 - 2 * k) * 1.8;
}
export function hollowWalkable(x: number, z: number) {
  return Math.hypot(x - HOLLOW.x, z - HOLLOW.z) < HOLLOW.r - 0.8 || pathDist(x, z) < HALF - 0.4;
}
const blockers: Array<{ x: number; z: number; r: number }> = [];
export function hollowCollide(p: { x: number; z: number }, r: number) {
  for (const b of blockers) {
    const dx = p.x - b.x, dz = p.z - b.z, d = Math.hypot(dx, dz), m = b.r + r;
    if (d < m && d > 0.0001) { p.x = b.x + (dx / d) * m; p.z = b.z + (dz / d) * m; }
  }
}

// ---------- small builders ----------
const rng = (() => { let s = 7331; return () => { s = (s * 16807) % 2147483647; return s / 2147483647; }; })();
const R = (a: number, b: number) => a + rng() * (b - a);
function mat(color: string, o: Partial<THREE.MeshStandardMaterialParameters> = {}) {
  return new THREE.MeshStandardMaterial({ color, roughness: 0.92, flatShading: true, ...o });
}
function glowTex() {
  const c = document.createElement('canvas'); c.width = c.height = 64;
  const g = c.getContext('2d')!, gr = g.createRadialGradient(32, 32, 0, 32, 32, 32);
  gr.addColorStop(0, 'rgba(255,255,255,1)'); gr.addColorStop(0.35, 'rgba(255,255,255,0.35)'); gr.addColorStop(1, 'rgba(255,255,255,0)');
  g.fillStyle = gr; g.fillRect(0, 0, 64, 64);
  return new THREE.CanvasTexture(c);
}
let glowT: THREE.Texture | null = null;
function halo(color: string, size: number) {
  glowT ??= glowTex();
  const s = new THREE.Sprite(new THREE.SpriteMaterial({ map: glowT, color, transparent: true, blending: THREE.AdditiveBlending, depthWrite: false, fog: false }));
  s.scale.setScalar(size);
  return s;
}
/** a gnarled root: a tube along a wobbly curve, thick at the base, thin at the tip */
function root(points: THREE.Vector3[], r0: number, r1: number, m: THREE.Material) {
  const curve = new THREE.CatmullRomCurve3(points);
  const geo = new THREE.TubeGeometry(curve, Math.max(12, points.length * 6), 1, 7, false);
  // taper: scale each ring's offset from the curve by its position along the tube
  const pos = geo.attributes.position as THREE.BufferAttribute, segs = geo.parameters.tubularSegments, radial = geo.parameters.radialSegments;
  const c = new THREE.Vector3(), v = new THREE.Vector3();
  for (let i = 0; i <= segs; i++) {
    const t = i / segs, rad = r0 + (r1 - r0) * t;
    curve.getPointAt(t, c);
    for (let j = 0; j <= radial; j++) {
      const k = i * (radial + 1) + j;
      v.fromBufferAttribute(pos, k).sub(c).multiplyScalar(rad * (0.85 + Math.sin(t * 19 + j) * 0.12)).add(c);
      pos.setXYZ(k, v.x, v.y, v.z);
    }
  }
  geo.computeVertexNormals();
  const mesh = new THREE.Mesh(geo, m);
  mesh.castShadow = true; mesh.receiveShadow = true;
  return mesh;
}
function rock(g: THREE.Object3D, m: THREE.Material, x: number, y: number, z: number, s: number, sy = 1.6) {
  const geo = new THREE.DodecahedronGeometry(1, 1);
  const p = geo.attributes.position as THREE.BufferAttribute;
  for (let i = 0; i < p.count; i++) p.setXYZ(i, p.getX(i) * R(0.8, 1.2), p.getY(i) * R(0.85, 1.15), p.getZ(i) * R(0.8, 1.2));
  geo.computeVertexNormals();
  const r = new THREE.Mesh(geo, m);
  r.position.set(x, y, z); r.scale.set(s * R(0.8, 1.2), s * sy, s * R(0.8, 1.2)); r.rotation.set(R(-0.3, 0.3), R(0, 6.3), R(-0.3, 0.3));
  r.castShadow = true; r.receiveShadow = true;
  g.add(r);
  return r;
}

export interface EmberShrine { group: THREE.Group; core: THREE.Mesh; light: THREE.PointLight; glow: THREE.Sprite; update(t: number, near: number): void }
/** an ember cradled by curling roots on a cracked stone: the big one in the Hollow, small ones out in the valley */
export function emberShrine(scale = 1, lit = true): EmberShrine {
  const group = new THREE.Group();
  const stone = mat('#4e4740'), bark = mat('#4a3a2c', { roughness: 0.8, emissive: '#5a1e08', emissiveIntensity: 0.55 });
  const base = new THREE.Mesh(new THREE.CylinderGeometry(1.5, 1.8, 0.5, 9), stone);
  base.position.y = 0.25; base.receiveShadow = base.castShadow = true; group.add(base);
  const ring = new THREE.Mesh(new THREE.TorusGeometry(1.55, 0.12, 5, 18), mat('#5a3a22', { emissive: '#ff5a1e', emissiveIntensity: 0.25 }));
  ring.rotation.x = Math.PI / 2; ring.position.y = 0.52; group.add(ring);
  // roots rise from the ground and curl in over the ember like fingers
  for (let i = 0; i < 6; i++) {
    const a = (i / 6) * Math.PI * 2 + 0.3, a2 = a + 0.9;
    group.add(root([
      new THREE.Vector3(Math.cos(a) * 2.4, -0.1, Math.sin(a) * 2.4),
      new THREE.Vector3(Math.cos(a) * 1.8, 1.2, Math.sin(a) * 1.8),
      new THREE.Vector3(Math.cos(a + 0.4) * 1.3, 2.6, Math.sin(a + 0.4) * 1.3),
      new THREE.Vector3(Math.cos(a2) * 0.55, 3.3, Math.sin(a2) * 0.55),
    ], 0.17, 0.04, bark));
  }
  const coreMat = new THREE.MeshStandardMaterial({ color: '#ff8a3a', emissive: '#ff5a1e', emissiveIntensity: lit ? 2.6 : 0.2, roughness: 0.4, flatShading: true });
  const core = new THREE.Mesh(new THREE.IcosahedronGeometry(0.55, 0), coreMat);
  core.position.y = 2.1; group.add(core);
  const glow = halo('#ff7a2e', 5);
  glow.position.y = 2.1; group.add(glow);
  const light = new THREE.PointLight('#ff7a32', lit ? 30 : 0, 34, 1.3);
  light.position.y = 2.4; group.add(light);
  group.scale.setScalar(scale);
  return {
    group, core, light, glow,
    update(t, near) {
      const on = lit || near > 0;
      const p = 1 + Math.sin(t * 2.1) * 0.08 + Math.sin(t * 5.3) * 0.04;
      core.rotation.y = t * 0.6; core.rotation.x = Math.sin(t * 0.7) * 0.3;
      core.position.y = 2.1 + Math.sin(t * 1.3) * 0.08;
      coreMat.emissiveIntensity = on ? 2.4 * p : 0.25;
      glow.material.opacity = on ? 0.55 * p + near * 0.25 : 0.12;
      light.intensity = on ? (40 + near * 25) * p * scale * scale : 0;
    },
  };
}

export interface Hollow {
  group: THREE.Group;
  heart: EmberShrine;
  braziers: Array<{ x: number; y: number; z: number; flame: THREE.Object3D }>;
  update(t: number, heroNear: number): void;
}

export function buildHollow(scene: THREE.Scene): Hollow {
  const group = new THREE.Group();
  group.position.set(0, 0, 0);
  scene.add(group);
  const C = HOLLOW;
  const stone = mat('#4a433c'), stone2 = mat('#3a342f'), stoneHi = mat('#5c534a');
  const bark = mat('#4a3a2e', { roughness: 0.85 }), barkDark = mat('#33281f', { roughness: 0.9 });

  // ---------- floor: packed earth and ash, darker toward the walls, with flagstones round the shrine ----------
  const fgeo = new THREE.CircleGeometry(C.r + 5, 72, 0, Math.PI * 2).rotateX(-Math.PI / 2);
  const fc: number[] = [], fp = fgeo.attributes.position as THREE.BufferAttribute;
  const ca = new THREE.Color('#544739'), cb = new THREE.Color('#2e2620'), cc = new THREE.Color('#6a4f36'), tc = new THREE.Color();
  for (let i = 0; i < fp.count; i++) {
    const x = fp.getX(i), z = fp.getZ(i), d = Math.hypot(x, z);
    // the rim of the bowl rises into the walls
    fp.setY(i, Math.sin(x * 0.7) * Math.cos(z * 0.6) * 0.05);
    tc.copy(ca).lerp(cb, Math.min(1, Math.max(0, (d - 5) / 11)) * 0.9 + Math.random() * 0.1);
    if (d < 5) tc.lerp(cc, (1 - d / 5) * 0.35); // warm ash round the ember
    fc.push(tc.r, tc.g, tc.b);
  }
  fgeo.setAttribute('color', new THREE.Float32BufferAttribute(fc, 3));
  fgeo.computeVertexNormals();
  const floor = new THREE.Mesh(fgeo, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.95 }));
  floor.position.set(C.x, 0, C.z); floor.receiveShadow = true; group.add(floor);
  // flagstones in a broken ring around the shrine
  const flag = new THREE.InstancedMesh(new THREE.CylinderGeometry(0.62, 0.68, 0.14, 6), mat('#4b453e'), 46);
  const M4 = new THREE.Matrix4(), Q = new THREE.Quaternion(), V = new THREE.Vector3(), S = new THREE.Vector3(), E = new THREE.Euler();
  let fi = 0;
  for (let i = 0; i < 46; i++) {
    const a = (i / 46) * Math.PI * 2 + R(-0.05, 0.05), d = i % 2 ? 4.0 : 5.2;
    if (rng() < 0.18) continue;
    M4.compose(V.set(C.x + Math.cos(a) * d, 0.02, C.z + Math.sin(a) * d), Q.setFromEuler(E.set(R(-0.05, 0.05), R(0, 6), R(-0.05, 0.05))), S.set(R(0.8, 1.15), 1, R(0.8, 1.15)));
    flag.setMatrixAt(fi++, M4);
  }
  flag.count = fi; flag.receiveShadow = true; group.add(flag);

  // ---------- walls: a ring of heavy rock, leaning in as it climbs (a gap on the north for the tunnel) ----------
  const gapA = -Math.PI / 2; // north (toward -z)
  for (let layer = 0; layer < 2; layer++) {
    const n = 30 + layer * 6, rad = C.r + 2.4 + layer * 3.2, y = 1.4 + layer * 2.6, s = 2.8 + layer * 0.6;
    for (let i = 0; i < n; i++) {
      const a = (i / n) * Math.PI * 2 + R(-0.05, 0.05);
      const da = Math.abs(((a - gapA + Math.PI * 3) % (Math.PI * 2)) - Math.PI);
      if (da < 0.3 - layer * 0.06) continue; // the tunnel mouth
      rock(group, layer === 1 ? stone2 : stone, C.x + Math.cos(a) * rad * R(0.97, 1.04), y, C.z + Math.sin(a) * rad * R(0.97, 1.04), s, layer ? 1.6 : 1.25);
    }
  }
  // fallen boulders and rubble along the foot of the wall
  for (let i = 0; i < 22; i++) {
    const a = R(0, Math.PI * 2);
    if (Math.abs(((a - gapA + Math.PI * 3) % (Math.PI * 2)) - Math.PI) < 0.3) continue;
    const d = R(C.r - 2.4, C.r - 0.6), s = R(0.35, 1.0);
    rock(group, rng() < 0.5 ? stoneHi : stone, C.x + Math.cos(a) * d, s * 0.5, C.z + Math.sin(a) * d, s, 0.8);
  }

  // ---------- the great roots: they pour down over the walls and run across the floor ----------
  for (let i = 0; i < 11; i++) {
    const a = (i / 11) * Math.PI * 2 + 0.25;
    if (Math.abs(((a - gapA + Math.PI * 3) % (Math.PI * 2)) - Math.PI) < 0.35) continue;
    const top = C.r + 5, foot = R(C.r - 5, C.r - 2.5), side = R(-0.25, 0.25);
    const pts = [
      new THREE.Vector3(C.x + Math.cos(a) * top, 10, C.z + Math.sin(a) * top),
      new THREE.Vector3(C.x + Math.cos(a) * (C.r + 1.5), 6, C.z + Math.sin(a) * (C.r + 1.5)),
      new THREE.Vector3(C.x + Math.cos(a + side * 0.5) * (C.r - 1.5), 2.2, C.z + Math.sin(a + side * 0.5) * (C.r - 1.5)),
      new THREE.Vector3(C.x + Math.cos(a + side) * foot, 0.25, C.z + Math.sin(a + side) * foot),
      new THREE.Vector3(C.x + Math.cos(a + side * 1.4) * (foot - 2.5), -0.4, C.z + Math.sin(a + side * 1.4) * (foot - 2.5)),
    ];
    group.add(root(pts, R(0.7, 1.1), 0.12, i % 3 ? bark : barkDark));
    // a root lying on the floor is a low wall you walk around
    for (let k = 0; k < 3; k++) {
      const t = 0.6 + k * 0.12, p = new THREE.CatmullRomCurve3(pts).getPointAt(t);
      if (p.y < 1.2) blockers.push({ x: p.x, z: p.z, r: 0.9 - k * 0.2 });
    }
    // thin roots hang from the big one
    for (let k = 0; k < 2; k++) {
      const ha = a + R(-0.2, 0.2), hr = C.r + R(1, 2.5), hy = R(7, 9);
      group.add(root([
        new THREE.Vector3(C.x + Math.cos(ha) * hr, hy, C.z + Math.sin(ha) * hr),
        new THREE.Vector3(C.x + Math.cos(ha) * (hr - 0.6), hy - 2.5, C.z + Math.sin(ha) * (hr - 0.6)),
        new THREE.Vector3(C.x + Math.cos(ha) * (hr - 0.8), hy - R(4.5, 6), C.z + Math.sin(ha) * (hr - 0.8)),
      ], 0.12, 0.02, barkDark));
    }
  }

  // ---------- the heart ----------
  const heart = emberShrine(1.25, true);
  heart.group.position.set(C.x, 0, C.z);
  group.add(heart.group);
  blockers.push({ x: C.x, z: C.z, r: 2.3 });

  // ---------- light from above: a pale shaft through a crack where the tree split ----------
  const shaftGeo = new THREE.CylinderGeometry(2.2, 4.2, 26, 16, 1, true);
  const sp = shaftGeo.attributes.position as THREE.BufferAttribute, shaftA: number[] = [];
  for (let i = 0; i < sp.count; i++) shaftA.push(Math.max(0, Math.min(1, (sp.getY(i) + 13) / 26)));
  shaftGeo.setAttribute('aT', new THREE.Float32BufferAttribute(shaftA, 1));
  const shaftMat = new THREE.ShaderMaterial({
    transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, side: THREE.DoubleSide, fog: false,
    uniforms: { uTime: { value: 0 } },
    vertexShader: 'attribute float aT; varying float vT; varying vec3 vN; varying vec3 vV; void main(){ vT=aT; vec4 w = modelViewMatrix*vec4(position,1.0); vN = normalize(normalMatrix*normal); vV = normalize(-w.xyz); gl_Position = projectionMatrix*w; }',
    fragmentShader: 'uniform float uTime; varying float vT; varying vec3 vN; varying vec3 vV; void main(){ float edge = pow(abs(dot(vN, vV)), 1.6); float a = edge * (0.05 + 0.13 * vT) * (0.85 + 0.15*sin(uTime*0.7 + vT*6.0)); gl_FragColor = vec4(vec3(0.62,0.72,0.86)*a, 1.0); }',
  });
  const shaft = new THREE.Mesh(shaftGeo, shaftMat);
  const SH = { x: C.x + 6, z: C.z + 4 };
  shaft.position.set(SH.x, 12, SH.z); shaft.rotation.z = 0.14; shaft.rotation.x = -0.08;
  group.add(shaft);
  const pool = new THREE.Mesh(new THREE.CircleGeometry(3.6, 32).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ map: (glowT ??= glowTex()), color: '#7f93ad', transparent: true, opacity: 0.35, blending: THREE.AdditiveBlending, depthWrite: false }));
  pool.position.set(SH.x - 1.6, 0.04, SH.z); group.add(pool);
  const skyLight = new THREE.SpotLight('#a9bbd6', 60, 40, 0.32, 0.7, 1.2);
  skyLight.position.set(SH.x + 3.2, 26, SH.z - 1.5); skyLight.target.position.set(SH.x - 1.6, 0, SH.z);
  group.add(skyLight, skyLight.target);
  // dust turning in the shaft
  const MOTES = 70, mpos = new Float32Array(MOTES * 3);
  for (let i = 0; i < MOTES; i++) mpos.set([SH.x + R(-2.5, 2.5), R(0.3, 12), SH.z + R(-2.5, 2.5)], i * 3);
  const motesGeo = new THREE.BufferGeometry(); motesGeo.setAttribute('position', new THREE.BufferAttribute(mpos, 3));
  const motes = new THREE.Points(motesGeo, new THREE.PointsMaterial({ color: '#cdd8e8', size: 0.07, transparent: true, opacity: 0.55, depthWrite: false }));
  group.add(motes);

  // ---------- embers rising from the heart ----------
  const EMB = 60, epos = new Float32Array(EMB * 3), eseed = Array.from({ length: EMB }, () => [R(0, 1), R(0.4, 1.6), R(0, 6.3)]);
  const embGeo = new THREE.BufferGeometry(); embGeo.setAttribute('position', new THREE.BufferAttribute(epos, 3));
  const embers = new THREE.Points(embGeo, new THREE.PointsMaterial({ color: '#ff9a4a', size: 0.11, transparent: true, opacity: 0.9, blending: THREE.AdditiveBlending, depthWrite: false }));
  group.add(embers);

  // ---------- braziers round the cavern: iron bowls with low flames ----------
  const braziers: Hollow['braziers'] = [];
  const iron = mat('#26221f', { metalness: 0.6, roughness: 0.55 });
  for (let i = 0; i < 6; i++) {
    const a = (i / 6) * Math.PI * 2 + Math.PI / 6;
    const x = C.x + Math.cos(a) * 11, z = C.z + Math.sin(a) * 11;
    const b = new THREE.Group();
    prop('iron_brazier', b, 0, 0, 0, { scale: 1.2, rotY: a });
    const flame = new THREE.Mesh(new THREE.ConeGeometry(0.2, 0.6, 6), new THREE.MeshBasicMaterial({ color: '#ffb35c', transparent: true, opacity: 0.55, blending: THREE.AdditiveBlending, depthWrite: false }));
    flame.position.y = 1.6; b.add(flame);
    const h = halo('#ff8a3a', 2.6); h.position.y = 1.8; b.add(h);
    b.position.set(x, 0, z); b.castShadow = true;
    group.add(b);
    braziers.push({ x, y: 1.9, z, flame });
    blockers.push({ x, z, r: 0.6 });
  }

  // ---------- the camp: bedrolls by the fire, the merchant's crates, candles, pale cave mushrooms ----------
  const cloth = [mat('#5a3a2a'), mat('#3e4a52'), mat('#4e4232')], wax = mat('#d9cbb0');
  for (const [a, d] of [[2.2, 6.2], [2.75, 6.6], [0.75, 6.4]] as const) {
    const x = C.x + Math.cos(a) * d, z = C.z + Math.sin(a) * d;
    const roll = new THREE.Mesh(new THREE.BoxGeometry(0.9, 0.16, 2.0), cloth[Math.floor(rng() * 3)]);
    roll.position.set(x, 0.08, z); roll.rotation.y = -a + Math.PI / 2; roll.receiveShadow = true; group.add(roll);
    const pillow = new THREE.Mesh(new THREE.CylinderGeometry(0.22, 0.22, 0.85, 7).rotateZ(Math.PI / 2), cloth[2]);
    pillow.position.set(x + Math.cos(a) * 0.85, 0.22, z + Math.sin(a) * 0.85); pillow.rotation.y = -a + Math.PI / 2; group.add(pillow);
  }
  // Pip's stall: Blender props (blender/assets/props.py)
  const PIP = { x: C.x + 6.8, z: C.z + 2.2 };
  prop('crate', group, PIP.x + 1.4, 0, PIP.z - 0.7, { rotY: 0.3 });
  prop('crate', group, PIP.x + 1.5, 0, PIP.z + 0.4, { rotY: -0.2, scale: 0.85 });
  prop('crate', group, PIP.x + 1.45, 0.82, PIP.z - 0.5, { rotY: 0.9, scale: 0.65 });
  prop('barrel', group, PIP.x + 0.6, 0, PIP.z - 1.5, { rotY: 1 });
  prop('barrel', group, PIP.x + 1.3, 0, PIP.z + 1.5, { rotY: 2, scale: 0.9 });
  prop('table', group, PIP.x - 1.0, 0, PIP.z, { rotY: Math.PI / 2 });
  prop('health_potion', group, PIP.x - 1.05, 0.79, PIP.z - 0.45, { rotY: 0.4 });
  prop('mana_potion', group, PIP.x - 0.95, 0.79, PIP.z - 0.1, { rotY: 1.1 });
  prop('stamina_potion', group, PIP.x - 1.1, 0.79, PIP.z + 0.25, { rotY: 2 });
  prop('coin_pouch', group, PIP.x - 0.9, 0.79, PIP.z + 0.6, { rotY: 0.6, scale: 0.7 });
  prop('lantern', group, PIP.x + 1.45, 1.36, PIP.z - 0.1, {});
  const lantern = halo('#ffbf6a', 1.6); lantern.position.set(PIP.x + 1.45, 1.6, PIP.z - 0.1); group.add(lantern);
  blockers.push({ x: PIP.x - 1.0, z: PIP.z, r: 0.75 });
  // Bram's forge across the fire: anvil, a rack of blades, a brazier for the coals
  prop('anvil', group, SMITH.x + 1.1, 0, SMITH.z + 0.2, { rotY: 1.2 });
  prop('weapon_rack', group, SMITH.x - 1.2, 0, SMITH.z - 0.9, { rotY: 0.9 });
  prop('iron_brazier', group, SMITH.x - 0.4, 0, SMITH.z + 1.5, { scale: 0.9 });
  const forge = halo('#ff7a2a', 2.2); forge.position.set(SMITH.x - 0.4, 1.2, SMITH.z + 1.5); group.add(forge);
  blockers.push({ x: SMITH.x + 1.1, z: SMITH.z + 0.2, r: 0.55 }, { x: SMITH.x - 1.2, z: SMITH.z - 0.9, r: 0.8 }, { x: SMITH.x - 0.4, z: SMITH.z + 1.5, r: 0.5 });
  // the heart: candle clusters left by those who woke here before you
  prop('candle_cluster', group, C.x + 2.6, 0, C.z - 1.6, { rotY: 0.5 });
  prop('candle_cluster', group, C.x - 2.4, 0, C.z - 1.9, { rotY: 2.1, scale: 0.85 });
  prop('candle_cluster', group, C.x + 0.4, 0, C.z + 3.0, { rotY: 4, scale: 0.9 });
  // torn banners each side of the way out
  prop('banner_tattered', group, C.x - 3.2, 0, C.z - C.r + 2.2, { rotY: 0.3, scale: 1.3 });
  prop('banner_tattered', group, C.x + 3.2, 0, C.z - C.r + 2.2, { rotY: Math.PI - 0.3, scale: 1.3 });
  // the ones who did not make it out
  prop('bone_pile', group, C.x - 8.5, 0, C.z + 6.5, { rotY: 1.3 });
  prop('grave_marker', group, C.x + 9.2, 0, C.z + 6.2, { rotY: -2.2 });
  prop('grave_marker', group, C.x + 10.1, 0, C.z + 4.4, { rotY: -1.9, scale: 0.9 });
  blockers.push({ x: PIP.x + 1.45, z: PIP.z, r: 1.1 });
  for (let i = 0; i < 9; i++) {
    const a = R(0, Math.PI * 2), d = R(2.9, 3.4);
    const h = R(0.18, 0.45), x = C.x + Math.cos(a) * d, z = C.z + Math.sin(a) * d;
    const cnd = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.06, h, 6), wax); cnd.position.set(x, h / 2, z); group.add(cnd);
    const f = halo('#ffb060', 0.45); f.position.set(x, h + 0.08, z); group.add(f);
  }
  const capMat = new THREE.MeshStandardMaterial({ color: '#9fd8d0', emissive: '#3fb0a6', emissiveIntensity: 1.2, roughness: 0.6 });
  for (let i = 0; i < 26; i++) {
    const a = R(0, Math.PI * 2);
    if (Math.abs(((a - gapA + Math.PI * 3) % (Math.PI * 2)) - Math.PI) < 0.4) continue;
    const d = R(C.r - 1.6, C.r - 0.4), s = R(0.08, 0.2), x = C.x + Math.cos(a) * d, z = C.z + Math.sin(a) * d;
    const stem = new THREE.Mesh(new THREE.CylinderGeometry(s * 0.25, s * 0.3, s * 1.6, 5), wax); stem.position.set(x, s * 0.8, z); group.add(stem);
    const cap = new THREE.Mesh(new THREE.SphereGeometry(s, 7, 4, 0, Math.PI * 2, 0, Math.PI / 2), capMat); cap.position.set(x, s * 1.6, z); group.add(cap);
    if (i % 4 === 0) { const g = halo('#5fd6c8', 1.4); g.position.set(x, s * 1.6, z); group.add(g); }
  }

  // ---------- the tunnel: rock walls either side, roots across, climbing toward the light ----------
  const curve = new THREE.CatmullRomCurve3(PATH.map(([x, z]) => new THREE.Vector3(x, hollowGround(x, z), z)));
  const L = curve.getLength(), steps = Math.ceil(L / 1.6);
  const tFloor: number[] = [], tCol: number[] = [], tIdx: number[] = [];
  const tA = new THREE.Color('#2e2722'), tB = new THREE.Color('#3d342a');
  for (let i = 0; i <= steps; i++) {
    const t = i / steps, p = curve.getPointAt(t), tg = curve.getTangentAt(t);
    const nx = -tg.z, nz = tg.x, nl = Math.hypot(nx, nz) || 1;
    for (const s of [-1, 1]) {
      const w = (HALF + 1.4) * s;
      tFloor.push(p.x + (nx / nl) * w, p.y - 0.02 + (Math.abs(s) * 0.4), p.z + (nz / nl) * w);
      tCol.push(...tA.clone().lerp(tB, t).toArray());
    }
    tFloor.push(p.x, p.y - 0.02, p.z); tCol.push(...tB.clone().lerp(new THREE.Color('#5a5650'), t * t).toArray());
    if (i < steps) {
      const a = i * 3; // left, right, centre
      tIdx.push(a, a + 2, a + 3, a + 2, a + 5, a + 3, a + 2, a + 1, a + 5, a + 1, a + 4, a + 5);
    }
  }
  const tGeo = new THREE.BufferGeometry();
  tGeo.setAttribute('position', new THREE.Float32BufferAttribute(tFloor, 3));
  tGeo.setAttribute('color', new THREE.Float32BufferAttribute(tCol, 3));
  tGeo.setIndex(tIdx); tGeo.computeVertexNormals();
  const tunnelFloor = new THREE.Mesh(tGeo, new THREE.MeshStandardMaterial({ vertexColors: true, roughness: 0.95, side: THREE.DoubleSide }));
  tunnelFloor.receiveShadow = true; group.add(tunnelFloor);
  for (let i = 0; i <= steps; i++) {
    const t = i / steps, p = curve.getPointAt(t), tg = curve.getTangentAt(t);
    const nx = -tg.z, nz = tg.x, nl = Math.hypot(nx, nz) || 1;
    for (const s of [-1, 1]) {
      const w = (HALF + R(1.3, 2.0)) * s;
      rock(group, rng() < 0.4 ? stone2 : stone, p.x + (nx / nl) * w, p.y + R(0.6, 1.2), p.z + (nz / nl) * w, R(1.5, 2.2), R(0.9, 1.25));
      if (rng() < 0.5) rock(group, stone2, p.x + (nx / nl) * (w + 2.2 * s), p.y + R(1.2, 2), p.z + (nz / nl) * (w + 2.2 * s), R(1.8, 2.4), 1.1);
    }
    // a root arches over the path now and then (high enough for the camera to see under)
    if (i % 6 === 3) {
      const a = new THREE.Vector3(p.x + (nx / nl) * (HALF + 1.5), p.y + 3, p.z + (nz / nl) * (HALF + 1.5));
      const b2 = new THREE.Vector3(p.x - (nx / nl) * (HALF + 1.5), p.y + 3.4, p.z - (nz / nl) * (HALF + 1.5));
      const mid = a.clone().lerp(b2, 0.5); mid.y += 2.2;
      group.add(root([a, mid, b2], 0.32, 0.22, bark));
    }
  }
  for (let i = 1; i <= 4; i++) {
    const t = i / 5, p = curve.getPointAt(t), tg = curve.getTangentAt(t), s = i % 2 ? 1 : -1;
    const nx = -tg.z * s, nz = tg.x * s, nl = Math.hypot(nx, nz) || 1;
    const x = p.x + (nx / nl) * (HALF + 0.3), z = p.z + (nz / nl) * (HALF + 0.3);
    const pole = new THREE.Mesh(new THREE.CylinderGeometry(0.07, 0.09, 1.9, 5), iron); pole.position.set(x, p.y + 0.95, z); group.add(pole);
    const flame = new THREE.Mesh(new THREE.ConeGeometry(0.2, 0.6, 6), new THREE.MeshBasicMaterial({ color: '#ffb35c', transparent: true, opacity: 0.85, blending: THREE.AdditiveBlending, depthWrite: false }));
    flame.position.set(x, p.y + 2.15, z); group.add(flame);
    const h = halo('#ff8a3a', 2.2); h.position.set(x, p.y + 2.1, z); group.add(h);
    braziers.push({ x, y: p.y + 2.2, z, flame: flame });
    blockers.push({ x, z, r: 0.3 });
  }
  for (const [t, side, kind] of [[0.18, 1, 'bone_pile'], [0.42, -1, 'grave_marker'], [0.63, 1, 'bone_pile'], [0.8, -1, 'bone_pile']] as const) {
    const p = curve.getPointAt(t), tg = curve.getTangentAt(t);
    const nx = -tg.z * side, nz = tg.x * side, nl = Math.hypot(nx, nz) || 1;
    prop(kind, group, p.x + (nx / nl) * (HALF - 0.5), p.y - 0.05, p.z + (nz / nl) * (HALF - 0.5), { rotY: t * 9, scale: 0.8 });
  }
  // the mouth: the light you walk toward
  const end = curve.getPointAt(1);
  const glare = new THREE.Mesh(new THREE.PlaneGeometry(9, 7), new THREE.MeshBasicMaterial({ map: (glowT ??= glowTex()), color: '#dfe7f2', transparent: true, opacity: 0.9, blending: THREE.AdditiveBlending, depthWrite: false, fog: false }));
  glare.position.set(end.x, end.y + 2.6, end.z - 1.2); group.add(glare);
  const mouthLight = new THREE.PointLight('#c9d6ea', 40, 26, 1.4);
  mouthLight.position.set(end.x, end.y + 3, end.z + 1.5); group.add(mouthLight);
  const fogGlow = halo('#b9c7da', 14); fogGlow.position.set(end.x, end.y + 2, end.z - 0.5); group.add(fogGlow);

  return {
    group, heart, braziers,
    update(t, heroNear) {
      heart.update(t, heroNear);
      shaftMat.uniforms.uTime.value = t;
      for (let i = 0; i < EMB; i++) {
        const [o, sp2, ph] = eseed[i];
        const k = (t * 0.18 * sp2 + o) % 1;
        const r = 0.4 + k * 2.2;
        epos[i * 3] = C.x + Math.cos(ph + t * 0.4) * r * (0.6 + Math.sin(ph) * 0.4);
        epos[i * 3 + 1] = 2.4 + k * 9;
        epos[i * 3 + 2] = C.z + Math.sin(ph + t * 0.4) * r;
      }
      embGeo.attributes.position.needsUpdate = true;
      (embers.material as THREE.PointsMaterial).opacity = 0.9;
      for (let i = 0; i < MOTES; i++) {
        mpos[i * 3 + 1] -= 0.004 + (i % 5) * 0.001;
        mpos[i * 3] += Math.sin(t * 0.3 + i) * 0.003;
        if (mpos[i * 3 + 1] < 0.2) mpos[i * 3 + 1] = 12;
      }
      motesGeo.attributes.position.needsUpdate = true;
      for (const b of braziers) b.flame.scale.set(1, 1 + Math.sin(t * 11 + b.x) * 0.18 + Math.sin(t * 17 + b.z) * 0.1, 1);
      mouthLight.intensity = 34 + Math.sin(t * 0.8) * 4;
    },
  };
}
