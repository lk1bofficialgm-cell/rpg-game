// The @keyframes animations of style.css, played by hand: USS has transitions but no keyframes and no steps().
// Each animation is a small function of progress (0..1, already cut into the CSS steps) that sets inline styles
// on the element; when it ends the inline values are removed again so the style sheet shows through.
//   stamp     toast drops in        from { transform: translateX(-50%) translateY(-8px); opacity: 0 }
//   hit       hurt frame            from { opacity: 1 } to { opacity: 0 }
//   bars      letterbox bars grow   from { height: 0 }
//   caption   intro caption         0% 0 → 15% 1 → 70% 1 → 100% 0 (stays at 0: `forwards`)
//   stampin   panels drop in        from { transform: translateY(6px); opacity: 0 }
//   nudge     "continue" arrow      50% { transform: translateY(3px) }   (loops)
//   band      end-screen band       clip-path inset(50% 0) → inset(0): shown as a vertical scale 0 → 1
// Unity only.
using System;
using System.Collections.Generic;
using UE = UnityEngine;
using UIE = UnityEngine.UIElements;

namespace Embervale
{
    public static class DomAnim
    {
        sealed class Run { public UIE.VisualElement v; public DomCss.Anim a; public double start; }
        static readonly List<Run> runs = new List<Run>();

        public static void start(UIE.VisualElement v, DomCss.Anim a)
        {
            if (v == null || a == null) return;
            stop(v);
            var r = new Run { v = v, a = a, start = JS.now() };
            runs.Add(r);
            apply(r, 0);
        }
        public static void stop(UIE.VisualElement v)
        {
            for (int i = runs.Count - 1; i >= 0; i--)
                if (runs[i].v == v) { clear(runs[i], false); runs.RemoveAt(i); }
        }

        /// <summary>Once per frame.</summary>
        internal static void tick()
        {
            if (runs.Count == 0) return;
            double now = JS.now();
            for (int i = runs.Count - 1; i >= 0; i--)
            {
                var r = runs[i];
                double p = (now - r.start) / (r.a.duration * 1000);
                if (r.a.infinite)
                {
                    if (r.v.panel == null && now - r.start > 2000) { runs.RemoveAt(i); continue; }
                    apply(r, p - System.Math.Floor(p));
                    continue;
                }
                if (p >= 1) { clear(r, r.a.forwards); runs.RemoveAt(i); continue; }
                apply(r, p);
            }
        }

        static void apply(Run r, double p)
        {
            var s = r.v.style;
            int n = System.Math.Max(1, r.a.steps);
            double q = System.Math.Floor(p * n) / n; // steps(n): jump at the end of each step
            switch (r.a.name)
            {
                case "stamp":
                    s.translate = new UIE.Translate(new UIE.Length(-50, UIE.LengthUnit.Percent), new UIE.Length((float)(-8 * (1 - q))), 0);
                    s.opacity = (float)q;
                    break;
                case "hit": s.opacity = (float)(1 - q); break;
                case "bars": s.height = new UIE.Length((float)(11 * q), UIE.LengthUnit.Percent); break;
                case "caption": s.opacity = (float)(q < 0.15 ? q / 0.15 : q < 0.7 ? 1 : 1 - (q - 0.7) / 0.3); break;
                case "stampin":
                    s.translate = new UIE.Translate(new UIE.Length(0), new UIE.Length((float)(6 * (1 - q))), 0);
                    s.opacity = (float)q;
                    break;
                case "nudge":
                {
                    int k = (int)System.Math.Floor(p * 4) & 3;
                    s.translate = new UIE.Translate(new UIE.Length(0), new UIE.Length(k == 0 ? 0f : k == 2 ? 3f : 1.5f), 0);
                    break;
                }
                case "band": s.scale = new UIE.Scale(new UE.Vector3(1, (float)q, 1)); break;
            }
        }
        static void clear(Run r, bool keepEnd)
        {
            var s = r.v.style;
            switch (r.a.name)
            {
                case "stamp": case "stampin": s.translate = UIE.StyleKeyword.Null; s.opacity = UIE.StyleKeyword.Null; break;
                case "hit": s.opacity = UIE.StyleKeyword.Null; break;
                case "bars": s.height = UIE.StyleKeyword.Null; break;
                case "caption": if (keepEnd) s.opacity = 0f; else s.opacity = UIE.StyleKeyword.Null; break;
                case "nudge": s.translate = UIE.StyleKeyword.Null; break;
                case "band": s.scale = UIE.StyleKeyword.Null; break;
            }
        }
    }
}
