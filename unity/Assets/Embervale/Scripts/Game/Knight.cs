// Port of src/knight.ts
// Loads the rigged Royal Knight model and makes animated, recolorable copies of it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.KnightModule;

namespace Embervale
{
    public class KnightAsset { public THREE.Object3D scene; public Dictionary<string, THREE.AnimationClip> clips; }

    /** One entry of a Palette: a colour string, or { color?, emissive?, ei?, metalness?, roughness? }. */
    public class PaletteEntry
    {
        public string color, emissive;
        public double? ei, metalness, roughness;
        /// <summary>true when the TS entry was a plain colour string (`typeof p === 'string'`); the colour is in `color`.</summary>
        public bool isString;
        public static implicit operator PaletteEntry(string s) { return s == null ? null : new PaletteEntry { color = s, isString = true }; }
    }

    /** Options of Knight.play (the TS options object `{ fade?, speed?, once?, restart? }`). */
    public class PlayOpts { public double? fade, speed; public bool once, restart; }

    public static partial class KnightModule
    {
        public static async Task<KnightAsset> loadKnight(Action<double> onProgress, string file = "knight")
        {
            var @base = "Models/";
            // Normally the .glb file; hosts that can't serve .glb get a base64 text copy instead.
            // PORT: the file comes from Resources (Assets.bytes); there is no .b64.txt fallback. A missing file throws, like the web's failed fetch.
            var bytes = fetchBytes($"{@base}{file}.glb", onProgress);
            if (bytes == null) throw new Exception("Knight model not found");
            await Engine.NextFrame();
            // knight.glb is meshopt-compressed (about 1 MB instead of 5.5 MB), so the loader needs the decoder.
            // PORT: the .glb.bytes in Resources are already unpacked, so no decoder; parse is synchronous.
            var gltf = THREE.GLTFLoader.parse(bytes);
            await Engine.NextFrame();
            var drop = new List<THREE.Object3D>();
            gltf.scene.traverse((o) =>
            {
                if (!o.isMesh) return;
                var m = (THREE.Mesh)o;
                m.castShadow = true;
                m.receiveShadow = true;
                m.frustumCulled = false;
                var name = m.material.name;
                // The model ships standing on a display pedestal. Remove it.
                if (name == "stone" || name == "stone2") drop.Add(m);
                if (name == "gold") removeBelowFloor(m.geometry);
            });
            foreach (var m in drop) m.removeFromParent();
            var clips = new Dictionary<string, THREE.AnimationClip>();
            foreach (var c in gltf.animations) clips[c.name] = c;
            // The armor-tier models call the sword swing "Combo"; the game asks for "Slash".
            THREE.AnimationClip combo;
            clips.TryGetValue("Combo", out combo);
            if (!clips.ContainsKey("Slash") && combo != null) clips["Slash"] = combo;
            return new KnightAsset { scene = gltf.scene, clips = clips };
        }

        /** Per-material overrides, keyed by the model's material names (steel, gold, red, plume, blue...). */
        // export type Palette = Record<string, string | { color?, emissive?, ei?, metalness?, roughness? }>  →  Dictionary<string, PaletteEntry>

        public static readonly Dictionary<string, Dictionary<string, PaletteEntry>> PALETTES = new Dictionary<string, Dictionary<string, PaletteEntry>>
        {
            { "hero", new Dictionary<string, PaletteEntry>() },
            { "cursed", new Dictionary<string, PaletteEntry> {
                { "steel", "#5d554b" }, { "steel2", "#3b342e" }, { "gold", "#6e5a3a" }, { "red", "#2b2230" }, { "red2", "#1a141e" }, { "blue", "#2e2a26" }, { "navy", "#1c1a18" },
                { "plume", new PaletteEntry { color = "#5ff3ff", emissive = "#2fd3ff", ei = 1.4 } }, { "plume2", "#1f8fa8" }, { "ruby", new PaletteEntry { color = "#5ff3ff", emissive = "#5ff3ff", ei = 2.5 } },
            } },
            { "brigand", new Dictionary<string, PaletteEntry> {
                { "steel", "#6b5a48" }, { "steel2", "#4a3d30" }, { "gold", "#8a7448" }, { "red", "#3c5a2a" }, { "red2", "#22361a" }, { "plume", "#86c25a" }, { "plume2", "#4a7a3a" },
                { "blue", "#5a3a20" }, { "navy", "#3a2614" }, { "ruby", new PaletteEntry { color = "#ffe14a", emissive = "#ffcc00", ei = 1.5 } },
            } },
            { "boneKnight", new Dictionary<string, PaletteEntry> {
                { "steel", "#2c2c33" }, { "steel2", "#18181c" }, { "gold", "#8a1a1a" }, { "red", "#1a0a0a" }, { "red2", "#0a0505" }, { "blue", "#2a0a0a" }, { "navy", "#140505" },
                { "plume", new PaletteEntry { color = "#ff3a2a", emissive = "#ff2a10", ei = 1.6 } }, { "plume2", "#801010" }, { "ruby", new PaletteEntry { color = "#ff3020", emissive = "#ff2010", ei = 3 } },
            } },
            { "guardian", new Dictionary<string, PaletteEntry> {
                { "steel", "#4a4470" }, { "steel2", "#2e2a4a" }, { "gold", "#b18cff" }, { "red", "#2a1a4a" }, { "red2", "#170e2a" }, { "blue", "#1a1440" }, { "navy", "#0e0a26" },
                { "plume", new PaletteEntry { color = "#b18cff", emissive = "#8a5cff", ei = 1.6 } }, { "plume2", "#4a2a8a" }, { "ruby", new PaletteEntry { color = "#c9a8ff", emissive = "#a87cff", ei = 3 } },
            } },
            { "elder", new Dictionary<string, PaletteEntry> {
                { "steel", new PaletteEntry { color = "#ece6d8", metalness = 0.55, roughness = 0.35 } }, { "steel2", "#c9c2b0" }, { "red", "#5a3a8a" }, { "red2", "#3a2460" }, { "plume", "#f4f4f4" }, { "plume2", "#c8c8d0" }, { "blue", "#5a3a8a" }, { "navy", "#2a1a4a" },
            } },
            { "healer", new Dictionary<string, PaletteEntry> { { "steel", new PaletteEntry { color = "#e4edf5", metalness = 0.6, roughness = 0.3 } }, { "steel2", "#b8c8d8" }, { "red", "#eef0f6" }, { "red2", "#b8c0d0" }, { "plume", "#7fd3ff" }, { "plume2", "#3f8cff" }, { "blue", "#3f8cff" }, { "navy", "#1a3a7a" }, { "gold", "#d8e4f0" } } },
            { "merchant", new Dictionary<string, PaletteEntry> { { "steel", "#8a7050" }, { "steel2", "#5a4a34" }, { "red", "#2e8b57" }, { "red2", "#1a5a36" }, { "plume", "#f4d03f" }, { "plume2", "#c89a20" }, { "blue", "#2e8b57" }, { "navy", "#1a4a30" } } },
            { "smith", new Dictionary<string, PaletteEntry> { { "steel", "#3d3d44" }, { "steel2", "#26262a" }, { "gold", new PaletteEntry { color = "#ff8c1a", emissive = "#ff5a00", ei = 0.4 } }, { "red", "#4a3a2a" }, { "red2", "#2a2018" }, { "plume", "#ff6a00" }, { "plume2", "#a33a00" }, { "blue", "#4a3a2a" }, { "navy", "#2a2018" } } },
            { "guard", new Dictionary<string, PaletteEntry> { { "red", "#2a4a8a" }, { "red2", "#1a2a5a" }, { "plume", "#3f6fd0" }, { "plume2", "#1f3f90" }, { "blue", "#8a1a1a" }, { "navy", "#4a0a0a" } } },
            { "kid", new Dictionary<string, PaletteEntry> { { "red", "#e67e22" }, { "red2", "#a3561a" }, { "plume", "#f1c40f" }, { "plume2", "#c49a0a" }, { "blue", "#2c3e50" }, { "navy", "#1a2530" } } },
        };

        // The model faces +Z, the same way as the rest of the game's characters.
        public const double KNIGHT_YAW = 0;
    }

    public class Knight
    {
        public THREE.Group root = new THREE.Group();
        public THREE.Object3D model;
        public THREE.AnimationMixer mixer;
        public List<THREE.MeshStandardMaterial> mats = new List<THREE.MeshStandardMaterial>();
        public Dictionary<string, THREE.MeshStandardMaterial> byName = new Dictionary<string, THREE.MeshStandardMaterial>();
        Dictionary<string, THREE.AnimationAction> actions = new Dictionary<string, THREE.AnimationAction>();
        public string current = "";

        Dictionary<string, PaletteEntry> palette;
        string outfit;
        /** Some clips run longer than the game expects (e.g. "Combo" standing in for "Slash"); play them faster to fit. */
        Dictionary<string, double> stretch = new Dictionary<string, double>();

        public Knight(KnightAsset asset, Dictionary<string, PaletteEntry> palette = null, double scale = 1, string outfit = "none")
        {
            this.palette = palette ?? new Dictionary<string, PaletteEntry>();
            this.outfit = outfit;
            this.model = this.build(asset);
            this.root.scale.setScalar(scale);
            this.mixer = new THREE.AnimationMixer(this.model);
            this.bindClips(asset);
        }

        /** Swap to another model with the same rig (e.g. a new armor tier), keeping position, scale and the current animation. */
        public void setAsset(KnightAsset asset)
        {
            var playing = this.current;
            this.mixer.stopAllAction();
            this.root.remove(this.model);
            this.mats.Clear();
            this.byName.Clear();
            this.actions.Clear();
            this.model = this.build(asset);
            this.mixer = new THREE.AnimationMixer(this.model);
            this.bindClips(asset);
            this.current = "";
            if (playing != null && playing.Length > 0) this.play(playing);
        }

        void bindClips(KnightAsset asset)
        {
            this.stretch.Clear();
            foreach (var kv in asset.clips)
            {
                var name = kv.Key; var clip = kv.Value;
                this.actions[name] = this.mixer.clipAction(clip);
                if (clip.name != name && name == "Slash") this.stretch[name] = clip.duration / 1.7;
            }
        }

        THREE.Object3D build(KnightAsset asset)
        {
            var model = THREE.SkeletonUtils.clone(asset.scene);
            model.rotation.y = KNIGHT_YAW;
            this.root.add(model);
            var palette = this.palette;
            var seen = new Dictionary<THREE.Material, THREE.MeshStandardMaterial>();
            model.traverse((o) =>
            {
                var mesh = o as THREE.Mesh;
                if (mesh == null || !mesh.isMesh) return;
                var src = (THREE.MeshStandardMaterial)mesh.material;
                THREE.MeshStandardMaterial mat;
                if (!seen.TryGetValue(src, out mat))
                {
                    mat = (THREE.MeshStandardMaterial)src.clone();
                    PaletteEntry p;
                    palette.TryGetValue(src.name, out p);
                    if (p != null && p.isString) mat.color.set(p.color);
                    else if (p != null)
                    {
                        if (p.color != null && p.color.Length > 0) mat.color.set(p.color);
                        if (p.emissive != null && p.emissive.Length > 0) { mat.emissive.set(p.emissive); mat.emissiveIntensity = p.ei ?? 1; }
                        if (p.metalness != null) mat.metalness = p.metalness.Value;
                        if (p.roughness != null) mat.roughness = p.roughness.Value;
                    }
                    mat.userData["baseEmissive"] = mat.emissive.clone();
                    mat.userData["baseIntensity"] = mat.emissiveIntensity;
                    seen[src] = mat;
                    this.mats.Add(mat);
                    this.byName[src.name] = mat;
                }
                mesh.material = mat;
            });
            this.model = model;
            if (this.outfit != "none") dress(this, this.outfit);
            return model;
        }

        /** Cross-fade to an animation. `once` plays it a single time and holds the last frame. */
        public void play(string name, PlayOpts o) { this.play(name, o.fade, o.speed, o.once, o.restart); }
        // PORT: the TS options object `{ fade?, speed?, once?, restart? }` is named optional arguments: k.play("Run", speed: 2.3, fade: 0.06)
        public void play(string name, double? fade = null, double? speed = null, bool once = false, bool restart = false)
        {
            THREE.AnimationAction a;
            if (!this.actions.TryGetValue(name, out a) || a == null) return;
            a.timeScale = (speed ?? 1) * (this.stretch.TryGetValue(name, out var st) ? st : 1);
            if (name == this.current && !restart) return;
            THREE.AnimationAction prev;
            this.actions.TryGetValue(this.current, out prev);
            a.reset();
            a.setLoop(once ? THREE.LoopOnce : THREE.LoopRepeat, double.PositiveInfinity);
            a.clampWhenFinished = once;
            a.enabled = true;
            a.setEffectiveWeight(1);
            a.play();
            if (prev != null && prev != a) prev.crossFadeTo(a, fade ?? 0.15, false);
            else if (prev == a) a.fadeIn(0.05);
            this.current = name;
        }
        public void speed(double s) { THREE.AnimationAction a; if (this.actions.TryGetValue(this.current, out a) && a != null) a.timeScale = s * (this.stretch.TryGetValue(this.current, out var st) ? st : 1); }
        public bool has(string name) { return this.actions.ContainsKey(name); }
        public double progress() { THREE.AnimationAction a; return this.actions.TryGetValue(this.current, out a) && a != null ? a.time / a.getClip().duration : 0; }
        public THREE.AnimationAction action(string name) { THREE.AnimationAction a; return this.actions.TryGetValue(name, out a) ? a : null; }
        public void update(double dt) { this.mixer.update(dt); }

        public THREE.Object3D bone(string name)
        {
            THREE.Object3D found = null;
            this.model.traverse((o) => { if (found == null && o.name == name && o.isBone) found = o; });
            return found;
        }
        /** Attach a prop placed in rest-pose model space (y up, facing +z) to a bone, so it follows animations. */
        public void attach(string boneName, THREE.Object3D obj)
        {
            var b = this.bone(boneName);
            if (b == null) return;
            this.root.add(obj);
            this.root.updateMatrixWorld(true);
            b.attach(obj);
        }
        public void hide(IEnumerable<string> names)
        {
            var list = names.ToList();
            this.model.traverse((o) =>
            {
                if (o.isMesh && list.Contains(o.material.name)) o.visible = false;
            });
        }
        THREE.Object3D customBlade = null;
        /**
         * Replace the sword's blade with `make(len, width)` (built along +Y from the guard).
         * The original blade is hidden; the new one is fitted to where it was and follows the hand.
         */
        public bool swapBlade(Func<double, double, THREE.Object3D> make, double scale = 1.25)
        {
            if (this.customBlade != null) { this.customBlade.parent?.remove(this.customBlade); this.customBlade = null; }
            THREE.Mesh blade = null;
            this.model.traverse((o) =>
            {
                if (blade == null && o.isMesh && o.material.name == "blade") blade = (THREE.Mesh)o;
            });
            if (blade == null) return false;
            var bm = blade;
            bm.geometry.computeBoundingBox();
            var box = bm.geometry.boundingBox.clone();
            bm.updateWorldMatrix(true, false);
            // into model space (the space attach() expects)
            this.model.updateWorldMatrix(true, false);
            var toModel = new THREE.Matrix4().copy(this.model.matrixWorld).invert().multiply(bm.matrixWorld);
            box.applyMatrix4(toModel);
            var size = box.getSize(new THREE.Vector3());
            var axis = size.x >= size.y && size.x >= size.z ? "x" : size.y >= size.z ? "y" : "z";
            var len = size[axis];
            var width = Math.max(0.02, new[] { size.x, size.y, size.z }.Where((_, i) => "xyz"[i].ToString() != axis).OrderByDescending((v) => v).First());
            // the end nearest the hand is the guard
            var hand = new THREE.Vector3(HAND_R.x, HAND_R.y, HAND_R.z);
            THREE.Vector3 lo = box.min.clone(), hi = box.max.clone();
            var c = box.getCenter(new THREE.Vector3());
            var endA = c.clone(); endA[axis] = lo[axis];
            var endB = c.clone(); endB[axis] = hi[axis];
            bool aNear = endA.distanceTo(hand) < endB.distanceTo(hand);
            THREE.Vector3 @base = aNear ? endA : endB, tip = aNear ? endB : endA;
            var dir = tip.clone().sub(@base).normalize();
            // anime blades are chunky: at least ~11% as wide as they are long
            var obj = make(len * scale, Math.max(width * 1.8, len * scale * 0.11));
            var holder = new THREE.Group();
            holder.add(obj);
            holder.position.copy(@base);
            // blade's local +Y runs to the tip, local Z is the old blade's thin side (so the flat matches)
            var dims = new[] { size.x, size.y, size.z };
            var thinI = Array.IndexOf(dims, Math.min(dims));
            var thinV = new THREE.Vector3(thinI == 0 ? 1 : 0, thinI == 1 ? 1 : 0, thinI == 2 ? 1 : 0);
            var zA = thinV.sub(dir.clone().multiplyScalar(thinV.dot(dir))).normalize();
            var xA = new THREE.Vector3().crossVectors(dir, zA).normalize();
            holder.quaternion.setFromRotationMatrix(new THREE.Matrix4().makeBasis(xA, dir, zA));
            // turn the flat of the blade toward the top-down camera so the shape reads
            obj.rotation.y = Math.PI / 2;
            bm.visible = false;
            this.attach("handR", holder);
            this.customBlade = holder;
            return true;
        }
        public THREE.Object3D blade { get { return this.customBlade; } }

        /** Remove the sword and/or shield by trimming triangles around the hands (shared, cached geometry). */
        public void strip(bool sword, bool shield)
        {
            this.model.traverse((o) =>
            {
                if (!o.isMesh) return;
                o.geometry = trimmed(o.geometry, sword, shield);
            });
        }
        public THREE.MeshStandardMaterial addMat(THREE.MeshStandardMaterial m)
        {
            m.userData["baseEmissive"] = m.emissive.clone();
            m.userData["baseIntensity"] = m.emissiveIntensity;
            this.mats.Add(m);
            return m;
        }

        /** Wrap as a Model so the existing flash/tint code works on knights too. */
        public Model asModel()
        {
            return new Model { root = this.root, mats = this.mats, parts = new Dictionary<string, THREE.Object3D>(), anim = this };
        }
    }

    public static partial class KnightModule
    {
        /** Drop triangles that sit entirely below the floor (the pedestal's gold trim). */
        internal static void removeBelowFloor(THREE.BufferGeometry geo)
        {
            var pos = geo.attributes.position;
            var idx = geo.index;
            if (idx == null) return;
            var keep = new List<int>();
            for (int i = 0; i < idx.count; i += 3)
            {
                int a = idx.geti(i), b = idx.geti(i + 1), c = idx.geti(i + 2);
                if (Math.max(pos.getY(a), pos.getY(b), pos.getY(c)) < 0.004) continue;
                keep.Add(a); keep.Add(b); keep.Add(c);
            }
            geo.setIndex(keep);
        }

        /** Download a file with progress. Returns null if it is missing or isn't a real .glb/text file. */
        // PORT: no fetch in Unity: the file is read in one go from Resources (path without leading slash), then onProgress(1) is called once.
        internal static byte[] fetchBytes(string url, Action<double> onProgress)
        {
            try
            {
                var all = Assets.bytes(url);
                if (all == null) return null;
                onProgress(1);
                if (url.EndsWith(".glb") && !(all.Length >= 4 && all[0] == 0x67 && all[1] == 0x6c && all[2] == 0x54 && all[3] == 0x46)) return null; // not 'glTF'
                return all;
            }
            catch
            {
                return null;
            }
        }

        // ---------------------------------------------------------------------
        // Outfits: give villagers and enemies their own silhouettes
        // ---------------------------------------------------------------------
        // export type Outfit = 'none' | 'elder' | 'healer' | 'merchant' | 'smith' | 'guard' | 'kid' | 'brigand' | 'wraith' | 'boneKnight' | 'guardian';  (a plain string)

        static readonly Dictionary<string, THREE.BufferGeometry> trimCache = new Dictionary<string, THREE.BufferGeometry>();
        internal static THREE.BufferGeometry trimmed(THREE.BufferGeometry geo, bool sword, bool shield)
        {
            var key = $"{geo.uuid}:{(sword ? "true" : "false")}:{(shield ? "true" : "false")}";
            THREE.BufferGeometry hit;
            if (trimCache.TryGetValue(key, out hit) && hit != null) return hit;
            THREE.BufferAttribute pos = geo.attributes.position, idx = geo.index;
            if (idx == null) return geo;
            var keep = new List<int>();
            for (int i = 0; i < idx.count; i += 3)
            {
                int a = idx.geti(i), b = idx.geti(i + 1), c = idx.geti(i + 2);
                var x = (pos.getX(a) + pos.getX(b) + pos.getX(c)) / 3;
                var y = (pos.getY(a) + pos.getY(b) + pos.getY(c)) / 3;
                var z = (pos.getZ(a) + pos.getZ(b) + pos.getZ(c)) / 3;
                if (shield && x > 0.5) continue;
                if (sword && x < -0.33 && z > 0.13 && y > 0.95 && y < 1.32) continue;
                keep.Add(a); keep.Add(b); keep.Add(c);
            }
            var g = new THREE.BufferGeometry();
            foreach (var kv in geo.attributes.map) g.setAttribute(kv.Key, kv.Value);
            g.setIndex(keep);
            g.boundingSphere = geo.boundingSphere;
            trimCache[key] = g;
            return g;
        }

        internal static readonly THREE.Vector3 HAND_R = new THREE.Vector3(-0.43, 1.13, 0.06);

        internal static void dress(Knight k, string outfit)
        {
            THREE.MeshStandardMaterial mat(string color, THREE.MaterialParameters extra = null) =>
                k.addMat(new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = color, flatShading = true, roughness = 0.75 }.with(extra)));
            THREE.MeshBasicMaterial glow(string color) => new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color(color).multiplyScalar(3), toneMapped = false });
            THREE.Mesh mesh(THREE.BufferGeometry geo, THREE.Material m, double x, double y, double z, double rx = 0, double ry = 0, double rz = 0)
            {
                var o = new THREE.Mesh(geo, m);
                o.position.set(x, y, z);
                o.rotation.set(rx, ry, rz);
                o.castShadow = true;
                return o;
            }
            THREE.Group group(params THREE.Object3D[] items) { var g = new THREE.Group(); g.add(items); return g; }
            var plume = new[] { "plume", "plume2" };
            THREE.Vector3 HR = new THREE.Vector3(-0.43, 1.13, 0.06), HL = new THREE.Vector3(0.43, 1.13, 0.06);

            void robe(string color, string trim, double len = 1.15)
            {
                k.attach("hips", group(
                    mesh(new THREE.CylinderGeometry(0.33, 0.62, len, 14, 1, true), mat(color, new THREE.MaterialParameters { side = THREE.DoubleSide }), 0, 1.2 - len / 2 - 0.02, 0),
                    mesh(new THREE.TorusGeometry(0.6, 0.035, 5, 18), mat(trim, new THREE.MaterialParameters { metalness = 0.6, roughness = 0.35 }), 0, 1.2 - len + 0.02, 0, Math.PI / 2)
                ));
            }
            void eyes(string color)
            {
                var m = glow(color);
                k.attach("head", group(mesh(new THREE.SphereGeometry(0.032, 6, 5), m, -0.065, 2.065, 0.215), mesh(new THREE.SphereGeometry(0.032, 6, 5), m, 0.065, 2.065, 0.215)));
            }
            void horns(string color, double size = 1)
            {
                var m = mat(color, new THREE.MaterialParameters { roughness = 0.5 });
                foreach (var sx in new double[] { -1, 1 })
                {
                    var h = group(
                        mesh(new THREE.ConeGeometry(0.07 * size, 0.28 * size, 6), m, 0, 0.14 * size, 0),
                        mesh(new THREE.ConeGeometry(0.045 * size, 0.24 * size, 6), m, sx * 0.07 * size, 0.33 * size, 0, 0, 0, -sx * 0.7)
                    );
                    h.position.set(sx * 0.2, 2.18, 0.0);
                    h.rotation.z = -sx * 0.9;
                    k.attach("head", h);
                }
            }
            void hood(string color)
            {
                var h = mesh(new THREE.SphereGeometry(0.31, 12, 9, 0, Math.PI * 2, 0, Math.PI * 0.62), mat(color, new THREE.MaterialParameters { side = THREE.DoubleSide }), 0, 2.02, -0.03);
                h.scale.set(1, 1.15, 1.1);
                k.attach("head", h);
                k.attach("chest", mesh(new THREE.ConeGeometry(0.42, 0.5, 12, 1, true), mat(color, new THREE.MaterialParameters { side = THREE.DoubleSide }), 0, 1.72, -0.02));
            }

            switch (outfit)
            {
                case "elder":
                    {
                        k.hide(plume.Concat(new[] { "blue" }));
                        k.strip(true, true);
                        robe("#5a3a8a", "#e5b13a", 1.2);
                        var hatM = mat("#4a2f7a");
                        k.attach("head", group(
                            mesh(new THREE.CylinderGeometry(0.44, 0.46, 0.05, 12), hatM, 0, 2.22, 0),
                            mesh(new THREE.ConeGeometry(0.27, 0.75, 9), hatM, 0.03, 2.6, -0.06, -0.2, 0, -0.12),
                            mesh(new THREE.TorusGeometry(0.27, 0.03, 5, 14), mat("#e5b13a", new THREE.MaterialParameters { metalness = 0.7, roughness = 0.3 }), 0, 2.27, 0, Math.PI / 2)
                        ));
                        k.attach("head", mesh(new THREE.ConeGeometry(0.15, 0.55, 8), mat("#eeeeee"), 0, 1.78, 0.2, Math.PI));
                        k.attach("handR", group(
                            mesh(new THREE.CylinderGeometry(0.035, 0.045, 2.1, 6), mat("#6b4423"), HR.x, HR.y, HR.z),
                            mesh(new THREE.IcosahedronGeometry(0.12, 0), glow("#7fd3ff"), HR.x, HR.y + 1.1, HR.z)
                        ));
                        break;
                    }
                case "healer":
                    {
                        k.hide(plume.Concat(new[] { "blue" }));
                        k.strip(true, true);
                        robe("#dbe8f5", "#7fb8ff", 1.2);
                        hood("#f2f5fa");
                        k.attach("handL", mesh(new THREE.IcosahedronGeometry(0.11, 1), glow("#9dffb8"), HL.x, HL.y + 0.05, HL.z + 0.12));
                        break;
                    }
                case "merchant":
                    {
                        k.hide(plume.Concat(new[] { "red", "red2" }));
                        k.strip(true, true);
                        var straw = mat("#d9b25c");
                        k.attach("head", group(
                            mesh(new THREE.CylinderGeometry(0.55, 0.58, 0.04, 14), straw, 0, 2.22, 0),
                            mesh(new THREE.CylinderGeometry(0.25, 0.3, 0.22, 12), straw, 0, 2.33, 0),
                            mesh(new THREE.TorusGeometry(0.29, 0.03, 5, 14), mat("#c0392b"), 0, 2.26, 0, Math.PI / 2)
                        ));
                        k.attach("chest", mesh(new THREE.BoxGeometry(0.5, 0.6, 0.3), mat("#7a5230"), 0, 1.45, -0.32));
                        k.attach("hips", mesh(new THREE.BoxGeometry(0.52, 0.75, 0.05), mat("#efe2c0"), 0, 0.95, 0.2));
                        k.attach("hips", mesh(new THREE.SphereGeometry(0.1, 8, 6), mat("#e5b13a", new THREE.MaterialParameters { metalness = 0.6 }), 0.3, 1.0, 0.12));
                        break;
                    }
                case "smith":
                    {
                        k.hide(plume.Concat(new[] { "red", "red2" }));
                        k.strip(true, true);
                        k.attach("chest", mesh(new THREE.BoxGeometry(0.62, 1.3, 0.06), mat("#4a3424", new THREE.MaterialParameters { roughness = 0.9 }), 0, 1.0, 0.22));
                        k.attach("handR", group(
                            mesh(new THREE.CylinderGeometry(0.035, 0.04, 0.75, 6), mat("#6b4423"), HR.x, HR.y + 0.2, HR.z),
                            mesh(new THREE.BoxGeometry(0.32, 0.16, 0.16), mat("#3a3a40", new THREE.MaterialParameters { metalness = 0.8, roughness = 0.3 }), HR.x, HR.y + 0.57, HR.z)
                        ));
                        break;
                    }
                case "guard":
                    {
                        k.strip(true, false);
                        k.attach("handR", group(
                            mesh(new THREE.CylinderGeometry(0.03, 0.035, 2.6, 6), mat("#6b4423"), HR.x, HR.y + 0.3, HR.z),
                            mesh(new THREE.ConeGeometry(0.07, 0.35, 4), mat("#d8dde6", new THREE.MaterialParameters { metalness = 0.8, roughness = 0.25 }), HR.x, HR.y + 1.75, HR.z)
                        ));
                        break;
                    }
                case "kid":
                    {
                        k.hide(plume.Concat(new[] { "red", "red2", "blue" }));
                        k.strip(true, true);
                        k.attach("head", group(
                            mesh(new THREE.SphereGeometry(0.3, 12, 8, 0, Math.PI * 2, 0, Math.PI / 2), mat("#e67e22"), 0, 2.12, 0),
                            mesh(new THREE.CylinderGeometry(0.2, 0.2, 0.03, 10, 1, false, -Math.PI / 2, Math.PI), mat("#c0392b"), 0, 2.13, 0.2)
                        ));
                        k.attach("handR", mesh(new THREE.BoxGeometry(0.06, 0.6, 0.04), mat("#a0703c"), HR.x, HR.y + 0.2, HR.z));
                        break;
                    }
                case "brigand":
                    {
                        k.hide(plume);
                        k.strip(false, true);
                        hood("#2f4a2a");
                        k.attach("head", mesh(new THREE.BoxGeometry(0.34, 0.14, 0.06), mat("#1a1a14"), 0, 1.98, 0.21));
                        eyes("#ffd23f");
                        k.attach("handL", group(
                            mesh(new THREE.CylinderGeometry(0.03, 0.035, 0.8, 6), mat("#5a3a20"), HL.x, HL.y + 0.15, HL.z),
                            mesh(new THREE.BoxGeometry(0.05, 0.28, 0.26), mat("#9aa0a8", new THREE.MaterialParameters { metalness = 0.7, roughness = 0.3 }), HL.x, HL.y + 0.48, HL.z + 0.1)
                        ));
                        break;
                    }
                case "wraith":
                    {
                        k.hide(plume);
                        horns("#d8d0bc");
                        eyes("#5ff3ff");
                        break;
                    }
                case "boneKnight":
                    {
                        k.hide(plume);
                        horns("#2a0a0a", 1.6);
                        eyes("#ff3020");
                        var spike = mat("#5a1010", new THREE.MaterialParameters { metalness = 0.5, roughness = 0.4 });
                        foreach (var (bn, sx) in new (string, double)[] { ("pauldL", 1), ("pauldR", -1) })
                        {
                            k.attach(bn, group(
                                mesh(new THREE.ConeGeometry(0.06, 0.32, 5), spike, sx * 0.36, 1.95, 0, 0, 0, -sx * 0.5),
                                mesh(new THREE.ConeGeometry(0.05, 0.26, 5), spike, sx * 0.3, 1.95, -0.12, 0, 0, -sx * 0.3)
                            ));
                        }
                        break;
                    }
                case "guardian":
                    {
                        k.hide(plume);
                        eyes("#c9a8ff");
                        var gold = mat("#e5b13a", new THREE.MaterialParameters { metalness = 0.8, roughness = 0.25 });
                        var crown = group(mesh(new THREE.CylinderGeometry(0.2, 0.22, 0.12, 10, 1, true), gold, 0, 2.28, 0));
                        for (int i = 0; i < 6; i++)
                        {
                            var a = (i / 6.0) * Math.PI * 2;
                            crown.add(mesh(new THREE.ConeGeometry(0.035, 0.16, 4), gold, Math.sin(a) * 0.2, 2.4, Math.cos(a) * 0.2));
                        }
                        crown.add(mesh(new THREE.TorusGeometry(0.42, 0.025, 6, 32), glow("#b18cff"), 0, 2.62, -0.1, Math.PI / 2 - 0.3));
                        k.attach("head", crown);
                        break;
                    }
            }
        }
    }
}
