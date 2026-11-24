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
    internal static class VrTrailerMark
    {
        private const float HoldSeconds = 0.6f;
        private const float FlashDelay = 1f;
        private const string FlashEffects = "FX_Gate";
        private const string FlashEvent = "Step1";

        private static readonly Combo Take = new Combo();
        private static readonly Combo Flash = new Combo();
        private static bool recording;
        private static bool showDuringTake;
        private static float secondBuzzAt = -1f;

        // While a take is recorded the game's HUD (with the flight globe) and the aim laser are not drawn (VrUi), as the
        // test commands hud off and lasers off did; Ctrl+F11 keeps them on in takes. The tool lines stay: they are in the
        // room, not part of the HUD (Raik, 2026-11-24).
        public static bool HideHud => recording && !showDuringTake;
        public static bool HideLasers => recording && !showDuringTake;
        public static bool Recording => recording;
        public static float TakeStart { get; private set; }
        private static float flashAt = -1f;

        // VisualEffect lives in UnityEngine.VFXModule, which the mod does not reference; reflection keeps it that way.
        private static readonly Type VisualEffectType = Type.GetType("UnityEngine.VFX.VisualEffect, UnityEngine.VFXModule");

        private sealed class Combo
        {
            private float since = -1f;
            private bool waitForRelease;

            // True once, when the buttons have been held together for HoldSeconds; again only after letting go.
            public bool Held(bool down)
            {
                if (!down)
                {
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
            if (secondBuzzAt >= 0f && Time.unscaledTime >= secondBuzzAt)
            {
                secondBuzzAt = -1f;
                Buzz(0.8f, 0.08f);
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
                showDuringTake = !showDuringTake;
                Plugin.Log.LogInfo($"Trailer mark: HUD and lasers in takes {(showDuringTake ? "on" : "off")} (Ctrl+F11)");
            }
            if (ctrl && Input.GetKeyDown(KeyCode.F12)) VrTrailerCounter.SwitchEye();

            var vr = VrXr.IsRunning;
            var x = vr && VrInput.Left.Primary.Down;
            var a = vr && VrInput.Right.Primary.Down;
            var b = vr && VrInput.Right.Secondary.Down;
            if (Take.Held(x && a && !b)) ToggleTake("X+A");
            if (Flash.Held(x && b && !a)) StartFlash("X+B");
        }

        private static void ToggleTake(string by)
        {
            recording = !recording;
            if (recording) TakeStart = Time.unscaledTime;
            Plugin.Log.LogInfo(recording
                ? $"Trailer mark: OBS start ({by}), HUD and laser {(HideHud ? "hidden" : "shown")}, counter {VrTrailerCounter.EyeName}"
                : $"Trailer mark: OBS stop ({by}) after {Time.unscaledTime - TakeStart:0.0} s");
            if (recording) Buzz(0.8f, 0.35f);
            else
            {
                Buzz(0.8f, 0.08f);
                secondBuzzAt = Time.unscaledTime + 0.18f;
            }
        }

        private static void StartFlash(string by)
        {
            if (flashAt >= 0f || gateNext >= 0) return;
            gatePressed = Time.unscaledTime;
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
        }

        private static readonly List<GateStep> GateSteps = new List<GateStep>();
        private static TriggerableUnityEventTableAction gateTable;
        private static int gateNext = -1;
        private static float gateStart;
        private static float gatePressed;

        private static void FireFlash()
        {
            if (StartGate()) return;
            FireVfxFlash();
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
            GateSteps.Clear();
            if (steps != null)
                foreach (var step in steps)
                {
                    var type = step.GetType();
                    GateSteps.Add(new GateStep
                    {
                        Delay = (float)(AccessTools.Field(type, "SequenceStepDelay")?.GetValue(step) ?? 0f),
                        Key = AccessTools.Field(type, "SequenceStepEventKey")?.GetValue(step) as string,
                    });
                }
            if (gateTable == null || GateSteps.Count == 0)
            {
                Plugin.Log.LogWarning($"Trailer flash: Rail Gate {VrUtil.Path(gate.transform)} without event table or steps");
                return false;
            }
            Plugin.Log.LogInfo($"Trailer flash: Rail Gate {VrUtil.Path(gate.transform)}, {GateSteps.Count} steps, mSequenceDuration {duration}, component {(gate.enabled ? "on" : "off")}");
            for (var i = 0; i < GateSteps.Count; i++)
                Plugin.Log.LogInfo($"Trailer flash:   step {i + 1}: SequenceStepDelay {GateSteps[i].Delay:0.00} s, SequenceStepEventKey '{GateSteps[i].Key}'{Listeners(GateSteps[i].Key)}");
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
                        names.Add($"{(target != null ? target.name : "?")}.{unityEvent.GetPersistentMethodName(i)}");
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
                Plugin.Log.LogInfo($"Trailer flash: step {gateNext + 1} '{step.Key}' at {elapsed:0.00} s after the start (planned {step.Delay:0.00} s), {Time.unscaledTime - gatePressed:0.00} s after the press");
                gateNext++;
            }
            if (gateNext >= GateSteps.Count)
            {
                Plugin.Log.LogInfo("Trailer flash: Rail Gate sequence done");
                gateNext = -1;
            }
        }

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

        private static void Buzz(float amplitude, float seconds)
        {
            VrInput.Left.Buzz(amplitude, seconds);
            VrInput.Right.Buzz(amplitude, seconds);
        }
    }
}
