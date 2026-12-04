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
        public void NoDustWhereTheGlassHasAHole()
        {
            const int size = 128;
            var dust = VisorGlass.Dust(size, 3);
            var some = 0;
            foreach (var value in dust) if (value > 0) some++;
            Assert.True(some > size * size / 20);
            // Mostly clear glass: the dust is faint.
            long sum = 0;
            foreach (var value in dust) sum += value;
            Assert.True(sum / (float)dust.Length < 40f);

            var cracks = new List<VisorGlass.Crack> { VisorGlass.Place(0, 9, true), VisorGlass.Place(1, 9, false) };
            var cut = VisorGlass.WithHoles(dust, size, cracks);
            var emptied = 0;
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var inHole = VisorGlass.InHole(cracks, VisorGlass.PlaceOf(x, y, size));
                    if (inHole)
                    {
                        emptied++;
                        Assert.Equal(0, cut[y * size + x]);
                    }
                    else Assert.Equal(dust[y * size + x], cut[y * size + x]);
                }
            Assert.True(emptied > 0);
            // The crack without a hole cuts nothing out.
            Assert.False(VisorGlass.InHole(cracks[1], cracks[1].At));
            Assert.True(VisorGlass.InHole(cracks[0], cracks[0].At));
        }

        [Fact]
        public void TheSunLightsTheGlassOnlyFromAhead()
        {
            Assert.Equal(1f, VisorGlass.SunGain(Vector3.forward), 5);
            Assert.Equal(0f, VisorGlass.SunGain(Vector3.back));
            Assert.Equal(0f, VisorGlass.SunGain(Vector3.right), 5);
            Assert.True(VisorGlass.SunGain(new Vector3(1f, 0f, 1f)) < 0.5f);
            // Its reflections lie across the middle of the view from it.
            var ghost = VisorGlass.Ghost(new Vector3(0.3f, 0.2f, 0.9f).normalized, 0.7f);
            Assert.True(ghost.x < 0f && ghost.y < 0f && ghost.z > 0f);
            Assert.Equal(1f, ghost.magnitude, 5);
        }
    }
}
