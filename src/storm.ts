// Thunderstorms over the valley: rain streaks around the camera, splashes on the ground, forked lightning that
// lights the whole world for a blink, and thunder that arrives late when the strike is far away.
// A storm builds, rages for a minute or two, and clears. Now and then a bolt finds a monster near the hero.
//
//   const storm = createStorm(scene, groundY, mobile)
//   storm.update(dt, { x, z, outside })  -> returns a strike point when a bolt lands (main.ts deals the damage)
//   storm.level   0 clear .. 1 full storm (main.ts darkens the sky, wets the ground, swells the rain sound)
//   storm.flash   0 .. 1 while lightning is lighting the world
//   storm.force(on)  start or end a storm now (debug, ?weather=storm)
import * as THREE from 'three';

export interface Strike { x: number; y: number; z: number; dist: number; near: boolean }
export interface Storm {
  readonly level: number;
  readonly flash: number;
  update(dt: number, at: { x: number; z: number; outside: boolean }): Strike | null;
  force(on: boolean): void;
  /** strike on the next frame (debug) */
  boltNow(): void;
  /** called by main.ts to pick a strike target: returns a point or null for a strike in the open */
  pickTarget: ((x: number, z: number) => { x: number; z: number } | null) | null;
}

const BOX = 34; // rain falls in a box this wide around the hero, wrapping as the hero walks
const TOP = 26;

export function createStorm(scene: THREE.Scene, groundY: (x: number, z: number) => number, mobile: boolean): Storm {
  // ---------- Rain: line streaks moved entirely in the vertex shader (no per-frame CPU work) ----------
  const N = mobile ? 1400 : 3600;
  const pos = new Float32Array(N * 2 * 3), end = new Float32Array(N * 2), seed = new Float32Array(N * 2);
  for (let i = 0; i < N; i++) {
    const x = Math.random() * BOX, y = Math.random() * TOP, z = Math.random() * BOX, s = Math.random();
    for (let k = 0; k < 2; k++) {
      const j = i * 2 + k;
      pos.set([x, y, z], j * 3); end[j] = k; seed[j] = s;
    }
  }
  const geo = new THREE.BufferGeometry();
  geo.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  geo.setAttribute('aEnd', new THREE.BufferAttribute(end, 1));
  geo.setAttribute('aSeed', new THREE.BufferAttribute(seed, 1));
  const U = {
    uTime: { value: 0 }, uCenter: { value: new THREE.Vector3() }, uLevel: { value: 0 }, uFlash: { value: 0 },
    uWind: { value: new THREE.Vector2(3.2, 1.4) },
  };
  const rainMat = new THREE.ShaderMaterial({
    uniforms: U, transparent: true, depthWrite: false,
    vertexShader: `
      attribute float aEnd; attribute float aSeed;
      uniform float uTime; uniform vec3 uCenter; uniform float uLevel; uniform vec2 uWind;
      varying float vA;
      void main() {
        float speed = 24.0 + aSeed * 10.0;
        float y = mod(position.y - uTime * speed, ${TOP.toFixed(1)});
        float fall = (${TOP.toFixed(1)} - y) / speed;          // seconds this drop has been falling
        vec2 drift = uWind * fall;
        vec2 xz = mod(position.xz + drift - uCenter.xz + ${(BOX / 2).toFixed(1)}, ${BOX.toFixed(1)}) - ${(BOX / 2).toFixed(1)} + uCenter.xz;
        vec3 p = vec3(xz.x, uCenter.y - 4.0 + y, xz.y);
        // the streak's tail trails back up along its path
        float len = 0.55 + aSeed * 0.5;
        p += aEnd * vec3(uWind.x / speed, 1.0, uWind.y / speed) * len;
        // only some drops show in light rain
        vA = step(aSeed, uLevel) * (0.35 + 0.65 * aEnd);
        gl_Position = projectionMatrix * modelViewMatrix * vec4(p, 1.0);
      }`,
    fragmentShader: `
      uniform float uLevel; uniform float uFlash; varying float vA;
      void main() {
        if (vA < 0.01) discard;
        vec3 c = mix(vec3(0.62, 0.68, 0.76), vec3(0.95, 0.97, 1.0), uFlash);
        gl_FragColor = vec4(c, vA * (0.22 + uFlash * 0.4) * min(1.0, uLevel * 1.6));
      }`,
  });
  const rain = new THREE.LineSegments(geo, rainMat);
  rain.frustumCulled = false;
  rain.visible = false;
  rain.renderOrder = 5;
  scene.add(rain);

  // ---------- Splashes: tiny rings that pop on the ground near the hero ----------
  const SPL = mobile ? 40 : 90;
  const ringGeo = new THREE.RingGeometry(0.06, 0.11, 10).rotateX(-Math.PI / 2);
  const ringMat = new THREE.MeshBasicMaterial({ color: '#b8c3d1', transparent: true, opacity: 0.5, depthWrite: false });
  const rings = new THREE.InstancedMesh(ringGeo, ringMat, SPL);
  rings.frustumCulled = false;
  rings.visible = false;
  scene.add(rings);
  const splash = Array.from({ length: SPL }, () => ({ x: 0, y: -999, z: 0, t: 1 + Math.random() }));
  const m4 = new THREE.Matrix4(), q = new THREE.Quaternion(), sv = new THREE.Vector3(), pv = new THREE.Vector3();

  // ---------- Lightning: a forked bolt made of line segments, drawn bright for a blink ----------
  const boltMat = new THREE.LineBasicMaterial({ color: '#e8f0ff', transparent: true, opacity: 0, blending: THREE.AdditiveBlending, depthWrite: false, fog: false });
  const glowMat = new THREE.LineBasicMaterial({ color: '#8fb0ff', transparent: true, opacity: 0, blending: THREE.AdditiveBlending, depthWrite: false, fog: false });
  const boltGeo = new THREE.BufferGeometry();
  const bolt = new THREE.LineSegments(boltGeo, boltMat);
  const boltGlow = new THREE.LineSegments(boltGeo, glowMat);
  boltGlow.position.set(0.14, 0, 0.1); // lines are 1px in WebGL: a second, offset copy fattens the bolt
  for (const b of [bolt, boltGlow]) { b.frustumCulled = false; b.visible = false; b.renderOrder = 6; scene.add(b); }
  const boltLight = new THREE.PointLight('#cfdcff', 0, 90, 1.2);
  scene.add(boltLight);

  function makeBolt(x: number, gy: number, z: number) {
    const pts: number[] = [];
    const seg = (ax: number, ay: number, az: number, bx: number, by: number, bz: number, jag: number, depth: number) => {
      const steps = depth === 0 ? 14 : 6;
      let px = ax, py = ay, pz = az;
      for (let i = 1; i <= steps; i++) {
        const k = i / steps;
        let nx = ax + (bx - ax) * k, ny = ay + (by - ay) * k, nz = az + (bz - az) * k;
        if (i < steps) { nx += (Math.random() - 0.5) * jag; nz += (Math.random() - 0.5) * jag; }
        pts.push(px, py, pz, nx, ny, nz);
        // forks peel off the main channel and die out in the air
        if (depth === 0 && i > 2 && i < steps - 2 && Math.random() < 0.28) {
          const fx = nx + (Math.random() - 0.5) * 9, fz = nz + (Math.random() - 0.5) * 9, fy = ny - 4 - Math.random() * 6;
          seg(nx, ny, nz, fx, fy, fz, jag * 0.6, 1);
        }
        px = nx; py = ny; pz = nz;
      }
    };
    const top = gy + 46;
    seg(x + (Math.random() - 0.5) * 10, top, z + (Math.random() - 0.5) * 10, x, gy, z, 3.2, 0);
    boltGeo.setAttribute('position', new THREE.Float32BufferAttribute(pts, 3));
    boltGeo.computeBoundingSphere();
  }

  // ---------- State ----------
  type Phase = 'clear' | 'building' | 'raging' | 'clearing';
  let phase: Phase = 'clear';
  let phaseT = 0, phaseLen = 150 + Math.random() * 120; // first storm after 2.5-4.5 minutes outside
  let level = 0, flash = 0, boltT = 0, nextBolt = 4, flicker: number[] = [], time = 0;
  const forced = new URLSearchParams(location.search).get('weather');
  if (forced === 'storm') { phase = 'raging'; phaseLen = 1e9; level = 1; }
  if (forced === 'clear') phaseLen = 1e9;

  const self: Storm = {
    get level() { return level; },
    get flash() { return flash; },
    pickTarget: null,
    boltNow() { nextBolt = 0; },
    force(on: boolean) {
      if (on) { phase = 'building'; phaseT = 0; phaseLen = 6; }
      else { phase = 'clearing'; phaseT = 0; phaseLen = 8; }
    },
    update(dt, at) {
      time += dt;
      phaseT += dt;
      if (phaseT > phaseLen) {
        phaseT = 0;
        if (phase === 'clear') { phase = 'building'; phaseLen = 22; }
        else if (phase === 'building') { phase = 'raging'; phaseLen = 70 + Math.random() * 70; nextBolt = 2; }
        else if (phase === 'raging') { phase = 'clearing'; phaseLen = 25; }
        else { phase = 'clear'; phaseLen = 200 + Math.random() * 200; }
      }
      const k = Math.min(1, phaseT / phaseLen);
      const target = phase === 'clear' ? 0 : phase === 'building' ? k : phase === 'raging' ? 1 : 1 - k;
      level += (target - level) * Math.min(1, dt * 2);
      if (!at.outside) {
        rain.visible = rings.visible = bolt.visible = boltGlow.visible = false;
        boltLight.intensity = 0; flash = 0;
        return null;
      }

      // rain
      U.uTime.value = time;
      U.uCenter.value.set(at.x, groundY(at.x, at.z), at.z);
      U.uLevel.value = level;
      U.uWind.value.set(3.2 + Math.sin(time * 0.13) * 1.5, 1.4 + Math.cos(time * 0.09) * 1.2);
      rain.visible = level > 0.02;

      // splashes
      rings.visible = level > 0.15;
      if (rings.visible) {
        for (let i = 0; i < SPL; i++) {
          const s = splash[i];
          s.t += dt * (2.4 + i % 3 * 0.3);
          if (s.t >= 1 && Math.random() < level * 0.6) {
            s.x = at.x + (Math.random() - 0.5) * 22; s.z = at.z + (Math.random() - 0.5) * 22;
            s.y = groundY(s.x, s.z) + 0.03; s.t = 0;
          }
          const vis = s.t < 1;
          const sc = vis ? 0.4 + s.t * 2.2 : 0.0001;
          m4.compose(pv.set(s.x, vis ? s.y : -999, s.z), q, sv.set(sc, 1, sc));
          rings.setMatrixAt(i, m4);
        }
        rings.instanceMatrix.needsUpdate = true;
        ringMat.opacity = 0.45 * level;
      }

      // lightning
      let strike: Strike | null = null;
      nextBolt -= dt;
      if (phase === 'raging' && level > 0.7 && nextBolt <= 0) {
        nextBolt = 6 + Math.random() * 12;
        const tgt = Math.random() < 0.3 && self.pickTarget ? self.pickTarget(at.x, at.z) : null;
        let x: number, z: number;
        if (tgt) { x = tgt.x; z = tgt.z; }
        else { const a = Math.random() * Math.PI * 2, d = 18 + Math.random() * 50; x = at.x + Math.cos(a) * d; z = at.z + Math.sin(a) * d; }
        const gy = groundY(x, z);
        makeBolt(x, gy, z);
        boltLight.position.set(x, gy + 8, z);
        boltT = 0;
        // two or three quick pulses, like the real thing
        flicker = [0, 0.09 + Math.random() * 0.05, 0.2 + Math.random() * 0.1].slice(0, 2 + (Math.random() < 0.6 ? 1 : 0));
        const dist = Math.hypot(x - at.x, z - at.z);
        strike = { x, y: gy, z, dist, near: !!tgt };
      }
      boltT += dt;
      let f = 0;
      for (const t0 of flicker) { const d = boltT - t0; if (d >= 0 && d < 0.14) f = Math.max(f, 1 - d / 0.14); }
      // a soft after-glow so the sky stays pale for a moment
      f = Math.max(f, flicker.length ? Math.max(0, 0.35 - (boltT - flicker[flicker.length - 1]) * 0.9) : 0);
      flash = f;
      bolt.visible = boltGlow.visible = f > 0.05 && boltT < 0.45;
      boltMat.opacity = Math.min(1, f * 1.4);
      glowMat.opacity = f * 0.5;
      boltLight.intensity = f * 220;
      U.uFlash.value = f;
      return strike;
    },
  };
  return self;
}
