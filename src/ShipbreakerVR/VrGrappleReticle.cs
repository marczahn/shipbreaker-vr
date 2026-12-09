using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BBI.Unity.Game;
using BBI.Unity.Game.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace ShipbreakerVR
{
    // The grapple's target display (Gameplay > Tools > Target display (grapple), on by default): the game's own grapple
    // crosshair of the flat game (GrappleCrosshairController: icon, grips, denied image, center dot, thrust indicators,
    // distance in meters, in the game's colors for in range, out of range, not hookable and nothing) shows where the
    // grapple's laser hits, as if projected onto the visor, like the box a fighter jet's HUD puts around a target
    // (Raik, 2026-12-08). Before, it was hidden while the hand aims (VrCrosshair), since it marked where the head looks.
    // - The game judges its target from the hand: GrappleCrosshairController.Update casts from its own camera field
    //   PlayerCamera, which AimPatch does not reach; a transpiler loads the grapple's aim camera there (ViewFrom), so the
    //   distance, the colors and the lock sound go by what the hand points at.
    // - The game keeps drawing it into the HUD texture, in the middle (UpdateCrosshair is held there; where it snaps to,
    //   the grapple's own marker in the world shows). A fixed box around the middle of the HUD (Reach) is left out of the
    //   visor (a frame of four bands around it), and that part of the HUD texture is drawn once more around the laser's
    //   point, at the same angular size as on the visor.
    // - It lives on the visor: where it would reach past the edge of the HUD's area it is cut off there, first half, then
    //   gone; it does not follow the laser to the edge of the view.
    // - Depth: up to TargetDepthNear (5 m) it lies at the distance of the laser's point, so it is not seen double when
    //   the eyes look at the target; between that and TargetDepthFar (10 m) it glides to infinity (in diopters, 1/d,
    //   smoothly), and beyond it lies at infinity like a skybox; with nothing hit (aimed into the sky) it is not shown. Changes in depth glide over about
    //   0.15 s. Per eye the direction to the point is that from the head, shifted by the eye's offset times the diopters.
    // The cyan dot of the laser stays (Raik).
    internal static class VrGrappleReticle
    {
        static VrGrappleReticle() => VrSession.OnUnload("grapple target display", Release);

        // The box around the middle of the HUD that is taken, half its height as a share of the HUD's height.
        private const float Reach = 0.1f;
        // Time constant of the depth's glide; settled after about three of it.
        private const float DepthGlide = 0.05f;
        // The laser's point must lie at least this far in front of the visor (cosine of the angle to its forward).
        private const float MinFacing = 0.05f;

        // Whether the game's grapple crosshair is shown at the laser's point now (settled each frame in Settle); while it
        // is, VrCrosshair leaves its graphics visible in the HUD texture.
        public static bool Copying { get; private set; }

        private static bool Wanted => VrSettings.GrappleTargetDisplay != null && VrSettings.GrappleTargetDisplay.Value;

        // The rectangle the crosshair covers on the visor, in the visor quad's coordinates (-0.5 to 0.5, up positive).
        private static Rect source;
        private static bool measured;

        // Built once a frame for both eyes.
        private static int builtFrame = -1;
        private static bool holedReady;
        private static bool drawn;
        private static bool drawnBefore;
        private static float diopters;
        private static Vector3 head;
        private static Vector3 direction;
        private static float reach;
        private static Vector3 right, up, forward;
        private static Vector2 copyCenter;
        private static Vector2 copySize;
        private static Mesh holed;
        private static Mesh copy;
        private static bool loggedFirst;
        private static bool loggedParts;
        private static int copyingFrames;

        private static readonly Vector3[] corners = new Vector3[4];
        private static readonly List<Vector3> vertices = new List<Vector3>();
        private static readonly List<Vector2> uvs = new List<Vector2>();
        private static readonly List<Color> colors = new List<Color>();
        private static readonly List<int> triangles = new List<int>();

        // What GrappleCrosshairController.Update looks through instead of its PlayerCamera: the grapple's aim camera while
        // a hand holds the grapple and the target display is on.
        public static Camera ViewFrom(GrappleCrosshairController reticle)
        {
            if (Wanted && VrAim.Active
                && (VrToolModels.Equipped == EquipmentController.Equipment.GrappleHook || VrDualTools.Second == EquipmentController.Equipment.GrappleHook))
            {
                var camera = VrAim.CameraFor((int)GameTools.Family.Grapple);
                if (camera != null) return camera;
            }
            return reticle.PlayerCamera;
        }

        // From VrCrosshair.LateUpdate, after the game's UI has updated: whether the crosshair is shown at the laser's point,
        // and the rectangle the shown graphics cover on the HUD. reticle null: hand aiming is off.
        public static void Settle(GrappleCrosshairController reticle, List<Graphic> shown)
        {
            Copying = false;
            measured = false;
            if (reticle == null || !Wanted || !VrAim.Aiming || VrToolModels.Equipped != EquipmentController.Equipment.GrappleHook)
            {
                copyingFrames = 0;
                return;
            }
            Copying = true;
            var canvas = reticle.HUDCanvas;
            var camera = canvas != null && canvas.worldCamera != null ? canvas.worldCamera : reticle.HUDCamera;
            if (camera == null || camera.pixelWidth <= 0 || camera.pixelHeight <= 0) return;
            // A fixed box around the middle of the HUD is taken, not the graphics' own rectangles: those were no help
            // (Raik, 2026-12-08: first three quarters of the HUD followed the laser, then the icon measured at no size
            // at all), and the triangles the game shows around a part it can tear off sit in the middle too, put there
            // through the hand's aim camera; with the graphics' rectangles they stayed behind in the middle.
            var middle = reticle.HUDCanvasRect != null ? (Vector2)camera.WorldToViewportPoint(CanvasMiddle(reticle)) : new Vector2(0.5f, 0.5f);
            var box = new Vector2(Reach * camera.pixelHeight / camera.pixelWidth, Reach);
            if (!Clip(Rect.MinMaxRect(middle.x - box.x - 0.5f, middle.y - box.y - 0.5f, middle.x + box.x - 0.5f, middle.y + box.y - 0.5f), out source)) return;
            // Once, two seconds in: what is drawn in the box, to see what the copy carries.
            copyingFrames++;
            if (!loggedParts && copyingFrames > 2f / Mathf.Max(Time.unscaledDeltaTime, 1e-3f) && copyingFrames > 30) LogParts(camera, middle, box);
            measured = true;
        }

        private static void LogParts(Camera camera, Vector2 middle, Vector2 box)
        {
            loggedParts = true;
            var parts = new List<string>();
            foreach (var graphic in Object.FindObjectsOfType<Graphic>())
            {
                if (!graphic.isActiveAndEnabled || graphic.canvasRenderer.GetAlpha() <= 0f || graphic.color.a <= 0.01f) continue;
                var canvas = graphic.canvas;
                if (canvas == null || canvas.rootCanvas.renderMode == RenderMode.WorldSpace) continue;
                ViewportRect(graphic, camera, out var low, out var high);
                var center = (low + high) * 0.5f;
                if (Mathf.Abs(center.x - middle.x) > box.x || Mathf.Abs(center.y - middle.y) > box.y) continue;
                parts.Add($"'{VrUtil.Chain(graphic.transform, 4)}' {(high.x - low.x) * camera.pixelWidth:0}x{(high.y - low.y) * camera.pixelHeight:0} px");
            }
            Plugin.Log.LogInfo($"Grapple target display: HUD {camera.pixelWidth}x{camera.pixelHeight}, middle at {middle.x:0.000}/{middle.y:0.000}, box {2f * Reach:0.00} of its height; drawn in the box: {(parts.Count == 0 ? "nothing" : string.Join(", ", parts))}");
        }

        // The middle of the HUD canvas in the world.
        internal static Vector3 CanvasMiddle(GrappleCrosshairController reticle)
        {
            var rect = reticle.HUDCanvasRect;
            return rect.TransformPoint(rect.rect.center);
        }

        private static void ViewportRect(Graphic graphic, Camera camera, out Vector2 low, out Vector2 high)
        {
            graphic.rectTransform.GetWorldCorners(corners);
            low = new Vector2(float.MaxValue, float.MaxValue);
            high = new Vector2(float.MinValue, float.MinValue);
            foreach (var corner in corners)
            {
                var point = (Vector2)camera.WorldToViewportPoint(corner);
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }
        }

        // From VrUi.Draw for each eye, before the visor: the visor's mesh with a hole where the crosshair is, null for
        // the whole visor. Once a frame it also works out where the copy goes. visor: the visor quad's matrix; at: the
        // head; flip: the quad's UVs flipped (UiSpiegeln).
        // bend: how much the visor is bent (VisorBend); the hole's edges bend with it.
        public static Mesh Visor(Matrix4x4 visor, Vector3 at, bool flip, float bend = 0f)
        {
            if (builtFrame != Time.frameCount)
            {
                builtFrame = Time.frameCount;
                Prepare(visor, at, flip, bend);
            }
            return holedReady ? holed : null;
        }

        // For each eye, after the visor: that part of the HUD texture around the laser's point. eye: this eye's position.
        public static void Draw(CommandBuffer cmd, Vector3 eye, Material material)
        {
            if (!drawn || copy == null) return;
            var scale = Mathf.Max(VrCamera.WorldScale, 1e-4f);
            var toPoint = (direction + diopters / scale * (head - eye)).normalized;
            var center = eye + toPoint * reach + right * copyCenter.x + up * copyCenter.y;
            var matrix = Matrix4x4.identity;
            matrix.SetColumn(0, right * copySize.x);
            matrix.SetColumn(1, up * copySize.y);
            matrix.SetColumn(2, forward);
            matrix.SetColumn(3, new Vector4(center.x, center.y, center.z, 1f));
            cmd.DrawMesh(copy, matrix, material, 0, 0);
        }

        private static void Prepare(Matrix4x4 visor, Vector3 at, bool flip, float bend)
        {
            holedReady = false;
            var before = drawnBefore;
            drawn = false;
            drawnBefore = false;
            if (!Copying || !measured) return;

            if (holed == null) holed = Dynamic("ShipbreakerVR Visor with target display hole");
            Holed(source, flip, bend);
            holedReady = true;

            // Aimed into nothing (into the sky), it is gone: at infinity it stood off the laser's end and looked odd (Raik).
            if (!VrAim.TryGetGrappleBeam(out var end, out var hit) || !hit) return;
            head = at;
            Vector3 center = visor.GetColumn(3);
            var across = (Vector3)visor.GetColumn(0);
            var upward = (Vector3)visor.GetColumn(1);
            var width = across.magnitude;
            var height = upward.magnitude;
            if (width <= 1e-6f || height <= 1e-6f) return;
            forward = ((Vector3)visor.GetColumn(2)).normalized;
            direction = end - head;
            var distance = direction.magnitude;
            if (distance <= 1e-4f) return;
            direction /= distance;
            var facing = Vector3.Dot(direction, forward);
            if (facing < MinFacing) return;
            var plane = Vector3.Dot(center - head, forward);
            if (plane <= 1e-4f) return;
            reach = plane / facing;

            // Where the laser's point lies on the visor, seen from the head, and the part of the crosshair around it
            // that stays on the visor.
            var onVisor = head + direction * reach - center;
            var point = new Vector2(Vector3.Dot(onVisor, across) / (width * width), Vector3.Dot(onVisor, upward) / (height * height));
            var shift = point - source.center;
            var moved = new Rect(source.position + shift, source.size);
            if (!Clip(moved, out var shown)) return;
            var from = new Rect(shown.position - shift, shown.size);
            if (copy == null) copy = Dynamic("ShipbreakerVR Grapple target display");
            Copy(from, flip);

            right = across / width;
            up = upward / height;
            copyCenter = new Vector2((shown.center.x - point.x) * width, (shown.center.y - point.y) * height);
            copySize = new Vector2(shown.width * width, shown.height * height);
            // Its depth, in diopters of tracked meters; glides, but starts where it belongs.
            var target = Diopters(distance / Mathf.Max(VrCamera.WorldScale, 1e-4f));
            diopters = before ? Mathf.Lerp(diopters, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime / DepthGlide)) : target;
            drawn = true;
            drawnBefore = true;
            if (!loggedFirst)
            {
                loggedFirst = true;
                Plugin.Log.LogInfo($"Grapple target display drawn at the laser's point: {source.width:0.000} x {source.height:0.000} of the visor, " +
                    $"{distance:0.0} m, depth limits {VrSettings.TargetDepthNear.Value:0.#} to {VrSettings.TargetDepthFar.Value:0.#} m");
            }
        }

        // 1/d up to the near limit, gliding to 0 (infinity) at the far limit.
        internal static float Diopters(float meters)
        {
            var near = Mathf.Max(0.1f, VrSettings.TargetDepthNear != null ? VrSettings.TargetDepthNear.Value : 5f);
            var far = Mathf.Max(near + 0.1f, VrSettings.TargetDepthFar != null ? VrSettings.TargetDepthFar.Value : 10f);
            return DioptersBetween(meters, near, far);
        }

        internal static float DioptersBetween(float meters, float near, float far)
        {
            if (meters <= near) return 1f / Mathf.Max(meters, 0.05f);
            if (meters >= far) return 0f;
            return (1f - Mathf.SmoothStep(0f, 1f, (meters - near) / (far - near))) / near;
        }

        // Whether a point of the world lies within the visor's frame seen from the head, the frame the target display is
        // cut off at: the Splitsaw's line dots, put in by the HUD as well, end there too (Raik, 2026-12-09).
        internal static bool OnVisor(Matrix4x4 visor, Vector3 head, Vector3 point)
        {
            Vector3 center = visor.GetColumn(3);
            var across = (Vector3)visor.GetColumn(0);
            var upward = (Vector3)visor.GetColumn(1);
            var width = across.magnitude;
            var height = upward.magnitude;
            if (width <= 1e-6f || height <= 1e-6f) return false;
            var ahead = ((Vector3)visor.GetColumn(2)).normalized;
            var toPoint = point - head;
            var distance = toPoint.magnitude;
            if (distance <= 1e-4f) return false;
            toPoint /= distance;
            var facing = Vector3.Dot(toPoint, ahead);
            var plane = Vector3.Dot(center - head, ahead);
            if (facing < MinFacing || plane <= 1e-4f) return false;
            var onVisor = head + toPoint * (plane / facing) - center;
            return Mathf.Abs(Vector3.Dot(onVisor, across) / (width * width)) <= 0.5f
                && Mathf.Abs(Vector3.Dot(onVisor, upward) / (height * height)) <= 0.5f;
        }

        // The part of a rectangle on the visor (-0.5 to 0.5); false if none.
        internal static bool Clip(Rect rect, out Rect clipped)
        {
            clipped = Rect.MinMaxRect(Mathf.Max(rect.xMin, -0.5f), Mathf.Max(rect.yMin, -0.5f), Mathf.Min(rect.xMax, 0.5f), Mathf.Min(rect.yMax, 0.5f));
            return clipped.width > 1e-5f && clipped.height > 1e-5f;
        }

        // The visor as four bands around the hole, with the visor quad's UVs (VrUi.CreateQuad).
        private static void Holed(Rect hole, bool flip, float bend)
        {
            Begin();
            Band(-0.5f, -0.5f, 0.5f, hole.yMin, flip, bend);
            Band(-0.5f, hole.yMax, 0.5f, 0.5f, flip, bend);
            Band(-0.5f, hole.yMin, hole.xMin, hole.yMax, flip, bend);
            Band(hole.xMax, hole.yMin, 0.5f, hole.yMax, flip, bend);
            End(holed);
        }

        private static void Band(float x0, float y0, float x1, float y1, bool flip, float bend)
        {
            if (x1 - x0 <= 1e-6f || y1 - y0 <= 1e-6f) return;
            VisorBend.AddGrid(new Rect(x0, y0, x1 - x0, y1 - y0), bend, (x, y) => Uv(x, y, flip), vertices, uvs, colors, triangles);
        }

        // One quad of unit size around its center, showing that part of the visor.
        private static void Copy(Rect from, bool flip)
        {
            Begin();
            Quad(new Rect(-0.5f, -0.5f, 1f, 1f), from, flip);
            End(copy);
        }

        private static void Quad(Rect at, Rect from, bool flip)
        {
            var first = vertices.Count;
            vertices.Add(new Vector3(at.xMin, at.yMin, 0f));
            vertices.Add(new Vector3(at.xMax, at.yMin, 0f));
            vertices.Add(new Vector3(at.xMax, at.yMax, 0f));
            vertices.Add(new Vector3(at.xMin, at.yMax, 0f));
            uvs.Add(Uv(from.xMin, from.yMin, flip));
            uvs.Add(Uv(from.xMax, from.yMin, flip));
            uvs.Add(Uv(from.xMax, from.yMax, flip));
            uvs.Add(Uv(from.xMin, from.yMax, flip));
            for (var i = 0; i < 4; i++) colors.Add(Color.white);
            triangles.AddRange(new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
        }

        // The texture's coordinates of a point of the visor quad, as VrUi.CreateQuad maps them.
        internal static Vector2 Uv(float x, float y, bool flip) => new Vector2(x + 0.5f, flip ? 0.5f - y : y + 0.5f);

        private static void Begin()
        {
            vertices.Clear();
            uvs.Clear();
            colors.Clear();
            triangles.Clear();
        }

        private static void End(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 0.01f));
        }

        private static Mesh Dynamic(string name)
        {
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            return mesh;
        }

        // On unload (hot reload).
        public static void Release()
        {
            if (holed != null) Object.Destroy(holed);
            if (copy != null) Object.Destroy(copy);
            holed = copy = null;
            Copying = false;
            measured = false;
            holedReady = drawn = drawnBefore = false;
            builtFrame = -1;
        }
    }

    // GrappleCrosshairController.Update judges its target through its own camera field (PlayerCamera): through the
    // grapple's aim camera instead while the target display is on (VrGrappleReticle.ViewFrom).
    [HarmonyPatch(typeof(GrappleCrosshairController), nameof(GrappleCrosshairController.Update))]
    internal static class GrappleReticleViewPatch
    {
        private static readonly FieldInfo PlayerCamera = AccessTools.Field(typeof(GrappleCrosshairController), nameof(GrappleCrosshairController.PlayerCamera));
        private static readonly MethodInfo ViewFrom = AccessTools.Method(typeof(VrGrappleReticle), nameof(VrGrappleReticle.ViewFrom));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var list = instructions.ToList();
            var replaced = 0;
            foreach (var instruction in list)
            {
                if (!instruction.LoadsField(PlayerCamera)) continue;
                // ldfld takes the controller and leaves its camera; the call takes the controller and returns one.
                instruction.opcode = OpCodes.Call;
                instruction.operand = ViewFrom;
                replaced++;
            }
            PatchReport.Count("Grapple reticle", original, replaced, "camera load(s)");
            return list;
        }
    }

    // While the crosshair is shown at the laser's point, it stays in the middle of the HUD canvas: the part around the
    // middle is what is copied there. Where it snaps to shows the grapple's own marker in the world. Put there after the
    // game's own move, on the canvas's plane: handing the game a screen point instead (the HUD camera's pixel center)
    // put the icon far off the HUD in the first test, where it was drawn at no size at all.
    [HarmonyPatch(typeof(GrappleCrosshairController), "UpdateCrosshair")]
    internal static class GrappleReticleCenterPatch
    {
        private static void Postfix(GrappleCrosshairController __instance)
        {
            if (!VrGrappleReticle.Copying || __instance.HUDCanvasRect == null) return;
            var middle = VrGrappleReticle.CanvasMiddle(__instance);
            if (__instance.CrosshairIcon != null) __instance.CrosshairIcon.rectTransform.position = middle;
            if (__instance.ReticuleDeniedImage != null) __instance.ReticuleDeniedImage.rectTransform.position = middle;
        }
    }
}
