using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using BBI.Unity.Game;
using BepInEx;
using Doozy.Engine.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: a quicksave and quickload for the shoot, to
    // start every take at the same point (Raik, 2026-11-25: switches may go into the main menu). Two entries in the main
    // menu, above "VR options", only with Dreh/Drehwerkzeuge:
    // - "Save shoot state" copies the current career profile's two files (Saves\Profiles\vglpp3_<hash>.lpw, the profile,
    //   and .ship, the ship in work) into BepInEx\ShipbreakerVR-trailer\spielstand\<time>\. Earlier ones stay.
    // - "Load shoot state" (click twice) first copies the current two files into
    //   BepInEx\ShipbreakerVR-backup\<time>-vor-dreh-laden, then the newest saved state of this profile back, and reads
    //   the profile again. "Continue" then starts there: the game reads the .ship anew when the shift loads
    //   (SceneLoader.TearDownAndLoadLevelWithPlayerProfile -> ShipPreview.CreateFromFileAsync).
    // The game writes both files only when going from the bay to the station and when leaving from the station
    // (SceneLoader.PreTearDown), not when going from the bay to the main menu: so the point to save is set up, then the
    // station, then the main menu, then "save".
    internal static class VrTrailerSave
    {
        private const string SaveName = "ShipbreakerVR Shoot Save Button";
        private const string LoadName = "ShipbreakerVR Shoot Load Button";
        // The main menu's Options button (VrOptionsMenu); the pause menu's is 'Options_Button' and gets no entries.
        private const string MainOptions = "Button - OPTIONS";
        private const string OptionsText = "LocID:69";
        private static readonly AccessTools.FieldRef<LocalizedTextMeshProUGUI, string> LocId =
            AccessTools.FieldRefAccess<LocalizedTextMeshProUGUI, string>("m_LocalizationID");

        private static GameObject saveButton, loadButton;
        private static float nextSearch;
        // A label shown for a while after a click (unscaled time it goes back), and the time until a second click loads.
        private static float labelUntil = -1f;
        private static float confirmUntil = -1f;

        private static string Folder => Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-trailer", "spielstand");
        private static string SaveLabel => VrOptions.L("Save shoot state", "Dreh-Stand sichern");
        private static string LoadLabel => VrOptions.L("Load shoot state", "Dreh-Stand laden");

        // From VrTrailerMark.Update, also with the tools off (to hide the entries).
        public static void Update()
        {
            var on = VrTrailerMark.ToolsOn;
            if (saveButton != null && saveButton.activeSelf != on) saveButton.SetActive(on);
            if (loadButton != null && loadButton.activeSelf != on) loadButton.SetActive(on);
            if (labelUntil >= 0f && Time.unscaledTime > labelUntil)
            {
                labelUntil = -1f;
                confirmUntil = -1f;
                Label(saveButton, SaveLabel);
                Label(loadButton, LoadLabel);
            }
            if (!on || (saveButton != null && loadButton != null)) return;
            if (GameSession.CurrentSessionType != GameSession.SessionType.None || Time.unscaledTime < nextSearch) return;
            nextSearch = Time.unscaledTime + 2f;
            foreach (var text in Resources.FindObjectsOfTypeAll<LocalizedTextMeshProUGUI>())
            {
                if (!text.gameObject.scene.IsValid() || LocId(text) != OptionsText) continue;
                var button = Up<UIButton>(text.transform) ?? (Component)Up<Button>(text.transform);
                if (button == null || button.name != MainOptions) continue;
                if (saveButton == null) saveButton = Add(button, SaveName, SaveLabel, Save);
                if (loadButton == null) loadButton = Add(button, LoadName, LoadLabel, Load);
                Plugin.Log.LogInfo($"Trailer save: '{SaveLabel}' and '{LoadLabel}' added above '{VrUtil.Path(button.transform)}'");
                return;
            }
        }

        private static T Up<T>(Transform from) where T : Component
        {
            for (var t = from; t != null; t = t.parent)
            {
                var found = t.GetComponent<T>();
                if (found != null) return found;
            }
            return null;
        }

        // A copy of the Options button above it with our label and click (as VrOptionsMenu's entry).
        private static GameObject Add(Component source, string name, string label, Action click)
        {
            var existing = source.transform.parent?.Cast<Transform>().FirstOrDefault(child => child.name == name);
            if (existing != null) return existing.gameObject;
            var copy = VrOptionsMenu.Copy(source.gameObject, name, label);
            UnityAction act = () =>
            {
                try { click(); }
                catch (Exception e) { Plugin.Log.LogWarning($"Trailer save: {name} failed: {e}"); }
            };
            foreach (var b in copy.GetComponentsInChildren<UIButton>(true))
            {
                var action = b.OnClick.OnTrigger;
                action.GameEvents.Clear();
                if (action.Event == null) action.Event = new UnityEvent();
                VrOptionsMenu.Silence(action.Event);
                action.Event.AddListener(act);
            }
            foreach (var b in copy.GetComponentsInChildren<Button>(true))
            {
                b.onClick.RemoveAllListeners();
                VrOptionsMenu.Silence(b.onClick);
                b.onClick.AddListener(act);
            }
            return copy;
        }

        private static void Label(GameObject button, string label)
        {
            if (button == null) return;
            foreach (var text in button.GetComponentsInChildren<TextMeshProUGUI>(true)) VrOptions.SetText(text, label);
        }

        private static void Show(GameObject button, string label, float seconds = 5f)
        {
            Label(button, label);
            labelUntil = Time.unscaledTime + seconds;
        }

        // The loaded career profile's name, or null (logged).
        private static string Profile()
        {
            var service = PlayerProfileService.Instance;
            if (service == null || !service.ValidProfileLoaded() || service.Profile.PlayerProfileType != PlayerProfileType.Career)
            {
                Plugin.Log.LogWarning("Trailer save: no career profile loaded, nothing done");
                return null;
            }
            return service.Profile.ProfileName;
        }

        private static void Save()
        {
            var profile = Profile();
            if (profile == null)
            {
                Show(saveButton, VrOptions.L("No profile", "Kein Profil"));
                return;
            }
            var lpw = SaveFile.MakePlayerProfileFilePath(profile);
            var ship = SaveFile.MakePlayerProfileShipFilePath(profile);
            if (!File.Exists(lpw))
            {
                Plugin.Log.LogWarning($"Trailer save: profile '{profile}' has no file at {lpw}, nothing saved");
                Show(saveButton, VrOptions.L("No save file", "Keine Spieldatei"));
                return;
            }
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var target = Path.Combine(Folder, stamp);
            Directory.CreateDirectory(target);
            var copied = Copy(lpw, target) + (File.Exists(ship) ? ", " + Copy(ship, target) : ", no .ship (no ship in work)");
            File.WriteAllText(Path.Combine(target, "profil.txt"), profile + Environment.NewLine);
            Plugin.Log.LogInfo($"Trailer save: SAVED profile '{profile}' to {target}: {copied}");
            Show(saveButton, VrOptions.L($"Saved {DateTime.Now:HH:mm}", $"Gesichert {DateTime.Now:HH:mm}"));
        }

        private static void Load()
        {
            var profile = Profile();
            if (profile == null)
            {
                Show(loadButton, VrOptions.L("No profile", "Kein Profil"));
                return;
            }
            var lpw = SaveFile.MakePlayerProfileFilePath(profile);
            var ship = SaveFile.MakePlayerProfileShipFilePath(profile);
            var source = Newest(Path.GetFileName(lpw));
            if (source == null)
            {
                Plugin.Log.LogWarning($"Trailer save: no saved shoot state of profile '{profile}' in {Folder}, nothing loaded");
                Show(loadButton, VrOptions.L("Nothing saved", "Nichts gesichert"));
                return;
            }
            // A second click within five seconds loads: the career's real state is replaced (kept in the backup).
            if (Time.unscaledTime > confirmUntil)
            {
                confirmUntil = Time.unscaledTime + 5f;
                Show(loadButton, VrOptions.L($"Load {Path.GetFileName(source).Substring(9, 4).Insert(2, ":")}? Click again", $"{Path.GetFileName(source).Substring(9, 4).Insert(2, ":")} laden? Nochmal"));
                return;
            }
            confirmUntil = -1f;

            var backup = Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-backup", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-vor-dreh-laden");
            Directory.CreateDirectory(backup);
            var kept = File.Exists(lpw) ? Copy(lpw, backup) : "no .lpw";
            kept += File.Exists(ship) ? ", " + Copy(ship, backup) : ", no .ship";
            Plugin.Log.LogInfo($"Trailer save: the career's current state of '{profile}' backed up to {backup}: {kept}");

            var savedShip = Path.Combine(source, Path.GetFileName(ship));
            File.Copy(Path.Combine(source, Path.GetFileName(lpw)), lpw, true);
            if (File.Exists(savedShip)) File.Copy(savedShip, ship, true);
            else if (File.Exists(ship)) File.Delete(ship);
            Plugin.Log.LogInfo($"Trailer save: LOADED {source} over profile '{profile}' (the real state is in {backup}): {Md5(lpw)}"
                + (File.Exists(ship) ? $", {Md5(ship)}" : ", no .ship"));

            if (!PlayerProfileService.Instance.TryLoadPlayerProfile(profile, out var error))
                Plugin.Log.LogWarning($"Trailer save: profile '{profile}' not read again: {error}");
            var menu = Object.FindObjectOfType<FrontEndProfileUIController>();
            if (menu != null) AccessTools.Method(typeof(FrontEndProfileUIController), "RefreshMainMenuText")?.Invoke(menu, null);
            Show(loadButton, VrOptions.L($"Loaded {Path.GetFileName(source).Substring(9, 4).Insert(2, ":")}", $"Geladen: {Path.GetFileName(source).Substring(9, 4).Insert(2, ":")}"));
        }

        // The newest saved state (folder) with this profile file, or null.
        private static string Newest(string lpwName)
        {
            if (!Directory.Exists(Folder)) return null;
            return Directory.GetDirectories(Folder)
                .Where(dir => File.Exists(Path.Combine(dir, lpwName)) && Path.GetFileName(dir).Length >= 15)
                .OrderByDescending(dir => Path.GetFileName(dir), StringComparer.Ordinal)
                .FirstOrDefault();
        }

        private static string Copy(string file, string folder)
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), true);
            return Md5(file);
        }

        private static string Md5(string file)
        {
            using (var md5 = MD5.Create())
            using (var stream = File.OpenRead(file))
                return $"{Path.GetFileName(file)} {new FileInfo(file).Length} bytes md5 {BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "").ToLowerInvariant().Substring(0, 8)}";
        }
    }
}
