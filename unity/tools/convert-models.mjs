// Rewrites the web game's models to plain glTF 2.0 binary for the Unity port.
//
//   cd <a folder whose node_modules has three and sharp>      (gltf-validator is used when present)
//   node /path/to/unity/tools/convert-models.mjs <web/public/models> <unity/Assets/Embervale/Resources> [--verify-only]
//
// What it does to every .glb (and nothing else; the JSON is otherwise copied key by key):
//   - EXT_meshopt_compression: buffer views are decoded;
//   - KHR_mesh_quantization: POSITION / NORMAL / TANGENT / TEXCOORD_n / COLOR_n / WEIGHTS_n (and morph targets) become
//     FLOAT, with exactly the numbers three.js reads from the packed file (BufferAttribute.getX → MathUtils.denormalize,
//     rounded to float32). JOINTS_n and indices keep their unsigned integer type;
//   - normalized animation outputs become FLOAT with three.js's own formula (value * (1 / 32767) ...);
//   - WebP textures become JPEG (quality 90, baseline) when the picture has no real alpha, PNG (lossless) when some
//     pixel is see-through; the size in pixels is kept; textures get a plain "source";
//   - every accessor gets its own tightly packed buffer view (no interleaving), one buffer, no extensions required.
// Nodes, names, hierarchy, skins, animations (keys and interpolation), materials, accessor order and vertex order are
// untouched: nothing is welded, pruned, reordered, resampled or flattened.
//
// Output:  <out>/Models/<name>.glb.bytes, <out>/Models/ai/<name>.glb.bytes, <out>/Gear/<name>.png.bytes, <out>/Gear/gear.json
// Then every output is verified against its input (see verifyFile below); the exit code is 1 when a check fails.
import fs from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';
import { pathToFileURL } from 'node:url';

const args = process.argv.slice(2).filter((a) => !a.startsWith('--'));
const flags = new Set(process.argv.slice(2).filter((a) => a.startsWith('--')));
if (args.length < 2) {
  console.error('usage: node convert-models.mjs <input models folder> <output Resources folder> [--verify-only] [--no-verify]');
  process.exit(2);
}
const IN = path.resolve(args[0]), OUT = path.resolve(args[1]);

// Packages are looked up from the folder the script is run in (not from where the script lives).
const NM = path.join(process.cwd(), 'node_modules');
const requireCwd = createRequire(path.join(process.cwd(), 'package.json'));
const load = (rel) => import(pathToFileURL(path.join(NM, rel)).href);
const sharp = requireCwd('sharp');
// three.js's own copy of the meshopt decoder: the one the web game runs. (The newer decoder in the meshoptimizer
// package rounds a few packed quaternions one step differently, so it is not used.)
const { MeshoptDecoder } = await load('three/examples/jsm/libs/meshopt_decoder.module.js');
await MeshoptDecoder.ready;

// ------------------------------------------------------------------------------------------------ GLB in / out
const GLB_MAGIC = 0x46546c67, CHUNK_JSON = 0x4e4f534a, CHUNK_BIN = 0x004e4942;

function readGlb(file) {
  const b = fs.readFileSync(file);
  if (b.readUInt32LE(0) !== GLB_MAGIC) throw new Error(`${file}: not a .glb file`);
  if (b.readUInt32LE(4) !== 2) throw new Error(`${file}: glb version ${b.readUInt32LE(4)}`);
  const total = b.readUInt32LE(8);
  let json = null, bin = null;
  for (let o = 12; o < total;) {
    const len = b.readUInt32LE(o), type = b.readUInt32LE(o + 4);
    const data = b.subarray(o + 8, o + 8 + len);
    if (type === CHUNK_JSON) json = JSON.parse(data.toString('utf8'));
    else if (type === CHUNK_BIN && !bin) bin = data;
    o += 8 + len;
  }
  if (!json) throw new Error(`${file}: no JSON chunk`);
  return { json, bin: bin ?? Buffer.alloc(0) };
}

function writeGlb(file, json, bin) {
  let j = Buffer.from(JSON.stringify(json), 'utf8');
  if (j.length % 4) j = Buffer.concat([j, Buffer.alloc(4 - (j.length % 4), 0x20)]);
  if (bin.length % 4) bin = Buffer.concat([bin, Buffer.alloc(4 - (bin.length % 4))]);
  const head = Buffer.alloc(12);
  head.writeUInt32LE(GLB_MAGIC, 0); head.writeUInt32LE(2, 4); head.writeUInt32LE(12 + 8 + j.length + 8 + bin.length, 8);
  const jh = Buffer.alloc(8); jh.writeUInt32LE(j.length, 0); jh.writeUInt32LE(CHUNK_JSON, 4);
  const bh = Buffer.alloc(8); bh.writeUInt32LE(bin.length, 0); bh.writeUInt32LE(CHUNK_BIN, 4);
  fs.mkdirSync(path.dirname(file), { recursive: true });
  fs.writeFileSync(file, Buffer.concat([head, jh, j, bh, bin]));
}

// ------------------------------------------------------------------------------------------------ accessors
const TYPES = { 5120: Int8Array, 5121: Uint8Array, 5122: Int16Array, 5123: Uint16Array, 5125: Uint32Array, 5126: Float32Array };
const SIZES = { SCALAR: 1, VEC2: 2, VEC3: 3, VEC4: 4, MAT2: 4, MAT3: 9, MAT4: 16 };
const FLOAT = 5126;
const DROPPED_EXT = ['EXT_meshopt_compression', 'KHR_mesh_quantization', 'EXT_texture_webp'];
/** Extensions a reader needs special code for. None of these may be left in an output file. */
const NEEDS_DECODER = [...DROPPED_EXT, 'KHR_draco_mesh_compression', 'KHR_texture_basisu', 'EXT_texture_avif', 'EXT_mesh_gpu_instancing', 'KHR_meshopt_compression'];

/** three.js MathUtils.denormalize (what BufferAttribute.getX returns for a normalized attribute). */
function denormalize(value, T) {
  switch (T) {
    case Float32Array: return value;
    case Uint32Array: return value / 4294967295.0;
    case Uint16Array: return value / 65535.0;
    case Uint8Array: return value / 255.0;
    case Int16Array: return Math.max(value / 32767.0, -1.0);
    case Int8Array: return Math.max(value / 127.0, -1.0);
    default: throw new Error('Invalid component type.');
  }
}
/** GLTFLoader getNormalizedComponentScale (what three.js multiplies normalized animation outputs by). */
function normalizedScale(T) {
  switch (T) {
    case Int8Array: return 1 / 127;
    case Uint8Array: return 1 / 255;
    case Int16Array: return 1 / 32767;
    case Uint16Array: return 1 / 65535;
    default: throw new Error('Unsupported normalized accessor component type.');
  }
}

/** Bytes of every buffer view, with EXT_meshopt_compression undone. */
function decodeBufferViews(json, bin, name) {
  return (json.bufferViews ?? []).map((v, i) => {
    const mo = v.extensions?.EXT_meshopt_compression;
    if (mo) {
      if (mo.buffer !== 0) throw new Error(`${name}: meshopt view ${i} is not in the binary chunk`);
      const src = bin.subarray(mo.byteOffset ?? 0, (mo.byteOffset ?? 0) + mo.byteLength);
      const out = new Uint8Array(mo.count * mo.byteStride);
      MeshoptDecoder.decodeGltfBuffer(out, mo.count, mo.byteStride, src, mo.mode, mo.filter ?? 'NONE');
      return out;
    }
    if (v.buffer !== 0 || json.buffers[v.buffer].uri !== undefined) throw new Error(`${name}: buffer view ${i} is not in the binary chunk`);
    return bin.subarray(v.byteOffset ?? 0, (v.byteOffset ?? 0) + v.byteLength);
  });
}

/** The accessor's numbers as a tightly packed typed array of its own component type. */
function readAccessor(json, views, index) {
  const a = json.accessors[index];
  if (a.sparse) throw new Error(`accessor ${index}: sparse accessors are not handled`);
  const T = TYPES[a.componentType], n = SIZES[a.type], out = new T(a.count * n);
  if (a.bufferView === undefined) return out;
  const v = json.bufferViews[a.bufferView], data = views[a.bufferView];
  const stride = v.byteStride || T.BYTES_PER_ELEMENT * n;
  const dv = new DataView(data.buffer, data.byteOffset, data.byteLength);
  const o0 = a.byteOffset ?? 0, bytes = T.BYTES_PER_ELEMENT;
  for (let i = 0; i < a.count; i++) for (let c = 0; c < n; c++) {
    const o = o0 + i * stride + c * bytes;
    out[i * n + c] = T === Float32Array ? dv.getFloat32(o, true) : T === Uint32Array ? dv.getUint32(o, true)
      : T === Uint16Array ? dv.getUint16(o, true) : T === Int16Array ? dv.getInt16(o, true) : T === Int8Array ? dv.getInt8(o) : dv.getUint8(o);
  }
  return out;
}

/** What each accessor is used for: 'float' (vertex data), 'joints', 'index', 'ibm', 'animIn', 'animOut'. */
function accessorRoles(json) {
  const roles = (json.accessors ?? []).map(() => new Set());
  const add = (i, r) => { if (i !== undefined) roles[i].add(r); };
  for (const m of json.meshes ?? []) for (const p of m.primitives) {
    for (const [k, i] of Object.entries(p.attributes)) add(i, /^JOINTS_\d+$/.test(k) ? 'joints' : 'float');
    add(p.indices, 'index');
    for (const t of p.targets ?? []) for (const i of Object.values(t)) add(i, 'float');
  }
  for (const s of json.skins ?? []) add(s.inverseBindMatrices, 'ibm');
  for (const an of json.animations ?? []) for (const s of an.samplers) { add(s.input, 'animIn'); add(s.output, 'animOut'); }
  return roles;
}

const JPEG_QUALITY = 90;
/** true when the picture has an alpha channel and at least one pixel is not fully opaque. */
async function hasRealAlpha(bytes) {
  const { data, info } = await sharp(bytes).raw().toBuffer({ resolveWithObject: true });
  if (info.channels !== 4 && info.channels !== 2) return false;
  for (let i = info.channels - 1; i < data.length; i += info.channels) if (data[i] !== 255) return true;
  return false;
}

async function convert(inFile, outFile) {
  const name = path.basename(inFile);
  const { json, bin } = readGlb(inFile);
  const views = decodeBufferViews(json, bin, name);
  const roles = accessorRoles(json);

  const chunks = []; let length = 0;
  const newViews = [];
  const addView = (bytes, extra = {}) => {
    const pad = (4 - (length % 4)) % 4;
    if (pad) { chunks.push(Buffer.alloc(pad)); length += pad; }
    newViews.push({ buffer: 0, byteOffset: length, byteLength: bytes.byteLength, ...extra });
    chunks.push(Buffer.from(bytes.buffer, bytes.byteOffset, bytes.byteLength)); length += bytes.byteLength;
    return newViews.length - 1;
  };

  // accessors, in their original order
  json.accessors = (json.accessors ?? []).map((a, index) => {
    const T = TYPES[a.componentType], n = SIZES[a.type], r = roles[index];
    let data = readAccessor(json, views, index);
    const out = { ...a };
    delete out.bufferView; delete out.byteOffset;
    const vertex = r.has('float'), anim = r.has('animOut') && a.normalized === true;
    if (vertex && anim && (T === Int16Array || T === Int8Array)) throw new Error(`${name}: accessor ${index} is both vertex data and an animation output`);
    if ((vertex && (T !== Float32Array)) || anim) {
      if (r.has('joints') || r.has('index')) throw new Error(`${name}: accessor ${index} is used both as numbers and as indices`);
      const f = new Float32Array(data.length);
      if (anim && !vertex) { const s = normalizedScale(T); for (let i = 0; i < f.length; i++) f[i] = data[i] * s; }
      else if (a.normalized === true) for (let i = 0; i < f.length; i++) f[i] = denormalize(data[i], T);
      else for (let i = 0; i < f.length; i++) f[i] = data[i];
      data = f;
      out.componentType = FLOAT; delete out.normalized;
      if (a.min !== undefined || a.max !== undefined) {
        const min = new Array(n).fill(Infinity), max = new Array(n).fill(-Infinity);
        for (let i = 0; i < f.length; i++) { const c = i % n; if (f[i] < min[c]) min[c] = f[i]; if (f[i] > max[c]) max[c] = f[i]; }
        out.min = min; out.max = max;
      }
    } else if (a.normalized === false) delete out.normalized;
    const target = (vertex || r.has('joints')) ? { target: 34962 } : r.has('index') ? { target: 34963 } : {};
    out.bufferView = addView(data, target);
    // keep the key order close to the original
    const ordered = {};
    for (const k of ['bufferView', 'byteOffset', 'componentType', 'normalized', 'count', 'type', 'max', 'min']) if (out[k] !== undefined) ordered[k] = out[k];
    for (const k of Object.keys(out)) if (!(k in ordered)) ordered[k] = out[k];
    return ordered;
  });

  // images: WebP → PNG
  for (const im of json.images ?? []) {
    if (im.bufferView === undefined) throw new Error(`${name}: image "${im.name}" is not embedded`);
    let bytes = views[im.bufferView];
    if (im.mimeType === 'image/webp' || im.mimeType === 'image/png') {
      // JPEG where nothing is see-through (small), PNG where alpha is really used. Same size in pixels.
      const src = Buffer.from(bytes);
      if (await hasRealAlpha(src)) {
        if (im.mimeType !== 'image/png') bytes = await sharp(src).png({ compressionLevel: 9 }).toBuffer();
        im.mimeType = 'image/png';
      } else {
        bytes = await sharp(src).removeAlpha().jpeg({ quality: JPEG_QUALITY }).toBuffer();
        im.mimeType = 'image/jpeg';
      }
    } else if (im.mimeType !== 'image/jpeg') throw new Error(`${name}: image type ${im.mimeType}`);
    im.bufferView = addView(bytes);
  }
  for (const t of json.textures ?? []) {
    const w = t.extensions?.EXT_texture_webp;
    if (w) {
      t.source = w.source;
      delete t.extensions.EXT_texture_webp;
      if (Object.keys(t.extensions).length === 0) delete t.extensions;
    }
    if (t.source === undefined) throw new Error(`${name}: a texture has no source`);
  }

  json.bufferViews = newViews;
  json.buffers = [{ byteLength: length }];
  for (const k of ['extensionsUsed', 'extensionsRequired']) {
    if (!json[k]) continue;
    json[k] = json[k].filter((e) => !DROPPED_EXT.includes(e));
    if (json[k].length === 0) delete json[k];
  }
  writeGlb(outFile, json, Buffer.concat(chunks));
}

// ------------------------------------------------------------------------------------------------ verification
let THREE = null, GLTFLoader = null, ThreeMeshopt = null, validator = null;
async function loadThree() {
  if (THREE) return;
  // GLTFLoader wants a browser for pictures: give it just enough (pictures are decoded with sharp).
  globalThis.self = globalThis;
  globalThis.createImageBitmap = async (blob) => {
    const bytes = Buffer.from(await blob.arrayBuffer());
    const { data, info } = await sharp(bytes).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    return { width: info.width, height: info.height, data, type: blob.type, bytes, close() {} };
  };
  THREE = await load('three/build/three.module.js');
  ({ GLTFLoader } = await load('three/examples/jsm/loaders/GLTFLoader.js'));
  ThreeMeshopt = MeshoptDecoder;
  // the two files are compared number for number: leave the skin weights as they are in the file
  THREE.SkinnedMesh.prototype.normalizeSkinWeights = function () {};
  try { validator = requireCwd('gltf-validator'); } catch { validator = null; }
}
async function threeLoad(file) {
  const b = fs.readFileSync(file);
  const ab = b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength);
  return await new GLTFLoader().setMeshoptDecoder(ThreeMeshopt).parseAsync(ab, '');
}

const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);

async function verifyFile(inFile, outFile) {
  const errors = [], notes = [];
  const fail = (m) => errors.push(m);
  const a = readGlb(inFile), b = readGlb(outFile);
  const ja = a.json, jb = b.json;

  // 1. nothing left that needs a decoder
  for (const e of [...(jb.extensionsUsed ?? []), ...(jb.extensionsRequired ?? [])]) if (NEEDS_DECODER.includes(e)) fail(`extension ${e} is still used`);
  if (jb.extensionsRequired?.length) fail(`extensionsRequired: ${jb.extensionsRequired}`);
  if (JSON.stringify(jb).includes('EXT_meshopt_compression') || JSON.stringify(jb).includes('EXT_texture_webp')) fail('an extension object is left in the JSON');
  if (jb.buffers.length !== 1 || jb.buffers[0].uri !== undefined) fail('more than one buffer');
  for (const v of jb.bufferViews) if (v.byteStride !== undefined) fail('interleaved buffer view');
  for (const im of jb.images ?? []) if (im.mimeType !== 'image/png' && im.mimeType !== 'image/jpeg') fail(`image type ${im.mimeType}`);

  // 2. same structure: nodes, meshes, primitives, skins, animations, materials, scenes
  for (const k of ['asset', 'scene', 'scenes', 'nodes', 'skins', 'materials', 'samplers', 'cameras']) if (!same(ja[k], jb[k])) fail(`"${k}" changed`);
  if ((ja.meshes ?? []).length !== (jb.meshes ?? []).length) fail('mesh count');
  let verts = 0, tris = 0;
  (ja.meshes ?? []).forEach((m, mi) => {
    const n = jb.meshes[mi];
    if (m.name !== n.name || m.primitives.length !== n.primitives.length || !same(m, n)) fail(`mesh ${mi} changed`);
    m.primitives.forEach((p, pi) => {
      const q = n.primitives[pi];
      for (const [k, i] of Object.entries(p.attributes)) {
        const x = ja.accessors[i], y = jb.accessors[q.attributes[k]];
        if (x.count !== y.count || x.type !== y.type) fail(`mesh ${mi} primitive ${pi} ${k}: count/type changed`);
        if (/^JOINTS_/.test(k)) { if (y.componentType !== 5121 && y.componentType !== 5123) fail(`${k} is not an unsigned integer`); }
        else if (y.componentType !== FLOAT || y.normalized) fail(`mesh ${mi} primitive ${pi} ${k} is not FLOAT`);
        if (k === 'POSITION') { verts += y.count; if (!y.min || !y.max) fail('POSITION without min/max'); }
      }
      if (p.indices !== undefined) tris += jb.accessors[q.indices].count / 3;
    });
  });
  if (!same((ja.animations ?? []).map((x) => [x.name, x.channels, x.samplers]), (jb.animations ?? []).map((x) => [x.name, x.channels, x.samplers]))) fail('animations changed');
  if ((ja.accessors ?? []).length !== (jb.accessors ?? []).length) fail('accessor count');
  (ja.accessors ?? []).forEach((x, i) => { const y = jb.accessors[i]; if (x.count !== y.count || x.type !== y.type) fail(`accessor ${i} count/type`); });
  if ((ja.textures ?? []).length !== (jb.textures ?? []).length || (ja.images ?? []).length !== (jb.images ?? []).length) fail('texture/image count');
  (ja.textures ?? []).forEach((t, i) => {
    const src = t.extensions?.EXT_texture_webp?.source ?? t.source;
    if (jb.textures[i].source !== src || jb.textures[i].sampler !== t.sampler || jb.textures[i].name !== t.name) fail(`texture ${i} changed`);
  });
  (ja.images ?? []).forEach((im, i) => { if (jb.images[i].name !== im.name) fail(`image ${i} name`); });

  // 3. pictures: same size; PNG (only where alpha is used) has the same pixels, JPEG (no alpha) is close to them
  const va = decodeBufferViews(ja, a.bin, 'in'), vb = decodeBufferViews(jb, b.bin, 'out');
  let pngBytes = 0, minPsnr = Infinity; const kinds = {};
  for (let i = 0; i < (ja.images ?? []).length; i++) {
    const srcBytes = Buffer.from(va[ja.images[i].bufferView]), outBytes = Buffer.from(vb[jb.images[i].bufferView]);
    const x = await sharp(srcBytes).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    const y = await sharp(outBytes).ensureAlpha().raw().toBuffer({ resolveWithObject: true });
    const meta = await sharp(outBytes).metadata();
    pngBytes += outBytes.length;
    const mime = jb.images[i].mimeType, alpha = await hasRealAlpha(srcBytes);
    kinds[mime] = (kinds[mime] ?? 0) + 1;
    if (meta.format !== (mime === 'image/png' ? 'png' : 'jpeg')) fail(`image ${i}: mimeType ${mime} but the bytes are ${meta.format}`);
    if (ja.images[i].mimeType !== 'image/jpeg' && mime !== (alpha ? 'image/png' : 'image/jpeg')) fail(`image ${i}: ${alpha ? 'has' : 'no'} alpha but is ${mime}`);
    if (mime === 'image/jpeg' && meta.isProgressive) fail(`image ${i}: progressive JPEG`);
    if (x.info.width !== y.info.width || x.info.height !== y.info.height) { fail(`image ${i}: size changed`); continue; }
    if (mime === 'image/png' || ja.images[i].mimeType === 'image/jpeg') { if (!x.data.equals(y.data)) fail(`image ${i}: pixels changed`); continue; }
    let se = 0;
    for (let k = 0; k < x.data.length; k++) { const e = x.data[k] - y.data[k]; se += e * e; }
    const psnr = se === 0 ? Infinity : 10 * Math.log10((255 * 255) / (se / (x.data.length * 0.75)));
    if (psnr < minPsnr) minPsnr = psnr;
    if (psnr < 34) fail(`image ${i}: JPEG is too far from the source (PSNR ${psnr.toFixed(1)} dB)`);
  }
  if ((ja.images ?? []).length) notes.push(`${Object.entries(kinds).map(([k, n]) => `${n} ${k.slice(6)}`).join(' + ')}${minPsnr < Infinity ? `, worst PSNR ${minPsnr.toFixed(1)} dB` : ''}`);

  // 4. three.js reads the same scene from both files
  await loadThree();
  const ga = await threeLoad(inFile), gb = await threeLoad(outFile);
  let maxPos = 0, maxAny = 0;
  const walk = (x, y, where) => {
    if (x.type !== y.type || x.name !== y.name) fail(`${where}: ${x.type} "${x.name}" became ${y.type} "${y.name}"`);
    if (!x.position.equals(y.position) || !x.quaternion.equals(y.quaternion) || !x.scale.equals(y.scale)) fail(`${where}/${x.name}: transform changed`);
    if (x.children.length !== y.children.length) { fail(`${where}/${x.name}: child count`); return; }
    if (x.isMesh) {
      const gx = x.geometry, gy = y.geometry;
      const kx = Object.keys(gx.attributes).sort(), ky = Object.keys(gy.attributes).sort();
      if (!same(kx, ky)) fail(`${x.name}: attributes ${kx} became ${ky}`);
      else for (const k of kx) {
        const p = gx.attributes[k], q = gy.attributes[k];
        if (p.count !== q.count || p.itemSize !== q.itemSize) { fail(`${x.name}.${k}: count/itemSize`); continue; }
        if (q.isInterleavedBufferAttribute || (k !== 'skinIndex' && !(q.array instanceof Float32Array)) || q.normalized) fail(`${x.name}.${k}: not a plain float attribute`);
        let bad = 0;
        for (let i = 0; i < p.count; i++) for (let c = 0; c < p.itemSize; c++) {
          const u = p.getComponent(i, c), v = q.getComponent(i, c);
          if (Math.fround(u) !== v) bad++;
          const d = Math.abs(u - v);
          if (k === 'position' && d > maxPos) maxPos = d;
          if (d > maxAny) maxAny = d;
        }
        if (bad) fail(`${x.name}.${k}: ${bad} numbers differ from what three.js decodes from the original`);
      }
      if (!!gx.index !== !!gy.index) fail(`${x.name}: index presence`);
      else if (gx.index) {
        if (gx.index.count !== gy.index.count) fail(`${x.name}: index count`);
        else for (let i = 0; i < gx.index.count; i++) if (gx.index.getX(i) !== gy.index.getX(i)) { fail(`${x.name}: index differs at ${i}`); break; }
        // the game trims triangles by position (knight.ts removeBelowFloor / trimmed): the same triangles must go
        const cut = (g) => {
          const pos = g.attributes.position, idx = g.index, out = [0, 0, 0];
          for (let i = 0; i < idx.count; i += 3) {
            const A = idx.getX(i), B = idx.getX(i + 1), C = idx.getX(i + 2);
            if (Math.max(pos.getY(A), pos.getY(B), pos.getY(C)) < 0.004) out[0]++;
            const cx = (pos.getX(A) + pos.getX(B) + pos.getX(C)) / 3, cy = (pos.getY(A) + pos.getY(B) + pos.getY(C)) / 3, cz = (pos.getZ(A) + pos.getZ(B) + pos.getZ(C)) / 3;
            if (cx > 0.5) out[1]++;
            if (cx < -0.33 && cz > 0.13 && cy > 0.95 && cy < 1.32) out[2]++;
          }
          return out;
        };
        if (!same(cut(gx), cut(gy))) fail(`${x.name}: position-based trimming picks different triangles`);
      }
      const mx = x.material, my = y.material;
      for (const k of ['name', 'type', 'opacity', 'transparent', 'alphaTest', 'side', 'metalness', 'roughness', 'emissiveIntensity', 'vertexColors', 'flatShading', 'depthWrite'])
        if (mx[k] !== my[k]) fail(`${x.name}: material.${k} ${mx[k]} became ${my[k]}`);
      if (!mx.color.equals(my.color) || !mx.emissive.equals(my.emissive)) fail(`${x.name}: material colour`);
      for (const k of ['map', 'emissiveMap', 'normalMap', 'roughnessMap', 'metalnessMap', 'aoMap']) {
        const tx = mx[k], ty = my[k];
        if (!!tx !== !!ty) { fail(`${x.name}: material.${k} presence`); continue; }
        if (!tx) continue;
        for (const f of ['name', 'flipY', 'colorSpace', 'wrapS', 'wrapT', 'magFilter', 'minFilter', 'generateMipmaps']) if (tx[f] !== ty[f]) fail(`${x.name}: ${k}.${f}`);
        if (tx.image.width !== ty.image.width || tx.image.height !== ty.image.height) fail(`${x.name}: ${k} size`);
        if (ty.userData.mimeType !== 'image/png' && ty.userData.mimeType !== 'image/jpeg') fail(`${x.name}: ${k} is ${ty.userData.mimeType}`);
      }
      if (x.isSkinnedMesh) {
        const sx = x.skeleton, sy = y.skeleton;
        if (!same(sx.bones.map((o) => o.name), sy.bones.map((o) => o.name))) fail(`${x.name}: skeleton bones`);
        if (!same(sx.boneInverses.map((m) => m.elements), sy.boneInverses.map((m) => m.elements))) fail(`${x.name}: bone inverses`);
        if (!x.bindMatrix.equals(y.bindMatrix)) fail(`${x.name}: bind matrix`);
      }
    }
    for (let i = 0; i < x.children.length; i++) walk(x.children[i], y.children[i], `${where}/${x.name}`);
  };
  if (ga.scenes.length !== gb.scenes.length) fail('scene count');
  ga.scenes.forEach((s, i) => walk(s, gb.scenes[i], ''));
  if (ga.animations.length !== gb.animations.length) fail('animation count');
  else ga.animations.forEach((ca, i) => {
    const cb = gb.animations[i];
    if (ca.name !== cb.name || ca.duration !== cb.duration || ca.tracks.length !== cb.tracks.length) { fail(`clip ${ca.name}`); return; }
    ca.tracks.forEach((t, k) => {
      const u = cb.tracks[k];
      if (t.name !== u.name || t.constructor !== u.constructor || t.getInterpolation() !== u.getInterpolation()
        || !!t.createInterpolant.isInterpolantFactoryMethodGLTFCubicSpline !== !!u.createInterpolant.isInterpolantFactoryMethodGLTFCubicSpline) fail(`clip ${ca.name} track ${t.name}: kind`);
      if (!same(Array.from(t.times), Array.from(u.times))) fail(`clip ${ca.name} track ${t.name}: times`);
      if (!same(Array.from(t.values), Array.from(u.values))) fail(`clip ${ca.name} track ${t.name}: values`);
    });
  });

  // 5. the glTF validator (when installed)
  if (validator) {
    const r = await validator.validateBytes(new Uint8Array(fs.readFileSync(outFile)), { maxIssues: 200 });
    // A zero-length normal or tangent is the model's own data (step 4 has shown it equals the original): not a conversion fault.
    const DATA = ['ACCESSOR_VECTOR3_NON_UNIT', 'ACCESSOR_INVALID_SIGN'];
    const bad = r.issues.messages.filter((m) => m.severity === 0 && !DATA.includes(m.code));
    const data = r.issues.messages.filter((m) => m.severity === 0 && DATA.includes(m.code));
    if (bad.length) fail(`glTF validator: ${bad.length} errors, first: ${bad[0].code} ${bad[0].message}`);
    notes.push(`validator ${bad.length} errors` + (data.length ? ` (+${data.length} in the source data: ${[...new Set(data.map((m) => m.code))].join(' ')})` : '')
      + `, warnings: ${[...new Set(r.issues.messages.filter((m) => m.severity === 1).map((m) => m.code))].join(' ') || 'none'}`);
  }

  const count = (j) => `${j.nodes.length} nodes, ${j.meshes.length} meshes/${j.meshes.reduce((s, m) => s + m.primitives.length, 0)} prims, ${(j.skins ?? []).length} skins, ${(j.animations ?? []).length} clips`;
  return {
    errors, pngBytes, size: fs.statSync(outFile).size, sizeIn: fs.statSync(inFile).size,
    line: `${count(jb)}, ${verts} verts, ${tris} tris, max |Δposition| ${maxPos.toExponential(1)}, max |Δ| ${maxAny.toExponential(1)}${notes.length ? ', ' + notes.join(', ') : ''}`,
  };
}

// ------------------------------------------------------------------------------------------------ main
const jobs = [];
for (const f of fs.readdirSync(IN).filter((f) => f.endsWith('.glb')).sort()) jobs.push([path.join(IN, f), path.join(OUT, 'Models', f + '.bytes')]);
if (fs.existsSync(path.join(IN, 'ai'))) for (const f of fs.readdirSync(path.join(IN, 'ai')).filter((f) => f.endsWith('.glb')).sort()) jobs.push([path.join(IN, 'ai', f), path.join(OUT, 'Models', 'ai', f + '.bytes')]);

if (!flags.has('--verify-only')) {
  for (const [src, dst] of jobs) await convert(src, dst);
  const gear = path.join(IN, 'gear');
  if (fs.existsSync(gear)) {
    fs.mkdirSync(path.join(OUT, 'Gear'), { recursive: true });
    for (const f of fs.readdirSync(gear).sort()) {
      if (f.endsWith('.png')) fs.copyFileSync(path.join(gear, f), path.join(OUT, 'Gear', f + '.bytes'));
      else if (f === 'gear.json') fs.copyFileSync(path.join(gear, f), path.join(OUT, 'Gear', f));
    }
  }
  console.log(`converted ${jobs.length} models`);
}

let failed = 0, total = 0, totalIn = 0, totalPng = 0;
if (!flags.has('--no-verify')) {
  for (const [src, dst] of jobs) {
    const r = await verifyFile(src, dst);
    total += r.size; totalIn += r.sizeIn; totalPng += r.pngBytes;
    console.log(`${r.errors.length ? 'FAIL' : 'ok  '} ${path.relative(IN, src).padEnd(22)} ${(r.sizeIn / 1024).toFixed(0).padStart(5)} KB → ${(r.size / 1024).toFixed(0).padStart(6)} KB  ${r.line}`);
    for (const e of r.errors.slice(0, 12)) console.log('       ' + e);
    if (r.errors.length) failed++;
  }
  const gear = path.join(IN, 'gear');
  if (fs.existsSync(gear)) for (const f of fs.readdirSync(gear)) {
    const dst = f.endsWith('.png') ? path.join(OUT, 'Gear', f + '.bytes') : f === 'gear.json' ? path.join(OUT, 'Gear', f) : null;
    if (dst && !(fs.existsSync(dst) && fs.readFileSync(dst).equals(fs.readFileSync(path.join(gear, f))))) { console.log(`FAIL gear/${f}: copy differs`); failed++; }
  }
  console.log(`${jobs.length - failed}/${jobs.length} models verified; converted models: ${(total / 1048576).toFixed(1)} MB (from ${(totalIn / 1048576).toFixed(1)} MB), of which textures ${(totalPng / 1048576).toFixed(1)} MB`);
}
process.exit(failed ? 1 : 0);
