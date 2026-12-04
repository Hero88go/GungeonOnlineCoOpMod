using UnityEngine;

namespace GungeonOnline.Dev
{
    /// <summary>
    /// Harness only, with GO_BOSS_TOUR=1: GO_MASTER_HIT=none|guest|host|guestblocked. 3 s into the boss fight the
    /// chosen side takes one real hit on its own player (guestblocked: the friend is invulnerable, so the hit must not
    /// count). Every player copy is made hittable as in real play. Both sides log MASTERTEST lines: the boss room's
    /// "player took damage" flag and whether a Master Round pedestal appeared.
    /// </summary>
    internal static class MasterTest
    {
        static float engagedAt = -1f, nextLog;
        static bool hitDone;

        static string Mode => System.Environment.GetEnvironmentVariable("GO_MASTER_HIT");

        public static void Tick()
        {
            var mode = Mode;
            if (string.IsNullOrEmpty(mode) || !DevEnv.IsHarness || !Session.NetSession.Active || !GameManager.HasInstance) return;
            var gm = GameManager.Instance;
            if (gm.IsLoadingLevel || gm.Dungeon == null) return;
            var me = Game.PlayerSlots.Local;
            if (!me || me.CurrentRoom == null) return;
            float t = Time.realtimeSinceStartup;
            bool host = Session.NetSession.IsHost;
            var room = me.CurrentRoom;

            if (engagedAt < 0f)
            {
                foreach (var e in StaticReferenceManager.AllEnemies)
                    if (e && e.healthHaver && e.healthHaver.IsBoss && !e.healthHaver.IsDead && e.HasBeenEngaged && e.ParentRoom == room && !GameManager.IsBossIntro)
                    { engagedAt = t; me.healthHaver.IsVulnerable = false; Plugin.Log.LogInfo($"MASTERTEST {(host ? "host" : "guest")} boss engaged in {room.GetRoomName()}"); break; }
            }
            else if (!hitDone && t - engagedAt > 3f)
            {
                hitDone = true;
                // Real play: the other machine's player copy can be hit; the harness had made everyone invulnerable.
                foreach (var p in gm.AllPlayers) if (p && p != me) p.healthHaver.IsVulnerable = true;
                string who = host ? "host" : "guest";
                if (mode == who || (mode == "guestblocked" && !host))
                {
                    me.healthHaver.IsVulnerable = mode != "guestblocked";
                    float before = me.healthHaver.GetCurrentHealth() + me.healthHaver.Armor;
                    me.healthHaver.ApplyDamage(0.5f, Vector2.right, "harness", CoreDamageTypes.None, DamageCategory.Normal, false);
                    float after = me.healthHaver.GetCurrentHealth() + me.healthHaver.Armor;
                    me.healthHaver.IsVulnerable = false;
                    Plugin.Log.LogInfo($"MASTERTEST {who} took a hit ({mode}) hp+armor {before:F1} -> {after:F1} roomFlag={room.PlayerHasTakenDamageInThisRoom}");
                }
            }

            if (engagedAt < 0f || t < nextLog) return;
            nextLog = t + 3f;
            int master = 0, peds = 0;
            int token = gm.Dungeon.BossMasteryTokenItemId;
            foreach (var rp in Object.FindObjectsOfType<RewardPedestal>())
            {
                if (!rp || !rp.gameObject.activeInHierarchy) continue;
                peds++;
                if (rp.contents && rp.contents.PickupObjectId == token) master++;
            }
            Plugin.Log.LogInfo($"MASTERTEST {(host ? "host" : "guest")} mode={mode} roomFlag={room.PlayerHasTakenDamageInThisRoom} given={gm.Dungeon.HasGivenMasteryToken} pedestals={peds} masterRounds={master} tokens={me.MasteryTokensCollectedThisRun}");
        }
    }
}
