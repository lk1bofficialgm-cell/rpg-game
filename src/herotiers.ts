// Armour tiers for the rust-knight hero: one model, repainted per tier when it loads.
//
// How it works: the hero's texture is a patchwork atlas (hundreds of little islands), so colour alone cannot tell
// skin from a tan plate highlight, or silver hair from steel. So the mesh itself is drawn into the atlas first:
// every texel learns which part of the body it sits on (how much it belongs to the head bones, and where it is in
// space). Head texels are left alone (skin, hair, eyes) unless they are scarf-red; everything else is repainted by
// brightness through a per-tier colour ramp, which keeps all the painted detail and never speckles.
import * as THREE from 'three';

/** Names shown to the player for each armour tier (0 = starter). */
export const HERO_TIERS = [
  { name: 'Rust-Clad Scavenger', note: 'Plate pried off the dead · Find better armor to change your bearing' },
  { name: 'Iron-Bound', note: 'Magic armor · Oiled cold iron, the rust scoured off' },
  { name: 'Oathkeeper', note: 'Rare armor · Blackened steel, crimson and bone' },
  { name: 'Ember-Forged', note: 'Legendary armor · Soot-black plate that still burns' },
];

type Stop = [number, number, number, number]; // position 0..1, then r g b (0..255)
/** A 256-step colour ramp from a few stops. */
function ramp(stops: Stop[]): Uint8Array {
  const lut = new Uint8Array(256 * 3);
  for (let i = 0; i < 256; i++) {
    const t = i / 255;
    let k = 0;
    while (k < stops.length - 2 && t > stops[k + 1][0]) k++;
    const a = stops[k], b = stops[k + 1];
    const f = Math.min(1, Math.max(0, (t - a[0]) / Math.max(1e-6, b[0] - a[0])));
    for (let c = 0; c < 3; c++) lut[i * 3 + c] = Math.round(a[c + 1] + (b[c + 1] - a[c + 1]) * f);
  }
  return lut;
}
const sstep = (a: number, b: number, x: number) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };

interface Look {
  plate: Uint8Array; // armour ramp, by brightness of the original paint
  cloth: Uint8Array; // scarf / tabard ramp
  rust: number;      // how much of the original orange rust shows through (0..1)
  ember: boolean;    // glowing cracks and edges
  /** worn-pale trim on the broad plate edges (only where the paint is bright over an area, never on single texels) */
  trim?: [number, number, number];
}
const LOOKS: Record<number, Look> = {
  // 1: oiled dark iron. Cold grey-blue steel, only a breath of rust left, the scarf gone dull.
  1: {
    plate: ramp([[0, 5, 8, 13], [0.2, 18, 25, 36], [0.45, 40, 54, 72], [0.7, 72, 92, 116], [0.9, 108, 130, 152], [1, 156, 176, 194]]),
    cloth: ramp([[0, 10, 9, 12], [0.35, 50, 40, 46], [0.7, 96, 76, 78], [1, 140, 116, 112]]),
    rust: 0.3, ember: false,
  },
  // 2: blackened steel, every edge picked out in bone white, the cloth a deep wet crimson.
  //    (the bone used to come from the top of the ramp, which turned every bright fleck of paint into a pale speck)
  2: {
    plate: ramp([[0, 6, 6, 8], [0.3, 20, 20, 27], [0.55, 40, 39, 48], [0.78, 64, 61, 69], [1, 96, 90, 92]]),
    cloth: ramp([[0, 18, 3, 6], [0.3, 92, 8, 16], [0.6, 150, 22, 28], [1, 196, 70, 58]]),
    rust: 0, ember: false, trim: [150, 138, 114],
  },
  // 3: ember-forged. Soot-black plate; the cracks and edges still glow from the forge.
  3: {
    plate: ramp([[0, 7, 6, 6], [0.25, 19, 17, 15], [0.5, 37, 32, 28], [0.75, 64, 53, 44], [1, 104, 86, 68]]),
    cloth: ramp([[0, 8, 3, 3], [0.4, 46, 12, 8], [0.75, 96, 28, 12], [1, 150, 52, 20]]),
    rust: 0, ember: true,
  },
};
const EMBER = ramp([[0, 40, 6, 2], [0.3, 150, 30, 5], [0.55, 240, 92, 14], [0.8, 255, 170, 56], [1, 255, 232, 150]]);
/** How much brighter than plain paint the hottest ember texels shine (the emissive strength of the tier-3 material). */
const EMBER_BOOST = 1.9;

// ---- small 3D noise (in body space, so patterns run straight across texture seams) -------------------------
function hash(ix: number, iy: number, iz: number): number {
  let n = (Math.imul(ix, 374761393) + Math.imul(iy, 668265263) + Math.imul(iz, 1274126177)) | 0;
  n = Math.imul(n ^ (n >>> 13), 1274126177);
  return (n ^ (n >>> 16)) >>> 0;
}
function vnoise(x: number, y: number, z: number): number {
  const ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z);
  let fx = x - ix, fy = y - iy, fz = z - iz;
  fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
  const h = (a: number, b: number, c: number) => (hash(ix + a, iy + b, iz + c) & 0xffff) / 65535;
  const x00 = h(0, 0, 0) + (h(1, 0, 0) - h(0, 0, 0)) * fx, x10 = h(0, 1, 0) + (h(1, 1, 0) - h(0, 1, 0)) * fx;
  const x01 = h(0, 0, 1) + (h(1, 0, 1) - h(0, 0, 1)) * fx, x11 = h(0, 1, 1) + (h(1, 1, 1) - h(0, 1, 1)) * fx;
  const y0 = x00 + (x10 - x00) * fy, y1 = x01 + (x11 - x01) * fy;
  return y0 + (y1 - y0) * fz;
}
/** Cracked-plate pattern: distance to the nearest wall between random cells (0 on a crack, growing inside a plate). */
function cracks(x: number, y: number, z: number): number {
  const ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z);
  let f1 = 9, f2 = 9;
  for (let a = -1; a <= 1; a++) for (let b = -1; b <= 1; b++) for (let c = -1; c <= 1; c++) {
    const n = hash(ix + a, iy + b, iz + c);
    const dx = ix + a + (n & 1023) / 1023 - x, dy = iy + b + ((n >>> 10) & 1023) / 1023 - y, dz = iz + c + ((n >>> 20) & 1023) / 1023 - z;
    const d = dx * dx + dy * dy + dz * dz;
    if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
  }
  return Math.sqrt(f2) - Math.sqrt(f1);
}

// ---- the mesh drawn into its own texture atlas -------------------------------------------------------------
interface Raster { src: Int32Array; head: Float32Array; pos: Float32Array }
function rasterise(mesh: THREE.SkinnedMesh, w: number, h: number, flipY: boolean): Raster | null {
  const geo = mesh.geometry, uv = geo.attributes.uv, si = geo.attributes.skinIndex, sw = geo.attributes.skinWeight, idx = geo.index;
  if (!uv || !si || !sw || !idx || !mesh.skeleton) return null;
  const n = uv.count;
  const headBone = mesh.skeleton.bones.map((b) => /^(head|head_end|headfront)$/i.test(b.name));
  if (!headBone.some(Boolean)) return null;
  const vh = new Float32Array(n), vp = new Float32Array(n * 3), px = new Float32Array(n), py = new Float32Array(n);
  const v = new THREE.Vector3();
  let y0 = Infinity, y1 = -Infinity;
  for (let i = 0; i < n; i++) {
    let hw = 0, tw = 0;
    for (let k = 0; k < 4; k++) { const wk = sw.getComponent(i, k); tw += wk; if (headBone[si.getComponent(i, k)]) hw += wk; }
    vh[i] = tw > 0 ? hw / tw : 0;
    mesh.getVertexPosition(i, v).applyMatrix4(mesh.matrixWorld);
    vp[i * 3] = v.x; vp[i * 3 + 1] = v.y; vp[i * 3 + 2] = v.z;
    if (v.y < y0) y0 = v.y; if (v.y > y1) y1 = v.y;
    px[i] = uv.getX(i) * w - 0.5;
    py[i] = (flipY ? 1 - uv.getY(i) : uv.getY(i)) * h - 0.5;
  }
  const sc = 1 / Math.max(1e-6, y1 - y0); // body space: feet 0, top of the hair 1
  for (let i = 0; i < n; i++) { vp[i * 3] *= sc; vp[i * 3 + 1] = (vp[i * 3 + 1] - y0) * sc; vp[i * 3 + 2] *= sc; }

  const N = w * h;
  const ins = new Float32Array(N).fill(-1e9), head = new Float32Array(N), pos = new Float32Array(N * 3);
  for (let t = 0; t < idx.count; t += 3) {
    const a = idx.getX(t), b = idx.getX(t + 1), c = idx.getX(t + 2);
    const ax = px[a], ay = py[a], bx = px[b], by = py[b], cx = px[c], cy = py[c];
    const area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
    if (Math.abs(area) < 1e-7) continue;
    // height of the triangle over each edge: barycentric weight × height = distance to that edge in texels
    const ha = Math.abs(area) / Math.hypot(cx - bx, cy - by), hb = Math.abs(area) / Math.hypot(ax - cx, ay - cy), hc = Math.abs(area) / Math.hypot(bx - ax, by - ay);
    const xa = Math.max(0, Math.floor(Math.min(ax, bx, cx) - 1)), xb = Math.min(w - 1, Math.ceil(Math.max(ax, bx, cx) + 1));
    const ya = Math.max(0, Math.floor(Math.min(ay, by, cy) - 1)), yb = Math.min(h - 1, Math.ceil(Math.max(ay, by, cy) + 1));
    for (let y = ya; y <= yb; y++) for (let x = xa; x <= xb; x++) {
      let wa = ((bx - x) * (cy - y) - (cx - x) * (by - y)) / area, wb = ((cx - x) * (ay - y) - (ax - x) * (cy - y)) / area, wc = 1 - wa - wb;
      const d = Math.min(wa * ha, wb * hb, wc * hc);
      const i = y * w + x;
      if (d < -0.75 || d <= ins[i]) continue; // the texel most deeply inside a triangle wins; a small rim outside counts too
      ins[i] = d;
      wa = Math.max(0, wa); wb = Math.max(0, wb); wc = Math.max(0, wc);
      const s = 1 / (wa + wb + wc);
      wa *= s; wb *= s; wc *= s;
      head[i] = vh[a] * wa + vh[b] * wb + vh[c] * wc;
      for (let k = 0; k < 3; k++) pos[i * 3 + k] = vp[a * 3 + k] * wa + vp[b * 3 + k] * wb + vp[c * 3 + k] * wc;
    }
  }
  // texels in the gutters between islands take after the nearest painted texel (matters once the texture is shrunk)
  const src = new Int32Array(N).fill(-1), dist = new Uint16Array(N).fill(65535);
  for (let i = 0; i < N; i++) if (ins[i] > -1e8) { src[i] = i; dist[i] = 0; }
  const relax = (i: number, j: number, cost: number) => { const dj = dist[j] + cost; if (dj < dist[i]) { dist[i] = dj; src[i] = src[j]; } };
  for (let y = 0; y < h; y++) for (let x = 0; x < w; x++) {
    const i = y * w + x;
    if (dist[i] === 0) continue;
    if (x > 0) relax(i, i - 1, 2);
    if (y > 0) { relax(i, i - w, 2); if (x > 0) relax(i, i - w - 1, 3); if (x < w - 1) relax(i, i - w + 1, 3); }
  }
  for (let y = h - 1; y >= 0; y--) for (let x = w - 1; x >= 0; x--) {
    const i = y * w + x;
    if (dist[i] === 0) continue;
    if (x < w - 1) relax(i, i + 1, 2);
    if (y < h - 1) { relax(i, i + w, 2); if (x < w - 1) relax(i, i + w + 1, 3); if (x > 0) relax(i, i + w - 1, 3); }
  }
  return { src, head, pos };
}

/** Kept for the debug page: the painted canvases per tier (colour, then glow if the tier has one). */
export const tierCanvases = new Map<number, HTMLCanvasElement[]>();

/** Repaint the armour of a freshly loaded hero for this tier (0..3). Tier 0 keeps the model as generated. */
export function paintTier(inner: THREE.Object3D, tier: number): void {
  const look = LOOKS[tier];
  if (!look) return;
  try {
    let mesh: THREE.SkinnedMesh | null = null;
    inner.traverse((o) => { const m = o as THREE.SkinnedMesh; if (!mesh && m.isSkinnedMesh && (m.material as THREE.MeshStandardMaterial).map) mesh = m; });
    if (!mesh) return;
    const sm = mesh as THREE.SkinnedMesh, mt = sm.material as THREE.MeshStandardMaterial, old = mt.map!;
    const img = old.image as (CanvasImageSource & { width: number; height: number }) | undefined;
    if (!img || !img.width) return;
    const w = Math.min(1024, img.width), h = Math.min(1024, img.height);
    const cv = document.createElement('canvas');
    cv.width = w; cv.height = h;
    const ctx = cv.getContext('2d', { willReadFrequently: true });
    if (!ctx) return;
    ctx.drawImage(img, 0, 0, w, h);
    const id = ctx.getImageData(0, 0, w, h), px = id.data;
    const ra = rasterise(sm, w, h, old.flipY);
    if (!ra) return;

    // glow layer (tier 3): what the material adds on top of the lit paint. Plain texels carry the usual gentle lift.
    const lift = mt.emissive.r || 0.5;
    let glow: ImageData | null = null, half: Uint8Array | null = null;
    if (look.ember) {
      glow = ctx.createImageData(w, h);
      half = new Uint8Array(256);
      const k = lift / EMBER_BOOST;
      for (let i = 0; i < 256; i++) {
        const c = i / 255, lin = c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4), o = lin * k;
        half[i] = Math.round(255 * (o <= 0.0031308 ? o * 12.92 : 1.055 * Math.pow(o, 1 / 2.4) - 0.055));
      }
    }
    const { src, head, pos } = ra, N = w * h;
    // luminance averaged over a few texels (two box passes): broad bright plate edges stay bright, lone flecks fade out
    let blur: Float32Array | null = null;
    if (look.trim) {
      const a = new Float32Array(N), b = new Float32Array(N), R = 3;
      for (let i = 0; i < N; i++) a[i] = (0.299 * px[i * 4] + 0.587 * px[i * 4 + 1] + 0.114 * px[i * 4 + 2]) / 255;
      for (let y = 0; y < h; y++) { let acc = 0; for (let x = -R; x < w; x++) { if (x + R < w) acc += a[y * w + x + R]; if (x - R - 1 >= 0) acc -= a[y * w + x - R - 1]; if (x >= 0) b[y * w + x] = acc / (2 * R + 1); } }
      for (let x = 0; x < w; x++) { let acc = 0; for (let y = -R; y < h; y++) { if (y + R < h) acc += b[(y + R) * w + x]; if (y - R - 1 >= 0) acc -= b[(y - R - 1) * w + x]; if (y >= 0) a[y * w + x] = acc / (2 * R + 1); } }
      blur = a;
    }
    for (let i = 0; i < N; i++) {
      const o = i * 4, j = src[i] < 0 ? i : src[i];
      const r = px[o], g = px[o + 1], b = px[o + 2];
      const lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255;
      // scarf red: red far above green, and green no warmer than blue (rust and skin both lean orange)
      const cloth = sstep(0.4, 0.6, (r - 2 * g + b) / Math.max(r, 1)) * sstep(14, 40, r);
      const prot = sstep(0.3, 0.6, head[j]); // skin, hair, eyes
      const tp = Math.round(255 * Math.min(1, Math.max(0, (lum - 0.08) / 0.5))) * 3;
      const tc = Math.round(255 * Math.min(1, Math.max(0, (lum - 0.06) / 0.3))) * 3;
      let pr = look.plate[tp], pg = look.plate[tp + 1], pb = look.plate[tp + 2];
      if (look.trim && blur) {
        const t = sstep(0.36, 0.52, blur[i]) * sstep(0.38, 0.58, lum) * 0.8;
        pr += (look.trim[0] * (0.7 + 0.3 * lum) - pr) * t; pg += (look.trim[1] * (0.7 + 0.3 * lum) - pg) * t; pb += (look.trim[2] * (0.7 + 0.3 * lum) - pb) * t;
      }
      if (look.rust > 0) { // let the strongest orange rust stains show through
        const k = look.rust * sstep(0.5, 0.72, (r - b) / Math.max(r, 1)) * sstep(0.2, 0.4, lum);
        pr += (r * 0.85 - pr) * k; pg += (g * 0.8 - pg) * k; pb += (b * 0.8 - pb) * k;
      }
      let e = 0;
      if (look.ember) {
        const x = pos[j * 3], y = pos[j * 3 + 1], z = pos[j * 3 + 2];
        // blackened plate with thin cracks still burning (concept sheet, third figure): no molten patches, no lava skin.
        // Only some cracks are lit (crack mask), the hottest of them a little wider; no halo spreading over the plate.
        const heat = sstep(0.55, 0.75, vnoise(x * 3.4 + 7.1, y * 3.4 + 1.3, z * 3.4 + 4.7) * 0.75 + vnoise(x * 8 + 2.2, y * 8 + 9.1, z * 8) * 0.25);
        const wx = x + (vnoise(x * 30, y * 30, z * 30) - 0.5) * 0.02, wz = z + (vnoise(x * 30 + 50, y * 30, z * 30) - 0.5) * 0.02;
        const d = cracks(wx * 11, y * 11 + 3.3, wz * 11);
        const lit = sstep(0.4, 0.56, vnoise(x * 6 + 3.3, y * 6 + 8.8, z * 6 + 1.1));
        const line = (1 - sstep(0.01, 0.024 + 0.018 * heat, d)) * lit;
        const halo = (1 - sstep(0, 0.1, d)) * heat * lit;
        const edge = sstep(0.5, 0.8, (lum - 0.08) / 0.5) * 0.08 * heat; // a faint warmth on the hottest plate edges only
        e = Math.min(0.9, line * (0.55 + 0.45 * heat) + halo * 0.25 + edge);
      }
      const cr = look.cloth[tc], cg = look.cloth[tc + 1], cb = look.cloth[tc + 2];
      // armour everywhere but the head; scarf-red texels become cloth wherever they are
      let nr = pr + (r - pr) * prot, ng = pg + (g - pg) * prot, nb = pb + (b - pb) * prot;
      nr += (cr - nr) * cloth; ng += (cg - ng) * cloth; nb += (cb - nb) * cloth;
      if (glow && half) {
        e *= (1 - prot) * (1 - cloth * 0.65) * sstep(0.12, 0.3, pos[j * 3 + 1]); // boots and shins stay cold: they bloom into the ground otherwise
        const te = Math.round(255 * e) * 3, a = Math.min(1, e * 1.5);
        const er = EMBER[te], eg = EMBER[te + 1], eb = EMBER[te + 2];
        nr += (er - nr) * a * 0.9; ng += (eg - ng) * a * 0.9; nb += (eb - nb) * a * 0.9;
        const gd = glow.data;
        gd[o] = Math.max(half[Math.round(nr)], er * a); gd[o + 1] = Math.max(half[Math.round(ng)], eg * a); gd[o + 2] = Math.max(half[Math.round(nb)], eb * a); gd[o + 3] = 255;
      }
      px[o] = nr; px[o + 1] = ng; px[o + 2] = nb;
    }
    ctx.putImageData(id, 0, 0);

    const like = (c: HTMLCanvasElement) => {
      const t = new THREE.CanvasTexture(c);
      t.flipY = old.flipY; t.colorSpace = old.colorSpace; t.wrapS = old.wrapS; t.wrapT = old.wrapT;
      t.magFilter = old.magFilter; t.minFilter = old.minFilter; t.anisotropy = old.anisotropy; t.generateMipmaps = old.generateMipmaps;
      t.channel = old.channel; t.name = `${old.name || 'hero'}-tier${tier}`;
      t.needsUpdate = true;
      return t;
    };
    const paint = like(cv);
    const usedAsGlow = mt.emissiveMap === old;
    mt.map = paint;
    const made = [cv];
    if (glow) {
      const gc = document.createElement('canvas');
      gc.width = w; gc.height = h;
      gc.getContext('2d')!.putImageData(glow, 0, 0);
      mt.emissiveMap = like(gc);
      mt.emissive.setScalar(1);
      mt.emissiveIntensity = EMBER_BOOST;
      made.push(gc);
    } else if (usedAsGlow) mt.emissiveMap = paint;
    mt.needsUpdate = true;
    tierCanvases.set(tier, made);
  } catch (err) {
    console.warn('hero tier paint failed', err); // the hero simply keeps the look he was made with
  }
}

// ---- mage and scythe fighter: a cheap, honest look per armour tier --------------------------------------------
// Their bodies are not repainted like the warrior's plate (no atlas raster): only two kinds of texel change, found by
// colour alone. Dark low-colour cloth (the robe) takes a tier tint; pale low-colour trim (sash, wraps, bone) takes a
// tier tint too. The painted accents then glow stronger per tier (grips.ts accentTier), so better armour shows
// three ways: robe colour, trim colour, rune glow.
type Tint = { robe: [number, number, number]; trim: [number, number, number] };
const ACCENT_TIERS: Record<'ember' | 'teal', Tint[]> = {
  // Ash Mage: ash-grey wool → wine-dark pyre robes → soot-black with bronze trim
  ember: [
    { robe: [1, 1, 1], trim: [1, 1, 1] },
    { robe: [1.08, 1.06, 1.1], trim: [0.92, 0.9, 0.88] },
    { robe: [1.3, 0.82, 0.8], trim: [0.98, 0.9, 0.78] },
    { robe: [0.72, 0.66, 0.64], trim: [0.95, 0.72, 0.45] },
  ],
  // Gravewarden: grave-dirt wool → cold slate → deep sea-green with bone → black with pale verdigris trim
  teal: [
    { robe: [1, 1, 1], trim: [1, 1, 1] },
    { robe: [0.95, 1.02, 1.12], trim: [0.9, 0.94, 0.98] },
    { robe: [0.78, 1.05, 1.0], trim: [1.04, 1.0, 0.92] },
    { robe: [0.66, 0.72, 0.74], trim: [0.7, 0.95, 0.9] },
  ],
};
/** Tint the robe and trim of the mage / scythe fighter for this armour tier (0 changes nothing). Run before accentTier. */
export function tierAccent(inner: THREE.Object3D, accent: 'none' | 'ember' | 'teal', tier: number): void {
  if (accent === 'none' || tier <= 0) return;
  const T = ACCENT_TIERS[accent][Math.min(3, tier)];
  const done = new Map<THREE.Texture, THREE.Texture>();
  try {
    inner.traverse((ob) => {
      const m = ob as THREE.Mesh;
      if (!m.isMesh) return;
      const mt = m.material as THREE.MeshStandardMaterial, map = mt.map;
      const img = map?.image as (CanvasImageSource & { width: number; height: number }) | undefined;
      if (!map || !img || !img.width) return;
      let t = done.get(map);
      if (!t) {
        const w = Math.min(1024, img.width), h = Math.min(1024, img.height);
        const cv = document.createElement('canvas'); cv.width = w; cv.height = h;
        const g = cv.getContext('2d', { willReadFrequently: true });
        if (!g) return;
        g.drawImage(img, 0, 0, w, h);
        const d = g.getImageData(0, 0, w, h), px = d.data;
        for (let i = 0; i < px.length; i += 4) {
          const r = px[i], gr = px[i + 1], b = px[i + 2];
          const mx = Math.max(r, gr, b), mn = Math.min(r, gr, b), sat = mx > 0 ? (mx - mn) / mx : 0, lum = (0.299 * r + 0.587 * gr + 0.114 * b) / 255;
          const grey = 1 - sstep(0.22, 0.4, sat);
          const robe = grey * (1 - sstep(0.3, 0.45, lum)), trim = grey * sstep(0.42, 0.6, lum);
          for (let k = 0; k < 3; k++) px[i + k] = Math.min(255, px[i + k] * (1 + (T.robe[k] - 1) * robe + (T.trim[k] - 1) * trim));
        }
        g.putImageData(d, 0, 0);
        t = new THREE.CanvasTexture(cv);
        t.flipY = map.flipY; t.colorSpace = map.colorSpace; t.wrapS = map.wrapS; t.wrapT = map.wrapT;
        t.magFilter = map.magFilter; t.minFilter = map.minFilter; t.channel = map.channel; t.name = `${map.name || 'hero'}-tier${tier}`;
        done.set(map, t);
      }
      const glowWasPaint = mt.emissiveMap === map;
      mt.map = t;
      if (glowWasPaint) mt.emissiveMap = t;
      mt.needsUpdate = true;
    });
  } catch (err) {
    console.warn('hero tier accent failed', err);
  }
}
