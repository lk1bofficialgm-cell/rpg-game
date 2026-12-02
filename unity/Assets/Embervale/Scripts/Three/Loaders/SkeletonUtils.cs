// three.js SkeletonUtils.clone (examples/jsm/utils/SkeletonUtils.js) in C#.
// Pure C#: nothing from UnityEngine in this file.
//
//   var model = THREE.SkeletonUtils.clone(asset.scene);      (knight.ts: `cloneSkinned(asset.scene)`)
using System;
using System.Collections.Generic;

public static partial class THREE
{
    public static class SkeletonUtils
    {
        /// <summary>
        /// Clones the given 3D object and its descendants, ensuring that any `SkinnedMesh` instances are
        /// correctly associated with their bones. Bones are also cloned, and must be descendants of the
        /// object passed to this method. Other data, like geometries and materials, are reused by reference.
        /// </summary>
        public static Object3D clone(Object3D source)
        {
            var sourceLookup = new Dictionary<Object3D, Object3D>();
            var cloneLookup = new Dictionary<Object3D, Object3D>();

            var clone = source.clone();

            parallelTraverse(source, clone, (sourceNode, clonedNode) =>
            {
                sourceLookup[clonedNode] = sourceNode;
                cloneLookup[sourceNode] = clonedNode;
            });

            clone.traverse((node) =>
            {
                if (!node.isSkinnedMesh) return;

                var clonedMesh = (SkinnedMesh)node;
                var sourceMesh = (SkinnedMesh)sourceLookup[node];
                // (a skinned mesh that was never bound has nothing to re-bind)
                if (sourceMesh.skeleton == null) return;
                var sourceBones = sourceMesh.skeleton.bones;

                clonedMesh.skeleton = sourceMesh.skeleton.clone();
                // the clone uses the very same list of bone inverses, like three.js (`new Skeleton( bones, boneInverses )` keeps the array)
                clonedMesh.skeleton.boneInverses = sourceMesh.skeleton.boneInverses;
                clonedMesh.bindMatrix.copy(sourceMesh.bindMatrix);

                var bones = new List<Bone>(sourceBones.Count);
                for (int i = 0; i < sourceBones.Count; i++)
                {
                    Object3D bone;
                    bones.Add(sourceBones[i] != null && cloneLookup.TryGetValue(sourceBones[i], out bone) ? (Bone)bone : null);
                }
                clonedMesh.skeleton.bones = bones;

                clonedMesh.bind(clonedMesh.skeleton, clonedMesh.bindMatrix);
            });

            return clone;
        }

        static void parallelTraverse(Object3D a, Object3D b, Action<Object3D, Object3D> callback)
        {
            callback(a, b);

            for (int i = 0; i < a.children.Count; i++)
            {
                parallelTraverse(a.children[i], b.children[i], callback);
            }
        }
    }
}
