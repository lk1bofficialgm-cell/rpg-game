// three.js GLTFLoader (examples/jsm/loaders/GLTFLoader.js, r180) in C#, for the game's own models.
// Pure C#: nothing from UnityEngine in this file.
//
//   var gltf = THREE.GLTFLoader.parse(Assets.bytes("Models/knight.glb"));   →  gltf.scene, gltf.scenes, gltf.animations
//
// It builds the same object tree three.js builds, because the game code was written against that tree:
//   - a node is a Bone when a skin lists it as a joint, the mesh itself when it holds one, else an Object3D;
//   - a glTF mesh with one primitive is a Mesh / SkinnedMesh, with several it is a Group of them;
//   - names are cleaned with PropertyBinding.sanitizeNodeName and made unique in three.js's order: scene and node
//     names first, then one name per mesh primitive (so the 23 parts of "RoyalKnight" are RoyalKnight_1 ... _23,
//     because the node that holds them took "RoyalKnight" first);
//   - skinned meshes are bound with mesh.bind(skeleton, identity) and their skin weights are normalised;
//   - materials are MeshStandardMaterial, cached per glTF material, and cloned (once per combination) when a
//     primitive has no tangents, has vertex colours or has no normals, exactly like GLTFParser.assignFinalMaterial;
//   - animations are AnimationClips with tracks named "<node name>.position|quaternion|scale".
//
// What is read: .glb (and .gltf text with data: URIs), plain accessors (any component type, interleaved or not,
// normalized or not), embedded PNG/JPEG pictures, skins, LINEAR / STEP / CUBICSPLINE animations,
// KHR_materials_emissive_strength. What is not (the model files are rewritten by tools/convert-models.mjs so they
// need none of it): meshopt / Draco compression, WebP / KTX2 pictures, sparse accessors, morph targets, cameras,
// lights, points and lines, texture transforms.
using System;
using System.Collections.Generic;
using System.Text;
using SM = System.Math;
using J = Embervale.J;

public static partial class THREE
{
    /// <summary>What GLTFLoader.parse returns (the `gltf` object of three.js).</summary>
    public class GLTF
    {
        /// <summary>The default scene (scenes[json.scene || 0]).</summary>
        public Group scene;
        public List<Group> scenes;
        public List<AnimationClip> animations;
    }

    // ---------------------------------------------------------------- CUBICSPLINE interpolants
    /// <summary>
    /// Spline Interpolation. Specification: https://www.khronos.org/registry/glTF/specs/2.0/glTF-2.0.html#appendix-c-interpolation
    /// </summary>
    public class GLTFCubicSplineInterpolant : Interpolant
    {
        public GLTFCubicSplineInterpolant(double[] parameterPositions, double[] sampleValues, int sampleSize, double[] resultBuffer)
            : base(parameterPositions, sampleValues, sampleSize, resultBuffer) { }

        public override double[] copySampleValue_(int index)
        {
            // Copies a sample value to the result buffer. See description of glTF
            // CUBICSPLINE values layout in interpolate_() function below.

            double[] result = resultBuffer, values = sampleValues;
            int valueSize = this.valueSize, offset = index * valueSize * 3 + valueSize;

            for (int i = 0; i != valueSize; i++) result[i] = values[offset + i];

            return result;
        }

        public override double[] interpolate_(int i1, double t0, double t, double t1)
        {
            double[] result = resultBuffer, values = sampleValues;
            int stride = valueSize;

            int stride2 = stride * 2;
            int stride3 = stride * 3;

            double td = t1 - t0;

            double p = (t - t0) / td;
            double pp = p * p;
            double ppp = pp * p;

            int offset1 = i1 * stride3;
            int offset0 = offset1 - stride3;

            double s2 = -2 * ppp + 3 * pp;
            double s3 = ppp - pp;
            double s0 = 1 - s2;
            double s1 = s3 - pp + p;

            // Layout of keyframe output values for CUBICSPLINE animations:
            //   [ inTangent_1, splineVertex_1, outTangent_1, inTangent_2, splineVertex_2, ... ]
            for (int i = 0; i != stride; i++)
            {
                double p0 = values[offset0 + i + stride]; // splineVertex_k
                double m0 = values[offset0 + i + stride2] * td; // outTangent_k * (t_k+1 - t_k)
                double p1 = values[offset1 + i + stride]; // splineVertex_k+1
                double m1 = values[offset1 + i] * td; // inTangent_k+1 * (t_k+1 - t_k)

                result[i] = s0 * p0 + s1 * m0 + s2 * p1 + s3 * m1;
            }

            return result;
        }
    }

    public class GLTFCubicSplineQuaternionInterpolant : GLTFCubicSplineInterpolant
    {
        public GLTFCubicSplineQuaternionInterpolant(double[] parameterPositions, double[] sampleValues, int sampleSize, double[] resultBuffer)
            : base(parameterPositions, sampleValues, sampleSize, resultBuffer) { }

        public override double[] interpolate_(int i1, double t0, double t, double t1)
        {
            var result = base.interpolate_(i1, t0, t, t1);

            // _quaternion.fromArray( result ).normalize().toArray( result );
            double x = result[0], y = result[1], z = result[2], w = result[3];
            double l = SM.Sqrt(x * x + y * y + z * z + w * w);
            if (l == 0) { result[0] = 0; result[1] = 0; result[2] = 0; result[3] = 1; }
            else { l = 1 / l; result[0] = x * l; result[1] = y * l; result[2] = z * l; result[3] = w * l; }

            return result;
        }
    }

    // ---------------------------------------------------------------- the loader
    public static class GLTFLoader
    {
        /// <summary>
        /// Parse a .glb file (or .gltf JSON text with embedded data) held in memory. Synchronous.
        /// Throws when `data` is null or is not a usable glTF 2.0 file.
        /// </summary>
        public static GLTF parse(byte[] data)
        {
            if (data == null) throw new ArgumentNullException("data", "THREE.GLTFLoader: no data (is the model file missing from Resources?)");
            try
            {
                return new Parser(data).parse();
            }
            catch (GLTFException) { throw; }
            catch (NotSupportedException) { throw; }
            catch (Exception e)
            {
                // an index outside its array, a missing property, a buffer view outside its buffer ...
                throw new GLTFException("THREE.GLTFLoader: bad glTF data (" + e.GetType().Name + ": " + e.Message + ")", e);
            }
        }

        public class GLTFException : Exception
        {
            public GLTFException(string message, Exception inner = null) : base(message, inner) { }
        }

        // ---- constants of GLTFLoader.js ----
        const uint BINARY_EXTENSION_HEADER_MAGIC = 0x46546C67; // 'glTF'
        const int BINARY_EXTENSION_HEADER_LENGTH = 12;
        const uint CHUNK_JSON = 0x4E4F534A, CHUNK_BIN = 0x004E4942;
        const int TRIANGLES = 4;

        static int filterOf(J v, int fallback)
        {
            if (!v.isNumber) return fallback;
            switch ((int)v.num)
            {
                case 9728: return NearestFilter;
                case 9729: return LinearFilter;
                case 9984: return NearestMipmapNearestFilter;
                case 9985: return LinearMipmapNearestFilter;
                case 9986: return NearestMipmapLinearFilter;
                case 9987: return LinearMipmapLinearFilter;
                default: return fallback;
            }
        }
        static int wrappingOf(J v)
        {
            if (!v.isNumber) return RepeatWrapping;
            switch ((int)v.num)
            {
                case 33071: return ClampToEdgeWrapping;
                case 33648: return MirroredRepeatWrapping;
                case 10497: return RepeatWrapping;
                default: return RepeatWrapping;
            }
        }
        static int typeSize(string type)
        {
            switch (type)
            {
                case "SCALAR": return 1;
                case "VEC2": return 2;
                case "VEC3": return 3;
                case "VEC4": return 4;
                case "MAT2": return 4;
                case "MAT3": return 9;
                case "MAT4": return 16;
                default: throw new GLTFException("THREE.GLTFLoader: unknown accessor type " + type);
            }
        }
        static int componentBytes(int componentType)
        {
            switch (componentType)
            {
                case 5120: case 5121: return 1;
                case 5122: case 5123: return 2;
                case 5125: case 5126: return 4;
                default: throw new GLTFException("THREE.GLTFLoader: unknown accessor componentType " + componentType);
            }
        }
        static string attributeName(string gltfAttributeName)
        {
            switch (gltfAttributeName)
            {
                case "POSITION": return "position";
                case "NORMAL": return "normal";
                case "TANGENT": return "tangent";
                case "TEXCOORD_0": return "uv";
                case "TEXCOORD_1": return "uv1";
                case "TEXCOORD_2": return "uv2";
                case "TEXCOORD_3": return "uv3";
                case "COLOR_0": return "color";
                case "WEIGHTS_0": return "skinWeight";
                case "JOINTS_0": return "skinIndex";
                default: return gltfAttributeName.ToLowerInvariant();
            }
        }
        static string pathProperty(string path)
        {
            switch (path)
            {
                case "scale": return "scale";
                case "translation": return "position";
                case "rotation": return "quaternion";
                case "weights": return "morphTargetInfluences";
                default: return null;
            }
        }
        /// <summary>three.js MathUtils.denormalize: what BufferAttribute.getX returns for a normalized attribute.</summary>
        static double denormalize(double value, int componentType)
        {
            switch (componentType)
            {
                case 5126: return value;
                case 5125: return value / 4294967295.0;
                case 5123: return value / 65535.0;
                case 5121: return value / 255.0;
                case 5122: return SM.Max(value / 32767.0, -1.0);
                case 5120: return SM.Max(value / 127.0, -1.0);
                default: throw new GLTFException("Invalid component type.");
            }
        }
        static double getNormalizedComponentScale(int componentType)
        {
            switch (componentType)
            {
                case 5120: return 1.0 / 127;
                case 5121: return 1.0 / 255;
                case 5122: return 1.0 / 32767;
                case 5123: return 1.0 / 65535;
                default: throw new GLTFException("THREE.GLTFLoader: Unsupported normalized accessor component type.");
            }
        }
        /// <summary>JavaScript truthiness of a name: a string that is not empty.</summary>
        static bool hasName(J def) { return def["name"].isString && def["name"].str.Length > 0; }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        struct FloatBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint u;
            [System.Runtime.InteropServices.FieldOffset(0)] public float f;
        }

        static readonly string[] NEEDS_DECODER = { "EXT_meshopt_compression", "KHR_meshopt_compression", "KHR_draco_mesh_compression", "EXT_texture_webp", "EXT_texture_avif", "KHR_texture_basisu" };
        static readonly string[] SUPPORTED_REQUIRED = { "KHR_mesh_quantization", "KHR_materials_emissive_strength" };

        /// <summary>An accessor's numbers. `attribute` holds what three.js's BufferAttribute getters return.</summary>
        class Accessor
        {
            public BufferAttribute attribute;
            /// <summary>The numbers as stored in the file (before normalized integers are turned into fractions).</summary>
            public double[] raw;
            public int componentType, itemSize;
            public bool normalized;
        }

        class Parser
        {
            J json;
            byte[] glbBody;
            readonly Dictionary<int, byte[]> buffers = new Dictionary<int, byte[]>();

            // the caches of GLTFParser
            readonly Dictionary<string, int> nodeNamesUsed = new Dictionary<string, int>();
            readonly Dictionary<int, Accessor> accessorCache = new Dictionary<int, Accessor>();
            readonly Dictionary<string, BufferGeometry> primitiveCache = new Dictionary<string, BufferGeometry>();
            readonly Dictionary<int, Material> materialCache = new Dictionary<int, Material>();
            readonly Dictionary<string, Material> clonedMaterialCache = new Dictionary<string, Material>();
            Material defaultMaterial;
            readonly Dictionary<int, Texture> textureDependency = new Dictionary<int, Texture>();
            readonly Dictionary<string, Texture> textureCache = new Dictionary<string, Texture>();
            readonly Dictionary<int, Texture> sourceCache = new Dictionary<int, Texture>();
            readonly HashSet<int> failedSources = new HashSet<int>();
            readonly Dictionary<int, Object3D> meshCache = new Dictionary<int, Object3D>();
            readonly Dictionary<int, int> meshRefs = new Dictionary<int, int>(), meshUses = new Dictionary<int, int>();
            readonly Dictionary<int, Object3D> nodeCache = new Dictionary<int, Object3D>();     // _loadNodeShallow
            readonly Dictionary<int, Object3D> nodeDependency = new Dictionary<int, Object3D>(); // getDependency('node')
            readonly Dictionary<int, Skeleton> skinCache = new Dictionary<int, Skeleton>();
            readonly HashSet<int> nodesLoading = new HashSet<int>();
            readonly HashSet<int> boneNodes = new HashSet<int>();
            readonly HashSet<int> skinnedMeshes = new HashSet<int>();

            // names, worked out up front in the order three.js hands them out
            string[] sceneNames, nodeNames;
            readonly Dictionary<int, string[]> meshNames = new Dictionary<int, string[]>();

            static readonly Matrix4 _identityMatrix = new Matrix4();

            public Parser(byte[] data)
            {
                string content;
                if (data.Length >= 4 && data[0] == (byte)'g' && data[1] == (byte)'l' && data[2] == (byte)'T' && data[3] == (byte)'F')
                {
                    // GLTFBinaryExtension
                    if (data.Length < BINARY_EXTENSION_HEADER_LENGTH) throw new GLTFException("THREE.GLTFLoader: Unsupported glTF-Binary header.");
                    uint version = u32(data, 4), length = u32(data, 8);
                    if (version < 2) throw new GLTFException("THREE.GLTFLoader: Legacy binary file detected.");
                    if (length > data.Length) throw new GLTFException("THREE.GLTFLoader: the file is cut short (" + data.Length + " bytes of " + length + ").");
                    content = null;
                    long index = BINARY_EXTENSION_HEADER_LENGTH;
                    while (index + 8 <= length)
                    {
                        uint chunkLength = u32(data, (int)index), chunkType = u32(data, (int)index + 4);
                        index += 8;
                        if (index + chunkLength > length) throw new GLTFException("THREE.GLTFLoader: a chunk runs past the end of the file.");
                        if (chunkType == CHUNK_JSON) content = Encoding.UTF8.GetString(data, (int)index, (int)chunkLength);
                        else if (chunkType == CHUNK_BIN)
                        {
                            glbBody = new byte[chunkLength];
                            Buffer.BlockCopy(data, (int)index, glbBody, 0, (int)chunkLength);
                        }
                        // Clients must ignore chunks with unknown types.
                        index += chunkLength;
                    }
                    if (content == null) throw new GLTFException("THREE.GLTFLoader: JSON content not found.");
                }
                else content = Encoding.UTF8.GetString(data);

                if (!Embervale.JSON.tryParse(content, out json) || !json.isObject) throw new GLTFException("THREE.GLTFLoader: the file is not glTF (JSON could not be read).");

                var asset = json["asset"];
                double version0;
                if (!asset.isObject || !asset["version"].isString || asset["version"].str.Length == 0
                    || !double.TryParse(asset["version"].str.Substring(0, 1), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out version0) || version0 < 2)
                {
                    throw new GLTFException("THREE.GLTFLoader: Unsupported asset. glTF versions >=2.0 are supported.");
                }

                foreach (var e in json["extensionsUsed"].items)
                {
                    if (Array.IndexOf(NEEDS_DECODER, e.str) >= 0)
                        throw new NotSupportedException("THREE.GLTFLoader: this file uses " + e.str + ". Convert it with unity/tools/convert-models.mjs first.");
                }
                foreach (var e in json["extensionsRequired"].items)
                {
                    if (Array.IndexOf(SUPPORTED_REQUIRED, e.str) < 0)
                        throw new NotSupportedException("THREE.GLTFLoader: required extension \"" + e.str + "\" is not supported.");
                }
            }

            static uint u32(byte[] d, int o) { return (uint)(d[o] | d[o + 1] << 8 | d[o + 2] << 16 | d[o + 3] << 24); }

            // ------------------------------------------------------------ parse
            public GLTF parse()
            {
                _markDefs();
                assignNames();

                var result = new GLTF { scenes = new List<Group>(), animations = new List<AnimationClip>() };

                // Promise.all( [ getDependencies( 'scene' ), getDependencies( 'animation' ), getDependencies( 'camera' ) ] )
                int nScenes = json["scenes"].Count;
                for (int i = 0; i < nScenes; i++) result.scenes.Add(loadScene(i));
                int nAnimations = json["animations"].Count;
                for (int i = 0; i < nAnimations; i++) result.animations.Add(loadAnimation(i));

                int sceneIndex = json["scene"].isNumber ? (int)json["scene"].num : 0;
                result.scene = sceneIndex >= 0 && sceneIndex < result.scenes.Count ? result.scenes[sceneIndex] : null;

                foreach (var scene in result.scenes) scene.updateMatrixWorld();

                return result;
            }

            /// <summary>Marks the special nodes/meshes in json for efficient parse.</summary>
            void _markDefs()
            {
                var nodeDefs = json["nodes"]; var skinDefs = json["skins"];

                // Nothing in the node definition indicates whether it is a Bone or an
                // Object3D. Use the skins' joint references to mark bones.
                for (int skinIndex = 0, skinLength = skinDefs.Count; skinIndex < skinLength; skinIndex++)
                {
                    foreach (var joint in skinDefs[skinIndex]["joints"].items)
                    {
                        int j = (int)joint.num;
                        if (j < 0 || j >= nodeDefs.Count) throw new GLTFException("THREE.GLTFLoader: skin " + skinIndex + " names joint " + j + ", which is not a node.");
                        boneNodes.Add(j);
                    }
                }

                // Iterate over all nodes, marking references to shared resources,
                // as well as skeleton joints.
                for (int nodeIndex = 0, nodeLength = nodeDefs.Count; nodeIndex < nodeLength; nodeIndex++)
                {
                    var nodeDef = nodeDefs[nodeIndex];

                    if (nodeDef["mesh"].isNumber)
                    {
                        int mesh = (int)nodeDef["mesh"].num;
                        // _addNodeRef( this.meshCache, nodeDef.mesh )
                        if (!meshRefs.ContainsKey(mesh)) { meshRefs[mesh] = 0; meshUses[mesh] = 0; }
                        meshRefs[mesh]++;

                        // Nothing in the mesh definition indicates whether it is
                        // a SkinnedMesh or Mesh. Use the node's mesh reference
                        // to mark SkinnedMesh if node has skin.
                        if (nodeDef["skin"].isNumber) skinnedMeshes.Add(mesh);
                    }
                }
            }

            // ------------------------------------------------------------ names
            /// <summary>
            /// three.js names things as its promises run: scenes and nodes while the tree is first walked (a node,
            /// then its children, then the joints of its skin; then the nodes animations point at), and only later
            /// the meshes, one name per primitive. Names that clash get _1, _2 ... in that order, so the same walk is
            /// done here before anything is built.
            /// </summary>
            void assignNames()
            {
                var nodeDefs = json["nodes"]; var sceneDefs = json["scenes"]; var skinDefs = json["skins"]; var meshDefs = json["meshes"];
                sceneNames = new string[sceneDefs.Count];
                nodeNames = new string[nodeDefs.Count];
                var dependencySeen = new bool[nodeDefs.Count]; var shallowSeen = new bool[nodeDefs.Count];
                var skinSeen = new bool[skinDefs.Count];
                var meshOrder = new List<int>(); var meshSeen = new HashSet<int>();

                Action<int> shallow = (nodeIndex) =>
                {
                    if (nodeIndex < 0 || nodeIndex >= nodeDefs.Count) throw new GLTFException("THREE.GLTFLoader: node " + nodeIndex + " does not exist.");
                    if (shallowSeen[nodeIndex]) return;
                    shallowSeen[nodeIndex] = true;
                    var nodeDef = nodeDefs[nodeIndex];
                    nodeNames[nodeIndex] = hasName(nodeDef) ? createUniqueName(nodeDef["name"].str) : "";
                    if (nodeDef["mesh"].isNumber && meshSeen.Add((int)nodeDef["mesh"].num)) meshOrder.Add((int)nodeDef["mesh"].num);
                };
                Action<int, int> dependency = null;
                dependency = (nodeIndex, depth) =>
                {
                    if (nodeIndex < 0 || nodeIndex >= nodeDefs.Count) throw new GLTFException("THREE.GLTFLoader: node " + nodeIndex + " does not exist.");
                    if (dependencySeen[nodeIndex]) return;
                    dependencySeen[nodeIndex] = true;
                    var nodeDef = nodeDefs[nodeIndex];
                    shallow(nodeIndex);
                    foreach (var child in nodeDef["children"].items) dependency((int)child.num, depth + 1);
                    if (nodeDef["skin"].isNumber)
                    {
                        int skinIndex = (int)nodeDef["skin"].num;
                        if (skinIndex < 0 || skinIndex >= skinDefs.Count) throw new GLTFException("THREE.GLTFLoader: skin " + skinIndex + " does not exist.");
                        if (!skinSeen[skinIndex])
                        {
                            skinSeen[skinIndex] = true;
                            foreach (var joint in skinDefs[skinIndex]["joints"].items) shallow((int)joint.num);
                        }
                    }
                };

                for (int i = 0; i < sceneDefs.Count; i++)
                {
                    var sceneDef = sceneDefs[i];
                    sceneNames[i] = hasName(sceneDef) ? createUniqueName(sceneDef["name"].str) : null;
                    foreach (var id in sceneDef["nodes"].items) dependency((int)id.num, 0);
                }
                foreach (var animationDef in json["animations"].items)
                {
                    foreach (var channel in animationDef["channels"].items)
                    {
                        var target = channel["target"];
                        if (!target["node"].isNumber) continue;
                        dependency((int)target["node"].num, 0);
                    }
                }

                // mesh.name = parser.createUniqueName( meshDef.name || ( 'mesh_' + meshIndex ) );   (once per primitive)
                foreach (int meshIndex in meshOrder)
                {
                    if (meshIndex < 0 || meshIndex >= meshDefs.Count) throw new GLTFException("THREE.GLTFLoader: mesh " + meshIndex + " does not exist.");
                    var meshDef = meshDefs[meshIndex];
                    int n = meshDef["primitives"].Count;
                    var names = new string[n];
                    for (int i = 0; i < n; i++) names[i] = createUniqueName(hasName(meshDef) ? meshDef["name"].str : "mesh_" + meshIndex);
                    meshNames[meshIndex] = names;
                }
            }

            /// <summary>When Object3D instances are targeted by animation, they need unique names.</summary>
            string createUniqueName(string originalName)
            {
                string sanitizedName = PropertyBinding.sanitizeNodeName(originalName ?? "");

                int used;
                if (nodeNamesUsed.TryGetValue(sanitizedName, out used))
                {
                    nodeNamesUsed[sanitizedName] = used + 1;
                    return sanitizedName + "_" + (used + 1);
                }
                else
                {
                    nodeNamesUsed[sanitizedName] = 0;

                    return sanitizedName;
                }
            }

            // ------------------------------------------------------------ extras
            static object toObject(J v)
            {
                if (v.isString) return v.str;
                if (v.isNumber) return v.num;
                if (v.isBool) return v.boolean;
                if (v.isNull) return null;
                return v;
            }
            static void assignExtrasToUserData(Dictionary<string, object> userData, J gltfDef)
            {
                var extras = gltfDef["extras"];
                if (extras.isObject) foreach (string k in extras.keys) userData[k] = toObject(extras[k]);
            }

            // ------------------------------------------------------------ buffers
            byte[] loadBuffer(int bufferIndex)
            {
                byte[] b;
                if (buffers.TryGetValue(bufferIndex, out b)) return b;
                var bufferDef = json["buffers"][bufferIndex];
                if (!bufferDef.isObject) throw new GLTFException("THREE.GLTFLoader: buffer " + bufferIndex + " does not exist.");

                if (!bufferDef["uri"].isString)
                {
                    // If present, GLB container is required to be the first buffer.
                    if (bufferIndex != 0 || glbBody == null) throw new GLTFException("THREE.GLTFLoader: buffer " + bufferIndex + " has no data.");
                    b = glbBody;
                }
                else
                {
                    string uri = bufferDef["uri"].str;
                    b = dataUri(uri);
                    if (b == null) throw new NotSupportedException("THREE.GLTFLoader: Failed to load buffer \"" + uri + "\" (only data inside the file is supported).");
                }
                if (bufferDef["byteLength"].isNumber && b.Length < (long)bufferDef["byteLength"].num) throw new GLTFException("THREE.GLTFLoader: buffer " + bufferIndex + " is shorter than its byteLength.");
                buffers[bufferIndex] = b;
                return b;
            }

            static byte[] dataUri(string uri)
            {
                if (!uri.StartsWith("data:", StringComparison.Ordinal)) return null;
                int comma = uri.IndexOf(',');
                if (comma < 0 || uri.IndexOf(";base64", 0, comma, StringComparison.Ordinal) < 0) return null;
                return Convert.FromBase64String(uri.Substring(comma + 1));
            }

            /// <summary>Where a buffer view's bytes are: the buffer, the first byte and the length.</summary>
            byte[] bufferView(int bufferViewIndex, out int offset, out int length)
            {
                var def = json["bufferViews"][bufferViewIndex];
                if (!def.isObject) throw new GLTFException("THREE.GLTFLoader: buffer view " + bufferViewIndex + " does not exist.");
                var buffer = loadBuffer((int)def["buffer"].num);
                long byteLength = (long)def["byteLength"].num, byteOffset = (long)def["byteOffset"].num;
                if (byteOffset < 0 || byteLength < 0 || byteOffset + byteLength > buffer.Length) throw new GLTFException("THREE.GLTFLoader: buffer view " + bufferViewIndex + " lies outside its buffer.");
                offset = (int)byteOffset; length = (int)byteLength;
                return buffer;
            }

            // ------------------------------------------------------------ accessors
            Accessor loadAccessor(int accessorIndex)
            {
                Accessor cached;
                if (accessorCache.TryGetValue(accessorIndex, out cached)) return cached;

                var accessorDef = json["accessors"][accessorIndex];
                if (!accessorDef.isObject) throw new GLTFException("THREE.GLTFLoader: accessor " + accessorIndex + " does not exist.");
                if (!accessorDef["sparse"].isUndefined) throw new NotSupportedException("THREE.GLTFLoader: sparse accessors are not supported.");

                int itemSize = typeSize(accessorDef["type"].str);
                int componentType = (int)accessorDef["componentType"].num;
                int elementBytes = componentBytes(componentType);
                int count = (int)accessorDef["count"].num;
                if (count < 0) throw new GLTFException("THREE.GLTFLoader: accessor " + accessorIndex + " has a negative count.");
                bool normalized = accessorDef["normalized"].isBool && accessorDef["normalized"].boolean;

                var raw = new double[count * itemSize];

                if (accessorDef["bufferView"].isNumber)
                {
                    int viewIndex = (int)accessorDef["bufferView"].num;
                    int viewOffset, viewLength;
                    var data = bufferView(viewIndex, out viewOffset, out viewLength);
                    int itemBytes = elementBytes * itemSize;
                    int byteOffset = (int)accessorDef["byteOffset"].num;
                    var strideDef = json["bufferViews"][viewIndex]["byteStride"];
                    int byteStride = strideDef.isNumber && (int)strideDef.num != 0 ? (int)strideDef.num : itemBytes;
                    if (byteOffset < 0 || (count > 0 && (long)byteOffset + (long)(count - 1) * byteStride + itemBytes > viewLength))
                        throw new GLTFException("THREE.GLTFLoader: accessor " + accessorIndex + " reads past the end of its buffer view.");

                    int start = viewOffset + byteOffset;
                    var fb = new FloatBits();
                    for (int i = 0; i < count; i++)
                    {
                        int o = start + i * byteStride, w = i * itemSize;
                        for (int c = 0; c < itemSize; c++, o += elementBytes)
                        {
                            switch (componentType)
                            {
                                case 5126: fb.u = (uint)(data[o] | data[o + 1] << 8 | data[o + 2] << 16 | data[o + 3] << 24); raw[w + c] = fb.f; break;
                                case 5123: raw[w + c] = data[o] | data[o + 1] << 8; break;
                                case 5121: raw[w + c] = data[o]; break;
                                case 5122: raw[w + c] = (short)(data[o] | data[o + 1] << 8); break;
                                case 5120: raw[w + c] = (sbyte)data[o]; break;
                                default: raw[w + c] = (uint)(data[o] | data[o + 1] << 8 | data[o + 2] << 16 | data[o + 3] << 24); break; // 5125
                            }
                        }
                    }
                }

                double[] values = raw;
                if (normalized && componentType != 5126)
                {
                    // three.js keeps the integers and divides in getX(); here the attribute holds what getX() returns
                    values = new double[raw.Length];
                    for (int i = 0; i < raw.Length; i++) values[i] = denormalize(raw[i], componentType);
                }

                var accessor = new Accessor { attribute = new BufferAttribute(values, itemSize, false), raw = raw, componentType = componentType, itemSize = itemSize, normalized = normalized };
                accessorCache[accessorIndex] = accessor;
                return accessor;
            }

            // ------------------------------------------------------------ textures
            Texture loadTexture(int textureIndex)
            {
                Texture t;
                if (textureDependency.TryGetValue(textureIndex, out t)) return t;

                var textureDef = json["textures"][textureIndex];
                if (!textureDef.isObject) throw new GLTFException("THREE.GLTFLoader: texture " + textureIndex + " does not exist.");
                if (!textureDef["source"].isNumber) throw new NotSupportedException("THREE.GLTFLoader: texture " + textureIndex + " has no plain image source.");
                int sourceIndex = (int)textureDef["source"].num;
                var sourceDef = json["images"][sourceIndex];
                if (!sourceDef.isObject) throw new GLTFException("THREE.GLTFLoader: image " + sourceIndex + " does not exist.");

                t = loadTextureImage(textureIndex, sourceIndex, textureDef, sourceDef);
                textureDependency[textureIndex] = t;
                return t;
            }

            Texture loadTextureImage(int textureIndex, int sourceIndex, J textureDef, J sourceDef)
            {
                string cacheKey = (sourceDef["uri"].isString && sourceDef["uri"].str.Length > 0 ? sourceDef["uri"].str : sourceDef["bufferView"].str) + ":" + (textureDef["sampler"].isNumber ? textureDef["sampler"].str : "undefined");

                Texture texture;
                if (textureCache.TryGetValue(cacheKey, out texture)) return texture;

                texture = loadImageSource(sourceIndex, sourceDef);
                if (texture != null)
                {
                    texture.flipY = false;

                    texture.name = textureDef["name"].isString && textureDef["name"].str.Length > 0 ? textureDef["name"].str
                        : sourceDef["name"].isString ? sourceDef["name"].str : "";

                    if (texture.name == "" && sourceDef["uri"].isString && !sourceDef["uri"].str.StartsWith("data:image/", StringComparison.Ordinal))
                    {
                        texture.name = sourceDef["uri"].str;
                    }

                    var sampler = textureDef["sampler"].isNumber ? json["samplers"][(int)textureDef["sampler"].num] : J.undefined;

                    texture.magFilter = filterOf(sampler["magFilter"], LinearFilter);
                    texture.minFilter = filterOf(sampler["minFilter"], LinearMipmapLinearFilter);
                    texture.wrapS = wrappingOf(sampler["wrapS"]);
                    texture.wrapT = wrappingOf(sampler["wrapT"]);
                    texture.generateMipmaps = texture.minFilter != NearestFilter && texture.minFilter != LinearFilter;
                }

                textureCache[cacheKey] = texture;
                return texture;
            }

            /// <summary>The picture of image `sourceIndex` as a new Texture, or null when it cannot be had (three.js: a failed load).</summary>
            Texture loadImageSource(int sourceIndex, J sourceDef)
            {
                if (failedSources.Contains(sourceIndex)) return null;

                Texture first;
                if (sourceCache.TryGetValue(sourceIndex, out first))
                {
                    // this.sourceCache[ sourceIndex ].then( ( texture ) => texture.clone() )
                    // (the picture is shared; three.js takes the copy before a colour space is given to either)
                    var copy = new Texture(first.image);
                    copy.name = first.name; copy.flipY = first.flipY; copy.wrapS = first.wrapS; copy.wrapT = first.wrapT;
                    copy.magFilter = first.magFilter; copy.minFilter = first.minFilter; copy.generateMipmaps = first.generateMipmaps;
                    copy.userData = new Dictionary<string, object>(first.userData);
                    copy.needsUpdate = true;
                    return copy;
                }

                byte[] bytes = null;
                string mimeType = sourceDef["mimeType"].isString ? sourceDef["mimeType"].str : null;

                if (sourceDef["bufferView"].isNumber)
                {
                    int offset, length;
                    var data = bufferView((int)sourceDef["bufferView"].num, out offset, out length);
                    bytes = new byte[length];
                    Buffer.BlockCopy(data, offset, bytes, 0, length);
                }
                else if (!sourceDef["uri"].isString)
                {
                    throw new GLTFException("THREE.GLTFLoader: Image " + sourceIndex + " is missing URI and bufferView");
                }
                else
                {
                    string uri = sourceDef["uri"].str;
                    bytes = dataUri(uri);
                    if (mimeType == null) mimeType = getImageURIMimeType(uri);
                }

                if (bytes == null)
                {
                    Embervale.JS.warn("THREE.GLTFLoader: Couldn't load texture " + sourceDef["uri"].str);
                    failedSources.Add(sourceIndex);
                    return null;
                }

                if (mimeType == null) mimeType = sniffMimeType(bytes);
                if (mimeType != "image/png" && mimeType != "image/jpeg")
                    throw new NotSupportedException("THREE.GLTFLoader: image " + sourceIndex + " is " + mimeType + " (only PNG and JPEG can be read). Convert the model with unity/tools/convert-models.mjs.");

                var texture = new Texture(new EncodedImage(bytes, mimeType));
                texture.needsUpdate = true;

                assignExtrasToUserData(texture.userData, sourceDef);

                texture.userData["mimeType"] = mimeType;

                sourceCache[sourceIndex] = texture;
                return texture;
            }

            static string getImageURIMimeType(string uri)
            {
                if (uri.StartsWith("data:image/jpeg", StringComparison.Ordinal) || uri.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || uri.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)) return "image/jpeg";
                if (uri.StartsWith("data:image/webp", StringComparison.Ordinal) || uri.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) return "image/webp";
                if (uri.StartsWith("data:image/ktx2", StringComparison.Ordinal) || uri.EndsWith(".ktx2", StringComparison.OrdinalIgnoreCase)) return "image/ktx2";
                return "image/png";
            }
            static string sniffMimeType(byte[] b)
            {
                if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8) return "image/jpeg";
                if (b.Length > 12 && b[0] == (byte)'R' && b[1] == (byte)'I' && b[2] == (byte)'F' && b[3] == (byte)'F' && b[8] == (byte)'W') return "image/webp";
                return "image/png";
            }

            /// <summary>Asynchronously assigns a texture to the given material parameters (here: returns it, or null).</summary>
            Texture assignTexture(J mapDef, string colorSpace = null)
            {
                if (!mapDef["index"].isNumber) throw new GLTFException("THREE.GLTFLoader: a material texture has no index.");
                var texture = loadTexture((int)mapDef["index"].num);

                if (texture == null) return null;

                // (texCoord > 0 and KHR_texture_transform would need a copy of the texture with its own uv channel /
                //  transform; the model files use neither)

                if (colorSpace != null)
                {
                    texture.colorSpace = colorSpace;
                }

                return texture;
            }

            // ------------------------------------------------------------ materials
            /// <summary>The default material used when a mesh does not have a material.</summary>
            Material createDefaultMaterial()
            {
                if (defaultMaterial == null)
                {
                    var m = new MeshStandardMaterial();
                    m.color.setRGB(1, 1, 1); m.emissive.setRGB(0, 0, 0);
                    m.metalness = 1; m.roughness = 1; m.transparent = false; m.depthTest = true; m.side = FrontSide;
                    defaultMaterial = m;
                }
                return defaultMaterial;
            }

            Material loadMaterial(int materialIndex)
            {
                Material cached;
                if (materialCache.TryGetValue(materialIndex, out cached)) return cached;

                var materialDef = json["materials"][materialIndex];
                if (!materialDef.isObject) throw new GLTFException("THREE.GLTFLoader: material " + materialIndex + " does not exist.");
                var materialExtensions = materialDef["extensions"];
                if (materialExtensions["KHR_materials_unlit"].isObject) throw new NotSupportedException("THREE.GLTFLoader: KHR_materials_unlit is not supported.");

                var material = new MeshStandardMaterial();

                // Specification:
                // https://github.com/KhronosGroup/glTF/tree/master/specification/2.0#metallic-roughness-material

                var metallicRoughness = materialDef["pbrMetallicRoughness"];

                material.color.setRGB(1.0, 1.0, 1.0);
                material.opacity = 1.0;

                if (metallicRoughness["baseColorFactor"].isArray)
                {
                    var array = metallicRoughness["baseColorFactor"];

                    // setRGB( r, g, b, LinearSRGBColorSpace ): the numbers are linear already
                    material.color.setRGB(array[0].num, array[1].num, array[2].num);
                    material.opacity = array[3].num;
                }

                if (!metallicRoughness["baseColorTexture"].isUndefined)
                {
                    material.map = assignTexture(metallicRoughness["baseColorTexture"], SRGBColorSpace);
                }

                material.metalness = metallicRoughness["metallicFactor"].isNumber ? metallicRoughness["metallicFactor"].num : 1.0;
                material.roughness = metallicRoughness["roughnessFactor"].isNumber ? metallicRoughness["roughnessFactor"].num : 1.0;

                if (!metallicRoughness["metallicRoughnessTexture"].isUndefined)
                {
                    material.metalnessMap = assignTexture(metallicRoughness["metallicRoughnessTexture"]);
                    material.roughnessMap = assignTexture(metallicRoughness["metallicRoughnessTexture"]);
                }

                // GLTFMaterialsEmissiveStrengthExtension
                var emissiveStrength = materialExtensions["KHR_materials_emissive_strength"]["emissiveStrength"];
                if (emissiveStrength.isNumber) material.emissiveIntensity = emissiveStrength.num;

                if (materialDef["doubleSided"].isBool && materialDef["doubleSided"].boolean)
                {
                    material.side = DoubleSide;
                }

                string alphaMode = materialDef["alphaMode"].isString && materialDef["alphaMode"].str.Length > 0 ? materialDef["alphaMode"].str : "OPAQUE";

                if (alphaMode == "BLEND")
                {
                    material.transparent = true;

                    // See: https://github.com/mrdoob/three.js/issues/17706
                    material.depthWrite = false;
                }
                else
                {
                    material.transparent = false;

                    if (alphaMode == "MASK")
                    {
                        material.alphaTest = materialDef["alphaCutoff"].isNumber ? materialDef["alphaCutoff"].num : 0.5;
                    }
                }

                if (!materialDef["normalTexture"].isUndefined)
                {
                    material.normalMap = assignTexture(materialDef["normalTexture"]);
                    // (normalScale: the Unity shaders do not use normal maps)
                }

                if (!materialDef["occlusionTexture"].isUndefined)
                {
                    material.aoMap = assignTexture(materialDef["occlusionTexture"]);
                }

                if (materialDef["emissiveFactor"].isArray)
                {
                    var emissiveFactor = materialDef["emissiveFactor"];
                    material.emissive.setRGB(emissiveFactor[0].num, emissiveFactor[1].num, emissiveFactor[2].num);
                }

                if (!materialDef["emissiveTexture"].isUndefined)
                {
                    material.emissiveMap = assignTexture(materialDef["emissiveTexture"], SRGBColorSpace);
                }

                if (hasName(materialDef)) material.name = materialDef["name"].str;

                assignExtrasToUserData(material.userData, materialDef);

                materialCache[materialIndex] = material;
                return material;
            }

            /// <summary>Assigns final material to a Mesh object: clones it if the geometry needs different settings.</summary>
            void assignFinalMaterial(Mesh mesh)
            {
                var geometry = mesh.geometry;
                var material = mesh.material;

                bool useDerivativeTangents = geometry.attributes["tangent"] == null;
                bool useVertexColors = geometry.attributes.color != null;
                bool useFlatShading = geometry.attributes.normal == null;

                // Clone the material if it will be modified
                if (useDerivativeTangents || useVertexColors || useFlatShading)
                {
                    string cacheKey = "ClonedMaterial:" + material.uuid + ":";

                    if (useDerivativeTangents) cacheKey += "derivative-tangents:";
                    if (useVertexColors) cacheKey += "vertex-colors:";
                    if (useFlatShading) cacheKey += "flat-shading:";

                    Material cachedMaterial;

                    if (!clonedMaterialCache.TryGetValue(cacheKey, out cachedMaterial))
                    {
                        cachedMaterial = material.clone();

                        if (useVertexColors) cachedMaterial.vertexColors = true;
                        if (useFlatShading) cachedMaterial.flatShading = true;

                        // (useDerivativeTangents flips normalScale.y in three.js; there is no normalScale here)

                        clonedMaterialCache[cacheKey] = cachedMaterial;
                    }

                    material = cachedMaterial;
                }

                mesh.material = material;
            }

            // ------------------------------------------------------------ geometries
            static string createAttributesKey(J attributes)
            {
                var keys = new List<string>(attributes.keys);
                keys.Sort(string.CompareOrdinal);
                var sb = new StringBuilder();
                foreach (string k in keys) sb.Append(k).Append(':').Append(attributes[k].str).Append(';');
                return sb.ToString();
            }
            static string createPrimitiveKey(J primitiveDef)
            {
                return (primitiveDef["indices"].isNumber ? primitiveDef["indices"].str : "undefined") + ":" + createAttributesKey(primitiveDef["attributes"]) + ":" + (primitiveDef["mode"].isNumber ? primitiveDef["mode"].str : "undefined");
            }

            BufferGeometry loadGeometry(J primitive)
            {
                string cacheKey = createPrimitiveKey(primitive);
                BufferGeometry cached;
                if (primitiveCache.TryGetValue(cacheKey, out cached)) return cached;

                if (!primitive["extensions"]["KHR_draco_mesh_compression"].isUndefined) throw new NotSupportedException("THREE.GLTFLoader: KHR_draco_mesh_compression is not supported.");

                var geometry = addPrimitiveAttributes(new BufferGeometry(), primitive);
                primitiveCache[cacheKey] = geometry;
                return geometry;
            }

            BufferGeometry addPrimitiveAttributes(BufferGeometry geometry, J primitiveDef)
            {
                var attributes = primitiveDef["attributes"];
                if (!attributes.isObject) throw new GLTFException("THREE.GLTFLoader: a mesh primitive has no attributes.");

                foreach (string gltfAttributeName in attributes.keys)
                {
                    string threeAttributeName = attributeName(gltfAttributeName);

                    // Skip attributes already provided by e.g. Draco extension.
                    if (geometry.attributes[threeAttributeName] != null) continue;

                    if (!attributes[gltfAttributeName].isNumber) throw new GLTFException("THREE.GLTFLoader: attribute " + gltfAttributeName + " has no accessor.");
                    geometry.setAttribute(threeAttributeName, loadAccessor((int)attributes[gltfAttributeName].num).attribute);
                }

                if (primitiveDef["indices"].isNumber && geometry.index == null)
                {
                    geometry.setIndex(loadAccessor((int)primitiveDef["indices"].num).attribute);
                }

                assignExtrasToUserData(geometry.userData, primitiveDef);

                computeBounds(geometry, primitiveDef);

                if (!primitiveDef["targets"].isUndefined) Embervale.JS.warn("THREE.GLTFLoader: morph targets are not supported and were left out.");

                return geometry;
            }

            void computeBounds(BufferGeometry geometry, J primitiveDef)
            {
                var attributes = primitiveDef["attributes"];

                var box = new Box3();

                if (attributes["POSITION"].isNumber)
                {
                    var accessor = json["accessors"][(int)attributes["POSITION"].num];

                    var min = accessor["min"];
                    var max = accessor["max"];

                    // glTF requires 'min' and 'max', but VRM (which extends glTF) currently ignores that requirement.

                    if (min.isArray && max.isArray)
                    {
                        box.set(
                            new Vector3(min[0].num, min[1].num, min[2].num),
                            new Vector3(max[0].num, max[1].num, max[2].num)
                        );

                        if (accessor["normalized"].isBool && accessor["normalized"].boolean)
                        {
                            double boxScale = getNormalizedComponentScale((int)accessor["componentType"].num);
                            box.min.multiplyScalar(boxScale);
                            box.max.multiplyScalar(boxScale);
                        }
                    }
                    else
                    {
                        Embervale.JS.warn("THREE.GLTFLoader: Missing min/max properties for accessor POSITION.");

                        return;
                    }
                }
                else
                {
                    return;
                }

                geometry.boundingBox = box;

                var sphere = new Sphere();

                box.getCenter(sphere.center);
                sphere.radius = box.min.distanceTo(box.max) / 2;

                geometry.boundingSphere = sphere;
            }

            /// <summary>three.js SkinnedMesh.normalizeSkinWeights (the weights live in a Float32Array there).</summary>
            static void normalizeSkinWeights(SkinnedMesh mesh)
            {
                var skinWeight = mesh.geometry.attributes.skinWeight;
                if (skinWeight == null || skinWeight.itemSize != 4) return;

                var a = skinWeight.array;
                for (int i = 0, l = skinWeight.count; i < l; i++)
                {
                    int o = i * 4;
                    double x = a[o], y = a[o + 1], z = a[o + 2], w = a[o + 3];

                    double scale = 1.0 / (SM.Abs(x) + SM.Abs(y) + SM.Abs(z) + SM.Abs(w));

                    if (!double.IsPositiveInfinity(scale))
                    {
                        x *= scale; y *= scale; z *= scale; w *= scale;
                    }
                    else
                    {
                        x = 1; y = 0; z = 0; w = 0; // do something reasonable
                    }

                    a[o] = (double)(float)x; a[o + 1] = (double)(float)y; a[o + 2] = (double)(float)z; a[o + 3] = (double)(float)w;
                }
                skinWeight.needsUpdate = true;
            }

            // ------------------------------------------------------------ meshes
            /// <summary>A Group, Mesh or SkinnedMesh for a glTF mesh (a Group when it has several primitives).</summary>
            Object3D loadMesh(int meshIndex)
            {
                Object3D cached;
                if (meshCache.TryGetValue(meshIndex, out cached)) return cached;

                var meshDef = json["meshes"][meshIndex];
                if (!meshDef.isObject) throw new GLTFException("THREE.GLTFLoader: mesh " + meshIndex + " does not exist.");
                var primitives = meshDef["primitives"];
                if (!primitives.isArray || primitives.Count == 0) throw new GLTFException("THREE.GLTFLoader: mesh " + meshIndex + " has no primitives.");

                var materials = new List<Material>();
                for (int i = 0, il = primitives.Count; i < il; i++)
                {
                    materials.Add(primitives[i]["material"].isNumber ? loadMaterial((int)primitives[i]["material"].num) : createDefaultMaterial());
                }

                var geometries = new List<BufferGeometry>();
                for (int i = 0, il = primitives.Count; i < il; i++) geometries.Add(loadGeometry(primitives[i]));

                string[] names;
                if (!meshNames.TryGetValue(meshIndex, out names))
                {
                    // (a mesh no node uses is never loaded by three.js; this cannot be reached through the scene)
                    names = new string[primitives.Count];
                    for (int i = 0; i < names.Length; i++) names[i] = createUniqueName(hasName(meshDef) ? meshDef["name"].str : "mesh_" + meshIndex);
                }

                var meshes = new List<Mesh>();

                for (int i = 0, il = geometries.Count; i < il; i++)
                {
                    var geometry = geometries[i];
                    var primitive = primitives[i];

                    // .isSkinnedMesh isn't in glTF spec. See ._markDefs()

                    Mesh mesh;

                    var material = materials[i];

                    if (!primitive["mode"].isNumber || (int)primitive["mode"].num == TRIANGLES)
                    {
                        mesh = skinnedMeshes.Contains(meshIndex)
                            ? new SkinnedMesh(geometry, material)
                            : new Mesh(geometry, material);

                        if (mesh.isSkinnedMesh)
                        {
                            // normalize skin weights to fix malformed assets (see #15319)
                            normalizeSkinWeights((SkinnedMesh)mesh);
                        }
                    }
                    else
                    {
                        throw new NotSupportedException("THREE.GLTFLoader: Primitive mode unsupported: " + primitive["mode"].str + " (only triangle lists are read).");
                    }

                    mesh.name = names[i];

                    assignExtrasToUserData(mesh.userData, meshDef);

                    assignFinalMaterial(mesh);

                    meshes.Add(mesh);
                }

                Object3D result;

                if (meshes.Count == 1)
                {
                    result = meshes[0];
                }
                else
                {
                    var group = new Group();

                    for (int i = 0, il = meshes.Count; i < il; i++)
                    {
                        group.add(meshes[i]);
                    }

                    result = group;
                }

                meshCache[meshIndex] = result;
                return result;
            }

            // ------------------------------------------------------------ skins
            Skeleton loadSkin(int skinIndex)
            {
                Skeleton cached;
                if (skinCache.TryGetValue(skinIndex, out cached)) return cached;

                var skinDef = json["skins"][skinIndex];
                if (!skinDef.isObject) throw new GLTFException("THREE.GLTFLoader: skin " + skinIndex + " does not exist.");

                var jointNodes = new List<Object3D>();
                foreach (var joint in skinDef["joints"].items) jointNodes.Add(_loadNodeShallow((int)joint.num));

                Accessor inverseBindMatrices = skinDef["inverseBindMatrices"].isNumber ? loadAccessor((int)skinDef["inverseBindMatrices"].num) : null;
                if (inverseBindMatrices != null && (inverseBindMatrices.itemSize != 16 || inverseBindMatrices.attribute.count < jointNodes.Count))
                    throw new GLTFException("THREE.GLTFLoader: skin " + skinIndex + " has too few inverse bind matrices.");

                // Note that bones (joint nodes) may or may not be in the
                // scene graph at this time.

                var bones = new List<Bone>();
                var boneInverses = new List<Matrix4>();

                for (int i = 0, il = jointNodes.Count; i < il; i++)
                {
                    var jointNode = jointNodes[i] as Bone;

                    if (jointNode != null)
                    {
                        bones.Add(jointNode);

                        var mat = new Matrix4();

                        if (inverseBindMatrices != null)
                        {
                            mat.fromArray(inverseBindMatrices.attribute.array, i * 16);
                        }

                        boneInverses.Add(mat);
                    }
                    else
                    {
                        Embervale.JS.warn("THREE.GLTFLoader: Joint \"" + skinDef["joints"][i].str + "\" could not be found.");
                    }
                }

                var skeleton = new Skeleton(bones, boneInverses);
                skinCache[skinIndex] = skeleton;
                return skeleton;
            }

            // ------------------------------------------------------------ animations
            AnimationClip loadAnimation(int animationIndex)
            {
                var animationDef = json["animations"][animationIndex];
                string animationName = hasName(animationDef) ? animationDef["name"].str : "animation_" + animationIndex;

                var tracks = new List<KeyframeTrack>();

                var channels = animationDef["channels"];
                for (int i = 0, il = channels.Count; i < il; i++)
                {
                    var channel = channels[i];
                    var sampler = animationDef["samplers"][(int)channel["sampler"].num];
                    if (!sampler.isObject) throw new GLTFException("THREE.GLTFLoader: animation " + animationName + " channel " + i + " has no sampler.");
                    var target = channel["target"];

                    if (!target["node"].isNumber) continue;

                    var node = loadNode((int)target["node"].num);
                    var inputAccessor = loadAccessor((int)sampler["input"].num);
                    var outputAccessor = loadAccessor((int)sampler["output"].num);

                    node.updateMatrix();

                    var createdTracks = _createAnimationTracks(node, inputAccessor, outputAccessor, sampler, target);

                    if (createdTracks != null)
                    {
                        for (int k = 0; k < createdTracks.Count; k++)
                        {
                            tracks.Add(createdTracks[k]);
                        }
                    }
                }

                var animation = new AnimationClip(animationName, -1, tracks);

                assignExtrasToUserData(animation.userData, animationDef);

                return animation;
            }

            List<KeyframeTrack> _createAnimationTracks(Object3D node, Accessor inputAccessor, Accessor outputAccessor, J sampler, J target)
            {
                var tracks = new List<KeyframeTrack>();

                string targetName = node.name != null && node.name.Length > 0 ? node.name : node.uuid;

                string path = target["path"].str;
                string property = pathProperty(path);
                if (property == null) throw new GLTFException("THREE.GLTFLoader: animation path \"" + path + "\" is not known.");

                if (property == "morphTargetInfluences")
                {
                    Embervale.JS.warn("THREE.GLTFLoader: morph target animations are not supported and were left out.");
                    return tracks;
                }

                string interpolationName = sampler["interpolation"].isString ? sampler["interpolation"].str : "LINEAR";
                int interpolation;
                switch (interpolationName)
                {
                    // We use a custom interpolant (GLTFCubicSplineInterpolation) for CUBICSPLINE tracks. Each
                    // keyframe track will be initialized with a default interpolation type, then modified.
                    case "CUBICSPLINE": interpolation = 0; break;
                    case "LINEAR": interpolation = InterpolateLinear; break;
                    case "STEP": interpolation = InterpolateDiscrete; break;
                    default: throw new GLTFException("THREE.GLTFLoader: animation interpolation \"" + interpolationName + "\" is not known.");
                }

                var outputArray = _getArrayFromAccessor(outputAccessor);
                var times = inputAccessor.attribute.array;
                if (times.Length == 0) throw new GLTFException("THREE.GLTFLoader: an animation sampler has no keys.");
                int perKey = (property == "quaternion" ? 4 : 3) * (interpolationName == "CUBICSPLINE" ? 3 : 1);
                if (outputArray.Length != times.Length * perKey) throw new GLTFException("THREE.GLTFLoader: an animation sampler's output does not match its input (" + outputArray.Length + " numbers for " + times.Length + " keys).");

                string name = targetName + "." + property;
                KeyframeTrack track;
                if (property == "quaternion") track = new QuaternionKeyframeTrack(name, times, outputArray, interpolation);
                else track = new VectorKeyframeTrack(name, times, outputArray, interpolation);

                // Override interpolation with custom factory method.
                if (interpolationName == "CUBICSPLINE")
                {
                    _createCubicSplineTrackInterpolant(track);
                }

                tracks.Add(track);

                return tracks;
            }

            static double[] _getArrayFromAccessor(Accessor accessor)
            {
                var outputArray = accessor.attribute.array;

                if (accessor.normalized && accessor.componentType != 5126)
                {
                    double scale = getNormalizedComponentScale(accessor.componentType);
                    var scaled = new double[accessor.raw.Length];

                    for (int j = 0, jl = accessor.raw.Length; j < jl; j++)
                    {
                        scaled[j] = (double)(float)(accessor.raw[j] * scale); // a Float32Array in three.js
                    }

                    outputArray = scaled;
                }

                return outputArray;
            }

            static void _createCubicSplineTrackInterpolant(KeyframeTrack track)
            {
                track.customInterpolantFactory = (t, result) =>
                {
                    // A CUBICSPLINE keyframe in glTF has three output values for each input value,
                    // representing inTangent, splineVertex, and outTangent. As a result, track.getValueSize()
                    // must be divided by three to get the interpolant's sampleSize argument.

                    if (t is QuaternionKeyframeTrack) return new GLTFCubicSplineQuaternionInterpolant(t.times, t.values, t.getValueSize() / 3, result);
                    return new GLTFCubicSplineInterpolant(t.times, t.values, t.getValueSize() / 3, result);
                };

                // Mark as CUBICSPLINE. `track.getInterpolation()` doesn't support custom interpolants.
                track.isInterpolantFactoryMethodGLTFCubicSpline = true;
            }

            // ------------------------------------------------------------ nodes
            Object3D createNodeMesh(int nodeIndex)
            {
                var nodeDef = json["nodes"][nodeIndex];

                if (!nodeDef["mesh"].isNumber) return null;

                int meshIndex = (int)nodeDef["mesh"].num;
                var mesh = loadMesh(meshIndex);

                // _getNodeRef( parser.meshCache, nodeDef.mesh, mesh ): a mesh used by several nodes is copied for each
                if (meshRefs[meshIndex] <= 1) return mesh;

                var instance = mesh.clone();

                instance.name += "_instance_" + (meshUses[meshIndex]++);

                return instance;
            }

            /// <summary>The node with its children and skin (getDependency( 'node', index )).</summary>
            Object3D loadNode(int nodeIndex)
            {
                Object3D cached;
                if (nodeDependency.TryGetValue(nodeIndex, out cached)) return cached;

                var nodeDef = json["nodes"][nodeIndex];
                if (!nodeDef.isObject) throw new GLTFException("THREE.GLTFLoader: node " + nodeIndex + " does not exist.");

                // (three.js would wait for ever on a hierarchy that loops)
                if (!nodesLoading.Add(nodeIndex)) throw new GLTFException("THREE.GLTFLoader: the node hierarchy loops at node " + nodeIndex + ".");

                var node = _loadNodeShallow(nodeIndex);

                var children = new List<Object3D>();
                foreach (var child in nodeDef["children"].items) children.Add(loadNode((int)child.num));

                var skeleton = nodeDef["skin"].isNumber ? loadSkin((int)nodeDef["skin"].num) : null;

                if (skeleton != null)
                {
                    // This full traverse should be fine because
                    // child glTF nodes have not been added to this node yet.
                    node.traverse((mesh) =>
                    {
                        if (!mesh.isSkinnedMesh) return;

                        ((SkinnedMesh)mesh).bind(skeleton, _identityMatrix);
                    });
                }

                for (int i = 0, il = children.Count; i < il; i++)
                {
                    node.add(children[i]);
                }

                nodesLoading.Remove(nodeIndex);
                nodeDependency[nodeIndex] = node;
                return node;
            }

            // ._loadNodeShallow() parses a single node.
            // skin and child nodes are created and added in .loadNode() (no '_' prefix).
            Object3D _loadNodeShallow(int nodeIndex)
            {
                // This method is called from .loadNode() and .loadSkin().
                // Cache a node to avoid duplication.

                Object3D cached;
                if (nodeCache.TryGetValue(nodeIndex, out cached)) return cached;

                var nodeDef = json["nodes"][nodeIndex];
                if (!nodeDef.isObject) throw new GLTFException("THREE.GLTFLoader: node " + nodeIndex + " does not exist.");

                // reserve node's name before its dependencies, so the root has the intended name.
                string nodeName = nodeNames[nodeIndex] ?? (hasName(nodeDef) ? createUniqueName(nodeDef["name"].str) : "");

                var objects = new List<Object3D>();

                var meshObject = createNodeMesh(nodeIndex);

                if (meshObject != null)
                {
                    objects.Add(meshObject);
                }

                // (cameras and lights would be further objects here)

                Object3D node;

                // .isBone isn't in glTF spec. See ._markDefs
                if (boneNodes.Contains(nodeIndex))
                {
                    node = new Bone();
                }
                else if (objects.Count > 1)
                {
                    node = new Group();
                }
                else if (objects.Count == 1)
                {
                    node = objects[0];
                }
                else
                {
                    node = new Object3D();
                }

                if (objects.Count == 0 || node != objects[0])
                {
                    for (int i = 0, il = objects.Count; i < il; i++)
                    {
                        node.add(objects[i]);
                    }
                }

                if (hasName(nodeDef))
                {
                    node.userData["name"] = nodeDef["name"].str;
                    node.name = nodeName;
                }

                assignExtrasToUserData(node.userData, nodeDef);

                if (nodeDef["matrix"].isArray)
                {
                    var m = nodeDef["matrix"];
                    if (m.Count != 16) throw new GLTFException("THREE.GLTFLoader: node " + nodeIndex + " has a matrix that is not 4 x 4.");
                    var e = new double[16];
                    for (int i = 0; i < 16; i++) e[i] = m[i].num;
                    var matrix = new Matrix4();
                    matrix.fromArray(e);
                    node.applyMatrix4(matrix);
                }
                else
                {
                    if (nodeDef["translation"].isArray)
                    {
                        var t = nodeDef["translation"];
                        node.position.set(t[0].num, t[1].num, t[2].num);
                    }

                    if (nodeDef["rotation"].isArray)
                    {
                        var r = nodeDef["rotation"];
                        node.quaternion.set(r[0].num, r[1].num, r[2].num, r[3].num);
                    }

                    if (nodeDef["scale"].isArray)
                    {
                        var s = nodeDef["scale"];
                        node.scale.set(s[0].num, s[1].num, s[2].num);
                    }
                }

                nodeCache[nodeIndex] = node;
                return node;
            }

            // ------------------------------------------------------------ scenes
            Group loadScene(int sceneIndex)
            {
                var sceneDef = json["scenes"][sceneIndex];

                // Loader returns Group, not Scene.
                // See: https://github.com/mrdoob/three.js/issues/18342#issuecomment-578981172
                var scene = new Group();
                if (hasName(sceneDef)) scene.name = sceneNames[sceneIndex];

                assignExtrasToUserData(scene.userData, sceneDef);

                foreach (var id in sceneDef["nodes"].items)
                {
                    scene.add(loadNode((int)id.num));
                }

                return scene;
            }
        }
    }
}
