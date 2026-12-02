// Port of src/gear.ts
// Held gear for the rust-look hero: painted weapons and shields turned into solid low-poly props.
// Each prop is a painted cut-out (Resources/Gear/<kind>.png) whose traced outline (gear.json, written by the
// cut-out script) is extruded to a small thickness: the painting on both faces, a dark rim, chunky texels.
// Props hang from the grip sockets that herohands.ts adds to the hero's hands ('gripR', 'gripL').
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.Gear;

namespace Embervale
{
    public static partial class Gear
    {
        // export type WeaponKind = 'short' | 'long' | 'great' | 'ember' | 'axe' | 'star' | 'staff' | 'scythe';   (plain strings here)
        // export type ShieldKind = 'round' | 'kite';
        // type Art = 'short' | 'long' | 'great' | 'staff' | 'axe' | 'star' | 'round' | 'kite' | 'scythe';
        class Meta { public double[] grip; public double gw, w, h; public List<double[]> outline; public List<List<double[]>> holes; public double[] rim; public bool glow; }
        class Spec { public string art; public double len, depth, bevel; public bool glow; public string tex; }

        /** How each prop is built. `len` is the full painted length in hero units (the hero is 2.45 tall); `depth` the slab thickness. */
        static readonly Dictionary<string, Spec> SPEC = new Dictionary<string, Spec> {
            { "short", new Spec { art = "short", len = 1.12, depth = 0.03, bevel = 0.012 } },
            { "long", new Spec { art = "long", len = 1.62, depth = 0.03, bevel = 0.012 } },
            { "great", new Spec { art = "great", len = 2.2, depth = 0.045, bevel = 0.016, tex = "great_c" } }, // the same slab gone cold: cracks sooted over
            { "ember", new Spec { art = "great", len = 2.2, depth = 0.045, bevel = 0.016, glow = true } },
            { "axe", new Spec { art = "axe", len = 1.55, depth = 0.05, bevel = 0.014 } },
            { "star", new Spec { art = "star", len = 1.72, depth = 0.03, bevel = 0.012, glow = true } },
            { "staff", new Spec { art = "staff", len = 2.3, depth = 0.05, bevel = 0.012, glow = true } },
            { "scythe", new Spec { art = "scythe", len = 2.6, depth = 0.05, bevel = 0.012, glow = true } }, // the Gravewarden's two-handed scythe (cut with tools/gearcut.py add)
            { "round", new Spec { art = "round", len = 0.8, depth = 0.03, bevel = 0.035 } },
            { "kite", new Spec { art = "kite", len = 1.22, depth = 0.03, bevel = 0.035 } },
        };

        /**
         * Where a prop sits in its socket. Weapons: `twist` turns the blade about its own length, `tilt` leans it (x, z).
         * Shields: where the centre sits in the left grip socket, which socket direction is the shield's top, `spin` about its face, `lean` tips the top back.
         * Exposed so the look can be tuned from the debug console.
         */
        public class GearTuneWeapon { public double twist = -0.5, tiltX = 0, tiltZ = 0, y = 0; } // a slight twist shows more of the flat to the high gameplay camera
        // the borrowed knight clips carry the shield with its face along the left socket's +Y and its top along `up` (measured in Idle, Walk, Run, Block, Slash, Roll)
        public class GearTuneShield { public double[] pos = { -0.03, 0.1, 0.04 }, up = { 0.64, 0, -0.77 }; public double lean = 0, spin = 0; }
        public class GearTune
        {
            public double lift = 0.5; // how much of the paint glows by itself, same idea as the hero's `lift`
            public GearTuneWeapon weapon = new GearTuneWeapon();
            public GearTuneShield shield = new GearTuneShield();
        }
        public static readonly GearTune GEAR_TUNE = new GearTune();

        /** Which painted weapon stands for the equipped weapon (loot base name / legendary power) or, without one, the forged sword. */
        public static string weaponFor(string weaponName, string power, double tier)
        {
            if (power == "emberfall") return "ember";
            var n = (weaponName ?? "").ToLowerInvariant();
            if (n.Contains("sabre")) return "long";
            if (n.Contains("broadsword")) return "great";
            if (n.Contains("war blade")) return "axe";
            if (n.Contains("runeblade")) return "star";
            if (n.Contains("longsword")) return "long";
            if (n.Contains("staff")) return "staff";
            return new[] { "short", "long", "ember", "star" }[(int)Math.max(0, Math.min(3, tier))];
        }
        public static string shieldFor(double armorTier) { return armorTier >= 2 ? "kite" : "round"; }

        const string BASE = "Gear/"; // `${import.meta.env.BASE_URL}models/gear/`
        static Dictionary<string, Meta> meta = null;
        static Task<bool> loading = null;
        static readonly Dictionary<string, THREE.Texture> tex = new Dictionary<string, THREE.Texture>();
        static readonly Dictionary<string, THREE.BufferGeometry> geos = new Dictionary<string, THREE.BufferGeometry>();
        static readonly Dictionary<string, THREE.Material[]> mats = new Dictionary<string, THREE.Material[]>();

        static THREE.Texture texture(string file)
        {
            THREE.Texture t;
            if (!tex.TryGetValue(file, out t))
            {
                // PORT: no TextureLoader; the picture is read from Resources at once (a missing file leaves the texture without a picture, as a failed load does)
                var bytes = Assets.bytes(BASE + file);
                t = new THREE.Texture(bytes != null ? new THREE.EncodedImage(bytes) : null);
                t.needsUpdate = true; // TextureLoader does this once the picture has arrived
                t.colorSpace = THREE.SRGBColorSpace;
                t.magFilter = THREE.NearestFilter; // crunchy texels, like the hero
                t.minFilter = THREE.NearestMipmapLinearFilter;
                tex[file] = t;
            }
            return t;
        }

        /** Fetch the outlines (and warm the textures). Resolves false when the files are missing: the hero then simply holds nothing. */
        public static Task<bool> loadGear()
        {
            loading ??= fetchGear();
            return loading;
        }
        // PORT: the `fetch(...).then(...).then(...).catch(() => false)` chain of loadGear
        static async Task<bool> fetchGear()
        {
            try
            {
                await Engine.NextFrame(); // PORT: a fetch never answers in the same tick, so callers' `.then` code still runs later, as on the web
                var text = Assets.text($"{BASE}gear.json");
                if (text == null) throw new Exception("no gear");
                J j;
                if (!JSON.tryParse(text, out j) || !j.isObject) throw new Exception("no gear");
                meta = readMeta(j);
                return true;
            }
            catch { return false; }
        }
        /** PORT: `meta = j as Record<Art, Meta>`: the parsed json laid into typed objects. */
        static Dictionary<string, Meta> readMeta(J j)
        {
            double[] nums(J a) { return a.items.Select((x) => x.num).ToArray(); }
            var all = new Dictionary<string, Meta>();
            foreach (var art in j.keys)
            {
                var m = j[art];
                all[art] = new Meta {
                    grip = nums(m["grip"]), gw = m["gw"].num, w = m["w"].num, h = m["h"].num,
                    outline = m["outline"].items.Select(nums).ToList(),
                    holes = m["holes"].items.Select((hole) => hole.items.Select(nums).ToList()).ToList(),
                    rim = nums(m["rim"]), glow = m["glow"].truthy,
                };
            }
            return all;
        }
        public static bool gearReady() { return meta != null; }

        /** PORT: round an attribute's numbers to 32-bit floats in place, as storing them in a Float32Array does. */
        static void f32(THREE.BufferAttribute a) { for (int i = 0; i < a.array.Length; i++) a.array[i] = (float)a.array[i]; }

        /**
         * The solid shape: outline extruded along Z, grip point at the origin, length along +Y.
         * Triangles are sorted into three groups: 0 front face, 1 back face, 2 rim (bevel and wall).
         */
        static THREE.BufferGeometry geometry(string kind)
        {
            var s = SPEC[kind]; var m = meta[s.art];
            var key = $"{s.art}:{JS.str(s.len)}";
            THREE.BufferGeometry had;
            if (geos.TryGetValue(key, out had)) return had;
            double L = s.len, WL = (L * m.w) / m.h;
            THREE.Vector2 pt(double[] uv_) { double u = uv_[0], v = uv_[1]; return new THREE.Vector2((u - m.grip[0]) * WL, (v - m.grip[1]) * L); }
            var shape = new THREE.Shape(m.outline.Select(pt).ToList());
            foreach (var h in m.holes) shape.holes.Add(new THREE.Path(h.Select(pt).ToList()));
            var ex = new THREE.ExtrudeGeometry(shape, new THREE.ExtrudeOptions { depth = s.depth, bevelEnabled = true, bevelThickness = s.bevel, bevelSize = s.bevel, bevelOffset = -s.bevel, bevelSegments = 1, curveSegments = 1 });
            f32(ex.getAttribute("position")); // PORT: on the web these are 32-bit floats (Float32Array), before and after the shift; rounding here keeps every number below the same
            ex.translate(0, 0, -s.depth / 2);
            f32(ex.getAttribute("position"));
            var src = ex.index != null ? ex.toNonIndexed() : ex;
            var P = src.getAttribute("position");
            int tri = P.count / 3;
            var order = new[] { new List<int>(), new List<int>(), new List<int>() };
            THREE.Vector3 a = new THREE.Vector3(), b = new THREE.Vector3(), c = new THREE.Vector3(), n = new THREE.Vector3();
            double zFace = s.depth / 2 + s.bevel - 1e-5;
            for (int i = 0; i < tri; i++)
            {
                a.fromBufferAttribute(P, i * 3); b.fromBufferAttribute(P, i * 3 + 1); c.fromBufferAttribute(P, i * 3 + 2);
                bool flat = Math.abs(a.z) >= zFace && Math.abs(a.z + b.z) >= zFace * 2 - 1e-4 && Math.abs(a.z + c.z) >= zFace * 2 - 1e-4;
                n.crossVectors(b.sub(a), c.sub(a));
                if (n.lengthSq() < 1e-14) continue; // slivers
                order[flat ? (a.z > 0 ? 0 : 1) : 2].Add(i);
            }
            int count = order[0].Count + order[1].Count + order[2].Count;
            // PORT: Float32Array (float[]): the stored numbers are rounded to 32 bits exactly as in the browser
            var pos = new float[count * 9]; var uv = new float[count * 6];
            var g = new THREE.BufferGeometry();
            int o = 0;
            for (int gi = 0; gi < order.Length; gi++)
            {
                var list = order[gi];
                g.addGroup(o * 3, list.Count * 3, gi);
                foreach (var i in list)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        double x = P.getX(i * 3 + k), y = P.getY(i * 3 + k);
                        pos[o * 9 + k * 3] = (float)x; pos[o * 9 + k * 3 + 1] = (float)y; pos[o * 9 + k * 3 + 2] = (float)P.getZ(i * 3 + k);
                        // the painting is projected straight through the slab, so the rim takes the colour of the paint's own edge
                        uv[o * 6 + k * 2] = (float)(x / WL + m.grip[0]); uv[o * 6 + k * 2 + 1] = (float)(y / L + m.grip[1]);
                    }
                    o++;
                }
            }
            g.setAttribute("position", new THREE.BufferAttribute(pos, 3));
            g.setAttribute("uv", new THREE.BufferAttribute(uv, 2));
            g.computeVertexNormals(); // non-indexed: flat facets
            g.computeBoundingSphere();
            ex.dispose();
            geos[key] = g;
            return g;
        }

        static THREE.Material[] materials(string kind)
        {
            THREE.Material[] had;
            if (mats.TryGetValue(kind, out had)) return had;
            var s = SPEC[kind]; var m = meta[s.art];
            var map = texture($"{s.tex ?? s.art}.png");
            bool hot = s.glow && m.glow; // glowing cracks / cold edge: an emissive map with the hot parts at full strength
            var eMap = hot ? texture($"{s.art}_e.png") : map;
            THREE.MeshStandardMaterial mk(double shade, double lift)
            {
                var mt = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { map = map, color = new THREE.Color(shade, shade, shade), metalness = 0, roughness = 0.85, emissiveMap = eMap });
                mt.emissive.setScalar(hot ? lift / 0.25 : lift); // the emissive map holds the paint at quarter strength, so its hot parts come out over-bright and bloom
                mt.userData["baseEmissive"] = mt.emissive.clone();
                mt.userData["baseIntensity"] = 1.0;
                return mt;
            }
            double k = GEAR_TUNE.lift;
            bool shield = kind == "round" || kind == "kite";
            THREE.MeshStandardMaterial rim;
            if (shield) rim = mk(0.6, k * 0.6); // the painted iron band wraps over the thick edge
            else
            { // weapons: one dark colour sampled from the paint's own edge, so the slab reads as a clean inked outline
                var c = new THREE.Color().setSRGB(m.rim[0] / 255, m.rim[1] / 255, m.rim[2] / 255).multiplyScalar(1.5);
                rim = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = c, metalness = 0, roughness = 0.85, emissive = c.clone().multiplyScalar(k * 0.6) });
                rim.userData["baseEmissive"] = rim.emissive.clone(); rim.userData["baseIntensity"] = 1.0;
            }
            var face = mk(1, shield ? k * 1.3 : k);
            var out_ = new THREE.Material[] { face, shield ? mk(0.5, k * 0.45) : face, rim };
            mats[kind] = out_;
            return out_;
        }

        /** A fresh mesh of one prop (geometry and materials are shared). Null until loadGear() has finished. */
        public static THREE.Mesh makeProp(string kind)
        {
            if (meta == null || !meta.ContainsKey(SPEC[kind].art)) return null;
            var mesh = new THREE.Mesh(geometry(kind), materials(kind));
            mesh.name = $"gear-{kind}";
            mesh.castShadow = true;
            mesh.frustumCulled = false; // rides a skinned hand: the rest-pose bounds are meaningless
            return mesh;
        }
        public static double propLength(string kind) { return SPEC[kind].len; }
        /** How far the weapon reaches past the fist, in hero units. */
        public static double reachOf(string kind) { return SPEC[kind].len * (1 - (meta != null ? meta[SPEC[kind].art].grip[1] : 0.2)); }
    }

    /** The props one character holds. Call `set` again after the character's model was rebuilt or the equipment changed. */
    public class GearRig
    {
        // PORT: module-level scratch objects of gear.ts (only this class uses them)
        static readonly THREE.Vector3 _p = new THREE.Vector3(), _s = new THREE.Vector3(), _d = new THREE.Vector3(), _h = new THREE.Vector3(), _t = new THREE.Vector3();
        static readonly THREE.Quaternion _q = new THREE.Quaternion(), _w = new THREE.Quaternion();

        public string weapon = null;
        public string shield = null;
        THREE.Group right = new THREE.Group();
        THREE.Group left = new THREE.Group();
        public GearRig() { this.right.name = "gear-right"; this.left.name = "gear-left"; }

        /** Put `weapon` in the right fist and `shield` on the left of `model` (a hero with grip sockets). Returns false if it has none. */
        public bool set(THREE.Object3D model, string weapon, string shield)
        {
            THREE.Object3D gR = model.getObjectByName("gripR"), gL = model.getObjectByName("gripL");
            this.right.removeFromParent(); this.left.removeFromParent();
            this.right.clear(); this.left.clear(); this.right.quaternion.identity();
            this.weapon = this.shield = null;
            if (!gearReady() || (gR == null && gL == null)) return false;
            var T = GEAR_TUNE;
            if (gR != null && weapon != null)
            {
                var w = makeProp(weapon);
                if (w != null)
                {
                    w.rotation.set(T.weapon.tiltX, T.weapon.twist, T.weapon.tiltZ, "YXZ");
                    w.position.y = T.weapon.y;
                    this.right.add(w); gR.add(this.right); this.weapon = weapon;
                }
            }
            if (gL != null && shield != null)
            {
                var sh = makeProp(shield);
                if (sh != null)
                {
                    sh.position.set(T.shield.pos[0], T.shield.pos[1], T.shield.pos[2]);
                    THREE.Vector3 N = new THREE.Vector3(0, 1, 0), U = new THREE.Vector3(T.shield.up[0], T.shield.up[1], T.shield.up[2]).normalize();
                    sh.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(new THREE.Vector3().crossVectors(U, N), U, N));
                    sh.rotateX(T.shield.lean); sh.rotateZ(T.shield.spin);
                    this.left.add(sh); gL.add(this.left); this.shield = shield;
                }
            }
            return true;
        }
        /**
         * Call once per frame after the character's animation was updated. The borrowed clips carry the sword low and pointing down,
         * which would bury a long blade in the earth: when the tip would dip under `groundY` (world), the weapon is swung up about
         * the fist just far enough that the tip rests on the ground instead (a greatsword ends up trailing its point in the dirt).
         */
        public void update(double groundY)
        {
            var hold = this.right; var sock = hold.parent;
            if (sock == null || this.weapon == null) return;
            sock.updateWorldMatrix(true, false);
            sock.matrixWorld.decompose(_p, _q, _s);
            double reach = reachOf(this.weapon) * _s.y, h = _p.y - (groundY + 0.04);
            _d.set(0, 1, 0).applyQuaternion(_q); // where the blade points before any correction
            double floor = h >= reach ? -1 : Math.max(-1, h / -reach); // lowest allowed vertical part of the blade direction
            if (_d.y >= floor) { hold.quaternion.identity(); return; }
            _h.set(_d.x, 0, _d.z);
            if (_h.lengthSq() < 1e-6) _h.set(0, 0, 1).applyQuaternion(_q).setY(0); // pointing straight down: fall toward the back of the hand
            _h.normalize();
            _t.copy(_h).multiplyScalar(Math.sqrt(1 - floor * floor)).setY(floor);
            _w.setFromUnitVectors(_d, _t); // world-space swing
            hold.quaternion.copy(_q).invert().multiply(_w).multiply(_q);
        }
        /** The weapon mesh in hand, if any. */
        public THREE.Mesh blade { get { return this.right.children.Count > 0 ? this.right.children[0] as THREE.Mesh : null; } }
    }
}
