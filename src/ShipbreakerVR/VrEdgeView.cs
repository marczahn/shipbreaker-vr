using System.Collections.Generic;
using BBI.Unity.Game;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release. X and B together (or F9) step through four views (Raik,
    // 2026-11-11): none; the edges (the collision shapes the fingers feel around both hands as a wire grid, sharp edges
    // bright, the rest faint, and each finger's probe green where it found a surface, red where it reaches over an edge,
    // VrHands.OverEdges); the grips (below); and the collision shapes of tools, mines and arms (VrToolShapeView).
    // The grip view (Raik, 2026-11-08): around each hand, every control within Reach shows where it can be taken hold of: its trigger volume as a
    // faint box, the game's own hand target (InteractableObject.HandTarget) as a yellow cube, and the grip the mod holds
    // it by (the airlock lever's bar, the nacelle switch's grip, VrLever/VrNacelle.GripSegment) as a bright green line.
    // The point the hand takes hold from shows as a white cube, with a line to the nearest point of a grip: green within
    // the grip's reach, red beyond.
    internal static class VrEdgeView
    {
        public enum View { None, Edges, Grips, Collision }
        public static View Mode { get; private set; } = View.None;
        private static bool On => Mode == View.Edges || Mode == View.Grips;
        private static readonly string[] Names = { "none", "edges for the hand animation", "grip points of hands and switches", "collision shapes" };

        // Colliders this near a hand are shown, edges with an end this near, in meters at world scale 1.
        private const float Reach = 0.3f;
        private const float SharpAngle = 25f;
        // Meshes with more triangles than this show their bounds only.
        private const int MostTriangles = 60000;
        private const int MostLines = 30000;

        private static readonly Color Sharp = new Color(1f, 0.75f, 0.1f, 1f);
        private static readonly Color Faint = new Color(0.55f, 0.7f, 1f, 0.35f);
        private static readonly Color Found = new Color(0.2f, 1f, 0.3f, 1f);
        private static readonly Color Over = new Color(1f, 0.2f, 0.2f, 1f);

        private struct Edge
        {
            public Vector3 A;
            public Vector3 B;
            public bool Sharp;
        }

        private static readonly Dictionary<Mesh, Edge[]> MeshEdges = new Dictionary<Mesh, Edge[]>();
        private static readonly Collider[] Near = new Collider[64];
        private static readonly HashSet<Collider> Seen = new HashSet<Collider>();
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Indices = new List<int>();
        private static readonly List<(Vector3 From, Vector3 To, bool Found)> Probes = new List<(Vector3, Vector3, bool)>();
        private static Mesh lines;
        private static Material material;
        private static int builtFrame = -1;
        private static int logs;

        // From VrFrame, once per frame.
        public static void Update()
        {
            if (!VrXr.IsRunning) return;
            BuzzOut();
            var x = VrInput.Left.Primary;
            var b = VrInput.Right.Secondary;
            var pressed = (x.Down && b.Down && (x.Pressed || b.Pressed)) || Input.GetKeyDown(KeyCode.F9);
            if (!pressed) return;
            Mode = (View)(((int)Mode + 1) % 4);
            Probes.Clear();
            Plugin.Log.LogInfo($"Views: {(int)Mode + 1}. {Names[(int)Mode]}");
            // As many short buzzes as the view's number, so it can be told without looking (one for none).
            Buzzes = (int)Mode + 1;
            nextBuzz = 0f;
        }

        private static int Buzzes;
        private static float nextBuzz;

        // From VrFrame after Update: the view's number as short buzzes, a fifth of a second apart.
        private static void BuzzOut()
        {
            if (Buzzes <= 0 || Time.unscaledTime < nextBuzz) return;
            Buzzes--;
            nextBuzz = Time.unscaledTime + 0.2f;
            VrInput.Left.Buzz(0.4f, 0.06f);
            VrInput.Right.Buzz(0.4f, 0.06f);
        }

        // From VrHands.OverEdges: one finger joint's probe, from outside the surface towards the palm, and whether it hit.
        public static void Probe(Vector3 from, Vector3 to, bool found)
        {
            if (On && Probes.Count < 200) Probes.Add((from, to, found));
        }

        // From VrUi, into each eye with the world's view and projection set.
        public static void Draw(CommandBuffer cmd)
        {
            if (!On) return;
            if (builtFrame != Time.frameCount)
            {
                builtFrame = Time.frameCount;
                Build();
                Probes.Clear();
            }
            if (lines == null || lines.vertexCount == 0) return;
            if (material == null) material = CreateMaterial();
            cmd.DrawMesh(lines, Matrix4x4.identity, material, 0, 0);
        }

        private static void Build()
        {
            Vertices.Clear();
            Colors.Clear();
            Indices.Clear();
            Seen.Clear();
            var player = VrToolCollide.Player();
            var reach = Reach * VrCamera.WorldScale;
            var rig = VrCamera.Instance != null ? VrCamera.Instance.transform.parent : null;
            foreach (var hand in new[] { VrInput.Left, VrInput.Right })
            {
                if (rig == null || !hand.TryGetPosition(out var local)) continue;
                var world = rig.TransformPoint(local);
                if (Mode == View.Grips)
                {
                    Grips(VrClimb.PalmPoint(hand, world), reach);
                    continue;
                }
                var count = Physics.OverlapSphereNonAlloc(world, reach, Near, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (var i = 0; i < count; i++)
                {
                    var collider = Near[i];
                    if (VrToolCollide.Own(collider, player) || !Seen.Add(collider)) continue;
                    Shape(collider, world, reach);
                }
            }
            if (Mode == View.Edges)
                foreach (var (from, to, found) in Probes) Line(from, to, found ? Found : Over);
            if (lines == null) lines = new Mesh { name = "ShipbreakerVR edge view", indexFormat = IndexFormat.UInt32 };
            lines.Clear();
            lines.SetVertices(Vertices);
            lines.SetColors(Colors);
            lines.SetIndices(Indices, MeshTopology.Lines, 0);
            lines.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f);
        }

        private static readonly HashSet<InteractableObject> Controls = new HashSet<InteractableObject>();
        private static readonly Color Volume = new Color(0.3f, 0.8f, 1f, 0.5f);
        private static readonly Color Target = new Color(1f, 0.85f, 0.1f, 1f);
        private static readonly Color Grip = new Color(0.2f, 1f, 0.3f, 1f);
        private static readonly Color HandPoint = new Color(1f, 1f, 1f, 1f);

        // The controls around a hand and where they are held, and the hand's line to the nearest grip.
        private static void Grips(Vector3 at, float reach)
        {
            Controls.Clear();
            var count = Physics.OverlapSphereNonAlloc(at, reach, Near, ~0, QueryTriggerInteraction.Collide);
            for (var i = 0; i < count; i++)
            {
                var control = Near[i].GetComponentInParent<InteractableObject>();
                if (control != null && control.isActiveAndEnabled) Controls.Add(control);
            }
            Cube(at, 0.012f, HandPoint);
            var best = float.MaxValue;
            var nearest = at;
            var within = 0f;
            foreach (var control in Controls)
            {
                foreach (var collider in control.GetComponents<Collider>())
                    if (collider is BoxCollider box) Box(box.transform, box.center, box.size * 0.5f, Volume);
                if (control.HandTarget != null) Cube(control.HandTarget.position, 0.02f, Target);
                float gripReach;
                if (!VrNacelle.GripSegment(control, out var a, out var b, out gripReach) && !VrLever.GripSegment(control, out a, out b, out gripReach)) continue;
                Thick(a, b, Grip);
                Cube(a, 0.008f, Grip);
                Cube(b, 0.008f, Grip);
                var line = b - a;
                var t = Mathf.Clamp01(Vector3.Dot(at - a, line) / Mathf.Max(line.sqrMagnitude, 1e-8f));
                var on = a + line * t;
                var distance = (at - on).magnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = on;
                within = gripReach;
            }
            if (best < float.MaxValue) Thick(at, nearest, best <= within ? Grip : Over);
        }

        // A line a little thicker, three lines side by side.
        private static void Thick(Vector3 a, Vector3 b, Color color)
        {
            var along = (b - a).normalized;
            var side = Vector3.Cross(along, Mathf.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right).normalized * 0.001f * VrCamera.WorldScale;
            var other = Vector3.Cross(along, side).normalized * 0.001f * VrCamera.WorldScale;
            Line(a, b, color);
            Line(a + side, b + side, color);
            Line(a + other, b + other, color);
        }

        private static void Cube(Vector3 center, float size, Color color) =>
            Box(null, center, Vector3.one * (size * 0.5f * VrCamera.WorldScale), color);

        private static void Shape(Collider collider, Vector3 hand, float reach)
        {
            var near = reach * reach;
            if (collider is MeshCollider meshCollider && meshCollider.sharedMesh != null)
            {
                var edges = EdgesOf(meshCollider.sharedMesh);
                if (edges != null)
                {
                    var t = collider.transform;
                    foreach (var edge in edges)
                    {
                        var a = t.TransformPoint(edge.A);
                        var b = t.TransformPoint(edge.B);
                        if ((a - hand).sqrMagnitude > near && (b - hand).sqrMagnitude > near
                            && (Vector3.Lerp(a, b, 0.5f) - hand).sqrMagnitude > near) continue;
                        Line(a, b, edge.Sharp ? Sharp : Faint);
                    }
                    return;
                }
            }
            if (collider is BoxCollider box)
            {
                Box(box.transform, box.center, box.size * 0.5f, Sharp);
                return;
            }
            // Spheres, capsules and meshes too large or not readable: their bounds.
            var bounds = collider.bounds;
            Box(null, bounds.center, bounds.extents, Sharp);
        }

        private static void Box(Transform t, Vector3 center, Vector3 half, Color color)
        {
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++)
            {
                var corner = center + Vector3.Scale(half, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                corners[i] = t != null ? t.TransformPoint(corner) : corner;
            }
            for (var i = 0; i < 8; i++)
                for (var bit = 1; bit < 8; bit <<= 1)
                    if ((i & bit) == 0) Line(corners[i], corners[i | bit], color);
        }

        private static void Line(Vector3 a, Vector3 b, Color color)
        {
            if (Indices.Count >= MostLines * 2) return;
            Indices.Add(Vertices.Count);
            Vertices.Add(a);
            Colors.Add(color);
            Indices.Add(Vertices.Count);
            Vertices.Add(b);
            Colors.Add(color);
        }

        // Each edge of the mesh once, sharp where its faces meet at more than SharpAngle or it borders one face only; in
        // the mesh's own space. Null for a mesh that cannot be read or is too large.
        private static Edge[] EdgesOf(Mesh mesh)
        {
            if (MeshEdges.TryGetValue(mesh, out var known)) return known;
            Edge[] edges = null;
            try
            {
                if (mesh.isReadable)
                {
                    var vertices = mesh.vertices;
                    var triangles = mesh.triangles;
                    if (triangles.Length / 3 <= MostTriangles) edges = Edges(vertices, triangles);
                }
            }
            catch (System.Exception e)
            {
                if (logs++ < 10) Plugin.Log.LogWarning($"Edge view: mesh '{mesh.name}' not read: {e.Message}");
            }
            MeshEdges[mesh] = edges;
            if (logs++ < 40) Plugin.Log.LogInfo($"Edge view: mesh '{mesh.name}' {(edges != null ? $"{edges.Length} edges" : "shown by its bounds")}");
            return edges;
        }

        private static Edge[] Edges(Vector3[] vertices, int[] triangles)
        {
            // Vertices at the same place are one point: meshes split them along seams.
            var ids = new Dictionary<Vector3, int>();
            var point = new int[vertices.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var key = new Vector3(Mathf.Round(vertices[i].x * 1000f), Mathf.Round(vertices[i].y * 1000f), Mathf.Round(vertices[i].z * 1000f));
                if (!ids.TryGetValue(key, out var id)) ids[key] = id = ids.Count;
                point[i] = id;
            }
            var faces = new Dictionary<long, (int A, int B, Vector3 First, Vector3 Second, int Count)>();
            for (var t = 0; t + 2 < triangles.Length; t += 3)
            {
                var a = vertices[triangles[t]];
                var b = vertices[triangles[t + 1]];
                var c = vertices[triangles[t + 2]];
                var normal = Vector3.Cross(b - a, c - a).normalized;
                for (var k = 0; k < 3; k++)
                {
                    int i = triangles[t + k], j = triangles[t + (k + 1) % 3];
                    int p = point[i], q = point[j];
                    if (p == q) continue;
                    var key = p < q ? ((long)p << 32) | (uint)q : ((long)q << 32) | (uint)p;
                    if (faces.TryGetValue(key, out var seen)) faces[key] = (seen.A, seen.B, seen.First, normal, seen.Count + 1);
                    else faces[key] = (i, j, normal, Vector3.zero, 1);
                }
            }
            var edges = new Edge[faces.Count];
            var n = 0;
            foreach (var face in faces.Values)
                edges[n++] = new Edge
                {
                    A = vertices[face.A],
                    B = vertices[face.B],
                    Sharp = face.Count != 2 || Vector3.Angle(face.First, face.Second) > SharpAngle,
                };
            return edges;
        }

        // Unlit vertex colors over everything, so the grid shows through the surface it lies on.
        private static Material CreateMaterial()
        {
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return VrUtil.OverlayMaterial();
            var colored = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            colored.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            colored.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            colored.SetInt("_Cull", (int)CullMode.Off);
            colored.SetInt("_ZWrite", 0);
            colored.SetInt("_ZTest", (int)CompareFunction.Always);
            return colored;
        }
    }
}
