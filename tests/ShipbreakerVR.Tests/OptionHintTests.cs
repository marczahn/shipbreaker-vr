using Xunit;

namespace ShipbreakerVR.Tests
{
    public class OptionHintTests
    {
        private const string Thrust = "What happens when you stop thrusting. Simple: you brake by yourself. Standard: as in the game. Realistic: no auto brake, and straightening up costs fuel.";
        private static readonly string[] Names = { "Simple", "Standard", "Realistic" };

        [Fact]
        public void OnlyTheChoiceThatIsSetIsTold()
        {
            Assert.Equal("Simple: you brake by yourself.", OptionHint.Active(Thrust, Names, 0));
            Assert.Equal("Standard: as in the game.", OptionHint.Active(Thrust, Names, 1));
            Assert.Equal("Realistic: no auto brake, and straightening up costs fuel.", OptionHint.Active(Thrust, Names, 2));
        }

        [Fact]
        public void AChoiceNamedInsideAnothersTextIsNoMark()
        {
            // "as Realistic, and" names the choice without a colon: Hachimaki's part goes on to the end.
            var climb = "Simple: you never turn. Realistic: twisting turns you. Hachimaki: as Realistic, and you swing round the hand.";
            Assert.Equal("Hachimaki: as Realistic, and you swing round the hand.", OptionHint.Active(climb, new[] { "Simple", "Realistic", "Hachimaki" }, 2));
            Assert.Equal("Realistic: twisting turns you.", OptionHint.Active(climb, new[] { "Simple", "Realistic", "Hachimaki" }, 1));
        }

        [Fact]
        public void ANameWithAnAdditionInBracketsIsFoundByItsFirstPart()
        {
            var scheme = "VTOL: hold the left trigger and move the controller. Shooter: the left stick thrusts.";
            var names = new[] { "Off", "VTOL (trigger)", "Shooter (stick)" };
            Assert.Equal("VTOL: hold the left trigger and move the controller.", OptionHint.Active(scheme, names, 1));
            Assert.Equal("Shooter: the left stick thrusts.", OptionHint.Active(scheme, names, 2));
            // Off has no part of its own: the whole hint.
            Assert.Equal(scheme, OptionHint.Active(scheme, names, 0));
        }

        [Fact]
        public void AHintWithoutPartsStaysWhole()
        {
            Assert.Equal("Where the tools sit.", OptionHint.Active("Where the tools sit.", new[] { "Right", "Left" }, 1));
            Assert.Equal(Thrust, OptionHint.Active(Thrust, Names, 5));
        }
    }
}