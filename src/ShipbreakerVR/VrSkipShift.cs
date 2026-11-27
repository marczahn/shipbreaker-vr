using System.Collections.Generic;
using BBI.Unity.Game;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release (Raik, 2026-11-27): Y skips the line playing in a shift
    // too, in the yard and the missions, as VrSkipHabLine does in the station, to get through tests faster. Y with B
    // held stays the diagnostics'. Y is also the brake in the flight controls: a press while someone speaks brakes and
    // skips at once. The hint under the subtitles (VrSkipHint) shows in the shift too. Timelines waiting out the line run
    // fast to its end (VrSkipTimelines), as in the station.
    internal static class VrSkipShift
    {
        private static readonly List<LynxSpeechViewComponent> Views = new List<LynxSpeechViewComponent>();

        public static bool InShift => VrXr.IsRunning && GameSession.CurrentGameState == GameSession.GameState.Gameplay;

        public static void Update()
        {
            if (!InShift || !VrInput.Left.Valid || !VrInput.Left.Secondary.Pressed || VrInput.Right.Secondary.Down) return;
            LynxSpeechViewComponent speaking = null;
            foreach (var view in Object.FindObjectsOfType<LynxSpeechViewComponent>())
                if (view != null && view.SpeechObject != null && view.SpeechObject.CurrentlyPlayingPlaybackID.IsValid) { speaking = view; break; }
            if (speaking == null) return;
            Views.Clear();
            Views.Add(speaking);
            Main.EventSystem.Post(LynxSpeechCancelEvent.GetEvent(new List<LynxSpeechViewComponent>(Views), false, false));
            Views.Clear();
            VrSkip.Log($"Y ends the line of '{speaking.name}' in the shift (local test tool)");
            VrSkipTimelines.Hurry(null);
        }
    }
}
