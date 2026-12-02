// Small things the style sheet cannot draw, done with UI Toolkit's mesh API:
//  - the notches of a tally bar (style.css: .bar::after with two repeating gradients),
//  - the ember wedge of the quest pointer (a CSS border triangle),
//  - the four direction ticks of the touch stick.
// Also the glyph textures (DomIcons) and the map colour filter. Unity only.
using System;
using System.Collections.Generic;
using UE = UnityEngine;
using UIE = UnityEngine.UIElements;

namespace Embervale
{
    public sealed class DomDraw : UIE.VisualElement
    {
        public enum Kind { Tally, Triangle, Ticks }
        readonly Kind kind;
        /// <summary>Tally: number of notches. Every fifth is a long cut.</summary>
        public int cuts = 10;
        static readonly UE.Color32 SOOT = new UE.Color32(0x0a, 0x09, 0x08, 255);

        public DomDraw(Kind kind)
        {
            this.kind = kind;
            pickingMode = UIE.PickingMode.Ignore;
            generateVisualContent += draw;
        }

        static void quad(UIE.MeshWriteData m, ref int v, float x, float y, float w, float h, UE.Color32 c)
        {
            // bottom-left, top-left, top-right, bottom-right; two clockwise triangles (the order UI Toolkit's manual uses)
            m.SetNextVertex(new UIE.Vertex { position = new UE.Vector3(x, y + h, UIE.Vertex.nearZ), tint = c });
            m.SetNextVertex(new UIE.Vertex { position = new UE.Vector3(x, y, UIE.Vertex.nearZ), tint = c });
            m.SetNextVertex(new UIE.Vertex { position = new UE.Vector3(x + w, y, UIE.Vertex.nearZ), tint = c });
            m.SetNextVertex(new UIE.Vertex { position = new UE.Vector3(x + w, y + h, UIE.Vertex.nearZ), tint = c });
            m.SetNextIndex((ushort)v); m.SetNextIndex((ushort)(v + 1)); m.SetNextIndex((ushort)(v + 2));
            m.SetNextIndex((ushort)(v + 2)); m.SetNextIndex((ushort)(v + 3)); m.SetNextIndex((ushort)v);
            v += 4;
        }

        void draw(UIE.MeshGenerationContext mgc)
        {
            var r = contentRect;
            float w = r.width, h = r.height;
            if (float.IsNaN(w) || float.IsNaN(h) || w < 1 || h < 1) return;
            if (kind == Kind.Tally)
            {
                int n = System.Math.Max(1, System.Math.Min(cuts, 200));
                var m = mgc.Allocate(n * 4, n * 6);
                int v = 0;
                float shortH = (float)System.Math.Round(h * 0.55);
                for (int k = 1; k <= n; k++)
                {
                    float x = (float)System.Math.Round(k * (double)w / n) - 2;
                    quad(m, ref v, x, 0, 2, k % 5 == 0 ? h : shortH, SOOT);
                }
            }
            else if (kind == Kind.Triangle)
            {
                UE.Color32 c = resolvedStyle.color;
                var m = mgc.Allocate(3, 3);
                m.SetNextVertex(new UIE.Vertex { position = new UE.Vector3(0, h, UIE.Vertex.nearZ), tint = c });
                m.SetNextVertex(new UIE.Vertex { position = new UE.Vector3(w / 2, 0, UIE.Vertex.nearZ), tint = c });
                m.SetNextVertex(new UIE.Vertex { position = new UE.Vector3(w, h, UIE.Vertex.nearZ), tint = c });
                m.SetNextIndex(0); m.SetNextIndex(1); m.SetNextIndex(2);
            }
            else
            {
                UE.Color32 c = resolvedStyle.color;
                var m = mgc.Allocate(16, 24);
                int v = 0;
                float cx = (float)System.Math.Round(w / 2) - 1, cy = (float)System.Math.Round(h / 2) - 1;
                quad(m, ref v, cx, 0, 2, 10, c);
                quad(m, ref v, cx, h - 10, 2, 10, c);
                quad(m, ref v, 0, cy, 10, 2, c);
                quad(m, ref v, w - 10, cy, 10, 2, c);
            }
        }
    }

    /// <summary>
    /// The 12x12 pixel glyphs of Game/Icons.cs as point-filtered textures: white, alpha 1 for the main tone and
    /// 0.45 for the fill tone. An element shows one as its background, tinted every frame with its own resolved
    /// text colour (USS cannot make an image tint follow `color`).
    /// </summary>
    public static class DomIcons
    {
        static readonly Dictionary<string, UE.Texture2D> textures = new Dictionary<string, UE.Texture2D>();
        static readonly HashSet<UIE.VisualElement> hooked = new HashSet<UIE.VisualElement>();
        /// <summary>Glyph elements that are in the panel right now.</summary>
        internal static readonly List<UIE.VisualElement> live = new List<UIE.VisualElement>();

        public static UE.Texture2D texture(string name)
        {
            UE.Texture2D t;
            if (textures.TryGetValue(name, out t) && t != null) return t;
            byte[] px = Icons.pixels(name) ?? Icons.pixels("unknown");
            if (px == null) return null;
            t = new UE.Texture2D(12, 12, UE.TextureFormat.RGBA32, false);
            t.filterMode = UE.FilterMode.Point;
            t.wrapMode = UE.TextureWrapMode.Clamp;
            t.hideFlags = UE.HideFlags.HideAndDontSave;
            t.name = "ico-" + name;
            var c = new UE.Color32[144];
            for (int y = 0; y < 12; y++)
                for (int x = 0; x < 12; x++)
                {
                    byte p = px[y * 12 + x];
                    // texture rows run bottom to top
                    c[(11 - y) * 12 + x] = new UE.Color32(255, 255, 255, p == 1 ? (byte)255 : p == 2 ? (byte)115 : (byte)0);
                }
            t.SetPixels32(c);
            t.Apply(false, true);
            textures[name] = t;
            return t;
        }

        /// <summary>Make `v` show the glyph (null clears it).</summary>
        public static void show(UIE.VisualElement v, string name)
        {
            if (v == null) return;
            if (name == null)
            {
                v.style.backgroundImage = UIE.StyleKeyword.Null;
                v.style.unityBackgroundImageTintColor = UIE.StyleKeyword.Null;
                live.Remove(v);
                return;
            }
            var t = texture(name);
            if (t == null) return;
            v.style.backgroundImage = new UIE.StyleBackground(t);
            if (hooked.Add(v))
            {
                v.RegisterCallback<UIE.AttachToPanelEvent>((e) => { if (!live.Contains(v)) live.Add(v); });
                v.RegisterCallback<UIE.DetachFromPanelEvent>((e) => { live.Remove(v); hooked.Remove(v); });
            }
            if (v.panel != null && !live.Contains(v)) live.Add(v);
        }

        /// <summary>Once per frame: give every glyph on screen the text colour of its element.</summary>
        internal static void tint()
        {
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var v = live[i];
                if (v.panel == null) { live.RemoveAt(i); continue; }
                var rs = v.resolvedStyle;
                UE.Color want = rs.color;
                if (rs.unityBackgroundImageTintColor != want) v.style.unityBackgroundImageTintColor = want;
            }
        }
    }
}
