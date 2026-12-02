// Readability at the gameplay camera (rust look only).
//
// From the high camera the hero is ~80 px tall and painted in soot, rust and iron, the same colours as the ground.
// Nothing here brightens the paint or adds shine. Instead, like the rim light a 90s cutscene painter would add:
//   1. a thin view-dependent rim: surfaces that turn away from the camera (the silhouette) pick up a little cold light,
//      so the figure gets a pale edge against the dark ground. Hero strongest, then bosses, elites, plain monsters.
//   2. a touch more self-light on the hero at night and underground.
//   3. a soft dark contact blob under every fighter, so the feet sit on the ground instead of floating in mud.
//   4. held props scale up a little with camera distance (gear.ts GEAR_VIEW), blades true size in close-ups.
import * as THREE from 'three';
import { GEAR_VIEW } from './gear';

/** Shared by every rim material: how dark the world is right now (0 day .. 1 night or underground). */
const shared = { uDark: { value: 0 } };

export type Rank = 'hero' | 'mob' | 'elite' | 'boss';
/** Rim strength, by day and by dark, and its colour (linear). The hero gets a slight warm-bone rim, monsters a cold one. */
const RIM: Record<Rank, { day: number; dark: number; color: string; self: number }> = {
  hero: { day: 0.5, dark: 0.85, color: '#d9d0c0', self: 0.22 },
  boss: { day: 0.42, dark: 0.7, color: '#c8a090', self: 0.08 },
  elite: { day: 0.36, dark: 0.6, color: '#b8c4d8', self: 0.06 },
  mob: { day: 0.24, dark: 0.42, color: '#9eaac0', self: 0.04 },
};

/** Exposed for the debug console. */
export const LOOK_TUNE = { RIM, pow: 2.4, blob: 0.55, propNear: 5.5, propFar: 10, propGrow: 0.24 };

type RimMat = THREE.MeshStandardMaterial & { userData: { hlRim?: { uRimDay: { value: number }; uRimDark: { value: number }; uRimCol: { value: THREE.Color }; uSelf: { value: number } } } };

/** Give one material the rim (idempotent; chains any shader changes it already has). */
function rimMaterial(m: THREE.Material, rank: Rank) {
  const mt = m as RimMat;
  if (!(mt as THREE.MeshStandardMaterial).isMeshStandardMaterial) return;
  const r = RIM[rank];
  if (mt.userData.hlRim) {
    mt.userData.hlRim.uRimDay.value = r.day; mt.userData.hlRim.uRimDark.value = r.dark;
    mt.userData.hlRim.uRimCol.value.set(r.color); mt.userData.hlRim.uSelf.value = r.self;
    return;
  }
  const u = { uRimDay: { value: r.day }, uRimDark: { value: r.dark }, uRimCol: { value: new THREE.Color(r.color) }, uSelf: { value: r.self } };
  mt.userData.hlRim = u;
  const prev = mt.onBeforeCompile, prevKey = mt.customProgramCacheKey;
  const had = prev !== THREE.Material.prototype.onBeforeCompile;
  mt.onBeforeCompile = (sh, gl) => {
    if (had) prev.call(mt, sh, gl);
    Object.assign(sh.uniforms, u, shared);
    sh.fragmentShader = sh.fragmentShader
      .replace('#include <common>', '#include <common>\nuniform float uRimDay, uRimDark, uSelf, uDark;\nuniform vec3 uRimCol;')
      .replace('#include <emissivemap_fragment>', `#include <emissivemap_fragment>
        {
          vec3 vd = normalize(vViewPosition);
          float ndv = clamp(dot(normal, vd), 0.0, 1.0);
          // the silhouette edge, a little heavier on top (light from above and behind), never on faces turned to us
          float rim = pow(1.0 - ndv, ${LOOK_TUNE.pow.toFixed(2)}) * (0.7 + 0.3 * clamp(normal.y * 0.5 + 0.5, 0.0, 1.0));
          float k = mix(uRimDay, uRimDark, uDark);
          // tinted by the paint, so rust stays rust and cloth stays cloth: an edge, not a coat of gloss
          totalEmissiveRadiance += uRimCol * mix(vec3(0.55), diffuseColor.rgb * 2.2, 0.5) * rim * k;
          totalEmissiveRadiance += diffuseColor.rgb * uSelf * uDark;
        }`);
  };
  const base = had && prevKey !== THREE.Material.prototype.customProgramCacheKey ? prevKey.call(mt) : '';
  mt.customProgramCacheKey = () => `${base}|hl-rim`;
  mt.needsUpdate = true;
}

let blobTex: THREE.Texture | null = null;
function blobTexture() {
  if (blobTex) return blobTex;
  const c = document.createElement('canvas');
  c.width = c.height = 64;
  const g = c.getContext('2d')!;
  const gr = g.createRadialGradient(32, 32, 2, 32, 32, 31);
  gr.addColorStop(0, 'rgba(0,0,0,1)');
  gr.addColorStop(0.45, 'rgba(0,0,0,0.75)');
  gr.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = gr;
  g.fillRect(0, 0, 64, 64);
  blobTex = new THREE.CanvasTexture(c);
  return blobTex;
}
const blobGeo = new THREE.PlaneGeometry(1, 1).rotateX(-Math.PI / 2);
/** A soft dark disc on the ground under a fighter (child of its root, which stands on the ground). */
export function contactBlob(root: THREE.Object3D, radius: number, opacity = LOOK_TUNE.blob) {
  if (root.getObjectByName('hl-blob')) return;
  const m = new THREE.Mesh(blobGeo, new THREE.MeshBasicMaterial({ map: blobTexture(), color: '#000000', transparent: true, opacity, depthWrite: false, polygonOffset: true, polygonOffsetFactor: -2, polygonOffsetUnits: -2 }));
  m.name = 'hl-blob';
  m.scale.set(radius * 2, 1, radius * 2);
  m.position.y = 0.04;
  m.renderOrder = 1;
  m.frustumCulled = false;
  m.castShadow = false;
  m.receiveShadow = false;
  root.add(m);
}

/** A monster or boss: rim by rank and a contact blob of its size. `root` must stand on the ground. */
export function enemyLook(root: THREE.Object3D, rank: Exclude<Rank, 'hero'>, radius: number) {
  root.traverse((o) => {
    const m = o as THREE.Mesh;
    if (!m.isMesh || m.name === 'hl-blob' || m.name === 'eliteAura') return;
    for (const mt of Array.isArray(m.material) ? m.material : [m.material]) rimMaterial(mt, rank);
  });
  contactBlob(root, (radius * 1.25) / Math.max(0.05, root.scale.x), rank === 'mob' ? 0.45 : 0.55);
}

let lastModel: THREE.Object3D | null = null;
const _a = new THREE.Vector3(), _b = new THREE.Vector3();
/**
 * Once per frame, after the hero's animation and gear update. `dark` is 0 by day and 1 at night or underground.
 * Re-applies the rim when the hero model was swapped (armour tier, class), sets the shared darkness and the prop scale.
 */
export function updateHeroLook(root: THREE.Object3D, model: THREE.Object3D, camera: THREE.Camera, dark: number, blocking: boolean) {
  if (model !== lastModel) {
    lastModel = model;
    model.traverse((o) => {
      const m = o as THREE.Mesh;
      if (!m.isMesh || m.name.startsWith('gear-')) return;
      for (const mt of Array.isArray(m.material) ? m.material : [m.material]) rimMaterial(mt, 'hero');
    });
    contactBlob(root, 0.62, LOOK_TUNE.blob);
  }
  shared.uDark.value = THREE.MathUtils.clamp(dark, 0, 1);
  // props: true size up close, up to ~24% bigger at the gameplay camera
  const d = _a.setFromMatrixPosition(camera.matrixWorld).distanceTo(_b.setFromMatrixPosition(root.matrixWorld));
  const T = LOOK_TUNE;
  GEAR_VIEW.far = THREE.MathUtils.smoothstep(d, T.propNear, T.propFar);
  GEAR_VIEW.scale = 1 + T.propGrow * GEAR_VIEW.far;
  GEAR_VIEW.guard += ((blocking ? 1 : 0) - GEAR_VIEW.guard) * 0.25;
}
