using Cad.Geometry.Drafting;
using Cad.Geometry.SheetMetal;
using Xunit;

namespace MasterCAD.Tests
{
    public class SheetMetalPracticeTests
    {
        private const double Bulge90 = 0.41421356237;   // tan(22.5°)

        [Fact]
        public void SharpCornerSectionGivesCenterlineAndSameFlatLength()
        {
            // Mặt cắt L 50×50, t = 2, góc nhọn; đoạn đưa vào lộn xộn và đảo chiều
            var segments = new List<LoopSegment>
            {
                new(50, 2, 2, 2), new(0, 0, 50, 0), new(2, 50, 0, 50), new(50, 0, 50, 2), new LoopSegment(2, 50, 2, 2).Reversed(), new(0, 50, 0, 0)
            };
            var profile = SectionProfileExtractor.ExtractCenterline(segments);
            Assert.True(profile.Success);
            Assert.Equal(2, profile.Thickness, 6);
            Assert.Equal(3, profile.Centerline.Count);
            Assert.Contains(profile.Centerline, vertex => Math.Abs(vertex.X - 1) < 1e-6 && Math.Abs(vertex.Y - 1) < 1e-6);

            var unfold = MultiBendUnfoldCalculator.Unfold(new UnfoldInput { Vertices = profile.Centerline, Thickness = 2, InnerRadius = 2, KFactor = 0.5, Reference = DimensionReference.Centerline });
            Assert.Equal(46 + 46 + Math.PI / 2 * 3, unfold.FlatLength, 2);
        }

        [Fact]
        public void RoundedSectionUsesArcRadius()
        {
            var segments = new List<LoopSegment>
            {
                new(0, 50, 0, 4), new(0, 4, 4, 0, Bulge90), new(4, 0, 50, 0), new(50, 0, 50, 2),
                new(50, 2, 4, 2), new(4, 2, 2, 4, -Bulge90), new(2, 4, 2, 50), new(2, 50, 0, 50)
            };
            var profile = SectionProfileExtractor.ExtractCenterline(segments);
            Assert.True(profile.Success, string.Join("; ", profile.Warnings));
            var arcVertex = profile.Centerline.Single(vertex => Math.Abs(vertex.Bulge) > 1e-6);
            Assert.Equal(1, Math.Min(arcVertex.X, arcVertex.Y), 6);              // cung tâm (4,4) bán kính 3
            var unfold = MultiBendUnfoldCalculator.Unfold(new UnfoldInput { Vertices = profile.Centerline, Thickness = 2, InnerRadius = 9, KFactor = 0.5, Reference = DimensionReference.Centerline });
            Assert.Equal(1, unfold.BendCount);
            Assert.Equal(2, unfold.Bends[0].InnerRadius, 6);                       // R trong lấy từ cung, không từ tham số
            Assert.Equal(46 + 46 + Math.PI / 2 * 3, unfold.FlatLength, 2);
        }

        [Fact]
        public void LoopAreaIncludesArcSegments()
        {
            // Hình tròn bán kính 1 tạo bởi hai nửa cung
            var circle = new List<LoopSegment> { new(1, 0, -1, 0, 1), new(-1, 0, 1, 0, 1) };
            var loop = SectionProfileExtractor.JoinLoop(circle.Concat(new[] { new LoopSegment(1, 0, 1, 0) }).ToList(), 0.01, new List<string>());
            Assert.Null(loop);   // < 3 đoạn hợp lệ
            Assert.Equal(Math.PI, Math.Abs(SectionProfileExtractor.SignedArea(circle)), 6);
        }

        [Fact]
        public void PressBrakeForceAndRules()
        {
            Assert.Equal(16, PressBrakeChecker.RecommendedDieOpening(2.5));
            var result = PressBrakeChecker.Check(new PressBrakeCheckInput
            {
                Thickness = 2, Material = "Thép SS400", InnerRadius = 2.5, DieOpening = 16,
                BendLines = new List<DimensionLine> { new(100, 0, 100, 1000) },
                Holes = new List<DimensionHole> { new(105, 500, 6), new(150, 500, 6) },
                FlatFlanges = new List<double> { 95, 8 },
                PressCapacityTons = 100
            });
            // F = 1.42·450·4·1000/(16·1000) = 159.75 kN ≈ 16.3 tấn
            Assert.Equal(16.28, result.Bends[0].ForceTons, 1);
            Assert.Equal(11.2, result.MinimumFlange, 1);
            Assert.Equal(7.5, result.MinimumHoleDistance, 1);
            Assert.Contains(result.Warnings, warning => warning.Contains("Lỗ Ø6"));
            Assert.Contains(result.Warnings, warning => warning.Contains("Cánh #2"));
            Assert.Single(result.Warnings, warning => warning.Contains("Lỗ"));
            Assert.Equal(600, PressBrakeChecker.ResolveTensileStrength("Inox 304"));
        }

        [Fact]
        public void SheetMetalStandards_And_MinBendRadius()
        {
            var al6061 = Cad.Geometry.Mechanical.MechanicalStandardsCatalog.ResolveSheetMetalRule("Nhôm 6061");
            Assert.Equal(2.0, al6061.MinBendRadiusFactor);

            var relief = Cad.Geometry.Mechanical.MechanicalStandardsCatalog.CalculateBendRelief(2.0, 2.0);
            Assert.Equal(2.0, relief.WidthMm);
            Assert.Equal(4.5, relief.DepthMm);
            Assert.Equal(0.5, relief.CornerSeamGapMm);

            Assert.Equal(0.3, Cad.Geometry.Mechanical.MechanicalStandardsCatalog.Iso2768MediumLinearTolerance(50));
            Assert.Contains(Cad.Geometry.Mechanical.MechanicalStandardsCatalog.SmacnaGauges, g => g.Gauge == 20 && Math.Abs(g.NominalThicknessMm - 1.0) < 0.01);

            var crackRisk = PressBrakeChecker.Check(new PressBrakeCheckInput
            {
                Thickness = 2.0,
                Material = "Nhôm 6061",
                InnerRadius = 2.0, // < 2.0 * 2.0 = 4.0mm
                DieOpening = 16
            });
            Assert.Contains(crackRisk.Warnings, w => w.Contains("Rmin"));
        }
    }
}
