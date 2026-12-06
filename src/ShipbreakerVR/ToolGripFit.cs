using UnityEngine;

namespace ShipbreakerVR
{
    // Whether a tool afloat lies in a hand's way so that the hand can take it by its grip (VrLooseTools.Zone; Raik,
    // 2026-12-05): "when I reach into the grip of a tool afloat, however it is turned to me, it always flies into the
    // hand. When it stands 90 degrees or more across the hand, in any direction, one takes it as an object only and has
    // to change one's hold." Pure, for the tests: no engine calls beyond the quaternions' own arithmetic.
    internal static class ToolGripFit
    {
        // The tool glides into the hand while it is turned less than this from how the hand holds it, in degrees.
        public const float Cone = 90f;

        // How the tool sits in the other hand, from how it sits in this one: mirrored left to right.
        public static Quaternion Mirror(Quaternion held) => new Quaternion(held.x, -held.y, -held.z, held.w);

        // How far the tool is turned from how that hand would hold it, in degrees (0 to 180): hand is the hand's
        // rotation, held the tool's rotation against the hand while it is held, tool the tool's rotation now.
        public static float Off(Quaternion hand, Quaternion held, Quaternion tool) => Quaternion.Angle(hand * held, tool);

        public static bool Fits(Quaternion hand, Quaternion held, Quaternion tool) => Off(hand, held, tool) < Cone;
    }
}