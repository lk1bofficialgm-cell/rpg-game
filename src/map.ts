// The world map, built in code so every row is the right length.
//
// Tile codes:
//   .  grass        "  tall grass (monsters!)   =  dirt path
//   T  tree         ~  water                    B  bridge
//   R  rock         :  stone floor              F  flowers
//   r  roof         H  house wall               D  door
//   S  shop counter

export const W = 40;
export const H = 30;
export const TILE = 16;

export const SOLID = new Set(['T', '~', 'R', 'r', 'H', 'D', 'S']);

// Small seeded random so the map looks the same every time.
function seeded(seed: number) {
  return () => {
    seed = (seed * 1664525 + 1013904223) % 4294967296;
    return seed / 4294967296;
  };
}

export function buildMap(keepClear: Array<[number, number]>): string[][] {
  const g: string[][] = Array.from({ length: H }, () => Array(W).fill('.'));
  const fill = (x0: number, y0: number, x1: number, y1: number, c: string) => {
    for (let y = y0; y <= y1; y++) for (let x = x0; x <= x1; x++) g[y][x] = c;
  };
  const rand = seeded(7);

  // Border of trees
  fill(0, 0, W - 1, 0, 'T');
  fill(0, H - 1, W - 1, H - 1, 'T');
  fill(0, 0, 0, H - 1, 'T');
  fill(W - 1, 0, W - 1, H - 1, 'T');

  // Northern mountains with the Warden's arena
  fill(1, 1, 38, 6, 'R');
  fill(15, 1, 24, 4, ':');
  fill(19, 5, 21, 6, ':');

  // North field
  fill(3, 7, 14, 10, '"');
  fill(25, 7, 36, 10, '"');
  fill(15, 8, 18, 11, '"');
  fill(22, 8, 24, 10, '"');

  // River with a bridge
  fill(1, 12, 38, 13, '~');

  // South field
  fill(4, 14, 15, 17, '"');
  fill(24, 15, 35, 18, '"');
  fill(16, 16, 18, 18, '"');

  // Scatter trees in the fields (away from the path)
  for (let y = 7; y <= 18; y++) {
    for (let x = 1; x < W - 1; x++) {
      if (y === 12 || y === 13 || (x >= 18 && x <= 22)) continue;
      if (rand() < 0.07) g[y][x] = 'T';
    }
  }

  // Tree line between the fields and the village
  fill(1, 19, 38, 19, 'T');

  // Village edges
  fill(1, 20, 3, 28, 'T');
  fill(36, 20, 38, 28, 'T');

  // Houses: roof row, then two wall rows with a door
  const house = (x: number, y: number) => {
    fill(x, y, x + 3, y, 'r');
    fill(x, y + 1, x + 3, y + 2, 'H');
    g[y + 2][x + 1] = 'D';
  };
  house(10, 21);
  house(26, 21);

  // Village path, main road north, pond, shop counter
  fill(6, 24, 33, 24, '=');
  for (let y = 5; y <= 24; y++) g[y][20] = y === 12 || y === 13 ? 'B' : y <= 6 ? ':' : '=';
  fill(29, 26, 32, 27, '~');
  fill(16, 26, 18, 26, 'S');

  // Flowers around the village
  for (let y = 20; y <= 28; y++) {
    for (let x = 4; x <= 35; x++) {
      if (g[y][x] === '.' && rand() < 0.08) g[y][x] = 'F';
    }
  }

  // Make sure people and chests stand on open ground
  for (const [x, y] of keepClear) if (SOLID.has(g[y][x]) || g[y][x] === '"') g[y][x] = '.';
  return g;
}
