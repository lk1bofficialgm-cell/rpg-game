using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Embervale
{
    /// <summary>Loads the FBX models in Resources/Models, sizes them, turns them to face +Z and fixes their materials.</summary>
    public static class ModelLib
    {
        static readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cache.Clear(); }

        public static GameObject Prefab(string path)
        {
            if (cache.TryGetValue(path, out var p)) return p;
            p = Resources.Load<GameObject>("Models/" + path);
            if (p == null) Debug.LogWarning("Embervale: model not found: Resources/Models/" + path);
            cache[path] = p;
            return p;
        }

        /// <summary>
        /// Put a model under <paramref name="parent"/>, its feet on the parent's origin, facing the parent's +Z.
        /// height &lt;= 0 keeps the model's own size (props are already in metres).
        /// </summary>
        public static GameObject Spawn(string path, Transform parent, float height, float smooth = 0.25f, float metal = 0f, bool ownMaterials = false)
        {
            var prefab = Prefab(path);
            GameObject inst;
            if (prefab == null)
            {
                inst = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Object.Destroy(inst.GetComponent<Collider>());
                inst.name = path + " (missing)";
                inst.transform.SetParent(parent, false);
                inst.transform.localPosition = Vector3.up;
                inst.GetComponent<Renderer>().sharedMaterial = Gfx.Lit(new Color(0.6f, 0.2f, 0.6f));
                return inst;
            }
            inst = Object.Instantiate(prefab, parent, false);
            inst.name = prefab.name;
            inst.transform.localPosition = Vector3.zero;
            foreach (var c in inst.GetComponentsInChildren<Camera>(true)) Object.Destroy(c.gameObject);
            foreach (var l in inst.GetComponentsInChildren<Light>(true)) Object.Destroy(l.gameObject);

            FaceForward(inst.transform, parent);

            if (height > 0f)
            {
                var b = Bounds(inst);
                if (b.size.y > 0.001f)
                {
                    float k = height / b.size.y;
                    inst.transform.localScale = inst.transform.localScale * k;
                }
            }
            // feet on the ground
            var b2 = Bounds(inst);
            float drop = parent.position.y - b2.min.y;
            inst.transform.position += Vector3.up * drop;

            Gfx.FixMaterials(inst, smooth, metal, ownMaterials);
            foreach (var smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = true;
            return inst;
        }

        public static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        /// <summary>
        /// The rigs carry bones that say which way is front: "headfront" sits in front of "Head" on the monsters,
        /// "tabard" in front of "tabardB" on the knight. Turn the model so that front is the parent's +Z.
        /// </summary>
        static void FaceForward(Transform model, Transform parent)
        {
            Transform a = FindDeep(model, "headfront"), b = FindDeep(model, "Head");
            if (a == null || b == null) { a = FindDeep(model, "tabard"); b = FindDeep(model, "tabardB"); }
            if (a == null || b == null) return;
            Vector3 f = parent.InverseTransformPoint(a.position) - parent.InverseTransformPoint(b.position);
            f.y = 0f;
            if (f.sqrMagnitude < 1e-6f) return;
            float yaw = Vector3.SignedAngle(f, Vector3.forward, Vector3.up);
            model.localRotation = Quaternion.Euler(0f, yaw, 0f) * model.localRotation;
        }

        public static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = FindDeep(t.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }
    }

    /// <summary>
    /// Plays the clips on a model. The import step makes them Legacy clips (an Animation component);
    /// if they came in as Generic instead, it plays them through a small Playables mixer. Clips are named by
    /// their short name ("Idle", "Run", ...), whatever prefix the FBX gave them.
    /// </summary>
    public class AnimDriver
    {
        readonly Animation legacy;
        readonly Dictionary<string, string> legacyNames = new Dictionary<string, string>();

        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        readonly Dictionary<string, int> slot = new Dictionary<string, int>();
        readonly List<AnimationClipPlayable> playables = new List<AnimationClipPlayable>();
        readonly List<AnimationClip> clips = new List<AnimationClip>();
        float[] weight, target;
        bool[] loops;
        float fadeSpeed = 8f;

        public string Current { get; private set; } = "";

        static string Short(string n)
        {
            int i = n.LastIndexOf('|');
            return i >= 0 ? n.Substring(i + 1) : n;
        }

        public AnimDriver(GameObject model, string resourcePath)
        {
            legacy = model.GetComponentInChildren<Animation>();
            if (legacy != null && legacy.GetClipCount() > 0)
            {
                var states = new List<AnimationState>();
                foreach (AnimationState s in legacy) states.Add(s);
                foreach (var s in states)
                {
                    if (s.clip == null || !s.clip.legacy) continue;
                    string sn = Short(s.name);
                    if (!legacyNames.ContainsKey(sn)) legacyNames[sn] = s.name;
                }
                if (legacyNames.Count > 0)
                {
                    legacy.cullingType = AnimationCullingType.AlwaysAnimate;
                    legacy.playAutomatically = false;
                    legacy.Stop();
                    return;
                }
            }
            if (legacy != null) Object.Destroy(legacy);
            legacy = null;

            // Generic import: play through Playables
            var animator = model.GetComponentInChildren<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;
            foreach (var c in Resources.LoadAll<AnimationClip>("Models/" + resourcePath))
            {
                if (c.name.StartsWith("__preview__")) continue;
                string sn = Short(c.name);
                if (slot.ContainsKey(sn)) continue;
                slot[sn] = clips.Count;
                clips.Add(c);
            }
            if (clips.Count == 0) return;
            graph = PlayableGraph.Create(model.name + " anim");
            graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
            mixer = AnimationMixerPlayable.Create(graph, clips.Count);
            weight = new float[clips.Count]; target = new float[clips.Count]; loops = new bool[clips.Count];
            for (int i = 0; i < clips.Count; i++)
            {
                var cp = AnimationClipPlayable.Create(graph, clips[i]);
                cp.SetApplyFootIK(false);
                graph.Connect(cp, 0, mixer, i);
                mixer.SetInputWeight(i, 0f);
                playables.Add(cp);
            }
            var output = AnimationPlayableOutput.Create(graph, "out", animator);
            output.SetSourcePlayable(mixer);
            graph.Play();
        }

        public bool Has(string n) => legacy != null ? legacyNames.ContainsKey(n) : slot.ContainsKey(n);

        public float Length(string n)
        {
            if (legacy != null) return legacyNames.TryGetValue(n, out var ln) ? legacy[ln].length : 1f;
            return slot.TryGetValue(n, out var i) ? clips[i].length : 1f;
        }

        /// <summary>start (or keep) a clip. restart = jump to startTime even if it is already playing</summary>
        public void Play(string n, float fade = 0.15f, float speed = 1f, bool loop = true, bool restart = false, float startTime = 0f)
        {
            if (!Has(n)) return;
            bool same = Current == n;
            Current = n;
            if (legacy != null)
            {
                var st = legacy[legacyNames[n]];
                st.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;
                st.speed = speed;
                if (!same || restart)
                {
                    legacy.CrossFade(legacyNames[n], fade, PlayMode.StopAll);
                    st.time = startTime;
                }
                return;
            }
            if (!graph.IsValid()) return;
            int k = slot[n];
            for (int i = 0; i < target.Length; i++) target[i] = i == k ? 1f : 0f;
            fadeSpeed = fade > 0.001f ? 1f / fade : 1000f;
            loops[k] = loop;
            playables[k].SetSpeed(speed);
            if (!same || restart) playables[k].SetTime(startTime);
        }

        public float Time
        {
            get
            {
                if (Current == "") return 0f;
                if (legacy != null) return legacy[legacyNames[Current]].time;
                return graph.IsValid() ? (float)playables[slot[Current]].GetTime() : 0f;
            }
            set
            {
                if (Current == "") return;
                if (legacy != null) legacy[legacyNames[Current]].time = value;
                else if (graph.IsValid()) playables[slot[Current]].SetTime(value);
            }
        }

        public float Speed
        {
            set
            {
                if (Current == "") return;
                if (legacy != null) legacy[legacyNames[Current]].speed = value;
                else if (graph.IsValid()) playables[slot[Current]].SetSpeed(value);
            }
        }

        /// <summary>only needed for the Playables path: fades and loops</summary>
        public void Tick(float dt)
        {
            if (legacy != null || !graph.IsValid()) return;
            for (int i = 0; i < weight.Length; i++)
            {
                weight[i] = Mathf.MoveTowards(weight[i], target[i], dt * fadeSpeed);
                mixer.SetInputWeight(i, weight[i]);
                double t = playables[i].GetTime();
                double len = clips[i].length;
                if (len > 0 && t > len)
                {
                    if (loops[i]) playables[i].SetTime(t % len);
                    else playables[i].SetTime(len);
                }
            }
        }

        public void Dispose()
        {
            if (graph.IsValid()) graph.Destroy();
        }
    }
}
