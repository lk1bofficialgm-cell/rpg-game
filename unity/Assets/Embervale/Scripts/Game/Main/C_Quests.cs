// Port of main.ts lines 2211-2446 (part C, second file): quests (QUEST_TITLES, QUESTS, questTarget, nearestZone,
// setStage, updateQuestUI), dialog (openDialog, renderChoices, advance, choose, closeDialog, updateDialog),
// interaction spots (spots, nearestSpot, interact), talkTo, readLore, drinkFountain, inspectGate, updateNPCs.
// Their top-level statements (dlgEl) are in init_C() in C_Places.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.World;
using static Embervale.Places;
using static Embervale.Models;
using static Embervale.Fx;
using static Embervale.Loot;

namespace Embervale
{
    public static partial class Game
    {
        // Quests
        public static readonly List<string> QUEST_TITLES = new List<string>
        {
            "Meet Elder Maren", "Clear the fields of monsters", "Report back to the Elder", "Forge a better sword",
            "Recover the two Ember Shards", "Open the Warden Seal", "Defeat the Stone Warden", "Save the valley",
        };
        public static Entrance entranceOf(string id) => entrances.Find((e) => e.d.def.id == id);
        /// <summary>TS `{ text: () => string; target: () => [number, number] | null }` (one quest stage).</summary>
        public class QuestDef { public Func<string> text; public Func<(double, double)?> target; }
        public static readonly List<QuestDef> QUESTS = new List<QuestDef>
        {
            new QuestDef { text = () => "Talk to Elder Maren by the village well", target = () => (npcById("elder").x, npcById("elder").z) },
            new QuestDef { text = () => $"Defeat monsters in the fields ({JS.str(Math.min(6, kills - killsAtStage))}/6)", target = () => nearestZone() },
            new QuestDef { text = () => "Return to Elder Maren", target = () => (npcById("elder").x, npcById("elder").z) },
            new QuestDef { text = () => $"Forge a better sword at Bram's forge ({JS.str(SWORDS[1].cost)}g)", target = () => (npcById("smith").x, npcById("smith").z) },
            new QuestDef
            {
                text = () => $"Find the Ember Shards in the Mossy Crypt and the Ember Mines ({JS.str(shards)}/2)",
                target = () =>
                {
                    var left = new List<string> { "crypt", "mines" }.Where((id) => !flags.Contains($"reward:{id}")).Select(entranceOf).ToList();
                    // stable, like JS sort((a, b) => Math.hypot(a.x - P.x, a.z - P.z) - Math.hypot(b.x - P.x, b.z - P.z))
                    left = left.OrderBy((a) => Math.hypot(a.x - P.x, a.z - P.z)).ToList();
                    return left.Count > 0 && left[0] != null ? front(left[0], 3) : ((double, double)?)null;
                },
            },
            new QuestDef { text = () => "Open the Warden Seal on the mountain pass", target = () => (GATE.x, GATE.z + 3) },
            new QuestDef { text = () => "Defeat the Stone Warden!", target = () => (ARENA.x, ARENA.z) },
            new QuestDef { text = () => $"The valley is safe! Secrets found: {JS.str(secretCount())}/{JS.str(SECRET_TOTAL)}", target = () => null },
        };
        public static (double, double)? questTarget()
        {
            if (dungeon != null)
            {
                var d = dungeon;
                if (!flags.Contains($"boss:{d.def.id}")) return d.boss;
                if (!flags.Contains($"reward:{d.def.id}")) return (d.reward.x, d.reward.z);
                return d.exits[0];
            }
            return QUESTS[(int)stage].target();
        }
        public static (double, double) nearestZone()
        {
            Zone best = zones[0]; double bd = double.PositiveInfinity;
            foreach (var z in zones.Take(2)) { var d = Math.hypot(z.x - P.x, z.z - P.z); if (d < bd) { bd = d; best = z; } }
            return (best.x, best.z);
        }
        public static void setStage(double n)
        {
            stage = n;
            if (n == 1) killsAtStage = kills;
            if (n == 4 && shards >= 2) { setStage(5); return; }
            if (n >= 1) { toast("Quest updated", "quest"); sfx.quest(); }
            updateQuestUI();
            save();
        }
        public static void updateQuestUI()
        {
            var depth = dungeon?.def.depth;
            byId("qtext").textContent = depth != null && depth != 0
                ? (flags.Contains($"boss:{dungeon.def.id}") ? $"Floor {JS.str(depth.Value)}: step into the portal to go deeper" : $"Floor {JS.str(depth.Value)}: defeat the floor guardian")
                : QUESTS[(int)stage].text();
            foreach (var n in npcs) n.mark.visible = (n.id == "elder" && (stage == 0 || stage == 2)) || (n.id == "smith" && stage == 3);
        }

        // Dialog
        /// <summary>TS `{ d: Dialog; i: number; shown: number; sel: number }` (the open dialog; `i` and `sel` are list indexes).</summary>
        public class DlgState { public Dialog d; public int i; public double shown; public int sel; }
        public static DlgState dlg = null;
        public static NPC talkingTo = null;
        public static HTMLElement dlgEl;
        public static void openDialog(Dialog d)
        {
            dlg = new DlgState { d = d, i = 0, shown = 0, sel = 0 };
            mode = "dialog";
            dlgEl.hidden = false;
            byId("dname").textContent = d.name;
            renderChoices();
        }
        public static void renderChoices()
        {
            var box = byId("dchoices");
            box.innerHTML = "";
            if (dlg == null) return;
            var last = dlg.i == dlg.d.lines.Count - 1 && dlg.shown >= dlg.d.lines[dlg.i].Length;
            if (!last || dlg.d.choices == null) return;
            for (int i = 0; i < dlg.d.choices.Count; i++)
            {
                var c = dlg.d.choices[i];
                var b = document.createElement("button");
                b.textContent = c.label;
                b.className = i == dlg.sel ? "sel" : "";
                var ci = i;
                b.onclick = (ev) => { ev.stopPropagation(); choose(ci); };
                box.append(b);
            }
        }
        public static void advance()
        {
            if (dlg == null) return;
            var line = dlg.d.lines[dlg.i];
            if (dlg.shown < line.Length) { dlg.shown = line.Length; renderChoices(); return; }
            if (dlg.i < dlg.d.lines.Count - 1) { dlg.i++; dlg.shown = 0; return; }
            if (dlg.d.choices != null) { choose(dlg.sel); return; }
            closeDialog();
        }
        public static void choose(int i)
        {
            if (dlg?.d.choices == null) return;
            sfx.ui();
            var next = dlg.d.choices[i].act();
            if (next != null) openDialog(next);
            else closeDialog();
        }
        public static void closeDialog()
        {
            var end = dlg?.d.onEnd;
            dlg = null;
            dlgEl.hidden = true;
            mode = "play";
            talkingTo = null;
            end?.Invoke();
        }
        public static void updateDialog(double dt)
        {
            if (dlg == null) return;
            var line = dlg.d.lines[dlg.i];
            var before = Math.floor(dlg.shown);
            if (dlg.shown < line.Length)
            {
                dlg.shown = Math.min(line.Length, dlg.shown + dt * 55);
                if (Math.floor(dlg.shown) != before && before % 3 == 0) sfx.talk();
                if (dlg.shown >= line.Length) renderChoices();
            }
            byId("dtext").textContent = line.Substring(0, (int)Math.floor(dlg.shown));
            byId("dnext").style.visibility = dlg.shown >= line.Length && !(dlg.d.choices != null && dlg.i == dlg.d.lines.Count - 1) ? "visible" : "hidden";
        }

        // Interaction: everything the player can talk to, open or use
        public class Spot { public double x, z; public string label; public Action act; public double? r; }
        public static List<Spot> spots()
        {
            var @out = new List<Spot>();
            var h = here();
            foreach (var c in chests) if (!c.opened && c.where == h) @out.Add(new Spot { x = c.x, z = c.z, label = "Open chest", act = () => openChest(c) });
            if (dungeon == null)
            {
                foreach (var n in npcs) @out.Add(new Spot { x = n.x, z = n.z, label = n.shop != null && (n.id != "kaito" || flags.Contains("kaitoGift")) ? $"Shop at {SHOPS[n.shop].name}" : $"Talk to {n.name}", act = () => talkTo(n) });
                foreach (var e in entrances)
                {
                    if (e.d.def.secret && !flags.Contains("secret:boulder")) continue;
                    var (x, z) = front(e, 2.4);
                    @out.Add(new Spot { x = x, z = z, label = $"Enter {e.d.def.name}", act = () => enterDungeon(e) });
                }
                { var (x, z) = front(depthsEnt, 2.4); @out.Add(new Spot { x = x, z = z, label = "Enter the Endless Depths", act = () => openDialog(depthsDialog()) }); }
                foreach (var l in loreStones) @out.Add(new Spot { x = l.x, z = l.z, label = "Read the rune stone", act = () => readLore(l.i) });
                @out.Add(new Spot { x = FOUNTAIN.x, z = FOUNTAIN.z, r = 4.4, label = "Drink from the fountain", act = drinkFountain });
                if (!flags.Contains("gate")) @out.Add(new Spot { x = GATE.x, z = GATE.z + 2.5, r = 4.5, label = "Inspect the Warden Seal", act = inspectGate });
            }
            else
            {
                var d = dungeon;
                foreach (var (x, z) in d.exits) @out.Add(new Spot { x = x, z = z, label = "Leave the dungeon", act = exitDungeon });
                if (flags.Contains($"reward:{d.def.id}")) @out.Add(new Spot { x = d.reward.x, z = d.reward.z, label = "Return to the surface", act = exitDungeon });
                foreach (var door in d.doors)
                {
                    if (d.open.Contains($"{door.r},{door.c}")) continue;
                    var (x, z) = d.toW(door.c, door.r);
                    @out.Add(new Spot
                    {
                        x = x, z = z, r = 3.6, label = P.keys > 0 ? "Unlock door (uses 1 key)" : "Locked door (find a key)", act = () =>
                        {
                            if (P.keys <= 0) { floatText("Locked", P.x, P.y + 2.4, P.z, "info"); return; }
                            P.keys--;
                            d.open.Add($"{door.r},{door.c}");
                            flags.Add($"door:{d.def.id}:{door.r},{door.c}");
                            sfx.boom();
                            shake = 0.3;
                            save();
                        },
                    });
                }
            }
            return @out;
        }
        public static Spot nearestSpot()
        {
            Spot best = null; double bd = double.PositiveInfinity;
            foreach (var s in spots())
            {
                var d = Math.hypot(s.x - P.x, s.z - P.z);
                if (d < (s.r ?? 2.9) && d < bd) { bd = d; best = s; }
            }
            return best;
        }
        public static void interact()
        {
            if (mode != "play" || P.state == "dead") return;
            var s = nearestSpot();
            if (s == null) return;
            sfx.ui();
            s.act();
        }
        public static void talkTo(NPC n)
        {
            talkingTo = n;
            P.face = Math.atan2(n.x - P.x, n.z - P.z);
            var d = n.talk();
            if (d != null) openDialog(d);
            else if (n.shop != null) openShop(n.shop);
        }
        public static void readLore(int i)
        {
            var first = !flags.Contains($"secret:lore:{i}");
            var lines = new List<string> { LORE[i].text };
            if (first) lines.Add("You feel wiser. +40 XP");
            openDialog(new Dialog
            {
                name = $"Rune Stone {i + 1} of {LORE.Count}", lines = lines,
                onEnd = () => { if (first) { gainXp(40); secretFound($"lore:{i}"); } },
            });
        }
        public static void drinkFountain()
        {
            var first = !flags.Contains("secret:fountain");
            openDialog(new Dialog
            {
                name = "Fairy Fountain", lines = first
                    ? new List<string> { "The water shimmers with pink light. Tiny voices giggle around you.", "Your maximum HP rose by 25! You are fully healed." }
                    : new List<string> { "The fairies sing softly. You are fully healed." },
                onEnd = () =>
                {
                    if (first) { P.maxHp += 25; secretFound("fountain"); }
                    P.hp = P.maxHp; P.mp = P.maxMp;
                    sfx.heal();
                    sparks.burst(P.x, P.y + 1, P.z, "#ff9ce6", 40, 3, 0.1, 1.2, -1, 3);
                },
            });
        }
        public static void inspectGate()
        {
            if (shards >= 2)
            {
                openDialog(new Dialog { name = "The Warden Seal", lines = new List<string> { "The two Ember Shards burn in your pack. The seal answers them..." }, onEnd = openGate });
            }
            else
            {
                openDialog(new Dialog { name = "The Warden Seal", lines = new List<string> { $"Two empty sockets glow faintly in the stone. Ember Shards: {JS.str(shards)} of 2.", "The shards are hidden in the Mossy Crypt (west) and the Ember Mines (east)." } });
            }
        }

        public static void updateNPCs(double dt)
        {
            foreach (var n in npcs)
            {
                n.t += dt;
                double moving = 0;
                if (n.wander && n != talkingTo)
                {
                    if (Math.hypot(n.tx - n.x, n.tz - n.z) < 0.3 || n.t > 6)
                    {
                        double a = Math.random() * Math.PI * 2, r = rand(4, 9);
                        n.tx = VILLAGE.x + Math.cos(a) * r; n.tz = VILLAGE.z + Math.sin(a) * r; n.t = 0;
                    }
                    double dx = n.tx - n.x, dz = n.tz - n.z, d = Math.hypot(dx, dz);
                    if (d > 0.3)
                    {
                        var p = new XZ { x = n.x + (dx / d) * 3.2 * dt, z = n.z + (dz / d) * 3.2 * dt };
                        collide(p, 0.3);
                        n.x = p.x; n.z = p.z;
                        n.face = angLerp(n.face, Math.atan2(dx, dz), 1 - Math.exp(-dt * 8));
                        moving = 1;
                    }
                }
                var pd = Math.hypot(P.x - n.x, P.z - n.z);
                if (n == talkingTo || (pd < 4 && !n.wander)) n.face = angLerp(n.face, Math.atan2(P.x - n.x, P.z - n.z), 1 - Math.exp(-dt * 6));
                n.phase += dt * (moving != 0 ? 9 : 2);
                var y = groundY(n.x, n.z);
                n.m.root.position.set(n.x, y, n.z);
                n.m.root.rotation.y = n.face;
                var k = n.m.anim;
                if (k != null)
                {
                    k.play(moving != 0 ? (n.wander ? "Run" : "Walk") : "Idle", speed: moving != 0 ? 1 : 1, fade: 0.25);
                    k.update(dt);
                }
                else (n.m as AnimeModel)?.tick?.Invoke(dt, moving != 0, time);
                n.mark.position.set(n.x, y + 3.0 * n.m.root.scale.y + Math.sin(time * 3) * 0.12, n.z);
            }
        }
    }
}
