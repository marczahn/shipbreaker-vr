using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release.
    // Take: X (left) and A (right) held together for HoldSeconds, or Ctrl+F9, writes "OBS start", the next time "OBS stop"
    // to the log; the OBS reader (ShipbreakerVR-Trailer\Werkzeuge\obs-steuerung.ps1 watch -Repeat) starts and stops the
    // recording on those lines. Start: one long buzz on both hands; stop: two short ones. Not Y: it brakes in flight
    // (Raik, 2026-11-23: moving takes must not brake).
    // Flash: X (left) and B (right) held for HoldSeconds, or Ctrl+F10, a short buzz, and FlashDelay later the game's launch
    // sequence at the big station (Rail Gate, with its sound, see StartGate); every step goes to the log with its time,
    // so the press can be put early enough in a take. Without a Rail Gate only the picture: the event Step1 to the VFX
    // Graph effects FX_Gate and FX_Gate_Near (PRF_Village/FX_Village). The delay lets the head settle after the press.
    // The flash itself comes about 30 s after the start (the charging takes that long): the log says when, and the
    // controllers count down to it, two buzzes 10 s before, one each at 3, 2 and 1 s, a longer one at the flash. Holding
    // X and B again while a sequence runs cancels it (three quick buzzes, effects off) and starts it anew (Raik,
    // 2026-11-24: a second press was dropped without a sign). A press let go too early is logged.
    internal static class VrTrailerMark
    {
        private const float HoldSeconds = 0.6f;
        private const float FlashDelay = 1f;
        private const string FlashEffects = "FX_Gate";
        private const string FlashEvent = "Step1";

        private static readonly Combo Take = new Combo();
        private static readonly Combo Flash = new Combo();
        private static bool recording;
        private static bool showDuringTake => VrSettings.TrailerHudInTake != null && VrSettings.TrailerHudInTake.Value;
        private static readonly List<(float At, float Amplitude, float Seconds)> Buzzes = new List<(float, float, float)>();

        // While a take is recorded the game's HUD (with the flight globe) is not drawn (VrUi), as the test command hud off
        // did; Ctrl+F11 keeps it on in takes. The tool lines stay: they are in the room, not part of the HUD (Raik,
        // 2026-11-24). The aim lasers of cutter and grappler are drawn only in the counter's eye (VrTrailerCounter.Eye, the
        // left one OBS does not record), so Raik can still aim in a take (Raik, 2026-11-24); none with the counter off.
        public static bool HideHud => recording && !showDuringTake;
        public static bool HideLasers => recording && !showDuringTake;

        // Whether the aim lasers go into this eye (the multipass eye of VrUi.GetEye).
        public static bool LasersIn(int eye) => !HideLasers || eye == VrTrailerCounter.Eye;
        public static bool Recording => recording;

        // Dreh/Drehwerkzeuge: every shoot tool together; off, the game as in the release (a running take is stopped).
        public static bool ToolsOn => VrSettings.TrailerTools == null || VrSettings.TrailerTools.Value;
        private static bool toolsWereOn = true;
        public static float TakeStart { get; private set; }
        // When X+B was last held (unscaled time; -1 never), for the counter's cues that count from the flash's press.
        public static float FlashPressed { get; private set; } = -1f;
        private static float flashAt = -1f;

        // VisualEffect lives in UnityEngine.VFXModule, which the mod does not reference; reflection keeps it that way.
        private static readonly Type VisualEffectType = Type.GetType("UnityEngine.VFX.VisualEffect, UnityEngine.VFXModule");

        internal sealed class Combo
        {
            private float since = -1f;
            private bool waitForRelease;

            // How long the buttons were held when let go before HoldSeconds (0 if not), for the frame they were let go.
            public float LetGoEarly { get; private set; }

            // True once, when the buttons have been held together for HoldSeconds; again only after letting go.
            public bool Held(bool down)
            {
                LetGoEarly = 0f;
                if (!down)
                {
                    if (since >= 0f && !waitForRelease) LetGoEarly = Time.unscaledTime - since;
                    since = -1f;
                    waitForRelease = false;
                    return false;
                }
                if (waitForRelease) return false;
                if (since < 0f) since = Time.unscaledTime;
                if (Time.unscaledTime - since < HoldSeconds) return false;
                waitForRelease = true;
                return true;
            }
        }

        public static void Update()
        {
            if (ToolsOn != toolsWereOn)
            {
                toolsWereOn = ToolsOn;
                Plugin.Log.LogInfo($"Trailer tools: {(toolsWereOn ? "on" : "off")} (Dreh/Drehwerkzeuge)");
            }
            if (!ToolsOn)
            {
                if (recording) ToggleTake("Drehwerkzeuge off");
                if (flashAt >= 0f || gateNext >= 0) CancelGate("Drehwerkzeuge off", false);
                Buzzes.Clear();
                return;
            }
            WaitWhilePaused();
            for (var i = Buzzes.Count - 1; i >= 0; i--)
            {
                if (Time.unscaledTime < Buzzes[i].At) continue;
                Buzz(Buzzes[i].Amplitude, Buzzes[i].Seconds);
                Buzzes.RemoveAt(i);
            }
            if (flashAt >= 0f && Time.unscaledTime >= flashAt)
            {
                flashAt = -1f;
                FireFlash();
            }
            UpdateGate();

            var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.F9)) ToggleTake("Ctrl+F9");
            if (ctrl && Input.GetKeyDown(KeyCode.F10)) StartFlash("Ctrl+F10");
            if (ctrl && Input.GetKeyDown(KeyCode.F11))
            {
                if (VrSettings.TrailerHudInTake != null) VrSettings.TrailerHudInTake.Value = !showDuringTake;
                Plugin.Log.LogInfo($"Trailer mark: HUD and lasers in both eyes in takes {(showDuringTake ? "on" : "off")} (Ctrl+F11)");
            }
            if (ctrl && Input.GetKeyDown(KeyCode.F12)) VrTrailerCounter.SwitchEye();
            if (ctrl && Input.GetKeyDown(KeyCode.F7)) VrTrailerHorizon.Toggle();
            VrTrailerSkin.Update();
            VrTrailerRestart.Update();

            var vr = VrXr.IsRunning;
            var x = vr && VrInput.Left.Primary.Down;
            var a = vr && VrInput.Right.Primary.Down;
            var b = vr && VrInput.Right.Secondary.Down;
            if (Take.Held(x && a && !b)) ToggleTake("X+A");
            if (Flash.Held(x && b && !a)) StartFlash("X+B");
            if (Flash.LetGoEarly > 0.1f)
                Plugin.Log.LogInfo($"Trailer flash: X+B let go after {Flash.LetGoEarly:0.00} s, nothing started (hold {HoldSeconds:0.0} s)");
        }

        private static void ToggleTake(string by)
        {
            recording = !recording;
            if (recording)
            {
                TakeStart = Time.unscaledTime;
                VrTrailerCounter.TakeStarted();
            }
            Plugin.Log.LogInfo(recording
                ? $"Trailer mark: OBS start ({by}), HUD {(HideHud ? "hidden" : "shown")}, {(HideLasers ? (VrTrailerCounter.Eye < 0 ? "lasers hidden (counter off)" : $"lasers {VrTrailerCounter.EyeName} only") : "lasers in both eyes")}, counter {VrTrailerCounter.EyeName}"
                : $"Trailer mark: OBS stop ({by}) after {Time.unscaledTime - TakeStart:0.0} s");
            if (recording) Buzz(0.8f, 0.35f);
            else
            {
                Buzz(0.8f, 0.08f);
                BuzzAt(0.18f, 0.8f, 0.08f);
            }
        }

        private static void StartFlash(string by)
        {
            if (flashAt >= 0f || gateNext >= 0)
            {
                CancelGate(by);
                for (var i = 0; i < 3; i++) BuzzAt(i * 0.15f, 1f, 0.06f);
            }
            gatePressed = Time.unscaledTime;
            FlashPressed = gatePressed;
            flashAt = Time.unscaledTime + FlashDelay;
            Plugin.Log.LogInfo($"Trailer flash: {by}, {FlashEvent} in {FlashDelay:0.0} s");
            VrInput.Left.Buzz(0.5f, 0.05f);
            VrInput.Right.Buzz(0.5f, 0.05f);
        }

        // The game's own launch at the big station (Rail Gate): RailGateBehaviour plays m_SequenceSteps, each step's
        // m_EventTable entry at its SequenceStepDelay after the start (picture, sound, suit interference hang on those
        // Unity events). Played here by our own clock, without the steps' StepPats and without enabling the component
        // (it switches itself off in shifts without a planned visit), so no tracker or campaign state changes.
        private sealed class GateStep
        {
            public float Delay;
            public string Key;
            public string Listeners;
        }

        private static readonly List<GateStep> GateSteps = new List<GateStep>();
        private static TriggerableUnityEventTableAction gateTable;
        private static int gateNext = -1;
        private static float gateStart;
        private static float gatePressed;
        private static string gateCancelKey;
        // The step that shows the flash: the one that switches on the near effect (FX_Gate_Near), else the key's Step3.
        private static int flashStep = -1;
        // The animators the steps call (PRF_Village: the glow of the station's lights, its trigger Shoot plays a 53.7 s
        // clip that goes back to idle only after 75 % of it with the trigger Idle). Started anew before 40 s, the station
        // still played the old glow, the new Shoot waited and the glow did not come (Raik, 2026-11-24: only the first
        // time). So they are put back to idle before each start and at a cancel.
        private static readonly List<Animator> GateAnimators = new List<Animator>();
        private const string GateIdleState = "Anim_RailgateFX_Idle";
        // The game paused while the sequence runs (unscaled time; -1 not): its steps run on the game's clock and wait,
        // so the countdown, the delay before the start and the counter's cues wait with them.
        private static float pausedSince = -1f;

        private static void FireFlash()
        {
            if (StartGate()) return;
            FireVfxFlash();
            VrTrailerFlashLight.Plan("the effect alone", 0f);
        }

        private static bool StartGate()
        {
            var gate = Resources.FindObjectsOfTypeAll<RailGateBehaviour>().FirstOrDefault(g => g != null && g.gameObject.scene.IsValid());
            if (gate == null)
            {
                Plugin.Log.LogInfo("Trailer flash: no Rail Gate in this scene, only the effect (no sound)");
                return false;
            }
            gateTable = AccessTools.Field(typeof(RailGateBehaviour), "m_EventTable")?.GetValue(gate) as TriggerableUnityEventTableAction;
            var steps = AccessTools.Field(typeof(RailGateBehaviour), "m_SequenceSteps")?.GetValue(gate) as IList;
            var duration = AccessTools.Field(typeof(RailGateBehaviour), "mSequenceDuration")?.GetValue(gate);
            gateCancelKey = AccessTools.Field(typeof(RailGateBehaviour), "m_CancelFireEvent")?.GetValue(gate) as string;
            GateSteps.Clear();
            GateAnimators.Clear();
            if (steps != null)
                foreach (var step in steps)
                {
                    var type = step.GetType();
                    var key = AccessTools.Field(type, "SequenceStepEventKey")?.GetValue(step) as string;
                    GateSteps.Add(new GateStep
                    {
                        Delay = (float)(AccessTools.Field(type, "SequenceStepDelay")?.GetValue(step) ?? 0f),
                        Key = key,
                        Listeners = gateTable != null ? Listeners(key) : "",
                    });
                }
            flashStep = GateSteps.FindIndex(g => g.Listeners.Contains("FX_Gate_Near"));
            if (flashStep < 0) flashStep = GateSteps.FindIndex(g => g.Key != null && g.Key.EndsWith("Step3"));
            if (gateTable == null || GateSteps.Count == 0)
            {
                Plugin.Log.LogWarning($"Trailer flash: Rail Gate {VrUtil.Path(gate.transform)} without event table or steps");
                return false;
            }
            Plugin.Log.LogInfo($"Trailer flash: Rail Gate {VrUtil.Path(gate.transform)}, {GateSteps.Count} steps, mSequenceDuration {duration}, component {(gate.enabled ? "on" : "off")}");
            for (var i = 0; i < GateSteps.Count; i++)
                Plugin.Log.LogInfo($"Trailer flash:   step {i + 1}: SequenceStepDelay {GateSteps[i].Delay:0.00} s, SequenceStepEventKey '{GateSteps[i].Key}'{GateSteps[i].Listeners}{(i == flashStep ? " (the flash)" : "")}");
            Plugin.Log.LogInfo($"Trailer flash: cancel event '{gateCancelKey}'{(string.IsNullOrEmpty(gateCancelKey) ? "" : Listeners(gateCancelKey))}");
            if (flashStep >= 0)
            {
                var flashIn = GateSteps[flashStep].Delay;
                Plugin.Log.LogInfo($"Trailer flash: FLASH in {flashIn:0.0} s ({flashIn + Time.unscaledTime - gatePressed:0.0} s after the press), the sequence ends after {GateSteps[GateSteps.Count - 1].Delay:0.0} s");
                VrTrailerFlashLight.Plan("the Rail Gate", flashIn);
                // The countdown on both controllers: two buzzes 10 s before, one each at 3, 2 and 1 s, a long one at the flash.
                if (flashIn > 10.5f)
                {
                    BuzzAt(flashIn - 10f, 0.6f, 0.06f);
                    BuzzAt(flashIn - 9.8f, 0.6f, 0.06f);
                }
                for (var n = 3; n >= 1; n--)
                    if (flashIn > n + 0.2f) BuzzAt(flashIn - n, 0.6f, 0.06f);
                BuzzAt(flashIn, 1f, 0.3f);
            }
            ResetAnimators("before the start");
            gateStart = Time.time;
            gateNext = 0;
            UpdateGate();
            return true;
        }

        // The Unity event's persistent listeners for a key, to see which step has the picture and which the sound.
        private static string Listeners(string key)
        {
            try
            {
                var table = AccessTools.Field(typeof(TriggerableUnityEventTableAction), "m_UnityEventTable")?.GetValue(gateTable) as IList;
                if (table == null) return "";
                var names = new List<string>();
                foreach (var entry in table)
                {
                    var type = entry.GetType();
                    if (AccessTools.Field(type, "Key")?.GetValue(entry) as string != key) continue;
                    if (!(AccessTools.Field(type, "UnityEvent")?.GetValue(entry) is UnityEngine.Events.UnityEventBase unityEvent)) continue;
                    for (var i = 0; i < unityEvent.GetPersistentEventCount(); i++)
                    {
                        var target = unityEvent.GetPersistentTarget(i);
                        if (target is Animator animator && !GateAnimators.Contains(animator)) GateAnimators.Add(animator);
                        var argument = StringArgument(unityEvent, i);
                        names.Add($"{(target != null ? target.name : "?")}.{unityEvent.GetPersistentMethodName(i)}{(string.IsNullOrEmpty(argument) ? "" : "(\"" + argument + "\")")}");
                    }
                }
                return names.Count > 0 ? $" -> {string.Join(", ", names)}" : " -> no listeners";
            }
            catch (Exception e)
            {
                return $" -> ({e.GetType().Name})";
            }
        }

        private static void UpdateGate()
        {
            if (gateNext < 0) return;
            if (gateTable == null)
            {
                Plugin.Log.LogInfo("Trailer flash: the Rail Gate is gone (shift left), sequence stopped");
                gateNext = -1;
                return;
            }
            var elapsed = Time.time - gateStart;
            while (gateNext >= 0 && gateNext < GateSteps.Count && elapsed >= GateSteps[gateNext].Delay)
            {
                var step = GateSteps[gateNext];
                try { gateTable.TriggerUnityEvent(step.Key); }
                catch (Exception e) { Plugin.Log.LogWarning($"Trailer flash: step {gateNext + 1} '{step.Key}' failed: {e.Message}"); }
                Plugin.Log.LogInfo($"Trailer flash: step {gateNext + 1} '{step.Key}'{(gateNext == flashStep ? " = FLASH" : "")} at {elapsed:0.00} s after the start (planned {step.Delay:0.00} s), {Time.unscaledTime - gatePressed:0.00} s after the press");
                gateNext++;
            }
            if (gateNext >= GateSteps.Count)
            {
                Plugin.Log.LogInfo("Trailer flash: Rail Gate sequence done");
                gateNext = -1;
            }
        }

        // A running sequence stopped: the Rail Gate's own cancel event (as when the player dies during it) and its last step
        // (effects off), and the countdown dropped.
        private static void CancelGate(string by, bool restart = true)
        {
            var since = Time.unscaledTime - gatePressed;
            var step = gateNext;
            flashAt = -1f;
            VrTrailerFlashLight.Stop($"the flash cancelled ({by})");
            Buzzes.Clear();
            if (step >= 0 && gateTable != null)
                foreach (var key in new[] { gateCancelKey, GateSteps.Count > 0 ? GateSteps[GateSteps.Count - 1].Key : null })
                {
                    if (string.IsNullOrEmpty(key)) continue;
                    try { gateTable.TriggerUnityEvent(key); }
                    catch (Exception e) { Plugin.Log.LogWarning($"Trailer flash: '{key}' while cancelling failed: {e.Message}"); }
                }
            gateNext = -1;
            pausedSince = -1f;
            Plugin.Log.LogInfo($"Trailer flash: CANCELLED ({by}) {since:0.0} s after the last press{(step >= 0 ? $", {Time.time - gateStart:0.0} s of game time after the start, before step {step + 1} of {GateSteps.Count}" : ", before the start")}{(restart ? "; starting anew" : "")}");
            if (step >= 0) ResetAnimators("at the cancel");
        }

        // The steps' animators back to idle at once: triggers cleared, the idle state from its start, applied now.
        private static void ResetAnimators(string when)
        {
            foreach (var animator in GateAnimators)
            {
                if (animator == null) continue;
                try
                {
                    if (!animator.isActiveAndEnabled)
                    {
                        Plugin.Log.LogInfo($"Trailer flash: animator {animator.name} {when}: inactive, left alone");
                        continue;
                    }
                    var before = State(animator);
                    foreach (var parameter in animator.parameters)
                        if (parameter.type == AnimatorControllerParameterType.Trigger) animator.ResetTrigger(parameter.nameHash);
                    var idle = Animator.StringToHash(GateIdleState);
                    var how = "idle state";
                    if (animator.HasState(0, idle)) animator.Play(idle, 0, 0f);
                    else
                    {
                        animator.Rebind();
                        how = "rebound (no idle state)";
                    }
                    animator.Update(0f);
                    Plugin.Log.LogInfo($"Trailer flash: animator {animator.name} {when}: {before} -> {State(animator)} ({how})");
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Trailer flash: animator {animator.name} {when} not reset: {e.Message}"); }
            }
        }

        private static string State(Animator animator)
        {
            var info = animator.GetCurrentAnimatorStateInfo(0);
            var name = info.IsName(GateIdleState) ? GateIdleState
                : info.IsName(GateIdleState + " 0") ? GateIdleState + " 0 (the glow)" : $"state {info.shortNameHash}";
            return $"{name} at {info.normalizedTime:0.00}{(animator.IsInTransition(0) ? ", in a transition" : "")}";
        }

        // A persistent call's string argument (SetTrigger("Shoot")), from the event's serialized calls.
        private static string StringArgument(UnityEngine.Events.UnityEventBase unityEvent, int index)
        {
            try
            {
                var group = AccessTools.Field(typeof(UnityEngine.Events.UnityEventBase), "m_PersistentCalls")?.GetValue(unityEvent);
                var calls = group == null ? null : AccessTools.Field(group.GetType(), "m_Calls")?.GetValue(group) as IList;
                if (calls == null || index >= calls.Count) return null;
                var arguments = AccessTools.Field(calls[index].GetType(), "m_Arguments")?.GetValue(calls[index]);
                return arguments == null ? null : AccessTools.Field(arguments.GetType(), "m_StringArgument")?.GetValue(arguments) as string;
            }
            catch (Exception) { return null; }
        }

        // While the game is paused (menu) with a sequence pending or running: the steps wait on the game's clock, so the
        // countdown buzzes, the start and the counter's cues are moved on by the paused time too.
        private static void WaitWhilePaused()
        {
            var running = gateNext >= 0 || flashAt >= 0f;
            if (running && Time.timeScale <= 0f)
            {
                if (pausedSince < 0f)
                {
                    pausedSince = Time.unscaledTime;
                    Plugin.Log.LogInfo($"Trailer flash: game paused {Time.unscaledTime - gatePressed:0.0} s after the press, the sequence waits");
                }
                var dt = Time.unscaledDeltaTime;
                for (var i = 0; i < Buzzes.Count; i++) Buzzes[i] = (Buzzes[i].At + dt, Buzzes[i].Amplitude, Buzzes[i].Seconds);
                if (flashAt >= 0f) flashAt += dt;
                if (FlashPressed >= 0f) FlashPressed += dt;
                return;
            }
            if (pausedSince < 0f) return;
            Plugin.Log.LogInfo($"Trailer flash: game running again after {Time.unscaledTime - pausedSince:0.0} s of pause, the sequence goes on");
            pausedSince = -1f;
        }

        private static void BuzzAt(float delay, float amplitude, float seconds) => Buzzes.Add((Time.unscaledTime + delay, amplitude, seconds));

        private static void FireVfxFlash()
        {
            if (VisualEffectType == null)
            {
                Plugin.Log.LogWarning("Trailer flash: no VisualEffect type in this game");
                return;
            }
            var send = VisualEffectType.GetMethod("SendEvent", new[] { typeof(string) });
            var count = 0;
            foreach (var effect in UnityEngine.Object.FindObjectsOfType(VisualEffectType).OfType<Behaviour>())
            {
                var path = VrUtil.Path(effect.transform);
                if (path.IndexOf(FlashEffects, StringComparison.OrdinalIgnoreCase) < 0) continue;
                send?.Invoke(effect, new object[] { FlashEvent });
                count++;
                Plugin.Log.LogInfo($"Trailer flash: {FlashEvent} sent to {path}");
            }
            Plugin.Log.LogInfo(count > 0 ? $"Trailer flash: {FlashEvent} on {count} effects" : $"Trailer flash: no effect with '{FlashEffects}' here (only in a shift)");
        }

        internal static void Buzz(float amplitude, float seconds)
        {
            VrInput.Left.Buzz(amplitude, seconds);
            VrInput.Right.Buzz(amplitude, seconds);
        }
    }
}
