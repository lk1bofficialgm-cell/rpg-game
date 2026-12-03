using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Embervale
{
    /// <summary>
    /// Runs the game: builds everything when the scene called "Embervale" starts, then handles the title,
    /// resting and levelling at shrines, death and lost embers, the fog gate and the Warden fight.
    /// </summary>
    public class Game : MonoBehaviour
    {
        public static Game I { get; private set; }
        public enum Mode { Title, Playing, Dead }

        public Mode State { get; private set; } = Mode.Title;
        public bool Paused { get; private set; }
        public Player player;
        public readonly List<Enemy> enemies = new List<Enemy>();
        public CameraRig cam;
        public Hud hud;
        public World world;
        public Enemy boss;
        public int embers;

        public bool Ready => loaded;
        public bool Resting => resting;
        public bool InBossFight => inBossFight;
        public bool BossDown => bossDown;
        public int LostEmberCount => lostAmount;

        Vector3 respawnPos; float respawnYaw;
        bool resting, inBossFight, bossDown, chestOpen, helpOn = true, busy, loaded;
        float slowmo = 1f;
        float restT, hitStopEnd;
        GameObject lostMarker; int lostAmount;
        readonly HashSet<string> seen = new HashSet<string>();
        // save game, pause settings and tutorial tips
        bool hasSave, restedB;
        int setRow;
        readonly HashSet<string> tips = new HashSet<string>();
        float tipCool, lastHp;

        static readonly Color Cream = new Color(0.95f, 0.88f, 0.74f);
        static readonly Color Blood = new Color(0.72f, 0.06f, 0.04f);
        static readonly Color Gold = new Color(1f, 0.78f, 0.36f);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (I != null || SceneManager.GetActiveScene().name != "Embervale") return;
            new GameObject("Game").AddComponent<Game>();
        }

        void Awake() { I = this; }
        void OnDestroy() { if (I == this) I = null; Time.timeScale = 1f; }

        IEnumerator Start()
        {
            // clear the default camera and light a new scene comes with: the game makes its own
            foreach (var c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) Destroy(c.gameObject);
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) Destroy(l.gameObject);

            Gfx.SetupQuality();
            Settings.Load();
            hasSave = PlayerPrefs.GetInt("ev.save", 0) == 1;
            hud = Hud.Create();
            hud.FadeNow(1f);
            hud.ShowTitle(true);
            hud.SetTitleText(hasSave ? "Press any key to continue" : "Press any key",
                             hasSave ? GameInput.Label("new") + "   start a new game" : "");
            yield return null;

            Gfx.SetupLighting();
            Gfx.SetupPost();
            world = World.Build();
            cam = CameraRig.Create();
            cam.titleOrbit = true;
            cam.orbitCenter = world.shrineA;

            var pgo = new GameObject("Knight");
            player = pgo.AddComponent<Player>();
            player.Init();
            respawnPos = world.shrineA + new Vector3(0f, 0.1f, 3.2f);
            respawnYaw = 0f;
            player.Respawn(respawnPos, respawnYaw);

            foreach (var s in world.spawns)
            {
                var e = Enemy.Spawn(s.kind, s.pos, s.yaw);
                enemies.Add(e);
                if (s.kind.boss) boss = e;
            }

            Fx.Atmosphere(cam.transform);
            Settings.Apply();
            yield return null;
            Gfx.BakeReflections(new Vector3(256f, 30f, 250f), 520f);

            Sfx.Music("music_valley");
            hud.Fade(0f, 0.5f);
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            loaded = true;
        }

        // ------------------------------------------------------------------ calls from player and enemies
        public void HitStop(float seconds)
        {
            if (Paused) return;
            hitStopEnd = Mathf.Max(hitStopEnd, Time.unscaledTime + seconds);
            ApplyTimeScale();
        }

        /// <summary>pause beats hit-stop beats slow motion</summary>
        void ApplyTimeScale()
        {
            Time.timeScale = Paused ? 0f : hitStopEnd > 0f ? 0.05f : slowmo;
        }

        public void Interact()
        {
            if (State != Mode.Playing || busy || player == null || !player.IsFree) return;
            var p = player.transform.position;
            if (Near(p, world.shrineA, 3.4f)) { Rest(world.shrineA); return; }
            if (Near(p, world.shrineB, 3.4f)) { Rest(world.shrineB); return; }
            if (!bossDown && !inBossFight && world.gate != null && world.gate.Sealed && Near(p, world.gatePos, 4.5f)) { StartCoroutine(EnterFog()); return; }
            if (!chestOpen && world.chest != null && Near(p, world.chestPos, 2.8f)) { OpenChest(); return; }
        }

        public void OnEnemyDied(Enemy e)
        {
            embers += e.kind.embers;
            if (e == boss) StartCoroutine(Victory());
        }

        public void OnPlayerDied()
        {
            if (State == Mode.Dead) return;
            StartCoroutine(Death());
        }

        static bool Near(Vector3 a, Vector3 b, float r) => (a - b).sqrMagnitude < r * r;

        // ------------------------------------------------------------------ frame
        void Update()
        {
            float udt = Time.unscaledDeltaTime;
            Sfx.Tick(udt);
            if (hitStopEnd > 0f && Time.unscaledTime >= hitStopEnd)
            {
                hitStopEnd = 0f;
                ApplyTimeScale();
            }
            if (player == null) return;

            if (State == Mode.Title)
            {
                // ?autostart in the web build's address skips the title (used by automatic play tests)
                bool auto = Application.absoluteURL != null && Application.absoluteURL.Contains("autostart");
                if (!loaded || !hud.FadeDone) return;
                if (hasSave && GameInput.NewGame) { StartGame(fresh: true); return; }
                if (GameInput.AnyKey || auto) StartGame();
                return;
            }

            if (GameInput.Help) { helpOn = !helpOn; hud.ShowHelp(helpOn); }

            if (resting)
            {
                RestUpdate();
                return;
            }

            if (State == Mode.Playing && GameInput.Pause && !busy)
            {
                Paused = !Paused;
                ApplyTimeScale();
                hud.ShowPause(Paused, setRow);
                LockCursor(!Paused);
                return;
            }
            if (Paused) { SettingsUpdate(); return; }

            if (State == Mode.Playing) { Prompts(); Tips(); }
            Areas();
            LostEmbers();
        }

        /// <summary>leave the title screen (also used by the automatic tests); fresh wipes the save</summary>
        public void StartGame(bool fresh = false)
        {
            if (!loaded || State != Mode.Title) return;
            if (fresh) WipeSave();
            bool cont = hasSave && !fresh;
            if (cont) LoadGame();
            State = Mode.Playing;
            lastHp = player.hp;
            if (!cont) TipOnce("start", "Follow the lanterns north.   The \u25c6 on the compass shows where to go.");
            cam.titleOrbit = false;
            cam.SnapBehind(player.transform);
            hud.ShowTitle(false);
            hud.ShowHelp(helpOn);
            LockCursor(true);
            Sfx.Play("fog", null, 0.6f);
        }

        void SettingsUpdate()
        {
            int dy = GameInput.NavY, dx = GameInput.NavX;
            if (dy == 0 && dx == 0) return;
            if (dy != 0) setRow = (setRow + dy + Settings.Rows) % Settings.Rows;
            if (dx != 0) Settings.Change(setRow, dx);
            Sfx.Play("block", null, 0.25f, 0f, 2f);
            hud.ShowPause(true, setRow);
        }

        // ------------------------------------------------------------------ tutorial tips (each shows once)
        void Tips()
        {
            if (busy || Time.unscaledTime < tipCool) return;
            var p = player;
            bool hurt = p.hp < lastHp - 0.5f;
            lastHp = p.hp;
            if (!p.Alive) return;

            Enemy near = null; float best = 16f * 16f;
            foreach (var e in enemies)
            {
                if (e == null || !e.Alive || e.kind.boss || !e.gameObject.activeInHierarchy) continue;
                float d = (e.transform.position - p.transform.position).sqrMagnitude;
                if (d < best) { best = d; near = e; }
            }
            if (near != null && TipOnce("foe", GameInput.Label("lock") + "  lock on        " + GameInput.Label("light") + "  attack        " + GameInput.Label("heavy") + "  heavy attack")) return;
            if (hurt && TipOnce("hurt", GameInput.Label("roll") + "  roll through attacks        " + GameInput.Label("block") + "  block  (tap it right as a hit lands to parry)")) return;
            if (p.hp < p.MaxHp * 0.45f && p.flasks > 0 && TipOnce("flask", GameInput.Label("flask") + "  drink a flask to heal")) return;
            if (embers >= LevelCost && TipOnce("level", "You have enough embers to level up.  Rest at a shrine to spend them.")) return;
            if (inBossFight) TipOnce("boss", "Watch his wind-up, roll toward him, then strike.  Parry him to stagger him.");
        }

        bool TipOnce(string id, string text)
        {
            if (!tips.Add(id)) return false;
            hud.Tip(text, 7f);
            tipCool = Time.unscaledTime + 9f;
            return true;
        }

        /// <summary>where the compass points: the next shrine, then the fog gate</summary>
        public bool Objective(out Vector3 pos, out string name)
        {
            pos = Vector3.zero; name = "";
            if (world == null || bossDown || inBossFight) return false;
            if (!restedB) { pos = world.shrineB; name = "Warden's Rest"; return true; }
            pos = world.gatePos; name = "The fog gate";
            return true;
        }

        public bool LostEmberPos(out Vector3 pos)
        {
            pos = lostMarker != null ? lostMarker.transform.position : Vector3.zero;
            return lostMarker != null;
        }

        // ------------------------------------------------------------------ save game (PlayerPrefs)
        static readonly string[] SaveKeys =
        {
            "ev.save", "ev.level", "ev.vigor", "ev.strength", "ev.endurance", "ev.flasks", "ev.embers",
            "ev.chest", "ev.restedB", "ev.boss", "ev.x", "ev.y", "ev.z", "ev.yaw", "ev.tips",
        };

        void SaveGame()
        {
            if (!loaded || State == Mode.Title || player == null) return;
            PlayerPrefs.SetInt("ev.save", 1);
            PlayerPrefs.SetInt("ev.level", player.level);
            PlayerPrefs.SetInt("ev.vigor", player.vigor);
            PlayerPrefs.SetInt("ev.strength", player.strength);
            PlayerPrefs.SetInt("ev.endurance", player.endurance);
            PlayerPrefs.SetInt("ev.flasks", player.maxFlasks);
            PlayerPrefs.SetInt("ev.embers", embers);
            PlayerPrefs.SetInt("ev.chest", chestOpen ? 1 : 0);
            PlayerPrefs.SetInt("ev.restedB", restedB ? 1 : 0);
            PlayerPrefs.SetInt("ev.boss", bossDown ? 1 : 0);
            PlayerPrefs.SetFloat("ev.x", respawnPos.x);
            PlayerPrefs.SetFloat("ev.y", respawnPos.y);
            PlayerPrefs.SetFloat("ev.z", respawnPos.z);
            PlayerPrefs.SetFloat("ev.yaw", respawnYaw);
            PlayerPrefs.SetString("ev.tips", string.Join(",", tips));
            PlayerPrefs.Save();
            hasSave = true;
        }

        void LoadGame()
        {
            player.level = Mathf.Max(1, PlayerPrefs.GetInt("ev.level", 1));
            player.vigor = PlayerPrefs.GetInt("ev.vigor", 0);
            player.strength = PlayerPrefs.GetInt("ev.strength", 0);
            player.endurance = PlayerPrefs.GetInt("ev.endurance", 0);
            player.maxFlasks = Mathf.Max(1, PlayerPrefs.GetInt("ev.flasks", player.maxFlasks));
            embers = Mathf.Max(0, PlayerPrefs.GetInt("ev.embers", 0));
            chestOpen = PlayerPrefs.GetInt("ev.chest", 0) == 1;
            restedB = PlayerPrefs.GetInt("ev.restedB", 0) == 1;
            bossDown = PlayerPrefs.GetInt("ev.boss", 0) == 1;
            tips.Clear();
            foreach (var t in PlayerPrefs.GetString("ev.tips", "").Split(',')) if (t.Length > 0) tips.Add(t);

            var pos = new Vector3(PlayerPrefs.GetFloat("ev.x", respawnPos.x), PlayerPrefs.GetFloat("ev.y", respawnPos.y), PlayerPrefs.GetFloat("ev.z", respawnPos.z));
            // only trust a saved spot next to one of the shrines
            if (Near(pos, world.shrineA, 6f) || Near(pos, world.shrineB, 6f))
            {
                respawnPos = pos;
                respawnYaw = PlayerPrefs.GetFloat("ev.yaw", respawnYaw);
            }
            player.Respawn(respawnPos, respawnYaw);
            if (bossDown)
            {
                if (boss != null) boss.Remove();
                if (world.gate != null) world.gate.Dissolve();
            }
            hud.Toast("Welcome back.  Level " + player.level + ",  " + embers.ToString("N0") + " embers.", 3.5f);
        }

        void WipeSave()
        {
            foreach (var k in SaveKeys) PlayerPrefs.DeleteKey(k);
            PlayerPrefs.Save();
            hasSave = false;
        }

        void OnApplicationQuit() => SaveGame();
        void OnApplicationPause(bool paused) { if (paused) SaveGame(); }

        void LockCursor(bool on)
        {
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        void Prompts()
        {
            string k = GameInput.Label("interact");
            var p = player.transform.position;
            string s = "";
            if (player.IsFree && !busy)
            {
                if (Near(p, world.shrineA, 3.4f) || Near(p, world.shrineB, 3.4f)) s = k + "   Rest at the shrine";
                else if (!bossDown && !inBossFight && world.gate != null && world.gate.Sealed && Near(p, world.gatePos, 4.5f)) s = k + "   Walk into the fog";
                else if (!chestOpen && world.chest != null && Near(p, world.chestPos, 2.8f)) s = k + "   Open the chest";
            }
            hud.SetPrompt(s);
        }

        void Areas()
        {
            var p = player.transform.position;
            foreach (var a in world.areas)
            {
                if (seen.Contains(a.name) || !Near(p, a.pos, a.radius)) continue;
                seen.Add(a.name);
                hud.Banner(a.name, "", Cream, 3.6f, 64);
            }
        }

        // ------------------------------------------------------------------ shrines
        void Rest(Vector3 shrine)
        {
            resting = true; restT = 0f;
            Vector3 away = player.transform.position - shrine; away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = Vector3.back;
            respawnPos = shrine + away.normalized * 3.2f + Vector3.up * 0.1f;
            respawnYaw = Quaternion.LookRotation(-away).eulerAngles.y;
            player.transform.rotation = Quaternion.Euler(0f, respawnYaw, 0f);
            player.BeginRest();
            player.hp = player.MaxHp; player.st = player.MaxSt; player.flasks = player.maxFlasks;
            Fx.Heal(player.transform);
            Sfx.Play("rest", shrine, 0.9f, 0f);
            hud.SetPrompt("");
            hud.Toast("The fire mends you. The dead rise again.", 3.5f);
            foreach (var e in enemies) if (!e.kind.boss) e.ResetToHome();
            if (shrine == world.shrineB) restedB = true;
            ShowRestMenu();
            LockCursor(false);
            SaveGame();
        }

        public void LeaveRest()
        {
            if (!resting) return;
            resting = false;
            hud.ShowMenu(false);
            player.EndRest();
            LockCursor(true);
        }

        int LevelCost => Mathf.RoundToInt(100f * Mathf.Pow(1.12f, player.level));

        void ShowRestMenu()
        {
            string back = GameInput.Label("interact") + " / " + GameInput.Label("back");
            string c1 = GameInput.UsingGamepad ? "D-pad up" : "1", c2 = GameInput.UsingGamepad ? "D-pad right" : "2", c3 = GameInput.UsingGamepad ? "D-pad down" : "3";
            bool can = embers >= LevelCost;
            hud.ShowMenu(true,
                "Level  <b>" + player.level + "</b>          Embers  <b>" + embers.ToString("N0") + "</b>\n" +
                "Next level costs  <color=" + (can ? "#f3c06a" : "#a05a48") + "><b>" + LevelCost.ToString("N0") + "</b></color>\n\n" +
                c1 + "    Vigor  <b>" + player.vigor + "</b>        <size=21>more health</size>\n" +
                c2 + "    Strength  <b>" + player.strength + "</b>     <size=21>harder blows</size>\n" +
                c3 + "    Endurance  <b>" + player.endurance + "</b>    <size=21>more stamina</size>\n\n" +
                "<size=22>" + back + "   rise and go on</size>");
        }

        void RestUpdate()
        {
            restT += Time.unscaledDeltaTime;
            int choice = GameInput.Choice;
            if (choice > 0)
            {
                int cost = LevelCost;
                if (embers < cost) { Sfx.Play("block", null, 0.4f, 0f, 1.6f); hud.Toast("Not enough embers.", 2f); }
                else
                {
                    embers -= cost;
                    player.level++;
                    if (choice == 1) player.vigor++; else if (choice == 2) player.strength++; else player.endurance++;
                    player.hp = player.MaxHp; player.st = player.MaxSt;
                    Sfx.Play("heal", null, 0.8f, 0f, 1.2f);
                    Fx.Heal(player.transform);
                    SaveGame();
                }
                ShowRestMenu();
            }
            if (restT > 0.9f && (GameInput.Back || GameInput.Pause || GameInput.Roll)) LeaveRest();
        }

        // ------------------------------------------------------------------ the chest by the pond
        void OpenChest()
        {
            chestOpen = true;
            player.maxFlasks++; player.flasks++;
            embers += 350;
            Sfx.Play("pickup", world.chestPos, 1f, 0f);
            Fx.EmberRise(world.chestPos + Vector3.up * 0.8f, 40);
            Fx.FlashLight(world.chestPos + Vector3.up * 1.2f, new Color(1f, 0.7f, 0.35f), 4f, 1.2f);
            hud.Banner("Ember Flask", "You can carry " + player.maxFlasks + " flasks now. You also found 350 embers.", Gold, 4f, 58);
            SaveGame();
        }

        // ------------------------------------------------------------------ embers left where you fell
        void LostEmbers()
        {
            if (lostMarker == null || player == null || !player.Alive) return;
            if (!Near(player.transform.position, lostMarker.transform.position, 1.8f)) return;
            embers += lostAmount;
            hud.Toast("Recovered " + lostAmount.ToString("N0") + " embers.", 3f);
            Sfx.Play("pickup", lostMarker.transform.position, 1f, 0f);
            Fx.EmberRise(lostMarker.transform.position + Vector3.up, Mathf.Clamp(lostAmount / 20, 10, 60));
            Destroy(lostMarker);
            lostMarker = null; lostAmount = 0;
        }

        void DropEmbers(Vector3 at)
        {
            if (lostMarker != null) Destroy(lostMarker);  // the old pile is gone for good
            lostMarker = null; lostAmount = 0;
            if (embers <= 0) return;
            lostAmount = embers; embers = 0;
            at.y = world.GroundY(at);
            lostMarker = new GameObject("Lost Embers");
            lostMarker.transform.position = at;
            Fx.Fire(at + Vector3.up * 0.1f, 0.35f, true, lostMarker.transform);
            var glow = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(glow.GetComponent<Collider>());
            glow.transform.SetParent(lostMarker.transform, false);
            glow.transform.localPosition = Vector3.up * 0.6f;
            glow.transform.localScale = Vector3.one * 1.4f;
            glow.AddComponent<Billboard>();
            var r = glow.GetComponent<Renderer>();
            r.sharedMaterial = Fx.GlowMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------------ death
        IEnumerator Death()
        {
            State = Mode.Dead;
            busy = true;
            hud.SetPrompt("");
            DropEmbers(player.transform.position);
            Sfx.Play("death", null, 1f, 0f);
            yield return new WaitForSecondsRealtime(1.2f);
            hud.Banner("YOU FELL", "", Blood, 4.2f, 120);
            yield return new WaitForSecondsRealtime(3.4f);
            hud.Fade(1f, 1.1f);
            yield return new WaitForSecondsRealtime(1.2f);

            if (inBossFight || (boss != null && boss.Alive))
            {
                inBossFight = false;
                hud.Boss(null);
                if (boss != null && boss.Alive) boss.ResetToHome();
                if (!bossDown && world.gate != null) world.gate.Restore();
                Sfx.Music("music_valley");
            }
            foreach (var e in enemies) if (!e.kind.boss) e.ResetToHome();
            player.Respawn(respawnPos, respawnYaw);
            cam.SnapBehind(player.transform);
            yield return new WaitForSecondsRealtime(0.4f);
            State = Mode.Playing;
            busy = false;
            hud.Fade(0f, 0.8f);
            Fx.Heal(player.transform);
            Sfx.Play("rest", null, 0.6f, 0f);
            lastHp = player.hp;
            SaveGame();
            if (lostAmount > 0 && tips.Add("lost"))
            {
                hud.Tip("Your embers wait where you fell (the red mark on the compass).  Die again first and they are gone.", 8f);
                tipCool = Time.unscaledTime + 9f;
            }
        }

        // ------------------------------------------------------------------ the Warden
        IEnumerator EnterFog()
        {
            busy = true;
            hud.SetPrompt("");
            var gate = world.gate;
            Vector3 toArena = world.arenaCenter - world.gatePos; toArena.y = 0f; toArena.Normalize();
            Vector3 inside = world.gatePos + toArena * 4f;
            float yaw = Quaternion.LookRotation(toArena).eulerAngles.y;
            player.Teleport(world.gatePos - toArena * 1.2f, yaw);   // line up in front of the fog
            gate.SetPassable(true);
            Sfx.Play("fog", world.gatePos, 1f, 0f);
            player.WalkTo(inside, 3.2f);
            float give = Time.time + 4f;
            while (Vector3.Dot(player.transform.position - world.gatePos, toArena) < 1.5f && Time.time < give) yield return null;
            if (Vector3.Dot(player.transform.position - world.gatePos, toArena) < 1.5f) player.Teleport(inside, yaw);  // never leave anyone in the fog
            gate.SetPassable(false);
            inBossFight = true;
            busy = false;
            Sfx.Music("music_boss");
            yield return new WaitForSeconds(0.5f);
            if (boss != null && boss.Alive)
            {
                boss.Wake();
                hud.Boss(boss);
                cam.Shake(0.4f);
            }
        }

        IEnumerator Victory()
        {
            bossDown = true;
            inBossFight = false;
            yield return new WaitForSecondsRealtime(0.15f);
            slowmo = 0.3f; ApplyTimeScale();
            yield return new WaitForSecondsRealtime(1.4f);
            slowmo = 1f; ApplyTimeScale();
            hud.Boss(null);
            if (world.gate != null) world.gate.Dissolve();
            hud.Banner("WARDEN FELLED", "Varkhul, the Ashen Warden, returns to ash", Gold, 6f, 104);
            SaveGame();
            Sfx.Play("roar", boss.transform.position, 0.6f, 0f, 0.7f);
            if (player.Alive) player.Cinematic("WarCry", 2.7f);
            yield return new WaitForSecondsRealtime(3f);
            Sfx.Music("music_valley");
            yield return new WaitForSecondsRealtime(4f);
            hud.Toast("The valley is quiet. Rest, level up, and roam as you like.", 5f);
        }
    }
}
