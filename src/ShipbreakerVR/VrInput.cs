using UnityEngine;
using UnityEngine.XR;

namespace ShipbreakerVR
{
    // The two motion controllers, read in one place. Once per frame (VrFrame, before the physics and the game's updates)
    // the buttons, triggers, grips and sticks are taken as a snapshot, with one hysteresis for the trigger and the grip
    // and press and release edges, so every module sees the same state for the whole frame: before, a grip resting
    // between 0.4 and 0.5 counted as let go for drawing tools and as held for climbing and the hands.
    // Poses are not part of the snapshot: the runtime updates them once more right before rendering, and the tool
    // models, the arms and the laser follow that latest pose. They are read live through the same devices
    // (TryGetGripPose, TryGetAimPose).
    internal static class VrInput
    {
        // Trigger and grip: pressed from PressAt, let go below ReleaseAt.
        public const float PressAt = 0.5f;
        public const float ReleaseAt = 0.4f;

        // The aim pose points where the controller points; the device (grip) pose runs along the handle, tilted upward.
        public static readonly InputFeatureUsage<Vector3> PointerPosition = new InputFeatureUsage<Vector3>("PointerPosition");
        public static readonly InputFeatureUsage<Quaternion> PointerRotation = new InputFeatureUsage<Quaternion>("PointerRotation");
        // The trigger's touch sensor ('Oculus Touch Controller OpenXR' has it, also over Virtual Desktop; not every
        // controller or runtime does).
        public static readonly InputFeatureUsage<bool> TriggerTouch = new InputFeatureUsage<bool>("TriggerTouch");
        // The thumb rest's touch sensor, where a controller and the plugin have it (the buttons' and the stick's are
        // CommonUsages).
        public static readonly InputFeatureUsage<bool> ThumbrestTouch = new InputFeatureUsage<bool>("ThumbrestTouch");
        // A stick moved this far has a thumb on it, whatever its sensor tells.
        private const float ThumbOnStick = 0.2f;
        // A trigger pulled this far has a finger on it, whatever its sensor tells; and a finger is off only after this
        // long without a touch, in seconds: the sensors flicker.
        private const float FingerOnTrigger = 0.05f;
        // 0.8 s since Raik's word of 2026-12-05: "lying on is the default, held out is what takes a little effort". The
        // sensor only tells touch or none, not how far off the finger is, so the effort is in the time it is held off.
        private const float FingerOffAfter = 0.8f;
        // The thumb counts as off sooner (Raik, 2026-12-06: 0.4 s to try, then he decides for good).
        private const float ThumbOffAfter = 0.4f;
        // The grip's button closes the empty hand (VrHands.Curl) from SqueezeFrom of its travel (a finger resting on it)
        // to SqueezeFull.
        private const float SqueezeFrom = 0.03f;
        private const float SqueezeFull = 0.9f;

        // How far the grip's button closes the empty hand (0 to 1).
        internal static float Squeezed(float grip) => Mathf.InverseLerp(SqueezeFrom, SqueezeFull, grip);

        // The wrist relative to the grip pose (which runs along the handle): an estimate, about 8 cm behind the grip.
        public static readonly Vector3 WristBehindGrip = new Vector3(0f, 0f, -0.08f);

        public struct Button
        {
            public bool Down;
            // Went down or up since the previous frame.
            public bool Pressed;
            public bool Released;

            public void Set(bool down)
            {
                Pressed = down && !Down;
                Released = !down && Down;
                Down = down;
            }
        }

        public class Hand
        {
            public readonly XRNode Node;
            public readonly string Name;
            public InputDevice Device;
            // The controller is connected; and tracked, with a position.
            public bool Valid;
            public bool Tracked;
            public float TriggerValue;
            // The index finger is off the trigger: its touch sensor has told of touches before and tells of none for
            // FingerOffAfter now, nor is the trigger pulled. Without such a sensor never (VrHands: pointing).
            public bool IndexSensed;
            private float indexTouchedAt = -10f;
            private bool indexDead;
            // What the trigger's sensor itself told last, and the smallest pull it told of a touch with so far (1 = never):
            // a runtime that makes the touch up from the pull never tells of one at no pull at all (VrHands' log).
            public bool IndexTouchRaw;
            // How often the sensor's telling changed, and the shortest and longest time it told of no touch between two
            // touches so far, in seconds (VrHands' log): a finger lying on the trigger that the sensor loses now and then
            // shows as many short gaps.
            public int TouchChanges;
            public float ShortestGap = 99f;
            public float LongestGap;
            private float goneSince = -1f;
            public float TouchAtLeastPull = 1f;
            private float untouchedSince = -1f;
            public bool IndexOff => Valid && IndexSensed && Time.unscaledTime - indexTouchedAt > FingerOffAfter;
            // The thumb is off the controller, as the index finger is off the trigger (VrHands: thumbs up; Raik,
            // 2026-12-06): the touch sensors of the two buttons, the stick and the thumb rest, as many as the controller
            // has, tell of no touch for FingerOffAfter, and no button is pressed nor the stick moved. Without any such
            // sensor never; and sensors that tell of no touch while a button is held for a second do not count.
            public bool ThumbSensed;
            public bool ThumbTouchRaw;
            private float thumbTouchedAt = -10f;
            private float thumbUnsensedSince = -1f;
            private bool thumbDead;
            public bool ThumbOff => Valid && ThumbSensed && Time.unscaledTime - thumbTouchedAt > ThumbOffAfter;
            public float GripValue;
            public Vector2 Stick;
            public Button Trigger;
            public Button Grip;
            // A / X and B / Y.
            public Button Primary;
            public Button Secondary;
            public Button StickClick;

            public Hand(XRNode node, string name)
            {
                Node = node;
                Name = name;
            }

            public bool IsLeft => Node == XRNode.LeftHand;

            public Hand Other => IsLeft ? Right : Left;

            // The device, looked up again while it is missing (switched off, not yet connected).
            public bool Get()
            {
                if (!Device.isValid) Device = InputDevices.GetDeviceAtXRNode(Node);
                return Device.isValid;
            }

            // The grip pose's position in tracking space, read now.
            public bool TryGetPosition(out Vector3 position)
            {
                position = Vector3.zero;
                if (!Get() || !Device.TryGetFeatureValue(CommonUsages.devicePosition, out position)) return false;
                Steady(ref position);
                return true;
            }

            // The grip pose in tracking space, read now.
            public bool TryGetGripPose(out Vector3 position, out Quaternion rotation)
            {
                rotation = Quaternion.identity;
                position = Vector3.zero;
                if (!Get() || !Device.TryGetFeatureValue(CommonUsages.devicePosition, out position)
                    || !Device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation)) return false;
                Steady(ref position, ref rotation);
                return true;
            }

            // The aim pose (or the grip pose without one) of a tracked controller in tracking space, read now.
            public bool TryGetAimPose(out Vector3 position, out Quaternion rotation, out bool pointer)
            {
                position = Vector3.zero;
                rotation = Quaternion.identity;
                pointer = false;
                if (!Get()) return false;
                if (Device.TryGetFeatureValue(CommonUsages.isTracked, out var tracked) && !tracked) return false;
                pointer = Device.TryGetFeatureValue(PointerPosition, out position) && Device.TryGetFeatureValue(PointerRotation, out rotation);
                if (pointer) Steady(ref position, ref rotation);
                else if (!TryGetGripPose(out position, out rotation)) return false;
                rotation *= Tilt;
                return true;
            }

            // Where the controller points: the aim pose's rotation, or the grip pose's without one.
            public bool TryGetAimRotation(out Quaternion rotation)
            {
                rotation = Quaternion.identity;
                if (Get() && Device.TryGetFeatureValue(PointerRotation, out rotation))
                {
                    var unused = Vector3.zero;
                    Steady(ref unused, ref rotation, false);
                }
                else if (!TryGetGripPose(out _, out rotation)) return false;
                rotation *= Tilt;
                return true;
            }

            // A hand that holds a demo charge or the charges' detonator is steadied (Raik, 2026-11-18: "smooth the
            // movement very slightly, it trembles a little too much with the hand's natural unrest"): the controller's
            // pose is filtered, the tremor within SteadyWithin and SteadyAngle taken out and the rest followed with a
            // short lag (as VrToolSteady does for the turn of the cutter and the grapple). Worked out once a frame from
            // the grip pose; every pose read in that frame (grip, aim) is moved rigidly by the same step, so hand,
            // charge and aim stay together.
            private const float SteadyWithin = 0.004f;
            private const float SteadyAngle = 1.2f;
            private const float SteadyLag = 0.05f;
            // Raik (2026-11-23, for the trailer's videos: "the hands tremble in front of the face, that can hardly be
            // avoided; a slight, really slight smoothing"): every controller's pose is smoothed a little
            // (comfort option Anzeige/HandGlaettung, 0 = off by default since 0.33.0): the tremor within SmoothWithin and SmoothAngle
            // times that setting is followed slowly, a real movement the faster the further the pose is behind
            // (VrToolSteady.Follow), so a hand moved at 1 m/s lags under a centimeter. The same filter and the same
            // rigid step for every pose read as for the charges, whose stronger steadying goes first.
            private const float SmoothWithin = 0.002f;
            private const float SmoothAngle = 0.8f;
            private const float SmoothLag = 0.04f;
            private int steadyFrame = -1;
            private bool steadied;
            private Vector3 steadyRaw, steadyAt;
            private Quaternion steadyTurn = Quaternion.identity, steadyBy = Quaternion.identity;

            private void Steady(ref Vector3 position)
            {
                var none = Quaternion.identity;
                Steady(ref position, ref none);
            }

            private void Steady(ref Vector3 position, ref Quaternion rotation, bool place = true)
            {
                if (steadyFrame != Time.frameCount)
                {
                    steadyFrame = Time.frameCount;
                    var at = Vector3.zero;
                    var turn = Quaternion.identity;
                    var charge = VrXr.IsRunning && VrChargeByHand.Steadies(this);
                    var smooth = VrXr.IsRunning && VrSettings.HandSmoothing != null ? VrSettings.HandSmoothing.Value : 0f;
                    var wanted = (charge || smooth > 0f)
                        && Device.TryGetFeatureValue(CommonUsages.devicePosition, out at) && Device.TryGetFeatureValue(CommonUsages.deviceRotation, out turn);
                    if (!wanted) steadied = false;
                    else
                    {
                        if (!steadied)
                        {
                            steadyAt = at;
                            steadyTurn = turn;
                        }
                        else if (charge)
                        {
                            var follow = 1f - Mathf.Exp(-Time.unscaledDeltaTime / SteadyLag);
                            steadyAt = Vector3.Lerp(steadyAt, at, VrToolSteady.Share((at - steadyAt).magnitude, SteadyWithin) * follow);
                            steadyTurn = Quaternion.Slerp(steadyTurn, turn, VrToolSteady.Share(Quaternion.Angle(steadyTurn, turn), SteadyAngle) * follow);
                        }
                        else
                        {
                            var dt = Time.unscaledDeltaTime;
                            steadyAt = Vector3.Lerp(steadyAt, at, VrToolSteady.Follow((at - steadyAt).magnitude, SmoothWithin * smooth, SmoothLag, dt));
                            steadyTurn = Quaternion.Slerp(steadyTurn, turn, VrToolSteady.Follow(VrToolSteady.Angle(steadyTurn, turn), SmoothAngle * smooth, SmoothLag, dt));
                        }
                        steadied = true;
                        steadyRaw = at;
                        steadyBy = steadyTurn * Quaternion.Inverse(turn);
                    }
                }
                if (!steadied) return;
                if (place) position = steadyAt + steadyBy * (position - steadyRaw);
                rotation = steadyBy * rotation;
            }

            // Steuerung/HandNeigung: hands, tools and beams tipped forward (positive) or back against the controller.
            private static Quaternion Tilt => Quaternion.AngleAxis(VrSettings.HandTilt.Value, Vector3.right);

            public void Buzz(float amplitude, float seconds)
            {
                if (Device.isValid) Device.SendHapticImpulse(0, amplitude, seconds);
            }

            // Where the thumb is, from the touch sensors under it (see ThumbOff). used: a button under it is pressed;
            // moved: the stick is.
            private void ReadThumb(bool used, bool moved)
            {
                var has = false;
                var touched = false;
                if (Device.TryGetFeatureValue(CommonUsages.primaryTouch, out var on)) { has = true; touched |= on; }
                if (Device.TryGetFeatureValue(CommonUsages.secondaryTouch, out on)) { has = true; touched |= on; }
                if (Device.TryGetFeatureValue(CommonUsages.primary2DAxisTouch, out on)) { has = true; touched |= on; }
                if (Device.TryGetFeatureValue(ThumbrestTouch, out on)) { has = true; touched |= on; }
                ThumbTouchRaw = touched;
                if (touched)
                {
                    thumbUnsensedSince = -1f;
                    if (thumbDead)
                    {
                        thumbDead = false;
                        Plugin.Log?.LogInfo($"Input: the {Name} controller's thumb sensors tell of a touch after all, they count again");
                    }
                }
                else if (has && used)
                {
                    if (thumbUnsensedSince < 0f) thumbUnsensedSince = Time.unscaledTime;
                    else if (!thumbDead && Time.unscaledTime - thumbUnsensedSince > 1f)
                    {
                        thumbDead = true;
                        ThumbSensed = false;
                        Plugin.Log?.LogInfo($"Input: a button of the {Name} controller is held for a second without its sensors telling of a thumb: they do not count, no thumbs up with this hand until they do");
                    }
                }
                else thumbUnsensedSince = -1f;
                if (has && !ThumbSensed && !thumbDead)
                {
                    ThumbSensed = true;
                    var names = new System.Collections.Generic.List<InputFeatureUsage>();
                    Device.TryGetFeatureUsages(names);
                    var touch = string.Join(", ", names.FindAll(each => each.name.IndexOf("Touch", System.StringComparison.OrdinalIgnoreCase) >= 0).ConvertAll(each => each.name));
                    Plugin.Log?.LogInfo($"Input: the {Name} controller tells where the thumb is (its touch sensors: {touch})");
                }
                if (touched || used || moved) thumbTouchedAt = Time.unscaledTime;
            }

            public void Read()
            {
                Valid = VrXr.IsRunning && Get();
                Tracked = Valid && (!Device.TryGetFeatureValue(CommonUsages.isTracked, out var tracked) || tracked)
                    && Device.TryGetFeatureValue(CommonUsages.devicePosition, out _);
                TriggerValue = GripValue = 0f;
                Stick = Vector2.zero;
                bool primary = false, secondary = false, stickClick = false;
                if (Valid)
                {
                    Device.TryGetFeatureValue(CommonUsages.trigger, out TriggerValue);
                    // The trigger's touch sensor: the index finger lying on it. It counts only once it has told of a
                    // touch: a controller or runtime without it would show the finger off for good.
                    var has = Device.TryGetFeatureValue(TriggerTouch, out var onTrigger);
                    var touched = has && onTrigger;
                    if (touched != IndexTouchRaw)
                    {
                        TouchChanges++;
                        if (!touched) goneSince = Time.unscaledTime;
                        else if (goneSince >= 0f)
                        {
                            var gap = Time.unscaledTime - goneSince;
                            if (gap < ShortestGap) ShortestGap = gap;
                            if (gap > LongestGap) LongestGap = gap;
                        }
                    }
                    IndexTouchRaw = touched;
                    if (touched && TriggerValue < TouchAtLeastPull) TouchAtLeastPull = TriggerValue;
                    // The sensor counts as soon as the controller has it, not only after its first touch (Raik's log,
                    // 2026-12-05: the left hand, its finger held off from the start, did not point until the trigger
                    // had been touched once). A sensor that is named but never tells of a touch shows itself when the
                    // trigger is pulled without one: then it does not count, for good.
                    // Only held pulled for a second without any touch told: pulled quickly, the pull comes a moment
                    // before the touch does (Raik's left hand, thrusting, was counted out at once and for good). And
                    // a touch told later brings the sensor back.
                    if (touched)
                    {
                        untouchedSince = -1f;
                        if (indexDead)
                        {
                            indexDead = false;
                            Plugin.Log?.LogInfo($"Input: the {Name} controller's trigger sensor tells of a touch after all, it counts again");
                        }
                    }
                    else if (has && TriggerValue > 0.5f)
                    {
                        if (untouchedSince < 0f) untouchedSince = Time.unscaledTime;
                        else if (!indexDead && Time.unscaledTime - untouchedSince > 1f)
                        {
                            indexDead = true;
                            IndexSensed = false;
                            Plugin.Log?.LogInfo($"Input: the {Name} controller's trigger is held pulled for a second without its sensor telling of a touch: the sensor does not count, no pointing with this hand until it does");
                        }
                    }
                    else untouchedSince = -1f;
                    if (has && !IndexSensed && !indexDead)
                    {
                        IndexSensed = true;
                        Plugin.Log?.LogInfo($"Input: the {Name} controller's trigger tells where the index finger is");
                    }
                    if (touched || TriggerValue > FingerOnTrigger) indexTouchedAt = Time.unscaledTime;
                    Device.TryGetFeatureValue(CommonUsages.grip, out GripValue);
                    Device.TryGetFeatureValue(CommonUsages.primary2DAxis, out Stick);
                    Device.TryGetFeatureValue(CommonUsages.primaryButton, out primary);
                    Device.TryGetFeatureValue(CommonUsages.secondaryButton, out secondary);
                    Device.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out stickClick);
                    ReadThumb(primary || secondary || stickClick, Stick.magnitude > ThumbOnStick);
                }
                Trigger.Set(TriggerValue >= (Trigger.Down ? ReleaseAt : PressAt));
                Grip.Set(GripValue >= (Grip.Down ? ReleaseAt : PressAt));
                Primary.Set(primary);
                Secondary.Set(secondary);
                StickClick.Set(stickClick);
            }
        }

        public static readonly Hand Left = new Hand(XRNode.LeftHand, "left");
        public static readonly Hand Right = new Hand(XRNode.RightHand, "right");

        public static Hand Of(XRNode node) => node == XRNode.LeftHand ? Left : Right;

        // From VrFrame, once per frame. Without VR nothing is pressed.
        public static void Update()
        {
            Left.Read();
            Right.Read();
        }
    }
}
