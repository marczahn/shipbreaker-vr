using System;
using BBI.Unity.Game;
using UnityEngine;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: the shift anew from where this run started,
    // at the press of a button, without leaving it through the menus (Raik, 2026-11-25: in the career, leaving a shift
    // and going in again gives the last saved state; that, but in one go, to try a take again).
    // The game has this built in: its pause menu's Restart (a button the menus do not show) posts LevelResetEvent, and
    // GameSession then reloads the bay with the ship in memory (SceneLoader.TearDownAndReloadCurrentSceneAsync). That ship
    // spawns from its save file again, read anew (ShipPreview.SpawnEntitiesFromSaveDataAsync opens SourceFileName): in the
    // career the profile's .ship, which the game writes only going from the bay to the station, so the state this run
    // started from; a ship without save data (free play, a new job) is made anew from its seed, as fresh as at the start.
    // Nothing is saved on the way (SceneLoader.PreTearDown saves only towards the station or from it).
    // X+Y held (left hand, or Ctrl+F5) asks ("NEUSTART? A+B" in the counter's eye), A+B held (right hand, or Ctrl+F6)
    // within RestartConfirm seconds restarts. The body starts where a shift starts.
    // Not reset: in the career what the run already earned (money, salvage counters) stays in memory, as with the game's
    // Restart; the shift's clock likewise. Logged at each restart.
    internal static class VrTrailerRestart
    {
        private const float ConfirmSeconds = 6f;
        private static readonly Color Yellow = new Color(1f, 0.88f, 0.15f);
        private static readonly Color Red = new Color(1f, 0.25f, 0.2f);
        private static readonly Color Cyan = new Color(0.2f, 1f, 0.95f);

        private static readonly VrTrailerMark.Combo Ask = new VrTrailerMark.Combo();
        private static readonly VrTrailerMark.Combo Go = new VrTrailerMark.Combo();
        private static float armedUntil = -1f;
        private static int restarts;

        private static bool InHab => GameSession.CurrentGameState == GameSession.GameState.Hab
            || (GameSession.CurrentGameState == GameSession.GameState.Paused && GameSession.PrevGameState == GameSession.GameState.Hab);

        // From VrTrailerMark.Update while the shoot tools are on.
        public static void Update()
        {
            if (armedUntil >= 0f && Time.unscaledTime > armedUntil)
            {
                armedUntil = -1f;
                Plugin.Log.LogInfo("Trailer restart: not confirmed, nothing done");
            }
            var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            // The controllers only in play: in the pause menu their buttons work the menu.
            var vr = VrXr.IsRunning && GameSession.CurrentGameState == GameSession.GameState.Gameplay;
            var x = vr && VrInput.Left.Primary.Down;
            var y = vr && VrInput.Left.Secondary.Down;
            var a = vr && VrInput.Right.Primary.Down;
            var b = vr && VrInput.Right.Secondary.Down;
            if (Ask.Held(x && y && !a && !b)) Run(Arm, "X+Y");
            if (ctrl && Input.GetKeyDown(KeyCode.F5)) Run(Arm, "Ctrl+F5");
            if (Go.Held(a && b && !x && !y)) Run(Restart, "A+B");
            if (ctrl && Input.GetKeyDown(KeyCode.F6)) Run(Restart, "Ctrl+F6");
        }

        private static void Run(Action<string> action, string by)
        {
            try { action(by); }
            catch (Exception e)
            {
                armedUntil = -1f;
                Plugin.Log.LogWarning($"Trailer restart: {by} failed: {e}");
                Refuse("FEHLER, SIEHE LOG");
            }
        }

        // Why the shift cannot be restarted now, or null.
        private static string NotNow()
        {
            if (SceneLoader.Instance == null || SceneLoader.Instance.IsExecutingTearDownAndLoad) return "a scene is loading";
            if (GameSession.CurrentSessionType == GameSession.SessionType.None) return "not in a shift (main menu)";
            if (InHab) return "in the station, not in a shift";
            if (GameSession.CurrentGameState != GameSession.GameState.Gameplay && GameSession.CurrentGameState != GameSession.GameState.Paused)
                return $"not in play ({GameSession.CurrentGameState})";
            if (ModuleService.Instance?.CurrentShipPreview == null) return "no ship in the bay";
            return null;
        }

        // Where the ship comes from again.
        private static string Source(ShipPreview ship)
        {
            var data = ship.LoadedSpawnSaveData;
            return data.IsValid() ? $"its save file {data.SourceFileName} (the state this run started from)"
                : $"no save file, made anew from seed {ship.Seed} (as at the start)";
        }

        private static void Arm(string by)
        {
            var why = NotNow();
            if (why != null)
            {
                Plugin.Log.LogWarning($"Trailer restart: {by}, no restart now, {why}");
                Refuse("JETZT NICHT");
                return;
            }
            armedUntil = Time.unscaledTime + ConfirmSeconds;
            var ship = ModuleService.Instance.CurrentShipPreview;
            Plugin.Log.LogInfo($"Trailer restart: {by}, the shift anew on A+B or Ctrl+F6 within {ConfirmSeconds:0} s: ship '{ship.ShipName}' from {Source(ship)}");
            VrTrailerCounter.Notice("NEUSTART? A+B", Yellow, ConfirmSeconds);
            VrTrailerMark.Buzz(0.5f, 0.06f);
        }

        private static void Restart(string by)
        {
            if (armedUntil < 0f)
            {
                Plugin.Log.LogInfo($"Trailer restart: {by} without asking first (X+Y or Ctrl+F5), nothing done");
                Refuse("ERST X+Y");
                return;
            }
            armedUntil = -1f;
            var why = NotNow();
            if (why != null)
            {
                Plugin.Log.LogWarning($"Trailer restart: {by}, no restart now, {why}");
                Refuse("JETZT NICHT");
                return;
            }
            if (VrTrailerMark.Recording)
                Plugin.Log.LogInfo("Trailer restart: a take is being recorded, it goes on recording the loading");
            var ship = ModuleService.Instance.CurrentShipPreview;
            restarts++;
            Plugin.Log.LogInfo($"Trailer restart: RESTART {restarts} ({by}), {GameSession.CurrentSessionType} shift, ship '{ship.ShipName}' (seed {ship.Seed}) from {Source(ship)}; "
                + "not reset: in the career the money and counters this run earned, the shift's clock (as with the game's own Restart)");
            VrTrailerYardShip.Forget("the shift's restart");
            VrTrailerCounter.Notice("SCHICHT NEU", Cyan, 20f);
            VrTrailerMark.Buzz(0.8f, 0.25f);
            Main.EventSystem.Post(LevelResetEvent.GetEvent());
        }

        private static void Refuse(string notice)
        {
            VrTrailerCounter.Notice(notice, Red, 3f);
            VrTrailerMark.Buzz(1f, 0.6f);
        }
    }
}
