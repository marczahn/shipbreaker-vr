using System.Collections.Generic;
using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    public class VisorGlassTests
    {
        [Fact]
        public void ACrackForEveryPointTheSuitLost()
        {
            Assert.Equal(0, VisorGlass.From(5, 5, 2).Cracks);
            Assert.Equal(2, VisorGlass.From(3, 5, 2).Cracks);
            Assert.Equal(0, VisorGlass.From(3, 5, 2).Holes);
            // More damage than the pane has room for adds no crack; a suit the game gave no points has none.
            Assert.Equal(VisorGlass.MaxCracks, VisorGlass.From(0, 20, 2).Cracks);
            Assert.Equal(0, VisorGlass.From(0, 0, 0).Cracks);
        }

        [Fact]
        public void HolesOnceTheSuitLosesItsAir()
        {
            Assert.Equal(0, VisorGlass.From(2, 5, 2).Holes);
            Assert.Equal(1, VisorGlass.From(1, 5, 2).Holes);
            Assert.Equal(2, VisorGlass.From(0, 5, 2).Holes);
            // Never more holes than cracks.
            Assert.Equal(1, VisorGlass.From(0, 1, 3).Holes);
        }

        [Fact]
        public void PlacesOnThePaneAndBack()
        {
            Assert.Equal(1f, VisorGlass.Direction(0f, 0f).z, 5);
            var direction = VisorGlass.Direction(0.4f, -0.3f);
            Assert.Equal(1f, direction.magnitude, 5);
            Assert.True(direction.x > 0f && direction.y < 0f);
            var back = VisorGlass.Angles(direction * 3f);
            Assert.Equal(0.4f, back.x, 4);
            Assert.Equal(-0.3f, back.y, 4);
            Assert.Equal(0.5f, VisorGlass.Uv(0f, 0f).x, 5);
            Assert.Equal(1f, VisorGlass.Uv(VisorGlass.HalfWidth, VisorGlass.HalfHeight).y, 5);
        }

        [Fact]
        public void CracksKeepOffTheMiddleOfTheViewAndOnThePane()
        {
            for (var seed = 1; seed < 40; seed++)
                for (var i = 0; i < VisorGlass.MaxCracks; i++)
                {
                    var crack = VisorGlass.Place(i, seed * 977, true);
                    // Its hole does not reach the middle of the view.
                    Assert.True(crack.At.magnitude - crack.Size * 0.3f > 0.12f);
                    Assert.True(Mathf.Abs(crack.At.x) + crack.Size < VisorGlass.HalfWidth);
                    Assert.True(Mathf.Abs(crack.At.y) + crack.Size < VisorGlass.HalfHeight);
                }
        }

        [Fact]
        public void TheSameShiftHasTheSameCracks()
        {
            var a = VisorGlass.Place(2, 4711, true);
            var b = VisorGlass.Place(2, 4711, true);
            Assert.Equal(a.At, b.At);
            Assert.Equal(a.Rim, b.Rim);
            var first = new VisorGlass.Lines();
            var second = new VisorGlass.Lines();
            VisorGlass.Build(a, first);
            VisorGlass.Build(b, second);
            Assert.Equal(first.Vertices, second.Vertices);
            Assert.NotEqual(a.At, VisorGlass.Place(3, 4711, true).At);
        }

        [Fact]
        public void ACracksLinesAreWholeTriangles()
        {
            var lines = new VisorGlass.Lines();
            VisorGlass.Build(VisorGlass.Place(0, 5, false), lines);
            Assert.True(lines.Vertices.Count > 100);
            Assert.Equal(lines.Vertices.Count, lines.Colors.Count);
            Assert.Equal(0, lines.Triangles.Count % 3);
            foreach (var index in lines.Triangles) Assert.InRange(index, 0, lines.Vertices.Count - 1);
            foreach (var vertex in lines.Vertices) Assert.Equal(1f, vertex.magnitude, 4);
        }

        [Fact]
        public void NothingIsDrawnInsideAHole()
        {
            for (var seed = 1; seed < 20; seed++)
            {
                var crack = VisorGlass.Place(1, seed, true);
                var lines = new VisorGlass.Lines();
                VisorGlass.Build(crack, lines);
                var least = float.MaxValue;
                foreach (var rim in crack.Rim) least = Mathf.Min(least, rim);
                foreach (var vertex in lines.Vertices)
                {
                    var from = VisorGlass.Angles(vertex) - crack.At;
                    // Only the rim's own width reaches a little inwards.
                    Assert.True(from.magnitude > least * 0.6f);
                }
            }
        }

        [Fact]
        public void TheDustIsFineAndSparse()
        {
            const int size = 256;
            var dust = VisorGlass.Dust(size, 3);
            var some = 0;
            long sum = 0;
            foreach (var value in dust)
            {
                if (value > 0) some++;
                sum += value;
            }
            // Specks, but nearly all of the glass is clear.
            Assert.True(some > 30);
            Assert.True(some < size * size / 50);
            Assert.True(sum / (float)dust.Length < 2f);
            Assert.Equal(dust, VisorGlass.Dust(size, 3));
        }

        [Fact]
        public void AHoleIsOnlyWhereACrackHasOne()
        {
            var cracks = new List<VisorGlass.Crack> { VisorGlass.Place(0, 9, true), VisorGlass.Place(1, 9, false) };
            Assert.True(VisorGlass.InHole(cracks, cracks[0].At));
            Assert.False(VisorGlass.InHole(cracks, cracks[1].At));
            Assert.False(VisorGlass.InHole(cracks, Vector2.zero));
            Assert.False(VisorGlass.InHole(cracks, cracks[0].At + Vector2.right * cracks[0].Size));
        }

        [Fact]
        public void EachEyeSeesTheSunThroughItsOwnPlaceOfThePane()
        {
            // From the pane's middle: straight towards the sun.
            var sun = new Vector3(0.2f, 0.1f, 1f).normalized;
            var middle = VisorGlass.SunPoint(Vector3.zero, sun);
            Assert.Equal(sun.x, middle.x, 4);
            Assert.Equal(sun.y, middle.y, 4);
            // An eye to the left of the middle sees it further left on the pane, the right one further right; both
            // points lie on the pane, and on the eye's line towards the sun.
            var left = new Vector3(-0.4f, 0f, 0f);
            var right = new Vector3(0.4f, 0f, 0f);
            var forLeft = VisorGlass.SunPoint(left, sun);
            var forRight = VisorGlass.SunPoint(right, sun);
            Assert.True(forLeft.x < middle.x && middle.x < forRight.x);
            Assert.Equal(1f, forLeft.magnitude, 4);
            Assert.True(Vector3.Cross((forLeft - left).normalized, sun).magnitude < 1e-3f);
            Assert.True(Vector3.Cross((forRight - right).normalized, sun).magnitude < 1e-3f);
        }

        [Fact]
        public void TheDustLightsUpAroundTheSun()
        {
            var sun = Vector3.forward;
            Assert.Equal(1f, VisorGlass.Lit(sun, sun), 3);
            var near = VisorGlass.Lit(VisorGlass.Direction(0.15f, 0f), sun);
            var further = VisorGlass.Lit(VisorGlass.Direction(0.5f, 0f), sun);
            var far = VisorGlass.Lit(VisorGlass.Direction(1.4f, 0f), sun);
            Assert.True(near > further && further > far);
            Assert.True(near > 0.5f);
            Assert.True(far < 0.02f);
        }

        [Fact]
        public void TheReflectionsPicturesEndAtTheirEdges()
        {
            const int size = 64;
            foreach (var picture in new[] { VisorGlass.Glow(size), VisorGlass.Star(size, 7), VisorGlass.Ring(size), VisorGlass.Hexagon(size) })
            {
                Assert.Equal(size * size, picture.Length);
                // Nothing in the corners and next to nothing at the edges, so no square shows; something inside.
                Assert.Equal(0, picture[0]);
                Assert.Equal(0, picture[size * size - 1]);
                for (var i = 0; i < size; i++)
                {
                    Assert.True(picture[i] < 12);
                    Assert.True(picture[i * size] < 12);
                }
                var most = 0;
                foreach (var value in picture) most = Mathf.Max(most, value);
                Assert.True(most > 150);
            }
            // The star is brightest in its middle.
            var star = VisorGlass.Star(size, 7);
            Assert.Equal(255, star[size / 2 * size + size / 2]);
        }

        [Fact]
        public void TheSunsReflectionShowsOnlyFromAhead()
        {
            Assert.Equal(1f, VisorGlass.SunGain(Vector3.forward), 5);
            Assert.Equal(0f, VisorGlass.SunGain(Vector3.back));
            Assert.Equal(0f, VisorGlass.SunGain(Vector3.right), 5);
            Assert.Equal(1f, VisorGlass.SunGain(new Vector3(1f, 0f, 1f)), 5);
            Assert.True(VisorGlass.SunGain(new Vector3(1f, 0f, 0.2f)) < 0.6f);
            // Its reflections lie across the middle of the view from it.
            var ghost = VisorGlass.Ghost(new Vector3(0.3f, 0.2f, 0.9f).normalized, 0.7f);
            Assert.True(ghost.x < 0f && ghost.y < 0f && ghost.z > 0f);
            Assert.Equal(1f, ghost.magnitude, 5);
        }
    }
}