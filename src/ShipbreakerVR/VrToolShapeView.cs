using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release (Raik, 2026-11-11): the collision shapes, the fourth view of
    // VrEdgeView, drawn in the world as lines, seen through everything, so they can be held against the models.
    // The grapple: its housing as VrToolCollide uses it (VrShapeField: the outline of its cells, cyan), the four claws as
    // capsules (yellow). The cutter: the boxes it meets walls with (cyan) and the ball along it it meets the other arm with
    // (yellow). A mine in the hand: the game's colliders on it (cyan); the mod gives it no shape of its own. Both arms with
    // hand and fingers as the capsules they push parts with (VrArmPush) and the tool meets (magenta), and where the other
    // arm last met the tool with the way the tool was turned (red).
    internal static class VrToolShapeView
    {
        private static readonly Color HousingColor = new Color(0.2f, 0.9f, 1f, 0.8f);
        private static readonly Color ClawColor = new Color(1f, 0.9f, 0.2f, 0.9f);
        private static readonly Color ArmColor = new Color(1f, 0.3f, 1f, 0.8f);
        private static readonly Color ContactColor = new Color(1f, 0.15f, 0.1f, 1f);
        // Test (Raik, 2026-11-14): the hand as it collides with surfaces (VrHands.TryGetHandShape, VrHandShape): finger and
        // thumb bones as capsules, the palm as a box.
        private static readonly Color HandColor = new Color(0.3f, 1f, 0.3f, 0.9f);
        private const int RingPoints = 12;
        private const int ContactFrames = 30;

        private static Material housingMaterial, clawMaterial, armMaterial, contactMaterial, handMaterial;
        private static readonly List<Vector3> ShapeFrom = new List<Vector3>();
        private static readonly List<Vector3> ShapeTo = new List<Vector3>();
        private static readonly List<float> ShapeRadius = new List<float>();
        private static readonly List<Vector3> BoxCenter = new List<Vector3>();
        private static readonly List<Quaternion> BoxTurn = new List<Quaternion>();
        private static readonly List<Vector3> BoxHalf = new List<Vector3>();
        private static bool handLogged;
        private static Mesh housingMesh, liveMesh;
        private static VrShapeField housingOf;
        private static int liveFrame = -1;
        private static bool logged;
        private static readonly List<Vector3> Points = new List<Vector3>();
        private static readonly List<int>[] Lines = { new List<int>(), new List<int>(), new List<int>(), new List<int>(), new List<int>() };
        // As VrArmPush: the arm's and hand's radius and the fingers past the knuckles, in meters at world scale 1.
        private const float ArmRadius = 0.05f;
        private const float HandRadius = 0.05f;
        private const float Fingers = 0.08f;
        private static readonly HashSet<Collider> MineColliders = new HashSet<Collider>();
        private static bool mineLogged;

        // From our UI pass for each eye (VrUiPass), after the laser.
        public static void Draw(CustomPassContext context, Camera vrCamera)
        {
            if (vrCamera == null || context.hdCamera.camera != vrCamera) return;
            if (VrEdgeView.Mode != VrEdgeView.View.Collision) return;
            var tool = VrToolModels.Equipped;
            var posed = VrToolCollide.ToolPose(out var pivot, out var rotation);
            if (housingMaterial == null)
            {
                housingMaterial = VrUtil.OverlayMaterial(HousingColor);
                clawMaterial = VrUtil.OverlayMaterial(ClawColor);
                armMaterial = VrUtil.OverlayMaterial(ArmColor);
                contactMaterial = VrUtil.OverlayMaterial(ContactColor);
                handMaterial = VrUtil.OverlayMaterial(HandColor);
            }
            var grapple = posed && tool == BBI.Unity.Game.EquipmentController.Equipment.GrappleHook;
            var field = grapple ? VrToolCollide.grappleField : null;
            if (grapple && field != housingOf) BuildHousing(field);
            if (liveFrame != Time.frameCount) BuildLive(tool, posed, pivot, rotation);

            VrUi.GetEye(context.hdCamera, out var view, out var proj);
            var cmd = context.cmd;
            cmd.SetRenderTarget(context.cameraColorBuffer, context.cameraDepthBuffer, 0, CubemapFace.Unknown, -1);
            cmd.SetViewport(new Rect(0, 0, context.hdCamera.actualWidth, context.hdCamera.actualHeight));
            cmd.SetViewProjectionMatrices(view, proj);
            if (grapple && housingMesh != null) cmd.DrawMesh(housingMesh, Matrix4x4.TRS(pivot, rotation, Vector3.one), housingMaterial, 0, 0);
            cmd.DrawMesh(liveMesh, Matrix4x4.identity, clawMaterial, 0, 0);
            cmd.DrawMesh(liveMesh, Matrix4x4.identity, armMaterial, 1, 0);
            cmd.DrawMesh(liveMesh, Matrix4x4.identity, contactMaterial, 2, 0);
            cmd.DrawMesh(liveMesh, Matrix4x4.identity, housingMaterial, 3, 0);
            cmd.DrawMesh(liveMesh, Matrix4x4.identity, handMaterial, 4, 0);
            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            context.renderContext.SetupCameraProperties(context.hdCamera.camera, true);
        }

        // The outline of the housing's cells: each edge of a cell's open face where the face beside it does not go on flat.
        private static void BuildHousing(VrShapeField field)
        {
            housingOf = field;
            if (housingMesh != null) Object.Destroy(housingMesh);
            housingMesh = null;
            if (field == null) return;
            var points = new List<Vector3>();
            var lines = new List<int>();
            var size = field.Size;
            var axes = new[] { new Vector3Int(1, 0, 0), new Vector3Int(0, 1, 0), new Vector3Int(0, 0, 1) };
            for (var x = 0; x < size.x; x++)
                for (var y = 0; y < size.y; y++)
                    for (var z = 0; z < size.z; z++)
                    {
                        if (!field.Solid(x, y, z)) continue;
                        var c = new Vector3Int(x, y, z);
                        for (var a = 0; a < 3; a++)
                            for (var sign = -1; sign <= 1; sign += 2)
                            {
                                var n = axes[a] * sign;
                                if (Solid(field, c + n)) continue;
                                // The face's two other axes, each way along them.
                                for (var b = 0; b < 3; b++)
                                {
                                    if (b == a) continue;
                                    for (var side = -1; side <= 1; side += 2)
                                    {
                                        var d = axes[b] * side;
                                        if (Solid(field, c + d) && !Solid(field, c + d + n)) continue;
                                        // The edge: on the face (a, sign), at the side (b, side), along the third axis.
                                        var e = 3 - a - b;
                                        var corner = Vector3.zero;
                                        corner[a] = sign > 0 ? 1f : 0f;
                                        corner[b] = side > 0 ? 1f : 0f;
                                        var end = corner;
                                        end[e] = 1f;
                                        lines.Add(points.Count);
                                        points.Add(field.Origin + (new Vector3(x, y, z) + corner) * field.Cell);
                                        lines.Add(points.Count);
                                        points.Add(field.Origin + (new Vector3(x, y, z) + end) * field.Cell);
                                    }
                                }
                            }
                    }
            housingMesh = new Mesh { name = "ShipbreakerVR Grapple Shape", indexFormat = IndexFormat.UInt32 };
            housingMesh.SetVertices(points);
            housingMesh.SetIndices(lines, MeshTopology.Lines, 0);
            if (!logged)
            {
                logged = true;
                Plugin.Log.LogInfo($"Tool shape view: grapple housing drawn with {lines.Count / 2} lines");
            }
        }

        private static bool Solid(VrShapeField field, Vector3Int c) => field.Solid(c.x, c.y, c.z);

        // The tool's live parts, both arms and the last contact, in the world, once a frame.
        private static void BuildLive(BBI.Unity.Game.EquipmentController.Equipment tool, bool posed, Vector3 pivot, Quaternion rotation)
        {
            liveFrame = Time.frameCount;
            Points.Clear();
            foreach (var list in Lines) list.Clear();
            var scale = VrCamera.WorldScale;
            if (posed && tool == BBI.Unity.Game.EquipmentController.Equipment.GrappleHook)
                for (var k = 0; k < VrToolCollide.armCapsules; k++)
                {
                    var claw = VrToolCollide.ArmCapsules[k];
                    Capsule(Lines[0], pivot + rotation * claw.A, pivot + rotation * claw.B, claw.Radius);
                }
            if (posed && tool == BBI.Unity.Game.EquipmentController.Equipment.CuttingTool)
            {
                var boxes = VrToolCollide.ViewBoxes(tool);
                if (boxes != null)
                    foreach (var box in boxes) Box(Lines[3], pivot + rotation * box.Center, rotation * box.Turn, box.Half);
                var forward = rotation * Vector3.forward;
                var length = VrToolCollide.ViewLength(pivot, rotation);
                var from = pivot + forward * (VrToolCollide.ViewFromGrip * scale);
                if (length > VrToolCollide.ViewFromGrip * scale)
                    Capsule(Lines[0], from, pivot + forward * length, VrToolCollide.ViewRadius * scale);
            }
            if (tool == BBI.Unity.Game.EquipmentController.Equipment.DemoCharge) Mine();
            // Both arms: shoulder to elbow to wrist (magenta), as they push parts (VrArmPush) and meet the tool. The hand as
            // it meets surfaces (green): each finger and thumb bone, the palm's box. VrArmPush still pushes loose parts with
            // a tube from the wrist past the knuckles; it is left out here, it would hide the hand.
            foreach (var left in new[] { true, false })
            {
                if (!VrHands.TryGetArm(left, out var shoulder, out var elbow, out var wrist, out _)) continue;
                Capsule(Lines[1], shoulder, elbow, ArmRadius * scale);
                Capsule(Lines[1], elbow, wrist, ArmRadius * scale);
                ShapeFrom.Clear();
                ShapeTo.Clear();
                ShapeRadius.Clear();
                if (!VrHands.TryGetHandShape(left, ShapeFrom, ShapeTo, ShapeRadius, BoxCenter, BoxTurn, BoxHalf)) continue;
                for (var i = 0; i < ShapeFrom.Count; i++) Capsule(Lines[4], ShapeFrom[i], ShapeTo[i], ShapeRadius[i], 8);
                for (var b = 0; b < BoxCenter.Count; b++) Box(Lines[4], BoxCenter[b], BoxTurn[b], BoxHalf[b]);
                if (!handLogged)
                {
                    handLogged = true;
                    Plugin.Log.LogInfo($"Collision view: {(left ? "left" : "right")} hand drawn as {ShapeFrom.Count} finger and thumb capsules{(BoxCenter.Count > 0 ? $" and {BoxCenter.Count} palm boxes" : ", no palm box yet")}");
                }
            }
            if (Time.frameCount - VrToolCollide.ContactFrame < ContactFrames)
            {
                var at = VrToolCollide.ContactAt;
                var s = 0.02f * VrCamera.WorldScale;
                Line(Lines[2], at - Vector3.right * s, at + Vector3.right * s);
                Line(Lines[2], at - Vector3.up * s, at + Vector3.up * s);
                Line(Lines[2], at - Vector3.forward * s, at + Vector3.forward * s);
                Line(Lines[2], at, at + VrToolCollide.ContactWay * (0.1f * VrCamera.WorldScale));
            }
            if (liveMesh == null) liveMesh = new Mesh { name = "ShipbreakerVR Collision Shapes", indexFormat = IndexFormat.UInt32 };
            liveMesh.Clear();
            liveMesh.SetVertices(Points);
            liveMesh.subMeshCount = Lines.Length;
            for (var i = 0; i < Lines.Length; i++) liveMesh.SetIndices(Lines[i], MeshTopology.Lines, i, false);
            liveMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
        }

        // The game's colliders on the mine in the hand, on the tool's point (VrToolModels.EquipmentPoint).
        private static void Mine()
        {
            var point = VrToolModels.EquipmentPoint;
            if (point == null) return;
            MineColliders.Clear();
            foreach (var collider in point.GetComponentsInChildren<Collider>()) MineColliders.Add(collider);
            foreach (var collider in MineColliders)
            {
                if (collider is BoxCollider box)
                    Box(Lines[3], box.transform.TransformPoint(box.center), box.transform.rotation, Vector3.Scale(box.size * 0.5f, box.transform.lossyScale));
                else
                {
                    var bounds = collider.bounds;
                    Box(Lines[3], bounds.center, Quaternion.identity, bounds.extents);
                }
            }
            if (!mineLogged)
            {
                mineLogged = true;
                Plugin.Log.LogInfo($"Collision view: the mine in the hand has {MineColliders.Count} collider(s) of the game; the mod gives it no shape of its own");
            }
        }

        private static void Box(List<int> lines, Vector3 center, Quaternion turn, Vector3 half)
        {
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++)
                corners[i] = center + turn * Vector3.Scale(half, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            for (var i = 0; i < 8; i++)
                for (var bit = 1; bit < 8; bit <<= 1)
                    if ((i & bit) == 0) Line(lines, corners[i], corners[i | bit]);
        }

        private static void Line(List<int> lines, Vector3 a, Vector3 b)
        {
            lines.Add(Points.Count);
            Points.Add(a);
            lines.Add(Points.Count);
            Points.Add(b);
        }

        // A capsule as a ring at each end and four lines along it.
        private static void Capsule(List<int> lines, Vector3 a, Vector3 b, float radius) => Capsule(lines, a, b, radius, RingPoints);

        // With rounded ends: a half ring over each end, so a finger's tip shows where it really ends.
        private static void Capsule(List<int> lines, Vector3 a, Vector3 b, float radius, int ring)
        {
            if (ring != RingPoints)
            {
                var axisR = (b - a).sqrMagnitude > 1e-10f ? (b - a).normalized : Vector3.up;
                var sideR = Vector3.Cross(axisR, Mathf.Abs(axisR.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                var otherR = Vector3.Cross(axisR, sideR);
                for (var i = 0; i < ring; i++)
                {
                    float t0 = i * Mathf.PI * 2f / ring, t1 = (i + 1) * Mathf.PI * 2f / ring;
                    var o0 = (sideR * Mathf.Cos(t0) + otherR * Mathf.Sin(t0)) * radius;
                    var o1 = (sideR * Mathf.Cos(t1) + otherR * Mathf.Sin(t1)) * radius;
                    Line(lines, a + o0, a + o1);
                    Line(lines, b + o0, b + o1);
                    if (i % (ring / 4) == 0)
                    {
                        Line(lines, a + o0, b + o0);
                        // The cap over the end: from the ring to the tip along the axis, a quarter circle in two steps.
                        var mid = o0 * 0.7071f + axisR * radius * 0.7071f;
                        Line(lines, b + o0, b + mid);
                        Line(lines, b + mid, b + axisR * radius);
                        var midA = o0 * 0.7071f - axisR * radius * 0.7071f;
                        Line(lines, a + o0, a + midA);
                        Line(lines, a + midA, a - axisR * radius);
                    }
                }
                return;
            }
            var along = b - a;
            var axis = along.sqrMagnitude > 1e-8f ? along.normalized : Vector3.up;
            var side = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var other = Vector3.Cross(axis, side);
            for (var i = 0; i < RingPoints; i++)
            {
                float t0 = i * Mathf.PI * 2f / RingPoints, t1 = (i + 1) * Mathf.PI * 2f / RingPoints;
                var o0 = (side * Mathf.Cos(t0) + other * Mathf.Sin(t0)) * radius;
                var o1 = (side * Mathf.Cos(t1) + other * Mathf.Sin(t1)) * radius;
                Line(lines, a + o0, a + o1);
                Line(lines, b + o0, b + o1);
                if (i % (RingPoints / 4) == 0) Line(lines, a + o0, b + o0);
            }
        }
    }
}
