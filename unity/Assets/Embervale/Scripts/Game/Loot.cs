// Loot: random gear with rarities, stats ("affixes") and a few legendary powers.
using System;
using System.Collections.Generic;
using System.Linq;
using static Embervale.Icons;

namespace Embervale
{
    public static partial class Loot
    {
        // export type Slot = 'weapon' | 'helm' | 'armor' | 'gloves' | 'boots' | 'ring' | 'amulet';   (plain strings here)
        public static readonly List<string> SLOTS = new List<string> { "weapon", "helm", "armor", "gloves", "boots", "ring", "amulet" };
        public static readonly Dictionary<string, string> SLOT_NAMES = new Dictionary<string, string>
        {
            { "weapon", "Weapon" }, { "helm", "Helm" }, { "armor", "Armor" }, { "gloves", "Gloves" }, { "boots", "Boots" }, { "ring", "Ring" }, { "amulet", "Amulet" },
        };
        public static readonly Dictionary<string, string> SLOT_ICON = new Dictionary<string, string>
        {
            // pixel glyphs from the shared icon set (src/icons.ts); used as HTML inside the bag, gear and shop cells
            { "weapon", icon("weapon") }, { "helm", icon("helm") }, { "armor", icon("armor") }, { "gloves", icon("gloves") }, { "boots", icon("boots") }, { "ring", icon("ring") }, { "amulet", icon("amulet") },
        };

        /** 0 common · 1 magic · 2 rare · 3 legendary */
        // export type Rarity = 0 | 1 | 2 | 3;   (an int here: it is used as an array index everywhere)
        public class RarityInfo { public string name, color, beam; }
        public static readonly List<RarityInfo> RARITY = new List<RarityInfo>
        {
            new RarityInfo { name = "Common", color = "#d8d2c4", beam = null },
            new RarityInfo { name = "Magic", color = "#6fa8ff", beam = null },
            new RarityInfo { name = "Rare", color = "#ffd54a", beam = "#ffd54a" },
            new RarityInfo { name = "Legendary", color = "#ff8a1f", beam = "#ff8a1f" },
        };

        // export type Stat =
        //   | 'atk' | 'hp' | 'mp' | 'armor' | 'crit' | 'critDmg' | 'atkSpeed' | 'lifeOnHit' | 'move' | 'fire' | 'gold' | 'find';

        public static readonly Dictionary<string, Func<double, string>> STAT_TEXT = new Dictionary<string, Func<double, string>>
        {
            { "atk", (v) => $"+{JS.str(v)} Attack" },
            { "hp", (v) => $"+{JS.str(v)} Health" },
            { "mp", (v) => $"+{JS.str(v)} Magic" },
            { "armor", (v) => $"+{JS.str(v)} Armor" },
            { "crit", (v) => $"+{JS.str(v)}% Critical chance" },
            { "critDmg", (v) => $"+{JS.str(v)}% Critical damage" },
            { "atkSpeed", (v) => $"+{JS.str(v)}% Attack speed" },
            { "lifeOnHit", (v) => $"+{JS.str(v)} Health per hit" },
            { "move", (v) => $"+{JS.str(v)}% Move speed" },
            { "fire", (v) => $"+{JS.str(v)}% Fireball damage" },
            { "gold", (v) => $"+{JS.str(v)}% Gold found" },
            { "find", (v) => $"+{JS.str(v)}% Better loot" },
        };

        public class Item
        {
            public string id;
            public string slot;
            public int rarity;
            public string name;
            public double ilvl;
            /// <summary>stat name → value, in the order they were rolled (the order is used for the name and kept in saves).</summary>
            public Dictionary<string, double> stats = new Dictionary<string, double>();
            /** legendary power id */
            public string power;

            /// <summary>The JSON the web game writes for an item: {"id","slot","rarity","name","ilvl","stats":{..},"power"?} in that key order.</summary>
            public J toJson()
            {
                var st = J.obj();
                foreach (var kv in stats) st.set(kv.Key, kv.Value);
                var o = J.obj().set("id", id).set("slot", slot).set("rarity", rarity).set("name", name).set("ilvl", ilvl).set("stats", st);
                if (power != null) o.set("power", power);
                return o;
            }
            /// <summary>Reads what toJson (or the web game) wrote. Check with isItem(j) first, like the web game does; null when `j` is not an object.</summary>
            public static Item fromJson(J j)
            {
                if (j == null || !j.isObject) return null;
                var it = new Item { id = j["id"].str, slot = j["slot"].str, rarity = (int)j["rarity"].num, name = j["name"].str, ilvl = j["ilvl"].num };
                var st = j["stats"];
                foreach (var k in st.keys) { var v = st[k]; if (v.isNumber) it.stats[k] = v.num; }
                var p = j["power"];
                // `if (it.power)` in the web code: an empty text counts as no power
                it.power = p.isString && p.str.Length > 0 ? p.str : null;
                return it;
            }
        }

        public class Power { public string name, slot, text; }
        public static readonly Dictionary<string, Power> POWERS = new Dictionary<string, Power>
        {
            { "emberfall", new Power { name = "Emberfall", slot = "weapon", text = "Hits have a 20% chance to burst into flame, burning nearby enemies." } },
            { "galeborn", new Power { name = "Galeborn Treads", slot = "boots", text = "Dodging costs no stamina." } },
            { "grovekeeper", new Power { name = "Grovekeeper's Heart", slot = "amulet", text = "Each kill heals 4% of your Health." } },
            { "stoneskin", new Power { name = "Stoneskin Mantle", slot = "armor", text = "Blocking costs no stamina and the parry window is longer." } },
            { "whisperfang", new Power { name = "Whisperfang", slot = "ring", text = "Critical hits restore 4 Magic." } },
            { "cinderCrown", new Power { name = "Crown of Cinders", slot = "helm", text = "Fireballs explode twice as wide." } },
            { "ironGrip", new Power { name = "Ironroot Grips", slot = "gloves", text = "Your third combo hit spins twice as far." } },
        };

        // Which stats each slot can roll (main stat first)
        static readonly Dictionary<string, List<string>> POOL = new Dictionary<string, List<string>>
        {
            { "weapon", new List<string> { "atk", "crit", "critDmg", "atkSpeed", "lifeOnHit", "fire" } },
            { "helm", new List<string> { "hp", "armor", "mp", "crit", "find" } },
            { "armor", new List<string> { "armor", "hp", "lifeOnHit", "mp" } },
            { "gloves", new List<string> { "atkSpeed", "crit", "critDmg", "atk", "armor" } },
            { "boots", new List<string> { "move", "armor", "hp", "gold" } },
            { "ring", new List<string> { "crit", "critDmg", "atk", "mp", "gold", "find", "lifeOnHit" } },
            { "amulet", new List<string> { "atk", "hp", "crit", "critDmg", "fire", "find" } },
        };

        // Roll size at item level 1; grows with item level
        static double roll(string stat, double ilvl, Func<double> r)
        {
            double g = 1 + (ilvl - 1) * 0.18;
            Func<double, double, double> lerp = (a, b) => a + (b - a) * r();
            switch (stat)
            {
                case "atk": return Math.round(lerp(2, 5) * g);
                case "hp": return Math.round(lerp(10, 22) * g);
                case "mp": return Math.round(lerp(6, 14) * g);
                case "armor": return Math.round(lerp(4, 10) * g);
                case "crit": return Math.min(12, Math.round(lerp(2, 5) + ilvl * 0.15));
                case "critDmg": return Math.round(lerp(10, 25) + ilvl * 0.8);
                case "atkSpeed": return Math.min(20, Math.round(lerp(4, 9) + ilvl * 0.2));
                case "lifeOnHit": return Math.round(lerp(1, 3) * g);
                case "move": return Math.min(20, Math.round(lerp(5, 10) + ilvl * 0.2));
                case "fire": return Math.round(lerp(10, 25) + ilvl * 1.2);
                case "gold": return Math.round(lerp(10, 25) + ilvl);
                case "find": return Math.round(lerp(5, 12) + ilvl * 0.5);
            }
            return double.NaN; // not a stat (the TS switch covers every Stat)
        }

        static readonly Dictionary<string, List<string>> BASES = new Dictionary<string, List<string>>
        {
            { "weapon", new List<string> { "Longsword", "Broadsword", "War Blade", "Sabre", "Runeblade" } },
            { "helm", new List<string> { "Helm", "Great Helm", "Visored Cap", "Crested Helm" } },
            { "armor", new List<string> { "Hauberk", "Plate Coat", "Brigandine", "Scale Vest" } },
            { "gloves", new List<string> { "Gauntlets", "Grips", "Bracers", "Handwraps" } },
            { "boots", new List<string> { "Greaves", "Sabatons", "Treads", "Riding Boots" } },
            { "ring", new List<string> { "Band", "Signet", "Loop", "Ring" } },
            { "amulet", new List<string> { "Amulet", "Pendant", "Talisman", "Charm" } },
        };
        static readonly Dictionary<string, string> PREFIX = new Dictionary<string, string>
        {
            { "atk", "Vicious" }, { "hp", "Stalwart" }, { "mp", "Arcane" }, { "armor", "Sturdy" }, { "crit", "Keen" }, { "critDmg", "Cruel" },
            { "atkSpeed", "Swift" }, { "lifeOnHit", "Thirsting" }, { "move", "Fleet" }, { "fire", "Smoldering" }, { "gold", "Gilded" }, { "find", "Lucky" },
        };
        static readonly Dictionary<string, string> SUFFIX = new Dictionary<string, string>
        {
            { "atk", "of Ruin" }, { "hp", "of the Oak" }, { "mp", "of Embers" }, { "armor", "of the Bulwark" }, { "crit", "of Precision" }, { "critDmg", "of Slaughter" },
            { "atkSpeed", "of Haste" }, { "lifeOnHit", "of the Leech" }, { "move", "of the Wind" }, { "fire", "of Cinders" }, { "gold", "of Plenty" }, { "find", "of Fortune" },
        };
        static readonly List<string> RARE_A = new List<string> { "Grim", "Storm", "Dusk", "Bone", "Ash", "Raven", "Iron", "Blood", "Moon", "Thorn" };
        static readonly List<string> RARE_B = new List<string> { "Bite", "Song", "Ward", "Fang", "Veil", "Crest", "Mark", "Coil", "Shade", "Spur" };

        // Date.now() % 100000
        static double nextId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() % 100000;

        /// <summary>
        /// `list.sort(() => r() - 0.5)` exactly as Chrome / Node run it for a short list (V8 sorts fewer than 64 items
        /// by finding the first run and then doing a binary insertion sort), so the same `r` gives the same order
        /// and uses up the same number of random numbers as the web game. JS.shuffle would use a different number.
        /// </summary>
        static void sortRandom(List<string> a, Func<double> r)
        {
            int high = a.Count;
            if (high < 2) return;
            // CountAndMakeRun
            int runLength = 2;
            if (high > 1)
            {
                bool isDescending = r() - 0.5 < 0;
                for (int idx = 2; idx < high; idx++)
                {
                    double order = r() - 0.5;
                    if (isDescending) { if (order >= 0) break; } else { if (order < 0) break; }
                    runLength++;
                }
                if (isDescending) a.Reverse(0, runLength);
            }
            // BinaryInsertionSort
            for (int start = runLength; start < high; start++)
            {
                int left = 0, right = start;
                string pivot = a[right];
                while (left < right)
                {
                    int mid = left + ((right - left) >> 1);
                    double order = r() - 0.5;
                    if (order < 0) right = mid; else left = mid + 1;
                }
                for (int p = start; p > left; p--) a[p] = a[p - 1];
                a[left] = pivot;
            }
        }

        /// <summary>The options object of makeItem: `{ find?, minRarity?, slot?, legendaryBonus? }`.</summary>
        public class MakeItemOpts
        {
            public double? find;
            public int? minRarity;
            public string slot;
            public double? legendaryBonus;
        }

        /** Make a random item. `find` (0-100+) and `minRarity` shift the odds. */
        public static Item makeItem(double ilvl, MakeItemOpts opts = null, Func<double> r = null)
        {
            if (opts == null) opts = new MakeItemOpts();
            if (r == null) r = Math.random;
            double find = opts.find ?? 0;
            // Base weights: common 55, magic 32, rare 11, legendary 2 — "find" moves weight up the ladder.
            var w = new double[] { 55 / (1 + find / 60), 32, 11 * (1 + find / 80), (2 + (opts.legendaryBonus ?? 0)) * (1 + find / 60) };
            double pick = r() * (0 + w[0] + w[1] + w[2] + w[3]);
            int rarity = 0;
            for (int i = 0; i < 4; i++) { if (pick < w[i]) { rarity = i; break; } pick -= w[i]; rarity = 3; }
            if (opts.minRarity != null && rarity < opts.minRarity.Value) rarity = opts.minRarity.Value;

            string slot = opts.slot ?? SLOTS[(int)Math.floor(r() * SLOTS.Count)];
            string power = null;
            if (rarity == 3)
            {
                var ids = POWERS.Keys.Where((k) => string.IsNullOrEmpty(opts.slot) || POWERS[k].slot == opts.slot).ToList();
                power = ids[(int)Math.floor(r() * ids.Count)];
                slot = POWERS[power].slot;
            }
            var pool = POOL[slot];
            // the web code builds the whole list [1, 2, 3 + Math.floor(r() * 2), 4] first: r() is called for every rarity
            int count = new int[] { 1, 2, 3 + (int)Math.floor(r() * 2), 4 }[rarity];
            var stats = new Dictionary<string, double>();
            // Every item gets its slot's main stat; the rest are random and unique.
            var rest = pool.GetRange(1, pool.Count - 1);
            sortRandom(rest, r);
            var order = new List<string> { pool[0] };
            order.AddRange(rest);
            foreach (var s in order.GetRange(0, System.Math.Min(count, order.Count))) stats[s] = JS.i32(roll(s, ilvl, r) * (rarity == 3 ? 1.25 : 1));
            // Weapons always carry real damage.
            if (slot == "weapon")
            {
                double had; if (!stats.TryGetValue("atk", out had)) had = 0;
                stats["atk"] = Math.max(had, roll("atk", ilvl, r) + 2 + rarity * 2);
            }

            string @base = BASES[slot][(int)Math.floor(r() * BASES[slot].Count)];
            var keys = stats.Keys.ToList();
            string name = @base;
            if (rarity == 1)
            {
                string a = keys.Count > 1 ? keys[1] : keys[0];
                name = keys.Count > 1 ? $"{PREFIX[keys[0]]} {@base} {SUFFIX[a]}" : $"{PREFIX[keys[0]]} {@base}";
            }
            else if (rarity == 2)
            {
                string ra = RARE_A[(int)Math.floor(r() * RARE_A.Count)];
                string rb = RARE_B[(int)Math.floor(r() * RARE_B.Count)].ToLowerInvariant();
                name = $"{ra}{rb} {@base}";
            }
            else if (rarity == 3)
            {
                name = POWERS[power].name;
            }
            return new Item { id = $"i{JS.str(nextId++)}", slot = slot, rarity = rarity, name = name, ilvl = ilvl, stats = stats, power = power };
        }

        /// <summary>`Record<Stat, number> & { powers: Set<string> }`: one number per stat (also reachable by name: t["atk"]) and the worn powers.</summary>
        public class Totals
        {
            public double atk, hp, mp, armor, crit, critDmg, atkSpeed, lifeOnHit, move, fire, gold, find;
            public HashSet<string> powers = new HashSet<string>();
            /// <summary>t[k] as in the web code. A name that is not a stat reads as 0 and is ignored when written.</summary>
            public double this[string stat]
            {
                get
                {
                    switch (stat)
                    {
                        case "atk": return atk; case "hp": return hp; case "mp": return mp; case "armor": return armor;
                        case "crit": return crit; case "critDmg": return critDmg; case "atkSpeed": return atkSpeed; case "lifeOnHit": return lifeOnHit;
                        case "move": return move; case "fire": return fire; case "gold": return gold; case "find": return find;
                    }
                    return 0;
                }
                set
                {
                    switch (stat)
                    {
                        case "atk": atk = value; break; case "hp": hp = value; break; case "mp": mp = value; break; case "armor": armor = value; break;
                        case "crit": crit = value; break; case "critDmg": critDmg = value; break; case "atkSpeed": atkSpeed = value; break; case "lifeOnHit": lifeOnHit = value; break;
                        case "move": move = value; break; case "fire": fire = value; break; case "gold": gold = value; break; case "find": find = value; break;
                    }
                }
            }
        }

        public static Totals totals(Dictionary<string, Item> gear)
        {
            var t = new Totals { atk = 0, hp = 0, mp = 0, armor = 0, crit = 0, critDmg = 0, atkSpeed = 0, lifeOnHit = 0, move = 0, fire = 0, gold = 0, find = 0, powers = new HashSet<string>() };
            foreach (var it in gear.Values)
            {
                if (it == null) continue;
                foreach (var kv in it.stats) t[kv.Key] += kv.Value;
                if (!string.IsNullOrEmpty(it.power)) t.powers.Add(it.power);
            }
            return t;
        }

        static readonly Dictionary<string, double> W = new Dictionary<string, double>
        {
            { "atk", 3 }, { "hp", 0.35 }, { "mp", 0.2 }, { "armor", 0.6 }, { "crit", 2.2 }, { "critDmg", 0.5 }, { "atkSpeed", 1.8 }, { "lifeOnHit", 2 }, { "move", 0.8 }, { "fire", 0.3 }, { "gold", 0.15 }, { "find", 0.3 },
        };
        /** A rough "how good is this" number, used for the green/red compare arrow. */
        public static double score(Item it)
        {
            if (it == null) return 0;
            double s = 0;
            foreach (var kv in it.stats) { double wk; s += kv.Value * (W.TryGetValue(kv.Key, out wk) ? wk : double.NaN); }
            return s + (!string.IsNullOrEmpty(it.power) ? 25 : 0);
        }

        static readonly double[] SALVAGE = { 1, 2.5, 6, 15 };
        public static double salvageValue(Item it)
        {
            return Math.round((4 + it.ilvl * 2) * SALVAGE[it.rarity]);
        }

        /// <summary>
        /// Is this parsed JSON value a saved item? The same test as the web game:
        /// an object with a text `id`, a `slot` from SLOTS, a text `name` and a `stats` object (typeof 'object': null and lists pass too).
        /// </summary>
        public static bool isItem(J x)
        {
            var o = x;
            if (o == null || !o.isObject) return false;
            var stats = o["stats"];
            return o["id"].isString && o["slot"].isString && SLOTS.Contains(o["slot"].str) && o["name"].isString
                && (stats.isObject || stats.isArray || stats.kind == J.Kind.Null);
        }
    }
}
