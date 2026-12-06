using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    public class ToolGripFitTests
    {
        // A turn by that many degrees about an axis (of length 1), without the engine's own functions.
        private static Quaternion Turn(float degrees, float x, float y, float z)
        {
            var half = degrees * Mathf.Deg2Rad * 0.5f;
            var s = Mathf.Sin(half);
            return new Quaternion(x * s, y * s, z * s, Mathf.Cos(half));
        }

        private static readonly Quaternion Hand = Turn(30f, 0f, 1f, 0f);
        private static readonly Quaternion Held = Turn(40f, 1f, 0f, 0f);

        [Fact]
        public void AToolAsTheHandHoldsItFits()
        {
            Assert.True(ToolGripFit.Fits(Hand, Held, Hand * Held));
            Assert.Equal(0f, ToolGripFit.Off(Hand, Held, Hand * Held), 1);
        }

        [Fact]
        public void TurnedLessThanAQuarterItStillFits()
        {
            Assert.True(ToolGripFit.Fits(Hand, Held, Hand * Held * Turn(80f, 0f, 1f, 0f)));
            Assert.True(ToolGripFit.Fits(Hand, Held, Hand * Held * Turn(-80f, 0f, 0f, 1f)));
        }

        [Fact]
        public void AcrossTheHandInAnyDirectionItDoesNotFit()
        {
            Assert.False(ToolGripFit.Fits(Hand, Held, Hand * Held * Turn(95f, 0f, 1f, 0f)));
            Assert.False(ToolGripFit.Fits(Hand, Held, Hand * Held * Turn(95f, 1f, 0f, 0f)));
            Assert.False(ToolGripFit.Fits(Hand, Held, Hand * Held * Turn(-120f, 0f, 0f, 1f)));
            // Rolled over, pointing the same way.
            Assert.False(ToolGripFit.Fits(Hand, Held, Hand * Held * Turn(180f, 0f, 0f, 1f)));
        }

        [Fact]
        public void TheOtherHandHoldsItMirrored()
        {
            // Turned to the right in the right hand is turned to the left in the left; tipped up stays tipped up.
            var right = Turn(20f, 0f, 1f, 0f);
            var left = ToolGripFit.Mirror(right);
            Assert.Equal(0f, Quaternion.Angle(left, Turn(-20f, 0f, 1f, 0f)), 1);
            var up = Turn(-35f, 1f, 0f, 0f);
            Assert.Equal(0f, Quaternion.Angle(ToolGripFit.Mirror(up), up), 1);
        }
    }
}