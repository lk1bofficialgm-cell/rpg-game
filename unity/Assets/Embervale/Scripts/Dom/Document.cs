// The browser globals the ported game uses: document, window, location, navigator.
// Lower-case static classes so game code reads like the TypeScript. Pure C#: Dom.cs (the Unity side) fills in
// the screen size, the query string and the platform hooks.
using System;
using System.Collections.Generic;

namespace Embervale
{
    public static class document
    {
        static HTMLElement _root, _body;
        static readonly Dictionary<string, HTMLElement> byId = new Dictionary<string, HTMLElement>();
        /// <summary>Set by the Unity side: builds the page the first time anything touches the DOM.</summary>
        internal static Action bootHook;
        static bool booting;
        internal static void ensure()
        {
            if (_root != null || booting) return;
            booting = true;
            try
            {
                if (bootHook != null) bootHook();
                if (_root == null) init(null);
            }
            finally { booting = false; }
        }
        /// <summary>Make the empty page (html + body) and fill the body from markup. Called once by Dom.boot().</summary>
        internal static void init(string bodyHtml)
        {
            if (_root != null) return;
            var html = new HTMLElement("html");
            var body = new HTMLElement("body");
            _root = html; _body = body;
            html.built = true;
            html.connect();
            html.append(body);
            if (!string.IsNullOrEmpty(bodyHtml)) body.innerHTML = bodyHtml;
        }

        /// <summary>The root element (`html`). Media classes (coarse, narrow, short, wide…) and dataset live here.</summary>
        public static HTMLElement documentElement { get { ensure(); return _root; } }
        public static HTMLElement body { get { ensure(); return _body; } }
        public static HTMLElement head { get { ensure(); return _root; } }
        public static string title = "Embervale RPG";

        internal static void registerId(HTMLElement e) { byId[e.id] = e; }
        internal static void unregisterId(HTMLElement e)
        {
            HTMLElement cur;
            if (byId.TryGetValue(e.id, out cur) && cur == e) byId.Remove(e.id);
        }
        /// <summary>The element with this id, or null.</summary>
        public static HTMLElement getElementById(string id)
        {
            ensure();
            HTMLElement e;
            if (byId.TryGetValue(id, out e) && e.connected && e.id == id) return e;
            // two elements shared the id and the registered one left: look again
            e = id.Length > 0 && id.IndexOfAny(SPECIAL) < 0 ? _root.querySelector("#" + id) : null;
            if (e != null) byId[id] = e;
            return e;
        }
        static readonly char[] SPECIAL = { ' ', '.', '#', '[', ']', ':', '>', '+', ',', '(', ')', '\'', '"' };

        /// <summary>A new detached element. input / select / button tags give HTMLInputElement / HTMLSelectElement / HTMLButtonElement.</summary>
        public static HTMLElement createElement(string tag)
        {
            tag = tag.ToLowerInvariant();
            if (tag == "input") return new HTMLInputElement();
            if (tag == "select") return new HTMLSelectElement();
            if (tag == "button") return new HTMLButtonElement();
            return new HTMLElement(tag);
        }
        public static HTMLElement querySelector(string selector)
        {
            ensure();
            if (_root.matches(selector)) return _root;
            return _root.querySelector(selector);
        }
        public static List<HTMLElement> querySelectorAll(string selector)
        {
            ensure();
            var l = _root.querySelectorAll(selector);
            if (_root.matches(selector)) l.Insert(0, _root);
            return l;
        }

        internal static HTMLElement focused;
        /// <summary>The element that has keyboard focus; document.body when nothing has.</summary>
        public static HTMLElement activeElement { get { ensure(); return focused != null && focused.connected ? focused : _body; } }
        public static bool hasFocus() { return window.focused; }
        /// <summary>True while the game window is hidden or in the background (browser tab hidden).</summary>
        public static bool hidden { get { return !window.visible; } }
        public static string visibilityState { get { return window.visible ? "visible" : "hidden"; } }

        /// <summary>Events that reach the document: everything that bubbles, plus "visibilitychange".</summary>
        public static void addEventListener(string type, Action<Event> fn) { DomEvents.documentTarget.addEventListener(type, fn); }
        public static void addEventListener(string type, Action fn) { DomEvents.documentTarget.addEventListener(type, fn); }
        public static void removeEventListener(string type, Action<Event> fn) { DomEvents.documentTarget.removeEventListener(type, fn); }
        public static void removeEventListener(string type, Action fn) { DomEvents.documentTarget.removeEventListener(type, fn); }
    }

    public sealed class MediaQueryList
    {
        public string media; public bool matches;
    }

    public static class window
    {
        // Filled in by Dom.cs every frame. CSS pixels: screen pixels divided by the UI scale.
        internal static double width = 1280, height = 720, scale = 1;
        internal static bool coarse, focused = true, visible = true;
        /// <summary>Set by the Unity side: opens a web page / quits or reloads.</summary>
        internal static Action<string> openHook;

        public static double innerWidth { get { document.ensure(); return width; } }
        public static double innerHeight { get { document.ensure(); return height; } }
        /// <summary>The UI scale: how many screen pixels one CSS pixel covers (1 on a normal screen, 2 on a dense one).</summary>
        public static double devicePixelRatio { get { document.ensure(); return scale; } }

        /// <summary>
        /// Window events: keydown, keyup, resize, blur, focus, beforeunload, and every element event that bubbles
        /// up (pointerdown, pointermove, pointerup, pointercancel, wheel, click, contextmenu, input, change).
        /// </summary>
        public static void addEventListener(string type, Action<Event> fn) { DomEvents.windowTarget.addEventListener(type, fn); }
        public static void addEventListener(string type, Action fn) { DomEvents.windowTarget.addEventListener(type, fn); }
        public static void removeEventListener(string type, Action<Event> fn) { DomEvents.windowTarget.removeEventListener(type, fn); }
        public static void removeEventListener(string type, Action fn) { DomEvents.windowTarget.removeEventListener(type, fn); }
        public static bool dispatchEvent(Event e) { return DomEvents.dispatch(null, e); }

        /// <summary>
        /// Understands the queries the game and its style sheet use: (pointer: coarse|fine), (hover: hover|none),
        /// (orientation: portrait|landscape), (min-width / max-width / min-height / max-height: Npx),
        /// (max-aspect-ratio: a/b), (prefers-reduced-motion: reduce) [always false], joined with `and` and commas.
        /// The result is a snapshot: ask again after a resize.
        /// </summary>
        public static MediaQueryList matchMedia(string query)
        {
            document.ensure();
            bool any = false;
            foreach (var alt in query.Split(','))
            {
                bool all = true; int found = 0;
                int i = 0;
                while (i < alt.Length)
                {
                    int a = alt.IndexOf('(', i); if (a < 0) break;
                    int b = alt.IndexOf(')', a); if (b < 0) break;
                    i = b + 1; found++;
                    if (!feature(alt.Substring(a + 1, b - a - 1))) all = false;
                }
                if (all && found > 0) any = true;
            }
            return new MediaQueryList { media = query, matches = any };
        }
        static bool feature(string f)
        {
            int c = f.IndexOf(':');
            string name = (c < 0 ? f : f.Substring(0, c)).Trim().ToLowerInvariant();
            string val = c < 0 ? "" : f.Substring(c + 1).Trim().ToLowerInvariant();
            switch (name)
            {
                case "pointer": case "any-pointer": return val == "coarse" ? coarse : val == "fine" ? !coarse : false;
                case "hover": case "any-hover": return val == "hover" ? !coarse : coarse;
                case "orientation": return val == "portrait" ? height >= width : width > height;
                case "min-width": return width >= px(val);
                case "max-width": return width <= px(val);
                case "min-height": return height >= px(val);
                case "max-height": return height <= px(val);
                case "max-aspect-ratio": return width / System.Math.Max(1, height) <= ratio(val);
                case "min-aspect-ratio": return width / System.Math.Max(1, height) >= ratio(val);
            }
            return false;
        }
        static double px(string v) { double n = JS.parseFloat(v.Replace("px", "").Trim()); return double.IsNaN(n) ? 0 : n; }
        static double ratio(string v)
        {
            int s = v.IndexOf('/');
            if (s < 0) return px(v);
            return px(v.Substring(0, s)) / System.Math.Max(1e-9, px(v.Substring(s + 1)));
        }

        // timers and frames, so `window.setTimeout(…)` also compiles (PORTING.md prefers Engine.* directly)
        public static int requestAnimationFrame(Action<double> fn) { return Engine.requestAnimationFrame(fn); }
        public static int setTimeout(Action fn, double ms = 0) { return Engine.setTimeout(fn, ms); }
        public static int setInterval(Action fn, double ms) { return Engine.setInterval(fn, ms); }
        public static void clearTimeout(int id) { Engine.clearTimeout(id); }
        public static void clearInterval(int id) { Engine.clearInterval(id); }
        /// <summary>Open a web address in the system browser (a new tab on WebGL).</summary>
        public static void open(string url) { if (openHook != null) openHook(url); }
        public static void scrollTo(double x, double y) { }
    }

    /// <summary>
    /// The page address. On desktop the "query string" is the command line: `Embervale.exe --look=old --bot --api=http://…`
    /// (also accepted: `-look=old`, `look=old`). In a WebGL build it is the real `?look=old&amp;bot` of the page URL.
    /// </summary>
    public static class location
    {
        static Dictionary<string, string> query;
        /// <summary>Set by the Unity side.</summary>
        internal static Func<string> urlHook; internal static Func<string[]> argsHook; internal static Action reloadHook;
        internal static void reset() { query = null; }
        static Dictionary<string, string> q
        {
            get
            {
                if (query != null) return query;
                document.ensure();
                var d = new Dictionary<string, string>();
                try
                {
                    string url = urlHook != null ? urlHook() : null;
                    if (!string.IsNullOrEmpty(url))
                    {
                        int qm = url.IndexOf('?');
                        if (qm >= 0)
                        {
                            string s = url.Substring(qm + 1);
                            int hash = s.IndexOf('#'); if (hash >= 0) s = s.Substring(0, hash);
                            foreach (var part in s.Split('&'))
                            {
                                if (part.Length == 0) continue;
                                int eq = part.IndexOf('=');
                                string k = Uri.UnescapeDataString((eq < 0 ? part : part.Substring(0, eq)).Replace('+', ' '));
                                string v = eq < 0 ? "" : Uri.UnescapeDataString(part.Substring(eq + 1).Replace('+', ' '));
                                if (!d.ContainsKey(k)) d[k] = v;
                            }
                        }
                    }
                    string[] args = argsHook != null ? argsHook() : null;
                    if (args != null)
                        for (int i = 1; i < args.Length; i++)
                        {
                            string a = args[i];
                            if (string.IsNullOrEmpty(a)) continue;
                            bool dashed = a[0] == '-';
                            a = a.TrimStart('-');
                            int eq = a.IndexOf('=');
                            if (eq < 0 && !dashed) continue; // a bare word is not ours
                            string k = eq < 0 ? a : a.Substring(0, eq), v = eq < 0 ? "" : a.Substring(eq + 1);
                            if (k.Length > 0 && !d.ContainsKey(k)) d[k] = v;
                        }
                }
                catch (Exception e) { JS.warn("location: could not read the parameters: " + e.Message); }
                query = d;
                return d;
            }
        }
        /// <summary>`new URLSearchParams(location.search).get(name)`: the value, "" for a bare flag, null when absent.</summary>
        public static string param(string name) { string v; return q.TryGetValue(name, out v) ? v : null; }
        /// <summary>`new URLSearchParams(location.search).has(name)`</summary>
        public static bool has(string name) { return q.ContainsKey(name); }
        /// <summary>Every parameter (for code that walked URLSearchParams).</summary>
        public static IEnumerable<KeyValuePair<string, string>> entries { get { return q; } }
        public static string search
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                foreach (var kv in q) { sb.Append(sb.Length == 0 ? '?' : '&').Append(Uri.EscapeDataString(kv.Key)); if (kv.Value.Length > 0) sb.Append('=').Append(Uri.EscapeDataString(kv.Value)); }
                return sb.ToString();
            }
        }
        public static string href { get { string u = urlHook != null ? urlHook() : null; return string.IsNullOrEmpty(u) ? "app://embervale/" + search : u; } }
        public static string hash { get { string u = href; int h = u.IndexOf('#'); return h < 0 ? "" : u.Substring(h); } }
        /// <summary>
        /// Web: load the page again. Here: the hook the game sets with `location.onReload = …` (main.ts uses reload
        /// for "quit to title"); without one a warning is logged.
        /// </summary>
        public static Action onReload;
        public static void reload()
        {
            if (onReload != null) onReload();
            else if (reloadHook != null) reloadHook();
            else JS.warn("location.reload(): nothing to do (set location.onReload)");
        }
    }

    public static class navigator
    {
        internal static string agent = "Embervale/Unity";
        internal static Func<bool> onlineHook; internal static Action<string> clipboardHook;
        public static string userAgent { get { return agent; } }
        public static int maxTouchPoints { get { document.ensure(); return window.coarse ? 5 : 0; } }
        public static bool onLine { get { return onlineHook == null || onlineHook(); } }
        public static string language = "en";
        /// <summary>No rumble on desktop or WebGL: does nothing and says so.</summary>
        public static bool vibrate(double ms) { return false; }
        public static class clipboard
        {
            public static void writeText(string text) { if (clipboardHook != null) clipboardHook(text); }
        }
    }
}
