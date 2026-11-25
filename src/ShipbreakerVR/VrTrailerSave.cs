using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BBI.Unity.Game;
using BepInEx;
using Doozy.Engine.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: a quicksave and quickload in the middle of a
    // shift, to start every take at the same point (Raik, 2026-11-25: mostly in free play, where the game saves nothing).
    // Save (Ctrl+F5, or "Save shoot state" in the pause menu): the ship as it is now, with the game's own ship save
    // (ShipPreview.WriteToFileAsync, what it writes when going from the bay to the station: every saveable piece of the
    // ship where it is, cut or not, and the machines' states), into BepInEx\ShipbreakerVR-trailer\schnellstand\<time>\
    // schiff.ship, and the player's body (place, turn) into spieler.txt. Nothing of the game's saves is touched.
    // Load (Ctrl+F6 twice within 5 s, or "Load shoot state" twice in the pause menu): the newest one, the bay loaded anew
    // with that ship (SceneLoader.TearDownAndLoadLevelWithShipPreviewAsync with the current level, as the pause menu's
    // Restart does with the ship in memory), then the body put back where it was. In a career shift the career's two
    // files are copied to BepInEx\ShipbreakerVR-backup\<time>-vor-schnellladen first: the game saves the loaded ship
    // into the career when going to the station.
    // Not kept (logged): what went into the processor, the barge or the furnace (gone, and in the career already paid),
    // the tool in hand, oxygen, fuel, the shift's time and the money.
    internal static class VrTrailerSave
    {
        private const string SaveName = "ShipbreakerVR Shoot Save Button";
        private const string LoadName = "ShipbreakerVR Shoot Load Button";
        // The pause menu's Options button (VrOptionsMenu); the main menu's is 'Button - OPTIONS' and gets no entries.
        private const string PauseOptions = "Options_Button";
        private const string OptionsText = "LocID:69";
        private static readonly AccessTools.FieldRef<LocalizedTextMeshProUGUI, string> LocId =
            AccessTools.FieldRefAccess<LocalizedTextMeshProUGUI, string>("m_LocalizationID");
        private static readonly AccessTools.FieldRef<GrabController, Rigidbody> PlayerBody =
            AccessTools.FieldRefAccess<GrabController, Rigidbody>("m_PlayerRigidbodyReference");

        private const string NotKept = "not kept: what is in the processor, barge or furnace, the tool in hand, oxygen, fuel, the shift's time, money";
        private const float ConfirmSeconds = 5f;

        private static GameObject saveButton, loadButton;
        private static float nextSearch;
        private static float labelUntil = -1f;
        private static float confirmUntil = -1f;
        private static bool busy;

        // After a load: the body's place to put back, once the bay is there.
        private static bool placing;
        private static Vector3 placeAt;
        private static Quaternion placeTurn;
        private static float loadStarted;
        private static float readySince = -1f;
        private static float checkAt = -1f;
        private static Rigidbody placed;

        private static string Folder => Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-trailer", "schnellstand");
        private static string SaveLabel => VrOptions.L("Save shoot state", "Dreh-Stand sichern");
        private static string LoadLabel => VrOptions.L("Load shoot state", "Dreh-Stand laden");

        private static bool InHab => GameSession.CurrentGameState == GameSession.GameState.Hab
            || (GameSession.CurrentGameState == GameSession.GameState.Paused && GameSession.PrevGameState == GameSession.GameState.Hab);
        private static bool InShift => GameSession.CurrentSessionType != GameSession.SessionType.None && !InHab
            && (GameSession.CurrentGameState == GameSession.GameState.Gameplay || GameSession.CurrentGameState == GameSession.GameState.Paused);

        // From VrTrailerMark.Update, also with the tools off (to hide the entries).
        public static void Update()
        {
            var on = VrTrailerMark.ToolsOn;
            var show = on && !InHab;
            if (saveButton != null && saveButton.activeSelf != show) saveButton.SetActive(show);
            if (loadButton != null && loadButton.activeSelf != show) loadButton.SetActive(show);
            if (labelUntil >= 0f && Time.unscaledTime > labelUntil)
            {
                labelUntil = -1f;
                confirmUntil = -1f;
                Label(saveButton, SaveLabel);
                Label(loadButton, LoadLabel);
            }
            if (placing) Place();
            if (!on) return;

            var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.F5)) Run(Save, "Ctrl+F5");
            if (ctrl && Input.GetKeyDown(KeyCode.F6)) Run(Load, "Ctrl+F6");
            if ((saveButton == null || loadButton == null) && GameSession.CurrentSessionType != GameSession.SessionType.None
                && Time.unscaledTime >= nextSearch) Search();
        }

        private static void Run(Action<string> action, string by)
        {
            try { action(by); }
            catch (Exception e)
            {
                busy = false;
                Plugin.Log.LogWarning($"Trailer quicksave: {by} failed: {e}");
                VrTrailerMark.Buzz(1f, 0.6f);
            }
        }

        // The pause menu's Options button, to put the two entries above it.
        private static void Search()
        {
            nextSearch = Time.unscaledTime + 2f;
            foreach (var text in Resources.FindObjectsOfTypeAll<LocalizedTextMeshProUGUI>())
            {
                if (!text.gameObject.scene.IsValid() || LocId(text) != OptionsText) continue;
                var button = Up<UIButton>(text.transform) ?? (Component)Up<Button>(text.transform);
                if (button == null || button.name != PauseOptions) continue;
                if (saveButton == null) saveButton = Add(button, SaveName, SaveLabel, () => Run(Save, "pause menu"));
                if (loadButton == null) loadButton = Add(button, LoadName, LoadLabel, () => Run(Load, "pause menu"));
                Plugin.Log.LogInfo($"Trailer quicksave: '{SaveLabel}' and '{LoadLabel}' added above '{VrUtil.Path(button.transform)}'");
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
        private static GameObject Add(Component source, string name, string label, UnityAction click)
        {
            var existing = source.transform.parent?.Cast<Transform>().FirstOrDefault(child => child.name == name);
            if (existing != null) return existing.gameObject;
            var copy = VrOptionsMenu.Copy(source.gameObject, name, label);
            foreach (var b in copy.GetComponentsInChildren<UIButton>(true))
            {
                var action = b.OnClick.OnTrigger;
                action.GameEvents.Clear();
                if (action.Event == null) action.Event = new UnityEvent();
                VrOptionsMenu.Silence(action.Event);
                action.Event.AddListener(click);
            }
            foreach (var b in copy.GetComponentsInChildren<Button>(true))
            {
                b.onClick.RemoveAllListeners();
                VrOptionsMenu.Silence(b.onClick);
                b.onClick.AddListener(click);
            }
            return copy;
        }

        private static void Label(GameObject button, string label)
        {
            if (button == null) return;
            foreach (var text in button.GetComponentsInChildren<TextMeshProUGUI>(true)) VrOptions.SetText(text, label);
        }

        private static void Show(GameObject button, string label)
        {
            Label(button, label);
            labelUntil = Time.unscaledTime + ConfirmSeconds;
        }

        // Why nothing can be saved or loaded now, or null.
        private static string NotNow()
        {
            if (busy) return "still saving or loading";
            if (placing) return "still putting the body back after the last load";
            if (SceneLoader.Instance == null || SceneLoader.Instance.IsExecutingTearDownAndLoad) return "a scene is loading";
            if (!InShift) return $"not in a shift ({GameSession.CurrentSessionType}, {GameSession.CurrentGameState})";
            if (ModuleService.Instance?.CurrentShipPreview == null) return "no ship in the bay";
            return null;
        }

        private static async void Save(string by)
        {
            var why = NotNow();
            if (why != null)
            {
                Refuse(saveButton, $"{by}: nothing saved, {why}");
                return;
            }
            var ship = ModuleService.Instance.CurrentShipPreview;
            var body = Body();
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var target = Path.Combine(Folder, stamp);
            Directory.CreateDirectory(target);
            var pose = new StringBuilder();
            pose.AppendLine($"session {GameSession.CurrentSessionType}");
            pose.AppendLine($"level {SceneLoader.Instance.CurrentLevelData.LevelDisplayName}");
            pose.AppendLine($"ship {ship.ShipName} seed {ship.Seed}");
            if (body != null)
            {
                pose.AppendLine("position " + Numbers(body.position.x, body.position.y, body.position.z));
                pose.AppendLine("rotation " + Numbers(body.rotation.x, body.rotation.y, body.rotation.z, body.rotation.w));
            }
            File.WriteAllText(Path.Combine(target, "spieler.txt"), pose.ToString());
            Plugin.Log.LogInfo($"Trailer quicksave: {by}, writing ship '{ship.ShipName}' (seed {ship.Seed}) to {target}"
                + (body != null ? $", body at {body.position}" : ", no player body found (the load starts at the bay's start)"));
            VrTrailerMark.Buzz(0.4f, 0.1f);
            busy = true;
            bool ok;
            try { ok = await ship.WriteToFileAsync(Path.Combine(target, "schiff.ship")); }
            finally { busy = false; }
            var file = new FileInfo(Path.Combine(target, "schiff.ship"));
            if (!ok || !file.Exists)
            {
                Refuse(saveButton, $"{by}: the game could not save the ship (see the lines before), {target} is unusable");
                return;
            }
            Plugin.Log.LogInfo($"Trailer quicksave: SAVED {target} ({file.Length} bytes); {NotKept}");
            VrTrailerMark.Buzz(0.8f, 0.25f);
            Show(saveButton, VrOptions.L($"Saved {DateTime.Now:HH:mm:ss}", $"Gesichert {DateTime.Now:HH:mm:ss}"));
        }

        private static async void Load(string by)
        {
            var why = NotNow();
            if (why != null)
            {
                Refuse(loadButton, $"{by}: nothing loaded, {why}");
                return;
            }
            var source = Newest();
            if (source == null)
            {
                Refuse(loadButton, $"{by}: nothing saved in {Folder} yet", VrOptions.L("Nothing saved", "Nichts gesichert"));
                return;
            }
            var lines = File.ReadAllLines(Path.Combine(source, "spieler.txt"));
            var session = Value(lines, "session");
            if (session != GameSession.CurrentSessionType.ToString())
            {
                Refuse(loadButton, $"{by}: {source} is from a {session} shift, this is {GameSession.CurrentSessionType}: nothing loaded");
                return;
            }
            var when = Path.GetFileName(source).Substring(9, 6).Insert(4, ":").Insert(2, ":");
            if (Time.unscaledTime > confirmUntil)
            {
                confirmUntil = Time.unscaledTime + ConfirmSeconds;
                Plugin.Log.LogInfo($"Trailer quicksave: {by} once, {source} ({Value(lines, "ship")}) loads on a second press within {ConfirmSeconds:0} s");
                VrTrailerMark.Buzz(0.4f, 0.1f);
                Show(loadButton, VrOptions.L($"Load {when}? Again", $"{when} laden? Nochmal"));
                return;
            }
            confirmUntil = -1f;

            if (GameSession.CurrentSessionType == GameSession.SessionType.Career) BackUpCareer();
            busy = true;
            ShipPreview preview;
            try { preview = await ShipPreview.CreateFromFileAsync(Path.Combine(source, "schiff.ship"), bArchiveInvalidFiles: false); }
            finally { busy = false; }
            if (preview == null)
            {
                Refuse(loadButton, $"{by}: the game could not read {source}\\schiff.ship, nothing loaded");
                return;
            }
            placing = TryPose(lines, out placeAt, out placeTurn);
            loadStarted = Time.unscaledTime;
            readySince = -1f;
            checkAt = -1f;
            placed = null;
            Plugin.Log.LogInfo($"Trailer quicksave: LOADING {source}, ship '{preview.ShipName}' (seed {preview.Seed}), the bay anew"
                + (placing ? $", then the body to {placeAt}" : ", no body place saved (the bay's start)") + $"; {NotKept}");
            VrTrailerMark.Buzz(0.8f, 0.25f);
            Show(loadButton, VrOptions.L($"Loading {when}", $"Lade {when}"));
            SceneLoader.Instance.TearDownAndLoadLevelWithShipPreviewAsync(SceneLoader.Instance.CurrentLevelData, preview);
        }

        // After a load: once the bay has played for a second with the new body, the body to the saved place, still.
        private static void Place()
        {
            if (Time.unscaledTime - loadStarted > 90f)
            {
                placing = false;
                Plugin.Log.LogWarning("Trailer quicksave: the body was not put back, the bay did not get ready within 90 s");
                return;
            }
            if (checkAt >= 0f)
            {
                if (Time.unscaledTime < checkAt) return;
                placing = false;
                if (placed == null) return;
                var off = Vector3.Distance(placed.position, placeAt);
                Plugin.Log.LogInfo($"Trailer quicksave: a second later the body is {off:0.00} m from the saved place"
                    + (off > 0.5f ? " (moved since: the game put it elsewhere or it drifted)" : ""));
                return;
            }
            var ready = Time.unscaledTime - loadStarted > 2f && SceneLoader.Instance != null && !SceneLoader.Instance.IsExecutingTearDownAndLoad
                && GameSession.CurrentGameState == GameSession.GameState.Gameplay;
            var body = ready ? Body() : null;
            if (body == null)
            {
                readySince = -1f;
                return;
            }
            if (readySince < 0f) readySince = Time.unscaledTime;
            if (Time.unscaledTime - readySince < 1f) return;
            var from = body.position;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = placeAt;
            body.rotation = placeTurn;
            body.transform.SetPositionAndRotation(placeAt, placeTurn);
            placed = body;
            checkAt = Time.unscaledTime + 1f;
            Plugin.Log.LogInfo($"Trailer quicksave: LOADED, body put back from {from} to {placeAt} ({Time.unscaledTime - loadStarted:0.0} s after the load)");
            VrTrailerMark.Buzz(0.8f, 0.25f);
        }

        private static Rigidbody Body()
        {
            var grab = GameRefs.Grab;
            return grab == null ? null : PlayerBody(grab);
        }

        // Career: the profile and its ship to the backup first (the game saves the loaded ship at the station).
        private static void BackUpCareer()
        {
            var profile = PlayerProfileService.Instance?.Profile;
            if (profile == null) return;
            var backup = Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-backup", DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-vor-schnellladen");
            Directory.CreateDirectory(backup);
            var kept = "";
            foreach (var file in new[] { SaveFile.MakePlayerProfileFilePath(profile.ProfileName), SaveFile.MakePlayerProfileShipFilePath(profile.ProfileName) })
                if (File.Exists(file))
                {
                    File.Copy(file, Path.Combine(backup, Path.GetFileName(file)), true);
                    kept += " " + Path.GetFileName(file);
                }
            Plugin.Log.LogInfo($"Trailer quicksave: career profile '{profile.ProfileName}' backed up to {backup}:{kept}");
        }

        private static void Refuse(GameObject button, string why, string label = null)
        {
            Plugin.Log.LogWarning("Trailer quicksave: " + why);
            VrTrailerMark.Buzz(1f, 0.6f);
            Show(button, label ?? VrOptions.L("Not now (see log)", "Geht nicht (Log)"));
        }

        // The newest saved state with a ship, or null.
        private static string Newest()
        {
            if (!Directory.Exists(Folder)) return null;
            return Directory.GetDirectories(Folder)
                .Where(dir => Path.GetFileName(dir).Length >= 15 && File.Exists(Path.Combine(dir, "schiff.ship")) && File.Exists(Path.Combine(dir, "spieler.txt")))
                .OrderByDescending(dir => Path.GetFileName(dir), StringComparer.Ordinal)
                .FirstOrDefault();
        }

        private static string Value(string[] lines, string key)
        {
            var line = lines.FirstOrDefault(l => l.StartsWith(key + " ", StringComparison.Ordinal));
            return line?.Substring(key.Length + 1).Trim();
        }

        private static bool TryPose(string[] lines, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            var p = Floats(Value(lines, "position"), 3);
            var r = Floats(Value(lines, "rotation"), 4);
            if (p == null || r == null) return false;
            position = new Vector3(p[0], p[1], p[2]);
            rotation = new Quaternion(r[0], r[1], r[2], r[3]);
            return true;
        }

        private static float[] Floats(string text, int count)
        {
            if (text == null) return null;
            var parts = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != count) return null;
            var values = new float[count];
            for (var i = 0; i < count; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])) return null;
            return values;
        }

        private static string Numbers(params float[] values) =>
            string.Join(" ", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
    }
}
