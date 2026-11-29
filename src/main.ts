import './style.css';
import { buildMap, H, SOLID, TILE, W } from './map';

// ---------- Canvas setup ----------
const canvas = document.querySelector<HTMLCanvasElement>('#game')!;
const ctx = canvas.getContext('2d')!;
const VW = 320; // game view size (drawn at 2x for crisp text)
const VH = 240;
canvas.width = VW * 2;
canvas.height = VH * 2;
ctx.setTransform(2, 0, 0, 2, 0, 0);
ctx.imageSmoothingEnabled = false;
const FONT = 'bold 9px ui-monospace, Menlo, Consolas, monospace';

// ---------- Helpers ----------
type Dir = 'up' | 'down' | 'left' | 'right';
const DIRS: Record<Dir, [number, number]> = { up: [0, -1], down: [0, 1], left: [-1, 0], right: [1, 0] };
const rnd = (a: number, b: number) => a + Math.floor(Math.random() * (b - a + 1));
const clamp = (v: number, a: number, b: number) => Math.max(a, Math.min(b, v));

// ---------- Sound (tiny beeps) ----------
let audio: AudioContext | null = null;
function sfx(kind: 'step' | 'hit' | 'heal' | 'ok' | 'level' | 'fire' | 'hurt') {
  try {
    audio ??= new AudioContext();
    const tones: Record<string, [number, number, OscillatorType]> = {
      step: [180, 0.03, 'square'], hit: [120, 0.12, 'sawtooth'], heal: [660, 0.25, 'sine'],
      ok: [520, 0.06, 'square'], level: [880, 0.4, 'triangle'], fire: [300, 0.2, 'sawtooth'], hurt: [90, 0.15, 'square'],
    };
    const [freq, len, type] = tones[kind];
    const o = audio.createOscillator();
    const v = audio.createGain();
    o.type = type;
    o.frequency.setValueAtTime(freq, audio.currentTime);
    if (kind === 'level' || kind === 'heal') o.frequency.linearRampToValueAtTime(freq * 1.5, audio.currentTime + len);
    v.gain.setValueAtTime(0.06, audio.currentTime);
    v.gain.exponentialRampToValueAtTime(0.0001, audio.currentTime + len);
    o.connect(v).connect(audio.destination);
    o.start();
    o.stop(audio.currentTime + len);
  } catch { /* no sound available */ }
}

// ---------- Input ----------
type Key = Dir | 'ok' | 'back';
const held = new Set<Key>();
let pressed: Key[] = [];
const KEYS: Record<string, Key> = {
  ArrowUp: 'up', w: 'up', W: 'up', ArrowDown: 'down', s: 'down', S: 'down',
  ArrowLeft: 'left', a: 'left', A: 'left', ArrowRight: 'right', d: 'right', D: 'right',
  ' ': 'ok', Enter: 'ok', z: 'ok', Z: 'ok', x: 'back', X: 'back', Escape: 'back', Backspace: 'back',
};
addEventListener('keydown', (e) => {
  const k = KEYS[e.key];
  if (!k) return;
  e.preventDefault();
  if (!e.repeat) pressed.push(k);
  held.add(k);
});
addEventListener('keyup', (e) => {
  const k = KEYS[e.key];
  if (k) held.delete(k);
});
addEventListener('blur', () => held.clear());
document.querySelectorAll<HTMLButtonElement>('[data-key]').forEach((btn) => {
  const k = btn.dataset.key as Key;
  btn.addEventListener('pointerdown', (e) => {
    e.preventDefault();
    btn.setPointerCapture(e.pointerId);
    pressed.push(k);
    held.add(k);
  });
  const up = () => held.delete(k);
  btn.addEventListener('pointerup', up);
  btn.addEventListener('pointercancel', up);
  btn.addEventListener('lostpointercapture', up);
});

// ---------- Player ----------
const START: [number, number] = [20, 26];
const player = {
  x: START[0], y: START[1], dir: 'up' as Dir,
  lvl: 1, hp: 30, maxHp: 30, mp: 10, maxMp: 10, atk: 6, def: 2,
  xp: 0, next: 20, gold: 0, potions: 2,
};
let move: { fx: number; fy: number; tx: number; ty: number; t: number } | null = null;
let stepsSinceFight = 0;
let wardenBeaten = false;

// ---------- Enemies ----------
interface Enemy { name: string; kind: string; hp: number; atk: number; def: number; xp: number; gold: number; boss?: boolean }
const ENEMIES: Record<string, Enemy> = {
  slime: { name: 'Slime', kind: 'slime', hp: 12, atk: 4, def: 0, xp: 6, gold: 3 },
  bat: { name: 'Cave Bat', kind: 'bat', hp: 10, atk: 5, def: 1, xp: 7, gold: 4 },
  goblin: { name: 'Goblin', kind: 'goblin', hp: 22, atk: 8, def: 2, xp: 14, gold: 8 },
  wolf: { name: 'Grey Wolf', kind: 'wolf', hp: 28, atk: 10, def: 3, xp: 18, gold: 10 },
  warden: { name: 'Stone Warden', kind: 'warden', hp: 100, atk: 13, def: 5, xp: 0, gold: 0, boss: true },
};

// ---------- People, signs and chests ----------
interface Entity {
  x: number; y: number; kind: 'person' | 'sign' | 'chest' | 'boss';
  body?: string; hair?: string; dir?: Dir; opened?: boolean;
  talk: () => string[]; after?: () => void;
}
const entities: Entity[] = [
  {
    x: 13, y: 25, kind: 'person', body: '#7a4fb5', hair: '#ddd', dir: 'down',
    talk: () => wardenBeaten
      ? ['ELDER: You did it! The Warden sleeps again.', 'ELDER: Our valley owes you everything.']
      : ['ELDER: Ah, a traveler! Our valley is in danger.', 'ELDER: The Stone Warden has woken in the mountains to the north.',
        'ELDER: Cross the river and climb the pass to face it.', 'ELDER: Monsters hide in the tall grass. Fight them to grow stronger!'],
  },
  {
    x: 28, y: 25, kind: 'person', body: '#e8e8e8', hair: '#c0392b', dir: 'down',
    talk: () => ['HEALER: You look tired. Rest a moment...', 'Your HP and MP are fully restored!'],
    after: () => { player.hp = player.maxHp; player.mp = player.maxMp; sfx('heal'); },
  },
  {
    x: 17, y: 27, kind: 'person', body: '#2e8b57', hair: '#5a3a1a', dir: 'up',
    talk: () => {
      if (player.gold >= 10) {
        player.gold -= 10;
        player.potions++;
        sfx('ok');
        return ['SHOP: One potion, coming up! (-10 gold)', `You now have ${player.potions} potions.`];
      }
      return ['SHOP: Potions heal 25 HP. They cost 10 gold.', `SHOP: You have ${player.gold} gold. Come back with more!`];
    },
  },
  {
    x: 24, y: 23, kind: 'person', body: '#e67e22', hair: '#2c1a0a', dir: 'left',
    talk: () => ['KID: I saw a slime in the tall grass!', 'KID: Press the fire spell when a monster is tough!'],
  },
  {
    x: 21, y: 15, kind: 'person', body: '#7f8c8d', hair: '#333', dir: 'left',
    talk: () => player.lvl < 4
      ? ['GUARD: The north side has goblins and wolves.', "GUARD: I'd get to level 4 before facing the Warden."]
      : ['GUARD: You look strong now. Good luck up there!'],
  },
  { x: 19, y: 22, kind: 'sign', talk: () => ['SIGN: North - Warden Pass.  East - Healer.  West - Elder.'] },
  { x: 21, y: 7, kind: 'sign', talk: () => ['SIGN: Danger! Stone Warden ahead.'] },
  { x: 5, y: 8, kind: 'chest', talk: () => openChest(5, 8, 'potion') },
  { x: 34, y: 16, kind: 'chest', talk: () => openChest(34, 16, 'gold') },
  { x: 33, y: 9, kind: 'chest', talk: () => openChest(33, 9, 'potion') },
  {
    x: 20, y: 2, kind: 'boss',
    talk: () => ['The ground trembles...', 'STONE WARDEN: WHO DARES WAKE ME?'],
    after: () => startBattle('warden'),
  },
];

function openChest(x: number, y: number, prize: 'potion' | 'gold'): string[] {
  const c = entities.find((e) => e.x === x && e.y === y)!;
  if (c.opened) return ['The chest is empty.'];
  c.opened = true;
  sfx('level');
  if (prize === 'potion') { player.potions++; return ['You found a Potion!']; }
  player.gold += 25;
  return ['You found 25 gold!'];
}

const map = buildMap(entities.map((e) => [e.x, e.y]));

// ---------- Game state ----------
type Mode = 'title' | 'explore' | 'dialog' | 'battle' | 'gameover' | 'win';
let mode: Mode = 'title';
let time = 0;

// Dialog with a typewriter effect
let dialog: { lines: string[]; i: number; shown: number; after?: () => void } | null = null;
function say(lines: string[], after?: () => void) {
  dialog = { lines, i: 0, shown: 0, after };
  mode = 'dialog';
}

// ---------- Battle ----------
interface Battle {
  enemy: Enemy; hp: number; eShown: number; pShown: number; mpShown: number;
  menu: number; phase: 'menu' | 'msg'; msg: string; queue: Array<{ text: string; fx?: () => void }>;
  turn: number; flash: number; shake: number; done?: () => void; intro: number;
}
let battle: Battle | null = null;
const MENU = ['Attack', 'Fire (4 MP)', 'Potion', 'Run'];

function startBattle(key: string) {
  const enemy = { ...ENEMIES[key] };
  battle = {
    enemy, hp: enemy.hp, eShown: enemy.hp, pShown: player.hp, mpShown: player.mp,
    menu: 0, phase: 'msg', msg: '', queue: [], turn: 0, flash: 0, shake: 0, intro: 1,
  };
  mode = 'battle';
  stepsSinceFight = 0;
  addMsg(enemy.boss ? 'The Stone Warden rises!' : `A wild ${enemy.name} appears!`);
  nextMsg();
}

function addMsg(text: string, fx?: () => void) { battle!.queue.push({ text, fx }); }
function nextMsg() {
  const b = battle!;
  const step = b.queue.shift();
  if (!step) {
    if (b.done) { const d = b.done; battle = null; d(); return; }
    b.phase = 'menu';
    return;
  }
  b.phase = 'msg';
  b.msg = step.text;
  step.fx?.();
}

function playerTurn(choice: number) {
  const b = battle!;
  const e = b.enemy;
  b.turn++;
  if (choice === 0) {
    const crit = Math.random() < 0.1;
    let dmg = Math.max(1, player.atk - e.def + rnd(-1, 2));
    if (crit) dmg *= 2;
    b.hp = Math.max(0, b.hp - dmg);
    const left = b.hp;
    addMsg('You swing your sword!');
    addMsg(crit ? `Critical hit! ${dmg} damage!` : `${e.name} takes ${dmg} damage.`, () => { b.eShown = left; b.flash = 0.3; sfx('hit'); });
  } else if (choice === 1) {
    if (player.mp < 4) { addMsg('Not enough MP!'); nextMsg(); return; }
    player.mp -= 4;
    const mpLeft = player.mp;
    const dmg = Math.round(player.atk * 1.5) + rnd(0, 3);
    b.hp = Math.max(0, b.hp - dmg);
    const left = b.hp;
    addMsg('You cast Fire!', () => { b.mpShown = mpLeft; sfx('fire'); });
    addMsg(`${e.name} burns for ${dmg} damage!`, () => { b.eShown = left; b.flash = 0.3; });
  } else if (choice === 2) {
    if (player.potions <= 0) { addMsg('You have no potions!'); nextMsg(); return; }
    player.potions--;
    player.hp = Math.min(player.maxHp, player.hp + 25);
    const hpNow = player.hp;
    addMsg('You drink a potion. +25 HP!', () => { b.pShown = hpNow; sfx('heal'); });
  } else {
    if (e.boss) addMsg("You can't run from this fight!");
    else if (Math.random() < 0.6) {
      addMsg('You got away safely!');
      b.done = () => { mode = 'explore'; };
      nextMsg();
      return;
    } else addMsg("Couldn't get away!");
  }

  if (b.hp <= 0) win();
  else enemyTurn();
  nextMsg();
}

function enemyTurn() {
  const b = battle!;
  const e = b.enemy;
  const quake = e.boss && b.turn % 3 === 0;
  if (Math.random() < 0.08 && !quake) {
    addMsg(`${e.name} attacks... but you dodge!`);
    return;
  }
  const dmg = quake
    ? Math.max(1, Math.round(e.atk * 1.5) - player.def + rnd(0, 3))
    : Math.max(1, e.atk - player.def + rnd(-1, 2));
  player.hp = Math.max(0, player.hp - dmg);
  const hpNow = player.hp;
  addMsg(quake ? 'The Warden stomps the ground! QUAKE!' : `${e.name} attacks!`);
  addMsg(`You take ${dmg} damage.`, () => { b.pShown = hpNow; b.shake = 0.3; sfx('hurt'); });
  if (player.hp <= 0) {
    addMsg('You collapse...');
    b.done = () => { mode = 'gameover'; };
  }
}

function win() {
  const b = battle!;
  const e = b.enemy;
  addMsg(`${e.name} is defeated!`);
  if (e.boss) {
    wardenBeaten = true;
    const i = entities.findIndex((x) => x.kind === 'boss');
    entities.splice(i, 1);
    b.done = () => { mode = 'win'; };
    return;
  }
  player.xp += e.xp;
  player.gold += e.gold;
  addMsg(`You gain ${e.xp} XP and ${e.gold} gold.`);
  while (player.xp >= player.next) {
    player.xp -= player.next;
    player.next = Math.floor(player.next * 1.6);
    player.lvl++;
    player.maxHp += 8; player.maxMp += 3; player.atk += 2; player.def += 1;
    player.hp = player.maxHp; player.mp = player.maxMp;
    const lvl = player.lvl;
    addMsg(`LEVEL UP! You are now level ${lvl}!`, () => sfx('level'));
    addMsg('HP and MP restored. ATK and DEF went up!');
  }
  b.done = () => { mode = 'explore'; };
}

// ---------- Exploring ----------
function blocked(x: number, y: number) {
  if (x < 0 || y < 0 || x >= W || y >= H) return true;
  if (SOLID.has(map[y][x])) return true;
  return entities.some((e) => e.x === x && e.y === y);
}

function interact() {
  let [dx, dy] = DIRS[player.dir];
  let tx = player.x + dx;
  let ty = player.y + dy;
  if (map[ty]?.[tx] === 'S') { tx += dx; ty += dy; } // talk across the shop counter
  const e = entities.find((n) => n.x === tx && n.y === ty);
  if (!e) return;
  if (e.kind === 'person') e.dir = ({ up: 'down', down: 'up', left: 'right', right: 'left' } as const)[player.dir];
  sfx('ok');
  say(e.talk(), e.after);
}

function updateExplore(dt: number) {
  if (move) {
    move.t += dt / 0.14;
    if (move.t >= 1) {
      player.x = move.tx;
      player.y = move.ty;
      move = null;
      stepsSinceFight++;
      if (map[player.y][player.x] === '"' && stepsSinceFight > 3 && Math.random() < 0.14) {
        const north = player.y < 12;
        const r = Math.random();
        startBattle(north ? (r < 0.45 ? 'goblin' : r < 0.8 ? 'wolf' : 'bat') : (r < 0.5 ? 'slime' : 'bat'));
        return;
      }
    } else return;
  }
  for (const k of pressed) if (k === 'ok') { interact(); return; }
  const d = (['up', 'down', 'left', 'right'] as Dir[]).find((k) => held.has(k));
  if (d) {
    player.dir = d;
    const [dx, dy] = DIRS[d];
    if (!blocked(player.x + dx, player.y + dy)) {
      move = { fx: player.x, fy: player.y, tx: player.x + dx, ty: player.y + dy, t: 0 };
      if (stepsSinceFight % 2 === 0) sfx('step');
    }
  }
}

// ---------- Main update ----------
function update(dt: number) {
  time += dt;
  const keys = pressed;
  if (mode === 'title') {
    if (keys.includes('ok')) { sfx('ok'); say(['Welcome, hero!', 'Talk to the Elder in the village to begin your quest.']); }
  } else if (mode === 'explore') {
    updateExplore(dt);
  } else if (mode === 'dialog' && dialog) {
    dialog.shown += dt * 60;
    const line = dialog.lines[dialog.i];
    if (keys.includes('ok') || keys.includes('back')) {
      if (dialog.shown < line.length) dialog.shown = line.length;
      else if (++dialog.i >= dialog.lines.length) {
        const after = dialog.after;
        dialog = null;
        mode = 'explore';
        after?.();
      } else dialog.shown = 0;
    }
  } else if (mode === 'battle' && battle) {
    const b = battle;
    b.flash = Math.max(0, b.flash - dt);
    b.shake = Math.max(0, b.shake - dt);
    b.intro = Math.max(0, b.intro - dt * 2);
    for (const k of keys) {
      if (!battle) break;
      if (b.phase === 'msg' && (k === 'ok' || k === 'back')) nextMsg();
      else if (b.phase === 'menu') {
        if (k === 'up') b.menu = (b.menu + 3) % 4;
        if (k === 'down') b.menu = (b.menu + 1) % 4;
        if (k === 'left' || k === 'right') b.menu = (b.menu + 2) % 4;
        if (k === 'ok') { sfx('ok'); playerTurn(b.menu); }
      }
    }
  } else if (mode === 'gameover') {
    if (keys.includes('ok')) {
      player.x = START[0]; player.y = START[1]; player.dir = 'up';
      player.hp = player.maxHp; player.mp = player.maxMp;
      const lost = Math.floor(player.gold / 2);
      player.gold -= lost;
      say(['You wake up back in the village...', `You dropped ${lost} gold.`]);
    }
  } else if (mode === 'win') {
    if (keys.includes('ok')) say(['Thanks for playing!', 'You can keep exploring the valley.']);
  }
  pressed = [];
}

// ---------- Drawing ----------
function rect(x: number, y: number, w: number, h: number, c: string) {
  ctx.fillStyle = c;
  ctx.fillRect(x, y, w, h);
}

function text(s: string, x: number, y: number, c = '#fff', align: CanvasTextAlign = 'left') {
  ctx.font = FONT;
  ctx.textAlign = align;
  ctx.textBaseline = 'top';
  ctx.fillStyle = '#000a';
  ctx.fillText(s, x + 1, y + 1);
  ctx.fillStyle = c;
  ctx.fillText(s, x, y);
}

function wrap(s: string, maxW: number) {
  ctx.font = FONT;
  const words = s.split(' ');
  const lines: string[] = [];
  let cur = '';
  for (const w of words) {
    const t = cur ? cur + ' ' + w : w;
    if (ctx.measureText(t).width > maxW && cur) { lines.push(cur); cur = w; } else cur = t;
  }
  if (cur) lines.push(cur);
  return lines;
}

function panel(x: number, y: number, w: number, h: number) {
  rect(x, y, w, h, '#1b1f3a');
  ctx.strokeStyle = '#e8e0c8';
  ctx.lineWidth = 1;
  ctx.strokeRect(x + 1.5, y + 1.5, w - 3, h - 3);
}

function bar(x: number, y: number, w: number, v: number, max: number, c: string) {
  rect(x, y, w, 4, '#000');
  rect(x, y, Math.round((w * clamp(v, 0, max)) / max), 4, c);
}

function hash(x: number, y: number) { return ((x * 73856093) ^ (y * 19349663)) >>> 0; }

function drawTile(c: string, x: number, y: number, sx: number, sy: number) {
  const h = hash(x, y);
  const grass = () => {
    rect(sx, sy, 16, 16, '#5aa04a');
    rect(sx + (h % 13), sy + ((h >> 4) % 13), 2, 2, '#4c8c3e');
    rect(sx + ((h >> 8) % 13), sy + ((h >> 12) % 13), 1, 2, '#6cb85a');
  };
  switch (c) {
    case '.': grass(); break;
    case 'F': {
      grass();
      const cols = ['#f4d03f', '#ec7063', '#f5f5f5', '#af7ac5'];
      rect(sx + 4, sy + 5, 2, 2, cols[h % 4]);
      rect(sx + 10, sy + 10, 2, 2, cols[(h >> 3) % 4]);
      break;
    }
    case '"':
      rect(sx, sy, 16, 16, '#3f8a3a');
      for (let i = 0; i < 4; i++) {
        const bx = sx + 1 + i * 4;
        const sway = Math.round(Math.sin(time * 3 + x + i) * 0.8);
        rect(bx + sway, sy + 4 + (i % 2) * 2, 1, 8, '#2d6b2a');
        rect(bx + 2 + sway, sy + 2 + (i % 2) * 3, 1, 9, '#5cb84c');
      }
      break;
    case 'T':
      grass();
      rect(sx + 6, sy + 10, 4, 6, '#6b4423');
      rect(sx + 2, sy + 2, 12, 9, '#2e6b2a');
      rect(sx + 4, sy, 8, 12, '#2e6b2a');
      rect(sx + 4, sy + 2, 4, 3, '#3f8a3a');
      break;
    case '~': {
      rect(sx, sy, 16, 16, '#3a7bd5');
      const o = Math.floor(time * 4 + x * 3 + y * 5) % 16;
      rect(sx + o % 12, sy + 4, 4, 1, '#8fc1ff');
      rect(sx + (o + 7) % 12, sy + 11, 3, 1, '#8fc1ff');
      break;
    }
    case 'B':
      rect(sx, sy, 16, 16, '#3a7bd5');
      rect(sx + 1, sy, 14, 16, '#a0703c');
      for (let i = 0; i < 4; i++) rect(sx + 1, sy + i * 4 + 3, 14, 1, '#6b4423');
      break;
    case '=':
      rect(sx, sy, 16, 16, '#c8a96a');
      rect(sx + (h % 12), sy + ((h >> 5) % 12), 2, 1, '#b08f52');
      break;
    case ':':
      rect(sx, sy, 16, 16, '#8a8a92');
      rect(sx, sy + 7, 16, 1, '#76767e');
      rect(sx + ((y % 2) ? 4 : 11), sy, 1, 7, '#76767e');
      rect(sx + ((y % 2) ? 11 : 4), sy + 8, 1, 8, '#76767e');
      break;
    case 'R':
      rect(sx, sy, 16, 16, '#6e6458');
      rect(sx + 1, sy + 3, 14, 12, '#9a8f80');
      rect(sx + 3, sy + 1, 9, 6, '#b3a898');
      rect(sx + 9, sy + 9, 5, 5, '#857a6c');
      break;
    case 'r':
      rect(sx, sy, 16, 16, '#b0413e');
      for (let i = 0; i < 4; i++) rect(sx, sy + i * 4 + 3, 16, 1, '#8a2f2c');
      break;
    case 'H':
      rect(sx, sy, 16, 16, '#e3cfa3');
      rect(sx, sy + 15, 16, 1, '#a88c5a');
      if ((x + y) % 3 === 0) { rect(sx + 4, sy + 4, 8, 6, '#5d8fc9'); rect(sx + 7, sy + 4, 1, 6, '#e3cfa3'); }
      break;
    case 'D':
      rect(sx, sy, 16, 16, '#e3cfa3');
      rect(sx + 3, sy + 2, 10, 14, '#6b4423');
      rect(sx + 10, sy + 9, 2, 2, '#f4d03f');
      break;
    case 'S':
      rect(sx, sy, 16, 16, '#5aa04a');
      rect(sx, sy + 4, 16, 10, '#8b5a2b');
      rect(sx, sy + 4, 16, 2, '#a8743d');
      if (x === 17) { rect(sx + 5, sy + 1, 6, 4, '#e74c3c'); rect(sx + 7, sy, 2, 2, '#ccc'); }
      break;
  }
}

function drawPerson(sx: number, sy: number, body: string, hair: string, dir: Dir, frame: number) {
  rect(sx + 3, sy + 14, 10, 2, '#0003');
  rect(sx + 5, sy + 12 - (frame === 1 ? 1 : 0), 2, 3, '#3a2a1a');
  rect(sx + 9, sy + 12 - (frame === 2 ? 1 : 0), 2, 3, '#3a2a1a');
  rect(sx + 4, sy + 7, 8, 6, body);
  rect(sx + 4, sy + 2, 8, 6, '#f1c27d');
  rect(sx + 4, sy + 1, 8, 2, hair);
  if (dir === 'up') rect(sx + 4, sy + 1, 8, 6, hair);
  else if (dir === 'down') { rect(sx + 6, sy + 4, 1, 2, '#222'); rect(sx + 9, sy + 4, 1, 2, '#222'); }
  else if (dir === 'left') { rect(sx + 5, sy + 4, 1, 2, '#222'); rect(sx + 10, sy + 1, 2, 5, hair); }
  else { rect(sx + 10, sy + 4, 1, 2, '#222'); rect(sx + 4, sy + 1, 2, 5, hair); }
}

function drawEntity(e: Entity, sx: number, sy: number) {
  if (e.kind === 'person') drawPerson(sx, sy, e.body!, e.hair!, e.dir!, 0);
  else if (e.kind === 'sign') {
    rect(sx + 7, sy + 8, 2, 7, '#6b4423');
    rect(sx + 2, sy + 2, 12, 7, '#a0703c');
    rect(sx + 4, sy + 4, 8, 1, '#6b4423');
    rect(sx + 4, sy + 6, 6, 1, '#6b4423');
  } else if (e.kind === 'chest') {
    rect(sx + 2, sy + 5, 12, 10, e.opened ? '#5a3a1a' : '#a0703c');
    rect(sx + 2, sy + 5, 12, 2, '#6b4423');
    rect(sx + 7, sy + 8, 2, 3, '#f4d03f');
  } else if (e.kind === 'boss') {
    const bob = Math.round(Math.sin(time * 2) * 1);
    rect(sx - 4, sy + 13, 24, 3, '#0004');
    rect(sx - 3, sy + 2 + bob, 22, 12, '#7a7a82');
    rect(sx + 1, sy - 4 + bob, 14, 8, '#9a9aa2');
    rect(sx + 4, sy - 1 + bob, 2, 2, '#ff8c1a');
    rect(sx + 10, sy - 1 + bob, 2, 2, '#ff8c1a');
  }
}

function drawWorld() {
  let px = player.x;
  let py = player.y;
  if (move) { px = move.fx + (move.tx - move.fx) * move.t; py = move.fy + (move.ty - move.fy) * move.t; }
  const camX = Math.round(clamp(px * TILE + 8 - VW / 2, 0, W * TILE - VW));
  const camY = Math.round(clamp(py * TILE + 8 - VH / 2, 0, H * TILE - VH));
  const x0 = Math.floor(camX / TILE);
  const y0 = Math.floor(camY / TILE);
  for (let y = y0; y <= y0 + VH / TILE + 1 && y < H; y++) {
    for (let x = x0; x <= x0 + VW / TILE + 1 && x < W; x++) {
      drawTile(map[y][x], x, y, x * TILE - camX, y * TILE - camY);
    }
  }
  // Draw people back-to-front so overlaps look right
  const things: Array<{ y: number; draw: () => void }> = entities.map((e) => ({
    y: e.y, draw: () => drawEntity(e, e.x * TILE - camX, e.y * TILE - camY),
  }));
  const frame = move ? (Math.floor(move.t * 2) % 2) + 1 : 0;
  things.push({ y: py, draw: () => drawPerson(Math.round(px * TILE - camX), Math.round(py * TILE - camY), '#2f6fd0', '#5a3a1a', player.dir, frame) });
  things.sort((a, b) => a.y - b.y).forEach((t) => t.draw());

  // Status box
  panel(4, 4, 112, 38);
  text(`Lv ${player.lvl}`, 10, 9, '#f4d03f');
  text(`${player.gold}g  P x${player.potions}`, 110, 9, '#fff', 'right');
  text('HP', 10, 20); bar(26, 22, 84, player.hp, player.maxHp, '#4cd964');
  text('MP', 10, 30); bar(26, 32, 84, player.mp, player.maxMp, '#4aa3ff');
}

function drawDialog() {
  if (!dialog) return;
  panel(6, VH - 58, VW - 12, 52);
  const line = dialog.lines[dialog.i].slice(0, Math.floor(dialog.shown));
  wrap(line, VW - 32).forEach((l, i) => text(l, 14, VH - 50 + i * 12));
  if (dialog.shown >= dialog.lines[dialog.i].length && Math.floor(time * 3) % 2) text('v', VW - 20, VH - 18, '#f4d03f');
}

function drawEnemy(kind: string, cx: number, cy: number, white: boolean) {
  const c = (col: string) => (white ? '#fff' : col);
  const t = time;
  if (kind === 'slime') {
    const sq = Math.sin(t * 4) * 2;
    rect(cx - 18 - sq, cy - 10 + sq, 36 + sq * 2, 22 - sq, c('#3ec46d'));
    rect(cx - 12, cy - 16 + sq, 24, 8, c('#3ec46d'));
    rect(cx - 8, cy - 4 + sq, 4, 5, c('#111'));
    rect(cx + 4, cy - 4 + sq, 4, 5, c('#111'));
    rect(cx - 10, cy - 12 + sq, 5, 3, c('#9ff0b8'));
  } else if (kind === 'bat') {
    const f = Math.sin(t * 12) * 6;
    const by = cy - 10 + Math.sin(t * 3) * 4;
    rect(cx - 30, by - 4 + f, 22, 6, c('#5b3a7a'));
    rect(cx + 8, by - 4 + f, 22, 6, c('#5b3a7a'));
    rect(cx - 9, by - 8, 18, 16, c('#3d2557'));
    rect(cx - 8, by - 13, 4, 6, c('#3d2557'));
    rect(cx + 4, by - 13, 4, 6, c('#3d2557'));
    rect(cx - 5, by - 3, 3, 3, c('#ff4040'));
    rect(cx + 2, by - 3, 3, 3, c('#ff4040'));
  } else if (kind === 'goblin') {
    rect(cx - 10, cy - 30, 20, 16, c('#6aa84f'));
    rect(cx - 16, cy - 26, 6, 4, c('#6aa84f'));
    rect(cx + 10, cy - 26, 6, 4, c('#6aa84f'));
    rect(cx - 6, cy - 24, 3, 3, c('#ffeb3b'));
    rect(cx + 3, cy - 24, 3, 3, c('#ffeb3b'));
    rect(cx - 12, cy - 14, 24, 20, c('#7b5230'));
    rect(cx - 10, cy + 6, 6, 10, c('#6aa84f'));
    rect(cx + 4, cy + 6, 6, 10, c('#6aa84f'));
    rect(cx + 14, cy - 22, 5, 26, c('#8b6a3e'));
    rect(cx + 12, cy - 26, 9, 8, c('#8b6a3e'));
  } else if (kind === 'wolf') {
    rect(cx - 24, cy - 10, 40, 18, c('#8a8f96'));
    rect(cx + 12, cy - 20, 18, 14, c('#9aa0a8'));
    rect(cx + 14, cy - 26, 4, 7, c('#9aa0a8'));
    rect(cx + 23, cy - 26, 4, 7, c('#9aa0a8'));
    rect(cx + 24, cy - 15, 3, 3, c('#ffcc00'));
    rect(cx + 26, cy - 10, 6, 4, c('#555'));
    rect(cx - 22, cy + 8, 5, 10, c('#7a7f86'));
    rect(cx - 8, cy + 8, 5, 10, c('#7a7f86'));
    rect(cx + 6, cy + 8, 5, 10, c('#7a7f86'));
    rect(cx - 32, cy - 14, 10, 5, c('#9aa0a8'));
  } else if (kind === 'warden') {
    const glow = 0.6 + Math.sin(t * 3) * 0.4;
    rect(cx - 34, cy - 20, 68, 44, c('#6e6e78'));
    rect(cx - 22, cy - 46, 44, 28, c('#8a8a94'));
    rect(cx - 48, cy - 16, 16, 34, c('#7a7a84'));
    rect(cx + 32, cy - 16, 16, 34, c('#7a7a84'));
    rect(cx - 26, cy + 24, 18, 14, c('#5e5e68'));
    rect(cx + 8, cy + 24, 18, 14, c('#5e5e68'));
    ctx.globalAlpha = white ? 1 : glow;
    rect(cx - 14, cy - 36, 8, 5, c('#ff8c1a'));
    rect(cx + 6, cy - 36, 8, 5, c('#ff8c1a'));
    rect(cx - 6, cy - 6, 12, 12, c('#ff8c1a'));
    ctx.globalAlpha = 1;
    rect(cx - 30, cy - 10, 10, 2, c('#55555e'));
    rect(cx + 18, cy + 4, 12, 2, c('#55555e'));
  }
}

function drawBattle() {
  const b = battle!;
  const boss = b.enemy.boss;
  const sky = ctx.createLinearGradient(0, 0, 0, VH);
  sky.addColorStop(0, boss ? '#2b1d2e' : '#6fb7e8');
  sky.addColorStop(0.6, boss ? '#4a3a3a' : '#bfe3c0');
  ctx.fillStyle = sky;
  ctx.fillRect(0, 0, VW, VH);
  rect(0, 120, VW, 50, boss ? '#5a4d48' : '#5aa04a');
  ctx.fillStyle = '#0003';
  ctx.beginPath();
  ctx.ellipse(160, 128, 56, 9, 0, 0, Math.PI * 2);
  ctx.fill();

  const sx = b.flash > 0 ? Math.round(Math.sin(time * 80) * 3) : 0;
  const slide = Math.round(b.intro * 200);
  if (b.hp > 0 || b.eShown > 0) drawEnemy(b.enemy.kind, 160 + sx + slide, 108, b.flash > 0.15);

  panel(6, 6, 150, 28);
  text(b.enemy.name, 12, 10, boss ? '#ff8c1a' : '#fff');
  bar(12, 23, 136, b.eShown, b.enemy.hp, '#e74c3c');

  // Bottom panels: player stats and menu / messages
  const shake = b.shake > 0 ? Math.round(Math.sin(time * 90) * 2) : 0;
  panel(6 + shake, 168, 112, 66);
  text(`Hero  Lv ${player.lvl}`, 12 + shake, 174, '#f4d03f');
  text(`HP ${b.pShown}/${player.maxHp}`, 12 + shake, 188);
  bar(12 + shake, 199, 98, b.pShown, player.maxHp, '#4cd964');
  text(`MP ${b.mpShown}/${player.maxMp}`, 12 + shake, 207);
  bar(12 + shake, 218, 98, b.mpShown, player.maxMp, '#4aa3ff');

  panel(122, 168, 192, 66);
  if (b.phase === 'msg') {
    wrap(b.msg, 172).forEach((l, i) => text(l, 130, 176 + i * 12));
    if (Math.floor(time * 3) % 2) text('v', 302, 220, '#f4d03f');
  } else {
    // keep display in sync once messages are done
    b.pShown = player.hp; b.mpShown = player.mp;
    MENU.forEach((m, i) => {
      const label = i === 2 ? `Potion x${player.potions}` : m;
      const mx = 140 + Math.floor(i / 2) * 88;
      const my = 182 + (i % 2) * 22;
      text(label, mx, my, i === b.menu ? '#f4d03f' : '#ddd');
      if (i === b.menu) text('>', mx - 10, my, '#f4d03f');
    });
  }
}

function drawCenter(title: string, sub: string, color: string) {
  rect(0, 0, VW, VH, '#000b');
  ctx.font = 'bold 20px ui-monospace, Menlo, Consolas, monospace';
  ctx.textAlign = 'center';
  ctx.textBaseline = 'top';
  ctx.fillStyle = '#000';
  ctx.fillText(title, VW / 2 + 2, 82);
  ctx.fillStyle = color;
  ctx.fillText(title, VW / 2, 80);
  wrap(sub, 260).forEach((l, i) => text(l, VW / 2, 120 + i * 13, '#fff', 'center'));
  if (Math.floor(time * 2) % 2) text('Press A / Space', VW / 2, 180, '#f4d03f', 'center');
}

function draw() {
  if (mode === 'battle' && battle) { drawBattle(); return; }
  drawWorld();
  if (mode === 'dialog') drawDialog();
  if (mode === 'title') drawCenter("The Warden's Valley", 'A tiny RPG. Explore, fight monsters, level up, and stop the Stone Warden.', '#f4d03f');
  if (mode === 'gameover') drawCenter('You fell...', "Don't give up! You'll wake up in the village.", '#e74c3c');
  if (mode === 'win') drawCenter('Victory!', 'The Stone Warden is defeated and the valley is safe.', '#4cd964');
}

// ---------- Game loop ----------
let last = performance.now();
function loop(now: number) {
  const dt = Math.min(0.05, (now - last) / 1000);
  last = now;
  update(dt);
  draw();
  requestAnimationFrame(loop);
}
requestAnimationFrame(loop);
