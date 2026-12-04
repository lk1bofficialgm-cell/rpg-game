// Camera finish: glow, filmic tone mapping, colour grade and the chunky "rust" look (see Resources/Shaders/Post.shader).
using UE = UnityEngine;

namespace Embervale
{
    /// <summary>What the web game set on its bloom / grade passes. Change these from game code.</summary>
    public static class PostSettings
    {
        public static bool enabled = true;
        public static bool bloom = true;
        public static double bloomStrength = 0.55, bloomThreshold = 1.15;
        /// <summary>three.js toneMappingExposure.</summary>
        public static double exposure = 0.88;
        /// <summary>grade.uniforms: uVig, uSat, uRust.</summary>
        public static double vignette = 0.42, saturation = 1.04, rust = 0;
    }

    [UE.RequireComponent(typeof(UE.Camera))]
    public class EmbervalePost : UE.MonoBehaviour
    {
        UE.Material mat;
        bool broken;
        static readonly int Threshold = UE.Shader.PropertyToID("_Threshold"), BloomStrength = UE.Shader.PropertyToID("_BloomStrength"), Exposure = UE.Shader.PropertyToID("_Exposure"),
            Vig = UE.Shader.PropertyToID("_uVig"), Sat = UE.Shader.PropertyToID("_uSat"), Rust = UE.Shader.PropertyToID("_uRust"), Dir = UE.Shader.PropertyToID("_Dir"), Cells = UE.Shader.PropertyToID("_Cells");
        static readonly int[] BloomIds = { UE.Shader.PropertyToID("_Bloom0"), UE.Shader.PropertyToID("_Bloom1"), UE.Shader.PropertyToID("_Bloom2"), UE.Shader.PropertyToID("_Bloom3") };
        readonly UE.RenderTexture[] levels = new UE.RenderTexture[4];

        void OnRenderImage(UE.RenderTexture src, UE.RenderTexture dst)
        {
            if (!PostSettings.enabled || broken) { UE.Graphics.Blit(src, dst); return; }
            if (mat == null)
            {
                var sh = UE.Resources.Load<UE.Shader>("Shaders/Post");
                if (sh == null || !sh.isSupported) { broken = true; UE.Debug.LogWarning("Embervale: the Post shader is missing or did not compile; drawing without it."); UE.Graphics.Blit(src, dst); return; }
                mat = new UE.Material(sh) { hideFlags = UE.HideFlags.HideAndDontSave };
            }
            mat.SetFloat(Threshold, (float)PostSettings.bloomThreshold);
            mat.SetFloat(Exposure, (float)PostSettings.exposure);
            mat.SetFloat(Vig, (float)PostSettings.vignette);
            mat.SetFloat(Sat, (float)PostSettings.saturation);
            mat.SetFloat(Rust, (float)PostSettings.rust);
            // the rust look draws 3x3 blocks of "CSS pixels"; treat very large screens as double density
            float density = src.height > 1300 ? 2f : 1f;
            mat.SetVector(Cells, new UE.Vector4(src.width / (3f * density), src.height / (3f * density), 0, 0));
            bool bloom = PostSettings.bloom && PostSettings.bloomStrength > 0;
            mat.SetFloat(BloomStrength, bloom ? (float)(PostSettings.bloomStrength * 0.6) : 0f);
            if (bloom)
            {
                int w = src.width / 2, h = src.height / 2;
                UE.RenderTexture prev = src;
                for (int i = 0; i < 4; i++)
                {
                    w = UE.Mathf.Max(2, w); h = UE.Mathf.Max(2, h);
                    var a = UE.RenderTexture.GetTemporary(w, h, 0, src.format);
                    a.filterMode = UE.FilterMode.Bilinear;
                    if (i == 0) UE.Graphics.Blit(prev, a, mat, 0); else UE.Graphics.Blit(prev, a);
                    var b = UE.RenderTexture.GetTemporary(w, h, 0, src.format);
                    b.filterMode = UE.FilterMode.Bilinear;
                    mat.SetVector(Dir, new UE.Vector4(1f / w, 0, 0, 0));
                    UE.Graphics.Blit(a, b, mat, 1);
                    mat.SetVector(Dir, new UE.Vector4(0, 1f / h, 0, 0));
                    UE.Graphics.Blit(b, a, mat, 1);
                    UE.RenderTexture.ReleaseTemporary(b);
                    levels[i] = a; prev = a;
                    w /= 2; h /= 2;
                }
                for (int i = 0; i < 4; i++) mat.SetTexture(BloomIds[i], levels[i]);
            }
            else for (int i = 0; i < 4; i++) mat.SetTexture(BloomIds[i], UE.Texture2D.blackTexture);
            UE.Graphics.Blit(src, dst, mat, 2);
            if (bloom) for (int i = 0; i < 4; i++) { UE.RenderTexture.ReleaseTemporary(levels[i]); levels[i] = null; }
        }
        void OnDestroy() { if (mat != null) Destroy(mat); }
    }
}
