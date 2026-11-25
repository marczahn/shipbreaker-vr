using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BBI.Unity.Game;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: rewinding a shift by up to 5 minutes, to
    // try a take again from shortly before (Raik, 2026-11-25; mostly in free play, where the game saves nothing).
    // Not a smooth rewind like a video, which the game cannot do: it jumps back to a checkpoint and the bay loads anew
    // (a few seconds).
    // Checkpoints: in a shift (free or career, not in the station), every 30 s, the ship as it is, with the game's own
    // ship save (ShipPreview.WriteToFileAsync, what it writes going from the bay to the station: every saveable piece
    // where it is, cut or not, and the machines' states), and the player's body (place, turn), into
    // BepInEx\ShipbreakerVR-trailer\rueckspulen\<time>\ (schiff.ship, spieler.txt); the newest 10 are kept. None while a
    // take is recorded (X+A): writing the ship may cost a frame, so one is written right at the take's start, before
    // OBS starts recording, and the next 30 s after its stop. Each one's time and its longest frame go to the log.
    // Rewinding: X+Y held (left hand, or Ctrl+F5) selects the newest checkpoint of this ship, each further hold one
    // older; the counter's eye shows how far back ("-1:30 A+B LADEN"). A+B held (right hand, or Ctrl+F6) loads it: the
    // bay anew with that ship (SceneLoader.TearDownAndLoadLevelWithShipPreviewAsync with the current level, as the pause
    // menu's Restart does with the ship in memory), then the body put back. The newer checkpoints are dropped (they are
    // what was undone). In a career shift the career's two files go to BepInEx\ShipbreakerVR-backup\<time>-vor-
    // rueckspulen first: the game saves the loaded ship into the career when going to the station.
    // Not rewound (logged): what went into the processor, the barge or the furnace, the tool in hand, oxygen, fuel, the
    // shift's time and the money.
    internal static class VrTrailerRewind
    {
        private const float Interval = 30f;
        private const float FirstAfter = 5f;
        private const int Keep = 10;
        private const float SelectSeconds = 10f;
        private const string Stamp = "yyyyMMdd-HHmmss";
        private const string NotKept = "not rewound: what is in the processor, barge or furnace, the tool in hand, oxygen, fuel, the shift's time, money";

        private static readonly AccessTools.FieldRef<GrabController, Rigidbody> PlayerBody =
            AccessTools.FieldRefAccess<GrabController, Rigidbody>("m_PlayerRigidbodyReference");
        private static readonly Color Yellow = new Color(1f, 0.88f, 0.15f);
        private static readonly Color Red = new Color(1f, 0.25f, 0.2f);
        private static readonly Color Cyan = new Color(0.2f, 1f, 0.95f);
        private static readonly Color Green = new Color(0.25f, 1f, 0.3f);

        private static readonly VrTrailerMark.Combo Back = new VrTrailerMark.Combo();
        private static readonly VrTrailerMark.Combo Go = new VrTrailerMark.Combo();

        private static float nextCheckpoint = -1f;
        private static bool busy;
        // While writing: the frames' longest time, and the usual frame time before (smoothed).
        private static float writeStart;
        private static int writeFrame;
        private static float longestFrame;
        private static int afterFrames = -1;
        private static float usualFrame = 1f / 90f;
        private static string writing;

        private static List<string> choices;
        private static int selected = -1;
        private static float selectUntil;

        private static bool placing;
        private static Vector3 placeAt;
        private static Quaternion placeTurn;
        private static float loadStarted;
        private static float readySince = -1f;
        private static float checkAt = -1f;
        private static Rigidbody placed;

        private static string Folder => Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-trailer", "rueckspulen");
        private static bool On => VrTrailerMark.ToolsOn && (VrSettings.TrailerRewind == null || VrSettings.TrailerRewind.Value);

        private static bool InHab => GameSession.CurrentGameState == GameSession.GameState.Hab
            || (GameSession.CurrentGameState == GameSession.GameState.Paused && GameSession.PrevGameState == GameSession.GameState.Hab);
        private static bool InShift => GameSession.CurrentSessionType != GameSession.SessionType.None && !InHab
            && (GameSession.CurrentGameState == GameSession.GameState.Gameplay || GameSession.CurrentGameState == GameSession.GameState.Paused);

        // From VrTrailerMark when a take starts or stops: a checkpoint now (before OBS starts), none during it.
        public static void TakeToggled(bool started)
        {
            if (!On) return;
            if (started)
            {
                if (NotNow() == null) Checkpoint("take start");
                else Plugin.Log.LogInfo($"Trailer rewind: no checkpoint at the take's start, {NotNow()}");
            }
            else nextCheckpoint = Time.unscaledTime + Interval;
        }

        // From VrTrailerMark.Update, also with the tools off (a load already started still puts the body back).
        public static void Update()
        {
            Measure();
            if (placing) Place();
            if (!On)
            {
                selected = -1;
                return;
            }
            if (selected >= 0 && Time.unscaledTime > selectUntil)
            {
                selected = -1;
                Plugin.Log.LogInfo("Trailer rewind: selection dropped, nothing loaded");
            }

            var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            // The controllers only in play: in the pause menu their buttons work the menu.
            var vr = VrXr.IsRunning && GameSession.CurrentGameState == GameSession.GameState.Gameplay;
            var x = vr && VrInput.Left.Primary.Down;
            var y = vr && VrInput.Left.Secondary.Down;
            var a = vr && VrInput.Right.Primary.Down;
            var b = vr && VrInput.Right.Secondary.Down;
            if (Back.Held(x && y && !a && !b) || (ctrl && Input.GetKeyDown(KeyCode.F5))) Run(StepBack);
            if (Go.Held(a && b && !x && !y) || (ctrl && Input.GetKeyDown(KeyCode.F6))) Run(Load);

            if (!InShift || GameSession.CurrentGameState != GameSession.GameState.Gameplay)
            {
                if (!InShift) nextCheckpoint = -1f;
                return;
            }
            if (VrTrailerMark.Recording || NotNow() != null) return;
            if (nextCheckpoint < 0f) nextCheckpoint = Time.unscaledTime + FirstAfter;
            else if (Time.unscaledTime >= nextCheckpoint) Checkpoint("every 30 s");
        }

        private static void Run(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                busy = false;
                Plugin.Log.LogWarning($"Trailer rewind: failed: {e}");
                Refuse("FEHLER, SIEHE LOG");
            }
        }

        // Why no checkpoint can be written or loaded now, or null.
        private static string NotNow()
        {
            if (busy) return "still writing or loading";
            if (placing) return "still putting the body back after the last load";
            if (SceneLoader.Instance == null || SceneLoader.Instance.IsExecutingTearDownAndLoad) return "a scene is loading";
            if (!InShift) return $"not in a shift ({GameSession.CurrentSessionType}, {GameSession.CurrentGameState})";
            if (ModuleService.Instance?.CurrentShipPreview == null) return "no ship in the bay";
            return null;
        }

        private static string ShipKey(ShipPreview ship) => $"{ship.ShipName} seed {ship.Seed}";

        private static async void Checkpoint(string why)
        {
            nextCheckpoint = Time.unscaledTime + Interval;
            var ship = ModuleService.Instance.CurrentShipPreview;
            var body = Body();
            var name = DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture);
            var target = Path.Combine(Folder, name);
            if (Directory.Exists(target)) return;
            Directory.CreateDirectory(target);
            var pose = new StringBuilder();
            pose.AppendLine($"session {GameSession.CurrentSessionType}");
            pose.AppendLine($"ship {ShipKey(ship)}");
            pose.AppendLine($"level {SceneLoader.Instance.CurrentLevelData.LevelDisplayName}");
            if (body != null)
            {
                pose.AppendLine("position " + Numbers(body.position.x, body.position.y, body.position.z));
                pose.AppendLine("rotation " + Numbers(body.rotation.x, body.rotation.y, body.rotation.z, body.rotation.w));
            }
            File.WriteAllText(Path.Combine(target, "spieler.txt"), pose.ToString());

            busy = true;
            writing = $"{name} ({why})";
            writeStart = Time.realtimeSinceStartup;
            writeFrame = Time.frameCount;
            longestFrame = 0f;
            afterFrames = -1;
            bool ok;
            try { ok = await ship.WriteToFileAsync(Path.Combine(target, "schiff.ship")); }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Trailer rewind: checkpoint {name} failed: {e.Message}");
                ok = false;
            }
            finally { busy = false; }
            var file = new FileInfo(Path.Combine(target, "schiff.ship"));
            if (!ok || !file.Exists)
            {
                Plugin.Log.LogWarning($"Trailer rewind: the game could not save the ship for checkpoint {name}, dropped");
                TryDelete(target);
                writing = null;
                return;
            }
            // The frame the heavy part ran in shows in the next frame's time: measured for two more frames (Measure).
            afterFrames = 2;
            writing += $", {file.Length / 1024} KB, {ShipKey(ship)}" + (body == null ? ", no body found" : "")
                + $", written in {(Time.realtimeSinceStartup - writeStart) * 1000f:0} ms over {Time.frameCount - writeFrame + 1} frames";
            Prune();
        }

        // Each frame: the usual frame time, and around a checkpoint's writing its longest frame, logged when done.
        private static void Measure()
        {
            var dt = Time.unscaledDeltaTime;
            if (writing == null)
            {
                if (dt > 0f && dt < 0.1f) usualFrame = Mathf.Lerp(usualFrame, dt, 0.05f);
                return;
            }
            if (Time.frameCount > writeFrame) longestFrame = Mathf.Max(longestFrame, dt);
            if (afterFrames < 0) return;
            if (afterFrames-- > 0) return;
            var hitch = longestFrame > usualFrame * 2f + 0.005f;
            Plugin.Log.LogInfo($"Trailer rewind: checkpoint {writing}, longest frame {longestFrame * 1000f:0} ms (usual {usualFrame * 1000f:0} ms)"
                + (hitch ? " - a stutter" : ""));
            writing = null;
        }

        // The newest Keep checkpoints stay.
        private static void Prune()
        {
            foreach (var old in All().Skip(Keep)) TryDelete(old);
        }

        // Every checkpoint with a ship, newest first.
        private static List<string> All()
        {
            if (!Directory.Exists(Folder)) return new List<string>();
            return Directory.GetDirectories(Folder)
                .Where(dir => StampOf(dir) != null && File.Exists(Path.Combine(dir, "schiff.ship")) && File.Exists(Path.Combine(dir, "spieler.txt")))
                .OrderByDescending(dir => Path.GetFileName(dir), StringComparer.Ordinal)
                .ToList();
        }

        private static DateTime? StampOf(string dir) =>
            DateTime.TryParseExact(Path.GetFileName(dir), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? at : (DateTime?)null;

        private static string Ago(string dir)
        {
            var seconds = Math.Max(0, (int)(DateTime.Now - StampOf(dir).Value).TotalSeconds);
            return $"-{seconds / 60}:{seconds % 60:00}";
        }

        private static void StepBack()
        {
            var why = NotNow();
            if (why != null)
            {
                Plugin.Log.LogWarning($"Trailer rewind: no rewind now, {why}");
                Refuse("JETZT NICHT");
                return;
            }
            if (selected < 0)
            {
                var ship = ShipKey(ModuleService.Instance.CurrentShipPreview);
                var session = GameSession.CurrentSessionType.ToString();
                choices = All().Where(dir =>
                {
                    var lines = File.ReadAllLines(Path.Combine(dir, "spieler.txt"));
                    return Value(lines, "session") == session && Value(lines, "ship") == ship;
                }).ToList();
                if (choices.Count == 0)
                {
                    Plugin.Log.LogWarning($"Trailer rewind: no checkpoint of this ship ({ship}, {session}) yet");
                    Refuse("NOCH KEIN HALTEPUNKT");
                    return;
                }
            }
            var end = selected >= choices.Count - 1;
            selected = Math.Min(selected + 1, choices.Count - 1);
            selectUntil = UnityEngine.Time.unscaledTime + SelectSeconds;
            var ago = Ago(choices[selected]);
            Plugin.Log.LogInfo($"Trailer rewind: selected {Path.GetFileName(choices[selected])} ({ago}, {selected + 1} of {choices.Count}){(end ? ", the oldest" : "")}; A+B or Ctrl+F6 loads it");
            VrTrailerCounter.Notice($"{ago} A+B LADEN", Yellow, SelectSeconds);
            if (end) VrTrailerMark.Buzz(1f, 0.3f);
            else VrTrailerMark.Buzz(0.5f, 0.06f);
        }

        private static async void Load()
        {
            if (selected < 0)
            {
                Plugin.Log.LogInfo("Trailer rewind: A+B without a selection, first X+Y");
                Refuse("ERST X+Y");
                return;
            }
            var why = NotNow();
            if (why != null)
            {
                Plugin.Log.LogWarning($"Trailer rewind: nothing loaded, {why}");
                Refuse("JETZT NICHT");
                return;
            }
            var source = choices[selected];
            var ago = Ago(source);
            selected = -1;
            if (GameSession.CurrentSessionType == GameSession.SessionType.Career) BackUpCareer();
            busy = true;
            ShipPreview preview;
            try { preview = await ShipPreview.CreateFromFileAsync(Path.Combine(source, "schiff.ship"), bArchiveInvalidFiles: false); }
            finally { busy = false; }
            if (preview == null)
            {
                Plugin.Log.LogWarning($"Trailer rewind: the game could not read {source}\\schiff.ship, nothing loaded");
                Refuse("NICHT LESBAR");
                return;
            }
            var lines = File.ReadAllLines(Path.Combine(source, "spieler.txt"));
            placing = TryPose(lines, out placeAt, out placeTurn);
            loadStarted = UnityEngine.Time.unscaledTime;
            readySince = -1f;
            checkAt = -1f;
            placed = null;
            nextCheckpoint = -1f;
            var dropped = All().Where(dir => string.CompareOrdinal(Path.GetFileName(dir), Path.GetFileName(source)) > 0).ToList();
            foreach (var dir in dropped) TryDelete(dir);
            Plugin.Log.LogInfo($"Trailer rewind: LOADING {Path.GetFileName(source)} ({ago}), ship '{preview.ShipName}' (seed {preview.Seed}), the bay anew"
                + (placing ? $", then the body to {placeAt}" : ", no body place saved (the bay's start)")
                + $"; {dropped.Count} newer checkpoint(s) dropped; {NotKept}");
            VrTrailerCounter.Notice($"LADE {ago}", Cyan, 30f);
            VrTrailerMark.Buzz(0.8f, 0.25f);
            SceneLoader.Instance.TearDownAndLoadLevelWithShipPreviewAsync(SceneLoader.Instance.CurrentLevelData, preview);
        }

        // After a load: once the bay has played for a second with the new body, the body to the saved place, still.
        private static void Place()
        {
            var now = UnityEngine.Time.unscaledTime;
            if (now - loadStarted > 90f)
            {
                placing = false;
                Plugin.Log.LogWarning("Trailer rewind: the body was not put back, the bay did not get ready within 90 s");
                VrTrailerCounter.ClearNotice();
                return;
            }
            if (checkAt >= 0f)
            {
                if (now < checkAt) return;
                placing = false;
                if (placed == null) return;
                var off = Vector3.Distance(placed.position, placeAt);
                Plugin.Log.LogInfo($"Trailer rewind: a second later the body is {off:0.00} m from the checkpoint's place"
                    + (off > 0.5f ? " (moved since: the game put it elsewhere or it drifted)" : ""));
                return;
            }
            var ready = now - loadStarted > 2f && SceneLoader.Instance != null && !SceneLoader.Instance.IsExecutingTearDownAndLoad
                && GameSession.CurrentGameState == GameSession.GameState.Gameplay;
            var body = ready ? Body() : null;
            if (body == null)
            {
                readySince = -1f;
                return;
            }
            if (readySince < 0f) readySince = now;
            if (now - readySince < 1f) return;
            var from = body.position;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = placeAt;
            body.rotation = placeTurn;
            body.transform.SetPositionAndRotation(placeAt, placeTurn);
            placed = body;
            checkAt = now + 1f;
            Plugin.Log.LogInfo($"Trailer rewind: LOADED, body put back from {from} to {placeAt} ({now - loadStarted:0.0} s after the load)");
            VrTrailerCounter.Notice("ZURUECKGESPULT", Green, 2f);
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
            var backup = Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-backup", DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture) + "-vor-rueckspulen");
            Directory.CreateDirectory(backup);
            var kept = "";
            foreach (var file in new[] { SaveFile.MakePlayerProfileFilePath(profile.ProfileName), SaveFile.MakePlayerProfileShipFilePath(profile.ProfileName) })
                if (File.Exists(file))
                {
                    File.Copy(file, Path.Combine(backup, Path.GetFileName(file)), true);
                    kept += " " + Path.GetFileName(file);
                }
            Plugin.Log.LogInfo($"Trailer rewind: career profile '{profile.ProfileName}' backed up to {backup}:{kept}");
        }

        private static void Refuse(string notice)
        {
            VrTrailerCounter.Notice(notice, Red, 3f);
            VrTrailerMark.Buzz(1f, 0.6f);
        }

        private static void TryDelete(string dir)
        {
            try { Directory.Delete(dir, true); }
            catch (Exception e) { Plugin.Log.LogWarning($"Trailer rewind: {dir} not deleted: {e.Message}"); }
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
