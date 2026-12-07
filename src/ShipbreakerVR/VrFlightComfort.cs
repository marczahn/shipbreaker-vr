using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // Help for those who get lost or sick in free flight: straightening up, and a brake that needs no thought.
    internal static class VrFlightComfort
    {
        // What happens without thrust: the game's auto brake, or nothing (NoAutoBrakePatch). Einfach is only read to take
        // an older choice over: braking by oneself is the brake assist now (BrakeAssistPatch, Steuerung/Bremshilfe).
        public enum Thrust { Einfach, Standard, Realistisch }

        // Degrees per second of the turn back to upright. Slow enough to follow, fast enough to be over soon.
        private const float AlignSpeed = 90f;
        private const float AlignDone = 0.5f;

        private static bool aligning;

        // Steuerung/Stabilisierung (Raik, 2026-11-28, for those who lose their bearings quickly): never rolled, head up
        // and feet down. Nothing rolls the body: not the controllers (VrControls leaves roll out), not the game or
        // climbing (Level takes back what they rolled, each step). Since 2026-12-04 (Raik, after the headset test) the
        // stick's up and down tips the view up and down as a mouse does in a shooter, up to MaxPitch either way, and its
        // left and right still turns around the world's up only: looking 80 degrees down, the stick turns one on the
        // spot, still looking down, whatever is below. Climbing and the game may tip it up and down too; only the roll goes.
        public static bool Stabilized => VrSettings.Stabilized != null && VrSettings.Stabilized.Value;

        // Degrees the view may be tipped up or down, short of straight up or down, where left and right would lose
        // their meaning.
        public const float MaxPitch = 85f;

        // The stick's pitch for this frame (degrees about the body's level right axis, positive tips the view down, as
        // VrControls' pitch), cut so that the body's forward stays within MaxPitch of the horizon. current: degrees the
        // body's forward lies above the horizon.
        public static float PitchAllowed(float current, float pitch)
        {
            // Already beyond (tipped there by the game): the stick may bring it back, not further.
            if (current > MaxPitch) return Mathf.Max(pitch, 0f);
            if (current < -MaxPitch) return Mathf.Min(pitch, 0f);
            return current - Mathf.Clamp(current - pitch, -MaxPitch, MaxPitch);
        }

        // Where the body's forward points with its pitch kept within MaxPitch (a direction, world space).
        private static Vector3 LevelForward(Quaternion playspace)
        {
            var forward = playspace * Vector3.forward;
            var heading = Vector3.ProjectOnPlane(forward, Vector3.up);
            // Straight up or down: the heading is where the body's head points, away from (up) or towards (down) it.
            if (heading.sqrMagnitude < 1e-6f) heading = Vector3.ProjectOnPlane(playspace * Vector3.up, Vector3.up) * (forward.y > 0f ? -1f : 1f);
            if (heading.sqrMagnitude < 1e-6f) heading = Vector3.forward;
            heading.Normalize();
            var pitch = Mathf.Clamp(FlightGaze.Pitch(forward), -MaxPitch, MaxPitch) * Mathf.Deg2Rad;
            return heading * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
        }

        // Degrees per second back to level: a tip of a frame is gone in the same frame, and switched on while tipped
        // over one is upright within a second or two.
        private const float LevelSpeed = 180f;
        private static bool leveled;

        // The body's frame for keeping level: the playspace turned to where the body faces within it (only its heading
        // there). Raik (2026-12-07): turned away from the room's front in real life, the stick's up and down tipped the
        // view about the room's right axis and so rolled it; up and down, and level, go with the body. Not with the
        // head (tried first, the same evening): then turning or tipping the head made the view itself be leveled, and
        // the head must move freely. The body's heading is the upright model's (VrTorso: towards the hands, within
        // its dead zone of the head, or the real chest with body tracking); without it, the head's.
        public static Quaternion Facing(Quaternion playspace) => playspace * BodyYaw();

        private static Quaternion BodyYaw() => VrTorso.Upright
            ? Quaternion.AngleAxis(VrTorso.Heading, Vector3.up)
            : VrCamera.Yaw(VrCamera.Instance.HeadRotation);

        // From VrBody, each step: the playspace with its up brought back to the world's, keeping its heading. Not with
        // the suit shut down by the campaign, where nothing turns the body (VrSuitPower). Leveled is the body's frame
        // (Facing), so turning round in the room while tipped up or down does not roll the body either: the tip
        // follows the body round. The head moves freely within it.
        public static Quaternion Level(Quaternion playspace, float dt)
        {
            if (!Stabilized || VrSuitPower.Off)
            {
                leveled = false;
                return playspace;
            }
            var yaw = BodyYaw();
            var facing = playspace * yaw;
            // Upside down (the head's up below the horizon): first back over the shortest way, heading kept.
            var up = facing * Vector3.up;
            var target = up.y > 0f
                ? Quaternion.LookRotation(LevelForward(facing), Vector3.up)
                : Quaternion.FromToRotation(up, Vector3.up) * facing;
            var angle = Quaternion.Angle(facing, target);
            if (!leveled)
            {
                leveled = true;
                aligning = false;
                Plugin.Log.LogInfo($"Flight: stabilized, never rolled from now on, tipped up or down within {MaxPitch:0} degrees ({angle:0.0} degrees off)");
            }
            if (angle < 0.01f) return playspace;
            return Quaternion.RotateTowards(playspace, target * Quaternion.Inverse(yaw), LevelSpeed * dt);
        }

        // Holding the left stick in: upright to the world's up, keeping the heading.
        public static void StartAligning()
        {
            if (VrSuitPower.Off)
            {
                VrInput.Left.Buzz(0.2f, 0.15f);
                Plugin.Log.LogInfo("Flight: no straightening up, the suit is shut down");
                return;
            }
            aligning = true;
            VrInput.Left.Buzz(0.5f, 0.06f);
            Plugin.Log.LogInfo("Flight: straightening up");
        }

        // Straightening up under way ends where it is (the suit shut down, VrSuitPower).
        public static void StopAligning(string why)
        {
            if (!aligning) return;
            aligning = false;
            Plugin.Log.LogInfo($"Flight: straightening up stops, {why}");
        }

        // The last small turn, so the view itself ends level. Looking clearly up or down stays as it is.
        private static Quaternion GazeLevel(Quaternion playspace)
        {
            var gaze = playspace * VrCamera.Instance.HeadRotation * Vector3.forward;
            var pitch = FlightGaze.Pitch(gaze);
            Plugin.Log.LogInfo($"Flight: upright, body {Vector3.Angle(playspace * Vector3.up, Vector3.up):0.0}, gaze {pitch:0.0} degrees off");
            if (Mathf.Abs(pitch) > FlightGaze.Trim) return Quaternion.identity;
            return Quaternion.FromToRotation(gaze, Vector3.ProjectOnPlane(gaze, Vector3.up).normalized);
        }

        // The turn for this frame, in the world.
        public static Quaternion AlignStep(Quaternion playspace, float dt)
        {
            if (!aligning) return Quaternion.identity;
            var up = playspace * Vector3.up;
            var angle = Vector3.Angle(up, Vector3.up);
            if (angle < AlignDone)
            {
                aligning = false;
                return GazeLevel(playspace);
            }
            var rate = AlignSpeed;
            // Realistic: the suit's thrusters turn one upright, on its fuel (AlignFuelPatch); with the tank empty, not.
            if (VrSettings.ThrustMode.Value == Thrust.Realistisch)
            {
                if (AlignFuelPatch.Empty)
                {
                    aligning = false;
                    VrInput.Left.Buzz(0.2f, 0.15f);
                    Plugin.Log.LogInfo($"Flight: no fuel left to straighten up, {angle:0.0} degrees off");
                    return Quaternion.identity;
                }
                // No faster than the thrusters could turn the body, and never faster than without them (Raik,
                // 2026-12-05).
                rate = Mathf.Min(AlignSpeed, AlignFuelPatch.ThrusterTurn);
                AlignFuelPatch.Turned += Mathf.Min(angle, rate * dt) / rate;
            }
            return Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(up, Vector3.up), rate * dt);
        }
    }

    internal static class FlightGaze
    {
        // A head held a little off level at the end of straightening up left the view that far off the horizon.
        public const float Trim = 5f;

        // Degrees the gaze lies above the horizon, up being the world's.
        public static float Pitch(Vector3 gaze) => 90f - Vector3.Angle(gaze, Vector3.up);
    }

    internal static class SimpleThrust
    {
        // Of the game's own brake.
        public const float Share = 1f / 3f;

        // A speed after a step of braking: down to zero, not past it.
        public static float Slowed(float speed, float braking, float dt) => Mathf.Max(speed - braking * dt, 0f);
    }

    // The brake assist's rules, without the engine (tested).
    internal static class BrakeAssist
    {
        // After the hands let go (a push off, or the speed hand over hand gave), seconds of drifting before it brakes
        // (Raik, 2026-12-07: "2 to 2.5 seconds").
        public const float HandsFree = 2.25f;
        // Reeling in with the grapple, the fastest it lets you go, in m/s.
        public const float ReelMost = 15f;

        // Drifting freely: the hands let go after thrust or the reel last drove the body, and not long ago.
        public static bool Drifts(float letGoAt, float drivenAt, float now) => letGoAt > drivenAt && now - letGoAt < HandsFree;

        public static Vector3 Capped(Vector3 velocity, float most) =>
            velocity.sqrMagnitude > most * most ? velocity.normalized * most : velocity;
    }

    // Komfort/Bremshilfe (Raik, 2026-12-07; before, Schubmodus Einfach): without thrust the body brakes evenly to a stop
    // by itself, as hard as the jetpack thrusts against the way it goes (Y, the game's brake, stays the stronger one),
    // for the fuel thrusting that way takes. With the grapple's beam on too (what it holds comes along). While the
    // grapple reels in it does not brake, but lets the body go no faster than BrakeAssist.ReelMost; once the reel is let
    // go it brakes again, the beam still on or not. After the hands let go the body drifts for BrakeAssist.HandsFree
    // first, unless thrust or the reel drove it since. Never while a hand holds on, while braking (Y) or thrusting.
    [HarmonyPatch(typeof(ThrustController), "FixedUpdate")]
    internal static class BrakeAssistPatch
    {
        private const float Stopped = 0.01f;
        // When thrust or the grapple's reel last drove the body (Time.time).
        private static float drivenAt = -100f;
        // What it did last, for the log: 0 nothing, 1 braking, 2 drifting after the hands, 3 reeling.
        private static int doing;
        private static int logs;

        private static bool On => VrSettings.BrakeAssist != null && VrSettings.BrakeAssist.Value && VrControls.Flying;

        private static bool Reeling(GrapplingHook grapple) => grapple != null && grapple.IsRetracting;

        public static bool Brakes(Rigidbody body, GrabController grab, GrapplingHook grapple, float charge)
        {
            if (!On || body == null) return false;
            if (VrControls.Holding || Reeling(grapple))
            {
                drivenAt = Time.time;
                return false;
            }
            if (VrControls.IsBraking() || body.isKinematic || charge <= 0f || body.velocity.magnitude < Stopped) return false;
            if (grab != null && grab.IsGrabPreventingThrust) return false;
            if (VrHand.Left.State == HandState.Holding || VrHand.Right.State == HandState.Holding) return false;
            return !BrakeAssist.Drifts(VrClimb.LetGoAt, drivenAt, Time.time);
        }

        private static void Postfix(Rigidbody ___m_Rigidbody, GrabController ___m_GrabController, GrapplingHook ___m_GrapplingHook, IThrusterData ___mData, ref float ___mCharge)
        {
            var body = ___m_Rigidbody;
            if (!On || body == null || ___mData == null) return;
            if (Reeling(___m_GrapplingHook) && !body.isKinematic)
            {
                drivenAt = Time.time;
                var before = body.velocity.magnitude;
                body.velocity = BrakeAssist.Capped(body.velocity, BrakeAssist.ReelMost);
                Tell(3, before > BrakeAssist.ReelMost ? $"reeling in, held to {BrakeAssist.ReelMost:0} m/s from {before:0.0}" : "reeling in, not braking");
                return;
            }
            if (!Brakes(body, ___m_GrabController, ___m_GrapplingHook, ___mCharge))
            {
                Tell(BrakeAssist.Drifts(VrClimb.LetGoAt, drivenAt, Time.time) ? 2 : 0, $"drifting after the hands let go, braking from {BrakeAssist.HandsFree:0.##} s on");
                return;
            }
            var velocity = body.velocity;
            var speed = velocity.magnitude;
            var dt = Time.fixedDeltaTime;
            var against = body.transform.InverseTransformDirection(-velocity / speed);
            var force = ___mData.ThrustForceFree;
            var most = FlightThrusters.Against(against, force.PositiveX, force.NegativeX, force.PositiveY, force.NegativeY, force.PositiveZ, force.NegativeZ);
            if (most <= 0f) most = ___mData.BrakingForce * SimpleThrust.Share;
            body.velocity = velocity * (SimpleThrust.Slowed(speed, most, dt) / speed);
            var drain = ___mData.DrainPerSecond;
            ___mCharge = Mathf.Max(___mCharge - FlightThrusters.Drain(against, drain.PositiveX, drain.NegativeX, drain.PositiveY, drain.NegativeY, drain.PositiveZ, drain.NegativeZ) * dt, 0f);
            Tell(1, $"braking at {most:0.##} m/s² from {speed:0.0} m/s");
        }

        private static void Tell(int now, string what)
        {
            if (now == doing) return;
            doing = now;
            if (now == 0 || logs >= 60) return;
            logs++;
            Plugin.Log.LogInfo($"Brake assist: {what}");
        }
    }

    // Steuerung/Schubmodus Realistisch: the game's own brake stays off, so one keeps one's speed.
    [HarmonyPatch(typeof(PlayerMotion), "HandleAutoBrake")]
    internal static class NoAutoBrakePatch
    {
        private static bool Prefix() => !VrXr.IsRunning || VrSettings.ThrustMode.Value != VrFlightComfort.Thrust.Realistisch;
    }

    // Raik (2026-11-20): with Realistic, straightening up costs fuel as the maneuvering thrusters do: while it turns, as
    // much as thrusting sideways at full (the game's DrainPerSecond across), and the tank does not fill meanwhile. As the
    // game, nothing while docked, with its drain switched off, or in the career before the tutorial is done. Taken
    // through the game's own Charge, so the visor's gauge and its warnings follow.
    [HarmonyPatch(typeof(ThrustController), "Update")]
    internal static class AlignFuelPatch
    {
        // Seconds of turning at AlignSpeed since the game last took fuel; and whether the tank was empty then.
        public static float Turned;
        public static bool Empty;
        // Degrees per second the thrusters could turn the body upright with (FlightThrusters.TurnRate), from the
        // game's thrust; until that is known, as fast as ever.
        public static float ThrusterTurn = 90f;
        private static bool turnLogged;

        private static readonly AccessTools.FieldRef<ThrustController, IThrusterData> Data =
            AccessTools.FieldRefAccess<ThrustController, IThrusterData>("mData");
        private static readonly AccessTools.FieldRef<ThrustController, Transform> Steering =
            AccessTools.FieldRefAccess<ThrustController, Transform>("mSteeringOrientationTransform");
        private static readonly AccessTools.FieldRef<ThrustController, bool> NoDrain =
            AccessTools.FieldRefAccess<ThrustController, bool>("mIgnoreThrusterDrain");
        private static readonly System.Reflection.MethodInfo SetCharge = AccessTools.PropertySetter(typeof(ThrustController), "Charge");
        private static bool logged;

        private static void Prefix(ThrustController __instance, out float __state) => __state = __instance.Charge;

        private static void Postfix(ThrustController __instance, float __state)
        {
            Empty = __instance.Charge <= 0f;
            var sideways = Data(__instance).ThrustForceFree.PositiveX;
            ThrusterTurn = FlightThrusters.TurnRate(sideways);
            if (!turnLogged)
            {
                turnLogged = true;
                Plugin.Log.LogInfo($"Flight: the thrusters push sideways with {sideways:0.##} m/s², that turns the body upright at {ThrusterTurn:0} degrees a second at most (realistic thrust: the slower of that and 90)");
            }
            var turned = Turned;
            Turned = 0f;
            if (turned <= 0f || VrSettings.ThrustMode.Value != VrFlightComfort.Thrust.Realistisch) return;
            if (Steering(__instance) != null || NoDrain(__instance) || SetCharge == null) return;
            if (GameSession.CurrentSessionType == GameSession.SessionType.Career
                && (PlayerProfileService.Instance?.Profile == null || !PlayerProfileService.Instance.Profile.TutorialCompleted)) return;
            var drain = Data(__instance).DrainPerSecond.PositiveX * turned;
            var charge = Mathf.Max(Mathf.Min(__instance.Charge, __state) - drain, 0f);
            SetCharge.Invoke(__instance, new object[] { charge });
            Empty = charge <= 0f;
            if (logged) return;
            logged = true;
            Plugin.Log.LogInfo($"Flight: straightening up takes fuel as thrusting sideways does, {Data(__instance).DrainPerSecond.PositiveX:0.##} per second of turning at {__instance.Charge:0.#} of {__instance.MaxCharge:0.#}");
        }
    }

    // The game sees no thrust and no brake there and would fill the tank meanwhile, which would make braking pay.
    [HarmonyPatch(typeof(ThrustController), "Update")]
    internal static class BrakeAssistChargePatch
    {
        private static void Prefix(float ___mCharge, out float __state) => __state = ___mCharge;

        private static void Postfix(Rigidbody ___m_Rigidbody, GrabController ___m_GrabController, GrapplingHook ___m_GrapplingHook, ref float ___mCharge, float __state)
        {
            if (___mCharge > __state && BrakeAssistPatch.Brakes(___m_Rigidbody, ___m_GrabController, ___m_GrapplingHook, __state)) ___mCharge = __state;
        }
    }

    // Steuerung/Schubmodus Realistisch (Raik, 2026-12-05): the brake (Y, or the game's key) is the thrusters'. The game
    // brakes with a force of its own (IThrusterData.BrakingForce) and a drain of its own; here, against the way the
    // body goes, no harder than thrusting at full that way would (the game's thrust per axis, FlightThrusters.Against),
    // and for the fuel that thrusting would take. So braking takes clearly longer. Only in VR.
    [HarmonyPatch(typeof(ThrustController), "Update")]
    internal static class RealBrakePatch
    {
        private static readonly AccessTools.FieldRef<ThrustController, IThrusterData> Data =
            AccessTools.FieldRefAccess<ThrustController, IThrusterData>("mData");
        private static readonly AccessTools.FieldRef<ThrustController, Vector3> Thrust =
            AccessTools.FieldRefAccess<ThrustController, Vector3>("mVelocity");
        private static readonly AccessTools.FieldRef<ThrustController, bool> Braking =
            AccessTools.FieldRefAccess<ThrustController, bool>("mBraking");
        private static readonly System.Reflection.MethodInfo SetCharge = AccessTools.PropertySetter(typeof(ThrustController), "Charge");
        private static bool logged;

        private static void Prefix(ThrustController __instance, out float __state) => __state = __instance.Charge;

        private static void Postfix(ThrustController __instance, Rigidbody ___m_Rigidbody, float __state)
        {
            if (!VrXr.IsRunning || VrSettings.ThrustMode.Value != VrFlightComfort.Thrust.Realistisch || !Braking(__instance)) return;
            var body = ___m_Rigidbody;
            var data = Data(__instance);
            if (body == null || data == null) return;
            var speed = body.velocity.magnitude;
            if (speed < 1e-3f) return;
            var against = body.transform.InverseTransformDirection(-body.velocity / speed);
            var force = data.ThrustForceFree;
            var most = FlightThrusters.Against(against, force.PositiveX, force.NegativeX, force.PositiveY, force.NegativeY, force.PositiveZ, force.NegativeZ);
            var asked = Thrust(__instance);
            if (most > 0f && asked.magnitude > most) Thrust(__instance) = asked.normalized * most;
            // The fuel: what the game took for its brake this frame given back, what the thrusters take instead.
            var took = __state - __instance.Charge;
            if (took > 0f && SetCharge != null)
            {
                var drain = data.DrainPerSecond;
                var takes = FlightThrusters.Drain(against, drain.PositiveX, drain.NegativeX, drain.PositiveY, drain.NegativeY, drain.PositiveZ, drain.NegativeZ) * Time.deltaTime;
                SetCharge.Invoke(__instance, new object[] { Mathf.Max(__instance.Charge + took - takes, 0f) });
            }
            if (logged) return;
            logged = true;
            Plugin.Log.LogInfo($"Flight: the brake is the thrusters' (realistic thrust): {most:0.##} m/s² instead of the game's {data.BrakingForce:0.##}, fuel as thrusting that way instead of {data.BrakingDrainPerSecond:0.##} a second");
        }
    }

    // The arithmetic of the thrusters for realistic thrust, without the engine (tested).
    internal static class FlightThrusters
    {
        // The body the thrusters turn: its mass and its inertia about its middle (as VrClimb takes them), and how far
        // from the middle a thruster sits.
        private const float Mass = 100f;
        private const float Inertia = 12f;
        private const float Lever = 0.3f;

        // How hard the thrusters push along a direction (in the body's axes, unit length), each axis with its own
        // thrust one way and the other, as thrusting at full that way gives it: the length of the thrust.
        public static float Against(Vector3 way, float px, float nx, float py, float ny, float pz, float nz)
        {
            var x = way.x * (way.x > 0f ? px : nx);
            var y = way.y * (way.y > 0f ? py : ny);
            var z = way.z * (way.z > 0f ? pz : nz);
            return Mathf.Sqrt(x * x + y * y + z * z);
        }

        // The fuel that takes each second, as the game counts it for thrusting: each axis's share of its drain.
        public static float Drain(Vector3 way, float px, float nx, float py, float ny, float pz, float nz) =>
            Mathf.Abs(way.x) * (way.x > 0f ? px : nx) + Mathf.Abs(way.y) * (way.y > 0f ? py : ny) + Mathf.Abs(way.z) * (way.z > 0f ? pz : nz);

        // Degrees per second the thrusters turn the body through a quarter turn, speeding it up for the first half
        // and stopping it over the second, pushing sideways with that thrust (m/s²) at their place on the body.
        public static float TurnRate(float thrust)
        {
            if (thrust <= 0f) return 0f;
            var spin = Mass * thrust * Lever / Inertia;
            var quarter = Mathf.PI / 2f;
            return quarter / (2f * Mathf.Sqrt(quarter / spin)) * Mathf.Rad2Deg;
        }
    }
}