// three.js BufferAttribute and BufferGeometry in C#.
// The shape makers (BoxGeometry, CylinderGeometry, ...) live in ../Geometries and build on this.
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    public class BufferAttribute
    {
        public double[] array;
        public int itemSize;
        public bool normalized;
        public string name = "";
        /// <summary>Goes up each time the data changes, so the renderer knows to re-upload.</summary>
        public int version;
        public bool needsUpdate { get { return false; } set { if (value) version++; } }
        public int usage;
        public BufferAttribute setUsage(int u) { usage = u; return this; }

        public BufferAttribute(double[] array, int itemSize, bool normalized = false) { this.array = array; this.itemSize = itemSize; this.normalized = normalized; }
        public BufferAttribute(IList<double> list, int itemSize, bool normalized = false)
        {
            array = new double[list.Count]; list.CopyTo(array, 0); this.itemSize = itemSize; this.normalized = normalized;
        }
        public BufferAttribute(float[] list, int itemSize, bool normalized = false)
        {
            array = new double[list.Length]; for (int i = 0; i < list.Length; i++) array[i] = list[i]; this.itemSize = itemSize; this.normalized = normalized;
        }
        public BufferAttribute(int[] list, int itemSize)
        {
            array = new double[list.Length]; for (int i = 0; i < list.Length; i++) array[i] = list[i]; this.itemSize = itemSize;
        }
        /// <summary>A zero-filled attribute for `count` items.</summary>
        public static BufferAttribute zeros(int count, int itemSize) { return new BufferAttribute(new double[count * itemSize], itemSize); }

        public int count { get { return itemSize == 0 ? 0 : array.Length / itemSize; } }
        public double getX(int i) { return array[i * itemSize]; }
        public double getY(int i) { return array[i * itemSize + 1]; }
        public double getZ(int i) { return array[i * itemSize + 2]; }
        public double getW(int i) { return array[i * itemSize + 3]; }
        /// <summary>The value as a whole number (for index attributes).</summary>
        public int geti(int i) { return (int)array[i * itemSize]; }
        public double getComponent(int i, int c) { return array[i * itemSize + c]; }
        public BufferAttribute setComponent(int i, int c, double v) { array[i * itemSize + c] = v; return this; }
        public BufferAttribute setX(int i, double x) { array[i * itemSize] = x; return this; }
        public BufferAttribute setY(int i, double y) { array[i * itemSize + 1] = y; return this; }
        public BufferAttribute setZ(int i, double z) { array[i * itemSize + 2] = z; return this; }
        public BufferAttribute setW(int i, double w) { array[i * itemSize + 3] = w; return this; }
        public BufferAttribute setXY(int i, double x, double y) { i *= itemSize; array[i] = x; array[i + 1] = y; return this; }
        public BufferAttribute setXYZ(int i, double x, double y, double z) { i *= itemSize; array[i] = x; array[i + 1] = y; array[i + 2] = z; return this; }
        public BufferAttribute setXYZW(int i, double x, double y, double z, double w) { i *= itemSize; array[i] = x; array[i + 1] = y; array[i + 2] = z; array[i + 3] = w; return this; }
        /// <summary>Like TypedArray.set: copy `values` into the array starting at `offset` (in numbers, not items).</summary>
        public BufferAttribute set(IList<double> values, int offset = 0) { for (int i = 0; i < values.Count; i++) array[offset + i] = values[i]; return this; }
        public BufferAttribute clone() { var a = new BufferAttribute((double[])array.Clone(), itemSize, normalized); a.name = name; a.usage = usage; return a; }
        public BufferAttribute copy(BufferAttribute s) { array = (double[])s.array.Clone(); itemSize = s.itemSize; normalized = s.normalized; name = s.name; version++; return this; }
        public BufferAttribute copyAt(int index1, BufferAttribute attribute, int index2)
        {
            index1 *= itemSize; index2 *= attribute.itemSize;
            for (int i = 0; i < itemSize; i++) array[index1 + i] = attribute.array[index2 + i];
            return this;
        }
        public BufferAttribute applyMatrix4(Matrix4 m)
        {
            var v = new Vector3();
            for (int i = 0, l = count; i < l; i++) { v.fromBufferAttribute(this, i); v.applyMatrix4(m); setXYZ(i, v.x, v.y, v.z); }
            return this;
        }
        public BufferAttribute applyMatrix3(Matrix3 m)
        {
            var v = new Vector3();
            for (int i = 0, l = count; i < l; i++) { v.fromBufferAttribute(this, i); v.applyMatrix3(m); setXYZ(i, v.x, v.y, v.z); }
            return this;
        }
        public BufferAttribute applyNormalMatrix(Matrix3 m)
        {
            var v = new Vector3();
            for (int i = 0, l = count; i < l; i++) { v.fromBufferAttribute(this, i); v.applyNormalMatrix(m); setXYZ(i, v.x, v.y, v.z); }
            return this;
        }
        public BufferAttribute transformDirection(Matrix4 m)
        {
            var v = new Vector3();
            for (int i = 0, l = count; i < l; i++) { v.fromBufferAttribute(this, i); v.transformDirection(m); setXYZ(i, v.x, v.y, v.z); }
            return this;
        }
    }
    /// <summary>Same thing under the three.js names for typed attributes.</summary>
    public class Float32BufferAttribute : BufferAttribute
    {
        public Float32BufferAttribute(double[] array, int itemSize, bool normalized = false) : base(array, itemSize, normalized) { }
        public Float32BufferAttribute(IList<double> list, int itemSize, bool normalized = false) : base(list, itemSize, normalized) { }
    }
    public class InstancedBufferAttribute : BufferAttribute
    {
        public InstancedBufferAttribute(double[] array, int itemSize, bool normalized = false) : base(array, itemSize, normalized) { }
    }

    public class GeometryGroup { public int start, count, materialIndex; }

    /// <summary>geo.attributes.position etc. Named ones are properties; any name works through get/set.</summary>
    public class AttributeMap
    {
        public readonly Dictionary<string, BufferAttribute> map = new Dictionary<string, BufferAttribute>();
        public BufferAttribute this[string name]
        {
            get { BufferAttribute a; return map.TryGetValue(name, out a) ? a : null; }
            set { if (value == null) map.Remove(name); else map[name] = value; }
        }
        public BufferAttribute position { get { return this["position"]; } set { this["position"] = value; } }
        public BufferAttribute normal { get { return this["normal"]; } set { this["normal"] = value; } }
        public BufferAttribute uv { get { return this["uv"]; } set { this["uv"] = value; } }
        public BufferAttribute color { get { return this["color"]; } set { this["color"] = value; } }
        public BufferAttribute skinIndex { get { return this["skinIndex"]; } set { this["skinIndex"] = value; } }
        public BufferAttribute skinWeight { get { return this["skinWeight"]; } set { this["skinWeight"] = value; } }
        public IEnumerable<string> keys { get { return new List<string>(map.Keys); } }
    }

    public partial class BufferGeometry
    {
        public string uuid = MathUtils.generateUUID();
        public string name = "";
        public string type = "BufferGeometry";
        public BufferAttribute index;
        public AttributeMap attributes = new AttributeMap();
        public List<GeometryGroup> groups = new List<GeometryGroup>();
        public Box3 boundingBox;
        public Sphere boundingSphere;
        public Dictionary<string, object> userData = new Dictionary<string, object>();
        /// <summary>Bumped by setIndex / setAttribute / deleteAttribute; the renderer also adds up attribute versions.</summary>
        public int structureVersion;
        /// <summary>Renderer cache slot (the Unity mesh made from this geometry). Not for game code.</summary>
        public object _gpu, _gpuFlat;

        public BufferGeometry() { }

        public BufferAttribute getIndex() { return index; }
        public BufferGeometry setIndex(BufferAttribute idx) { index = idx; structureVersion++; return this; }
        public BufferGeometry setIndex(IList<int> idx)
        {
            if (idx == null) { index = null; structureVersion++; return this; }
            var a = new double[idx.Count]; for (int i = 0; i < a.Length; i++) a[i] = idx[i];
            index = new BufferAttribute(a, 1); structureVersion++; return this;
        }
        public BufferAttribute getAttribute(string name) { return attributes[name]; }
        public BufferGeometry setAttribute(string name, BufferAttribute attribute) { attributes[name] = attribute; structureVersion++; return this; }
        public BufferGeometry deleteAttribute(string name) { attributes[name] = null; structureVersion++; return this; }
        public bool hasAttribute(string name) { return attributes[name] != null; }
        public void addGroup(int start, int count, int materialIndex = 0) { groups.Add(new GeometryGroup { start = start, count = count, materialIndex = materialIndex }); }
        public void clearGroups() { groups.Clear(); }
        /// <summary>A number that changes whenever the geometry's data changes.</summary>
        public int version
        {
            get
            {
                int v = structureVersion * 7919;
                if (index != null) v += index.version;
                foreach (var a in attributes.map.Values) v += a.version;
                return v;
            }
        }

        public BufferGeometry applyMatrix4(Matrix4 matrix)
        {
            var position = attributes.position;
            if (position != null) { position.applyMatrix4(matrix); position.needsUpdate = true; }
            var normal = attributes.normal;
            if (normal != null) { var normalMatrix = new Matrix3().getNormalMatrix(matrix); normal.applyNormalMatrix(normalMatrix); normal.needsUpdate = true; }
            var tangent = attributes["tangent"];
            if (tangent != null) { tangent.transformDirection(matrix); tangent.needsUpdate = true; }
            if (boundingBox != null) computeBoundingBox();
            if (boundingSphere != null) computeBoundingSphere();
            return this;
        }
        public BufferGeometry applyQuaternion(Quaternion q) { return applyMatrix4(new Matrix4().makeRotationFromQuaternion(q)); }
        public BufferGeometry rotateX(double angle) { return applyMatrix4(new Matrix4().makeRotationX(angle)); }
        public BufferGeometry rotateY(double angle) { return applyMatrix4(new Matrix4().makeRotationY(angle)); }
        public BufferGeometry rotateZ(double angle) { return applyMatrix4(new Matrix4().makeRotationZ(angle)); }
        public BufferGeometry translate(double x, double y, double z) { return applyMatrix4(new Matrix4().makeTranslation(x, y, z)); }
        public BufferGeometry scale(double x, double y, double z) { return applyMatrix4(new Matrix4().makeScale(x, y, z)); }
        public BufferGeometry lookAt(Vector3 vector)
        {
            var o = new Object3D(); o.lookAt(vector); o.updateMatrix(); return applyMatrix4(o.matrix);
        }
        public BufferGeometry center()
        {
            computeBoundingBox(); var c = boundingBox.getCenter(new Vector3()).negate(); return translate(c.x, c.y, c.z);
        }
        public BufferGeometry setFromPoints(IList<Vector3> points)
        {
            var a = new double[points.Count * 3];
            for (int i = 0; i < points.Count; i++) { a[i * 3] = points[i].x; a[i * 3 + 1] = points[i].y; a[i * 3 + 2] = points[i].z; }
            return setAttribute("position", new BufferAttribute(a, 3));
        }
        public void computeBoundingBox()
        {
            if (boundingBox == null) boundingBox = new Box3();
            var position = attributes.position;
            if (position != null) boundingBox.setFromBufferAttribute(position); else boundingBox.makeEmpty();
        }
        public void computeBoundingSphere()
        {
            if (boundingSphere == null) boundingSphere = new Sphere();
            var position = attributes.position;
            if (position == null) { boundingSphere.center.set(0, 0, 0); boundingSphere.radius = 0; return; }
            var box = new Box3().setFromBufferAttribute(position);
            var center = boundingSphere.center; box.getCenter(center);
            double maxRadiusSq = 0; var v = new Vector3();
            for (int i = 0, il = position.count; i < il; i++) { v.fromBufferAttribute(position, i); maxRadiusSq = SM.Max(maxRadiusSq, center.distanceToSquared(v)); }
            boundingSphere.radius = SM.Sqrt(maxRadiusSq);
        }
        public void computeVertexNormals()
        {
            var positionAttribute = attributes.position;
            if (positionAttribute == null) return;
            var normalAttribute = attributes.normal;
            if (normalAttribute == null || normalAttribute.count != positionAttribute.count)
            {
                normalAttribute = new BufferAttribute(new double[positionAttribute.count * 3], 3);
                setAttribute("normal", normalAttribute);
            }
            else Array.Clear(normalAttribute.array, 0, normalAttribute.array.Length);
            Vector3 pA = new Vector3(), pB = new Vector3(), pC = new Vector3(), cb = new Vector3(), ab = new Vector3();
            if (index != null)
            {
                for (int i = 0, il = index.count; i < il; i += 3)
                {
                    int vA = index.geti(i), vB = index.geti(i + 1), vC = index.geti(i + 2);
                    pA.fromBufferAttribute(positionAttribute, vA); pB.fromBufferAttribute(positionAttribute, vB); pC.fromBufferAttribute(positionAttribute, vC);
                    cb.subVectors(pC, pB); ab.subVectors(pA, pB); cb.cross(ab);
                    var n = normalAttribute.array;
                    n[vA * 3] += cb.x; n[vA * 3 + 1] += cb.y; n[vA * 3 + 2] += cb.z;
                    n[vB * 3] += cb.x; n[vB * 3 + 1] += cb.y; n[vB * 3 + 2] += cb.z;
                    n[vC * 3] += cb.x; n[vC * 3 + 1] += cb.y; n[vC * 3 + 2] += cb.z;
                }
            }
            else
            {
                for (int i = 0, il = positionAttribute.count; i + 2 < il; i += 3)
                {
                    pA.fromBufferAttribute(positionAttribute, i); pB.fromBufferAttribute(positionAttribute, i + 1); pC.fromBufferAttribute(positionAttribute, i + 2);
                    cb.subVectors(pC, pB); ab.subVectors(pA, pB); cb.cross(ab);
                    normalAttribute.setXYZ(i, cb.x, cb.y, cb.z); normalAttribute.setXYZ(i + 1, cb.x, cb.y, cb.z); normalAttribute.setXYZ(i + 2, cb.x, cb.y, cb.z);
                }
            }
            normalizeNormals();
            normalAttribute.needsUpdate = true;
        }
        public void normalizeNormals()
        {
            var normals = attributes.normal; var v = new Vector3();
            for (int i = 0, il = normals.count; i < il; i++) { v.fromBufferAttribute(normals, i); v.normalize(); normals.setXYZ(i, v.x, v.y, v.z); }
        }
        /// <summary>A copy where every triangle has its own three vertices (no index).</summary>
        public BufferGeometry toNonIndexed()
        {
            if (index == null) return this;
            var g2 = new BufferGeometry();
            int n = index.count;
            foreach (var kv in attributes.map)
            {
                var a = kv.Value; int s = a.itemSize; var arr = new double[n * s];
                for (int i = 0; i < n; i++) { int src = index.geti(i) * s; for (int c = 0; c < s; c++) arr[i * s + c] = a.array[src + c]; }
                g2.setAttribute(kv.Key, new BufferAttribute(arr, s, a.normalized));
            }
            foreach (var gr in groups) g2.addGroup(gr.start, gr.count, gr.materialIndex);
            g2.name = name;
            return g2;
        }
        public virtual BufferGeometry clone() { return new BufferGeometry().copy(this); }
        public BufferGeometry copy(BufferGeometry source)
        {
            index = source.index != null ? source.index.clone() : null;
            attributes = new AttributeMap();
            foreach (var kv in source.attributes.map) attributes[kv.Key] = kv.Value.clone();
            groups = new List<GeometryGroup>();
            foreach (var gr in source.groups) addGroup(gr.start, gr.count, gr.materialIndex);
            boundingBox = source.boundingBox != null ? source.boundingBox.clone() : null;
            boundingSphere = source.boundingSphere != null ? source.boundingSphere.clone() : null;
            name = source.name;
            foreach (var kv in source.userData) userData[kv.Key] = kv.Value;
            structureVersion++;
            return this;
        }
        public void dispose() { }
    }
}
