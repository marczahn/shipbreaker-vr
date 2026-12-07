using UnityEngine;

namespace ShipbreakerVR
{
    // Experimental (Raik, 2026-12-07): with body tracking, leaning sideways past the lean's dead zone rolls the suit
    // that way around its long axis, as tilting the left hand with the trigger held does, and (its own switch) bending
    // forward or back tips it down or up, as the right stick does (VrControls). Plain numbers, for the tests.
    internal static class LeanRoll
    {
        // Degrees of sideways lean that are nothing (as the lean's own dead zone, VrBodyTracking.LeanFrom), and from
        // where the roll is at its full speed.
        public const float From = 8f;
        public const float Full = 25f;

        // How far the spine leans to the chest's right, in degrees (negative: to its left): its angle out of the plane
        // of up and the chest's forward, so bending forward alone counts as nothing. With the chest's forward in place
        // of its right: how far it bends forward (negative: back), leaning sideways alone counting as nothing.
        public static float Side(Vector3 spine, Vector3 right)
        {
            if (spine.sqrMagnitude < 1e-8f || right.sqrMagnitude < 1e-8f) return 0f;
            var across = Vector3.Dot(spine.normalized, right.normalized);
            return Mathf.Asin(Mathf.Clamp(across, -1f, 1f)) * Mathf.Rad2Deg;
        }

        // Degrees per second to roll for a sideways lean, positive to the left (the controls' sign): leaning left rolls
        // left; none within From, all of most from Full on.
        public static float Rate(float side, float most)
        {
            var off = Mathf.Abs(side);
            if (off <= From) return 0f;
            return -Mathf.Sign(side) * Mathf.Clamp01((off - From) / (Full - From)) * most;
        }
    }
}
