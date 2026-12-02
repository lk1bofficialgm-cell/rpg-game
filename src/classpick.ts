// The class picker shown when a new game starts: three slabs, one per hero class, each with a small live
// portrait of the model (drawn by the game's own renderer into a tiny off-screen picture, then pushed through
// the same rust colour grade in chunky pixels), the class's pitch and its four skills.
// Markup classes are styled by the "class picker" block at the end of style.css.
import * as THREE from 'three';
import { CLASSES, CLASS_IDS, type HeroClass, type SlotId } from './classes';
import { Knight, type KnightAsset } from './knight';
import { GearRig, loadGear } from './gear';
import { icon, type IconName } from './icons';

export interface PickerOpts {
  host: HTMLElement;
  renderer: THREE.WebGLRenderer;
  /** portraits need the classic WebGL engine (they read pixels back); without it the slabs show no portrait */
  webgl: boolean;
  current: HeroClass;
  asset(cls: HeroClass): Promise<KnightAsset>;
  /** resolves true once the scythe fighter's own model is there */
  reaperReady(): Promise<boolean>;
  onPick(cls: HeroClass): void;
  onBack(): void;
  sound(): void;
}

const PW = 104, PH = 156; // portrait size in its own (chunky) pixels
const SHOWN: SlotId[] = ['fire', 'whirl', 'cry', 'charge'];
const KEYS: Record<string, string> = { fire: 'F', whirl: '2', cry: '3', charge: '4' };
// 4x4 ordered dither, the same pattern as the game's colour grade
const BAYER = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5].map((v) => v / 16 - 0.5);

export function openClassPicker(o: PickerOpts) {
  const host = o.host;
  let sel: HeroClass = o.current;
  const locked = new Set<HeroClass>(['reaper']);
  if (locked.has(sel)) sel = 'warrior';
  host.hidden = false;
  host.className = 'classpick';
  const slab = (id: HeroClass) => {
    const C = CLASSES[id];
    return `<button type="button" class="cp-slab slab" role="radio" data-cls="${id}" aria-checked="false">
      <div class="cp-port"><canvas width="${PW}" height="${PH}" aria-hidden="true"></canvas><span class="cp-lock">${icon('lock', 48)}</span></div>
      <div class="cp-text">
        <h2>${C.name}</h2>
        <p class="cp-pitch">${C.pitch}</p>
        <p class="cp-locked">Not forged yet</p>
        <div class="cp-nums"><span><b>${C.hp}</b> health</span><span><b>${C.mp}</b> magic</span></div>
        <ul class="cp-skills">${SHOWN.map((s) => `<li><kbd>${KEYS[s]}</kbd>${icon(C.skills[s].icon as IconName, 24)}<span>${C.skills[s].name}</span></li>`).join('')}</ul>
      </div>
    </button>`;
  };
  host.innerHTML = `<div class="cpick" role="dialog" aria-label="Choose your class">
      <header class="cp-head"><span class="tag">New game</span><h1>Choose your path</h1></header>
      <div class="cp-row" role="radiogroup" aria-label="Class">${CLASS_IDS.map(slab).join('')}</div>
      <footer class="cp-foot"><button type="button" class="btn" id="cp-back">Back</button><button type="button" class="btn primary" id="cp-go"></button></footer>
    </div>`;
  const slabs = new Map<HeroClass, HTMLElement>();
  host.querySelectorAll<HTMLElement>('.cp-slab').forEach((el) => slabs.set(el.dataset.cls as HeroClass, el));
  const go = host.querySelector<HTMLButtonElement>('#cp-go')!, back = host.querySelector<HTMLButtonElement>('#cp-back')!;
  const paint = () => {
    for (const [id, el] of slabs) {
      el.classList.toggle('sel', id === sel);
      el.classList.toggle('locked', locked.has(id));
      el.setAttribute('aria-checked', String(id === sel));
      el.setAttribute('aria-disabled', String(locked.has(id)));
    }
    go.textContent = `Begin as ${CLASSES[sel].name}`;
  };
  paint();

  // ---- live portraits ----
  let raf = 0, alive = true;
  const scene = new THREE.Scene();
  scene.add(new THREE.HemisphereLight('#d8d0c4', '#2a2420', 1.5));
  const key = new THREE.DirectionalLight('#ffe6c8', 2.0);
  key.position.set(2.5, 4, 5);
  scene.add(key);
  const cam = new THREE.PerspectiveCamera(27, PW / PH, 0.1, 40);
  cam.position.set(0, 1.55, 6.0);
  cam.lookAt(0, 1.4, 0);
  const rt = o.webgl ? new THREE.WebGLRenderTarget(PW, PH) : null;
  const buf = new Uint8Array(PW * PH * 4);
  const dolls = new Map<HeroClass, { k: Knight; rig: GearRig; g: CanvasRenderingContext2D; img: ImageData; spin: number }>();
  const addDoll = async (id: HeroClass) => {
    if (!rt) return;
    try {
      const [asset] = await Promise.all([o.asset(id), loadGear()]);
      if (!alive) return;
      const C = CLASSES[id], k = new Knight(asset, {}, 0.9), rig = new GearRig();
      rig.set(k.model, C.weapon === 'equipped' ? 'short' : C.weapon, C.shield ? 'round' : null);
      if (C.weapon === 'scythe' && rig.blade) rig.blade.rotation.set(0, 0, 0);
      k.play('Idle');
      k.root.visible = false;
      scene.add(k.root);
      const g = slabs.get(id)!.querySelector('canvas')!.getContext('2d')!;
      dolls.set(id, { k, rig, g, img: g.createImageData(PW, PH), spin: 0.45 });
      slabs.get(id)!.classList.add('has-port');
    } catch { /* no model: the slab simply has no portrait */ }
  };
  void addDoll('warrior'); void addDoll('mage');
  void o.reaperReady().then((ok) => {
    if (!alive || !ok) return;
    locked.delete('reaper');
    paint();
    void addDoll('reaper');
  });
  let last = performance.now(), acc = 1;
  const frame = (now: number) => {
    if (!alive) return;
    raf = requestAnimationFrame(frame);
    const dt = Math.min(0.1, (now - last) / 1000);
    last = now; acc += dt;
    if (acc < 1 / 14 || !rt || !dolls.size) return; // a low, even frame rate: it is a turntable, and it suits the look
    const step = acc; acc = 0;
    const r = o.renderer, prevTarget = r.getRenderTarget(), prevColor = r.getClearColor(new THREE.Color()), prevAlpha = r.getClearAlpha();
    for (const [id, d] of dolls) {
      d.k.update(step);
      d.spin = id === sel ? d.spin + step * 0.7 : d.spin + (0.45 - ((d.spin + Math.PI) % (Math.PI * 2) - Math.PI)) * Math.min(1, step * 3);
      d.k.root.rotation.y = d.spin;
      d.rig.update(0);
      for (const [, q] of dolls) q.k.root.visible = q === d;
      r.setRenderTarget(rt);
      r.setClearColor(0x000000, 0);
      r.clear();
      r.render(scene, cam);
      r.readRenderTargetPixels(rt, 0, 0, PW, PH, buf);
      grade(buf, d.img.data);
      d.g.putImageData(d.img, 0, 0);
    }
    r.setRenderTarget(prevTarget);
    r.setClearColor(prevColor, prevAlpha);
  };
  raf = requestAnimationFrame(frame);

  // ---- choosing ----
  const close = () => {
    alive = false;
    cancelAnimationFrame(raf);
    removeEventListener('keydown', onKey, true);
    rt?.dispose();
    for (const [, d] of dolls) scene.remove(d.k.root);
  };
  const choose = (id: HeroClass) => {
    if (locked.has(id)) { o.sound(); return; }
    if (id !== sel) { sel = id; o.sound(); paint(); }
  };
  const begin = () => { if (locked.has(sel)) return; close(); o.onPick(sel); };
  for (const [id, el] of slabs) {
    el.addEventListener('click', () => choose(id));
    el.addEventListener('dblclick', () => { choose(id); if (sel === id) begin(); });
  }
  go.addEventListener('click', begin);
  back.addEventListener('click', () => { close(); o.sound(); o.onBack(); });
  const onKey = (e: KeyboardEvent) => {
    const open = CLASS_IDS.filter((c) => !locked.has(c)), i = open.indexOf(sel);
    if (e.code === 'ArrowRight' || e.code === 'KeyD') choose(open[(i + 1) % open.length]);
    else if (e.code === 'ArrowLeft' || e.code === 'KeyA') choose(open[(i + open.length - 1) % open.length]);
    else if (e.code === 'Enter') begin();
    else if (e.code === 'Escape') { close(); o.onBack(); }
    else return;
    e.preventDefault(); e.stopPropagation();
  };
  addEventListener('keydown', onKey, true);
  go.focus({ preventScroll: true });
}

/** The game's rust grade, done by hand on a small picture: faded colour, cold shadows, warm lights, 5-bit dithered. Also flips it upright. */
function grade(src: Uint8Array, out: Uint8ClampedArray) {
  for (let y = 0; y < PH; y++) {
    for (let x = 0; x < PW; x++) {
      const i = ((PH - 1 - y) * PW + x) * 4, j = (y * PW + x) * 4;
      const a = src[i + 3];
      if (a < 128) { out[j + 3] = 0; continue; }
      // linear light → display, with a little lift
      let r = Math.pow(Math.min(1, (src[i] / 255) * 1.7), 0.4545), g = Math.pow(Math.min(1, (src[i + 1] / 255) * 1.7), 0.4545), b = Math.pow(Math.min(1, (src[i + 2] / 255) * 1.7), 0.4545);
      const l = 0.2126 * r + 0.7152 * g + 0.0722 * b;
      r = l + (r - l) * 0.66; g = l + (g - l) * 0.66; b = l + (b - l) * 0.66;
      const k = Math.min(1, Math.max(0, (l - 0.05) / 0.5)), w = k * k * (3 - 2 * k);
      r = (r * 0.7 + 0.004) * (1 - w) + r * 1.04 * w; g = (g * 0.78 + 0.008) * (1 - w) + g * 0.97 * w; b = (b * 1.0 + 0.02) * (1 - w) + b * 0.88 * w;
      const d = BAYER[(y & 3) * 4 + (x & 3)];
      out[j] = (Math.floor(Math.min(1, Math.max(0, r)) * 31 + 0.5 + d) / 31) * 255;
      out[j + 1] = (Math.floor(Math.min(1, Math.max(0, g)) * 31 + 0.5 + d) / 31) * 255;
      out[j + 2] = (Math.floor(Math.min(1, Math.max(0, b)) * 31 + 0.5 + d) / 31) * 255;
      out[j + 3] = 255;
    }
  }
}
