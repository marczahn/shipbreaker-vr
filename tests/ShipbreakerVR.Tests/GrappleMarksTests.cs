using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    public class GrappleMarksTests
    {
        [Fact]
        public void TheMarksPulseInTwoPictures()
        {
            var step = 1f / VrGrappleMarks.Pictures;
            Assert.False(VrGrappleMarks.PulledIn(0.1f * step));
            Assert.True(VrGrappleMarks.PulledIn(1.1f * step));
            Assert.False(VrGrappleMarks.PulledIn(2.1f * step));
            Assert.True(VrGrappleMarks.PulledIn(3.1f * step));
            Assert.True(VrGrappleMarks.In < VrGrappleMarks.Out);
            // Pulled in, a triangle still keeps off the dot (radius 1) and off its neighbors.
            Assert.True(VrGrappleMarks.In - VrGrappleMarks.Size / 2f > 1f);
        }

        [Fact]
        public void FourMarksOnTheGrapplesDiagonals()
        {
            var places = VrGrappleMarks.Places(Vector3.right, Vector3.up, 2f);
            Assert.Equal(4, places.Length);
            foreach (var place in places)
            {
                Assert.Equal(2f, place.magnitude, 4);
                // At 45 degrees to the grapple's right and up.
                Assert.Equal(Mathf.Abs(place.x), Mathf.Abs(place.y), 4);
                Assert.Equal(0f, place.z, 4);
            }
            Assert.Equal(Vector3.zero, places[0] + places[2]);
            Assert.Equal(Vector3.zero, places[1] + places[3]);
        }
    }
}
