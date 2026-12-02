// Port of src/models.ts
// Low-poly characters and monsters built from simple shapes.
using System;
using System.Collections.Generic;

namespace Embervale
{
    public class Model
    {
        public THREE.Group root;
        public List<THREE.MeshStandardMaterial> mats = new List<THREE.MeshStandardMaterial>();
        public Dictionary<string, THREE.Object3D> parts = new Dictionary<string, THREE.Object3D>();
        public Knight anim;            // rigged model: its animation driver
        /** Claude Design monster: its own idle/attack animation and joints */
        /** height of the health bar above the feet (AI-made characters) */
        public double? top;
        /** skeleton-free AI creature, animated in its shader */
        public Beast beast;
        public CdModel cd;
    }

    /// <summary>The `cd` object of a Model: { id, update(mode, t), rig }.</summary>
    public class CdModel
    {
        public string id;
        public Action<string, double> update;
        public Dictionary<string, THREE.Object3D> rig;
    }

    public class HumanOpts
    {
        public string skin; public string shirt; public string pants; public string hair; public string boots;
        /// <summary>'helmet' | 'hood' | 'wizard' | 'bandana' | 'none'</summary>
        public string hat; public string hatColor;
        public string beard; public string cape; public string apron; public double? scale; public string eyes; public bool ears;
    }

    /// <summary>The options object of skeleton(): { scale?, eyes?, armor?, helmet? }.</summary>
    public class SkeletonOpts
    {
        public double? scale; public string eyes; public string armor; public bool helmet;
    }

    public static partial class Models
    {
        // The five helpers that maker() hands out (JS closures). Delegates so the default arguments survive.
        delegate THREE.MeshStandardMaterial MatFn(THREE.ColorRepresentation color, THREE.MaterialParameters extra = null);
        delegate THREE.Mesh AddFn(THREE.Object3D parent, THREE.BufferGeometry geo, THREE.Material m, double x = 0, double y = 0, double z = 0);
        delegate THREE.Mesh BoxFn(THREE.Object3D parent, double w, double h, double d, THREE.Material m, double x = 0, double y = 0, double z = 0);
        delegate THREE.Group PivotFn(THREE.Object3D parent, double x, double y, double z);

        static (List<THREE.MeshStandardMaterial> mats, MatFn mat, AddFn add, BoxFn box, PivotFn pivot) maker()
        {
            var mats = new List<THREE.MeshStandardMaterial>();
            MatFn mat = (color, extra) =>
            {
                var m = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = color, flatShading = true, roughness = 0.75 }.with(extra));
                m.userData["baseEmissive"] = m.emissive.clone();
                m.userData["baseIntensity"] = m.emissiveIntensity;
                mats.Add(m);
                return m;
            };
            AddFn add = (parent, geo, m, x, y, z) =>
            {
                var mesh = new THREE.Mesh(geo, m);
                mesh.position.set(x, y, z);
                mesh.castShadow = true;
                parent.add(mesh);
                return mesh;
            };
            BoxFn box = (parent, w, h, d, m, x, y, z) =>
                add(parent, new THREE.BoxGeometry(w, h, d), m, x, y, z);
            PivotFn pivot = (parent, x, y, z) =>
            {
                var g = new THREE.Group();
                g.position.set(x, y, z);
                parent.add(g);
                return g;
            };
            return (mats, mat, add, box, pivot);
        }

        static readonly THREE.Color tintC = new THREE.Color();

        /** Flash a model a color (for hits and wind-ups). amount 0 = normal. */
        public static void tint(Model m, THREE.ColorRepresentation color, double amount)
        {
            // PORT: `new THREE.Color(color)` on every call became one reused Color, read only when it is used (amount > 0):
            // this runs for every enemy every frame and must not make garbage.
            THREE.Color c = amount <= 0 ? null : tintC.setRGB(1, 1, 1).set(color);
            foreach (var mat in m.mats)
            {
                if (amount <= 0)
                {
                    mat.emissive.copy((THREE.Color)mat.userData["baseEmissive"]);
                    mat.emissiveIntensity = (double)mat.userData["baseIntensity"];
                }
                else
                {
                    mat.emissive.copy(c);
                    mat.emissiveIntensity = amount;
                }
            }
        }

        public static Model humanoid(HumanOpts o)
        {
            var (mats, mat, add, box, pivot) = maker();
            var root = new THREE.Group();
            var body = pivot(root, 0, 0, 0);
            var skin = mat(o.skin ?? "#f1c27d");
            var shirt = mat(o.shirt);
            var pants = mat(o.pants);
            var boots = mat(o.boots ?? "#3a2a1a");

            var legL = pivot(body, -0.17, 0.78, 0);
            var legR = pivot(body, 0.17, 0.78, 0);
            foreach (var leg in new[] { legL, legR })
            {
                box(leg, 0.24, 0.6, 0.26, pants, 0, -0.3, 0);
                box(leg, 0.27, 0.22, 0.34, boots, 0, -0.68, 0.04);
            }
            var torso = pivot(body, 0, 0.78, 0);
            box(torso, 0.66, 0.72, 0.4, shirt, 0, 0.36, 0);
            box(torso, 0.7, 0.1, 0.44, mat("#3a2a1a"), 0, 0.05, 0);
            if (!string.IsNullOrEmpty(o.apron)) box(torso, 0.5, 0.8, 0.05, mat(o.apron), 0, 0.2, 0.22);
            if (!string.IsNullOrEmpty(o.cape))
            {
                var capePivot = pivot(torso, 0, 0.7, -0.22);
                box(capePivot, 0.62, 1.05, 0.05, mat(o.cape, new THREE.MaterialParameters { side = THREE.DoubleSide }), 0, -0.52, 0);
                root.userData["cape"] = capePivot;
            }
            var armL = pivot(torso, -0.44, 0.66, 0);
            var armR = pivot(torso, 0.44, 0.66, 0);
            foreach (var arm in new[] { armL, armR })
            {
                box(arm, 0.2, 0.58, 0.22, shirt, 0, -0.27, 0);
                box(arm, 0.19, 0.17, 0.2, skin, 0, -0.62, 0);
            }
            var head = pivot(torso, 0, 0.74, 0);
            box(head, 0.48, 0.46, 0.46, skin, 0, 0.23, 0);
            var eye = mat(o.eyes ?? "#1a1a1a", !string.IsNullOrEmpty(o.eyes) ? new THREE.MaterialParameters { emissive = o.eyes, emissiveIntensity = 0.8 } : new THREE.MaterialParameters());
            box(head, 0.08, 0.1, 0.03, eye, -0.11, 0.25, 0.235);
            box(head, 0.08, 0.1, 0.03, eye, 0.11, 0.25, 0.235);
            if (o.ears)
            {
                box(head, 0.3, 0.1, 0.08, skin, -0.33, 0.28, 0).rotation.z = 0.4;
                box(head, 0.3, 0.1, 0.08, skin, 0.33, 0.28, 0).rotation.z = -0.4;
            }
            if (!string.IsNullOrEmpty(o.hair))
            {
                var hair = mat(o.hair);
                box(head, 0.52, 0.14, 0.5, hair, 0, 0.5, 0);
                box(head, 0.52, 0.34, 0.12, hair, 0, 0.32, -0.21);
            }
            if (!string.IsNullOrEmpty(o.beard)) box(head, 0.44, 0.26, 0.1, mat(o.beard), 0, 0.06, 0.24);
            var hatC = o.hatColor ?? "#777";
            if (o.hat == "helmet")
            {
                var metal = mat(hatC, new THREE.MaterialParameters { metalness = 0.6, roughness = 0.35 });
                box(head, 0.56, 0.4, 0.54, metal, 0, 0.36, 0);
                box(head, 0.44, 0.06, 0.04, mat("#111"), 0, 0.27, 0.275);
                box(head, 0.08, 0.3, 0.4, mat("#c0392b"), 0, 0.7, -0.05);
            }
            else if (o.hat == "hood")
            {
                box(head, 0.56, 0.5, 0.54, mat(hatC), 0, 0.33, -0.04);
            }
            else if (o.hat == "wizard")
            {
                var h = mat(hatC);
                add(head, new THREE.CylinderGeometry(0.45, 0.45, 0.06, 8), h, 0, 0.5, 0);
                add(head, new THREE.ConeGeometry(0.28, 0.7, 7), h, 0, 0.85, 0).rotation.z = 0.15;
            }
            else if (o.hat == "bandana")
            {
                box(head, 0.52, 0.12, 0.5, mat(hatC), 0, 0.42, 0);
            }
            root.scale.setScalar(o.scale ?? 1);
            return new Model { root = root, mats = mats, parts = new Dictionary<string, THREE.Object3D> { { "body", body }, { "torso", torso }, { "head", head }, { "armL", armL }, { "armR", armR }, { "legL", legL }, { "legR", legR } } };
        }

        public static Model knight()
        {
            var m = humanoid(new HumanOpts { shirt = "#5b7aa6", pants = "#3b4252", hat = "helmet", hatColor = "#c8ccd4", cape = "#b3262e", boots = "#2a2a33" });
            var (_, mat, add, box, pivot) = maker();
            var steel = mat("#dfe6ee", new THREE.MaterialParameters { metalness = 0.8, roughness = 0.25 });
            var gold = mat("#e5b13a", new THREE.MaterialParameters { metalness = 0.7, roughness = 0.3 });
            // Sword in right hand, blade pointing forward
            var sword = pivot(m.parts["armR"], 0, -0.64, 0.02);
            sword.rotation.x = Math.PI / 2;
            box(sword, 0.08, 0.3, 0.08, mat("#4a2e1a"), 0, -0.05, 0);
            box(sword, 0.42, 0.07, 0.1, gold, 0, 0.12, 0);
            var blade = box(sword, 0.1, 1.15, 0.035, steel, 0, 0.72, 0);
            add(sword, new THREE.ConeGeometry(0.07, 0.18, 4), steel, 0, 1.38, 0).rotation.y = Math.PI / 4;
            // Shield on left arm
            var shield = pivot(m.parts["armL"], -0.14, -0.38, 0.06);
            box(shield, 0.07, 0.62, 0.5, mat("#3e5f8a", new THREE.MaterialParameters { metalness = 0.3 }), 0, 0, 0);
            box(shield, 0.09, 0.2, 0.2, gold, -0.01, 0, 0);
            // Shoulder pads
            box(m.parts["armL"], 0.3, 0.14, 0.32, steel, 0, 0.02, 0);
            box(m.parts["armR"], 0.3, 0.14, 0.32, steel, 0, 0.02, 0);
            // Share the new materials with the model so they flash too
            m.root.traverse((o) =>
            {
                if (o is THREE.Mesh && o.material is THREE.MeshStandardMaterial && !m.mats.Contains((THREE.MeshStandardMaterial)o.material))
                {
                    var om = (THREE.MeshStandardMaterial)o.material;
                    object had;
                    if (!om.userData.TryGetValue("baseEmissive", out had) || had == null) om.userData["baseEmissive"] = om.emissive.clone();
                    if (!om.userData.TryGetValue("baseIntensity", out had) || had == null) om.userData["baseIntensity"] = om.emissiveIntensity;
                    m.mats.Add(om);
                }
            });
            m.parts["sword"] = sword;
            m.parts["blade"] = blade;
            return m;
        }

        public static Model slime(string color = "#3ec46d")
        {
            var (mats, mat, add, _, _) = maker();
            var root = new THREE.Group();
            var body = new THREE.Group();
            root.add(body);
            var jelly = new THREE.MeshPhysicalMaterial(new THREE.MaterialParameters { color = color, transparent = true, opacity = 0.82, roughness = 0.12, clearcoat = 1, clearcoatRoughness = 0.1, flatShading = false });
            jelly.userData["baseEmissive"] = jelly.emissive.clone();
            jelly.userData["baseIntensity"] = 1.0;
            mats.Add(jelly);
            var blob = add(body, new THREE.SphereGeometry(0.7, 28, 20), jelly, 0, 0.5, 0);
            blob.scale.set(1, 0.78, 1);
            add(body, new THREE.IcosahedronGeometry(0.28, 0), mat(new THREE.Color(color).multiplyScalar(0.6)), 0, 0.45, 0);
            var eye = mat("#111");
            add(body, new THREE.SphereGeometry(0.1, 6, 5), eye, -0.22, 0.65, 0.55);
            add(body, new THREE.SphereGeometry(0.1, 6, 5), eye, 0.22, 0.65, 0.55);
            add(body, new THREE.SphereGeometry(0.06, 5, 4), mat("#ffffff", new THREE.MaterialParameters { emissive = "#ffffff", emissiveIntensity = 0.5 }), -0.3, 0.9, 0.35);
            return new Model { root = root, mats = mats, parts = new Dictionary<string, THREE.Object3D> { { "body", body } } };
        }

        public static Model wolf()
        {
            var (mats, mat, add, box, pivot) = maker();
            var root = new THREE.Group();
            var body = pivot(root, 0, 0, 0);
            THREE.MeshStandardMaterial fur = mat("#7d838c"), dark = mat("#5a5f66"), light = mat("#b8bdc4");
            box(body, 0.6, 0.55, 1.35, fur, 0, 0.85, 0);
            box(body, 0.66, 0.5, 0.5, dark, 0, 0.95, 0.35);
            var head = pivot(body, 0, 1.0, 0.75);
            box(head, 0.46, 0.42, 0.5, fur, 0, 0.05, 0.1);
            box(head, 0.26, 0.22, 0.35, light, 0, -0.04, 0.48);
            box(head, 0.1, 0.08, 0.06, mat("#111"), 0, 0.04, 0.66);
            var eye = mat("#ffcc00", new THREE.MaterialParameters { emissive = "#ffaa00", emissiveIntensity = 1 });
            box(head, 0.08, 0.06, 0.04, eye, -0.13, 0.13, 0.36);
            box(head, 0.08, 0.06, 0.04, eye, 0.13, 0.13, 0.36);
            add(head, new THREE.ConeGeometry(0.09, 0.24, 4), dark, -0.14, 0.34, 0);
            add(head, new THREE.ConeGeometry(0.09, 0.24, 4), dark, 0.14, 0.34, 0);
            var legs = new List<THREE.Group>();
            foreach (var (x, z) in new[] { (-0.2, 0.5), (0.2, 0.5), (-0.2, -0.5), (0.2, -0.5) })
            {
                var l = pivot(body, x, 0.62, z);
                box(l, 0.16, 0.62, 0.18, dark, 0, -0.3, 0);
                legs.Add(l);
            }
            var tail = pivot(body, 0, 1.0, -0.68);
            box(tail, 0.14, 0.14, 0.6, fur, 0, 0, -0.28).rotation.x = 0.4;
            return new Model { root = root, mats = mats, parts = new Dictionary<string, THREE.Object3D> { { "body", body }, { "head", head }, { "tail", tail }, { "l0", legs[0] }, { "l1", legs[1] }, { "l2", legs[2] }, { "l3", legs[3] } } };
        }

        public static Model goblin()
        {
            var m = humanoid(new HumanOpts { skin = "#7bb05a", shirt = "#7b5230", pants = "#4a3420", hat = "bandana", hatColor = "#8e2b2b", scale = 0.82, eyes = "#ffe14a", ears = true });
            var club = new THREE.Group();
            club.position.set(0, -0.64, 0.02);
            club.rotation.x = Math.PI / 2;
            var wood = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#8b6a3e", flatShading = true });
            wood.userData["baseEmissive"] = wood.emissive.clone();
            wood.userData["baseIntensity"] = 1.0;
            var handle = new THREE.Mesh(new THREE.CylinderGeometry(0.06, 0.08, 0.9, 6), wood);
            handle.position.y = 0.35;
            var head = new THREE.Mesh(new THREE.DodecahedronGeometry(0.24, 0), wood);
            head.position.y = 0.85;
            handle.castShadow = head.castShadow = true;
            club.add(handle, head);
            m.parts["armR"].add(club);
            m.mats.Add(wood);
            return m;
        }

        public static Model warden()
        {
            var (mats, mat, add, _, pivot) = maker();
            var root = new THREE.Group();
            var body = pivot(root, 0, 0, 0);
            THREE.MeshStandardMaterial stone = mat("#6e6e78"), stone2 = mat("#85858f"), moss = mat("#4f7a3a");
            var glow = mat("#ff8c1a", new THREE.MaterialParameters { emissive = "#ff6a00", emissiveIntensity = 2 });
            Func<double, THREE.BufferGeometry> dodec = (r) => new THREE.DodecahedronGeometry(r, 0);
            add(body, dodec(1.7), stone, 0, 3.2, 0).scale.set(1.15, 1, 0.9);
            add(body, dodec(0.6), moss, 0.9, 4.3, -0.5);
            add(body, dodec(0.5), moss, -1.1, 2.6, 0.4);
            var core = add(body, new THREE.IcosahedronGeometry(0.45, 0), glow, 0, 3.2, 1.35);
            var head = pivot(body, 0, 4.9, 0.2);
            add(head, dodec(0.85), stone2, 0, 0, 0);
            add(head, new THREE.BoxGeometry(0.28, 0.14, 0.1), glow, -0.3, 0.05, 0.75);
            add(head, new THREE.BoxGeometry(0.28, 0.14, 0.1), glow, 0.3, 0.05, 0.75);
            var arms = new List<THREE.Group>();
            foreach (var s in new[] { -1, 1 })
            {
                var a = pivot(body, s * 2.0, 4.0, 0);
                add(a, dodec(0.75), stone2, 0, -0.4, 0);
                add(a, dodec(0.62), stone, 0, -1.4, 0);
                add(a, dodec(0.95), stone2, 0, -2.5, 0.1);
                arms.Add(a);
            }
            var legs = new List<THREE.Group>();
            foreach (var s in new[] { -1, 1 })
            {
                var l = pivot(body, s * 0.85, 1.7, 0);
                add(l, new THREE.BoxGeometry(0.95, 1.6, 1.0), stone, 0, -0.8, 0);
                legs.Add(l);
            }
            return new Model { root = root, mats = mats, parts = new Dictionary<string, THREE.Object3D> { { "body", body }, { "head", head }, { "core", core }, { "armL", arms[0] }, { "armR", arms[1] }, { "legL", legs[0] }, { "legR", legs[1] } } };
        }

        /** A floating "!" or "?" marker for quest givers. */
        public static THREE.Sprite marker(string text, string color)
        {
            var c = new HTMLCanvasElement(64, 64);
            var g = c.getContext("2d");
            g.fillStyle = color;
            g.beginPath();
            g.arc(32, 32, 26, 0, Math.PI * 2);
            g.fill();
            g.lineWidth = 4;
            g.strokeStyle = "#3a2a00";
            g.stroke();
            g.fillStyle = "#3a2a00";
            g.font = "bold 40px sans-serif";
            g.textAlign = "center";
            g.textBaseline = "middle";
            g.fillText(text, 32, 34);
            var s = new THREE.Sprite(new THREE.SpriteMaterial(new THREE.MaterialParameters { map = new THREE.CanvasTexture(c), depthTest = false }));
            s.scale.set(0.7, 0.7, 0.7);
            s.renderOrder = 10;
            return s;
        }

        public static Model chest()
        {
            var (mats, mat, _, box, pivot) = maker();
            var root = new THREE.Group();
            THREE.MeshStandardMaterial wood = mat("#8b5a2b"), gold = mat("#e5b13a", new THREE.MaterialParameters { metalness = 0.7, roughness = 0.3 });
            box(root, 1.0, 0.55, 0.7, wood, 0, 0.28, 0);
            box(root, 1.04, 0.08, 0.74, gold, 0, 0.5, 0);
            var lid = pivot(root, 0, 0.55, -0.35);
            box(lid, 1.0, 0.25, 0.7, wood, 0, 0.12, 0.35);
            box(lid, 0.16, 0.2, 0.06, gold, 0, 0.05, 0.71);
            return new Model { root = root, mats = mats, parts = new Dictionary<string, THREE.Object3D> { { "lid", lid } } };
        }

        /** A skeleton warrior. Bigger versions are used as dungeon mini-bosses. */
        public static Model skeleton(SkeletonOpts o = null)
        {
            o = o ?? new SkeletonOpts();
            var m = humanoid(new HumanOpts
            {
                skin = "#e8e2d0", shirt = o.armor ?? "#d9d2bf", pants = "#cfc8b5", boots = "#9a9384",
                eyes = o.eyes ?? "#5ff3ff", hat = o.helmet ? "helmet" : "none", hatColor = "#5a5a66", scale = o.scale ?? 1,
            });
            var bone = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#3a3428", flatShading = true });
            bone.userData["baseEmissive"] = bone.emissive.clone();
            bone.userData["baseIntensity"] = 1.0;
            m.mats.Add(bone);
            for (int i = 0; i < 3; i++)
            {
                var rib = new THREE.Mesh(new THREE.BoxGeometry(0.68, 0.05, 0.42), bone);
                rib.position.set(0, 0.25 + i * 0.16, 0);
                m.parts["torso"].add(rib);
            }
            var jaw = new THREE.Mesh(new THREE.BoxGeometry(0.3, 0.05, 0.03), bone);
            jaw.position.set(0, 0.08, 0.235);
            m.parts["head"].add(jaw);
            // Rusty sword
            var steel = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#9aa0a8", metalness = 0.6, roughness = 0.5, flatShading = true });
            steel.userData["baseEmissive"] = steel.emissive.clone();
            steel.userData["baseIntensity"] = 1.0;
            m.mats.Add(steel);
            var sword = new THREE.Group();
            sword.position.set(0, -0.64, 0.02);
            sword.rotation.x = Math.PI / 2;
            var blade = new THREE.Mesh(new THREE.BoxGeometry(0.09, 1.0, 0.03), steel);
            blade.position.y = 0.55;
            var guard = new THREE.Mesh(new THREE.BoxGeometry(0.34, 0.06, 0.08), bone);
            guard.position.y = 0.05;
            blade.castShadow = true;
            sword.add(blade, guard);
            m.parts["armR"].add(sword);
            return m;
        }

        /** A giant cave spider: eight jointed legs, glowing eyes and a red hourglass. */
        public static Model spider()
        {
            var (mats, mat, add, _, pivot) = maker();
            var root = new THREE.Group();
            var body = pivot(root, 0, 0, 0);
            var shell = mat("#2b2433", new THREE.MaterialParameters { roughness = 0.45, metalness = 0.2 });
            var shell2 = mat("#3d3248", new THREE.MaterialParameters { roughness = 0.5 });
            var red = mat("#c0182a", new THREE.MaterialParameters { emissive = "#ff1a2a", emissiveIntensity = 0.9 });
            var eye = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color("#ff3a3a").multiplyScalar(3), toneMapped = false });
            var abdomen = add(body, new THREE.SphereGeometry(0.62, 12, 9), shell, 0, 0.85, -0.6);
            abdomen.scale.set(1, 0.82, 1.25);
            add(body, new THREE.OctahedronGeometry(0.16, 0), red, 0, 1.36, -0.62).scale.set(1, 0.4, 1.6);
            add(body, new THREE.SphereGeometry(0.36, 10, 8), shell2, 0, 0.72, 0.18);
            var head = pivot(body, 0, 0.7, 0.52);
            add(head, new THREE.SphereGeometry(0.24, 10, 8), shell, 0, 0, 0);
            foreach (var (x, y) in new[] { (-0.08, 0.1), (0.08, 0.1), (-0.15, 0.04), (0.15, 0.04), (-0.05, 0.18), (0.05, 0.18) }) add(head, new THREE.SphereGeometry(0.035, 6, 5), eye, x, y, 0.21);
            foreach (var sx in new[] { -1, 1 }) add(head, new THREE.ConeGeometry(0.04, 0.22, 5), mat("#d8d0bc"), sx * 0.08, -0.16, 0.18).rotation.x = Math.PI * 0.85;
            var legs = new List<THREE.Group>();
            var zs = new[] { 0.42, 0.22, 0.0, -0.22 };
            foreach (var sx in new[] { -1, 1 })
            {
                for (int i = 0; i < zs.Length; i++)
                {
                    var z = zs[i];
                    var hip = pivot(body, sx * 0.28, 0.75, z + 0.1);
                    hip.rotation.y = sx * (Math.PI / 2) - sx * (i - 1.5) * 0.45;
                    var upper = pivot(hip, 0, 0, 0);
                    upper.rotation.z = 0; // swing axis stays on the hip
                    var seg1 = add(upper, new THREE.CylinderGeometry(0.05, 0.065, 0.8, 5), shell2, 0, 0.25, 0.32);
                    seg1.rotation.x = Math.PI / 2 - 0.65;
                    var knee = pivot(upper, 0, 0.5, 0.64);
                    var seg2 = add(knee, new THREE.CylinderGeometry(0.025, 0.05, 1.05, 5), shell, 0, -0.4, 0.28);
                    seg2.rotation.x = -0.6;
                    legs.Add(hip);
                }
            }
            var parts = new Dictionary<string, THREE.Object3D> { { "body", body }, { "head", head }, { "abdomen", abdomen } };
            for (int i = 0; i < legs.Count; i++) { parts[$"l{i}"] = legs[i]; }
            return new Model { root = root, mats = mats, parts = parts };
        }
    }
}
