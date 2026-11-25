using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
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
    //
    // Cues (the director, 2026-11-24): at each step of a take the counter changes its colour and shows a short keyword
    // next to the number, so Raik sees at once that the next step is due. They come from
    // BepInEx\ShipbreakerVR-test\zaehler-cues.txt, read anew at every take start (X+A), so they can be changed without a
    // build. One cue per line, # starts a comment: REFERENCE SECONDS COLOUR KEYWORD..., REFERENCE A (from X+A, the take's
    // start) or B (from the last X+B press, the flash's), seconds with a point or a comma, COLOUR a name (weiss gelb rot
    // orange gruen tuerkis blau magenta) or #RRGGBB, the keyword the rest of the line. Fields may also be separated by ;.
    // The cue whose moment came last is shown; B cues only after an X+B press for this take.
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
        // The keyword's letters: 5 by 7 pixels of this size.
        private const float Pixel = 0.006f;
        private static readonly Color Digits = new Color(1f, 0.85f, 0.2f, 1f);
        private static readonly Color Back = new Color(0f, 0f, 0f, 0.7f);

        // Segments a to g of each digit (a top, b top right, c bottom right, d bottom, e bottom left, f top left, g middle).
        private static readonly string[] Masks = { "abcdef", "bc", "abdeg", "abcdg", "bcfg", "acdfg", "acdefg", "abc", "abcdefg", "abcdfg" };

        private static string CuesFile => Path.Combine(Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-test"), "zaehler-cues.txt");

        private struct Cue
        {
            public bool FromFlash;
            public float Seconds;
            public Color Color;
            public string Name;
            public string Word;
        }

        private static readonly List<Cue> Cues = new List<Cue>();
        private static int shownCue = -2;

        // -1 off, 0 left, 1 right.
        private static int eye => VrSettings.TrailerCounterEye == null ? 0
            : VrSettings.TrailerCounterEye.Value == VrSettings.TrailerEye.Links ? 0 : VrSettings.TrailerCounterEye.Value == VrSettings.TrailerEye.Rechts ? 1 : -1;
        private static Mesh mesh;
        private static Material material;
        private static int shownTenths = -1;
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Triangles = new List<int>();

        public static void SwitchEye()
        {
            if (VrSettings.TrailerCounterEye != null)
                VrSettings.TrailerCounterEye.Value = eye == 0 ? VrSettings.TrailerEye.Rechts : eye == 1 ? VrSettings.TrailerEye.Aus : VrSettings.TrailerEye.Links;
            Plugin.Log.LogInfo($"Trailer counter: {(eye == 0 ? "left eye" : eye == 1 ? "right eye" : "off")} (Ctrl+F12)");
        }

        public static string EyeName => eye == 0 ? "left eye" : eye == 1 ? "right eye" : "off";

        // The eye the counter is drawn in (-1 off), for other things only Raik should see.
        public static int Eye => eye;

        // From VrTrailerMark when a take starts.
        public static void TakeStarted()
        {
            Cues.Clear();
            shownCue = -2;
            var file = CuesFile;
            if (!File.Exists(file))
            {
                Plugin.Log.LogInfo($"Trailer counter: no cues ({file} not there)");
                return;
            }
            try
            {
                var number = 0;
                foreach (var raw in File.ReadAllLines(file))
                {
                    number++;
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    if (TryParse(line, out var cue)) Cues.Add(cue);
                    else Plugin.Log.LogWarning($"Trailer counter: cue line {number} not understood: '{line}' (A|B SECONDS COLOUR KEYWORD)");
                }
                var text = new List<string>();
                foreach (var c in Cues) text.Add($"{(c.FromFlash ? "B" : "A")} {c.Seconds:0.0} {c.Name} '{c.Word}'");
                Plugin.Log.LogInfo($"Trailer counter: {Cues.Count} cues from {Path.GetFileName(file)}: {string.Join(", ", text)}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Trailer counter: cues not read: {e.Message}");
            }
        }

        private static bool TryParse(string line, out Cue cue)
        {
            cue = default;
            string[] parts;
            if (line.IndexOf(';') >= 0)
            {
                parts = line.Split(new[] { ';' }, 4);
            }
            else
            {
                var words = line.Split((char[])null, 4, StringSplitOptions.RemoveEmptyEntries);
                parts = words;
            }
            if (parts.Length < 3) return false;
            var reference = parts[0].Trim().ToUpperInvariant().Replace("X", "").Replace("+", "");
            if (reference != "A" && reference != "B") return false;
            if (!float.TryParse(parts[1].Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)) return false;
            if (!TryColor(parts[2].Trim(), out var color)) return false;
            cue = new Cue
            {
                FromFlash = reference == "B",
                Seconds = seconds,
                Color = color,
                Name = parts[2].Trim(),
                Word = parts.Length > 3 ? parts[3].Trim().Trim('"', '„', '“', '”') : "",
            };
            return true;
        }

        private static bool TryColor(string word, out Color color)
        {
            switch (word.ToLowerInvariant())
            {
                case "weiss": case "weiß": case "white": color = Color.white; return true;
                case "gelb": case "yellow": color = new Color(1f, 0.88f, 0.15f); return true;
                case "rot": case "red": color = new Color(1f, 0.22f, 0.2f); return true;
                case "orange": color = new Color(1f, 0.55f, 0.1f); return true;
                case "gruen": case "grün": case "green": color = new Color(0.25f, 1f, 0.3f); return true;
                case "tuerkis": case "türkis": case "cyan": color = new Color(0.2f, 1f, 0.95f); return true;
                case "blau": case "blue": color = new Color(0.45f, 0.6f, 1f); return true;
                case "magenta": case "pink": color = new Color(1f, 0.3f, 1f); return true;
            }
            return ColorUtility.TryParseHtmlString(word, out color);
        }

        // The cue due now (-1 none): the one whose moment came last.
        private static int CurrentCue()
        {
            var now = Time.unscaledTime;
            var pressed = VrTrailerMark.FlashPressed;
            // A press counts for this take if its sequence (about 90 s) can still be running.
            var flash = pressed >= 0f && pressed >= VrTrailerMark.TakeStart - 100f;
            var best = -1;
            var bestAt = float.MinValue;
            for (var i = 0; i < Cues.Count; i++)
            {
                if (Cues[i].FromFlash && !flash) continue;
                var at = (Cues[i].FromFlash ? pressed : VrTrailerMark.TakeStart) + Cues[i].Seconds;
                if (at > now || at < bestAt) continue;
                best = i;
                bestAt = at;
            }
            return best;
        }

        // From VrUi.Draw with the eye's view and projection set on cmd.
        public static void Draw(CommandBuffer cmd, int drawnEye)
        {
            if (eye < 0 || drawnEye != eye) return;
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null) return;
            DrawNotice(cmd, vr);
            if (!VrTrailerMark.Recording) return;
            var tenths = Mathf.Clamp(Mathf.FloorToInt((Time.unscaledTime - VrTrailerMark.TakeStart) * 10f), 0, 99999);
            var cue = CurrentCue();
            if (cue != shownCue && cue >= 0)
                Plugin.Log.LogInfo($"Trailer counter: cue '{Cues[cue].Word}' ({Cues[cue].Name}) at take {tenths / 10f:0.0} s");
            if (mesh == null || tenths != shownTenths || cue != shownCue) Build(tenths, cue);
            if (material == null) material = VrUtil.OverlayMaterial();
            var head = vr.Camera.transform;
            var scale = VrCamera.WorldScale;
            var at = head.position + head.rotation * new Vector3(0f, -Below, Distance) * scale;
            cmd.DrawMesh(mesh, Matrix4x4.TRS(at, head.rotation, Vector3.one * scale), material, 0, 0);
        }

        private static void Build(int tenths, int cue)
        {
            shownTenths = tenths;
            shownCue = cue;
            if (mesh == null)
            {
                mesh = new Mesh { name = "ShipbreakerVR Trailer Counter", hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
            }
            Vertices.Clear();
            Colors.Clear();
            Triangles.Clear();
            var color = cue >= 0 ? Cues[cue].Color : Digits;
            var word = cue >= 0 ? Cues[cue].Word.ToUpperInvariant().Replace("ß", "SS") : "";
            var text = $"{tenths / 10}.{tenths % 10}";
            var digitsWidth = 0f;
            foreach (var c in text) digitsWidth += (c == '.' ? Thick : DigitWidth) + Gap;
            digitsWidth -= Gap;
            var wordWidth = word.Length > 0 ? word.Length * 6f * Pixel - Pixel : 0f;
            var width = digitsWidth + (word.Length > 0 ? Gap * 1.5f + wordWidth : 0f);
            var x = -width * 0.5f;
            var y = -DigitHeight * 0.5f;
            Rect(x - Pad, y - Pad, x + width + Pad, y + DigitHeight + Pad, Back);
            foreach (var c in text)
            {
                if (c == '.')
                {
                    Rect(x, y, x + Thick, y + Thick, color);
                    x += Thick + Gap;
                    continue;
                }
                var mask = Masks[c - '0'];
                float w = DigitWidth, h = DigitHeight, t = Thick, m = h * 0.5f;
                if (mask.IndexOf('a') >= 0) Rect(x, y + h - t, x + w, y + h, color);
                if (mask.IndexOf('b') >= 0) Rect(x + w - t, y + m, x + w, y + h, color);
                if (mask.IndexOf('c') >= 0) Rect(x + w - t, y, x + w, y + m, color);
                if (mask.IndexOf('d') >= 0) Rect(x, y, x + w, y + t, color);
                if (mask.IndexOf('e') >= 0) Rect(x, y, x + t, y + m, color);
                if (mask.IndexOf('f') >= 0) Rect(x, y + m, x + t, y + h, color);
                if (mask.IndexOf('g') >= 0) Rect(x, y + m - t * 0.5f, x + w, y + m + t * 0.5f, color);
                x += DigitWidth + Gap;
            }
            if (word.Length > 0)
            {
                x += Gap * 1.5f - Gap;
                // The letters' middle on the digits' middle.
                var top = 3.5f * Pixel;
                foreach (var c in word)
                {
                    if (Font.TryGetValue(c, out var rows))
                        for (var row = 0; row < 7; row++)
                        {
                            var bits = rows[row];
                            var run = -1;
                            for (var col = 0; col <= 5; col++)
                            {
                                var on = col < 5 && bits[col] == '#';
                                if (on && run < 0) run = col;
                                if (on || run < 0) continue;
                                Rect(x + run * Pixel, top - (row + 1) * Pixel, x + col * Pixel, top - row * Pixel, color);
                                run = -1;
                            }
                        }
                    x += 6f * Pixel;
                }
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

        // A character's 5 by 7 pixels, top row first ('#' lit), or null (for VrTrailerHorizon too).
        public static string[] Glyph(char c) => Font.TryGetValue(char.ToUpperInvariant(c), out var rows) ? rows : null;

        // Capital letters, digits and a few signs, 5 by 7 pixels, top row first; anything else leaves a gap.
        private static readonly Dictionary<char, string[]> Font = new Dictionary<char, string[]>
        {
            { 'A', new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" } },
            { 'B', new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." } },
            { 'C', new[] { ".###.", "#...#", "#....", "#....", "#....", "#...#", ".###." } },
            { 'D', new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." } },
            { 'E', new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" } },
            { 'F', new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." } },
            { 'G', new[] { ".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".####" } },
            { 'H', new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" } },
            { 'I', new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." } },
            { 'J', new[] { "..###", "...#.", "...#.", "...#.", "...#.", "#..#.", ".##.." } },
            { 'K', new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" } },
            { 'L', new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" } },
            { 'M', new[] { "#...#", "##.##", "#.#.#", "#.#.#", "#...#", "#...#", "#...#" } },
            { 'N', new[] { "#...#", "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#" } },
            { 'O', new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." } },
            { 'P', new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." } },
            { 'Q', new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" } },
            { 'R', new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" } },
            { 'S', new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." } },
            { 'T', new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." } },
            { 'U', new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." } },
            { 'V', new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." } },
            { 'W', new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "#.#.#", ".#.#." } },
            { 'X', new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" } },
            { 'Y', new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." } },
            { 'Z', new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" } },
            { 'Ä', new[] { "#...#", ".###.", "#...#", "#...#", "#####", "#...#", "#...#" } },
            { 'Ö', new[] { "#...#", ".###.", "#...#", "#...#", "#...#", "#...#", ".###." } },
            { 'Ü', new[] { "#...#", ".....", "#...#", "#...#", "#...#", "#...#", ".###." } },
            { '0', new[] { ".###.", "#...#", "#..##", "#.#.#", "##..#", "#...#", ".###." } },
            { '1', new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." } },
            { '2', new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".#...", "#####" } },
            { '3', new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." } },
            { '4', new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." } },
            { '5', new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." } },
            { '6', new[] { ".###.", "#....", "#....", "####.", "#...#", "#...#", ".###." } },
            { '7', new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." } },
            { '8', new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." } },
            { '9', new[] { ".###.", "#...#", "#...#", ".####", "....#", "....#", ".###." } },
            { '+', new[] { ".....", "..#..", "..#..", "#####", "..#..", "..#..", "....." } },
            { '-', new[] { ".....", ".....", ".....", "#####", ".....", ".....", "....." } },
            { '.', new[] { ".....", ".....", ".....", ".....", ".....", ".##..", ".##.." } },
            { ',', new[] { ".....", ".....", ".....", ".....", ".##..", "..#..", ".#..." } },
            { '!', new[] { "..#..", "..#..", "..#..", "..#..", "..#..", ".....", "..#.." } },
            { '?', new[] { ".###.", "#...#", "....#", "...#.", "..#..", ".....", "..#.." } },
            { '/', new[] { "....#", "....#", "...#.", "..#..", ".#...", "#....", "#...." } },
            { ':', new[] { ".....", ".##..", ".##..", ".....", ".##..", ".##..", "....." } },
        };

        // A short line of text in the counter's eye for a while, also outside takes, a little above the counter's place
        // (VrTrailerRestart: "NEUSTART? A+B").
        private static Mesh noticeMesh;
        private static string noticeText;
        private static Color noticeColor;
        private static float noticeUntil = -1f;
        private static bool noticeBuilt;

        public static void Notice(string text, Color color, float seconds)
        {
            noticeText = text.ToUpperInvariant().Replace("ß", "SS").Replace("Ü", "UE").Replace("Ö", "OE").Replace("Ä", "AE");
            noticeColor = color;
            noticeUntil = Time.unscaledTime + seconds;
            noticeBuilt = false;
        }

        public static void ClearNotice() => noticeUntil = -1f;

        private static void DrawNotice(CommandBuffer cmd, VrCamera vr)
        {
            if (noticeUntil < 0f || Time.unscaledTime > noticeUntil || string.IsNullOrEmpty(noticeText)) return;
            if (noticeMesh == null)
            {
                noticeMesh = new Mesh { name = "ShipbreakerVR Trailer Notice", hideFlags = HideFlags.HideAndDontSave };
                noticeMesh.MarkDynamic();
                noticeBuilt = false;
            }
            if (!noticeBuilt)
            {
                noticeBuilt = true;
                Vertices.Clear();
                Colors.Clear();
                Triangles.Clear();
                var letter = Pixel * 1.4f;
                var width = noticeText.Length * 6f * letter - letter;
                var x = -width * 0.5f;
                Rect(x - Pad, -3.5f * letter - Pad, x + width + Pad, 3.5f * letter + Pad, Back);
                foreach (var c in noticeText)
                {
                    var rows = Glyph(c);
                    if (rows != null)
                        for (var row = 0; row < 7; row++)
                            for (var col = 0; col < 5; col++)
                                if (rows[row][col] == '#')
                                    Rect(x + col * letter, 3.5f * letter - (row + 1) * letter, x + (col + 1) * letter, 3.5f * letter - row * letter, noticeColor);
                    x += 6f * letter;
                }
                noticeMesh.Clear();
                noticeMesh.SetVertices(Vertices);
                noticeMesh.SetColors(Colors);
                noticeMesh.SetTriangles(Triangles, 0);
                noticeMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 10f);
                shownTenths = -1;
            }
            if (material == null) material = VrUtil.OverlayMaterial();
            var head = vr.Camera.transform;
            var scale = VrCamera.WorldScale;
            var at = head.position + head.rotation * new Vector3(0f, -Below + 0.14f, Distance) * scale;
            cmd.DrawMesh(noticeMesh, Matrix4x4.TRS(at, head.rotation, Vector3.one * scale), material, 0, 0);
        }

        private static void Release()
        {
            if (noticeMesh != null) UnityEngine.Object.Destroy(noticeMesh);
            noticeMesh = null;
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            if (material != null) UnityEngine.Object.Destroy(material);
            mesh = null;
            material = null;
            shownTenths = -1;
            shownCue = -2;
        }
    }
}
