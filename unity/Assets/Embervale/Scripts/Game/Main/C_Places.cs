// Port of main.ts lines 1860-2209 (part C, first file): dungeons and their entrances, the Endless Depths, the vault
// boulder, the Warden Seal gate, lore stones, the fairy fountain, secrets, outdoor collision, entering / leaving
// dungeons, the fade transition, rewards and mini-bosses, updateDungeon, updatePlaces, openGate, applyFlags.
// init_C() (the top-level statements of lines 1860-2750, in TS order) is at the top of this file.
// The rest of part C: C_Quests.cs (quests, dialog, interaction spots, NPC updates) and C_Title.cs (mode, save,
// title screen, how-to, start, intro, tutorial, goal beam, name tags, lobby showcase, openMenu / closeMenu).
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
        // Top-level statements of main.ts lines 1860-2750, in TS order (fields whose initializers call functions,
        // touch the scene / DOM or read other Game fields are assigned here).
        public static async Task init_C()
        {
            // ---- Dungeons and secrets ----
            dungeons = DUNGEONS.Select((d, i) => buildDungeon(d, scene, 1000, i * 220)).ToList();
            foreach (var d in dungeons) foreach (var (x, z, r, c) in d.chests) addChest($"{d.def.id}-{r}-{c}", x, z, CHEST_LOOT[d.def.id].Item1, CHEST_LOOT[d.def.id].Item2, d.def.id);

            // Cave entrances
            entrances = dungeons.Select((d) =>
            {
                var (x, z) = findWalkable(d.def.entrance.x, d.def.entrance.z);
                var face = d.def.secret ? Math.atan2(-x, -z) : Math.atan2(VILLAGE.x - x, VILLAGE.z - z);
                var g = caveEntrance(d.def.torch);
                g.position.set(x, World.groundY(x, z) - 0.2, z);
                g.rotation.y = face;
                outdoor.add(g);
                return new Entrance { d = d, x = x, z = z, face = face };
            }).ToList();

            // The Endless Depths: a stairway near the village into random floors that get harder
            depthsEnt = ((Func<XZFace>)(() =>
            {
                var (x, z) = findWalkable(VILLAGE.x + 22, VILLAGE.z - 10);
                var face = Math.atan2(VILLAGE.x - x, VILLAGE.z - z);
                var g = caveEntrance("#b06bff");
                g.position.set(x, World.groundY(x, z) - 0.2, z);
                g.rotation.y = face;
                outdoor.add(g);
                return new XZFace { x = x, z = z, face = face };
            }))();
            depthsRun = new DepthsRun { seed = JS.dateNow() };

            // The cracked boulder that hides the vault
            vaultEnt = entrances.Find((e) => e.d.def.secret);
            var (bpx, bpz) = front(vaultEnt, 1.8);
            boulderPos = new XZ { x = bpx, z = bpz };
            boulder = crackedBoulder();
            boulder.position.set(bpx, World.groundY(bpx, bpz) - 0.3, bpz);
            boulder.rotation.y = vaultEnt.face;
            outdoor.add(boulder);

            // The Warden Seal on the mountain pass
            GATE = new XZ { x = pathX(-62), z = -62 };
            gate = sealGate();
            gate.g.position.set(GATE.x, World.groundY(GATE.x, GATE.z) - 0.2, GATE.z);
            outdoor.add(gate.g);

            // Lore stones
            loreStones = LORE.Select((l, i) =>
            {
                var (x0, z0, text) = l;
                var (x, z) = findWalkable(x0, z0);
                var s = loreStone();
                s.g.position.set(x, World.groundY(x, z) - 0.1, z);
                s.g.rotation.y = Math.atan2(VILLAGE.x - x, VILLAGE.z - z);
                outdoor.add(s.g);
                return new LoreStone { x = x, z = z, text = text, rune = s.rune, i = i };
            }).ToList();

            // The fairy fountain
            var (fx0, fz0) = findWalkable(84, 84);
            FOUNTAIN = new XZ { x = fx0, z = fz0 };
            fountainG = fountain();
            fountainG.position.set(fx0, World.groundY(fx0, fz0) - 0.1, fz0);
            outdoor.add(fountainG);

            SECRET_TOTAL = dungeons.Aggregate(0.0, (n, d) => n + d.cracks.Count) + LORE.Count + 2;

            returnPos = new XZFace { x = SPAWN.x, z = SPAWN.z, face = Math.PI };
            fadeEl = byId("fade");

            // ---- Dialog ----
            dlgEl = byId("dialog");

            // ---- Game flow: title, save ----
            screen = byId("screen");
            howEl = byId("howto");

            // ---- Tutorial ----
            tutEl = byId("tutorial");

            // ---- Goal beam ----
            beamMat = new THREE.ShaderMaterial("Embervale/Beam", new THREE.MaterialParameters
            {
                transparent = true, depthWrite = false, blending = THREE.AdditiveBlending, side = THREE.DoubleSide,
            });
            // PORT: the GLSL vertex/fragment shaders are Resources/Shaders/Beam.shader ("Embervale/Beam").
            beamMat.uniforms["uTime"] = new THREE.Uniform<double>(0);
            beamMat.uniforms["uFade"] = new THREE.Uniform<double>(1);
            beam = new THREE.Group();
            beamCore = new THREE.Mesh(new THREE.CylinderGeometry(0.28, 0.45, 70, 16, 1, true).translate(0, 35, 0), beamMat);
            // PORT: `if (engine === 'webgpu') await gpuBeam(beamCore, beamMat);` dropped (no WebGPU)
            beamRing = new THREE.Mesh(new THREE.RingGeometry(1.2, 1.5, 32).rotateX(-Math.PI / 2), new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color("#ffd23f").multiplyScalar(2), transparent = true, opacity = 0.8, toneMapped = false, depthWrite = false }));
            beamRing.position.y = 0.12;
            beam.add(beamCore, beamRing);
            beam.visible = false;
            scene.add(beam);

            // ---- Pause menu ----
            menuEl = byId("menu");
            await Task.CompletedTask;
        }

        // =====================================================================
        // Dungeons and secrets
        // =====================================================================
        public static List<Dungeon> dungeons;
        public static Dungeon dungeon = null;
        public static string here() => (dungeon != null ? dungeon.def.id : "out");
        public static HashSet<string> flags = new HashSet<string>();
        public static double shards = 0;
        public static readonly Dictionary<string, (double, double)> CHEST_LOOT = new Dictionary<string, (double, double)> { ["crypt"] = (60, 1), ["mines"] = (90, 2), ["vault"] = (150, 3) };

        public static (double, double) findWalkable(double x, double z)
        {
            for (double r = 0; r < 40; r += 1.5) for (int a = 0; a < 16; a++)
                {
                    double px = x + Math.cos((a / 16.0) * Math.PI * 2) * r, pz = z + Math.sin((a / 16.0) * Math.PI * 2) * r;
                    if (new (double, double)[] { (0, 0), (3, 0), (-3, 0), (0, 3), (0, -3) }.All((o) => World.walkable(px + o.Item1, pz + o.Item2))) return (px, pz);
                }
            return (x, z);
        }

        // Cave entrances
        /// <summary>TS `{ x: number; z: number; face: number }` (what `front` takes; also the Depths stairway and returnPos).</summary>
        public class XZFace { public double x, z, face; }
        public class Entrance : XZFace { public Dungeon d; }
        public static List<Entrance> entrances;
        public static (double, double) front(XZFace e, double k) => (e.x + Math.sin(e.face) * k, e.z + Math.cos(e.face) * k);

        // The Endless Depths: a stairway near the village into random floors that get harder
        public static XZFace depthsEnt;
        public class DepthsRun { public double seed; }
        public static DepthsRun depthsRun;
        public static Dialog depthsDialog()
        {
            var choices = new List<DialogChoice> { new DialogChoice { label = "Start at Floor 1", act = () => { Engine.setTimeout(() => enterDepths(1), 0); return null; } } };
            var cont = Math.max(1, depthBest - 1);
            if (cont > 1) choices.Add(new DialogChoice { label = $"Continue at Floor {JS.str(cont)}", act = () => { Engine.setTimeout(() => enterDepths(cont), 0); return null; } });
            choices.Add(new DialogChoice { label = "Not now", act = () => null });
            return new Dialog
            {
                name = "The Endless Depths",
                lines = new List<string> { depthBest != 0
                    ? $"A stairway that never ends. Each floor is new, harder, and richer in loot. Deepest floor reached: {JS.str(depthBest)}."
                    : "A stairway that never ends. Each floor is new, harder, and richer in loot. Defeat the guardian on each floor to go deeper." },
                choices = choices,
            };
        }
        public static void disposeDepths(Dungeon d)
        {
            scene.remove(d.group);
            d.group.traverse((o) =>
            {
                var m = o;
                if (m.geometry != null) m.geometry.dispose();
            });
            for (int i = chests.Count - 1; i >= 0; i--) if (chests[i].where == d.def.id) { scene.remove(chests[i].m.root); chests.RemoveAt(i); }
        }
        public static void enterDepths(double floor)
        {
            var old = dungeon;
            var def = makeDepthsDef(floor, depthsRun.seed);
            var d = buildDungeon(def, scene, 1000, 900);
            foreach (var (x, z, r, c) in d.chests) addChest($"{def.id}-{r}-{c}", x, z, 40 + floor * 25, 1, def.id);
            if (old != null) old.group.visible = false;
            enterDungeon(new Entrance { d = d, x = depthsEnt.x, z = depthsEnt.z, face = depthsEnt.face });
            if (old != null && (old.def.depth ?? 0) != 0) Engine.setTimeout(() => disposeDepths(old), 600);
            if (floor > depthBest) depthBest = floor;
        }

        // The cracked boulder that hides the vault
        public static Entrance vaultEnt;
        public static XZ boulderPos;
        public static THREE.Group boulder;
        public static double boulderHits = 0;

        // The Warden Seal on the mountain pass
        public static XZ GATE;
        public static SealGateParts gate;
        public static double gateAnim = -1;

        // Lore stones
        public static readonly List<(double x, double z, string text)> LORE = new List<(double x, double z, string text)>
        {
            (24, 96, "Long ago, the people of Embervale lit every lantern from a single flame: the Ember Heart."),
            (-52, 72, "To keep the Heart safe from thieves, it was sealed inside a guardian of living stone."),
            (74, 38, "The guardian was called the Warden. For a hundred years it slept beneath the pass."),
            (-88, 8, "Two shards of the Heart were hidden underground, one in a crypt and one in a mine."),
            (18, -34, "Only one who carries both shards may open the Warden Seal."),
            (82, -60, "A third vault was built in secret. Its door is a stone that only fire can crack."),
        };
        /// <summary>One placed lore stone (TS `{ x, z, text, rune, i }`).</summary>
        public class LoreStone { public double x, z; public string text; public THREE.Mesh rune; public int i; }
        public static List<LoreStone> loreStones;

        // The fairy fountain
        public static XZ FOUNTAIN;
        public static THREE.Group fountainG;

        public static double SECRET_TOTAL;
        public static double secretCount() => flags.Where((f) => f.StartsWith("secret:")).Count();
        public static void secretFound(string id)
        {
            if (flags.Contains($"secret:{id}")) return;
            flags.Add($"secret:{id}");
            toast($"Secret found!  {JS.str(secretCount())} / {JS.str(SECRET_TOTAL)}", "secret");
            sfx.quest();
            save();
        }

        /** Extra outdoor obstacles: the seal gate, the boulder and cave rocks. */
        public static void outdoorCollide(IXZ p, double r)
        {
            if (!flags.Contains("gate")) pushBox(p, r, GATE.x - 12, GATE.x + 12, GATE.z - 1.3, GATE.z + 1.3);
            void circle(double x, double z, double cr)
            {
                double dx = p.x - x, dz = p.z - z, d = Math.hypot(dx, dz);
                if (d < cr + r && d > 0.001) { p.x = x + (dx / d) * (cr + r); p.z = z + (dz / d) * (cr + r); }
            }
            if (!flags.Contains("secret:boulder")) circle(boulderPos.x, boulderPos.z, 2.3);
            foreach (var e in entrances) circle(e.x, e.z, 2);
            circle(FOUNTAIN.x, FOUNTAIN.z, 2.7);
            foreach (var l in loreStones) circle(l.x, l.z, 0.7);
        }

        /** A sword swing or fireball landed at (x, z): break cracked walls and boulders. */
        public static bool hitSecrets(double x, double z, double rad, bool fire)
        {
            if (dungeon != null)
            {
                foreach (var cr in dungeon.cracks)
                {
                    var key = $"{cr.r},{cr.c}";
                    if (dungeon.open.Contains(key)) continue;
                    var (cx, cz) = dungeon.toW(cr.c, cr.r);
                    if (Math.abs(x - cx) < TILE / 2 + rad && Math.abs(z - cz) < TILE / 2 + rad)
                    {
                        dungeon.open.Add(key);
                        cr.mesh.visible = false;
                        dust.burst(cx, 2, cz, dungeon.def.wall, 40, 7, 0.35, 1.1);
                        sparks.burst(cx, 2, cz, "#ffffff", 16, 6, 0.08, 0.4);
                        sfx.boom();
                        shake = 0.6;
                        secretFound($"crack:{dungeon.def.id}:{key}");
                        return true;
                    }
                }
                return false;
            }
            if (!flags.Contains("secret:boulder") && Math.hypot(x - boulderPos.x, z - boulderPos.z) < 2.6 + rad)
            {
                boulderHits += fire ? 3 : 1;
                dust.burst(boulderPos.x, 1.6, boulderPos.z, "#8a8178", 12, 5, 0.25, 0.8);
                shake = Math.max(shake, 0.25);
                if (boulderHits >= 3)
                {
                    boulder.visible = false;
                    dust.burst(boulderPos.x, 1.6, boulderPos.z, "#8a8178", 60, 9, 0.4, 1.2);
                    sfx.boom();
                    shake = 0.8;
                    secretFound("boulder");
                    toast("A hidden cave!", "big");
                }
                else floatText("*crack*", boulderPos.x, 3.5, boulderPos.z, "info");
                return true;
            }
            return false;
        }

        public static void enterDungeon(Entrance e)
        {
            transition(() =>
            {
                returnPos = new XZFace { x = front(e, 4).Item1, z = front(e, 4).Item2, face = e.face };
                dungeon = e.d;
                level = e.d.level;
                outdoor.visible = false;
                e.d.group.visible = true;
                clearEnemies();
                foreach (var (x, z) in e.d.spawns)
                {
                    var types = e.d.def.types;
                    spawnAt(TYPES[types[(int)Math.floor(Math.random() * types.Count)]], x, z, new Zone { x = x, z = z, r = 5, types = new List<string>(), max = 0, timer = 0 });
                }
                var id = e.d.def.id;
                if (!flags.Contains($"boss:{id}")) spawnAt(TYPES[e.d.def.mini], e.d.boss.x, e.d.boss.z, new Zone { x = e.d.boss.x, z = e.d.boss.z, r = 6, types = new List<string>(), max = 0, timer = 0 }, id);
                else showReward(e.d);
                var (sx, sz) = e.d.exits[0];
                P.x = sx; P.z = sz - 0.5; P.face = Math.PI;
                P.state = "idle"; P.kbx = P.kbz = 0;
                camYaw = 0;
                camPos.set(P.x, 10, P.z + 8);
                toast($"Entering|{e.d.def.name}", "level");
                updateQuestUI();
            });
        }
        // Switch the world back to the outdoors (used when walking out and when respawning).
        public static void leaveDungeonWorld()
        {
            if (dungeon == null) return;
            dungeon.group.visible = false;
            if ((dungeon.def.depth ?? 0) != 0) { var d = dungeon; Engine.setTimeout(() => disposeDepths(d), 600); depthsRun.seed = JS.dateNow(); }
            dungeon = null;
            level = outdoorLevel;
            outdoor.visible = true;
            clearEnemies();
            bossBar.hidden = true;
            foreach (var z in zones) for (int i = 0; i < z.max; i++) spawn(z);
            updateQuestUI();
        }
        public static void exitDungeon()
        {
            if (dungeon == null) return;
            transition(() =>
            {
                leaveDungeonWorld();
                P.x = returnPos.x; P.z = returnPos.z; P.face = returnPos.face;
                P.state = "idle"; P.kbx = P.kbz = 0;
                camYaw = P.face + Math.PI;
                camPos.set(P.x, P.y + 10, P.z);
                save();
            });
        }
        public static XZFace returnPos;
        public static void clearEnemies()
        {
            foreach (var e in enemies) { scene.remove(e.m.root); e.bar.remove(); }
            enemies.Clear();
            clearDrops();
            clearClick();
        }
        public static HTMLElement fadeEl;
        public static void transition(Action fn)
        {
            mode = "fade";
            fadeEl.classList.add("on");
            Engine.setTimeout(() => { fn(); mode = "play"; fadeEl.classList.remove("on"); }, 420);
        }

        public static void showReward(Dungeon d)
        {
            var taken = flags.Contains($"reward:{d.def.id}");
            d.reward.shard.visible = !taken;
            d.reward.beam.visible = true;
        }
        public static void miniBossDefeated(string id)
        {
            flags.Add($"boss:{id}");
            var d = dungeons.Find((x) => x.def.id == id) ?? (dungeon?.def.id == id ? dungeon : null);
            if (d == null) return;
            showReward(d);
            updateQuestUI();
            Engine.setTimeout(() => toast(d.def.reward == "stairs" ? "The way down opens!" : d.def.reward == "shard" ? "The Ember Shard is revealed!" : "A legendary blade is revealed!", "quest"), 900);
            save();
        }
        public static void takeReward(Dungeon d)
        {
            if (flags.Contains($"reward:{d.def.id}")) return;
            flags.Add($"reward:{d.def.id}");
            d.reward.shard.visible = false;
            sfx.level();
            sparks.burst(d.reward.x, 2.2, d.reward.z, d.def.reward == "shard" ? "#ff8c1a" : "#7fd3ff", 60, 7, 0.14, 1.2);
            if (d.def.reward == "stairs")
            {
                var next = (d.def.depth ?? 1) + 1;
                toast($"Floor {JS.str(next - 1)} cleared|Going deeper…", "level");
                Engine.setTimeout(() => enterDepths(next), 700);
                return;
            }
            if (d.def.reward == "shard")
            {
                shards++;
                toast($"Ember Shard  {JS.str(shards)} / 2", "big");
                if (stage == 4 && shards >= 2) setStage(5); else updateQuestUI();
            }
            else
            {
                if (P.sword < 3) { P.sword = 3; setSwordGlow(); }
                toast("You found the Starfall Edge!", "big");
            }
            save();
        }

        public static void updateDungeon(double dt)
        {
            var d = dungeon;
            var (pc, pr) = d.cell(P.x, P.z);
            for (int dr = -2; dr <= 2; dr++) for (int dc = -2; dc <= 2; dc++) d.seen.Add($"{pr + dr},{pc + dc}");
            foreach (var door in d.doors) if (d.open.Contains($"{door.r},{door.c}")) door.mesh.position.y += (-3.4 - door.mesh.position.y) * Math.min(1, dt * 3);
            foreach (var s in d.spikes)
            {
                var k = (time + s.phase) % 2.6;
                var up = k < 0.9;
                s.group.position.y += ((up ? 0 : -0.95) - s.group.position.y) * Math.min(1, dt * (up ? 25 : 6));
                if (up && s.group.position.y > -0.3 && Math.abs(P.x - s.x) < 1.9 && Math.abs(P.z - s.z) < 1.9) hurtPlayer(14, s.x, s.z, 3);
            }
            foreach (var k in d.keys)
            {
                if (!k.mesh.visible) continue;
                k.mesh.rotation.y += dt * 2;
                k.mesh.position.y = 1.2 + Math.sin(time * 3) * 0.15;
                var (kx, kz) = d.toW(k.c, k.r);
                if (Math.hypot(P.x - kx, P.z - kz) < 1.5)
                {
                    k.mesh.visible = false;
                    P.keys++;
                    flags.Add($"key:{d.def.id}:{k.r},{k.c}");
                    toast("Found a key!");
                    sfx.coin();
                    sparks.burst(kx, 1.2, kz, "#ffd23f", 24, 4, 0.1, 0.7);
                    save();
                }
            }
            var rw = d.reward;
            if (rw.shard.visible)
            {
                rw.shard.rotation.y += dt * 1.5;
                rw.shard.position.y = 2.3 + Math.sin(time * 2) * 0.2;
                if (Math.hypot(P.x - rw.x, P.z - rw.z) < 2) takeReward(d);
            }
        }

        public static void updatePlaces(double dt)
        {
            if (gateAnim >= 0 && gateAnim < 1)
            {
                gateAnim = Math.min(1, gateAnim + dt / 3);
                var k = ease(gateAnim);
                for (int i = 0; i < gate.doors.Count; i++) { var door = gate.doors[i]; double s = i != 0 ? 1 : -1; door.position.x = s * (4.6 + k * 8); door.position.y = -k * 1.5; }
                shake = Math.max(shake, 0.15);
                if (Math.random() < 0.5) dust.burst(GATE.x + rand(-8, 8), groundY(GATE.x, GATE.z) + 0.5, GATE.z, "#8a8178", 2, 3, 0.3, 0.9);
            }
            for (int i = 0; i < gate.sockets.Count; i++)
            {
                var s = gate.sockets[i];
                var m = (THREE.MeshStandardMaterial)s.material;
                m.emissive.set(shards > i ? "#ff7a1a" : "#000000");
                m.emissiveIntensity = 2 + Math.sin(time * 3) * 0.5;
                s.rotation.y += dt;
            }
            foreach (var l in loreStones) l.rune.scale.setScalar(1 + Math.sin(time * 2 + l.i) * 0.05);
            if (Math.hypot(P.x - FOUNTAIN.x, P.z - FOUNTAIN.z) < 40 && Math.random() < 0.3)
            {
                sparks.burst(FOUNTAIN.x + rand(-2.5, 2.5), World.groundY(FOUNTAIN.x, FOUNTAIN.z) + rand(0.5, 3), FOUNTAIN.z + rand(-2.5, 2.5), "#ff9ce6", 1, 0.5, 0.07, 1.6, 0, 0.4);
            }
        }

        public static void openGate()
        {
            flags.Add("gate");
            gateAnim = 0;
            sfx.roar();
            toast("The Warden Seal is broken!", "big");
            if (stage < 6) setStage(6);
            save();
        }

        /** Restore dungeon doors, walls, keys and the world from saved flags. */
        public static void applyFlags()
        {
            foreach (var d in dungeons)
            {
                var id = d.def.id;
                foreach (var door in d.doors) if (flags.Contains($"door:{id}:{door.r},{door.c}")) { d.open.Add($"{door.r},{door.c}"); door.mesh.position.y = -3.4; }
                foreach (var cr in d.cracks) if (flags.Contains($"secret:crack:{id}:{cr.r},{cr.c}")) { d.open.Add($"{cr.r},{cr.c}"); cr.mesh.visible = false; }
                foreach (var k in d.keys) if (flags.Contains($"key:{id}:{k.r},{k.c}")) k.mesh.visible = false;
            }
            if (flags.Contains("secret:boulder")) boulder.visible = false;
            if (flags.Contains("gate")) { gateAnim = 0.999; }
        }
    }
}
