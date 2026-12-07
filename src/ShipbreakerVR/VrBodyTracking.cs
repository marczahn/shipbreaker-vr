using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace ShipbreakerVR
{
    // Experimental (Raik, 2026-12-05, after the same in his Titanfall 2 setup): the headset's body tracking tells where
    // the real chest points and how the body is bent, and the suit's body takes that instead of guessing its heading
    // from the head and the hands (VrTorso). The data is the OpenXR extension XR_FB_body_tracking (a Quest's upper body
    // estimate; Virtual Desktop's runtime offers it, the only setup it was tried with): asked for when the OpenXR
    // instance is made (VrBodyTrackingFeature, added before the loader starts, only with Experimente/Koerpertracking
    // on, so switching it on needs a restart of the game), one body tracker per session, its joints read once a frame
    // at the last frame's display time, in the tracking space the controllers are in.
    // Without the extension or the data everything is as before.
    internal static class VrBodyTracking
    {
        // The switch: VR options, Physics, Experimental (VrSettings.BodyTracking). Off takes effect at once; on needs
        // the extension, which is asked for at the game's start (VrXr).
        public static bool Wanted => VrSettings.BodyTracking != null && VrSettings.BodyTracking.Value;
        // The arms too (VrSettings.BodyTrackingArms, its own switch under it, off by default): the suit's elbows bend
        // the way the real ones do (VrHands.Elbow). Takes effect at once.
        public static bool ArmsWanted => Wanted && VrSettings.BodyTrackingArms != null && VrSettings.BodyTrackingArms.Value;

        private const int Chest = 5;
        private const int Head = 7;
        private const int Hips = 1;
        private const int Neck = 6;
        private const int LeftArm = 10;
        private const int RightArm = 15;
        // The forearm joints: their place is the elbow; the wrist's twist joint is at the wrist (XR_FB_body_tracking).
        private const int LeftLower = 11;
        private const int LeftTwist = 12;
        private const int RightLower = 16;
        private const int RightTwist = 17;
        // What is asked of the runtime: up to the right wrist's twist joint.
        private const int Asked = 18;
        // The chest's own heading is followed over this time, in seconds (it jitters a little, and the chest turns
        // slowly); how the joints' space lies against the headset's is followed far more slowly.
        private const float Smooth = 0.15f;
        private const float SpaceSmooth = 1.5f;

        private static readonly Vector3[] Forward = new Vector3[Asked];
        private static readonly Vector3[] Place = new Vector3[Asked];
        private static readonly bool[] Valid = new bool[Asked];
        private static float body;
        private static float space;
        // The spine, from the hips up to the neck, in the headset's tracking space (a unit direction), and whether known.
        private static Vector3 spine = Vector3.up;
        private static bool spineKnown;
        // Standing straight the line from the hips to the neck is not plumb: this much of its tilt is nothing, in degrees,
        // and what is beyond bends the body; at most LeanMost.
        private const float LeanFrom = 8f;
        private const float LeanMost = 75f;
        private static bool known;
        private static int frame = -10;
        // Arms (Raik, 2026-12-06: "the Quest really sees the elbows"): which way each elbow stands off the line from
        // its shoulder to its wrist, in the headset's tracking space (a unit direction), and how clearly (0 with the arm
        // straight, where that way is no way at all, 1 bent ElbowClear or more); [0] left, [1] right. Only the way is
        // taken, not the place: the suit's arms have their own lengths and the hands stay on the controllers.
        private static readonly Vector3[] elbow = { Vector3.down, Vector3.down };
        private static readonly float[] elbowClear = new float[2];
        private static readonly bool[] elbowKnown = new bool[2];
        private static readonly float[] upperLength = new float[2];
        private static readonly float[] lowerLength = new float[2];
        // The elbow stands this far off the line before its way counts at all, and this far for all of it, in meters.
        private const float ElbowLoose = 0.02f;
        private const float ElbowClear = 0.06f;
        // Followed over this time, in seconds: quick enough for a swung arm, slow enough for the estimate's jitter
        // (0.08 s first; Raik, 2026-12-06: "works really well, only the arms are a little too slow").
        private const float ElbowSmooth = 0.05f;
        private static float logAt;
        private static int logs;

        // From VrFrame, once a frame.
        // The chest's heading is taken from where the two shoulders are (the line through the upper arms' joints): places
        // have no axes to get wrong, and the chest joint's own forward stood some 25 to 30 degrees beside the head's with
        // Raik standing straight (here and in his Titanfall measurement). It is taken as it is in the joints' space, and
        // only how that space lies against the headset's (the head joint against the headset, which hardly changes) is
        // added, followed slowly. First the chest was reckoned as the headset's heading plus a smoothed turn of chest
        // against head: turning the head, the body came along for a moment and then went back (Raik), as the headset's
        // heading was this frame's and the smoothed turn still the old one.
        public static void Update()
        {
            var vr = VrCamera.Instance;
            if (!VrXr.IsRunning || !Wanted || vr == null || !VrBodyTrackingFeature.Locate(Forward, Place, Valid, out var confidence)
                || !Valid[Head] || !Valid[LeftArm] || !Valid[RightArm]
                || !Heading(Vector3.Cross(Place[RightArm] - Place[LeftArm], Vector3.up), out var shoulders)
                || !Heading(Forward[Head], out var headJoint) || !Heading(vr.HeadRotation * Vector3.forward, out var headset))
            {
                if (Time.frameCount - frame > 30) known = false;
                return;
            }
            var dt = Time.unscaledDeltaTime;
            var lies = Mathf.DeltaAngle(headJoint, headset);
            space = known ? Mathf.LerpAngle(space, lies, 1f - Mathf.Exp(-dt / SpaceSmooth)) : lies;
            var chest = shoulders + space;
            body = known ? Mathf.LerpAngle(body, chest, 1f - Mathf.Exp(-dt / Smooth)) : chest;
            // Bent forward (Raik, 2026-12-05: "that I bend forward to look down, and the standing point stays at the feet"):
            // where the neck is from the hips.
            if (Valid[Hips] && Valid[Neck] && (Place[Neck] - Place[Hips]).sqrMagnitude > 0.01f)
            {
                var up = Quaternion.AngleAxis(space, Vector3.up) * (Place[Neck] - Place[Hips]).normalized;
                spine = spineKnown ? Vector3.Slerp(spine, up, 1f - Mathf.Exp(-dt / Smooth)).normalized : up;
                spineKnown = true;
            }
            else spineKnown = false;
            Arm(0, LeftArm, LeftLower, LeftTwist, dt);
            Arm(1, RightArm, RightLower, RightTwist, dt);
            known = true;
            frame = Time.frameCount;
            if (logs < 80 && Time.unscaledTime >= logAt)
            {
                logs++;
                logAt = Time.unscaledTime + (logs < 15 ? 2f : 10f);
                var joint = Valid[Chest] && Heading(Forward[Chest], out var byJoint) ? $"{Mathf.DeltaAngle(shoulders, byJoint):0}°" : "-";
                Plugin.Log.LogInfo($"Body tracking: chest {Mathf.DeltaAngle(headset, body):0}° from the headset's heading by the shoulders (the chest joint's own forward {joint} beside that), "
                    + $"the joints' space {space:0.0}° against the headset's (now {lies:0.0}°), confidence {confidence:0.00}, shoulders {(Place[RightArm] - Place[LeftArm]).magnitude * 100f:0} cm apart, "
                    + $"head {Place[Head].y:0.00} m, hips {(Valid[Hips] ? Place[Hips].y.ToString("0.00") : "-")} m, the spine {(spineKnown ? $"{Vector3.Angle(Vector3.up, spine):0}° off plumb" : "unknown")}, "
                    + $"elbows {Elbows(0)} / {Elbows(1)}{(ArmsWanted ? "" : " (not used)")}");
            }
        }

        // One arm's elbow, from its upper arm's joint (the shoulder), its forearm's (the elbow) and its wrist's twist.
        private static void Arm(int side, int upper, int lower, int twist, float dt)
        {
            if (!Valid[upper] || !Valid[lower] || !Valid[twist])
            {
                elbowKnown[side] = false;
                return;
            }
            var turn = Quaternion.AngleAxis(space, Vector3.up);
            var shoulder = Place[upper];
            var along = Place[twist] - shoulder;
            upperLength[side] = (Place[lower] - shoulder).magnitude;
            lowerLength[side] = (Place[twist] - Place[lower]).magnitude;
            if (along.sqrMagnitude < 0.01f)
            {
                elbowKnown[side] = false;
                return;
            }
            var off = Vector3.ProjectOnPlane(Place[lower] - shoulder, along.normalized);
            var clear = Mathf.InverseLerp(ElbowLoose, ElbowClear, off.magnitude);
            var ease = 1f - Mathf.Exp(-dt / ElbowSmooth);
            if (off.sqrMagnitude > 1e-6f)
            {
                var way = turn * off.normalized;
                elbow[side] = elbowKnown[side] ? Vector3.Slerp(elbow[side], way, ease).normalized : way;
            }
            elbowClear[side] = elbowKnown[side] ? Mathf.Lerp(elbowClear[side], clear, ease) : clear;
            elbowKnown[side] = true;
        }

        private static string Elbows(int side) => elbowKnown[side]
            ? $"{(side == 0 ? "left" : "right")} arm {upperLength[side] * 100f:0}+{lowerLength[side] * 100f:0} cm, bent {elbowClear[side]:0.00}"
            : $"{(side == 0 ? "left" : "right")} unknown";

        // Which way the real elbow stands off the line from shoulder to wrist, in the headset's tracking space, and how
        // much that way counts (0 to 1: the arm straight, its way is a guess). False without fresh data or with the
        // arms' switch off.
        public static bool TryElbow(bool left, out Vector3 way, out float clear)
        {
            var side = left ? 0 : 1;
            way = elbow[side];
            clear = elbowClear[side];
            return ArmsWanted && known && elbowKnown[side] && Time.frameCount - frame <= 30;
        }

        // The body's heading by the real chest (degrees around the tracking space's up, as VrTorso counts them). False
        // without fresh data.
        public static bool TryHeading(out float heading)
        {
            heading = body;
            return known && Wanted && Time.frameCount - frame <= 30;
        }

        // How far the real body leans to the chest's right, in degrees (negative: to its left), for leaning to roll
        // (LeanRoll, VrControls). False without fresh data.
        public static bool TrySideLean(out float degrees)
        {
            degrees = 0f;
            if (!spineKnown || !known || !Wanted || Time.frameCount - frame > 30) return false;
            degrees = LeanRoll.Side(spine, Quaternion.AngleAxis(body, Vector3.up) * Vector3.right);
            return true;
        }

        // How far the real body bends forward, in degrees (negative: back), for bending to pitch (VrControls). False
        // without fresh data.
        public static bool TryForwardLean(out float degrees)
        {
            degrees = 0f;
            if (!spineKnown || !known || !Wanted || Time.frameCount - frame > 30) return false;
            degrees = LeanRoll.Side(spine, Quaternion.AngleAxis(body, Vector3.up) * Vector3.forward);
            return true;
        }

        // How the body is bent, in the headset's tracking space: the turn from plumb to where the spine points, less
        // what counts as standing straight. Identity without fresh data.
        public static Quaternion Lean()
        {
            if (!spineKnown || !known || !Wanted || Time.frameCount - frame > 30) return Quaternion.identity;
            var angle = Vector3.Angle(Vector3.up, spine);
            if (angle <= LeanFrom) return Quaternion.identity;
            var axis = Vector3.Cross(Vector3.up, spine);
            if (axis.sqrMagnitude < 1e-8f) return Quaternion.identity;
            return Quaternion.AngleAxis(Mathf.Min(angle - LeanFrom, LeanMost), axis.normalized);
        }

        // A direction, flat: degrees around up. False when it points up or down.
        private static bool Heading(Vector3 forward, out float angle)
        {
            angle = 0f;
            var flat = new Vector3(forward.x, 0f, forward.z);
            if (flat.sqrMagnitude < 1e-4f) return false;
            flat.Normalize();
            angle = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            return true;
        }
    }
    // Asks the runtime for XR_FB_body_tracking and reads the body's joints. Added to the OpenXR settings before the
    // loader starts (VrXr), with the experiment on.
    internal class VrBodyTrackingFeature : OpenXRFeature
    {
        public const string Extension = "XR_FB_body_tracking";

        private const int TypeCreateInfo = 1000076001;
        private const int TypeLocateInfo = 1000076002;
        private const int TypeLocations = 1000076005;
        private const int Joints = 70;
        private const int JointSize = 40;

        [StructLayout(LayoutKind.Sequential)]
        private struct CreateInfo { public int type; public IntPtr next; public int bodyJointSet; }

        [StructLayout(LayoutKind.Sequential)]
        private struct LocateInfo { public int type; public IntPtr next; public ulong baseSpace; public long time; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Locations
        {
            public int type; public IntPtr next; public uint isActive; public float confidence; public uint jointCount;
            public IntPtr jointLocations; public uint skeletonChangedCount; public long time;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int CreateFn(ulong session, ref CreateInfo info, out ulong tracker);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int LocateFn(ulong tracker, ref LocateInfo info, ref Locations locations);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        private delegate int DestroyFn(ulong tracker);

        private static VrXr.GetInstanceProcAddrFn getProc;
        private static CreateFn create;
        private static LocateFn locate;
        private static DestroyFn destroy;
        private static ulong session, tracker, space;
        private static IntPtr buffer;
        private static bool offered;
        private static int failed;
        private static bool located;

        protected override IntPtr HookGetInstanceProcAddr(IntPtr func)
        {
            getProc = Marshal.GetDelegateForFunctionPointer<VrXr.GetInstanceProcAddrFn>(func);
            return func;
        }

        protected override bool OnInstanceCreate(ulong xrInstance)
        {
            offered = false;
            tracker = 0;
            failed = 0;
            try
            {
                if (OpenXRRuntime.IsExtensionEnabled(Extension))
                {
                    create = Get<CreateFn>(xrInstance, "xrCreateBodyTrackerFB");
                    locate = Get<LocateFn>(xrInstance, "xrLocateBodyJointsFB");
                    destroy = Get<DestroyFn>(xrInstance, "xrDestroyBodyTrackerFB");
                    offered = create != null && locate != null && destroy != null;
                }
                Plugin.Log.LogInfo(offered ? $"Body tracking: the runtime '{OpenXRRuntime.name}' has {Extension}"
                    : $"Body tracking: the runtime '{OpenXRRuntime.name}' does not offer {Extension}, the body's heading stays a guess");
            }
            catch (Exception e)
            {
                offered = false;
                Plugin.Log.LogWarning($"Body tracking: off, {e.Message}");
            }
            return true;
        }

        private static T Get<T>(ulong instance, string name) where T : Delegate
        {
            if (getProc == null) return null;
            var text = Marshal.StringToHGlobalAnsi(name);
            var into = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                Marshal.WriteIntPtr(into, IntPtr.Zero);
                if (getProc(instance, text, into) != 0) return null;
                var function = Marshal.ReadIntPtr(into);
                return function == IntPtr.Zero ? null : Marshal.GetDelegateForFunctionPointer<T>(function);
            }
            finally
            {
                Marshal.FreeHGlobal(text);
                Marshal.FreeHGlobal(into);
            }
        }

        protected override void OnSessionCreate(ulong xrSession)
        {
            session = xrSession;
            tracker = 0;
        }

        protected override void OnAppSpaceChange(ulong xrSpace) => space = xrSpace;

        protected override void OnSessionDestroy(ulong xrSession)
        {
            if (tracker != 0 && destroy != null)
            {
                try { destroy(tracker); }
                catch (Exception e) { Plugin.Log.LogWarning($"Body tracking: the tracker did not go ({e.Message})"); }
            }
            tracker = 0;
            session = 0;
            space = 0;
        }

        protected override void OnInstanceDestroy(ulong xrInstance)
        {
            offered = false;
            create = null;
            locate = null;
            destroy = null;
        }

        // The first joints (root, hips, spine, chest, neck, head, shoulders, arms, the wrists' twist) at the last frame's time, in the tracking
        // space, in Unity's axes: each joint's forward (its +Y) and its place. False without data.
        public static bool Locate(Vector3[] forward, Vector3[] place, bool[] valid, out float confidence)
        {
            confidence = 0f;
            var time = VrXr.FrameTime;
            if (!offered || session == 0 || time == 0 || failed > 5) return false;
            try
            {
                if (space == 0) space = GetCurrentAppSpace();
                if (space == 0) return false;
                if (tracker == 0)
                {
                    var info = new CreateInfo { type = TypeCreateInfo, bodyJointSet = 0 };
                    var made = create(session, ref info, out tracker);
                    if (made < 0 || tracker == 0)
                    {
                        tracker = 0;
                        failed++;
                        Plugin.Log.LogWarning($"Body tracking: no tracker from the runtime (result {made}){(failed > 5 ? ", given up" : "")}");
                        return false;
                    }
                    Plugin.Log.LogInfo("Body tracking: tracker made");
                }
                if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal(Joints * JointSize);
                var where = new LocateInfo { type = TypeLocateInfo, baseSpace = space, time = time };
                var found = new Locations { type = TypeLocations, jointCount = Joints, jointLocations = buffer };
                var result = locate(tracker, ref where, ref found);
                if (result < 0 || found.isActive == 0)
                {
                    if (located)
                    {
                        located = false;
                        Plugin.Log.LogInfo($"Body tracking: no body just now (result {result}, active {found.isActive})");
                    }
                    return false;
                }
                if (!located)
                {
                    located = true;
                    Plugin.Log.LogInfo($"Body tracking: the body is tracked, confidence {found.confidence:0.00}");
                }
                confidence = found.confidence;
                var floats = new float[7];
                for (var i = 0; i < forward.Length; i++)
                {
                    var at = buffer + i * JointSize;
                    var flags = (ulong)Marshal.ReadInt64(at);
                    valid[i] = (flags & 3UL) == 3UL;
                    if (!valid[i]) continue;
                    Marshal.Copy(at + 8, floats, 0, 7);
                    // OpenXR's axes (right, up, back) to Unity's (right, up, forward).
                    var ahead = new Quaternion(floats[0], floats[1], floats[2], floats[3]) * Vector3.up;
                    forward[i] = new Vector3(ahead.x, ahead.y, -ahead.z);
                    place[i] = new Vector3(floats[4], floats[5], -floats[6]);
                }
                return true;
            }
            catch (Exception e)
            {
                failed = 100;
                Plugin.Log.LogWarning($"Body tracking: off, {e.Message}");
                return false;
            }
        }
    }
}
