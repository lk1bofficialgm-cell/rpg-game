// The UI Toolkit side of HTMLElement and el.style: one VisualElement per element, text as TextElement children,
// generated children for ::before / ::after, icons, scrolling boxes, canvases. Unity only.
using System;
using System.Collections.Generic;
using UE = UnityEngine;
using UIE = UnityEngine.UIElements;

namespace Embervale
{
    public partial class HTMLElement
    {
        /// <summary>The UI Toolkit element that draws this DOM element (Unity-side code only).</summary>
        public UIE.VisualElement ve;
        UIE.VisualElement vBefore, vAfter, vIconImg;
        DomCss.Pseudo vBeforeSpec, vAfterSpec;
        UIE.ScrollView vScroll;
        internal DomControl control;
        List<string> appliedClasses;      // DOM classes now on `ve`
        List<string> mirrored;            // attribute name, class, name, class…
        string iconName, iconSelf;
        double pendingScroll = -1;
        internal UE.Texture2D canvasTex; internal int canvasVersion = -1; internal byte[] canvasBuf;
        bool geomHooked;

        internal static HTMLElement of(UIE.VisualElement v)
        {
            for (; v != null; v = v.hierarchy.parent) { var e = v.userData as HTMLElement; if (e != null) return e; }
            return null;
        }

        partial void vInit()
        {
            ve = new UIE.VisualElement();
            ve.userData = this;
            ve.AddToClassList("t-" + localName);
            if (localName == "button" || localName == "select" || localName == "a") { ve.focusable = true; ve.tabIndex = 0; }
            if (localName == "canvas")
            {
                ve.RegisterCallback<UIE.AttachToPanelEvent>((e) => { if (!Dom.canvases.Contains(this)) Dom.canvases.Add(this); });
                ve.RegisterCallback<UIE.DetachFromPanelEvent>((e) => { Dom.canvases.Remove(this); dropCanvasTexture(); });
            }
        }

        // ------------------------------------------------------------------ classes, attributes
        partial void vClass(string name, bool on)
        {
            if (appliedClasses == null) appliedClasses = new List<string>();
            if (on) { appliedClasses.Add(name); ve.AddToClassList(name); }
            else { appliedClasses.Remove(name); ve.RemoveFromClassList(name); }
            if (name == "ic" || iconSelf != null) { } // the glyph itself follows vExtras
        }
        partial void vClassReset()
        {
            if (appliedClasses == null) appliedClasses = new List<string>();
            var now = classList.items;
            for (int i = appliedClasses.Count - 1; i >= 0; i--)
                if (!now.Contains(appliedClasses[i])) { ve.RemoveFromClassList(appliedClasses[i]); appliedClasses.RemoveAt(i); }
            for (int i = 0; i < now.Count; i++)
                if (!appliedClasses.Contains(now[i])) { appliedClasses.Add(now[i]); ve.AddToClassList(now[i]); }
        }
        partial void vState(string name, bool on) { ve.EnableInClassList(name, on); }

        /// <summary>USS has no attribute selectors: these attributes are mirrored as classes `name` and `name-value`.</summary>
        static bool isMirrored(string attr) { return attr == "data-ico" || attr == "data-act" || attr == "data-tab" || attr == "type"; }
        partial void vAttr(string name, string value)
        {
            switch (name)
            {
                case "id": ve.name = value ?? ""; break;
                case "disabled": ve.SetEnabled(value == null); break;
                case "title": ve.tooltip = value; break;
                case "tabindex":
                {
                    int t;
                    if (value != null && int.TryParse(value, out t)) { if (control == null) ve.focusable = true; ve.tabIndex = t; if (control != null) control.focusTarget.tabIndex = t; }
                    break;
                }
            }
            if (isMirrored(name))
            {
                if (mirrored == null) mirrored = new List<string>();
                for (int i = 0; i < mirrored.Count; i += 2)
                    if (mirrored[i] == name) { ve.RemoveFromClassList(mirrored[i + 1]); mirrored.RemoveRange(i, 2); break; }
                ve.EnableInClassList(name, value != null);
                if (value != null && value.Length > 0 && value.Length < 40 && safeClass(value))
                {
                    string cls = name + "-" + value;
                    ve.AddToClassList(cls); mirrored.Add(name); mirrored.Add(cls);
                }
            }
            if (name == "data-ico" || name == "data-size") { if (built) { syncIcon(); vSync(); } }
            if (control != null) control.pull();
            if (vBeforeSpec != null && vBeforeSpec.kind == "attr" && vBeforeSpec.arg == name) setPseudoText(vBefore, value ?? "");
            if (vAfterSpec != null && vAfterSpec.kind == "attr" && vAfterSpec.arg == name) setPseudoText(vAfter, value ?? "");
        }
        static bool safeClass(string v)
        {
            foreach (char c in v) if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_')) return false;
            return true;
        }

        partial void vHidden() { applyDisplay(); }
        /// <summary>hidden wins; otherwise the inline display value; otherwise the style sheet.</summary>
        internal void applyDisplay()
        {
            if (hidden) { ve.style.display = UIE.DisplayStyle.None; return; }
            var st = styleOrNull;
            string d = st != null ? st.display : "";
            if (d.Length == 0) ve.style.display = UIE.StyleKeyword.Null;
            else ve.style.display = d == "none" ? UIE.DisplayStyle.None : UIE.DisplayStyle.Flex;
        }

        // ------------------------------------------------------------------ children and text
        sealed class TextView { public string key; public readonly List<UIE.TextElement> labels = new List<UIE.TextElement>(); }
        static readonly List<UIE.VisualElement> want = new List<UIE.VisualElement>(64);
        static readonly List<HTMLElement> late = new List<HTMLElement>(8);

        static UIE.TextElement newLabel(string text, string cls)
        {
            var t = new UIE.TextElement();
            t.ClearClassList();
            t.AddToClassList(cls);
            t.pickingMode = UIE.PickingMode.Ignore;
            t.enableRichText = false;
            t.text = text;
            return t;
        }
        string shown(string s) { return effTT == 1 ? s.ToUpperInvariant() : s; }

        /// <summary>The labels for one run of text. `split`: one label per word, so the line can wrap between inline elements.</summary>
        void textLabels(DomText t, bool split, bool first, bool last, bool only)
        {
            var tv = t.view as TextView;
            if (tv == null) { tv = new TextView(); t.view = tv; }
            string key = (split ? "s" : "1") + (effTT == 1 ? "U" : "n") + (first ? "f" : "-") + (last ? "l" : "-") + t.data;
            if (tv.key != key)
            {
                tv.key = key;
                string data = t.data;
                if (!split)
                {
                    string s = shown(only ? data : data.Trim());
                    if (tv.labels.Count == 1 && tv.labels[0].ClassListContains("tx")) tv.labels[0].text = s;
                    else { tv.labels.Clear(); if (s.Length > 0 || only) tv.labels.Add(newLabel(s, "tx")); }
                }
                else
                {
                    tv.labels.Clear();
                    bool lead = data.Length > 0 && data[0] == ' ' && !first;
                    bool trail = data.Length > 0 && data[data.Length - 1] == ' ' && !last;
                    var words = data.Split(SPACE, StringSplitOptions.RemoveEmptyEntries);
                    if (words.Length == 0) { if (!first && !last) tv.labels.Add(newLabel("", "tsp")); }
                    for (int i = 0; i < words.Length; i++)
                    {
                        var l = newLabel(shown(words[i]), "tw");
                        if (i == 0 && lead) l.AddToClassList("sl");
                        if (i < words.Length - 1 || trail) l.AddToClassList("sr");
                        tv.labels.Add(l);
                    }
                }
            }
            for (int i = 0; i < tv.labels.Count; i++) want.Add(tv.labels[i]);
        }
        static readonly char[] SPACE = { ' ' };

        UIE.VisualElement host { get { return vScroll != null ? vScroll.contentContainer : ve; } }

        /// <summary>Make the UI children match the DOM children: generated ::before, nodes in order (text as labels), ::after, then extras.</summary>
        partial void vSync()
        {
            if (localName == "input" || localName == "select") { syncControl(); return; }
            want.Clear(); late.Clear();
            if (vBefore != null) want.Add(vBefore);
            bool split = kidCount > 0 && stInline && !xFlex;
            int n = nodes.Count;
            for (int i = 0; i < n; i++)
            {
                var e = nodes[i] as HTMLElement;
                if (e != null)
                {
                    if (needsSort && (e.xZ != 0 || e.xOrder != 0)) late.Add(e); else want.Add(e.ve);
                }
                else textLabels((DomText)nodes[i], split, i == 0, i == n - 1, n == 1);
            }
            if (vAfter != null) want.Add(vAfter);
            if (vIconImg != null) want.Add(vIconImg);
            if (late.Count > 0)
            {
                // `order` first (layout order), then z-index (paint order); equal keys keep page order
                for (int pass = 0; pass < 2; pass++)
                    for (int z = 1; z <= 40; z++)
                    {
                        bool more = false;
                        for (int i = 0; i < late.Count; i++)
                        {
                            var e = late[i];
                            int key = pass == 0 ? (e.xZ == 0 ? e.xOrder : 0) : e.xZ;
                            if (key == z) want.Add(e.ve); else if (key > z) more = true;
                        }
                        if (!more) break;
                    }
                late.Clear();
            }
            var h = host;
            for (int i = 0; i < want.Count; i++)
            {
                if (i < h.hierarchy.childCount && h.hierarchy[i] == want[i]) continue;
                h.hierarchy.Insert(i, want[i]);
            }
            while (h.hierarchy.childCount > want.Count) h.hierarchy.RemoveAt(h.hierarchy.childCount - 1);
            if (vScroll != null && vScroll.hierarchy.parent != ve) { ve.hierarchy.Clear(); ve.hierarchy.Add(vScroll); }
            want.Clear();
        }
        int kidCount { get { return children.Count; } }
        partial void vRemoved(HTMLElement child) { child.ve.RemoveFromHierarchy(); }

        // ------------------------------------------------------------------ what DomCss.cs found for this element
        partial void vExtras()
        {
            ve.pickingMode = effPE == 1 ? UIE.PickingMode.Ignore : UIE.PickingMode.Position;
            bool changed = false;
            if (!ReferenceEquals(vBeforeSpec, xBefore)) { vBeforeSpec = xBefore; vBefore = makePseudo(xBefore, true); changed = true; }
            if (!ReferenceEquals(vAfterSpec, xAfter)) { vAfterSpec = xAfter; vAfter = makePseudo(xAfter, false); changed = true; }
            if (vBefore != null) refreshPseudo(vBefore, vBeforeSpec);
            if (vAfter != null) refreshPseudo(vAfter, vAfterSpec);
            if (xScroll != (vScroll != null))
            {
                if (xScroll)
                {
                    vScroll = new UIE.ScrollView(UIE.ScrollViewMode.Vertical);
                    vScroll.AddToClassList("dom-scroll");
                    vScroll.contentContainer.AddToClassList("scroll-content");
                    vScroll.horizontalScrollerVisibility = UIE.ScrollerVisibility.Hidden;
                    // move what is there now into the scrolling part
                    while (ve.hierarchy.childCount > 0) { var c = ve.hierarchy[0]; vScroll.contentContainer.hierarchy.Add(c); }
                    ve.hierarchy.Add(vScroll);
                    ve.AddToClassList("has-scroll");
                }
                else
                {
                    var old = vScroll; vScroll = null;
                    old.RemoveFromHierarchy();
                    while (old.contentContainer.hierarchy.childCount > 0) ve.hierarchy.Add(old.contentContainer.hierarchy[0]);
                    ve.RemoveFromClassList("has-scroll");
                }
                changed = true;
            }
            if (syncIcon()) changed = true;
            if (changed && built) vSync();
        }

        UIE.VisualElement makePseudo(DomCss.Pseudo p, bool before)
        {
            if (p == null) return null;
            UIE.VisualElement v;
            switch (p.kind)
            {
                case "tally": v = new DomDraw(DomDraw.Kind.Tally); break;
                case "tri": v = new DomDraw(DomDraw.Kind.Triangle); break;
                case "ticks": v = new DomDraw(DomDraw.Kind.Ticks); break;
                case "icon": v = new UIE.VisualElement(); DomIcons.show(v, p.arg); break;
                default: v = new UIE.VisualElement(); break;
            }
            v.AddToClassList(before ? "pseudo-before" : "pseudo-after");
            v.pickingMode = UIE.PickingMode.Ignore;
            if (p.kind == "text" || p.kind == "attr" || p.kind == "counter") v.hierarchy.Add(newLabel("", "tx"));
            if (p.anim != null) DomAnim.start(v, p.anim);
            return v;
        }
        void refreshPseudo(UIE.VisualElement v, DomCss.Pseudo p)
        {
            switch (p.kind)
            {
                case "text": setPseudoText(v, p.arg); break;
                case "attr": setPseudoText(v, getAttribute(p.arg) ?? ""); break;
                case "counter": setPseudoText(v, parent != null ? (indexInParent() + 1).ToString() : "1"); break;
                case "tally": { var d = (DomDraw)v; int cuts = xCuts > 0 ? xCuts : 10; if (d.cuts != cuts) { d.cuts = cuts; d.MarkDirtyRepaint(); } break; }
            }
        }
        int indexInParent() { var k = parent.children; for (int i = 0; i < k.Count; i++) if (k[i] == this) return i; return 0; }
        void setPseudoText(UIE.VisualElement v, string s)
        {
            if (v == null || v.hierarchy.childCount == 0) return;
            var t = v.hierarchy[0] as UIE.TextElement;
            if (t == null) return;
            s = shown(s);
            if (t.text != s) t.text = s;
        }
        partial void vPseudoAnim(bool before)
        {
            var v = before ? vBefore : vAfter; var p = before ? vBeforeSpec : vAfterSpec;
            if (v != null && p != null && p.anim != null) DomAnim.start(v, p.anim);
        }
        partial void vAnim(DomCss.Anim anim) { if (anim != null) DomAnim.start(ve, anim); else DomAnim.stop(ve); }

        /// <summary>Glyphs: `data-ico` gives an inner `.ico` image child; `.ic.coin`-style classes paint the element itself.</summary>
        bool syncIcon()
        {
            bool changed = false;
            string name = getAttribute("data-ico");
            if (name != iconName)
            {
                iconName = name;
                if (name == null) { if (vIconImg != null) { vIconImg.RemoveFromHierarchy(); vIconImg = null; changed = true; } }
                else
                {
                    if (vIconImg == null) { vIconImg = new UIE.VisualElement(); vIconImg.AddToClassList("ico"); vIconImg.pickingMode = UIE.PickingMode.Ignore; changed = true; }
                    DomIcons.show(vIconImg, name);
                }
            }
            if (vIconImg != null)
            {
                double size = attrNumber("data-size", 0);
                if (size > 0)
                {
                    vIconImg.style.width = (float)size; vIconImg.style.height = (float)size;
                    if (classList.contains("ico")) { ve.style.width = (float)size; ve.style.height = (float)size; }
                }
                else { vIconImg.style.width = UIE.StyleKeyword.Null; vIconImg.style.height = UIE.StyleKeyword.Null; }
            }
            if (xIcon != iconSelf) { iconSelf = xIcon; DomIcons.show(ve, xIcon); }
            return changed;
        }

        // ------------------------------------------------------------------ focus, geometry, scrolling
        partial void vFocus() { var t = control != null ? control.focusTarget : ve; if (t.focusable) t.Focus(); }
        partial void vBlur() { var t = control != null ? control.focusTarget : ve; t.Blur(); }
        partial void vRect(DOMRect r)
        {
            var b = ve.worldBound;
            if (float.IsNaN(b.width) || float.IsNaN(b.x)) { r.left = r.top = r.width = r.height = 0; return; }
            r.left = b.x; r.top = b.y; r.width = b.width; r.height = b.height;
        }
        partial void vScrollGet(ref double top) { if (vScroll != null) top = pendingScroll >= 0 ? pendingScroll : vScroll.scrollOffset.y; }
        partial void vScrollSet(double top)
        {
            if (vScroll == null) return;
            vScroll.scrollOffset = new UE.Vector2(0, (float)top);
            // a list that was just rebuilt has no size yet: put it back in place once it has been laid out
            pendingScroll = top;
            if (!geomHooked) { geomHooked = true; vScroll.contentContainer.RegisterCallback<UIE.GeometryChangedEvent>(onScrollGeometry); }
        }
        void onScrollGeometry(UIE.GeometryChangedEvent e)
        {
            if (pendingScroll < 0 || vScroll == null) return;
            double want = pendingScroll; pendingScroll = -1;
            vScroll.scrollOffset = new UE.Vector2(0, (float)want);
        }
        partial void vScrollHeight(ref double h)
        {
            var c = vScroll != null ? vScroll.contentContainer : ve;
            float v = c.layout.height; h = float.IsNaN(v) ? 0 : v;
        }
        partial void vScrollIntoView()
        {
            for (var p = parent; p != null; p = p.parent)
                if (p.vScroll != null) { p.vScroll.ScrollTo(ve); return; }
        }

        // ------------------------------------------------------------------ canvas
        partial void vCanvas() { canvasVersion = -1; }
        void dropCanvasTexture()
        {
            if (canvasTex != null) { UE.Object.Destroy(canvasTex); canvasTex = null; ve.style.backgroundImage = UIE.StyleKeyword.Null; }
            canvasVersion = -1;
        }
        /// <summary>Called every frame for canvas elements on screen: upload the pixels when the canvas changed.</summary>
        internal void uploadCanvas()
        {
            var c = canvasOrNull;
            if (c == null) return;
            int w = c.width, h = c.height;
            if (w <= 0 || h <= 0) return;
            if (canvasTex != null && c.version == canvasVersion && canvasTex.width == w && canvasTex.height == h) return;
            if (canvasTex == null || canvasTex.width != w || canvasTex.height != h)
            {
                if (canvasTex != null) UE.Object.Destroy(canvasTex);
                canvasTex = new UE.Texture2D(w, h, UE.TextureFormat.RGBA32, false);
                canvasTex.filterMode = UE.FilterMode.Point;
                canvasTex.wrapMode = UE.TextureWrapMode.Clamp;
                canvasTex.hideFlags = UE.HideFlags.HideAndDontSave;
                ve.style.backgroundImage = new UIE.StyleBackground(canvasTex);
            }
            canvasVersion = c.version;
            byte[] src = c.getRGBA();
            int stride = w * 4;
            if (canvasBuf == null || canvasBuf.Length != stride * h) canvasBuf = new byte[stride * h];
            if (src == null || src.Length < stride * h) return;
            // canvas rows run top to bottom, texture rows bottom to top
            if (!xFilter)
                for (int y = 0; y < h; y++) Buffer.BlockCopy(src, y * stride, canvasBuf, (h - 1 - y) * stride, stride);
            else
                for (int y = 0; y < h; y++)
                {
                    int s = y * stride, d = (h - 1 - y) * stride;
                    for (int x = 0; x < w; x++, s += 4, d += 4)
                    {
                        Dom.mapFilter(src[s], src[s + 1], src[s + 2], out canvasBuf[d], out canvasBuf[d + 1], out canvasBuf[d + 2]);
                        canvasBuf[d + 3] = src[s + 3];
                    }
                }
            canvasTex.LoadRawTextureData(canvasBuf);
            canvasTex.Apply(false, false);
        }

        // ------------------------------------------------------------------ transform (called from el.style)
        internal void applyTransformNow()
        {
            var st = styleOrNull;
            if (st == null) return;
            float w = 0, h = 0;
            if (st.tPctX != 0 || st.tPctY != 0)
            {
                var l = ve.layout;
                if (float.IsNaN(l.width) || (l.width == 0 && l.height == 0))
                {
                    // not laid out yet: come back when the size is known
                    if (!geomHookedT) { geomHookedT = true; ve.RegisterCallback<UIE.GeometryChangedEvent>(onGeometryForTransform); }
                }
                else { w = l.width; h = l.height; if (!geomHookedT) { geomHookedT = true; ve.RegisterCallback<UIE.GeometryChangedEvent>(onGeometryForTransform); } }
            }
            float x = (float)(st.tX + st.tPctX * 0.01 * w), y = (float)(st.tY + st.tPctY * 0.01 * h);
            ve.style.translate = new UIE.Translate(new UIE.Length(x), new UIE.Length(y), 0);
            if (st.tScale != lastScale) { lastScale = st.tScale; if (st.tScale == 1) ve.style.scale = UIE.StyleKeyword.Null; else ve.style.scale = new UIE.Scale(new UE.Vector3((float)st.tScale, (float)st.tScale, 1)); }
            if (st.tRotate != lastRotate) { lastRotate = st.tRotate; if (st.tRotate == 0) ve.style.rotate = UIE.StyleKeyword.Null; else ve.style.rotate = new UIE.Rotate(new UIE.Angle((float)(st.tRotate * 180 / System.Math.PI), UIE.AngleUnit.Degree)); }
        }
        bool geomHookedT; double lastScale = 1, lastRotate;
        void onGeometryForTransform(UIE.GeometryChangedEvent e)
        {
            var st = styleOrNull;
            if (st == null || !transformOn || (st.tPctX == 0 && st.tPctY == 0)) return;
            if (e.oldRect.size == e.newRect.size) return;
            applyTransformNow();
        }
        internal bool transformOn;
        internal void clearTransform()
        {
            transformOn = false;
            ve.style.translate = UIE.StyleKeyword.Null;
            if (lastScale != 1) { lastScale = 1; ve.style.scale = UIE.StyleKeyword.Null; }
            if (lastRotate != 0) { lastRotate = 0; ve.style.rotate = UIE.StyleKeyword.Null; }
        }
    }

    public sealed partial class CSSStyleDeclaration
    {
        static UIE.StyleLength len(string v)
        {
            if (string.IsNullOrEmpty(v)) return UIE.StyleKeyword.Null;
            v = v.Trim();
            if (v == "auto") return UIE.StyleKeyword.Auto;
            if (v.EndsWith("%", StringComparison.Ordinal)) { double p = JS.parseFloat(v.Substring(0, v.Length - 1)); return double.IsNaN(p) ? UIE.StyleKeyword.Null : new UIE.StyleLength(new UIE.Length((float)p, UIE.LengthUnit.Percent)); }
            double n = JS.parseFloat(v.EndsWith("px", StringComparison.Ordinal) ? v.Substring(0, v.Length - 2) : v);
            return double.IsNaN(n) ? UIE.StyleKeyword.Null : new UIE.StyleLength((float)n);
        }
        static UIE.StyleColor col(string v, HTMLElement owner)
        {
            if (string.IsNullOrEmpty(v) || v == "none") return UIE.StyleKeyword.Null;
            double r, g, b, a;
            if (!CssColor.parse(v.Trim(), out r, out g, out b, out a)) return UIE.StyleKeyword.Null;
            if (owner.xFilter && a > 0)
            {
                byte fr, fg, fb;
                Dom.mapFilter((byte)(r * 255 + 0.5), (byte)(g * 255 + 0.5), (byte)(b * 255 + 0.5), out fr, out fg, out fb);
                return new UE.Color(fr / 255f, fg / 255f, fb / 255f, (float)a);
            }
            return new UE.Color((float)r, (float)g, (float)b, (float)a);
        }

        partial void applyView(string prop, string value)
        {
            var s = owner.ve.style;
            switch (prop)
            {
                case "width": s.width = len(value); break;
                case "height": s.height = len(value); break;
                case "min-width": s.minWidth = len(value); break;
                case "min-height": s.minHeight = len(value); break;
                case "max-width": s.maxWidth = value == "none" ? UIE.StyleKeyword.None : len(value); break;
                case "max-height": s.maxHeight = value == "none" ? UIE.StyleKeyword.None : len(value); break;
                case "left": s.left = len(value); break;
                case "top": s.top = len(value); break;
                case "right": s.right = len(value); break;
                case "bottom": s.bottom = len(value); break;
                case "margin-left": s.marginLeft = len(value); break;
                case "margin-top": s.marginTop = len(value); break;
                case "margin-right": s.marginRight = len(value); break;
                case "margin-bottom": s.marginBottom = len(value); break;
                case "font-size": s.fontSize = len(value); break;
                case "display": owner.applyDisplay(); break;
                case "visibility":
                    if (value.Length == 0) s.visibility = UIE.StyleKeyword.Null;
                    else s.visibility = value == "hidden" ? UIE.Visibility.Hidden : UIE.Visibility.Visible;
                    break;
                case "opacity":
                {
                    double o = JS.parseFloat(value);
                    if (value.Length == 0 || double.IsNaN(o)) s.opacity = UIE.StyleKeyword.Null; else s.opacity = (float)o;
                    break;
                }
                case "transform":
                    if (parseTransform(value)) { owner.transformOn = true; owner.applyTransformNow(); }
                    else owner.clearTransform();
                    break;
                case "background": case "background-color": s.backgroundColor = col(value, owner); break;
                case "color": s.color = col(value, owner); break;
                case "border-color":
                {
                    var c = col(value, owner);
                    s.borderLeftColor = c; s.borderTopColor = c; s.borderRightColor = c; s.borderBottomColor = c;
                    break;
                }
                case "pointer-events": case "--cuts":
                    if (owner.isConnected) owner.evalExtras(null);
                    break;
                case "--qa": applyNumber(prop, angle(value)); break;
                // cursor, z-index, transition, animation and unknown names are kept as text only
            }
        }
        partial void applyNumber(string name, double value)
        {
            if (name == "--qa")
            {
                // style.css: #qarrow .tip { transform: rotate(var(--qa, 0rad)) }
                var tip = owner.querySelector(".tip");
                if (tip != null) tip.ve.style.rotate = new UIE.Rotate(new UIE.Angle((float)(value * 180 / System.Math.PI), UIE.AngleUnit.Degree));
            }
            else if (name == "--cuts") { if (props == null) props = new Dictionary<string, string>(); props[name] = JS.str(value); if (owner.isConnected) owner.evalExtras(null); }
        }
        partial void applyTransform() { owner.transformOn = true; owner.applyTransformNow(); }
        partial void applyOpacity(double v) { owner.ve.style.opacity = (float)v; }
        partial void applyPercent(bool width, double pct)
        {
            if (double.IsNaN(pct) || double.IsInfinity(pct)) pct = 0;
            var l = new UIE.StyleLength(new UIE.Length((float)pct, UIE.LengthUnit.Percent));
            if (width) owner.ve.style.width = l; else owner.ve.style.height = l;
        }
    }
}
