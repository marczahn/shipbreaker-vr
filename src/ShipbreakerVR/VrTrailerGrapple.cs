using System;
using System.Collections.Generic;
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
                return (int)VrSettings.TrailerGrappleLevel.Value - 1;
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
}
