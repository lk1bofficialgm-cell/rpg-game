// Port of src/castlook.ts
// Makes the older, cuter villager and monster models sit in the grim rust look.
//
// Three things happen to each model, once, in its rest pose (before any animation is made for it):
//   1. reshape  – the proportions are changed through the skeleton (smaller head, longer legs, narrower limbs) and the
//                 result is baked into the mesh and into a new rest pose, so animations only ever turn the bones.
//   2. repaint  – the colour texture is redrawn in a canvas: candy colours are pulled to rust, iron, bone, soot and navy,
//                 everything is darkened, and dirt creeps up from the feet. Skin stays readable.
//   3. material – the same treatment the hero has: no metal shine, chunky texels, and a little self-light.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Embervale
{
    public static partial class Castlook
    {
        static THREE.Vector3 wpos(THREE.Object3D o) { return o.getWorldPosition(new THREE.Vector3()); }
        static double sstep(double a, double b, double x) { double t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); }

        // PORT: what assigning a number into a Uint8ClampedArray (canvas ImageData) does: clamp to 0..255, halves go to the even neighbour.
        static byte u8c(double v)
        {
            if (!(v > 0)) return 0; // also NaN
            if (v >= 255) return 255;
            double f = System.Math.Floor(v);
            if (f + 0.5 < v) return (byte)(f + 1);
            if (v < f + 0.5) return (byte)f;
            return (byte)(((int)f & 1) == 0 ? f : f + 1);
        }
        // PORT: Math.hypot the way V8 computes it (scaled by the larger side, compensated sum): the plain sqrt(a*a + b*b) of
        // JS.cs differs from the browser in the last bit about one time in three, and the rasteriser below compares such numbers.
        static double hypot(double a, double b)
        {
            a = System.Math.Abs(a); b = System.Math.Abs(b);
            if (double.IsInfinity(a) || double.IsInfinity(b)) return double.PositiveInfinity;
            if (double.IsNaN(a) || double.IsNaN(b)) return double.NaN;
            double max = a > b ? a : b;
            if (max == 0) return 0;
            double sum = 0, compensation = 0;
            { double n = a / max, summand = n * n - compensation, preliminary = sum + summand; compensation = (preliminary - sum) - summand; sum = preliminary; }
            { double n = b / max, summand = n * n - compensation, preliminary = sum + summand; compensation = (preliminary - sum) - summand; sum = preliminary; }
            return System.Math.Sqrt(sum) * max;
        }

        // ---------------------------------------------------------------------------------------------------------
        // What each character gets
        // ---------------------------------------------------------------------------------------------------------
        class Shape
        {
            /** head size, hair and hat with it (1 = as made) */
            public double? head;
            /** neck length */
            public double? neck;
            /** torso length */
            public double? torso;
            /** torso width and depth */
            public double? chest;
            /** pelvis width */
            public double? hips;
            /** shoulder width */
            public double? shoulders;
            /** leg length */
            public double? legs;
            /** arm length */
            public double? arms;
            /** arm and leg thickness */
            public double? limbs;
            /** hand size */
            public double? hands;
            /** foot size */
            public double? feet;
        }
        /** One entry per 30° of hue, starting at red: [new hue in degrees, colourfulness ×, brightness ×]. */
        // type HueRow = [number, number, number]  → double[3]
        class Paint
        {
            /** overall brightness × */
            public double? dark;
            /** overall colourfulness × */
            public double? sat;
            /** dirt creeping up from the feet (0..1) */
            public double? grime;
            /** rust blooming on grey metal (0..1) */
            public double? rust;
            /** self-light, so the figure never sinks into black */
            public double? lift;
            /** changes to the hue table, by row (0 = red, 1 = orange, 2 = yellow, 3 = lime, 4 = green, 5 = sea, 6 = cyan, 7 = azure, 8 = blue, 9 = violet, 10 = magenta, 11 = rose) */
            public Dictionary<int, double[]> hue;
            /** white and pale cloth: brightness × */
            public double? white;
            /** skin: [colourfulness ×, brightness ×] */
            public double[] skin;
            /** hot orange paint (lava cracks, ember eyes) keeps glowing this strongly (0 = no glow) */
            public double? glow;
            /** PORT: JS spread `{ ...this, ...e }`: a copy of this with everything set in `e` laid over it. */
            public Paint with(Paint e)
            {
                return new Paint {
                    dark = e.dark ?? dark, sat = e.sat ?? sat, grime = e.grime ?? grime, rust = e.rust ?? rust, lift = e.lift ?? lift,
                    hue = e.hue ?? hue, white = e.white ?? white, skin = e.skin ?? skin, glow = e.glow ?? glow,
                };
            }
        }
        class Look { public Shape shape; public Paint paint; }

        // Default hue table for the grim palette: reds go to dull crimson, oranges to rust, yellows to bone and ochre,
        // greens to drab olive, teals to cold steel, blues to deep navy, purples to wine.
        static readonly double[][] HUES = {
            new[] { 5, 0.8, 0.72 }, new[] { 21, 0.72, 0.78 }, new[] { 38, 0.5, 0.82 }, new[] { 62, 0.4, 0.62 }, new[] { 80, 0.36, 0.52 }, new[] { 150, 0.25, 0.55 },
            new[] { 200, 0.26, 0.6 }, new[] { 215, 0.42, 0.52 }, new[] { 224, 0.48, 0.46 }, new[] { 250, 0.34, 0.48 }, new[] { 330, 0.4, 0.52 }, new[] { 350, 0.6, 0.62 },
        };

        static readonly Paint VILLAGER = new Paint { dark = 0.9, sat = 1, grime = 0.7, rust = 0.5, lift = 0.4, white = 0.74, skin = new[] { 0.8, 0.92 } };
        static readonly Paint MONSTER = new Paint { dark = 0.85, sat = 0.9, grime = 0.5, rust = 0.6, lift = 0.42, white = 0.8, skin = new[] { 0.6, 0.8 } };

        static readonly Dictionary<string, Look> LOOKS = new Dictionary<string, Look> {
            // villagers
            { "elder", new Look { shape = new Shape { head = 0.86, legs = 1.06, limbs = 0.94 }, paint = VILLAGER } },
            { "lysa", new Look { shape = new Shape { head = 0.8, legs = 1.1, limbs = 0.94 }, paint = VILLAGER.with(new Paint { white = 0.45, dark = 0.82 }) } },
            { "pip", new Look { shape = new Shape { head = 0.76, legs = 1.25, chest = 0.86, hips = 0.86, limbs = 0.9 }, paint = VILLAGER.with(new Paint { white = 0.48, dark = 0.8, skin = new[] { 0.7, 0.8 } }) } },
            { "bram", new Look { shape = new Shape { head = 0.92, legs = 1.08 }, paint = VILLAGER } },
            { "guard", new Look { shape = new Shape { head = 0.78, legs = 1.1, limbs = 0.94 }, paint = VILLAGER.with(new Paint { rust = 0.8, hue = new Dictionary<int, double[]> { { 7, new[] { 215, 0.3, 0.4 } }, { 8, new[] { 222, 0.34, 0.36 } } } }) } },
            { "wren", new Look { shape = new Shape { head = 0.78, legs = 1.12, torso = 1.1 }, paint = VILLAGER.with(new Paint { white = 0.55, dark = 0.85 }) } },
            { "kaito", new Look { shape = new Shape { head = 0.95 }, paint = VILLAGER.with(new Paint { dark = 1.15, lift = 0.5, grime = 0.45, skin = new[] { 0.7, 0.72 }, white = 0.6 }) } },
            { "mira", new Look { shape = new Shape { head = 0.88, limbs = 0.95 }, paint = VILLAGER } },
            { "juno", new Look { shape = new Shape { head = 0.8, legs = 1.1, limbs = 0.94 }, paint = VILLAGER.with(new Paint { white = 0.45, dark = 0.82, skin = new[] { 0.75, 0.8 }, hue = new Dictionary<int, double[]> { { 1, new[] { 16, 0.62, 0.6 } } } }) } },
            // monsters
            { "cultist", new Look { shape = new Shape { head = 0.92 }, paint = MONSTER } },
            { "skeleton", new Look { shape = new Shape { head = 0.94 }, paint = MONSTER } },
            { "boss", new Look { shape = new Shape { head = 0.95 }, paint = MONSTER } },
            { "orc", new Look { shape = new Shape { head = 0.95 }, paint = MONSTER } },
            { "archer", new Look { shape = new Shape { head = 0.92 }, paint = MONSTER } },
            { "ghoul", new Look { paint = MONSTER } },
            { "imp", new Look { paint = MONSTER.with(new Paint { glow = 1 }) } },
        };

        /** Which hand holds something baked into the mesh (same list the loader uses to stiffen held gear). */
        static readonly Dictionary<string, string[]> HELD = new Dictionary<string, string[]> {
            { "guard", new[] { "Right" } }, { "mira", new[] { "Right" } }, { "lysa", new[] { "Right" } }, { "bram", new[] { "Right" } }, { "elder", new[] { "Right" } }, { "boss", new[] { "Right" } }, { "orc", new[] { "Right" } }, { "archer", new[] { "Left" } },
        };

        // ---------------------------------------------------------------------------------------------------------
        // 1. Proportions
        // ---------------------------------------------------------------------------------------------------------
        class Grip { public double dir, edge; public int bi; }
        /** Change the proportions in the rest pose and bake the result into the mesh and the skeleton. */
        static void reshape(THREE.Object3D inner, Shape s, string[] held)
        {
            inner.updateMatrixWorld(true);
            var meshes = new List<THREE.SkinnedMesh>(); var bones = new List<THREE.Bone>();
            inner.traverse((o) =>
            { // parents come first
                if (o.isSkinnedMesh) meshes.Add((THREE.SkinnedMesh)o);
                else if (o.isBone) bones.Add((THREE.Bone)o);
            });
            var by = new Dictionary<string, THREE.Bone>();
            foreach (var b in bones) by[b.name] = b;
            THREE.Bone get(string n) { THREE.Bone b; return by.TryGetValue(n, out b) ? b : null; } // PORT: Map.get (null when missing)
            var need = new[] { "Hips", "Head", "LeftArm", "RightArm", "LeftUpLeg", "LeftFoot" };
            if (meshes.Count == 0 || need.Any((n) => !by.ContainsKey(n))) return;
            THREE.Bone top = get("head_end") ?? get("Head"), toe = get("LeftToeBase") ?? get("LeftFoot");

            // the body's own directions: side (towards its left hand), up, forward
            var S = wpos(get("LeftArm")).sub(wpos(get("RightArm"))); S.y = 0; S.normalize();
            THREE.Vector3 U = new THREE.Vector3(0, 1, 0), F = new THREE.Vector3().crossVectors(S, U).normalize();
            /** A stretch of a along the side axis, b along up, c along forward. */
            THREE.Matrix3 lin(double a, double b, double c)
            {
                var m = new THREE.Matrix3().set(0, 0, 0, 0, 0, 0, 0, 0, 0); var e = m.elements;
                var axes = new[] { S, U, F }; var ks = new[] { a, b, c };
                for (int n = 0; n < 3; n++)
                {
                    var v = axes[n]; double k = ks[n];
                    var q = new[] { v.x, v.y, v.z };
                    for (int col = 0; col < 3; col++) for (int row = 0; row < 3; row++) e[col * 3 + row] += k * q[row] * q[col];
                }
                return m;
            }
            double head = s.head ?? 1, neck = s.neck ?? 1, torso = s.torso ?? 1, chest = s.chest ?? 1, hips = s.hips ?? 1, sh = s.shoulders ?? 1;
            double legs = s.legs ?? 1, arms = s.arms ?? 1, limbs = s.limbs ?? 1, hands = s.hands ?? 1, feet = s.feet ?? 1;
            THREE.Matrix3 linFor(string n)
            {
                if (n == "Hips") return lin(hips, 1, chest);
                if (n.StartsWith("Spine", StringComparison.Ordinal)) return lin(chest, torso, chest);
                if (n == "neck") return lin(1, neck, 1);
                if (n == "Head" || n == "headfront" || n == "head_end") return lin(head, head, head);
                if (n.EndsWith("Shoulder", StringComparison.Ordinal)) return lin(sh, 1, 1);
                if (n.EndsWith("ForeArm", StringComparison.Ordinal) || n.EndsWith("Arm", StringComparison.Ordinal)) return lin(arms, limbs, limbs);
                if (n.EndsWith("Hand", StringComparison.Ordinal)) return lin(hands, hands, hands);
                if (n.EndsWith("UpLeg", StringComparison.Ordinal) || n.EndsWith("Leg", StringComparison.Ordinal)) return lin(limbs, legs, limbs);
                if (n.EndsWith("Foot", StringComparison.Ordinal) || n.EndsWith("ToeBase", StringComparison.Ordinal)) return lin(feet, feet, feet);
                return lin(1, 1, 1);
            }

            // where every joint was, where it goes, and the stretch of the flesh around it
            var oldP = new Dictionary<THREE.Bone, THREE.Vector3>(); var newP = new Dictionary<THREE.Bone, THREE.Vector3>(); var L = new Dictionary<THREE.Bone, THREE.Matrix3>();
            foreach (var b in bones) oldP[b] = wpos(b);
            foreach (var b in bones)
            {
                var p = b.parent as THREE.Bone;
                if (p == null || !p.isBone || !newP.ContainsKey(p)) newP[b] = oldP[b].clone();
                else newP[b] = oldP[b].clone().sub(oldP[p]).applyMatrix3(L[p]).add(newP[p]);
                L[b] = linFor(b.name);
            }
            double span0 = wpos(top).y - wpos(toe).y;

            // move the flesh: every vertex follows the joints it hangs on
            bool footBone(string n) { return n.EndsWith("Foot", StringComparison.Ordinal) || n.EndsWith("ToeBase", StringComparison.Ordinal); }
            double sole0 = double.PositiveInfinity, sole1 = double.PositiveInfinity;
            double hipsX = oldP[get("Hips")].dot(S);
            THREE.Vector3 v = new THREE.Vector3(), nv = new THREE.Vector3(), acc = new THREE.Vector3(), nacc = new THREE.Vector3(), t = new THREE.Vector3();
            var olds = new Dictionary<THREE.Skeleton, List<THREE.Matrix4>>();
            foreach (var sm in meshes)
            {
                var sk = sm.skeleton; var g = sm.geometry;
                THREE.BufferAttribute pos = g.getAttribute("position"), nor = g.getAttribute("normal"), si = g.getAttribute("skinIndex"), sw = g.getAttribute("skinWeight");
                if (pos == null || si == null || sw == null || sk.bones.Count == 0) continue;
                // bind space → the world as it stands now (every bone gives the same answer in the rest pose)
                var M = new THREE.Matrix4().multiplyMatrices(sk.bones[0].matrixWorld, sk.boneInverses[0]);
                if (!olds.ContainsKey(sk)) olds[sk] = sk.bones.Select((b, i) => new THREE.Matrix4().multiplyMatrices(b.matrixWorld, sk.boneInverses[i])).ToList();
                THREE.Matrix4 toWorld = M.clone().multiply(sm.bindMatrix), fromWorld = toWorld.clone().invert();
                THREE.Matrix3 nTo = new THREE.Matrix3().getNormalMatrix(toWorld), nFrom = new THREE.Matrix3().getNormalMatrix(fromWorld);
                var Linv = sk.bones.Select((b) => { THREE.Matrix3 m; return L.TryGetValue(b, out m) ? m.clone().invert().transpose() : new THREE.Matrix3(); }).ToList();
                // held gear: everything out past the wrist goes with the hand in one piece
                var grips = held.Select((side) =>
                {
                    THREE.Bone e = get($"{side}ForeArm"), h = get($"{side}Hand");
                    if (e == null || h == null) return null;
                    double dir = Math.sign(oldP[e].dot(S) - hipsX); if (dir == 0) dir = 1; // `|| 1`
                    return new Grip { dir = dir, edge = oldP[h].dot(S) - dir * (span0 / 0.96) * 0.085, bi = sk.bones.IndexOf(h) };
                }).Where((x) => x != null && x.bi >= 0).ToList();
                // PORT: Float32Array (float[]): the baked positions are rounded to 32 bits exactly as in the browser
                var out_ = new float[pos.count * 3]; var nout = nor != null ? new float[pos.count * 3] : null;
                for (int i = 0; i < pos.count; i++)
                {
                    v.fromBufferAttribute(pos, i).applyMatrix4(toWorld);
                    if (nor != null) nv.fromBufferAttribute(nor, i).applyMatrix3(nTo);
                    int grip = -1;
                    foreach (var gr in grips) if ((v.dot(S) - gr.edge) * gr.dir > 0) grip = gr.bi;
                    acc.set(0, 0, 0); nacc.set(0, 0, 0);
                    double tw = 0, fw = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        double w = grip >= 0 ? (k == 0 ? 1 : 0) : sw.getComponent(i, k);
                        if (w <= 0) continue;
                        int bi = grip >= 0 ? grip : (int)si.getComponent(i, k); var b = bi >= 0 && bi < sk.bones.Count ? sk.bones[bi] : null;
                        THREE.Vector3 o = null, n = null; THREE.Matrix3 l = null;
                        if (b != null) { oldP.TryGetValue(b, out o); newP.TryGetValue(b, out n); L.TryGetValue(b, out l); }
                        if (o == null || n == null || l == null) { acc.addScaledVector(v, w); if (nor != null) nacc.addScaledVector(nv, w); tw += w; continue; }
                        acc.addScaledVector(t.copy(v).sub(o).applyMatrix3(l).add(n), w);
                        if (nor != null) nacc.addScaledVector(t.copy(nv).applyMatrix3(Linv[bi]), w);
                        tw += w;
                        if (footBone(b.name)) fw += w;
                    }
                    if (tw > 0) acc.multiplyScalar(1 / tw); else acc.copy(v);
                    if (fw > tw * 0.6) { sole0 = Math.min(sole0, v.y); sole1 = Math.min(sole1, acc.y); }
                    acc.applyMatrix4(fromWorld);
                    out_[i * 3] = (float)acc.x; out_[i * 3 + 1] = (float)acc.y; out_[i * 3 + 2] = (float)acc.z;
                    if (nor != null && nout != null)
                    {
                        nacc.applyMatrix3(nFrom).normalize();
                        nout[i * 3] = (float)nacc.x; nout[i * 3 + 1] = (float)nacc.y; nout[i * 3 + 2] = (float)nacc.z;
                    }
                }
                g.setAttribute("position", new THREE.BufferAttribute(out_, 3));
                if (nout != null) g.setAttribute("normal", new THREE.BufferAttribute(nout, 3));
                g.deleteAttribute("tangent");
                g.boundingBox = null; g.boundingSphere = null;
            }

            // move the joints, then make this the new rest pose
            foreach (var b in bones)
            {
                var p = b.parent;
                b.position.copy(p.worldToLocal(newP[b].clone()));
                b.updateMatrix();
                b.matrixWorld.multiplyMatrices(p.matrixWorld, b.matrix);
            }
            foreach (var kv in olds)
            {
                var sk = kv.Key; var old = kv.Value;
                for (int i = 0; i < sk.bones.Count; i++) sk.boneInverses[i].copy(sk.bones[i].matrixWorld).invert().multiply(old[i]);
            }
            inner.updateMatrixWorld(true);

            // same height as before (head to toe on the skeleton), soles back on the ground, hips over the middle
            double span1 = wpos(top).y - wpos(toe).y, f = span0 / Math.max(1e-6, span1);
            inner.scale.multiplyScalar(f);
            inner.position.multiplyScalar(f);
            if (sole0 < double.PositiveInfinity && sole1 < double.PositiveInfinity) inner.position.y += sole0 - sole1 * f;
            inner.updateMatrixWorld(true);
            var hp = wpos(get("Hips")); // `h` in the TypeScript
            inner.position.x -= hp.x; inner.position.z -= hp.z;
            inner.updateMatrixWorld(true);
        }

        // ---------------------------------------------------------------------------------------------------------
        // 2. Paint
        // ---------------------------------------------------------------------------------------------------------
        static uint hash(double ix, double iy, double iz)
        {
            unchecked
            {
                int n = Math.imul(JS.i32(ix), 374761393) + Math.imul(JS.i32(iy), 668265263) + Math.imul(JS.i32(iz), 1274126177);
                n = Math.imul(n ^ (int)((uint)n >> 13), 1274126177);
                return (uint)(n ^ (int)((uint)n >> 16));
            }
        }
        /** Smooth 3D noise, 0..1 (in body space, so stains run straight across texture seams). */
        static double vnoise(double x, double y, double z)
        {
            double ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z);
            double fx = x - ix, fy = y - iy, fz = z - iz;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
            double h(double a, double b, double c) { return (hash(ix + a, iy + b, iz + c) & 0xffff) / 65535.0; }
            double x00 = h(0, 0, 0) + (h(1, 0, 0) - h(0, 0, 0)) * fx, x10 = h(0, 1, 0) + (h(1, 1, 0) - h(0, 1, 0)) * fx;
            double x01 = h(0, 0, 1) + (h(1, 0, 1) - h(0, 0, 1)) * fx, x11 = h(0, 1, 1) + (h(1, 1, 1) - h(0, 1, 1)) * fx;
            double y0 = x00 + (x10 - x00) * fy, y1 = x01 + (x11 - x01) * fy;
            return y0 + (y1 - y0) * fz;
        }

        /** The mesh drawn into its own texture atlas: every texel learns where on the body it sits. */
        // PORT: Int32Array / Float32Array stay 32-bit here (int[] / float[]): the stored values are rounded exactly as in the browser.
        class Raster { public int[] src; public float[] head; public float[] pos; }
        /** /^(head|head_end|headfront)$/i */
        static bool isHeadBone(string name)
        {
            return string.Equals(name, "head", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "head_end", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "headfront", StringComparison.OrdinalIgnoreCase);
        }
        static Raster rasterise(THREE.SkinnedMesh mesh, int w, int h, bool flipY)
        {
            var geo = mesh.geometry; var uv = geo.attributes.uv; var si = geo.attributes.skinIndex; var sw = geo.attributes.skinWeight; var idx = geo.index;
            if (uv == null || si == null || sw == null || idx == null || mesh.skeleton == null) return null;
            int n = uv.count;
            var headBone = mesh.skeleton.bones.Select((b) => isHeadBone(b.name)).ToList();
            var vh = new float[n]; var vp = new float[n * 3]; var px = new float[n]; var py = new float[n];
            var v = new THREE.Vector3();
            double y0 = double.PositiveInfinity, y1 = double.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                double hw = 0, tw = 0;
                for (int k = 0; k < 4; k++)
                {
                    double wk = sw.getComponent(i, k); tw += wk;
                    int bi = (int)si.getComponent(i, k);
                    if (bi >= 0 && bi < headBone.Count && headBone[bi]) hw += wk;
                }
                vh[i] = (float)(tw > 0 ? hw / tw : 0);
                mesh.getVertexPosition(i, v).applyMatrix4(mesh.matrixWorld);
                vp[i * 3] = (float)v.x; vp[i * 3 + 1] = (float)v.y; vp[i * 3 + 2] = (float)v.z;
                if (v.y < y0) y0 = v.y; if (v.y > y1) y1 = v.y;
                px[i] = (float)(uv.getX(i) * w - 0.5);
                py[i] = (float)((flipY ? 1 - uv.getY(i) : uv.getY(i)) * h - 0.5);
            }
            double sc = 1 / Math.max(1e-6, y1 - y0); // body space: feet 0, top of the hair 1
            for (int i = 0; i < n; i++) { vp[i * 3] = (float)(vp[i * 3] * sc); vp[i * 3 + 1] = (float)((vp[i * 3 + 1] - y0) * sc); vp[i * 3 + 2] = (float)(vp[i * 3 + 2] * sc); }

            int N = w * h;
            var ins = new float[N]; for (int i = 0; i < N; i++) ins[i] = -1e9f;
            var head = new float[N]; var pos = new float[N * 3];
            for (int t = 0; t < idx.count; t += 3)
            {
                int a = idx.geti(t), b = idx.geti(t + 1), c = idx.geti(t + 2);
                double ax = px[a], ay = py[a], bx = px[b], by = py[b], cx = px[c], cy = py[c];
                double area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
                if (Math.abs(area) < 1e-7) continue;
                if (double.IsNaN(area)) continue; // PORT: in JS a NaN corner makes the loops below run zero times
                double ha = Math.abs(area) / hypot(cx - bx, cy - by), hb = Math.abs(area) / hypot(ax - cx, ay - cy), hc = Math.abs(area) / hypot(bx - ax, by - ay);
                double xa = Math.max(0, Math.floor(Math.min(ax, bx, cx) - 1)), xb = Math.min(w - 1, Math.ceil(Math.max(ax, bx, cx) + 1));
                double ya = Math.max(0, Math.floor(Math.min(ay, by, cy) - 1)), yb = Math.min(h - 1, Math.ceil(Math.max(ay, by, cy) + 1));
                if (!(xa <= xb) || !(ya <= yb)) continue; // PORT: nothing to draw (and keeps the casts to int below in range)
                for (int y = (int)ya; y <= yb; y++) for (int x = (int)xa; x <= xb; x++)
                {
                    double wa = ((bx - x) * (cy - y) - (cx - x) * (by - y)) / area, wb = ((cx - x) * (ay - y) - (ax - x) * (cy - y)) / area, wc = 1 - wa - wb;
                    double d = Math.min(wa * ha, wb * hb, wc * hc);
                    int i = y * w + x;
                    if (d < -0.75 || d <= ins[i]) continue; // the texel most deeply inside a triangle wins; a small rim outside counts too
                    ins[i] = (float)d;
                    wa = Math.max(0, wa); wb = Math.max(0, wb); wc = Math.max(0, wc);
                    double s = 1 / (wa + wb + wc);
                    wa *= s; wb *= s; wc *= s;
                    head[i] = (float)(vh[a] * wa + vh[b] * wb + vh[c] * wc);
                    for (int k = 0; k < 3; k++) pos[i * 3 + k] = (float)(vp[a * 3 + k] * wa + vp[b * 3 + k] * wb + vp[c * 3 + k] * wc);
                }
            }
            // texels in the gutters between islands take after the nearest painted texel
            var src = new int[N]; var dist = new ushort[N];
            for (int i = 0; i < N; i++) { src[i] = -1; dist[i] = 65535; }
            for (int i = 0; i < N; i++) if (ins[i] > -1e8) { src[i] = i; dist[i] = 0; }
            void relax(int i, int j, int cost) { int dj = dist[j] + cost; if (dj < dist[i]) { dist[i] = (ushort)dj; src[i] = src[j]; } }
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (dist[i] == 0) continue;
                if (x > 0) relax(i, i - 1, 2);
                if (y > 0) { relax(i, i - w, 2); if (x > 0) relax(i, i - w - 1, 3); if (x < w - 1) relax(i, i - w + 1, 3); }
            }
            for (int y = h - 1; y >= 0; y--) for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x;
                if (dist[i] == 0) continue;
                if (x < w - 1) relax(i, i + 1, 2);
                if (y < h - 1) { relax(i, i + w, 2); if (x < w - 1) relax(i, i + w + 1, 3); if (x > 0) relax(i, i + w - 1, 3); }
            }
            return new Raster { src = src, head = head, pos = pos };
        }

        static double toLin(double c) { return c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4); }
        static double toSrgb(double o) { return o <= 0.0031308 ? o * 12.92 : 1.055 * Math.pow(o, 1 / 2.4) - 0.055; }
        static readonly double[] FIRE = { 1, 0.5, 0.12 }; // PORT: the `[1, 0.5, 0.12][k]` of the glow loop, made once

        /** Redraw the colour texture in the grim palette. Returns the self-light the material should use. */
        static void repaint(THREE.SkinnedMesh sm, Paint p, string name)
        {
            var mt = (THREE.MeshStandardMaterial)sm.material; var old = mt.map;
            var img = old != null ? old.image : null;
            if (old == null || img == null || img.width == 0) return;
            int w = (int)Math.min(1024, img.width), h = (int)Math.min(1024, img.height);
            var cv = new HTMLCanvasElement(w, h);
            var ctx = cv.getContext("2d");
            if (ctx == null) return;
            ctx.drawImage(img, 0, 0, w, h);
            var id = ctx.getImageData(0, 0, w, h); var px = id.data;
            var ra = rasterise(sm, w, h, old.flipY);
            int N = w * h;
            var rows = HUES.Select((r, i) => p.hue != null && p.hue.ContainsKey(i) ? p.hue[i] : r).ToList();
            double dark = p.dark ?? 1, satK = p.sat ?? 1, grime = p.grime ?? 0, rust = p.rust ?? 0, white = p.white ?? 0.8; var skin = p.skin ?? new[] { 0.8, 0.92 };
            double lift = p.lift ?? 0.4, glowK = p.glow ?? 0;
            var glow = glowK > 0 ? ctx.createImageData(w, h) : null;
            double seed = 0; // every character gets his own stains
            for (int n = 0; n < name.Length; n++) { if (char.IsLowSurrogate(name[n]) && n > 0 && char.IsHighSurrogate(name[n - 1])) continue; seed += name[n]; } // `[...name].reduce((a, c) => a + c.charCodeAt(0), 0)`
            seed *= 0.37;
            for (int i = 0; i < N; i++)
            {
                int o = i * 4, j = ra != null ? (ra.src[i] < 0 ? i : ra.src[i]) : i;
                double r = px[o] / 255.0, g = px[o + 1] / 255.0, b = px[o + 2] / 255.0;
                double mx = Math.max(r, g, b), mn = Math.min(r, g, b), d = mx - mn;
                double hue = 0;
                if (d > 1e-5)
                {
                    if (mx == r) hue = ((g - b) / d + 6) % 6; else if (mx == g) hue = (b - r) / d + 2; else hue = (r - g) / d + 4;
                    hue *= 60;
                }
                double s = mx > 1e-5 ? d / mx : 0, val = mx;
                double hd = ra != null ? ra.head[j] : 0, x = ra != null ? ra.pos[j * 3] : 0, y = ra != null ? ra.pos[j * 3 + 1] : 0.5, z = ra != null ? ra.pos[j * 3 + 2] : 0;

                // the hue table, blended between its rows
                double hf = hue / 30; int i0 = (int)Math.floor(hf) % 12, i1 = (i0 + 1) % 12; double ft = hf - Math.floor(hf);
                double[] a0 = rows[i0], a1 = rows[i1];
                double h1 = a1[0]; if (h1 < a0[0]) h1 += 360;
                double nh = (a0[0] + (h1 - a0[0]) * ft) % 360, ns = s * (a0[1] + (a1[1] - a0[1]) * ft) * satK, nv = val * (a0[2] + (a1[2] - a0[2]) * ft);
                // colourless paint has no hue to go by: whites go to dirty bone, greys to cold iron
                double grey = 1 - sstep(0.1, 0.28, s);
                if (grey > 0)
                {
                    double wv = val * (1 - (1 - white) * sstep(0.45, 0.8, val));
                    nv += (wv - nv) * grey;
                    double th = val > 0.5 ? 36 : 215, ts = val > 0.5 ? 0.2 : 0.16; // bone above, cold iron below
                    nh = grey > 0.5 ? th : nh; ns += (ts - ns) * grey;
                }
                // skin keeps its warmth so faces stay readable
                double sk = sstep(4, 10, hue) * (1 - sstep(34, 44, hue)) * sstep(0.14, 0.24, s) * (1 - sstep(0.6, 0.75, s)) * sstep(0.5, 0.68, val);
                if (sk > 0) { nh += (hue - nh) * sk; ns += (s * skin[0] - ns) * sk; nv += (val * skin[1] - nv) * sk; }
                nv *= dark;

                // back to red, green, blue
                double c = nv * ns, hp = nh / 60, xx = c * (1 - Math.abs((hp % 2) - 1)), m = nv - c;
                double nr = m, ng = m, nb = m;
                if (hp < 1) { nr += c; ng += xx; } else if (hp < 2) { nr += xx; ng += c; } else if (hp < 3) { ng += c; nb += xx; } else if (hp < 4) { ng += xx; nb += c; } else if (hp < 5) { nr += xx; nb += c; } else { nr += c; nb += xx; }

                // rust blooms on grey metal, more of it low down; never on the face
                double prot = sstep(0.35, 0.65, hd);
                if (rust > 0 && ra != null)
                {
                    double metal = grey * sstep(0.12, 0.3, val) * (1 - prot);
                    double n1 = vnoise(x * 9 + seed, y * 9 + 3.1, z * 9 + 7.7) * 0.65 + vnoise(x * 26 + 1.7, y * 26 + seed, z * 26) * 0.35;
                    double k = metal * rust * sstep(0.46, 0.7, n1 + 0.12 * (1 - sstep(0.1, 0.6, y)));
                    double lum = 0.35 + nv * 0.9;
                    nr += (0.5 * lum - nr) * k; ng += (0.25 * lum - ng) * k; nb += (0.13 * lum - nb) * k;
                }
                // dirt: mottled all over, thick towards the feet
                if (grime > 0 && ra != null)
                {
                    double n2 = vnoise(x * 6 + 11.3, y * 6 + seed, z * 6 + 2.9) * 0.6 + vnoise(x * 19 + seed, y * 19 + 5.5, z * 19 + 8.1) * 0.4;
                    double low = 1 - sstep(0.02, 0.5, y);
                    double k = Math.min(1, grime * (low * (0.45 + 0.75 * n2) + sstep(0.5, 0.78, n2) * 0.35)) * (1 - prot);
                    nr = nr * (1 - 0.5 * k) + 0.16 * k * 0.5; ng = ng * (1 - 0.5 * k) + 0.115 * k * 0.5; nb = nb * (1 - 0.5 * k) + 0.085 * k * 0.5;
                }
                px[o] = u8c(Math.round(255 * Math.min(1, Math.max(0, nr)))); px[o + 1] = u8c(Math.round(255 * Math.min(1, Math.max(0, ng)))); px[o + 2] = u8c(Math.round(255 * Math.min(1, Math.max(0, nb))));
                if (glow != null)
                {
                    // hot orange paint (lava cracks, ember eyes) goes on glowing; the rest carries the usual gentle lift
                    double hot = sstep(0.55, 0.85, val) * sstep(0.5, 0.75, s) * (1 - sstep(38, 55, hue)) * glowK;
                    var gd = glow.data;
                    for (int k = 0; k < 3; k++)
                    {
                        double base_ = toSrgb(toLin(px[o + k] / 255.0) * lift), fire = FIRE[k] * (0.5 + 0.5 * val);
                        gd[o + k] = u8c(Math.round(255 * Math.max(base_, fire * hot)));
                    }
                    gd[o + 3] = 255;
                    if (hot > 0) { px[o] = u8c(px[o] + (255 - px[o]) * hot * 0.6); px[o + 1] = u8c(px[o + 1] + (120 - px[o + 1]) * hot * 0.6); px[o + 2] = u8c(px[o + 2] + (30 - px[o + 2]) * hot * 0.6); }
                }
            }
            ctx.putImageData(id, 0, 0);
            THREE.CanvasTexture like(HTMLCanvasElement c)
            {
                var t = new THREE.CanvasTexture(c);
                t.flipY = old.flipY; t.colorSpace = old.colorSpace; t.wrapS = old.wrapS; t.wrapT = old.wrapT;
                t.minFilter = old.minFilter; t.anisotropy = old.anisotropy; t.generateMipmaps = old.generateMipmaps;
                t.magFilter = THREE.NearestFilter; // crunchy texels, like an old console
                t.channel = old.channel; t.name = $"{name}-grim";
                t.needsUpdate = true;
                return t;
            }
            var paint = like(cv);
            mt.map = paint;
            if (glow != null)
            {
                var gc = new HTMLCanvasElement(w, h);
                gc.getContext("2d").putImageData(glow, 0, 0);
                mt.emissiveMap = like(gc);
                mt.emissive.setScalar(1);
            }
            else
            {
                mt.emissiveMap = paint;
                mt.emissive.setScalar(lift);
            }
            old.dispose();
        }

        // ---------------------------------------------------------------------------------------------------------
        /** Runs once on each freshly loaded villager or humanoid monster model (rest pose). `name` is the model file name, e.g. 'pip', 'orc'. */
        public static void grimCast(THREE.Object3D inner, string name)
        {
            Look look;
            if (!LOOKS.TryGetValue(name, out look)) look = new Look { paint = MONSTER };
            try
            {
                string[] held;
                if (look.shape != null) reshape(inner, look.shape, HELD.TryGetValue(name, out held) ? held : new string[0]);
            }
            catch (Exception err)
            {
                JS.warn("cast reshape failed " + name + " " + err); // the model keeps the proportions it was made with
            }
            inner.traverse((o) =>
            {
                if (!o.isMesh) return;
                var sm = o as THREE.SkinnedMesh;
                var mt = o.material as THREE.MeshStandardMaterial;
                if (mt == null) return; // PORT: the web code assumes a standard material (the glTF loader always makes one for these models)
                // no shine, no fine bumps: flat old-console paint
                mt.metalness = 0; mt.roughness = 0.92;
                mt.metalnessMap = null; mt.roughnessMap = null; mt.normalMap = null;
                try
                {
                    if (o.isSkinnedMesh && mt.map != null) repaint(sm, look.paint ?? MONSTER, name);
                }
                catch (Exception err)
                {
                    JS.warn("cast repaint failed " + name + " " + err); // the model keeps the colours it was made with
                }
                mt.needsUpdate = true;
            });
        }
    }
}
