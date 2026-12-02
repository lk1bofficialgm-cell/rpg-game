// Port of web/src/cd/props.ts
// @ts-nocheck
// Owner's Claude Design model code (three-d-stage export), ported as-is. Do not hand-edit: re-export from Claude Design instead.
// Low-poly environment props for Malgrath's world. Flat-shaded, y-up, meters, origin on the ground.
// buildProp(THREE, id) → Group; userData.box = bounds, userData.tris = triangle count.
//
// PORT: same conventions as CdMobKit.cs ([x, y, z] → tuple (x, y, z); `({ seg, add }, root, ..)` → `var seg = k.seg; var add = k.add;`;
// BUILD is a Dictionary of lambdas in the same order; the THREE module argument is dropped).
using System;
using System.Collections.Generic;
using static Embervale.CdWeather;
using static Embervale.CdMobKit;
using V3 = System.ValueTuple<double, double, double>;

namespace Embervale
{
    public static partial class CdProps
    {
        const double PI = Math.PI;
        static double S(double a) { return Math.sin(a); }
        static double C(double a) { return Math.cos(a); }

        public class PropDef { public string id, name, cat; }

        public static readonly List<PropDef> PROPS = new List<PropDef> {
            new PropDef { id = "lime", name = "Lime Tree", cat = "Plants" }, new PropDef { id = "pine", name = "Pine", cat = "Plants" }, new PropDef { id = "dead", name = "Dead Tree", cat = "Plants" },
            new PropDef { id = "bush", name = "Berry Bush", cat = "Plants" }, new PropDef { id = "grass", name = "Grass Tuft", cat = "Plants" }, new PropDef { id = "mushrooms", name = "Mushrooms", cat = "Plants" },
            new PropDef { id = "boulder", name = "Boulder", cat = "Rocks" }, new PropDef { id = "cluster", name = "Rock Cluster", cat = "Rocks" }, new PropDef { id = "stone", name = "Waystone", cat = "Rocks" },
            new PropDef { id = "fence", name = "Rail Fence", cat = "Fences" }, new PropDef { id = "broken", name = "Broken Fence", cat = "Fences" }, new PropDef { id = "palisade", name = "Palisade", cat = "Fences" }, new PropDef { id = "wall", name = "Stone Wall", cat = "Fences" },
            new PropDef { id = "stump", name = "Stump", cat = "Camp" }, new PropDef { id = "log", name = "Fallen Log", cat = "Camp" }, new PropDef { id = "barrel", name = "Barrel", cat = "Camp" }, new PropDef { id = "crate", name = "Crate", cat = "Camp" },
            new PropDef { id = "signpost", name = "Signpost", cat = "Camp" }, new PropDef { id = "campfire", name = "Campfire", cat = "Camp" }, new PropDef { id = "banner", name = "Horde Banner", cat = "Camp" },
        };

        // (mulberry32; the 32-bit wrap-around of `| 0`, Math.imul and `>>> 0` is done in uint)
        static Func<double> rng(int s0)
        {
            uint s = unchecked((uint)s0);
            return () => { unchecked { s = s + 0x6D2B79F5u; uint t = (s ^ (s >> 15)) * (1u | s); t = (t + (t ^ (t >> 7)) * (61u | t)) ^ t; return (t ^ (t >> 14)) / 4294967296.0; } };
        }

        /// <summary>The material table `P` of buildProp.</summary>
        public class Palette
        {
            public THREE.MeshStandardMaterial bark, bark2, @char, cut, plank, wood2,
                lime, lime2, lime3, pine, pine2,
                leaf, leaf2, grass, berry, cap, stem,
                rock, rock2, moss, rune,
                iron, rope, cloth, paint, bone,
                fire, fireCore, ember;
        }
        /// <summary>buildProp's `blob(r, sc, flat = true)`.</summary>
        public delegate THREE.BufferGeometry BlobFn(double r, V3 sc, bool flat = true);

        static readonly Dictionary<string, Action<Kit, THREE.Object3D, Palette, Func<double>, BlobFn>> BUILD = new Dictionary<string, Action<Kit, THREE.Object3D, Palette, Func<double>, BlobFn>>
        {
            ["lime"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var point = k.point; var add = k.add;
                seg(root, (0, 0, 0), (.08, 2.4, 0), .36, .24, P.bark, "trunk", 7);
                for (int i = 0; i < 5; i++) { double a = i / 5.0 * PI * 2 + rnd(); point(root, (S(a) * .2, .3, C(a) * .2), (S(a), -.35, C(a)), .15, .6, P.bark, "root_flare", 4); }
                foreach (var b in new V3[] { (.9, 3.6, .3), (-1, 3.5, -.2), (.1, 3.7, -1), (-.2, 4.2, .8) }) seg(root, (.08, 2.3, 0), b, .14, .07, P.bark, "branch", 5);
                // [[x, y, z, r, c], ..].forEach(([x, y, z, r, c], i) => ..)
                { var crowns = new (double, double, double, double, int)[] { (0, 4.9, 0, 1.9, 0), (1.5, 4.1, .5, 1.3, 1), (-1.4, 4, .6, 1.35, 0), (-.9, 4.2, -1.3, 1.3, 1), (1, 4.3, -1.2, 1.25, 2), (.2, 6, .1, 1.25, 2), (0, 3.9, 1.5, 1.1, 2) }; for (int i = 0; i < crowns.Length; i++) { var (x, y, z, r, c) = crowns[i]; add(root, blob(r, (1, .85, 1), false), new[] { P.lime, P.lime2, P.lime3 }[c], "crown_" + i, (x, y, z)); } }
            },
            ["pine"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var add = k.add;
                seg(root, (0, 0, 0), (0, 7.6, 0), .26, .04, P.bark2, "trunk", 6);
                for (int i = 0; i < 6; i++) { double h = 1.9 - i * .12; add(root, new THREE.ConeGeometry(2 - i * .3, h, 7), i % 2 != 0 ? P.pine : P.pine2, "bough_" + i, (0, 1.4 + i * 1.05 + h / 2, 0), ((rnd() - .5) * .08, rnd() * 6, (rnd() - .5) * .08)); }
            },
            ["dead"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var lump = k.lump;
                seg(root, (0, 0, 0), (.15, 1.6, 0), .3, .2, P.bark2, "trunk_low"); seg(root, (.15, 1.6, 0), (-.1, 3.2, .1), .2, .12, P.bark2, "trunk_high");
                foreach (var (a, b, r1, r2) in new (V3, V3, double, double)[] { ((.15, 1.6, 0), (1.3, 2.6, .2), .1, .05), ((1.3, 2.6, .2), (1.9, 3.6, .1), .05, .015), ((1.3, 2.6, .2), (2.1, 2.5, .6), .04, .01), ((-.1, 3.2, .1), (-1.1, 4.2, -.2), .1, .04), ((-1.1, 4.2, -.2), (-1.3, 5, .2), .04, .01), ((-1.1, 4.2, -.2), (-1.9, 4.3, -.5), .035, .01), ((-.1, 3.2, .1), (.4, 4.6, -.4), .09, .02), ((0, 2.4, .05), (-.8, 2.9, .7), .06, .015) }) seg(root, a, b, r1, r2, P.bark2, "branch", 5);
                lump(root, (.1, 1, .22), .12, (.8, 1.3, .4), P.@char, "hollow");
            },
            ["bush"] = (k, root, P, rnd, blob) =>
            {
                var add = k.add; var ball = k.ball;
                { var bushes = new (double, double, double, double)[] { (0, .5, 0, .55), (.5, .36, .2, .4), (-.45, .34, .25, .42), (.1, .32, -.45, .4) }; for (int i = 0; i < bushes.Length; i++) { var (x, y, z, r) = bushes[i]; add(root, blob(r, (1, .9, 1), false), i % 2 != 0 ? P.leaf2 : P.leaf, "bush_" + i, (x, y, z)); } }
                for (int i = 0; i < 7; i++) { double a = rnd() * 6.3, e = .2 + rnd() * .9; ball(root, (S(a) * C(e) * .6, .45 + S(e) * .5, C(a) * C(e) * .6), .045, P.berry, "berry"); }
            },
            ["grass"] = (k, root, P, rnd, blob) => { var point = k.point; for (int i = 0; i < 11; i++) { double a = rnd() * 6.3, r = rnd() * .22; point(root, (S(a) * r, 0, C(a) * r), (S(a) * .35, 1, C(a) * .35), .035, .3 + rnd() * .4, i % 3 != 0 ? P.grass : P.leaf2, "blade", 3); } },
            ["mushrooms"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var add = k.add; var lump = k.lump;
                foreach (var (x, z, h, r) in new (double, double, double, double)[] { (0, 0, .26, .14), (.16, .08, .15, .09), (-.1, .14, .1, .07) })
                {
                    seg(root, (x, 0, z), (x + .01, h, z), .035, .025, P.stem, "stem", 5); add(root, new THREE.SphereGeometry(r, 6, 3, 0, PI * 2, 0, PI / 2), P.cap, "cap", (x + .01, h - .01, z), (0, 0, 0), (1, .8, 1));
                    for (int i = 0; i < 3; i++) lump(root, (x + .01 + S(i * 2.1) * r * .55, h + r * .5, z + C(i * 2.1) * r * .55), r * .14, (1, .5, 1), P.stem, "cap_spot");
                }
            },
            ["boulder"] = (k, root, P, rnd, blob) => { var add = k.add; add(root, blob(.9, (1.2, .85, 1)), P.rock, "boulder"); add(root, blob(.4, (1, .8, 1.1)), P.rock2, "boulder_small", (1.15, 0, .5)); add(root, blob(.45, (1.4, .3, 1.2)), P.moss, "moss_cap", (-.1, .98, 0)); },
            ["cluster"] = (k, root, P, rnd, blob) => { var add = k.add; var rocks = new V3[] { (0, 0, .5), (.65, .2, .35), (-.55, .3, .3), (.2, -.55, .25), (-.35, -.45, .18) }; for (int i = 0; i < rocks.Length; i++) { var (x, z, r) = rocks[i]; add(root, blob(r, (1, .8 + rnd() * .3, 1)), i % 2 != 0 ? P.rock2 : P.rock, "rock_" + i, (x, 0, z), (0, rnd() * 6, 0)); } },
            ["stone"] = (k, root, P, rnd, blob) =>
            {
                var add = k.add; var box = k.box;
                var g = new THREE.CylinderGeometry(.32, .48, 2.6, 5, 3); var p = g.attributes.position; var memo = new Dictionary<string, double[]>();
                for (int i = 0; i < p.count; i++) { string key = JS.str(Math.round(p.getX(i) * 50)) + "," + JS.str(Math.round(p.getY(i) * 50)) + "," + JS.str(Math.round(p.getZ(i) * 50)); double[] o; if (!memo.TryGetValue(key, out o)) { o = new double[] { (rnd() - .5) * .1, (rnd() - .5) * .1 }; memo[key] = o; } p.setXYZ(i, p.getX(i) + o[0], p.getY(i) + 1.3, p.getZ(i) + o[1]); }
                add(root, g, P.rock2, "waystone", (0, 0, 0), (0, PI / 5, .05)); add(root, blob(.3, (1.3, .35, 1.2)), P.moss, "moss_cap", (-.1, 2.52, 0)); add(root, blob(.28, (1.2, .7, 1)), P.rock, "base_rock", (.5, 0, .25));
                foreach (var (x, y, w, h, r) in new (double, double, double, double, double)[] { (0, 1.75, .04, .34, 0), (.07, 1.82, .04, .2, -.8), (-.02, 1.25, .2, .04, .3), (-.02, 1.12, .04, .26, 0) }) add(root, box(w, h, .08), P.rune, "rune", (x - .09, y, .31 + (2 - y) * .04), (0, 0, r));
            },
            ["fence"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var add = k.add; var box = k.box; var point = k.point;
                foreach (double x in new double[] { -1.1, 1.1 }) { seg(root, (x, 0, 0), (x, 1.15, 0), .08, .07, P.wood2, "post"); point(root, (x, 1.15, 0), (0, 1, 0), .07, .1, P.wood2, "post_cap", 6); }
                add(root, box(2.5, .11, .05), P.plank, "rail_low", (0, .45, .09), (0, 0, .02)); add(root, box(2.5, .11, .05), P.plank, "rail_high", (0, .86, .09), (0, 0, -.025));
                foreach (double x in new double[] { -1.1, 1.1 }) foreach (double y in new double[] { .45, .86 }) add(root, box(.03, .03, .03), P.iron, "nail", (x, y, .12));
            },
            ["broken"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var add = k.add; var box = k.box; var point = k.point;
                seg(root, (-1.1, 0, 0), (-1.22, 1.1, .1), .08, .07, P.wood2, "post_leaning"); seg(root, (1.1, 0, 0), (1.12, .45, 0), .08, .075, P.wood2, "post_stump"); point(root, (1.12, .45, 0), (.2, 1, .1), .07, .22, P.cut, "post_splinter", 3);
                seg(root, (-1.18, .8, .1), (.9, .08, .32), .05, .05, P.plank, "rail_fallen", 4); add(root, box(1.6, .1, .05), P.plank, "rail_ground", (.2, .05, -.4), (PI / 2, 0, .4)); seg(root, (-1.16, .45, .09), (-.3, .5, .12), .05, .05, P.plank, "rail_snapped", 4);
            },
            ["palisade"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var point = k.point; var add = k.add; var box = k.box;
                for (int i = 0; i < 7; i++) { double x = -1.05 + i * .35, h = 2.3 + rnd() * .4; var m = i % 2 != 0 ? P.wood2 : P.bark; seg(root, (x, 0, 0), (x, h, 0), .17, .15, m, "log_" + i, 7); point(root, (x, h, 0), (0, 1, 0), .15, .36, P.cut, "log_tip_" + i, 7); }
                foreach (double y in new double[] { .8, 1.7 }) add(root, box(2.5, .07, .36), P.rope, "lashing", (0, y, 0));
            },
            ["wall"] = (k, root, P, rnd, blob) =>
            {
                var add = k.add; var box = k.box;
                for (int c = 0; c < 3; c++) for (double x = -1.2 + (c % 2) * .2; x < 1.15;) { double w = .4 + rnd() * .3; if (c < 2 || rnd() > .35) add(root, box(w - .03, .3, .42 + rnd() * .08), rnd() > .5 ? P.rock : P.rock2, "block", (x + w / 2, .16 + c * .32, (rnd() - .5) * .05), (0, (rnd() - .5) * .08, (rnd() - .5) * .04)); x += w; }
                add(root, blob(.22, (1.5, .3, 1)), P.moss, "moss", (-.5, .93, 0)); add(root, blob(.2, (1, .8, 1)), P.rock, "fallen_block", (.9, 0, .5));
            },
            ["stump"] = (k, root, P, rnd, blob) =>
            {
                var add = k.add; var point = k.point; var seg = k.seg;
                add(root, new THREE.CylinderGeometry(.36, .46, .5, 8), P.bark, "stump", (0, .25, 0)); add(root, new THREE.CylinderGeometry(.33, .33, .02, 8), P.cut, "cut_face", (0, .505, 0)); add(root, new THREE.CylinderGeometry(.14, .14, .02, 8), P.wood2, "heartwood", (.03, .51, .02));
                for (int i = 0; i < 4; i++) { double a = i * 1.6 + .4; point(root, (S(a) * .3, .22, C(a) * .3), (S(a), -.4, C(a)), .14, .5, P.bark, "root", 4); }
                seg(root, (.42, .2, .1), (.47, .3, .12), .02, .015, P.stem, "shelf_stem", 4); add(root, new THREE.SphereGeometry(.08, 6, 2, 0, PI * 2, 0, PI / 2), P.cap, "shelf_cap", (.47, .29, .12), (0, 0, 0), (1, .6, 1));
            },
            ["log"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var add = k.add;
                seg(root, (-1.1, .3, 0), (1.1, .3, 0), .3, .26, P.bark, "log", 8);
                add(root, new THREE.CylinderGeometry(.27, .27, .02, 8), P.cut, "cut_end", (-1.11, .3, 0), (0, 0, PI / 2)); add(root, new THREE.CylinderGeometry(.23, .23, .02, 8), P.cut, "cut_end2", (1.11, .3, 0), (0, 0, PI / 2));
                seg(root, (.3, .5, 0), (.5, .88, .15), .07, .05, P.bark, "branch_nub", 5); add(root, blob(.25, (1.6, .3, .9)), P.moss, "moss", (-.4, .53, .02));
            },
            ["barrel"] = (k, root, P, rnd, blob) =>
            {
                var add = k.add;
                { var staves = new V3[] { (.34, .28, .15), (.34, .34, .45), (.28, .34, .75) }; for (int i = 0; i < staves.Length; i++) { var (rt, rb, y) = staves[i]; add(root, new THREE.CylinderGeometry(rt, rb, .3, 10), P.plank, "staves_" + i, (0, y, 0)); } }
                foreach (double y in new double[] { .3, .6 }) add(root, new THREE.TorusGeometry(.345, .02, 4, 10), P.iron, "hoop", (0, y, 0), (PI / 2, 0, 0));
                add(root, new THREE.CylinderGeometry(.26, .26, .02, 10), P.wood2, "lid", (0, .88, 0));
            },
            ["crate"] = (k, root, P, rnd, blob) =>
            {
                var add = k.add; var box = k.box;
                add(root, box(.78, .78, .78), P.plank, "crate", (0, .4, 0));
                foreach (double x in new double[] { -1, 1 }) foreach (double z in new double[] { -1, 1 }) add(root, box(.08, .84, .08), P.wood2, "corner", (x * .38, .42, z * .38));
                foreach (double y in new double[] { .04, .8 }) foreach (double s in new double[] { -1, 1 }) { add(root, box(.84, .08, .08), P.wood2, "frame", (0, y, s * .38)); add(root, box(.08, .08, .84), P.wood2, "frame", (s * .38, y, 0)); }
                add(root, box(.98, .07, .02), P.wood2, "brace", (0, .42, .4), (0, 0, PI / 4));
            },
            ["signpost"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var add = k.add; var box = k.box; var point = k.point;
                seg(root, (0, 0, 0), (.03, 2.1, 0), .08, .065, P.wood2, "post");
                add(root, box(.8, .22, .04), P.plank, "board_a", (.22, 1.78, .07), (0, .15, .03)); point(root, (.6, 1.79, .01), (1, .03, -.15), .13, .2, P.plank, "board_a_tip", 4).scale.set(1, 1, .16);
                add(root, box(.7, .2, .04), P.plank, "board_b", (-.2, 1.42, .07), (0, -.2, -.04)); point(root, (-.53, 1.435, 0), (-1, .04, -.2), .12, .18, P.plank, "board_b_tip", 4).scale.set(1, 1, .16);
                add(root, blob(.16, (1, .8, 1)), P.rock, "base_rock", (.14, 0, .08)); add(root, blob(.12, (1, .8, 1)), P.rock2, "base_rock2", (-.12, 0, -.08));
            },
            ["campfire"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var add = k.add;
                add(root, new THREE.CylinderGeometry(.5, .52, .02, 9), P.@char, "ash", (0, .01, 0)); add(root, new THREE.CylinderGeometry(.26, .28, .03, 7), P.ember, "embers", (0, .03, 0));
                for (int i = 0; i < 8; i++) { double a = i / 8.0 * PI * 2; add(root, blob(.13 + rnd() * .04, (1, .8, 1)), i % 2 != 0 ? P.rock : P.rock2, "ring_stone", (S(a) * .56, 0, C(a) * .56), (0, rnd() * 6, 0)); }
                for (int i = 0; i < 4; i++) { double a = i / 4.0 * PI * 2 + .4; seg(root, (S(a) * .4, .05, C(a) * .4), (-S(a) * .08, .5, -C(a) * .08), .06, .05, i % 2 != 0 ? P.@char : P.bark2, "firewood", 5); }
                foreach (var (x, z, r, h) in new (double, double, double, double)[] { (0, 0, .16, .6), (.1, .06, .1, .4), (-.08, -.05, .09, .34) }) add(root, new THREE.ConeGeometry(r, h, 5), P.fire, "flame", (x, .22 + h / 2, z));
                add(root, new THREE.ConeGeometry(.07, .3, 4), P.fireCore, "flame_core", (0, .42, 0));
            },
            ["banner"] = (k, root, P, rnd, blob) =>
            {
                var seg = k.seg; var add = k.add; var box = k.box; var lump = k.lump; var point = k.point;
                seg(root, (0, 0, 0), (0, 3.3, 0), .055, .045, P.wood2, "pole"); seg(root, (-.55, 2.9, 0), (.55, 2.9, 0), .03, .03, P.wood2, "crossbar", 5); add(root, box(.1, .1, .1), P.rope, "lashing", (0, 2.9, 0));
                add(root, box(.9, 1.3, .015), P.cloth, "banner_cloth", (0, 2.25, .04));
                foreach (var (x, h) in new (double, double)[] { (-.3, .45), (0, .3), (.3, .55) }) point(root, (x, 1.6, .04), (0, -1, 0), .15, h, P.cloth, "banner_tatter", 4).scale.set(1, 1, .06);
                add(root, box(.3, .3, .017), P.paint, "banner_mark", (0, 2.35, .045), (0, 0, PI / 4)); foreach (double s in new double[] { -1, 1 }) add(root, box(.06, .26, .017), P.paint, "banner_tusk", (s * .2, 2.02, .045), (0, 0, s * .35));
                lump(root, (0, 3.4, .02), .12, (1, 1, 1.1), P.bone, "skull"); add(root, box(.1, .05, .08), P.bone, "skull_jaw", (0, 3.3, .07)); foreach (double s in new double[] { -1, 1 }) add(root, box(.035, .035, .02), P.@char, "skull_socket", (s * .04, 3.41, .135));
                add(root, blob(.2, (1, .8, 1)), P.rock, "base_rock", (.16, 0, .1)); add(root, blob(.15, (1, .8, 1)), P.rock2, "base_rock2", (-.15, 0, -.06));
            },
        };

        // PORT: the THREE module argument is dropped. userData holds: "box" (CdMobKit.CdBox), "tris" (double).
        public static THREE.Group buildProp(string id)
        {
            var k = kit(); var mk = k.mk; var rnd = rng(PROPS.FindIndex((p) => p.id == id) * 97 + 11);
            var P = new Palette
            {
                bark = mk("bark_wood", 0x5a432c, .95), bark2 = mk("bark_wood_grey", 0x4a4038, .95), @char = mk("char_wood", 0x1c1a18, 1), cut = mk("cut_wood", 0xb89868, .9), plank = mk("plank_wood", 0x7a5a36, .9), wood2 = mk("old_wood", 0x5e4a34, .95),
                lime = mk("lime_leaf", 0x9ab83a, .9), lime2 = mk("lime_leaf_deep", 0x7fa02f, .9), lime3 = mk("lime_leaf_light", 0xb7cc55, .9), pine = mk("pine_needle", 0x2f5a34, .9), pine2 = mk("pine_needle_dark", 0x24452a, .9),
                leaf = mk("bush_leaf", 0x4f7a32, .9), leaf2 = mk("bush_leaf_light", 0x6a9438, .9), grass = mk("grass_blade", 0x7fa63e, .9), berry = mk("berry", 0xa02030, .5), cap = mk("mushroom_cap", 0xb5382a, .7), stem = mk("mushroom_stem", 0xd8cfae, .8),
                rock = mk("rock", 0x7d7a72, .9), rock2 = mk("rock_dark", 0x5c5a55, .9), moss = mk("moss", 0x5d7a35, 1), rune = mk("rune_glow", 0x9fd8ff, .4, 0, 0x3aa0ff, 1.4),
                iron = mk("iron", 0x5a554e, .6, .4), rope = mk("rope_wrap", 0x8a7448, .95), cloth = mk("banner_cloth", 0x9a2414, .95), paint = mk("paint_bone", 0xcfc39a, .9), bone = mk("bone", 0xc8b88e, .6),
                fire = mk("fire", 0xffb040, .3, 0, 0xff6a10, 3.5), fireCore = mk("fire_core", 0xfff0b0, .3, 0, 0xffd060, 5), ember = mk("embers", 0xff7030, .5, 0, 0xff3a08, 2),
            };
            // Faceted blob: jittered icosphere; flat = sits on the ground (y ≥ 0), else centred.
            BlobFn blob = (r, sc, flat) =>
            {
                var g = new THREE.IcosahedronGeometry(r, 1); var p = g.attributes.position; var memo = new Dictionary<string, double>();
                for (int i = 0; i < p.count; i++)
                {
                    double x = p.getX(i), y = p.getY(i), z = p.getZ(i);
                    string key = JS.str(Math.round(x * 100 / r)) + "," + JS.str(Math.round(y * 100 / r)) + "," + JS.str(Math.round(z * 100 / r));
                    double f; if (!memo.TryGetValue(key, out f)) { f = .78 + rnd() * .38; memo[key] = f; }
                    p.setXYZ(i, x * f * sc.Item1, (flat ? Math.max(y * f, -r * .45) + r * .45 : y * f) * sc.Item2, z * f * sc.Item3);
                }
                g.computeVertexNormals(); return g;
            };
            var root = new THREE.Group(); root.name = "prop_" + id;
            BUILD[id](k, root, P, rnd, blob);
            weather(root, new WeatherOptions { seed = id.Length * 7 + (int)id[0], dirt = .3, dent = .6, blood = 0, rust = id == "barrel" ? .3 : 0, ground = .15 });
            var b = new THREE.Box3().setFromObject(root); double tris = 0;
            root.traverse((o) => { if (o.isMesh) tris += (o.geometry.index != null ? o.geometry.index.count : o.geometry.attributes.position.count) / 3.0; });
            root.userData["box"] = new CdBox { min = b.min.toArray(), max = b.max.toArray() }; root.userData["tris"] = Math.round(tris);
            return root;
        }
    }
}
