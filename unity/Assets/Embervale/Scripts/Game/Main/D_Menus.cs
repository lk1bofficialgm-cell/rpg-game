// Port of src/main.ts lines 2751–2929 and 3163–3306 (part D): MENU_TITLES, the Hero tab of the pause menu (stats, equipment, bag,
// item cards, equip / unequip / salvage, openBag, updateBagDot), the focus helpers, renderMenu with every tab, the menu
// buttons, and the death and victory screens. Also init_D(), the start-up statements of the whole part D range (2751–3530).
// Buffs and shops (2930–3162) are in D_Shops.cs; click-to-move and input wiring (3307–3530) in D_Input.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.Icons;
using static Embervale.Fx;
using static Embervale.Loot;
using static Embervale.Online;

namespace Embervale
{
    public static partial class Game
    {
        public static readonly Dictionary<string, string> MENU_TITLES = new Dictionary<string, string> { ["hero"] = "Hero", ["journal"] = "Journal", ["map"] = "Map", ["online"] = "Online", ["settings"] = "Settings" };
        // ---------- Hero tab: stats, equipment, bag ----------
        public static string selItem = null;
        public static string pct(double v) => $"{JS.str(Math.round(v))}%";
        /// <summary>where: 'bag' | 'gear' | 'sell'</summary>
        public static string itemCard(Item it, string where)
        {
            Item worn; gear.TryGetValue(it.slot, out worn);
            var diff = where == "bag" ? score(it) - score(worn) : 0;
            var cmp = where == "bag" && worn != null
                ? $"<div class=\"cmp {(diff >= 0 ? "up" : "down")}\">{icon(diff >= 0 ? "up" : "down", 12)}<span>{(diff >= 0 ? "Better" : "Worse")} than your {worn.name}</span></div>"
                : where == "bag" ? $"<div class=\"cmp up\">{icon("up", 12)}<span>You wear nothing in this slot</span></div>" : where == "gear" ? "<div class=\"cmp worn\"><span>You are wearing this</span></div>" : "";
            // Every stat shows what changes versus what you wear now; stats you'd lose are crossed out.
            string delta(string k, double v)
            {
                if (where != "bag" || worn == null) return "";
                double wv; if (!worn.stats.TryGetValue(k, out wv)) wv = 0;
                var d = v - wv;
                return $"<em class=\"{(d > 0 ? "up" : d < 0 ? "down" : "same")}\">{(d > 0 ? "+" + JS.str(d) : d < 0 ? "−" + JS.str(-d) : "same")}</em>";
            }
            var lost = where == "bag" && worn != null
                ? string.Join("", worn.stats.Where((kv) => !it.stats.ContainsKey(kv.Key)).Select((kv) => $"<li class=\"lost\"><span>{STAT_TEXT[kv.Key](kv.Value)}</span><em class=\"down\">lost</em></li>"))
                : "";
            var stats = string.Join("", it.stats.Select((kv) => $"<li><span>{STAT_TEXT[kv.Key](kv.Value)}</span>{delta(kv.Key, kv.Value)}</li>")) + lost;
            var power = it.power != null ? $"<div class=\"power\"><span class=\"tag\">Power</span><p>{POWERS[it.power].text}</p></div>" : "";
            var btns = where == "bag"
                ? $"<button class=\"rbtn {(diff >= 0 ? "primary" : "")}\" id=\"it-equip\">Equip</button><button class=\"rbtn danger\" id=\"it-salvage\">Salvage for {JS.str(salvageValue(it))} gold</button>"
                : $"<button class=\"rbtn\" id=\"it-unequip\"{(bag.Count >= BAG_MAX ? " disabled title=\"Your bag is full\"" : "")}>{(bag.Count >= BAG_MAX ? "Bag full: cannot take off" : "Take off")}</button>";
            // The item tag: glyph plate, name, a stamped rarity plate, then the stat ledger.
            return $"<div class=\"icard r{it.rarity}\"><div class=\"ihead\"><i class=\"iglyph\">{SLOT_ICON[it.slot]}</i><div class=\"ititle\"><div class=\"iname\">{it.name}</div><div class=\"itype\"><span class=\"tag rar\">{RARITY[it.rarity].name}</span><span>{SLOT_NAMES[it.slot]} · level {JS.str(it.ilvl)}</span></div></div></div><ul class=\"istats\">{stats}</ul>{power}{cmp}<div class=\"ibtns\">{btns}</div></div>";
        }
        /// <summary>'bag' | 'stats'</summary>
        public static string heroView = "bag";
        public static void renderHero(HTMLElement body)
        {
            var need = xpNeed(P.lvl);
            var sel = bag.FirstOrDefault((i) => i.id == selItem) ?? gear.Values.FirstOrDefault((i) => i?.id == selItem) ?? null;
            var selWhere = sel != null && bag.Contains(sel) ? "bag" : "gear";
            var listScroll = body.querySelector(".baglist")?.scrollTop ?? 0;
            var seg = $@"<div class=""seg"" role=""tablist"">
      <button role=""tab"" aria-selected=""{(heroView == "bag" ? "true" : "false")}"" data-hv=""bag"" class=""{(heroView == "bag" ? "on" : "")}"">Bag and gear</button>
      <button role=""tab"" aria-selected=""{(heroView == "stats" ? "true" : "false")}"" data-hv=""stats"" class=""{(heroView == "stats" ? "on" : "")}"">Stats</button>
    </div>";
            var treasures = $@"<div class=""treasure"">
      <span><i class=""ic coin""></i><b>{JS.str(P.gold)}</b> gold</span>
      <span><i class=""ic flask""></i><b>{JS.str(P.potions)}</b> {(P.potions == 1 ? "potion" : "potions")}</span>
      <span><i class=""ic key""></i><b>{JS.str(P.keys)}</b> {(P.keys == 1 ? "key" : "keys")}</span>
      <span><i class=""ic shard{(shards != 0 ? "" : " dim")}""></i><b>{JS.str(shards)}/2</b> ember shards</span>
    </div>";
            if (heroView == "stats")
            {
                string row(string k, string v, string note = "") => $"<div><dt>{k}</dt><dd>{v}{(note.Length > 0 ? $"<small>{note}</small>" : "")}</dd></div>";
                body.innerHTML = $@"{seg}
    <div class=""statwrap"">
      <section>
        <div class=""hero-top"">
          <div class=""ring""><span>Level</span><b>{JS.str(P.lvl)}</b></div>
          <div class=""grow""><div class=""label"">Experience <b class=""count"">{JS.str(P.xp)} / {JS.str(need)}</b></div><div class=""meter xp"" style=""--cuts:20""><i style=""width:{JS.str((P.xp / need) * 100)}%""></i></div><small>{JS.str(need - P.xp)} XP to level {JS.str(P.lvl + 1)}</small></div>
        </div>
        <div class=""label"">Strength</div>
        <dl class=""statgrid"">
          {row("Health", $"{JS.str(Math.ceil(P.hp))} / {JS.str(P.maxHp)}")}
          {row("Magic", $"{JS.str(Math.floor(P.mp))} / {JS.str(P.maxMp)}")}
          {row("Attack", JS.str(atk()))}
          {row("Armor", JS.str(G.armor), $"blocks {pct(armorCut() * 100)}")}
          {row("Critical chance", pct(critChance() * 100))}
          {row("Critical damage", $"×{JS.toFixed(critMult(), 2)}")}
          {row("Attack speed", $"+{JS.str(G.atkSpeed)}%")}
          {row("Move speed", $"+{JS.str(G.move)}%")}
          {row("Better loot", $"+{JS.str(G.find)}%")}
          {row("Gold found", $"+{JS.str(G.gold)}%")}
        </dl>
      </section>
      <section>
        <div class=""label"">Carrying</div>
        <dl class=""statgrid one"">
          {row("<i class=\"ic coin\"></i>Gold", JS.str(P.gold))}
          {row("<i class=\"ic flask\"></i>Potions", JS.str(P.potions))}
          {row("<i class=\"ic key\"></i>Keys", JS.str(P.keys))}
          {row($"<i class=\"ic shard{(shards != 0 ? "" : " dim")}\"></i>Ember shards", $"{JS.str(shards)} / 2")}
        </dl>
        <div class=""label"">So far</div>
        <dl class=""statgrid one"">
          {row("Monsters slain", JS.str(kills))}
          {row("Deepest floor", depthBest != 0 ? JS.str(depthBest) : "None yet")}
          {row("Time played", $"{JS.str(Math.floor(playTime / 3600))}h {JS.padStart(JS.str(Math.floor((playTime % 3600) / 60)), 2, '0')}m")}
        </dl>
      </section>
    </div>";
            }
            else
            {
                var upCount = bag.Count((i) => score(i) > score(gear.TryGetValue(i.slot, out var w) ? w : null));
                var full = bag.Count >= BAG_MAX;
                // What an item is worth to you, as one number against what you wear in that slot.
                string mark(Item it)
                {
                    var d = Math.round(score(it) - score(gear.TryGetValue(it.slot, out var w) ? w : null));
                    return d > 0 ? $"<em class=\"up\">{icon("up", 12)}{JS.str(d)}</em>" : d < 0 ? $"<em class=\"down\">{icon("down", 12)}{JS.str(-d)}</em>" : "<em class=\"same\">same</em>";
                }
                var hint = bag.Count > 0 ? "Pick an item to read it. A green arrow means it beats what you wear."
                  : gear.Count > 0 ? "Your bag is empty. Pick a worn piece to read it. Monsters and chests drop more."
                  : "Nothing here yet. Monsters and chests drop gear: walk over it to pick it up.";
                // PORT: the nested template pieces are built first; the markup is the same, character for character.
                var gearHtml = string.Join("", SLOTS.Select((sl) =>
                {
                    Item it; gear.TryGetValue(sl, out it);
                    return $"<button class=\"gslot {(it != null ? $"r{it.rarity}" : "empty")} {(it != null && it.id == selItem ? "sel" : "")}\" data-gear=\"{sl}\" {(it != null ? "" : "tabindex=\"-1\"")} aria-label=\"{SLOT_NAMES[sl]}: {(it != null ? it.name : "empty")}\"><i>{SLOT_ICON[sl]}</i><small>{SLOT_NAMES[sl]}</small><span>{(it != null ? it.name : "Empty")}</span></button>";
                }));
                var anyJunk = bag.Any((i) => i.rarity <= 1);
                var bagtools = upCount != 0 || anyJunk ? $"<div class=\"bagtools\">{(upCount != 0 ? $"<b class=\"ups\">{icon("up", 12)}{upCount} better than what you wear</b>" : "<span></span>")}{(anyJunk ? "<button class=\"mini\" id=\"salv-all\">Salvage common and magic</button>" : "")}</div>" : "";
                var bagHtml = string.Join("", bag.Select((it) =>
                {
                    var better = score(it) > score(gear.TryGetValue(it.slot, out var w) ? w : null);
                    return $"<button class=\"brow r{it.rarity} {(it.id == selItem ? "sel" : "")}\" data-bag=\"{it.id}\" aria-label=\"{it.name}{(better ? ", better than what you wear" : "")}\"><i>{SLOT_ICON[it.slot]}</i><span>{it.name}</span>{mark(it)}</button>";
                }));
                var itemview = sel != null ? $"<button class=\"ivclose\" id=\"iv-close\" aria-label=\"Close item\"></button>{itemCard(sel, selWhere)}" : $"<div class=\"ivempty\"><p>{hint}</p><div class=\"rarkey\"><span class=\"tag rar r0\">Common</span><span class=\"tag rar r1\">Magic</span><span class=\"tag rar r2\">Rare</span><span class=\"tag rar r3\">Legendary</span></div></div>";
                body.innerHTML = $@"{seg}
    <div class=""bagwrap"">
      <section class=""wear"">
        <div class=""label"">Wearing</div>
        <div class=""gear"">{gearHtml}</div>
        {treasures}
      </section>
      <section class=""bagcol {(full ? "full" : "")}"">
        <div class=""label"">Bag <b class=""count"">{bag.Count} / {BAG_MAX}</b></div>
        <div class=""meter bagfill"" style=""--cuts:{BAG_MAX}""><i style=""width:{JS.str(((double)bag.Count / BAG_MAX) * 100)}%""></i></div>
        {bagtools}
        <div class=""baglist"">{bagHtml}</div>
        {(full ? "<p class=\"hint warn\">Your bag is full. Salvage or sell something before you pick up more.</p>" : "")}
        {(sel != null ? "" : $"<p class=\"hint pick\">{hint}</p>")}
      </section>
      <div id=""itemview"" class=""{(sel != null ? "open" : "")}"">{itemview}</div>
    </div>";
            }
            var list = body.querySelector(".baglist");
            if (list != null) list.scrollTop = listScroll; // the list is rebuilt on every pick: keep its place
            body.querySelectorAll("[data-hv]").ForEach((b) => { b.onclick = (e) => { heroView = b.dataset["hv"]; sfx.ui(); renderMenu(); }; });
            body.querySelectorAll("[data-bag]").ForEach((b) => { b.onclick = (e) => { selItem = selItem == b.dataset["bag"] ? null : b.dataset["bag"]; sfx.ui(); renderMenu(); }; });
            body.querySelectorAll("[data-gear]").ForEach((b) => { b.onclick = (e) => { Item it; gear.TryGetValue(b.dataset["gear"], out it); if (it != null) { selItem = selItem == it.id ? null : it.id; sfx.ui(); renderMenu(); } }; });
            var cl = body.querySelector("#iv-close");
            if (cl != null) cl.onclick = (e) => { selItem = null; renderMenu(); };
            var eq = body.querySelector("#it-equip");
            if (eq != null && sel != null) eq.onclick = (e) => equip(sel);
            var sv = body.querySelector("#it-salvage");
            if (sv != null && sel != null) sv.onclick = (e) => salvage(new List<Item> { sel });
            var un = body.querySelector("#it-unequip");
            if (un != null && sel != null) un.onclick = (e) => unequip(sel.slot);
            var sa = body.querySelector("#salv-all");
            if (sa != null) sa.onclick = (e) => salvage(bag.Where((i) => i.rarity <= 1).ToList());
        }
        /** Open straight to the bag (I key, bag buttons). */
        public static void openBag()
        {
            if (mode == "menu" && menuTab == "hero" && heroView == "bag") { closeMenu(); return; }
            heroView = "bag";
            if (mode == "menu") { menuTab = "hero"; renderMenu(); } else openMenu("hero");
        }
        /** A dot on the bag buttons when something in the bag beats what you wear. */
        public static void updateBagDot()
        {
            var n = bag.Count((i) => score(i) > score(gear.TryGetValue(i.slot, out var w) ? w : null));
            foreach (var el in document.querySelectorAll("#bagdot, .bagdot")) { el.hidden = n == 0; el.textContent = n != 0 ? n.ToString() : ""; }
        }
        public static void equip(Item it)
        {
            var i = bag.IndexOf(it);
            if (i < 0) return;
            bag.RemoveAt(i);
            Item old; gear.TryGetValue(it.slot, out old);
            if (old != null) bag.Add(old);
            gear[it.slot] = it;
            applyGear();
            sfx.level();
            selItem = it.id;
            save();
            renderMenu();
        }
        public static void unequip(string slot)
        {
            Item it; gear.TryGetValue(slot, out it);
            if (it == null) return;
            if (bag.Count >= BAG_MAX) { toast("Your bag is full"); return; }
            gear.Remove(slot);
            bag.Add(it);
            applyGear();
            save();
            renderMenu();
        }
        public static void salvage(List<Item> items)
        {
            double g = 0;
            foreach (var it in items) { var i = bag.IndexOf(it); if (i >= 0) { bag.RemoveAt(i); g += salvageValue(it); } }
            if (g == 0) return;
            P.gold += g;
            sfx.coin();
            toast($"Salvaged for {JS.str(g)} gold");
            selItem = null;
            save();
            renderMenu();
        }

        // (Buffs and shops, TS 2930–3162: D_Shops.cs)

        /** Menus are rebuilt from templates on every click. These two put keyboard focus back on the same control afterwards. */
        public static string focusKey(HTMLElement root)
        {
            var a = document.activeElement;
            if (a == null || !root.contains(a)) return "";
            if (a.id.Length > 0) return $"#{a.id}";
            foreach (var k in new[] { "bag", "gear", "hv", "w", "s", "st" }) if (!string.IsNullOrEmpty(a.dataset[k])) return $"[data-{k}=\"{a.dataset[k]}\"]";
            return "?";
        }
        public static void refocus(HTMLElement root, string key)
        {
            if (key.Length > 0) (root.querySelector(key == "?" ? ".sel" : key) ?? root.querySelector(".sel, .ibtns button"))?.focus();
        }
        public static void renderMenu()
        {
            byId("menutitle").textContent = MENU_TITLES[menuTab];
            document.querySelectorAll("#menu .tabs button").ForEach((b) => { b.classList.toggle("on", b.dataset["tab"] == menuTab); b.setAttribute("aria-selected", b.dataset["tab"] == menuTab ? "true" : "false"); });
            var body = byId("menubody");
            body.dataset["tab"] = menuTab;
            var fkey = focusKey(body);
            Engine.queueMicrotask(() => refocus(body, fkey));
            if (menuTab == "hero")
            {
                renderHero(body);
            }
            else if (menuTab == "journal")
            {
                var lore = loreStones.Where((l) => flags.Contains($"secret:lore:{JS.str(l.i)}")).ToList();
                var cracks = flags.Count((f) => f.StartsWith("secret:crack", StringComparison.Ordinal));
                var totalCracks = dungeons.Aggregate(0, (n, d) => n + d.cracks.Count);
                var places = new[] { "secret:fountain", "secret:boulder" }.Count((f) => flags.Contains(f));
                var st = (int)stage;
                var titles = QUEST_TITLES.Count();
                // PORT: the nested template pieces are built first; the markup is the same, character for character.
                var log = string.Join("", QUEST_TITLES.Take(st + 1).Select((t, i) => $"<li class=\"{(i < stage ? "done" : "now")}\">{icon(i < stage ? "check" : "right", 12)}<span>{t}</span></li>"))
                    + (stage < titles - 1 ? $"<li class=\"later\"><i></i><span>{JS.str(titles - 1 - stage)} more {(titles - 1 - stage == 1 ? "step" : "steps")}, not yet known</span></li>" : "");
                var runes = lore.Count > 0 ? string.Join("", lore.Select((l) => $"<blockquote>{l.text}</blockquote>")) : "<p class=\"hint\">None read yet. Rune stones stand away from the roads. Walk up to one and read it.</p>";
                body.innerHTML = $@"
    <div class=""cols"">
      <section>
        <div class=""label"">Quest</div>
        <div class=""quest-now""><span class=""tag"">Now</span><p>{QUESTS[st].text()}</p></div>
        <ol class=""quest-log"">{log}</ol>
      </section>
      <section>
        <div class=""label"">Secrets <b class=""count"">{JS.str(secretCount())} / {JS.str(SECRET_TOTAL)}</b></div>
        <div class=""meter secret"" style=""--cuts:{JS.str(SECRET_TOTAL)}""><i style=""width:{JS.str(((double)secretCount() / SECRET_TOTAL) * 100)}%""></i></div>
        <dl class=""statgrid one"">
          <div><dt>Rune stones read</dt><dd>{lore.Count} / {LORE.Count()}</dd></div>
          <div><dt>Secret rooms found</dt><dd>{cracks} / {totalCracks}</dd></div>
          <div><dt>Hidden places</dt><dd>{places} / 2</dd></div>
        </dl>
        <div class=""label"">Rune stones</div>
        {runes}
      </section>
    </div>";
            }
            else if (menuTab == "online")
            {
                renderOnlineTab(body);
            }
            else if (menuTab == "map")
            {
                // Legend pips use the colours drawMap paints with; the same filter as the map is applied to both in CSS.
                string pip(string c, string t, string cls = "") => $"<span><i class=\"{cls}\" style=\"background:{c}\"></i>{t}</span>";
                var legend = dungeon != null
                  ? pip("#fff", "You") + pip("transparent", "Quest", "ring") + pip("#ffd23f", "Key") + pip("#9a6a3a", "Locked door") + pip("#8a4a4a", "Spikes") + pip("#ff4a3a", "Monster") + pip("#7fe3ff", "Way out")
                  : pip("#fff", "You") + pip("transparent", "Quest", "ring") + pip("#ffe14a", "People") + pip("#ff4a3a", "Monster") + pip("#c28a3a", "Chest") + pip("#111", "Cave", "box") + pip("#7fe3ff", "Rune stone you have read");
                body.innerHTML = $@"<div class=""mapwrap""><canvas id=""bigmap"" width=""440"" height=""440""></canvas>
      <div class=""mapside"">
        <div class=""maptitle"">{(dungeon != null ? dungeon.def.name : "The Valley of Embervale")}</div>
        <div class=""label"">Marks</div>
        <div class=""legend"">{legend}</div>
        <p class=""hint"">{(dungeon != null ? "You only see the rooms you have walked through." : "The ring marks where your quest goes next.")}</p>
      </div></div>";
                var c = byId("bigmap");
                drawMap(c.getContext("2d"), c.width);
            }
            else
            {
                var gfxOpts = string.Join("", new[] { new[] { "auto", $"Auto (now {new[] { "lowest", "low", "medium", "high" }[(int)gfx]})" }, new[] { "3", "High" }, new[] { "2", "Medium" }, new[] { "1", "Low" }, new[] { "0", "Lowest" } }
                    .Select((o) => $"<option value=\"{o[0]}\" {(gfxPick == o[0] ? "selected" : "")}>{o[1]}</option>"));
                body.innerHTML = $@"
    <div class=""cols"">
      <section>
        <div class=""label"">Game</div>
        <div class=""setting""><span>Music and sound</span><button id=""s-sound"" class=""toggle {(isMuted() ? "" : "on")}"" role=""switch"" aria-checked=""{(!isMuted() ? "true" : "false")}"">{(isMuted() ? "Off" : "On")}</button></div>
        <div class=""setting""><label for=""s-cam"">Camera speed</label><input id=""s-cam"" type=""range"" min=""0.4"" max=""2"" step=""0.1"" value=""{JS.str(camSens)}""></div>
        <div class=""setting""><label for=""s-gfx"">Graphics</label><span class=""pick""><select id=""s-gfx"">{gfxOpts}</select></span></div>
        <p class=""hint"">Lower graphics if the game stutters on your device.</p>
        <div class=""label"">Save</div>
        <p class=""hint"">The game saves by itself as you play{(online.signedIn ? $", and to the cloud as {online.name}" : "")}.</p>
        <div class=""setting-btns""><button id=""s-save"" class=""rbtn"">Save now</button><button id=""s-how"" class=""rbtn"">How to play</button><button id=""s-quit"" class=""rbtn danger"">Save and quit to title</button></div>
      </section>
      <section>
        <div class=""label"">Controls</div>
        {controlsHTML()}
      </section>
    </div>";
                byId("s-sound").onclick = (e) => { toggleMute(); renderMenu(); };
                byId("s-cam").oninput = (e) => { camSens = JS.Number(e.target.value); };
                byId("s-gfx").onchange = (e) =>
                {
                    gfxPick = e.target.value;
                    try { localStorage.setItem(GFX_KEY, gfxPick); } catch { /* ignore */ }
                    gfx = gfxPick == "auto" ? (mobile ? 2 : 3) : JS.Number(gfxPick);
                    applyGfx();
                };
                byId("s-how").onclick = (e) => showHowTo();
                byId("s-save").onclick = (e) => { save(); toast("Game saved"); byId("s-save").textContent = "Saved"; };
                byId("s-quit").onclick = (e) => { save(); location.reload(); };
            }
        }

        public static void showDeath()
        {
            mode = "dead";
            screen.hidden = false;
            screen.className = "dead";
            var toll = Math.floor(P.gold * 0.25);
            screen.innerHTML = $@"<div class=""card""><div class=""kicker tag"">Defeated</div><h1>You fell</h1>
    <div class=""sub"">{(toll != 0 ? $"You will wake in the village. {JS.str(toll)} of your {JS.str(P.gold)} gold stays where you fell." : "You will wake in the village. You had no gold to lose.")}</div>
    <div class=""btns""><button id=""b-rise"" class=""primary"">Wake in the village</button></div>
    <div class=""note"">Your level, gear and quest are safe.</div></div>";
            byId("b-rise").onclick = (e) =>
            {
                var lost = Math.floor(P.gold * 0.25);
                P.gold -= lost;
                // If you fell inside a dungeon, wake up outside in the village, not in the dark.
                leaveDungeonWorld();
                bossBar.hidden = true;
                P.x = SPAWN.x; P.z = SPAWN.z; P.face = Math.PI;
                P.kbx = P.kbz = 0;
                camYaw = 0;
                camPos.set(P.x, P.y + 10, P.z + 8);
                P.hp = P.maxHp; P.mp = P.maxMp; P.st = P.maxSt;
                P.state = "idle"; P.iframes = 2;
                screen.hidden = true;
                mode = "play";
                if (lost != 0) toast($"Lost {JS.str(lost)} gold");
                save();
            };
        }
        public static void victory()
        {
            mode = "victory";
            var mins = Math.floor(playTime / 60);
            Engine.setTimeout(() =>
            {
                screen.hidden = false;
                screen.className = "victory";
                screen.innerHTML = $@"<div class=""card""><div class=""kicker tag"">Victory</div><h1>The valley is saved</h1>
      <div class=""sub"">The Stone Warden sleeps again. You earned 300 gold and 500 XP.</div>
      <div class=""stats""><div><b>{JS.str(P.lvl)}</b>Level</div><div><b>{JS.str(kills)}</b>Monsters slain</div><div><b>{JS.str(mins)}m</b>Time played</div><div><b>{chests.Count((c) => c.opened)}/{chests.Count}</b>Chests opened</div></div>
      <div class=""btns""><button id=""b-keep"" class=""primary"">Keep exploring</button></div>
      <div class=""note"">{(SECRET_TOTAL - secretCount() > 0 ? $"The Endless Depths and {JS.str(SECRET_TOTAL - secretCount())} hidden secrets are still out there." : "The Endless Depths go down forever. See how far you get.")}</div></div>";
                byId("b-keep").onclick = (e) => { screen.hidden = true; mode = "play"; save(); };
            }, 1200);
        }

        // =====================================================================
        // Start-up statements of lines 2751–3530 (part D), in TS order
        // =====================================================================
        public static Task init_D()
        {
            // BUFF_INFO, SHOPS, shopEl (TS 2935–3049)
            init_D_shops();

            // the menu buttons (TS 3254–3264)
            document.querySelectorAll("#menu .tabs button").ForEach((b) =>
            {
                b.onclick = (e) => { menuTab = b.dataset["tab"]; sfx.ui(); renderMenu(); };
            });
            byId("menuclose").onclick = (e) => closeMenu();
            byId("resume").onclick = (e) => closeMenu();
            byId("menubtn").addEventListener("pointerdown", (Event e) => { e.stopPropagation(); audioStart(); if (mode == "menu") closeMenu(); else openMenu(); });
            // open on click (after the finger lifts), so the same tap can't land on the menu that just opened
            byId("bagbtn").addEventListener("pointerdown", (Event e) => e.stopPropagation());
            byId("bagbtn").addEventListener("click", (Event e) => { e.stopPropagation(); audioStart(); openBag(); });
            byId("slot-bag").addEventListener("click", () => openBag());
            Engine.setInterval(updateBagDot, 1000);

            // click-to-move and input wiring (TS 3307–3530)
            init_D_input();
            return Task.CompletedTask; // PORT: nothing in this range awaits

        }
    }
}
