// Port of src/malgrath.ts
// Malgrath, Orc Warlord: a boss colossus that drags a chained ship anchor.
// Model made by the owner in Claude Design (low-poly, flat-shaded, battle-worn).
// Ported as-is; the game merges its many parts so it draws fast.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Embervale
{
    public static partial class Malgrath
    {
        /// <summary>The options object of weather(): { seed = 1, dirt = 1, rust = 0, dent = 1, blood = .5, ground = 0, tint = [.4, .31, .22] }.</summary>
        public class WeatherOpts
        {
            public double seed = 1, dirt = 1, rust = 0, dent = 1, blood = .5, ground = 0;
            public double[] tint = { .4, .31, .22 };
        }

        // PORT: hs, sm, noise, cl and mix are closures inside weather() in the TS; here they are private functions of the class
        // (same code) so they can be tested against node.
        static double hs(double a, double b, double c, double s)
        {
            unchecked
            {
                int h = Math.imul(JS.i32(a), 374761393) ^ Math.imul(JS.i32(b) + 1013, 668265263) ^ Math.imul(JS.i32(c) + 7919, (int)2246822519) ^ Math.imul(JS.i32(s + 1), (int)3266489917); h = Math.imul(h ^ (int)((uint)h >> 15), (int)2246822519); h ^= (int)((uint)h >> 13); h = Math.imul(h, (int)3266489917); h ^= (int)((uint)h >> 16); return (uint)h / 4294967295.0;
            }
        }
        static double sm(double t) { return t * t * (3 - 2 * t); }
        static double noise(double x, double y, double z, double s) { double ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z), fx = sm(x - ix), fy = sm(y - iy), fz = sm(z - iz); double r = 0; for (int k = 0; k < 8; k++) { int a = k & 1, b = (k >> 1) & 1, c = (k >> 2) & 1; r += hs(ix + a, iy + b, iz + c, s) * (a != 0 ? fx : 1 - fx) * (b != 0 ? fy : 1 - fy) * (c != 0 ? fz : 1 - fz); } return r; }
        static double cl(double x) { return Math.min(1, Math.max(0, x)); }
        static double mix(double c, double t, double tg) { return c * (1 - t) + c * tg * t; }

        static readonly Regex fabRe = new Regex("cloth|cape|plume|tabard|leather|under|skin|loin|membrane|wrap|grip|padding|char|wood|fur|hair|paint");
        /// <summary>JS truthiness of a userData value.</summary>
        static bool truthy(object v) { return v != null && !(v is bool && !(bool)v) && !(v is double && ((double)v == 0 || double.IsNaN((double)v))) && !(v is int && (int)v == 0) && !(v is string && ((string)v).Length == 0); }

        public static THREE.Object3D weather(THREE.Object3D root, WeatherOpts o = null)
        {
            o = o ?? new WeatherOpts();
            double seed = o.seed, dirt = o.dirt, rust = o.rust, dent = o.dent, blood = o.blood, ground = o.ground; double[] tint = o.tint;
            root.updateMatrixWorld(true);
            var meshes = new List<THREE.Object3D>(); root.traverse((m) => { if (m.isMesh) meshes.Add(m); });
            THREE.Vector3 v = new THREE.Vector3(); var W = new[] { new THREE.Vector3(), new THREE.Vector3(), new THREE.Vector3() };
            foreach (var mesh in meshes)
            {
                // (a mesh with a list of materials has no single standard material in three.js either: skipped)
                var mat = mesh is THREE.Mesh && ((THREE.Mesh)mesh).materials != null ? null : mesh.material as THREE.MeshStandardMaterial;
                object decal;
                if (mat == null || mat.emissiveIntensity > 0 || (mesh.userData.TryGetValue("decal", out decal) && truthy(decal))) continue;
                mat.vertexColors = true; mat.needsUpdate = true;
                bool fab = fabRe.IsMatch(mat.name);
                object dirtK;
                double dK = mat.userData.TryGetValue("dirtK", out dirtK) && dirtK != null ? Convert.ToDouble(dirtK) : 1;
                var g = mesh.geometry.index != null ? mesh.geometry.toNonIndexed() : mesh.geometry;
                var pos = g.attributes.position; int n = pos.count;
                g.computeBoundingBox(); var sz = g.boundingBox.getSize(v); double amp = Math.min(.012, Math.max(sz.x, sz.y, sz.z) * .035) * dent * (fab ? .5 : 1);
                if (amp > 0) for (int i = 0; i < n; i++)
                    {
                        double x = pos.getX(i), y = pos.getY(i), z = pos.getZ(i), qx = Math.round(x * 400), qy = Math.round(y * 400), qz = Math.round(z * 400);
                        pos.setXYZ(i, x + (hs(qx, qy, qz, seed) - .5) * 2 * amp, y + (hs(qx, qy, qz, seed + 1) - .5) * 2 * amp, z + (hs(qx, qy, qz, seed + 2) - .5) * 2 * amp);
                    }
                g.computeVertexNormals();
                var col = new double[n * 3];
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


        // PORT: the JS helpers of buildDemon take a point either as an [x, y, z] array or as a Vector3
        // (`V(a)`, `position.set(...pos)`); P3 is that "either", read at the moment of the call like the JS spread.
        struct P3
        {
            public double x, y, z;
            public P3(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
            public static implicit operator P3(double[] a) { return new P3(a[0], a[1], a[2]); }
            public static implicit operator P3(int[] a) { return new P3(a[0], a[1], a[2]); }
            public static implicit operator P3(THREE.Vector3 v) { return new P3(v.x, v.y, v.z); }
        }
        static readonly P3 P000 = new P3(0, 0, 0), P111 = new P3(1, 1, 1);
        /// <summary>The material table `m` of buildDemon.</summary>
        class Mats
        {
            public THREE.MeshStandardMaterial skin, skin2, skin3, lip, paint, paintW, tusk, bone, socket, eye, mouth, hair, fur, fur2, leather, wrap, iron, iron2, rust, chain, rivet, nail;
        }
        /// <summary>One entry of `handPos`: { E, W, dW }.</summary>
        class HandPos { public double[] E, W; public THREE.Vector3 dW; }

        // Malgrath — orc/troll warlord colossus. Low-poly, flat-shaded. Faces +z, y-up, meters, 10 m tall.
        static THREE.Group buildDemon()
        {
            const double PI = Math.PI;
            THREE.MeshStandardMaterial mk(string name, int color, double rough = .85, double metal = 0, int em = 0, double ei = 0) { return new THREE.MeshStandardMaterial(new THREE.MaterialParameters { name = name, color = color, roughness = rough, metalness = metal, emissive = em, emissiveIntensity = ei, flatShading = true, side = THREE.DoubleSide }); }
            var m = new Mats
            {
                skin = mk("skin_green", 0x6b7a34), skin2 = mk("skin_green_deep", 0x4a5724), skin3 = mk("skin_green_ridge", 0x84923f), lip = mk("skin_lip", 0x353d17),
                paint = mk("paint_war_red", 0x9a2414, .9), paintW = mk("paint_bone_white", 0xcfc39a, .9),
                tusk = mk("tusk_ivory", 0xddcfa4, .5), bone = mk("bone", 0xc8b88e, .6), socket = mk("eye_socket", 0x0b0806, 1),
                eye = mk("eye_glow", 0xffe08a, .3, 0, 0xffaa18, 5), mouth = mk("mouth_dark", 0x1c0d08, 1), hair = mk("hair_black", 0x15120e, .95),
                fur = mk("fur_mantle", 0x4f3924, 1), fur2 = mk("fur_mantle_dark", 0x2b1f15, 1),
                leather = mk("leather_strap", 0x3e2816, .9), wrap = mk("leather_wrap", 0x5a3c22, .9),
                iron = mk("iron_rusted", 0x5d4434, .75, .45), iron2 = mk("iron_dark", 0x36322d, .6, .55), rust = mk("rust", 0x80461f, .95, .2),
                chain = mk("chain_iron", 0x4a443b, .55, .6), rivet = mk("rivet", 0x24201c, .5, .6), nail = mk("claw_nail", 0x2a241a, .5),
            };
            var root = new THREE.Group(); root.name = "malgrath_orc_warlord";
            var UP = new THREE.Vector3(0, 1, 0);
            THREE.Vector3 V(P3 a) { return new THREE.Vector3(a.x, a.y, a.z); }
            THREE.Mesh add(THREE.Object3D p, THREE.BufferGeometry g, THREE.Material mat, string name, P3? pos = null, P3? rot = null, P3? sc = null) { P3 pos_ = pos ?? P000, rot_ = rot ?? P000, sc_ = sc ?? P111; var o = new THREE.Mesh(g, mat); o.name = name; o.position.set(pos_.x, pos_.y, pos_.z); o.rotation.set(rot_.x, rot_.y, rot_.z); o.scale.set(sc_.x, sc_.y, sc_.z); p.add(o); return o; }
            THREE.Group grp(THREE.Object3D p, string name, P3? pos = null, P3? rot = null) { P3 pos_ = pos ?? P000, rot_ = rot ?? P000; var g = new THREE.Group(); g.name = name; g.position.set(pos_.x, pos_.y, pos_.z); g.rotation.set(rot_.x, rot_.y, rot_.z); p.add(g); return g; }
            THREE.BufferGeometry box(double x, double y, double z) { return new THREE.BoxGeometry(x, y, z); }
            THREE.BufferGeometry cone(double r, double h, int s = 4) { var g = new THREE.ConeGeometry(r, h, s); g.translate(0, h / 2, 0); return g; }
            THREE.Mesh lump(THREE.Object3D p, P3 pos, double r, P3 sc, THREE.Material mat, string name, P3? rot = null) { return add(p, new THREE.DodecahedronGeometry(r, 0), mat, name, pos, rot ?? P000, sc); }
            THREE.Mesh seg(THREE.Object3D p, P3 a0, P3 b0, double r1, double r2, THREE.Material mat, string name, int sides = 7) { var a = V(a0); var b = V(b0); var d = b.clone().sub(a); var o = add(p, new THREE.CylinderGeometry(r2, r1, d.length(), sides), mat, name); o.position.copy(a).add(b).multiplyScalar(.5); o.quaternion.setFromUnitVectors(UP, d.normalize()); return o; }
            THREE.Vector3 at(P3 a, P3 b, double t) { return V(a).lerp(V(b), t); }
            THREE.Mesh band(THREE.Object3D p, P3 a, P3 b, double r1, double r2, double t, double w, THREE.Material mat, string name, double grow = .02) { return seg(p, at(a, b, t - w), at(a, b, t + w), r1 + (r2 - r1) * t + grow, r1 + (r2 - r1) * t + grow, mat, name); }
            THREE.Mesh point(THREE.Object3D p, P3 pos, P3 dir, double r, double h, THREE.Material mat, string name, int s = 4) { var o = add(p, cone(r, h, s), mat, name, pos); o.quaternion.setFromUnitVectors(UP, V(dir).normalize()); return o; }
            var linkG = new THREE.TorusGeometry(1, .32, 3, 6); linkG.scale(1, 1.6, 1);
            void links(THREE.Object3D p, IList<THREE.Vector3> pts, double s, string name)
            {
                var c = new THREE.CatmullRomCurve3(pts.Select((q) => V(q)).ToList()); int n = (int)Math.max(2, Math.round(c.getLength() / (s * 2.3)));
                for (int i = 0; i <= n; i++) { var o = add(p, linkG, m.chain, $"{name}_{i}"); o.scale.setScalar(s); o.position.copy(c.getPointAt((double)i / n)); o.quaternion.setFromUnitVectors(UP, c.getTangentAt((double)i / n)); if (i % 2 != 0) o.rotateY(PI / 2); }
            }
            void rivets(THREE.Object3D p, double w, double h, double z, string name) { foreach (var (a, b) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }) add(p, new THREE.SphereGeometry(.022, 4, 3), m.rivet, name, new[] { a * w, b * h, z }); }
            THREE.Group skull(THREE.Object3D p, P3 pos, P3 rot, double s, string name)
            {
                var g = grp(p, name, pos, rot); g.scale.setScalar(s);
                lump(g, new[] { 0, .05, 0 }, .1, new[] { 1, .95, 1.1 }, m.bone, $"{name}_cranium");
                add(g, box(.12, .07, .08), m.bone, $"{name}_face", new[] { 0, -.03, .07 });
                foreach (var x in new[] { -1, 1 }) add(g, box(.04, .035, .02), m.socket, $"{name}_eye", new[] { x * .03, .01, .11 });
                add(g, box(.02, .025, .02), m.socket, $"{name}_nose", new[] { 0, -.03, .115 });
                add(g, box(.09, .025, .06), m.bone, $"{name}_jaw", new[] { 0, -.08, .06 }, new[] { .2, 0, 0 });
                return g;
            }

            // ---------- legs ----------
            foreach (var s in new[] { -1, 1 })
            {
                string sd = s < 0 ? "R" : "L"; double[] A = { s * .36, 1.38, 0 }, K = { s * .52, .78, .16 }, An = { s * .5, .17, -.02 };
                seg(root, A, K, .31, .23, m.skin, $"thigh_{sd}");
                lump(root, new[] { s * .46, 1.1, .17 }, .2, new[] { .9, 1.5, .75 }, m.skin3, $"quad_{sd}", new[] { .2, 0, s * .2 });
                lump(root, new[] { s * .56, 1.06, -.08 }, .18, new[] { .8, 1.4, .8 }, m.skin2, $"hamstring_{sd}");
                band(root, A, K, .31, .23, .42, .025, m.paint, $"thigh_paint_{sd}0");
                band(root, A, K, .31, .23, .54, .02, m.paint, $"thigh_paint_{sd}1");
                lump(root, K, .17, new[] { 1, .9, 1 }, m.skin2, $"knee_{sd}");
                seg(root, K, An, .22, .15, m.skin, $"shin_{sd}");
                lump(root, new[] { s * .52, .55, -.1 }, .16, new[] { 1, 1.7, .9 }, m.skin, $"calf_{sd}");
                var gv = grp(root, $"greave_{sd}", new[] { s * .515, .5, .2 }, new[] { -.12, s * .1, 0 });
                add(gv, box(.3, .44, .05), m.iron, $"greave_plate_{sd}"); add(gv, box(.12, .14, .052), m.rust, $"greave_rust_{sd}", new[] { s * .06, -.1, .005 }, new[] { 0, 0, .4 }); rivets(gv, .12, .18, .03, $"greave_rivet_{sd}");
                band(root, K, An, .22, .15, .35, .025, m.leather, $"greave_strap_{sd}0", .035); band(root, K, An, .22, .15, .72, .025, m.leather, $"greave_strap_{sd}1", .035);
                add(root, box(.36, .17, .5), m.skin2, $"foot_{sd}", new[] { s * .5, .085, .1 });
                for (int i = 0; i < 3; i++) { double x = s * .5 + (i - 1) * .11; add(root, box(.1, .12, .14), m.skin2, $"toe_{sd}{i}", new[] { x, .06, .38 }); point(root, new[] { x, .06, .44 }, new[] { 0, -.3, 1 }, .035, .12, m.nail, $"toe_claw_{sd}{i}"); }
                for (int i = 0; i < 9; i++) { double a = (i / 9.0) * PI * 2; point(root, new[] { s * .5 + Math.sin(a) * .16, .3, -.02 + Math.cos(a) * .16 }, new[] { Math.sin(a) * .5, -1, Math.cos(a) * .5 }, .07, .24, i % 2 != 0 ? m.fur : m.fur2, $"ankle_fur_{sd}{i}"); }
            }

            // ---------- hips ----------
            add(root, new THREE.CylinderGeometry(.56, .5, .42, 8), m.skin2, "pelvis", new[] { 0, 1.42, 0 }, new[] { 0, 0, 0 }, new[] { 1, 1, .72 });
            add(root, new THREE.CylinderGeometry(.6, .6, .14, 10, 1, true), m.leather, "belt", new[] { 0, 1.56, 0 }, new[] { 0, 0, 0 }, new[] { 1, 1, .74 });
            THREE.BufferGeometry flap(double w, double h, int n) { var s = new THREE.Shape(); s.moveTo(-w, 0); s.lineTo(w, 0); for (int i = 0; i <= n; i++) { double x = w - (2 * w * i) / n; s.lineTo(x * .85, -h * (i % 2 != 0 ? .72 : 1) - (i % 3) * .06); } s.closePath(); return new THREE.ExtrudeGeometry(s, new THREE.ExtrudeOptions { depth = .03, bevelEnabled = false }); }
            add(root, flap(.34, .62, 7), m.fur, "loin_fur_front", new[] { 0, 1.52, .4 }, new[] { -.12, 0, 0 });
            add(root, flap(.42, .7, 8), m.leather, "loin_leather_back", new[] { 0, 1.52, -.4 }, new[] { .12, PI, 0 });
            foreach (var s in new[] { -1, 1 }) add(root, flap(.22, .5, 5), m.fur2, $"loin_side_{s}", new[] { s * .55, 1.52, 0 }, new[] { 0, s * PI / 2, s * .15 });
            skull(root, new[] { 0, 1.56, .48 }, new[] { 0, 0, 0 }, 1.9, "belt_skull");
            foreach (var (x, z, y) in new[] { (-.45, .3, 1.28), (-.35, .38, 1.22), (.48, .28, 1.3), (.4, .36, 1.18) })
            {
                seg(root, new[] { x, 1.5, z }, new[] { x, y + .1, z + .02 }, .008, .008, m.leather, "trophy_cord");
                skull(root, new[] { x, y, z + .04 }, new[] { .2, x * .5, 0 }, 1.1, "trophy_skull");
            }

            // ---------- upper body: hunched forward, twisted toward the anchor ----------
            var U = grp(root, "upper_body", new[] { 0, 1.5, 0 }, new[] { .3, .16, 0 });
            var B = grp(U, "upper_offset", new[] { 0, -1.5, 0 });
            add(B, new THREE.CylinderGeometry(.54, .5, .46, 8), m.skin, "abdomen", new[] { 0, 1.8, .02 }, new[] { 0, 0, 0 }, new[] { 1, 1, .74 });
            lump(B, new[] { 0, 1.74, .2 }, .3, new[] { 1.2, .95, .62 }, m.skin, "gut");
            for (int r = 0; r < 2; r++) foreach (var s in new[] { -1, 1 }) add(B, box(.15, .1, .06), m.skin3, $"ab_{r}_{s}", new[] { s * .09, 1.98 - r * .11, .4 - r * .01 }, new[] { -.15, s * .12, 0 });
            var belly = grp(B, "belly_plate", new[] { 0, 1.7, .44 }, new[] { .08, 0, 0 });
            add(belly, box(.56, .26, .05), m.iron2, "belly_plate_iron"); add(belly, box(.18, .1, .052), m.rust, "belly_rust", new[] { -.14, -.04, .003 }, new[] { 0, 0, .3 }); rivets(belly, .24, .09, .03, "belly_rivet");
            add(B, new THREE.CylinderGeometry(1.02, .58, .74, 8), m.skin, "chest", new[] { 0, 2.3, 0 }, new[] { 0, 0, 0 }, new[] { 1, 1, .62 });
            add(B, new THREE.CylinderGeometry(.34, .82, .38, 6), m.skin2, "trapezius", new[] { 0, 2.84, -.08 }, new[] { 0, 0, 0 }, new[] { 1, 1, .62 });
            foreach (var s in new[] { -1, 1 })
            {
                var pec = add(B, box(.52, .34, .16), m.skin3, $"pec_{s}", new[] { s * .28, 2.38, .5 }, new[] { -.22, s * .26, s * .1 });
                add(B, box(.48, .06, .12), m.skin2, $"pec_shadow_{s}", new[] { s * .28, 2.2, .45 }, new[] { -.2, s * .26, s * .1 });
                for (int i = 0; i < 3; i++) add(B, box(.12, .08, .12), m.skin2, $"serratus_{s}{i}", new[] { s * (.66 - i * .03), 2.18 - i * .11, .3 }, new[] { 0, s * .6, s * .4 });
                lump(B, new[] { s * .7, 2.35, -.3 }, .3, new[] { 1, 1.4, .7 }, m.skin2, $"lat_{s}");
                if (s < 0) for (int i = 0; i < 3; i++) add(pec, box(.05, .3, .01), m.paint, $"chest_paint_claw_{i}", new[] { -.12 + i * .1, 0, .085 }, new[] { 0, 0, .35 });
            }
            add(B, box(.06, .5, .02), m.paint, "chest_paint_center", new[] { 0, 2.2, .53 }, new[] { -.25, 0, 0 });
            seg(B, new[] { 0, 2.7, .12 }, new[] { 0, 2.95, .32 }, .28, .24, m.skin2, "neck");
            // crude chest plate on the left, strapped across the back
            var cp = grp(B, "chest_plate", new[] { .4, 2.32, .6 }, new[] { -.18, .4, .08 });
            add(cp, box(.46, .42, .05), m.iron, "chest_plate_iron"); add(cp, box(.2, .16, .052), m.rust, "chest_plate_rust", new[] { .08, .1, .003 }, new[] { 0, 0, -.3 }); rivets(cp, .19, .17, .03, "chest_plate_rivet");
            add(cp, box(.4, .012, .056), m.socket, "chest_plate_gouge", new[] { -.02, -.05, 0 }, new[] { 0, 0, .5 });
            seg(B, new[] { .62, 2.45, .5 }, new[] { .85, 2.6, -.2 }, .03, .03, m.leather, "chest_strap_top", 4);
            seg(B, new[] { .18, 2.15, .62 }, new[] { -.6, 2.0, .3 }, .03, .03, m.leather, "chest_strap_low", 4);
            // tooth necklace
            for (int i = 0; i < 11; i++) { double a = (i / 10.0 - .5) * 2.2; point(B, new[] { Math.sin(a) * .46, 2.66 - Math.cos(a) * .1, .5 + Math.cos(a) * .12 }, new[] { 0, -1, .2 }, .03, .13, i % 2 != 0 ? m.tusk : m.bone, $"necklace_tooth_{i}"); }
            skull(B, new[] { 0, 2.48, .66 }, new[] { -.2, 0, 0 }, 1.2, "necklace_skull");

            // ---------- fur mantle ----------
            add(B, new THREE.TorusGeometry(.66, .18, 4, 12), m.fur, "mantle_roll", new[] { 0, 2.84, -.06 }, new[] { PI / 2, 0, 0 }, new[] { 1.25, .8, 1 });
            for (int L = 0; L < 2; L++) for (int i = 0; i < 20; i++)
                {
                    double a = (i / 19.0 - .5) * PI * 1.5 + L * .08, R = .86 - L * .14;
                    if (Math.abs(a) < .25 && L != 0) continue;
                    point(B, new[] { Math.sin(a) * R * 1.1, 2.86 - L * .14 + Math.sin(i * 3.7) * .04, -Math.cos(a) * R * .62 - .06 }, new[] { Math.sin(a) * .7, -1, -Math.cos(a) * .7 }, .13, .5 + (i % 3) * .1, (i + L) % 2 != 0 ? m.fur : m.fur2, $"mantle_fur_{L}_{i}");
                }

            // ---------- arms ----------
            var handPos = new Dictionary<string, HandPos>();
            foreach (var s in new[] { -1, 1 })
            {
                string sd = s < 0 ? "R" : "L"; double[] S = { s * .98, 2.5, 0 }, E = { s * 1.22, 1.82, .12 }, W = s < 0 ? new[] { s * 1.32, 1.12, .48 } : new[] { s * 1.34, 1.1, .36 };
                lump(B, S, .38, new[] { 1, 1.05, 1.05 }, m.skin, $"deltoid_{sd}");
                seg(B, S, E, .3, .24, m.skin, $"upperarm_{sd}");
                lump(B, new[] { s * 1.12, 2.12, .2 }, .2, new[] { .9, 1.5, .9 }, m.skin3, $"bicep_{sd}");
                lump(B, new[] { s * 1.18, 2.12, -.12 }, .19, new[] { .9, 1.5, .9 }, m.skin2, $"tricep_{sd}");
                band(B, S, E, .3, .24, .62, .02, m.paint, $"arm_paint_{sd}0"); band(B, S, E, .3, .24, .72, .02, m.paint, $"arm_paint_{sd}1");
                lump(B, E, .2, new[] { 1, .9, 1 }, m.skin2, $"elbow_{sd}");
                seg(B, E, W, .3, .21, m.skin, $"forearm_{sd}");
                lump(B, at(E, W, .25).add(V(new[] { s * .1, 0, .04 })), .19, new[] { .9, 1.5, .9 }, m.skin3, $"forearm_bulge_{sd}");
                var br = seg(B, at(E, W, .48), at(E, W, .84), .29, .25, m.iron, $"bracer_{sd}", 8); br.scale.x = br.scale.z = 1.06;
                band(B, E, W, .3, .21, .52, .02, m.leather, $"bracer_strap_{sd}0", .04); band(B, E, W, .3, .21, .8, .02, m.leather, $"bracer_strap_{sd}1", .04);
                // PORT: `out` is a C# keyword: the TS local `out` is `out_` here.
                THREE.Vector3 dW = V(W).sub(V(E)).normalize(), out_ = new THREE.Vector3(s, 0, 0).addScaledVector(dW, -s * dW.x).normalize();
                for (int i = 0; i < 3; i++) point(B, at(E, W, .55 + i * .11).addScaledVector(out_, .27), out_.clone().addScaledVector(dW, -.3), .045, .22 - i * .03, m.iron2, $"bracer_spike_{sd}{i}");
                var hand = grp(B, $"hand_{sd}", W); hand.quaternion.setFromUnitVectors(UP, dW);
                add(hand, box(.34, .3, .26), m.skin2, $"palm_{sd}", new[] { 0, .14, 0 });
                bool fist = s < 0;
                for (int i = 0; i < 4; i++)
                {
                    var f = grp(hand, $"finger_{sd}{i}", new[] { (i - 1.5) * .082, .28, .04 }, new[] { fist ? 1.5 : .5, 0, fist ? 0 : (i - 1.5) * .18 });
                    add(f, box(.075, .16, .085), m.skin2, $"phalanx_{sd}{i}", new[] { 0, .08, 0 });
                    var k = grp(f, $"fingertip_{sd}{i}", new[] { 0, .16, 0 }, new[] { fist ? 1.3 : .6, 0, 0 });
                    add(k, box(.068, .1, .078), m.skin2, $"phalanx2_{sd}{i}", new[] { 0, .05, 0 });
                    add(k, cone(.03, .1, 4), m.nail, $"claw_{sd}{i}", new[] { 0, .1, .01 }, new[] { .3, 0, 0 }, new[] { 1, 1, .6 });
                }
                var th = grp(hand, $"thumb_{sd}", new[] { -s * .15, .14, .08 }, new[] { .9, 0, s * .7 });
                add(th, box(.08, .17, .08), m.skin2, $"thumb_{sd}", new[] { 0, .08, 0 });
                add(th, cone(.03, .1, 4), m.nail, $"thumb_claw_{sd}", new[] { 0, .17, 0 }, new[] { .3, 0, 0 }, new[] { 1, 1, .6 });
                if (!fist) for (int i = 0; i < 3; i++) add(hand, cone(.03, .09, 4), m.iron2, $"knuckle_spike_{i}", new[] { (i - 1) * .1, .3, .14 }, new[] { PI / 2, 0, 0 });

                // skull pauldron
                var pg = grp(B, $"pauldron_{sd}", new[] { s * 1.0, 2.7, -.02 }, new[] { 0, 0, -s * .42 });
                add(pg, new THREE.SphereGeometry(.5, 8, 4, 0, PI * 2, 0, PI / 2), m.iron, $"pauldron_shell_{sd}", new[] { 0, 0, 0 }, new[] { 0, 0, 0 }, new[] { 1, .62, 1.05 });
                add(pg, new THREE.TorusGeometry(.5, .04, 3, 10), m.rust, $"pauldron_rim_{sd}", new[] { 0, 0, 0 }, new[] { PI / 2, 0, 0 }, new[] { 1, 1.05, 1 });
                for (int i = 0; i < 8; i++) { double a = (i / 8.0) * PI * 2; add(pg, new THREE.SphereGeometry(.03, 4, 3), m.rivet, $"pauldron_rivet_{sd}", new[] { Math.cos(a) * .46, .06, Math.sin(a) * .48 }); }
                var bs = grp(pg, $"beast_skull_{sd}", new[] { s * .05, .28, .05 }, new[] { -.1, s * .55, 0 });
                lump(bs, new[] { 0, 0, 0 }, .2, new[] { 1, .8, 1.2 }, m.bone, $"beast_cranium_{sd}");
                add(bs, box(.22, .14, .3), m.bone, $"beast_snout_{sd}", new[] { 0, -.05, .24 }, new[] { .15, 0, 0 });
                foreach (var x in new[] { -1, 1 })
                {
                    add(bs, box(.07, .06, .04), m.socket, $"beast_eye_{sd}", new[] { x * .09, .03, .2 });
                    add(bs, box(.035, .025, .02), m.socket, $"beast_nostril_{sd}", new[] { x * .04, -.02, .395 });
                    point(bs, new[] { x * .1, -.12, .3 }, new[] { 0, -1, .2 }, .025, .12, m.tusk, $"beast_fang_{sd}");
                    double[] h1 = { x * .14, .08, -.02 }, h2 = { x * .36, .2, -.16 }, h3 = { x * .44, .44, -.12 };
                    seg(bs, h1, h2, .07, .045, m.bone, $"beast_horn_a_{sd}", 5); seg(bs, h2, h3, .045, .01, m.bone, $"beast_horn_b_{sd}", 5);
                }
                for (int i = 0; i < 3; i++) point(pg, new[] { s * (.18 + i * .1), .22 - i * .06, -.26 + i * .05 }, new[] { s * .6, 1, -.4 }, .05, .36 - i * .06, m.bone, $"pauldron_spike_{sd}{i}");
                handPos[sd] = new HandPos { E = E, W = W, dW = dW };
            }

            // ---------- head ----------
            var head = grp(B, "head", new[] { 0, 2.94, .5 }, new[] { .16, -.12, 0 }); head.scale.setScalar(1.25);
            lump(head, new[] { 0, .13, -.05 }, .24, new[] { 1.05, .82, 1.05 }, m.skin, "cranium");
            foreach (var s in new[] { -1, 1 })
            {
                add(head, box(.24, .09, .15), m.skin2, $"brow_{s}", new[] { s * .11, .16, .17 }, new[] { -.3, s * .15, s * .32 });
                add(head, box(.09, .045, .03), m.socket, $"eye_socket_{s}", new[] { s * .09, .1, .205 }, new[] { 0, s * .2, s * .25 });
                add(head, new THREE.OctahedronGeometry(.026, 0), m.eye, $"eye_{s}", new[] { s * .09, .1, .222 }, new[] { 0, s * .2, s * .25 }, new[] { 1.5, .55, .4 });
                add(head, box(.1, .03, .05), m.skin2, $"eye_bag_{s}", new[] { s * .09, .065, .2 }, new[] { 0, s * .2, 0 });
                add(head, box(.1, .07, .1), m.skin3, $"cheekbone_{s}", new[] { s * .15, .04, .15 }, new[] { 0, s * .4, 0 });
                add(head, cone(.08, .34, 4), m.skin2, $"ear_{s}", new[] { s * .2, .1, -.04 }, new[] { -.35, 0, -s * 1.3 }, new[] { 1, 1, .35 });
                add(head, new THREE.TorusGeometry(.025, .007, 3, 6), m.iron2, $"ear_ring_{s}", new[] { s * .32, .13, -.07 }, new[] { 0, PI / 2, 0 });
                add(head, box(.18, .025, .015), m.paint, $"face_paint_{s}", new[] { s * .1, .1, .215 }, new[] { 0, s * .2, s * .25 });
            }
            add(head, box(.15, .09, .11), m.skin2, "nose", new[] { 0, .035, .25 }, new[] { .35, 0, 0 });
            foreach (var s in new[] { -1, 1 }) add(head, box(.03, .02, .02), m.socket, $"nostril_{s}", new[] { s * .035, .0, .3 });
            add(head, new THREE.TorusGeometry(.03, .008, 3, 6), m.iron2, "nose_ring", new[] { 0, -.02, .3 });
            add(head, box(.3, .1, .2), m.skin, "muzzle", new[] { 0, -.04, .17 });
            add(head, box(.006, .12, .01), m.socket, "cheek_scar", new[] { -.13, .02, .2 }, new[] { 0, -.3, .5 });
            add(head, box(.24, .06, .12), m.mouth, "mouth", new[] { 0, -.11, .19 });
            var jaw = grp(head, "jaw", new[] { 0, -.08, 0 }, new[] { .18, 0, 0 });
            add(jaw, box(.38, .15, .3), m.skin2, "jaw_bone", new[] { 0, -.07, .1 });
            add(jaw, box(.18, .08, .08), m.skin2, "chin", new[] { 0, -.12, .23 });
            for (int i = 0; i < 3; i++) add(jaw, box(.018, .1, .01), m.paintW, $"chin_paint_{i}", new[] { (i - 1) * .05, -.1, .272 });
            for (int i = 0; i < 5; i++) add(jaw, cone(.016, .04, 4), m.tusk, $"low_tooth_{i}", new[] { (i - 2) * .04, .005, .245 });
            foreach (var s in new[] { -1, 1 })
            {
                add(jaw, cone(.05, .2, 5), m.tusk, $"tusk_{s}", new[] { s * .13, -.01, .22 }, new[] { -.3, 0, -s * .28 });
                add(jaw, cone(.026, .1, 4), m.tusk, $"tusk_tip_{s}", new[] { s * .175, .17, .285 }, new[] { -.55, 0, -s * .5 });
                add(jaw, cone(.022, .08, 4), m.tusk, $"tusk_small_{s}", new[] { s * .06, .0, .245 }, new[] { -.2, 0, 0 });
            }
            for (int i = 0; i < 6; i++) add(head, cone(.05 - i * .003, .2 - i * .015, 4), m.hair, $"mohawk_{i}", new[] { 0, .3 - i * .015, .1 - i * .07 }, new[] { -.4 - i * .2, 0, 0 }, new[] { .6, 1, 1 });
            var tk = new[] { new[] { 0, .26, -.28 }, new[] { 0, .1, -.4 }, new[] { 0, -.2, -.44 }, new[] { 0, -.5, -.42 } };
            for (int i = 0; i < 3; i++) seg(head, tk[i], tk[i + 1], .045 - i * .008, .04 - i * .008, m.hair, $"braid_{i}", 5);
            add(head, new THREE.TorusGeometry(.05, .014, 3, 6), m.bone, "braid_ring", tk[2], new[] { PI / 2, 0, 0 });
            var eyeL = new THREE.PointLight(0xffaa30, .6, 1.2); eyeL.name = "eye_light"; eyeL.position.set(0, .1, .45); head.add(eyeL);

            // ---------- chained anchor ----------
            root.updateMatrixWorld(true);
            HandPos hR = handPos["R"]; THREE.Vector3 grip = B.localToWorld(V(hR.W).addScaledVector(hR.dW, .16));
            var anc = grp(root, "anchor", new[] { grip.x - .08, 0, grip.z + .06 }, new[] { .06, 0, .08 });
            add(anc, box(.2, 2.6, .2), m.iron, "anchor_shank", new[] { 0, 1.5, 0 });
            add(anc, box(1.1, .14, .14), m.iron2, "anchor_stock", new[] { 0, 2.5, 0 }, new[] { 0, PI / 2, 0 });
            foreach (var z in new[] { -1, 1 }) add(anc, new THREE.OctahedronGeometry(.1, 0), m.iron2, "anchor_stock_knob", new[] { 0, 2.5, z * .56 });
            add(anc, new THREE.TorusGeometry(.24, .06, 4, 8), m.iron, "anchor_ring", new[] { 0, 3.02, 0 }, new[] { 0, PI / 2, 0 });
            add(anc, new THREE.TorusGeometry(.78, .11, 4, 10, PI), m.iron, "anchor_arms", new[] { 0, .98, 0 }, new[] { 0, 0, PI });
            add(anc, cone(.12, .22, 4), m.iron2, "anchor_crown", new[] { 0, .22, 0 }, new[] { PI, 0, 0 });
            foreach (var x in new[] { -1, 1 }) add(anc, cone(.24, .42, 3), m.iron, $"anchor_fluke_{x}", new[] { x * .78, .9, 0 }, new[] { 0, 0, -x * .45 }, new[] { 1, 1, .3 });
            foreach (var (y, x) in new[] { (.7, .05), (1.3, -.06), (1.9, .05), (2.3, -.04) }) lump(anc, new[] { x * 2, y, .09 }, .07, new[] { 1, 1.4, .5 }, m.rust, "anchor_rust");
            foreach (var (x, y) in new[] { (-.5, .5), (.55, .42), (-.2, .28) }) lump(anc, new[] { x, y, .08 }, .05, new[] { 1, .7, .7 }, m.bone, "anchor_barnacle");
            root.updateMatrixWorld(true);
            var ring = anc.localToWorld(V(new[] { 0, 3.02, 0 }));
            // PORT: `const { E, W, dW } = hR` and `h1` are `E_`, `W_`, `dW_`, `h1_` here (C# does not let a later local reuse a name from the loops above).
            double[] E_ = hR.E, W_ = hR.W; THREE.Vector3 dW_ = hR.dW, ax = dW_.clone(), u = ax.clone().cross(new THREE.Vector3(0, 0, 1)).normalize(), w = ax.clone().cross(u).normalize();
            var helix = new List<THREE.Vector3>(); for (int j = 0; j <= 28; j++) { double t = .12 + .32 * j / 28, a = j / 28.0 * PI * 4.5, r = .3 + (.21 - .3) * t + .05; helix.Add(B.localToWorld(V(E_).lerp(V(W_), t).addScaledVector(u, Math.cos(a) * r).addScaledVector(w, Math.sin(a) * r))); }
            THREE.Vector3 h0 = helix[0], h1_ = helix[helix.Count - 1];
            links(root, new[] { ring, V(new[] { (ring.x + h0.x) / 2 - .25, Math.min(ring.y, h0.y) - .35, (ring.z + h0.z) / 2 + .1 }), h0 }, .055, "anchor_chain");
            links(root, helix, .05, "arm_chain");
            links(root, new[] { h1_, at(h1_, grip, .5).add(V(new[] { 0, -.12, .06 })), grip }, .05, "grip_chain");
            links(root, new[] { B.localToWorld(V(new[] { -.85, 2.75, .25 })), B.localToWorld(V(new[] { -.38, 2.42, .66 })), B.localToWorld(V(new[] { .05, 2.05, .6 })), B.localToWorld(V(new[] { .4, 1.78, .5 })), B.localToWorld(V(new[] { .58, 1.58, .4 })) }, .05, "body_chain");
            HandPos hL = handPos["L"]; THREE.Vector3 wl = B.localToWorld(V(hL.W).addScaledVector(hL.dW, -.12));
            links(root, new[] { wl, wl.clone().add(V(new[] { .04, -.3, .02 })), wl.clone().add(V(new[] { .02, -.55, .06 })) }, .04, "wrist_chain");

            weather(root, new WeatherOpts { seed = 71, dirt = .75, rust = .7, dent = .6, blood = .35, ground = 1.1, tint = new[] { .36, .3, .2 } });
            var bb = new THREE.Box3().setFromObject(root);
            root.scale.setScalar(10 / (bb.max.y - bb.min.y));
            root.userData["height"] = 10.0;
            return root;
        }


        /// <summary>One entry of `buckets` in merge(): { g, mat, list }.</summary>
        class Bucket { public THREE.Object3D g; public THREE.Material mat; public List<THREE.Object3D> list = new List<THREE.Object3D>(); }

        /** Join meshes that share a material inside each moving part, so the boss costs a few draw calls instead of hundreds. */
        public static void merge(THREE.Object3D root, HashSet<THREE.Object3D> pivots)
        {
            root.updateMatrixWorld(true);
            Func<THREE.Object3D, THREE.Object3D> owner = (o) => { var p = o.parent; while (p != null && !pivots.Contains(p)) p = p.parent; return p; };
            var buckets = new Dictionary<string, Bucket>();
            root.traverse((o) =>
            {
                if (!o.isMesh) return;
                var g = owner(o); if (g == null) return;
                var key = g.uuid + "|" + o.material.uuid;
                if (!buckets.ContainsKey(key)) buckets[key] = new Bucket { g = g, mat = o.material };
                buckets[key].list.Add(o);
            });
            THREE.Matrix4 inv = new THREE.Matrix4(), m = new THREE.Matrix4();
            foreach (var bucket in buckets.Values)
            {
                var g = bucket.g; var mat = bucket.mat; var list = bucket.list;
                if (list.Count < 2) continue;
                inv.copy(g.matrixWorld).invert();
                var geos = list.Select((o) => { m.multiplyMatrices(inv, o.matrixWorld); var c = (o.geometry.index != null ? o.geometry.toNonIndexed() : o.geometry.clone()).applyMatrix4(m); if (c.attributes.color == null && mat.vertexColors) return null; return c; }).ToList();
                if (geos.Any((x) => x == null)) continue;
                var keys = string.Join(",", geos[0].attributes.keys.OrderBy((k) => k, StringComparer.Ordinal));
                if (geos.Any((x) => string.Join(",", x.attributes.keys.OrderBy((k) => k, StringComparer.Ordinal)) != keys)) continue;
                var merged = THREE.BufferGeometryUtils.mergeGeometries(geos, false);
                if (merged == null) continue;
                foreach (var o in list) o.parent.remove(o);
                var one = new THREE.Mesh(merged, mat); one.name = mat.name + "_merged";
                g.add(one);
            }
        }

        /** Malgrath at game size (about 6 m tall), with parts the game animates. */
        public static Model malgrath(double height = 6)
        {
            var root = buildDemon();
            root.scale.multiplyScalar(height / 10);
            var wrap = new THREE.Group();
            wrap.add(root);
            var upper = root.getObjectByName("upper_body");
            var head = root.getObjectByName("head");
            var jaw = root.getObjectByName("jaw");
            var anchor = root.getObjectByName("anchor");
            merge(root, new HashSet<THREE.Object3D>(new THREE.Object3D[] { root, upper, head, jaw, anchor }.Where((x) => x != null)));
            var mats = new List<THREE.MeshStandardMaterial>();
            root.getObjectByName("eye_light")?.removeFromParent(); // no extra lights in the game: they slow every frame
            wrap.traverse((o) => { if (o.isMesh) { o.castShadow = true; if (!mats.Contains((THREE.MeshStandardMaterial)o.material)) mats.Add((THREE.MeshStandardMaterial)o.material); } });
            // The game's hit flash (tint) restores these: every material needs them or the game loop crashes.
            foreach (var m in mats) { m.userData["baseEmissive"] = m.emissive.clone(); m.userData["baseIntensity"] = m.emissiveIntensity; }
            return new Model { root = wrap, mats = mats, parts = new Dictionary<string, THREE.Object3D> { { "body", root }, { "upper", upper }, { "head", head }, { "jaw", jaw }, { "anchor", anchor } } };
        }
    }
}
