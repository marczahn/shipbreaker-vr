using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;

namespace ShipbreakerVR
{
    // What the hands and the input mean for this frame, computed once and in a fixed order, at the end of Unity's
    // EarlyUpdate: after the runtime delivered the controllers' state, before the physics steps and before any of the
    // game's updates. The patched game code (tool input, aim, equipment checks, thrust, turning) and VrClimb in the
    // physics step only read the results. Before, each module worked its state out on the first read in a frame, so the
    // order depended on which game method happened to ask first, and a module could cache the state of another one
    // that changed later in the same frame (the aim still on the old hand for a frame after the other hand took the tool).
    //   1. VrInput      the controllers' buttons, triggers, grips and sticks
    //   2. VrToolInput  what the hands do (VrHand, brought up to date with the game first): drawing, holding and putting
    //                   away tools, the tool hand, the buttons' actions (and VrDualTools.Check); then the grapple's rope
    //                   length (ReelLength), also with VR off
    //   3. VrAim        the aim camera on the tool hand that step 2 settled
    //   4. VrDualTools  the second tool's aim camera
    //   5. VrControls   flying, braking and turning, which rest while the left hand holds a tool or holds on
    // The rest of the frame hangs on the VR camera's callbacks (VrCamera), which run the phases below, each step on its
    // own as here, so the whole order is in this file:
    //   Update        frame statistics, load trace, F8 (diagnostics only)
    //   FixedUpdate   VrClimb: holding on, each physics step; VrShaftPull: the machines' pull up to the shaft walls; the physics step count (frame statistics)
    //   LateUpdate    after the game's animation: VrToolModels puts stretched arms back to their length, VrTorso turns the model upright, VrBackpack puts the backpack on its chest, VrToolModels bends the arm for the demo charge, VrToolRecoil measures the tool's recoil, VrHands poses the
    //                 suit's hands, VrCrosshair hides the crosshair; then the rig itself (VrCamera)
    //   before render the rig is placed on the game camera (VrCamera.FollowGameCamera, also in LateUpdate); then VrClimb
    //                 measures the hands on it and VrToolModels puts the tool models into the hands at the latest pose
    internal static class VrFrame
    {
        static VrFrame() => VrSession.OnUnload("frame update", Uninstall);

        private static readonly (string Name, System.Action Step)[] Steps =
        {
            ("input", VrInput.Update),
            ("tool input", VrToolInput.Update),
            ("grapple reel", VrToolInput.ReelLength),
            ("loose tools", VrLooseTools.Track),
            ("cutter idle", VrCutterIdle.Update),
            ("tool support", VrToolSupport.Update),
            ("aim", VrAim.Update),
            ("second aim", VrDualTools.UpdateAim),
            ("flying", VrControls.Update),
            ("tool haptics", VrToolHaptics.Update),
        };

        private static readonly (string Name, System.Action Step)[] UpdateSteps =
        {
            ("frame statistics", VrPerformance.FrameStart),
            ("load trace", () => VrLoadTrace.EndFrame(VrCamera.Instance)),
            ("diagnostics", () => VrDiagnostics.Update(VrCamera.Instance)),
            // Raik's local test tools, only with Debug/Testwerkzeuge (VrSettings.LocalTools; off for the trailer shoot, so X
            // and B only start the flash).
            ("suit survey", () => { if (LocalTools) VrSuitSurvey.Update(); }),
            ("hand snapshot", () => { if (LocalTools) VrHandSnapshot.Update(); }),
            ("edge view", () => { if (LocalTools) VrEdgeView.Update(); }),
            ("pivot log", () => { if (LocalTools) VrPivotLog.Update(); }),
            ("interact survey", () => { if (LocalTools) VrInteractSurvey.Update(); }),
            ("no bounds", VrNoBounds.Update),
            ("debris survey", () => { if (LocalTools) VrDebrisSurvey.Update(); }),
            ("slow spots", () => { if (LocalTools) VrSlowSpots.Update(); }),
            ("skip shift", () => { if (LocalTools) VrSkipShift.Update(); }),
            ("campaign jump", () => { if (LocalTools) VrCampaignJump.Update(); }),
            ("local suit", VrSuitLocal.Update),
            ("debris range", VrDebrisRange.Update),
            ("lamp shadows", VrLampShadows.Update),
            ("shoulder stow", VrShoulderStow.Update),
            ("charges afloat", VrChargeByHand.Track),
            ("charge disarm", VrChargeDisarm.Track),
            ("charge count", VrChargeCount.Update),
            ("ai node", VrAiNode.Update),
            ("radio", VrRadio.Update),
            ("contract desk", VrContractDesk.Update),
            ("stow prompt", VrStowPrompt.Update),
            ("radio music", VrRadioMusic.Update),
            ("pickup layer", VrPickupLayer.Update),
            ("thumb skin", VrThumbSkin.Update),
            ("grapple holes", VrGrappleHoles.Update),
            ("skipped lines", VrSkipTimelines.Update),
            ("menu prompts", VrMenuPrompts.Update),
            ("intercom light", VrHabStations.SpeakerLight),
            ("vr options entry", VrOptionsMenu.Update),
            ("vr options tab", VrOptionsTab.Update),
            ("trailer mark", VrTrailerMark.Update),
            ("trailer grapple", VrTrailerGrapple.Update),
            ("trailer smoothing", VrTrailerSmooth.Update),
            ("trailer flyby", VrTrailerFlyby.Update),
            ("trailer flash light", VrTrailerFlashLight.Update),
            ("trailer head track", VrTrailerHeadTrack.Update),
            ("trailer spectator camera", VrSpectatorCamera.Update),
            ("trailer kiosk", VrTrailerKiosk.Update),
        };

        private static readonly (string Name, System.Action Step)[] FixedSteps =
        {
            ("hitbox", VrHitbox.FixedUpdate),
            ("climbing", VrClimb.FixedUpdate),
            ("loose tools", VrLooseTools.FixedUpdate),
            ("shaft pull", VrShaftPull.FixedUpdate),
            ("frame statistics", VrPerformance.FixedStep),
        };

        private static readonly (string Name, System.Action Step)[] LateSteps =
        {
            ("arm length", VrToolModels.Unstretch),
            ("own arm length", VrHands.KeepLength),
            ("torso", VrTorso.LateUpdate),
            ("backpack", VrBackpack.LateUpdate),
            ("demo charge arm", VrToolModels.PoseArm),
            ("buttons", VrButtons.LateUpdate),
            ("levers", VrLever.LateUpdate),
            ("tool recoil", VrToolRecoil.Update),
            ("nacelle switches", VrNacelle.LateUpdate),
            ("hands", VrHands.LateUpdate),
            ("arm push", VrArmPush.LateUpdate),
            ("crosshair", VrCrosshair.LateUpdate),
            ("local suit joints", VrSuitLocal.LateUpdate),
        };

        private static readonly (string Name, System.Action Step)[] PlacedSteps =
        {
            ("climbing", VrClimb.RigPlaced),
            ("pull off", VrPullOff.Update),
            ("device punch", VrDevicePunch.Update),
            ("helmet knock", VrHelmetKnock.Update),
            ("touch sound", VrTouchSound.Update),
            ("tool models", VrToolModels.Place),
            ("loose tools", VrLooseTools.Place),
            ("belt grapple", VrBeltGrapple.Update),
            ("detonator lights", VrDetonatorLights.Update),
            ("view jump trace", () => { if (LocalTools) VrViewJumpTrace.RigPlaced(); }),
        };

        private static bool LocalTools => VrSettings.LocalTools != null && VrSettings.LocalTools.Value;

        // From the VR camera's Update, FixedUpdate and LateUpdate, and from FollowGameCamera once the rig is placed.
        public static void Update() => RunAll(UpdateSteps);
        public static void Fixed() => RunAll(FixedSteps);
        public static void Late() => RunAll(LateSteps);
        public static void RigPlaced() => RunAll(PlacedSteps);

        private static int ranFrame = -1;
        private static int errors;
        private static float nextCheck;

        // Each step on its own, so one that fails leaves the others working.
        private static void Run()
        {
            if (ranFrame == Time.frameCount) return;
            ranFrame = Time.frameCount;
            Report();
            RunAll(Steps);
        }

        private static void RunAll((string Name, System.Action Step)[] steps)
        {
            var timed = Timed;
            foreach (var (name, step) in steps)
            {
                var start = System.Diagnostics.Stopwatch.GetTimestamp();
                try { step(); }
                catch (System.Exception e)
                {
                    if (errors++ < 10) Plugin.Log.LogError($"Frame update, {name}: {e}");
                }
                var took = System.Diagnostics.Stopwatch.GetTimestamp() - start;
                VrSpikeLog.ModStep(name, took);
                if (!timed) continue;
                spent.TryGetValue(name, out var before);
                spent[name] = before + took;
            }
        }

        // What the mod's own steps cost, with Debug/Diagnose or Anzeige/Leistungsanzeige on: every ReportEvery seconds the
        // steps that took the most, in milliseconds per frame, as "Mod steps" (Raik asked what the mod's features cost
        // against the game in VR without them). The steps run from Harmony patches inside the game's code are not in it.
        private const float ReportEvery = 10f;
        private static readonly System.Collections.Generic.Dictionary<string, long> spent = new System.Collections.Generic.Dictionary<string, long>();
        private static int timedFrames;
        private static float nextReport;

        private static bool Timed => (VrSettings.Diagnostics != null && VrSettings.Diagnostics.Value)
            || (VrSettings.PerformanceOverlay != null && VrSettings.PerformanceOverlay.Value);

        private static void Report()
        {
            if (!Timed)
            {
                spent.Clear();
                timedFrames = 0;
                return;
            }
            timedFrames++;
            if (Time.unscaledTime < nextReport) return;
            nextReport = Time.unscaledTime + ReportEvery;
            if (timedFrames > 1 && spent.Count > 0)
            {
                var perFrame = 1000.0 / System.Diagnostics.Stopwatch.Frequency / timedFrames;
                var total = 0L;
                foreach (var each in spent.Values) total += each;
                var top = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, long>>(spent);
                top.Sort((a, b) => b.Value.CompareTo(a.Value));
                var text = new System.Text.StringBuilder($"Mod steps: {total * perFrame:0.00} ms per frame over {timedFrames} frames;");
                for (var i = 0; i < top.Count && i < 10; i++) text.Append($" {top[i].Key} {top[i].Value * perFrame:0.000}");
                Plugin.Log.LogInfo(text.ToString());
            }
            spent.Clear();
            timedFrames = 0;
        }

        // From Plugin.Awake.
        public static void Install()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            if (!Insert(ref loop)) return;
            PlayerLoop.SetPlayerLoop(loop);
            Plugin.Log.LogInfo("Frame update installed at the end of EarlyUpdate");
        }

        // From Plugin.Update, every frame. Should something have rebuilt the player loop without us (the game's ECS
        // world sets up its own systems in it), the frame is run from here meanwhile, a frame late at worst for the
        // code that already ran, and the step is put back once a second.
        public static void Check()
        {
            if (ranFrame == Time.frameCount) return;
            Run();
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 1f;
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            if (!Insert(ref loop)) return;
            PlayerLoop.SetPlayerLoop(loop);
            Plugin.Log.LogWarning("Frame update was missing from the player loop, installed again");
        }

        // On unload (hot reload): the new instance installs its own.
        public static void Uninstall()
        {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            if (Remove(ref loop, false)) PlayerLoop.SetPlayerLoop(loop);
        }

        // Adds our step at the end of EarlyUpdate; false when nothing changed. Steps of an earlier instance (a hot
        // reload that did not unload cleanly) are removed first.
        private static bool Insert(ref PlayerLoopSystem loop)
        {
            var removed = Remove(ref loop, true);
            var systems = loop.subSystemList;
            if (systems == null) return removed;
            for (var i = 0; i < systems.Length; i++)
            {
                if (systems[i].type != typeof(UnityEngine.PlayerLoop.EarlyUpdate)) continue;
                var steps = new List<PlayerLoopSystem>(systems[i].subSystemList ?? new PlayerLoopSystem[0]);
                if (steps.Exists(s => s.type == typeof(VrFrame))) return removed;
                steps.Add(new PlayerLoopSystem { type = typeof(VrFrame), updateDelegate = Run });
                systems[i].subSystemList = steps.ToArray();
                return true;
            }
            Plugin.Log.LogError("Frame update: no EarlyUpdate in the player loop");
            return removed;
        }

        // Removes our step (only other instances' with othersOnly); true if one was removed.
        private static bool Remove(ref PlayerLoopSystem loop, bool othersOnly)
        {
            var systems = loop.subSystemList;
            if (systems == null) return false;
            var removed = false;
            for (var i = 0; i < systems.Length; i++)
            {
                var steps = systems[i].subSystemList;
                if (steps == null) continue;
                var kept = new List<PlayerLoopSystem>(steps.Length);
                foreach (var step in steps)
                {
                    var ours = step.type != null && step.type.FullName == typeof(VrFrame).FullName;
                    if (ours && (!othersOnly || step.type != typeof(VrFrame))) removed = true;
                    else kept.Add(step);
                }
                if (kept.Count != steps.Length) systems[i].subSystemList = kept.ToArray();
            }
            return removed;
        }
    }
}
