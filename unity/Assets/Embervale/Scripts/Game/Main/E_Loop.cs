// Port of src/main.ts, lines 4412–4530 (part E): the main loop, film mode (`cine`, `step`), the end-of-file start-up
// statements; plus init_E() (the start-up statements of lines 3529–4530) and Program.main() (the game's entry point).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Embervale.World;
using static Embervale.Places;
using static Embervale.Fx;
using static Embervale.Online;

namespace Embervale
{
    public static partial class Game
    {
        // =====================================================================
        // Main loop
        // =====================================================================
        /** Film mode for making videos (?debug only): frames are stepped by hand and the camera is scripted. */
        public class CineCam { public double[] pos; public double[] look; public double fov; public double? focus; public double? ap; }
        public class CineState { public bool manual; public CineCam cam; }
        public static CineState cine = new CineState { manual = false, cam = null };
        public static double last; // = performance.now(), set in init_E()
        public static double saveT = 0, stepT = 0;
        public static void loop(double now)
        {
            var realDt = Math.min(0.05, (now - last) / 1000);
            last = now;
            time += realDt;
            var dt = realDt;
            if (freeze > 0) { freeze -= realDt; dt = realDt * 0.05; }

            world.update(time);
            byId("letterbox").hidden = mode != "intro";
            if (mode == "title") updateShowcase(realDt);
            if (mode == "intro") animateHero(realDt);
            if (mode != "title")
            {
                updateTutorial(realDt);
                updateBeam(realDt);
                updateTags();
                if (mode == "play" || mode == "dead" || mode == "victory")
                {
                    updateClickControl();
                    updatePlayer(dt);
                    updateSkills(dt);
                    // PORT: `if (enemies[i])` also covers an index past the end (several enemies removed during one update)
                    for (int i = enemies.Count - 1; i >= 0; i--) if (i < enemies.Count && enemies[i] != null) updateEnemy(enemies[i], dt);
                    updateShots(dt);
                    if (dungeon != null) updateDungeon(dt); else { updateBoss(dt); updatePlaces(dt); }
                    updateDrops(dt);
                    if (mode == "play") playTime += dt;
                    // Footsteps
                    stepT += dt * P.speed;
                    if (stepT > 2.2 && P.state == "idle") { stepT = 0; sfx.step(); }
                    // Fireballs
                    for (int i = fireballs.Count - 1; i >= 0; i--)
                    {
                        var f = fireballs[i];
                        f.x += f.vx * dt; f.z += f.vz * dt; f.life -= dt;
                        f.mesh.position.set(f.x, f.y, f.z);
                        f.mesh.scale.setScalar(1 + Math.sin(time * 40) * 0.15);
                        fireLight.position.set(f.x, f.y, f.z);
                        fireLight.intensity = Math.max(fireLight.intensity, 30);
                        sparks.burst(f.x, f.y, f.z, "#ff8c1a", 3, 1, 0.14, 0.35, 0, 0.5);
                        var boom = f.life <= 0 || groundY(f.x, f.z) > f.y - 0.2 || (dungeon != null && !walkable(f.x, f.z));
                        if (dungeon == null && !flags.Contains("secret:boulder") && Math.hypot(f.x - boulderPos.x, f.z - boulderPos.z) < 2.8) boom = true;
                        foreach (var e in enemies) if (e.state != "dead" && Math.hypot(e.x - f.x, e.z - f.z) < e.T.r + 0.5) boom = true;
                        if (!B.beaten && B.state != "sleep" && Math.hypot(B.x - f.x, B.z - f.z) < 2.4) boom = true;
                        if (boom) { explode(f); fireballs.RemoveAt(i); }
                    }
                    // Respawn monsters
                    if (dungeon == null) foreach (var z in zones)
                    {
                        var count = enemies.Count((e) => e.zone == z && e.state != "dead");
                        if (count < z.max) { z.timer += dt; if (z.timer > (z.respawn ?? 9)) { z.timer = 0; spawn(z); } }
                    }
                    saveT += dt;
                    if (saveT > 8 && mode == "play") { saveT = 0; save(); }
                }
                if (dungeon == null) updateNPCs(dt);
                if (mode == "dialog") updateDialog(realDt);
                updateHUD(realDt);
            }
            updateSky(realDt);
            setMusic(mode == "title" ? "adventure" : !bossBar.hidden ? "boss" : dungeon != null ? "dungeon" : night > 0.6 ? "night" : "adventure");
            musicTick();
            sparks.update(realDt);
            dust.update(realDt);
            updateCamera(realDt);
            updateOnline(realDt);
            botThink(realDt);

            // Floating numbers
            for (int i = floats.Count - 1; i >= 0; i--)
            {
                var f = floats[i];
                f.t += realDt;
                var (x, y, vis) = project(f.x, f.y + f.t * 1.3, f.z);
                f.el.style.setTranslate(x, y, -50, -50, f.t < 0.1 ? 1.4 - f.t * 4 : 1); // `translate(${x}px, ${y}px) translate(-50%, -50%) scale(...)`
                f.el.style.setOpacity(vis ? Math.max(0, 1 - Math.max(0, f.t - 0.5) * 2.5) : 0); // opacity = vis ? String(...) : '0'
                if (f.t > 0.9) { f.el.remove(); floats.RemoveAt(i); }
            }
            skyDome.position.copy(camera.position);
            if (mode == "play" && !botOn && !cine.manual) autoGfx(realDt);
            if (cine.manual)
            {
                // film mode: hide what only a player needs (quest markers, loot on the ground, attack warnings)
                foreach (var n in npcs) n.mark.visible = false;
                foreach (var d in drops) d.mesh.visible = false;
                foreach (var e in enemies) if (e.tg != null) e.tg.mark.g.visible = false;
            }
            // PORT: `composer.render(realDt)` (bloom + grade) or `renderer.render(scene, camera)`: one call draws both here (PostSettings)
            if (!botOn) { renderer.render(scene, camera); }
            if (!cine.manual) Engine.requestAnimationFrame(loop);
        }
        /** Film mode (?debug): draw one frame `ms` milliseconds after the last one. */
        public static void step(double ms) => loop(last + ms);

        // =====================================================================
        // Start-up statements of lines 3529–4530, in TS order
        // =====================================================================
        public static Task init_E()
        {
            // ---- HUD, minimap, sky, camera ----
            mm = byId("minimap");
            mctx = mm.getContext("2d");
            slotFire = byId("slot-fire"); slotFireCd = slotFire.querySelector(".cd"); slotRoll = byId("slot-roll");
            skillCdEls = SKILLS.Keys.ToDictionary((id) => id, (id) => document.querySelectorAll($"[data-act='{id}'] .cd"));
            touchFire = document.querySelector(".acts [data-act=fire]"); touchRoll = document.querySelector(".acts [data-act=roll]"); touchPotion = document.querySelector(".acts [data-act=potion]");
            slotPotion = byId("slot-potion"); potSlot = byId("potslot"); blockSlot = byId("blockslot"); slotTalk = byId("slot-talk"); zoneEl = byId("zone");
            skyDay = new THREE.Color(HERO_X ? "#7f8791" : "#9fd3f2"); skyDusk = new THREE.Color(HERO_X ? "#a06040" : "#f2a36b"); skyNight = new THREE.Color(HERO_X ? "#0b101c" : "#0c1330");
            skyTopDay = new THREE.Color(HERO_X ? "#444b56" : "#3a7ed6"); skyTopDusk = new THREE.Color(HERO_X ? "#3c3340" : "#5a5aa0");

            // ---- Online ----
            partyEl = byId("party");

            // ---- Bot autopilot ----
            botOn = location.has("bot");
            botTargetLvl = JS.Number(location.param("lvl") ?? "3"); // Number(BOT.get('lvl') ?? 3)
            botGoal = location.param("goal") == "level" ? "level" : "crypt";
            // (the `if (botOn) Object.defineProperty(window, …)` block is not ported: see E_Bots.cs)

            // ---- Main loop ----
            last = JS.now();
            // The end-of-file statements (showTitle, dressWorld, requestAnimationFrame(loop), save on leaving) run in Program.main().
            // PORT: the `?debug` test hook (`Object.assign(window, { game: {...} })`) is not ported; film mode keeps `cine` and `step` (above).
            return Task.CompletedTask;
        }
    }

    /// <summary>The game's entry point, called by EmbervaleBoot once Unity is ready: main.ts run top to bottom.</summary>
    public static class Program
    {
        public static void main()
        {
            Dom.boot();
            Engine.fire(start());
        }
        static async Task start()
        {
            await Game.init_A();
            await Game.init_B();
            await Game.init_C();
            await Game.init_D();
            await Game.init_E();
            // the last statements of main.ts
            if (!Game.botOn) Game.showTitle();
            Game.dressWorld();
            Engine.requestAnimationFrame(Game.loop);
            // PORT: the browser's leaving events: the Dom layer fires window "beforeunload" when the application quits and
            // document "visibilitychange" (document.hidden) when it is paused or loses the foreground.
            window.addEventListener("beforeunload", () => Game.save());
            document.addEventListener("visibilitychange", () => { if (document.hidden) Game.save(); });
        }
    }
}
