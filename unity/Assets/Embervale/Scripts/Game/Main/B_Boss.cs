// Port of main.ts lines 949-1268 (Boss: the Stone Warden) and init_B() (the top-level statements of lines 949-1858).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.World;
using static Embervale.Models;
using static Embervale.Fx;
using static Embervale.Loot;
using static Embervale.KnightModule;
using static Embervale.Aimodels;
using static Embervale.Castlook;
using static Embervale.Anime;

namespace Embervale
{
    public static partial class Game
    {
        // Top-level statements of main.ts lines 949-1858, in TS order (fields whose initializers call functions,
        // touch the scene / DOM or read other Game fields are assigned here).
        public static async Task init_B()
        {
            // ---- Boss: the Stone Warden ----
            B = new WardenState
            {
                m = warden(), x = ARENA.x, z = ARENA.z - 3, y = 0.4, face = 0, hp = 1800, max = 1800,
                state = "sleep", t = 0, cd = 2, phase = 1, flash = 0, tx = 0, tz = 0, hit = false,
                thrown = 0, cx = 0, cz = 0, waveR = 0, waveHit = false, beaten = false, anim = 0,
            };
            scene.add(B.m.root);
            RED = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = "#ff3020", transparent = true, opacity = 0.35, depthWrite = false });
            RED_EDGE = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = "#ff5a3a", transparent = true, opacity = 0.9, depthWrite = false, side = THREE.DoubleSide });
            slamMark = telegraph();
            rockMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#7a7a84", flatShading = true });
            waveMesh = new THREE.Mesh(
                new THREE.RingGeometry(0.85, 1, 64).rotateX(-Math.PI / 2),
                new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = "#ffb347", transparent = true, opacity = 0.9, side = THREE.DoubleSide, blending = THREE.AdditiveBlending, depthWrite = false })
            );
            waveMesh.visible = false;
            scene.add(waveMesh);

            bossBar = byId("bossbar");
            bossName = bossBar.querySelector(".name") as HTMLElement;
            bossFill = bossBar.querySelector("i") as HTMLElement;

            // ---- Player actions ----
            fireMat = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color("#ffb347").multiplyScalar(3), toneMapped = false });
            arrowMat = new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#6b4a2b", flatShading = true });
            boltMat = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color("#ff8a2a").multiplyScalar(2.5), toneMapped = false });

            // ---- NPCs ----
            elder = knightModel("elder", 0.92, "elder");
            addNPC("elder", "Elder Maren", elder, -3.2, 74.5, Math.PI * 0.75, () =>
            {
                var E = "Elder Maren";
                if (stage == 0) return new Dialog
                {
                    name = E, lines = new List<string> {
                        "Ah, a knight! The stars said you would come.",
                        "Long ago, our ancestors sealed the Stone Warden beneath Warden Pass, in the northern mountains.",
                        "Last night the mountain shook. The seal is breaking, and monsters are pouring into our fields.",
                        "Before anything else, you must grow stronger. Clear out the monsters in the fields beyond the village.",
                        "Tip: hit fast with your sword, and roll through attacks when monsters flash red!",
                    }, onEnd = () => setStage(1),
                };
                if (stage == 1) return new Dialog { name = E, lines = new List<string> { $"You have defeated {JS.str(kills - killsAtStage)} of 6 monsters. The fields are south-west and south-east, before the bridge." } };
                if (stage == 2) return new Dialog
                {
                    name = E, lines = new List<string> {
                        "You fought bravely! Take this. It is all the village could spare.",
                        "You received 60 gold and 2 potions!",
                        "Now listen. The Warden Seal on the pass can only be opened with two Ember Shards.",
                        "One lies in the Mossy Crypt in the western woods. The other is deep in the Ember Mines to the east.",
                        "Both are guarded. Visit Bram the blacksmith first, and get yourself a real blade.",
                    }, onEnd = () => { P.gold += 60; P.potions += 2; sfx.coin(); setStage(3); },
                };
                if (stage <= 4) return new Dialog { name = E, lines = new List<string> { $"Ember Shards found: {JS.str(shards)} of 2.", "The Mossy Crypt is west, past the slime fields. The Ember Mines are east, beyond the goblin camps.", "Dungeons hide many secrets. If a wall looks cracked... hit it." } };
                if (stage < 7) return new Dialog { name = E, lines = new List<string> { "The shards will open the Seal. The Warden waits beyond it.", "When it slams the ground, leave the red circle! When it glows, roll!" } };
                return new Dialog { name = E, lines = new List<string> { "The Warden sleeps once more. The whole valley sings your name, hero!", $"They say there are still secrets out there. You have found {JS.str(secretCount())} of {JS.str(SECRET_TOTAL)}." } };
            });
            addNPC("healer", "Healer Lysa", knightModel("healer", 0.88, "healer"), 9.5, 70.5, Math.PI, () => new Dialog
            {
                name = "Healer Lysa", lines = new List<string> { "Hold still... let the light mend you.", "Your HP and MP are fully restored!" },
                onEnd = () => { P.hp = P.maxHp; P.mp = P.maxMp; sfx.heal(); sparks.burst(P.x, P.y + 1, P.z, "#5dff8a", 30, 3, 0.1, 1, -1, 3); },
            });
            addNPC("shop", "Pip the Merchant", knightModel("merchant", 0.88, "merchant"), -6.5, 83.5, Math.PI, () => null);
            npcById("shop").shop = "pip";
            addNPC("smith", "Bram the Blacksmith", knightModel("smith", 1.0, "smith"), 4.8, 81.6, Math.PI * 0.8, () => null);
            npcById("smith").shop = "bram";
            addNPC("guard", "Guard Tomas", knightModel("guard", 0.92, "guard"), 4.6, 32, Math.PI, () => new Dialog
            {
                name = "Guard Tomas", lines = P.lvl < 4
                    ? new List<string> { "Across this bridge the goblins get nasty.", $"You're level {JS.str(P.lvl)}. I'd train to at least level 4 before heading into the mines." }
                    : new List<string> { "You look ready for anything.", "The crypt is in the western woods, the mines are in the eastern hills. Bring torches. Well, you have a lantern. Good." },
            });
            addNPC("kid", "Wren", knightModel("kid", 0.6, "kid"), 3, 76, 0, () => new Dialog
            {
                name = "Wren", lines = new List<List<string>> {
                    new List<string> { "There is a giant cracked boulder in the north-west woods, near the mountains.", "Grandpa says fire makes rocks go BOOM." },
                    new List<string> { "Have you seen the glowing stones? They tell old stories if you read them.", "I found one by the south road!" },
                    new List<string> { "My sister swears there is a fairy fountain in the far south-east corner.", "Nobody believes her. I do!" },
                    new List<string> { "Rolling makes you invincible for a moment. Roll over spike traps!", "Hold Shift to sprint. Grown-ups are so slow." },
                }[(int)Math.floor(Math.random() * 4)],
            }, true);

            // Anime-style villagers (made by the Brain crew)
            kaito = animeVillager("Kaito", new Look
            {
                hair = "spiky", outfit = "coat", extra = "none", accent = 0xff3a4a, hairColor = 0x9ba4c4,
                colors = new LookColors { cloth = 0x1c2233, cloth2 = 0x2a3350 },
            }, 1.25, (c) => backSword(c, 0xff3a4a));
            addNPC("kaito", "Kaito the Wanderer", kaito, -4.2, 89, Math.PI, () =>
            {
                var K = "Kaito the Wanderer";
                if (!flags.Contains("kaitoGift")) return new Dialog
                {
                    name = K, lines = new List<string> {
                        "You carry yourself like a fighter. Good.",
                        "In my homeland we say a blade shows its owner's heart. Yours looks... borrowed.",
                        "Take this. It is light and curved, made for fast cuts. Strike first, strike often.",
                    }, onEnd = () =>
                    {
                        if (bag.Count >= BAG_MAX) { toast("Your bag is full. Come back for Kaito's gift."); return; }
                        var it = makeItem(itemLevel() + 1, new MakeItemOpts { slot = "weapon", minRarity = 2 });
                        for (int i = 0; i < 60 && !it.name.Contains("Sabre"); i++) it = makeItem(itemLevel() + 1, new MakeItemOpts { slot = "weapon", minRarity = 2 });
                        it.rarity = 2;
                        bag.Add(it);
                        flags.Add("kaitoGift");
                        sfx.level();
                        toast($"Kaito gave you {it.name}! Equip it in the menu.");
                        save();
                    },
                };
                return null;
            });
            npcById("kaito").shop = "kaito";
            addNPC("mira", "Mira the Star Mage", animeVillager("Mira", new Look
            {
                hair = "long", outfit = "jacket", extra = "none", accent = 0x6fd3ff, hairColor = 0x2b2f7a,
                colors = new LookColors { top = 0xeef2ff, cloth = 0x2b2f5a, cloth2 = 0x3a4080 },
            }, 1.2), 11, 77.5, Math.PI * 1.2, () => null);
            npcById("mira").shop = "mira";
            addNPC("juno", "Juno", animeVillager("Juno", new Look
            {
                hair = "buns", outfit = "vest", extra = "scarf", accent = 0xffb020, hairColor = 0xc9a27a,
                colors = new LookColors { top = 0xf2e6d0, cloth = 0x5a3a2a, cloth2 = 0x6b4a36 },
            }, 0.95), -1, 78, 0, () => new Dialog
            {
                name = "Juno", lines = new List<List<string>> {
                    new List<string> { "Kaito says he walked here from across the sea. On foot!", "I think he is lying. He is cool though." },
                    new List<string> { "Mira lets me look through her star glass sometimes.", "Last night I saw a shooting star land in the Depths!" },
                }[(int)Math.floor(Math.random() * 2)],
            }, true);

            // The villagers' anime models (made in Higgsfield) arrive in the background and take over from the stand-ins.
            AI_NPCS = new Dictionary<string, (string, double)>
            {
                // heights: grim look (adults near the hero's 2.45) : old look
                { "elder", ("elder", HERO_X ? 2.0 : 1.75) }, { "healer", ("lysa", HERO_X ? 2.2 : 1.85) }, { "shop", ("pip", HERO_X ? 2.05 : 1.8) }, { "smith", ("bram", HERO_X ? 2.5 : 2.15) }, { "guard", ("guard", HERO_X ? 2.4 : 2.0) },
                { "kid", ("wren", HERO_X ? 1.5 : 1.45) }, { "kaito", ("kaito", HERO_X ? 2.4 : 2.05) }, { "mira", ("mira", HERO_X ? 2.3 : 1.95) }, { "juno", ("juno", HERO_X ? 2.05 : 1.6) },
            };
            foreach (var kv in AI_NPCS)
            {
                var id = kv.Key; var (file, h) = kv.Value;
                // void loadAi(...).then((a) => {...}).catch(() => {})
                async Task then_()
                {
                    try
                    {
                        var a = await loadAi(file, new List<KnightAsset> { knightAsset }, new AiOpts { height = h, post = HERO_X ? (inner, _r) => grimCast(inner, file) : (Action<THREE.Object3D, THREE.Group>)null });
                        var n = npcs.Find((x) => x.id == id);
                        if (n == null) return;
                        var m = new Knight(a, new Dictionary<string, PaletteEntry>(), 1).asModel();
                        m.root.position.copy(n.m.root.position);
                        m.root.rotation.y = n.m.root.rotation.y;
                        m.root.visible = n.m.root.visible;
                        scene.remove(n.m.root);
                        scene.add(m.root);
                        n.m = m;
                        m.anim.play("Idle");
                    }
                    catch { }
                }
                Engine.fire(then_());
            }

            // ---- Chests ----
            addChest("c1", -48, 36, 0, 2);
            addChest("c2", 46, 58, 40, 1);
            addChest("c3", 42, -8, 80, 0);
            addChest("c4", -40, -30, 30, 2);
            addChest("c5", 0, -100, 150, 3);
            await Task.CompletedTask;
        }

        // =====================================================================
        // Boss: the Stone Warden
        // =====================================================================
        // type BState = 'sleep' | 'wake' | 'idle' | 'slam' | 'throw' | 'charge' | 'wave' | 'recover' | 'enrage' | 'dead';  (a plain string)
        public class WardenState
        {
            public Model m;
            public double x, z, y, face, hp, max;
            public string state;
            public double t, cd, phase, flash, tx, tz;
            public bool hit;
            public double thrown, cx, cz, waveR;
            public bool waveHit, beaten;
            public double anim;
        }
        public static WardenState B;
        public static THREE.MeshBasicMaterial RED;
        public static THREE.MeshBasicMaterial RED_EDGE;
        /// <summary>TS `ReturnType<typeof telegraph>`.</summary>
        public class Telegraph { public THREE.Group g; public THREE.Mesh fill; }
        public static Telegraph telegraph()
        {
            var g = new THREE.Group();
            var fill = new THREE.Mesh(new THREE.CircleGeometry(1, 32).rotateX(-Math.PI / 2), RED);
            var edge = new THREE.Mesh(new THREE.RingGeometry(0.94, 1, 40).rotateX(-Math.PI / 2), RED_EDGE);
            g.add(fill, edge);
            g.visible = false;
            scene.add(g);
            return new Telegraph { g = g, fill = fill };
        }
        public static Telegraph slamMark;
        public const double SLAM_R = 3.2; // Malgrath's slam circle
        public class Rock { public THREE.Mesh mesh; public Telegraph mark; public double sx, sy, sz, tx, tz, t, dur; }
        public static List<Rock> rocks = new List<Rock>();
        public static THREE.MeshStandardMaterial rockMat;
        public static THREE.Mesh waveMesh;

        public static HTMLElement bossBar;
        public static HTMLElement bossName;
        public static HTMLElement bossFill;
        public static void bossStart()
        {
            B.state = "wake";
            B.t = 0;
            sfx.roar();
            shake = 0.8;
            bossBar.hidden = false;
            bossName.textContent = "The Stone Warden";
            toast("THE STONE WARDEN", "boss");
            if (stage < 6) setStage(6);
        }
        public static void bossReset()
        {
            B.state = "sleep";
            B.hp = B.max;
            B.phase = 1;
            B.x = ARENA.x; B.z = ARENA.z - 3;
            bossBar.hidden = true;
            slamMark.g.visible = false;
            waveMesh.visible = false;
            foreach (var r in rocks) { scene.remove(r.mesh); scene.remove(r.mark.g); }
            rocks.Clear();
            bossBar.classList.remove("enraged");
        }

        public static void damageBoss(double dmg, bool crit)
        {
            if (B.state == "sleep" || B.state == "dead" || B.state == "wake") return;
            B.hp -= dmg;
            B.flash = 0.12;
            floatText(JS.str(dmg), B.x + rand(-1, 1), B.y + 5, B.z, crit ? "crit" : "dmg");
            sparks.burst(P.x + Math.sin(P.face) * 1.6, P.y + 1.3, P.z + Math.cos(P.face) * 1.6, crit ? "#ffd23f" : "#ffffff", 12, 6, 0.08, 0.35);
            dust.burst(B.x, B.y + 3, B.z, "#8a8a94", 4, 4, 0.18, 0.7);
            if (B.hp <= 0)
            {
                B.hp = 0;
                B.state = "dead";
                B.t = 0;
                for (int i = 0; i < 5; i++) dropItem(makeItem(itemLevel() + 2, new MakeItemOpts { find = G.find + 50, minRarity = i < 2 ? 2 : 1, legendaryBonus = 10 }), B.x + rand(-3, 3), B.z + rand(-3, 3) + 3);
                sfx.roar();
                shake = 1;
                slamMark.g.visible = false;
                waveMesh.visible = false;
            }
            else if (B.phase == 2 && B.hp < B.max * 0.25)
            {
                B.phase = 3;
                B.state = "enrage";
                B.t = 0;
                slamMark.g.visible = false;
                sfx.roar();
                shake = 1;
                toast("The Warden calls its servants!", "boss");
                for (int i = 0; i < 3; i++)
                {
                    double a = ((double)i / 3) * Math.PI * 2;
                    double x = ARENA.x + Math.cos(a) * 9, z = ARENA.z + Math.sin(a) * 9;
                    spawnAt(TYPES["skeleton"], x, z, new Zone { x = x, z = z, r = 12, types = new List<string>(), max = 0, timer = 0 });
                    sparks.burst(x, 1, z, "#5ff3ff", 30, 5, 0.12, 0.8);
                }
            }
            else if (B.phase == 1 && B.hp < B.max * 0.5)
            {
                B.phase = 2;
                B.state = "enrage";
                B.t = 0;
                slamMark.g.visible = false;
                sfx.roar();
                shake = 0.7;
                toast("The Warden is ENRAGED!", "boss");
                bossBar.classList.add("enraged");
                foreach (var m in B.m.mats) if (m.userData.ContainsKey("baseIntensity") && (double)m.userData["baseIntensity"] > 1) { m.userData["baseEmissive"] = new THREE.Color("#ff1a00"); m.userData["baseIntensity"] = 4.0; }
            }
        }

        public static THREE.Vector3 bossHand(string side)
        {
            var v = new THREE.Vector3(0, -2.5, 0.1);
            B.m.parts[side].localToWorld(v);
            return v;
        }

        public static double dmgScale = 1;
        public static void updateBoss(double dt)
        {
            dmgScale = B.phase == 3 ? 1.35 : 1;
            updateBossInner(dt);
            dmgScale = 1;
        }
        public static void updateBossInner(double dt)
        {
            B.t += dt;
            B.flash = Math.max(0, B.flash - dt);
            double dx = P.x - B.x, dz = P.z - B.z, d = Math.hypot(dx, dz);
            var toP = Math.atan2(dx, dz);
            var p = B.m.parts;
            var fast = B.phase >= 2;
            var pd = Math.hypot(P.x - ARENA.x, P.z - ARENA.z);
            B.anim += dt;

            if (B.state != "sleep" && B.state != "dead" && (P.state == "dead" || pd > ARENA.r + 10)) bossReset();

            // Default pose
            double armX = 0, bodyY = 0, crouch = 0;
            switch (B.state)
            {
                case "sleep":
                    crouch = 1;
                    if (pd < ARENA.r - 3 && P.state != "dead" && mode == "play" && !B.beaten) bossStart();
                    break;
                case "wake":
                    crouch = 1 - ease(B.t / 1.6);
                    armX = -Math.sin(Math.min(1, B.t / 1.6) * Math.PI) * 2.4;
                    if (B.t > 2) { B.state = "idle"; B.t = 0; B.cd = 1; }
                    break;
                case "enrage":
                    armX = -2.6;
                    if (Math.random() < 0.5) sparks.burst(B.x, B.y + 3.2, B.z, "#ff4a1a", 3, 6, 0.12, 0.5);
                    if (B.t > 1.6) { B.state = "idle"; B.t = 0; B.cd = 0.5; }
                    break;
                case "idle":
                {
                    B.face = angLerp(B.face, toP, 1 - Math.exp(-dt * 3));
                    double want = 4.5;
                    if (d > want)
                    {
                        var sp = fast ? 2.6 : 1.7;
                        B.x += (dx / d) * sp * dt;
                        B.z += (dz / d) * sp * dt;
                    }
                    B.cd -= dt;
                    if (B.cd <= 0)
                    {
                        var near = d < 7;
                        var opts = near ? new List<string> { "slam", "slam", fast ? "wave" : "throw" } : new List<string> { "throw", fast ? "charge" : "slam", fast ? "wave" : "throw" };
                        B.state = opts[(int)Math.floor(Math.random() * opts.Count)];
                        B.t = 0; B.hit = false; B.thrown = 0;
                        if (B.state == "slam") { B.tx = P.x; B.tz = P.z; }
                        if (B.state == "charge") { B.cx = Math.sin(toP); B.cz = Math.cos(toP); }
                    }
                    break;
                }
                case "slam":
                {
                    var wind = fast ? 0.85 : 1.15;
                    B.face = angLerp(B.face, Math.atan2(B.tx - B.x, B.tz - B.z), 1 - Math.exp(-dt * 4));
                    slamMark.g.visible = B.t < wind;
                    slamMark.g.position.set(B.tx, groundY(B.tx, B.tz) + 0.05, B.tz);
                    slamMark.g.scale.setScalar(3.6);
                    slamMark.fill.scale.setScalar(Math.min(1, B.t / wind));
                    armX = B.t < wind ? -2.8 * ease(B.t / (wind * 0.6)) : -2.8 + ease((B.t - wind) / 0.12) * 3.2;
                    if (B.t >= wind && !B.hit)
                    {
                        B.hit = true;
                        sfx.boom();
                        shake = 0.6;
                        dust.ring(B.tx, groundY(B.tx, B.tz) + 0.2, B.tz, "#9a8f80", 30, 8, 0.3, 0.6);
                        dust.burst(B.tx, groundY(B.tx, B.tz) + 0.5, B.tz, "#8a8178", 20, 6, 0.25, 0.9);
                        sparks.burst(B.tx, groundY(B.tx, B.tz) + 0.3, B.tz, "#ffb347", 16, 8, 0.1, 0.4);
                        if (Math.hypot(P.x - B.tx, P.z - B.tz) < 3.6) hurtPlayer(fast ? 32 : 26, B.tx, B.tz);
                    }
                    if (B.t > wind + 0.9) { B.state = "idle"; B.t = 0; B.cd = fast ? 0.6 : 1.2; }
                    break;
                }
                case "throw":
                {
                    double n = fast ? 5 : 3;
                    B.face = angLerp(B.face, toP, 1 - Math.exp(-dt * 5));
                    var k = (B.t % 0.45) / 0.45;
                    armX = B.thrown < n ? -3 + ease(k) * 2.4 : 0;
                    if (B.thrown < n && B.t > 0.45 * (B.thrown + 1))
                    {
                        B.thrown++;
                        var from = bossHand(B.thrown % 2 != 0 ? "armR" : "armL");
                        double tx = P.x + P.kbx * 0 + rand(-1.6, 1.6), tz = P.z + rand(-1.6, 1.6);
                        var mark = telegraph();
                        mark.g.visible = true;
                        mark.g.scale.setScalar(1.8);
                        mark.g.position.set(tx, groundY(tx, tz) + 0.05, tz);
                        var mesh = new THREE.Mesh(new THREE.DodecahedronGeometry(0.6, 0), rockMat);
                        mesh.castShadow = true;
                        scene.add(mesh);
                        rocks.Add(new Rock { mesh = mesh, mark = mark, sx = from.x, sy = from.y, sz = from.z, tx = tx, tz = tz, t = 0, dur = 0.95 });
                        sfx.swing();
                    }
                    if (B.thrown >= n && B.t > 0.45 * (n + 1) + 0.6) { B.state = "idle"; B.t = 0; B.cd = fast ? 0.8 : 1.4; }
                    break;
                }
                case "charge":
                {
                    var wind = 0.8;
                    if (B.t < wind)
                    {
                        B.face = angLerp(B.face, toP, 1 - Math.exp(-dt * 6));
                        B.cx = Math.sin(B.face); B.cz = Math.cos(B.face);
                        armX = -1.2;
                        crouch = 0.3;
                    }
                    else
                    {
                        double nx = B.x + B.cx * 17 * dt, nz = B.z + B.cz * 17 * dt;
                        if (Math.hypot(nx - ARENA.x, nz - ARENA.z) < ARENA.r - 2.5 && B.t < wind + 1.3)
                        {
                            B.x = nx; B.z = nz;
                            if (Math.random() < 0.6) dust.burst(B.x, B.y + 0.3, B.z, "#9a8f80", 2, 2, 0.25, 0.6);
                            if (!B.hit && d < 2.8) { B.hit = true; hurtPlayer(28, B.x, B.z, 16); }
                        }
                        else
                        {
                            sfx.boom();
                            shake = 0.5;
                            B.state = "recover";
                            B.t = 0;
                        }
                        armX = 0.8;
                    }
                    break;
                }
                case "wave":
                {
                    var wind = 0.75;
                    if (B.t < wind)
                    {
                        bodyY = Math.sin((B.t / wind) * Math.PI) * 2.2;
                        armX = -2.6;
                    }
                    else
                    {
                        if (!waveMesh.visible && B.t < wind + 0.1)
                        {
                            sfx.boom();
                            shake = 0.7;
                            waveMesh.visible = true;
                            B.waveR = 1;
                            B.waveHit = false;
                            dust.ring(B.x, B.y + 0.3, B.z, "#9a8f80", 36, 10, 0.3, 0.7);
                        }
                        B.waveR += 12 * dt;
                        waveMesh.position.set(B.x, B.y + 0.15, B.z);
                        waveMesh.scale.setScalar(B.waveR);
                        ((THREE.MeshBasicMaterial)waveMesh.material).opacity = Math.max(0, 1 - B.waveR / 24);
                        if (!B.waveHit && Math.abs(d - B.waveR) < 0.9) { B.waveHit = true; hurtPlayer(22, B.x, B.z, 12); }
                        if (B.waveR > 24) { waveMesh.visible = false; B.state = "idle"; B.t = 0; B.cd = 1.1; }
                    }
                    break;
                }
                case "recover":
                    crouch = 0.4;
                    if (B.t > 1.4) { B.state = "idle"; B.t = 0; B.cd = 0.6; }
                    break;
                case "dead":
                    crouch = Math.min(1.4, B.t * 0.6);
                    B.m.root.rotation.z = Math.min(0.5, B.t * 0.25);
                    if (Math.random() < 0.7) dust.burst(B.x + rand(-2, 2), B.y + rand(1, 4), B.z + rand(-2, 2), "#8a8a94", 2, 3, 0.3, 1);
                    if (Math.random() < 0.3) sparks.burst(B.x, B.y + 3, B.z, "#ff8c1a", 4, 5, 0.12, 0.6);
                    if (B.t > 3 && !B.beaten)
                    {
                        B.beaten = true;
                        sparks.burst(B.x, B.y + 3, B.z, "#ffd23f", 80, 12, 0.15, 1.4);
                        sfx.boom();
                        scene.remove(B.m.root);
                        bossLight.intensity = 0;
                        bossBar.hidden = true;
                        P.gold += 300;
                        gainXp(500);
                        setStage(7);
                        victory();
                    }
                    break;
            }

            // Rocks in flight
            for (int i = rocks.Count - 1; i >= 0; i--)
            {
                var r = rocks[i];
                r.t += dt;
                var k = Math.min(1, r.t / r.dur);
                var gy = groundY(r.tx, r.tz);
                r.mesh.position.set(r.sx + (r.tx - r.sx) * k, r.sy + (gy - r.sy) * k + Math.sin(k * Math.PI) * 6, r.sz + (r.tz - r.sz) * k);
                r.mesh.rotation.x += dt * 8; r.mesh.rotation.z += dt * 6;
                r.mark.fill.scale.setScalar(k);
                if (k >= 1)
                {
                    dust.burst(r.tx, gy + 0.3, r.tz, "#8a8178", 14, 5, 0.22, 0.7);
                    sparks.burst(r.tx, gy + 0.3, r.tz, "#ffb347", 6, 5, 0.08, 0.3);
                    sfx.hit();
                    shake = Math.max(shake, 0.25);
                    if (Math.hypot(P.x - r.tx, P.z - r.tz) < 1.9) hurtPlayer(18, r.tx, r.tz);
                    scene.remove(r.mesh);
                    scene.remove(r.mark.g);
                    rocks.RemoveAt(i);
                }
            }

            // Keep the player out of the boss
            if (B.state != "dead" && d < 2.6 && d > 0.001) { P.x = B.x + (dx / d) * 2.6; P.z = B.z + (dz / d) * 2.6; }

            // Pose and lights
            if (B.beaten) return;
            B.y = groundY(B.x, B.z);
            var root = B.m.root;
            root.position.set(B.x, B.y + bodyY - crouch * 1.3, B.z);
            root.rotation.y = B.face;
            var breathe = Math.sin(B.anim * 2) * 0.05;
            p["armL"].rotation.x = armX + breathe;
            p["armR"].rotation.x = armX - breathe;
            p["head"].rotation.x = crouch * 0.6;
            p["body"].rotation.x = crouch * 0.35;
            var walking = B.state == "idle" && d > 4.5;
            p["legL"].rotation.x = walking ? Math.sin(B.anim * 4) * 0.35 : 0;
            p["legR"].rotation.x = walking ? -Math.sin(B.anim * 4) * 0.35 : 0;
            if (B.flash > 0) tint(B.m, "#ffffff", 1.5);
            else if (B.state == "sleep")
            {
                tint(B.m, "#000", 0);
                foreach (var m in B.m.mats) { if (m.userData.ContainsKey("baseIntensity") && (double)m.userData["baseIntensity"] > 1) m.emissiveIntensity = 0.3 + Math.sin(B.anim) * 0.2; }
            }
            else if (B.state == "charge" && B.t < 0.8) tint(B.m, "#ff2020", 0.5 + Math.sin(B.t * 30) * 0.3);
            else tint(B.m, "#000", 0);
            bossLight.position.set(B.x, B.y + 3.5, B.z + 1.5);
            bossLight.intensity = B.state == "sleep" ? 2 : B.phase == 2 ? 40 : 20;
            if (B.state != "sleep") bossFill.style.width = $"{JS.str((B.hp / B.max) * 100)}%";
        }
    }
}
