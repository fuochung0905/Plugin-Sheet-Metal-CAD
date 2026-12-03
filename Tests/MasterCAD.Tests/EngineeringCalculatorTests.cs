using Cad.Geometry.Mechanical;
using Xunit;

namespace MasterCAD.Tests
{
    public class EngineeringCalculatorTests
    {
        [Theory]
        [InlineData(30, "H7/k6", 21, 0, 15, 2)]
        [InlineData(50, "H7/g6", 25, 0, -9, -25)]
        [InlineData(70, "H7/s6", 30, 0, 78, 59)]
        [InlineData(25, "H8/f7", 33, 0, -20, -41)]
        [InlineData(10, "H7/h6", 15, 0, 0, -9)]
        public void Iso286MatchesStandardTables(double diameter, string fitCode, double holeUpper, double holeLower, double shaftUpper, double shaftLower)
        {
            var fit = Iso286FitCalculator.Calculate(diameter, fitCode);
            Assert.Equal(holeUpper, fit.Hole.UpperDeviationMicrometers);
            Assert.Equal(holeLower, fit.Hole.LowerDeviationMicrometers);
            Assert.Equal(shaftUpper, fit.Shaft.UpperDeviationMicrometers);
            Assert.Equal(shaftLower, fit.Shaft.LowerDeviationMicrometers);
        }

        [Fact]
        public void Iso286FitTypesAndRecommendations()
        {
            Assert.Equal("Lắp lỏng", Iso286FitCalculator.Calculate(50, "H7/g6").FitType);
            Assert.Equal("Lắp trung gian", Iso286FitCalculator.Calculate(30, "H7/k6").FitType);
            Assert.Equal("Lắp chặt", Iso286FitCalculator.Calculate(70, "H7/s6").FitType);
            var holeG7 = Iso286FitCalculator.CalculateZone(20, "G7");
            Assert.Equal(28, holeG7.UpperDeviationMicrometers);
            Assert.Equal(7, holeG7.LowerDeviationMicrometers);
            foreach (var recommendation in Iso286FitCalculator.Recommendations)
                Iso286FitCalculator.Calculate(40, recommendation.FitCode);
            Assert.Throws<ArgumentException>(() => Iso286FitCalculator.Calculate(40, "K7/h6"));
        }

        [Fact]
        public void BeamDeflectionMatchesHandCalculation()
        {
            var section = BeamCalculator.ResolveSection("SHS 40x40x2", "Thép SS400")!;
            Assert.InRange(section.SecondMomentMm4, 73300, 73400);
            var result = BeamCalculator.Check(section, new BeamLoadCase { SpanMillimeters = 1000, DistributedLoadKg = 50 });
            Assert.InRange(result.MaximumDeflectionMillimeters, 0.42, 0.45);   // 5qL⁴/384EI
            Assert.True(result.Passed);

            var atLimit = BeamCalculator.Check(section, new BeamLoadCase { SpanMillimeters = 1000, DistributedLoadKg = result.MaximumDistributedLoadKg });
            Assert.InRange(Math.Max(atLimit.DeflectionUtilization, atLimit.StressUtilization), 0.999, 1.001);
        }

        [Fact]
        public void AluminumUsesReferenceCatalog()
        {
            var section = BeamCalculator.ResolveSection("ALU-4080", "Nhôm 6063-T5")!;
            Assert.Equal(80, section.DepthMillimeters);
            Assert.True(section.FromReferenceCatalog);
            Assert.Equal(69500, section.ElasticModulusMpa);
        }

        [Fact]
        public void SupportLoadsFollowCenterOfGravity()
        {
            var corners = new List<(double X, double Y)> { (0, 0), (1000, 0), (0, 500), (1000, 500) };
            var reactions = BeamCalculator.DistributeToSupports(corners, 400, 750, 250);
            Assert.Equal(400, reactions.Sum(reaction => reaction.LoadKg), 6);
            Assert.Equal(50, reactions[0].LoadKg, 6);
            Assert.Equal(150, reactions[1].LoadKg, 6);
            Assert.Contains(BeamCalculator.DistributeToSupports(corners, 400, 1600, 250), reaction => reaction.LoadKg < 0);
        }
    }
}
