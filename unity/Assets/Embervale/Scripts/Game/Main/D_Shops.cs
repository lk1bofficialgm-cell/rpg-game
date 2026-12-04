// Port of src/main.ts lines 2930–3162 (part D): buffs and elixirs (Buff, buffs, BUFF_INFO, tickBuffs), shops (Ware, ShopDef,
// shopStock, RESTOCK, itemPrice, sellPrice, stockOf, itemWare, elixir, gamble, SHOPS, openShop, closeShop, renderShop).
// The Hero tab, focus helpers, renderMenu and the death / victory screens are in D_Menus.cs; input is in D_Input.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static Embervale.Icons;
using static Embervale.Fx;
using static Embervale.Loot;

namespace Embervale
{
    public static partial class Game
    {
        // =====================================================================
        // Shops: buy and sell with the village vendors
        // =====================================================================
        // type Buff = 'might' | 'iron' | 'wind' | 'fortune';  (a plain string)
        public static Dictionary<string, double> buffs = new Dictionary<string, double> { ["might"] = 0, ["iron"] = 0, ["wind"] = 0, ["fortune"] = 0 };
        /// <summary>TS `{ name: string; icon: string; text: string }`</summary>
        public class BuffInfo { public string name, icon, text; }
        public static Dictionary<string, BuffInfo> BUFF_INFO; // set in init_D_shops() (calls icon())
        public static void tickBuffs(double dt)
        {
            // PORT: walk a copy of the keys: the loop writes buffs[k]
            foreach (var k in buffs.Keys.ToList())
            {
                if (buffs[k] > 0) { buffs[k] = Math.max(0, buffs[k] - dt); if (buffs[k] == 0) toast($"{BUFF_INFO[k].name} wore off"); }
            }
            var el = byId("buffs");
            var on = buffs.Keys.Where((k) => buffs[k] > 0).ToList();
            var html = string.Join("", on.Select((k) => $"<span title=\"{BUFF_INFO[k].name}: {BUFF_INFO[k].text}\">{BUFF_INFO[k].icon}<b>{JS.str(Math.floor(buffs[k] / 60))}:{JS.padStart(JS.str(Math.floor(buffs[k] % 60)), 2, '0')}</b></span>"));
            if (el.dataset["h"] != html) { el.innerHTML = html; el.dataset["h"] = html; }
        }

        public class Ware
        {
            public string id; public string name; public string icon; public string desc; public double price;
            public Item item; public int? rarity; public bool? soldOut;
            /** run the purchase; return an error message to cancel */
            public Func<string> buy;
        }
        public class ShopDef { public string id; public string name; public string keeper; public Func<string> greet; public Func<List<Ware>> wares; public bool restock; public bool sells; }
        /// <summary>TS `{ at: number; items: Item[] }`</summary>
        public class ShopStock { public double at; public List<Item> items; }
        public static Dictionary<string, ShopStock> shopStock = new Dictionary<string, ShopStock>();
        public const double RESTOCK = 240; // seconds of play
        public static double itemPrice(Item it) => Math.round(salvageValue(it) * 4 + it.ilvl * 3 + (it.power != null ? 250 : 0));
        public static double sellPrice(Item it) => Math.round(salvageValue(it) * 1.25);

        /** Items a vendor has on its shelf (re-rolled every few minutes of play). */
        public static List<Item> stockOf(string id, Func<List<Item>> make)
        {
            ShopStock s;
            shopStock.TryGetValue(id, out s);
            if (s != null && playTime - s.at < RESTOCK) return s.items;
            var items = make();
            shopStock[id] = new ShopStock { at = playTime, items = items };
            return items;
        }
        public static Ware itemWare(string shop, Item it, double mult = 1) => new Ware
        {
            id = it.id, name = it.name, icon = SLOT_ICON[it.slot], desc = $"{RARITY[it.rarity].name} {SLOT_NAMES[it.slot]}", price = Math.round(itemPrice(it) * mult),
            item = it, rarity = it.rarity,
            buy = () =>
            {
                if (bag.Count >= BAG_MAX) return "Your bag is full. Sell something first.";
                ShopStock s;
                shopStock.TryGetValue(shop, out s);
                if (s != null) s.items = s.items.Where((x) => x != it).ToList();
                bag.Add(it);
                return null;
            },
        };
        public static Ware elixir(string k, double price, double mins) => new Ware
        {
            id = $"elixir-{k}", name = BUFF_INFO[k].name, icon = BUFF_INFO[k].icon, desc = $"{BUFF_INFO[k].text} for {JS.str(mins)} minutes. Drink it right away.", price = price,
            buy = () => { buffs[k] = Math.max(buffs[k], 0) + mins * 60; sfx.heal(); return null; },
        };
        public static Ware gamble(string slot, double price, string label) => new Ware
        {
            id = $"gamble-{slot}", name = $"Mystery {label}", icon = icon("unknown"), desc = $"A sealed {label.ToLowerInvariant()}. Could be anything, even legendary.", price = price, rarity = 1,
            buy = () =>
            {
                if (bag.Count >= BAG_MAX) return "Your bag is full. Sell something first.";
                var it = makeItem(itemLevel() + 1, new MakeItemOpts { slot = slot, find = G.find + 60, minRarity = 1, legendaryBonus = 6 });
                bag.Add(it);
                toast($"It was… {it.name}!", $"r{it.rarity}");
                if (it.rarity >= 2) sparks.burst(P.x, P.y + 1.5, P.z, RARITY[it.rarity].color, 40, 4, 0.1, 1.2, -1, 3);
                return null;
            },
        };

        public static Dictionary<string, ShopDef> SHOPS; // set in init_D_shops()
        static Dictionary<string, ShopDef> makeShops() => new Dictionary<string, ShopDef>
        {
            ["pip"] = new ShopDef
            {
                id = "pip", name = "Pip's Goods", keeper = "Pip the Merchant", sells = true,
                greet = () => new[] { "Fresh potions! Strange brews! Everything a hero needs!", "Back again? I just got a new crate in!", "Selling junk? I buy junk. Pip buys everything." }[(int)Math.floor(Math.random() * 3)],
                wares = () => new List<Ware>
                {
                    new Ware { id = "pot1", name = "Health Potion", icon = icon("potion"), desc = "Heals 50% of your Health. Drink with R.", price = 15, buy = () => { P.potions += 1; return null; } },
                    new Ware { id = "pot3", name = "Potion Bundle (3)", icon = icon("potion"), desc = "Three potions, a little cheaper.", price = 40, buy = () => { P.potions += 3; return null; } },
                    new Ware { id = "key", name = "Dungeon Key", icon = icon("key"), desc = "Opens one locked door in any dungeon.", price = 35, buy = () => { P.keys += 1; return null; } },
                    elixir("might", 60, 3),
                    elixir("iron", 50, 3),
                    elixir("wind", 40, 3),
                    elixir("fortune", 90, 5),
                },
            },
            ["bram"] = new ShopDef
            {
                id = "bram", name = "Bram's Forge", keeper = "Bram the Blacksmith", sells = true, restock = true,
                greet = () => P.sword < SWORDS.Count - 1 ? $"Steel for sale, and I can forge you a {SWORDS[(int)P.sword + 1].name}." : "Finest steel in the valley. Have a look.",
                wares = () =>
                {
                    // PORT: SWORDS[P.sword + 1] is undefined past the last sword
                    var next = (int)P.sword + 1 < SWORDS.Count ? SWORDS[(int)P.sword + 1] : null;
                    var forge = next != null ? new List<Ware> { new Ware
                    {
                        id = "forge", name = $"Forge: {next.name}", icon = icon("forge"), desc = $"Upgrade your sword's core: +{JS.str(next.atk)} Attack (was +{JS.str(SWORDS[(int)P.sword].atk)}).", price = next.cost, rarity = 2,
                        buy = () => { P.sword++; setSwordGlow(); sfx.level(); sparks.burst(P.x, P.y + 1.2, P.z, "#ffb347", 40, 5, 0.1, 1, -1, 3); if (stage == 3) setStage(4); return null; },
                    } } : new List<Ware>();
                    var items = stockOf("bram", () => new List<string> { "weapon", "weapon", "helm", "armor", "gloves", "boots" }.Select((slot, i) =>
                        makeItem(itemLevel() + 1, new MakeItemOpts { slot = slot, minRarity = i < 2 ? 2 : 1, find = 20 })).ToList());
                    return forge.Concat(items.Select((it) => itemWare("bram", it))).ToList();
                },
            },
            ["kaito"] = new ShopDef
            {
                id = "kaito", name = "Blades of the Wanderer", keeper = "Kaito the Wanderer", sells = false, restock = true,
                greet = () => new[] { "Blades from across the sea. Each one has a story.", "A blade chooses its owner. Look closely." }[(int)Math.floor(Math.random() * 2)],
                wares = () => stockOf("kaito", () => new List<Item>
                {
                    makeItem(itemLevel() + 2, new MakeItemOpts { slot = "weapon", minRarity = 2, find = 60 }),
                    makeItem(itemLevel() + 2, new MakeItemOpts { slot = "weapon", minRarity = 2, find = 60 }),
                    makeItem(itemLevel() + 3, new MakeItemOpts { slot = "weapon", minRarity = 3 }),
                }).Select((it) => itemWare("kaito", it, 1.15)).ToList(),
            },
            ["mira"] = new ShopDef
            {
                id = "mira", name = "Starlight Curios", keeper = "Mira the Star Mage", sells = false, restock = true,
                greet = () => new[] { "Rings that hum, charms that glow. And sealed boxes, if you feel lucky.", "The stars favor the bold. Try a mystery box?" }[(int)Math.floor(Math.random() * 2)],
                wares = () => new List<Ware>
                {
                    gamble("ring", 90, "Ring"),
                    gamble("amulet", 120, "Amulet"),
                    gamble("weapon", 150, "Weapon"),
                }.Concat(stockOf("mira", () => new List<Item>
                {
                    makeItem(itemLevel() + 1, new MakeItemOpts { slot = "ring", minRarity = 1, find = 40 }),
                    makeItem(itemLevel() + 1, new MakeItemOpts { slot = "ring", minRarity = 2 }),
                    makeItem(itemLevel() + 1, new MakeItemOpts { slot = "amulet", minRarity = 2 }),
                }).Select((it) => itemWare("mira", it))).ToList(),
            },
        };

        public static HTMLElement shopEl;
        /// <summary>shopTab: 'buy' | 'sell'</summary>
        public static string shopId = "", shopTab = "buy", shopSel = "", shopMsg = "";
        public static void openShop(string id)
        {
            shopId = id; shopTab = "buy"; shopSel = ""; shopMsg = SHOPS[id].greet();
            mode = "shop";
            shopEl.hidden = false;
            sfx.ui();
            renderShop();
            shopEl.querySelector(".panel")?.focus();
        }
        public static void closeShop()
        {
            shopEl.hidden = true;
            mode = "play";
            talkingTo = null;
            sfx.ui();
            save();
        }
        // PORT: `.replace(/<div class="ibtns">[\s\S]*<\/div><\/div>$/, '</div>')` (first match only, like a JS replace without /g)
        static readonly Regex IBTNS_TAIL = new Regex("<div class=\"ibtns\">[\\s\\S]*</div></div>$");
        public static void renderShop()
        {
            var S = SHOPS[shopId];
            var wares = S.wares();
            var sellable = bag;
            // Ware (buy tab) or Item (sell tab)
            object sel = shopTab == "buy" ? (object)wares.FirstOrDefault((w) => w.id == shopSel) : sellable.FirstOrDefault((i) => i.id == shopSel);
            ShopStock stk;
            var left = S.restock ? Math.max(0, RESTOCK - (playTime - (shopStock.TryGetValue(shopId, out stk) && stk != null ? stk.at : playTime))) : 0;
            var detail = new Func<string>(() =>
            {
                if (sel == null) return $"<div class=\"ivempty\"><p>{(shopTab == "buy" ? "Pick something on the shelf to read it and see the price." : bag.Count > 0 ? "Pick an item from your bag to see what it sells for." : "Your bag is empty, so there is nothing to sell.")}</p></div>";
                if (shopTab == "sell")
                {
                    var it = (Item)sel;
                    return $"{IBTNS_TAIL.Replace(itemCard(it, "sell"), "</div>", 1)}<div class=\"ibtns\"><button class=\"rbtn primary\" id=\"sh-sell\">Sell for {JS.str(sellPrice(it))} gold</button></div>";
                }
                var w = (Ware)sel;
                var card = w.item != null ? IBTNS_TAIL.Replace(itemCard(w.item, "bag"), "</div>", 1) : $"<div class=\"icard r{w.rarity ?? 0}\"><div class=\"ihead\"><i class=\"iglyph\">{w.icon}</i><div class=\"ititle\"><div class=\"iname\">{w.name}</div></div></div><p class=\"idesc\">{w.desc}</p></div>";
                var can = P.gold >= w.price;
                var room = w.item == null && !w.id.StartsWith("gamble-", StringComparison.Ordinal) || bag.Count < BAG_MAX;
                return $"{card}<div class=\"ibtns\"><button class=\"rbtn primary\" id=\"sh-buy\" {(can ? "" : "disabled")}>{(can ? $"Buy for {JS.str(w.price)} gold" : $"You need {JS.str(w.price - P.gold)} more gold")}</button></div>{(can && !room ? "<p class=\"hint warn\">Your bag is full. Sell or salvage something first.</p>" : "")}";
            })();
            var coin = "<i class=\"ic coin\"></i>";
            var shelfScroll = shopEl.querySelector(".shop-left")?.scrollTop ?? 0;
            var fkey = focusKey(shopEl);
            Engine.queueMicrotask(() => refocus(shopEl, fkey));
            // PORT: the nested template pieces are built first; the markup is the same, character for character.
            var tabs = S.sells ? $"<nav class=\"tabs\"><button data-st=\"buy\" class=\"{(shopTab == "buy" ? "on" : "")}\">Buy</button><button data-st=\"sell\" class=\"{(shopTab == "sell" ? "on" : "")}\">Sell <small>{bag.Count}</small></button></nav>" : "";
            string shelfHtml;
            if (shopTab == "buy")
            {
                var waresHtml = string.Join("", wares.Select((w) => $@"
              <button class=""ware {(w.rarity != null ? $"r{w.rarity}" : "")} {(w.id == shopSel ? "sel" : "")} {(P.gold < w.price ? "poor" : "")}"" data-w=""{w.id}"" aria-label=""{w.name}, {JS.str(w.price)} gold{(P.gold < w.price ? ", you cannot afford it" : "")}"">
                <i>{w.icon}</i><span class=""wn"">{w.name}</span><span class=""wp"">{coin}{JS.str(w.price)}</span>
              </button>"));
                var restockHtml = S.restock ? $"<p class=\"hint restock\">New stock in {JS.str(Math.floor(left / 60))}:{JS.padStart(JS.str(Math.floor(left % 60)), 2, '0')}</p>" : "";
                shelfHtml = $@"
            <div class=""shelf"">{waresHtml}
              {(wares.Count == 0 ? "<p class=\"hint\">Sold out. Come back when the shelf is restocked.</p>" : "")}
            </div>
            {restockHtml}";
            }
            else
            {
                var sellHtml = string.Join("", sellable.Select((it) => $@"
              <button class=""ware r{it.rarity} {(it.id == shopSel ? "sel" : "")}"" data-s=""{it.id}"" aria-label=""{it.name}, sells for {JS.str(sellPrice(it))} gold"">
                <i>{SLOT_ICON[it.slot]}</i><span class=""wn"">{it.name}</span><span class=""wp"">{coin}{JS.str(sellPrice(it))}</span>
              </button>"));
                var junkHtml = bag.Any((i) => i.rarity <= 1) ? $"<button class=\"mini\" id=\"sh-junk\">Sell all common and magic for {JS.str(bag.Where((i) => i.rarity <= 1).Aggregate(0.0, (s, i) => s + sellPrice(i)))} gold</button>" : "";
                shelfHtml = $@"
            <div class=""shelf"">{sellHtml}
              {(sellable.Count == 0 ? "<p class=\"hint\">Your bag is empty. Bring gear you do not need and it turns into gold here.</p>" : "")}
            </div>
            {junkHtml}";
            }
            shopEl.innerHTML = $@"
    <div class=""panel win"" role=""dialog"" aria-label=""{S.name}"" tabindex=""-1"">
      <div class=""wtitle""><span>{S.name}</span><span class=""wallet"" title=""Your gold"">{coin}<b>{JS.str(P.gold)}</b></span><button class=""wclose"" id=""sh-close"" aria-label=""Leave shop"">Close</button></div>
      <div class=""shop-body"">
        <div class=""shop-left"">
          <div class=""shop-head""><span class=""tag"">{S.keeper}</span><p>{shopMsg}</p></div>
          {tabs}
          {shelfHtml}
        </div>
        <div class=""shop-detail"">{detail}</div>
      </div>
      <footer><span class=""hint"">{JS.str(P.potions)} {(P.potions == 1 ? "potion" : "potions")} · {JS.str(P.keys)} {(P.keys == 1 ? "key" : "keys")} · bag {bag.Count} / {BAG_MAX}</span><button class=""rbtn"" id=""sh-done"">Leave</button></footer>
    </div>";
            var shelf = shopEl.querySelector(".shop-left");
            if (shelf != null) shelf.scrollTop = shelfScroll; // rebuilt on every pick: keep its place
            byId("sh-close").onclick = (e) => closeShop();
            byId("sh-done").onclick = (e) => closeShop();
            shopEl.querySelectorAll("[data-st]").ForEach((b) => { b.onclick = (e) => { shopTab = b.dataset["st"]; shopSel = ""; sfx.ui(); renderShop(); }; });
            shopEl.querySelectorAll("[data-w]").ForEach((b) => { b.onclick = (e) => { shopSel = b.dataset["w"]; sfx.ui(); renderShop(); }; });
            shopEl.querySelectorAll("[data-s]").ForEach((b) => { b.onclick = (e) => { shopSel = b.dataset["s"]; sfx.ui(); renderShop(); }; });
            var buyB = shopEl.querySelector("#sh-buy");
            if (buyB != null && sel != null && shopTab == "buy") buyB.onclick = (e) =>
            {
                var w = (Ware)sel;
                if (P.gold < w.price) return;
                var err = w.buy();
                if (!string.IsNullOrEmpty(err)) { shopMsg = err; renderShop(); return; }
                P.gold -= w.price;
                sfx.coin();
                shopMsg = new[] { "A fine choice!", "Pleasure doing business.", "Use it well.", "Come back soon!" }[(int)Math.floor(Math.random() * 4)];
                if (w.item != null) shopSel = "";
                save();
                renderShop();
            };
            var sellB = shopEl.querySelector("#sh-sell");
            if (sellB != null && sel != null && shopTab == "sell") sellB.onclick = (e) =>
            {
                var it = (Item)sel;
                var i = bag.IndexOf(it);
                if (i < 0) return;
                bag.RemoveAt(i);
                P.gold += sellPrice(it);
                sfx.coin();
                shopMsg = $"I'll take that {SLOT_NAMES[it.slot].ToLowerInvariant()}. {JS.str(sellPrice(it))} gold for you.";
                shopSel = "";
                save();
                renderShop();
            };
            var junk = shopEl.querySelector("#sh-junk");
            if (junk != null) junk.onclick = (e) =>
            {
                var sold = bag.Where((i) => i.rarity <= 1).ToList();
                var g = sold.Aggregate(0.0, (s, i) => s + sellPrice(i));
                foreach (var it in sold) bag.RemoveAt(bag.IndexOf(it));
                P.gold += g;
                sfx.coin();
                shopMsg = $"{sold.Count} items for {JS.str(g)} gold. Done deal!";
                shopSel = "";
                save();
                renderShop();
            };
        }

        /// <summary>Start-up statements of the shops section (TS 2935–3049), in order. Called from init_D().</summary>
        static void init_D_shops()
        {
            BUFF_INFO = new Dictionary<string, BuffInfo>
            {
                ["might"] = new BuffInfo { name = "Elixir of Might", icon = icon("might"), text = "+25% damage" },
                ["iron"] = new BuffInfo { name = "Ironbark Tonic", icon = icon("iron"), text = "+40 armor" },
                ["wind"] = new BuffInfo { name = "Windstep Draught", icon = icon("wind"), text = "+25% move speed" },
                ["fortune"] = new BuffInfo { name = "Fortune Brew", icon = icon("fortune"), text = "+50% gold, +40% better loot" },
            };
            SHOPS = makeShops();
            shopEl = byId("shop");
        }
    }
}
