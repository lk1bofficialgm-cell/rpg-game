// Starts the game. Nothing needs to be placed in a scene: this object makes itself when Play is pressed,
// plugs the Unity services into the ported code, and runs one browser-style frame per Update.
using System;
using UE = UnityEngine;

namespace Embervale
{
    public class EmbervaleBoot : UE.MonoBehaviour
    {
        public static EmbervaleBoot instance;
        float prefsDirtyAt = -1;

        [UE.RuntimeInitializeOnLoadMethod(UE.RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (instance != null) return;
            var go = new UE.GameObject("Embervale");
            DontDestroyOnLoad(go);
            instance = go.AddComponent<EmbervaleBoot>();
        }

        void Awake()
        {
            instance = this;
            UE.QualitySettings.vSyncCount = 1;
            if (UE.Application.isMobilePlatform)
            {
                // phones: Unity runs at 30 fps by default and lets the screen dim while you play
                UE.QualitySettings.vSyncCount = 0;
                UE.Application.targetFrameRate = 60;
                UE.Screen.sleepTimeout = UE.SleepTimeout.NeverSleep;
                UE.Screen.orientation = UE.ScreenOrientation.AutoRotation;
                UE.Screen.autorotateToLandscapeLeft = true; UE.Screen.autorotateToLandscapeRight = true;
                UE.Screen.autorotateToPortrait = true; UE.Screen.autorotateToPortraitUpsideDown = false;
                UE.Input.multiTouchEnabled = true;
            }
            UE.Application.runInBackground = true;
            JS.clock = () => UE.Time.realtimeSinceStartupAsDouble;
            JS.log = (s) => UE.Debug.Log(s);
            JS.warn = (s) => UE.Debug.LogWarning(s);
            Engine.onError = (e) => UE.Debug.LogException(e);
            localStorage.backendGet = (k) => UE.PlayerPrefs.HasKey(k) ? UE.PlayerPrefs.GetString(k) : null;
            localStorage.backendSet = (k, v) => { UE.PlayerPrefs.SetString(k, v); if (prefsDirtyAt < 0) prefsDirtyAt = UE.Time.realtimeSinceStartup; };
            localStorage.backendRemove = (k) => { UE.PlayerPrefs.DeleteKey(k); if (prefsDirtyAt < 0) prefsDirtyAt = UE.Time.realtimeSinceStartup; };
            localStorage.backendClear = () => { UE.PlayerPrefs.DeleteAll(); if (prefsDirtyAt < 0) prefsDirtyAt = UE.Time.realtimeSinceStartup; };
            Assets.readBytes = (p) => { var t = UE.Resources.Load<UE.TextAsset>(p); return t != null ? t.bytes : null; };
            Assets.readText = (p) => { var t = UE.Resources.Load<UE.TextAsset>(p); return t != null ? t.text : null; };
            THREE.Platform.decodeImage = DecodeImage;
            // a scene that already has a camera or lights (Unity's SampleScene) would fight with the game's own
            foreach (var c in FindObjectsOfType<UE.Camera>()) c.gameObject.SetActive(false);
            foreach (var l in FindObjectsOfType<UE.Light>()) l.gameObject.SetActive(false);
            foreach (var a in FindObjectsOfType<UE.AudioListener>()) a.enabled = false;
        }

        /// <summary>PNG / JPEG bytes to RGBA, rows top to bottom.</summary>
        static THREE.RawImage DecodeImage(byte[] bytes)
        {
            var tex = new UE.Texture2D(2, 2, UE.TextureFormat.RGBA32, false);
            try
            {
                if (!UE.ImageConversion.LoadImage(tex, bytes, false)) return null;
                int w = tex.width, h = tex.height;
                var px = tex.GetPixels32();
                var rgba = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                {
                    int src = (h - 1 - y) * w, dst = y * w * 4;
                    for (int x = 0; x < w; x++) { var c = px[src + x]; rgba[dst] = c.r; rgba[dst + 1] = c.g; rgba[dst + 2] = c.b; rgba[dst + 3] = c.a; dst += 4; }
                }
                return new THREE.RawImage(w, h, rgba);
            }
            finally { Destroy(tex); }
        }

        void Start()
        {
            try { Program.main(); }
            catch (Exception e) { UE.Debug.LogException(e); }
        }

        void Update()
        {
            Engine.pump();
            if (prefsDirtyAt >= 0 && UE.Time.realtimeSinceStartup - prefsDirtyAt > 3) { prefsDirtyAt = -1; UE.PlayerPrefs.Save(); }
        }
        void OnApplicationQuit() { UE.PlayerPrefs.Save(); }
        void OnApplicationPause(bool paused) { if (paused) UE.PlayerPrefs.Save(); }
    }
}
