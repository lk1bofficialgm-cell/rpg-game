// HTML fragments to DOM nodes, for `el.innerHTML = …` and for the start page (Resources/UI/index.html).
// Handles tags, attributes (quoted, unquoted, bare), entities, text, comments, void tags (br, img, input…);
// <svg>, <script>, <style>, <head>, <title> are skipped with everything inside them. Sloppy markup is forgiven:
// an end tag that matches nothing is ignored, open tags are closed at the end. Pure C#.
using System;
using System.Collections.Generic;
using System.Text;

namespace Embervale
{
    public static class HtmlParser
    {
        static readonly HashSet<string> VOID = new HashSet<string> { "br", "img", "input", "hr", "meta", "link", "wbr", "source", "area", "base", "col", "embed", "track" };
        static readonly HashSet<string> SKIP = new HashSet<string> { "svg", "script", "style", "head", "title", "template", "noscript" };
        /// <summary>Opening one of these closes an open one of the same kind (`<li>a<li>b`).</summary>
        static readonly HashSet<string> SELF_NESTING = new HashSet<string> { "li", "p", "option", "dt", "dd", "tr", "td" };
        static readonly Dictionary<string, string> ENTITIES = new Dictionary<string, string>
        {
            { "amp", "&" }, { "lt", "<" }, { "gt", ">" }, { "quot", "\"" }, { "apos", "'" }, { "nbsp", " " },
            { "middot", "·" }, { "times", "×" }, { "minus", "−" }, { "hellip", "…" }, { "mdash", "—" },
            { "ndash", "–" }, { "larr", "←" }, { "rarr", "→" }, { "uarr", "↑" }, { "darr", "↓" },
            { "copy", "©" }, { "bull", "•" }, { "lsquo", "‘" }, { "rsquo", "’" }, { "ldquo", "“" }, { "rdquo", "”" },
            { "deg", "°" }, { "frac12", "½" }, { "laquo", "«" }, { "raquo", "»" },
        };

        public static string decodeEntities(string s)
        {
            if (s == null || s.IndexOf('&') < 0) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '&') { sb.Append(c); continue; }
                int semi = s.IndexOf(';', i + 1);
                if (semi < 0 || semi - i > 10) { sb.Append(c); continue; }
                string name = s.Substring(i + 1, semi - i - 1);
                string rep = null;
                if (name.Length > 1 && name[0] == '#')
                {
                    try
                    {
                        int code = name[1] == 'x' || name[1] == 'X' ? Convert.ToInt32(name.Substring(2), 16) : int.Parse(name.Substring(1));
                        rep = char.ConvertFromUtf32(code);
                    }
                    catch { rep = null; }
                }
                else ENTITIES.TryGetValue(name, out rep);
                if (rep == null) { sb.Append(c); continue; }
                sb.Append(rep); i = semi;
            }
            return sb.ToString();
        }
        public static string escape(string s)
        {
            if (s == null) return "";
            if (s.IndexOf('&') < 0 && s.IndexOf('<') < 0 && s.IndexOf('>') < 0) return s;
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }
        public static string escapeAttr(string s) { return escape(s).Replace("\"", "&quot;"); }

        /// <summary>Parse a fragment. The nodes come back detached, in order (HTMLElement or DomText).</summary>
        public static List<DomNode> parse(string html)
        {
            var roots = new List<DomNode>();
            if (string.IsNullOrEmpty(html)) return roots;
            var stack = new List<HTMLElement>();
            int i = 0, n = html.Length;
            var text = new StringBuilder();
            Action flushText = () =>
            {
                if (text.Length == 0) return;
                string raw = text.ToString(); text.Length = 0;
                var node = new DomText(collapse(decodeEntities(raw)));
                if (stack.Count > 0) stack[stack.Count - 1].parserAdd(node); else roots.Add(node);
            };
            Action<int> closeTo = (depth) =>
            {
                while (stack.Count > depth) { var e = stack[stack.Count - 1]; stack.RemoveAt(stack.Count - 1); e.parserDone(); }
            };
            while (i < n)
            {
                char c = html[i];
                if (c != '<') { text.Append(c); i++; continue; }
                // comment / doctype
                if (i + 3 < n && html[i + 1] == '!' )
                {
                    int e = html.StartsWith("<!--", i, StringComparison.Ordinal) ? html.IndexOf("-->", i + 4, StringComparison.Ordinal) : -1;
                    if (e >= 0) i = e + 3;
                    else { int g = html.IndexOf('>', i); i = g < 0 ? n : g + 1; }
                    continue;
                }
                // end tag
                if (i + 1 < n && html[i + 1] == '/')
                {
                    int g = html.IndexOf('>', i);
                    if (g < 0) { text.Append(html, i, n - i); break; }
                    string name = html.Substring(i + 2, g - i - 2).Trim().ToLowerInvariant();
                    i = g + 1;
                    flushText();
                    for (int k = stack.Count - 1; k >= 0; k--)
                        if (stack[k].localName == name) { closeTo(k); break; }
                    continue;
                }
                // start tag?
                if (i + 1 >= n || !char.IsLetter(html[i + 1])) { text.Append(c); i++; continue; }
                int p = i + 1;
                while (p < n && (char.IsLetterOrDigit(html[p]) || html[p] == '-' || html[p] == ':')) p++;
                string tag = html.Substring(i + 1, p - i - 1).ToLowerInvariant();
                flushText();
                // attributes
                List<string> attrs = null;
                bool selfClose = false;
                for (;;)
                {
                    while (p < n && char.IsWhiteSpace(html[p])) p++;
                    if (p >= n) break;
                    if (html[p] == '>') { p++; break; }
                    if (html[p] == '/') { selfClose = true; p++; continue; }
                    int s = p;
                    while (p < n && !char.IsWhiteSpace(html[p]) && html[p] != '=' && html[p] != '>' && html[p] != '/') p++;
                    if (p == s) { p++; continue; }
                    string an = html.Substring(s, p - s).ToLowerInvariant();
                    string av = "";
                    while (p < n && char.IsWhiteSpace(html[p])) p++;
                    if (p < n && html[p] == '=')
                    {
                        p++;
                        while (p < n && char.IsWhiteSpace(html[p])) p++;
                        if (p < n && (html[p] == '"' || html[p] == '\''))
                        {
                            char q = html[p++]; int vs = p;
                            while (p < n && html[p] != q) p++;
                            av = html.Substring(vs, p - vs);
                            if (p < n) p++;
                        }
                        else
                        {
                            int vs = p;
                            while (p < n && !char.IsWhiteSpace(html[p]) && html[p] != '>') p++;
                            av = html.Substring(vs, p - vs);
                        }
                        av = decodeEntities(av);
                    }
                    if (attrs == null) attrs = new List<string>();
                    attrs.Add(an); attrs.Add(av);
                }
                i = p;
                if (SKIP.Contains(tag))
                {
                    if (!selfClose && !VOID.Contains(tag))
                    {
                        int e = html.IndexOf("</" + tag, i, StringComparison.OrdinalIgnoreCase);
                        if (e < 0) i = n; else { int g = html.IndexOf('>', e); i = g < 0 ? n : g + 1; }
                    }
                    continue;
                }
                if (tag == "html" || tag == "body") continue; // a whole page: keep what is inside
                if (SELF_NESTING.Contains(tag))
                    for (int k = stack.Count - 1; k >= 0; k--)
                    {
                        string open = stack[k].localName;
                        if (open == tag || (tag == "dt" && open == "dd") || (tag == "dd" && open == "dt")) { closeTo(k); break; }
                        if (open != "b" && open != "i" && open != "span" && open != "em" && open != "small" && open != "strong") break;
                    }
                var el = document.createElement(tag);
                if (attrs != null) for (int k = 0; k < attrs.Count; k += 2) el.setAttribute(attrs[k], attrs[k + 1]);
                if (stack.Count > 0) stack[stack.Count - 1].parserAdd(el); else roots.Add(el);
                if (VOID.Contains(tag) || selfClose) el.parserDone(); else stack.Add(el);
            }
            flushText();
            closeTo(0);
            trimWhitespace(roots);
            return roots;
        }

        /// <summary>HTML white-space: every run of spaces, tabs and line breaks is one space (non-breaking spaces stay).</summary>
        public static string collapse(string s)
        {
            bool need = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\n' || c == '\t' || c == '\r' || c == '\f' || (c == ' ' && i + 1 < s.Length && isSpace(s[i + 1]))) { need = true; break; }
            }
            if (!need) return s;
            var sb = new StringBuilder(s.Length);
            bool sp = false;
            foreach (char c in s)
            {
                if (isSpace(c)) { if (!sp) sb.Append(' '); sp = true; }
                else { sb.Append(c); sp = false; }
            }
            return sb.ToString();
        }
        internal static bool isSpace(char c) { return c == ' ' || c == '\n' || c == '\t' || c == '\r' || c == '\f'; }
        internal static bool isBlank(string s)
        {
            for (int i = 0; i < s.Length; i++) if (!isSpace(s[i])) return false;
            return true;
        }

        /// <summary>
        /// Drop white-space-only text that HTML would not show: at the start or end of a parent, and next to a
        /// block element. What stays is a single space between two inline things (`<kbd>W</kbd> <kbd>A</kbd>`).
        /// </summary>
        internal static void trimWhitespace(List<DomNode> nodes)
        {
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                var t = nodes[i] as DomText;
                if (t == null || !isBlank(t.data)) continue;
                var prev = i > 0 ? nodes[i - 1] : null;
                var next = i + 1 < nodes.Count ? nodes[i + 1] : null;
                bool keep = prev != null && next != null && inlineLevel(prev) && inlineLevel(next);
                if (!keep) { t.parent = null; nodes.RemoveAt(i); }
            }
        }
        static bool inlineLevel(DomNode n)
        {
            var e = n as HTMLElement;
            return e == null || HTMLElement.INLINE_TAGS.Contains(e.localName);
        }
    }
}
