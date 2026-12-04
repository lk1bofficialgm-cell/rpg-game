// Port of src/online.ts
// Embervale online: accounts, cloud saves, presence and parties.
// Talks to the Brain server. Everything here is optional: offline play still works.

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Embervale
{
    public class Other
    {
        public string name; public double x; public double z; public double face; public double hp; public double maxHp; public string anim; public double tier; public double level; public bool isBot; public bool mate;
    }
    public class PartyMember { public string name; public double hp; public double maxHp; public string zone; public bool online; public bool isBot; }
    public class Party
    {
        public string code; public string dungeon; public double bossMax; public double bossDamage; public string status; /* 'open' | 'fighting' | 'won' */ public List<string> log = new List<string>();
        public List<PartyMember> members = new List<PartyMember>();
    }

    /** The exported `online` object of online.ts. */
    public class OnlineState
    {
        public string token = "";
        public string name = "";
        public Party party = null;
        public List<Other> others = new List<Other>();
        public string error = "";
        /** boss damage dealt since the last tick (sent to the party) */
        public double bossDmg = 0;
        public double bossBase = 0;
        public double lastOk = 0;
        public bool signedIn { get { return !string.IsNullOrEmpty(this.token); } }
    }

    /** What tick() sends: the object main.ts passes (same field names). */
    public class TickState { public string zone; public double x; public double z; public double face; public double hp; public double maxHp; public string anim; public double tier; public double level; }

    public static partial class Online
    {
        static readonly string apiParam = location.param("api");
        // Only local test servers may override the address.
        public static readonly string API = !string.IsNullOrEmpty(apiParam) && Regex.IsMatch(apiParam, @"^http:\/\/localhost:\d+\/api\/game$", RegexOptions.ECMAScript) && !apiParam.EndsWith("\n") ? apiParam : "https://brain-xi-lilac.vercel.app/api/game";
        const string TOKEN_KEY = "embervale-token";
        const string NAME_KEY = "embervale-name";

        public static OnlineState online = new OnlineState();

        static Online()
        {
            try
            {
                online.token = localStorage.getItem(TOKEN_KEY) ?? "";
                online.name = localStorage.getItem(NAME_KEY) ?? "";
            }
            catch { /* private mode */ }
        }

        /** Use a token given directly (bot runner) instead of a stored one. */
        public static void useToken(string token, string name = "")
        {
            online.token = token;
            online.name = name;
        }

        /** Returns the reply as a J value (TS: call<T>); `body` is a J object or null. */
        static async Task<J> call(string action, J body = null)
        {
            var headers = new Dictionary<string, string> { { "Content-Type", "application/json" } };
            if (!string.IsNullOrEmpty(online.token)) headers["Authorization"] = $"Bearer {online.token}";
            // { action, ...body }
            var send = J.obj().set("action", action);
            if (body != null) foreach (var key in body.keys) send.set(key, body[key]);
            var r = await Net.postJson(API, headers, JSON.stringify(send));
            // r.json().catch(() => ({ error: 'Server unreachable' }))   (a failed request has no body: same answer)
            J data;
            if (!JSON.tryParse(r.text, out data)) data = J.obj().set("error", "Server unreachable");
            if (!r.ok || data["error"].truthy)
            {
                if (r.status == 401 && action != "login" && action != "signup") signOut();
                throw new Exception(data["error"].truthy ? (data["error"].str ?? JSON.stringify(data["error"])) : $"Error {r.status}");
            }
            return data;
        }

        static void remember(string token, string name)
        {
            online.token = token; online.name = name;
            try { localStorage.setItem(TOKEN_KEY, token); localStorage.setItem(NAME_KEY, name); } catch { /* ignore */ }
        }

        public static async Task signUp(string name, string password)
        {
            var r = await call("signup", J.obj().set("name", name).set("password", password));
            if (r["player"].isNull) throw new Exception($"Cannot read properties of {(r["player"].isUndefined ? "undefined" : "null")} (reading 'name')"); // PORT: what `r.player.name` does in JS when the reply has no player
            remember(r["token"].str, r["player"]["name"].str);
        }
        public static async Task signIn(string name, string password)
        {
            var r = await call("login", J.obj().set("name", name).set("password", password));
            if (r["player"].isNull) throw new Exception($"Cannot read properties of {(r["player"].isUndefined ? "undefined" : "null")} (reading 'name')"); // PORT: what `r.player.name` does in JS when the reply has no player
            remember(r["token"].str, r["player"]["name"].str);
        }
        public static void signOut()
        {
            online.token = ""; online.name = ""; online.party = null; online.others = new List<Other>();
            try { localStorage.removeItem(TOKEN_KEY); localStorage.removeItem(NAME_KEY); } catch { /* ignore */ }
        }

        /** What fetchMe() gives: TS `{ player: { name; partyId }, save }`. `save` is null when the account has no cloud save. */
        public class MePlayer { public string name; public string partyId; }
        public class MeResult { public MePlayer player; public J save; }

        /** Account info + the cloud save. */
        public static async Task<MeResult> fetchMe()
        {
            var r = await call("me");
            return new MeResult
            {
                player = new MePlayer { name = r["player"]["name"].str, partyId = r["player"]["partyId"].str },
                save = r["save"].isNull ? null : r["save"],
            };
        }

        static double saveTimer = 0;
        static J pendingSave = null;
        /** Upload the save (at most every 15 s; `now` forces it). */
        public static void cloudSave(J save, bool now = false)
        {
            if (string.IsNullOrEmpty(online.token)) return;
            pendingSave = save;
            double t = DateNow();
            if (!now && t - saveTimer < 15000) return;
            saveTimer = t;
            var s = pendingSave;
            pendingSave = null;
            async Task send() { try { await call("save", J.obj().set("save", s)); } catch { /* try again next time */ } }
            Engine.fire(send());
        }

        public static async Task<Party> createParty(string dungeon = "crypt")
        {
            var r = await call("party_create", J.obj().set("dungeon", dungeon));
            online.party = readParty(r["party"]);
            return online.party;
        }
        public static async Task<Party> joinParty(string code)
        {
            var r = await call("party_join", J.obj().set("code", code));
            online.party = readParty(r["party"]);
            return online.party;
        }
        public static async Task leaveParty()
        {
            await call("party_leave");
            online.party = null;
        }

        static bool ticking = false;
        /** Send where I am; get back who's near me and my party. */
        public static async Task tick(TickState state)
        {
            if (string.IsNullOrEmpty(online.token) || ticking) return;
            ticking = true;
            double bossDmg = online.bossDmg;
            online.bossDmg = 0;
            try
            {
                // { ...state, bossDmg, bossBase: online.bossBase }
                var r = await call("tick", J.obj().set("zone", state.zone).set("x", state.x).set("z", state.z).set("face", state.face).set("hp", state.hp).set("maxHp", state.maxHp)
                    .set("anim", state.anim).set("tier", state.tier).set("level", state.level).set("bossDmg", bossDmg).set("bossBase", online.bossBase));
                online.others = readOthers(r["others"]);
                online.party = readParty(r["party"]);
                online.error = "";
                online.lastOk = DateNow();
            }
            catch (Exception e)
            {
                online.bossDmg += bossDmg; // don't lose the damage
                online.error = e.Message;
            }
            finally
            {
                ticking = false;
            }
        }

        // ---- PORT: helpers that stand in for things TypeScript does by itself ----

        /** PORT: Date.now() (milliseconds since 1970; JS.now() counts from start-up, which would hold back the first cloud save). */
        static double DateNow() { return System.Math.Floor((DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds); }

        /** PORT: the reply's `others` array as typed objects (TS uses the parsed JSON directly; same field names). */
        static List<Other> readOthers(J list)
        {
            var others = new List<Other>();
            foreach (var o in list.items)
                others.Add(new Other
                {
                    name = o["name"].str, x = o["x"].num, z = o["z"].num, face = o["face"].num, hp = o["hp"].num, maxHp = o["maxHp"].num, anim = o["anim"].str,
                    tier = o["tier"].num, level = o["level"].num, isBot = o["isBot"].truthy, mate = o["mate"].truthy,
                });
            return others;
        }

        /** PORT: the reply's `party` object (or null) as a typed object (same field names). */
        static Party readParty(J p)
        {
            if (p == null || p.isNull) return null;
            var party = new Party { code = p["code"].str, dungeon = p["dungeon"].str, bossMax = p["bossMax"].num, bossDamage = p["bossDamage"].num, status = p["status"].str };
            foreach (var l in p["log"].items) party.log.Add(l.str);
            foreach (var m in p["members"].items)
                party.members.Add(new PartyMember { name = m["name"].str, hp = m["hp"].num, maxHp = m["maxHp"].num, zone = m["zone"].str, online = m["online"].truthy, isBot = m["isBot"].truthy });
            return party;
        }
    }
}
