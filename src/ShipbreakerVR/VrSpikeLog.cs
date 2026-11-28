using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using UnityEngine;

namespace ShipbreakerVR
{
    // Script build only, a measuring tool for the shoot (Raik 2026-11-28: short halts in the game, 0,36 s as the cutter
    // is first drawn, 0,1 s while the laser fires). A frame longer than SpikeMs is logged at once, with the steps of
    // Unity's player loop that took the most in that very frame (VrFrameProfile's markers), the mod's own steps in it
    // (VrFrame), and whether the garbage collector ran. The line lands in the log right after what the mod logged in
    // that frame, so the lines before it tell what happened. Rendering and shader compiling show as the
    // PostLateUpdate steps (FinishFrameRendering, ...), the game's scripts as Update.ScriptRunBehaviourUpdate and the
    // ECS groups, the mod's frame update as EarlyUpdate.
    internal static class VrSpikeLog
    {
        private const double SpikeMs = 50.0;
        private const int MaxLines = 200;
        private const int Shown = 6;

        private static readonly double TickMs = 1000.0 / Stopwatch.Frequency;
        private static readonly Dictionary<string, long> modSteps = new Dictionary<string, long>();
        private static long frameStart;
        private static int lines;
        private static int gc0, gc1, gc2;

        // From VrFrame.RunAll, every step.
        public static void ModStep(string name, long ticks)
        {
            modSteps.TryGetValue(name, out var before);
            modSteps[name] = before + ticks;
        }

        // From VrFrameProfile at the first marker of a frame, with the ticks of each loop step in the frame that ended.
        public static void FrameEnded(long now, string[] names, long[] steps)
        {
            var started = frameStart;
            frameStart = now;
            if (started == 0 || lines >= MaxLines)
            {
                Clear(steps);
                return;
            }
            var ms = (now - started) * TickMs;
            if (ms >= SpikeMs)
            {
                lines++;
                var text = new StringBuilder($"Spike: frame {Time.frameCount - 1} took {ms:0} ms (game time {Time.time:0.00} s); loop:");
                Top(text, names, steps);
                text.Append("; mod:");
                if (modSteps.Count == 0) text.Append(" -");
                else
                {
                    var mod = new List<KeyValuePair<string, long>>(modSteps);
                    mod.Sort((a, b) => b.Value.CompareTo(a.Value));
                    for (var i = 0; i < mod.Count && i < Shown; i++) text.Append($" {mod[i].Key} {mod[i].Value * TickMs:0.0}");
                }
                int n0 = System.GC.CollectionCount(0), n1 = System.GC.CollectionCount(1), n2 = System.GC.CollectionCount(2);
                text.Append($"; GC runs gen0 +{n0 - gc0}, gen1 +{n1 - gc1}, gen2 +{n2 - gc2}");
                Plugin.Log.LogInfo(text.ToString());
            }
            gc0 = System.GC.CollectionCount(0);
            gc1 = System.GC.CollectionCount(1);
            gc2 = System.GC.CollectionCount(2);
            Clear(steps);
        }

        private static void Top(StringBuilder text, string[] names, long[] steps)
        {
            var order = new List<int>();
            for (var i = 0; i < steps.Length && i < names.Length; i++) if (steps[i] * TickMs >= 1.0) order.Add(i);
            order.Sort((a, b) => steps[b].CompareTo(steps[a]));
            if (order.Count == 0) text.Append(" -");
            for (var n = 0; n < order.Count && n < Shown; n++) text.Append($" {names[order[n]]} {steps[order[n]] * TickMs:0.0}");
        }

        private static void Clear(long[] steps)
        {
            System.Array.Clear(steps, 0, steps.Length);
            modSteps.Clear();
        }
    }
}
