using System.Collections.Generic;
using System.Linq;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release (Raik, 2026-11-08): where the frame rate drops in a ship.
    // Each second it sums the frames; a second slower than Slow is logged with where the head is and looks, Unity's draw
    // counters, how much of the frame the main thread worked (the rest is waiting on the GPU), and, at most every
    // LightsEvery seconds, the sun's shadow settings and the shadow casting lights in view. Every GoodEvery seconds a good
    // second too, to compare with.
    //
    // A slow second also starts a test, at most every TestEvery seconds: for Phase seconds each, the sun's shadows off, the
    // lamps' shadows off, both off, then all back; each phase's frame time and counters are logged against the slow
    // second, so we see what the shadows cost there. The shadows visibly go off for a few seconds meanwhile.
    internal static class VrSlowSpots
    {
        static VrSlowSpots() => VrSession.OnUnload("slow spots", Stop);

        private const float Slow = 0.0118f;
        private const float GoodEvery = 10f;
        private const float LightsEvery = 2f;
        // The test is done (Raik, 2026-11-11): with the sun's shadows off, sunlight fell through the hull onto the walls
        // inside, which looked like a fault. Left in, off.
        private const bool RunTests = false;
        private const float TestEvery = 30f;
        private const float Phase = 1.5f;
        private const float Settle = 0.4f;

        private static readonly string[] Names = { "Draw Calls Count", "SetPass Calls Count", "Shadow Casters Count", "Triangles Count" };
        private static ProfilerRecorder[] counters;
        private static readonly double[] Sums = new double[4];
        private static float start = -1f, frameSum, cpuSum, worst, lastGood, lastLights = -100f, lastTest = -100f;
        private static int frames, missed;

        // The test: 0 none, 1 sun off, 2 lamps off, 3 both off.
        private static readonly string[] PhaseNames = { "as is", "sun shadows off", "lamp shadows off", "all shadows off" };
        private static int phase;
        private static float phaseStart;
        private static float baseMs;
        private static double baseCasters, baseDraws;
        private static readonly Dictionary<Light, LightShadows> Switched = new Dictionary<Light, LightShadows>();
        private static readonly List<string> Results = new List<string>();

        public static void Update()
        {
            if (!VrXr.IsRunning)
            {
                if (phase != 0) EndTest("VR stopped");
                return;
            }
            if (counters == null)
            {
                counters = new ProfilerRecorder[Names.Length];
                for (var i = 0; i < Names.Length; i++) counters[i] = ProfilerRecorder.StartNew(ProfilerCategory.Render, Names[i]);
            }
            var now = Time.realtimeSinceStartup;
            if (phase != 0)
            {
                Test(now);
                return;
            }
            if (start < 0f) start = now;
            Sample();
            if (now - start < 1f) return;
            var average = frameSum / frames;
            var slow = average > Slow;
            if (slow || now - lastGood > GoodEvery)
            {
                if (!slow) lastGood = now;
                Log(slow, average, now);
            }
            if (RunTests && slow && now - lastTest > TestEvery && missed > frames / 4) StartTest(now, average);
            Reset(now);
        }

        private static void Sample()
        {
            var dt = Time.unscaledDeltaTime;
            frameSum += dt;
            cpuSum += VrPerformance.FrameLogic + VrPerformance.FrameRender;
            worst = Mathf.Max(worst, dt);
            if (dt > 0.0125f) missed++;
            for (var i = 0; i < Names.Length; i++) if (counters[i].Valid) Sums[i] += counters[i].LastValue;
            frames++;
        }

        private static void Reset(float now)
        {
            start = now;
            frameSum = cpuSum = worst = 0f;
            frames = missed = 0;
            System.Array.Clear(Sums, 0, Sums.Length);
        }

        private static void Log(bool slow, float average, float now)
        {
            var vr = VrCamera.Instance;
            var head = vr != null ? vr.GameCamera : null;
            if (head == null) return;
            var at = head.transform.position;
            var look = head.transform.forward;
            var text = $"Slow spots: {(slow ? "SLOW" : "good")} {average * 1000f:0.0} ms ({1f / average:0} fps), {missed}/{frames} over 12.5 ms, worst {worst * 1000f:0} ms, "
                + $"main thread busy {cpuSum / frames * 1000f:0.0} ms, head at ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}) looking ({look.x:0.00}, {look.y:0.00}, {look.z:0.00}); "
                + $"draw calls {Sums[0] / frames:0}, set pass {Sums[1] / frames:0}, shadow casters {Sums[2] / frames:0}, triangles {Sums[3] / frames / 1e6:0.00} M";
            if (slow && now - lastLights > LightsEvery)
            {
                lastLights = now;
                text += Sun() + Lights(vr.Camera != null ? vr.Camera : head, at);
            }
            Plugin.Log.LogInfo(text);
        }

        // The sun's shadow reach and cascades, from HDRP's volume settings.
        private static string Sun()
        {
            var stack = VolumeManager.instance != null ? VolumeManager.instance.stack : null;
            var shadows = stack != null ? stack.GetComponent<HDShadowSettings>() : null;
            return shadows == null ? "; sun shadow settings unknown"
                : $"; sun shadows out to {shadows.maxShadowDistance.value:0} m in {shadows.cascadeShadowSplitCount.value} cascade(s)";
        }

        // The lights on, those that cast shadows, and the shadow casting lamps whose light reaches what is in view.
        private static string Lights(Camera eye, Vector3 at)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(eye);
            var on = 0;
            var shadows = 0;
            var directional = 0;
            var inView = new List<(float Distance, string Line)>();
            foreach (var light in Object.FindObjectsOfType<Light>())
            {
                if (!light.isActiveAndEnabled || light.intensity <= 0f) continue;
                on++;
                if (light.shadows == LightShadows.None) continue;
                shadows++;
                if (light.type == LightType.Directional) { directional++; continue; }
                var bounds = new Bounds(light.transform.position, Vector3.one * (2f * light.range));
                if (!GeometryUtility.TestPlanesAABB(planes, bounds)) continue;
                var distance = Vector3.Distance(light.transform.position, at);
                var data = light.GetComponent<HDAdditionalLightData>();
                var extra = data != null ? $", shadows fade at {data.shadowFadeDistance:0} m, light at {data.fadeDistance:0} m, update {data.shadowUpdateMode}" : "";
                inView.Add((distance, $"{light.type} '{light.name}' {distance:0.0} m, range {light.range:0}{extra}"));
            }
            var near = inView.OrderBy(l => l.Distance).ToList();
            var within = new[] { 10f, 20f, 40f }.Select(d => $"{near.Count(l => l.Distance <= d)} within {d:0} m");
            return $"; lights on {on}, casting shadows {shadows} ({directional} sun), shadow lamps lighting the view {near.Count} ({string.Join(", ", within)}): "
                + string.Join("; ", near.Take(8).Select(l => l.Line));
        }

        private static void StartTest(float now, float average)
        {
            lastTest = now;
            baseMs = average * 1000f;
            baseCasters = Sums[2] / frames;
            baseDraws = Sums[0] / frames;
            Results.Clear();
            Plugin.Log.LogInfo($"Slow spots: shadow test starts, the shadows go off for about {Phase * 3f:0} s");
            SetPhase(1, now);
        }

        private static void SetPhase(int next, float now)
        {
            RestoreShadows();
            phase = next;
            phaseStart = now;
            Reset(now);
            if (next == 0) return;
            foreach (var light in Object.FindObjectsOfType<Light>())
            {
                if (!light.isActiveAndEnabled || light.shadows == LightShadows.None) continue;
                var sun = light.type == LightType.Directional;
                if ((next == 1 && !sun) || (next == 2 && sun)) continue;
                Switched[light] = light.shadows;
                light.shadows = LightShadows.None;
            }
        }

        private static void Test(float now)
        {
            if (now - phaseStart < Settle)
            {
                Reset(now);
                start = now;
                return;
            }
            Sample();
            if (now - phaseStart < Phase) return;
            var ms = frameSum / Mathf.Max(frames, 1) * 1000f;
            Results.Add($"{PhaseNames[phase]} ({Switched.Count} light(s)) {ms:0.0} ms ({ms - baseMs:+0.0;-0.0} ms), {missed}/{frames} over 12.5 ms, "
                + $"draw calls {Sums[0] / Mathf.Max(frames, 1):0}, shadow casters {Sums[2] / Mathf.Max(frames, 1):0}");
            if (phase < 3) SetPhase(phase + 1, now);
            else EndTest("done");
        }

        private static void EndTest(string why)
        {
            RestoreShadows();
            phase = 0;
            start = -1f;
            Reset(Time.realtimeSinceStartup);
            Plugin.Log.LogInfo($"Slow spots: shadow test {why}: as is {baseMs:0.0} ms, draw calls {baseDraws:0}, shadow casters {baseCasters:0}; " + string.Join("; ", Results));
        }

        private static void RestoreShadows()
        {
            foreach (var pair in Switched)
                if (pair.Key != null) pair.Key.shadows = pair.Value;
            Switched.Clear();
        }

        private static void Stop()
        {
            RestoreShadows();
            phase = 0;
            if (counters == null) return;
            foreach (var counter in counters) counter.Dispose();
            counters = null;
        }
    }
}
