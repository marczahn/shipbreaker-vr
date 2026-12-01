using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.XR;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/skript-build), never part of a release: a camera of its own for the desktop
    // window, which the takes are recorded from (hand-over "Zuschauerkamera", 2026-12-01; Raik, 2026-12-01: on the
    // script build, keyboard and pause menu only, the roll may follow the head, only with the shoot tools). The headset
    // stays as it is: the headset's mirror shakes, is narrow and shows everything the player sees.
    //
    // - Off costs nothing: no camera renders, the window shows the headset's mirror as before.
    // - On: renders at a fixed size (Dreh/ZuschauerBreite x ZuschauerHoehe, 1920x1080) into a texture, a third render next
    //   to the two eyes, named "ShipbreakerVR Spectator" in the render profile (VrRenderProfile's other cameras); the
    //   window shows that texture (letterboxed) instead of the headset's mirror, which is switched off meanwhile. OBS
    //   records the game window (game capture), not the OpenXR mirror. The test scripts' record saves this texture.
    // - Modes (Dreh/ZuschauerModus, Ctrl+Delete): head (follows the head, smoothed), shoulder (behind and above the
    //   right shoulder, for wide shots: the body still has penetrations), fixed (stays where it was in the world); a
    //   script's track spectator leads it (VrTestScript).
    // - Smoothing independent of the frame time, 1 - exp(-k dt), k = Dreh/ZuschauerGlaettung per second (0 off).
    //   Positions in the rig (the playspace, which carries the player through the bay), so flying does not drag the
    //   camera behind; turns in the world, so turning the body with the thrusters is smoothed as well.
    // - Roll (Dreh/ZuschauerRollen): free (the head's roll, smoothed), slowly level, or level with the world's up. Near
    //   straight up or down a level camera keeps its last roll (no flip over the vertical), and past it stays level
    //   upside down rather than rolling half round.
    // - Its own field of view (horizontal), its own near plane (the suit's arms flickered right in front of the head),
    //   the VR camera's volume mask, so VrPerformance's volume switches the same effects off (motion blur, depth of
    //   field, lens distortion, chromatic aberration).
    // Tools moved to it: HUD and lasers hidden in takes (and by the scripts' hud off, lasers off) only on this camera,
    // the headset keeps them; the recording frame (Dreh/Aufnahmerahmen) is the outline of what it shows, drawn 2 m in
    // front of it in both eyes (hidden by the hands, faint behind walls), with a red dot and the time while a take runs;
    // the horizon (Dreh/Horizont) shows its roll in both eyes; the head smoothing (Dreh/KopfGlaettung) stays off, the
    // headset as it is.
    // Ctrl+Insert switches it, Ctrl+Delete the mode.
    internal class VrSpectatorCamera : MonoBehaviour
    {
        static VrSpectatorCamera() => VrSession.OnUnload("spectator camera", Unload);

        public enum Mode { Kopf, Schulter, Fest, Skript }

        // The eye VrUi.GetEye gives this camera: none of the headset's (0 to 7).
        public const int Eye = 8;

        private const float RollK = 1f;
        // Within this angle of straight up or down a level camera keeps its roll; up to Blend it eases back to level.
        private const float NearVertical = 10f;
        private const float Blend = 20f;
        private const float FrameLine = 0.12f;
        private const float LetterHeight = 0.9f;
        private static readonly Color FrameColor = new Color(1f, 1f, 1f, 0.75f);
        private static readonly Color BehindColor = new Color(1f, 1f, 1f, 0.2f);
        private static readonly Color RecordColor = new Color(1f, 0.15f, 0.1f, 0.95f);

        private static VrSpectatorCamera instance;
        private Camera cam;
        private HDAdditionalCameraData hd;
        private RenderTexture texture;
        private bool rendering;
        private Camera copiedFrom;
        private bool copiedHidden;
        private bool started;
        private Vector3 localPosition;
        private Vector3 forward, up;
        private Vector3 fixedPosition;
        private Quaternion fixedRotation;
        private Mode lastMode;
        private readonly List<(XRDisplaySubsystem Display, int Mode)> mirrors = new List<(XRDisplaySubsystem, int)>();

        // A script's settings (VrTestScript), cleared when it ends.
        internal static bool? ScriptOn;
        internal static Mode? ScriptMode;
        internal static float? ScriptSmoothing, ScriptFov;
        internal static VrSettings.SpectatorRoll? ScriptRoll;
        // Where a script's track puts it, in the rig (as the head's pose: meters at world scale 1, tracking space).
        internal static VrTestXr.Pose? ScriptPose;

        // Whether it is wanted (it renders only with VR running and the world shown).
        public static bool Wanted => VrTrailerMark.ToolsOn && (ScriptOn ?? (VrSettings.TrailerSpectator != null && VrSettings.TrailerSpectator.Value));

        // The camera while it renders, else null.
        public static Camera Camera => instance != null && instance.rendering ? instance.cam : null;
        public static bool Active => Camera != null;
        public static bool Is(Camera camera) => camera != null && camera == Camera;
        public static RenderTexture Texture => Active ? instance.texture : null;

        public static Mode CurrentMode => ScriptMode ?? (VrSettings.TrailerSpectatorMode == null ? Mode.Kopf : (Mode)(int)VrSettings.TrailerSpectatorMode.Value);
        private static float Smoothing => ScriptSmoothing ?? (VrSettings.TrailerSpectatorSmoothing == null ? 4f : VrSettings.TrailerSpectatorSmoothing.Value);
        private static float Fov => Mathf.Clamp(ScriptFov ?? (VrSettings.TrailerSpectatorFov == null ? 95f : VrSettings.TrailerSpectatorFov.Value), 20f, 150f);
        private static VrSettings.SpectatorRoll RollMode => ScriptRoll ?? (VrSettings.TrailerSpectatorRoll == null ? VrSettings.SpectatorRoll.Frei : VrSettings.TrailerSpectatorRoll.Value);

        public static void EndScript()
        {
            if (ScriptOn.HasValue || ScriptMode.HasValue || ScriptSmoothing.HasValue || ScriptFov.HasValue || ScriptRoll.HasValue || ScriptPose.HasValue)
                Plugin.Log.LogInfo("Spectator camera: the script's settings end, the config's again");
            ScriptOn = null;
            ScriptMode = null;
            ScriptSmoothing = ScriptFov = null;
            ScriptRoll = null;
            ScriptPose = null;
        }

        // Its pose in the rig now (for a script's glide or track to start from).
        public static VrTestXr.Pose CurrentInRig()
        {
            var vr = VrCamera.Instance;
            if (instance != null && instance.started && vr != null && vr.Camera != null && vr.Camera.transform.parent != null)
            {
                var rig = vr.Camera.transform.parent;
                return new VrTestXr.Pose(instance.localPosition, Quaternion.Inverse(rig.rotation) * Quaternion.LookRotation(instance.forward, instance.up));
            }
            if (vr != null && vr.Camera != null) return new VrTestXr.Pose(vr.Camera.transform.localPosition, vr.Camera.transform.localRotation);
            return new VrTestXr.Pose(new Vector3(0f, 1.7f, 0f), Quaternion.identity);
        }

        // From VrFrame every frame.
        public static void Update()
        {
            if (VrTrailerMark.ToolsOn && VrSettings.TrailerSpectator != null)
            {
                var ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
                if (ctrl && Input.GetKeyDown(KeyCode.Insert))
                {
                    VrSettings.TrailerSpectator.Value = !VrSettings.TrailerSpectator.Value;
                    Plugin.Log.LogInfo($"Spectator camera: {(VrSettings.TrailerSpectator.Value ? "on" : "off")} (Ctrl+Insert){(ScriptOn.HasValue ? $", but the script keeps it {(ScriptOn.Value ? "on" : "off")}" : "")}");
                }
                if (ctrl && Input.GetKeyDown(KeyCode.Delete))
                {
                    var next = (VrSettings.SpectatorMode)(((int)VrSettings.TrailerSpectatorMode.Value + 1) % 3);
                    VrSettings.TrailerSpectatorMode.Value = next;
                    Plugin.Log.LogInfo($"Spectator camera: mode {next} (Ctrl+Delete){(ScriptMode.HasValue ? $", but the script keeps {ScriptMode.Value}" : "")}");
                }
            }
            var vr = VrCamera.Instance;
            var render = Wanted && VrXr.IsRunning && vr != null && vr.Camera != null && !vr.WorldHidden;
            if (render && instance == null) Create();
            if (instance != null) instance.Switch(render, vr);
        }

        private static void Create()
        {
            var go = new GameObject("ShipbreakerVR Spectator");
            DontDestroyOnLoad(go);
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            var data = go.AddComponent<HDAdditionalCameraData>();
            instance = go.AddComponent<VrSpectatorCamera>();
            instance.cam = camera;
            instance.hd = data;
            Plugin.Log.LogInfo("Spectator camera: created");
        }

        private void Switch(bool render, VrCamera vr)
        {
            if (render)
            {
                EnsureTexture();
                // The VR camera's settings again whenever it follows another camera or shows or hides the world.
                if (copiedFrom != vr.GameCamera || copiedHidden != vr.WorldHidden || !rendering) CopySettings(vr);
            }
            if (render == rendering) return;
            rendering = render;
            cam.enabled = render;
            started = false;
            if (render) MirrorOff();
            else MirrorBack();
            Plugin.Log.LogInfo(render
                ? $"Spectator camera: renders {texture.width}x{texture.height}, mode {CurrentMode}, smoothing {Smoothing:0.0}/s, field of view {Fov:0}°, roll {RollMode}; the window shows it, the headset's mirror is off"
                : "Spectator camera: off, the window shows the headset's mirror again");
        }

        private void EnsureTexture()
        {
            var width = Mathf.Clamp(VrSettings.TrailerSpectatorWidth == null ? 1920 : VrSettings.TrailerSpectatorWidth.Value, 320, 7680);
            var height = Mathf.Clamp(VrSettings.TrailerSpectatorHeight == null ? 1080 : VrSettings.TrailerSpectatorHeight.Value, 180, 4320);
            if (texture != null && texture.width == width && texture.height == height) return;
            if (texture != null)
            {
                cam.targetTexture = null;
                texture.Release();
                Destroy(texture);
            }
            texture = new RenderTexture(width, height, 24, GraphicsFormat.R8G8B8A8_SRGB) { name = "ShipbreakerVR Spectator", antiAliasing = 1 };
            texture.Create();
            cam.targetTexture = texture;
        }

        private void CopySettings(VrCamera vr)
        {
            copiedFrom = vr.GameCamera;
            copiedHidden = vr.WorldHidden;
            cam.CopyFrom(vr.Camera);
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.targetTexture = texture;
            cam.ResetProjectionMatrix();
            cam.ResetWorldToCameraMatrix();
            var vrHd = vr.Camera.GetComponent<HDAdditionalCameraData>();
            if (vrHd != null) vrHd.CopyTo(hd);
            // The same volume mask (VrPerformance's volume on our pass layer), but not into the headset.
            hd.xrRendering = false;
            Plugin.Log.LogInfo($"Spectator camera: settings of the VR camera taken (culling mask {cam.cullingMask:X}, volume mask {hd.volumeLayerMask.value:X}, antialiasing {hd.antialiasing})");
        }

        private void OnEnable()
        {
            Application.onBeforeRender += Place;
            StartCoroutine(Present());
        }

        private void OnDisable() => Application.onBeforeRender -= Place;

        // Right before rendering, after the head's tracked pose and the rig (VrCamera) are set.
        private void Place()
        {
            if (!rendering) return;
            var vr = VrCamera.Instance;
            if (vr == null || vr.Camera == null) return;
            var head = vr.Camera.transform;
            var rig = head.parent;
            if (rig == null) return;
            var dt = Time.captureFramerate > 0 ? 1f / Time.captureFramerate : Time.unscaledDeltaTime;
            var k = Smoothing;
            var follow = k <= 0f ? 1f : 1f - Mathf.Exp(-k * dt);
            var mode = CurrentMode;
            if (mode != lastMode)
            {
                if (mode == Mode.Fest && started)
                {
                    fixedPosition = rig.TransformPoint(localPosition);
                    fixedRotation = Quaternion.LookRotation(forward, up);
                }
                Plugin.Log.LogInfo($"Spectator camera: mode {mode}");
                lastMode = mode;
            }

            Vector3 targetLocal;
            Quaternion targetRotation;
            switch (mode)
            {
                case Mode.Schulter:
                {
                    var offset = new Vector3(Setting(VrSettings.TrailerSpectatorShoulderSide, 0.3f), Setting(VrSettings.TrailerSpectatorShoulderUp, 0.25f), -Setting(VrSettings.TrailerSpectatorShoulderBack, 0.8f));
                    targetLocal = head.localPosition + Heading(head.localRotation) * offset;
                    targetRotation = head.rotation;
                    break;
                }
                case Mode.Skript when ScriptPose.HasValue:
                    targetLocal = ScriptPose.Value.Position;
                    targetRotation = rig.rotation * ScriptPose.Value.Rotation;
                    break;
                default:
                    targetLocal = head.localPosition;
                    targetRotation = head.rotation;
                    break;
            }

            if (!started || dt > 0.5f)
            {
                started = true;
                localPosition = targetLocal;
                forward = targetRotation * Vector3.forward;
                up = targetRotation * Vector3.up;
                if (mode == Mode.Fest)
                {
                    fixedPosition = rig.TransformPoint(localPosition);
                    fixedRotation = targetRotation;
                }
            }
            else
            {
                localPosition = Vector3.Lerp(localPosition, targetLocal, follow);
                forward = Vector3.Slerp(forward, targetRotation * Vector3.forward, follow).normalized;
            }

            // The roll: the head's, or level with the world's up (upside down past the vertical).
            var roll = RollMode;
            Vector3 wantUp;
            float rollFollow;
            if (roll == VrSettings.SpectatorRoll.Frei)
            {
                wantUp = targetRotation * Vector3.up;
                rollFollow = follow;
            }
            else
            {
                wantUp = Vector3.Dot(up, Vector3.up) >= 0f ? Vector3.up : Vector3.down;
                rollFollow = roll == VrSettings.SpectatorRoll.Gerade ? 1f : 1f - Mathf.Exp(-RollK * dt);
                var fromVertical = Mathf.Acos(Mathf.Clamp(Mathf.Abs(Vector3.Dot(forward, Vector3.up)), 0f, 1f)) * Mathf.Rad2Deg;
                rollFollow *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(NearVertical, Blend, fromVertical));
            }
            var newUp = Vector3.ProjectOnPlane(Vector3.Slerp(up, wantUp, rollFollow), forward);
            if (newUp.sqrMagnitude < 1e-6f) newUp = Vector3.ProjectOnPlane(targetRotation * Vector3.up, forward);
            if (newUp.sqrMagnitude > 1e-8f) up = newUp.normalized;

            if (mode == Mode.Fest) transform.SetPositionAndRotation(fixedPosition, fixedRotation);
            else transform.SetPositionAndRotation(rig.TransformPoint(localPosition), Quaternion.LookRotation(forward, up));

            var aspect = (float)texture.width / texture.height;
            cam.aspect = aspect;
            cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(Fov, aspect);
            cam.nearClipPlane = Setting(VrSettings.TrailerSpectatorNear, 0.15f) * VrCamera.WorldScale;
            cam.farClipPlane = vr.Camera.farClipPlane;
        }

        private static float Setting(BepInEx.Configuration.ConfigEntry<float> entry, float fallback) => entry == null ? fallback : entry.Value;

        private static Quaternion Heading(Quaternion rotation)
        {
            var ahead = rotation * Vector3.forward;
            ahead.y = 0f;
            if (ahead.sqrMagnitude < 1e-4f)
            {
                ahead = rotation * Vector3.up;
                ahead.y = 0f;
            }
            return ahead.sqrMagnitude < 1e-8f ? Quaternion.identity : Quaternion.LookRotation(ahead, Vector3.up);
        }

        // The texture in the window, after everything else is drawn there (the headset's mirror is off anyway).
        private IEnumerator Present()
        {
            var end = new WaitForEndOfFrame();
            while (true)
            {
                yield return end;
                if (!rendering || texture == null) continue;
                RenderTexture.active = null;
                GL.PushMatrix();
                GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
                GL.Clear(true, true, Color.black);
                float width = Screen.width, height = Screen.height;
                var aspect = (float)texture.width / texture.height;
                var rect = width / height > aspect
                    ? new Rect((width - height * aspect) * 0.5f, 0f, height * aspect, height)
                    : new Rect(0f, (height - width / aspect) * 0.5f, width, width / aspect);
                Graphics.DrawTexture(rect, texture);
                GL.PopMatrix();
            }
        }

        // The headset's mirror in the window off while this camera renders (each display's preferred blit mode, as HDRP
        // asks for it), back as it was after.
        private void MirrorOff()
        {
            var displays = new List<XRDisplaySubsystem>();
            SubsystemManager.GetInstances(displays);
            mirrors.Clear();
            foreach (var display in displays)
            {
                if (!display.running) continue;
                mirrors.Add((display, display.GetPreferredMirrorBlitMode()));
                display.SetPreferredMirrorBlitMode(XRMirrorViewBlitMode.None);
            }
            Plugin.Log.LogInfo($"Spectator camera: the headset's mirror off on {mirrors.Count} display(s)");
        }

        private void MirrorBack()
        {
            foreach (var (display, mode) in mirrors)
                if (display != null && display.running) display.SetPreferredMirrorBlitMode(mode);
            mirrors.Clear();
        }

        // A test script's record: the texture as NAME\00001.png and so on, read back from the GPU and written beside the
        // game (a few frames later); the file name is fixed when asked.
        public static bool SavePng(string path)
        {
            var texture = Texture;
            if (texture == null) return false;
            int width = texture.width, height = texture.height;
            AsyncGPUReadback.Request(texture, 0, TextureFormat.RGBA32, request =>
            {
                if (request.hasError)
                {
                    Plugin.Log.LogWarning($"Spectator camera: could not read {Path.GetFileName(path)} back");
                    return;
                }
                var pixels = request.GetData<byte>().ToArray();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { File.WriteAllBytes(path, ImageConversion.EncodeArrayToPNG(pixels, GraphicsFormat.R8G8B8A8_SRGB, (uint)width, (uint)height)); }
                    catch (System.Exception e) { Plugin.Log.LogWarning($"Spectator camera: {Path.GetFileName(path)}: {e.Message}"); }
                });
            });
            return true;
        }

        // The recording frame in the headset (both eyes, from VrUiPass for the VR camera): the outline of what this
        // camera shows, FrameDistance in front of it, with a small cross in the middle, thirds if wanted, and a red dot
        // and the time while a take or a script's record runs. Hidden by what lies closer (the hands), faint behind.
        private static Mesh frameMesh;
        private static Material frameFront, frameBehind;
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Triangles = new List<int>();

        public static void DrawFrame(CustomPassContext context, Camera vrCamera)
        {
            if (!Active || vrCamera == null || context.hdCamera.camera != vrCamera) return;
            if (VrSettings.TrailerFrame == null || !VrSettings.TrailerFrame.Value) return;
            var camera = instance.cam;
            var t = camera.transform;
            var distance = Setting(VrSettings.TrailerSpectatorFrameDistance, 2f) * VrCamera.WorldScale;
            var halfHeight = distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var halfWidth = halfHeight * camera.aspect;
            var middle = t.position + t.forward * distance;
            Vector3 right = t.right, upward = t.up;
            var line = distance * Mathf.Tan(FrameLine * Mathf.Deg2Rad);

            Vertices.Clear();
            Colors.Clear();
            Triangles.Clear();
            Vector3 P(float x, float y) => middle + right * x + upward * y;
            Bar(P(-halfWidth, halfHeight), P(halfWidth, halfHeight), line, FrameColor);
            Bar(P(-halfWidth, -halfHeight), P(halfWidth, -halfHeight), line, FrameColor);
            Bar(P(-halfWidth, -halfHeight), P(-halfWidth, halfHeight), line, FrameColor);
            Bar(P(halfWidth, -halfHeight), P(halfWidth, halfHeight), line, FrameColor);
            var cross = halfHeight * 0.03f;
            Bar(P(-cross, 0f), P(cross, 0f), line, FrameColor);
            Bar(P(0f, -cross), P(0f, cross), line, FrameColor);
            if (VrSettings.TrailerSpectatorThirds != null && VrSettings.TrailerSpectatorThirds.Value)
            {
                var thirds = new Color(1f, 1f, 1f, 0.35f);
                for (var i = -1; i <= 1; i += 2)
                {
                    Bar(P(i * halfWidth / 3f, -halfHeight), P(i * halfWidth / 3f, halfHeight), line * 0.7f, thirds);
                    Bar(P(-halfWidth, i * halfHeight / 3f), P(halfWidth, i * halfHeight / 3f), line * 0.7f, thirds);
                }
            }
            if (RecordingSince(out var since))
            {
                var pixel = distance * Mathf.Tan(LetterHeight * Mathf.Deg2Rad) / 7f;
                var corner = P(-halfWidth, halfHeight) + right * (pixel * 4f) - upward * (pixel * 4f);
                Dot(corner + right * (pixel * 3.5f) - upward * (pixel * 3.5f), pixel * 3.5f, RecordColor);
                var seconds = Mathf.Max(0f, Time.unscaledTime - since);
                var text = $"{(int)(seconds / 60f)}:{(int)(seconds % 60f):00}";
                Letters(text, corner + right * (pixel * 9f), right, upward, pixel, RecordColor);
            }

            if (frameMesh == null)
            {
                frameMesh = new Mesh { name = "ShipbreakerVR Spectator Frame", hideFlags = HideFlags.HideAndDontSave };
                frameMesh.MarkDynamic();
            }
            frameMesh.Clear();
            frameMesh.SetVertices(Vertices);
            frameMesh.SetColors(Colors);
            frameMesh.SetTriangles(Triangles, 0);
            frameMesh.bounds = new Bounds(middle, Vector3.one * (halfWidth + halfHeight) * 4f);
            if (frameFront == null) frameFront = VrUtil.DepthTestedMaterial(Color.white);
            if (frameBehind == null) frameBehind = VrUtil.OverlayMaterial(new Color(1f, 1f, 1f, BehindColor.a / FrameColor.a));

            VrUi.GetEye(context.hdCamera, out var view, out var proj);
            var cmd = context.cmd;
            cmd.SetRenderTarget(context.cameraColorBuffer, context.cameraDepthBuffer, 0, CubemapFace.Unknown, -1);
            cmd.SetViewport(new Rect(0, 0, context.hdCamera.actualWidth, context.hdCamera.actualHeight));
            cmd.SetViewProjectionMatrices(view, proj);
            cmd.DrawMesh(frameMesh, Matrix4x4.identity, frameBehind, 0, 0);
            cmd.DrawMesh(frameMesh, Matrix4x4.identity, frameFront, 0, 0);
            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            context.renderContext.SetupCameraProperties(context.hdCamera.camera, true);
        }

        // Since when a take (X+A, Ctrl+F9) or a script's record runs (unscaled time).
        private static bool RecordingSince(out float since)
        {
            since = 0f;
            if (VrTrailerMark.Recording)
            {
                since = VrTrailerMark.TakeStart;
                return true;
            }
            if (VrTestScript.RecordingSince >= 0f)
            {
                since = VrTestScript.RecordingSince;
                return true;
            }
            return false;
        }

        private static void Bar(Vector3 a, Vector3 b, float width, Color color)
        {
            var along = b - a;
            var toCamera = instance.cam.transform.forward;
            var side = Vector3.Cross(along, toCamera).normalized * (width * 0.5f);
            Quad(a - side, a + side, b + side, b - side, color);
        }

        private static void Dot(Vector3 at, float radius, Color color)
        {
            const int sides = 16;
            var t = instance.cam.transform;
            var start = Vertices.Count;
            Vertices.Add(at);
            Colors.Add(color);
            for (var i = 0; i < sides; i++)
            {
                var angle = i * Mathf.PI * 2f / sides;
                Vertices.Add(at + (t.right * Mathf.Cos(angle) + t.up * Mathf.Sin(angle)) * radius);
                Colors.Add(color);
            }
            for (var i = 0; i < sides; i++)
            {
                var a = start + 1 + i;
                var b = start + 1 + (i + 1) % sides;
                Triangles.Add(start);
                Triangles.Add(a);
                Triangles.Add(b);
                Triangles.Add(start);
                Triangles.Add(b);
                Triangles.Add(a);
            }
        }

        // 5 by 7 pixel letters (VrTrailerCounter's font), their top left corner at the point.
        private static void Letters(string text, Vector3 at, Vector3 across, Vector3 upward, float pixel, Color color)
        {
            for (var i = 0; i < text.Length; i++)
            {
                var rows = VrTrailerCounter.Glyph(text[i]);
                if (rows == null) continue;
                var left = at + across * (i * 6f * pixel);
                for (var row = 0; row < 7; row++)
                    for (var col = 0; col < 5; col++)
                    {
                        if (rows[row][col] != '#') continue;
                        var x0 = left + across * (col * pixel);
                        var x1 = left + across * ((col + 1) * pixel);
                        var top = -upward * (row * pixel);
                        var bottom = -upward * ((row + 1) * pixel);
                        Quad(x0 + bottom, x0 + top, x1 + top, x1 + bottom, color);
                    }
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
            // Both windings, so it draws whichever way it faces.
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

        private static void Unload()
        {
            EndScript();
            if (instance != null)
            {
                instance.MirrorBack();
                if (instance.texture != null)
                {
                    instance.cam.targetTexture = null;
                    instance.texture.Release();
                    Destroy(instance.texture);
                }
                DestroyImmediate(instance.gameObject);
                instance = null;
            }
            if (frameMesh != null) Destroy(frameMesh);
            if (frameFront != null) Destroy(frameFront);
            if (frameBehind != null) Destroy(frameBehind);
            frameMesh = null;
            frameFront = frameBehind = null;
        }
    }
}
