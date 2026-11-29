using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    // Where a tool's line lies around the things in its way (LineWrap), with a box as the thing.
    public class LineWrapTests
    {
        private const float Off = 0.025f;
        private static readonly Vector3 BoxLow = new Vector3(-1f, -1f, -1f);
        private static readonly Vector3 BoxHigh = new Vector3(1f, 1f, 1f);
        private static readonly object Box = new object();

        // Where the way from one place to the other enters the box (slabs).
        private static bool Cast(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal, out object thing)
        {
            at = normal = Vector3.zero;
            thing = null;
            var way = to - from;
            var enter = 0f;
            var leave = 1f;
            var side = Vector3.zero;
            for (var axis = 0; axis < 3; axis++)
            {
                if (Mathf.Abs(way[axis]) < 1e-9f)
                {
                    if (from[axis] < BoxLow[axis] || from[axis] > BoxHigh[axis]) return false;
                    continue;
                }
                var low = (BoxLow[axis] - from[axis]) / way[axis];
                var high = (BoxHigh[axis] - from[axis]) / way[axis];
                var sign = -1f;
                if (low > high)
                {
                    var swap = low;
                    low = high;
                    high = swap;
                    sign = 1f;
                }
                if (low > enter)
                {
                    enter = low;
                    side = Vector3.zero;
                    side[axis] = sign;
                }
                leave = Mathf.Min(leave, high);
                if (enter > leave) return false;
            }
            // From inside nothing is met, as with the physics engine.
            if (enter <= 0f) return false;
            at = from + way * enter;
            normal = side;
            thing = Box;
            return true;
        }

        private static bool Free(LineWrap wrap, Vector3 from, Vector3 to)
        {
            var before = from;
            for (var i = 0; i <= wrap.Count; i++)
            {
                var next = i < wrap.Count ? wrap.Bends[i].At : to;
                // Pulled in a little, as a bend lies only just off the edge.
                if (Cast(before, next, out var at, out _, out _) && (at - before).magnitude > 2f * Off && (at - next).magnitude > 2f * Off) return false;
                before = next;
            }
            return true;
        }

        // The tool's end goes on a quarter circle from beside the box to behind it, in steps.
        private static Vector3 End(float turn) => new Vector3(3f * Mathf.Cos(turn), 0f, 3f * Mathf.Sin(turn));

        [Fact]
        public void LineBendsAroundTheEdgeAndComesFreeAgain()
        {
            var wrap = new LineWrap();
            var hip = new Vector3(3f, 0f, -0.5f);
            const int steps = 200;
            for (var i = 0; i <= steps; i++)
            {
                var end = End(Mathf.PI * i / steps);
                wrap.Step(hip, end, Off, Cast);
                Assert.True(Free(wrap, hip, end), $"through the box at step {i}");
            }
            // Behind the box now, at (-3, 0, 0): around its two far edges.
            var behind = End(Mathf.PI);
            Assert.Equal(2, wrap.Count);
            Assert.Same(Box, wrap.Bends[0].Thing);
            Assert.InRange((wrap.Bends[0].At - new Vector3(1f, 0f, 1f)).magnitude, 0f, 0.1f);
            Assert.InRange((wrap.Bends[1].At - new Vector3(-1f, 0f, 1f)).magnitude, 0f, 0.1f);
            Assert.True(wrap.Length(hip, behind) > (behind - hip).magnitude + 0.3f);
            Assert.InRange(wrap.Used(hip) + (behind - wrap.Bends[1].At).magnitude - wrap.Length(hip, behind), -1e-4f, 1e-4f);
            for (var i = steps; i >= 0; i--)
            {
                var end = End(Mathf.PI * i / steps);
                wrap.Step(hip, end, Off, Cast);
                Assert.True(Free(wrap, hip, end), $"through the box at step {i} on the way back");
            }
            Assert.Equal(0, wrap.Count);
        }

        [Fact]
        public void BendSlidesAlongTheEdgeToWhereTheLineIsShortest()
        {
            var wrap = new LineWrap();
            var hip = new Vector3(3f, 0f, -0.5f);
            for (var i = 0; i <= 100; i++) wrap.Step(hip, End(Mathf.PI * i / 100), Off, Cast);
            Assert.Equal(2, wrap.Count);
            // Both ends go up along the box: the bends follow on its edges.
            var up = new Vector3(0f, 0.6f, 0f);
            for (var i = 1; i <= 60; i++)
            {
                wrap.Step(hip + up * (i / 60f), End(Mathf.PI) + up * (i / 60f), Off, Cast);
                Assert.True(Free(wrap, hip + up * (i / 60f), End(Mathf.PI) + up * (i / 60f)), $"through the box at step {i}");
            }
            for (var i = 0; i < 60; i++) wrap.Step(hip + up, End(Mathf.PI) + up, Off, Cast);
            Assert.Equal(2, wrap.Count);
            Assert.InRange(wrap.Bends[0].At.y, 0.5f, 0.7f);
            Assert.InRange(wrap.Bends[1].At.y, 0.5f, 0.7f);
            Assert.InRange((wrap.Bends[0].At - new Vector3(1f, 0.6f, 1f)).magnitude, 0f, 0.15f);
        }

        [Fact]
        public void LineLaidThroughTheBoxStaysStraightUntilItIsFree()
        {
            var wrap = new LineWrap();
            var hip = new Vector3(3f, 0f, 0f);
            wrap.Step(hip, new Vector3(-3f, 0f, 0f), Off, Cast);
            wrap.Step(hip, new Vector3(-3f, 0f, 0.2f), Off, Cast);
            Assert.Equal(0, wrap.Count);
            // Free beside the box, then behind it again: now it bends.
            wrap.Step(hip, new Vector3(-3f, 0f, 4f), Off, Cast);
            for (var i = 1; i <= 40; i++) wrap.Step(hip, new Vector3(-3f, 0f, 4f - 0.1f * i), Off, Cast);
            Assert.True(wrap.Count > 0);
            Assert.True(Free(wrap, hip, new Vector3(-3f, 0f, 0f)));
        }

        [Fact]
        public void BendWhoseThingIsGoneLeavesTheLineStraight()
        {
            var wrap = new LineWrap();
            var hip = new Vector3(3f, 0f, -0.5f);
            for (var i = 0; i <= 100; i++) wrap.Step(hip, End(Mathf.PI * i / 100), Off, Cast);
            Assert.Equal(2, wrap.Count);
            wrap.Remove(1);
            wrap.Remove(0);
            Assert.Equal(0, wrap.Count);
            Assert.Equal((End(Mathf.PI) - hip).magnitude, wrap.Length(hip, End(Mathf.PI)), 4);
        }

        [Fact]
        public void LineIsPushedOutOfWhatItIsInAndSlidesOnIt()
        {
            var line = new ToolLine(11);
            line.Lay(new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), Vector3.zero);
            // A floor at y = -0.05: the slack would bow below it.
            line.Pushes = (Vector3 a, Vector3 b, out Vector3 way) =>
            {
                var deep = -0.05f - Mathf.Min(a.y, b.y);
                way = new Vector3(0f, Mathf.Max(0f, deep), 0f);
                return deep > 0f;
            };
            var end = new Vector3(0.6f, 0f, 0f);
            for (var i = 0; i < 200; i++) line.Step(Vector3.zero, end, 1f, Vector3.zero, new Vector3(0f, -0.002f, 0f), 0.98f, 0.1f, 14);
            foreach (var point in line.At) Assert.True(point.y >= -0.05f - 1e-4f);
            // Lying on the floor it still goes along with its end, sideways: nothing holds it there.
            var middle = line.At[5];
            Assert.True(middle.y < -0.03f);
            for (var i = 0; i < 200; i++)
            {
                end += new Vector3(0f, 0f, 0.005f);
                line.Step(new Vector3(0f, 0f, end.z), end, 1f, Vector3.zero, new Vector3(0f, -0.002f, 0f), 0.98f, 0.1f, 14);
            }
            // (Its slack trails behind a little.)
            Assert.InRange(line.At[5].z - middle.z, 0.5f, 1.2f);
        }
    }
}
