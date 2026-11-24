using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release (Raik, 2026-11-08): the yard's boundary off, to fly out
    // farther for tests. The game checks the player against its playable area in PlayableAreaUIController.Update
    // (PlayableArea.GetPlayableAreaState: warning, then danger, damage and the teleport back) and the salvage in
    // PlayableAreaSystem.OnUpdate (PlayableArea.ObjectDangerRadius: pieces beyond it are destroyed). While Off, the
    // player is always safe and the pieces' radius is far beyond any flight. Off from the start with Debug/Testwerkzeuge; the Home key turns it on and off.
    internal static class VrNoBounds
    {
        // Off with Debug/Testwerkzeuge, on as in the game without (Raik, 2026-11-24: the campaign as normal for the
        // trailer); the Home key turns it the other way either way.
        private static bool flipped;
        public static bool Off => (VrSettings.LocalTools != null && VrSettings.LocalTools.Value) != flipped;
        private const float FarRadius = 1e7f;
        private static bool logged;

        public static void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Home)) return;
            flipped = !flipped;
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
