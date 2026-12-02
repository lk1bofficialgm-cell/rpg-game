// Port of src/swords.ts
// Original anime-style sword blades. Each builder makes a blade along +Y
// starting at the guard (y = 0), sized by `len` and `w`.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Embervale
{
    public static partial class Swords
    {
        // BladeStyle = 'long' | 'sabre' | 'buster' | 'flame' | 'war' | 'rune' (a plain string here)

        public static readonly Dictionary<string, string> BLADE_NAMES = new Dictionary<string, string> {
            { "long", "Longsword" }, { "sabre", "Sabre" }, { "buster", "Buster blade" }, { "flame", "Flame blade" }, { "war", "War blade" }, { "rune", "Crystal runeblade" },
        };

        /** Pick a blade for the equipped weapon (loot base name / legendary) or the forge tier. */
        public static string bladeFor(string weaponName, string power, double tier)
        {
            if (power == "emberfall") return "flame";
            var n = (weaponName ?? "").ToLowerInvariant();
            if (n.Contains("sabre")) return "sabre";
            if (n.Contains("broadsword")) return "buster";
            if (n.Contains("war blade")) return "war";
            if (n.Contains("runeblade")) return "rune";
            if (n.Contains("longsword")) return "long";
            return (new[] { "long", "sabre", "flame", "rune" })[(int)Math.max(0, Math.min(3, tier))];
        }

        static THREE.MeshStandardMaterial steel(string c = "#d9e1ec") { return new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = c, metalness = 0.95, roughness = 0.18 }); }
        static THREE.MeshBasicMaterial glowMat(string c, double k = 2.2) { return new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color(c).multiplyScalar(k), toneMapped = false }); }

        /** Flat blade from a 2D outline (x = width, y = length), beveled to a sharp edge. */
        static THREE.Mesh bladeShape(List<(double x, double y)> pts, double thick, THREE.Material mat)
        {
            var s = new THREE.Shape(pts.Select((p) => new THREE.Vector2(p.x, p.y)).ToList());
            var g = new THREE.ExtrudeGeometry(s, new THREE.ExtrudeOptions { depth = thick, bevelEnabled = true, bevelThickness = thick * 0.9, bevelSize = thick * 0.9, bevelSegments = 1, curveSegments = 6 });
            g.translate(0, 0, -thick / 2);
            var m = new THREE.Mesh(g, mat);
            m.castShadow = true;
            return m;
        }

        public static THREE.Group makeBlade(string style, double len, double w, string glow = "#000000")
        {
            var g = new THREE.Group();
            double L = len, W = w, T = W * 0.14;
            var lit = glow != "#000000";
            THREE.MeshBasicMaterial edge(string c) { return glowMat(c, lit ? 2.4 : 1.4); }
            switch (style)
            {
                case "long":
                    {
                        // clean straight blade, central fuller, accent line
                        g.add(bladeShape(new List<(double x, double y)> { (-W / 2, 0), (W / 2, 0), (W / 2, L * 0.86), (0, L), (-W / 2, L * 0.86) }, T, steel()));
                        var ful = new THREE.Mesh(new THREE.BoxGeometry(W * 0.18, L * 0.7, T * 2.6), lit ? (THREE.Material)edge(glow) : steel("#8c96a8"));
                        ful.position.y = L * 0.42; g.add(ful);
                        break;
                    }
                case "sabre":
                    {
                        // slim single-edge blade with a gentle curve and a pale temper line
                        var pts = new List<(double x, double y)>();
                        const int N = 12;
                        for (int i = 0; i <= N; i++) { double t = (double)i / N; pts.Add((-W * 0.35 + Math.sin(t * 1.3) * W * 0.55, t * L)); }
                        for (int i = N; i >= 0; i--) { double t = (double)i / N; double ww = W * 0.62 * (1 - Math.pow(t, 4)); pts.Add((-W * 0.35 + Math.sin(t * 1.3) * W * 0.55 + ww, t * L * (t > 0.95 ? 0.985 : 1))); }
                        g.add(bladeShape(pts, T * 0.7, steel("#e8edf5")));
                        var line = new THREE.Mesh(new THREE.BoxGeometry(W * 0.06, L * 0.85, T * 2.2), edge(lit ? glow : "#bfe6ff"));
                        line.position.set(W * 0.12, L * 0.43, 0); line.rotation.z = -0.08; g.add(line);
                        break;
                    }
                case "buster":
                    {
                        // huge slab: twice as wide, squared tip, bolts and a glowing core slot
                        double BW = W * 2.1;
                        g.add(bladeShape(new List<(double x, double y)> { (-BW / 2, 0), (BW / 2, 0), (BW / 2, L * 0.9), (BW * 0.15, L), (-BW / 2, L * 0.94) }, T * 1.8, steel("#aeb6c4")));
                        var slot = new THREE.Mesh(new THREE.BoxGeometry(BW * 0.16, L * 0.55, T * 4.5), edge(lit ? glow : "#4ab3ff"));
                        slot.position.y = L * 0.4; g.add(slot);
                        foreach (var y in new[] { 0.12, 0.75 }) foreach (var x in new[] { -0.3, 0.3 })
                            {
                                var b = new THREE.Mesh(new THREE.CylinderGeometry(BW * 0.06, BW * 0.06, T * 4.5, 8), steel("#5a6170"));
                                b.rotation.x = Math.PI / 2; b.position.set(x * BW, y * L, 0); g.add(b);
                            }
                        break;
                    }
                case "flame":
                    {
                        // jagged flame-shaped edges, glowing ember core
                        var pts = new List<(double x, double y)> { (-W * 0.45, 0) };
                        for (int i = 1; i <= 6; i++) pts.Add((-W * (0.45 + (i % 2 != 0 ? 0.22 : 0)) * (1 - i / 8.0), (i / 7.0) * L));
                        pts.Add((0, L * 1.04));
                        for (int i = 6; i >= 1; i--) pts.Add((W * (0.45 + (i % 2 != 0 ? 0 : 0.22)) * (1 - i / 8.0), (i / 7.0) * L + L * 0.04));
                        pts.Add((W * 0.45, 0));
                        g.add(bladeShape(pts, T, new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#3a1d14", metalness = 0.7, roughness = 0.35, emissive = "#ff4a00", emissiveIntensity = 0.5 })));
                        var core = new THREE.Mesh(new THREE.BoxGeometry(W * 0.16, L * 0.86, T * 2.6), edge(lit ? glow : "#ff6a00"));
                        core.position.y = L * 0.45; g.add(core);
                        break;
                    }
                case "war":
                    {
                        // dark blade with a serrated back and a red edge
                        var pts = new List<(double x, double y)> { (-W * 0.5, 0) };
                        for (int i = 1; i <= 8; i++) pts.Add((-W * (i % 2 != 0 ? 0.62 : 0.5), (i / 9.0) * L * 0.9));
                        pts.Add((0, L)); pts.Add((W * 0.5, L * 0.82)); pts.Add((W * 0.5, 0));
                        g.add(bladeShape(pts, T, steel("#2b2f38")));
                        var red = new THREE.Mesh(new THREE.BoxGeometry(W * 0.08, L * 0.8, T * 2.4), edge(lit ? glow : "#ff2a3a"));
                        red.position.set(W * 0.44, L * 0.41, 0); g.add(red);
                        break;
                    }
                case "rune":
                    {
                        // floating crystal shards over a thin glowing spine
                        var c = lit ? glow : "#7fd3ff";
                        var spine = new THREE.Mesh(new THREE.BoxGeometry(W * 0.12, L * 0.95, T * 1.6), edge(c));
                        spine.position.y = L * 0.47; g.add(spine);
                        var crystal = new THREE.MeshPhysicalMaterial(new THREE.MaterialParameters { color = c, roughness = 0.05, metalness = 0.1, transmission = 0.4, transparent = true, opacity = 0.85, emissive = c, emissiveIntensity = 0.35 });
                        const int n = 5;
                        for (int i = 0; i < n; i++)
                        {
                            double h = (L / n) * 0.9;
                            var shard = new THREE.Mesh(new THREE.OctahedronGeometry(1, 0), crystal);
                            shard.scale.set(W * 0.55 * (1 - i * 0.12), h * 0.55, T * 2.5);
                            shard.position.y = (i + 0.5) * (L / n);
                            shard.userData["float"] = (double)i;
                            shard.castShadow = true;
                            g.add(shard);
                        }
                        break;
                    }
            }
            return g;
        }

        /** Little idle motion for blades that have it (floating rune shards). */
        public static void animateBlade(THREE.Object3D g, double t)
        {
            // PORT: the parameter is an Object3D (TS: THREE.Group) so main can pass `blade.children[0]` without a cast.
            foreach (var c in g.children)
            {
                object f;
                if (!c.userData.TryGetValue("float", out f)) continue;
                var i = (double)f;
                c.position.x = Math.sin(t * 2 + i) * 0.012;
                c.rotation.y = t * 1.5 + i;
            }
        }
    }
}
