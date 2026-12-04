// The bridge from the three.js-style scene graph to Unity.
// THREE.WebGLRenderer.render(scene, camera) walks the scene once per frame and mirrors it onto GameObjects:
// transforms, meshes, materials, textures, lights, fog and the camera.
//
// Handedness: three.js is right-handed, Unity is left-handed. Everything is mirrored on X on the way in:
//   position (x, y, z) -> (-x, y, z)      quaternion (x, y, z, w) -> (x, -y, -z, w)      triangle winding is flipped
// so the picture on screen is the same as in the web game (not a mirror image).
using System;
using System.Collections.Generic;
using UE = UnityEngine;
using UR = UnityEngine.Rendering;

public static partial class THREE
{
    public class ShadowMapSettings { public bool enabled = true; public int type = PCFSoftShadowMap; }

    public class WebGLRenderer
    {
        public ShadowMapSettings shadowMap = new ShadowMapSettings();
        public int toneMapping;
        public double toneMappingExposure = 1;
        public double pixelRatio = 1;
        /// <summary>The Unity camera that shows the last camera passed to render().</summary>
        public UE.Camera unityCamera;
        public UE.Transform root;
        /// <summary>How three.js light units map to Unity light intensity (tuning knobs).</summary>
        public static double DirectionalScale = 1.0 / System.Math.PI, AmbientScale = 1.0 / System.Math.PI, PointScale = 0.13;
        /// <summary>Soft light from the "room" environment map the web game uses (sky, sides, ground).</summary>
        public static double EnvSky = 0.48, EnvSide = 0.36, EnvGround = 0.26;

        public void setPixelRatio(double r) { pixelRatio = r; }
        public void setSize(double w, double h, bool updateStyle = true) { }
        public double getPixelRatio() { return pixelRatio; }

        // ------------------------------------------------------------------ views
        class View
        {
            public Object3D obj; public UE.GameObject go; public UE.Transform tr; public View parent;
            public int frame; public bool active; public bool rootLevel;
            public double px = double.NaN, py, pz, qx, qy, qz, qw, sx, sy, sz;
            public UE.MeshFilter mf; public UE.MeshRenderer mr; public UE.SkinnedMeshRenderer smr; public UE.Light light; public UE.Camera cam;
            public GeoGpu geo; public UE.Mesh ownMesh; public int ownVersion = -1;
            public MatGpu mat0; public MatGpu[] matN; public UE.Material[] matArr;
            public Skeleton boundSkeleton; public bool shadowCast, shadowRecv, rendererOn = true; public int order = int.MinValue;
        }
        class GeoGpu { public UE.Mesh mesh; public int version = -1; public int frame; public BufferGeometry src; public int variant; public string skinKey; }
        class GeoCache { public GeoGpu[] variants = new GeoGpu[4]; public Dictionary<string, GeoGpu> skinned; public GeoArrays arrays, arraysFlat; }
        /// <summary>CPU copy of a geometry in three.js space, ready to be turned into a Unity mesh (or baked many times for instancing).</summary>
        class GeoArrays { public int version = -1; public double[] pos, nor, uv, col; public int colSize; public int[] idx; public int count; public List<GeometryGroup> groups; }
        class MatGpu { public UE.Material mat; public int frame; public Material src; public string shaderName; public string variant; public TexGpu t0, t1; }
        class TexGpu { public UE.Texture2D tex; public int version = -1; public int frame; public bool stFlip; public Texture src; }

        readonly List<View> views = new List<View>();
        readonly List<GeoGpu> geos = new List<GeoGpu>();
        readonly List<MatGpu> mats = new List<MatGpu>();
        readonly List<TexGpu> texs = new List<TexGpu>();
        readonly List<View> skinnedPending = new List<View>();
        readonly Dictionary<string, UE.Shader> shaders = new Dictionary<string, UE.Shader>();
        int frame; double lastSweep;
        Scene curScene; Camera curCamera; View cameraView;
        UE.Mesh quadMesh; UE.Cubemap envCube;
        Color ambSky = new Color(0, 0, 0), ambGround = new Color(0, 0, 0);
        bool ambAny;
        double envIntensity = 1;
        UE.Quaternion camRot = UE.Quaternion.identity;

        // property ids
        static readonly int _Color = UE.Shader.PropertyToID("_Color"), _MainTex = UE.Shader.PropertyToID("_MainTex"), _Emissive = UE.Shader.PropertyToID("_Emissive"),
            _EmissiveMap = UE.Shader.PropertyToID("_EmissiveMap"), _UseEmissiveMap = UE.Shader.PropertyToID("_UseEmissiveMap"), _Metallic = UE.Shader.PropertyToID("_Metallic"),
            _Smoothness = UE.Shader.PropertyToID("_Smoothness"), _Cutoff = UE.Shader.PropertyToID("_Cutoff"), _EnvAmb = UE.Shader.PropertyToID("_EnvAmb"),
            _Cull = UE.Shader.PropertyToID("_Cull"), _ZWrite = UE.Shader.PropertyToID("_ZWrite"), _ZTest = UE.Shader.PropertyToID("_ZTest"),
            _SrcBlend = UE.Shader.PropertyToID("_SrcBlend"), _DstBlend = UE.Shader.PropertyToID("_DstBlend"), _Fog = UE.Shader.PropertyToID("_Fog"),
            _Size = UE.Shader.PropertyToID("_Size"), _EnvSky = UE.Shader.PropertyToID("_EvEnvSky"), _EnvSide = UE.Shader.PropertyToID("_EvEnvSide"), _EnvGround = UE.Shader.PropertyToID("_EvEnvGround");

        static UE.Vector4 Lin(Color c, double mul, double a) { return new UE.Vector4((float)(c.r * mul), (float)(c.g * mul), (float)(c.b * mul), (float)a); }
        /// <summary>A linear three.js colour as the sRGB colour Unity's own settings expect.</summary>
        static UE.Color Gam(Color c, double mul = 1)
        {
            return new UE.Color((float)Color.LinearToSRGB(System.Math.Max(0, c.r * mul)), (float)Color.LinearToSRGB(System.Math.Max(0, c.g * mul)), (float)Color.LinearToSRGB(System.Math.Max(0, c.b * mul)), 1);
        }

        void ensureRoot()
        {
            if (root != null) return;
            var go = new UE.GameObject("Embervale World");
            UE.Object.DontDestroyOnLoad(go);
            root = go.transform;
            UR.GraphicsSettings.lightsUseLinearIntensity = true;
            UE.QualitySettings.pixelLightCount = 8;
            UE.QualitySettings.shadows = UE.ShadowQuality.All;
            UE.QualitySettings.shadowProjection = UE.ShadowProjection.StableFit;
            UE.QualitySettings.shadowCascades = 2;
            UE.QualitySettings.shadowDistance = 70;
            UE.RenderSettings.skybox = null;
            UE.RenderSettings.ambientMode = UR.AmbientMode.Trilight;
            envCube = makeEnvCube();
            UE.RenderSettings.defaultReflectionMode = UR.DefaultReflectionMode.Custom;
            UE.RenderSettings.customReflection = envCube;
        }

        /// <summary>A soft studio-like gradient: stands in for three.js RoomEnvironment so metal has something to reflect.</summary>
        static UE.Cubemap makeEnvCube()
        {
            const int N = 16;
            var cube = new UE.Cubemap(N, UE.TextureFormat.RGBAHalf, true);
            var faces = new[] { UE.CubemapFace.PositiveX, UE.CubemapFace.NegativeX, UE.CubemapFace.PositiveY, UE.CubemapFace.NegativeY, UE.CubemapFace.PositiveZ, UE.CubemapFace.NegativeZ };
            foreach (var f in faces)
            {
                var px = new UE.Color[N * N];
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N * 2 - 1, v = (y + 0.5f) / N * 2 - 1;
                    UE.Vector3 d;
                    switch (f)
                    {
                        case UE.CubemapFace.PositiveX: d = new UE.Vector3(1, -v, -u); break;
                        case UE.CubemapFace.NegativeX: d = new UE.Vector3(-1, -v, u); break;
                        case UE.CubemapFace.PositiveY: d = new UE.Vector3(u, 1, v); break;
                        case UE.CubemapFace.NegativeY: d = new UE.Vector3(u, -1, -v); break;
                        case UE.CubemapFace.PositiveZ: d = new UE.Vector3(u, -v, 1); break;
                        default: d = new UE.Vector3(-u, -v, -1); break;
                    }
                    d.Normalize();
                    float up = d.y * 0.5f + 0.5f;
                    float l = UE.Mathf.Lerp(0.16f, 0.62f, up);
                    // a bright ceiling panel and two softer side panels, like a photo studio
                    float panel = UE.Mathf.SmoothStep(0.82f, 0.97f, d.y) * 2.2f + UE.Mathf.SmoothStep(0.75f, 0.95f, UE.Mathf.Abs(d.x)) * UE.Mathf.SmoothStep(-0.2f, 0.4f, d.y) * 0.5f;
                    l += panel;
                    px[y * N + x] = new UE.Color(l * 1.02f, l, l * 0.96f, 1);
                }
                cube.SetPixels(px, f, 0);
            }
            cube.Apply(true, false);
            return cube;
        }

        UE.Shader findShader(string name)
        {
            UE.Shader s;
            if (shaders.TryGetValue(name, out s)) return s;
            string file = name.Substring(name.LastIndexOf('/') + 1);
            s = UE.Resources.Load<UE.Shader>("Shaders/" + file);
            if (s == null) s = UE.Shader.Find(name);
            if (s == null || !s.isSupported)
            {
                UE.Debug.LogWarning("Embervale: shader '" + name + "' is missing or did not compile; using a fallback.");
                bool lit = name.Contains("Lit");
                var fb = UE.Resources.Load<UE.Shader>(lit ? "Shaders/Lit" : "Shaders/Basic");
                if (fb == null || !fb.isSupported) fb = UE.Shader.Find(lit ? "Standard" : "Sprites/Default");
                s = fb;
            }
            shaders[name] = s;
            return s;
        }

        // ------------------------------------------------------------------ render
        public void render(Scene scene, Camera camera)
        {
            ensureRoot();
            frame++;
            curScene = scene; curCamera = camera;
            scene.updateMatrixWorld();
            if (camera.parent == null) camera.updateMatrixWorld();
            ambSky.setRGB(0, 0, 0); ambGround.setRGB(0, 0, 0); ambAny = false;
            envIntensity = scene.environment != null ? scene.environmentIntensity : 0;
            syncCamera(camera);
            skinnedPending.Clear();
            syncNode(scene, null, true);
            for (int i = 0; i < skinnedPending.Count; i++) bindSkin(skinnedPending[i]);
            applySceneSettings(scene);
            sweep();
        }

        void applySceneSettings(Scene scene)
        {
            if (scene.fog != null)
            {
                UE.RenderSettings.fog = true; UE.RenderSettings.fogMode = UE.FogMode.Linear;
                UE.RenderSettings.fogColor = Gam(scene.fog.color);
                UE.RenderSettings.fogStartDistance = (float)scene.fog.near; UE.RenderSettings.fogEndDistance = (float)scene.fog.far;
            }
            else UE.RenderSettings.fog = false;
            if (unityCamera != null)
            {
                unityCamera.clearFlags = UE.CameraClearFlags.SolidColor;
                unityCamera.backgroundColor = scene.background != null ? Gam(scene.background) : UE.Color.black;
            }
            // hemisphere / ambient lights
            var mid = new Color().addColors(ambSky, ambGround).multiplyScalar(0.5);
            UE.RenderSettings.ambientSkyColor = Gam(ambSky); UE.RenderSettings.ambientEquatorColor = Gam(mid); UE.RenderSettings.ambientGroundColor = Gam(ambGround);
            UE.RenderSettings.reflectionIntensity = (float)System.Math.Min(1, envIntensity);
            UE.Shader.SetGlobalFloat(_EnvSky, (float)(EnvSky * envIntensity));
            UE.Shader.SetGlobalFloat(_EnvSide, (float)(EnvSide * envIntensity));
            UE.Shader.SetGlobalFloat(_EnvGround, (float)(EnvGround * envIntensity));
            UE.QualitySettings.shadows = shadowMap.enabled ? UE.ShadowQuality.All : UE.ShadowQuality.Disable;
        }

        void syncCamera(Camera camera)
        {
            if (cameraView == null || cameraView.go == null)
            {
                var go = new UE.GameObject("Camera");
                go.transform.SetParent(root, false);
                var cam = go.AddComponent<UE.Camera>();
                cam.allowHDR = true; cam.allowMSAA = true;
                go.AddComponent<UE.AudioListener>();
                go.AddComponent<Embervale.EmbervalePost>();
                go.tag = "MainCamera";
                cameraView = new View { go = go, tr = go.transform, cam = cam, rootLevel = true };
                unityCamera = cam;
                if (onCameraCreated != null) onCameraCreated(cam);
            }
            var e = camera.matrixWorld.elements;
            var p = new Vector3(); var q = new Quaternion(); var s = new Vector3();
            camera.matrixWorld.decompose(p, q, s);
            cameraView.tr.position = new UE.Vector3((float)-p.x, (float)p.y, (float)p.z);
            camRot = new UE.Quaternion((float)q.x, (float)-q.y, (float)-q.z, (float)q.w) * UE.Quaternion.Euler(0, 180, 0);
            cameraView.tr.rotation = camRot;
            var pc = camera as PerspectiveCamera;
            if (pc != null)
            {
                unityCamera.fieldOfView = (float)pc.fov; unityCamera.nearClipPlane = (float)pc.near; unityCamera.farClipPlane = (float)pc.far;
            }
        }
        /// <summary>Called once when the Unity camera is made (the post-processing component hooks in here).</summary>
        public Action<UE.Camera> onCameraCreated;

        View makeView(Object3D obj, View parent, bool rootLevel)
        {
            var go = new UE.GameObject(string.IsNullOrEmpty(obj.name) ? obj.type : obj.name);
            var v = new View { obj = obj, go = go, tr = go.transform, parent = parent, rootLevel = rootLevel, active = true };
            go.transform.SetParent(rootLevel || parent == null ? root : parent.tr, false);
            obj._view = v; views.Add(v);
            return v;
        }

        void syncNode(Object3D obj, View parentView, bool parentVisible)
        {
            bool rootLevel = obj.isSprite;
            var v = obj._view as View;
            if (v == null || v.go == null)
            {
                if (v != null) views.Remove(v);
                v = makeView(obj, parentView, rootLevel);
            }
            else if (!rootLevel && v.parent != parentView)
            {
                v.parent = parentView;
                v.tr.SetParent(parentView == null ? root : parentView.tr, false);
            }
            v.frame = frame;
            bool visible = obj.visible && (!rootLevel || parentVisible);
            if (v.active != visible) { v.active = visible; v.go.SetActive(visible); }
            bool shown = visible && parentVisible;
            if (shown)
            {
                syncTransform(obj, v, rootLevel);
                if (obj.isMesh) syncMesh((Mesh)obj, v);
                else if (obj.isLight) syncLight((Light)obj, v);
                else if (obj.isSprite) syncSprite((Sprite)obj, v);
                else if (obj.isPoints) syncPoints((Points)obj, v);
            }
            else touch(v);
            var ch = obj.children;
            for (int i = 0; i < ch.Count; i++) syncNode(ch[i], v, shown);
        }

        /// <summary>Hidden objects keep their meshes and materials alive (so showing them again is instant).</summary>
        void touch(View v)
        {
            if (v.geo != null) v.geo.frame = frame;
            if (v.mat0 != null) touchMat(v.mat0);
            if (v.matN != null) for (int i = 0; i < v.matN.Length; i++) if (v.matN[i] != null) touchMat(v.matN[i]);
        }
        void touchMat(MatGpu m) { m.frame = frame; if (m.t0 != null) m.t0.frame = frame; if (m.t1 != null) m.t1.frame = frame; }

        void syncTransform(Object3D o, View v, bool rootLevel)
        {
            if (rootLevel) return; // sprites place themselves from their world matrix
            if (!o.matrixAutoUpdate)
            {
                var p = new Vector3(); var q = new Quaternion(); var s = new Vector3();
                o.matrix.decompose(p, q, s);
                setT(v, p.x, p.y, p.z, q.x, q.y, q.z, q.w, s.x, s.y, s.z);
                return;
            }
            var po = o.position; var qo = o.quaternion; var so = o.scale;
            setT(v, po.x, po.y, po.z, qo.x, qo.y, qo.z, qo.w, so.x, so.y, so.z);
        }
        static void setT(View v, double px, double py, double pz, double qx, double qy, double qz, double qw, double sx, double sy, double sz)
        {
            if (v.px != px || v.py != py || v.pz != pz) { v.px = px; v.py = py; v.pz = pz; v.tr.localPosition = new UE.Vector3((float)-px, (float)py, (float)pz); }
            if (v.qx != qx || v.qy != qy || v.qz != qz || v.qw != qw) { v.qx = qx; v.qy = qy; v.qz = qz; v.qw = qw; v.tr.localRotation = new UE.Quaternion((float)qx, (float)-qy, (float)-qz, (float)qw); }
            if (v.sx != sx || v.sy != sy || v.sz != sz) { v.sx = sx; v.sy = sy; v.sz = sz; v.tr.localScale = new UE.Vector3((float)sx, (float)sy, (float)sz); }
        }

        // ------------------------------------------------------------------ meshes
        void syncMesh(Mesh m, View v)
        {
            var geo = m.geometry; var mat = m.material;
            if (geo == null || geo.attributes.position == null || (mat == null && m.materials == null))
            {
                if (v.mr != null && v.rendererOn) { v.mr.enabled = false; v.rendererOn = false; }
                if (v.smr != null && v.rendererOn) { v.smr.enabled = false; v.rendererOn = false; }
                return;
            }
            bool skinned = m.isSkinnedMesh && ((SkinnedMesh)m).skeleton != null && geo.attributes.skinIndex != null;
            bool instanced = m.isInstancedMesh;
            bool flat = mat != null && mat.flatShading && !skinned;
            bool colors = (mat != null && mat.vertexColors && geo.attributes.color != null) || (instanced && ((InstancedMesh)m).instanceColor != null);
            UE.Renderer r;
            if (skinned)
            {
                if (v.smr == null) { v.smr = v.go.AddComponent<UE.SkinnedMeshRenderer>(); v.smr.updateWhenOffscreen = true; v.smr.quality = UE.SkinQuality.Bone4; }
                r = v.smr;
                var sk = (SkinnedMesh)m;
                var g = skinnedGeo(geo, sk);
                g.frame = frame;
                if (v.geo != g || v.smr.sharedMesh != g.mesh) { v.geo = g; v.smr.sharedMesh = g.mesh; v.boundSkeleton = null; }
                skinnedPending.Add(v);
            }
            else
            {
                if (v.mf == null) { v.mf = v.go.AddComponent<UE.MeshFilter>(); v.mr = v.go.AddComponent<UE.MeshRenderer>(); }
                r = v.mr;
                if (instanced) syncInstanced((InstancedMesh)m, v, flat, colors);
                else
                {
                    var g = geoFor(geo, (flat ? 1 : 0) | (colors ? 2 : 0), m.materials != null);
                    g.frame = frame;
                    if (v.geo != g) { v.geo = g; v.mf.sharedMesh = g.mesh; }
                }
            }
            // materials
            bool on = true;
            if (m.materials != null && m.materials.Length > 1)
            {
                int n = m.materials.Length;
                if (v.matN == null || v.matN.Length != n) { v.matN = new MatGpu[n]; v.matArr = new UE.Material[n]; }
                bool changed = false;
                for (int i = 0; i < n; i++)
                {
                    var mg = matFor(m.materials[i], instanced);
                    if (v.matN[i] != mg) { v.matN[i] = mg; v.matArr[i] = mg.mat; changed = true; }
                }
                if (changed) r.sharedMaterials = v.matArr;
            }
            else
            {
                var mg = matFor(mat, instanced);
                if (v.mat0 != mg) { v.mat0 = mg; r.sharedMaterial = mg.mat; }
                on = mat.visible;
            }
            if (v.rendererOn != on) { v.rendererOn = on; r.enabled = on; }
            bool first = v.order == int.MinValue;
            if (first || v.shadowCast != m.castShadow) { v.shadowCast = m.castShadow; r.shadowCastingMode = m.castShadow ? UR.ShadowCastingMode.On : UR.ShadowCastingMode.Off; }
            if (first || v.shadowRecv != m.receiveShadow) { v.shadowRecv = m.receiveShadow; r.receiveShadows = m.receiveShadow; }
            int ord = (int)System.Math.Round(m.renderOrder);
            if (v.order != ord) { v.order = ord; r.sortingOrder = ord; }
        }

        GeoCache cacheOf(BufferGeometry geo)
        {
            var c = geo._gpu as GeoCache;
            if (c == null) { c = new GeoCache(); geo._gpu = c; }
            return c;
        }

        /// <summary>The geometry as flat arrays in three.js space; `flat` gives every triangle its own vertices and a face normal.</summary>
        GeoArrays arraysOf(BufferGeometry geo, bool flat)
        {
            var c = cacheOf(geo);
            var a = flat ? c.arraysFlat : c.arrays;
            int ver = geo.version;
            if (a != null && a.version == ver) return a;
            a = new GeoArrays { version = ver };
            var g = geo;
            if (flat) { g = geo.index != null ? geo.toNonIndexed() : geo.clone(); g.computeVertexNormals(); }
            var pos = g.attributes.position;
            a.count = pos.count; a.pos = pos.array;
            var nor = g.attributes.normal;
            if (nor == null || nor.count != pos.count) { g = g == geo ? geo.clone() : g; g.computeVertexNormals(); nor = g.attributes.normal; a.pos = g.attributes.position.array; }
            a.nor = nor.array;
            var uv = g.attributes.uv; a.uv = uv != null && uv.count == a.count ? uv.array : null;
            var col = g.attributes.color; if (col != null && col.count == a.count) { a.col = col.array; a.colSize = col.itemSize; }
            if (g.index != null) { a.idx = new int[g.index.count]; for (int i = 0; i < a.idx.Length; i++) a.idx[i] = (int)g.index.array[i]; }
            else { a.idx = new int[a.count - a.count % 3]; for (int i = 0; i < a.idx.Length; i++) a.idx[i] = i; }
            a.groups = g.groups;
            if (flat) c.arraysFlat = a; else c.arrays = a;
            return a;
        }

        GeoGpu geoFor(BufferGeometry geo, int variant, bool useGroups)
        {
            var c = cacheOf(geo);
            var g = c.variants[variant];
            if (g == null || g.mesh == null)
            {
                g = new GeoGpu { mesh = new UE.Mesh(), src = geo, variant = variant };
                g.mesh.name = string.IsNullOrEmpty(geo.name) ? geo.type : geo.name;
                c.variants[variant] = g; geos.Add(g);
            }
            int ver = geo.version;
            if (g.version != ver) { g.version = ver; fillMesh(g.mesh, arraysOf(geo, (variant & 1) != 0), (variant & 2) != 0, useGroups, geo); }
            return g;
        }

        static readonly List<UE.Vector3> tV = new List<UE.Vector3>(), tN = new List<UE.Vector3>();
        static readonly List<UE.Vector2> tU = new List<UE.Vector2>();
        static readonly List<UE.Vector4> tU2 = new List<UE.Vector4>();
        static readonly List<UE.Color> tC = new List<UE.Color>();
        static readonly List<int> tI = new List<int>();

        void fillMesh(UE.Mesh mesh, GeoArrays a, bool colors, bool useGroups, BufferGeometry geo)
        {
            mesh.Clear();
            int n = a.count;
            tV.Clear(); tN.Clear(); tU.Clear(); tC.Clear();
            for (int i = 0; i < n; i++)
            {
                tV.Add(new UE.Vector3((float)-a.pos[i * 3], (float)a.pos[i * 3 + 1], (float)a.pos[i * 3 + 2]));
                tN.Add(new UE.Vector3((float)-a.nor[i * 3], (float)a.nor[i * 3 + 1], (float)a.nor[i * 3 + 2]));
            }
            mesh.indexFormat = n > 65000 ? UR.IndexFormat.UInt32 : UR.IndexFormat.UInt16;
            mesh.SetVertices(tV); mesh.SetNormals(tN);
            if (a.uv != null) { for (int i = 0; i < n; i++) tU.Add(new UE.Vector2((float)a.uv[i * 2], (float)a.uv[i * 2 + 1])); mesh.SetUVs(0, tU); }
            if (colors && a.col != null)
            {
                int cs = a.colSize;
                for (int i = 0; i < n; i++) tC.Add(new UE.Color((float)a.col[i * cs], (float)a.col[i * cs + 1], (float)a.col[i * cs + 2], cs > 3 ? (float)a.col[i * cs + 3] : 1));
                mesh.SetColors(tC);
            }
            var uv1 = geo != null ? (geo.attributes["uv1"] ?? geo.attributes["uv2"]) : null;
            if (uv1 != null && uv1.count == n)
            {
                tU2.Clear(); int s = uv1.itemSize;
                for (int i = 0; i < n; i++) tU2.Add(new UE.Vector4((float)uv1.array[i * s], s > 1 ? (float)uv1.array[i * s + 1] : 0, s > 2 ? (float)uv1.array[i * s + 2] : 0, s > 3 ? (float)uv1.array[i * s + 3] : 0));
                mesh.SetUVs(1, tU2);
            }
            if (useGroups && a.groups != null && a.groups.Count > 0)
            {
                int subs = 0; foreach (var gr in a.groups) subs = System.Math.Max(subs, gr.materialIndex + 1);
                mesh.subMeshCount = subs;
                for (int s = 0; s < subs; s++)
                {
                    tI.Clear();
                    foreach (var gr in a.groups)
                    {
                        if (gr.materialIndex != s) continue;
                        int end = System.Math.Min(a.idx.Length, gr.start + gr.count);
                        for (int i = gr.start; i + 2 < end; i += 3) { tI.Add(a.idx[i]); tI.Add(a.idx[i + 2]); tI.Add(a.idx[i + 1]); }
                    }
                    mesh.SetTriangles(tI, s, false);
                }
            }
            else
            {
                tI.Clear();
                for (int i = 0; i + 2 < a.idx.Length; i += 3) { tI.Add(a.idx[i]); tI.Add(a.idx[i + 2]); tI.Add(a.idx[i + 1]); }
                mesh.SetTriangles(tI, 0, false);
            }
            mesh.RecalculateBounds();
        }

        // ---- instanced meshes are baked into one ordinary mesh ----
        void syncInstanced(InstancedMesh im, View v, bool flat, bool colors)
        {
            var geo = im.geometry;
            int ver = geo.version * 31 + im.instanceMatrix.version * 131 + (im.instanceColor != null ? im.instanceColor.version * 17 + 7 : 0) + im.count * 1009 + (flat ? 1 : 0);
            if (v.ownMesh == null) { v.ownMesh = new UE.Mesh(); v.ownMesh.name = "Instanced " + geo.type; v.ownMesh.MarkDynamic(); v.mf.sharedMesh = v.ownMesh; }
            if (v.ownVersion == ver) return;
            v.ownVersion = ver;
            var a = arraysOf(geo, flat);
            int n = a.count, count = System.Math.Max(0, System.Math.Min(im.count, im.instanceMatrix.count));
            var mesh = v.ownMesh;
            mesh.Clear();
            tV.Clear(); tN.Clear(); tU.Clear(); tU2.Clear(); tC.Clear(); tI.Clear();
            var me = im.instanceMatrix.array; var ic = im.instanceColor != null ? im.instanceColor.array : null;
            bool hasUv = a.uv != null;
            for (int k = 0; k < count; k++)
            {
                int o = k * 16;
                double m0 = me[o], m1 = me[o + 1], m2 = me[o + 2], m4 = me[o + 4], m5 = me[o + 5], m6 = me[o + 6], m8 = me[o + 8], m9 = me[o + 9], m10 = me[o + 10], tx = me[o + 12], ty = me[o + 13], tz = me[o + 14];
                double sy = System.Math.Sqrt(m4 * m4 + m5 * m5 + m6 * m6);
                float cr = 1, cg = 1, cb = 1;
                if (ic != null) { cr = (float)ic[k * 3]; cg = (float)ic[k * 3 + 1]; cb = (float)ic[k * 3 + 2]; }
                for (int i = 0; i < n; i++)
                {
                    double x = a.pos[i * 3], y = a.pos[i * 3 + 1], z = a.pos[i * 3 + 2];
                    tV.Add(new UE.Vector3((float)-(m0 * x + m4 * y + m8 * z + tx), (float)(m1 * x + m5 * y + m9 * z + ty), (float)(m2 * x + m6 * y + m10 * z + tz)));
                    double nx = a.nor[i * 3], ny = a.nor[i * 3 + 1], nz = a.nor[i * 3 + 2];
                    double wx = m0 * nx + m4 * ny + m8 * nz, wy = m1 * nx + m5 * ny + m9 * nz, wz = m2 * nx + m6 * ny + m10 * nz;
                    double l = System.Math.Sqrt(wx * wx + wy * wy + wz * wz); if (l < 1e-12) l = 1;
                    tN.Add(new UE.Vector3((float)(-wx / l), (float)(wy / l), (float)(wz / l)));
                    if (hasUv) tU.Add(new UE.Vector2((float)a.uv[i * 2], (float)a.uv[i * 2 + 1]));
                    // where this instance stands (three.js x, z), the vertex's own height, and the instance's height scale: the wind shader needs them
                    tU2.Add(new UE.Vector4((float)tx, (float)tz, (float)y, (float)sy));
                    if (colors)
                    {
                        if (a.col != null) tC.Add(new UE.Color(cr * (float)a.col[i * a.colSize], cg * (float)a.col[i * a.colSize + 1], cb * (float)a.col[i * a.colSize + 2], 1));
                        else tC.Add(new UE.Color(cr, cg, cb, 1));
                    }
                }
                int b = k * n;
                for (int i = 0; i + 2 < a.idx.Length; i += 3) { tI.Add(b + a.idx[i]); tI.Add(b + a.idx[i + 2]); tI.Add(b + a.idx[i + 1]); }
            }
            mesh.indexFormat = tV.Count > 65000 ? UR.IndexFormat.UInt32 : UR.IndexFormat.UInt16;
            mesh.SetVertices(tV); mesh.SetNormals(tN);
            if (hasUv) mesh.SetUVs(0, tU);
            mesh.SetUVs(1, tU2);
            if (colors) mesh.SetColors(tC);
            mesh.SetTriangles(tI, 0, false);
            if (im.frustumCulled) mesh.RecalculateBounds();
            else mesh.bounds = new UE.Bounds(UE.Vector3.zero, new UE.Vector3(4000, 4000, 4000));
        }

        // ---- skinned meshes ----
        static UE.Matrix4x4 toUnity(Matrix4 m)
        {
            var e = m.elements;
            // F * M * F with F = diag(-1, 1, 1, 1): flip the sign of everything that touches x exactly once
            var u = new UE.Matrix4x4();
            u.m00 = (float)e[0]; u.m01 = (float)-e[4]; u.m02 = (float)-e[8]; u.m03 = (float)-e[12];
            u.m10 = (float)-e[1]; u.m11 = (float)e[5]; u.m12 = (float)e[9]; u.m13 = (float)e[13];
            u.m20 = (float)-e[2]; u.m21 = (float)e[6]; u.m22 = (float)e[10]; u.m23 = (float)e[14];
            u.m30 = 0; u.m31 = 0; u.m32 = 0; u.m33 = 1;
            return u;
        }
        GeoGpu skinnedGeo(BufferGeometry geo, SkinnedMesh sk)
        {
            var c = cacheOf(geo);
            if (c.skinned == null) c.skinned = new Dictionary<string, GeoGpu>();
            var inv = sk.skeleton.boneInverses;
            // meshes that share bone inverses and bind matrix (all copies of one model) share one Unity mesh
            double sig = 0; var be = sk.bindMatrix.elements;
            for (int i = 0; i < 16; i++) sig += be[i] * (i + 1);
            if (inv.Count > 0) { var e0 = inv[0].elements; var e1 = inv[inv.Count - 1].elements; for (int i = 0; i < 16; i++) sig += e0[i] * (i + 3) + e1[i] * (i + 5); }
            string key = inv.Count + ":" + sig.ToString("R");
            GeoGpu g;
            if (!c.skinned.TryGetValue(key, out g) || g.mesh == null)
            {
                g = new GeoGpu { mesh = new UE.Mesh(), src = geo, skinKey = key };
                g.mesh.name = "Skinned " + geo.name;
                c.skinned[key] = g; geos.Add(g);
            }
            int ver = geo.version;
            if (g.version == ver) return g;
            g.version = ver;
            var a = arraysOf(geo, false);
            fillMesh(g.mesh, a, false, false, geo);
            var si = geo.attributes.skinIndex; var sw = geo.attributes.skinWeight;
            var bw = new UE.BoneWeight[a.count];
            int nb = inv.Count;
            for (int i = 0; i < a.count; i++)
            {
                double w0 = sw.getComponent(i, 0), w1 = sw.getComponent(i, 1), w2 = sw.getComponent(i, 2), w3 = sw.getComponent(i, 3);
                double sum = w0 + w1 + w2 + w3; if (sum <= 0) { w0 = 1; sum = 1; }
                var b = new UE.BoneWeight();
                b.boneIndex0 = clampBone((int)si.getComponent(i, 0), nb); b.boneIndex1 = clampBone((int)si.getComponent(i, 1), nb);
                b.boneIndex2 = clampBone((int)si.getComponent(i, 2), nb); b.boneIndex3 = clampBone((int)si.getComponent(i, 3), nb);
                b.weight0 = (float)(w0 / sum); b.weight1 = (float)(w1 / sum); b.weight2 = (float)(w2 / sum); b.weight3 = (float)(w3 / sum);
                bw[i] = b;
            }
            g.mesh.boneWeights = bw;
            var poses = new UE.Matrix4x4[nb];
            var tmp = new Matrix4();
            for (int i = 0; i < nb; i++) poses[i] = toUnity(tmp.multiplyMatrices(inv[i], sk.bindMatrix));
            g.mesh.bindposes = poses;
            return g;
        }
        static int clampBone(int i, int n) { return i < 0 ? 0 : i >= n ? System.Math.Max(0, n - 1) : i; }

        void bindSkin(View v)
        {
            var sk = (SkinnedMesh)v.obj;
            if (v.boundSkeleton == sk.skeleton) return;
            var bones = sk.skeleton.bones;
            var trs = new UE.Transform[bones.Count];
            for (int i = 0; i < bones.Count; i++)
            {
                var bv = bones[i] != null ? bones[i]._view as View : null;
                if (bv == null || bv.go == null) return; // the bones are not in the scene yet: try again next frame
                trs[i] = bv.tr;
            }
            v.smr.bones = trs;
            v.smr.rootBone = trs.Length > 0 ? trs[0] : v.tr;
            v.boundSkeleton = sk.skeleton;
        }

        // ---- sprites and points ----
        UE.Mesh quad()
        {
            if (quadMesh != null) return quadMesh;
            quadMesh = new UE.Mesh { name = "Sprite quad" };
            quadMesh.vertices = new[] { new UE.Vector3(-0.5f, -0.5f, 0), new UE.Vector3(0.5f, -0.5f, 0), new UE.Vector3(0.5f, 0.5f, 0), new UE.Vector3(-0.5f, 0.5f, 0) };
            quadMesh.uv = new[] { new UE.Vector2(0, 0), new UE.Vector2(1, 0), new UE.Vector2(1, 1), new UE.Vector2(0, 1) };
            quadMesh.normals = new[] { UE.Vector3.back, UE.Vector3.back, UE.Vector3.back, UE.Vector3.back };
            quadMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            return quadMesh;
        }
        void syncSprite(Sprite s, View v)
        {
            if (v.mf == null) { v.mf = v.go.AddComponent<UE.MeshFilter>(); v.mr = v.go.AddComponent<UE.MeshRenderer>(); v.mf.sharedMesh = quad(); v.mr.shadowCastingMode = UR.ShadowCastingMode.Off; v.mr.receiveShadows = false; }
            var e = s.matrixWorld.elements;
            double sx = System.Math.Sqrt(e[0] * e[0] + e[1] * e[1] + e[2] * e[2]), sy = System.Math.Sqrt(e[4] * e[4] + e[5] * e[5] + e[6] * e[6]);
            var right = camRot * UE.Vector3.right; var up = camRot * UE.Vector3.up;
            var pos = new UE.Vector3((float)-e[12], (float)e[13], (float)e[14]);
            pos += right * (float)((0.5 - s.center.x) * sx) + up * (float)((0.5 - s.center.y) * sy);
            v.tr.position = pos; v.tr.rotation = camRot; v.tr.localScale = new UE.Vector3((float)sx, (float)sy, 1);
            var mg = matFor(s.material, false);
            if (v.mat0 != mg) { v.mat0 = mg; v.mr.sharedMaterial = mg.mat; }
            int ord = (int)System.Math.Round(s.renderOrder);
            if (v.order != ord) { v.order = ord; v.mr.sortingOrder = ord; }
        }
        void syncPoints(Points p, View v)
        {
            var geo = p.geometry; var pos = geo.attributes.position;
            if (pos == null) return;
            if (v.mf == null) { v.mf = v.go.AddComponent<UE.MeshFilter>(); v.mr = v.go.AddComponent<UE.MeshRenderer>(); v.mr.shadowCastingMode = UR.ShadowCastingMode.Off; v.mr.receiveShadows = false; }
            int ver = geo.version;
            if (v.ownMesh == null) { v.ownMesh = new UE.Mesh { name = "Points" }; v.mf.sharedMesh = v.ownMesh; }
            if (v.ownVersion != ver)
            {
                v.ownVersion = ver;
                var mesh = v.ownMesh; mesh.Clear();
                tV.Clear(); tU.Clear(); tI.Clear();
                int n = pos.count;
                for (int i = 0; i < n; i++)
                {
                    var q = new UE.Vector3((float)-pos.getX(i), (float)pos.getY(i), (float)pos.getZ(i));
                    tV.Add(q); tV.Add(q); tV.Add(q); tV.Add(q);
                    tU.Add(new UE.Vector2(-1, -1)); tU.Add(new UE.Vector2(1, -1)); tU.Add(new UE.Vector2(1, 1)); tU.Add(new UE.Vector2(-1, 1));
                    int b = i * 4; tI.Add(b); tI.Add(b + 2); tI.Add(b + 1); tI.Add(b); tI.Add(b + 3); tI.Add(b + 2);
                }
                mesh.indexFormat = tV.Count > 65000 ? UR.IndexFormat.UInt32 : UR.IndexFormat.UInt16;
                mesh.SetVertices(tV); mesh.SetUVs(0, tU); mesh.SetTriangles(tI, 0, false);
                mesh.bounds = new UE.Bounds(UE.Vector3.zero, new UE.Vector3(4000, 4000, 4000));
            }
            var mg = matFor(p.material, false);
            if (v.mat0 != mg) { v.mat0 = mg; v.mr.sharedMaterial = mg.mat; }
        }

        // ------------------------------------------------------------------ lights
        void syncLight(Light l, View v)
        {
            if (l is HemisphereLight)
            {
                var h = (HemisphereLight)l; double k = h.intensity * AmbientScale;
                ambSky.r += h.color.r * k; ambSky.g += h.color.g * k; ambSky.b += h.color.b * k;
                ambGround.r += h.groundColor.r * k; ambGround.g += h.groundColor.g * k; ambGround.b += h.groundColor.b * k;
                ambAny = true; return;
            }
            if (l is AmbientLight)
            {
                double k = l.intensity * AmbientScale;
                ambSky.r += l.color.r * k; ambSky.g += l.color.g * k; ambSky.b += l.color.b * k;
                ambGround.r += l.color.r * k; ambGround.g += l.color.g * k; ambGround.b += l.color.b * k;
                ambAny = true; return;
            }
            if (v.light == null) { v.light = v.go.AddComponent<UE.Light>(); v.light.renderMode = UE.LightRenderMode.ForcePixel; }
            var ul = v.light;
            ul.color = Gam(l.color);
            if (l is DirectionalLight)
            {
                var d = (DirectionalLight)l;
                ul.type = UE.LightType.Directional;
                ul.intensity = (float)(d.intensity * DirectionalScale);
                d.target.updateWorldMatrix(true, false);
                var a = new Vector3().setFromMatrixPosition(d.matrixWorld); var b = new Vector3().setFromMatrixPosition(d.target.matrixWorld);
                var dir = new UE.Vector3((float)-(b.x - a.x), (float)(b.y - a.y), (float)(b.z - a.z));
                if (dir.sqrMagnitude > 1e-10f) v.tr.rotation = UE.Quaternion.LookRotation(dir.normalized, UE.Vector3.up);
                bool sh = d.castShadow && shadowMap.enabled;
                ul.shadows = sh ? (shadowMap.type == PCFSoftShadowMap ? UE.LightShadows.Soft : UE.LightShadows.Hard) : UE.LightShadows.None;
                ul.shadowStrength = 0.85f; ul.shadowBias = 0.04f; ul.shadowNormalBias = 0.35f;
                ul.shadowCustomResolution = (int)d.shadow.mapSize.x;
                ul.enabled = d.intensity > 0;
            }
            else if (l is PointLight)
            {
                var p = (PointLight)l;
                ul.type = UE.LightType.Point;
                ul.range = (float)(p.distance > 0 ? p.distance : 60);
                ul.intensity = (float)(p.intensity * PointScale);
                ul.shadows = UE.LightShadows.None;
                ul.enabled = p.intensity > 0.0001;
            }
        }

        // ------------------------------------------------------------------ materials and textures
        MatGpu matFor(Material m, bool instanced)
        {
            var mg = m._gpu as MatGpu;
            string want = shaderFor(m);
            if (mg == null || mg.mat == null || mg.shaderName != want)
            {
                if (mg != null && mg.mat != null) UE.Object.Destroy(mg.mat);
                if (mg != null) mats.Remove(mg);
                mg = new MatGpu { src = m, shaderName = want, mat = new UE.Material(findShader(want)) };
                mg.mat.name = string.IsNullOrEmpty(m.name) ? m.type : m.name;
                m._gpu = mg; mats.Add(mg);
                mg.frame = -1;
            }
            if (mg.frame != frame) { mg.frame = frame; applyMaterial(m, mg); }
            return mg;
        }
        static string shaderFor(Material m)
        {
            if (m.shader != null) return m.shader;
            if (m is MeshStandardMaterial) return m.transparent ? "Embervale/LitFade" : "Embervale/Lit";
            if (m is PointsMaterial) return "Embervale/Points";
            return "Embervale/Basic";
        }

        void applyMaterial(Material m, MatGpu mg)
        {
            var u = mg.mat;
            bool transparent = m.transparent;
            u.SetVector(_Color, Lin(m.color, 1, transparent ? m.opacity : 1));
            mg.t0 = setTex(u, _MainTex, "_MainTex", m.map);
            u.SetFloat(_Cutoff, (float)m.alphaTest);
            u.SetFloat(_Cull, m.side == DoubleSide ? 0f : m.side == BackSide ? 1f : 2f);
            u.SetFloat(_ZTest, m.depthTest ? 4f : 8f);
            u.SetFloat(_Fog, m.fog ? 1f : 0f);
            var std = m as MeshStandardMaterial;
            int queue;
            if (std != null)
            {
                u.SetVector(_Emissive, Lin(std.emissive, std.emissiveIntensity, 1));
                mg.t1 = setTex(u, _EmissiveMap, "_EmissiveMap", std.emissiveMap);
                u.SetFloat(_UseEmissiveMap, std.emissiveMap != null ? 1f : 0f);
                u.SetFloat(_Metallic, (float)MathUtils.clamp(std.metalness, 0, 1));
                double rough = MathUtils.clamp(std.roughness, 0, 1);
                var phys = m as MeshPhysicalMaterial;
                if (phys != null && phys.clearcoat > 0) rough = System.Math.Min(rough, 0.05 + phys.clearcoatRoughness * 0.5);
                u.SetFloat(_Smoothness, (float)(1 - rough));
                u.SetFloat(_EnvAmb, (float)std.envMapIntensity);
                u.SetFloat(_ZWrite, m.depthWrite && !transparent ? 1f : 0f);
                queue = transparent ? 3000 : m.alphaTest > 0 ? 2450 : 2000;
            }
            else
            {
                bool blend = transparent || m.blending == AdditiveBlending;
                u.SetFloat(_SrcBlend, blend ? (float)UR.BlendMode.SrcAlpha : (float)UR.BlendMode.One);
                u.SetFloat(_DstBlend, m.blending == AdditiveBlending ? (float)UR.BlendMode.One : blend ? (float)UR.BlendMode.OneMinusSrcAlpha : (float)UR.BlendMode.Zero);
                u.SetFloat(_ZWrite, m.depthWrite ? 1f : 0f);
                var pm = m as PointsMaterial;
                if (pm != null) u.SetFloat(_Size, (float)pm.size);
                queue = blend ? 3000 : m.alphaTest > 0 ? 2450 : 2000;
                if (!m.depthTest) queue = 3900;
            }
            if (u.renderQueue != queue) u.renderQueue = queue;
            if (m.uniforms != null)
            {
                foreach (var kv in m.uniforms)
                {
                    object val = kv.Value != null ? kv.Value.boxed : null;
                    if (val == null) continue;
                    string pn = "_" + kv.Key;
                    if (val is double) u.SetFloat(pn, (float)(double)val);
                    else if (val is int) u.SetFloat(pn, (int)val);
                    else if (val is bool) u.SetFloat(pn, (bool)val ? 1f : 0f);
                    else if (val is Color) u.SetVector(pn, Lin((Color)val, 1, 1));
                    else if (val is Vector3) { var q = (Vector3)val; u.SetVector(pn, new UE.Vector4((float)q.x, (float)q.y, (float)q.z, 0)); }
                    else if (val is Vector2) { var q = (Vector2)val; u.SetVector(pn, new UE.Vector4((float)q.x, (float)q.y, 0, 0)); }
                    else if (val is Vector4) { var q = (Vector4)val; u.SetVector(pn, new UE.Vector4((float)q.x, (float)q.y, (float)q.z, (float)q.w)); }
                    else if (val is Texture) { var tg = texFor((Texture)val); if (tg != null) u.SetTexture(pn, tg.tex); }
                }
            }
        }

        TexGpu setTex(UE.Material u, int id, string name, Texture t)
        {
            if (t == null || t.image == null) { u.SetTexture(id, null); return null; }
            var tg = texFor(t);
            if (tg == null) { u.SetTexture(id, null); return null; }
            u.SetTexture(id, tg.tex);
            // three.js: uv * repeat + offset. A picture loaded upside down for Unity (stFlip) needs v turned over.
            if (tg.stFlip)
            {
                u.SetTextureScale(name, new UE.Vector2((float)t.repeat.x, (float)-t.repeat.y));
                u.SetTextureOffset(name, new UE.Vector2((float)t.offset.x, (float)(1 - t.offset.y)));
            }
            else
            {
                u.SetTextureScale(name, new UE.Vector2((float)t.repeat.x, (float)t.repeat.y));
                u.SetTextureOffset(name, new UE.Vector2((float)t.offset.x, (float)t.offset.y));
            }
            return tg;
        }

        TexGpu texFor(Texture t)
        {
            var tg = t._gpu as TexGpu;
            int ver = t.version * 4099 + (t.image != null ? t.image.version : 0);
            if (tg != null && tg.tex != null && tg.version == ver) { tg.frame = frame; return tg; }
            if (t.image == null) return null;
            if (tg == null) { tg = new TexGpu { src = t }; t._gpu = tg; texs.Add(tg); }
            if (tg.tex != null) UE.Object.Destroy(tg.tex);
            bool linear = t.colorSpace != SRGBColorSpace;
            bool mips = t.generateMipmaps && t.minFilter != NearestFilter && t.minFilter != LinearFilter;
            var enc = t.image as EncodedImage;
            UE.Texture2D tex;
            if (enc != null)
            {
                // straight from the PNG/JPEG file: Unity puts the picture's bottom row at v = 0 (three.js flipY = true)
                tex = new UE.Texture2D(2, 2, UE.TextureFormat.RGBA32, mips, linear);
                UE.ImageConversion.LoadImage(tex, enc.bytes, true);
                tg.stFlip = !t.flipY;
            }
            else
            {
                int w = t.image.width, h = t.image.height;
                var src = t.image.getRGBA();
                tex = new UE.Texture2D(w, h, UE.TextureFormat.RGBA32, mips, linear);
                byte[] data = src;
                if (t.flipY)
                {
                    data = new byte[w * h * 4];
                    int row = w * 4;
                    for (int y = 0; y < h; y++) Buffer.BlockCopy(src, (h - 1 - y) * row, data, y * row, row);
                }
                tex.LoadRawTextureData(data);
                tex.Apply(mips, false);
                tg.stFlip = false;
            }
            tex.name = string.IsNullOrEmpty(t.name) ? "texture" : t.name;
            tex.filterMode = t.magFilter == NearestFilter ? UE.FilterMode.Point : (mips && t.minFilter == LinearMipmapLinearFilter ? UE.FilterMode.Trilinear : UE.FilterMode.Bilinear);
            tex.wrapModeU = t.wrapS == RepeatWrapping ? UE.TextureWrapMode.Repeat : t.wrapS == MirroredRepeatWrapping ? UE.TextureWrapMode.Mirror : UE.TextureWrapMode.Clamp;
            tex.wrapModeV = t.wrapT == RepeatWrapping ? UE.TextureWrapMode.Repeat : t.wrapT == MirroredRepeatWrapping ? UE.TextureWrapMode.Mirror : UE.TextureWrapMode.Clamp;
            tex.anisoLevel = (int)MathUtils.clamp(t.anisotropy, 1, 8);
            tg.tex = tex; tg.version = ver; tg.frame = frame;
            return tg;
        }

        /// <summary>The Unity texture for a three.js texture (for the UI layer: icons, minimap).</summary>
        public UE.Texture2D unityTexture(Texture t) { var tg = texFor(t); if (tg != null) tg.frame = int.MaxValue / 2; return tg != null ? tg.tex : null; }

        // ------------------------------------------------------------------ clean-up
        // Objects taken out of the scene lose their GameObjects after a few seconds; meshes, materials and textures
        // nobody has drawn for a while are destroyed (they are rebuilt if they come back).
        const double ORPHAN_SECONDS = 4;
        void sweep()
        {
            double now = Embervale.JS.clock();
            if (now - lastSweep < 1) return;
            lastSweep = now;
            int limit = frame - 240;
            for (int i = views.Count - 1; i >= 0; i--)
            {
                var v = views[i];
                if (v.frame == frame) continue;
                if (v.go == null) { if (v.obj._view == v) v.obj._view = null; views.RemoveAt(i); continue; }
                if (v.active) { v.active = false; v.go.SetActive(false); }
                if (v.frame < limit)
                {
                    if (v.ownMesh != null) UE.Object.Destroy(v.ownMesh);
                    UE.Object.Destroy(v.go);
                    if (v.obj._view == v) v.obj._view = null;
                    views.RemoveAt(i);
                }
            }
            for (int i = geos.Count - 1; i >= 0; i--)
            {
                var g = geos[i];
                if (g.frame >= limit) continue;
                if (g.mesh != null) UE.Object.Destroy(g.mesh);
                var c = g.src._gpu as GeoCache;
                if (c != null)
                {
                    if (g.skinKey != null) { if (c.skinned != null) c.skinned.Remove(g.skinKey); }
                    else if (c.variants[g.variant] == g) c.variants[g.variant] = null;
                    c.arrays = null; c.arraysFlat = null;
                }
                geos.RemoveAt(i);
            }
            for (int i = mats.Count - 1; i >= 0; i--)
            {
                var m = mats[i];
                if (m.frame >= limit) { if (m.t0 != null) m.t0.frame = System.Math.Max(m.t0.frame, m.frame); if (m.t1 != null) m.t1.frame = System.Math.Max(m.t1.frame, m.frame); continue; }
                if (m.mat != null) UE.Object.Destroy(m.mat);
                if (m.src._gpu == m) m.src._gpu = null;
                mats.RemoveAt(i);
            }
            for (int i = texs.Count - 1; i >= 0; i--)
            {
                var t = texs[i];
                if (t.frame >= limit) continue;
                if (t.tex != null) UE.Object.Destroy(t.tex);
                if (t.src._gpu == t) t.src._gpu = null;
                texs.RemoveAt(i);
            }
        }
    }
}
