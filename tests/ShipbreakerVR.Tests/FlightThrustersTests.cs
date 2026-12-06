using UnityEngine;
using Xunit;

namespace ShipbreakerVR.Tests
{
    public class FlightThrustersTests
    {
        [Fact]
        public void TheBrakeIsAsStrongAsThrustingAgainstTheWay()
        {
            // Going forward: braked with the thrust backwards. Going back and up at once: both axes' shares.
            Assert.Equal(3f, FlightThrusters.Against(Vector3.back, 2f, 2f, 2f, 2f, 5f, 3f), 4);
            Assert.Equal(5f, FlightThrusters.Against(Vector3.forward, 2f, 2f, 2f, 2f, 5f, 3f), 4);
            var slant = new Vector3(0f, 0.6f, 0.8f);
            Assert.Equal(Mathf.Sqrt(1.2f * 1.2f + 4f * 4f), FlightThrusters.Against(slant, 2f, 2f, 2f, 2f, 5f, 3f), 4);
        }

        [Fact]
        public void BrakingTakesTheFuelThrustingThatWayTakes()
        {
            Assert.Equal(1.5f, FlightThrusters.Drain(Vector3.back, 1f, 1f, 1f, 1f, 2f, 1.5f), 4);
            Assert.Equal(0.6f * 1f + 0.8f * 2f, FlightThrusters.Drain(new Vector3(0f, 0.6f, 0.8f), 1f, 1f, 1f, 1f, 2f, 1.5f), 4);
        }

        [Fact]
        public void StrongerThrustersTurnTheBodyFaster()
        {
            Assert.Equal(0f, FlightThrusters.TurnRate(0f));
            Assert.True(FlightThrusters.TurnRate(4f) > FlightThrusters.TurnRate(1f));
            // 2 m/s² sideways: about 80 degrees a second, a little under the 90 it turns with otherwise.
            Assert.InRange(FlightThrusters.TurnRate(2f), 70f, 90f);
        }
    }
}