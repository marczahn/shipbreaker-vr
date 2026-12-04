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
            // As in the game, 7 points and air lost below 2: three small holes at the last point, the pane whole.
            Assert.Equal(3, VisorGlass.From(1, 7, 2).Holes);
            Assert.False(VisorGlass.From(1, 7, 2).Shattered);
            Assert.Equal(4, VisorGlass.From(0, 7, 2).Holes);
            Assert.True(VisorGlass.From(0, 7, 2).Shattered);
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
        public void TheMainCrackIsAboutInTheMiddleTheOthersKeepOffItAndAllOnThePane()
        {
            for (var seed = 1; seed < 40; seed++)
                for (var i = 0; i < VisorGlass.MaxCracks; i++)
                {
                    var crack = VisorGlass.Place(i, seed * 977, true);
                    if (i == 0)
                    {
                        // The main one: where the helmet's middle hits, and the largest.
                        Assert.True(crack.At.magnitude < 0.15f);
                        Assert.True(crack.Size > 0.3f);
                    }
                    else
                    {
                        // Its hole does not reach the middle of the view.
                        Assert.True(crack.At.magnitude - crack.Size * 0.3f > 0.12f);
                        Assert.True(crack.Size <= 0.3f);
                    }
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
        public void AThickPaneShowsItsFarSideToo()
        {
            var lines = new VisorGlass.Lines();
            VisorGlass.Build(VisorGlass.Place(1, 5, true), lines, 0.05f);
            var near = 0;
            var far = 0;
            foreach (var vertex in lines.Vertices)
            {
                if (Mathf.Abs(vertex.magnitude - 1f) < 1e-4f) near++;
                else
                {
                    Assert.Equal(1.05f, vertex.magnitude, 4);
                    far++;
                }
            }
            Assert.True(near > 100);
            Assert.True(far > 100);
        }

        [Fact]
        public void AShatteredPaneHasALargeHoleInTheMiddleAndNothingInIt()
        {
            Assert.False(VisorGlass.From(2, 5, 3).Shattered);
            Assert.False(VisorGlass.From(1, 5, 3).Shattered);
            Assert.True(VisorGlass.From(0, 5, 3).Shattered);
            for (var seed = 1; seed < 20; seed++)
            {
                var all = new List<VisorGlass.Crack>();
                for (var i = 0; i < VisorGlass.MaxCracks; i++) all.Add(VisorGlass.Place(i, seed, i >= 3, true));
                var main = all[0];
                Assert.True(main.Hole);
                Assert.True(VisorGlass.InHole(main, Vector2.zero));
                Assert.Equal(VisorGlass.LargeRimSteps, main.Rim.Length);
                foreach (var rim in main.Rim) Assert.InRange(rim, 0.17f, 0.45f);
                Assert.True(Mathf.Abs(main.At.y) + main.Size < VisorGlass.HalfHeight);
                // Only the main crack is large.
                Assert.Equal(VisorGlass.Place(4, seed, true).Rim, all[4].Rim);
                var lines = new VisorGlass.Lines();
                for (var i = 1; i < all.Count; i++) VisorGlass.Build(all[i], lines, 0.05f, all);
                for (var t = 0; t < lines.Triangles.Count; t += 6)
                {
                    // Each line and face is two triangles of four corners; its middle is not in the large hole.
                    var first = lines.Triangles[t];
                    var middle = (lines.Vertices[first] + lines.Vertices[first + 1] + lines.Vertices[first + 2] + lines.Vertices[first + 3]) * 0.25f;
                    var from = VisorGlass.Angles(middle) - main.At;
                    Assert.True(from.magnitude > VisorGlass.RimAt(main, Mathf.Atan2(from.y, from.x)) * 0.85f);
                }
            }
        }

        [Fact]
        public void ACracksLinesStayInItsSize()
        {
            for (var seed = 1; seed < 30; seed++)
            {
                var crack = VisorGlass.Place(seed % VisorGlass.MaxCracks, seed, false);
                var lines = new VisorGlass.Lines();
                VisorGlass.Build(crack, lines);
                foreach (var vertex in lines.Vertices)
                    Assert.True((VisorGlass.Angles(vertex) - crack.At).magnitude < crack.Size * 1.1f);
            }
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

        [Fact]
        public void TheLitGlassIsBrightestAtTheSunAndNeverQuiteDark()
        {
            var sun = VisorGlass.Direction(0.2f, 0.1f);
            Assert.Equal(1f, VisorGlass.Veil(sun, sun), 3);
            var last = 1f;
            for (var off = 0.05f; off < 1.6f; off += 0.05f)
            {
                var veil = VisorGlass.Veil(VisorGlass.Direction(0.2f + off, 0.1f), sun);
                Assert.True(veil < last && veil > 0f);
                last = veil;
            }
            // A few degrees off the sun most of it is gone, half the view away nearly all.
            Assert.True(VisorGlass.Veil(VisorGlass.Direction(0.4f, 0.1f), sun) < 0.4f);
            Assert.True(VisorGlass.Veil(VisorGlass.Direction(1.2f, 0.1f), sun) < 0.03f);
        }

        [Fact]
        public void TheSheenIsAtThePanesRimOnly()
        {
            Assert.Equal(1f, VisorGlass.Rim(0f, 0f), 5);
            Assert.Equal(0f, VisorGlass.Rim(VisorGlass.HalfWidth, 0f), 5);
            Assert.True(VisorGlass.Rim(0f, VisorGlass.HalfHeight + 0.1f) < 0f);
            Assert.Equal(0f, VisorGlass.Sheen(1f));
            Assert.Equal(0f, VisorGlass.Sheen(0.5f));
            Assert.True(VisorGlass.Sheen(0.1f) > VisorGlass.Sheen(0.3f));
            Assert.Equal(1f, VisorGlass.Sheen(0f));
            // The pane itself fades out there.
            Assert.Equal(0f, VisorGlass.Pane(0f));
            Assert.Equal(1f, VisorGlass.Pane(0.5f));
        }

        [Fact]
        public void TheGlasssPictureIsAHazeWithSpecks()
        {
            const int size = 256;
            var glass = VisorGlass.Glass(size, 5);
            var bright = 0;
            long sum = 0;
            foreach (var value in glass)
            {
                // Haze everywhere, so the lit glass is a surface.
                Assert.True(value > 40);
                if (value > 180) bright++;
                sum += value;
            }
            Assert.True(bright > 10);
            Assert.True(bright < size * size / 50);
            Assert.InRange(sum / (float)glass.Length / 255f, VisorGlass.Haze - 0.03f, VisorGlass.Haze + 0.05f);
            Assert.Equal(glass, VisorGlass.Glass(size, 5));
        }

        [Fact]
        public void ScratchesRunTheirWay()
        {
            const int size = 256;
            // Along a scratch the picture changes little, across it much: compare neighbors each way.
            var level = VisorGlass.Scratches(size, 9, 0f);
            long along = 0, across = 0;
            var some = 0;
            for (var y = 0; y < size - 1; y++)
                for (var x = 0; x < size - 1; x++)
                {
                    var here = level[y * size + x];
                    if (here > 0) some++;
                    along += Mathf.Abs(here - level[y * size + x + 1]);
                    across += Mathf.Abs(here - level[(y + 1) * size + x]);
                }
            Assert.True(some > 100);
            Assert.True(some < size * size / 8);
            Assert.True(across > along * 2);
            var upright = VisorGlass.Scratches(size, 9, Mathf.PI / 2f);
            along = across = 0;
            for (var y = 0; y < size - 1; y++)
                for (var x = 0; x < size - 1; x++)
                {
                    along += Mathf.Abs(upright[y * size + x] - upright[(y + 1) * size + x]);
                    across += Mathf.Abs(upright[y * size + x] - upright[y * size + x + 1]);
                }
            Assert.True(across > along * 2);
        }

        [Fact]
        public void TheGlareEndsAtItsEdgesAndHasNeedles()
        {
            const int size = 128;
            var glare = VisorGlass.Glare(size, 11);
            Assert.Equal(0, glare[0]);
            for (var i = 0; i < size; i++)
            {
                Assert.True(glare[i] < 12);
                Assert.True(glare[i * size] < 12);
            }
            Assert.Equal(255, glare[size / 2 * size + size / 2]);
            // Around the middle at one distance the light differs: needles, not a disc.
            var least = 255;
            var most = 0;
            for (var step = 0; step < 360; step++)
            {
                var angle = step * Mathf.Deg2Rad;
                var value = glare[(size / 2 + Mathf.RoundToInt(Mathf.Sin(angle) * size * 0.2f)) * size + size / 2 + Mathf.RoundToInt(Mathf.Cos(angle) * size * 0.2f)];
                least = Mathf.Min(least, value);
                most = Mathf.Max(most, value);
            }
            Assert.True(most > least + 20);
            // The halo's colors lie apart.
            Assert.NotEqual(VisorGlass.Ring(size, 0.76f), VisorGlass.Ring(size, 0.84f));
        }
    }
}