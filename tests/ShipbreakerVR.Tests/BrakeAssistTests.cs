using ShipbreakerVR;
using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    public class BrakeAssistTests
    {
        [Fact]
        public void AfterTheHandsLetGoItDriftsAMomentFirst()
        {
            Assert.True(BrakeAssist.Drifts(10f, 5f, 11f));
            Assert.False(BrakeAssist.Drifts(10f, 5f, 10f + BrakeAssist.HandsFree + 0.01f));
        }

        [Fact]
        public void ThrustAfterLettingGoEndsTheDrift()
        {
            Assert.False(BrakeAssist.Drifts(10f, 10.5f, 11f));
        }

        [Fact]
        public void NeverLetGoMeansNoDrift()
        {
            Assert.False(BrakeAssist.Drifts(-100f, -100f, 3f));
        }

        [Fact]
        public void ReelingIsHeldToItsMost()
        {
            var capped = BrakeAssist.Capped(new Vector3(0f, 0f, 20f), BrakeAssist.ReelMost);
            Assert.Equal(BrakeAssist.ReelMost, capped.z, 3);
            var slow = BrakeAssist.Capped(new Vector3(3f, 4f, 0f), BrakeAssist.ReelMost);
            Assert.Equal(3f, slow.x, 3);
            Assert.Equal(4f, slow.y, 3);
        }
    }
}
