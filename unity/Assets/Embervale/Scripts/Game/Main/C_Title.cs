// Port of main.ts lines 2448-2750 (part C, third file): game flow (mode, time, dayT), the save system (DAY_LEN,
// SAVE_KEY, saveData, save, loadSave, applySave), the title screen (TIPS, showTitle), how to play (showHowTo,
// controlsHTML), startGame, the intro fly-in, the tutorial, the goal beam, NPC name tags, the lobby showcase and the
// start of the pause menu (menuEl, menuTab, openMenu, closeMenu). Their top-level statements (screen, howEl, tutEl,
// the beam meshes, menuEl) are in init_C() in C_Places.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.World;
using static Embervale.Places;
using static Embervale.Models;
using static Embervale.Swords;
using static Embervale.Icons;
using static Embervale.Online;
using static Embervale.Fx;
using static Embervale.Loot;

namespace Embervale
{
    public static partial class Game
    {
        // =====================================================================
        // Game flow: title, save, death, victory
        // =====================================================================
        // type Mode = 'title' | 'play' | 'dialog' | 'dead' | 'victory' | 'fade' | 'menu' | 'intro' | 'shop';  (a plain string)
        public static string mode = "title";
        public static double time = 0;
        public static double dayT = 0.12;
        public const double DAY_LEN = 420;
        public const string SAVE_KEY = "embervale-save-v1";
        /// <summary>The save object. Same keys, same order and same JSON shape as the web game (cloud saves are shared with it).</summary>
        public static J saveData()
        {
            return J.obj()
                .set("x", dungeon != null ? returnPos.x : P.x).set("z", dungeon != null ? returnPos.z : P.z).set("hp", P.hp).set("mp", P.mp).set("maxHp", P.maxHp - gearHp).set("maxMp", P.maxMp - gearMp).set("lvl", P.lvl).set("xp", P.xp).set("gold", P.gold).set("potions", P.potions)
                // PORT: Object.values(gear) lists only the slots that hold an item (the web code `delete`s emptied slots).
                .set("gear", J.arr(gear.Values.Where((it) => it != null).Select((it) => it.toJson()))).set("bag", J.arr(bag.Select((it) => it.toJson()))).set("depthBest", depthBest)
                .set("baseAtk", P.baseAtk).set("sword", P.sword).set("stage", stage).set("kills", kills).set("killsAtStage", killsAtStage).set("chests", J.arr(chests.Where((c) => c.opened && !c.where.StartsWith("depths")).Select((c) => (J)c.id)))
                .set("flags", J.arr(flags.Where((f) => !f.Contains("depths-")).Select((f) => (J)f))).set("shards", shards).set("keys", P.keys).set("camSens", camSens).set("tut", tut.step)
                .set("beaten", B.beaten).set("dayT", dayT).set("playTime", playTime);
        }
        public static void save()
        {
            if (mode == "title") return;
            try
            {
                var data = saveData();
                localStorage.setItem(SAVE_KEY, JSON.stringify(data));
                cloudSave(data);
            }
            catch { /* storage unavailable */ }
        }
        /// <summary>The parsed save, or null (TS `Record<string, unknown> | null`; a falsy parse result counts as none, like `if (s)`).</summary>
        public static J loadSave()
        {
            try
            {
                var s = localStorage.getItem(SAVE_KEY);
                if (s == null || s.Length == 0) return null;
                J v;
                if (!JSON.tryParse(s, out v)) return null; // JSON.parse threw → catch → null
                return v.truthy ? v : null;
            }
            catch { return null; }
        }
        public static void applySave(J s)
        {
            double n(string k, double d) => s[k].isNumber ? s[k].num : d;
            P.x = n("x", SPAWN.x); P.z = n("z", SPAWN.z);
            if (!walkable(P.x, P.z)) { P.x = SPAWN.x; P.z = SPAWN.z; }
            P.maxHp = n("maxHp", 100); P.maxMp = n("maxMp", 50); P.hp = Math.max(1, n("hp", 100)); P.mp = n("mp", 50);
            P.lvl = n("lvl", 1); P.xp = n("xp", 0); P.gold = n("gold", 0); P.potions = n("potions", 3);
            P.baseAtk = n("baseAtk", 12); P.sword = clamp(n("sword", 0), 0, SWORDS.Count - 1);
            stage = clamp(n("stage", 0), 0, QUESTS.Count - 1); kills = n("kills", 0); killsAtStage = n("killsAtStage", 0);
            dayT = n("dayT", 0.12); playTime = n("playTime", 0);
            var opened = s["chests"].isArray ? s["chests"].items.ToList() : new List<J>();
            foreach (var c in chests) if (opened.Any((o) => o.isString && o.str == c.id)) { c.opened = true; c.m.parts["lid"].rotation.x = -1.9; }
            if (s["beaten"].truthy) { B.beaten = true; scene.remove(B.m.root); }
            shards = n("shards", 0); P.keys = n("keys", 0); camSens = n("camSens", 1); tut.step = n("tut", 99);
            if (s["flags"].isArray) foreach (var f in s["flags"].items) { var fs = f.str; if (fs != null) flags.Add(fs); }
            foreach (var it in s["gear"].isArray ? s["gear"].items : new J[0]) if (isItem(it)) gear[it["slot"].str] = Item.fromJson(it);
            foreach (var it in s["bag"].isArray ? s["bag"].items : new J[0]) if (isItem(it) && bag.Count < BAG_MAX) bag.Add(Item.fromJson(it));
            depthBest = n("depthBest", 0);
            gearHp = 0; gearMp = 0;
            applyGear();
            applyFlags();
            setSwordGlow();
        }

        public static HTMLElement screen;
        public static readonly List<string> TIPS = new List<string>
        {
            "Enemies flash red right before they attack. Dodge or block!",
            "The third hit of your combo is a spin attack that hits everything around you.",
            "Cracked walls hide secret rooms. Hit them.",
            "Healer Lysa restores your HP and MP for free.",
            "Hold Q (or the shield button) to block with your shield.",
            "Raise your shield right before a hit lands to PARRY: no damage, and the enemy staggers.",
            "Follow the golden beam of light to find your next goal.",
            "Monsters drop gear. Open your bag and look for the green arrow: that item beats what you wear.",
            "Glowing monsters with gold health bars are elites: tougher, but they always drop loot.",
            "The Endless Depths near the village go down forever. Every floor is harder and richer.",
        };
        public static void showTitle()
        {
            var s = loadSave();
            screen.hidden = false;
            screen.className = "title";
            byId("hud").hidden = true;
            var sumLvl = s != null && s["lvl"].isNumber ? s["lvl"].num : 1;
            var sumSecrets = s != null && s["flags"].isArray ? s["flags"].items.Where((f) => f.isString && f.str.StartsWith("secret:")).Count() : 0;
            // (the nested template parts, in the order the TS template evaluates them)
            var cont = s != null ? $"<button id=\"b-continue\" class=\"primary\"><span>Continue</span><small>Level {JS.str(sumLvl)} · {sumSecrets} of {JS.str(SECRET_TOTAL)} secrets found</small></button>" : "";
            var onlineLabel = online.signedIn ? $"Online as {online.name}" : "Play online";
            var onlineNote = online.signedIn ? "Cloud save is on. Press to sign out." : "Sign in to save to the cloud and team up";
            var tip = TIPS[(int)Math.floor(Math.random() * TIPS.Count)];
            var tier = TIERS[(int)Math.max(0, heroTier)];
            screen.innerHTML = $@"
    <div class=""lobby"">
      <div class=""brand""><div class=""emblem""><div class=""etext"">EMBERVALE</div><div class=""esub tag"">The Stone Warden awakens</div></div></div>
      <nav class=""menu-list"" id=""title-menu"">
        {cont}
        <button id=""b-new"" class=""{(s != null ? "" : "primary")}""><span>{(s != null ? "New game" : "Start adventure")}</span></button>
        <button id=""b-online""><span>{onlineLabel}</span><small>{onlineNote}</small></button>
        <button id=""b-how""><span>How to play</span></button>
        <button id=""b-sound""><span>Sound: {(isMuted() ? "off" : "on")}</span></button>
      </nav>
      <div class=""tip""><b class=""tag dim"">Tip</b> <span id=""tiptext"">{tip}</span></div>
    </div>
    <div class=""hero-tag""><span class=""tag"">Your hero</span><b>The {tier.name}</b><small>{tier.note}</small></div>";
            byId("b-new").onclick = (e) =>
            {
                if (s == null) { startGame(null); return; }
                sfx.ui();
                byId("title-menu").innerHTML = @"<p class=""confirm"">Start over? Your saved game will be erased.</p>
      <button id=""b-yes"" class=""danger""><span>Erase and start over</span></button><button id=""b-no"" class=""primary""><span>Keep my save</span></button>";
                byId("b-yes").onclick = (e2) => { try { localStorage.removeItem(SAVE_KEY); } catch { /* ignore */ } startGame(null); };
                byId("b-no").onclick = (e2) => showTitle();
            };
            if (s != null) byId("b-continue").onclick = (e) => startGame(s);
            byId("b-how").onclick = (e) => { audioStart(); sfx.ui(); showHowTo(); };
            byId("b-online").onclick = (e) => { audioStart(); sfx.ui(); if (online.signedIn) { signOut(); showTitle(); } else showAccountPanel(); };
            byId("b-sound").onclick = (e) => { audioStart(); toggleMute(); showTitle(); };
        }
        public static HTMLElement howEl;
        public static void showHowTo()
        {
            howEl.hidden = false;
            // The same rows as the Settings tab, so the two lists can never disagree.
            howEl.innerHTML = $@"
    <div class=""howpanel win"" role=""dialog"" aria-label=""How to play"">
      <div class=""wtitle""><span>How to play</span><button id=""howclose"" class=""wclose"" aria-label=""Close"">Close</button></div>
      <div class=""howgrid"">
        <section>
          <div class=""label"">Your quest</div>
          <ol class=""steps"">
            <li><b>Meet Elder Maren</b><span>She waits by the well in the village where you start.</span></li>
            <li><b>Grow stronger</b><span>Fight monsters in the fields to level up and earn gold.</span></li>
            <li><b>Find 2 ember shards</b><span>One in the Mossy Crypt to the west, one in the Ember Mines to the east.</span></li>
            <li><b>Break the Warden seal</b><span>Climb the northern pass and defeat the Stone Warden.</span></li>
          </ol>
          <p class=""note"">Follow the beam of light. It always stands on your next goal.</p>
          <div class=""label"">Staying alive</div>
          <ul class=""tips"">
            <li>Enemies flash red before they strike. Dodge through it or block.</li>
            <li>Bram the blacksmith forges stronger swords.</li>
            <li>{JS.str(SECRET_TOTAL)} secrets are hidden: cracked walls, rune stones, a fountain.</li>
          </ul>
        </section>
        <section>
          <div class=""label"">Controls</div>
          {controlsHTML()}
        </section>
      </div>
      <footer><button id=""howok"" class=""primary"">Got it</button></footer>
    </div>";
            void close() { howEl.hidden = true; sfx.ui(); }
            byId("howclose").onclick = (e) => close();
            byId("howok").onclick = (e) => close();
        }
        public static string controlsHTML()
        {
            // Each row: what you press (key caps, or the glyph on the touch button), then what it does.
            var rows = mobile
                ? new List<string[]> { new[] { "Left stick", "Walk" }, new[] { "Drag the screen", "Turn the camera" }, new[] { icon("attack"), "Sword combo. The third hit spins." }, new[] { $"{icon("block")} hold", "Block. Raise it just before a hit to parry." }, new[] { icon("roll"), "Dodge" }, new[] { icon("fire"), "Fireball" }, new[] { icon("potion"), "Drink a potion" }, new[] { $"{icon("whirl")} {icon("cry")} {icon("charge")}", "Whirlwind, war cry, charge" }, new[] { icon("talk"), "Talk, open, enter" }, new[] { icon("bag"), "Bag and gear" }, new[] { icon("menu"), "Menu" } }
                : new List<string[]> { new[] { "Click", "Walk there, or attack the enemy you click. Hold to keep going." }, new[] { "W A S D", "Walk" }, new[] { "Shift", "Sprint" }, new[] { "J", "Sword combo in place. The third hit spins." }, new[] { "2 3 4", "Whirlwind, war cry, charge" }, new[] { "Q hold", "Block. Tap just before a hit to parry." }, new[] { "Space", "Dodge" }, new[] { "F", "Fireball" }, new[] { "R", "Drink a potion" }, new[] { "E", "Talk, open, enter" }, new[] { "I", "Bag and gear" }, new[] { "Right-drag", "Turn the camera" }, new[] { "Esc", "Menu" }, new[] { "M", "Sound on or off" } };
            string cap(string k) => string.Join(" ", k.Split(' ').Select((t) => t.StartsWith("<") || mobile || t == "hold" ? t : $"<kbd>{t}</kbd>"));
            return $"<dl class=\"keys\">{string.Join("", rows.Select((r) => $"<div><dt>{cap(r[0])}</dt><dd>{r[1]}</dd></div>"))}</dl>";
        }
        public static void startGame(J s)
        {
            if (s != null && !s.truthy) s = null; // `if (s)`: a falsy save value counts as no save
            audioStart();
            sfx.ui();
            if (s != null) applySave(s); else { setSwordGlow(); dayT = 0.1; Engine.fire(setHeroTier(0, false)); }
            screen.hidden = true;
            howEl.hidden = true;
            camYaw = P.face + Math.PI;
            foreach (var z in zones) for (int i = 0; i < z.max; i++) spawn(z);
            updateQuestUI();
            if (s != null)
            {
                mode = "play";
                byId("hud").hidden = false;
                camPos.set(P.x + Math.sin(camYaw) * 9, P.y + 4, P.z + Math.cos(camYaw) * 9);
                toast("Welcome back, hero");
            }
            else startIntro();
            save();
        }

        // ---------- Intro fly-in ----------
        public static double introT = 0, introStart = 0;
        public const double INTRO_LEN = 7;
        public static void startIntro()
        {
            mode = "intro";
            introT = 0;
            introStart = JS.now();
            byId("letterbox").hidden = false;
            byId("hud").hidden = true;
        }
        public static void endIntro()
        {
            if (mode != "intro") return;
            mode = "play";
            byId("letterbox").hidden = true;
            byId("hud").hidden = false;
            toast("Talk to Elder Maren", "quest");
        }

        // ---------- Tutorial ----------
        /// <summary>TS `{ step, moved, looked, swings, defended, menu, doneT }`.</summary>
        public class TutState { public double step, moved, looked, swings; public bool defended, menu; public double doneT; }
        public static TutState tut = new TutState { step = 0, moved = 0, looked = 0, swings = 0, defended = false, menu = false, doneT = -1 };
        /// <summary>TS `{ html: () => string; done: () => boolean }` (one tutorial tip).</summary>
        public class TutStep { public Func<string> html; public Func<bool> done; }
        public static readonly List<TutStep> TUT = new List<TutStep>
        {
            new TutStep { html = () => mobile ? "Use the <b>left stick</b> to walk" : "<kbd>Click</kbd> the ground to walk (or <kbd>W</kbd> <kbd>A</kbd> <kbd>S</kbd> <kbd>D</kbd>)  ·  hold <kbd>Shift</kbd> to sprint", done = () => tut.moved > 8 },
            new TutStep { html = () => mobile ? "<b>Drag the screen</b> to look around" : "Look around: <b>right-click and drag</b>, or <kbd>←</kbd> <kbd>→</kbd>", done = () => tut.looked > 1.2 },
            new TutStep { html = () => $"Follow the <b class=\"gold\">golden light</b> to Elder Maren, then {(mobile ? $"tap {icon("talk")}" : "press <kbd>E</kbd>")} to talk", done = () => stage >= 1 },
            new TutStep { html = () => mobile ? $"Tap {icon("attack")} to attack. The <b>3rd hit</b> is a spin attack!" : "<kbd>Click</kbd> a monster to attack it (or <kbd>J</kbd>). The <b>3rd hit</b> is a spin attack!", done = () => tut.swings >= 3 },
            new TutStep { html = () => mobile ? $"Enemies flash red before they strike: {icon("roll")} to dodge, hold {icon("block")} to block" : "Enemies flash red before they strike: <kbd>Space</kbd> to dodge, hold <kbd>Q</kbd> to block", done = () => tut.defended },
            new TutStep { html = () => mobile ? $"Tap {icon("menu")} for your gear, map and quests" : "Press <kbd>Esc</kbd> for your gear, map and quests", done = () => tut.menu },
        };
        public static HTMLElement tutEl;
        public static void updateTutorial(double dt)
        {
            if (mode == "play") tut.moved += P.speed * dt;
            if (P.blocking) tut.defended = true;
            if (tut.step >= TUT.Count || mode == "title" || mode == "intro") { tutEl.hidden = true; return; }
            tutEl.hidden = mode != "play" && mode != "dialog";
            var cur = TUT[(int)tut.step];
            if (tut.doneT < 0 && cur.done()) { tut.doneT = 0; sfx.ui(); }
            if (tut.doneT >= 0)
            {
                tut.doneT += dt;
                if (tut.doneT > 0.9) { tut.step++; tut.doneT = -1; save(); }
            }
            var html = $"<div class=\"tstep tag\">Tip {JS.str(Math.min(tut.step + 1, TUT.Count))} of {TUT.Count}</div><div class=\"ttext\">{cur.html()}</div>";
            // (JS prints booleans as true / false)
            var k = $"{JS.str(tut.step)}:{(tut.doneT >= 0 ? "true" : "false")}";
            if (tutEl.dataset["k"] != k)
            {
                tutEl.dataset["k"] = k;
                tutEl.innerHTML = html;
                tutEl.classList.toggle("done", tut.doneT >= 0);
            }
        }

        // ---------- Goal beam and name tags ----------
        // PORT: beamMat is new THREE.ShaderMaterial("Embervale/Beam", ...) with uTime / uFade (Resources/Shaders/Beam.shader holds the GLSL):
        //   vertexShader: 'varying vec2 vUv; void main(){ vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0); }'
        //   fragmentShader: a = pow(1.0 - vUv.y, 1.5) * (0.6 + 0.25 * sin(vUv.y * 30.0 - uTime * 4.0)); gl_FragColor = vec4(vec3(1.0, 0.72, 0.22) * 1.6, a * uFade * 0.42);
        public static THREE.ShaderMaterial beamMat;
        public static THREE.Group beam;
        public static THREE.Mesh beamCore;
        public static THREE.Mesh beamRing;
        public static void updateBeam(double dt)
        {
            var t = mode == "play" || mode == "dialog" || mode == "menu" ? questTarget() : null;
            beam.visible = t != null;
            if (t == null) return;
            var (tx, tz) = t.Value;
            var d = Math.hypot(tx - P.x, tz - P.z);
            beam.position.set(tx, groundY(tx, tz), tz);
            ((THREE.Uniform<double>)beamMat.uniforms["uTime"]).value += dt;
            ((THREE.Uniform<double>)beamMat.uniforms["uFade"]).value = clamp((d - 6) / 10, 0, 1);
            beamRing.scale.setScalar(1 + Math.sin(time * 3) * 0.12);
            beamRing.material.opacity = 0.8 * clamp((d - 2) / 4, 0, 1);
        }
        public static readonly Dictionary<string, string> ROLES = new Dictionary<string, string>
        {
            ["elder"] = "Village Elder", ["healer"] = "Heals you for free", ["shop"] = "Shop · Potions & elixirs", ["smith"] = "Shop · Weapons, armor, forge", ["guard"] = "Bridge guard", ["kid"] = "Villager",
            ["kaito"] = "Shop · Rare blades", ["mira"] = "Shop · Rings & mystery boxes", ["juno"] = "Villager",
        };
        public static Dictionary<string, HTMLElement> tags = new Dictionary<string, HTMLElement>();
        public static void updateTags()
        {
            foreach (var n in npcs)
            {
                HTMLElement el;
                tags.TryGetValue(n.id, out el);
                if (el == null)
                {
                    el = document.createElement("div");
                    el.className = "nametag";
                    string role; ROLES.TryGetValue(n.id, out role);
                    el.innerHTML = $"<b>{n.name}</b><span>{role ?? ""}</span>";
                    floatLayer.append(el);
                    tags[n.id] = el;
                }
                var d = Math.hypot(n.x - P.x, n.z - P.z);
                // only nearby names (and whoever the quest points at) so the village isn't a wall of text
                var questNpc = n.mark.visible;
                double far = questNpc ? 30 : mobile ? 9 : 13;
                var show = dungeon == null && (mode == "play" || mode == "dialog") && d < far;
                if (!show) { el.style.display = "none"; continue; }
                var (x, y, vis) = project(n.x, groundY(n.x, n.z) + 2.55 * n.m.root.scale.y, n.z);
                el.style.display = vis ? "block" : "none";
                el.style.transform = $"translate({JS.str(x)}px, {JS.str(y)}px) translate(-50%, -100%)";
                el.style.opacity = JS.str(clamp((far - d) / 3, 0, 1));
                el.classList.toggle("near", d < 6);
            }
        }

        // ---------- Lobby showcase ----------
        public static readonly XZ SHOW = new XZ { x = 0, z = 63.5 };
        public static double showT = 0;
        public static void updateShowcase(double dt)
        {
            showT += dt;
            hero.root.position.set(SHOW.x, World.groundY(SHOW.x, SHOW.z), SHOW.z);
            hero.root.rotation.y = -0.35 + Math.sin(showT * 0.25) * 0.15;
            hero.root.visible = true;
            heroK.model.rotation.x = 0;
            var cycle = showT % 9;
            if (cycle < 0.05 && showT > 1) heroK.play("WarCry", restart: true, once: true, fade: 0.3);
            else if (cycle > 2.8 && heroK.current == "WarCry") heroK.play("Idle", fade: 0.5);
            else if (heroK.current == "") heroK.play("Idle");
            heroK.update(dt);
            if (heroK.blade != null) animateBlade(heroK.blade.children[0] as THREE.Group, time);
            if (HERO_X) heroGear.update(hero.root.position.y);
            if (Math.random() < 0.5) sparks.burst(SHOW.x + rand(-3, 3), World.groundY(SHOW.x, SHOW.z) + rand(0, 1), SHOW.z + rand(-2, 3), "#ff9a3a", 1, 0.4, 0.045, 3, 0, 0.7);
        }

        // ---------- Pause menu ----------
        public static HTMLElement menuEl;
        public static string menuTab = "hero";
        /// <summary>TS `openMenu(tab = menuTab)`: null means the current tab.</summary>
        public static void openMenu(string tab = null)
        {
            tab = tab ?? menuTab;
            if (mode != "play" && mode != "menu") return;
            tut.menu = true;
            mode = "menu";
            menuEl.hidden = false;
            menuTab = tab;
            sfx.ui();
            renderMenu();
            menuEl.querySelector(".panel")?.focus(); // so Tab starts inside the menu, not on the HUD behind it
        }
        public static void closeMenu()
        {
            menuEl.hidden = true;
            mode = "play";
            sfx.ui();
        }
    }
}
