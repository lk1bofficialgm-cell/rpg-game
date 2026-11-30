// Next-gen engine (Engine Lab step 1): run Embervale on WebGPU when the address has ?gpu=webgpu.
// The classic WebGL engine stays the default and the fallback. Nothing here loads unless asked for.
import * as THREE from 'three';

export type Engine = 'webgl' | 'webgpu';
type GPUMod = typeof import('three/webgpu');

const gpuParam = new URLSearchParams(location.search).get('gpu');
/** ?gpu=webgpu: the new engine. ?gpu=nodes-gl: the same new engine on its WebGL2 backend (for testing where WebGPU can't be seen). */
export const wantGPU = gpuParam === 'webgpu' || gpuParam === 'nodes-gl';
const forceGL = gpuParam === 'nodes-gl';
let W: GPUMod | null = null;

/** Make the renderer: WebGPU if asked for and the device supports it, else the classic WebGL one. */
export async function makeRenderer(canvas: HTMLCanvasElement, mobile: boolean): Promise<{ renderer: THREE.WebGLRenderer; engine: Engine }> {
  if (wantGPU) {
    try {
      const nav = navigator as Navigator & { gpu?: { requestAdapter(): Promise<unknown> } };
      const adapter = forceGL ? true : nav.gpu ? await nav.gpu.requestAdapter() : null;
      if (adapter) {
        W = await import('three/webgpu');
        const r = new W.WebGPURenderer({ canvas, antialias: !mobile, powerPreference: 'high-performance', forceWebGL: forceGL });
        await r.init();
        if (forceGL || (r.backend as { isWebGPUBackend?: boolean }).isWebGPUBackend) {
          // Same API surface the game uses (size, pixel ratio, shadows, tone mapping, render)
          return { renderer: r as unknown as THREE.WebGLRenderer, engine: 'webgpu' };
        }
        r.dispose();
      }
    } catch (e) {
      console.warn('WebGPU could not start, using the classic engine.', e);
    }
    // No WebGPU here: say so in the address, then use the classic engine
    const u = new URL(location.href); u.searchParams.set('gpu', 'unsupported'); history.replaceState(null, '', u);
  }
  return { renderer: new THREE.WebGLRenderer({ canvas, antialias: !mobile, powerPreference: 'high-performance' }), engine: 'webgl' };
}

/** Environment reflections: each engine has its own PMREM generator. */
export function envMap(renderer: THREE.WebGLRenderer, engine: Engine, scene: THREE.Object3D) {
  if (engine === 'webgpu' && W) return new W.PMREMGenerator(renderer as unknown as InstanceType<GPUMod['WebGPURenderer']>).fromScene(scene as THREE.Scene, 0.04).texture;
  return new THREE.PMREMGenerator(renderer).fromScene(scene as THREE.Scene, 0.04).texture;
}

/** The sky in node form (TSL): same gradient + sun as the GLSL one, reading the same live colors. */
export async function gpuSky(dome: THREE.Mesh, glsl: THREE.ShaderMaterial) {
  if (!W) return;
  const T = await import('three/tsl');
  const u = glsl.uniforms;
  const top = T.uniform(u.top.value as THREE.Color), horizon = T.uniform(u.horizon.value as THREE.Color);
  const sunDir = T.uniform(u.sunDir.value as THREE.Vector3), sunColor = T.uniform(u.sunColor.value as THREE.Color);
  const dir = T.normalize(T.positionLocal);
  const h = T.max(dir.y, 0);
  const up = T.mix(horizon, top, T.pow(h, 0.55));
  const base = T.select(dir.y.lessThan(0), horizon.mul(0.9), up);
  const s = T.max(T.dot(dir, T.normalize(sunDir)), 0);
  const m = new W.MeshBasicNodeMaterial({ side: THREE.BackSide, depthWrite: false, fog: false });
  m.colorNode = base.add(sunColor.mul(T.pow(s, 900).mul(3).add(T.pow(s, 12).mul(0.25))));
  dome.material = m;
}

/** The golden goal beam in node form. */
export async function gpuBeam(mesh: THREE.Mesh, glsl: THREE.ShaderMaterial) {
  if (!W) return;
  const T = await import('three/tsl');
  const time = T.uniform(0).onRenderUpdate(() => glsl.uniforms.uTime.value as number);
  const fade = T.uniform(1).onRenderUpdate(() => glsl.uniforms.uFade.value as number);
  const y = T.uv().y;
  const a = T.pow(T.float(1).sub(y), 1.5).mul(T.float(0.6).add(T.sin(y.mul(30).sub(time.mul(4))).mul(0.25)));
  const m = new W.MeshBasicNodeMaterial({ transparent: true, depthWrite: false, blending: THREE.AdditiveBlending, side: THREE.DoubleSide });
  m.colorNode = T.vec3(1, 0.72, 0.22).mul(1.6);
  m.opacityNode = a.mul(fade).mul(0.42);
  mesh.material = m;
}
