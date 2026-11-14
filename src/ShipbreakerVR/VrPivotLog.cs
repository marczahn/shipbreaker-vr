using UnityEngine;
using UnityEngine.XR;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release: where the left hand really turns when it tilts to roll
    // while flying with VTOL, to set the thrust's anchor (VrInput.WristBehindGrip, 8 cm behind the grip so far) from Raik's
    // own movements. While the trigger holds the thrust and the controller turns fast, the axis it turns about is found
    // from its velocity v and angular velocity w: its point nearest the controller lies at w x v / |w|^2. Logged in the
    // grip pose's own axes, averaged, every few seconds. The runtime may give the angular velocity in tracking space (A)
    // or in the controller's axes (B): both are logged, the steadier one is right.
    internal static class VrPivotLog
    {
        // Only turns faster than this count, in radians per second: slow ones carry the arm's drift.
        private const float LeastSpin = 1.5f;
        private const float Every = 5f;
        private const int MostLogs = 40;

        private class Sum
        {
            public int Count;
            public Vector3 Total;
            public Vector3 Squares;
            public Vector3 Axis;

            public void Add(Vector3 point, Vector3 axis)
            {
                Count++;
                Total += point;
                Squares += Vector3.Scale(point, point);
                // The axis either way round counts as one.
                Axis += Vector3.Dot(axis, Axis) < 0f ? -axis : axis;
            }

            public string Describe()
            {
                if (Count == 0) return "none";
                var mean = Total / Count;
                var spread = Squares / Count - Vector3.Scale(mean, mean);
                spread = new Vector3(Mathf.Sqrt(Mathf.Max(spread.x, 0f)), Mathf.Sqrt(Mathf.Max(spread.y, 0f)), Mathf.Sqrt(Mathf.Max(spread.z, 0f)));
                var axis = Axis.normalized;
                return $"({mean.x * 100f:0.0}, {mean.y * 100f:0.0}, {mean.z * 100f:0.0}) cm, spread ({spread.x * 100f:0.0}, {spread.y * 100f:0.0}, {spread.z * 100f:0.0}), axis ({axis.x:0.00}, {axis.y:0.00}, {axis.z:0.00})";
            }
        }

        private static Sum trackingSpace = new Sum();
        private static Sum ownAxes = new Sum();
        private static float nextLog;
        private static int logs;

        // From VrFrame, once per frame.
        public static void Update()
        {
            if (!VrXr.IsRunning || logs >= MostLogs || VrSettings.ControlScheme.Value != VrControls.Scheme.Vtol || !VrControls.Holding) return;
            var device = VrInput.Left.Device;
            if (!device.isValid
                || !device.TryGetFeatureValue(CommonUsages.deviceRotation, out var rotation)
                || !device.TryGetFeatureValue(CommonUsages.deviceVelocity, out var velocity)
                || !device.TryGetFeatureValue(CommonUsages.deviceAngularVelocity, out var spin)) return;
            if (spin.magnitude < LeastSpin) return;
            var back = Quaternion.Inverse(rotation);
            // A: the angular velocity in tracking space, as the velocity.
            var pointA = Vector3.Cross(spin, velocity) / spin.sqrMagnitude;
            trackingSpace.Add(back * pointA, (back * spin).normalized);
            // B: the angular velocity in the controller's own axes.
            var spinB = rotation * spin;
            var pointB = Vector3.Cross(spinB, velocity) / spinB.sqrMagnitude;
            ownAxes.Add(back * pointB, spin.normalized);
            if (Time.unscaledTime < nextLog) return;
            nextLog = Time.unscaledTime + Every;
            if (trackingSpace.Count < 10) return;
            logs++;
            Plugin.Log.LogInfo($"Pivot left hand ({trackingSpace.Count} samples, in the grip pose's axes; thrust anchor 1, -4, -3 cm): "
                + $"A {trackingSpace.Describe()}; B {ownAxes.Describe()}");
            trackingSpace = new Sum();
            ownAxes = new Sum();
        }
    }
}
