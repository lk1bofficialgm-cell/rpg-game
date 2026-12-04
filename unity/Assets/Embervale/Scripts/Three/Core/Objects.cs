// three.js scene graph in C#: Object3D, Group, Scene, Mesh, InstancedMesh, bones, sprites, lights, cameras.
// This is plain data. The Unity side (../Unity/Renderer.cs) mirrors it onto GameObjects once per frame.
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;
using SM = System.Math;

public static partial class THREE
{
    // ---- constants (same names as three.js) ----
    public const int FrontSide = 0, BackSide = 1, DoubleSide = 2;
    public const int NoBlending = 0, NormalBlending = 1, AdditiveBlending = 2, SubtractiveBlending = 3, MultiplyBlending = 4;
    public const int LoopOnce = 2200, LoopRepeat = 2201, LoopPingPong = 2202;
    public const int RepeatWrapping = 1000, ClampToEdgeWrapping = 1001, MirroredRepeatWrapping = 1002;
    public const int NearestFilter = 1003, NearestMipmapNearestFilter = 1004, NearestMipmapLinearFilter = 1005, LinearFilter = 1006, LinearMipmapNearestFilter = 1007, LinearMipmapLinearFilter = 1008;
    public const string NoColorSpace = "", SRGBColorSpace = "srgb", LinearSRGBColorSpace = "srgb-linear";
    public const int StaticDrawUsage = 35044, DynamicDrawUsage = 35048;
    public const int PCFShadowMap = 1, PCFSoftShadowMap = 2;
    public const int NoToneMapping = 0, LinearToneMapping = 1, ReinhardToneMapping = 2, CineonToneMapping = 3, ACESFilmicToneMapping = 4;

    public class Object3D
    {
        public string uuid = MathUtils.generateUUID();
        public string name = "";
        public string type = "Object3D";
        public Object3D parent;
        public List<Object3D> children = new List<Object3D>();
        public Vector3 up = new Vector3(0, 1, 0);
        public readonly Vector3 position = new Vector3();
        public readonly Euler rotation = new Euler();
        public readonly Quaternion quaternion = new Quaternion();
        public readonly Vector3 scale = new Vector3(1, 1, 1);
        public Matrix4 matrix = new Matrix4();
        public Matrix4 matrixWorld = new Matrix4();
        public bool matrixAutoUpdate = true;
        public bool matrixWorldNeedsUpdate;
        public bool visible = true;
        public bool castShadow, receiveShadow;
        public bool frustumCulled = true;
        public double renderOrder;
        public Dictionary<string, object> userData = new Dictionary<string, object>();
        /// <summary>Renderer slot: the Unity view of this object. Not for game code.</summary>
        public object _view;

        public Object3D()
        {
            rotation._onChange = () => quaternion.setFromEuler(rotation, false);
            quaternion._onChange = () => rotation.setFromQuaternion(quaternion, null, false);
        }

        public virtual bool isMesh { get { return false; } }
        public virtual bool isSkinnedMesh { get { return false; } }
        public virtual bool isInstancedMesh { get { return false; } }
        public virtual bool isBone { get { return false; } }
        public virtual bool isGroup { get { return false; } }
        public virtual bool isLight { get { return false; } }
        public virtual bool isCamera { get { return false; } }
        public virtual bool isSprite { get { return false; } }
        public virtual bool isPoints { get { return false; } }
        public virtual bool isScene { get { return false; } }
        /// <summary>Meshes have these; on other objects they are null.</summary>
        public virtual BufferGeometry geometry { get { return null; } set { } }
        public virtual Material material { get { return null; } set { } }

        public Object3D add(Object3D obj)
        {
            if (obj == null || obj == this) return this;
            if (obj.parent != null) obj.parent.remove(obj);
            obj.parent = this; children.Add(obj);
            return this;
        }
        public Object3D add(params Object3D[] objs) { foreach (var o in objs) add(o); return this; }
        public Object3D remove(Object3D obj)
        {
            if (obj != null && children.Remove(obj)) obj.parent = null;
            return this;
        }
        public Object3D remove(params Object3D[] objs) { foreach (var o in objs) remove(o); return this; }
        public Object3D removeFromParent() { if (parent != null) parent.remove(this); return this; }
        public Object3D clear() { while (children.Count > 0) remove(children[children.Count - 1]); return this; }
        /// <summary>Move `obj` under this object while keeping its place in the world.</summary>
        public Object3D attach(Object3D obj)
        {
            updateWorldMatrix(true, false);
            var m1 = new Matrix4().copy(matrixWorld).invert();
            if (obj.parent != null) { obj.parent.updateWorldMatrix(true, false); m1.multiply(obj.parent.matrixWorld); }
            obj.applyMatrix4(m1);
            obj.removeFromParent();
            obj.parent = this; children.Add(obj);
            obj.updateWorldMatrix(false, true);
            return this;
        }
        public void applyMatrix4(Matrix4 m)
        {
            if (matrixAutoUpdate) updateMatrix();
            matrix.premultiply(m);
            matrix.decompose(position, quaternion, scale);
        }
        public Object3D applyQuaternion(Quaternion q) { quaternion.premultiply(q); return this; }
        public void setRotationFromEuler(Euler e) { quaternion.setFromEuler(e, true); }
        public void setRotationFromQuaternion(Quaternion q) { quaternion.copy(q); }
        public void setRotationFromAxisAngle(Vector3 axis, double angle) { quaternion.setFromAxisAngle(axis, angle); }
        public Object3D rotateOnAxis(Vector3 axis, double angle) { quaternion.multiply(new Quaternion().setFromAxisAngle(axis, angle)); return this; }
        public Object3D rotateOnWorldAxis(Vector3 axis, double angle) { quaternion.premultiply(new Quaternion().setFromAxisAngle(axis, angle)); return this; }
        public Object3D rotateX(double angle) { return rotateOnAxis(new Vector3(1, 0, 0), angle); }
        public Object3D rotateY(double angle) { return rotateOnAxis(new Vector3(0, 1, 0), angle); }
        public Object3D rotateZ(double angle) { return rotateOnAxis(new Vector3(0, 0, 1), angle); }
        public Object3D translateOnAxis(Vector3 axis, double distance)
        {
            var v = new Vector3().copy(axis).applyQuaternion(quaternion); position.add(v.multiplyScalar(distance)); return this;
        }
        public Object3D translateX(double d) { return translateOnAxis(new Vector3(1, 0, 0), d); }
        public Object3D translateY(double d) { return translateOnAxis(new Vector3(0, 1, 0), d); }
        public Object3D translateZ(double d) { return translateOnAxis(new Vector3(0, 0, 1), d); }
        public Vector3 localToWorld(Vector3 v) { updateWorldMatrix(true, false); return v.applyMatrix4(matrixWorld); }
        public Vector3 worldToLocal(Vector3 v) { updateWorldMatrix(true, false); return v.applyMatrix4(new Matrix4().copy(matrixWorld).invert()); }
        public void lookAt(Vector3 v) { lookAt(v.x, v.y, v.z); }
        /// <summary>Turn to face a world point: +Z points at it (cameras and lights point -Z at it), like three.js.</summary>
        public void lookAt(double x, double y, double z)
        {
            var target = new Vector3(x, y, z);
            updateWorldMatrix(true, false);
            var pos = new Vector3().setFromMatrixPosition(matrixWorld);
            var m1 = new Matrix4();
            if (isCamera || isLight) m1.lookAt(pos, target, up); else m1.lookAt(target, pos, up);
            quaternion.setFromRotationMatrix(m1);
            if (parent != null)
            {
                m1.extractRotation(parent.matrixWorld);
                var q1 = new Quaternion().setFromRotationMatrix(m1);
                quaternion.premultiply(q1.invert());
            }
        }
        public Object3D getObjectByName(string name)
        {
            if (this.name == name) return this;
            for (int i = 0, l = children.Count; i < l; i++) { var o = children[i].getObjectByName(name); if (o != null) return o; }
            return null;
        }
        public Vector3 getWorldPosition(Vector3 target) { updateWorldMatrix(true, false); return target.setFromMatrixPosition(matrixWorld); }
        public Quaternion getWorldQuaternion(Quaternion target) { updateWorldMatrix(true, false); matrixWorld.decompose(new Vector3(), target, new Vector3()); return target; }
        public Vector3 getWorldScale(Vector3 target) { updateWorldMatrix(true, false); matrixWorld.decompose(new Vector3(), new Quaternion(), target); return target; }
        public virtual Vector3 getWorldDirection(Vector3 target)
        {
            updateWorldMatrix(true, false); var e = matrixWorld.elements; return target.set(e[8], e[9], e[10]).normalize();
        }
        public void traverse(Action<Object3D> callback)
        {
            callback(this);
            for (int i = 0; i < children.Count; i++) children[i].traverse(callback);
        }
        public void traverseVisible(Action<Object3D> callback)
        {
            if (!visible) return;
            callback(this);
            for (int i = 0; i < children.Count; i++) children[i].traverseVisible(callback);
        }
        public void traverseAncestors(Action<Object3D> callback) { if (parent != null) { callback(parent); parent.traverseAncestors(callback); } }
        public void updateMatrix() { matrix.compose(position, quaternion, scale); matrixWorldNeedsUpdate = true; }
        public virtual void updateMatrixWorld(bool force = false)
        {
            if (matrixAutoUpdate) updateMatrix();
            if (matrixWorldNeedsUpdate || force)
            {
                if (parent == null) matrixWorld.copy(matrix); else matrixWorld.multiplyMatrices(parent.matrixWorld, matrix);
                matrixWorldNeedsUpdate = false; force = true;
            }
            for (int i = 0, l = children.Count; i < l; i++) children[i].updateMatrixWorld(force);
        }
        public virtual void updateWorldMatrix(bool updateParents, bool updateChildren)
        {
            if (updateParents && parent != null) parent.updateWorldMatrix(true, false);
            if (matrixAutoUpdate) updateMatrix();
            if (parent == null) matrixWorld.copy(matrix); else matrixWorld.multiplyMatrices(parent.matrixWorld, matrix);
            if (updateChildren) for (int i = 0, l = children.Count; i < l; i++) children[i].updateWorldMatrix(false, true);
        }
        /// <summary>A copy of this object (and, by default, of everything under it). Geometry and materials are shared, like three.js.</summary>
        public Object3D clone(bool recursive = true) { return _new().copy(this, recursive); }
        protected virtual Object3D _new() { return new Object3D(); }
        public virtual Object3D copy(Object3D source, bool recursive = true)
        {
            name = source.name; type = source.type;
            up.copy(source.up);
            position.copy(source.position);
            rotation.order = source.rotation.order;
            quaternion.copy(source.quaternion);
            scale.copy(source.scale);
            matrix.copy(source.matrix); matrixWorld.copy(source.matrixWorld);
            matrixAutoUpdate = source.matrixAutoUpdate;
            visible = source.visible; castShadow = source.castShadow; receiveShadow = source.receiveShadow;
            frustumCulled = source.frustumCulled; renderOrder = source.renderOrder;
            userData = new Dictionary<string, object>(source.userData);
            if (recursive) for (int i = 0; i < source.children.Count; i++) add(source.children[i].clone());
            return this;
        }
    }

    public class Group : Object3D
    {
        public Group() { type = "Group"; }
        public override bool isGroup { get { return true; } }
        protected override Object3D _new() { return new Group(); }
    }

    public class Fog
    {
        public Color color; public double near, far;
        public Fog(ColorRepresentation color, double near = 1, double far = 1000) { this.color = new Color(color); this.near = near; this.far = far; }
    }

    public class Scene : Object3D
    {
        public Fog fog;
        public Color background;
        public object environment;
        public double environmentIntensity = 1;
        public Scene() { type = "Scene"; }
        public override bool isScene { get { return true; } }
        protected override Object3D _new() { return new Scene(); }
    }

    public class Mesh : Object3D
    {
        BufferGeometry _geometry; Material _material;
        /// <summary>Set this instead of `material` when a mesh uses several materials (one per geometry group).</summary>
        public Material[] materials;
        public Mesh() { type = "Mesh"; _geometry = new BufferGeometry(); }
        public Mesh(BufferGeometry geometry, Material material = null) { type = "Mesh"; _geometry = geometry; _material = material; }
        public Mesh(BufferGeometry geometry, Material[] materials) { type = "Mesh"; _geometry = geometry; this.materials = materials; _material = materials != null && materials.Length > 0 ? materials[0] : null; }
        public override bool isMesh { get { return true; } }
        public override BufferGeometry geometry { get { return _geometry; } set { _geometry = value; } }
        public override Material material { get { return _material; } set { _material = value; } }
        protected override Object3D _new() { return new Mesh(); }
        public override Object3D copy(Object3D source, bool recursive = true)
        {
            base.copy(source, recursive);
            var m = (Mesh)source; _geometry = m._geometry; _material = m._material; materials = m.materials;
            return this;
        }
        public virtual Vector3 getVertexPosition(int index, Vector3 target) { return target.fromBufferAttribute(_geometry.attributes.position, index); }
    }

    public class InstancedMesh : Mesh
    {
        public InstancedBufferAttribute instanceMatrix;
        public InstancedBufferAttribute instanceColor;
        public int count;
        public InstancedMesh(BufferGeometry geometry, Material material, int count) : base(geometry, material)
        {
            type = "Mesh"; this.count = count; // three.js r180 leaves type as "Mesh"
            instanceMatrix = new InstancedBufferAttribute(new double[count * 16], 16);
            var id = new Matrix4();
            for (int i = 0; i < count; i++) setMatrixAt(i, id);
        }
        public override bool isInstancedMesh { get { return true; } }
        protected override Object3D _new() { return new InstancedMesh(geometry, material, count); }
        public override Object3D copy(Object3D source, bool recursive = true)
        {
            base.copy(source, recursive);
            var s = (InstancedMesh)source;
            instanceMatrix = new InstancedBufferAttribute((double[])s.instanceMatrix.array.Clone(), 16);
            instanceColor = s.instanceColor != null ? new InstancedBufferAttribute((double[])s.instanceColor.array.Clone(), 3) : null;
            count = s.count;
            return this;
        }
        public void setMatrixAt(int index, Matrix4 m) { m.toArray(instanceMatrix.array, index * 16); }
        public void getMatrixAt(int index, Matrix4 m) { m.fromArray(instanceMatrix.array, index * 16); }
        public void setColorAt(int index, Color color)
        {
            if (instanceColor == null)
            {
                var a = new double[instanceMatrix.count * 3]; for (int i = 0; i < a.Length; i++) a[i] = 1;
                instanceColor = new InstancedBufferAttribute(a, 3);
            }
            color.toArray(instanceColor.array, index * 3);
        }
        public void getColorAt(int index, Color color) { if (instanceColor != null) color.fromArray(instanceColor.array, index * 3); }
    }

    public class Bone : Object3D
    {
        public Bone() { type = "Bone"; }
        public override bool isBone { get { return true; } }
        protected override Object3D _new() { return new Bone(); }
    }

    public class Skeleton
    {
        public string uuid = MathUtils.generateUUID();
        public List<Bone> bones;
        public List<Matrix4> boneInverses;
        public Skeleton(IList<Bone> bones, IList<Matrix4> boneInverses = null)
        {
            this.bones = new List<Bone>(bones);
            if (boneInverses == null) calculateInverses(); else this.boneInverses = new List<Matrix4>(boneInverses);
        }
        public void calculateInverses()
        {
            boneInverses = new List<Matrix4>();
            foreach (var b in bones) boneInverses.Add(b != null ? new Matrix4().copy(b.matrixWorld).invert() : new Matrix4());
        }
        /// <summary>Put every bone back in its bind (rest) pose.</summary>
        public void pose()
        {
            for (int i = 0; i < bones.Count; i++) { var b = bones[i]; if (b != null) b.matrixWorld.copy(boneInverses[i]).invert(); }
            for (int i = 0; i < bones.Count; i++)
            {
                var b = bones[i]; if (b == null) continue;
                if (b.parent != null && b.parent.isBone) { b.matrix.copy(b.parent.matrixWorld).invert(); b.matrix.multiply(b.matrixWorld); }
                else b.matrix.copy(b.matrixWorld);
                b.matrix.decompose(b.position, b.quaternion, b.scale);
            }
        }
        public Bone getBoneByName(string name) { foreach (var b in bones) if (b != null && b.name == name) return b; return null; }
        public Skeleton clone() { return new Skeleton(bones, boneInverses); }
        /// <summary>16 numbers per bone: bone.matrixWorld * boneInverse, as of the last update() (a Float32Array in three.js, so single precision).</summary>
        public double[] boneMatrices;
        /// <summary>Refresh boneMatrices from the bones' current world matrices.</summary>
        public void update()
        {
            if (boneMatrices == null || boneMatrices.Length != bones.Count * 16) boneMatrices = new double[bones.Count * 16];
            var offsetMatrix = new Matrix4(); var identityMatrix = new Matrix4();
            for (int i = 0, il = bones.Count; i < il; i++)
            {
                var matrix = bones[i] != null ? bones[i].matrixWorld : identityMatrix;
                offsetMatrix.multiplyMatrices(matrix, boneInverses[i]);
                for (int k = 0; k < 16; k++) boneMatrices[i * 16 + k] = (double)(float)offsetMatrix.elements[k];
            }
        }
        public void dispose() { }
    }

    public class SkinnedMesh : Mesh
    {
        public Skeleton skeleton;
        public Matrix4 bindMatrix = new Matrix4();
        public Matrix4 bindMatrixInverse = new Matrix4();
        public string bindMode = "attached";
        public SkinnedMesh() { type = "SkinnedMesh"; }
        public SkinnedMesh(BufferGeometry geometry, Material material = null) : base(geometry, material) { type = "SkinnedMesh"; }
        public override bool isSkinnedMesh { get { return true; } }
        protected override Object3D _new() { return new SkinnedMesh(); }
        public override Object3D copy(Object3D source, bool recursive = true)
        {
            base.copy(source, recursive);
            var s = (SkinnedMesh)source;
            bindMode = s.bindMode; bindMatrix.copy(s.bindMatrix); bindMatrixInverse.copy(s.bindMatrixInverse); skeleton = s.skeleton;
            return this;
        }
        public void bind(Skeleton skeleton, Matrix4 bindMatrix = null)
        {
            this.skeleton = skeleton;
            if (bindMatrix == null) { updateMatrixWorld(true); skeleton.calculateInverses(); bindMatrix = matrixWorld; }
            this.bindMatrix.copy(bindMatrix);
            bindMatrixInverse.copy(bindMatrix).invert();
        }
        public void pose() { if (skeleton != null) skeleton.pose(); }
        public override void updateMatrixWorld(bool force = false)
        {
            base.updateMatrixWorld(force);
            if (bindMode == "attached") bindMatrixInverse.copy(matrixWorld).invert();
            else bindMatrixInverse.copy(bindMatrix).invert();
        }
        /// <summary>Move a rest-pose point (in this mesh's space) by the bones' current pose.</summary>
        public Vector3 applyBoneTransform(int index, Vector3 vector)
        {
            var si = geometry.attributes.skinIndex; var sw = geometry.attributes.skinWeight;
            var basePosition = new Vector3().copy(vector).applyMatrix4(bindMatrix);
            vector.set(0, 0, 0);
            var m = new Matrix4(); var v = new Vector3();
            for (int i = 0; i < 4; i++)
            {
                double weight = sw.getComponent(index, i);
                if (weight != 0)
                {
                    int boneIndex = (int)si.getComponent(index, i);
                    m.multiplyMatrices(skeleton.bones[boneIndex].matrixWorld, skeleton.boneInverses[boneIndex]);
                    vector.addScaledVector(v.copy(basePosition).applyMatrix4(m), weight);
                }
            }
            return vector.applyMatrix4(bindMatrixInverse);
        }
        public override Vector3 getVertexPosition(int index, Vector3 target)
        {
            base.getVertexPosition(index, target);
            applyBoneTransform(index, target);
            return target;
        }
    }

    /// <summary>A picture that always faces the camera. `scale` sets its size in world units.</summary>
    public class Sprite : Object3D
    {
        SpriteMaterial _material;
        public Vector2 center = new Vector2(0.5, 0.5);
        public Sprite(SpriteMaterial material = null) { type = "Sprite"; _material = material ?? new SpriteMaterial(); }
        public override bool isSprite { get { return true; } }
        public override Material material { get { return _material; } set { _material = (SpriteMaterial)value; } }
        protected override Object3D _new() { return new Sprite(_material); }
    }

    public class Points : Object3D
    {
        BufferGeometry _geometry; Material _material;
        public Points(BufferGeometry geometry = null, Material material = null) { type = "Points"; _geometry = geometry ?? new BufferGeometry(); _material = material ?? new PointsMaterial(); }
        public override bool isPoints { get { return true; } }
        public override BufferGeometry geometry { get { return _geometry; } set { _geometry = value; } }
        public override Material material { get { return _material; } set { _material = value; } }
        protected override Object3D _new() { return new Points(_geometry, _material); }
    }

    // ---- lights ----
    public class Light : Object3D
    {
        public Color color; public double intensity;
        public Light(ColorRepresentation color, double intensity = 1) { type = "Light"; this.color = color.isSet ? new Color(color) : new Color(1, 1, 1); this.intensity = intensity; }
        public override bool isLight { get { return true; } }
        protected override Object3D _new() { return new Light(color, intensity); }
        public void dispose() { }
    }
    public class AmbientLight : Light
    {
        public AmbientLight(ColorRepresentation color = default(ColorRepresentation), double intensity = 1) : base(color, intensity) { type = "AmbientLight"; }
        protected override Object3D _new() { return new AmbientLight(color, intensity); }
    }
    public class HemisphereLight : Light
    {
        public Color groundColor;
        public HemisphereLight(ColorRepresentation skyColor = default(ColorRepresentation), ColorRepresentation groundColor = default(ColorRepresentation), double intensity = 1) : base(skyColor, intensity)
        {
            type = "HemisphereLight"; position.set(0, 1, 0); this.groundColor = groundColor.isSet ? new Color(groundColor) : new Color(1, 1, 1);
        }
        protected override Object3D _new() { return new HemisphereLight(color, groundColor, intensity); }
    }
    public class ShadowCamera { public double left = -5, right = 5, top = 5, bottom = -5, near = 0.5, far = 500; public void updateProjectionMatrix() { } }
    public class LightShadow
    {
        public Vector2 mapSize = new Vector2(512, 512);
        public ShadowCamera camera = new ShadowCamera();
        public double bias, normalBias, radius = 1;
        public RenderTarget map;
    }
    /// <summary>Stand-in for WebGLRenderTarget: only dispose() and samples are ever touched by the game.</summary>
    public class RenderTarget { public int samples; public void dispose() { } }
    public class DirectionalLight : Light
    {
        public Object3D target = new Object3D();
        public LightShadow shadow = new LightShadow();
        public DirectionalLight(ColorRepresentation color = default(ColorRepresentation), double intensity = 1) : base(color, intensity) { type = "DirectionalLight"; position.set(0, 1, 0); }
        protected override Object3D _new() { return new DirectionalLight(color, intensity); }
    }
    public class PointLight : Light
    {
        public double distance, decay;
        public LightShadow shadow = new LightShadow();
        public PointLight(ColorRepresentation color = default(ColorRepresentation), double intensity = 1, double distance = 0, double decay = 2) : base(color, intensity)
        {
            type = "PointLight"; this.distance = distance; this.decay = decay;
        }
        protected override Object3D _new() { return new PointLight(color, intensity, distance, decay); }
    }

    // ---- cameras ----
    public class Camera : Object3D
    {
        public Matrix4 matrixWorldInverse = new Matrix4();
        public Matrix4 projectionMatrix = new Matrix4();
        public Matrix4 projectionMatrixInverse = new Matrix4();
        public Camera() { type = "Camera"; }
        public override bool isCamera { get { return true; } }
        protected override Object3D _new() { return new Camera(); }
        public override Object3D copy(Object3D source, bool recursive = true)
        {
            base.copy(source, recursive);
            var c = (Camera)source;
            matrixWorldInverse.copy(c.matrixWorldInverse); projectionMatrix.copy(c.projectionMatrix); projectionMatrixInverse.copy(c.projectionMatrixInverse);
            return this;
        }
        public override Vector3 getWorldDirection(Vector3 target) { return base.getWorldDirection(target).negate(); }
        public override void updateMatrixWorld(bool force = false) { base.updateMatrixWorld(force); matrixWorldInverse.copy(matrixWorld).invert(); }
        public override void updateWorldMatrix(bool updateParents, bool updateChildren) { base.updateWorldMatrix(updateParents, updateChildren); matrixWorldInverse.copy(matrixWorld).invert(); }
    }
    public class PerspectiveCamera : Camera
    {
        /// <summary>Vertical field of view in degrees.</summary>
        public double fov, aspect, near, far, zoom = 1;
        public PerspectiveCamera(double fov = 50, double aspect = 1, double near = 0.1, double far = 2000)
        {
            type = "PerspectiveCamera"; this.fov = fov; this.aspect = aspect; this.near = near; this.far = far; updateProjectionMatrix();
        }
        protected override Object3D _new() { return new PerspectiveCamera(fov, aspect, near, far); }
        public override Object3D copy(Object3D source, bool recursive = true)
        {
            base.copy(source, recursive);
            var c = (PerspectiveCamera)source;
            fov = c.fov; zoom = c.zoom; near = c.near; far = c.far; aspect = c.aspect;
            return this;
        }
        public void updateProjectionMatrix()
        {
            double top = near * SM.Tan(MathUtils.DEG2RAD * 0.5 * fov) / zoom, height = 2 * top, width = aspect * height, left = -0.5 * width;
            projectionMatrix.makePerspective(left, left + width, top, top - height, near, far);
            projectionMatrixInverse.copy(projectionMatrix).invert();
        }
    }
}
