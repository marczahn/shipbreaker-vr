using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShipbreakerVR
{
    // Komfort/Bewegungsvignette (Raik, 2026-12-07): while the body is turned or moved by anything but the real head
    // (the stick, rolling, thrust, the grapple, the hands, a blow), the edge of the view darkens, so only its middle
    // stays clear; the edge's movement is what upsets the stomach most. How much follows how fast the rig turns and
    // speeds up (and a little how fast it goes), faded in and out over about a quarter of a second.
    // - Measured on the rig (VrCamera's parent), which carries the head's tracking space through the world: what the
    //   real head does is inside it and does not count.
    // - Drawn in our UI pass under the HUD (VrUiPass), for each eye around that eye's own straight ahead (the head's
    //   forward from the eye), as a ring at a meter: clear inside the free angle, black from FadeBand beyond it on.
    internal static class VrVignette
    {
        public enum Strength { Aus, Leicht, Mittel, Stark }

        // Half the angle left clear at full darkening, in degrees: about 85, 70 and 55 % of a Quest's 100 degrees.
        private static readonly float[] Free = { 0f, 42f, 35f, 28f };
        private const float FadeBand = 14f;
        private const int Segments = 64;
        private const float Outer = 12f;
        // Turning (degrees per second), speeding up (m/s²) and speed (m/s) from which it starts and where it is full.
        private const float TurnFrom = 4f, TurnFull = 45f;
        private const float SpeedUpFrom = 0.4f, SpeedUpFull = 4f;
        private const float SpeedFrom = 1.5f, SpeedFull = 10f, SpeedShare = 0.5f;
        // Seconds to fade in and out (exponential).
        private const float Fade = 0.08f;
        // A rig moved farther than this in a frame was put somewhere (a load, docking): no motion.
        private const float Jump = 3f;

        private static Mesh ring;
        private static Material material;
        private static float shown;
        private static Vector3 lastPosition, lastVelocity;
        private static Quaternion lastRotation;
        private static bool known;
        private static float smoothedSpeedUp;
        private static int logs;

        private static Strength Level => VrSettings.Vignette != null ? VrSettings.Vignette.Value : Strength.Aus;

        // From VrFrame once the rig is placed for the frame.
        public static void Measure()
        {
            var vr = VrCamera.Instance;
            var rig = vr != null ? vr.transform.parent : null;
            var dt = Time.unscaledDeltaTime;
            if (rig == null || Level == Strength.Aus || !VrXr.IsRunning || dt <= 1e-5f)
            {
                known = false;
                shown = 0f;
                return;
            }
            var scale = Mathf.Max(VrCamera.WorldScale, 1e-3f);
            var position = rig.position / scale;
            var rotation = rig.rotation;
            var target = 0f;
            if (known && (position - lastPosition).magnitude < Jump && !vr.WorldHidden)
            {
                var velocity = (position - lastPosition) / dt;
                var turn = Quaternion.Angle(lastRotation, rotation) / dt;
                var speedUp = (velocity - lastVelocity).magnitude / dt;
                smoothedSpeedUp = Mathf.Lerp(smoothedSpeedUp, speedUp, 1f - Mathf.Exp(-dt / 0.05f));
                target = Mathf.Max(Share(turn, TurnFrom, TurnFull),
                    Mathf.Max(Share(smoothedSpeedUp, SpeedUpFrom, SpeedUpFull), Share(velocity.magnitude, SpeedFrom, SpeedFull) * SpeedShare));
                lastVelocity = velocity;
            }
            else
            {
                lastVelocity = Vector3.zero;
                smoothedSpeedUp = 0f;
            }
            lastPosition = position;
            lastRotation = rotation;
            known = true;
            var before = shown;
            shown = Mathf.Lerp(shown, target, 1f - Mathf.Exp(-dt / Fade));
            if (before < 0.5f && shown >= 0.5f && logs < 20)
            {
                logs++;
                Plugin.Log.LogInfo($"Vignette: darkening the edge ({Level}, {Free[(int)Level] * 2f:0} degrees left clear)");
            }
        }

        private static float Share(float value, float from, float full) => Mathf.Clamp01((value - from) / (full - from));

        // From VrUiPass, for each eye, before the HUD.
        public static void Draw(CustomPassContext context, Camera vrCamera)
        {
            var vr = VrCamera.Instance;
            if (vrCamera == null || vr == null || context.hdCamera.camera != vrCamera || !VrXr.IsRunning) return;
            if (Level == Strength.Aus || shown < 0.01f || vr.WorldHidden) return;
            if (ring == null) ring = MakeRing();
            if (material == null) material = VrUtil.OverlayMaterial(Color.black);
            var free = Free[(int)Level] * Mathf.Deg2Rad;
            var inner = Mathf.Tan(free);
            var outer = Mathf.Tan(Mathf.Min(free + FadeBand * Mathf.Deg2Rad, 80f * Mathf.Deg2Rad));
            material.color = new Color(0f, 0f, 0f, shown);

            VrUi.GetEye(context.hdCamera, out var view, out var proj);
            var eyeAt = view.inverse.MultiplyPoint(Vector3.zero);
            var head = vr.transform;
            var distance = VrCamera.WorldScale;
            // The ring's inner circle at radius 1 and its fade's end at radius 2 in the mesh: stretched here to the angles.
            var frame = Matrix4x4.TRS(eyeAt, head.rotation, Vector3.one * distance) * Matrix4x4.Translate(Vector3.forward);
            SetRadii(inner, outer);

            var cmd = context.cmd;
            cmd.SetRenderTarget(context.cameraColorBuffer, 0, CubemapFace.Unknown, -1);
            cmd.SetViewport(new Rect(0, 0, context.hdCamera.actualWidth, context.hdCamera.actualHeight));
            cmd.SetViewProjectionMatrices(view, proj);
            cmd.DrawMesh(ring, frame, material, 0, 0);
            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            context.renderContext.SetupCameraProperties(context.hdCamera.camera, true);
        }

        private static float madeInner = -1f, madeOuter = -1f;

        // The ring's vertices: Segments around at the inner radius (clear), at the outer (black) and far out (black).
        private static void SetRadii(float inner, float outer)
        {
            if (Mathf.Approximately(inner, madeInner) && Mathf.Approximately(outer, madeOuter)) return;
            madeInner = inner;
            madeOuter = outer;
            var vertices = new Vector3[Segments * 3];
            for (var i = 0; i < Segments; i++)
            {
                var a = i * Mathf.PI * 2f / Segments;
                var way = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                vertices[i] = way * inner;
                vertices[Segments + i] = way * outer;
                vertices[Segments * 2 + i] = way * Outer;
            }
            ring.vertices = vertices;
            ring.RecalculateBounds();
        }

        private static Mesh MakeRing()
        {
            var mesh = new Mesh { name = "ShipbreakerVR Vignette", hideFlags = HideFlags.HideAndDontSave };
            var vertices = new Vector3[Segments * 3];
            var colors = new Color[Segments * 3];
            for (var i = 0; i < Segments; i++)
            {
                colors[i] = new Color(1f, 1f, 1f, 0f);
                colors[Segments + i] = Color.white;
                colors[Segments * 2 + i] = Color.white;
            }
            var triangles = new int[Segments * 12];
            var t = 0;
            for (var band = 0; band < 2; band++)
                for (var i = 0; i < Segments; i++)
                {
                    var j = (i + 1) % Segments;
                    int a = band * Segments + i, b = band * Segments + j, c = (band + 1) * Segments + i, d = (band + 1) * Segments + j;
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = triangles;
            madeInner = madeOuter = -1f;
            return mesh;
        }
    }
}
