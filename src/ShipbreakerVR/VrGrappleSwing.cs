using BBI.Unity.Game;
using UnityEngine;

namespace ShipbreakerVR
{
    // "Grappler-Funktion: Erweitert" (Raik, 2026-12-04; first called Spider-Man, renamed by him the same night): the grapple's beam on something the player cannot move (the
    // game's mass ratio 1: heavier than the grapple's limit, or fixed) is a spring.
    //   - Fixed there, the beam has the length it had when it took hold or when the reel was let go. Closer than
    //     that it hangs loose; farther, it pulls the player back, the harder the farther (Spring), almost without loss
    //     (Damping). Flying away from where it holds, one is braked, stops and is snapped back; letting go at the
    //     turning point leaves one standing still.
    //   - Flying past what it holds, the pull turns the way into a swing around it.
    //   - Reeling is the game's, unchanged; when the reel is let go the beam is as long as the ends are apart.
    // The game's own pull on a stretched beam (LaserRope.GetPositionForceInfo: a soft spring over 5 m of stretch) is
    // kept out by holding the game's rope length at how far apart the ends are; the length the spring works with is
    // kept here. What the beam holds gets the same force the other way, should it be able to move at all.
    // In the game's other two cases (a light part comes to the player, a middle one shares the pull) nothing changes.
    internal static class VrGrappleSwing
    {
        public enum Mode { Normal, Erweitert }

        static VrGrappleSwing() => VrSession.OnUnload("grapple swing", () => held = null);

        private static LaserRope held;
        private static float rest;
        private static bool taut;
        private static int logs;

        public static bool On => VrXr.IsRunning && VrSettings.GrappleMode != null && VrSettings.GrappleMode.Value == Mode.Erweitert;

        // From VrFrame, each physics step.
        public static void FixedUpdate()
        {
            var hook = On ? GameRefs.Grapple : null;
            var rope = hook != null ? VrToolInput.RopeOf(hook) : null;
            if (rope == null || !rope.IsInitialized || rope.IsTraveling)
            {
                held = null;
                return;
            }
            var player = rope.StartAnchorData.Anchor;
            var body = rope.EndAnchorData.Anchor;
            if (player == null || body == null || player.isKinematic || hook.GrappledMassRatio < 1f)
            {
                held = null;
                return;
            }
            var from = rope.StartAnchorData.WorldAttachPoint;
            var to = rope.EndAnchorData.WorldAttachPoint;
            var along = to - from;
            var apart = along.magnitude;
            if (held != rope)
            {
                held = rope;
                rest = apart;
                taut = false;
                if (logs++ < 40) Plugin.Log.LogInfo($"Grapple swing: the beam holds '{body.name}' ({(body.isKinematic ? "fixed" : $"{body.mass:0} kg")}), {apart:0.0} m long");
            }
            if (hook.IsRetracting)
            {
                // The game's reel; the spring starts anew from where it leaves off.
                rest = apart;
                taut = false;
                return;
            }
            if (apart > VrToolInput.RopeLength(rope)) VrToolInput.RopeLength(rope) = apart;
            var stretch = apart - rest;
            if (stretch <= 0f || apart < 1e-3f)
            {
                taut = false;
                return;
            }
            var way = along / apart;
            var leaving = Vector3.Dot(body.GetPointVelocity(to) - player.velocity, way);
            var pull = GrappleSpring.Pull(stretch, leaving);
            if (pull <= 0f) return;
            player.AddForce(way * pull, ForceMode.Acceleration);
            if (!body.isKinematic) body.AddForceAtPosition(-way * (pull * player.mass), to, ForceMode.Force);
            if (!taut && logs++ < 40)
                Plugin.Log.LogInfo($"Grapple swing: the beam comes taut at {rest:0.0} m, the ends moving apart at {leaving:0.0} m/s (player at {player.velocity.magnitude:0.0} m/s)");
            taut = true;
        }
    }

    // The arithmetic of VrGrappleSwing, without the engine (tested).
    internal static class GrappleSpring
    {
        // Per metre of stretch, in m/s²: flying away at 15 m/s one is stopped within 7.5 m, a swing back and forth
        // takes about three seconds.
        public const float Spring = 4f;
        // Per m/s the ends move apart or together, in m/s²: a little loss, so a swing dies down over some turns.
        public const float Damping = 0.3f;
        // In m/s²: about four g at most, however far the beam is stretched.
        public const float Most = 40f;

        // How hard the stretched beam pulls the player towards its end, in m/s². leaving: how fast the ends move apart
        // (negative: together). A beam never pushes.
        public static float Pull(float stretch, float leaving)
        {
            if (stretch <= 0f) return 0f;
            var pull = Spring * stretch + Damping * leaving;
            return pull < 0f ? 0f : pull > Most ? Most : pull;
        }

        // How far a beam stretches until it has stopped one who flies straight away at that speed (without loss).
        public static float StopsWithin(float speed) => speed <= 0f ? 0f : speed / (float)System.Math.Sqrt(Spring);
    }
}
