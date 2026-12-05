using UnityEngine;

namespace GungeonOnline.Dev
{
    /// <summary>
    /// Harness only: GO_RAINBOW_RUN=host|both turns Rainbow mode on for the host's save (both: the friend's too).
    /// On the first floor the host opens the starting room's rainbow chest; GO_RAINBOW_PICK=guest|host picks one item.
    /// Both sides log RAINBOW lines: rainbow chests and ground items in the starting room, and items held.
    /// </summary>
    internal static class RainbowRunTest
    {
        static float floorAt = -1f, nextLog;
        static bool toggled, opened, picked;

        static string Mode => System.Environment.GetEnvironmentVariable("GO_RAINBOW_RUN");

        public static void Tick()
        {
            var mode = Mode;
            if (string.IsNullOrEmpty(mode) || !DevEnv.IsHarness || !GameManager.HasInstance || !GameStatsManager.HasInstance) return;
            bool host = !Session.NetSession.Active || Session.NetSession.IsHost;
            if (floorAt < 0f && (host || mode == "both"))
            {
                // Kept on until the first floor: the game turns it off for saves without the Bowler.
                GameStatsManager.Instance.SetFlag(GungeonFlags.BOWLER_ACTIVE_IN_FOYER, true);
                GameStatsManager.Instance.rainbowRunToggled = true;
                if (!toggled) { toggled = true; Plugin.Log.LogInfo("RAINBOW rainbow mode on for this save"); }
            }
            var gm = GameManager.Instance;
            if (!Session.NetSession.Active || gm.IsLoadingLevel || gm.Dungeon == null || Game.SceneObjects.InBreach || !Game.SceneObjects.OnDungeonFloor) return;
            var me = Game.PlayerSlots.Local;
            if (!me) return;
            float t = Time.realtimeSinceStartup;
            if (floorAt < 0f) { floorAt = t; foreach (var p in gm.AllPlayers) if (p) p.healthHaver.IsVulnerable = false; }
            var entrance = gm.Dungeon.data.Entrance;
            Chest rainbow = null;
            int rainbowChests = 0;
            foreach (var c in StaticReferenceManager.AllChests)
                if (c && c.IsRainbowChest && c.GetAbsoluteParentRoom() == entrance) { rainbowChests++; rainbow = c; }
            int ground = 0;
            PickupObject first = null;
            foreach (var d in StaticReferenceManager.AllDebris)
            {
                if (!d) continue;
                var p = d.GetComponentInChildren<PickupObject>();
                if (!p || p.PickupObjectId < 0 || (p is Gun g && g.CurrentOwner != null) || (p is CurrencyPickup)) continue;
                if (p.transform.position.GetAbsoluteRoom() != entrance) continue;
                ground++;
                if (!first) first = p;
            }

            if (host && !opened && rainbow && t - floorAt > 12f)
            {
                opened = true;
                Plugin.Log.LogInfo("RAINBOW host opens the rainbow chest");
                rainbow.ForceOpen(me);
            }
            string pickWho = System.Environment.GetEnvironmentVariable("GO_RAINBOW_PICK") ?? "guest";
            if (!picked && first && t - floorAt > 24f && pickWho == (host ? "host" : "guest"))
            {
                picked = true;
                Plugin.Log.LogInfo($"RAINBOW {(host ? "host" : "guest")} takes item {first.PickupObjectId} ({ground} on the ground)");
                me.WarpToPoint(first.sprite ? first.sprite.WorldCenter : (Vector2)first.transform.position);
                if (first is IPlayerInteractable pi) pi.Interact(me); else first.Pickup(me);
            }
            if (t < nextLog) return;
            nextLog = t + 3f;
            Plugin.Log.LogInfo($"RAINBOW {(host ? "host" : "guest")} rainbowRun={GameStatsManager.Instance.IsRainbowRun} rainbowChests={rainbowChests} opened={(rainbow ? rainbow.IsOpen : false)} ground={ground} passives={me.passiveItems.Count} actives={me.activeItems.Count} guns={me.inventory.AllGuns.Count}");
        }
    }
}
