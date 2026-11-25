using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using BepInEx;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build), never part of a release: the head's track during a take (Raik,
    // 2026-11-25: the head's jerky turn from the station to the ship is to be taken out exactly in the edit, from the
    // pose, not guessed from the picture; Gyroflow or a script of the trailer session). Switch Dreh/Kopfspur, off by
    // default, as its marker shows in the video. While a take is recorded (X+A to its stop):
    // - per frame of the recorded eye (OBS's, VrTrailerOverlay.CaptureEye, normally the right one) the very pose it is
    //   drawn with (the eye's view matrix in our UI pass, after the pose driver and any head smoothing): a row in
    //   BepInEx\ShipbreakerVR-trailer\kopfspur\<take time>.csv with the frame number since the take's start, a
    //   Stopwatch time, the world rotation (Unity quaternion, x right, y up, z forward) and position, the time scale;
    //   its head (lines starting with #) holds the eye's field of view and projection, the eye texture's size, the
    //   headset's refresh rate, the head smoothing and the OBS mirror's registry values;
    // - the same as a Gyroflow IMU log <take time>.gcsv: the rotation rate in the camera's body (rad/s, Unity axes) from
    //   one frame's rotation to the next, and the world's up in the camera's body as the "accelerometer" (for the
    //   horizon lock);
    // - a marker in the recorded eye only, drawn last (over HUD and hands): one row of black and white squares, white,
    //   black, then the frame number in 24 bits (most significant first, white = 1), each Dreh/KopfspurMarkeGroesse
    //   pixels, its lower left corner at Dreh/KopfspurMarkeX/Y (parts of the eye's image from the left and the bottom).
    // The rows are kept in memory and written when the take stops, on a thread of its own.
    internal static class VrTrailerHeadTrack
    {
        static VrTrailerHeadTrack()
        {
            VrSession.OnUnload("trailer head track", () => Stop("unload", false));
            Application.quitting += () => Stop("the game quits", false);
        }

        private const int Bits = 24;
        private static readonly CultureInfo C = CultureInfo.InvariantCulture;
        private static readonly Stopwatch Clock = new Stopwatch();

        private static bool active;
        private static string name;
        private static int frames, drawnFrame = -1, eye = 1;
        private static double lastTime;
        private static Quaternion lastRotation;
        private static StringBuilder csv, gcsv;
        private static bool headerDone, smoothingWarned;
        private static Material material;
        private static Mesh mesh;
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Triangles = new List<int>();

        private static bool On => VrTrailerMark.ToolsOn && VrSettings.TrailerHeadTrack != null && VrSettings.TrailerHeadTrack.Value;
        private static string Folder => Path.Combine(Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-trailer"), "kopfspur");

        // From VrFrame every frame: starts and stops with the take.
        public static void Update()
        {
            var want = On && VrTrailerMark.Recording;
            if (want && !active) Start();
            else if (!want && active) Stop(VrTrailerMark.Recording ? "Dreh/Kopfspur off" : "take stopped", true);
        }

        private static void Start()
        {
            active = true;
            name = DateTime.Now.ToString("yyyyMMdd-HHmmss", C);
            frames = 0;
            drawnFrame = -1;
            headerDone = false;
            eye = VrTrailerOverlay.CaptureEye;
            csv = new StringBuilder(1 << 20);
            gcsv = new StringBuilder(1 << 20);
            Clock.Restart();
            var obs = ObsRegistry(out var smoothing);
            smoothingWarned = smoothing > 0;
            Plugin.Log.LogInfo($"Trailer head track: {Path.Combine(Folder, name)}.csv/.gcsv started, eye {eye}, marker at {MarkerX:0.000}/{MarkerY:0.000} of the eye, OBS mirror {obs}");
            if (smoothing > 0)
                Plugin.Log.LogWarning($"Trailer head track: the OBS mirror's smoothing is on ({smoothing}): it shifts the recorded picture against the tracked pose; set it to 0 for head track takes");
        }

        private static float MarkerX => VrSettings.TrailerHeadTrackX != null ? VrSettings.TrailerHeadTrackX.Value : 0.02f;
        private static float MarkerY => VrSettings.TrailerHeadTrackY != null ? VrSettings.TrailerHeadTrackY.Value : 0.19f;
        private static float MarkerPixels => VrSettings.TrailerHeadTrackSize != null ? VrSettings.TrailerHeadTrackSize.Value : 10f;

        // The OBS mirror's registry values (only read), and its smoothing strength (0 off).
        private static string ObsRegistry(out int smoothing)
        {
            smoothing = 0;
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\OpenXR-OBSMirror"))
                {
                    if (key == null) return "(no registry key)";
                    var text = new StringBuilder();
                    foreach (var value in key.GetValueNames())
                    {
                        if (text.Length > 0) text.Append(", ");
                        text.Append(value).Append('=').Append(Convert.ToString(key.GetValue(value), C));
                    }
                    smoothing = Convert.ToInt32(key.GetValue("CameraSmoothing", 0), C);
                    return text.ToString();
                }
            }
            catch (Exception e)
            {
                return $"(not read: {e.Message})";
            }
        }

        // From VrUi.Draw for each eye, last, with that eye's matrices set on cmd.
        public static void Draw(CommandBuffer cmd, int drawEye, Matrix4x4 view, Matrix4x4 proj)
        {
            if (!active || drawEye != eye || drawnFrame == Time.frameCount) return;
            drawnFrame = Time.frameCount;
            var time = Clock.Elapsed.TotalSeconds;
            var toWorld = view.inverse;
            var position = (Vector3)toWorld.GetColumn(3);
            var rotation = Quaternion.LookRotation(-(Vector3)toWorld.GetColumn(2), toWorld.GetColumn(1));
            if (!headerDone) Header(proj);
            csv.Append(frames).Append(',').Append(F(time, 6)).Append(',')
                .Append(F(rotation.x)).Append(',').Append(F(rotation.y)).Append(',').Append(F(rotation.z)).Append(',').Append(F(rotation.w)).Append(',')
                .Append(F(position.x)).Append(',').Append(F(position.y)).Append(',').Append(F(position.z)).Append(',')
                .Append(F(Time.timeScale, 3)).Append(',').Append(Time.timeScale <= 0f ? 1 : 0).Append('\n');
            var rate = Vector3.zero;
            if (frames > 0 && time > lastTime)
            {
                (Quaternion.Inverse(lastRotation) * rotation).ToAngleAxis(out var angle, out var axis);
                if (angle > 180f) angle -= 360f;
                if (!float.IsNaN(axis.x) && !float.IsInfinity(axis.x)) rate = axis * (angle * Mathf.Deg2Rad / (float)(time - lastTime));
            }
            var up = Quaternion.Inverse(rotation) * Vector3.up;
            gcsv.Append(F(time, 6)).Append(',').Append(F(rate.x)).Append(',').Append(F(rate.y)).Append(',').Append(F(rate.z)).Append(',')
                .Append(F(up.x)).Append(',').Append(F(up.y)).Append(',').Append(F(up.z)).Append('\n');
            lastTime = time;
            lastRotation = rotation;
            DrawMarker(cmd, frames, toWorld, proj);
            frames++;
        }

        private static string F(double value, int digits = 6) => value.ToString("F" + digits, C);

        private static void Header(Matrix4x4 proj)
        {
            headerDone = true;
            Tans(proj, out var l, out var r, out var d, out var u);
            var obs = ObsRegistry(out _);
            var smooth = VrSettings.TrailerHeadSmoothing != null ? VrSettings.TrailerHeadSmoothing.Value : 0f;
            csv.Append("# ShipbreakerVR head track, take ").Append(name).Append(", eye ").Append(eye).Append(eye == 1 ? " (right)" : " (left)").Append('\n')
                .Append("# fov_deg angleLeft,angleRight,angleUp,angleDown: ")
                .Append(F(Mathf.Atan(l) * Mathf.Rad2Deg, 3)).Append(',').Append(F(Mathf.Atan(r) * Mathf.Rad2Deg, 3)).Append(',')
                .Append(F(Mathf.Atan(u) * Mathf.Rad2Deg, 3)).Append(',').Append(F(Mathf.Atan(d) * Mathf.Rad2Deg, 3)).Append('\n')
                .Append("# projection (rows): ");
            for (var row = 0; row < 4; row++)
            {
                var v = proj.GetRow(row);
                csv.Append(row > 0 ? " | " : "").Append(F(v.x)).Append(',').Append(F(v.y)).Append(',').Append(F(v.z)).Append(',').Append(F(v.w));
            }
            csv.Append('\n')
                .Append("# eye texture: ").Append(UnityEngine.XR.XRSettings.eyeTextureWidth).Append('x').Append(UnityEngine.XR.XRSettings.eyeTextureHeight).Append('\n')
                .Append("# headset refresh rate: ").Append(F(UnityEngine.XR.XRDevice.refreshRate, 2)).Append(" Hz\n")
                .Append("# head smoothing (Dreh/KopfGlaettung): ").Append(F(smooth, 0)).Append('\n')
                .Append("# OBS mirror (HKCU\\Software\\OpenXR-OBSMirror): ").Append(obs).Append('\n')
                .Append("# marker: white, black, then the frame number in ").Append(Bits).Append(" bits (MSB first, white = 1), cells ")
                .Append(F(MarkerPixels, 0)).Append(" px, lower left at ").Append(F(MarkerX, 3)).Append('/').Append(F(MarkerY, 3)).Append(" of the eye from left/bottom\n")
                .Append("# rotation: Unity world, x right, y up, z forward (left-handed); time: Stopwatch seconds since the take's start\n")
                .Append("frame,t,qx,qy,qz,qw,px,py,pz,timescale,paused\n");
            gcsv.Append("GYROFLOW IMU LOG\nversion,1.3\nid,shipbreakervr_head\norientation,XYZ\ntscale,1\ngscale,1\nascale,1\nt,gx,gy,gz,ax,ay,az\n");
        }

        // The eye's edges in tan units (x right, y up) from its projection.
        private static void Tans(Matrix4x4 proj, out float left, out float right, out float down, out float up)
        {
            float m00 = proj.m00, m02 = proj.m02, m11 = proj.m11, m12 = proj.m12;
            if (m11 < 0f)
            {
                m11 = -m11;
                m12 = -m12;
            }
            right = (1f + m02) / m00;
            left = (m02 - 1f) / m00;
            up = (1f + m12) / m11;
            down = (m12 - 1f) / m11;
        }

        // The row of cells, along the eye's own directions at a distance (as VrTrailerOverlay's frame), so it sits at
        // fixed pixels of the eye's image.
        private static void DrawMarker(CommandBuffer cmd, int number, Matrix4x4 toWorld, Matrix4x4 proj)
        {
            if (Mathf.Abs(proj.m00) < 1e-4f || Mathf.Abs(proj.m11) < 1e-4f) return;
            Tans(proj, out var l, out var r, out var d, out var u);
            var width = Mathf.Max(1, UnityEngine.XR.XRSettings.eyeTextureWidth);
            var height = Mathf.Max(1, UnityEngine.XR.XRSettings.eyeTextureHeight);
            var cellX = MarkerPixels / width * (r - l);
            var cellY = MarkerPixels / height * (u - d);
            var x0 = l + MarkerX * (r - l);
            var y0 = d + MarkerY * (u - d);
            var eyeAt = (Vector3)toWorld.GetColumn(3);
            var far = 10f * VrCamera.WorldScale;
            Vector3 P(float x, float y) => eyeAt + toWorld.MultiplyVector(new Vector3(x, y, -1f)) * far;

            Vertices.Clear();
            Colors.Clear();
            Triangles.Clear();
            // A black edge of half a cell round it, so the first white cell stands out on a white background too.
            Cell(P(x0 - cellX * 0.5f, y0 - cellY * 0.5f), P(x0 + cellX * (Bits + 2.5f), y0 - cellY * 0.5f),
                P(x0 + cellX * (Bits + 2.5f), y0 + cellY * 1.5f), P(x0 - cellX * 0.5f, y0 + cellY * 1.5f), Color.black);
            for (var i = 0; i < Bits + 2; i++)
            {
                var white = i == 0 || (i >= 2 && ((number >> (Bits - 1 - (i - 2))) & 1) == 1);
                if (!white) continue;
                var a = x0 + cellX * i;
                Cell(P(a, y0), P(a + cellX, y0), P(a + cellX, y0 + cellY), P(a, y0 + cellY), Color.white);
            }
            if (mesh == null) mesh = new Mesh { name = "ShipbreakerVR Head Track Marker" };
            mesh.Clear();
            mesh.SetVertices(Vertices);
            mesh.SetColors(Colors);
            mesh.SetTriangles(Triangles, 0);
            mesh.bounds = new Bounds(eyeAt, Vector3.one * (far * 4f));
            if (material == null) material = VrUtil.OverlayMaterial();
            cmd.DrawMesh(mesh, Matrix4x4.identity, material, 0, 0);
        }

        private static void Cell(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
        {
            var i = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Vertices.Add(d);
            for (var k = 0; k < 4; k++) Colors.Add(color);
            // Both windings, so it shows whichever way round the eye's matrices face.
            Triangles.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3, i, i + 2, i + 1, i, i + 3, i + 2 });
        }

        // The take is over: the files written on a thread of their own (or right here when the game unloads).
        private static void Stop(string why, bool background)
        {
            if (!active) return;
            active = false;
            Clock.Stop();
            var seconds = Clock.Elapsed.TotalSeconds;
            var count = frames;
            var folder = Folder;
            var file = Path.Combine(folder, name);
            var text = csv.ToString();
            var gyro = gcsv.ToString();
            csv = gcsv = null;
            var mean = count > 1 ? lastTime / (count - 1) * 1000.0 : 0.0;
            Plugin.Log.LogInfo($"Trailer head track: {file}.csv/.gcsv stopped ({why}), {count} frames in {seconds:0.0} s, mean frame {mean:0.00} ms{(smoothingWarned ? "; the OBS mirror's smoothing was on" : "")}");
            void Write()
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllText(file + ".csv", text);
                    File.WriteAllText(file + ".gcsv", gyro);
                    Plugin.Log.LogInfo($"Trailer head track: {file}.csv and .gcsv written ({text.Length / 1024} KB)");
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Trailer head track: {file} not written: {e.Message}");
                }
            }
            if (count == 0) return;
            if (background) ThreadPool.QueueUserWorkItem(_ => Write());
            else Write();
        }
    }
}
