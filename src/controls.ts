// Keyboard controls: the action list, the default keys, the player's own keys (saved in localStorage),
// key names for key caps, and the "Controls" page in Settings where every action can be rebound.
// Mouse buttons are fixed: left click walks or attacks, the right button blocks, the middle button turns the camera.
// main.ts asks this module which action a key means (actionOf) and whether an action is held (isDown).

export type Action =
  | 'up' | 'down' | 'left' | 'right' | 'sprint'
  | 'attack' | 'block' | 'dodge' | 'lock'
  | 'skill1' | 'skill2' | 'skill3' | 'skill4'
  | 'potion' | 'interact' | 'bag' | 'map' | 'journal'
  | 'camLeft' | 'camRight';

/** What the rows say. `skill` rows take their name from the hero's class (see Names). */
interface ActionDef { id: Action; name: string; group: string; hold?: boolean; mouse?: 'l' | 'r' }
export const ACTION_DEFS: ActionDef[] = [
  { id: 'up', name: 'Walk forward', group: 'Move' },
  { id: 'down', name: 'Walk back', group: 'Move' },
  { id: 'left', name: 'Walk left', group: 'Move' },
  { id: 'right', name: 'Walk right', group: 'Move' },
  { id: 'sprint', name: 'Sprint', group: 'Move', hold: true },
  { id: 'attack', name: 'Attack', group: 'Fight', mouse: 'l' },
  { id: 'block', name: 'Block', group: 'Fight', hold: true, mouse: 'r' },
  { id: 'dodge', name: 'Dodge', group: 'Fight' },
  { id: 'lock', name: 'Lock on to a foe', group: 'Fight' },
  { id: 'skill1', name: 'Skill 1', group: 'Skills' },
  { id: 'skill2', name: 'Skill 2', group: 'Skills' },
  { id: 'skill3', name: 'Skill 3', group: 'Skills' },
  { id: 'skill4', name: 'Skill 4', group: 'Skills' },
  { id: 'potion', name: 'Drink a potion', group: 'Items and world' },
  { id: 'interact', name: 'Talk, open, enter', group: 'Items and world' },
  { id: 'bag', name: 'Bag and gear', group: 'Items and world' },
  { id: 'map', name: 'Map', group: 'Items and world' },
  { id: 'journal', name: 'Journal', group: 'Items and world' },
  { id: 'camLeft', name: 'Turn camera left', group: 'Camera', hold: true },
  { id: 'camRight', name: 'Turn camera right', group: 'Camera', hold: true },
];
const IDS = ACTION_DEFS.map((d) => d.id);
/** At most this many keys per action. */
export const MAX_KEYS = 3;

export const DEFAULT_KEYS: Record<Action, string[]> = {
  up: ['KeyW', 'ArrowUp'], down: ['KeyS', 'ArrowDown'], left: ['KeyA', 'ArrowLeft'], right: ['KeyD', 'ArrowRight'],
  sprint: ['ShiftLeft', 'ShiftRight'],
  attack: ['KeyZ'], block: ['KeyX'], dodge: ['Space', 'KeyC'], lock: ['KeyT'],
  skill1: ['Digit1'], skill2: ['Digit2'], skill3: ['Digit3'], skill4: ['Digit4'],
  potion: ['KeyQ', 'KeyV'], interact: ['KeyE', 'KeyF'], bag: ['KeyB', 'KeyI', 'Tab'], map: ['KeyM'], journal: ['KeyJ'],
  camLeft: ['Comma'], camRight: ['Period'],
};
/** Old keys that keep working without being shown, as long as the player has not given that key to something else. */
const LEGACY: Record<string, Action> = { KeyK: 'dodge', KeyL: 'skill1', KeyR: 'potion', Enter: 'interact', Numpad1: 'skill1', Numpad2: 'skill2', Numpad3: 'skill3', Numpad4: 'skill4' };
/** Keys that can never be bound: Esc always opens the menu and cancels. */
const RESERVED = new Set(['Escape', 'MetaLeft', 'MetaRight', 'ContextMenu', 'F5', 'F11', 'F12']);

const STORE = 'embervale.controls.v1';
const copy = (m: Record<Action, string[]>) => Object.fromEntries(IDS.map((a) => [a, [...m[a]]])) as Record<Action, string[]>;
let binds: Record<Action, string[]> = load();
const listeners: Array<() => void> = [];

function load(): Record<Action, string[]> {
  const m = copy(DEFAULT_KEYS);
  try {
    const raw = JSON.parse(localStorage.getItem(STORE) ?? 'null') as Record<string, unknown> | null;
    if (raw && typeof raw === 'object') {
      for (const a of IDS) {
        const v = raw[a];
        if (Array.isArray(v)) m[a] = v.filter((k): k is string => typeof k === 'string' && !RESERVED.has(k)).slice(0, MAX_KEYS);
      }
    }
  } catch { /* no storage or a broken save: the defaults */ }
  return m;
}
function store() {
  try { localStorage.setItem(STORE, JSON.stringify(binds)); } catch { /* private window: works until reload */ }
  for (const f of listeners) f();
}
/** Called after any change of keys (to repaint the key caps). */
export function onKeysChanged(f: () => void) { listeners.push(f); }

export const keysOf = (a: Action): readonly string[] => binds[a];
export function isDown(a: Action, held: ReadonlySet<string>): boolean {
  for (const k of binds[a]) if (held.has(k)) return true;
  return false;
}
/** The action a key press means, or null. */
export function actionOf(code: string): Action | null {
  for (const a of IDS) if (binds[a].includes(code)) return a;
  const old = LEGACY[code];
  return old ?? null;
}
const ownerOf = (code: string): Action | null => IDS.find((a) => binds[a].includes(code)) ?? null;

/** Give `code` to action `a` at position `i` (i >= current count adds it). Returns the action that lost the key, if any. */
export function bindKey(a: Action, i: number, code: string): Action | null {
  if (RESERVED.has(code)) return null;
  const prev = ownerOf(code);
  if (prev && prev !== a) binds[prev] = binds[prev].filter((k) => k !== code);
  const list = binds[a].filter((k, j) => k !== code || j === i);
  if (i < list.length) list[i] = code; else if (list.length < MAX_KEYS) list.push(code);
  binds[a] = [...new Set(list)];
  store();
  return prev && prev !== a ? prev : null;
}
export function unbindKey(a: Action, i: number) { binds[a] = binds[a].filter((_, j) => j !== i); store(); }
export function resetKeys() { binds = copy(DEFAULT_KEYS); store(); }

// ---------------------------------------------------------------------------------------------------
// Key names
// ---------------------------------------------------------------------------------------------------
const NAMES: Record<string, string> = {
  Space: 'Space', Enter: 'Enter', Tab: 'Tab', Backspace: 'Bksp', CapsLock: 'Caps', Backquote: '`', Minus: '-', Equal: '=',
  BracketLeft: '[', BracketRight: ']', Backslash: '\\', Semicolon: ';', Quote: "'", Comma: ',', Period: '.', Slash: '/',
  ShiftLeft: 'Shift', ShiftRight: 'R Shift', ControlLeft: 'Ctrl', ControlRight: 'R Ctrl', AltLeft: 'Alt', AltRight: 'R Alt',
  ArrowUp: '↑', ArrowDown: '↓', ArrowLeft: '←', ArrowRight: '→', Insert: 'Ins', Delete: 'Del', Home: 'Home', End: 'End', PageUp: 'PgUp', PageDown: 'PgDn',
  NumpadAdd: 'Num +', NumpadSubtract: 'Num -', NumpadMultiply: 'Num *', NumpadDivide: 'Num /', NumpadDecimal: 'Num .', NumpadEnter: 'Num Ent',
};
/** "KeyZ" → "Z", "Digit1" → "1", "Space" → "Space". */
export function keyName(code: string): string {
  if (/^Key[A-Z]$/.test(code)) return code.slice(3);
  if (/^Digit\d$/.test(code)) return code.slice(5);
  if (/^Numpad\d$/.test(code)) return `Num ${code.slice(6)}`;
  return NAMES[code] ?? code.replace(/(Left|Right)$/, '');
}
/** A name short enough for the cap stamped on an action-bar slot. */
export function keyShort(code: string): string {
  const n = keyName(code);
  return ({ Space: 'Spc', Shift: 'Shft', Enter: 'Ent', 'R Shift': 'RSh', 'R Ctrl': 'RCt', 'R Alt': 'RAl' } as Record<string, string>)[n] ?? n.replace('Num ', 'N');
}
/** The first key of an action ("" when it has none). */
export const firstKey = (a: Action) => (binds[a][0] ? keyName(binds[a][0]) : '');
/** Key caps for an action: `<kbd>Z</kbd>`, or the first `n` keys joined by "or". */
export function caps(a: Action, n = 1): string {
  const ks = binds[a].slice(0, n);
  return ks.length ? ks.map((k) => `<kbd>${esc(keyName(k))}</kbd>`).join(' ') : '<span class="unbound">no key</span>';
}
const esc = (s: string) => s.replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]!));
/** A small pixel mouse with the left or right button filled (or the middle, for the camera). */
export const mouseCap = (b: 'l' | 'r' | 'm') => `<i class="mcap ${b}" role="img" aria-label="${b === 'l' ? 'Left' : b === 'r' ? 'Right' : 'Middle'} mouse button"></i>`;

// ---------------------------------------------------------------------------------------------------
// The lists: read-only (how to play) and the rebinding page (Settings)
// ---------------------------------------------------------------------------------------------------
/** Skill names of the hero being played, keyed by the old action-bar slot names. */
export interface Names { attack: string; block: string; roll: string; fire: string; whirl: string; cry: string; charge: string; attackText?: string; blockText?: string }
const label = (d: ActionDef, N: Names) => ({
  attack: N.attack, block: `${N.block} (hold)`, dodge: N.roll, skill1: `1 · ${N.fire}`, skill2: `2 · ${N.whirl}`, skill3: `3 · ${N.cry}`, skill4: `4 · ${N.charge}`,
} as Partial<Record<Action, string>>)[d.id] ?? d.name;

/** The compact list for "How to play" on a computer. */
export function controlsListHTML(N: Names): string {
  const k = (a: Action, n = 2) => caps(a, n);
  const rows: [string, string][] = [
    [`${mouseCap('l')} Click`, 'Walk there, or attack the enemy you click. Hold to keep going. Shift + click attacks where you point.'],
    [`${mouseCap('r')} Hold`, `${N.block}. ${N.blockText ?? 'Raise it just before a hit to parry.'}`],
    [`${caps('up')} ${caps('left')} ${caps('down')} ${caps('right')}`, `Walk (or the arrow keys). Hold ${caps('sprint')} to sprint.`],
    [k('attack'), `${N.attack}. ${N.attackText ?? ''} Hold to keep swinging.`],
    [`${k('block')} hold`, `${N.block}`],
    [k('dodge'), N.roll],
    [`${caps('skill1')} ${caps('skill2')} ${caps('skill3')} ${caps('skill4')}`, `${N.fire}, ${N.whirl}, ${N.cry}, ${N.charge}`],
    [k('potion'), 'Drink a potion'],
    [k('interact'), 'Talk, open, enter'],
    [k('bag', 3), 'Bag and gear'],
    [`${caps('map')} ${caps('journal')}`, 'Map, journal'],
    [`${mouseCap('m')} ${caps('camLeft')} ${caps('camRight')}`, 'Turn the camera (drag with the middle button). The wheel zooms.'],
    ['<kbd>Esc</kbd>', 'Menu'],
  ];
  return `<dl class="keys">${rows.map(([a, b]) => `<div><dt>${a}</dt><dd>${b}</dd></div>`).join('')}</dl>
    <p class="hint">Change any key in Settings › Controls.</p>`;
}

let listening: { a: Action; i: number; el: HTMLElement } | null = null;
/** True while the Controls page waits for a key (main.ts then ignores key presses). */
export const isListening = () => !!listening;

/** The Controls page in Settings: every action, its keys as buttons. Click one, then press the new key. */
export function controlsEditorHTML(N: Names): string {
  let group = '';
  const rows = ACTION_DEFS.map((d) => {
    const head = d.group !== group ? `<div class="ctl-group">${(group = d.group)}</div>` : '';
    const ks = binds[d.id];
    const chips = ks.map((k, i) => `<button class="ctl-key" data-ca="${d.id}" data-ci="${i}" aria-label="${esc(label(d, N))}: ${esc(keyName(k))}. Press to change">${esc(keyName(k))}</button>`).join('');
    const add = ks.length < MAX_KEYS ? `<button class="ctl-key add" data-ca="${d.id}" data-ci="${ks.length}" aria-label="Add a key for ${esc(label(d, N))}">+</button>` : '';
    const mouse = d.mouse ? `<span class="ctl-mouse" title="Fixed">${mouseCap(d.mouse)}</span>` : '';
    return `${head}<div class="ctl-row" data-row="${d.id}"><span class="ctl-name">${esc(label(d, N))}</span><span class="ctl-keys">${mouse}${chips}${add}</span></div>`;
  }).join('');
  return `<div class="ctl" id="ctl">
    <p class="hint">Click a key, then press the new one. <kbd>Del</kbd> clears it, <kbd>Esc</kbd> cancels. Mouse buttons stay fixed: ${mouseCap('l')} walk and attack, ${mouseCap('r')} block, ${mouseCap('m')} turn the camera.</p>
    ${rows}
    <div class="ctl-foot"><span id="ctl-note" class="hint" aria-live="polite"></span><button id="ctl-reset" class="rbtn">Reset to defaults</button></div>
  </div>`;
}

/** Wire the Controls page. `rerender` rebuilds the page (the menu is redrawn from templates). */
export function wireControlsEditor(root: HTMLElement, rerender: (note?: string) => void) {
  const note = root.querySelector<HTMLElement>('#ctl-note');
  const stop = () => {
    if (!listening) return;
    listening.el.classList.remove('wait');
    listening.el.textContent = listening.el.dataset.was ?? '';
    listening = null;
    removeEventListener('keydown', onKey, true);
    removeEventListener('pointerdown', onAway, true);
  };
  const onAway = (e: PointerEvent) => { if (listening && e.target !== listening.el) stop(); };
  const onKey = (e: KeyboardEvent) => {
    if (!listening) return;
    e.preventDefault(); e.stopImmediatePropagation();
    const { a, i } = listening;
    if (e.code === 'Escape') { stop(); rerender(); return; }
    if (e.code === 'Delete' || e.code === 'Backspace') { stop(); if (i < binds[a].length) unbindKey(a, i); rerender(); return; }
    if (RESERVED.has(e.code) || !e.code) return;
    stop();
    const lost = bindKey(a, i, e.code);
    const def = (x: Action) => ACTION_DEFS.find((d) => d.id === x)!.name;
    rerender(lost ? `${keyName(e.code)} moved from ${def(lost)} to ${def(a)}.` : `${def(a)}: ${keyName(e.code)}`);
  };
  cancelListening();
  activeKey = onKey; activeAway = onAway;
  root.querySelectorAll<HTMLButtonElement>('.ctl-key').forEach((b) => {
    b.onclick = (ev) => {
      ev.stopPropagation();
      if (listening?.el === b) { stop(); return; }
      stop();
      listening = { a: b.dataset.ca as Action, i: Number(b.dataset.ci), el: b };
      b.classList.add('wait');
      b.dataset.was = b.textContent ?? '';
      b.textContent = 'Press a key';
      if (note) note.textContent = '';
      addEventListener('keydown', onKey, true);
      addEventListener('pointerdown', onAway, true);
    };
  });
  const reset = root.querySelector<HTMLButtonElement>('#ctl-reset');
  if (reset) reset.onclick = () => { stop(); resetKeys(); rerender('All keys are back to the defaults.'); };
  return stop;
}
/** Leave the "press a key" state (the menu closed or changed page). */
export function cancelListening() {
  if (!listening) return;
  listening = null;
  if (activeKey) removeEventListener('keydown', activeKey, true);
  if (activeAway) removeEventListener('pointerdown', activeAway, true);
}
let activeKey: ((e: KeyboardEvent) => void) | null = null;
let activeAway: ((e: PointerEvent) => void) | null = null;
