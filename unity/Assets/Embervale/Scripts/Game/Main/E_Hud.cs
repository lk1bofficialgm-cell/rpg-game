// Port of src/main.ts, lines 3529–3888 (part E): HUD, minimap, sky, camera.
// The start-up assignments of this range (elements, sky colours) are in init_E() (E_Loop.cs).
using System;
using System.Collections.Generic;
using System.Linq;
using static Embervale.World;
using static Embervale.Places;
using static Embervale.Fx;
using static Embervale.Online;

namespace Embervale
{
    public static partial class Game
    {
        // =====================================================================
        // HUD, minimap, sky, camera
        // =====================================================================
        public static HTMLElement mm;
        public static CanvasRenderingContext2D mctx;
        public static string hudCache = "";
        public static HTMLElement slotFire, slotFireCd, slotRoll;
        public static Dictionary<string, List<HTMLElement>> skillCdEls;
        public static HTMLElement touchFire, touchRoll, touchPotion;
        public static HTMLElement slotPotion, potSlot, blockSlot, slotTalk, zoneEl;
        /** The name of the area the hero is in, shown above the minimap. */
        public static string zoneName()
        {
            if (dungeon != null) return dungeon.def.name;
            var vd = Math.hypot(P.x - VILLAGE.x, P.z - VILLAGE.z);
            if (vd < 26) return "Embervale Village";
            if (Math.hypot(P.x - ARENA.x, P.z - ARENA.z) < ARENA.r + 4) return "Warden's Arena";
            if (P.z < -48) return "Warden's Pass";
            if (Math.abs(P.z - 20) < 9) return "Silverrun River";
            if (P.z < 12) return P.x < -20 ? "Western Wilds" : P.x > 20 ? "Goblin Hills" : "Northern Road";
            return P.x < -20 ? "Slime Meadows" : P.x > 20 ? "Eastern Fields" : "Southern Road";
        }
        public static void updateHUD(double dt)
        {
            var key = string.Join(",", new double[] { Math.ceil(P.hp), P.maxHp, Math.floor(P.mp), P.maxMp, Math.floor(P.st), P.lvl, P.xp, P.gold, P.potions, P.keys, shards, stage }.Select((n) => JS.str(n)));
            if (key != hudCache)
            {
                hudCache = key;
                byId("hp").firstChild.style.width = $"{JS.str((P.hp / P.maxHp) * 100)}%";
                byId("mp").firstChild.style.width = $"{JS.str((P.mp / P.maxMp) * 100)}%";
                byId("st").firstChild.style.width = $"{JS.str((P.st / P.maxSt) * 100)}%";
                byId("xp").firstChild.style.width = $"{JS.str((P.xp / xpNeed(P.lvl)) * 100)}%";
                byId("xpt").textContent = $"XP {JS.str(P.xp)} / {JS.str(xpNeed(P.lvl))}";
                byId("hpt").textContent = $"{JS.str(Math.ceil(P.hp))} / {JS.str(P.maxHp)}";
                byId("mpt").textContent = $"{JS.str(Math.floor(P.mp))} / {JS.str(P.maxMp)}";
                byId("lvl").textContent = JS.str(P.lvl);
                byId("gold").textContent = JS.str(P.gold);
                byId("pots").textContent = JS.str(P.potions);
                byId("keys").textContent = JS.str(P.keys);
                byId("keybox").hidden = P.keys == 0;
                byId("shards").textContent = $"{JS.str(shards)}/2";
                byId("shardbox").hidden = stage < 4 && shards == 0;
                byId("potbadge").textContent = JS.str(P.potions);
            }
            // Action bar: cooldowns, costs and counts
            slotFire.classList.toggle("off", P.mp < 12);
            slotFireCd.style.setHeightPercent((P.castCd / 0.55) * 100); // style.height = `${(P.castCd / 0.55) * 100}%`
            foreach (var id in SKILLS.Keys)
            {
                var h = (skillCd[id] / SKILLS[id].cd) * 100; // `${...}%`
                foreach (var cd in skillCdEls[id]) { cd.style.setHeightPercent(h); cd.parentElement?.classList.toggle("off", P.mp < SKILLS[id].mp); cd.parentElement?.classList.toggle("ready", skillCd[id] <= 0 && P.mp >= SKILLS[id].mp); }
            }
            touchFire.classList.toggle("off", P.mp < 12);
            touchRoll.classList.toggle("off", P.st < 22);
            touchPotion.classList.toggle("off", P.potions <= 0);
            byId("slot-cry").classList.toggle("warcry", warCryT > 0);
            slotRoll.classList.toggle("off", P.st < 22);
            slotPotion.classList.toggle("off", P.potions <= 0);
            potSlot.textContent = JS.str(P.potions);
            blockSlot.classList.toggle("active", P.blocking);
            zoneEl.textContent = zoneName();

            // Interaction prompt
            var it = mode == "play" ? nearestSpot() : null;
            var prompt = byId("prompt");
            if (it != null)
            {
                prompt.hidden = false;
                prompt.innerHTML = $"<kbd>E</kbd><span>{it.label}</span>";
            }
            else prompt.hidden = true;
            byId("talkbtn").classList.toggle("ready", it != null || mode == "dialog");
            slotTalk.classList.toggle("active", it != null);

            // Toasts
            toastT -= dt;
            var tEl = byId("toast");
            if (toastT <= 0 && toastQueue.Count > 0)
            {
                var (txt, cls) = toastQueue[0]; toastQueue.RemoveAt(0);
                if (txt.Contains("|"))
                {
                    var parts = txt.Split('|');
                    string a = parts[0], b = parts[1];
                    tEl.innerHTML = "";
                    var sm = document.createElement("small"); sm.textContent = a;
                    var bb = document.createElement("b"); bb.textContent = b;
                    tEl.append(sm, bb);
                }
                else tEl.textContent = txt;
                tEl.className = $"show {cls}";
                toastT = (cls == "big" || cls == "boss" || cls == "secret" || cls == "level" ? 2.6 : 1.8) * (toastQueue.Count > 0 ? 0.55 : 1);
            }
            else if (toastT <= 0) tEl.className = "";

            // Minimap
            drawMap(mctx, mm.width);

            // Quest compass arrow on screen edge
            var arrow = byId("qarrow");
            var qt = questTarget();
            if (qt != null && mode == "play")
            {
                var target = qt.Value;
                double dx = target.Item1 - P.x, dz = target.Item2 - P.z;
                var d = Math.hypot(dx, dz);
                if (d > 8)
                {
                    var ang = Math.atan2(dx, dz) - (camYaw + Math.PI);
                    arrow.hidden = false;
                    arrow.style.setProperty("--qa", -ang); // `${-ang}rad`
                    byId("qdist").textContent = $"{JS.str(Math.round(d))}m";
                }
                else arrow.hidden = true;
            }
            else arrow.hidden = true;
        }

        /** Draws the outdoor map or the current dungeon (only the parts you have seen). */
        public static void drawMap(CanvasRenderingContext2D g, double S)
        {
            g.clearRect(0, 0, S, S);
            void dot(double x, double y, string c, double r = 1.5) { g.fillStyle = c; g.fillRect(x - r, y - r, r * 2, r * 2); }
            Func<double, double, (double, double)> toM;
            if (dungeon != null)
            {
                var d = dungeon;
                var cs = (S * 0.86) / Math.max(d.W, d.H);
                double ox = (S - d.W * cs) / 2, oz = (S - d.H * cs) / 2;
                g.fillStyle = "#0a0b12";
                g.fillRect(0, 0, S, S);
                toM = (x, z) => (ox + ((x - d.ox) / TILE) * cs, oz + ((z - d.oz) / TILE) * cs);
                foreach (var key in d.seen)
                {
                    var rc = key.Split(',').Select((s) => (int)JS.Number(s)).ToArray();
                    int r = rc[0], c = rc[1];
                    var t = r >= 0 && r < d.rows.Count && c >= 0 && c < d.rows[r].Count ? d.rows[r][c] : null; // d.rows[r]?.[c]
                    if (string.IsNullOrEmpty(t)) continue;
                    var solid = d.solidAt(c, r);
                    if (t == "D" && solid) g.fillStyle = "#9a6a3a";
                    else if (solid) g.fillStyle = "#3a3b48";
                    else if (t == "^") g.fillStyle = "#8a4a4a";
                    else g.fillStyle = "#b8b4a8";
                    g.fillRect(ox + c * cs, oz + r * cs, cs + 0.5, cs + 0.5);
                }
                foreach (var k in d.keys) if (k.mesh.visible && d.seen.Contains($"{k.r},{k.c}")) { var (wx, wz) = d.toW(k.c, k.r); var (mx, my) = toM(wx, wz); dot(mx, my, "#ffd23f", 3); }
                foreach (var (x, z) in d.exits) { var (mx, my) = toM(x, z); dot(mx, my, "#7fe3ff", 3); }
                if (d.reward.shard.visible) { var (mx, my) = toM(d.reward.x, d.reward.z); dot(mx, my, "#ff8c1a", 3.5); }
                g.fillStyle = "#ff4a3a";
                foreach (var e in enemies) if (e.state != "dead" && d.seen.Contains($"{d.cell(e.x, e.z).r},{d.cell(e.x, e.z).c}")) { var (mx, my) = toM(e.x, e.z); dot(mx, my, "#ff4a3a", e.T.boss ? 3.5 : 2); }
            }
            else
            {
                g.drawImage(world.minimap, 0, 0, S, S);
                toM = (x, z) => ((x / SIZE + 0.5) * S, (z / SIZE + 0.5) * S);
                var k = S / 150;
                foreach (var e in enemies) if (e.state != "dead") { var (mx, my) = toM(e.x, e.z); dot(mx, my, "#ff4a3a", 1.5 * k); }
                foreach (var n in npcs) { var (mx, my) = toM(n.x, n.z); dot(mx, my, "#ffe14a", 1.5 * k); }
                foreach (var c in chests) if (!c.opened && c.where == "out") { var (mx, my) = toM(c.x, c.z); dot(mx, my, "#c28a3a", 2 * k); }
                foreach (var e in entrances)
                {
                    if (e.d.def.secret && !flags.Contains("secret:boulder")) continue;
                    var (x, y) = toM(e.x, e.z);
                    g.fillStyle = "#111"; g.strokeStyle = "#ddd"; g.lineWidth = 1;
                    g.fillRect(x - 3 * k, y - 3 * k, 6 * k, 6 * k); g.strokeRect(x - 3 * k, y - 3 * k, 6 * k, 6 * k);
                }
                foreach (var l in loreStones) if (flags.Contains($"secret:lore:{JS.str(l.i)}")) { var (mx, my) = toM(l.x, l.z); dot(mx, my, "#7fe3ff", 2 * k); }
                if (flags.Contains("secret:fountain")) { var (mx, my) = toM(FOUNTAIN.x, FOUNTAIN.z); dot(mx, my, "#ff9ce6", 2.5 * k); }
                if (!flags.Contains("gate")) { var (x, y) = toM(GATE.x, GATE.z); g.fillStyle = "#ff7a1a"; g.fillRect(x - 5 * k, y - 1, 10 * k, 2 * k); }
                if (!B.beaten) { var (x, y) = toM(B.x, B.z); g.fillStyle = "#ff8c1a"; g.beginPath(); g.arc(x, y, 3.5 * k, 0, Math.PI * 2); g.fill(); }
            }
            var target = questTarget();
            if (target != null)
            {
                var (x, y) = toM(target.Value.Item1, target.Value.Item2);
                g.strokeStyle = "#ffd23f";
                g.lineWidth = 2;
                g.beginPath();
                g.arc(x, y, (S / 30) + Math.sin(time * 5) * 1.5, 0, Math.PI * 2);
                g.stroke();
            }
            var (px, py) = toM(P.x, P.z);
            var a = S / 150;
            g.save();
            g.translate(px, py);
            g.rotate(-P.face + Math.PI);
            g.fillStyle = "#ffffff";
            g.strokeStyle = "#000";
            g.lineWidth = 1;
            g.beginPath();
            g.moveTo(0, -6 * a); g.lineTo(4 * a, 4 * a); g.lineTo(0, 2 * a); g.lineTo(-4 * a, 4 * a); g.closePath();
            g.fill(); g.stroke();
            g.restore();
        }

        // grim look: a cold, low overcast; a dull ember dusk; a blue-black night
        public static THREE.Color skyDay, skyDusk, skyNight; // set in init_E() (they depend on HERO_X)
        public static THREE.Color skyTopDay, skyTopDusk;
        public static readonly THREE.Color tmpC = new THREE.Color(), tmpC2 = new THREE.Color();
        public static double night = 0;
        static THREE.Color skyU(string name) => ((THREE.Uniform<THREE.Color>)skyMat.uniforms[name]).value; // skyMat.uniforms.<name>.value
        public static void updateSky(double dt)
        {
            dayT = (dayT + dt / DAY_LEN) % 1;
            var fog = scene.fog;
            if (dungeon != null)
            {
                var d = dungeon;
                tmpC.set(d.def.fog);
                scene.background.copy(tmpC);
                fog.color.copy(tmpC);
                fog.near = 8; fog.far = 46;
                sun.intensity = 0;
                hemi.intensity = 0.55;
                hemi.color.set("#8a96c8");
                villageLight.intensity = 0;
                playerLight.position.set(P.x, P.y + 3.2, P.z);
                playerLight.intensity = 26;
                var near = d.torches.OrderBy((t) => Math.hypot(t.x - P.x, t.z - P.z)).ToList(); // slice().sort(...) (stable)
                for (int i = 0; i < torchLights.Count; i++)
                {
                    var l = torchLights[i];
                    var t = i < near.Count ? near[i] : null;
                    if (t == null) { l.intensity = 0; continue; }
                    l.position.set(t.x, t.y, t.z);
                    l.color.set(d.def.torch);
                    l.intensity = 22 + Math.sin(time * 13 + i * 2) * 3 + Math.sin(time * 7.3 + i) * 3;
                }
                foreach (var t in d.torches) t.flame.scale.setScalar(1 + Math.sin(time * 15 + t.x * 3) * 0.15);
                if (fireLight.intensity > 0) fireLight.intensity = Math.max(0, fireLight.intensity - dt * 200);
                skyDome.visible = false;
                scene.environmentIntensity = 0.3;
                PostSettings.vignette = 0.55; // grade.uniforms.uVig.value
                return;
            }
            skyDome.visible = true;
            PostSettings.vignette = 0.38; // grade.uniforms.uVig.value
            fog.near = mode == "intro" ? (HERO_X ? 90 : 150) : HERO_X ? 24 : 55; // grim look: the fog sits close and heavy
            fog.far = mode == "intro" ? (HERO_X ? 330 : 460) : HERO_X ? 112 : 185;
            foreach (var l in torchLights) l.intensity = 0;
            double elev;
            if (dayT < 0.7) elev = Math.sin((dayT / 0.7) * Math.PI);
            else elev = -Math.sin(((dayT - 0.7) / 0.3) * Math.PI);
            var day = THREE.MathUtils.smoothstep(elev, -0.15, 0.2);
            night = 1 - day;
            var dusk = Math.max(0, 1 - Math.abs(elev) * 4) * 0.8;
            tmpC.copy(skyNight).lerp(skyDay, day).lerp(skyDusk, dusk * day + dusk * 0.3 * night);
            scene.background.copy(tmpC);
            scene.fog.color.copy(tmpC);
            skyU("horizon").copy(tmpC);
            skyU("top").set(HERO_X ? "#04060c" : "#06091c").lerp(skyTopDay, day).lerp(skyTopDusk, dusk * 0.4);
            scene.environmentIntensity = 0.18 + 0.4 * day;
            var ang = dayT < 0.7 ? (dayT / 0.7) * Math.PI : ((dayT - 0.7) / 0.3) * Math.PI;
            var dir = new THREE.Vector3(Math.cos(ang), Math.max(0.25, Math.abs(Math.sin(ang))), 0.45).normalize();
            sun.position.set(P.x + dir.x * 70, P.y + dir.y * 70, P.z + dir.z * 70);
            ((THREE.Uniform<THREE.Vector3>)skyMat.uniforms["sunDir"]).value.set(dir.x * (day > 0.3 ? 1 : -1), dir.y, dir.z);
            skyU("sunColor").set(day > 0.3 ? (dusk > 0.3 ? "#ffb070" : "#fff2d0") : "#c8d8ff").multiplyScalar(day > 0.3 ? 1 : 0.35);
            sun.target.position.set(P.x, P.y, P.z);
            if (HERO_X)
            {
                // a weak sun behind cloud, a rust-red last light, a cold moon; the sky light is grey-blue so shadows go cold
                skyU("sunColor").set(day > 0.3 ? (dusk > 0.3 ? "#d9743a" : "#cfc8ba") : "#8fa3cc").multiplyScalar(day > 0.3 ? (dusk > 0.3 ? 0.7 : 0.4) : 0.25);
                var ember = Math.min(1, dusk * 2.2) * day;
                sun.intensity = 0.55 + 1.75 * day + ember * 2.2;
                sun.color.set("#8ea6e6").lerp(tmpC2.set("#efe2cc"), day).lerp(tmpC2.set("#ff8444"), ember * 0.85);
                hemi.intensity = 0.5 + 0.45 * day;
                hemi.color.set("#52649a").lerp(tmpC2.set("#aeb9cc"), day).lerp(tmpC2.set("#9a8090"), ember * 0.8);
                hemi.groundColor.set("#3b352e");
            }
            else
            {
                sun.intensity = 0.3 + 2.4 * day;
                sun.color.set(day > 0.5 ? (dusk > 0.3 ? "#ffc890" : "#fff1d6") : "#9db4ff");
                hemi.intensity = 0.25 + 0.4 * day;
                hemi.color.set(day > 0.5 ? "#d6ecff" : "#4a5a8a");
            }
            villageLight.intensity = night * 80;
            playerLight.position.set(P.x, P.y + 3, P.z);
            playerLight.intensity = mode == "title" ? 0 : HERO_X ? 3.5 + night * 9 : night * 10; // grim look: a faint pool of light keeps the dark hero off the dark ground
            world.setNight(night);
            if (fireLight.intensity > 0) fireLight.intensity = Math.max(0, fireLight.intensity - dt * 200);
        }

        public static readonly THREE.Vector3 camPos = new THREE.Vector3(0, 30, 120);
        public static void updateCamera(double dt)
        {
            if (cine.cam != null)
            {
                // film mode (?debug only): the camera is placed from outside, frame by frame
                var c = cine.cam;
                camera.position.set(c.pos[0], c.pos[1], c.pos[2]);
                camPos.copy(camera.position);
                if (camera.fov != c.fov) { camera.fov = c.fov; camera.updateProjectionMatrix(); }
                camera.lookAt(c.look[0], c.look[1], c.look[2]);
                if (c.focus != null && c.focus != 0) cineLens(c.focus.Value, c.ap ?? 0.00022);
                return;
            }
            if (keys.Contains("ArrowLeft") || keys.Contains("ArrowRight")) tut.looked += dt * 2.2;
            if (keys.Contains("ArrowLeft")) camYaw += dt * 2.2;
            if (keys.Contains("ArrowRight")) camYaw -= dt * 2.2;
            if (keys.Contains("ArrowUp")) camPitch = clamp(camPitch - dt * 0.8, 0.12, 1.1);
            if (keys.Contains("ArrowDown")) camPitch = clamp(camPitch + dt * 0.8, 0.12, 1.1);
            if (mode == "title")
            {
                // Close-up of the hero, framed to the right of the menu
                var hy = World.groundY(SHOW.x, SHOW.z);
                var a = hero.root.rotation.y + 0.2 + Math.sin(time * 0.2) * 0.08;
                var wide = camera.aspect > 1.1;
                var dist0 = wide ? 4.4 : 6.4;
                camPos.set(SHOW.x + Math.sin(a) * dist0, hy + (wide ? 1.65 : 1.5), SHOW.z + Math.cos(a) * dist0);
                camera.position.copy(camPos);
                double fx = SHOW.x - camPos.x, fz = SHOW.z - camPos.z, fl = Math.hypot(fx, fz);
                var off = wide ? 1.2 : 0;
                camera.lookAt(SHOW.x - (-fz / fl) * off, hy + (wide ? 1.3 : 0.1), SHOW.z - (fx / fl) * off);
                return;
            }
            if (mode == "intro")
            {
                introT = (JS.now() - introStart) / 1000;
                var t = Math.min(1, introT / INTRO_LEN);
                var k = t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
                var end = new THREE.Vector3(
                    P.x + Math.sin(camYaw) * Math.cos(camPitch) * camDist,
                    P.y + 1.6 + Math.sin(camPitch) * camDist,
                    P.z + Math.cos(camYaw) * Math.cos(camPitch) * camDist
                );
                var start = new THREE.Vector3(P.x + 45, 70, P.z + 75);
                var pos = start.lerp(end, k);
                pos.y += Math.sin(k * Math.PI) * 12;
                camPos.copy(pos);
                camera.position.copy(pos);
                var look = new THREE.Vector3(0, 0, 10).lerp(new THREE.Vector3(P.x, P.y + 1.6, P.z), k);
                camera.lookAt(look);
                if (introT >= INTRO_LEN) endIntro();
                return;
            }
            var bossFight = !B.beaten && B.state != "sleep";
            var dist = dungeon != null ? Math.min(camDist, 13) + (bossBar.hidden ? 0 : 2) : camDist + (bossFight ? 4 : 0);
            // Dungeons keep a fairly high camera, but walls now push it in (below), so it can sit lower than before.
            var pitch = dungeon != null ? Math.max(camPitch, 0.7) : camPitch;
            // Look a little ahead of where the hero is going, so you see what's coming
            double pvx = dt > 0 ? (P.x - camLead.px) / dt : 0, pvz = dt > 0 ? (P.z - camLead.pz) / dt : 0;
            camLead.px = P.x; camLead.pz = P.z;
            var fast = Math.hypot(pvx, pvz) < 30; // ignore teleports
            camLead.x += ((fast ? pvx : 0) * 0.22 - camLead.x) * Math.min(1, dt * 2.5);
            camLead.z += ((fast ? pvz : 0) * 0.22 - camLead.z) * Math.min(1, dt * 2.5);
            double tx = P.x + camLead.x, ty = P.y + 1.3, tz = P.z + camLead.z;
            var want = new THREE.Vector3(
                tx + Math.sin(camYaw) * Math.cos(pitch) * dist,
                ty + Math.sin(pitch) * dist,
                tz + Math.cos(camYaw) * Math.cos(pitch) * dist
            );
            if (dungeon == null)
            {
                // Pull the camera in if a hill or mountain is between it and the hero
                for (int i = 1; i <= 12; i++)
                {
                    var k = i / 12.0;
                    double sx = tx + (want.x - tx) * k, sy = ty + (want.y - ty) * k, sz = tz + (want.z - tz) * k;
                    if (groundY(sx, sz) > sy - 0.6)
                    {
                        var kk = Math.max(0.25, (i - 1) / 12.0);
                        want.set(tx + (want.x - tx) * kk, ty + (want.y - ty) * kk + 1.2, tz + (want.z - tz) * kk);
                        break;
                    }
                }
            }
            if (dungeon != null)
            {
                // Pull the camera in front of any wall between it and the hero (dungeon walls are 3.2 high).
                const double WALL_TOP = 3.4;
                for (int i = 1; i <= 16; i++)
                {
                    var k = i / 16.0;
                    double sx = tx + (want.x - tx) * k, sy = ty + (want.y - ty) * k, sz = tz + (want.z - tz) * k;
                    if (sy < WALL_TOP && !walkable(sx, sz))
                    {
                        var kk = Math.max(0.2, (i - 1.5) / 16);
                        want.set(tx + (want.x - tx) * kk, Math.max(ty + (want.y - ty) * kk, ty + 1.2), tz + (want.z - tz) * kk);
                        break;
                    }
                }
            }
            want.y = Math.max(want.y, groundY(want.x, want.z) + 1);
            camPos.lerp(want, 1 - Math.exp(-dt * 10));
            camera.position.copy(camPos);
            if (shake > 0)
            {
                camera.position.x += rand(-1, 1) * shake * 0.35;
                camera.position.y += rand(-1, 1) * shake * 0.35;
                shake = Math.max(0, shake - dt * 1.8);
            }
            camera.lookAt(tx, ty, tz);
            // trees between the camera and the hero (or a boss) go see-through
            seeHero.set(tx, ty - 0.4, tz);
            world.setSeeThrough(seeHero, camera.position);
        }
        public static readonly THREE.Vector3 seeHero = new THREE.Vector3();
        public class CamLead { public double x, z, px, pz; }
        public static readonly CamLead camLead = new CamLead { x = 0, z = 0, px = 0, pz = 0 };
    }
}
