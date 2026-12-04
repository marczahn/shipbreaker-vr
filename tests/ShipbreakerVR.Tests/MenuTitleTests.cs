using Xunit;

namespace ShipbreakerVR.Tests
{
    public class MenuTitleTests
    {
        [Fact]
        public void APictureIsFittedIntoItsRectangle()
        {
            // Wider than the rectangle: its width counts. Narrower: its height.
            Assert.Equal((455f, 91f), MenuTitle.Fit(455f, 100f, 5f));
            Assert.Equal((300f, 100f), MenuTitle.Fit(455f, 100f, 3f));
            Assert.Equal((455f, 100f), MenuTitle.Fit(455f, 100f, 0f));
        }

        [Fact]
        public void TheTitleMovesUpOnlyAsFarAsTheLetteringNeeds()
        {
            // The lettering ends 40 below the floor: up by that and the margin.
            Assert.Equal(52f, MenuTitle.Lift(-90f, -50f, 12f));
            // Room enough: the title stays.
            Assert.Equal(0f, MenuTitle.Lift(-30f, -50f, 12f));
        }
    }
}
