using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShipbreakerVR
{
    // Experiment (Raik, 2026-11-17): the lines from the hip to the cutter and the grapple, as seen (VrLooseTools has what
    // they do). Each is a chain of points (ToolLine) stepped once a frame with its ends at the hip and under the tool's
    // grip, and drawn as a flat band turned to the head, darker along its edges so it reads as round (Raik: flat is
    // enough as long as it looks like it is in the room). It is drawn with the laser, after the scene and hidden by what
    // lies in front of it. The scene's light does not reach it there, so it is shaded by hand (Shade): round against the
    // sun, and dark where something stands between it and the sun.
    // With the tool in the hand the hip reels the line: a little more than the way to the tool is out, the rest wound in.
    // Afloat nothing is wound in, so a tool that comes back leaves its line slack in the room.
    // A hand can take hold of a line (Take), both hands of the same one: the points they hold go with the hands, the
    // hip reels the part up to the first hand, and the parts between the hands and from the last hand to the tool keep
    // their length, so a pull goes to the tool. With the tool itself in a hand, the line runs through the hand that
    // holds the line instead: more of it can be drawn out, and the hip winds it in again once it is let go.
    internal static class VrToolLine
    {
        // Raik, 2026-11-28: 36, were 26, for a finer line around things.
        private const int Points = 36;
        // Half the length of the tube a fist is for the line, in meters at world scale 1: the hand's width.
        private const float FistHalf = 0.05f;
        // The least line left free beside a fist, in meters at world scale 1.
        private const float Beside = 0.01f;
        private static readonly ToolLine.Hold[] FistHolds = new ToolLine.Hold[4 + LineWrap.Most];
        private static readonly int[] SpreadPoints = new int[4 + LineWrap.Most];
        private static readonly float[] SpreadAlongs = new float[4 + LineWrap.Most];
        // Around things (LineWrap): a bend lies BendOff off a thing's edge, a point of the chain rests PointOff off a
        // surface, in meters at world scale 1.
        private const float BendOff = 0.025f;
        private const float PointOff = 0.01f;
        private static readonly RaycastHit[] WrapHits = new RaycastHit[32];
        private static readonly LineWrap.Cast WrapCast = Cast;
        private static readonly ToolLine.Stop PointStop = Stop;
        private static readonly int[] BendWanted = new int[LineWrap.Most];
        // Two hands on one line (Through): which of them moves is taken from their speeds against the body, smoothed
        // over MoverTime seconds; one moves when it is Clearly times as fast as the other and faster than Still (meters
        // per second at world scale 1). LeastRest of line always stays between the last hand and the tool (Raik,
        // 2026-11-28: the tool stops 1 to 2 cm before the outer hand, it cannot go through it; were 10 cm).
        private const float MoverTime = 0.12f;
        private const float Clearly = 1.5f;
        private const float Still = 0.08f;
        private const float LeastRest = 0.02f;
        // The line counts as wound in within this of what the reel leaves out.
        private const float WoundWithin = 0.03f;
        private static Rigidbody castPlayer;
        private static float castLeast;
        private static int wrapLogs;
        // The smooth curve through the points has this many steps between two of them.
        private const int Between = 3;
        // In meters at world scale 1.
        private const float Width = 0.007f;
        // In the hand: this share of the way to the tool, and Spare, is out as slack; wound in at Reel per second.
        private const float Slack = 0.15f;
        private const float Spare = 0.1f;
        private const float Reel = 1.2f;
        // The share of its own movement the line loses per second: afloat, and on the reel with the tool in the hand,
        // where the short line took every turn of the wrist as a jerk and its bow flipped from side to side (Raik,
        // 2026-11-17). There it also drifts towards the feet at Settle per second, so its bow has one side to rest on.
        private const float Loss = 1.4f;
        private const float LossReeled = 7f;
        private const float Settle = 0.05f;
        // How stiff it is against bending: each point goes this share of the way towards the middle of its neighbors
        // per second (1 - e^-Stiff dt).
        private const float Stiff = 9f;
        // Laid out anew it bows this far towards the feet, so its slack has a side to go to.
        private const float Bow = 0.02f;
        private const int Rounds = 14;
        // An end that jumps this far in a frame (the player was moved) lays the line anew.
        private const float Jump = 2f;
        private static readonly Color LineColor = new Color(0.85f, 0.5f, 0.08f, 1f);
        private const float Edge = 0.4f;
        private const float Band = 0.82f;
        // Shaded: what the line shows of its color away from the sun or in shadow, and what the sun adds where it
        // falls straight on it; the band's edges are the sides of a round line, turned EdgeTurn degrees off the eye.
        private const float Ambient = 0.3f;
        private const float Sun = 0.85f;
        private const float EdgeTurn = 65f;
        // The sides stay a little darker than the middle whatever the light, so the band keeps its round look.
        private const float Limb = 0.8f;
        // Whether a point lies in shadow is asked of the physics engine, for RaysEachFrame points of a line per frame,
        // up to ShadowReach meters towards the sun; the points take their light on at LightRate per second.
        private const int RaysEachFrame = 6;
        private const float ShadowReach = 80f;
        private const float LightRate = 8f;

        private sealed class Shown
        {
            public readonly ToolLine Line = new ToolLine(Points);
            public bool Out;
            public float PaidOut;
            public Vector3 HipBefore, EndBefore, CarriedBefore;
            public float StepBefore;
            public Mesh Mesh;
            public bool Reels;
            // What each hand holds (left, right). A fist is a tube the line runs through (Raik, 2026-11-22: "the whole
            // fist should be like a tube the line has to go through; only below and above the hand one sees can it
            // bend again"): two points of the chain next to each other are held, Held (-1: none) at the fist's end
            // towards the hip and the one after it at its end towards the tool, FistHalf either side of the fist's
            // middle (HeldAt) along Axis, which points through the fist from the hip's side to the tool's. Turned is
            // which way round that is against the fist's own axis, kept for as long as the hand holds on. Near is how
            // much line lies between the hip and the first fist, Mid between the two fists, Rest between the last fist
            // and the tool; the line inside a fist is as long as the fist.
            public readonly int[] Held = { -1, -1 };
            public readonly Vector3[] HeldAt = new Vector3[2];
            public readonly Vector3[] Axis = new Vector3[2];
            public readonly float[] Turned = { 1f, 1f };
            public float Near, Mid, Rest;
            // Two hands on the line: where each was against the hip and how fast it moves there, whether the hand
            // nearer to the body is the one that pulls (Draws), and how fast line runs in through the other (Draw).
            public readonly Vector3[] HandBefore = new Vector3[2];
            public readonly bool[] HandKnown = new bool[2];
            public readonly float[] HandSpeed = new float[2];
            public bool Draws;
            public float Draw;
            // How fast the line runs through a hand now, either way, and through which (VrLineSound).
            public float Run;
            public int RunHand = -1;
            // The line has been drawn in as far as it goes, up to the outer hand (AtHandOf: which).
            public bool AtHand;
            // On the reel and no hand on it: no more of it is out than the reel leaves.
            public bool Wound;
            public int AtHandOf = -1;
            // Where the line lies around things, from the hip or from the fist nearest to the tool (FromFist: which
            // hand, -1 the hip) to the tool; BendPoint is the chain's point held at each bend (Drawn of them: the
            // chain may have too few points for all), Relay that the points are to be laid anew.
            public readonly LineWrap Wrap = new LineWrap();
            public readonly int[] BendPoint = new int[LineWrap.Most];
            public int Drawn;
            public int FromFist = -1;
            public bool Relay;

            public Vector3 HipSide(int hand) => HeldAt[hand] - Axis[hand] * (FistHalf * VrCamera.WorldScale);
            public Vector3 ToolSide(int hand) => HeldAt[hand] + Axis[hand] * (FistHalf * VrCamera.WorldScale);
            // How much of the sun reaches each point (0 in shadow to 1), what it goes towards, and the point asked next.
            public readonly float[] Lit = new float[Points];
            public readonly float[] LitGoal = new float[Points];
            public int Asked;
        }

        // One per tool that can be let go (VrLooseTools: the grapple, the cutter, the charges' detonator).
        private static readonly Shown[] Lines = { new Shown(), new Shown(), new Shown() };

        private static bool AnyOut()
        {
            foreach (var line in Lines)
                if (line.Out) return true;
            return false;
        }
        private static readonly List<Vector3> Vertices = new List<Vector3>();
        private static readonly List<Color> Colors = new List<Color>();
        private static readonly List<int> Triangles = new List<int>();
        private static readonly RaycastHit[] ShadowHits = new RaycastHit[8];
        private static Material material;
        private static Light sun;
        private static float nextSun;
        private static int logs;

        // How much of a tool's line is out, in meters (0 while it is not shown).
        public static float PaidOut(int index) => Lines[index].Out ? Lines[index].PaidOut : 0f;

        // From VrLooseTools.Place, each frame for each tool: its line's ends in the world, whether the hip reels it, and
        // how fast the player moves (which the line shares).
        // winds: the tool is at its place on the body, and the line a hand still holds is wound in from there as well,
        // up to the hand.
        public static void Update(int index, bool show, Vector3 hip, Vector3 end, bool reels, Vector3 carried, bool winds = false)
        {
            var line = Lines[index];
            if (!show)
            {
                line.Out = false;
                line.Held[0] = line.Held[1] = -1;
                line.HandKnown[0] = line.HandKnown[1] = false;
                line.Draws = false;
                line.Draw = line.Run = 0f;
                line.RunHand = -1;
                Unwrap(line);
                return;
            }
            var scale = VrCamera.WorldScale;
            var most = VrLooseTools.Length * scale;
            var straight = (end - hip).magnitude;
            var dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            if (!line.Out || (hip - line.HipBefore).magnitude > Jump * scale || (end - line.EndBefore).magnitude > Jump * scale)
            {
                var rig = VrCamera.Instance != null ? VrCamera.Instance.transform.parent : null;
                line.Line.Lay(hip, end, rig != null ? rig.up * (-Bow * scale) : Vector3.zero);
                Unwrap(line);
                line.PaidOut = Mathf.Min(straight, most);
                line.StepBefore = dt;
                line.CarriedBefore = Vector3.zero;
                for (var i = 0; i < line.Lit.Length; i++) line.Lit[i] = line.LitGoal[i] = 1f;
                if (!line.Out && logs++ < 40) Plugin.Log.LogInfo($"Tool line {index}: out, {straight / scale:0.00} m to the tool");
                line.Out = true;
            }
            line.HipBefore = hip;
            line.EndBefore = end;
            line.Reels = reels;
            // Paused: it stays as it is.
            if (dt <= 1e-5f) return;
            // Frames differ in length: the points' last move is scaled to this frame's.
            var ratio = line.StepBefore > 1e-5f ? Mathf.Clamp(dt / line.StepBefore, 0.5f, 2f) : 1f;
            line.StepBefore = dt;
            var keep = Mathf.Exp(-(reels ? LossReeled : Loss) * dt) * ratio;
            var bend = 1f - Mathf.Exp(-Stiff * dt);
            var moved = carried * dt;
            if (reels)
            {
                var rig = VrCamera.Instance != null ? VrCamera.Instance.transform.parent : null;
                if (rig != null) moved -= rig.up * (Settle * scale * dt);
            }
            Order(line, out var inner, out var outer);
            var around = Around(line, inner >= 0 ? outer : -1, inner >= 0 ? line.ToolSide(outer) : hip, end, out var bent);
            if (inner >= 0)
            {
                // Held in a hand: the hip reels what lies up to the hand, as it does up to a tool in the hand; the rest
                // keeps its length (drawn no shorter than the way to the tool, should the tool not come along). With the
                // tool itself in a hand the line runs through the hand that holds the line instead.
                var two = outer != inner;
                var fist = 2f * FistHalf * scale;
                line.Near = ToolLine.PaidOut(line.Near, (line.HipSide(inner) - hip).magnitude, most, true, Slack, Spare * scale, Reel * scale, dt);
                Through(index, line, inner, outer, hip, reels, dt);
                if (winds) line.Rest = ToolLine.PaidOut(line.Rest, around, most, true, Slack, Spare * scale, Reel * scale, dt);
                var far = Mathf.Max(line.Rest, around);
                line.Wound = false;
                if (reels) line.Rest = far;
                line.PaidOut = line.Near + fist + (two ? line.Mid + fist : 0f) + far;
                // Each fist holds two points, one at either end of it: the line is straight through the hand.
                FistHolds[0] = new ToolLine.Hold { Point = line.Held[inner], At = line.HipSide(inner), Length = line.Near };
                FistHolds[1] = new ToolLine.Hold { Point = line.Held[inner] + 1, At = line.ToolSide(inner), Length = fist };
                var count = 2;
                if (two)
                {
                    FistHolds[2] = new ToolLine.Hold { Point = line.Held[outer], At = line.HipSide(outer), Length = line.Mid };
                    FistHolds[3] = new ToolLine.Hold { Point = line.Held[outer] + 1, At = line.ToolSide(outer), Length = fist };
                    count = 4;
                }
                var fists = count;
                var last = far;
                count = Bends(line, line.Held[outer] + 1, line.ToolSide(outer), end, far, bent ? around : 0f, count, out last);
                Spread(line, fists, count);
                line.Line.Step(hip, end, last, FistHolds, count, line.CarriedBefore, moved, keep, bend, Rounds);
            }
            else
            {
                line.PaidOut = ToolLine.PaidOut(line.PaidOut, around, most, reels, Slack, Spare * scale, Reel * scale, dt);
                line.Wound = reels && line.PaidOut <= Mathf.Min(around * (1f + Slack) + Spare * scale, most) + WoundWithin * scale;
                var last = line.PaidOut;
                var count = Bends(line, 0, hip, end, line.PaidOut, bent ? around : 0f, 0, out last);
                Spread(line, 0, count);
                line.Line.Step(hip, end, last, FistHolds, count, line.CarriedBefore, moved, keep, bend, Rounds);
            }
            line.CarriedBefore = moved;
        }

        // Two hands on one line and moving apart, the line between them taut (Raik, 2026-11-28): the hand nearer to the
        // body pulls, the one further out holds still: the line runs through the outer hand, and what the hands gain
        // between them comes off the line to the tool, which is drawn in. The other way round, the outer hand pulls
        // away from the inner one that holds still: the line runs through the inner hand from the hip, and more of it
        // is out. Which it is goes by the hand that clearly moves more; while neither does, it stays as it was.
        private static void Through(int index, Shown line, int inner, int outer, Vector3 hip, bool reels, float dt)
        {
            var scale = VrCamera.WorldScale;
            for (var hand = 0; hand < 2; hand++)
            {
                if (line.Held[hand] <= 0)
                {
                    line.HandKnown[hand] = false;
                    continue;
                }
                var against = line.HeldAt[hand] - hip;
                if (line.HandKnown[hand]) line.HandSpeed[hand] = Mathf.Lerp(line.HandSpeed[hand], (against - line.HandBefore[hand]).magnitude / dt, 1f - Mathf.Exp(-dt / MoverTime));
                else line.HandSpeed[hand] = 0f;
                line.HandBefore[hand] = against;
                line.HandKnown[hand] = true;
            }
            line.Draw = line.Run = 0f;
            line.RunHand = -1;
            // Free to arrive again once more line than that is out to the tool, or the hands changed.
            if (inner == outer || line.Rest > 2f * LeastRest * scale) line.AtHand = false;
            if (inner == outer) return;
            var draws = line.Draws;
            if (line.HandSpeed[inner] > Clearly * line.HandSpeed[outer] + Still * scale) draws = true;
            else if (line.HandSpeed[outer] > Clearly * line.HandSpeed[inner] + Still * scale) draws = false;
            if (draws != line.Draws && logs++ < 80)
                Plugin.Log.LogInfo($"Tool line {index}: two hands, the {(draws ? "inner one pulls the line in through the outer" : "outer one pulls more line out through the inner")}"
                    + $" (inner {line.HandSpeed[inner] / scale:0.00} m/s, outer {line.HandSpeed[outer] / scale:0.00} m/s, {line.Rest / scale:0.00} m to the tool)");
            line.Draws = draws;
            var apart = (line.HipSide(outer) - line.ToolSide(inner)).magnitude;
            if (apart <= line.Mid) return;
            var more = apart - line.Mid;
            line.Mid = apart;
            // With the tool in the other hand there is nothing to draw in: the line follows the tool there.
            if (!draws || reels)
            {
                line.Run = more / dt;
                line.RunHand = inner;
                return;
            }
            // No further than up to the outer hand: what the hands gain beyond that comes from the hip, as line paid
            // out, so the hands can still move along the line and apart.
            var least = LeastRest * scale;
            var taken = Mathf.Min(more, Mathf.Max(0f, line.Rest - least));
            line.Rest -= taken;
            var atHand = line.Rest <= least + 1e-4f;
            if (atHand && !line.AtHand && logs++ < 80) Plugin.Log.LogInfo($"Tool line {index}: drawn in as far as it goes, up to the outer hand");
            line.AtHand = atHand;
            line.AtHandOf = outer;
            line.Draw = line.Run = taken / dt;
            line.RunHand = outer;
        }

        // Whether a tool's line is drawn in as far as it goes, up to the outer hand; which hand that is, where the line
        // leaves it towards the tool, and how much line is left there.
        public static bool DrawnIn(int index, out int hand, out Vector3 leaves, out float rest)
        {
            var line = Lines[index];
            hand = line.AtHandOf;
            leaves = Vector3.zero;
            rest = line.Rest;
            if (!line.Out || !line.AtHand || hand < 0 || line.Held[hand] <= 0) return false;
            leaves = line.ToolSide(hand);
            return true;
        }

        // Whether a tool's line, on the reel with no hand on it, is wound in (or not out at all).
        public static bool Wound(int index) => !Lines[index].Out || Lines[index].Wound;

        // How fast a tool's line runs through a hand that holds it, either way (per second), and through which hand.
        public static float Running(int index, out int hand)
        {
            var line = Lines[index];
            hand = line.Out ? line.RunHand : -1;
            return hand >= 0 ? line.Run : 0f;
        }

        // How fast a tool's line runs in through the hand nearest to the tool, drawn by the other hand (per second).
        public static float Drawing(int index) => Lines[index].Out ? Lines[index].Draw : 0f;

        private static void Unwrap(Shown line)
        {
            line.Wrap.Clear();
            line.Drawn = 0;
            line.FromFist = -1;
            line.Relay = false;
        }

        // Where the line lies around the things in its way, from start (the hip, or the fist nearest to the tool: fist,
        // -1 for the hip) to the tool's end: how long that way is, and whether it has bends. Off: the straight way.
        private static float Around(Shown line, int fist, Vector3 start, Vector3 end, out bool bent)
        {
            bent = false;
            var wrap = line.Wrap;
            if (!VrLooseTools.LineCollides)
            {
                if (wrap.Count > 0 || line.Line.Stops != null)
                {
                    Unwrap(line);
                    line.Relay = true;
                }
                line.Line.Stops = null;
                return (end - start).magnitude;
            }
            castPlayer = VrToolCollide.Player();
            castLeast = VrLooseTools.LineCollidesFrom * VrCamera.WorldScale;
            line.Line.Stops = PointStop;
            // Another start (a hand took the line or let it go): how the first stretch lay says nothing any more.
            if (fist != line.FromFist)
            {
                line.FromFist = fist;
                wrap.Forget(0);
                line.Relay = true;
            }
            // The bends go along with what they lie on; one whose thing is gone (cut up, put away) is gone with it.
            for (var i = wrap.Count - 1; i >= 0; i--)
            {
                var on = wrap.Bends[i].Thing as Collider;
                if (on == null || !on.enabled || !on.gameObject.activeInHierarchy) wrap.Remove(i);
                else wrap.Bends[i].At = on.transform.TransformPoint(wrap.Bends[i].Local);
            }
            var before = wrap.Count;
            wrap.Step(start, end, BendOff * VrCamera.WorldScale, WrapCast);
            for (var i = 0; i < wrap.Count; i++)
            {
                if ((!wrap.Bends[i].Fresh && !wrap.Bends[i].Slid) || !(wrap.Bends[i].Thing is Collider made)) continue;
                wrap.Bends[i].Local = made.transform.InverseTransformPoint(wrap.Bends[i].At);
                if (!wrap.Bends[i].Fresh) continue;
                if (wrapLogs++ < 60)
                    Plugin.Log.LogInfo($"Tool line: bends around '{made.name}' on '{made.transform.root.name}' ({wrap.Count} bend(s), "
                        + $"{wrap.Length(start, end) / VrCamera.WorldScale:0.00} m around, {(end - start).magnitude / VrCamera.WorldScale:0.00} m straight)");
            }
            if (wrap.Count == 0 && before > 0 && wrapLogs++ < 60) Plugin.Log.LogInfo("Tool line: free of what it lay around");
            bent = wrap.Count > 0;
            return wrap.Length(start, end);
        }

        // The bends as held points of the chain, after the count holds of the fists: the chain's points from first on
        // are shared out by how long each stretch is, and so is the line (length for the way around, which is that
        // long). Leaves the line for the last stretch, up to the tool, in rest. Sets Relay when the points changed.
        private static int Bends(Shown line, int first, Vector3 start, Vector3 end, float length, float around, int count, out float rest)
        {
            var wrap = line.Wrap;
            var last = line.Line.At.Length - 1;
            // Each stretch has two links at least.
            var drawn = around < 1e-5f ? 0 : Mathf.Max(0, Mathf.Min(wrap.Count, (last - first) / 2 - 1));
            rest = length;
            if (drawn == 0)
            {
                if (line.Drawn != 0) line.Relay = true;
                line.Drawn = 0;
                return count;
            }
            var changed = drawn != line.Drawn;
            var passed = 0f;
            var before = start;
            var point = first;
            for (var k = 0; k < drawn; k++)
            {
                passed += (wrap.Bends[k].At - before).magnitude;
                before = wrap.Bends[k].At;
                var wanted = first + Mathf.RoundToInt(passed / around * (last - first));
                wanted = Mathf.Clamp(wanted, point + 2, last - 2 * (drawn - k));
                BendWanted[k] = wanted;
                point = wanted;
                if (!changed && Mathf.Abs(wanted - line.BendPoint[k]) > 1) changed = true;
            }
            if (changed || line.Relay)
            {
                for (var k = 0; k < drawn; k++) line.BendPoint[k] = BendWanted[k];
                line.Relay = true;
            }
            line.Drawn = drawn;
            before = start;
            var given = 0f;
            for (var k = 0; k < drawn; k++)
            {
                var stretch = length * ((wrap.Bends[k].At - before).magnitude / around);
                before = wrap.Bends[k].At;
                given += stretch;
                FistHolds[count++] = new ToolLine.Hold { Point = line.BendPoint[k], At = before, Length = stretch };
            }
            rest = Mathf.Max(length - given, (end - before).magnitude);
            return count;
        }

        // The chain's points laid anew along the line as it lies, when the bends' points changed (Relay): the fists'
        // points stay where they are on the line, the bends' come to lie evenly by the line's length.
        private static void Spread(Shown line, int fists, int count)
        {
            if (!line.Relay) return;
            line.Relay = false;
            var chain = line.Line;
            var total = chain.Length();
            var n = 0;
            var along = 0f;
            var point = 0;
            for (; n < fists; n++)
            {
                point = FistHolds[n].Point;
                along = chain.Along(point);
                SpreadPoints[n] = point;
                SpreadAlongs[n] = along;
            }
            var last = chain.At.Length - 1;
            for (; n < count; n++)
            {
                SpreadPoints[n] = FistHolds[n].Point;
                SpreadAlongs[n] = along + (total - along) * ((FistHolds[n].Point - point) / (float)(last - point));
            }
            chain.Spread(SpreadPoints, SpreadAlongs, count);
        }

        // What stands between two places, for the line: the nearest thing that stops it.
        private static bool Cast(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal, out object thing)
        {
            at = normal = Vector3.zero;
            thing = null;
            var way = to - from;
            var length = way.magnitude;
            if (length < 1e-5f) return false;
            var count = Physics.RaycastNonAlloc(from, way / length, WrapHits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var nearest = float.MaxValue;
            for (var h = 0; h < count; h++)
            {
                var hit = WrapHits[h];
                if (hit.distance >= nearest || !Stops(hit.collider)) continue;
                nearest = hit.distance;
                at = hit.point;
                normal = hit.normal;
                thing = hit.collider;
            }
            return thing != null;
        }

        private static bool Stop(Vector3 from, Vector3 to, out Vector3 stays)
        {
            stays = to;
            if (!Cast(from, to, out var at, out var normal, out _)) return false;
            // Onto the surface where the point would have come to lie, not back to where its way met it: it slides.
            var off = PointOff * VrCamera.WorldScale;
            var met = at + normal * off;
            stays = to + normal * (off - Vector3.Dot(to - at, normal));
            // Unless something else stands in the way there (an inner corner).
            if (Cast(met, stays, out _, out _, out _)) stays = met;
            return true;
        }

        // Whether a thing stops the line: the ships and what is fixed, and loose things from a size on (Raik: crates
        // and the like; not screws, the radio or cassettes). Not the player, the tools afloat or the demo charges.
        private static bool Stops(Collider collider)
        {
            if (collider == null || (castPlayer != null && VrToolCollide.Own(collider, castPlayer)) || VrLooseTools.HandsPass(collider)) return false;
            var body = collider.attachedRigidbody;
            if (body == null || body.isKinematic) return true;
            var size = collider.bounds.size;
            return Mathf.Max(size.x, Mathf.Max(size.y, size.z)) >= castLeast;
        }

        // For what the line does to the tool (VrLooseTools, each physics step): whether the line from start (the hip,
        // or the fist nearest to the tool when fromFist) lies around things, the first and the last bend on its way,
        // and how much line lies from start to the last bend.
        public static bool Bent(int index, bool fromFist, Vector3 start, out Vector3 first, out Vector3 last, out float used)
        {
            var line = Lines[index];
            var wrap = line.Wrap;
            first = last = start;
            used = 0f;
            if (!line.Out || wrap.Count == 0 || fromFist != (line.FromFist >= 0)) return false;
            first = wrap.Bends[0].At;
            last = wrap.Bends[wrap.Count - 1].At;
            used = wrap.Used(start);
            return true;
        }

        // The hands that hold a line, by where they hold it: inner the one nearer to the hip, outer the one nearer to the
        // tool (the same hand when only one holds it, -1 when none does).
        private static void Order(Shown line, out int inner, out int outer)
        {
            inner = outer = -1;
            for (var hand = 0; hand < 2; hand++)
            {
                if (line.Held[hand] <= 0) continue;
                if (inner < 0 || line.Held[hand] < line.Held[inner]) inner = hand;
                if (outer < 0 || line.Held[hand] > line.Held[outer]) outer = hand;
            }
        }

        // A hand (0 left, 1 right) with its fist's middle at that place takes hold of a tool's line, if the line is
        // within reach of it. axis is the way through the fist (from the little finger's side to the thumb's or the
        // other way round: the line runs through it whichever way it lies). The chain's points are spread anew along the
        // line as it lies, so the hands can take hold again and again, one beyond the other. False as well where the
        // line has no room for the fist (too little of it out, or the other fist in the way).
        public static bool Take(int index, int hand, Vector3 at, Vector3 axis, float reach)
        {
            var line = Lines[index];
            if (!line.Out || line.Held[hand] > 0) return false;
            var chain = line.Line;
            if (chain.Nearest(at, out var along) > reach) return false;
            var last = chain.At.Length - 1;
            var total = chain.Length();
            var hip = chain.At[0];
            var end = chain.At[last];
            var other = 1 - hand;
            var scale = VrCamera.WorldScale;
            var half = FistHalf * scale;
            var fist = 2f * half;
            var beside = Beside * scale;
            var turned = Vector3.Dot(chain.Way(along), axis) >= 0f ? 1f : -1f;
            // The bends the line has before this place: gone, should this fist become the one nearest to the tool, from
            // which the line then goes around things. Bends the chain had no points for are taken as beyond the others.
            var bendsBefore = 0;
            for (var k = 0; k < line.Drawn; k++)
                if (chain.Along(line.BendPoint[k]) < along) bendsBefore = k + 1;
            if (line.Drawn > 0 && bendsBefore == line.Drawn) bendsBefore = line.Wrap.Count;
            if (line.Held[other] > 0)
            {
                var otherIn = chain.Along(line.Held[other]);
                var otherOut = chain.Along(line.Held[other] + 1);
                var beyond = along >= (otherIn + otherOut) * 0.5f;
                float innerIn, innerOut, outerIn, outerOut;
                if (beyond)
                {
                    innerIn = otherIn;
                    innerOut = otherOut;
                    outerIn = Mathf.Max(along - half, otherOut + beside);
                    outerOut = outerIn + fist;
                }
                else
                {
                    outerIn = otherIn;
                    outerOut = otherOut;
                    innerOut = Mathf.Min(along + half, otherIn - beside);
                    innerIn = innerOut - fist;
                }
                if (innerIn < beside || outerOut > total - beside) return false;
                var innerPoint = Mathf.Clamp(chain.PointAt(innerIn), 1, last - 4);
                var outerPoint = Mathf.Clamp(chain.PointAt(outerIn), innerPoint + 2, last - 2);
                SpreadPoints[0] = innerPoint;
                SpreadAlongs[0] = innerIn;
                SpreadPoints[1] = innerPoint + 1;
                SpreadAlongs[1] = innerOut;
                SpreadPoints[2] = outerPoint;
                SpreadAlongs[2] = outerIn;
                SpreadPoints[3] = outerPoint + 1;
                SpreadAlongs[3] = outerOut;
                chain.Spread(SpreadPoints, SpreadAlongs, 4);
                line.HeldAt[hand] = at;
                line.Turned[hand] = turned;
                line.Axis[hand] = axis * turned;
                line.Held[hand] = beyond ? outerPoint : innerPoint;
                line.Held[other] = beyond ? innerPoint : outerPoint;
                var inner = beyond ? other : hand;
                var outer = beyond ? hand : other;
                line.Mid = Mathf.Max(outerIn - innerOut, (line.HipSide(outer) - line.ToolSide(inner)).magnitude);
                if (beyond) line.Rest = Mathf.Max(total - outerOut, (end - line.ToolSide(hand)).magnitude);
                else line.Near = Mathf.Max(innerIn, (line.HipSide(hand) - hip).magnitude);
            }
            else
            {
                if (total < fist + 2f * beside) return false;
                var inAlong = Mathf.Clamp(along - half, beside, total - fist - beside);
                var outAlong = inAlong + fist;
                var point = Mathf.Clamp(chain.PointAt(inAlong), 1, last - 2);
                SpreadPoints[0] = point;
                SpreadAlongs[0] = inAlong;
                SpreadPoints[1] = point + 1;
                SpreadAlongs[1] = outAlong;
                chain.Spread(SpreadPoints, SpreadAlongs, 2);
                line.HeldAt[hand] = at;
                line.Turned[hand] = turned;
                line.Axis[hand] = axis * turned;
                line.Held[hand] = point;
                line.Mid = 0f;
                line.Near = Mathf.Max(inAlong, (line.HipSide(hand) - hip).magnitude);
                line.Rest = Mathf.Max(total - outAlong, (end - line.ToolSide(hand)).magnitude);
            }
            line.HandKnown[hand] = false;
            line.Draws = false;
            Order(line, out _, out var nearestToTool);
            if (nearestToTool == hand) line.Wrap.RemoveFirst(bendsBefore);
            line.Drawn = 0;
            line.Relay = true;
            return true;
        }

        // Where the fist of a hand that holds a tool's line is now, and the way through it.
        public static void Carry(int index, int hand, Vector3 at, Vector3 axis)
        {
            var line = Lines[index];
            line.HeldAt[hand] = at;
            line.Axis[hand] = axis * line.Turned[hand];
        }

        // Where the line leaves that hand's fist towards the tool: from there a pull of the hand goes to the tool.
        public static bool ToolSide(int index, int hand, out Vector3 at)
        {
            var line = Lines[index];
            at = line.Out && line.Held[hand] > 0 ? line.ToolSide(hand) : Vector3.zero;
            return line.Out && line.Held[hand] > 0;
        }

        public static bool Holds(int index, int hand) => Lines[index].Out && Lines[index].Held[hand] > 0;

        // The hand that holds a tool's line nearest to the tool, and how much line lies from it to the tool.
        public static bool Outer(int index, out int hand, out float rest)
        {
            var line = Lines[index];
            Order(line, out _, out hand);
            rest = line.Rest;
            return line.Out && hand >= 0;
        }

        // A hand lets a tool's line go: its part of the line goes to the hand that still holds it, or to the hip.
        public static void Drop(int index, int hand)
        {
            var line = Lines[index];
            if (line.Held[hand] <= 0) return;
            var chain = line.Line;
            var last = chain.At.Length - 1;
            var other = 1 - hand;
            line.Drawn = 0;
            line.Relay = true;
            // The line that lay in the fist is free line again.
            var fist = 2f * FistHalf * VrCamera.WorldScale;
            if (line.Held[other] > 0)
            {
                if (line.Held[hand] > line.Held[other]) line.Rest += line.Mid + fist;
                else line.Near += line.Mid + fist;
                line.Mid = 0f;
                line.Held[hand] = -1;
                var inAlong = chain.Along(line.Held[other]);
                var outAlong = chain.Along(line.Held[other] + 1);
                var point = Mathf.Clamp(chain.PointAt(inAlong), 1, last - 2);
                SpreadPoints[0] = point;
                SpreadAlongs[0] = inAlong;
                SpreadPoints[1] = point + 1;
                SpreadAlongs[1] = outAlong;
                chain.Spread(SpreadPoints, SpreadAlongs, 2);
                line.Held[other] = point;
                return;
            }
            line.Held[hand] = -1;
            line.PaidOut = line.Near + fist + line.Rest;
            chain.Spread(-1, 0f, -1, 0f);
        }

        public static void Hide()
        {
            foreach (var line in Lines)
            {
                line.Out = false;
                line.Held[0] = line.Held[1] = -1;
                Unwrap(line);
            }
        }

        // The sun: the brightest light that shines from one direction, looked for now and then.
        private static bool TryGetSun(out Vector3 toSun)
        {
            if (Time.unscaledTime >= nextSun)
            {
                nextSun = Time.unscaledTime + 5f;
                var before = sun;
                sun = null;
                foreach (var light in Object.FindObjectsOfType<Light>())
                    if (light != null && light.type == LightType.Directional && light.isActiveAndEnabled && (sun == null || light.intensity > sun.intensity)) sun = light;
                if (sun != before && logs++ < 40) Plugin.Log.LogInfo("Tool line: shaded by " + (sun != null ? "the light " + sun.name : "no sun, none found"));
            }
            toSun = sun != null ? -sun.transform.forward : Vector3.zero;
            return sun != null && sun.isActiveAndEnabled;
        }

        // How much of the sun reaches the line's points: a few of them asked each frame, taken on smoothly.
        private static void Shade(Shown line, Vector3 toSun, float dt)
        {
            var player = VrToolCollide.Player();
            var reach = ShadowReach * VrCamera.WorldScale;
            var at = line.Line.At;
            for (var n = 0; n < RaysEachFrame; n++)
            {
                var i = line.Asked = (line.Asked + 1) % at.Length;
                var count = Physics.RaycastNonAlloc(at[i], toSun, ShadowHits, reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                var shadowed = false;
                for (var h = 0; h < count && !shadowed; h++)
                    shadowed = !VrToolCollide.Own(ShadowHits[h].collider, player) && !VrLooseTools.Owns(ShadowHits[h].collider);
                line.LitGoal[i] = shadowed ? 0f : 1f;
            }
            for (var i = 0; i < at.Length; i++) line.Lit[i] = Mathf.MoveTowards(line.Lit[i], line.LitGoal[i], LightRate * dt);
        }

        // From VrLooseTools.Place, after the lines were stepped: their bands for this frame, turned to the head.
        public static void Build()
        {
            var vr = VrCamera.Instance;
            if (vr == null) return;
            var eye = vr.transform.position;
            var half = Width * 0.5f * VrCamera.WorldScale;
            var toSun = Vector3.zero;
            var shaded = VrLooseTools.Shaded && AnyOut() && TryGetSun(out toSun);
            var edgeTo = Mathf.Cos(EdgeTurn * Mathf.Deg2Rad);
            var edgeOut = Mathf.Sin(EdgeTurn * Mathf.Deg2Rad);
            foreach (var line in Lines)
            {
                if (!line.Out) continue;
                if (shaded) Shade(line, toSun, Mathf.Min(Time.deltaTime, 1f / 30f));
                if (line.Mesh == null)
                {
                    line.Mesh = new Mesh { name = "ShipbreakerVR Tool Line", hideFlags = HideFlags.HideAndDontSave };
                    line.Mesh.MarkDynamic();
                }
                Vertices.Clear();
                Colors.Clear();
                var at = line.Line.At;
                var rows = (at.Length - 1) * Between + 1;
                for (var row = 0; row < rows; row++)
                {
                    var i = row / Between;
                    var t = (row % Between) / (float)Between;
                    Vector3 point, along;
                    if (i >= at.Length - 1)
                    {
                        point = at[at.Length - 1];
                        along = at[at.Length - 1] - at[at.Length - 2];
                    }
                    else if (i == line.Held[0] || i == line.Held[1])
                    {
                        // Through a fist the line is straight, not part of the curve.
                        point = Vector3.Lerp(at[i], at[i + 1], t);
                        along = at[i + 1] - at[i];
                    }
                    else
                    {
                        var p0 = at[Mathf.Max(i - 1, 0)];
                        var p1 = at[i];
                        var p2 = at[i + 1];
                        var p3 = at[Mathf.Min(i + 2, at.Length - 1)];
                        // Catmull-Rom through the points, with its direction.
                        point = 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * (t * t) + (3f * p1 - p0 - 3f * p2 + p3) * (t * t * t));
                        along = 0.5f * ((p2 - p0) + (2f * p0 - 5f * p1 + 4f * p2 - p3) * (2f * t) + (3f * p1 - p0 - 3f * p2 + p3) * (3f * t * t));
                    }
                    var toEye = eye - point;
                    var side = Vector3.Cross(along, toEye);
                    var out1 = side.sqrMagnitude > 1e-12f ? side.normalized : Vector3.zero;
                    side = out1 * half;
                    var light = row % 2 == 0 ? 1f : Band;
                    Vertices.Add(point - side);
                    Vertices.Add(point);
                    Vertices.Add(point + side);
                    if (!shaded)
                    {
                        Colors.Add(new Color(Edge * light, Edge * light, Edge * light, 1f));
                        Colors.Add(new Color(light, light, light, 1f));
                        Colors.Add(new Color(Edge * light, Edge * light, Edge * light, 1f));
                        continue;
                    }
                    // A round line: its middle faces the eye, its two sides are turned away to the left and the right,
                    // and each takes the sun by how far it faces it (none in shadow).
                    toEye = toEye.sqrMagnitude > 1e-12f ? toEye.normalized : Vector3.zero;
                    var lit = Sun * Mathf.Lerp(line.Lit[Mathf.Min(i, at.Length - 1)], line.Lit[Mathf.Min(i + 1, at.Length - 1)], t);
                    var left = Mathf.Min(1f, Ambient + lit * Mathf.Max(0f, Vector3.Dot(toEye * edgeTo - out1 * edgeOut, toSun))) * light * Limb;
                    var middle = Mathf.Min(1f, Ambient + lit * Mathf.Max(0f, Vector3.Dot(toEye, toSun))) * light;
                    var right = Mathf.Min(1f, Ambient + lit * Mathf.Max(0f, Vector3.Dot(toEye * edgeTo + out1 * edgeOut, toSun))) * light * Limb;
                    Colors.Add(new Color(left, left, left, 1f));
                    Colors.Add(new Color(middle, middle, middle, 1f));
                    Colors.Add(new Color(right, right, right, 1f));
                }
                var built = line.Mesh.vertexCount == Vertices.Count;
                line.Mesh.SetVertices(Vertices);
                line.Mesh.SetColors(Colors);
                if (!built)
                {
                    Triangles.Clear();
                    for (var row = 0; row + 1 < rows; row++)
                        for (var column = 0; column < 2; column++)
                        {
                            var a = row * 3 + column;
                            var b = a + 3;
                            Triangles.Add(a);
                            Triangles.Add(b);
                            Triangles.Add(a + 1);
                            Triangles.Add(a + 1);
                            Triangles.Add(b);
                            Triangles.Add(b + 1);
                        }
                    line.Mesh.SetTriangles(Triangles, 0);
                }
                line.Mesh.bounds = new Bounds(eye, Vector3.one * 1000f);
            }
        }

        // From our UI pass for each eye (VrUiPass), after the laser: the lines, hidden by what lies in front of them.
        public static void Draw(CustomPassContext context, Camera vrCamera)
        {
            if (vrCamera == null || context.hdCamera.camera != vrCamera) return;
            if (!AnyOut()) return;
            if (material == null) material = VrUtil.DepthTestedMaterial(LineColor);
            VrUi.GetEye(context.hdCamera, out var view, out var proj);
            var cmd = context.cmd;
            cmd.SetRenderTarget(context.cameraColorBuffer, context.cameraDepthBuffer, 0, CubemapFace.Unknown, -1);
            cmd.SetViewport(new Rect(0, 0, context.hdCamera.actualWidth, context.hdCamera.actualHeight));
            cmd.SetViewProjectionMatrices(view, proj);
            foreach (var line in Lines)
                if (line.Out && line.Mesh != null && line.Mesh.vertexCount > 0) cmd.DrawMesh(line.Mesh, Matrix4x4.identity, material, 0, 0);
            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            context.renderContext.SetupCameraProperties(context.hdCamera.camera, true);
        }

        // On unload (hot reload).
        public static void Release()
        {
            foreach (var line in Lines)
            {
                line.Out = false;
                Unwrap(line);
                if (line.Mesh != null) Object.Destroy(line.Mesh);
                line.Mesh = null;
            }
            if (material != null) Object.Destroy(material);
            material = null;
        }
    }
}
