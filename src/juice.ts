// Juice: the loud, bright layer on top of the game. Combo counter, kill streaks, hype words, the big level-up
// show, achievements, a rolling gold counter and reward chests. All screen-space DOM, none of it blocks input.
import { sfx } from './sound';
import { icon } from './icons';

const el = (cls: string, html = '', parent: HTMLElement = document.body) => {
  const d = document.createElement('div');
  d.className = cls;
  d.innerHTML = html;
  parent.append(d);
  return d;
};
const after = (ms: number, fn: () => void) => window.setTimeout(fn, ms);

// ---------- combo ----------
const COMBO_WINDOW = 3;
const WORDS: Array<[number, string]> = [[10, 'NICE!'], [20, 'AWESOME!'], [35, 'INSANE!'], [50, 'UNSTOPPABLE!'], [75, 'GODLIKE!'], [100, 'LEGENDARY!!']];
let combo = 0, comboT = 0, best = 0;
let comboEl: HTMLElement | null = null;
function comboBox() {
  if (!comboEl) comboEl = el('jx-combo', '<b class="n">0</b><span class="w">HIT COMBO</span><span class="m"></span><i class="t"><i></i></i>');
  return comboEl;
}
const tier = (n: number) => (n >= 75 ? 5 : n >= 50 ? 4 : n >= 35 ? 3 : n >= 20 ? 2 : n >= 10 ? 1 : 0);

// ---------- kill streak ----------
const STREAK = ['', '', 'DOUBLE KILL', 'TRIPLE KILL', 'QUAD KILL', 'RAMPAGE!', 'RAMPAGE!', 'MASSACRE!', 'MASSACRE!', 'MASSACRE!', 'GODLIKE!'];
let streak = 0, streakT = 0;

// ---------- center-screen hype words ----------
let popEl: HTMLElement | null = null;
function pop(text: string, cls = '', sub = '') {
  popEl?.remove();
  const p = el(`jx-pop ${cls}`, `<b>${text}</b>${sub ? `<small>${sub}</small>` : ''}`);
  popEl = p;
  after(1300, () => { p.remove(); if (popEl === p) popEl = null; });
}

// ---------- gold counter that rolls up and bumps ----------
let goldShown = -1, goldTarget = 0, goldBump = 0;

// ---------- achievements ----------
const ACH_KEY = 'embervale-ach';
let ach: Record<string, 1> = {};
try { ach = JSON.parse(localStorage.getItem(ACH_KEY) || '{}'); } catch { /* ignore */ }
let achQueue: Array<[string, string]> = [], achT = 0;
let chestOpen = false;

export const juice = {
  /** a blow landed: the combo climbs */
  hit() {
    combo++; comboT = COMBO_WINDOW;
    best = Math.max(best, combo);
    if (combo < 3) return;
    const b = comboBox();
    b.className = `jx-combo on t${tier(combo)}`;
    (b.querySelector('.n') as HTMLElement).textContent = String(combo);
    const m = juice.mult();
    (b.querySelector('.m') as HTMLElement).textContent = m > 1.001 ? `×${m.toFixed(1)} GOLD & XP` : '';
    b.classList.remove('bump'); void b.offsetWidth; b.classList.add('bump');
    sfx.combo(combo);
    const w = WORDS.find(([n]) => n === combo);
    if (w) { pop(w[1], `combo t${tier(combo)}`, `${combo} HIT COMBO`); sfx.hype(tier(combo)); }
  },
  /** gold and XP multiplier from the combo: up to ×2 at 50 hits */
  mult() { return 1 + Math.min(combo, 50) * 0.02; },
  combo: () => combo,
  /** something died: streak words when kills come quick */
  kill(): number {
    streak = streakT > 0 ? streak + 1 : 1;
    streakT = 2.6;
    if (streak >= 2) { pop(STREAK[Math.min(streak, STREAK.length - 1)], 'streak', streak >= 5 ? `${streak} KILLS` : ''); sfx.hype(streak); }
    return streak;
  },
  busy: () => chestOpen,
  pop,
  /** the big level-up show: flash, rays, confetti, the new number, what you gained */
  levelUp(lvl: number, gains: string[]) {
    sfx.fanfare();
    const o = el('jx-level', `
      <div class="jx-fl"></div><div class="jx-rays"></div>
      <div class="jx-card"><b class="t">LEVEL UP!</b><div class="lv">${lvl}</div><div class="jx-gains">${gains.map((g) => `<span>${g}</span>`).join('')}</div></div>`);
    const colors = ['#ffd23f', '#ff5e7e', '#4fe3ff', '#7dff6a', '#c77dff', '#ff9f1c', '#ffffff'];
    for (let i = 0; i < 90; i++) {
      const c = el('jx-cf', '', o);
      c.style.left = `${Math.random() * 100}%`;
      c.style.background = colors[i % colors.length];
      c.style.animationDelay = `${Math.random() * 0.5}s`;
      c.style.animationDuration = `${1.6 + Math.random() * 1.4}s`;
      c.style.setProperty('--dx', `${(Math.random() - 0.5) * 240}px`);
      c.style.setProperty('--r', `${(Math.random() - 0.5) * 1440}deg`);
      if (i % 3 === 0) { c.style.width = '8px'; c.style.height = '8px'; c.style.borderRadius = '50%'; }
    }
    after(3000, () => o.remove());
  },
  /** a one-time goal reached: a card slides down with its reward */
  achieve(id: string, title: string, sub: string): boolean {
    if (ach[id]) return false;
    ach[id] = 1;
    try { localStorage.setItem(ACH_KEY, JSON.stringify(ach)); } catch { /* ignore */ }
    achQueue.push([title, sub]);
    return true;
  },
  /** the HUD gold number: rolls toward the real amount and bumps when it goes up */
  gold(n: number, node: HTMLElement) {
    if (goldShown < 0) goldShown = n;
    goldTarget = n;
    if (goldShown > goldTarget) goldShown = goldTarget;
    node.textContent = String(Math.round(goldShown));
    const box = node.parentElement;
    if (box) box.classList.toggle('jx-bump', goldBump > 0);
  },
  coinIn() { goldBump = 0.15; },
  tick(dt: number) {
    if (comboT > 0) {
      comboT -= dt;
      if (comboEl) ((comboEl.querySelector('.t i') as HTMLElement).style.width = `${Math.max(0, comboT / COMBO_WINDOW) * 100}%`);
      if (comboT <= 0) {
        if (combo >= 10) pop(`${combo} HIT COMBO`, 'end', `best ${best}`);
        combo = 0;
        comboEl?.classList.remove('on');
      }
    }
    streakT -= dt;
    goldBump -= dt;
    if (goldShown < goldTarget) goldShown = Math.min(goldTarget, goldShown + Math.max(1, (goldTarget - goldShown) * dt * 8));
    achT -= dt;
    if (achT <= 0 && achQueue.length) {
      const [t, s] = achQueue.shift()!;
      const a = el('jx-ach', `<span class="ic">${icon('star', 30)}</span><div><small>ACHIEVEMENT</small><b>${t}</b><span>${s}</span></div>`);
      sfx.quest();
      after(3200, () => a.remove());
      achT = 3.4;
    }
  },
  reset() { combo = 0; comboT = 0; streak = 0; comboEl?.classList.remove('on'); },
  /**
   * A reward chest in the middle of the screen: it bounces until you open it (click, tap or any key),
   * then bursts and shows what was inside. onOpen gives the rewards (it is called once) and returns their lines.
   */
  chest(title: string, sub: string, onOpen: () => Array<{ text: string; cls?: string }>, onClose?: () => void) {
    const o = el('jx-chest', `
      <div class="jx-glow"></div>
      <div class="jx-head"><b>${title}</b><small>${sub}</small></div>
      <button class="jx-box" aria-label="Open the chest">${icon('chest', 150)}</button>
      <div class="jx-hint">TAP TO OPEN</div>
      <div class="jx-loot"></div>`);
    let opened = false;
    chestOpen = true;
    sfx.hype(0);
    const open = () => {
      if (opened) return;
      opened = true;
      sfx.drumroll(0.6);
      o.classList.add('shaking');
      after(650, () => {
        sfx.chest();
        o.classList.remove('shaking'); o.classList.add('open');
        const lines = onOpen();
        const loot = o.querySelector('.jx-loot') as HTMLElement;
        lines.forEach((l, i) => after(250 + i * 330, () => { el(`jx-r ${l.cls ?? ''}`, l.text, loot); sfx.tink(i * 3); }));
        after(400 + lines.length * 330, () => {
          const b = document.createElement('button');
          b.className = 'jx-go'; b.textContent = "LET'S GO!";
          b.onclick = (e) => { e.stopPropagation(); close(); };
          o.append(b); b.focus();
        });
      });
    };
    const close = () => { chestOpen = false; o.classList.add('bye'); window.removeEventListener('keydown', key, true); after(250, () => o.remove()); onClose?.(); };
    const key = (e: KeyboardEvent) => { e.stopPropagation(); e.preventDefault(); if (!opened) open(); else if (o.querySelector('.jx-go')) close(); };
    o.addEventListener('pointerdown', (e) => { e.stopPropagation(); if (!opened) open(); });
    window.addEventListener('keydown', key, true);
  },
};
