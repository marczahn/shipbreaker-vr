using System.Diagnostics;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SpatialTracking;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: a strong smoothing of the head and of the
    // hands, each with its slider in the shoot tools' tab (Raik, 2026-11-25, after trying the actor: "a function that
    // smooths the head's movements more strongly … from none to a really strong smoothing that takes the tremor and
    // smaller movements down very much. The same slider for the hands. I can live with my movements being affected.").
    // Dreh/KopfGlaettung and Dreh/HandGlaettung, 0 (off) to 100, take effect at once.
    // The filter is the hands' light smoothing (VrToolSteady.Follow): within the tremor the pose follows slowly, the
    // slower the less it is behind, so tremor and small movements are taken out; beyond it the faster the further
    // behind, so a real turn still comes through. At 100 a head turning at 30°/s stays about 4° behind, a hand moved at
    // 1 m/s about 5 cm.
    // Head: the camera's pose is smoothed where TrackedPoseDriver sets it (SetLocalTransform, in Update and before
    // rendering), so the image in the headset and the one OBS records are the same, and the HUD, counter, horizon and
    // lasers stay with the smoothed camera. In the headset the world then floats a little behind a head movement:
    // uncomfortable at high values (the OBS mirror's own smoothing adds to it).
    // Hands: VrInput's Steady takes these values instead of Anzeige/HandGlaettung while the slider is above 0, so
    // the hands are never smoothed twice.
    internal static class VrTrailerSmooth
    {
        // At 100: the tremor (position, angle) and the lag of the head and of the hands.
        private const float HeadWithin = 0.01f, HeadAngle = 2.5f, HeadLag = 0.25f;
        private const float HandWithin = 0.015f, HandAngle = 6f, HandLag = 0.2f;
        private const float MinLag = 0.03f;
        private const float LogEvery = 10f;

        private static bool patched;
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static double headAt = -1;
        private static Vector3 headPosition;
        private static Quaternion headRotation = Quaternion.identity;
        // How far the smoothed head was behind the real one since the last log line.
        private static float sumAngle, maxAngle, sumDistance, maxDistance;
        private static int samples;
        private static float nextLog;
        private static float loggedHead = -1f, loggedHands = -1f;

        private static float Strength(BepInEx.Configuration.ConfigEntry<float> entry) =>
            VrTrailerMark.ToolsOn && VrXr.IsRunning && entry != null ? Mathf.Clamp01(entry.Value / 100f) : 0f;

        // The head's: none with the spectator camera, which smooths its own picture; the headset stays as it is.
        private static float HeadStrength => VrSpectatorCamera.Wanted ? 0f : Strength(VrSettings.TrailerHeadSmoothing);

        // The hands' tremor (position, angle) and lag, while the shoot's hand smoothing is on (VrInput.Steady).
        internal static bool Hands(out float within, out float angle, out float lag)
        {
            var k = Strength(VrSettings.TrailerHandSmoothing);
            within = HandWithin * k;
            angle = HandAngle * k;
            lag = Mathf.Lerp(MinLag, HandLag, k);
            return k > 0f;
        }

        // From VrFrame every frame: applies the head's patch and logs the strengths and the lag.
        public static void Update()
        {
            if (!patched)
            {
                patched = true;
                VrSession.PatchLater(typeof(HeadSmoothPatch));
            }
            var head = VrSettings.TrailerHeadSmoothing == null ? 0f : VrSettings.TrailerHeadSmoothing.Value;
            var hands = VrSettings.TrailerHandSmoothing == null ? 0f : VrSettings.TrailerHandSmoothing.Value;
            if (!VrTrailerMark.ToolsOn) head = hands = 0f;
            if (VrSpectatorCamera.Wanted) head = 0f;
            if (head != loggedHead || hands != loggedHands)
            {
                loggedHead = head;
                loggedHands = hands;
                Plugin.Log.LogInfo($"Trailer smoothing: head {head:0}, hands {hands:0} (Dreh/KopfGlaettung, Dreh/HandGlaettung; 0 off, 100 strongest)");
            }
            if (Time.unscaledTime < nextLog) return;
            nextLog = Time.unscaledTime + LogEvery;
            if (samples == 0) return;
            Plugin.Log.LogInfo($"Trailer smoothing: the head {sumAngle / samples:0.0}° (most {maxAngle:0.0}°) and {sumDistance / samples * 100f:0.0} cm (most {maxDistance * 100f:0.0} cm) behind the headset over {samples} poses");
            sumAngle = maxAngle = sumDistance = maxDistance = 0f;
            samples = 0;
        }

        // From HeadSmoothPatch: the head's pose as TrackedPoseDriver is about to set it, smoothed (in tracking space).
        internal static void Head(TrackedPoseDriver driver, ref Vector3 position, ref Quaternion rotation, PoseDataFlags flags)
        {
            var camera = VrCamera.Instance;
            var k = HeadStrength;
            if (k <= 0f || camera == null || driver.gameObject != camera.gameObject
                || (flags & (PoseDataFlags.Position | PoseDataFlags.Rotation)) != (PoseDataFlags.Position | PoseDataFlags.Rotation))
            {
                headAt = -1;
                return;
            }
            var now = Clock.Elapsed.TotalSeconds;
            var dt = (float)(now - headAt);
            // A new start: the first pose, or after a pause (loading, smoothing off).
            if (headAt < 0 || dt > 0.5f)
            {
                headAt = now;
                headPosition = position;
                headRotation = rotation;
                return;
            }
            headAt = now;
            var lag = Mathf.Lerp(MinLag, HeadLag, k);
            headPosition = Vector3.Lerp(headPosition, position, VrToolSteady.Follow((position - headPosition).magnitude, HeadWithin * k, lag, dt));
            headRotation = Quaternion.Slerp(headRotation, rotation, VrToolSteady.Follow(VrToolSteady.Angle(headRotation, rotation), HeadAngle * k, lag, dt));
            var angle = VrToolSteady.Angle(headRotation, rotation);
            var distance = (position - headPosition).magnitude;
            sumAngle += angle;
            sumDistance += distance;
            if (angle > maxAngle) maxAngle = angle;
            if (distance > maxDistance) maxDistance = distance;
            samples++;
            position = headPosition;
            rotation = headRotation;
        }
    }

    // Applied from VrTrailerSmooth.Update, not at the start (VrSession.PatchLater).
    [PatchLater]
    [HarmonyPatch(typeof(TrackedPoseDriver), "SetLocalTransform")]
    internal static class HeadSmoothPatch
    {
        private static void Prefix(TrackedPoseDriver __instance, ref Vector3 newPosition, ref Quaternion newRotation, PoseDataFlags poseFlags) =>
            VrTrailerSmooth.Head(__instance, ref newPosition, ref newRotation, poseFlags);
    }
}
