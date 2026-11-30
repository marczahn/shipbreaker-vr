using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // Test scripts (ghost left|right X Y Z P Y R, VrTestScript), for the trailer (the actor, 2026-11-24): where Raik should
    // put his real hand before a take, so that a held hand (left|right hold) has hardly any way to go when it is
    // released. A wire outline of a controller at the given grip pose relative to the head (cyan) and one at the real
    // controller (white), joined by a line; both turn green once they meet within Near and Turn. Drawn in the eye the
    // take counter uses (VrTrailerCounter.Eye, the one OBS does not record), on top of everything.
    // Raik, 2026-11-30: the target outline could not be seen. Fixed to the head it sat 60 cm below the eyes, 73 degrees
    // below the look, and moved along when he looked down. Now it is drawn for a head turned as when the pose was taken
    // (HeadPitch, HeadRoll; only the heading follows the real head, turned about a neck 10 cm below and 8 cm behind the
    // eyes), so it stays where the hand belongs while he looks down at it; a small cross shows where to look then
    // (when the head is turned as it was, the cross is in the middle of the view). Green still only in the real pose
    // relative to the real head, as the hold takes it.
    internal static class VrTestGhost
    {
        static VrTestGhost() => VrSession.OnUnload("test ghost", Release);

        private const float Near = 0.02f;
        private const float Turn = 8f;
        private static readonly Color Ghost = new Color(0.2f, 0.95f, 1f, 0.9f);
        private static readonly Color Real = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color Met = new Color(0.25f, 1f, 0.3f, 1f);

        public static VrTestXr.Device Hand = VrTestXr.Device.Right;
        public static VrTestXr.Pose? Target;
        // The head's pitch and roll when the pose was taken (degrees, as poses.csv's head_p and head_r).
        public static float HeadPitch, HeadRoll;
        private static readonly Vector3 EyesFromNeck = new Vector3(0f, 0.10f, 0.08f);

        private static Mesh mesh;
        private static Material material;
        private static bool wasMet;
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Indices = new List<int>();

        // A controller's outline in its grip's axes: a box around the hand's hold and a line where it points.
        private static readonly Vector3 BoxMin = new Vector3(-0.025f, -0.035f, -0.06f);
        private static readonly Vector3 BoxMax = new Vector3(0.025f, 0.035f, 0.08f);

        // From VrUi.Draw with the eye's view and projection set on cmd.
        public static void Draw(CommandBuffer cmd, int drawnEye)
        {
            if (!Target.HasValue || drawnEye != VrTrailerCounter.Eye) return;
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null) return;
            var head = VrTestXr.GetReported(0);
            var grip = VrTestXr.GetReported((int)Hand);
            VrTestXr.Pose? real = head.HasValue && grip.HasValue ? VrTestXr.Relative(head.Value, grip.Value) : (VrTestXr.Pose?)null;
            var target = Target.Value;
            var view = vr.Camera.transform;
            var met = false;
            if (real.HasValue)
            {
                var distance = Vector3.Distance(real.Value.Position, target.Position);
                var angle = Quaternion.Angle(real.Value.Rotation, target.Rotation);
                met = distance <= Near && angle <= Turn;
                if (met != wasMet)
                    Plugin.Log.LogInfo($"Test ghost: the {(Hand == VrTestXr.Device.Left ? "left" : "right")} controller {(met ? "is on" : "left")} the ghost ({distance * 100f:0.0} cm, {angle:0} degrees)");
            }
            wasMet = met;

            Vertices.Clear();
            Colors.Clear();
            Indices.Clear();
            // The head as it was (its heading from the real one) in the real head's axes.
            var up = view.parent != null ? view.parent.up : Vector3.up;
            var flat = Vector3.ProjectOnPlane(view.forward, up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(-view.up, up);
            var was = Quaternion.LookRotation(flat.normalized, up) * Quaternion.Euler(HeadPitch, 0f, HeadRoll);
            var toHead = Quaternion.Inverse(view.rotation) * was;
            var eyesMoved = toHead * EyesFromNeck - EyesFromNeck;
            var shown = new VrTestXr.Pose(eyesMoved + toHead * target.Position, toHead * target.Rotation);
            Outline(shown, met ? Met : Ghost);
            // Where to look: a small cross 1 m along the head's look as it was.
            var look = eyesMoved + toHead * Vector3.forward;
            var across = toHead * Vector3.right * 0.03f;
            var upward = toHead * Vector3.up * 0.03f;
            Line(look - across, look + across, met ? Met : Ghost);
            Line(look - upward, look + upward, met ? Met : Ghost);
            if (real.HasValue)
            {
                Outline(real.Value, met ? Met : Real);
                Line(real.Value.Position, shown.Position, met ? Met : Ghost);
            }
            if (mesh == null)
            {
                mesh = new Mesh { name = "ShipbreakerVR Test Ghost", hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
            }
            mesh.Clear();
            mesh.SetVertices(Vertices);
            mesh.SetColors(Colors);
            mesh.SetIndices(Indices, MeshTopology.Lines, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
            if (material == null) material = VrUtil.OverlayMaterial();
            // Poses relative to the head, drawn at the VR camera (the head in the world), at the world's scale.
            cmd.DrawMesh(mesh, Matrix4x4.TRS(view.position, view.rotation, Vector3.one * VrCamera.WorldScale), material, 0, 0);
        }

        private static void Outline(VrTestXr.Pose pose, Color color)
        {
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++)
            {
                var local = new Vector3((i & 1) == 0 ? BoxMin.x : BoxMax.x, (i & 2) == 0 ? BoxMin.y : BoxMax.y, (i & 4) == 0 ? BoxMin.z : BoxMax.z);
                corners[i] = pose.Position + pose.Rotation * local;
            }
            int[] edges = { 0, 1, 2, 3, 4, 5, 6, 7, 0, 2, 1, 3, 4, 6, 5, 7, 0, 4, 1, 5, 2, 6, 3, 7 };
            for (var i = 0; i < edges.Length; i += 2) Line(corners[edges[i]], corners[edges[i + 1]], color);
            // Where it points, and which way is up.
            Line(pose.Position + pose.Rotation * new Vector3(0f, 0f, BoxMax.z), pose.Position + pose.Rotation * new Vector3(0f, 0f, 0.2f), color);
            Line(pose.Position + pose.Rotation * new Vector3(0f, BoxMax.y, 0f), pose.Position + pose.Rotation * new Vector3(0f, 0.08f, 0f), color);
        }

        private static void Line(Vector3 a, Vector3 b, Color color)
        {
            Indices.Add(Vertices.Count);
            Vertices.Add(a);
            Colors.Add(color);
            Indices.Add(Vertices.Count);
            Vertices.Add(b);
            Colors.Add(color);
        }

        private static void Release()
        {
            if (mesh != null) Object.Destroy(mesh);
            if (material != null) Object.Destroy(material);
            mesh = null;
            material = null;
        }
    }
}
