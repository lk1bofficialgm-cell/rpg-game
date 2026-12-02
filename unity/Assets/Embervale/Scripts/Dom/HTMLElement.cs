// The DOM tree the ported UI code works with: HTMLElement with the browser's member names.
// This file is pure C# (tree, attributes, classes, queries, events). Everything that touches Unity UI Toolkit
// is in HTMLElementView.cs, reached through the `partial void v…()` hooks declared at the bottom.
using System;
using System.Collections.Generic;
using System.Text;

namespace Embervale
{
    public abstract class DomNode
    {
        internal HTMLElement parent;
        public HTMLElement parentElement { get { return parent; } }
        public HTMLElement parentNode { get { return parent; } }
    }

    /// <summary>A run of text inside an element. Game code never sees these: use textContent.</summary>
    public sealed class DomText : DomNode
    {
        public string data;
        internal object view;
        public DomText(string data) { this.data = data ?? ""; }
    }

    public class DOMRect
    {
        public double left, top, width, height;
        public double x { get { return left; } }
        public double y { get { return top; } }
        public double right { get { return left + width; } }
        public double bottom { get { return top + height; } }
    }

    /// <summary>el.classList</summary>
    public sealed class DOMTokenList
    {
        readonly HTMLElement owner;
        internal readonly List<string> items = new List<string>(4);
        internal DOMTokenList(HTMLElement owner) { this.owner = owner; }
        public int length { get { return items.Count; } }
        public string this[int i] { get { return i >= 0 && i < items.Count ? items[i] : null; } }
        public string value { get { return string.Join(" ", items); } set { owner.className = value; } }
        public bool contains(string name)
        {
            for (int i = 0; i < items.Count; i++) if (items[i] == name) return true;
            return false;
        }
        public void add(string name)
        {
            if (string.IsNullOrEmpty(name) || contains(name)) return;
            items.Add(name); owner.classChanged(name, true);
        }
        public void add(params string[] names) { foreach (var n in names) add(n); }
        public void remove(string name)
        {
            if (name == null || !items.Remove(name)) return;
            owner.classChanged(name, false);
        }
        public void remove(params string[] names) { foreach (var n in names) remove(n); }
        /// <summary>Flip the class; returns true when it is now set.</summary>
        public bool toggle(string name)
        {
            if (contains(name)) { remove(name); return false; }
            add(name); return true;
        }
        /// <summary>Set (force true) or clear (force false) the class. Does nothing when it is already so.</summary>
        public bool toggle(string name, bool force)
        {
            if (force) add(name); else remove(name);
            return force;
        }
        public void replace(string oldName, string newName) { remove(oldName); add(newName); }
        public List<string>.Enumerator GetEnumerator() { return items.GetEnumerator(); }
        public override string ToString() { return value; }
    }

    /// <summary>el.dataset: `el.dataset["act"]` is the attribute data-act (null when missing). camelCase keys map to dashes.</summary>
    public sealed class DOMStringMap
    {
        readonly HTMLElement owner;
        internal DOMStringMap(HTMLElement owner) { this.owner = owner; }
        static readonly Dictionary<string, string> names = new Dictionary<string, string>();
        static string attr(string key)
        {
            string a;
            if (names.TryGetValue(key, out a)) return a;
            var sb = new StringBuilder("data-");
            foreach (char c in key) { if (char.IsUpper(c)) sb.Append('-').Append(char.ToLowerInvariant(c)); else sb.Append(c); }
            a = sb.ToString(); names[key] = a;
            return a;
        }
        public string this[string key]
        {
            get { return owner.getAttribute(attr(key)); }
            set { if (value == null) owner.removeAttribute(attr(key)); else owner.setAttribute(attr(key), value); }
        }
        public bool has(string key) { return owner.hasAttribute(attr(key)); }
        public void remove(string key) { owner.removeAttribute(attr(key)); }
    }

    public partial class HTMLElement : EventTarget
    {
        internal static readonly HashSet<string> INLINE_TAGS = new HashSet<string>
        {
            "span", "b", "i", "em", "strong", "small", "kbd", "abbr", "label", "a", "button", "input", "select", "canvas", "img", "code", "u", "s", "sub", "sup", "br",
        };

        /// <summary>Lower-case tag ("div", "button"…).</summary>
        public readonly string localName;
        /// <summary>Upper-case tag like the browser ("DIV", "BUTTON"…).</summary>
        public readonly string tagName;
        public string nodeName { get { return tagName; } }
        internal HTMLElement parent;
        internal readonly List<DomNode> nodes = new List<DomNode>();
        readonly List<HTMLElement> kids = new List<HTMLElement>();
        Dictionary<string, string> attrs;
        string _id = "";
        public readonly DOMTokenList classList;
        public readonly DOMStringMap dataset;
        CSSStyleDeclaration _style;
        /// <summary>True while the element is inside the page (reachable from document.documentElement).</summary>
        internal bool connected;
        /// <summary>True once the UI Toolkit children of this element mirror `nodes`.</summary>
        internal bool built;
        string htmlCache; bool htmlValid;

        // `onclick`-style properties. Handlers take the event: `el.onclick = (e) => { … };`
        public Action<Event> onclick, oninput, onchange, onkeydown, onkeyup, onpointerdown, onpointermove, onpointerup, onfocus, onblur;

        internal HTMLElement(string tag)
        {
            localName = tag;
            tagName = tag.ToUpperInvariant();
            classList = new DOMTokenList(this);
            dataset = new DOMStringMap(this);
            vInit();
        }

        internal override Action<Event> handlerProperty(string type)
        {
            switch (type)
            {
                case "click": return onclick;
                case "input": return oninput;
                case "change": return onchange;
                case "keydown": return onkeydown;
                case "keyup": return onkeyup;
                case "pointerdown": return onpointerdown;
                case "pointermove": return onpointermove;
                case "pointerup": return onpointerup;
                case "focus": return onfocus;
                case "blur": return onblur;
            }
            return null;
        }

        // ------------------------------------------------------------------ tree: reading
        public HTMLElement parentElement { get { return parent; } }
        public HTMLElement parentNode { get { return parent; } }
        /// <summary>Element children, in order. Do not change the list: use append / remove.</summary>
        public IReadOnlyList<HTMLElement> children { get { return kids; } }
        public int childElementCount { get { return kids.Count; } }
        /// <summary>The first child ELEMENT (text is not exposed as nodes in this DOM).</summary>
        public HTMLElement firstChild { get { return kids.Count > 0 ? kids[0] : null; } }
        public HTMLElement firstElementChild { get { return kids.Count > 0 ? kids[0] : null; } }
        public HTMLElement lastChild { get { return kids.Count > 0 ? kids[kids.Count - 1] : null; } }
        public HTMLElement lastElementChild { get { return kids.Count > 0 ? kids[kids.Count - 1] : null; } }
        public HTMLElement nextElementSibling
        {
            get { if (parent == null) return null; int i = parent.kids.IndexOf(this); return i >= 0 && i + 1 < parent.kids.Count ? parent.kids[i + 1] : null; }
        }
        public HTMLElement previousElementSibling
        {
            get { if (parent == null) return null; int i = parent.kids.IndexOf(this); return i > 0 ? parent.kids[i - 1] : null; }
        }
        public bool isConnected { get { return connected; } }
        /// <summary>CSS :empty: no child elements and no text.</summary>
        public bool isEmpty { get { return nodes.Count == 0; } }
        /// <summary>True when `other` is this element or inside it.</summary>
        public bool contains(HTMLElement other)
        {
            for (var n = other; n != null; n = n.parent) if (n == this) return true;
            return false;
        }

        // ------------------------------------------------------------------ tree: changing
        /// <summary>Called by the parser while it fills a detached element.</summary>
        internal void parserAdd(DomNode n)
        {
            n.parent = this;
            var e = n as HTMLElement;
            if (e != null) { e.parent = this; kids.Add(e); }
            nodes.Add(n);
        }
        internal void parserDone()
        {
            HtmlParser.trimWhitespace(nodes);
        }

        void detach(DomNode n)
        {
            var p = n.parent;
            if (p == null) return;
            var e = n as HTMLElement;
            p.nodes.Remove(n);
            if (e != null) { p.kids.Remove(e); e.parent = null; }
            n.parent = null;
            if (e != null) { p.vRemoved(e); if (e.connected) e.disconnect(); }
        }
        void insertNode(DomNode n, int nodeIndex)
        {
            var e = n as HTMLElement;
            if (e != null && e.contains(this)) throw new Exception("HierarchyRequestError: cannot put an element inside itself");
            if (n.parent != null) { var old = n.parent; old.detach(n); if (old != this) old.contentChanged(); if (nodeIndex > nodes.Count) nodeIndex = nodes.Count; }
            if (nodeIndex < 0 || nodeIndex > nodes.Count) nodeIndex = nodes.Count;
            nodes.Insert(nodeIndex, n);
            n.parent = this;
            if (e != null)
            {
                e.parent = this;
                int k = 0;
                for (int i = 0; i < nodeIndex; i++) if (nodes[i] is HTMLElement) k++;
                kids.Insert(k, e);
            }
        }
        /// <summary>After any change to `nodes`: state classes, UI children, and (if we are in the page) hook up new elements.</summary>
        internal void contentChanged()
        {
            touch();
            updateStates();
            if (!built) return;
            for (int i = 0; i < kids.Count; i++)
            {
                var k = kids[i];
                if (connected) { if (!k.connected || !k.built) k.connect(); }
                else if (!k.built) k.buildDetached();
            }
            vSync();
        }
        void updateStates()
        {
            bool inl = kids.Count > 0;
            if (inl)
                for (int i = 0; i < nodes.Count; i++)
                {
                    var e = nodes[i] as HTMLElement;
                    if (e != null && !INLINE_TAGS.Contains(e.localName)) { inl = false; break; }
                }
            setState(ref stInline, "flow-inline", inl);
            setState(ref stEmpty, "is-empty", nodes.Count == 0);
            for (int i = 0; i < kids.Count; i++) kids[i].setState(ref kids[i].stFirst, "is-first", i == 0);
        }
        internal bool stInline, stEmpty = false, stFirst;
        void setState(ref bool field, string cls, bool on)
        {
            if (field == on) return;
            field = on; vState(cls, on);
        }
        /// <summary>Something under this element changed: forget the innerHTML shortcut here and above.</summary>
        internal void touch()
        {
            for (var n = this; n != null; n = n.parent) n.htmlValid = false;
        }

        public void append(HTMLElement node) { if (node == null) return; insertNode(node, nodes.Count); contentChanged(); }
        public void append(params HTMLElement[] list) { foreach (var n in list) if (n != null) insertNode(n, nodes.Count); contentChanged(); }
        public void append(string text) { if (!string.IsNullOrEmpty(text)) { insertNode(new DomText(text), nodes.Count); contentChanged(); } }
        public HTMLElement appendChild(HTMLElement node) { append(node); return node; }
        public void prepend(HTMLElement node) { if (node == null) return; insertNode(node, 0); contentChanged(); }
        public void prepend(params HTMLElement[] list) { for (int i = list.Length - 1; i >= 0; i--) if (list[i] != null) insertNode(list[i], 0); contentChanged(); }
        /// <summary>Put `node` right before `reference` (a child of this element); with null it goes to the end.</summary>
        public HTMLElement insertBefore(HTMLElement node, HTMLElement reference)
        {
            if (node == null) return null;
            int at = reference != null ? nodes.IndexOf(reference) : -1;
            if (reference != null && node.parent == this && nodes.IndexOf(node) < at) at--;
            insertNode(node, at < 0 ? nodes.Count : at);
            contentChanged();
            return node;
        }
        public HTMLElement removeChild(HTMLElement node)
        {
            if (node != null && node.parent == this) { detach(node); contentChanged(); }
            return node;
        }
        /// <summary>Take this element out of its parent.</summary>
        public void remove()
        {
            var p = parent;
            if (p == null) return;
            p.detach(this); p.contentChanged();
        }
        void clearNodes()
        {
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                var n = nodes[i]; var e = n as HTMLElement;
                nodes.RemoveAt(i);
                n.parent = null;
                if (e != null) { e.parent = null; vRemoved(e); if (e.connected) e.disconnect(); }
            }
            kids.Clear();
        }
        public void replaceChildren(params HTMLElement[] list)
        {
            clearNodes();
            if (list != null) foreach (var n in list) if (n != null) insertNode(n, nodes.Count);
            contentChanged();
        }
        public void before(HTMLElement node) { if (parent != null) parent.insertBefore(node, this); }
        public void after(HTMLElement node) { if (parent != null) parent.insertBefore(node, nextElementSibling); }
        public void replaceWith(HTMLElement node) { var p = parent; if (p == null) return; p.insertBefore(node, this); remove(); }

        // ------------------------------------------------------------------ text and markup
        /// <summary>All the text inside this element. Setting it replaces every child with that text.</summary>
        public string textContent
        {
            get
            {
                if (nodes.Count == 0) return "";
                if (nodes.Count == 1) { var t = nodes[0] as DomText; if (t != null) return t.data; }
                var sb = new StringBuilder(); collectText(sb); return sb.ToString();
            }
            set
            {
                string v = value ?? "";
                if (nodes.Count == 1)
                {
                    var t = nodes[0] as DomText;
                    if (t != null)
                    {
                        if (t.data == v) return;
                        if (v.Length > 0) { t.data = v; touch(); if (built) vSync(); return; }
                    }
                }
                if (nodes.Count == 0 && v.Length == 0) return;
                clearNodes();
                if (v.Length > 0) { var t = new DomText(v); t.parent = this; nodes.Add(t); }
                contentChanged();
            }
        }
        public string innerText { get { return textContent; } set { textContent = value; } }
        void collectText(StringBuilder sb)
        {
            foreach (var n in nodes)
            {
                var t = n as DomText;
                if (t != null) sb.Append(t.data); else ((HTMLElement)n).collectText(sb);
            }
        }
        /// <summary>
        /// Setting parses the markup (HtmlParser) and replaces the children. Setting the very same string again
        /// while nothing inside changed does nothing, so per-frame `el.innerHTML = sameText` is cheap.
        /// </summary>
        public string innerHTML
        {
            get { var sb = new StringBuilder(); foreach (var n in nodes) serialize(n, sb); return sb.ToString(); }
            set
            {
                string v = value ?? "";
                if (htmlValid && (ReferenceEquals(htmlCache, v) || htmlCache == v)) return;
                clearNodes();
                if (v.Length > 0)
                {
                    if (v.IndexOf('<') < 0 && v.IndexOf('&') < 0) { var t = new DomText(HtmlParser.collapse(v)); if (!HtmlParser.isBlank(t.data)) { t.parent = this; nodes.Add(t); } }
                    else
                    {
                        var list = HtmlParser.parse(v);
                        foreach (var n in list) { n.parent = this; var e = n as HTMLElement; if (e != null) { e.parent = this; kids.Add(e); } nodes.Add(n); }
                    }
                }
                contentChanged();
                htmlCache = v; htmlValid = true;
            }
        }
        public string outerHTML { get { var sb = new StringBuilder(); serialize(this, sb); return sb.ToString(); } }
        /// <summary>position: "beforeend" (default behaviour for anything else too) or "afterbegin".</summary>
        public void insertAdjacentHTML(string position, string html)
        {
            var list = HtmlParser.parse(html);
            int at = position == "afterbegin" ? 0 : nodes.Count;
            foreach (var n in list) insertNode(n, at++);
            contentChanged();
        }
        static void serialize(DomNode n, StringBuilder sb)
        {
            var t = n as DomText;
            if (t != null) { sb.Append(HtmlParser.escape(t.data)); return; }
            var e = (HTMLElement)n;
            sb.Append('<').Append(e.localName);
            if (e.attrs != null) foreach (var kv in e.attrs) { sb.Append(' ').Append(kv.Key); if (kv.Value.Length > 0) sb.Append("=\"").Append(HtmlParser.escapeAttr(kv.Value)).Append('"'); }
            sb.Append('>');
            if (e.localName == "br" || e.localName == "input" || e.localName == "img" || e.localName == "hr") return;
            foreach (var c in e.nodes) serialize(c, sb);
            sb.Append("</").Append(e.localName).Append('>');
        }

        // ------------------------------------------------------------------ attributes
        public string id
        {
            get { return _id; }
            set { setAttribute("id", value ?? ""); }
        }
        public string className
        {
            get { return classList.items.Count == 0 ? "" : classList.items.Count == 1 ? classList.items[0] : string.Join(" ", classList.items); }
            set
            {
                string v = value ?? "";
                // same classes in the same order: nothing to do (HUD code sets className every frame)
                var items = classList.items;
                int n = 0, i = 0; bool same = true;
                while (i < v.Length)
                {
                    while (i < v.Length && HtmlParser.isSpace(v[i])) i++;
                    if (i >= v.Length) break;
                    int s = i;
                    while (i < v.Length && !HtmlParser.isSpace(v[i])) i++;
                    if (n >= items.Count || string.CompareOrdinal(v, s, items[n], 0, System.Math.Max(i - s, items[n].Length)) != 0) { same = false; break; }
                    n++;
                }
                if (same && n == items.Count) return;
                var old = new List<string>(items);
                items.Clear();
                foreach (var part in v.Split(SPACES, StringSplitOptions.RemoveEmptyEntries)) if (!items.Contains(part)) items.Add(part);
                if (attrs != null) { if (items.Count > 0) attrs["class"] = v; else attrs.Remove("class"); }
                else if (items.Count > 0) { attrs = new Dictionary<string, string>(); attrs["class"] = v; }
                touch();
                vClassReset();
                string gained = null;
                foreach (var c in items) if (!old.Contains(c)) { gained = gained == null ? c : gained + " " + c; }
                afterClassChange(gained);
            }
        }
        static readonly char[] SPACES = { ' ', '\t', '\n', '\r', '\f' };
        internal void classChanged(string name, bool on)
        {
            if (attrs == null) attrs = new Dictionary<string, string>();
            if (classList.items.Count > 0) attrs["class"] = className; else attrs.Remove("class");
            touch();
            vClass(name, on);
            afterClassChange(on ? name : null);
        }
        void afterClassChange(string gained)
        {
            if (!connected) return;
            evalExtras(gained);
            if (built && nodes.Count > 0) vSync(); // text may need a new look (upper case, word flow)
        }

        public string getAttribute(string name)
        {
            if (attrs == null) return null;
            string v; return attrs.TryGetValue(name, out v) ? v : null;
        }
        public bool hasAttribute(string name) { return attrs != null && attrs.ContainsKey(name); }
        public void setAttribute(string name, string value)
        {
            name = name.ToLowerInvariant();
            if (value == null) value = "";
            if (name == "class") { className = value; return; }
            if (attrs == null) attrs = new Dictionary<string, string>();
            string old;
            if (attrs.TryGetValue(name, out old) && old == value) return;
            attrs[name] = value;
            attrChanged(name, value);
        }
        public void removeAttribute(string name)
        {
            name = name.ToLowerInvariant();
            if (name == "class") { className = ""; return; }
            if (attrs == null || !attrs.Remove(name)) return;
            attrChanged(name, null);
        }
        public bool toggleAttribute(string name, bool force) { if (force) setAttribute(name, ""); else removeAttribute(name); return force; }
        void attrChanged(string name, string value)
        {
            touch();
            switch (name)
            {
                case "id":
                    if (connected) document.unregisterId(this);
                    _id = value ?? "";
                    if (connected) document.registerId(this);
                    break;
                case "style": style.cssText = value ?? ""; return;
                case "value": if (!valueTouched) { _value = value; vValue(); } break;
                case "hidden": vHidden(); if (value == null && connected) unhidden(); break;
            }
            vAttr(name, value);
            if (connected && (name == "id" || name.StartsWith("data-", StringComparison.Ordinal) || name == "type")) { evalExtras(null); if (built) vSync(); }
        }

        /// <summary>The HTML `hidden` attribute: a hidden element takes no space and is not drawn, whatever style.display says.</summary>
        public bool hidden
        {
            get { return attrs != null && attrs.ContainsKey("hidden"); }
            set { if (value == hidden) return; if (value) setAttribute("hidden", ""); else removeAttribute("hidden"); }
        }
        public bool disabled
        {
            get { return attrs != null && attrs.ContainsKey("disabled"); }
            set { if (value == disabled) return; if (value) setAttribute("disabled", ""); else removeAttribute("disabled"); }
        }
        public bool @checked
        {
            get { return attrs != null && attrs.ContainsKey("checked"); }
            set { if (value == @checked) return; if (value) setAttribute("checked", ""); else removeAttribute("checked"); }
        }
        public string title { get { return getAttribute("title") ?? ""; } set { setAttribute("title", value); } }
        public string type { get { return getAttribute("type") ?? (localName == "input" ? "text" : localName == "button" ? "submit" : ""); } set { setAttribute("type", value); } }
        public string placeholder { get { return getAttribute("placeholder") ?? ""; } set { setAttribute("placeholder", value); } }
        public string name { get { return getAttribute("name") ?? ""; } set { setAttribute("name", value); } }
        public int tabIndex
        {
            get { string t = getAttribute("tabindex"); int v; return t != null && int.TryParse(t, out v) ? v : (localName == "button" || localName == "input" || localName == "select" || localName == "a" ? 0 : -1); }
            set { setAttribute("tabindex", value.ToString()); }
        }

        // ------------------------------------------------------------------ form controls
        string _value; bool valueTouched;
        /// <summary>
        /// Text of a text or password box, number (as text) of a range slider, value of the chosen option of a select.
        /// Other elements just remember what is stored.
        /// </summary>
        public string value
        {
            get
            {
                if (localName == "select")
                {
                    var o = selectedOption;
                    return o == null ? "" : (o.getAttribute("value") ?? o.textContent);
                }
                if (_value != null) return _value;
                return getAttribute("value") ?? (localName == "input" && type == "range" ? JS.str(rangeDefault()) : "");
            }
            set
            {
                string v = value ?? "";
                if (localName == "select")
                {
                    foreach (var o in options) o.setSelected((o.getAttribute("value") ?? o.textContent) == v);
                    vValue(); return;
                }
                valueTouched = true;
                if (_value == v) return;
                _value = v; touch(); vValue();
            }
        }
        /// <summary>The value as a number (NaN when it is not one).</summary>
        public double valueAsNumber { get { return JS.parseFloat(value); } set { this.value = JS.str(value); } }
        double rangeDefault()
        {
            double lo = attrNumber("min", 0), hi = attrNumber("max", 100);
            return hi < lo ? lo : lo + (hi - lo) / 2;
        }
        internal double attrNumber(string name, double fallback)
        {
            string s = getAttribute(name);
            if (s == null) return fallback;
            double v = JS.parseFloat(s);
            return double.IsNaN(v) ? fallback : v;
        }
        /// <summary>Called by the UI control when the player changes it.</summary>
        internal void userValue(string v) { valueTouched = true; _value = v; touch(); }
        /// <summary>The option elements of a select.</summary>
        public List<HTMLElement> options
        {
            get { var l = new List<HTMLElement>(); foreach (var k in kids) if (k.localName == "option") l.Add(k); return l; }
        }
        public int selectedIndex
        {
            get { var o = options; for (int i = 0; i < o.Count; i++) if (o[i].hasAttribute("selected")) return i; return o.Count > 0 ? 0 : -1; }
            set { var o = options; for (int i = 0; i < o.Count; i++) o[i].setSelected(i == value); vValue(); }
        }
        internal HTMLElement selectedOption { get { var o = options; int i = selectedIndex; return i >= 0 && i < o.Count ? o[i] : null; } }
        void setSelected(bool on)
        {
            if (attrs == null) attrs = new Dictionary<string, string>();
            if (on) attrs["selected"] = ""; else attrs.Remove("selected");
        }

        // ------------------------------------------------------------------ style
        public CSSStyleDeclaration style { get { if (_style == null) _style = new CSSStyleDeclaration(this); return _style; } }
        internal CSSStyleDeclaration styleOrNull { get { return _style; } }

        // ------------------------------------------------------------------ queries
        static readonly List<HTMLElement> one = new List<HTMLElement>(1);
        /// <summary>The first element inside this one that matches the CSS selector, or null.</summary>
        public HTMLElement querySelector(string selector)
        {
            one.Clear();
            DomSelector.parse(selector).collect(this, one, true);
            var r = one.Count > 0 ? one[0] : null; one.Clear();
            return r;
        }
        /// <summary>Every element inside this one that matches, in page order (a new list each call).</summary>
        public List<HTMLElement> querySelectorAll(string selector)
        {
            var l = new List<HTMLElement>();
            DomSelector.parse(selector).collect(this, l, false);
            return l;
        }
        public bool matches(string selector) { return DomSelector.parse(selector).matches(this); }
        /// <summary>This element or the nearest ancestor that matches the selector, or null.</summary>
        public HTMLElement closest(string selector)
        {
            var s = DomSelector.parse(selector);
            for (var n = this; n != null; n = n.parent) if (s.matches(n)) return n;
            return null;
        }
        public List<HTMLElement> getElementsByClassName(string cls) { return querySelectorAll("." + cls); }
        public List<HTMLElement> getElementsByTagName(string tag) { return querySelectorAll(tag); }

        // ------------------------------------------------------------------ actions
        public void focus() { vFocus(); }
        public void blur() { vBlur(); }
        /// <summary>Fire a click on this element (nothing happens on a disabled control).</summary>
        public void click()
        {
            if (disabled) return;
            var e = new PointerEvent("click") { button = 0, pointerId = -1 };
            DomEvents.dispatch(this, e);
        }
        public bool dispatchEvent(Event e) { return DomEvents.dispatch(this, e); }
        public void setPointerCapture(int pointerId) { DomPointers.capture(this, pointerId); }
        public void releasePointerCapture(int pointerId) { DomPointers.release(this, pointerId); }
        public bool hasPointerCapture(int pointerId) { return DomPointers.capturedBy(pointerId) == this; }

        // ------------------------------------------------------------------ geometry (CSS pixels)
        public DOMRect getBoundingClientRect() { var r = new DOMRect(); vRect(r); return r; }
        public double offsetWidth { get { var r = scratchRect; r.width = 0; vRect(r); return Math.round(r.width); } }
        public double offsetHeight { get { var r = scratchRect; r.height = 0; vRect(r); return Math.round(r.height); } }
        public double clientWidth { get { return offsetWidth; } }
        public double clientHeight { get { return offsetHeight; } }
        public double offsetLeft { get { var r = scratchRect; r.left = 0; vRect(r); double l = r.left; if (parent != null) { parent.vRect(r); l -= r.left; } return l; } }
        public double offsetTop { get { var r = scratchRect; r.top = 0; vRect(r); double t = r.top; if (parent != null) { parent.vRect(r); t -= r.top; } return t; } }
        static readonly DOMRect scratchRect = new DOMRect();
        /// <summary>How far a scrolling element is scrolled down. Works on elements the style sheet makes scroll (see README).</summary>
        public double scrollTop
        {
            get { double v = 0; vScrollGet(ref v); return v; }
            set { vScrollSet(value); }
        }
        public double scrollLeft { get { return 0; } set { } }
        public double scrollHeight { get { double v = 0; vScrollHeight(ref v); return v; } }
        public void scrollIntoView() { vScrollIntoView(); }

        // ------------------------------------------------------------------ <canvas>
        HTMLCanvasElement _canvas;
        /// <summary>The pixel surface of a canvas element (made on first use from the width/height attributes, 300x150 like the browser when absent).</summary>
        public HTMLCanvasElement canvas
        {
            get
            {
                if (_canvas == null) { _canvas = new HTMLCanvasElement((int)attrNumber("width", 300), (int)attrNumber("height", 150)); vCanvas(); }
                return _canvas;
            }
            set { _canvas = value; vCanvas(); }
        }
        internal HTMLCanvasElement canvasOrNull { get { return _canvas; } }
        public CanvasRenderingContext2D getContext(string kind) { return canvas.getContext(kind); }
        /// <summary>Canvas size in its own pixels (the width / height attributes). Setting makes a new, empty surface.</summary>
        public double width
        {
            get { return _canvas != null ? _canvas.width : attrNumber("width", localName == "canvas" ? 300 : 0); }
            set { setAttribute("width", JS.str(value)); if (_canvas != null && (int)value != (int)_canvas.width) canvas = new HTMLCanvasElement((int)value, (int)_canvas.height); }
        }
        public double height
        {
            get { return _canvas != null ? _canvas.height : attrNumber("height", localName == "canvas" ? 150 : 0); }
            set { setAttribute("height", JS.str(value)); if (_canvas != null && (int)value != (int)_canvas.height) canvas = new HTMLCanvasElement((int)_canvas.width, (int)value); }
        }

        // ------------------------------------------------------------------ joining and leaving the page
        /// <summary>This element just became part of the page (its parent is connected, or it is the root).</summary>
        internal void connect()
        {
            connected = true;
            if (_id.Length > 0) document.registerId(this);
            evalExtras(null, true);
            if (!built) { built = true; updateStates(); vSync(); }
            else vSync();
            for (int i = 0; i < kids.Count; i++) kids[i].connect();
            vConnected();
        }
        /// <summary>Build the UI children of an element that is not in the page (its parent was built earlier and then detached).</summary>
        void buildDetached()
        {
            built = true; updateStates(); vSync();
            for (int i = 0; i < kids.Count; i++) if (!kids[i].built) kids[i].buildDetached();
        }
        internal void disconnect()
        {
            connected = false;
            if (_id.Length > 0) document.unregisterId(this);
            DomPointers.forget(this);
            for (int i = 0; i < kids.Count; i++) if (kids[i].connected) kids[i].disconnect();
        }
        /// <summary>The hidden attribute was just removed: restart CSS animations inside, like the browser does when display changes.</summary>
        void unhidden()
        {
            if (xAnim != null) vAnim(xAnim);
            if (xBefore != null && xBefore.anim != null) vPseudoAnim(true);
            if (xAfter != null && xAfter.anim != null) vPseudoAnim(false);
            for (int i = 0; i < kids.Count; i++) if (!kids[i].hidden) kids[i].unhidden();
        }

        // ------------------------------------------------------------------ what the style sheet says beyond USS (see DomCss.cs)
        /// <summary>text-transform: 0 not set here, 1 uppercase, 2 none. eff = after inheriting.</summary>
        internal int xTT, effTT;
        /// <summary>pointer-events: 0 not set here, 1 none, 2 auto.</summary>
        internal int xPE, effPE;
        internal int xZ, xOrder, xCuts;
        internal bool xFlex, xScroll, xFilter;
        internal DomCss.Anim xAnim;
        internal DomCss.Pseudo xBefore, xAfter;

        internal void evalExtras(string gainedClasses, bool joining = false)
        {
            int tt = xTT, pe = xPE, z = xZ, order = xOrder;
            var anim = xAnim;
            DomCss.evaluate(this);
            int ett = xTT != 0 ? xTT : parent != null ? parent.effTT : 0;
            int epe = xPE != 0 ? xPE : parent != null ? parent.effPE : 0;
            bool inherit = ett != effTT || epe != effPE;
            effTT = ett; effPE = epe;
            vExtras();
            if ((z != xZ || order != xOrder || joining) && parent != null && (xZ != 0 || xOrder != 0 || z != 0 || order != 0)) { parent.needsSort = true; if (parent.built && !joining) parent.vSync(); }
            if (inherit && !joining) for (int i = 0; i < kids.Count; i++) kids[i].inheritExtras();
            if (xAnim != null && !hidden)
            {
                bool start = joining || anim != xAnim;
                if (!start && gainedClasses != null && xAnim.trigger != null) start = (" " + gainedClasses + " ").IndexOf(" " + xAnim.trigger + " ", StringComparison.Ordinal) >= 0;
                if (start) vAnim(xAnim);
            }
            else if (xAnim == null && anim != null) vAnim(null);
        }
        void inheritExtras()
        {
            int ett = xTT != 0 ? xTT : parent.effTT, epe = xPE != 0 ? xPE : parent.effPE;
            if (ett == effTT && epe == effPE) return;
            bool text = ett != effTT;
            effTT = ett; effPE = epe;
            vExtras();
            if (text && built) vSync();
            for (int i = 0; i < kids.Count; i++) kids[i].inheritExtras();
        }
        internal bool needsSort;

        // ------------------------------------------------------------------ hooks into the UI Toolkit side
        partial void vInit();
        partial void vClass(string name, bool on);
        partial void vClassReset();
        partial void vState(string name, bool on);
        partial void vAttr(string name, string value);
        partial void vHidden();
        partial void vValue();
        partial void vSync();
        partial void vRemoved(HTMLElement child);
        partial void vConnected();
        partial void vExtras();
        partial void vAnim(DomCss.Anim anim);
        partial void vPseudoAnim(bool before);
        partial void vFocus();
        partial void vBlur();
        partial void vRect(DOMRect r);
        partial void vScrollGet(ref double top);
        partial void vScrollSet(double top);
        partial void vScrollHeight(ref double h);
        partial void vScrollIntoView();
        partial void vCanvas();

        public override string ToString() { return "<" + localName + (_id.Length > 0 ? "#" + _id : "") + (classList.length > 0 ? "." + string.Join(".", classList.items) : "") + ">"; }
    }

    /// <summary>`&lt;input&gt;`: createElement and the parser make this class, so `e.target is HTMLInputElement` works.</summary>
    public class HTMLInputElement : HTMLElement { internal HTMLInputElement() : base("input") { } }
    /// <summary>`&lt;select&gt;`.</summary>
    public class HTMLSelectElement : HTMLElement { internal HTMLSelectElement() : base("select") { } }
    /// <summary>`&lt;button&gt;`.</summary>
    public class HTMLButtonElement : HTMLElement { internal HTMLButtonElement() : base("button") { } }

    /// <summary>setPointerCapture bookkeeping (which element owns which pointer).</summary>
    public static class DomPointers
    {
        static readonly Dictionary<int, HTMLElement> owner = new Dictionary<int, HTMLElement>();
        internal static void capture(HTMLElement e, int id) { owner[id] = e; }
        internal static void release(HTMLElement e, int id)
        {
            HTMLElement o;
            if (!owner.TryGetValue(id, out o) || o != e) return;
            owner.Remove(id);
            DomEvents.dispatch(e, new PointerEvent("lostpointercapture") { pointerId = id });
        }
        internal static HTMLElement capturedBy(int id) { HTMLElement o; return owner.TryGetValue(id, out o) ? o : null; }
        /// <summary>The pointer went up or was cancelled: capture ends.</summary>
        internal static void end(int id)
        {
            HTMLElement o;
            if (!owner.TryGetValue(id, out o)) return;
            owner.Remove(id);
            DomEvents.dispatch(o, new PointerEvent("lostpointercapture") { pointerId = id });
        }
        internal static void forget(HTMLElement e)
        {
            if (owner.Count == 0) return;
            List<int> gone = null;
            foreach (var kv in owner) if (kv.Value == e) { if (gone == null) gone = new List<int>(); gone.Add(kv.Key); }
            if (gone != null) foreach (var id in gone) owner.Remove(id);
        }
    }
}
