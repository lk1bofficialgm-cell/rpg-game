// Port of main.ts lines 1270-1699 (Player actions and update: attack, combos, skills, roll, fireballs, potions,
// parry, enemy arrows and firebolts, hurtPlayer, moveDir, updatePlayer, pushOut, animateHero).
using System;
using System.Collections.Generic;
using System.Linq;
using static Embervale.World;
using static Embervale.Fx;
using static Embervale.Swords;

namespace Embervale
{
    public static partial class Game
    {
        // =====================================================================
        // Player actions and update
        // =====================================================================
        /// <summary>TS `{ x: number; z: number; r: number }` (the targets nearestEnemy looks at).</summary>
        public class NearTarget { public double x, z, r; }
        public static NearTarget nearestEnemy(double range, double cone = -1)
        {
            NearTarget best = null; double bd = range;
            double fx = Math.sin(P.face), fz = Math.cos(P.face);
            List<NearTarget> targets = enemies.Where((e) => e.state != "dead").Select((e) => new NearTarget { x = e.x, z = e.z, r = 0 }).ToList();
            if (!B.beaten && B.state != "sleep" && B.state != "dead") targets.Add(new NearTarget { x = B.x, z = B.z, r = 2 });
            foreach (var t in targets)
            {
                double dx = t.x - P.x, dz = t.z - P.z, d = Math.hypot(dx, dz) - t.r;
                if (d < bd && (cone < -0.99 || (dx * fx + dz * fz) / (d + t.r != 0 ? d + t.r : 1) > cone)) { bd = d; best = t; }
            }
            return best;
        }

        public static void attack()
        {
            if (mode != "play" || P.state == "dead" || P.state == "roll" || P.state == "hurt") return;
            if (P.state == "attack") { if (P.t > 0.12) P.queued = true; return; }
            P.combo = time - P.lastAttack < 0.5 ? (P.combo + 1) % 3 : 0;
            startSwing();
        }
        public static void startSwing()
        {
            tut.swings++;
            P.state = "attack";
            P.t = 0;
            P.queued = false;
            P.hitDone = false;
            var t = nearestEnemy(4.5);
            if (t != null) P.face = Math.atan2(t.x - P.x, t.z - P.z);
            heroK.play(P.combo == 2 ? "Spin" : "Slash", new PlayOpts { restart = true, once = true, speed = (P.combo == 2 ? 2.6 : 2.8) * atkSpeed(), fade = 0.06 });
            sfx.swing();
        }
        public static void swingHit()
        {
            double fx = Math.sin(P.face), fz = Math.cos(P.face);
            var mult = (P.combo == 2 ? 1.6 : 1) * (whirlT > 0 ? 1.4 : 1);
            var spin = P.combo == 2;
            var reach = spin ? (G.powers.Contains("ironGrip") || whirlT > 0 ? 4.6 : 3.0) : 2.5;
            bool any = false, big = spin, killed = false; int hits = 0;
            Enemy firstHit = null;
            foreach (var e in enemies)
            {
                if (e.state == "dead") continue;
                double dx = e.x - P.x, dz = e.z - P.z, d = Math.hypot(dx, dz);
                if (d < reach + e.T.r && (spin || (dx * fx + dz * fz) / (d != 0 ? d : 1) > 0.2 || d < 1))
                {
                    var crit = Math.random() < critChance();
                    var dmg = Math.round(atk() * mult * rand(0.9, 1.1) * (crit ? critMult() : 1));
                    firstHit ??= e;
                    damageEnemy(e, dmg, crit, dx, dz, P.combo == 2 ? 11 : 7);
                    any = true; hits++;
                    if (crit) { big = true; if (G.powers.Contains("whisperfang")) P.mp = Math.min(P.maxMp, P.mp + 4); }
                    if (e.state == "dead") killed = true;
                }
            }
            if (!B.beaten)
            {
                double dx = B.x - P.x, dz = B.z - P.z, d = Math.hypot(dx, dz);
                if (d < reach + 2.2 && (spin || (dx * fx + dz * fz) / (d != 0 ? d : 1) > 0.2))
                {
                    var crit = Math.random() < critChance();
                    damageBoss(Math.round(atk() * mult * rand(0.9, 1.1) * (crit ? critMult() : 1)), crit);
                    any = true; hits++;
                }
            }
            if (hitSecrets(P.x + fx * 2.2, P.z + fz * 2.2, 1.4, false)) any = true;
            // Hit-stop: a tiny freeze sells the impact. Bigger moments freeze a little longer.
            if (hits != 0 && G.lifeOnHit != 0) P.hp = Math.min(P.maxHp, P.hp + G.lifeOnHit * hits);
            if (firstHit != null && G.powers.Contains("emberfall") && Math.random() < 0.2) emberBurst(firstHit.x, firstHit.z);
            if (any)
            {
                sfx.hit();
                freeze = killed ? 0.11 : big ? 0.08 : 0.05;
                shake = Math.max(shake, killed ? 0.35 : spin ? 0.3 : big ? 0.22 : 0.15);
            }
        }
        /// <param name="id">SkillId: "whirl" | "cry" | "charge"</param>
        public static void useSkill(string id)
        {
            if (mode != "play" || P.state == "dead" || P.state == "roll" || P.state == "hurt") return;
            var sk = SKILLS[id];
            if (skillCd[id] > 0) { floatText($"{sk.name}: {JS.toFixed(skillCd[id], 1)}s", P.x, P.y + 2.4, P.z, "info"); return; }
            if (P.mp < sk.mp) { floatText("Not enough MP", P.x, P.y + 2.4, P.z, "info"); return; }
            P.mp -= sk.mp;
            skillCd[id] = sk.cd;
            if (id == "whirl")
            {
                whirlT = 0.9;
                P.combo = 2;
                startSwing();
                sparks.ring(P.x, P.y + 0.6, P.z, "#e8c8ff", 36, 8, 0.12, 0.45);
            }
            else if (id == "cry")
            {
                warCryT = 8;
                P.state = "cast"; P.t = 0;
                heroK.play("WarCry", new PlayOpts { restart = true, once = true, speed = 2, fade = 0.08 });
                sfx.roar();
                shake = Math.max(shake, 0.3);
                floatText("WAR CRY", P.x, P.y + 2.8, P.z, "crit");
                sparks.ring(P.x, P.y + 0.3, P.z, "#ff8a5a", 48, 8, 0.16, 0.8);
            }
            else
            {
                var t = nearestEnemy(14, 0.3);
                if (t != null) P.face = Math.atan2(t.x - P.x, t.z - P.z);
                P.rollX = Math.sin(P.face); P.rollZ = Math.cos(P.face);
                P.state = "roll"; P.t = 0; P.iframes = 0.5;
                chargeT = 0.45;
                chargeHit.Clear();
                if (heroK.has("Charge")) heroK.play("Charge", new PlayOpts { restart = true, once = true, speed = 3.2, fade = 0.05 });
                sfx.roll();
                dust.burst(P.x, P.y + 0.2, P.z, "#c8b48a", 14, 3, 0.18, 0.6, -1, 1);
            }
        }
        public static void updateSkills(double dt)
        {
            foreach (var k in skillCd.Keys.ToList()) skillCd[k] = Math.max(0, skillCd[k] - dt);
            whirlT = Math.max(0, whirlT - dt);
            warCryT = Math.max(0, warCryT - dt);
            tickBuffs(dt);
            if (chargeT > 0)
            {
                chargeT -= dt;
                foreach (var e in enemies)
                {
                    if (e.state == "dead" || chargeHit.Contains(e) || Math.hypot(e.x - P.x, e.z - P.z) > 1.9 + e.T.r) continue;
                    chargeHit.Add(e);
                    var crit = Math.random() < critChance();
                    damageEnemy(e, Math.round(atk() * 1.5 * (crit ? critMult() : 1)), crit, e.x - P.x, e.z - P.z, 13);
                    freeze = Math.max(freeze, 0.05);
                    shake = Math.max(shake, 0.25);
                    sfx.hit();
                }
                if (!B.beaten && !chargeHit.Contains(B) && B.state != "sleep" && B.state != "dead" && Math.hypot(B.x - P.x, B.z - P.z) < 3.5)
                {
                    chargeHit.Add(B);
                    damageBoss(Math.round(atk() * 1.5), false);
                }
            }
        }
        public static void roll()
        {
            double cost = G.powers.Contains("galeborn") ? 0 : 22;
            if (mode != "play" || P.state == "dead" || P.state == "roll" || P.st < cost) return;
            var (ix, iz) = moveDir();
            var l = Math.hypot(ix, iz);
            if (l > 0.1) { P.rollX = ix / l; P.rollZ = iz / l; } else { P.rollX = Math.sin(P.face); P.rollZ = Math.cos(P.face); }
            P.face = Math.atan2(P.rollX, P.rollZ);
            P.st -= cost;
            P.stDelay = 0.6;
            P.state = "roll";
            P.t = 0;
            P.iframes = 0.42;
            tut.defended = true;
            if (heroK.has("Roll")) heroK.play("Roll", new PlayOpts { restart = true, once = true, speed = 3, fade = 0.05 });
            sfx.roll();
            dust.burst(P.x, P.y + 0.2, P.z, "#c8b48a", 8, 2, 0.15, 0.5, -1, 1);
        }
        public class Fireball { public THREE.Mesh mesh; public double x, y, z, vx, vz, life; }
        public static List<Fireball> fireballs = new List<Fireball>();
        public static THREE.MeshBasicMaterial fireMat;
        public static void fire()
        {
            if (mode != "play" || P.state == "dead" || P.state == "roll" || P.castCd > 0) return;
            if (P.mp < 12) { floatText("Not enough MP", P.x, P.y + 2.4, P.z, "info"); return; }
            P.mp -= 12;
            P.castCd = 0.55;
            var t = nearestEnemy(22, 0.5);
            if (t != null) P.face = Math.atan2(t.x - P.x, t.z - P.z);
            P.state = "cast";
            P.t = 0;
            heroK.play("WarCry", new PlayOpts { restart = true, once = true, speed = 3, fade = 0.08 });
            double fx = Math.sin(P.face), fz = Math.cos(P.face);
            var mesh = new THREE.Mesh(new THREE.IcosahedronGeometry(0.35, 1), fireMat);
            scene.add(mesh);
            fireballs.Add(new Fireball { mesh = mesh, x = P.x + fx, y = P.y + 1.3, z = P.z + fz, vx = fx * 20, vz = fz * 20, life = 1.4 });
            sfx.fire();
        }
        public static void explode(Fireball f)
        {
            scene.remove(f.mesh);
            sfx.boom();
            shake = Math.max(shake, 0.3);
            sparks.burst(f.x, f.y, f.z, "#ff8c1a", 40, 9, 0.16, 0.6);
            sparks.burst(f.x, f.y, f.z, "#ffe08a", 20, 5, 0.1, 0.4);
            dust.burst(f.x, f.y, f.z, "#444444", 10, 3, 0.25, 0.9, -1, 2);
            fireLight.position.set(f.x, f.y + 1, f.z);
            fireLight.intensity = 60;
            var dmgBase = atk() * 2.2 * (1 + G.fire / 100);
            double wide = G.powers.Contains("cinderCrown") ? 2 : 1;
            if (wide > 1) sparks.ring(f.x, f.y, f.z, "#ff8c1a", 40, 9, 0.14, 0.5);
            foreach (var e in enemies)
            {
                if (e.state == "dead") continue;
                var d = Math.hypot(e.x - f.x, e.z - f.z);
                if (d < 3 * wide) damageEnemy(e, Math.round(dmgBase * rand(0.9, 1.1)), false, e.x - f.x, e.z - f.z, 10);
            }
            if (dungeon == null && !B.beaten && Math.hypot(B.x - f.x, B.z - f.z) < 3.6 * wide) damageBoss(Math.round(dmgBase * rand(0.9, 1.1)), false);
            hitSecrets(f.x, f.z, 2.6, true);
        }
        public static void drinkPotion()
        {
            if (mode != "play" || P.state == "dead") return;
            if (P.potions <= 0) { floatText("No potions!", P.x, P.y + 2.4, P.z, "info"); return; }
            if (P.hp >= P.maxHp) { floatText("HP is full", P.x, P.y + 2.4, P.z, "info"); return; }
            P.potions--;
            var heal = Math.round(P.maxHp * 0.45);
            P.hp = Math.min(P.maxHp, P.hp + heal);
            floatText($"+{JS.str(heal)}", P.x, P.y + 2.2, P.z, "heal");
            sparks.burst(P.x, P.y + 1, P.z, "#5dff8a", 26, 3, 0.1, 0.9, -1, 3);
            sfx.heal();
        }
        // Raise your shield just before a melee hit lands (within this many seconds) to parry it.
        public const double PARRY_WINDOW = 0.3;
        public static void parry(Enemy src, double fx, double fz)
        {
            floatText("PARRY!", P.x, P.y + 2.7, P.z, "crit");
            sfx.clang();
            sparks.burst(P.x + fx * 0.9, P.y + 1.3, P.z + fz * 0.9, "#ffe08a", 34, 8, 0.1, 0.45);
            sparks.ring(P.x + fx * 0.9, P.y + 1.2, P.z + fz * 0.9, "#fff3b0", 18, 3, 0.08, 0.3);
            freeze = 0.12;
            shake = Math.max(shake, 0.25);
            P.st = Math.min(P.maxSt, P.st + 15); // a clean parry gives stamina back
            P.kbx = -fx * 2; P.kbz = -fz * 2;
            tut.defended = true;
            // Stagger the attacker: a free window to hit back (bosses recover faster).
            src.state = "hurt";
            src.t = src.T.boss ? -0.35 : -0.9;
            src.cdLeft = 0;
            var d0 = Math.hypot(src.x - P.x, src.z - P.z);
            var d = d0 != 0 ? d0 : 1;
            src.kbx = ((src.x - P.x) / d) * 6; src.kbz = ((src.z - P.z) / d) * 6;
            src.flash = 0.2;
        }
        public static double lastHurtT = -99;
        // ---------- Arrows and firebolts from ranged monsters ----------
        public class Shot { public THREE.Object3D mesh; public double vx, vz, vy, t, dmg; public Enemy src; }
        public static List<Shot> shots = new List<Shot>();
        public static THREE.MeshStandardMaterial arrowMat;
        public static THREE.MeshBasicMaterial boltMat;
        public static void shoot(Enemy e, EType T)
        {
            var fire = T.ranged == "fire";
            double speed = fire ? 11 : 17;
            var sy = e.y + (fire ? 1.0 : 1.1);
            // aim a little ahead of where the hero is running
            double tx = P.x, tz = P.z;
            double dx = tx - e.x, dz = tz - e.z, d0 = Math.hypot(dx, dz), d = d0 != 0 ? d0 : 1;
            THREE.Object3D mesh;
            if (fire) mesh = new THREE.Mesh(new THREE.IcosahedronGeometry(0.18, 0), boltMat);
            else { var g = new THREE.Group(); var shaft = new THREE.Mesh(new THREE.CylinderGeometry(0.02, 0.02, 0.8, 4), arrowMat); shaft.rotation.x = Math.PI / 2; g.add(shaft); mesh = g; }
            mesh.position.set(e.x + (dx / d) * 0.6, sy, e.z + (dz / d) * 0.6);
            mesh.rotation.y = Math.atan2(dx, dz);
            scene.add(mesh);
            shots.Add(new Shot { mesh = mesh, vx = (dx / d) * speed, vz = (dz / d) * speed, vy = ((P.y + 1.0) - sy) / (d / speed), t = 0, dmg = T.dmg, src = e });
            sfx.swing();
        }
        public static void updateShots(double dt)
        {
            for (int i = shots.Count - 1; i >= 0; i--)
            {
                var s = shots[i];
                s.t += dt;
                s.mesh.position.x += s.vx * dt; s.mesh.position.z += s.vz * dt; s.mesh.position.y += s.vy * dt;
                if (s.mesh is THREE.Mesh) s.mesh.rotation.x += dt * 9; // firebolts tumble
                var hit = P.state != "dead" && Math.hypot(P.x - s.mesh.position.x, P.z - s.mesh.position.z) < 0.75;
                if (hit) hurtPlayer(s.dmg, s.mesh.position.x - s.vx * 0.05, s.mesh.position.z - s.vz * 0.05, 4, s.src);
                if (hit || s.t > 1.6 || !walkable(s.mesh.position.x, s.mesh.position.z))
                {
                    sparks.burst(s.mesh.position.x, s.mesh.position.y, s.mesh.position.z, s.mesh is THREE.Mesh ? "#ffb347" : "#c8b08a", 8, 3, 0.06, 0.3);
                    scene.remove(s.mesh); shots.RemoveAt(i);
                }
            }
        }

        public static void hurtPlayer(double dmg, double sx, double sz, double kb = 8, Enemy src = null)
        {
            if (cine.manual) return; // film mode: the hero is never hit, so he never flinches or blinks
            if (P.iframes > 0 || P.state == "dead" || mode != "play") return;
            lastHurtT = time;
            dmg = Math.max(1, Math.round(dmg * dmgScale * (1 - armorCut())));
            if (P.blocking && P.state == "idle")
            {
                double fx = Math.sin(P.face), fz = Math.cos(P.face);
                double bdx = sx - P.x, bdz = sz - P.z, bd0 = Math.hypot(bdx, bdz), bd = bd0 != 0 ? bd0 : 1;
                if (src != null && (bdx * fx + bdz * fz) / bd > 0.15 && time - P.blockStart < PARRY_WINDOW + (G.powers.Contains("stoneskin") ? 0.15 : 0)) { parry(src, fx, fz); return; }
                if ((bdx * fx + bdz * fz) / bd > 0.15)
                {
                    if (!G.powers.Contains("stoneskin")) P.st = Math.max(0, P.st - (10 + dmg * 0.6));
                    P.stDelay = 0.9;
                    sfx.clang();
                    sparks.burst(P.x + fx * 0.8, P.y + 1.3, P.z + fz * 0.8, "#ffd23f", 18, 6, 0.08, 0.35);
                    floatText("Blocked", P.x, P.y + 2.6, P.z, "info");
                    P.kbx = -fx * 4; P.kbz = -fz * 4;
                    shake = Math.max(shake, 0.15);
                    dmg = Math.round(dmg * 0.15);
                    if (dmg <= 0) return;
                    // A blocked hit that would kill you falls through to the normal hit below,
                    // so death gets the same sound, red flash and knockback.
                    if (P.hp - dmg > 0)
                    {
                        P.hp -= dmg;
                        floatText(JS.str(dmg), P.x, P.y + 2.2, P.z, "hurt");
                        return;
                    }
                }
            }
            P.hp -= dmg;
            P.iframes = 0.6;
            shake = Math.max(shake, 0.35);
            floatText(JS.str(dmg), P.x, P.y + 2.2, P.z, "hurt");
            sparks.burst(P.x, P.y + 1, P.z, "#ff4040", 12, 5, 0.09, 0.4);
            hurtFlash();
            sfx.hurt();
            double dx = P.x - sx, dz = P.z - sz, d0 = Math.hypot(dx, dz), d = d0 != 0 ? d0 : 1;
            P.kbx = (dx / d) * kb; P.kbz = (dz / d) * kb;
            if (P.hp <= 0)
            {
                P.hp = 0;
                P.state = "dead";
                P.t = 0;
                Engine.setTimeout(() => showDeath(), 1800);
            }
            else if (P.state != "roll") { P.state = "hurt"; P.t = 0; }
        }

        // Input direction in world space (from keys + joystick, relative to camera)
        public static HashSet<string> keys = new HashSet<string>();
        public static bool blockHeld = false;
        /// <summary>TS `{ x: 0, y: 0 }` (the on-screen joystick).</summary>
        public class StickState { public double x, y; }
        public static StickState stick = new StickState { x = 0, y = 0 };
        public static (double, double) moveDir()
        {
            double f = 0, r = 0;
            if (keys.Contains("KeyW")) f += 1;
            if (keys.Contains("KeyS")) f -= 1;
            if (keys.Contains("KeyA")) r -= 1;
            if (keys.Contains("KeyD")) r += 1;
            f += -stick.y; r += stick.x;
            if (Math.abs(f) + Math.abs(r) > 0.05) { moveTarget = null; attackTarget = null; spotTarget = null; }
            else if (moveTarget != null || attackTarget != null) return clickDir();
            var l = Math.hypot(f, r);
            if (l > 1) { f /= l; r /= l; }
            double sy = Math.sin(camYaw), cy = Math.cos(camYaw);
            return (-sy * f + cy * r, -cy * f - sy * r);
        }

        public static void updatePlayer(double dt)
        {
            P.t += dt;
            P.iframes = Math.max(0, P.iframes - dt);
            P.castCd = Math.max(0, P.castCd - dt);
            P.stDelay -= dt;
            if (P.stDelay <= 0 && P.state != "roll") P.st = Math.min(P.maxSt, P.st + 40 * dt);
            if (P.state != "dead") P.mp = Math.min(P.maxMp, P.mp + 1.6 * dt);
            // out of combat for 6s: health comes back slowly (3% per second)
            if (P.state != "dead" && time - lastHurtT > 6 && P.hp < P.maxHp) P.hp = Math.min(P.maxHp, P.hp + P.maxHp * 0.03 * dt);
            double vx = 0, vz = 0;
            var (ix, iz) = mode == "play" ? moveDir() : (0.0, 0.0);
            var il = Math.hypot(ix, iz);

            switch (P.state)
            {
                case "idle":
                {
                    var wasBlocking = P.blocking;
                    P.blocking = (keys.Contains("KeyQ") || blockHeld) && P.st > 1 && mode == "play";
                    if (P.blocking && !wasBlocking) P.blockStart = time;
                    var sprint = !P.blocking && (keys.Contains("ShiftLeft") || keys.Contains("ShiftRight"));
                    var sp = 6.5 * (sprint && P.st > 1 ? 1.45 : 1) * (P.blocking ? 0.35 : 1) * (1 + (G.move + (buffs["wind"] > 0 ? 25 : 0)) / 100);
                    if (P.blocking && !G.powers.Contains("stoneskin")) { P.st = Math.max(0, P.st - 6 * dt); P.stDelay = 0.5; }
                    if (sprint && il > 0.1) { P.st = Math.max(0, P.st - 18 * dt); P.stDelay = 0.4; }
                    vx = ix * sp; vz = iz * sp;
                    if (il > 0.1) P.face = angLerp(P.face, Math.atan2(ix, iz), 1 - Math.exp(-dt * 14));
                    break;
                }
                case "attack":
                {
                    var dur = (P.combo == 2 ? 0.74 : 0.5) / atkSpeed();
                    var hitAt = (P.combo == 2 ? 0.34 : 0.22) / atkSpeed();
                    double push = P.t < hitAt + 0.05 ? 3 : 0;
                    vx = Math.sin(P.face) * push; vz = Math.cos(P.face) * push;
                    if (!P.hitDone && P.t >= hitAt) { P.hitDone = true; swingHit(); }
                    if (P.t >= dur)
                    {
                        P.lastAttack = time;
                        if (P.queued) { P.combo = (P.combo + 1) % 3; startSwing(); }
                        else P.state = "idle";
                    }
                    break;
                }
                case "roll":
                {
                    var k = P.t / 0.45;
                    var sp = 13 * (1 - k * 0.6) * (chargeT > 0 ? 1.6 : 1);
                    vx = P.rollX * sp; vz = P.rollZ * sp;
                    if (P.t >= 0.45) P.state = "idle";
                    break;
                }
                case "cast":
                    if (P.t > 0.45) P.state = "idle";
                    break;
                case "hurt":
                    if (P.t > 0.28) P.state = "idle";
                    break;
                case "dead":
                    break;
            }
            vx += P.kbx; vz += P.kbz;
            P.kbx *= Math.pow(0.001, dt); P.kbz *= Math.pow(0.001, dt);
            double ox = P.x, oz = P.z;
            double nx = P.x + vx * dt, nz = P.z + vz * dt;
            if (walkable(nx, P.z)) P.x = nx;
            if (walkable(P.x, nz)) P.z = nz;
            collide(P, 0.45);
            if (dungeon == null) foreach (var n in npcs) pushOut(n.x, n.z, 0.55);
            foreach (var c in chests) if (c.where == here()) pushOut(c.x, c.z, 0.7);
            if (!walkable(P.x, P.z)) { P.x = ox; P.z = oz; }
            P.y = groundY(P.x, P.z);
            P.speed = Math.hypot(P.x - ox, P.z - oz) / Math.max(dt, 0.0001);
            animateHero(dt);
        }
        public static void pushOut(double x, double z, double r)
        {
            double dx = P.x - x, dz = P.z - z, d = Math.hypot(dx, dz);
            if (d < r + 0.45 && d > 0.001) { P.x = x + (dx / d) * (r + 0.45); P.z = z + (dz / d) * (r + 0.45); }
        }

        public static void animateHero(double dt)
        {
            hero.root.position.set(P.x, P.y, P.z);
            hero.root.rotation.y = P.face;
            heroK.model.rotation.x = 0;
            trailMat.opacity = Math.max(0, trailMat.opacity - dt * 5);
            spinMat.opacity = Math.max(0, spinMat.opacity - dt * 4);
            switch (P.state)
            {
                case "idle":
                    if (P.blocking)
                    {
                        heroK.play("Block", new PlayOpts { fade = 0.1 });
                        var a = heroK.action("Block");
                        if (a != null && a.time > 0.5) a.time = 0.5;
                    }
                    else if (P.speed > 3.8) heroK.play("Run", new PlayOpts { speed = clamp(P.speed / 7, 0.8, 1.7), fade = 0.18 });
                    else if (P.speed > 0.4) heroK.play("Walk", new PlayOpts { speed = clamp(P.speed / 2.4, 0.6, 1.8), fade = 0.18 });
                    else heroK.play("Idle", new PlayOpts { fade = 0.25 });
                    break;
                case "attack":
                {
                    var dur = P.combo == 2 ? 0.74 : 0.5;
                    if (P.combo < 2 && P.t > dur * 0.3 && P.t < dur * 0.6)
                    {
                        trailMat.opacity = 0.7;
                        trail.rotation.set(0, 0, 0);
                        trail.scale.set(P.combo == 1 ? -1 : 1, 1, 1);
                    }
                    if (P.combo == 2 && P.t > dur * 0.25 && P.t < dur * 0.75) { spinMat.opacity = 0.6; spinRing.rotation.y -= dt * 16; }
                    break;
                }
                case "roll":
                    if (heroK.current == "Roll" || heroK.current == "Charge") heroK.model.rotation.x = 0;
                    else { heroK.play("Run", new PlayOpts { speed = 2.3, fade = 0.06 }); heroK.model.rotation.x = 0.35; }
                    if (Math.random() < 0.6) dust.burst(P.x, P.y + 0.2, P.z, "#c8b48a", 1, 1.5, 0.15, 0.4, -1, 0.5);
                    break;
                case "hurt":
                    heroK.play("Block", new PlayOpts { speed = 2.5, fade = 0.06 });
                    break;
                case "dead":
                    heroK.play("Kneel", new PlayOpts { once = true, speed = 1.3, fade = 0.2 });
                    break;
            }
            heroK.update(dt);
            if (heroK.blade != null) animateBlade(heroK.blade.children[0] as THREE.Group, time);
            if (HERO_X) heroGear.update(hero.root.position.y);
            var blink = P.iframes > 0 && P.state != "roll" && Math.floor(time * 20) % 2 == 0;
            hero.root.visible = !blink || cine.manual;
        }
    }
}
