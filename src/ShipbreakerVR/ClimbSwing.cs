using UnityEngine;

namespace ShipbreakerVR
{
    // The arithmetic of climbing as Hachimaki (VrClimb.Gagarin), without the engine (tested).
    internal static class ClimbSwing
    {
        // How fast (radians per second, about which axis) a body goes round a hold: arm from the hold to the body,
        // way the body's velocity against the hold. Only the way across the arm counts. None with an arm shorter than
        // least.
        public static Vector3 Spin(Vector3 arm, Vector3 way, float least)
        {
            var length = arm.sqrMagnitude;
            if (length < least * least || length < 1e-8f) return Vector3.zero;
            return Vector3.Cross(arm, way) / length;
        }

        // Whether a hand that comes to hold now begins a swing: only coming at speed out of a free flight (no hand on
        // anything for a while before: going hand over hand the speed is the arms' own), and not with the other hand
        // just off a hold.
        public static bool Begins(float speed, float from, float flew, float flewAtLeast, bool otherJustHeld) =>
            !otherJustHeld && speed >= from && flew >= flewAtLeast;

        // The part of a turn that goes about a line (the line through two hands); none without a line.
        public static Vector3 About(Vector3 turn, Vector3 line)
        {
            var length = line.sqrMagnitude;
            return length < 1e-8f ? Vector3.zero : line * (Vector3.Dot(turn, line) / length);
        }

        // The turn (radians, about which axis) that brings a hand turned to now back to as it was fixed, the short way.
        public static Vector3 Back(Quaternion asFixed, Quaternion now)
        {
            (asFixed * Quaternion.Inverse(now)).ToAngleAxis(out var angle, out var axis);
            if (float.IsNaN(axis.x) || float.IsInfinity(axis.x)) return Vector3.zero;
            if (angle > 180f) angle -= 360f;
            return axis.normalized * (angle * Mathf.Deg2Rad);
        }
    }
}