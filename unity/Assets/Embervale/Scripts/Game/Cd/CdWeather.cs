// Port of web/src/cd/weather.ts
// @ts-nocheck
// Owner's Claude Design model code (three-d-stage export), ported as-is. Do not hand-edit: re-export from Claude Design instead.
// Battle-wear pass: dents (vertex jitter), per-facet tone, mud, rust streaks, scratches, blood. Bakes vertex colors.
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Embervale
{
    public static partial class CdWeather
    {
        /// <summary>The options object of weather(): `{ seed = 1, dirt = 1, rust = 0, dent = 1, blood = .5, ground = 0, tint = [.4, .31, .22] }`.</summary>
        public class WeatherOptions
        {
            public double seed = 1, dirt = 1, rust = 0, dent = 1, blood = .5, ground = 0;
            public double[] tint = { .4, .31, .22 };
        }

        /// <summary>The options object of mood(): `{ hemi = .5, key = 2.6, keyColor = 0xffe2c0, exposure = 1.1, sky = 0xa0a8c0, gnd = 0x2a2219 }`.</summary>
        public class MoodOptions
        {
            public double hemi = .5, key = 2.6;
            public int keyColor = 0xffe2c0;
            public double exposure = 1.1;
            public int sky = 0xa0a8c0, gnd = 0x2a2219;
        }

        /// <summary>The Claude Design turntable stage that mood() dresses (only the three members it touches).</summary>
        public class Stage
        {
            public THREE.WebGLRenderer _renderer;
            public THREE.Scene _scene;
            public THREE.Light _key;
        }

        static readonly Regex fabRe = new Regex("cloth|cape|plume|tabard|leather|under|skin|loin|membrane|wrap|grip|padding|char|wood|fur|hair|paint");

        // PORT: the web function takes the three.js module as its first argument (`weather(THREE, root, o)`); here THREE is a static class, so it is not passed.
        public static THREE.Object3D weather(THREE.Object3D root, WeatherOptions o = null)
        {
            o = o ?? new WeatherOptions();
            double seed = o.seed, dirt = o.dirt, rust = o.rust, dent = o.dent, blood = o.blood, ground = o.ground; double[] tint = o.tint;
            double hs(double a, double b, double c, double s)
            {
                unchecked
                {
                    int h = Math.imul(JS.i32(a), 374761393) ^ Math.imul(JS.i32(b) + 1013, 668265263) ^ Math.imul(JS.i32(c) + 7919, (int)2246822519u) ^ Math.imul(JS.i32(s + 1), (int)3266489917u);
                    h = Math.imul(h ^ (int)((uint)h >> 15), (int)2246822519u); h ^= (int)((uint)h >> 13); h = Math.imul(h, (int)3266489917u); h ^= (int)((uint)h >> 16); return (uint)h / 4294967295.0;
                }
            }
            double sm(double t) { return t * t * (3 - 2 * t); }
            double noise(double x, double y, double z, double s)
            {
                double ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z), fx = sm(x - ix), fy = sm(y - iy), fz = sm(z - iz); double r = 0;
                for (int k = 0; k < 8; k++) { int a = k & 1, b = (k >> 1) & 1, c = (k >> 2) & 1; r += hs(ix + a, iy + b, iz + c, s) * (a != 0 ? fx : 1 - fx) * (b != 0 ? fy : 1 - fy) * (c != 0 ? fz : 1 - fz); }
                return r;
            }
            double cl(double x) { return Math.min(1, Math.max(0, x)); }
            double mix(double c, double t, double tg) { return c * (1 - t) + c * tg * t; }
            root.updateMatrixWorld(true);
            var meshes = new List<THREE.Object3D>(); root.traverse((m) => { if (m.isMesh) meshes.Add(m); });
            THREE.Vector3 v = new THREE.Vector3(); THREE.Vector3[] W = { new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3() };
            foreach (var mesh in meshes)
            {
                var mat = mesh.material as THREE.MeshStandardMaterial;
                object decal;
                if (mat == null || mat.emissiveIntensity > 0 || (mesh.userData.TryGetValue("decal", out decal) && truthy(decal))) continue;
                mat.vertexColors = true; mat.needsUpdate = true;
                bool fab = fabRe.IsMatch(mat.name);
                object dK0; double dK = mat.userData.TryGetValue("dirtK", out dK0) && dK0 != null ? Convert.ToDouble(dK0) : 1;
                var g = mesh.geometry.index != null ? mesh.geometry.toNonIndexed() : mesh.geometry;
                var pos = g.attributes.position; int n = pos.count;
                g.computeBoundingBox(); var sz = g.boundingBox.getSize(v); double amp = Math.min(.012, Math.max(sz.x, sz.y, sz.z) * .035) * dent * (fab ? .5 : 1);
                // PORT: three.js keeps positions in a Float32Array, this THREE layer in doubles. The dent hash below rounds x * 400, and designed sizes
                // such as a 0.05625 radius land exactly on a half (22.5): Math.fround gives the float32 value three.js reads, so the same hash cell is hit.
                if (amp > 0) for (int i = 0; i < n; i++)
                {
                    double x = Math.fround(pos.getX(i)), y = Math.fround(pos.getY(i)), z = Math.fround(pos.getZ(i)), qx = Math.round(x * 400), qy = Math.round(y * 400), qz = Math.round(z * 400);
                    pos.setXYZ(i, x + (hs(qx, qy, qz, seed) - .5) * 2 * amp, y + (hs(qx, qy, qz, seed + 1) - .5) * 2 * amp, z + (hs(qx, qy, qz, seed + 2) - .5) * 2 * amp);
                }
                g.computeVertexNormals();
                var col = new double[n * 3];
                // PORT: `t < n / 3` with a whole-number n / 3 (every geometry here is a plain triangle list, so n is a multiple of 3)
                for (int t = 0; t < n / 3; t++)
                {
                    double cx = 0, cy = 0, cz = 0;
                    for (int k = 0; k < 3; k++) { W[k].fromBufferAttribute(pos, t * 3 + k).applyMatrix4(mesh.matrixWorld); cx += W[k].x / 3; cy += W[k].y / 3; cz += W[k].z / 3; }
                    double f = 1 + (hs(t, seed, 7, seed) - .5) * (fab ? .18 : .3); double r = f, gg = f, b = f;
                    double nz = noise(cx * 6, cy * 6, cz * 6, seed + 3);
                    double d = Math.min(.9, dK * (dirt * (.15 + .65 * nz * nz) + dirt * ground * Math.max(0, (.55 - cy) / .55) * .95));
                    r = mix(r, d, tint[0]); gg = mix(gg, d, tint[1]); b = mix(b, d, tint[2]);
                    double B = cl((noise(cx * 9 + 3, cy * 9, cz * 9, seed + 13) - .68) / .1) * blood;
                    if (!fab)
                    {
                        double R = cl((noise(cx * 14 + 5, cy * 2.2, cz * 14, seed + 9) - .55) / .2) * rust;
                        r = mix(r, R, 1.0); gg = mix(gg, R, .42); b = mix(b, R, .18);
                        if (hs(t, 3, 5, seed) < .09) { double s = dK < 1 ? 1.5 : 1.3; r *= s; gg *= s; b *= s; }
                        r = mix(r, B * .8, .5); gg = mix(gg, B * .8, .12); b = mix(b, B * .8, .1);
                    }
                    else
                    {
                        r = mix(r, B, .55); gg = mix(gg, B, .13); b = mix(b, B, .1);
                    }
                    for (int k = 0; k < 3; k++) { col[(t * 3 + k) * 3] = r; col[(t * 3 + k) * 3 + 1] = gg; col[(t * 3 + k) * 3 + 2] = b; }
                }
                g.setAttribute("color", new THREE.BufferAttribute(col, 3));
                mesh.geometry = g;
            }
            return root;
        }

        /// <summary>JS truthiness of a userData value (`mesh.userData.decal`).</summary>
        static bool truthy(object v)
        {
            if (v == null) return false;
            if (v is bool) return (bool)v;
            if (v is double) { double d = (double)v; return d != 0 && !double.IsNaN(d); }
            if (v is int) return (int)v != 0;
            if (v is string) return ((string)v).Length > 0;
            return true;
        }

        // Darker, warmer studio for the grimy look. Call right after stage.ready, before setObject.
        // PORT: like weather(), the THREE module argument is dropped; `stage` is the design tool's turntable (the game never calls this).
        public static void mood(Stage stage, MoodOptions o = null)
        {
            o = o ?? new MoodOptions();
            double hemi = o.hemi, key = o.key; int keyColor = o.keyColor; double exposure = o.exposure; int sky = o.sky, gnd = o.gnd;
            var r = stage._renderer; r.toneMapping = THREE.ACESFilmicToneMapping; r.toneMappingExposure = exposure;
            stage._scene.traverse((l) => { var h = l as THREE.HemisphereLight; if (h != null) { h.intensity = hemi; h.color.set(sky); h.groundColor.set(gnd); } });
            stage._key.intensity = key; stage._key.color.set(keyColor);
        }
    }
}
