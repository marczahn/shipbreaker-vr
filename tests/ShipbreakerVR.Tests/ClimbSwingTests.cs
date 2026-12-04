using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    public class ClimbSwingTests
    {
        [Fact]
        public void TheWayAcrossTheArmGoesRoundTheHold()
        {
            // One metre from the hold, going 2 m/s across: 2 rad/s, and that turn carries the body the way it goes.
            var arm = new Vector3(0f, -1f, 0f);
            var way = new Vector3(2f, 0f, 0f);
            var spin = ClimbSwing.Spin(arm, way, 0.2f);
            Assert.Equal(2f, spin.magnitude, 3);
            var carried = Vector3.Cross(spin, arm);
            Assert.Equal(way.x, carried.x, 3);
            Assert.Equal(way.y, carried.y, 3);
            Assert.Equal(way.z, carried.z, 3);
        }

        [Fact]
        public void ASwingBeginsOnlyComingAtSpeed()
        {
            Assert.True(ClimbSwing.Begins(1.5f, 0.8f, false));
            // Standing at the hull, or the arms' own speed after the other hand let go: none.
            Assert.False(ClimbSwing.Begins(0.3f, 0.8f, false));
            Assert.False(ClimbSwing.Begins(1.5f, 0.8f, true));
        }

        [Fact]
        public void TheWayAlongTheArmTurnsNothing()
        {
            Assert.Equal(0f, ClimbSwing.Spin(new Vector3(0f, -1f, 0f), new Vector3(0f, -3f, 0f), 0.2f).magnitude, 4);
            // Too near the hold to tell an arm.
            Assert.Equal(Vector3.zero, ClimbSwing.Spin(new Vector3(0f, -0.1f, 0f), new Vector3(2f, 0f, 0f), 0.2f));
        }
    }
}