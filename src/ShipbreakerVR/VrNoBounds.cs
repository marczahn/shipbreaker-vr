using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release (Raik, 2026-11-08): the yard's boundary off, to fly out
    // farther for tests. The game checks the player against its playable area in PlayableAreaUIController.Update
    // (PlayableArea.GetPlayableAreaState: warning, then danger, damage and the teleport back) and the salvage in
    // PlayableAreaSystem.OnUpdate (PlayableArea.ObjectDangerRadius: pieces beyond it are destroyed). While Off, the
    // player is always safe and the pieces' radius is far beyond any flight. On from the start (not in the shoot build); the Home key turns it on and off.
    internal static class VrNoBounds
    {
        // Shoot build: the boundary as in the game from the start (Raik, 2026-11-24: the campaign as normal).
        public static bool Off { get; private set; }
        private const float FarRadius = 1e7f;
        private static bool logged;

        public static void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Home)) return;
            Off = !Off;
            Plugin.Log.LogInfo($"Yard boundary {(Off ? "off" : "on")} (local test tool)");
        }

        [HarmonyPatch(typeof(PlayableArea), nameof(PlayableArea.GetPlayableAreaState))]
        private static class PlayerPatch
        {
            private static bool Prefix(ref PlayableArea.PlayableAreaState __result)
            {
                if (!Off) return true;
                if (!logged)
                {
                    logged = true;
                    Plugin.Log.LogInfo("Yard boundary off (local test tool, Home key)");
                }
                __result = PlayableArea.PlayableAreaState.Safe;
                return false;
            }
        }

        [HarmonyPatch(typeof(PlayableArea), nameof(PlayableArea.ObjectDangerRadius), MethodType.Getter)]
        private static class SalvagePatch
        {
            private static void Postfix(ref float __result)
            {
                if (Off) __result = FarRadius;
            }
        }
    }
}
