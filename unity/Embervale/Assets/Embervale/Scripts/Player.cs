using System.Collections.Generic;
using UnityEngine;

namespace Embervale
{
    /// <summary>The knight. Light combo, heavy charge, spin, roll with i-frames, block, flasks, lock-on.</summary>
    public class Player : MonoBehaviour
    {
        class AttackDef
        {
            public string clip; public float from, to, speed = 1f, cancel; public float[] hits;
            public float dmg, range, arc, stamina, lunge, poise; public string sound = "swing";
        }

        static readonly AttackDef L1 = new AttackDef { clip = "Combo", from = 0f, to = 0.42f, cancel = 0.30f, hits = new[] { 0.21f }, dmg = 38, range = 2.8f, arc = 85, stamina = 14, lunge = 1.0f, poise = 22 };
        static readonly AttackDef L2 = new AttackDef { clip = "Combo", from = 0.42f, to = 0.86f, cancel = 0.70f, hits = new[] { 0.50f }, dmg = 40, range = 2.8f, arc = 85, stamina = 14, lunge = 0.9f, poise = 22 };
        static readonly AttackDef L3 = new AttackDef { clip = "Combo", from = 0.86f, to = 1.80f, cancel = 1.45f, hits = new[] { 1.16f }, dmg = 68, range = 3.0f, arc = 95, stamina = 20, lunge = 1.7f, poise = 48, sound = "swing_heavy" };
        static readonly AttackDef Heavy = new AttackDef { clip = "Charge", from = 0f, to = 1.40f, speed = 0.85f, cancel = 1.0f, hits = new[] { 0.34f }, dmg = 96, range = 3.2f, arc = 70, stamina = 30, lunge = 2.6f, poise = 75, sound = "swing_heavy" };
        static readonly AttackDef SpinAtk = new AttackDef { clip = "Spin", from = 0f, to = 2.0f, speed = 1.1f, cancel = 1.6f, hits = new[] { 0.62f, 0.86f, 1.10f, 1.32f }, dmg = 34, range = 3.4f, arc = 360, stamina = 40, lunge = 0.5f, poise = 25 };

        enum S { Free, Attack, Roll, Block, Flask, Stagger, Rest, Dead, Cinematic }

        // stats (the shrine raises them)
        public int level = 1, vigor, strength, endurance;
        public float MaxHp => 400f + vigor * 45f;
        public float MaxSt => 100f + endurance * 12f;
        public float DmgMult => 1f + strength * 0.09f;
        public float hp, st;
        public int flasks, maxFlasks = 4;
        public bool Alive => hp > 0f;
        public float Radius => 0.42f;
        public Enemy lockTarget;
        public bool Sprinting { get; private set; }

        CharacterController cc;
        Transform visual;
        GameObject model;
        AnimDriver anim;
        TrailRenderer trail;
        S state;
        float t, vy, stDelay, iframeEnd, stepDist, staggerTime;
        AttackDef cur; bool queuedLight, queuedRoll, queuedHeavy;
        int hitIndex; float healLeft; bool blockReleased;
        Vector3 rollDir;
        float lean;
        readonly HashSet<Enemy> struck = new HashSet<Enemy>();

        public void Init()
        {
            gameObject.layer = 2;
            cc = gameObject.AddComponent<CharacterController>();
            cc.radius = Radius; cc.height = 1.8f; cc.center = Vector3.up * 0.92f;
            cc.slopeLimit = 46f; cc.stepOffset = 0.45f; cc.skinWidth = 0.05f;
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);
            model = ModelLib.Spawn("Knight", visual, 2.1f, 0.5f, 0.4f, ownMaterials: true);
            anim = new AnimDriver(model, "Knight");
            anim.Play("Idle", 0f);
            SetupTrail();
            hp = MaxHp; st = MaxSt; flasks = maxFlasks;
        }

        /// <summary>find the sword's tip from the mesh (the vertex bound to the right hand that sits furthest from it) and put the trail on the blade</summary>
        void SetupTrail()
        {
            var hand = ModelLib.FindDeep(model.transform, "handR");
            if (hand == null) { trail = Fx.Trail(visual, Vector3.up * 1.2f); return; }
            Vector3 offset = Vector3.zero;
            var smr = model.GetComponentInChildren<SkinnedMeshRenderer>();
            if (smr != null && smr.sharedMesh != null && smr.sharedMesh.isReadable)
            {
                var bones = smr.bones;
                int hi = System.Array.IndexOf(bones, hand);
                if (hi >= 0)
                {
                    var bp = smr.sharedMesh.bindposes[hi];
                    var verts = smr.sharedMesh.vertices;
                    var w = smr.sharedMesh.boneWeights;
                    float best = 0f;
                    for (int i = 0; i < verts.Length; i++)
                    {
                        if (w[i].boneIndex0 != hi || w[i].weight0 < 0.9f) continue;
                        Vector3 v = bp.MultiplyPoint3x4(verts[i]);
                        if (v.sqrMagnitude > best) { best = v.sqrMagnitude; offset = v; }
                    }
                }
            }
            trail = Fx.Trail(hand, offset * 0.72f);
            if (offset.sqrMagnitude > 0.01f) trail.widthMultiplier = offset.magnitude * 0.7f;
        }

        // ------------------------------------------------------------------ outside calls
        public void Respawn(Vector3 pos, float yaw)
        {
            cc.enabled = false;
            transform.position = pos; transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            cc.enabled = true;
            hp = MaxHp; st = MaxSt; flasks = maxFlasks; vy = 0f; lean = 0f;
            lockTarget = null; walkTime = 0f;
            graceUntil = Time.time + 2.5f;
            state = S.Free; t = 0f;
            anim.Play("Idle", 0.05f, 1f, true, true);
        }

        /// <summary>foes leave you be for a moment after you come back</summary>
        public float graceUntil;

        /// <summary>move without healing (fog gate)</summary>
        public void Teleport(Vector3 pos, float yaw)
        {
            cc.enabled = false;
            pos.y = Game.I != null && Game.I.world != null ? Game.I.world.GroundY(pos) + 0.05f : pos.y;
            transform.position = pos; transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            cc.enabled = true;
            vy = 0f;
        }

        public void BeginRest()
        {
            state = S.Rest; t = 0f;
            lockTarget = null;
            anim.Play("Kneel", 0.2f, 1f, false, true);
        }

        public void EndRest()
        {
            if (state != S.Rest) return;
            t = 0f;
            anim.Play("Kneel", 0.05f, 1.5f, false, true, 2.9f);
            state = S.Cinematic;
            Invoke(nameof(Free), 0.65f);
        }

        public void Cinematic(string clip, float time)
        {
            state = S.Cinematic; t = 0f; lockTarget = null; walkTime = 0f;
            if (clip != null) anim.Play(clip, 0.15f, 1f, false, true);
            CancelInvoke(nameof(Free));
            Invoke(nameof(Free), time);
        }

        /// <summary>walk on rails (through the fog gate)</summary>
        public void WalkTo(Vector3 target, float time)
        {
            state = S.Cinematic; t = 0f;
            walkTarget = target; walkTime = time;
            CancelInvoke(nameof(Free));
            Invoke(nameof(Free), time);
        }
        Vector3 walkTarget; float walkTime;

        void Free() { walkTime = 0f; if (state != S.Dead && state != S.Rest) { state = S.Free; anim.Play("Idle", 0.2f); } }

        public bool IsFree => state == S.Free;
        public bool IsResting => state == S.Rest;

        Enemy riposteTarget; float riposteEnd;

        public void TakeHit(float dmg, Vector3 from, bool heavy, Enemy attacker = null)
        {
            if (!Alive || state == S.Rest || state == S.Cinematic) return;
            if (Time.time < iframeEnd) return; // rolled through it
            var g = Game.I;
            Vector3 toFoe = from - transform.position; toFoe.y = 0f;
            float ang = Vector3.Angle(transform.forward, toFoe);
            if (state == S.Block && ang < 100f && !blockReleased && t < 0.2f)
            {
                // parry: guard raised just in time. No damage, the foe reels, the next blow is a riposte
                Sfx.Play("block", transform.position + Vector3.up, 1f, 0f, 1.35f);
                Fx.HitSparks(transform.position + Vector3.up * 1.3f + transform.forward * 0.6f, true);
                Fx.FlashLight(transform.position + Vector3.up * 1.3f + transform.forward * 0.6f, new Color(1f, 0.8f, 0.5f), 6f, 0.2f);
                g.HitStop(0.12f);
                g.cam.Shake(0.3f);
                if (attacker != null) { attacker.Parried(); riposteTarget = attacker; riposteEnd = Time.time + 2.2f; }
                g.hud.Toast("Parried", 0.9f);
                return;
            }
            if (state == S.Block && ang < 100f)
            {
                float cost = dmg * (heavy ? 0.75f : 0.5f);
                if (st >= cost)
                {
                    st -= cost; stDelay = 0.9f;
                    hp -= dmg * 0.1f;
                    Sfx.Play("block", transform.position + Vector3.up, 1f);
                    Fx.HitSparks(transform.position + Vector3.up * 1.2f + transform.forward * 0.5f, true);
                    Push(-toFoe.normalized * (heavy ? 0.9f : 0.4f));
                    g.cam.Shake(0.25f);
                    if (hp <= 0f) Die();
                    return;
                }
                // guard broken
                st = 0f; stDelay = 1.2f;
                Sfx.Play("block", transform.position + Vector3.up, 1f, 0.05f, 0.7f);
                dmg *= 0.6f; heavy = true;
            }
            hp -= dmg;
            Sfx.Play("hit", transform.position + Vector3.up, 1f, 0.1f, 0.85f);
            Fx.HitSparks(transform.position + Vector3.up * 1.2f, false);
            g.hud.Hurt(Mathf.Clamp01(dmg / 120f));
            g.cam.Shake(heavy ? 0.55f : 0.32f);
            if (hp <= 0f) { Die(); return; }
            if (heavy || dmg > 45f)
            {
                Push(-toFoe.normalized * (heavy ? 1.4f : 0.6f));
                Stagger(heavy ? 0.6f : 0.4f);
            }
        }

        void Push(Vector3 d) { if (cc.enabled) cc.Move(d); }

        void Stagger(float time)
        {
            state = S.Stagger; t = 0f; staggerTime = time;
            lean = 1f;
            trail.emitting = false;
            anim.Play("Idle", 0.1f);
        }

        void Die()
        {
            hp = 0f; state = S.Dead; t = 0f;
            trail.emitting = false;
            lockTarget = null;
            anim.Play("Kneel", 0.15f, 1.3f, false, true);
            Game.I.OnPlayerDied();
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            var g = Game.I;
            if (g == null || g.Paused) return;
            float dt = Time.deltaTime;
            t += dt;
            anim.Tick(dt);
            stDelay -= dt;

            if (lockTarget != null && (!lockTarget.Alive || !lockTarget.gameObject.activeInHierarchy ||
                (lockTarget.transform.position - transform.position).sqrMagnitude > 30f * 30f)) lockTarget = null;

            bool playing = g.State == Game.Mode.Playing;
            Vector3 move = Vector3.zero;
            Sprinting = false;

            switch (state)
            {
                case S.Free: move = FreeUpdate(playing, dt); break;
                case S.Attack: move = AttackUpdate(dt); break;
                case S.Roll: move = RollUpdate(); break;
                case S.Block: BlockUpdate(dt); break;
                case S.Flask: move = FlaskUpdate(dt); break;
                case S.Stagger: if (t > staggerTime) state = S.Free; break;
                case S.Rest:
                    if (t > 1.05f) anim.Speed = 0f;
                    break;
                case S.Dead:
                    if (t > 1.0f) anim.Speed = 0f;
                    break;
                case S.Cinematic:
                    if (walkTime > 0f)
                    {
                        Vector3 d = walkTarget - transform.position; d.y = 0f;
                        if (d.magnitude > 0.2f)
                        {
                            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 400f * dt);
                            move = d.normalized * 2.0f;
                            anim.Play("Walk", 0.2f, 1.1f);
                        }
                        else { walkTime = 0f; anim.Play("Idle", 0.2f); }
                    }
                    break;
            }

            // stamina
            bool busy = state == S.Attack || state == S.Roll || Sprinting;
            if (!busy && stDelay <= 0f) st = Mathf.Min(MaxSt, st + (state == S.Block ? 22f : 52f) * dt);

            // lean back when hurt
            lean = Mathf.MoveTowards(lean, 0f, dt * 2.5f);
            visual.localRotation = Quaternion.Euler(-14f * Mathf.Sin(lean * Mathf.PI), 0f, 0f);

            vy = cc.isGrounded ? -2f : vy - 25f * dt;
            if (cc.enabled) cc.Move((move + Vector3.up * vy) * dt);

            // footsteps
            Vector3 hv = cc.velocity; hv.y = 0f;
            if (cc.isGrounded && (state == S.Free || state == S.Cinematic)) stepDist += hv.magnitude * dt;
            if (stepDist > (Sprinting ? 2.6f : 2.1f)) { stepDist = 0f; Sfx.Play("step", transform.position, 0.35f, 0.15f); }

            if (transform.position.y < -30f && state != S.Dead) { hp = 0f; Die(); }
        }

        Vector3 CamDir(Vector2 m)
        {
            var cam = Game.I.cam.transform;
            Vector3 f = cam.forward; f.y = 0f; f.Normalize();
            Vector3 r = cam.right; r.y = 0f; r.Normalize();
            return r * m.x + f * m.y;
        }

        void FaceDir(Vector3 d, float degPerSec, float dt)
        {
            d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), degPerSec * dt);
        }

        Vector3 FreeUpdate(bool playing, float dt)
        {
            if (!playing) { anim.Play("Idle", 0.2f); return Vector3.zero; }
            Vector2 mi = GameInput.Move;
            Vector3 dir = CamDir(mi);
            float mag = Mathf.Clamp01(dir.magnitude);

            if (GameInput.LockOn) ToggleLock();
            if (GameInput.Light || queuedLight) { queuedLight = false; if (st > 0f) { StartAttack(L1); return Vector3.zero; } }
            if (GameInput.Heavy || queuedHeavy) { queuedHeavy = false; if (st > 0f) { StartAttack(Heavy); return Vector3.zero; } }
            if (GameInput.Special && st >= 20f) { StartAttack(SpinAtk); return Vector3.zero; }
            if ((GameInput.Roll || queuedRoll) && st > 0f) { queuedRoll = false; StartRoll(dir); return Vector3.zero; }
            if (GameInput.BlockHeld && st > 0f) { StartBlock(); return Vector3.zero; }
            if (GameInput.Flask) { StartFlask(); return Vector3.zero; }
            if (GameInput.Interact) { Game.I.Interact(); if (state != S.Free) return Vector3.zero; }

            bool sprint = GameInput.SprintHeld && mag > 0.5f && st > 1f;
            float speed = mag < 0.55f ? 2.1f * mag / 0.55f : 5.1f;
            if (sprint) { speed = 7.6f; st -= 15f * dt; stDelay = 0.4f; Sprinting = true; }

            if (lockTarget != null && !sprint)
            {
                Vector3 tt = lockTarget.transform.position - transform.position;
                FaceDir(tt, 720f, dt);
            }
            else FaceDir(dir, 900f, dt);

            float v = speed * mag;
            if (v < 0.15f) anim.Play("Idle", 0.25f);
            else if (v < 3f) anim.Play("Walk", 0.2f, Mathf.Max(0.6f, v / 1.9f));
            else anim.Play("Run", 0.2f, v / 5.2f);
            return dir.normalized * v;
        }

        void ToggleLock()
        {
            if (lockTarget != null) { lockTarget = null; return; }
            var cam = Game.I.cam.transform;
            float best = 1e9f;
            foreach (var e in Game.I.enemies)
            {
                if (!e.Alive || !e.gameObject.activeInHierarchy) continue;
                Vector3 d = e.transform.position - transform.position;
                float dist = d.magnitude;
                if (dist > 24f) continue;
                float dot = Vector3.Dot(cam.forward, (e.Center - cam.position).normalized);
                if (dot < 0.35f) continue;
                float score = dist * (2f - dot);
                if (score < best) { best = score; lockTarget = e; }
            }
        }

        // ------------------------------------------------------------------ attacks
        void StartAttack(AttackDef a)
        {
            cur = a; state = S.Attack; t = 0f; hitIndex = 0; struck.Clear();
            queuedLight = queuedHeavy = queuedRoll = false;
            st -= a.stamina; stDelay = 0.7f;
            anim.Play(a.clip, 0.08f, a.speed, false, true, a.from);
            // turn to the stick or the lock-on target right away
            Vector3 dir = lockTarget != null ? lockTarget.transform.position - transform.position : CamDir(GameInput.Move);
            if (dir.sqrMagnitude > 0.01f) { dir.y = 0f; transform.rotation = Quaternion.LookRotation(dir); }
        }

        Vector3 AttackUpdate(float dt)
        {
            float at = cur.from + t * cur.speed;
            if (GameInput.Light) queuedLight = true;
            if (GameInput.Heavy) queuedHeavy = true;
            if (GameInput.Roll) queuedRoll = true;
            Vector3 move = Vector3.zero;

            float firstHit = cur.hits[0];
            if (at < firstHit - 0.05f)
            {
                Vector3 dir = lockTarget != null ? lockTarget.transform.position - transform.position : CamDir(GameInput.Move);
                FaceDir(dir, 540f, dt);
                float span = Mathf.Max(0.05f, firstHit - cur.from);
                move = transform.forward * (cur.lunge / span * cur.speed);
                // don't push into a foe already in reach
                if (lockTarget != null && (lockTarget.transform.position - transform.position).magnitude < lockTarget.Radius + 1.2f) move = Vector3.zero;
            }

            if (trail != null)
            {
                bool swing = false;
                foreach (var h in cur.hits) if (at > h - 0.13f && at < h + 0.05f) swing = true;
                trail.emitting = swing;
            }

            while (hitIndex < cur.hits.Length && at >= cur.hits[hitIndex])
            {
                if (hitIndex == 0 || cur.arc >= 360f) Sfx.Play(cur.sound, transform.position + Vector3.up, 0.8f);
                DoHit();
                hitIndex++;
            }

            // roll cancels the recovery once the blow has landed
            if (queuedRoll && hitIndex >= cur.hits.Length && st > 0f) { trail.emitting = false; queuedRoll = false; StartRoll(CamDir(GameInput.Move)); return Vector3.zero; }

            if (at >= cur.cancel)
            {
                if (queuedLight && st > 0f && (cur == L1 || cur == L2)) { StartAttack(cur == L1 ? L2 : L3); return move; }
                if (queuedLight && st > 0f && (cur == L3 || cur == Heavy || cur == SpinAtk)) { StartAttack(L1); return move; }
                if (queuedHeavy && st > 0f) { StartAttack(Heavy); return move; }
            }
            if (at >= cur.to)
            {
                trail.emitting = false;
                state = S.Free;
                anim.Play("Idle", 0.25f);
            }
            return move;
        }

        void DoHit()
        {
            var g = Game.I;
            bool any = false;
            foreach (var e in g.enemies)
            {
                if (!e.Alive || !e.gameObject.activeInHierarchy) continue;
                if (cur.arc < 360f && struck.Contains(e)) continue;
                Vector3 d = e.transform.position - transform.position; d.y = 0f;
                float dist = d.magnitude - e.Radius;
                if (dist > cur.range) continue;
                if (Mathf.Abs(e.transform.position.y - transform.position.y) > 3f + e.kind.height * 0.5f) continue;
                if (cur.arc < 360f && Vector3.Angle(transform.forward, d) > cur.arc * 0.5f) continue;
                struck.Add(e);
                float dmg = cur.dmg * DmgMult * Random.Range(0.95f, 1.05f);
                if (e == riposteTarget && Time.time < riposteEnd)
                {
                    dmg *= 2.6f; riposteTarget = null;   // riposte
                    g.HitStop(0.16f);
                    Fx.FlashLight(e.Center, new Color(1f, 0.6f, 0.25f), 7f, 0.3f);
                }
                e.TakeHit(dmg, transform.position, cur.poise);
                any = true;
            }
            if (any)
            {
                g.HitStop(cur == Heavy || cur == L3 ? 0.09f : 0.055f);
                g.cam.Shake(cur == Heavy ? 0.35f : 0.18f);
            }
        }

        // ------------------------------------------------------------------ roll, block, flask
        void StartRoll(Vector3 dir)
        {
            if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
            dir.y = 0f; rollDir = dir.normalized;
            transform.rotation = Quaternion.LookRotation(rollDir);
            state = S.Roll; t = 0f;
            st -= 20f; stDelay = 0.6f;
            iframeEnd = Time.time + 0.46f;
            anim.Play("Roll", 0.05f, 1.45f, false, true);
            Sfx.Play("roll", transform.position, 0.7f);
        }

        Vector3 RollUpdate()
        {
            const float T = 0.9f, D = 5.6f;
            float u = Mathf.Clamp01(t / T);
            if (GameInput.Light && u > 0.6f) queuedLight = true;
            if (GameInput.Roll && u > 0.55f) queuedRoll = true;
            if (u >= 1f)
            {
                state = S.Free;
                if (!queuedLight && !queuedRoll) anim.Play("Idle", 0.2f);
                if (u >= 1f && queuedLight) { queuedLight = false; StartAttack(L1); }
                return Vector3.zero;
            }
            return rollDir * (D * Mathf.PI / (2f * T) * Mathf.Sin(Mathf.PI * u));
        }

        void StartBlock()
        {
            state = S.Block; t = 0f; blockReleased = false;
            anim.Play("Block", 0.1f, 1.4f, false, true);
        }

        void BlockUpdate(float dt)
        {
            if (!blockReleased)
            {
                if (anim.Time >= 0.55f) anim.Speed = 0f;
                if (lockTarget != null) FaceDir(lockTarget.transform.position - transform.position, 600f, dt);
                else FaceDir(CamDir(GameInput.Move), 300f, dt);
                if (!GameInput.BlockHeld)
                {
                    blockReleased = true; t = 0f;
                    anim.Time = 1.7f; anim.Speed = 1.6f;
                }
                if (GameInput.Roll && st > 0f) { StartRoll(CamDir(GameInput.Move)); return; }
                if (GameInput.Light && st > 0f) { StartAttack(L1); return; }
            }
            else if (t > 0.3f) { state = S.Free; anim.Play("Idle", 0.2f); }
        }

        void StartFlask()
        {
            if (flasks <= 0) { Sfx.Play("block", null, 0.2f, 0f, 2f); Game.I.hud.Toast("No flasks left. Rest at a shrine."); return; }
            flasks--;
            state = S.Flask; t = 0f; healLeft = 0f;
            anim.Play("Idle", 0.2f);
            Sfx.Play("heal", transform.position + Vector3.up, 0.8f);
        }

        Vector3 FlaskUpdate(float dt)
        {
            if (t > 0.45f && healLeft == 0f && t - dt <= 0.45f) { healLeft = 260f; Fx.Heal(transform); }
            if (healLeft > 0f)
            {
                float h = Mathf.Min(healLeft, 520f * dt);
                hp = Mathf.Min(MaxHp, hp + h); healLeft -= h;
                if (healLeft <= 0f) healLeft = -1f;
            }
            Vector3 dir = CamDir(GameInput.Move);
            FaceDir(dir, 400f, dt);
            if (dir.sqrMagnitude > 0.01f) anim.Play("Walk", 0.2f, 0.9f); else anim.Play("Idle", 0.2f);
            if (t > 1.0f) state = S.Free;
            return dir.normalized * Mathf.Min(1f, dir.magnitude) * 1.6f;
        }

        void OnDestroy() { anim?.Dispose(); }
    }
}
