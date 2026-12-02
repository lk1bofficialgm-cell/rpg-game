// What each hero class DOES: basic attacks, the dodge, the F skill and skills 2, 3 and 4, with their effects.
// main.ts keeps the player record, the enemies and the rules of damage; this module is handed those (KitCtx) and
// drives one "action" at a time on top of them. Numbers and names come from classes.ts, effects from vfx.ts,
// animation clips from moves.ts (each skill names the clip it wants and falls back to a borrowed knight clip).
import * as THREE from 'three';
import { CLASSES, CD_SLOTS, SLOT_IDS, type ClassDef, type HeroClass, type SlotId } from './classes';
import * as V from './vfx';
import { kitSound } from './sound';
import { MOVE_TIMING, type MoveTiming } from './moves';
import { reachOf, type GearRig } from './gear';
import { icon, type IconName } from './icons';
import type { Knight } from './knight';

/** The parts of an enemy this module reads and pushes around (main.ts's Enemy has all of them). */
export interface Foe {
  x: number; z: number; y: number; state: string; t: number; hp: number; kbx: number; kbz: number; flash: number; cdLeft: number;
  T: { r: number; hp: number; cd: number; boss?: boolean };
}
/** The parts of the player record this module uses. */
export interface PlayerLike {
  x: number; z: number; y: number; face: number; hp: number; maxHp: number; mp: number; maxMp: number; st: number; maxSt: number;
  state: string; t: number; combo: number; queued: boolean; lastAttack: number; iframes: number; stDelay: number; blocking: boolean; kbx: number; kbz: number;
}
type Sfx = Record<'swing' | 'hit' | 'roll' | 'fire' | 'boom' | 'roar' | 'clang' | 'heal', () => void>;
export interface KitCtx<E extends Foe> {
  P: PlayerLike;
  heroK: Knight;
  gear: GearRig;
  enemies: E[];
  /** the Stone Warden, while he can be hit */
  boss(): { x: number; z: number; y: number; r: number } | null;
  /** kb < 0: a burn or drain tick, which never staggers */
  damageEnemy(e: E, dmg: number, crit: boolean, kx: number, kz: number, kb?: number): void;
  damageBoss(dmg: number, crit: boolean): void;
  hitSecrets(x: number, z: number, r: number, fire: boolean): boolean;
  atk(): number; critChance(): number; critMult(): number; atkSpeed(): number;
  G(): { fire: number; lifeOnHit: number; powers: Set<string> };
  walkable(x: number, z: number): boolean;
  groundY(x: number, z: number): number;
  moveDir(): [number, number];
  /** what the player points at with the mouse: the enemy clicked or under the cursor, and the ground under the cursor */
  pointer(): { foe: E | 'boss' | null; ground: { x: number; z: number } | null };
  time(): number;
  playing(): boolean;
  floatText(text: string, x: number, y: number, z: number, cls: string): void;
  sfx: Sfx;
  /** a short flash of firelight */
  light(x: number, y: number, z: number, strength: number): void;
  setWarCry(seconds: number): void;
  emberBurst(x: number, z: number): void;
  swung(): void;
  defended(): void;
}

interface Action {
  slot: SlotId;
  state: 'attack' | 'cast' | 'roll';
  t: number; dur: number;
  hits: number[]; hitI: number;
  onHit?: (i: number) => void;
  /** direction of travel and the speed along it at time t */
  ax: number; az: number;
  speed?: (t: number, k: number) => number;
  /** the player may steer at this speed while it runs */
  steer?: number;
  /** blade trail on between these times */
  trail?: [number, number];
  each?: (dt: number, a: Action) => void;
  done?: () => void;
  /** called instead of done when a hit or death cuts it short */
  cut?: () => void;
  /** this action came from the animator's own clip (it carries its own jump) */
  own: boolean;
}
type Target<E> = { x: number; z: number; y: number; r: number; foe: E | 'boss' };

const rand = (a: number, b: number) => a + Math.random() * (b - a);
const clamp = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v));
const _a = new THREE.Vector3(), _b = new THREE.Vector3();

export class HeroKit<E extends Foe> {
  cls: ClassDef = CLASSES.warrior;
  /** cooldowns left, per slot */
  cd: Record<SlotId, number> = { attack: 0, block: 0, roll: 0, fire: 0, whirl: 0, cry: 0, charge: 0 };
  /** extra height of the hero's body this frame (a jump the borrowed clips do not have) */
  lift = 0;
  /** the hero's body is hidden this frame (mid-blink) */
  hidden = false;
  /** seconds left on the mage's Kindle and the scythe fighter's Grave Lantern */
  kindleT = 0;
  lanternT = 0;
  private c: KitCtx<E>;
  private act: Action | null = null;
  private trail = new V.BladeTrail();
  private ward: { flash(): void } | null = null;
  private wait: { slot: SlotId; t: number } | null = null;
  private timers: { t: number; fn: () => void }[] = [];
  private bolts: { fx: V.BoltFx; x: number; y: number; z: number; dx: number; dz: number; left: number; heavy: boolean; foe: E | 'boss' | null }[] = [];
  private burns: { e: E; left: number; tick: number }[] = [];
  private zones: { x0: number; z0: number; x1: number; z1: number; left: number; tick: number }[] = [];
  private pulls: { e: E; tx: number; tz: number; left: number }[] = [];
  private chargeHit = new Set<unknown>();
  private lanternTick = 0;
  private stepSide = 1;
  private els: Partial<Record<SlotId, HTMLElement[]>> = {};
  private cdEls: Partial<Record<SlotId, HTMLElement[]>> = {};

  /** `live` false: the old look (?look=old) keeps its own warrior and its own action bar; the kit then stays out of the way */
  private live: boolean;
  constructor(ctx: KitCtx<E>, kind: HeroClass, live = true) {
    this.c = ctx;
    this.live = live;
    this.setClass(kind);
  }
  get kind(): HeroClass { return this.cls.id; }
  get pal(): V.Pal { return this.cls.pal; }
  /** how close click-to-attack walks before it starts hitting */
  get reach() { return this.cls.reach; }

  setClass(kind: HeroClass) {
    this.cls = CLASSES[kind];
    this.reset();
    this.paintHud();
  }
  /** Forget everything in flight (new game, death, changing place). */
  reset() {
    this.act = null; this.wait = null; this.lift = 0; this.hidden = false;
    this.kindleT = 0; this.lanternT = 0;
    for (const b of this.bolts) b.fx.end();
    this.bolts.length = 0; this.burns.length = 0; this.zones.length = 0; this.pulls.length = 0; this.timers.length = 0;
    this.trail.clear();
    for (const s of SLOT_IDS) this.cd[s] = 0;
    V.clearVfx();
  }

  // -------------------------------------------------------------------------------------------------------
  // Clips
  // -------------------------------------------------------------------------------------------------------
  /**
   * Play the first clip of `want` this model has. The animator's clips bring their own length and hit moments
   * (MOVE_TIMING); a borrowed knight clip uses the fallback numbers `fb` (its play speed, the action's length and hits).
   */
  private play(want: string[], fb: { speed: number; dur: number; hits: number[] }, rate = 1, loop = false, keep = false): { dur: number; hits: number[]; own: boolean } {
    const K = this.c.heroK, tm = MOVE_TIMING[this.kind] as Record<string, MoveTiming | undefined>;
    kitSound.move(this.kind, want[0], this.c.P.combo); // tells the sound router which move is playing
    for (const n of want) {
      if (!K.has(n)) continue;
      const t = tm[n];
      if (t) {
        K.play(n, { restart: true, once: !t.loop && !loop, speed: t.speed * rate, fade: 0.06 });
        const real = t.duration / t.speed;
        // `keep`: the skill sets its own hit moments (several blows inside one clip); they are spread over the clip's real length
        const hits = t.hits.length && !keep ? t.hits.map((h) => h / t.speed / rate) : fb.hits.map((h) => ((h / fb.dur) * real) / rate);
        return { dur: real / rate, hits, own: true };
      }
      K.play(n, { restart: true, once: !loop, speed: fb.speed * rate, fade: 0.06 });
      break;
    }
    return { dur: fb.dur / rate, hits: fb.hits.map((h) => h / rate), own: false };
  }
  private begin(a: Omit<Action, 't' | 'hitI' | 'ax' | 'az'> & { ax?: number; az?: number }) {
    const P = this.c.P;
    this.act?.cut?.();
    this.act = { ...a, t: 0, hitI: 0, ax: a.ax ?? Math.sin(P.face), az: a.az ?? Math.cos(P.face) };
    P.state = a.state; P.t = 0; P.queued = false;
    this.lift = 0;
  }

  // -------------------------------------------------------------------------------------------------------
  // Targets
  // -------------------------------------------------------------------------------------------------------
  private alive(f: E | 'boss' | null): Target<E> | null {
    if (!f) return null;
    if (f === 'boss') { const b = this.c.boss(); return b ? { ...b, foe: 'boss' } : null; }
    return f.state !== 'dead' && this.c.enemies.includes(f) ? { x: f.x, z: f.z, y: f.y, r: f.T.r, foe: f } : null;
  }
  /**
   * Who a ranged skill goes for: the enemy you clicked or point at; else the one most in front of you; else the nearest
   * one close by, whichever way you face (so touch players never have to line a shot up by hand).
   */
  aim(range: number): Target<E> | null {
    const P = this.c.P;
    const pt = this.alive(this.c.pointer().foe);
    if (pt && Math.hypot(pt.x - P.x, pt.z - P.z) - pt.r < range * 1.15) return pt;
    const fx = Math.sin(P.face), fz = Math.cos(P.face);
    let best: Target<E> | null = null, bs = 1e9;
    const consider = (t: Target<E>) => {
      const dx = t.x - P.x, dz = t.z - P.z, d = Math.max(0.01, Math.hypot(dx, dz) - t.r);
      if (d > range) return;
      const dot = (dx * fx + dz * fz) / (d + t.r);
      if (dot < 0.25 && d > range * 0.55) return; // far and not in front: leave it
      const s = d * (1.7 - dot);
      if (s < bs) { bs = s; best = t; }
    };
    for (const e of this.c.enemies) if (e.state !== 'dead') consider({ x: e.x, z: e.z, y: e.y, r: e.T.r, foe: e });
    const b = this.c.boss();
    if (b) consider({ ...b, foe: 'boss' });
    return best;
  }
  /** A spot on the ground for a placed skill: on the target, else under the mouse, else a few steps ahead. Always somewhere you can stand. */
  private spot(range: number, ahead: number): { x: number; z: number } {
    const P = this.c.P, t = this.aim(range), g = this.c.pointer().ground;
    let x: number, z: number;
    if (t) { x = t.x; z = t.z; }
    else if (g) { x = g.x; z = g.z; }
    else { x = P.x + Math.sin(P.face) * ahead; z = P.z + Math.cos(P.face) * ahead; }
    let dx = x - P.x, dz = z - P.z;
    const d = Math.hypot(dx, dz);
    if (d > range) { dx *= range / d; dz *= range / d; }
    for (let k = 1; k > 0.05; k -= 0.08) if (this.c.walkable(P.x + dx * k, P.z + dz * k)) return { x: P.x + dx * k, z: P.z + dz * k };
    return { x: P.x, z: P.z };
  }
  private faceTo(x: number, z: number) { const P = this.c.P; if (Math.hypot(x - P.x, z - P.z) > 0.05) P.face = Math.atan2(x - P.x, z - P.z); }

  // -------------------------------------------------------------------------------------------------------
  // Damage
  // -------------------------------------------------------------------------------------------------------
  private strike(e: E, mult: number, kx: number, kz: number, kb: number): { crit: boolean; killed: boolean } {
    const c = this.c, crit = Math.random() < c.critChance();
    c.damageEnemy(e, Math.max(1, Math.round(c.atk() * mult * rand(0.9, 1.1) * (crit ? c.critMult() : 1))), crit, kx, kz, kb);
    if (crit && c.G().powers.has('whisperfang')) c.P.mp = Math.min(c.P.maxMp, c.P.mp + 4);
    return { crit, killed: (e as Foe).state === 'dead' };
  }
  /** Hit everything within `radius` of a point (optionally only inside a cone from the hero). Returns what happened. */
  private area(x: number, z: number, radius: number, mult: number, kb: number, o: { cone?: number; from?: { x: number; z: number }; stagger?: number; fire?: boolean; secrets?: number } = {}) {
    const c = this.c, P = c.P, fx = Math.sin(P.face), fz = Math.cos(P.face);
    const ox = o.from?.x ?? x, oz = o.from?.z ?? z;
    let hits = 0, killed = false, crit = false, first: E | null = null;
    for (const e of [...c.enemies]) {
      if (e.state === 'dead') continue;
      const dx = e.x - x, dz = e.z - z, d = Math.hypot(dx, dz);
      if (d > radius + e.T.r) continue;
      if (o.cone !== undefined) { const px = e.x - P.x, pz = e.z - P.z, pd = Math.hypot(px, pz); if (pd > 1 && (px * fx + pz * fz) / pd < o.cone) continue; }
      const r = this.strike(e, mult, e.x - ox, e.z - oz, kb);
      hits++; first ??= e; killed ||= r.killed; crit ||= r.crit;
      if (o.stagger && !r.killed) this.stagger(e, o.stagger);
    }
    const b = c.boss();
    if (b) {
      const dx = b.x - x, dz = b.z - z, d = Math.hypot(dx, dz);
      let ok = d < radius + b.r;
      if (ok && o.cone !== undefined) { const px = b.x - P.x, pz = b.z - P.z; ok = (px * fx + pz * fz) / (Math.hypot(px, pz) || 1) > o.cone; }
      if (ok) { const cr = Math.random() < c.critChance(); c.damageBoss(Math.round(c.atk() * mult * rand(0.9, 1.1) * (cr ? c.critMult() : 1)), cr); hits++; crit ||= cr; }
    }
    const sec = c.hitSecrets(x, z, o.secrets ?? Math.min(radius, 2.6), !!o.fire);
    return { hits, killed, crit, first, any: hits > 0 || sec };
  }
  /** Knock an enemy out of what it was doing for `secs` (bosses shrug it off). */
  private stagger(e: E, secs: number, kx = 0, kz = 0, kb = 0) {
    const f = e as Foe;
    if (f.T.boss || f.state === 'dead') return;
    if (f.state === 'recover') f.cdLeft = Math.max(0, f.T.cd - f.t);
    f.state = 'hurt'; f.t = 0.35 - secs;
    if (kb) { const d = Math.hypot(kx, kz) || 1; f.kbx = (kx / d) * kb; f.kbz = (kz / d) * kb; }
  }
  private burn(e: E, secs: number) {
    if ((e as Foe).state === 'dead') return;
    const b = this.burns.find((q) => q.e === e);
    if (b) b.left = Math.max(b.left, secs); else this.burns.push({ e, left: secs, tick: 0.5 });
  }
  private heal(n: number) {
    const P = this.c.P;
    if (n < 1 || P.hp >= P.maxHp || P.state === 'dead') return;
    P.hp = Math.min(P.maxHp, P.hp + n);
    this.c.floatText(`+${Math.round(n)}`, P.x, P.y + 2.3, P.z, 'heal');
  }
  private landed(r: { hits: number; killed: boolean; crit: boolean; any: boolean }, heavy = false) {
    if (!r.any) return;
    this.c.sfx.hit();
    V.impact(r.killed ? 2 : heavy || r.crit ? 2 : 1);
    const life = this.c.G().lifeOnHit;
    if (r.hits && life) this.c.P.hp = Math.min(this.c.P.maxHp, this.c.P.hp + life * r.hits);
  }
  private later(t: number, fn: () => void) { this.timers.push({ t, fn }); }
  /** Where the weapon's head is right now (the staff's cage, a blade's tip). */
  private weaponTip(frac = 0.92, out = new THREE.Vector3()): THREE.Vector3 {
    const P = this.c.P, blade = this.c.gear.blade, w = this.c.gear.weapon;
    if (!blade || !w) return out.set(P.x + Math.sin(P.face) * 0.7, P.y + 1.5, P.z + Math.cos(P.face) * 0.7);
    blade.updateWorldMatrix(true, false);
    return blade.localToWorld(out.set(0, reachOf(w) * frac, 0));
  }

  // -------------------------------------------------------------------------------------------------------
  // Input: the four entry points main.ts calls
  // -------------------------------------------------------------------------------------------------------
  private canAct(): boolean {
    const P = this.c.P;
    if (!this.c.playing() || P.state === 'dead' || P.state === 'hurt' || P.state === 'roll') return false;
    if (P.state === 'idle') return true;
    const a = this.act;
    return !!a && a.slot === 'attack' && a.hitI >= a.hits.length; // a basic attack may be cut short once its blow has landed
  }
  /** Basic attack (J, click, the big touch button). */
  attack() {
    const P = this.c.P;
    if (!this.c.playing() || P.state === 'dead' || P.state === 'roll' || P.state === 'hurt') return;
    if (P.state !== 'idle') { if (this.act && this.act.t > 0.1) P.queued = true; return; }
    P.combo = this.c.time() - P.lastAttack < 0.55 ? (P.combo + 1) % 3 : 0;
    this.basic();
  }
  /** F and the skills on 2, 3, 4. */
  skill(slot: SlotId) {
    const c = this.c, P = c.P, sk = this.cls.skills[slot];
    if (!c.playing() || P.state === 'dead') return;
    if (this.cd[slot] > 0) { if (this.cd[slot] > 0.35) c.floatText(`${sk.name}: ${this.cd[slot].toFixed(1)}s`, P.x, P.y + 2.4, P.z, 'info'); else this.wait = { slot, t: 0.4 }; return; }
    if (P.mp < sk.mp) { c.floatText('Not enough MP', P.x, P.y + 2.4, P.z, 'info'); return; }
    if (!this.canAct()) { this.wait = { slot, t: 0.35 }; return; } // pressed a moment early: it fires as soon as the hero is free
    this.wait = null;
    P.mp -= sk.mp;
    this.cd[slot] = sk.cd; kitSound.slot(slot);
    const k = this.kind;
    if (k === 'warrior') (slot === 'fire' ? this.slam() : slot === 'whirl' ? this.whirl() : slot === 'cry' ? this.warCry() : this.charge());
    else if (k === 'mage') (slot === 'fire' ? this.pyre() : slot === 'whirl' ? this.nova() : slot === 'cry' ? this.kindle() : this.lance());
    else (slot === 'fire' ? this.reap() : slot === 'whirl' ? this.hook() : slot === 'cry' ? this.lantern() : this.leap());
  }
  /** Dodge (Space). */
  dodge() {
    const c = this.c, P = c.P, sk = this.cls.skills.roll;
    const cost = c.G().powers.has('galeborn') ? 0 : sk.st;
    if (!c.playing() || P.state === 'dead' || P.state === 'roll' || P.st < cost) return;
    P.st -= cost; P.stDelay = 0.6;
    c.defended();
    const [ix, iz] = c.moveDir(), l = Math.hypot(ix, iz);
    if (this.kind === 'mage') this.emberStep(l > 0.1 ? ix / l : Math.sin(P.face), l > 0.1 ? iz / l : Math.cos(P.face));
    else if (this.kind === 'reaper') this.sidestep(ix, iz, l);
    else this.roll(l > 0.1 ? ix / l : Math.sin(P.face), l > 0.1 ? iz / l : Math.cos(P.face));
  }
  private basic() {
    this.c.swung();
    if (this.kind === 'mage') this.bolt(); else if (this.kind === 'reaper') this.sweep(); else this.slash();
  }

  // -------------------------------------------------------------------------------------------------------
  // Warrior
  // -------------------------------------------------------------------------------------------------------
  private slash() {
    const c = this.c, P = c.P, i = P.combo, fin = i === 2, rate = c.atkSpeed();
    const t = this.aim(4.5);
    if (t) this.faceTo(t.x, t.z);
    const m = fin ? this.play(['uppercut', 'Spin'], { speed: 2.6, dur: 0.74, hits: [0.34] }, rate)
      : this.play(i === 0 ? ['slash1', 'Slash'] : ['slash2', 'Slash2', 'Slash'], { speed: 2.8, dur: 0.5, hits: [0.22] }, rate);
    c.sfx.swing();
    const hitAt = m.hits[0] ?? m.dur * 0.45;
    this.trail.start(this.bladeTint(), this.pal.pale, fin ? 0.24 : 0.18);
    this.begin({
      slot: 'attack', state: 'attack', dur: m.dur, hits: m.hits, own: m.own, trail: [Math.max(0, hitAt - 0.16), hitAt + 0.12],
      speed: (tt) => (tt < hitAt + 0.05 ? 3 : 0),
      onHit: () => {
        const fx = Math.sin(P.face), fz = Math.cos(P.face);
        const wide = c.G().powers.has('ironGrip');
        const r = fin ? this.area(P.x, P.z, wide ? 4.6 : 3.2, 1.7, 11) : this.area(P.x, P.z, 2.6, 1, 7, { cone: 0.2, secrets: 0 });
        if (!fin && c.hitSecrets(P.x + fx * 2.2, P.z + fz * 2.2, 1.4, false)) r.any = true;
        if (r.first && c.G().powers.has('emberfall') && Math.random() < 0.2) c.emberBurst(r.first.x, r.first.z);
        if (fin) { // the finisher throws up a ring of grit whether it lands or not
          V.groundRing(P.x, P.z, { r0: 1, r1: wide ? 4.6 : 3.2, w0: 0.34, life: 0.26, color: '#6d5d4c', edge: this.pal.pale, sides: 14, jag: 0.3 });
          V.shards(P.x + fx, P.y + 0.3, P.z + fz, '#6d5d4c', 8, 5, 0.1, 0.4, { up: 3 });
          V.vfxHooks.shake(0.16);
        }
        this.landed(r, fin);
      },
      done: () => this.chain(),
    });
  }
  /** The trail takes the colour of a glowing weapon, else plain steel. */
  private bladeTint() { const w = this.c.gear.weapon; return w === 'ember' ? '#ff8a2a' : w === 'star' ? '#9fd0ff' : '#8f877b'; }
  private chain() {
    const P = this.c.P;
    P.lastAttack = this.c.time();
    if (P.queued) { P.combo = (P.combo + 1) % 3; this.basic(); }
  }
  private roll(dx: number, dz: number) {
    const c = this.c, P = c.P;
    P.face = Math.atan2(dx, dz);
    P.iframes = 0.42;
    const m = this.play(['roll', 'Roll'], { speed: 3, dur: 0.45, hits: [] });
    c.sfx.roll();
    V.shards(P.x, P.y + 0.2, P.z, '#6d5d4c', 6, 2.5, 0.11, 0.4, { up: 1.5, grav: -6 });
    this.begin({ slot: 'roll', state: 'roll', dur: Math.max(0.4, Math.min(0.5, m.dur)), hits: [], own: m.own, ax: dx, az: dz, speed: (_t, k) => 13 * (1 - k * 0.6) });
  }
  private slam() {
    const c = this.c, P = c.P, t = this.aim(7);
    if (t) this.faceTo(t.x, t.z);
    const m = this.play(['ground_slam', 'Spin'], { speed: 2.3, dur: 0.78, hits: [0.46] });
    const hitAt = m.hits[0], wide = c.G().powers.has('cinderCrown') ? 1.35 : 1, R = 4 * wide;
    const dist = t ? clamp(Math.hypot(t.x - P.x, t.z - P.z) - t.r - 1.6, 0, 4.2) : 3.2;
    c.sfx.swing();
    this.trail.start(this.bladeTint(), this.pal.pale, 0.22);
    this.begin({
      slot: 'fire', state: 'cast', dur: m.dur, hits: m.hits, own: m.own, trail: [hitAt - 0.22, hitAt + 0.06],
      speed: (tt) => (tt > 0.08 && tt < hitAt ? dist / (hitAt - 0.08) : 0),
      each: (_dt, a) => { if (!a.own) this.lift = a.t < hitAt ? Math.sin(clamp((a.t - 0.06) / (hitAt - 0.06), 0, 1) * Math.PI) * 1.35 : 0; },
      onHit: () => {
        const x = P.x + Math.sin(P.face) * 1.3, z = P.z + Math.cos(P.face) * 1.3;
        const r = this.area(x, z, R, this.cls.skills.fire.dmg * (1 + c.G().fire / 100), 9, { stagger: 0.8, fire: true, from: { x: P.x, z: P.z } });
        V.groundCrack(x, z, R * 0.95, this.pal, 2.8, 9);
        V.rockSpikes(x, z, R * 0.62, 9);
        V.groundRing(x, z, { r0: 0.6, r1: R, w0: 0.7, life: 0.3, color: this.pal.hot, edge: this.pal.pale, sides: 16, jag: 0.35 });
        V.groundRing(x, z, { r0: 0.4, r1: R * 1.25, w0: 0.3, life: 0.45, color: '#6d5d4c', sides: 16, jag: 0.4, delay: 0.05 });
        V.shards(x, P.y + 0.3, z, '#6d5d4c', 22, 9, 0.14, 0.7, { up: 6 });
        V.shards(x, P.y + 0.3, z, this.pal.hot, 12, 8, 0.1, 0.5, { up: 5 });
        c.sfx.boom(); c.light(x, P.y + 1.2, z, 45);
        V.vfxHooks.shake(0.6); V.vfxHooks.stop(r.hits ? 0.11 : 0.05);
        if (r.hits) c.sfx.hit();
      },
    });
  }
  private whirl() {
    const c = this.c, P = c.P, R = c.G().powers.has('ironGrip') ? 5.2 : 4.4;
    const m = this.play(['spin', 'Spin'], { speed: 2.6, dur: 0.8, hits: [0.2, 0.42, 0.62] }, 1, false, true);
    c.sfx.swing();
    this.later(0.26, () => c.sfx.swing()); this.later(0.5, () => c.sfx.swing());
    V.cyclone(() => ({ x: P.x, y: P.y, z: P.z }), m.dur + 0.12, R * 0.82, { ...this.pal, main: this.bladeTint() });
    this.trail.start(this.bladeTint(), this.pal.pale, 0.3);
    let emit = 0;
    this.begin({
      slot: 'whirl', state: 'attack', dur: m.dur, hits: m.hits, own: m.own, trail: [0, m.dur], steer: 3.4,
      each: (dt) => { emit += dt; if (emit > 0.05) { emit = 0; const a = Math.random() * 6.28; V.shards(P.x + Math.sin(a) * R * 0.7, P.y + 0.2, P.z + Math.cos(a) * R * 0.7, '#6d5d4c', 1, 4, 0.1, 0.35, { dx: Math.cos(a), dz: -Math.sin(a), spread: 0.3, up: 1.5 }); } },
      onHit: (i) => {
        const last = i === m.hits.length - 1;
        const r = this.area(P.x, P.z, R, this.cls.skills.whirl.dmg, last ? 11 : 3);
        if (r.first && c.G().powers.has('emberfall') && Math.random() < 0.2) c.emberBurst(r.first.x, r.first.z);
        this.landed(r, last);
      },
      done: () => { P.lastAttack = c.time(); },
    });
  }
  private warCry() {
    const c = this.c, P = c.P;
    const m = this.play(['warcry', 'WarCry'], { speed: 2, dur: 0.5, hits: [0.14] });
    c.sfx.roar();
    this.begin({
      slot: 'cry', state: 'cast', dur: m.own ? 0.72 : m.dur, hits: m.own ? [0.42] : m.hits, own: m.own, // his own clip gathers first: the shout breaks as the arms fly wide
      onHit: () => {
        c.setWarCry(8);
        c.floatText('WAR CRY', P.x, P.y + 2.8, P.z, 'crit');
        V.groundRing(P.x, P.z, { r0: 0.8, r1: 6.5, w0: 0.9, w1: 0.05, life: 0.42, color: this.pal.hot, edge: this.pal.pale, sides: 16, jag: 0.3 });
        V.groundRing(P.x, P.z, { r0: 0.5, r1: 7.4, w0: 0.35, life: 0.6, color: '#6d5d4c', sides: 16, jag: 0.4, delay: 0.07 });
        V.shards(P.x, P.y + 1.6, P.z, this.pal.hot, 16, 7, 0.09, 0.5, { up: 4 });
        V.buffRing(() => ({ x: P.x, y: P.y, z: P.z }), () => this.warLeft(), 8, 1.05, { ...this.pal, main: this.pal.hot }, 'cry');
        V.vfxHooks.shake(0.4);
        for (const e of c.enemies) { // the shout rocks everything near back on its heels
          if (e.state === 'dead') continue;
          const dx = e.x - P.x, dz = e.z - P.z;
          if (Math.hypot(dx, dz) < 6.5 + e.T.r) this.stagger(e, 0.9, dx, dz, 9);
        }
      },
    });
  }
  /** main.ts keeps the War Cry clock (it feeds attack and armor); it tells us how long is left. */
  warLeft: () => number = () => 0;
  private charge() {
    const c = this.c, P = c.P, t = this.aim(14);
    if (t) this.faceTo(t.x, t.z);
    P.iframes = 0.5;
    this.chargeHit.clear();
    const m = this.play(['charge', 'Charge', 'Run'], { speed: 3.2, dur: 0.45, hits: [] });
    const dur = clamp(m.dur, 0.4, 0.55);
    c.sfx.roll();
    let going = true;
    V.groundTrail(() => ({ x: P.x, z: P.z }), () => going, '#3a3029', 0.6, 0.8);
    this.begin({
      slot: 'charge', state: 'roll', dur, hits: [], own: m.own,
      speed: (_t, k) => 20.8 * (1 - k * 0.6),
      each: () => {
        if (Math.random() < 0.7) V.shards(P.x, P.y + 0.25, P.z, '#6d5d4c', 1, 2.5, 0.12, 0.45, { up: 1.8, grav: -5 });
        for (const e of c.enemies) {
          if (e.state === 'dead' || this.chargeHit.has(e) || Math.hypot(e.x - P.x, e.z - P.z) > 1.9 + e.T.r) continue;
          this.chargeHit.add(e);
          this.strike(e, this.cls.skills.charge.dmg, e.x - P.x, e.z - P.z, 9);
          c.sfx.hit(); V.impact(1);
        }
        const b = c.boss();
        if (b && !this.chargeHit.has('boss') && Math.hypot(b.x - P.x, b.z - P.z) < 1.5 + b.r) { this.chargeHit.add('boss'); c.damageBoss(Math.round(c.atk() * this.cls.skills.charge.dmg), false); V.impact(1); }
      },
      cut: () => { going = false; },
      done: () => { going = false; this.bash(); },
    });
  }
  private bash() {
    const c = this.c, P = c.P;
    const m = this.play(['shield_bash', 'Block'], { speed: 3, dur: 0.34, hits: [0.08] });
    this.begin({
      slot: 'charge', state: 'attack', dur: m.dur, hits: m.hits, own: m.own, speed: (tt) => (tt < 0.1 ? 5 : 0),
      onHit: () => {
        const fx = Math.sin(P.face), fz = Math.cos(P.face);
        const r = this.area(P.x + fx * 1.3, P.z + fz * 1.3, 2.3, 1.2, 17, { stagger: 0.8, from: { x: P.x, z: P.z } });
        V.bashBurst(P.x + fx * 1.1, P.y + 1.2, P.z + fz * 1.1, P.face, this.pal, 1.1);
        V.groundRing(P.x + fx * 1.4, P.z + fz * 1.4, { r0: 0.5, r1: 2.6, w0: 0.4, life: 0.22, color: '#6d5d4c', sides: 10, jag: 0.4 });
        if (r.hits) { c.sfx.clang(); V.impact(2); } else c.sfx.swing();
      },
      done: () => { P.lastAttack = c.time(); },
    });
  }

  // -------------------------------------------------------------------------------------------------------
  // Mage
  // -------------------------------------------------------------------------------------------------------
  private castRate() { return this.c.atkSpeed() * (this.kindleT > 0 ? 1.35 : 1); }
  private bolt() {
    const c = this.c, P = c.P, heavy = P.combo === 2, rate = this.castRate();
    const t = this.aim(13.5);
    if (t) this.faceTo(t.x, t.z);
    const m = this.play(['cast_bolt', 'Slash'], heavy ? { speed: 2.4, dur: 0.56, hits: [0.24] } : { speed: 3.1, dur: 0.42, hits: [0.17] }, heavy ? rate * 0.76 : rate); // the third cast is the same throw, wound up longer
    this.begin({
      slot: 'attack', state: 'cast', dur: m.dur, hits: m.hits.slice(0, 1), own: m.own,
      onHit: () => {
        const tip = this.weaponTip(0.9, _a);
        const tt = this.alive(t?.foe ?? null);
        let dx = Math.sin(P.face), dz = Math.cos(P.face);
        if (tt) { const d = Math.hypot(tt.x - tip.x, tt.z - tip.z) || 1; dx = (tt.x - tip.x) / d; dz = (tt.z - tip.z) / d; }
        const y = clamp(tip.y, P.y + 1.0, P.y + 1.9);
        const fx = V.boltFx(this.pal, heavy ? 1.55 : 1);
        this.bolts.push({ fx, x: tip.x, y, z: tip.z, dx, dz, left: 0.62, heavy, foe: tt?.foe ?? null });
        V.flare(tip.x, tip.y - 0.1, tip.z, 0.1, heavy ? 0.9 : 0.55, 0.14, this.pal, 3);
        c.sfx.fire();
        if (heavy) V.vfxHooks.shake(0.1);
      },
      done: () => this.chain(),
    });
  }
  private boltLands(b: (typeof this.bolts)[number], e: E | 'boss' | null) {
    const c = this.c, sk = this.cls.skills.attack;
    b.fx.end();
    let r = { hits: 0, killed: false, crit: false, any: false };
    if (b.heavy) {
      const a = this.area(b.x, b.z, 2.4, sk.dmg * 1.55, 8, { fire: true, secrets: 1.6 });
      r = a;
      V.scorch(b.x, b.z, 1.3, 1.6, this.pal);
      c.sfx.boom(); c.light(b.x, b.y + 0.5, b.z, 30);
    } else if (e === 'boss') { c.damageBoss(Math.round(c.atk() * sk.dmg * rand(0.9, 1.1)), false); r = { hits: 1, killed: false, crit: false, any: true }; }
    else if (e) { const s = this.strike(e, sk.dmg, b.dx, b.dz, 5); r = { hits: 1, killed: s.killed, crit: s.crit, any: true }; }
    if (!b.heavy && c.hitSecrets(b.x, b.z, 1.2, true)) r.any = true;
    V.boltBurst(b.x, b.y, b.z, this.pal, b.heavy ? 2.2 : 1.0, b.heavy);
    if (r.any) { c.sfx.hit(); V.impact(r.killed || b.heavy ? 1 : 0); }
    const life = c.G().lifeOnHit;
    if (r.hits && life) c.P.hp = Math.min(c.P.maxHp, c.P.hp + life);
  }
  private updateBolts(dt: number) {
    const c = this.c;
    for (let i = this.bolts.length - 1; i >= 0; i--) {
      const b = this.bolts[i];
      // lean toward the enemy it was thrown at, so a sidestepping wolf does not make every bolt miss
      const t = this.alive(b.foe);
      if (t) {
        const wx = t.x - b.x, wz = t.z - b.z, wl = Math.hypot(wx, wz) || 1, k = Math.min(1, dt * 7);
        b.dx += (wx / wl - b.dx) * k; b.dz += (wz / wl - b.dz) * k;
        const l = Math.hypot(b.dx, b.dz) || 1; b.dx /= l; b.dz /= l;
        b.y += (t.y + 1.0 - b.y) * Math.min(1, dt * 5);
      }
      const sp = b.heavy ? 20 : 25;
      b.x += b.dx * sp * dt; b.z += b.dz * sp * dt; b.left -= dt;
      b.fx.x = b.x; b.fx.y = b.y; b.fx.z = b.z; b.fx.dx = b.dx; b.fx.dz = b.dz;
      let hit: E | 'boss' | null = null, end = b.left <= 0 || !c.walkable(b.x, b.z) || c.groundY(b.x, b.z) > b.y - 0.15;
      for (const e of c.enemies) if (e.state !== 'dead' && Math.hypot(e.x - b.x, e.z - b.z) < e.T.r + 0.5) { hit = e; break; }
      const bs = c.boss();
      if (!hit && bs && Math.hypot(bs.x - b.x, bs.z - b.z) < bs.r + 0.3) hit = 'boss';
      if (!hit && c.hitSecrets(b.x, b.z, 0.9, true)) end = true;
      if (hit || end) { this.bolts.splice(i, 1); this.boltLands(b, hit); }
    }
  }
  private pyre() {
    const c = this.c, s = this.spot(13, 6), R = 3.2 * (c.G().powers.has('cinderCrown') ? 1.35 : 1);
    this.faceTo(s.x, s.z);
    const m = this.play(['channel_pyre', 'WarCry'], { speed: 1.7, dur: 0.75, hits: [] }, this.castRate() * 1.4, false, true);
    // his own clip channels with both arms up, then throws the fire down three quarters of the way through: the pillar lands on that beat
    const TELL = m.own ? m.dur * 0.76 : 0.75;
    V.tellCircle(s.x, s.z, R, TELL, this.pal);
    c.sfx.fire();
    const tip = this.weaponTip(0.9, _a);
    V.flare(tip.x, tip.y - 0.1, tip.z, 0.14, 1.0, 0.5, this.pal, 4);
    this.later(TELL, () => {
      V.firePillar(s.x, s.z, R, 0.95, this.pal);
      V.scorch(s.x, s.z, R * 0.95, 3.2, this.pal);
      c.sfx.boom(); c.light(s.x, c.groundY(s.x, s.z) + 2.5, s.z, 80);
      const r = this.area(s.x, s.z, R, this.cls.skills.fire.dmg * (1 + c.G().fire / 100), 6, { fire: true, stagger: 0.5 });
      for (const e of c.enemies) if (e.state !== 'dead' && Math.hypot(e.x - s.x, e.z - s.z) < R + e.T.r) this.burn(e, 2);
      V.vfxHooks.shake(0.55); V.vfxHooks.stop(r.hits ? 0.1 : 0.04);
      if (r.hits) c.sfx.hit();
    });
    this.begin({ slot: 'fire', state: 'cast', dur: m.own ? m.dur * 0.9 : 0.6, hits: [], own: m.own, each: (_dt, a) => { if (a.t < TELL && Math.random() < 0.35) { const q = this.weaponTip(0.9, _a); V.shards(q.x, q.y, q.z, this.pal.main, 1, 2, 0.07, 0.4, { up: 3, grav: 1 }); } } });
  }
  private nova() {
    const c = this.c, P = c.P, R = 4.6;
    const m = this.play(['cast_nova', 'Spin'], { speed: 2.8, dur: 0.55, hits: [0.2] }, this.castRate() * 1.25);
    c.sfx.swing();
    this.begin({
      slot: 'whirl', state: 'cast', dur: m.dur, hits: m.hits.slice(0, 1), own: m.own,
      onHit: () => {
        V.nova(P.x, P.z, R, this.pal);
        c.sfx.boom(); c.light(P.x, P.y + 1.5, P.z, 55);
        const r = this.area(P.x, P.z, R, this.cls.skills.whirl.dmg, 15, { fire: true, stagger: 0.5 });
        for (const e of c.enemies) if (e.state !== 'dead' && Math.hypot(e.x - P.x, e.z - P.z) < R + e.T.r + 1.5) this.burn(e, 3);
        V.vfxHooks.shake(0.45); V.vfxHooks.stop(r.hits ? 0.08 : 0.03);
        if (r.hits) c.sfx.hit();
      },
    });
  }
  private kindle() {
    const c = this.c, P = c.P;
    const m = this.play(['channel_pyre', 'WarCry'], { speed: 2.2, dur: 0.45, hits: [0.12] }, 1.2); // the first beat of the channel: both arms rise
    this.begin({
      slot: 'cry', state: 'cast', dur: m.own ? 0.5 : m.dur, hits: m.own ? [0.3] : m.hits.slice(0, 1), own: m.own,
      onHit: () => {
        this.kindleT = 8;
        c.sfx.fire(); c.light(P.x, P.y + 1.5, P.z, 40);
        c.floatText('KINDLE', P.x, P.y + 2.8, P.z, 'crit');
        V.groundRing(P.x, P.z, { r0: 0.4, r1: 2.6, w0: 0.5, life: 0.3, color: this.pal.main, edge: this.pal.hot, sides: 12, jag: 0.25 });
        V.flare(P.x, P.y, P.z, 0.9, 2.2, 0.4, this.pal, 8);
        V.buffRing(() => ({ x: P.x, y: P.y, z: P.z }), () => this.kindleT, 8, 0.95, this.pal, 'ember');
      },
    });
  }
  private lance() {
    const c = this.c, P = c.P, t = this.aim(15);
    if (t) this.faceTo(t.x, t.z);
    const m = this.play(['cast_bolt', 'Slash'], { speed: 2.6, dur: 0.52, hits: [0.2] }, this.castRate() * 0.72);
    this.begin({
      slot: 'charge', state: 'cast', dur: m.dur, hits: m.hits.slice(0, 1), own: m.own,
      onHit: () => {
        const dx = Math.sin(P.face), dz = Math.cos(P.face), y = P.y + 1.25;
        let len = 15;
        for (let d = 1; d <= 15; d += 0.5) if (!c.walkable(P.x + dx * d, P.z + dz * d) || c.groundY(P.x + dx * d, P.z + dz * d) > y) { len = d; break; }
        V.lance(P.x + dx * 0.7, y, P.z + dz * 0.7, dx, dz, len - 0.7, this.pal);
        c.sfx.fire(); c.sfx.boom(); c.light(P.x + dx * 3, y, P.z + dz * 3, 55);
        let hits = 0, killed = false;
        for (const e of [...c.enemies]) {
          if (e.state === 'dead') continue;
          const px = e.x - P.x, pz = e.z - P.z, along = px * dx + pz * dz, side = Math.abs(px * dz - pz * dx);
          if (along < -0.5 || along > len + e.T.r || side > 0.95 + e.T.r) continue;
          const s = this.strike(e, this.cls.skills.charge.dmg, dx, dz, 8);
          this.burn(e, 1.5);
          hits++; killed ||= s.killed;
        }
        const b = c.boss();
        if (b) { const px = b.x - P.x, pz = b.z - P.z, along = px * dx + pz * dz; if (along > 0 && along < len + b.r && Math.abs(px * dz - pz * dx) < 0.95 + b.r) { c.damageBoss(Math.round(c.atk() * this.cls.skills.charge.dmg), false); hits++; } }
        for (let d = 2; d < len; d += 2.5) c.hitSecrets(P.x + dx * d, P.z + dz * d, 1.5, true);
        V.vfxHooks.shake(0.35); V.vfxHooks.stop(hits ? 0.09 : 0.03);
        if (hits) c.sfx.hit();
        void killed;
      },
    });
  }
  private emberStep(dx: number, dz: number) {
    const c = this.c, P = c.P, x0 = P.x, z0 = P.z;
    let far = 0;
    for (let d = 0.4; d <= 5.6; d += 0.4) { if (!c.walkable(x0 + dx * d, z0 + dz * d)) break; far = d; }
    const x1 = x0 + dx * far, z1 = z0 + dz * far;
    P.face = Math.atan2(dx, dz);
    P.iframes = 0.42;
    const m = this.play(['blink_out', 'dodge', 'Roll'], { speed: 4, dur: 0.3, hits: [] }, 1.6);
    V.blinkOut(x0, P.y, z0, this.pal);
    c.sfx.fire();
    let moved = false;
    const GO = 0.13; // he folds into himself, is gone for a moment, and unfolds at the far end
    this.begin({
      slot: 'roll', state: 'roll', dur: 0.32, hits: [GO], own: m.own, ax: dx, az: dz,
      each: (_dt, a) => { this.hidden = a.t > GO - 0.04 && a.t < GO + 0.03; },
      onHit: () => {
        moved = true;
        P.x = x1; P.z = z1; P.kbx = P.kbz = 0;
        if (c.heroK.has('blink_in')) this.play(['blink_in'], { speed: 1, dur: 0.2, hits: [] }, 1.5);
        V.blinkIn(x1, c.groundY(x1, z1), z1, this.pal);
        if (far > 0.8) {
          V.burnLine(x0, z0, x1, z1, 1.7, this.pal);
          this.zones.push({ x0, z0, x1, z1, left: 1.7, tick: 0 });
        }
        c.sfx.roll();
      },
      cut: () => { this.hidden = false; if (!moved) { P.x = x1; P.z = z1; } },
      done: () => { this.hidden = false; },
    });
  }

  // -------------------------------------------------------------------------------------------------------
  // Scythe fighter
  // -------------------------------------------------------------------------------------------------------
  private sweep() {
    const c = this.c, P = c.P, i = P.combo, fin = i === 2, rate = c.atkSpeed();
    const t = this.aim(5.5);
    if (t) this.faceTo(t.x, t.z);
    const slow = rate * 0.85; // the scythe is heavy: her cuts run a little under the clip's own pace
    const m = fin ? this.play(['combo3', 'Slash3', 'Spin'], { speed: 2.2, dur: 0.88, hits: [0.42] }, slow)
      : this.play(i === 0 ? ['combo1', 'Slash'] : ['combo2', 'Slash2', 'Slash'], { speed: 2.25, dur: 0.62, hits: [0.3] }, slow);
    c.sfx.swing();
    const hitAt = m.hits[0] ?? m.dur * 0.45;
    this.trail.start(this.pal.main, this.pal.hot, fin ? 0.3 : 0.24);
    this.begin({
      slot: 'attack', state: 'attack', dur: m.dur, hits: m.hits.slice(0, 1), own: m.own, trail: [Math.max(0, hitAt - 0.22), hitAt + 0.14],
      speed: (tt) => (tt < hitAt ? 2.2 : 0),
      onHit: () => {
        const r = this.area(P.x, P.z, fin ? 4.0 : 3.6, fin ? 1.7 : 1, fin ? 11 : 6, { cone: fin ? -0.55 : -0.12, secrets: 0 });
        if (c.hitSecrets(P.x + Math.sin(P.face) * 2.4, P.z + Math.cos(P.face) * 2.4, 1.6, false)) r.any = true;
        if (fin) {
          V.groundRing(P.x, P.z, { r0: 1.2, r1: 4.0, w0: 0.3, life: 0.28, color: this.pal.main, edge: this.pal.hot, sides: 14, jag: 0.2 });
          if (r.hits) this.heal(P.maxHp * 0.012 * Math.min(4, r.hits));
          V.vfxHooks.shake(0.14);
        }
        if (r.first && c.G().powers.has('emberfall') && Math.random() < 0.2) c.emberBurst(r.first.x, r.first.z);
        this.landed(r, fin);
      },
      done: () => this.chain(),
    });
  }
  private sidestep(ix: number, iz: number, l: number) {
    const c = this.c, P = c.P;
    let dx: number, dz: number;
    if (l > 0.1) { dx = ix / l; dz = iz / l; }
    else { this.stepSide = -this.stepSide; dx = Math.cos(P.face) * this.stepSide; dz = -Math.sin(P.face) * this.stepSide; } // no direction held: step aside, left then right
    P.iframes = 0.32;
    const m = this.play(['dodge', 'Roll'], { speed: 4.6, dur: 0.26, hits: [] }, 1.5);
    if (!m.own) P.face = Math.atan2(dx, dz);
    c.sfx.roll();
    V.shards(P.x, P.y + 0.2, P.z, this.pal.dark, 5, 2.5, 0.1, 0.35, { up: 1.2, grav: -5 });
    this.begin({ slot: 'roll', state: 'roll', dur: clamp(m.dur, 0.22, 0.34), hits: [], own: m.own, ax: dx, az: dz, speed: (_t, k) => 19 * (1 - k * 0.55) });
  }
  private reap() {
    const c = this.c, P = c.P, R = 4.6 * (c.G().powers.has('cinderCrown') ? 1.25 : 1);
    const m = this.play(['reap_spin', 'Spin'], { speed: 2.2, dur: 0.8, hits: [0.3] });
    const hitAt = m.hits[0];
    c.sfx.swing();
    this.trail.start(this.pal.main, this.pal.hot, 0.34);
    this.later(Math.max(0, hitAt - 0.14), () => V.reapRing(() => ({ x: P.x, y: P.y, z: P.z }), 0.42, R, this.pal, P.face));
    this.begin({
      slot: 'fire', state: 'attack', dur: m.dur, hits: m.hits.slice(0, 1), own: m.own, trail: [Math.max(0, hitAt - 0.26), hitAt + 0.2],
      onHit: () => {
        const r = this.area(P.x, P.z, R, this.cls.skills.fire.dmg * (1 + c.G().fire / 100), 9, { fire: true });
        if (r.hits) this.heal(P.maxHp * 0.02 * Math.min(5, r.hits));
        V.shards(P.x, P.y + 1, P.z, this.pal.main, 14, 10, 0.09, 0.4, { up: 1.5, flat: true });
        V.vfxHooks.shake(0.38); V.vfxHooks.stop(r.hits ? 0.09 : 0.03);
        if (r.any) c.sfx.hit();
      },
      done: () => { P.lastAttack = c.time(); },
    });
  }
  private hook() {
    const c = this.c, P = c.P, RANGE = 10.5, HALF = 0.62;
    const t = this.aim(RANGE);
    if (t) this.faceTo(t.x, t.z);
    const m = this.play(['hook_pull', 'Slash'], { speed: 2.4, dur: 0.6, hits: [0.2] });
    c.sfx.swing();
    this.begin({
      slot: 'whirl', state: 'cast', dur: m.dur, hits: m.hits.slice(0, 1), own: m.own, // the blade bites on the first beat and the drag starts at once (her clip rips it back a moment later)
      onHit: () => {
        const fx = Math.sin(P.face), fz = Math.cos(P.face), cos = Math.cos(HALF);
        V.groundFan(P.x, P.z, P.face, RANGE, HALF, 0.3, this.pal);
        let n = 0;
        const got: E[] = [];
        for (const e of [...c.enemies]) {
          if (e.state === 'dead') continue;
          const dx = e.x - P.x, dz = e.z - P.z, d = Math.hypot(dx, dz);
          if (d > RANGE + e.T.r || (d > 1.5 && (dx * fx + dz * fz) / d < cos)) continue;
          const s = this.strike(e, this.cls.skills.whirl.dmg, -dx, -dz, 0);
          n++;
          if (s.killed || e.T.boss) continue;
          got.push(e);
        }
        got.forEach((e, i) => {
          // each lands on its own spot in a small fan at her feet
          const a = P.face + (got.length > 1 ? (i / (got.length - 1) - 0.5) * 1.5 : 0), rr = 1.9 + e.T.r;
          this.pulls.push({ e, tx: P.x + Math.sin(a) * rr, tz: P.z + Math.cos(a) * rr, left: 0.3 });
          this.stagger(e, 1.0);
          if (i < 7) V.pullChain(() => this.weaponTip(0.55, _b), () => ((e as Foe).state === 'dead' ? null : { x: e.x, y: e.y + 0.9, z: e.z }), 0.36, this.pal);
        });
        const b = c.boss();
        if (b) { const dx = b.x - P.x, dz = b.z - P.z, d = Math.hypot(dx, dz); if (d < RANGE + b.r && (dx * fx + dz * fz) / (d || 1) > cos) { c.damageBoss(Math.round(c.atk() * this.cls.skills.whirl.dmg), false); n++; } }
        if (n) { c.sfx.clang(); V.impact(1); }
      },
    });
  }
  private lantern() {
    const c = this.c, P = c.P;
    const m = this.play(['howl', 'WarCry'], { speed: 2, dur: 0.5, hits: [0.16] });
    this.begin({
      slot: 'cry', state: 'cast', dur: m.own ? 0.72 : m.dur, hits: m.own ? [0.42] : m.hits.slice(0, 1), own: m.own,
      onHit: () => {
        this.lanternT = 9; this.lanternTick = 0.25;
        c.sfx.heal();
        c.floatText('GRAVE LANTERN', P.x, P.y + 2.8, P.z, 'crit');
        V.groundRing(P.x, P.z, { r0: 0.5, r1: 5, w0: 0.5, life: 0.4, color: this.pal.main, edge: this.pal.hot, sides: 12 });
        V.shards(P.x, P.y + 1, P.z, this.pal.main, 14, 3, 0.09, 0.9, { up: 3, grav: 1 });
        V.buffRing(() => ({ x: P.x, y: P.y, z: P.z }), () => this.lanternT, 9, 5, this.pal, 'lantern');
      },
    });
  }
  private leap() {
    const c = this.c, P = c.P, s = this.spot(9, 6);
    this.faceTo(s.x, s.z);
    const dist = Math.hypot(s.x - P.x, s.z - P.z), dx = Math.sin(P.face), dz = Math.cos(P.face);
    const m = this.play(['leap_cleave', 'Spin'], { speed: 2.2, dur: 0.72, hits: [0.42] });
    const hitAt = m.hits[0], t0 = Math.min(0.08, hitAt * 0.3), R = 3.5;
    P.iframes = hitAt;
    c.sfx.roll();
    this.trail.start(this.pal.main, this.pal.hot, 0.3);
    V.ringNow(s.x, s.z, R, 0.12, this.pal.main);
    this.begin({
      slot: 'charge', state: 'roll', dur: m.dur, hits: m.hits.slice(0, 1), own: m.own, ax: dx, az: dz, trail: [t0, hitAt + 0.12],
      speed: (tt) => (tt > t0 && tt < hitAt ? dist / (hitAt - t0) : 0),
      each: (_dt, a) => {
        if (!a.own) this.lift = a.t < hitAt ? Math.sin(clamp((a.t - t0) / (hitAt - t0), 0, 1) * Math.PI) * (1.2 + dist * 0.12) : 0;
        if (a.t < hitAt) V.ringNow(s.x, s.z, R * (0.4 + 0.6 * (a.t / hitAt)), 0.14, this.pal.main, 12, a.t * 3);
      },
      onHit: () => {
        const r = this.area(P.x, P.z, R, this.cls.skills.charge.dmg, 10, { stagger: 0.6 });
        V.groundCrack(P.x, P.z, R, { ...this.pal, hot: '#a6eadc' }, 2.4, 7);
        V.rockSpikes(P.x, P.z, R * 0.6, 7, '#7f918c', '#55645f');
        V.groundRing(P.x, P.z, { r0: 0.5, r1: R, w0: 0.6, life: 0.3, color: this.pal.main, edge: this.pal.hot, sides: 14, jag: 0.3 });
        V.shards(P.x, P.y + 0.3, P.z, this.pal.main, 16, 9, 0.1, 0.5, { up: 5 });
        c.sfx.boom();
        V.vfxHooks.shake(0.5); V.vfxHooks.stop(r.hits ? 0.1 : 0.04);
        if (r.hits) c.sfx.hit();
      },
      done: () => { P.lastAttack = c.time(); },
    });
  }

  // -------------------------------------------------------------------------------------------------------
  // Per frame
  // -------------------------------------------------------------------------------------------------------
  /** Runs the current action for one step and returns the hero's own velocity. main.ts calls it while the hero is attacking, casting or dodging. */
  tick(dt: number): [number, number] {
    const P = this.c.P, a = this.act;
    if (!a || a.state !== P.state) { this.act = null; P.state = 'idle'; return [0, 0]; }
    a.t += dt;
    while (a.hitI < a.hits.length && a.t >= a.hits[a.hitI]) { a.onHit?.(a.hitI++); if (this.act !== a) return [0, 0]; }
    a.each?.(dt, a);
    const k = a.t / a.dur;
    let vx = 0, vz = 0;
    if (a.speed) { const s = a.speed(a.t, k); vx = a.ax * s; vz = a.az * s; }
    if (a.steer) { const [ix, iz] = this.c.moveDir(); vx += ix * a.steer; vz += iz * a.steer; }
    if (a.t >= a.dur) {
      this.act = null; this.lift = 0;
      P.state = 'idle';
      a.done?.();
    }
    return [vx, vz];
  }
  /** Every frame, after the hero's pose is set: timers, bolts, burns, buffs, the blade trail. */
  update(dt: number) {
    const c = this.c, P = c.P;
    // an action cut short by a hit or by death
    if (this.act && this.act.state !== P.state) { const a = this.act; this.act = null; this.lift = 0; this.hidden = false; a.cut?.(); }
    for (const s of SLOT_IDS) this.cd[s] = Math.max(0, this.cd[s] - dt);
    for (let i = this.timers.length - 1; i >= 0; i--) { const t = this.timers[i]; t.t -= dt; if (t.t <= 0) { this.timers.splice(i, 1); t.fn(); } }
    if (this.wait) { this.wait.t -= dt; if (this.wait.t <= 0) this.wait = null; else if (this.canAct() && this.cd[this.wait.slot] <= 0) this.skill(this.wait.slot); }
    if (this.bolts.length) this.updateBolts(dt);
    // burning enemies
    for (let i = this.burns.length - 1; i >= 0; i--) {
      const b = this.burns[i];
      b.left -= dt; b.tick -= dt;
      if ((b.e as Foe).state === 'dead' || !c.enemies.includes(b.e)) { this.burns.splice(i, 1); continue; }
      if (b.tick <= 0) {
        b.tick = 0.5;
        c.damageEnemy(b.e, Math.max(1, Math.round(c.atk() * 0.2)), false, 0, 0, -1);
        V.flare(b.e.x, b.e.y + 0.3, b.e.z, b.e.T.r * 0.7, 1.3, 0.45, this.pal, 4);
      }
      if (b.left <= 0) this.burns.splice(i, 1);
    }
    // the ember step's burning path
    for (let i = this.zones.length - 1; i >= 0; i--) {
      const z = this.zones[i];
      z.left -= dt; z.tick -= dt;
      if (z.tick <= 0) {
        z.tick = 0.4;
        const dx = z.x1 - z.x0, dz = z.z1 - z.z0, l2 = dx * dx + dz * dz || 1;
        for (const e of [...c.enemies]) {
          if (e.state === 'dead') continue;
          const u = clamp(((e.x - z.x0) * dx + (e.z - z.z0) * dz) / l2, 0, 1);
          if (Math.hypot(e.x - (z.x0 + dx * u), e.z - (z.z0 + dz * u)) < 0.9 + e.T.r) { c.damageEnemy(e, Math.max(1, Math.round(c.atk() * this.cls.skills.roll.dmg)), false, 0, 0, -1); this.burn(e, 1); }
        }
      }
      if (z.left <= 0) this.zones.splice(i, 1);
    }
    // hooked enemies sliding in
    for (let i = this.pulls.length - 1; i >= 0; i--) {
      const p = this.pulls[i], e = p.e as Foe;
      p.left -= dt;
      if (e.state === 'dead' || p.left <= 0) { this.pulls.splice(i, 1); continue; }
      const k = Math.min(1, dt / Math.max(dt, p.left + dt) * 2.2), nx = e.x + (p.tx - e.x) * k, nz = e.z + (p.tz - e.z) * k;
      if (c.walkable(nx, nz)) { e.x = nx; e.z = nz; }
      e.kbx = e.kbz = 0;
    }
    // buffs
    this.kindleT = Math.max(0, this.kindleT - dt);
    if (this.lanternT > 0) {
      this.lanternT = Math.max(0, this.lanternT - dt);
      this.lanternTick -= dt;
      if (this.lanternTick <= 0) {
        this.lanternTick = 0.5;
        let drained = 0;
        const dmg = Math.max(1, Math.round(c.atk() * this.cls.skills.cry.dmg));
        for (const e of [...c.enemies]) {
          if (e.state === 'dead' || Math.hypot(e.x - P.x, e.z - P.z) > 5 + e.T.r) continue;
          c.damageEnemy(e, dmg, false, 0, 0, -1);
          drained += dmg;
          if (drained < dmg * 6) V.mote(e.x, e.y + 1, e.z, () => ({ x: P.x, y: P.y + 1.2, z: P.z }), 0.4, this.pal.hot);
        }
        const b = c.boss();
        if (b && Math.hypot(b.x - P.x, b.z - P.z) < 5 + b.r) { c.damageBoss(dmg, false); drained += dmg; }
        if (drained) this.heal(Math.min(P.maxHp * 0.03, drained * 0.2));
      }
    }
    if (this.kind === 'mage') {
      // ash ward: all round, but it eats stamina; and the mark under whoever the next bolt is for
      if (!this.ward) this.ward = V.wardPlates(() => ({ x: P.x, y: P.y, z: P.z }), () => this.kind === 'mage' && P.blocking && P.state === 'idle', this.pal);
      if (P.blocking && P.state === 'idle' && !c.G().powers.has('stoneskin')) P.st = Math.max(0, P.st - 11 * dt);
      if (c.playing() && P.state !== 'dead') V.aimMark(this.aim(13.5), this.pal);
    }
    // the blade trail follows the weapon while a swing is on
    const a = this.act;
    if (a?.trail && a.t >= a.trail[0] && a.t <= a.trail[1]) this.sampleBlade();
    else if (this.trail.active && (!a || !a.trail || a.t > a.trail[1])) this.trail.stop();
  }
  private sampleBlade() {
    const blade = this.c.gear.blade, w = this.c.gear.weapon;
    if (!blade || !w) return;
    blade.updateWorldMatrix(true, false);
    if (w === 'scythe') { _a.set(0, 1.15, 0); _b.set(1.12, 1.09, 0); } // from the shaft under the blade out to its point (the prop's own space): the whole reach of the hook
    else { const r = reachOf(w); _a.set(0, r * 0.28, 0); _b.set(0, r, 0); }
    this.trail.sample(blade.localToWorld(_a), blade.localToWorld(_b));
  }

  // -------------------------------------------------------------------------------------------------------
  // Hooks from main.ts
  // -------------------------------------------------------------------------------------------------------
  /** An enemy died (by any means). */
  onKill(e: E) {
    const P = this.c.P;
    if (this.kindleT > 0) { P.mp = Math.min(P.maxMp, P.mp + 8); V.mote(e.x, e.y + 1, e.z, () => ({ x: P.x, y: P.y + 1.4, z: P.z }), 0.35, this.pal.hot, 0.2); }
    if (this.lanternT > 0) { this.heal(P.maxHp * 0.04); V.mote(e.x, e.y + 1, e.z, () => ({ x: P.x, y: P.y + 1.2, z: P.z }), 0.45, this.pal.hot, 0.28); }
  }
  /** Does a held block stop a blow from this direction? (dot = how far in front of the hero it comes from, -1..1) */
  blocks(dot: number) { return this.kind === 'mage' ? true : dot > 0.15; }
  /** A blow was blocked or parried. */
  onBlock(parry: boolean) {
    const P = this.c.P;
    if (this.kind === 'mage') { this.ward?.flash(); V.shards(P.x, P.y + 1.2, P.z, this.pal.main, parry ? 14 : 6, 6, 0.09, 0.4, { up: 2 }); }
    else V.bashBurst(P.x + Math.sin(P.face) * 0.8, P.y + 1.3, P.z + Math.cos(P.face) * 0.8, P.face, this.pal, parry ? 1 : 0.6);
  }

  // -------------------------------------------------------------------------------------------------------
  // Action bar
  // -------------------------------------------------------------------------------------------------------
  /** Put this class's glyphs and names on the action bar and the touch buttons. */
  paintHud() {
    if (!this.live) return;
    this.els = {}; this.cdEls = {};
    for (const s of SLOT_IDS) {
      const sk = this.cls.skills[s];
      const els = s === 'block' ? [document.getElementById('blockslot'), document.getElementById('blockbtn')] : [...document.querySelectorAll<HTMLElement>(`#actionbar [data-act='${s}'], #touch [data-act='${s}']`)];
      const list = els.filter((e): e is HTMLElement => !!e);
      this.els[s] = list;
      this.cdEls[s] = list.map((e) => e.querySelector<HTMLElement>('.cd')).filter((e): e is HTMLElement => !!e);
      const cost = sk.mp ? ` (${sk.mp} MP)` : sk.st ? ` (${sk.st} stamina)` : '';
      for (const el of list) {
        const ico = el.querySelector<HTMLElement>('[data-ico]');
        if (ico) { ico.dataset.ico = sk.icon; ico.dataset.icoDone = sk.icon; ico.innerHTML = icon(sk.icon as IconName); }
        const label = `${sk.name}${cost}: ${sk.text}`;
        if (el.hasAttribute('title')) el.title = label;
        if (el.hasAttribute('aria-label')) el.setAttribute('aria-label', `${sk.name}${s === 'block' ? ' (hold)' : ''}`);
        el.dataset.cls = this.kind;
      }
    }
  }
  /** Cooldown shutters and "can't afford it" dimming. Call every frame while the HUD shows. */
  hud(warCry: boolean) {
    const P = this.c.P;
    for (const s of CD_SLOTS) {
      const sk = this.cls.skills[s], h = `${sk.cd ? (this.cd[s] / sk.cd) * 100 : 0}%`;
      for (const cd of this.cdEls[s] ?? []) if (cd.style.height !== h) cd.style.height = h;
      const off = P.mp < sk.mp, ready = !off && this.cd[s] <= 0;
      for (const el of this.els[s] ?? []) { el.classList.toggle('off', off); el.classList.toggle('ready', ready); }
    }
    const rollOff = P.st < this.cls.skills.roll.st;
    for (const el of this.els.roll ?? []) el.classList.toggle('off', rollOff);
    const lit = warCry || this.kindleT > 0 || this.lanternT > 0;
    for (const el of this.els.cry ?? []) el.classList.toggle('warcry', lit);
  }
}
