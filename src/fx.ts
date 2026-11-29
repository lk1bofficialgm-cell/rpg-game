// Particles, sound effects and music.
import * as THREE from 'three';

// ---------- Particles ----------
interface P { x: number; y: number; z: number; vx: number; vy: number; vz: number; life: number; max: number; size: number; grav: number; r: number; g: number; b: number }

export class Particles {
  private list: P[] = [];
  private mesh: THREE.InstancedMesh;
  private m = new THREE.Matrix4();
  private c = new THREE.Color();
  private readonly max: number;
  private boost = 1;
  constructor(scene: THREE.Scene, max = 900, glow = true) {
    this.max = max;
    const mat = new THREE.MeshBasicMaterial({
      transparent: true, depthWrite: false, blending: glow ? THREE.AdditiveBlending : THREE.NormalBlending, toneMapped: false,
    });
    this.boost = glow ? 2.5 : 1;
    this.mesh = new THREE.InstancedMesh(new THREE.IcosahedronGeometry(1, 0), mat, max);
    this.mesh.instanceColor = new THREE.InstancedBufferAttribute(new Float32Array(max * 3), 3);
    this.mesh.frustumCulled = false;
    this.mesh.count = 0;
    scene.add(this.mesh);
  }
  burst(x: number, y: number, z: number, color: THREE.ColorRepresentation, n: number, speed = 4, size = 0.12, life = 0.6, grav = -9, up = 2) {
    const c = new THREE.Color(color);
    for (let i = 0; i < n && this.list.length < this.max; i++) {
      const a = Math.random() * Math.PI * 2, e = Math.random() * 2 - 1;
      const s = speed * (0.3 + Math.random() * 0.7);
      this.list.push({
        x, y, z, vx: Math.cos(a) * Math.sqrt(1 - e * e) * s, vy: e * s + up, vz: Math.sin(a) * Math.sqrt(1 - e * e) * s,
        life: life * (0.6 + Math.random() * 0.6), max: life, size: size * (0.6 + Math.random() * 0.8), grav, r: c.r, g: c.g, b: c.b,
      });
    }
  }
  ring(x: number, y: number, z: number, color: THREE.ColorRepresentation, n: number, speed: number, size = 0.15, life = 0.6) {
    const c = new THREE.Color(color);
    for (let i = 0; i < n && this.list.length < this.max; i++) {
      const a = (i / n) * Math.PI * 2;
      this.list.push({ x, y, z, vx: Math.cos(a) * speed, vy: 0.5, vz: Math.sin(a) * speed, life, max: life, size, grav: 0, r: c.r, g: c.g, b: c.b });
    }
  }
  update(dt: number) {
    let n = 0;
    for (let i = this.list.length - 1; i >= 0; i--) {
      const p = this.list[i];
      p.life -= dt;
      if (p.life <= 0) { this.list[i] = this.list[this.list.length - 1]; this.list.pop(); continue; }
      p.vy += p.grav * dt;
      p.x += p.vx * dt; p.y += p.vy * dt; p.z += p.vz * dt;
      p.vx *= 0.97; p.vz *= 0.97;
    }
    for (const p of this.list) {
      const k = Math.max(0.01, p.life / p.max);
      const s = p.size * (0.4 + k * 0.6);
      this.m.makeScale(s, s, s).setPosition(p.x, p.y, p.z);
      this.mesh.setMatrixAt(n, this.m);
      this.mesh.setColorAt(n, this.c.setRGB(p.r * k * this.boost, p.g * k * this.boost, p.b * k * this.boost));
      n++;
    }
    this.mesh.count = n;
    this.mesh.instanceMatrix.needsUpdate = true;
    if (this.mesh.instanceColor) this.mesh.instanceColor.needsUpdate = true;
  }
}

// ---------- Sound ----------
let ac: AudioContext | null = null;
let master: GainNode | null = null;
let musicBus: GainNode | null = null;
let noiseBuf: AudioBuffer | null = null;
let muted = false;
try { muted = localStorage.getItem('embervale-muted') === '1'; } catch { /* ignore */ }

export function audioStart() {
  try {
    if (!ac) {
      ac = new AudioContext();
      master = ac.createGain();
      master.gain.value = muted ? 0 : 0.6;
      master.connect(ac.destination);
      musicBus = ac.createGain();
      musicBus.gain.value = 0.35;
      musicBus.connect(master);
      noiseBuf = ac.createBuffer(1, ac.sampleRate, ac.sampleRate);
      const d = noiseBuf.getChannelData(0);
      for (let i = 0; i < d.length; i++) d[i] = Math.random() * 2 - 1;
    }
    if (ac.state === 'suspended') void ac.resume();
  } catch { /* no audio */ }
}
export function isMuted() { return muted; }
export function toggleMute() {
  muted = !muted;
  try { localStorage.setItem('embervale-muted', muted ? '1' : '0'); } catch { /* ignore */ }
  if (master && ac) master.gain.setTargetAtTime(muted ? 0 : 0.6, ac.currentTime, 0.05);
  return muted;
}

function tone(freq: number, len: number, type: OscillatorType, vol = 0.2, slide = 0, when = 0, bus?: GainNode | null) {
  if (!ac || !master) return;
  const t = ac.currentTime + when;
  const o = ac.createOscillator(), g = ac.createGain();
  o.type = type;
  o.frequency.setValueAtTime(freq, t);
  if (slide) o.frequency.exponentialRampToValueAtTime(Math.max(20, freq * slide), t + len);
  g.gain.setValueAtTime(0.0001, t);
  g.gain.exponentialRampToValueAtTime(vol, t + 0.01);
  g.gain.exponentialRampToValueAtTime(0.0001, t + len);
  o.connect(g).connect(bus ?? master);
  o.start(t);
  o.stop(t + len + 0.05);
}
function noise(len: number, vol: number, freq: number, q = 1, slideTo = 0) {
  if (!ac || !master || !noiseBuf) return;
  const t = ac.currentTime;
  const s = ac.createBufferSource();
  s.buffer = noiseBuf;
  const f = ac.createBiquadFilter();
  f.type = 'bandpass';
  f.Q.value = q;
  f.frequency.setValueAtTime(freq, t);
  if (slideTo) f.frequency.exponentialRampToValueAtTime(slideTo, t + len);
  const g = ac.createGain();
  g.gain.setValueAtTime(vol, t);
  g.gain.exponentialRampToValueAtTime(0.0001, t + len);
  s.connect(f).connect(g).connect(master);
  s.start(t);
  s.stop(t + len);
}

export const sfx = {
  swing: () => noise(0.18, 0.35, 900, 2, 3000),
  hit: () => { noise(0.12, 0.5, 1800, 1); tone(140, 0.12, 'square', 0.15, 0.5); },
  crit: () => { noise(0.15, 0.6, 2500, 1); tone(880, 0.15, 'triangle', 0.15, 1.5); },
  hurt: () => { tone(220, 0.25, 'sawtooth', 0.18, 0.4); noise(0.15, 0.3, 600); },
  roll: () => noise(0.25, 0.25, 400, 1, 150),
  fire: () => { tone(200, 0.35, 'sawtooth', 0.12, 3); noise(0.35, 0.2, 800, 1, 2000); },
  boom: () => { noise(0.6, 0.7, 300, 0.7, 60); tone(80, 0.5, 'sine', 0.4, 0.4); },
  heal: () => [523, 659, 784, 1047].forEach((f, i) => tone(f, 0.25, 'sine', 0.12, 1, i * 0.07)),
  level: () => [523, 659, 784, 1047, 1319].forEach((f, i) => tone(f, 0.35, 'triangle', 0.15, 1, i * 0.09)),
  coin: () => { tone(988, 0.08, 'square', 0.08); tone(1319, 0.2, 'square', 0.08, 1, 0.07); },
  ui: () => tone(660, 0.06, 'square', 0.06),
  talk: () => tone(440 + Math.random() * 200, 0.04, 'square', 0.03),
  roar: () => { tone(70, 1.2, 'sawtooth', 0.35, 0.6); noise(1.0, 0.5, 200, 0.5, 80); },
  quest: () => [392, 523, 659].forEach((f, i) => tone(f, 0.4, 'triangle', 0.13, 1, i * 0.12)),
  step: () => noise(0.05, 0.05, 300, 1),
  clang: () => { tone(1400, 0.18, 'square', 0.07, 0.7); tone(2100, 0.12, 'triangle', 0.06); noise(0.1, 0.35, 4000, 2); },
};

// ---------- Music: a gentle adventure loop, and a tense boss loop ----------
const ADVENTURE = [
  // chord roots (MIDI) per bar, melody notes chosen from the scale
  [57, 64], [53, 60], [48, 55], [55, 62],
];
const SCALE = [57, 60, 62, 64, 67, 69, 72, 74, 76];
const BOSS_BASS = [45, 45, 48, 45, 50, 45, 48, 44];
const midi = (n: number) => 440 * Math.pow(2, (n - 69) / 12);
let musicMode: 'off' | 'adventure' | 'boss' | 'night' | 'dungeon' = 'off';
const DUNGEON_SCALE = [45, 48, 50, 51, 55, 56, 57, 60];
let nextNote = 0, step = 0;
export function setMusic(m: typeof musicMode) {
  if (musicMode !== m) { musicMode = m; step = 0; }
}
export function musicTick() {
  if (!ac || musicMode === 'off') return;
  const beat = musicMode === 'boss' ? 0.16 : 0.32;
  if (nextNote < ac.currentTime) nextNote = ac.currentTime + 0.05;
  while (nextNote < ac.currentTime + 0.2) {
    const when = nextNote - ac.currentTime;
    if (musicMode === 'boss') {
      const n = BOSS_BASS[Math.floor(step / 2) % 8];
      tone(midi(n - 12), beat * 0.9, 'sawtooth', 0.12, 1, when, musicBus);
      if (step % 4 === 0) tone(60, 0.15, 'sine', 0.3, 0.5, when, musicBus);
      if (step % 8 === 6) tone(midi(n + 12 + (step % 16 === 6 ? 3 : 7)), beat * 2, 'square', 0.04, 1, when, musicBus);
    } else if (musicMode === 'dungeon') {
      if (step % 16 === 0) { tone(midi(33), beat * 15, 'sawtooth', 0.05, 1, when, musicBus); tone(midi(40), beat * 15, 'sine', 0.05, 1, when, musicBus); }
      if (step % 2 === 0 && Math.random() < 0.35) tone(midi(DUNGEON_SCALE[Math.floor(Math.random() * DUNGEON_SCALE.length)]), beat * 3, 'triangle', 0.05, 1, when, musicBus);
      if (step % 32 === 24) tone(midi(69), beat * 6, 'sine', 0.025, 0.5, when, musicBus);
    } else {
      const bar = Math.floor(step / 8) % 4;
      const [root, fifth] = ADVENTURE[bar];
      if (step % 8 === 0) {
        tone(midi(root - 12), beat * 7, 'triangle', 0.1, 1, when, musicBus);
        tone(midi(fifth), beat * 7, 'sine', 0.04, 1, when, musicBus);
      }
      const night = musicMode === 'night';
      if (Math.random() < (night ? 0.3 : 0.55)) {
        const note = SCALE[Math.floor(Math.random() * SCALE.length)] + (night ? -12 : 0);
        tone(midi(note), beat * 1.8, 'triangle', night ? 0.05 : 0.07, 1, when, musicBus);
      }
    }
    nextNote += beat;
    step++;
  }
}
