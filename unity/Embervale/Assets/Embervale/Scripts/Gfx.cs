using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Embervale
{
    /// <summary>
    /// The look: URP quality settings, the low golden sun, sky, fog, a reflection probe, and a cinematic
    /// post-processing stack (ACES, bloom, grading, vignette, depth of field, grain). Plus material helpers.
    /// </summary>
    public static class Gfx
    {
        public static bool Urp => GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset;

        static Shader Find(string urp, string fallback)
        {
            Shader s = Urp ? Shader.Find(urp) : null;
            if (s == null) s = Shader.Find(fallback);
            if (s == null) s = Shader.Find("Standard");
            return s;
        }
        public static Shader LitShader => Find("Universal Render Pipeline/Lit", "Standard");
        public static Shader UnlitShader => Find("Universal Render Pipeline/Unlit", "Unlit/Texture");
        public static Shader ParticleShader => Find("Universal Render Pipeline/Particles/Unlit", "Particles/Standard Unlit");

        static readonly System.Collections.Generic.Dictionary<string, Texture2D> texCache = new System.Collections.Generic.Dictionary<string, Texture2D>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { texCache.Clear(); converted.Clear(); Sun = null; Post = null; Dof = null; Grade = null; Vig = null; }
        public static Texture2D Tex(string name)
        {
            if (texCache.TryGetValue(name, out var t)) return t;
            t = Resources.Load<Texture2D>("Textures/" + name);
            texCache[name] = t;
            return t;
        }

        // ------------------------------------------------------------------ materials
        public static Material Lit(Color color, Texture tex = null, float smooth = 0.2f, float metal = 0f, Texture normal = null, float tiling = 1f)
        {
            var m = new Material(LitShader);
            m.SetColor("_BaseColor", color); m.SetColor("_Color", color);
            if (tex != null) { m.SetTexture("_BaseMap", tex); m.SetTexture("_MainTex", tex); }
            m.SetTextureScale("_BaseMap", Vector2.one * tiling); m.SetTextureScale("_MainTex", Vector2.one * tiling);
            m.SetFloat("_Smoothness", smooth); m.SetFloat("_Glossiness", smooth);
            m.SetFloat("_Metallic", metal);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal); m.SetTextureScale("_BumpMap", Vector2.one * tiling);
                m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP");
            }
            m.enableInstancing = true;
            return m;
        }

        /// <summary>switch a URP Lit / Unlit / Particles material to see-through. additive = glowing light-like blend</summary>
        public static void Transparent(Material m, bool additive = false)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        public static Material Particle(string tex, Color tint, bool additive)
        {
            var m = new Material(ParticleShader);
            var t = Tex(tex);
            if (t != null) { m.SetTexture("_BaseMap", t); m.SetTexture("_MainTex", t); }
            m.SetColor("_BaseColor", tint); m.SetColor("_Color", tint); m.SetColor("_TintColor", tint);
            Transparent(m, additive);
            return m;
        }

        public static void Emissive(Material m, Color c)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            m.SetColor("_EmissionColor", c);
        }

        /// <summary>
        /// Models from the FBX files: if Unity imported them before URP was switched on, their materials use the
        /// built-in Standard shader (pink in URP). Rebuild those as URP Lit, keeping the texture, and set how shiny they are.
        /// </summary>
        static readonly System.Collections.Generic.Dictionary<Material, Material> converted = new System.Collections.Generic.Dictionary<Material, Material>();

        static readonly string[] metalWords = { "steel", "gold", "blade", "mail", "metal", "iron", "armor", "armour", "plate", "helm", "sword", "chain", "silver", "bronze" };
        static bool LooksMetal(string n)
        {
            n = n.ToLowerInvariant();
            foreach (var w in metalWords) if (n.Contains(w)) return true;
            return false;
        }

        public static void FixMaterials(GameObject root, float smooth, float metal, bool ownCopies)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    var old = mats[i];
                    if (old == null) { mats[i] = Lit(new Color(0.5f, 0.5f, 0.5f)); continue; }
                    bool urpShader = old.shader != null && old.shader.name.StartsWith("Universal Render Pipeline");
                    Material m;
                    if (!ownCopies && converted.TryGetValue(old, out var done)) { mats[i] = done; continue; }
                    if (urpShader && !ownCopies) m = old;
                    else if (urpShader) m = new Material(old);
                    else
                    {
                        Texture tex = old.HasProperty("_MainTex") ? old.GetTexture("_MainTex") : null;
                        if (tex == null && old.HasProperty("_BaseMap")) tex = old.GetTexture("_BaseMap");
                        Color c = old.HasProperty("_Color") ? old.GetColor("_Color") : Color.white;
                        if (tex != null) c = Color.Lerp(c, Color.white, 0.6f); // FBX often darkens diffuse when a map is present
                        Texture nrm = old.HasProperty("_BumpMap") ? old.GetTexture("_BumpMap") : null;
                        m = Lit(c, tex, smooth, metal, nrm);
                        m.name = old.name + " (URP)";
                    }
                    if (Urp && (ownCopies || !urpShader))
                    {
                        // only the armour and blades shine like metal; skin, hair and cloth stay soft
                        bool isMetal = LooksMetal(old.name);
                        m.SetFloat("_Smoothness", isMetal || metal <= 0f ? smooth : Mathf.Min(smooth, 0.3f));
                        m.SetFloat("_Metallic", isMetal ? Mathf.Max(metal, 0.6f) : 0f);
                    }
                    if (!ownCopies) converted[old] = m;
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }
        }

        // ------------------------------------------------------------------ pipeline and scene lighting
        public static Light Sun;
        public static Volume Post;
        public static DepthOfField Dof;
        public static ColorAdjustments Grade;
        public static Vignette Vig;
        static Material skyMat;

        public static void SetupQuality()
        {
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = 144;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.lodBias = 2f;
            QualitySettings.softParticles = true;
            QualitySettings.realtimeReflectionProbes = true;

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null)
            {
                Debug.LogWarning("Embervale: URP is not the active render pipeline, so post-processing is off. Use the menu Embervale > Set Up Project.");
                return;
            }
            urp.supportsHDR = true;
            urp.msaaSampleCount = 2;
            urp.renderScale = 1f;
            urp.shadowDistance = 120f;
            urp.shadowCascadeCount = 4;
            urp.cascade4Split = new Vector3(0.05f, 0.15f, 0.38f);
            urp.mainLightShadowmapResolution = 4096;
            urp.maxAdditionalLightsCount = 8;
            urp.supportsCameraDepthTexture = true;
            urp.colorGradingMode = ColorGradingMode.HighDynamicRange;
            urp.shadowDepthBias = 0.6f;
            urp.shadowNormalBias = 0.5f;
        }

        /// <summary>
        /// Low / Medium / High. High is the full look; Medium drops the far shadows and lens blur; Low also renders
        /// at a lower resolution with less grass, so it runs on laptops and in browsers.
        /// </summary>
        public static void ApplyQuality(int q)
        {
            q = Mathf.Clamp(q, 0, 2);
            QualitySettings.vSyncCount = 1;
            QualitySettings.softParticles = q > 0;
            QualitySettings.lodBias = q == 0 ? 1f : q == 1 ? 1.5f : 2f;
            QualitySettings.anisotropicFiltering = q == 0 ? AnisotropicFiltering.Enable : AnisotropicFiltering.ForceEnable;

            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.renderScale = q == 0 ? 0.75f : q == 1 ? 0.9f : 1f;
                urp.msaaSampleCount = q == 0 ? 1 : 2;
                urp.shadowDistance = q == 0 ? 45f : q == 1 ? 80f : 120f;
                urp.shadowCascadeCount = q == 0 ? 2 : 4;
                urp.mainLightShadowmapResolution = q == 0 ? 1024 : q == 1 ? 2048 : 4096;
                urp.maxAdditionalLightsCount = q == 0 ? 2 : q == 1 ? 4 : 8;
            }
            if (Sun != null && Urp)
                Sun.GetUniversalAdditionalLightData().softShadowQuality = q == 0 ? SoftShadowQuality.Low : q == 1 ? SoftShadowQuality.Medium : SoftShadowQuality.High;
            if (Dof != null) Dof.active = q == 2;

            var g = Game.I;
            if (g != null && g.cam != null && g.cam.cam != null && Urp)
            {
                var d = g.cam.cam.GetUniversalAdditionalCameraData();
                d.antialiasing = q == 0 ? AntialiasingMode.FastApproximateAntialiasing : AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                d.antialiasingQuality = q == 2 ? AntialiasingQuality.High : AntialiasingQuality.Medium;
            }
            if (g != null && g.world != null && g.world.terrain != null)
            {
                var t = g.world.terrain;
                t.detailObjectDensity = q == 0 ? 0.3f : q == 1 ? 0.6f : 1f;
                t.detailObjectDistance = q == 0 ? 55f : q == 1 ? 85f : 110f;
                t.heightmapPixelError = q == 0 ? 8f : q == 1 ? 5f : 3f;
            }
        }

        public static void SetupLighting()
        {
            // the sun sits low over the boss arena, so the whole walk north is into the light
            var go = new GameObject("Sun");
            Sun = go.AddComponent<Light>();
            Sun.type = LightType.Directional;
            Sun.color = new Color(1f, 0.74f, 0.52f);
            Sun.intensity = 2.4f;
            Sun.shadows = LightShadows.Soft;
            Sun.shadowStrength = 0.92f;
            go.transform.rotation = Quaternion.Euler(13f, 196f, 0f);
            if (Urp) Sun.GetUniversalAdditionalLightData().softShadowQuality = SoftShadowQuality.High;

            // a dim cool fill from the other side, no shadows
            var fill = new GameObject("Sky Fill").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(0.45f, 0.55f, 0.8f);
            fill.intensity = 0.25f;
            fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(50f, 20f, 0f);

            var sky = Shader.Find("Skybox/Procedural");
            if (sky != null)
            {
                skyMat = new Material(sky);
                skyMat.SetFloat("_SunDisk", 2f);
                skyMat.SetFloat("_SunSize", 0.05f);
                skyMat.SetFloat("_SunSizeConvergence", 3.5f);
                skyMat.SetFloat("_AtmosphereThickness", 1.75f);
                skyMat.SetColor("_SkyTint", new Color(0.6f, 0.47f, 0.45f));
                skyMat.SetColor("_GroundColor", new Color(0.16f, 0.13f, 0.12f));
                skyMat.SetFloat("_Exposure", 1.1f);
                RenderSettings.skybox = skyMat;
            }
            RenderSettings.sun = Sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.4f, 0.47f);
            RenderSettings.ambientEquatorColor = new Color(0.44f, 0.33f, 0.26f);
            RenderSettings.ambientGroundColor = new Color(0.11f, 0.09f, 0.08f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.9f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.56f, 0.43f, 0.37f);
            RenderSettings.fogDensity = 0.0105f;
            DynamicGI.UpdateEnvironment();
        }

        public static void SetupPost()
        {
            var go = new GameObject("Post Processing");
            Post = go.AddComponent<Volume>();
            Post.isGlobal = true;
            Post.priority = 10;
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            Post.sharedProfile = p;

            var tone = p.Add<Tonemapping>(true);
            tone.mode.Override(TonemappingMode.ACES);

            var bloom = p.Add<Bloom>(true);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.85f);
            bloom.scatter.Override(0.68f);
            bloom.tint.Override(new Color(1f, 0.86f, 0.72f));
            bloom.highQualityFiltering.Override(true);

            Grade = p.Add<ColorAdjustments>(true);
            Grade.postExposure.Override(0.35f);
            Grade.contrast.Override(22f);
            Grade.saturation.Override(-6f);
            Grade.colorFilter.Override(new Color(1f, 0.96f, 0.92f));

            var wb = p.Add<WhiteBalance>(true);
            wb.temperature.Override(9f);
            wb.tint.Override(3f);

            Vig = p.Add<Vignette>(true);
            Vig.intensity.Override(0.3f);
            Vig.smoothness.Override(0.42f);
            Vig.color.Override(new Color(0.05f, 0.02f, 0.01f));

            Dof = p.Add<DepthOfField>(true);
            Dof.mode.Override(DepthOfFieldMode.Gaussian);
            Dof.gaussianStart.Override(40f);
            Dof.gaussianEnd.Override(160f);
            Dof.gaussianMaxRadius.Override(1.2f);
            Dof.highQualitySampling.Override(true);

            var grain = p.Add<FilmGrain>(true);
            grain.type.Override(FilmGrainLookup.Thin1);
            grain.intensity.Override(0.16f);
            grain.response.Override(0.8f);

            var ca = p.Add<ChromaticAberration>(true);
            ca.intensity.Override(0.06f);
        }

        public static void SetupCamera(Camera cam)
        {
            cam.allowHDR = true;
            cam.allowMSAA = true;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 1200f;
            cam.fieldOfView = 55f;
            if (!Urp) return;
            var d = cam.GetUniversalAdditionalCameraData();
            d.renderPostProcessing = true;
            d.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            d.antialiasingQuality = AntialiasingQuality.High;
            d.renderShadows = true;
            d.stopNaN = true;
            d.dithering = true;
        }

        /// <summary>one realtime probe over the valley, rendered once after the world is built, so armour and water reflect it</summary>
        public static void BakeReflections(Vector3 center, float size)
        {
            var go = new GameObject("Valley Reflections");
            go.transform.position = center;
            var rp = go.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Realtime;
            rp.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            rp.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            rp.size = new Vector3(size, 200f, size);
            rp.resolution = 256;
            rp.hdr = true;
            rp.boxProjection = false;
            rp.importance = 1;
            rp.RenderProbe();
        }
    }
}
