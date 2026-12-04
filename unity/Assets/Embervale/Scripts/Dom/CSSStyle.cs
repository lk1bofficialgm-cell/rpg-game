// el.style: inline styles with CSS strings in, as the web code writes them. This file keeps the values (pure C#);
// HTMLElementView.cs turns them into UI Toolkit styles.
using System;
using System.Collections.Generic;
using System.Text;

namespace Embervale
{
    public sealed partial class CSSStyleDeclaration
    {
        internal readonly HTMLElement owner;
        Dictionary<string, string> props;
        internal CSSStyleDeclaration(HTMLElement owner) { this.owner = owner; }

        string get(string p)
        {
            if (props == null) return "";
            string v; return props.TryGetValue(p, out v) ? v : "";
        }
        void set(string p, string v)
        {
            if (v == null) v = "";
            // a value set through a fast path (setTranslate, setOpacity…) is not in `props`: never skip over it
            bool wasFast = false;
            if (p == "transform" && fastTransform) { fastTransform = false; wasFast = true; }
            else if (p == "opacity" && fastOpacity) { fastOpacity = false; wasFast = true; }
            else if (p == "width" && fastW) { fastW = false; wasFast = true; }
            else if (p == "height" && fastH) { fastH = false; wasFast = true; }
            if (props == null) { if (v.Length == 0 && !wasFast) return; props = new Dictionary<string, string>(); }
            string old;
            if (props.TryGetValue(p, out old)) { if (!wasFast && (ReferenceEquals(old, v) || old == v)) return; }
            else if (v.Length == 0 && !wasFast) return;
            if (v.Length == 0) props.Remove(p); else props[p] = v;
            applyView(p, v);
        }

        // The properties main.ts sets, plus their close relatives. Values are CSS text: "37%", "12px", "none", "".
        public string width { get { return get("width"); } set { set("width", value); } }
        public string height { get { return get("height"); } set { set("height", value); } }
        public string minWidth { get { return get("min-width"); } set { set("min-width", value); } }
        public string minHeight { get { return get("min-height"); } set { set("min-height", value); } }
        public string maxWidth { get { return get("max-width"); } set { set("max-width", value); } }
        public string maxHeight { get { return get("max-height"); } set { set("max-height", value); } }
        public string left { get { return get("left"); } set { set("left", value); } }
        public string top { get { return get("top"); } set { set("top", value); } }
        public string right { get { return get("right"); } set { set("right", value); } }
        public string bottom { get { return get("bottom"); } set { set("bottom", value); } }
        /// <summary>"none" hides; "" gives the style sheet's value back; anything else ("block", "flex", "grid") shows.</summary>
        public string display { get { return get("display"); } set { set("display", value); } }
        /// <summary>"visible" | "hidden" | "".</summary>
        public string visibility { get { return get("visibility"); } set { set("visibility", value); } }
        public string opacity { get { return fastOpacity ? JS.str(opacityNow) : get("opacity"); } set { set("opacity", value); } }
        /// <summary>
        /// translate(…) translateX/Y(…) scale(…) rotate(…) in any mix; px and % for translate, rad / deg / turn
        /// for rotate. "" clears. For per-frame use prefer setTranslate (no text to build or read).
        /// </summary>
        public string transform { get { return fastTransform ? transformText() : get("transform"); } set { set("transform", value); } }
        public string background { get { return get("background"); } set { set("background", value); } }
        public string backgroundColor { get { return get("background"); } set { set("background", value); } }
        public string color { get { return get("color"); } set { set("color", value); } }
        public string borderColor { get { return get("border-color"); } set { set("border-color", value); } }
        public string fontSize { get { return get("font-size"); } set { set("font-size", value); } }
        public string marginLeft { get { return get("margin-left"); } set { set("margin-left", value); } }
        public string marginTop { get { return get("margin-top"); } set { set("margin-top", value); } }
        public string marginRight { get { return get("margin-right"); } set { set("margin-right", value); } }
        public string marginBottom { get { return get("margin-bottom"); } set { set("margin-bottom", value); } }
        /// <summary>Kept but not shown: the mouse cursor does not change shape in this port.</summary>
        public string cursor { get { return get("cursor"); } set { set("cursor", value); } }
        /// <summary>"none" lets clicks fall through this element, "auto" catches them, "" follows the style sheet.</summary>
        public string pointerEvents { get { return get("pointer-events"); } set { set("pointer-events", value); } }
        public string zIndex { get { return get("z-index"); } set { set("z-index", value); } }
        public string transition { get { return get("transition"); } set { set("transition", value); } }
        public string animation { get { return get("animation"); } set { set("animation", value); } }

        /// <summary>Any property by its CSS name ("width", "--cuts"…).</summary>
        public string this[string cssName] { get { return get(cssName); } set { set(cssName, value); } }
        /// <summary>CSS name in, e.g. setProperty("--qa", "1.2rad") or setProperty("width", "50%").</summary>
        public void setProperty(string name, string value) { set(name, value); }
        /// <summary>A custom property that is an angle in radians or a plain number, without building text: setProperty("--qa", -ang).</summary>
        public void setProperty(string name, double value)
        {
            if (numbers == null) numbers = new Dictionary<string, double>();
            double old;
            if (numbers.TryGetValue(name, out old) && old == value) return;
            numbers[name] = value;
            applyNumber(name, value);
        }
        Dictionary<string, double> numbers;
        public string getPropertyValue(string name)
        {
            double n;
            if (numbers != null && numbers.TryGetValue(name, out n)) return JS.str(n);
            return get(name);
        }
        public string removeProperty(string name) { string old = get(name); set(name, ""); if (numbers != null) numbers.Remove(name); return old; }

        /// <summary>The whole inline style as text ("width:50%;--cuts:20"). Setting replaces everything.</summary>
        public string cssText
        {
            get
            {
                if (props == null) return "";
                var sb = new StringBuilder();
                foreach (var kv in props) { if (sb.Length > 0) sb.Append(';'); sb.Append(kv.Key).Append(':').Append(kv.Value); }
                return sb.ToString();
            }
            set
            {
                if (props != null) { var old = new List<string>(props.Keys); foreach (var k in old) set(k, ""); }
                if (string.IsNullOrEmpty(value)) return;
                foreach (var decl in value.Split(';'))
                {
                    int c = decl.IndexOf(':');
                    if (c <= 0) continue;
                    string name = decl.Substring(0, c).Trim();
                    if (!name.StartsWith("--", StringComparison.Ordinal)) name = name.ToLowerInvariant();
                    set(name, decl.Substring(c + 1).Trim());
                }
            }
        }

        // ---- fast paths for code that runs every frame (no strings, no garbage) ----
        internal bool fastTransform, fastOpacity;
        internal double tX, tY, tPctX, tPctY, tScale = 1, tRotate, opacityNow = 1;
        /// <summary>
        /// The same as `transform = "translate(xpx, ypx) translate(pctX%, pctY%) scale(scale)"`.
        /// Name tags: setTranslate(sx, sy, -50, -100). Damage numbers: setTranslate(x, y, -50, -50, scale).
        /// </summary>
        public void setTranslate(double x, double y, double pctX = 0, double pctY = 0, double scale = 1)
        {
            if (fastTransform && x == tX && y == tY && pctX == tPctX && pctY == tPctY && scale == tScale && tRotate == 0) return;
            fastTransform = true;
            tX = x; tY = y; tPctX = pctX; tPctY = pctY; tScale = scale; tRotate = 0;
            if (props != null) props.Remove("transform");
            applyTransform();
        }
        /// <summary>The same as `opacity = String(v)`.</summary>
        public void setOpacity(double v)
        {
            if (fastOpacity && v == opacityNow) return;
            fastOpacity = true; opacityNow = v;
            if (props != null) props.Remove("opacity");
            applyOpacity(v);
        }
        /// <summary>The same as `width = `${pct}%``.</summary>
        public void setWidthPercent(double pct)
        {
            if (fastW && pct == wPct) return;
            fastW = true; wPct = pct;
            if (props != null) props.Remove("width");
            applyPercent(true, pct);
        }
        /// <summary>The same as `height = `${pct}%``.</summary>
        public void setHeightPercent(double pct)
        {
            if (fastH && pct == hPct) return;
            fastH = true; hPct = pct;
            if (props != null) props.Remove("height");
            applyPercent(false, pct);
        }
        bool fastW, fastH; double wPct, hPct;
        /// <summary>The same as `display = shown ? "block" : "none"`.</summary>
        public void setDisplay(bool shown) { display = shown ? "block" : "none"; }

        string transformText()
        {
            var sb = new StringBuilder();
            sb.Append("translate(").Append(JS.str(tX)).Append("px, ").Append(JS.str(tY)).Append("px)");
            if (tPctX != 0 || tPctY != 0) sb.Append(" translate(").Append(JS.str(tPctX)).Append("%, ").Append(JS.str(tPctY)).Append("%)");
            if (tScale != 1) sb.Append(" scale(").Append(JS.str(tScale)).Append(')');
            return sb.ToString();
        }

        /// <summary>Read a transform string into the numbers above. Returns false for "" / "none".</summary>
        internal bool parseTransform(string s)
        {
            tX = tY = tPctX = tPctY = tRotate = 0; tScale = 1;
            if (string.IsNullOrEmpty(s) || s == "none") return false;
            int i = 0;
            while (i < s.Length)
            {
                int open = s.IndexOf('(', i); if (open < 0) break;
                int close = s.IndexOf(')', open); if (close < 0) break;
                string fn = s.Substring(i, open - i).Trim().ToLowerInvariant();
                string[] args = s.Substring(open + 1, close - open - 1).Split(',');
                i = close + 1;
                switch (fn)
                {
                    case "translate": addLen(args[0], true); if (args.Length > 1) addLen(args[1], false); break;
                    case "translatex": addLen(args[0], true); break;
                    case "translatey": addLen(args[0], false); break;
                    case "scale": { double v = JS.parseFloat(args[0].Trim()); if (!double.IsNaN(v)) tScale *= v; break; }
                    case "rotate": tRotate += angle(args[0]); break;
                }
            }
            return true;
        }
        void addLen(string a, bool x)
        {
            a = a.Trim();
            bool pct = a.EndsWith("%", StringComparison.Ordinal);
            double v = JS.parseFloat(pct ? a.Substring(0, a.Length - 1) : a.EndsWith("px", StringComparison.Ordinal) ? a.Substring(0, a.Length - 2) : a);
            if (double.IsNaN(v)) return;
            if (pct) { if (x) tPctX += v; else tPctY += v; } else { if (x) tX += v; else tY += v; }
        }
        /// <summary>CSS angle text to radians.</summary>
        internal static double angle(string a)
        {
            a = a.Trim().ToLowerInvariant();
            double k = 1; string num = a;
            if (a.EndsWith("rad", StringComparison.Ordinal)) num = a.Substring(0, a.Length - 3);
            else if (a.EndsWith("deg", StringComparison.Ordinal)) { num = a.Substring(0, a.Length - 3); k = System.Math.PI / 180; }
            else if (a.EndsWith("turn", StringComparison.Ordinal)) { num = a.Substring(0, a.Length - 4); k = System.Math.PI * 2; }
            double v = JS.parseFloat(num);
            return double.IsNaN(v) ? 0 : v * k;
        }

        // hooks into the UI Toolkit side
        partial void applyView(string prop, string value);
        partial void applyNumber(string name, double value);
        partial void applyTransform();
        partial void applyOpacity(double v);
        partial void applyPercent(bool width, double pct);
    }
}
