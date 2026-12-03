// Starts the UI: one runtime UI Toolkit panel (UIDocument + PanelSettings made in code), the page built from
// Resources/UI/index.html, the style sheet Resources/UI/embervale.uss, and the per-frame work of the DOM layer
// (screen size and media classes, input, animations, canvas uploads, glyph tints). Unity only.
using System;
using System.Collections.Generic;
using UE = UnityEngine;
using UIE = UnityEngine.UIElements;

namespace Embervale
{
    public static class Dom
    {
        /// <summary>The root element of the panel (the UIDocument's container). The page's `html` element is its first child.</summary>
        public static UIE.VisualElement root;
        public static UIE.PanelSettings panelSettings;
        public static UIE.UIDocument uiDocument;
        /// <summary>Screen pixels per CSS pixel (window.devicePixelRatio).</summary>
        public static double scale = 1;
        static bool booted, forcedCoarse, coarseForced;
        static double scaleOverride;
        internal static readonly List<HTMLElement> canvases = new List<HTMLElement>();

        [UE.RuntimeInitializeOnLoadMethod(UE.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            // also runs when the editor enters play mode without reloading scripts
            booted = false; root = null; uiDocument = null; panelSettings = null;
            document.bootHook = boot;
        }

        /// <summary>Build the panel and the page. Safe to call any number of times; call it first thing in Program.main().</summary>
        public static void boot()
        {
            if (booted) return;
            booted = true;
            document.bootHook = boot;
            try { build(); }
            catch (Exception e) { UE.Debug.LogException(e); }
            // whatever happened above, the page must exist so game code does not fall over
            try { document.init(pageMarkup()); } catch (Exception e) { UE.Debug.LogException(e); }
            try
            {
                var html = document.documentElement;
                if (root != null && html.ve.hierarchy.parent != root) root.hierarchy.Insert(0, html.ve);
                stretch(html.ve);
                measure(true);
                DomInput.attach(root);
            }
            catch (Exception e) { UE.Debug.LogException(e); }
            Engine.onUpdate.Add(update);
            Engine.onLateUpdate.Add(lateUpdate);
            UE.Application.quitting += () => DomEvents.dispatch(null, new Event("beforeunload") { cancelable = false });
        }

        static void stretch(UIE.VisualElement v)
        {
            v.style.position = UIE.Position.Absolute;
            v.style.left = 0; v.style.top = 0; v.style.right = 0; v.style.bottom = 0;
        }

        static string pageMarkup()
        {
            var page = UE.Resources.Load<UE.TextAsset>("UI/index");
            if (page == null) { UE.Debug.LogError("Embervale UI: Resources/UI/index.html is missing: the page is empty."); return ""; }
            return page.text;
        }

        static void build()
        {
            // parameters and platform hooks first: the scale may be overridden from the command line
            location.urlHook = () => UE.Application.absoluteURL;
            location.argsHook = () =>
            {
                if (UE.Application.platform == UE.RuntimePlatform.WebGLPlayer) return null;
                try { return Environment.GetCommandLineArgs(); } catch (Exception) { return null; }
            };
            window.openHook = (url) => UE.Application.OpenURL(url);
            navigator.onlineHook = () => UE.Application.internetReachability != UE.NetworkReachability.NotReachable;
            navigator.clipboardHook = (text) => { UE.GUIUtility.systemCopyBuffer = text; };
            navigator.agent = "Embervale/Unity " + UE.Application.unityVersion + " (" + UE.Application.platform + ")";
            string so = location.param("uiscale");
            if (!string.IsNullOrEmpty(so)) { double v = JS.parseFloat(so); if (!double.IsNaN(v) && v >= 0.5 && v <= 4) scaleOverride = v; }
            if (location.has("coarse")) { coarseForced = true; forcedCoarse = location.param("coarse") != "0"; }

            var go = new UE.GameObject("Embervale UI");
            UE.Object.DontDestroyOnLoad(go);
            go.SetActive(false); // so the UIDocument first wakes up with its panel settings in place
            panelSettings = UE.ScriptableObject.CreateInstance<UIE.PanelSettings>();
            panelSettings.name = "Embervale Panel";
            var theme = UE.Resources.Load<UIE.ThemeStyleSheet>("UI/EmbervaleTheme");
            if (theme != null) panelSettings.themeStyleSheet = theme;
            else UE.Debug.LogWarning("Embervale UI: Resources/UI/EmbervaleTheme.tss did not load; text boxes and scroll bars may look wrong.");
            scale = pickScale();
            panelSettings.scaleMode = UIE.PanelScaleMode.ConstantPixelSize;
            panelSettings.scale = (float)scale;
            panelSettings.sortingOrder = 100;
            uiDocument = go.AddComponent<UIE.UIDocument>();
            uiDocument.panelSettings = panelSettings;
            go.AddComponent<DomHost>();
            go.SetActive(true);
            root = uiDocument.rootVisualElement;
            if (root == null)
            {
                UE.Debug.LogError("Embervale UI: the UIDocument gave no root element; the interface will not show.");
                root = new UIE.VisualElement();
            }
            stretch(root);
            root.pickingMode = UIE.PickingMode.Ignore;
            var sheet = UE.Resources.Load<UIE.StyleSheet>("UI/embervale");
            if (sheet != null) root.styleSheets.Add(sheet);
            else UE.Debug.LogError("Embervale UI: Resources/UI/embervale.uss did not load: the interface will have no styling.");
        }

        /// <summary>1 on a normal screen; 1.5 from about 140 dpi; whole multiples from about 170 dpi (2x on a dense laptop, 3x on a phone).</summary>
        static double pickScale()
        {
            if (scaleOverride > 0) return scaleOverride;
            double dpi = 0;
            try { dpi = UE.Screen.dpi; } catch (Exception) { }
            double r = dpi > 0 ? dpi / 96.0 : 1;
            if (UE.Application.isMobilePlatform && dpi > 0) r = dpi / 160.0; // phones: CSS pixels are about 160 per inch
            if (r >= 1.75) return System.Math.Min(4, System.Math.Round(r));
            if (r >= 1.4) return 1.5;
            return 1;
        }

        /// <summary>Force the touch layout on or off (the `(pointer: coarse)` media query). Default: on for phone / tablet builds.</summary>
        public static void setCoarse(bool on) { coarseForced = true; forcedCoarse = on; measure(true); }

        static int lastW = -1, lastH = -1; static double lastScale; static bool lastCoarse;
        /// <summary>Screen size → window.innerWidth/innerHeight, the media classes on the root element, and `resize`.</summary>
        static void measure(bool force)
        {
            int w = UE.Screen.width, h = UE.Screen.height;
            double s = pickScale();
            bool coarse = coarseForced ? forcedCoarse : UE.Application.isMobilePlatform;
            if (!force && w == lastW && h == lastH && s == lastScale && coarse == lastCoarse) return;
            bool first = lastW < 0;
            lastW = w; lastH = h; lastScale = s; lastCoarse = coarse;
            if (s != scale || first) { scale = s; if (panelSettings != null) panelSettings.scale = (float)s; }
            window.scale = scale;
            window.width = System.Math.Max(1, w / scale);
            window.height = System.Math.Max(1, h / scale);
            window.coarse = coarse;
            double W = window.width, H = window.height;
            var c = document.documentElement.classList;
            c.toggle("coarse", coarse);
            c.toggle("landscape", W > H);
            c.toggle("portrait", W <= H);
            c.toggle("narrow", W <= 620);                                   // (max-width: 620px)
            c.toggle("short", H <= 480);                                    // (max-height: 480px)
            c.toggle("vshort", H <= 430);                                   // (max-height: 430px)
            c.toggle("wide", W >= 900 && H >= 540);                         // (min-width: 900px) and (min-height: 540px)
            c.toggle("mid", (W >= 621 && W <= 899) || (W >= 621 && H <= 539));
            c.toggle("tall", W / H <= 1);                                   // (max-aspect-ratio: 1/1)
            if (!first) DomEvents.dispatch(null, new Event("resize") { bubbles = false, cancelable = false });
        }

        static void update()
        {
            measure(false);
            DomInput.update();
        }
        static void lateUpdate()
        {
            DomAnim.tick();
            for (int i = canvases.Count - 1; i >= 0; i--)
            {
                try { canvases[i].uploadCanvas(); } catch (Exception e) { UE.Debug.LogException(e); }
            }
            DomIcons.tint();
        }

        /// <summary>Escape text for use inside innerHTML or an attribute value.</summary>
        public static string esc(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOfAny(ESC) < 0) return s;
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");
        }
        static readonly char[] ESC = { '&', '<', '>', '"', '\'' };

        // The map's CSS filter: saturate(0.5) sepia(0.45) brightness(0.82) contrast(1.15), as one colour matrix on sRGB values.
        static float[] fm; static float fo;
        static void buildFilter()
        {
            double s = 0.5, t = 1 - 0.45, b = 0.82, c = 1.15;
            double[] sat =
            {
                0.213 + 0.787 * s, 0.715 - 0.715 * s, 0.072 - 0.072 * s,
                0.213 - 0.213 * s, 0.715 + 0.285 * s, 0.072 - 0.072 * s,
                0.213 - 0.213 * s, 0.715 - 0.715 * s, 0.072 + 0.928 * s,
            };
            double[] sep =
            {
                0.393 + 0.607 * t, 0.769 - 0.769 * t, 0.189 - 0.189 * t,
                0.349 - 0.349 * t, 0.686 + 0.314 * t, 0.168 - 0.168 * t,
                0.272 - 0.272 * t, 0.534 - 0.534 * t, 0.131 + 0.869 * t,
            };
            fm = new float[9];
            for (int r = 0; r < 3; r++)
                for (int k = 0; k < 3; k++)
                {
                    double v = 0;
                    for (int j = 0; j < 3; j++) v += sep[r * 3 + j] * sat[j * 3 + k];
                    fm[r * 3 + k] = (float)(v * b * c);
                }
            fo = (float)(0.5 * (1 - c) * 255);
        }
        internal static void mapFilter(byte r, byte g, byte b, out byte or, out byte og, out byte ob)
        {
            if (fm == null) buildFilter();
            float x = fm[0] * r + fm[1] * g + fm[2] * b + fo, y = fm[3] * r + fm[4] * g + fm[5] * b + fo, z = fm[6] * r + fm[7] * g + fm[8] * b + fo;
            or = (byte)(x < 0 ? 0 : x > 255 ? 255 : x); og = (byte)(y < 0 ? 0 : y > 255 ? 255 : y); ob = (byte)(z < 0 ? 0 : z > 255 ? 255 : z);
        }
    }

    /// <summary>Hears about focus and pause from Unity (browser: window blur/focus, document visibilitychange).</summary>
    public class DomHost : UE.MonoBehaviour
    {
        void OnApplicationFocus(bool focus)
        {
            if (window.focused == focus) return;
            window.focused = focus;
            if (!focus) DomInput.releaseAll();
            DomEvents.dispatch(null, new Event(focus ? "focus" : "blur") { bubbles = false, cancelable = false });
        }
        void OnApplicationPause(bool paused)
        {
            if (window.visible == !paused) return;
            window.visible = !paused;
            DomEvents.dispatch(null, new Event("visibilitychange") { cancelable = false });
        }
    }
}
