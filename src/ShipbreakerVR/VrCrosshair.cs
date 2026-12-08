using System.Collections.Generic;
using System.Linq;
using BBI.Unity.Game;
using BBI.Unity.Game.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace ShipbreakerVR
{
    // While the tools aim from the hand (VrAim.Active), the game's crosshair in the middle of the view marks where the
    // head looks, which no tool uses: the center dot (CentreDotUIController), the grapple's reticle with its thrust
    // indicators and distance (GrappleCrosshairController), the cutter's reticle, cut lines and edge points
    // (CuttingUIController), the scanner's dot (ScannerUIController) and the demo charges' reticles
    // (DemoChargeUIController). A center dot was still left over, from none of these as far as the log tells, so the HUD
    // is also searched now and then for small graphics in the middle of a canvas (Scan), which go too. They are made
    // invisible through their CanvasRenderer's alpha, which the game never sets, so its own switching and coloring go on
    // untouched. With hand aiming off they come back.
    // Raik, 2026-11-18: now and then, with the mines in the hand for one, a mark was still in the middle; all of them can
    // go for good. Before, they were hidden only with a tool that aims in the hand and came back with an empty hand, for
    // interacting at the middle of the view; and the demo charges' reticles were not among them.
    // With the grapple's target display on, the grapple's crosshair stays in the HUD: VrGrappleReticle shows it at the
    // laser's point instead of the middle (its snap image stays hidden).
    internal static class VrCrosshair
    {
        static VrCrosshair() => VrSession.OnUnload("crosshair", Release);

        private static readonly AccessTools.FieldRef<GrappleCrosshairController, Image> GrappleSnap =
            AccessTools.FieldRefAccess<GrappleCrosshairController, Image>("m_GrappleSnapImage");
        private static readonly AccessTools.FieldRef<CuttingUIController, Image> CutterReticle =
            AccessTools.FieldRefAccess<CuttingUIController, Image>("m_AimedCenterReticleIcon");
        private static readonly AccessTools.FieldRef<CuttingUIController, Image> CutterCooldown =
            AccessTools.FieldRefAccess<CuttingUIController, Image>("m_CuttingCooldownUI");
        private static readonly AccessTools.FieldRef<CuttingUIController, Image> ScalpelReticle =
            AccessTools.FieldRefAccess<CuttingUIController, Image>("m_ScalpelReticle");
        private static readonly AccessTools.FieldRef<CuttingUIController, GameObject> EdgePoints =
            AccessTools.FieldRefAccess<CuttingUIController, GameObject>("m_EdgeDetectionPointContainer");
        private static readonly AccessTools.FieldRef<CuttingUIController, List<CutLineUIObject>> CutLines =
            AccessTools.FieldRefAccess<CuttingUIController, List<CutLineUIObject>>("mCutLines");
        private static readonly AccessTools.FieldRef<ScannerUIController, Image> ScannerDot =
            AccessTools.FieldRefAccess<ScannerUIController, Image>("m_CenterDot");
        private static readonly AccessTools.FieldRef<DemoChargeUIController, Image>[] ChargeReticles =
        {
            AccessTools.FieldRefAccess<DemoChargeUIController, Image>("m_ReticleOutOfRange"),
            AccessTools.FieldRefAccess<DemoChargeUIController, Image>("m_ReticleInRangeUnblocked"),
            AccessTools.FieldRefAccess<DemoChargeUIController, Image>("m_ReticleInRangeBlocked"),
            AccessTools.FieldRefAccess<DemoChargeUIController, Image>("m_ReticleCooldown"),
            AccessTools.FieldRefAccess<DemoChargeUIController, Image>("m_ReticleDetonation"),
        };

        // A graphic counts as being in the middle when its center is within this fraction of the canvas height of the
        // canvas's center and it is at most this big; the searches come after these delays (seconds), then stop.
        private const float MiddleOffset = 0.02f;
        private const float MiddleSize = 0.06f;
        private static readonly float[] ScanDelays = { 2f, 5f, 10f, 30f, 60f, 120f };

        private static GrappleCrosshairController grapple;
        // The layers the game's grapple reticle counts as something to take (VrGrappleMarks); none before the HUD is found.
        internal static int HookableMask => grapple != null ? (int)grapple.HookableLayerMask : 0;
        private static CuttingUIController cutting;
        private static CentreDotUIController centre;
        private static ScannerUIController scanner;
        private static DemoChargeUIController charges;
        // Another tool in the hand may bring a mark of its own: searched for once more a moment after the change.
        private const float ScanAfterChange = 1f;
        private static EquipmentController.Equipment equipped;
        private static float changeScan;
        private static float nextSearch;
        private static float nextCollect;
        // How many cut lines the cutter had when its graphics were last collected (-1: not yet).
        private static int collectedCutLines = -1;
        private static int cutLineLogs;
        private static float nextScan;
        private static int scans;
        private static readonly List<Graphic> graphics = new List<Graphic>();
        // The grapple's crosshair that VrGrappleReticle shows at the laser's point.
        private static readonly List<Graphic> grappleShown = new List<Graphic>();
        private static readonly HashSet<Graphic> grappleSet = new HashSet<Graphic>();
        private static readonly HashSet<Graphic> middle = new HashSet<Graphic>();
        private static readonly Vector3[] corners = new Vector3[4];
        private static readonly HashSet<Graphic> hidden = new HashSet<Graphic>();
        private static bool logged;

        // From VrCamera.LateUpdate: after the game's UI has updated, before the canvases are drawn.
        public static void LateUpdate()
        {
            if (!VrAim.Active)
            {
                VrGrappleReticle.Settle(null, grappleShown);
                Show();
                return;
            }
            Find();
            var now = VrToolModels.Equipped;
            if (now != equipped)
            {
                equipped = now;
                changeScan = Time.unscaledTime + ScanAfterChange;
            }
            if (nextScan > 0f && Time.unscaledTime >= nextScan) Scan(true);
            else if (changeScan > 0f && Time.unscaledTime >= changeScan) Scan(false);
            // Cut lines and edge points are created as the cutter needs them.
            // The cutter makes a new cut line when more parts lie in the cut than ever before; collected at once, or it
            // showed for up to a second in the middle of the HUD (Raik, 2026-12-08: Splitsaw dots between the cutter's
            // arms that jumped with the HUD).
            var cutLines = cutting != null ? CutLines(cutting) : null;
            if (cutLines != null && cutLines.Count != collectedCutLines)
            {
                if (collectedCutLines >= 0 && cutLines.Count > collectedCutLines && cutLineLogs++ < 5)
                    Plugin.Log.LogInfo($"Crosshair: the cutter made {cutLines.Count - collectedCutLines} new cut line(s), {cutLines.Count} now: hidden at once");
                nextCollect = 0f;
            }
            if (Time.unscaledTime >= nextCollect) Collect();
            VrGrappleReticle.Settle(grapple, grappleShown);
            var copied = VrGrappleReticle.Copying;
            foreach (var graphic in graphics)
            {
                if (graphic == null) continue;
                if (copied && grappleSet.Contains(graphic))
                {
                    if (hidden.Remove(graphic)) graphic.canvasRenderer.SetAlpha(1f);
                    continue;
                }
                if (graphic.canvasRenderer.GetAlpha() <= 0f) continue;
                graphic.canvasRenderer.SetAlpha(0f);
                hidden.Add(graphic);
            }
        }

        private static void Find()
        {
            if (grapple != null && cutting != null && centre != null && scanner != null && charges != null) return;
            if (Time.unscaledTime < nextSearch) return;
            var hadHud = grapple != null || cutting != null;
            if (grapple == null) grapple = Object.FindObjectOfType<GrappleCrosshairController>();
            if (cutting == null) cutting = Object.FindObjectOfType<CuttingUIController>();
            if (centre == null) centre = Object.FindObjectOfType<CentreDotUIController>(true);
            if (scanner == null) scanner = Object.FindObjectOfType<ScannerUIController>(true);
            if (charges == null) charges = Object.FindObjectOfType<DemoChargeUIController>(true);
            // Searching the scene costs a moment; once the HUD is there, a part it lacks is looked for only now and then.
            var hud = grapple != null || cutting != null;
            nextSearch = Time.unscaledTime + (hud ? 15f : 2f);
            nextCollect = 0f;
            // The search for graphics in the middle starts over with each new HUD.
            if (hud && !hadHud)
            {
                scans = 0;
                nextScan = Time.unscaledTime + ScanDelays[0];
            }
        }

        private static void Collect()
        {
            nextCollect = Time.unscaledTime + 1f;
            graphics.Clear();
            if (centre != null) graphics.AddRange(centre.GetComponentsInChildren<Graphic>(true));
            if (scanner != null) graphics.Add(ScannerDot(scanner));
            if (charges != null)
                foreach (var reticle in ChargeReticles) graphics.Add(reticle(charges));
            middle.RemoveWhere(g => g == null);
            graphics.AddRange(middle);
            grappleShown.Clear();
            if (grapple != null)
            {
                grappleShown.AddRange(new Graphic[]
                {
                    grapple.CrosshairIcon, grapple.CrosshairGrips, grapple.ReticuleDeniedImage, grapple.ReticuleCenterDot,
                    grapple.ReticuleRightThrustIndicator, grapple.ReticuleLeftThrustIndicator,
                    grapple.ReticuleUpThrustIndicator, grapple.ReticuleDownThrustIndicator, grapple.ReticuleForwardThrustIndicator,
                    grapple.ReticuleBackwardThrustIndicator, grapple.DistanceText, grapple.MetersText,
                });
                grappleShown.RemoveAll(g => g == null);
                graphics.AddRange(grappleShown);
                graphics.Add(GrappleSnap(grapple));
            }
            grappleSet.Clear();
            grappleSet.UnionWith(grappleShown);
            if (cutting != null)
            {
                graphics.AddRange(new Graphic[] { CutterReticle(cutting), CutterCooldown(cutting), ScalpelReticle(cutting) });
                var points = EdgePoints(cutting);
                if (points != null) graphics.AddRange(points.GetComponentsInChildren<Graphic>(true));
                var lines = CutLines(cutting);
                collectedCutLines = lines != null ? lines.Count : -1;
                if (lines != null)
                    foreach (var line in lines)
                        if (line != null) graphics.AddRange(line.GetComponentsInChildren<Graphic>(true));
            }
            graphics.RemoveAll(g => g == null);
            if (logged || graphics.Count == 0) return;
            logged = true;
            Plugin.Log.LogInfo($"Crosshair hidden while the hands aim: {graphics.Count} graphic(s): {string.Join(", ", graphics.Select(g => g.name).Distinct())}" +
                $" (center dot {(centre != null ? "found" : "missing")}, scanner dot {(scanner != null ? "found" : "missing")}, grapple reticle {(grapple != null ? "found" : "missing")}, cutter reticle {(cutting != null ? "found" : "missing")}, demo charge reticles {(charges != null ? "found" : "missing")})");
        }

        // Small graphics in the middle of a HUD canvas that are not hidden yet, whatever draws them: there the head's
        // center is marked, which nothing aims at while the hand aims.
        private static void Scan(bool scheduled)
        {
            changeScan = 0f;
            if (scheduled)
            {
                scans++;
                nextScan = scans < ScanDelays.Length ? Time.unscaledTime + ScanDelays[scans] - ScanDelays[scans - 1] : 0f;
            }
            var known = new HashSet<Graphic>(graphics);
            var found = new List<Graphic>();
            foreach (var graphic in Object.FindObjectsOfType<Graphic>())
            {
                if (!graphic.enabled || known.Contains(graphic) || middle.Contains(graphic) || graphic.color.a <= 0.01f
                    || graphic.canvasRenderer.GetAlpha() <= 0f || !InMiddle(graphic)) continue;
                middle.Add(graphic);
                found.Add(graphic);
            }
            if (!scheduled && found.Count == 0) return;
            Plugin.Log.LogInfo($"Crosshair: search {(scheduled ? $"{scans}" : $"with the {equipped} in the hand")} for graphics in the middle of the view: " +
                (found.Count == 0 ? "none" : string.Join(", ", found.Select(g => $"'{VrUtil.Chain(g.transform, 6)}' ({g.GetType().Name})"))));
            if (found.Count > 0) nextCollect = 0f;
        }

        private static bool InMiddle(Graphic graphic)
        {
            var canvas = graphic.canvas;
            if (canvas == null) return false;
            var root = canvas.rootCanvas;
            if (root.renderMode == RenderMode.WorldSpace) return false;
            var rect = ((RectTransform)root.transform).rect;
            if (rect.height <= 0f) return false;
            graphic.rectTransform.GetWorldCorners(corners);
            var low = root.transform.InverseTransformPoint(corners[0]);
            var high = root.transform.InverseTransformPoint(corners[2]);
            var center = (Vector2)((low + high) * 0.5f) - rect.center;
            var size = high - low;
            var height = rect.height;
            return Mathf.Abs(center.x) <= MiddleOffset * height && Mathf.Abs(center.y) <= MiddleOffset * height
                && Mathf.Abs(size.x) <= MiddleSize * height && Mathf.Abs(size.y) <= MiddleSize * height;
        }

        // The crosshair back as the game has it.
        private static void Show()
        {
            if (hidden.Count == 0) return;
            foreach (var graphic in hidden)
                if (graphic != null) graphic.canvasRenderer.SetAlpha(1f);
            hidden.Clear();
        }

        // On unload (hot reload).
        public static void Release()
        {
            Show();
            graphics.Clear();
            grappleShown.Clear();
            grappleSet.Clear();
            middle.Clear();
            scans = 0;
            nextScan = 0f;
            grapple = null;
            cutting = null;
            centre = null;
            scanner = null;
            charges = null;
            changeScan = 0f;
            collectedCutLines = -1;
        }
    }
}
