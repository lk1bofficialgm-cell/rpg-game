// Port of src/main.ts, lines 427–947 (part A, second half): enemies (EType, TYPES, zones, Enemy, elites, spawn,
// damageEnemy, killEnemy), loot on the ground (drops), emberBurst, gainXp, and updateEnemy up to the end of its health-bar code.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.World;
using static Embervale.Places;
using static Embervale.Models;
using static Embervale.Malgrath;
using static Embervale.Cdmobs;
using static Embervale.Aimodels;
using static Embervale.KnightModule;
using static Embervale.Online;
using static Embervale.Fx;
using static Embervale.Loot;

namespace Embervale
{
    public static partial class Game
    {
        // =====================================================================
        // Enemies
        // =====================================================================
        public class EType
        {
            public string name;
            /// <summary>'slime' | 'wolf' | 'knight' | 'big' | 'spider' | 'warlord' | 'cd'</summary>
            public string kind;
            public double hp, dmg, speed, range;
            public double windup, cd, xp, gold, r, aggro, lunge;
            public Func<Model> make;
            public bool boss;
            /** shoots from range instead of hitting up close ('arrow' | 'fire'; null when absent) */
            public string ranged;
            /// <summary>`{ ...T }`: a shallow copy to change a few fields on.</summary>
            public EType copy() { return (EType)MemberwiseClone(); }
        }
        public static readonly Dictionary<string, EType> TYPES = new Dictionary<string, EType>
        {
            ["slime"] = new EType { name = "Plague Slime", kind = "cd", hp = 30, dmg = 8, speed = 2.6, range = 1.5, windup = 0.6, cd = 1.3, xp = 12, gold = 4, r = 0.65, aggro = 10, lunge = 8, make = () => beastReady("slime") ? beastMob("slime", "slime") : cdMob("slime") },
            ["caveSlime"] = new EType { name = "Cave Slime", kind = "cd", hp = 42, dmg = 11, speed = 2.9, range = 1.5, windup = 0.55, cd = 1.2, xp = 16, gold = 6, r = 0.65, aggro = 9, lunge = 9, make = () => beastReady("slime") ? beastMob("slime", "slime", "#b98cff") : cdMob("slime", 0.92, "#9a5ce0") },
            ["wolf"] = new EType { name = "Dire Wolf", kind = "cd", hp = 44, dmg = 11, speed = 5.4, range = 2.0, windup = 0.45, cd = 1.1, xp = 18, gold = 7, r = 0.6, aggro = 14, lunge = 12, make = () => beastReady("wolf") ? beastMob("wolf", "wolf") : cdMob("wolf", 0.8) },
            ["goblin"] = new EType { name = "Bandit Cultist", kind = "cd", hp = 66, dmg = 16, speed = 3.6, range = 2.3, windup = 0.7, cd = 1.4, xp = 28, gold = 14, r = 0.6, aggro = 12, lunge = 2, make = () => aiReady("cultist") ? aiMob("cultist") : cdMob("cultist") },
            ["spider"] = new EType { name = "Giant Spider", kind = "cd", hp = 52, dmg = 13, speed = 5.8, range = 1.9, windup = 0.4, cd = 1.0, xp = 22, gold = 9, r = 0.85, aggro = 13, lunge = 11, make = () => beastReady("spider") ? beastMob("spider", "spider") : cdMob("spider", 0.75) },
            ["skeleton"] = new EType { name = "Skeleton Soldier", kind = "cd", hp = 58, dmg = 14, speed = 3.6, range = 2.3, windup = 0.6, cd = 1.2, xp = 24, gold = 10, r = 0.6, aggro = 10, lunge = 3, make = () => aiReady("skeleton") ? aiMob("skeleton") : cdMob("skeleton") },
            ["orc"] = new EType { name = "Orc Grunt", kind = "cd", hp = 110, dmg = 18, speed = 3.2, range = 2.4, windup = 0.8, cd = 1.5, xp = 40, gold = 18, r = 0.7, aggro = 12, lunge = 2, make = () => aiReady("orc") ? aiMob("orc") : cdMob("orc") },
            ["goblinArcher"] = new EType { name = "Goblin Archer", kind = "cd", hp = 45, dmg = 10, speed = 3.8, range = 9, windup = 0.75, cd = 1.7, xp = 26, gold = 10, r = 0.5, aggro = 15, lunge = 0, ranged = "arrow", make = () => aiReady("archer") ? aiMob("archer") : cdMob("goblin") },
            ["ghoul"] = new EType { name = "Ghoul", kind = "cd", hp = 70, dmg = 14, speed = 4.4, range = 2.0, windup = 0.45, cd = 1.0, xp = 30, gold = 10, r = 0.6, aggro = 12, lunge = 9, make = () => aiReady("ghoul") ? aiMob("ghoul") : cdMob("ghoul") },
            ["imp"] = new EType { name = "Imp", kind = "cd", hp = 34, dmg = 11, speed = 4.6, range = 8, windup = 0.6, cd = 1.4, xp = 22, gold = 9, r = 0.45, aggro = 14, lunge = 0, ranged = "fire", make = () => aiReady("imp") ? aiMob("imp") : cdMob("imp") },
            ["boneKnight"] = new EType
            {
                name = "The Corrupted Knight", kind = "cd", hp = 480, dmg = 24, speed = 3.3, range = 3.0, windup = 0.75, cd = 1.1, xp = 160, gold = 80, r = 1.0, aggro = 13, lunge = 7, boss = true,
                make = () => aiReady("boss") ? aiMob("boss") : cdMob("knight", 1.15),
            },
            ["sentinel"] = new EType
            {
                name = "The Stone Sentinel", kind = "big", hp = 700, dmg = 28, speed = 2.4, range = 3.4, windup = 0.9, cd = 1.3, xp = 220, gold = 120, r = 1.5, aggro = 14, lunge = 0, boss = true,
                make = () => { var m = warden(); m.root.scale.setScalar(0.55); return m; },
            },
            ["malgrath"] = new EType
            {
                // World boss: slow, huge, and every slam is telegraphed with a red circle (move out of it!)
                name = "Malgrath, Orc Warlord", kind = "warlord", hp = 1400, dmg = 38, speed = 2.1, range = 3.6, windup = 1.15, cd = 1.7, xp = 520, gold = 260, r = 2.0, aggro = 16, lunge = 0, boss = true,
                make = () => malgrath(6),
            },
            ["guardian"] = new EType
            {
                name = "The Vault Guardian", kind = "knight", hp = 850, dmg = 30, speed = 3.8, range = 3.2, windup = 0.65, cd = 1.0, xp = 320, gold = 150, r = 1.1, aggro = 13, lunge = 9, boss = true,
                make = () => knightModel("guardian", 1.65, "guardian"),
            },
        };
        public static readonly XZ MALGRATH_CAMP = new XZ { x = -84, z = 56 }; // the Orc Warlord's war camp
        public class Zone
        {
            public double x, z, r; public List<string> types; public double max, timer;
            /** seconds before a new one appears (default 9) */
            public double? respawn;
        }
        public static List<Zone> zones;
        // type EState = 'wander' | 'chase' | 'windup' | 'strike' | 'recover' | 'hurt' | 'dead';  (a plain string)
        /// <summary>Warlord slam: where the red warning circle is. `mark` is what telegraph() (part B) returns.</summary>
        public class EnemyTg { public Telegraph mark; public double x, z; }
        public class Enemy : IXZ
        {
            public EType T; public Model m; public Zone zone;
            public double x { get; set; }
            public double z { get; set; }
            public double y, face, hp;
            public string state; public double t, wx, wz, kbx, kbz, lx, lz;
            public double flash; public bool hit; public HTMLElement bar; public double phase;
            /// <summary>TS `base` (a C# keyword): the model's starting scale.</summary>
            public double @base;
            public string mini;
            /** Warlord slam: where the red warning circle is */
            public EnemyTg tg;
            /** Rest time left from 'recover' when a hit interrupted it, so hitting doesn't make enemies attack sooner. */
            public double cdLeft;
            /** Elite modifiers, e.g. ['Swift', 'Vampiric'] */
            public List<string> mods;
            /** Shared party boss: its health bar is the whole party's */
            public double? partyMax;
        }
        public static List<Enemy> enemies = new List<Enemy>();
        public static readonly List<string> ELITE_MODS = new List<string> { "Swift", "Vampiric", "Armored", "Frenzied" };
        public static readonly Dictionary<string, string> ELITE_COLOR = new Dictionary<string, string> { ["Swift"] = "#7fe3ff", ["Vampiric"] = "#ff4a6a", ["Armored"] = "#c9c2b0", ["Frenzied"] = "#ff9a2a" };
        public static void spawnAt(EType T, double x, double z, Zone zone, string mini = null)
        {
            // Deeper floors of the Endless Depths make everything tougher and richer.
            var depth = dungeon?.def.depth ?? 0;
            if (depth > 0)
            {
                var f = depth - 1;
                // Floor bosses follow one smooth curve (260 HP on floor 1, +45% per floor) whatever model they use.
                var hp = T.boss ? 260 * (1 + 0.45 * f) : T.hp * (1 + 0.35 * f);
                var dmg = T.boss ? T.dmg * (0.75 + 0.12 * f) : T.dmg * (1 + 0.16 * f);
                var c = T.copy(); c.hp = Math.round(hp); c.dmg = Math.round(dmg); c.xp = Math.round(T.xp * (1 + 0.3 * f)); c.gold = Math.round(T.gold * (1 + 0.3 * f)); T = c;
            }
            // Elites: rare, tougher monsters with special powers and guaranteed loot.
            List<string> mods = null;
            if (!(mini != null && mini.Length > 0) && !T.boss && Math.random() < (depth != 0 ? Math.min(0.3, 0.12 + depth * 0.012) : 0.07))
            {
                var pool = ELITE_MODS.ToList(); JS.shuffle(pool);
                mods = pool.Take(depth >= 4 && Math.random() < 0.5 ? 2 : 1).ToList();
                { var c = T.copy(); c.name = $"{mods[0]} {T.name}"; c.hp = Math.round(T.hp * 2.6); c.dmg = Math.round(T.dmg * 1.35); c.xp = T.xp * 3; c.gold = T.gold * 3; T = c; }
                if (mods.Contains("Swift")) { var c = T.copy(); c.speed = T.speed * 1.45; c.cd = T.cd * 0.7; T = c; }
                if (mods.Contains("Frenzied")) { var c = T.copy(); c.windup = T.windup * 0.6; c.cd = T.cd * 0.8; T = c; }
            }
            var m = T.make();
            if (mods != null)
            {
                m.root.scale.multiplyScalar(1.25);
                var aura = new THREE.Mesh(new THREE.TorusGeometry(T.r + 0.35, 0.06, 6, 32), new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color(ELITE_COLOR[mods[0]]).multiplyScalar(2.5), toneMapped = false }));
                aura.rotation.x = Math.PI / 2;
                aura.position.y = 0.08;
                aura.name = "eliteAura";
                m.root.add(aura);
            }
            scene.add(m.root);
            var bar = document.createElement("div");
            bar.className = mods != null ? "ebar elite" : "ebar";
            bar.innerHTML = "<i></i>";
            if (mods != null) bar.dataset["name"] = $"{T.name}{(mods.Count > 1 ? " · " + mods[1] : "")}";
            floatLayer.append(bar);
            bool isMini = mini != null && mini.Length > 0;
            enemies.Add(new Enemy
            {
                T = T, m = m, zone = zone, x = x, z = z, y = groundY(x, z), face = isMini ? 0 : rand(0, 6), hp = T.hp, state = "wander", t = rand(0, 3), wx = x, wz = z,
                kbx = 0, kbz = 0, lx = 0, lz = 0, flash = 0, hit = false, bar = bar, phase = rand(0, 6), @base = m.root.scale.x, mini = mini, cdLeft = 0, mods = mods,
            });
        }
        public static void spawn(Zone zone)
        {
            for (int i = 0; i < 40; i++)
            {
                double a = Math.random() * Math.PI * 2, r = Math.sqrt(Math.random()) * zone.r;
                double x = zone.x + Math.cos(a) * r, z = zone.z + Math.sin(a) * r;
                if (!walkable(x, z) || Math.hypot(x - P.x, z - P.z) < 18) continue;
                spawnAt(TYPES[zone.types[(int)Math.floor(Math.random() * zone.types.Count)]], x, z, zone);
                return;
            }
        }

        public static void damageEnemy(Enemy e, double dmg, bool crit, double kx, double kz, double kb = 7)
        {
            if (e.state == "dead") return;
            if (e.mods != null && e.mods.Contains("Armored")) dmg = Math.max(1, Math.round(dmg * 0.6));
            if (e.T.boss && partyBossHere()) { online.bossDmg += Math.max(0, Math.min(dmg, e.hp)); online.bossBase = e.T.hp; }
            e.hp -= dmg;
            e.flash = 0.15;
            floatText(JS.str(dmg), e.x, e.y + 1.8, e.z, crit ? "crit" : "dmg");
            sparks.burst(e.x, e.y + 0.8, e.z, crit ? "#ffd23f" : "#ffffff", crit ? 18 : 10, 6, 0.08, 0.35);
            if (e.T.kind == "slime") dust.burst(e.x, e.y + 0.6, e.z, e.T.name == "Slime" ? "#3ec46d" : "#9a5ce0", 6, 3, 0.1, 0.5);
            if (e.hp <= 0) { killEnemy(e); return; }
            if (e.T.boss) kb *= 0.12;
            else if (crit || (e.state != "windup" && e.state != "strike") || e.T.kind == "slime")
            {
                if (e.state == "recover") e.cdLeft = Math.max(0, e.T.cd - e.t);
                e.state = "hurt";
                e.t = 0;
            }
            var d = Math.hypot(kx, kz); if (d == 0 || double.IsNaN(d)) d = 1; // `|| 1`
            e.kbx = (kx / d) * kb;
            e.kbz = (kz / d) * kb;
        }

        public static void killEnemy(Enemy e)
        {
            e.state = "dead";
            if (botOn) { bot.kills++; if (e.T.boss) botLog($"Killed {e.T.name}"); }
            e.t = 0;
            e.bar.remove();
            if (e.T.boss) { bossBar.hidden = true; shake = 0.8; sfx.roar(); }
            if (e.mini != null && e.mini.Length > 0) miniBossDefeated(e.mini);
            sparks.burst(e.x, e.y + 0.8, e.z, "#ffe08a", e.T.boss ? 80 : 24, e.T.boss ? 10 : 7, 0.1, 0.7);
            dust.burst(e.x, e.y + 0.5, e.z, "#cccccc", 12, 3, 0.15, 0.8, -2, 1);
            var gold = Math.round(e.T.gold * (1 + (G.gold + (buffs["fortune"] > 0 ? 50 : 0)) / 100));
            P.gold += gold;
            floatText($"+{JS.str(e.T.xp)} XP", e.x, e.y + 2.4, e.z, "xp");
            floatText($"+{JS.str(gold)}g", e.x + 0.6, e.y + 2.0, e.z, "gold");
            if (G.powers.Contains("grovekeeper")) P.hp = Math.min(P.maxHp, P.hp + P.maxHp * 0.04);
            // Loot
            var ilvl = itemLevel();
            var n = e.T.boss ? 3 : e.mods != null ? 1 + (Math.random() < 0.5 ? 1 : 0) : Math.random() < 0.16 ? 1 : 0;
            for (int i = 0; i < n; i++)
            {
                var it = makeItem(ilvl, new MakeItemOpts { find = G.find + (buffs["fortune"] > 0 ? 40 : 0) + (dungeon?.def.depth ?? 0) * 4, minRarity = i == 0 ? (e.T.boss ? 2 : e.mods != null ? 1 : (int?)null) : null, legendaryBonus = e.T.boss ? 5 : e.mods != null ? 1.5 : 0 });
                dropItem(it, e.x + rand(-1.2, 1.2), e.z + rand(-1.2, 1.2));
            }
            if (Math.random() < 0.05) { P.potions++; floatText("+1 Potion", e.x - 0.6, e.y + 2.0, e.z, "heal"); }
            sfx.coin();
            kills++;
            gainXp(e.T.xp);
            if (stage == 1)
            {
                if (kills - killsAtStage >= 6) setStage(2);
                else updateQuestUI();
            }
        }

        // =====================================================================
        // Loot on the ground
        // =====================================================================
        public static double itemLevel() => P.lvl + (dungeon?.def.depth ?? 0) * 2;
        public class Drop { public Item it; public double x, z, y; public THREE.Group mesh; public HTMLElement label; public double t; }
        public static List<Drop> drops = new List<Drop>();
        public static readonly Dictionary<string, Func<THREE.BufferGeometry>> SLOT_SHAPE = new Dictionary<string, Func<THREE.BufferGeometry>>
        {
            ["weapon"] = () => new THREE.BoxGeometry(0.12, 1.1, 0.05),
            ["helm"] = () => new THREE.SphereGeometry(0.28, 10, 6, 0, Math.PI * 2, 0, Math.PI / 1.7),
            ["armor"] = () => new THREE.BoxGeometry(0.55, 0.6, 0.18),
            ["gloves"] = () => new THREE.BoxGeometry(0.3, 0.32, 0.14),
            ["boots"] = () => new THREE.BoxGeometry(0.22, 0.34, 0.4),
            ["ring"] = () => new THREE.TorusGeometry(0.2, 0.06, 8, 20),
            ["amulet"] = () => new THREE.OctahedronGeometry(0.22),
        };
        public static void dropItem(Item it, double x, double z)
        {
            if (!walkable(x, z)) { x = P.x + rand(-1, 1); z = P.z + rand(-1, 1); }
            var col = new THREE.Color(RARITY[it.rarity].color);
            var g = new THREE.Group();
            var body = new THREE.Mesh(SLOT_SHAPE[it.slot](), new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = col, emissive = col, emissiveIntensity = 0.6 + it.rarity * 0.5, metalness = 0.6, roughness = 0.35 }));
            body.position.y = 0.6;
            body.castShadow = true;
            g.add(body);
            var beamCol = RARITY[it.rarity].beam;
            if (beamCol != null && beamCol.Length > 0)
            {
                var beam = new THREE.Mesh(
                    new THREE.CylinderGeometry(0.35, 0.35, it.rarity == 3 ? 14 : 8, 12, 1, true),
                    new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = beamCol, transparent = true, opacity = it.rarity == 3 ? 0.3 : 0.2, blending = THREE.AdditiveBlending, depthWrite = false, side = THREE.DoubleSide }));
                beam.position.y = it.rarity == 3 ? 7 : 4;
                g.add(beam);
            }
            var y = groundY(x, z);
            g.position.set(x, y, z);
            scene.add(g);
            var label = document.createElement("div");
            label.className = $"loot r{it.rarity}";
            label.textContent = it.name;
            floatLayer.append(label);
            drops.Add(new Drop { it = it, x = x, z = z, y = y, mesh = g, label = label, t = 0 });
            if (it.rarity >= 2) { sfx.level(); sparks.burst(x, y + 1, z, RARITY[it.rarity].color, 24, 4, 0.1, 0.8, -2, 4); }
        }
        public static void removeDrop(Drop d)
        {
            scene.remove(d.mesh);
            d.label.remove();
            drops.Remove(d); // PORT: drops.splice(drops.indexOf(d), 1)
        }
        public static void clearDrops() { while (drops.Count > 0) removeDrop(drops[0]); }
        public static double bagFullT = 0;
        public static void updateDrops(double dt)
        {
            bagFullT -= dt;
            // Name labels: stack them so items lying close together stay readable.
            var placed = new List<(double, double, double)>(); // x, y, half-width
            var order = drops.OrderByDescending((d) => d.it.rarity).ToList(); // stable, like JS sort
            foreach (var d in order)
            {
                var (sx, sy0, vis) = project(d.x, d.y + 1.3, d.z);
                d.label.style.display = vis && mode != "title" ? "" : "none";
                if (!vis) continue;
                var hw = d.it.name.Length * 3.6 + 10;
                var sy = sy0;
                for (int k = 0; k < 8; k++)
                {
                    var clash = placed.FindIndex((q) => Math.abs(q.Item1 - sx) < hw + q.Item3 && Math.abs(q.Item2 - sy) < 20);
                    if (clash < 0) break;
                    sy = placed[clash].Item2 - 21;
                }
                placed.Add((sx, sy, hw));
                d.label.style.transform = $"translate({JS.str(sx)}px, {JS.str(sy)}px) translate(-50%, -100%)";
            }
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var d = drops[i];
                d.t += dt;
                var body = d.mesh.children[0];
                body.rotation.y += dt * 1.6;
                body.position.y = 0.6 + Math.sin(d.t * 2.4) * 0.12;
                if (mode != "play" || P.state == "dead") continue;
                if (Math.hypot(P.x - d.x, P.z - d.z) < 1.4)
                {
                    if (bag.Count >= BAG_MAX)
                    {
                        if (bagFullT <= 0) { floatText("Bag full! Open the Hero menu", P.x, P.y + 2.6, P.z, "info"); bagFullT = 2; }
                        continue;
                    }
                    bag.Add(d.it);
                    floatText(d.it.name, P.x, P.y + 2.4, P.z, $"pick r{d.it.rarity}");
                    sfx.coin();
                    removeDrop(d);
                    save();
                }
            }
        }
        /** Emberfall legendary: a burst of fire around a struck enemy. */
        public static void emberBurst(double x, double z)
        {
            sfx.boom();
            sparks.burst(x, 1, z, "#ff8c1a", 30, 7, 0.14, 0.5);
            sparks.ring(x, 0.4, z, "#ffb347", 24, 6, 0.1, 0.4);
            // PORT: a for-loop by index instead of for..of: damageEnemy → killEnemy → (miniBossDefeated, quests …) may add enemies,
            // which would break a C# foreach; JS for..of over an array also visits items appended during the loop, like this does.
            for (int i = 0; i < enemies.Count; i++)
            {
                var e = enemies[i];
                if (e.state == "dead") continue;
                if (Math.hypot(e.x - x, e.z - z) < 3) damageEnemy(e, Math.round(atk() * 0.9), false, e.x - x, e.z - z, 6);
            }
        }

        public static void gainXp(double n)
        {
            P.xp += n;
            while (P.xp >= xpNeed(P.lvl))
            {
                P.xp -= xpNeed(P.lvl);
                P.lvl++;
                P.maxHp += 18; P.maxMp += 8; P.baseAtk += 3;
                P.hp = P.maxHp; P.mp = P.maxMp;
                toast($"You've reached|LEVEL {JS.str(P.lvl)}", "level");
                sfx.level();
                sparks.ring(P.x, P.y + 0.3, P.z, "#ffd23f", 40, 6, 0.15, 0.8);
                sparks.burst(P.x, P.y + 1, P.z, "#fff3b0", 30, 4, 0.1, 1, -2, 4);
            }
        }

        public static void updateEnemy(Enemy e, double dt)
        {
            var T = e.T;
            e.t += dt;
            e.flash = Math.max(0, e.flash - dt);
            if (e.tg != null && e.state != "windup" && e.state != "strike") e.tg.mark.g.visible = false;
            if (e.state == "dead")
            {
                if (e.m.anim != null)
                {
                    e.m.anim.play("Kneel", fade: 0.1, speed: 1.6, once: true);
                    e.m.anim.update(dt);
                    e.m.root.position.y = e.y - Math.max(0, e.t - 0.6) * 2.2;
                }
                else
                {
                    var s = Math.max(0.01, 1 - e.t * 1.4) * e.@base;
                    e.m.root.scale.setScalar(s);
                    e.m.root.rotation.z = e.t * 2;
                }
                if (e.t > (e.m.anim != null ? 1.5 : 0.8))
                {
                    scene.remove(e.m.root);
                    enemies.Remove(e); // PORT: enemies.splice(enemies.indexOf(e), 1)
                }
                return;
            }
            double dx = P.x - e.x, dz = P.z - e.z;
            var d = Math.hypot(dx, dz);
            var toP = Math.atan2(dx, dz);
            double mx = 0, mz = 0, spd = 0;
            var alive = P.state != "dead";
            switch (e.state)
            {
                case "wander":
                    if (d < T.aggro && alive && mode == "play") { e.state = "chase"; floatText("!", e.x, e.y + 2.2, e.z, "alert"); break; }
                    if (Math.hypot(e.wx - e.x, e.wz - e.z) < 0.5 || e.t > 5)
                    {
                        double a = Math.random() * Math.PI * 2, r = Math.random() * e.zone.r;
                        e.wx = e.zone.x + Math.cos(a) * r; e.wz = e.zone.z + Math.sin(a) * r; e.t = 0;
                    }
                    mx = e.wx - e.x; mz = e.wz - e.z; spd = T.speed * 0.35;
                    break;
                case "chase":
                    if (!alive || d > 30 || Math.hypot(e.x - e.zone.x, e.z - e.zone.z) > e.zone.r + 26) { e.state = "wander"; e.wx = e.zone.x; e.wz = e.zone.z; break; }
                    e.face = angLerp(e.face, toP, 1 - Math.exp(-dt * 10));
                    if (d < T.range + 0.2)
                    {
                        e.state = "windup"; e.t = 0;
                        e.m.anim?.play("Slash", fade: 0.08, speed: (0.42 * 1.7) / T.windup, once: true, restart: true);
                        break;
                    }
                    mx = dx; mz = dz; spd = T.speed;
                    break;
                case "windup":
                    if (T.kind == "warlord")
                    {
                        // Telegraph: lock the slam spot early, grow the red circle, then slam
                        if (e.t < 0.35) e.face = angLerp(e.face, toP, 1 - Math.exp(-dt * 4));
                        if (e.tg == null) e.tg = new EnemyTg { mark = telegraph(), x = 0, z = 0 };
                        if (e.t < 0.35) { e.tg.x = e.x + Math.sin(e.face) * 3.4; e.tg.z = e.z + Math.cos(e.face) * 3.4; }
                        var mk = e.tg.mark;
                        mk.g.visible = true;
                        mk.g.position.set(e.tg.x, groundY(e.tg.x, e.tg.z) + 0.06, e.tg.z);
                        mk.g.scale.setScalar(SLAM_R);
                        mk.fill.scale.setScalar(Math.min(1, e.t / T.windup));
                    }
                    else
                        e.face = angLerp(e.face, toP, 1 - Math.exp(-dt * 6));
                    if (e.t > T.windup)
                    {
                        e.state = "strike"; e.t = 0; e.hit = false;
                        e.lx = Math.sin(e.face) * T.lunge; e.lz = Math.cos(e.face) * T.lunge;
                    }
                    break;
                case "strike":
                    {
                        if (T.lunge != 0) { mx = e.lx; mz = e.lz; spd = Math.hypot(e.lx, e.lz) * Math.max(0, 1 - e.t / 0.3); }
                        var front = (dx * Math.sin(e.face) + dz * Math.cos(e.face)) / (d != 0 ? d : 1);
                        if (T.ranged != null && T.ranged.Length > 0)
                        {
                            if (!e.hit && e.t > 0.05) { e.hit = true; shoot(e, T); }
                        }
                        else
                        if (T.kind == "warlord" && e.tg != null)
                        {
                            // Area slam: hurts anyone still inside the red circle
                            if (!e.hit && e.t > 0.1)
                            {
                                e.hit = true;
                                e.tg.mark.g.visible = false;
                                if (Math.hypot(P.x - e.tg.x, P.z - e.tg.z) < SLAM_R + 0.4) hurtPlayer(T.dmg, e.tg.x, e.tg.z, 12, e);
                            }
                        }
                        else
                        if (!e.hit && e.t > (T.lunge != 0 ? 0.05 : 0.1) && d < T.range + 0.5 && front > 0.2)
                        {
                            e.hit = true;
                            var before = P.hp;
                            hurtPlayer(T.dmg, e.x, e.z, 8, e);
                            if (e.mods != null && e.mods.Contains("Vampiric") && P.hp < before) { e.hp = Math.min(T.hp, e.hp + (before - P.hp) * 1.5); sparks.burst(e.x, e.y + 1, e.z, "#ff4a6a", 10, 3, 0.08, 0.4); }
                        }
                        if (e.t > 0.35) { e.state = "recover"; e.t = 0; }
                        break;
                    }
                case "recover":
                    if (e.t > T.cd) { e.state = "chase"; e.t = 0; }
                    break;
                case "hurt":
                    if (e.t > 0.35)
                    {
                        // Finish the rest it was taking before you hit it, then chase again.
                        if (e.cdLeft > 0) { e.state = "recover"; e.t = T.cd - e.cdLeft; e.cdLeft = 0; }
                        else { e.state = "chase"; e.t = 0; }
                    }
                    break;
            }
            // Movement
            double vx = 0, vz = 0;
            var ml = Math.hypot(mx, mz);
            if (ml > 0.01 && spd > 0)
            {
                vx = (mx / ml) * spd; vz = (mz / ml) * spd;
                if (e.state == "wander") e.face = angLerp(e.face, Math.atan2(mx, mz), 1 - Math.exp(-dt * 5));
            }
            vx += e.kbx; vz += e.kbz;
            e.kbx *= Math.pow(0.002, dt); e.kbz *= Math.pow(0.002, dt);
            double nx = e.x + vx * dt, nz = e.z + vz * dt;
            if (walkable(nx, e.z)) e.x = nx;
            if (walkable(e.x, nz)) e.z = nz;
            // Keep apart from each other and from the player
            foreach (var o in enemies)
            {
                if (o == e || o.state == "dead") continue;
                double ox = e.x - o.x, oz = e.z - o.z, od = Math.hypot(ox, oz), min = e.T.r + o.T.r;
                if (od < min && od > 0.001) { e.x += (ox / od) * (min - od) * 0.5; e.z += (oz / od) * (min - od) * 0.5; }
            }
            if (d < T.r + 0.45 && d > 0.001) { e.x -= (dx / d) * (T.r + 0.45 - d); e.z -= (dz / d) * (T.r + 0.45 - d); }
            collide(e, T.r);
            e.y = groundY(e.x, e.z);

            // Animation
            var moving = Math.hypot(vx, vz);
            e.phase += dt * (3 + moving * 2);
            var root = e.m.root; var p = e.m.parts;
            root.position.set(e.x, e.y, e.z);
            root.rotation.y = e.face;
            if (e.m.anim != null)
            {
                var k = e.m.anim;
                var busy = e.state == "windup" || e.state == "strike" || (e.state == "recover" && e.t < 0.45);
                if (!busy)
                {
                    if (e.state == "hurt") k.play("Block", fade: 0.06, speed: 2.5);
                    else if (moving > 3) k.play("Run", fade: 0.2, speed: clamp(moving / 6, 0.7, 1.5));
                    else if (moving > 0.3) k.play("Walk", fade: 0.2, speed: clamp(moving / 2.4, 0.6, 1.6));
                    else k.play("Idle", fade: 0.3);
                }
                k.update(dt);
            }
            else if (e.m.beast != null)
            {
                // skeleton-free creature: its legs, wings and jelly are bent on the graphics card
                var u = e.m.beast.uni; var go = Math.min(1, moving / 3);
                u.uT.value += dt * (0.55 + go * 0.75);
                u.uMove.value += (go - u.uMove.value) * Math.min(1, dt * 8);
                u.uAtk.value = e.state == "windup" ? -0.5 * Math.min(1, e.t / T.windup) : e.state == "strike" ? Math.sin(Math.min(1, e.t / 0.3) * Math.PI) : u.uAtk.value * Math.max(0, 1 - dt * 10);
            }
            else if (T.kind == "slime")
            {
                var hop = moving > 0.5 ? Math.abs(Math.sin(e.phase)) * 0.5 : Math.abs(Math.sin(e.phase * 0.5)) * 0.08;
                var sy = 1 + Math.sin(e.phase * 2) * 0.06;
                if (e.state == "windup") sy = 1 - Math.min(0.35, e.t / T.windup * 0.35);
                p["body"].position.y = hop + (e.state == "strike" ? Math.sin(Math.min(1, e.t / 0.35) * Math.PI) * 0.9 : 0);
                p["body"].scale.set(1 + (1 - sy) * 0.6, sy, 1 + (1 - sy) * 0.6);
            }
            else if (T.kind == "spider")
            {
                var s = Math.min(1, moving / 3) + 0.15;
                for (int i = 0; i < 8; i++)
                {
                    var leg = p[$"l{i}"];
                    var side = i < 4 ? -1 : 1;
                    var @base = side * (Math.PI / 2) - side * ((i % 4) - 1.5) * 0.45;
                    leg.rotation.y = @base + Math.sin(e.phase * 2.2 + (i % 2) * Math.PI + (i < 4 ? 0 : Math.PI / 2)) * 0.35 * s;
                    leg.rotation.x = Math.max(0, Math.sin(e.phase * 2.2 + (i % 2) * Math.PI)) * -0.25 * s;
                }
                p["body"].position.y = Math.abs(Math.sin(e.phase * 2.2)) * 0.05 + (e.state == "windup" ? -0.15 : 0);
                p["body"].rotation.x = e.state == "windup" ? -0.35 : e.state == "strike" ? 0.15 : 0;
            }
            else if (T.kind == "wolf")
            {
                var s = Math.min(1, moving / 3);
                p["l0"].rotation.x = Math.sin(e.phase * 1.5) * 0.7 * s;
                p["l3"].rotation.x = Math.sin(e.phase * 1.5) * 0.7 * s;
                p["l1"].rotation.x = -Math.sin(e.phase * 1.5) * 0.7 * s;
                p["l2"].rotation.x = -Math.sin(e.phase * 1.5) * 0.7 * s;
                p["tail"].rotation.y = Math.sin(e.phase * 2) * 0.4;
                p["body"].rotation.x = e.state == "windup" ? 0.18 : e.state == "strike" ? -0.25 : 0;
                p["body"].position.y = e.state == "windup" ? -0.12 : 0;
            }
            else if (T.kind == "big")
            {
                var s = Math.min(1, moving / 2);
                p["legL"].rotation.x = Math.sin(e.phase * 1.2) * 0.4 * s;
                p["legR"].rotation.x = -Math.sin(e.phase * 1.2) * 0.4 * s;
                var arm = Math.sin(e.phase) * 0.15;
                if (e.state == "windup") arm = -2.6 * ease(e.t / (T.windup * 0.7));
                else if (e.state == "strike") arm = -2.6 + ease(e.t / 0.12) * 3;
                p["armL"].rotation.x = arm; p["armR"].rotation.x = arm;
                if (e.state == "strike" && e.t < dt * 1.5) { sfx.boom(); shake = Math.max(shake, 0.4); dust.ring(e.x + Math.sin(e.face) * 2, 0.2, e.z + Math.cos(e.face) * 2, "#9a8f80", 20, 6, 0.25, 0.5); }
            }
            else if (T.kind == "cd" && e.m.cd != null)
            {
                // Claude Design monster: its own idle/attack animation, timed to the game's wind-up and strike
                const double IMP = 1.1, END = 2.3;
                double u = -1;
                if (e.state == "windup") u = Math.min(1, e.t / T.windup) * IMP;
                else if (e.state == "strike") u = IMP + Math.min(1, e.t / 0.35) * 0.35;
                else if (e.state == "recover") u = IMP + 0.35 + Math.min(1, e.t / Math.max(0.3, T.cd)) * (END - IMP - 0.35);
                if (u >= 0) e.m.cd.update("attack", u); else e.m.cd.update("idle", time + e.phase);
                // walking on top: swing whatever legs this creature has
                double s = Math.min(1, moving / 3), ph = e.phase * 1.7; var rg = e.m.cd.rig;
                THREE.Object3D R(string n) => rg.TryGetValue(n, out var o) ? o : null; // rg[n] (undefined when missing)
                if (s > 0.05 && u < 0)
                {
                    var sw = Math.sin(ph) * 0.65 * s;
                    if (R("legL") != null && R("legR") != null) { R("legL").rotation.x += sw; R("legR").rotation.x -= sw; if (R("kneeL") != null) R("kneeL").rotation.x += Math.max(0, -sw) * 0.9; if (R("kneeR") != null) R("kneeR").rotation.x += Math.max(0, sw) * 0.9; if (R("armL") != null) R("armL").rotation.x -= sw * 0.5; if (R("armR") != null) R("armR").rotation.x += sw * 0.5; }
                    foreach (var (n, k) in new[] { ("legFL", 1), ("legBR", 1), ("legFR", -1), ("legBL", -1) }) if (R(n) != null) R(n).rotation.x += sw * k;
                    for (int i = 0; i < 4; i++) foreach (var sd in new[] { "L", "R" }) { var l = R($"leg{sd}{i}"); if (l != null) l.rotation.x += Math.sin(ph * 1.4 + i * 1.6 + (sd == "L" ? 0 : Math.PI)) * 0.3 * s; }
                    if (R("body") != null) R("body").position.y += Math.abs(Math.sin(ph)) * 0.04 * s;
                }
            }
            else if (T.kind == "warlord")
            {
                // Lumbering giant: heavy sway when walking, rears back for the slam, anchor drags behind
                var s = Math.min(1, moving / 1.5);
                THREE.Object3D body = p["body"], up = p["upper"], jaw = p["jaw"];
                body.position.y = Math.abs(Math.sin(e.phase * 0.9)) * 0.08 * s;
                body.rotation.z = Math.sin(e.phase * 0.9) * 0.05 * s;
                double lean = 0.3 + Math.sin(e.phase * 0.5) * 0.03, twist = 0.16;
                if (e.state == "windup") { var k = ease(Math.min(1, e.t / (T.windup * 0.8))); lean = 0.3 - 0.45 * k; twist = 0.16 + 0.35 * k; }
                else if (e.state == "strike") { var k = ease(Math.min(1, e.t / 0.12)); lean = -0.15 + 0.75 * k; twist = 0.51 - 0.5 * k; }
                else if (e.state == "recover") { var k = ease(Math.min(1, e.t / 0.8)); lean = 0.6 - 0.3 * k; twist = 0.01 + 0.15 * k; }
                up.rotation.x = lean; up.rotation.y = twist;
                jaw.rotation.x = 0.18 + (e.state == "windup" ? 0.35 * Math.min(1, e.t / 0.4) : 0);
                if (e.state == "windup" && e.t < dt * 1.5) sfx.roar();
                if (e.state == "strike" && e.t < dt * 1.5 && e.tg != null) { sfx.boom(); shake = Math.max(shake, 0.7); dust.ring(e.tg.x, groundY(e.tg.x, e.tg.z) + 0.2, e.tg.z, "#9a8f80", 28, 8, 0.3, 0.6); sparks.burst(e.tg.x, groundY(e.tg.x, e.tg.z) + 0.3, e.tg.z, "#ffb347", 14, 6, 0.08, 0.4); }
            }
            else
            {
                var s = Math.min(1, moving / 2);
                p["legL"].rotation.x = Math.sin(e.phase * 1.4) * 0.8 * s;
                p["legR"].rotation.x = -Math.sin(e.phase * 1.4) * 0.8 * s;
                p["armL"].rotation.x = -Math.sin(e.phase * 1.4) * 0.6 * s;
                if (e.state == "windup") p["armR"].rotation.x = -Math.PI * 0.95 * Math.min(1, e.t / (T.windup * 0.6));
                else if (e.state == "strike") p["armR"].rotation.x = -Math.PI * 0.95 + ease(e.t / 0.15) * 2.5;
                else p["armR"].rotation.x = Math.sin(e.phase * 1.4) * 0.6 * s - 0.3;
            }
            if (e.flash > 0) tint(e.m, "#ffffff", cine.manual ? 0.45 : 2);
            else if (e.state == "windup" && !cine.manual) tint(e.m, "#ff2020", 0.4 + Math.sin(e.t * 30) * 0.3); // the red warning is for players, not for films
            else tint(e.m, "#000", 0);

            // Health bar
            if (T.boss)
            {
                if (e.state != "wander" && d < 30)
                {
                    bossBar.hidden = false;
                    bossName.textContent = T.name;
                    bossFill.style.width = $"{JS.str((Math.max(0, e.hp) / (e.partyMax ?? T.hp)) * 100)}%";
                    if (partyBossHere()) online.bossBase = T.hp;
                }
                e.bar.style.display = "none";
                return;
            }
            var show = (e.hp < T.hp || e.state != "wander" || e.mods != null) && d < 30;
            if (show)
            {
                var (sx, sy, vis) = project(e.x, e.y + (T.kind == "slime" ? 1.6 : e.m.top != null && e.m.top.Value != 0 ? e.m.top.Value * e.@base : T.kind == "knight" ? 2.7 * e.@base : 2.3), e.z);
                e.bar.style.display = vis ? "block" : "none";
                e.bar.style.transform = $"translate({JS.str(sx)}px, {JS.str(sy)}px) translate(-50%, -50%)";
                (e.bar.firstChild as HTMLElement).style.width = $"{JS.str((Math.max(0, e.hp) / T.hp) * 100)}%";
            }
            else e.bar.style.display = "none";
        }

        // Start-up statements of lines 427–947, in TS order (called at the end of init_A)
        static void init_A_enemies()
        {
            zones = new List<Zone>
            {
                new Zone { x = -34, z = 46, r = 16, types = new List<string> { "slime", "slime", "wolf" }, max = 7, timer = 0 },
                new Zone { x = 34, z = 48, r = 16, types = new List<string> { "slime", "wolf", "slime" }, max = 7, timer = 0 },
                new Zone { x = -32, z = -14, r = 16, types = new List<string> { "goblin", "wolf" }, max = 6, timer = 0 },
                new Zone { x = 32, z = -18, r = 16, types = new List<string> { "goblin", "wolf", "goblin" }, max = 6, timer = 0 },
                new Zone { x = 0, z = -42, r = 9, types = new List<string> { "goblin", "wolf" }, max = 4, timer = 0 },
                new Zone { x = -62, z = -4, r = 14, types = new List<string> { "spider", "spider", "wolf" }, max = 5, timer = 0 },
                new Zone { x = 62, z = 30, r = 14, types = new List<string> { "spider", "wolf" }, max = 5, timer = 0 },
                // Malgrath's war camp: one world boss, back 3 minutes after he falls
                new Zone { x = MALGRATH_CAMP.x, z = MALGRATH_CAMP.z, r = 4, types = new List<string> { "malgrath" }, max = 1, timer = 0, respawn = 180 },
                // the warlord's horde guards his camp
                new Zone { x = MALGRATH_CAMP.x + 12, z = MALGRATH_CAMP.z + 4, r = 9, types = new List<string> { "orc", "goblinArcher", "orc", "wolf" }, max = 5, timer = 0 },
            };
        }
    }
}
