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
        public void OfTheWristsTurnOnlyWhatGoesAboutTheHandsLineCounts()
        {
            // Hands side by side along x: tipping the wrists about x counts, twisting about y does not.
            var about = ClimbSwing.About(new Vector3(0.5f, 0.3f, 0f), new Vector3(0.4f, 0f, 0f));
            Assert.Equal(0.5f, about.x, 4);
            Assert.Equal(0f, about.y, 4);
            Assert.Equal(Vector3.zero, ClimbSwing.About(new Vector3(0.5f, 0.3f, 0f), Vector3.zero));
        }

        [Fact]
        public void AHoldStraightAheadLiesNotBesideTheWayOneHeldOutDoes()
        {
            var way = new Vector3(0f, 0f, 3f);
            Assert.Equal(0f, ClimbSwing.Beside(new Vector3(0f, 0f, -0.6f), way), 4);
            Assert.Equal(0.6f, ClimbSwing.Beside(new Vector3(-0.6f, 0f, 0f), way), 4);
        }

        [Fact]
        public void FacingTurnsTheShortWayRoundToTheHold()
        {
            // The hold to the right of where one looks: a quarter turn about up.
            var turn = ClimbSwing.Facing(Vector3.forward, Vector3.right, Vector3.up);
            Assert.Equal(Mathf.PI / 2f, turn.magnitude, 3);
            Assert.True(turn.y > 0f);
            // Looking at it already: none. Straight behind: half a turn about up.
            Assert.Equal(0f, ClimbSwing.Facing(Vector3.forward, Vector3.forward * 2f, Vector3.up).magnitude, 4);
            Assert.Equal(Mathf.PI, ClimbSwing.Facing(Vector3.forward, Vector3.back, Vector3.up).magnitude, 3);
        }

        [Fact]
        public void ASwingBeginsOnlyComingAtSpeed()
        {
            Assert.True(ClimbSwing.Begins(1.9f, 1.2f, 5f, 1.2f, false));
            // Standing at the hull, or the arms' own speed after the other hand let go: none.
            Assert.False(ClimbSwing.Begins(0.3f, 1.2f, 5f, 1.2f, false));
            Assert.False(ClimbSwing.Begins(1.9f, 1.2f, 5f, 1.2f, true));
            // Hand over hand, pushing off again and again: half a second off the wall is no free flight.
            Assert.False(ClimbSwing.Begins(1.9f, 1.2f, 0.5f, 1.2f, false));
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