using System.Text;
using UnityEngine;

namespace ShipbreakerVR
{
    // LOCAL TEST TOOL (test/local-comfort only, never part of the mod): finds where a hand jumps while it slides over a
    // surface (Raik, 2026-11-14). VrHands.Pose moves the wrist away from the controller in steps (Stage): out of walls,
    // the shape's touch (fold over, fingers back), lying flat, the palm pushed out, holding on. Each step's share of the
    // hand's offset from the controller is kept per frame; when the whole offset or the hand's turn against the
    // controller changes by more than JumpMove or JumpTurn within one frame, a line names the step whose share changed
    // most and the state around it. Every Summary seconds a count per step.
    internal static class VrHandJumpTrace
    {
        private const float JumpMove = 0.006f;
        private const float JumpTurn = 5f;
        private const float Summary = 15f;
        private const int MostLines = 600;
        public const int Walls = 0, Shape = 1, Flat = 2, Palm = 3, Grip = 4;
        private static readonly string[] Names = { "out of walls", "touch shape", "lying flat", "palm pushed out", "holding" };

        private class Track
        {
            public bool Active;
            public Vector3 Controller;
            public Quaternion Aim;
            public Vector3 Last;
            public Quaternion LastFrame;
            public readonly Vector3[] Move = new Vector3[5];
            public readonly float[] Turn = new float[5];
            public readonly Vector3[] MoveBefore = new Vector3[5];
            public readonly float[] TurnBefore = new float[5];
            public Vector3 OffsetBefore;
            public Quaternion RelativeBefore = Quaternion.identity;
            public bool HasBefore;
            public Vector3 ControllerBefore;
            // State this frame and the one before.
            public string WallsMode = "", WallsModeBefore = "";
            public string Surface = "", SurfaceBefore = "";
            public Vector3 SurfaceNormal, SurfaceNormalBefore;
            public readonly int[] Count = new int[6];
            public int Frames;
        }

        private static readonly Track Left = new Track();
        private static readonly Track Right = new Track();
        private static int lines;
        private static float summaryAt;

        private static bool Off => VrSettings.LocalTools == null || !VrSettings.LocalTools.Value;

        private static Track Of(string arm) => arm == "left" ? Left : Right;

        // The controller's wrist (with the hold's offset) and the aim the hand would take without anything in the way.
        public static void Begin(string arm, Vector3 controller, Quaternion aim)
        {
            // Only with Debug/Testwerkzeuge (Raik, 2026-11-24).
            if (Off) return;
            var t = Of(arm);
            t.Active = true;
            t.Controller = controller;
            t.Aim = aim;
            t.Last = controller;
            t.LastFrame = Quaternion.LookRotation(aim * Vector3.forward, aim * Vector3.up);
            for (var i = 0; i < t.Move.Length; i++)
            {
                t.Move[i] = Vector3.zero;
                t.Turn[i] = 0f;
            }
            t.WallsMode = "free";
            t.Surface = "";
        }

        public static void Stage(string arm, int stage, Vector3 wrist, Quaternion frame)
        {
            var t = Of(arm);
            if (!t.Active) return;
            t.Move[stage] += wrist - t.Last;
            t.Turn[stage] += Quaternion.Angle(t.LastFrame, frame);
            t.Last = wrist;
            t.LastFrame = frame;
        }

        public static void WallsWay(string arm, string mode)
        {
            var t = Of(arm);
            if (t.Active) t.WallsMode = mode;
        }

        public static void Touching(string arm, Collider collider, Vector3 normal)
        {
            var t = Of(arm);
            if (!t.Active) return;
            t.Surface = collider != null ? collider.name : "";
            t.SurfaceNormal = normal;
        }

        // At the end of the pose: the hand's final place and turn; the state for the line.
        public static void End(string arm, string state, bool pressed, float press, float folded, float back, float gripBlend)
        {
            var t = Of(arm);
            if (!t.Active) return;
            t.Active = false;
            t.Frames++;
            var offset = t.Last - t.Controller;
            var aimed = Quaternion.LookRotation(t.Aim * Vector3.forward, t.Aim * Vector3.up);
            var relative = Quaternion.Inverse(aimed) * t.LastFrame;
            if (t.HasBefore)
            {
                var scale = VrCamera.WorldScale;
                var moved = Vector3.Distance(offset, t.OffsetBefore);
                var turned = Quaternion.Angle(relative, t.RelativeBefore);
                if (moved > JumpMove * scale || turned > JumpTurn)
                {
                    var worst = 0;
                    var most = -1f;
                    for (var i = 0; i < t.Move.Length; i++)
                    {
                        var change = Vector3.Distance(t.Move[i], t.MoveBefore[i]) / scale + Mathf.Abs(t.Turn[i] - t.TurnBefore[i]) * 0.001f;
                        if (change > most)
                        {
                            most = change;
                            worst = i;
                        }
                    }
                    t.Count[worst]++;
                    t.Count[5]++;
                    if (lines++ < MostLines) Plugin.Log.LogInfo(Line(arm, t, moved / scale, turned, worst, state, pressed, press, folded, back, gripBlend));
                }
            }
            t.HasBefore = true;
            t.OffsetBefore = offset;
            t.RelativeBefore = relative;
            t.ControllerBefore = t.Controller;
            for (var i = 0; i < t.Move.Length; i++)
            {
                t.MoveBefore[i] = t.Move[i];
                t.TurnBefore[i] = t.Turn[i];
            }
            t.WallsModeBefore = t.WallsMode;
            t.SurfaceBefore = t.Surface;
            t.SurfaceNormalBefore = t.SurfaceNormal;
            if (Time.unscaledTime - summaryAt > Summary)
            {
                summaryAt = Time.unscaledTime;
                Summarize("left", Left);
                Summarize("right", Right);
            }
        }

        private static string Line(string arm, Track t, float moved, float turned, int worst, string state, bool pressed, float press, float folded, float back, float gripBlend)
        {
            var b = new StringBuilder();
            b.Append($"Hand jump: {arm} frame {Time.frameCount} ({Time.unscaledDeltaTime * 1000f:0} ms), {moved * 100f:0.0} cm and {turned:0}° against the controller, most from '{Names[worst]}'. ");
            b.Append($"Controller moved {Vector3.Distance(t.Controller, t.ControllerBefore) * 100f / VrCamera.WorldScale:0.0} cm. Steps (cm, ° now / before):");
            for (var i = 0; i < t.Move.Length; i++)
            {
                if (t.Move[i] == Vector3.zero && t.MoveBefore[i] == Vector3.zero && t.Turn[i] == 0f && t.TurnBefore[i] == 0f) continue;
                b.Append($" {Names[i]} {t.Move[i].magnitude * 100f:0.0}/{t.MoveBefore[i].magnitude * 100f:0.0} cm {t.Turn[i]:0}/{t.TurnBefore[i]:0}°;");
            }
            b.Append($" walls {t.WallsModeBefore}->{t.WallsMode};");
            if (t.Surface != "" || t.SurfaceBefore != "")
                b.Append($" surface '{t.SurfaceBefore}'->'{t.Surface}', normal turned {Vector3.Angle(t.SurfaceNormal, t.SurfaceNormalBefore):0}°;");
            b.Append($" hand {state}, flat {(pressed ? "yes" : "no")} {press:0.00}, folded {folded:0.00}, fingers back {back:0}°, hold {gripBlend:0.00}");
            return b.ToString();
        }

        private static void Summarize(string arm, Track t)
        {
            if (t.Count[5] == 0) return;
            var b = new StringBuilder($"Hand jump: {arm} {t.Count[5]} jumps in {t.Frames} frames, from");
            for (var i = 0; i < Names.Length; i++)
                if (t.Count[i] > 0) b.Append($" '{Names[i]}' {t.Count[i]}");
            Plugin.Log.LogInfo(b.ToString());
            System.Array.Clear(t.Count, 0, t.Count.Length);
            t.Frames = 0;
        }
    }
}
