using System.Collections.Generic;
using System.Reflection;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // LOCAL TEST TOOL (test/local-comfort only, never part of the mod): when a thing goes into the backpack
    // (VrShoulderStow), logs when the hand began to open, when it let go, and every sound the game posts in the
    // 3 s after, with the time since the stow, to find where the collect sound comes late (Raik, 2026-11-11).
    [HarmonyPatch]
    internal static class VrStowSoundTrace
    {
        private const float Window = 3f;
        private static float stowAt = -100f;
        private static float openedAt = -100f;
        private static int lines;
        private static readonly bool[] Opening = new bool[2];

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var ak = AccessTools.TypeByName("AkSoundEngine");
            if (ak != null)
                foreach (var m in ak.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    if (m.Name == "PostEvent" || m.Name == "ExecuteActionOnEvent") yield return m;
            foreach (var m in typeof(AudioViewSystem).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance))
                if (m.Name.StartsWith("Request") && m.DeclaringType == typeof(AudioViewSystem)) yield return m;
            yield return AccessTools.Method(typeof(VrShoulderStow), "Stow");
            yield return AccessTools.Method(typeof(VrShoulderStow), "Update");
        }

        private static void Prefix(MethodBase __originalMethod, object[] __args)
        {
            var now = Time.realtimeSinceStartup;
            if (__originalMethod.DeclaringType == typeof(VrShoulderStow))
            {
                if (__originalMethod.Name == "Stow")
                {
                    stowAt = now;
                    if (lines++ < 300)
                        Plugin.Log.LogInfo($"Stow trace: stow at frame {Time.frameCount}, the hand began to open {(openedAt > 0f ? $"{now - openedAt:0.000} s" : "?")} before");
                    openedAt = -100f;
                }
                else Watch();
                return;
            }
            if (now - stowAt > Window || lines >= 300) return;
            lines++;
            var args = new List<string>();
            foreach (var a in __args) args.Add(a is Object o ? (o != null ? o.name : "null") : a?.ToString() ?? "null");
            Plugin.Log.LogInfo($"Stow trace: +{now - stowAt:0.000} s frame {Time.frameCount}: {__originalMethod.DeclaringType.Name}.{__originalMethod.Name}({string.Join(", ", args)})");
        }

        // The moment a hand holding something begins to open (grip under 0.9).
        private static void Watch()
        {
            for (var i = 0; i < 2; i++)
            {
                var hand = i == 0 ? VrInput.Left : VrInput.Right;
                var holding = VrClimb.HeldLoose(hand, out _, out var thing) && thing != null;
                var opening = holding && hand.GripValue < 0.9f;
                if (opening && !Opening[i]) openedAt = Time.realtimeSinceStartup;
                Opening[i] = opening;
            }
        }
    }
}
