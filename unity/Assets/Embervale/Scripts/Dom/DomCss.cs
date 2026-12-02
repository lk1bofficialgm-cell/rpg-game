// What style.css says that a UI Toolkit style sheet (USS) cannot: generated children (::before / ::after),
// text-transform, pointer-events, z-index / order, which boxes scroll, which boxes are CSS flex or grid (that
// decides how loose text between elements is laid out), tally-bar notch counts and @keyframes animations.
// It is a side table taken from web/src/style.css by hand, keyed by the same selectors; the DOM layer matches it
// with its own selector engine when an element joins the page or changes class / id / data-* attributes.
// The looks of all of this (sizes, colours) are still in Resources/UI/embervale.uss; this table only says
// "this exists". Pure C#.
//
// Rules are matched in order and later rules win, like the cascade (keep them in style.css order).
using System;
using System.Collections.Generic;

namespace Embervale
{
    public static class DomCss
    {
        /// <summary>A generated child. kind: box | text | attr | counter | icon | tally | tri | ticks.</summary>
        public sealed class Pseudo { public string kind, arg; public Anim anim; }
        /// <summary>A CSS animation: keyframes by name (played by DomAnim.cs), seconds, steps() count.</summary>
        public sealed class Anim { public string name; public double duration; public int steps; public bool infinite, forwards; public string trigger; }

        static readonly string[] TABLE =
        {
            // ---- text-transform: uppercase (inherited by the text inside) ----
            ".tag, .label, .llabel, #unit .lv span, #party .phead, #toast small, #toast.boss, #letterbox .bottom span, .mini, .seg button, #shop .tabs button", "upper",
            "em.same, .itype, .istats li.lost em, .ring span, .setting .tin, .field > span, #screen .stats div, #dnext, .gslot small", "upper",
            ".field small, #screen .stats b", "tt-none",

            // ---- pointer-events (inherited): `none` lets clicks through to what is behind, down to the game canvas ----
            "#hud, #toast, #floaters, #vignette, #fade, #letterbox, .slot .cd, .acts .cd", "pe-none",
            "#loading.done", "pe-none",
            "#hud button, #buffs, #stick, #stickzone, .acts button", "pe-auto",

            // ---- stacking: z-index (drawn later = on top) and flex `order` ----
            "#dialog", "z=8", "#menu", "z=10", "#shop", "z=11", "#screen", "z=12", "#letterbox", "z=15", "#fade", "z=20", "#howto", "z=25", "#loading", "z=30",
            ".slot kbd, .ivclose", "z=1",
            ".label .count", "order=2",

            // ---- boxes that scroll (overflow: auto) ----
            "#menubody, .baglist, .shop-left, .shop-detail, .howgrid, .plog, #itemview", "scroll",
            "#menubody[data-tab='hero']", "noscroll",

            // ---- tally bars: number of notches (--cuts); an inline style="--cuts:N" wins ----
            ".ltrack, #xp, #bossbar .track", "cuts=20",
            "#st", "cuts=5",

            // ---- the map's colour treatment (CSS filter) ----
            "#minimap, #bigmap, .legend i", "filter",

            // ---- glyphs drawn by CSS masks ----
            ".ic.coin", "icon=gold", ".ic.flask", "icon=potion", ".ic.key", "icon=key", ".ic.shard", "icon=shard",

            // ---- ::before / ::after ----
            ".bar, .meter, .ltrack, #bossbar .track", "after=tally",
            ".wclose, .ivclose", "before=icon:close",
            ".label", "after=box",
            "#tutorial .tstep", "after=text: · done",
            "#qarrow .tip", "before=tri",
            "#bossbar .name", "after=text:Enraged",
            ".ebar.elite", "before=attr:data-name",
            ".menu-list button, #dchoices button", "before=icon:right",
            "#stick", "before=ticks",
            ".pick", "after=icon:down",
            ".tips li", "before=box",
            "#dnext", "after=icon:down; after-anim=nudge,0.8,2,inf",
            ".steps li", "before=counter",
            // not pseudo-elements in the CSS: box-shadows that USS cannot draw, done as generated children
            "#vignette", "before=box",                                    // inner ring of the two-ring inset shadow
            ".gslot.sel, .brow.sel, .ware.sel", "after=box",              // inset 0 0 0 2px selection ring
            "#menu .tabs button.on", "before=box",                        // inset 0 2px 0 top edge of the open tab
            ".btn, .rbtn, #screen .btns button, .howpanel footer button, #knob", "after=box", // 0 2px 0 hard shadow under buttons
            ".win", "before=box; after=box",                              // 4px 4px 0 hard shadow: right strip, bottom strip

            // ---- animation: name, seconds, steps ----
            "#toast.show", "anim=stamp,0.18,3,trigger:show",
            "#vignette.hit", "anim=hit,0.4,4,trigger:hit",
            "#letterbox .bar", "anim=bars,0.6,6",
            "#letterbox .caption", "anim=caption,7,40,fwd",
            "#menu .panel, #shop .panel, .howpanel, #dialog .win", "anim=stampin,0.12,2",
            "#screen .card", "anim=band,0.3,4",

            // ---- display: flex / grid containers (a text run between elements is one item there, not flowing words) ----
            "[data-ico], .btn, .rbtn, #screen .btns button, .howpanel footer button, .wtitle, .wclose, .label, #loading, #loading .lcard, .lbar, .emblem, #lcol, #unit", "flex",
            "#unit .lv, .vitals, .vital, .purse, .purse .item, #buffs, #buffs span, #party .pm, #actionbar, .slot, #xpwrap, #zone, #menubtn, #bagbtn, #qarrow, #bossbar, #prompt", "flex",
            "#letterbox .bottom, #screen, .lobby, .menu-list, .menu-list button, .lobby .tip, .hero-tag, .acts button, #party .pboss, .cols, .statgrid, .statgrid > div, .statgrid dt", "flex",
            ".treasure, .treasure span, #menu, #shop, #howto, #menu .panel, #shop .panel, .howpanel, #menu footer, #shop footer, .howpanel footer, #menu .tabs, #menu .tabs button", "flex",
            ".seg, #shop .tabs, .bagwrap, .gear, .gslot, .gslot i, .brow i, .ware > i, .bagtools, .ups, .baglist, .shelf, .brow, .ware, .brow em, .istats em, .ihead, .iglyph, .itype", "flex",
            ".istats li, .cmp, .ibtns, .ivclose, .rarkey, .statwrap, .hero-top, .ring, .quest-log li, .mapwrap, .legend, .legend span, .setting, .setting-btns, .keys, .keys > div", "flex",
            ".keys dt, .offline, .pcodebox, .plist li, .acct, .field, .wallet, .shop-body, .shop-head, .ware .wp, #dchoices, #dnext, .steps li, #screen .card, #screen .btns", "flex",
            "#screen .stats, #screen .stats div, .bagcol, #toast, .nametag, .hero-top .grow, .statgrid dd, #menu .tabs button b", "flex",
        };

        sealed class Rule
        {
            public int index; public DomSelector.Complex sel;
            public int tt, pe, z, order, cuts, scroll; // 0 = says nothing
            public bool hasZ, hasOrder, flex, filter;
            public string icon;
            public Pseudo before, after; public Anim anim;
        }
        static Dictionary<string, List<Rule>> byKey;
        static readonly List<Rule> anyRules = new List<Rule>();

        static void build()
        {
            byKey = new Dictionary<string, List<Rule>>();
            int index = 0;
            for (int i = 0; i + 1 < TABLE.Length; i += 2)
            {
                var sel = DomSelector.parse(TABLE[i]);
                foreach (var cx in sel.list)
                {
                    var r = new Rule { index = ++index, sel = cx };
                    Anim afterAnim = null, beforeAnim = null;
                    foreach (var raw in TABLE[i + 1].Split(';'))
                    {
                        string spec = raw.TrimStart();
                        int eq = spec.IndexOf('=');
                        string k = (eq < 0 ? spec : spec.Substring(0, eq)).Trim(), v = eq < 0 ? "" : spec.Substring(eq + 1);
                        switch (k)
                        {
                            case "upper": r.tt = 1; break;
                            case "tt-none": r.tt = 2; break;
                            case "pe-none": r.pe = 1; break;
                            case "pe-auto": r.pe = 2; break;
                            case "z": r.z = int.Parse(v); r.hasZ = true; break;
                            case "order": r.order = int.Parse(v); r.hasOrder = true; break;
                            case "cuts": r.cuts = int.Parse(v); break;
                            case "scroll": r.scroll = 1; break;
                            case "noscroll": r.scroll = 2; break;
                            case "flex": r.flex = true; break;
                            case "filter": r.filter = true; break;
                            case "icon": r.icon = v.Trim(); break;
                            case "before": r.before = pseudo(v); break;
                            case "after": r.after = pseudo(v); break;
                            case "anim": r.anim = anim(v); break;
                            case "before-anim": beforeAnim = anim(v); break;
                            case "after-anim": afterAnim = anim(v); break;
                            default: JS.warn("DomCss: unknown entry '" + k + "'"); break;
                        }
                    }
                    if (r.before != null) r.before.anim = beforeAnim;
                    if (r.after != null) r.after.anim = afterAnim;
                    var subject = cx.subject;
                    string key = subject.id != null ? "#" + subject.id : subject.classes != null ? "." + subject.classes[0] : subject.tag;
                    if (key == null) { anyRules.Add(r); continue; }
                    List<Rule> l;
                    if (!byKey.TryGetValue(key, out l)) { l = new List<Rule>(); byKey[key] = l; }
                    l.Add(r);
                }
            }
        }
        static Pseudo pseudo(string v)
        {
            int c = v.IndexOf(':');
            return new Pseudo { kind = (c < 0 ? v : v.Substring(0, c)).Trim(), arg = c < 0 ? null : v.Substring(c + 1) };
        }
        static Anim anim(string v)
        {
            var p = v.Split(',');
            var a = new Anim { name = p[0].Trim(), duration = JS.parseFloat(p[1]), steps = int.Parse(p[2]) };
            for (int i = 3; i < p.Length; i++)
            {
                string f = p[i].Trim();
                if (f == "inf") a.infinite = true;
                else if (f == "fwd") a.forwards = true;
                else if (f.StartsWith("trigger:", StringComparison.Ordinal)) a.trigger = f.Substring(8);
            }
            return a;
        }

        // scratch state of one evaluate() call
        static HTMLElement cur;
        static int iTT, iPE, iZ, iOrder, iCuts, iScroll, iIcon, iBefore, iAfter, iAnim;

        /// <summary>Work out the x… fields of an element from the table (and from its inline style).</summary>
        internal static void evaluate(HTMLElement e)
        {
            if (byKey == null) build();
            cur = e;
            iTT = iPE = iZ = iOrder = iCuts = iScroll = iIcon = iBefore = iAfter = iAnim = 0;
            e.xTT = e.xPE = e.xZ = e.xOrder = e.xCuts = 0;
            e.xFlex = e.xScroll = e.xFilter = false;
            e.xIcon = null; e.xBefore = e.xAfter = null; e.xAnim = null;
            List<Rule> l;
            if (e.id.Length > 0 && byKey.TryGetValue("#" + e.id, out l)) run(l);
            var cls = e.classList.items;
            for (int i = 0; i < cls.Count; i++) if (byKey.TryGetValue(dot(cls[i]), out l)) run(l);
            if (byKey.TryGetValue(e.localName, out l)) run(l);
            if (anyRules.Count > 0) run(anyRules);
            var st = e.styleOrNull;
            if (st != null)
            {
                string pe = st.pointerEvents;
                if (pe.Length > 0) e.xPE = pe == "none" ? 1 : 2;
                string cuts = st["--cuts"];
                if (cuts.Length > 0) { double n = JS.parseFloat(cuts); if (!double.IsNaN(n) && n >= 1) e.xCuts = (int)n; }
            }
            cur = null;
        }
        static readonly Dictionary<string, string> dots = new Dictionary<string, string>();
        static string dot(string cls)
        {
            string d;
            if (!dots.TryGetValue(cls, out d)) { if (dots.Count > 2000) dots.Clear(); d = "." + cls; dots[cls] = d; }
            return d;
        }
        static void run(List<Rule> rules)
        {
            var e = cur;
            for (int i = 0; i < rules.Count; i++)
            {
                var r = rules[i];
                if (!r.sel.matches(e, null)) continue;
                if (r.tt != 0 && r.index > iTT) { iTT = r.index; e.xTT = r.tt; }
                if (r.pe != 0 && r.index > iPE) { iPE = r.index; e.xPE = r.pe; }
                if (r.hasZ && r.index > iZ) { iZ = r.index; e.xZ = r.z; }
                if (r.hasOrder && r.index > iOrder) { iOrder = r.index; e.xOrder = r.order; }
                if (r.cuts != 0 && r.index > iCuts) { iCuts = r.index; e.xCuts = r.cuts; }
                if (r.scroll != 0 && r.index > iScroll) { iScroll = r.index; e.xScroll = r.scroll == 1; }
                if (r.icon != null && r.index > iIcon) { iIcon = r.index; e.xIcon = r.icon; }
                if (r.before != null && r.index > iBefore) { iBefore = r.index; e.xBefore = r.before; }
                if (r.after != null && r.index > iAfter) { iAfter = r.index; e.xAfter = r.after; }
                if (r.anim != null && r.index > iAnim) { iAnim = r.index; e.xAnim = r.anim; }
                if (r.flex) e.xFlex = true;
                if (r.filter) e.xFilter = true;
            }
        }
    }
}
