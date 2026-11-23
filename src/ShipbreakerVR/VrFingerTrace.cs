using UnityEngine;
using UnityEngine.XR;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release: what the controllers' touch sensors tell, written to
    // the log at every change (Raik, 2026-11-23: the empty hand's own fingers "do not work quite reliably yet"). Each
    // line has the time, the sensor that changed, all sensors of that controller (trigger, A/X, B/Y, stick, thumb
    // rest), what VrInput makes of them (index and thumb on or off) and the trigger's and the grip's travel, so a test
    // shows which sensor flickers, which never lets go and how long a finger was off before the hand showed it.
    internal static class VrFingerTrace
    {
        private const int MostLogs = 1500;

        private class Seen
        {
            public bool Known, Trigger, Primary, Secondary, Stick, Rest, IndexOn, ThumbOn;
        }

        private static readonly Seen[] Before = { new Seen(), new Seen() };
        private static int logs;

        // From VrFrame, in Update.
        public static void Update()
        {
            if (!VrXr.IsRunning || logs >= MostLogs) return;
            for (var h = 0; h < 2; h++)
            {
                var hand = h == 0 ? VrInput.Left : VrInput.Right;
                if (!hand.Valid) continue;
                var device = hand.Device;
                device.TryGetFeatureValue(VrInput.TriggerTouch, out var trigger);
                device.TryGetFeatureValue(VrInput.PrimaryTouch, out var primary);
                device.TryGetFeatureValue(VrInput.SecondaryTouch, out var secondary);
                device.TryGetFeatureValue(VrInput.StickTouch, out var stick);
                device.TryGetFeatureValue(VrInput.ThumbRestTouch, out var rest);
                var seen = Before[h];
                var what = "";
                if (!seen.Known) what = " first";
                if (seen.Trigger != trigger) what += $" trigger {Bit(seen.Trigger)}>{Bit(trigger)}";
                if (seen.Primary != primary) what += $" {(h == 0 ? "X" : "A")} {Bit(seen.Primary)}>{Bit(primary)}";
                if (seen.Secondary != secondary) what += $" {(h == 0 ? "Y" : "B")} {Bit(seen.Secondary)}>{Bit(secondary)}";
                if (seen.Stick != stick) what += $" stick {Bit(seen.Stick)}>{Bit(stick)}";
                if (seen.Rest != rest) what += $" rest {Bit(seen.Rest)}>{Bit(rest)}";
                if (seen.IndexOn != hand.IndexOn) what += $" INDEX {(hand.IndexOn ? "on" : "OFF")}";
                if (seen.ThumbOn != hand.ThumbOn) what += $" THUMB {(hand.ThumbOn ? "on" : "OFF")}";
                seen.Known = true;
                seen.Trigger = trigger;
                seen.Primary = primary;
                seen.Secondary = secondary;
                seen.Stick = stick;
                seen.Rest = rest;
                seen.IndexOn = hand.IndexOn;
                seen.ThumbOn = hand.ThumbOn;
                if (what.Length == 0) continue;
                logs++;
                Plugin.Log.LogInfo($"Finger trace: {Time.unscaledTime:0.00} {hand.Name}:{what} | trigger {Bit(trigger)} {(h == 0 ? "X" : "A")} {Bit(primary)} {(h == 0 ? "Y" : "B")} {Bit(secondary)} stick {Bit(stick)} rest {Bit(rest)}"
                    + $" | index {(hand.IndexOn ? "on" : "off")} thumb {(hand.ThumbOn ? "on" : "off")}{(hand.StickHangs ? " (stick hangs)" : "")}{(hand.RestHangs ? " (rest hangs)" : "")} | trigger {hand.TriggerValue:0.00} grip {hand.GripValue:0.00} stick {hand.Stick.magnitude:0.00}");
                if (logs == MostLogs) Plugin.Log.LogInfo("Finger trace: enough lines, no more this session");
            }
        }

        private static string Bit(bool on) => on ? "1" : "0";
    }
}
