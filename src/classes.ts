// Hero classes: who you can be, what each one carries, and the numbers behind every skill.
// Pure data (no three.js): the picker, the HUD, the save and the skill code (heroskills.ts) all read from here.
//
// The action bar keeps its seven inputs for every class; each class fills them with its own skills:
//   attack (J / click)   block (Q hold)   roll (Space)   fire (F)   whirl (2)   cry (3)   charge (4)

export type HeroClass = 'warrior' | 'mage' | 'reaper';
export const CLASS_IDS: HeroClass[] = ['warrior', 'mage', 'reaper'];
/** The action-bar inputs. The names are the old warrior ones because the HUD markup (data-act) uses them. */
export type SlotId = 'attack' | 'block' | 'roll' | 'fire' | 'whirl' | 'cry' | 'charge';
export const SLOT_IDS: SlotId[] = ['attack', 'block', 'roll', 'fire', 'whirl', 'cry', 'charge'];
/** The slots that have a cooldown and a cost shown on the bar. */
export const CD_SLOTS: SlotId[] = ['fire', 'whirl', 'cry', 'charge'];

export interface SkillDef {
  name: string;
  /** glyph name in icons.ts */
  icon: string;
  /** magic cost */
  mp: number;
  /** stamina cost */
  st: number;
  /** cooldown in seconds */
  cd: number;
  /** damage as a multiple of your attack value (per hit); 0 = no damage */
  dmg: number;
  /** one short line for tooltips and the picker */
  text: string;
}

export interface ClassDef {
  id: HeroClass;
  /** class name on the picker and in the menu */
  name: string;
  /** what the hero is called in the lobby: "The ..." */
  hero: string;
  /** one-line pitch */
  pitch: string;
  /** rigged model in public/models/ai/ (without .glb) */
  model: string;
  height: number;
  /** what he or she holds: the warrior shows the equipped weapon and a shield; the others always carry their own tool */
  weapon: 'equipped' | 'staff' | 'scythe';
  shield: boolean;
  twoHand: boolean;
  /** starting numbers and what a level adds */
  hp: number; mp: number; atk: number;
  hpLvl: number; mpLvl: number; atkLvl: number;
  /** magic regained per second */
  mpRegen: number;
  /** how far a basic attack reaches (click-to-attack walks this close) */
  reach: number;
  /** share of a hit that still gets through a held block */
  blockLeak: number;
  /** effect colours: main, hot core, dark, pale edge */
  pal: { main: string; hot: string; dark: string; pale: string };
  /** which painted parts of the model glow stronger with better armour */
  accent: 'none' | 'ember' | 'teal';
  /** armour tier names (no armour / common, magic, rare, legendary) */
  tiers: { name: string; note: string }[];
  skills: Record<SlotId, SkillDef>;
}

const sk = (name: string, icon: string, mp: number, st: number, cd: number, dmg: number, text: string): SkillDef => ({ name, icon, mp, st, cd, dmg, text });

export const CLASSES: Record<HeroClass, ClassDef> = {
  warrior: {
    id: 'warrior', name: 'Rust Knight', hero: 'Rust Knight', pitch: 'Sword and shield. Stands in the middle of it and does not move.',
    model: 'herox', height: 2.45, weapon: 'equipped', shield: true, twoHand: false,
    hp: 100, mp: 50, atk: 12, hpLvl: 18, mpLvl: 8, atkLvl: 3, mpRegen: 1.6, reach: 2.1, blockLeak: 0.15,
    pal: { main: '#b9b2a6', hot: '#ff8a2a', dark: '#3a2a20', pale: '#f1e7d0' },
    accent: 'none',
    tiers: [], // the warrior's names live with his painted armour (herotiers.ts)
    skills: {
      attack: sk('Sword Combo', 'attack', 0, 0, 0, 1, 'Three cuts. The third is a rising finisher that hits all around.'),
      block: sk('Shield', 'block', 0, 0, 0, 0, 'Hold to block. Raise it just before a hit to parry.'),
      roll: sk('Roll', 'roll', 0, 22, 0, 0, 'Roll through a blow.'),
      fire: sk('Ground Slam', 'slam', 14, 0, 4.5, 2.4, 'Leap and crack the ground. Staggers everything near.'),
      whirl: sk('Whirl', 'whirl', 15, 0, 3.5, 0.85, 'A steel cyclone: three hits to everything around you.'),
      cry: sk('War Cry', 'cry', 0, 0, 18, 0, 'A shock ring staggers the pack. +30% damage and armor for 8s.'),
      charge: sk('Charge', 'charge', 10, 0, 6, 1.5, 'Run them down, then a shield bash that throws them back.'),
    },
  },
  mage: {
    id: 'mage', name: 'Ash Mage', hero: 'Ash Mage', pitch: 'Burns from a distance with cinder and soot. Thin skin, deep well.',
    model: 'herom', height: 2.45, weapon: 'staff', shield: false, twoHand: false,
    hp: 80, mp: 90, atk: 12, hpLvl: 14, mpLvl: 12, atkLvl: 3, mpRegen: 3.2, reach: 12, blockLeak: 0.2,
    pal: { main: '#ff7a1a', hot: '#ffd08a', dark: '#2a1c16', pale: '#ffb45c' },
    accent: 'ember',
    tiers: [
      { name: 'Ash-Marked Wanderer', note: 'A scorched coat and a borrowed staff · Find better armor to wake the runes' },
      { name: 'Cinder-Sworn', note: 'Magic armor · The stitched runes begin to smoulder' },
      { name: 'Pyre-Keeper', note: 'Rare armor · The runes burn steadily' },
      { name: 'Ember-Crowned', note: 'Legendary armor · The coat is lit from within' },
    ],
    skills: {
      attack: sk('Cinder Bolt', 'cinder', 0, 0, 0, 0.8, 'Throws a cinder at your target. Every third one bursts.'),
      block: sk('Ash Ward', 'ward', 0, 0, 0, 0, 'Hold for a wall of ash on every side. It eats stamina fast.'),
      roll: sk('Ember Step', 'blink', 0, 24, 0, 0.4, 'Blink a short way and leave the path burning.'),
      fire: sk('Pyre', 'pyre', 26, 0, 9, 3.2, 'After a short tell, a pillar of fire at the target.'),
      whirl: sk('Ash Nova', 'nova', 18, 0, 6, 1.4, 'A burst around you that throws enemies back and burns them.'),
      cry: sk('Kindle', 'kindle', 0, 0, 20, 0, 'For 8s you cast faster and every kill gives magic back.'),
      charge: sk('Cinder Lance', 'lance', 20, 0, 7, 2.5, 'A line of fire that goes through everything.'),
    },
  },
  reaper: {
    id: 'reaper', name: 'Gravewarden', hero: 'Gravewarden', pitch: 'A long scythe and a cold lantern. Slow, wide, and fed by the dead.',
    model: 'heror', height: 2.4, weapon: 'scythe', shield: false, twoHand: true,
    hp: 95, mp: 60, atk: 12, hpLvl: 17, mpLvl: 9, atkLvl: 3, mpRegen: 1.9, reach: 2.9, blockLeak: 0.25,
    pal: { main: '#7fd6c8', hot: '#d8fff6', dark: '#16282a', pale: '#a9efe2' },
    accent: 'teal',
    tiers: [
      { name: 'Grave-Road Warden', note: 'Rusted greaves and a hooded mantle · Find better armor to feed the lantern' },
      { name: 'Lantern-Bound', note: 'Magic armor · The lantern takes a pale flame' },
      { name: 'Pale Reaper', note: 'Rare armor · The cold light spreads along the stitching' },
      { name: 'Tide of Graves', note: 'Legendary armor · She walks in her own cold light' },
    ],
    skills: {
      attack: sk('Scythe Sweeps', 'sweep', 0, 0, 0, 1, 'Slow, wide cuts that hit everything in a great arc.'),
      block: sk('Guard', 'block', 0, 0, 0, 0, 'Hold to block with the shaft. Raise it just before a hit to parry.'),
      roll: sk('Sidestep', 'sidestep', 0, 16, 0, 0, 'A fast step out of the way.'),
      fire: sk('Reap Spin', 'reap', 16, 0, 5, 1.9, 'A full circle of the blade. Heals a little for each enemy cut.'),
      whirl: sk('Hook', 'hook', 12, 0, 7, 0.7, 'Drags every enemy in front of you to your feet.'),
      cry: sk('Grave Lantern', 'lantern', 0, 0, 22, 0.3, 'For 9s a cold light drains what stands near. Kills heal you.'),
      charge: sk('Leap Cleave', 'cleave', 18, 0, 8, 2.4, 'Jump to a spot and cleave the ground there.'),
    },
  },
};

export const isClass = (v: unknown): v is HeroClass => v === 'warrior' || v === 'mage' || v === 'reaper';
/** ?class=warrior|mage|reaper forces a class (for testing). */
export function classFromQuery(): HeroClass | null {
  const q = new URLSearchParams(location.search).get('class');
  return isClass(q) ? q : null;
}
/** The class stored in a save. Saves from before classes existed are warriors. */
export const classOfSave = (s: Record<string, unknown> | null | undefined): HeroClass => (s && isClass(s.cls) ? s.cls : 'warrior');
