using UnityEngine;

namespace Embervale
{
    /// <summary>Player options (graphics, mouse, sound), kept in PlayerPrefs and changed from the pause screen.</summary>
    public static class Settings
    {
        public static int Quality = 2;           // 0 low, 1 medium, 2 high
        public static float Sensitivity = 1f;    // 0.3 .. 2.5
        public static bool InvertY;
        public static float Music = 1f, Sound = 1f;

        public static readonly string[] QualityNames = { "Low", "Medium", "High" };
        public const int Rows = 5;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { Quality = 2; Sensitivity = 1f; InvertY = false; Music = Sound = 1f; }

        public static void Load()
        {
            // phones and the web build start on medium; desktops on high
            int guess = Application.isMobilePlatform ? 0 : Application.platform == RuntimePlatform.WebGLPlayer ? 1 : 2;
            Quality = Mathf.Clamp(PlayerPrefs.GetInt("ev.quality", guess), 0, 2);
            Sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat("ev.sens", 1f), 0.3f, 2.5f);
            InvertY = PlayerPrefs.GetInt("ev.invert", 0) == 1;
            Music = Mathf.Clamp01(PlayerPrefs.GetFloat("ev.music", 1f));
            Sound = Mathf.Clamp01(PlayerPrefs.GetFloat("ev.sound", 1f));
        }

        public static void Save()
        {
            PlayerPrefs.SetInt("ev.quality", Quality);
            PlayerPrefs.SetFloat("ev.sens", Sensitivity);
            PlayerPrefs.SetInt("ev.invert", InvertY ? 1 : 0);
            PlayerPrefs.SetFloat("ev.music", Music);
            PlayerPrefs.SetFloat("ev.sound", Sound);
            PlayerPrefs.Save();
        }

        public static void Apply()
        {
            GameInput.MouseSensitivity = 0.11f * Sensitivity;
            GameInput.StickSensitivity = 170f * Sensitivity;
            GameInput.InvertY = InvertY;
            Sfx.MusicVolume = 0.55f * Music;
            Sfx.SoundVolume = Sound;
            Gfx.ApplyQuality(Quality);
        }

        /// <summary>change one row by -1 or +1</summary>
        public static void Change(int row, int dir)
        {
            switch (row)
            {
                case 0: Quality = Mathf.Clamp(Quality + dir, 0, 2); break;
                case 1: Sensitivity = Mathf.Clamp(Mathf.Round((Sensitivity + dir * 0.1f) * 10f) / 10f, 0.3f, 2.5f); break;
                case 2: InvertY = !InvertY; break;
                case 3: Music = Mathf.Clamp01(Mathf.Round((Music + dir * 0.1f) * 10f) / 10f); break;
                case 4: Sound = Mathf.Clamp01(Mathf.Round((Sound + dir * 0.1f) * 10f) / 10f); break;
            }
            Apply();
            Save();
        }

        /// <summary>the settings list as two columns (names, values) with the selected row lit</summary>
        public static void Text(int selected, out string names, out string values)
        {
            string[] n = { "Graphics", "Mouse speed", "Invert camera", "Music", "Sounds" };
            string[] v =
            {
                QualityNames[Quality],
                Sensitivity.ToString("0.0"),
                InvertY ? "On" : "Off",
                Mathf.RoundToInt(Music * 100f) + "%",
                Mathf.RoundToInt(Sound * 100f) + "%",
            };
            var a = new System.Text.StringBuilder();
            var b = new System.Text.StringBuilder();
            for (int i = 0; i < Rows; i++)
            {
                string col = i == selected ? "#f3c06a" : "#b8ab95";
                a.Append("<color=" + col + ">" + (i == selected ? "<b>" + n[i] + "</b>" : n[i]) + "</color>\n");
                b.Append("<color=" + col + ">" + (i == selected ? "<b>\u2039  " + v[i] + "  \u203a</b>" : v[i]) + "</color>\n");
            }
            names = a.ToString(); values = b.ToString();
        }
    }
}
