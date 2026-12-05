import './style.css';
import { icon, hydrateIcons, installIconVars } from './icons';
installIconVars();
hydrateIcons();
import * as THREE from 'three';
import { ARENA, SIZE, VILLAGE, buildWorld, collide as worldCollide, groundY as worldGroundY, walkable as worldWalkable, pathX } from './world';
import { DUNGEONS, TILE, buildDungeon, makeDepthsDef, caveEntrance, crackedBoulder, fountain, loreStone, pushBox, sealGate, type Dungeon, type Level } from './places';
import { marker, tint, warden, type Model } from './models';
import { malgrath } from './malgrath';
import { cdMob, cdProp, type CdId } from './cdmobs';
import { loadAi, aiReady, aiAsset, loadBeast, beastReady, makeBeast, type BeastKind } from './aimodels';
import { Knight, PALETTES, loadKnight, type KnightAsset, type Outfit } from './knight';
import { animateBlade, bladeFor, makeBlade } from './swords';
import { closeFists } from './herohands';
import { GearRig, GEAR_TUNE, loadGear, shieldFor, weaponFor } from './gear';
import { CLASSES, CLASS_IDS, classFromQuery, classOfSave, type HeroClass } from './classes';
import { addGrips, accentTier, GRIP_TUNE } from './grips';
import { heroMoves, MOVE_TIMING } from './moves';
import { HeroKit } from './heroskills';
import { initVfx, updateVfx, clearVfx, vfxHooks, vfxStats, hitSpark, shards as fxShards } from './vfx';
import { openClassPicker } from './classpick';
import { actionOf, caps, controlsEditorHTML, controlsListHTML, firstKey, isDown, isListening, keyShort, keysOf, mouseCap, onKeysChanged, wireControlsEditor, cancelListening, type Action, type Names } from './controls';
import { paintTier, tierAccent, HERO_TIERS, tierCanvases } from './herotiers';
import { grimCast, grimWarden } from './castlook';
import { enemyLook, updateHeroLook } from './herolook';
import { animeVillager, backSword } from './anime';
import { online, tick, signIn, signUp, signOut, fetchMe, cloudSave, createParty, joinParty, leaveParty, useToken } from './online';
import { EffectComposer } from 'three/examples/jsm/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/examples/jsm/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/examples/jsm/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/examples/jsm/postprocessing/OutputPass.js';
import { ShaderPass } from 'three/examples/jsm/postprocessing/ShaderPass.js';
import { BokehPass } from 'three/examples/jsm/postprocessing/BokehPass.js';
import { RoomEnvironment } from 'three/examples/jsm/environments/RoomEnvironment.js';
import { makeRenderer, envMap, gpuSky, gpuBeam } from './gpu';
import { Particles, audioStart, isMuted, kitSfx, matOf, musicTick, setMusic, sfx, soundProbe, toggleMute, weatherSfx } from './fx';
import { createStorm } from './storm';
import { prop, animProp, updateProps, preloadProps } from './props3d';
import { addMapProps, drawFrame, drawInk, inkText, paintHollow, paintValley, type MapCam, type MapSheet } from './mapart';
import { HEART, HOLLOW, HOLLOW_RIM_Z, HOLLOW_TUNNEL, HOLLOW_ENTRY, HOLLOW_EXIT, HOLLOW_WAKE, SMITH, buildHollow, emberShrine, hollowCollide, hollowGround, hollowWalkable, inHollow, type EmberShrine } from './hollow';
import { POWERS, RARITY, SLOTS, SLOT_ICON, SLOT_NAMES, STAT_TEXT, isItem, makeItem, salvageValue, score, totals, type Item, type Slot, type Stat, type Totals } from './loot';

const $ = (id: string) => document.getElementById(id)!;
const rand = (a: number, b: number) => a + Math.random() * (b - a);
const clamp = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v));
const angLerp = (a: number, b: number, t: number) => {
  let d = ((b - a + Math.PI) % (Math.PI * 2)) - Math.PI;
  if (d < -Math.PI) d += Math.PI * 2;
  return a + d * t;
};
const ease = (k: number) => 1 - Math.pow(1 - clamp(k, 0, 1), 3);

// =====================================================================
// Renderer, scene, lights
// =====================================================================
const canvas = $('c') as HTMLCanvasElement;
const mobile = matchMedia('(pointer: coarse)').matches;
// Engine Lab: ?gpu=webgpu runs the next-gen WebGPU engine; otherwise (or if unsupported) the classic WebGL one
const { renderer, engine } = await makeRenderer(canvas, mobile);
document.documentElement.dataset.engine = engine;
renderer.setPixelRatio(Math.min(devicePixelRatio, mobile ? 1.5 : 2));
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = THREE.PCFSoftShadowMap;
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 0.88;

const scene = new THREE.Scene();
scene.fog = new THREE.Fog('#9fd3f2', 55, 185);
scene.background = new THREE.Color('#9fd3f2');
const camera = new THREE.PerspectiveCamera(55, 1, 0.1, 700);
// Reflections for the knight's steel and gold
scene.environment = envMap(renderer, engine, new RoomEnvironment());
scene.environmentIntensity = 0.7;

// Post-processing: bloom for glowing things, then a soft cinematic grade
// (WebGPU skips these for now: its glow and color grade come in a later Engine Lab step)
const composer = engine === 'webgl' ? new EffectComposer(renderer, new THREE.WebGLRenderTarget(1, 1, { type: THREE.HalfFloatType, samples: mobile ? 0 : 4 })) : null;
composer?.addPass(new RenderPass(scene, camera));
const bloom = new UnrealBloomPass(new THREE.Vector2(256, 256), 0.55, 0.5, 1.15);
composer?.addPass(bloom);
composer?.addPass(new OutputPass());
// The rust look draws the scene straight into a small buffer (2x2 samples per chunky pixel) and the browser
// blows it up with nearest-neighbour, so every chunky pixel is a whole number of real screen pixels.
// (Read from the address here because HERO_X is set later, after an await.)
const PIXEL_LOOK = engine === 'webgl' && new URLSearchParams(location.search).get('look') !== 'old';
type Picture = 'chunky' | 'crisp' | 'sharp';
const PICTURE_KEY = 'embervale-picture';
/** Chunky pixels along the screen's mean side, sqrt(w * h): 1280x720 gets 3 / 2 / 1 px cells at device scale 1. */
const PICTURE_GRID: Record<Picture, number> = { chunky: 320, crisp: 480, sharp: 720 };
let picture: Picture = 'crisp';
try { const v = localStorage.getItem(PICTURE_KEY); if (v && v in PICTURE_GRID) picture = v as Picture; } catch { /* private mode */ }
if (PIXEL_LOOK) canvas.style.imageRendering = 'pixelated'; // scale the small buffer up without smearing
const grade = new ShaderPass({
  uniforms: { tDiffuse: { value: null }, uVig: { value: 0.42 }, uSat: { value: 1.04 }, uRust: { value: 0 }, uRes: { value: new THREE.Vector2(1280, 720) }, uCell: { value: 3 } },
  vertexShader: 'varying vec2 vUv; void main(){ vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
  fragmentShader: `uniform sampler2D tDiffuse; uniform float uVig; uniform float uSat; uniform float uRust; uniform vec2 uRes; uniform float uCell; varying vec2 vUv;
    float bayer(vec2 p){ vec2 q = floor(mod(p, 4.0)); float i = q.x + q.y * 4.0;
      float v = i < 0.5 ? 0. : i < 1.5 ? 8. : i < 2.5 ? 2. : i < 3.5 ? 10. : i < 4.5 ? 12. : i < 5.5 ? 4. : i < 6.5 ? 14. : i < 7.5 ? 6. : i < 8.5 ? 3. : i < 9.5 ? 11. : i < 10.5 ? 1. : i < 11.5 ? 9. : i < 12.5 ? 15. : i < 13.5 ? 7. : i < 14.5 ? 13. : 5.;
      return v / 16.0 - 0.5; }
    void main(){
      // the "rust" look: one chunky pixel = uCell x uCell buffer pixels (1 or 2), read at its centre, where the
      // linear filter averages its 2x2 samples; uRes is the buffer size. The browser scales it up pixel-exact.
      vec2 uv = vUv; vec2 cellId = floor(gl_FragCoord.xy / uCell);
      if (uRust > 0.5) uv = (cellId + 0.5) * uCell / uRes;
      vec4 c = texture2D(tDiffuse, uv);
      float l = dot(c.rgb, vec3(0.2126, 0.7152, 0.0722));
      c.rgb = mix(vec3(l), c.rgb, uSat);
      c.rgb = (c.rgb - 0.5) * 1.12 + 0.5;
      c.rgb *= vec3(1.03, 1.0, 0.95); // a touch warmer
      float d = distance(vUv, vec2(0.5));
      c.rgb *= 1.0 - uVig * smoothstep(0.3, 0.85, d);
      if (uRust > 0.5) { // grim, rusty, low-colour: faded, cold shadows, warm highlights, 5-bit dithered colour
        float l2 = dot(c.rgb, vec3(0.2126, 0.7152, 0.0722));
        c.rgb = mix(vec3(l2), c.rgb, 0.62);
        c.rgb = mix(c.rgb * vec3(0.66, 0.76, 1.0) + vec3(0.004, 0.008, 0.02), c.rgb * vec3(1.04, 0.96, 0.86), smoothstep(0.05, 0.55, l2));
        c.rgb = pow(max(c.rgb, 0.0), vec3(1.06));
        c.rgb = floor(c.rgb * 31.0 + 0.5 + bayer(cellId)) / 31.0;
      }
      gl_FragColor = c;
    }`,
});
composer?.addPass(grade);

// Film mode only: a camera lens that keeps the subject sharp and softly blurs what is nearer or further away.
let lens: BokehPass | null = null;
function cineLens(focus: number, aperture: number) {
  if (!composer) return;
  if (!lens) { lens = new BokehPass(scene, camera, { focus, aperture, maxblur: 0.011 }); composer.insertPass(lens, 1); }
  const u = lens.uniforms as Record<string, { value: number }>;
  u.focus.value = focus; u.aperture.value = aperture;
}

// Gradient sky with a sun
const skyMat = new THREE.ShaderMaterial({
  side: THREE.BackSide, depthWrite: false, fog: false,
  uniforms: { top: { value: new THREE.Color('#3f86d8') }, horizon: { value: new THREE.Color('#bfe3f7') }, sunDir: { value: new THREE.Vector3(0, 1, 0) }, sunColor: { value: new THREE.Color('#fff2d0') } },
  vertexShader: 'varying vec3 vDir; void main(){ vDir = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
  fragmentShader: `uniform vec3 top; uniform vec3 horizon; uniform vec3 sunDir; uniform vec3 sunColor; varying vec3 vDir;
    void main(){
      float h = max(vDir.y, 0.0);
      vec3 col = mix(horizon, top, pow(h, 0.55));
      if (vDir.y < 0.0) col = horizon * 0.9;
      float s = max(dot(normalize(vDir), normalize(sunDir)), 0.0);
      col += sunColor * (pow(s, 900.0) * 3.0 + pow(s, 12.0) * 0.25);
      gl_FragColor = vec4(col, 1.0);
    }`,
});
const skyDome = new THREE.Mesh(new THREE.SphereGeometry(450, 32, 16), skyMat);
skyDome.renderOrder = -1;
scene.add(skyDome);
if (engine === 'webgpu') await gpuSky(skyDome, skyMat);

/** Rust look: chunky-pixel size in real screen pixels (a whole number) and samples per chunky pixel side (2, or 1 to save time). */
function pictureFit() {
  const dw = innerWidth * devicePixelRatio, dh = innerHeight * devicePixelRatio;
  const cell = Math.max(1, Math.round(Math.sqrt(dw * dh) / PICTURE_GRID[picture]));
  const budget = [0, 0, 1.0e6, 2.4e6][gfx]; // most buffer pixels a 2x2-sampled picture may cost at this graphics level
  const k = (dw / cell) * (dh / cell) * 4 <= budget ? 2 : 1;
  return { cell, k, pr: (devicePixelRatio * k) / cell, rows: Math.round(dh / cell), cols: Math.round(dw / cell) };
}
let gfxReady = false; // resize() runs once before the graphics level below exists
function resize() {
  if (PIXEL_LOOK && gfxReady) {
    const f = pictureFit();
    renderer.setPixelRatio(f.pr);
    grade.uniforms.uCell.value = f.k;
    setSamples(f.k > 1 ? 0 : gfx >= 3 && !mobile ? 4 : 0); // 2x2 samples already smooth the edges
  }
  renderer.setSize(innerWidth, innerHeight, false);
  composer?.setPixelRatio(renderer.getPixelRatio()); // the composer keeps its own copy; without this a lower graphics level never shrank its buffers
  composer?.setSize(innerWidth, innerHeight);
  const buf = renderer.getDrawingBufferSize(new THREE.Vector2());
  grade.uniforms.uRes.value.set(buf.x, buf.y);
  bloom.resolution.set(innerWidth / 2, innerHeight / 2);
  camera.aspect = innerWidth / innerHeight;
  camera.fov = camera.aspect < 0.8 ? 70 : 55;
  camera.updateProjectionMatrix();
}
addEventListener('resize', resize);
resize();

// ---------- Graphics quality: Auto lowers it when the frame rate drops ----------
// 3 high · 2 medium · 1 low · 0 lowest
const GFX_KEY = 'embervale-gfx';
let gfxPick: 'auto' | '3' | '2' | '1' | '0' = 'auto';
try { gfxPick = (localStorage.getItem(GFX_KEY) as typeof gfxPick) || 'auto'; } catch { /* private mode */ }
let gfx = gfxPick === 'auto' ? (mobile ? 2 : 3) : Number(gfxPick);
function applyGfx() {
  const dpr = [0.75, 1, 1.5, 2][gfx];
  renderer.setPixelRatio(Math.min(devicePixelRatio, dpr));
  bloom.enabled = gfx >= 2;
  renderer.shadowMap.enabled = gfx >= 1;
  renderer.shadowMap.type = gfx >= 3 ? THREE.PCFSoftShadowMap : THREE.PCFShadowMap;
  const ms = gfx >= 3 ? 2048 : 1024;
  if (sun.shadow.mapSize.x !== ms) { sun.shadow.mapSize.set(ms, ms); sun.shadow.map?.dispose(); sun.shadow.map = null as unknown as THREE.WebGLRenderTarget; }
  if (!PIXEL_LOOK) setSamples(gfx >= 3 && !mobile ? 4 : 0); // (the rust look picks its own in resize)
  gfxReady = true;
  scene.traverse((o) => { const m = (o as THREE.Mesh).material as THREE.Material | undefined; if (m) m.needsUpdate = true; });
  resize();
}
/** The Picture setting: how big the rust look's chunky pixels are (saved on this device). */
function setPicture(p: Picture) {
  if (!(p in PICTURE_GRID)) return;
  picture = p;
  try { localStorage.setItem(PICTURE_KEY, p); } catch { /* ignore */ }
  resize();
}
function setSamples(want: number) {
  if (composer) for (const rt of [composer.renderTarget1, composer.renderTarget2] as THREE.WebGLRenderTarget[]) {
    if (rt.samples !== want) { rt.samples = want; rt.dispose(); }
  }
}
const fpsWin = { t: 0, n: 0, slow: 0 };
/** Called every frame while playing: drop a quality level after ~4 slow seconds. */
function autoGfx(realDt: number) {
  if (gfxPick !== 'auto' || gfx === 0) return;
  fpsWin.t += realDt; fpsWin.n++;
  if (fpsWin.t < 2) return;
  const fps = fpsWin.n / fpsWin.t;
  fpsWin.t = 0; fpsWin.n = 0;
  fpsWin.slow = fps < 42 ? fpsWin.slow + 1 : 0;
  if (fpsWin.slow >= 2) { gfx--; fpsWin.slow = 0; applyGfx(); }
}

const hemi = new THREE.HemisphereLight('#cfe3ff', '#3a4a2a', 1);
const sun = new THREE.DirectionalLight('#fff1d6', 2.4);
sun.castShadow = true;
sun.shadow.mapSize.set(mobile ? 1024 : 2048, mobile ? 1024 : 2048);
queueMicrotask(() => applyGfx());
Object.assign(sun.shadow.camera, { left: -32, right: 32, top: 32, bottom: -32, near: 1, far: 160 });
sun.shadow.bias = -0.0004;
sun.shadow.normalBias = 0.04;
const villageLight = new THREE.PointLight('#ffb35c', 0, 45, 1.2);
villageLight.position.set(VILLAGE.x, 5, VILLAGE.z);
const bossLight = new THREE.PointLight('#ff6a00', 0, 22, 1.5);
const fireLight = new THREE.PointLight('#ff7a1a', 0, 14, 1.5);
scene.add(hemi, sun, sun.target, villageLight, bossLight, fireLight);

const outdoor = new THREE.Group();
scene.add(outdoor);
// open clearings where the monster fields are (matches `zones` below)
const world = buildWorld(outdoor, [[-34, 46, 15], [34, 48, 15], [-32, -14, 14], [32, -18, 14], [0, -42, 8], [-62, -4, 12], [62, 30, 12], [-78, 58, 15]]);

// Load the Royal Knight (the player, and the base for other knights)
const knightAsset = await loadKnight((k) => { $('loadbar').style.width = `${Math.round(k * 100)}%`; }).catch((err) => {
  $('loadtext').textContent = 'Could not load the knight model. Please refresh the page.';
  throw err;
});
// The training-armor knight carries the full move set (roll, charge, combo): the AI-made characters borrow its animations.
const trainAsset = await loadKnight(() => {}, 'knight-training').catch(() => knightAsset);

// Armor tiers: the hero's look follows the armor you wear.
//   no armor / Common → Rust-Clad Scavenger · Magic → Iron-Bound · Rare → Oathkeeper · Legendary → Ember-Forged
//   (the names below are the earlier knight's, kept for ?look=old; the rust look takes its names from HERO_TIERS)
const TIERS = [
  { file: 'knight-training', name: 'Training Knight', note: 'Find better armor to rise in rank' },
  { file: 'knight-tier1', name: 'Steel Knight', note: 'Magic armor · Sword · Shield' },
  { file: 'knight-tier2', name: 'Royal Knight', note: 'Rare armor · Sword · Shield · Ember magic' },
  { file: 'knight-tier3', name: 'Obsidian Knight', note: 'Legendary armor · The valley fears you' },
];
// The rust-knight hero and the grim low-render look are the game's look now. ?look=old brings the earlier one back.
const HERO_X = new URLSearchParams(location.search).get('look') !== 'old';
if (HERO_X) grade.uniforms.uRust.value = 1;
// ---------- Hero classes (classes.ts): Rust Knight, Ash Mage, Gravewarden ----------
// The class is chosen when a new game starts and is kept in the save ("cls"; saves without it are warriors).
// ?class=warrior|mage|reaper forces one for testing. The old look (?look=old) is always the warrior.
const CLASS_FORCED: HeroClass | null = HERO_X ? classFromQuery() : null;
const bootSave = (() => { try { return JSON.parse(localStorage.getItem('embervale-save-v1') ?? 'null') as Record<string, unknown> | null; } catch { return null; } })();
let heroClass: HeroClass = HERO_X ? (CLASS_FORCED ?? classOfSave(bootSave)) : 'warrior';
/** The armour-tier names follow the class (the warrior's come with his painted plate). */
function nameTiers() {
  if (!HERO_X) return;
  const own = CLASSES[heroClass].tiers;
  TIERS.forEach((t, i) => { const src = own[i] ?? HERO_TIERS[i]; t.name = src.name; t.note = src.note; });
}
nameTiers();
/** True once the scythe fighter's own model (public/models/ai/heror.glb) has loaded: only then can she be chosen. */
let reaperBody = false;
const classAssets = new Map<string, Promise<KnightAsset>>();
function classAsset(cls: HeroClass, t: number): Promise<KnightAsset> {
  const key = `${cls}:${t}`;
  if (!classAssets.has(key)) {
    const C = CLASSES[cls];
    let p: Promise<KnightAsset>;
    // the anime hero (made in Higgsfield) for this armor tier; the old knight is the backup if a file is missing
    if (!HERO_X) p = loadAi(`hero${t}`, [trainAsset], { height: 2.1 });
    else if (cls === 'warrior') p = loadAi(C.model, [trainAsset], { height: C.height, lift: 0.5, key: `herox-t${t}`, post: (inner) => { closeFists(inner); paintTier(inner, t); }, moves: (inner) => heroMoves('warrior', inner) });
    else {
      // these two arrive with closed fists: measure them for grip sockets; armour tiers make their painted accents glow stronger
      const opts = (file: string) => ({ height: C.height, lift: 0.5, key: `${file}-${cls}-t${t}`, post: (inner: THREE.Object3D) => { addGrips(inner); tierAccent(inner, C.accent, t); accentTier(inner, C.accent, t); }, moves: (inner: THREE.Object3D) => heroMoves(cls, inner) });
      p = loadAi(C.model, [trainAsset], opts(C.model));
      if (cls === 'reaper') {
        p = p.then((a) => { reaperBody = true; return a; });
        // her model is not made yet: for testing only (?class=reaper) she borrows the mage's body
        if (CLASS_FORCED === 'reaper') p = p.catch(() => loadAi('herom', [trainAsset], opts('herom')));
      }
    }
    classAssets.set(key, p.catch(() => (t > 0 ? classAsset(cls, t - 1) : cls === 'warrior' ? loadKnight(() => {}, TIERS[t].file) : Promise.reject(new Error(`no model for ${cls}`)))));
  }
  return classAssets.get(key)!;
}
const tierAsset = (t: number): Promise<KnightAsset> => classAsset(heroClass, t);
/** The tier your saved armor gives (read straight from storage, before the rest of the save loads). */
function savedTier(): number {
  try {
    const s = JSON.parse(localStorage.getItem('embervale-save-v1') ?? 'null');
    const armor = Array.isArray(s?.gear) ? s.gear.find((i: { slot?: string }) => i?.slot === 'armor') : null;
    return armor && typeof armor.rarity === 'number' ? clamp(armor.rarity, 0, 3) : 0;
  } catch { return 0; }
}
let heroTier = savedTier();
$('loadtext').textContent = `Summoning the ${TIERS[heroTier].name}…`;
const heroStartAsset = await tierAsset(heroTier).catch(async () => {
  // a saved class whose model is gone: fall back to the warrior rather than to nothing
  if (heroClass !== 'warrior') { heroClass = 'warrior'; nameTiers(); try { return await tierAsset(heroTier); } catch { /* fall through */ } }
  heroTier = -1; return knightAsset;
});
$('loading').classList.add('done');
const knightModel = (palette: string, scale: number, outfit: Outfit = 'none') => new Knight(knightAsset, PALETTES[palette], scale, outfit).asModel();

// ---------- AI-made monsters (Higgsfield). They load in the background; until one is ready its old model is used. ----------
const AI_MOBS: Record<string, number> = HERO_X
  ? { cultist: 2.35, skeleton: 2.3, boss: 3.3, orc: 2.9, archer: 2.25, ghoul: 2.3, imp: 1.5 }
  : { cultist: 2.0, skeleton: 1.95, boss: 2.9, orc: 2.5, archer: 1.9, ghoul: 1.95, imp: 1.4 };
const aiMob = (file: string): Model => ({ ...new Knight(aiAsset(file), {}, 1).asModel(), top: AI_MOBS[file] + 0.45 });
const beastMob = (file: string, kind: BeastKind, tintHex?: string): Model => { const b = makeBeast(file, kind, tintHex); return { root: b.root, mats: b.mats, parts: {}, beast: b }; };
function loadAiMobs() {
  for (const [file, h] of Object.entries(AI_MOBS)) void loadAi(file, [knightAsset], { height: h, post: HERO_X ? (inner) => grimCast(inner, file) : undefined }).catch(() => {});
  void loadBeast('wolf', { length: 2.7 }).catch(() => {});
  void loadBeast('spider', { length: 3.0 }).catch(() => {});
  void loadBeast('slime', { height: 1.25 }).catch(() => {});
}
loadAiMobs();

// The level the player is in decides what is solid and where the ground is.
// ---------- The owner's Claude Design props: the war camp, waystones, signposts, mushrooms ----------
function dressWorld() {
  const put = (id: CdId | string, x: number, z: number, ry = 0, sc = 1) => {
    if (!walkable(x, z)) return;
    const g = cdProp(id, sc); g.position.set(x, groundY(x, z), z); g.rotation.y = ry; outdoor.add(g);
  };
  const cx = MALGRATH_CAMP.x + 6, cz = MALGRATH_CAMP.z + 2;
  // camp: fire with logs to sit on, banners, supplies, a ring of palisade
  put('campfire', cx + 4, cz + 2);
  world.addPool(cx + 4, cz + 2, 5.5); // grim look: the fire throws a warm pool over the camp
  put('log', cx + 6, cz + 2, Math.PI / 2); put('stump', cx + 3, cz + 4.2); put('stump', cx + 2.2, cz + 0.6);
  for (const [x, z, r] of [[-6, -7, 0.4], [7, -7, -0.4], [-2, 9, Math.PI], [11, 6, -1.6]]) put('banner', cx + x, cz + z, r);
  for (const [x, z, r] of [[8, -3, 0.3], [8.8, -2, 1.1], [9.4, -3.6, 0]]) put(Math.random() < 0.5 ? 'crate' : 'barrel', cx + x, cz + z, r);
  for (let i = 0; i < 9; i++) { const a = -0.9 + i * 0.42; put('palisade', cx + Math.cos(a) * 15, cz + Math.sin(a) * 15, -a + Math.PI / 2); }
  // waystones and signposts along the road
  for (const [x, z, r] of [[5, 60, 0], [-5, 20, 0.5], [6, -30, -0.4], [-6, -64, 0.2]]) put(r ? 'stone' : 'signpost', x, z, r);
  put('signpost', 6, 58, -0.3);
  // nature detail: mushrooms, bushes and rock clusters in the wilds
  let seed = 7; const rnd = () => ((seed = (seed * 16807) % 2147483647) / 2147483647);
  for (let i = 0, n = 0; i < 400 && n < 46; i++) {
    const x = (rnd() - 0.5) * 200, z = (rnd() - 0.5) * 200;
    if (Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 24 || Math.abs(x - pathX(z)) < 4 || !walkable(x, z)) continue;
    put(['mushrooms', 'bush', 'cluster', 'bush', 'mushrooms', 'boulder', 'dead'][n % 7], x, z, rnd() * 6, 0.8 + rnd() * 0.4);
    n++;
  }
}

// The outdoors includes the Hollow (far south of the map, z > 200): walking, ground and collisions route there.
const outdoorLevel: Level = {
  walkable: (x, z) => (inHollow(x, z) ? hollowWalkable(x, z) : worldWalkable(x, z)),
  groundY: (x, z) => (inHollow(x, z) ? hollowGround(x, z) : worldGroundY(x, z)),
  collide: (p, r) => { if (inHollow(p.x, p.z)) hollowCollide(p, r); else { worldCollide(p, r); outdoorCollide(p, r); } },
};
let level: Level = outdoorLevel;
const walkable = (x: number, z: number) => level.walkable(x, z);
const groundY = (x: number, z: number) => level.groundY(x, z);
const collide = (p: { x: number; z: number }, r: number) => level.collide(p, r);
const playerLight = new THREE.PointLight('#ffd9a0', 0, 18, 1.4);
const torchLights = [0, 1, 2, 3].map(() => new THREE.PointLight('#ffb35c', 0, 16, 1.6));
scene.add(playerLight, ...torchLights);
const sparks = new Particles(scene, 900, true);
const dust = new Particles(scene, 500, false);
// Thunderstorms (storm.ts): they come and go on their own outdoors; ?weather=storm or ?weather=clear pins one
const storm = createStorm(scene, groundY, mobile);
const hollow = buildHollow(scene);
storm.pickTarget = (x, z) => {
  const near = enemies.filter((e) => e.state !== 'dead' && Math.hypot(e.x - x, e.z - z) < 26 && Math.hypot(e.x - x, e.z - z) > 4);
  const e = near[Math.floor(Math.random() * near.length)];
  return e ? { x: e.x, z: e.z } : null;
};

// =====================================================================
// Player
// =====================================================================
type PState = 'idle' | 'attack' | 'roll' | 'hurt' | 'dead' | 'cast';
const SWORDS = [
  { name: 'Iron Sword', cost: 0, atk: 0, glow: '#000000' },
  { name: 'Steel Sword', cost: 50, atk: 7, glow: '#000000' },
  { name: 'Ember Blade', cost: 120, atk: 16, glow: '#ff6a00' },
  { name: 'Starfall Edge', cost: 240, atk: 28, glow: '#4ab3ff' },
];
const VALLEY_START = { x: 0, z: 88 }; // bots start here, in the valley
// every hero wakes in the Hollow, by the Ember Shrine
const SPAWN = { x: HOLLOW_WAKE.x, z: HOLLOW_WAKE.z };
const P = {
  x: SPAWN.x, z: SPAWN.z, y: 0, face: Math.PI,
  hp: 100, maxHp: 100, mp: 50, maxMp: 50, st: 100, maxSt: 100,
  lvl: 1, xp: 0, gold: 0, potions: 3, baseAtk: 12, sword: 0, keys: 0,
  state: 'idle' as PState, t: 0, combo: 0, queued: false, lastAttack: -10, hitDone: false,
  iframes: 0, rollX: 0, rollZ: 0, castCd: 0, stDelay: 0, phase: 0, speed: 0, kbx: 0, kbz: 0, blocking: false, blockStart: -10,
};
// Gear: what you wear (gear) and what you carry (bag). G = the summed stats of everything you wear.
const gear: Partial<Record<Slot, Item>> = {};
let heroReady = false; // set once the hero model exists
const bag: Item[] = [];
const BAG_MAX = 24;
let G: Totals = totals(gear);
let gearHp = 0, gearMp = 0;
let warCryT = 0; // War Cry buff time left
let whirlT = 0; // Whirlwind: the current spin is wider and stronger
let chargeT = 0; // Charge: dashing forward, hitting everything in the way
const chargeHit = new Set<unknown>();
const SKILLS = {
  whirl: { name: 'Whirlwind', mp: 15, cd: 3.5 },
  cry: { name: 'War Cry', mp: 0, cd: 18 },
  charge: { name: 'Charge', mp: 10, cd: 6 },
} as const;
type SkillId = keyof typeof SKILLS;
const skillCd: Record<SkillId, number> = { whirl: 0, cry: 0, charge: 0 };
let depthBest = 0; // deepest Endless Depths floor reached
let tierWanted = heroTier;
async function setHeroTier(t: number, announce: boolean) {
  tierWanted = t;
  if (t === heroTier) return;
  let asset: KnightAsset;
  try { asset = await tierAsset(t); } catch { return; }
  if (tierWanted !== t) return; // a newer change already asked for another tier
  heroK.setAsset(asset);
  heroTier = t;
  setSwordGlow();
  if (announce) {
    toast(HERO_X ? `${t > 0 ? 'Armor donned' : 'Back to scavenged plate'}|${TIERS[t].name}` : `New armor|${TIERS[t].name}`, 'level');
    sfx.level();
    // the rust look announces it with forge sparks and ash, not gold glitter
    sparks.ring(P.x, P.y + 0.3, P.z, HERO_X ? (t === 3 ? '#ff6a1a' : '#b9a58a') : '#ffd23f', 40, 6, 0.15, 0.8);
    sparks.burst(P.x, P.y + 1.2, P.z, HERO_X ? (t === 3 ? '#ffb347' : '#8d8478') : '#fff3b0', 30, 4, 0.1, 1, -2, 4);
  }
}
const tierFromGear = () => (gear.armor ? gear.armor.rarity : 0);
function applyGear() {
  G = totals(gear);
  void setHeroTier(tierFromGear(), mode === 'play' || mode === 'menu');
  const dh = G.hp - gearHp, dm = G.mp - gearMp;
  P.maxHp += dh; P.maxMp += dm;
  gearHp = G.hp; gearMp = G.mp;
  P.hp = clamp(P.hp + Math.max(0, dh), 1, P.maxHp);
  P.mp = clamp(P.mp + Math.max(0, dm), 0, P.maxMp);
  if (heroReady) setSwordGlow();
}
const atk = () => Math.round((P.baseAtk + SWORDS[P.sword].atk + G.atk) * (warCryT > 0 ? 1.3 : 1) * (buffs.might > 0 ? 1.25 : 1));
const critChance = () => 0.15 + G.crit / 100;
const critMult = () => 1.8 + G.critDmg / 100;
const atkSpeed = () => 1 + G.atkSpeed / 100;
/** Share of damage your armor stops (War Cry adds some). */
const armorCut = () => { const a = G.armor + (warCryT > 0 ? 20 : 0) + (buffs.iron > 0 ? 40 : 0); return Math.min(0.7, a / (a + 60 + 4 * P.lvl)); };
const xpNeed = (l: number) => Math.floor(60 * Math.pow(1.45, l - 1));

const heroK = new Knight(heroStartAsset, PALETTES.hero, 0.9);
const hero = heroK.asModel();
heroReady = true;
scene.add(hero.root);
const trailMat = new THREE.MeshBasicMaterial({ color: '#cfefff', transparent: true, opacity: 0, side: THREE.DoubleSide, blending: THREE.AdditiveBlending, depthWrite: false, toneMapped: false });
const trail = new THREE.Mesh(new THREE.RingGeometry(0.8, 2.4, 24, 1, 0.37, 2.4).rotateX(Math.PI / 2), trailMat);
trail.position.y = 1.25;
hero.root.add(trail);
const spinMat = trailMat.clone();
const spinRing = new THREE.Mesh(new THREE.RingGeometry(0.9, 3.1, 48, 1, 0, Math.PI * 1.6).rotateX(Math.PI / 2), spinMat);
spinRing.position.y = 1.2;
hero.root.add(spinRing);

// the rust-look hero holds painted props (gear.ts) in his fists: the weapon that is equipped, and a shield for his armour tier
const heroGear = new GearRig();
if (HERO_X) void loadGear().then((ok) => { if (ok) setSwordGlow(); });
function setSwordGlow() {
  const w = gear.weapon;
  // legendary and rare weapons glow in their rarity color; otherwise the forge tier's glow
  const g = w && w.rarity >= 2 ? RARITY[w.rarity].color : SWORDS[P.sword].glow;
  const C = CLASSES[heroClass];
  // the warrior shows what he has equipped and a shield; the mage always carries his staff, the scythe fighter her scythe
  const held = C.weapon === 'equipped' ? weaponFor(w?.name, w?.power, P.sword) : C.weapon;
  if (HERO_X && heroGear.set(heroK.model, held, C.shield ? shieldFor(heroTier) : null)) {
    if (held === 'scythe' && heroGear.blade) heroGear.blade.rotation.set(0, 0, 0); // her blade lies along the socket's +X, where the animator expects the edge
    trailMat.color.set(g === '#000000' ? '#b9b2a6' : g); // plain iron leaves a dull grey streak, not a neon one
    spinMat.color.copy(trailMat.color);
    return;
  }
  const blade = heroK.byName.get('blade');
  if (!blade) return; // this model carries its own sword
  // anime-style blade that matches the equipped weapon (or the forged sword)
  heroK.swapBlade((len, width) => makeBlade(bladeFor(w?.name, w?.power, P.sword), len, width, g));
  blade.userData.baseEmissive = new THREE.Color(g);
  blade.userData.baseIntensity = g === '#000000' ? 0 : 1.6;
  blade.emissive.set(g);
  blade.emissiveIntensity = blade.userData.baseIntensity;
  trailMat.color.set(g === '#000000' ? '#cfefff' : g);
  spinMat.color.copy(trailMat.color);
}

// =====================================================================
// UI helpers
// =====================================================================
const floatLayer = $('floaters');
const floats: Array<{ el: HTMLElement; x: number; y: number; z: number; t: number }> = [];
function floatText(text: string, x: number, y: number, z: number, cls: string) {
  const el = document.createElement('div');
  el.className = `float ${cls}`;
  el.textContent = text;
  floatLayer.append(el);
  floats.push({ el, x: x + rand(-0.3, 0.3), y, z: z + rand(-0.3, 0.3), t: 0 });
}
let toastQueue: Array<[string, string]> = [];
let toastT = 0;
function toast(text: string, cls = '') { toastQueue.push([text, cls]); }
const V = new THREE.Vector3();
function project(x: number, y: number, z: number): [number, number, boolean] {
  V.set(x, y, z).project(camera);
  return [(V.x * 0.5 + 0.5) * innerWidth, (-V.y * 0.5 + 0.5) * innerHeight, V.z < 1 && Math.abs(V.x) < 1.2 && Math.abs(V.y) < 1.2];
}
let shake = 0;
let freeze = 0;
const vignette = $('vignette');
function hurtFlash() { vignette.classList.remove('hit'); void vignette.offsetWidth; vignette.classList.add('hit'); }

// =====================================================================
// Enemies
// =====================================================================
interface EType {
  name: string; kind: 'slime' | 'wolf' | 'knight' | 'big' | 'spider' | 'warlord' | 'cd'; hp: number; dmg: number; speed: number; range: number;
  windup: number; cd: number; xp: number; gold: number; r: number; aggro: number; lunge: number; make: () => Model; boss?: boolean; /** shoots from range instead of hitting up close */ ranged?: 'arrow' | 'fire';
}
const TYPES: Record<string, EType> = {
  slime: { name: 'Plague Slime', kind: 'cd', hp: 30, dmg: 8, speed: 2.6, range: 1.5, windup: 0.6, cd: 1.3, xp: 12, gold: 4, r: 0.65, aggro: 10, lunge: 8, make: () => beastReady('slime') ? beastMob('slime', 'slime') : cdMob('slime') },
  caveSlime: { name: 'Cave Slime', kind: 'cd', hp: 42, dmg: 11, speed: 2.9, range: 1.5, windup: 0.55, cd: 1.2, xp: 16, gold: 6, r: 0.65, aggro: 9, lunge: 9, make: () => beastReady('slime') ? beastMob('slime', 'slime', '#b98cff') : cdMob('slime', 0.92, '#9a5ce0') },
  wolf: { name: 'Dire Wolf', kind: 'cd', hp: 44, dmg: 11, speed: 5.4, range: 2.0, windup: 0.45, cd: 1.1, xp: 18, gold: 7, r: 0.6, aggro: 14, lunge: 12, make: () => beastReady('wolf') ? beastMob('wolf', 'wolf') : cdMob('wolf', 0.8) },
  goblin: { name: 'Bandit Cultist', kind: 'cd', hp: 66, dmg: 16, speed: 3.6, range: 2.3, windup: 0.7, cd: 1.4, xp: 28, gold: 14, r: 0.6, aggro: 12, lunge: 2, make: () => aiReady('cultist') ? aiMob('cultist') : cdMob('cultist') },
  spider: { name: 'Giant Spider', kind: 'cd', hp: 52, dmg: 13, speed: 5.8, range: 1.9, windup: 0.4, cd: 1.0, xp: 22, gold: 9, r: 0.85, aggro: 13, lunge: 11, make: () => beastReady('spider') ? beastMob('spider', 'spider') : cdMob('spider', 0.75) },
  skeleton: { name: 'Skeleton Soldier', kind: 'cd', hp: 58, dmg: 14, speed: 3.6, range: 2.3, windup: 0.6, cd: 1.2, xp: 24, gold: 10, r: 0.6, aggro: 10, lunge: 3, make: () => aiReady('skeleton') ? aiMob('skeleton') : cdMob('skeleton') },
  orc: { name: 'Orc Grunt', kind: 'cd', hp: 110, dmg: 18, speed: 3.2, range: 2.4, windup: 0.8, cd: 1.5, xp: 40, gold: 18, r: 0.7, aggro: 12, lunge: 2, make: () => aiReady('orc') ? aiMob('orc') : cdMob('orc') },
  goblinArcher: { name: 'Goblin Archer', kind: 'cd', hp: 45, dmg: 10, speed: 3.8, range: 9, windup: 0.75, cd: 1.7, xp: 26, gold: 10, r: 0.5, aggro: 15, lunge: 0, ranged: 'arrow', make: () => aiReady('archer') ? aiMob('archer') : cdMob('goblin') },
  ghoul: { name: 'Ghoul', kind: 'cd', hp: 70, dmg: 14, speed: 4.4, range: 2.0, windup: 0.45, cd: 1.0, xp: 30, gold: 10, r: 0.6, aggro: 12, lunge: 9, make: () => aiReady('ghoul') ? aiMob('ghoul') : cdMob('ghoul') },
  imp: { name: 'Imp', kind: 'cd', hp: 34, dmg: 11, speed: 4.6, range: 8, windup: 0.6, cd: 1.4, xp: 22, gold: 9, r: 0.45, aggro: 14, lunge: 0, ranged: 'fire', make: () => aiReady('imp') ? aiMob('imp') : cdMob('imp') },
  boneKnight: {
    name: 'The Corrupted Knight', kind: 'cd', hp: 480, dmg: 24, speed: 3.3, range: 3.0, windup: 0.75, cd: 1.1, xp: 160, gold: 80, r: 1.0, aggro: 13, lunge: 7, boss: true,
    make: () => aiReady('boss') ? aiMob('boss') : cdMob('knight', 1.15),
  },
  sentinel: {
    name: 'The Stone Sentinel', kind: 'big', hp: 700, dmg: 28, speed: 2.4, range: 3.4, windup: 0.9, cd: 1.3, xp: 220, gold: 120, r: 1.5, aggro: 14, lunge: 0, boss: true,
    make: () => { const m = HERO_X ? grimWarden(warden()) : warden(); m.root.scale.setScalar(0.55); return m; },
  },
  malgrath: {
    // World boss: slow, huge, and every slam is telegraphed with a red circle (move out of it!)
    name: 'Malgrath, Orc Warlord', kind: 'warlord', hp: 1400, dmg: 38, speed: 2.1, range: 3.6, windup: 1.15, cd: 1.7, xp: 520, gold: 260, r: 2.0, aggro: 16, lunge: 0, boss: true,
    make: () => malgrath(6),
  },
  guardian: {
    name: 'The Vault Guardian', kind: 'knight', hp: 850, dmg: 30, speed: 3.8, range: 3.2, windup: 0.65, cd: 1.0, xp: 320, gold: 150, r: 1.1, aggro: 13, lunge: 9, boss: true,
    make: () => knightModel('guardian', 1.65, 'guardian'),
  },
};
const MALGRATH_CAMP = { x: -84, z: 56 }; // the Orc Warlord's war camp
interface Zone { x: number; z: number; r: number; types: string[]; max: number; timer: number; /** seconds before a new one appears (default 9) */ respawn?: number }
const zones: Zone[] = [
  { x: -34, z: 46, r: 16, types: ['slime', 'slime', 'wolf'], max: 7, timer: 0 },
  { x: 34, z: 48, r: 16, types: ['slime', 'wolf', 'slime'], max: 7, timer: 0 },
  { x: -32, z: -14, r: 16, types: ['goblin', 'wolf'], max: 6, timer: 0 },
  { x: 32, z: -18, r: 16, types: ['goblin', 'wolf', 'goblin'], max: 6, timer: 0 },
  { x: 0, z: -42, r: 9, types: ['goblin', 'wolf'], max: 4, timer: 0 },
  { x: -62, z: -4, r: 14, types: ['spider', 'spider', 'wolf'], max: 5, timer: 0 },
  { x: 62, z: 30, r: 14, types: ['spider', 'wolf'], max: 5, timer: 0 },
  // Malgrath's war camp: one world boss, back 3 minutes after he falls
  { x: MALGRATH_CAMP.x, z: MALGRATH_CAMP.z, r: 4, types: ['malgrath'], max: 1, timer: 0, respawn: 180 },
  // the warlord's horde guards his camp
  { x: MALGRATH_CAMP.x + 12, z: MALGRATH_CAMP.z + 4, r: 9, types: ['orc', 'goblinArcher', 'orc', 'wolf'], max: 5, timer: 0 },
];
type EState = 'wander' | 'chase' | 'windup' | 'strike' | 'recover' | 'hurt' | 'dead';
interface Enemy {
  T: EType; m: Model; zone: Zone; x: number; z: number; y: number; face: number; hp: number;
  state: EState; t: number; wx: number; wz: number; kbx: number; kbz: number; lx: number; lz: number;
  flash: number; hit: boolean; bar: HTMLElement; phase: number; base: number; mini?: string;
  /** Warlord slam: where the red warning circle is */
  tg?: { mark: ReturnType<typeof telegraph>; x: number; z: number };
  /** Rest time left from 'recover' when a hit interrupted it, so hitting doesn't make enemies attack sooner. */
  cdLeft: number;
  /** Elite modifiers, e.g. ['Swift', 'Vampiric'] */
  mods?: string[];
  /** Shared party boss: its health bar is the whole party's */
  partyMax?: number;
  /** Stance: hits wear it down; at zero the foe reels open and the next blow is a critical. */
  stance?: number; stanceT?: number; broken?: number; critCd?: number; sus?: number;
}
const enemies: Enemy[] = [];
const ELITE_MODS = ['Swift', 'Vampiric', 'Armored', 'Frenzied'] as const;
const ELITE_COLOR: Record<string, string> = { Swift: '#7fe3ff', Vampiric: '#ff4a6a', Armored: '#c9c2b0', Frenzied: '#ff9a2a' };
function spawnAt(T: EType, x: number, z: number, zone: Zone, mini?: string) {
  // Deeper floors of the Endless Depths make everything tougher and richer.
  const depth = dungeon?.def.depth ?? 0;
  if (depth > 0) {
    const f = depth - 1;
    // Floor bosses follow one smooth curve (260 HP on floor 1, +45% per floor) whatever model they use.
    const hp = T.boss ? 260 * (1 + 0.45 * f) : T.hp * (1 + 0.35 * f);
    const dmg = T.boss ? T.dmg * (0.75 + 0.12 * f) : T.dmg * (1 + 0.16 * f);
    T = { ...T, hp: Math.round(hp), dmg: Math.round(dmg), xp: Math.round(T.xp * (1 + 0.3 * f)), gold: Math.round(T.gold * (1 + 0.3 * f)) };
  }
  // Elites: rare, tougher monsters with special powers and guaranteed loot.
  let mods: string[] | undefined;
  if (!mini && !T.boss && Math.random() < (depth ? Math.min(0.3, 0.12 + depth * 0.012) : 0.07)) {
    const pool = [...ELITE_MODS].sort(() => Math.random() - 0.5);
    mods = pool.slice(0, depth >= 4 && Math.random() < 0.5 ? 2 : 1);
    T = { ...T, name: `${mods[0]} ${T.name}`, hp: Math.round(T.hp * 2.6), dmg: Math.round(T.dmg * 1.35), xp: T.xp * 3, gold: T.gold * 3 };
    if (mods.includes('Swift')) T = { ...T, speed: T.speed * 1.45, cd: T.cd * 0.7 };
    if (mods.includes('Frenzied')) T = { ...T, windup: T.windup * 0.6, cd: T.cd * 0.8 };
  }
  const m = T.make();
  if (mods) {
    m.root.scale.multiplyScalar(1.25);
    const aura = new THREE.Mesh(new THREE.TorusGeometry(T.r + 0.35, 0.06, 6, 32), new THREE.MeshBasicMaterial({ color: new THREE.Color(ELITE_COLOR[mods[0]]).multiplyScalar(2.5), toneMapped: false }));
    aura.rotation.x = Math.PI / 2;
    aura.position.y = 0.08;
    aura.name = 'eliteAura';
    m.root.add(aura);
  }
  if (HERO_X) enemyLook(m.root, T.boss ? 'boss' : mods ? 'elite' : 'mob', T.r);
  scene.add(m.root);
  const bar = document.createElement('div');
  bar.className = mods ? 'ebar elite' : 'ebar';
  bar.innerHTML = '<i></i>';
  if (mods) bar.dataset.name = `${T.name}${mods.length > 1 ? ' · ' + mods[1] : ''}`;
  floatLayer.append(bar);
  enemies.push({
    T, m, zone, x, z, y: groundY(x, z), face: mini ? 0 : rand(0, 6), hp: T.hp, state: 'wander', t: rand(0, 3), wx: x, wz: z,
    kbx: 0, kbz: 0, lx: 0, lz: 0, flash: 0, hit: false, bar, phase: rand(0, 6), base: m.root.scale.x, mini, cdLeft: 0, mods,
  });
}
function spawn(zone: Zone) {
  for (let i = 0; i < 40; i++) {
    const a = Math.random() * Math.PI * 2, r = Math.sqrt(Math.random()) * zone.r;
    const x = zone.x + Math.cos(a) * r, z = zone.z + Math.sin(a) * r;
    if (!walkable(x, z) || Math.hypot(x - P.x, z - P.z) < 18) continue;
    spawnAt(TYPES[zone.types[Math.floor(Math.random() * zone.types.length)]], x, z, zone);
    return;
  }
}

function damageEnemy(e: Enemy, dmg: number, crit: boolean, kx: number, kz: number, kb = 7) {
  if (e.state === 'dead') return;
  const soft = kb < 0; // a burn or drain tick: it hurts but never staggers or shoves
  if (soft) kb = 0;
  if (e.mods?.includes('Armored')) dmg = Math.max(1, Math.round(dmg * 0.6));
  // Critical blows: stab a foe from behind before it sees you, or strike one that reels (parried or stance broken)
  let critical = '';
  if (!soft) {
    if ((e.broken ?? 0) > 0) critical = 'RIPOSTE';
    else if (!e.T.boss && (e.critCd ?? 0) <= 0 && e.state !== 'windup' && e.state !== 'strike' && isBehind(e)) critical = 'BACKSTAB';
    if (critical) {
      dmg = Math.round(dmg * (critical === 'BACKSTAB' ? 2.2 : 2.6));
      crit = true;
      e.broken = 0; e.critCd = 1.4;
      e.bar.classList.remove('broken');
      floatText(critical, e.x, e.y + 2.7, e.z, 'crit');
      freeze = Math.max(freeze, 0.16);
      shake = Math.max(shake, 0.45);
      sparks.burst(e.x, e.y + 1.1, e.z, '#ff3b2a', 40, 9, 0.1, 0.5);
      sparks.ring(e.x, e.y + 1.0, e.z, '#ffd27a', 22, 4, 0.08, 0.35);
      sfx.clang();
    }
  }
  if (e.T.boss && partyBossHere()) { online.bossDmg += Math.max(0, Math.min(dmg, e.hp)); online.bossBase = e.T.hp; }
  e.hp -= dmg;
  e.flash = 0.15;
  floatText(String(dmg), e.x, e.y + 1.8, e.z, crit ? 'crit' : 'dmg');
  if (HERO_X && !soft) sfx.hit(matOf(e.T.name, e.mods), crit);
  if (!HERO_X) sparks.burst(e.x, e.y + 0.8, e.z, crit ? '#ffd23f' : '#ffffff', crit ? 18 : 10, 6, 0.08, 0.35);
  else if (!soft) hitSpark(e.x, e.y + Math.min(1.3, 0.5 + e.T.r), e.z, kx, kz, kit.pal, crit);
  if (e.T.kind === 'slime') dust.burst(e.x, e.y + 0.6, e.z, e.T.name === 'Slime' ? '#3ec46d' : '#9a5ce0', 6, 3, 0.1, 0.5);
  if (e.hp <= 0) { killEnemy(e); return; }
  if (e.T.boss) kb *= 0.12;
  else if (!soft && (crit || (e.state !== 'windup' && e.state !== 'strike') || e.T.kind === 'slime')) {
    if (e.state === 'recover') e.cdLeft = Math.max(0, e.T.cd - e.t);
    e.state = 'hurt';
    e.t = 0;
  }
  const d = Math.hypot(kx, kz) || 1;
  e.kbx = (kx / d) * kb;
  e.kbz = (kz / d) * kb;
  if (critical) { if (!e.T.boss) { e.state = 'hurt'; e.t = -0.25; } return; }
  // every blow wears the stance down (heavy blows more); a few seconds without a hit and it comes back
  if (!soft) {
    e.stance = (e.stance ?? stanceMax(e)) - dmg * (kb >= 10 ? 1.5 : 1);
    e.stanceT = 0;
    if (e.stance <= 0) breakStance(e);
  }
}

/** The slow gold title over the screen when a great foe falls. */
function felledBanner(name: string) {
  document.querySelector('.felled')?.remove();
  const el = document.createElement('div');
  el.className = 'felled';
  el.innerHTML = `<b>Great foe felled</b><span></span>`;
  (el.lastChild as HTMLElement).textContent = name;
  document.body.append(el);
  setTimeout(() => el.remove(), 6200);
}

// ---------- Stance, backstabs and ripostes ----------
const stanceMax = (e: Enemy) => Math.max(24, e.T.hp * (e.T.boss ? 0.22 : 0.55));
/** the hero stands behind the foe, close enough to stab */
function isBehind(e: Enemy) {
  const dx = P.x - e.x, dz = P.z - e.z, d = Math.hypot(dx, dz) || 1;
  return d < e.T.r + 2.8 && (dx * Math.sin(e.face) + dz * Math.cos(e.face)) / d < -0.45;
}
function breakStance(e: Enemy) {
  e.broken = e.T.boss ? 2.0 : 2.6;
  e.stance = stanceMax(e); e.stanceT = 0;
  if (e.state === 'recover') e.cdLeft = 0;
  if (e.tg) e.tg.mark.g.visible = false;
  e.state = 'hurt'; e.t = 0.35 - e.broken;
  e.bar.classList.add('broken');
  floatText('STANCE BROKEN', e.x, e.y + 3.0, e.z, 'crit');
  sparks.ring(e.x, e.y + 0.9, e.z, '#ffd27a', 30, 5, 0.1, 0.6);
  dust.burst(e.x, e.y + 0.3, e.z, '#c8b48a', 14, 3, 0.18, 0.7);
  sfx.clang();
  shake = Math.max(shake, 0.35);
  freeze = Math.max(freeze, 0.08);
  if (e.T.boss) toast(`${e.T.name} reels. Strike now!`, 'boss');
}
function tickStance(e: Enemy, dt: number) {
  if (e.critCd) e.critCd = Math.max(0, e.critCd - dt);
  if (e.broken) { e.broken = Math.max(0, e.broken - dt); if (!e.broken) e.bar.classList.remove('broken'); }
  if (e.stance !== undefined) {
    e.stanceT = (e.stanceT ?? 0) + dt;
    if (e.stanceT > 2.5) e.stance = Math.min(stanceMax(e), e.stance + stanceMax(e) * 0.3 * dt);
  }
}

// ---------- Lock on (T): the camera holds a foe in view, you face it and circle it, every blow goes to it ----------
let lockOn: Enemy | 'boss' | null = null;
const lockMark = document.createElement('div');
lockMark.className = 'lockmark';
function lockPos(t: Enemy | 'boss'): { x: number; y: number; z: number } | null {
  if (t === 'boss') return !dungeon && !B.beaten && B.state !== 'sleep' && B.state !== 'dead' && B.state !== 'wake' ? { x: B.x, y: B.y + 3.2, z: B.z } : null;
  if (t.state === 'dead' || !enemies.includes(t)) return null;
  const top = t.T.kind === 'slime' ? 1.0 : t.m.top ? t.m.top * t.base * 0.62 : 1.3 * t.base;
  return { x: t.x, y: t.y + top, z: t.z };
}
function pickLock(range = 24): Enemy | 'boss' | null {
  const fx = -Math.sin(camYaw), fz = -Math.cos(camYaw); // the way the camera looks
  let best: Enemy | 'boss' | null = null, bs = 1e9;
  const consider = (t: Enemy | 'boss', x: number, z: number) => {
    const dx = x - P.x, dz = z - P.z, d = Math.hypot(dx, dz);
    if (d > range) return;
    const dot = (dx * fx + dz * fz) / (d || 1);
    if (dot < -0.2 && d > 5) return; // behind the camera and not close: leave it
    const sc = d * (1.8 - dot);
    if (sc < bs) { bs = sc; best = t; }
  };
  for (const e of enemies) if (e.state !== 'dead') consider(e, e.x, e.z);
  if (lockPos('boss')) consider('boss', B.x, B.z);
  return best;
}
function toggleLock() {
  if (mode !== 'play') return;
  if (lockOn) { lockOn = null; return; }
  lockOn = pickLock();
  if (!lockOn) floatText('Nothing to lock on to', P.x, P.y + 2.4, P.z, 'info');
}
function updateLock(dt: number) {
  if (!lockMark.isConnected) floatLayer.append(lockMark);
  let p = lockOn ? lockPos(lockOn) : null;
  if (lockOn && (!p || Math.hypot(p.x - P.x, p.z - P.z) > 30 || P.state === 'dead')) {
    // the foe fell: hold on to the next one close by, if there is one
    lockOn = p || P.state === 'dead' ? null : pickLock(12);
    p = lockOn ? lockPos(lockOn) : null;
  }
  if (!lockOn || !p || mode !== 'play') { lockMark.style.display = 'none'; return; }
  camYaw = angLerp(camYaw, Math.atan2(P.x - p.x, P.z - p.z), 1 - Math.exp(-dt * 5));
  if (P.state === 'idle') P.face = angLerp(P.face, Math.atan2(p.x - P.x, p.z - P.z), 1 - Math.exp(-dt * 16));
  const [sx, sy, vis] = project(p.x, p.y, p.z);
  lockMark.style.display = vis ? 'block' : 'none';
  lockMark.style.transform = `translate(${sx}px, ${sy}px) translate(-50%, -50%) rotate(45deg) scale(${1 + Math.sin(time * 7) * 0.08})`;
}

function killEnemy(e: Enemy) {
  e.state = 'dead';
  if (botOn) { bot.kills++; if (e.T.boss) botLog(`Killed ${e.T.name}`); }
  e.t = 0;
  e.bar.remove();
  if (e.T.boss) { bossBar.hidden = true; shake = 0.8; sfx.roar(); felledBanner(e.T.name); }
  if (lockOn === e && !enemies.some((o) => o !== e && o.state !== 'dead' && Math.hypot(o.x - P.x, o.z - P.z) < 12)) lockOn = null;
  if (e.mini) miniBossDefeated(e.mini);
  if (e.T.kind === 'warlord' && stage === 10) storyWhenFree(() => story([{
    name: 'Malgrath, Orc Warlord', lines: [
      'Hah... hahh... The little lantern-carrier...',
      'I broke a kingdom with this anchor. I broke the mountain. I would have broken the sky.',
      'Keep your Heart, then. Its fire will not last. Nothing lasts...',
    ],
  }, {
    name: 'The Anchor', lines: ['The warlord falls. His great anchor sinks into the mud.', 'Carved deep into the iron is one word: SORRAN.'],
  }], () => setStage(11)), 1800);
  if (HERO_X) { // grim look: it breaks into bone-pale chips and soot, not gold glitter
    kit.onKill(e);
    fxShards(e.x, e.y + 0.8, e.z, '#cfc6b0', e.T.boss ? 40 : 10, e.T.boss ? 10 : 7, 0.11, 0.6, { up: 3 });
    fxShards(e.x, e.y + 0.6, e.z, '#2e2622', e.T.boss ? 30 : 10, 5, 0.14, 0.8, { up: 2.5, grav: -7 });
  } else {
  sparks.burst(e.x, e.y + 0.8, e.z, '#ffe08a', e.T.boss ? 80 : 24, e.T.boss ? 10 : 7, 0.1, 0.7);
  dust.burst(e.x, e.y + 0.5, e.z, '#cccccc', 12, 3, 0.15, 0.8, -2, 1);
  }
  const gold = Math.round(e.T.gold * (1 + (G.gold + (buffs.fortune > 0 ? 50 : 0)) / 100));
  P.gold += gold;
  floatText(`+${e.T.xp} XP`, e.x, e.y + 2.4, e.z, 'xp');
  floatText(`+${gold}g`, e.x + 0.6, e.y + 2.0, e.z, 'gold');
  if (G.powers.has('grovekeeper')) P.hp = Math.min(P.maxHp, P.hp + P.maxHp * 0.04);
  // Loot
  const ilvl = itemLevel();
  const n = e.T.boss ? 3 : e.mods ? 1 + (Math.random() < 0.5 ? 1 : 0) : Math.random() < 0.16 ? 1 : 0;
  for (let i = 0; i < n; i++) {
    const it = makeItem(ilvl, { find: G.find + (buffs.fortune > 0 ? 40 : 0) + (dungeon?.def.depth ?? 0) * 4, minRarity: i === 0 ? (e.T.boss ? 2 : e.mods ? 1 : undefined) : undefined, legendaryBonus: e.T.boss ? 5 : e.mods ? 1.5 : 0 });
    dropItem(it, e.x + rand(-1.2, 1.2), e.z + rand(-1.2, 1.2));
  }
  if (Math.random() < 0.05) { P.potions++; floatText('+1 Potion', e.x - 0.6, e.y + 2.0, e.z, 'heal'); }
  sfx.coin();
  kills++;
  gainXp(e.T.xp);
  if (stage === 1) {
    if (kills - killsAtStage >= 6) setStage(2);
    else updateQuestUI();
  }
}

// =====================================================================
// Loot on the ground
// =====================================================================
const itemLevel = () => P.lvl + (dungeon?.def.depth ?? 0) * 2;
interface Drop { it: Item; x: number; z: number; y: number; mesh: THREE.Group; label: HTMLElement; t: number }
const drops: Drop[] = [];
const SLOT_SHAPE: Record<Slot, () => THREE.BufferGeometry> = {
  weapon: () => new THREE.BoxGeometry(0.12, 1.1, 0.05),
  helm: () => new THREE.SphereGeometry(0.28, 10, 6, 0, Math.PI * 2, 0, Math.PI / 1.7),
  armor: () => new THREE.BoxGeometry(0.55, 0.6, 0.18),
  gloves: () => new THREE.BoxGeometry(0.3, 0.32, 0.14),
  boots: () => new THREE.BoxGeometry(0.22, 0.34, 0.4),
  ring: () => new THREE.TorusGeometry(0.2, 0.06, 8, 20),
  amulet: () => new THREE.OctahedronGeometry(0.22),
};
/** loot that has a Blender model: [model name, scale] */
const GEMS = ['gem_sapphire', 'gem_emerald', 'gem_ruby', 'gem_ruby'];
const DROP_MODEL: Partial<Record<Slot, (it: Item) => [string, number]>> = {
  weapon: () => ['sword', 1.05],
  ring: (it) => [GEMS[it.rarity] ?? 'gem_ruby', 1.3],
  amulet: (it) => [GEMS[it.rarity] ?? 'gem_ruby', 1.5],
};
preloadProps(['sword', 'gem_ruby', 'gem_sapphire', 'gem_emerald', 'treasure_chest', 'coin_pouch']);
function dropItem(it: Item, x: number, z: number) {
  if (!walkable(x, z)) { x = P.x + rand(-1, 1); z = P.z + rand(-1, 1); }
  const col = new THREE.Color(RARITY[it.rarity].color);
  const g = new THREE.Group();
  const model = DROP_MODEL[it.slot]?.(it);
  // children[0] spins and bobs (updateDrops)
  if (model) prop(model[0], g, 0, 0.6, 0, { scale: model[1] }); // a Blender model (sword, gems) spinning over the ground
  else {
    const m = new THREE.Mesh(SLOT_SHAPE[it.slot](), new THREE.MeshStandardMaterial({ color: col, emissive: col, emissiveIntensity: 0.6 + it.rarity * 0.5, metalness: 0.6, roughness: 0.35 }));
    m.position.y = 0.6; m.castShadow = true;
    g.add(m);
  }
  // a soft ring of the rarity colour on the ground, so loot reads in the dark
  const ring = new THREE.Mesh(new THREE.RingGeometry(0.28, 0.5, 24).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ color: col, transparent: true, opacity: 0.35 + it.rarity * 0.1, blending: THREE.AdditiveBlending, depthWrite: false }));
  ring.position.y = 0.04; g.add(ring);
  const beamCol = RARITY[it.rarity].beam;
  if (beamCol) {
    const beam = new THREE.Mesh(
      new THREE.CylinderGeometry(0.35, 0.35, it.rarity === 3 ? 14 : 8, 12, 1, true),
      new THREE.MeshBasicMaterial({ color: beamCol, transparent: true, opacity: it.rarity === 3 ? 0.3 : 0.2, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide }),
    );
    beam.position.y = it.rarity === 3 ? 7 : 4;
    g.add(beam);
  }
  const y = groundY(x, z);
  g.position.set(x, y, z);
  scene.add(g);
  const label = document.createElement('div');
  label.className = `loot r${it.rarity}`;
  label.textContent = it.name;
  floatLayer.append(label);
  drops.push({ it, x, z, y, mesh: g, label, t: 0 });
  sfx.loot(it.rarity); if (it.rarity >= 2) { sparks.burst(x, y + 1, z, RARITY[it.rarity].color, 24, 4, 0.1, 0.8, -2, 4); }
}
function removeDrop(d: Drop) {
  scene.remove(d.mesh);
  d.label.remove();
  drops.splice(drops.indexOf(d), 1);
}
function clearDrops() { while (drops.length) removeDrop(drops[0]); }
let bagFullT = 0;
function updateDrops(dt: number) {
  bagFullT -= dt;
  // Name labels: stack them so items lying close together stay readable.
  const placed: Array<[number, number, number]> = []; // x, y, half-width
  const order = [...drops].sort((a, b) => b.it.rarity - a.it.rarity);
  for (const d of order) {
    const [sx, sy0, vis] = project(d.x, d.y + 1.3, d.z);
    d.label.style.display = vis && mode !== 'title' ? '' : 'none';
    if (!vis) continue;
    const hw = d.it.name.length * 3.6 + 10;
    let sy = sy0;
    for (let k = 0; k < 8; k++) {
      const clash = placed.find(([px, py, phw]) => Math.abs(px - sx) < hw + phw && Math.abs(py - sy) < 20);
      if (!clash) break;
      sy = clash[1] - 21;
    }
    placed.push([sx, sy, hw]);
    d.label.style.transform = `translate(${sx}px, ${sy}px) translate(-50%, -100%)`;
  }
  for (let i = drops.length - 1; i >= 0; i--) {
    const d = drops[i];
    d.t += dt;
    const body = d.mesh.children[0];
    body.rotation.y += dt * 1.6;
    body.position.y = 0.6 + Math.sin(d.t * 2.4) * 0.12;
    if (mode !== 'play' || P.state === 'dead') continue;
    if (Math.hypot(P.x - d.x, P.z - d.z) < 1.4) {
      if (bag.length >= BAG_MAX) {
        if (bagFullT <= 0) { floatText('Bag full! Open the Hero menu', P.x, P.y + 2.6, P.z, 'info'); bagFullT = 2; }
        continue;
      }
      bag.push(d.it);
      floatText(d.it.name, P.x, P.y + 2.4, P.z, `pick r${d.it.rarity}`);
      sfx.pickup(d.it.rarity);
      removeDrop(d);
      save();
    }
  }
}
/** Emberfall legendary: a burst of fire around a struck enemy. */
function emberBurst(x: number, z: number) {
  sfx.boom();
  sparks.burst(x, 1, z, '#ff8c1a', 30, 7, 0.14, 0.5);
  sparks.ring(x, 0.4, z, '#ffb347', 24, 6, 0.1, 0.4);
  for (const e of enemies) {
    if (e.state === 'dead') continue;
    if (Math.hypot(e.x - x, e.z - z) < 3) damageEnemy(e, Math.round(atk() * 0.9), false, e.x - x, e.z - z, 6);
  }
}

function gainXp(n: number) {
  P.xp += n;
  while (P.xp >= xpNeed(P.lvl)) {
    P.xp -= xpNeed(P.lvl);
    P.lvl++;
    { const C = CLASSES[heroClass]; P.maxHp += C.hpLvl; P.maxMp += C.mpLvl; P.baseAtk += C.atkLvl; }
    P.hp = P.maxHp; P.mp = P.maxMp;
    toast(`You've reached|LEVEL ${P.lvl}`, 'level');
    sfx.level();
    sparks.ring(P.x, P.y + 0.3, P.z, '#ffd23f', 40, 6, 0.15, 0.8);
    sparks.burst(P.x, P.y + 1, P.z, '#fff3b0', 30, 4, 0.1, 1, -2, 4);
  }
}

function updateEnemy(e: Enemy, dt: number) {
  const T = e.T;
  e.t += dt;
  e.flash = Math.max(0, e.flash - dt);
  tickStance(e, dt);
  if (e.tg && e.state !== 'windup' && e.state !== 'strike') e.tg.mark.g.visible = false;
  if (e.state === 'dead') {
    if (e.m.anim) {
      e.m.anim.play('Kneel', { once: true, speed: 1.6, fade: 0.1 });
      e.m.anim.update(dt);
      e.m.root.position.y = e.y - Math.max(0, e.t - 0.6) * 2.2;
    } else {
      const s = Math.max(0.01, 1 - e.t * 1.4) * e.base;
      e.m.root.scale.setScalar(s);
      e.m.root.rotation.z = e.t * 2;
    }
    if (e.t > (e.m.anim ? 1.5 : 0.8)) {
      scene.remove(e.m.root);
      enemies.splice(enemies.indexOf(e), 1);
    }
    return;
  }
  const dx = P.x - e.x, dz = P.z - e.z;
  const d = Math.hypot(dx, dz);
  const toP = Math.atan2(dx, dz);
  let mx = 0, mz = 0, spd = 0;
  const alive = P.state !== 'dead';
  switch (e.state) {
    case 'wander':
      if (d < T.aggro && alive && mode === 'play') {
        // a foe only half-hears someone creeping up behind it: short range, and it takes a moment
        const seen = (dx * Math.sin(e.face) + dz * Math.cos(e.face)) / (d || 1) > -0.25;
        e.sus = seen ? 9 : d < T.aggro * 0.4 ? (e.sus ?? 0) + dt : 0;
        if (e.sus > 1.1 || P.state === 'roll' || P.state === 'cast') { e.sus = 0; e.state = 'chase'; floatText('!', e.x, e.y + 2.2, e.z, 'alert'); break; }
      } else e.sus = 0;
      if (Math.hypot(e.wx - e.x, e.wz - e.z) < 0.5 || e.t > 5) {
        const a = Math.random() * Math.PI * 2, r = Math.random() * e.zone.r;
        e.wx = e.zone.x + Math.cos(a) * r; e.wz = e.zone.z + Math.sin(a) * r; e.t = 0;
      }
      mx = e.wx - e.x; mz = e.wz - e.z; spd = T.speed * 0.35;
      break;
    case 'chase':
      if (!alive || d > 30 || Math.hypot(e.x - e.zone.x, e.z - e.zone.z) > e.zone.r + 26) { e.state = 'wander'; e.wx = e.zone.x; e.wz = e.zone.z; break; }
      e.face = angLerp(e.face, toP, 1 - Math.exp(-dt * 10));
      if (d < T.range + 0.2) {
        e.state = 'windup'; e.t = 0;
        e.m.anim?.play('Slash', { restart: true, once: true, speed: (0.42 * 1.7) / T.windup, fade: 0.08 });
        break;
      }
      mx = dx; mz = dz; spd = T.speed;
      break;
    case 'windup':
      if (T.kind === 'warlord') {
        // Telegraph: lock the slam spot early, grow the red circle, then slam
        if (e.t < 0.35) e.face = angLerp(e.face, toP, 1 - Math.exp(-dt * 4));
        if (!e.tg) e.tg = { mark: telegraph(), x: 0, z: 0 };
        if (e.t < 0.35) { e.tg.x = e.x + Math.sin(e.face) * 3.4; e.tg.z = e.z + Math.cos(e.face) * 3.4; }
        const mk = e.tg.mark;
        mk.g.visible = true;
        mk.g.position.set(e.tg.x, groundY(e.tg.x, e.tg.z) + 0.06, e.tg.z);
        mk.g.scale.setScalar(SLAM_R);
        mk.fill.scale.setScalar(Math.min(1, e.t / T.windup));
      } else
      e.face = angLerp(e.face, toP, 1 - Math.exp(-dt * 6));
      if (e.t > T.windup) {
        e.state = 'strike'; e.t = 0; e.hit = false;
        e.lx = Math.sin(e.face) * T.lunge; e.lz = Math.cos(e.face) * T.lunge;
      }
      break;
    case 'strike': {
      if (T.lunge) { mx = e.lx; mz = e.lz; spd = Math.hypot(e.lx, e.lz) * Math.max(0, 1 - e.t / 0.3); }
      const front = (dx * Math.sin(e.face) + dz * Math.cos(e.face)) / (d || 1);
      if (T.ranged) {
        if (!e.hit && e.t > 0.05) { e.hit = true; shoot(e, T); }
      } else
      if (T.kind === 'warlord' && e.tg) {
        // Area slam: hurts anyone still inside the red circle
        if (!e.hit && e.t > 0.1) {
          e.hit = true;
          e.tg.mark.g.visible = false;
          if (Math.hypot(P.x - e.tg.x, P.z - e.tg.z) < SLAM_R + 0.4) hurtPlayer(T.dmg, e.tg.x, e.tg.z, 12, e);
        }
      } else
      if (!e.hit && e.t > (T.lunge ? 0.05 : 0.1) && d < T.range + 0.5 && front > 0.2) {
        e.hit = true;
        const before = P.hp;
        hurtPlayer(T.dmg, e.x, e.z, 8, e);
        if (e.mods?.includes('Vampiric') && P.hp < before) { e.hp = Math.min(T.hp, e.hp + (before - P.hp) * 1.5); sparks.burst(e.x, e.y + 1, e.z, '#ff4a6a', 10, 3, 0.08, 0.4); }
      }
      if (e.t > 0.35) { e.state = 'recover'; e.t = 0; }
      break;
    }
    case 'recover':
      if (e.t > T.cd) { e.state = 'chase'; e.t = 0; }
      break;
    case 'hurt':
      if (e.t > 0.35) {
        // Finish the rest it was taking before you hit it, then chase again.
        if (e.cdLeft > 0) { e.state = 'recover'; e.t = T.cd - e.cdLeft; e.cdLeft = 0; }
        else { e.state = 'chase'; e.t = 0; }
      }
      break;
  }
  // Movement
  let vx = 0, vz = 0;
  const ml = Math.hypot(mx, mz);
  if (ml > 0.01 && spd > 0) {
    vx = (mx / ml) * spd; vz = (mz / ml) * spd;
    if (e.state === 'wander') e.face = angLerp(e.face, Math.atan2(mx, mz), 1 - Math.exp(-dt * 5));
  }
  vx += e.kbx; vz += e.kbz;
  e.kbx *= Math.pow(0.002, dt); e.kbz *= Math.pow(0.002, dt);
  const nx = e.x + vx * dt, nz = e.z + vz * dt;
  if (walkable(nx, e.z)) e.x = nx;
  if (walkable(e.x, nz)) e.z = nz;
  // Keep apart from each other and from the player
  for (const o of enemies) {
    if (o === e || o.state === 'dead') continue;
    const ox = e.x - o.x, oz = e.z - o.z, od = Math.hypot(ox, oz), min = e.T.r + o.T.r;
    if (od < min && od > 0.001) { e.x += (ox / od) * (min - od) * 0.5; e.z += (oz / od) * (min - od) * 0.5; }
  }
  if (d < T.r + 0.45 && d > 0.001) { e.x -= (dx / d) * (T.r + 0.45 - d); e.z -= (dz / d) * (T.r + 0.45 - d); }
  collide(e, T.r);
  e.y = groundY(e.x, e.z);

  // Animation
  const moving = Math.hypot(vx, vz);
  e.phase += dt * (3 + moving * 2);
  const root = e.m.root, p = e.m.parts;
  root.position.set(e.x, e.y, e.z);
  root.rotation.y = e.face;
  if (e.m.anim) {
    const k = e.m.anim;
    const busy = e.state === 'windup' || e.state === 'strike' || (e.state === 'recover' && e.t < 0.45);
    if (!busy) {
      if (e.state === 'hurt' && (e.broken ?? 0) > 0.3 && k.has('Kneel')) k.play('Kneel', { once: true, speed: 2.2, fade: 0.08 });
      else if (e.state === 'hurt') k.play('Block', { speed: 2.5, fade: 0.06 });
      else if (moving > 3) k.play('Run', { speed: clamp(moving / 6, 0.7, 1.5), fade: 0.2 });
      else if (moving > 0.3) k.play('Walk', { speed: clamp(moving / 2.4, 0.6, 1.6), fade: 0.2 });
      else k.play('Idle', { fade: 0.3 });
    }
    k.update(dt);
  } else if (e.m.beast) {
    // skeleton-free creature: its legs, wings and jelly are bent on the graphics card
    const u = e.m.beast.uni, go = Math.min(1, moving / 3);
    u.uT.value += dt * (0.55 + go * 0.75);
    u.uMove.value += (go - u.uMove.value) * Math.min(1, dt * 8);
    u.uAtk.value = e.state === 'windup' ? -0.5 * Math.min(1, e.t / T.windup) : e.state === 'strike' ? Math.sin(Math.min(1, e.t / 0.3) * Math.PI) : u.uAtk.value * Math.max(0, 1 - dt * 10);
  } else if (T.kind === 'slime') {
    const hop = moving > 0.5 ? Math.abs(Math.sin(e.phase)) * 0.5 : Math.abs(Math.sin(e.phase * 0.5)) * 0.08;
    let sy = 1 + Math.sin(e.phase * 2) * 0.06;
    if (e.state === 'windup') sy = 1 - Math.min(0.35, e.t / T.windup * 0.35);
    p.body.position.y = hop + (e.state === 'strike' ? Math.sin(Math.min(1, e.t / 0.35) * Math.PI) * 0.9 : 0);
    p.body.scale.set(1 + (1 - sy) * 0.6, sy, 1 + (1 - sy) * 0.6);
  } else if (T.kind === 'spider') {
    const s = Math.min(1, moving / 3) + 0.15;
    for (let i = 0; i < 8; i++) {
      const leg = p[`l${i}`];
      const side = i < 4 ? -1 : 1;
      const base = side * (Math.PI / 2) - side * ((i % 4) - 1.5) * 0.45;
      leg.rotation.y = base + Math.sin(e.phase * 2.2 + (i % 2) * Math.PI + (i < 4 ? 0 : Math.PI / 2)) * 0.35 * s;
      leg.rotation.x = Math.max(0, Math.sin(e.phase * 2.2 + (i % 2) * Math.PI)) * -0.25 * s;
    }
    p.body.position.y = Math.abs(Math.sin(e.phase * 2.2)) * 0.05 + (e.state === 'windup' ? -0.15 : 0);
    p.body.rotation.x = e.state === 'windup' ? -0.35 : e.state === 'strike' ? 0.15 : 0;
  } else if (T.kind === 'wolf') {
    const s = Math.min(1, moving / 3);
    p.l0.rotation.x = Math.sin(e.phase * 1.5) * 0.7 * s;
    p.l3.rotation.x = Math.sin(e.phase * 1.5) * 0.7 * s;
    p.l1.rotation.x = -Math.sin(e.phase * 1.5) * 0.7 * s;
    p.l2.rotation.x = -Math.sin(e.phase * 1.5) * 0.7 * s;
    p.tail.rotation.y = Math.sin(e.phase * 2) * 0.4;
    p.body.rotation.x = e.state === 'windup' ? 0.18 : e.state === 'strike' ? -0.25 : 0;
    p.body.position.y = e.state === 'windup' ? -0.12 : 0;
  } else if (T.kind === 'big') {
    const s = Math.min(1, moving / 2);
    p.legL.rotation.x = Math.sin(e.phase * 1.2) * 0.4 * s;
    p.legR.rotation.x = -Math.sin(e.phase * 1.2) * 0.4 * s;
    let arm = Math.sin(e.phase) * 0.15;
    if (e.state === 'windup') arm = -2.6 * ease(e.t / (T.windup * 0.7));
    else if (e.state === 'strike') arm = -2.6 + ease(e.t / 0.12) * 3;
    p.armL.rotation.x = arm; p.armR.rotation.x = arm;
    if (e.state === 'strike' && e.t < dt * 1.5) { sfx.boom(); shake = Math.max(shake, 0.4); dust.ring(e.x + Math.sin(e.face) * 2, 0.2, e.z + Math.cos(e.face) * 2, '#9a8f80', 20, 6, 0.25, 0.5); }
  } else if (T.kind === 'cd' && e.m.cd) {
    // Claude Design monster: its own idle/attack animation, timed to the game's wind-up and strike
    const IMP = 1.1, END = 2.3;
    let u = -1;
    if (e.state === 'windup') u = Math.min(1, e.t / T.windup) * IMP;
    else if (e.state === 'strike') u = IMP + Math.min(1, e.t / 0.35) * 0.35;
    else if (e.state === 'recover') u = IMP + 0.35 + Math.min(1, e.t / Math.max(0.3, T.cd)) * (END - IMP - 0.35);
    if (u >= 0) e.m.cd.update('attack', u); else e.m.cd.update('idle', time + e.phase);
    // walking on top: swing whatever legs this creature has
    const s = Math.min(1, moving / 3), ph = e.phase * 1.7, rg = e.m.cd.rig;
    if (s > 0.05 && u < 0) {
      const sw = Math.sin(ph) * 0.65 * s;
      if (rg.legL && rg.legR) { rg.legL.rotation.x += sw; rg.legR.rotation.x -= sw; if (rg.kneeL) rg.kneeL.rotation.x += Math.max(0, -sw) * 0.9; if (rg.kneeR) rg.kneeR.rotation.x += Math.max(0, sw) * 0.9; if (rg.armL) rg.armL.rotation.x -= sw * 0.5; if (rg.armR) rg.armR.rotation.x += sw * 0.5; }
      for (const [n, k] of [['legFL', 1], ['legBR', 1], ['legFR', -1], ['legBL', -1]] as const) if (rg[n]) rg[n].rotation.x += sw * k;
      for (let i = 0; i < 4; i++) for (const sd of ['L', 'R']) { const l = rg[`leg${sd}${i}`]; if (l) l.rotation.x += Math.sin(ph * 1.4 + i * 1.6 + (sd === 'L' ? 0 : Math.PI)) * 0.3 * s; }
      if (rg.body) rg.body.position.y += Math.abs(Math.sin(ph)) * 0.04 * s;
    }
  } else if (T.kind === 'warlord') {
    // Lumbering giant: heavy sway when walking, rears back for the slam, anchor drags behind
    const s = Math.min(1, moving / 1.5);
    const body = p.body as THREE.Object3D, up = p.upper as THREE.Object3D, jaw = p.jaw as THREE.Object3D;
    body.position.y = Math.abs(Math.sin(e.phase * 0.9)) * 0.08 * s;
    body.rotation.z = Math.sin(e.phase * 0.9) * 0.05 * s;
    let lean = 0.3 + Math.sin(e.phase * 0.5) * 0.03, twist = 0.16;
    if (e.state === 'windup') { const k = ease(Math.min(1, e.t / (T.windup * 0.8))); lean = 0.3 - 0.45 * k; twist = 0.16 + 0.35 * k; }
    else if (e.state === 'strike') { const k = ease(Math.min(1, e.t / 0.12)); lean = -0.15 + 0.75 * k; twist = 0.51 - 0.5 * k; }
    else if (e.state === 'recover') { const k = ease(Math.min(1, e.t / 0.8)); lean = 0.6 - 0.3 * k; twist = 0.01 + 0.15 * k; }
    up.rotation.x = lean; up.rotation.y = twist;
    jaw.rotation.x = 0.18 + (e.state === 'windup' ? 0.35 * Math.min(1, e.t / 0.4) : 0);
    if (e.state === 'windup' && e.t < dt * 1.5) sfx.roar();
    if (e.state === 'strike' && e.t < dt * 1.5 && e.tg) { sfx.boom(); shake = Math.max(shake, 0.7); dust.ring(e.tg.x, groundY(e.tg.x, e.tg.z) + 0.2, e.tg.z, '#9a8f80', 28, 8, 0.3, 0.6); sparks.burst(e.tg.x, groundY(e.tg.x, e.tg.z) + 0.3, e.tg.z, '#ffb347', 14, 6, 0.08, 0.4); }
  } else {
    const s = Math.min(1, moving / 2);
    p.legL.rotation.x = Math.sin(e.phase * 1.4) * 0.8 * s;
    p.legR.rotation.x = -Math.sin(e.phase * 1.4) * 0.8 * s;
    p.armL.rotation.x = -Math.sin(e.phase * 1.4) * 0.6 * s;
    if (e.state === 'windup') p.armR.rotation.x = -Math.PI * 0.95 * Math.min(1, e.t / (T.windup * 0.6));
    else if (e.state === 'strike') p.armR.rotation.x = -Math.PI * 0.95 + ease(e.t / 0.15) * 2.5;
    else p.armR.rotation.x = Math.sin(e.phase * 1.4) * 0.6 * s - 0.3;
  }
  if (e.flash > 0) tint(e.m, '#ffffff', cine.manual ? 0.45 : 2);
  else if (e.state === 'windup' && !cine.manual) tint(e.m, '#ff2020', 0.4 + Math.sin(e.t * 30) * 0.3); // the red warning is for players, not for films
  else tint(e.m, '#000', 0);

  // Health bar
  if (T.boss) {
    if (e.state !== 'wander' && d < 30) {
      bossBar.hidden = false;
      bossName.textContent = T.name;
      bossFill.style.width = `${(Math.max(0, e.hp) / (e.partyMax ?? T.hp)) * 100}%`;
      if (partyBossHere()) online.bossBase = T.hp;
    }
    e.bar.style.display = 'none';
    return;
  }
  const show = (e.hp < T.hp || e.state !== 'wander' || !!e.mods) && d < 30;
  if (show) {
    const [sx, sy, vis] = project(e.x, e.y + (T.kind === 'slime' ? 1.6 : e.m.top ? e.m.top * e.base : T.kind === 'knight' ? 2.7 * e.base : 2.3), e.z);
    e.bar.style.display = vis ? 'block' : 'none';
    e.bar.style.transform = `translate(${sx}px, ${sy}px) translate(-50%, -50%)`;
    (e.bar.firstChild as HTMLElement).style.width = `${(Math.max(0, e.hp) / T.hp) * 100}%`;
  } else e.bar.style.display = 'none';
}

// =====================================================================
// Boss: the Stone Warden
// =====================================================================
type BState = 'sleep' | 'wake' | 'idle' | 'slam' | 'throw' | 'charge' | 'wave' | 'recover' | 'enrage' | 'dead';
const B = {
  m: HERO_X ? grimWarden(warden()) : warden(), x: ARENA.x, z: ARENA.z - 3, y: 0.4, face: 0, hp: 1800, max: 1800,
  state: 'sleep' as BState, t: 0, cd: 2, phase: 1, flash: 0, tx: 0, tz: 0, hit: false,
  thrown: 0, cx: 0, cz: 0, waveR: 0, waveHit: false, beaten: false, anim: 0,
};
scene.add(B.m.root);
if (HERO_X) enemyLook(B.m.root, 'boss', 2.4);
const RED = new THREE.MeshBasicMaterial({ color: '#ff3020', transparent: true, opacity: 0.35, depthWrite: false });
const RED_EDGE = new THREE.MeshBasicMaterial({ color: '#ff5a3a', transparent: true, opacity: 0.9, depthWrite: false, side: THREE.DoubleSide });
function telegraph() {
  const g = new THREE.Group();
  const fill = new THREE.Mesh(new THREE.CircleGeometry(1, 32).rotateX(-Math.PI / 2), RED);
  const edge = new THREE.Mesh(new THREE.RingGeometry(0.94, 1, 40).rotateX(-Math.PI / 2), RED_EDGE);
  g.add(fill, edge);
  g.visible = false;
  scene.add(g);
  return { g, fill };
}
const slamMark = telegraph();
const SLAM_R = 3.2; // Malgrath's slam circle
interface Rock { mesh: THREE.Mesh; mark: ReturnType<typeof telegraph>; sx: number; sy: number; sz: number; tx: number; tz: number; t: number; dur: number }
const rocks: Rock[] = [];
const rockMat = new THREE.MeshStandardMaterial({ color: '#7a7a84', flatShading: true });
const waveMesh = new THREE.Mesh(
  new THREE.RingGeometry(0.85, 1, 64).rotateX(-Math.PI / 2),
  new THREE.MeshBasicMaterial({ color: '#ffb347', transparent: true, opacity: 0.9, side: THREE.DoubleSide, blending: THREE.AdditiveBlending, depthWrite: false }),
);
waveMesh.visible = false;
scene.add(waveMesh);

const bossBar = $('bossbar');
const bossName = bossBar.querySelector('.name') as HTMLElement;
const bossFill = bossBar.querySelector('i') as HTMLElement;
function bossStart() {
  B.state = 'wake';
  B.t = 0;
  sfx.roar();
  shake = 0.8;
  bossBar.hidden = false;
  bossName.textContent = 'The Stone Warden';
  toast('THE STONE WARDEN', 'boss');
  if (stage < 6) setStage(6);
  if (!flags.has('wardenWoke')) {
    flags.add('wardenWoke');
    openDialog({ name: 'The Stone Warden', lines: ['SMALL... ONE...', 'YOU CARRY... THE SHARDS... OF THE HEART.', 'A HUNDRED YEARS... I HAVE GUARDED IT. NO HAND... WILL TAKE IT.', 'IF YOU WANT IT... TAKE IT... FROM MY STONE.'] });
  }
}
function bossReset() {
  B.state = 'sleep';
  B.hp = B.max;
  B.phase = 1;
  B.x = ARENA.x; B.z = ARENA.z - 3;
  bossBar.hidden = true;
  slamMark.g.visible = false;
  waveMesh.visible = false;
  for (const r of rocks) { scene.remove(r.mesh); scene.remove(r.mark.g); }
  rocks.length = 0;
  bossBar.classList.remove('enraged');
}

function damageBoss(dmg: number, crit: boolean) {
  if (B.state === 'sleep' || B.state === 'dead' || B.state === 'wake') return;
  B.hp -= dmg;
  B.flash = 0.12; if (HERO_X) sfx.hit('stone', crit);
  floatText(String(dmg), B.x + rand(-1, 1), B.y + 5, B.z, crit ? 'crit' : 'dmg');
  sparks.burst(P.x + Math.sin(P.face) * 1.6, P.y + 1.3, P.z + Math.cos(P.face) * 1.6, crit ? '#ffd23f' : '#ffffff', 12, 6, 0.08, 0.35);
  dust.burst(B.x, B.y + 3, B.z, '#8a8a94', 4, 4, 0.18, 0.7);
  if (B.hp <= 0) {
    B.hp = 0;
    B.state = 'dead';
    felledBanner('The Stone Warden');
    B.t = 0;
    for (let i = 0; i < 5; i++) dropItem(makeItem(itemLevel() + 2, { find: G.find + 50, minRarity: i < 2 ? 2 : 1, legendaryBonus: 10 }), B.x + rand(-3, 3), B.z + rand(-3, 3) + 3);
    sfx.roar();
    shake = 1;
    slamMark.g.visible = false;
    waveMesh.visible = false;
  } else if (B.phase === 2 && B.hp < B.max * 0.25) {
    B.phase = 3;
    B.state = 'enrage';
    B.t = 0;
    slamMark.g.visible = false;
    sfx.roar();
    shake = 1;
    toast('The Warden calls its servants!', 'boss');
    for (let i = 0; i < 3; i++) {
      const a = (i / 3) * Math.PI * 2;
      const x = ARENA.x + Math.cos(a) * 9, z = ARENA.z + Math.sin(a) * 9;
      spawnAt(TYPES.skeleton, x, z, { x, z, r: 12, types: [], max: 0, timer: 0 });
      sparks.burst(x, 1, z, '#5ff3ff', 30, 5, 0.12, 0.8);
    }
  } else if (B.phase === 1 && B.hp < B.max * 0.5) {
    B.phase = 2;
    B.state = 'enrage';
    B.t = 0;
    slamMark.g.visible = false;
    sfx.roar();
    shake = 0.7;
    toast('The Warden is ENRAGED!', 'boss');
    bossBar.classList.add('enraged');
    for (const m of B.m.mats) if (m.userData.baseIntensity > 1) { m.userData.baseEmissive = new THREE.Color('#ff1a00'); m.userData.baseIntensity = 4; }
  }
}

function bossHand(side: 'armL' | 'armR') {
  const v = new THREE.Vector3(0, -2.5, 0.1);
  B.m.parts[side].localToWorld(v);
  return v;
}

let dmgScale = 1;
function updateBoss(dt: number) {
  dmgScale = B.phase === 3 ? 1.35 : 1;
  updateBossInner(dt);
  dmgScale = 1;
}
function updateBossInner(dt: number) {
  B.t += dt;
  B.flash = Math.max(0, B.flash - dt);
  const dx = P.x - B.x, dz = P.z - B.z, d = Math.hypot(dx, dz);
  const toP = Math.atan2(dx, dz);
  const p = B.m.parts;
  const fast = B.phase >= 2;
  const pd = Math.hypot(P.x - ARENA.x, P.z - ARENA.z);
  B.anim += dt;

  if (B.state !== 'sleep' && B.state !== 'dead' && (P.state === 'dead' || pd > ARENA.r + 10)) bossReset();

  // Default pose
  let armX = 0, bodyY = 0, crouch = 0;
  switch (B.state) {
    case 'sleep':
      crouch = 1;
      if (pd < ARENA.r - 3 && P.state !== 'dead' && mode === 'play' && !B.beaten) bossStart();
      break;
    case 'wake':
      crouch = 1 - ease(B.t / 1.6);
      armX = -Math.sin(Math.min(1, B.t / 1.6) * Math.PI) * 2.4;
      if (B.t > 2) { B.state = 'idle'; B.t = 0; B.cd = 1; }
      break;
    case 'enrage':
      armX = -2.6;
      if (Math.random() < 0.5) sparks.burst(B.x, B.y + 3.2, B.z, '#ff4a1a', 3, 6, 0.12, 0.5);
      if (B.t > 1.6) { B.state = 'idle'; B.t = 0; B.cd = 0.5; }
      break;
    case 'idle': {
      B.face = angLerp(B.face, toP, 1 - Math.exp(-dt * 3));
      const want = 4.5;
      if (d > want) {
        const sp = fast ? 2.6 : 1.7;
        B.x += (dx / d) * sp * dt;
        B.z += (dz / d) * sp * dt;
      }
      B.cd -= dt;
      if (B.cd <= 0) {
        const near = d < 7;
        const opts: BState[] = near ? ['slam', 'slam', fast ? 'wave' : 'throw'] : ['throw', fast ? 'charge' : 'slam', fast ? 'wave' : 'throw'];
        B.state = opts[Math.floor(Math.random() * opts.length)];
        B.t = 0; B.hit = false; B.thrown = 0;
        if (B.state === 'slam') { B.tx = P.x; B.tz = P.z; }
        if (B.state === 'charge') { B.cx = Math.sin(toP); B.cz = Math.cos(toP); }
      }
      break;
    }
    case 'slam': {
      const wind = fast ? 0.85 : 1.15;
      B.face = angLerp(B.face, Math.atan2(B.tx - B.x, B.tz - B.z), 1 - Math.exp(-dt * 4));
      slamMark.g.visible = B.t < wind;
      slamMark.g.position.set(B.tx, groundY(B.tx, B.tz) + 0.05, B.tz);
      slamMark.g.scale.setScalar(3.6);
      slamMark.fill.scale.setScalar(Math.min(1, B.t / wind));
      armX = B.t < wind ? -2.8 * ease(B.t / (wind * 0.6)) : -2.8 + ease((B.t - wind) / 0.12) * 3.2;
      if (B.t >= wind && !B.hit) {
        B.hit = true;
        sfx.boom();
        shake = 0.6;
        dust.ring(B.tx, groundY(B.tx, B.tz) + 0.2, B.tz, '#9a8f80', 30, 8, 0.3, 0.6);
        dust.burst(B.tx, groundY(B.tx, B.tz) + 0.5, B.tz, '#8a8178', 20, 6, 0.25, 0.9);
        sparks.burst(B.tx, groundY(B.tx, B.tz) + 0.3, B.tz, '#ffb347', 16, 8, 0.1, 0.4);
        if (Math.hypot(P.x - B.tx, P.z - B.tz) < 3.6) hurtPlayer(fast ? 32 : 26, B.tx, B.tz);
      }
      if (B.t > wind + 0.9) { B.state = 'idle'; B.t = 0; B.cd = fast ? 0.6 : 1.2; }
      break;
    }
    case 'throw': {
      const n = fast ? 5 : 3;
      B.face = angLerp(B.face, toP, 1 - Math.exp(-dt * 5));
      const k = (B.t % 0.45) / 0.45;
      armX = B.thrown < n ? -3 + ease(k) * 2.4 : 0;
      if (B.thrown < n && B.t > 0.45 * (B.thrown + 1)) {
        B.thrown++;
        const from = bossHand(B.thrown % 2 ? 'armR' : 'armL');
        const tx = P.x + P.kbx * 0 + rand(-1.6, 1.6), tz = P.z + rand(-1.6, 1.6);
        const mark = telegraph();
        mark.g.visible = true;
        mark.g.scale.setScalar(1.8);
        mark.g.position.set(tx, groundY(tx, tz) + 0.05, tz);
        const mesh = new THREE.Mesh(new THREE.DodecahedronGeometry(0.6, 0), rockMat);
        mesh.castShadow = true;
        scene.add(mesh);
        rocks.push({ mesh, mark, sx: from.x, sy: from.y, sz: from.z, tx, tz, t: 0, dur: 0.95 });
        sfx.swing();
      }
      if (B.thrown >= n && B.t > 0.45 * (n + 1) + 0.6) { B.state = 'idle'; B.t = 0; B.cd = fast ? 0.8 : 1.4; }
      break;
    }
    case 'charge': {
      const wind = 0.8;
      if (B.t < wind) {
        B.face = angLerp(B.face, toP, 1 - Math.exp(-dt * 6));
        B.cx = Math.sin(B.face); B.cz = Math.cos(B.face);
        armX = -1.2;
        crouch = 0.3;
      } else {
        const nx = B.x + B.cx * 17 * dt, nz = B.z + B.cz * 17 * dt;
        if (Math.hypot(nx - ARENA.x, nz - ARENA.z) < ARENA.r - 2.5 && B.t < wind + 1.3) {
          B.x = nx; B.z = nz;
          if (Math.random() < 0.6) dust.burst(B.x, B.y + 0.3, B.z, '#9a8f80', 2, 2, 0.25, 0.6);
          if (!B.hit && d < 2.8) { B.hit = true; hurtPlayer(28, B.x, B.z, 16); }
        } else {
          sfx.boom();
          shake = 0.5;
          B.state = 'recover';
          B.t = 0;
        }
        armX = 0.8;
      }
      break;
    }
    case 'wave': {
      const wind = 0.75;
      if (B.t < wind) {
        bodyY = Math.sin((B.t / wind) * Math.PI) * 2.2;
        armX = -2.6;
      } else {
        if (!waveMesh.visible && B.t < wind + 0.1) {
          sfx.boom();
          shake = 0.7;
          waveMesh.visible = true;
          B.waveR = 1;
          B.waveHit = false;
          dust.ring(B.x, B.y + 0.3, B.z, '#9a8f80', 36, 10, 0.3, 0.7);
        }
        B.waveR += 12 * dt;
        waveMesh.position.set(B.x, B.y + 0.15, B.z);
        waveMesh.scale.setScalar(B.waveR);
        (waveMesh.material as THREE.MeshBasicMaterial).opacity = Math.max(0, 1 - B.waveR / 24);
        if (!B.waveHit && Math.abs(d - B.waveR) < 0.9) { B.waveHit = true; hurtPlayer(22, B.x, B.z, 12); }
        if (B.waveR > 24) { waveMesh.visible = false; B.state = 'idle'; B.t = 0; B.cd = 1.1; }
      }
      break;
    }
    case 'recover':
      crouch = 0.4;
      if (B.t > 1.4) { B.state = 'idle'; B.t = 0; B.cd = 0.6; }
      break;
    case 'dead':
      crouch = Math.min(1.4, B.t * 0.6);
      B.m.root.rotation.z = Math.min(0.5, B.t * 0.25);
      if (Math.random() < 0.7) dust.burst(B.x + rand(-2, 2), B.y + rand(1, 4), B.z + rand(-2, 2), '#8a8a94', 2, 3, 0.3, 1);
      if (Math.random() < 0.3) sparks.burst(B.x, B.y + 3, B.z, '#ff8c1a', 4, 5, 0.12, 0.6);
      if (B.t > 3 && !B.beaten) {
        B.beaten = true;
        sparks.burst(B.x, B.y + 3, B.z, '#ffd23f', 80, 12, 0.15, 1.4);
        sfx.boom();
        scene.remove(B.m.root);
        bossLight.intensity = 0;
        bossBar.hidden = true;
        P.gold += 300;
        gainXp(500);
        setStage(7);
        storyWhenFree(() => story([{
          name: 'The Stone Warden', lines: [
            'Enough... You fight like the ones who made me.',
            'Listen, small one. I did not wake on my own. Something struck my seal. Again and again.',
            'An orc. Huge. He drags an iron anchor on a chain. He wants the Heart.',
            'He thinks it will make him a god. It would only burn your valley down.',
            'Take the Heart from my chest... Keep it from him...',
          ],
        }, {
          name: 'The Ember Heart', lines: ['The Warden crumbles. A warm, beating light rolls out of the stone and into your hands.', 'The Ember Heart. It is yours to carry now.'],
        }], () => victory(1)), 600);
      }
      break;
  }

  // Rocks in flight
  for (let i = rocks.length - 1; i >= 0; i--) {
    const r = rocks[i];
    r.t += dt;
    const k = Math.min(1, r.t / r.dur);
    const gy = groundY(r.tx, r.tz);
    r.mesh.position.set(r.sx + (r.tx - r.sx) * k, r.sy + (gy - r.sy) * k + Math.sin(k * Math.PI) * 6, r.sz + (r.tz - r.sz) * k);
    r.mesh.rotation.x += dt * 8; r.mesh.rotation.z += dt * 6;
    r.mark.fill.scale.setScalar(k);
    if (k >= 1) {
      dust.burst(r.tx, gy + 0.3, r.tz, '#8a8178', 14, 5, 0.22, 0.7);
      sparks.burst(r.tx, gy + 0.3, r.tz, '#ffb347', 6, 5, 0.08, 0.3);
      sfx.hit();
      shake = Math.max(shake, 0.25);
      if (Math.hypot(P.x - r.tx, P.z - r.tz) < 1.9) hurtPlayer(18, r.tx, r.tz);
      scene.remove(r.mesh);
      scene.remove(r.mark.g);
      rocks.splice(i, 1);
    }
  }

  // Keep the player out of the boss
  if (B.state !== 'dead' && d < 2.6 && d > 0.001) { P.x = B.x + (dx / d) * 2.6; P.z = B.z + (dz / d) * 2.6; }

  // Pose and lights
  if (B.beaten) return;
  B.y = groundY(B.x, B.z);
  const root = B.m.root;
  root.position.set(B.x, B.y + bodyY - crouch * 1.3, B.z);
  root.rotation.y = B.face;
  const breathe = Math.sin(B.anim * 2) * 0.05;
  p.armL.rotation.x = armX + breathe;
  p.armR.rotation.x = armX - breathe;
  p.head.rotation.x = crouch * 0.6;
  p.body.rotation.x = crouch * 0.35;
  const walking = B.state === 'idle' && d > 4.5;
  p.legL.rotation.x = walking ? Math.sin(B.anim * 4) * 0.35 : 0;
  p.legR.rotation.x = walking ? -Math.sin(B.anim * 4) * 0.35 : 0;
  if (B.flash > 0) tint(B.m, '#ffffff', 1.5);
  else if (B.state === 'sleep') tint(B.m, '#000', 0), B.m.mats.forEach((m) => { if (m.userData.baseIntensity > 1) m.emissiveIntensity = 0.3 + Math.sin(B.anim) * 0.2; });
  else if (B.state === 'charge' && B.t < 0.8) tint(B.m, '#ff2020', 0.5 + Math.sin(B.t * 30) * 0.3);
  else tint(B.m, '#000', 0);
  bossLight.position.set(B.x, B.y + 3.5, B.z + 1.5);
  bossLight.intensity = B.state === 'sleep' ? 2 : B.phase === 2 ? 40 : 20;
  if (B.state !== 'sleep') bossFill.style.width = `${(B.hp / B.max) * 100}%`;
}

// =====================================================================
// Player actions and update
// =====================================================================
function nearestEnemy(range: number, cone = -1) {
  let best: { x: number; z: number } | null = null, bd = range;
  const fx = Math.sin(P.face), fz = Math.cos(P.face);
  const targets: Array<{ x: number; z: number; r: number }> = enemies.filter((e) => e.state !== 'dead').map((e) => ({ x: e.x, z: e.z, r: 0 }));
  if (!B.beaten && B.state !== 'sleep' && B.state !== 'dead') targets.push({ x: B.x, z: B.z, r: 2 });
  for (const t of targets) {
    const dx = t.x - P.x, dz = t.z - P.z, d = Math.hypot(dx, dz) - t.r;
    if (d < bd && (cone < -0.99 || (dx * fx + dz * fz) / (d + t.r || 1) > cone)) { bd = d; best = t; }
  }
  return best;
}

// The rust look plays through the class kit (heroskills.ts). The code below it is the earlier warrior, kept for ?look=old.
const kit = new HeroKit<Enemy>({
  P, heroK, gear: heroGear, enemies,
  boss: () => (!dungeon && !B.beaten && B.state !== 'sleep' && B.state !== 'dead' && B.state !== 'wake' ? { x: B.x, z: B.z, y: B.y, r: 2.2 } : null),
  damageEnemy, damageBoss, hitSecrets, atk, critChance, critMult, atkSpeed,
  G: () => G, walkable, groundY, moveDir,
  pointer: () => ({ foe: lockOn ?? attackTarget ?? (mouseSeen && !mobile ? enemyAt(mouseX, mouseY) : null), ground: mouseSeen && !mobile ? groundAt(mouseX, mouseY) : null }),
  time: () => time, playing: () => mode === 'play',
  floatText: (s, x, y, z, c) => { if (c === 'info') sfx.uiError(); floatText(s, x, y, z, c); }, sfx: kitSfx,
  light: (x, y, z, k) => { fireLight.position.set(x, y, z); fireLight.intensity = Math.max(fireLight.intensity, k); },
  setWarCry: (t) => { warCryT = t; },
  emberBurst, swung: () => { tut.swings++; }, defended: () => { tut.defended = true; },
}, heroClass, HERO_X);
kit.warLeft = () => warCryT;
soundProbe(() => ({ cls: heroClass, blocking: P.blocking && P.state === 'idle', lantern: kit.lanternT, live: HERO_X && mode === 'play' }));
initVfx(scene, groundY, camera);
vfxHooks.shake = (v) => { shake = Math.max(shake, v); };
vfxHooks.stop = (s) => { freeze = Math.max(freeze, s); };
/** Become another class: its body, its tools, its skills on the bar. (The numbers are set by whoever starts the game.) */
async function setHeroClass(cls: HeroClass) {
  if (!HERO_X) return;
  const changed = cls !== heroClass;
  heroClass = cls;
  nameTiers();
  kit.setClass(cls);
  if (!changed) { setSwordGlow(); return; }
  const t = Math.max(0, tierWanted);
  try {
    const a = await classAsset(cls, t);
    if (heroClass !== cls) return;
    heroK.setAsset(a);
    heroTier = t;
    setSwordGlow();
  } catch { /* keep the body we have */ }
}

function attack() {
  if (HERO_X) { kit.attack(); return; }
  if (mode !== 'play' || P.state === 'dead' || P.state === 'roll' || P.state === 'hurt') return;
  if (P.state === 'attack') { if (P.t > 0.12) P.queued = true; return; }
  P.combo = time - P.lastAttack < 0.5 ? (P.combo + 1) % 3 : 0;
  startSwing();
}
function startSwing() {
  tut.swings++;
  P.state = 'attack';
  P.t = 0;
  P.queued = false;
  P.hitDone = false;
  const t = nearestEnemy(4.5);
  if (t) P.face = Math.atan2(t.x - P.x, t.z - P.z);
  heroK.play(P.combo === 2 ? 'Spin' : 'Slash', { restart: true, once: true, speed: (P.combo === 2 ? 2.6 : 2.8) * atkSpeed(), fade: 0.06 });
  sfx.swing();
}
function swingHit() {
  const fx = Math.sin(P.face), fz = Math.cos(P.face);
  const mult = (P.combo === 2 ? 1.6 : 1) * (whirlT > 0 ? 1.4 : 1);
  const spin = P.combo === 2;
  const reach = spin ? (G.powers.has('ironGrip') || whirlT > 0 ? 4.6 : 3.0) : 2.5;
  let any = false, big = spin, killed = false, hits = 0;
  let firstHit: Enemy | null = null;
  for (const e of enemies) {
    if (e.state === 'dead') continue;
    const dx = e.x - P.x, dz = e.z - P.z, d = Math.hypot(dx, dz);
    if (d < reach + e.T.r && (spin || (dx * fx + dz * fz) / (d || 1) > 0.2 || d < 1)) {
      const crit = Math.random() < critChance();
      const dmg = Math.round(atk() * mult * rand(0.9, 1.1) * (crit ? critMult() : 1));
      firstHit ??= e;
      damageEnemy(e, dmg, crit, dx, dz, P.combo === 2 ? 11 : 7);
      any = true; hits++;
      if (crit) { big = true; if (G.powers.has('whisperfang')) P.mp = Math.min(P.maxMp, P.mp + 4); }
      if ((e.state as EState) === 'dead') killed = true;
    }
  }
  if (!B.beaten) {
    const dx = B.x - P.x, dz = B.z - P.z, d = Math.hypot(dx, dz);
    if (d < reach + 2.2 && (spin || (dx * fx + dz * fz) / (d || 1) > 0.2)) {
      const crit = Math.random() < critChance();
      damageBoss(Math.round(atk() * mult * rand(0.9, 1.1) * (crit ? critMult() : 1)), crit);
      any = true; hits++;
    }
  }
  if (hitSecrets(P.x + fx * 2.2, P.z + fz * 2.2, 1.4, false)) any = true;
  // Hit-stop: a tiny freeze sells the impact. Bigger moments freeze a little longer.
  if (hits && G.lifeOnHit) P.hp = Math.min(P.maxHp, P.hp + G.lifeOnHit * hits);
  if (firstHit && G.powers.has('emberfall') && Math.random() < 0.2) emberBurst(firstHit.x, firstHit.z);
  if (any) {
    sfx.hit();
    freeze = killed ? 0.11 : big ? 0.08 : 0.05;
    shake = Math.max(shake, killed ? 0.35 : spin ? 0.3 : big ? 0.22 : 0.15);
  }
}
function useSkill(id: SkillId) {
  if (HERO_X) { kit.skill(id); return; }
  if (mode !== 'play' || P.state === 'dead' || P.state === 'roll' || P.state === 'hurt') return;
  const sk = SKILLS[id];
  if (skillCd[id] > 0) { floatText(`${sk.name}: ${skillCd[id].toFixed(1)}s`, P.x, P.y + 2.4, P.z, 'info'); return; }
  if (P.mp < sk.mp) { floatText('Not enough MP', P.x, P.y + 2.4, P.z, 'info'); return; }
  P.mp -= sk.mp;
  skillCd[id] = sk.cd;
  if (id === 'whirl') {
    whirlT = 0.9;
    P.combo = 2;
    startSwing();
    sparks.ring(P.x, P.y + 0.6, P.z, '#e8c8ff', 36, 8, 0.12, 0.45);
  } else if (id === 'cry') {
    warCryT = 8;
    P.state = 'cast'; P.t = 0;
    heroK.play('WarCry', { restart: true, once: true, speed: 2, fade: 0.08 });
    sfx.roar();
    shake = Math.max(shake, 0.3);
    floatText('WAR CRY', P.x, P.y + 2.8, P.z, 'crit');
    sparks.ring(P.x, P.y + 0.3, P.z, '#ff8a5a', 48, 8, 0.16, 0.8);
  } else {
    const t = nearestEnemy(14, 0.3);
    if (t) P.face = Math.atan2(t.x - P.x, t.z - P.z);
    P.rollX = Math.sin(P.face); P.rollZ = Math.cos(P.face);
    P.state = 'roll'; P.t = 0; P.iframes = 0.5;
    chargeT = 0.45;
    chargeHit.clear();
    if (heroK.has('Charge')) heroK.play('Charge', { restart: true, once: true, speed: 3.2, fade: 0.05 });
    sfx.roll();
    dust.burst(P.x, P.y + 0.2, P.z, '#c8b48a', 14, 3, 0.18, 0.6, -1, 1);
  }
}
function updateSkills(dt: number) {
  if (HERO_X) kit.update(dt);
  for (const k of Object.keys(skillCd) as SkillId[]) skillCd[k] = Math.max(0, skillCd[k] - dt);
  whirlT = Math.max(0, whirlT - dt);
  warCryT = Math.max(0, warCryT - dt);
  tickBuffs(dt);
  if (chargeT > 0) {
    chargeT -= dt;
    for (const e of enemies) {
      if (e.state === 'dead' || chargeHit.has(e) || Math.hypot(e.x - P.x, e.z - P.z) > 1.9 + e.T.r) continue;
      chargeHit.add(e);
      const crit = Math.random() < critChance();
      damageEnemy(e, Math.round(atk() * 1.5 * (crit ? critMult() : 1)), crit, e.x - P.x, e.z - P.z, 13);
      freeze = Math.max(freeze, 0.05);
      shake = Math.max(shake, 0.25);
      sfx.hit();
    }
    if (!B.beaten && !chargeHit.has(B) && B.state !== 'sleep' && B.state !== 'dead' && Math.hypot(B.x - P.x, B.z - P.z) < 3.5) {
      chargeHit.add(B);
      damageBoss(Math.round(atk() * 1.5), false);
    }
  }
}
function roll() {
  if (HERO_X) { kit.dodge(); return; }
  const cost = G.powers.has('galeborn') ? 0 : 22;
  if (mode !== 'play' || P.state === 'dead' || P.state === 'roll' || P.st < cost) return;
  const [ix, iz] = moveDir();
  const l = Math.hypot(ix, iz);
  if (l > 0.1) { P.rollX = ix / l; P.rollZ = iz / l; } else { P.rollX = Math.sin(P.face); P.rollZ = Math.cos(P.face); }
  P.face = Math.atan2(P.rollX, P.rollZ);
  P.st -= cost;
  P.stDelay = 0.6;
  P.state = 'roll';
  P.t = 0;
  P.iframes = 0.42;
  tut.defended = true;
  if (heroK.has('Roll')) heroK.play('Roll', { restart: true, once: true, speed: 3, fade: 0.05 });
  sfx.roll();
  dust.burst(P.x, P.y + 0.2, P.z, '#c8b48a', 8, 2, 0.15, 0.5, -1, 1);
}
interface Fireball { mesh: THREE.Mesh; x: number; y: number; z: number; vx: number; vz: number; life: number }
const fireballs: Fireball[] = [];
const fireMat = new THREE.MeshBasicMaterial({ color: new THREE.Color('#ffb347').multiplyScalar(3), toneMapped: false });
function fire() {
  if (HERO_X) { kit.skill('fire'); return; }
  if (mode !== 'play' || P.state === 'dead' || P.state === 'roll' || P.castCd > 0) return;
  if (P.mp < 12) { floatText('Not enough MP', P.x, P.y + 2.4, P.z, 'info'); return; }
  P.mp -= 12;
  P.castCd = 0.55;
  const t = nearestEnemy(22, 0.5);
  if (t) P.face = Math.atan2(t.x - P.x, t.z - P.z);
  P.state = 'cast';
  P.t = 0;
  heroK.play('WarCry', { restart: true, once: true, speed: 3, fade: 0.08 });
  const fx = Math.sin(P.face), fz = Math.cos(P.face);
  const mesh = new THREE.Mesh(new THREE.IcosahedronGeometry(0.35, 1), fireMat);
  scene.add(mesh);
  fireballs.push({ mesh, x: P.x + fx, y: P.y + 1.3, z: P.z + fz, vx: fx * 20, vz: fz * 20, life: 1.4 });
  sfx.fire();
}
function explode(f: Fireball) {
  scene.remove(f.mesh);
  sfx.boom();
  shake = Math.max(shake, 0.3);
  sparks.burst(f.x, f.y, f.z, '#ff8c1a', 40, 9, 0.16, 0.6);
  sparks.burst(f.x, f.y, f.z, '#ffe08a', 20, 5, 0.1, 0.4);
  dust.burst(f.x, f.y, f.z, '#444444', 10, 3, 0.25, 0.9, -1, 2);
  fireLight.position.set(f.x, f.y + 1, f.z);
  fireLight.intensity = 60;
  const dmgBase = atk() * 2.2 * (1 + G.fire / 100);
  const wide = G.powers.has('cinderCrown') ? 2 : 1;
  if (wide > 1) sparks.ring(f.x, f.y, f.z, '#ff8c1a', 40, 9, 0.14, 0.5);
  for (const e of enemies) {
    if (e.state === 'dead') continue;
    const d = Math.hypot(e.x - f.x, e.z - f.z);
    if (d < 3 * wide) damageEnemy(e, Math.round(dmgBase * rand(0.9, 1.1)), false, e.x - f.x, e.z - f.z, 10);
  }
  if (!dungeon && !B.beaten && Math.hypot(B.x - f.x, B.z - f.z) < 3.6 * wide) damageBoss(Math.round(dmgBase * rand(0.9, 1.1)), false);
  hitSecrets(f.x, f.z, 2.6, true);
}
function drinkPotion() {
  if (mode !== 'play' || P.state === 'dead') return;
  if (P.potions <= 0) { floatText('No potions!', P.x, P.y + 2.4, P.z, 'info'); sfx.uiError(); return; }
  if (P.hp >= P.maxHp) { floatText('HP is full', P.x, P.y + 2.4, P.z, 'info'); return; }
  P.potions--;
  const heal = Math.round(P.maxHp * 0.45);
  P.hp = Math.min(P.maxHp, P.hp + heal);
  floatText(`+${heal}`, P.x, P.y + 2.2, P.z, 'heal');
  sparks.burst(P.x, P.y + 1, P.z, '#5dff8a', 26, 3, 0.1, 0.9, -1, 3);
  sfx.potion();
}
// Raise your shield just before a melee hit lands (within this many seconds) to parry it.
const PARRY_WINDOW = 0.3;
function parry(src: Enemy, fx: number, fz: number) {
  floatText('PARRY!', P.x, P.y + 2.7, P.z, 'crit');
  sfx.parry(heroClass);
  if (HERO_X) kit.onBlock(true);
  else {
  sparks.burst(P.x + fx * 0.9, P.y + 1.3, P.z + fz * 0.9, '#ffe08a', 34, 8, 0.1, 0.45);
  sparks.ring(P.x + fx * 0.9, P.y + 1.2, P.z + fz * 0.9, '#fff3b0', 18, 3, 0.08, 0.3);
  }
  freeze = 0.12;
  shake = Math.max(shake, 0.25);
  P.st = Math.min(P.maxSt, P.st + 15); // a clean parry gives stamina back
  P.kbx = -fx * 2; P.kbz = -fz * 2;
  tut.defended = true;
  // Stagger the attacker: a free window to hit back (bosses recover faster).
  src.state = 'hurt';
  src.t = src.T.boss ? -0.35 : -0.9;
  src.cdLeft = 0;
  src.broken = src.T.boss ? 0.9 : 1.5; // the next blow is a riposte
  src.bar.classList.add('broken');
  const d = Math.hypot(src.x - P.x, src.z - P.z) || 1;
  src.kbx = ((src.x - P.x) / d) * 6; src.kbz = ((src.z - P.z) / d) * 6;
  src.flash = 0.2;
}
let lastHurtT = -99;
// ---------- Arrows and firebolts from ranged monsters ----------
interface Shot { mesh: THREE.Object3D; vx: number; vz: number; vy: number; t: number; dmg: number; src: Enemy }
const shots: Shot[] = [];
const arrowMat = new THREE.MeshStandardMaterial({ color: '#6b4a2b', flatShading: true });
const boltMat = new THREE.MeshBasicMaterial({ color: new THREE.Color('#ff8a2a').multiplyScalar(2.5), toneMapped: false });
function shoot(e: Enemy, T: EType) {
  const fire = T.ranged === 'fire';
  const speed = fire ? 11 : 17;
  const sy = e.y + (fire ? 1.0 : 1.1);
  // aim a little ahead of where the hero is running
  const tx = P.x, tz = P.z;
  const dx = tx - e.x, dz = tz - e.z, d = Math.hypot(dx, dz) || 1;
  let mesh: THREE.Object3D;
  if (fire) mesh = new THREE.Mesh(new THREE.IcosahedronGeometry(0.18, 0), boltMat);
  else { const g = new THREE.Group(); const shaft = new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.02, 0.8, 4), arrowMat); shaft.rotation.x = Math.PI / 2; g.add(shaft); mesh = g; }
  mesh.position.set(e.x + (dx / d) * 0.6, sy, e.z + (dz / d) * 0.6);
  mesh.rotation.y = Math.atan2(dx, dz);
  scene.add(mesh);
  shots.push({ mesh, vx: (dx / d) * speed, vz: (dz / d) * speed, vy: ((P.y + 1.0) - sy) / (d / speed), t: 0, dmg: T.dmg, src: e });
  sfx.swing();
}
function updateShots(dt: number) {
  for (let i = shots.length - 1; i >= 0; i--) {
    const s = shots[i];
    s.t += dt;
    s.mesh.position.x += s.vx * dt; s.mesh.position.z += s.vz * dt; s.mesh.position.y += s.vy * dt;
    if (s.mesh instanceof THREE.Mesh) s.mesh.rotation.x += dt * 9; // firebolts tumble
    const hit = P.state !== 'dead' && Math.hypot(P.x - s.mesh.position.x, P.z - s.mesh.position.z) < 0.75;
    if (hit) hurtPlayer(s.dmg, s.mesh.position.x - s.vx * 0.05, s.mesh.position.z - s.vz * 0.05, 4, s.src);
    if (hit || s.t > 1.6 || !walkable(s.mesh.position.x, s.mesh.position.z)) {
      sparks.burst(s.mesh.position.x, s.mesh.position.y, s.mesh.position.z, s.mesh instanceof THREE.Mesh ? '#ffb347' : '#c8b08a', 8, 3, 0.06, 0.3);
      scene.remove(s.mesh); shots.splice(i, 1);
    }
  }
}

function hurtPlayer(dmg: number, sx: number, sz: number, kb = 8, src?: Enemy) {
  if (cine.manual) return; // film mode: the hero is never hit, so he never flinches or blinks
  if (P.iframes > 0 || P.state === 'dead' || mode !== 'play') return;
  lastHurtT = time;
  dmg = Math.max(1, Math.round(dmg * dmgScale * (1 - armorCut())));
  if (P.blocking && P.state === 'idle') {
    const fx = Math.sin(P.face), fz = Math.cos(P.face);
    const dx = sx - P.x, dz = sz - P.z, d = Math.hypot(dx, dz) || 1;
    const stops = HERO_X ? kit.blocks((dx * fx + dz * fz) / d) : (dx * fx + dz * fz) / d > 0.15; // the mage's ash ward stands on every side
    if (src && stops && time - P.blockStart < PARRY_WINDOW + (G.powers.has('stoneskin') ? 0.15 : 0)) { parry(src, fx, fz); return; }
    if (stops) {
      if (!G.powers.has('stoneskin')) P.st = Math.max(0, P.st - (10 + dmg * 0.6));
      P.stDelay = 0.9;
      sfx.block(heroClass);
      if (HERO_X) kit.onBlock(false); else sparks.burst(P.x + fx * 0.8, P.y + 1.3, P.z + fz * 0.8, '#ffd23f', 18, 6, 0.08, 0.35);
      floatText('Blocked', P.x, P.y + 2.6, P.z, 'info');
      P.kbx = -fx * 4; P.kbz = -fz * 4;
      shake = Math.max(shake, 0.15);
      dmg = Math.round(dmg * (HERO_X ? CLASSES[heroClass].blockLeak : 0.15));
      if (dmg <= 0) return;
      // A blocked hit that would kill you falls through to the normal hit below,
      // so death gets the same sound, red flash and knockback.
      if (P.hp - dmg > 0) {
        P.hp -= dmg;
        floatText(String(dmg), P.x, P.y + 2.2, P.z, 'hurt');
        return;
      }
    }
  }
  P.hp -= dmg;
  P.iframes = 0.6;
  shake = Math.max(shake, 0.35);
  floatText(String(dmg), P.x, P.y + 2.2, P.z, 'hurt');
  sparks.burst(P.x, P.y + 1, P.z, '#ff4040', 12, 5, 0.09, 0.4);
  hurtFlash();
  sfx.hurt();
  const dx = P.x - sx, dz = P.z - sz, d = Math.hypot(dx, dz) || 1;
  P.kbx = (dx / d) * kb; P.kbz = (dz / d) * kb;
  if (P.hp <= 0) {
    P.hp = 0;
    P.state = 'dead';
    P.t = 0;
    setTimeout(showDeath, 1800); sfx.death();
  } else if (P.state !== 'roll') { P.state = 'hurt'; P.t = 0; }
}

// Input direction in world space (from keys + joystick, relative to camera)
const keys = new Set<string>();
let blockHeld = false; // the touch block button is held
let mouseBlock = false; // the right mouse button is held over the game
let attackHeld = false; // the touch attack button is held: keep swinging
const stick = { x: 0, y: 0 };
function moveDir(): [number, number] {
  let f = 0, r = 0;
  if (isDown('up', keys)) f += 1;
  if (isDown('down', keys)) f -= 1;
  if (isDown('left', keys)) r -= 1;
  if (isDown('right', keys)) r += 1;
  f += -stick.y; r += stick.x;
  if (Math.abs(f) + Math.abs(r) > 0.05) { moveTarget = null; attackTarget = null; spotTarget = null; }
  else if (moveTarget || attackTarget) return clickDir();
  const l = Math.hypot(f, r);
  if (l > 1) { f /= l; r /= l; }
  const sy = Math.sin(camYaw), cy = Math.cos(camYaw);
  return [-sy * f + cy * r, -cy * f - sy * r];
}

function updatePlayer(dt: number) {
  P.t += dt;
  P.iframes = Math.max(0, P.iframes - dt);
  P.castCd = Math.max(0, P.castCd - dt);
  P.stDelay -= dt;
  if (P.stDelay <= 0 && P.state !== 'roll') P.st = Math.min(P.maxSt, P.st + 40 * dt);
  if (P.state !== 'dead') P.mp = Math.min(P.maxMp, P.mp + (HERO_X ? CLASSES[heroClass].mpRegen : 1.6) * dt);
  // out of combat for 6s: health comes back slowly (3% per second)
  if (P.state !== 'dead' && time - lastHurtT > 6 && P.hp < P.maxHp) P.hp = Math.min(P.maxHp, P.hp + P.maxHp * 0.03 * dt);
  let vx = 0, vz = 0;
  const [ix, iz] = mode === 'play' ? moveDir() : [0, 0];
  const il = Math.hypot(ix, iz);

  // attacking, casting or dodging: the class kit runs the move and says how the hero travels
  if (HERO_X && (P.state === 'attack' || P.state === 'roll' || P.state === 'cast')) [vx, vz] = kit.tick(dt);
  else
  switch (P.state) {
    case 'idle': {
      const wasBlocking = P.blocking;
      P.blocking = (isDown('block', keys) || blockHeld || mouseBlock) && P.st > 1 && mode === 'play';
      if (P.blocking && !wasBlocking) P.blockStart = time;
      const sprint = !P.blocking && isDown('sprint', keys);
      const sp = 6.5 * (sprint && P.st > 1 ? 1.45 : 1) * (P.blocking ? 0.35 : 1) * (1 + (G.move + (buffs.wind > 0 ? 25 : 0)) / 100);
      if (P.blocking && !G.powers.has('stoneskin')) { P.st = Math.max(0, P.st - 6 * dt); P.stDelay = 0.5; }
      if (sprint && il > 0.1) { P.st = Math.max(0, P.st - 18 * dt); P.stDelay = 0.4; }
      vx = ix * sp; vz = iz * sp;
      if (il > 0.1) P.face = angLerp(P.face, Math.atan2(ix, iz), 1 - Math.exp(-dt * 14));
      break;
    }
    case 'attack': {
      const dur = (P.combo === 2 ? 0.74 : 0.5) / atkSpeed();
      const hitAt = (P.combo === 2 ? 0.34 : 0.22) / atkSpeed();
      const push = P.t < hitAt + 0.05 ? 3 : 0;
      vx = Math.sin(P.face) * push; vz = Math.cos(P.face) * push;
      if (!P.hitDone && P.t >= hitAt) { P.hitDone = true; swingHit(); }
      if (P.t >= dur) {
        P.lastAttack = time;
        if (P.queued) { P.combo = (P.combo + 1) % 3; startSwing(); }
        else P.state = 'idle';
      }
      break;
    }
    case 'roll': {
      const k = P.t / 0.45;
      const sp = 13 * (1 - k * 0.6) * (chargeT > 0 ? 1.6 : 1);
      vx = P.rollX * sp; vz = P.rollZ * sp;
      if (P.t >= 0.45) P.state = 'idle';
      break;
    }
    case 'cast':
      if (P.t > 0.45) P.state = 'idle';
      break;
    case 'hurt':
      if (P.t > 0.28) P.state = 'idle';
      break;
    case 'dead':
      break;
  }
  vx += P.kbx; vz += P.kbz;
  P.kbx *= Math.pow(0.001, dt); P.kbz *= Math.pow(0.001, dt);
  const ox = P.x, oz = P.z;
  const nx = P.x + vx * dt, nz = P.z + vz * dt;
  if (walkable(nx, P.z)) P.x = nx;
  if (walkable(P.x, nz)) P.z = nz;
  collide(P, 0.45);
  if (!dungeon) for (const n of npcs) pushOut(n.x, n.z, 0.55);
  for (const c of chests) if (c.where === here()) pushOut(c.x, c.z, 0.7);
  if (!walkable(P.x, P.z)) { P.x = ox; P.z = oz; }
  P.y = groundY(P.x, P.z);
  P.speed = Math.hypot(P.x - ox, P.z - oz) / Math.max(dt, 0.0001);
  animateHero(dt);
}
function pushOut(x: number, z: number, r: number) {
  const dx = P.x - x, dz = P.z - z, d = Math.hypot(dx, dz);
  if (d < r + 0.45 && d > 0.001) { P.x = x + (dx / d) * (r + 0.45); P.z = z + (dz / d) * (r + 0.45); }
}

function animateHero(dt: number) {
  hero.root.position.set(P.x, P.y + (HERO_X ? kit.lift : 0), P.z);
  hero.root.rotation.y = P.face;
  heroK.model.rotation.x = 0;
  trailMat.opacity = Math.max(0, trailMat.opacity - dt * 5);
  spinMat.opacity = Math.max(0, spinMat.opacity - dt * 4);
  switch (P.state) {
    case 'idle':
      if (P.blocking) {
        heroK.play('Block', { fade: 0.1 });
        const a = heroK.action('Block');
        if (a && a.time > 0.5) a.time = 0.5;
      } else if (P.speed > 3.8) heroK.play('Run', { speed: clamp(P.speed / 7, 0.8, 1.7), fade: 0.18 });
      else if (P.speed > 0.4) heroK.play('Walk', { speed: clamp(P.speed / 2.4, 0.6, 1.8), fade: 0.18 });
      else heroK.play('Idle', { fade: 0.25 });
      break;
    case 'attack': {
      if (HERO_X) break; // the kit draws a real blade trail
      const dur = P.combo === 2 ? 0.74 : 0.5;
      if (P.combo < 2 && P.t > dur * 0.3 && P.t < dur * 0.6) {
        trailMat.opacity = 0.7;
        trail.rotation.set(0, 0, 0);
        trail.scale.set(P.combo === 1 ? -1 : 1, 1, 1);
      }
      if (P.combo === 2 && P.t > dur * 0.25 && P.t < dur * 0.75) { spinMat.opacity = 0.6; spinRing.rotation.y -= dt * 16; }
      break;
    }
    case 'roll':
      if (HERO_X) break;
      if (heroK.current === 'Roll' || heroK.current === 'Charge') heroK.model.rotation.x = 0;
      else { heroK.play('Run', { speed: 2.3, fade: 0.06 }); heroK.model.rotation.x = 0.35; }
      if (Math.random() < 0.6) dust.burst(P.x, P.y + 0.2, P.z, '#c8b48a', 1, 1.5, 0.15, 0.4, -1, 0.5);
      break;
    case 'hurt':
      if (HERO_X && heroK.has('hit')) heroK.play('hit', { once: true, fade: 0.05 }); else
      heroK.play('Block', { speed: 2.5, fade: 0.06 });
      break;
    case 'dead':
      heroK.play('Kneel', { once: true, speed: 1.3, fade: 0.2 });
      break;
  }
  heroK.update(dt);
  if (heroK.blade) animateBlade(heroK.blade.children[0] as THREE.Group, time);
  if (HERO_X) { updateHeroLook(hero.root, heroK.model, camera, dungeon ? 1 : night, P.blocking); heroGear.update(hero.root.position.y); }
  const blink = P.iframes > 0 && P.state !== 'roll' && Math.floor(time * 20) % 2 === 0;
  hero.root.visible = (!blink || cine.manual) && !(HERO_X && kit.hidden);
}

// =====================================================================
// NPCs, chests, dialog, quests
// =====================================================================
interface Dialog { name: string; lines: string[]; choices?: Array<{ label: string; act: () => Dialog | void }>; onEnd?: () => void }
interface NPC { id: string; name: string; m: Model; x: number; z: number; face: number; talk: () => Dialog | null; shop?: string; mark: THREE.Sprite; wander?: boolean; tx: number; tz: number; t: number; phase: number }
const npcs: NPC[] = [];
function addNPC(id: string, name: string, m: Model, x: number, z: number, face: number, talk: () => Dialog | null, wander = false) {
  scene.add(m.root);
  m.anim?.play('Idle');
  m.anim?.mixer.setTime(Math.random() * 3);
  const mark = marker('!', '#ffd23f');
  mark.visible = false;
  scene.add(mark);
  npcs.push({ id, name, m, x, z, face, talk, mark, wander, tx: x, tz: z, t: 0, phase: Math.random() * 6 });
}
const npcById = (id: string) => npcs.find((n) => n.id === id)!;

let stage = 0, kills = 0, killsAtStage = 0, playTime = 0;

const elder = knightModel('elder', 0.92, 'elder');
addNPC('elder', 'Elder Maren', elder, HOLLOW.x - 3.6, HOLLOW.z + 5.4, Math.atan2(3.6, -1.2), () => {
  const E = 'Elder Maren';
  if (stage === 0) return {
    name: E, lines: [
      'You wake at last. The ember kept you warm while you slept, knight. It chose you.',
      'Long ago, our ancestors sealed the Stone Warden beneath Warden Pass, in the northern mountains.',
      'Last night the mountain shook. The seal is breaking, and monsters are pouring into our fields.',
      'Before anything else, you must grow stronger. Take the root tunnel north, toward the light. It opens above the village. Clear out the monsters in the fields beyond it.',
      'Rest at any Ember Shrine you find. The roots link them all, and you will wake by the last one you touched.',
      'Tip: hit fast with your sword, and roll through attacks when monsters flash red!',
    ], onEnd: () => setStage(1),
  };
  if (stage === 1) return { name: E, lines: [`You have defeated ${kills - killsAtStage} of 6 monsters. The fields are south-west and south-east, before the bridge.`] };
  if (stage === 2) return {
    name: E, lines: [
      'You fought bravely! Take this. It is all the village could spare.',
      'You received 60 gold and 2 potions!',
      'Now listen. The Warden Seal on the pass can only be opened with two Ember Shards.',
      'One lies in the Mossy Crypt in the western woods. The other is deep in the Ember Mines to the east.',
      'Both are guarded. Visit Bram the blacksmith first, and get yourself a real blade.',
    ], onEnd: () => { P.gold += 60; P.potions += 2; sfx.coin(); setStage(3); },
  };
  if (stage <= 4) return { name: E, lines: [`Ember Shards found: ${shards} of 2.`, 'The Mossy Crypt is west, past the slime fields. The Ember Mines are east, beyond the goblin camps.', 'Dungeons hide many secrets. If a wall looks cracked... hit it.'] };
  if (stage < 7) return { name: E, lines: ['The shards will open the Seal. The Warden waits beyond it.', 'When it slams the ground, leave the red circle! When it glows, roll!'] };
  if (stage === 7) return {
    name: E, lines: [
      'The Warden spoke to you? In all my years, it never said a single word.',
      'An orc who drags an anchor... I know that tale. Malgrath. Sailors call him the Anchor Lord.',
      'He sank a whole kingdom across the sea, then dragged its ships ashore to build his war camps.',
      'Kaito came here from across that same sea. Go to the village and ask him what he knows.',
      'And keep the Heart close. Its light is warm in your hands. In his, it would burn everything.',
    ], onEnd: () => setStage(8),
  };
  if (stage < 12) return { name: E, lines: ['Malgrath is out there, and he wants the Heart.', stage < 10 ? 'Kaito and Mira may know where he hides.' : 'His war camp is in the far west, past the woods. Be careful, hero.'] };
  if (stage === 12) return {
    name: E, lines: [
      'You came back. And you still have the Heart. I can see its glow through your fingers.',
      'Kaito told me everything. The Anchor Lord is gone. You have done more than any of us dared to hope.',
      'Now set the Heart in the Ember Shrine. Let it burn where the whole valley can share it.',
    ], onEnd: () => story([{
      name: 'The Ember Heart', lines: [
        'You set the Heart into the Ember Shrine. It beats once, like a drum.',
        'Light runs down into every root of the Hollow, and up into every lantern in the valley.',
        'For the first time in a hundred years, all of Embervale is lit from one flame.',
      ],
    }], () => {
      sparks.burst(P.x, P.y + 1.5, P.z, '#ffd23f', 120, 9, 0.14, 1.6);
      sfx.level();
      P.gold += 500;
      gainXp(800);
      setStage(13);
      victory(2);
    }),
  };
  return { name: E, lines: ['Every lantern in the valley burns from the Heart now. Look how bright the Hollow is!', `They say there are still secrets out there. You have found ${secretCount()} of ${SECRET_TOTAL}.`] };
});
addNPC('healer', 'Healer Lysa', knightModel('healer', 0.88, 'healer'), 9.5, 70.5, Math.PI, () => ({
  name: 'Healer Lysa', lines: ['Hold still... let the light mend you.', 'Your HP and MP are fully restored!'],
  onEnd: () => { P.hp = P.maxHp; P.mp = P.maxMp; sfx.heal(); sparks.burst(P.x, P.y + 1, P.z, '#5dff8a', 30, 3, 0.1, 1, -1, 3); },
}));
addNPC('shop', 'Pip the Merchant', knightModel('merchant', 0.88, 'merchant'), HOLLOW.x + 6.8, HOLLOW.z + 2.2, -Math.PI / 2, () => null); // keeps shop in the Hollow
npcById('shop').shop = 'pip';
addNPC('smith', 'Bram the Blacksmith', knightModel('smith', 1.0, 'smith'), SMITH.x + 0.5, SMITH.z + 0.3, Math.atan2(HOLLOW.x - SMITH.x, HOLLOW.z - SMITH.z), () => null); // his forge is in the Hollow now
npcById('smith').shop = 'bram';
addNPC('guard', 'Guard Tomas', knightModel('guard', 0.92, 'guard'), 4.6, 32, Math.PI, () => ({
  name: 'Guard Tomas', lines: P.lvl < 4
    ? ['Across this bridge the goblins get nasty.', `You're level ${P.lvl}. I'd train to at least level 4 before heading into the mines.`]
    : ['You look ready for anything.', 'The crypt is in the western woods, the mines are in the eastern hills. Bring torches. Well, you have a lantern. Good.'],
}));
addNPC('kid', 'Wren', knightModel('kid', 0.6, 'kid'), 3, 76, 0, () => ({
  name: 'Wren', lines: [
    ['There is a giant cracked boulder in the north-west woods, near the mountains.', 'Grandpa says fire makes rocks go BOOM.'],
    ['Have you seen the glowing stones? They tell old stories if you read them.', 'I found one by the south road!'],
    ['My sister swears there is a fairy fountain in the far south-east corner.', 'Nobody believes her. I do!'],
    ['Rolling makes you invincible for a moment. Roll over spike traps!', 'Hold Shift to sprint. Grown-ups are so slow.'],
  ][Math.floor(Math.random() * 4)],
}), true);

// Anime-style villagers (made by the Brain crew)
const kaito = animeVillager('Kaito', {
  hair: 'spiky', outfit: 'coat', extra: 'none', accent: 0xff3a4a, hairColor: 0x9ba4c4,
  colors: { cloth: 0x1c2233, cloth2: 0x2a3350 },
}, 1.25, (c) => backSword(c, 0xff3a4a));
addNPC('kaito', 'Kaito the Wanderer', kaito, -4.2, 89, Math.PI, () => {
  const K = 'Kaito the Wanderer';
  if (stage === 8) return {
    name: K, lines: [
      'Malgrath.',
      'So he is here. I knew this day would come. That anchor he drags... it came off my father\'s ship.',
      'I grew up in a harbor town called Sorran. One night his orcs came out of the fog. By morning, nothing was left.',
      'For six years I have followed his trail across the sea. I lost it in these hills.',
      'If he wants the Heart, he is close. Mira reads the stars. She can find what hides. Ask her.',
    ], onEnd: () => setStage(9),
  };
  if (stage === 11) return {
    name: K, lines: [
      'You are back. Is he... is he really gone?',
      'Six years. I thought I would feel something huge. I just feel tired. And light, somehow.',
      'There was a name carved on the anchor? Sorran. My father carved that. I will take it home, back to the sea.',
      'Here. This was my father\'s blade. He said it was meant for whoever ended Malgrath. That is you.',
      'Now take the Heart to Elder Maren. It belongs in the Hollow, where it can light every lantern again.',
    ], onEnd: () => {
      const it = makeItem(itemLevel() + 2, { slot: 'weapon', minRarity: 3 });
      it.rarity = 3;
      if (bag.length < BAG_MAX) { bag.push(it); toast(`Kaito gave you ${it.name}! Equip it in the menu.`); }
      else dropItem(it, P.x + 1, P.z);
      sfx.level();
      setStage(12);
    },
  };
  if (!flags.has('kaitoGift')) return {
    name: K, lines: [
      'You carry yourself like a fighter. Good.',
      'In my homeland we say a blade shows its owner\'s heart. Yours looks... borrowed.',
      'Take this. It is light and curved, made for fast cuts. Strike first, strike often.',
    ], onEnd: () => {
      if (bag.length >= BAG_MAX) { toast('Your bag is full. Come back for Kaito\'s gift.'); return; }
      let it = makeItem(itemLevel() + 1, { slot: 'weapon', minRarity: 2 });
      for (let i = 0; i < 60 && !it.name.includes('Sabre'); i++) it = makeItem(itemLevel() + 1, { slot: 'weapon', minRarity: 2 });
      it.rarity = 2;
      bag.push(it);
      flags.add('kaitoGift');
      sfx.level();
      toast(`Kaito gave you ${it.name}! Equip it in the menu.`);
      save();
    },
  };
  return null;
});
npcById('kaito').shop = 'kaito';
addNPC('mira', 'Mira the Star Mage', animeVillager('Mira', {
  hair: 'long', outfit: 'jacket', extra: 'none', accent: 0x6fd3ff, hairColor: 0x2b2f7a,
  colors: { top: 0xeef2ff, cloth: 0x2b2f5a, cloth2: 0x3a4080 },
}, 1.2), 11, 77.5, Math.PI * 1.2, () => stage === 9 ? {
  name: 'Mira the Star Mage', lines: [
    'You carry the Heart. I can feel it from here, like sun on my face.',
    'Let me look... The stars over the valley are wrong tonight. One is red, and it hangs over the far west.',
    'There. Past the western woods, near the marsh. Smoke, banners and iron. His war camp.',
    'He is the strongest thing in this valley now. Get stronger first, and take these. You will need them.',
    'You received 3 potions!',
  ], onEnd: () => { P.potions += 3; sfx.coin(); setStage(10); },
} : null);
npcById('mira').shop = 'mira';
addNPC('juno', 'Juno', animeVillager('Juno', {
  hair: 'buns', outfit: 'vest', extra: 'scarf', accent: 0xffb020, hairColor: 0xc9a27a,
  colors: { top: 0xf2e6d0, cloth: 0x5a3a2a, cloth2: 0x6b4a36 },
}, 0.95), -1, 78, 0, () => ({
  name: 'Juno', lines: [
    ['Kaito says he walked here from across the sea. On foot!', 'I think he is lying. He is cool though.'],
    ['Mira lets me look through her star glass sometimes.', 'Last night I saw a shooting star land in the Depths!'],
  ][Math.floor(Math.random() * 2)],
}), true);

// The villagers' anime models (made in Higgsfield) arrive in the background and take over from the stand-ins.
const AI_NPCS: Record<string, [string, number]> = {
  // heights: grim look (adults near the hero's 2.45) : old look
  elder: ['elder', HERO_X ? 2.0 : 1.75], healer: ['lysa', HERO_X ? 2.2 : 1.85], shop: ['pip', HERO_X ? 2.05 : 1.8], smith: ['bram', HERO_X ? 2.5 : 2.15], guard: ['guard', HERO_X ? 2.4 : 2.0],
  kid: ['wren', HERO_X ? 1.5 : 1.45], kaito: ['kaito', HERO_X ? 2.4 : 2.05], mira: ['mira', HERO_X ? 2.3 : 1.95], juno: ['juno', HERO_X ? 2.05 : 1.6],
};
for (const [id, [file, h]] of Object.entries(AI_NPCS)) {
  void loadAi(file, [knightAsset], { height: h, post: HERO_X ? (inner) => grimCast(inner, file) : undefined }).then((a) => {
    const n = npcs.find((x) => x.id === id);
    if (!n) return;
    const m = new Knight(a, {}, 1).asModel();
    m.root.position.copy(n.m.root.position);
    m.root.rotation.y = n.m.root.rotation.y;
    m.root.visible = n.m.root.visible;
    scene.remove(n.m.root);
    scene.add(m.root);
    n.m = m;
    m.anim.play('Idle');
  }).catch(() => {});
}

// Chests
interface Chest { id: string; g: THREE.Group; open: (snap?: boolean) => void; x: number; z: number; opened: boolean; gold: number; potions: number; where: string }
const chests: Chest[] = [];
const CHEST_SCALE = 0.6;
function addChest(id: string, x: number, z: number, gold: number, potions: number, where = 'out') {
  let px = x, pz = z;
  if (where === 'out') for (let i = 0; i < 200 && !worldWalkable(px, pz); i++) { px = x + rand(-6, 6); pz = z + rand(-6, 6); }
  // the Blender chest (blender/export_chest_model.py): its lid opens with the 'Open' clip
  const c = animProp('treasure_chest', scene, px, where === 'out' ? worldGroundY(px, pz) : 0, pz, { rotY: where === 'out' ? rand(0, 6) : 0, scale: CHEST_SCALE });
  chests.push({ id, g: c.group, open: (snap = false) => c.play('Open', snap), x: px, z: pz, opened: false, gold, potions, where });
}
addChest('c1', -48, 36, 0, 2);
addChest('c2', 46, 58, 40, 1);
addChest('c3', 42, -8, 80, 0);
addChest('c4', -40, -30, 30, 2);
addChest('c5', 0, -100, 150, 3);
function openChest(c: Chest) {
  c.opened = true;
  c.open();
  sfx.coin();
  sparks.burst(c.x, groundY(c.x, c.z) + 0.8, c.z, '#ffd23f', 30, 4, 0.1, 0.9, -3, 3);
  const bits: string[] = [];
  if (c.gold) { P.gold += c.gold; bits.push(`${c.gold} gold`); }
  if (c.potions) { P.potions += c.potions; bits.push(`${c.potions} potion${c.potions > 1 ? 's' : ''}`); }
  toast(`Found ${bits.join(' and ')}!`);
  save();
}

// =====================================================================
// Dungeons and secrets
// =====================================================================
const dungeons: Dungeon[] = DUNGEONS.map((d, i) => buildDungeon(d, scene, 1000, i * 220));
let dungeon: Dungeon | null = null;
const here = () => (dungeon ? dungeon.def.id : 'out');
const flags = new Set<string>();
let shards = 0;
const CHEST_LOOT: Record<string, [number, number]> = { crypt: [60, 1], mines: [90, 2], vault: [150, 3] };
for (const d of dungeons) for (const [x, z, r, c] of d.chests) addChest(`${d.def.id}-${r}-${c}`, x, z, CHEST_LOOT[d.def.id][0], CHEST_LOOT[d.def.id][1], d.def.id);

function findWalkable(x: number, z: number): [number, number] {
  for (let r = 0; r < 40; r += 1.5) for (let a = 0; a < 16; a++) {
    const px = x + Math.cos((a / 16) * Math.PI * 2) * r, pz = z + Math.sin((a / 16) * Math.PI * 2) * r;
    if ([[0, 0], [3, 0], [-3, 0], [0, 3], [0, -3]].every(([dx, dz]) => worldWalkable(px + dx, pz + dz))) return [px, pz];
  }
  return [x, z];
}

// Cave entrances
interface Entrance { d: Dungeon; x: number; z: number; face: number }
const entrances: Entrance[] = dungeons.map((d) => {
  const [x, z] = findWalkable(d.def.entrance[0], d.def.entrance[1]);
  const face = d.def.secret ? Math.atan2(-x, -z) : Math.atan2(VILLAGE.x - x, VILLAGE.z - z);
  const g = caveEntrance(d.def.torch);
  g.position.set(x, worldGroundY(x, z) - 0.2, z);
  g.rotation.y = face;
  outdoor.add(g);
  return { d, x, z, face };
});
const front = (e: { x: number; z: number; face: number }, k: number): [number, number] => [e.x + Math.sin(e.face) * k, e.z + Math.cos(e.face) * k];

// The Endless Depths: a stairway near the village into random floors that get harder
const depthsEnt = (() => {
  const [x, z] = findWalkable(VILLAGE.x + 22, VILLAGE.z - 10);
  const face = Math.atan2(VILLAGE.x - x, VILLAGE.z - z);
  const g = caveEntrance('#b06bff');
  g.position.set(x, worldGroundY(x, z) - 0.2, z);
  g.rotation.y = face;
  outdoor.add(g);
  return { x, z, face };
})();
const depthsRun = { seed: Date.now() };
function depthsDialog(): Dialog {
  const choices: NonNullable<Dialog['choices']> = [{ label: 'Start at Floor 1', act: () => { setTimeout(() => enterDepths(1), 0); } }];
  const cont = Math.max(1, depthBest - 1);
  if (cont > 1) choices.push({ label: `Continue at Floor ${cont}`, act: () => { setTimeout(() => enterDepths(cont), 0); } });
  choices.push({ label: 'Not now', act: () => {} });
  return {
    name: 'The Endless Depths',
    lines: [depthBest
      ? `A stairway that never ends. Each floor is new, harder, and richer in loot. Deepest floor reached: ${depthBest}.`
      : 'A stairway that never ends. Each floor is new, harder, and richer in loot. Defeat the guardian on each floor to go deeper.'],
    choices,
  };
}
function disposeDepths(d: Dungeon) {
  scene.remove(d.group);
  d.group.traverse((o) => {
    const m = o as THREE.Mesh;
    if (m.geometry) m.geometry.dispose();
  });
  for (let i = chests.length - 1; i >= 0; i--) if (chests[i].where === d.def.id) { scene.remove(chests[i].g); chests.splice(i, 1); }
}
function enterDepths(floor: number) {
  const old = dungeon;
  const def = makeDepthsDef(floor, depthsRun.seed);
  const d = buildDungeon(def, scene, 1000, 900);
  for (const [x, z, r, c] of d.chests) addChest(`${def.id}-${r}-${c}`, x, z, 40 + floor * 25, 1, def.id);
  if (old) old.group.visible = false;
  enterDungeon({ d, x: depthsEnt.x, z: depthsEnt.z, face: depthsEnt.face });
  if (old?.def.depth) setTimeout(() => disposeDepths(old), 600);
  if (floor > depthBest) depthBest = floor;
}

// The cracked boulder that hides the vault
const vaultEnt = entrances.find((e) => e.d.def.secret)!;
const [bpx, bpz] = front(vaultEnt, 1.8);
const boulderPos = { x: bpx, z: bpz };
const boulder = crackedBoulder();
boulder.position.set(bpx, worldGroundY(bpx, bpz) - 0.3, bpz);
boulder.rotation.y = vaultEnt.face;
outdoor.add(boulder);
let boulderHits = 0;

// The Warden Seal on the mountain pass
const GATE = { x: pathX(-62), z: -62 };
const gate = sealGate();
gate.g.position.set(GATE.x, worldGroundY(GATE.x, GATE.z) - 0.2, GATE.z);
outdoor.add(gate.g);
let gateAnim = -1;

// Lore stones
const LORE: Array<[number, number, string]> = [
  [24, 96, 'Long ago, the people of Embervale lit every lantern from a single flame: the Ember Heart.'],
  [-52, 72, 'To keep the Heart safe from thieves, it was sealed inside a guardian of living stone.'],
  [74, 38, 'The guardian was called the Warden. For a hundred years it slept beneath the pass.'],
  [-88, 8, 'Two shards of the Heart were hidden underground, one in a crypt and one in a mine.'],
  [18, -34, 'Only one who carries both shards may open the Warden Seal.'],
  [82, -60, 'A third vault was built in secret. Its door is a stone that only fire can crack.'],
];
const loreStones = LORE.map(([x0, z0, text], i) => {
  const [x, z] = findWalkable(x0, z0);
  const s = loreStone();
  s.g.position.set(x, worldGroundY(x, z) - 0.1, z);
  s.g.rotation.y = Math.atan2(VILLAGE.x - x, VILLAGE.z - z);
  outdoor.add(s.g);
  return { x, z, text, rune: s.rune, i };
});

// The fairy fountain
const [fx0, fz0] = findWalkable(84, 84);
const FOUNTAIN = { x: fx0, z: fz0 };

// ---------- The Hollow's cave mouth and the Ember Shrines (rest, heal, wake here, travel between them) ----------
const hollowMouth = (() => {
  const [x, z] = findWalkable(0, 101);
  const face = Math.atan2(VILLAGE.x - x, VILLAGE.z - z);
  const g = caveEntrance('#ff7a32');
  g.scale.setScalar(1.5);
  g.position.set(x, worldGroundY(x, z) - 0.3, z);
  g.rotation.y = face;
  outdoor.add(g);
  return { x, z, face };
})();
const propBlocks: Array<{ x: number; z: number; r: number }> = [];
interface Shrine { id: string; name: string; x: number; z: number; s: EmberShrine }
const SHRINES: Shrine[] = [
  { id: 'hollow', name: 'The Hollow', x: HEART.x, z: HEART.z, s: hollow.heart },
  ...([['cliff', 'Cliffside', hollowMouth.x - 7, hollowMouth.z - 4], ['camp', "Warlord's Ridge", MALGRATH_CAMP.x + 16, MALGRATH_CAMP.z + 10], ['pass', "Warden's Pass", GATE.x + 7, GATE.z + 9]] as const).map(([id, name, x0, z0]) => {
    const [x, z] = findWalkable(x0, z0);
    const s = emberShrine(0.75, false);
    s.group.position.set(x, worldGroundY(x, z) - 0.05, z);
    outdoor.add(s.group);
    return { id, name, x, z, s };
  }),
];
let restAt = 'hollow';
const kindled = (s: Shrine) => s.id === 'hollow' || flags.has(`shrine:${s.id}`);
const shrineById = (id: string) => SHRINES.find((s) => s.id === id) ?? SHRINES[0];
/** put the hero in front of a shrine (waking, travelling) */
function standAt(s: Shrine) {
  if (s.id === 'hollow') { P.x = HOLLOW_WAKE.x; P.z = HOLLOW_WAKE.z; P.face = HOLLOW_WAKE.face; }
  else {
    const [x, z] = findWalkable(s.x, s.z + 2.8);
    P.x = x; P.z = z; P.face = Math.atan2(s.x - x, s.z - z);
  }
  P.state = 'idle'; P.kbx = P.kbz = 0;
  camYaw = P.face + Math.PI;
  camPos.set(P.x + Math.sin(camYaw) * 9, P.y + 7, P.z + Math.cos(camYaw) * 9);
}
function restAtShrine(s: Shrine) {
  const first = !kindled(s);
  if (first) flags.add(`shrine:${s.id}`);
  restAt = s.id;
  P.hp = P.maxHp; P.mp = P.maxMp; P.st = P.maxSt;
  const filled = Math.max(0, flaskMax() - P.potions);
  P.potions += filled;
  if (filled) floatText(`+${filled} potion${filled > 1 ? 's' : ''}`, P.x, P.y + 2.4, P.z, 'heal');
  sfx.heal();
  sparks.burst(s.x, (s.id === 'hollow' ? 2.6 : 1.6), s.z, '#ff9a4a', 40, 3, 0.1, 1.2, -1, 3);
  save();
  const others = SHRINES.filter((o) => o !== s && kindled(o));
  openDialog({
    name: `Ember Shrine · ${s.name}`,
    lines: [
      (first ? 'The ember catches. Warmth floods back into the old stone. If you fall, you will wake here.' : 'You rest by the ember. Your wounds close. If you fall, you will wake here.')
        + (filled ? ` Your flasks fill again: ${P.potions} potions.` : ''),
      ...(others.length ? ['The embers are linked by the roots of the old tree. Travel to another shrine?'] : []),
    ],
    choices: others.length ? [...others.map((o) => ({ label: `Travel to ${o.name}`, act: () => { setTimeout(() => travelTo(o), 0); } })), { label: 'Stay', act: () => {} }] : undefined,
  });
}
function travelTo(s: Shrine) {
  transition(() => { leaveDungeonWorld(); standAt(s); clearClick(); save(); toast(s.name, 'level'); });
}
function enterHollow() {
  transition(() => {
    P.x = HOLLOW_ENTRY.x; P.z = HOLLOW_ENTRY.z; P.face = HOLLOW_ENTRY.face;
    P.state = 'idle'; P.kbx = P.kbz = 0;
    camYaw = P.face + Math.PI;
    camPos.set(P.x + Math.sin(camYaw) * 9, P.y + 8, P.z + Math.cos(camYaw) * 9);
    clearClick(); save();
    toast('Entering|The Hollow', 'level');
  });
}
function leaveHollow() {
  transition(() => {
    const [x, z] = front(hollowMouth, 7.5);
    P.x = x; P.z = z; P.face = hollowMouth.face;
    P.state = 'idle'; P.kbx = P.kbz = 0;
    camYaw = P.face + Math.PI + 0.8; // off to one side, so the camera is not inside the cave mouth's rocks
    camPos.set(P.x + Math.sin(camYaw) * 9, P.y + 6, P.z + Math.cos(camYaw) * 9);
    clearClick();
    if (!flags.has('seenValley')) { flags.add('seenValley'); setTimeout(startReveal, 0); }
    else toast('Embervale|The Ashen Valley', 'level');
    save();
  });
}
/** each frame: the shrines glow, the cavern lights, walking out of the tunnel into the light */
function updateHollow() {
  const hol = inHollow(P.x, P.z) && mode !== 'title';
  if (!dungeon) outdoor.visible = !hol;
  hollow.group.visible = hol && !dungeon;
  mm.style.visibility = hol ? 'hidden' : '';
  if (hol) hollow.update(time, Math.max(0, 1 - Math.hypot(P.x - HEART.x, P.z - HEART.z) / 8));
  else for (const s of SHRINES) if (s.id !== 'hollow' && Math.abs(s.x - P.x) + Math.abs(s.z - P.z) < 90) s.s.update(time, kindled(s) ? 0.01 : 0);
  if (hol && mode === 'play' && Math.hypot(P.x - HOLLOW_EXIT.x, P.z - HOLLOW_EXIT.z) < 2.4) leaveHollow();
}
// ---------- The Elden Ring loop: flasks refill at shrines, lost gold waits where you fell, fog seals the boss ----------
/** potions the shrines refill you to: 3, and one more for every boss you have beaten */
const flaskMax = () => Math.min(8, 3 + [...flags].filter((f) => f.startsWith('boss:') && !f.includes('depths-')).length + (B.beaten ? 1 : 0));
let lostGold: { x: number; y: number; z: number; gold: number; where: string } | null = null;
let lostMark: THREE.Group | null = null;
function placeLostGold() {
  if (lostMark) { scene.remove(lostMark); lostMark = null; }
  if (!lostGold) return;
  const g = new THREE.Group();
  prop('coin_pouch', g, 0, 0.05, 0, { scale: 1.3 });
  const beam = new THREE.Mesh(new THREE.CylinderGeometry(0.28, 0.5, 7, 14, 1, true),
    new THREE.MeshBasicMaterial({ color: '#ffb347', transparent: true, opacity: 0.28, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide }));
  beam.position.y = 3.5; g.add(beam);
  const ring = new THREE.Mesh(new THREE.RingGeometry(0.5, 0.85, 32).rotateX(-Math.PI / 2),
    new THREE.MeshBasicMaterial({ color: '#ffcf6a', transparent: true, opacity: 0.6, blending: THREE.AdditiveBlending, depthWrite: false }));
  ring.position.y = 0.05; g.add(ring);
  const light = new THREE.PointLight('#ffb347', 6, 7, 1.6); light.position.y = 1; g.add(light);
  g.position.set(lostGold.x, lostGold.y, lostGold.z);
  scene.add(g);
  lostMark = g;
}
function updateLostGold() {
  if (!lostGold || !lostMark) return;
  lostMark.children[0].rotation.y = time * 1.2;
  (lostMark.children[2] as THREE.Mesh).scale.setScalar(1 + Math.sin(time * 3) * 0.12);
  if (mode !== 'play' || P.state === 'dead' || here() !== lostGold.where) return;
  if (Math.hypot(P.x - lostGold.x, P.z - lostGold.z) < 1.5) {
    P.gold += lostGold.gold;
    floatText(`+${lostGold.gold} gold`, P.x, P.y + 2.4, P.z, 'heal');
    toast(`Recovered ${lostGold.gold} gold`);
    sfx.coin();
    sparks.burst(lostGold.x, lostGold.y + 0.8, lostGold.z, '#ffd23f', 40, 4, 0.1, 1, -3, 3);
    lostGold = null;
    placeLostGold();
    save();
  }
}
// The fog wall round the Warden's arena: walk in freely, but once the Warden wakes there is no way out.
/** the fog stands on the flat floor, just inside the arena's raised rim */
const FOG_R = ARENA.r - 2.6;
const arenaFog = (() => {
  // a soft noise texture, tiled round the ring and scrolled upward each frame (a plain material, so it works on both renderers)
  const W = 256, H = 128, cv = document.createElement('canvas'); cv.width = W; cv.height = H;
  const cx = cv.getContext('2d')!, img = cx.createImageData(W, H);
  const hash = (x: number, y: number) => { const v = Math.sin(((x % W) * 127.1 + (y % H) * 311.7)) * 43758.5453; return v - Math.floor(v); };
  const noise = (x: number, y: number, f: number) => {
    const X = x / f, Y = y / f, i = Math.floor(X), j = Math.floor(Y), u = X - i, v = Y - j, sx = u * u * (3 - 2 * u), sy = v * v * (3 - 2 * v), w = W / f, h = H / f;
    const at = (a: number, b: number) => hash(((a % w) + w) % w, ((b % h) + h) % h);
    return (at(i, j) * (1 - sx) + at(i + 1, j) * sx) * (1 - sy) + (at(i, j + 1) * (1 - sx) + at(i + 1, j + 1) * sx) * sy;
  };
  for (let y = 0; y < H; y++) for (let x = 0; x < W; x++) {
    const n = noise(x, y, 32) * 0.55 + noise(x, y, 16) * 0.3 + noise(x, y, 8) * 0.15;
    const fy = y / H, fade = Math.min(1, fy / 0.55) * Math.min(1, (1 - fy) / 0.12); // y=0 is the top of the wall: fade out upward
    const a = Math.max(0, Math.min(1, (0.2 + n * 0.9) * fade));
    const k = (y * W + x) * 4; img.data[k] = 240; img.data[k + 1] = 222; img.data[k + 2] = 178; img.data[k + 3] = Math.round(a * 255);
  }
  cx.putImageData(img, 0, 0);
  const tex = new THREE.CanvasTexture(cv);
  tex.wrapS = THREE.RepeatWrapping; tex.wrapT = THREE.ClampToEdgeWrapping; tex.repeat.set(10, 1); tex.colorSpace = THREE.SRGBColorSpace;
  const mat = new THREE.MeshBasicMaterial({ map: tex, transparent: true, opacity: 0.85, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide, fog: false });
  const m = new THREE.Mesh(new THREE.CylinderGeometry(FOG_R, FOG_R, 6, 96, 1, true), mat);
  m.position.set(ARENA.x, worldGroundY(ARENA.x, ARENA.z) + 2.6, ARENA.z);
  // a second, slower layer behind it gives the fog depth
  const m2 = new THREE.Mesh(m.geometry, mat.clone()); m2.material.map = tex.clone(); m2.material.map.repeat.set(7, 1); m2.material.opacity = 0.5; m2.scale.set(1.02, 1.1, 1.02); m.add(m2);
  outdoor.add(m);
  return { m, m2, mat, on: 1, inside: Math.hypot(P.x - ARENA.x, P.z - ARENA.z) < FOG_R };
})();
function updateArenaFog(dt: number) {
  const on = !B.beaten;
  arenaFog.on += ((on ? 1 : 0) - arenaFog.on) * Math.min(1, dt * 1.5);
  arenaFog.m.visible = arenaFog.on > 0.01;
  arenaFog.mat.opacity = 0.85 * arenaFog.on; arenaFog.m2.material.opacity = 0.5 * arenaFog.on;
  arenaFog.mat.map!.offset.set(time * 0.012, 0);
  arenaFog.m2.material.map!.offset.set(-time * 0.008, 0);
  if (dungeon || !on) return;
  const R = FOG_R, dx = P.x - ARENA.x, dz = P.z - ARENA.z, d = Math.hypot(dx, dz);
  const fighting = B.state !== 'sleep' && B.state !== 'dead';
  // sealed in: the fog holds you while the Warden fights
  if (fighting && P.state !== 'dead' && d > R - 1 && d > 0.01) { P.x = ARENA.x + (dx / d) * (R - 1); P.z = ARENA.z + (dz / d) * (R - 1); }
  const inside = Math.hypot(P.x - ARENA.x, P.z - ARENA.z) < R;
  if (inside && !arenaFog.inside && mode === 'play') {
    sfx.quest();
    sparks.burst(P.x, P.y + 1.2, P.z, '#e9d2a2', 30, 3, 0.1, 1, -1, 2);
    toast("Through the fog|Warden's Arena", 'level');
  }
  arenaFog.inside = inside;
}
// ---------- Valley dressing: Blender props (blender/assets/grim.py) ----------
{
  const put = (name: string, x0: number, z0: number, rotY: number, scale = 1, block = 0) => {
    // keep the spot asked for when it is open ground; only search when it lands in a wall or a house
    const [x, z] = worldWalkable(x0, z0) ? [x0, z0] : findWalkable(x0, z0);
    prop(name, outdoor, x, worldGroundY(x, z) - 0.03, z, { rotY, scale });
    if (block) propBlocks.push({ x, z, r: block });
  };
  // a field of graves beside the Cliffside shrine: those who woke before you
  const cliff = shrineById('cliff');
  for (let i = 0; i < 7; i++) {
    const a = Math.PI * 0.55 + (i - 3) * 0.32 + rand(-0.08, 0.08), d = 3.6 + (i % 2) * 1.5; // in a fan on the far side of the shrine
    const gx = cliff.x + Math.cos(a) * d, gz = cliff.z + Math.sin(a) * d;
    put('grave_marker', gx, gz, Math.atan2(cliff.x - gx, cliff.z - gz) + rand(-0.25, 0.25), rand(0.85, 1.1), 0.35);
  }
  put('candle_cluster', cliff.x + 1.4, cliff.z + 1.2, 0.4, 1);
  // every outdoor shrine gets a candle cluster
  for (const sh of SHRINES) if (sh.id !== 'hollow' && sh.id !== 'cliff') put('candle_cluster', sh.x + 1.3, sh.z + 1.1, rand(0, 6), 1);
  // a wrecked cart on the road out of the village
  put('broken_cart', pathX(52) + 4.2, 52, 0.6, 1.2, 1.2);
  put('bone_pile', pathX(30) - 4.5, 30, 2.2, 1.1);
  // Malgrath's war camp: banners, a rack of stolen blades, bones of the ones who came for him
  for (let i = 0; i < 4; i++) {
    const a = (i / 4) * Math.PI * 2 + 0.4;
    put('banner_tattered', MALGRATH_CAMP.x + Math.cos(a) * 10, MALGRATH_CAMP.z + Math.sin(a) * 10, -a, 1.4, 0.25);
    put('bone_pile', MALGRATH_CAMP.x + Math.cos(a + 0.8) * 7, MALGRATH_CAMP.z + Math.sin(a + 0.8) * 7, a * 3, 1.2);
  }
  put('weapon_rack', MALGRATH_CAMP.x + 6, MALGRATH_CAMP.z - 6, 0.8, 1.1, 0.9);
  put('iron_brazier', MALGRATH_CAMP.x - 6, MALGRATH_CAMP.z - 5, 0, 1.3, 0.5);
  put('iron_brazier', MALGRATH_CAMP.x + 5, MALGRATH_CAMP.z + 7, 0, 1.3, 0.5);
  // the Warden's gate: a broken arch where the road meets the fog, iron braziers either side
  const dx = GATE.x - ARENA.x, dz = GATE.z - ARENA.z, dl = Math.hypot(dx, dz);
  const ax = ARENA.x + (dx / dl) * (ARENA.r + 0.3), az = ARENA.z + (dz / dl) * (ARENA.r + 0.3), face = Math.atan2(dx, dz);
  prop('ruined_arch', outdoor, ax, worldGroundY(ax, az) - 0.05, az, { rotY: face, scale: 1.35 });
  const side = (s: number) => [ax + Math.cos(face) * 2.56 * s, az - Math.sin(face) * 2.56 * s] as const;
  for (const s of [-1, 1]) { const [px, pz] = side(s); propBlocks.push({ x: px, z: pz, r: 0.75 }); }
  for (const s of [-1, 1]) {
    const px = ax + Math.cos(face) * 4.6 * s + (dx / dl) * 1.2, pz = az - Math.sin(face) * 4.6 * s + (dz / dl) * 1.2;
    prop('iron_brazier', outdoor, px, worldGroundY(px, pz) - 0.03, pz, { scale: 1.3 });
    propBlocks.push({ x: px, z: pz, r: 0.5 });
  }
  for (let i = 0; i < 5; i++) put('bone_pile', ARENA.x + rand(-12, 12), ARENA.z + rand(-12, 12), rand(0, 6), rand(0.9, 1.3));
}
const fountainG = fountain();
fountainG.position.set(fx0, worldGroundY(fx0, fz0) - 0.1, fz0);
outdoor.add(fountainG);

const SECRET_TOTAL = dungeons.reduce((n, d) => n + d.cracks.length, 0) + LORE.length + 2;
const secretCount = () => [...flags].filter((f) => f.startsWith('secret:')).length;
function secretFound(id: string) {
  if (flags.has(`secret:${id}`)) return;
  flags.add(`secret:${id}`);
  toast(`Secret found!  ${secretCount()} / ${SECRET_TOTAL}`, 'secret');
  sfx.quest();
  save();
}

/** Extra outdoor obstacles: the seal gate, the boulder and cave rocks. */
function outdoorCollide(p: { x: number; z: number }, r: number) {
  if (!flags.has('gate')) pushBox(p, r, GATE.x - 12, GATE.x + 12, GATE.z - 1.3, GATE.z + 1.3);
  const circle = (x: number, z: number, cr: number) => {
    const dx = p.x - x, dz = p.z - z, d = Math.hypot(dx, dz);
    if (d < cr + r && d > 0.001) { p.x = x + (dx / d) * (cr + r); p.z = z + (dz / d) * (cr + r); }
  };
  if (!flags.has('secret:boulder')) circle(boulderPos.x, boulderPos.z, 2.3);
  for (const e of entrances) circle(e.x, e.z, 2);
  for (const s of SHRINES) if (s.id !== 'hollow') circle(s.x, s.z, 1.5);
  circle(hollowMouth.x, hollowMouth.z, 2.8);
  circle(FOUNTAIN.x, FOUNTAIN.z, 2.7);
  for (const b of propBlocks) circle(b.x, b.z, b.r);
  for (const l of loreStones) circle(l.x, l.z, 0.7);
}

/** A sword swing or fireball landed at (x, z): break cracked walls and boulders. */
function hitSecrets(x: number, z: number, rad: number, fire: boolean): boolean {
  if (dungeon) {
    for (const cr of dungeon.cracks) {
      const key = `${cr.r},${cr.c}`;
      if (dungeon.open.has(key)) continue;
      const [cx, cz] = dungeon.toW(cr.c, cr.r);
      if (Math.abs(x - cx) < TILE / 2 + rad && Math.abs(z - cz) < TILE / 2 + rad) {
        dungeon.open.add(key);
        cr.mesh.visible = false;
        dust.burst(cx, 2, cz, dungeon.def.wall, 40, 7, 0.35, 1.1);
        sparks.burst(cx, 2, cz, '#ffffff', 16, 6, 0.08, 0.4);
        sfx.boom();
        shake = 0.6;
        secretFound(`crack:${dungeon.def.id}:${key}`);
        return true;
      }
    }
    return false;
  }
  if (!flags.has('secret:boulder') && Math.hypot(x - boulderPos.x, z - boulderPos.z) < 2.6 + rad) {
    boulderHits += fire ? 3 : 1;
    dust.burst(boulderPos.x, 1.6, boulderPos.z, '#8a8178', 12, 5, 0.25, 0.8);
    shake = Math.max(shake, 0.25);
    if (boulderHits >= 3) {
      boulder.visible = false;
      dust.burst(boulderPos.x, 1.6, boulderPos.z, '#8a8178', 60, 9, 0.4, 1.2);
      sfx.boom();
      shake = 0.8;
      secretFound('boulder');
      toast('A hidden cave!', 'big');
    } else floatText('*crack*', boulderPos.x, 3.5, boulderPos.z, 'info');
    return true;
  }
  return false;
}

function enterDungeon(e: Entrance) {
  transition(() => {
    returnPos = { x: front(e, 4)[0], z: front(e, 4)[1], face: e.face };
    dungeon = e.d;
    level = e.d.level;
    outdoor.visible = false;
    e.d.group.visible = true;
    clearEnemies();
    for (const [x, z] of e.d.spawns) {
      const types = e.d.def.types;
      spawnAt(TYPES[types[Math.floor(Math.random() * types.length)]], x, z, { x, z, r: 5, types: [], max: 0, timer: 0 });
    }
    const id = e.d.def.id;
    if (!flags.has(`boss:${id}`)) spawnAt(TYPES[e.d.def.mini], e.d.boss[0], e.d.boss[1], { x: e.d.boss[0], z: e.d.boss[1], r: 6, types: [], max: 0, timer: 0 }, id);
    else showReward(e.d);
    const [sx, sz] = e.d.exits[0];
    P.x = sx; P.z = sz - 0.5; P.face = Math.PI;
    P.state = 'idle'; P.kbx = P.kbz = 0;
    camYaw = 0;
    camPos.set(P.x, 10, P.z + 8);
    toast(`Entering|${e.d.def.name}`, 'level');
    updateQuestUI();
  });
}
// Switch the world back to the outdoors (used when walking out and when respawning).
function leaveDungeonWorld() {
  if (!dungeon) return;
  dungeon.group.visible = false;
  if (dungeon.def.depth) { const d = dungeon; setTimeout(() => disposeDepths(d), 600); depthsRun.seed = Date.now(); }
  dungeon = null;
  level = outdoorLevel;
  outdoor.visible = true;
  clearEnemies();
  bossBar.hidden = true;
  for (const z of zones) for (let i = 0; i < z.max; i++) spawn(z);
  updateQuestUI();
}
function exitDungeon() {
  if (!dungeon) return;
  transition(() => {
    leaveDungeonWorld();
    P.x = returnPos.x; P.z = returnPos.z; P.face = returnPos.face;
    P.state = 'idle'; P.kbx = P.kbz = 0;
    camYaw = P.face + Math.PI;
    camPos.set(P.x, P.y + 10, P.z);
    save();
  });
}
let returnPos = { x: SPAWN.x, z: SPAWN.z, face: Math.PI };
function clearEnemies() {
  for (const e of enemies) { scene.remove(e.m.root); e.bar.remove(); }
  enemies.length = 0;
  clearDrops();
  clearClick();
}
const fadeEl = $('fade');
function transition(fn: () => void) {
  mode = 'fade';
  fadeEl.classList.add('on');
  setTimeout(() => { fn(); mode = 'play'; fadeEl.classList.remove('on'); }, 420);
}

function showReward(d: Dungeon) {
  const taken = flags.has(`reward:${d.def.id}`);
  d.reward.shard.visible = !taken;
  d.reward.beam.visible = true;
}
function miniBossDefeated(id: string) {
  flags.add(`boss:${id}`);
  const d = dungeons.find((x) => x.def.id === id) ?? (dungeon?.def.id === id ? dungeon : null);
  if (!d) return;
  showReward(d);
  updateQuestUI();
  setTimeout(() => toast(d.def.reward === 'stairs' ? 'The way down opens!' : d.def.reward === 'shard' ? 'The Ember Shard is revealed!' : 'A legendary blade is revealed!', 'quest'), 900);
  save();
}
function takeReward(d: Dungeon) {
  if (flags.has(`reward:${d.def.id}`)) return;
  flags.add(`reward:${d.def.id}`);
  d.reward.shard.visible = false;
  sfx.level();
  sparks.burst(d.reward.x, 2.2, d.reward.z, d.def.reward === 'shard' ? '#ff8c1a' : '#7fd3ff', 60, 7, 0.14, 1.2);
  if (d.def.reward === 'stairs') {
    const next = (d.def.depth ?? 1) + 1;
    toast(`Floor ${next - 1} cleared|Going deeper…`, 'level');
    setTimeout(() => enterDepths(next), 700);
    return;
  }
  if (d.def.reward === 'shard') {
    shards++;
    toast(`Ember Shard  ${shards} / 2`, 'big');
    const vision = shards === 1 ? [
      'The shard is warm. When you touch it, the world goes white...',
      'You see villagers, long ago, carrying a burning heart up the mountain.',
      'A giant of stone kneels in front of them. They set the heart in its chest, and its eyes open.',
      'The vision fades. In your hand is one piece of that heart.',
    ] : [
      'The second shard pulls you into a darker vision...',
      'Fog over the sea. Black ships. A huge orc drags an iron anchor out of the waves.',
      'He looks up, straight at you, and smiles. "I can smell it," he says. "The Heart."',
      'The vision breaks. Your hands are shaking.',
    ];
    storyWhenFree(() => openDialog({ name: 'A vision', lines: vision }), 1400);
    if (stage === 4 && shards >= 2) setStage(5); else updateQuestUI();
  } else {
    if (P.sword < 3) { P.sword = 3; setSwordGlow(); }
    toast('You found the Starfall Edge!', 'big');
  }
  save();
}

function updateDungeon(dt: number) {
  const d = dungeon!;
  const [pc, pr] = d.cell(P.x, P.z);
  for (let dr = -2; dr <= 2; dr++) for (let dc = -2; dc <= 2; dc++) d.seen.add(`${pr + dr},${pc + dc}`);
  for (const door of d.doors) if (d.open.has(`${door.r},${door.c}`)) door.mesh.position.y += (-3.4 - door.mesh.position.y) * Math.min(1, dt * 3);
  for (const s of d.spikes) {
    const k = (time + s.phase) % 2.6;
    const up = k < 0.9;
    s.group.position.y += ((up ? 0 : -0.95) - s.group.position.y) * Math.min(1, dt * (up ? 25 : 6));
    if (up && s.group.position.y > -0.3 && Math.abs(P.x - s.x) < 1.9 && Math.abs(P.z - s.z) < 1.9) hurtPlayer(14, s.x, s.z, 3);
  }
  for (const k of d.keys) {
    if (!k.mesh.visible) continue;
    k.mesh.rotation.y += dt * 2;
    k.mesh.position.y = 1.2 + Math.sin(time * 3) * 0.15;
    const [kx, kz] = d.toW(k.c, k.r);
    if (Math.hypot(P.x - kx, P.z - kz) < 1.5) {
      k.mesh.visible = false;
      P.keys++;
      flags.add(`key:${d.def.id}:${k.r},${k.c}`);
      toast('Found a key!');
      sfx.coin();
      sparks.burst(kx, 1.2, kz, '#ffd23f', 24, 4, 0.1, 0.7);
      save();
    }
  }
  const rw = d.reward;
  if (rw.shard.visible) {
    rw.shard.rotation.y += dt * 1.5;
    rw.shard.position.y = 2.3 + Math.sin(time * 2) * 0.2;
    if (Math.hypot(P.x - rw.x, P.z - rw.z) < 2) takeReward(d);
  }
}

function updatePlaces(dt: number) {
  if (gateAnim >= 0 && gateAnim < 1) {
    gateAnim = Math.min(1, gateAnim + dt / 3);
    const k = ease(gateAnim);
    gate.doors.forEach((door, i) => { const s = i ? 1 : -1; door.position.x = s * (4.6 + k * 8); door.position.y = -k * 1.5; });
    shake = Math.max(shake, 0.15);
    if (Math.random() < 0.5) dust.burst(GATE.x + rand(-8, 8), groundY(GATE.x, GATE.z) + 0.5, GATE.z, '#8a8178', 2, 3, 0.3, 0.9);
  }
  gate.sockets.forEach((s, i) => {
    const m = s.material as THREE.MeshStandardMaterial;
    m.emissive.set(shards > i ? '#ff7a1a' : '#000000');
    m.emissiveIntensity = 2 + Math.sin(time * 3) * 0.5;
    s.rotation.y += dt;
  });
  for (const l of loreStones) l.rune.scale.setScalar(1 + Math.sin(time * 2 + l.i) * 0.05);
  if (Math.hypot(P.x - FOUNTAIN.x, P.z - FOUNTAIN.z) < 40 && Math.random() < 0.3) {
    sparks.burst(FOUNTAIN.x + rand(-2.5, 2.5), worldGroundY(FOUNTAIN.x, FOUNTAIN.z) + rand(0.5, 3), FOUNTAIN.z + rand(-2.5, 2.5), '#ff9ce6', 1, 0.5, 0.07, 1.6, 0, 0.4);
  }
}

function openGate() {
  flags.add('gate');
  gateAnim = 0;
  sfx.roar();
  toast('The Warden Seal is broken!', 'big');
  if (stage < 6) setStage(6);
  save();
}

/** Restore dungeon doors, walls, keys and the world from saved flags. */
function applyFlags() {
  for (const d of dungeons) {
    const id = d.def.id;
    for (const door of d.doors) if (flags.has(`door:${id}:${door.r},${door.c}`)) { d.open.add(`${door.r},${door.c}`); door.mesh.position.y = -3.4; }
    for (const cr of d.cracks) if (flags.has(`secret:crack:${id}:${cr.r},${cr.c}`)) { d.open.add(`${cr.r},${cr.c}`); cr.mesh.visible = false; }
    for (const k of d.keys) if (flags.has(`key:${id}:${k.r},${k.c}`)) k.mesh.visible = false;
  }
  if (flags.has('secret:boulder')) boulder.visible = false;
  if (flags.has('gate')) { gateAnim = 0.999; }
}

// Quests
const QUEST_TITLES = [
  'Meet Elder Maren', 'Clear the fields of monsters', 'Report back to the Elder', "Forge a better sword",
  'Recover the two Ember Shards', 'Open the Warden Seal', 'Defeat the Stone Warden',
  // Chapter 2: the Anchor Lord
  'Tell the Elder what the Warden said', 'Ask Kaito about the warlord', 'Ask Mira to read the stars',
  'Defeat Malgrath, Orc Warlord', 'Bring Kaito the news', 'Relight the Ember Heart', 'Peace in Embervale',
];
const entranceOf = (id: string) => entrances.find((e) => e.d.def.id === id)!;
const QUESTS: Array<{ text: () => string; target: () => [number, number] | null }> = [
  { text: () => 'Talk to Elder Maren by the Ember Shrine', target: () => [npcById('elder').x, npcById('elder').z] },
  { text: () => `Defeat monsters in the fields (${Math.min(6, kills - killsAtStage)}/6)`, target: () => nearestZone() },
  { text: () => 'Return to Elder Maren', target: () => [npcById('elder').x, npcById('elder').z] },
  { text: () => `Forge a better sword at Bram's forge (${SWORDS[1].cost}g)`, target: () => [npcById('smith').x, npcById('smith').z] },
  {
    text: () => `Find the Ember Shards in the Mossy Crypt and the Ember Mines (${shards}/2)`,
    target: () => {
      const left = ['crypt', 'mines'].filter((id) => !flags.has(`reward:${id}`)).map(entranceOf);
      left.sort((a, b) => Math.hypot(a.x - P.x, a.z - P.z) - Math.hypot(b.x - P.x, b.z - P.z));
      return left[0] ? front(left[0], 3) : null;
    },
  },
  { text: () => 'Open the Warden Seal on the mountain pass', target: () => [GATE.x, GATE.z + 3] },
  { text: () => 'Defeat the Stone Warden!', target: () => [ARENA.x, ARENA.z] },
  { text: () => 'Tell Elder Maren what the Warden said', target: () => [npcById('elder').x, npcById('elder').z] },
  { text: () => 'Ask Kaito what he knows about the orc with the anchor', target: () => [npcById('kaito').x, npcById('kaito').z] },
  { text: () => 'Ask Mira to find the war camp in the stars', target: () => [npcById('mira').x, npcById('mira').z] },
  { text: () => 'Defeat Malgrath, Orc Warlord, at his war camp in the far west', target: () => [MALGRATH_CAMP.x, MALGRATH_CAMP.z] },
  { text: () => 'Bring Kaito the news', target: () => [npcById('kaito').x, npcById('kaito').z] },
  { text: () => 'Bring the Ember Heart to Elder Maren in the Hollow', target: () => [npcById('elder').x, npcById('elder').z] },
  { text: () => `Embervale is lit again! Secrets found: ${secretCount()}/${SECRET_TOTAL}`, target: () => null },
];
function questTarget(): [number, number] | null {
  if (dungeon) {
    const d = dungeon;
    if (!flags.has(`boss:${d.def.id}`)) return d.boss;
    if (!flags.has(`reward:${d.def.id}`)) return [d.reward.x, d.reward.z];
    return d.exits[0];
  }
  return QUESTS[stage].target();
}
function nearestZone(): [number, number] {
  let best = zones[0], bd = Infinity;
  for (const z of zones.slice(0, 2)) { const d = Math.hypot(z.x - P.x, z.z - P.z); if (d < bd) { bd = d; best = z; } }
  return [best.x, best.z];
}
function setStage(n: number) {
  stage = n;
  if (n === 1) killsAtStage = kills;
  if (n === 4 && shards >= 2) { setStage(5); return; }
  if (n >= 1) { toast('Quest updated', 'quest'); sfx.quest(); }
  updateQuestUI();
  save();
}
function updateQuestUI() {
  const depth = dungeon?.def.depth;
  $('qtext').textContent = depth
    ? (flags.has(`boss:${dungeon!.def.id}`) ? `Floor ${depth}: step into the portal to go deeper` : `Floor ${depth}: defeat the floor guardian`)
    : QUESTS[stage].text();
  const wants: Record<number, string> = { 0: 'elder', 2: 'elder', 3: 'smith', 7: 'elder', 8: 'kaito', 9: 'mira', 11: 'kaito', 12: 'elder' };
  for (const n of npcs) n.mark.visible = wants[stage] === n.id;
}

// Dialog
let dlg: { d: Dialog; i: number; shown: number; sel: number } | null = null;
let talkingTo: NPC | null = null;
const dlgEl = $('dialog');
function openDialog(d: Dialog) {
  dlg = { d, i: 0, shown: 0, sel: 0 };
  mode = 'dialog';
  dlgEl.hidden = false;
  $('dname').textContent = d.name;
  renderChoices();
}
function renderChoices() {
  const box = $('dchoices');
  box.innerHTML = '';
  if (!dlg) return;
  const last = dlg.i === dlg.d.lines.length - 1 && dlg.shown >= dlg.d.lines[dlg.i].length;
  if (!last || !dlg.d.choices) return;
  dlg.d.choices.forEach((c, i) => {
    const b = document.createElement('button');
    b.textContent = c.label;
    b.className = i === dlg!.sel ? 'sel' : '';
    b.onclick = (ev) => { ev.stopPropagation(); choose(i); };
    box.append(b);
  });
}
function advance() {
  if (!dlg) return;
  const line = dlg.d.lines[dlg.i];
  if (dlg.shown < line.length) { dlg.shown = line.length; renderChoices(); return; }
  if (dlg.i < dlg.d.lines.length - 1) { dlg.i++; dlg.shown = 0; return; }
  if (dlg.d.choices) { choose(dlg.sel); return; }
  closeDialog();
}
function choose(i: number) {
  if (!dlg?.d.choices) return;
  sfx.ui();
  const next = dlg.d.choices[i].act();
  if (next) openDialog(next);
  else closeDialog();
}
function closeDialog() {
  const end = dlg?.d.onEnd;
  dlg = null;
  dlgEl.hidden = true;
  mode = 'play';
  talkingTo = null;
  end?.();
}
function updateDialog(dt: number) {
  if (!dlg) return;
  const line = dlg.d.lines[dlg.i];
  const before = Math.floor(dlg.shown);
  if (dlg.shown < line.length) {
    dlg.shown = Math.min(line.length, dlg.shown + dt * 55);
    if (Math.floor(dlg.shown) !== before && before % 3 === 0) sfx.talk();
    if (dlg.shown >= line.length) renderChoices();
  }
  $('dtext').textContent = line.slice(0, Math.floor(dlg.shown));
  $('dnext').style.visibility = dlg.shown >= line.length && !(dlg.d.choices && dlg.i === dlg.d.lines.length - 1) ? 'visible' : 'hidden';
}

// Interaction: everything the player can talk to, open or use
interface Spot { x: number; z: number; label: string; act: () => void; r?: number }
function spots(): Spot[] {
  const out: Spot[] = [];
  const h = here();
  for (const c of chests) if (!c.opened && c.where === h) out.push({ x: c.x, z: c.z, label: 'Open chest', act: () => openChest(c) });
  if (!dungeon) {
    for (const n of npcs) out.push({ x: n.x, z: n.z, label: n.shop && !n.mark.visible && (n.id !== 'kaito' || flags.has('kaitoGift')) ? `Shop at ${SHOPS[n.shop].name}` : `Talk to ${n.name}`, act: () => talkTo(n) });
    for (const e of entrances) {
      if (e.d.def.secret && !flags.has('secret:boulder')) continue;
      const [x, z] = front(e, 2.4);
      out.push({ x, z, label: `Enter ${e.d.def.name}`, act: () => enterDungeon(e) });
    }
    { const [x, z] = front(depthsEnt, 2.4); out.push({ x, z, label: 'Enter the Endless Depths', act: () => openDialog(depthsDialog()) }); }
    for (const s of SHRINES) out.push({ x: s.x, z: s.z, r: s.id === 'hollow' ? 4.6 : 3.4, label: kindled(s) ? 'Rest at the Ember Shrine' : 'Kindle the Ember Shrine', act: () => restAtShrine(s) });
    { const [x, z] = front(hollowMouth, 2.6); out.push({ x, z, r: 3.2, label: 'Enter the Hollow', act: enterHollow }); }
    for (const l of loreStones) out.push({ x: l.x, z: l.z, label: 'Read the rune stone', act: () => readLore(l.i) });
    out.push({ x: FOUNTAIN.x, z: FOUNTAIN.z, r: 4.4, label: 'Drink from the fountain', act: drinkFountain });
    if (!flags.has('gate')) out.push({ x: GATE.x, z: GATE.z + 2.5, r: 4.5, label: 'Inspect the Warden Seal', act: inspectGate });
  } else {
    const d = dungeon;
    for (const [x, z] of d.exits) out.push({ x, z, label: 'Leave the dungeon', act: exitDungeon });
    if (flags.has(`reward:${d.def.id}`)) out.push({ x: d.reward.x, z: d.reward.z, label: 'Return to the surface', act: exitDungeon });
    for (const door of d.doors) {
      if (d.open.has(`${door.r},${door.c}`)) continue;
      const [x, z] = d.toW(door.c, door.r);
      out.push({
        x, z, r: 3.6, label: P.keys > 0 ? 'Unlock door (uses 1 key)' : 'Locked door (find a key)', act: () => {
          if (P.keys <= 0) { floatText('Locked', P.x, P.y + 2.4, P.z, 'info'); return; }
          P.keys--;
          d.open.add(`${door.r},${door.c}`);
          flags.add(`door:${d.def.id}:${door.r},${door.c}`);
          sfx.boom();
          shake = 0.3;
          save();
        },
      });
    }
  }
  return out;
}
function nearestSpot(): Spot | null {
  let best: Spot | null = null, bd = Infinity;
  for (const s of spots()) {
    const d = Math.hypot(s.x - P.x, s.z - P.z);
    if (d < (s.r ?? 2.9) && d < bd) { bd = d; best = s; }
  }
  return best;
}
function interact() {
  if (mode !== 'play' || P.state === 'dead') return;
  const s = nearestSpot();
  if (!s) return;
  sfx.ui();
  s.act();
}
function talkTo(n: NPC) {
  talkingTo = n;
  P.face = Math.atan2(n.x - P.x, n.z - P.z);
  const d = n.talk();
  if (d) openDialog(d);
  else if (n.shop) openShop(n.shop);
}
function readLore(i: number) {
  const first = !flags.has(`secret:lore:${i}`);
  openDialog({
    name: `Rune Stone ${i + 1} of ${LORE.length}`, lines: [LORE[i][2], ...(first ? ['You feel wiser. +40 XP'] : [])],
    onEnd: () => { if (first) { gainXp(40); secretFound(`lore:${i}`); } },
  });
}
function drinkFountain() {
  const first = !flags.has('secret:fountain');
  openDialog({
    name: 'Fairy Fountain', lines: first
      ? ['The water shimmers with pink light. Tiny voices giggle around you.', 'Your maximum HP rose by 25! You are fully healed.']
      : ['The fairies sing softly. You are fully healed.'],
    onEnd: () => {
      if (first) { P.maxHp += 25; secretFound('fountain'); }
      P.hp = P.maxHp; P.mp = P.maxMp;
      sfx.heal();
      sparks.burst(P.x, P.y + 1, P.z, '#ff9ce6', 40, 3, 0.1, 1.2, -1, 3);
    },
  });
}
function inspectGate() {
  if (shards >= 2) {
    openDialog({ name: 'The Warden Seal', lines: ['The two Ember Shards burn in your pack. The seal answers them...'], onEnd: openGate });
  } else {
    openDialog({ name: 'The Warden Seal', lines: [`Two empty sockets glow faintly in the stone. Ember Shards: ${shards} of 2.`, 'The shards are hidden in the Mossy Crypt (west) and the Ember Mines (east).'] });
  }
}

function updateNPCs(dt: number) {
  for (const n of npcs) {
    n.t += dt;
    let moving = 0;
    if (n.wander && n !== talkingTo) {
      if (Math.hypot(n.tx - n.x, n.tz - n.z) < 0.3 || n.t > 6) {
        const a = Math.random() * Math.PI * 2, r = rand(4, 9);
        n.tx = VILLAGE.x + Math.cos(a) * r; n.tz = VILLAGE.z + Math.sin(a) * r; n.t = 0;
      }
      const dx = n.tx - n.x, dz = n.tz - n.z, d = Math.hypot(dx, dz);
      if (d > 0.3) {
        const p = { x: n.x + (dx / d) * 3.2 * dt, z: n.z + (dz / d) * 3.2 * dt };
        collide(p, 0.3);
        n.x = p.x; n.z = p.z;
        n.face = angLerp(n.face, Math.atan2(dx, dz), 1 - Math.exp(-dt * 8));
        moving = 1;
      }
    }
    const pd = Math.hypot(P.x - n.x, P.z - n.z);
    if (n === talkingTo || (pd < 4 && !n.wander)) n.face = angLerp(n.face, Math.atan2(P.x - n.x, P.z - n.z), 1 - Math.exp(-dt * 6));
    n.phase += dt * (moving ? 9 : 2);
    const y = groundY(n.x, n.z);
    n.m.root.position.set(n.x, y, n.z);
    n.m.root.rotation.y = n.face;
    const k = n.m.anim;
    if (k) {
      k.play(moving ? (n.wander ? 'Run' : 'Walk') : 'Idle', { speed: moving ? 1 : 1, fade: 0.25 });
      k.update(dt);
    } else (n.m as Model & { tick?: (dt: number, moving: boolean, t: number) => void }).tick?.(dt, !!moving, time);
    n.mark.position.set(n.x, y + 3.0 * n.m.root.scale.y + Math.sin(time * 3) * 0.12, n.z);
  }
}

// =====================================================================
// Game flow: title, save, death, victory
// =====================================================================
type Mode = 'title' | 'play' | 'dialog' | 'dead' | 'victory' | 'fade' | 'menu' | 'intro' | 'shop';
let mode: Mode = 'title';
let time = 0;
let dayT = 0.12;
const DAY_LEN = 420;
const SAVE_KEY = 'embervale-save-v1';
function saveData() {
  return {
      x: dungeon ? returnPos.x : P.x, z: dungeon ? returnPos.z : P.z, hp: P.hp, mp: P.mp, maxHp: P.maxHp - gearHp, maxMp: P.maxMp - gearMp, lvl: P.lvl, xp: P.xp, gold: P.gold, potions: P.potions,
      gear: Object.values(gear), bag, depthBest, cls: heroClass,
      baseAtk: P.baseAtk, sword: P.sword, stage, kills, killsAtStage, chests: chests.filter((c) => c.opened && !c.where.startsWith('depths')).map((c) => c.id),
      flags: [...flags].filter((f) => !f.includes('depths-')), shards, keys: P.keys, camSens, tut: tut.step,
      beaten: B.beaten, dayT, playTime, restAt, lostGold,
  };
}
function save() {
  if (mode === 'title') return;
  try {
    const data = saveData();
    localStorage.setItem(SAVE_KEY, JSON.stringify(data));
    cloudSave(data);
  } catch { /* storage unavailable */ }
}
function loadSave(): Record<string, unknown> | null {
  try { const s = localStorage.getItem(SAVE_KEY); return s ? JSON.parse(s) : null; } catch { return null; }
}
function applySave(s: Record<string, unknown>) {
  const n = (k: string, d: number) => (typeof s[k] === 'number' ? (s[k] as number) : d);
  P.x = n('x', SPAWN.x); P.z = n('z', SPAWN.z);
  if (!walkable(P.x, P.z)) { P.x = SPAWN.x; P.z = SPAWN.z; }
  P.maxHp = n('maxHp', 100); P.maxMp = n('maxMp', 50); P.hp = Math.max(1, n('hp', 100)); P.mp = n('mp', 50);
  P.lvl = n('lvl', 1); P.xp = n('xp', 0); P.gold = n('gold', 0); P.potions = n('potions', 3);
  P.baseAtk = n('baseAtk', 12); P.sword = clamp(n('sword', 0), 0, SWORDS.length - 1);
  stage = clamp(n('stage', 0), 0, QUESTS.length - 1); kills = n('kills', 0); killsAtStage = n('killsAtStage', 0);
  dayT = n('dayT', 0.12); playTime = n('playTime', 0);
  restAt = typeof s.restAt === 'string' ? s.restAt : 'hollow';
  const lg = s.lostGold as typeof lostGold;
  lostGold = lg && typeof lg.gold === 'number' && typeof lg.x === 'number' ? lg : null;
  placeLostGold();
  const opened = Array.isArray(s.chests) ? (s.chests as string[]) : [];
  for (const c of chests) if (opened.includes(c.id)) { c.opened = true; c.open(true); }
  if (s.beaten) { B.beaten = true; scene.remove(B.m.root); }
  shards = n('shards', 0); P.keys = n('keys', 0); camSens = n('camSens', 1); tut.step = n('tut', 99);
  if (Array.isArray(s.flags)) for (const f of s.flags as string[]) flags.add(f);
  for (const it of Array.isArray(s.gear) ? s.gear : []) if (isItem(it)) gear[it.slot] = it;
  for (const it of Array.isArray(s.bag) ? s.bag : []) if (isItem(it) && bag.length < BAG_MAX) bag.push(it);
  depthBest = n('depthBest', 0);
  gearHp = 0; gearMp = 0;
  applyGear();
  applyFlags();
  setSwordGlow();
}

const screen = $('screen');
const TIPS = [
  'Enemies flash red right before they attack. Dodge or block!',
  'The third hit of your combo is a spin attack that hits everything around you.',
  'Cracked walls hide secret rooms. Hit them.',
  'Healer Lysa restores your HP and MP for free.',
  'Hold Q (or the shield button) to block with your shield.',
  'Raise your shield right before a hit lands to PARRY: no damage, and the enemy staggers.',
  'Follow the golden beam of light to find your next goal.',
  'Monsters drop gear. Open your bag and look for the green arrow: that item beats what you wear.',
  'Glowing monsters with gold health bars are elites: tougher, but they always drop loot.',
  'The Endless Depths near the village go down forever. Every floor is harder and richer.',
];
function showTitle() {
  const s = loadSave();
  screen.hidden = false;
  screen.className = 'title';
  $('hud').hidden = true;
  const sumLvl = s && typeof s.lvl === 'number' ? s.lvl : 1;
  const sumSecrets = s && Array.isArray(s.flags) ? (s.flags as string[]).filter((f) => f.startsWith('secret:')).length : 0;
  screen.innerHTML = `
    <div class="lobby">
      <div class="brand"><div class="emblem"><div class="etext">EMBERVALE</div><div class="esub tag">The Stone Warden awakens</div></div></div>
      <nav class="menu-list" id="title-menu">
        ${s ? `<button id="b-continue" class="primary"><span>Continue</span><small>Level ${sumLvl} · ${sumSecrets} of ${SECRET_TOTAL} secrets found</small></button>` : ''}
        <button id="b-new" class="${s ? '' : 'primary'}"><span>${s ? 'New game' : 'Start adventure'}</span></button>
        <button id="b-online"><span>${online.signedIn ? `Online as ${online.name}` : 'Play online'}</span><small>${online.signedIn ? 'Cloud save is on. Press to sign out.' : 'Sign in to save to the cloud and team up'}</small></button>
        <button id="b-how"><span>How to play</span></button>
        <button id="b-sound"><span>Sound: ${isMuted() ? 'off' : 'on'}</span></button>
      </nav>
      <div class="tip"><b class="tag dim">Tip</b> <span id="tiptext">${TIPS[Math.floor(Math.random() * TIPS.length)]}</span></div>
    </div>
    <div class="hero-tag"><span class="tag">Your hero</span><b>The ${TIERS[Math.max(0, heroTier)].name}</b><small>${TIERS[Math.max(0, heroTier)].note}</small></div>`;
  $('b-new').onclick = () => {
    if (!s) { newGame(); return; }
    sfx.ui();
    $('title-menu').innerHTML = `<p class="confirm">Start over? Your saved game will be erased.</p>
      <button id="b-yes" class="danger"><span>Erase and start over</span></button><button id="b-no" class="primary"><span>Keep my save</span></button>`;
    $('b-yes').onclick = () => { try { localStorage.removeItem(SAVE_KEY); } catch { /* ignore */ } newGame(); };
    $('b-no').onclick = showTitle;
  };
  if (s) $('b-continue').onclick = () => startGame(s);
  $('b-how').onclick = () => { audioStart(); sfx.ui(); showHowTo(); };
  $('b-online').onclick = () => { audioStart(); sfx.ui(); if (online.signedIn) { signOut(); showTitle(); } else showAccountPanel(); };
  $('b-sound').onclick = () => { audioStart(); toggleMute(); showTitle(); };
}
const howEl = $('howto');
function showHowTo() {
  howEl.hidden = false;
  // The same rows as the Settings tab, so the two lists can never disagree.
  howEl.innerHTML = `
    <div class="howpanel win" role="dialog" aria-label="How to play">
      <div class="wtitle"><span>How to play</span><button id="howclose" class="wclose" aria-label="Close">Close</button></div>
      <div class="howgrid">
        <section>
          <div class="label">Your quest</div>
          <ol class="steps">
            <li><b>Meet Elder Maren</b><span>She waits by the Ember Shrine in the Hollow, where you wake.</span></li>
            <li><b>Grow stronger</b><span>Fight monsters in the fields to level up and earn gold.</span></li>
            <li><b>Find 2 ember shards</b><span>One in the Mossy Crypt to the west, one in the Ember Mines to the east.</span></li>
            <li><b>Break the Warden seal</b><span>Climb the northern pass and defeat the Stone Warden.</span></li>
          </ol>
          <p class="note">Follow the beam of light. It always stands on your next goal.</p>
          <div class="label">Staying alive</div>
          <ul class="tips">
            <li>Enemies flash red before they strike. Dodge through it or block.</li>
            <li>Press ${firstKey('lock') || 'T'} or click the middle mouse button to lock on to a foe.</li>
            <li>Strike a foe from behind for a backstab. Block just as a hit lands to parry, then strike back for a riposte.</li>
            <li>Keep hitting and a foe's stance breaks: it reels, and your next blow is a critical.</li>
            <li>Bram the blacksmith forges stronger swords.</li>
            <li>${SECRET_TOTAL} secrets are hidden: cracked walls, rune stones, a fountain.</li>
          </ul>
        </section>
        <section>
          <div class="label">Controls</div>
          ${controlsHTML()}
        </section>
      </div>
      <footer><button id="howok" class="primary">Got it</button></footer>
    </div>`;
  const close = () => { howEl.hidden = true; sfx.ui(); };
  $('howclose').onclick = close;
  $('howok').onclick = close;
}
/** The names on the action bar for the hero being played (the old look keeps the old warrior's). */
function skillNames(): Names {
  if (!HERO_X) return { attack: 'Sword combo', block: 'Block', roll: 'Dodge', fire: 'Fireball', whirl: 'Whirlwind', cry: 'War cry', charge: 'Charge', attackText: 'The third hit spins.', blockText: 'Raise it just before a hit to parry.' };
  const S = CLASSES[heroClass].skills;
  return { attack: S.attack.name, block: S.block.name, roll: S.roll.name, fire: S.fire.name, whirl: S.whirl.name, cry: S.cry.name, charge: S.charge.name, attackText: S.attack.text, blockText: S.block.text };
}
function controlsHTML() {
  if (!mobile) return controlsListHTML(skillNames());
  // Each row: the glyph on the touch button, then what it does (each class carries its own glyphs and names).
  const N = skillNames();
  const ic = (slot: 'attack' | 'block' | 'roll' | 'fire' | 'whirl' | 'cry' | 'charge') => icon((HERO_X ? CLASSES[heroClass].skills[slot].icon : slot) as Parameters<typeof icon>[0]);
  const rows = [['Left thumb', 'Walk: the stick appears where your thumb lands'], ['Drag the screen', 'Turn the camera'],
    [`${ic('attack')} hold`, `${N.attack}. ${N.attackText ?? ''} Hold to keep swinging.`], [`${ic('block')} hold`, `${N.block}. ${N.blockText ?? ''}`], [ic('roll'), N.roll],
    [`${ic('fire')} ${ic('whirl')} ${ic('cry')} ${ic('charge')}`, `Skills 1 to 4: ${N.fire}, ${N.whirl}, ${N.cry}, ${N.charge}`], [icon('potion'), 'Drink a potion'],
    [icon('talk'), 'Talk, open, enter (shows up when something is near)'], [icon('bag'), 'Bag and gear'], [icon('menu'), 'Menu']];
  const cap = (k: string) => k.split(' ').map((t) => t.startsWith('<') || mobile || t === 'hold' ? t : `<kbd>${t}</kbd>`).join(' ');
  return `<dl class="keys">${rows.map(([k, v]) => `<div><dt>${cap(k)}</dt><dd>${v}</dd></div>`).join('')}</dl>`;
}
/** "New game" on the title: choose a class first (the rust look), then start. */
function newGame() {
  if (!HERO_X || CLASS_FORCED) { startGame(null); return; }
  audioStart();
  sfx.ui();
  openClassPicker({
    host: screen, renderer, webgl: engine === 'webgl', current: heroClass,
    asset: (cls) => classAsset(cls, 0),
    // she can be chosen only once her own model has loaded
    reaperReady: () => classAsset('reaper', 0).then(() => reaperBody, () => false),
    onPick: (cls) => startGame(null, cls),
    onBack: showTitle,
    sound: () => sfx.ui(),
  });
}
function startGame(s: Record<string, unknown> | null, cls?: HeroClass) {
  audioStart();
  sfx.ui();
  if (s) { void setHeroClass(CLASS_FORCED ?? classOfSave(s)); applySave(s); }
  else {
    void setHeroClass(CLASS_FORCED ?? cls ?? heroClass);
    // a new hero starts with his or her class's own numbers
    const C = CLASSES[heroClass];
    if (HERO_X) { P.hp = P.maxHp = C.hp; P.mp = P.maxMp = C.mp; P.baseAtk = C.atk; }
    setSwordGlow(); dayT = 0.1; void setHeroTier(0, false);
    introKind = 'wake';
    if (botOn) { P.x = VALLEY_START.x; P.z = VALLEY_START.z; }
    else { P.x = HOLLOW_WAKE.x; P.z = HOLLOW_WAKE.z; P.face = HOLLOW_WAKE.face; }
  }
  screen.hidden = true;
  howEl.hidden = true;
  camYaw = P.face + Math.PI;
  for (const z of zones) for (let i = 0; i < z.max; i++) spawn(z);
  updateQuestUI();
  if (s) {
    mode = 'play';
    $('hud').hidden = false;
    camPos.set(P.x + Math.sin(camYaw) * 9, P.y + 4, P.z + Math.cos(camYaw) * 9);
    toast('Welcome back, hero');
  } else startIntro();
  save();
}

// ---------- Intro fly-in ----------
let introT = 0;
/** 'wake': a new hero in the Hollow; 'reveal': the first step out of the tunnel, the valley opens up */
let introKind: 'wake' | 'reveal' = 'wake';
function startReveal() {
  introKind = 'reveal';
  startIntro();
}
const INTRO_LEN = 7;
function startIntro() {
  const cap = document.querySelector('#letterbox .caption');
  if (cap) cap.innerHTML = introKind === 'reveal'
    ? '<div class="c1">The Valley of Embervale</div><div class="c2">Beneath the northern mountains, the Stone Warden stirs…</div>'
    : '<div class="c1">The Hollow</div><div class="c2">Under the roots of the dead Ember Tree, a last fire still burns…</div>';
  mode = 'intro';
  introT = 0;
  $('letterbox').hidden = false;
  $('hud').hidden = true;
}
function endIntro() {
  if (mode !== 'intro') return;
  mode = 'play';
  $('letterbox').hidden = true;
  $('hud').hidden = false;
  if (introKind === 'reveal') { introKind = 'wake'; if (stage <= 1) toast('Clear the fields of monsters', 'quest'); return; }
  toast('Talk to Elder Maren', 'quest');
}

// ---------- Tutorial ----------
const tut = { step: 0, moved: 0, looked: 0, swings: 0, defended: false, menu: false, doneT: -1 };
const TUT: Array<{ html: () => string; done: () => boolean }> = [
  { html: () => mobile ? 'Put your <b>left thumb</b> down anywhere low on the left and slide to walk' : `Walk with ${caps('up')} ${caps('left')} ${caps('down')} ${caps('right')} or ${mouseCap('l')} <b>click the ground</b>  ·  hold ${caps('sprint')} to sprint`, done: () => tut.moved > 8 },
  { html: () => mobile ? '<b>Drag the screen</b> to look around' : `Turn the camera: drag with the ${mouseCap('m')} <b>middle button</b>, or ${caps('camLeft')} ${caps('camRight')}`, done: () => tut.looked > 1.2 },
  { html: () => `Follow the <b class="gold">golden light</b> to Elder Maren, then ${mobile ? `tap ${icon('talk')}` : `press ${caps('interact')}`} to talk`, done: () => stage >= 1 },
  { html: () => mobile ? `Tap ${icon('attack')} to attack, hold it to keep swinging. The <b>3rd hit</b> is the strongest!` : `${mouseCap('l')} <b>Click</b> a monster or press ${caps('attack')} to attack. Hold to keep swinging. The <b>3rd hit</b> is the strongest!`, done: () => tut.swings >= 3 },
  { html: () => mobile ? `Enemies flash red before they strike: ${icon('roll')} to dodge, hold ${icon('block')} to block` : `Enemies flash red before they strike: ${caps('dodge')} to dodge, hold ${caps('block')} or ${mouseCap('r')} to block`, done: () => tut.defended },
  { html: () => mobile ? `Tap ${icon('menu')} for your gear, map and quests` : 'Press <kbd>Esc</kbd> for your gear, map, quests and controls', done: () => tut.menu },
];
const tutEl = $('tutorial');
function updateTutorial(dt: number) {
  if (mode === 'play') tut.moved += P.speed * dt;
  if (P.blocking) tut.defended = true;
  if (tut.step >= TUT.length || mode === 'title' || mode === 'intro') { tutEl.hidden = true; return; }
  tutEl.hidden = mode !== 'play' && mode !== 'dialog';
  const cur = TUT[tut.step];
  if (tut.doneT < 0 && cur.done()) { tut.doneT = 0; sfx.ui(); }
  if (tut.doneT >= 0) {
    tut.doneT += dt;
    if (tut.doneT > 0.9) { tut.step++; tut.doneT = -1; save(); }
  }
  const html = `<div class="tstep tag">Tip ${Math.min(tut.step + 1, TUT.length)} of ${TUT.length}</div><div class="ttext">${cur.html()}</div>`;
  if (tutEl.dataset.k !== `${tut.step}:${tut.doneT >= 0}`) {
    tutEl.dataset.k = `${tut.step}:${tut.doneT >= 0}`;
    tutEl.innerHTML = html;
    tutEl.classList.toggle('done', tut.doneT >= 0);
  }
}

// ---------- Goal beam and name tags ----------
const beamMat = new THREE.ShaderMaterial({
  transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, side: THREE.DoubleSide,
  uniforms: { uTime: { value: 0 }, uFade: { value: 1 } },
  vertexShader: 'varying vec2 vUv; void main(){ vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }',
  fragmentShader: `uniform float uTime; uniform float uFade; varying vec2 vUv;
    void main(){
      float a = pow(1.0 - vUv.y, 1.5) * (0.6 + 0.25 * sin(vUv.y * 30.0 - uTime * 4.0));
      gl_FragColor = vec4(vec3(1.0, 0.72, 0.22) * 1.6, a * uFade * 0.42);
    }`,
});
const beam = new THREE.Group();
const beamCore = new THREE.Mesh(new THREE.CylinderGeometry(0.28, 0.45, 70, 16, 1, true).translate(0, 35, 0), beamMat);
if (engine === 'webgpu') await gpuBeam(beamCore, beamMat);
const beamRing = new THREE.Mesh(new THREE.RingGeometry(1.2, 1.5, 32).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial({ color: new THREE.Color('#ffd23f').multiplyScalar(2), transparent: true, opacity: 0.8, toneMapped: false, depthWrite: false }));
beamRing.position.y = 0.12;
beam.add(beamCore, beamRing);
beam.visible = false;
scene.add(beam);
function updateBeam(dt: number) {
  const t = mode === 'play' || mode === 'dialog' || mode === 'menu' ? questTarget() : null;
  beam.visible = !!t;
  if (!t) return;
  const d = Math.hypot(t[0] - P.x, t[1] - P.z);
  beam.position.set(t[0], groundY(t[0], t[1]), t[1]);
  beamMat.uniforms.uTime.value += dt;
  beamMat.uniforms.uFade.value = clamp((d - 6) / 10, 0, 1);
  beamRing.scale.setScalar(1 + Math.sin(time * 3) * 0.12);
  (beamRing.material as THREE.MeshBasicMaterial).opacity = 0.8 * clamp((d - 2) / 4, 0, 1);
}
const ROLES: Record<string, string> = {
  elder: 'Village Elder', healer: 'Heals you for free', shop: 'Shop · Potions & elixirs', smith: 'Shop · Weapons, armor, forge', guard: 'Bridge guard', kid: 'Villager',
  kaito: 'Shop · Rare blades', mira: 'Shop · Rings & mystery boxes', juno: 'Villager',
};
const tags = new Map<string, HTMLElement>();
function updateTags() {
  for (const n of npcs) {
    let el = tags.get(n.id);
    if (!el) {
      el = document.createElement('div');
      el.className = 'nametag';
      el.innerHTML = `<b>${n.name}</b><span>${ROLES[n.id] ?? ''}</span>`;
      floatLayer.append(el);
      tags.set(n.id, el);
    }
    const d = Math.hypot(n.x - P.x, n.z - P.z);
    // only nearby names (and whoever the quest points at) so the village isn't a wall of text
    const questNpc = n.mark.visible;
    const far = questNpc ? 30 : mobile ? 9 : 13;
    const show = !dungeon && (mode === 'play' || mode === 'dialog') && d < far;
    if (!show) { el.style.display = 'none'; continue; }
    const [x, y, vis] = project(n.x, groundY(n.x, n.z) + 2.55 * n.m.root.scale.y, n.z);
    el.style.display = vis ? 'block' : 'none';
    el.style.transform = `translate(${x}px, ${y}px) translate(-50%, -100%)`;
    el.style.opacity = String(clamp((far - d) / 3, 0, 1));
    el.classList.toggle('near', d < 6);
  }
}

// ---------- Lobby showcase ----------
const SHOW = { x: 0, z: 63.5 };
let showT = 0;
function updateShowcase(dt: number) {
  showT += dt;
  hero.root.position.set(SHOW.x, worldGroundY(SHOW.x, SHOW.z), SHOW.z);
  hero.root.rotation.y = -0.35 + Math.sin(showT * 0.25) * 0.15;
  hero.root.visible = true;
  heroK.model.rotation.x = 0;
  const cycle = showT % 9;
  if (cycle < 0.05 && showT > 1) heroK.play('WarCry', { restart: true, once: true, fade: 0.3 });
  else if (cycle > 2.8 && heroK.current === 'WarCry') heroK.play('Idle', { fade: 0.5 });
  else if (heroK.current === '') heroK.play('Idle');
  heroK.update(dt);
  if (heroK.blade) animateBlade(heroK.blade.children[0] as THREE.Group, time);
  if (HERO_X) { updateHeroLook(hero.root, heroK.model, camera, night, false); heroGear.update(hero.root.position.y); }
  if (Math.random() < 0.5) sparks.burst(SHOW.x + rand(-3, 3), worldGroundY(SHOW.x, SHOW.z) + rand(0, 1), SHOW.z + rand(-2, 3), '#ff9a3a', 1, 0.4, 0.045, 3, 0, 0.7);
}

// ---------- Pause menu ----------
const menuEl = $('menu');
let menuTab = 'hero';
function openMenu(tab = menuTab) {
  if (mode !== 'play' && mode !== 'menu') return;
  tut.menu = true;
  mode = 'menu';
  menuEl.hidden = false;
  menuTab = tab;
  sfx.ui();
  renderMenu();
  menuEl.querySelector<HTMLElement>('.panel')?.focus(); // so Tab starts inside the menu, not on the HUD behind it
}
function closeMenu() {
  cancelListening();
  menuEl.hidden = true;
  mode = 'play';
  sfx.uiCancel();
}
const MENU_TITLES: Record<string, string> = { hero: 'Hero', journal: 'Journal', map: 'Map', online: 'Online', settings: 'Settings' };
// ---------- Hero tab: stats, equipment, bag ----------
let selItem: string | null = null;
const pct = (v: number) => `${Math.round(v)}%`;
function itemCard(it: Item, where: 'bag' | 'gear' | 'sell') {
  const worn = gear[it.slot];
  const diff = where === 'bag' ? score(it) - score(worn) : 0;
  const cmp = where === 'bag' && worn
    ? `<div class="cmp ${diff >= 0 ? 'up' : 'down'}">${icon(diff >= 0 ? 'up' : 'down', 12)}<span>${diff >= 0 ? 'Better' : 'Worse'} than your ${worn.name}</span></div>`
    : where === 'bag' ? `<div class="cmp up">${icon('up', 12)}<span>You wear nothing in this slot</span></div>` : where === 'gear' ? '<div class="cmp worn"><span>You are wearing this</span></div>' : '';
  // Every stat shows what changes versus what you wear now; stats you'd lose are crossed out.
  const delta = (k: Stat, v: number) => {
    if (where !== 'bag' || !worn) return '';
    const d = v - (worn.stats[k] ?? 0);
    return `<em class="${d > 0 ? 'up' : d < 0 ? 'down' : 'same'}">${d > 0 ? '+' + d : d < 0 ? '−' + -d : 'same'}</em>`;
  };
  const lost = where === 'bag' && worn
    ? (Object.entries(worn.stats) as Array<[Stat, number]>).filter(([k]) => it.stats[k] === undefined).map(([k, v]) => `<li class="lost"><span>${STAT_TEXT[k](v)}</span><em class="down">lost</em></li>`).join('')
    : '';
  const stats = (Object.entries(it.stats) as Array<[Stat, number]>).map(([k, v]) => `<li><span>${STAT_TEXT[k](v ?? 0)}</span>${delta(k, v ?? 0)}</li>`).join('') + lost;
  const power = it.power ? `<div class="power"><span class="tag">Power</span><p>${POWERS[it.power].text}</p></div>` : '';
  const btns = where === 'bag'
    ? `<button class="rbtn ${diff >= 0 ? 'primary' : ''}" id="it-equip">Equip</button><button class="rbtn danger" id="it-salvage">Salvage for ${salvageValue(it)} gold</button>`
    : `<button class="rbtn" id="it-unequip"${bag.length >= BAG_MAX ? ' disabled title="Your bag is full"' : ''}>${bag.length >= BAG_MAX ? 'Bag full: cannot take off' : 'Take off'}</button>`;
  // The item tag: glyph plate, name, a stamped rarity plate, then the stat ledger.
  return `<div class="icard r${it.rarity}"><div class="ihead"><i class="iglyph">${SLOT_ICON[it.slot]}</i><div class="ititle"><div class="iname">${it.name}</div><div class="itype"><span class="tag rar">${RARITY[it.rarity].name}</span><span>${SLOT_NAMES[it.slot]} · level ${it.ilvl}</span></div></div></div><ul class="istats">${stats}</ul>${power}${cmp}<div class="ibtns">${btns}</div></div>`;
}
let heroView: 'bag' | 'stats' = 'bag';
function renderHero(body: HTMLElement) {
  const need = xpNeed(P.lvl);
  const sel = bag.find((i) => i.id === selItem) ?? Object.values(gear).find((i) => i?.id === selItem) ?? null;
  const selWhere = sel && bag.includes(sel) ? 'bag' : 'gear';
  const listScroll = body.querySelector<HTMLElement>('.baglist')?.scrollTop ?? 0;
  const seg =`<div class="seg" role="tablist">
      <button role="tab" aria-selected="${heroView === 'bag'}" data-hv="bag" class="${heroView === 'bag' ? 'on' : ''}">Bag and gear</button>
      <button role="tab" aria-selected="${heroView === 'stats'}" data-hv="stats" class="${heroView === 'stats' ? 'on' : ''}">Stats</button>
    </div>`;
  const treasures = `<div class="treasure">
      <span><i class="ic coin"></i><b>${P.gold}</b> gold</span>
      <span><i class="ic flask"></i><b>${P.potions}</b> ${P.potions === 1 ? 'potion' : 'potions'}</span>
      <span><i class="ic key"></i><b>${P.keys}</b> ${P.keys === 1 ? 'key' : 'keys'}</span>
      <span><i class="ic shard${shards ? '' : ' dim'}"></i><b>${shards} / 2</b> shards</span>
    </div>`;
  if (heroView === 'stats') {
    const row = (k: string, v: string | number, note = '') => `<div><dt>${k}</dt><dd>${v}${note ? `<small>${note}</small>` : ''}</dd></div>`;
    body.innerHTML = `${seg}
    <div class="statwrap">
      <section>
        <div class="hero-top">
          <div class="ring"><span>Level</span><b>${P.lvl}</b></div>
          <div class="grow">${HERO_X ? `<div class="hero-name"><b>${CLASSES[heroClass].name}</b><span>${TIERS[Math.max(0, heroTier)].name}</span></div>` : ''}<div class="label">Experience <b class="count">${P.xp} / ${need}</b></div><div class="meter xp" style="--cuts:20"><i style="width:${(P.xp / need) * 100}%"></i></div><small>${need - P.xp} XP to level ${P.lvl + 1}</small></div>
        </div>
        <div class="label">Strength</div>
        <dl class="statgrid">
          ${row('Health', `${Math.ceil(P.hp)} / ${P.maxHp}`)}
          ${row('Magic', `${Math.floor(P.mp)} / ${P.maxMp}`)}
          ${row('Attack', atk())}
          ${row('Armor', G.armor, `blocks ${pct(armorCut() * 100)}`)}
          ${row('Critical chance', pct(critChance() * 100))}
          ${row('Critical damage', `×${critMult().toFixed(2)}`)}
          ${row('Attack speed', `+${G.atkSpeed}%`)}
          ${row('Move speed', `+${G.move}%`)}
          ${row('Better loot', `+${G.find}%`)}
          ${row('Gold found', `+${G.gold}%`)}
        </dl>
      </section>
      <section>
        <div class="label">Carrying</div>
        <dl class="statgrid one">
          ${row('<i class="ic coin"></i>Gold', P.gold)}
          ${row('<i class="ic flask"></i>Potions', P.potions)}
          ${row('<i class="ic key"></i>Keys', P.keys)}
          ${row(`<i class="ic shard${shards ? '' : ' dim'}"></i>Ember shards`, `${shards} / 2`)}
        </dl>
        <div class="label">So far</div>
        <dl class="statgrid one">
          ${row('Monsters slain', kills)}
          ${row('Deepest floor', depthBest || 'None yet')}
          ${row('Time played', `${Math.floor(playTime / 3600)}h ${String(Math.floor((playTime % 3600) / 60)).padStart(2, '0')}m`)}
        </dl>
      </section>
    </div>`;
  } else {
    const upCount = bag.filter((i) => score(i) > score(gear[i.slot])).length;
    const full = bag.length >= BAG_MAX;
    // What an item is worth to you, as one number against what you wear in that slot.
    const mark = (it: Item) => {
      const d = Math.round(score(it) - score(gear[it.slot]));
      return d > 0 ? `<em class="up">${icon('up', 12)}${d}</em>` : d < 0 ? `<em class="down">${icon('down', 12)}${-d}</em>` : '<em class="same">same</em>';
    };
    const hint = bag.length ? 'Pick an item to read it. A green arrow means it beats what you wear.'
      : Object.keys(gear).length ? 'Your bag is empty. Pick a worn piece to read it. Monsters and chests drop more.'
      : 'Nothing here yet. Monsters and chests drop gear: walk over it to pick it up.';
    body.innerHTML = `${seg}
    <div class="bagwrap">
      <section class="wear">
        <div class="label">Wearing</div>
        <div class="gear">${SLOTS.map((sl) => {
          const it = gear[sl];
          return `<button class="gslot ${it ? `r${it.rarity}` : 'empty'} ${it && it.id === selItem ? 'sel' : ''}" data-gear="${sl}" ${it ? '' : 'tabindex="-1"'} aria-label="${SLOT_NAMES[sl]}: ${it ? it.name : 'empty'}"><i>${SLOT_ICON[sl]}</i><small>${SLOT_NAMES[sl]}</small><span>${it ? it.name : 'Empty'}</span></button>`;
        }).join('')}</div>
        ${treasures}
      </section>
      <section class="bagcol ${full ? 'full' : ''}">
        <div class="label">Bag <b class="count">${bag.length} / ${BAG_MAX}</b></div>
        <div class="meter bagfill" style="--cuts:${BAG_MAX}"><i style="width:${(bag.length / BAG_MAX) * 100}%"></i></div>
        ${full ? '<p class="hint warn">Your bag is full. Salvage or sell something before you pick up more.</p>' : ''}
        ${upCount || bag.some((i) => i.rarity <= 1) ? `<div class="bagtools">${upCount ? `<b class="ups" title="Better than what you wear">${icon('up', 12)}${upCount} ${upCount === 1 ? 'upgrade' : 'upgrades'}</b>` : '<span></span>'}${bag.some((i) => i.rarity <= 1) ? '<button class="mini" id="salv-all">Salvage common and magic</button>' : ''}</div>` : ''}
        <div class="baglist">${bag.map((it) => {
          const better = score(it) > score(gear[it.slot]);
          return `<button class="brow r${it.rarity} ${it.id === selItem ? 'sel' : ''}" data-bag="${it.id}" aria-label="${it.name}${better ? ', better than what you wear' : ''}"><i>${SLOT_ICON[it.slot]}</i><span>${it.name}</span>${mark(it)}</button>`;
        }).join('')}</div>
        ${sel ? '' : `<p class="hint pick">${hint}</p>`}
      </section>
      <div id="itemview" class="${sel ? 'open' : ''}">${sel ? `<button class="ivclose" id="iv-close" aria-label="Close item"></button>${itemCard(sel, selWhere)}` : `<div class="ivempty"><p>${hint}</p><div class="rarkey"><span class="tag rar r0">Common</span><span class="tag rar r1">Magic</span><span class="tag rar r2">Rare</span><span class="tag rar r3">Legendary</span></div></div>`}</div>
    </div>`;
  }
  const list = body.querySelector<HTMLElement>('.baglist');
  if (list) list.scrollTop = listScroll; // the list is rebuilt on every pick: keep its place
  body.querySelectorAll<HTMLElement>('[data-hv]').forEach((b) => { b.onclick = () => { heroView = b.dataset.hv as 'bag' | 'stats'; sfx.uiTab(); renderMenu(); body.scrollTop = 0; }; });
  body.querySelectorAll<HTMLElement>('[data-bag]').forEach((b) => { b.onclick = () => { selItem = selItem === b.dataset.bag ? null : b.dataset.bag!; sfx.ui(); renderMenu(); }; });
  body.querySelectorAll<HTMLElement>('[data-gear]').forEach((b) => { b.onclick = () => { const it = gear[b.dataset.gear as Slot]; if (it) { selItem = selItem === it.id ? null : it.id; sfx.ui(); renderMenu(); } }; });
  const cl = body.querySelector<HTMLButtonElement>('#iv-close');
  if (cl) cl.onclick = () => { selItem = null; renderMenu(); };
  const eq = body.querySelector<HTMLButtonElement>('#it-equip');
  if (eq && sel) eq.onclick = () => equip(sel);
  const sv = body.querySelector<HTMLButtonElement>('#it-salvage');
  if (sv && sel) sv.onclick = () => salvage([sel]);
  const un = body.querySelector<HTMLButtonElement>('#it-unequip');
  if (un && sel) un.onclick = () => unequip(sel.slot);
  const sa = body.querySelector<HTMLButtonElement>('#salv-all');
  if (sa) sa.onclick = () => salvage(bag.filter((i) => i.rarity <= 1));
}
/** Open straight to the bag (I key, bag buttons). */
function openBag() {
  if (mode === 'menu' && menuTab === 'hero' && heroView === 'bag') { closeMenu(); return; }
  heroView = 'bag';
  if (mode === 'menu') { menuTab = 'hero'; renderMenu(); } else openMenu('hero');
}
/** A dot on the bag buttons when something in the bag beats what you wear. */
function updateBagDot() {
  const n = bag.filter((i) => score(i) > score(gear[i.slot])).length;
  for (const el of document.querySelectorAll<HTMLElement>('#bagdot, .bagdot')) { el.hidden = n === 0; el.textContent = n ? String(n) : ''; }
}
function equip(it: Item) {
  const i = bag.indexOf(it);
  if (i < 0) return;
  bag.splice(i, 1);
  const old = gear[it.slot];
  if (old) bag.push(old);
  gear[it.slot] = it;
  applyGear();
  sfx.uiEquip();
  selItem = it.id;
  save();
  renderMenu();
}
function unequip(slot: Slot) {
  const it = gear[slot];
  if (!it) return;
  if (bag.length >= BAG_MAX) { toast('Your bag is full'); return; }
  delete gear[slot];
  bag.push(it);
  applyGear();
  save();
  renderMenu();
}
function salvage(items: Item[]) {
  let g = 0;
  for (const it of items) { const i = bag.indexOf(it); if (i >= 0) { bag.splice(i, 1); g += salvageValue(it); } }
  if (!g) return;
  P.gold += g;
  sfx.coin();
  toast(`Salvaged for ${g} gold`);
  selItem = null;
  save();
  renderMenu();
}

// =====================================================================
// Shops: buy and sell with the village vendors
// =====================================================================
type Buff = 'might' | 'iron' | 'wind' | 'fortune';
const buffs: Record<Buff, number> = { might: 0, iron: 0, wind: 0, fortune: 0 };
const BUFF_INFO: Record<Buff, { name: string; icon: string; text: string }> = {
  might: { name: 'Elixir of Might', icon: icon('might'), text: '+25% damage' },
  iron: { name: 'Ironbark Tonic', icon: icon('iron'), text: '+40 armor' },
  wind: { name: 'Windstep Draught', icon: icon('wind'), text: '+25% move speed' },
  fortune: { name: 'Fortune Brew', icon: icon('fortune'), text: '+50% gold, +40% better loot' },
};
function tickBuffs(dt: number) {
  for (const k of Object.keys(buffs) as Buff[]) {
    if (buffs[k] > 0) { buffs[k] = Math.max(0, buffs[k] - dt); if (buffs[k] === 0) toast(`${BUFF_INFO[k].name} wore off`); }
  }
  const el = $('buffs');
  const on = (Object.keys(buffs) as Buff[]).filter((k) => buffs[k] > 0);
  const html = on.map((k) => `<span title="${BUFF_INFO[k].name}: ${BUFF_INFO[k].text}">${BUFF_INFO[k].icon}<b>${Math.floor(buffs[k] / 60)}:${String(Math.floor(buffs[k] % 60)).padStart(2, '0')}</b></span>`).join('');
  if (el.dataset.h !== html) { el.innerHTML = html; el.dataset.h = html; }
}

type Ware = {
  id: string; name: string; icon: string; desc: string; price: number;
  item?: Item; rarity?: number; soldOut?: boolean;
  /** run the purchase; return an error message to cancel */
  buy: () => string | void;
};
interface ShopDef { id: string; name: string; keeper: string; greet: () => string; wares: () => Ware[]; restock?: boolean; sells?: boolean }
const shopStock = new Map<string, { at: number; items: Item[] }>();
const RESTOCK = 240; // seconds of play
const itemPrice = (it: Item) => Math.round(salvageValue(it) * 4 + it.ilvl * 3 + (it.power ? 250 : 0));
const sellPrice = (it: Item) => Math.round(salvageValue(it) * 1.25);

/** Items a vendor has on its shelf (re-rolled every few minutes of play). */
function stockOf(id: string, make: () => Item[]) {
  const s = shopStock.get(id);
  if (s && playTime - s.at < RESTOCK) return s.items;
  const items = make();
  shopStock.set(id, { at: playTime, items });
  return items;
}
const itemWare = (shop: string, it: Item, mult = 1): Ware => ({
  id: it.id, name: it.name, icon: SLOT_ICON[it.slot], desc: `${RARITY[it.rarity].name} ${SLOT_NAMES[it.slot]}`, price: Math.round(itemPrice(it) * mult),
  item: it, rarity: it.rarity,
  buy: () => {
    if (bag.length >= BAG_MAX) return 'Your bag is full. Sell something first.';
    const s = shopStock.get(shop);
    if (s) s.items = s.items.filter((x) => x !== it);
    bag.push(it);
  },
});
const elixir = (k: Buff, price: number, mins: number): Ware => ({
  id: `elixir-${k}`, name: BUFF_INFO[k].name, icon: BUFF_INFO[k].icon, desc: `${BUFF_INFO[k].text} for ${mins} minutes. Drink it right away.`, price,
  buy: () => { buffs[k] = Math.max(buffs[k], 0) + mins * 60; sfx.heal(); },
});
const gamble = (slot: Slot, price: number, label: string): Ware => ({
  id: `gamble-${slot}`, name: `Mystery ${label}`, icon: icon('unknown'), desc: `A sealed ${label.toLowerCase()}. Could be anything, even legendary.`, price, rarity: 1,
  buy: () => {
    if (bag.length >= BAG_MAX) return 'Your bag is full. Sell something first.';
    const it = makeItem(itemLevel() + 1, { slot, find: G.find + 60, minRarity: 1, legendaryBonus: 6 });
    bag.push(it);
    toast(`It was… ${it.name}!`, `r${it.rarity}`);
    if (it.rarity >= 2) sparks.burst(P.x, P.y + 1.5, P.z, RARITY[it.rarity].color, 40, 4, 0.1, 1.2, -1, 3);
  },
});

const SHOPS: Record<string, ShopDef> = {
  pip: {
    id: 'pip', name: "Pip's Goods", keeper: 'Pip the Merchant', sells: true,
    greet: () => ['Fresh potions! Strange brews! Everything a hero needs!', 'Back again? I just got a new crate in!', 'Selling junk? I buy junk. Pip buys everything.'][Math.floor(Math.random() * 3)],
    wares: () => [
      { id: 'pot1', name: 'Health Potion', icon: icon('potion'), desc: 'Heals 50% of your Health. Drink with R.', price: 15, buy: () => { P.potions += 1; } },
      { id: 'pot3', name: 'Potion Bundle (3)', icon: icon('potion'), desc: 'Three potions, a little cheaper.', price: 40, buy: () => { P.potions += 3; } },
      { id: 'key', name: 'Dungeon Key', icon: icon('key'), desc: 'Opens one locked door in any dungeon.', price: 35, buy: () => { P.keys += 1; } },
      elixir('might', 60, 3),
      elixir('iron', 50, 3),
      elixir('wind', 40, 3),
      elixir('fortune', 90, 5),
    ],
  },
  bram: {
    id: 'bram', name: "Bram's Forge", keeper: 'Bram the Blacksmith', sells: true, restock: true,
    greet: () => P.sword < SWORDS.length - 1 ? `Steel for sale, and I can forge you a ${SWORDS[P.sword + 1].name}.` : 'Finest steel in the valley. Have a look.',
    wares: () => {
      const next = SWORDS[P.sword + 1];
      const forge: Ware[] = next ? [{
        id: 'forge', name: `Forge: ${next.name}`, icon: icon('forge'), desc: `Upgrade your sword's core: +${next.atk} Attack (was +${SWORDS[P.sword].atk}).`, price: next.cost, rarity: 2,
        buy: () => { P.sword++; setSwordGlow(); sfx.level(); sparks.burst(P.x, P.y + 1.2, P.z, '#ffb347', 40, 5, 0.1, 1, -1, 3); if (stage === 3) setStage(4); },
      }] : [];
      const items = stockOf('bram', () => (['weapon', 'weapon', 'helm', 'armor', 'gloves', 'boots'] as Slot[]).map((slot, i) =>
        makeItem(itemLevel() + 1, { slot, minRarity: i < 2 ? 2 : 1, find: 20 })));
      return [...forge, ...items.map((it) => itemWare('bram', it))];
    },
  },
  kaito: {
    id: 'kaito', name: 'Blades of the Wanderer', keeper: 'Kaito the Wanderer', sells: false, restock: true,
    greet: () => ['Blades from across the sea. Each one has a story.', 'A blade chooses its owner. Look closely.'][Math.floor(Math.random() * 2)],
    wares: () => stockOf('kaito', () => [
      makeItem(itemLevel() + 2, { slot: 'weapon', minRarity: 2, find: 60 }),
      makeItem(itemLevel() + 2, { slot: 'weapon', minRarity: 2, find: 60 }),
      makeItem(itemLevel() + 3, { slot: 'weapon', minRarity: 3 }),
    ]).map((it) => itemWare('kaito', it, 1.15)),
  },
  mira: {
    id: 'mira', name: 'Starlight Curios', keeper: 'Mira the Star Mage', sells: false, restock: true,
    greet: () => ['Rings that hum, charms that glow. And sealed boxes, if you feel lucky.', 'The stars favor the bold. Try a mystery box?'][Math.floor(Math.random() * 2)],
    wares: () => [
      gamble('ring', 90, 'Ring'),
      gamble('amulet', 120, 'Amulet'),
      gamble('weapon', 150, 'Weapon'),
      ...stockOf('mira', () => [
        makeItem(itemLevel() + 1, { slot: 'ring', minRarity: 1, find: 40 }),
        makeItem(itemLevel() + 1, { slot: 'ring', minRarity: 2 }),
        makeItem(itemLevel() + 1, { slot: 'amulet', minRarity: 2 }),
      ]).map((it) => itemWare('mira', it)),
    ],
  },
};

const shopEl = $('shop');
let shopId = '', shopTab: 'buy' | 'sell' = 'buy', shopSel = '', shopMsg = '';
function openShop(id: string) {
  shopId = id; shopTab = 'buy'; shopSel = ''; shopMsg = SHOPS[id].greet();
  mode = 'shop';
  shopEl.hidden = false;
  sfx.ui();
  renderShop();
  shopEl.querySelector<HTMLElement>('.panel')?.focus();
}
function closeShop() {
  shopEl.hidden = true;
  mode = 'play';
  talkingTo = null;
  sfx.uiCancel();
  save();
}
function renderShop() {
  const S = SHOPS[shopId];
  const wares = S.wares();
  const sellable = bag;
  const sel = shopTab === 'buy' ? wares.find((w) => w.id === shopSel) : sellable.find((i) => i.id === shopSel);
  const left = S.restock ? Math.max(0, RESTOCK - (playTime - (shopStock.get(shopId)?.at ?? playTime))) : 0;
  const detail = (() => {
    if (!sel) return `<div class="ivempty"><p>${shopTab === 'buy' ? 'Pick something on the shelf to read it and see the price.' : bag.length ? 'Pick an item from your bag to see what it sells for.' : 'Your bag is empty, so there is nothing to sell.'}</p></div>`;
    if (shopTab === 'sell') {
      const it = sel as Item;
      return `${itemCard(it, 'sell').replace(/<div class="ibtns">[\s\S]*<\/div><\/div>$/, '</div>')}<div class="ibtns"><button class="rbtn primary" id="sh-sell">Sell for ${sellPrice(it)} gold</button></div>`;
    }
    const w = sel as Ware;
    const card = w.item ? itemCard(w.item, 'bag').replace(/<div class="ibtns">[\s\S]*<\/div><\/div>$/, '</div>') : `<div class="icard r${w.rarity ?? 0}"><div class="ihead"><i class="iglyph">${w.icon}</i><div class="ititle"><div class="iname">${w.name}</div></div></div><p class="idesc">${w.desc}</p></div>`;
    const can = P.gold >= w.price;
    const room = !w.item && !w.id.startsWith('gamble-') || bag.length < BAG_MAX;
    return `${card}<div class="ibtns"><button class="rbtn primary" id="sh-buy" ${can ? '' : 'disabled'}>${can ? `Buy for ${w.price} gold` : `You need ${w.price - P.gold} more gold`}</button></div>${can && !room ? '<p class="hint warn">Your bag is full. Sell or salvage something first.</p>' : ''}`;
  })();
  const coin = '<i class="ic coin"></i>';
  const shelfScroll = shopEl.querySelector<HTMLElement>('.shop-left')?.scrollTop ?? 0;
  const fkey = focusKey(shopEl);
  queueMicrotask(() => refocus(shopEl, fkey));
  shopEl.innerHTML = `
    <div class="panel win" role="dialog" aria-label="${S.name}" tabindex="-1">
      <div class="wtitle"><span>${S.name}</span><span class="wallet" title="Your gold">${coin}<b>${P.gold}</b></span><button class="wclose" id="sh-close" aria-label="Leave shop">Close</button></div>
      <div class="shop-body">
        <div class="shop-left">
          <div class="shop-head"><span class="tag">${S.keeper}</span><p>${shopMsg}</p></div>
          ${S.sells ? `<nav class="tabs"><button data-st="buy" class="${shopTab === 'buy' ? 'on' : ''}">Buy</button><button data-st="sell" class="${shopTab === 'sell' ? 'on' : ''}">Sell <small>${bag.length}</small></button></nav>` : ''}
          ${shopTab === 'buy' ? `
            <div class="shelf">${wares.map((w) => `
              <button class="ware ${w.rarity !== undefined ? `r${w.rarity}` : ''} ${w.id === shopSel ? 'sel' : ''} ${P.gold < w.price ? 'poor' : ''}" data-w="${w.id}" aria-label="${w.name}, ${w.price} gold${P.gold < w.price ? ', you cannot afford it' : ''}">
                <i>${w.icon}</i><span class="wn">${w.name}</span><span class="wp">${coin}${w.price}</span>
              </button>`).join('')}
              ${wares.length === 0 ? '<p class="hint">Sold out. Come back when the shelf is restocked.</p>' : ''}
            </div>
            ${S.restock ? `<p class="hint restock">New stock in ${Math.floor(left / 60)}:${String(Math.floor(left % 60)).padStart(2, '0')}</p>` : ''}`
          : `
            <div class="shelf">${sellable.map((it) => `
              <button class="ware r${it.rarity} ${it.id === shopSel ? 'sel' : ''}" data-s="${it.id}" aria-label="${it.name}, sells for ${sellPrice(it)} gold">
                <i>${SLOT_ICON[it.slot]}</i><span class="wn">${it.name}</span><span class="wp">${coin}${sellPrice(it)}</span>
              </button>`).join('')}
              ${sellable.length === 0 ? '<p class="hint">Your bag is empty. Bring gear you do not need and it turns into gold here.</p>' : ''}
            </div>
            ${bag.some((i) => i.rarity <= 1) ? `<button class="mini" id="sh-junk">Sell all common and magic for ${bag.filter((i) => i.rarity <= 1).reduce((s, i) => s + sellPrice(i), 0)} gold</button>` : ''}`}
        </div>
        <div class="shop-detail">${detail}</div>
      </div>
      <footer><span class="hint">${P.potions} ${P.potions === 1 ? 'potion' : 'potions'} · ${P.keys} ${P.keys === 1 ? 'key' : 'keys'} · bag ${bag.length} / ${BAG_MAX}</span><button class="rbtn" id="sh-done">Leave</button></footer>
    </div>`;
  const shelf = shopEl.querySelector<HTMLElement>('.shop-left');
  if (shelf) shelf.scrollTop = shelfScroll; // rebuilt on every pick: keep its place
  $('sh-close').onclick = closeShop;
  $('sh-done').onclick = closeShop;
  shopEl.querySelectorAll<HTMLElement>('[data-st]').forEach((b) => { b.onclick = () => { shopTab = b.dataset.st as 'buy' | 'sell'; shopSel = ''; sfx.uiTab(); renderShop(); }; });
  shopEl.querySelectorAll<HTMLElement>('[data-w]').forEach((b) => { b.onclick = () => { shopSel = b.dataset.w!; sfx.ui(); renderShop(); }; });
  shopEl.querySelectorAll<HTMLElement>('[data-s]').forEach((b) => { b.onclick = () => { shopSel = b.dataset.s!; sfx.ui(); renderShop(); }; });
  const buyB = shopEl.querySelector<HTMLButtonElement>('#sh-buy');
  if (buyB && sel && shopTab === 'buy') buyB.onclick = () => {
    const w = sel as Ware;
    if (P.gold < w.price) return;
    const err = w.buy();
    if (err) { shopMsg = err; renderShop(); return; }
    P.gold -= w.price;
    sfx.coin();
    shopMsg = ['A fine choice!', 'Pleasure doing business.', 'Use it well.', 'Come back soon!'][Math.floor(Math.random() * 4)];
    if (w.item) shopSel = '';
    save();
    renderShop();
  };
  const sellB = shopEl.querySelector<HTMLButtonElement>('#sh-sell');
  if (sellB && sel && shopTab === 'sell') sellB.onclick = () => {
    const it = sel as Item;
    const i = bag.indexOf(it);
    if (i < 0) return;
    bag.splice(i, 1);
    P.gold += sellPrice(it);
    sfx.coin();
    shopMsg = `I'll take that ${SLOT_NAMES[it.slot].toLowerCase()}. ${sellPrice(it)} gold for you.`;
    shopSel = '';
    save();
    renderShop();
  };
  const junk = shopEl.querySelector<HTMLButtonElement>('#sh-junk');
  if (junk) junk.onclick = () => {
    const sold = bag.filter((i) => i.rarity <= 1);
    const g = sold.reduce((s, i) => s + sellPrice(i), 0);
    for (const it of sold) bag.splice(bag.indexOf(it), 1);
    P.gold += g;
    sfx.coin();
    shopMsg = `${sold.length} items for ${g} gold. Done deal!`;
    shopSel = '';
    save();
    renderShop();
  };
}

/** Menus are rebuilt from templates on every click. These two put keyboard focus back on the same control afterwards. */
function focusKey(root: HTMLElement) {
  const a = document.activeElement as HTMLElement | null;
  if (!a || !root.contains(a)) return '';
  if (a.id) return `#${a.id}`;
  for (const k of ['bag', 'gear', 'hv', 'w', 's', 'st']) if (a.dataset[k]) return `[data-${k}="${a.dataset[k]}"]`;
  return '?';
}
function refocus(root: HTMLElement, key: string) {
  if (key) (root.querySelector<HTMLElement>(key === '?' ? '.sel' : key) ?? root.querySelector<HTMLElement>('.sel, .ibtns button'))?.focus();
}
function renderMenu() {
  $('menutitle').textContent = MENU_TITLES[menuTab];
  document.querySelectorAll<HTMLButtonElement>('#menu .tabs button').forEach((b) => { b.classList.toggle('on', b.dataset.tab === menuTab); b.setAttribute('aria-selected', String(b.dataset.tab === menuTab)); });
  const body = $('menubody');
  body.dataset.tab = menuTab;
  const fkey = focusKey(body);
  queueMicrotask(() => refocus(body, fkey));
  if (menuTab === 'hero') {
    renderHero(body);
  } else if (menuTab === 'journal') {
    const lore = loreStones.filter((l) => flags.has(`secret:lore:${l.i}`));
    const cracks = [...flags].filter((f) => f.startsWith('secret:crack')).length;
    const totalCracks = dungeons.reduce((n, d) => n + d.cracks.length, 0);
    const places = ['secret:fountain', 'secret:boulder'].filter((f) => flags.has(f)).length;
    body.innerHTML = `
    <div class="cols">
      <section>
        <div class="label">Quest</div>
        <div class="quest-now"><span class="tag">Now</span><p>${QUESTS[stage].text()}</p></div>
        <ol class="quest-log">${QUEST_TITLES.slice(0, stage + 1).map((t, i) => `<li class="${i < stage ? 'done' : 'now'}">${icon(i < stage ? 'check' : 'right', 12)}<span>${t}</span></li>`).join('')}${stage < QUEST_TITLES.length - 1 ? `<li class="later"><i></i><span>${QUEST_TITLES.length - 1 - stage} more ${QUEST_TITLES.length - 1 - stage === 1 ? 'step' : 'steps'}, not yet known</span></li>` : ''}</ol>
      </section>
      <section>
        <div class="label">Secrets <b class="count">${secretCount()} / ${SECRET_TOTAL}</b></div>
        <div class="meter secret" style="--cuts:${SECRET_TOTAL}"><i style="width:${(secretCount() / SECRET_TOTAL) * 100}%"></i></div>
        <dl class="statgrid one">
          <div><dt>Rune stones read</dt><dd>${lore.length} / ${LORE.length}</dd></div>
          <div><dt>Secret rooms found</dt><dd>${cracks} / ${totalCracks}</dd></div>
          <div><dt>Hidden places</dt><dd>${places} / 2</dd></div>
        </dl>
        <div class="label">Rune stones</div>
        ${lore.length ? lore.map((l) => `<blockquote>${l.text}</blockquote>`).join('') : '<p class="hint">None read yet. Rune stones stand away from the roads. Walk up to one and read it.</p>'}
      </section>
    </div>`;
  } else if (menuTab === 'online') {
    renderOnlineTab(body);
  } else if (menuTab === 'map') {
    // Legend pips use the colours drawMap paints with; the same filter as the map is applied to both in CSS.
    const pip = (c: string, t: string, cls = '') => `<span><i class="${cls}" style="background:${c}"></i>${t}</span>`;
    const zoomable = !dungeon;
    const L = mapPrefs.layers;
    const sw = (id: keyof typeof L, icon: string, t: string) => `<button type="button" class="maplayer ${L[id] ? 'on' : ''}" data-layer="${id}" aria-pressed="${L[id]}">${icon}<span>${t}</span><em>${L[id] ? 'Shown' : 'Hidden'}</em></button>`;
    body.innerHTML = `<div class="mapwrap"><div class="mapframe">
        <canvas id="bigmap" tabindex="0" aria-label="Map. Drag to move, scroll or pinch to zoom, click a place to see it, click the ground to set a marker."></canvas>
        ${zoomable ? `<div class="mapzoom">
          <button type="button" data-z="in" title="Zoom in (+)" aria-label="Zoom in">+</button>
          <div class="mapzbar" aria-hidden="true"><i></i></div>
          <button type="button" data-z="out" title="Zoom out (&minus;)" aria-label="Zoom out">&minus;</button>
          <button type="button" data-z="me" title="Find me (C)" aria-label="Centre on you">&#9678;</button>
          <button type="button" data-z="quest" title="Find the quest" aria-label="Centre on the quest">!</button>
          <button type="button" data-z="all" title="Whole map" aria-label="Show the whole map">&#9634;</button>
          <button type="button" data-z="pin" hidden aria-hidden="true" tabindex="-1"></button>
        </div>
        <div class="maptip" hidden></div><div class="mapcard" hidden></div><div class="mapread"></div>` : ''}
      </div>
      <div class="mapside">
        <div class="maptitle">${dungeon ? dungeon.def.name : inHollow(P.x, P.z) ? 'The Hollow' : 'The Valley of Embervale'}</div>
        ${zoomable ? `<div class="label">Show on the map</div>
        <div class="maplayers">
          ${sw('places', '<i class="mk cave"></i>', 'Places and shrines')}
          ${sw('people', '<i class="mk dot" style="background:#e8b923"></i>', 'People')}
          ${sw('foes', '<i class="mk dot" style="background:#b3261e"></i>', 'Monsters')}
          ${sw('loot', '<i class="mk chest"></i>', 'Chests and rune stones')}
        </div>
        <div id="map-pin" class="mappin" ${mapPrefs.pin ? '' : 'hidden'}><span><i class="mk flag"></i>Your marker</span><button type="button" class="rbtn" data-z="pin">Find</button><button type="button" class="rbtn" id="map-unpin">Remove</button></div>
        <p class="hint">Scroll or pinch to zoom, drag to look around, double-click to dive in. Point at anything to see what it is. Click a kindled shrine to travel there, or click the ground to set a marker: a beam of light shows the way.</p>`
        : `<div class="label">Marks</div><div class="legend">${pip('#fff', 'You') + pip('transparent', 'Quest', 'ring') + pip('#ffd23f', 'Key') + pip('#9a6a3a', 'Locked door') + pip('#8a4a4a', 'Spikes') + pip('#ff4a3a', 'Monster') + pip('#7fe3ff', 'Way out')}</div><p class="hint">You only see the rooms you have walked through.</p>`}
      </div></div>`;
    const c = $('bigmap') as HTMLCanvasElement;
    const frameEl = body.querySelector('.mapframe') as HTMLElement;
    if (zoomable) {
      wireBigMap(c, frameEl);
      body.querySelectorAll<HTMLButtonElement>('.maplayer').forEach((b) => b.onclick = () => {
        const id = b.dataset.layer as keyof typeof L;
        L[id] = !L[id]; saveMapPrefs();
        b.classList.toggle('on', L[id]); b.setAttribute('aria-pressed', String(L[id])); (b.querySelector('em') as HTMLElement).textContent = L[id] ? 'Shown' : 'Hidden';
      });
      const findPin = body.querySelector<HTMLButtonElement>('#map-pin [data-z=pin]');
      if (findPin) findPin.onclick = () => (frameEl.querySelector('.mapzoom [data-z=pin]') as HTMLButtonElement | null)?.click();
      const unpin = document.getElementById('map-unpin');
      if (unpin) unpin.onclick = () => { clearPin(); ($('map-pin') as HTMLElement).hidden = true; };
    } else {
      c.width = c.height = 880;
      drawMap(c.getContext('2d')!, c.width, true);
    }
  } else {
    body.innerHTML = `
    <div class="cols">
      <section>
        <div class="label">Game</div>
        <div class="setting"><span>Music and sound</span><button id="s-sound" class="toggle ${isMuted() ? '' : 'on'}" role="switch" aria-checked="${!isMuted()}">${isMuted() ? 'Off' : 'On'}</button></div>
        <div class="setting"><label for="s-cam">Camera speed</label><input id="s-cam" type="range" min="0.4" max="2" step="0.1" value="${camSens}"></div>
        <div class="setting"><label for="s-gfx">Graphics</label><span class="pick"><select id="s-gfx">${[['auto', `Auto (now ${['lowest', 'low', 'medium', 'high'][gfx]})`], ['3', 'High'], ['2', 'Medium'], ['1', 'Low'], ['0', 'Lowest']].map(([v, l]) => `<option value="${v}" ${gfxPick === v ? 'selected' : ''}>${l}</option>`).join('')}</select></span></div>
        ${PIXEL_LOOK ? `<div class="setting"><label for="s-pic">Picture</label><span class="pick"><select id="s-pic">${[['chunky', 'Chunky'], ['crisp', 'Crisp'], ['sharp', 'Sharp']].map(([v, l]) => `<option value="${v}" ${picture === v ? 'selected' : ''}>${l}</option>`).join('')}</select></span></div>` : ''}
        <p class="hint">Lower graphics if the game stutters on your device.</p>
        <div class="label">Save</div>
        <p class="hint">The game saves by itself as you play${online.signedIn ? `, and to the cloud as ${online.name}` : ''}.</p>
        <div class="setting-btns"><button id="s-save" class="rbtn">Save now</button><button id="s-how" class="rbtn">How to play</button><button id="s-quit" class="rbtn danger">Save and quit to title</button></div>
      </section>
      <section>
        <div class="label">Controls</div>
        ${mobile ? controlsHTML() : controlsEditorHTML(skillNames())}
      </section>
    </div>`;
    // Controls: rebind any action; the page is rebuilt after each change and keeps the scroll place
    if (!mobile) wireControlsEditor(body, (note) => {
      const top = body.scrollTop, focusRow = (document.activeElement as HTMLElement | null)?.dataset?.ca;
      renderMenu();
      body.scrollTop = top;
      if (note) { const n = document.getElementById('ctl-note'); if (n) n.textContent = note; }
      if (focusRow) body.querySelector<HTMLElement>(`[data-row="${focusRow}"] .ctl-key`)?.focus();
    });
    $('s-sound').onclick = () => { toggleMute(); renderMenu(); };
    ($('s-cam') as HTMLInputElement).oninput = (e) => { camSens = Number((e.target as HTMLInputElement).value); };
    const sPic = document.getElementById('s-pic') as HTMLSelectElement | null;
    if (sPic) sPic.onchange = () => setPicture(sPic.value as Picture);
    ($('s-gfx') as HTMLSelectElement).onchange = (e) => {
      gfxPick = (e.target as HTMLSelectElement).value as typeof gfxPick;
      try { localStorage.setItem(GFX_KEY, gfxPick); } catch { /* ignore */ }
      gfx = gfxPick === 'auto' ? (mobile ? 2 : 3) : Number(gfxPick);
      applyGfx();
    };
    $('s-how').onclick = () => showHowTo();
    $('s-save').onclick = () => { save(); toast('Game saved'); ($('s-save') as HTMLButtonElement).textContent = 'Saved'; };
    $('s-quit').onclick = () => { save(); location.reload(); };
  }
}
document.querySelectorAll<HTMLButtonElement>('#menu .tabs button').forEach((b) => {
  b.onclick = () => { menuTab = b.dataset.tab!; sfx.uiTab(); renderMenu(); $('menubody').scrollTop = 0; };
});
$('menuclose').onclick = closeMenu;
$('resume').onclick = closeMenu;
$('menubtn').addEventListener('pointerdown', (e) => { e.stopPropagation(); audioStart(); if (mode === 'menu') closeMenu(); else openMenu(); });
// open on click (after the finger lifts), so the same tap can't land on the menu that just opened
$('bagbtn').addEventListener('pointerdown', (e) => e.stopPropagation());
$('bagbtn').addEventListener('click', (e) => { e.stopPropagation(); audioStart(); openBag(); });
$('slot-bag').addEventListener('click', () => openBag());
setInterval(updateBagDot, 1000);

function showDeath() {
  mode = 'dead';
  screen.hidden = false;
  screen.className = 'dead';
  const toll = Math.floor(P.gold * 0.5);
  const canRecover = toll > 0 && !here().startsWith('depths');
  screen.innerHTML = `<div class="card"><div class="kicker tag">Defeated</div><h1>You fell</h1>
    <div class="sub">You will wake at the Ember Shrine of ${shrineById(restAt).name}. ${!toll ? 'You had no gold to lose.' : canRecover ? `You dropped ${toll} gold where you fell. Go back and pick it up. Die again first, and it is gone.` : `${toll} gold is lost in the Depths.`}</div>
    ${lostGold ? `<div class="sub warn">The ${lostGold.gold} gold you dropped before is gone.</div>` : ''}
    <div class="btns"><button id="b-rise" class="primary">Rise</button></div>
    <div class="note">Your level, gear and quest are safe.</div></div>`;
  $('b-rise').onclick = () => {
    const lost = toll;
    P.gold -= lost;
    lostGold = canRecover ? { x: P.x, y: P.y, z: P.z, gold: lost, where: here() } : null;
    placeLostGold();
    // If you fell inside a dungeon, wake up outside in the village, not in the dark.
    leaveDungeonWorld();
    bossBar.hidden = true;
    standAt(shrineById(restAt));
    P.hp = P.maxHp; P.mp = P.maxMp; P.st = P.maxSt;
    P.state = 'idle'; P.iframes = 2;
    kit.reset();
    screen.hidden = true;
    mode = 'play';
    if (lostGold) toast(`Your ${lost} gold waits where you fell`);
    save();
  };
}
// Story scenes: several talks in a row, then something happens
function story(parts: Dialog[], done?: () => void) {
  const [first, ...rest] = parts;
  openDialog({ ...first, onEnd: () => { first.onEnd?.(); if (rest.length) story(rest, done); else done?.(); } });
}
/** wait until the hero is free (not in a menu, a talk or dead), then play a story moment */
function storyWhenFree(fn: () => void, delay = 400) {
  const go = () => { if (mode === 'play' && P.state !== 'dead') fn(); else setTimeout(go, 400); };
  setTimeout(go, delay);
}
function victory(chapter = 1) {
  mode = 'victory';
  const mins = Math.floor(playTime / 60);
  const text = chapter === 1
    ? { kick: 'Chapter 1 complete', h: 'The Warden sleeps', sub: 'You earned 300 gold and 500 XP. But the Warden was never the real danger. Someone is coming for the Ember Heart. Talk to Elder Maren.', btn: 'Start Chapter 2' }
    : { kick: 'Chapter 2 complete', h: 'Embervale is lit again', sub: 'Malgrath is gone, Kaito is going home, and the Ember Heart burns in the Hollow. You earned 500 gold and 800 XP.', btn: 'Keep exploring' };
  setTimeout(() => {
    screen.hidden = false;
    screen.className = 'victory';
    screen.innerHTML = `<div class="card"><div class="kicker tag">${text.kick}</div><h1>${text.h}</h1>
      <div class="sub">${text.sub}</div>
      <div class="stats"><div><b>${P.lvl}</b>Level</div><div><b>${kills}</b>Monsters slain</div><div><b>${mins}m</b>Time played</div><div><b>${chests.filter((c) => c.opened).length}<small>of ${chests.length}</small></b>Chests opened</div></div>
      <div class="btns"><button id="b-keep" class="primary">${text.btn}</button></div>
      <div class="note">${SECRET_TOTAL - secretCount() > 0 ? `The Endless Depths and ${SECRET_TOTAL - secretCount()} hidden secrets are still out there.` : 'The Endless Depths go down forever. See how far you get.'}</div></div>`;
    $('b-keep').onclick = () => { screen.hidden = true; mode = 'play'; save(); };
  }, 1200);
}

// =====================================================================
// Click to move, click to attack (mouse). Hold the button to keep walking or swinging.
// Shift + click attacks in place. Keyboard and touch still work and take over.
// =====================================================================
const ray = new THREE.Raycaster();
const ndc = new THREE.Vector2();
const groundPlane = new THREE.Plane(new THREE.Vector3(0, 1, 0), 0);
const hitV = new THREE.Vector3();
let mouseHeld = false, mouseX = 0, mouseY = 0, mouseSeen = false;
let moveTarget: { x: number; z: number } | null = null;
let attackTarget: Enemy | 'boss' | null = null;
let spotTarget: Spot | null = null;
let pendingAttack = false;
const clickMat = new THREE.MeshBasicMaterial({ color: new THREE.Color('#ffe08a').multiplyScalar(2), transparent: true, opacity: 0, depthWrite: false, toneMapped: false });
const clickRing = new THREE.Mesh(new THREE.RingGeometry(0.35, 0.52, 28).rotateX(-Math.PI / 2), clickMat);
scene.add(clickRing);
function clearClick() { moveTarget = null; attackTarget = null; spotTarget = null; pendingAttack = false; }
function groundAt(cx: number, cy: number): { x: number; z: number } | null {
  const r = canvas.getBoundingClientRect();
  ndc.set(((cx - r.left) / r.width) * 2 - 1, -((cy - r.top) / r.height) * 2 + 1);
  ray.setFromCamera(ndc, camera);
  groundPlane.constant = -P.y;
  return ray.ray.intersectPlane(groundPlane, hitV) ? { x: hitV.x, z: hitV.z } : null;
}
function enemyAt(cx: number, cy: number): Enemy | 'boss' | null {
  if (!dungeon && !B.beaten && B.state !== 'sleep' && B.state !== 'dead') {
    const [sx, sy, vis] = project(B.x, B.y + 3, B.z);
    if (vis && Math.hypot(sx - cx, sy - cy) < 90) return 'boss';
  }
  let best: Enemy | null = null, bd = 48;
  for (const e of enemies) {
    if (e.state === 'dead') continue;
    const [sx, sy, vis] = project(e.x, e.y + 0.9, e.z);
    const d = Math.hypot(sx - cx, sy - cy);
    if (vis && d < bd) { bd = d; best = e; }
  }
  return best;
}
function clickAt(cx: number, cy: number, fresh: boolean) {
  const en = enemyAt(cx, cy);
  if (en && (fresh || !moveTarget)) { attackTarget = en; moveTarget = null; spotTarget = null; if (fresh) pendingAttack = true; return; }
  if (!fresh && attackTarget) return; // holding on an enemy keeps fighting it
  const g = groundAt(cx, cy);
  if (!g) return;
  attackTarget = null;
  moveTarget = g;
  if (fresh) {
    spotTarget = spots().find((s) => Math.hypot(s.x - g.x, s.z - g.z) < 2.4) ?? null;
    clickRing.position.set(g.x, groundY(g.x, g.z) + 0.06, g.z);
    clickRing.scale.setScalar(1);
    clickMat.opacity = 0.9;
  }
}
const clickReach = (t: Enemy | 'boss') => (!HERO_X ? (t === 'boss' ? 4.4 : 2.1 + t.T.r) : t === 'boss' ? Math.max(4.4, kit.reach + 2) : kit.reach + t.T.r); // the mage stops at casting range
const targetPos = (t: Enemy | 'boss'): [number, number] => (t === 'boss' ? [B.x, B.z] : [t.x, t.z]);
function clickDir(): [number, number] {
  if (attackTarget) {
    const [tx, tz] = targetPos(attackTarget);
    const dx = tx - P.x, dz = tz - P.z, d = Math.hypot(dx, dz);
    return d <= clickReach(attackTarget) ? [0, 0] : [dx / d, dz / d];
  }
  if (moveTarget) {
    const dx = moveTarget.x - P.x, dz = moveTarget.z - P.z, d = Math.hypot(dx, dz);
    if (d < 0.35) { moveTarget = null; return [0, 0]; }
    return [dx / d, dz / d];
  }
  return [0, 0];
}
function updateClickControl() {
  clickMat.opacity = Math.max(0, clickMat.opacity - 0.03);
  clickRing.scale.multiplyScalar(1.015);
  if (mode !== 'play' || P.state === 'dead') return;
  // Held attack: the attack key, the touch attack button, or Shift + left button keep swinging (the combo chains on)
  if ((isDown('attack', keys) || attackHeld || (mouseHeld && mouseForce)) && (P.state === 'idle' || P.state === 'attack')) {
    if (mouseHeld && mouseForce) facePointer();
    attack();
  }
  if (mouseHeld && !mouseForce && !attackTarget) clickAt(mouseX, mouseY, false);
  if (attackTarget) {
    const gone = attackTarget === 'boss' ? B.beaten || B.state === 'dead' || B.state === 'sleep' : attackTarget.state === 'dead' || !enemies.includes(attackTarget);
    if (gone) { attackTarget = null; return; }
    const [tx, tz] = targetPos(attackTarget);
    if (Math.hypot(tx - P.x, tz - P.z) <= clickReach(attackTarget)) {
      if (P.state === 'idle') P.face = Math.atan2(tx - P.x, tz - P.z);
      if ((pendingAttack || mouseHeld) && (P.state === 'idle' || P.state === 'attack')) { attack(); pendingAttack = false; }
    }
  }
  if (spotTarget && Math.hypot(spotTarget.x - P.x, spotTarget.z - P.z) < (spotTarget.r ?? 2.9) - 0.4) {
    spotTarget = null;
    moveTarget = null;
    interact();
  }
}

// =====================================================================
// Input wiring
// =====================================================================
// Top-down action-RPG camera: high and angled. Wheel zooms, right-drag still turns it.
let camYaw = 0, camPitch = 0.7, camDist = 11.5, camSens = 1; // lower and closer: the hero and the world fill the screen
// Keys come from the player's own map (controls.ts): Z attack, X block, Space or C dodge, 1-4 skills, Q or V potion,
// E or F talk, B / I / Tab bag, M map, J journal, Esc menu. Old keys still work where nothing else took them.
const KEY_ACTS: Partial<Record<Action, () => void>> = {
  attack: () => attack(), dodge: () => roll(), skill1: () => fire(), skill2: () => useSkill('whirl'), skill3: () => useSkill('cry'), skill4: () => useSkill('charge'),
  potion: () => drinkPotion(), interact: () => interact(), lock: () => toggleLock(),
};
addEventListener('keydown', (e) => {
  if (isListening()) return; // the Controls page is waiting for a key
  // Typing in a text box (player name, party code) or moving a slider is not a game command.
  const field = e.target instanceof HTMLInputElement || e.target instanceof HTMLSelectElement;
  if (field && e.code !== 'Escape') return;
  const act = actionOf(e.code);
  // Tab opens the bag while you play; inside a menu it moves keyboard focus like anywhere else.
  const menuTabKey = e.code === 'Tab' && mode !== 'play' && mode !== 'intro';
  if (['Space', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Tab'].includes(e.code) && !menuTabKey) e.preventDefault();
  if (menuTabKey) return;
  keys.add(e.code);
  if (e.repeat) return;
  audioStart();
  if (mode === 'intro') { endIntro(); return; }
  if (e.code === 'Escape' && mode === 'shop') { closeShop(); return; }
  if (act === 'bag' && (mode === 'play' || mode === 'menu')) { openBag(); return; }
  if ((act === 'map' || act === 'journal') && (mode === 'play' || mode === 'menu')) {
    if (mode === 'menu' && menuTab === act) closeMenu();
    else if (mode === 'menu') { menuTab = act; renderMenu(); } else openMenu(act);
    return;
  }
  if ((e.code === 'Escape' || (e.code === 'KeyP' && !act)) && (mode === 'play' || mode === 'menu')) {
    if (mode === 'menu') closeMenu(); else openMenu(menuTab);
    return;
  }
  if (mode === 'dialog' && dlg) {
    const n = dlg.d.choices?.length ?? 0;
    const choosing = n && dlg.i === dlg.d.lines.length - 1 && dlg.shown >= dlg.d.lines[dlg.i].length;
    if (choosing && act === 'up') { dlg.sel = (dlg.sel + n - 1) % n; renderChoices(); return; }
    if (choosing && act === 'down') { dlg.sel = (dlg.sel + 1) % n; renderChoices(); return; }
    if (choosing && /^Digit[1-9]$/.test(e.code)) { const k = Number(e.code.slice(5)) - 1; if (k < n) choose(k); return; }
    if (act === 'interact' || act === 'attack' || e.code === 'Enter' || e.code === 'Space') advance();
    if (e.code === 'Escape' && !dlg.d.choices) closeDialog();
    return;
  }
  if (mode !== 'play' || !act) return;
  KEY_ACTS[act]?.();
});
addEventListener('keyup', (e) => keys.delete(e.code));
addEventListener('blur', () => { keys.clear(); mouseBlock = false; mouseHeld = false; attackHeld = false; blockHeld = false; });

// Mouse: the left button walks or attacks (Shift + click attacks where you point), the right button blocks while held,
// the middle button drags the camera round. Touch drags on the open screen turn the camera too.
let drag: { id: number; x: number; y: number; mouse: boolean; ox?: number; oy?: number; t0?: number; mid?: boolean } | null = null;
let mouseForce = false; // this left press began with Shift: swing in place toward the pointer
// No browser menu on a right click anywhere in the game (only on text boxes, where copy and paste live).
addEventListener('contextmenu', (e) => { if (!(e.target instanceof HTMLInputElement)) e.preventDefault(); });
function facePointer() {
  const g = mouseSeen ? groundAt(mouseX, mouseY) : null;
  if (g && P.state === 'idle') P.face = Math.atan2(g.x - P.x, g.z - P.z);
}
function leftDown(e: PointerEvent) {
  if (mode !== 'play') return;
  mouseHeld = true; mouseX = e.clientX; mouseY = e.clientY; mouseSeen = true;
  mouseForce = e.shiftKey;
  if (mouseForce) { clearClick(); facePointer(); attack(); } else clickAt(e.clientX, e.clientY, true);
}
canvas.addEventListener('pointerdown', (e) => {
  audioStart();
  if (mode === 'intro') { endIntro(); return; }
  if (mode === 'dialog') { advance(); return; }
  if (e.pointerType === 'mouse') {
    if (e.button === 0) { leftDown(e); return; }
    if (e.button === 2) { if (mode === 'play') mouseBlock = true; return; }
    if (e.button !== 1) return;
    e.preventDefault(); // middle button: no auto-scroll, drag the camera instead
  }
  drag = { id: e.pointerId, x: e.clientX, y: e.clientY, mouse: e.pointerType === 'mouse', ox: e.clientX, oy: e.clientY, t0: performance.now(), mid: e.pointerType === 'mouse' && e.button === 1 };
  canvas.setPointerCapture(e.pointerId);
});
canvas.addEventListener('pointermove', (e) => {
  if (e.pointerType === 'mouse') {
    mouseX = e.clientX; mouseY = e.clientY; mouseSeen = true;
    canvas.style.cursor = mode === 'play' && enemyAt(mouseX, mouseY) ? 'crosshair' : '';
    // a second button pressed while one is held arrives as a move ("chord")
    if (e.button === 2 && e.buttons & 2 && mode === 'play') mouseBlock = true;
    if (e.button === 0 && e.buttons & 1 && !mouseHeld) leftDown(e);
  }
  if (!drag || drag.id !== e.pointerId) return;
  camYaw -= (e.clientX - drag.x) * 0.006 * camSens;
  tut.looked += Math.abs(e.clientX - drag.x) * 0.006;
  camPitch = clamp(camPitch + (e.clientY - drag.y) * 0.004 * camSens, 0.12, 1.1);
  drag.x = e.clientX; drag.y = e.clientY;
});
const endDrag = (e: PointerEvent) => {
  if (drag?.id !== e.pointerId || (drag.mouse && e.buttons & 4)) return;
  // a quick middle click without dragging locks on (or lets go)
  if (drag.mid && Math.hypot(e.clientX - (drag.ox ?? 0), e.clientY - (drag.oy ?? 0)) < 6 && performance.now() - (drag.t0 ?? 0) < 350) toggleLock();
  drag = null;
};
canvas.addEventListener('pointerup', endDrag);
const mouseRelease = (e: PointerEvent) => {
  if (e.pointerType !== 'mouse') return;
  if (!(e.buttons & 1)) mouseHeld = false;
  if (!(e.buttons & 2)) mouseBlock = false;
};
addEventListener('pointerup', mouseRelease);
addEventListener('pointermove', mouseRelease);
canvas.addEventListener('pointercancel', endDrag);
canvas.addEventListener('wheel', (e) => { camDist = clamp(camDist + e.deltaY * 0.01, 6, 22); }, { passive: true });
dlgEl.addEventListener('pointerdown', () => { if (!dlg?.d.choices || dlg.i < dlg.d.lines.length - 1) advance(); });

// Touch joystick: it appears wherever your left thumb lands (anywhere in the lower left), so you never miss it.
// At rest a faint ring shows where it lives; the ring jumps under the thumb and follows it if the thumb runs past the rim.
const stickEl = $('stick'), knob = $('knob'), stickZone = $('stickzone');
let stickId = -1, sx0 = 0, sy0 = 0;
const STICK_MAX = 46; // knob travel in px
function placeStick() {
  stickEl.style.left = `${sx0 - stickEl.offsetWidth / 2}px`;
  stickEl.style.top = `${sy0 - stickEl.offsetHeight / 2}px`;
  stickEl.style.bottom = 'auto';
}
function stickStart(e: PointerEvent, floating: boolean) {
  if (stickId !== -1) return;
  e.preventDefault();
  audioStart();
  stickId = e.pointerId;
  (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
  if (floating) {
    // keep the whole ring on screen and off the screen edges the system owns
    const half = stickEl.offsetWidth / 2 + 4;
    sx0 = clamp(e.clientX, half, innerWidth - half);
    sy0 = clamp(e.clientY, half, innerHeight - half - 10);
    placeStick();
  } else {
    const r = stickEl.getBoundingClientRect();
    sx0 = r.left + r.width / 2; sy0 = r.top + r.height / 2;
  }
  stickEl.classList.add('live');
  moveStick(e);
}
function moveStick(e: PointerEvent) {
  if (e.pointerId !== stickId) return;
  let dx = e.clientX - sx0, dy = e.clientY - sy0;
  let l = Math.hypot(dx, dy);
  // the thumb ran past the rim: drag the ring along so turning back is instant
  if (l > STICK_MAX * 1.6) { const k = (l - STICK_MAX * 1.6) / l; sx0 += dx * k; sy0 += dy * k; placeStick(); dx = e.clientX - sx0; dy = e.clientY - sy0; l = Math.hypot(dx, dy); }
  if (l > STICK_MAX) { dx = (dx / l) * STICK_MAX; dy = (dy / l) * STICK_MAX; }
  knob.style.transform = `translate(${dx}px, ${dy}px)`;
  // small dead zone so a resting thumb doesn't drift
  const k = l < 7 ? 0 : 1;
  stick.x = (dx / STICK_MAX) * k; stick.y = (dy / STICK_MAX) * k;
}
const stickEnd = (e: PointerEvent) => {
  if (e.pointerId !== stickId) return;
  stickId = -1; stick.x = stick.y = 0; knob.style.transform = '';
  stickEl.classList.remove('live');
  stickEl.style.left = ''; stickEl.style.top = ''; stickEl.style.bottom = '';
};
stickEl.addEventListener('pointerdown', (e) => stickStart(e, false));
stickZone.addEventListener('pointerdown', (e) => stickStart(e, true));
for (const el of [stickEl, stickZone]) {
  el.addEventListener('pointermove', moveStick);
  el.addEventListener('pointerup', stickEnd);
  el.addEventListener('pointercancel', stickEnd);
  el.addEventListener('lostpointercapture', stickEnd);
}
const ACTIONS: Record<string, () => void> = {
  attack, roll, fire, potion: drinkPotion, talk: () => (mode === 'dialog' ? advance() : interact()),
  whirl: () => useSkill('whirl'), cry: () => useSkill('cry'), charge: () => useSkill('charge'),
};
// Buttons (touch and the action bar): each finger is its own pointer, so stick + attack + dodge work together.
// A button shows .down while pressed; attack and block act for as long as they are held.
function pressable(b: HTMLElement, down: () => void, up?: () => void) {
  const release = (e: PointerEvent) => {
    if (!b.classList.contains('down')) return;
    if (b.dataset.pid && Number(b.dataset.pid) !== e.pointerId) return;
    b.classList.remove('down'); delete b.dataset.pid;
    up?.();
  };
  b.addEventListener('pointerdown', (e) => {
    if (e.pointerType === 'mouse' && e.button !== 0) return;
    e.preventDefault(); e.stopPropagation();
    try { b.setPointerCapture(e.pointerId); } catch { /* synthetic pointer */ }
    b.classList.add('down'); b.dataset.pid = String(e.pointerId);
    audioStart();
    down();
  });
  for (const ev of ['pointerup', 'pointercancel', 'lostpointercapture'] as const) b.addEventListener(ev, release);
}
for (const blockBtn of [$('blockbtn'), $('blockslot')]) pressable(blockBtn, () => { blockHeld = true; }, () => { blockHeld = false; });
document.querySelectorAll<HTMLButtonElement>('[data-act]').forEach((b) => {
  const act = b.dataset.act!;
  if (act === 'attack') pressable(b, () => { attackHeld = true; attack(); }, () => { attackHeld = false; });
  else pressable(b, () => ACTIONS[act]());
});
// Key caps on the action bar and the dialog follow the player's keys
function paintKeys() {
  document.querySelectorAll<HTMLElement>('#actionbar [data-key]').forEach((el) => {
    const a = el.dataset.key as Action, kbd = el.querySelector('kbd');
    const k = keysOf(a)[0];
    if (kbd) { kbd.textContent = k ? keyShort(k) : '–'; kbd.classList.toggle('none', !k); }
  });
  const dn = document.querySelector('#dnext kbd');
  if (dn) dn.textContent = firstKey('interact') || 'Enter';
  promptKey = '';
}
let promptKey = '';
onKeysChanged(paintKeys);
paintKeys();

// =====================================================================
// HUD, minimap, sky, camera
// =====================================================================
const mm = $('minimap') as HTMLCanvasElement;
const mctx = mm.getContext('2d')!;
// the minimap: scroll over it to see more or less around you; click it for the full map
mm.addEventListener('wheel', (e) => { e.preventDefault(); mapPrefs.mini = Math.max(30, Math.min(160, mapPrefs.mini * Math.pow(1.0015, e.deltaY))); saveMapPrefs(); }, { passive: false });
mm.addEventListener('pointerdown', (e) => e.stopPropagation());
mm.addEventListener('click', (e) => { e.stopPropagation(); audioStart(); if (mode === 'play') openMenu('map'); });
let hudCache = '';
const slotFire = $('slot-fire'), slotFireCd = slotFire.querySelector('.cd') as HTMLElement, slotRoll = $('slot-roll');
const skillCdEls = Object.fromEntries((Object.keys(SKILLS) as SkillId[]).map((id) => [id, [...document.querySelectorAll<HTMLElement>(`[data-act='${id}'] .cd`)]])) as Record<SkillId, HTMLElement[]>;
const touchFire = document.querySelector('.acts [data-act=fire]') as HTMLElement, touchRoll = document.querySelector('.acts [data-act=roll]') as HTMLElement, touchPotion = document.querySelector('.acts [data-act=potion]') as HTMLElement;
const slotPotion = $('slot-potion'), potSlot = $('potslot'), blockSlot = $('blockslot'), slotTalk = $('slot-talk'), zoneEl = $('zone');
/** The name of the area the hero is in, shown above the minimap. */
function zoneName() {
  if (dungeon) return dungeon.def.name;
  return zoneAt(P.x, P.z);
}
function updateHUD(dt: number) {
  const key = [Math.ceil(P.hp), P.maxHp, Math.floor(P.mp), P.maxMp, Math.floor(P.st), P.lvl, P.xp, P.gold, P.potions, P.keys, shards, stage].join(',');
  if (key !== hudCache) {
    hudCache = key;
    ($('hp').firstChild as HTMLElement).style.width = `${(P.hp / P.maxHp) * 100}%`;
    ($('mp').firstChild as HTMLElement).style.width = `${(P.mp / P.maxMp) * 100}%`;
    ($('st').firstChild as HTMLElement).style.width = `${(P.st / P.maxSt) * 100}%`;
    ($('xp').firstChild as HTMLElement).style.width = `${(P.xp / xpNeed(P.lvl)) * 100}%`;
    $('xpt').textContent = `XP ${P.xp} / ${xpNeed(P.lvl)}`;
    $('hpt').textContent = `${Math.ceil(P.hp)} / ${P.maxHp}`;
    $('mpt').textContent = `${Math.floor(P.mp)} / ${P.maxMp}`;
    $('lvl').textContent = String(P.lvl);
    $('gold').textContent = String(P.gold);
    $('pots').textContent = String(P.potions);
    $('keys').textContent = String(P.keys);
    $('keybox').hidden = P.keys === 0;
    $('shards').textContent = `${shards}/2`;
    $('shardbox').hidden = stage < 4 && shards === 0;
    $('potbadge').textContent = String(P.potions);
  }
  // Action bar: cooldowns, costs and counts
  if (HERO_X) kit.hud(warCryT > 0); // each class has its own skills on the same buttons
  else {
  slotFire.classList.toggle('off', P.mp < 12);
  slotFireCd.style.height = `${(P.castCd / 0.55) * 100}%`;
  for (const id of Object.keys(SKILLS) as SkillId[]) {
    const h = `${(skillCd[id] / SKILLS[id].cd) * 100}%`;
    for (const cd of skillCdEls[id]) { cd.style.height = h; cd.parentElement?.classList.toggle('off', P.mp < SKILLS[id].mp); cd.parentElement?.classList.toggle('ready', skillCd[id] <= 0 && P.mp >= SKILLS[id].mp); }
  }
  touchFire.classList.toggle('off', P.mp < 12);
  touchRoll.classList.toggle('off', P.st < 22);
  $('slot-cry').classList.toggle('warcry', warCryT > 0);
  slotRoll.classList.toggle('off', P.st < 22);
  }
  touchPotion.classList.toggle('off', P.potions <= 0);
  slotPotion.classList.toggle('off', P.potions <= 0);
  potSlot.textContent = String(P.potions);
  blockSlot.classList.toggle('active', P.blocking);
  zoneEl.textContent = zoneName();

  // Interaction prompt
  const it = mode === 'play' ? nearestSpot() : null;
  const prompt = $('prompt');
  if (it) {
    prompt.hidden = false;
    const html = `${caps('interact')}<span>${it.label}</span>`;
    if (html !== promptKey) { promptKey = html; prompt.innerHTML = html; }
  } else prompt.hidden = true;
  $('talkbtn').classList.toggle('ready', !!it || mode === 'dialog');
  slotTalk.classList.toggle('active', !!it);

  // Toasts
  toastT -= dt;
  const tEl = $('toast');
  if (toastT <= 0 && toastQueue.length) {
    const [txt, cls] = toastQueue.shift()!;
    if (txt.includes('|')) {
      const [a, b] = txt.split('|');
      tEl.innerHTML = '';
      const sm = document.createElement('small'); sm.textContent = a;
      const bb = document.createElement('b'); bb.textContent = b;
      tEl.append(sm, bb);
    } else tEl.textContent = txt;
    tEl.className = `show ${cls}`;
    toastT = (cls === 'big' || cls === 'boss' || cls === 'secret' || cls === 'level' ? 2.6 : 1.8) * (toastQueue.length ? 0.55 : 1);
  } else if (toastT <= 0) tEl.className = '';

  // Minimap
  drawMap(mctx, mm.width);
  updatePinBeam();

  // Quest compass arrow on screen edge
  const arrow = $('qarrow');
  const qt = questTarget();
  if (qt && mode === 'play') {
    const target = qt;
    const dx = target[0] - P.x, dz = target[1] - P.z;
    const d = Math.hypot(dx, dz);
    if (d > 8) {
      const ang = Math.atan2(dx, dz) - (camYaw + Math.PI);
      arrow.hidden = false;
      arrow.style.setProperty('--qa', `${-ang}rad`);
      $('qdist').textContent = `${Math.round(d)}m`;
    } else arrow.hidden = true;
  } else arrow.hidden = true;
}

// ---------- The maps ----------
// The valley's painted base is made once, after the fonts load; its ink (contours, trees, houses, names) is drawn
// live, so it stays sharp at any zoom. Until the base is ready the map is just marks on soot.
let valleySheet: MapSheet | null = null, hollowSheet: MapSheet | null = null;
const valleyArt = new Image();
valleyArt.decoding = 'async';
valleyArt.onload = () => { if (valleySheet) { valleySheet.img = valleyArt; valleySheet.painted = true; } };
valleyArt.src = `${import.meta.env.BASE_URL}maps/valley${mobile ? '-2k' : ''}.webp`;
const hollowArt = new Image(); // a painted Hollow goes in public/maps/hollow.webp once made (set its src then)
hollowArt.decoding = 'async';
hollowArt.onload = () => { if (hollowSheet) paintHollowSheet(); };
function paintHollowSheet() {
  hollowSheet = paintHollow(mobile ? 800 : 1100, HOLLOW, HOLLOW_TUNNEL.path, HOLLOW_TUNNEL.half, [
    { text: 'Ember Shrine', x: HEART.x, z: HEART.z, kind: 'shrine', dx: 10.5, dy: 0 },
    { text: "Bram's forge", x: SMITH.x, z: SMITH.z, kind: 'forge', dx: -2, dy: 3.9 },
    { text: 'Up to the valley', x: HOLLOW_EXIT.x, z: HOLLOW_EXIT.z + 3, kind: 'exit', dy: -3.2 },
  ], hollowArt.complete && hollowArt.naturalWidth ? hollowArt : undefined);
}
function paintMaps() {
  const big = (t: string, x: number, z: number, size = 30, alpha = 0.72) => ({ text: t, x, z, size, spread: size * 0.3, alpha });
  valleySheet = paintValley(mobile ? 1280 : 1792, [
    big('THE ASHEN PEAKS', -66, -64, 26, 0.75), big('THE ASHEN PEAKS', 66, -64, 26, 0.75),
    big('WESTERN WILDS', -58, -14), big('GOBLIN HILLS', 60, -2),
    big('SLIME MEADOWS', -46, 37), big('EASTERN FIELDS', 58, 70),
  ]);
  addMapProps(valleySheet, propBlocks);
  // the hand-painted valley replaces the drawn one as soon as it has loaded
  if (valleyArt.complete && valleyArt.naturalWidth) { valleySheet.img = valleyArt; valleySheet.painted = true; }
  paintHollowSheet();
}
document.fonts.ready.then(() => setTimeout(paintMaps, 30)).catch(() => setTimeout(paintMaps, 30));

// what the map shows (the layer switches) and the marker you set on it; both kept between visits
const MAP_KEY = 'embervale-map';
const mapPrefs: { layers: Record<'people' | 'foes' | 'loot' | 'places', boolean>; pin: { x: number; z: number; hollow: boolean } | null; mini: number } = (() => {
  const def = { layers: { people: true, foes: true, loot: true, places: true }, pin: null, mini: 76 };
  try { return { ...def, ...JSON.parse(localStorage.getItem(MAP_KEY) || '{}') }; } catch { return def; }
})();
const saveMapPrefs = () => { try { localStorage.setItem(MAP_KEY, JSON.stringify(mapPrefs)); } catch { /* ignore */ } };

type MarkKind = 'npc' | 'foe' | 'boss' | 'chest' | 'cave' | 'hollow' | 'shrine' | 'lore' | 'fountain' | 'seal' | 'pin';
interface MapMark { kind: MarkKind; x: number; z: number; name: string; sub?: string; layer: keyof typeof mapPrefs.layers | 'pin'; color?: string; lit?: boolean; acts?: Array<{ label: string; run: () => void }> }

/** a region's name for any spot in the world (the HUD uses it for where you stand) */
function zoneAt(x: number, z: number) {
  if (inHollow(x, z)) return z > HOLLOW_RIM_Z ? 'The Hollow' : 'The Root Tunnel';
  if (Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 26) return 'Embervale Village';
  if (Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r + 4) return "Warden's Arena";
  if (z < -48) return "Warden's Pass";
  if (Math.abs(z - 20) < 9) return 'Silverrun River';
  if (z < 12) return x < -20 ? 'Western Wilds' : x > 20 ? 'Goblin Hills' : 'Northern Road';
  return x < -20 ? 'Slime Meadows' : x > 20 ? 'Eastern Fields' : 'Southern Road';
}
/** you can travel from the map unless foes are hunting you, or you are underground or fighting the Warden */
function travelBlock() {
  if (dungeon) return 'You cannot travel from underground.';
  if (!B.beaten && B.state !== 'sleep') return 'Not while the Warden is awake.';
  if (enemies.some((e) => e.state !== 'dead' && e.state !== 'wander' && Math.hypot(e.x - P.x, e.z - P.z) < 32)) return 'Foes are hunting you. Get clear first.';
  return '';
}
function mapTravel(s: Shrine) {
  const why = travelBlock();
  if (why) { toast(why); return; }
  closeMenu();
  travelTo(s);
}
function setPin(x: number, z: number) { mapPrefs.pin = { x, z, hollow: inHollow(x, z) }; saveMapPrefs(); sfx.uiTab(); }
function clearPin() { mapPrefs.pin = null; saveMapPrefs(); }

/** Everything the map marks, with a name and a line of detail for the hover card, and what clicking it can do. */
function mapMarks(): MapMark[] {
  const out: MapMark[] = [];
  const hol = inHollow(P.x, P.z);
  const pace = (x: number, z: number) => `${Math.round(Math.hypot(x - P.x, z - P.z))} paces away`;
  const travel = (s: Shrine) => kindled(s) ? [{ label: 'Travel here', run: () => mapTravel(s) }] : [];
  if (!hol) {
    for (const e of entrances) {
      if (e.d.def.secret && !flags.has('secret:boulder')) continue;
      out.push({ kind: 'cave', x: e.x, z: e.z, name: e.d.def.name, sub: `Dungeon · ${pace(e.x, e.z)}`, layer: 'places', color: e.d.def.torch });
    }
    out.push({ kind: 'hollow', x: hollowMouth.x, z: hollowMouth.z, name: 'The Hollow', sub: 'The cavern under the dead Ember Tree, where you wake', layer: 'places', color: '#ff7a32', acts: travel(SHRINES[0]) });
    for (const s of SHRINES) if (s.id !== 'hollow') out.push({ kind: 'shrine', x: s.x, z: s.z, name: `${s.name}`, sub: kindled(s) ? 'Ember shrine · kindled' : 'Ember shrine · not kindled yet. Rest here to link it.', layer: 'places', lit: kindled(s), acts: travel(s) });
    for (const c of chests) if (!c.opened && c.where === 'out') out.push({ kind: 'chest', x: c.x, z: c.z, name: 'Chest', sub: 'Not opened yet', layer: 'loot' });
    for (const l of loreStones) if (flags.has(`secret:lore:${l.i}`)) out.push({ kind: 'lore', x: l.x, z: l.z, name: 'Rune stone', sub: l.text, layer: 'loot' });
    if (flags.has('secret:fountain')) out.push({ kind: 'fountain', x: FOUNTAIN.x, z: FOUNTAIN.z, name: 'Fairy fountain', layer: 'places' });
    if (!flags.has('gate')) out.push({ kind: 'seal', x: GATE.x, z: GATE.z, name: 'Warden Seal', sub: 'Only one who carries both Ember shards may open it', layer: 'places' });
    if (!B.beaten) out.push({ kind: 'boss', x: B.x, z: B.z, name: 'The Stone Warden', sub: 'Guardian of the pass', layer: 'foes' });
    for (const e of enemies) if (e.state !== 'dead') out.push({ kind: e.T.boss ? 'boss' : 'foe', x: e.x, z: e.z, name: e.T.name, sub: e.T.boss ? `Great foe · ${pace(e.x, e.z)}` : pace(e.x, e.z), layer: 'foes' });
  } else {
    out.push({ kind: 'shrine', x: HEART.x, z: HEART.z, name: 'Ember Shrine', sub: 'The heart of the Hollow. Rest here.', layer: 'places', lit: true });
  }
  for (const n of npcs) if (inHollow(n.x, n.z) === hol) out.push({ kind: 'npc', x: n.x, z: n.z, name: n.name, sub: n.shop ? 'Trader · talk to buy and sell' : 'Talk to them', layer: 'people' });
  const pin = mapPrefs.pin;
  if (pin && pin.hollow === hol) out.push({ kind: 'pin', x: pin.x, z: pin.z, name: 'Your marker', sub: pace(pin.x, pin.z), layer: 'pin', acts: [{ label: 'Remove marker', run: clearPin }] });
  return out.filter((k) => k.layer === 'pin' || mapPrefs.layers[k.layer]);
}

/** the full map's camera: zoom 1 shows the whole sheet; while 'anchor' is set the zoom eases about that point */
const bigView = { zoom: 2.2, cx: 0, cz: 0, tz: 2.2, vx: 0, vz: 0, anchor: null as null | { wx: number; wz: number; fx: number; fy: number } };
const MAX_ZOOM = { valley: 7, hollow: 4 };
function sheetNow() { return inHollow(P.x, P.z) ? hollowSheet : valleySheet; }
/** what a map canvas shows */
function mapCam(big: boolean, S: number): { sh: MapSheet; cam: MapCam; zoom: number } | null {
  const sh = sheetNow();
  if (!sh) return null;
  const zoom = big ? bigView.zoom : sh.span / (sh === hollowSheet ? 44 : mapPrefs.mini);
  const span = sh.span / zoom, half = span / 2;
  const lo = (v: number, o: number) => Math.max(o + half, Math.min(o + sh.span - half, v));
  const cx = lo(big ? bigView.cx : P.x, sh.x0), cz = lo(big ? bigView.cz : P.z, sh.z0);
  if (big) { bigView.cx = cx; bigView.cz = cz; }
  return { sh, zoom, cam: { x0: cx - half, z0: cz - half, span, S } };
}

const markGlyph = (g: CanvasRenderingContext2D, k: MapMark, x: number, y: number, u: number, hot: boolean) => {
  const ink = '#2a1f16';
  const s = hot ? 1.4 : 1;
  if (hot) { g.fillStyle = 'rgba(255, 214, 120, 0.35)'; g.beginPath(); g.arc(x, y, 11 * u, 0, Math.PI * 2); g.fill(); }
  g.lineWidth = 1.2 * u; g.strokeStyle = ink;
  const ring = (fill: string, r: number) => { g.fillStyle = fill; g.beginPath(); g.arc(x, y, r * u * s, 0, Math.PI * 2); g.fill(); g.stroke(); };
  switch (k.kind) {
    case 'npc': ring('#e8b923', 2.6); break;
    case 'foe': ring('#b3261e', 2.2); break;
    case 'boss': ring('#e0401e', 4.2); g.strokeStyle = '#ff8c1a'; g.beginPath(); g.arc(x, y, 7.5 * u * s, 0, Math.PI * 2); g.stroke(); break;
    case 'chest': g.fillStyle = '#8a5a2a'; g.strokeStyle = '#f0c060'; g.fillRect(x - 3 * u * s, y - 2.3 * u * s, 6 * u * s, 4.6 * u * s); g.strokeRect(x - 3 * u * s, y - 2.3 * u * s, 6 * u * s, 4.6 * u * s); break;
    case 'lore': g.fillStyle = '#7fe3ff'; g.fillRect(x - 1.8 * u * s, y - 3.4 * u * s, 3.6 * u * s, 6.8 * u * s); g.strokeRect(x - 1.8 * u * s, y - 3.4 * u * s, 3.6 * u * s, 6.8 * u * s); break;
    case 'fountain': ring('#ff9ce6', 3.2); break;
    case 'seal': g.fillStyle = '#ff7a1a'; g.fillRect(x - 6.5 * u * s, y - 1.8 * u * s, 13 * u * s, 3.6 * u * s); g.strokeRect(x - 6.5 * u * s, y - 1.8 * u * s, 13 * u * s, 3.6 * u * s); break;
    case 'cave': case 'hollow': {
      const r = (k.kind === 'hollow' ? 6.5 : 5.5) * u * s;
      g.fillStyle = '#120d09'; g.strokeStyle = k.color ?? '#ff7a32'; g.lineWidth = 1.8 * u;
      g.beginPath(); g.moveTo(x - r, y + r * 0.7); g.lineTo(x - r, y); g.arc(x, y, r, Math.PI, 0); g.lineTo(x + r, y + r * 0.7); g.closePath(); g.fill(); g.stroke();
      break;
    }
    case 'shrine': {
      const r = 5.5 * u * s;
      if (k.lit) { const gl = g.createRadialGradient(x, y, 0, x, y, r * 2.2); gl.addColorStop(0, 'rgba(255, 170, 70, 0.55)'); gl.addColorStop(1, 'rgba(255, 170, 70, 0)'); g.fillStyle = gl; g.beginPath(); g.arc(x, y, r * 2.2, 0, Math.PI * 2); g.fill(); }
      g.fillStyle = k.lit ? '#ffb347' : '#6d655a'; g.strokeStyle = ink;
      g.beginPath(); g.moveTo(x, y - r); g.lineTo(x + r * 0.7, y); g.lineTo(x, y + r); g.lineTo(x - r * 0.7, y); g.closePath(); g.fill(); g.stroke();
      break;
    }
    case 'pin': { // a flag on a pole, gold like the beam you see in the world
      g.strokeStyle = ink; g.lineWidth = 1.6 * u;
      g.beginPath(); g.moveTo(x, y); g.lineTo(x, y - 14 * u * s); g.stroke();
      g.fillStyle = '#ffd27a'; g.beginPath(); g.moveTo(x, y - 14 * u * s); g.lineTo(x + 9 * u * s, y - 11 * u * s); g.lineTo(x, y - 8 * u * s); g.closePath(); g.fill(); g.stroke();
      g.fillStyle = ink; g.beginPath(); g.arc(x, y, 1.6 * u, 0, Math.PI * 2); g.fill();
      break;
    }
  }
};

/** Draws the outdoor map or the current dungeon (only the parts you have seen). big: the full map screen. */
function drawMap(g: CanvasRenderingContext2D, S: number, big = false, hot: MapMark | null = null) {
  g.clearRect(0, 0, S, S);
  const u = S / 300; // one "map pixel": marks keep their size on screen whatever the zoom
  const dot = (x: number, y: number, c: string, r = 1.5) => { g.fillStyle = c; g.fillRect(x - r * u, y - r * u, r * 2 * u, r * 2 * u); };
  let toM: (x: number, z: number) => [number, number];
  if (dungeon) {
    const d = dungeon;
    const cs = (S * 0.86) / Math.max(d.W, d.H);
    const ox = (S - d.W * cs) / 2, oz = (S - d.H * cs) / 2;
    g.fillStyle = '#0a0b12';
    g.fillRect(0, 0, S, S);
    toM = (x, z) => [ox + ((x - d.ox) / TILE) * cs, oz + ((z - d.oz) / TILE) * cs];
    for (const key of d.seen) {
      const [r, c] = key.split(',').map(Number);
      const t = d.rows[r]?.[c];
      if (!t) continue;
      const solid = d.solidAt(c, r);
      if (t === 'D' && solid) g.fillStyle = '#9a6a3a';
      else if (solid) g.fillStyle = '#3a3b48';
      else if (t === '^') g.fillStyle = '#8a4a4a';
      else g.fillStyle = '#b8b4a8';
      g.fillRect(ox + c * cs, oz + r * cs, cs + 0.5, cs + 0.5);
    }
    for (const k of d.keys) if (k.mesh.visible && d.seen.has(`${k.r},${k.c}`)) dot(...toM(...d.toW(k.c, k.r)), '#ffd23f', 3);
    for (const [x, z] of d.exits) dot(...toM(x, z), '#7fe3ff', 3);
    if (d.reward.shard.visible) dot(...toM(d.reward.x, d.reward.z), '#ff8c1a', 3.5);
    for (const e of enemies) if (e.state !== 'dead' && d.seen.has(`${d.cell(e.x, e.z)[1]},${d.cell(e.x, e.z)[0]}`)) dot(...toM(e.x, e.z), '#ff4a3a', e.T.boss ? 3.5 : 2);
  } else {
    const v = mapCam(big, S);
    if (v) {
      const { sh, cam, zoom } = v, W = sh.img.width / sh.span;
      g.fillStyle = sh.paper; g.fillRect(0, 0, S, S);
      g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high';
      g.drawImage(sh.img, (cam.x0 - sh.x0) * W, (cam.z0 - sh.z0) * W, cam.span * W, cam.span * W, 0, 0, S, S);
      drawInk(g, sh, cam, zoom, true);
      toM = (x, z) => [((x - cam.x0) / cam.span) * S, ((z - cam.z0) / cam.span) * S];
    } else {
      g.fillStyle = '#1a140f'; g.fillRect(0, 0, S, S);
      toM = (x, z) => [(x / SIZE + 0.5) * S, (z / SIZE + 0.5) * S];
    }
    const zoom = v?.zoom ?? 1;
    const marks = mapMarks();
    // the small marks first, then places, the marker and whatever the pointer is on last
    const rank = (k: MapMark) => (k === hot ? 9 : k.kind === 'pin' ? 8 : k.layer === 'places' ? 5 : k.kind === 'boss' ? 4 : k.kind === 'npc' ? 3 : 1);
    marks.sort((a, b) => rank(a) - rank(b));
    for (const k of marks) {
      const [x, y] = toM(k.x, k.z);
      if (x < -20 * u || y < -20 * u || x > S + 20 * u || y > S + 20 * u) continue;
      markGlyph(g, k, x, y, u, k === hot);
      if (!big) continue;
      const named = k.layer === 'places' ? !(k.kind === 'shrine' && !k.lit) || zoom > 3 : k.kind === 'npc' ? zoom > 2.6 : false;
      if (named) inkText(g, k.name.toUpperCase(), x, y + (k.kind === 'hollow' ? 13 : k.kind === 'npc' ? 9 : 11) * u, (k.kind === 'npc' ? 7.5 : 8.5) * u, { spread: 1.2 * u });
    }
  }
  const target = questTarget();
  if (target) {
    const [x, y] = toM(target[0], target[1]);
    g.strokeStyle = '#ffd23f';
    g.lineWidth = 2 * u;
    g.beginPath();
    g.arc(x, y, 8 * u + Math.sin(time * 5) * 1.5 * u, 0, Math.PI * 2);
    g.stroke();
  }
  const [px, py] = toM(P.x, P.z);
  const a = u * 1.3;
  g.save();
  g.translate(px, py);
  g.rotate(-P.face + Math.PI);
  g.fillStyle = 'rgba(255, 255, 255, 0.18)'; g.beginPath(); g.moveTo(0, 0); g.arc(0, 0, 22 * a, -Math.PI / 2 - 0.45, -Math.PI / 2 + 0.45); g.closePath(); g.fill(); // where you face
  g.fillStyle = '#ffffff';
  g.strokeStyle = '#000';
  g.lineWidth = 1.2 * u;
  g.beginPath();
  g.moveTo(0, -6 * a); g.lineTo(4 * a, 4 * a); g.lineTo(0, 2 * a); g.lineTo(-4 * a, 4 * a); g.closePath();
  g.fill(); g.stroke();
  g.restore();
  if (!dungeon) { const v = mapCam(big, S); if (v) drawFrame(g, v.cam, { compass: big, scale: big }); }
}

/** The full map screen: smooth zoom (wheel, pinch, buttons, double-click, keys), drag with a glide, hover cards,
 *  click a place for what you can do there, click the ground to set a marker. */
function wireBigMap(c: HTMLCanvasElement, frame: HTMLElement) {
  const g = c.getContext('2d')!;
  const tip = frame.querySelector('.maptip') as HTMLElement, card = frame.querySelector('.mapcard') as HTMLElement, read = frame.querySelector('.mapread') as HTMLElement;
  const zbar = frame.querySelector('.mapzbar i') as HTMLElement | null;
  const maxZ = () => (sheetNow() === hollowSheet ? MAX_ZOOM.hollow : MAX_ZOOM.valley);
  let S = 0;
  const fit = () => { const r = c.getBoundingClientRect(); const n = Math.round(Math.min(2, devicePixelRatio || 1) * r.width); if (n > 0 && n !== c.width) { c.width = c.height = n; } S = c.width; };
  fit();
  // open centred on you
  bigView.cx = P.x; bigView.cz = P.z; bigView.zoom = bigView.tz = Math.min(bigView.tz, maxZ()); bigView.anchor = null; bigView.vx = bigView.vz = 0;
  let hot: MapMark | null = null, dirty = true, lastDraw = 0;
  const world = (clientX: number, clientY: number) => {
    const r = c.getBoundingClientRect(), v = mapCam(true, S);
    const fx = (clientX - r.left) / r.width, fy = (clientY - r.top) / r.height;
    return v ? { fx, fy, wx: v.cam.x0 + fx * v.cam.span, wz: v.cam.z0 + fy * v.cam.span, cam: v.cam } : null;
  };
  const zoomTo = (tz: number, fx = 0.5, fy = 0.5) => {
    const w = mapCam(true, S); if (!w) return;
    bigView.anchor = { wx: w.cam.x0 + fx * w.cam.span, wz: w.cam.z0 + fy * w.cam.span, fx, fy };
    bigView.tz = Math.max(1, Math.min(maxZ(), tz));
    bigView.vx = bigView.vz = 0; dirty = true;
  };
  const flyTo = (x: number, z: number, tz = bigView.tz) => { bigView.anchor = null; bigView.tz = Math.max(1, Math.min(maxZ(), tz)); fly = { x, z }; dirty = true; };
  let fly: { x: number; z: number } | null = null;
  const hit = (clientX: number, clientY: number) => {
    const r = c.getBoundingClientRect(), v = mapCam(true, S); if (!v) return null;
    let best: MapMark | null = null, bd = 16;
    for (const k of mapMarks()) {
      const sx = ((k.x - v.cam.x0) / v.cam.span) * r.width + r.left, sy = ((k.z - v.cam.z0) / v.cam.span) * r.height + r.top - (k.kind === 'pin' ? 10 : 0);
      const dd = Math.hypot(sx - clientX, sy - clientY) - (k.layer === 'places' ? 4 : 0);
      if (dd < bd) { bd = dd; best = k; }
    }
    return best;
  };
  const showCard = (k: MapMark | null, clientX: number, clientY: number, wx = 0, wz = 0) => {
    const r = frame.getBoundingClientRect();
    card.innerHTML = '';
    const h = document.createElement('b'); h.textContent = k ? k.name : zoneAt(wx, wz);
    const p = document.createElement('span'); p.textContent = k ? (k.sub ?? '') : `${Math.round(Math.hypot(wx - P.x, wz - P.z))} paces away`;
    card.append(h, p);
    const acts = k ? [...(k.acts ?? [])] : [];
    if (!k || k.kind !== 'pin') acts.push({ label: k ? 'Set marker here' : 'Set a marker here', run: () => setPin(k ? k.x : wx, k ? k.z : wz) });
    const block = travelBlock();
    for (const a of acts) {
      const b = document.createElement('button'); b.type = 'button'; b.className = 'rbtn'; b.textContent = a.label;
      if (a.label === 'Travel here' && block) { b.disabled = true; b.title = block; }
      b.onclick = (e) => { e.stopPropagation(); a.run(); card.hidden = true; dirty = true; renderSidePin(); };
      card.append(b);
    }
    if (acts.some((a) => a.label === 'Travel here') && block) { const n = document.createElement('small'); n.textContent = block; card.append(n); }
    card.hidden = false;
    const x = Math.min(clientX - r.left + 14, r.width - card.offsetWidth - 8), y = Math.min(clientY - r.top + 14, r.height - card.offsetHeight - 8);
    card.style.left = `${Math.max(8, x)}px`; card.style.top = `${Math.max(8, y)}px`;
    tip.hidden = true;
  };
  const renderSidePin = () => {
    const el = document.getElementById('map-pin'); if (!el) return;
    el.hidden = !mapPrefs.pin;
  };
  // pointers: one drags, two pinch
  const pts = new Map<number, { x: number; y: number }>();
  let drag: null | { x: number; y: number; cx: number; cz: number; moved: number; t: number; lx: number; ly: number; lt: number } = null;
  let pinch: null | { d: number; zoom: number; wx: number; wz: number } = null;
  let clickTimer = 0;
  c.addEventListener('pointerdown', (e) => {
    c.focus({ preventScroll: true });
    pts.set(e.pointerId, { x: e.clientX, y: e.clientY });
    c.setPointerCapture(e.pointerId);
    bigView.anchor = null; fly = null; bigView.vx = bigView.vz = 0; bigView.tz = bigView.zoom;
    if (pts.size === 1) drag = { x: e.clientX, y: e.clientY, cx: bigView.cx, cz: bigView.cz, moved: 0, t: performance.now(), lx: e.clientX, ly: e.clientY, lt: performance.now() };
    else if (pts.size === 2) {
      const [a, b] = [...pts.values()], w = world((a.x + b.x) / 2, (a.y + b.y) / 2);
      if (w) pinch = { d: Math.hypot(a.x - b.x, a.y - b.y), zoom: bigView.zoom, wx: w.wx, wz: w.wz };
      drag = null;
    }
  });
  c.addEventListener('pointermove', (e) => {
    const r = c.getBoundingClientRect();
    if (pts.has(e.pointerId)) pts.set(e.pointerId, { x: e.clientX, y: e.clientY });
    if (pinch && pts.size === 2) {
      const [a, b] = [...pts.values()];
      const z = Math.max(1, Math.min(maxZ(), pinch.zoom * Math.hypot(a.x - b.x, a.y - b.y) / pinch.d));
      const sh = sheetNow(); if (!sh) return;
      const span = sh.span / z, fx = ((a.x + b.x) / 2 - r.left) / r.width, fy = ((a.y + b.y) / 2 - r.top) / r.height;
      bigView.zoom = bigView.tz = z; bigView.cx = pinch.wx - (fx - 0.5) * span; bigView.cz = pinch.wz - (fy - 0.5) * span; dirty = true;
      return;
    }
    if (drag) {
      const v = mapCam(true, S); if (!v) return;
      const k = v.cam.span / r.width, now = performance.now();
      drag.moved = Math.max(drag.moved, Math.hypot(e.clientX - drag.x, e.clientY - drag.y));
      bigView.cx = drag.cx - (e.clientX - drag.x) * k; bigView.cz = drag.cz - (e.clientY - drag.y) * k;
      const dt = Math.max(1, now - drag.lt) / 1000;
      bigView.vx = (-(e.clientX - drag.lx) * k) / dt * 0.6 + bigView.vx * 0.4; bigView.vz = (-(e.clientY - drag.ly) * k) / dt * 0.6 + bigView.vz * 0.4;
      drag.lx = e.clientX; drag.ly = e.clientY; drag.lt = now;
      dirty = true; tip.hidden = true;
      if (drag.moved > 6) { c.style.cursor = 'grabbing'; card.hidden = true; }
      return;
    }
    // hover: a card for the mark under the pointer, and where the pointer is
    const k = hit(e.clientX, e.clientY);
    if (k !== hot) { hot = k; dirty = true; }
    c.style.cursor = k ? 'pointer' : 'grab';
    const w = world(e.clientX, e.clientY);
    if (w) read.textContent = `${zoneAt(w.wx, w.wz)} · ${Math.round(Math.hypot(w.wx - P.x, w.wz - P.z))} paces from you`;
    if (k && card.hidden) {
      tip.innerHTML = ''; const b = document.createElement('b'); b.textContent = k.name; tip.append(b);
      if (k.sub) { const s = document.createElement('span'); s.textContent = k.sub; tip.append(s); }
      tip.hidden = false;
      const fr = frame.getBoundingClientRect();
      tip.style.left = `${Math.min(e.clientX - fr.left + 16, fr.width - tip.offsetWidth - 6)}px`; tip.style.top = `${Math.max(6, e.clientY - fr.top - tip.offsetHeight - 10)}px`;
    } else tip.hidden = true;
  });
  const up = (e: PointerEvent) => {
    pts.delete(e.pointerId);
    if (pts.size < 2) pinch = null;
    if (!drag) return;
    const d = drag; drag = null; c.style.cursor = 'grab';
    if (performance.now() - d.lt > 90) { bigView.vx = bigView.vz = 0; }
    if (d.moved > 6) return;
    bigView.vx = bigView.vz = 0;
    // a click: wait a moment in case it is the first half of a double-click
    const cx = e.clientX, cy = e.clientY;
    clearTimeout(clickTimer);
    clickTimer = window.setTimeout(() => {
      const k = hit(cx, cy), w = world(cx, cy);
      if (k) showCard(k, cx, cy);
      else if (w) { if (!card.hidden) card.hidden = true; else showCard(null, cx, cy, w.wx, w.wz); }
    }, 230);
  };
  c.addEventListener('pointerup', up); c.addEventListener('pointercancel', up);
  c.addEventListener('pointerleave', () => { if (hot) { hot = null; dirty = true; } tip.hidden = true; });
  c.addEventListener('dblclick', (e) => { clearTimeout(clickTimer); const r = c.getBoundingClientRect(); zoomTo(bigView.tz * 2.2, (e.clientX - r.left) / r.width, (e.clientY - r.top) / r.height); });
  c.addEventListener('wheel', (e) => {
    e.preventDefault();
    const r = c.getBoundingClientRect();
    const f = Math.pow(1.0018, -(e.deltaMode === 1 ? e.deltaY * 30 : e.deltaY));
    zoomTo(bigView.tz * f, (e.clientX - r.left) / r.width, (e.clientY - r.top) / r.height);
    card.hidden = true;
  }, { passive: false });
  c.addEventListener('keydown', (e) => {
    const v = mapCam(true, S); if (!v) return;
    const stepM = v.cam.span * 0.15;
    const move: Record<string, [number, number]> = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] };
    if (move[e.code]) { e.preventDefault(); e.stopPropagation(); flyTo(bigView.cx + move[e.code][0] * stepM, bigView.cz + move[e.code][1] * stepM); }
    else if (e.key === '+' || e.key === '=') { e.stopPropagation(); zoomTo(bigView.tz * 1.6); }
    else if (e.key === '-' || e.key === '_') { e.stopPropagation(); zoomTo(bigView.tz / 1.6); }
    else if (e.code === 'KeyC') { e.stopPropagation(); flyTo(P.x, P.z, Math.max(bigView.tz, 3)); }
  });
  frame.querySelectorAll<HTMLButtonElement>('.mapzoom button').forEach((b) => b.onclick = () => {
    card.hidden = true;
    const z = b.dataset.z;
    if (z === 'in') zoomTo(bigView.tz * 1.7);
    else if (z === 'out') zoomTo(bigView.tz / 1.7);
    else if (z === 'me') flyTo(P.x, P.z, Math.max(bigView.tz, 3.5));
    else if (z === 'quest') { const q = questTarget(); if (q) flyTo(q[0], q[1], Math.max(bigView.tz, 3)); else toast('No quest mark right now'); }
    else if (z === 'pin') { const p = mapPrefs.pin; if (p) flyTo(p.x, p.z, Math.max(bigView.tz, 3)); }
    else if (z === 'all') flyTo(bigView.cx, bigView.cz, 1);
  });
  // the animation: ease the zoom about its anchor, fly to a point, glide after a drag; redraw while anything moves
  let last = performance.now();
  const tick = (now: number) => {
    if (!c.isConnected) return;
    const dt = Math.min(0.05, (now - last) / 1000); last = now;
    fit();
    const sh = sheetNow();
    if (sh) {
      const e = 1 - Math.exp(-dt * 11);
      if (Math.abs(bigView.tz - bigView.zoom) > 1e-4) {
        bigView.zoom += (bigView.tz - bigView.zoom) * e;
        if (Math.abs(bigView.tz - bigView.zoom) < 1e-3) bigView.zoom = bigView.tz;
        dirty = true;
      }
      if (bigView.anchor) {
        const a = bigView.anchor, span = sh.span / bigView.zoom;
        bigView.cx = a.wx - (a.fx - 0.5) * span; bigView.cz = a.wz - (a.fy - 0.5) * span;
        if (bigView.zoom === bigView.tz) bigView.anchor = null;
      }
      if (fly) {
        bigView.cx += (fly.x - bigView.cx) * e; bigView.cz += (fly.z - bigView.cz) * e;
        if (Math.hypot(fly.x - bigView.cx, fly.z - bigView.cz) < 0.05) fly = null;
        dirty = true;
      }
      if (!drag && !pinch && (bigView.vx || bigView.vz)) {
        bigView.cx += bigView.vx * dt; bigView.cz += bigView.vz * dt;
        const f = Math.exp(-dt * 4.5); bigView.vx *= f; bigView.vz *= f;
        if (Math.hypot(bigView.vx, bigView.vz) < 0.3) bigView.vx = bigView.vz = 0;
        dirty = true;
      }
      if (zbar) zbar.style.height = `${(Math.log(bigView.zoom) / Math.log(maxZ())) * 100}%`;
    }
    // live marks move and the quest ring breathes: a quiet redraw a few times a second
    if (dirty || now - lastDraw > 120) { drawMap(g, S, true, hot); dirty = false; lastDraw = now; }
    requestAnimationFrame(tick);
  };
  requestAnimationFrame(tick);
}

/** The marker's beam: a tall gold light you can see from across the valley, until you reach it. */
const pinBeam = (() => {
  const grp = new THREE.Group();
  const cv = document.createElement('canvas'); cv.width = 4; cv.height = 128;
  const cg = cv.getContext('2d')!, gr = cg.createLinearGradient(0, 0, 0, 128);
  gr.addColorStop(0, 'rgba(255,255,255,0)'); gr.addColorStop(0.6, 'rgba(255,255,255,0.35)'); gr.addColorStop(1, 'rgba(255,255,255,1)');
  cg.fillStyle = gr; cg.fillRect(0, 0, 4, 128);
  const tex = new THREE.CanvasTexture(cv);
  const mat = new THREE.MeshBasicMaterial({ color: '#ffcf6a', map: tex, transparent: true, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide, fog: false });
  const beam = new THREE.Mesh(new THREE.CylinderGeometry(0.45, 0.45, 60, 16, 1, true), mat);
  beam.position.y = 30;
  const core = new THREE.Mesh(new THREE.CylinderGeometry(0.12, 0.12, 60, 8, 1, true), mat);
  core.position.y = 30;
  const ring = new THREE.Mesh(new THREE.RingGeometry(1.1, 1.5, 40), new THREE.MeshBasicMaterial({ color: '#ffcf6a', transparent: true, opacity: 0.8, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide }));
  ring.rotation.x = -Math.PI / 2; ring.position.y = 0.08;
  grp.add(beam, core, ring); grp.visible = false; grp.renderOrder = 5;
  scene.add(grp);
  return { grp, ring, beam };
})();
function updatePinBeam() {
  const p = mapPrefs.pin;
  const show = !!p && !dungeon && p.hollow === inHollow(P.x, P.z);
  pinBeam.grp.visible = show;
  if (!show || !p) return;
  pinBeam.grp.position.set(p.x, groundY(p.x, p.z), p.z);
  const s = 1 + Math.sin(time * 3) * 0.12;
  pinBeam.ring.scale.set(s, s, s);
  (pinBeam.beam.material as THREE.MeshBasicMaterial).opacity = 0.75 + Math.sin(time * 2) * 0.15;
  if (mode === 'play' && Math.hypot(P.x - p.x, P.z - p.z) < 3.5) { clearPin(); toast('Marker reached'); sfx.uiTab(); }
}

// grim look: a cold, low overcast; a dull ember dusk; a blue-black night
const skyDay = new THREE.Color(HERO_X ? '#7c838b' : '#9fd3f2'), skyDusk = new THREE.Color(HERO_X ? '#9a4a24' : '#f2a36b'), skyNight = new THREE.Color(HERO_X ? '#090e19' : '#0c1330');
const skyTopDay = new THREE.Color(HERO_X ? '#444b56' : '#3a7ed6'), skyTopDusk = new THREE.Color(HERO_X ? '#2a1f2a' : '#5a5aa0');
const tmpC = new THREE.Color(), tmpC2 = new THREE.Color(), tmpV = new THREE.Vector3();
let night = 0;
function updateSky(dt: number) {
  dayT = (dayT + dt / DAY_LEN) % 1;
  const fog = scene.fog as THREE.Fog;
  if (dungeon) {
    const d = dungeon;
    tmpC.set(d.def.fog);
    (scene.background as THREE.Color).copy(tmpC);
    fog.color.copy(tmpC);
    fog.near = 8; fog.far = 46;
    sun.intensity = 0;
    hemi.intensity = HERO_X ? 0.9 : 0.55; // grim look: a cold fill so the stone reads to the screen edges; the torches stay the warm accent
    hemi.color.set(HERO_X ? '#7d88a4' : '#8a96c8');
    if (HERO_X) hemi.groundColor.set('#2a2622');
    villageLight.intensity = 0;
    playerLight.position.set(P.x, P.y + 3.2, P.z);
    playerLight.intensity = HERO_X ? 22 : 26;
    playerLight.distance = HERO_X ? 24 : 18;
    const near = d.torches.slice().sort((a, b) => Math.hypot(a.x - P.x, a.z - P.z) - Math.hypot(b.x - P.x, b.z - P.z));
    torchLights.forEach((l, i) => {
      const t = near[i];
      if (!t) { l.intensity = 0; return; }
      l.position.set(t.x, t.y, t.z);
      l.color.set(d.def.torch);
      if (HERO_X) l.distance = 20;
      l.intensity = (HERO_X ? 26 : 22) + Math.sin(time * 13 + i * 2) * 3 + Math.sin(time * 7.3 + i) * 3;
    });
    for (const t of d.torches) t.flame.scale.setScalar(1 + Math.sin(time * 15 + t.x * 3) * 0.15);
    if (fireLight.intensity > 0) fireLight.intensity = Math.max(0, fireLight.intensity - dt * 200);
    skyDome.visible = false;
    scene.environmentIntensity = HERO_X ? 0.45 : 0.3; // grim look: a wet sheen on the stone
    grade.uniforms.uVig.value = HERO_X ? 0.3 : 0.55;
    return;
  }
  if (inHollow(P.x, P.z) && mode !== 'title') {
    // the Hollow: a warm-black cave; the ember, the braziers and one pale shaft of daylight are the light
    (scene.background as THREE.Color).set('#060508');
    fog.color.set('#0d0b0a'); fog.near = 20; fog.far = 66;
    skyDome.visible = false;
    sun.intensity = 0.35; sun.color.set('#8b9cc0');
    sun.position.set(P.x + 18, P.y + 60, P.z + 12); sun.target.position.set(P.x, P.y, P.z);
    hemi.intensity = 1.25; hemi.color.set('#7a7088'); hemi.groundColor.set('#3a2a20');
    scene.environmentIntensity = 0.3;
    villageLight.intensity = 0;
    playerLight.position.set(P.x, P.y + 3, P.z); playerLight.intensity = 9; playerLight.distance = 16;
    const near = hollow.braziers.slice().sort((a, b) => Math.hypot(a.x - P.x, a.z - P.z) - Math.hypot(b.x - P.x, b.z - P.z));
    torchLights.forEach((l, i) => {
      const t = near[i];
      if (!t || Math.hypot(t.x - P.x, t.z - P.z) > 30) { l.intensity = 0; return; }
      l.position.set(t.x, t.y, t.z); l.color.set('#ff9a4a'); l.distance = 18;
      l.intensity = 22 + Math.sin(time * 13 + i * 2) * 2 + Math.sin(time * 7.3 + i) * 2;
    });
    grade.uniforms.uVig.value = 0.45;
    world.setNight(0, fog.color); // (no stars down here)
    if (fireLight.intensity > 0) fireLight.intensity = Math.max(0, fireLight.intensity - dt * 200);
    return;
  }
  skyDome.visible = true;
  grade.uniforms.uVig.value = 0.38;
  fog.near = mode === 'intro' ? (HERO_X ? 90 : 150) : HERO_X ? 24 : 55; // grim look: the fog sits close and heavy
  fog.far = mode === 'intro' ? (HERO_X ? 330 : 460) : HERO_X ? 112 : 185;
  for (const l of torchLights) l.intensity = 0;
  let elev: number;
  if (dayT < 0.7) elev = Math.sin((dayT / 0.7) * Math.PI);
  else elev = -Math.sin(((dayT - 0.7) / 0.3) * Math.PI);
  const day = THREE.MathUtils.smoothstep(elev, -0.15, 0.2);
  night = 1 - day;
  const dusk = Math.max(0, 1 - Math.abs(elev) * 4) * 0.8;
  tmpC.copy(skyNight).lerp(skyDay, day).lerp(skyDusk, dusk * day + dusk * 0.3 * night);
  (scene.background as THREE.Color).copy(tmpC);
  scene.fog!.color.copy(tmpC);
  skyMat.uniforms.horizon.value.copy(tmpC);
  skyMat.uniforms.top.value.set(HERO_X ? '#04060c' : '#06091c').lerp(skyTopDay, day).lerp(skyTopDusk, dusk * 0.4);
  scene.environmentIntensity = 0.18 + 0.4 * day;
  const ang = dayT < 0.7 ? (dayT / 0.7) * Math.PI : ((dayT - 0.7) / 0.3) * Math.PI;
  const dir = new THREE.Vector3(Math.cos(ang), Math.max(0.25, Math.abs(Math.sin(ang))), 0.45).normalize();
  sun.position.set(P.x + dir.x * 70, P.y + dir.y * 70, P.z + dir.z * 70);
  skyMat.uniforms.sunDir.value.set(dir.x * (day > 0.3 ? 1 : -1), dir.y, dir.z);
  skyMat.uniforms.sunColor.value.set(day > 0.3 ? (dusk > 0.3 ? '#ffb070' : '#fff2d0') : '#c8d8ff').multiplyScalar(day > 0.3 ? 1 : 0.35);
  sun.target.position.set(P.x, P.y, P.z);
  if (HERO_X) {
    // noon: a flat, readable overcast. dusk: a low rust-orange sun, long shadows, plum-dark shade, a rust fog.
    // night: a cold blue moon and blue-black fog; the lantern and window pools are the only warm light.
    const ember = (1 - THREE.MathUtils.smoothstep(elev, 0.08, 0.5)) * THREE.MathUtils.smoothstep(elev, -0.2, 0.02) * (dayT > 0.35 ? 1 : 0.45);
    // at dusk the sun swings round to the west so the long shadows rake across the screen and the square stays in the light
    const lowDir = tmpV.set(Math.cos(ang), Math.max(0.34, Math.abs(Math.sin(ang))), 0.5 - ember * 0.42).normalize();
    sun.position.set(P.x + lowDir.x * 70, P.y + lowDir.y * 70, P.z + lowDir.z * 70);
    tmpC.copy(skyNight).lerp(skyDay, day).lerp(skyDusk, ember * 0.9);
    (scene.background as THREE.Color).copy(tmpC);
    fog.color.copy(tmpC);
    skyMat.uniforms.horizon.value.copy(tmpC);
    skyMat.uniforms.top.value.set('#04060c').lerp(skyTopDay, day).lerp(skyTopDusk, ember * 0.8);
    skyMat.uniforms.sunColor.value.set(day > 0.3 ? (ember > 0.3 ? '#ff7a3a' : '#cfc8ba') : '#8fa3cc').multiplyScalar(day > 0.3 ? (ember > 0.3 ? 1.1 : 0.4) : 0.25);
    sun.intensity = 0.75 + 1.45 * day + ember * 2.4;
    sun.color.set('#7d93cc').lerp(tmpC2.set('#e6dccb'), day).lerp(tmpC2.set('#ff5a1e'), ember * 0.92);
    hemi.intensity = 0.62 + 0.4 * day - ember * 0.42;
    hemi.color.set('#2c3c66').lerp(tmpC2.set('#a9b3c2'), day).lerp(tmpC2.set('#5a4652'), ember * 0.85);
    hemi.groundColor.set('#151820').lerp(tmpC2.set('#3b352e'), day).lerp(tmpC2.set('#3a2a22'), ember);
    scene.environmentIntensity = 0.16 + 0.38 * day - ember * 0.12;
    playerLight.distance = 18;
  } else {
  sun.intensity = 0.3 + 2.4 * day;
  sun.color.set(day > 0.5 ? (dusk > 0.3 ? '#ffc890' : '#fff1d6') : '#9db4ff');
  hemi.intensity = 0.25 + 0.4 * day;
  hemi.color.set(day > 0.5 ? '#d6ecff' : '#4a5a8a');
  }
  villageLight.intensity = HERO_X ? night * 28 : night * 80; // grim look: the lamp pools carry the village at night
  playerLight.position.set(P.x, P.y + 3, P.z);
  playerLight.intensity = mode === 'title' ? 0 : HERO_X ? 3.5 + night * 9 : night * 10; // grim look: a faint pool of light keeps the dark hero off the dark ground
  world.setNight(night, fog.color);
  if (fireLight.intensity > 0) fireLight.intensity = Math.max(0, fireLight.intensity - dt * 200);
}

// The storm leans on the sky updateSky just set: a lower, darker overcast, a weaker sun, wet glossy ground,
// and for a blink at each strike the whole valley lit cold white.
const stormGrey = new THREE.Color('#2a2f37'), stormTop = new THREE.Color('#0a0c11'), flashSky = new THREE.Color('#9aa8c8'), flashHemi = new THREE.Color('#d0dcff');
let stormSaid = false;
function updateStorm(dt: number) {
  const outside = !dungeon && mode !== 'title' && mode !== 'intro' && !inHollow(P.x, P.z);
  const s = storm.update(dt, { x: P.x, z: P.z, outside });
  const w = outside ? storm.level : 0;
  weatherSfx.rain(w);
  world.setWet(w);
  if (!outside) return;
  const fog = scene.fog as THREE.Fog, bg = scene.background as THREE.Color;
  if (w > 0.01) {
    fog.color.lerp(stormGrey, w * 0.55);
    fog.near *= 1 - w * 0.35; fog.far *= 1 - w * 0.3;
    skyMat.uniforms.top.value.lerp(stormTop, w * 0.7);
    sun.intensity *= 1 - w * 0.62;
    hemi.intensity *= 1 - w * 0.12;
    scene.environmentIntensity += w * 0.18; // the wet sheen catches the sky
    villageLight.intensity *= 1 + w * 0.5; // the lamps matter more in the gloom
  }
  const f = storm.flash;
  if (f > 0.01) {
    fog.color.lerp(flashSky, f * 0.6);
    hemi.intensity += f * 2.4;
    hemi.color.lerp(flashHemi, f * 0.75);
    skyMat.uniforms.top.value.lerp(flashSky, f * 0.5);
  }
  bg.copy(fog.color);
  skyMat.uniforms.horizon.value.copy(fog.color);
  if (w > 0.35 && !stormSaid) { stormSaid = true; if (mode === 'play') toast('A storm rolls over the valley'); }
  if (w < 0.15 && stormSaid) { stormSaid = false; if (mode === 'play') toast('The storm passes'); }
  if (!s) return;
  weatherSfx.thunder(s.dist);
  if (s.dist < 30) shake = Math.max(shake, 0.5 * (1 - s.dist / 30));
  // the bolt scorches the ground where it lands, and burns whatever stands there
  sparks.burst(s.x, s.y + 0.3, s.z, '#d8e4ff', 36, 9, 0.14, 0.55, -9, 4);
  dust.ring(s.x, s.y + 0.2, s.z, '#6d7078', 22, 6, 0.3, 0.6);
  if (s.near) {
    let hit = 0;
    for (const e of enemies) {
      if (e.state === 'dead' || Math.hypot(e.x - s.x, e.z - s.z) > 2.8) continue;
      damageEnemy(e, e.T.boss ? 120 : Math.round(30 + e.T.hp * 0.4), true, s.x, s.z, 10);
      hit++;
    }
    if (hit && mode === 'play') floatText('Struck by lightning!', s.x, s.y + 3, s.z, 'crit');
  }
}

const camPos = new THREE.Vector3(0, 30, 120);
let talkCam = 0;
function updateCamera(dt: number) {
  if (cine.cam) {
    // film mode (?debug only): the camera is placed from outside, frame by frame
    const c = cine.cam;
    camera.position.set(c.pos[0], c.pos[1], c.pos[2]);
    camPos.copy(camera.position);
    if (camera.fov !== c.fov) { camera.fov = c.fov; camera.updateProjectionMatrix(); }
    camera.lookAt(c.look[0], c.look[1], c.look[2]);
    if (c.focus) cineLens(c.focus, c.ap ?? 0.00022);
    return;
  }
  // camera turn keys (the arrows walk now; the middle mouse button or touch drag turn it too)
  const camL = mode === 'play' && isDown('camLeft', keys), camR = mode === 'play' && isDown('camRight', keys);
  if (camL || camR) tut.looked += dt * 2.2;
  if (camL) camYaw += dt * 2.2 * camSens;
  if (camR) camYaw -= dt * 2.2 * camSens;
  if (mode === 'title') {
    // Close-up of the hero, framed to the right of the menu
    const hy = worldGroundY(SHOW.x, SHOW.z);
    const a = hero.root.rotation.y + 0.2 + Math.sin(time * 0.2) * 0.08;
    const wide = camera.aspect > 1.1;
    const dist = wide ? 4.4 : 6.4;
    camPos.set(SHOW.x + Math.sin(a) * dist, hy + (wide ? 1.65 : 1.5), SHOW.z + Math.cos(a) * dist);
    camera.position.copy(camPos);
    const fx = SHOW.x - camPos.x, fz = SHOW.z - camPos.z, fl = Math.hypot(fx, fz);
    const off = wide ? 1.2 : 0;
    camera.lookAt(SHOW.x - (-fz / fl) * off, hy + (wide ? 1.3 : 0.1), SHOW.z - (fx / fl) * off);
    return;
  }
  if (mode === 'intro') {
    introT += Math.min(dt, 0.05); // frame time, so a slow first frame (shaders compiling) does not eat the shot
    const t = Math.min(1, introT / INTRO_LEN);
    const k = t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
    const end = new THREE.Vector3(
      P.x + Math.sin(camYaw) * Math.cos(camPitch) * camDist,
      P.y + 1.6 + Math.sin(camPitch) * camDist,
      P.z + Math.cos(camYaw) * Math.cos(camPitch) * camDist,
    );
    if (introKind === 'reveal') {
      // from behind the hero, crane up and out over the valley, hold, and come back down
      const w = THREE.MathUtils.smoothstep(t, 0, 0.38) * (1 - THREE.MathUtils.smoothstep(t, 0.72, 1));
      const fx = Math.sin(P.face), fz = Math.cos(P.face);
      const wide = new THREE.Vector3(P.x - fx * 7 + fz * 6, P.y + 24, P.z - fz * 7 - fx * 6);
      const pos = end.clone().lerp(wide, w);
      camPos.copy(pos); camera.position.copy(pos);
      const look = new THREE.Vector3(P.x, P.y + 1.6, P.z).lerp(new THREE.Vector3(P.x + fx * 70, 0, P.z + fz * 70), w);
      camera.lookAt(look);
      if (introT >= INTRO_LEN) endIntro();
      return;
    }
    const cave = inHollow(P.x, P.z);
    const start = cave ? new THREE.Vector3(HEART.x + 9, 15, HEART.z + 13) : new THREE.Vector3(P.x + 45, 70, P.z + 75);
    const pos = start.lerp(end, k);
    pos.y += Math.sin(k * Math.PI) * (cave ? 2 : 12);
    camPos.copy(pos);
    camera.position.copy(pos);
    const look = (cave ? new THREE.Vector3(HEART.x, 2.4, HEART.z) : new THREE.Vector3(0, 0, 10)).lerp(new THREE.Vector3(P.x, P.y + 1.6, P.z), k);
    camera.lookAt(look);
    if (introT >= INTRO_LEN) endIntro();
    return;
  }
  const bossFight = !B.beaten && B.state !== 'sleep';
  const hol = !dungeon && inHollow(P.x, P.z);
  const dist = dungeon ? Math.min(camDist, 13) + (bossBar.hidden ? 0 : 2) : hol ? Math.min(camDist, 12) : camDist + (bossFight ? 4 : 0);
  // Dungeons keep a fairly high camera, but walls now push it in (below), so it can sit lower than before.
  const pitch = dungeon ? Math.max(camPitch, 0.7) : hol ? Math.max(camPitch, P.z > HOLLOW_RIM_Z ? 0.8 : 1.0) : camPitch;
  // Look a little ahead of where the hero is going, so you see what's coming
  const pvx = dt > 0 ? (P.x - camLead.px) / dt : 0, pvz = dt > 0 ? (P.z - camLead.pz) / dt : 0;
  camLead.px = P.x; camLead.pz = P.z;
  const fast = Math.hypot(pvx, pvz) < 30; // ignore teleports
  camLead.x += ((fast ? pvx : 0) * 0.22 - camLead.x) * Math.min(1, dt * 2.5);
  camLead.z += ((fast ? pvz : 0) * 0.22 - camLead.z) * Math.min(1, dt * 2.5);
  // In a talk the camera leans in and frames the hero and whoever is speaking
  talkCam += ((mode === 'dialog' && talkingTo && !dungeon ? 1 : 0) - talkCam) * Math.min(1, dt * 3);
  const midX = talkingTo ? (talkingTo.x - P.x) * 0.5 : 0, midZ = talkingTo ? (talkingTo.z - P.z) * 0.5 : 0;
  const tx = P.x + camLead.x + midX * talkCam, ty = P.y + 1.3 + 0.3 * talkCam, tz = P.z + camLead.z + midZ * talkCam;
  const tDist = dist * (1 - 0.42 * talkCam), tPitch = pitch - 0.22 * talkCam * (hol ? 0.5 : 1);
  const want = new THREE.Vector3(
    tx + Math.sin(camYaw) * Math.cos(tPitch) * tDist,
    ty + Math.sin(tPitch) * tDist,
    tz + Math.cos(camYaw) * Math.cos(tPitch) * tDist,
  );
  if (hol && P.z > HOLLOW_RIM_Z) {
    // keep the camera inside the cavern walls
    const dx = want.x - HOLLOW.x, dz = want.z - HOLLOW.z, d = Math.hypot(dx, dz), lim = HOLLOW.r + 1.5;
    if (d > lim) { want.x = HOLLOW.x + (dx / d) * lim; want.z = HOLLOW.z + (dz / d) * lim; }
  }
  if (!dungeon) {
    // Pull the camera in if a hill or mountain is between it and the hero
    for (let i = 1; i <= 12; i++) {
      const k = i / 12;
      const sx = tx + (want.x - tx) * k, sy = ty + (want.y - ty) * k, sz = tz + (want.z - tz) * k;
      if (groundY(sx, sz) > sy - 0.6) {
        const kk = Math.max(0.25, (i - 1) / 12);
        want.set(tx + (want.x - tx) * kk, ty + (want.y - ty) * kk + 1.2, tz + (want.z - tz) * kk);
        break;
      }
    }
  }
  if (dungeon) {
    // Pull the camera in front of any wall between it and the hero (dungeon walls are 3.2 high).
    const WALL_TOP = 3.4;
    for (let i = 1; i <= 16; i++) {
      const k = i / 16;
      const sx = tx + (want.x - tx) * k, sy = ty + (want.y - ty) * k, sz = tz + (want.z - tz) * k;
      if (sy < WALL_TOP && !walkable(sx, sz)) {
        const kk = Math.max(0.2, (i - 1.5) / 16);
        want.set(tx + (want.x - tx) * kk, Math.max(ty + (want.y - ty) * kk, ty + 1.2), tz + (want.z - tz) * kk);
        break;
      }
    }
  }
  want.y = Math.max(want.y, groundY(want.x, want.z) + 1);
  camPos.lerp(want, 1 - Math.exp(-dt * 10));
  camera.position.copy(camPos);
  if (shake > 0) {
    camera.position.x += rand(-1, 1) * shake * 0.35;
    camera.position.y += rand(-1, 1) * shake * 0.35;
    shake = Math.max(0, shake - dt * 1.8);
  }
  camera.lookAt(tx, ty, tz);
  // trees between the camera and the hero (or a boss) go see-through
  seeHero.set(tx, ty - 0.4, tz);
  world.setSeeThrough(seeHero, camera.position);
}
const seeHero = new THREE.Vector3();
const camLead = { x: 0, z: 0, px: 0, pz: 0 };


// =====================================================================
// Online: other players, party panel, shared party boss
// =====================================================================
const zoneId = () => (dungeon ? (dungeon.def.depth ? 'depths' : `dungeon:${dungeon.def.id}`) : 'world');
/** In a party, inside the party's dungeon: the boss is shared. */
const partyBossHere = () => !!online.party && zoneId() === `dungeon:${online.party.dungeon}`;

type Ghost = { m: Model; k: Knight | undefined; tag: HTMLElement; x: number; z: number; face: number; tx: number; tz: number; tf: number; anim: string; seen: number };
const ghosts = new Map<string, Ghost>();
let onlineT = 0, lastPX = 0, lastPZ = 0;
function updateOnline(realDt: number) {
  if (!online.signedIn) { for (const [n, g] of ghosts) { scene.remove(g.m.root); g.tag.remove(); ghosts.delete(n); } return; }
  onlineT += realDt;
  const playing = mode === 'play' || mode === 'menu' || mode === 'shop' || mode === 'dialog';
  if (onlineT > 0.33 && playing) {
    const moved = Math.hypot(P.x - lastPX, P.z - lastPZ) / onlineT;
    lastPX = P.x; lastPZ = P.z; onlineT = 0;
    void netTick({
      zone: zoneId(), x: P.x, z: P.z, face: P.face, hp: Math.round(P.hp), maxHp: P.maxHp,
      anim: P.state === 'dead' ? 'dead' : P.state === 'attack' ? 'attack' : moved > 0.8 ? 'walk' : 'idle',
      tier: Math.max(0, heroTier), level: P.lvl,
    }).then(syncPartyBoss);
  }
  // other players: smooth movement toward their last reported spot
  const now = performance.now();
  for (const o of online.others) {
    let g = ghosts.get(o.name);
    if (!g) {
      const m = knightModel(o.mate ? 'hero' : 'guard', 0.9);
      scene.add(m.root);
      const tag = document.createElement('div');
      tag.className = 'nametag player';
      floatLayer.append(tag);
      g = { m, k: m.anim, tag, x: o.x, z: o.z, face: o.face, tx: o.x, tz: o.z, tf: o.face, anim: '', seen: now };
      ghosts.set(o.name, g);
    }
    g.tx = o.x; g.tz = o.z; g.tf = o.face; g.seen = now;
    g.tag.innerHTML = `<b>${o.name}</b><span>${o.isBot ? 'Bot · ' : ''}LV ${o.level}${o.mate ? ' · Party' : ''}</span><i style="width:${Math.max(0, (o.hp / o.maxHp) * 100)}%"></i>`;
    if (o.anim !== g.anim) {
      g.anim = o.anim;
      if (g.k) {
        if (o.anim === 'attack') g.k.play('Slash', { restart: true, once: true, speed: 2.6, fade: 0.06 });
        else g.k.play(o.anim === 'walk' ? 'Run' : 'Idle', { fade: 0.2 });
      }
    }
  }
  for (const [n, g] of ghosts) {
    if (now - g.seen > 2500) { scene.remove(g.m.root); g.tag.remove(); ghosts.delete(n); continue; }
    const k = 1 - Math.exp(-realDt * 8);
    g.x += (g.tx - g.x) * k; g.z += (g.tz - g.z) * k;
    g.face = angLerp(g.face, g.tf, k);
    const y = groundY(g.x, g.z);
    g.m.root.position.set(g.x, y, g.z);
    g.m.root.rotation.y = g.face;
    g.k?.update(realDt);
    const [sx, sy, vis] = project(g.x, y + 2.5, g.z);
    g.tag.style.display = vis && playing ? 'block' : 'none';
    g.tag.style.transform = `translate(${sx}px, ${sy}px) translate(-50%, -100%)`;
  }
  renderPartyHud();
}
async function netTick(s: Parameters<typeof tick>[0]) { await tick(s); }

/** Keep the local boss in step with the party's shared health bar. */
function syncPartyBoss() {
  const p = online.party;
  if (!p || !partyBossHere()) return;
  const boss = enemies.find((e) => e.T.boss && e.state !== 'dead');
  if (!boss) return;
  if (p.bossMax > 0) {
    const left = Math.max(0, p.bossMax - p.bossDamage);
    if (!boss.partyMax) { boss.partyMax = p.bossMax; boss.hp = left; }
    else boss.hp = Math.min(boss.hp, left);
  }
  if (p.status === 'won' || (p.bossMax > 0 && boss.hp <= 0)) {
    toast('Your party defeated the boss!', 'big');
    killEnemy(boss);
  }
}

const partyEl = $('party');
let partyHtml = '';
function renderPartyHud() {
  const p = online.party;
  const html = !p || mode === 'title' ? '' : `
    <div class="phead">Party <b>${p.code}</b></div>
    ${p.members.map((m) => `<div class="pm ${m.online ? '' : 'off'}"><span>${m.name}${m.isBot ? ' <small>bot</small>' : ''}</span><i><b style="width:${Math.max(0, (m.hp / Math.max(1, m.maxHp)) * 100)}%"></b></i></div>`).join('')}
    ${p.bossMax > 0 ? `<div class="pboss ${p.status}"><span>${p.status === 'won' ? 'Boss defeated!' : 'Shared boss'}</span><i><b style="width:${Math.max(0, (1 - p.bossDamage / p.bossMax) * 100)}%"></b></i></div>` : ''}`;
  if (html !== partyHtml) { partyHtml = html; partyEl.innerHTML = html; partyEl.hidden = !html; }
}

/** Menu tab: account and party. */
function renderOnlineTab(body: HTMLElement) {
  if (!online.signedIn) {
    body.innerHTML = `
    <div class="cols">
      <section>
        <div class="label">Account</div>
        <div class="offline"><span class="tag dim">Offline</span><p>You are playing on this device only.</p></div>
        <p class="hint">To sign in, open Settings, choose Save and quit to title, then choose Play online. Your game is saved first.</p>
      </section>
      <section>
        <div class="label">What you get</div>
        <ul class="tips"><li>Your save follows you to any phone or computer.</li><li>You see other players in the valley.</li><li>A party fights the same boss together.</li></ul>
      </section>
    </div>`;
    return;
  }
  const p = online.party;
  const where = (z: string) => !z ? 'In a menu' : z === 'world' ? 'In the valley' : (DUNGEONS.find((d) => `dungeon:${d.id}` === z)?.name ?? z.replace('dungeon:', ''));
  body.innerHTML = `
    <div class="cols">
      <section>
        <div class="label">Account</div>
        <div class="setting"><span>Signed in as <b>${online.name}</b></span><button id="o-out" class="rbtn">Sign out</button></div>
        <p class="hint">Your game saves to the cloud while you are signed in.</p>
        ${p ? '' : `
        <div class="label">Join a party</div>
        <div class="setting"><input id="o-code" class="tin" placeholder="Party code" aria-label="Party code" maxlength="8" autocapitalize="characters" autocomplete="off" spellcheck="false"><button id="o-join" class="rbtn">Join</button></div>
        <p class="formmsg" id="o-msg" role="status">${online.error}</p>
        <p class="hint">Ask a friend for their party code and type it here.</p>
        <div class="label">Or start one</div>
        <p class="hint">A party fights the boss of the Mossy Crypt together. You get a code to share.</p>
        <div class="setting-btns"><button id="o-make" class="rbtn primary">Start a party</button></div>`}
        ${p ? `<p class="formmsg" id="o-msg" role="status">${online.error}</p>` : ''}
      </section>
      ${p ? `
      <section>
        <div class="label">Your party <b class="count">${p.members.length}</b></div>
        <div class="pcodebox"><span class="tag">Code</span><b class="pcode">${p.code}</b><p>Give this code to friends. Everyone in the party hits the same boss in ${DUNGEONS.find((d) => d.id === p.dungeon)?.name ?? p.dungeon}.</p></div>
        <ul class="plist">${p.members.map((m) => `<li class="${m.online ? '' : 'off'}"><b>${m.name}${m.isBot ? ' <small>bot</small>' : ''}</b><span>${m.online ? where(m.zone) : 'Away'}</span><div class="meter hpm" style="--cuts:5"><i style="width:${Math.max(0, Math.min(100, (m.hp / Math.max(1, m.maxHp)) * 100))}%"></i></div><em>${m.hp} / ${m.maxHp}</em></li>`).join('')}</ul>
        ${p.log.length ? `<div class="label">Party log</div><div class="plog">${p.log.map((l) => `<div>${l}</div>`).join('')}</div>` : ''}
        <div class="setting-btns"><button id="o-leave" class="rbtn danger">Leave party</button></div>
      </section>` : ''}
    </div>`;
  const msg = (t: string) => { const el = document.getElementById('o-msg'); if (el) el.textContent = /fetch|network|unreachable/i.test(t) ? 'Could not reach the server. Check your connection and try again.' : t; };
  $('o-out').onclick = () => { signOut(); renderMenu(); };
  const mk = document.getElementById('o-make');
  if (mk) mk.onclick = () => createParty('crypt').then(() => renderMenu()).catch((e) => msg(e.message));
  const jn = document.getElementById('o-join');
  const join = () => {
    const code = ($('o-code') as HTMLInputElement).value.trim();
    if (!code) { msg('Type the party code first.'); $('o-code').focus(); return; }
    joinParty(code).then(() => renderMenu()).catch((e) => msg(e.message));
  };
  if (jn) { jn.onclick = join; $('o-code').onkeydown = (e) => { if (e.key === 'Enter') join(); }; }
  const lv = document.getElementById('o-leave');
  if (lv) lv.onclick = () => leaveParty().then(() => renderMenu()).catch((e) => msg(e.message));
}

/** Title screen: sign in / sign up panel. */
function showAccountPanel() {
  const box = $('title-menu');
  box.innerHTML = `
    <div class="acct">
      <div class="acct-title">Play online</div>
      <p class="acct-note">Your save follows you to any device, and you can fight in a party. New here? Pick a name and a password, then choose Create account.</p>
      <label class="field"><span>Player name</span><input id="a-name" class="tin" maxlength="16" autocomplete="username" autocapitalize="off" spellcheck="false" value="${online.name}"></label>
      <label class="field"><span>Password <small>6 characters or more</small></span><input id="a-pass" class="tin" type="password" autocomplete="current-password"></label>
      <p class="formmsg" id="a-msg" role="status"></p>
      <button id="a-in" class="primary"><span>Sign in</span></button>
      <button id="a-up"><span>Create account</span></button>
      <button id="a-back"><span>Back</span></button>
    </div>`;
  const msg = (t: string, wait = false) => { const el = $('a-msg'); el.textContent = t; el.classList.toggle('wait', wait); };
  const go = (fn: typeof signIn) => async () => {
    const n = ($('a-name') as HTMLInputElement).value.trim(), pw = ($('a-pass') as HTMLInputElement).value;
    // Say what is missing before asking the server.
    if (!n) { msg('Type a player name first.'); $('a-name').focus(); return; }
    if (pw.length < 6) { msg('The password needs 6 characters or more.'); $('a-pass').focus(); return; }
    msg('Connecting…', true);
    try {
      await fn(n, pw);
      await pullCloudSave();
      sfx.level();
      showTitle();
    } catch (e) {
      const m = (e as Error).message;
      msg(/fetch|network|unreachable/i.test(m) ? 'Could not reach the server. Check your connection and try again.' : m);
    }
  };
  $('a-in').onclick = go(signIn);
  $('a-up').onclick = go(signUp);
  $('a-back').onclick = showTitle;
  $('a-pass').onkeydown = (e) => { if (e.key === 'Enter') $('a-in').click(); };
}
/** After signing in: the cloud save wins if there is one; otherwise upload this device's save. */
async function pullCloudSave() {
  const me = await fetchMe();
  if (me.save && typeof me.save === 'object') {
    try { localStorage.setItem(SAVE_KEY, JSON.stringify(me.save)); } catch { /* ignore */ }
  } else {
    const local = loadSave();
    if (local) cloudSave(local, true);
  }
}

// =====================================================================
// Bot autopilot (?bot): an agent plays with the same controls a player has.
// It farms a field until it's strong enough, walks to the Mossy Crypt, finds
// the key, opens the door and fights the boss with its party.
// =====================================================================
const BOT = new URLSearchParams(location.search);
const botOn = BOT.has('bot');
type BotPhase = 'boot' | 'farm' | 'travel' | 'dungeon' | 'done' | 'dead';
const bot = { phase: 'boot' as BotPhase, note: '', t: 0, stuckT: 0, lastX: 0, lastZ: 0, sideT: 0, sideX: 0, sideZ: 0, log: [] as string[], won: false, deaths: 0, kills: 0 };
const botLog = (s: string) => { bot.note = s; bot.log.push(`${Math.round(playTime)}s ${s}`); if (bot.log.length > 60) bot.log.shift(); };
const botTargetLvl = Number(BOT.get('lvl') ?? 3);
/** 'crypt': train, then clear the Mossy Crypt with the party. 'level': just train up to the target level. */
const botGoal = BOT.get('goal') === 'level' ? 'level' : 'crypt';
let botBooting = false;

async function botBoot() {
  if (botBooting) return;
  botBooting = true;
  useToken(BOT.get('token') ?? '', BOT.get('name') ?? '');
  try { localStorage.clear(); } catch { /* ignore */ }
  // continue the account's own hero from its cloud save
  let s: Record<string, unknown> | null = null;
  try { s = (await fetchMe()).save; } catch { /* offline: new hero */ }
  if (s && typeof s === 'object') {
    startGame(s);
    botLog(`Continuing my hero (level ${P.lvl})`);
  } else {
    startGame(null);
    endIntro();
    botLog('Started a new hero');
  }
  tut.step = 99;
  bot.phase = 'farm';
}

/** Where to train: harder fields as the hero gets stronger, moving on when a field is cleared out. */
let botZone: Zone | null = null;
function botField() {
  const pool = P.lvl < 4 ? [zones[0], zones[1]]   // slimes and wolves
    : P.lvl < 7 ? [zones[2], zones[3], zones[4]]   // brigands and wolves, across the river
    : [zones[5], zones[6], zones[3]];              // giant spiders
  const alive = (z: Zone) => enemies.filter((e) => e.zone === z && e.state !== 'dead').length;
  if (!botZone || !pool.includes(botZone) || alive(botZone) < 2) {
    const pick = [...pool].sort((a, b) => alive(b) - alive(a) || Math.hypot(a.x - P.x, a.z - P.z) - Math.hypot(b.x - P.x, b.z - P.z))[0];
    if (pick !== botZone) botZone = pick;
  }
  return botZone;
}
// ---- outdoor navigation grid: water, steep hills, trees and rocks are blocked ----
const NAV = 2, NAV_N = 108;
let navBlocked: Uint8Array | null = null;
const navCell = (v: number) => Math.max(0, Math.min(NAV_N - 1, Math.floor((v + 108) / NAV)));
const navPos = (i: number) => -108 + (i + 0.5) * NAV;
function navGrid() {
  if (navBlocked) return navBlocked;
  navBlocked = new Uint8Array(NAV_N * NAV_N);
  const probe = { x: 0, z: 0 };
  for (let r = 0; r < NAV_N; r++) for (let c = 0; c < NAV_N; c++) {
    const x = navPos(c), z = navPos(r);
    let bad = !worldWalkable(x, z);
    if (!bad) { probe.x = x; probe.z = z; worldCollide(probe, 0.7); bad = Math.hypot(probe.x - x, probe.z - z) > 0.4; }
    navBlocked[r * NAV_N + c] = bad ? 1 : 0;
  }
  return navBlocked;
}
/** A* over the outdoor grid. */
function navRoute(fx: number, fz: number, tx: number, tz: number): Array<[number, number]> | null {
  const g = navGrid();
  const start = navCell(fz) * NAV_N + navCell(fx);
  let goal = navCell(tz) * NAV_N + navCell(tx);
  if (g[goal]) { // target inside a tree or hill: use the nearest open cell
    let best = -1, bd = Infinity;
    for (let dr = -4; dr <= 4; dr++) for (let dc = -4; dc <= 4; dc++) {
      const r = Math.floor(goal / NAV_N) + dr, c = (goal % NAV_N) + dc;
      if (r < 0 || c < 0 || r >= NAV_N || c >= NAV_N || g[r * NAV_N + c]) continue;
      const d = dr * dr + dc * dc;
      if (d < bd) { bd = d; best = r * NAV_N + c; }
    }
    if (best < 0) return null;
    goal = best;
  }
  const h = (k: number) => Math.hypot((k % NAV_N) - (goal % NAV_N), Math.floor(k / NAV_N) - Math.floor(goal / NAV_N));
  const gs = new Map<number, number>([[start, 0]]);
  const prev = new Map<number, number>();
  const open: Array<[number, number]> = [[h(start), start]];
  const closed = new Set<number>();
  let found = false;
  while (open.length && closed.size < 9000) {
    let bi = 0;
    for (let k = 1; k < open.length; k++) if (open[k][0] < open[bi][0]) bi = k;
    const [, cur] = open.splice(bi, 1)[0];
    if (cur === goal) { found = true; break; }
    if (closed.has(cur)) continue;
    closed.add(cur);
    const cr = Math.floor(cur / NAV_N), cc = cur % NAV_N;
    for (let dr = -1; dr <= 1; dr++) for (let dc = -1; dc <= 1; dc++) {
      if (!dr && !dc) continue;
      const nr = cr + dr, nc = cc + dc;
      if (nr < 0 || nc < 0 || nr >= NAV_N || nc >= NAV_N) continue;
      const nk = nr * NAV_N + nc;
      if (g[nk] && nk !== start) continue;
      if (dr && dc && (g[cr * NAV_N + nc] || g[nr * NAV_N + cc])) continue; // no corner cutting
      const ng = gs.get(cur)! + (dr && dc ? 1.414 : 1);
      if (ng < (gs.get(nk) ?? Infinity)) { gs.set(nk, ng); prev.set(nk, cur); open.push([ng + h(nk), nk]); }
    }
  }
  if (!found) return null;
  const path: Array<[number, number]> = [];
  for (let k: number | undefined = goal; k !== undefined; k = prev.get(k)) path.unshift([navPos(k % NAV_N), navPos(Math.floor(k / NAV_N))]);
  return path;
}
let navPath: Array<[number, number]> | null = null, navGoal = '', navT = 0;
/** Walk anywhere outdoors along a real route (bridges, around hills and trees). */
function botTravel(x: number, z: number, dt: number) {
  const key = `${Math.round(x / 4)},${Math.round(z / 4)}`;
  navT -= dt;
  if (key !== navGoal || navT <= 0 || !navPath) { navGoal = key; navT = 3; navPath = navRoute(P.x, P.z, x, z); }
  if (!navPath || navPath.length < 2) { botWalk(x, z, dt); return; }
  while (navPath.length > 1 && Math.hypot(navPath[0][0] - P.x, navPath[0][1] - P.z) < 1.6) navPath.shift();
  const [wx, wz] = navPath[Math.min(1, navPath.length - 1)];
  botWalk(wx, wz, dt);
}
/** Wear anything better than what's on, and sell off junk when the bag fills up. */
let botGearT = 0;
function botGear(dt: number) {
  botGearT += dt;
  if (botGearT < 2) return;
  botGearT = 0;
  for (const it of [...bag]) {
    if (score(it) > score(gear[it.slot])) { equip(it); botLog(`Equipped ${it.name}`); }
  }
  if (bag.length >= BAG_MAX - 3) salvage(bag.filter((i) => score(i) <= score(gear[i.slot])));
}

/** Walk toward a point, sidestepping when stuck on something. */
function botWalk(x: number, z: number, dt: number) {
  attackTarget = null;
  if (bot.sideT > 0) { bot.sideT -= dt; moveTarget = { x: bot.sideX, z: bot.sideZ }; return; }
  moveTarget = { x, z };
  bot.stuckT += dt;
  if (bot.stuckT > 1.5) {
    const moved = Math.hypot(P.x - bot.lastX, P.z - bot.lastZ);
    bot.lastX = P.x; bot.lastZ = P.z; bot.stuckT = 0;
    if (moved < 0.8) {
      const a = Math.atan2(x - P.x, z - P.z) + (Math.random() < 0.5 ? 1.6 : -1.6);
      bot.sideX = P.x + Math.sin(a) * 4; bot.sideZ = P.z + Math.cos(a) * 4; bot.sideT = 1.2;
    }
  }
}

/** Fight the closest monster within `range`; returns false if there is none. */
function botFight(range: number, dt: number, near?: (e: Enemy) => boolean): boolean {
  let best: Enemy | null = null, bd = range;
  for (const e of enemies) {
    if (e.state === 'dead' || (near && !near(e))) continue;
    const d = Math.hypot(e.x - P.x, e.z - P.z);
    if (d < bd) { bd = d; best = e; }
  }
  if (!best) return false;
  const reach = best.T.boss ? 3.0 : 2.2;
  if (bd > reach) {
    if (dungeon) botPathTo(best.x, best.z, false, dt); else if (bd > 5) botTravel(best.x, best.z, dt); else botWalk(best.x, best.z, dt);
    if (best.T.boss && bd < 12 && bd > 5 && P.mp >= 12) { P.face = Math.atan2(best.x - P.x, best.z - P.z); fire(); }
    return true;
  }
  moveTarget = null; attackTarget = null;
  P.face = Math.atan2(best.x - P.x, best.z - P.z);
  const crowd = enemies.filter((e) => e.state !== 'dead' && Math.hypot(e.x - P.x, e.z - P.z) < 3.2).length;
  if (crowd >= 2 || best.T.boss) useSkill('whirl');
  if (best.T.boss) useSkill('cry');
  // dodge out of a boss wind-up, otherwise keep swinging
  if (best.T.boss && best.state === 'windup' && best.t > best.T.windup * 0.55) roll();
  else attack();
  return true;
}

// ---- dungeon pathfinding on the map grid ----
function botPassable(c: number, r: number, doorsOpen: boolean): number {
  const d = dungeon!;
  if (r < 0 || c < 0 || r >= d.H || c >= d.W) return 0;
  const ch = d.rows[r][c];
  if (ch === '#' || ch === 'X') return 0;
  if (ch === 'D' && !d.open.has(`${r},${c}`)) return doorsOpen ? 2 : 0;
  return ch === '^' ? 8 : 1;
}
/** Cheapest route over the grid (Dijkstra). */
function botRoute(from: [number, number], to: [number, number], doorsOpen: boolean): Array<[number, number]> | null {
  const d = dungeon!;
  const key = (c: number, r: number) => r * d.W + c;
  const dist = new Map<number, number>([[key(...from), 0]]);
  const prev = new Map<number, number>();
  const open: Array<[number, number, number]> = [[0, ...from]];
  while (open.length) {
    open.sort((a, b) => a[0] - b[0]);
    const [g, c, r] = open.shift()!;
    if (c === to[0] && r === to[1]) break;
    if (g > (dist.get(key(c, r)) ?? Infinity)) continue;
    for (const [dc, dr] of [[1, 0], [-1, 0], [0, 1], [0, -1]]) {
      const nc = c + dc, nr = r + dr;
      const cost = botPassable(nc, nr, doorsOpen);
      if (!cost) continue;
      const ng = g + cost;
      if (ng < (dist.get(key(nc, nr)) ?? Infinity)) { dist.set(key(nc, nr), ng); prev.set(key(nc, nr), key(c, r)); open.push([ng, nc, nr]); }
    }
  }
  const end = key(...to);
  if (!dist.has(end)) return null;
  const path: Array<[number, number]> = [];
  for (let k: number | undefined = end; k !== undefined; k = prev.get(k)) path.unshift([k % d.W, Math.floor(k / d.W)]);
  return path;
}
function botPathTo(x: number, z: number, doorsOpen: boolean, dt: number) {
  const d = dungeon!;
  const route = botRoute(d.cell(P.x, P.z), d.cell(x, z), doorsOpen);
  if (!route || route.length <= 2) { botWalk(x, z, dt); return; }
  const [c, r] = route[Math.min(2, route.length - 1)];
  const [wx, wz] = d.toW(c, r);
  botWalk(wx, wz, dt);
}

function botDungeon(dt: number) {
  const d = dungeon!;
  if (botFight(9, dt)) return;
  const bossDead = flags.has(`boss:${d.def.id}`);
  if (bossDead || (online.party?.status === 'won')) {
    if (!bot.won) { bot.won = true; botLog('The boss is down! Dungeon cleared.'); }
    bot.phase = 'done';
    moveTarget = null;
    return;
  }
  const [bx, bz] = d.boss;
  const me = d.cell(P.x, P.z), goal = d.cell(bx, bz);
  const route = botRoute(me, goal, true);
  if (!route) { botLog('No way to the boss?'); return; }
  const door = route.find(([c, r]) => d.rows[r][c] === 'D' && !d.open.has(`${r},${c}`));
  if (!door) { botPathTo(bx, bz, false, dt); return; }
  if (P.keys > 0) {
    const [dx, dz] = d.toW(door[0], door[1]);
    if (Math.hypot(dx - P.x, dz - P.z) < 3.0) { moveTarget = null; interact(); botLog('Unlocked the door with a key'); }
    else botPathTo(dx, dz, true, dt);
    return;
  }
  // need a key: go to the closest one we can reach
  const keysLeft = d.keys.filter((k) => k.mesh.visible).map((k) => ({ k, route: botRoute(me, [k.c, k.r], false) })).filter((x) => x.route);
  keysLeft.sort((a, b) => a.route!.length - b.route!.length);
  if (keysLeft.length) {
    const [kx, kz] = d.toW(keysLeft[0].k.c, keysLeft[0].k.r);
    if (bot.note !== 'Going for the key') botLog('Going for the key');
    botPathTo(kx, kz, false, dt);
  } else botLog('Stuck: no key in reach');
}

function botThink(dt: number) {
  if (!botOn) return;
  bot.t += dt;
  if (bot.phase === 'boot') { if (heroReady) void botBoot(); return; }
  if (mode === 'dead') {
    bot.deaths++;
    botLog('Fell in battle. Getting back up.');
    ($('b-rise') as HTMLButtonElement | null)?.click();
    bot.phase = 'farm';
    return;
  }
  if (mode === 'dialog') { advance(); return; }
  if (mode === 'shop') { closeShop(); return; }
  if (mode === 'menu') { closeMenu(); return; }
  if (mode !== 'play' || bot.phase === 'done') return;
  if (P.hp < P.maxHp * 0.35 && P.potions > 0) drinkPotion();
  botGear(dt);
  if (botGoal === 'level' && P.lvl >= botTargetLvl) {
    bot.phase = 'done'; botLog(`Reached level ${P.lvl}!`); save(); cloudSave(saveData(), true);
    moveTarget = null;
    return;
  }
  if (dungeon) { bot.phase = 'dungeon'; botDungeon(dt); return; }
  const crypt = entrances.find((e) => e.d.def.id === 'crypt')!;
  if (P.lvl < botTargetLvl) {
    if (bot.phase !== 'farm') { bot.phase = 'farm'; }
    const field = botField();
    const where = field === zones[0] || field === zones[1] ? 'the fields' : field === zones[5] || field === zones[6] ? 'the spider woods' : 'the brigand camps';
    if (bot.note !== `Training at ${where} (level ${P.lvl})` && !bot.note.startsWith('Equipped')) botLog(`Training at ${where} (level ${P.lvl})`);
    const nearField = Math.hypot(P.x - field.x, P.z - field.z) < field.r + 8;
    if (!(nearField && botFight(14, dt, (e) => Math.hypot(e.x - field.x, e.z - field.z) < field.r + 6))) {
      if (botFight(4, dt)) return; // defend yourself on the way
      botTravel(field.x, field.z, dt);
    }
    return;
  }
  if (botGoal === 'level') return;
  if (bot.phase !== 'travel') { bot.phase = 'travel'; botLog(`Level ${P.lvl}. Heading to the Mossy Crypt`); }
  const [ex, ez] = front(crypt, 2.4);
  if (botFight(5, dt)) return;
  if (Math.hypot(ex - P.x, ez - P.z) < 2.6) {
    moveTarget = null;
    // go in together: wait at the door until every online party member is here (or already inside)
    const party = online.party;
    if (party) {
      const mates = party.members.filter((m) => m.online && m.name !== online.name);
      const ready = mates.filter((m) => m.zone === `dungeon:${party.dungeon}` || online.others.some((o) => o.name === m.name && Math.hypot(o.x - ex, o.z - ez) < 10));
      if (ready.length < mates.length) {
        const msg = `Waiting for the party at the crypt (${ready.length + 1}/${mates.length + 1} here)`;
        if (bot.note !== msg) botLog(msg);
        return;
      }
    }
    enterDungeon(crypt);
    botLog('Entered the Mossy Crypt');
  } else botWalk(ex, ez, dt);
}
if (botOn) {
  Object.defineProperty(window, 'botState', { value: bot });
  Object.defineProperty(window, 'botView', { get: () => ({
    phase: bot.phase, note: bot.note, lvl: P.lvl, xp: P.xp, hp: Math.round(P.hp), maxHp: P.maxHp, keys: P.keys, potions: P.potions, zone: zoneId(),
    party: online.party, won: bot.won, deaths: bot.deaths, kills: bot.kills, x: Math.round(P.x), z: Math.round(P.z), playTime: Math.round(playTime),
    boss: enemies.filter((e) => e.T.boss).map((e) => ({ name: e.T.name, hp: Math.round(e.hp), max: e.partyMax ?? e.T.hp, state: e.state })),
  }) });
}

// =====================================================================
// Main loop
// =====================================================================
/** Film mode for making videos (?debug only): frames are stepped by hand and the camera is scripted. */
/** film mode (?debug only). `ui`: a gameplay shot, so loot and markers stay visible */
const cine: { manual: boolean; ui: boolean; cam: { pos: number[]; look: number[]; fov: number; focus?: number; ap?: number } | null } = { manual: false, ui: false, cam: null };
let last = performance.now();
let saveT = 0, stepT = 0;
function loop(now: number) {
  const realDt = Math.min(0.05, (now - last) / 1000);
  last = now;
  time += realDt;
  let dt = realDt;
  if (freeze > 0) { freeze -= realDt; dt = realDt * 0.05; }

  world.update(time);
  $('letterbox').hidden = mode !== 'intro';
  if (mode === 'title') updateShowcase(realDt);
  if (mode === 'intro') animateHero(realDt);
  if (mode !== 'title') {
    updateTutorial(realDt);
    updateBeam(realDt);
    updateTags();
    if (mode === 'play' || mode === 'dead' || mode === 'victory') {
      updateClickControl();
      updatePlayer(dt);
      updateLock(dt);
      updateSkills(dt);
      for (let i = enemies.length - 1; i >= 0; i--) if (enemies[i]) updateEnemy(enemies[i], dt);
      updateShots(dt);
      if (dungeon) updateDungeon(dt); else { updateBoss(dt); updatePlaces(dt); }
      updateDrops(dt);
      if (mode === 'play') playTime += dt;
      // Footsteps
      stepT += dt * P.speed;
      if (stepT > 2.2 && P.state === 'idle') { stepT = 0; sfx.step(); }
      // Fireballs
      for (let i = fireballs.length - 1; i >= 0; i--) {
        const f = fireballs[i];
        f.x += f.vx * dt; f.z += f.vz * dt; f.life -= dt;
        f.mesh.position.set(f.x, f.y, f.z);
        f.mesh.scale.setScalar(1 + Math.sin(time * 40) * 0.15);
        fireLight.position.set(f.x, f.y, f.z);
        fireLight.intensity = Math.max(fireLight.intensity, 30);
        sparks.burst(f.x, f.y, f.z, '#ff8c1a', 3, 1, 0.14, 0.35, 0, 0.5);
        let boom = f.life <= 0 || groundY(f.x, f.z) > f.y - 0.2 || (dungeon !== null && !walkable(f.x, f.z));
        if (!dungeon && !flags.has('secret:boulder') && Math.hypot(f.x - boulderPos.x, f.z - boulderPos.z) < 2.8) boom = true;
        for (const e of enemies) if (e.state !== 'dead' && Math.hypot(e.x - f.x, e.z - f.z) < e.T.r + 0.5) boom = true;
        if (!B.beaten && B.state !== 'sleep' && Math.hypot(B.x - f.x, B.z - f.z) < 2.4) boom = true;
        if (boom) { explode(f); fireballs.splice(i, 1); }
      }
      // Respawn monsters
      if (!dungeon) for (const z of zones) {
        const count = enemies.filter((e) => e.zone === z && e.state !== 'dead').length;
        if (z.types[0] === 'malgrath' && stage >= 11) continue; // the story ended him for good
        if (count < z.max) { z.timer += dt; if (z.timer > (z.respawn ?? 9)) { z.timer = 0; spawn(z); } }
      }
      saveT += dt;
      if (saveT > 8 && mode === 'play') { saveT = 0; save(); }
    }
    if (mode !== 'play') lockMark.style.display = 'none';
    if (!dungeon) updateNPCs(dt);
    if (mode === 'dialog') updateDialog(realDt);
    updateHUD(realDt);
  }
  updateSky(realDt);
  updateStorm(realDt);
  updateHollow();
  updateArenaFog(realDt);
  updateLostGold();
  updateProps(realDt);
  setMusic(mode === 'title' ? 'adventure' : !bossBar.hidden ? 'boss' : dungeon ? 'dungeon' : night > 0.6 || inHollow(P.x, P.z) ? 'night' : 'adventure');
  musicTick();
  updateVfx(realDt);
  sparks.update(realDt);
  dust.update(realDt);
  updateCamera(realDt);
  updateOnline(realDt);
  botThink(realDt);

  // Floating numbers
  for (let i = floats.length - 1; i >= 0; i--) {
    const f = floats[i];
    f.t += realDt;
    const [x, y, vis] = project(f.x, f.y + f.t * 1.3, f.z);
    f.el.style.transform = `translate(${x}px, ${y}px) translate(-50%, -50%) scale(${f.t < 0.1 ? 1.4 - f.t * 4 : 1})`;
    f.el.style.opacity = vis ? String(Math.max(0, 1 - Math.max(0, f.t - 0.5) * 2.5)) : '0';
    if (f.t > 0.9) { f.el.remove(); floats.splice(i, 1); }
  }
  skyDome.position.copy(camera.position);
  if (mode === 'play' && !botOn && !cine.manual) autoGfx(realDt);
  if (cine.manual && !cine.ui) {
    // film mode: hide what only a player needs (quest markers, loot on the ground, attack warnings)
    for (const n of npcs) n.mark.visible = false;
    beam.visible = false;
    for (const d of drops) d.mesh.visible = false;
    for (const e of enemies) if (e.tg) e.tg.mark.g.visible = false;
  }
  if (!botOn) { if (composer) composer.render(realDt); else renderer.render(scene, camera); }
  if (!cine.manual) requestAnimationFrame(loop);
}

if (!botOn) showTitle();
dressWorld();
requestAnimationFrame(loop);
addEventListener('beforeunload', save);
document.addEventListener('visibilitychange', () => { if (document.hidden) save(); });

// Test hook: only active when the page address has ?debug
if (new URLSearchParams(location.search).has('debug')) {
  Object.assign(window, {
    game: {
      /** Engine Lab test: draw one frame into memory and return a few pixels (works where screenshots can't see WebGPU) */
      async probe() {
        const rt = engine === 'webgl' ? new THREE.WebGLRenderTarget(320, 200) : new THREE.RenderTarget(320, 200, { type: THREE.UnsignedByteType });
        const r = renderer as unknown as { setRenderTarget(t: unknown): void; renderAsync?(s: THREE.Scene, c: THREE.Camera): Promise<void>; readRenderTargetPixelsAsync?(t: unknown, x: number, y: number, w: number, h: number): Promise<Uint8Array> };
        r.setRenderTarget(rt);
        renderer.render(scene, camera);
        if (engine === 'webgpu') await new Promise((ok) => setTimeout(ok, 50));
        let buf: Uint8Array;
        if (engine === 'webgpu' && r.readRenderTargetPixelsAsync) buf = await r.readRenderTargetPixelsAsync(rt, 0, 0, 320, 200);
        else { buf = new Uint8Array(320 * 200 * 4); renderer.readRenderTargetPixels(rt as unknown as THREE.WebGLRenderTarget, 0, 0, 320, 200, buf); }
        r.setRenderTarget(null); rt.dispose();
        const at = (u: number, v: number) => { const i = (Math.floor(v * 199) * 320 + Math.floor(u * 319)) * 4; return [buf[i], buf[i + 1], buf[i + 2], buf[i + 3]]; };
        let lit = 0; for (let i = 0; i < buf.length; i += 4) if (buf[i] + buf[i + 1] + buf[i + 2] > 30) lit++;
        return { engine, litPct: Math.round((lit / (320 * 200)) * 100), center: at(0.5, 0.5), sky: at(0.5, 0.97), low: at(0.5, 0.1), pixels: Array.from(buf) };
      },
      P, B, enemies, npcs, engine, setStage, startGame, chests, SHRINES, restAtShrine, flaskMax, get lostGold() { return lostGold; }, arenaFog, entrances, dungeons, flags, enterDungeon, exitDungeon,
      spawnAt, aiReady, beastReady, toast, floatText,
      openMenu, closeMenu, renderMenu, showDeath, victory, showHowTo, showTitle, online, setHeroView: (v: 'bag' | 'stats') => { heroView = v; }, pick: (id: string | null) => { selItem = id; },
      cine, paintMaps, bigView, get mapSheets() { return [valleySheet, hollowSheet]; }, step: (ms: number) => loop(last + ms), groundY, applyFlags, bossStart, walkTo: (x: number, z: number) => { moveTarget = { x, z }; }, setCam: (yaw: number, pitch?: number, dist?: number) => { camYaw = yaw; if (pitch !== undefined) camPitch = pitch; if (dist !== undefined) camDist = dist; },
      /** game.picture('chunky' | 'crisp' | 'sharp') sets the Picture setting; game.picture() reports the chunky-pixel fit. */
      picture: (p?: Picture) => { if (p) setPicture(p); const b = renderer.getDrawingBufferSize(new THREE.Vector2()); return { picture, on: PIXEL_LOOK, gfx, ...(PIXEL_LOOK ? pictureFit() : {}), pr: renderer.getPixelRatio(), buf: [b.x, b.y], samples: composer?.renderTarget1.samples ?? 0 }; }, setGrade: (vig: number, sat: number) => { grade.uniforms.uVig.value = vig; grade.uniforms.uSat.value = sat; }, setBloom: (v: number) => { bloom.strength = v; }, setTier: (t: number, quiet = false) => setHeroTier(t, !quiet), tierCanvases,attack, roll, fire, sparks, scene,
      toggleLock, get lockOn() { return lockOn; }, felledBanner,
      get mode() { return mode; }, get dungeon() { return dungeon; }, get shards() { return shards; }, set shards(v: number) { shards = v; },
      GATE, boulderPos, FOUNTAIN, loreStones, hurtPlayer, walkable, camPos, get playTime() { return playTime; }, get kills() { return kills; },
      kit, vfxStats, clearVfx, setHeroClass, classAsset, CLASSES, CLASS_IDS, GRIP_TUNE, MOVE_TIMING, newGame, get heroClass() { return heroClass; }, get reaperBody() { return reaperBody; }, get freeze() { return freeze; }, get shake() { return shake; },
      drops, bag, gear, heroGear, GEAR_TUNE, setSwordGlow, useSkill, enterDepths, depthsEnt, front, heroK, get heroTier() { return heroTier; }, dropItem, makeItem, equip, project, killEnemy, damageEnemy, get G() { return G; }, get depthBest() { return depthBest; },
      openShop, closeShop, buffs, SHOPS, talkTo, atk, renderer, advance, hitSecrets, get secretTotal() { return SECRET_TOTAL; }, secretCount, LORE, saveData, save, interact, spots, drinkPotion, BAG_MAX, TYPES, zones, gainXp, xpNeed, armorCut, sellPrice, itemPrice, navRoute, setDay: (v: number) => { dayT = v; }, storm, get boulderPosV() { return boulderPos; }, get FOUNTAINV() { return FOUNTAIN; }, QUESTS, get attackTarget() { return attackTarget; }, get moveTarget() { return moveTarget; }, get warCryT() { return warCryT; }, get camera() { return camera; },
    },
  });
}
