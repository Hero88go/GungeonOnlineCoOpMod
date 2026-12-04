using System.Collections;
using GungeonOnline.Session;
using HarmonyLib;
using UnityEngine;

namespace GungeonOnline.Game
{
    /// <summary>
    /// The Resourceful Rat's Punch-Out online. On a friend's PC the Metal Gear Rat is the host's copy, and the copy is
    /// removed partway through the game's own death sequence: the sequence then stopped right after fading to white
    /// with every control locked (Krimson, 12-03). Friends run this version instead, which does not lean on the dying
    /// copy, and get their own Punch-Out. Only the host's fight drops keys and loot, so nothing is doubled.
    /// </summary>
    internal static class RatPunchout
    {
        static readonly bool FixOff = Dev.DevEnv.IsHarness && System.Environment.GetEnvironmentVariable("GO_NO_RATPUNCH_FIX") == "1";
        static bool running;
        static Dungeonator.Dungeon doneOn;

        public static void Install(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(MetalGearRatDeathController), "OnBossDeath"),
                prefix: new HarmonyMethod(typeof(RatPunchout), nameof(DeathPrefix)));
            h.Patch(AccessTools.Method(typeof(PlayerController), nameof(PlayerController.ReuniteWithOtherPlayer)),
                prefix: new HarmonyMethod(typeof(RatPunchout), nameof(NoPullPrefix)) { priority = Priority.First });
            h.Patch(AccessTools.Method(typeof(GenericIntroDoer), nameof(GenericIntroDoer.TriggerSequence)),
                prefix: new HarmonyMethod(typeof(RatPunchout), nameof(NoReplayIntroPrefix)));
            h.Patch(AccessTools.Method(typeof(PunchoutController), "TeardownPunchout"),
                prefix: new HarmonyMethod(typeof(RatPunchout), nameof(TeardownPrefix)));
        }

        /// <summary>
        /// Never pull anyone across the floor while the Rat's death or a Punch-Out runs: the two sides reach the
        /// Punch-Out a few seconds apart, and a pull then broke the host's Punch-Out.
        /// </summary>
        static bool NoPullPrefix(PlayerController __instance, PlayerController other)
        {
            if (!NetSession.Active || FixOff) return true;
            if (PunchoutController.IsActive || running || Busy(__instance) || Busy(other))
            {
                Plugin.Log.LogInfo("RatPunchout: no pull during the Rat's Punch-Out");
                return false;
            }
            return true;
        }

        /// <summary>
        /// After the friend's Punch-Out the host can send the Metal Gear Rat's copy once more; its boss intro then
        /// locked the friend's controls for good. The Rat's intro never plays twice on one floor.
        /// </summary>
        static bool NoReplayIntroPrefix(GenericIntroDoer __instance)
        {
            if (!Guest || FixOff || doneOn != GameManager.Instance.Dungeon || !__instance || !__instance.GetComponent<MetalGearRatController>()) return true;
            Plugin.Log.LogInfo("RatPunchout: Metal Gear Rat intro skipped, the Rat is already beaten on this floor");
            try { if (__instance.aiActor) __instance.aiActor.ToggleRenderers(false); } catch { }
            return false;
        }

        static readonly AccessTools.FieldRef<PlayerController, OverridableBool> DisableInput =
            AccessTools.FieldRefAccess<PlayerController, OverridableBool>("m_disableInput");

        static bool Busy(PlayerController p)
        {
            if (!p) return false;
            var o = DisableInput(p);
            return o != null && (o.HasOverride("metal gear death") || o.HasOverride("punchout"));
        }

        static bool Guest => NetSession.Active && !NetSession.IsHost;

        static bool DeathPrefix(MetalGearRatDeathController __instance)
        {
            if (!Guest || FixOff) return true;
            if (running || doneOn == GameManager.Instance.Dungeon)
            {
                // The host's copy can be sent again after its death; one Punch-Out per floor, keep the wreck hidden.
                try { if (__instance.aiActor) __instance.aiActor.ToggleRenderers(false); } catch { }
                return false;
            }
            doneOn = GameManager.Instance.Dungeon;
            try
            {
                if (__instance.aiAnimator) { __instance.aiAnimator.PlayUntilCancelled("death"); __instance.aiAnimator.PlayVfx("death"); }
            }
            catch { }
            Plugin.Instance.StartCoroutine(FriendDeath(__instance.PunchoutMinigamePrefab, __instance.GetComponent<MetalGearRatIntroDoer>(), __instance.aiActor));
            Plugin.Log.LogInfo("RatPunchout: Metal Gear Rat down, friend's Punch-Out starting");
            return false;
        }

        static IEnumerator FriendDeath(GameObject prefab, MetalGearRatIntroDoer intro, AIActor rat)
        {
            running = true;
            SuperReaperController.PreventShooting = true;
            foreach (var p in GameManager.Instance.AllPlayers) if (p) p.SetInputOverride("metal gear death");
            yield return new WaitForSeconds(2f);
            bool started = false;
            try
            {
                Pixelator.Instance.FadeToColor(0.75f, Color.white);
                Minimap.Instance.TemporarilyPreventMinimap = true;
                GameUIRoot.Instance.HideCoreUI(string.Empty);
                GameUIRoot.Instance.ToggleLowerPanels(false, false, string.Empty);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("RatPunchout: fade " + e.Message); }
            yield return new WaitForSeconds(3f);
            try { if (intro) intro.ModifyCamera(false); } catch { }
            yield return new WaitForSeconds(0.75f);
            try
            {
                var room = Object.FindObjectOfType<MetalGearRatRoomController>();
                if (room)
                {
                    room.TransformToDestroyedRoom();
                    // The friend stays where they are: moving them read as a new fight and pulled the host in.
                }
                foreach (var e in StaticReferenceManager.AllEnemies)
                    if (e && e.GetComponent<MetalGearRatController>()) e.ToggleRenderers(false);
                if (rat) rat.ToggleRenderers(false);
                if (prefab && !Object.FindObjectOfType<PunchoutController>())
                {
                    Object.Instantiate(prefab).GetComponent<PunchoutController>().Init();
                    started = true;
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("RatPunchout: start " + e); }
            yield return null;
            foreach (var p in GameManager.Instance.AllPlayers) if (p) p.ClearInputOverride("metal gear death");
            Pixelator.Instance.FadeToColor(1f, Color.white, true);
            if (!started)
            {
                // Never leave the friend on a white screen without controls.
                GameUIRoot.Instance.ShowCoreUI(string.Empty);
                GameUIRoot.Instance.ToggleLowerPanels(true, false, string.Empty);
            }
            yield return new WaitForSeconds(1f);
            Minimap.Instance.TemporarilyPreventMinimap = started;
            if (!started) Minimap.Instance.TemporarilyPreventMinimap = false;
            Plugin.Log.LogInfo("RatPunchout: friend's Punch-Out " + (started ? "running" : "could not start, control restored"));
            running = false;
        }

        /// <summary>The friend's own fight ends: keys and loot come only from the host's fight.</summary>
        static void TeardownPrefix(PunchoutController __instance)
        {
            if (!Guest || FixOff || !__instance.Opponent) return;
            Plugin.Log.LogInfo($"RatPunchout: friend's fight over (keys {__instance.Opponent.NumKeysDropped}, items {__instance.Opponent.DroppedRewardIds.Count}); loot comes from the host");
            __instance.Opponent.NumKeysDropped = 0;
            __instance.Opponent.DroppedRewardIds.Clear();
        }
    }
}
