using BBI.Unity.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // Four small triangles around the grapple's laser dot while it points at a part fixed to something larger that the
    // grapple can tear off, a fuel tank on a ship's wall (Raik, 2026-12-03), as the Stinger's dots circle what it can cut
    // (VrStingerDots); on anything else the laser is as it was. What the grapple can take at all, as the game's reticle
    // checks it (GrappleCrosshairController.Update): the collider's layer in the reticle's HookableLayerMask, within the
    // grapple's MaxDistance (here from where the laser starts, as the grapple aims from the hand). Then whether it is held
    // by a joint the grapple breaks, as the game checks when it pulls (GrapplingHook, its pull and its push): the
    // collider's StructurePart has a BreakableJointComponent breakable by GrappleThrow
    // (StructureHelpers.TryGetBreakableJointComponent) whose mass to break off is not above the grapple's MaxMass.
    // That costs a look into the part's entity, so it is asked again only for another collider or every Recheck seconds.
    // The triangles lie flat on the surface the laser meets, a little above it, as the Stinger's dots and the tether
    // ring do (Raik: "projected", not facing the eye), on the diagonals of the grapple's own up and right laid onto the
    // surface (at 45 degrees as the hand holds it), each pointing at the dot. They pulse in two pictures: a little out,
    // then a little nearer the dot.
    // Not in the tether mode (it has its ring), not in the magnet mode, not while the grapple holds something.
    internal static class VrGrappleMarks
    {
        // In units of the dot's radius (VrAim's glow), so they keep their size to it near and far. Raik, 2026-12-04:
        // first about a sixth larger (Size 1.05, Out 3.05, In 2.2), then twice that ("clearer"): Size 2.1, the tips as
        // near the dot as before (0.85 out of the pulse kept), so their middles move out by half the growth.
        public const float Out = 3.6f;
        public const float In = 2.75f;
        public const float Size = 2.1f;
        // Pictures a second (out and in each count as one).
        public const float Pictures = 4f;

        // Above the surface, so they do not sink into it (meters, times the world's scale), as the Stinger's dots.
        private const float Lift = 0.004f;
        private const float Recheck = 0.25f;

        private static Mesh mesh;
        private static Collider checkedCollider;
        private static bool checkedBreaks;
        private static float nextCheck;
        private static int logs;

        // Whether the grapple can take what the laser meets: its layer and its distance, as the game's reticle checks.
        public static bool Takes(Collider collider, Vector3 from, Vector3 at)
        {
            if (collider == null) return false;
            var gun = GameRefs.Gun;
            if (gun == null || gun.CurrentGunMode != GunController.GunMode.Grapple) return false;
            var hook = GameRefs.Grapple;
            if (hook == null || hook.GrappledRigidbody != null) return false;
            var mask = VrCrosshair.HookableMask;
            if ((mask & (1 << collider.gameObject.layer)) == 0) return false;
            if (Vector3.Distance(from, at) > hook.MaxDistance) return false;
            return TornOff(collider, hook);
        }

        // Whether the grapple can tear that part off what it is fixed to.
        private static bool TornOff(Collider collider, GrapplingHook hook)
        {
            if (collider == checkedCollider && Time.unscaledTime < nextCheck) return checkedBreaks;
            checkedCollider = collider;
            nextCheck = Time.unscaledTime + Recheck;
            checkedBreaks = false;
            if (!collider.TryGetComponent<StructurePart>(out var part)) return false;
            if (!StructureHelpers.TryGetBreakableJointComponent(part, BreakableJointComponent.ForceAppliedBy.GrappleThrow, out var joint) || joint == null) return false;
            var mass = joint.GetMassOfBreakable();
            checkedBreaks = mass <= hook.MaxMass;
            if (logs++ < 20) Plugin.Log.LogInfo($"Grapple marks: '{collider.name}' is fixed by a joint the grapple breaks, {mass:0} kg to tear off (grapple up to {hook.MaxMass:0} kg): {(checkedBreaks ? "marked" : "too heavy")}");
            return checkedBreaks;
        }

        // Whether this picture has the triangles pulled in towards the dot.
        public static bool PulledIn(float time) => Mathf.FloorToInt(time * Pictures) % 2 == 1;

        // The four triangles' middles around the dot (in units of the dot's radius) on the diagonals of right and up.
        public static Vector3[] Places(Vector3 right, Vector3 up, float spread)
        {
            var a = (right + up).normalized * spread;
            var b = (right - up).normalized * spread;
            return new[] { a, b, -a, -b };
        }

        public static void Draw(CommandBuffer cmd, Vector3 eye, Vector3 dot, Vector3 normal, float radius, Vector3 up, Material material)
        {
            var toEye = eye - dot;
            if (toEye.sqrMagnitude <= 1e-4f) return;
            if (mesh == null) mesh = Triangle();
            // The surface's normal, on the side of the eye; without one, towards the eye.
            var facing = normal.sqrMagnitude > 1e-6f ? normal.normalized : toEye.normalized;
            if (Vector3.Dot(facing, toEye) < 0f) facing = -facing;
            // The grapple's up, laid onto the surface; without one, the world's.
            var upOnPlane = Vector3.ProjectOnPlane(up, facing);
            if (upOnPlane.sqrMagnitude < 1e-6f) upOnPlane = Vector3.ProjectOnPlane(Vector3.up, facing);
            if (upOnPlane.sqrMagnitude < 1e-6f) upOnPlane = Vector3.ProjectOnPlane(Vector3.forward, facing);
            upOnPlane.Normalize();
            var right = Vector3.Cross(upOnPlane, facing);
            var middle = dot + facing * (Lift * VrCamera.WorldScale);
            var spread = PulledIn(Time.unscaledTime) ? In : Out;
            foreach (var place in Places(right, upOnPlane, spread))
            {
                // The triangle's tip (its local +y) points at the dot.
                var inward = -place.normalized;
                var matrix = Matrix4x4.TRS(middle + place * radius, Quaternion.LookRotation(-facing, inward), Vector3.one * (Size * radius));
                cmd.DrawMesh(mesh, matrix, material, 0, 0);
            }
        }

        // A flat triangle of height 1 around its middle, its tip along +y, facing along z.
        private static Mesh Triangle()
        {
            var triangle = new Mesh { name = "ShipbreakerVR Grapple Mark" };
            triangle.vertices = new[] { new Vector3(0f, 0.5f, 0f), new Vector3(0.45f, -0.5f, 0f), new Vector3(-0.45f, -0.5f, 0f) };
            triangle.colors = new[] { Color.white, Color.white, Color.white };
            triangle.triangles = new[] { 0, 1, 2, 0, 2, 1 };
            return triangle;
        }

        public static void Release()
        {
            checkedCollider = null;
            if (mesh != null) Object.Destroy(mesh);
            mesh = null;
        }
    }
}
