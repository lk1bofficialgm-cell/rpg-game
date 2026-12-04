// Port of src/main.ts, lines 1–425 (part A, first half): imports, helpers, renderer / scene / lights / post-processing,
// graphics quality, sky dome, world build, hero loading and armour tiers, AI mobs, dressWorld, level plumbing,
// the player object P, gear, skills, hero tier switching, sword glow, UI helpers (floatText, toast, project, hurtFlash).
// The rest of part A (enemies, loot on the ground, gainXp, updateEnemy) is in A_Enemies.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.Icons;
using static Embervale.World;
using static Embervale.Places;
using static Embervale.Models;
using static Embervale.Malgrath;
using static Embervale.Cdmobs;
using static Embervale.Aimodels;
using static Embervale.KnightModule;
using static Embervale.Swords;
using static Embervale.Herohands;
using static Embervale.Gear;
using static Embervale.Herotiers;
using static Embervale.Castlook;
using static Embervale.Anime;
using static Embervale.Online;
using static Embervale.Fx;
using static Embervale.Loot;

namespace Embervale
{
    public static partial class Game
    {
        // PORT: `import './style.css'` and the module imports are the `using static` lines above.
        // installIconVars(); hydrateIcons();  → first statements of init_A().

        // PORT: `$` is not a C# name: every part writes byId( where the TS wrote $(.
        public static HTMLElement byId(string id) => document.getElementById(id);
        public static double rand(double a, double b) => a + Math.random() * (b - a);
        public static double clamp(double v, double a, double b) => Math.max(a, Math.min(b, v));
        public static double angLerp(double a, double b, double t)
        {
            double d = ((b - a + Math.PI) % (Math.PI * 2)) - Math.PI;
            if (d < -Math.PI) d += Math.PI * 2;
            return a + d * t;
        }
        public static double ease(double k) => 1 - Math.pow(1 - clamp(k, 0, 1), 3);

        // =====================================================================
        // Renderer, scene, lights
        // =====================================================================
        // PORT: in the Dom layer a <canvas> tag is an HTMLElement (its pixels are `.canvas`); the game canvas is only used as an element
        // (events, getBoundingClientRect, style.cursor), so `canvas` is typed HTMLElement.
        public static HTMLElement canvas;
        public static bool mobile;
        // Engine Lab: ?gpu=webgpu runs the next-gen WebGPU engine; otherwise (or if unsupported) the classic WebGL one
        // PORT: WebGPU is not ported: the renderer is always the WebGL one and `engine` is always "webgl".
        public static THREE.WebGLRenderer renderer;
        public static string engine = "webgl";

        public static THREE.Scene scene;
        public static THREE.PerspectiveCamera camera;

        // Post-processing: bloom for glowing things, then a soft cinematic grade
        // (WebGPU skips these for now: its glow and color grade come in a later Engine Lab step)
        // PORT: composer / RenderPass / UnrealBloomPass / OutputPass / the `grade` ShaderPass are PostSettings
        // (Three/Unity/EmbervalePost.cs, Resources/Shaders/Post.shader holds the grade GLSL rewritten for Unity):
        //   bloom = UnrealBloomPass(res, strength 0.55, radius 0.5, threshold 1.15) → PostSettings.bloomStrength / bloomThreshold
        //   grade uniforms uVig 0.42, uSat 1.04, uRust 0 → PostSettings.vignette / saturation / rust (uRes is the screen size there).

        // Film mode only: a camera lens that keeps the subject sharp and softly blurs what is nearer or further away.
        // PORT: no lens blur (BokehPass has no Unity version): `lens` is dropped and cineLens does nothing.
        public static void cineLens(double focus, double aperture)
        {
        }

        // Gradient sky with a sun
        public static THREE.ShaderMaterial skyMat;
        public static THREE.Mesh skyDome;

        public static void resize()
        {
            renderer.setSize(window.innerWidth, window.innerHeight, false);
            // PORT: composer.setSize, grade uRes and bloom.resolution follow the screen size inside EmbervalePost.
            camera.aspect = window.innerWidth / window.innerHeight;
            camera.fov = camera.aspect < 0.8 ? 70 : 55;
            camera.updateProjectionMatrix();
        }

        // ---------- Graphics quality: Auto lowers it when the frame rate drops ----------
        // 3 high · 2 medium · 1 low · 0 lowest
        public const string GFX_KEY = "embervale-gfx";
        /// <summary>'auto' | '3' | '2' | '1' | '0'</summary>
        public static string gfxPick = "auto";
        public static double gfx;
        public static void applyGfx()
        {
            var dpr = new double[] { 0.75, 1, 1.5, 2 }[(int)gfx];
            renderer.setPixelRatio(Math.min(window.devicePixelRatio, dpr));
            PostSettings.bloom = gfx >= 2;
            renderer.shadowMap.enabled = gfx >= 1;
            renderer.shadowMap.type = gfx >= 3 ? THREE.PCFSoftShadowMap : THREE.PCFShadowMap;
            double ms = gfx >= 3 ? 2048 : 1024;
            if (sun.shadow.mapSize.x != ms) { sun.shadow.mapSize.set(ms, ms); sun.shadow.map?.dispose(); sun.shadow.map = null; }
            // PORT: `want` (MSAA samples of the composer's render targets: gfx >= 3 && !mobile ? 4 : 0) has nothing to set:
            // there is no composer; anti-aliasing is Unity's.
            scene.traverse((o) => { var m = o.material; if (m != null) m.needsUpdate = true; });
            resize();
        }
        public class FpsWin { public double t, n, slow; }
        public static FpsWin fpsWin = new FpsWin { t = 0, n = 0, slow = 0 };
        /** Called every frame while playing: drop a quality level after ~4 slow seconds. */
        public static void autoGfx(double realDt)
        {
            if (gfxPick != "auto" || gfx == 0) return;
            fpsWin.t += realDt; fpsWin.n++;
            if (fpsWin.t < 2) return;
            var fps = fpsWin.n / fpsWin.t;
            fpsWin.t = 0; fpsWin.n = 0;
            fpsWin.slow = fps < 42 ? fpsWin.slow + 1 : 0;
            if (fpsWin.slow >= 2) { gfx--; fpsWin.slow = 0; applyGfx(); }
        }

        public static THREE.HemisphereLight hemi;
        public static THREE.DirectionalLight sun;
        public static THREE.PointLight villageLight;
        public static THREE.PointLight bossLight;
        public static THREE.PointLight fireLight;

        public static THREE.Group outdoor;
        // open clearings where the monster fields are (matches `zones` below)
        public static World_ world;

        // Load the Royal Knight (the player, and the base for other knights)
        public static KnightAsset knightAsset;
        // The training-armor knight carries the full move set (roll, charge, combo): the AI-made characters borrow its animations.
        public static KnightAsset trainAsset;

        // Armor tiers: the hero's look follows the armor you wear.
        //   no armor / Common → Rust-Clad Scavenger · Magic → Iron-Bound · Rare → Oathkeeper · Legendary → Ember-Forged
        //   (the names below are the earlier knight's, kept for ?look=old; the rust look takes its names from HERO_TIERS)
        public class TierDef { public string file, name, note; }
        public static List<TierDef> TIERS = new List<TierDef>
        {
            new TierDef { file = "knight-training", name = "Training Knight", note = "Find better armor to rise in rank" },
            new TierDef { file = "knight-tier1", name = "Steel Knight", note = "Magic armor · Sword · Shield" },
            new TierDef { file = "knight-tier2", name = "Royal Knight", note = "Rare armor · Sword · Shield · Ember magic" },
            new TierDef { file = "knight-tier3", name = "Obsidian Knight", note = "Legendary armor · The valley fears you" },
        };
        // The rust-knight hero and the grim low-render look are the game's look now. ?look=old brings the earlier one back.
        public static bool HERO_X;
        // test flag for now: ?class=mage plays as the ash mage (same man, other path). A proper class choice comes next.
        public static bool HERO_MAGE;
        public static Dictionary<double, Task<KnightAsset>> tierAssets = new Dictionary<double, Task<KnightAsset>>();
        public static Task<KnightAsset> tierAsset(double t)
        {
            // the anime hero (made in Higgsfield) for this armor tier; the old knight is the backup if a file is missing
            if (!tierAssets.ContainsKey(t))
            {
                async Task<KnightAsset> load()
                {
                    try
                    {
                        return await loadAi(HERO_MAGE ? "herom" : HERO_X ? "herox" : $"hero{JS.str(t)}", new List<KnightAsset> { trainAsset },
                            HERO_MAGE ? new AiOpts { height = 2.45, lift = 0.5, key = $"herom-t{JS.str(t)}" }
                            : HERO_X ? new AiOpts { height = 2.45, lift = 0.5, key = $"herox-t{JS.str(t)}", post = (inner, _) => { closeFists(inner); paintTier(inner, t); } }
                            : new AiOpts { height = 2.1 });
                    }
                    catch
                    {
                        return await (t > 0 ? tierAsset(t - 1) : loadKnight((_) => { }, TIERS[(int)t].file));
                    }
                }
                tierAssets[t] = load();
            }
            return tierAssets[t];
        }
        /** The tier your saved armor gives (read straight from storage, before the rest of the save loads). */
        public static double savedTier()
        {
            try
            {
                var s = JSON.parse(localStorage.getItem("embervale-save-v1") ?? "null");
                var armor = s["gear"].isArray ? s["gear"].items.FirstOrDefault((i) => i["slot"].str == "armor") : null;
                return armor != null && armor["rarity"].isNumber ? clamp(armor["rarity"].num, 0, 3) : 0;
            }
            catch { return 0; }
        }
        public static double heroTier;
        public static KnightAsset heroStartAsset;
        public static Model knightModel(string palette, double scale, string outfit = "none") => new Knight(knightAsset, PALETTES[palette], scale, outfit).asModel();

        // ---------- AI-made monsters (Higgsfield). They load in the background; until one is ready its old model is used. ----------
        public static Dictionary<string, double> AI_MOBS;
        public static Model aiMob(string file)
        {
            // PORT: `{ ...knight.asModel(), top }` copies the fields into a new Model
            var k = new Knight(aiAsset(file), new Dictionary<string, PaletteEntry>(), 1).asModel();
            return new Model { root = k.root, mats = k.mats, parts = k.parts, anim = k.anim, beast = k.beast, cd = k.cd, top = AI_MOBS[file] + 0.45 };
        }
        public static Model beastMob(string file, string kind, string tintHex = null) { var b = makeBeast(file, kind, tintHex); return new Model { root = b.root, mats = b.mats, parts = new Dictionary<string, THREE.Object3D>(), beast = b }; }
        public static void loadAiMobs()
        {
            // `.catch(() => {})`: a failed load is simply ignored (the old model stays)
            async Task quiet(Task p) { try { await p; } catch { } }
            foreach (var kv in AI_MOBS)
            {
                var file = kv.Key; var h = kv.Value;
                Engine.fire(quiet(loadAi(file, new List<KnightAsset> { knightAsset }, new AiOpts { height = h, post = HERO_X ? (inner, _) => grimCast(inner, file) : (Action<THREE.Object3D, THREE.Group>)null })));
            }
            Engine.fire(quiet(loadBeast("wolf", length: 2.7)));
            Engine.fire(quiet(loadBeast("spider", length: 3.0)));
            Engine.fire(quiet(loadBeast("slime", height: 1.25)));
        }

        // The level the player is in decides what is solid and where the ground is.
        // ---------- The owner's Claude Design props: the war camp, waystones, signposts, mushrooms ----------
        public static void dressWorld()
        {
            void put(string id, double x, double z, double ry = 0, double sc = 1)
            {
                if (!walkable(x, z)) return;
                var g = cdProp(id, sc); g.position.set(x, groundY(x, z), z); g.rotation.y = ry; outdoor.add(g);
            }
            double cx = MALGRATH_CAMP.x + 6, cz = MALGRATH_CAMP.z + 2;
            // camp: fire with logs to sit on, banners, supplies, a ring of palisade
            put("campfire", cx + 4, cz + 2);
            put("log", cx + 6, cz + 2, Math.PI / 2); put("stump", cx + 3, cz + 4.2); put("stump", cx + 2.2, cz + 0.6);
            foreach (var a in new double[][] { new double[] { -6, -7, 0.4 }, new double[] { 7, -7, -0.4 }, new double[] { -2, 9, Math.PI }, new double[] { 11, 6, -1.6 } }) put("banner", cx + a[0], cz + a[1], a[2]);
            foreach (var a in new double[][] { new double[] { 8, -3, 0.3 }, new double[] { 8.8, -2, 1.1 }, new double[] { 9.4, -3.6, 0 } }) put(Math.random() < 0.5 ? "crate" : "barrel", cx + a[0], cz + a[1], a[2]);
            for (int i = 0; i < 9; i++) { var a = -0.9 + i * 0.42; put("palisade", cx + Math.cos(a) * 15, cz + Math.sin(a) * 15, -a + Math.PI / 2); }
            // waystones and signposts along the road
            foreach (var a in new double[][] { new double[] { 5, 60, 0 }, new double[] { -5, 20, 0.5 }, new double[] { 6, -30, -0.4 }, new double[] { -6, -64, 0.2 } }) put(a[2] != 0 ? "stone" : "signpost", a[0], a[1], a[2]);
            put("signpost", 6, 58, -0.3);
            // nature detail: mushrooms, bushes and rock clusters in the wilds
            double seed = 7; double rnd() => ((seed = (seed * 16807) % 2147483647) / 2147483647);
            var kinds = new[] { "mushrooms", "bush", "cluster", "bush", "mushrooms", "boulder", "dead" };
            for (int i = 0, n = 0; i < 400 && n < 46; i++)
            {
                double x = (rnd() - 0.5) * 200, z = (rnd() - 0.5) * 200;
                if (Math.hypot(x - VILLAGE.x, z - VILLAGE.z) < 24 || Math.abs(x - pathX(z)) < 4 || !walkable(x, z)) continue;
                put(kinds[n % 7], x, z, rnd() * 6, 0.8 + rnd() * 0.4);
                n++;
            }
        }

        public static Level outdoorLevel;
        public static Level level;
        public static bool walkable(double x, double z) => level.walkable(x, z);
        public static double groundY(double x, double z) => level.groundY(x, z);
        public static void collide(IXZ p, double r) => level.collide(p, r);
        public static THREE.PointLight playerLight;
        public static List<THREE.PointLight> torchLights;
        public static Particles sparks;
        public static Particles dust;

        // =====================================================================
        // Player
        // =====================================================================
        // type PState = 'idle' | 'attack' | 'roll' | 'hurt' | 'dead' | 'cast';  (a plain string)
        public class SwordDef { public string name; public double cost, atk; public string glow; }
        public static readonly List<SwordDef> SWORDS = new List<SwordDef>
        {
            new SwordDef { name = "Iron Sword", cost = 0, atk = 0, glow = "#000000" },
            new SwordDef { name = "Steel Sword", cost = 50, atk = 7, glow = "#000000" },
            new SwordDef { name = "Ember Blade", cost = 120, atk = 16, glow = "#ff6a00" },
            new SwordDef { name = "Starfall Edge", cost = 240, atk = 28, glow = "#4ab3ff" },
        };
        public static readonly XZ SPAWN = new XZ { x = 0, z = 88 };
        public class PlayerState : IXZ
        {
            public double x { get; set; }
            public double z { get; set; }
            public double y, face;
            public double hp, maxHp, mp, maxMp, st, maxSt;
            public double lvl, xp, gold, potions, baseAtk, sword, keys;
            /// <summary>'idle' | 'attack' | 'roll' | 'hurt' | 'dead' | 'cast'</summary>
            public string state;
            public double t, combo; public bool queued; public double lastAttack; public bool hitDone;
            public double iframes, rollX, rollZ, castCd, stDelay, phase, speed, kbx, kbz; public bool blocking; public double blockStart;
        }
        public static PlayerState P = new PlayerState
        {
            x = 0, z = 88, y = 0, face = Math.PI,
            hp = 100, maxHp = 100, mp = 50, maxMp = 50, st = 100, maxSt = 100,
            lvl = 1, xp = 0, gold = 0, potions = 3, baseAtk = 12, sword = 0, keys = 0,
            state = "idle", t = 0, combo = 0, queued = false, lastAttack = -10, hitDone = false,
            iframes = 0, rollX = 0, rollZ = 0, castCd = 0, stDelay = 0, phase = 0, speed = 0, kbx = 0, kbz = 0, blocking = false, blockStart = -10,
        };
        // Gear: what you wear (gear) and what you carry (bag). G = the summed stats of everything you wear.
        public static Dictionary<string, Item> gear = new Dictionary<string, Item>();
        public static bool heroReady = false; // set once the hero model exists
        public static List<Item> bag = new List<Item>();
        public const int BAG_MAX = 24;
        public static Totals G;
        public static double gearHp = 0, gearMp = 0;
        public static double warCryT = 0; // War Cry buff time left
        public static double whirlT = 0; // Whirlwind: the current spin is wider and stronger
        public static double chargeT = 0; // Charge: dashing forward, hitting everything in the way
        public static HashSet<object> chargeHit = new HashSet<object>();
        public class SkillDef { public string name; public double mp, cd; }
        public static readonly Dictionary<string, SkillDef> SKILLS = new Dictionary<string, SkillDef>
        {
            ["whirl"] = new SkillDef { name = "Whirlwind", mp = 15, cd = 3.5 },
            ["cry"] = new SkillDef { name = "War Cry", mp = 0, cd = 18 },
            ["charge"] = new SkillDef { name = "Charge", mp = 10, cd = 6 },
        };
        // type SkillId = 'whirl' | 'cry' | 'charge';  (a plain string)
        public static Dictionary<string, double> skillCd = new Dictionary<string, double> { ["whirl"] = 0, ["cry"] = 0, ["charge"] = 0 };
        public static double depthBest = 0; // deepest Endless Depths floor reached
        public static double tierWanted;
        public static async Task setHeroTier(double t, bool announce)
        {
            tierWanted = t;
            if (t == heroTier) return;
            KnightAsset asset;
            try { asset = await tierAsset(t); } catch { return; }
            if (tierWanted != t) return; // a newer change already asked for another tier
            heroK.setAsset(asset);
            heroTier = t;
            setSwordGlow();
            if (announce)
            {
                toast(HERO_X ? $"{(t > 0 ? "Armor donned" : "Back to scavenged plate")}|{TIERS[(int)t].name}" : $"New armor|{TIERS[(int)t].name}", "level");
                sfx.level();
                // the rust look announces it with forge sparks and ash, not gold glitter
                sparks.ring(P.x, P.y + 0.3, P.z, HERO_X ? (t == 3 ? "#ff6a1a" : "#b9a58a") : "#ffd23f", 40, 6, 0.15, 0.8);
                sparks.burst(P.x, P.y + 1.2, P.z, HERO_X ? (t == 3 ? "#ffb347" : "#8d8478") : "#fff3b0", 30, 4, 0.1, 1, -2, 4);
            }
        }
        public static double tierFromGear() => (gear.TryGetValue("armor", out var a) && a != null ? a.rarity : 0);
        public static void applyGear()
        {
            G = totals(gear);
            Engine.fire(setHeroTier(tierFromGear(), mode == "play" || mode == "menu"));
            double dh = G.hp - gearHp, dm = G.mp - gearMp;
            P.maxHp += dh; P.maxMp += dm;
            gearHp = G.hp; gearMp = G.mp;
            P.hp = clamp(P.hp + Math.max(0, dh), 1, P.maxHp);
            P.mp = clamp(P.mp + Math.max(0, dm), 0, P.maxMp);
            if (heroReady) setSwordGlow();
        }
        public static double atk() => Math.round((P.baseAtk + SWORDS[(int)P.sword].atk + G.atk) * (warCryT > 0 ? 1.3 : 1) * (buffs["might"] > 0 ? 1.25 : 1));
        public static double critChance() => 0.15 + G.crit / 100;
        public static double critMult() => 1.8 + G.critDmg / 100;
        public static double atkSpeed() => 1 + G.atkSpeed / 100;
        /** Share of damage your armor stops (War Cry adds some). */
        public static double armorCut() { var a = G.armor + (warCryT > 0 ? 20 : 0) + (buffs["iron"] > 0 ? 40 : 0); return Math.min(0.7, a / (a + 60 + 4 * P.lvl)); }
        public static double xpNeed(double l) => Math.floor(60 * Math.pow(1.45, l - 1));

        public static Knight heroK;
        public static Model hero;
        public static THREE.MeshBasicMaterial trailMat;
        public static THREE.Mesh trail;
        public static THREE.MeshBasicMaterial spinMat;
        public static THREE.Mesh spinRing;

        // the rust-look hero holds painted props (gear.ts) in his fists: the weapon that is equipped, and a shield for his armour tier
        public static GearRig heroGear;
        public static void setSwordGlow()
        {
            Item w; gear.TryGetValue("weapon", out w);
            // legendary and rare weapons glow in their rarity color; otherwise the forge tier's glow
            var g = w != null && w.rarity >= 2 ? RARITY[w.rarity].color : SWORDS[(int)P.sword].glow;
            if (HERO_X && heroGear.set(heroK.model, weaponFor(w?.name, w?.power, P.sword), shieldFor(heroTier)))
            {
                trailMat.color.set(g == "#000000" ? "#b9b2a6" : g); // plain iron leaves a dull grey streak, not a neon one
                spinMat.color.copy(trailMat.color);
                return;
            }
            THREE.MeshStandardMaterial blade;
            if (!heroK.byName.TryGetValue("blade", out blade) || blade == null) return; // this model carries its own sword
            // anime-style blade that matches the equipped weapon (or the forged sword)
            heroK.swapBlade((len, width) => makeBlade(bladeFor(w?.name, w?.power, P.sword), len, width, g));
            blade.userData["baseEmissive"] = new THREE.Color(g);
            blade.userData["baseIntensity"] = g == "#000000" ? 0.0 : 1.6;
            blade.emissive.set(g);
            blade.emissiveIntensity = (double)blade.userData["baseIntensity"];
            trailMat.color.set(g == "#000000" ? "#cfefff" : g);
            spinMat.color.copy(trailMat.color);
        }

        // =====================================================================
        // UI helpers
        // =====================================================================
        public static HTMLElement floatLayer;
        public class Floater { public HTMLElement el; public double x, y, z, t; }
        public static List<Floater> floats = new List<Floater>();
        public static void floatText(string text, double x, double y, double z, string cls)
        {
            var el = document.createElement("div");
            el.className = $"float {cls}";
            el.textContent = text;
            floatLayer.append(el);
            floats.Add(new Floater { el = el, x = x + rand(-0.3, 0.3), y = y, z = z + rand(-0.3, 0.3), t = 0 });
        }
        public static List<(string, string)> toastQueue = new List<(string, string)>();
        public static double toastT = 0;
        public static void toast(string text, string cls = "") { toastQueue.Add((text, cls)); }
        public static readonly THREE.Vector3 V = new THREE.Vector3();
        public static (double, double, bool) project(double x, double y, double z)
        {
            V.set(x, y, z).project(camera);
            return ((V.x * 0.5 + 0.5) * window.innerWidth, (-V.y * 0.5 + 0.5) * window.innerHeight, V.z < 1 && Math.abs(V.x) < 1.2 && Math.abs(V.y) < 1.2);
        }
        public static double shake = 0;
        public static double freeze = 0;
        public static HTMLElement vignette;
        public static void hurtFlash() { vignette.classList.remove("hit"); var _ = vignette.offsetWidth; vignette.classList.add("hit"); }

        // =====================================================================
        // Start-up statements of lines 1–425, in TS order
        // =====================================================================
        public static async Task init_A()
        {
            installIconVars();
            hydrateIcons();

            canvas = byId("c");
            mobile = window.matchMedia("(pointer: coarse)").matches;
            renderer = new THREE.WebGLRenderer(); // PORT: makeRenderer(canvas, mobile) → the WebGL renderer, engine "webgl"
            document.documentElement.dataset["engine"] = engine;
            renderer.setPixelRatio(Math.min(window.devicePixelRatio, mobile ? 1.5 : 2));
            renderer.shadowMap.enabled = true;
            renderer.shadowMap.type = THREE.PCFSoftShadowMap;
            renderer.toneMapping = THREE.ACESFilmicToneMapping;
            renderer.toneMappingExposure = 0.88; PostSettings.exposure = 0.88;

            scene = new THREE.Scene();
            scene.fog = new THREE.Fog("#9fd3f2", 55, 185);
            scene.background = new THREE.Color("#9fd3f2");
            camera = new THREE.PerspectiveCamera(55, 1, 0.1, 700);
            // Reflections for the knight's steel and gold
            scene.environment = new object(); // PORT: envMap(renderer, engine, new RoomEnvironment()) → the bridge's built-in soft room light
            scene.environmentIntensity = 0.7;

            // Post-processing (see the PORT note at the top): bloom pass and grade pass settings
            PostSettings.bloom = true;
            PostSettings.bloomStrength = 0.55; PostSettings.bloomThreshold = 1.15; // radius 0.5 is fixed in the Unity bloom
            PostSettings.vignette = 0.42; PostSettings.saturation = 1.04; PostSettings.rust = 0;

            skyMat = new THREE.ShaderMaterial("Embervale/Sky", new THREE.MaterialParameters { side = THREE.BackSide, depthWrite = false, fog = false });
            skyMat.uniforms["top"] = new THREE.Uniform<THREE.Color>(new THREE.Color("#3f86d8"));
            skyMat.uniforms["horizon"] = new THREE.Uniform<THREE.Color>(new THREE.Color("#bfe3f7"));
            skyMat.uniforms["sunDir"] = new THREE.Uniform<THREE.Vector3>(new THREE.Vector3(0, 1, 0));
            skyMat.uniforms["sunColor"] = new THREE.Uniform<THREE.Color>(new THREE.Color("#fff2d0"));
            skyDome = new THREE.Mesh(new THREE.SphereGeometry(450, 32, 16), skyMat);
            skyDome.renderOrder = -1;
            scene.add(skyDome);
            // PORT: `if (engine === 'webgpu') await gpuSky(skyDome, skyMat);` dropped (no WebGPU)

            window.addEventListener("resize", (e) => resize());
            resize();

            try { gfxPick = localStorage.getItem(GFX_KEY) ?? ""; if (gfxPick == "") gfxPick = "auto"; } catch { /* private mode */ }
            gfx = gfxPick == "auto" ? (mobile ? 2 : 3) : JS.Number(gfxPick);

            hemi = new THREE.HemisphereLight("#cfe3ff", "#3a4a2a", 1);
            sun = new THREE.DirectionalLight("#fff1d6", 2.4);
            sun.castShadow = true;
            sun.shadow.mapSize.set(mobile ? 1024 : 2048, mobile ? 1024 : 2048);
            Engine.queueMicrotask(() => applyGfx());
            sun.shadow.camera.left = -32; sun.shadow.camera.right = 32; sun.shadow.camera.top = 32; sun.shadow.camera.bottom = -32; sun.shadow.camera.near = 1; sun.shadow.camera.far = 160;
            sun.shadow.bias = -0.0004;
            sun.shadow.normalBias = 0.04;
            villageLight = new THREE.PointLight("#ffb35c", 0, 45, 1.2);
            villageLight.position.set(VILLAGE.x, 5, VILLAGE.z);
            bossLight = new THREE.PointLight("#ff6a00", 0, 22, 1.5);
            fireLight = new THREE.PointLight("#ff7a1a", 0, 14, 1.5);
            scene.add(hemi, sun, sun.target, villageLight, bossLight, fireLight);

            outdoor = new THREE.Group();
            scene.add(outdoor);
            world = buildWorld(outdoor, new double[][] { new double[] { -34, 46, 15 }, new double[] { 34, 48, 15 }, new double[] { -32, -14, 14 }, new double[] { 32, -18, 14 }, new double[] { 0, -42, 8 }, new double[] { -62, -4, 12 }, new double[] { 62, 30, 12 }, new double[] { -78, 58, 15 } });

            try
            {
                knightAsset = await loadKnight((k) => { byId("loadbar").style.width = $"{JS.str(Math.round(k * 100))}%"; });
            }
            catch
            {
                byId("loadtext").textContent = "Could not load the knight model. Please refresh the page.";
                throw;
            }
            try { trainAsset = await loadKnight((_) => { }, "knight-training"); } catch { trainAsset = knightAsset; }

            HERO_X = location.param("look") != "old";
            if (HERO_X) PostSettings.rust = 1;
            HERO_MAGE = HERO_X && location.param("class") == "mage";
            if (HERO_X) for (int i = 0; i < TIERS.Count; i++) { var t = TIERS[i]; t.name = HERO_TIERS[i].name; t.note = HERO_TIERS[i].note; }
            heroTier = savedTier();
            byId("loadtext").textContent = $"Summoning the {TIERS[(int)heroTier].name}…";
            try { heroStartAsset = await tierAsset(heroTier); } catch { heroTier = -1; heroStartAsset = knightAsset; }
            byId("loading").classList.add("done");

            AI_MOBS = HERO_X
                ? new Dictionary<string, double> { ["cultist"] = 2.35, ["skeleton"] = 2.3, ["boss"] = 3.3, ["orc"] = 2.9, ["archer"] = 2.25, ["ghoul"] = 2.3, ["imp"] = 1.5 }
                : new Dictionary<string, double> { ["cultist"] = 2.0, ["skeleton"] = 1.95, ["boss"] = 2.9, ["orc"] = 2.5, ["archer"] = 1.9, ["ghoul"] = 1.95, ["imp"] = 1.4 };
            loadAiMobs();

            outdoorLevel = new Level
            {
                walkable = World.walkable,
                groundY = World.groundY,
                collide = (p, r) => { World.collide(p, r); outdoorCollide(p, r); },
            };
            level = outdoorLevel;
            playerLight = new THREE.PointLight("#ffd9a0", 0, 18, 1.4);
            torchLights = new[] { 0, 1, 2, 3 }.Select((_) => new THREE.PointLight("#ffb35c", 0, 16, 1.6)).ToList();
            scene.add(playerLight); scene.add(torchLights.ToArray());
            sparks = new Particles(scene, 900, true);
            dust = new Particles(scene, 500, false);

            G = totals(gear);
            tierWanted = heroTier;

            heroK = new Knight(heroStartAsset, PALETTES["hero"], 0.9);
            hero = heroK.asModel();
            heroReady = true;
            scene.add(hero.root);
            trailMat = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = "#cfefff", transparent = true, opacity = 0, side = THREE.DoubleSide, blending = THREE.AdditiveBlending, depthWrite = false, toneMapped = false });
            trail = new THREE.Mesh(new THREE.RingGeometry(0.8, 2.4, 24, 1, 0.37, 2.4).rotateX(Math.PI / 2), trailMat);
            trail.position.y = 1.25;
            hero.root.add(trail);
            spinMat = (THREE.MeshBasicMaterial)trailMat.clone();
            spinRing = new THREE.Mesh(new THREE.RingGeometry(0.9, 3.1, 48, 1, 0, Math.PI * 1.6).rotateX(Math.PI / 2), spinMat);
            spinRing.position.y = 1.2;
            hero.root.add(spinRing);

            heroGear = new GearRig();
            if (HERO_X)
            {
                async Task gearThen() { var ok = await loadGear(); if (ok) setSwordGlow(); }
                Engine.fire(gearThen());
            }

            floatLayer = byId("floaters");
            vignette = byId("vignette");

            init_A_enemies();
        }
    }
}
