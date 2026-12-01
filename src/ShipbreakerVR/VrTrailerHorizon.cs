using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: an artificial horizon like a jet's HUD, so
    // Raik keeps his head level while he turns into the yard (Raik, 2026-11-24). A pitch ladder: short lines every 10
    // degrees above and below the horizon (the world's horizontal plane, as the mod's own flight levelling takes it,
    // VrFlightComfort), centred on the middle of what OBS records (else where the head looks), a few degrees wide, with the degrees beside them (0, 10, -10 ...;
    // the lines below the horizon dashed). The lines stay level in the world, so a tilted head sees them tilted; a small
    // mark fixed to the view (the aircraft symbol) shows the head's own level, with the head's roll in degrees below it.
    // Only in the counter's eye (VrTrailerCounter.Eye, not recorded by OBS), only with Dreh/Drehwerkzeuge and
    // Dreh/Horizont on; Ctrl+F7 switches the horizon.
    internal static class VrTrailerHorizon
    {
        static VrTrailerHorizon() => VrSession.OnUnload("trailer horizon", Release);

        // Meters at world scale 1; angles in degrees.
        private const float Distance = 3f;
        private const float HalfWidth = 4f;
        private const float ZeroHalfWidth = 7f;
        private const float Thick = 0.12f;
        private const float LetterHeight = 0.8f;
        private static readonly Color Ladder = new Color(0.4f, 1f, 0.45f, 0.95f);
        private static readonly Color Symbol = new Color(1f, 0.65f, 0.15f, 0.95f);

        private static Mesh mesh;
        private static Material material;
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Triangles = new List<int>();

        public static void Toggle()
        {
            if (VrSettings.TrailerHorizon == null) return;
            VrSettings.TrailerHorizon.Value = !VrSettings.TrailerHorizon.Value;
            Plugin.Log.LogInfo($"Trailer horizon: {(VrSettings.TrailerHorizon.Value ? "on" : "off")} (Ctrl+F7), {VrTrailerCounter.EyeName}");
        }

        // From VrUi.Draw with the eye's view and projection set on cmd; eyeView: that eye's view matrix.
        public static void Draw(CommandBuffer cmd, int drawnEye, Matrix4x4 eyeView)
        {
            if (!VrTrailerMark.ToolsOn || VrSettings.TrailerHorizon == null || !VrSettings.TrailerHorizon.Value) return;
            // With the spectator camera (VrSpectatorCamera, 2026-12-01): its roll, in both eyes, as nothing of the headset
            // is recorded then.
            var spectator = VrSpectatorCamera.Camera;
            if (spectator == null && drawnEye != VrTrailerCounter.Eye) return;
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null) return;
            // Centred on the middle of what OBS records (Raik, 2026-11-28: more use than the middle of the eye), as the
            // recording frame's middle mark; the head's view when that is not known. Drawn from the drawing eye, so the
            // directions match the frame's.
            Basis view;
            if (spectator != null)
            {
                var t = spectator.transform;
                view = new Basis(t.forward, t.right, t.up);
            }
            else if (VrTrailerOverlay.RecordedMiddle(out var middle, out var middleRight, out var middleUp))
                view = new Basis(middle, middleRight, middleUp);
            else
            {
                var head = vr.Camera.transform;
                view = new Basis(head.forward, head.right, head.up);
            }
            var eyeAt = (Vector3)eyeView.inverse.GetColumn(3);
            var forward = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            // Straight up or down: the heading from the view's up instead.
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.ProjectOnPlane(view.forward.y > 0f ? -view.up : view.up, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f) return;
            forward.Normalize();
            var right = Vector3.Cross(Vector3.up, forward);

            Vertices.Clear();
            Colors.Clear();
            Triangles.Clear();
            for (var pitch = -80; pitch <= 80; pitch += 10)
            {
                var half = pitch == 0 ? ZeroHalfWidth : HalfWidth;
                if (pitch >= 0) Rung(forward, right, pitch, -half, half);
                else
                    // Dashed below the horizon, as in a jet's ladder.
                    for (var dash = 0; dash < 3; dash++)
                    {
                        var from = -half + dash * half * 2f / 3f;
                        Rung(forward, right, pitch, from, from + half * 2f / 3f * 0.6f);
                    }
                var label = pitch.ToString(System.Globalization.CultureInfo.InvariantCulture);
                Text(label, forward, right, pitch, half + 0.8f, Ladder, false);
                if (pitch != 0) Text(label, forward, right, pitch, -half - 0.8f, Ladder, true);
            }

            // The aircraft symbol, fixed to the view: two short wings beside the middle and a dot; with the recording frame
            // shown in this eye its middle mark (square and wings) takes their place, only the roll stays.
            var roll = Mathf.Asin(Mathf.Clamp(Vector3.Dot(view.right, Vector3.up), -1f, 1f)) * Mathf.Rad2Deg;
            if (spectator != null || !VrTrailerOverlay.FrameShown(drawnEye))
            {
                ViewBar(view, -3f, -1f, 0f, Symbol);
                ViewBar(view, 1f, 3f, 0f, Symbol);
                ViewBar(view, -0.15f, 0.15f, 0f, Symbol);
            }
            ViewText($"ROLL {Mathf.RoundToInt(roll)}", view, -2.2f, Symbol);

            if (mesh == null)
            {
                mesh = new Mesh { name = "ShipbreakerVR Trailer Horizon", hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
            }
            mesh.Clear();
            mesh.SetVertices(Vertices);
            mesh.SetColors(Colors);
            mesh.SetTriangles(Triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
            if (material == null) material = VrUtil.OverlayMaterial();
            // Built around the drawing eye (positions relative to it, in meters at world scale 1).
            cmd.DrawMesh(mesh, Matrix4x4.TRS(eyeAt, Quaternion.identity, Vector3.one * VrCamera.WorldScale), material, 0, 0);
        }

        // The direction at this pitch and this yaw off the heading.
        private static Vector3 Direction(Vector3 forward, Vector3 right, float pitch, float yaw)
        {
            float p = pitch * Mathf.Deg2Rad, y = yaw * Mathf.Deg2Rad;
            return Mathf.Cos(p) * (Mathf.Cos(y) * forward + Mathf.Sin(y) * right) + Mathf.Sin(p) * Vector3.up;
        }

        // Up along the sphere at this point (towards higher pitch).
        private static Vector3 Upward(Vector3 forward, Vector3 right, float pitch, float yaw)
        {
            float p = pitch * Mathf.Deg2Rad, y = yaw * Mathf.Deg2Rad;
            return -Mathf.Sin(p) * (Mathf.Cos(y) * forward + Mathf.Sin(y) * right) + Mathf.Cos(p) * Vector3.up;
        }

        private static void Rung(Vector3 forward, Vector3 right, float pitch, float fromYaw, float toYaw)
        {
            var half = Distance * Mathf.Tan(Thick * 0.5f * Mathf.Deg2Rad);
            var a = Direction(forward, right, pitch, fromYaw) * Distance;
            var b = Direction(forward, right, pitch, toYaw) * Distance;
            var upA = Upward(forward, right, pitch, fromYaw) * half;
            var upB = Upward(forward, right, pitch, toYaw) * half;
            Quad(a - upA, a + upA, b + upB, b - upB, Ladder);
        }

        // Text beside a rung, along the horizon, its middle on the rung; ending at the yaw when alignRight.
        private static void Text(string text, Vector3 forward, Vector3 right, float pitch, float yaw, Color color, bool alignRight)
        {
            var at = Direction(forward, right, pitch, yaw) * Distance;
            var y = yaw * Mathf.Deg2Rad;
            var across = Mathf.Cos(y) * right - Mathf.Sin(y) * forward;
            var up = Upward(forward, right, pitch, yaw);
            Letters(text, at, across, up, color, alignRight);
        }

        // A bar fixed to the view, from one angle to another to the right of the middle, at an angle above it.
        private static void ViewBar(Basis view, float from, float to, float above, Color color)
        {
            var half = Distance * Mathf.Tan(Thick * 0.75f * Mathf.Deg2Rad);
            var a = ViewPoint(view, from, above);
            var b = ViewPoint(view, to, above);
            var up = view.up * half;
            Quad(a - up, a + up, b + up, b - up, color);
        }

        private static void ViewText(string text, Basis view, float above, Color color)
        {
            var pixel = Pixel();
            var at = ViewPoint(view, 0f, above) - view.right * (text.Length * 6f * pixel - pixel) * 0.5f;
            Letters(text, at, view.right, view.up, color, false);
        }

        private static Vector3 ViewPoint(Basis view, float right, float above) =>
            (view.forward + view.right * Mathf.Tan(right * Mathf.Deg2Rad) + view.up * Mathf.Tan(above * Mathf.Deg2Rad)) * Distance;

        private static float Pixel() => Distance * Mathf.Tan(LetterHeight * Mathf.Deg2Rad) / 7f;

        // 5 by 7 pixel letters (VrTrailerCounter's font), their middle at the point's height.
        private static void Letters(string text, Vector3 at, Vector3 across, Vector3 up, Color color, bool alignRight)
        {
            var pixel = Pixel();
            var width = text.Length * 6f * pixel - pixel;
            var start = at - (alignRight ? across * width : Vector3.zero) + up * (3.5f * pixel);
            for (var i = 0; i < text.Length; i++)
            {
                var rows = VrTrailerCounter.Glyph(text[i]);
                if (rows == null) continue;
                var left = start + across * (i * 6f * pixel);
                for (var row = 0; row < 7; row++)
                {
                    var run = -1;
                    for (var col = 0; col <= 5; col++)
                    {
                        var on = col < 5 && rows[row][col] == '#';
                        if (on && run < 0) run = col;
                        if (on || run < 0) continue;
                        var x0 = left + across * (run * pixel);
                        var x1 = left + across * (col * pixel);
                        var top = -up * (row * pixel);
                        var bottom = -up * ((row + 1) * pixel);
                        Quad(x0 + bottom, x0 + top, x1 + top, x1 + bottom, color);
                        run = -1;
                    }
                }
            }
        }

        // A view's directions: where it looks, its right and its up.
        private struct Basis
        {
            public readonly Vector3 forward, right, up;

            public Basis(Vector3 forward, Vector3 right, Vector3 up)
            {
                this.forward = forward;
                this.right = right;
                this.up = up;
            }
        }

        private static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            var i = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Vertices.Add(d);
            for (var k = 0; k < 4; k++) Colors.Add(color);
            // Both windings, so the overlay draws whichever way the quad faces.
            Triangles.Add(i);
            Triangles.Add(i + 1);
            Triangles.Add(i + 2);
            Triangles.Add(i);
            Triangles.Add(i + 2);
            Triangles.Add(i + 3);
            Triangles.Add(i);
            Triangles.Add(i + 2);
            Triangles.Add(i + 1);
            Triangles.Add(i);
            Triangles.Add(i + 3);
            Triangles.Add(i + 2);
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
