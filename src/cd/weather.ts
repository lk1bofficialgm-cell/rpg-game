// @ts-nocheck
// Owner's Claude Design model code (three-d-stage export), ported as-is. Do not hand-edit: re-export from Claude Design instead.
// Battle-wear pass: dents (vertex jitter), per-facet tone, mud, rust streaks, scratches, blood. Bakes vertex colors.
export function weather(THREE, root, o = {}) {
  const { seed = 1, dirt = 1, rust = 0, dent = 1, blood = .5, ground = 0, tint = [.4, .31, .22] } = o;
  const hs = (a, b, c, s) => { let h = Math.imul(a | 0, 374761393) ^ Math.imul((b | 0) + 1013, 668265263) ^ Math.imul((c | 0) + 7919, 2246822519) ^ Math.imul(s + 1, 3266489917); h = Math.imul(h ^ (h >>> 15), 2246822519); h ^= h >>> 13; h = Math.imul(h, 3266489917); h ^= h >>> 16; return (h >>> 0) / 4294967295; };
  const sm = (t) => t * t * (3 - 2 * t);
  const noise = (x, y, z, s) => { const ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z), fx = sm(x - ix), fy = sm(y - iy), fz = sm(z - iz); let r = 0; for (let k = 0; k < 8; k++) { const a = k & 1, b = (k >> 1) & 1, c = (k >> 2) & 1; r += hs(ix + a, iy + b, iz + c, s) * (a ? fx : 1 - fx) * (b ? fy : 1 - fy) * (c ? fz : 1 - fz); } return r; };
  const cl = (x) => Math.min(1, Math.max(0, x));
  const mix = (c, t, tg) => c * (1 - t) + c * tg * t;
  root.updateMatrixWorld(true);
  const meshes = []; root.traverse((m) => m.isMesh && meshes.push(m));
  const v = new THREE.Vector3(), W = [new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3()];
  for (const mesh of meshes) {
    const mat = mesh.material;
    if (!mat.isMeshStandardMaterial || mat.emissiveIntensity > 0 || mesh.userData.decal) continue;
    mat.vertexColors = true; mat.needsUpdate = true;
    const fab = /cloth|cape|plume|tabard|leather|under|skin|loin|membrane|wrap|grip|padding|char|wood|fur|hair|paint/.test(mat.name);
    const dK = mat.userData.dirtK ?? 1;
    const g = mesh.geometry.index ? mesh.geometry.toNonIndexed() : mesh.geometry;
    const pos = g.attributes.position, n = pos.count;
    g.computeBoundingBox(); const sz = g.boundingBox.getSize(v); const amp = Math.min(.012, Math.max(sz.x, sz.y, sz.z) * .035) * dent * (fab ? .5 : 1);
    if (amp > 0) for (let i = 0; i < n; i++) {
      const x = pos.getX(i), y = pos.getY(i), z = pos.getZ(i), qx = Math.round(x * 400), qy = Math.round(y * 400), qz = Math.round(z * 400);
      pos.setXYZ(i, x + (hs(qx, qy, qz, seed) - .5) * 2 * amp, y + (hs(qx, qy, qz, seed + 1) - .5) * 2 * amp, z + (hs(qx, qy, qz, seed + 2) - .5) * 2 * amp);
    }
    g.computeVertexNormals();
    const col = new Float32Array(n * 3);
    for (let t = 0; t < n / 3; t++) {
      let cx = 0, cy = 0, cz = 0;
      for (let k = 0; k < 3; k++) { W[k].fromBufferAttribute(pos, t * 3 + k).applyMatrix4(mesh.matrixWorld); cx += W[k].x / 3; cy += W[k].y / 3; cz += W[k].z / 3; }
      const f = 1 + (hs(t, seed, 7, seed) - .5) * (fab ? .18 : .3); let r = f, gg = f, b = f;
      const nz = noise(cx * 6, cy * 6, cz * 6, seed + 3);
      const d = Math.min(.9, dK * (dirt * (.15 + .65 * nz * nz) + dirt * ground * Math.max(0, (.55 - cy) / .55) * .95));
      r = mix(r, d, tint[0]); gg = mix(gg, d, tint[1]); b = mix(b, d, tint[2]);
      const B = cl((noise(cx * 9 + 3, cy * 9, cz * 9, seed + 13) - .68) / .1) * blood;
      if (!fab) {
        const R = cl((noise(cx * 14 + 5, cy * 2.2, cz * 14, seed + 9) - .55) / .2) * rust;
        r = mix(r, R, 1.0); gg = mix(gg, R, .42); b = mix(b, R, .18);
        if (hs(t, 3, 5, seed) < .09) { const s = dK < 1 ? 1.5 : 1.3; r *= s; gg *= s; b *= s; }
        r = mix(r, B * .8, .5); gg = mix(gg, B * .8, .12); b = mix(b, B * .8, .1);
      } else {
        r = mix(r, B, .55); gg = mix(gg, B, .13); b = mix(b, B, .1);
      }
      for (let k = 0; k < 3; k++) { col[(t * 3 + k) * 3] = r; col[(t * 3 + k) * 3 + 1] = gg; col[(t * 3 + k) * 3 + 2] = b; }
    }
    g.setAttribute('color', new THREE.BufferAttribute(col, 3));
    mesh.geometry = g;
  }
  return root;
}

// Darker, warmer studio for the grimy look. Call right after stage.ready, before setObject.
export function mood(THREE, stage, o = {}) {
  const { hemi = .5, key = 2.6, keyColor = 0xffe2c0, exposure = 1.1, sky = 0xa0a8c0, gnd = 0x2a2219 } = o;
  const r = stage._renderer; r.toneMapping = THREE.ACESFilmicToneMapping; r.toneMappingExposure = exposure;
  stage._scene.traverse((l) => { if (l.isHemisphereLight) { l.intensity = hemi; l.color.set(sky); l.groundColor.set(gnd); } });
  stage._key.intensity = key; stage._key.color.set(keyColor);
}
