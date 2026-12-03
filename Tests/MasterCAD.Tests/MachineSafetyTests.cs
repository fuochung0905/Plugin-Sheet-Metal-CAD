using Cad.Geometry.Mechanical;
using Xunit;

namespace MasterCAD.Tests
{
    public class MachineSafetyTests
    {
        [Theory]
        [InlineData(4, GuardOpeningShape.Square, 2)]
        [InlineData(10, GuardOpeningShape.Square, 25)]
        [InlineData(10, GuardOpeningShape.Slot, 80)]
        [InlineData(20, GuardOpeningShape.Round, 120)]
        [InlineData(25, GuardOpeningShape.Slot, 850)]
        [InlineData(35, GuardOpeningShape.Square, 200)]
        [InlineData(100, GuardOpeningShape.Round, 850)]
        public void Iso13857Table4(double opening, GuardOpeningShape shape, double required)
        {
            Assert.Equal(required, MachineSafetyCalculator.CheckOpening(opening, shape).RequiredDistanceMillimeters);
        }

        [Fact]
        public void VerdictsAndSpecialCases()
        {
            Assert.Equal(true, MachineSafetyCalculator.CheckOpening(20, GuardOpeningShape.Square, 150).Passed);
            Assert.Equal(false, MachineSafetyCalculator.CheckOpening(20, GuardOpeningShape.Square, 100).Passed);
            Assert.Null(MachineSafetyCalculator.CheckOpening(20, GuardOpeningShape.Square).Passed);
            Assert.Equal(200, MachineSafetyCalculator.CheckOpening(25, GuardOpeningShape.Slot, 210, slotLengthMillimeters: 60).RequiredDistanceMillimeters);
            var tooLarge = MachineSafetyCalculator.CheckOpening(150, GuardOpeningShape.Square, 900);
            Assert.Equal(false, tooLarge.Passed);
            Assert.Null(tooLarge.RequiredDistanceMillimeters);
            Assert.Equal(30, MachineSafetyCalculator.MaximumOpeningForDistance(150, GuardOpeningShape.Square));
            Assert.Equal(0, MachineSafetyCalculator.MaximumOpeningForDistance(1, GuardOpeningShape.Square));
        }

        [Fact]
        public void SweepSteps()
        {
            var linear = MachineSafetyCalculator.LinearSweepSteps(new RoutePoint(100, 0, 0), 4);
            Assert.Equal(4, linear.Count);
            Assert.Equal(100, AssemblyTransforms.Apply(linear[3], new RoutePoint(0, 0, 0)).X, 6);
            var rotary = MachineSafetyCalculator.RotarySweepSteps(new RoutePoint(0, 0, 0), new RoutePoint(0, 0, 1), 90, 10);
            Assert.Equal(9, rotary.Count);
            var end = AssemblyTransforms.Apply(rotary[8], new RoutePoint(100, 0, 0));
            Assert.Equal(0, end.X, 6);
            Assert.Equal(100, end.Y, 6);
        }
    }
}
