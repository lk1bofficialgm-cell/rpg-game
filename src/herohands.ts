// The rust-knight hero's hands. The model was generated with flat, open hands and has no finger bones.
// closeFists() reshapes the hand geometry once, in the rest pose, and adds two grip sockets for held gear.
import * as THREE from 'three';

/** Reshape both hands of a freshly loaded hero (rest pose). Adds empty Object3Ds named 'gripR' and 'gripL' under the hand bones. */
export function closeFists(inner: THREE.Object3D): void {
  // TEMP diagnostic dump
  const dump: Record<string, unknown> = {};
  inner.updateMatrixWorld(true);
  inner.traverse((ob) => {
    const sm = ob as THREE.SkinnedMesh;
    if (!sm.isSkinnedMesh) return;
    const g = sm.geometry, pos = g.getAttribute('position'), si = g.getAttribute('skinIndex'), sw = g.getAttribute('skinWeight'), uv = g.getAttribute('uv');
    const names = sm.skeleton.bones.map((b) => b.name);
    dump.names = names;
    dump.posType = [pos.array.constructor.name, pos.normalized, pos.itemSize, pos.count, (pos as THREE.InterleavedBufferAttribute).isInterleavedBufferAttribute === true];
    dump.idxCount = g.index ? g.index.count : 0;
    dump.bones = Object.fromEntries(sm.skeleton.bones.map((b) => [b.name, b.matrixWorld.toArray()]));
    dump.meshWorld = sm.matrixWorld.toArray();
    dump.bindMatrix = sm.bindMatrix.toArray();
    const p = new THREE.Vector3();
    const all: number[] = [];
    for (let i = 0; i < pos.count; i++) {
      sm.getVertexPosition(i, p).applyMatrix4(sm.matrixWorld);
      all.push(+p.x.toFixed(4), +p.y.toFixed(4), +p.z.toFixed(4));
    }
    dump.pos = all;
    dump.si = Array.from({ length: pos.count * 4 }, (_, k) => si.getComponent(Math.floor(k / 4), k % 4));
    dump.sw = Array.from({ length: pos.count * 4 }, (_, k) => +sw.getComponent(Math.floor(k / 4), k % 4).toFixed(3));
    dump.uv = Array.from({ length: pos.count * 2 }, (_, k) => +uv.getComponent(Math.floor(k / 2), k % 2).toFixed(4));
    dump.index = g.index ? Array.from(g.index.array) : [];
  });
  (window as unknown as { __handsDump: unknown }).__handsDump = dump;
}
