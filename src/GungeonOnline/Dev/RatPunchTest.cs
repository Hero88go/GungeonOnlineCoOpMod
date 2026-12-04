using UnityEngine;

namespace GungeonOnline.Dev
{
    /// <summary>
    /// Harness only (GO_RAT_TEST=1, use with GO_CUSTOM_AT + GO_CUSTOM_NAME=ss_resourcefulrat): the host warps both
    /// players into the Metal Gear Rat room and kills it once it fights; both sides log RATTEST lines showing whether
    /// the Punch-Out starts on each screen, who boxes and how it ends. GO_RAT_WIN_AT=N: N s into the Punch-Out, this
    /// side knocks the Rat out (GO_RAT_WIN_WHO=host|guest|both, default both).
    /// </summary>
    internal static class RatPunchTest
    {
        static int phase;
        static float engagedAt = -1f, nextLog, punchSince = -1f;
        static bool winDone, sawPunch;

        static bool On => System.Environment.GetEnvironmentVariable("GO_RAT_TEST") == "1";

        public static void Tick()
        {
            if (!On || !DevEnv.IsHarness || !Session.NetSession.Active || !GameManager.HasInstance) return;
            var gm = GameManager.Instance;
            if (gm.IsLoadingLevel || gm.Dungeon == null) return;
            float t = Time.realtimeSinceStartup;
            var roomCtl = Object.FindObjectOfType<MetalGearRatRoomController>();
            var pc = Object.FindObjectOfType<PunchoutController>();
            if (pc && punchSince < 0f) { punchSince = t; sawPunch = true; Plugin.Log.LogInfo($"RATTEST punchout started on this screen ({Who}) boxer={pc.Player.name} cultist={pc.CoopCultist.gameObject.activeSelf}"); }
            if (!pc && punchSince >= 0f) { Plugin.Log.LogInfo($"RATTEST punchout ended on this screen ({Who}) after {t - punchSince:F0}s"); punchSince = -1f; }

            if (Session.NetSession.IsHost && roomCtl && phase < 2) HostDrive(t, gm, roomCtl);

            if (pc && !winDone && float.TryParse(System.Environment.GetEnvironmentVariable("GO_RAT_WIN_AT"), out var winAt) && t - punchSince >= winAt)
            {
                winDone = true;
                if (Session.NetSession.IsHost)
                {
                    pc.Opponent.NumKeysDropped = 1;
                    pc.Opponent.DroppedRewardIds.Add(GlobalItemIds.RatKey);
                    Plugin.Log.LogInfo("RATTEST host wins (1 key + 1 item)");
                    pc.DoWinFade(true);
                }
                else
                {
                    pc.Opponent.NumKeysDropped = 2;
                    Plugin.Log.LogInfo("RATTEST guest loses (its 2 keys must not appear)");
                    pc.DoLoseFade(true);
                }
            }

            if (t < nextLog) return;
            nextLog = t + 2f;
            var me = Game.PlayerSlots.Local;
            int peds = 0, pickups = 0, notes = 0;
            foreach (var r in Object.FindObjectsOfType<RewardPedestal>()) if (r && r.gameObject.activeInHierarchy) peds++;
            foreach (var p in Object.FindObjectsOfType<PickupObject>()) if (p && p.gameObject.activeInHierarchy && p.PickupObjectId == GlobalItemIds.RatKey) pickups++;
            foreach (var n in Object.FindObjectsOfType<NoteDoer>()) if (n && n.gameObject.activeInHierarchy) notes++;
            string pcs = pc ? $"punch=on in={PunchoutController.IsActive} boxer={pc.Player.state?.GetType().Name ?? "-"} hp={pc.Player.Health:F0} rat={pc.Opponent.state?.GetType().Name ?? "-"} ratHp={pc.Opponent.Health:F0} ratDead={pc.Opponent.IsDead}" : "punch=off";
            Plugin.Log.LogInfo($"RATTEST {Who} phase={phase} ratRoom={(bool)roomCtl} {pcs} myInput={(me ? me.CurrentInputState.ToString() : "-")} vuln={(me ? me.healthHaver.IsVulnerable : false)} seen={sawPunch} peds={peds} ratKeys={pickups} notes={notes} ratBoss={RatAlive()}");
        }

        static string Who => Session.NetSession.IsHost ? "host" : "guest";

        static string RatAlive()
        {
            foreach (var e in StaticReferenceManager.AllEnemies)
                if (e && e.GetComponent<MetalGearRatController>()) return e.healthHaver && !e.healthHaver.IsDead ? $"alive({e.healthHaver.GetCurrentHealth():F0})" : "dead";
            return "none";
        }

        static void HostDrive(float t, GameManager gm, MetalGearRatRoomController roomCtl)
        {
            var ws = Replication.WorldSync.Instance;
            if (phase == 0)
            {
                if (ws == null || ws.ReadyPeers < DevEnv.ExpectPlayers - 1) return;
                var room = roomCtl.transform.position.GetAbsoluteRoom();
                if (room == null) return;
                int i = 0;
                foreach (var p in gm.AllPlayers)
                {
                    if (!p) continue;
                    p.healthHaver.IsVulnerable = false;
                    var spot = room.GetCenteredVisibleClearSpot(2, 2);
                    p.WarpToPoint(spot.ToVector2() + new Vector2(0.5f + 2 * i, -3f));
                    i++;
                }
                Plugin.Log.LogInfo($"RATTEST host warped {i} players into {room.GetRoomName()}");
                phase = 1;
                return;
            }
            AIActor rat = null;
            foreach (var e in StaticReferenceManager.AllEnemies) if (e && e.GetComponent<MetalGearRatController>() && e.healthHaver && !e.healthHaver.IsDead) rat = e;
            if (!rat) return;
            if (engagedAt < 0f)
            {
                if (rat.HasBeenEngaged && !GameManager.IsBossIntro) { engagedAt = t; Plugin.Log.LogInfo("RATTEST host Metal Gear Rat engaged"); }
                return;
            }
            if (t - engagedAt < 6f) return;
            Plugin.Log.LogInfo("RATTEST host kills the Metal Gear Rat");
            rat.healthHaver.ApplyDamage(1e6f, Vector2.zero, "harness", CoreDamageTypes.None, DamageCategory.Unstoppable, true);
            phase = 2;
        }
    }
}
