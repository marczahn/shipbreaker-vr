using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local test tool, never part of the mod (Raik, 2026-11-14: from what speed does flying into something hurt?). The
    // player's impact damage (PlayerMotion): its least speed and its table of speed and damage ranges, logged once, and
    // each collision of the player with its speed and the damage the game worked out. Log lines start "Impact:".
    internal static class VrImpactLog
    {
        private static object playerTable;
        private static int collisionLogs;
        private static int damageLogs;
        private static int scalarLogs;

        // The player's settings, once per PlayerMotion.
        private static PlayerMotion dumped;

        internal static void Dump(PlayerMotion motion)
        {
            if (motion == null || motion == dumped) return;
            dumped = motion;
            var t = Traverse.Create(motion);
            var least = t.Field("m_MinVelocity").GetValue();
            var squishy = t.Field("m_SquishyCollideVelocityCutoffSquared").GetValue();
            var body = motion.GetComponent<Rigidbody>();
            Plugin.Log.LogInfo($"Impact: player least speed (m_MinVelocity) {least}, squishy cutoff squared {squishy}, body {(body != null ? $"{body.mass:0.#} kg" : "none")}");
            playerTable = t.Field("m_ImpactDamageRanges").GetValue();
            if (playerTable == null)
            {
                Plugin.Log.LogInfo("Impact: the player has no damage table");
                return;
            }
            Plugin.Log.LogInfo($"Impact: damage table '{(playerTable as Object)?.name}'");
            var list = Traverse.Create(playerTable).Field("Data").Field("m_DamageRanges").GetValue() as IList;
            if (list == null)
            {
                Plugin.Log.LogInfo("Impact: damage table has no entries");
                return;
            }
            var i = 0;
            foreach (var entry in list)
            {
                var e = Traverse.Create(entry);
                Plugin.Log.LogInfo($"Impact: entry {i++}: speed {Range(e.Field("m_VelocityRange").GetValue())}, damage {Range(e.Field("m_DamageRange").GetValue())}, "
                    + $"least mass {e.Field("m_MinMass").GetValue()}, cooldown {e.Field("m_Cooldown").GetValue()} s, round {e.Field("m_RoundDamage").GetValue()}, "
                    + $"damage type '{(e.Field("m_DamageType").GetValue() as Object)?.name}', vitality '{(e.Field("m_VitalityType").GetValue() as Object)?.name}'");
            }
        }

        private static string Range(object range)
        {
            if (range == null) return "-";
            var r = Traverse.Create(range);
            return $"{r.Field("Min").GetValue()} to {r.Field("Max").GetValue()}";
        }

        [HarmonyPatch(typeof(PlayerMotion), "OnCollisionEnter")]
        private static class Collide
        {
            private static void Prefix(PlayerMotion __instance, Collision collision)
            {
                try
                {
                    Dump(__instance);
                    if (collision == null || collisionLogs >= 300) return;
                    var speed = collision.relativeVelocity.magnitude;
                    if (speed < 0.5f) return;
                    collisionLogs++;
                    var body = __instance.GetComponent<Rigidbody>();
                    var contact = collision.contactCount > 0 ? collision.GetContact(0) : default;
                    var into = collision.contactCount > 0 ? Vector3.Dot(collision.relativeVelocity, contact.normal) : 0f;
                    Plugin.Log.LogInfo($"Impact: player hits '{(collision.collider != null ? collision.collider.name : "?")}' at {speed:0.00} m/s relative "
                        + $"({Mathf.Abs(into):0.00} m/s straight in), own speed {(body != null ? body.velocity.magnitude : 0f):0.00} m/s, impulse {collision.impulse.magnitude:0.0} N s");
                }
                catch (System.Exception e) { Plugin.Log.LogInfo($"Impact: collision log failed: {e.Message}"); }
            }
        }

        // The damage the table works out, only for the player's table.
        [HarmonyPatch]
        private static class Damage
        {
            private static IEnumerable<MethodBase> TargetMethods() =>
                typeof(ImpactDamageRangeAsset).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(m => m.Name == "TryDamageEntity" || m.Name == "CanDamageEntity");

            private static void Postfix(object __instance, MethodBase __originalMethod, object[] __args, bool __result)
            {
                if (playerTable == null || !ReferenceEquals(__instance, playerTable) || damageLogs >= 300) return;
                damageLogs++;
                var floats = string.Join(", ", __args.OfType<float>().Select(f => f.ToString("0.###")));
                Plugin.Log.LogInfo($"Impact: {__originalMethod.Name}({floats}) -> {__result}");
            }
        }

        [HarmonyPatch(typeof(HierarchySettings), "GetPlayerCollisionDamageScalar")]
        private static class Scalar
        {
            private static void Postfix(object __0, float __result)
            {
                if (scalarLogs++ >= 50) return;
                Plugin.Log.LogInfo($"Impact: material '{(__0 as Object)?.name}' scales player damage by {__result:0.###}");
            }
        }
    }
}
