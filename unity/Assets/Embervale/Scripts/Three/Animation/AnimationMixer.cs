// three.js AnimationMixer, PropertyMixer and PropertyBinding in C# (src/animation/*.js), ported line by line.
// The mixer plays clips on a root object: mixer.clipAction(clip).play(); mixer.update(dt) once per frame.
// Pure C#: nothing from UnityEngine in this file.
//
// Track names are "nodeName.property". The node is looked up by name like three.js does: the root itself, then
// (if the root is a SkinnedMesh) its skeleton's bones, then a depth-first search of the children.
// Properties that can be animated here: position, quaternion, scale (what glTF clips and the game use).
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using SM = System.Math;

public static partial class THREE
{
    // ---------------------------------------------------------------- PropertyBinding
    public class ParsedTrackName
    {
        public string nodeName, objectName, objectIndex, propertyName, propertyIndex;
    }

    /// <summary>A reference to a real property in the scene graph, used internally by the mixer.</summary>
    public class PropertyBinding
    {
        // Characters [].:/ are reserved for track binding syntax.
        const string _RESERVED_CHARS_RE = "\\[\\]\\.:\\/";
        // Attempts to allow node names from any language. ES5's `\w` regexp matches
        // only latin characters, and the unicode \p{L} is not yet supported. So
        // instead, we exclude reserved characters and match everything else.
        const string _wordChar = "[^" + _RESERVED_CHARS_RE + "]";
        const string _wordCharOrDot = "[^\\[\\]:\\/]";
        // Parent directories, delimited by '/' or ':'. Currently unused, but must
        // be matched to parse the rest of the track name.
        const string _directoryRe = "((?:" + _wordChar + "+[\\/:])*)";
        // Target node. May contain word characters (a-zA-Z0-9_) and '.' or '-'.
        const string _nodeRe = "(" + _wordCharOrDot + "+)?";
        // Object on target node, and accessor. May not contain reserved
        // characters. Accessor may contain any character except closing bracket.
        const string _objectRe = "(?:\\.(" + _wordChar + "+)(?:\\[(.+)\\])?)?";
        // Property and accessor. May not contain reserved characters. Accessor may
        // contain any non-bracket characters.
        const string _propertyRe = "\\.(" + _wordChar + "+)(?:\\[(.+)\\])?";
        static readonly Regex _trackRe = new Regex("^" + _directoryRe + _nodeRe + _objectRe + _propertyRe + "$", RegexOptions.CultureInvariant);
        static readonly string[] _supportedObjectNames = { "material", "materials", "bones", "map" };

        public string path;
        public ParsedTrackName parsedPath;
        public Object3D node;
        public Object3D rootNode;

        // 0 = not bound yet (binds on first use), 1 = unavailable, 2 = position, 3 = quaternion, 4 = scale
        int _state = 0;
        Object3D targetObject;

        public PropertyBinding(Object3D rootNode, string path, ParsedTrackName parsedPath = null)
        {
            this.path = path;
            this.parsedPath = parsedPath ?? parseTrackName(path);
            this.node = findNode(rootNode, this.parsedPath.nodeName);
            this.rootNode = rootNode;
        }

        public static PropertyBinding create(Object3D root, string path, ParsedTrackName parsedPath = null)
        {
            return new PropertyBinding(root, path, parsedPath);
        }

        /// <summary>The white space JavaScript's \s matches.</summary>
        static bool isJsSpace(char c)
        {
            int u = c;
            return u == 0x20 || (u >= 0x09 && u <= 0x0D) || u == 0xA0 || u == 0x1680 || (u >= 0x2000 && u <= 0x200A)
                || u == 0x2028 || u == 0x2029 || u == 0x202F || u == 0x205F || u == 0x3000 || u == 0xFEFF;
        }

        /// <summary>
        /// Replaces spaces with underscores and removes unsupported characters from
        /// node names, to ensure compatibility with parseTrackName().
        /// </summary>
        public static string sanitizeNodeName(string name)
        {
            // name.replace( /\s/g, '_' ).replace( _reservedRe, '' )
            var sb = new StringBuilder(name.Length);
            foreach (char ch in name)
            {
                char c = isJsSpace(ch) ? '_' : ch;
                if (c == '[' || c == ']' || c == '.' || c == ':' || c == '/') continue;
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Parses the given track name (an object path to an animated property) and
        /// returns an object with information about the path. Matches strings in the following forms:
        /// nodeName.property, nodeName.property[accessor], nodeName.material.property[accessor],
        /// uuid.property[accessor], uuid.objectName[objectIndex].propertyName[propertyIndex],
        /// parentName/nodeName.property, parentName/parentName/nodeName.property[index],
        /// .bone[Armature.DEF_cog].position, scene:helium_balloon_model:helium_balloon_model.position
        /// </summary>
        public static ParsedTrackName parseTrackName(string trackName)
        {
            var matches = _trackRe.Match(trackName);

            if (!matches.Success)
            {
                throw new Exception("PropertyBinding: Cannot parse trackName: " + trackName);
            }

            var results = new ParsedTrackName
            {
                // directoryName: matches[ 1 ], // (tschw) currently unused
                nodeName = matches.Groups[2].Success ? matches.Groups[2].Value : null,
                objectName = matches.Groups[3].Success ? matches.Groups[3].Value : null,
                objectIndex = matches.Groups[4].Success ? matches.Groups[4].Value : null,
                propertyName = matches.Groups[5].Success ? matches.Groups[5].Value : null, // required
                propertyIndex = matches.Groups[6].Success ? matches.Groups[6].Value : null
            };

            int lastDot = results.nodeName != null ? results.nodeName.LastIndexOf('.') : -1;

            if (results.nodeName != null && lastDot != -1)
            {
                string objectName = results.nodeName.Substring(lastDot + 1);

                // Object names must be checked against an allowlist. Otherwise, there
                // is no way to parse 'foo.bar.baz': 'baz' must be a property, but
                // 'bar' could be the objectName, or part of a nodeName (which can
                // include '.' characters).
                if (Array.IndexOf(_supportedObjectNames, objectName) != -1)
                {
                    results.nodeName = results.nodeName.Substring(0, lastDot);
                    results.objectName = objectName;
                }
            }

            if (results.propertyName == null || results.propertyName.Length == 0)
            {
                throw new Exception("PropertyBinding: can not parse propertyName from trackName: " + trackName);
            }

            return results;
        }

        /// <summary>Searches for a node in the hierarchy of the given root object by the given node name. Null when not found.</summary>
        public static Object3D findNode(Object3D root, string nodeName)
        {
            if (nodeName == null || nodeName == "" || nodeName == "." || nodeName == root.name || nodeName == root.uuid)
            {
                return root;
            }

            // search into skeleton bones.
            var skinned = root as SkinnedMesh;
            if (skinned != null && skinned.skeleton != null)
            {
                var bone = skinned.skeleton.getBoneByName(nodeName);

                if (bone != null)
                {
                    return bone;
                }
            }

            // search into node subtree.
            if (root.children != null)
            {
                var subTreeNode = searchNodeSubtree(root.children, nodeName);

                if (subTreeNode != null)
                {
                    return subTreeNode;
                }
            }

            return null;
        }

        static Object3D searchNodeSubtree(List<Object3D> children, string nodeName)
        {
            for (int i = 0; i < children.Count; i++)
            {
                var childNode = children[i];

                if (childNode.name == nodeName || childNode.uuid == nodeName)
                {
                    return childNode;
                }

                var result = searchNodeSubtree(childNode.children, nodeName);

                if (result != null) return result;
            }

            return null;
        }

        /// <summary>Read the property into buffer[offset...] (binds on first use).</summary>
        public void getValue(double[] buffer, int offset)
        {
            if (_state == 0) bind();
            switch (_state)
            {
                // _getValue_toArray
                case 2: targetObject.position.toArray(buffer, offset); break;
                case 3: targetObject.quaternion.toArray(buffer, offset); break;
                case 4: targetObject.scale.toArray(buffer, offset); break;
            }
        }

        /// <summary>Write buffer[offset...] to the property (binds on first use).</summary>
        public void setValue(double[] buffer, int offset)
        {
            if (_state == 0) bind();
            switch (_state)
            {
                // _setValue_fromArray_setMatrixWorldNeedsUpdate
                case 2: targetObject.position.fromArray(buffer, offset); targetObject.matrixWorldNeedsUpdate = true; break;
                // (Quaternion.fromArray tells the Object3D, which keeps `rotation` in step, like three.js)
                case 3: targetObject.quaternion.fromArray(buffer, offset); targetObject.matrixWorldNeedsUpdate = true; break;
                case 4: targetObject.scale.fromArray(buffer, offset); targetObject.matrixWorldNeedsUpdate = true; break;
            }
        }

        /// <summary>Creates a getter / setter pair for the property tracked by this binding.</summary>
        public void bind()
        {
            var targetObject = node;
            var parsedPath = this.parsedPath;

            string objectName = parsedPath.objectName;
            string propertyName = parsedPath.propertyName;
            string propertyIndex = parsedPath.propertyIndex;

            if (targetObject == null)
            {
                targetObject = findNode(rootNode, parsedPath.nodeName);

                node = targetObject;
            }

            // set fail state so we can just 'return' on error
            _state = 1;

            // ensure there is a value node
            if (targetObject == null)
            {
                Embervale.JS.warn("THREE.PropertyBinding: No target node found for track: " + path + ".");
                return;
            }

            if (objectName != null && objectName.Length > 0)
            {
                string objectIndex = parsedPath.objectIndex;

                // special cases were we need to reach deeper into the hierarchy to get the face materials....
                switch (objectName)
                {
                    case "bones":
                        {
                            var skinned = targetObject as SkinnedMesh;
                            if (skinned == null || skinned.skeleton == null)
                            {
                                Embervale.JS.warn("THREE.PropertyBinding: Can not bind to bones as node does not have a skeleton. " + path);
                                return;
                            }

                            // potential future optimization: skip this if propertyIndex is already an integer
                            // and convert the integer string to a true integer.

                            var bones = skinned.skeleton.bones;
                            Object3D found = null;

                            // support resolving morphTarget names into indices.
                            for (int i = 0; i < bones.Count; i++)
                            {
                                if (bones[i].name == objectIndex)
                                {
                                    found = bones[i];
                                    break;
                                }
                            }

                            int n;
                            if (found == null && objectIndex != null && int.TryParse(objectIndex, out n) && n >= 0 && n < bones.Count) found = bones[n];

                            if (found == null)
                            {
                                Embervale.JS.warn("THREE.PropertyBinding: Trying to bind to objectIndex of objectName, but is undefined. " + path);
                                return;
                            }

                            targetObject = found;
                            break;
                        }

                    default:
                        // 'material', 'materials', 'map' and other sub-objects: not animated in this port
                        Embervale.JS.warn("THREE.PropertyBinding: Can not bind to objectName of node (not supported in the C# port): " + path);
                        return;
                }
            }

            // resolve property
            int state = propertyIndex != null ? 1 : propertyName == "position" ? 2 : propertyName == "quaternion" ? 3 : propertyName == "scale" ? 4 : 1;

            if (state == 1)
            {
                string nodeName = parsedPath.nodeName;

                Embervale.JS.warn("THREE.PropertyBinding: Trying to update property for track: " + nodeName +
                    "." + propertyName + " but it wasn't found (the C# port animates position, quaternion and scale).");
                return;
            }

            this.targetObject = targetObject;
            _state = state;
        }

        /// <summary>Unbinds the property.</summary>
        public void unbind()
        {
            node = null;

            // back to the prototype version of getValue / setValue
            // note: avoiding to mutate the shape of 'this' via 'delete'
            _state = 0;
        }
    }

    // ---------------------------------------------------------------- PropertyMixer
    /// <summary>
    /// Buffered scene graph property that allows weighted accumulation; used internally by the mixer.
    /// </summary>
    public class PropertyMixer
    {
        public PropertyBinding binding;
        public int valueSize;
        // buffer layout: [ incoming | accu0 | accu1 | orig | addAccu | (optional work) ]
        //
        // interpolators can use .buffer as their .result
        // the data then goes to 'incoming'
        //
        // 'accu0' and 'accu1' are used frame-interleaved for
        // the cumulative result and are compared to detect
        // changes
        //
        // 'orig' stores the original state of the property
        //
        // 'add' is used for additive cumulative results
        //
        // 'work' is optional and is only present for quaternion types. It is used
        // to store intermediate quaternion multiplication results
        public double[] buffer;
        bool _quaternion;
        int _workIndex;
        internal int _origIndex = 3, _addIndex = 4;

        public double cumulativeWeight = 0;
        public double cumulativeWeightAdditive = 0;
        public int useCount = 0;
        public int referenceCount = 0;
        internal int? _cacheIndex = null;

        public PropertyMixer(PropertyBinding binding, string typeName, int valueSize)
        {
            this.binding = binding;
            this.valueSize = valueSize;

            switch (typeName)
            {
                case "quaternion":
                    _quaternion = true;
                    buffer = new double[valueSize * 6];
                    _workIndex = 5;
                    break;

                case "string":
                case "bool":
                    throw new NotSupportedException("THREE.PropertyMixer: string and bool tracks are not supported in the C# port");

                default:
                    buffer = new double[valueSize * 5];
                    break;
            }
        }

        void _mixBufferRegion(double[] buffer, int dstOffset, int srcOffset, double t, int stride)
        {
            if (_quaternion) _slerp(buffer, dstOffset, srcOffset, t); else _lerp(buffer, dstOffset, srcOffset, t, stride);
        }
        void _mixBufferRegionAdditive(double[] buffer, int dstOffset, int srcOffset, double t, int stride)
        {
            if (_quaternion) _slerpAdditive(buffer, dstOffset, srcOffset, t, stride); else _lerpAdditive(buffer, dstOffset, srcOffset, t, stride);
        }
        void _setIdentity()
        {
            if (_quaternion) _setAdditiveIdentityQuaternion(); else _setAdditiveIdentityNumeric();
        }

        /// <summary>Accumulates data in the `incoming` region into `accu&lt;i&gt;`.</summary>
        public void accumulate(int accuIndex, double weight)
        {
            // note: happily accumulating nothing when weight = 0, the caller knows
            // the weight and shouldn't have made the call in the first place

            var buffer = this.buffer;
            int stride = valueSize,
                offset = accuIndex * stride + stride;

            double currentWeight = cumulativeWeight;

            if (currentWeight == 0)
            {
                // accuN := incoming * weight

                for (int i = 0; i != stride; ++i)
                {
                    buffer[offset + i] = buffer[i];
                }

                currentWeight = weight;
            }
            else
            {
                // accuN := accuN + incoming * weight

                currentWeight += weight;
                double mix = weight / currentWeight;
                _mixBufferRegion(buffer, offset, 0, mix, stride);
            }

            cumulativeWeight = currentWeight;
        }

        /// <summary>Accumulates data in the `incoming` region into `add`.</summary>
        public void accumulateAdditive(double weight)
        {
            var buffer = this.buffer;
            int stride = valueSize,
                offset = stride * _addIndex;

            if (cumulativeWeightAdditive == 0)
            {
                // add = identity

                _setIdentity();
            }

            // add := add + incoming * weight

            _mixBufferRegionAdditive(buffer, offset, 0, weight, stride);
            cumulativeWeightAdditive += weight;
        }

        /// <summary>Applies the state of `accu&lt;i&gt;` to the binding when accus differ.</summary>
        public void apply(int accuIndex)
        {
            int stride = valueSize;
            var buffer = this.buffer;
            int offset = accuIndex * stride + stride;

            double weight = cumulativeWeight,
                weightAdditive = cumulativeWeightAdditive;

            var binding = this.binding;

            cumulativeWeight = 0;
            cumulativeWeightAdditive = 0;

            if (weight < 1)
            {
                // accuN := accuN + original * ( 1 - cumulativeWeight )

                int originalValueOffset = stride * _origIndex;

                _mixBufferRegion(buffer, offset, originalValueOffset, 1 - weight, stride);
            }

            if (weightAdditive > 0)
            {
                // accuN := accuN + additive accuN

                _mixBufferRegionAdditive(buffer, offset, _addIndex * stride, 1, stride);
            }

            for (int i = stride, e = stride + stride; i != e; ++i)
            {
                if (buffer[i] != buffer[i + stride])
                {
                    // value has changed -> update scene graph

                    binding.setValue(buffer, offset);
                    break;
                }
            }
        }

        /// <summary>Remembers the state of the bound property and copy it to both accus.</summary>
        public void saveOriginalState()
        {
            var binding = this.binding;

            var buffer = this.buffer;
            int stride = valueSize,

                originalValueOffset = stride * _origIndex;

            binding.getValue(buffer, originalValueOffset);

            // accu[0..1] := orig -- initially detect changes against the original
            for (int i = stride, e = originalValueOffset; i != e; ++i)
            {
                buffer[i] = buffer[originalValueOffset + (i % stride)];
            }

            // Add to identity for additive
            _setIdentity();

            cumulativeWeight = 0;
            cumulativeWeightAdditive = 0;
        }

        /// <summary>Applies the state previously taken via saveOriginalState() to the binding.</summary>
        public void restoreOriginalState()
        {
            int originalValueOffset = valueSize * 3;
            binding.setValue(buffer, originalValueOffset);
        }

        // internals

        void _setAdditiveIdentityNumeric()
        {
            int startIndex = _addIndex * valueSize;
            int endIndex = startIndex + valueSize;

            for (int i = startIndex; i < endIndex; i++)
            {
                buffer[i] = 0;
            }
        }

        void _setAdditiveIdentityQuaternion()
        {
            _setAdditiveIdentityNumeric();
            buffer[_addIndex * valueSize + 3] = 1;
        }

        // mix functions

        void _slerp(double[] buffer, int dstOffset, int srcOffset, double t)
        {
            Quaternion.slerpFlat(buffer, dstOffset, buffer, dstOffset, buffer, srcOffset, t);
        }

        void _slerpAdditive(double[] buffer, int dstOffset, int srcOffset, double t, int stride)
        {
            int workOffset = _workIndex * stride;

            // Store result in intermediate buffer offset
            multiplyQuaternionsFlat(buffer, workOffset, buffer, dstOffset, buffer, srcOffset);

            // Slerp to the intermediate result
            Quaternion.slerpFlat(buffer, dstOffset, buffer, dstOffset, buffer, workOffset, t);
        }

        /// <summary>three.js Quaternion.multiplyQuaternionsFlat</summary>
        static void multiplyQuaternionsFlat(double[] dst, int dstOffset, double[] src0, int srcOffset0, double[] src1, int srcOffset1)
        {
            double x0 = src0[srcOffset0], y0 = src0[srcOffset0 + 1], z0 = src0[srcOffset0 + 2], w0 = src0[srcOffset0 + 3];
            double x1 = src1[srcOffset1], y1 = src1[srcOffset1 + 1], z1 = src1[srcOffset1 + 2], w1 = src1[srcOffset1 + 3];

            dst[dstOffset] = x0 * w1 + w0 * x1 + y0 * z1 - z0 * y1;
            dst[dstOffset + 1] = y0 * w1 + w0 * y1 + z0 * x1 - x0 * z1;
            dst[dstOffset + 2] = z0 * w1 + w0 * z1 + x0 * y1 - y0 * x1;
            dst[dstOffset + 3] = w0 * w1 - x0 * x1 - y0 * y1 - z0 * z1;
        }

        void _lerp(double[] buffer, int dstOffset, int srcOffset, double t, int stride)
        {
            double s = 1 - t;

            for (int i = 0; i != stride; ++i)
            {
                int j = dstOffset + i;

                buffer[j] = buffer[j] * s + buffer[srcOffset + i] * t;
            }
        }

        void _lerpAdditive(double[] buffer, int dstOffset, int srcOffset, double t, int stride)
        {
            for (int i = 0; i != stride; ++i)
            {
                int j = dstOffset + i;

                buffer[j] = buffer[j] + buffer[srcOffset + i] * t;
            }
        }
    }

    // ---------------------------------------------------------------- AnimationMixer
    /// <summary>What mixer.addEventListener("finished" | "loop", ...) listeners receive.</summary>
    public class AnimationMixerEvent
    {
        public string type;
        public AnimationAction action;
        /// <summary>"finished": 1 when the clip ran forwards, -1 backwards.</summary>
        public double direction;
        /// <summary>"loop": how many loops were completed in this update (signed).</summary>
        public double loopDelta;
        public AnimationMixer target;
    }

    /// <summary>
    /// A player for animations on a particular object in the scene. When multiple objects in the scene are
    /// animated independently, one AnimationMixer may be used for each object.
    /// </summary>
    public class AnimationMixer
    {
        internal Object3D _root;
        int _accuIndex = 0;

        /// <summary>The global mixer time (in seconds; starting with 0 on the mixer's creation).</summary>
        public double time = 0;

        /// <summary>A scaling factor for the global time. 0 pauses the mixer.</summary>
        public double timeScale = 1.0;

        class ActionsForClip
        {
            public List<AnimationAction> knownActions = new List<AnimationAction>();
            public Dictionary<string, AnimationAction> actionByRoot = new Dictionary<string, AnimationAction>();
        }

        // Memory manager
        List<AnimationAction> _actions; // 'nActiveActions' followed by inactive ones
        int _nActiveActions;
        Dictionary<string, ActionsForClip> _actionsByClip;
        // inside:
        // {
        // 	knownActions: Array< AnimationAction > - used as prototypes
        // 	actionByRoot: AnimationAction - lookup
        // }

        List<PropertyMixer> _bindings; // 'nActiveBindings' followed by inactive ones
        int _nActiveBindings;
        Dictionary<string, Dictionary<string, PropertyMixer>> _bindingsByRootAndName; // inside: Map< name, PropertyMixer >

        List<Interpolant> _controlInterpolants; // same game as above
        int _nActiveControlInterpolants;
        // (three.js keeps __cacheIndex on the interpolant itself)
        Dictionary<Interpolant, int> _controlInterpolantIndex;

        /// <summary>The shared result buffer of the weight / time-scale interpolants (a Float32Array( 1 ) in three.js).</summary>
        static readonly double[] _controlInterpolantsResultBuffer = new double[1];

        /// <summary>Constructs a new animation mixer.</summary>
        /// <param name="root">The object whose animations shall be played by this mixer.</param>
        public AnimationMixer(Object3D root)
        {
            _root = root;
            _initMemoryManager();
        }

        // ---- EventDispatcher ----
        Dictionary<string, List<Action<AnimationMixerEvent>>> _listeners;
        /// <summary>Listen for "finished" (a LoopOnce / last repetition ended) or "loop" (a loop was completed).</summary>
        public void addEventListener(string type, Action<AnimationMixerEvent> listener)
        {
            if (_listeners == null) _listeners = new Dictionary<string, List<Action<AnimationMixerEvent>>>();
            List<Action<AnimationMixerEvent>> l;
            if (!_listeners.TryGetValue(type, out l)) { l = new List<Action<AnimationMixerEvent>>(); _listeners[type] = l; }
            if (l.IndexOf(listener) == -1) l.Add(listener);
        }
        public bool hasEventListener(string type, Action<AnimationMixerEvent> listener)
        {
            List<Action<AnimationMixerEvent>> l;
            return _listeners != null && _listeners.TryGetValue(type, out l) && l.IndexOf(listener) != -1;
        }
        public void removeEventListener(string type, Action<AnimationMixerEvent> listener)
        {
            List<Action<AnimationMixerEvent>> l;
            if (_listeners != null && _listeners.TryGetValue(type, out l)) l.Remove(listener);
        }
        public void dispatchEvent(AnimationMixerEvent ev)
        {
            List<Action<AnimationMixerEvent>> l;
            if (_listeners == null || !_listeners.TryGetValue(ev.type, out l)) return;
            ev.target = this;
            // Make a copy, in case listeners are removed while iterating.
            var array = l.ToArray();
            for (int i = 0; i < array.Length; i++) array[i](ev);
        }

        internal void _bindAction(AnimationAction action, AnimationAction prototypeAction)
        {
            var root = action._localRoot ?? _root;
            var tracks = action._clip.tracks;
            int nTracks = tracks.Count;
            var bindings = action._propertyBindings;
            var interpolants = action._interpolants;
            string rootUuid = root.uuid;
            var bindingsByRoot = _bindingsByRootAndName;

            Dictionary<string, PropertyMixer> bindingsByName;

            if (!bindingsByRoot.TryGetValue(rootUuid, out bindingsByName))
            {
                bindingsByName = new Dictionary<string, PropertyMixer>();
                bindingsByRoot[rootUuid] = bindingsByName;
            }

            for (int i = 0; i != nTracks; ++i)
            {
                var track = tracks[i];
                string trackName = track.name;

                PropertyMixer binding;

                if (bindingsByName.TryGetValue(trackName, out binding))
                {
                    ++binding.referenceCount;
                    bindings[i] = binding;
                }
                else
                {
                    binding = bindings[i];

                    if (binding != null)
                    {
                        // existing binding, make sure the cache knows

                        if (binding._cacheIndex == null)
                        {
                            ++binding.referenceCount;
                            _addInactiveBinding(binding, rootUuid, trackName);
                        }

                        continue;
                    }

                    var path = prototypeAction != null ? prototypeAction._propertyBindings[i].binding.parsedPath : null;

                    binding = new PropertyMixer(
                        PropertyBinding.create(root, trackName, path),
                        track.ValueTypeName, track.getValueSize());

                    ++binding.referenceCount;
                    _addInactiveBinding(binding, rootUuid, trackName);

                    bindings[i] = binding;
                }

                interpolants[i].resultBuffer = binding.buffer;
            }
        }

        internal void _activateAction(AnimationAction action)
        {
            if (!_isActiveAction(action))
            {
                if (action._cacheIndex == null)
                {
                    // this action has been forgotten by the cache, but the user
                    // appears to be still using it -> rebind

                    string rootUuid = (action._localRoot ?? _root).uuid,
                        clipUuid = action._clip.uuid;
                    ActionsForClip actionsForClip;
                    _actionsByClip.TryGetValue(clipUuid, out actionsForClip);

                    _bindAction(action, actionsForClip != null ? actionsForClip.knownActions[0] : null);

                    _addInactiveAction(action, clipUuid, rootUuid);
                }

                var bindings = action._propertyBindings;

                // increment reference counts / sort out state
                for (int i = 0, n = bindings.Length; i != n; ++i)
                {
                    var binding = bindings[i];

                    if (binding.useCount++ == 0)
                    {
                        _lendBinding(binding);
                        binding.saveOriginalState();
                    }
                }

                _lendAction(action);
            }
        }

        internal void _deactivateAction(AnimationAction action)
        {
            if (_isActiveAction(action))
            {
                var bindings = action._propertyBindings;

                // decrement reference counts / sort out state
                for (int i = 0, n = bindings.Length; i != n; ++i)
                {
                    var binding = bindings[i];

                    if (--binding.useCount == 0)
                    {
                        binding.restoreOriginalState();
                        _takeBackBinding(binding);
                    }
                }

                _takeBackAction(action);
            }
        }

        // Memory manager

        void _initMemoryManager()
        {
            _actions = new List<AnimationAction>(); // 'nActiveActions' followed by inactive ones
            _nActiveActions = 0;

            _actionsByClip = new Dictionary<string, ActionsForClip>();

            _bindings = new List<PropertyMixer>(); // 'nActiveBindings' followed by inactive ones
            _nActiveBindings = 0;

            _bindingsByRootAndName = new Dictionary<string, Dictionary<string, PropertyMixer>>(); // inside: Map< name, PropertyMixer >

            _controlInterpolants = new List<Interpolant>(); // same game as above
            _nActiveControlInterpolants = 0;
            _controlInterpolantIndex = new Dictionary<Interpolant, int>();
        }

        // Memory management for AnimationAction objects

        internal bool _isActiveAction(AnimationAction action)
        {
            int? index = action._cacheIndex;
            return index != null && index < _nActiveActions;
        }

        void _addInactiveAction(AnimationAction action, string clipUuid, string rootUuid)
        {
            var actions = _actions;
            var actionsByClip = _actionsByClip;

            ActionsForClip actionsForClip;

            if (!actionsByClip.TryGetValue(clipUuid, out actionsForClip))
            {
                actionsForClip = new ActionsForClip();
                actionsForClip.knownActions.Add(action);

                action._byClipCacheIndex = 0;

                actionsByClip[clipUuid] = actionsForClip;
            }
            else
            {
                var knownActions = actionsForClip.knownActions;

                action._byClipCacheIndex = knownActions.Count;
                knownActions.Add(action);
            }

            action._cacheIndex = actions.Count;
            actions.Add(action);

            actionsForClip.actionByRoot[rootUuid] = action;
        }

        void _removeInactiveAction(AnimationAction action)
        {
            var actions = _actions;
            var lastInactiveAction = actions[actions.Count - 1];
            int cacheIndex = action._cacheIndex.Value;

            lastInactiveAction._cacheIndex = cacheIndex;
            actions[cacheIndex] = lastInactiveAction;
            actions.RemoveAt(actions.Count - 1);

            action._cacheIndex = null;

            string clipUuid = action._clip.uuid;
            var actionsByClip = _actionsByClip;
            var actionsForClip = actionsByClip[clipUuid];
            var knownActionsForClip = actionsForClip.knownActions;

            var lastKnownAction = knownActionsForClip[knownActionsForClip.Count - 1];

            int byClipCacheIndex = action._byClipCacheIndex.Value;

            lastKnownAction._byClipCacheIndex = byClipCacheIndex;
            knownActionsForClip[byClipCacheIndex] = lastKnownAction;
            knownActionsForClip.RemoveAt(knownActionsForClip.Count - 1);

            action._byClipCacheIndex = null;

            var actionByRoot = actionsForClip.actionByRoot;
            string rootUuid = (action._localRoot ?? _root).uuid;

            actionByRoot.Remove(rootUuid);

            if (knownActionsForClip.Count == 0)
            {
                actionsByClip.Remove(clipUuid);
            }

            _removeInactiveBindingsForAction(action);
        }

        void _removeInactiveBindingsForAction(AnimationAction action)
        {
            var bindings = action._propertyBindings;

            for (int i = 0, n = bindings.Length; i != n; ++i)
            {
                var binding = bindings[i];

                if (--binding.referenceCount == 0)
                {
                    _removeInactiveBinding(binding);
                }
            }
        }

        void _lendAction(AnimationAction action)
        {
            // [ active actions |  inactive actions  ]
            // [  active actions >| inactive actions ]
            //                 s        a
            //                  <-swap->
            //                 a        s

            var actions = _actions;
            int prevIndex = action._cacheIndex.Value,

                lastActiveIndex = _nActiveActions++;

            var firstInactiveAction = actions[lastActiveIndex];

            action._cacheIndex = lastActiveIndex;
            actions[lastActiveIndex] = action;

            firstInactiveAction._cacheIndex = prevIndex;
            actions[prevIndex] = firstInactiveAction;
        }

        void _takeBackAction(AnimationAction action)
        {
            // [  active actions  | inactive actions ]
            // [ active actions |< inactive actions  ]
            //        a        s
            //         <-swap->
            //        s        a

            var actions = _actions;
            int prevIndex = action._cacheIndex.Value,

                firstInactiveIndex = --_nActiveActions;

            var lastActiveAction = actions[firstInactiveIndex];

            action._cacheIndex = firstInactiveIndex;
            actions[firstInactiveIndex] = action;

            lastActiveAction._cacheIndex = prevIndex;
            actions[prevIndex] = lastActiveAction;
        }

        // Memory management for PropertyMixer objects

        void _addInactiveBinding(PropertyMixer binding, string rootUuid, string trackName)
        {
            var bindingsByRoot = _bindingsByRootAndName;
            var bindings = _bindings;

            Dictionary<string, PropertyMixer> bindingByName;

            if (!bindingsByRoot.TryGetValue(rootUuid, out bindingByName))
            {
                bindingByName = new Dictionary<string, PropertyMixer>();
                bindingsByRoot[rootUuid] = bindingByName;
            }

            bindingByName[trackName] = binding;

            binding._cacheIndex = bindings.Count;
            bindings.Add(binding);
        }

        void _removeInactiveBinding(PropertyMixer binding)
        {
            var bindings = _bindings;
            var propBinding = binding.binding;
            string rootUuid = propBinding.rootNode.uuid,
                trackName = propBinding.path;
            var bindingsByRoot = _bindingsByRootAndName;
            var bindingByName = bindingsByRoot[rootUuid];

            var lastInactiveBinding = bindings[bindings.Count - 1];
            int cacheIndex = binding._cacheIndex.Value;

            lastInactiveBinding._cacheIndex = cacheIndex;
            bindings[cacheIndex] = lastInactiveBinding;
            bindings.RemoveAt(bindings.Count - 1);

            bindingByName.Remove(trackName);

            if (bindingByName.Count == 0)
            {
                bindingsByRoot.Remove(rootUuid);
            }
        }

        void _lendBinding(PropertyMixer binding)
        {
            var bindings = _bindings;
            int prevIndex = binding._cacheIndex.Value,

                lastActiveIndex = _nActiveBindings++;

            var firstInactiveBinding = bindings[lastActiveIndex];

            binding._cacheIndex = lastActiveIndex;
            bindings[lastActiveIndex] = binding;

            firstInactiveBinding._cacheIndex = prevIndex;
            bindings[prevIndex] = firstInactiveBinding;
        }

        void _takeBackBinding(PropertyMixer binding)
        {
            var bindings = _bindings;
            int prevIndex = binding._cacheIndex.Value,

                firstInactiveIndex = --_nActiveBindings;

            var lastActiveBinding = bindings[firstInactiveIndex];

            binding._cacheIndex = firstInactiveIndex;
            bindings[firstInactiveIndex] = binding;

            lastActiveBinding._cacheIndex = prevIndex;
            bindings[prevIndex] = lastActiveBinding;
        }

        // Memory management of Interpolants for weight and time scale

        internal Interpolant _lendControlInterpolant()
        {
            var interpolants = _controlInterpolants;
            int lastActiveIndex = _nActiveControlInterpolants++;

            Interpolant interpolant = lastActiveIndex < interpolants.Count ? interpolants[lastActiveIndex] : null;

            if (interpolant == null)
            {
                // new LinearInterpolant( new Float32Array( 2 ), new Float32Array( 2 ), 1, _controlInterpolantsResultBuffer )
                interpolant = new LinearInterpolant(new double[2], new double[2], 1, _controlInterpolantsResultBuffer);
                interpolant.float32Result = true;

                _controlInterpolantIndex[interpolant] = lastActiveIndex;
                interpolants.Add(interpolant);
            }

            return interpolant;
        }

        internal void _takeBackControlInterpolant(Interpolant interpolant)
        {
            var interpolants = _controlInterpolants;
            int prevIndex = _controlInterpolantIndex[interpolant],

                firstInactiveIndex = --_nActiveControlInterpolants;

            var lastActiveInterpolant = interpolants[firstInactiveIndex];

            _controlInterpolantIndex[interpolant] = firstInactiveIndex;
            interpolants[firstInactiveIndex] = interpolant;

            _controlInterpolantIndex[lastActiveInterpolant] = prevIndex;
            interpolants[prevIndex] = lastActiveInterpolant;
        }

        /// <summary>
        /// Returns an instance of AnimationAction for the passed clip. If an action fitting the clip and root
        /// parameters doesn't yet exist, it will be created by this method. Calling this method several times
        /// with the same clip and root parameters always returns the same action.
        /// </summary>
        public AnimationAction clipAction(AnimationClip clip, Object3D optionalRoot = null, int? blendMode = null)
        {
            var root = optionalRoot ?? _root;
            string rootUuid = root.uuid;

            var clipObject = clip;

            if (clipObject == null) return null;

            string clipUuid = clipObject.uuid;

            ActionsForClip actionsForClip;
            _actionsByClip.TryGetValue(clipUuid, out actionsForClip);
            AnimationAction prototypeAction = null;

            if (blendMode == null)
            {
                blendMode = clipObject.blendMode;
            }

            if (actionsForClip != null)
            {
                AnimationAction existingAction;

                if (actionsForClip.actionByRoot.TryGetValue(rootUuid, out existingAction) && existingAction.blendMode == blendMode)
                {
                    return existingAction;
                }

                // we know the clip, so we don't have to parse all
                // the bindings again but can just copy
                prototypeAction = actionsForClip.knownActions[0];
            }

            // allocate all resources required to run it
            var newAction = new AnimationAction(this, clipObject, optionalRoot, blendMode);

            _bindAction(newAction, prototypeAction);

            // and make the action known to the memory manager
            _addInactiveAction(newAction, clipUuid, rootUuid);

            return newAction;
        }

        /// <summary>Returns an existing animation action for the passed clip, or null.</summary>
        public AnimationAction existingAction(AnimationClip clip, Object3D optionalRoot = null)
        {
            var root = optionalRoot ?? _root;
            string rootUuid = root.uuid;

            if (clip == null) return null;
            string clipUuid = clip.uuid;

            ActionsForClip actionsForClip;

            if (_actionsByClip.TryGetValue(clipUuid, out actionsForClip))
            {
                AnimationAction a;
                return actionsForClip.actionByRoot.TryGetValue(rootUuid, out a) ? a : null;
            }

            return null;
        }

        /// <summary>Deactivates all previously scheduled actions on this mixer.</summary>
        public AnimationMixer stopAllAction()
        {
            var actions = _actions;
            int nActions = _nActiveActions;

            for (int i = nActions - 1; i >= 0; --i)
            {
                actions[i].stop();
            }

            return this;
        }

        /// <summary>Advances the global mixer time and updates the animation. Usually done once per frame.</summary>
        public AnimationMixer update(double deltaTime)
        {
            deltaTime *= timeScale;

            var actions = _actions;
            int nActions = _nActiveActions;

            double time = this.time += deltaTime,
                timeDirection = Embervale.Math.sign(deltaTime);

            int accuIndex = _accuIndex ^= 1;

            // run active actions

            for (int i = 0; i != nActions; ++i)
            {
                var action = actions[i];

                action._update(time, deltaTime, timeDirection, accuIndex);
            }

            // update scene graph

            var bindings = _bindings;
            int nBindings = _nActiveBindings;

            for (int i = 0; i != nBindings; ++i)
            {
                bindings[i].apply(accuIndex);
            }

            return this;
        }

        /// <summary>Sets the global mixer to a specific time and updates the animation accordingly.</summary>
        public AnimationMixer setTime(double time)
        {
            this.time = 0; // Zero out time attribute for AnimationMixer object;
            for (int i = 0; i < _actions.Count; i++)
            {
                _actions[i].time = 0; // Zero out time attribute for all associated AnimationAction objects.
            }

            return update(time); // Update used to set exact time. Returns "this" AnimationMixer object.
        }

        /// <summary>Returns this mixer's root object.</summary>
        public Object3D getRoot()
        {
            return _root;
        }

        /// <summary>Deallocates all memory resources for a clip. Before using this method make sure to call stop() on all related actions.</summary>
        public void uncacheClip(AnimationClip clip)
        {
            var actions = _actions;
            string clipUuid = clip.uuid;
            var actionsByClip = _actionsByClip;
            ActionsForClip actionsForClip;

            if (actionsByClip.TryGetValue(clipUuid, out actionsForClip))
            {
                // note: just calling _removeInactiveAction would mess up the
                // iteration state and also require updating the state we can
                // just throw away

                var actionsToRemove = actionsForClip.knownActions;

                for (int i = 0, n = actionsToRemove.Count; i != n; ++i)
                {
                    var action = actionsToRemove[i];

                    _deactivateAction(action);

                    int cacheIndex = action._cacheIndex.Value;
                    var lastInactiveAction = actions[actions.Count - 1];

                    action._cacheIndex = null;
                    action._byClipCacheIndex = null;

                    lastInactiveAction._cacheIndex = cacheIndex;
                    actions[cacheIndex] = lastInactiveAction;
                    actions.RemoveAt(actions.Count - 1);

                    _removeInactiveBindingsForAction(action);
                }

                actionsByClip.Remove(clipUuid);
            }
        }

        /// <summary>Deallocates all memory resources for a root object. Before using this method make sure to call stop() on all related actions.</summary>
        public void uncacheRoot(Object3D root)
        {
            string rootUuid = root.uuid;
            var actionsByClip = _actionsByClip;

            foreach (string clipUuid in new List<string>(actionsByClip.Keys))
            {
                ActionsForClip forClip;
                if (!actionsByClip.TryGetValue(clipUuid, out forClip)) continue;
                AnimationAction action;

                if (forClip.actionByRoot.TryGetValue(rootUuid, out action))
                {
                    _deactivateAction(action);
                    _removeInactiveAction(action);
                }
            }

            var bindingsByRoot = _bindingsByRootAndName;
            Dictionary<string, PropertyMixer> bindingByName;

            if (bindingsByRoot.TryGetValue(rootUuid, out bindingByName))
            {
                foreach (string trackName in new List<string>(bindingByName.Keys))
                {
                    PropertyMixer binding;
                    if (!bindingByName.TryGetValue(trackName, out binding)) continue;
                    binding.restoreOriginalState();
                    _removeInactiveBinding(binding);
                }
            }
        }

        /// <summary>Deallocates all memory resources for an action. Before using this method make sure to call stop() to deactivate the action.</summary>
        public void uncacheAction(AnimationClip clip, Object3D optionalRoot = null)
        {
            var action = existingAction(clip, optionalRoot);

            if (action != null)
            {
                _deactivateAction(action);
                _removeInactiveAction(action);
            }
        }
    }
}
