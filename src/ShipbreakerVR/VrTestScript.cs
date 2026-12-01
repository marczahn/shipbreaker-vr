using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BBI.Unity.Game;
using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace ShipbreakerVR
{
    // [Test] Testmodus: runs test scripts that move the head and the controllers and press their buttons (VrTestXr),
    // take screenshots and write what the mod sees, so a change can be checked without wearing the headset, also by a
    // developer who is not at the computer: a script dropped into BepInEx\ShipbreakerVR-test\inbox runs on its own,
    // and its results land in BepInEx\ShipbreakerVR-test\results\<script>\ (log.txt with every log line of the run,
    // screenshots, finished.txt at the end). The script then moves to ...\done.
    //
    // One command per line, # starts a comment. Positions are meters in tracking space (Unity's axes: x right, y up,
    // z forward), angles degrees (pitch yaw roll, Unity's Euler order), times seconds.
    //   head X Y Z [P Y R]                 the headset's pose
    //   left|right X Y Z [P Y R]           a controller's grip pose (the aim pose follows, see aim)
    //   left|right off                     the controller's pose from the runtime again (also ends a hold)
    //   left|right hold X Y Z P Y R        keeps the grip pose RELATIVE TO THE HEAD the runtime reports (Raik's headset,
    //                                      or the script's head if it sets one): X Y Z meters in the head's axes, P Y R its
    //                                      angles to the head; the head and the buttons stay Raik's. As 'poses' logs it
    //   left|right release [in] T          blends from the held pose to the real controller over T seconds, then off
    //   poses on [N] | poses off           every Nth frame (default 1) a line in results\<script>\poses.csv: script and
    //                                      game time, the runtime's poses (head, grips, aims; position and angles), each
    //                                      grip relative to the head, both controllers' trigger, grip and buttons; a log
    //                                      line when a trigger goes past 0.5, with the hold command for that grip
    //   ghost left|right X Y Z P Y R [HP HR]  a wire outline of a controller at that pose relative to the head, and one at
    //                                      the real controller, in the counter's eye only (not recorded); green once they
    //                                      meet within 2 cm and 8 degrees; ghost off. HP HR: the head's pitch and roll
    //                                      the pose was taken at (poses.csv head_p, head_r; 0 0 if left out): the
    //                                      outline is drawn for a head turned like that (only its heading follows the
    //                                      real head), so one can look down at it; a small cross shows where to look
    //   move head|left|right X Y Z [P Y R] in T [EASING] [async]
    //                                      glides there over T seconds and waits for it; with async the next lines run
    //                                      at once, so head and hands move together. EASING: linear (default), ease
    //                                      (smooth start and stop), ease-in, ease-out
    //   track head|left|right [async]      a smooth path through keyframes, one per line up to 'end':
    //     T X Y Z [P Y R]                  T seconds after the start; the spline passes every key and starts and stops
    //   end                                gently. Without a key at 0 it starts where the device is.
    //   waitmoves                          waits until every glide and track has arrived
    //   left|right BUTTON VALUE            trigger, grip, a, b, x, y, menu, stickclick, or an input path (input/...)
    //   left|right stick X Y               the thumbstick
    //   press left|right BUTTON [T]        down, T seconds (default 0.2), up again
    //   aim P Y R                          the aim pose relative to the grip pose
    //   ipd METERS                         distance between the eyes (default 0.064)
    //   reset                              everything from the runtime again
    //   wait T | frames N                  waits
    //   waitlog TEXT [T]                   waits until a log line contains TEXT, at most T seconds (default 60); only
    //                                      lines written after this command count
    //   waitgame [T]                       waits until the player is in a shift: no load screen, not in the Hab, and the
    //                                      VR camera follows the game's main camera; at most T seconds (default 180)
    //   vr on|off                          starts or stops VR (F3)
    //   recenter                           centers the view (F4)
    //   config SECTION/KEY VALUE           changes a setting, e.g. config Steuerung/Klettern false
    //   screenshot NAME                    saves each eye's image (with alternate eyes), the game window and the UI texture
    //   dump [LABEL]                       writes what is drawn around the player (as F8) and the runtime's poses
    //   log TEXT                           writes TEXT into the log
    //   quit                               quits the game
    //   restart                            quits the game and starts it again (for changes to the OpenXR setup)
    // For trailer recordings:
    //   capturefps N                       the game advances exactly 1/N s per frame (Time.captureFramerate), however
    //                                      long the frame takes; the script's clock follows it. 0 switches it off
    //   timescale X                        the game's time runs at X (0.25 = slow motion, debris and sparks included);
    //                                      the script's moves keep their speed, so the view can sweep through a slowed
    //                                      moment. 1 = normal
    //   record NAME [N]                    saves the game window as results\<script>\NAME\00001.png ... every frame (every
    //                                      Nth), for ffmpeg -framerate <fps> -i %05d.png; best with capturefps. With the
    //                                      spectator camera its picture at its own size instead
    //   record stop                        stops saving
    //   hud on|off                         the HUD visor in front of the eyes (menus stay); with the spectator camera only
    //                                      there, the headset keeps it
    //   lasers on|off                      the aiming lasers (with the spectator camera only there)
    //   spectator on|off                   the spectator camera for the window (VrSpectatorCamera), whatever the config says
    //   spectator mode head|shoulder|fixed|script   where it is; script: where track/move spectator put it
    //   spectator smooth K                 its smoothing per second (0 off: a scripted turn exactly as written)
    //   spectator fov DEGREES              its horizontal field of view
    //   spectator roll free|slow|level     its roll
    //   move spectator X Y Z [P Y R] in T [EASING] [async], track spectator [async] ... end
    //                                      as for the head: poses in the rig (tracking space, as the head's), mode script.
    //                                      Two takes with the same track turn the same (smooth 0 for a wipe cut)
    //   flyby [DELAY] | flyby stop         a background ship flies past (VrTrailerFlyby), its sound DELAY s later (0 if left out)
    //   hide TEXT                          switches off every renderer whose object path contains TEXT, e.g. geo_arms
    //                                      (the suit's arms); objects that appear later are not hidden; hide off shows
    //                                      them all again
    //   reloadshift                        loads the current free-play shift again (same ship, start position), for the
    //                                      next take without the menus; only in free play, so no career save is touched.
    //                                      Follow it with waitgame (and the load screen's A press, if the game asks)
    //   renderers [R] [TEXT]               logs the paths of the visible renderers within R meters of the view
    //                                      (default 5), nearest first, optionally only those containing TEXT; to find
    //                                      names for hide
    //   vfx TEXT [play|stop|list|look|event NAME]  the game's VFX Graph effects whose object path contains TEXT: play
    //                                      starts them over (Reinit, which sends their start event); list logs them with
    //                                      distance, the head's pitch and yaw towards them and live particles; look turns
    //                                      the head towards them (the last one found); event sends a named event, e.g.
    //                                      vfx FX_Gate event Step1 for the blue launch flash at the big station
    //   waitlook TEXT [DEG] [T]            waits until the view points at the VFX Graph effect whose path contains TEXT,
    //                                      within DEG degrees (default 15), at most T seconds (default 600): a take can
    //                                      start when the player in the headset looks there
    //   face TEXT                          turns the playspace around its up axis (like a snap turn) so that the VFX Graph
    //                                      effect whose path contains TEXT lies straight ahead of the view; up and down stay,
    //                                      the horizon stays level
    //   showroom on|off                    the mannequin and the mirror by the kiosk (Raik's local test tools); off stays
    //                                      until on or the next start of the game
    //   fog ship [NEAR] [DEPTH] [BLACK] | on [NEAR] | off | info   black fog to end a take in the dark, see VrTrailerFog
    // capturefps, timescale, record, hud, lasers, hide, fog, holds, poses, ghosts and the spectator's settings end with
    // the script.
    //
    // A script in BepInEx\ShipbreakerVR-test\autorun (the first by name) runs at the start of every shift instead, for
    // a series of takes (Raik, 2026-11-23): it stays there, starts each time the player comes into a shift (after a
    // load screen, the menu or the Hab) while no other script runs, and ends when the player has been out of the shift
    // for 3 s, logging "Test NAME ended with the shift". Deleting the file stops it.
    internal static class VrTestScript
    {
        static VrTestScript() => VrSession.OnUnload("test scripts", () => Finish("unloaded"));

        private static readonly string Root = Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-test");
        private static string Inbox => Path.Combine(Root, "inbox");
        private static string Autorun => Path.Combine(Root, "autorun");
        // The player in a shift, as InShift says but out of it only after 3 s without, so a frame without the camera
        // neither starts nor ends an autorun script.
        private static bool inShift;
        private static float outOfShiftSince = -1f;
        private static bool autorunning;

        private static string name;
        private static string results;
        private static List<string> lines;
        private static int next;
        private static float waitUntil;
        private static int waitFrames;
        private static string waitForLog;
        private static volatile bool logSeen;
        private static readonly List<VrTestTrack> Tracks = new List<VrTestTrack>();
        private static bool waitForTracks;
        private static Func<bool> waitCondition;
        private static string waitConditionName;
        // The script's clock: real time, or 1/capturefps per frame while that is set.
        private static float clock;
        private static int captureFps;
        private static bool timeScaled;
        private static string recordFolder;
        private static int recordEvery, recordFrame, recordSaved;
        private static readonly List<Renderer> Hidden = new List<Renderer>();

        // Read by VrUi and its pass.
        // Since when a record runs (unscaled time), -1 none: the spectator camera's frame shows it.
        public static float RecordingSince => recordFolder != null ? recordStart : -1f;
        private static float recordStart;
        public static bool HideHud { get; private set; }
        public static bool HideLasers { get; private set; }
        private static readonly List<(float At, VrTestXr.Device Hand, string Input)> Releases = new List<(float, VrTestXr.Device, string)>();
        private static Listener listener;
        private static int failures;
        private static float nextInboxCheck;

        public static bool Running => lines != null;

        // From VrSession.Update.
        public static void Update()
        {
            if (!VrSettings.TestMode.Value) return;
            VrTestXr.Register();
            var entered = WatchShift(out var left);
            if (Running && autorunning && left)
            {
                Finish("ended with the shift");
                return;
            }
            if (!Running)
            {
                if (entered && TryStartAutorun()) return;
                if (Time.unscaledTime < nextInboxCheck) return;
                nextInboxCheck = Time.unscaledTime + 1f;
                TryStartNext();
                return;
            }
            clock += captureFps > 0 ? 1f / captureFps : Time.unscaledDeltaTime;
            var now = clock;
            Step(now);
            WritePoses(now);
            VrTrailerFog.Update();
            Record();
            while (Running && next < lines.Count && Ready(now))
            {
                var line = lines[next++];
                try { Execute(line.Trim(), now); }
                catch (Exception e)
                {
                    failures++;
                    Plugin.Log.LogError($"Test {name} line {next}: '{line}' failed: {e.Message}");
                }
            }
            if (Running && next >= lines.Count && Ready(now) && Tracks.Count == 0 && Releases.Count == 0) Finish(failures == 0 ? "finished" : $"finished with {failures} failed lines");
        }

        private static bool Ready(float now)
        {
            if (waitCondition != null)
            {
                var met = waitCondition();
                if (!met && now < waitUntil) return false;
                if (met) Plugin.Log.LogInfo($"Test {name}: {waitConditionName} after {now:0.0} s script time, game state {GameSession.CurrentGameState}");
                else Plugin.Log.LogWarning($"Test {name}: {waitConditionName} not reached in time, game state {GameSession.CurrentGameState}");
                waitCondition = null;
                waitUntil = now;
            }
            if (waitForTracks)
            {
                if (Tracks.Count > 0) return false;
                waitForTracks = false;
            }
            if (waitFrames > 0)
            {
                waitFrames--;
                return false;
            }
            if (waitForLog != null)
            {
                if (logSeen || now >= waitUntil)
                {
                    if (!logSeen) Plugin.Log.LogWarning($"Test {name}: no log line with '{waitForLog}' in time");
                    waitForLog = null;
                    waitUntil = now;
                }
                else return false;
            }
            return now >= waitUntil;
        }

        private static void TryStartNext()
        {
            if (!Directory.Exists(Inbox))
            {
                Directory.CreateDirectory(Inbox);
                return;
            }
            var file = Directory.GetFiles(Inbox, "*.txt").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (file == null) return;
            var text = File.ReadAllLines(file).ToList();
            var done = Path.Combine(Root, "done");
            Directory.CreateDirectory(done);
            var target = Path.Combine(done, Path.GetFileName(file));
            if (File.Exists(target)) File.Delete(target);
            File.Move(file, target);
            Begin(file, text, "");
        }

        // The autorun script, as the player has just come into a shift; it stays in its folder for the next shift.
        private static bool TryStartAutorun()
        {
            if (!Directory.Exists(Autorun)) return false;
            var file = Directory.GetFiles(Autorun, "*.txt").OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (file == null) return false;
            Begin(file, File.ReadAllLines(file).ToList(), " for this shift (autorun)");
            autorunning = true;
            return true;
        }

        // In or out of a shift; true on the frame the player comes in, left on the frame they count as out (3 s after).
        private static bool WatchShift(out bool left)
        {
            left = false;
            if (InShift())
            {
                outOfShiftSince = -1f;
                if (inShift) return false;
                inShift = true;
                return true;
            }
            if (!inShift) return false;
            if (outOfShiftSince < 0f) outOfShiftSince = Time.unscaledTime;
            if (Time.unscaledTime - outOfShiftSince < 3f) return false;
            inShift = false;
            left = true;
            return false;
        }

        private static void Begin(string file, List<string> text, string how)
        {
            name = Path.GetFileNameWithoutExtension(file);
            lines = text;
            autorunning = false;
            results = Path.Combine(Path.Combine(Root, "results"), name);
            if (Directory.Exists(results)) Directory.Delete(results, true);
            Directory.CreateDirectory(results);
            next = 0;
            failures = 0;
            waitUntil = 0f;
            waitFrames = 0;
            waitForLog = null;
            waitForTracks = false;
            waitCondition = null;
            clock = 0f;
            listener = new Listener(Path.Combine(results, "log.txt"));
            BepInEx.Logging.Logger.Listeners.Add(listener);
            Plugin.Log.LogInfo($"Test {name} started{how} ({lines.Count} lines), {Plugin.Name} {Plugin.Version}, VR {(VrXr.IsRunning ? "running" : "off")}, test input {(VrTestXr.Hooked ? "hooked" : "NOT hooked: restart the game with Test/Testmodus on")}");
        }

        private static void Finish(string how)
        {
            if (!Running) return;
            Plugin.Log.LogInfo($"Test {name} {how}");
            autorunning = false;
            VrTestXr.Reset();
            Tracks.Clear();
            Releases.Clear();
            StopPoses();
            VrTestGhost.Target = null;
            lines = null;
            if (captureFps > 0) Time.captureFramerate = 0;
            captureFps = 0;
            if (timeScaled) Time.timeScale = 1f;
            timeScaled = false;
            StopRecording();
            HideHud = false;
            HideLasers = false;
            VrSpectatorCamera.EndScript();
            ShowHidden();
            VrTrailerFog.Remove();
            if (listener != null)
            {
                BepInEx.Logging.Logger.Listeners.Remove(listener);
                listener.Dispose();
                listener = null;
            }
            try { File.WriteAllText(Path.Combine(results, "finished.txt"), $"{how}\r\n"); }
            catch (Exception e) { Plugin.Log.LogWarning($"Test {name}: {e.Message}"); }
        }

        // Glides, tracks and timed releases, every frame.
        private static void Step(float now)
        {
            for (var i = Tracks.Count - 1; i >= 0; i--)
            {
                var track = Tracks[i];
                if (track.Spectator) VrSpectatorCamera.ScriptPose = track.Evaluate(now);
                else VrTestXr.SetPose(track.Device, track.Evaluate(now));
                if (track.Done(now)) Tracks.RemoveAt(i);
            }
            for (var i = Releases.Count - 1; i >= 0; i--)
            {
                if (now < Releases[i].At) continue;
                VrTestXr.SetInput(Releases[i].Hand, Releases[i].Input, 0f);
                Releases.RemoveAt(i);
            }
        }

        private static void Execute(string line, float now)
        {
            if (line.Length == 0 || line.StartsWith("#")) return;
            var words = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var command = words[0].ToLowerInvariant();
            Plugin.Log.LogInfo($"Test {name} line {next}: {line}");
            switch (command)
            {
                case "head":
                case "left":
                case "right":
                    Device(command, words.Skip(1).ToArray());
                    return;
                case "move":
                {
                    var spectatorMove = words.Length > 1 && words[1].ToLowerInvariant() == "spectator";
                    var device = spectatorMove ? VrTestXr.Device.Head : ParseDevice(words[1]);
                    var inAt = Array.FindIndex(words, w => w.ToLowerInvariant() == "in");
                    if (inAt < 0 || inAt + 1 >= words.Length) throw new FormatException("move needs 'in SECONDS'");
                    var to = ParsePose(words.Skip(2).Take(inAt - 2).ToArray(), spectatorMove ? VrSpectatorCamera.CurrentInRig() : VrTestXr.GetPose(device));
                    var duration = Number(words[inAt + 1]);
                    var easing = VrTestTrack.Easing.Linear;
                    var async = false;
                    foreach (var word in words.Skip(inAt + 2))
                    {
                        if (word.ToLowerInvariant() == "async") async = true;
                        else easing = VrTestTrack.ParseEasing(word);
                    }
                    if (spectatorMove)
                    {
                        VrSpectatorCamera.ScriptMode = VrSpectatorCamera.Mode.Skript;
                        Start(new VrTestTrack(device, now, new[] { 0f, duration }, new[] { VrSpectatorCamera.ScriptPose ?? VrSpectatorCamera.CurrentInRig(), to }, easing) { Spectator = true }, async, now);
                    }
                    else Start(new VrTestTrack(device, now, new[] { 0f, duration }, new[] { Current(device), to }, easing), async, now);
                    return;
                }
                case "track":
                {
                    var spectatorTrack = words.Length > 1 && words[1].ToLowerInvariant() == "spectator";
                    var device = spectatorTrack ? VrTestXr.Device.Head : ParseDevice(words[1]);
                    var async = words.Length > 2 && words[2].ToLowerInvariant() == "async";
                    var times = new List<float>();
                    var keys = new List<VrTestXr.Pose>();
                    var previous = spectatorTrack ? VrSpectatorCamera.ScriptPose ?? VrSpectatorCamera.CurrentInRig() : VrTestXr.GetPose(device);
                    while (true)
                    {
                        if (next >= lines.Count) throw new FormatException("track without 'end'");
                        var key = lines[next++].Trim();
                        if (key.Length == 0 || key.StartsWith("#")) continue;
                        var parts = key.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                        if (parts[0].ToLowerInvariant() == "end") break;
                        var pose = ParsePose(parts.Skip(1).ToArray(), previous);
                        times.Add(Number(parts[0]));
                        keys.Add(pose);
                        previous = pose;
                    }
                    if (times.Count == 0) throw new FormatException("track without keys");
                    if (times[0] > 0f)
                    {
                        times.Insert(0, 0f);
                        keys.Insert(0, spectatorTrack ? VrSpectatorCamera.ScriptPose ?? VrSpectatorCamera.CurrentInRig() : Current(device));
                    }
                    if (times.Count == 1)
                    {
                        times.Add(0f);
                        keys.Add(keys[0]);
                    }
                    if (spectatorTrack) VrSpectatorCamera.ScriptMode = VrSpectatorCamera.Mode.Skript;
                    Start(new VrTestTrack(device, now, times.ToArray(), keys.ToArray()) { Spectator = spectatorTrack }, async, now);
                    return;
                }
                case "spectator":
                    Spectator(words);
                    return;
                case "waitgame":
                    waitCondition = InShift;
                    waitConditionName = "in the shift";
                    waitUntil = now + (words.Length > 1 ? Number(words[1]) : 180f);
                    return;
                case "reloadshift":
                    ReloadShift();
                    return;
                case "renderers":
                {
                    var radius = words.Length > 1 && IsNumber(words[1]) ? Number(words[1]) : 5f;
                    var skip = words.Length > 1 && IsNumber(words[1]) ? 2 : 1;
                    ListRenderers(radius, words.Length > skip ? string.Join(" ", words.Skip(skip)) : null);
                    return;
                }
                case "vfx":
                    if (words.Length < 2) throw new FormatException("vfx needs a part of the object path");
                    Vfx(words[1], words.Length > 2 ? words[2].ToLowerInvariant() : "play", words.Length > 3 ? words[3] : null);
                    return;
                case "waitlook":
                {
                    if (words.Length < 2) throw new FormatException("waitlook needs a part of the effect's object path");
                    var text = words[1];
                    var within = words.Length > 2 ? Number(words[2]) : 15f;
                    waitCondition = () => LooksAt(text, within);
                    waitConditionName = $"looking at '{text}' within {within:0} degrees";
                    waitUntil = now + (words.Length > 3 ? Number(words[3]) : 600f);
                    return;
                }
                case "face":
                    if (words.Length < 2) throw new FormatException("face needs a part of the effect's object path");
                    Face(words[1]);
                    return;
                case "showroom":
                    VrSuitLocal.SetShowroom(words.Length > 1 && OnOff(words[1]));
                    Plugin.Log.LogInfo($"Test {name}: mannequin and mirror {(VrSuitLocal.Showroom ? "on" : "off")}");
                    return;
                case "fog":
                {
                    var what = words.Length > 1 ? words[1].ToLowerInvariant() : "info";
                    if (what == "ship") VrTrailerFog.Ship(words.Length > 2 ? Number(words[2]) : 1.5f, words.Length > 3 ? Number(words[3]) : 3f, words.Length > 4 ? Number(words[4]) : 1.5f);
                    else if (what == "on") VrTrailerFog.On(words.Length > 2 ? Number(words[2]) : 1.5f);
                    else if (what == "off") VrTrailerFog.Remove();
                    else if (what == "info") VrTrailerFog.Info();
                    else throw new FormatException("fog ship [NEAR] [DEPTH] [BLACK] | on [NEAR] | off | info");
                    return;
                }
                case "waitmoves":
                    waitForTracks = true;
                    return;
                case "capturefps":
                    captureFps = Math.Max(0, (int)Number(words[1]));
                    Time.captureFramerate = captureFps;
                    return;
                case "timescale":
                {
                    var scale = Number(words[1]);
                    if (scale <= 0f || scale > 4f) throw new FormatException("timescale must be above 0 and at most 4");
                    Time.timeScale = scale;
                    timeScaled = scale != 1f;
                    return;
                }
                case "record":
                    if (words[1].ToLowerInvariant() == "stop") StopRecording();
                    else StartRecording(words[1], words.Length > 2 ? Math.Max(1, (int)Number(words[2])) : 1);
                    return;
                case "hud":
                    HideHud = !OnOff(words[1]);
                    return;
                case "lasers":
                    HideLasers = !OnOff(words[1]);
                    return;
                case "flyby":
                    if (words.Length > 1 && words[1].ToLowerInvariant() == "stop") VrTrailerFlyby.Stop("script");
                    else VrTrailerFlyby.Schedule("script", words.Length > 1 ? Math.Max(0f, Number(words[1])) : 0f);
                    return;
                case "hide":
                {
                    var text = line.Substring(words[0].Length).Trim();
                    if (text.ToLowerInvariant() == "off") ShowHidden();
                    else Hide(text);
                    return;
                }
                case "press":
                {
                    var hand = ParseDevice(words[1]);
                    var input = Input(words[2]);
                    var duration = words.Length > 3 ? Number(words[3]) : 0.2f;
                    VrTestXr.SetInput(hand, input, 1f);
                    Releases.Add((now + duration, hand, input));
                    waitUntil = now + duration;
                    waitFrames = 1;
                    return;
                }
                case "poses":
                    if (words[1].ToLowerInvariant() == "off") StopPoses();
                    else if (OnOff(words[1])) StartPoses(words.Length > 2 ? Math.Max(1, (int)Number(words[2])) : 1);
                    return;
                case "ghost":
                    if (words[1].ToLowerInvariant() == "off") VrTestGhost.Target = null;
                    else
                    {
                        VrTestGhost.Hand = ParseDevice(words[1]);
                        var args = words.Skip(2).ToArray();
                        VrTestGhost.HeadPitch = args.Length >= 8 ? Number(args[6]) : 0f;
                        VrTestGhost.HeadRoll = args.Length >= 8 ? Number(args[7]) : 0f;
                        VrTestGhost.Target = ParsePose(args.Length >= 8 ? args.Take(6).ToArray() : args, null);
                    }
                    return;
                case "aim":
                    VrTestXr.SetAimOffset(Quaternion.Euler(Number(words[1]), Number(words[2]), Number(words[3])));
                    return;
                case "ipd":
                    VrTestXr.Ipd = Number(words[1]);
                    return;
                case "reset":
                    VrTestXr.Reset();
                    Tracks.Clear();
                    return;
                case "wait":
                    waitUntil = now + Number(words[1]);
                    return;
                case "frames":
                    waitFrames = (int)Number(words[1]);
                    return;
                case "waitlog":
                {
                    var timeout = 60f;
                    var text = line.Substring(words[0].Length).Trim();
                    var last = words[words.Length - 1];
                    if (words.Length > 2 && float.TryParse(last, NumberStyles.Float, CultureInfo.InvariantCulture, out var t))
                    {
                        timeout = t;
                        text = text.Substring(0, text.Length - last.Length).Trim();
                    }
                    logSeen = false;
                    waitForLog = text;
                    listener.WaitFor = text;
                    waitUntil = now + timeout;
                    return;
                }
                case "vr":
                    var on = words[1].ToLowerInvariant() == "on";
                    if (on != VrXr.IsRunning) VrXr.Toggle();
                    return;
                case "recenter":
                    VrCamera.RecenterView();
                    return;
                case "config":
                    SetConfig(words[1], line.Substring(line.IndexOf(words[1], StringComparison.Ordinal) + words[1].Length).Trim());
                    return;
                case "screenshot":
                    VrDiagnostics.SaveImages(VrUi.Instance, results, words.Length > 1 ? words[1] : $"line{next}");
                    return;
                case "dump":
                    var label = words.Length > 1 ? line.Substring(words[0].Length).Trim() : $"test {name} line {next}";
                    if (VrCamera.Instance != null) VrDiagnostics.Dump(VrCamera.Instance, label, false);
                    else Plugin.Log.LogInfo($"Dump ({label}): no VR camera");
                    Plugin.Log.LogInfo($"Poses from the runtime: {VrTestXr.DescribeReported()}");
                    return;
                case "log":
                    Plugin.Log.LogInfo($"Test {name}: {line.Substring(words[0].Length).Trim()}");
                    return;
                case "quit":
                case "restart":
                    Finish(command == "quit" ? "quits the game" : "restarts the game");
                    if (command == "restart") Relaunch();
                    Application.Quit();
                    return;
                default:
                    throw new FormatException($"unknown command '{words[0]}'");
            }
        }

        // A new path for the device replaces the one it is on; without async the script waits until it has arrived.
        private static void Start(VrTestTrack track, bool async, float now)
        {
            Tracks.RemoveAll(t => t.Spectator == track.Spectator && (track.Spectator || t.Device == track.Device));
            Tracks.Add(track);
            if (!async) waitUntil = now + track.Duration;
        }

        // spectator on|off | mode head|shoulder|fixed|script | smooth K | fov DEGREES | roll free|slow|level
        private static void Spectator(string[] words)
        {
            if (words.Length < 2) throw new FormatException("spectator needs on, off, mode, smooth, fov or roll");
            switch (words[1].ToLowerInvariant())
            {
                case "on":
                case "off":
                    VrSpectatorCamera.ScriptOn = OnOff(words[1]);
                    break;
                case "mode":
                    if (words.Length < 3) throw new FormatException("spectator mode needs head, shoulder, fixed or script");
                    switch (words[2].ToLowerInvariant())
                    {
                        case "head": VrSpectatorCamera.ScriptMode = VrSpectatorCamera.Mode.Kopf; break;
                        case "shoulder": VrSpectatorCamera.ScriptMode = VrSpectatorCamera.Mode.Schulter; break;
                        case "fixed": VrSpectatorCamera.ScriptMode = VrSpectatorCamera.Mode.Fest; break;
                        case "script": VrSpectatorCamera.ScriptMode = VrSpectatorCamera.Mode.Skript; break;
                        default: throw new FormatException($"'{words[2]}' is not head, shoulder, fixed or script");
                    }
                    break;
                case "smooth":
                    if (words.Length < 3) throw new FormatException("spectator smooth needs a number");
                    VrSpectatorCamera.ScriptSmoothing = Mathf.Max(0f, Number(words[2]));
                    break;
                case "fov":
                    if (words.Length < 3) throw new FormatException("spectator fov needs degrees");
                    VrSpectatorCamera.ScriptFov = Number(words[2]);
                    break;
                case "roll":
                    if (words.Length < 3) throw new FormatException("spectator roll needs free, slow or level");
                    switch (words[2].ToLowerInvariant())
                    {
                        case "free": VrSpectatorCamera.ScriptRoll = VrSettings.SpectatorRoll.Frei; break;
                        case "slow": VrSpectatorCamera.ScriptRoll = VrSettings.SpectatorRoll.Langsam; break;
                        case "level": VrSpectatorCamera.ScriptRoll = VrSettings.SpectatorRoll.Gerade; break;
                        default: throw new FormatException($"'{words[2]}' is not free, slow or level");
                    }
                    break;
                default:
                    throw new FormatException($"'{words[1]}' is not on, off, mode, smooth, fov or roll");
            }
            Plugin.Log.LogInfo($"Test {name}: spectator camera {(VrSpectatorCamera.Wanted ? "on" : "off")}, mode {VrSpectatorCamera.CurrentMode}");
        }

        private static bool OnOff(string word)
        {
            switch (word.ToLowerInvariant())
            {
                case "on": return true;
                case "off": return false;
                default: throw new FormatException($"'{word}' is not on or off");
            }
        }

        private static void StartRecording(string folder, int every)
        {
            StopRecording();
            recordFolder = Path.Combine(results, folder);
            if (Directory.Exists(recordFolder)) Directory.Delete(recordFolder, true);
            Directory.CreateDirectory(recordFolder);
            recordEvery = every;
            recordFrame = 0;
            recordSaved = 0;
            recordStart = Time.unscaledTime;
            Plugin.Log.LogInfo($"Test {name}: recording {(VrSpectatorCamera.Active ? "the spectator camera" : "the game window")} to {recordFolder}{(captureFps > 0 ? $" at {captureFps} fps game time" : " (no capturefps: frames follow real time)")}");
        }

        private static void StopRecording()
        {
            if (recordFolder == null) return;
            Plugin.Log.LogInfo($"Test {name}: recording stopped, {recordSaved} frames in {recordFolder}");
            recordFolder = null;
        }

        // ScreenCapture writes the window at the end of this frame.
        private static void Record()
        {
            if (recordFolder == null) return;
            if (recordFrame++ % recordEvery != 0) return;
            recordSaved++;
            var file = Path.Combine(recordFolder, recordSaved.ToString("00000", CultureInfo.InvariantCulture) + ".png");
            if (!VrSpectatorCamera.SavePng(file)) ScreenCapture.CaptureScreenshot(file);
        }

        private static void Hide(string text)
        {
            var count = 0;
            foreach (var renderer in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (!renderer.enabled || Hidden.Contains(renderer)) continue;
                if (VrUtil.Path(renderer.transform).IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                renderer.enabled = false;
                Hidden.Add(renderer);
                count++;
                if (count <= 20) Plugin.Log.LogInfo($"Test {name}: hidden {VrUtil.Path(renderer.transform)}");
            }
            Plugin.Log.LogInfo($"Test {name}: {count} renderers with '{text}' hidden");
        }

        // In a shift: the game's main camera exists and the VR camera follows it, outside the Hab and any load screen.
        private static bool InShift()
        {
            var main = LynxCameraController.MainCamera;
            var vr = VrCamera.Instance;
            var loading = SceneLoader.Instance != null && SceneLoader.Instance.LoadScreenVisible;
            return main != null && vr != null && vr.GameCamera == main && !vr.FollowsHab && VrHab.Camera == null && !loading;
        }

        private static void ReloadShift()
        {
            var loader = SceneLoader.Instance;
            if (loader == null) throw new InvalidOperationException("no scene loader");
            if (GameSession.CurrentSessionType != GameSession.SessionType.FreeMode)
                throw new InvalidOperationException($"reloadshift only works in free play (now {GameSession.CurrentSessionType}), to keep career saves untouched");
            bool busy;
            try { busy = loader.IsExecutingTearDownAndLoad; }
            catch (NullReferenceException) { busy = false; }
            if (busy) throw new InvalidOperationException("the game is already loading");
            Plugin.Log.LogInfo($"Test {name}: reloading the shift");
            loader.TearDownAndReloadCurrentSceneAsync();
        }

        private static void ListRenderers(float radius, string text)
        {
            var vr = VrCamera.Instance;
            var eye = vr != null && vr.Camera != null ? vr.Camera.transform.position : Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            var found = new List<(float Distance, string Line)>();
            foreach (var renderer in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var distance = Mathf.Sqrt(renderer.bounds.SqrDistance(eye));
                if (distance > radius) continue;
                var path = VrUtil.Path(renderer.transform);
                if (text != null && path.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                found.Add((distance, $"{distance:0.00} m {renderer.GetType().Name} layer {renderer.gameObject.layer} {path}"));
            }
            Plugin.Log.LogInfo($"Test {name}: {found.Count} renderers within {radius} m{(text != null ? $" with '{text}'" : "")}");
            foreach (var entry in found.OrderBy(f => f.Distance).Take(80)) Plugin.Log.LogInfo($"  {entry.Line}");
        }

        // VisualEffect lives in UnityEngine.VFXModule, which the mod does not reference; reflection keeps it that way.
        private static readonly Type VisualEffectType = Type.GetType("UnityEngine.VFX.VisualEffect, UnityEngine.VFXModule");

        private static void Vfx(string text, string action, string eventName)
        {
            if (VisualEffectType == null) throw new InvalidOperationException("no VisualEffect type in this game");
            var vr = VrCamera.Instance;
            var eye = vr != null && vr.Camera != null ? vr.Camera.transform.position : Camera.main != null ? Camera.main.transform.position : Vector3.zero;
            var count = 0;
            foreach (var effect in UnityEngine.Object.FindObjectsOfType(VisualEffectType).OfType<Behaviour>())
            {
                var path = VrUtil.Path(effect.transform);
                if (path.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                count++;
                var alive = VisualEffectType.GetProperty("aliveParticleCount")?.GetValue(effect, null);
                // Direction in tracking space, as a head pose's pitch and yaw would be written in a script.
                var rig = vr != null ? vr.transform.parent : null;
                var local = rig != null ? rig.InverseTransformDirection(effect.transform.position - eye).normalized : Vector3.forward;
                var yaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
                var pitch = -Mathf.Asin(Mathf.Clamp(local.y, -1f, 1f)) * Mathf.Rad2Deg;
                var where = $"{Vector3.Distance(eye, effect.transform.position):0} m, pitch {pitch:0} yaw {yaw:0}, {alive} particles, {(effect.isActiveAndEnabled ? "on" : "off")}: {path}";
                switch (action)
                {
                    case "list":
                        break;
                    case "look":
                    {
                        var head = VrTestXr.GetPose(VrTestXr.Device.Head) ?? new VrTestXr.Pose(new Vector3(0f, 1.7f, 0f), Quaternion.identity);
                        VrTestXr.SetPose(VrTestXr.Device.Head, new VrTestXr.Pose(head.Position, Quaternion.Euler(pitch, yaw, 0f)));
                        break;
                    }
                    case "play":
                        if (!effect.gameObject.activeSelf) effect.gameObject.SetActive(true);
                        effect.enabled = true;
                        VisualEffectType.GetMethod("Reinit", Type.EmptyTypes)?.Invoke(effect, null);
                        break;
                    case "stop":
                        VisualEffectType.GetMethod("Stop", Type.EmptyTypes)?.Invoke(effect, null);
                        break;
                    case "event":
                        if (string.IsNullOrEmpty(eventName)) throw new FormatException("vfx TEXT event NAME");
                        VisualEffectType.GetMethod("SendEvent", new[] { typeof(string) })?.Invoke(effect, new object[] { eventName });
                        break;
                    default:
                        throw new FormatException("vfx TEXT [play|stop|list|look|event NAME]");
                }
                Plugin.Log.LogInfo($"Test {name}: vfx {action}{(eventName != null ? " " + eventName : "")} {where}");
            }
            Plugin.Log.LogInfo($"Test {name}: vfx {action} on {count} effects with '{text}'");
        }

        // Turns the playspace so that the first effect whose path contains text lies ahead of the view, around the
        // playspace's up axis only.
        private static void Face(string text)
        {
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null || VisualEffectType == null) throw new InvalidOperationException("no VR camera");
            var effect = UnityEngine.Object.FindObjectsOfType(VisualEffectType).OfType<Behaviour>()
                .FirstOrDefault(e => VrUtil.Path(e.transform).IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
            if (effect == null) throw new InvalidOperationException($"no effect with '{text}'");
            var up = vr.Playspace * Vector3.up;
            var view = vr.Camera.transform;
            var ahead = Vector3.ProjectOnPlane(view.forward, up);
            var target = Vector3.ProjectOnPlane(effect.transform.position - view.position, up);
            if (ahead.sqrMagnitude < 1e-6f || target.sqrMagnitude < 1e-6f) throw new InvalidOperationException("no direction to turn to");
            var angle = Vector3.SignedAngle(ahead, target, up);
            VrControls.AddTurn(Quaternion.AngleAxis(angle, up));
            var pitch = 90f - Vector3.Angle(up, effect.transform.position - view.position);
            Plugin.Log.LogInfo($"Test {name}: face turns {angle:0} degrees to {VrUtil.Path(effect.transform)}; it lies {pitch:0} degrees above the horizon");
        }

        // Whether the view points at a VFX Graph effect whose path contains text, within the given angle.
        private static bool LooksAt(string text, float within)
        {
            if (VisualEffectType == null) return false;
            var vr = VrCamera.Instance;
            var view = vr != null && vr.Camera != null ? vr.Camera.transform : Camera.main != null ? Camera.main.transform : null;
            if (view == null) return false;
            foreach (var effect in UnityEngine.Object.FindObjectsOfType(VisualEffectType).OfType<Behaviour>())
            {
                if (VrUtil.Path(effect.transform).IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (Vector3.Angle(view.forward, effect.transform.position - view.position) <= within) return true;
            }
            return false;
        }

        private static void ShowHidden()
        {
            foreach (var renderer in Hidden)
                if (renderer != null) renderer.enabled = true;
            Hidden.Clear();
        }

        // head|left|right X Y Z [P Y R], left|right off, left|right BUTTON VALUE, left|right stick X Y
        private static void Device(string which, string[] args)
        {
            var device = ParseDevice(which);
            if (args.Length == 0) throw new FormatException("missing values");
            var first = args[0].ToLowerInvariant();
            if (first == "off")
            {
                VrTestXr.SetPose(device, null);
                VrTestXr.ReleaseHold(device, 0f);
                return;
            }
            if (device != VrTestXr.Device.Head && first == "hold")
            {
                var relative = ParsePose(args.Skip(1).ToArray(), null);
                VrTestXr.SetPose(device, null);
                VrTestXr.Hold(device, relative);
                Plugin.Log.LogInfo($"Test {name}: {which} grip held at {Format(relative.Position)} rot {Format(Signed(relative.Rotation.eulerAngles))} relative to the head");
                return;
            }
            if (device != VrTestXr.Device.Head && first == "release")
            {
                var seconds = Number(args[args.Length - 1]);
                var held = VrTestXr.ReleaseHold(device, seconds);
                Plugin.Log.LogInfo(held ? $"Test {name}: {which} hand back to the controller in {seconds:0.00} s" : $"Test {name}: {which} hand was not held");
                return;
            }
            if (device != VrTestXr.Device.Head && !IsNumber(first))
            {
                if (first == "stick")
                {
                    VrTestXr.SetInput(device, "input/thumbstick", Number(args[1]), Number(args[2]));
                    return;
                }
                VrTestXr.SetInput(device, Input(first), Number(args[1]));
                if (first == "trigger" || Buttons.ContainsKey(first) && Buttons[first].EndsWith("/click"))
                {
                    // The touch sensor goes with the press.
                    var touch = first == "trigger" ? "input/trigger/touch" : Buttons[first].Replace("/click", "/touch");
                    VrTestXr.SetInput(device, touch, Number(args[1]) > 0f ? 1f : 0f);
                }
                return;
            }
            VrTestXr.SetPose(device, ParsePose(args, VrTestXr.GetPose(device)));
        }

        private static readonly Dictionary<string, string> Buttons = new Dictionary<string, string>
        {
            { "trigger", "input/trigger/value" },
            { "grip", "input/squeeze/value" },
            { "a", "input/a/click" },
            { "b", "input/b/click" },
            { "x", "input/x/click" },
            { "y", "input/y/click" },
            { "menu", "input/menu/click" },
            { "stickclick", "input/thumbstick/click" },
        };

        private static string Input(string word)
        {
            var key = word.ToLowerInvariant();
            if (Buttons.TryGetValue(key, out var path)) return path;
            if (key.StartsWith("input/")) return key;
            throw new FormatException($"unknown button '{word}'");
        }

        private static VrTestXr.Device ParseDevice(string word)
        {
            switch (word.ToLowerInvariant())
            {
                case "head": return VrTestXr.Device.Head;
                case "left": return VrTestXr.Device.Left;
                case "right": return VrTestXr.Device.Right;
                default: throw new FormatException($"'{word}' is not head, left or right");
            }
        }

        // X Y Z [P Y R]; without angles the rotation stays as it was.
        private static VrTestXr.Pose ParsePose(string[] args, VrTestXr.Pose? previous)
        {
            if (args.Length != 3 && args.Length != 6) throw new FormatException("a pose is X Y Z or X Y Z P Y R");
            var position = new Vector3(Number(args[0]), Number(args[1]), Number(args[2]));
            var rotation = args.Length == 6 ? Quaternion.Euler(Number(args[3]), Number(args[4]), Number(args[5]))
                : previous.HasValue ? previous.Value.Rotation : Quaternion.identity;
            return new VrTestXr.Pose(position, rotation);
        }

        // Where a glide starts: the script's pose, or else where the device is in the rig.
        private static VrTestXr.Pose Current(VrTestXr.Device device)
        {
            var pose = VrTestXr.GetPose(device);
            if (pose.HasValue) return pose.Value;
            return new VrTestXr.Pose(device == VrTestXr.Device.Head ? new Vector3(0f, 1.7f, 0f) : new Vector3(device == VrTestXr.Device.Left ? -0.2f : 0.2f, 1.3f, 0.3f), Quaternion.identity);
        }

        // A new game process, through Steam (started directly, the game quits again without Steam), once this one has had
        // time to quit (the game runs only once at a time).
        private static void Relaunch()
        {
            const string url = "steam://rungameid/1161580";
            var start = new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c timeout /t 20 /nobreak >nul & start \"\" \"{url}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
            };
            System.Diagnostics.Process.Start(start);
            Plugin.Log.LogInfo($"Test: the game starts again in 20 s ({url})");
        }

        private static void SetConfig(string key, string value)
        {
            var slash = key.IndexOf('/');
            if (slash < 0) throw new FormatException("config needs SECTION/KEY");
            var definition = new BepInEx.Configuration.ConfigDefinition(key.Substring(0, slash), key.Substring(slash + 1));
            if (!VrSettings.File.ContainsKey(definition)) throw new FormatException($"no setting {key}");
            VrSettings.File[definition].SetSerializedValue(value);
        }

        private static bool IsNumber(string word) => float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out _);

        private static float Number(string word)
        {
            if (!float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)) throw new FormatException($"'{word}' is not a number");
            return value;
        }

        // Angles between -180 and 180, as written in a script.
        public static Vector3 Signed(Vector3 euler) => new Vector3(Mathf.DeltaAngle(0f, euler.x), Mathf.DeltaAngle(0f, euler.y), Mathf.DeltaAngle(0f, euler.z));

        // poses on: a CSV line every Nth frame, from the runtime's own poses (what Raik's headset and controllers did).
        private static StreamWriter poses;
        private static int posesEvery, posesFrame;
        private static readonly bool[] TriggerDown = new bool[3];
        private static readonly string[] PoseNames = { "head", "left_grip", "right_grip", "left_aim", "right_aim" };

        private static void StartPoses(int every)
        {
            StopPoses();
            var path = Path.Combine(results, "poses.csv");
            poses = new StreamWriter(path, false, new UTF8Encoding(false));
            posesEvery = every;
            posesFrame = 0;
            var header = new StringBuilder("script_s;unity_s;frame");
            foreach (var n in PoseNames) header.Append($";{n}_x;{n}_y;{n}_z;{n}_p;{n}_yaw;{n}_r");
            foreach (var n in new[] { "left", "right" }) header.Append($";{n}_rel_x;{n}_rel_y;{n}_rel_z;{n}_rel_p;{n}_rel_yaw;{n}_rel_r");
            header.Append(";left_trigger;left_grip;x;y;right_trigger;right_grip;a;b");
            poses.WriteLine(header.ToString());
            Plugin.Log.LogInfo($"Test {name}: poses every {(every == 1 ? "frame" : $"{every} frames")} to {path}");
        }

        private static void StopPoses()
        {
            if (poses == null) return;
            poses.Dispose();
            poses = null;
            Plugin.Log.LogInfo($"Test {name}: poses stopped");
        }

        private static void WritePoses(float now)
        {
            if (poses == null) return;
            // The trigger's moment every frame, the line every Nth.
            foreach (var hand in new[] { VrTestXr.Device.Left, VrTestXr.Device.Right })
            {
                var state = hand == VrTestXr.Device.Left ? VrInput.Left : VrInput.Right;
                var down = state.TriggerValue > 0.5f;
                if (down && !TriggerDown[(int)hand])
                {
                    var side = hand == VrTestXr.Device.Left ? "left" : "right";
                    var relative = RelativeGrip(hand);
                    Plugin.Log.LogInfo($"Test {name}: {side} trigger down at {now:0.00} s (game {Time.time:0.00} s, frame {Time.frameCount}), {side} grip rel. head: "
                        + (relative.HasValue ? $"{side} hold {Plain(relative.Value.Position, "0.0000")} {Plain(Signed(relative.Value.Rotation.eulerAngles), "0.0")}" : "not tracked"));
                }
                TriggerDown[(int)hand] = down;
            }
            if (posesFrame++ % posesEvery != 0) return;
            var line = new StringBuilder();
            line.Append(string.Format(CultureInfo.InvariantCulture, "{0:0.000};{1:0.000};{2}", now, Time.time, Time.frameCount));
            for (var i = 0; i < PoseNames.Length; i++) AppendPose(line, VrTestXr.GetReported(i));
            AppendPose(line, RelativeGrip(VrTestXr.Device.Left));
            AppendPose(line, RelativeGrip(VrTestXr.Device.Right));
            foreach (var state in new[] { VrInput.Left, VrInput.Right })
                line.Append(string.Format(CultureInfo.InvariantCulture, ";{0:0.000};{1:0.000};{2};{3}", state.TriggerValue, state.GripValue, state.Primary.Down ? 1 : 0, state.Secondary.Down ? 1 : 0));
            poses.WriteLine(line.ToString());
        }

        // A controller's grip from the runtime relative to the head from the runtime.
        private static VrTestXr.Pose? RelativeGrip(VrTestXr.Device hand)
        {
            var head = VrTestXr.GetReported(0);
            var grip = VrTestXr.GetReported((int)hand);
            if (!head.HasValue || !grip.HasValue) return null;
            return VrTestXr.Relative(head.Value, grip.Value);
        }

        private static void AppendPose(StringBuilder line, VrTestXr.Pose? pose)
        {
            if (!pose.HasValue)
            {
                line.Append(";;;;;;");
                return;
            }
            var p = pose.Value.Position;
            var e = Signed(pose.Value.Rotation.eulerAngles);
            line.Append(string.Format(CultureInfo.InvariantCulture, ";{0:0.0000};{1:0.0000};{2:0.0000};{3:0.00};{4:0.00};{5:0.00}", p.x, p.y, p.z, e.x, e.y, e.z));
        }

        private static string Plain(Vector3 v, string format) =>
            string.Join(" ", new[] { v.x, v.y, v.z }.Select(f => f.ToString(format, CultureInfo.InvariantCulture)));

        public static string Format(Vector3 v) => string.Format(CultureInfo.InvariantCulture, "({0:0.000} {1:0.000} {2:0.000})", v.x, v.y, v.z);

        // Every log line of a run, also from the game, into the run's log.txt; and the line waitlog waits for.
        private class Listener : ILogListener
        {
            private readonly StreamWriter writer;
            public volatile string WaitFor;

            public Listener(string path)
            {
                writer = new StreamWriter(path, false, Encoding.UTF8) { AutoFlush = true };
            }

            public void LogEvent(object sender, LogEventArgs e)
            {
                var text = e.Data?.ToString() ?? "";
                var wait = WaitFor;
                if (wait != null && text.Contains(wait) && !text.StartsWith($"Test {name} line"))
                {
                    logSeen = true;
                    WaitFor = null;
                }
                try
                {
                    lock (writer) writer.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{e.Level,-7}:{e.Source.SourceName}] {text}");
                }
                catch (ObjectDisposedException) { }
            }

            public void Dispose()
            {
                lock (writer) writer.Dispose();
            }
        }
    }
}
