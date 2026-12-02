// Port of src/anime.ts
// Anime-style villagers for Embervale (shared builder with the Brain station's
// agents): textured hair, big eyes, layered outfits. Colors are set per villager.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Embervale
{
    // export type Pose = "idle" | "walk" | "computer" | "interact" | "lab" | "wave";   (a plain string here)

    public class Chibi
    {
        public THREE.Group group;
        public THREE.Group body;
        public THREE.Group head;
        public List<THREE.Group> legs;
        public List<THREE.Group> arms;
        public List<THREE.Group> forearms;
        public THREE.MeshStandardMaterial accentMat;
        /** animate one frame */
        public Action<string, double, double, double> animate; // (pose, t, dt, phase)
    }

    /** outfit colors (fantasy villagers) */
    public class LookColors { public int? cloth; public int? cloth2; public int? top; public int? skin; }

    public class Look
    {
        /** outfit colors (fantasy villagers) */
        public LookColors colors;
        public string hair;   // one of HAIRSTYLES
        public string outfit; // one of OUTFITS
        public string extra;  // one of EXTRAS
        public int accent;    // hex colour, like 0xff3a4a
        public int hairColor; // hex colour
    }

    /** What animeVillager returns: TS `Model & { tick: (dt, moving, t) => void }`. */
    public class AnimeModel : Model
    {
        public Action<double, bool, double> tick; // (dt, moving, t)
    }

    public static partial class Anime
    {
        static readonly int[] HAIR = { 0x16141f, 0xdcd8ea, 0x232f78, 0x5a1d2e, 0x3a1f5c, 0xc9a27a, 0x0f3b3a, 0xe2a0c4 };
        static readonly int[] ACCENT = { 0x3ff0ff, 0xff3fb4, 0x9b6bff, 0x4ade80, 0xffb020, 0xf87171, 0x38bdf8, 0xe2ff3f };

        public static readonly string[] HAIRSTYLES = { "spiky", "long", "ponytail", "beanie", "hood", "buns", "swept" };
        public static readonly string[] OUTFITS = { "hoodie", "coat", "vest", "jacket" };
        public static readonly string[] EXTRAS = { "none", "headphones", "visor", "mask", "scarf", "glasses", "goggles" };

        /** A look for crew member number `slot` (different for every slot). */
        public static Look lookFor(string name, int slot)
        {
            uint h = hashName(name);
            int i = slot >= 0 ? slot : (int)(h % 97);
            return new Look
            {
                hair = HAIRSTYLES[i % HAIRSTYLES.Length],
                outfit = OUTFITS[(i * 3 + 1) % OUTFITS.Length],
                extra = EXTRAS[(i * 2 + (i > 4 ? 1 : 0)) % EXTRAS.Length],
                accent = ACCENT[(i * 3) % ACCENT.Length],
                hairColor = HAIR[(i * 5 + 1) % HAIR.Length],
            };
        }

        public static uint hashName(string name)
        {
            uint h = 7;
            // `for (const c of name)` walks code points and charCodeAt(0) reads the first UTF-16 unit of each one:
            // so the second half of a surrogate pair is skipped.
            for (int n = 0; n < name.Length; n++)
            {
                char c = name[n];
                h = unchecked(h * 31 + c);
                if (char.IsHighSurrogate(c) && n + 1 < name.Length && char.IsLowSurrogate(name[n + 1])) n++;
            }
            return h;
        }

        public static Chibi makeChibi(string name, Look look = null)
        {
            if (look == null) look = lookFor(name, -1);
            uint h = hashName(name);
            int accent = look.accent;
            int hairCol = look.hairColor;
            Func<double> rnd = mulberry(h);

            var cloth = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = look.colors?.cloth ?? 0x17151f, roughness = 0.8, metalness = 0.05 });
            var cloth2 = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = look.colors?.cloth2 ?? 0x24212f, roughness = 0.85 });
            var skin = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = look.colors?.skin ?? 0xf1d3c4, roughness = 0.7 });
            // textured hair: strands, darker roots, lighter tips and an anime shine band
            var hairTex = hairTextures(hairCol);
            var hairMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { map = hairTex.map, bumpMap = hairTex.bump, bumpScale = 1.2, roughness = 0.62, metalness = 0, envMapIntensity = 0.5 });
            var hairCapMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { map = hairTex.capMap, bumpMap = hairTex.capBump, bumpScale = 1.2, roughness = 0.62, metalness = 0, envMapIntensity = 0.5 });
            var accentMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = accent, emissive = accent, emissiveIntensity = 0.9, roughness = 0.4 });
            var sole = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0xe9e7f2, roughness = 0.6 });
            // top layer: dark hoodie/coat, light jacket, or a light shirt under a vest
            THREE.MeshStandardMaterial top = look.outfit == "jacket" || look.outfit == "vest"
                ? new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = look.colors?.top ?? (look.outfit == "jacket" ? 0xe6e3f0 : 0xb9b5cc), roughness = 0.75 })
                : look.colors?.top != null ? new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = look.colors.top.Value, roughness = 0.8 }) : cloth;

            THREE.Mesh mesh(THREE.BufferGeometry g, THREE.Material m, double x = 0, double y = 0, double z = 0)
            {
                var o = new THREE.Mesh(g, m);
                o.position.set(x, y, z);
                o.castShadow = true;
                return o;
            }

            var group = new THREE.Group();
            var body = new THREE.Group();
            group.add(body);

            // ---- legs: baggy cargo pants + chunky sneakers ----
            List<THREE.Group> legs = new[] { -1, 1 }.Select((s) =>
            {
                var hip = new THREE.Group();
                hip.position.set(s * 0.13, 0.62, 0);
                var pant = mesh(new THREE.CylinderGeometry(0.11, 0.13, 0.44, 12), cloth, 0, -0.22, 0);
                hip.add(pant);
                hip.add(mesh(new THREE.BoxGeometry(0.07, 0.12, 0.05), cloth2, s * 0.12, -0.2, 0.02)); // cargo pocket
                var cuff = mesh(new THREE.CylinderGeometry(0.135, 0.135, 0.05, 12), cloth2, 0, -0.43, 0);
                hip.add(cuff);
                var shoe = new THREE.Group();
                shoe.position.set(0, -0.53, 0.03);
                shoe.add(mesh(new THREE.BoxGeometry(0.2, 0.1, 0.3), cloth2, 0, 0.02, 0));
                shoe.add(mesh(new THREE.BoxGeometry(0.21, 0.05, 0.32), sole, 0, -0.05, 0.005));
                shoe.add(mesh(new THREE.BoxGeometry(0.215, 0.02, 0.325), accentMat, 0, -0.02, 0.005));
                hip.add(shoe);
                body.add(hip);
                return hip;
            }).ToList();

            // ---- torso: hoodie ----
            var torso = mesh(new THREE.CapsuleGeometry(0.22, 0.3, 6, 16), top, 0, 0.86, 0);
            torso.scale.set(1.1, 1, 0.85);
            body.add(torso);
            // hem + zip + glowing panels
            body.add(mesh(new THREE.CylinderGeometry(0.245, 0.25, 0.07, 16), cloth2, 0, 0.64, 0));
            body.add(mesh(new THREE.BoxGeometry(0.06, 0.05, 0.03), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0x9aa3b8, metalness = 1, roughness = 0.3 }), 0, 0.64, 0.24)); // belt buckle
            body.add(mesh(new THREE.BoxGeometry(0.025, 0.36, 0.02), accentMat, 0, 0.86, 0.19));
            foreach (var s in new[] { -1, 1 })
            {
                body.add(mesh(new THREE.BoxGeometry(0.09, 0.03, 0.02), accentMat, s * 0.1, 0.98, 0.18));
                body.add(mesh(new THREE.BoxGeometry(0.03, 0.12, 0.02), accentMat, s * 0.17, 0.78, 0.15));
            }
            // hood bunched behind the neck (accent lining)
            var hood = mesh(new THREE.TorusGeometry(0.2, 0.09, 8, 20, Math.PI * 1.3), cloth2, 0, 1.13, -0.06);
            hood.rotation.set(Math.PI / 2 + 0.25, 0, Math.PI / 2 + 0.6);
            body.add(hood);
            var hoodBack = mesh(new THREE.SphereGeometry(0.2, 16, 12), cloth2, 0, 1.12, -0.2);
            hoodBack.scale.set(1.25, 0.75, 0.7);
            body.add(hoodBack);
            var hoodRim = mesh(new THREE.TorusGeometry(0.19, 0.025, 6, 24, Math.PI), accentMat, 0, 1.2, -0.2);
            hoodRim.rotation.set(-0.5, 0, 0);
            body.add(hoodRim);
            var lining = mesh(new THREE.TorusGeometry(0.2, 0.035, 6, 20, Math.PI * 1.1), accentMat, 0, 1.16, -0.06);
            lining.rotation.copy(hood.rotation);
            body.add(lining);
            if (look.outfit == "coat")
            {
                // long open coat: skirt down to the knees + tall collar
                var skirt = mesh(new THREE.CylinderGeometry(0.255, 0.33, 0.42, 20, 1, true, Math.PI * 0.62, Math.PI * 1.76), cloth2, 0, 0.45, 0);
                skirt.material.side = THREE.DoubleSide;
                body.add(skirt);
                body.add(mesh(new THREE.BoxGeometry(0.02, 0.4, 0.02), accentMat, 0.08, 0.45, 0.27));
                body.add(mesh(new THREE.BoxGeometry(0.02, 0.4, 0.02), accentMat, -0.08, 0.45, 0.27));
            }
            else if (look.outfit == "vest")
            {
                foreach (var s in new[] { -1, 1 })
                {
                    var panel = mesh(new THREE.BoxGeometry(0.17, 0.42, 0.06), cloth, s * 0.12, 0.86, 0.15);
                    body.add(panel);
                    body.add(mesh(new THREE.BoxGeometry(0.1, 0.06, 0.02), accentMat, s * 0.12, 0.78, 0.19));
                }
            }
            else if (look.outfit == "jacket")
            {
                body.add(mesh(new THREE.BoxGeometry(0.42, 0.06, 0.4), accentMat, 0, 0.98, 0)); // chest band
            }

            // ---- arms (shoulder -> elbow) with sleeves and hands ----
            var arms = new List<THREE.Group>();
            var forearms = new List<THREE.Group>();
            foreach (var s in new[] { -1, 1 })
            {
                var sh = new THREE.Group();
                sh.position.set(s * 0.3, 1.02, 0);
                sh.add(mesh(new THREE.CapsuleGeometry(0.085, 0.16, 4, 10), top, 0, -0.12, 0));
                sh.add(mesh(new THREE.BoxGeometry(0.03, 0.16, 0.09), accentMat, s * 0.085, -0.1, 0)); // sleeve stripe
                var el = new THREE.Group();
                el.position.set(0, -0.26, 0);
                el.add(mesh(new THREE.CapsuleGeometry(0.07, 0.14, 4, 10), top, 0, -0.1, 0));
                el.add(mesh(new THREE.CylinderGeometry(0.078, 0.078, 0.035, 10), accentMat, 0, -0.19, 0)); // glowing cuff
                el.add(mesh(new THREE.SphereGeometry(0.06, 10, 8), skin, 0, -0.25, 0));
                sh.add(el);
                sh.rotation.z = s * 0.12;
                body.add(sh);
                arms.Add(sh);
                forearms.Add(el);
            }

            // ---- head: big chibi head, shadowed eyes, spiky hair ----
            var head = new THREE.Group();
            head.position.y = 1.5;
            body.add(head);
            // anime face: rounded skull, narrower jaw and a soft pointed chin (not a ball)
            var face = mesh(faceGeometry(0.3), skin);
            head.add(face);
            head.add(mesh(new THREE.CylinderGeometry(0.075, 0.085, 0.14, 12), skin, 0, -0.3, -0.02)); // neck
            var lineMat = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = 0x1a1220 });
            var white = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = 0xfbf8ff });
            var irisMat = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = accent });
            var irisDark = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color(accent).multiplyScalar(0.45) });
            var browMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = new THREE.Color(hairCol).multiplyScalar(0.8), roughness = 0.7 });
            foreach (var s in new[] { -1, 1 })
            {
                var eye = new THREE.Group();
                eye.position.set(s * 0.108, -0.045, 0.262);
                eye.rotation.y = s * 0.32;
                head.add(eye);
                // white of the eye, a big colored iris with a darker ring, pupil and two highlights
                var sclera = new THREE.Mesh(new THREE.CircleGeometry(0.052, 24), white);
                sclera.scale.set(0.95, 1.12, 1); eye.add(sclera);
                var ring = new THREE.Mesh(new THREE.CircleGeometry(0.04, 24), irisDark);
                ring.scale.set(0.85, 1.1, 1); ring.position.set(s * -0.004, -0.004, 0.001); eye.add(ring);
                var iris = new THREE.Mesh(new THREE.CircleGeometry(0.033, 24), irisMat);
                iris.scale.set(0.85, 1.1, 1); iris.position.set(s * -0.004, -0.008, 0.002); eye.add(iris);
                var pupil = new THREE.Mesh(new THREE.CircleGeometry(0.014, 16), lineMat);
                pupil.scale.set(0.8, 1.2, 1); pupil.position.set(s * -0.004, -0.004, 0.003); eye.add(pupil);
                var hl1 = new THREE.Mesh(new THREE.CircleGeometry(0.011, 12), white); hl1.position.set(s * 0.01, 0.016, 0.004); eye.add(hl1);
                var hl2 = new THREE.Mesh(new THREE.CircleGeometry(0.005, 10), white); hl2.position.set(s * -0.014, -0.02, 0.004); eye.add(hl2);
                // thick upper lash line with a little flick at the outer corner
                var lash = new THREE.Mesh(new THREE.TorusGeometry(0.05, 0.007, 4, 18, Math.PI * 0.9), lineMat);
                lash.scale.set(1, 1.15, 1); lash.rotation.z = Math.PI * 0.05; lash.position.set(0, 0.003, 0.004); eye.add(lash);
                var flick = new THREE.Mesh(new THREE.BoxGeometry(0.03, 0.008, 0.004), lineMat);
                flick.position.set(s * 0.05, 0.04, 0.004); flick.rotation.z = s * 0.5; eye.add(flick);
                // eyebrow
                var brow = mesh(new THREE.TorusGeometry(0.045, 0.006, 4, 12, Math.PI * 0.6), browMat, s * 0.11, 0.06, 0.262);
                brow.rotation.set(0, s * 0.32, Math.PI * 0.2);
                head.add(brow);
                // ear
                var ear = mesh(new THREE.SphereGeometry(0.045, 10, 8), skin, s * 0.285, -0.06, 0.0);
                ear.scale.set(0.5, 1, 0.8); head.add(ear);
            }
            // small nose and mouth
            var nose = mesh(new THREE.ConeGeometry(0.014, 0.035, 6), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0xe8b8a6, roughness = 0.7 }), 0, -0.105, 0.288);
            nose.rotation.x = Math.PI / 2 + 0.35; head.add(nose);
            var mouth = new THREE.Mesh(new THREE.TorusGeometry(0.024, 0.005, 4, 12, Math.PI * 0.7), new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = 0x8a3a4a }));
            mouth.position.set(0, -0.155, 0.262); mouth.rotation.set(-0.25, 0, Math.PI + Math.PI * 0.15); head.add(mouth);
            foreach (var s in new[] { -1, 1 })
            { // soft blush
                var blush = new THREE.Mesh(new THREE.CircleGeometry(0.03, 12), new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = 0xff8fa8, transparent = true, opacity = 0.28 }));
                blush.position.set(s * 0.14, -0.11, 0.235); blush.rotation.y = s * 0.55; blush.scale.set(1.3, 0.7, 1); head.add(blush);
            }
            /** A curved, tapering lock of hair from p0 (root) through p1 to p2 (tip). */
            THREE.Mesh addLock(THREE.Vector3 p0, THREE.Vector3 p1, THREE.Vector3 p2, double w)
            {
                var m = mesh(lockGeometry(p0, p1, p2, w, 0.5), hairMat);
                head.add(m);
                return m;
            }
            THREE.Vector3 V(double x, double y, double z) { return new THREE.Vector3(x, y, z); }
            void addSpike(THREE.Vector3 dir, double len, double r, double from = 0.27)
            {
                dir.normalize();
                var root = dir.clone().multiplyScalar(from).add(V(0, 0.04, -0.04));
                var mid = root.clone().addScaledVector(dir, len * 0.55).add(V(0, -len * 0.05, 0));
                var tip = root.clone().addScaledVector(dir, len).add(V(0, -len * 0.28, -len * 0.08));
                addLock(root, mid, tip, r * 1.25);
            }
            void addCap()
            {
                var cap = mesh(new THREE.SphereGeometry(0.335, 32, 18, 0, Math.PI * 2, 0, Math.PI * 0.5), hairCapMat, 0, 0.02, -0.03);
                cap.rotation.x = -0.42;
                cap.scale.set(1.06, 1.12, 1.08);
                head.add(cap);
            }
            void addBack()
            {
                var back = mesh(new THREE.SphereGeometry(0.325, 28, 16), hairCapMat, 0, -0.04, -0.09);
                back.scale.set(1.04, 1, 0.95);
                head.add(back);
            }
            void addFringe(double len = 0.2, int n = 8, double sweep = 0)
            {
                for (int i = 0; i < n; i++)
                {
                    double x = -0.25 + i * (0.5 / (n - 1)) + (rnd() - 0.5) * 0.02;
                    double l = len + rnd() * 0.08;
                    double zf = 0.25 - Math.abs(x) * 0.35;
                    addLock(V(x * 0.8, 0.27 - Math.abs(x) * 0.25, zf - 0.04), V(x * 1.05 + sweep * 0.05, 0.2 - Math.abs(x) * 0.2, zf + 0.1), V(x * 1.15 + sweep * 0.12 + (rnd() - 0.5) * 0.03, 0.2 - l - Math.abs(x) * 0.15, zf + 0.07), 0.075);
                }
            }
            void addSideLocks(double len = 0.28)
            {
                foreach (var s in new[] { -1, 1 })
                {
                    for (int k = 0; k < 2; k++)
                    {
                        double l = len - k * 0.05;
                        addLock(V(s * (0.26 - k * 0.02), 0.12, 0.07 - k * 0.11), V(s * (0.34 - k * 0.02), -0.02, 0.09 - k * 0.11), V(s * (0.31 - k * 0.03), 0.02 - l, 0.07 - k * 0.12), 0.075);
                    }
                }
            }
            void crown(int n, double len)
            {
                for (int i = 0; i < n; i++)
                {
                    double a = Math.PI * 0.22 + ((double)i / n) * Math.PI * 1.56 + (rnd() - 0.5) * 0.25; // skip the face side
                    double up = -0.35 + rnd() * 0.9;
                    addSpike(new THREE.Vector3(Math.sin(a) * Math.cos(up) * 0.85, Math.sin(up) + 0.05, Math.cos(a) * Math.cos(up) - 0.15), len + rnd() * 0.14, 0.11 + rnd() * 0.04, 0.22);
                }
            }

            switch (look.hair)
            {
                case "spiky":
                    addCap(); addBack(); crown(34, 0.2); addFringe(); addSideLocks();
                    for (int i = 0; i < 6; i++) { double a = rnd() * Math.PI * 2; addSpike(new THREE.Vector3(Math.cos(a) * 0.45, 1, Math.sin(a) * 0.45 - 0.35), 0.2 + rnd() * 0.1, 0.1, 0.22); }
                    break;
                case "long":
                    {
                        addCap(); addBack(); addFringe(0.1, 9); addSideLocks(0.42);
                        // flowing locks down the back
                        for (int i = 0; i < 11; i++)
                        {
                            double a = Math.PI * 0.12 + (i / 10.0) * Math.PI * 0.76; // around the back (z < 0)
                            double x = Math.cos(a) * 0.3, z = Math.sin(a) * -0.3 - 0.05;
                            addLock(V(x * 0.9, 0.05, z * 0.9), V(x * 1.25, -0.25, z * 1.2 - 0.04), V(x * 1.15 + (rnd() - 0.5) * 0.05, -0.72 - rnd() * 0.12, z * 1.05 - 0.08), 0.1);
                        }
                        break;
                    }
                case "ponytail":
                    {
                        addCap(); addBack(); addFringe(0.18, 8, 0.15); addSideLocks(0.22);
                        var tie = mesh(new THREE.TorusGeometry(0.06, 0.025, 6, 16), accentMat, 0, 0.12, -0.33); tie.rotation.x = 0.4; head.add(tie);
                        for (int k = 0; k < 4; k++)
                        {
                            double ox = (k - 1.5) * 0.035;
                            addLock(V(ox, 0.13, -0.33), V(ox * 2, 0.02, -0.52), V(ox * 3 + (rnd() - 0.5) * 0.04, -0.55 - rnd() * 0.08, -0.5), 0.075);
                        }
                        break;
                    }
                case "beanie":
                    {
                        addBack(); addFringe(0.2, 7); addSideLocks(0.2);
                        var beanieMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0x1d1a2b, roughness = 0.95 });
                        var cap = mesh(new THREE.SphereGeometry(0.35, 24, 14, 0, Math.PI * 2, 0, Math.PI * 0.48), beanieMat, 0, 0.06, -0.02);
                        cap.rotation.x = -0.25; cap.scale.set(1.04, 1.1, 1.06); head.add(cap);
                        var brim = mesh(new THREE.TorusGeometry(0.34, 0.045, 8, 32), accentMat, 0, 0.1, 0.0); brim.rotation.x = Math.PI / 2 - 0.25; head.add(brim);
                        var pom = mesh(new THREE.SphereGeometry(0.07, 10, 8), accentMat, 0, 0.45, -0.1); head.add(pom);
                        break;
                    }
                case "hood":
                    {
                        addFringe(0.22, 8); addSideLocks(0.24);
                        var hoodMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0x24212f, roughness = 0.85, side = THREE.DoubleSide });
                        var up = mesh(new THREE.SphereGeometry(0.4, 24, 16, Math.PI / 2 + 0.95, Math.PI * 2 - 1.9), hoodMat, 0, 0.01, -0.03);
                        up.scale.set(1.04, 1.08, 1.05); head.add(up);
                        var rim = mesh(new THREE.TorusGeometry(0.33, 0.025, 6, 32, Math.PI * 1.1), accentMat, 0, 0.0, 0.2);
                        rim.rotation.set(0, 0, -Math.PI * 0.05); head.add(rim);
                        break;
                    }
                case "buns":
                    addCap(); addBack(); addFringe(0.18, 8); addSideLocks(0.3);
                    foreach (var sx in new[] { -1, 1 })
                    {
                        head.add(mesh(new THREE.SphereGeometry(0.12, 14, 10), hairMat, sx * 0.24, 0.3, -0.06));
                        var band = mesh(new THREE.TorusGeometry(0.09, 0.02, 6, 16), accentMat, sx * 0.2, 0.25, -0.06); band.rotation.set(0.3, 0, sx * 0.9); head.add(band);
                    }
                    break;
                case "swept":
                    addCap(); addBack(); crown(14, 0.16); addFringe(0.26, 7, -0.6); addSideLocks(0.18);
                    break;
            }

            // accessories
            if (look.extra == "headphones")
            {
                var band = mesh(new THREE.TorusGeometry(0.37, 0.03, 8, 32, Math.PI), cloth2, 0, 0.02, -0.02); band.rotation.z = 0; head.add(band);
                foreach (var sx in new[] { -1, 1 })
                {
                    var cup = mesh(new THREE.CylinderGeometry(0.1, 0.1, 0.08, 16), cloth2, sx * 0.36, -0.02, -0.02); cup.rotation.z = Math.PI / 2; head.add(cup);
                    var ring = mesh(new THREE.TorusGeometry(0.075, 0.018, 6, 20), accentMat, sx * 0.405, -0.02, -0.02); ring.rotation.y = Math.PI / 2; head.add(ring);
                }
            }
            else if (look.extra == "visor")
            {
                var visor = mesh(new THREE.CylinderGeometry(0.32, 0.32, 0.09, 24, 1, true, -0.95, 1.9), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = accent, emissive = accent, emissiveIntensity = 0.6, transparent = true, opacity = 0.55, side = THREE.DoubleSide }), 0, -0.05, 0);
                head.add(visor);
            }
            else if (look.extra == "mask")
            {
                // techwear face mask over the mouth
                var mask = mesh(new THREE.CylinderGeometry(0.3, 0.25, 0.17, 24, 1, true, -1.05, 2.1), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0x111018, roughness = 0.7, side = THREE.DoubleSide }), 0, -0.19, 0.005);
                head.add(mask);
                head.add(mesh(new THREE.BoxGeometry(0.1, 0.015, 0.02), accentMat, 0, -0.19, 0.29));
            }
            if (look.extra == "glasses")
            {
                var frame = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0x2a2a35, metalness = 0.6, roughness = 0.3 });
                foreach (var sx in new[] { -1, 1 })
                {
                    var rim = mesh(new THREE.TorusGeometry(0.058, 0.007, 6, 20), frame, sx * 0.108, -0.045, 0.285);
                    rim.rotation.y = sx * 0.32; head.add(rim);
                }
                head.add(mesh(new THREE.BoxGeometry(0.05, 0.008, 0.008), frame, 0, -0.035, 0.298));
            }
            else if (look.extra == "goggles")
            {
                var strap = mesh(new THREE.TorusGeometry(0.335, 0.025, 6, 32), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0x2b2520, roughness = 0.8 }), 0, 0.17, -0.02);
                strap.rotation.x = Math.PI / 2 - 0.35; head.add(strap);
                foreach (var sx in new[] { -1, 1 })
                {
                    var g = mesh(new THREE.CylinderGeometry(0.07, 0.07, 0.06, 18), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0x6b5a3a, metalness = 0.7, roughness = 0.3 }), sx * 0.11, 0.22, 0.21);
                    g.rotation.x = Math.PI / 2 - 0.6; head.add(g);
                    var lens = mesh(new THREE.CircleGeometry(0.058, 18), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = accent, emissive = accent, emissiveIntensity = 0.5, metalness = 0.2, roughness = 0.1 }), sx * 0.11, 0.24, 0.245);
                    lens.rotation.x = -0.6; head.add(lens);
                }
            }
            if (look.extra == "scarf")
            {
                var scarf = mesh(new THREE.TorusGeometry(0.16, 0.06, 8, 20), accentMat, 0, 1.2, 0); scarf.rotation.x = Math.PI / 2; body.add(scarf);
                var tail = mesh(new THREE.BoxGeometry(0.08, 0.3, 0.04), accentMat, 0.1, 1.02, 0.2); tail.rotation.z = 0.15; body.add(tail);
            }

            head.scale.setScalar(1.2);

            // ---- animation ----
            void lerp(THREE.Object3D o, double x, double k) { o.rotation.x += (x - o.rotation.x) * k; }
            void animate(string pose, double t, double dt, double phase)
            {
                double k = Math.min(1, dt * 10);
                THREE.Group lA = arms[0], rA = arms[1], lF = forearms[0], rF = forearms[1], lL = legs[0], rL = legs[1];
                body.position.y = 0;
                head.rotation.y *= 0.9;
                if (pose == "walk")
                {
                    double s = Math.sin(t * 9 + phase);
                    lL.rotation.x = s * 0.7; rL.rotation.x = -s * 0.7;
                    lA.rotation.x = -s * 0.6; rA.rotation.x = s * 0.6;
                    lerp(lF, -0.3, k); lerp(rF, -0.3, k);
                    body.position.y = Math.abs(Math.cos(t * 9 + phase)) * 0.05;
                    lerp(head, 0, k);
                    return;
                }
                lL.rotation.x *= 0.8; rL.rotation.x *= 0.8;
                double breathe = Math.sin(t * 2 + phase) * 0.015;
                body.position.y = breathe;
                if (pose == "computer")
                {
                    // both hands forward on the keyboard, little typing taps
                    lerp(lA, -0.75, k); lerp(rA, -0.75, k);
                    lF.rotation.x = -0.85 + Math.max(0, Math.sin(t * 16 + phase)) * 0.18;
                    rF.rotation.x = -0.85 + Math.max(0, Math.sin(t * 16 + phase + 2)) * 0.18;
                    lerp(head, 0.18, k);
                }
                else if (pose == "interact")
                {
                    // reach out and swipe a holo panel
                    lerp(lA, -0.1, k); lerp(lF, -0.2, k);
                    rA.rotation.x = -1.35 + Math.sin(t * 2.2 + phase) * 0.15;
                    rA.rotation.y = Math.sin(t * 1.4 + phase) * 0.35;
                    lerp(rF, -0.35, k);
                    lerp(head, -0.05, k);
                }
                else if (pose == "lab")
                {
                    // careful two-hand work at the bench
                    lA.rotation.x = -0.9 + Math.sin(t * 3 + phase) * 0.12;
                    rA.rotation.x = -1.0 + Math.sin(t * 3.7 + phase + 1) * 0.15;
                    lerp(lF, -0.9, k); lerp(rF, -0.7, k);
                    lerp(head, 0.28, k);
                    head.rotation.y = Math.sin(t * 0.8 + phase) * 0.15;
                }
                else if (pose == "wave")
                {
                    lerp(lA, 0, k); lerp(lF, -0.1, k);
                    rA.rotation.x = -2.7;
                    rF.rotation.x = -0.4 + Math.sin(t * 6 + phase) * 0.35;
                    lerp(head, -0.08, k);
                }
                else
                {
                    // idle: relaxed, hands near pockets, looking around
                    lerp(lA, 0.05, k * 0.5); lerp(rA, 0.05, k * 0.5);
                    lerp(lF, -0.15, k * 0.5); lerp(rF, -0.15, k * 0.5);
                    lerp(head, 0, k);
                    head.rotation.y = Math.sin(t * 0.5 + phase) * 0.35;
                }
                rA.rotation.y *= pose == "interact" ? 1 : 0.9;
                accentMat.emissiveIntensity = pose == "idle" ? 0.6 : 0.9 + Math.sin(t * 4 + phase) * 0.25;
            }

            group.traverse((o) => { o.castShadow = o.isMesh; });
            return new Chibi { group = group, body = body, head = head, legs = legs, arms = arms, forearms = forearms, accentMat = accentMat, animate = animate };
        }

        /** Which animation a status uses. */
        public static string poseFor(string status)
        {
            switch (status)
            {
                case "coding": case "writing": case "accounting": case "publishing": return "computer";
                case "researching": case "browsing": case "remembering": case "thinking": return "interact";
                case "designing": case "testing": return "lab";
                case "waiting": return "wave";
                default: return "idle";
            }
        }

        static Func<double> mulberry(uint seed)
        {
            int a = unchecked((int)(seed != 0 ? seed : 1u));
            return () =>
            {
                unchecked
                {
                    a |= 0; a = (a + 0x6d2b79f5) | 0;
                    int t = Math.imul(a ^ (int)((uint)a >> 15), 1 | a);
                    t = (t + Math.imul(t ^ (int)((uint)t >> 7), 61 | t)) ^ t;
                    return ((uint)(t ^ (int)((uint)t >> 14))) / 4294967296.0;
                }
            };
        }

        class HairTex { public THREE.CanvasTexture map, bump, capMap, capBump; }

        /** Hair textures drawn in code: strands, root-to-tip shading and a shine band. */
        static HairTex hairTextures(int @base)
        {
            (THREE.CanvasTexture map, THREE.CanvasTexture bump) make(int w, int h, bool vertical, double shineAt)
            {
                var c = new HTMLCanvasElement(w, h);
                var g = c.getContext("2d");
                var b = new HTMLCanvasElement(w, h);
                var bg = b.getContext("2d");
                var col = new THREE.Color(@base);
                string css(double k, double a = 1) { return $"rgba({JS.i32(Math.min(255, col.r * 255 * k))},{JS.i32(Math.min(255, col.g * 255 * k))},{JS.i32(Math.min(255, col.b * 255 * k))},{JS.str(a)})"; }
                // root (dark) to tip (light) along v
                var grad = vertical ? g.createLinearGradient(0, 0, 0, h) : g.createLinearGradient(0, h, 0, 0);
                grad.addColorStop(0, css(0.55)); grad.addColorStop(0.5, css(0.95)); grad.addColorStop(1, css(1.25));
                g.fillStyle = grad; g.fillRect(0, 0, w, h);
                bg.fillStyle = "#808080"; bg.fillRect(0, 0, w, h);
                // strands
                for (int i = 0; i < w * 1.6; i++)
                {
                    double x = Math.random() * w;
                    double k = 0.6 + Math.random() * 0.8;
                    g.strokeStyle = css(k, 0.35 + Math.random() * 0.4);
                    g.lineWidth = 0.6 + Math.random() * 1.6;
                    double wob = (Math.random() - 0.5) * 6;
                    g.beginPath(); g.moveTo(x, 0); g.bezierCurveTo(x + wob, h * 0.33, x - wob, h * 0.66, x + wob * 0.5, h); g.stroke();
                    int v = JS.i32(k * 128);
                    bg.strokeStyle = $"rgb({v},{v},{v})";
                    bg.lineWidth = g.lineWidth;
                    bg.beginPath(); bg.moveTo(x, 0); bg.bezierCurveTo(x + wob, h * 0.33, x - wob, h * 0.66, x + wob * 0.5, h); bg.stroke();
                }
                // anime shine band: a wavy light ring with sharp notches
                double y0 = h * shineAt;
                g.fillStyle = css(1.9, 0.55);
                g.beginPath();
                g.moveTo(0, y0);
                for (double x = 0; x <= w; x += w / 16.0) g.lineTo(x, y0 + (Math.sin(x * 0.2) * 3) + ((x / (w / 16.0)) % 2 != 0 ? 9 : -2));
                for (double x = w; x >= 0; x -= w / 16.0) g.lineTo(x, y0 + 14 + ((x / (w / 16.0)) % 2 != 0 ? 2 : 16));
                g.closePath(); g.fill();
                THREE.CanvasTexture tex(HTMLCanvasElement cv, bool srgb)
                {
                    var t = new THREE.CanvasTexture(cv);
                    if (srgb) t.colorSpace = THREE.SRGBColorSpace;
                    t.wrapS = THREE.RepeatWrapping;
                    t.anisotropy = 4;
                    return t;
                }
                return (tex(c, true), tex(b, false));
            }
            // locks: root at v=0. caps (spheres): v runs top -> bottom, shine near the crown
            var @lock = make(128, 256, false, 0.35);
            var cap = make(512, 256, true, 0.3);
            cap.map.repeat.set(3, 1); cap.bump.repeat.set(3, 1);
            return new HairTex { map = @lock.map, bump = @lock.bump, capMap = cap.map, capBump = cap.bump };
        }

        /** A tapering tube along a curve, flattened so it lies on the head like a lock of hair. */
        static THREE.BufferGeometry lockGeometry(THREE.Vector3 p0, THREE.Vector3 p1, THREE.Vector3 p2, double width, double flat)
        {
            var curve = new THREE.QuadraticBezierCurve3(p0, p1, p2);
            int segs = 10, ring = 8;
            var pos = new List<double>(); var uv = new List<double>(); var idx = new List<int>();
            var center = new THREE.Vector3(0, 0, -0.03);
            for (int i = 0; i <= segs; i++)
            {
                double t = (double)i / segs;
                var p = curve.getPoint(t);
                var tan = curve.getTangent(t).normalize();
                var radial = p.clone().sub(center).normalize();
                var side = new THREE.Vector3().crossVectors(tan, radial).normalize();
                var nrm = new THREE.Vector3().crossVectors(side, tan).normalize();
                double r = width * Math.pow(1 - t, 0.85) * (t < 0.15 ? 0.75 + t * 1.6 : 1) + 0.002;
                for (int j = 0; j <= ring; j++)
                {
                    double a = ((double)j / ring) * Math.PI * 2;
                    var q = p.clone().addScaledVector(side, Math.cos(a) * r).addScaledVector(nrm, Math.sin(a) * r * flat);
                    pos.Add(q.x); pos.Add(q.y); pos.Add(q.z);
                    uv.Add((double)j / ring); uv.Add(t);
                }
            }
            for (int i = 0; i < segs; i++)
            {
                for (int j = 0; j < ring; j++)
                {
                    int a = i * (ring + 1) + j, b = a + ring + 1;
                    idx.Add(a); idx.Add(b); idx.Add(a + 1); idx.Add(b); idx.Add(b + 1); idx.Add(a + 1);
                }
            }
            var g = new THREE.BufferGeometry();
            g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3));
            g.setAttribute("uv", new THREE.Float32BufferAttribute(uv, 2));
            g.setIndex(idx);
            g.computeVertexNormals();
            return g;
        }

        // ---------- Embervale villagers ----------
        // import type { Model } from './models';

        /** Wrap an anime character as a game Model with its own idle/walk animation. */
        public static AnimeModel animeVillager(string name, Look look, double scale = 1.25, Action<Chibi> extra = null)
        {
            var c = makeChibi(name, look);
            extra?.Invoke(c);
            c.group.scale.setScalar(scale);
            var root = new THREE.Group();
            root.add(c.group);
            var mats = new List<THREE.MeshStandardMaterial>();
            c.group.traverse((o) =>
            {
                var m = o.material as THREE.MeshStandardMaterial;
                if (m != null && !mats.Contains(m))
                {
                    m.userData["baseEmissive"] = m.emissive.clone();
                    m.userData["baseIntensity"] = m.emissiveIntensity;
                    mats.Add(m);
                }
            });
            double phase = Math.random() * 6;
            return new AnimeModel
            {
                root = root, mats = mats, parts = new Dictionary<string, THREE.Object3D>(),
                tick = (dt, moving, t) => { c.animate(moving ? "walk" : "idle", t, dt, phase); },
            };
        }

        /** A sheathed katana-style sword worn on the back. */
        public static void backSword(Chibi c, int accent)
        {
            var g = new THREE.Group();
            var sheath = new THREE.Mesh(new THREE.BoxGeometry(0.07, 1.0, 0.05), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0x1b1622, roughness = 0.5 }));
            sheath.position.y = 0.5;
            g.add(sheath);
            var band = new THREE.Mesh(new THREE.BoxGeometry(0.08, 0.04, 0.06), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = accent, emissive = accent, emissiveIntensity = 0.6 }));
            band.position.y = 0.7; g.add(band);
            var grip = new THREE.Mesh(new THREE.CylinderGeometry(0.03, 0.03, 0.28, 8), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0x3a2a1a }));
            grip.position.y = 1.15; g.add(grip);
            var guard = new THREE.Mesh(new THREE.CylinderGeometry(0.07, 0.07, 0.02, 12), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = 0xc9a35a, metalness = 0.8, roughness = 0.3 }));
            guard.position.y = 1.0; g.add(guard);
            g.position.set(0.05, 0.55, -0.22);
            g.rotation.z = 0.7;
            c.body.add(g);
        }

        /** Anime head shape: a sphere with a narrower jaw and a soft, slightly pointed chin. */
        static THREE.BufferGeometry faceGeometry(double r)
        {
            var g = new THREE.SphereGeometry(r, 32, 24);
            var p = g.attributes.position;
            for (int i = 0; i < p.count; i++)
            {
                double x = p.getX(i), y = p.getY(i), z = p.getZ(i);
                double ny = y / r;
                if (ny < 0)
                {
                    double k = -ny;
                    x *= 1 - 0.34 * Math.pow(k, 1.3);
                    z *= z > 0 ? 1 - 0.08 * k : 1 - 0.28 * k;
                    y *= 1 + 0.2 * k;
                    if (z > 0) z += 0.03 * r * Math.pow(k, 2) * (1 - Math.abs(x) / r); // chin comes forward a touch
                }
                // flatter face front, fuller back of the skull
                if (z > 0) z *= 0.93;
                p.setXYZ(i, x * 1.02, y * 1.04, z);
            }
            g.computeVertexNormals();
            return g;
        }
    }
}
