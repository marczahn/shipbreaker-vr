using System;
using System.Collections.Generic;
using System.IO;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: always the same paint on the ship (Raik,
    // 2026-11-24: always the Station Hopper, light, a white one with a blue stripe down the middle). The game picks a
    // ship's paint (a ModuleSkinAsset, e.g. MackerelSkin_LynxRail002) at random when the job is made and keeps it in the
    // save; every time the ship is put together it applies it with ModulePresentationHelpers.ApplySkinDataAsync. With
    // Dreh/Lackierung set, that call gets the chosen paint instead, if it is one of the same ship family (the part of the
    // name before "Skin": Mackerel, Gecko, GeckoSalvage, Javelin, Mistral); other ships keep theirs. Only what is drawn
    // changes, never the save. Dreh/LackierungSeed, when not -1, also fixes the seed (the paint's small random changes).
    // Ctrl+PageUp / Ctrl+PageDown: the next / previous paint of the family on the ship in the bay, at once, and written
    // into Dreh/Lackierung and Dreh/LackierungSeed (so the next ship gets it too); the log names it. Ctrl+End: the
    // ship's own paint again, the settings emptied. All only with Dreh/Drehwerkzeuge (VrTrailerMark.ToolsOn).
    internal static class VrTrailerSkin
    {
        // The game's catalog key of each paint and its name (the file's name without "_ModuleSkinAsset.asset").
        private static Dictionary<string, string> nameOf;
        private static Dictionary<string, string> keyOf;
        // The paint last given to each root (instance ID), to step on from it.
        private static readonly Dictionary<int, string> Applied = new Dictionary<int, string>();
        // Paints replaced by stepping, kept loaded until their ship is gone (pieces cut off before still use them).
        private static readonly List<(ShipRoot owner, SkinContainer skin)> Kept = new List<(ShipRoot, SkinContainer)>();
        private static readonly HashSet<string> Warned = new HashSet<string>();
        private static bool patched;

        private static string Wanted => VrSettings.TrailerSkin == null ? "" : Clean(VrSettings.TrailerSkin.Value ?? "");
        private static int WantedSeed => VrSettings.TrailerSkinSeed == null ? -1 : VrSettings.TrailerSkinSeed.Value;

        // From VrTrailerMark.Update while the shoot tools are on.
        public static void Update()
        {
            if (!patched)
            {
                patched = true;
                VrSession.PatchLater(typeof(TrailerSkinPatch));
            }
            for (var i = Kept.Count - 1; i >= 0; i--)
                if (Kept[i].owner == null)
                {
                    Kept[i].skin?.Dispose();
                    Kept.RemoveAt(i);
                }
            var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (!ctrl) return;
            if (Input.GetKeyDown(KeyCode.PageUp)) Step(1);
            if (Input.GetKeyDown(KeyCode.PageDown)) Step(-1);
            if (Input.GetKeyDown(KeyCode.End)) Clear();
        }

        // Harmony prefix of ModulePresentationHelpers.ApplySkinDataAsync.
        internal static void Swap(GameObject root, ref AssetReferenceT<ModuleSkinAsset> skin, ref int seed)
        {
            try
            {
                if (root == null || skin == null || !Catalog()) return;
                var key = skin.RuntimeKey?.ToString();
                if (key == null || !nameOf.TryGetValue(key, out var name))
                {
                    if (Warned.Add("key " + key)) Plugin.Log.LogInfo($"Trailer skin: {root.name} has a paint not in the catalog ({key}), kept");
                    return;
                }
                Applied[root.GetInstanceID()] = name;
                var wanted = Wanted;
                if (!VrTrailerMark.ToolsOn || wanted.Length == 0) return;
                if (!keyOf.TryGetValue(wanted, out var wantedKey))
                {
                    if (Warned.Add("name " + wanted)) Plugin.Log.LogWarning($"Trailer skin: Dreh/Lackierung '{wanted}' is no paint of the game, nothing changed");
                    return;
                }
                if (Family(name) != Family(wanted))
                {
                    Plugin.Log.LogInfo($"Trailer skin: {root.name} is a {Family(name)} ({name}), Dreh/Lackierung {wanted} is for a {Family(wanted)}, kept");
                    return;
                }
                skin = new AssetReferenceT<ModuleSkinAsset>(wantedKey);
                if (WantedSeed >= 0) seed = WantedSeed;
                Applied[root.GetInstanceID()] = wanted;
                Plugin.Log.LogInfo($"Trailer skin: {root.name} painted {wanted} instead of {name}, seed {seed} (Dreh/Lackierung)");
            }
            catch (Exception e)
            {
                if (Warned.Add("error")) Plugin.Log.LogWarning($"Trailer skin: the paint was not changed ({e.Message})");
            }
        }

        // From the shoot tools' options (VrOptions).
        internal static void Next() => Step(1);
        internal static void Previous() => Step(-1);
        internal static void Own() => Clear();

        private static void Step(int direction)
        {
            var ship = CurrentShip();
            if (ship == null || !Catalog()) return;
            var preview = ship.SourceShipPreview;
            if (!Applied.TryGetValue(ship.gameObject.GetInstanceID(), out var current))
            {
                var key = preview.SkinRef?.RuntimeKey?.ToString();
                if (key == null || !nameOf.TryGetValue(key, out current))
                {
                    Plugin.Log.LogInfo("Trailer skin: the ship's paint is not in the catalog, nothing to step from");
                    return;
                }
            }
            var family = Family(current);
            var names = new List<string>();
            foreach (var name in keyOf.Keys)
                if (Family(name) == family) names.Add(name);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            var index = names.FindIndex(n => string.Equals(n, current, StringComparison.OrdinalIgnoreCase));
            var next = names[((index < 0 ? 0 : index + direction) % names.Count + names.Count) % names.Count];
            var seed = WantedSeed >= 0 ? WantedSeed : preview.Seed;
            VrSettings.TrailerSkin.Value = next;
            VrSettings.TrailerSkinSeed.Value = seed;
            Plugin.Log.LogInfo($"Trailer skin: {next} ({names.IndexOf(next) + 1} of {names.Count} {family} paints), seed {seed}, written to Dreh/Lackierung (Ctrl+PageUp/PageDown)");
            Repaint(ship);
        }

        private static void Clear()
        {
            VrSettings.TrailerSkin.Value = "";
            VrSettings.TrailerSkinSeed.Value = -1;
            Plugin.Log.LogInfo("Trailer skin: Dreh/Lackierung emptied, the ship's own paint again (Ctrl+End)");
            var ship = CurrentShip();
            if (ship != null) Repaint(ship);
        }

        // Applies the ship's paint again (Swap turns it into the chosen one); the old one is kept loaded until the ship goes.
        private static void Repaint(ShipRoot ship)
        {
            var preview = ship.SourceShipPreview;
            ModulePresentationHelpers.ApplySkinDataAsync(ship.gameObject, preview.SkinRef, preview.Seed).Completed +=
                (Action<ILynxAsyncHandle<SkinContainer>>)(handle =>
                {
                    if (!handle.IsSuccessful || handle.Result == null) return;
                    if (ship == null)
                    {
                        handle.Result.Dispose();
                        return;
                    }
                    if (ship.SkinContainer != null) Kept.Add((ship, ship.SkinContainer));
                    ship.SkinContainer = handle.Result;
                });
        }

        // The ship in the bay: the game's ship root nearest to the head.
        internal static ShipRoot CurrentShip(bool quiet = false)
        {
            var view = VrCamera.Instance != null && VrCamera.Instance.Camera != null ? VrCamera.Instance.Camera.transform
                : Camera.main != null ? Camera.main.transform : null;
            ShipRoot best = null;
            var bestDistance = float.MaxValue;
            foreach (var root in UnityEngine.Object.FindObjectsOfType<ShipRoot>())
            {
                if (root.SourceShipPreview?.SkinRef == null) continue;
                var distance = view == null ? 0f : (root.transform.position - view.position).sqrMagnitude;
                if (distance >= bestDistance) continue;
                best = root;
                bestDistance = distance;
            }
            if (best == null && !quiet) Plugin.Log.LogInfo("Trailer skin: no ship in the bay");
            return best;
        }

        // The paints in the game's catalog, found once.
        private static bool Catalog()
        {
            if (nameOf != null) return nameOf.Count > 0;
            nameOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            keyOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var locator in Addressables.ResourceLocators)
                    foreach (var key in locator.Keys)
                    {
                        if (!locator.Locate(key, typeof(ModuleSkinAsset), out var locations)) continue;
                        foreach (var location in locations)
                        {
                            if (location.InternalId == null || !location.InternalId.Contains("ModuleSkinAsset/")) continue;
                            var name = Clean(Path.GetFileNameWithoutExtension(location.InternalId));
                            nameOf[location.PrimaryKey] = name;
                            keyOf[name] = location.PrimaryKey;
                        }
                    }
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Trailer skin: the catalog was not read ({e.Message})"); }
            Plugin.Log.LogInfo($"Trailer skin: {keyOf.Count} paints in the game's catalog");
            if (nameOf.Count == 0) nameOf = null;
            return nameOf != null;
        }

        // "MackerelSkin_LynxRail002_ModuleSkinAsset" and "MackerelSkin_LynxRail002" alike.
        private static string Clean(string name) => name.Replace("_ModuleSkinAsset", "").Trim();

        // The ship family: the name up to "Skin" (Mackerel, Gecko, GeckoSalvage, Javelin, Mistral).
        private static string Family(string name)
        {
            var at = name.IndexOf("Skin", StringComparison.OrdinalIgnoreCase);
            return at > 0 ? name.Substring(0, at) : name;
        }
    }

    // Applied from VrTrailerSkin.Update, not at the start: patching compiles the method and runs the class's static
    // constructor, and the game's classes are safer left alone that early (VrSession.PatchLater).
    [PatchLater]
    [HarmonyPatch(typeof(ModulePresentationHelpers), nameof(ModulePresentationHelpers.ApplySkinDataAsync))]
    internal static class TrailerSkinPatch
    {
        private static void Prefix(GameObject root, ref AssetReferenceT<ModuleSkinAsset> moduleSkinAssetRef, ref int seed) =>
            VrTrailerSkin.Swap(root, ref moduleSkinAssetRef, ref seed);
    }
}
