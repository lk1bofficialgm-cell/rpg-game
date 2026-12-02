// Port of web/src/cd/mobs.ts
// @ts-nocheck
// Owner's Claude Design model code (three-d-stage export), ported as-is. Do not hand-edit: re-export from Claude Design instead.
// Ten low-poly mobs for Malgrath's world. Flat-shaded, faces +z, y-up, meters.
// buildMob(THREE, id) → Group; group.userData.update(mode, t) poses it ('idle' | 'attack').
//
// PORT: how the untyped JS shapes are written here (nothing else is changed):
//   [x, y, z] number triples          → C# tuples (x, y, z), type V3; an omitted optional triple is null
//   [t, v] keyframes of kf()          → tuples (t, v)
//   kit() "bag of closures"           → class Kit with one delegate field per closure; `const { mk, add } = k` → `var mk = k.mk; var add = k.add;`
//   BUILD = { orc(k, root) {..}, .. } → Dictionary of lambdas in the same order; each returns MobAnim { idle, attack }
//   m = { skin: mk(..), .. }          → anonymous object `new { skin = mk(..), .. }`
//   the THREE module argument         → dropped (THREE is a static class): kit(), buildMob(id)
using System;
using System.Collections.Generic;
using static Embervale.CdWeather;
using V3 = System.ValueTuple<double, double, double>;

namespace Embervale
{
    public static partial class CdMobKit
    {
        const double PI = Math.PI;
        static double S(double a) { return Math.sin(a); }
        static double C(double a) { return Math.cos(a); }
        static double kf(double t, (double, double)[] k)
        {
            if (t <= k[0].Item1) return k[0].Item2;
            for (int i = 1; i < k.Length; i++) if (t <= k[i].Item1) { double u = (t - k[i - 1].Item1) / (k[i].Item1 - k[i - 1].Item1); return k[i - 1].Item2 + (k[i].Item2 - k[i - 1].Item2) * u * u * (3 - 2 * u); }
            return k[k.Length - 1].Item2;
        }

        /// <summary>One row of MOBS. Fields a row does not give stay null (`def.blood ?? .1`).</summary>
        public class MobDef
        {
            public string id, name; public double h; public string note; public double? hover; public double hp, threat; public string faction, attack; public double? rust, blood; public string lore;
            public string file;
        }

        public static readonly List<MobDef> MOBS = new List<MobDef> {
            new MobDef { id = "orc", name = "Orc Grunt", h = 1.95, hp = 140, threat = 2, faction = "Horde", attack = "Club smash", lore = "Foot soldier of the warlord’s host. Fights for plunder and a place near the fire." },
            new MobDef { id = "goblin", name = "Goblin Archer", h = 1.1, hp = 60, threat = 1, faction = "Horde", attack = "Shortbow", lore = "Skirmisher that scouts ahead of the horde and shoots from cover." },
            new MobDef { id = "skeleton", name = "Skeleton Soldier", h = 1.75, hp = 90, threat = 2, faction = "Undead", attack = "Spear thrust", rust = .5, blood = 0, lore = "A levy from an old war, raised again and still holding its line." },
            new MobDef { id = "ghoul", name = "Ghoul", h = 1.5, hp = 110, threat = 2, faction = "Undead", attack = "Claw swipe", blood = .3, lore = "Grave-eater that follows armies and feeds after the fighting ends." },
            new MobDef { id = "spider", name = "Giant Spider", h = 1.3, note = "3 m leg span", hp = 220, threat = 4, faction = "Wild", attack = "Fang lunge", blood = 0, lore = "Ambush hunter of the deep woods. Attacks anything that crosses its web." },
            new MobDef { id = "wolf", name = "Dire Wolf", h = 1.35, note = "2.3 m long", hp = 160, threat = 3, faction = "Horde", attack = "Pounce", lore = "Pack hunter bred by the orcs as a tracker and war mount." },
            new MobDef { id = "knight", name = "Corrupted Knight", h = 2.4, hp = 420, threat = 5, faction = "Undead", attack = "Greatsword sweep", rust = .25, lore = "A Royal Knight lost to the blight. The armor still marches." },
            new MobDef { id = "imp", name = "Imp", h = .8, hover = .35, hp = 45, threat = 1, faction = "Horde", attack = "Firebolt", blood = 0, lore = "Minor fiend bound to the horde’s shamans. Throws fire and flees." },
            new MobDef { id = "slime", name = "Plague Slime", h = .7, note = "1.2 m wide", hp = 80, threat = 1, faction = "Wild", attack = "Acid spit", blood = 0, lore = "Ooze that seeps from blighted ground and dissolves what it rolls over." },
            new MobDef { id = "cultist", name = "Bandit Cultist", h = 1.75, hp = 100, threat = 2, faction = "Outlaw", attack = "Dagger lunge", lore = "Road robber sworn to a forbidden rite. Sells blades to either side." },
        };
        static CdMobKit() { foreach (var d in MOBS) d.file = d.name + " Turnaround.html"; }

        // the closures kit() hands out (delegate types carry the default arguments of the JS arrow functions)
        public delegate THREE.MeshStandardMaterial MkFn(string name, int color, double rough = .85, double metal = 0, int em = 0, double ei = 0);
        public delegate THREE.Mesh AddFn(THREE.Object3D p, THREE.BufferGeometry g, THREE.Material mat, string name, V3? pos = null, V3? rot = null, V3? sc = null);
        public delegate THREE.Group GrpFn(THREE.Object3D p, string name, V3? pos = null, V3? rot = null);
        public delegate THREE.BufferGeometry BoxFn(double x, double y, double z);
        public delegate THREE.Mesh LumpFn(THREE.Object3D p, V3 pos, double r, V3 sc, THREE.Material mat, string name, V3? rot = null);
        public delegate THREE.Mesh BallFn(THREE.Object3D p, V3 pos, double r, THREE.Material mat, string name);
        public delegate THREE.Mesh SegFn(THREE.Object3D p, V3 a, V3 b, double r1, double r2, THREE.Material mat, string name, double sides = 6);
        public delegate THREE.Mesh PointFn(THREE.Object3D p, V3 pos, V3 dir, double r, double h, THREE.Material mat, string name, double s = 4);
        public delegate THREE.BufferGeometry TriFn(V3[] pts, int[] idx);
        public delegate void RFn(string n, double x = 0, double y = 0, double z = 0);
        public delegate void MFn(string n, double x = 0, double y = 0, double z = 0);

        /// <summary>What kit() returns: `{ THREE, rig, mk, add, grp, box, lump, ball, seg, point, tri, R, M }`.</summary>
        public class Kit
        {
            public Dictionary<string, THREE.Object3D> rig;
            public MkFn mk; public AddFn add; public GrpFn grp; public BoxFn box; public LumpFn lump; public BallFn ball; public SegFn seg; public PointFn point; public TriFn tri; public RFn R; public MFn M;
        }

        public static Kit kit()
        {
            THREE.Vector3 UP = new THREE.Vector3(0, 1, 0); Func<V3, THREE.Vector3> V = (a) => new THREE.Vector3(a.Item1, a.Item2, a.Item3); var rig = new Dictionary<string, THREE.Object3D>();
            MkFn mk = (name, color, rough, metal, em, ei) => new THREE.MeshStandardMaterial(new THREE.MaterialParameters { name = name, color = color, roughness = rough, metalness = metal, emissive = em, emissiveIntensity = ei, flatShading = true, side = THREE.DoubleSide });
            AddFn add = (p, g, mat, name, pos, rot, sc) => { V3 pos_ = pos ?? (0, 0, 0), rot_ = rot ?? (0, 0, 0), sc_ = sc ?? (1, 1, 1); var o = new THREE.Mesh(g, mat); o.name = name; o.position.set(pos_.Item1, pos_.Item2, pos_.Item3); o.rotation.set(rot_.Item1, rot_.Item2, rot_.Item3); o.scale.set(sc_.Item1, sc_.Item2, sc_.Item3); p.add(o); return o; };
            GrpFn grp = (p, name, pos, rot) => { V3 pos_ = pos ?? (0, 0, 0), rot_ = rot ?? (0, 0, 0); var g = new THREE.Group(); g.name = name; g.position.set(pos_.Item1, pos_.Item2, pos_.Item3); g.rotation.set(rot_.Item1, rot_.Item2, rot_.Item3); p.add(g); return g; };
            BoxFn box = (x, y, z) => new THREE.BoxGeometry(x, y, z);
            LumpFn lump = (p, pos, r, sc, mat, name, rot) => add(p, new THREE.DodecahedronGeometry(r, 0), mat, name, pos, rot, sc);
            BallFn ball = (p, pos, r, mat, name) => add(p, new THREE.IcosahedronGeometry(r, 0), mat, name, pos);
            // (JS: `a = V(a); b = V(b);` re-uses the parameter names for the vectors)
            SegFn seg = (p, a_, b_, r1, r2, mat, name, sides) => { var a = V(a_); var b = V(b_); var d = b.clone().sub(a); var o = add(p, new THREE.CylinderGeometry(r2, r1, d.length(), sides), mat, name); o.position.copy(a).add(b).multiplyScalar(.5); o.quaternion.setFromUnitVectors(UP, d.normalize()); return o; };
            PointFn point = (p, pos, dir, r, h, mat, name, s) => { var g = new THREE.ConeGeometry(r, h, s); g.translate(0, h / 2, 0); var o = add(p, g, mat, name, pos); o.quaternion.setFromUnitVectors(UP, V(dir).normalize()); return o; };
            TriFn tri = (pts, idx) => { var g = new THREE.BufferGeometry(); var flat = new List<double>(); foreach (var i in idx) { flat.Add(pts[i].Item1); flat.Add(pts[i].Item2); flat.Add(pts[i].Item3); } g.setAttribute("position", new THREE.Float32BufferAttribute(flat, 3)); g.computeVertexNormals(); return g; };
            RFn R = (n, x, y, z) => { var o = rig[n]; o.rotation.x += x; o.rotation.y += y; o.rotation.z += z; };
            MFn M = (n, x, y, z) => { var o = rig[n]; o.position.x += x; o.position.y += y; o.position.z += z; };
            return new Kit { rig = rig, mk = mk, add = add, grp = grp, box = box, lump = lump, ball = ball, seg = seg, point = point, tri = tri, R = R, M = M };
        }

        /// <summary>The options object of humanoid(): sizes, the skin material and optional materials per part.</summary>
        public class HumanoidOptions
        {
            public double L, T, SW, HW, A, HR, lr, ar, tw, td; public THREE.MeshStandardMaterial skin; public double hunch = 0, neck = .05;
            public THREE.MeshStandardMaterial leg, arm, torso, shin, foot, fore, hand, headM; public bool ribs;
        }
        public class HumanoidParts { public THREE.Object3D hips, torso, head; }

        // Shared biped: hips > legs/knees, torso > head, arms > forearms > hands. R side is -x.
        static HumanoidParts humanoid(Kit k, THREE.Object3D root, HumanoidOptions o)
        {
            var rig = k.rig; var grp = k.grp; var seg = k.seg; var lump = k.lump; var add = k.add; var box = k.box;
            double L = o.L, T = o.T, SW = o.SW, HW = o.HW, A = o.A, HR = o.HR, lr = o.lr, ar = o.ar, tw = o.tw, td = o.td; var skin = o.skin; double hunch = o.hunch, neck = o.neck;
            THREE.MeshStandardMaterial legM = o.leg ?? skin, armM = o.arm ?? skin, torM = o.torso ?? skin;
            var hips = rig["hips"] = grp(root, "hips", (0, L, 0));
            add(hips, box(HW * 2 + lr * 2, lr * 1.6, td * .85), legM, "pelvis", (0, .02, 0));
            foreach (double s in new double[] { -1, 1 })
            {
                string sd = s < 0 ? "R" : "L"; var leg = rig["leg" + sd] = grp(hips, "leg_" + sd, (s * HW, 0, 0));
                seg(leg, (0, 0, 0), (0, -L / 2, 0), lr * 1.15, lr * .9, legM, "thigh_" + sd);
                var knee = rig["knee" + sd] = grp(leg, "knee_" + sd, (0, -L / 2, 0));
                seg(knee, (0, 0, 0), (0, -L / 2 + .05, 0), lr * .9, lr * .65, o.shin ?? legM, "shin_" + sd);
                add(knee, box(lr * 1.9, .07, lr * 3.2), o.foot ?? legM, "foot_" + sd, (0, -L / 2 + .035, lr * .9));
            }
            var torso = rig["torso"] = grp(hips, "torso", (0, .05, 0), (hunch, 0, 0));
            if (o.ribs)
            {
                seg(torso, (0, 0, -.03), (0, T, -.03), .028, .028, skin, "spine", 5);
                for (int i = 0; i < 4; i++) add(torso, new THREE.TorusGeometry(tw * (.34 + i * .045), .016, 3, 6), skin, "rib_" + i, (0, T * (.36 + i * .17), 0), (PI / 2, 0, 0), (1, .65, 1));
                add(torso, box(SW * 2, .03, .03), skin, "clavicle", (0, T * .92, 0)); add(torso, box(.035, T * .5, .02), skin, "sternum", (0, T * .62, td * .32));
            }
            else add(torso, new THREE.CylinderGeometry(tw * .56, tw * .4, T, 6), torM, "chest", (0, T / 2, 0), (0, 0, 0), (1, 1, td / tw * .9));
            seg(torso, (0, T - .03, 0), (0, T + neck + .02, 0), HR * .45, HR * .4, skin, "neck", 5);
            var head = rig["head"] = grp(torso, "head", (0, T + neck, 0), (-hunch * .8, 0, 0));
            rig["skull"] = lump(head, (0, HR * .9, 0), HR, (1, 1.05, 1.08), o.headM ?? skin, "skull");
            foreach (double s in new double[] { -1, 1 })
            {
                string sd = s < 0 ? "R" : "L"; var arm = rig["arm" + sd] = grp(torso, "arm_" + sd, (s * SW, T * .88, 0), (-hunch, 0, s * .08));
                lump(arm, (0, 0, 0), ar * 1.5, (1, 1, 1), armM, "shoulder_" + sd);
                seg(arm, (0, 0, 0), (0, -A / 2, 0), ar * 1.1, ar * .9, armM, "upperarm_" + sd);
                var fore = rig["fore" + sd] = grp(arm, "fore_" + sd, (0, -A / 2, 0));
                seg(fore, (0, 0, 0), (0, -A / 2, 0), ar * .9, ar * .7, o.fore ?? armM, "forearm_" + sd);
                var hand = rig["hand" + sd] = grp(fore, "hand_" + sd, (0, -A / 2 - .03, 0));
                lump(hand, (0, 0, 0), ar * 1.1, (1, 1.1, 1), o.hand ?? skin, "fist_" + sd);
            }
            return new HumanoidParts { hips = hips, torso = torso, head = head };
        }

        /// <summary>What a BUILD function returns: `{ idle(t) {..}, attack(t) {..} }`. `anim[mode]` is null for any other mode.</summary>
        public class MobAnim
        {
            public Action<double> idle, attack;
            public Action<double> this[string mode] { get { return mode == "idle" ? idle : mode == "attack" ? attack : null; } }
        }

        static readonly Dictionary<string, Func<Kit, THREE.Object3D, MobAnim>> BUILD = new Dictionary<string, Func<Kit, THREE.Object3D, MobAnim>>
        {
            ["orc"] = (k, root) =>
            {
                var mk = k.mk; var add = k.add; var box = k.box; var lump = k.lump; var seg = k.seg; var point = k.point; var grp = k.grp; var rig = k.rig; var R = k.R; var M = k.M;
                var m = new { skin = mk("orc_skin", 0x6f8038), dark = mk("orc_skin_dark", 0x4d5a26), leather = mk("orc_leather", 0x4a2f1a, .9), fur = mk("orc_fur", 0x3a2a1c, 1), iron = mk("orc_iron", 0x6a625a, .6, .4), tusk = mk("orc_tusk", 0xe0d3a8, .5), eye = mk("orc_eye", 0xffd060, .4, 0, 0xff9a20, 2.5), wood = mk("orc_club_wood", 0x5b3d22, .95), hair = mk("orc_hair", 0x17130f, .95) };
                var hm = humanoid(k, root, new HumanoidOptions { L = .8, T = .66, SW = .36, HW = .15, A = .8, HR = .135, lr = .11, ar = .095, tw = .6, td = .36, hunch = .22, skin = m.skin, shin = m.dark, foot = m.dark }); var torso = hm.torso; var head = hm.head; var hips = hm.hips;
                lump(torso, (0, .2, .1), .22, (1.15, .9, .9), m.skin, "belly"); lump(torso, (0, .5, .1), .2, (1.5, .7, .65), m.skin, "pecs");
                add(hips, box(.52, .09, .36), m.leather, "belt", (0, .06, 0)); add(hips, box(.1, .1, .04), m.iron, "belt_buckle", (0, .06, .19));
                add(hips, box(.24, .4, .03), m.leather, "loincloth_front", (0, -.16, .19), (-.08, 0, 0)); add(hips, box(.28, .34, .03), m.fur, "loincloth_back", (0, -.14, -.18), (.08, 0, 0));
                var pad = grp(rig["armL"], "pauldron_L", (.03, .06, 0), (0, 0, -.3));
                lump(pad, (0, 0, 0), .17, (1.1, .6, 1.1), m.iron, "pauldron_plate"); point(pad, (0, .06, 0), (.3, 1, 0), .05, .2, m.iron, "pauldron_spike");
                seg(torso, (.3, .62, .12), (-.22, .1, .19), .03, .03, m.leather, "strap_front", 4); seg(torso, (.3, .62, -.12), (-.22, .1, -.19), .03, .03, m.leather, "strap_back", 4);
                add(head, box(.2, .09, .16), m.dark, "jaw", (0, .02, .06)); add(head, box(.2, .04, .06), m.dark, "brow", (0, .17, .12), (.25, 0, 0)); add(head, box(.06, .05, .06), m.dark, "nose", (0, .11, .14));
                foreach (double s in new double[] { -1, 1 }) { point(head, (s * .07, .04, .13), (s * .15, 1, .15), .025, .1, m.tusk, "tusk"); add(head, box(.035, .02, .02), m.eye, "eye", (s * .055, .14, .135)); point(head, (s * .12, .13, 0), (s, .35, -.2), .04, .14, m.skin, "ear", 3); }
                point(head, (0, .24, -.03), (0, 1, -.5), .05, .2, m.hair, "topknot", 5);
                var club = grp(rig["handR"], "club");
                seg(club, (0, 0, -.12), (0, 0, .5), .028, .04, m.wood, "club_shaft"); seg(club, (0, 0, .45), (0, 0, .85), .06, .1, m.wood, "club_head");
                for (int i = 0; i < 6; i++) { double a = i / 6.0 * PI * 2; point(club, (S(a) * .07, C(a) * .07, .58 + (i % 2) * .16), (S(a), C(a), 0), .022, .09, m.iron, "club_spike"); }
                return new MobAnim
                {
                    idle = (t) => { double b = S(t * 1.6); R("torso", .02 * b, .04 * S(t * .5)); R("head", -.03 * b, .15 * S(t * .45)); R("armR", .03 * b, 0, -.04 * b); R("armL", -.02 * b, 0, .04 * b); R("foreR", -.25 - .05 * b); R("foreL", -.15); },
                    attack = (t) =>
                    {
                        double u = t % 2.4; double K(params (double, double)[] p) => kf(u, p); double tx = K((0, 0), (.7, -.3), (.95, -.35), (1.12, .55), (1.5, .45), (2.3, 0));
                        R("armR", K((0, 0), (.7, -2.8), (.95, -2.9), (1.12, -.9), (1.5, -.75), (2.3, 0))); R("foreR", K((0, -.25), (.7, -1.1), (.95, -1.2), (1.12, -.15), (1.5, -.25), (2.3, -.25)));
                        R("torso", tx, K((0, 0), (.7, -.25), (1.12, .25), (2.3, 0))); R("head", -tx * .6); R("armL", K((0, 0), (.7, -.5), (1.12, .5), (2.3, 0)), 0, .15); R("foreL", -.4);
                        M("hips", 0, K((0, 0), (.7, .02), (1.12, -.1), (1.5, -.08), (2.3, 0)), K((0, 0), (.7, -.05), (1.12, .14), (2.3, 0)));
                        double st = K((0, 0), (1.12, 1), (1.5, 1), (2.3, 0)); R("legL", -.35 * st); R("kneeL", .35 * st); R("legR", .3 * st);
                    },
                };
            },

            ["goblin"] = (k, root) =>
            {
                var mk = k.mk; var add = k.add; var box = k.box; var lump = k.lump; var seg = k.seg; var point = k.point; var grp = k.grp; var rig = k.rig; var R = k.R; var M = k.M;
                var m = new { skin = mk("goblin_skin", 0x93a542), dark = mk("goblin_skin_dark", 0x66752c), vest = mk("goblin_leather_vest", 0x5a4028, .9), cloth = mk("goblin_hood_cloth", 0x3f4a2a, .95), wood = mk("goblin_bow_wood", 0x6b4a28, .9), @string = mk("goblin_bowstring", 0xd8d0b8, .8), eye = mk("goblin_eye", 0xfff07a, .4, 0, 0xffd020, 2.5), iron = mk("goblin_iron", 0x7a7570, .6, .4), feather = mk("goblin_fletching", 0xb8b0a0, .9), mouth = mk("goblin_mouth", 0x1c0d08, 1) };
                double T = .36, SW = .16; var hm = humanoid(k, root, new HumanoidOptions { L = .42, T = T, SW = SW, HW = .07, A = .44, HR = .115, lr = .045, ar = .036, tw = .27, td = .18, hunch = .18, skin = m.skin, torso = m.vest, leg = m.cloth, shin = m.skin, foot = m.dark }); var torso = hm.torso; var head = hm.head; var hips = hm.hips;
                add(hips, box(.25, .05, .17), m.vest, "belt", (0, .05, 0));
                point(head, (0, .1, .11), (0, -.2, 1), .03, .13, m.dark, "nose"); add(head, box(.1, .02, .03), m.mouth, "mouth", (0, .04, .105));
                foreach (double s in new double[] { -1, 1 }) { point(head, (s * .1, .12, 0), (s, .3, -.3), .045, .26, m.skin, "ear", 3); add(head, box(.04, .03, .02), m.eye, "eye", (s * .045, .135, .105)); }
                lump(head, (0, .14, -.035), .13, (1.05, 1, 1.05), m.cloth, "hood"); point(head, (0, .2, -.09), (0, .5, -1), .07, .2, m.cloth, "hood_tip");
                seg(torso, (.07, .08, -.13), (-.09, .42, -.15), .045, .045, m.vest, "quiver");
                for (int i = 0; i < 3; i++) { seg(torso, (-.09 + i * .02, .42, -.15), (-.12 + i * .025, .52, -.16 + i * .01), .006, .006, m.wood, "quiver_arrow", 4); add(torso, box(.03, .05, .006), m.feather, "quiver_fletch", (-.12 + i * .025, .53, -.16 + i * .01)); }
                var bow = grp(rig["handL"], "bow");
                foreach (double z in new double[] { -1, 1 }) seg(bow, (0, -.02, 0), (0, .07, z * .34), .014, .006, m.wood, "bow_limb", 5);
                seg(bow, (0, .07, -.34), (0, .07, .34), .003, .003, m.@string, "bowstring", 4);
                var arrow = rig["arrow"] = grp(torso, "arrow", (.05, T * .88, .4)); arrow.visible = false;
                seg(arrow, (0, 0, 0), (0, 0, .45), .006, .006, m.wood, "arrow_shaft", 4); point(arrow, (0, 0, .45), (0, 0, 1), .015, .05, m.iron, "arrow_head"); add(arrow, box(.035, .004, .07), m.feather, "arrow_fletch", (0, 0, .04)); add(arrow, box(.004, .035, .07), m.feather, "arrow_fletch2", (0, 0, .04));
                return new MobAnim
                {
                    idle = (t) => { double b = S(t * 2.1); R("torso", .02 * b, .1 * S(t * .7)); R("head", 0, .35 * S(t * .9), .08 * S(t * 1.3)); R("armL", 0, 0, .05); R("foreL", -.5 + .04 * b); R("foreR", -.3 - .04 * b); M("hips", 0, .008 * b); },
                    attack = (t) =>
                    {
                        double u = t % 2.4; double K(params (double, double)[] p) => kf(u, p); double up = K((0, 0), (.45, 1), (1.7, 1), (2.3, 0)), dr = K((.45, 0), (1.2, 1), (1.3, 1));
                        R("torso", -.18 * up, -.25 * up); R("head", .1 * up, .2 * up); R("armL", -1.5 * up, 0, -.25 * up);
                        R("armR", K((0, 0), (.45, -1.4), (1.3, -1.35), (1.38, -1.2), (1.7, -1.1), (2.3, 0)), 0, .45 * up); R("foreR", K((0, 0), (.45, -.3), (1.2, -1.9), (1.3, -1.95), (1.38, -2.3), (1.7, -1.6), (2.3, 0)));
                        rig["arrow"].visible = u > .45 && u < 1.75; M("arrow", 0, 0, u < 1.3 ? -.28 * dr : -.28 + (u - 1.3) * 16);
                    },
                };
            },

            ["skeleton"] = (k, root) =>
            {
                var mk = k.mk; var add = k.add; var box = k.box; var lump = k.lump; var seg = k.seg; var point = k.point; var grp = k.grp; var rig = k.rig; var R = k.R; var M = k.M;
                var m = new { bone = mk("skeleton_bone", 0xd6ccb0, .7), iron = mk("skeleton_iron_rusted", 0x6b5646, .7, .4), wood = mk("skeleton_spear_wood", 0x5a4128, .95), socket = mk("skeleton_socket", 0x0d0a08, 1), eye = mk("skeleton_eye", 0xa8f0ff, .4, 0, 0x40c8ff, 3), cloth = mk("skeleton_tatter_cloth", 0x4a3a3a, .95) };
                var hm = humanoid(k, root, new HumanoidOptions { L = .86, T = .56, SW = .2, HW = .09, A = .62, HR = .11, lr = .036, ar = .028, tw = .34, td = .22, skin = m.bone, ribs = true }); var head = hm.head; var hips = hm.hips;
                add(hips, box(.2, .3, .02), m.cloth, "tatter_front", (.02, -.14, .1), (-.05, 0, .06)); add(hips, box(.16, .22, .02), m.cloth, "tatter_back", (-.03, -.1, -.1), (.05, 0, -.08));
                add(head, box(.1, .05, .09), m.bone, "jaw", (0, .0, .05)); add(head, box(.02, .03, .02), m.socket, "nose_hole", (0, .075, .115));
                foreach (double s in new double[] { -1, 1 }) { add(head, box(.04, .035, .02), m.socket, "socket", (s * .04, .115, .108)); add(head, box(.012, .012, .01), m.eye, "eye", (s * .04, .115, .118)); }
                add(head, new THREE.SphereGeometry(.128, 6, 3, 0, PI * 2, 0, PI / 2), m.iron, "helm_cap", (0, .12, 0)); add(head, box(.025, .11, .02), m.iron, "helm_nasal", (0, .11, .125));
                var sh = grp(rig["foreL"], "shield", (.06, -.2, 0));
                add(sh, new THREE.CylinderGeometry(.25, .25, .03, 8), m.wood, "shield_board", (0, 0, 0), (0, 0, PI / 2)); lump(sh, (.03, 0, 0), .06, (.6, 1, 1), m.iron, "shield_boss"); add(sh, new THREE.TorusGeometry(.25, .016, 3, 8), m.iron, "shield_rim", (0, 0, 0), (0, PI / 2, 0));
                var sp = grp(rig["handR"], "spear");
                seg(sp, (0, 0, -1), (0, 0, 1), .016, .016, m.wood, "spear_shaft", 5); point(sp, (0, 0, 1), (0, 0, 1), .04, .26, m.iron, "spear_head"); add(sp, box(.01, .12, .14), m.cloth, "spear_pennant", (0, -.07, .88));
                return new MobAnim
                {
                    idle = (t) => { double rattle = S(t * .7) > .6 ? S(t * 22) * .03 : 0; R("foreR", -1.45 + .03 * S(t * 1.2)); R("torso", .015 * S(t * 1.2), .05 * S(t * .5)); R("head", 0, .25 * S(t * .5), rattle); R("armL", -.15); R("foreL", -.9 + rattle); },
                    attack = (t) =>
                    {
                        double u = t % 2.2; double K(params (double, double)[] p) => kf(u, p); double th = K((0, 0), (.85, 0), (1, 1), (1.4, 1), (2.1, 0)), dr = K((0, 0), (.6, 1), (.85, 1), (1, 0));
                        R("armR", K((0, 0), (.6, .35), (.85, .4), (1, -1.3), (1.4, -1.3), (2.1, 0))); R("foreR", K((0, -1.45), (.6, -1.7), (.85, -1.75), (1, -.1), (1.4, -.1), (2.1, -1.45))); R("handR", K((0, 0), (.6, 1.35), (.85, 1.35), (1, 1.4), (1.4, 1.4), (2.1, 0)));
                        R("torso", .3 * th - .1 * dr, .35 * th - .4 * dr); R("head", -.2 * th, -.2 * th + .3 * dr); R("armL", -.6 - .2 * th); R("foreL", -1.1);
                        M("hips", 0, -.07 * th, .16 * th - .05 * dr); R("legL", -.5 * th); R("kneeL", .45 * th); R("legR", .35 * th);
                    },
                };
            },

            ["ghoul"] = (k, root) =>
            {
                var mk = k.mk; var add = k.add; var box = k.box; var lump = k.lump; var seg = k.seg; var point = k.point; var rig = k.rig; var R = k.R; var M = k.M;
                var m = new { skin = mk("ghoul_skin", 0x9aa08a), dark = mk("ghoul_skin_dark", 0x5e6656), rag = mk("ghoul_rag_cloth", 0x40382e, .95), claw = mk("ghoul_claw", 0x2a261f, .5), mouth = mk("ghoul_mouth", 0x1a0808, 1), eye = mk("ghoul_eye", 0xd0ff90, .4, 0, 0x6adf20, 3), tooth = mk("ghoul_tooth", 0xd8d0a8, .6) };
                double T = .6; var hm = humanoid(k, root, new HumanoidOptions { L = .72, T = T, SW = .21, HW = .1, A = .92, HR = .115, lr = .055, ar = .042, tw = .36, td = .2, hunch = .7, neck = .08, skin = m.skin, shin = m.dark, foot = m.dark, fore = m.dark }); var torso = hm.torso; var head = hm.head; var hips = hm.hips;
                foreach (var s in new[] { "L", "R" }) { rig["leg" + s].rotation.x = -.5; rig["knee" + s].rotation.x = .9; rig["arm" + s].rotation.x -= .3; rig["fore" + s].rotation.x = -.5; }
                for (int i = 0; i < 3; i++) foreach (double s in new double[] { -1, 1 }) add(torso, box(.13, .018, .02), m.dark, "rib_line", (s * .08, .3 + i * .08, .1 + i * .012), (0, 0, -s * .25));
                for (int i = 0; i < 6; i++) lump(torso, (0, .08 + i * .095, -.1 - (i > 2 ? .012 : 0)), .035, (1, 1, 1), m.dark, "spine_knob");
                add(hips, box(.26, .26, .02), m.rag, "rag_front", (.02, -.1, .11), (-.1, 0, .08)); add(hips, box(.24, .3, .02), m.rag, "rag_back", (-.02, -.12, -.1), (.1, 0, -.06));
                add(head, box(.11, .07, .05), m.mouth, "mouth", (0, .035, .1)); add(head, box(.12, .035, .1), m.dark, "jaw", (0, -.02, .07), (.35, 0, 0)); add(head, box(.03, .03, .02), m.mouth, "nose_slit", (0, .1, .12));
                foreach (double s in new double[] { -1, 1 }) { add(head, box(.045, .03, .02), m.mouth, "socket", (s * .045, .14, .11)); add(head, box(.018, .018, .01), m.eye, "eye", (s * .045, .14, .121)); point(head, (s * .11, .12, 0), (s, .2, -.4), .025, .08, m.dark, "ear", 3); point(head, (s * .03, .065, .12), (0, -1, 0), .01, .035, m.tooth, "fang"); }
                foreach (var sd in new[] { "L", "R" }) for (int i = -1; i <= 1; i++) point(rig["hand" + sd], (i * .028, -.03, .015), (i * .25, -1, .3), .014, .14, m.claw, "claw");
                return new MobAnim
                {
                    idle = (t) => { double b = S(t * 1.3); R("torso", .04 * b, .08 * S(t * .6)); R("head", -.05 * b, .3 * S(t * .8), .1 * S(t * 2.3)); R("armL", .08 * S(t * 1.3 + 1)); R("armR", .08 * b); R("foreL", .1 * S(t * 3.1) * (S(t * .9) > .5 ? 1 : 0)); M("hips", .015 * S(t * .6), .01 * b); },
                    attack = (t) =>
                    {
                        double u = t % 2; double K(params (double, double)[] p) => kf(u, p); Func<double, double> sw = (d) => kf(u - d, new (double, double)[] { (0, 0), (.55, -2.3), (.75, -2.4), (.92, -.55), (1.25, -.4), (1.8, 0) }); double lu = K((0, 0), (.75, -.3), (.95, 1), (1.3, 1), (1.9, 0));
                        R("armR", sw(0), 0, .2 * lu); R("armL", sw(.14), 0, -.2 * lu); R("foreR", -.3 - .5 * lu); R("foreL", -.3 - .5 * lu);
                        R("torso", K((0, 0), (.6, -.45), (.75, -.5), (.95, .25), (1.3, .2), (1.9, 0))); R("head", K((0, 0), (.6, -.2), (.95, .25), (1.9, 0))); M("hips", 0, .04 * lu, .2 * lu); R("legL", -.3 * Math.max(0, lu)); R("kneeL", .2 * Math.max(0, lu));
                    },
                };
            },

            ["spider"] = (k, root) =>
            {
                var mk = k.mk; var lump = k.lump; var seg = k.seg; var point = k.point; var grp = k.grp; var ball = k.ball; var rig = k.rig; var R = k.R; var M = k.M;
                var m = new { body = mk("spider_carapace", 0x2c2632, .6), abd = mk("spider_abdomen", 0x3d313f, .7), mark = mk("spider_marking", 0xa3221c, .7), leg = mk("spider_leg", 0x1f1b22, .6), joint = mk("spider_joint", 0x554659, .7), hair = mk("spider_hair", 0x5c5060, 1), fang = mk("spider_fang", 0xcfc5a0, .4), eye = mk("spider_eye", 0xff6a50, .3, 0, 0xff2010, 3) };
                var body = rig["body"] = grp(root, "body", (0, .78, 0));
                lump(body, (0, .08, -.74), .52, (1, .85, 1.25), m.abd, "abdomen"); lump(body, (0, .44, -.62), .12, (1, .4, 1.7), m.mark, "abdomen_mark"); lump(body, (0, .38, -1.02), .09, (1.3, .4, 1), m.mark, "abdomen_mark2");
                for (int i = 0; i < 7; i++) { double a = i * 2.4, r = .25 + (i % 3) * .08; point(body, (S(a) * r, .42 - r * .25, -.78 + C(a) * r * 1.2), (S(a) * .5, 1, C(a) * .5 - .3), .035, .16, m.hair, "abdomen_bristle", 3); }
                point(body, (0, -.02, -1.34), (0, -.3, -1), .07, .18, m.joint, "spinneret");
                lump(body, (0, 0, .05), .32, (1.1, .75, 1.2), m.body, "thorax");
                var head = rig["head"] = grp(body, "head", (0, -.02, .42));
                lump(head, (0, 0, 0), .2, (1.1, .85, 1), m.body, "head_block");
                foreach (double s in new double[] { -1, 1 })
                {
                    foreach (var (x, y, z, r) in new (double, double, double, double)[] { (.05, .1, .14, .035), (.125, .07, .1, .028), (.06, .03, .17, .02), (.16, .01, .05, .02) }) ball(head, (s * x, y, z), r, m.eye, "eye");
                    var f = rig["fang" + (s < 0 ? "R" : "L")] = grp(head, "fang_" + (s < 0 ? "R" : "L"), (s * .07, -.08, .13));
                    seg(f, (0, 0, 0), (0, -.12, .06), .045, .035, m.body, "chelicera"); point(f, (0, -.12, .06), (-s * .3, -1, .1), .03, .17, m.fang, "fang_tip");
                    seg(head, (s * .14, -.06, .1), (s * .18, -.2, .28), .03, .02, m.leg, "pedipalp");
                    // [-1.05, -.4, .25, .9].forEach((a, i) => { .. })
                    var legAngles = new double[] { -1.05, -.4, .25, .9 };
                    for (int i = 0; i < legAngles.Length; i++)
                    {
                        double a = legAngles[i];
                        string sd = (s < 0 ? "R" : "L") + i; double ls = new double[] { 1.1, .95, .95, 1.15 }[i]; var leg = rig["leg" + sd] = grp(body, "leg_" + sd, (s * .24, 0, new double[] { .22, .08, -.06, -.2 }[i]), (0, s * a, 0));
                        seg(leg, (0, 0, 0), (s * .7 * ls, .48, 0), .06, .045, m.leg, "femur_" + sd); lump(leg, (s * .7 * ls, .48, 0), .07, (1, 1, 1), m.joint, "knee_" + sd);
                        var tib = rig["tib" + sd] = grp(leg, "tibia_" + sd, (s * .7 * ls, .48, 0)); seg(tib, (0, 0, 0), (s * .5 * ls, -1.22, 0), .045, .014, m.leg, "tibia_seg_" + sd);
                    }
                }
                Action<Action<string, double, int>> legs = (f) => { foreach (double s in new double[] { -1, 1 }) for (int i = 0; i < 4; i++) f((s < 0 ? "R" : "L") + i, s, i); };
                return new MobAnim
                {
                    idle = (t) => { M("body", 0, .025 * S(t * 1.4)); legs((n, s, i) => { R("leg" + n, 0, .03 * S(t * .8 + i), s * .03 * S(t * 1.4)); if (i == 0) R("tib" + n, 0, 0, s * .12 * Math.max(0, S(t * 1.1 + s))); }); R("fangL", .15 * S(t * 3)); R("fangR", .15 * S(t * 3 + 1)); R("head", .04 * S(t * .9), .1 * S(t * .6)); },
                    attack = (t) =>
                    {
                        double u = t % 2.4; double K(params (double, double)[] p) => kf(u, p); double rear = K((0, 0), (.8, 1), (1, 1.1), (1.15, -.5), (1.5, -.4), (2.3, 0)), lift = K((0, 0), (.8, .75), (1, .8), (1.15, -.1), (2.3, 0));
                        rig["body"].rotation.x -= .45 * rear; M("body", 0, K((0, 0), (.8, .15), (1.15, -.08), (2.3, 0)), K((0, 0), (.8, -.25), (1, -.28), (1.15, .7), (1.5, .6), (2.3, 0)));
                        legs((n, s, i) => { if (i < 2) { R("leg" + n, 0, 0, s * lift * (i != 0 ? .5 : 1)); R("tib" + n, 0, 0, -s * lift * .5); } else R("leg" + n, 0, 0, -s * .2 * rear); });
                        double bite = K((0, 0), (.8, -.5), (1.05, -.55), (1.18, .35), (2.3, 0)); R("fangL", bite); R("fangR", bite);
                    },
                };
            },

            ["wolf"] = (k, root) =>
            {
                var mk = k.mk; var add = k.add; var box = k.box; var lump = k.lump; var seg = k.seg; var point = k.point; var grp = k.grp; var rig = k.rig; var R = k.R; var M = k.M;
                var m = new { fur = mk("wolf_fur", 0x55504a, 1), dark = mk("wolf_fur_dark", 0x2f2b27, 1), light = mk("wolf_fur_light", 0x8a8376, 1), nose = mk("wolf_nose", 0x141210, .5), tooth = mk("wolf_tooth", 0xe0d8b8, .5), eye = mk("wolf_eye", 0xffd060, .3, 0, 0xff8a10, 3), mouth = mk("wolf_mouth", 0x5a1a16, .8) };
                var body = rig["body"] = grp(root, "body", (0, .88, 0));
                lump(body, (0, .05, .38), .36, (.95, 1.15, 1.2), m.fur, "chest"); seg(body, (0, 0, .3), (0, -.02, -.55), .3, .22, m.fur, "barrel", 7); lump(body, (0, -.02, -.6), .27, (.95, 1.05, 1.1), m.fur, "haunch"); lump(body, (0, -.17, .1), .2, (.9, .6, 1.8), m.light, "belly");
                for (int i = 0; i < 7; i++) point(body, (0, .4 - i * .045, .5 - i * .17), (0, 1, -.7), .075, .22 - .015 * i, i % 2 != 0 ? m.dark : m.fur, "mane_tuft", 3);
                var neck = rig["neck"] = grp(body, "neck", (0, .2, .62));
                seg(neck, (0, 0, 0), (0, .14, .3), .22, .15, m.fur, "neck_seg"); lump(neck, (0, -.04, .08), .21, (1.15, 1, 1), m.dark, "ruff");
                var head = rig["head"] = grp(neck, "head", (0, .16, .34), (.25, 0, 0));
                lump(head, (0, 0, 0), .17, (1.05, .95, 1.1), m.fur, "head_block"); seg(head, (0, -.02, .08), (0, -.05, .4), .1, .055, m.light, "snout", 5); add(head, box(.05, .04, .04), m.nose, "nose", (0, -.03, .41));
                var jaw = rig["jaw"] = grp(head, "jaw", (0, -.09, .08));
                add(jaw, box(.1, .035, .3), m.dark, "jaw_lower", (0, 0, .15)); add(jaw, box(.07, .01, .24), m.mouth, "tongue", (0, .02, .14));
                foreach (double s in new double[] { -1, 1 })
                {
                    string sd = s < 0 ? "R" : "L";
                    point(jaw, (s * .04, .015, .27), (0, 1, 0), .012, .05, m.tooth, "fang_lower"); point(head, (s * .045, -.07, .33), (0, -1, 0), .014, .07, m.tooth, "fang_upper");
                    point(head, (s * .1, .12, -.04), (s * .3, 1, -.2), .06, .19, m.dark, "ear", 3); add(head, box(.04, .025, .02), m.eye, "eye", (s * .085, .045, .13), (0, s * .5, 0));
                    var f = rig["legF" + sd] = grp(body, "foreleg_" + sd, (s * .2, -.08, .42));
                    lump(f, (0, 0, 0), .13, (.8, 1.2, 1), m.fur, "shoulder"); seg(f, (0, 0, 0), (0, -.4, -.04), .1, .065, m.fur, "foreleg_upper");
                    var f2 = rig["lowF" + sd] = grp(f, "foreleg_low_" + sd, (0, -.4, -.04)); seg(f2, (0, 0, 0), (0, -.38, .05), .06, .045, m.dark, "foreleg_lower"); add(f2, box(.12, .07, .19), m.dark, "paw", (0, -.4, .1));
                    var h = rig["legB" + sd] = grp(body, "hindleg_" + sd, (s * .19, -.06, -.62));
                    lump(h, (0, -.05, 0), .2, (.7, 1.3, 1.1), m.fur, "thigh"); seg(h, (0, -.1, 0), (0, -.4, .12), .11, .07, m.fur, "hindleg_upper");
                    var h2 = rig["lowB" + sd] = grp(h, "hindleg_low_" + sd, (0, -.4, .12)); seg(h2, (0, 0, 0), (0, -.2, -.2), .065, .05, m.dark, "hock"); seg(h2, (0, -.2, -.2), (0, -.43, -.15), .05, .045, m.dark, "hindleg_lower"); add(h2, box(.12, .07, .19), m.dark, "paw", (0, -.45, -.08));
                }
                var tail = rig["tail"] = grp(body, "tail", (0, .08, -.85), (-.5, 0, 0));
                seg(tail, (0, 0, 0), (0, 0, -.4), .09, .11, m.fur, "tail_base"); point(tail, (0, 0, -.38), (0, 0, -1), .11, .3, m.dark, "tail_tip", 5);
                return new MobAnim
                {
                    idle = (t) => { double b = S(t * 1.5); M("body", 0, .012 * b); R("neck", .05 * b); R("head", .04 * b, .22 * S(t * .5)); R("tail", .05 * b, .35 * S(t * 2.2)); R("jaw", .14 + .08 * S(t * 5)); },
                    attack = (t) =>
                    {
                        double u = t % 2.4; double K(params (double, double)[] p) => kf(u, p); double cr = K((0, 0), (.6, 1), (.75, 1), (.9, 0)), air = K((.75, 0), (.95, 1), (1.15, 1), (1.35, 0)), fw = K((.75, 0), (1.2, 1), (1.6, 1), (2.3, 0));
                        M("body", 0, -.16 * cr + .32 * air, 1.1 * fw - .1 * cr); rig["body"].rotation.x += .14 * cr - .45 * air + .12 * K((1.15, 0), (1.4, 1), (1.8, 0));
                        foreach (var s in new[] { "L", "R" }) { R("legF" + s, .45 * cr - 1.15 * air); R("lowF" + s, -.9 * cr + .3 * air); R("legB" + s, -.35 * cr + .9 * air); R("lowB" + s, .5 * cr - .3 * air); }
                        R("neck", -.2 * cr - .1 * air); R("jaw", .1 + .7 * K((.7, 0), (.95, 1), (1.2, 1), (1.32, 0))); R("tail", .5 * air);
                    },
                };
            },

            ["knight"] = (k, root) =>
            {
                var mk = k.mk; var add = k.add; var box = k.box; var lump = k.lump; var seg = k.seg; var point = k.point; var grp = k.grp; var rig = k.rig; var R = k.R; var M = k.M;
                var m = new { plate = mk("fallen_plate", 0x3b3942, .5, .4), plate2 = mk("fallen_plate_dark", 0x25242b, .5, .4), trim = mk("fallen_trim", 0x54495c, .5, .4), glow = mk("blight_glow", 0xd0a0ff, .3, 0, 0x8a30ff, 4), crystal = mk("blight_crystal", 0xb080f0, .2, 0, 0x7a28e0, 2), cape = mk("fallen_cape_cloth", 0x2e182a, .95), under = mk("fallen_under_cloth", 0x18161a, .95), blade = mk("fallen_blade", 0x5c5966, .4, .4), grip = mk("fallen_grip_leather", 0x2a1c18, .9) };
                double T = .72; var hm = humanoid(k, root, new HumanoidOptions { L = .98, T = T, SW = .34, HW = .14, A = .76, HR = .13, lr = .1, ar = .085, tw = .56, td = .34, skin = m.plate, leg = m.plate2, shin = m.plate, foot = m.plate2, arm = m.under, fore = m.plate, hand = m.plate2 }); var torso = hm.torso; var head = hm.head; var hips = hm.hips;
                lump(torso, (0, .5, .08), .26, (1.2, 1, .7), m.plate2, "breastplate");
                add(torso, box(.02, .17, .012), m.glow, "blight_crack", (.03, .52, .245), (0, 0, .4)); add(torso, box(.02, .13, .012), m.glow, "blight_crack2", (-.03, .4, .24), (0, 0, -.5)); add(torso, box(.016, .08, .012), m.glow, "blight_crack3", (.07, .62, .23), (0, 0, -.7));
                add(hips, box(.5, .1, .34), m.trim, "fauld", (0, .05, 0)); add(hips, box(.3, .5, .02), m.under, "back_skirt", (0, -.22, -.17), (.08, 0, 0));
                foreach (double s in new double[] { -1, 1 })
                {
                    string sd = s < 0 ? "R" : "L";
                    add(hips, box(.17, .28, .04), m.plate, "tasset", (s * .14, -.14, .18), (-.15, 0, s * .1)); lump(rig["knee" + sd], (0, 0, .05), .1, (1, 1.1, .8), m.trim, "knee_cop");
                    var pa = grp(rig["arm" + sd], "pauldron_" + sd, (s * .04, .06, 0), (0, 0, -s * .25));
                    lump(pa, (0, 0, 0), .2, (1.15, .7, 1.15), m.plate2, "pauldron_plate"); add(pa, box(.34, .03, .34), m.trim, "pauldron_rim", (0, -.07, 0)); point(pa, (s * .08, .08, 0), (s * .6, 1, 0), .04, .2, m.trim, "pauldron_spike");
                    seg(rig["fore" + sd], (0, -.05, 0), (0, -.3, 0), .1, .075, m.trim, "gauntlet_cuff");
                    seg(head, (s * .15, .24, 0), (s * .29, .33, .02), .045, .035, m.trim, "horn_base", 5); seg(head, (s * .29, .33, .02), (s * .31, .52, .07), .035, .008, m.trim, "horn_tip", 5);
                }
                foreach (var (x, y, z, h) in new (double, double, double, double)[] { (.02, .12, .02, .2), (.1, .1, -.04, .14), (-.04, .1, -.08, .12) }) point(rig["armL"], (x + .04, y, z), (x * 3, 1, z * 2), .035, h, m.crystal, "blight_shard", 4);
                add(head, new THREE.CylinderGeometry(.16, .175, .3, 6), m.plate2, "helm", (0, .13, 0), (0, PI / 6, 0)); add(head, new THREE.ConeGeometry(.16, .08, 6), m.plate, "helm_cap", (0, .32, 0), (0, PI / 6, 0));
                add(head, box(.16, .024, .02), m.glow, "visor_slit", (0, .17, .145)); add(head, box(.02, .12, .02), m.glow, "visor_breath", (0, .09, .148));
                var cape = rig["cape"] = grp(torso, "cape", (0, T * .93, -.2));
                // [1.2, 1.36, 1.1, 1.42, 1.16].forEach((len, i) => ..)
                { var lens = new double[] { 1.2, 1.36, 1.1, 1.42, 1.16 }; for (int i = 0; i < lens.Length; i++) { double len = lens[i]; add(cape, box(.15, len, .015), m.cape, "cape_strip_" + i, ((i - 2) * .14, -len / 2, -.02 * (i % 2)), (.12, 0, (i - 2) * .025)); } }
                var sw = grp(rig["handR"], "greatsword");
                seg(sw, (0, 0, -.22), (0, 0, .1), .022, .022, m.grip, "sword_grip"); lump(sw, (0, 0, -.25), .045, (1, 1, 1), m.trim, "sword_pommel"); add(sw, box(.36, .05, .05), m.trim, "sword_guard", (0, 0, .12));
                add(sw, box(.1, .025, 1.3), m.blade, "sword_blade", (0, 0, .8)); point(sw, (0, 0, 1.45), (0, 0, 1), .05, .16, m.blade, "sword_tip").scale.set(1, 1, .25); add(sw, box(.02, .028, .8), m.glow, "sword_rune", (0, 0, .7));
                return new MobAnim
                {
                    idle = (t) => { double b = S(t * 1.1); m.glow.emissiveIntensity = 3.5 + 1.5 * S(t * 2); R("torso", .02 * b, .03 * S(t * .4)); R("head", -.02 * b, .1 * S(t * .35)); R("armR", -.2 + .02 * b); R("foreR", -1 + .04 * b); R("foreL", -.2); R("cape", .04 * S(t * .9), 0, .02 * S(t * .6)); },
                    attack = (t) =>
                    {
                        // (`out` is a C# keyword: the JS local `out` is `out_` here)
                        double u = t % 2.8; double K(params (double, double)[] p) => kf(u, p); double tw = K((0, 0), (.9, -1), (1.15, -1.05), (1.4, .9), (1.9, .8), (2.7, 0)), out_ = K((0, 0), (.9, 1), (1.9, .8), (2.7, 0));
                        m.glow.emissiveIntensity = 3.5 + 4 * K((0, 0), (1.15, 1), (1.5, 1), (2.7, 0));
                        R("torso", K((0, 0), (1.15, -.1), (1.4, .18), (2.7, 0)), tw); R("head", 0, -tw * .6); R("armR", -.2 - .1 * out_, 0, -1.25 * out_); R("foreR", K((0, -1), (.9, -.5), (1.4, -.15), (1.9, -.2), (2.7, -1)));
                        R("armL", .3 * out_, 0, .5 * out_); R("foreL", -.6 * out_); R("cape", .15 + .3 * Math.abs(tw), 0, -tw * .2); M("hips", 0, -.07 * out_); R("legL", -.25 * out_, 0, .12 * out_); R("legR", .2 * out_, 0, -.12 * out_); R("kneeL", .25 * out_); R("kneeR", .1 * out_);
                    },
                };
            },

            ["imp"] = (k, root) =>
            {
                var mk = k.mk; var add = k.add; var box = k.box; var lump = k.lump; var seg = k.seg; var point = k.point; var grp = k.grp; var ball = k.ball; var tri = k.tri; var rig = k.rig; var R = k.R; var M = k.M;
                var m = new { skin = mk("imp_skin", 0xb53a2a), dark = mk("imp_skin_dark", 0x7a2218), belly = mk("imp_skin_belly", 0xd46a45), horn = mk("imp_horn", 0x2a1c18, .5), wing = mk("imp_wing_membrane", 0x6a1f22, .9), tooth = mk("imp_tooth", 0xf0e6c8, .5), eye = mk("imp_eye", 0xfff07a, .3, 0, 0xffd020, 3), fire = mk("imp_fire", 0xffb040, .3, 0, 0xff6a10, 4), core = mk("imp_fire_core", 0xfff0b0, .3, 0, 0xffd060, 5) };
                var hm = humanoid(k, root, new HumanoidOptions { L = .27, T = .3, SW = .14, HW = .06, A = .34, HR = .125, lr = .04, ar = .03, tw = .25, td = .18, hunch = .12, neck = .02, skin = m.skin, shin = m.dark, foot = m.dark, fore = m.dark }); var torso = hm.torso; var head = hm.head; var hips = hm.hips;
                lump(torso, (0, .1, .06), .1, (1.1, 1, .9), m.belly, "belly");
                add(head, box(.13, .022, .02), m.tooth, "grin", (0, .05, .115)); point(head, (0, .09, .12), (0, -.1, 1), .02, .05, m.dark, "nose");
                foreach (double s in new double[] { -1, 1 })
                {
                    string sd = s < 0 ? "R" : "L";
                    point(head, (s * .07, .2, .02), (s * .5, 1, -.1), .03, .15, m.horn, "horn", 5); point(head, (s * .11, .12, 0), (s, .25, -.2), .04, .17, m.skin, "ear", 3); add(head, box(.05, .028, .02), m.eye, "eye", (s * .05, .135, .112), (0, 0, s * .35));
                    var w = rig["wing" + sd] = grp(torso, "wing_" + sd, (s * .05, .24, -.1)); var P = new V3[] { (0, 0, 0), (s * .22, .2, -.05), (s * .52, .12, -.08), (s * .36, -.12, -.07), (s * .14, -.13, -.03) };
                    seg(w, P[0], P[1], .014, .01, m.dark, "wing_arm", 4); seg(w, P[1], P[2], .01, .005, m.dark, "wing_finger", 4); seg(w, P[1], P[3], .008, .004, m.dark, "wing_finger2", 4);
                    add(w, tri(P, new[] { 0, 1, 4, 1, 3, 4, 1, 2, 3 }), m.wing, "wing_membrane_" + sd);
                    rig["leg" + sd].rotation.x = -.35; rig["knee" + sd].rotation.x = .7;
                }
                var tail = rig["tail"] = grp(hips, "tail", (0, 0, -.08));
                seg(tail, (0, 0, 0), (0, -.1, -.16), .025, .02, m.skin, "tail_0", 5); seg(tail, (0, -.1, -.16), (0, -.03, -.3), .02, .014, m.skin, "tail_1", 5); seg(tail, (0, -.03, -.3), (0, .11, -.36), .014, .01, m.skin, "tail_2", 5); point(tail, (0, .11, -.36), (0, 1, -.3), .04, .08, m.dark, "tail_barb", 3);
                var bolt = rig["bolt"] = grp(root, "firebolt", (-.14, .6, .47)); bolt.visible = false;
                ball(bolt, (0, 0, 0), .07, m.fire, "firebolt_flame"); ball(bolt, (0, 0, .01), .04, m.core, "firebolt_core"); point(bolt, (0, 0, -.04), (0, .2, -1), .05, .16, m.fire, "firebolt_trail", 5);
                Action<double> fly = (t) => { M("hips", 0, .04 * S(t * 2.2)); double f = .5 * S(t * 11); R("wingL", 0, .3 * f, f); R("wingR", 0, -.3 * f, -f); R("tail", .15 * S(t * 1.7), .3 * S(t * 1.3)); R("legL", .1 * S(t * 2.2)); R("legR", .1 * S(t * 2.2 + 1)); };
                return new MobAnim
                {
                    idle = (t) => { fly(t); R("head", 0, .3 * S(t * .9), .12 * S(t * 1.4)); R("armL", -.3, 0, .2); R("foreL", -1 + .2 * S(t * 3)); R("armR", -.3, 0, -.2); R("foreR", -1 + .2 * S(t * 3 + 2)); },
                    attack = (t) =>
                    {
                        fly(t); double u = t % 2.2; double K(params (double, double)[] p) => kf(u, p); double cast = K((0, 0), (.5, 1), (1.2, 1.05), (1.35, .8), (2.1, 0)), sc = K((.4, .05), (1.2, 1.3), (1.3, 1));
                        R("armR", -1.5 * cast, 0, -.1); R("foreR", -.1); R("armL", .5 * cast, 0, .4); R("foreL", -.8); R("torso", K((0, 0), (1.2, -.15), (1.35, .15), (2.1, 0)), .2 * cast); R("head", 0, -.2 * cast);
                        rig["bolt"].visible = u > .4 && u < 1.9; rig["bolt"].scale.setScalar(sc); rig["bolt"].rotation.z = t * 6; M("bolt", 0, .04 * S(t * 2.2), u > 1.3 ? (u - 1.3) * 9 : 0);
                    },
                };
            },

            ["slime"] = (k, root) =>
            {
                var mk = k.mk; var add = k.add; var box = k.box; var lump = k.lump; var seg = k.seg; var grp = k.grp; var ball = k.ball; var rig = k.rig; var R = k.R;
                var m = new { gel = mk("slime_gel", 0x86b830, .25), core = mk("slime_core", 0x4d7a1c, .5), bone = mk("slime_bone", 0xd8cfae, .7), pus = mk("slime_pustule", 0xc8d24a, .4), puddle = mk("slime_puddle", 0x4a6a1e, .4), white = mk("slime_eye_white", 0xe8e6c8, .4), pupil = mk("slime_pupil", 0x14180a, .4), iron = mk("slime_iron_rusted", 0x6b5646, .7, .4), acid = mk("slime_acid", 0xd8ff70, .3, 0, 0x90ff20, 3) };
                // Object.assign(m.gel, { transparent: true, opacity: .8, side: THREE.FrontSide });
                m.gel.transparent = true; m.gel.opacity = .8; m.gel.side = THREE.FrontSide;
                add(root, new THREE.CylinderGeometry(.74, .8, .02, 9), m.puddle, "puddle", (0, .01, 0)); add(root, new THREE.CylinderGeometry(.16, .19, .016, 6), m.puddle, "puddle_drip", (.78, .008, .42)); add(root, new THREE.CylinderGeometry(.1, .12, .016, 6), m.puddle, "puddle_drip2", (-.7, .008, -.55));
                var blob = rig["blob"] = grp(root, "blob");
                lump(blob, (0, .26, -.02), .3, (1.2, .7, 1.2), m.core, "slime_core"); lump(blob, (.12, .27, .12), .1, (1, 1.05, 1.1), m.bone, "eaten_skull", (0, .5, .3)); add(blob, box(.09, .04, .07), m.bone, "eaten_jaw", (.16, .2, .18), (0, .5, .3));
                seg(blob, (-.25, .16, .1), (-.02, .3, -.2), .02, .02, m.bone, "eaten_bone", 5); seg(blob, (.05, .12, -.25), (.3, .2, -.1), .018, .018, m.bone, "eaten_bone2", 5);
                seg(blob, (-.18, .32, -.1), (-.32, .7, -.22), .018, .018, m.iron, "stuck_dagger_grip", 5); add(blob, box(.12, .025, .03), m.iron, "stuck_dagger_guard", (-.27, .56, -.18), (0, 0, .35));
                var g = new THREE.IcosahedronGeometry(.62, 1); var p = g.attributes.position;
                for (int i = 0; i < p.count; i++) p.setY(i, Math.max(p.getY(i), -.22) + .22);
                add(blob, g, m.gel, "slime_body", (0, 0, 0), (0, 0, 0), (1, .78, 1));
                foreach (double s in new double[] { -1, 1 }) { ball(blob, (s * .15, .41, .46), .075, m.white, "eye"); ball(blob, (s * .15, .4, .52), .036, m.pupil, "pupil"); }
                lump(blob, (0, .2, .55), .08, (1.7, .5, .5), m.pupil, "mouth");
                foreach (var (a, e, r) in new (double, double, double)[] { (.9, .5, .09), (2.2, .8, .07), (3.6, .35, .1), (4.9, .7, .06), (5.6, .2, .08), (1.6, 1.2, .06), (0, 1.25, .05) }) lump(blob, (.6 * C(e) * S(a), (.6 * S(e) + .22) * .78, .6 * C(e) * C(a)), r, (1, .8, 1), m.pus, "pustule");
                var glob = rig["glob"] = grp(root, "acid_glob", (0, .5, .55)); glob.visible = false;
                ball(glob, (0, 0, 0), .09, m.acid, "acid_drop"); ball(glob, (.03, -.02, -.12), .05, m.acid, "acid_drop2"); ball(glob, (-.03, .02, -.2), .03, m.acid, "acid_drop3");
                Action<double> sq = (sy) => { double w = 1 / Math.sqrt(sy); rig["blob"].scale.set(w, sy, w); };
                return new MobAnim
                {
                    idle = (t) => { sq(1 + .07 * S(t * 2.4)); R("blob", .03 * S(t * 1.7), 0, .04 * S(t * 1.3)); },
                    attack = (t) =>
                    {
                        double u = t % 2.4; double K(params (double, double)[] p_) => kf(u, p_); double q = (u - .98) / .9;
                        sq(K((0, 1), (.6, .62), (.8, .58), (1, 1.4), (1.25, .9), (1.5, 1.08), (1.8, 1))); R("blob", K((0, 0), (.8, -.12), (1, .35), (1.4, 0)));
                        rig["glob"].visible = q > 0 && q < 1; if (q > 0) { rig["glob"].position.z += q * 3.2; rig["glob"].position.y += 1.4 * q - 2.1 * q * q; }
                    },
                };
            },

            ["cultist"] = (k, root) =>
            {
                var mk = k.mk; var add = k.add; var box = k.box; var lump = k.lump; var seg = k.seg; var point = k.point; var grp = k.grp; var rig = k.rig; var R = k.R; var M = k.M;
                var m = new { robe = mk("cultist_robe_cloth", 0x55201f, .95), dark = mk("cultist_mantle_cloth", 0x2f1213, .95), leather = mk("cultist_leather", 0x3a2a1c, .9), mask = mk("cultist_mask_bone", 0xd4c8a6, .6), skin = mk("cultist_skin", 0xb08a6a), steel = mk("cultist_steel", 0xa0a6ae, .4, .35), rope = mk("cultist_rope_wrap", 0x8a7448, .95), sigil = mk("cultist_sigil", 0xff8060, .3, 0, 0xff2a10, 2.5), shadow = mk("cultist_hood_shadow", 0x0c0808, 1) };
                double T = .58; var hm = humanoid(k, root, new HumanoidOptions { L = .86, T = T, SW = .21, HW = .09, A = .62, HR = .115, lr = .06, ar = .048, tw = .38, td = .22, hunch = .08, skin = m.skin, torso = m.robe, arm = m.robe, fore = m.leather, leg = m.dark, foot = m.leather }); var torso = hm.torso; var head = hm.head; var hips = hm.hips;
                add(hips, new THREE.CylinderGeometry(.2, .34, .8, 7, 1, true), m.robe, "robe_skirt", (0, -.36, 0));
                add(hips, box(.43, .05, .28), m.rope, "rope_belt", (0, .06, 0)); add(hips, box(.03, .3, .03), m.rope, "rope_end", (.12, -.1, .16), (-.1, 0, .05));
                lump(torso, (0, T * .9, 0), .2, (1.5, .45, 1.1), m.dark, "mantle"); seg(torso, (.18, T * .85, .11), (-.16, .12, .13), .02, .02, m.leather, "bandolier", 4);
                add(torso, box(.055, .055, .01), m.sigil, "sigil", (0, T * .6, .135), (0, 0, PI / 4));
                lump(head, (0, .13, -.05), .15, (1.05, 1.1, 1.1), m.robe, "hood"); point(head, (0, .24, -.1), (0, .4, -1), .09, .22, m.robe, "hood_peak");
                // Mask by Hikari (v3, owner's request): one sculpted bone mask with slanted cut-out eyes, glowing eyes in the dark, war paint and a forehead rune
                // darkness inside the hood: a soft oval, not a box
                add(head, new THREE.SphereGeometry(.08, 10, 8), m.shadow, "hood_void", (0, .1, .055), (0, 0, 0), (1, 1.12, .55));
                {
                    var sh = new THREE.Shape();
                    sh.moveTo(0, .09);
                    sh.bezierCurveTo(.05, .09, .072, .068, .07, .03);
                    sh.bezierCurveTo(.067, -.02, .032, -.06, 0, -.088);
                    sh.bezierCurveTo(-.032, -.06, -.067, -.02, -.07, .03);
                    sh.bezierCurveTo(-.072, .068, -.05, .09, 0, .09);
                    foreach (double s in new double[] { -1, 1 })
                    {
                        // almond eye, inner corner low and outer corner high = an angry stare
                        var e = new THREE.Path();
                        e.moveTo(s * .011, .02);
                        e.quadraticCurveTo(s * .03, .046, s * .056, .042);
                        e.quadraticCurveTo(s * .036, .016, s * .011, .02);
                        sh.holes.Add(e);
                    }
                    var geo = new THREE.ExtrudeGeometry(sh, new THREE.ExtrudeOptions { depth = .012, bevelEnabled = true, bevelThickness = .004, bevelSize = .0035, bevelSegments = 1, curveSegments = 5 });
                    var p = geo.attributes.position;
                    for (int i = 0; i < p.count; i++) { double x = p.getX(i), y = p.getY(i); p.setZ(i, p.getZ(i) - x * x * 6.5 - (y - .01) * (y - .01) * 1.2); }
                    geo.computeVertexNormals();
                    add(head, geo, m.mask, "mask", (0, .1, .124));
                    var paint = mk("cultist_war_paint", 0x7a1410, .8); var eyeGlow = mk("cultist_eye_glow", 0xff3018, .3, 0, 0xff2008, 4);
                    foreach (double s in new double[] { -1, 1 })
                    {
                        add(head, box(.05, .034, .004), m.shadow, "eye_dark", (s * .034, .131, .121), (0, s * .22, s * .25));
                        add(head, new THREE.IcosahedronGeometry(.0075, 0), eyeGlow, "eye_glow", (s * .032, .132, .125));
                        var streak = add(head, box(.007, .05, .004), paint, "war_paint", (s * .036, .085, .14 - .036 * .036 * 6.5 - .0005), (0, s * .24, 0));
                        streak.scale.set(1, 1, 1);
                    }
                    add(head, new THREE.TorusGeometry(.012, .0035, 4, 10), m.sigil, "mask_rune", (0, .162, .139 - .055 * .055 * 1.2), (-.15, 0, 0));
                }
                var dag = grp(rig["handR"], "dagger");
                seg(dag, (0, 0, -.08), (0, 0, .04), .016, .016, m.leather, "dagger_grip", 5); add(dag, box(.1, .025, .025), m.steel, "dagger_guard", (0, 0, .05)); point(dag, (0, 0, .06), (0, 0, 1), .03, .3, m.steel, "dagger_blade").scale.set(1, 1, .3);
                seg(hips, (.2, .04, .05), (.24, -.2, -.02), .025, .015, m.leather, "sheath", 4);
                return new MobAnim
                {
                    idle = (t) => { double b = S(t * 1.5); M("hips", .02 * S(t * .8), .006 * b); R("torso", .015 * b, .08 * S(t * .8)); R("head", 0, .28 * S(t * .6)); R("foreR", -.7 + .05 * b); R("handR", .35 * S(t * 2.5), 0, .3 * S(t * 2.5 + 1)); R("foreL", -.25); },
                    attack = (t) =>
                    {
                        double u = t % 2; double K(params (double, double)[] p) => kf(u, p); double lu = K((0, 0), (.5, -.25), (.7, -.3), (.85, 1), (1.2, .9), (1.9, 0)), L = Math.max(0, lu);
                        R("armR", K((0, 0), (.5, .5), (.7, .55), (.85, -1.35), (1.2, -1.3), (1.9, 0))); R("foreR", K((0, -.7), (.5, -1.9), (.7, -1.9), (.85, -.1), (1.2, -.15), (1.9, -.7))); R("handR", K((0, 0), (.5, 1.3), (.85, 1.45), (1.2, 1.4), (1.9, 0)));
                        R("torso", .3 * L, .38 * lu); R("head", -.2 * L, -.25 * lu); R("armL", .4 * L, 0, .25); R("foreL", -.5);
                        M("hips", 0, -.1 * L, .35 * lu); R("legL", -.65 * L); R("kneeL", .55 * L); R("legR", .5 * L);
                    },
                };
            },
        };

        /// <summary>`root.userData.box = { min: [x, y, z], max: [x, y, z] }` (also used by the props).</summary>
        public class CdBox { public double[] min, max; }

        // PORT: the THREE module argument is dropped. userData holds: "box" (CdBox), "rig" (Dictionary<string, THREE.Object3D>), "update" (Action<string, double>).
        public static THREE.Group buildMob(string id)
        {
            var def = MOBS.Find((d) => d.id == id); var k = kit(); var rig = k.rig;
            var root = new THREE.Group(); root.name = "mob_" + id;
            var body = new THREE.Group(); body.name = id + "_rig"; root.add(body);
            var anim = BUILD[id](k, body);
            Func<THREE.Box3> bounds = () => { var b = new THREE.Box3(); root.updateMatrixWorld(true); root.traverseVisible((o) => { if (o.isMesh) { o.geometry.computeBoundingBox(); b.union(o.geometry.boundingBox.clone().applyMatrix4(o.matrixWorld)); } }); return b; };
            var bb = bounds();
            double top = rig.ContainsKey("skull") ? new THREE.Box3().setFromObject(rig["skull"]).max.y : bb.max.y, s = def.h / (top - bb.min.y);
            body.scale.setScalar(s); body.position.y = -bb.min.y * s + (def.hover ?? 0);
            weather(root, new WeatherOptions { seed = MOBS.IndexOf(def) + 3, dirt = .4, dent = .5, blood = def.blood ?? .1, rust = def.rust ?? 0, ground = .25 });
            bb = bounds();
            var base_ = new Dictionary<string, (THREE.Vector3, THREE.Euler, THREE.Vector3, bool)>(); foreach (var n in rig.Keys) { var o = rig[n]; base_[n] = (o.position.clone(), o.rotation.clone(), o.scale.clone(), o.visible); }
            root.userData["box"] = new CdBox { min = bb.min.toArray(), max = bb.max.toArray() };
            root.userData["rig"] = rig; // (game port) the game adds walking on top of these joints
            root.userData["update"] = (Action<string, double>)((mode, t) => { foreach (var n in rig.Keys) { var o = rig[n]; var b = base_[n]; o.position.copy(b.Item1); o.rotation.copy(b.Item2); o.scale.copy(b.Item3); o.visible = b.Item4; } (anim[mode] ?? anim.idle)(t); });
            return root;
        }
    }
}
