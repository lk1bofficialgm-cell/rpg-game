// Port of src/main.ts, lines 4089–4410 (part E): the bot autopilot (?bot): training fields, the outdoor nav grid and its
// A* routes, gear upkeep, walking / fighting, dungeon pathing (Dijkstra on the map grid), botThink.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.World;
using static Embervale.Places;
using static Embervale.Loot;
using static Embervale.Online;

namespace Embervale
{
    public static partial class Game
    {
        // =====================================================================
        // Bot autopilot (?bot): an agent plays with the same controls a player has.
        // It farms a field until it's strong enough, walks to the Mossy Crypt, finds
        // the key, opens the door and fights the boss with its party.
        // =====================================================================
        // PORT: `const BOT = new URLSearchParams(location.search)` → BOT.has(x) / BOT.get(x) are location.has(x) / location.param(x).
        public static bool botOn; // set in init_E()
        // type BotPhase = 'boot' | 'farm' | 'travel' | 'dungeon' | 'done' | 'dead';  (a plain string)
        public class BotState
        {
            public string phase; public string note; public double t, stuckT, lastX, lastZ, sideT, sideX, sideZ;
            public List<string> log; public bool won; public double deaths, kills;
        }
        public static BotState bot = new BotState { phase = "boot", note = "", t = 0, stuckT = 0, lastX = 0, lastZ = 0, sideT = 0, sideX = 0, sideZ = 0, log = new List<string>(), won = false, deaths = 0, kills = 0 };
        public static void botLog(string s) { bot.note = s; bot.log.Add($"{JS.str(Math.round(playTime))}s {s}"); if (bot.log.Count > 60) bot.log.RemoveAt(0); }
        public static double botTargetLvl; // set in init_E()
        /** 'crypt': train, then clear the Mossy Crypt with the party. 'level': just train up to the target level. */
        public static string botGoal; // set in init_E()
        public static bool botBooting = false;

        public static async Task botBoot()
        {
            if (botBooting) return;
            botBooting = true;
            useToken(location.param("token") ?? "", location.param("name") ?? "");
            try { localStorage.clear(); } catch { /* ignore */ }
            // continue the account's own hero from its cloud save
            J s = null;
            try { s = (await fetchMe()).save; } catch { /* offline: new hero */ }
            if (s != null && (s.isObject || s.isArray)) // s && typeof s === 'object'
            {
                startGame(s);
                botLog($"Continuing my hero (level {JS.str(P.lvl)})");
            }
            else
            {
                startGame(null);
                endIntro();
                botLog("Started a new hero");
            }
            tut.step = 99;
            bot.phase = "farm";
        }

        /** Where to train: harder fields as the hero gets stronger, moving on when a field is cleared out. */
        public static Zone botZone = null;
        public static Zone botField()
        {
            var pool = P.lvl < 4 ? new List<Zone> { zones[0], zones[1] }   // slimes and wolves
                : P.lvl < 7 ? new List<Zone> { zones[2], zones[3], zones[4] }   // brigands and wolves, across the river
                : new List<Zone> { zones[5], zones[6], zones[3] };              // giant spiders
            int alive(Zone z) => enemies.Count((e) => e.zone == z && e.state != "dead");
            if (botZone == null || !pool.Contains(botZone) || alive(botZone) < 2)
            {
                // [...pool].sort((a, b) => alive(b) - alive(a) || dist(a) - dist(b))[0]  (stable)
                var pick = pool.OrderByDescending((z) => alive(z)).ThenBy((z) => Math.hypot(z.x - P.x, z.z - P.z)).First();
                if (pick != botZone) botZone = pick;
            }
            return botZone;
        }
        // ---- outdoor navigation grid: water, steep hills, trees and rocks are blocked ----
        public const double NAV = 2;
        public const int NAV_N = 108;
        public static byte[] navBlocked = null;
        public static int navCell(double v) => (int)Math.max(0, Math.min(NAV_N - 1, Math.floor((v + 108) / NAV)));
        public static double navPos(int i) => -108 + (i + 0.5) * NAV;
        public static byte[] navGrid()
        {
            if (navBlocked != null) return navBlocked;
            navBlocked = new byte[NAV_N * NAV_N];
            var probe = new XZ { x = 0, z = 0 };
            for (int r = 0; r < NAV_N; r++) for (int c = 0; c < NAV_N; c++)
            {
                double x = navPos(c), z = navPos(r);
                var bad = !World.walkable(x, z);
                if (!bad) { probe.x = x; probe.z = z; World.collide(probe, 0.7); bad = Math.hypot(probe.x - x, probe.z - z) > 0.4; }
                navBlocked[r * NAV_N + c] = (byte)(bad ? 1 : 0);
            }
            return navBlocked;
        }
        /** A* over the outdoor grid. */
        public static List<(double, double)> navRoute(double fx, double fz, double tx, double tz)
        {
            var g = navGrid();
            var start = navCell(fz) * NAV_N + navCell(fx);
            var goal = navCell(tz) * NAV_N + navCell(tx);
            if (g[goal] != 0)
            { // target inside a tree or hill: use the nearest open cell
                int best = -1; double bd = double.PositiveInfinity;
                for (int dr = -4; dr <= 4; dr++) for (int dc = -4; dc <= 4; dc++)
                {
                    int r = goal / NAV_N + dr, c = (goal % NAV_N) + dc;
                    if (r < 0 || c < 0 || r >= NAV_N || c >= NAV_N || g[r * NAV_N + c] != 0) continue;
                    double d = dr * dr + dc * dc;
                    if (d < bd) { bd = d; best = r * NAV_N + c; }
                }
                if (best < 0) return null;
                goal = best;
            }
            double h(int k) => Math.hypot((k % NAV_N) - (goal % NAV_N), k / NAV_N - goal / NAV_N);
            var gs = new Dictionary<int, double> { [start] = 0 };
            var prev = new Dictionary<int, int>();
            var open = new List<(double, int)> { (h(start), start) };
            var closed = new HashSet<int>();
            var found = false;
            while (open.Count > 0 && closed.Count < 9000)
            {
                int bi = 0;
                for (int k = 1; k < open.Count; k++) if (open[k].Item1 < open[bi].Item1) bi = k;
                var cur = open[bi].Item2; open.RemoveAt(bi);
                if (cur == goal) { found = true; break; }
                if (closed.Contains(cur)) continue;
                closed.Add(cur);
                int cr = cur / NAV_N, cc = cur % NAV_N;
                for (int dr = -1; dr <= 1; dr++) for (int dc = -1; dc <= 1; dc++)
                {
                    if (dr == 0 && dc == 0) continue;
                    int nr = cr + dr, nc = cc + dc;
                    if (nr < 0 || nc < 0 || nr >= NAV_N || nc >= NAV_N) continue;
                    var nk = nr * NAV_N + nc;
                    if (g[nk] != 0 && nk != start) continue;
                    if (dr != 0 && dc != 0 && (g[cr * NAV_N + nc] != 0 || g[nr * NAV_N + cc] != 0)) continue; // no corner cutting
                    var ng = gs[cur] + (dr != 0 && dc != 0 ? 1.414 : 1);
                    if (ng < (gs.TryGetValue(nk, out var gk) ? gk : double.PositiveInfinity)) { gs[nk] = ng; prev[nk] = cur; open.Add((ng + h(nk), nk)); }
                }
            }
            if (!found) return null;
            var path = new List<(double, double)>();
            for (int? k = goal; k != null; k = prev.TryGetValue(k.Value, out var pk) ? pk : (int?)null) path.Insert(0, (navPos(k.Value % NAV_N), navPos(k.Value / NAV_N)));
            return path;
        }
        public static List<(double, double)> navPath = null;
        public static string navGoal = "";
        public static double navT = 0;
        /** Walk anywhere outdoors along a real route (bridges, around hills and trees). */
        public static void botTravel(double x, double z, double dt)
        {
            var key = $"{JS.str(Math.round(x / 4))},{JS.str(Math.round(z / 4))}";
            navT -= dt;
            if (key != navGoal || navT <= 0 || navPath == null) { navGoal = key; navT = 3; navPath = navRoute(P.x, P.z, x, z); }
            if (navPath == null || navPath.Count < 2) { botWalk(x, z, dt); return; }
            while (navPath.Count > 1 && Math.hypot(navPath[0].Item1 - P.x, navPath[0].Item2 - P.z) < 1.6) navPath.RemoveAt(0);
            var (wx, wz) = navPath[(int)Math.min(1, navPath.Count - 1)];
            botWalk(wx, wz, dt);
        }
        /** Wear anything better than what's on, and sell off junk when the bag fills up. */
        public static double botGearT = 0;
        public static void botGear(double dt)
        {
            botGearT += dt;
            if (botGearT < 2) return;
            botGearT = 0;
            // gear[slot] is undefined (score 0) for an empty slot
            Item worn(string slot) => gear.TryGetValue(slot, out var w) ? w : null;
            foreach (var it in bag.ToList())
            {
                if (score(it) > score(worn(it.slot))) { equip(it); botLog($"Equipped {it.name}"); }
            }
            if (bag.Count >= BAG_MAX - 3) salvage(bag.Where((i) => score(i) <= score(worn(i.slot))).ToList());
        }

        /** Walk toward a point, sidestepping when stuck on something. */
        public static void botWalk(double x, double z, double dt)
        {
            attackTarget = null;
            if (bot.sideT > 0) { bot.sideT -= dt; moveTarget = new XZ { x = bot.sideX, z = bot.sideZ }; return; }
            moveTarget = new XZ { x = x, z = z };
            bot.stuckT += dt;
            if (bot.stuckT > 1.5)
            {
                var moved = Math.hypot(P.x - bot.lastX, P.z - bot.lastZ);
                bot.lastX = P.x; bot.lastZ = P.z; bot.stuckT = 0;
                if (moved < 0.8)
                {
                    var a = Math.atan2(x - P.x, z - P.z) + (Math.random() < 0.5 ? 1.6 : -1.6);
                    bot.sideX = P.x + Math.sin(a) * 4; bot.sideZ = P.z + Math.cos(a) * 4; bot.sideT = 1.2;
                }
            }
        }

        /** Fight the closest monster within `range`; returns false if there is none. */
        public static bool botFight(double range, double dt, Func<Enemy, bool> near = null)
        {
            Enemy best = null; double bd = range;
            foreach (var e in enemies)
            {
                if (e.state == "dead" || (near != null && !near(e))) continue;
                var d = Math.hypot(e.x - P.x, e.z - P.z);
                if (d < bd) { bd = d; best = e; }
            }
            if (best == null) return false;
            var reach = best.T.boss ? 3.0 : 2.2;
            if (bd > reach)
            {
                if (dungeon != null) botPathTo(best.x, best.z, false, dt); else if (bd > 5) botTravel(best.x, best.z, dt); else botWalk(best.x, best.z, dt);
                if (best.T.boss && bd < 12 && bd > 5 && P.mp >= 12) { P.face = Math.atan2(best.x - P.x, best.z - P.z); fire(); }
                return true;
            }
            moveTarget = null; attackTarget = null;
            P.face = Math.atan2(best.x - P.x, best.z - P.z);
            var crowd = enemies.Count((e) => e.state != "dead" && Math.hypot(e.x - P.x, e.z - P.z) < 3.2);
            if (crowd >= 2 || best.T.boss) useSkill("whirl");
            if (best.T.boss) useSkill("cry");
            // dodge out of a boss wind-up, otherwise keep swinging
            if (best.T.boss && best.state == "windup" && best.t > best.T.windup * 0.55) roll();
            else attack();
            return true;
        }

        // ---- dungeon pathfinding on the map grid ----
        public static double botPassable(int c, int r, bool doorsOpen)
        {
            var d = dungeon;
            if (r < 0 || c < 0 || r >= d.H || c >= d.W) return 0;
            var ch = d.rows[r][c];
            if (ch == "#" || ch == "X") return 0;
            if (ch == "D" && !d.open.Contains($"{r},{c}")) return doorsOpen ? 2 : 0;
            return ch == "^" ? 8 : 1;
        }
        /** Cheapest route over the grid (Dijkstra). Cells are (c, r). */
        public static List<(int, int)> botRoute((int, int) from, (int, int) to, bool doorsOpen)
        {
            var d = dungeon;
            int key(int c, int r) => r * d.W + c;
            var dist = new Dictionary<int, double> { [key(from.Item1, from.Item2)] = 0 };
            var prev = new Dictionary<int, int>();
            var open = new List<(double, int, int)> { (0, from.Item1, from.Item2) };
            var dirs = new (int, int)[] { (1, 0), (-1, 0), (0, 1), (0, -1) };
            while (open.Count > 0)
            {
                open = open.OrderBy((a) => a.Item1).ToList(); // open.sort((a, b) => a[0] - b[0])  (stable, like JS)
                var (g, c, r) = open[0]; open.RemoveAt(0);
                if (c == to.Item1 && r == to.Item2) break;
                if (g > (dist.TryGetValue(key(c, r), out var dcr) ? dcr : double.PositiveInfinity)) continue;
                foreach (var (dc, dr) in dirs)
                {
                    int nc = c + dc, nr = r + dr;
                    var cost = botPassable(nc, nr, doorsOpen);
                    if (cost == 0) continue;
                    var ng = g + cost;
                    if (ng < (dist.TryGetValue(key(nc, nr), out var dn) ? dn : double.PositiveInfinity)) { dist[key(nc, nr)] = ng; prev[key(nc, nr)] = key(c, r); open.Add((ng, nc, nr)); }
                }
            }
            var end = key(to.Item1, to.Item2);
            if (!dist.ContainsKey(end)) return null;
            var path = new List<(int, int)>();
            for (int? k = end; k != null; k = prev.TryGetValue(k.Value, out var pk) ? pk : (int?)null) path.Insert(0, (k.Value % d.W, k.Value / d.W));
            return path;
        }
        public static void botPathTo(double x, double z, bool doorsOpen, double dt)
        {
            var d = dungeon;
            var route = botRoute(d.cell(P.x, P.z), d.cell(x, z), doorsOpen);
            if (route == null || route.Count <= 2) { botWalk(x, z, dt); return; }
            var (c, r) = route[(int)Math.min(2, route.Count - 1)];
            var (wx, wz) = d.toW(c, r);
            botWalk(wx, wz, dt);
        }

        public static void botDungeon(double dt)
        {
            var d = dungeon;
            if (botFight(9, dt)) return;
            var bossDead = flags.Contains($"boss:{d.def.id}");
            if (bossDead || (online.party?.status == "won"))
            {
                if (!bot.won) { bot.won = true; botLog("The boss is down! Dungeon cleared."); }
                bot.phase = "done";
                moveTarget = null;
                return;
            }
            var (bx, bz) = d.boss;
            (int, int) me = d.cell(P.x, P.z), goal = d.cell(bx, bz);
            var route = botRoute(me, goal, true);
            if (route == null) { botLog("No way to the boss?"); return; }
            var doorAt = route.FindIndex((cr) => d.rows[cr.Item2][cr.Item1] == "D" && !d.open.Contains($"{cr.Item2},{cr.Item1}"));
            if (doorAt < 0) { botPathTo(bx, bz, false, dt); return; }
            var door = route[doorAt];
            if (P.keys > 0)
            {
                var (dx, dz) = d.toW(door.Item1, door.Item2);
                if (Math.hypot(dx - P.x, dz - P.z) < 3.0) { moveTarget = null; interact(); botLog("Unlocked the door with a key"); }
                else botPathTo(dx, dz, true, dt);
                return;
            }
            // need a key: go to the closest one we can reach
            var keysLeft = d.keys.Where((k) => k.mesh.visible).Select((k) => new { k, route = botRoute(me, (k.c, k.r), false) }).Where((x) => x.route != null).ToList();
            keysLeft = keysLeft.OrderBy((a) => a.route.Count).ToList(); // keysLeft.sort((a, b) => a.route.length - b.route.length)  (stable)
            if (keysLeft.Count > 0)
            {
                var (kx, kz) = d.toW(keysLeft[0].k.c, keysLeft[0].k.r);
                if (bot.note != "Going for the key") botLog("Going for the key");
                botPathTo(kx, kz, false, dt);
            }
            else botLog("Stuck: no key in reach");
        }

        public static void botThink(double dt)
        {
            if (!botOn) return;
            bot.t += dt;
            if (bot.phase == "boot") { if (heroReady) Engine.fire(botBoot()); return; }
            if (mode == "dead")
            {
                bot.deaths++;
                botLog("Fell in battle. Getting back up.");
                byId("b-rise")?.click();
                bot.phase = "farm";
                return;
            }
            if (mode == "dialog") { advance(); return; }
            if (mode == "shop") { closeShop(); return; }
            if (mode == "menu") { closeMenu(); return; }
            if (mode != "play" || bot.phase == "done") return;
            if (P.hp < P.maxHp * 0.35 && P.potions > 0) drinkPotion();
            botGear(dt);
            if (botGoal == "level" && P.lvl >= botTargetLvl)
            {
                bot.phase = "done"; botLog($"Reached level {JS.str(P.lvl)}!"); save(); cloudSave(saveData(), true);
                moveTarget = null;
                return;
            }
            if (dungeon != null) { bot.phase = "dungeon"; botDungeon(dt); return; }
            var crypt = entrances.First((e) => e.d.def.id == "crypt");
            if (P.lvl < botTargetLvl)
            {
                if (bot.phase != "farm") { bot.phase = "farm"; }
                var field = botField();
                var where = field == zones[0] || field == zones[1] ? "the fields" : field == zones[5] || field == zones[6] ? "the spider woods" : "the brigand camps";
                if (bot.note != $"Training at {where} (level {JS.str(P.lvl)})" && !bot.note.StartsWith("Equipped")) botLog($"Training at {where} (level {JS.str(P.lvl)})");
                var nearField = Math.hypot(P.x - field.x, P.z - field.z) < field.r + 8;
                if (!(nearField && botFight(14, dt, (e) => Math.hypot(e.x - field.x, e.z - field.z) < field.r + 6)))
                {
                    if (botFight(4, dt)) return; // defend yourself on the way
                    botTravel(field.x, field.z, dt);
                }
                return;
            }
            if (botGoal == "level") return;
            if (bot.phase != "travel") { bot.phase = "travel"; botLog($"Level {JS.str(P.lvl)}. Heading to the Mossy Crypt"); }
            var (ex, ez) = front(crypt, 2.4);
            if (botFight(5, dt)) return;
            if (Math.hypot(ex - P.x, ez - P.z) < 2.6)
            {
                moveTarget = null;
                // go in together: wait at the door until every online party member is here (or already inside)
                var party = online.party;
                if (party != null)
                {
                    var mates = party.members.Where((m) => m.online && m.name != online.name).ToList();
                    var ready = mates.Where((m) => m.zone == $"dungeon:{party.dungeon}" || online.others.Any((o) => o.name == m.name && Math.hypot(o.x - ex, o.z - ez) < 10)).ToList();
                    if (ready.Count < mates.Count)
                    {
                        var msg = $"Waiting for the party at the crypt ({JS.str(ready.Count + 1)}/{JS.str(mates.Count + 1)} here)";
                        if (bot.note != msg) botLog(msg);
                        return;
                    }
                }
                enterDungeon(crypt);
                botLog("Entered the Mossy Crypt");
            }
            else botWalk(ex, ez, dt);
        }
        // PORT: `if (botOn) Object.defineProperty(window, 'botState' / 'botView', …)` (window globals for the bot runner) is not
        // ported: there is no page `window` to read them from. `bot` and the values botView listed stay reachable as Game fields.
    }
}
