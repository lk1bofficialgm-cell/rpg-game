// Port of src/herotiers.ts
// Armour tiers for the rust-knight hero: one model, repainted per tier when it loads.
//
// How it works: the hero's texture is a patchwork atlas (hundreds of little islands), so colour alone cannot tell
// skin from a tan plate highlight, or silver hair from steel. So the mesh itself is drawn into the atlas first:
// every texel learns which part of the body it sits on (how much it belongs to the head bones, and where it is in
// space). Head texels are left alone (skin, hair, eyes) unless they are scarf-red; everything else is repainted by
// brightness through a per-tier colour ramp, which keeps all the painted detail and never speckles.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Embervale
{
    public static partial class Herotiers
    {
        public class HeroTier { public string name, note; }

        /** Names shown to the player for each armour tier (0 = starter). */
        public static readonly List<HeroTier> HERO_TIERS = new List<HeroTier> {
            new HeroTier { name = "Rust-Clad Scavenger", note = "Plate pried off the dead · Find better armor to change your bearing" },
            new HeroTier { name = "Iron-Bound", note = "Magic armor · Oiled cold iron, the rust scoured off" },
            new HeroTier { name = "Oathkeeper", note = "Rare armor · Blackened steel, crimson and bone" },
            new HeroTier { name = "Ember-Forged", note = "Legendary armor · Soot-black plate that still burns" },
        };

        // PORT: typed-array stores. `u8` is what assigning a number into a Uint8Array does (whole part, modulo 256);
        // `u8c` is what assigning into a Uint8ClampedArray (canvas ImageData) does: clamp to 0..255, halves go to the even neighbour.
        static byte u8(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? (byte)0 : unchecked((byte)(long)v); }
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

        // type Stop = [number, number, number, number]: position 0..1, then r g b (0..255)
        /** A 256-step colour ramp from a few stops. */
        static byte[] ramp(double[][] stops)
        {
            var lut = new byte[256 * 3];
            for (int i = 0; i < 256; i++)
            {
                double t = i / 255.0;
                int k = 0;
                while (k < stops.Length - 2 && t > stops[k + 1][0]) k++;
                double[] a = stops[k], b = stops[k + 1];
                double f = Math.min(1, Math.max(0, (t - a[0]) / Math.max(1e-6, b[0] - a[0])));
                for (int c = 0; c < 3; c++) lut[i * 3 + c] = u8(Math.round(a[c + 1] + (b[c + 1] - a[c + 1]) * f));
            }
            return lut;
        }
        static double sstep(double a, double b, double x) { double t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); }
        static double[] S(double p, double r, double g, double b) { return new[] { p, r, g, b }; } // PORT: one Stop

        class Look
        {
            public byte[] plate; // armour ramp, by brightness of the original paint
            public byte[] cloth; // scarf / tabard ramp
            public double rust;  // how much of the original orange rust shows through (0..1)
            public bool ember;   // glowing cracks and edges
        }
        static readonly Dictionary<double, Look> LOOKS = new Dictionary<double, Look> {
            // 1: oiled dark iron. Cold grey-blue steel, only a breath of rust left, the scarf gone dull.
            { 1, new Look {
                plate = ramp(new[] { S(0, 5, 8, 13), S(0.2, 18, 25, 36), S(0.45, 40, 54, 72), S(0.7, 72, 92, 116), S(0.9, 108, 130, 152), S(1, 156, 176, 194) }),
                cloth = ramp(new[] { S(0, 10, 9, 12), S(0.35, 50, 40, 46), S(0.7, 96, 76, 78), S(1, 140, 116, 112) }),
                rust = 0.3, ember = false,
            } },
            // 2: blackened steel, every edge picked out in bone white, the cloth a deep wet crimson.
            { 2, new Look {
                plate = ramp(new[] { S(0, 3, 3, 5), S(0.3, 15, 15, 21), S(0.55, 32, 31, 40), S(0.7, 52, 49, 58), S(0.82, 104, 95, 84), S(0.92, 164, 151, 128), S(1, 206, 194, 168) }),
                cloth = ramp(new[] { S(0, 20, 2, 6), S(0.3, 110, 6, 18), S(0.6, 186, 20, 30), S(1, 232, 78, 66) }),
                rust = 0, ember = false,
            } },
            // 3: ember-forged. Soot-black plate; the cracks and edges still glow from the forge.
            { 3, new Look {
                plate = ramp(new[] { S(0, 2, 2, 2), S(0.25, 12, 10, 10), S(0.5, 27, 22, 20), S(0.75, 52, 40, 33), S(1, 92, 70, 54) }),
                cloth = ramp(new[] { S(0, 8, 3, 3), S(0.4, 46, 12, 8), S(0.75, 96, 28, 12), S(1, 150, 52, 20) }),
                rust = 0, ember = true,
            } },
        };
        static readonly byte[] EMBER = ramp(new[] { S(0, 40, 6, 2), S(0.3, 150, 30, 5), S(0.55, 240, 92, 14), S(0.8, 255, 170, 56), S(1, 255, 232, 150) });
        /** How much brighter than plain paint the hottest ember texels shine (the emissive strength of the tier-3 material). */
        const double EMBER_BOOST = 2.2;

        // ---- small 3D noise (in body space, so patterns run straight across texture seams) -------------------------
        static uint hash(double ix, double iy, double iz)
        {
            unchecked
            {
                int n = Math.imul(JS.i32(ix), 374761393) + Math.imul(JS.i32(iy), 668265263) + Math.imul(JS.i32(iz), 1274126177);
                n = Math.imul(n ^ (int)((uint)n >> 13), 1274126177);
                return (uint)(n ^ (int)((uint)n >> 16));
            }
        }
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
        /** Cracked-plate pattern: distance to the nearest wall between random cells (0 on a crack, growing inside a plate). */
        static double cracks(double x, double y, double z)
        {
            double ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z);
            double f1 = 9, f2 = 9;
            for (int a = -1; a <= 1; a++) for (int b = -1; b <= 1; b++) for (int c = -1; c <= 1; c++)
            {
                uint n = hash(ix + a, iy + b, iz + c);
                double dx = ix + a + (n & 1023) / 1023.0 - x, dy = iy + b + ((n >> 10) & 1023) / 1023.0 - y, dz = iz + c + ((n >> 20) & 1023) / 1023.0 - z;
                double d = dx * dx + dy * dy + dz * dz;
                if (d < f1) { f2 = f1; f1 = d; } else if (d < f2) f2 = d;
            }
            return Math.sqrt(f2) - Math.sqrt(f1);
        }

        // ---- the mesh drawn into its own texture atlas -------------------------------------------------------------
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
            if (!headBone.Any((x) => x)) return null;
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
                // height of the triangle over each edge: barycentric weight × height = distance to that edge in texels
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
            // texels in the gutters between islands take after the nearest painted texel (matters once the texture is shrunk)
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

        /** Kept for the debug page: the painted canvases per tier (colour, then glow if the tier has one). */
        public static readonly Dictionary<double, List<HTMLCanvasElement>> tierCanvases = new Dictionary<double, List<HTMLCanvasElement>>();

        /** Repaint the armour of a freshly loaded hero for this tier (0..3). Tier 0 keeps the model as generated. */
        public static void paintTier(THREE.Object3D inner, double tier)
        {
            Look look;
            if (!LOOKS.TryGetValue(tier, out look)) return;
            try
            {
                THREE.SkinnedMesh mesh = null;
                inner.traverse((o) => { if (mesh == null && o.isSkinnedMesh && o.material.map != null) mesh = (THREE.SkinnedMesh)o; });
                if (mesh == null) return;
                var sm = mesh; var mt = (THREE.MeshStandardMaterial)sm.material; var old = mt.map;
                var img = old.image;
                if (img == null || img.width == 0) return;
                int w = (int)Math.min(1024, img.width), h = (int)Math.min(1024, img.height);
                var cv = new HTMLCanvasElement(w, h);
                var ctx = cv.getContext("2d");
                if (ctx == null) return;
                ctx.drawImage(img, 0, 0, w, h);
                var id = ctx.getImageData(0, 0, w, h); var px = id.data;
                var ra = rasterise(sm, w, h, old.flipY);
                if (ra == null) return;

                // glow layer (tier 3): what the material adds on top of the lit paint. Plain texels carry the usual gentle lift.
                double lift = mt.emissive.r != 0 && !double.IsNaN(mt.emissive.r) ? mt.emissive.r : 0.5;
                ImageData glow = null; byte[] half = null;
                if (look.ember)
                {
                    glow = ctx.createImageData(w, h);
                    half = new byte[256];
                    double k = lift / EMBER_BOOST;
                    for (int i = 0; i < 256; i++)
                    {
                        double c = i / 255.0, lin = c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4), o = lin * k;
                        half[i] = u8(Math.round(255 * (o <= 0.0031308 ? o * 12.92 : 1.055 * Math.pow(o, 1 / 2.4) - 0.055)));
                    }
                }
                int[] src = ra.src; float[] head = ra.head, pos = ra.pos; int N = w * h;
                for (int i = 0; i < N; i++)
                {
                    int o = i * 4, j = src[i] < 0 ? i : src[i];
                    double r = px[o], g = px[o + 1], b = px[o + 2];
                    double lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255;
                    // scarf red: red far above green, and green no warmer than blue (rust and skin both lean orange)
                    double cloth = sstep(0.4, 0.6, (r - 2 * g + b) / Math.max(r, 1)) * sstep(14, 40, r);
                    double prot = sstep(0.3, 0.6, head[j]); // skin, hair, eyes
                    int tp = (int)Math.round(255 * Math.min(1, Math.max(0, (lum - 0.08) / 0.5))) * 3;
                    int tc = (int)Math.round(255 * Math.min(1, Math.max(0, (lum - 0.06) / 0.3))) * 3;
                    double pr = look.plate[tp], pg = look.plate[tp + 1], pb = look.plate[tp + 2];
                    if (look.rust > 0)
                    { // let the strongest orange rust stains show through
                        double k = look.rust * sstep(0.5, 0.72, (r - b) / Math.max(r, 1)) * sstep(0.2, 0.4, lum);
                        pr += (r * 0.85 - pr) * k; pg += (g * 0.8 - pg) * k; pb += (b * 0.8 - pb) * k;
                    }
                    double e = 0;
                    if (look.ember)
                    {
                        double x = pos[j * 3], y = pos[j * 3 + 1], z = pos[j * 3 + 2];
                        // where the armour runs hot: big soft patches, more of them low down where the plate drags through the coals
                        double heat = sstep(0.4, 0.66, vnoise(x * 3.4 + 7.1, y * 3.4 + 1.3, z * 3.4 + 4.7) * 0.75 + vnoise(x * 8 + 2.2, y * 8 + 9.1, z * 8) * 0.25 + 0.04 * (1 - sstep(0.15, 0.55, y)));
                        double wx = x + (vnoise(x * 30, y * 30, z * 30) - 0.5) * 0.02, wz = z + (vnoise(x * 30 + 50, y * 30, z * 30) - 0.5) * 0.02;
                        double d = cracks(wx * 11, y * 11 + 3.3, wz * 11);
                        double line = 1 - sstep(0.02, 0.05 + 0.1 * heat, d);
                        double halo = (1 - sstep(0, 0.5, d)) * heat;
                        double edge = sstep(0.42, 0.75, (lum - 0.08) / 0.5) * (0.3 + 0.7 * sstep(0.08, 0.3, y)); // the painted plate edges catch the heat too
                        e = Math.min(1, Math.max(line * (0.3 + 0.7 * heat), halo * 0.45) + edge * (0.12 + 0.5 * heat));
                    }
                    double cr = look.cloth[tc], cg = look.cloth[tc + 1], cb = look.cloth[tc + 2];
                    // armour everywhere but the head; scarf-red texels become cloth wherever they are
                    double nr = pr + (r - pr) * prot, ng = pg + (g - pg) * prot, nb = pb + (b - pb) * prot;
                    nr += (cr - nr) * cloth; ng += (cg - ng) * cloth; nb += (cb - nb) * cloth;
                    if (glow != null && half != null)
                    {
                        e *= (1 - prot) * (1 - cloth * 0.65) * (0.4 + 0.6 * sstep(0.05, 0.24, pos[j * 3 + 1])); // boots stay dim: they bloom into the ground otherwise
                        int te = (int)Math.round(255 * e) * 3; double a = Math.min(1, e * 1.5);
                        double er = EMBER[te], eg = EMBER[te + 1], eb = EMBER[te + 2];
                        nr += (er - nr) * a * 0.9; ng += (eg - ng) * a * 0.9; nb += (eb - nb) * a * 0.9;
                        var gd = glow.data;
                        gd[o] = u8c(Math.max(half[(int)Math.round(nr)], er * a)); gd[o + 1] = u8c(Math.max(half[(int)Math.round(ng)], eg * a)); gd[o + 2] = u8c(Math.max(half[(int)Math.round(nb)], eb * a)); gd[o + 3] = 255;
                    }
                    px[o] = u8c(nr); px[o + 1] = u8c(ng); px[o + 2] = u8c(nb);
                }
                ctx.putImageData(id, 0, 0);

                THREE.CanvasTexture like(HTMLCanvasElement c)
                {
                    var t = new THREE.CanvasTexture(c);
                    t.flipY = old.flipY; t.colorSpace = old.colorSpace; t.wrapS = old.wrapS; t.wrapT = old.wrapT;
                    t.magFilter = old.magFilter; t.minFilter = old.minFilter; t.anisotropy = old.anisotropy; t.generateMipmaps = old.generateMipmaps;
                    t.channel = old.channel; t.name = $"{(old.name != null && old.name.Length > 0 ? old.name : "hero")}-tier{JS.str(tier)}";
                    t.needsUpdate = true;
                    return t;
                }
                var paint = like(cv);
                bool usedAsGlow = mt.emissiveMap == old;
                mt.map = paint;
                var made = new List<HTMLCanvasElement> { cv };
                if (glow != null)
                {
                    var gc = new HTMLCanvasElement(w, h);
                    gc.getContext("2d").putImageData(glow, 0, 0);
                    mt.emissiveMap = like(gc);
                    mt.emissive.setScalar(1);
                    mt.emissiveIntensity = EMBER_BOOST;
                    made.Add(gc);
                }
                else if (usedAsGlow) mt.emissiveMap = paint;
                mt.needsUpdate = true;
                tierCanvases[tier] = made;
            }
            catch (Exception err)
            {
                JS.warn("hero tier paint failed " + err); // the hero simply keeps the look he was made with
            }
        }
    }
}
