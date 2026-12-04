// Port of main.ts lines 1701-1858 (NPCs and chests: Dialog, NPC, addNPC, npcById, stage counters, the villagers'
// dialog functions, AI_NPCS, Chest, addChest, openChest). The top-level statements (every addNPC call, the AI_NPCS
// loop, the addChest calls) are in init_B() in B_Boss.cs, in TS order.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.World;
using static Embervale.Models;
using static Embervale.Fx;
using static Embervale.Loot;

namespace Embervale
{
    public static partial class Game
    {
        // =====================================================================
        // NPCs, chests, dialog, quests
        // =====================================================================
        /// <summary>TS `{ label: string; act: () => Dialog | void }` (one choice of a Dialog).</summary>
        public class DialogChoice { public string label; public Func<Dialog> act; }
        public class Dialog { public string name; public List<string> lines; public List<DialogChoice> choices; public Action onEnd; }
        public class NPC
        {
            public string id; public string name; public Model m; public double x, z, face; public Func<Dialog> talk; public string shop;
            public THREE.Sprite mark; public bool wander; public double tx, tz, t, phase;
        }
        public static List<NPC> npcs = new List<NPC>();
        public static void addNPC(string id, string name, Model m, double x, double z, double face, Func<Dialog> talk, bool wander = false)
        {
            scene.add(m.root);
            m.anim?.play("Idle");
            m.anim?.mixer.setTime(Math.random() * 3);
            var mark = marker("!", "#ffd23f");
            mark.visible = false;
            scene.add(mark);
            npcs.Add(new NPC { id = id, name = name, m = m, x = x, z = z, face = face, talk = talk, mark = mark, wander = wander, tx = x, tz = z, t = 0, phase = Math.random() * 6 });
        }
        public static NPC npcById(string id) => npcs.Find((n) => n.id == id);

        public static double stage = 0, kills = 0, killsAtStage = 0, playTime = 0;

        public static Model elder;
        // Anime-style villagers (made by the Brain crew)
        public static AnimeModel kaito;

        // The villagers' anime models (made in Higgsfield) arrive in the background and take over from the stand-ins.
        public static Dictionary<string, (string, double)> AI_NPCS;

        // Chests
        public class Chest { public string id; public Model m; public double x, z; public bool opened; public double gold, potions; public string where; }
        public static List<Chest> chests = new List<Chest>();
        public static void addChest(string id, double x, double z, double gold, double potions, string where = "out")
        {
            double px = x, pz = z;
            if (where == "out") for (int i = 0; i < 200 && !World.walkable(px, pz); i++) { px = x + rand(-6, 6); pz = z + rand(-6, 6); }
            var m = chest();
            m.root.position.set(px, where == "out" ? World.groundY(px, pz) : 0, pz);
            m.root.rotation.y = where == "out" ? rand(0, 6) : 0;
            scene.add(m.root);
            chests.Add(new Chest { id = id, m = m, x = px, z = pz, opened = false, gold = gold, potions = potions, where = where });
        }
        public static void openChest(Chest c)
        {
            c.opened = true;
            c.m.parts["lid"].rotation.x = -1.9;
            sfx.coin();
            sparks.burst(c.x, groundY(c.x, c.z) + 0.8, c.z, "#ffd23f", 30, 4, 0.1, 0.9, -3, 3);
            var bits = new List<string>();
            if (c.gold != 0) { P.gold += c.gold; bits.Add($"{JS.str(c.gold)} gold"); }
            if (c.potions != 0) { P.potions += c.potions; bits.Add($"{JS.str(c.potions)} potion{(c.potions > 1 ? "s" : "")}"); }
            toast($"Found {string.Join(" and ", bits)}!");
            save();
        }
    }
}
