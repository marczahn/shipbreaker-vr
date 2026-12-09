using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace ShipbreakerVR
{
    // A small globe at the bottom of the visor that shows where the left controller is while flying (VrControls):
    // three axes through its center, and a 3D cross that moves away from the center as the hand moves away from the
    // reference pose and turns as the hand turns. The cross's arms are the hand's own axes; the upper one is longer and
    // capped, so up stays recognizable however far the hand rolls. The globe's surface is full thrust, the small inner
    // globe the deadzone; the line from the center to the cross grows stronger with thrust. Kept plain and in one color
    // to fit the game's HUD, except for the orange while the trigger is held. The globe is fixed to the visor like the
    // rest of the HUD, its axes along and across the view, and shows the hand offset in the head's frame: moving the hand
    // to the right moves the cross to the right. When the trigger is released the cross glides back to the center.
    // Drawn in 3D for each eye after the visor (VrUi.Draw), from meshes built here, since the plugin brings no shaders.
    // The lines are flat ribbons facing the eye, rebuilt once a frame, never thinner than MinLinePixels on the screen.
    internal static class VrFlightGlobe
    {
        static VrFlightGlobe() => VrSession.OnUnload("flight globe", Release);

        private const float ReturnSpeed = 12f;
        private const float FadeSpeed = 6f;

        // Line widths in pixels of one eye's picture. As fixed 3D tubes the lines were thinner than a pixel at the
        // default size (a ring about 0.6 px, the deadzone 0.5 px, the axes 0.9 px), and a triangle that thin covers a
        // pixel's center only here and there: in the headset they fell apart into dots. Each line is now at least
        // MinLinePixels wide (its alpha summed across) and fades to nothing over FeatherPixels on each side, so it stays
        // a fine, smooth line; it is wider only where its own width in globe radii is more, with a large or near globe.
        private const float MinLinePixels = 1.75f;
        private const float FeatherPixels = 1f;

        // Widths in globe radii; about what the old square tubes showed on average.
        private const float RingWidth = 0.009f;
        private const float DeadzoneWidth = 0.007f;
        private const float AxisWidth = 0.0125f;
        private const float TetherWidth = 0.0125f;
        private const float CrossWidth = 0.027f;
        private const int RingSegments = 64;

        // One light, slightly blue tint like the game's HUD lines; only the brightness tells the parts apart. While the
        // trigger is held, the cross and its line take the orange of the game's gauge bars: the hand is in control.
        private static readonly Color RingColor = new Color(0.8f, 0.92f, 1f, 0.18f);
        private static readonly Color DeadzoneColor = new Color(0.8f, 0.92f, 1f, 0.35f);
        private static readonly Color AxisColor = new Color(0.8f, 0.92f, 1f, 0.4f);
        private static readonly Color MarkerColor = new Color(0.92f, 0.97f, 1f, 0.55f);
        private static readonly Color ActiveColor = new Color(1f, 139f / 255f, 0f, 1f);
        private static readonly Color IdleTether = new Color(0.8f, 0.92f, 1f, 0.25f);

        // A line through points in globe radii; closed: the last point joins the first.
        private struct Line
        {
            public readonly Vector3[] Points;
            public readonly bool Closed;
            public readonly float Width;
            public readonly Color Color;

            public Line(Vector3[] points, bool closed, float width, Color color)
            {
                Points = points;
                Closed = closed;
                Width = width;
                Color = color;
            }
        }

        private static readonly List<Line> globeLines = new List<Line>();
        private static readonly List<Line> crossLines = new List<Line>();
        private static readonly List<Line> tetherLines = new List<Line>();
        private static readonly Vector3[] tetherPoints = new Vector3[2];

        // The ribbons, rebuilt each frame; the cross's center box is built once.
        private static Mesh globe;
        private static Mesh tether;
        private static Mesh cross;
        private static Mesh marker;
        private static Material globeMaterial;
        private static Material tetherMaterial;
        private static Material crossMaterial;
        private static Material markerMaterial;
        private static bool logged;
        // The deadzone share the globe's lines were built with; rebuilt when the thrust settings change it.
        private static float builtDeadzone = -1f;
        private static int builtFrame = -1;

        // What is shown, easing back to the center after the trigger is released; offset in globe radii.
        private static Vector3 shownOffset;
        private static Quaternion shownTurn = Quaternion.identity;
        private static float alpha;
        private static int updatedFrame = -1;

        // While building the ribbons: the eye in globe radii, one pixel's size per unit of distance, and scratch lists.
        private static Vector3 eye;
        private static float pixelPerDistance;
        private static float radiusPixels;
        private static Vector3[] placed = new Vector3[RingSegments];
        private static readonly List<Vector3> vertices = new List<Vector3>();
        private static readonly List<Color> colors = new List<Color>();
        private static readonly List<int> indices = new List<int>();
        private static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();

        // Draws the globe into the current eye; view and projection are already set. visor: the visor quad's matrix,
        public static void Draw(CommandBuffer cmd, Matrix4x4 visor)
        {
            // Always while flying (0.33.1: no longer an option).
            if (!VrControls.Flying) { alpha = 0f; return; }
            if (updatedFrame != Time.frameCount)
            {
                updatedFrame = Time.frameCount;
                Animate();
            }
            if (alpha <= 0.01f) return;
            if (globe == null) Create();
            else if (!Mathf.Approximately(builtDeadzone, VrControls.DeadzoneShare)) BuildGlobeLines();

            var height = ((Vector3)visor.GetColumn(1)).magnitude;
            var radius = VrSettings.FlightGlobeSize.Value * height;
            var center = visor.MultiplyPoint(new Vector3(VrSettings.FlightGlobeX.Value, VrSettings.FlightGlobeY.Value, 0f));
            var facing = Quaternion.LookRotation(visor.GetColumn(2), visor.GetColumn(1));
            var frame = Matrix4x4.TRS(center, facing, Vector3.one * radius);
            var place = Matrix4x4.TRS(shownOffset, shownTurn, Vector3.one);
            var length = shownOffset.magnitude;

            // Once a frame for both eyes: the visor is placed once a frame, and the eyes see the globe from almost the
            // same direction.
            if (builtFrame != Time.frameCount)
            {
                builtFrame = Time.frameCount;
                BuildRibbons(frame, place, length > 0.01f);
            }

            globeMaterial.color = new Color(1f, 1f, 1f, alpha);
            cmd.DrawMesh(globe, frame, globeMaterial, 0, 0);

            if (length > 0.01f)
            {
                // Faint inside the deadzone, solid at full thrust.
                var strength = Mathf.Clamp01((length - VrControls.DeadzoneShare) / (1f - VrControls.DeadzoneShare));
                var color = VrControls.Holding ? ActiveColor : IdleTether;
                color.a *= alpha * (VrControls.Holding ? Mathf.Lerp(0.45f, 1f, strength) : 1f);
                tetherMaterial.color = color;
                cmd.DrawMesh(tether, frame, tetherMaterial, 0, 0);
            }

            var tint = VrControls.Holding ? ActiveColor : MarkerColor;
            tint.a *= alpha;
            crossMaterial.color = tint;
            markerMaterial.color = tint;
            cmd.DrawMesh(cross, frame, crossMaterial, 0, 0);
            cmd.DrawMesh(marker, frame * place, markerMaterial, 0, 0);

            if (!logged)
            {
                logged = true;
                Plugin.Log.LogInfo($"Flight globe drawn ({globeMaterial.shader.name}, radius {radius:0.000} m, {radiusPixels:0} px, lines at least {MinLinePixels} px)");
            }
        }

        private static void Animate()
        {
            var dt = Time.unscaledDeltaTime;
            if (VrControls.TryGetHand(out var offset, out var turn))
            {
                // The offset is in tracking space, the globe faces like the visor: turn it into the head's frame, or a head
                // turned away from the tracking space's forward shows the offset turned by as much.
                shownOffset = Vector3.ClampMagnitude(Quaternion.Inverse(VrCamera.Instance.HeadRotation) * offset / VrControls.FullOffset, 1f);
                shownTurn = turn;
            }
            else
            {
                var ease = 1f - Mathf.Exp(-ReturnSpeed * dt);
                shownOffset = Vector3.Lerp(shownOffset, Vector3.zero, ease);
                shownTurn = Quaternion.Slerp(shownTurn, Quaternion.identity, ease);
            }
            alpha = Mathf.MoveTowards(alpha, 1f, FadeSpeed * dt);
        }

        private static void Create()
        {
            BuildGlobeLines();

            // The hand's axes as a cross, the upper arm longer and capped; in globe radii, white: the material color
            // tints it (MarkerColor, or ActiveColor while the trigger is held).
            crossLines.Clear();
            crossLines.Add(new Line(new[] { new Vector3(-0.22f, 0f, 0f), new Vector3(0.22f, 0f, 0f) }, false, CrossWidth, Color.white));
            crossLines.Add(new Line(new[] { new Vector3(0f, -0.22f, 0f), new Vector3(0f, 0.32f, 0f) }, false, CrossWidth, Color.white));
            crossLines.Add(new Line(new[] { new Vector3(0f, 0f, -0.22f), new Vector3(0f, 0f, 0.22f) }, false, CrossWidth, Color.white));
            crossLines.Add(new Line(new[] { new Vector3(-0.06f, 0.32f, 0f), new Vector3(0.06f, 0.32f, 0f) }, false, CrossWidth, Color.white));
            tetherLines.Clear();
            tetherLines.Add(new Line(tetherPoints, false, TetherWidth, Color.white));

            var builder = new Builder();
            builder.Box(Vector3.zero, Vector3.one * 0.05f, Color.white);
            marker = builder.Mesh("Cross center");

            globe = DynamicMesh("Globe");
            tether = DynamicMesh("Tether");
            cross = DynamicMesh("Cross");

            // The ribbons may face either way; the box culls its back faces so the cross's center looks solid.
            globeMaterial = CreateMaterial(CullMode.Off);
            tetherMaterial = CreateMaterial(CullMode.Off);
            crossMaterial = CreateMaterial(CullMode.Off);
            markerMaterial = CreateMaterial(CullMode.Back);
        }

        private static void BuildGlobeLines()
        {
            globeLines.Clear();
            AddRing(Vector3.right, Vector3.up, 1f, RingWidth, RingColor);
            AddRing(Vector3.right, Vector3.forward, 1f, RingWidth, RingColor);
            AddRing(Vector3.up, Vector3.forward, 1f, RingWidth, RingColor);
            // The deadzone: a small globe of its own around the center.
            var deadzone = builtDeadzone = VrControls.DeadzoneShare;
            AddRing(Vector3.right, Vector3.up, deadzone, DeadzoneWidth, DeadzoneColor);
            AddRing(Vector3.right, Vector3.forward, deadzone, DeadzoneWidth, DeadzoneColor);
            AddRing(Vector3.up, Vector3.forward, deadzone, DeadzoneWidth, DeadzoneColor);
            foreach (var axis in new[] { Vector3.right, Vector3.up, Vector3.forward })
                globeLines.Add(new Line(new[] { -axis, axis }, false, AxisWidth, AxisColor));
        }

        // A circle of the given radius in the plane spanned by u and v.
        private static void AddRing(Vector3 u, Vector3 v, float radius, float width, Color color)
        {
            var points = new Vector3[RingSegments];
            for (var i = 0; i < RingSegments; i++)
            {
                var angle = 2f * Mathf.PI * i / RingSegments;
                points[i] = radius * (Mathf.Cos(angle) * u + Mathf.Sin(angle) * v);
            }
            globeLines.Add(new Line(points, true, width, color));
        }

        private static Mesh DynamicMesh(string name)
        {
            var mesh = new Mesh { name = "ShipbreakerVR Flight " + name };
            mesh.MarkDynamic();
            return mesh;
        }

        // Turns the lines into ribbons for this frame's view; frame: the globe on the visor, place: the cross's offset
        // and turn.
        private static void BuildRibbons(Matrix4x4 frame, Matrix4x4 place, bool withTether)
        {
            var camera = VrCamera.Instance.Camera;
            var head = camera != null ? camera.transform : VrCamera.Instance.transform;
            eye = frame.inverse.MultiplyPoint3x4(head.position);
            pixelPerDistance = PixelAngle(camera);
            radiusPixels = 1f / Mathf.Max(eye.magnitude * pixelPerDistance, 1e-6f);

            Fill(globe, globeLines, Matrix4x4.identity);
            if (withTether)
            {
                tetherPoints[1] = shownOffset;
                Fill(tether, tetherLines, Matrix4x4.identity);
            }
            Fill(cross, crossLines, place);
        }

        // The size of one pixel of an eye's picture, seen from one unit away (in radians, near enough): the height the
        // projection shows at that distance over the picture's height in pixels. Not finer than the headset's own
        // resolution, since a picture rendered larger (resolution above 1) is scaled down to it.
        private static float PixelAngle(Camera camera)
        {
            var projectionY = 0f;
            if (camera != null)
            {
                SubsystemManager.GetSubsystems(displays);
                foreach (var display in displays)
                {
                    if (!display.running || display.GetRenderPassCount() == 0) continue;
                    display.GetRenderPass(0, out var pass);
                    if (pass.GetRenderParameterCount() == 0) continue;
                    pass.GetRenderParameter(camera, 0, out var parameter);
                    projectionY = Mathf.Abs(parameter.projection.m11);
                    break;
                }
                if (projectionY <= 0f) projectionY = Mathf.Abs(camera.projectionMatrix.m11);
            }
            if (projectionY <= 0f) projectionY = 1f;
            var pixels = XRSettings.eyeTextureHeight / Mathf.Max(1f, XRSettings.eyeTextureResolutionScale);
            if (pixels < 16f) pixels = camera != null ? camera.pixelHeight : Screen.height;
            return 2f / (projectionY * Mathf.Max(pixels, 16f));
        }

        private static void Fill(Mesh mesh, List<Line> lines, Matrix4x4 place)
        {
            vertices.Clear();
            colors.Clear();
            indices.Clear();
            foreach (var line in lines) Ribbon(line, place);
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0, false);
            // The globe, the cross at its edge and the feathers fit well inside.
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
        }

        // A flat ribbon along the line, turned towards the eye: across it a core in the line's color between two
        // feathers that fade to nothing, so the edges are smooth. Each point is shared by the segments on both sides,
        // so nothing overlaps at the joints. An open line's ends fade out over a feather's length.
        private static void Ribbon(Line line, Matrix4x4 place)
        {
            var points = line.Points;
            var n = points.Length;
            if (n < 2) return;
            if (placed.Length < n) placed = new Vector3[n];
            for (var i = 0; i < n; i++) placed[i] = place.MultiplyPoint3x4(points[i]);

            var faded = line.Color;
            faded.a = 0f;
            var first = vertices.Count;
            var stations = 0;
            var side = Vector3.zero;
            // An open line gets an extra station before its start and after its end (i = -1 and i = n).
            var from = line.Closed ? 0 : -1;
            var to = line.Closed ? n - 1 : n;
            for (var i = from; i <= to; i++)
            {
                var j = Mathf.Clamp(i, 0, n - 1);
                var before = line.Closed ? placed[(j + n - 1) % n] : placed[Mathf.Max(j - 1, 0)];
                var after = line.Closed ? placed[(j + 1) % n] : placed[Mathf.Min(j + 1, n - 1)];
                var tangent = (after - before).normalized;
                var point = placed[j];
                var pixel = (point - eye).magnitude * pixelPerDistance;
                var feather = FeatherPixels * pixel;
                var cap = i != j;
                if (cap) point += (i < 0 ? -feather : feather) * tangent;

                // Across the line as seen from the eye; along the view (seen end on) keep the last direction.
                var across = Vector3.Cross(tangent, point - eye);
                if (across.sqrMagnitude > 1e-10f) side = across.normalized;
                else if (side == Vector3.zero) side = Vector3.Cross(tangent, Mathf.Abs(tangent.y) < 0.9f ? Vector3.up : Vector3.right).normalized;

                // Core plus one feather (the two halves of the fades) is the line's width.
                var core = 0.5f * (Mathf.Max(line.Width, MinLinePixels * pixel) - feather);
                var color = cap ? faded : line.Color;
                vertices.Add(point - side * (core + feather)); colors.Add(faded);
                vertices.Add(point - side * core); colors.Add(color);
                vertices.Add(point + side * core); colors.Add(color);
                vertices.Add(point + side * (core + feather)); colors.Add(faded);
                if (stations > 0) Join(first + 4 * (stations - 1), first + 4 * stations);
                stations++;
            }
            if (line.Closed) Join(first + 4 * (stations - 1), first);
        }

        // The three strips (fade, core, fade) between two stations of four vertices each.
        private static void Join(int a, int b)
        {
            for (var k = 0; k < 3; k++)
            {
                indices.Add(a + k); indices.Add(b + k); indices.Add(b + k + 1);
                indices.Add(a + k); indices.Add(b + k + 1); indices.Add(a + k + 1);
            }
        }

        // Unloading (ScriptEngine reload): meshes and materials are not part of any scene and would stay behind.
        public static void Release()
        {
            foreach (var o in new Object[] { globe, tether, cross, marker, globeMaterial, tetherMaterial, crossMaterial, markerMaterial })
                if (o != null) Object.Destroy(o);
            globe = tether = cross = marker = null;
            globeMaterial = tetherMaterial = crossMaterial = markerMaterial = null;
            builtFrame = -1;
        }

        // Unlit with vertex colors, drawn over the world like the visor. Hidden/Internal-Colored offers a choice of
        // culling (Back for the cross's center, so it looks solid); UI/Default (no culling) is the fallback.
        private static Material CreateMaterial(CullMode cull)
        {
            var shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null) return VrUtil.OverlayMaterial();
            var colored = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            colored.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            colored.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            colored.SetInt("_Cull", (int)cull);
            colored.SetInt("_ZWrite", 0);
            colored.SetInt("_ZTest", (int)CompareFunction.Always);
            return colored;
        }

        // Collects triangles with vertex colors for the cross's center box. Each triangle is turned to face away from the
        // point it is given, so the winding never has to be worked out by hand.
        private class Builder
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Color> colors = new List<Color>();
            private readonly List<int> triangles = new List<int>();

            private static readonly Vector3 Light = new Vector3(0.3f, 0.8f, -0.5f).normalized;

            public Mesh Mesh(string name)
            {
                var mesh = new Mesh { name = "ShipbreakerVR Flight " + name };
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateBounds();
                return mesh;
            }

            // Two triangles a-b-c and a-c-d, facing away from inside, shaded by direction.
            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Color color)
            {
                var normal = Vector3.Cross(b - a, c - a);
                // Unity draws a triangle's front where Cross(b - a, c - a) points.
                if (Vector3.Dot(normal, (a + b + c + d) * 0.25f - inside) < 0f)
                {
                    var t = b; b = d; d = t;
                    normal = -normal;
                }
                // A little shading by direction, so the box reads as solid.
                var shade = 0.6f + 0.4f * Mathf.Max(0f, Vector3.Dot(normal.normalized, Light));
                var shaded = new Color(color.r * shade, color.g * shade, color.b * shade, color.a);
                var start = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                for (var i = 0; i < 4; i++) colors.Add(shaded);
                triangles.Add(start); triangles.Add(start + 1); triangles.Add(start + 2);
                triangles.Add(start); triangles.Add(start + 2); triangles.Add(start + 3);
            }

            public void Box(Vector3 center, Vector3 size, Color color)
            {
                var h = size * 0.5f;
                Vector3 P(float x, float y, float z) => center + new Vector3(x * h.x, y * h.y, z * h.z);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), center, color);
                Quad(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), center, color);
                Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1), center, color);
                Quad(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), center, color);
                Quad(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), center, color);
                Quad(P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1), center, color);
            }
        }
    }
}
