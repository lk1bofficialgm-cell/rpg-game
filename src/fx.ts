// Particles, sound effects and music.
import * as THREE from 'three';

// ---------- Particles ----------
interface P { x: number; y: number; z: number; vx: number; vy: number; vz: number; life: number; max: number; size: number; grav: number; r: number; g: number; b: number }

export class Particles {
  private list: P[] = [];
  private mesh: THREE.InstancedMesh;
  private m = new THREE.Matrix4();
  private c = new THREE.Color();
  private readonly max: number;
  private boost = 1;
  constructor(scene: THREE.Scene, max = 900, glow = true) {
    this.max = max;
    const mat = new THREE.MeshBasicMaterial({
      transparent: true, depthWrite: false, blending: glow ? THREE.AdditiveBlending : THREE.NormalBlending, toneMapped: false,
    });
    this.boost = glow ? 2.5 : 1;
    this.mesh = new THREE.InstancedMesh(new THREE.IcosahedronGeometry(1, 0), mat, max);
    this.mesh.instanceColor = new THREE.InstancedBufferAttribute(new Float32Array(max * 3), 3);
    this.mesh.frustumCulled = false;
    this.mesh.count = 0;
    scene.add(this.mesh);
  }
  burst(x: number, y: number, z: number, color: THREE.ColorRepresentation, n: number, speed = 4, size = 0.12, life = 0.6, grav = -9, up = 2) {
    const c = new THREE.Color(color);
    for (let i = 0; i < n && this.list.length < this.max; i++) {
      const a = Math.random() * Math.PI * 2, e = Math.random() * 2 - 1;
      const s = speed * (0.3 + Math.random() * 0.7);
      this.list.push({
        x, y, z, vx: Math.cos(a) * Math.sqrt(1 - e * e) * s, vy: e * s + up, vz: Math.sin(a) * Math.sqrt(1 - e * e) * s,
        life: life * (0.6 + Math.random() * 0.6), max: life, size: size * (0.6 + Math.random() * 0.8), grav, r: c.r, g: c.g, b: c.b,
      });
    }
  }
  ring(x: number, y: number, z: number, color: THREE.ColorRepresentation, n: number, speed: number, size = 0.15, life = 0.6) {
    const c = new THREE.Color(color);
    for (let i = 0; i < n && this.list.length < this.max; i++) {
      const a = (i / n) * Math.PI * 2;
      this.list.push({ x, y, z, vx: Math.cos(a) * speed, vy: 0.5, vz: Math.sin(a) * speed, life, max: life, size, grav: 0, r: c.r, g: c.g, b: c.b });
    }
  }
  update(dt: number) {
    let n = 0;
    for (let i = this.list.length - 1; i >= 0; i--) {
      const p = this.list[i];
      p.life -= dt;
      if (p.life <= 0) { this.list[i] = this.list[this.list.length - 1]; this.list.pop(); continue; }
      p.vy += p.grav * dt;
      p.x += p.vx * dt; p.y += p.vy * dt; p.z += p.vz * dt;
      p.vx *= 0.97; p.vz *= 0.97;
    }
    for (const p of this.list) {
      const k = Math.max(0.01, p.life / p.max);
      const s = p.size * (0.4 + k * 0.6);
      this.m.makeScale(s, s, s).setPosition(p.x, p.y, p.z);
      this.mesh.setMatrixAt(n, this.m);
      this.mesh.setColorAt(n, this.c.setRGB(p.r * k * this.boost, p.g * k * this.boost, p.b * k * this.boost));
      n++;
    }
    this.mesh.count = n;
    this.mesh.instanceMatrix.needsUpdate = true;
    if (this.mesh.instanceColor) this.mesh.instanceColor.needsUpdate = true;
  }
}

// ---------- Sound and music ----------
// All audio lives in sound.ts (synthesised with the Web Audio API); these names stay importable from here.
export { audioStart, isMuted, toggleMute, setVolume, getVolume, sfx, kitSfx, kitSound, soundProbe, matOf, setMusic, musicTick, weatherSfx } from './sound';
