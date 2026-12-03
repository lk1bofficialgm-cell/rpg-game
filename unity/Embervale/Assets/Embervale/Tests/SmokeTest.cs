using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Embervale.Tests
{
    /// <summary>
    /// Plays the game by itself: boots the valley, starts, fights, dies and respawns, rests at a shrine,
    /// walks into the fog and kills the Warden. Any error or exception logged along the way fails the test.
    /// </summary>
    public class SmokeTest : IPrebuildSetup
    {
        public void Setup()
        {
#if UNITY_EDITOR
            // run the project setup (URP, scene) before play mode; the editor code lives in another assembly
            var t = System.Type.GetType("Embervale.EditorTools.EmbervaleSetup, Embervale.Editor");
            t?.GetMethod("Setup")?.Invoke(null, new object[] { false });
#endif
        }

        static IEnumerator Until(System.Func<bool> ok, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!ok())
            {
                if (Time.realtimeSinceStartup > end) Assert.Fail("timed out waiting for: " + what);
                yield return null;
            }
        }

        static IEnumerator Wait(float seconds) { yield return new WaitForSecondsRealtime(seconds); }

        [UnityTest, Timeout(600000)]
        public IEnumerator PlayThrough()
        {
            new GameObject("Game").AddComponent<Game>();
            yield return Until(() => Game.I != null && Game.I.Ready && Game.I.enemies.Count > 0, 240f, "the valley to build");
            var g = Game.I;
            Assert.IsNotNull(g.boss, "no boss spawned");
            Assert.Greater(g.enemies.Count, 10, "too few enemies");
            Debug.Log("[smoke] built: " + g.enemies.Count + " enemies, terrain " + (g.world.terrain != null));

            g.StartGame(fresh: true);
            yield return Wait(3f);
            Assert.IsTrue(g.player.Alive, "the knight died standing at the shrine");
            float ground = g.world.GroundY(g.player.transform.position);
            Assert.Less(Mathf.Abs(g.player.transform.position.y - ground), 1.5f, "the knight is not on the ground");

            // walk into a fight
            Enemy foe = null;
            foreach (var e in g.enemies) if (!e.kind.boss) { foe = e; break; }
            g.player.Respawn(foe.transform.position + Vector3.back * 4f, 0f);
            yield return Wait(8f);
            Debug.Log("[smoke] after fight: hp " + g.player.hp + "/" + g.player.MaxHp + "  foe hp " + foe.hp);

            // hit the foe until it dies: embers should go up
            int before = g.embers;
            if (foe.Alive) foe.TakeHit(99999f, g.player.transform.position, 999f);
            yield return Wait(1f);
            Assert.IsFalse(foe.Alive, "foe did not die");
            Assert.Greater(g.embers, before, "no embers for the kill");

            // die and come back at the shrine
            if (g.player.Alive) g.player.TakeHit(999999f, foe.transform.position, true);
            yield return Until(() => g.State == Game.Mode.Dead, 5f, "the death screen");
            yield return Until(() => g.State == Game.Mode.Playing && g.player.Alive, 30f, "respawn");
            Assert.AreEqual(g.player.MaxHp, g.player.hp, 0.01f, "not healed after respawn");
            Assert.IsTrue(foe.Alive, "foes did not come back after death");
            Assert.Greater(g.LostEmberCount, 0, "embers were not dropped");

            // rest at the shrine
            g.player.Respawn(g.world.shrineA + Vector3.back * 2.5f, 0f);
            yield return Wait(0.5f);
            g.Interact();
            Assert.IsTrue(g.Resting, "could not rest at the shrine");
            yield return Wait(2f);
            g.LeaveRest();
            yield return Until(() => g.player.IsFree, 5f, "standing up from the shrine");

            // the fog gate and the Warden
            g.player.Respawn(g.world.gatePos + Vector3.back * 2.5f, 0f);
            yield return Wait(0.5f);
            g.Interact();
            yield return Until(() => g.InBossFight, 6f, "entering the fog");
            Assert.Greater(g.player.transform.position.z, g.world.gatePos.z, "the knight did not walk through the fog");
            yield return Wait(4f);
            g.boss.TakeHit(g.boss.maxHp * 0.6f, g.player.transform.position, 0f);
            yield return Wait(3f);
            Assert.IsTrue(g.boss.Phase2, "the Warden did not enter phase 2");
            g.boss.TakeHit(999999f, g.player.transform.position, 999f);
            yield return Until(() => g.BossDown, 5f, "the Warden to fall");
            yield return Wait(8f);
            Assert.IsFalse(g.InBossFight);
            Debug.Log("[smoke] done. level " + g.player.level + " embers " + g.embers);
        }
    }
}
