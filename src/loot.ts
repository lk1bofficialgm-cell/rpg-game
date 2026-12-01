// Loot: random gear with rarities, stats ("affixes") and a few legendary powers.

export type Slot = 'weapon' | 'helm' | 'armor' | 'gloves' | 'boots' | 'ring' | 'amulet';
export const SLOTS: Slot[] = ['weapon', 'helm', 'armor', 'gloves', 'boots', 'ring', 'amulet'];
export const SLOT_NAMES: Record<Slot, string> = {
  weapon: 'Weapon', helm: 'Helm', armor: 'Armor', gloves: 'Gloves', boots: 'Boots', ring: 'Ring', amulet: 'Amulet',
};
export const SLOT_ICON: Record<Slot, string> = {
  // painted item art (made in Higgsfield); used as HTML inside the bag, gear and shop cells
  ...(Object.fromEntries((['weapon', 'helm', 'armor', 'gloves', 'boots', 'ring', 'amulet'] as const).map((k) => [k, `<img class="iart" src="${import.meta.env.BASE_URL}ui/items/${k}.webp" alt="" draggable="false" />`])) as Record<Slot, string>),
};

/** 0 common · 1 magic · 2 rare · 3 legendary */
export type Rarity = 0 | 1 | 2 | 3;
export const RARITY = [
  { name: 'Common', color: '#d8d2c4', beam: null },
  { name: 'Magic', color: '#6fa8ff', beam: null },
  { name: 'Rare', color: '#ffd54a', beam: '#ffd54a' },
  { name: 'Legendary', color: '#ff8a1f', beam: '#ff8a1f' },
] as const;

export type Stat =
  | 'atk' | 'hp' | 'mp' | 'armor' | 'crit' | 'critDmg' | 'atkSpeed' | 'lifeOnHit' | 'move' | 'fire' | 'gold' | 'find';

export const STAT_TEXT: Record<Stat, (v: number) => string> = {
  atk: (v) => `+${v} Attack`,
  hp: (v) => `+${v} Health`,
  mp: (v) => `+${v} Magic`,
  armor: (v) => `+${v} Armor`,
  crit: (v) => `+${v}% Critical chance`,
  critDmg: (v) => `+${v}% Critical damage`,
  atkSpeed: (v) => `+${v}% Attack speed`,
  lifeOnHit: (v) => `+${v} Health per hit`,
  move: (v) => `+${v}% Move speed`,
  fire: (v) => `+${v}% Fireball damage`,
  gold: (v) => `+${v}% Gold found`,
  find: (v) => `+${v}% Better loot`,
};

export interface Item {
  id: string;
  slot: Slot;
  rarity: Rarity;
  name: string;
  ilvl: number;
  stats: Partial<Record<Stat, number>>;
  /** legendary power id */
  power?: string;
}

export const POWERS: Record<string, { name: string; slot: Slot; text: string }> = {
  emberfall: { name: 'Emberfall', slot: 'weapon', text: 'Hits have a 20% chance to burst into flame, burning nearby enemies.' },
  galeborn: { name: 'Galeborn Treads', slot: 'boots', text: 'Dodging costs no stamina.' },
  grovekeeper: { name: "Grovekeeper's Heart", slot: 'amulet', text: 'Each kill heals 4% of your Health.' },
  stoneskin: { name: 'Stoneskin Mantle', slot: 'armor', text: 'Blocking costs no stamina and the parry window is longer.' },
  whisperfang: { name: 'Whisperfang', slot: 'ring', text: 'Critical hits restore 4 Magic.' },
  cinderCrown: { name: 'Crown of Cinders', slot: 'helm', text: 'Fireballs explode twice as wide.' },
  ironGrip: { name: 'Ironroot Grips', slot: 'gloves', text: 'Your third combo hit spins twice as far.' },
};

// Which stats each slot can roll (main stat first)
const POOL: Record<Slot, Stat[]> = {
  weapon: ['atk', 'crit', 'critDmg', 'atkSpeed', 'lifeOnHit', 'fire'],
  helm: ['hp', 'armor', 'mp', 'crit', 'find'],
  armor: ['armor', 'hp', 'lifeOnHit', 'mp'],
  gloves: ['atkSpeed', 'crit', 'critDmg', 'atk', 'armor'],
  boots: ['move', 'armor', 'hp', 'gold'],
  ring: ['crit', 'critDmg', 'atk', 'mp', 'gold', 'find', 'lifeOnHit'],
  amulet: ['atk', 'hp', 'crit', 'critDmg', 'fire', 'find'],
};

// Roll size at item level 1; grows with item level
function roll(stat: Stat, ilvl: number, r: () => number): number {
  const g = 1 + (ilvl - 1) * 0.18;
  const lerp = (a: number, b: number) => a + (b - a) * r();
  switch (stat) {
    case 'atk': return Math.round(lerp(2, 5) * g);
    case 'hp': return Math.round(lerp(10, 22) * g);
    case 'mp': return Math.round(lerp(6, 14) * g);
    case 'armor': return Math.round(lerp(4, 10) * g);
    case 'crit': return Math.min(12, Math.round(lerp(2, 5) + ilvl * 0.15));
    case 'critDmg': return Math.round(lerp(10, 25) + ilvl * 0.8);
    case 'atkSpeed': return Math.min(20, Math.round(lerp(4, 9) + ilvl * 0.2));
    case 'lifeOnHit': return Math.round(lerp(1, 3) * g);
    case 'move': return Math.min(20, Math.round(lerp(5, 10) + ilvl * 0.2));
    case 'fire': return Math.round(lerp(10, 25) + ilvl * 1.2);
    case 'gold': return Math.round(lerp(10, 25) + ilvl);
    case 'find': return Math.round(lerp(5, 12) + ilvl * 0.5);
  }
}

const BASES: Record<Slot, string[]> = {
  weapon: ['Longsword', 'Broadsword', 'War Blade', 'Sabre', 'Runeblade'],
  helm: ['Helm', 'Great Helm', 'Visored Cap', 'Crested Helm'],
  armor: ['Hauberk', 'Plate Coat', 'Brigandine', 'Scale Vest'],
  gloves: ['Gauntlets', 'Grips', 'Bracers', 'Handwraps'],
  boots: ['Greaves', 'Sabatons', 'Treads', 'Riding Boots'],
  ring: ['Band', 'Signet', 'Loop', 'Ring'],
  amulet: ['Amulet', 'Pendant', 'Talisman', 'Charm'],
};
const PREFIX: Partial<Record<Stat, string>> = {
  atk: 'Vicious', hp: 'Stalwart', mp: 'Arcane', armor: 'Sturdy', crit: 'Keen', critDmg: 'Cruel',
  atkSpeed: 'Swift', lifeOnHit: 'Thirsting', move: 'Fleet', fire: 'Smoldering', gold: 'Gilded', find: 'Lucky',
};
const SUFFIX: Partial<Record<Stat, string>> = {
  atk: 'of Ruin', hp: 'of the Oak', mp: 'of Embers', armor: 'of the Bulwark', crit: 'of Precision', critDmg: 'of Slaughter',
  atkSpeed: 'of Haste', lifeOnHit: 'of the Leech', move: 'of the Wind', fire: 'of Cinders', gold: 'of Plenty', find: 'of Fortune',
};
const RARE_A = ['Grim', 'Storm', 'Dusk', 'Bone', 'Ash', 'Raven', 'Iron', 'Blood', 'Moon', 'Thorn'];
const RARE_B = ['Bite', 'Song', 'Ward', 'Fang', 'Veil', 'Crest', 'Mark', 'Coil', 'Shade', 'Spur'];

let nextId = Date.now() % 100000;

/** Make a random item. `find` (0-100+) and `minRarity` shift the odds. */
export function makeItem(ilvl: number, opts: { find?: number; minRarity?: Rarity; slot?: Slot; legendaryBonus?: number } = {}, r: () => number = Math.random): Item {
  const find = opts.find ?? 0;
  // Base weights: common 55, magic 32, rare 11, legendary 2 — "find" moves weight up the ladder.
  const w = [55 / (1 + find / 60), 32, 11 * (1 + find / 80), (2 + (opts.legendaryBonus ?? 0)) * (1 + find / 60)];
  let pick = r() * w.reduce((a, b) => a + b, 0);
  let rarity: Rarity = 0;
  for (let i = 0; i < 4; i++) { if (pick < w[i]) { rarity = i as Rarity; break; } pick -= w[i]; rarity = 3; }
  if (opts.minRarity !== undefined && rarity < opts.minRarity) rarity = opts.minRarity;

  let slot = opts.slot ?? SLOTS[Math.floor(r() * SLOTS.length)];
  let power: string | undefined;
  if (rarity === 3) {
    const ids = Object.keys(POWERS).filter((k) => !opts.slot || POWERS[k].slot === opts.slot);
    power = ids[Math.floor(r() * ids.length)];
    slot = POWERS[power].slot;
  }
  const pool = POOL[slot];
  const count = [1, 2, 3 + Math.floor(r() * 2), 4][rarity];
  const stats: Partial<Record<Stat, number>> = {};
  // Every item gets its slot's main stat; the rest are random and unique.
  const order = [pool[0], ...pool.slice(1).sort(() => r() - 0.5)];
  for (const s of order.slice(0, count)) stats[s] = roll(s, ilvl, r) * (rarity === 3 ? 1.25 : 1) | 0;
  // Weapons always carry real damage.
  if (slot === 'weapon') stats.atk = Math.max(stats.atk ?? 0, roll('atk', ilvl, r) + 2 + rarity * 2);

  const base = BASES[slot][Math.floor(r() * BASES[slot].length)];
  const keys = Object.keys(stats) as Stat[];
  let name = base;
  if (rarity === 1) {
    const a = keys[1] ?? keys[0];
    name = keys.length > 1 ? `${PREFIX[keys[0]]} ${base} ${SUFFIX[a]}` : `${PREFIX[keys[0]]} ${base}`;
  } else if (rarity === 2) {
    name = `${RARE_A[Math.floor(r() * RARE_A.length)]}${RARE_B[Math.floor(r() * RARE_B.length)].toLowerCase()} ${base}`;
  } else if (rarity === 3) {
    name = POWERS[power!].name;
  }
  return { id: `i${nextId++}`, slot, rarity, name, ilvl, stats, power };
}

export type Totals = Record<Stat, number> & { powers: Set<string> };

export function totals(gear: Partial<Record<Slot, Item>>): Totals {
  const t = { atk: 0, hp: 0, mp: 0, armor: 0, crit: 0, critDmg: 0, atkSpeed: 0, lifeOnHit: 0, move: 0, fire: 0, gold: 0, find: 0, powers: new Set<string>() } as Totals;
  for (const it of Object.values(gear)) {
    if (!it) continue;
    for (const [k, v] of Object.entries(it.stats)) t[k as Stat] += v ?? 0;
    if (it.power) t.powers.add(it.power);
  }
  return t;
}

/** A rough "how good is this" number, used for the green/red compare arrow. */
export function score(it: Item | undefined): number {
  if (!it) return 0;
  const W: Record<Stat, number> = { atk: 3, hp: 0.35, mp: 0.2, armor: 0.6, crit: 2.2, critDmg: 0.5, atkSpeed: 1.8, lifeOnHit: 2, move: 0.8, fire: 0.3, gold: 0.15, find: 0.3 };
  let s = 0;
  for (const [k, v] of Object.entries(it.stats)) s += (v ?? 0) * W[k as Stat];
  return s + (it.power ? 25 : 0);
}

export function salvageValue(it: Item) {
  return Math.round((4 + it.ilvl * 2) * [1, 2.5, 6, 15][it.rarity]);
}

export function isItem(x: unknown): x is Item {
  const o = x as Item;
  return !!o && typeof o === 'object' && typeof o.id === 'string' && SLOTS.includes(o.slot) && typeof o.name === 'string' && typeof o.stats === 'object';
}
