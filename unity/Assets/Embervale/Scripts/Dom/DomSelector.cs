// CSS selectors for querySelector / querySelectorAll / closest / matches and for the CSS side table (DomCss.cs).
// Supported: tag, *, #id, .class, [attr], [attr=v], [attr='v'], [attr="v"], :not(simple), :first-child,
// :last-child, :empty, :disabled, :checked, descendant (space), child (>), next sibling (+), comma lists.
// Pure C#.
using System;
using System.Collections.Generic;

namespace Embervale
{
    public sealed class DomSelector
    {
        internal class Attr { public string name, value; }
        internal class Compound
        {
            public string tag, id;
            public List<string> classes;
            public List<Attr> attrs;
            public List<Compound> not;
            public bool firstChild, lastChild, empty, disabled, enabled, checkedState, never;
            /// <summary>How this compound is reached from the one on its left: ' ' descendant, '>' child, '+' next sibling, '\0' first.</summary>
            public char combinator;

            public bool matches(HTMLElement e)
            {
                if (never) return false;
                if (tag != null && e.localName != tag) return false;
                if (id != null && e.id != id) return false;
                if (classes != null) for (int i = 0; i < classes.Count; i++) if (!e.classList.contains(classes[i])) return false;
                if (attrs != null)
                    for (int i = 0; i < attrs.Count; i++)
                    {
                        string v = e.getAttribute(attrs[i].name);
                        if (v == null) return false;
                        if (attrs[i].value != null && v != attrs[i].value) return false;
                    }
                if (firstChild && e.previousElementSibling != null) return false;
                if (lastChild && e.nextElementSibling != null) return false;
                if (empty && !e.isEmpty) return false;
                if (disabled && !e.disabled) return false;
                if (enabled && e.disabled) return false;
                if (checkedState && !e.@checked) return false;
                if (not != null) for (int i = 0; i < not.Count; i++) if (not[i].matches(e)) return false;
                return true;
            }
        }
        /// <summary>One selector without commas: compounds from left to right.</summary>
        internal class Complex
        {
            public List<Compound> parts = new List<Compound>();
            public Compound subject { get { return parts[parts.Count - 1]; } }
            public bool matches(HTMLElement e, HTMLElement scope) { return matchFrom(e, parts.Count - 1, scope); }
            bool matchFrom(HTMLElement e, int i, HTMLElement scope)
            {
                var c = parts[i];
                if (!c.matches(e)) return false;
                if (i == 0) return true;
                char comb = c.combinator;
                if (comb == '>') { var p = e.parentElement; return p != null && matchFrom(p, i - 1, scope); }
                if (comb == '+') { var p = e.previousElementSibling; return p != null && matchFrom(p, i - 1, scope); }
                for (var p = e.parentElement; p != null; p = p.parentElement) if (matchFrom(p, i - 1, scope)) return true;
                return false;
            }
        }

        internal readonly List<Complex> list = new List<Complex>();
        public readonly string text;
        DomSelector(string text) { this.text = text; }

        static readonly Dictionary<string, DomSelector> cache = new Dictionary<string, DomSelector>();
        public static DomSelector parse(string text)
        {
            DomSelector s;
            if (cache.TryGetValue(text, out s)) return s;
            s = new DomSelector(text);
            try { new Parser(text).read(s); }
            catch (Exception ex) { JS.warn("Dom: cannot read selector '" + text + "': " + ex.Message); s.list.Clear(); }
            if (cache.Count > 4000) cache.Clear(); // selectors built from ids (`[data-bag="…"]`) must not pile up for ever
            cache[text] = s;
            return s;
        }

        public bool matches(HTMLElement e)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].matches(e, null)) return true;
            return false;
        }

        /// <summary>Descendants of `root` (not root itself) that match, in document order.</summary>
        public void collect(HTMLElement root, List<HTMLElement> into, bool firstOnly)
        {
            if (list.Count == 0) return;
            walk(root, into, firstOnly);
        }
        bool walk(HTMLElement node, List<HTMLElement> into, bool firstOnly)
        {
            var kids = node.children;
            for (int i = 0; i < kids.Count; i++)
            {
                var k = kids[i];
                if (matches(k)) { into.Add(k); if (firstOnly) return true; }
                if (k.children.Count > 0 && walk(k, into, firstOnly)) return true;
            }
            return false;
        }

        class Parser
        {
            readonly string t; int i;
            public Parser(string t) { this.t = t; }
            bool end { get { return i >= t.Length; } }
            void ws() { while (!end && char.IsWhiteSpace(t[i])) i++; }
            static bool identChar(char c) { return char.IsLetterOrDigit(c) || c == '-' || c == '_' || c > 127; }
            string ident()
            {
                int s = i;
                while (!end && (identChar(t[i]) || (t[i] == '\\' && i + 1 < t.Length))) { if (t[i] == '\\') i++; i++; }
                if (s == i) throw new FormatException("name expected at " + i);
                return t.Substring(s, i - s).Replace("\\", "");
            }
            public void read(DomSelector into)
            {
                for (;;)
                {
                    ws();
                    if (end) break;
                    into.list.Add(complex());
                    ws();
                    if (end) break;
                    if (t[i] != ',') throw new FormatException("unexpected '" + t[i] + "' at " + i);
                    i++;
                }
            }
            Complex complex()
            {
                var c = new Complex();
                char comb = '\0';
                for (;;)
                {
                    var p = compound();
                    p.combinator = comb;
                    c.parts.Add(p);
                    int before = i;
                    ws();
                    if (end || t[i] == ',' || t[i] == ')') break;
                    if (t[i] == '>' || t[i] == '+' || t[i] == '~') { comb = t[i] == '~' ? '+' : t[i]; i++; ws(); }
                    else if (i > before) comb = ' ';
                    else throw new FormatException("unexpected '" + t[i] + "' at " + i);
                }
                return c;
            }
            Compound compound()
            {
                var c = new Compound();
                bool any = false;
                for (;;)
                {
                    if (end) break;
                    char ch = t[i];
                    if (ch == '*') { i++; any = true; }
                    else if (ch == '#') { i++; c.id = ident(); any = true; }
                    else if (ch == '.') { i++; if (c.classes == null) c.classes = new List<string>(); c.classes.Add(ident()); any = true; }
                    else if (ch == '[')
                    {
                        i++; ws();
                        var a = new Attr { name = ident().ToLowerInvariant() };
                        ws();
                        if (!end && t[i] == '=')
                        {
                            i++; ws();
                            if (!end && (t[i] == '"' || t[i] == '\''))
                            {
                                char q = t[i++]; int s = i;
                                while (!end && t[i] != q) i++;
                                a.value = t.Substring(s, i - s);
                                i++;
                            }
                            else { int s = i; while (!end && t[i] != ']') i++; a.value = t.Substring(s, i - s).Trim(); }
                            ws();
                        }
                        if (end || t[i] != ']') throw new FormatException("] expected");
                        i++;
                        if (c.attrs == null) c.attrs = new List<Attr>();
                        c.attrs.Add(a); any = true;
                    }
                    else if (ch == ':')
                    {
                        i++; if (!end && t[i] == ':') i++;
                        string name = ident();
                        if (name == "not")
                        {
                            if (end || t[i] != '(') throw new FormatException("( expected");
                            i++; ws();
                            if (c.not == null) c.not = new List<Compound>();
                            c.not.Add(compound());
                            ws();
                            if (end || t[i] != ')') throw new FormatException(") expected");
                            i++;
                        }
                        else if (name == "first-child") c.firstChild = true;
                        else if (name == "last-child") c.lastChild = true;
                        else if (name == "empty") c.empty = true;
                        else if (name == "disabled") c.disabled = true;
                        else if (name == "enabled") c.enabled = true;
                        else if (name == "checked") c.checkedState = true;
                        else c.never = true; // :hover, :focus, ::before… have no meaning for queries
                        any = true;
                    }
                    else if (identChar(ch)) { c.tag = ident().ToLowerInvariant(); any = true; }
                    else break;
                }
                if (!any) throw new FormatException("selector expected at " + i);
                return c;
            }
        }
    }
}
