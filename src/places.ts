// Dungeons (closed, torch-lit levels) and the secret places in the open world.
import * as THREE from 'three';
import { GRIM } from './world';

export interface Level {
  walkable(x: number, z: number): boolean;
  groundY(x: number, z: number): number;
  collide(p: { x: number; z: number }, r: number): void;
}

export const TILE = 4;

/** Push circle p (radius r) out of an axis-aligned box. */
export function pushBox(p: { x: number; z: number }, r: number, x0: number, x1: number, z0: number, z1: number) {
  const qx = Math.max(x0, Math.min(p.x, x1)), qz = Math.max(z0, Math.min(p.z, z1));
  const dx = p.x - qx, dz = p.z - qz, d = Math.hypot(dx, dz);
  if (d >= r) return;
  if (d > 0.0001) { p.x = qx + (dx / d) * r; p.z = qz + (dz / d) * r; return; }
  const opts: Array<[number, number, number]> = [[p.x - x0, -1, 0], [x1 - p.x, 1, 0], [p.z - z0, 0, -1], [z1 - p.z, 0, 1]];
  opts.sort((a, b) => a[0] - b[0]);
  const [, sx, sz] = opts[0];
  if (sx) p.x = sx < 0 ? x0 - r : x1 + r;
  if (sz) p.z = sz < 0 ? z0 - r : z1 + r;
}

// ---------------------------------------------------------------------
// Dungeon maps
//   #  wall          .  floor           S  exit portal (start)
//   D  locked door   K  key             C  chest
//   X  cracked wall (secret! hit it)    ^  spike trap
//   e  monster       B  mini-boss       R  reward (Ember Shard)
// ---------------------------------------------------------------------
export interface DungeonDef {
  id: string; name: string; map: string[]; entrance: [number, number]; secret?: boolean;
  wall: string; floor: string; fog: string; torch: string; moss: string;
  types: string[]; mini: string; reward: 'shard' | 'sword' | 'stairs';
  /** Endless Depths floor number (only set on generated floors) */
  depth?: number;
}

// ---------------------------------------------------------------------
// The Endless Depths: a new random floor every time you go down
// ---------------------------------------------------------------------
const DEPTH_LOOKS = [
  { wall: '#4d4a5c', floor: '#55525e', fog: '#06050c', torch: '#b06bff', moss: '#5a3f8a' },
  { wall: '#5e4a3e', floor: '#4f443b', fog: '#0c0604', torch: '#ff7a2a', moss: '#a3461c' },
  { wall: '#3f5a5a', floor: '#45564f', fog: '#030a0a', torch: '#5fe0c8', moss: '#2f7a66' },
  { wall: '#5a3e46', floor: '#4e3f44', fog: '#0a0305', torch: '#ff4a6a', moss: '#8a2f44' },
];
const DEPTH_MONSTERS = [
  ['slime', 'wolf', 'spider'], ['skeleton', 'caveSlime', 'spider'], ['goblin', 'wolf', 'skeleton'], ['spider', 'skeleton', 'goblin'],
];
const DEPTH_BOSSES = ['boneKnight', 'sentinel', 'guardian'];

/** Rooms joined by corridors. Room 1 holds the way out (S); the last room holds the floor boss (B) and the way down (R). */
export function makeDepthsDef(floor: number, seedBase = Date.now()): DungeonDef {
  let seed = (seedBase + floor * 7919) % 2147483647 || 1;
  const rnd = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; };
  const ri = (a: number, b: number) => a + Math.floor(rnd() * (b - a + 1));
  const W = 26, H = 30;
  const g: string[][] = Array.from({ length: H }, () => Array(W).fill('#'));
  type Room = { c: number; r: number; w: number; h: number };
  const rooms: Room[] = [];
  const want = Math.min(8, 5 + Math.floor(floor / 3));
  for (let tries = 0; tries < 300 && rooms.length < want; tries++) {
    const w = ri(4, 7), h = ri(3, 6);
    const c = ri(1, W - w - 2), r = ri(1, H - h - 2);
    if (rooms.some((o) => c < o.c + o.w + 2 && c + w + 2 > o.c && r < o.r + o.h + 2 && r + h + 2 > o.r)) continue;
    rooms.push({ c, r, w, h });
  }
  // Order rooms into a path from bottom to top so the walk is a journey.
  rooms.sort((a, b) => b.r + b.h / 2 - (a.r + a.h / 2));
  for (const o of rooms) for (let r = o.r; r < o.r + o.h; r++) for (let c = o.c; c < o.c + o.w; c++) g[r][c] = '.';
  const mid = (o: Room): [number, number] => [o.c + Math.floor(o.w / 2), o.r + Math.floor(o.h / 2)];
  for (let i = 1; i < rooms.length; i++) {
    let [c0, r0] = mid(rooms[i - 1]);
    const [c1, r1] = mid(rooms[i]);
    const horizFirst = rnd() < 0.5;
    const stepC = () => { while (c0 !== c1) { c0 += Math.sign(c1 - c0); if (g[r0][c0] === '#') g[r0][c0] = '.'; } };
    const stepR = () => { while (r0 !== r1) { r0 += Math.sign(r1 - r0); if (g[r0][c0] === '#') g[r0][c0] = '.'; } };
    if (horizFirst) { stepC(); stepR(); } else { stepR(); stepC(); }
  }
  const put = (o: Room, ch: string, avoidCenter = false) => {
    for (let k = 0; k < 40; k++) {
      const c = ri(o.c, o.c + o.w - 1), r = ri(o.r, o.r + o.h - 1);
      if (g[r][c] !== '.') continue;
      if (avoidCenter) { const [mc, mr] = mid(o); if (Math.abs(c - mc) + Math.abs(r - mr) < 2) continue; }
      g[r][c] = ch;
      return;
    }
  };
  const first = rooms[0], last = rooms[rooms.length - 1];
  { const [c, r] = mid(first); g[r][c] = 'S'; }
  { const [c, r] = mid(last); g[r][c] = 'R'; g[Math.max(last.r, r - 1)][c] = g[Math.max(last.r, r - 1)][c] === '.' ? 'B' : g[Math.max(last.r, r - 1)][c]; }
  if (!g.some((row) => row.includes('B'))) put(last, 'B');
  const monsters = Math.min(4, 2 + Math.floor(floor / 3));
  for (const o of rooms.slice(1, -1)) {
    for (let k = 0; k < monsters; k++) put(o, 'e', true);
    if (rnd() < 0.3) put(o, 'C', true);
    if (floor >= 2 && rnd() < 0.4) put(o, '^', true);
  }
  const look = DEPTH_LOOKS[(floor - 1) % DEPTH_LOOKS.length];
  return {
    id: `depths-${floor}-${seedBase}`, name: `The Endless Depths · Floor ${floor}`, entrance: [0, 0], ...look,
    types: DEPTH_MONSTERS[(floor - 1) % DEPTH_MONSTERS.length], mini: DEPTH_BOSSES[(floor - 1) % DEPTH_BOSSES.length],
    reward: 'stairs', depth: floor, map: g.map((row) => row.join('')),
  };
}

export const DUNGEONS: DungeonDef[] = [
  {
    id: 'crypt', name: 'The Mossy Crypt', entrance: [-58, 50], wall: '#56604f', floor: '#5f5c52', fog: '#05080a', torch: '#ffb35c', moss: '#4f7a3a',
    types: ['skeleton', 'ghoul', 'caveSlime', 'spider'], mini: 'boneKnight', reward: 'shard',
    map: [
      '######################',
      '#######.....##########',
      '#######..B..##########',
      '#######.....##########',
      '#######..R..##########',
      '#######.....##########',
      '#########D############',
      '#...#.........#....###',
      '#.K.X....^....X..C.###',
      '#...#..e...e..#....###',
      '#####....^....########',
      '#########.############',
      '###....e..e.....#....#',
      '###.K.......^^..D..C.#',
      '###.....e.......#....#',
      '#########.############',
      '#######.....##########',
      '#######..S..##########',
      '#######.....##########',
      '######################',
    ],
  },
  {
    id: 'mines', name: 'The Ember Mines', entrance: [62, -30], wall: '#5e4a3e', floor: '#4f443b', fog: '#0c0604', torch: '#ff7a2a', moss: '#a3461c',
    types: ['skeleton', 'imp', 'goblin', 'spider'], mini: 'sentinel', reward: 'shard',
    map: [
      '########################',
      '#.....#########.......##',
      '#..C..#########...B...##',
      '#.....D.......D.......##',
      '#.....#...e...#...R...##',
      '#######.......#.......##',
      '##########.#############',
      '##........^^^........###',
      '##.e......^^^......e.###',
      '##........^^^........###',
      '######.#######.####X####',
      '######.#######.####.####',
      '####.....###.....##.K.##',
      '####..K..###..e..##.C.##',
      '####.....###.....#######',
      '######.#######.#########',
      '######.........#########',
      '##########.#############',
      '########.....###########',
      '########..S..###########',
      '########.....###########',
      '########################',
    ],
  },
  {
    id: 'vault', name: 'The Forgotten Vault', entrance: [-70, -36], secret: true, wall: '#45455f', floor: '#4a4a62', fog: '#05051a', torch: '#7a8cff', moss: '#6a4fa3',
    types: ['skeleton', 'ghoul', 'imp', 'caveSlime'], mini: 'guardian', reward: 'sword',
    map: [
      '##################',
      '#######....#######',
      '#######.RB.#######',
      '#######....#######',
      '#########D########',
      '##.e...#....#...C#',
      '##.K...X.^^.X..e.#',
      '##.....#....#....#',
      '#########.########',
      '######.......#####',
      '######.^.e.^.#####',
      '######.......#####',
      '#########.########',
      '#######..S..######',
      '#######.....######',
      '##################',
    ],
  },
];

// ---------------------------------------------------------------------
// Building a dungeon
// ---------------------------------------------------------------------
const std = (color: THREE.ColorRepresentation, extra: THREE.MeshStandardMaterialParameters = {}) =>
  new THREE.MeshStandardMaterial({ color, flatShading: true, roughness: 0.9, ...extra });
const glowMat = (color: THREE.ColorRepresentation) => new THREE.MeshBasicMaterial({ color: new THREE.Color(color).multiplyScalar(3), toneMapped: false });

function add(parent: THREE.Object3D, geo: THREE.BufferGeometry, mat: THREE.Material, x = 0, y = 0, z = 0) {
  const m = new THREE.Mesh(geo, mat);
  m.position.set(x, y, z);
  m.castShadow = true;
  m.receiveShadow = true;
  parent.add(m);
  return m;
}

function halo(color: string, size: number) {
  const c = document.createElement('canvas');
  c.width = c.height = 64;
  const g = c.getContext('2d')!;
  const grad = g.createRadialGradient(32, 32, 0, 32, 32, 32);
  grad.addColorStop(0, color);
  grad.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = grad;
  g.fillRect(0, 0, 64, 64);
  const s = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(c), blending: THREE.AdditiveBlending, depthWrite: false, transparent: true }));
  s.scale.setScalar(size);
  return s;
}

export interface Dungeon {
  def: DungeonDef; group: THREE.Group; rows: string[][]; W: number; H: number;
  ox: number; oz: number; open: Set<string>; seen: Set<string>; level: Level;
  toW(c: number, r: number): [number, number];
  cell(x: number, z: number): [number, number];
  solidAt(c: number, r: number): boolean;
  torches: Array<{ x: number; y: number; z: number; flame: THREE.Object3D }>;
  doors: Array<{ r: number; c: number; mesh: THREE.Object3D }>;
  cracks: Array<{ r: number; c: number; mesh: THREE.Object3D }>;
  spikes: Array<{ x: number; z: number; group: THREE.Object3D; phase: number }>;
  keys: Array<{ r: number; c: number; mesh: THREE.Object3D }>;
  chests: Array<[number, number, number, number]>; // x, z, r, c
  spawns: Array<[number, number]>;
  boss: [number, number];
  reward: { x: number; z: number; shard: THREE.Object3D; beam: THREE.Object3D };
  exits: Array<[number, number]>;
}

export function buildDungeon(def: DungeonDef, parent: THREE.Object3D, ox: number, oz: number): Dungeon {
  const W = Math.max(...def.map.map((r) => r.length));
  const rows = def.map.map((r) => r.padEnd(W, '#').split(''));
  const H = rows.length;
  const group = new THREE.Group();
  group.visible = false;
  parent.add(group);
  const open = new Set<string>();
  const toW = (c: number, r: number): [number, number] => [ox + c * TILE + TILE / 2, oz + r * TILE + TILE / 2];
  const cell = (x: number, z: number): [number, number] => [Math.floor((x - ox) / TILE), Math.floor((z - oz) / TILE)];
  const ch = (c: number, r: number) => rows[r]?.[c] ?? '#';
  const solidAt = (c: number, r: number) => {
    const t = ch(c, r);
    if (t === '#') return true;
    if ((t === 'D' || t === 'X') && !open.has(`${r},${c}`)) return true;
    return false;
  };
  const level: Level = {
    walkable: (x, z) => { const [c, r] = cell(x, z); return !solidAt(c, r); },
    groundY: () => 0,
    collide: (p, rad) => {
      const [c0, r0] = cell(p.x, p.z);
      for (let dr = -1; dr <= 1; dr++) for (let dc = -1; dc <= 1; dc++) {
        const c = c0 + dc, r = r0 + dr;
        if (!solidAt(c, r)) continue;
        pushBox(p, rad, ox + c * TILE, ox + (c + 1) * TILE, oz + r * TILE, oz + (r + 1) * TILE);
      }
    },
  };

  let seed = def.id.length * 977;
  const rnd = () => { seed = (seed * 16807) % 2147483647; return seed / 2147483647; };

  // Floors and walls as instanced boxes
  const floorTiles: Array<[number, number]> = [];
  const wallTiles: Array<[number, number]> = [];
  for (let r = 0; r < H; r++) for (let c = 0; c < W; c++) {
    const t = ch(c, r);
    if (t !== '#') floorTiles.push([c, r]);
    else {
      let near = false;
      for (let dr = -1; dr <= 1; dr++) for (let dc = -1; dc <= 1; dc++) if (ch(c + dc, r + dr) !== '#') near = true;
      if (near) wallTiles.push([c, r]);
    }
  }
  const M = new THREE.Matrix4();
  const col = new THREE.Color();
  // Floors: four worn stone slabs per tile, over a dark grout base
  const base = new THREE.InstancedMesh(new THREE.BoxGeometry(TILE, 0.2, TILE), std('#141210'), floorTiles.length);
  // grim look: wet stone (a low roughness catches the torchlight as a sheen)
  const floor = new THREE.InstancedMesh(new THREE.BoxGeometry(TILE / 2 - 0.09, 0.3, TILE / 2 - 0.09), std('#ffffff', { roughness: GRIM ? 0.5 : 0.8, envMapIntensity: GRIM ? 0.8 : 1 }), floorTiles.length * 4);
  floor.receiveShadow = base.receiveShadow = true;
  const Q = new THREE.Quaternion(), V = new THREE.Vector3(), SC = new THREE.Vector3(1, 1, 1), E = new THREE.Euler();
  floorTiles.forEach(([c, r], i) => {
    const [x, z] = toW(c, r);
    M.makeTranslation(x, -0.18, z);
    base.setMatrixAt(i, M);
    for (let k = 0; k < 4; k++) {
      Q.setFromEuler(E.set((rnd() - 0.5) * 0.02, (rnd() - 0.5) * 0.06, (rnd() - 0.5) * 0.02));
      M.compose(V.set(x + ((k % 2) - 0.5) * (TILE / 2), -0.16 + rnd() * 0.05, z + (Math.floor(k / 2) - 0.5) * (TILE / 2)), Q, SC);
      floor.setMatrixAt(i * 4 + k, M);
      col.set(def.floor).offsetHSL(0, (rnd() - 0.5) * 0.04, (rnd() - 0.5) * 0.08);
      if (rnd() < 0.12) col.lerp(new THREE.Color(def.moss), GRIM ? 0.2 : 0.35);
      if (GRIM) col.offsetHSL(0, -0.1, -0.03); // cold grey stone; the torches bring the colour
      floor.setColorAt(i * 4 + k, col);
    }
  });
  group.add(base);
  const WALL_H = 3.2;
  const walls = new THREE.InstancedMesh(new THREE.BoxGeometry(TILE, WALL_H, TILE), std('#ffffff'), wallTiles.length);
  walls.castShadow = true;
  walls.receiveShadow = true;
  wallTiles.forEach(([c, r], i) => {
    const [x, z] = toW(c, r);
    M.makeTranslation(x, WALL_H / 2, z);
    walls.setMatrixAt(i, M);
    col.set(def.wall).offsetHSL(0, GRIM ? -0.08 : 0, (rnd() - 0.5) * 0.08);
    walls.setColorAt(i, col);
  });
  group.add(floor, walls);

  // Brick lines on walls facing floors, and moss/ember streaks
  const lineMat = std(new THREE.Color(def.wall).multiplyScalar(0.7));
  const mossMat = std(def.moss, def.id === 'mines' ? { emissive: def.moss, emissiveIntensity: 1.2 } : {});
  const torchFlame = glowMat(def.torch);
  const torches: Dungeon['torches'] = [];
  const bricks: Array<{ x: number; y: number; z: number; w: number; along: boolean }> = [];
  const DIRS: Array<[number, number]> = [[1, 0], [-1, 0], [0, 1], [0, -1]];
  for (const [c, r] of wallTiles) {
    for (const [dc, dr] of DIRS) {
      if (ch(c + dc, r + dr) === '#' || solidAt(c + dc, r + dr) && ch(c + dc, r + dr) !== 'D') continue;
      const [x, z] = toW(c, r);
      const fx = x + dc * (TILE / 2 + 0.02), fz = z + dr * (TILE / 2 + 0.02);
      const along = dc !== 0;
      // Brick courses, offset every other row
      for (let row = 0; row < 3; row++) {
        const y = 0.55 + row * 1.05;
        const xs = row % 2 ? [-TILE / 2 + TILE / 8, 0, TILE / 2 - TILE / 8] : [-TILE / 4, TILE / 4];
        const ws = row % 2 ? [TILE / 4, TILE / 2, TILE / 4] : [TILE / 2, TILE / 2];
        xs.forEach((o, j) => bricks.push({ x: fx + (along ? 0 : o), y, z: fz + (along ? o : 0), w: ws[j] - 0.1, along }));
      }
      if (rnd() < 0.25) {
        const m = add(group, new THREE.BoxGeometry(along ? 0.06 : 0.3 + rnd(), 0.8 + rnd() * 1.4, along ? 0.3 + rnd() : 0.06), mossMat, fx, 0.5 + rnd() * 0.8, fz + (along ? (rnd() - 0.5) * 2 : 0));
        m.castShadow = false;
      }
      if ((r * 7 + c * 3) % 4 === 0) {
        const tg = new THREE.Group();
        tg.position.set(x + dc * (TILE / 2 + 0.25), 2.1, z + dr * (TILE / 2 + 0.25));
        add(tg, new THREE.BoxGeometry(0.15, 0.6, 0.15), std('#2a2420'), 0, -0.3, 0);
        add(tg, new THREE.CylinderGeometry(0.16, 0.1, 0.22, 6), std('#3a3029'), 0, 0.05, 0);
        const flame = add(tg, new THREE.IcosahedronGeometry(0.17, 0), torchFlame, 0, 0.28, 0);
        flame.castShadow = false;
        flame.add(halo(def.torch, 2.2));
        group.add(tg);
        torches.push({ x: tg.position.x, y: 2.5, z: tg.position.z, flame });
      }
    }
  }

  const brickMesh = new THREE.InstancedMesh(new THREE.BoxGeometry(1, 1, 1), std('#ffffff', { roughness: 0.95 }), Math.max(1, bricks.length));
  brickMesh.castShadow = false;
  brickMesh.receiveShadow = true;
  bricks.forEach((b, i) => {
    M.compose(V.set(b.x, b.y + (rnd() - 0.5) * 0.04, b.z), Q.identity(), SC.set(b.along ? 0.14 : b.w, 0.92, b.along ? b.w : 0.14));
    brickMesh.setMatrixAt(i, M);
    col.set(def.wall).offsetHSL(0, (rnd() - 0.5) * 0.05 - (GRIM ? 0.08 : 0), (rnd() - 0.5) * 0.1 + 0.03);
    brickMesh.setColorAt(i, col);
  });
  SC.set(1, 1, 1);
  group.add(brickMesh);
  void lineMat;

  // Special tiles
  const doors: Dungeon['doors'] = [], cracks: Dungeon['cracks'] = [], spikes: Dungeon['spikes'] = [], keys: Dungeon['keys'] = [];
  const chests: Dungeon['chests'] = [], spawns: Dungeon['spawns'] = [], exits: Dungeon['exits'] = [];
  let boss: [number, number] = toW(1, 1);
  let reward: Dungeon['reward'] | null = null;
  const wood = std('#6b4423'), iron = std('#3a3a40', { metalness: 0.6, roughness: 0.4 }), gold = std('#e5b13a', { metalness: 0.7, roughness: 0.3, emissive: '#7a5a10', emissiveIntensity: 0.5 });
  for (let r = 0; r < H; r++) for (let c = 0; c < W; c++) {
    const t = ch(c, r);
    const [x, z] = toW(c, r);
    if (t === 'D') {
      const g = new THREE.Group();
      g.position.set(x, 0, z);
      const ns = ch(c - 1, r) === '#' && ch(c + 1, r) === '#';
      if (!ns) g.rotation.y = Math.PI / 2;
      add(g, new THREE.BoxGeometry(TILE, 3.2, 0.6), wood, 0, 1.6, 0);
      for (const y of [0.6, 1.6, 2.6]) add(g, new THREE.BoxGeometry(TILE + 0.05, 0.22, 0.68), iron, 0, y, 0);
      add(g, new THREE.BoxGeometry(0.5, 0.6, 0.75), gold, 0, 1.6, 0);
      group.add(g);
      doors.push({ r, c, mesh: g });
    } else if (t === 'X') {
      const g = new THREE.Group();
      g.position.set(x, 0, z);
      const crackCol = new THREE.Color(def.wall).offsetHSL(0, -0.05, 0.05);
      add(g, new THREE.BoxGeometry(TILE, WALL_H, TILE), std(crackCol), 0, WALL_H / 2, 0);
      const dark = std('#1a1612');
      for (let k = 0; k < 6; k++) {
        for (const s of [-1, 1]) {
          const ln = add(g, new THREE.BoxGeometry(0.1, 0.7 + rnd() * 0.7, 0.1), dark, (rnd() - 0.5) * 2.4, 0.6 + rnd() * 1.9, s * (TILE / 2 + 0.03));
          ln.rotation.z = (rnd() - 0.5) * 1.6;
          const ln2 = add(g, new THREE.BoxGeometry(0.1, 0.7 + rnd() * 0.7, 0.1), dark, s * (TILE / 2 + 0.03), 0.6 + rnd() * 1.9, (rnd() - 0.5) * 2.4);
          ln2.rotation.x = (rnd() - 0.5) * 1.6;
        }
      }
      group.add(g);
      cracks.push({ r, c, mesh: g });
    } else if (t === '^') {
      const g = new THREE.Group();
      g.position.set(x, 0, z);
      add(group, new THREE.BoxGeometry(TILE - 0.3, 0.06, TILE - 0.3), std('#2a2a2e'), x, 0.03, z);
      const metal = std('#b8bcc4', { metalness: 0.8, roughness: 0.3 });
      for (let i = 0; i < 4; i++) for (let j = 0; j < 4; j++) add(g, new THREE.ConeGeometry(0.16, 0.9, 5), metal, -1.35 + i * 0.9, 0.45, -1.35 + j * 0.9);
      group.add(g);
      spikes.push({ x, z, group: g, phase: (c + r) * 0.37 });
    } else if (t === 'K') {
      const g = new THREE.Group();
      g.position.set(x, 1.2, z);
      add(g, new THREE.TorusGeometry(0.22, 0.07, 6, 12), gold, 0, 0.35, 0);
      add(g, new THREE.BoxGeometry(0.1, 0.6, 0.1), gold, 0, -0.05, 0);
      add(g, new THREE.BoxGeometry(0.22, 0.08, 0.1), gold, 0.1, -0.25, 0);
      add(g, new THREE.BoxGeometry(0.16, 0.08, 0.1), gold, 0.08, -0.1, 0);
      g.add(halo('#ffd23f', 2));
      group.add(g);
      keys.push({ r, c, mesh: g });
    } else if (t === 'C') chests.push([x, z, r, c]);
    else if (t === 'e') spawns.push([x, z]);
    else if (t === 'B') boss = [x, z];
    else if (t === 'S') {
      exits.push([x, z]);
      add(group, new THREE.CylinderGeometry(1.4, 1.6, 0.2, 16), std('#77777f'), x, 0.1, z);
      const ring = add(group, new THREE.TorusGeometry(1.2, 0.08, 6, 32), glowMat('#7fe3ff'), x, 0.25, z);
      ring.rotation.x = Math.PI / 2;
      const beam = add(group, new THREE.CylinderGeometry(1.1, 1.1, 2.4, 20, 1, true), new THREE.MeshBasicMaterial({ color: '#7fe3ff', transparent: true, opacity: 0.08, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide }), x, 1.2, z);
      beam.castShadow = false;
    } else if (t === 'R') {
      add(group, new THREE.CylinderGeometry(0.9, 1.1, 1.1, 8), std('#6e6a70'), x, 0.55, z);
      add(group, new THREE.CylinderGeometry(1.1, 1.1, 0.15, 8), std('#8a8690'), x, 1.15, z);
      const isSword = def.reward === 'sword';
      const isStairs = def.reward === 'stairs';
      const shard = new THREE.Group();
      shard.position.set(x, 2.2, z);
      if (isStairs) {
        // A swirling portal leading one floor deeper
        const purple = glowMat('#b06bff');
        const ring = add(shard, new THREE.TorusGeometry(1.0, 0.09, 8, 40), purple, 0, 0, 0);
        ring.castShadow = false;
        const ring2 = add(shard, new THREE.TorusGeometry(0.65, 0.06, 8, 32), glowMat('#e0c0ff'), 0, 0, 0);
        ring2.rotation.y = Math.PI / 2;
        ring2.castShadow = false;
        shard.add(halo('#b06bff', 4));
      } else if (isSword) {
        const blue = glowMat('#7fd3ff');
        add(shard, new THREE.BoxGeometry(0.14, 1.6, 0.05), blue, 0, 0.3, 0);
        add(shard, new THREE.BoxGeometry(0.6, 0.1, 0.12), gold, 0, -0.5, 0);
        add(shard, new THREE.BoxGeometry(0.1, 0.4, 0.1), std('#3a2a1a'), 0, -0.75, 0);
        shard.add(halo('#7fd3ff', 3.5));
      } else {
        add(shard, new THREE.OctahedronGeometry(0.45, 0), glowMat('#ff8c1a'), 0, 0, 0).scale.set(0.7, 1.4, 0.7);
        shard.add(halo('#ff8c1a', 3.5));
      }
      shard.visible = false;
      group.add(shard);
      const beam = add(group, new THREE.CylinderGeometry(0.9, 0.9, 12, 16, 1, true), new THREE.MeshBasicMaterial({ color: isStairs ? '#b06bff' : isSword ? '#7fd3ff' : '#ffb347', transparent: true, opacity: 0.16, blending: THREE.AdditiveBlending, depthWrite: false, side: THREE.DoubleSide }), x, 6, z);
      beam.visible = false;
      beam.castShadow = false;
      reward = { x, z, shard, beam };
    }
    // Floor clutter: bones and rubble
    if ('.e'.includes(t) && rnd() < 0.18) {
      const bx = x + (rnd() - 0.5) * 3, bz = z + (rnd() - 0.5) * 3;
      if (rnd() < 0.5) {
        const b = add(group, new THREE.BoxGeometry(0.7, 0.1, 0.1), std('#d8d0bc'), bx, 0.06, bz);
        b.rotation.y = rnd() * 3;
        add(group, new THREE.IcosahedronGeometry(0.16, 0), std('#d8d0bc'), bx + 0.4, 0.14, bz);
      } else add(group, new THREE.DodecahedronGeometry(0.2 + rnd() * 0.3, 0), std(def.wall), bx, 0.1, bz).rotation.set(rnd(), rnd(), rnd());
    }
  }

  return {
    def, group, rows, W, H, ox, oz, open, seen: new Set(), level, toW, cell, solidAt,
    torches, doors, cracks, spikes, keys, chests, spawns, boss, reward: reward!, exits,
  };
}

// ---------------------------------------------------------------------
// Open-world places
// ---------------------------------------------------------------------
/** A rocky cave mouth that leads into a dungeon. */
export function caveEntrance(torch: string) {
  const g = new THREE.Group();
  const rock = std('#6e6a64'), rock2 = std('#7e7a73');
  for (const s of [-1, 1]) {
    add(g, new THREE.DodecahedronGeometry(1.6, 0), rock, s * 2.3, 1.4, 0).scale.set(0.8, 1.5, 1);
    add(g, new THREE.DodecahedronGeometry(1.1, 0), rock2, s * 2.6, 0.6, 0.6);
  }
  add(g, new THREE.DodecahedronGeometry(1.8, 0), rock2, 0, 4.1, 0).scale.set(1.8, 0.7, 1);
  const dark = add(g, new THREE.PlaneGeometry(3.4, 3.6), new THREE.MeshBasicMaterial({ color: '#000000' }), 0, 1.8, 0.2);
  dark.castShadow = false;
  for (const s of [-1, 1]) {
    const flame = add(g, new THREE.IcosahedronGeometry(0.16, 0), glowMat(torch), s * 1.9, 2.9, 1.1);
    flame.add(halo(torch, 2));
    add(g, new THREE.BoxGeometry(0.12, 0.9, 0.12), std('#2a2420'), s * 1.9, 2.4, 1.1);
  }
  return g;
}

/** The great stone gate that seals Warden Pass. */
export function sealGate() {
  const g = new THREE.Group();
  const stone = std(GRIM ? '#403f45' : '#5f5d66');
  const rune = new THREE.MeshStandardMaterial({ color: '#3a3a44', emissive: '#ff7a1a', emissiveIntensity: 1.5, flatShading: true });
  const doors: THREE.Object3D[] = [];
  for (const s of [-1, 1]) {
    add(g, new THREE.BoxGeometry(2.4, 9, 2.4), stone, s * 10.5, 4.5, 0);
    const d = new THREE.Group();
    d.position.x = s * 4.6;
    add(d, new THREE.BoxGeometry(9.2, 7.5, 1), std(GRIM ? '#4a4850' : '#6e6c76'), 0, 3.75, 0);
    for (let i = 0; i < 3; i++) add(d, new THREE.BoxGeometry(0.4, 0.4, 1.1), rune, s * -2 + i * s * -1.2 + s * 2, 2 + i * 1.6, 0);
    g.add(d);
    doors.push(d);
  }
  add(g, new THREE.BoxGeometry(23.5, 1.6, 2.6), stone, 0, 9.2, 0);
  const sockets: THREE.Mesh[] = [];
  for (const s of [-1, 1]) {
    const sock = add(g, new THREE.OctahedronGeometry(0.5, 0), new THREE.MeshStandardMaterial({ color: '#2a2a30', emissive: '#000000', flatShading: true }), s * 1.2, 5.6, 0.7);
    sock.scale.y = 1.4;
    sockets.push(sock);
  }
  return { g, doors, sockets };
}

/** A glowing rune stone with a piece of lore. */
export function loreStone() {
  const g = new THREE.Group();
  add(g, new THREE.BoxGeometry(1.1, 2.4, 0.5), std('#77757e'), 0, 1.2, 0).rotation.z = 0.05;
  const rune = add(g, new THREE.BoxGeometry(0.5, 0.9, 0.05), new THREE.MeshBasicMaterial({ color: new THREE.Color('#7fe3ff').multiplyScalar(2.5), toneMapped: false }), 0, 1.4, 0.27);
  rune.add(halo('#7fe3ff', 2));
  return { g, rune };
}

/** The hidden fairy fountain. */
export function fountain() {
  const g = new THREE.Group();
  add(g, new THREE.CylinderGeometry(2.6, 2.8, 0.7, 12, 1, true), std('#c8c4d0', { side: THREE.DoubleSide }), 0, 0.35, 0);
  add(g, new THREE.CylinderGeometry(2.5, 2.5, 0.1, 12), new THREE.MeshStandardMaterial({ color: '#ff9ce6', emissive: '#ff5ccf', emissiveIntensity: 0.8, transparent: true, opacity: 0.85 }), 0, 0.5, 0);
  add(g, new THREE.CylinderGeometry(0.3, 0.4, 2, 8), std('#d8d4e0'), 0, 1, 0);
  add(g, new THREE.IcosahedronGeometry(0.45, 0), new THREE.MeshBasicMaterial({ color: new THREE.Color('#ffd6f5').multiplyScalar(3), toneMapped: false }), 0, 2.3, 0).add(halo('#ff8ce0', 4));
  return g;
}

/** The cracked boulder hiding the secret vault. */
export function crackedBoulder() {
  const g = new THREE.Group();
  add(g, new THREE.DodecahedronGeometry(2.2, 0), std('#7a756d'), 0, 1.8, 0).scale.set(1.3, 1, 1);
  const dark = std('#1a1612');
  for (let i = 0; i < 7; i++) {
    const l = add(g, new THREE.BoxGeometry(0.12, 1.2, 0.12), dark, -1.2 + i * 0.4, 1.4 + Math.sin(i * 2) * 0.6, 1.95);
    l.rotation.z = Math.sin(i * 3) * 0.9;
  }
  return g;
}
