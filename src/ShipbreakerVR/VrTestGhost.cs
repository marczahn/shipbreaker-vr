using System.Collections.Generic;
using BBI.Unity.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // Test scripts (ghost left|right X Y Z P Y R [HP HR], VrTestScript), for the trailer (the actor, 2026-11-24): where
    // Raik should put his real hand before a take, so that a held hand (left|right hold) has hardly any way to go when it
    // is released. Drawn in the eye the take counter uses (VrTrailerCounter.Eye, the one OBS does not record), on top of
    // everything.
    // Raik, 2026-11-30: the target outline could not be seen. Fixed to the head it sat 60 cm below the eyes, 73 degrees
    // below the look, and moved along when he looked down. Now it is drawn for a head turned as when the pose was taken
    // (HeadPitch, HeadRoll; only the heading follows the real head, turned about a neck 10 cm below and 8 cm behind the
    // eyes), so it stays where the hand belongs while he looks down at it.
    // Raik, 2026-11-30: better the cutter's outline, as he sees the cutter itself in front of him in that pose. With the
    // cutter in the right hand the ghost is the cutter: its parts (as they hang on the real controller this frame, kept
    // when it is put away) see-through at the target pose; else a wire controller (cyan) and one at the real controller
    // (white), joined by a line.
    // Raik via the actor, 2026-11-30: it never turned green, as green was checked against the real head while the ghost
    // was drawn for the head as it was. Now two checks, each logged on and off:
    // - the look: the real head within LookTurn degrees of the head as it was (its heading follows anyway); shown as the
    //   recording frame's middle mark (square and wings) in turquoise where the recorded middle should be
    //   (VrTrailerOverlay.DrawMiddleMark), Raik lays his own middle mark on it;
    // - the hand: the real controller against the drawn ghost, both in the real head's axes, within Near and Turn.
    // "is on the ghost" (the script waits for it, then holds the hand relative to the head) only with both. The box
    // round the cutter is gone (the log gave 1.1 m round its one part).
    internal static class VrTestGhost
    {
        static VrTestGhost() => VrSession.OnUnload("test ghost", Release);

        private const float Near = 0.03f;
        private const float Turn = 10f;
        private const float LookTurn = 2f;
        private static readonly Color Ghost = new Color(0.2f, 0.95f, 1f, 0.9f);
        private static readonly Color Real = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color Met = new Color(0.25f, 1f, 0.3f, 1f);

        public static VrTestXr.Device Hand = VrTestXr.Device.Right;
        public static VrTestXr.Pose? Target;
        // The head's pitch and roll when the pose was taken (degrees, as poses.csv's head_p and head_r).
        public static float HeadPitch, HeadRoll;
        private static readonly Vector3 EyesFromNeck = new Vector3(0f, 0.10f, 0.08f);

        // The cutter's parts relative to the real controller's grip, as last seen in the hand.
        private struct Part
        {
            public Mesh Mesh;
            public int Subs;
            public Matrix4x4 FromGrip;
            public string Name;
        }

        private static readonly List<Part> Cutter = new List<Part>();
        private static Material fill, fillMet;
        private static bool cutterLogged;

        private static Mesh mesh;
        private static Material material;
        private static bool wasMet, wasLook, wasHand;
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Indices = new List<int>();

        // A controller's outline in its grip's axes: a box around the hand's hold and a line where it points.
        private static readonly Vector3 BoxMin = new Vector3(-0.025f, -0.035f, -0.06f);
        private static readonly Vector3 BoxMax = new Vector3(0.025f, 0.035f, 0.08f);

        // From VrUi.Draw with the eye's view and projection set on cmd; eyeView: that eye's view matrix.
        public static void Draw(CommandBuffer cmd, int drawnEye, Matrix4x4 eyeView)
        {
            if (!Target.HasValue || drawnEye != VrTrailerCounter.Eye) return;
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null) return;
            var head = VrTestXr.GetReported(0);
            var grip = VrTestXr.GetReported((int)Hand);
            VrTestXr.Pose? real = head.HasValue && grip.HasValue ? VrTestXr.Relative(head.Value, grip.Value) : (VrTestXr.Pose?)null;
            var target = Target.Value;
            var view = vr.Camera.transform;

            // The head as it was (its heading from the real one), and the target pose for it in the real head's axes.
            var up = view.parent != null ? view.parent.up : Vector3.up;
            var flat = Vector3.ProjectOnPlane(view.forward, up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(-view.up, up);
            var was = Quaternion.LookRotation(flat.normalized, up) * Quaternion.Euler(HeadPitch, 0f, HeadRoll);
            var toHead = Quaternion.Inverse(view.rotation) * was;
            var eyesMoved = toHead * EyesFromNeck - EyesFromNeck;
            var shown = new VrTestXr.Pose(eyesMoved + toHead * target.Position, toHead * target.Rotation);

            var side = Hand == VrTestXr.Device.Left ? "left" : "right";
            var lookOff = Quaternion.Angle(view.rotation, was);
            var lookOn = lookOff <= LookTurn;
            if (lookOn != wasLook)
                Plugin.Log.LogInfo($"Test ghost: the look {(lookOn ? "is on" : "left")} the head as it was ({lookOff:0.0} degrees)");
            wasLook = lookOn;
            var handOn = false;
            if (real.HasValue)
            {
                var distance = Vector3.Distance(real.Value.Position, shown.Position);
                var angle = Quaternion.Angle(real.Value.Rotation, shown.Rotation);
                handOn = distance <= Near && angle <= Turn;
                if (handOn != wasHand)
                    Plugin.Log.LogInfo($"Test ghost: the {side} hand {(handOn ? "is on" : "left")} the drawn ghost ({distance * 100f:0.0} cm, {angle:0} degrees)");
            }
            wasHand = handOn;
            var met = lookOn && handOn;
            if (met != wasMet)
                Plugin.Log.LogInfo($"Test ghost: the {side} controller {(met ? "is on" : "left")} the ghost (look {lookOff:0.0} degrees off, hand {(handOn ? "on" : "off")})");
            wasMet = met;

            Vertices.Clear();
            Colors.Clear();
            Indices.Clear();
            var headToWorld = Matrix4x4.TRS(view.position, view.rotation, Vector3.one * VrCamera.WorldScale);
            if (real.HasValue) TakeCutter(headToWorld * Matrix4x4.TRS(real.Value.Position, real.Value.Rotation, Vector3.one));
            var asCutter = Cutter.Count > 0;
            if (!asCutter) Outline(shown, handOn ? Met : Ghost);
            if (real.HasValue)
            {
                if (!asCutter) Outline(real.Value, handOn ? Met : Real);
                Line(real.Value.Position, shown.Position, handOn ? Met : Ghost);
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
            cmd.DrawMesh(mesh, headToWorld, material, 0, 0);
            if (asCutter)
            {
                if (fill == null) fill = VrUtil.OverlayMaterial(new Color(Ghost.r, Ghost.g, Ghost.b, 0.3f));
                if (fillMet == null) fillMet = VrUtil.OverlayMaterial(new Color(Met.r, Met.g, Met.b, 0.3f));
                var ghostGrip = headToWorld * Matrix4x4.TRS(shown.Position, shown.Rotation, Vector3.one);
                foreach (var part in Cutter)
                    for (var sub = 0; sub < part.Subs; sub++) cmd.DrawMesh(part.Mesh, ghostGrip * part.FromGrip, handOn ? fillMet : fill, sub, 0);
            }
            // Where the recorded picture's middle should be for the head as it was: the frame's middle mark, turquoise.
            VrTrailerOverlay.DrawMiddleMark(cmd, (Vector3)eyeView.inverse.GetColumn(3), was * Quaternion.Inverse(view.rotation), lookOn ? Met : Ghost);
        }

        // The cutter's parts in the right hand, relative to the real grip (in the world); kept when it is not in the hand.
        private static void TakeCutter(Matrix4x4 gripToWorld)
        {
            if (Hand != VrTestXr.Device.Right || VrToolModels.Equipped != EquipmentController.Equipment.CuttingTool) return;
            var point = VrToolModels.EquipmentPoint;
            if (point == null) return;
            var toGrip = gripToWorld.inverse;
            Cutter.Clear();
            foreach (var renderer in point.GetComponentsInChildren<Renderer>())
            {
                if (!renderer.enabled) continue;
                Mesh shape = null;
                if (renderer is MeshRenderer)
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    shape = filter != null ? filter.sharedMesh : null;
                }
                else if (renderer is SkinnedMeshRenderer skinned) shape = skinned.sharedMesh;
                if (shape == null) continue;
                var fromGrip = toGrip * renderer.transform.localToWorldMatrix;
                Cutter.Add(new Part
                {
                    Mesh = shape,
                    Subs = shape.subMeshCount,
                    FromGrip = fromGrip,
                    Name = $"'{renderer.name}' ({renderer.GetType().Name}, mesh '{shape.name}', bounds {shape.bounds.size}, scale {renderer.transform.lossyScale}, at {(Vector3)fromGrip.GetColumn(3)} from the grip)",
                });
            }
            if (!cutterLogged && Cutter.Count > 0)
            {
                cutterLogged = true;
                Plugin.Log.LogInfo($"Test ghost: the cutter as the ghost, {Cutter.Count} part(s): {string.Join("; ", Cutter.ConvertAll(c => c.Name))}");
            }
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
            if (fill != null) Object.Destroy(fill);
            if (fillMet != null) Object.Destroy(fillMet);
            mesh = null;
            material = null;
            fill = fillMet = null;
            Cutter.Clear();
            cutterLogged = false;
            wasMet = wasLook = wasHand = false;
        }
    }
}
