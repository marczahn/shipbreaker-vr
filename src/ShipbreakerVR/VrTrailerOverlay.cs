using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release (Raik, 2026-11-25):
    // - Legend (Dreh/Legende): a small list of the shoot's controller buttons on the inner side of the HUD's right edge
    //   (Raik: outside it was too far from the eye to read), in both eyes, while no take is recorded, as the tools have
    //   become too many to remember.
    // - Recording frame (Dreh/Aufnahmerahmen): a thin frame just outside what OBS records, also during takes, to keep
    //   things out of the picture (the Master Jack's roof at the start of E1), with a small square at the recorded
    //   picture's middle and a level wing on each side of it to aim and to line up with the horizon. OBS records one eye through the OpenXR
    //   layer OBSMirror (elliotttate/OpenXR-Layer-OBSMirror, dx11mirror.cpp): the game renders that eye with the layer's
    //   wider overscan field of view (the eye's projection here already is the wide one), the layer's smoothing takes
    //   the middle (1 - margin) of it in tan space (scaleFovTan), and OBS's "fill the canvas" crops that to the canvas's
    //   shape, centred. The frame is drawn in the other eye (never in the video) along the recorded eye's directions,
    //   from the drawing eye's own position, i.e. at infinity: right for anything farther than a few metres. With
    //   smoothing the recorded window lags behind the head by up to the margin; the frame shows where it is with the
    //   head still. The settings come from the registry (HKCU\Software\OpenXR-OBSMirror, the Control Center's when it
    //   manages them) and OBS's own files (canvas, the mirror source's eye, margin and fill), read anew every 30 s.
    internal static class VrTrailerOverlay
    {
        static VrTrailerOverlay() => VrSession.OnUnload("trailer overlay", Release);

        private static readonly Color Back = new Color(0f, 0f, 0f, 0.6f);
        private static readonly Color Title = new Color(1f, 0.85f, 0.2f, 1f);
        private static readonly Color Text = new Color(1f, 1f, 1f, 0.95f);
        private static readonly Color FrameColor = new Color(1f, 0.55f, 0.1f, 0.9f);

        private static readonly string[] LegendLines =
        {
            "DREH-TASTEN",
            "X+A       AUFNAHME",
            "X+B       BLITZ IN 31 S",
            "X+Y, A+B  SCHICHT NEU",
            "PAUSE:    DREHWERKZEUGE",
        };

        // Letters 5 by 7 pixels of this size at 1.5 m, lines this many pixels apart.
        private const float Pixel = 0.004f;
        private const float LineStep = 10f;
        private const float Pad = 0.012f;
        private const float Gap = 0.03f;

        // The recording frame's middle mark, in degrees from the recorded picture's middle: the square's half size, the
        // gap between it and each wing, and each wing's length.
        private const float CentreHalf = 1f;
        private const float WingGap = 1f;
        private const float WingLength = 5f;

        private static Mesh legend, frame, mark;
        // The legend's width with its padding, in its mesh's units.
        private static float legendWidth;
        private static Material material;
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Triangles = new List<int>();

        // OBS's settings as last read.
        private static float nextRead;
        private static int captureEye = 1;
        private static bool smoothing = true;
        private static float margin = 8f;
        private static bool fill = true;
        private static float canvas = 16f / 9f;
        private static string shown;

        private static bool On => VrTrailerMark.ToolsOn;

        // The eye OBS records (0 left, 1 right), read anew from OBS's settings (VrTrailerHeadTrack at a take's start).
        internal static int CaptureEye
        {
            get
            {
                ReadObs();
                return captureEye;
            }
        }

        // From VrUi.Draw for each eye, with that eye's matrices set on cmd; hud: the visor's matrix, null in menu mode.
        public static void Draw(CommandBuffer cmd, int eye, Matrix4x4 view, Matrix4x4? hud)
        {
            if (!On) return;
            if (material == null) material = VrUtil.OverlayMaterial();
            var eyeAt = (Vector3)view.inverse.GetColumn(3);
            if (hud.HasValue && !VrTrailerMark.Recording && VrSettings.TrailerLegend != null && VrSettings.TrailerLegend.Value)
                DrawLegend(cmd, eyeAt, hud.Value);
            // With the spectator camera the window is recorded, not the OBS mirror: its own frame (VrSpectatorCamera).
            if (VrSettings.TrailerFrame != null && VrSettings.TrailerFrame.Value && !VrSpectatorCamera.Active) DrawFrame(cmd, eye, eyeAt);
        }

        private static void DrawLegend(CommandBuffer cmd, Vector3 eyeAt, Matrix4x4 hud)
        {
            if (legend == null) legend = BuildLegend();
            var right = ((Vector3)hud.GetColumn(0)).normalized;
            var up = ((Vector3)hud.GetColumn(1)).normalized;
            // The middle of the visor's right edge, and the legend's right side a little inside it.
            var at = hud.MultiplyPoint3x4(new Vector3(0.5f, 0f, 0f));
            var distance = Vector3.Distance(at, eyeAt);
            var scale = distance / 1.5f;
            at -= right * (Gap + legendWidth) * scale;
            var turn = Quaternion.LookRotation(at - eyeAt, up);
            cmd.DrawMesh(legend, Matrix4x4.TRS(at, turn, Vector3.one * scale), material, 0, 0);
        }

        // The legend with its top left corner at the origin's left, centred in height.
        private static Mesh BuildLegend()
        {
            Begin();
            var columns = LegendLines.Max(line => line.Length);
            var width = columns * 6f * Pixel - Pixel;
            var height = LegendLines.Length * LineStep * Pixel - (LineStep - 7f) * Pixel;
            var top = height * 0.5f;
            Rect(-Pad, -top - Pad, width + Pad, top + Pad, Back);
            legendWidth = width + Pad;
            for (var i = 0; i < LegendLines.Length; i++)
            {
                var x = 0f;
                var lineTop = top - i * LineStep * Pixel;
                foreach (var c in LegendLines[i])
                {
                    var rows = VrTrailerCounter.Glyph(c);
                    if (rows != null)
                        for (var row = 0; row < 7; row++)
                            for (var col = 0; col < 5; col++)
                                if (rows[row][col] == '#')
                                    Rect(x + col * Pixel, lineTop - (row + 1) * Pixel, x + (col + 1) * Pixel, lineTop - row * Pixel, i == 0 ? Title : Text);
                    x += 6f * Pixel;
                }
            }
            return End(legend, "ShipbreakerVR Trailer Legend");
        }

        private static void DrawFrame(CommandBuffer cmd, int eye, Vector3 eyeAt)
        {
            if (Time.unscaledTime >= nextRead) ReadObs();
            if (eye == captureEye || !VrUi.TryEye(captureEye, out var recView, out var recProj)) return;
            if (!Recorded(recProj, out var left, out var rightEdge, out var down, out var upEdge)) return;

            // A little outside: 1.5 % of the size, then the line.
            var w = rightEdge - left;
            var h = upEdge - down;
            var gap = 0.015f * Mathf.Max(w, h);
            var line = 0.004f * Mathf.Max(w, h);
            float l = left - gap, r = rightEdge + gap, d = down - gap, u = upEdge + gap;
            var toWorld = recView.inverse;
            var far = 10f * VrCamera.WorldScale;
            Vector3 P(float x, float y) => eyeAt + toWorld.MultiplyVector(new Vector3(x, y, -1f)) * far;

            Begin();
            Quad(P(l - line, u), P(r + line, u), P(r + line, u + line), P(l - line, u + line));
            Quad(P(l - line, d - line), P(r + line, d - line), P(r + line, d), P(l - line, d));
            Quad(P(l - line, d), P(l, d), P(l, u), P(l - line, u));
            Quad(P(r, d), P(r + line, d), P(r + line, u), P(r, u));

            // The recorded picture's middle (Raik, 2026-11-28, to aim): a small square around it with a short level wing
            // to its left and right, to line up with the horizon. Fixed to the frame, so it rolls with the head.
            MiddleMark(P, (left + rightEdge) * 0.5f, (down + upEdge) * 0.5f, line, FrameColor);
            frame = End(frame, "ShipbreakerVR Trailer Frame");
            cmd.DrawMesh(frame, Matrix4x4.identity, material, 0, 0);
        }

        // The square and its wings round (cx, cy) in the recorded eye's tan units, lines 0.75 of the frame's.
        private static void MiddleMark(Func<float, float, Vector3> P, float cx, float cy, float line, Color color)
        {
            var half = Mathf.Tan(CentreHalf * Mathf.Deg2Rad);
            var wingFrom = Mathf.Tan((CentreHalf + WingGap) * Mathf.Deg2Rad);
            var wingTo = Mathf.Tan((CentreHalf + WingGap + WingLength) * Mathf.Deg2Rad);
            var thin = line * 0.75f;
            float sl = cx - half, sr = cx + half, sd = cy - half, su = cy + half;
            Quad(P(sl - thin, su), P(sr + thin, su), P(sr + thin, su + thin), P(sl - thin, su + thin), color);
            Quad(P(sl - thin, sd - thin), P(sr + thin, sd - thin), P(sr + thin, sd), P(sl - thin, sd), color);
            Quad(P(sl - thin, sd), P(sl, sd), P(sl, su), P(sl - thin, su), color);
            Quad(P(sr, sd), P(sr + thin, sd), P(sr + thin, su), P(sr, su), color);
            var half2 = thin * 0.5f;
            Quad(P(cx - wingTo, cy - half2), P(cx - wingFrom, cy - half2), P(cx - wingFrom, cy + half2), P(cx - wingTo, cy + half2), color);
            Quad(P(cx + wingFrom, cy - half2), P(cx + wingTo, cy - half2), P(cx + wingTo, cy + half2), P(cx + wingFrom, cy + half2), color);
        }

        // The frame's middle mark as it would sit for the head turned by turn (a turn in the world, from the real head
        // to another), in its own colour, from the drawing eye (VrTestGhost: where the middle should be for the head
        // as it was in an earlier take). False without the recorded eye's matrices.
        internal static bool DrawMiddleMark(CommandBuffer cmd, Vector3 eyeAt, Quaternion turn, Color color)
        {
            if (Time.unscaledTime >= nextRead) ReadObs();
            if (!VrUi.TryEye(captureEye, out var recView, out var recProj)) return false;
            if (!Recorded(recProj, out var left, out var right, out var down, out var up)) return false;
            if (material == null) material = VrUtil.OverlayMaterial();
            var line = 0.004f * Mathf.Max(right - left, up - down);
            var toWorld = recView.inverse;
            var far = 10f * VrCamera.WorldScale;
            Vector3 P(float x, float y) => eyeAt + turn * toWorld.MultiplyVector(new Vector3(x, y, -1f)) * far;
            Begin();
            MiddleMark(P, (left + right) * 0.5f, (down + up) * 0.5f, line, color);
            mark = End(mark, "ShipbreakerVR Trailer Middle Mark");
            cmd.DrawMesh(mark, Matrix4x4.identity, material, 0, 0);
            return true;
        }

        // The middle of what OBS records as a direction in the world, with the recorded eye's right and up square to it
        // (VrTrailerHorizon centres on it, Raik 2026-11-28); false without the recorded eye's matrices.
        internal static bool RecordedMiddle(out Vector3 forward, out Vector3 right, out Vector3 up)
        {
            forward = right = up = Vector3.zero;
            if (Time.unscaledTime >= nextRead) ReadObs();
            if (!VrUi.TryEye(captureEye, out var recView, out var recProj)) return false;
            if (!Recorded(recProj, out var l, out var r, out var d, out var u)) return false;
            var toWorld = recView.inverse;
            forward = toWorld.MultiplyVector(new Vector3((l + r) * 0.5f, (d + u) * 0.5f, -1f)).normalized;
            up = Vector3.Cross(forward, toWorld.MultiplyVector(Vector3.right)).normalized;
            right = Vector3.Cross(up, forward).normalized;
            return forward.sqrMagnitude > 0.5f && up.sqrMagnitude > 0.5f;
        }

        // Whether the frame (with its middle mark) is drawn in that eye.
        internal static bool FrameShown(int eye) =>
            On && VrSettings.TrailerFrame != null && VrSettings.TrailerFrame.Value && eye != captureEye && !VrSpectatorCamera.Active;

        // What OBS records, in tan units of the recorded eye (x right, y up), from its projection.
        private static bool Recorded(Matrix4x4 proj, out float left, out float right, out float down, out float up)
        {
            left = right = down = up = 0f;
            float m00 = proj.m00, m02 = proj.m02, m11 = proj.m11, m12 = proj.m12;
            if (Mathf.Abs(m00) < 1e-4f || Mathf.Abs(m11) < 1e-4f) return false;
            if (m11 < 0f)
            {
                m11 = -m11;
                m12 = -m12;
            }
            float tR = (1f + m02) / m00, tL = (m02 - 1f) / m00, tU = (1f + m12) / m11, tD = (m12 - 1f) / m11;
            var scale = smoothing && margin > 0f ? 1f - Mathf.Clamp(margin, 0f, 25f) / 100f : 1f;
            var cx = (tR + tL) * 0.5f;
            var cy = (tU + tD) * 0.5f;
            var w = (tR - tL) * scale;
            var h = (tU - tD) * scale;
            if (fill && canvas > 0f)
            {
                if (w / h > canvas) w = h * canvas;
                else h = w / canvas;
            }
            left = cx - w * 0.5f;
            right = cx + w * 0.5f;
            down = cy - h * 0.5f;
            up = cy + h * 0.5f;
            var text = $"rendered {Deg(tL)}..{Deg(tR)} x {Deg(tD)}..{Deg(tU)}, recorded {Deg(left)}..{Deg(right)} x {Deg(down)}..{Deg(up)} (eye {captureEye}, "
                + $"smoothing {(smoothing ? $"margin {margin:0.#} %" : "off")}, {(fill ? $"canvas filled {canvas:0.###}" : "whole image")})";
            if (text != shown)
            {
                shown = text;
                Plugin.Log.LogInfo($"Trailer frame: {text}, drawn in eye {(captureEye == 0 ? 1 : 0)}");
            }
            return w > 0f && h > 0f;
        }

        private static string Deg(float tan) => (Mathf.Atan(tan) * Mathf.Rad2Deg).ToString("0.0", CultureInfo.InvariantCulture) + "°";

        // The OBS mirror's settings: the Control Center's in the registry when it manages them, else the OBS source's.
        private static void ReadObs()
        {
            nextRead = Time.unscaledTime + 30f;
            try
            {
                var obs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "obs-studio");
                var source = SourceSettings(obs);
                if (source != null)
                {
                    var eye = Regex.Match(source, "\"captureeye\"\\s*:\\s*(\\d+)");
                    if (eye.Success) captureEye = int.Parse(eye.Groups[1].Value) == 0 ? 0 : 1;
                    var fills = Regex.Match(source, "\"fillcanvas\"\\s*:\\s*(true|false)");
                    if (fills.Success) fill = fills.Groups[1].Value == "true";
                    var crop = Regex.Match(source, "\"smoothingcrop\"\\s*:\\s*([0-9.]+)");
                    if (crop.Success) margin = float.Parse(crop.Groups[1].Value, CultureInfo.InvariantCulture);
                    var strength = Regex.Match(source, "\"camerasmoothing\"\\s*:\\s*([0-9.]+)");
                    if (strength.Success) smoothing = float.Parse(strength.Groups[1].Value, CultureInfo.InvariantCulture) > 0.5f;
                }
                var size = CanvasSize(obs);
                if (size.x > 0f && size.y > 0f) canvas = size.x / size.y;
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\OpenXR-OBSMirror"))
                {
                    if (key != null && Convert.ToInt32(key.GetValue("CameraSmoothingManaged", 0)) == 1)
                    {
                        smoothing = Convert.ToInt32(key.GetValue("CameraSmoothing", 0)) > 0;
                        margin = Convert.ToInt32(key.GetValue("SmoothingCropTenths", 80)) / 10f;
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Trailer frame: OBS settings not read ({e.Message}), last ones kept");
            }
        }

        // The settings object of the OBS mirror source in the current scene collection (the one with captureeye).
        private static string SourceSettings(string obs)
        {
            var scenes = Path.Combine(obs, "basic", "scenes");
            if (!Directory.Exists(scenes)) return null;
            var current = IniValue(obs, "SceneCollectionFile");
            var files = Directory.GetFiles(scenes, "*.json").OrderByDescending(f => current != null && Path.GetFileNameWithoutExtension(f) == current).ToList();
            foreach (var file in files)
            {
                var match = Regex.Match(File.ReadAllText(file), "\\{[^{}]*\"captureeye\"[^{}]*\\}");
                if (match.Success) return match.Value;
            }
            return null;
        }

        private static Vector2 CanvasSize(string obs)
        {
            var profiles = Path.Combine(obs, "basic", "profiles");
            if (!Directory.Exists(profiles)) return Vector2.zero;
            var current = IniValue(obs, "ProfileDir");
            var dir = current != null && Directory.Exists(Path.Combine(profiles, current)) ? Path.Combine(profiles, current) : Directory.GetDirectories(profiles).FirstOrDefault();
            var ini = dir == null ? null : Path.Combine(dir, "basic.ini");
            if (ini == null || !File.Exists(ini)) return Vector2.zero;
            var text = File.ReadAllText(ini);
            var cx = Regex.Match(text, @"(?m)^BaseCX=(\d+)");
            var cy = Regex.Match(text, @"(?m)^BaseCY=(\d+)");
            return cx.Success && cy.Success ? new Vector2(float.Parse(cx.Groups[1].Value), float.Parse(cy.Groups[1].Value)) : Vector2.zero;
        }

        // A value from OBS's own settings (user.ini in newer versions, global.ini before).
        private static string IniValue(string obs, string key)
        {
            foreach (var name in new[] { "user.ini", "global.ini" })
            {
                var file = Path.Combine(obs, name);
                if (!File.Exists(file)) continue;
                var match = Regex.Match(File.ReadAllText(file), $@"(?m)^{key}=(.+?)\r?$");
                if (match.Success) return match.Groups[1].Value.Trim();
            }
            return null;
        }

        private static void Begin()
        {
            Vertices.Clear();
            Colors.Clear();
            Triangles.Clear();
        }

        private static Mesh End(Mesh mesh, string name)
        {
            if (mesh == null)
            {
                mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
            }
            mesh.Clear();
            mesh.SetVertices(Vertices);
            mesh.SetColors(Colors);
            mesh.SetTriangles(Triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            return mesh;
        }

        private static void Rect(float x0, float y0, float x1, float y1, Color color) =>
            Quad(new Vector3(x0, y0, 0f), new Vector3(x1, y0, 0f), new Vector3(x1, y1, 0f), new Vector3(x0, y1, 0f), color);

        private static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d) => Quad(a, b, c, d, FrameColor);

        private static void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            var i = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Vertices.Add(d);
            for (var k = 0; k < 4; k++) Colors.Add(color);
            Triangles.Add(i);
            Triangles.Add(i + 3);
            Triangles.Add(i + 2);
            Triangles.Add(i);
            Triangles.Add(i + 2);
            Triangles.Add(i + 1);
            // Both sides, as the winding seen from the eye is not known for every quad.
            Triangles.Add(i);
            Triangles.Add(i + 1);
            Triangles.Add(i + 2);
            Triangles.Add(i);
            Triangles.Add(i + 2);
            Triangles.Add(i + 3);
        }

        private static void Release()
        {
            if (legend != null) UnityEngine.Object.Destroy(legend);
            if (frame != null) UnityEngine.Object.Destroy(frame);
            if (mark != null) UnityEngine.Object.Destroy(mark);
            if (material != null) UnityEngine.Object.Destroy(material);
            legend = frame = mark = null;
            material = null;
        }
    }
}
