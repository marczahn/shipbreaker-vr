using ShipbreakerVR;
using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    public class LeanRollTests
    {
        // A spine bent forward by forward degrees, then leaned to the right by right degrees (Unity's math calls are not
        // available outside the engine, so by hand).
        private static Vector3 Spine(float forward, float right)
        {
            double f = forward * System.Math.PI / 180.0, r = right * System.Math.PI / 180.0;
            return new Vector3((float)System.Math.Sin(r), (float)(System.Math.Cos(r) * System.Math.Cos(f)), (float)(System.Math.Cos(r) * System.Math.Sin(f)));
        }

        [Fact]
        public void StandingStraightIsNoLean()
        {
            Assert.Equal(0f, LeanRoll.Side(Vector3.up, Vector3.right), 3);
        }

        [Fact]
        public void LeaningRightCountsPositive()
        {
            var spine = Spine(0f, 20f);
            Assert.Equal(20f, LeanRoll.Side(spine, Vector3.right), 2);
        }

        [Fact]
        public void BendingForwardIsNoSidewaysLean()
        {
            var spine = Spine(60f, 0f);
            Assert.Equal(0f, LeanRoll.Side(spine, Vector3.right), 2);
        }

        [Fact]
        public void BentForwardTheSidewaysPartIsNotMagnified()
        {
            // Bent 60 degrees forward with 10 degrees to the side: 10 degrees, not more.
            Assert.Equal(10f, LeanRoll.Side(Spine(60f, 10f), Vector3.right), 2);
        }

        [Fact]
        public void AgainstForwardItIsTheBendAndSidewaysCountsNothing()
        {
            Assert.Equal(30f, LeanRoll.Side(Spine(30f, 0f), Vector3.forward), 2);
            Assert.Equal(-15f, LeanRoll.Side(Spine(-15f, 0f), Vector3.forward), 2);
            Assert.Equal(0f, LeanRoll.Side(Spine(0f, 20f), Vector3.forward), 2);
        }

        [Fact]
        public void WithinTheDeadZoneNothingRolls()
        {
            Assert.Equal(0f, LeanRoll.Rate(LeanRoll.From, 100f));
            Assert.Equal(0f, LeanRoll.Rate(-5f, 100f));
        }

        [Fact]
        public void LeaningLeftRollsLeftAndRightRollsRight()
        {
            Assert.True(LeanRoll.Rate(-15f, 100f) > 0f);
            Assert.True(LeanRoll.Rate(15f, 100f) < 0f);
        }

        [Fact]
        public void FullSpeedFromFullOn()
        {
            Assert.Equal(-100f, LeanRoll.Rate(LeanRoll.Full, 100f), 3);
            Assert.Equal(100f, LeanRoll.Rate(-40f, 100f), 3);
        }
    }
}
