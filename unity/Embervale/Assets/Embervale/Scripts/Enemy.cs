using System.Collections.Generic;
using UnityEngine;

namespace Embervale
{
    public class EnemyKind
    {
        public string name, model;
        public float height, hp, dmg, speed, range, poise, animSpeed = 1f, aggro = 17f, cooldown = 1.5f, smooth = 0.25f, metal = 0f;
        public int embers;
        public bool boss;

        public static readonly EnemyKind Skeleton = new EnemyKind { name = "Hollow Soldier", model = "Skeleton", height = 1.85f, hp = 130, dmg = 42, speed = 3.1f, range = 2.3f, poise = 40, embers = 60 };
        public static readonly EnemyKind Ghoul = new EnemyKind { name = "Ghoul", model = "Ghoul", height = 1.75f, hp = 95, dmg = 32, speed = 4.4f, range = 2.0f, poise = 25, animSpeed = 1.35f, cooldown = 1.0f, embers = 45 };
        public static readonly EnemyKind Orc = new EnemyKind { name = "Ash Brute", model = "Orc", height = 2.35f, hp = 260, dmg = 68, speed = 2.7f, range = 2.8f, poise = 95, animSpeed = 0.85f, cooldown = 2.0f, embers = 130 };
        public static readonly EnemyKind Cultist = new EnemyKind { name = "Ember Cultist", model = "Cultist", height = 1.85f, hp = 120, dmg = 48, speed = 3.0f, range = 2.3f, poise = 40, animSpeed = 1.05f, embers = 75 };
        public static readonly EnemyKind Imp = new EnemyKind { name = "Cinder Imp", model = "Imp", height = 1.3f, hp = 70, dmg = 24, speed = 4.9f, range = 1.7f, poise = 15, animSpeed = 1.4f, cooldown = 0.9f, embers = 35 };
        public static readonly EnemyKind Warden = new EnemyKind { name = "Varkhul, the Ashen Warden", model = "Boss", height = 4.5f, hp = 2900, dmg = 96, speed = 3.3f, range = 4.7f, poise = 420, animSpeed = 0.9f, cooldown = 1.3f, aggro = 60f, embers = 5000, smooth = 0.45f, metal = 0.55f, boss = true };
    }

    /// <summary>Every monster, and the Warden. Reads the fight like a souls game: wind-up you can see, a hit you can roll through.</summary>
    public class Enemy : MonoBehaviour
    {
        enum S { Asleep, Idle, Chase, Attack, Recover, Stagger, Dead, Return }

        public EnemyKind kind;
        public float hp, maxHp;
        public bool Alive => hp > 0f;
        public float Radius { get; private set; }
        public Vector3 Center => transform.position + Vector3.up * kind.height * 0.55f;
        public bool Phase2 { get; private set; }
        public bool Engaged => state != S.Idle && state != S.Asleep && state != S.Return && Alive;

        CharacterController cc;
        AnimDriver anim;
        GameObject model;
        Vector3 home; Quaternion homeRot;
        S state;
        float t, cd, poiseDmg, vy, flash, sinkT, speedMul = 1f;
        string atk = "Attack"; float atkHit, atkLen, atkSpeed; bool hitDone; bool comboNext;
        readonly List<Material> mats = new List<Material>();
        Color telegraph = new Color(0.9f, 0.18f, 0.05f);
        float glow;
        readonly List<GameObject> auras = new List<GameObject>();

        public static Enemy Spawn(EnemyKind k, Vector3 pos, float yaw)
        {
            var go = new GameObject(k.name);
            go.layer = 2; // Ignore Raycast: the camera looks through characters
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var e = go.AddComponent<Enemy>();
            e.Init(k);
            return e;
        }

        void Init(EnemyKind k)
        {
            kind = k;
            maxHp = hp = k.hp;
            home = transform.position; homeRot = transform.rotation;
            cc = gameObject.AddComponent<CharacterController>();
            Radius = Mathf.Clamp(k.height * 0.22f, 0.3f, 1.3f);
            cc.radius = Radius;
            cc.height = k.height * 0.95f;
            cc.center = Vector3.up * (cc.height * 0.5f + 0.02f);
            cc.slopeLimit = 50f; cc.stepOffset = 0.4f; cc.skinWidth = 0.05f;

            var vis = new GameObject("Visual").transform;
            vis.SetParent(transform, false);
            model = ModelLib.Spawn(k.model, vis, k.height, k.smooth, k.metal, ownMaterials: true);
            foreach (var r in model.GetComponentsInChildren<Renderer>())
                foreach (var m in r.sharedMaterials)
                    if (m != null && !mats.Contains(m)) { Gfx.Emissive(m, Color.black); mats.Add(m); }
            anim = new AnimDriver(model, k.model);
            state = k.boss ? S.Asleep : S.Idle;
            anim.Play("Idle", 0f, Random.Range(0.85f, 1.1f));
            if (anim.Has("Idle")) anim.Time = Random.value * anim.Length("Idle");
        }

        // ------------------------------------------------------------------ outside calls
        public void Wake()
        {
            if (state != S.Asleep) return;
            StartAttack("Roar", 2.0f, 0.55f, 1f);
        }

        /// <summary>gone for good (a saved game where this foe, the Warden, is already dead)</summary>
        public void Remove()
        {
            hp = 0f; state = S.Dead;
            gameObject.SetActive(false);
        }

        public void ResetToHome()
        {
            gameObject.SetActive(true);
            hp = maxHp; poiseDmg = 0f; Phase2 = false; speedMul = 1f; glow = 0f; flash = 0f; sinkT = 0f;
            foreach (var a in auras) if (a != null) Destroy(a);
            auras.Clear();
            cc.enabled = false;
            transform.position = home; transform.rotation = homeRot;
            cc.enabled = true;
            model.transform.parent.localPosition = Vector3.zero;
            state = kind.boss ? S.Asleep : S.Idle;
            anim.Play("Idle", 0.05f, 1f, true, true);
        }

        public void TakeHit(float dmg, Vector3 from, float poise)
        {
            if (!Alive) return;
            hp -= dmg;
            flash = 1f;
            if (Game.I != null && Game.I.hud != null) Game.I.hud.Damage(Center + Vector3.up * kind.height * 0.3f, dmg, dmg >= 90f);
            Sfx.Play("hit", Center, 0.9f);
            Fx.HitSparks(Center + (from - Center).normalized * Radius * 0.8f, kind.boss || kind.metal > 0.2f);
            if (hp <= 0f) { Die(); return; }
            if (state == S.Idle || state == S.Return) state = S.Chase;
            if (kind.boss && !Phase2 && hp < maxHp * 0.5f)
            {
                Phase2 = true;
                speedMul = 1.22f;
                IgniteWeapon();
                StartAttack("Roar", 2.0f, 0.55f, 1f);
                return;
            }
            poiseDmg += poise;
            if (poiseDmg >= kind.poise)
            {
                poiseDmg = 0f;
                if (state != S.Asleep) Stagger();
            }
        }

        // ------------------------------------------------------------------ the brain
        void Update()
        {
            var g = Game.I;
            if (g == null || g.Paused) return;
            float dt = Time.deltaTime;
            t += dt; cd -= dt;
            anim.Tick(dt);
            UpdateGlow(dt);

            if (state == S.Dead) { DeadUpdate(dt); return; }

            var p = g.player;
            Vector3 to = p != null ? p.transform.position - transform.position : Vector3.forward * 999f;
            to.y = 0f;
            float dist = to.magnitude;
            bool playerOk = p != null && p.Alive && g.State == Game.Mode.Playing && !p.IsResting && Time.time > p.graceUntil;
            Vector3 move = Vector3.zero;

            switch (state)
            {
                case S.Asleep:
                    break;
                case S.Idle:
                    anim.Play("Idle", 0.25f, 1f);
                    if (playerOk && dist < kind.aggro && Mathf.Abs(p.transform.position.y - transform.position.y) < 8f) { state = S.Chase; Sfx.Play("enemy_die", Center, 0.25f, 0.1f, 1.6f); }
                    break;
                case S.Return:
                {
                    Vector3 h = home - transform.position; h.y = 0f;
                    if (h.magnitude < 0.8f) { state = S.Idle; transform.rotation = homeRot; hp = maxHp; break; }
                    Face(h, 360f, dt);
                    move = transform.forward * kind.speed;
                    anim.Play("Walk", 0.2f, Mathf.Min(2.4f, kind.speed / 1.4f));
                    hp = Mathf.Min(maxHp, hp + maxHp * 0.25f * dt);
                    if (playerOk && dist < kind.aggro * 0.6f) state = S.Chase;
                    break;
                }
                case S.Chase:
                {
                    if (!playerOk) { state = kind.boss ? S.Recover : S.Return; break; }
                    if (!kind.boss && (transform.position - home).magnitude > 42f) { state = S.Return; break; }
                    Face(to, 300f * speedMul, dt);
                    float reach = kind.range + p.Radius;
                    if (dist > reach * 0.85f)
                    {
                        float sp = kind.speed * speedMul;
                        move = transform.forward * sp;
                        anim.Play("Walk", 0.2f, Mathf.Min(2.4f, sp / 1.4f));
                    }
                    else anim.Play("Idle", 0.2f, 1f);
                    if (dist <= reach + 0.4f && cd <= 0f) ChooseAttack(dist);
                    break;
                }
                case S.Attack:
                {
                    float at = t * atkSpeed; // time inside the clip
                    if (at < atkHit - 0.12f && playerOk) Face(to, (kind.boss ? 110f : 160f) * speedMul, dt);
                    // a short step in as the blow lands
                    if (at > atkHit - 0.25f && at < atkHit) move = transform.forward * (kind.boss ? 2.4f : 1.6f);
                    glow = at < atkHit ? Mathf.Clamp01((at - (atkHit - 0.6f)) / 0.6f) : Mathf.Max(0f, glow - dt * 4f);
                    if (!hitDone && at >= atkHit) { hitDone = true; Strike(p); }
                    if (at >= atkLen)
                    {
                        if (comboNext) { comboNext = false; StartAttack("Slam", 1.5f, 0.88f, kind.animSpeed * speedMul * 1.1f); break; }
                        state = S.Recover; t = 0f; cd = kind.cooldown * Random.Range(0.7f, 1.3f) / speedMul;
                    }
                    break;
                }
                case S.Recover:
                    anim.Play("Idle", 0.25f, 1f);
                    if (playerOk) Face(to, 120f, dt);
                    if (cd <= 0f) state = playerOk ? S.Chase : (kind.boss ? S.Recover : S.Return);
                    break;
                case S.Stagger:
                    if (t > staggerLen) { state = S.Chase; cd = Mathf.Max(cd, 0.3f); }
                    break;
            }

            // keep a little space between monsters
            foreach (var o in g.enemies)
            {
                if (o == this || !o.Alive || !o.gameObject.activeSelf) continue;
                Vector3 d = transform.position - o.transform.position; d.y = 0f;
                float min = Radius + o.Radius + 0.2f;
                if (d.sqrMagnitude < min * min && d.sqrMagnitude > 1e-4f) move += d.normalized * 2.5f;
            }

            vy = cc.isGrounded ? -2f : vy - 25f * dt;
            if (cc.enabled) cc.Move((move + Vector3.up * vy) * dt);
        }

        void Face(Vector3 dir, float degPerSec, float dt)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-4f) return;
            var want = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, want, degPerSec * dt);
        }

        void ChooseAttack(float dist)
        {
            if (!kind.boss) { StartAttack("Attack", 1.25f, 0.70f, kind.animSpeed * speedMul); return; }
            float r = Random.value;
            if (dist > 4.2f) StartAttack("Sweep", 1.25f, 0.69f, kind.animSpeed * speedMul);
            else if (r < 0.38f) StartAttack("Slam", 1.5f, 0.88f, kind.animSpeed * speedMul);
            else if (r < 0.7f) StartAttack("Sweep", 1.25f, 0.69f, kind.animSpeed * speedMul);
            else StartAttack("Attack", 1.25f, 0.70f, kind.animSpeed * speedMul);
            if (Phase2 && atk == "Sweep" && Random.value < 0.55f) comboNext = true;
        }

        void StartAttack(string clip, float len, float hitAt, float speed)
        {
            if (!anim.Has(clip)) clip = "Attack";
            atk = clip; atkLen = len; atkHit = hitAt; atkSpeed = Mathf.Max(0.3f, speed);
            state = S.Attack; t = 0f; hitDone = false;
            anim.Play(clip, 0.12f, atkSpeed, false, true);
            telegraph = clip == "Slam" ? new Color(1f, 0.45f, 0.08f) : clip == "Roar" ? new Color(1f, 0.25f, 0.05f) : new Color(0.9f, 0.18f, 0.05f);
            if (clip == "Roar") Sfx.Play("roar", Center, 1f, 0.05f, kind.boss ? 0.9f : 1.3f);
            else if (kind.boss) Sfx.Play("swing_heavy", Center, 0.7f, 0.1f, 0.6f);
        }

        void Strike(Player p)
        {
            var g = Game.I;
            if (p == null) return;
            Vector3 to = p.transform.position - transform.position; to.y = 0f;
            float dist = to.magnitude;
            float ang = Vector3.Angle(transform.forward, to);
            float dmg = kind.dmg;
            bool hit = false, heavy = false;
            switch (atk)
            {
                case "Roar":
                    Fx.Shockwave(transform.position, 6f);
                    g.cam.Shake(0.7f);
                    if (dist < 6f) { hit = true; dmg *= 0.3f; heavy = true; }
                    break;
                case "Slam":
                {
                    Vector3 impact = transform.position + transform.forward * kind.height * 0.55f;
                    Fx.Shockwave(impact, kind.boss ? 4.5f : 2f);
                    Sfx.Play("slam", impact, 1f);
                    g.cam.Shake(kind.boss ? 0.9f : 0.4f);
                    Vector3 d = p.transform.position - impact; d.y = 0f;
                    if (d.magnitude < 4.3f + p.Radius) { hit = true; dmg *= 1.35f; heavy = true; }
                    break;
                }
                case "Sweep":
                    Sfx.Play("swing_heavy", Center, 0.9f, 0.05f, 0.75f);
                    if (dist < kind.range + 0.8f + p.Radius && ang < 80f) { hit = true; dmg *= 0.9f; heavy = true; }
                    break;
                default:
                    Sfx.Play(kind.boss ? "swing_heavy" : "swing", Center, 0.8f, 0.1f, kind.boss ? 0.8f : 1f);
                    if (dist < kind.range + 0.5f + p.Radius && ang < 55f) { hit = true; heavy = kind.boss || kind.dmg > 60f; }
                    break;
            }
            if (hit) p.TakeHit(dmg, transform.position, heavy, this);
        }

        float staggerLen = 0.55f;

        /// <summary>the knight blocked at the last moment: reel back, open to a riposte</summary>
        public void Parried()
        {
            if (!Alive || state == S.Dead) return;
            Stagger();
            staggerLen = kind.boss ? 0.9f : 1.5f;
            Fx.FlashLight(Center, new Color(1f, 0.85f, 0.55f), 5f, 0.25f);
        }

        void Stagger()
        {
            staggerLen = 0.55f;
            state = S.Stagger; t = 0f; glow = 0f; comboNext = false;
            anim.Play("Hit", 0.05f, 1f, false, true);
        }

        void Die()
        {
            hp = 0f; state = S.Dead; t = 0f; glow = 0f;
            cc.enabled = false;
            anim.Play("Death", 0.1f, 1f, false, true);
            Sfx.Play("enemy_die", Center, 1f, 0.1f, kind.boss ? 0.6f : 1f);
            Fx.EmberRise(Center, kind.embers);
            Game.I.OnEnemyDied(this);
        }

        void DeadUpdate(float dt)
        {
            if (kind.boss) return;
            if (t > 3.2f)
            {
                sinkT += dt;
                model.transform.parent.localPosition = Vector3.down * sinkT * 0.8f;
                if (sinkT > 0.05f && sinkT - dt <= 0.05f) Fx.Death(transform.position, kind.height * 0.6f);
                if (sinkT > 2.4f) gameObject.SetActive(false);
            }
        }

        void UpdateGlow(float dt)
        {
            flash = Mathf.Max(0f, flash - dt * 7f);
            Color c = telegraph * (glow * 1.4f) + new Color(1f, 0.95f, 0.85f) * (flash * 0.9f);
            if (Phase2) c += new Color(0.35f, 0.08f, 0.01f) * (0.6f + 0.4f * Mathf.Sin(Time.time * 3f));
            foreach (var m in mats) m.SetColor("_EmissionColor", c);
        }

        void IgniteWeapon()
        {
            foreach (var bone in new[] { "RightHand", "LeftHand" })
            {
                var b = ModelLib.FindDeep(model.transform, bone);
                if (b == null) continue;
                var fire = Fx.Fire(b.position, 0.8f, bone == "RightHand", b);
                fire.AddComponent<KeepUpright>();   // flames rise, whichever way the hand turns
                auras.Add(fire);
            }
            Fx.Shockwave(transform.position, 5f);
        }

        void OnDestroy() { anim?.Dispose(); }
    }

    /// <summary>keeps an object's world rotation fixed (fire on a swinging hand still burns upward)</summary>
    public class KeepUpright : MonoBehaviour
    {
        void LateUpdate() { transform.rotation = Quaternion.identity; }
    }
}
