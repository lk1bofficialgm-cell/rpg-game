// Runs once when the project is opened in the Unity editor (and from the menu: Embervale > Set up project).
// It makes the one empty scene the game needs, puts it in the build list, and switches the project to
// linear colour, which the game's lighting and colours are tuned for.
#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Embervale.EditorTools
{
    [InitializeOnLoad]
    public static class EmbervaleSetup
    {
        const string ScenePath = "Assets/Embervale/Embervale.unity";

        static EmbervaleSetup() { EditorApplication.delayCall += Auto; }

        static void Auto()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            try { Run(); } catch (Exception e) { Debug.LogWarning("Embervale set-up could not finish: " + e.Message + "  (try the menu: Embervale > Set up project)"); }
        }

        [MenuItem("Embervale/Set up project")]
        public static void Run()
        {
            if (PlayerSettings.colorSpace != ColorSpace.Linear) PlayerSettings.colorSpace = ColorSpace.Linear;
            if (PlayerSettings.productName != "Embervale") { PlayerSettings.productName = "Embervale"; PlayerSettings.companyName = "Embervale"; }
            PlayerSettings.runInBackground = true;

            if (!File.Exists(ScenePath))
            {
                var active = EditorSceneManager.GetActiveScene();
                if (string.IsNullOrEmpty(active.path))
                {
                    // the editor is showing its untitled start scene: replace it with our empty one
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                    EditorSceneManager.SaveScene(scene, ScenePath);
                }
                else
                {
                    var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                    EditorSceneManager.SaveScene(scene, ScenePath);
                    EditorSceneManager.CloseScene(scene, true);
                }
                AssetDatabase.Refresh();
            }

            bool listed = false;
            foreach (var s in EditorBuildSettings.scenes) if (s.path == ScenePath) listed = true;
            if (!listed) EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        [MenuItem("Embervale/Open the game scene")]
        public static void OpenScene()
        {
            if (!File.Exists(ScenePath)) Run();
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }
    }
}
#endif
