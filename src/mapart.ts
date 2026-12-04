// The maps: an old ink-and-parchment chart of the valley, and a charcoal sketch of the Hollow.
// The valley is two layers, both made from the real world data so the map always matches the ground:
//  - a painted base (paper, the land's colours, hill shading, water), made once;
//  - ink lines drawn live at any zoom (contours, banks and ripples, roads, every tree, rock and house, names),
//    so the map stays sharp however close you look, and shows more the closer you look.
// main.ts draws the live marks (you, foes, quests) on top.
import { ARENA, BRIDGE, SIZE, VILLAGE, WATER_Y, fbm, height, mapBoxes, mapCircles, mapRocks, mapTrees, pathDist, pathX, riverZ, seeded, type Box } from './world';

export interface MapLabel { text: string; x: number; z: number; size: number; spread?: number; alpha?: number; italic?: boolean }
/** points or segments sorted into 16 m cells, so a view only looks at what is near it */
interface Buckets { cell: number; n: number; x0: number; z0: number; items: number[][] }
export interface MapVec {
  contours: Float32Array; heavy: Uint8Array; cB: Buckets; // land contour segments (x1, z1, x2, z2)
  water: Float32Array; bank: Uint8Array; wB: Buckets;     // the bank line and the ripple lines inside the water
  tB: Buckets; rB: Buckets;                                // trees and rocks (indices into mapTrees / mapRocks)
  props: Array<{ x: number; z: number; r: number }>; pB: Buckets; // wells, posts, lanterns, graves, stones, crates
  roads: Array<{ pts: Array<[number, number]>; w: number }>;
  boxes: ReadonlyArray<Box>;
  labels: MapLabel[];
}
/** A sheet and the patch of the world it covers: world (x, z) -> pixel ((x - x0) / span * W, (z - z0) / span * W). */
export interface MapSheet { img: HTMLCanvasElement | HTMLImageElement; x0: number; z0: number; span: number; paper: string; vec?: MapVec; painted?: boolean }
/** what one map canvas shows: the world square from (x0, z0), span metres wide, on a canvas S pixels wide */
export interface MapCam { x0: number; z0: number; span: number; S: number }

const INK = '#2a1f16';
const PAPER = '#d6c49c';
const FONT = 'Handjet, "Arial Narrow", sans-serif';
const clamp = (v: number, a = 0, b = 255) => (v < a ? a : v > b ? b : v);
const sm = (a: number, b: number, x: number) => { const t = Math.max(0, Math.min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); };

/** text in ink with a soft paper halo, so it reads over trees and hills */
export function inkText(g: CanvasRenderingContext2D, text: string, x: number, y: number, size: number, opt: { spread?: number; alpha?: number; italic?: boolean; color?: string; halo?: string; align?: CanvasTextAlign } = {}) {
  g.save();
  g.font = `${opt.italic ? 'italic ' : ''}700 ${size}px ${FONT}`;
  g.textAlign = opt.align ?? 'center'; g.textBaseline = 'middle';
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

function buckets(x0: number, z0: number, span: number): Buckets {
  const cell = 16, n = Math.ceil(span / cell);
  return { cell, n, x0, z0, items: Array.from({ length: n * n }, () => []) };
}
function bucketAdd(b: Buckets, x: number, z: number, id: number) {
  const i = Math.max(0, Math.min(b.n - 1, Math.floor((x - b.x0) / b.cell))), j = Math.max(0, Math.min(b.n - 1, Math.floor((z - b.z0) / b.cell)));
  b.items[j * b.n + i].push(id);
}
/** every id in the cells that touch the rectangle (with a margin of one cell) */
function bucketQuery(b: Buckets, x0: number, z0: number, x1: number, z1: number, out: (id: number) => void) {
  const i0 = Math.max(0, Math.floor((x0 - b.x0) / b.cell) - 1), i1 = Math.min(b.n - 1, Math.floor((x1 - b.x0) / b.cell) + 1);
  const j0 = Math.max(0, Math.floor((z0 - b.z0) / b.cell) - 1), j1 = Math.min(b.n - 1, Math.floor((z1 - b.z0) / b.cell) + 1);
  for (let j = j0; j <= j1; j++) for (let i = i0; i <= i1; i++) for (const id of b.items[j * b.n + i]) out(id);
}

/** contour segments through a height grid (marching squares); levels(h) lists the levels a cell might cross */
function contour(Hg: Float32Array, G: number, x0: number, z0: number, cell: number, levels: number[], onSeg: (x1: number, z1: number, x2: number, z2: number, level: number) => void) {
  const pts: number[] = [];
  for (let j = 0; j < G; j++) for (let i = 0; i < G; i++) {
    const o = j * (G + 1) + i;
    const a = Hg[o], b = Hg[o + 1], c = Hg[o + G + 2], d = Hg[o + G + 1]; // tl, tr, br, bl
    const lo = Math.min(a, b, c, d), hi = Math.max(a, b, c, d);
    for (let li = 0; li < levels.length; li++) {
      const L = levels[li];
      if (L <= lo || L > hi) continue;
      pts.length = 0;
      const X = x0 + i * cell, Z = z0 + j * cell;
      const edge = (h1: number, h2: number, ax: number, az: number, bx: number, bz: number) => {
        if ((h1 < L) !== (h2 < L)) { const t = (L - h1) / (h2 - h1); pts.push(X + (ax + (bx - ax) * t) * cell, Z + (az + (bz - az) * t) * cell); }
      };
      edge(a, b, 0, 0, 1, 0); edge(b, c, 1, 0, 1, 1); edge(c, d, 1, 1, 0, 1); edge(d, a, 0, 1, 0, 0);
      if (pts.length >= 4) onSeg(pts[0], pts[1], pts[2], pts[3], li);
      if (pts.length >= 8) onSeg(pts[4], pts[5], pts[6], pts[7], li);
    }
  }
}

/** The valley's painted base (paper, colours, hill shading, water) and its ink lines (see the top of this file). */
export function paintValley(N: number, labels: MapLabel[]): MapSheet {
  const x0 = -SIZE / 2, z0 = -SIZE / 2, span = SIZE;
  const px = N / span; // pixels per metre
  const cv = document.createElement('canvas');
  cv.width = cv.height = N;
  const g = cv.getContext('2d')!;
  const rnd = seeded(4242);

  // ---- the ground: heights on a grid, read back smoothly for every pixel ----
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
  const img = g.createImageData(N, N);
  const d = img.data;
  const hRow = new Float32Array(N), hPrev = new Float32Array(N);
  const k = G / N;
  for (let y = 0; y < N; y++) {
    for (let x = 0; x < N; x++) hRow[x] = at(H, (x + 0.5) * k, (y + 0.5) * k);
    for (let x = 0; x < N; x++) {
      const h = hRow[x];
      const fx = (x + 0.5) * k, fz = (y + 0.5) * k;
      const grain = at(GRAIN, fx, fz) + (rnd() - 0.5) * 10;
      let r = 214 + grain, gg = 197 + grain, b = 158 + grain * 0.8;
      const hl = x > 0 ? hRow[x - 1] : h, hu = y > 0 ? hPrev[x] : h;
      if (h < WATER_Y) {
        // water: an ink-washed slate, darker in the deep middle
        const depth = Math.min(1, (WATER_Y - h) / 1.9);
        r = 150 - depth * 46 + grain * 0.4; gg = 160 - depth * 40 + grain * 0.4; b = 150 - depth * 24 + grain * 0.3;
      } else {
        // land: an olive wash in the thick woods, bare brown on the hills, pale ash on the peaks
        const wood = at(WOOD, fx, fz);
        r -= wood * 22; gg -= wood * 12; b -= wood * 26;
        const hill = Math.max(0, Math.min(1, (h - 2.5) / 9));
        r -= hill * 38; gg -= hill * 44; b -= hill * 42;
        const peak = Math.max(0, Math.min(1, (h - 15) / 10));
        r += peak * 46; gg += peak * 48; b += peak * 52;
        // hill shading: light from the north-west, steep slopes exaggerated so the shapes read at a glance
        const lit = (-(h - hl) * px - (h - hu) * px) * 0.35;
        const s = Math.max(-0.42, Math.min(0.3, lit * 0.6));
        r *= 1 + s; gg *= 1 + s; b *= 1 + s;
      }
      const o = (y * N + x) * 4;
      d[o] = clamp(r); d[o + 1] = clamp(gg); d[o + 2] = clamp(b); d[o + 3] = 255;
    }
    hPrev.set(hRow);
  }
  g.putImageData(img, 0, 0);
  // the arena floor, old stains, and the edges of the world burnt dark
  g.fillStyle = 'rgba(120, 104, 84, 0.35)';
  g.beginPath(); g.arc((ARENA.x - x0) * px, (ARENA.z - z0) * px, (ARENA.r - 1.5) * px, 0, Math.PI * 2); g.fill();
  for (let i = 0; i < 6; i++) {
    const sx = rnd() * N, sy = rnd() * N, sr = N * (0.04 + rnd() * 0.08);
    const st = g.createRadialGradient(sx, sy, sr * 0.6, sx, sy, sr);
    st.addColorStop(0, 'rgba(110, 72, 30, 0.04)'); st.addColorStop(0.92, 'rgba(110, 72, 30, 0.12)'); st.addColorStop(1, 'rgba(110, 72, 30, 0)');
    g.fillStyle = st; g.beginPath(); g.arc(sx, sy, sr, 0, Math.PI * 2); g.fill();
  }
  const burn = g.createRadialGradient(N / 2, N / 2, N * 0.38, N / 2, N / 2, N * 0.74);
  burn.addColorStop(0, 'rgba(60, 36, 16, 0)'); burn.addColorStop(0.7, 'rgba(60, 36, 16, 0.28)'); burn.addColorStop(1, 'rgba(30, 16, 6, 0.75)');
  g.fillStyle = burn; g.fillRect(0, 0, N, N);

  // ---- the ink lines ----
  // contours every 2.2 m (every fifth one heavier) on a ~1 m grid; the bank and three ripple lines in the water
  const step = Math.max(1, Math.round(G / span));
  const Gc = Math.floor(G / step), cc = cell * step;
  const Hc = new Float32Array((Gc + 1) * (Gc + 1));
  for (let j = 0; j <= Gc; j++) for (let i = 0; i <= Gc; i++) Hc[j * (Gc + 1) + i] = H[(j * step) * (G + 1) + i * step];
  const lv: number[] = []; for (let L = 2.2; L < 60; L += 2.2) lv.push(L);
  const cs: number[] = [], hv: number[] = [], cB = buckets(x0, z0, span);
  contour(Hc, Gc, x0, z0, cc, lv, (a, b2, c, e, li) => { bucketAdd(cB, (a + c) / 2, (b2 + e) / 2, hv.length); cs.push(a, b2, c, e); hv.push((li + 1) % 5 === 0 ? 1 : 0); });
  const ws: number[] = [], bk: number[] = [], wB = buckets(x0, z0, span);
  contour(Hc, Gc, x0, z0, cc, [WATER_Y - 1.26, WATER_Y - 0.84, WATER_Y - 0.42, WATER_Y], (a, b2, c, e, li) => { bucketAdd(wB, (a + c) / 2, (b2 + e) / 2, bk.length); ws.push(a, b2, c, e); bk.push(li === 3 ? 1 : 0); });
  const tB = buckets(x0, z0, span), rB = buckets(x0, z0, span);
  for (let i = 0; i < mapTrees.length; i += 4) bucketAdd(tB, mapTrees[i], mapTrees[i + 1], i);
  for (let i = 0; i < mapRocks.length; i += 3) bucketAdd(rB, mapRocks[i], mapRocks[i + 1], i);
  const north: Array<[number, number]> = [];
  for (let z = -73; z <= 66; z += 1) north.push([pathX(z), z]);
  const ring: Array<[number, number]> = [];
  for (let a = 0; a <= 72; a++) ring.push([VILLAGE.x + Math.cos((a / 72) * Math.PI * 2) * 12, VILLAGE.z + Math.sin((a / 72) * Math.PI * 2) * 12]);
  // the small things: every round collider that is not a tree or a rock
  const taken = new Set<string>();
  for (let i = 0; i < mapTrees.length; i += 4) taken.add(`${mapTrees[i].toFixed(2)},${mapTrees[i + 1].toFixed(2)}`);
  for (let i = 0; i < mapRocks.length; i += 3) taken.add(`${mapRocks[i].toFixed(2)},${mapRocks[i + 1].toFixed(2)}`);
  const props = mapCircles.filter((c) => !taken.has(`${c.x.toFixed(2)},${c.z.toFixed(2)}`)).map((c) => ({ x: c.x, z: c.z, r: c.r }));
  const pB = buckets(x0, z0, span);
  props.forEach((p, i) => bucketAdd(pB, p.x, p.z, i));
  const vec: MapVec = {
    contours: new Float32Array(cs), heavy: new Uint8Array(hv), cB,
    water: new Float32Array(ws), bank: new Uint8Array(bk), wB, tB, rB, props, pB,
    roads: [{ pts: north, w: 2.6 }, { pts: ring, w: 2.4 }],
    boxes: mapBoxes, labels,
  };
  return { img: cv, x0, z0, span, paper: '#3a2a1c', vec };
}

/** more small things for the map (props placed outside world.ts) */
export function addMapProps(sh: MapSheet, list: ReadonlyArray<{ x: number; z: number; r: number }>) {
  const v = sh.vec; if (!v) return;
  for (const p of list) { bucketAdd(v.pB, p.x, p.z, v.props.length); v.props.push({ x: p.x, z: p.z, r: p.r }); }
}
const hash2 = (i: number, j: number) => { let h = (Math.imul(i, 374761393) + Math.imul(j, 668265263)) | 0; h = Math.imul(h ^ (h >>> 13), 1274126177); return ((h ^ (h >>> 16)) >>> 0) / 4294967295; };

/** Draws the valley's ink lines for a view. zoom: how far in (1 = the whole sheet); names: draw the region names. */
export function drawInk(g: CanvasRenderingContext2D, sh: MapSheet, cam: MapCam, zoom: number, names: boolean) {
  const v = sh.vec; if (!v) return;
  const m = cam.S / cam.span; // canvas pixels per metre
  const vx1 = cam.x0 + cam.span, vz1 = cam.z0 + cam.span;
  const X = (x: number) => (x - cam.x0) * m, Z = (z: number) => (z - cam.z0) * m;
  const u = cam.S / 300;
  const inView = (x: number, z: number, pad: number) => x > cam.x0 - pad && x < vx1 + pad && z > cam.z0 - pad && z < vz1 + pad;
  g.save();
  g.lineCap = 'round'; g.lineJoin = 'round';
  // on a hand-painted sheet the art already shows the land: only the names go on top
  if (!sh.painted) {
  // contours: faint ones only once you are close enough to tell them apart
  const lightA = sm(2.2, 5, m) * 0.32, heavyA = 0.55;
  const segs = (A: Float32Array, B: Buckets, pick: (id: number) => boolean) => {
    g.beginPath();
    bucketQuery(B, cam.x0, cam.z0, vx1, vz1, (id) => { if (!pick(id)) return; const o = id * 4; g.moveTo(X(A[o]), Z(A[o + 1])); g.lineTo(X(A[o + 2]), Z(A[o + 3])); });
    g.stroke();
  };
  g.strokeStyle = `rgba(70, 50, 34, ${heavyA})`; g.lineWidth = Math.max(1, 0.16 * m);
  segs(v.contours, v.cB, (id) => v.heavy[id] === 1);
  if (lightA > 0.01) { g.strokeStyle = `rgba(70, 50, 34, ${lightA})`; g.lineWidth = Math.max(0.8, 0.09 * m); segs(v.contours, v.cB, (id) => v.heavy[id] === 0); }
  // water: ripple lines that follow the banks, then the bank itself in heavy ink
  g.strokeStyle = 'rgba(40, 52, 54, 0.45)'; g.lineWidth = Math.max(0.8, 0.08 * m);
  segs(v.water, v.wB, (id) => v.bank[id] === 0);
  g.strokeStyle = '#33281e'; g.lineWidth = Math.max(1.4, 0.22 * m);
  segs(v.water, v.wB, (id) => v.bank[id] === 1);

  // up close: grass ticks on the flats and hachure strokes down the slopes, one per 2 m cell, always the same
  if (m > 8) {
    const a = sm(8, 13, m), c = 2;
    g.strokeStyle = `rgba(70, 54, 36, ${0.45 * a})`; g.lineWidth = Math.max(0.7, 0.07 * m);
    g.beginPath();
    for (let j = Math.floor(cam.z0 / c); j <= Math.ceil(vz1 / c); j++) for (let i = Math.floor(cam.x0 / c); i <= Math.ceil(vx1 / c); i++) {
      const r1 = hash2(i, j), r2 = hash2(j + 99, i - 7);
      const x = (i + r1) * c, z = (j + r2) * c;
      const h = height(x, z);
      if (h < WATER_Y + 0.15 || pathDist(x, z) < 2.2 || Math.hypot(x - ARENA.x, z - ARENA.z) < ARENA.r) continue;
      const sx = X(x), sy = Z(z);
      if (h > 3) { // a short stroke down the fall line, longer where it is steep
        const gx = height(x + 0.5, z) - h, gz = height(x, z + 0.5) - h, gl = Math.hypot(gx, gz);
        if (gl < 0.12) continue;
        const L = Math.min(1.4, gl * 1.6) * m;
        g.moveTo(sx, sy); g.lineTo(sx - (gx / gl) * L, sy - (gz / gl) * L);
      } else if (r1 < 0.55) { // a grass tuft: two or three ticks
        const w = 0.28 * m, hgt = 0.42 * m;
        g.moveTo(sx - w, sy); g.lineTo(sx - w * 0.6, sy - hgt * 0.8);
        g.moveTo(sx, sy); g.lineTo(sx, sy - hgt);
        if (r2 < 0.5) { g.moveTo(sx + w, sy); g.lineTo(sx + w * 0.6, sy - hgt * 0.8); }
      }
    }
    g.stroke();
  }

  // the arena: a dashed rune ring and the standing stones
  if (inView(ARENA.x, ARENA.z, ARENA.r + 4)) {
    g.strokeStyle = INK; g.globalAlpha = 0.6; g.lineWidth = Math.max(1, 0.3 * m);
    g.setLineDash([1.2 * m, 0.9 * m]); g.beginPath(); g.arc(X(ARENA.x), Z(ARENA.z), 14.2 * m, 0, Math.PI * 2); g.stroke(); g.setLineDash([]);
    g.globalAlpha = 1;
    for (let i = 0; i < 12; i++) {
      const a = (i / 12) * Math.PI * 2;
      if ((Math.abs(Math.sin(a)) < 0.01 && Math.cos(a) < 0) || Math.abs(a - Math.PI / 2) < 0.4) continue;
      const x = ARENA.x + Math.cos(a) * (ARENA.r - 1.5), z = ARENA.z + Math.sin(a) * (ARENA.r - 1.5);
      g.save(); g.translate(X(x), Z(z)); g.rotate(a);
      const w = Math.max(2, 1 * m), l = Math.max(2.4, 1.2 * m);
      g.fillStyle = '#5c5850'; g.strokeStyle = INK; g.lineWidth = Math.max(0.8, 0.15 * m);
      g.fillRect(-w / 2, -l / 2, w, l); g.strokeRect(-w / 2, -l / 2, w, l);
      if (m > 10) { g.fillStyle = '#ff7a1a'; g.fillRect(-w / 2 - 0.12 * m, -0.4 * m, 0.12 * m, 0.8 * m); }
      g.restore();
    }
  }

  // roads: a pale track between ink edges; wheel ruts once you are close
  for (const r of v.roads) {
    g.beginPath(); let started = false;
    for (const [x, z] of r.pts) { if (started) g.lineTo(X(x), Z(z)); else { g.moveTo(X(x), Z(z)); started = true; } }
    g.strokeStyle = 'rgba(42, 31, 22, 0.8)'; g.lineWidth = Math.max(3, (r.w + 0.8) * m); g.stroke();
    g.strokeStyle = '#dcc9a0'; g.lineWidth = Math.max(2, r.w * m); g.stroke();
    if (m > 8) {
      g.strokeStyle = 'rgba(120, 92, 60, 0.45)'; g.lineWidth = 0.12 * m;
      for (const side of [-0.55, 0.55]) {
        g.beginPath(); started = false;
        for (let i = 0; i < r.pts.length - 1; i++) {
          const [ax, az] = r.pts[i], [bx, bz] = r.pts[i + 1], dl = Math.hypot(bx - ax, bz - az) || 1, nx = -(bz - az) / dl * side, nz = (bx - ax) / dl * side;
          if (started) g.lineTo(X(ax + nx), Z(az + nz)); else { g.moveTo(X(ax + nx), Z(az + nz)); started = true; }
        }
        g.stroke();
      }
    } else {
      g.setLineDash([1.4 * m, 2.2 * m]); g.strokeStyle = 'rgba(120, 92, 60, 0.55)'; g.lineWidth = Math.max(1, 0.25 * m); g.stroke(); g.setLineDash([]);
    }
  }
  // the bridge: planks and two rails
  if (inView(0, (BRIDGE.z0 + BRIDGE.z1) / 2, 12)) {
    const bx = X(BRIDGE.x0), bz = Z(BRIDGE.z0 + 4), bw = (BRIDGE.x1 - BRIDGE.x0) * m, bh = (BRIDGE.z1 - BRIDGE.z0 - 8) * m;
    g.fillStyle = '#8a6844'; g.fillRect(bx, bz, bw, bh);
    g.strokeStyle = INK; g.lineWidth = Math.max(0.6, 0.1 * m);
    for (let y = bz + 0.8 * m; y < bz + bh; y += 0.8 * m) { g.beginPath(); g.moveTo(bx, y); g.lineTo(bx + bw, y); g.stroke(); }
    g.lineWidth = Math.max(1, 0.3 * m); g.strokeRect(bx, bz, bw, bh);
    if (m > 6) { g.fillStyle = '#4a3624'; g.fillRect(bx - 0.15 * m, bz - 0.5 * m, 0.3 * m, bh + m); g.fillRect(bx + bw - 0.15 * m, bz - 0.5 * m, 0.3 * m, bh + m); }
  }

  // rocks
  bucketQuery(v.rB, cam.x0, cam.z0, vx1, vz1, (i) => {
    const s = mapRocks[i + 2] * m * 0.75;
    if (s < 1.3) return;
    const x = X(mapRocks[i]), y = Z(mapRocks[i + 1]);
    g.fillStyle = '#9a9080'; g.strokeStyle = INK; g.lineWidth = Math.max(0.7, 0.12 * m);
    g.beginPath();
    for (let a = 0; a < 7; a++) { const ang = (a / 7) * Math.PI * 2 + i, rr = s * (0.72 + ((i * 7 + a * 13) % 5) * 0.08); g.lineTo(x + Math.cos(ang) * rr, y + Math.sin(ang) * rr * 0.8); }
    g.closePath(); g.fill(); g.stroke();
    if (s > 5) { g.fillStyle = 'rgba(255, 245, 220, 0.25)'; g.beginPath(); g.ellipse(x - s * 0.25, y - s * 0.25, s * 0.35, s * 0.2, -0.6, 0, Math.PI * 2); g.fill(); }
    g.fillStyle = 'rgba(42, 31, 22, 0.32)'; g.beginPath(); g.ellipse(x + s * 0.2, y + s * 0.35, s * 0.6, s * 0.2, 0, 0, Math.PI * 2); g.fill();
  });

  // the small things, once they are big enough to see
  if (m > 3.5) bucketQuery(v.pB, cam.x0, cam.z0, vx1, vz1, (id) => {
    const p = v.props[id], x = X(p.x), y = Z(p.z), r = p.r * m;
    g.strokeStyle = INK; g.lineWidth = Math.max(0.7, 0.1 * m);
    if (p.r >= 1.0 && Math.hypot(p.x - VILLAGE.x, p.z - VILLAGE.z) < 2) { // the well
      g.fillStyle = '#8a8478'; g.beginPath(); g.arc(x, y, r, 0, Math.PI * 2); g.fill(); g.stroke();
      g.fillStyle = '#3a4a4e'; g.beginPath(); g.arc(x, y, r * 0.6, 0, Math.PI * 2); g.fill(); g.stroke();
      if (m > 10) { g.strokeStyle = '#4a3624'; g.lineWidth = 0.18 * m; g.beginPath(); g.moveTo(x - r * 1.1, y); g.lineTo(x + r * 1.1, y); g.stroke(); }
    } else if (p.r < 0.32) { // a post or lantern: warm light around it up close
      if (m > 9) { const gl = g.createRadialGradient(x, y, 0, x, y, 2.2 * m); gl.addColorStop(0, 'rgba(255, 180, 90, 0.35)'); gl.addColorStop(1, 'rgba(255, 180, 90, 0)'); g.fillStyle = gl; g.beginPath(); g.arc(x, y, 2.2 * m, 0, Math.PI * 2); g.fill(); }
      g.fillStyle = '#3a2c20'; g.beginPath(); g.arc(x, y, Math.max(1.2, 0.28 * m), 0, Math.PI * 2); g.fill();
    } else if (p.r < 0.7) { // a grave marker, a cross, a barrel
      const w = Math.max(1.6, 0.6 * m), h = Math.max(2.2, 0.9 * m);
      g.fillStyle = '#7d776c'; g.beginPath(); g.roundRect(x - w / 2, y - h / 2, w, h, w * 0.4); g.fill(); g.stroke();
    } else { // a standing stone, a boulder, a big crate
      g.fillStyle = '#8a8274'; g.beginPath(); g.arc(x, y, r * 0.9, 0, Math.PI * 2); g.fill(); g.stroke();
      if (m > 10) { g.fillStyle = 'rgba(255, 245, 220, 0.25)'; g.beginPath(); g.arc(x - r * 0.25, y - r * 0.25, r * 0.35, 0, Math.PI * 2); g.fill(); }
    }
  });

  // trees, back to front so nearer marks overlap farther ones; simple at a distance, drawn out up close
  const ids: number[] = [];
  bucketQuery(v.tB, cam.x0 - 3, cam.z0 - 3, vx1 + 3, vz1 + 3, (i) => ids.push(i));
  ids.sort((a, b) => mapTrees[a + 1] - mapTrees[b + 1]);
  const lw = Math.max(0.7, 0.12 * m);
  for (const i of ids) {
    const x = X(mapTrees[i]), y = Z(mapTrees[i + 1]);
    const kind = mapTrees[i + 2], s = Math.max(1.6 * u, mapTrees[i + 3] * m);
    g.fillStyle = 'rgba(42, 31, 22, 0.22)';
    g.beginPath(); g.ellipse(x + s * 0.5, y + s * 0.22, s * 0.8, s * 0.38, 0, 0, Math.PI * 2); g.fill();
    g.strokeStyle = INK; g.lineWidth = lw;
    if (kind === 1) { // pine: stacked tiers, lit on the north-west side
      const tiers = s > 14 ? 3 : 1;
      for (let t = 0; t < tiers; t++) {
        const top = y - s * (1.75 - t * 0.42), base = y + s * (0.2 - (tiers - 1 - t) * 0.33), w = s * (0.45 + t * 0.12) * (tiers === 1 ? 1.4 : 1);
        g.fillStyle = '#3f4a38';
        g.beginPath(); g.moveTo(x, top); g.lineTo(x + w, base); g.lineTo(x - w, base); g.closePath(); g.fill(); g.stroke();
        g.fillStyle = 'rgba(214, 196, 156, 0.22)';
        g.beginPath(); g.moveTo(x, top); g.lineTo(x - w, base); g.lineTo(x - w * 0.15, base); g.closePath(); g.fill();
      }
      if (s > 14) { g.fillStyle = '#3a2c20'; g.fillRect(x - s * 0.06, y + s * 0.2, s * 0.12, s * 0.18); }
    } else if (kind === 2) { // dead tree: a crooked trunk with bare forks (more forks up close)
      g.strokeStyle = '#3a2c20'; g.lineWidth = Math.max(1, s * 0.1);
      g.beginPath(); g.moveTo(x, y + s * 0.2); g.lineTo(x + s * 0.08, y - s * 0.9);
      g.moveTo(x + s * 0.05, y - s * 0.45); g.lineTo(x - s * 0.45, y - s * 1.05);
      g.moveTo(x + s * 0.07, y - s * 0.65); g.lineTo(x + s * 0.5, y - s * 1.15);
      g.moveTo(x + s * 0.08, y - s * 0.9); g.lineTo(x + s * 0.02, y - s * 1.35);
      g.stroke();
      if (s > 12) {
        g.lineWidth = Math.max(0.8, s * 0.05); g.beginPath();
        g.moveTo(x - s * 0.3, y - s * 0.84); g.lineTo(x - s * 0.55, y - s * 0.85);
        g.moveTo(x - s * 0.4, y - s * 0.95); g.lineTo(x - s * 0.36, y - s * 1.25);
        g.moveTo(x + s * 0.35, y - s * 0.97); g.lineTo(x + s * 0.62, y - s * 0.98);
        g.moveTo(x + s * 0.42, y - s * 1.07); g.lineTo(x + s * 0.4, y - s * 1.32);
        g.stroke();
      }
    } else { // round tree: a puffy crown with a lit side
      g.fillStyle = '#5e6a44';
      g.beginPath(); g.arc(x, y - s * 0.6, s * 0.7, 0, Math.PI * 2); g.fill(); g.stroke();
      g.fillStyle = 'rgba(214, 196, 156, 0.25)'; g.beginPath(); g.arc(x - s * 0.2, y - s * 0.8, s * 0.3, 0, Math.PI * 2); g.fill();
    }
  }

  // buildings: a hip roof lit from the north-west; tiles and a chimney up close
  for (const b of v.boxes) {
    if (!inView((b.x0 + b.x1) / 2, (b.z0 + b.z1) / 2, 8)) continue;
    const a = X(b.x0), c = Z(b.z0), w = (b.x1 - b.x0) * m, h = (b.z1 - b.z0) * m;
    if (w < 2 || h < 2) continue;
    g.fillStyle = 'rgba(42, 31, 22, 0.32)'; g.fillRect(a + 0.6 * m, c + 0.6 * m, w, h);
    const wide = w >= h, inset = (wide ? h : w) / 2;
    // ridge from r0 to r1; four roof faces
    const r0x = wide ? a + inset : a + w / 2, r0y = wide ? c + h / 2 : c + inset, r1x = wide ? a + w - inset : a + w / 2, r1y = wide ? c + h / 2 : c + h - inset;
    const face = (pts: number[], col: string) => { g.fillStyle = col; g.beginPath(); g.moveTo(pts[0], pts[1]); for (let p = 2; p < pts.length; p += 2) g.lineTo(pts[p], pts[p + 1]); g.closePath(); g.fill(); };
    face([a, c, a + w, c, r1x, r1y, r0x, r0y], '#9a6646');       // north, lit
    face([a, c, r0x, r0y, a, c + h], '#8c5a3c');                   // west
    face([a + w, c, a + w, c + h, r1x, r1y], '#6e4630');           // east
    face([a, c + h, r0x, r0y, r1x, r1y, a + w, c + h], '#5e3c28'); // south, in shade
    g.strokeStyle = INK; g.lineWidth = Math.max(0.8, 0.12 * m);
    g.beginPath(); g.moveTo(a, c); g.lineTo(r0x, r0y); g.lineTo(a, c + h); g.moveTo(a + w, c); g.lineTo(r1x, r1y); g.lineTo(a + w, c + h); g.moveTo(r0x, r0y); g.lineTo(r1x, r1y); g.stroke();
    if (m > 16) { // roof tiles
      g.strokeStyle = 'rgba(42, 31, 22, 0.35)'; g.lineWidth = 0.05 * m; g.beginPath();
      for (let t = 0.5 * m; t < inset; t += 0.5 * m) {
        if (wide) { g.moveTo(a + t, c + t); g.lineTo(a + w - t, c + t); g.moveTo(a + t, c + h - t); g.lineTo(a + w - t, c + h - t); }
        else { g.moveTo(a + t, c + t); g.lineTo(a + t, c + h - t); g.moveTo(a + w - t, c + t); g.lineTo(a + w - t, c + h - t); }
      }
      g.stroke();
      g.fillStyle = '#5a524a'; g.strokeStyle = INK; g.lineWidth = 0.08 * m;
      g.fillRect(a + w * 0.72, c + h * 0.25, 0.6 * m, 0.6 * m); g.strokeRect(a + w * 0.72, c + h * 0.25, 0.6 * m, 0.6 * m);
    }
    g.strokeStyle = INK; g.lineWidth = Math.max(1, 0.25 * m); g.strokeRect(a, c, w, h);
  }

  } // end of the hand-drawn land
  // names: the regions fade as you zoom in (the marks' own names take over), the river along its bend
  if (names) {
    const fade = 1 - sm(2.2, 3.6, zoom);
    if (fade > 0.02) for (const l of v.labels) {
      if (!inView(l.x, l.z, 30)) continue;
      inkText(g, l.text, X(l.x), Z(l.z), l.size * u * 0.36, { spread: (l.spread ?? 0) * u * 0.36, alpha: Math.min(1, (l.alpha ?? 1) * (sh.painted ? 1.35 : 1)) * fade, italic: l.italic });
    }
    const size = 10 * u;
    g.font = `italic 700 ${size}px ${FONT}`; g.textAlign = 'center'; g.textBaseline = 'middle';
    const name = 'SILVERRUN RIVER';
    const total = [...name].reduce((s, ch) => s + g.measureText(ch).width / m + 0.35 * u / m * 4, 0);
    // put the name over the middle of whatever stretch of river is in view
    const vx = Math.max(cam.x0, -100), wx = Math.min(vx1, 100);
    if (wx - vx > total * 1.1 && inView((vx + wx) / 2, 20, 10)) {
      let x = (vx + wx) / 2 - total / 2 + (Math.abs((vx + wx) / 2) < 8 ? 20 : 0);
      for (const ch of name) {
        const z = riverZ(x), ang = Math.atan2(riverZ(x + 0.5) - riverZ(x - 0.5), 1);
        g.save(); g.translate(X(x), Z(z)); g.rotate(ang);
        g.lineWidth = size * 0.22; g.strokeStyle = 'rgba(160, 172, 164, 0.9)'; g.strokeText(ch, 0, 0);
        g.fillStyle = '#1e2a2c'; g.fillText(ch, 0, 0); g.restore();
        x += g.measureText(ch).width / m + 0.35 * u / m * 4;
      }
    }
  }
  g.restore();
}

/** a scale bar in round metres, a small compass and the double rule around a map canvas (screen space) */
export function drawFrame(g: CanvasRenderingContext2D, cam: MapCam, opts: { compass: boolean; scale: boolean }) {
  const S = cam.S, m = S / cam.span, u = S / 300;
  if (opts.scale) {
    const want = (S * 0.22) / m;
    const nice = [5, 10, 20, 25, 50, 100].reduce((p, c) => (Math.abs(c - want) < Math.abs(p - want) ? c : p));
    const bw = nice * m, sx = S - bw - 14 * u, sy = S - 14 * u;
    g.fillStyle = 'rgba(214, 196, 156, 0.75)'; g.fillRect(sx - 5 * u, sy - 15 * u, bw + 10 * u, 21 * u);
    g.fillStyle = INK; g.fillRect(sx, sy, bw / 2, 3 * u); g.strokeStyle = INK; g.lineWidth = u; g.strokeRect(sx, sy, bw, 3 * u);
    inkText(g, `${nice} PACES`, sx + bw / 2, sy - 6 * u, 9 * u, { spread: 1.2 * u, halo: 'rgba(0,0,0,0)' });
  }
  if (opts.compass) compass(g, 26 * u, S - 30 * u, 16 * u);
  g.strokeStyle = INK; g.globalAlpha = 0.8;
  g.lineWidth = S * 0.004; g.strokeRect(S * 0.006, S * 0.006, S * 0.988, S * 0.988);
  g.globalAlpha = 1;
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
export function paintHollow(N: number, cave: { x: number; z: number; r: number }, path: Array<[number, number]>, half: number, spots: Array<{ text: string; x: number; z: number; kind: 'shrine' | 'forge' | 'exit'; dx?: number; dy?: number }>, art?: HTMLImageElement): MapSheet {
  const x0 = cave.x - 46, z0 = 250, span = 92;
  const px = N / span;
  const cv = document.createElement('canvas');
  cv.width = cv.height = N;
  const g = cv.getContext('2d')!;
  const rnd = seeded(91);
  const P = (x: number, z: number): [number, number] => [(x - x0) * px, (z - z0) * px];
  const [hx, hz] = P(cave.x, cave.z);
  if (art) { g.imageSmoothingQuality = 'high'; g.drawImage(art, 0, 0, N, N); } else {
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
  } // end of the hand-drawn cave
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
