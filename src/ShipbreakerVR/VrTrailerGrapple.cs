using System;
using System.Collections.Generic;
using System.Linq;
using BBI.Unity.Core.Utility;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: the grapple beam's look at a chosen upgrade
    // level (Raik, 2026-11-25: his grapple is fully upgraded nearly everywhere, and a weaker beam looks like the middle of
    // the game). Dreh/GrapplerStufe: "as in the game", or level 1 to 5 (the shoot tools' tab of the pause menu).
    // The look hangs on GrapplingHook.mCurrentUpgradeLevel alone: the beam's lines (LaserRope.SetRopesInstance with
    // GrappleUpgradesVFXSettings.VFXUpgrades[level].Lines) and the effects where it hits (LaserRope.sLevel1ID…5). The pull
    // comes from the grapple's data and buffs, not from that level, so the play stays as it is.
    // The game only ever raises the level (OnEquipmentUpgraded); while a level is chosen GrappleUpgradePatch keeps the
    // game from setting it and notes the real one, which comes back when the setting returns to "as in the game" or the
    // shoot tools are switched off. SetRopesInstance only adds line renderers, so going down to a level with fewer
    // lines first removes the extra ones. Not changed while the beam is out.
    internal static class VrTrailerGrapple
    {
        private static readonly AccessTools.FieldRef<GrapplingHook, int> Level =
            AccessTools.FieldRefAccess<GrapplingHook, int>("mCurrentUpgradeLevel");
        private static readonly AccessTools.FieldRef<GrapplingHook, GrappleUpgradesVFXSettings> Vfx =
            AccessTools.FieldRefAccess<GrapplingHook, GrappleUpgradesVFXSettings>("m_GrappleUpgradesVFX");
        private static readonly AccessTools.FieldRef<GrapplingHook, LaserRope> Rope =
            AccessTools.FieldRefAccess<GrapplingHook, LaserRope>("m_GrapplingRope");
        private static readonly AccessTools.FieldRef<LaserRope, List<LineRenderer>> Lines =
            AccessTools.FieldRefAccess<LaserRope, List<LineRenderer>>("mLineRenderers");

        private static bool patched;
        private static GrapplingHook seen;
        // The level the game gave the grapple in sight (0-based), whatever it shows.
        private static int real;
        private static bool failed;

        // The chosen level (0-based), or -1: as in the game.
        private static int Chosen
        {
            get
            {
                if (!VrTrailerMark.ToolsOn || VrSettings.TrailerGrappleLevel == null) return -1;
                return Mathf.RoundToInt(VrSettings.TrailerGrappleLevel.Value) - 1;
            }
        }

        // From VrFrame every frame, also with the shoot tools off (to give the game's level back).
        public static void Update()
        {
            if (!patched)
            {
                patched = true;
                VrSession.PatchLater(typeof(GrappleUpgradePatch));
            }
            VrTrailerGrappleStrength.Update(Chosen);
            var hook = GameRefs.Grapple;
            if (hook == null) return;
            if (hook != seen)
            {
                seen = hook;
                real = Level(hook);
                failed = false;
            }
            if (failed) return;
            var chosen = Chosen;
            var want = chosen < 0 ? real : chosen;
            var levels = Vfx(hook)?.VFXUpgrades;
            if (levels == null || levels.Count == 0) return;
            want = Mathf.Clamp(want, 0, levels.Count - 1);
            if (Level(hook) == want) return;
            var rope = Rope(hook);
            if (rope == null || rope.IsInitialized) return;
            try
            {
                var look = levels[want];
                if (look == null || look.Lines == null) throw new Exception($"no look for level {want + 1}");
                var lines = Lines(rope);
                while (lines != null && lines.Count > look.Lines.Count)
                {
                    var extra = lines[lines.Count - 1];
                    lines.RemoveAt(lines.Count - 1);
                    if (extra != null) Object.Destroy(extra.gameObject);
                }
                Level(hook) = want;
                rope.SetRopesInstance(look.Lines, want);
                Plugin.Log.LogInfo($"Trailer grapple look: level {want + 1} of {levels.Count} (game {real + 1}), {look.Lines.Count} lines"
                    + (chosen < 0 ? ", as in the game again" : ""));
            }
            catch (Exception e)
            {
                failed = true;
                Plugin.Log.LogWarning($"Trailer grapple look: could not set level {want + 1}, left alone until the next grapple: {e}");
            }
        }

        // From GrappleUpgradePatch: whether the game may set the level now (false while a level is chosen).
        internal static bool Upgraded(GrapplingHook hook, EquipmentUpgradeEvent ev)
        {
            if (ev == null || ev.EquipType != BuffableCategory.GrapplingHook) return true;
            if (hook != seen)
            {
                seen = hook;
                real = Level(hook);
                failed = false;
            }
            if (ev.UpgradeLevel > real) real = ev.UpgradeLevel;
            if (Chosen < 0) return true;
            Plugin.Log.LogInfo($"Trailer grapple look: the game upgrades the grapple to level {ev.UpgradeLevel + 1}, the look stays at the chosen {Chosen + 1}");
            return false;
        }
    }

    // Applied from VrTrailerGrapple.Update, not at the start (VrSession.PatchLater).
    [PatchLater]
    [HarmonyPatch(typeof(GrapplingHook), "OnEquipmentUpgraded")]
    internal static class GrappleUpgradePatch
    {
        private static bool Prefix(GrapplingHook __instance, EquipmentUpgradeEvent ev) => VrTrailerGrapple.Upgraded(__instance, ev);
    }

    // The grapple's strength at the chosen level too (Raik, 2026-11-25: "for the scenes where it is not at full power …
    // one can work a bit more with the physical inertia; that gives a better effect in the video"), with
    // Dreh/GrapplerKraftMit. The game's grapple upgrades add buffs (UpgradeAsset.ApplyUpgrade): reach, the mass range
    // (how heavy a part may be before the beam takes the medium or heavy rope and pulls it slower), throw, push-back,
    // charge, and the ropes' retract speed. While a level is chosen the grapple's buffed values are worked out again from
    // its raw values with only the buffs of the grapple upgrades the profile has up to that level (their VFX level, the
    // one the look uses, at most the chosen one); every other buff of the grapple stays out. Nothing in the game's own
    // buffs is changed: back at 0, or with the switch or the shoot tools off, the values are the game's at once.
    // The getters are read through the interfaces IGrapplingHookData and IGrapplingRopeData, so not inlined.
    internal static class VrTrailerGrappleStrength
    {
        private static readonly AccessTools.FieldRef<UpgradeAsset, BuffableCategory> Equipment =
            AccessTools.FieldRefAccess<UpgradeAsset, BuffableCategory>("m_EquipmentType");
        private static readonly AccessTools.FieldRef<UpgradeAsset, int> VfxLevel =
            AccessTools.FieldRefAccess<UpgradeAsset, int>("m_VFXUpgradeLevel");
        private static readonly AccessTools.FieldRef<UpgradeAsset, BuffableAttributeAsset.BuffData[]> Buffs =
            AccessTools.FieldRefAccess<UpgradeAsset, BuffableAttributeAsset.BuffData[]>("m_UpgradeBuffs");
        private static readonly AccessTools.FieldRef<BaseBuffableData<IGrapplingHookData>, IGrapplingHookData> HookRaw =
            AccessTools.FieldRefAccess<BaseBuffableData<IGrapplingHookData>, IGrapplingHookData>("mData");
        private static readonly AccessTools.FieldRef<BaseBuffableData<IGrapplingRopeData>, IGrapplingRopeData> RopeRaw =
            AccessTools.FieldRefAccess<BaseBuffableData<IGrapplingRopeData>, IGrapplingRopeData>("mData");

        private static bool patched;
        // The buffs of the chosen level, or null: the game's values.
        private static Dictionary<int, BuffableAttribute> buffs;
        private static int builtLevel = -2, builtUpgrades = -1;
        private static bool failed;

        private static bool On => VrSettings.TrailerGrappleStrength == null || VrSettings.TrailerGrappleStrength.Value;

        // From VrTrailerGrapple.Update with the chosen level (0-based, -1: as in the game).
        public static void Update(int chosen)
        {
            if (!patched)
            {
                patched = true;
                VrSession.PatchLater(typeof(GrappleStrengthPatches));
            }
            var level = On ? chosen : -1;
            var upgrades = PlayerProfileService.Instance?.Profile?.Upgrades;
            var count = upgrades?.Count ?? -1;
            if (level == builtLevel && count == builtUpgrades) return;
            builtLevel = level;
            builtUpgrades = count;
            buffs = null;
            if (level < 0)
            {
                Plugin.Log.LogInfo("Trailer grapple strength: as in the game");
                return;
            }
            if (upgrades == null || failed) return;
            try
            {
                var mine = upgrades.Where(u => u != null && Equipment(u) == BuffableCategory.GrapplingHook).OrderBy(u => VfxLevel(u)).ToList();
                var built = new Dictionary<int, BuffableAttribute>();
                var used = new List<string>();
                foreach (var upgrade in mine)
                {
                    if (VfxLevel(upgrade) > level) continue;
                    used.Add($"{upgrade.name} (level {VfxLevel(upgrade) + 1})");
                    foreach (var buff in Buffs(upgrade) ?? new BuffableAttributeAsset.BuffData[0])
                        if (buff.Category == BuffableCategory.GrapplingHook) Add(built, buff);
                }
                buffs = built;
                Plugin.Log.LogInfo($"Trailer grapple strength: level {level + 1}, with {used.Count} of the profile's {mine.Count} grapple upgrades: "
                    + (used.Count > 0 ? string.Join(", ", used) : "none") + "; all: " + string.Join(", ", mine.Select(u => $"{u.name} (level {VfxLevel(u) + 1})")));
            }
            catch (Exception e)
            {
                failed = true;
                buffs = null;
                Plugin.Log.LogWarning($"Trailer grapple strength: could not work out level {level + 1}, the game's values stay: {e}");
            }
        }

        // As BaseBuffableData.ApplyBuff adds a buff.
        private static void Add(Dictionary<int, BuffableAttribute> to, BuffableAttributeAsset.BuffData buff)
        {
            if (!to.TryGetValue(buff.BuffID, out var attribute)) to[buff.BuffID] = attribute = new BuffableAttribute();
            switch (buff.Operation)
            {
                case BuffableAttributeAsset.BuffOperation.AddToBaseMultiplier: attribute.ChangeBaseMultiplier(buff.Value); break;
                case BuffableAttributeAsset.BuffOperation.SubtractFromBaseMultiplier: attribute.ChangeBaseMultiplier(-buff.Value); break;
                case BuffableAttributeAsset.BuffOperation.AddToAddend: attribute.ChangeAddend(buff.Value); break;
                case BuffableAttributeAsset.BuffOperation.SubtractFromAddend: attribute.ChangeAddend(-buff.Value); break;
                case BuffableAttributeAsset.BuffOperation.AddToScalar: attribute.ChangeScalar(buff.Value); break;
                case BuffableAttributeAsset.BuffOperation.SubtractFromScalar: attribute.ChangeScalar(-buff.Value); break;
                case BuffableAttributeAsset.BuffOperation.Clear: attribute.ClearBuff(); break;
            }
        }

        private static float Of(int id, float raw) => buffs.TryGetValue(id, out var attribute) ? attribute.GetBuff(raw) : raw;

        // From GrappleStrengthPatches: the value at the chosen level instead of the game's.
        internal static void Hook(GrapplingHookBuffableData data, int id, ref float result)
        {
            if (buffs == null || data == null) return;
            var raw = HookRaw(data);
            if (raw == null) return;
            switch (id)
            {
                case 4: result = Of(id, raw.MaxDistance); break;
                case 8: result = Of(id, raw.ThrowForce); break;
                case 16: result = Of(id, raw.RangedThrowForce); break;
                case 32: result = Of(id, raw.RangedThrowDistance); break;
                case 128: result = Of(id, raw.MaxChargeTime); break;
                case 256: result = Of(id, raw.PlayerPushbackScalar); break;
            }
        }

        internal static void MassRange(GrapplingHookBuffableData data, ref RangeDefinition result)
        {
            if (buffs == null || data == null) return;
            var raw = data.RawGrappledMassRange;
            result = new RangeDefinition { Min = Of(1, raw.Min), Max = Of(2, raw.Max) };
        }

        internal static void Rope(GrapplingRopeBuffableData data, ref float result)
        {
            if (buffs == null || data == null) return;
            var raw = RopeRaw(data);
            if (raw != null) result = Of(64, raw.RetractSpeed);
        }
    }

    // Applied from VrTrailerGrappleStrength.Update, not at the start (VrSession.PatchLater).
    [PatchLater]
    [HarmonyPatch]
    internal static class GrappleStrengthPatches
    {
        [HarmonyPostfix, HarmonyPatch(typeof(GrapplingHookBuffableData), nameof(GrapplingHookBuffableData.MaxDistance), MethodType.Getter)]
        private static void MaxDistance(GrapplingHookBuffableData __instance, ref float __result) => VrTrailerGrappleStrength.Hook(__instance, 4, ref __result);

        [HarmonyPostfix, HarmonyPatch(typeof(GrapplingHookBuffableData), nameof(GrapplingHookBuffableData.ThrowForce), MethodType.Getter)]
        private static void ThrowForce(GrapplingHookBuffableData __instance, ref float __result) => VrTrailerGrappleStrength.Hook(__instance, 8, ref __result);

        [HarmonyPostfix, HarmonyPatch(typeof(GrapplingHookBuffableData), nameof(GrapplingHookBuffableData.RangedThrowForce), MethodType.Getter)]
        private static void RangedThrowForce(GrapplingHookBuffableData __instance, ref float __result) => VrTrailerGrappleStrength.Hook(__instance, 16, ref __result);

        [HarmonyPostfix, HarmonyPatch(typeof(GrapplingHookBuffableData), nameof(GrapplingHookBuffableData.RangedThrowDistance), MethodType.Getter)]
        private static void RangedThrowDistance(GrapplingHookBuffableData __instance, ref float __result) => VrTrailerGrappleStrength.Hook(__instance, 32, ref __result);

        [HarmonyPostfix, HarmonyPatch(typeof(GrapplingHookBuffableData), nameof(GrapplingHookBuffableData.MaxChargeTime), MethodType.Getter)]
        private static void MaxChargeTime(GrapplingHookBuffableData __instance, ref float __result) => VrTrailerGrappleStrength.Hook(__instance, 128, ref __result);

        [HarmonyPostfix, HarmonyPatch(typeof(GrapplingHookBuffableData), nameof(GrapplingHookBuffableData.PlayerPushbackScalar), MethodType.Getter)]
        private static void PlayerPushbackScalar(GrapplingHookBuffableData __instance, ref float __result) => VrTrailerGrappleStrength.Hook(__instance, 256, ref __result);

        [HarmonyPostfix, HarmonyPatch(typeof(GrapplingHookBuffableData), nameof(GrapplingHookBuffableData.GrappledMassRange), MethodType.Getter)]
        private static void GrappledMassRange(GrapplingHookBuffableData __instance, ref RangeDefinition __result) => VrTrailerGrappleStrength.MassRange(__instance, ref __result);

        [HarmonyPostfix, HarmonyPatch(typeof(GrapplingRopeBuffableData), nameof(GrapplingRopeBuffableData.RetractSpeed), MethodType.Getter)]
        private static void RetractSpeed(GrapplingRopeBuffableData __instance, ref float __result) => VrTrailerGrappleStrength.Rope(__instance, ref __result);
    }
}
