import './style.css';
import * as THREE from 'three';
import { ARENA, SIZE, VILLAGE, buildWorld, collide, groundY, walkable } from './world';
import { chest, goblin, humanoid, knight, marker, slime, tint, warden, wolf, type Model } from './models';
import { Particles, audioStart, isMuted, musicTick, setMusic, sfx, toggleMute } from './fx';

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
const renderer = new THREE.WebGLRenderer({ canvas, antialias: !mobile, powerPreference: 'high-performance' });
renderer.setPixelRatio(Math.min(devicePixelRatio, mobile ? 1.5 : 2));
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = THREE.PCFSoftShadowMap;
renderer.toneMapping = THREE.ACESFilmicToneMapping;
renderer.toneMappingExposure = 1.05;

const scene = new THREE.Scene();
scene.fog = new THREE.Fog('#9fd3f2', 55, 185);
scene.background = new THREE.Color('#9fd3f2');
const camera = new THREE.PerspectiveCamera(55, 1, 0.1, 700);
function resize() {
  renderer.setSize(innerWidth, innerHeight, false);
  camera.aspect = innerWidth / innerHeight;
  camera.fov = camera.aspect < 0.8 ? 70 : 55;
  camera.updateProjectionMatrix();
}
addEventListener('resize', resize);
resize();

const hemi = new THREE.HemisphereLight('#d6ecff', '#4a6a3a', 1);
const sun = new THREE.DirectionalLight('#fff1d6', 2.4);
sun.castShadow = true;
sun.shadow.mapSize.set(mobile ? 1024 : 2048, mobile ? 1024 : 2048);
Object.assign(sun.shadow.camera, { left: -32, right: 32, top: 32, bottom: -32, near: 1, far: 160 });
sun.shadow.bias = -0.0004;
sun.shadow.normalBias = 0.04;
const villageLight = new THREE.PointLight('#ffb35c', 0, 45, 1.2);
villageLight.position.set(VILLAGE.x, 5, VILLAGE.z);
const bossLight = new THREE.PointLight('#ff6a00', 0, 22, 1.5);
const fireLight = new THREE.PointLight('#ff7a1a', 0, 14, 1.5);
scene.add(hemi, sun, sun.target, villageLight, bossLight, fireLight);

const world = buildWorld(scene);
const sparks = new Particles(scene, 900, true);
const dust = new Particles(scene, 500, false);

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
const SPAWN = { x: 0, z: 88 };
const P = {
  x: SPAWN.x, z: SPAWN.z, y: 0, face: Math.PI,
  hp: 100, maxHp: 100, mp: 50, maxMp: 50, st: 100, maxSt: 100,
  lvl: 1, xp: 0, gold: 0, potions: 3, baseAtk: 12, sword: 0,
  state: 'idle' as PState, t: 0, combo: 0, queued: false, lastAttack: -10, hitDone: false,
  iframes: 0, rollX: 0, rollZ: 0, castCd: 0, stDelay: 0, phase: 0, speed: 0, kbx: 0, kbz: 0,
};
const atk = () => P.baseAtk + SWORDS[P.sword].atk;
const xpNeed = (l: number) => Math.floor(60 * Math.pow(1.45, l - 1));

const hero = knight();
hero.parts.armR.rotation.order = 'YXZ';
scene.add(hero.root);
const trailMat = new THREE.MeshBasicMaterial({ color: '#cfefff', transparent: true, opacity: 0, side: THREE.DoubleSide, blending: THREE.AdditiveBlending, depthWrite: false });
const trail = new THREE.Mesh(new THREE.RingGeometry(0.8, 2.3, 20, 1, 0.37, 2.4).rotateX(Math.PI / 2), trailMat);
trail.position.y = 1.15;
hero.root.add(trail);

function setSwordGlow() {
  const blade = (hero.parts.blade as THREE.Mesh).material as THREE.MeshStandardMaterial;
  const g = SWORDS[P.sword].glow;
  blade.userData.baseEmissive = new THREE.Color(g);
  blade.userData.baseIntensity = g === '#000000' ? 0 : 1.6;
  blade.emissive.set(g);
  blade.emissiveIntensity = blade.userData.baseIntensity;
  trailMat.color.set(g === '#000000' ? '#cfefff' : g);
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
interface EType { name: string; hp: number; dmg: number; speed: number; range: number; windup: number; cd: number; xp: number; gold: number; r: number; aggro: number; lunge: number; make: () => Model }
const TYPES: Record<string, EType> = {
  slime: { name: 'Slime', hp: 30, dmg: 8, speed: 2.6, range: 1.5, windup: 0.6, cd: 1.3, xp: 12, gold: 4, r: 0.65, aggro: 10, lunge: 8, make: () => slime() },
  wolf: { name: 'Grey Wolf', hp: 44, dmg: 11, speed: 5.4, range: 2.0, windup: 0.45, cd: 1.1, xp: 18, gold: 7, r: 0.6, aggro: 14, lunge: 12, make: wolf },
  goblin: { name: 'Goblin', hp: 66, dmg: 16, speed: 3.5, range: 2.0, windup: 0.7, cd: 1.4, xp: 28, gold: 14, r: 0.55, aggro: 12, lunge: 0, make: goblin },
};
interface Zone { x: number; z: number; r: number; types: string[]; max: number; timer: number }
const zones: Zone[] = [
  { x: -34, z: 46, r: 16, types: ['slime', 'slime', 'wolf'], max: 5, timer: 0 },
  { x: 34, z: 48, r: 16, types: ['slime', 'wolf', 'slime'], max: 5, timer: 0 },
  { x: -32, z: -14, r: 16, types: ['goblin', 'wolf'], max: 5, timer: 0 },
  { x: 32, z: -18, r: 16, types: ['goblin', 'wolf', 'goblin'], max: 5, timer: 0 },
  { x: 0, z: -42, r: 9, types: ['goblin', 'wolf'], max: 3, timer: 0 },
];
type EState = 'wander' | 'chase' | 'windup' | 'strike' | 'recover' | 'hurt' | 'dead';
interface Enemy {
  T: EType; m: Model; zone: Zone; x: number; z: number; y: number; face: number; hp: number;
  state: EState; t: number; wx: number; wz: number; kbx: number; kbz: number; lx: number; lz: number;
  flash: number; hit: boolean; bar: HTMLElement; phase: number;
}
const enemies: Enemy[] = [];
function spawn(zone: Zone) {
  for (let i = 0; i < 40; i++) {
    const a = Math.random() * Math.PI * 2, r = Math.sqrt(Math.random()) * zone.r;
    const x = zone.x + Math.cos(a) * r, z = zone.z + Math.sin(a) * r;
    if (!walkable(x, z) || Math.hypot(x - P.x, z - P.z) < 18) continue;
    const T = TYPES[zone.types[Math.floor(Math.random() * zone.types.length)]];
    const m = T.make();
    scene.add(m.root);
    const bar = document.createElement('div');
    bar.className = 'ebar';
    bar.innerHTML = '<i></i>';
    floatLayer.append(bar);
    enemies.push({ T, m, zone, x, z, y: groundY(x, z), face: rand(0, 6), hp: T.hp, state: 'wander', t: rand(0, 3), wx: x, wz: z, kbx: 0, kbz: 0, lx: 0, lz: 0, flash: 0, hit: false, bar, phase: rand(0, 6) });
    return;
  }
}

function damageEnemy(e: Enemy, dmg: number, crit: boolean, kx: number, kz: number, kb = 7) {
  if (e.state === 'dead') return;
  e.hp -= dmg;
  e.flash = 0.15;
  floatText(String(dmg), e.x, e.y + 1.8, e.z, crit ? 'crit' : 'dmg');
  sparks.burst(e.x, e.y + 0.8, e.z, crit ? '#ffd23f' : '#ffffff', crit ? 18 : 10, 6, 0.08, 0.35);
  if (e.T.name === 'Slime') dust.burst(e.x, e.y + 0.6, e.z, '#3ec46d', 6, 3, 0.1, 0.5);
  if (e.hp <= 0) { killEnemy(e); return; }
  if (crit || (e.state !== 'windup' && e.state !== 'strike') || e.T.name === 'Slime') {
    e.state = 'hurt';
    e.t = 0;
  }
  const d = Math.hypot(kx, kz) || 1;
  e.kbx = (kx / d) * kb;
  e.kbz = (kz / d) * kb;
}

function killEnemy(e: Enemy) {
  e.state = 'dead';
  e.t = 0;
  e.bar.remove();
  sparks.burst(e.x, e.y + 0.8, e.z, '#ffe08a', 24, 7, 0.1, 0.7);
  dust.burst(e.x, e.y + 0.5, e.z, '#cccccc', 12, 3, 0.15, 0.8, -2, 1);
  P.gold += e.T.gold;
  floatText(`+${e.T.xp} XP`, e.x, e.y + 2.4, e.z, 'xp');
  floatText(`+${e.T.gold}g`, e.x + 0.6, e.y + 2.0, e.z, 'gold');
  sfx.coin();
  kills++;
  gainXp(e.T.xp);
  if (stage === 1) {
    if (kills - killsAtStage >= 6) setStage(2);
    else updateQuestUI();
  }
}

function gainXp(n: number) {
  P.xp += n;
  while (P.xp >= xpNeed(P.lvl)) {
    P.xp -= xpNeed(P.lvl);
    P.lvl++;
    P.maxHp += 18; P.maxMp += 8; P.baseAtk += 3;
    P.hp = P.maxHp; P.mp = P.maxMp;
    toast(`LEVEL UP!  Lv ${P.lvl}`, 'big');
    sfx.level();
    sparks.ring(P.x, P.y + 0.3, P.z, '#ffd23f', 40, 6, 0.15, 0.8);
    sparks.burst(P.x, P.y + 1, P.z, '#fff3b0', 30, 4, 0.1, 1, -2, 4);
  }
}

function updateEnemy(e: Enemy, dt: number) {
  const T = e.T;
  e.t += dt;
  e.flash = Math.max(0, e.flash - dt);
  if (e.state === 'dead') {
    const s = Math.max(0.01, 1 - e.t * 1.4);
    e.m.root.scale.setScalar(s);
    e.m.root.rotation.z = e.t * 2;
    if (e.t > 0.8) {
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
      if (d < T.aggro && alive && mode === 'play') { e.state = 'chase'; floatText('!', e.x, e.y + 2.2, e.z, 'alert'); break; }
      if (Math.hypot(e.wx - e.x, e.wz - e.z) < 0.5 || e.t > 5) {
        const a = Math.random() * Math.PI * 2, r = Math.random() * e.zone.r;
        e.wx = e.zone.x + Math.cos(a) * r; e.wz = e.zone.z + Math.sin(a) * r; e.t = 0;
      }
      mx = e.wx - e.x; mz = e.wz - e.z; spd = T.speed * 0.35;
      break;
    case 'chase':
      if (!alive || d > 30 || Math.hypot(e.x - e.zone.x, e.z - e.zone.z) > e.zone.r + 26) { e.state = 'wander'; e.wx = e.zone.x; e.wz = e.zone.z; break; }
      e.face = angLerp(e.face, toP, 1 - Math.exp(-dt * 10));
      if (d < T.range + 0.2) { e.state = 'windup'; e.t = 0; break; }
      mx = dx; mz = dz; spd = T.speed;
      break;
    case 'windup':
      e.face = angLerp(e.face, toP, 1 - Math.exp(-dt * 6));
      if (e.t > T.windup) {
        e.state = 'strike'; e.t = 0; e.hit = false;
        e.lx = Math.sin(e.face) * T.lunge; e.lz = Math.cos(e.face) * T.lunge;
      }
      break;
    case 'strike': {
      if (T.lunge) { mx = e.lx; mz = e.lz; spd = Math.hypot(e.lx, e.lz) * Math.max(0, 1 - e.t / 0.3); }
      const front = (dx * Math.sin(e.face) + dz * Math.cos(e.face)) / (d || 1);
      if (!e.hit && e.t > (T.lunge ? 0.05 : 0.1) && d < T.range + 0.5 && front > 0.2) {
        e.hit = true;
        hurtPlayer(T.dmg, e.x, e.z);
      }
      if (e.t > 0.35) { e.state = 'recover'; e.t = 0; }
      break;
    }
    case 'recover':
      if (e.t > T.cd) { e.state = 'chase'; e.t = 0; }
      break;
    case 'hurt':
      if (e.t > 0.35) { e.state = 'chase'; e.t = 0; }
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
  if (T.name === 'Slime') {
    const hop = moving > 0.5 ? Math.abs(Math.sin(e.phase)) * 0.5 : Math.abs(Math.sin(e.phase * 0.5)) * 0.08;
    let sy = 1 + Math.sin(e.phase * 2) * 0.06;
    if (e.state === 'windup') sy = 1 - Math.min(0.35, e.t / T.windup * 0.35);
    p.body.position.y = hop + (e.state === 'strike' ? Math.sin(Math.min(1, e.t / 0.35) * Math.PI) * 0.9 : 0);
    p.body.scale.set(1 + (1 - sy) * 0.6, sy, 1 + (1 - sy) * 0.6);
  } else if (T.name === 'Grey Wolf') {
    const s = Math.min(1, moving / 3);
    p.l0.rotation.x = Math.sin(e.phase * 1.5) * 0.7 * s;
    p.l3.rotation.x = Math.sin(e.phase * 1.5) * 0.7 * s;
    p.l1.rotation.x = -Math.sin(e.phase * 1.5) * 0.7 * s;
    p.l2.rotation.x = -Math.sin(e.phase * 1.5) * 0.7 * s;
    p.tail.rotation.y = Math.sin(e.phase * 2) * 0.4;
    p.body.rotation.x = e.state === 'windup' ? 0.18 : e.state === 'strike' ? -0.25 : 0;
    p.body.position.y = e.state === 'windup' ? -0.12 : 0;
  } else {
    const s = Math.min(1, moving / 2);
    p.legL.rotation.x = Math.sin(e.phase * 1.4) * 0.8 * s;
    p.legR.rotation.x = -Math.sin(e.phase * 1.4) * 0.8 * s;
    p.armL.rotation.x = -Math.sin(e.phase * 1.4) * 0.6 * s;
    if (e.state === 'windup') p.armR.rotation.x = -Math.PI * 0.95 * Math.min(1, e.t / (T.windup * 0.6));
    else if (e.state === 'strike') p.armR.rotation.x = -Math.PI * 0.95 + ease(e.t / 0.15) * 2.5;
    else p.armR.rotation.x = Math.sin(e.phase * 1.4) * 0.6 * s - 0.3;
  }
  if (e.flash > 0) tint(e.m, '#ffffff', 2);
  else if (e.state === 'windup') tint(e.m, '#ff2020', 0.4 + Math.sin(e.t * 30) * 0.3);
  else tint(e.m, '#000', 0);

  // Health bar
  const show = (e.hp < T.hp || e.state !== 'wander') && d < 30;
  if (show) {
    const [sx, sy, vis] = project(e.x, e.y + (T.name === 'Slime' ? 1.6 : 2.3), e.z);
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
  m: warden(), x: ARENA.x, z: ARENA.z - 3, y: 0.4, face: 0, hp: 1200, max: 1200,
  state: 'sleep' as BState, t: 0, cd: 2, phase: 1, flash: 0, tx: 0, tz: 0, hit: false,
  thrown: 0, cx: 0, cz: 0, waveR: 0, waveHit: false, beaten: false, anim: 0,
};
scene.add(B.m.root);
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
function bossStart() {
  B.state = 'wake';
  B.t = 0;
  sfx.roar();
  shake = 0.8;
  bossBar.hidden = false;
  toast('THE STONE WARDEN', 'boss');
  if (stage < 5) setStage(5);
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
  B.flash = 0.12;
  floatText(String(dmg), B.x + rand(-1, 1), B.y + 5, B.z, crit ? 'crit' : 'dmg');
  sparks.burst(P.x + Math.sin(P.face) * 1.6, P.y + 1.3, P.z + Math.cos(P.face) * 1.6, crit ? '#ffd23f' : '#ffffff', 12, 6, 0.08, 0.35);
  dust.burst(B.x, B.y + 3, B.z, '#8a8a94', 4, 4, 0.18, 0.7);
  if (B.hp <= 0) {
    B.hp = 0;
    B.state = 'dead';
    B.t = 0;
    sfx.roar();
    shake = 1;
    slamMark.g.visible = false;
    waveMesh.visible = false;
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

function updateBoss(dt: number) {
  B.t += dt;
  B.flash = Math.max(0, B.flash - dt);
  const dx = P.x - B.x, dz = P.z - B.z, d = Math.hypot(dx, dz);
  const toP = Math.atan2(dx, dz);
  const p = B.m.parts;
  const fast = B.phase === 2;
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
        setStage(6);
        victory();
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
  (bossBar.querySelector('i') as HTMLElement).style.width = `${(B.hp / B.max) * 100}%`;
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

function attack() {
  if (mode !== 'play' || P.state === 'dead' || P.state === 'roll' || P.state === 'hurt') return;
  if (P.state === 'attack') { if (P.t > 0.12) P.queued = true; return; }
  P.combo = time - P.lastAttack < 0.5 ? (P.combo + 1) % 3 : 0;
  startSwing();
}
function startSwing() {
  P.state = 'attack';
  P.t = 0;
  P.queued = false;
  P.hitDone = false;
  const t = nearestEnemy(4.5);
  if (t) P.face = Math.atan2(t.x - P.x, t.z - P.z);
  sfx.swing();
}
function swingHit() {
  const fx = Math.sin(P.face), fz = Math.cos(P.face);
  const mult = P.combo === 2 ? 1.7 : 1;
  const reach = P.combo === 2 ? 2.7 : 2.4;
  let any = false;
  for (const e of enemies) {
    if (e.state === 'dead') continue;
    const dx = e.x - P.x, dz = e.z - P.z, d = Math.hypot(dx, dz);
    if (d < reach + e.T.r && ((dx * fx + dz * fz) / (d || 1) > 0.2 || d < 1)) {
      const crit = Math.random() < 0.15;
      const dmg = Math.round(atk() * mult * rand(0.9, 1.1) * (crit ? 1.8 : 1));
      damageEnemy(e, dmg, crit, dx, dz, P.combo === 2 ? 11 : 7);
      any = true;
    }
  }
  if (!B.beaten) {
    const dx = B.x - P.x, dz = B.z - P.z, d = Math.hypot(dx, dz);
    if (d < reach + 2.2 && (dx * fx + dz * fz) / (d || 1) > 0.2) {
      const crit = Math.random() < 0.15;
      damageBoss(Math.round(atk() * mult * rand(0.9, 1.1) * (crit ? 1.8 : 1)), crit);
      any = true;
    }
  }
  if (any) { sfx.hit(); freeze = 0.05; shake = Math.max(shake, P.combo === 2 ? 0.3 : 0.15); }
}
function roll() {
  if (mode !== 'play' || P.state === 'dead' || P.state === 'roll' || P.st < 22) return;
  const [ix, iz] = moveDir();
  const l = Math.hypot(ix, iz);
  if (l > 0.1) { P.rollX = ix / l; P.rollZ = iz / l; } else { P.rollX = Math.sin(P.face); P.rollZ = Math.cos(P.face); }
  P.face = Math.atan2(P.rollX, P.rollZ);
  P.st -= 22;
  P.stDelay = 0.6;
  P.state = 'roll';
  P.t = 0;
  P.iframes = 0.42;
  sfx.roll();
  dust.burst(P.x, P.y + 0.2, P.z, '#c8b48a', 8, 2, 0.15, 0.5, -1, 1);
}
interface Fireball { mesh: THREE.Mesh; x: number; y: number; z: number; vx: number; vz: number; life: number }
const fireballs: Fireball[] = [];
const fireMat = new THREE.MeshBasicMaterial({ color: '#ffb347', toneMapped: false });
function fire() {
  if (mode !== 'play' || P.state === 'dead' || P.state === 'roll' || P.castCd > 0) return;
  if (P.mp < 12) { floatText('Not enough MP', P.x, P.y + 2.4, P.z, 'info'); return; }
  P.mp -= 12;
  P.castCd = 0.55;
  const t = nearestEnemy(22, 0.5);
  if (t) P.face = Math.atan2(t.x - P.x, t.z - P.z);
  P.state = 'cast';
  P.t = 0;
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
  const dmgBase = atk() * 2.2;
  for (const e of enemies) {
    if (e.state === 'dead') continue;
    const d = Math.hypot(e.x - f.x, e.z - f.z);
    if (d < 3) damageEnemy(e, Math.round(dmgBase * rand(0.9, 1.1)), false, e.x - f.x, e.z - f.z, 10);
  }
  if (!B.beaten && Math.hypot(B.x - f.x, B.z - f.z) < 3.6) damageBoss(Math.round(dmgBase * rand(0.9, 1.1)), false);
}
function drinkPotion() {
  if (mode !== 'play' || P.state === 'dead') return;
  if (P.potions <= 0) { floatText('No potions!', P.x, P.y + 2.4, P.z, 'info'); return; }
  if (P.hp >= P.maxHp) { floatText('HP is full', P.x, P.y + 2.4, P.z, 'info'); return; }
  P.potions--;
  const heal = Math.round(P.maxHp * 0.45);
  P.hp = Math.min(P.maxHp, P.hp + heal);
  floatText(`+${heal}`, P.x, P.y + 2.2, P.z, 'heal');
  sparks.burst(P.x, P.y + 1, P.z, '#5dff8a', 26, 3, 0.1, 0.9, -1, 3);
  sfx.heal();
}
function hurtPlayer(dmg: number, sx: number, sz: number, kb = 8) {
  if (P.iframes > 0 || P.state === 'dead' || mode !== 'play') return;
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
    setTimeout(showDeath, 1800);
  } else if (P.state !== 'roll') { P.state = 'hurt'; P.t = 0; }
}

// Input direction in world space (from keys + joystick, relative to camera)
const keys = new Set<string>();
const stick = { x: 0, y: 0 };
function moveDir(): [number, number] {
  let f = 0, r = 0;
  if (keys.has('KeyW')) f += 1;
  if (keys.has('KeyS')) f -= 1;
  if (keys.has('KeyA')) r -= 1;
  if (keys.has('KeyD')) r += 1;
  f += -stick.y; r += stick.x;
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
  if (P.state !== 'dead') P.mp = Math.min(P.maxMp, P.mp + 1.6 * dt);
  let vx = 0, vz = 0;
  const [ix, iz] = mode === 'play' ? moveDir() : [0, 0];
  const il = Math.hypot(ix, iz);

  switch (P.state) {
    case 'idle': {
      const sprint = keys.has('ShiftLeft') || keys.has('ShiftRight');
      const sp = 6.5 * (sprint && P.st > 1 ? 1.45 : 1);
      if (sprint && il > 0.1) { P.st = Math.max(0, P.st - 18 * dt); P.stDelay = 0.4; }
      vx = ix * sp; vz = iz * sp;
      if (il > 0.1) P.face = angLerp(P.face, Math.atan2(ix, iz), 1 - Math.exp(-dt * 14));
      break;
    }
    case 'attack': {
      const dur = P.combo === 2 ? 0.5 : 0.36;
      const hitAt = P.combo === 2 ? 0.22 : 0.12;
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
      const sp = 13 * (1 - k * 0.6);
      vx = P.rollX * sp; vz = P.rollZ * sp;
      if (P.t >= 0.45) P.state = 'idle';
      break;
    }
    case 'cast':
      if (P.t > 0.3) P.state = 'idle';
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
  for (const n of npcs) pushOut(n.x, n.z, 0.55);
  for (const c of chests) pushOut(c.x, c.z, 0.7);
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
  const p = hero.parts;
  const sw = Math.min(1, P.speed / 6.5);
  P.phase += dt * (4 + P.speed * 1.3);
  hero.root.position.set(P.x, P.y, P.z);
  hero.root.rotation.y = P.face;
  p.body.rotation.set(0, 0, 0);
  p.body.position.set(0, Math.abs(Math.sin(P.phase)) * 0.08 * sw, 0);
  p.torso.rotation.set(0, 0, 0);
  p.legL.rotation.x = Math.sin(P.phase) * 0.8 * sw;
  p.legR.rotation.x = -Math.sin(P.phase) * 0.8 * sw;
  p.armL.rotation.set(-Math.sin(P.phase) * 0.6 * sw, 0, 0);
  p.armR.rotation.set(Math.sin(P.phase) * 0.5 * sw - 0.25, 0, 0);
  const cape = hero.root.userData.cape as THREE.Object3D;
  cape.rotation.x = 0.1 + sw * 0.6 + Math.sin(time * 7) * 0.06 * (0.3 + sw);
  trailMat.opacity = Math.max(0, trailMat.opacity - dt * 6);

  if (P.state === 'attack') {
    const dur = P.combo === 2 ? 0.5 : 0.36;
    const k = ease(P.t / (dur * 0.6));
    if (P.combo === 0) { p.armR.rotation.set(-1.5, 1.4 - k * 2.8, 0); p.torso.rotation.y = 0.5 - k; }
    else if (P.combo === 1) { p.armR.rotation.set(-1.5, -1.4 + k * 2.8, 0); p.torso.rotation.y = -0.5 + k; }
    else { p.armR.rotation.set(-3.1 + k * 2.6, 0, 0); p.torso.rotation.x = -0.15 + k * 0.4; }
    p.legL.rotation.x = 0.4; p.legR.rotation.x = -0.3;
    if (P.t > dur * 0.15 && P.t < dur * 0.55) {
      trailMat.opacity = 0.75;
      trail.rotation.set(0, 0, P.combo === 2 ? Math.PI / 2 : 0);
      trail.scale.set(P.combo === 1 ? -1 : 1, 1, 1);
    }
  } else if (P.state === 'roll') {
    const a = Math.min(1, P.t / 0.45) * Math.PI * 2;
    p.body.rotation.x = a;
    p.body.position.set(0, 0.7 - 0.7 * Math.cos(a) - 0.2, -0.7 * Math.sin(a));
    p.legL.rotation.x = -1.2; p.legR.rotation.x = -1.2;
  } else if (P.state === 'cast') {
    p.armR.rotation.set(-1.6, 0, 0);
    p.armL.rotation.set(-1.6, 0, 0);
  } else if (P.state === 'hurt') {
    p.torso.rotation.x = -0.35;
  } else if (P.state === 'dead') {
    const k = ease(P.t * 2);
    p.body.rotation.x = -Math.PI / 2 * k;
    p.body.position.y = 0.25 * k;
  }
  const blink = P.iframes > 0 && P.state !== 'roll' && Math.floor(time * 20) % 2 === 0;
  hero.root.visible = !blink;
}

// =====================================================================
// NPCs, chests, dialog, quests
// =====================================================================
interface Dialog { name: string; lines: string[]; choices?: Array<{ label: string; act: () => Dialog | void }>; onEnd?: () => void }
interface NPC { id: string; name: string; m: Model; x: number; z: number; face: number; talk: () => Dialog; mark: THREE.Sprite; wander?: boolean; tx: number; tz: number; t: number; phase: number }
const npcs: NPC[] = [];
function addNPC(id: string, name: string, m: Model, x: number, z: number, face: number, talk: () => Dialog, wander = false) {
  scene.add(m.root);
  const mark = marker('!', '#ffd23f');
  mark.visible = false;
  scene.add(mark);
  npcs.push({ id, name, m, x, z, face, talk, mark, wander, tx: x, tz: z, t: 0, phase: Math.random() * 6 });
}
const npcById = (id: string) => npcs.find((n) => n.id === id)!;

let stage = 0, kills = 0, killsAtStage = 0, playTime = 0;

const elder = humanoid({ shirt: '#6a4c93', pants: '#4a3a6a', hair: '#dddddd', beard: '#eeeeee', hat: 'wizard', hatColor: '#4a3a6a' });
{
  const staff = new THREE.Mesh(new THREE.CylinderGeometry(0.05, 0.05, 1.9, 6), new THREE.MeshStandardMaterial({ color: '#6b4a2b', flatShading: true }));
  staff.position.set(0, -0.3, 0.1);
  const gem = new THREE.Mesh(new THREE.OctahedronGeometry(0.14), new THREE.MeshStandardMaterial({ color: '#7fd3ff', emissive: '#3fb3ff', emissiveIntensity: 1.5 }));
  gem.position.y = 1.0;
  staff.add(gem);
  elder.parts.armR.add(staff);
  elder.parts.armR.rotation.x = -0.5;
}
addNPC('elder', 'Elder Maren', elder, -3.2, 74.5, Math.PI * 0.75, () => {
  if (stage === 0) return {
    name: 'Elder Maren', lines: [
      'Ah, a knight! The stars said you would come.',
      'Long ago, our ancestors sealed the Stone Warden beneath Warden Pass, in the northern mountains.',
      'Last night the mountain shook. The seal is breaking, and monsters are pouring into our fields.',
      'Before you face the Warden, you must grow stronger. Clear out the monsters in the fields beyond the village.',
      'Tip: hit fast with your sword, and roll through attacks when monsters flash red!',
    ], onEnd: () => setStage(1),
  };
  if (stage === 1) return { name: 'Elder Maren', lines: [`You have defeated ${kills - killsAtStage} of 6 monsters. Keep going, the fields are south-west and south-east of the bridge path.`] };
  if (stage === 2) return {
    name: 'Elder Maren', lines: [
      'You fought bravely! Take this. It is all the village could spare.',
      'You received 60 gold and 2 potions!',
      'Bram the blacksmith can forge you a better blade. Visit his forge by the east houses.',
    ], onEnd: () => { P.gold += 60; P.potions += 2; sfx.coin(); setStage(3); },
  };
  if (stage < 6) return { name: 'Elder Maren', lines: ['The Warden waits beyond the river, up the mountain pass to the north.', 'When it slams the ground, get out of the red circle! When it glows, roll!'] };
  return { name: 'Elder Maren', lines: ['The Warden sleeps once more. The whole valley sings your name, hero!'] };
});
addNPC('healer', 'Healer Lysa', humanoid({ shirt: '#f0f0f0', pants: '#d0d0e0', hair: '#c0392b', hat: 'hood', hatColor: '#e8e8f0' }), 9.5, 70.5, Math.PI, () => ({
  name: 'Healer Lysa', lines: ['Hold still... let the light mend you.', 'Your HP and MP are fully restored!'],
  onEnd: () => { P.hp = P.maxHp; P.mp = P.maxMp; sfx.heal(); sparks.burst(P.x, P.y + 1, P.z, '#5dff8a', 30, 3, 0.1, 1, -1, 3); },
}));
addNPC('shop', 'Pip the Merchant', humanoid({ shirt: '#2e8b57', pants: '#4a3420', hair: '#5a3a1a', apron: '#f0e0c0' }), -6.5, 83.5, Math.PI, () => {
  const shop = (): Dialog => ({
    name: 'Pip the Merchant', lines: [`Potions! Fresh potions! You have ${P.gold} gold and ${P.potions} potions.`],
    choices: [
      { label: 'Buy 1 potion (15g)', act: () => buy(1, 15) },
      { label: 'Buy 3 potions (40g)', act: () => buy(3, 40) },
      { label: 'Leave', act: () => {} },
    ],
  });
  const buy = (n: number, cost: number): Dialog => {
    if (P.gold < cost) return { name: 'Pip the Merchant', lines: ["Hmm, you're a bit short on gold, friend."], choices: shop().choices };
    P.gold -= cost; P.potions += n; sfx.coin();
    return { ...shop(), lines: [`Pleasure doing business! You now have ${P.potions} potions.`] };
  };
  return shop();
});
addNPC('smith', 'Bram the Blacksmith', humanoid({ shirt: '#8a5a3a', pants: '#3a3a3a', hair: '#2c1a0a', beard: '#2c1a0a', apron: '#4a3a2a', scale: 1.1 }), 4.8, 81.6, Math.PI * 0.8, () => {
  const next = SWORDS[P.sword + 1];
  if (!next) return { name: 'Bram the Blacksmith', lines: ['That Starfall Edge is the finest blade I ever made. Go make it sing!'] };
  return {
    name: 'Bram the Blacksmith', lines: [`Your ${SWORDS[P.sword].name} has seen better days. I can forge you a ${next.name} (+${next.atk} ATK) for ${next.cost} gold.`],
    choices: [
      {
        label: `Forge ${next.name} (${next.cost}g)`, act: () => {
          if (P.gold < next.cost) return { name: 'Bram the Blacksmith', lines: [`Come back with ${next.cost} gold. Monsters drop plenty!`] };
          P.gold -= next.cost;
          P.sword++;
          setSwordGlow();
          sfx.level();
          sparks.burst(7.4, 1.8, 83.5, '#ff8c1a', 40, 6, 0.1, 0.8);
          if (stage === 3) setStage(4);
          return { name: 'Bram the Blacksmith', lines: [`*CLANG* *CLANG* ... Here: the ${next.name}! Your attack is now ${atk()}.`] };
        },
      },
      { label: 'Maybe later', act: () => {} },
    ],
  };
});
addNPC('guard', 'Guard Tomas', humanoid({ shirt: '#7f8c8d', pants: '#34495e', hat: 'helmet', hatColor: '#95a5a6' }), 4.6, 32, Math.PI, () => ({
  name: 'Guard Tomas', lines: P.lvl < 4
    ? ['Across this bridge the goblins get nasty.', `You're level ${P.lvl}. I'd train to at least level 4 before climbing Warden Pass.`]
    : ['You look ready for anything. The pass is straight north, past the goblin camps.', 'Give that rock-head a whack from me!'],
}));
addNPC('kid', 'Wren', humanoid({ shirt: '#e67e22', pants: '#2c3e50', hair: '#f1c40f', scale: 0.7 }), 3, 76, 0, () => ({
  name: 'Wren', lines: [
    ['When I grow up I want a cape like yours!', 'Did you know? Rolling makes you invincible for a moment. My dad told me.'],
    ['Slimes are squishy. Wolves are fast. Goblins hit REALLY hard.', 'Hold Shift to sprint! Grown-ups are so slow.'],
    ['The fire spell explodes and hits everything nearby!', 'At night the lanterns turn on. It\'s my favorite part.'],
  ][Math.floor(Math.random() * 3)],
}), true);

// Chests
interface Chest { id: string; m: Model; x: number; z: number; opened: boolean; gold: number; potions: number }
const chests: Chest[] = [];
function addChest(id: string, x: number, z: number, gold: number, potions: number) {
  let px = x, pz = z;
  for (let i = 0; i < 200 && !walkable(px, pz); i++) { px = x + rand(-6, 6); pz = z + rand(-6, 6); }
  const m = chest();
  m.root.position.set(px, groundY(px, pz), pz);
  m.root.rotation.y = rand(0, 6);
  scene.add(m.root);
  chests.push({ id, m, x: px, z: pz, opened: false, gold, potions });
}
addChest('c1', -48, 36, 0, 2);
addChest('c2', 46, 58, 40, 1);
addChest('c3', 42, -8, 80, 0);
addChest('c4', -40, -30, 30, 2);
addChest('c5', 0, -100, 150, 3);
function openChest(c: Chest) {
  c.opened = true;
  c.m.parts.lid.rotation.x = -1.9;
  sfx.coin();
  sparks.burst(c.x, groundY(c.x, c.z) + 0.8, c.z, '#ffd23f', 30, 4, 0.1, 0.9, -3, 3);
  const bits: string[] = [];
  if (c.gold) { P.gold += c.gold; bits.push(`${c.gold} gold`); }
  if (c.potions) { P.potions += c.potions; bits.push(`${c.potions} potion${c.potions > 1 ? 's' : ''}`); }
  toast(`Found ${bits.join(' and ')}!`);
  save();
}

// Quests
const QUESTS: Array<{ text: () => string; target: () => [number, number] | null }> = [
  { text: () => 'Talk to Elder Maren by the village well', target: () => [npcById('elder').x, npcById('elder').z] },
  { text: () => `Defeat monsters in the fields (${Math.min(6, kills - killsAtStage)}/6)`, target: () => nearestZone() },
  { text: () => 'Return to Elder Maren', target: () => [npcById('elder').x, npcById('elder').z] },
  { text: () => `Forge a better sword at Bram's (${SWORDS[1].cost}g)`, target: () => [npcById('smith').x, npcById('smith').z] },
  { text: () => 'Cross the river and climb Warden Pass', target: () => [ARENA.x, ARENA.z + ARENA.r] },
  { text: () => 'Defeat the Stone Warden!', target: () => [ARENA.x, ARENA.z] },
  { text: () => 'The valley is safe! Explore and find every chest.', target: () => null },
];
function nearestZone(): [number, number] {
  let best = zones[0], bd = Infinity;
  for (const z of zones.slice(0, 2)) { const d = Math.hypot(z.x - P.x, z.z - P.z); if (d < bd) { bd = d; best = z; } }
  return [best.x, best.z];
}
function setStage(n: number) {
  stage = n;
  if (n === 1) killsAtStage = kills;
  if (n === 1 || n > 1) { toast('Quest updated', 'quest'); sfx.quest(); }
  updateQuestUI();
  save();
}
function updateQuestUI() {
  $('qtext').textContent = QUESTS[stage].text();
  for (const n of npcs) n.mark.visible = (n.id === 'elder' && (stage === 0 || stage === 2)) || (n.id === 'smith' && stage === 3);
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

// Interaction
function nearestInteract(): { kind: 'npc'; n: NPC } | { kind: 'chest'; c: Chest } | null {
  let best: { kind: 'npc'; n: NPC } | { kind: 'chest'; c: Chest } | null = null, bd = 2.9;
  for (const n of npcs) { const d = Math.hypot(n.x - P.x, n.z - P.z); if (d < bd) { bd = d; best = { kind: 'npc', n }; } }
  for (const c of chests) { if (c.opened) continue; const d = Math.hypot(c.x - P.x, c.z - P.z); if (d < bd) { bd = d; best = { kind: 'chest', c }; } }
  return best;
}
function interact() {
  if (mode !== 'play' || P.state === 'dead') return;
  const it = nearestInteract();
  if (!it) return;
  sfx.ui();
  if (it.kind === 'chest') { openChest(it.c); return; }
  talkingTo = it.n;
  P.face = Math.atan2(it.n.x - P.x, it.n.z - P.z);
  openDialog(it.n.talk());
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
        const p = { x: n.x + (dx / d) * 2.2 * dt, z: n.z + (dz / d) * 2.2 * dt };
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
    const p = n.m.parts;
    p.legL.rotation.x = moving ? Math.sin(n.phase) * 0.7 : 0;
    p.legR.rotation.x = moving ? -Math.sin(n.phase) * 0.7 : 0;
    p.torso.position.y = 0.78 + Math.sin(n.phase) * 0.015;
    p.head.rotation.z = n === talkingTo ? Math.sin(time * 6) * 0.06 : 0;
    n.mark.position.set(n.x, y + 2.9 * n.m.root.scale.y + Math.sin(time * 3) * 0.12, n.z);
  }
}

// =====================================================================
// Game flow: title, save, death, victory
// =====================================================================
type Mode = 'title' | 'play' | 'dialog' | 'dead' | 'victory';
let mode: Mode = 'title';
let time = 0;
let dayT = 0.12;
const DAY_LEN = 420;
const SAVE_KEY = 'embervale-save-v1';
function save() {
  if (mode === 'title') return;
  try {
    localStorage.setItem(SAVE_KEY, JSON.stringify({
      x: P.x, z: P.z, hp: P.hp, mp: P.mp, maxHp: P.maxHp, maxMp: P.maxMp, lvl: P.lvl, xp: P.xp, gold: P.gold, potions: P.potions,
      baseAtk: P.baseAtk, sword: P.sword, stage, kills, killsAtStage, chests: chests.filter((c) => c.opened).map((c) => c.id),
      beaten: B.beaten, dayT, playTime,
    }));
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
  const opened = Array.isArray(s.chests) ? (s.chests as string[]) : [];
  for (const c of chests) if (opened.includes(c.id)) { c.opened = true; c.m.parts.lid.rotation.x = -1.9; }
  if (s.beaten) { B.beaten = true; scene.remove(B.m.root); }
  if (stage === 5 && !B.beaten) stage = 4;
  setSwordGlow();
}

const screen = $('screen');
function showTitle() {
  const s = loadSave();
  screen.hidden = false;
  screen.className = 'title';
  screen.innerHTML = `
    <div class="card">
      <div class="kicker">A 3D action RPG</div>
      <h1>EMBERVALE</h1>
      <div class="sub">The Stone Warden Awakens</div>
      <div class="btns">
        ${s ? '<button id="b-continue" class="primary">Continue</button>' : ''}
        <button id="b-new" class="${s ? '' : 'primary'}">New Game</button>
      </div>
      ${mobile ? `<div class="controls">
        <div><b>Left stick</b> move · <b>Drag screen</b> camera</div>
        <div><b>⚔</b> sword combo · <b>⤳</b> roll · <b>✹</b> fireball</div>
        <div><b>♥</b> potion · <b>E</b> talk / open chests</div>
      </div>` : `<div class="controls">
        <div><b>WASD</b> move · <b>Shift</b> sprint</div>
        <div><b>Click / J</b> sword combo · <b>Space</b> roll</div>
        <div><b>F</b> fireball · <b>R</b> potion · <b>E</b> talk / open</div>
        <div><b>Right-drag / arrows</b> camera · <b>M</b> music</div>
      </div>`}
    </div>`;
  $('b-new').onclick = () => {
    if (s && !confirm('Start a new game? Your saved progress will be replaced.')) return;
    try { localStorage.removeItem(SAVE_KEY); } catch { /* ignore */ }
    startGame(null);
  };
  if (s) $('b-continue').onclick = () => startGame(s);
}
function startGame(s: Record<string, unknown> | null) {
  audioStart();
  sfx.ui();
  if (s) applySave(s); else setSwordGlow();
  screen.hidden = true;
  $('hud').hidden = false;
  mode = 'play';
  camYaw = 0;
  for (const z of zones) for (let i = 0; i < z.max; i++) spawn(z);
  updateQuestUI();
  if (!s) toast('Talk to Elder Maren', 'quest');
  else toast('Welcome back, hero');
  save();
}
function showDeath() {
  mode = 'dead';
  screen.hidden = false;
  screen.className = 'dead';
  screen.innerHTML = `<div class="card"><h1>YOU FELL</h1><div class="sub">The valley still needs you.</div><div class="btns"><button id="b-rise" class="primary">Rise Again</button></div><div class="note">You wake in the village and drop some gold.</div></div>`;
  $('b-rise').onclick = () => {
    const lost = Math.floor(P.gold * 0.25);
    P.gold -= lost;
    P.x = SPAWN.x; P.z = SPAWN.z; P.face = Math.PI;
    P.hp = P.maxHp; P.mp = P.maxMp; P.st = P.maxSt;
    P.state = 'idle'; P.iframes = 2;
    screen.hidden = true;
    mode = 'play';
    if (lost) toast(`Lost ${lost} gold`);
    save();
  };
}
function victory() {
  mode = 'victory';
  const mins = Math.floor(playTime / 60);
  setTimeout(() => {
    screen.hidden = false;
    screen.className = 'victory';
    screen.innerHTML = `<div class="card"><div class="kicker">Victory</div><h1>THE VALLEY IS SAVED</h1>
      <div class="stats"><div><b>${P.lvl}</b>Level</div><div><b>${kills}</b>Monsters</div><div><b>${mins}m</b>Time</div><div><b>${chests.filter((c) => c.opened).length}/${chests.length}</b>Chests</div></div>
      <div class="sub">The Stone Warden sleeps again. You earned 300 gold and 500 XP.</div>
      <div class="btns"><button id="b-keep" class="primary">Keep Exploring</button></div></div>`;
    $('b-keep').onclick = () => { screen.hidden = true; mode = 'play'; save(); };
  }, 1200);
}

// =====================================================================
// Input wiring
// =====================================================================
let camYaw = 0, camPitch = 0.42, camDist = 10;
addEventListener('keydown', (e) => {
  if (['Space', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight', 'Tab'].includes(e.code)) e.preventDefault();
  keys.add(e.code);
  if (e.repeat) return;
  audioStart();
  if (e.code === 'KeyM') { $('mute').classList.toggle('off', toggleMute()); return; }
  if (mode === 'dialog' && dlg) {
    const n = dlg.d.choices?.length ?? 0;
    const choosing = n && dlg.i === dlg.d.lines.length - 1 && dlg.shown >= dlg.d.lines[dlg.i].length;
    if (choosing && (e.code === 'KeyW' || e.code === 'ArrowUp')) { dlg.sel = (dlg.sel + n - 1) % n; renderChoices(); return; }
    if (choosing && (e.code === 'KeyS' || e.code === 'ArrowDown')) { dlg.sel = (dlg.sel + 1) % n; renderChoices(); return; }
    if (choosing && /^Digit[1-9]$/.test(e.code)) { const k = Number(e.code.slice(5)) - 1; if (k < n) choose(k); return; }
    if (['KeyE', 'Enter', 'Space', 'KeyJ'].includes(e.code)) advance();
    if (e.code === 'Escape' && !dlg.d.choices) closeDialog();
    return;
  }
  if (mode !== 'play') return;
  if (e.code === 'KeyJ') attack();
  else if (e.code === 'Space' || e.code === 'KeyK') roll();
  else if (e.code === 'KeyF' || e.code === 'KeyL') fire();
  else if (e.code === 'KeyR' || e.code === 'Digit1') drinkPotion();
  else if (e.code === 'KeyE' || e.code === 'Enter') interact();
});
addEventListener('keyup', (e) => keys.delete(e.code));
addEventListener('blur', () => keys.clear());

let drag: { id: number; x: number; y: number } | null = null;
canvas.addEventListener('contextmenu', (e) => e.preventDefault());
canvas.addEventListener('pointerdown', (e) => {
  audioStart();
  if (mode === 'dialog') { advance(); return; }
  if (e.pointerType === 'mouse' && e.button === 0) { attack(); return; }
  drag = { id: e.pointerId, x: e.clientX, y: e.clientY };
  canvas.setPointerCapture(e.pointerId);
});
canvas.addEventListener('pointermove', (e) => {
  if (!drag || drag.id !== e.pointerId) return;
  camYaw -= (e.clientX - drag.x) * 0.006;
  camPitch = clamp(camPitch + (e.clientY - drag.y) * 0.004, 0.12, 1.1);
  drag.x = e.clientX; drag.y = e.clientY;
});
const endDrag = (e: PointerEvent) => { if (drag?.id === e.pointerId) drag = null; };
canvas.addEventListener('pointerup', endDrag);
canvas.addEventListener('pointercancel', endDrag);
canvas.addEventListener('wheel', (e) => { camDist = clamp(camDist + e.deltaY * 0.01, 5, 18); }, { passive: true });
dlgEl.addEventListener('pointerdown', () => { if (!dlg?.d.choices || dlg.i < dlg.d.lines.length - 1) advance(); });

// Touch joystick
const stickEl = $('stick'), knob = $('knob');
let stickId = -1, sx0 = 0, sy0 = 0;
stickEl.addEventListener('pointerdown', (e) => {
  audioStart();
  stickId = e.pointerId;
  stickEl.setPointerCapture(e.pointerId);
  const r = stickEl.getBoundingClientRect();
  sx0 = r.left + r.width / 2; sy0 = r.top + r.height / 2;
  moveStick(e);
});
function moveStick(e: PointerEvent) {
  if (e.pointerId !== stickId) return;
  let dx = e.clientX - sx0, dy = e.clientY - sy0;
  const l = Math.hypot(dx, dy), max = 46;
  if (l > max) { dx = (dx / l) * max; dy = (dy / l) * max; }
  knob.style.transform = `translate(${dx}px, ${dy}px)`;
  stick.x = dx / max; stick.y = dy / max;
}
stickEl.addEventListener('pointermove', moveStick);
const stickEnd = (e: PointerEvent) => { if (e.pointerId !== stickId) return; stickId = -1; stick.x = stick.y = 0; knob.style.transform = ''; };
stickEl.addEventListener('pointerup', stickEnd);
stickEl.addEventListener('pointercancel', stickEnd);
const ACTIONS: Record<string, () => void> = { attack, roll, fire, potion: drinkPotion, talk: () => (mode === 'dialog' ? advance() : interact()) };
document.querySelectorAll<HTMLButtonElement>('[data-act]').forEach((b) => {
  b.addEventListener('pointerdown', (e) => { e.preventDefault(); e.stopPropagation(); audioStart(); ACTIONS[b.dataset.act!](); });
});
$('mute').classList.toggle('off', isMuted());
$('mute').addEventListener('click', () => { audioStart(); $('mute').classList.toggle('off', toggleMute()); });

// =====================================================================
// HUD, minimap, sky, camera
// =====================================================================
const mm = $('minimap') as HTMLCanvasElement;
const mctx = mm.getContext('2d')!;
let hudCache = '';
function updateHUD(dt: number) {
  const key = [Math.ceil(P.hp), P.maxHp, Math.floor(P.mp), P.maxMp, Math.floor(P.st), P.lvl, P.xp, P.gold, P.potions].join(',');
  if (key !== hudCache) {
    hudCache = key;
    ($('hp').firstChild as HTMLElement).style.width = `${(P.hp / P.maxHp) * 100}%`;
    ($('mp').firstChild as HTMLElement).style.width = `${(P.mp / P.maxMp) * 100}%`;
    ($('st').firstChild as HTMLElement).style.width = `${(P.st / P.maxSt) * 100}%`;
    ($('xp').firstChild as HTMLElement).style.width = `${(P.xp / xpNeed(P.lvl)) * 100}%`;
    $('hpt').textContent = `${Math.ceil(P.hp)} / ${P.maxHp}`;
    $('mpt').textContent = `${Math.floor(P.mp)} / ${P.maxMp}`;
    $('lvl').textContent = String(P.lvl);
    $('gold').textContent = String(P.gold);
    $('pots').textContent = String(P.potions);
    $('potbadge').textContent = String(P.potions);
  }
  // Interaction prompt
  const it = mode === 'play' ? nearestInteract() : null;
  const prompt = $('prompt');
  if (it) {
    prompt.hidden = false;
    prompt.innerHTML = `<b>E</b> ${it.kind === 'npc' ? `Talk to ${it.n.name}` : 'Open chest'}`;
  } else prompt.hidden = true;
  $('talkbtn').classList.toggle('ready', !!it || mode === 'dialog');

  // Toasts
  toastT -= dt;
  const tEl = $('toast');
  if (toastT <= 0 && toastQueue.length) {
    const [txt, cls] = toastQueue.shift()!;
    tEl.textContent = txt;
    tEl.className = `show ${cls}`;
    toastT = cls === 'big' || cls === 'boss' ? 2.4 : 1.8;
  } else if (toastT <= 0) tEl.className = '';

  // Minimap
  const S = mm.width;
  mctx.clearRect(0, 0, S, S);
  mctx.drawImage(world.minimap, 0, 0, S, S);
  const toM = (x: number, z: number): [number, number] => [(x / SIZE + 0.5) * S, (z / SIZE + 0.5) * S];
  mctx.fillStyle = '#ff4a3a';
  for (const e of enemies) { if (e.state === 'dead') continue; const [x, y] = toM(e.x, e.z); mctx.fillRect(x - 1.5, y - 1.5, 3, 3); }
  mctx.fillStyle = '#ffe14a';
  for (const n of npcs) { const [x, y] = toM(n.x, n.z); mctx.fillRect(x - 1.5, y - 1.5, 3, 3); }
  mctx.fillStyle = '#c28a3a';
  for (const c of chests) { if (c.opened) continue; const [x, y] = toM(c.x, c.z); mctx.fillRect(x - 2, y - 2, 4, 4); }
  if (!B.beaten) { const [x, y] = toM(B.x, B.z); mctx.fillStyle = '#ff8c1a'; mctx.beginPath(); mctx.arc(x, y, 3.5, 0, Math.PI * 2); mctx.fill(); }
  const target = QUESTS[stage].target();
  if (target) {
    const [x, y] = toM(target[0], target[1]);
    mctx.strokeStyle = '#ffd23f';
    mctx.lineWidth = 2;
    mctx.beginPath();
    mctx.arc(x, y, 5 + Math.sin(time * 5) * 1.5, 0, Math.PI * 2);
    mctx.stroke();
  }
  const [px, py] = toM(P.x, P.z);
  mctx.save();
  mctx.translate(px, py);
  mctx.rotate(-P.face + Math.PI);
  mctx.fillStyle = '#ffffff';
  mctx.strokeStyle = '#000';
  mctx.lineWidth = 1;
  mctx.beginPath();
  mctx.moveTo(0, -6); mctx.lineTo(4, 4); mctx.lineTo(0, 2); mctx.lineTo(-4, 4); mctx.closePath();
  mctx.fill(); mctx.stroke();
  mctx.restore();

  // Quest compass arrow on screen edge
  const arrow = $('qarrow');
  if (target && mode === 'play') {
    const dx = target[0] - P.x, dz = target[1] - P.z;
    const d = Math.hypot(dx, dz);
    if (d > 8) {
      const ang = Math.atan2(dx, dz) - (camYaw + Math.PI);
      arrow.hidden = false;
      arrow.style.transform = `rotate(${-ang}rad)`;
      $('qdist').textContent = `${Math.round(d)}m`;
    } else arrow.hidden = true;
  } else arrow.hidden = true;
}

const skyDay = new THREE.Color('#9fd3f2'), skyDusk = new THREE.Color('#f2a36b'), skyNight = new THREE.Color('#0c1330');
const tmpC = new THREE.Color();
let night = 0;
function updateSky(dt: number) {
  dayT = (dayT + dt / DAY_LEN) % 1;
  let elev: number;
  if (dayT < 0.7) elev = Math.sin((dayT / 0.7) * Math.PI);
  else elev = -Math.sin(((dayT - 0.7) / 0.3) * Math.PI);
  const day = THREE.MathUtils.smoothstep(elev, -0.15, 0.2);
  night = 1 - day;
  const dusk = Math.max(0, 1 - Math.abs(elev) * 4) * 0.8;
  tmpC.copy(skyNight).lerp(skyDay, day).lerp(skyDusk, dusk * day + dusk * 0.3 * night);
  (scene.background as THREE.Color).copy(tmpC);
  scene.fog!.color.copy(tmpC);
  const ang = dayT < 0.7 ? (dayT / 0.7) * Math.PI : ((dayT - 0.7) / 0.3) * Math.PI;
  const dir = new THREE.Vector3(Math.cos(ang), Math.max(0.25, Math.abs(Math.sin(ang))), 0.45).normalize();
  sun.position.set(P.x + dir.x * 70, P.y + dir.y * 70, P.z + dir.z * 70);
  sun.target.position.set(P.x, P.y, P.z);
  sun.intensity = 0.35 + 2.3 * day;
  sun.color.set(day > 0.5 ? (dusk > 0.3 ? '#ffc890' : '#fff1d6') : '#9db4ff');
  hemi.intensity = 0.35 + 0.75 * day;
  hemi.color.set(day > 0.5 ? '#d6ecff' : '#4a5a8a');
  villageLight.intensity = night * 80;
  world.setNight(night);
  if (fireLight.intensity > 0) fireLight.intensity = Math.max(0, fireLight.intensity - dt * 200);
}

const camPos = new THREE.Vector3(0, 30, 120);
function updateCamera(dt: number) {
  if (keys.has('ArrowLeft')) camYaw += dt * 2.2;
  if (keys.has('ArrowRight')) camYaw -= dt * 2.2;
  if (keys.has('ArrowUp')) camPitch = clamp(camPitch - dt * 0.8, 0.12, 1.1);
  if (keys.has('ArrowDown')) camPitch = clamp(camPitch + dt * 0.8, 0.12, 1.1);
  if (mode === 'title') {
    const a = time * 0.06;
    camPos.set(Math.sin(a) * 38, 18, VILLAGE.z + Math.cos(a) * 38);
    camera.position.copy(camPos);
    camera.lookAt(0, 2, VILLAGE.z - 10);
    return;
  }
  const bossFight = !B.beaten && B.state !== 'sleep';
  const dist = camDist + (bossFight ? 4 : 0);
  const tx = P.x, ty = P.y + 1.6, tz = P.z;
  const want = new THREE.Vector3(
    tx + Math.sin(camYaw) * Math.cos(camPitch) * dist,
    ty + Math.sin(camPitch) * dist,
    tz + Math.cos(camYaw) * Math.cos(camPitch) * dist,
  );
  want.y = Math.max(want.y, groundY(want.x, want.z) + 1);
  camPos.lerp(want, 1 - Math.exp(-dt * 10));
  camera.position.copy(camPos);
  if (shake > 0) {
    camera.position.x += rand(-1, 1) * shake * 0.35;
    camera.position.y += rand(-1, 1) * shake * 0.35;
    shake = Math.max(0, shake - dt * 1.8);
  }
  camera.lookAt(tx, ty, tz);
}

// =====================================================================
// Main loop
// =====================================================================
let last = performance.now();
let saveT = 0, stepT = 0;
function loop(now: number) {
  const realDt = Math.min(0.05, (now - last) / 1000);
  last = now;
  time += realDt;
  let dt = realDt;
  if (freeze > 0) { freeze -= realDt; dt = realDt * 0.05; }

  world.update(time);
  if (mode !== 'title') {
    if (mode === 'play' || mode === 'dead' || mode === 'victory') {
      updatePlayer(dt);
      for (let i = enemies.length - 1; i >= 0; i--) if (enemies[i]) updateEnemy(enemies[i], dt);
      updateBoss(dt);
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
        let boom = f.life <= 0 || groundY(f.x, f.z) > f.y - 0.2;
        for (const e of enemies) if (e.state !== 'dead' && Math.hypot(e.x - f.x, e.z - f.z) < e.T.r + 0.5) boom = true;
        if (!B.beaten && B.state !== 'sleep' && Math.hypot(B.x - f.x, B.z - f.z) < 2.4) boom = true;
        if (boom) { explode(f); fireballs.splice(i, 1); }
      }
      // Respawn monsters
      for (const z of zones) {
        const count = enemies.filter((e) => e.zone === z && e.state !== 'dead').length;
        if (count < z.max) { z.timer += dt; if (z.timer > 14) { z.timer = 0; spawn(z); } }
      }
      saveT += dt;
      if (saveT > 8 && mode === 'play') { saveT = 0; save(); }
    }
    updateNPCs(dt);
    if (mode === 'dialog') updateDialog(realDt);
    updateHUD(realDt);
  }
  updateSky(realDt);
  setMusic(mode === 'title' ? 'adventure' : !B.beaten && B.state !== 'sleep' ? 'boss' : night > 0.6 ? 'night' : 'adventure');
  musicTick();
  sparks.update(realDt);
  dust.update(realDt);
  updateCamera(realDt);

  // Floating numbers
  for (let i = floats.length - 1; i >= 0; i--) {
    const f = floats[i];
    f.t += realDt;
    const [x, y, vis] = project(f.x, f.y + f.t * 1.3, f.z);
    f.el.style.transform = `translate(${x}px, ${y}px) translate(-50%, -50%) scale(${f.t < 0.1 ? 1.4 - f.t * 4 : 1})`;
    f.el.style.opacity = vis ? String(Math.max(0, 1 - Math.max(0, f.t - 0.5) * 2.5)) : '0';
    if (f.t > 0.9) { f.el.remove(); floats.splice(i, 1); }
  }
  renderer.render(scene, camera);
  requestAnimationFrame(loop);
}

showTitle();
requestAnimationFrame(loop);
addEventListener('beforeunload', save);
document.addEventListener('visibilitychange', () => { if (document.hidden) save(); });

// Test hook: only active when the page address has ?debug
if (new URLSearchParams(location.search).has('debug')) {
  Object.assign(window, { game: { P, B, enemies, npcs, setStage, startGame, get mode() { return mode; } } });
}
