using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: seconds and tenths since the take started
    // (X+A, VrTrailerMark), for Raik's timing, seen in the headset but not in the recording. The OBS mirror
    // (OpenXR-OBSMirror, OBS source setting captureeye) takes one eye's image, so the counter is drawn into the other eye
    // only: Eye 0 (left) by default, as OBS records the right one (captureeye 1). Ctrl+F12 switches left, right and off,
    // in case the probe video shows it after all. Digits of seven segments, head-locked a little below the middle of the view,
    // on top of everything, drawn from VrUi.Draw for each eye.
    internal static class VrTrailerCounter
    {
        static VrTrailerCounter() => VrSession.OnUnload("trailer counter", Release);

        // In meters at world scale 1, in front of the head.
        private const float Distance = 1.5f;
        private const float Below = 0.42f;
        private const float DigitHeight = 0.075f;
        private const float DigitWidth = 0.042f;
        private const float Thick = 0.009f;
        private const float Gap = 0.018f;
        private const float Pad = 0.014f;
        private static readonly Color Digits = new Color(1f, 0.85f, 0.2f, 1f);
        private static readonly Color Back = new Color(0f, 0f, 0f, 0.55f);

        // Segments a to g of each digit (a top, b top right, c bottom right, d bottom, e bottom left, f top left, g middle).
        private static readonly string[] Masks = { "abcdef", "bc", "abdeg", "abcdg", "bcfg", "acdfg", "acdefg", "abc", "abcdefg", "abcdfg" };

        // -1 off, 0 left, 1 right.
        private static int eye;
        private static Mesh mesh;
        private static Material material;
        private static int shownTenths = -1;
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Triangles = new List<int>();

        public static void SwitchEye()
        {
            eye = eye == 0 ? 1 : eye == 1 ? -1 : 0;
            Plugin.Log.LogInfo($"Trailer counter: {(eye == 0 ? "left eye" : eye == 1 ? "right eye" : "off")} (Ctrl+F12)");
        }

        public static string EyeName => eye == 0 ? "left eye" : eye == 1 ? "right eye" : "off";

        // From VrUi.Draw with the eye's view and projection set on cmd.
        public static void Draw(CommandBuffer cmd, int drawnEye)
        {
            if (!VrTrailerMark.Recording || eye < 0 || drawnEye != eye) return;
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null) return;
            var tenths = Mathf.Clamp(Mathf.FloorToInt((Time.unscaledTime - VrTrailerMark.TakeStart) * 10f), 0, 99999);
            if (mesh == null || tenths != shownTenths) Build(tenths);
            if (material == null) material = VrUtil.OverlayMaterial();
            var head = vr.Camera.transform;
            var scale = VrCamera.WorldScale;
            var at = head.position + head.rotation * new Vector3(0f, -Below, Distance) * scale;
            cmd.DrawMesh(mesh, Matrix4x4.TRS(at, head.rotation, Vector3.one * scale), material, 0, 0);
        }

        private static void Build(int tenths)
        {
            shownTenths = tenths;
            if (mesh == null)
            {
                mesh = new Mesh { name = "ShipbreakerVR Trailer Counter", hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
            }
            Vertices.Clear();
            Colors.Clear();
            Triangles.Clear();
            var text = $"{tenths / 10}.{tenths % 10}";
            var width = 0f;
            foreach (var c in text) width += (c == '.' ? Thick : DigitWidth) + Gap;
            width -= Gap;
            var x = -width * 0.5f;
            var y = -DigitHeight * 0.5f;
            Rect(x - Pad, y - Pad, x + width + Pad, y + DigitHeight + Pad, Back);
            foreach (var c in text)
            {
                if (c == '.')
                {
                    Rect(x, y, x + Thick, y + Thick, Digits);
                    x += Thick + Gap;
                    continue;
                }
                var mask = Masks[c - '0'];
                float w = DigitWidth, h = DigitHeight, t = Thick, m = h * 0.5f;
                if (mask.IndexOf('a') >= 0) Rect(x, y + h - t, x + w, y + h, Digits);
                if (mask.IndexOf('b') >= 0) Rect(x + w - t, y + m, x + w, y + h, Digits);
                if (mask.IndexOf('c') >= 0) Rect(x + w - t, y, x + w, y + m, Digits);
                if (mask.IndexOf('d') >= 0) Rect(x, y, x + w, y + t, Digits);
                if (mask.IndexOf('e') >= 0) Rect(x, y, x + t, y + m, Digits);
                if (mask.IndexOf('f') >= 0) Rect(x, y + m, x + t, y + h, Digits);
                if (mask.IndexOf('g') >= 0) Rect(x, y + m - t * 0.5f, x + w, y + m + t * 0.5f, Digits);
                x += DigitWidth + Gap;
            }
            mesh.Clear();
            mesh.SetVertices(Vertices);
            mesh.SetColors(Colors);
            mesh.SetTriangles(Triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
        }

        private static void Rect(float x0, float y0, float x1, float y1, Color color)
        {
            var i = Vertices.Count;
            Vertices.Add(new Vector3(x0, y0, 0f));
            Vertices.Add(new Vector3(x0, y1, 0f));
            Vertices.Add(new Vector3(x1, y1, 0f));
            Vertices.Add(new Vector3(x1, y0, 0f));
            for (var k = 0; k < 4; k++) Colors.Add(color);
            Triangles.Add(i);
            Triangles.Add(i + 1);
            Triangles.Add(i + 2);
            Triangles.Add(i);
            Triangles.Add(i + 2);
            Triangles.Add(i + 3);
        }

        private static void Release()
        {
            if (mesh != null) Object.Destroy(mesh);
            if (material != null) Object.Destroy(material);
            mesh = null;
            material = null;
            shownTenths = -1;
        }
    }
}
