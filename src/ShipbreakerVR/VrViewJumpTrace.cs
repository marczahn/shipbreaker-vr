using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BBI;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace ShipbreakerVR
{
    // LOCAL TEST TOOL (never part of the mod): finds what shifts the view from one frame to the next (Raik, 2026-11-18:
    // in long sessions the view and the whole world are suddenly 5 to 10 degrees off, also standing still, perhaps
    // when objects load or unload). What the eyes see is rig rotation (the playspace) times the tracked head, so a
    // jump comes from one of three places, and each frame keeps them apart:
    //   - the headset's tracking: the head's pose in tracking space jumps. If both controllers make the same jump, the
    //     runtime moved its whole tracking space (Quest relocalizing, Virtual Desktop recentering);
    //   - the game: it turned the body by something else than VrBody's targets (VrBody then takes the playspace from
    //     the body), or its own look input turned it (mouse, gamepad, the cutter's look recoil);
    //   - the mod: the right stick, rolling with the hand, straightening up, twisting at two holds.
    // A line "View jump:" is logged for a turn or a move of the head that stands out against the frames before and
    // after it, and a line "View turn:" for each time the playspace turned by TurnWorth or more without the right
    // stick. The runtime's own tracking origin events are logged as they come.
    internal static class VrViewJumpTrace
    {
        static VrViewJumpTrace() => VrSession.OnUnload("view jump trace", Unload);

        // Degrees and meters within one frame that count as a jump, when the frames around it are far slower.
        private const float JumpTurn = 2f;
        private const float JumpPlayspace = 1f;
        private const float JumpMove = 0.04f;
        private const float StandsOut = 3f;
        private const float RateFloor = 20f;
        private const float SpeedFloor = 0.5f;
        // The playspace turning without the right stick: logged from this many degrees, once it rested this long.
        private const float TurnWorth = 3f;
        private const float TurnStill = 0.02f;
        private const float TurnRest = 0.25f;
        private const float StickDeadzone = 0.15f;
        private const int MostLines = 400;

        private struct Sample
        {
            public int Frame;
            public float Dt;
            public float TimeScale;
            public Quaternion Head;
            public Vector3 HeadAt;
            public Quaternion Playspace;
            public bool LeftTracked, RightTracked;
            public Vector3 LeftAt, RightAt;
            public bool HasRate;
            public float HeadRate;
            // From VrBody.MoveRotation in this frame.
            public bool BodyUpdated;
            public bool Resynced;
            public bool WasSynced;
            public float BodyOff;
            public float ResyncTurn;
            public float GameTurn;
            public float OtherTurn;
            public string InputType;
            public bool Recoil;
            public float Stick;
            public bool LeftTrigger;
            public bool LeftHolds, RightHolds;
            public bool Straightening;
        }

        // The last four frames, oldest first: the step from the second to the third is judged against the step before
        // it and the step after it, so a frame is judged one frame late.
        private static readonly Sample[] Kept = new Sample[4];
        private static Sample now;
        private static int kept;
        private static bool hasNow;
        private static int lines;
        private static bool announced;

        // What VrBody did this frame, gathered by the patches below.
        private static int bodyFrame = -1;
        private static bool bodyResynced, bodyWasSynced, bodyRecoil;
        private static float bodyOff, bodyResyncTurn, bodyGameTurn, bodyOtherTurn;
        private static string bodyInput = "-";
        private static Quaternion bodyExpected;
        private static bool straighteningBefore;

        private static readonly FieldInfo SyncedField = AccessTools.Field(typeof(VrBody), "synced");
        private static readonly FieldInfo RecentField = AccessTools.Field(typeof(VrBody), "recent");
        private static readonly FieldInfo OffsetField = AccessTools.Field(typeof(VrBody), "cameraOffset");
        private static readonly FieldInfo AligningField = AccessTools.Field(typeof(VrFlightComfort), "aligning");

        private static XRInputSubsystem watched;
        private static int originFrame = -1;
        private static readonly List<XRInputSubsystem> Inputs = new List<XRInputSubsystem>();

        // The playspace turning without the right stick.
        private static bool turning;
        private static Quaternion turnFrom;
        private static float turnStarted, turnStillSince;
        private static int turnFrames, turnFirstFrame;
        private static float turnResync, turnGame, turnOther, turnStick;
        private static bool turnTrigger, turnHolds, turnStraightening, turnRecoil;

        // From VrFrame, each time the rig is placed (LateUpdate and again before rendering): the frame's last state
        // counts, so a frame is judged when the next one starts.
        public static void RigPlaced()
        {
            var vr = VrCamera.Instance;
            if (vr == null || !VrXr.IsRunning || vr.FollowsHab || vr.WorldHidden || GameSession.CurrentGameState != GameSession.GameState.Gameplay)
            {
                Reset();
                return;
            }
            Watch();
            if (!announced)
            {
                announced = true;
                Plugin.Log.LogInfo($"View jump: tracing (local test tool). A jump is {JumpTurn:0.#}° or {JumpMove * 100f:0} cm within one frame, {StandsOut:0}x faster than the frames around it; "
                    + $"turns of the playspace without the right stick from {TurnWorth:0}°");
            }
            if (hasNow && now.Frame != Time.frameCount) Commit();
            Read(vr);
        }

        private static void Reset()
        {
            kept = 0;
            hasNow = false;
            turning = false;
        }

        private static void Read(VrCamera vr)
        {
            var head = vr.transform;
            now.Frame = Time.frameCount;
            now.Dt = Time.unscaledDeltaTime;
            now.TimeScale = Time.timeScale;
            now.Head = head.localRotation;
            now.HeadAt = head.localPosition;
            now.Playspace = head.parent.rotation;
            now.LeftTracked = Raw(VrInput.Left, out now.LeftAt);
            now.RightTracked = Raw(VrInput.Right, out now.RightAt);
            var device = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            var rate = Vector3.zero;
            now.HasRate = device.isValid && device.TryGetFeatureValue(CommonUsages.deviceAngularVelocity, out rate);
            now.HeadRate = now.HasRate ? rate.magnitude * Mathf.Rad2Deg : 0f;
            now.BodyUpdated = bodyFrame == Time.frameCount;
            now.Resynced = now.BodyUpdated && bodyResynced;
            now.WasSynced = bodyWasSynced;
            now.BodyOff = now.BodyUpdated ? bodyOff : 0f;
            now.ResyncTurn = now.BodyUpdated ? bodyResyncTurn : 0f;
            now.GameTurn = now.BodyUpdated ? bodyGameTurn : 0f;
            now.OtherTurn = now.BodyUpdated ? bodyOtherTurn : 0f;
            now.InputType = bodyInput;
            now.Recoil = now.BodyUpdated && bodyRecoil;
            now.Stick = VrInput.Right.Valid ? VrInput.Right.Stick.magnitude : 0f;
            now.LeftTrigger = VrInput.Left.Trigger.Down;
            now.LeftHolds = VrHand.Left.State == HandState.Holding;
            now.RightHolds = VrHand.Right.State == HandState.Holding;
            now.Straightening = straighteningBefore;
            hasNow = true;
        }

        // The controller's position in tracking space as the runtime gives it, without the mod's steadying.
        private static bool Raw(VrInput.Hand hand, out Vector3 at)
        {
            at = Vector3.zero;
            if (!hand.Get()) return false;
            if (hand.Device.TryGetFeatureValue(CommonUsages.isTracked, out var tracked) && !tracked) return false;
            return hand.Device.TryGetFeatureValue(CommonUsages.devicePosition, out at);
        }

        // The frame just over is complete: it becomes the newest of the kept ones.
        private static void Commit()
        {
            // Whether straightening up runs is read at the end of a frame: its turn is worked out at the start of the next.
            straighteningBefore = AligningField != null && (bool)AligningField.GetValue(null);
            // A gap (pause, menu, load) is no jump.
            if (kept > 0 && now.Frame != Kept[3].Frame + 1) kept = 0;
            for (var i = 0; i < 3; i++) Kept[i] = Kept[i + 1];
            Kept[3] = now;
            kept = Mathf.Min(kept + 1, 4);
            if (kept >= 2) Follow(Kept[2], Kept[3]);
            if (kept >= 4) Judge();
        }

        private static Quaternion View(Sample s) => s.Playspace * s.Head;

        private static float Rate(float amount, float dt) => amount / Mathf.Max(dt, 0.001f);

        private static bool Stands(float amount, float least, float dt, float before, float beforeDt, float after, float afterDt, float floor) =>
            amount >= least && Rate(amount, dt) > StandsOut * Mathf.Max(Rate(before, beforeDt), Rate(after, afterDt)) + floor;

        private static void Judge()
        {
            Sample a = Kept[0], b = Kept[1], c = Kept[2], d = Kept[3];
            var view = Quaternion.Angle(View(b), View(c));
            var head = Quaternion.Angle(b.Head, c.Head);
            var move = Vector3.Distance(b.HeadAt, c.HeadAt);
            var play = Quaternion.Angle(b.Playspace, c.Playspace);
            var viewBefore = Quaternion.Angle(View(a), View(b));
            var viewAfter = Quaternion.Angle(View(c), View(d));
            var jumped = Stands(view, JumpTurn, c.Dt, viewBefore, b.Dt, viewAfter, d.Dt, RateFloor)
                || Stands(head, JumpTurn, c.Dt, Quaternion.Angle(a.Head, b.Head), b.Dt, Quaternion.Angle(c.Head, d.Head), d.Dt, RateFloor)
                || Stands(move, JumpMove, c.Dt, Vector3.Distance(a.HeadAt, b.HeadAt), b.Dt, Vector3.Distance(c.HeadAt, d.HeadAt), d.Dt, SpeedFloor)
                || Stands(play, JumpPlayspace, c.Dt, Quaternion.Angle(a.Playspace, b.Playspace), b.Dt, Quaternion.Angle(c.Playspace, d.Playspace), d.Dt, RateFloor);
            if (jumped && lines++ < MostLines)
                Plugin.Log.LogInfo(Line(b, c, view, head, move, play, Rate(viewBefore, b.Dt), Rate(viewAfter, d.Dt)));
        }

        private static string Turned(Quaternion from, Quaternion to)
        {
            var e = (Quaternion.Inverse(from) * to).eulerAngles;
            return $"yaw {Signed(e.y, "right", "left")}, pitch {Signed(e.x, "down", "up")}, roll {Signed(e.z, "left", "right")}";
        }

        private static string Signed(float angle, string positive, string negative)
        {
            if (angle > 180f) angle -= 360f;
            return $"{Mathf.Abs(angle):0.0}° {(angle >= 0f ? positive : negative)}";
        }

        // The step from 'older' to 's'.
        private static string Line(Sample older, Sample s, float view, float head, float move, float play, float rateBefore, float rateAfter)
        {
            var b = new StringBuilder();
            b.Append($"View jump: frame {s.Frame} ({s.Dt * 1000f:0} ms): the view turned {view:0.0}° ({Turned(View(older), View(s))}); around it {rateBefore:0} and {rateAfter:0} °/s. ");
            b.Append($"Headset tracking {head:0.0}° ({Turned(older.Head, s.Head)}) and {move * 100f:0.0} cm");
            if (s.HasRate) b.Append($", itself reporting {s.HeadRate:0}°/s ({s.HeadRate * s.Dt:0.0}° in this frame)");
            b.Append(". ");
            var verdict = "";
            // The rigid move that takes the head from the frame before to this one, applied to the controllers: if the
            // whole tracking space moved, they land where they are now.
            if (older.LeftTracked && s.LeftTracked && older.RightTracked && s.RightTracked)
            {
                var turn = s.Head * Quaternion.Inverse(older.Head);
                var shift = s.HeadAt - turn * older.HeadAt;
                var leftAlong = Vector3.Distance(s.LeftAt, turn * older.LeftAt + shift);
                var rightAlong = Vector3.Distance(s.RightAt, turn * older.RightAt + shift);
                var leftStayed = Vector3.Distance(s.LeftAt, older.LeftAt);
                var rightStayed = Vector3.Distance(s.RightAt, older.RightAt);
                b.Append($"Controllers: had they made the head's jump, left would be {leftAlong * 100f:0.0} cm and right {rightAlong * 100f:0.0} cm off; they moved {leftStayed * 100f:0.0} and {rightStayed * 100f:0.0} cm. ");
                if (head >= JumpTurn || move >= JumpMove)
                    verdict = leftAlong < leftStayed * 0.5f && rightAlong < rightStayed * 0.5f
                        ? "the runtime moved its whole tracking space"
                        : "only the headset's pose jumped";
            }
            else b.Append("Controllers: not both tracked. ");
            b.Append($"Playspace {play:0.0}° ({Turned(View(older), s.Playspace * older.Head)}): ");
            if (!s.BodyUpdated) b.Append("the game did not turn the body this frame");
            else
            {
                b.Append($"taken from the body {s.ResyncTurn:0.0}° ({(s.Resynced ? (s.WasSynced ? $"the body was {s.BodyOff:0.0}° off what the mod set" : "asked for") : "no")}), ");
                b.Append($"game look input {s.GameTurn:0.0}° ({s.InputType}{(s.Recoil ? ", cut recoil" : "")}), the mod's turning {s.OtherTurn:0.0}°");
            }
            b.Append($". Right stick {s.Stick:0.00}, left trigger {(s.LeftTrigger ? "held" : "no")}, holding on {(s.LeftHolds ? "left" : "")}{(s.LeftHolds && s.RightHolds ? "+" : "")}{(s.RightHolds ? "right" : "")}{(!s.LeftHolds && !s.RightHolds ? "no" : "")}, ");
            b.Append($"straightening up {(s.Straightening ? "yes" : "no")}, time scale {s.TimeScale:0.00}");
            if (originFrame >= 0) b.Append($", last tracking origin event {s.Frame - originFrame} frames before");
            if (verdict == "" && s.BodyUpdated)
            {
                if (s.ResyncTurn >= JumpPlayspace) verdict = s.WasSynced ? "something in the game turned the body" : "the mod took the playspace from the body anew";
                else if (s.GameTurn >= JumpPlayspace) verdict = s.Recoil ? "the cutter's look recoil" : "the game's look input";
                else if (s.OtherTurn >= JumpPlayspace) verdict = "the mod's own turning";
            }
            b.Append(verdict != "" ? $". Likely: {verdict}." : ".");
            return b.ToString();
        }

        // The playspace's turns without the right stick, each as one line once it rests again.
        private static void Follow(Sample from, Sample to)
        {
            var step = Quaternion.Angle(from.Playspace, to.Playspace);
            if (step > TurnStill)
            {
                if (!turning)
                {
                    turning = true;
                    turnFrom = from.Playspace;
                    turnStarted = Time.unscaledTime;
                    turnFirstFrame = to.Frame;
                    turnFrames = 0;
                    turnResync = turnGame = turnOther = turnStick = 0f;
                    turnTrigger = turnHolds = turnStraightening = turnRecoil = false;
                }
                turnFrames++;
                turnResync += to.ResyncTurn;
                turnGame += to.GameTurn;
                turnOther += to.OtherTurn;
                turnStick = Mathf.Max(turnStick, to.Stick);
                turnTrigger |= to.LeftTrigger;
                turnHolds |= to.LeftHolds && to.RightHolds;
                turnStraightening |= to.Straightening;
                turnRecoil |= to.Recoil;
                turnStillSince = Time.unscaledTime;
                return;
            }
            if (!turning || Time.unscaledTime - turnStillSince < TurnRest) return;
            turning = false;
            var all = Quaternion.Angle(turnFrom, to.Playspace);
            if (all < TurnWorth || turnStick >= StickDeadzone || lines++ >= MostLines) return;
            Plugin.Log.LogInfo($"View turn: from frame {turnFirstFrame}, the playspace turned {all:0.0}° in {turnFrames} frame(s) over {turnStillSince - turnStarted:0.00} s without the right stick "
                + $"({Turned(turnFrom * to.Head, to.Playspace * to.Head)}): taken from the body {turnResync:0.0}°, game look input {turnGame:0.0}°{(turnRecoil ? " (cut recoil)" : "")} ({to.InputType}), "
                + $"the mod's turning {turnOther:0.0}° (left trigger {(turnTrigger ? "held" : "no")}, both hands holding on {(turnHolds ? "yes" : "no")}, straightening up {(turnStraightening ? "yes" : "no")})");
        }

        // The runtime's own word that its tracking space moved.
        private static void Watch()
        {
            if (watched != null && watched.running) return;
            Unwatch();
            SubsystemManager.GetSubsystems(Inputs);
            foreach (var input in Inputs)
            {
                if (!input.running) continue;
                watched = input;
                input.trackingOriginUpdated += OriginUpdated;
                input.boundaryChanged += BoundaryChanged;
                Plugin.Log.LogInfo($"View jump: watching the runtime's tracking origin (mode {input.GetTrackingOriginMode()})");
                return;
            }
        }

        private static void Unwatch()
        {
            if (watched == null) return;
            watched.trackingOriginUpdated -= OriginUpdated;
            watched.boundaryChanged -= BoundaryChanged;
            watched = null;
        }

        private static void OriginUpdated(XRInputSubsystem input)
        {
            originFrame = Time.frameCount;
            if (lines++ < MostLines) Plugin.Log.LogInfo($"View jump: frame {Time.frameCount}: the runtime says its tracking origin moved (mode {input.GetTrackingOriginMode()})");
        }

        private static void BoundaryChanged(XRInputSubsystem input)
        {
            originFrame = Time.frameCount;
            if (lines++ < MostLines) Plugin.Log.LogInfo($"View jump: frame {Time.frameCount}: the runtime says its boundary changed");
        }

        private static void Unload()
        {
            Unwatch();
            Reset();
        }

        // What VrBody is about to do with the game's turn of the body, from the same values it reads.
        internal static void BodyBefore(Rigidbody body, Quaternion gameTarget)
        {
            var vr = VrCamera.Instance;
            if (vr == null || !vr.BodyFollowsHead) return;
            var current = body.rotation;
            var head = vr.HeadRotation;
            var synced = SyncedField != null && (bool)SyncedField.GetValue(null);
            var off = 180f;
            if (RecentField?.GetValue(null) is Quaternion[] recent)
                foreach (var r in recent)
                    if (Mathf.Abs(Quaternion.Dot(r, r)) > 0.5f) off = Mathf.Min(off, Quaternion.Angle(r, current));
            var offset = OffsetField != null ? (Quaternion)OffsetField.GetValue(null) : Quaternion.identity;
            // VrBody's own test for "the body is where the mod put it".
            var resync = !synced || !IsRecent(current);
            var playspace = vr.Playspace;
            var taken = resync && synced ? current * offset * Quaternion.Inverse(head) : playspace;
            var mouse = Quaternion.Inverse(current) * gameTarget;
            var headAsBody = head * Quaternion.Inverse(offset);
            bodyFrame = Time.frameCount;
            bodyResynced = resync;
            bodyWasSynced = synced;
            bodyOff = off;
            bodyResyncTurn = Quaternion.Angle(playspace, taken);
            bodyGameTurn = Quaternion.Angle(Quaternion.identity, mouse);
            bodyExpected = taken * headAsBody * mouse * Quaternion.Inverse(headAsBody);
            bodyInput = LynxControls.Instance != null ? LynxControls.Instance.LastInputType.ToString() : "-";
            // A playspace taken anew (camera change, level start) is measured by VrBody itself; only its size counts here.
            if (resync && !synced) bodyExpected = Quaternion.identity;
        }

        private static bool IsRecent(Quaternion rotation)
        {
            if (!(RecentField?.GetValue(null) is Quaternion[] recent)) return true;
            foreach (var r in recent)
                if (Mathf.Abs(Quaternion.Dot(r, rotation)) > 0.999999f) return true;
            return false;
        }

        internal static void BodyAfter()
        {
            var vr = VrCamera.Instance;
            if (vr == null || bodyFrame != Time.frameCount) return;
            if (bodyResynced && !bodyWasSynced)
            {
                bodyResyncTurn = 0f;
                bodyOtherTurn = 0f;
                return;
            }
            bodyOtherTurn = Quaternion.Angle(bodyExpected, vr.Playspace);
        }

        internal static void Recoil(bool applies)
        {
            if (bodyFrame != Time.frameCount) bodyRecoil = false;
            bodyRecoil |= applies;
        }
    }

    [HarmonyPatch(typeof(VrBody), nameof(VrBody.MoveRotation))]
    internal static class ViewJumpBodyPatch
    {
        private static void Prefix(Rigidbody body, Quaternion gameTarget) => VrViewJumpTrace.BodyBefore(body, gameTarget);

        private static void Postfix() => VrViewJumpTrace.BodyAfter();
    }

    // The cutter's look recoil: the game adds it to its look input in the frame after a cut starts or misses.
    [HarmonyPatch(typeof(OrientationController), "HandleAxisRotation")]
    internal static class ViewJumpRecoilPatch
    {
        private static void Prefix(bool ___mApplyCutRecoil) => VrViewJumpTrace.Recoil(___mApplyCutRecoil);
    }
}
