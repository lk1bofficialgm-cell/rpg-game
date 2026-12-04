// Port of src/main.ts, lines 3889–4087 (part E): online play in the game — other players (ghosts), the shared party
// boss, the party HUD, the online menu tab, the title screen's account panel, pulling the cloud save.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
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
        // Online: other players, party panel, shared party boss
        // =====================================================================
        public static string zoneId() => (dungeon != null ? (dungeon.def.depth != null && dungeon.def.depth != 0 ? "depths" : $"dungeon:{dungeon.def.id}") : "world");
        /** In a party, inside the party's dungeon: the boss is shared. */
        public static bool partyBossHere() => online.party != null && zoneId() == $"dungeon:{online.party.dungeon}";

        public class Ghost { public Model m; public Knight k; public HTMLElement tag; public double x, z, face, tx, tz, tf; public string anim; public double seen; }
        public static Dictionary<string, Ghost> ghosts = new Dictionary<string, Ghost>();
        public static double onlineT = 0, lastPX = 0, lastPZ = 0;
        public static void updateOnline(double realDt)
        {
            // PORT: entries are copied (ToList) before deleting from the map while looping over it
            if (!online.signedIn) { foreach (var kv in ghosts.ToList()) { var n = kv.Key; var g = kv.Value; scene.remove(g.m.root); g.tag.remove(); ghosts.Remove(n); } return; }
            onlineT += realDt;
            var playing = mode == "play" || mode == "menu" || mode == "shop" || mode == "dialog";
            if (onlineT > 0.33 && playing)
            {
                var moved = Math.hypot(P.x - lastPX, P.z - lastPZ) / onlineT;
                lastPX = P.x; lastPZ = P.z; onlineT = 0;
                // void netTick({...}).then(syncPartyBoss)
                async Task then(Task p) { await p; Engine.queueMicrotask(syncPartyBoss); }
                Engine.fire(then(netTick(new TickState
                {
                    zone = zoneId(), x = P.x, z = P.z, face = P.face, hp = Math.round(P.hp), maxHp = P.maxHp,
                    anim = P.state == "dead" ? "dead" : P.state == "attack" ? "attack" : moved > 0.8 ? "walk" : "idle",
                    tier = Math.max(0, heroTier), level = P.lvl,
                })));
            }
            // other players: smooth movement toward their last reported spot
            var now = JS.now();
            foreach (var o in online.others)
            {
                Ghost g;
                ghosts.TryGetValue(o.name, out g);
                if (g == null)
                {
                    var m = knightModel(o.mate ? "hero" : "guard", 0.9);
                    scene.add(m.root);
                    var tag = document.createElement("div");
                    tag.className = "nametag player";
                    floatLayer.append(tag);
                    g = new Ghost { m = m, k = m.anim, tag = tag, x = o.x, z = o.z, face = o.face, tx = o.x, tz = o.z, tf = o.face, anim = "", seen = now };
                    ghosts[o.name] = g;
                }
                g.tx = o.x; g.tz = o.z; g.tf = o.face; g.seen = now;
                g.tag.innerHTML = $"<b>{o.name}</b><span>{(o.isBot ? "Bot · " : "")}LV {JS.str(o.level)}{(o.mate ? " · Party" : "")}</span><i style=\"width:{JS.str(Math.max(0, (o.hp / o.maxHp) * 100))}%\"></i>";
                if (o.anim != g.anim)
                {
                    g.anim = o.anim;
                    if (g.k != null)
                    {
                        if (o.anim == "attack") g.k.play("Slash", new PlayOpts { restart = true, once = true, speed = 2.6, fade = 0.06 });
                        else g.k.play(o.anim == "walk" ? "Run" : "Idle", new PlayOpts { fade = 0.2 });
                    }
                }
            }
            foreach (var kv in ghosts.ToList())
            {
                var n = kv.Key; var g = kv.Value;
                if (now - g.seen > 2500) { scene.remove(g.m.root); g.tag.remove(); ghosts.Remove(n); continue; }
                var k = 1 - Math.exp(-realDt * 8);
                g.x += (g.tx - g.x) * k; g.z += (g.tz - g.z) * k;
                g.face = angLerp(g.face, g.tf, k);
                var y = groundY(g.x, g.z);
                g.m.root.position.set(g.x, y, g.z);
                g.m.root.rotation.y = g.face;
                g.k?.update(realDt);
                var (sx, sy, vis) = project(g.x, y + 2.5, g.z);
                g.tag.style.display = vis && playing ? "block" : "none";
                g.tag.style.setTranslate(sx, sy, -50, -100); // `translate(${sx}px, ${sy}px) translate(-50%, -100%)`
            }
            renderPartyHud();
        }
        public static async Task netTick(TickState s) { await tick(s); }

        /** Keep the local boss in step with the party's shared health bar. */
        public static void syncPartyBoss()
        {
            var p = online.party;
            if (p == null || !partyBossHere()) return;
            var boss = enemies.FirstOrDefault((e) => e.T.boss && e.state != "dead");
            if (boss == null) return;
            if (p.bossMax > 0)
            {
                var left = Math.max(0, p.bossMax - p.bossDamage);
                if (boss.partyMax == null || boss.partyMax == 0) { boss.partyMax = p.bossMax; boss.hp = left; }
                else boss.hp = Math.min(boss.hp, left);
            }
            if (p.status == "won" || (p.bossMax > 0 && boss.hp <= 0))
            {
                toast("Your party defeated the boss!", "big");
                killEnemy(boss);
            }
        }

        public static HTMLElement partyEl;
        public static string partyHtml = "";
        public static void renderPartyHud()
        {
            var p = online.party;
            var html = p == null || mode == "title" ? "" : $@"
    <div class=""phead"">Party <b>{p.code}</b></div>
    {string.Join("", p.members.Select((m) => $"<div class=\"pm {(m.online ? "" : "off")}\"><span>{m.name}{(m.isBot ? " <small>bot</small>" : "")}</span><i><b style=\"width:{JS.str(Math.max(0, (m.hp / Math.max(1, m.maxHp)) * 100))}%\"></b></i></div>"))}
    {(p.bossMax > 0 ? $"<div class=\"pboss {p.status}\"><span>{(p.status == "won" ? "Boss defeated!" : "Shared boss")}</span><i><b style=\"width:{JS.str(Math.max(0, (1 - p.bossDamage / p.bossMax) * 100))}%\"></b></i></div>" : "")}";
            if (html != partyHtml) { partyHtml = html; partyEl.innerHTML = html; partyEl.hidden = html.Length == 0; }
        }

        /** Menu tab: account and party. */
        public static void renderOnlineTab(HTMLElement body)
        {
            if (!online.signedIn)
            {
                body.innerHTML = @"
    <div class=""cols"">
      <section>
        <div class=""label"">Account</div>
        <div class=""offline""><span class=""tag dim"">Offline</span><p>You are playing on this device only.</p></div>
        <p class=""hint"">To sign in, open Settings, choose Save and quit to title, then choose Play online. Your game is saved first.</p>
      </section>
      <section>
        <div class=""label"">What you get</div>
        <ul class=""tips""><li>Your save follows you to any phone or computer.</li><li>You see other players in the valley.</li><li>A party fights the same boss together.</li></ul>
      </section>
    </div>";
                return;
            }
            var p = online.party;
            // z.replace('dungeon:', '') replaces the first match only
            string where(string z) => string.IsNullOrEmpty(z) ? "In a menu" : z == "world" ? "In the valley" : (DUNGEONS.FirstOrDefault((d) => $"dungeon:{d.id}" == z)?.name ?? (z.IndexOf("dungeon:", StringComparison.Ordinal) is int at && at >= 0 ? z.Remove(at, 8) : z));
            body.innerHTML = $@"
    <div class=""cols"">
      <section>
        <div class=""label"">Account</div>
        <div class=""setting""><span>Signed in as <b>{online.name}</b></span><button id=""o-out"" class=""rbtn"">Sign out</button></div>
        <p class=""hint"">Your game saves to the cloud while you are signed in.</p>
        {(p != null ? "" : @"
        <div class=""label"">Join a party</div>
        <div class=""setting""><input id=""o-code"" class=""tin"" placeholder=""Party code"" aria-label=""Party code"" maxlength=""8"" autocapitalize=""characters"" autocomplete=""off"" spellcheck=""false""><button id=""o-join"" class=""rbtn"">Join</button></div>
        <p class=""hint"">Ask a friend for their party code and type it here.</p>
        <div class=""label"">Or start one</div>
        <p class=""hint"">A party fights the boss of the Mossy Crypt together. You get a code to share.</p>
        <div class=""setting-btns""><button id=""o-make"" class=""rbtn primary"">Start a party</button></div>")}
        <p class=""formmsg"" id=""o-msg"" role=""status"">{online.error}</p>
      </section>
      {(p != null ? $@"
      <section>
        <div class=""label"">Your party <b class=""count"">{JS.str(p.members.Count)}</b></div>
        <div class=""pcodebox""><span class=""tag"">Code</span><b class=""pcode"">{p.code}</b><p>Give this code to friends. Everyone in the party hits the same boss in {(DUNGEONS.FirstOrDefault((d) => d.id == p.dungeon)?.name ?? p.dungeon)}.</p></div>
        <ul class=""plist"">{string.Join("", p.members.Select((m) => $"<li class=\"{(m.online ? "" : "off")}\"><b>{m.name}{(m.isBot ? " <small>bot</small>" : "")}</b><span>{(m.online ? where(m.zone) : "Away")}</span><div class=\"meter hpm\" style=\"--cuts:5\"><i style=\"width:{JS.str(Math.max(0, Math.min(100, (m.hp / Math.max(1, m.maxHp)) * 100)))}%\"></i></div><em>{JS.str(m.hp)} / {JS.str(m.maxHp)}</em></li>"))}</ul>
        {(p.log.Count > 0 ? $"<div class=\"label\">Party log</div><div class=\"plog\">{string.Join("", p.log.Select((l) => $"<div>{l}</div>"))}</div>" : "")}
        <div class=""setting-btns""><button id=""o-leave"" class=""rbtn danger"">Leave party</button></div>
      </section>" : "")}
    </div>";
            void msg(string t) { var el = document.getElementById("o-msg"); if (el != null) el.textContent = Regex.IsMatch(t, "fetch|network|unreachable", RegexOptions.IgnoreCase) ? "Could not reach the server. Check your connection and try again." : t; }
            byId("o-out").onclick = _ => { signOut(); renderMenu(); };
            var mk = document.getElementById("o-make");
            // createParty('crypt').then(() => renderMenu()).catch((e) => msg(e.message))
            async Task make() { try { await createParty("crypt"); renderMenu(); } catch (Exception e) { msg(e.Message); } }
            if (mk != null) mk.onclick = _ => Engine.fire(make());
            var jn = document.getElementById("o-join");
            async Task joinThen(string code) { try { await joinParty(code); renderMenu(); } catch (Exception e) { msg(e.Message); } }
            void join()
            {
                var code = byId("o-code").value.Trim();
                if (code.Length == 0) { msg("Type the party code first."); byId("o-code").focus(); return; }
                Engine.fire(joinThen(code));
            }
            if (jn != null) { jn.onclick = _ => join(); byId("o-code").onkeydown = (e) => { if (e.key == "Enter") join(); }; }
            var lv = document.getElementById("o-leave");
            async Task leave() { try { await leaveParty(); renderMenu(); } catch (Exception e) { msg(e.Message); } }
            if (lv != null) lv.onclick = _ => Engine.fire(leave());
        }

        /** Title screen: sign in / sign up panel. */
        public static void showAccountPanel()
        {
            var box = byId("title-menu");
            box.innerHTML = $@"
    <div class=""acct"">
      <div class=""acct-title"">Play online</div>
      <p class=""acct-note"">Your save follows you to any device, and you can fight in a party. New here? Pick a name and a password, then choose Create account.</p>
      <label class=""field""><span>Player name</span><input id=""a-name"" class=""tin"" maxlength=""16"" autocomplete=""username"" autocapitalize=""off"" spellcheck=""false"" value=""{online.name}""></label>
      <label class=""field""><span>Password <small>6 characters or more</small></span><input id=""a-pass"" class=""tin"" type=""password"" autocomplete=""current-password""></label>
      <p class=""formmsg"" id=""a-msg"" role=""status""></p>
      <button id=""a-in"" class=""primary""><span>Sign in</span></button>
      <button id=""a-up""><span>Create account</span></button>
      <button id=""a-back""><span>Back</span></button>
    </div>";
            void msg(string t, bool wait = false) { var el = byId("a-msg"); el.textContent = t; el.classList.toggle("wait", wait); }
            async Task run(Func<string, string, Task> fn)
            {
                string n = byId("a-name").value.Trim(), pw = byId("a-pass").value;
                // Say what is missing before asking the server.
                if (n.Length == 0) { msg("Type a player name first."); byId("a-name").focus(); return; }
                if (pw.Length < 6) { msg("The password needs 6 characters or more."); byId("a-pass").focus(); return; }
                msg("Connecting…", true);
                try
                {
                    await fn(n, pw);
                    await pullCloudSave();
                    sfx.level();
                    showTitle();
                }
                catch (Exception e)
                {
                    var m = e.Message;
                    msg(Regex.IsMatch(m, "fetch|network|unreachable", RegexOptions.IgnoreCase) ? "Could not reach the server. Check your connection and try again." : m);
                }
            }
            // go(fn) returns the async click handler
            Action<Event> go(Func<string, string, Task> fn) => _ => Engine.fire(run(fn));
            byId("a-in").onclick = go(signIn);
            byId("a-up").onclick = go(signUp);
            byId("a-back").onclick = _ => showTitle();
            byId("a-pass").onkeydown = (e) => { if (e.key == "Enter") byId("a-in").click(); };
        }
        /** After signing in: the cloud save wins if there is one; otherwise upload this device's save. */
        public static async Task pullCloudSave()
        {
            var me = await fetchMe();
            if (me.save != null && (me.save.isObject || me.save.isArray)) // me.save && typeof me.save === 'object'
            {
                try { localStorage.setItem(SAVE_KEY, JSON.stringify(me.save)); } catch { /* ignore */ }
            }
            else
            {
                var local = loadSave();
                if (local != null) cloudSave(local, true);
            }
        }
    }
}
