using Xunit;

namespace ShipbreakerVR.Tests
{
    public class ComfortTests
    {
        [Theory]
        [InlineData(0f, 0f, 1f, 0f)]
        [InlineData(0f, 1f, 0f, 90f)]
        [InlineData(0f, -1f, 0f, -90f)]
        public void GazeIsMeasuredFromTheHorizon(float x, float y, float z, float pitch)
        {
            Assert.Equal(pitch, FlightGaze.Pitch(new UnityEngine.Vector3(x, y, z)), 2);
        }

        [Fact]
        public void AnObjFileTurnsIntoUnityAxes()
        {
            var model = ObjModel.Parse(new[] { "v 1 0 0", "v 0 1 0", "v 0 0 1", "vt 0.5 0.25", "vn 1 0 0", "f 1/1/1 2/1/1 3/1/1" });
            Assert.Equal(-1f, model.Vertices[0].x, 3);
            Assert.Equal(0.25f, model.Uvs[0].y, 3);
            Assert.Equal(new[] { 0, 1, 2 }, model.Triangles);
            Assert.Equal(1f, model.Vertices[1].z, 3);
        }

        [Fact]
        public void BrakesByTheStep()
        {
            Assert.Equal(1.5f, SimpleThrust.Slowed(2f, 1f, 0.5f), 3);
        }

        [Fact]
        public void BrakingStopsAtZero()
        {
            Assert.Equal(0f, SimpleThrust.Slowed(0.1f, 3f, 0.5f), 3);
        }
    }
}
