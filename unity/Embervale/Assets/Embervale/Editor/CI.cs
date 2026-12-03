using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Embervale.EditorTools
{
    /// <summary>
    /// Run by the GitHub workflow (.github/workflows/unity.yml) inside a real Unity:
    /// checks every model, clip, texture, sound and font the game loads, then builds the web version.
    /// Writes Builds/check.txt and Builds/build-messages.txt so problems can be read without opening Unity.
    /// Also on the menu: Embervale > Check Project.
    /// </summary>
    public static class CI
    {
        const string Out = "Builds";

        static readonly string[] Characters = { "Knight", "Skeleton", "Ghoul", "Orc", "Cultist", "Imp", "Boss" };
        static readonly string[] KnightClips = { "Idle", "Walk", "Run", "Roll", "Combo", "Charge", "Spin", "Block", "Kneel", "WarCry" };
        static readonly string[] MonsterClips = { "Idle", "Walk", "Attack", "Hit", "Death" };
        static readonly string[] BossClips = { "Slam", "Sweep", "Roar" };
        static readonly string[] Textures = { "grass", "grass_n", "dirt", "dirt_n", "rock", "rock_n", "ash", "ash_n", "grass_blades", "tree_atlas", "tree_atlas_n", "fog_wall", "glow", "smoke", "slash" };
        static readonly string[] Sounds = { "swing", "swing_heavy", "hit", "block", "roll", "step", "heal", "rest", "pickup", "enemy_die", "roar", "death", "fog", "slam", "music_valley", "music_boss" };

        [MenuItem("Embervale/Check Project", priority = 20)]
        public static void CheckMenu()
        {
            var report = Check(out int problems);
            Directory.CreateDirectory(Out);
            File.WriteAllText(Path.Combine(Out, "check.txt"), report);
            if (problems > 0) Debug.LogWarning("Embervale check: " + problems + " problem(s). See Builds/check.txt\n" + report);
            else Debug.Log("Embervale check: all good.\n" + report);
        }

        static string Short(string clip) { int i = clip.LastIndexOf('|'); return i >= 0 ? clip.Substring(i + 1) : clip; }

        public static string Check(out int problems)
        {
            var lines = new List<string>();
            problems = 0;
            void Bad(string s) { lines.Add("PROBLEM  " + s); }

            var rp = UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline;
            lines.Add("Render pipeline: " + (rp != null ? rp.name : "NONE (built-in)"));
            if (rp == null) { Bad("URP is not set"); problems++; }
            lines.Add("Colour space: " + PlayerSettings.colorSpace);

            foreach (var name in Characters)
            {
                var go = Resources.Load<GameObject>("Models/" + name);
                if (go == null) { Bad("model missing: " + name); problems++; continue; }
                var clips = new HashSet<string>();
                var anim = go.GetComponentInChildren<Animation>(true);
                if (anim != null) foreach (AnimationState st in anim) clips.Add(Short(st.clip != null ? st.clip.name : st.name));
                foreach (var c in Resources.LoadAll<AnimationClip>("Models/" + name)) clips.Add(Short(c.name));
                var want = name == "Knight" ? KnightClips : name == "Boss" ? MonsterClips.Concat(BossClips).ToArray() : MonsterClips;
                var missing = want.Where(w => !clips.Contains(w)).ToList();
                var renderers = go.GetComponentsInChildren<Renderer>(true);
                var mats = renderers.SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.shader != null ? m.shader.name : "no shader").Distinct();
                lines.Add($"{name}: legacy={(anim != null)} clips=[{string.Join(",", clips.OrderBy(x => x))}] renderers={renderers.Length} shaders=[{string.Join(",", mats)}]");
                if (missing.Count > 0) { Bad(name + " lacks clips: " + string.Join(",", missing)); problems++; }
                if (anim == null) { Bad(name + " has no Animation component (not imported as Legacy)"); problems++; }
                if (name == "Knight")
                {
                    var smr = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    if (smr == null || smr.sharedMesh == null || !smr.sharedMesh.isReadable) { Bad("Knight mesh not readable (sword trail will sit on the body)"); problems++; }
                }
            }
            int props = Resources.LoadAll<GameObject>("Models/Props").Length, trees = Resources.LoadAll<GameObject>("Models/Trees").Length;
            lines.Add($"Props: {props}  Trees: {trees}");
            if (props < 20) { Bad("props missing"); problems++; }
            if (trees < 6) { Bad("trees missing"); problems++; }
            foreach (var t in Textures) if (Resources.Load<Texture2D>("Textures/" + t) == null) { Bad("texture missing: " + t); problems++; }
            foreach (var a in Sounds) if (Resources.Load<AudioClip>("Audio/" + a) == null) { Bad("sound missing: " + a); problems++; }
            foreach (var f in new[] { "Cinzel", "AlegreyaSans" }) if (Resources.Load<Font>("Fonts/" + f) == null) { Bad("font missing: " + f); problems++; }
            foreach (var sh in new[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Particles/Unlit", "Universal Render Pipeline/Terrain/Lit", "Skybox/Procedural" })
                if (Shader.Find(sh) == null) { Bad("shader not found: " + sh); problems++; }
            lines.Insert(0, problems == 0 ? "ALL GOOD" : problems + " PROBLEM(S)");
            return string.Join("\n", lines) + "\n";
        }

        /// <summary>called with -executeMethod Embervale.EditorTools.CI.BuildWebGL</summary>
        public static void BuildWebGL()
        {
            Directory.CreateDirectory(Out);
            var messages = new StreamWriter(Path.Combine(Out, "build-messages.txt")) { AutoFlush = true };
            Application.LogCallback hook = (msg, stack, type) =>
            {
                if (type == LogType.Log) return;
                messages.WriteLine("[" + type + "] " + msg);
                if (type == LogType.Exception || type == LogType.Error) messages.WriteLine(stack);
            };
            Application.logMessageReceived += hook;
            int code = 0;
            try
            {
                EmbervaleSetup.Setup(openScene: false);
                File.WriteAllText(Path.Combine(Out, "check.txt"), Check(out int problems));

                PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
                PlayerSettings.WebGL.decompressionFallback = true;   // runs from any plain web server
                PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.FullWithStacktrace;
                PlayerSettings.WebGL.dataCaching = false;
                PlayerSettings.runInBackground = true;

                var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { EmbervaleSetup.Scene },
                    locationPathName = Path.Combine(Out, "WebGL"),
                    target = BuildTarget.WebGL,
                    options = BuildOptions.None,
                });
                messages.WriteLine("BUILD " + report.summary.result + "  size " + (report.summary.totalSize / (1024 * 1024)) + " MB  time " + report.summary.totalTime);
                if (report.summary.result != BuildResult.Succeeded) code = 1;
            }
            catch (System.Exception e)
            {
                messages.WriteLine("[Exception] " + e);
                code = 1;
            }
            finally
            {
                Application.logMessageReceived -= hook;
                messages.Close();
            }
            EditorApplication.Exit(code);
        }
    }
}
