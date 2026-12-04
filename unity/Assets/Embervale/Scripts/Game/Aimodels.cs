// Port of src/aimodels.ts
// AI-made characters (Higgsfield: Tripo meshes with Meshy skeletons).
// They ship with a skeleton but no animations, so we copy the Royal Knight's own clips onto them
// ("retargeting"): each bone repeats the world-space turn its matching knight bone makes away from
// the rest pose. That costs nothing and keeps every clip name and timing the game already uses.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Embervale
{
    public class AiOpts
    {

        /** Height from the soles to the top of the head, in game units. */
        public double height;
        /** Extra turn for the sword hand (world space, in the rest pose), so a baked-in weapon points the way the knight holds his. */
        public double[] sword; // [x, y, z]
        /** Let the paint glow a little (0..1) so dark, rusty textures never sink into black; also gives crunchy texels. */
        public double? lift;
        /** Cache under this name instead of the file name, so one file can be loaded as several different looks. */
        public string key;
        /** Runs once on the freshly loaded model in its rest pose (sized, facing forward, feet on the ground), before any animation is made. */
        public Action<THREE.Object3D, THREE.Group> post;
        /** Extra animation clips made for this model's own skeleton (rest pose, after `post`). Same-named clips replace the borrowed ones. */
        public Func<THREE.Object3D, THREE.Group, Dictionary<string, THREE.AnimationClip>> moves;
    }

    // export type BeastKind = 'wolf' | 'spider' | 'slime' | 'imp';  (a plain string)
    public class BeastUni { public THREE.Uniform<double> uT, uMove, uAtk; }
    public class Beast { public THREE.Group root; public List<THREE.MeshStandardMaterial> mats; public BeastUni uni; public string kind; }

    public static partial class Aimodels
    {
        /** AI skeleton bone → knight bone */
        static readonly Dictionary<string, string> MAP = new Dictionary<string, string>
        {
            { "Hips", "hips" }, { "Spine02", "spine" }, { "Spine", "chest" }, { "Head", "head" },
            { "LeftArm", "uarmL" }, { "LeftForeArm", "farmL" }, { "LeftHand", "handL" },
            { "RightArm", "uarmR" }, { "RightForeArm", "farmR" }, { "RightHand", "handR" },
            { "LeftUpLeg", "thighL" }, { "LeftLeg", "shinL" }, { "LeftFoot", "footL" },
            { "RightUpLeg", "thighR" }, { "RightLeg", "shinR" }, { "RightFoot", "footR" },
        };
        /** Limbs whose rest direction is lined up with the knight's first (handles A-pose vs T-pose). */
        static readonly Dictionary<string, string> CHILD = new Dictionary<string, string>
        {
            { "LeftArm", "LeftForeArm" }, { "LeftForeArm", "LeftHand" }, { "RightArm", "RightForeArm" }, { "RightForeArm", "RightHand" },
            { "LeftUpLeg", "LeftLeg" }, { "LeftLeg", "LeftFoot" }, { "RightUpLeg", "RightLeg" }, { "RightLeg", "RightFoot" },
        };
        const double FPS = 30;

        static THREE.Vector3 wpos(THREE.Object3D o) { return o.getWorldPosition(new THREE.Vector3()); }
        static THREE.Quaternion wquat(THREE.Object3D o) { return o.getWorldQuaternion(new THREE.Quaternion()); }
        static double yawOf(THREE.Vector3 v) { return Math.atan2(v.x, v.z); }

        class Info { public THREE.Bone b; public THREE.Object3D s; public THREE.Quaternion restLocal; public THREE.Quaternion @base; public THREE.Quaternion sRestInv; public THREE.Quaternion parentRest; }
        class Rot { public Info i; public double[] v; public THREE.Quaternion last; }

        /** Copy `clips` from a knight-rigged scene onto the AI skeleton under `target` (which must sit at the origin). */
        internal static Dictionary<string, THREE.AnimationClip> retarget(THREE.Object3D srcScene, List<KeyValuePair<string, THREE.AnimationClip>> clips, THREE.Object3D target, THREE.Quaternion sword = null)
        {
            var src = THREE.SkeletonUtils.clone(srcScene);
            src.updateMatrixWorld(true);
            target.updateMatrixWorld(true);
            Func<string, THREE.Object3D> sBone = (n) => src.getObjectByName(n);
            var bones = new List<THREE.Bone>();
            target.traverse((o) => { if (o.isBone) bones.Add((THREE.Bone)o); }); // parents come first
            var byName = new Dictionary<string, THREE.Bone>();
            foreach (var b in bones) byName[b.name] = b;

            var info = bones.Select((b) =>
            {
                var i = new Info { b = b, restLocal = b.quaternion.clone() };
                if (!(b.parent != null && b.parent.isBone)) i.parentRest = b.parent != null ? wquat(b.parent) : new THREE.Quaternion();
                string mapped;
                var s = MAP.TryGetValue(b.name, out mapped) ? sBone(mapped) : null;
                if (s == null) return i;
                i.s = s;
                i.sRestInv = wquat(s).invert();
                // base = (line the limb up with the knight's limb) × the bone's own rest turn
                var c = new THREE.Quaternion();
                string childName;
                CHILD.TryGetValue(b.name, out childName);
                THREE.Bone kid = null;
                if (childName != null) byName.TryGetValue(childName, out kid);
                string childMapped = null;
                if (childName != null) MAP.TryGetValue(childName, out childMapped);
                var sKid = childName != null && childMapped != null ? sBone(childMapped) : null;
                if (kid != null && sKid != null)
                {
                    THREE.Vector3 dt = wpos(kid).sub(wpos(b)).normalize(), ds = wpos(sKid).sub(wpos(s)).normalize();
                    c.setFromUnitVectors(dt, ds);
                }
                if (b.name == "RightHand" && sword != null) c.premultiply(sword);
                i.@base = c.multiply(wquat(b));
                return i;
            }).ToList();

            // root motion (the hips bob, crouch and fall), scaled to this character's leg length
            THREE.Bone hips;
            byName.TryGetValue("Hips", out hips);
            var sHips = sBone("hips");
            var hipRest = hips != null ? hips.position.clone() : null;
            var sHipRest = sHips != null ? wpos(sHips) : null;
            var k = hips != null && sHipRest != null ? wpos(hips).y / Math.max(0.01, sHipRest.y) : 1;
            var toHipParent = hips != null && hips.parent != null ? new THREE.Matrix3().setFromMatrix4(new THREE.Matrix4().copy(hips.parent.matrixWorld).invert()) : new THREE.Matrix3();

            var mixer = new THREE.AnimationMixer(src);
            var out_ = new Dictionary<string, THREE.AnimationClip>();
            var world = new Dictionary<THREE.Object3D, THREE.Quaternion>();
            var done = new Dictionary<THREE.AnimationClip, THREE.AnimationClip>();
            foreach (var entry in clips)
            {
                var name = entry.Key; var clip = entry.Value;
                THREE.AnimationClip made;
                if (done.TryGetValue(clip, out made) && made != null) { out_[name] = made; continue; }
                mixer.stopAllAction();
                var action = mixer.clipAction(clip);
                action.play();
                var n = (int)Math.max(2, Math.round(clip.duration * FPS) + 1);
                // PORT: times / v / pos are Float32Arrays on the web; Math.fround keeps the stored numbers the same.
                var times = new double[n];
                var rot = info.Where((i) => i.s != null).Select((i) => new Rot { i = i, v = new double[n * 4], last = new THREE.Quaternion() }).ToList();
                var pos = new double[n * 3];
                for (int f = 0; f < n; f++)
                {
                    var t = Math.min(clip.duration, ((double)f / (n - 1)) * clip.duration);
                    times[f] = Math.fround(t);
                    mixer.setTime(Math.min(t, clip.duration - 1e-4));
                    src.updateMatrixWorld(true);
                    foreach (var i in info)
                    {
                        var pw = i.parentRest ?? world[i.b.parent];
                        var w = i.s != null ? wquat(i.s).multiply(i.sRestInv).multiply(i.@base) : pw.clone().multiply(i.restLocal);
                        world[i.b] = w;
                    }
                    foreach (var r in rot)
                    {
                        var pw = r.i.parentRest ?? world[r.i.b.parent];
                        var local = pw.clone().invert().multiply(world[r.i.b]);
                        if (f > 0 && local.dot(r.last) < 0) local.set(-local.x, -local.y, -local.z, -local.w); // shortest way round
                        r.last.copy(local);
                        local.toArray(r.v, f * 4);
                        for (int e = 0; e < 4; e++) r.v[f * 4 + e] = Math.fround(r.v[f * 4 + e]);
                    }
                    if (hips != null && sHips != null && hipRest != null && sHipRest != null)
                    {
                        var d = wpos(sHips).sub(sHipRest).multiplyScalar(k).applyMatrix3(toHipParent);
                        hipRest.clone().add(d).toArray(pos, f * 3);
                        for (int e = 0; e < 3; e++) pos[f * 3 + e] = Math.fround(pos[f * 3 + e]);
                    }
                }
                var tracks = rot.Select((r) => (THREE.KeyframeTrack)new THREE.QuaternionKeyframeTrack($"{r.i.b.name}.quaternion", times, r.v)).ToList();
                if (hips != null) tracks.Add(new THREE.VectorKeyframeTrack("Hips.position", times, pos));
                var made2 = new THREE.AnimationClip(clip.name, clip.duration, tracks);
                done[clip] = made2;
                out_[name] = made2;
                mixer.uncacheClip(clip);
            }
            return out_;
        }

        /** Put every bone back in the pose the mesh was skinned in (the files arrive with the bones left in some other pose). */
        internal static void bindPose(THREE.Object3D root)
        {
            root.updateMatrixWorld(true);
            root.traverse((o) =>
            {
                var sm = o as THREE.SkinnedMesh;
                if (sm == null || !sm.isSkinnedMesh) return;
                var idx = new Dictionary<THREE.Object3D, int>();
                for (int bi = 0; bi < sm.skeleton.bones.Count; bi++) { var sb = sm.skeleton.bones[bi]; if (sb != null) idx[sb] = bi; }
                var m = new THREE.Matrix4();
                root.traverse((b) =>
                { // parents first
                    int i;
                    if (!idx.TryGetValue(b, out i)) return;
                    b.matrixWorld.copy(sm.skeleton.boneInverses[i]).invert();
                    m.copy(b.parent.matrixWorld).invert().multiply(b.matrixWorld);
                    m.decompose(b.position, b.quaternion, b.scale);
                });
            });
            root.updateMatrixWorld(true);
        }

        /**
         * Held things (swords, staffs, spears, shields) come skinned to whatever bone was nearest in the T-pose, often a leg,
         * so they bend like rubber. In the T-pose everything out past the wrist is the hand and what it holds: lock that to the hand.
         */
        // type Side = 'Left' | 'Right';
        /** Which hand holds something, per character file. Empty-handed characters are left alone (loose sleeves must stay soft). */
        static readonly Dictionary<string, string[]> HELD = new Dictionary<string, string[]>
        {
            { "hero0", new[] { "Right" } }, { "hero1", new[] { "Right" } }, { "hero2", new[] { "Right" } }, { "hero3", new[] { "Right" } },
            { "guard", new[] { "Right" } }, { "mira", new[] { "Right" } }, { "lysa", new[] { "Right" } }, { "bram", new[] { "Right" } }, { "elder", new[] { "Right" } }, { "boss", new[] { "Right" } }, { "orc", new[] { "Right" } }, { "archer", new[] { "Left" } },
        };
        internal static void stiffenHeld(THREE.Object3D root, double height, string[] sides)
        {
            var hips = root.getObjectByName("Hips");
            if (hips == null) return;
            var hx = wpos(hips).x;
            root.traverse((ob) =>
            {
                var sm = ob as THREE.SkinnedMesh;
                if (sm == null || !sm.isSkinnedMesh) return;
                THREE.BufferGeometry g = sm.geometry; THREE.BufferAttribute pos = g.getAttribute("position"), si = g.getAttribute("skinIndex"), sw = g.getAttribute("skinWeight");
                if (pos == null || si == null || sw == null) return;
                double[] idx = new double[pos.count * 4], wt = new double[pos.count * 4];
                for (int i = 0; i < pos.count; i++) for (int k = 0; k < 4; k++) { idx[i * 4 + k] = si.getComponent(i, k); wt[i * 4 + k] = sw.getComponent(i, k); }
                var p = new THREE.Vector3();
                sm.skeleton.update();
                foreach (var side in sides)
                {
                    THREE.Object3D elbowB = root.getObjectByName($"{side}ForeArm"), handB = root.getObjectByName($"{side}Hand");
                    var bi = handB is THREE.Bone ? sm.skeleton.bones.IndexOf((THREE.Bone)handB) : -1;
                    if (elbowB == null || handB == null || bi < 0) continue;
                    THREE.Vector3 e = wpos(elbowB), h = wpos(handB);
                    double sg = Math.sign(e.x - hx);
                    double dir = sg != 0 ? sg : 1, edge = h.x - dir * height * 0.085; // a little inside the wrist
                    for (int i = 0; i < pos.count; i++)
                    {
                        sm.getVertexPosition(i, p).applyMatrix4(sm.matrixWorld); // where the renderer draws it in the rest pose
                        if ((p.x - edge) * dir <= 0) continue; // not out past the wrist (capes and sleeves stay soft)
                        idx[i * 4] = bi; wt[i * 4] = 1;
                        for (int k = 1; k < 4; k++) { idx[i * 4 + k] = 0; wt[i * 4 + k] = 0; }
                    }
                }
                g.setAttribute("skinIndex", new THREE.BufferAttribute(idx, 4));
                g.setAttribute("skinWeight", new THREE.BufferAttribute(wt, 4));
            });
        }

        // (AiOpts is declared at the top of this file, as a top-level class)

        // PORT: no GLTFLoader instance: files are read with Assets.bytes and parsed with THREE.GLTFLoader.parse.
        static readonly Dictionary<string, Task<KnightAsset>> assets = new Dictionary<string, Task<KnightAsset>>();
        static readonly Dictionary<string, KnightAsset> ready = new Dictionary<string, KnightAsset>();
        public static bool aiReady(string name) { return ready.ContainsKey(name); }
        public static KnightAsset aiAsset(string name) { return ready[name]; }

        /** Load an AI character and hand it back as a knight-style asset: same clips, same facing, feet on the ground. */
        public static Task<KnightAsset> loadAi(string name, IList<KnightAsset> sources, AiOpts o)
        {
            var key = o.key ?? name;
            Task<KnightAsset> p;
            if (assets.TryGetValue(key, out p) && p != null) return p;
            Func<Task<KnightAsset>> run = async () =>
            {
                // PORT: a missing file throws here, which fails the task like the web's failed download (callers rely on their catch fallbacks).
                var bytes = Assets.bytes("Models/ai/" + name + ".glb");
                if (bytes == null) throw new Exception("AI model not found: " + name);
                await Engine.NextFrame();
                var gltf = THREE.GLTFLoader.parse(bytes);
                await Engine.NextFrame();
                var inner = gltf.scene;
                var wrap = new THREE.Group();
                wrap.add(inner);
                bindPose(inner);
                Func<string, THREE.Object3D> bone = (n) => inner.getObjectByName(n);
                var kn = sources[0].scene;
                kn.updateMatrixWorld(true);
                // face the way the knight faces (the meshes come out of the generator facing sideways)
                THREE.Object3D tl = bone("LeftArm"), tr = bone("RightArm"), sl = kn.getObjectByName("uarmL"), sr = kn.getObjectByName("uarmR");
                if (tl != null && tr != null && sl != null && sr != null) inner.rotation.y = yawOf(wpos(sl).sub(wpos(sr))) - yawOf(wpos(tl).sub(wpos(tr)));
                inner.updateMatrixWorld(true);
                // size it by the skeleton (a spear or hat must not shrink the body), feet at y = 0, hips over the origin
                THREE.Object3D top = bone("head_end") ?? bone("Head"), toe = bone("LeftToeBase") ?? bone("LeftFoot"), hips = bone("Hips");
                if (top != null && toe != null && hips != null)
                {
                    var span = wpos(top).y - wpos(toe).y;
                    inner.scale.multiplyScalar((o.height * 0.96) / Math.max(0.01, span));
                    inner.updateMatrixWorld(true);
                    var h = wpos(hips);
                    inner.position.set(-h.x, -(wpos(toe).y - o.height * 0.035), -h.z);
                }
                inner.traverse((ob) =>
                {
                    if (!ob.isMesh) return;
                    var m = (THREE.Mesh)ob;
                    m.castShadow = true;
                    m.frustumCulled = false;
                    var mt = (THREE.MeshStandardMaterial)m.material;
                    mt.metalness = Math.min(mt.metalness, 0.6); // the game has little to reflect: full metal reads as black
                    mt.roughness = Math.max(mt.roughness, 0.55);
                    if (o.lift != null && o.lift.Value != 0)
                    { // dark, rusty textures: let the paint glow a little so the figure never sinks into black
                        mt.metalness = 0; mt.emissiveMap = mt.map; mt.emissive.setScalar(o.lift.Value);
                        if (mt.map != null) { mt.map.magFilter = THREE.NearestFilter; mt.map.needsUpdate = true; } // crunchy texels, like an old console
                    }
                });
                wrap.updateMatrixWorld(true);
                if (o.post != null) { o.post(inner, wrap); wrap.updateMatrixWorld(true); }
                string[] held;
                if (HELD.TryGetValue(name, out held)) stiffenHeld(inner, o.height, held);
                var sword = o.sword != null ? new THREE.Quaternion().setFromEuler(new THREE.Euler(o.sword[0], o.sword[1], o.sword[2])) : null;
                var clips = new Dictionary<string, THREE.AnimationClip>();
                foreach (var s in sources)
                {
                    await Engine.NextFrame();
                    foreach (var kv in retarget(s.scene, s.clips.Where((e) => !clips.ContainsKey(e.Key)).ToList(), wrap, sword)) clips[kv.Key] = kv.Value;
                }
                if (o.moves != null) foreach (var kv in o.moves(inner, wrap)) clips[kv.Key] = kv.Value; // hand-authored clips replace the borrowed ones of the same name
                var asset = new KnightAsset { scene = wrap, clips = clips };
                ready[key] = asset;
                ready[name] = asset;
                return asset;
            };
            p = run();
            assets[key] = p;
            return p;
        }

        // ---------------------------------------------------------------------------------------------
        // Creatures without a skeleton (wolf, spider, slime, imp): the mesh is bent on the graphics card.
        // ---------------------------------------------------------------------------------------------
        // (BeastKind, Beast are declared at the top of this file, as top-level types)
        class BeastAsset { public THREE.Object3D scene; public THREE.Vector3 size; }
        static readonly Dictionary<string, BeastAsset> beasts = new Dictionary<string, BeastAsset>();
        public static bool beastReady(string name) { return beasts.ContainsKey(name); }

        // PORT: the TS options object `{ length?, height?, yaw? }` is named optional arguments: loadBeast("wolf", length: 2.7)
        public static async Task loadBeast(string name, double? length = null, double? height = null, double? yaw = null)
        {
            if (beasts.ContainsKey(name)) return;
            // PORT: a missing file throws, which fails the task like the web's failed download.
            var bytes = Assets.bytes("Models/ai/" + name + ".glb");
            if (bytes == null) throw new Exception("Beast model not found: " + name);
            await Engine.NextFrame();
            var gltf = THREE.GLTFLoader.parse(bytes);
            await Engine.NextFrame();
            var inner = gltf.scene;
            inner.rotation.y = yaw ?? -Math.PI / 2; // generator's +X → the game's +Z
            inner.updateMatrixWorld(true);
            var box = new THREE.Box3().setFromObject(inner);
            var size = box.getSize(new THREE.Vector3());
            var s = length != null && length.Value != 0 ? length.Value / size.z : (height ?? 1) / size.y;
            inner.scale.multiplyScalar(s);
            inner.updateMatrixWorld(true);
            box.setFromObject(inner);
            var c = box.getCenter(new THREE.Vector3());
            inner.position.set(-c.x, -box.min.y, -c.z);
            inner.updateMatrixWorld(true);
            // bake the placement into the vertices so the shader works in tidy model space (z = nose, y = up)
            inner.traverse((ob) =>
            {
                if (!ob.isMesh) return;
                var m = (THREE.Mesh)ob;
                var g = m.geometry.clone();
                // the files store positions as packed integers; unpack to plain numbers before moving them
                // PORT: the Unity files are already plain numbers; this stays as a plain copy.
                foreach (var key in new[] { "position", "normal" })
                {
                    var at = g.getAttribute(key);
                    if (at == null) continue;
                    var f = new double[at.count * 3];
                    for (int i = 0; i < at.count; i++) { f[i * 3] = at.getX(i); f[i * 3 + 1] = at.getY(i); f[i * 3 + 2] = at.getZ(i); }
                    g.setAttribute(key, new THREE.BufferAttribute(f, 3));
                }
                g.deleteAttribute("tangent");
                m.geometry = g.applyMatrix4(m.matrixWorld);
                m.position.set(0, 0, 0); m.quaternion.identity(); m.scale.set(1, 1, 1);
            });
            var flat = new THREE.Group();
            inner.traverse((ob) => { if (ob.isMesh) flat.add(ob.clone()); });
            beasts[name] = new BeastAsset { scene = flat, size = box.getSize(new THREE.Vector3()) };
        }

        // PORT: the GLSL vertex bending (`BEND[kind]`, patched in with onBeforeCompile) is the Unity shader
        // "Embervale/LitBeast" / "Embervale/LitBeastFade" (uniforms uT, uMove, uAtk, uH, uL and Kind: 0 wolf, 1 spider, 2 slime, 3 imp):
        //   wolf   - four legs: everything below the belly swings fore and aft, front and back pairs in opposite phase
        //   spider - eight legs: the further from the body, the more a leg lifts and sweeps, neighbours alternate
        //   slime  - jelly: squash and stretch around the base, a slow wobble that travels up the body
        //   imp    - hovering imp: wings (far from the spine) flap, the body bobs and leans into a cast

        static readonly bool GRIM = location.param("look") != "old";
        /** A fresh, independently animated copy of a loaded beast. */
        public static Beast makeBeast(string name, string kind, string tintHex = null)
        {
            var a = beasts[name];
            var root = new THREE.Group();
            var uni = new BeastUni { uT = new THREE.Uniform<double>(Math.random() * 10), uMove = new THREE.Uniform<double>(0), uAtk = new THREE.Uniform<double>(0) };
            var mats = new List<THREE.MeshStandardMaterial>();
            var seen = new Dictionary<THREE.Material, THREE.MeshStandardMaterial>();
            foreach (var ch in a.scene.children)
            {
                var m = (THREE.Mesh)ch.clone();
                var src = (THREE.MeshStandardMaterial)m.material;
                THREE.MeshStandardMaterial mt;
                if (!seen.TryGetValue(src, out mt))
                {
                    mt = (THREE.MeshStandardMaterial)src.clone();
                    mt.metalness = Math.min(mt.metalness, 0.5);
                    if (tintHex != null && tintHex.Length > 0) mt.color.multiply(new THREE.Color(tintHex));
                    if (kind == "slime") { mt.transparent = true; mt.opacity = 0.9; mt.roughness = 0.25; }
                    if (GRIM)
                    {
                        // grim look: no shine, chunky texels, a little self-light so dark fur does not sink into black; the slime turns to bile and rust
                        mt.metalness = 0; mt.metalnessMap = null; mt.roughnessMap = null; mt.normalMap = null;
                        mt.roughness = kind == "slime" ? 0.55 : 0.92;
                        if (mt.map != null) { mt.map.magFilter = THREE.NearestFilter; mt.map.needsUpdate = true; mt.emissiveMap = mt.map; mt.emissive.setScalar(0.38); mt.emissiveIntensity = 1; }
                        if (kind == "slime") { var bile = new THREE.Color("#f09a3c"); mt.color.multiply(bile); mt.emissive.copy(bile).multiplyScalar(0.22); mt.opacity = 0.94; }
                        else mt.color.multiply(new THREE.Color(kind == "wolf" ? "#b8aca0" : "#b09a90"));
                    }
                    mt.userData["baseEmissive"] = mt.emissive.clone();
                    mt.userData["baseIntensity"] = mt.emissiveIntensity;
                    // PORT: onBeforeCompile + customProgramCacheKey → the Unity beast shader and its uniforms (uT, uMove, uAtk are shared with `uni`).
                    mt.shader = mt.transparent ? "Embervale/LitBeastFade" : "Embervale/LitBeast";
                    mt.uniforms = new Dictionary<string, THREE.IUniform>
                    {
                        { "uT", uni.uT }, { "uMove", uni.uMove }, { "uAtk", uni.uAtk },
                        { "uH", new THREE.Uniform<double>(a.size.y) }, { "uL", new THREE.Uniform<double>(a.size.z) },
                        { "Kind", new THREE.Uniform<double>(kind == "wolf" ? 0 : kind == "spider" ? 1 : kind == "slime" ? 2 : 3) },
                    };
                    seen[src] = mt;
                    mats.Add(mt);
                }
                m.material = mt;
                m.castShadow = true;
                m.frustumCulled = false;
                root.add(m);
            }
            return new Beast { root = root, mats = mats, uni = uni, kind = kind };
        }
    }
}
