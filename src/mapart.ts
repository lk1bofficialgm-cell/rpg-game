// The painted maps: an old ink-and-parchment chart of the valley, and a rough sketch of the Hollow.
// Both are painted once from the real world data (the height field, the river, the roads, every tree, rock and
// building), so the map always matches the ground. main.ts draws the live marks (you, foes, quests) on top.
import { ARENA, BRIDGE, SIZE, VILLAGE, WATER_Y, fbm, height, mapBoxes, mapRocks, mapTrees, pathX, riverZ, seeded } from './world';

/** A painted sheet and the patch of the world it covers: world (x, z) -> pixel ((x - x0) / span * W, (z - z0) / span * W). */
export interface MapSheet { img: HTMLCanvasElement; x0: number; z0: number; span: number; paper: string }
export interface MapLabel { text: string; x: number; z: number; size: number; spread?: number; alpha?: number; italic?: boolean }

const INK = '#2a1f16';
const PAPER = '#d6c49c';
const FONT = 'Handjet, "Arial Narrow", sans-serif';
const clamp = (v: number, a = 0, b = 255) => (v < a ? a : v > b ? b : v);

/** text in ink with a soft paper halo, so it reads over trees and hills */
export function inkText(g: CanvasRenderingContext2D, text: string, x: number, y: number, size: number, opt: { spread?: number; alpha?: number; italic?: boolean; color?: string; halo?: string } = {}) {
  g.save();
  g.font = `${opt.italic ? 'italic ' : ''}700 ${size}px ${FONT}`;
  g.textAlign = 'center'; g.textBaseline = 'middle';
  if ('letterSpacing' in g) (g as unknown as { letterSpacing: string }).letterSpacing = `${opt.spread ?? 0}px`;
  g.globalAlpha = opt.alpha ?? 1;
  g.lineJoin = 'round';
  g.strokeStyle = opt.halo ?? 'rgba(222, 205, 166, 0.85)';
  g.lineWidth = Math.max(2.5, size * 0.22);
  g.strokeText(text, x, y);
  g.fillStyle = opt.color ?? INK;
  g.fillText(text, x, y);
  g.restore();
}

/** The valley, as an old chart: shaded hills with contour lines, the river with ripple lines along its banks,
 *  roads, every tree and rock as a small ink mark, the houses, a compass rose, a scale bar and the place names. */
export function paintValley(N: number, labels: MapLabel[]): MapSheet {
  const x0 = -SIZE / 2, z0 = -SIZE / 2, span = SIZE;
  const px = N / span; // pixels per metre
  const cv = document.createElement('canvas');
  cv.width = cv.height = N;
  const g = cv.getContext('2d')!;
  const rnd = seeded(4242);

  // ---- 1. the ground: heights on a coarse grid, read back smoothly for every pixel ----
  const G = N >> 1, cell = span / G;
  const H = new Float32Array((G + 1) * (G + 1)), WOOD = new Float32Array(H.length), GRAIN = new Float32Array(H.length);
  for (let j = 0; j <= G; j++) for (let i = 0; i <= G; i++) {
    const x = x0 + i * cell, z = z0 + j * cell, o = j * (G + 1) + i;
    H[o] = height(x, z);
    WOOD[o] = Math.max(0, Math.min(1, (fbm(x * 0.03 + 50, z * 0.03) - 0.5) * 6));
    GRAIN[o] = (fbm(x * 0.11 + 7, z * 0.11) - 0.5) * 18;
  }
  const at = (A: Float32Array, fx: number, fz: number) => {
    const i = Math.max(0, Math.min(G - 1, Math.floor(fx))), j = Math.max(0, Math.min(G - 1, Math.floor(fz)));
    const u = Math.max(0, Math.min(1, fx - i)), v = Math.max(0, Math.min(1, fz - j));
    const o = j * (G + 1) + i;
    return (A[o] * (1 - u) + A[o + 1] * u) * (1 - v) + (A[o + G + 1] * (1 - u) + A[o + G + 2] * u) * v;
  };
  const hAt = (fx: number, fz: number) => { // fx, fz in grid cells
    const i = Math.max(0, Math.min(G - 1, Math.floor(fx))), j = Math.max(0, Math.min(G - 1, Math.floor(fz)));
    const u = Math.max(0, Math.min(1, fx - i)), v = Math.max(0, Math.min(1, fz - j));
    const o = j * (G + 1) + i;
    return (H[o] * (1 - u) + H[o + 1] * u) * (1 - v) + (H[o + G + 1] * (1 - u) + H[o + G + 2] * u) * v;
  };
  const img = g.createImageData(N, N);
  const d = img.data;
  const hRow = new Float32Array(N), hPrev = new Float32Array(N);
  const k = G / N;
  const CONTOUR = 2.2;
  for (let y = 0; y < N; y++) {
    for (let x = 0; x < N; x++) hRow[x] = hAt((x + 0.5) * k, (y + 0.5) * k);
    for (let x = 0; x < N; x++) {
      const h = hRow[x];
      const fx = (x + 0.5) * k, fz = (y + 0.5) * k;
      // the old paper: a soft blotchy grain
      const grain = at(GRAIN, fx, fz) + (rnd() - 0.5) * 10;
      let r = 214 + grain, gg = 197 + grain, b = 158 + grain * 0.8;
      const hl = x > 0 ? hRow[x - 1] : h, hu = y > 0 ? hPrev[x] : h;
      if (h < WATER_Y) {
        // water: ink-washed slate, darker in the deep middle, with ripple lines that follow the banks
        const depth = Math.min(1, (WATER_Y - h) / 1.9);
        r = 150 - depth * 46 + grain * 0.4; gg = 160 - depth * 40 + grain * 0.4; b = 150 - depth * 24 + grain * 0.3;
        const band = (WATER_Y - h) / 0.42;
        const bandL = (WATER_Y - hl) / 0.42, bandU = (WATER_Y - hu) / 0.42;
        if (band < 3.2 && (Math.floor(band) !== Math.floor(bandL) || Math.floor(band) !== Math.floor(bandU))) { r -= 30; gg -= 28; b -= 22; }
        if (hl >= WATER_Y || hu >= WATER_Y) { r = 52; gg = 44; b = 36; } // the bank line
      } else {
        // land: an olive wash in the thick woods, bare brown on the hills, pale ash on the peaks
        const wood = at(WOOD, fx, fz);
        r -= wood * 22; gg -= wood * 12; b -= wood * 26;
        const hill = Math.max(0, Math.min(1, (h - 2.5) / 9));
        r += hill * -38; gg += hill * -44; b += hill * -42;
        const peak = Math.max(0, Math.min(1, (h - 15) / 10));
        r += peak * 46; gg += peak * 48; b += peak * 52;
        // hill shading: light from the north-west, steep slopes exaggerated so the shapes read at a glance
        const sx = (h - hl) * px, sz = (h - hu) * px;
        const lit = (-sx - sz) * 0.35;
        const s = Math.max(-0.42, Math.min(0.3, lit * 0.6));
        r *= 1 + s; gg *= 1 + s; b *= 1 + s;
        // contour lines, every tenth one heavier
        const c = Math.floor(h / CONTOUR), cl = Math.floor(hl / CONTOUR), cu = Math.floor(hu / CONTOUR);
        if (h > 0.9 && (c !== cl || c !== cu)) {
          const heavy = c % 5 === 0;
          const a = heavy ? 0.6 : 0.3;
          r = r * (1 - a) + 70 * a; gg = gg * (1 - a) + 50 * a; b = b * (1 - a) + 34 * a;
        }
      }
      const o = (y * N + x) * 4;
      d[o] = clamp(r); d[o + 1] = clamp(gg); d[o + 2] = clamp(b); d[o + 3] = 255;
    }
    hPrev.set(hRow);
  }
  g.putImageData(img, 0, 0);
  const P = (x: number, z: number): [number, number] => [(x - x0) * px, (z - z0) * px];

  // ---- 2. the arena floor: worn flagstones inside a ring of standing stones ----
  {
    const [ax, az] = P(ARENA.x, ARENA.z);
    g.fillStyle = 'rgba(120, 104, 84, 0.35)';
    g.beginPath(); g.arc(ax, az, (ARENA.r - 1.5) * px, 0, Math.PI * 2); g.fill();
    g.strokeStyle = INK; g.globalAlpha = 0.55; g.lineWidth = Math.max(1, px * 0.3);
    g.setLineDash([px * 1.2, px * 0.9]);
    g.beginPath(); g.arc(ax, az, 14.2 * px, 0, Math.PI * 2); g.stroke();
    g.setLineDash([]); g.globalAlpha = 1;
  }

  // ---- 3. roads: a pale track between two ink edges ----
  const road = (pts: Array<[number, number]>, w: number) => {
    g.lineCap = 'round'; g.lineJoin = 'round';
    g.beginPath(); pts.forEach(([x, z], i) => { const [a, b2] = P(x, z); if (i) g.lineTo(a, b2); else g.moveTo(a, b2); });
    g.strokeStyle = 'rgba(42, 31, 22, 0.75)'; g.lineWidth = (w + 0.9) * px; g.stroke();
    g.strokeStyle = '#dcc9a0'; g.lineWidth = w * px; g.stroke();
    g.setLineDash([px * 1.4, px * 2.2]); g.strokeStyle = 'rgba(120, 92, 60, 0.55)'; g.lineWidth = Math.max(1, px * 0.25); g.stroke(); g.setLineDash([]);
  };
  const north: Array<[number, number]> = [];
  for (let z = -73; z <= 66; z += 1) north.push([pathX(z), z]);
  road(north, 2.6);
  const ring: Array<[number, number]> = [];
  for (let a = 0; a <= 64; a++) ring.push([VILLAGE.x + Math.cos((a / 64) * Math.PI * 2) * 12, VILLAGE.z + Math.sin((a / 64) * Math.PI * 2) * 12]);
  road(ring, 2.4);

  // ---- 4. the bridge: planks over the river ----
  {
    const [bx, bz] = P(BRIDGE.x0, BRIDGE.z0 + 4);
    const bw = (BRIDGE.x1 - BRIDGE.x0) * px, bh = (BRIDGE.z1 - BRIDGE.z0 - 8) * px;
    g.fillStyle = '#8a6844'; g.fillRect(bx, bz, bw, bh);
    g.strokeStyle = INK; g.lineWidth = Math.max(1, px * 0.3); g.strokeRect(bx, bz, bw, bh);
    g.lineWidth = Math.max(0.6, px * 0.12);
    for (let y = bz + px * 0.8; y < bz + bh; y += px * 0.8) { g.beginPath(); g.moveTo(bx, y); g.lineTo(bx + bw, y); g.stroke(); }
  }

  // ---- 5. rocks, then trees (back to front, so the nearer marks overlap the farther ones) ----
  for (let i = 0; i < mapRocks.length; i += 3) {
    const [x, y] = P(mapRocks[i], mapRocks[i + 1]);
    const s = mapRocks[i + 2] * px * 0.75;
    if (s < 1.2) continue;
    g.fillStyle = '#9a9080'; g.strokeStyle = INK; g.lineWidth = Math.max(0.8, px * 0.18);
    g.beginPath();
    for (let a = 0; a < 6; a++) { const ang = (a / 6) * Math.PI * 2 + i, rr = s * (0.75 + ((i * 7 + a * 13) % 5) * 0.08); g.lineTo(x + Math.cos(ang) * rr, y + Math.sin(ang) * rr * 0.8); }
    g.closePath(); g.fill(); g.stroke();
    g.fillStyle = 'rgba(42, 31, 22, 0.35)'; g.fillRect(x - s * 0.2, y, s * 0.8, s * 0.35);
  }
  const order: number[] = [];
  for (let i = 0; i < mapTrees.length; i += 4) order.push(i);
  order.sort((a, b) => mapTrees[a + 1] - mapTrees[b + 1]);
  for (const i of order) {
    const [x, y] = P(mapTrees[i], mapTrees[i + 1]);
    const kind = mapTrees[i + 2], s = mapTrees[i + 3] * px;
    g.lineJoin = 'round';
    // a small shadow to the south-east, as if lit from the north-west
    g.fillStyle = 'rgba(42, 31, 22, 0.22)';
    g.beginPath(); g.ellipse(x + s * 0.5, y + s * 0.25, s * 0.75, s * 0.4, 0, 0, Math.PI * 2); g.fill();
    if (kind === 1) { // pine: a tall dark spike
      g.fillStyle = '#3f4a38'; g.strokeStyle = INK; g.lineWidth = Math.max(0.8, px * 0.16);
      g.beginPath(); g.moveTo(x, y - s * 1.7); g.lineTo(x + s * 0.62, y + s * 0.2); g.lineTo(x - s * 0.62, y + s * 0.2); g.closePath(); g.fill(); g.stroke();
      g.strokeStyle = 'rgba(214, 196, 156, 0.4)'; g.beginPath(); g.moveTo(x - s * 0.1, y - s * 1.3); g.lineTo(x - s * 0.4, y + s * 0.05); g.stroke();
    } else if (kind === 2) { // dead tree: a crooked trunk with bare forks
      g.strokeStyle = '#3a2c20'; g.lineWidth = Math.max(1, px * 0.28); g.lineCap = 'round';
      g.beginPath(); g.moveTo(x, y + s * 0.2); g.lineTo(x + s * 0.08, y - s * 0.9);
      g.moveTo(x + s * 0.05, y - s * 0.45); g.lineTo(x - s * 0.45, y - s * 1.05);
      g.moveTo(x + s * 0.07, y - s * 0.65); g.lineTo(x + s * 0.5, y - s * 1.15);
      g.moveTo(x + s * 0.08, y - s * 0.9); g.lineTo(x + s * 0.02, y - s * 1.35);
      g.stroke();
    } else { // round tree: a puffy crown
      g.fillStyle = '#5e6a44'; g.strokeStyle = INK; g.lineWidth = Math.max(0.8, px * 0.16);
      g.beginPath(); g.arc(x, y - s * 0.6, s * 0.7, 0, Math.PI * 2); g.fill(); g.stroke();
    }
  }

  // ---- 6. buildings: footprints with a roof ridge and a dark doorstep side ----
  for (const bx of mapBoxes) {
    const [a, b2] = P(bx.x0, bx.z0);
    const w = (bx.x1 - bx.x0) * px, h = (bx.z1 - bx.z0) * px;
    if (w < 2 || h < 2) continue;
    g.fillStyle = 'rgba(42, 31, 22, 0.3)'; g.fillRect(a + px * 0.5, b2 + px * 0.5, w, h);
    g.fillStyle = '#8c5a3c'; g.fillRect(a, b2, w, h);
    g.fillStyle = 'rgba(42, 31, 22, 0.28)';
    if (w >= h) g.fillRect(a, b2 + h / 2, w, h / 2); else g.fillRect(a + w / 2, b2, w / 2, h);
    g.strokeStyle = INK; g.lineWidth = Math.max(1, px * 0.3); g.strokeRect(a, b2, w, h);
    g.lineWidth = Math.max(0.8, px * 0.18); g.beginPath();
    if (w >= h) { g.moveTo(a, b2 + h / 2); g.lineTo(a + w, b2 + h / 2); } else { g.moveTo(a + w / 2, b2); g.lineTo(a + w / 2, b2 + h); }
    g.stroke();
  }

  // ---- 7. names: the regions spaced wide and faint, the river along its own bend ----
  for (const l of labels) { const [a, b2] = P(l.x, l.z); inkText(g, l.text, a, b2, l.size * (N / 1024), { spread: (l.spread ?? 0) * (N / 1024), alpha: l.alpha, italic: l.italic }); }
  {
    const name = 'SILVERRUN', size = 26 * (N / 1024);
    g.save();
    g.font = `italic 700 ${size}px ${FONT}`; g.textAlign = 'center'; g.textBaseline = 'middle';
    let x = -78;
    for (const ch of name) {
      const z = riverZ(x), [a, b2] = P(x, z);
      const ang = Math.atan2((riverZ(x + 0.5) - riverZ(x - 0.5)), 1);
      g.save(); g.translate(a, b2); g.rotate(ang);
      g.lineWidth = size * 0.22; g.strokeStyle = 'rgba(160, 172, 164, 0.9)'; g.strokeText(ch, 0, 0);
      g.fillStyle = '#1e2a2c'; g.fillText(ch, 0, 0); g.restore();
      x += g.measureText(ch).width / px + 1.6;
    }
    g.restore();
  }

  // ---- 8. the frame: a compass rose, a scale bar, the burnt edges and a double rule ----
  compass(g, N * 0.1, N * 0.9, N * 0.055);
  {
    const m = 25, bw = m * px, sx = N * 0.74, sy = N * 0.935;
    g.fillStyle = INK; g.fillRect(sx, sy, bw / 2, N * 0.006);
    g.strokeStyle = INK; g.lineWidth = 1.5; g.strokeRect(sx, sy, bw, N * 0.006);
    inkText(g, '25 PACES', sx + bw / 2, sy - N * 0.014, N * 0.02, { spread: 2 });
  }
  const burn = g.createRadialGradient(N / 2, N / 2, N * 0.38, N / 2, N / 2, N * 0.74);
  burn.addColorStop(0, 'rgba(60, 36, 16, 0)'); burn.addColorStop(0.7, 'rgba(60, 36, 16, 0.28)'); burn.addColorStop(1, 'rgba(30, 16, 6, 0.75)');
  g.fillStyle = burn; g.fillRect(0, 0, N, N);
  for (let i = 0; i < 5; i++) { // old stains
    const sx = rnd() * N, sy = rnd() * N, sr = N * (0.04 + rnd() * 0.08);
    const st = g.createRadialGradient(sx, sy, sr * 0.6, sx, sy, sr);
    st.addColorStop(0, 'rgba(110, 72, 30, 0.04)'); st.addColorStop(0.92, 'rgba(110, 72, 30, 0.12)'); st.addColorStop(1, 'rgba(110, 72, 30, 0)');
    g.fillStyle = st; g.beginPath(); g.arc(sx, sy, sr, 0, Math.PI * 2); g.fill();
  }
  g.strokeStyle = INK; g.globalAlpha = 0.8;
  g.lineWidth = N * 0.004; g.strokeRect(N * 0.012, N * 0.012, N * 0.976, N * 0.976);
  g.lineWidth = N * 0.0015; g.strokeRect(N * 0.022, N * 0.022, N * 0.956, N * 0.956);
  g.globalAlpha = 1;
  return { img: cv, x0, z0, span, paper: '#3a2a1c' };
}

/** an eight-point compass rose in ink, north up */
function compass(g: CanvasRenderingContext2D, cx: number, cy: number, r: number) {
  g.save(); g.translate(cx, cy);
  g.strokeStyle = INK; g.lineWidth = Math.max(1, r * 0.03);
  g.globalAlpha = 0.85;
  g.beginPath(); g.arc(0, 0, r * 0.72, 0, Math.PI * 2); g.stroke();
  g.beginPath(); g.arc(0, 0, r * 0.62, 0, Math.PI * 2); g.stroke();
  for (let i = 0; i < 8; i++) {
    const a = (i / 8) * Math.PI * 2 - Math.PI / 2, len = i % 2 ? r * 0.55 : r, w = i % 2 ? r * 0.1 : r * 0.16;
    for (const side of [-1, 1]) {
      g.beginPath(); g.moveTo(0, 0);
      g.lineTo(Math.cos(a) * len, Math.sin(a) * len);
      g.lineTo(Math.cos(a + side * Math.PI / 2) * w, Math.sin(a + side * Math.PI / 2) * w);
      g.closePath();
      g.fillStyle = side < 0 ? INK : PAPER; g.fill(); g.stroke();
    }
  }
  g.globalAlpha = 1;
  g.restore();
  inkText(g, 'N', cx, cy - r * 1.25, r * 0.5);
}

/** The Hollow: a charcoal sketch of the cavern, its root tunnel and the way up to the valley. */
export function paintHollow(N: number, cave: { x: number; z: number; r: number }, path: Array<[number, number]>, half: number, spots: Array<{ text: string; x: number; z: number; kind: 'shrine' | 'forge' | 'exit'; dx?: number; dy?: number }>): MapSheet {
  const x0 = cave.x - 46, z0 = 250, span = 92;
  const px = N / span;
  const cv = document.createElement('canvas');
  cv.width = cv.height = N;
  const g = cv.getContext('2d')!;
  const rnd = seeded(91);
  const P = (x: number, z: number): [number, number] => [(x - x0) * px, (z - z0) * px];
  // the rock: dark, with a scratchy grain
  g.fillStyle = '#1c1712'; g.fillRect(0, 0, N, N);
  for (let i = 0; i < 2600; i++) { g.fillStyle = `rgba(${rnd() < 0.5 ? '90, 70, 50' : '0, 0, 0'}, ${0.05 + rnd() * 0.1})`; g.fillRect(rnd() * N, rnd() * N, 1 + rnd() * 3, 1 + rnd() * 2); }
  // the floor: the cavern and the tunnel, a warm earth with a hatched rim
  const floor = (fill: string, grow: number) => {
    g.fillStyle = fill; g.strokeStyle = fill; g.lineCap = 'round'; g.lineJoin = 'round';
    const [cx, cz] = P(cave.x, cave.z);
    g.beginPath(); g.arc(cx, cz, (cave.r + grow) * px, 0, Math.PI * 2); g.fill();
    g.lineWidth = (half + grow) * 2 * px;
    g.beginPath(); path.forEach(([x, z], i) => { const [a, b] = P(x, z); if (i) g.lineTo(a, b); else g.moveTo(a, b); }); g.stroke();
  };
  floor('#0b0806', 1.4);
  floor('#6e5a44', 0);
  // floor grain and the ember glow around the heart
  const [hx, hz] = P(cave.x, cave.z);
  const glow = g.createRadialGradient(hx, hz, 0, hx, hz, cave.r * px);
  glow.addColorStop(0, 'rgba(255, 150, 60, 0.45)'); glow.addColorStop(1, 'rgba(255, 150, 60, 0)');
  g.fillStyle = glow; g.beginPath(); g.arc(hx, hz, cave.r * px, 0, Math.PI * 2); g.fill();
  // roots crossing the cavern roof, drawn as ink over the floor
  g.strokeStyle = 'rgba(30, 20, 12, 0.55)'; g.lineCap = 'round';
  for (let i = 0; i < 9; i++) {
    const a = rnd() * Math.PI * 2, r0 = cave.r * (1.05 + rnd() * 0.2);
    g.lineWidth = px * (0.3 + rnd() * 0.5);
    g.beginPath(); g.moveTo(hx + Math.cos(a) * r0 * px, hz + Math.sin(a) * r0 * px);
    g.quadraticCurveTo(hx + Math.cos(a + 0.6) * r0 * 0.5 * px, hz + Math.sin(a + 0.6) * r0 * 0.5 * px, hx + Math.cos(a + 1.1) * r0 * 0.25 * px, hz + Math.sin(a + 1.1) * r0 * 0.25 * px);
    g.stroke();
  }
  for (const s of spots) {
    const [a, b] = P(s.x, s.z), u = N / 420;
    if (s.kind !== 'exit') { g.fillStyle = 'rgba(20, 14, 9, 0.85)'; g.strokeStyle = '#e9d7a8'; g.lineWidth = 1.5 * u; g.beginPath(); g.arc(a, b, 12 * u, 0, Math.PI * 2); g.fill(); g.stroke(); }
    if (s.kind === 'shrine') {
      g.fillStyle = '#ffb347'; g.strokeStyle = INK; g.lineWidth = 2 * u;
      g.beginPath(); g.moveTo(a, b - 9 * u); g.lineTo(a + 6 * u, b); g.lineTo(a, b + 9 * u); g.lineTo(a - 6 * u, b); g.closePath(); g.fill(); g.stroke();
    } else if (s.kind === 'forge') {
      g.fillStyle = '#9a928a'; g.strokeStyle = INK; g.lineWidth = 1.5 * u;
      g.fillRect(a - 7 * u, b - 3 * u, 14 * u, 6 * u); g.strokeRect(a - 7 * u, b - 3 * u, 14 * u, 6 * u);
      g.fillRect(a - 4 * u, b + 3 * u, 8 * u, 4 * u); g.strokeRect(a - 4 * u, b + 3 * u, 8 * u, 4 * u);
    } else {
      g.strokeStyle = '#e9d7a8'; g.lineWidth = 3 * u; g.lineCap = 'round';
      g.beginPath(); g.moveTo(a, b + 10 * u); g.lineTo(a, b - 8 * u); g.moveTo(a - 6 * u, b - 2 * u); g.lineTo(a, b - 8 * u); g.lineTo(a + 6 * u, b - 2 * u); g.stroke();
    }
  }
  for (const s of spots) { // names after every mark, so no name hides a mark
    const [a, b] = P(s.x, s.z), u = N / 420;
    inkText(g, s.text.toUpperCase(), a + (s.dx ?? 0) * px, b + (s.dy ?? 3) * px, 13 * u, { spread: 1.5 * u, color: '#e9d7a8', halo: 'rgba(14, 10, 7, 0.9)' });
  }
  g.strokeStyle = '#6e5a44'; g.globalAlpha = 0.7;
  g.lineWidth = N * 0.004; g.strokeRect(N * 0.012, N * 0.012, N * 0.976, N * 0.976);
  g.globalAlpha = 1;
  return { img: cv, x0, z0, span, paper: '#0e0b08' };
}
