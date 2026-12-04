// Port of web/src/cdmobs.ts
// The owner's Claude Design monsters and props, wrapped for the game:
// draw-call merging, hit-flash data, and a Model with the joints the game animates.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static Embervale.CdMobKit;
using static Embervale.CdProps;

namespace Embervale
{
    public static partial class Cdmobs
    {
        // export type CdId = 'orc' | 'goblin' | 'skeleton' | 'ghoul' | 'spider' | 'wolf' | 'knight' | 'imp' | 'slime' | 'cultist';
        // (a string union: plain `string` here, same literals)
        public static readonly List<MobDef> CD_MOBS = MOBS;

        class Bucket { public THREE.Object3D g; public THREE.Material mat; public List<THREE.Object3D> list; }

        /** Join static meshes that share a material inside each moving joint (never the joints themselves). */
        static void mergeStatic(THREE.Object3D root, HashSet<THREE.Object3D> keep)
        {
            root.updateMatrixWorld(true);
            Func<THREE.Object3D, bool> isPivot = (o) => o == root || keep.Contains(o);
            Func<THREE.Object3D, THREE.Object3D> owner = (o) => { var p = o.parent; while (p != null && !isPivot(p)) p = p.parent; return p; };
            var buckets = new Dictionary<string, Bucket>();
            root.traverse((o) =>
            {
                var m = o;
                // PORT: `Array.isArray(m.material)` is `m.materials != null` in this THREE layer (several materials on one mesh)
                if (!m.isMesh || keep.Contains(m) || ((THREE.Mesh)m).materials != null) return;
                var g = owner(m); if (g == null) return;
                string key = g.uuid + "|" + m.material.uuid;
                if (!buckets.ContainsKey(key)) buckets[key] = new Bucket { g = g, mat = m.material, list = new List<THREE.Object3D>() };
                buckets[key].list.Add(m);
            });
            THREE.Matrix4 inv = new THREE.Matrix4(), mm = new THREE.Matrix4();
            foreach (var bucket in buckets.Values)
            {
                var g = bucket.g; var mat = bucket.mat; var list = bucket.list;
                if (list.Count < 2) continue;
                inv.copy(g.matrixWorld).invert();
                var geos = list.Select((o) => { mm.multiplyMatrices(inv, o.matrixWorld); return (o.geometry.index != null ? o.geometry.toNonIndexed() : o.geometry.clone()).applyMatrix4(mm); }).ToList();
                Func<THREE.BufferGeometry, string> sig = (x) => string.Join(",", x.attributes.keys.OrderBy((s) => s, StringComparer.Ordinal));
                if (geos.Any((x) => sig(x) != sig(geos[0]))) continue;
                var merged = THREE.BufferGeometryUtils.mergeGeometries(geos, false);
                if (merged == null) continue;
                foreach (var o in list) o.removeFromParent();
                var one = new THREE.Mesh(merged, mat); one.castShadow = true; g.add(one);
            }
        }

        static List<THREE.MeshStandardMaterial> finish(THREE.Object3D root)
        {
            var mats = new List<THREE.MeshStandardMaterial>();
            root.traverse((o) =>
            {
                var m = o;
                if (!m.isMesh) return;
                m.castShadow = true;
                var mt = m.material as THREE.MeshStandardMaterial;
                if (!mats.Contains(mt)) mats.Add(mt);
            });
            // the game's hit flash restores these (every material needs them)
            foreach (var m in mats) { m.userData["baseEmissive"] = m.emissive.clone(); m.userData["baseIntensity"] = m.emissiveIntensity; }
            return mats;
        }

        /** A Claude Design monster at game size. `tint` recolors the slime gel (cave variant). */
        public static Model cdMob(string id, double scale = 0.92, string tint = null)
        {
            var inner = buildMob(id);
            var rig = (Dictionary<string, THREE.Object3D>)inner.userData["rig"];
            var keep = new HashSet<THREE.Object3D>(rig.Values);
            mergeStatic(inner, keep);
            if (tint != null && tint.Length > 0) inner.traverse((o) => { var m = o.material; if (m != null && Regex.IsMatch(m.name, "slime_(gel|core|pustule|acid)")) { var c = m.clone(); c.color.lerp(new THREE.Color(tint), 0.75); o.material = c; } });
            var root = new THREE.Group();
            inner.scale.multiplyScalar(scale);
            root.add(inner);
            var mats = finish(root);
            var update = (Action<string, double>)inner.userData["update"];
            return new Model { root = root, mats = mats, parts = new Dictionary<string, THREE.Object3D>(rig) { ["cdInner"] = inner }, cd = new CdModel { id = id, update = update, rig = rig } };
        }

        /** A Claude Design prop (trees, rocks, fences, camp things). */
        public static THREE.Group cdProp(string id, double scale = 1)
        {
            var g = buildProp(id);
            mergeStatic(g, new HashSet<THREE.Object3D>());
            g.scale.setScalar(scale);
            g.traverse((o) => { var m = o; if (m.isMesh) { m.castShadow = true; m.receiveShadow = true; } });
            return g;
        }
    }
}
