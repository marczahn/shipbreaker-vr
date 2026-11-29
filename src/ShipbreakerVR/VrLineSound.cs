using BepInEx.Configuration;
using UnityEngine;

namespace ShipbreakerVR
{
    // Experiment (Raik, 2026-11-28: "a slight dragging sound, as long as the line runs; the line is very smooth, one
    // hardly sees whether it runs through"): while a tool's line runs through a hand that holds it (VrToolLine.Through,
    // drawn in by the other hand or pulled out), one of the game's own looping sounds plays at that hand, louder the
    // faster the line runs, and the hand's controller hums a little. It fades out shortly after the line stops.
    // The sound is one of the game's Wwise events, posted by name: 'sfx_mech_grapple_retract' (the grapple reeling in,
    // a loop) by default; Experimente/LeineTon takes any other event's name (for example 'fol_suit_shake_medium_LP',
    // the suit's rustle), empty for none.
    internal static class VrLineSound
    {
        static VrLineSound() => VrSession.OnUnload("line sound", Release);

        // The line counts as running from Least on, and the sound is at its loudest from Full on (meters per second at
        // world scale 1); it plays on for Hold seconds after the line last ran and then fades out over FadeOut ms.
        private const float Least = 0.05f;
        private const float Full = 1.2f;
        private const float Quietest = 0.35f;
        private const float Hold = 0.15f;
        private const int FadeOut = 120;

        private static ConfigEntry<string> sound;
        private static ConfigEntry<float> loudness;
        private static bool bound;
        private static GameObject emitter;
        private static uint playing;
        private static float ranAt = -10f;
        private static int logs;

        private static void Bind()
        {
            if (bound || VrSettings.File == null) return;
            bound = true;
            sound = VrSettings.Bind("Experimente", "LeineTon", "sfx_mech_grapple_retract",
                "Experiment: the game's sound that plays while a tool's line runs through a hand (the name of one of the game's sound events, a looping one). Empty: none.");
            loudness = VrSettings.Bind("Experimente", "LeineTonLautstaerke", 0.6f,
                "Experiment: how loud the sound of a tool's line running through a hand is at its loudest, 1 as loud as the game plays it.");
        }

        // From VrLooseTools.Carry, each frame a line runs through a hand: where that hand is, how fast the line runs
        // (meters per second at world scale 1), and the hand's controller.
        public static void Run(Vector3 at, float speed, VrInput.Hand input)
        {
            if (speed < Least) return;
            Bind();
            ranAt = Time.unscaledTime;
            var share = Mathf.InverseLerp(Least, Full, speed);
            input?.Buzz(Mathf.Lerp(0.05f, 0.25f, share), 0.02f);
            var name = sound != null ? sound.Value : null;
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                if (emitter == null)
                {
                    emitter = new GameObject("ShipbreakerVR line sound") { hideFlags = HideFlags.HideAndDontSave };
                    emitter.AddComponent<AkGameObj>();
                }
                emitter.transform.position = at;
                var listener = VrRadioMusic.Listener();
                if (listener != null)
                    AkSoundEngine.SetGameObjectOutputBusVolume(emitter, listener, Mathf.Clamp(loudness != null ? loudness.Value : 0.6f, 0f, 4f) * Mathf.Lerp(Quietest, 1f, share));
                if (playing != 0) return;
                playing = AkSoundEngine.PostEvent(name, emitter);
                if (logs++ < 30)
                    Plugin.Log.LogInfo(playing != 0
                        ? $"Line sound: '{name}' starts, the line runs at {speed:0.00} m/s{(listener == null ? " (no listener found, as loud as the game's)" : "")}"
                        : $"Line sound: the game has no sound '{name}' to play");
            }
            catch (System.Exception e)
            {
                if (logs++ < 30) Plugin.Log.LogWarning($"Line sound: not played ({e.Message})");
            }
        }

        // Each frame (VrLooseTools.Place): the sound fades out once the line has stopped.
        public static void Frame()
        {
            if (playing != 0 && Time.unscaledTime - ranAt > Hold) Stop(FadeOut);
        }

        public static void Stop(int fade = 0)
        {
            if (playing == 0) return;
            try { AkSoundEngine.StopPlayingID(playing, fade); }
            catch (System.Exception e)
            {
                if (logs++ < 30) Plugin.Log.LogWarning($"Line sound: not stopped ({e.Message})");
            }
            playing = 0;
        }

        private static void Release()
        {
            Stop();
            if (emitter != null) Object.Destroy(emitter);
            emitter = null;
        }
    }
}
