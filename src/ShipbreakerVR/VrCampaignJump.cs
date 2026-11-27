using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release (Raik, 2026-11-27): put the easy campaign right before the
    // industrial action (the strike shift where everyone's suit shuts down), to test how the mod copes with it.
    // Ctrl+Shift+A in a campaign: only on the profile Raik named for it ("Ngfg"; his finished campaign "Raik" is never
    // touched), it marks the story up to Lou's message in act 3 as seen (the scene PATs "…_Complete"/"…_Read", count 1,
    // only those not set yet) and saves the profile with the game's own save. The job board offers the industrial-action
    // ship (condition: PAT_CMP_A3_SC04_MessageFromLou_Read and not yet the intro VO) after the next refresh: back to the
    // main menu and load the campaign again. A backup of the saves lies in Spielstand-Backups/20261127-155451-vor-arbeitskampf.
    internal static class VrCampaignJump
    {
        private const string Allowed = "Ngfg";

        // In story order; the name of every PAT the campaign sets once when a scene is done, up to Lou's message read.
        private static readonly string[] Story =
        {
            "PAT_CMP_02_00_HABIntro_Night_Complete",
            "PAT_CMP_03_01_MeettheCrew_Night_Complete",
            "PAT_CMP_04_01_LouHopes_Night_Complete",
            "PAT_CMP_05_01_FirstUnionNewsletters_Sent",
            "PAT_CMP_05_01_LouUnionNewsletterSignup_Complete",
            "PAT_CMP_05_02_WeaverLouFriction_ScenePlayed",
            "PAT_CMP_07_00_CalyssiaAntiUnion_Complete",
            "PAT_CMP_09_00_RhodesArrives_Complete",
            "PAT_CMP_10_00_RhodesUpsHazardLevel_Complete",
            "PAT_CMP_11_00_RhodesDemoCharges_Complete",
            "PAT_CMP_11_01_CrewPrivateComms_Night_Complete",
            "PAT_CMP_12_00_RhodesPowerGens_Complete",
            "PAT_CMP_13_01_CrewCommiserates_Night_Complete",
            "PAT_CMP_14_00_RhodesRadiation_Complete",
            "PAT_CMP_15_00_RhodesCutter1on1_Night_Complete",
            "PAT_CMP_16_01_LouResolveWaning_Complete",
            "PAT_CMP_17_01_KaitoScrewUpWarning_Complete",
            "PAT_CMP_17_02_KaitoPulledAside_Complete",
            "PAT_CMP_17_02_WeaverUpsetAboutKaito_Complete",
            "PAT_CMP_17_03_KaitoPunished_Complete",
            "PAT_CMP_17_03_LouUpsetAboutKaito_Complete",
            "PAT_CMP_17_03_LouUpsetAboutKaito_Night_Complete",
            "PAT_CMP_17_X1_LouRecruitsCrew_Complete",
            "PAT_CMP_17_X2_LYNXUnionClampDown_Complete",
            "PAT_CMP_A3_SC01_CrewInDisarray_Complete",
            "PAT_CMP_A3_SC02_KaitoConfesses_Complete",
            "PAT_CMP_A3_SC03_FullOnDespair_Complete",
            "PAT_CMP_A3_SC04_MessageFromLou_MsgSent",
            "PAT_CMP_A3_SC04_MessageFromLou_Read",
        };

        public static void Update()
        {
            var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            var shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (ctrl && shift && Input.GetKeyDown(KeyCode.A)) Jump();
        }

        private static void Jump()
        {
            var profile = PlayerProfileService.Instance?.Profile;
            if (profile == null)
            {
                Plugin.Log.LogWarning("Campaign jump: no profile loaded, load the easy campaign first");
                return;
            }
            var difficulty = profile.DifficultyMode != null ? profile.DifficultyMode.name : "?";
            if (profile.ProfileName != Allowed)
            {
                Plugin.Log.LogWarning($"Campaign jump: refused, the profile '{profile.ProfileName}' ({difficulty}) is not the test campaign '{Allowed}'");
                return;
            }
            var history = profile.PlayerActionTrackerHistory;
            var pats = Known();
            var set = new List<string>();
            var had = new List<string>();
            var missing = new List<string>();
            foreach (var name in Story)
            {
                if (!pats.TryGetValue(name, out var pat)) { missing.Add(name); continue; }
                if (history.TryGetValue(pat, out var count) && count > 0) { had.Add(name); continue; }
                history[pat] = 1;
                set.Add(name);
            }
            var ship = IndustrialActionShip();
            var available = ship?.Data.ConditionAsset != null && ship.Data.ConditionAsset.AreConditionsMet();
            var saved = PlayerProfileSaveLoadManager.Instance.TrySavePlayerProfile(profile, out var error);
            Plugin.Log.LogInfo($"Campaign jump: profile '{profile.ProfileName}' ({difficulty}): set {set.Count} [{string.Join(", ", set)}], "
                + $"already set {had.Count}, not found {missing.Count} [{string.Join(", ", missing)}]; the industrial-action ship's condition is "
                + $"{(ship == null ? "not found" : available ? "met" : "NOT met")}; saved: {(saved ? "yes" : "no, " + error)}. Back to the main menu and load the campaign again for the job board.");
        }

        // Every PAT the game knows by name: the save-key map holds all saved assets, the loaded ones come on top.
        private static Dictionary<string, PlayerActionTrackerAsset> Known()
        {
            var all = new Dictionary<string, PlayerActionTrackerAsset>();
            var service = AssetSaveKeyMapService.Instance;
            if (service != null && Traverse.Create(service).Field("mAssetToHashedAssetKeyMap").GetValue() is IDictionary map)
                foreach (var key in map.Keys)
                    if (key is PlayerActionTrackerAsset pat && pat != null) all[pat.name] = pat;
            foreach (var pat in Resources.FindObjectsOfTypeAll<PlayerActionTrackerAsset>())
                if (pat != null && !all.ContainsKey(pat.name)) all[pat.name] = pat;
            return all;
        }

        private static IndustrialActionShipAsset IndustrialActionShip()
        {
            var ships = Main.Instance?.MainSettings?.HabSettings?.JobBoardSettings?.IndustrialActionShips;
            return ships?.FirstOrDefault(s => s != null);
        }
    }
}
