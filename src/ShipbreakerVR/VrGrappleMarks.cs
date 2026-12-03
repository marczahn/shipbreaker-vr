using BBI.Unity.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // Four small triangles around the grapple's laser dot while it points at something the grapple can take (Raik,
    // 2026-12-03), as the Stinger's dots circle what it can cut (VrStingerDots): the game's grapple reticle closes its
    // grips on such a part, but that reticle sits in the middle of the view and is hidden (VrCrosshair). The game's own
    // check (GrappleCrosshairController.Update): the collider's layer is in the reticle's HookableLayerMask and it is
    // within the grapple's MaxDistance; here measured from where the laser starts, as the grapple aims from the hand.
    // The triangles sit on the diagonals of the grapple's own up and right (at 45 degrees as the hand holds it), facing
    // the eye, each pointing at the dot. They pulse in two pictures: a little out, then a little nearer the dot.
    // Not in the tether mode (it has its ring), not in the magnet mode, not while the grapple holds something.
    internal static class VrGrappleMarks
    {
        // In units of the dot's radius (VrAim's glow), so they keep their size to it near and far.
        public const float Out = 2.6f;
        public const float In = 1.9f;
        public const float Size = 0.9f;
        // Pictures a second (out and in each count as one).
        public const float Pictures = 4f;

        private static Mesh mesh;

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
            return Vector3.Distance(from, at) <= hook.MaxDistance;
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

        public static void Draw(CommandBuffer cmd, Vector3 eye, Vector3 dot, float radius, Vector3 up, Material material)
        {
            var toEye = eye - dot;
            if (toEye.sqrMagnitude <= 1e-4f) return;
            if (mesh == null) mesh = Triangle();
            var facing = toEye.normalized;
            // The grapple's up, laid into the plane facing the eye; without one, the world's.
            var upOnPlane = Vector3.ProjectOnPlane(up, facing);
            if (upOnPlane.sqrMagnitude < 1e-6f) upOnPlane = Vector3.ProjectOnPlane(Vector3.up, facing);
            if (upOnPlane.sqrMagnitude < 1e-6f) upOnPlane = Vector3.ProjectOnPlane(Vector3.forward, facing);
            upOnPlane.Normalize();
            var right = Vector3.Cross(upOnPlane, facing);
            // A little towards the eye, as the dot is (VrAim.DrawDisc).
            var middle = dot + toEye * VrAim.DotLiftShare;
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
            if (mesh != null) Object.Destroy(mesh);
            mesh = null;
        }
    }
}
