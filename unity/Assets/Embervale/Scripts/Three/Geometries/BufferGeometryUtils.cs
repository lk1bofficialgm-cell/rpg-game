// three.js r180 BufferGeometryUtils (examples/jsm/utils/BufferGeometryUtils.js) in C#: mergeGeometries and mergeAttributes.
// Same rules as three.js: every geometry must have the same set of attributes and all or none must be indexed,
// otherwise the result is null (three.js logs an error and returns null).
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;

public static partial class THREE
{
    public static class BufferGeometryUtils
    {
        /// <summary>
        /// Merges a set of geometries into a single instance. All geometries must have compatible attributes.
        /// With useGroups, each input geometry becomes one group (materialIndex = its place in the list).
        /// Returns null when the geometries do not fit together.
        /// </summary>
        public static BufferGeometry mergeGeometries(IList<BufferGeometry> geometries, bool useGroups = false)
        {
            bool isIndexed = geometries[0].index != null;

            var attributesUsed = new HashSet<string>(geometries[0].attributes.map.Keys);

            var attributeNames = new List<string>(); // insertion order, like the keys of the JS object
            var attributes = new Dictionary<string, List<BufferAttribute>>();

            var mergedGeometry = new BufferGeometry();

            int offset = 0;

            for (int i = 0; i < geometries.Count; ++i)
            {
                var geometry = geometries[i];
                int attributesCount = 0;

                // ensure that all geometries are indexed, or none

                if (isIndexed != (geometry.index != null))
                {
                    Embervale.JS.warn("THREE.BufferGeometryUtils: .mergeGeometries() failed with geometry at index " + i + ". All geometries must have compatible attributes; make sure index attribute exists among all geometries, or in none of them.");
                    return null;
                }

                // gather attributes, exit early if they're different

                foreach (var kv in geometry.attributes.map)
                {
                    string name = kv.Key;

                    if (!attributesUsed.Contains(name))
                    {
                        Embervale.JS.warn("THREE.BufferGeometryUtils: .mergeGeometries() failed with geometry at index " + i + ". All geometries must have compatible attributes; make sure \"" + name + "\" attribute exists among all geometries, or in none of them.");
                        return null;
                    }

                    List<BufferAttribute> list;
                    if (!attributes.TryGetValue(name, out list)) { list = new List<BufferAttribute>(); attributes[name] = list; attributeNames.Add(name); }

                    list.Add(kv.Value);

                    attributesCount++;
                }

                // ensure geometries have the same number of attributes

                if (attributesCount != attributesUsed.Count)
                {
                    Embervale.JS.warn("THREE.BufferGeometryUtils: .mergeGeometries() failed with geometry at index " + i + ". Make sure all geometries have the same number of attributes.");
                    return null;
                }

                if (useGroups)
                {
                    int count;

                    if (isIndexed)
                    {
                        count = geometry.index.count;
                    }
                    else if (geometry.attributes.position != null)
                    {
                        count = geometry.attributes.position.count;
                    }
                    else
                    {
                        Embervale.JS.warn("THREE.BufferGeometryUtils: .mergeGeometries() failed with geometry at index " + i + ". The geometry must have either an index or a position attribute");
                        return null;
                    }

                    mergedGeometry.addGroup(offset, count, i);

                    offset += count;
                }
            }

            // merge indices

            if (isIndexed)
            {
                int indexOffset = 0;
                var mergedIndex = new List<int>();

                for (int i = 0; i < geometries.Count; ++i)
                {
                    var index = geometries[i].index;

                    for (int j = 0; j < index.count; ++j)
                    {
                        mergedIndex.Add(index.geti(j) + indexOffset);
                    }

                    indexOffset += geometries[i].attributes.position.count;
                }

                mergedGeometry.setIndex(mergedIndex);
            }

            // merge attributes

            foreach (string name in attributeNames)
            {
                var mergedAttribute = mergeAttributes(attributes[name]);

                if (mergedAttribute == null)
                {
                    Embervale.JS.warn("THREE.BufferGeometryUtils: .mergeGeometries() failed while trying to merge the " + name + " attribute.");
                    return null;
                }

                mergedGeometry.setAttribute(name, mergedAttribute);
            }

            return mergedGeometry;
        }

        /// <summary>Joins attributes end to end. Returns null when item sizes or `normalized` differ.</summary>
        public static BufferAttribute mergeAttributes(IList<BufferAttribute> attributes)
        {
            int itemSize = -1;
            bool normalized = false;
            int arrayLength = 0;

            for (int i = 0; i < attributes.Count; ++i)
            {
                var attribute = attributes[i];

                if (itemSize == -1) { itemSize = attribute.itemSize; normalized = attribute.normalized; }
                if (itemSize != attribute.itemSize)
                {
                    Embervale.JS.warn("THREE.BufferGeometryUtils: .mergeAttributes() failed. BufferAttribute.itemSize must be consistent across matching attributes.");
                    return null;
                }

                if (normalized != attribute.normalized)
                {
                    Embervale.JS.warn("THREE.BufferGeometryUtils: .mergeAttributes() failed. BufferAttribute.normalized must be consistent across matching attributes.");
                    return null;
                }

                arrayLength += attribute.count * itemSize;
            }

            var array = new double[arrayLength];
            var result = new BufferAttribute(array, itemSize, normalized);
            int offset = 0;

            for (int i = 0; i < attributes.Count; ++i)
            {
                var attribute = attributes[i];

                Array.Copy(attribute.array, 0, array, offset, attribute.count * itemSize);

                offset += attribute.count * itemSize;
            }

            return result;
        }
    }
}
