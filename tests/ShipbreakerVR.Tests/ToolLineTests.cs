using System.Collections.Generic;
using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    // The line from the hip to a tool (ToolLine) and the pieces a tool's model is cut into (ToolPieces).
    public class ToolLineTests
    {
        private static ToolLine Stepped(Vector3 from, Vector3 to, float length, int steps)
        {
            var line = new ToolLine(26);
            line.Lay(from, to, Vector3.down * 0.02f);
            for (var i = 0; i < steps; i++) line.Step(from, to, length, Vector3.zero, Vector3.zero, 0.98f, 0.1f, 14);
            return line;
        }

        [Fact]
        public void LineHeldInAHandKeepsItsLengthToTheTool()
        {
            // 2 m from the hip to the tool, 3 m of line out, a hand takes it 0.5 m beside the hip.
            var line = new ToolLine(21);
            var hip = Vector3.zero;
            var tool = new Vector3(2f, 0f, 0f);
            line.Lay(hip, tool, new Vector3(0f, -0.02f, 0f));
            for (var i = 0; i < 200; i++) line.Step(hip, tool, 3f, Vector3.zero, Vector3.zero, 0.98f, 0.1f, 14);
            var hand = line.At[5] + new Vector3(0f, 0.03f, 0f);
            Assert.True(line.Nearest(hand, out var along) < 0.05f);
            Assert.InRange(along, 0.7f, 0.8f);
            var held = line.PointAt(along);
            Assert.Equal(5, held);
            var rest = line.Length() - along;
            // The hand goes 0.3 m away from the tool; the tool's end follows it by as much, as the pull would bring it.
            var pulledHand = hand + new Vector3(-0.3f, 0f, 0f);
            var straight = (tool - pulledHand).magnitude;
            var far = System.Math.Max(rest, straight);
            // As the hip reels it: a quarter more than the way to the hand, and a little spare.
            var near = (pulledHand - hip).magnitude * 1.25f + 0.12f;
            for (var i = 0; i < 200; i++) line.Step(hip, tool, far, held, pulledHand, near, Vector3.zero, Vector3.zero, 0.98f, 0.1f, 14);
            Assert.True((line.At[held] - pulledHand).magnitude < 1e-4f, "the held point is not in the hand");
            var beyond = 0f;
            for (var i = held; i + 1 < line.At.Length; i++) beyond += (line.At[i + 1] - line.At[i]).magnitude;
            Assert.InRange(beyond, far - 0.03f, far + 0.03f);
            var before = 0f;
            for (var i = 0; i < held; i++) before += (line.At[i + 1] - line.At[i]).magnitude;
            Assert.InRange(before, near - 0.03f, near + 0.03f);
        }

        [Fact]
        public void HandOverHandTheChainDoesNotRunOutOfPoints()
        {
            // 4 m to the tool, the line straight. The hands take it in turn, each beyond the other, six times over.
            var line = new ToolLine(26);
            var hip = Vector3.zero;
            var tool = new Vector3(4f, 0f, 0f);
            line.Lay(hip, tool, Vector3.zero);
            var innerAlong = 0.4f;
            var innerPoint = line.PointAt(innerAlong);
            line.Spread(innerPoint, innerAlong, -1, 0f);
            for (var turn = 0; turn < 6; turn++)
            {
                var outerAlong = innerAlong + 0.5f;
                var first = System.Math.Min(System.Math.Max(line.PointAt(innerAlong), 1), 23);
                var second = System.Math.Min(System.Math.Max(line.PointAt(outerAlong), first + 1), 24);
                line.Spread(first, innerAlong, second, outerAlong);
                Assert.InRange(line.Along(first), innerAlong - 0.01f, innerAlong + 0.01f);
                Assert.InRange(line.Along(second), outerAlong - 0.01f, outerAlong + 0.01f);
                Assert.InRange(line.Length(), 3.99f, 4.01f);
                Assert.True(second < 24, $"turn {turn}: the far hand is at the chain's last point");
                // The near hand lets go; the far one is the near one of the next turn.
                innerAlong = outerAlong;
            }
        }

        [Fact]
        public void TwoHandsHoldTheLineEachStretchKeepsItsLength()
        {
            var line = new ToolLine(26);
            var hip = Vector3.zero;
            var tool = new Vector3(3f, 0f, 0f);
            line.Lay(hip, tool, new Vector3(0f, -0.02f, 0f));
            line.Spread(4, 0.5f, 9, 1.1f);
            var left = new ToolLine.Hold { Point = 4, At = new Vector3(0.4f, 0.2f, 0f), Length = 0.6f };
            var right = new ToolLine.Hold { Point = 9, At = new Vector3(0.9f, 0.2f, 0f), Length = 0.7f };
            var far = 2.3f;
            for (var i = 0; i < 300; i++) line.Step(hip, tool, far, left, right, Vector3.zero, Vector3.zero, 0.95f, 0.1f, 14);
            Assert.True((line.At[4] - left.At).magnitude < 1e-4f);
            Assert.True((line.At[9] - right.At).magnitude < 1e-4f);
            Assert.InRange(line.Along(4), 0.57f, 0.63f);
            Assert.InRange(line.Along(9) - line.Along(4), 0.67f, 0.73f);
            Assert.InRange(line.Length() - line.Along(9), far - 0.04f, far + 0.04f);
        }

        [Fact]
        public void TautLineIsStraight()
        {
            var to = new Vector3(3f, 0f, 0f);
            var line = Stepped(Vector3.zero, to, 3f, 120);
            Assert.InRange(line.Length(), 2.99f, 3.02f);
            foreach (var point in line.At) Assert.InRange(Mathf.Abs(point.y) + Mathf.Abs(point.z), 0f, 0.02f);
        }

        [Fact]
        public void SlackLineKeepsItsLengthAndBows()
        {
            var to = new Vector3(1f, 0f, 0f);
            var line = Stepped(Vector3.zero, to, 2f, 200);
            Assert.InRange(line.Length(), 1.9f, 2.1f);
            var furthest = 0f;
            foreach (var point in line.At) furthest = Mathf.Max(furthest, Mathf.Abs(point.y) + Mathf.Abs(point.z));
            Assert.True(furthest > 0.3f, $"a line twice as long as the way bows out, {furthest:0.00} m here");
            Assert.Equal(Vector3.zero, line.At[0]);
            Assert.Equal(to, line.At[line.At.Length - 1]);
        }

        [Fact]
        public void LineGoesAlongWithThePlayer()
        {
            // The ends and the surroundings move 5 cm a step: the line must not trail behind.
            var line = new ToolLine(26);
            var from = Vector3.zero;
            var to = new Vector3(1f, 0f, 0f);
            line.Lay(from, to, Vector3.down * 0.02f);
            var way = new Vector3(0f, 0f, 0.05f);
            for (var i = 0; i < 100; i++)
            {
                from += way;
                to += way;
                line.Step(from, to, 1.3f, i == 0 ? Vector3.zero : way, way, 0.98f, 0.1f, 14);
            }
            var middle = line.At[13];
            Assert.InRange(middle.z - from.z, -0.05f, 0.05f);
        }

        [Fact]
        public void HipReelsWithTheToolInTheHand()
        {
            // Paid out at once to the way plus slack, wound in slowly, never past the line's length.
            Assert.Equal(0.5f * 1.25f + 0.12f, ToolLine.PaidOut(0.2f, 0.5f, 5f, true, 0.25f, 0.12f, 1.2f, 0.011f), 4);
            Assert.Equal(3f - 0.012f, ToolLine.PaidOut(3f, 0.5f, 5f, true, 0.25f, 0.12f, 1.2f, 0.01f), 4);
            Assert.Equal(5f, ToolLine.PaidOut(1f, 4.8f, 5f, true, 0.25f, 0.12f, 1.2f, 0.011f), 4);
        }

        [Fact]
        public void LineOfAToolAfloatStaysOut()
        {
            Assert.Equal(3f, ToolLine.PaidOut(3f, 0.5f, 5f, false, 0.25f, 0.12f, 1.2f, 0.011f), 4);
            Assert.Equal(4f, ToolLine.PaidOut(3f, 4f, 5f, false, 0.25f, 0.12f, 1.2f, 0.011f), 4);
            Assert.Equal(5f, ToolLine.PaidOut(3f, 6f, 5f, false, 0.25f, 0.12f, 1.2f, 0.011f), 4);
        }

        [Fact]
        public void TautLineStopsToolAndBodyMovingApart()
        {
            // Slack, or already coming back: nothing.
            Assert.Equal(0f, ToolLine.Taut(1f, -0.1f, 4f, 1f, 0.2f, 0.01f));
            Assert.Equal(0f, ToolLine.Taut(-2f, 0.05f, 4f, 1f, 0.2f, 0.01f));
            // A 5 kg tool leaving a 100 kg body at 2 m/s, the line just at its end: the impulse takes all of the
            // 2 m/s between them, and the tool nearly all of the change.
            var impulse = ToolLine.Taut(2f, 0.0001f, 4f, 1f, 1f / 5f, 1f / 100f);
            var tool = impulse / 5f;
            var body = impulse / 100f;
            Assert.InRange(tool + body, 1.99f, 2.01f);
            Assert.InRange(tool, 1.89f, 1.92f);
            // A body that holds on does not give.
            Assert.InRange(ToolLine.Taut(2f, 0.0001f, 4f, 1f, 1f / 5f, 0f) / 5f, 1.99f, 2.01f);
        }

        // A box of that size around the origin, as corner points and triangles.
        private static void Box(Vector3 half, List<Vector3> vertices, List<int> triangles, Vector3 at)
        {
            var start = vertices.Count;
            for (var i = 0; i < 8; i++)
                vertices.Add(at + new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z));
            int[] quads = { 0, 1, 3, 2, 4, 6, 7, 5, 0, 4, 5, 1, 2, 3, 7, 6, 0, 2, 6, 4, 1, 5, 7, 3 };
            for (var q = 0; q < quads.Length; q += 4)
            {
                triangles.Add(start + quads[q]); triangles.Add(start + quads[q + 1]); triangles.Add(start + quads[q + 2]);
                triangles.Add(start + quads[q]); triangles.Add(start + quads[q + 2]); triangles.Add(start + quads[q + 3]);
            }
        }

        [Fact]
        public void LongToolIsCutAlongItsLongSides()
        {
            // The cutter's size: 16 x 34 x 93 cm. Its short side stays whole.
            var cells = ToolPieces.Cells(new Vector3(0.16f, 0.34f, 0.93f));
            Assert.Equal(1, cells.x);
            Assert.Equal(4, cells.y);
            Assert.Equal(12, cells.z);
        }

        [Fact]
        public void PiecesFollowAnLShape()
        {
            // An L of two bars, each 10 cm thick: 40 cm along x at the bottom, 40 cm up at the left. The box around it
            // is 40 x 40 cm; the pieces must leave its empty upper right corner empty.
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Box(new Vector3(0.2f, 0.05f, 0.05f), vertices, triangles, new Vector3(0.2f, 0.05f, 0f));
            Box(new Vector3(0.05f, 0.2f, 0.05f), vertices, triangles, new Vector3(0.05f, 0.2f, 0f));
            var pieces = ToolPieces.Split(vertices.ToArray(), triangles.ToArray());
            Assert.True(pieces.Count >= 5, $"{pieces.Count} piece(s)");
            foreach (var piece in pieces)
            {
                var points = piece.Flat ? new[] { piece.Center + piece.U * piece.Half.x + piece.V * piece.Half.y, piece.Center - piece.U * piece.Half.x - piece.V * piece.Half.y } : piece.Points;
                foreach (var p in points)
                    Assert.False(p.x > 0.11f && p.y > 0.11f, $"a piece reaches into the empty corner at {p}");
                // No piece is larger than a cell and a bit.
                Assert.InRange((piece.Flat ? piece.Half.magnitude * 2f : Extent(piece.Points)), 0f, 0.2f);
            }
        }

        private static float Extent(Vector3[] points)
        {
            var min = points[0];
            var max = points[0];
            foreach (var p in points)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            return (max - min).magnitude;
        }

        [Fact]
        public void FlatPatchBecomesAPlate()
        {
            // A square of two triangles has no volume for a hull.
            var points = new List<Vector3> { new Vector3(0f, 0f, 0f), new Vector3(0.05f, 0f, 0f), new Vector3(0.05f, 0.05f, 0f), new Vector3(0f, 0.05f, 0f) };
            Assert.True(ToolPieces.TryPiece(points, 1f, out var piece));
            Assert.True(piece.Flat);
            Assert.InRange(piece.Half.z, 0.0029f, 0.0031f);
            Assert.InRange(Mathf.Abs(piece.N.z), 0.99f, 1.01f);
            Assert.InRange((piece.Center - new Vector3(0.025f, 0.025f, 0f)).magnitude, 0f, 0.001f);
        }

        [Fact]
        public void SolidPatchBecomesAHull()
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Box(new Vector3(0.03f, 0.03f, 0.03f), vertices, triangles, Vector3.zero);
            var pieces = ToolPieces.Split(vertices.ToArray(), triangles.ToArray());
            Assert.Single(pieces);
            Assert.False(pieces[0].Flat);
            Assert.Equal(8, pieces[0].Points.Length);
        }

        // A fist is a tube the line runs through: two points next to each other are held, one at either end of it.
        private static ToolLine ThroughAFist(out Vector3 hip, out Vector3 tool, out Vector3 into, out Vector3 outOf, out float near, out float far)
        {
            var line = new ToolLine(26);
            hip = Vector3.zero;
            tool = new Vector3(2f, 0f, 0f);
            line.Lay(hip, tool, new Vector3(0f, -0.02f, 0f));
            for (var i = 0; i < 100; i++) line.Step(hip, tool, 2.5f, Vector3.zero, Vector3.zero, 0.98f, 0.1f, 14);
            // The fist 10 cm long, a metre along the line, lifted off it and turned upright.
            line.Spread(new[] { 10, 11 }, new[] { 1f, 1.1f }, 2);
            into = new Vector3(0.9f, 0.3f, 0f);
            outOf = new Vector3(0.9f, 0.4f, 0f);
            near = 1.05f;
            far = 1.4f;
            var holds = new[]
            {
                new ToolLine.Hold { Point = 10, At = into, Length = near },
                new ToolLine.Hold { Point = 11, At = outOf, Length = 0.1f },
            };
            for (var i = 0; i < 300; i++) line.Step(hip, tool, far, holds, 2, Vector3.zero, Vector3.zero, 0.95f, 0.1f, 14);
            return line;
        }

        [Fact]
        public void LineThroughAFistIsStraightInItAndHeldAtBothEnds()
        {
            var line = ThroughAFist(out _, out _, out var into, out var outOf, out _, out _);
            Assert.True((line.At[10] - into).magnitude < 1e-5f);
            Assert.True((line.At[11] - outOf).magnitude < 1e-5f);
        }

        [Fact]
        public void LineThroughAFistKeepsEachStretchsLength()
        {
            var line = ThroughAFist(out _, out _, out _, out _, out var near, out var far);
            Assert.InRange(line.Along(10), near - 0.03f, near + 0.03f);
            Assert.InRange(line.Length() - line.Along(11), far - 0.03f, far + 0.03f);
        }

        [Fact]
        public void LineBendsOnlyOutsideTheFist()
        {
            var line = ThroughAFist(out var hip, out var tool, out var into, out var outOf, out _, out _);
            // Neither stretch runs through the fist: the points before it stay on the hip's side of its entry along
            // the fist's axis or beside it, never between its two ends.
            var axis = (outOf - into).normalized;
            for (var i = 1; i < line.At.Length - 1; i++)
            {
                if (i == 10 || i == 11) continue;
                var along = Vector3.Dot(line.At[i] - into, axis);
                var beside = (line.At[i] - into - axis * along).magnitude;
                Assert.False(along > 0.005f && along < 0.095f && beside < 0.005f, $"point {i} lies inside the fist");
            }
            Assert.True((line.At[0] - hip).magnitude < 1e-6f && (line.At[25] - tool).magnitude < 1e-6f);
        }

        [Fact]
        public void TwoFistsHoldFourPointsInTheirOrder()
        {
            var line = new ToolLine(26);
            var hip = Vector3.zero;
            var tool = new Vector3(3f, 0f, 0f);
            line.Lay(hip, tool, new Vector3(0f, -0.02f, 0f));
            line.Spread(new[] { 6, 7, 15, 16 }, new[] { 0.8f, 0.9f, 1.9f, 2f }, 4);
            Assert.InRange(line.Along(6), 0.78f, 0.82f);
            Assert.InRange(line.Along(7), 0.88f, 0.92f);
            Assert.InRange(line.Along(15), 1.88f, 1.92f);
            Assert.InRange(line.Along(16), 1.98f, 2.02f);
            var holds = new[]
            {
                new ToolLine.Hold { Point = 6, At = new Vector3(0.8f, 0.2f, 0f), Length = 0.9f },
                new ToolLine.Hold { Point = 7, At = new Vector3(0.9f, 0.2f, 0f), Length = 0.1f },
                new ToolLine.Hold { Point = 15, At = new Vector3(1.9f, 0.2f, 0f), Length = 1.1f },
                new ToolLine.Hold { Point = 16, At = new Vector3(2f, 0.2f, 0f), Length = 0.1f },
            };
            for (var i = 0; i < 300; i++) line.Step(hip, tool, 1.2f, holds, 4, Vector3.zero, Vector3.zero, 0.95f, 0.1f, 14);
            for (var h = 0; h < 4; h++) Assert.True((line.At[holds[h].Point] - holds[h].At).magnitude < 1e-5f);
            Assert.InRange(line.Along(15) - line.Along(7), 1.07f, 1.13f);
        }

        [Fact]
        public void WayIsTheLinesDirectionAtAPlace()
        {
            var line = new ToolLine(11);
            line.Lay(Vector3.zero, new Vector3(0f, 0f, 2f), Vector3.zero);
            var way = line.Way(1f);
            Assert.InRange(way.z, 0.999f, 1.001f);
            Assert.InRange(line.Way(5f).z, 0.999f, 1.001f);
        }
        // The line in the hand while the body thrusts (Raik, 2026-11-29: a loop came out of it): stepped twice a frame,
        // as VrLooseTools.Place runs, and carried by the way the body moved since the step before, it lies as it does
        // at rest. Physics at 50 Hz with the body interpolated, frames at 80 Hz, 10 m/s² for 2 s.
        [Theory]
        [InlineData(0f)]
        [InlineData(10f)]
        public void LineInTheHandKeepsItsShapeUnderThrust(float accel)
        {
            Assert.InRange(Bulge(accel) - Bulge(0f), -0.005f, 0.005f);
        }

        // How far the line lies off the straight way from the hip to the hand at the end of the run.
        private static float Bulge(float accel)
        {
            const float fixedDt = 0.02f, frameDt = 1f / 80f;
            var hipOff = new Vector3(0.15f, -0.45f, 0.05f);
            var endOff = new Vector3(0.3f, -0.1f, 0.45f);
            Vector3 before = Vector3.zero, body = Vector3.zero, speed = Vector3.zero, shownBefore = Vector3.zero, carriedBefore = Vector3.zero;
            float fixedTime = 0f, t = 0f;
            var line = new ToolLine(48);
            var paid = (endOff - hipOff).magnitude * 1.15f + 0.1f;
            line.Lay(hipOff, endOff, Vector3.down * 0.02f);
            var keep = Mathf.Exp(-7f * frameDt);
            var bend = 1f - Mathf.Exp(-9f * frameDt);
            for (var frame = 0; frame < 80 * 4; frame++)
            {
                t += frameDt;
                while (fixedTime + fixedDt <= t)
                {
                    before = body;
                    if (t > 1f && t < 3f) speed += Vector3.forward * (accel * fixedDt);
                    body += speed * fixedDt;
                    fixedTime += fixedDt;
                }
                var shown = Vector3.Lerp(before, body, (t - fixedTime) / fixedDt);
                for (var pass = 0; pass < 2; pass++)
                {
                    var moved = shown - shownBefore - Vector3.up * (0.05f * frameDt);
                    shownBefore = shown;
                    line.Step(shown + hipOff, shown + endOff, paid, carriedBefore, moved, keep, bend, 14);
                    carriedBefore = moved;
                }
            }
            var hip = line.At[0];
            var axis = (line.At[line.At.Length - 1] - hip).normalized;
            var off = 0f;
            foreach (var p in line.At)
            {
                var d = p - hip;
                off = Mathf.Max(off, (d - axis * Vector3.Dot(d, axis)).magnitude);
            }
            return off;
        }
    }
}
