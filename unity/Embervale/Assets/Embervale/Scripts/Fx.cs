using System.Collections.Generic;
using UnityEngine;

namespace Embervale
{
    /// <summary>Particle effects, all built in code: fire, embers in the air, hit sparks, dust, shockwaves, heal glow.</summary>
    public static class Fx
    {
        static Material fireMat, smokeMat, sparkMat, dustMat, emberMat, ashMat, healMat, bloodMat, shockMat;
        static Transform pool;
        static Material glowMat;

        // with "Enter Play Mode" domain reload off, statics survive between plays: start clean
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { fireMat = smokeMat = sparkMat = dustMat = emberMat = ashMat = healMat = bloodMat = shockMat = glowMat = null; pool = null; }
        /// <summary>a soft additive glow, for lantern halos</summary>
        public static Material GlowMaterial { get { if (glowMat == null) glowMat = Gfx.Particle("glow", new Color(1f, 0.6f, 0.3f, 0.75f), true); return glowMat; } }

        static void Init()
        {
            if (fireMat != null) return;
            fireMat = Gfx.Particle("glow", new Color(1f, 0.55f, 0.2f, 1f), true);
            smokeMat = Gfx.Particle("smoke", new Color(0.16f, 0.14f, 0.13f, 0.6f), false);
            sparkMat = Gfx.Particle("glow", new Color(1f, 0.75f, 0.4f, 1f), true);
            dustMat = Gfx.Particle("smoke", new Color(0.42f, 0.36f, 0.3f, 0.55f), false);
            emberMat = Gfx.Particle("glow", new Color(1f, 0.45f, 0.12f, 1f), true);
            ashMat = Gfx.Particle("glow", new Color(0.55f, 0.52f, 0.5f, 0.55f), false);
            healMat = Gfx.Particle("glow", new Color(1f, 0.72f, 0.3f, 1f), true);
            bloodMat = Gfx.Particle("smoke", new Color(0.25f, 0.03f, 0.02f, 0.85f), false);
            shockMat = Gfx.Particle("smoke", new Color(0.5f, 0.42f, 0.35f, 0.7f), false);
            pool = new GameObject("Fx").transform;
        }

        static ParticleSystem Make(string name, Transform parent, Vector3 pos, Material mat)
        {
            Init();
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : pool, false);
            go.transform.position = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var sh = ps.shape; sh.enabled = false;
            return ps;
        }

        static AnimationCurve Curve(params float[] kv)
        {
            var c = new AnimationCurve();
            for (int i = 0; i + 1 < kv.Length; i += 2) c.AddKey(kv[i], kv[i + 1]);
            return c;
        }

        static Gradient Grad(Color a, Color b, float alphaIn = 0.1f, float alphaOut = 1f)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(a, 0f), new GradientColorKey(b, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, alphaIn), new GradientAlphaKey(0.8f, alphaOut * 0.6f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        /// <summary>a living fire: flames, smoke, sparks and a flickering light</summary>
        public static GameObject Fire(Vector3 pos, float size = 1f, bool light = true, Transform parent = null)
        {
            Init();
            var root = new GameObject("Fire");
            root.transform.SetParent(parent != null ? parent : pool, false);
            root.transform.position = pos;

            var f = Make("Flames", root.transform, pos, fireMat);
            var m = f.main;
            m.loop = true; m.duration = 1f; m.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.6f * size, 1.4f * size);
            m.startSize = new ParticleSystem.MinMaxCurve(0.35f * size, 0.8f * size);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2);
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.maxParticles = 200;
            var e = f.emission; e.rateOverTime = 38f * Mathf.Sqrt(size);
            var s = f.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 12f; s.radius = 0.22f * size;
            s.rotation = new Vector3(-90f, 0f, 0f);
            var col = f.colorOverLifetime; col.enabled = true;
            col.color = Grad(new Color(1f, 0.85f, 0.5f), new Color(0.9f, 0.15f, 0.02f), 0.08f, 0.7f);
            var sz = f.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, Curve(0f, 0.6f, 0.3f, 1f, 1f, 0.1f));
            var no = f.noise; no.enabled = true; no.strength = 0.4f * size; no.frequency = 1.6f; no.scrollSpeed = 1.2f;
            f.Play();

            var sm = Make("Smoke", root.transform, pos + Vector3.up * 0.6f * size, smokeMat);
            m = sm.main;
            m.loop = true; m.duration = 1f; m.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.1f); m.startSize = new ParticleSystem.MinMaxCurve(0.8f * size, 1.6f * size);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2); m.simulationSpace = ParticleSystemSimulationSpace.World;
            e = sm.emission; e.rateOverTime = 6f * size;
            s = sm.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 8f; s.radius = 0.2f * size; s.rotation = new Vector3(-90f, 0f, 0f);
            col = sm.colorOverLifetime; col.enabled = true; col.color = Grad(new Color(0.3f, 0.26f, 0.24f), new Color(0.2f, 0.19f, 0.19f), 0.15f, 1f);
            sz = sm.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, Curve(0f, 0.5f, 1f, 2.5f));
            var vel = sm.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.2f, 0.6f); vel.y = new ParticleSystem.MinMaxCurve(0f, 0f); vel.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
            sm.Play();

            var sp = Make("Sparks", root.transform, pos, sparkMat);
            m = sp.main;
            m.loop = true; m.duration = 1f; m.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 2f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(1f, 2.6f); m.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.gravityModifier = -0.15f;
            e = sp.emission; e.rateOverTime = 7f * size;
            s = sp.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Cone; s.angle = 25f; s.radius = 0.2f * size; s.rotation = new Vector3(-90f, 0f, 0f);
            no = sp.noise; no.enabled = true; no.strength = 0.8f; no.frequency = 2f;
            sp.Play();

            if (light)
            {
                var lg = new GameObject("Fire Light");
                lg.transform.SetParent(root.transform, false);
                lg.transform.position = pos + Vector3.up * 0.6f * size;
                var l = lg.AddComponent<Light>();
                l.type = LightType.Point; l.color = new Color(1f, 0.55f, 0.25f); l.range = 9f * size; l.intensity = 2.6f * size;
                l.shadows = LightShadows.None;
                lg.AddComponent<Flicker>().baseIntensity = l.intensity;
            }
            return root;
        }

        /// <summary>embers and ash drifting around a point that follows the camera</summary>
        public static void Atmosphere(Transform follow)
        {
            var em = Make("Air Embers", follow, follow.position, emberMat);
            var m = em.main;
            m.loop = true; m.duration = 5f; m.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f); m.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 600; m.gravityModifier = -0.02f;
            var e = em.emission; e.rateOverTime = 45f;
            var s = em.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(40f, 10f, 40f);
            var no = em.noise; no.enabled = true; no.strength = 0.6f; no.frequency = 0.4f; no.scrollSpeed = 0.2f;
            var col = em.colorOverLifetime; col.enabled = true; col.color = Grad(new Color(1f, 0.7f, 0.35f), new Color(1f, 0.25f, 0.05f), 0.15f, 1f);
            em.Play();

            var ash = Make("Ash", follow, follow.position + Vector3.up * 6f, ashMat);
            m = ash.main;
            m.loop = true; m.duration = 5f; m.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.5f); m.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
            m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = 800; m.gravityModifier = 0.01f;
            e = ash.emission; e.rateOverTime = 70f;
            s = ash.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(45f, 4f, 45f);
            no = ash.noise; no.enabled = true; no.strength = 0.5f; no.frequency = 0.3f;
            var vel = ash.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.3f, 0.7f); vel.y = new ParticleSystem.MinMaxCurve(-0.4f, -0.2f); vel.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.2f);
            ash.Play();
        }

        static ParticleSystem Burst(string name, Vector3 pos, Material mat, int count, float life, float speedMin, float speedMax, float sizeMin, float sizeMax, float gravity, Color a, Color b)
        {
            var ps = Make(name, null, pos, mat);
            var m = ps.main;
            m.loop = false; m.duration = 0.2f; m.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.5f, life);
            m.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax); m.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2); m.simulationSpace = ParticleSystemSimulationSpace.World;
            m.gravityModifier = gravity; m.stopAction = ParticleSystemStopAction.Destroy;
            var e = ps.emission; e.rateOverTime = 0f; e.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Sphere; s.radius = 0.1f;
            var col = ps.colorOverLifetime; col.enabled = true; col.color = Grad(a, b, 0.02f, 1f);
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, Curve(0f, 1f, 1f, 0.2f));
            ps.Play();
            return ps;
        }

        public static void HitSparks(Vector3 pos, bool metal)
        {
            Burst("Hit Sparks", pos, sparkMat, metal ? 26 : 14, 0.5f, 3f, 8f, 0.04f, 0.09f, 1.2f, new Color(1f, 0.9f, 0.6f), new Color(1f, 0.3f, 0.05f));
            if (!metal) Burst("Hit Gore", pos, bloodMat, 10, 0.7f, 1f, 3f, 0.15f, 0.35f, 1.5f, new Color(0.35f, 0.04f, 0.02f), new Color(0.15f, 0.02f, 0.01f));
            FlashLight(pos, new Color(1f, 0.6f, 0.3f), metal ? 4f : 2f, 0.08f);
        }

        public static void Dust(Vector3 pos, float size = 1f)
        {
            var ps = Burst("Dust", pos, dustMat, (int)(12 * size), 1.4f, 0.6f * size, 2f * size, 0.6f * size, 1.4f * size, -0.05f, new Color(0.45f, 0.39f, 0.33f), new Color(0.35f, 0.31f, 0.28f));
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.4f * size; sh.rotation = new Vector3(-90f, 0f, 0f);
        }

        public static void Shockwave(Vector3 pos, float radius)
        {
            var ps = Burst("Shockwave", pos + Vector3.up * 0.2f, shockMat, 60, 1.2f, radius * 2.2f, radius * 2.8f, 0.8f, 1.8f, 0f, new Color(0.55f, 0.47f, 0.38f), new Color(0.3f, 0.27f, 0.24f));
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.5f; sh.rotation = new Vector3(-90f, 0f, 0f);
            var lim = ps.limitVelocityOverLifetime; lim.enabled = true; lim.limit = 0.5f; lim.dampen = 0.08f;
            Burst("Shock Embers", pos + Vector3.up * 0.3f, sparkMat, 40, 1.2f, 4f, 10f, 0.05f, 0.12f, 0.8f, new Color(1f, 0.8f, 0.4f), new Color(1f, 0.25f, 0.05f));
            FlashLight(pos + Vector3.up, new Color(1f, 0.5f, 0.2f), 8f, 0.15f);
        }

        public static void Heal(Transform who)
        {
            var ps = Burst("Heal", who.position + Vector3.up * 0.2f, healMat, 40, 1.4f, 0.2f, 0.8f, 0.05f, 0.14f, -0.5f, new Color(1f, 0.85f, 0.5f), new Color(1f, 0.45f, 0.1f));
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.6f; sh.rotation = new Vector3(-90f, 0f, 0f);
            ps.transform.SetParent(who, true);
            FlashLight(who.position + Vector3.up, new Color(1f, 0.7f, 0.35f), 3f, 0.6f, who);
        }

        public static void EmberRise(Vector3 pos, int amount)
        {
            int n = Mathf.Clamp(amount / 6, 10, 70);
            Burst("Embers", pos + Vector3.up, emberMat, n, 1.8f, 0.5f, 2.2f, 0.05f, 0.12f, -0.6f, new Color(1f, 0.8f, 0.4f), new Color(1f, 0.3f, 0.05f));
        }

        public static void Death(Vector3 pos, float size)
        {
            Burst("Death Ash", pos + Vector3.up * size * 0.5f, ashMat, (int)(40 * size), 2.5f, 0.3f, 1.4f, 0.04f, 0.1f, -0.25f, new Color(0.7f, 0.65f, 0.6f), new Color(0.3f, 0.28f, 0.27f));
            Burst("Death Embers", pos + Vector3.up * size * 0.5f, emberMat, (int)(30 * size), 2f, 0.4f, 1.6f, 0.04f, 0.1f, -0.4f, new Color(1f, 0.6f, 0.25f), new Color(0.8f, 0.15f, 0.02f));
        }

        public static void FlashLight(Vector3 pos, Color c, float intensity, float time, Transform parent = null)
        {
            var go = new GameObject("Flash");
            if (parent != null) go.transform.SetParent(parent, true);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = 6f + intensity; l.intensity = intensity; l.shadows = LightShadows.None;
            go.AddComponent<FadeLight>().life = time;
        }

        /// <summary>a weapon trail on a moving bone</summary>
        public static TrailRenderer Trail(Transform bone, Vector3 localOffset)
        {
            Init();
            var go = new GameObject("Slash Trail");
            go.transform.SetParent(bone, false);
            go.transform.localPosition = localOffset;
            var tr = go.AddComponent<TrailRenderer>();
            tr.time = 0.14f; tr.minVertexDistance = 0.04f;
            tr.widthCurve = Curve(0f, 0.22f, 1f, 0f);
            var mat = Gfx.Particle("slash", new Color(1f, 0.85f, 0.65f, 0.7f), true);
            tr.sharedMaterial = mat;
            tr.colorGradient = Grad(new Color(1f, 0.95f, 0.8f), new Color(1f, 0.5f, 0.2f), 0.01f, 1f);
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.emitting = false;
            return tr;
        }
    }

    public class Flicker : MonoBehaviour
    {
        public float baseIntensity = 2f;
        Light l; float seed;
        void Awake() { l = GetComponent<Light>(); seed = Random.value * 100f; }
        void Update()
        {
            float t = Time.time * 7f + seed;
            l.intensity = baseIntensity * (0.82f + 0.18f * Mathf.PerlinNoise(t, seed) + 0.06f * Mathf.Sin(t * 3.1f));
        }
    }

    public class FadeLight : MonoBehaviour
    {
        public float life = 0.2f;
        Light l; float t, start;
        void Awake() { l = GetComponent<Light>(); start = l.intensity; }
        void Update()
        {
            t += Time.unscaledDeltaTime;
            l.intensity = start * (1f - t / life);
            if (t >= life) Destroy(gameObject);
        }
    }

    /// <summary>sound: a pool of 2D and 3D sources, plus two music tracks that cross-fade</summary>
    public static class Sfx
    {
        static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        static AudioSource[] src;
        static int next;
        static AudioSource musicA, musicB;
        static string musicNow = "";
        static Transform root;
        public static float MusicVolume = 0.55f, SoundVolume = 1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { clips.Clear(); src = null; next = 0; musicA = musicB = null; musicNow = ""; root = null; MusicVolume = 0.55f; SoundVolume = 1f; }

        static void Init()
        {
            if (src != null) return;
            root = new GameObject("Audio").transform;
            src = new AudioSource[24];
            for (int i = 0; i < src.Length; i++)
            {
                src[i] = new GameObject("sfx" + i).AddComponent<AudioSource>();
                src[i].transform.SetParent(root, false);
                src[i].playOnAwake = false;
                src[i].rolloffMode = AudioRolloffMode.Linear;
                src[i].minDistance = 3f; src[i].maxDistance = 45f;
                src[i].dopplerLevel = 0f;
            }
            musicA = root.gameObject.AddComponent<AudioSource>();
            musicB = root.gameObject.AddComponent<AudioSource>();
            foreach (var m in new[] { musicA, musicB }) { m.loop = true; m.playOnAwake = false; m.volume = 0f; m.spatialBlend = 0f; }
        }

        static AudioClip Clip(string n)
        {
            if (!clips.TryGetValue(n, out var c)) { c = Resources.Load<AudioClip>("Audio/" + n); clips[n] = c; }
            return c;
        }

        /// <summary>play a sound; at = null means "in your ears" (2D)</summary>
        public static void Play(string n, Vector3? at = null, float vol = 1f, float pitchJitter = 0.08f, float pitch = 1f)
        {
            Init();
            var c = Clip(n);
            if (c == null) return;
            var s = src[next]; next = (next + 1) % src.Length;
            s.transform.position = at ?? Vector3.zero;
            s.spatialBlend = at.HasValue ? 0.85f : 0f;
            s.pitch = pitch * (1f + Random.Range(-pitchJitter, pitchJitter));
            s.volume = vol * SoundVolume;
            s.clip = c;
            s.Play();
        }

        public static void Music(string n)
        {
            Init();
            if (musicNow == n) return;
            musicNow = n;
            var c = n == "" ? null : Clip(n);
            var t = musicA; musicA = musicB; musicB = t; // A is now the new one
            musicA.clip = c;
            if (c != null) { musicA.time = 0f; musicA.Play(); }
        }

        public static void Tick(float dt)
        {
            if (src == null) return;
            musicA.volume = Mathf.MoveTowards(musicA.volume, musicA.clip != null ? MusicVolume : 0f, dt * 0.4f);
            musicB.volume = Mathf.MoveTowards(musicB.volume, 0f, dt * 0.5f);
            if (musicB.volume <= 0f && musicB.isPlaying) musicB.Stop();
        }
    }
}
