using Xunit;

namespace ShipbreakerVR.Tests
{
    public class GrappleSpringTests
    {
        [Fact]
        public void ALooseBeamDoesNotPullAndNeverPushes()
        {
            Assert.Equal(0f, GrappleSpring.Pull(0f, 5f));
            Assert.Equal(0f, GrappleSpring.Pull(-2f, 5f));
            // Barely stretched and coming back fast: the loss alone would push, so nothing.
            Assert.Equal(0f, GrappleSpring.Pull(0.1f, -10f));
        }

        [Fact]
        public void TheFartherTheHarderUpToItsMost()
        {
            Assert.Equal(GrappleSpring.Spring * 2f, GrappleSpring.Pull(2f, 0f), 3);
            Assert.True(GrappleSpring.Pull(2f, 3f) > GrappleSpring.Pull(2f, 0f));
            Assert.True(GrappleSpring.Pull(2f, -3f) < GrappleSpring.Pull(2f, 0f));
            Assert.Equal(GrappleSpring.Most, GrappleSpring.Pull(500f, 0f));
        }

        [Fact]
        public void FlyingAwayAtFifteenOneIsStoppedWithinEightMetres()
        {
            Assert.InRange(GrappleSpring.StopsWithin(15f), 5f, 8f);
            Assert.Equal(0f, GrappleSpring.StopsWithin(0f));
        }
    }
}