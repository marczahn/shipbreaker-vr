using UnityEngine;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: Raik marks the start and the end of a take.
    // X (left) and A (right) held together for HoldSeconds, or Ctrl+F9, writes "OBS start", the next time "OBS stop" to
    // the log; the OBS reader (ShipbreakerVR-Trailer\Werkzeuge\obs-steuerung.ps1 watch -Repeat) starts and stops the
    // recording on those lines. Start: one long buzz on both hands; stop: two short ones. Not Y: it brakes in flight
    // (Raik, 2026-11-23: moving takes must not brake).
    internal static class VrTrailerMark
    {
        private const float HoldSeconds = 0.6f;
        private static float bothSince = -1f;
        private static bool waitForRelease;
        private static bool recording;
        private static float secondBuzzAt = -1f;

        public static void Update()
        {
            if (secondBuzzAt >= 0f && Time.unscaledTime >= secondBuzzAt)
            {
                secondBuzzAt = -1f;
                Buzz(0.8f, 0.08f);
            }

            var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (ctrl && Input.GetKeyDown(KeyCode.F9))
            {
                Toggle("Ctrl+F9");
                return;
            }

            var both = VrXr.IsRunning && VrInput.Left.Primary.Down && VrInput.Right.Primary.Down;
            if (!both)
            {
                bothSince = -1f;
                waitForRelease = false;
                return;
            }
            if (waitForRelease) return;
            if (bothSince < 0f) bothSince = Time.unscaledTime;
            if (Time.unscaledTime - bothSince < HoldSeconds) return;
            waitForRelease = true;
            Toggle("X+A");
        }

        private static void Toggle(string by)
        {
            recording = !recording;
            Plugin.Log.LogInfo(recording ? $"Trailer mark: OBS start ({by})" : $"Trailer mark: OBS stop ({by})");
            if (recording) Buzz(0.8f, 0.35f);
            else
            {
                Buzz(0.8f, 0.08f);
                secondBuzzAt = Time.unscaledTime + 0.18f;
            }
        }

        private static void Buzz(float amplitude, float seconds)
        {
            VrInput.Left.Buzz(amplitude, seconds);
            VrInput.Right.Buzz(amplitude, seconds);
        }
    }
}
