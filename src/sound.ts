// Embervale sound: every effect and every note is synthesised here with the Web Audio API (no samples, no network).
// Grim set (Dec 2026): weighted swings and impacts per class and skill, hits by material, dry iron UI clicks,
// slow modal music with drones and distant bells, and a master bus with a compressor and a soft clipper for headroom.
//
// Public API (re-exported by fx.ts):
//   audioStart() / isMuted() / toggleMute() / setVolume(v) / getVolume()
//   sfx.<name>()                       the old names still work (swing, hit, boom, ui...), now grim
//   sfx.skill(cls, slot, phase, arg)    a class skill's sound at one phase: 'start' | 'tell' | 'land' | 'hit' | 'miss' | 'end' | 'up' | 'parry'
//   sfx.hit(material, crit)             'flesh' | 'bone' | 'armour' | 'stone'
//   sfx.loot(rarity) / pickup(rarity) / potion() / death() / block(cls) / parry() / guard(cls)
//   sfx.uiMove / uiConfirm / uiCancel / uiEquip / uiError / uiTab
//   kitSfx + kitSound                   the class kit (heroskills.ts) calls generic names; these route them to the skill that is playing
//   setMusic(mode) / musicTick()        modes: adventure, night, dungeon, boss
//   soundProbe(fn)                      main.ts tells us class, guard and lantern state each frame (for the guard-up sound and the lantern loop)
import { MOVE_TIMING } from './moves';

type Cls = 'warrior' | 'mage' | 'reaper';
export type Material = 'flesh' | 'bone' | 'armour' | 'stone';
export type Phase = 'start' | 'tell' | 'land' | 'hit' | 'miss' | 'end' | 'up' | 'parry';

// ---------------------------------------------------------------------------------------------------------------
// Graph
// ---------------------------------------------------------------------------------------------------------------
interface Out { ac: BaseAudioContext; sfx: AudioNode; music: AudioNode; rev: AudioNode; white: AudioBuffer; brown: AudioBuffer; live: boolean }
const MASTER = 0.6, MUSIC = 0.35;
/** Chrome's compressor adds its own make-up gain; this trims it back so quiet sounds stay where they were. */
const TRIM = 0.62;
let ac: AudioContext | null = null;
let master: GainNode | null = null;
let musicBus: GainNode | null = null;
let live: Out | null = null;
/** where sounds are written right now: the live context, or an offline one while the test renders */
let O: Out | null = null;
let muted = false, volume = 1;
try { muted = localStorage.getItem('embervale-muted') === '1'; } catch { /* ignore */ }
try { const v = Number(localStorage.getItem('embervale-volume')); if (localStorage.getItem('embervale-volume') !== null && v >= 0 && v <= 1) volume = v; } catch { /* ignore */ }

const bufCache = new Map<string, AudioBuffer>();
function noiseBuffers(c: BaseAudioContext) {
  const sr = c.sampleRate, len = sr * 2;
  let white = bufCache.get(`w${sr}`), brown = bufCache.get(`b${sr}`), ir = bufCache.get(`r${sr}`);
  if (!white || !brown || !ir) {
    white = c.createBuffer(1, len, sr); brown = c.createBuffer(1, len, sr);
    const w = white.getChannelData(0), b = brown.getChannelData(0);
    let last = 0, peak = 0;
    for (let i = 0; i < len; i++) { w[i] = Math.random() * 2 - 1; last = (last + 0.02 * w[i]) / 1.02; b[i] = last; peak = Math.max(peak, Math.abs(last)); }
    for (let i = 0; i < len; i++) b[i] /= peak;
    // the brown loop must not jump where it wraps: fade both ends into each other
    const x = Math.floor(sr * 0.05);
    for (let i = 0; i < x; i++) { const k = i / x; b[len - x + i] = b[len - x + i] * (1 - k) + b[i] * k; }
    // a dark 1.7 s room: decaying noise, low-passed by a running average
    const n = Math.floor(sr * 1.7);
    ir = c.createBuffer(2, n, sr);
    for (let ch = 0; ch < 2; ch++) {
      const d = ir.getChannelData(ch);
      let lp = 0;
      for (let i = 0; i < n; i++) { const k = i / n; lp += ((Math.random() * 2 - 1) - lp) * (0.35 - k * 0.25); d[i] = lp * Math.pow(1 - k, 2.6) * (i < sr * 0.012 ? i / (sr * 0.012) : 1); }
    }
    bufCache.set(`w${sr}`, white); bufCache.set(`b${sr}`, brown); bufCache.set(`r${sr}`, ir);
  }
  return { white, brown, ir };
}
/** master gain -> compressor -> trim -> soft clipper -> speakers; the sfx and music buses and a dark room send feed it. */
function buildOut(c: BaseAudioContext, isLive: boolean): { out: Out; master: GainNode; music: GainNode } {
  const { white, brown, ir } = noiseBuffers(c);
  const m = c.createGain();
  m.gain.value = isLive ? (muted ? 0 : MASTER * volume) : MASTER;
  const comp = c.createDynamicsCompressor();
  comp.threshold.value = -10; comp.knee.value = 6; comp.ratio.value = 5; comp.attack.value = 0.002; comp.release.value = 0.22;
  const trim = c.createGain(); trim.gain.value = TRIM;
  const clip = c.createWaveShaper();
  const curve = new Float32Array(2049);
  for (let i = 0; i < curve.length; i++) {
    const x = (i / 1024) - 1, a = Math.abs(x);
    curve[i] = Math.sign(x) * (a <= 0.8 ? a : 0.8 + 0.19 * Math.tanh((a - 0.8) / 0.19));
  }
  clip.curve = curve;
  m.connect(comp).connect(trim).connect(clip).connect(c.destination);
  const s = c.createGain(); s.connect(m);
  const mu = c.createGain(); mu.gain.value = MUSIC; mu.connect(m);
  const conv = c.createConvolver(); conv.normalize = true; conv.buffer = ir;
  const wet = c.createGain(); wet.gain.value = 0.5;
  conv.connect(wet).connect(m);
  return { out: { ac: c, sfx: s, music: mu, rev: conv, white, brown, live: isLive }, master: m, music: mu };
}

export function audioStart() {
  try {
    if (!ac) {
      ac = new AudioContext();
      const g = buildOut(ac, true);
      live = g.out; master = g.master; musicBus = g.music;
      O = live;
    }
    if (ac.state === 'suspended') void ac.resume();
  } catch { /* no audio */ }
}
export function isMuted() { return muted; }
function applyMaster() { if (master && ac) master.gain.setTargetAtTime(muted ? 0 : MASTER * volume, ac.currentTime, 0.05); }
export function toggleMute() {
  muted = !muted;
  try { localStorage.setItem('embervale-muted', muted ? '1' : '0'); } catch { /* ignore */ }
  applyMaster();
  return muted;
}
/** 0..1, multiplies the master level; kept between visits. */
export function setVolume(v: number) {
  volume = Math.max(0, Math.min(1, v));
  try { localStorage.setItem('embervale-volume', String(volume)); } catch { /* ignore */ }
  applyMaster();
}
export function getVolume() { return volume; }
void musicBus;

// ---------------------------------------------------------------------------------------------------------------
// Primitives. Every one takes an absolute start time `t` in the target context's clock.
// ---------------------------------------------------------------------------------------------------------------
let voices = 0;
const MAX_VOICES = 90;
const rnd = (a: number, b: number) => a + Math.random() * (b - a);
const vr = (x: number, p = 0.05) => x * (1 + rnd(-p, p));
const now = () => (O ? O.ac.currentTime : 0);
function track(src: AudioScheduledSourceNode) { if (O?.live) { voices++; src.onended = () => { voices--; }; } }
/** gain envelope: 0 -> vol in `a`, optional hold, exponential fall to silence at t + len */
function env(g: GainNode, t: number, a: number, vol: number, len: number, hold = 0) {
  const v = Math.max(0.0002, vol);
  g.gain.setValueAtTime(0, t);
  g.gain.linearRampToValueAtTime(v, t + Math.max(0.001, a));
  if (hold > 0) g.gain.setValueAtTime(v, t + a + hold);
  g.gain.exponentialRampToValueAtTime(0.0001, t + Math.max(len, a + hold + 0.01));
  g.gain.setValueAtTime(0, t + Math.max(len, a + hold + 0.01) + 0.005);
}
function sendTo(g: AudioNode, amt: number) {
  if (!O || amt <= 0) return;
  const s = O.ac.createGain(); s.gain.value = amt;
  g.connect(s).connect(O.rev);
}
interface Opt { a?: number; dest?: AudioNode; send?: number; hold?: number; glide?: number }
/** one oscillator with a pitch glide f0 -> f1 */
function osc(t: number, type: OscillatorType, f0: number, f1: number, len: number, vol: number, o: Opt = {}) {
  if (!O) return;
  const c = O.ac, s = c.createOscillator(), g = c.createGain();
  s.type = type;
  s.frequency.setValueAtTime(f0, t);
  if (f1 !== f0) s.frequency.exponentialRampToValueAtTime(Math.max(15, f1), t + (o.glide ?? len));
  env(g, t, o.a ?? 0.003, vol, len, o.hold);
  s.connect(g).connect(o.dest ?? O.sfx);
  sendTo(g, o.send ?? 0);
  track(s);
  s.start(t); s.stop(t + len + 0.03);
}
interface NOpt extends Opt { q?: number; type?: BiquadFilterType; brown?: boolean; fp?: number; peak?: number; loop?: boolean }
/** filtered noise; the filter sweeps f0 -> (fp at `peak`) -> f1 */
function nz(t: number, len: number, vol: number, f0: number, f1 = f0, o: NOpt = {}) {
  if (!O) return;
  const c = O.ac, s = c.createBufferSource(), f = c.createBiquadFilter(), g = c.createGain();
  s.buffer = o.brown ? O.brown : O.white;
  s.loop = true;
  f.type = o.type ?? 'bandpass';
  f.Q.value = o.q ?? 1;
  f.frequency.setValueAtTime(f0, t);
  if (o.fp) { const pk = o.peak ?? 0.5; f.frequency.exponentialRampToValueAtTime(o.fp, t + len * pk); if (f1 !== o.fp) f.frequency.exponentialRampToValueAtTime(f1, t + len); }
  else if (f1 !== f0) f.frequency.exponentialRampToValueAtTime(f1, t + len);
  env(g, t, o.a ?? 0.002, vol, len, o.hold);
  s.connect(f).connect(g).connect(o.dest ?? O.sfx);
  sendTo(g, o.send ?? 0);
  track(s);
  s.start(t, Math.random() * 1.5); s.stop(t + len + 0.03);
}
/** a whoosh: band-passed noise that swells to its loudest at `peak` (0..1 of len) while the band sweeps up, then falls away */
function whoosh(t: number, len: number, vol: number, f0: number, fp: number, f1: number, q = 1.4, peak = 0.6, o: Opt = {}) {
  if (!O) return;
  const c = O.ac, s = c.createBufferSource(), f = c.createBiquadFilter(), g = c.createGain();
  s.buffer = O.white; s.loop = true;
  f.type = 'bandpass'; f.Q.value = q;
  f.frequency.setValueAtTime(f0, t);
  f.frequency.exponentialRampToValueAtTime(fp, t + len * peak);
  f.frequency.exponentialRampToValueAtTime(f1, t + len);
  g.gain.setValueAtTime(0, t);
  g.gain.linearRampToValueAtTime(vol * 0.25, t + len * peak * 0.55);
  g.gain.linearRampToValueAtTime(vol, t + len * peak);
  g.gain.exponentialRampToValueAtTime(0.0001, t + len);
  g.gain.setValueAtTime(0, t + len + 0.005);
  s.connect(f).connect(g).connect(o.dest ?? O.sfx);
  sendTo(g, o.send ?? 0);
  track(s);
  s.start(t, Math.random() * 1.5); s.stop(t + len + 0.03);
}
/** a short metallic click (iron, chain links, debris) */
function click(t: number, f: number, vol: number, len = 0.012, q = 5, o: Opt = {}) { nz(t, len, vol, f, f, { q, a: 0.0008, ...o }); }
/** FM metal: inharmonic ratio gives clank, anvil, chime; the index falls as it rings */
function metal(t: number, f: number, ratio: number, idx: number, len: number, vol: number, o: Opt = {}) {
  if (!O) return;
  const c = O.ac, car = c.createOscillator(), mod = c.createOscillator(), mg = c.createGain(), g = c.createGain();
  car.frequency.value = f; mod.frequency.value = f * ratio;
  mg.gain.setValueAtTime(f * idx, t);
  mg.gain.exponentialRampToValueAtTime(Math.max(1, f * idx * 0.15), t + len);
  mod.connect(mg).connect(car.frequency);
  env(g, t, o.a ?? 0.001, vol, len, o.hold);
  car.connect(g).connect(o.dest ?? O.sfx);
  sendTo(g, o.send ?? 0);
  track(car);
  car.start(t); mod.start(t); car.stop(t + len + 0.03); mod.stop(t + len + 0.03);
}
/** a cast bell: a few inharmonic partials (hum, prime, minor third, fifth, nominal), the low ones ring longest */
const BELL = [[0.5, 0.5, 1], [1, 1, 0.8], [1.19, 0.55, 0.6], [1.5, 0.32, 0.45], [2, 0.42, 0.4], [2.52, 0.18, 0.28], [3.01, 0.12, 0.2]];
function bell(t: number, f: number, vol: number, len: number, o: Opt & { parts?: number } = {}) {
  const n = o.parts ?? BELL.length;
  for (let i = 0; i < n; i++) { const [r, a, d] = BELL[i]; osc(t, 'sine', f * r, f * r, len * d, vol * a, { a: 0.002, dest: o.dest, send: o.send }); }
  click(t, Math.min(6000, f * 4), vol * 0.35, 0.01, 3, { dest: o.dest });
}
/** a burst of tiny clicks spread over a span: debris, crackling cinders, chain links */
function scatter(t: number, n: number, span: number, f0: number, f1: number, vol: number, fall = true, o: Opt = {}) {
  for (let i = 0; i < n; i++) {
    const k = Math.pow(Math.random(), fall ? 1.6 : 1);
    click(t + k * span, rnd(f0, f1), vol * (fall ? 1 - k * 0.7 : rnd(0.5, 1)), rnd(0.008, 0.03), rnd(3, 8), o);
  }
}
/** a sub-heavy thump: the body of every impact */
function thump(t: number, f0: number, f1: number, len: number, vol: number, o: Opt = {}) { osc(t, 'sine', f0, f1, len, vol, { a: 0.002, glide: len * 0.6, ...o }); }

// ---------------------------------------------------------------------------------------------------------------
// The sound book. Each takes its start time; optional args after.
// ---------------------------------------------------------------------------------------------------------------
/** where the blade should be loudest: the move's hit moment (MOVE_TIMING), in real seconds after the call */
function hitAt(cls: Cls, clip: string, rate = 1, fb = 0.22): number {
  const m = (MOVE_TIMING as Record<string, Record<string, { hits: number[]; speed: number } | undefined>>)[cls]?.[clip];
  return (m && m.hits.length ? m.hits[0] / m.speed : fb) / rate;
}
/** start time so a whoosh of `len` peaking at `peak` crests at `hit` */
const align = (t: number, hit: number, len: number, peak: number) => t + Math.max(0, hit - len * peak);

// --- warrior ---
/** three sword cuts that rise: 0 light, 1 heavier with a low layer, 2 the rising finisher with a sub swell */
function swordCut(t: number, i = 0, hit = -1) {
  const L = [0.18, 0.21, 0.32][i], V = [0.3, 0.38, 0.48][i], pk = 0.58;
  const s = hit < 0 ? t : align(t, hit, L, pk);
  whoosh(s, L, vr(V), [800, 650, 380][i], vr([2400, 2700, 3300][i]), [1500, 1500, 1900][i], 1.6, pk);
  if (i >= 1) whoosh(s, L * 1.05, V * (i === 2 ? 0.55 : 0.35), 200, 650, 300, 1.1, pk);
  if (i === 2) osc(s, 'sine', 55, 95, L, 0.22, { a: L * pk });
  osc(s + L * pk - 0.01, 'sine', vr(3400), 2700, 0.09, [0.018, 0.024, 0.035][i], { a: 0.004 }); // the steel's thin ring
}
/** heavy overhead chop: the leap and the long downswing of the ground slam (peaks at the hit) */
function chop(t: number, hit = 0.42) {
  nz(t, 0.12, 0.14, 500, 300, { type: 'lowpass', a: 0.01 }); // armour and cloth as he crouches
  const L = 0.42, s = align(t, hit, L, 0.78);
  whoosh(s, L, vr(0.42), 260, 1900, 600, 1.2, 0.78);
  whoosh(s, L, 0.24, 110, 380, 160, 0.9, 0.8);
}
/** the ground slam lands: sub, crack, grit and falling debris */
function slamImpact(t: number) {
  thump(t, 82, 30, 0.52, 0.6);
  thump(t, 170, 55, 0.18, 0.36);
  nz(t, 0.36, 0.5, 3600, 240, { type: 'lowpass', q: 0.8, a: 0.001, send: 0.35 });
  nz(t, 0.24, 0.12, 2600, 2600, { type: 'highpass' });
  scatter(t + 0.06, 10, 0.5, 1400, 4200, 0.12);
}
/** whirl: a spinning whoosh whose rotation speeds up and swells for `dur`, then a braced stop */
function whirl(t: number, dur = 0.8) {
  if (!O) return;
  const c = O.ac, s = c.createBufferSource(), f = c.createBiquadFilter(), am = c.createGain(), g = c.createGain();
  const lfo = c.createOscillator(), lg = c.createGain(), lfo2 = c.createOscillator(), lg2 = c.createGain();
  s.buffer = O.white; s.loop = true;
  f.type = 'bandpass'; f.Q.value = 1.5;
  f.frequency.setValueAtTime(700, t); f.frequency.linearRampToValueAtTime(1400, t + dur);
  lfo.frequency.setValueAtTime(3.5, t); lfo.frequency.linearRampToValueAtTime(8, t + dur * 0.8);
  lg.gain.value = 0.45; am.gain.value = 0.55;
  lfo.connect(lg).connect(am.gain);
  lfo2.frequency.setValueAtTime(3.5, t); lfo2.frequency.linearRampToValueAtTime(8, t + dur * 0.8);
  lg2.gain.value = 420; lfo2.connect(lg2).connect(f.frequency);
  g.gain.setValueAtTime(0, t);
  g.gain.linearRampToValueAtTime(0.42, t + dur * 0.75);
  g.gain.setValueAtTime(0.42, t + dur * 0.86);
  g.gain.exponentialRampToValueAtTime(0.0001, t + dur + 0.12);
  s.connect(f).connect(am).connect(g).connect(O.sfx);
  track(s);
  s.start(t, Math.random()); lfo.start(t); lfo2.start(t);
  const e = t + dur + 0.15;
  s.stop(e); lfo.stop(e); lfo2.stop(e);
  whoosh(t, dur, 0.18, 120, 300, 180, 0.8, 0.8); // body
}
/** each blow of the whirl: a short steel shing that climbs */
function whirlAccent(t: number, n = 0) { metal(t, 1700 + n * 260, 1.41, 0.8, 0.12, 0.03); click(t, 3000, 0.08, 0.01); }
/** war cry: a formant growl that rises and breaks, then the shock ring */
function warCry(t: number) {
  if (!O) return;
  const c = O.ac, f1 = c.createBiquadFilter(), f2 = c.createBiquadFilter(), lp = c.createBiquadFilter(), g = c.createGain(), rough = c.createGain();
  const rl = c.createOscillator(), rg = c.createGain();
  f1.type = 'bandpass'; f1.frequency.value = 700; f1.Q.value = 5;
  f2.type = 'bandpass'; f2.frequency.value = 1150; f2.Q.value = 6;
  lp.type = 'lowpass'; lp.frequency.value = 2600;
  rough.gain.value = 0.6; rl.frequency.value = 31; rg.gain.value = 0.4; rl.connect(rg).connect(rough.gain);
  for (const d of [1, 1.008, 0.5]) {
    const o = c.createOscillator(); o.type = 'sawtooth';
    o.frequency.setValueAtTime(96 * d, t); o.frequency.linearRampToValueAtTime(132 * d, t + 0.16); o.frequency.linearRampToValueAtTime(104 * d, t + 0.6);
    o.connect(f1); o.connect(f2); track(o); o.start(t); o.stop(t + 0.66);
  }
  f1.connect(rough); f2.connect(rough);
  rough.connect(lp).connect(g).connect(O.sfx);
  env(g, t, 0.06, 0.55, 0.62, 0.3);
  rl.start(t); rl.stop(t + 0.66);
  nz(t, 0.55, 0.1, 1300, 1000, { q: 1, a: 0.08, hold: 0.25 }); // rasp
  thump(t + 0.3, 72, 34, 0.38, 0.45, { send: 0.3 });
  nz(t + 0.3, 0.36, 0.28, 900, 150, { type: 'lowpass', a: 0.002 });
}
/** charge: footfalls under a rising rumble, mail jingling, the air tearing at the end */
function charge(t: number) {
  nz(t, 0.5, 0.34, 200, 700, { type: 'lowpass', brown: true, a: 0.22, q: 0.8 });
  for (const d of [0.04, 0.17, 0.29, 0.4]) { thump(t + d, 115, 50, 0.08, 0.26); nz(t + d, 0.05, 0.12, 600, 600, { type: 'lowpass' }); }
  scatter(t, 6, 0.4, 2600, 5200, 0.05, false);
  whoosh(t + 0.12, 0.34, 0.18, 400, 1500, 900, 1.2, 0.7);
}
/** shield bash: a punch of air; on a hit a thud, a knock and a short iron ring */
function shieldBash(t: number, hit = true) {
  whoosh(t, 0.14, 0.2, 300, 1200, 700, 1.3, 0.7);
  if (!hit) return;
  const h = t + 0.09;
  thump(h, 150, 55, 0.16, 0.55);
  nz(h, 0.07, 0.42, 720, 720, { q: 2.5 });
  metal(h, 310, 2.76, 3, 0.34, 0.12);
  metal(h, 523, 1.41, 1.5, 0.2, 0.05);
}
/** roll: cloth and mail, a landing thud */
function warriorRoll(t: number) {
  nz(t, 0.28, 0.25, 900, 300, { type: 'lowpass', a: 0.04 });
  scatter(t + 0.02, 6, 0.24, 3000, 6000, 0.04, false);
  thump(t + 0.3, 120, 60, 0.08, 0.2);
}
/** raising a guard (shield, scythe shaft, ash ward) */
function guard(t: number, cls: Cls = 'warrior') {
  if (cls === 'mage') return wardUp(t);
  if (cls === 'reaper') { whoosh(t, 0.12, 0.1, 400, 1100, 600, 1.2, 0.6); click(t + 0.09, 1500, 0.1, 0.02, 4); return; }
  nz(t, 0.1, 0.12, 500, 350, { type: 'lowpass', a: 0.02 });
  metal(t + 0.06, 330, 2.76, 1.2, 0.12, 0.04);
}

// --- mage ---
/** cinder bolt thrown: a fwip, a hiss and crackling cinders; the third (heavy) one is bigger and lower */
function cinderCast(t: number, heavy = false) {
  const k = heavy ? 1.35 : 1;
  osc(t, 'sine', vr(260), 900, 0.12 * k, 0.16 * k, { a: 0.004 });
  nz(t, 0.22 * k, 0.26 * k, 1900, 650, { q: 1.2, a: 0.008 });
  scatter(t, heavy ? 9 : 6, 0.25 * k, 3000, 6500, 0.05);
  if (heavy) thump(t, 130, 60, 0.2, 0.24);
}
/** a cinder striking: a small pop and sizzle */
function cinderPop(t: number) { osc(t, 'sine', 420, 120, 0.06, 0.18); nz(t, 0.12, 0.16, 2600, 2600, { type: 'highpass' }); scatter(t, 3, 0.1, 3500, 6000, 0.04); }
/** the third bolt bursts */
function cinderBurst(t: number) {
  thump(t, 92, 40, 0.34, 0.46);
  nz(t, 0.4, 0.45, 2600, 200, { type: 'lowpass', a: 0.001, send: 0.25 });
  scatter(t + 0.02, 9, 0.42, 2500, 6000, 0.07);
}
/** pyre tell: a roar that climbs under the circle, crackle thickening, until it holds its breath */
function pyreTell(t: number, len = 0.62) {
  nz(t, len, 0.32, 200, 900, { brown: true, q: 0.8, a: len * 0.85 });
  osc(t, 'sawtooth', 55, 84, len, 0.07, { a: len * 0.8 });
  for (let i = 0; i < 10; i++) { const k = Math.sqrt((i + Math.random()) / 10); click(t + k * len * 0.92, rnd(2500, 6000), 0.03 + k * 0.05, 0.015, 5); }
}
/** pyre erupts: the biggest fire sound in the kit */
function pyreErupt(t: number) {
  thump(t, 66, 28, 0.56, 0.72);
  nz(t, 0.58, 0.55, 4200, 300, { type: 'lowpass', a: 0.002, send: 0.4 });
  nz(t, 0.58, 0.32, 420, 420, { brown: true, q: 0.7, a: 0.01 });
  scatter(t + 0.04, 14, 0.56, 2500, 6500, 0.07);
}
/** ash nova: the air drawn in, then the blast */
function novaGather(t: number, hit = 0.26) {
  const L = Math.max(0.12, Math.min(0.3, hit)), s = t + Math.max(0, hit - L);
  nz(s, L, 0.22, 400, 1700, { q: 1.2, a: L * 0.92 });
  osc(s, 'sine', 200, 520, L, 0.06, { a: L * 0.9 });
}
function novaBurst(t: number) {
  thump(t, 76, 32, 0.46, 0.62);
  nz(t, 0.46, 0.5, 5200, 380, { type: 'lowpass', a: 0.001, send: 0.4 });
  nz(t + 0.04, 0.5, 0.1, 1600, 1600, { type: 'highpass', a: 0.05 }); // ash hiss
  scatter(t + 0.03, 8, 0.45, 2500, 6000, 0.05);
}
function blinkOut(t: number) { nz(t, 0.14, 0.28, 3600, 480, { q: 1.4 }); osc(t, 'sine', 1000, 170, 0.12, 0.14); thump(t + 0.02, 95, 60, 0.06, 0.16); }
function blinkIn(t: number) { osc(t, 'sine', 170, 900, 0.1, 0.14); nz(t, 0.12, 0.25, 500, 3600, { q: 1.4 }); scatter(t + 0.04, 3, 0.1, 3000, 6000, 0.05); }
/** the ash ward goes up / takes a blow */
function wardUp(t: number) { osc(t, 'sine', 90, 140, 0.26, 0.24, { a: 0.05 }); nz(t, 0.36, 0.16, 900, 2500, { q: 1, a: 0.15 }); scatter(t + 0.05, 5, 0.3, 3000, 6000, 0.04, false); }
function wardHit(t: number) { thump(t, 112, 58, 0.2, 0.46); nz(t, 0.2, 0.3, 1200, 300, { type: 'lowpass' }); scatter(t, 6, 0.22, 2500, 6000, 0.06); }
/** kindle: ignition, crackle rising */
function kindle(t: number) {
  nz(t, 0.46, 0.3, 300, 2000, { q: 1, a: 0.08 });
  osc(t, 'sine', 150, 300, 0.42, 0.1, { a: 0.06 });
  scatter(t + 0.05, 10, 0.45, 2500, 6500, 0.05, false);
}
/** cinder lance: a searing line with a hard front */
function lance(t: number) {
  if (!O) return;
  const c = O.ac, f = c.createBiquadFilter(), g = c.createGain(), s = c.createOscillator();
  f.type = 'bandpass'; f.frequency.value = 1200; f.Q.value = 2;
  s.type = 'sawtooth'; s.frequency.setValueAtTime(230, t); s.frequency.exponentialRampToValueAtTime(105, t + 0.45);
  env(g, t, 0.004, 0.16, 0.46);
  s.connect(f).connect(g).connect(O.sfx); track(s); s.start(t); s.stop(t + 0.5);
  nz(t, 0.46, 0.32, 1900, 900, { type: 'highpass', a: 0.004, send: 0.2 });
  thump(t, 82, 40, 0.2, 0.34);
  scatter(t + 0.03, 8, 0.4, 2500, 6000, 0.05);
}

// --- scythe fighter (colder: glassy shimmer over long low whooshes) ---
function shimmer(t: number, vol: number, len = 0.3) { metal(t, vr(2100, 0.03), 1.5, 1, len, vol); metal(t + 0.01, vr(3150, 0.03), 1.5, 0.6, len * 0.7, vol * 0.5); }
/** scythe sweeps: longer and lower than the sword; the third is a big overhead reap */
function scytheSweep(t: number, i = 0, hit = -1) {
  const L = [0.3, 0.33, 0.46][i], V = [0.3, 0.36, 0.46][i], pk = 0.62;
  const s = hit < 0 ? t : align(t, hit, L, pk);
  whoosh(s, L, vr(V), [250, 220, 160][i], vr([1100, 1300, 1500][i]), [600, 650, 500][i], 1.2, pk);
  whoosh(s, L, V * 0.4, 110, 320, 150, 0.9, pk);
  if (i === 2) osc(s, 'sine', 50, 80, L, 0.2, { a: L * pk });
  shimmer(s + L * pk - 0.02, [0.018, 0.024, 0.034][i]);
}
/** reap spin: a full circle, the whoosh passing round the head */
function reapSpin(t: number, hit = 0.34) {
  if (!O) return;
  const L = 0.6, s = Math.max(t, t + hit - L * 0.55);
  const c = O.ac, src = c.createBufferSource(), f = c.createBiquadFilter(), g = c.createGain(), lfo = c.createOscillator(), lg = c.createGain();
  src.buffer = O.white; src.loop = true;
  f.type = 'bandpass'; f.Q.value = 1.3; f.frequency.value = 800;
  lfo.frequency.value = 4.2; lg.gain.value = 520; lfo.connect(lg).connect(f.frequency);
  g.gain.setValueAtTime(0, s); g.gain.linearRampToValueAtTime(0.44, s + L * 0.55); g.gain.exponentialRampToValueAtTime(0.0001, s + L); g.gain.setValueAtTime(0, s + L + 0.005);
  src.connect(f).connect(g).connect(O.sfx); track(src);
  src.start(s, Math.random()); lfo.start(s); src.stop(s + L + 0.03); lfo.stop(s + L + 0.03);
  whoosh(s, L, 0.2, 120, 320, 150, 0.9, 0.55);
  shimmer(s + L * 0.5, 0.03, 0.35);
}
/** hook thrown: a whoosh and the chain paying out */
function hookThrow(t: number) {
  whoosh(t, 0.2, 0.3, 500, 2200, 1200, 1.4, 0.55);
  for (let i = 0; i < 10; i++) click(t + 0.03 + i * 0.022, vr(3600, 0.1), 0.07, 0.014, 8);
}
/** hook bites and drags: a clank, then the ratchet of the chain winding in */
function hookBite(t: number) {
  metal(t, 420, 2.76, 2.5, 0.3, 0.13);
  thump(t, 140, 70, 0.1, 0.34);
  let d = 0.05, gap = 0.04;
  for (let i = 0; i < 12; i++) { click(t + d, vr(2500, 0.08), 0.08, 0.012, 7); d += gap; gap = Math.max(0.015, gap * 0.88); }
  nz(t + 0.04, 0.36, 0.14, 600, 400, { type: 'lowpass', brown: true, a: 0.04 });
}
/** leap: a rising whoosh as she goes up */
function leapWhoosh(t: number, hit = 0.42) {
  nz(t, 0.1, 0.12, 500, 300, { type: 'lowpass' });
  const L = 0.46, s = align(t, hit, L, 0.82);
  whoosh(s, L, 0.32, 200, 1500, 700, 1.2, 0.82);
  shimmer(s + L * 0.8, 0.025);
}
/** the cleave lands: sub, crack, cold glassy ring, debris */
function cleaveImpact(t: number) {
  thump(t, 76, 30, 0.46, 0.62);
  nz(t, 0.3, 0.5, 3000, 250, { type: 'lowpass', a: 0.001, send: 0.35 });
  metal(t, 1760, 1.414, 2, 0.5, 0.06, { send: 0.3 });
  metal(t + 0.01, 2640, 1.414, 1.2, 0.4, 0.03);
  scatter(t + 0.05, 7, 0.45, 1400, 4200, 0.1);
}
function sidestep(t: number) { nz(t, 0.12, 0.2, 900, 2200, { q: 1.2, a: 0.02 }); nz(t, 0.1, 0.1, 500, 500, { type: 'lowpass' }); }
/** the grave lantern wakes: a cold chime and a breath */
function lanternIgnite(t: number) {
  metal(t, 880, 3.5, 1.5, 0.8, 0.08, { send: 0.5 });
  metal(t + 0.05, 1320, 3.5, 1, 0.7, 0.05, { send: 0.5 });
  nz(t, 0.5, 0.12, 600, 1200, { q: 1, a: 0.2 });
  osc(t, 'sine', 110, 110, 0.6, 0.1, { a: 0.1 });
}
/** the lantern's drain: a beating cold drone with a breathing wind, seamless until stopped */
function lanternLoop(t: number): { stop(at?: number): void } {
  if (!O) return { stop() { /* no audio */ } };
  const c = O.ac, g = c.createGain(), dest = O.sfx;
  g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(1, t + 0.4);
  const a = c.createOscillator(), b = c.createOscillator(), n = c.createBufferSource(), f = c.createBiquadFilter(), ng = c.createGain(), ag = c.createGain(), bg = c.createGain();
  const lfo = c.createOscillator(), lg = c.createGain(), pulse = c.createOscillator(), pg = c.createGain(), amp = c.createGain();
  a.frequency.value = 98; b.frequency.value = 147.6; ag.gain.value = 0.05; bg.gain.value = 0.035;
  n.buffer = O.brown; n.loop = true; f.type = 'bandpass'; f.frequency.value = 700; f.Q.value = 3; ng.gain.value = 0.22;
  lfo.frequency.value = 0.3; lg.gain.value = 250; lfo.connect(lg).connect(f.frequency);
  pulse.frequency.value = 2; pg.gain.value = 0.3; amp.gain.value = 0.7; pulse.connect(pg).connect(amp.gain); // the drain ticks twice a second
  a.connect(ag).connect(amp); b.connect(bg).connect(amp); n.connect(f).connect(ng).connect(amp);
  amp.connect(g).connect(dest);
  const srcs = [a, b, n, lfo, pulse];
  for (const s of srcs) s.start(t);
  if (O.live) voices += 3;
  let done = false;
  return {
    stop(at?: number) {
      if (done) return; done = true;
      const e = at ?? c.currentTime;
      g.gain.cancelScheduledValues(e); g.gain.setValueAtTime(g.gain.value, e); g.gain.linearRampToValueAtTime(0, e + 0.35);
      for (const s of srcs) s.stop(e + 0.4);
      if (c === ac) voices -= 3;
    },
  };
}

// --- shared combat ---
const lastHit: Record<string, number> = {};
let hitWin = 0, hitN = 0;
/** a weapon or spell landing on a body. Several in one moment (an area skill) collapse to at most three. */
function hitMat(t: number, mat: Material = 'flesh', crit = false) {
  if (O?.live) {
    if (t - hitWin > 0.05) { hitWin = t; hitN = 0; }
    if (++hitN > 3 || t - (lastHit[mat] ?? -1) < 0.03) return;
    lastHit[mat] = t;
  }
  const k = (crit ? 1.2 : 1) * (hitN > 1 ? 0.7 : 1);
  if (mat === 'flesh') {
    thump(t, vr(150), 55, 0.09, 0.45 * k);
    nz(t, 0.1, 0.36 * k, vr(620), 340, { q: 1.5 });
    nz(t, 0.02, 0.14 * k, 2200, 2200, { type: 'highpass' });
  } else if (mat === 'bone') {
    nz(t, 0.05, 0.42 * k, vr(2200), 1800, { q: 3 });
    osc(t, 'triangle', vr(620), 420, 0.05, 0.18 * k);
    thump(t, 120, 60, 0.06, 0.22 * k);
    scatter(t + 0.02, 3, 0.12, 1800, 3200, 0.1 * k, false);
  } else if (mat === 'armour') {
    metal(t, vr(480, 0.04), 2.76, 2.5, 0.28, 0.13 * k);
    metal(t, vr(1150, 0.04), 1.41, 1.2, 0.18, 0.06 * k);
    nz(t, 0.02, 0.3 * k, 3500, 3500, { type: 'highpass' });
    thump(t, 130, 60, 0.07, 0.3 * k);
  } else {
    thump(t, 110, 45, 0.12, 0.46 * k);
    nz(t, 0.12, 0.4 * k, 1800, 400, { type: 'lowpass' });
    nz(t, 0.08, 0.08 * k, 3000, 3000, { type: 'highpass' });
  }
  if (crit) critLayer(t);
}
/** the crit layer: a sub kick and a bright shing over the material */
function critLayer(t: number) { thump(t, 72, 34, 0.2, 0.36); metal(t, 1900, 1.5, 1.2, 0.34, 0.06, { send: 0.2 }); nz(t, 0.03, 0.3, 4000, 4000, { type: 'highpass' }); }
function block(t: number, cls: Cls = 'warrior') {
  if (cls === 'mage') return wardHit(t);
  if (cls === 'reaper') { nz(t, 0.05, 0.36, 1400, 1400, { q: 4 }); osc(t, 'sine', 330, 300, 0.05, 0.15); metal(t, 700, 2.76, 1.5, 0.2, 0.06); thump(t, 130, 60, 0.08, 0.28); return; }
  thump(t, 140, 58, 0.12, 0.46);
  nz(t, 0.08, 0.36, 800, 800, { q: 2 });
  metal(t, 262, 2.76, 2, 0.26, 0.09);
}
/** parry: a bright ringing steel shing, unmistakable */
function parry(t: number) {
  metal(t, 1250, 1.41, 2.5, 0.55, 0.13, { send: 0.3 });
  metal(t, 1875, 2.0, 1.2, 0.4, 0.06);
  nz(t, 0.025, 0.32, 4000, 4000, { type: 'highpass' });
  thump(t, 160, 70, 0.08, 0.26);
}
function hurt(t: number) {
  thump(t, 120, 50, 0.12, 0.5);
  nz(t, 0.1, 0.3, 900, 900, { type: 'lowpass' });
  if (!O) return;
  const c = O.ac, s = c.createOscillator(), f = c.createBiquadFilter(), g = c.createGain(), p = vr(150, 0.08);
  s.type = 'sawtooth'; s.frequency.setValueAtTime(p, t + 0.01); s.frequency.exponentialRampToValueAtTime(p * 0.62, t + 0.2);
  f.type = 'bandpass'; f.frequency.value = 620; f.Q.value = 4;
  env(g, t + 0.01, 0.01, 0.17, 0.2);
  s.connect(f).connect(g).connect(O.sfx); track(s); s.start(t); s.stop(t + 0.24);
}
/** the hero falls: a heavy thud, armour clatter, a long falling drone */
function death(t: number) {
  thump(t, 90, 30, 0.6, 0.55);
  metal(t + 0.05, 380, 2.76, 2, 0.4, 0.08);
  scatter(t + 0.05, 6, 0.4, 2500, 5000, 0.07);
  if (!O) return;
  const c = O.ac, s = c.createOscillator(), f = c.createBiquadFilter(), g = c.createGain();
  s.type = 'sawtooth'; s.frequency.setValueAtTime(110, t); s.frequency.exponentialRampToValueAtTime(52, t + 1.1);
  f.type = 'lowpass'; f.frequency.value = 520;
  env(g, t, 0.1, 0.13, 1.15);
  s.connect(f).connect(g).connect(O.sfx); sendTo(g, 0.5); track(s); s.start(t); s.stop(t + 1.2);
}
/** level up: a deep bell toll over a bowed open fifth */
function levelUp(t: number) {
  bell(t, 110, 0.2, 1.6, { send: 0.45 });
  bell(t + 0.32, 165, 0.12, 1.3, { send: 0.45, parts: 5 });
  bowed(t + 0.05, 146.8, 1.4, 0.06, O?.sfx); bowed(t + 0.05, 220, 1.4, 0.05, O?.sfx);
}
/** loot drop: a thunk, and more ringing the rarer it is */
function loot(t: number, r = 0) {
  thump(t, 180, 90, 0.07, 0.25); nz(t, 0.05, 0.15, 800, 800, { type: 'lowpass' });
  if (r >= 1) metal(t + 0.05, 1175, 3, 0.8, 0.5, 0.05, { send: 0.3 });
  if (r >= 2) { bell(t + 0.04, 784, 0.06, 0.7, { parts: 4, send: 0.4 }); bell(t + 0.16, 932, 0.06, 0.7, { parts: 4, send: 0.4 }); }
  if (r >= 3) {
    bell(t, 73.4, 0.24, 1.4, { send: 0.5 });
    [1568, 1865, 2349, 2794].forEach((f, i) => metal(t + 0.2 + i * 0.07, f, 3, 0.6, 0.6, 0.035, { send: 0.5 }));
    osc(t, 'sine', 55, 55, 0.9, 0.16, { a: 0.3 });
  }
}
function pickup(t: number, r = 0) { nz(t, 0.06, 0.15, 700, 700, { type: 'lowpass' }); click(t + 0.03, 2600, 0.09, 0.015, 6); if (r >= 2) metal(t + 0.04, 1568, 3, 0.6, 0.3, 0.03); }
/** gold: two or three dull clinks, not a jingle */
function gold(t: number) { const n = Math.random() < 0.5 ? 2 : 3; for (let i = 0; i < n; i++) metal(t + i * rnd(0.04, 0.06), vr(2350, 0.08), 2.4, 1, 0.09, 0.05); }
/** potion: cork, three glugs, a warm swell */
function potion(t: number) {
  osc(t, 'sine', 720, 300, 0.03, 0.2); nz(t, 0.02, 0.14, 2000, 2000, { type: 'highpass' });
  for (let i = 0; i < 3; i++) { const s = t + 0.09 + i * 0.1; osc(s, 'sine', vr(210, 0.1), 330, 0.07, 0.12, { a: 0.01 }); }
  osc(t + 0.12, 'sine', 220, 220, 0.46, 0.05, { a: 0.18, send: 0.3 }); osc(t + 0.12, 'sine', 330, 330, 0.46, 0.035, { a: 0.18 });
}
function healSwell(t: number) { osc(t, 'sine', 196, 196, 0.6, 0.07, { a: 0.2 }); osc(t, 'sine', 294, 294, 0.6, 0.05, { a: 0.2 }); metal(t + 0.1, 784, 3, 0.5, 0.5, 0.03, { send: 0.4 }); }
function quest(t: number) { bell(t, 147, 0.1, 1.1, { parts: 5, send: 0.4 }); bell(t + 0.18, 220, 0.09, 1.0, { parts: 5, send: 0.4 }); }
function talk(t: number) { nz(t, 0.02, 0.04, vr(1200, 0.15), 1200, { q: 4 }); osc(t, 'sine', vr(300, 0.15), 260, 0.02, 0.02); }
/** an enemy roar (bosses): a low formant growl with rasp and sub */
function roar(t: number) {
  if (!O) return;
  const c = O.ac, f1 = c.createBiquadFilter(), f2 = c.createBiquadFilter(), g = c.createGain(), rough = c.createGain(), rl = c.createOscillator(), rg = c.createGain();
  f1.type = 'bandpass'; f1.frequency.value = 420; f1.Q.value = 4;
  f2.type = 'bandpass'; f2.frequency.value = 820; f2.Q.value = 5;
  rough.gain.value = 0.6; rl.frequency.value = 27; rg.gain.value = 0.4; rl.connect(rg).connect(rough.gain);
  for (const d of [1, 1.011]) {
    const o = c.createOscillator(); o.type = 'sawtooth';
    o.frequency.setValueAtTime(56 * d, t); o.frequency.linearRampToValueAtTime(66 * d, t + 0.25); o.frequency.linearRampToValueAtTime(46 * d, t + 0.95);
    o.connect(f1); o.connect(f2); track(o); o.start(t); o.stop(t + 1.0);
  }
  f1.connect(rough); f2.connect(rough); rough.connect(g).connect(O.sfx);
  env(g, t, 0.12, 0.6, 1.0, 0.4); sendTo(g, 0.3);
  rl.start(t); rl.stop(t + 1.0);
  nz(t, 0.9, 0.16, 700, 400, { q: 0.8, a: 0.15, hold: 0.3 });
  osc(t, 'sine', 45, 38, 0.9, 0.3, { a: 0.1 });
}
/** the big one (boss slam, explosions): the loudest sound in the game, the warning everything else stays under */
function boom(t: number) {
  thump(t, 62, 25, 0.7, 0.8);
  thump(t, 150, 50, 0.2, 0.36);
  nz(t, 0.6, 0.6, 3000, 160, { type: 'lowpass', q: 0.7, a: 0.001, send: 0.45 });
  scatter(t + 0.06, 10, 0.55, 1200, 3800, 0.1);
}
function fireball(t: number) { nz(t, 0.35, 0.28, 400, 1800, { q: 1, a: 0.04 }); osc(t, 'sawtooth', 110, 70, 0.35, 0.06, { a: 0.05 }); scatter(t, 6, 0.3, 3000, 6000, 0.05); }
function step(t: number, stone = false) {
  if (stone) { nz(t, 0.035, 0.07, vr(1800, 0.15), 1500, { q: 2 }); osc(t, 'sine', vr(220, 0.1), 160, 0.03, 0.04); }
  else { nz(t, 0.06, 0.08, vr(450, 0.15), 300, { type: 'lowpass' }); osc(t, 'sine', vr(140, 0.1), 90, 0.035, 0.05); }
}
/** a generic whoosh (enemy arrows, the old look's sword) */
function swing(t: number) { whoosh(t, 0.18, vr(0.3), 700, vr(2400), 1400, 1.5, 0.58); }
/** a generic dodge roll */
function roll(t: number) { nz(t, 0.25, 0.25, 700, 250, { type: 'lowpass', a: 0.03 }); }

// --- UI: short, dry, quiet, mechanical ---
function uiMove(t: number) { nz(t, 0.008, 0.08, 3000, 3000, { type: 'highpass' }); metal(t, 1800, 2.1, 0.6, 0.03, 0.025); }
function uiConfirm(t: number) { thump(t, 160, 70, 0.07, 0.15); nz(t, 0.03, 0.12, 1200, 1200, { q: 1.5 }); nz(t + 0.045, 0.006, 0.12, 3500, 3500, { type: 'highpass' }); }
function uiCancel(t: number) { nz(t, 0.006, 0.1, 3500, 3500, { type: 'highpass' }); thump(t + 0.03, 120, 60, 0.06, 0.14); nz(t + 0.03, 0.04, 0.08, 600, 600, { type: 'lowpass' }); }
function uiEquip(t: number) { nz(t, 0.1, 0.15, 500, 500, { q: 1, a: 0.02 }); metal(t + 0.06, 2200, 2.4, 0.8, 0.12, 0.05); thump(t + 0.06, 140, 70, 0.05, 0.12); }
function uiError(t: number) {
  for (const d of [0, 0.08]) {
    if (!O) return;
    const c = O.ac, s = c.createOscillator(), f = c.createBiquadFilter(), g = c.createGain();
    s.type = 'square'; s.frequency.value = 95; f.type = 'lowpass'; f.frequency.value = 420;
    env(g, t + d, 0.003, 0.12, 0.055);
    s.connect(f).connect(g).connect(O.sfx); track(s); s.start(t + d); s.stop(t + d + 0.08);
  }
}
function uiTab(t: number) { nz(t, 0.04, 0.08, 2500, 1200, { q: 0.8, a: 0.01 }); click(t + 0.035, 3000, 0.08, 0.008, 4); }

// ---------------------------------------------------------------------------------------------------------------
// Skill table: sfx.skill(cls, slot, phase, arg)
// ---------------------------------------------------------------------------------------------------------------
type Fn = (t: number, arg?: number) => void;
const SKILLS: Record<Cls, Partial<Record<string, Partial<Record<Phase, Fn>>>>> = {
  warrior: {
    attack: { start: (t, i = 0) => swordCut(t, i, hitAt('warrior', ['slash1', 'slash2', 'uppercut'][i])) },
    fire: { start: (t) => chop(t, hitAt('warrior', 'ground_slam', 1, 0.46)), land: slamImpact },
    whirl: { start: (t) => whirl(t, 0.8), hit: (t, n = 0) => whirlAccent(t, n) },
    cry: { start: warCry },
    charge: { start: charge, land: (t) => shieldBash(t, true), miss: (t) => shieldBash(t, false) },
    roll: { start: warriorRoll },
    block: { up: (t) => guard(t, 'warrior'), hit: (t) => block(t, 'warrior'), parry },
  },
  mage: {
    attack: { start: (t, h = 0) => cinderCast(t, h > 0), land: cinderBurst, hit: cinderPop },
    fire: { tell: (t) => pyreTell(t), land: pyreErupt },
    whirl: { start: (t) => novaGather(t, hitAt('mage', 'cast_nova', 1.25, 0.2)), land: novaBurst },
    cry: { start: kindle },
    charge: { start: lance, hit: cinderPop },
    roll: { start: blinkOut, end: blinkIn },
    block: { up: wardUp, hit: wardHit, parry: (t) => { wardHit(t); parry(t); } },
  },
  reaper: {
    attack: { start: (t, i = 0) => scytheSweep(t, i, hitAt('reaper', ['combo1', 'combo2', 'combo3'][i], 0.85, 0.3)) },
    fire: { start: (t) => reapSpin(t, hitAt('reaper', 'reap_spin', 1, 0.3)) },
    whirl: { start: hookThrow, land: hookBite },
    cry: { start: lanternIgnite },
    charge: { start: (t) => leapWhoosh(t, hitAt('reaper', 'leap_cleave', 1, 0.42)), land: cleaveImpact },
    roll: { start: sidestep },
    block: { up: (t) => guard(t, 'reaper'), hit: (t) => block(t, 'reaper'), parry },
  },
};

// ---------------------------------------------------------------------------------------------------------------
// Public sfx
// ---------------------------------------------------------------------------------------------------------------
/** play now on the live context (skips when there is none, or when too many voices ring already) */
/** the last sounds asked for (debug hook reads it) */
const played: string[] = [];
function note(s: string) { played.push(s); if (played.length > 300) played.shift(); }

// --- dopamine: bright, sweet, rising; the rewards should feel like a slot machine paying out ---
const PENTA = [0, 2, 4, 7, 9];
const note12 = (base: number, step: number) => base * Math.pow(2, (PENTA[step % 5] + 12 * Math.floor(step / 5)) / 12);
/** one coin landing in your purse; n climbs a pentatonic ladder so a shower of coins sings upwards */
function tink(t: number, n: number) {
  const f = note12(1046.5, Math.min(14, n));
  osc(t, 'sine', f, f, 0.22, 0.07, { send: 0.25 });
  osc(t, 'triangle', f * 2, f * 2, 0.08, 0.03);
  metal(t, f * 1.5, 3.5, 0.6, 0.12, 0.02);
}
/** a combo step: a short square blip, higher every hit */
function comboBlip(t: number, n: number) {
  const f = note12(523.25, Math.min(19, n));
  osc(t, 'square', f, f, 0.06, 0.025); osc(t, 'sine', f * 2, f * 2, 0.1, 0.03);
}
/** a hype word (DOUBLE KILL, AWESOME): a rising sweep into a bright major chord */
function hype(t: number, k: number) {
  whoosh(t, 0.3, 0.25, 300, 3000, 5000, 1.2, 0.8);
  const root = 261.63 * Math.pow(2, Math.min(6, k) / 12);
  [1, 1.26, 1.5, 2].forEach((m, i) => osc(t + 0.12 + i * 0.03, 'sawtooth', root * m, root * m, 0.5, 0.028, { a: 0.01, send: 0.3 }));
  thump(t + 0.12, 120, 50, 0.25, 0.35);
}
/** level up, the loud way: a drum hit and a major arpeggio that keeps climbing, with sparkle on top */
function fanfare(t: number) {
  thump(t, 140, 45, 0.4, 0.5);
  nz(t, 0.5, 0.2, 6000, 9000, { type: 'highpass' });
  [523.25, 659.25, 783.99, 1046.5, 1318.5, 1568].forEach((f, i) => {
    osc(t + i * 0.07, 'square', f, f, 0.18, 0.035);
    osc(t + i * 0.07, 'sine', f, f, 0.6, 0.05, { send: 0.4 });
  });
  [1046.5, 1318.5, 1568, 2093].forEach((f) => osc(t + 0.45, 'sawtooth', f / 2, f / 2, 1.1, 0.025, { a: 0.02, send: 0.5 }));
  for (let i = 0; i < 10; i++) metal(t + 0.45 + i * 0.05, rnd(2500, 5000), 3, 0.5, 0.2, 0.015, { send: 0.4 });
}
/** a chest: wood creak, a lock pop, then a shimmer that rises while the lid swings */
function chestPop(t: number) {
  nz(t, 0.25, 0.12, 300, 900, { q: 3 });
  thump(t + 0.25, 200, 60, 0.3, 0.4);
  for (let i = 0; i < 14; i++) osc(t + 0.3 + i * 0.035, 'sine', note12(784, i), note12(784, i), 0.25, 0.035, { send: 0.4 });
}
/** a drum roll that builds while something is about to pay out */
function roll2(t: number, len: number) { for (let i = 0; i < len / 0.05; i++) nz(t + i * 0.05, 0.04, 0.04 + i * 0.004, 900, 600, { type: 'lowpass' }); }
function fire(fn: (t: number) => void, prio = 1) {
  if (!O) return;
  if (O.live && voices > MAX_VOICES * (prio >= 2 ? 1.3 : 1)) return;
  fn(now());
}
const isCls = (c: string): c is Cls => c === 'warrior' || c === 'mage' || c === 'reaper';
const MATS: Record<string, Material> = { skeleton: 'bone', knight: 'armour', sentinel: 'armour', guardian: 'armour', golem: 'stone', warden: 'stone' };
/** what an enemy is made of, from its name and affixes */
export function matOf(name: string, mods?: string[] | null): Material {
  if (mods?.includes('Armored')) return 'armour';
  const n = name.toLowerCase();
  for (const k in MATS) if (n.includes(k)) return MATS[k];
  return 'flesh';
}
export const sfx = {
  // old names (main.ts's earlier warrior, enemies, places) — now grim
  swing: () => fire(swing),
  hit: (mat: Material = 'flesh', crit = false) => { note(`hit.${mat}${crit ? '.crit' : ''}`); fire((t) => hitMat(t, mat, crit), 2); },
  crit: () => fire((t) => hitMat(t, 'flesh', true), 2),
  hurt: () => fire(hurt, 2),
  roll: () => fire(roll),
  fire: () => fire(fireball),
  boom: () => fire(boom, 2),
  heal: () => fire(healSwell),
  level: () => fire(levelUp, 2),
  coin: () => fire(gold),
  gold: () => fire(gold),
  ui: () => fire(uiMove),
  talk: () => fire(talk, 0),
  roar: () => fire(roar, 2),
  quest: () => fire(quest, 2),
  step: () => fire((t) => step(t, musicMode === 'dungeon'), 0),
  clang: () => fire((t) => hitMat(t, 'armour', false)),
  // new
  death: () => fire(death, 2),
  parry: (cls: string = 'warrior') => fire((t) => (cls === 'mage' ? SKILLS.mage.block!.parry!(t) : parry(t)), 2),
  block: (cls: string = 'warrior') => fire((t) => block(t, isCls(cls) ? cls : 'warrior'), 2),
  guard: (cls: string = 'warrior') => fire((t) => guard(t, isCls(cls) ? cls : 'warrior')),
  loot: (rarity = 0) => fire((t) => loot(t, rarity), rarity >= 2 ? 2 : 1),
  pickup: (rarity = 0) => fire((t) => pickup(t, rarity)),
  potion: () => fire(potion, 2),
  tink: (n: number) => fire((t) => tink(t, n), 2),
  combo: (n: number) => fire((t) => comboBlip(t, n), 2),
  hype: (k: number) => fire((t) => hype(t, k), 2),
  fanfare: () => fire(fanfare, 2),
  chest: () => fire(chestPop, 2),
  drumroll: (len: number) => fire((t) => roll2(t, len), 2),
  uiMove: () => fire(uiMove), uiConfirm: () => fire(uiConfirm), uiCancel: () => fire(uiCancel),
  uiEquip: () => fire(uiEquip), uiError: () => fire(uiError), uiTab: () => fire(uiTab),
  /** a class skill's sound at one phase (see SKILLS); unknown combinations stay silent */
  skill: (cls: string, slot: string, phase: Phase, arg?: number) => {
    const f = isCls(cls) ? SKILLS[cls][slot]?.[phase] : undefined;
    note(`${cls}.${slot}.${phase}${arg !== undefined ? ':' + arg : ''}${f ? '' : ' (none)'}`);
    if (f) fire((t) => f(t, arg), 2);
  },
};

// ---------------------------------------------------------------------------------------------------------------
// The class kit's router. heroskills.ts calls generic names (swing, boom, hit...) and tells us which clip it plays
// (kitSound.move, at the top of HeroKit.play) and which skill slot fired (kitSound.slot, in HeroKit.skill).
// ---------------------------------------------------------------------------------------------------------------
const K = { cls: 'warrior' as Cls, clip: '', slot: 'attack', combo: 0, at: -9, n: 0 };
let pendSlot: string | null = null;
export const kitSound = {
  slot(s: string) { pendSlot = s; },
  move(cls: string, clip: string, combo = 0) {
    if (isCls(cls)) K.cls = cls;
    K.clip = clip; K.combo = combo; K.at = now(); K.n = 0;
    K.slot = pendSlot ?? (clip === 'roll' || clip === 'dodge' || clip.startsWith('blink') ? 'roll' : clip === 'shield_bash' ? 'charge' : 'attack');
    pendSlot = null;
  },
};
type Gen = 'swing' | 'hit' | 'roll' | 'fire' | 'boom' | 'roar' | 'clang' | 'heal';
function route(gen: Gen) {
  const { cls, clip, slot } = K, since = now() - K.at, n = K.n++;
  const S = (sl: string, ph: Phase, arg?: number) => sfx.skill(cls, sl, ph, arg);
  if (cls === 'warrior') {
    if (clip === 'slash1' || clip === 'slash2' || clip === 'uppercut') { if (gen === 'swing') return S('attack', 'start', clip === 'slash1' ? 0 : clip === 'slash2' ? 1 : 2); if (gen === 'hit') return; }
    if (clip === 'ground_slam') { if (gen === 'swing') return S('fire', 'start'); if (gen === 'boom') return S('fire', 'land'); if (gen === 'hit') return; }
    if (clip === 'spin') { if (gen === 'swing') return n === 0 ? S('whirl', 'start') : S('whirl', 'hit', n); if (gen === 'hit') return; }
    if (clip === 'warcry' && gen === 'roar') return S('cry', 'start');
    if (clip === 'charge') { if (gen === 'roll') return S('charge', 'start'); if (gen === 'hit') return; }
    if (clip === 'shield_bash') { if (gen === 'clang') return S('charge', 'land'); if (gen === 'swing') return S('charge', 'miss'); }
    if (clip === 'roll' && gen === 'roll') return S('roll', 'start');
    if (gen === 'hit') return; // damageEnemy plays the material
  } else if (cls === 'mage') {
    if (clip === 'cast_bolt' && slot === 'charge' && since < 0.8) { if (gen === 'fire') return S('charge', 'start'); if (gen === 'boom') return; if (gen === 'hit') return S('charge', 'hit'); }
    if (clip === 'channel_pyre' && slot === 'fire' && since < 1.6) { if (gen === 'fire') return S('fire', 'tell'); if (gen === 'boom') return S('fire', 'land'); if (gen === 'hit') return; }
    if (clip === 'channel_pyre' && slot === 'cry' && gen === 'fire') return S('cry', 'start');
    if (clip === 'cast_nova' && since < 0.8) { if (gen === 'swing') return S('whirl', 'start'); if (gen === 'boom') return S('whirl', 'land'); if (gen === 'hit') return; }
    if (clip === 'blink_out' && gen === 'fire') return S('roll', 'start');
    if ((clip === 'blink_in' || clip === 'blink_out') && gen === 'roll') return S('roll', 'end');
    if (clip === 'cast_bolt' && gen === 'fire') return S('attack', 'start', K.combo === 2 ? 1 : 0);
    // a bolt landing (its clip may be long over): the heavy third bursts, the rest pop
    if (gen === 'boom') return S('attack', 'land');
    if (gen === 'hit') return S('attack', 'hit');
  } else {
    if (clip === 'combo1' || clip === 'combo2' || clip === 'combo3') { if (gen === 'swing') return S('attack', 'start', clip === 'combo1' ? 0 : clip === 'combo2' ? 1 : 2); if (gen === 'hit') return; }
    if (clip === 'reap_spin') { if (gen === 'swing') return S('fire', 'start'); if (gen === 'hit') return; }
    if (clip === 'hook_pull') { if (gen === 'swing') return S('whirl', 'start'); if (gen === 'clang') return S('whirl', 'land'); }
    if (clip === 'howl' && gen === 'heal') return S('cry', 'start');
    if (clip === 'leap_cleave') { if (gen === 'roll') return S('charge', 'start'); if (gen === 'boom') return S('charge', 'land'); if (gen === 'hit') return; }
    if (clip === 'dodge' && gen === 'roll') return S('roll', 'start');
    if (gen === 'hit') return;
  }
  // anything unforeseen: the grim generic
  note(`generic.${gen} (${cls}/${clip})`);
  (sfx as Record<Gen, () => void>)[gen]();
}
/** handed to the class kit in place of sfx (same shape as its Sfx type) */
export const kitSfx: Record<Gen, () => void> = {
  swing: () => route('swing'), hit: () => route('hit'), roll: () => route('roll'), fire: () => route('fire'),
  boom: () => route('boom'), roar: () => route('roar'), clang: () => route('clang'), heal: () => route('heal'),
};

// ---------------------------------------------------------------------------------------------------------------
// Per-frame probe: guard raised (all classes) and the grave lantern's loop
// ---------------------------------------------------------------------------------------------------------------
interface Probe { cls: string; blocking: boolean; lantern: number; live: boolean }
let probe: (() => Probe) | null = null;
let guardWas = false, lanternH: { stop(at?: number): void } | null = null;
export function soundProbe(fn: () => Probe) { probe = fn; }
function pollProbe() {
  if (!probe || !O?.live) return;
  const p = probe();
  const g = p.live && p.blocking;
  if (g && !guardWas) sfx.guard(p.cls);
  guardWas = g;
  const want = p.live && p.lantern > 0.05 && !muted;
  if (want && !lanternH) lanternH = lanternLoop(now());
  else if (!want && lanternH) { lanternH.stop(); lanternH = null; }
}

// ---------------------------------------------------------------------------------------------------------------
// Weather: a rain bed that swells with the storm, and thunder that rolls in late when the strike is far
// ---------------------------------------------------------------------------------------------------------------
let rainH: { g: GainNode; stop(): void } | null = null;
function rainLoop(t: number) {
  if (!O) return null;
  const c = O.ac, g = c.createGain();
  g.gain.setValueAtTime(0, t);
  const hiss = c.createBufferSource(), hp = c.createBiquadFilter(), hg = c.createGain();
  hiss.buffer = O.white; hiss.loop = true; hp.type = 'highpass'; hp.frequency.value = 2200; hg.gain.value = 0.11;
  const patter = c.createBufferSource(), bp = c.createBiquadFilter(), pg = c.createGain();
  patter.buffer = O.white; patter.loop = true; bp.type = 'bandpass'; bp.frequency.value = 900; bp.Q.value = 0.7; pg.gain.value = 0.09;
  const mass = c.createBufferSource(), lp = c.createBiquadFilter(), mg = c.createGain();
  mass.buffer = O.brown; mass.loop = true; lp.type = 'lowpass'; lp.frequency.value = 420; mg.gain.value = 0.32;
  // the rain breathes: a slow wobble on the patter band
  const lfo = c.createOscillator(), lg = c.createGain();
  lfo.frequency.value = 0.17; lg.gain.value = 260; lfo.connect(lg).connect(bp.frequency);
  hiss.connect(hp).connect(hg).connect(g); patter.connect(bp).connect(pg).connect(g); mass.connect(lp).connect(mg).connect(g);
  g.connect(O.sfx); sendTo(g, 0.15);
  const srcs = [hiss, patter, mass, lfo];
  hiss.start(t, 0.3); patter.start(t, 1.1); mass.start(t); lfo.start(t);
  return { g, stop() { const e = c.currentTime; g.gain.setTargetAtTime(0, e, 0.4); for (const s of srcs) s.stop(e + 2); } };
}
function thunder(t: number, dist: number) {
  const near = dist < 28, far = Math.min(1, dist / 80);
  if (near) {
    // the crack: a tearing burst right overhead
    nz(t, 0.12, 0.6, 5000, 1500, { type: 'highpass', a: 0.001 });
    nz(t + 0.02, 0.35, 0.5, 2600, 500, { q: 0.6, a: 0.002, send: 0.4 });
    thump(t, 70, 28, 0.9, 0.7);
  }
  // the roll: several swells of low noise, each a little later and darker
  const vol = 0.55 - far * 0.3, n = 3 + Math.floor(Math.random() * 3);
  for (let i = 0; i < n; i++) {
    const at = t + (near ? 0.1 : 0) + i * (0.45 + Math.random() * 0.5);
    const len = 1.6 + Math.random() * 1.8;
    nz(at, len, vol * (1 - i * 0.14), 260 - far * 120, 70, { type: 'lowpass', brown: true, a: 0.25 + far * 0.4, send: 0.35 });
  }
  osc(t, 'sine', 48, 32, 2.6, near ? 0.32 : 0.14 * (1 - far), { a: 0.08 });
}
export const weatherSfx = {
  /** 0..1: how hard it rains where the hero stands (0 stops the loop) */
  rain(level: number) {
    if (!O?.live) return;
    const want = level > 0.03 && !muted;
    if (want && !rainH) rainH = rainLoop(now());
    else if (!want && rainH) { rainH.stop(); rainH = null; }
    if (rainH) rainH.g.gain.setTargetAtTime(Math.min(1, level) * 0.9, now(), 0.5);
  },
  /** a strike `dist` units away: the sound arrives later the farther it is */
  thunder(dist: number) {
    note(`thunder:${Math.round(dist)}`);
    fire((t) => thunder(t + Math.min(2.6, dist / 32), dist), 2);
  },
};

// ---------------------------------------------------------------------------------------------------------------
// Music: slow, modal, sparse. Low drones, bowed notes, distant bells; the boss is driven by drums and an ostinato.
// ---------------------------------------------------------------------------------------------------------------
type Mode = 'off' | 'adventure' | 'boss' | 'night' | 'dungeon';
let musicMode: Mode = 'off';
const midi = (n: number) => 440 * Math.pow(2, (n - 69) / 12);
/** two detuned saws and a sub sine under a dark low-pass that breathes; long fades both ends */
function drone(t: number, f: number, len: number, vol: number) {
  if (!O) return;
  const c = O.ac, lp = c.createBiquadFilter(), g = c.createGain();
  lp.type = 'lowpass'; lp.Q.value = 0.7;
  lp.frequency.setValueAtTime(200, t); lp.frequency.linearRampToValueAtTime(420, t + len * 0.5); lp.frequency.linearRampToValueAtTime(220, t + len);
  g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(vol, t + 2.2); g.gain.setValueAtTime(vol, t + len - 2.4); g.gain.linearRampToValueAtTime(0, t + len);
  const parts: [OscillatorType, number, number][] = [['sawtooth', f, 0.5], ['sawtooth', f * 1.004, 0.5], ['sine', f / 2, 0.9]];
  for (const [ty, fr, a] of parts) {
    const o = c.createOscillator(), og = c.createGain(); o.type = ty; o.frequency.value = fr; og.gain.value = a;
    o.connect(og).connect(lp); o.start(t); o.stop(t + len + 0.05);
  }
  lp.connect(g).connect(O.music);
}
/** a bowed note: two saws, slow attack, gentle vibrato, low-passed */
function bowed(t: number, f: number, len: number, vol: number, dest?: AudioNode, send = 0.3) {
  if (!O) return;
  const c = O.ac, lp = c.createBiquadFilter(), g = c.createGain(), vib = c.createOscillator(), vg = c.createGain();
  lp.type = 'lowpass'; lp.frequency.value = Math.min(1700, f * 3.2); lp.Q.value = 0.5;
  vib.frequency.value = 4.8; vg.gain.value = 7; vib.connect(vg);
  for (const d of [-5, 5]) { const o = c.createOscillator(); o.type = 'sawtooth'; o.frequency.value = f; o.detune.value = d; vg.connect(o.detune); o.connect(lp); o.start(t); o.stop(t + len + 0.05); }
  const a = Math.min(0.4, len * 0.35);
  g.gain.setValueAtTime(0, t); g.gain.linearRampToValueAtTime(vol, t + a); g.gain.setValueAtTime(vol, t + len - Math.min(0.5, len * 0.4)); g.gain.linearRampToValueAtTime(0, t + len);
  lp.connect(g).connect(dest ?? O.music); sendTo(g, send);
  vib.start(t); vib.stop(t + len + 0.05);
}
function drum(t: number, f: number, vol: number) { osc(t, 'sine', f * 1.7, f, 0.28, vol, { dest: O?.music, glide: 0.08 }); nz(t, 0.09, vol * 0.5, 500, 300, { type: 'lowpass', dest: O?.music }); }
function anvil(t: number, vol: number) { metal(t, 620, 2.76, 3, 0.5, vol, { dest: O?.music, send: 0.5 }); }
function drip(t: number) { osc(t, 'sine', vr(1800, 0.2), 1100, 0.05, 0.05, { dest: O?.music, send: 0.8 }); }
function wind(t: number, len: number, vol: number) { nz(t, len, vol, 300, 520, { brown: true, q: 0.6, a: len * 0.45, dest: O?.music, fp: 650, peak: 0.5 }); }

const ADV_ROOTS = [38, 34, 36, 33]; // D, Bb, C, A (i VI VII v in D aeolian)
const ADV_SCALE = [50, 52, 53, 55, 57, 58, 60, 62, 64]; // D aeolian, D3..E4
const NIGHT_ROOTS = [38, 39, 36, 38]; // D, Eb, C, D (phrygian colour)
const NIGHT_SCALE = [50, 51, 53, 55, 57, 58, 60];
const DUN_SCALE = [45, 46, 48, 50, 52, 53]; // A phrygian, low
const BOSS_FIG = [40, 41, 40, 43, 41, 40, 38, 40]; // E phrygian ostinato
const BOSS_DRUM = [1, 0, 0, 1, 0, 0, 1, 0, 1, 0, 0, 1, 0, 0, 1, 1];
const STEP: Record<Exclude<Mode, 'off'>, number> = { adventure: 0.5, night: 0.62, dungeon: 0.55, boss: 0.2 };
let nextNote = 0, stepN = 0, melIdx = 3;
export function setMusic(m: Mode) {
  if (musicMode !== m) { musicMode = m; stepN = 0; }
}
function walk(scale: number[]) { melIdx = Math.max(0, Math.min(scale.length - 1, melIdx + [-2, -1, -1, 1, 1, 2][Math.floor(Math.random() * 6)])); return scale[melIdx]; }
export function musicTick() {
  if (!ac || !live) return;
  O = live;
  pollProbe();
  if (musicMode === 'off' || muted) return;
  const beat = STEP[musicMode];
  if (nextNote < ac.currentTime) nextNote = ac.currentTime + 0.05;
  while (nextNote < ac.currentTime + 0.25) {
    scheduleStep(nextNote, stepN, musicMode, beat);
    nextNote += beat;
    stepN++;
  }
}

// ---------------------------------------------------------------------------------------------------------------
// Test hook (?debug): render any sound offline, for the verification script
// ---------------------------------------------------------------------------------------------------------------
const BOOK: Record<string, (t: number) => void> = {
  'warrior.cut1': (t) => swordCut(t, 0), 'warrior.cut2': (t) => swordCut(t, 1), 'warrior.cut3': (t) => swordCut(t, 2),
  'warrior.chop': (t) => chop(t, 0.42), 'warrior.slam': slamImpact, 'warrior.bash': (t) => shieldBash(t, true), 'warrior.bashMiss': (t) => shieldBash(t, false),
  'warrior.whirl': (t) => whirl(t, 0.8), 'warrior.whirlLoop': (t) => whirl(t, 2.6), 'warrior.whirlHit': (t) => whirlAccent(t, 1),
  'warrior.charge': charge, 'warrior.warcry': warCry, 'warrior.roll': warriorRoll, 'warrior.guard': (t) => guard(t, 'warrior'),
  'mage.cast': (t) => cinderCast(t), 'mage.castHeavy': (t) => cinderCast(t, true), 'mage.pop': cinderPop, 'mage.burst': cinderBurst,
  'mage.novaGather': (t) => novaGather(t), 'mage.nova': novaBurst, 'mage.pyreTell': (t) => pyreTell(t), 'mage.pyre': pyreErupt,
  'mage.blinkOut': blinkOut, 'mage.blinkIn': blinkIn, 'mage.wardUp': wardUp, 'mage.wardHit': wardHit, 'mage.kindle': kindle, 'mage.lance': lance,
  'reaper.sweep1': (t) => scytheSweep(t, 0), 'reaper.sweep2': (t) => scytheSweep(t, 1), 'reaper.sweep3': (t) => scytheSweep(t, 2),
  'reaper.reap': (t) => reapSpin(t, 0.34), 'reaper.hook': hookThrow, 'reaper.hookBite': hookBite, 'reaper.leap': (t) => leapWhoosh(t, 0.42),
  'reaper.cleave': cleaveImpact, 'reaper.sidestep': sidestep, 'reaper.lantern': lanternIgnite, 'reaper.lanternLoop': (t) => lanternLoop(t).stop(t + 3),
  'hit.flesh': (t) => hitMat(t, 'flesh'), 'hit.bone': (t) => hitMat(t, 'bone'), 'hit.armour': (t) => hitMat(t, 'armour'), 'hit.stone': (t) => hitMat(t, 'stone'),
  'hit.fleshCrit': (t) => hitMat(t, 'flesh', true), 'hit.boneCrit': (t) => hitMat(t, 'bone', true), 'hit.armourCrit': (t) => hitMat(t, 'armour', true),
  'block.shield': (t) => block(t, 'warrior'), 'block.shaft': (t) => block(t, 'reaper'), parry, hurt, death, 'level': levelUp,
  'loot.0': (t) => loot(t, 0), 'loot.1': (t) => loot(t, 1), 'loot.2': (t) => loot(t, 2), 'loot.3': (t) => loot(t, 3), pickup: (t) => pickup(t, 1),
  potion, gold, heal: healSwell, quest, talk, roar, boom, fireball, swing, roll, 'step.dirt': (t) => step(t), 'step.stone': (t) => step(t, true),
  'ui.move': uiMove, 'ui.confirm': uiConfirm, 'ui.cancel': uiCancel, 'ui.equip': uiEquip, 'ui.error': uiError, 'ui.tab': uiTab,
};
/** Render sounds into an offline context through the same master chain. `parts`: [book name, start offset s][]. `chain` false: raw sum, no master. */
async function render(parts: [string, number][], secs: number, chain = true, sr = 44100): Promise<Float32Array> {
  const c = new OfflineAudioContext(1, Math.ceil(secs * sr), sr);
  const g = buildOut(c, false);
  if (!chain) { g.master.disconnect(); g.master.gain.value = 1; g.master.connect(c.destination); }
  const keep = O;
  O = g.out;
  try { for (const [n, at] of parts) BOOK[n]?.(at); } finally { O = keep; }
  const b = await c.startRendering();
  return b.getChannelData(0);
}
/** Render `secs` of a music mode offline (same scheduler, driven by hand). */
async function renderMusic(mode: Exclude<Mode, 'off'>, secs: number, sr = 22050): Promise<Float32Array> {
  const c = new OfflineAudioContext(1, Math.ceil(secs * sr), sr);
  const g = buildOut(c, false);
  const keep = O, km = musicMode, kn = stepN;
  O = g.out; musicMode = mode; stepN = 0;
  try {
    let t = 0.05, s = 0;
    const beat = STEP[mode];
    while (t < secs - 0.3) { stepN = s; scheduleStep(t, s, mode, beat); t += beat; s++; }
  } finally { O = keep; musicMode = km; stepN = kn; }
  return (await c.startRendering()).getChannelData(0);
}
/** one music step for the offline renderer: the same code as musicTick's loop body */
function scheduleStep(t: number, s: number, mode: Exclude<Mode, 'off'>, beat: number) {
  if (!O) return;
  if (mode === 'boss') {
    const shift = [0, 1, 3, 1][Math.floor(s / 64) % 4];
    if (s % 32 === 0) drone(t, midi(28 + shift), beat * 34, 0.1);
    if (BOSS_DRUM[s % 16]) drum(t, s % 16 === 0 ? 55 : 70, s % 4 === 0 ? 0.42 : 0.28);
    if (s % 2 === 0) bowed(t, midi(BOSS_FIG[(s / 2) % 8] + shift), beat * 1.9, 0.055, undefined, 0.1);
    if (s % 16 === 4 || s % 16 === 12) anvil(t, 0.04);
    if (s % 32 === 0) bowed(t, midi(64 + shift), beat * 31, 0.022, undefined, 0.4);
  } else if (mode === 'dungeon') {
    if (s % 16 === 0) drone(t, midi(33), beat * 18, 0.12);
    if (s % 64 === 40) drone(t, midi(34), beat * 12, 0.05);
    if (Math.random() < 0.12) drip(t + Math.random() * beat);
    if (s % 2 === 0 && Math.random() < 0.15) bowed(t, midi(walk(DUN_SCALE)), beat * rnd(3, 5), 0.04);
    if (s % 64 === 24) anvil(t, 0.012);
  } else {
    const night = mode === 'night';
    const roots = night ? NIGHT_ROOTS : ADV_ROOTS, scale = night ? NIGHT_SCALE : ADV_SCALE;
    if (s % 16 === 0) { const r = roots[Math.floor(s / 16) % 4]; drone(t, midi(r), beat * 18, night ? 0.12 : 0.13); drone(t, midi(r + 7), beat * 18, 0.035); }
    if (s % 2 === 0 && s % 16 !== 0 && Math.random() < (night ? 0.18 : 0.3)) bowed(t, midi(walk(scale) - (night ? 12 : 0)), beat * rnd(2.5, 4.5), night ? 0.045 : 0.055);
    if (s % 32 === 8 && Math.random() < (night ? 0.4 : 0.6)) bell(t, midi(night ? 62 : 69), 0.035, 3.2, { dest: O.music, send: 0.9, parts: 5 });
    if (night && s % 24 === 0) wind(t, beat * 14, 0.05);
  }
}
if (typeof location !== 'undefined' && /[?&]debug\b/.test(location.search)) {
  (window as unknown as Record<string, unknown>).__sound = {
    names: () => Object.keys(BOOK), render, renderMusic,
    state: () => ({ ctx: ac ? ac.state : 'none', voices, muted, mode: musicMode, volume }),
    route: () => ({ ...K }),
    log: () => played.splice(0),
  };
}
