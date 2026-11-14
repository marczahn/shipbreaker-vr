using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release (Raik, 2026-11-08): what the small floating debris is.
    // The End key, and every hand snapshot (Y and A, VrHandSnapshot), logs what is drawn within Reach of the head: small meshes (with or without collider and rigidbody),
    // particle systems with live particles, and VFX graphs, so we can tell whether the debris could get physics.
    internal static class VrDebrisSurvey
    {
        private const float Reach = 3f;
        private const float Small = 0.2f;

        public static void Update()
        {
            if (Input.GetKeyDown(KeyCode.End)) Survey();
        }

        // Small meshes first by how far off the gaze they lie, so what is right in view comes first.
        public static void Survey()
        {
            var vr = VrCamera.Instance;
            var camera = vr != null ? vr.GameCamera : null;
            if (camera == null) return;
            var head = camera.transform.position;
            var gaze = camera.transform.forward;
            var meshes = new List<(float Off, string Line)>();
            var lines = new List<string>();
            foreach (var renderer in Object.FindObjectsOfType<MeshRenderer>())
            {
                if (!renderer.isVisible) continue;
                var bounds = renderer.bounds;
                if (bounds.size.magnitude > Small || Vector3.Distance(bounds.center, head) > Reach) continue;
                var collider = renderer.GetComponentInParent<Collider>();
                var body = renderer.GetComponentInParent<Rigidbody>();
                var off = Vector3.Angle(gaze, bounds.center - head);
                meshes.Add((off, $"  mesh {bounds.size.magnitude:0.000} m at {Vector3.Distance(bounds.center, head):0.00} m, {off:0}° off the gaze, collider {(collider != null ? collider.GetType().Name : "none")}, "
                    + $"rigidbody {(body != null ? $"{body.mass:0.0} kg{(body.isKinematic ? " kinematic" : "")}" : "none")}, layer {renderer.gameObject.layer}: {Path(renderer.transform)}"));
            }
            lines.AddRange(meshes.OrderBy(m => m.Off).Select(m => m.Line));
            // Particle systems and VFX graphs, by name: the mod does not reference their modules.
            foreach (var (typeName, countName) in new[] { ("UnityEngine.ParticleSystem", "particleCount"), ("UnityEngine.VFX.VisualEffect", "aliveParticleCount") })
            {
                var type = HarmonyLib.AccessTools.TypeByName(typeName);
                var count = type != null ? HarmonyLib.AccessTools.Property(type, countName) : null;
                if (count == null) continue;
                foreach (var found in Object.FindObjectsOfType(type))
                {
                    var effect = (Component)found;
                    var alive = count.GetValue(effect) is int n ? n : 0;
                    var distance = Vector3.Distance(effect.transform.position, head);
                    if (alive > 0 && distance < Reach * 10f)
                        lines.Add($"  {type.Name} {alive} alive at {distance:0.0} m: {Path(effect.transform)}");
                }
            }
            Plugin.Log.LogInfo($"Debris survey within {Reach:0} m (particles {Reach * 10f:0} m), {lines.Count} found:\n{string.Join("\n", lines.Take(120))}");
        }

        private static string Path(Transform part)
        {
            var names = new List<string>();
            for (var t = part; t != null && names.Count < 6; t = t.parent) names.Add(t.name);
            names.Reverse();
            return string.Join("/", names);
        }
    }
}
