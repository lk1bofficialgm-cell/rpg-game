using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Embervale.EditorTools
{
    /// <summary>
    /// One-time project setup, run the first time the project opens (and from the menu Embervale > Set Up Project):
    /// makes a URP asset with soft shadows and SSAO, switches to linear colour, makes the game scene, adds it to
    /// the build, and re-imports the models so their materials use URP.
    /// </summary>
    [InitializeOnLoad]
    public static class EmbervaleSetup
    {
        const string Root = "Assets/Embervale";
        const string ScenePath = Root + "/Scenes/Embervale.unity";
        const string UrpPath = Root + "/Settings/EmbervaleURP.asset";
        const string RendererPath = Root + "/Settings/EmbervaleURP_Renderer.asset";
        const string ModelsPath = Root + "/Resources/Models";

        static EmbervaleSetup() { EditorApplication.delayCall += AutoRun; }

        static bool IsSetUp =>
            GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset && File.Exists(ScenePath);

        static void AutoRun()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode || IsSetUp) return;
            Setup(openScene: true);
        }

        [MenuItem("Embervale/Set Up Project", priority = 1)]
        static void SetupMenu() => Setup(openScene: true);

        [MenuItem("Embervale/Open Game Scene", priority = 2)]
        static void OpenScene()
        {
            if (!File.Exists(ScenePath)) { Setup(openScene: true); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }

        public const string Scene = ScenePath;

        public static void Setup(bool openScene)
        {
            Directory.CreateDirectory(Root + "/Settings");
            Directory.CreateDirectory(Root + "/Scenes");
            AssetDatabase.Refresh();

            bool madePipeline = false;
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpPath);
            if (rp == null)
            {
                rp = UniversalRenderPipelineAsset.Create();
                AssetDatabase.CreateAsset(rp, UrpPath);
                // URP writes its renderer to Assets/UniversalRenderer.asset; move it next to the pipeline asset
                var rd = rp.LoadBuiltinRendererData();
                AssetDatabase.SaveAssets();
                string made = AssetDatabase.GetAssetPath(rd);
                if (!string.IsNullOrEmpty(made) && made != RendererPath && !File.Exists(RendererPath))
                    AssetDatabase.MoveAsset(made, RendererPath);
                AddSsao(rd);
                madePipeline = true;
            }

            var so = new SerializedObject(rp);
            SetBool(so, "m_MainLightShadowsSupported", true);
            SetBool(so, "m_AdditionalLightShadowsSupported", true);
            SetBool(so, "m_SoftShadowsSupported", true);
            SetBool(so, "m_SupportsHDR", true);
            SetBool(so, "m_RequireDepthTexture", true);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rp);

            GraphicsSettings.defaultRenderPipeline = rp;
            int keep = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = rp;
            }
            QualitySettings.SetQualityLevel(keep, false);
            PlayerSettings.colorSpace = ColorSpace.Linear;

            if (!File.Exists(ScenePath))
            {
                if (openScene && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) openScene = false;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, openScene ? NewSceneMode.Single : NewSceneMode.Additive);
                EditorSceneManager.SaveScene(scene, ScenePath);
                if (!openScene) EditorSceneManager.CloseScene(scene, true);
            }
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            foreach (var s in EditorBuildSettings.scenes) if (s.path != ScenePath) scenes.Add(s);
            EditorBuildSettings.scenes = scenes.ToArray();

            KeepShaders();
            AssetDatabase.SaveAssets();
            if (madePipeline) AssetDatabase.ImportAsset(ModelsPath, ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);

            if (openScene && EditorSceneManager.GetActiveScene().path != ScenePath && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath);

            Debug.Log("Embervale: project set up (URP, soft shadows, SSAO, linear colour). Open Assets/Embervale/Scenes/Embervale.unity and press Play.");
        }

        /// <summary>
        /// The game makes its materials in code, so a build cannot see which shader variants it needs and strips them
        /// (no sky, square particles, no see-through fog). A few material assets in Resources keep those variants in.
        /// </summary>
        static void KeepShaders()
        {
            const string dir = Root + "/Resources/ShaderKeep";
            Directory.CreateDirectory(dir);
            void Make(string name, string shader, float surface, params string[] keywords)
            {
                string path = dir + "/" + name + ".mat";
                var sh = Shader.Find(shader);
                if (sh == null || File.Exists(path)) return;
                var m = new Material(sh);
                if (m.HasProperty("_Surface")) m.SetFloat("_Surface", surface);
                foreach (var k in keywords) m.EnableKeyword(k);
                if (surface > 0f) m.renderQueue = 3000;
                AssetDatabase.CreateAsset(m, path);
            }
            Make("LitOpaque", "Universal Render Pipeline/Lit", 0f, "_NORMALMAP", "_EMISSION");
            Make("LitTransparent", "Universal Render Pipeline/Lit", 1f, "_NORMALMAP", "_SURFACE_TYPE_TRANSPARENT");
            Make("UnlitTransparent", "Universal Render Pipeline/Unlit", 1f, "_SURFACE_TYPE_TRANSPARENT");
            Make("ParticlesTransparent", "Universal Render Pipeline/Particles/Unlit", 1f, "_SURFACE_TYPE_TRANSPARENT");
            Make("TerrainLit", "Universal Render Pipeline/Terrain/Lit", 0f, "_NORMALMAP", "_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            Make("Sky", "Skybox/Procedural", 0f, "_SUNDISK_HIGH_QUALITY");
        }

        static void SetBool(SerializedObject so, string name, bool v)
        {
            var p = so.FindProperty(name);
            if (p != null) p.boolValue = v;
        }

        static void AddSsao(ScriptableRendererData rd)
        {
            if (rd == null) return;
            foreach (var f in rd.rendererFeatures) if (f is ScreenSpaceAmbientOcclusion) return;
            var ssao = ScriptableObject.CreateInstance<ScreenSpaceAmbientOcclusion>();
            ssao.name = "SSAO";
            AssetDatabase.AddObjectToAsset(ssao, rd);
            rd.rendererFeatures.Add(ssao);
            rd.SetDirty();
            EditorUtility.SetDirty(rd);
            AssetDatabase.SaveAssets();
        }
    }
}
