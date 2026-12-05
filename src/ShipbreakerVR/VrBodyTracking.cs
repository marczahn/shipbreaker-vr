using System;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

namespace ShipbreakerVR
{
    // Experiment (Raik, 2026-12-05, after the same in his Titanfall 2 setup): the headset's body tracking tells where
    // the real chest points, and the suit's body takes that heading instead of guessing it from the head and the
    // hands (VrTorso). The data is the OpenXR extension XR_FB_body_tracking (a Quest's upper body estimate; Virtual
    // Desktop's runtime offers it): asked for when the OpenXR instance is made (VrBodyTrackingFeature, added before the
    // loader starts, only with Experimente/Koerpertracking on, so it needs a restart of the game), one body tracker per
    // session, its joints read once a frame at the last frame's display time, in the tracking space the controllers
    // are in.
    // Only the turn of the chest against the head is taken, added to the headset's own heading: so neither the
    // joints' axes (their +Y is forward) nor a space that differs from the headset's can put the body askew, and
    // without data everything is as before.
    internal static class VrBodyTracking
    {
        private static ConfigEntry<bool> on;

        public static bool Wanted
        {
            get
            {
                if (on == null && VrSettings.File != null)
                    on = VrSettings.Bind("Experimente", "Koerpertracking", false,
                        "Experiment: the suit's body takes the heading of your real chest from the headset's body tracking (OpenXR XR_FB_body_tracking, a Quest over Virtual Desktop has it), instead of guessing it from the head and the hands. Needs a restart of the game; without the data nothing changes.");
                return on != null && on.Value;
            }
        }

        private const int Chest = 5;
        private const int Head = 7;
        private const int Hips = 1;
        // The chest's turn against the head is followed over this time, in seconds; the estimate jitters by half a degree.
        private const float Smooth = 0.1f;

        private static readonly Vector3[] Forward = new Vector3[8];
        private static readonly Vector3[] Place = new Vector3[8];
        private static readonly bool[] Valid = new bool[8];
        private static float turn;
        private static bool known;
        private static int frame = -10;
        private static float logAt;
        private static int logs;

        // From VrFrame, once a frame.
        public static void Update()
        {
            if (!VrXr.IsRunning || !Wanted || !VrBodyTrackingFeature.Locate(Forward, Place, Valid, out var confidence)
                || !Valid[Chest] || !Valid[Head] || !Heading(Forward[Chest], out var chest) || !Heading(Forward[Head], out var head))
            {
                if (Time.frameCount - frame > 30) known = false;
                return;
            }
            var delta = Mathf.DeltaAngle(head, chest);
            turn = known ? Mathf.LerpAngle(turn, delta, 1f - Mathf.Exp(-Time.unscaledDeltaTime / Smooth)) : delta;
            known = true;
            frame = Time.frameCount;
            if (logs < 60 && Time.unscaledTime >= logAt)
            {
                logs++;
                logAt = Time.unscaledTime + (logs < 10 ? 2f : 10f);
                Plugin.Log.LogInfo($"Body tracking: chest {turn:0}° {(turn >= 0f ? "right" : "left")} of the head (confidence {confidence:0.00}); head joint at {Place[Head].y:0.00} m, chest {Place[Chest].y:0.00} m, hips {(Valid[Hips] ? Place[Hips].y.ToString("0.00") : "-")} m, "
                    + $"head {Vector3.ProjectOnPlane(Place[Head] - Place[Hips], Vector3.up).magnitude * 100f:0} cm ahead of or beside the hips");
            }
        }

        // The body's heading by the real chest, from the headset's own heading (degrees around the tracking space's
        // up, as VrTorso counts them). False without fresh data.
        public static bool TryHeading(float headHeading, out float body)
        {
            body = headHeading;
            if (!known || Time.frameCount - frame > 30) return false;
            body = headHeading + turn;
            return true;
        }

        // A joint's forward, flat: degrees around up. False when it points up or down.
        private static bool Heading(Vector3 forward, out float angle)
        {
            angle = 0f;
            var flat = new Vector3(forward.x, 0f, forward.z);
            if (flat.sqrMagnitude < 0.04f) return false;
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

        // The first eight joints (root, hips, spine, chest, neck, head) at the last frame's time, in the tracking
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
