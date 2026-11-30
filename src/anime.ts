// Anime-style villagers for Embervale (shared builder with the Brain station's
// agents): textured hair, big eyes, layered outfits. Colors are set per villager.

import * as THREE from "three";

export type Pose = "idle" | "walk" | "computer" | "interact" | "lab" | "wave";

export type Chibi = {
  group: THREE.Group;
  body: THREE.Group;
  head: THREE.Group;
  legs: THREE.Group[];
  arms: THREE.Group[];
  forearms: THREE.Group[];
  accentMat: THREE.MeshStandardMaterial;
  /** animate one frame */
  animate: (pose: Pose, t: number, dt: number, phase: number) => void;
};

const HAIR = [0x16141f, 0xdcd8ea, 0x232f78, 0x5a1d2e, 0x3a1f5c, 0xc9a27a, 0x0f3b3a, 0xe2a0c4];
const ACCENT = [0x3ff0ff, 0xff3fb4, 0x9b6bff, 0x4ade80, 0xffb020, 0xf87171, 0x38bdf8, 0xe2ff3f];

export const HAIRSTYLES = ["spiky", "long", "ponytail", "beanie", "hood", "buns", "swept"] as const;
export const OUTFITS = ["hoodie", "coat", "vest", "jacket"] as const;
export const EXTRAS = ["none", "headphones", "visor", "mask", "scarf", "glasses", "goggles"] as const;
export type Look = {
  /** outfit colors (fantasy villagers) */
  colors?: { cloth?: number; cloth2?: number; top?: number; skin?: number };
  hair: (typeof HAIRSTYLES)[number];
  outfit: (typeof OUTFITS)[number];
  extra: (typeof EXTRAS)[number];
  accent: number;
  hairColor: number;
};

/** A look for crew member number `slot` (different for every slot). */
export function lookFor(name: string, slot: number): Look {
  const h = hashName(name);
  const i = slot >= 0 ? slot : h % 97;
  return {
    hair: HAIRSTYLES[i % HAIRSTYLES.length],
    outfit: OUTFITS[(i * 3 + 1) % OUTFITS.length],
    extra: EXTRAS[(i * 2 + (i > 4 ? 1 : 0)) % EXTRAS.length],
    accent: ACCENT[(i * 3) % ACCENT.length],
    hairColor: HAIR[(i * 5 + 1) % HAIR.length],
  };
}

export function hashName(name: string) {
  let h = 7;
  for (const c of name) h = (h * 31 + c.charCodeAt(0)) >>> 0;
  return h;
}

export function makeChibi(name: string, look: Look = lookFor(name, -1)): Chibi {
  const h = hashName(name);
  const accent = look.accent;
  const hairCol = look.hairColor;
  const rnd = mulberry(h);

  const cloth = new THREE.MeshStandardMaterial({ color: look.colors?.cloth ?? 0x17151f, roughness: 0.8, metalness: 0.05 });
  const cloth2 = new THREE.MeshStandardMaterial({ color: look.colors?.cloth2 ?? 0x24212f, roughness: 0.85 });
  const skin = new THREE.MeshStandardMaterial({ color: look.colors?.skin ?? 0xf1d3c4, roughness: 0.7 });
  // textured hair: strands, darker roots, lighter tips and an anime shine band
  const hairTex = hairTextures(hairCol);
  const hairMat = new THREE.MeshStandardMaterial({ map: hairTex.map, bumpMap: hairTex.bump, bumpScale: 1.2, roughness: 0.62, metalness: 0, envMapIntensity: 0.5 });
  const hairCapMat = new THREE.MeshStandardMaterial({ map: hairTex.capMap, bumpMap: hairTex.capBump, bumpScale: 1.2, roughness: 0.62, metalness: 0, envMapIntensity: 0.5 });
  const accentMat = new THREE.MeshStandardMaterial({ color: accent, emissive: accent, emissiveIntensity: 0.9, roughness: 0.4 });
  const sole = new THREE.MeshStandardMaterial({ color: 0xe9e7f2, roughness: 0.6 });
  // top layer: dark hoodie/coat, light jacket, or a light shirt under a vest
  const top = look.outfit === "jacket" || look.outfit === "vest"
    ? new THREE.MeshStandardMaterial({ color: look.colors?.top ?? (look.outfit === "jacket" ? 0xe6e3f0 : 0xb9b5cc), roughness: 0.75 })
    : look.colors?.top !== undefined ? new THREE.MeshStandardMaterial({ color: look.colors.top, roughness: 0.8 }) : cloth;

  const mesh = (g: THREE.BufferGeometry, m: THREE.Material, x = 0, y = 0, z = 0) => {
    const o = new THREE.Mesh(g, m);
    o.position.set(x, y, z);
    o.castShadow = true;
    return o;
  };

  const group = new THREE.Group();
  const body = new THREE.Group();
  group.add(body);

  // ---- legs: baggy cargo pants + chunky sneakers ----
  const legs = [-1, 1].map((s) => {
    const hip = new THREE.Group();
    hip.position.set(s * 0.13, 0.62, 0);
    const pant = mesh(new THREE.CylinderGeometry(0.11, 0.13, 0.44, 12), cloth, 0, -0.22, 0);
    hip.add(pant);
    hip.add(mesh(new THREE.BoxGeometry(0.07, 0.12, 0.05), cloth2, s * 0.12, -0.2, 0.02)); // cargo pocket
    const cuff = mesh(new THREE.CylinderGeometry(0.135, 0.135, 0.05, 12), cloth2, 0, -0.43, 0);
    hip.add(cuff);
    const shoe = new THREE.Group();
    shoe.position.set(0, -0.53, 0.03);
    shoe.add(mesh(new THREE.BoxGeometry(0.2, 0.1, 0.3), cloth2, 0, 0.02, 0));
    shoe.add(mesh(new THREE.BoxGeometry(0.21, 0.05, 0.32), sole, 0, -0.05, 0.005));
    shoe.add(mesh(new THREE.BoxGeometry(0.215, 0.02, 0.325), accentMat, 0, -0.02, 0.005));
    hip.add(shoe);
    body.add(hip);
    return hip;
  });

  // ---- torso: hoodie ----
  const torso = mesh(new THREE.CapsuleGeometry(0.22, 0.3, 6, 16), top, 0, 0.86, 0);
  torso.scale.set(1.1, 1, 0.85);
  body.add(torso);
  // hem + zip + glowing panels
  body.add(mesh(new THREE.CylinderGeometry(0.245, 0.25, 0.07, 16), cloth2, 0, 0.64, 0));
  body.add(mesh(new THREE.BoxGeometry(0.06, 0.05, 0.03), new THREE.MeshStandardMaterial({ color: 0x9aa3b8, metalness: 1, roughness: 0.3 }), 0, 0.64, 0.24)); // belt buckle
  body.add(mesh(new THREE.BoxGeometry(0.025, 0.36, 0.02), accentMat, 0, 0.86, 0.19));
  for (const s of [-1, 1]) {
    body.add(mesh(new THREE.BoxGeometry(0.09, 0.03, 0.02), accentMat, s * 0.1, 0.98, 0.18));
    body.add(mesh(new THREE.BoxGeometry(0.03, 0.12, 0.02), accentMat, s * 0.17, 0.78, 0.15));
  }
  // hood bunched behind the neck (accent lining)
  const hood = mesh(new THREE.TorusGeometry(0.2, 0.09, 8, 20, Math.PI * 1.3), cloth2, 0, 1.13, -0.06);
  hood.rotation.set(Math.PI / 2 + 0.25, 0, Math.PI / 2 + 0.6);
  body.add(hood);
  const hoodBack = mesh(new THREE.SphereGeometry(0.2, 16, 12), cloth2, 0, 1.12, -0.2);
  hoodBack.scale.set(1.25, 0.75, 0.7);
  body.add(hoodBack);
  const hoodRim = mesh(new THREE.TorusGeometry(0.19, 0.025, 6, 24, Math.PI), accentMat, 0, 1.2, -0.2);
  hoodRim.rotation.set(-0.5, 0, 0);
  body.add(hoodRim);
  const lining = mesh(new THREE.TorusGeometry(0.2, 0.035, 6, 20, Math.PI * 1.1), accentMat, 0, 1.16, -0.06);
  lining.rotation.copy(hood.rotation);
  body.add(lining);
  if (look.outfit === "coat") {
    // long open coat: skirt down to the knees + tall collar
    const skirt = mesh(new THREE.CylinderGeometry(0.255, 0.33, 0.42, 20, 1, true, Math.PI * 0.62, Math.PI * 1.76), cloth2, 0, 0.45, 0);
    (skirt.material as THREE.Material).side = THREE.DoubleSide;
    body.add(skirt);
    body.add(mesh(new THREE.BoxGeometry(0.02, 0.4, 0.02), accentMat, 0.08, 0.45, 0.27));
    body.add(mesh(new THREE.BoxGeometry(0.02, 0.4, 0.02), accentMat, -0.08, 0.45, 0.27));
  } else if (look.outfit === "vest") {
    for (const s of [-1, 1]) {
      const panel = mesh(new THREE.BoxGeometry(0.17, 0.42, 0.06), cloth, s * 0.12, 0.86, 0.15);
      body.add(panel);
      body.add(mesh(new THREE.BoxGeometry(0.1, 0.06, 0.02), accentMat, s * 0.12, 0.78, 0.19));
    }
  } else if (look.outfit === "jacket") {
    body.add(mesh(new THREE.BoxGeometry(0.42, 0.06, 0.4), accentMat, 0, 0.98, 0)); // chest band
  }

  // ---- arms (shoulder -> elbow) with sleeves and hands ----
  const arms: THREE.Group[] = [];
  const forearms: THREE.Group[] = [];
  for (const s of [-1, 1]) {
    const sh = new THREE.Group();
    sh.position.set(s * 0.3, 1.02, 0);
    sh.add(mesh(new THREE.CapsuleGeometry(0.085, 0.16, 4, 10), top, 0, -0.12, 0));
    sh.add(mesh(new THREE.BoxGeometry(0.03, 0.16, 0.09), accentMat, s * 0.085, -0.1, 0)); // sleeve stripe
    const el = new THREE.Group();
    el.position.set(0, -0.26, 0);
    el.add(mesh(new THREE.CapsuleGeometry(0.07, 0.14, 4, 10), top, 0, -0.1, 0));
    el.add(mesh(new THREE.CylinderGeometry(0.078, 0.078, 0.035, 10), accentMat, 0, -0.19, 0)); // glowing cuff
    el.add(mesh(new THREE.SphereGeometry(0.06, 10, 8), skin, 0, -0.25, 0));
    sh.add(el);
    sh.rotation.z = s * 0.12;
    body.add(sh);
    arms.push(sh);
    forearms.push(el);
  }

  // ---- head: big chibi head, shadowed eyes, spiky hair ----
  const head = new THREE.Group();
  head.position.y = 1.5;
  body.add(head);
  // anime face: rounded skull, narrower jaw and a soft pointed chin (not a ball)
  const face = mesh(faceGeometry(0.3), skin);
  head.add(face);
  head.add(mesh(new THREE.CylinderGeometry(0.075, 0.085, 0.14, 12), skin, 0, -0.3, -0.02)); // neck
  const lineMat = new THREE.MeshBasicMaterial({ color: 0x1a1220 });
  const white = new THREE.MeshBasicMaterial({ color: 0xfbf8ff });
  const irisMat = new THREE.MeshBasicMaterial({ color: accent });
  const irisDark = new THREE.MeshBasicMaterial({ color: new THREE.Color(accent).multiplyScalar(0.45) });
  const browMat = new THREE.MeshStandardMaterial({ color: new THREE.Color(hairCol).multiplyScalar(0.8), roughness: 0.7 });
  for (const s of [-1, 1]) {
    const eye = new THREE.Group();
    eye.position.set(s * 0.108, -0.045, 0.262);
    eye.rotation.y = s * 0.32;
    head.add(eye);
    // white of the eye, a big colored iris with a darker ring, pupil and two highlights
    const sclera = new THREE.Mesh(new THREE.CircleGeometry(0.052, 24), white);
    sclera.scale.set(0.95, 1.12, 1); eye.add(sclera);
    const ring = new THREE.Mesh(new THREE.CircleGeometry(0.04, 24), irisDark);
    ring.scale.set(0.85, 1.1, 1); ring.position.set(s * -0.004, -0.004, 0.001); eye.add(ring);
    const iris = new THREE.Mesh(new THREE.CircleGeometry(0.033, 24), irisMat);
    iris.scale.set(0.85, 1.1, 1); iris.position.set(s * -0.004, -0.008, 0.002); eye.add(iris);
    const pupil = new THREE.Mesh(new THREE.CircleGeometry(0.014, 16), lineMat);
    pupil.scale.set(0.8, 1.2, 1); pupil.position.set(s * -0.004, -0.004, 0.003); eye.add(pupil);
    const hl1 = new THREE.Mesh(new THREE.CircleGeometry(0.011, 12), white); hl1.position.set(s * 0.01, 0.016, 0.004); eye.add(hl1);
    const hl2 = new THREE.Mesh(new THREE.CircleGeometry(0.005, 10), white); hl2.position.set(s * -0.014, -0.02, 0.004); eye.add(hl2);
    // thick upper lash line with a little flick at the outer corner
    const lash = new THREE.Mesh(new THREE.TorusGeometry(0.05, 0.007, 4, 18, Math.PI * 0.9), lineMat);
    lash.scale.set(1, 1.15, 1); lash.rotation.z = Math.PI * 0.05; lash.position.set(0, 0.003, 0.004); eye.add(lash);
    const flick = new THREE.Mesh(new THREE.BoxGeometry(0.03, 0.008, 0.004), lineMat);
    flick.position.set(s * 0.05, 0.04, 0.004); flick.rotation.z = s * 0.5; eye.add(flick);
    // eyebrow
    const brow = mesh(new THREE.TorusGeometry(0.045, 0.006, 4, 12, Math.PI * 0.6), browMat, s * 0.11, 0.06, 0.262);
    brow.rotation.set(0, s * 0.32, Math.PI * 0.2);
    head.add(brow);
    // ear
    const ear = mesh(new THREE.SphereGeometry(0.045, 10, 8), skin, s * 0.285, -0.06, 0.0);
    ear.scale.set(0.5, 1, 0.8); head.add(ear);
  }
  // small nose and mouth
  const nose = mesh(new THREE.ConeGeometry(0.014, 0.035, 6), new THREE.MeshStandardMaterial({ color: 0xe8b8a6, roughness: 0.7 }), 0, -0.105, 0.288);
  nose.rotation.x = Math.PI / 2 + 0.35; head.add(nose);
  const mouth = new THREE.Mesh(new THREE.TorusGeometry(0.024, 0.005, 4, 12, Math.PI * 0.7), new THREE.MeshBasicMaterial({ color: 0x8a3a4a }));
  mouth.position.set(0, -0.155, 0.262); mouth.rotation.set(-0.25, 0, Math.PI + Math.PI * 0.15); head.add(mouth);
  for (const s of [-1, 1]) { // soft blush
    const blush = new THREE.Mesh(new THREE.CircleGeometry(0.03, 12), new THREE.MeshBasicMaterial({ color: 0xff8fa8, transparent: true, opacity: 0.28 }));
    blush.position.set(s * 0.14, -0.11, 0.235); blush.rotation.y = s * 0.55; blush.scale.set(1.3, 0.7, 1); head.add(blush);
  }
  /** A curved, tapering lock of hair from p0 (root) through p1 to p2 (tip). */
  const addLock = (p0: THREE.Vector3, p1: THREE.Vector3, p2: THREE.Vector3, w: number) => {
    const m = mesh(lockGeometry(p0, p1, p2, w, 0.5), hairMat);
    head.add(m);
    return m;
  };
  const V = (x: number, y: number, z: number) => new THREE.Vector3(x, y, z);
  const addSpike = (dir: THREE.Vector3, len: number, r: number, from = 0.27) => {
    dir.normalize();
    const root = dir.clone().multiplyScalar(from).add(V(0, 0.04, -0.04));
    const mid = root.clone().addScaledVector(dir, len * 0.55).add(V(0, -len * 0.05, 0));
    const tip = root.clone().addScaledVector(dir, len).add(V(0, -len * 0.28, -len * 0.08));
    addLock(root, mid, tip, r * 1.25);
  };
  const addCap = () => {
    const cap = mesh(new THREE.SphereGeometry(0.335, 32, 18, 0, Math.PI * 2, 0, Math.PI * 0.5), hairCapMat, 0, 0.02, -0.03);
    cap.rotation.x = -0.42;
    cap.scale.set(1.06, 1.12, 1.08);
    head.add(cap);
  };
  const addBack = () => {
    const back = mesh(new THREE.SphereGeometry(0.325, 28, 16), hairCapMat, 0, -0.04, -0.09);
    back.scale.set(1.04, 1, 0.95);
    head.add(back);
  };
  const addFringe = (len = 0.2, n = 8, sweep = 0) => {
    for (let i = 0; i < n; i++) {
      const x = -0.25 + i * (0.5 / (n - 1)) + (rnd() - 0.5) * 0.02;
      const l = len + rnd() * 0.08;
      const zf = 0.25 - Math.abs(x) * 0.35;
      addLock(V(x * 0.8, 0.27 - Math.abs(x) * 0.25, zf - 0.04), V(x * 1.05 + sweep * 0.05, 0.2 - Math.abs(x) * 0.2, zf + 0.1), V(x * 1.15 + sweep * 0.12 + (rnd() - 0.5) * 0.03, 0.2 - l - Math.abs(x) * 0.15, zf + 0.07), 0.075);
    }
  };
  const addSideLocks = (len = 0.28) => {
    for (const s of [-1, 1]) {
      for (let k = 0; k < 2; k++) {
        const l = len - k * 0.05;
        addLock(V(s * (0.26 - k * 0.02), 0.12, 0.07 - k * 0.11), V(s * (0.34 - k * 0.02), -0.02, 0.09 - k * 0.11), V(s * (0.31 - k * 0.03), 0.02 - l, 0.07 - k * 0.12), 0.075);
      }
    }
  };
  const crown = (n: number, len: number) => {
    for (let i = 0; i < n; i++) {
      const a = Math.PI * 0.22 + (i / n) * Math.PI * 1.56 + (rnd() - 0.5) * 0.25; // skip the face side
      const up = -0.35 + rnd() * 0.9;
      addSpike(new THREE.Vector3(Math.sin(a) * Math.cos(up) * 0.85, Math.sin(up) + 0.05, Math.cos(a) * Math.cos(up) - 0.15), len + rnd() * 0.14, 0.11 + rnd() * 0.04, 0.22);
    }
  };

  switch (look.hair) {
    case "spiky":
      addCap(); addBack(); crown(34, 0.2); addFringe(); addSideLocks();
      for (let i = 0; i < 6; i++) { const a = rnd() * Math.PI * 2; addSpike(new THREE.Vector3(Math.cos(a) * 0.45, 1, Math.sin(a) * 0.45 - 0.35), 0.2 + rnd() * 0.1, 0.1, 0.22); }
      break;
    case "long": {
      addCap(); addBack(); addFringe(0.1, 9); addSideLocks(0.42);
      // flowing locks down the back
      for (let i = 0; i < 11; i++) {
        const a = Math.PI * 0.12 + (i / 10) * Math.PI * 0.76; // around the back (z < 0)
        const x = Math.cos(a) * 0.3, z = Math.sin(a) * -0.3 - 0.05;
        addLock(V(x * 0.9, 0.05, z * 0.9), V(x * 1.25, -0.25, z * 1.2 - 0.04), V(x * 1.15 + (rnd() - 0.5) * 0.05, -0.72 - rnd() * 0.12, z * 1.05 - 0.08), 0.1);
      }
      break;
    }
    case "ponytail": {
      addCap(); addBack(); addFringe(0.18, 8, 0.15); addSideLocks(0.22);
      const tie = mesh(new THREE.TorusGeometry(0.06, 0.025, 6, 16), accentMat, 0, 0.12, -0.33); tie.rotation.x = 0.4; head.add(tie);
      for (let k = 0; k < 4; k++) {
        const ox = (k - 1.5) * 0.035;
        addLock(V(ox, 0.13, -0.33), V(ox * 2, 0.02, -0.52), V(ox * 3 + (rnd() - 0.5) * 0.04, -0.55 - rnd() * 0.08, -0.5), 0.075);
      }
      break;
    }
    case "beanie": {
      addBack(); addFringe(0.2, 7); addSideLocks(0.2);
      const beanieMat = new THREE.MeshStandardMaterial({ color: 0x1d1a2b, roughness: 0.95 });
      const cap = mesh(new THREE.SphereGeometry(0.35, 24, 14, 0, Math.PI * 2, 0, Math.PI * 0.48), beanieMat, 0, 0.06, -0.02);
      cap.rotation.x = -0.25; cap.scale.set(1.04, 1.1, 1.06); head.add(cap);
      const brim = mesh(new THREE.TorusGeometry(0.34, 0.045, 8, 32), accentMat, 0, 0.1, 0.0); brim.rotation.x = Math.PI / 2 - 0.25; head.add(brim);
      const pom = mesh(new THREE.SphereGeometry(0.07, 10, 8), accentMat, 0, 0.45, -0.1); head.add(pom);
      break;
    }
    case "hood": {
      addFringe(0.22, 8); addSideLocks(0.24);
      const hoodMat = new THREE.MeshStandardMaterial({ color: 0x24212f, roughness: 0.85, side: THREE.DoubleSide });
      const up = mesh(new THREE.SphereGeometry(0.4, 24, 16, Math.PI / 2 + 0.95, Math.PI * 2 - 1.9), hoodMat, 0, 0.01, -0.03);
      up.scale.set(1.04, 1.08, 1.05); head.add(up);
      const rim = mesh(new THREE.TorusGeometry(0.33, 0.025, 6, 32, Math.PI * 1.1), accentMat, 0, 0.0, 0.2);
      rim.rotation.set(0, 0, -Math.PI * 0.05); head.add(rim);
      break;
    }
    case "buns":
      addCap(); addBack(); addFringe(0.18, 8); addSideLocks(0.3);
      for (const sx of [-1, 1]) {
        head.add(mesh(new THREE.SphereGeometry(0.12, 14, 10), hairMat, sx * 0.24, 0.3, -0.06));
        const band = mesh(new THREE.TorusGeometry(0.09, 0.02, 6, 16), accentMat, sx * 0.2, 0.25, -0.06); band.rotation.set(0.3, 0, sx * 0.9); head.add(band);
      }
      break;
    case "swept":
      addCap(); addBack(); crown(14, 0.16); addFringe(0.26, 7, -0.6); addSideLocks(0.18);
      break;
  }

  // accessories
  if (look.extra === "headphones") {
    const band = mesh(new THREE.TorusGeometry(0.37, 0.03, 8, 32, Math.PI), cloth2, 0, 0.02, -0.02); band.rotation.z = 0; head.add(band);
    for (const sx of [-1, 1]) {
      const cup = mesh(new THREE.CylinderGeometry(0.1, 0.1, 0.08, 16), cloth2, sx * 0.36, -0.02, -0.02); cup.rotation.z = Math.PI / 2; head.add(cup);
      const ring = mesh(new THREE.TorusGeometry(0.075, 0.018, 6, 20), accentMat, sx * 0.405, -0.02, -0.02); ring.rotation.y = Math.PI / 2; head.add(ring);
    }
  } else if (look.extra === "visor") {
    const visor = mesh(new THREE.CylinderGeometry(0.32, 0.32, 0.09, 24, 1, true, -0.95, 1.9), new THREE.MeshStandardMaterial({ color: accent, emissive: accent, emissiveIntensity: 0.6, transparent: true, opacity: 0.55, side: THREE.DoubleSide }), 0, -0.05, 0);
    head.add(visor);
  } else if (look.extra === "mask") {
    // techwear face mask over the mouth
    const mask = mesh(new THREE.CylinderGeometry(0.3, 0.25, 0.17, 24, 1, true, -1.05, 2.1), new THREE.MeshStandardMaterial({ color: 0x111018, roughness: 0.7, side: THREE.DoubleSide }), 0, -0.19, 0.005);
    head.add(mask);
    head.add(mesh(new THREE.BoxGeometry(0.1, 0.015, 0.02), accentMat, 0, -0.19, 0.29));
  }
  if (look.extra === "glasses") {
    const frame = new THREE.MeshStandardMaterial({ color: 0x2a2a35, metalness: 0.6, roughness: 0.3 });
    for (const sx of [-1, 1]) {
      const rim = mesh(new THREE.TorusGeometry(0.058, 0.007, 6, 20), frame, sx * 0.108, -0.045, 0.285);
      rim.rotation.y = sx * 0.32; head.add(rim);
    }
    head.add(mesh(new THREE.BoxGeometry(0.05, 0.008, 0.008), frame, 0, -0.035, 0.298));
  } else if (look.extra === "goggles") {
    const strap = mesh(new THREE.TorusGeometry(0.335, 0.025, 6, 32), new THREE.MeshStandardMaterial({ color: 0x2b2520, roughness: 0.8 }), 0, 0.17, -0.02);
    strap.rotation.x = Math.PI / 2 - 0.35; head.add(strap);
    for (const sx of [-1, 1]) {
      const g = mesh(new THREE.CylinderGeometry(0.07, 0.07, 0.06, 18), new THREE.MeshStandardMaterial({ color: 0x6b5a3a, metalness: 0.7, roughness: 0.3 }), sx * 0.11, 0.22, 0.21);
      g.rotation.x = Math.PI / 2 - 0.6; head.add(g);
      const lens = mesh(new THREE.CircleGeometry(0.058, 18), new THREE.MeshStandardMaterial({ color: accent, emissive: accent, emissiveIntensity: 0.5, metalness: 0.2, roughness: 0.1 }), sx * 0.11, 0.24, 0.245);
      lens.rotation.x = -0.6; head.add(lens);
    }
  }
  if (look.extra === "scarf") {
    const scarf = mesh(new THREE.TorusGeometry(0.16, 0.06, 8, 20), accentMat, 0, 1.2, 0); scarf.rotation.x = Math.PI / 2; body.add(scarf);
    const tail = mesh(new THREE.BoxGeometry(0.08, 0.3, 0.04), accentMat, 0.1, 1.02, 0.2); tail.rotation.z = 0.15; body.add(tail);
  }

  head.scale.setScalar(1.2);

  // ---- animation ----
  const lerp = (o: THREE.Object3D, x: number, k: number) => { o.rotation.x += (x - o.rotation.x) * k; };
  function animate(pose: Pose, t: number, dt: number, phase: number) {
    const k = Math.min(1, dt * 10);
    const [lA, rA] = arms, [lF, rF] = forearms, [lL, rL] = legs;
    body.position.y = 0;
    head.rotation.y *= 0.9;
    if (pose === "walk") {
      const s = Math.sin(t * 9 + phase);
      lL.rotation.x = s * 0.7; rL.rotation.x = -s * 0.7;
      lA.rotation.x = -s * 0.6; rA.rotation.x = s * 0.6;
      lerp(lF, -0.3, k); lerp(rF, -0.3, k);
      body.position.y = Math.abs(Math.cos(t * 9 + phase)) * 0.05;
      lerp(head, 0, k);
      return;
    }
    lL.rotation.x *= 0.8; rL.rotation.x *= 0.8;
    const breathe = Math.sin(t * 2 + phase) * 0.015;
    body.position.y = breathe;
    if (pose === "computer") {
      // both hands forward on the keyboard, little typing taps
      lerp(lA, -0.75, k); lerp(rA, -0.75, k);
      lF.rotation.x = -0.85 + Math.max(0, Math.sin(t * 16 + phase)) * 0.18;
      rF.rotation.x = -0.85 + Math.max(0, Math.sin(t * 16 + phase + 2)) * 0.18;
      lerp(head, 0.18, k);
    } else if (pose === "interact") {
      // reach out and swipe a holo panel
      lerp(lA, -0.1, k); lerp(lF, -0.2, k);
      rA.rotation.x = -1.35 + Math.sin(t * 2.2 + phase) * 0.15;
      rA.rotation.y = Math.sin(t * 1.4 + phase) * 0.35;
      lerp(rF, -0.35, k);
      lerp(head, -0.05, k);
    } else if (pose === "lab") {
      // careful two-hand work at the bench
      lA.rotation.x = -0.9 + Math.sin(t * 3 + phase) * 0.12;
      rA.rotation.x = -1.0 + Math.sin(t * 3.7 + phase + 1) * 0.15;
      lerp(lF, -0.9, k); lerp(rF, -0.7, k);
      lerp(head, 0.28, k);
      head.rotation.y = Math.sin(t * 0.8 + phase) * 0.15;
    } else if (pose === "wave") {
      lerp(lA, 0, k); lerp(lF, -0.1, k);
      rA.rotation.x = -2.7;
      rF.rotation.x = -0.4 + Math.sin(t * 6 + phase) * 0.35;
      lerp(head, -0.08, k);
    } else {
      // idle: relaxed, hands near pockets, looking around
      lerp(lA, 0.05, k * 0.5); lerp(rA, 0.05, k * 0.5);
      lerp(lF, -0.15, k * 0.5); lerp(rF, -0.15, k * 0.5);
      lerp(head, 0, k);
      head.rotation.y = Math.sin(t * 0.5 + phase) * 0.35;
    }
    rA.rotation.y *= pose === "interact" ? 1 : 0.9;
    accentMat.emissiveIntensity = pose === "idle" ? 0.6 : 0.9 + Math.sin(t * 4 + phase) * 0.25;
  }

  group.traverse((o) => { o.castShadow = (o as THREE.Mesh).isMesh; });
  return { group, body, head, legs, arms, forearms, accentMat, animate };
}

/** Which animation a status uses. */
export function poseFor(status: string): Pose {
  switch (status) {
    case "coding": case "writing": case "accounting": case "publishing": return "computer";
    case "researching": case "browsing": case "remembering": case "thinking": return "interact";
    case "designing": case "testing": return "lab";
    case "waiting": return "wave";
    default: return "idle";
  }
}

function mulberry(seed: number) {
  let a = seed || 1;
  return () => {
    a |= 0; a = (a + 0x6d2b79f5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

/** Hair textures drawn in code: strands, root-to-tip shading and a shine band. */
function hairTextures(base: number) {
  const make = (w: number, h: number, vertical: boolean, shineAt: number) => {
    const c = document.createElement("canvas");
    c.width = w; c.height = h;
    const g = c.getContext("2d")!;
    const b = document.createElement("canvas");
    b.width = w; b.height = h;
    const bg = b.getContext("2d")!;
    const col = new THREE.Color(base);
    const css = (k: number, a = 1) => `rgba(${Math.min(255, col.r * 255 * k) | 0},${Math.min(255, col.g * 255 * k) | 0},${Math.min(255, col.b * 255 * k) | 0},${a})`;
    // root (dark) to tip (light) along v
    const grad = vertical ? g.createLinearGradient(0, 0, 0, h) : g.createLinearGradient(0, h, 0, 0);
    grad.addColorStop(0, css(0.55)); grad.addColorStop(0.5, css(0.95)); grad.addColorStop(1, css(1.25));
    g.fillStyle = grad; g.fillRect(0, 0, w, h);
    bg.fillStyle = "#808080"; bg.fillRect(0, 0, w, h);
    // strands
    for (let i = 0; i < w * 1.6; i++) {
      const x = Math.random() * w;
      const k = 0.6 + Math.random() * 0.8;
      g.strokeStyle = css(k, 0.35 + Math.random() * 0.4);
      g.lineWidth = 0.6 + Math.random() * 1.6;
      const wob = (Math.random() - 0.5) * 6;
      g.beginPath(); g.moveTo(x, 0); g.bezierCurveTo(x + wob, h * 0.33, x - wob, h * 0.66, x + wob * 0.5, h); g.stroke();
      const v = (k * 128) | 0;
      bg.strokeStyle = `rgb(${v},${v},${v})`;
      bg.lineWidth = g.lineWidth;
      bg.beginPath(); bg.moveTo(x, 0); bg.bezierCurveTo(x + wob, h * 0.33, x - wob, h * 0.66, x + wob * 0.5, h); bg.stroke();
    }
    // anime shine band: a wavy light ring with sharp notches
    const y0 = h * shineAt;
    g.fillStyle = css(1.9, 0.55);
    g.beginPath();
    g.moveTo(0, y0);
    for (let x = 0; x <= w; x += w / 16) g.lineTo(x, y0 + (Math.sin(x * 0.2) * 3) + ((x / (w / 16)) % 2 ? 9 : -2));
    for (let x = w; x >= 0; x -= w / 16) g.lineTo(x, y0 + 14 + ((x / (w / 16)) % 2 ? 2 : 16));
    g.closePath(); g.fill();
    const tex = (cv: HTMLCanvasElement, srgb: boolean) => {
      const t = new THREE.CanvasTexture(cv);
      if (srgb) t.colorSpace = THREE.SRGBColorSpace;
      t.wrapS = THREE.RepeatWrapping;
      t.anisotropy = 4;
      return t;
    };
    return { map: tex(c, true), bump: tex(b, false) };
  };
  // locks: root at v=0. caps (spheres): v runs top -> bottom, shine near the crown
  const lock = make(128, 256, false, 0.35);
  const cap = make(512, 256, true, 0.3);
  cap.map.repeat.set(3, 1); cap.bump.repeat.set(3, 1);
  return { map: lock.map, bump: lock.bump, capMap: cap.map, capBump: cap.bump };
}

/** A tapering tube along a curve, flattened so it lies on the head like a lock of hair. */
function lockGeometry(p0: THREE.Vector3, p1: THREE.Vector3, p2: THREE.Vector3, width: number, flat: number) {
  const curve = new THREE.QuadraticBezierCurve3(p0, p1, p2);
  const segs = 10, ring = 8;
  const pos: number[] = [], uv: number[] = [], idx: number[] = [];
  const center = new THREE.Vector3(0, 0, -0.03);
  for (let i = 0; i <= segs; i++) {
    const t = i / segs;
    const p = curve.getPoint(t);
    const tan = curve.getTangent(t).normalize();
    const radial = p.clone().sub(center).normalize();
    const side = new THREE.Vector3().crossVectors(tan, radial).normalize();
    const nrm = new THREE.Vector3().crossVectors(side, tan).normalize();
    const r = width * Math.pow(1 - t, 0.85) * (t < 0.15 ? 0.75 + t * 1.6 : 1) + 0.002;
    for (let j = 0; j <= ring; j++) {
      const a = (j / ring) * Math.PI * 2;
      const q = p.clone().addScaledVector(side, Math.cos(a) * r).addScaledVector(nrm, Math.sin(a) * r * flat);
      pos.push(q.x, q.y, q.z);
      uv.push(j / ring, t);
    }
  }
  for (let i = 0; i < segs; i++) {
    for (let j = 0; j < ring; j++) {
      const a = i * (ring + 1) + j, b = a + ring + 1;
      idx.push(a, b, a + 1, b, b + 1, a + 1);
    }
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
  g.setAttribute("uv", new THREE.Float32BufferAttribute(uv, 2));
  g.setIndex(idx);
  g.computeVertexNormals();
  return g;
}

// ---------- Embervale villagers ----------
import type { Model } from './models';

/** Wrap an anime character as a game Model with its own idle/walk animation. */
export function animeVillager(name: string, look: Look, scale = 1.25, extra?: (c: Chibi) => void): Model & { tick: (dt: number, moving: boolean, t: number) => void } {
  const c = makeChibi(name, look);
  extra?.(c);
  c.group.scale.setScalar(scale);
  const root = new THREE.Group();
  root.add(c.group);
  const mats: THREE.MeshStandardMaterial[] = [];
  c.group.traverse((o) => {
    const m = (o as THREE.Mesh).material as THREE.MeshStandardMaterial | undefined;
    if (m && (m as THREE.MeshStandardMaterial).isMeshStandardMaterial && !mats.includes(m)) {
      m.userData.baseEmissive = m.emissive.clone();
      m.userData.baseIntensity = m.emissiveIntensity;
      mats.push(m);
    }
  });
  const phase = Math.random() * 6;
  return {
    root, mats, parts: {},
    tick(dt, moving, t) { c.animate(moving ? 'walk' : 'idle', t, dt, phase); },
  };
}

/** A sheathed katana-style sword worn on the back. */
export function backSword(c: Chibi, accent: number) {
  const g = new THREE.Group();
  const sheath = new THREE.Mesh(new THREE.BoxGeometry(0.07, 1.0, 0.05), new THREE.MeshStandardMaterial({ color: 0x1b1622, roughness: 0.5 }));
  sheath.position.y = 0.5;
  g.add(sheath);
  const band = new THREE.Mesh(new THREE.BoxGeometry(0.08, 0.04, 0.06), new THREE.MeshStandardMaterial({ color: accent, emissive: accent, emissiveIntensity: 0.6 }));
  band.position.y = 0.7; g.add(band);
  const grip = new THREE.Mesh(new THREE.CylinderGeometry(0.03, 0.03, 0.28, 8), new THREE.MeshStandardMaterial({ color: 0x3a2a1a }));
  grip.position.y = 1.15; g.add(grip);
  const guard = new THREE.Mesh(new THREE.CylinderGeometry(0.07, 0.07, 0.02, 12), new THREE.MeshStandardMaterial({ color: 0xc9a35a, metalness: 0.8, roughness: 0.3 }));
  guard.position.y = 1.0; g.add(guard);
  g.position.set(0.05, 0.55, -0.22);
  g.rotation.z = 0.7;
  c.body.add(g);
}

/** Anime head shape: a sphere with a narrower jaw and a soft, slightly pointed chin. */
function faceGeometry(r: number) {
  const g = new THREE.SphereGeometry(r, 32, 24);
  const p = g.attributes.position;
  for (let i = 0; i < p.count; i++) {
    let x = p.getX(i), y = p.getY(i), z = p.getZ(i);
    const ny = y / r;
    if (ny < 0) {
      const k = -ny;
      x *= 1 - 0.34 * Math.pow(k, 1.3);
      z *= z > 0 ? 1 - 0.08 * k : 1 - 0.28 * k;
      y *= 1 + 0.2 * k;
      if (z > 0) z += 0.03 * r * Math.pow(k, 2) * (1 - Math.abs(x) / r); // chin comes forward a touch
    }
    // flatter face front, fuller back of the skull
    if (z > 0) z *= 0.93;
    p.setXYZ(i, x * 1.02, y * 1.04, z);
  }
  g.computeVertexNormals();
  return g;
}
