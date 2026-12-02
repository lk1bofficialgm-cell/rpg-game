// Port of src/main.ts lines 3307–3530 (part D): click to move / click to attack (raycast onto the ground plane), the camera
// controls (camYaw, camPitch, camDist, camSens) and every keyboard / mouse / pointer / wheel / touch-stick / action-button
// listener. The listener registrations are in init_D_input(), called from init_D() (D_Menus.cs) in TS order.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using static Embervale.Fx;

namespace Embervale
{
    public static partial class Game
    {
        // =====================================================================
        // Click to move, click to attack (mouse). Hold the button to keep walking or swinging.
        // Shift + click attacks in place. Keyboard and touch still work and take over.
        // =====================================================================
        public static THREE.Raycaster ray = new THREE.Raycaster();
        public static THREE.Vector2 ndc = new THREE.Vector2();
        public static THREE.Plane groundPlane = new THREE.Plane(new THREE.Vector3(0, 1, 0), 0);
        public static THREE.Vector3 hitV = new THREE.Vector3();
        public static bool mouseHeld = false; public static double mouseX = 0, mouseY = 0;
        public static XZ moveTarget = null;
        /// <summary>TS `Enemy | 'boss' | null`: an Enemy, the string "boss", or null.</summary>
        public static object attackTarget = null;
        public static Spot spotTarget = null;
        public static bool pendingAttack = false;
        public static THREE.MeshBasicMaterial clickMat; // set in init_D_input()
        public static THREE.Mesh clickRing;
        public static void clearClick() { moveTarget = null; attackTarget = null; spotTarget = null; pendingAttack = false; }
        public static XZ groundAt(double cx, double cy)
        {
            var r = canvas.getBoundingClientRect();
            ndc.set(((cx - r.left) / r.width) * 2 - 1, -((cy - r.top) / r.height) * 2 + 1);
            ray.setFromCamera(ndc, camera);
            groundPlane.constant = -P.y;
            return ray.ray.intersectPlane(groundPlane, hitV) != null ? new XZ { x = hitV.x, z = hitV.z } : null;
        }
        /// <summary>Returns an Enemy, the string "boss", or null.</summary>
        public static object enemyAt(double cx, double cy)
        {
            if (dungeon == null && !B.beaten && B.state != "sleep" && B.state != "dead")
            {
                var (bsx, bsy, bvis) = project(B.x, B.y + 3, B.z);
                if (bvis && Math.hypot(bsx - cx, bsy - cy) < 90) return "boss";
            }
            Enemy best = null; double bd = 48;
            foreach (var e in enemies)
            {
                if (e.state == "dead") continue;
                var (sx, sy, vis) = project(e.x, e.y + 0.9, e.z);
                var d = Math.hypot(sx - cx, sy - cy);
                if (vis && d < bd) { bd = d; best = e; }
            }
            return best;
        }
        public static void clickAt(double cx, double cy, bool fresh)
        {
            var en = enemyAt(cx, cy);
            if (en != null && (fresh || moveTarget == null)) { attackTarget = en; moveTarget = null; spotTarget = null; if (fresh) pendingAttack = true; return; }
            if (!fresh && attackTarget != null) return; // holding on an enemy keeps fighting it
            var g = groundAt(cx, cy);
            if (g == null) return;
            attackTarget = null;
            moveTarget = g;
            if (fresh)
            {
                spotTarget = spots().FirstOrDefault((s) => Math.hypot(s.x - g.x, s.z - g.z) < 2.4) ?? null;
                clickRing.position.set(g.x, groundY(g.x, g.z) + 0.06, g.z);
                clickRing.scale.setScalar(1);
                clickMat.opacity = 0.9;
            }
        }
        // PORT: `t === 'boss'` → the target object is the string "boss"
        public static double clickReach(object t) => ("boss".Equals(t) ? 4.4 : 2.1 + ((Enemy)t).T.r);
        public static (double, double) targetPos(object t) => ("boss".Equals(t) ? (B.x, B.z) : (((Enemy)t).x, ((Enemy)t).z));
        public static (double, double) clickDir()
        {
            if (attackTarget != null)
            {
                var (tx, tz) = targetPos(attackTarget);
                double dx = tx - P.x, dz = tz - P.z, d = Math.hypot(dx, dz);
                return d <= clickReach(attackTarget) ? (0, 0) : (dx / d, dz / d);
            }
            if (moveTarget != null)
            {
                double dx = moveTarget.x - P.x, dz = moveTarget.z - P.z, d = Math.hypot(dx, dz);
                if (d < 0.35) { moveTarget = null; return (0, 0); }
                return (dx / d, dz / d);
            }
            return (0, 0);
        }
        public static void updateClickControl()
        {
            clickMat.opacity = Math.max(0, clickMat.opacity - 0.03);
            clickRing.scale.multiplyScalar(1.015);
            if (mode != "play" || P.state == "dead") return;
            if (mouseHeld && attackTarget == null) clickAt(mouseX, mouseY, false);
            if (attackTarget != null)
            {
                var gone = "boss".Equals(attackTarget) ? B.beaten || B.state == "dead" || B.state == "sleep" : ((Enemy)attackTarget).state == "dead" || !enemies.Contains((Enemy)attackTarget);
                if (gone) { attackTarget = null; return; }
                var (tx, tz) = targetPos(attackTarget);
                if (Math.hypot(tx - P.x, tz - P.z) <= clickReach(attackTarget))
                {
                    if (P.state == "idle") P.face = Math.atan2(tx - P.x, tz - P.z);
                    if ((pendingAttack || mouseHeld) && (P.state == "idle" || P.state == "attack")) { attack(); pendingAttack = false; }
                }
            }
            if (spotTarget != null && Math.hypot(spotTarget.x - P.x, spotTarget.z - P.z) < (spotTarget.r ?? 2.9) - 0.4)
            {
                spotTarget = null;
                moveTarget = null;
                interact();
            }
        }

        // =====================================================================
        // Input wiring
        // =====================================================================
        // Top-down action-RPG camera: high and angled. Wheel zooms, right-drag still turns it.
        public static double camYaw = 0, camPitch = 0.7, camDist = 11.5, camSens = 1; // lower and closer: the hero and the world fill the screen

        /// <summary>TS `{ id: number; x: number; y: number }`</summary>
        public class DragState { public double id, x, y; }
        public static DragState drag = null;
        public static void endDrag(Event e) { if (drag?.id == e.pointerId) drag = null; }

        // Touch joystick: it appears wherever your left thumb lands (anywhere in the lower left), so you never miss it
        public static HTMLElement stickEl, knob, stickZone; // set in init_D_input()
        public static double stickId = -1, sx0 = 0, sy0 = 0;
        public static void stickStart(Event e, bool floating)
        {
            audioStart();
            stickId = e.pointerId;
            e.currentTarget.setPointerCapture(e.pointerId);
            if (floating)
            {
                sx0 = e.clientX; sy0 = e.clientY;
                stickEl.style.left = $"{JS.str(sx0 - stickEl.offsetWidth / 2)}px";
                stickEl.style.top = $"{JS.str(sy0 - stickEl.offsetHeight / 2)}px";
                stickEl.style.bottom = "auto";
            }
            else
            {
                var r = stickEl.getBoundingClientRect();
                sx0 = r.left + r.width / 2; sy0 = r.top + r.height / 2;
            }
            stickEl.classList.add("live");
            moveStick(e);
        }
        public static void moveStick(Event e)
        {
            if (e.pointerId != stickId) return;
            double dx = e.clientX - sx0, dy = e.clientY - sy0;
            double l = Math.hypot(dx, dy), max = 48;
            if (l > max) { dx = (dx / l) * max; dy = (dy / l) * max; }
            knob.style.transform = $"translate({JS.str(dx)}px, {JS.str(dy)}px)";
            // small dead zone so a resting thumb doesn't drift
            var k = l < 6 ? 0 : 1;
            stick.x = (dx / max) * k; stick.y = (dy / max) * k;
        }
        public static void stickEnd(Event e)
        {
            if (e.pointerId != stickId) return;
            stickId = -1; stick.x = stick.y = 0; knob.style.transform = "";
            stickEl.classList.remove("live");
            stickEl.style.left = ""; stickEl.style.top = ""; stickEl.style.bottom = "";
        }
        public static Dictionary<string, Action> ACTIONS; // set in init_D_input()

        /// <summary>Start-up statements of TS 3307–3530, in order. Called from init_D().</summary>
        static void init_D_input()
        {
            clickMat = new THREE.MeshBasicMaterial(new THREE.MaterialParameters { color = new THREE.Color("#ffe08a").multiplyScalar(2), transparent = true, opacity = 0, depthWrite = false, toneMapped = false });
            clickRing = new THREE.Mesh(new THREE.RingGeometry(0.35, 0.52, 28).rotateX(-Math.PI / 2), clickMat);
            scene.add(clickRing);

            window.addEventListener("keydown", (Event e) =>
            {
                // Typing in a text box (player name, party code) or moving a slider is not a game command.
                var field = e.target is HTMLInputElement || e.target is HTMLSelectElement;
                if (field && e.code != "Escape") return;
                // Tab opens the journal while you play; inside a menu it moves keyboard focus like anywhere else.
                var menuTabKey = e.code == "Tab" && mode != "play" && mode != "intro";
                if (new[] { "Space", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "Tab" }.Contains(e.code) && !menuTabKey) e.preventDefault();
                if (menuTabKey) return;
                keys.Add(e.code);
                if (e.repeat) return;
                audioStart();
                if (mode == "intro") { endIntro(); return; }
                if (e.code == "KeyM") { toast(toggleMute() ? "Sound off" : "Sound on"); return; }
                if (e.code == "Escape" && mode == "shop") { closeShop(); return; }
                if ((e.code == "KeyI" || e.code == "KeyB") && (mode == "play" || mode == "menu") && !e.repeat) { openBag(); return; }
                if ((e.code == "Escape" || e.code == "KeyP" || e.code == "Tab") && (mode == "play" || mode == "menu"))
                {
                    if (mode == "menu") closeMenu(); else openMenu(e.code == "Tab" ? "journal" : menuTab);
                    return;
                }
                if (mode == "dialog" && dlg != null)
                {
                    var n = dlg.d.choices?.Count ?? 0;
                    var choosing = n != 0 && dlg.i == dlg.d.lines.Count - 1 && dlg.shown >= dlg.d.lines[(int)dlg.i].Length;
                    if (choosing && (e.code == "KeyW" || e.code == "ArrowUp")) { dlg.sel = (dlg.sel + n - 1) % n; renderChoices(); return; }
                    if (choosing && (e.code == "KeyS" || e.code == "ArrowDown")) { dlg.sel = (dlg.sel + 1) % n; renderChoices(); return; }
                    if (choosing && Regex.IsMatch(e.code, "^Digit[1-9]$")) { var k = (int)JS.Number(e.code.Substring(5)) - 1; if (k < n) choose(k); return; }
                    if (new[] { "KeyE", "Enter", "Space", "KeyJ" }.Contains(e.code)) advance();
                    if (e.code == "Escape" && dlg.d.choices == null) closeDialog();
                    return;
                }
                if (mode != "play") return;
                if (e.code == "KeyJ") attack();
                else if (e.code == "Space" || e.code == "KeyK") roll();
                else if (e.code == "KeyF" || e.code == "KeyL") fire();
                else if (e.code == "KeyR" || e.code == "Digit1") drinkPotion();
                else if (e.code == "Digit2") useSkill("whirl");
                else if (e.code == "Digit3") useSkill("cry");
                else if (e.code == "Digit4") useSkill("charge");
                else if (e.code == "KeyE" || e.code == "Enter") interact();
            });
            window.addEventListener("keyup", (Event e) => keys.Remove(e.code));
            window.addEventListener("blur", () => keys.Clear());

            canvas.addEventListener("contextmenu", (Event e) => e.preventDefault());
            canvas.addEventListener("pointerdown", (Event e) =>
            {
                audioStart();
                if (mode == "intro") { endIntro(); return; }
                if (mode == "dialog") { advance(); return; }
                if (e.pointerType == "mouse" && e.button == 0)
                {
                    if (mode != "play") return;
                    mouseHeld = true; mouseX = e.clientX; mouseY = e.clientY;
                    if (e.shiftKey) { clearClick(); attack(); } else clickAt(e.clientX, e.clientY, true);
                    return;
                }
                drag = new DragState { id = e.pointerId, x = e.clientX, y = e.clientY };
                canvas.setPointerCapture(e.pointerId);
            });
            canvas.addEventListener("pointermove", (Event e) =>
            {
                if (e.pointerType == "mouse")
                {
                    mouseX = e.clientX; mouseY = e.clientY;
                    canvas.style.cursor = mode == "play" && enemyAt(mouseX, mouseY) != null ? "crosshair" : "";
                }
                if (drag == null || drag.id != e.pointerId) return;
                camYaw -= (e.clientX - drag.x) * 0.006 * camSens;
                tut.looked += Math.abs(e.clientX - drag.x) * 0.006;
                camPitch = clamp(camPitch + (e.clientY - drag.y) * 0.004 * camSens, 0.12, 1.1);
                drag.x = e.clientX; drag.y = e.clientY;
            });
            canvas.addEventListener("pointerup", endDrag);
            window.addEventListener("pointerup", (Event e) => { if (e.pointerType == "mouse" && e.button == 0) mouseHeld = false; });
            canvas.addEventListener("pointercancel", endDrag);
            // PORT: `{ passive: true }` has no counterpart (wheel events here never scroll the page)
            canvas.addEventListener("wheel", (Event e) => { camDist = clamp(camDist + e.deltaY * 0.01, 6, 22); });
            dlgEl.addEventListener("pointerdown", () => { if (dlg?.d.choices == null || dlg.i < dlg.d.lines.Count - 1) advance(); });

            // Touch joystick
            stickEl = byId("stick"); knob = byId("knob"); stickZone = byId("stickzone");
            stickEl.addEventListener("pointerdown", (Event e) => stickStart(e, false));
            stickZone.addEventListener("pointerdown", (Event e) => stickStart(e, true));
            foreach (var el in new[] { stickEl, stickZone })
            {
                el.addEventListener("pointermove", moveStick);
                el.addEventListener("pointerup", stickEnd);
                el.addEventListener("pointercancel", stickEnd);
            }
            ACTIONS = new Dictionary<string, Action>
            {
                ["attack"] = attack, ["roll"] = roll, ["fire"] = fire, ["potion"] = drinkPotion, ["talk"] = () => { if (mode == "dialog") advance(); else interact(); },
                ["whirl"] = () => useSkill("whirl"), ["cry"] = () => useSkill("cry"), ["charge"] = () => useSkill("charge"),
            };
            foreach (var blockBtn in new[] { byId("blockbtn"), byId("blockslot") })
            {
                blockBtn.addEventListener("pointerdown", (Event e) => { e.preventDefault(); e.stopPropagation(); blockBtn.setPointerCapture(e.pointerId); blockHeld = true; });
                foreach (var ev in new[] { "pointerup", "pointercancel", "lostpointercapture" }) blockBtn.addEventListener(ev, () => { blockHeld = false; });
            }
            document.querySelectorAll("[data-act]").ForEach((b) =>
            {
                b.addEventListener("pointerdown", (Event e) => { e.preventDefault(); e.stopPropagation(); audioStart(); ACTIONS[b.dataset["act"]](); });
            });
        }
    }
}
