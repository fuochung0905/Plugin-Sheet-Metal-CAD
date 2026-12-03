using Cad.Contracts.Common;
using Cad.Geometry.Drafting;
using Cad.Geometry.Mechanical;
using Xunit;

namespace MasterCAD.Tests
{
    public class ShopDrawingTests
    {
        private static MechanicalPartMeta Member(string partId, double length, string partNumber = "") =>
            new() { PartId = partId, Category = "FrameMember", Spec = "SHS 40x40x2", Material = "Thép SS400", CutLengthMm = length, Role = PartRole.Member, PartNumber = partNumber };

        [Fact]
        public void SameBomRowSharesOneNumberAndNewRowsContinueSequence()
        {
            var parts = new List<MechanicalPartMeta>
            {
                Member("1", 760, "DA01-KH-004"), Member("2", 760), Member("3", 1919),
                new() { PartId = "4", Category = "SheetPart", Spec = "Tôn t2 phôi 300x200", Material = "Thép SS400", Role = PartRole.Fabricated },
                new() { PartId = "5", Category = "Fastener", Spec = "DIN 933 M8x30", Material = "8.8", Role = PartRole.Fastener },
            };
            var result = PartNumberingPlanner.Assign(parts, new PartNumberingOptions { ProjectCode = "DA01" });

            Assert.Equal("DA01-KH-004", result.NumberByPartId["2"]);           // cùng dòng BOM với chi tiết đã có mã
            Assert.False(result.NumberByPartId.ContainsKey("1"));               // đã đúng mã, không cần ghi
            Assert.Equal("DA01-KH-005", result.NumberByPartId["3"]);           // nối tiếp số lớn nhất của nhóm
            Assert.Equal("DA01-TON-001", result.NumberByPartId["4"]);
            Assert.False(result.NumberByPartId.ContainsKey("5"));               // bu lông tiêu chuẩn không đánh mã mặc định
            Assert.Equal(2, result.NewNumberCount);
        }

        [Fact]
        public void RenumberIgnoresOldNumbersAndPatternIsConfigurable()
        {
            var parts = new List<MechanicalPartMeta> { Member("1", 760, "OLD-9"), Member("2", 500) };
            var result = PartNumberingPlanner.Assign(parts, new PartNumberingOptions { ProjectCode = "M2", Pattern = "{Nhom}{STT}-{DuAn}", Renumber = true });
            Assert.Equal(new[] { "KH001-M2", "KH002-M2" }, new[] { result.NumberByPartId["1"], result.NumberByPartId["2"] }.OrderBy(value => value));
        }

        [Fact]
        public void FlatPatternPlanMergesStaggersAndGroupsHoles()
        {
            var holes = new List<DimensionHole>
            {
                new(20, 20, 9), new(280, 20, 9), new(20, 180, 9), new(280, 180, 9),   // 4 lỗ Ø9 ở 4 góc
                new(150, 100, 6.8, "M8"), new(153, 100, 6.8, "M8")
            };
            var bends = new List<DimensionLine> { new(100, 0, 100, 200), new(0, 150, 300, 150), new(0, 0, 50, 50) };
            var plan = FlatPatternDimensionPlanner.Plan(0, 0, 300, 200, holes, bends);

            Assert.Equal(new double[] { 0, 20, 100, 150, 153, 280, 300 }, plan.HorizontalOrdinates.Select(ordinate => ordinate.Value));
            Assert.Equal(new double[] { 0, 20, 100, 150, 180, 200 }, plan.VerticalOrdinates.Select(ordinate => ordinate.Value));
            Assert.Equal(OrdinateSource.Bend, plan.HorizontalOrdinates.Single(ordinate => ordinate.Value == 100).Source);
            Assert.Equal(1, plan.HorizontalOrdinates.Single(ordinate => ordinate.Value == 153).StaggerLevel);   // 150 và 153 quá sát → so le
            Assert.Single(plan.SkewedBendLines);
            Assert.Equal(2, plan.HoleGroups.Count);
            Assert.Equal("A", plan.HoleGroups[0].Tag);
            Assert.Equal("4×Ø9", plan.HoleGroups[0].Callout);
            Assert.Equal("2×Ø6.8 (M8)", plan.HoleGroups[1].Callout);
            Assert.Empty(plan.Warnings);
        }

        [Fact]
        public void HoleOutsideOutlineIsWarned()
        {
            var plan = FlatPatternDimensionPlanner.Plan(0, 0, 100, 100, new List<DimensionHole> { new(2, 50, 9) }, new List<DimensionLine>());
            Assert.Single(plan.Warnings);
        }

        [Theory]
        [InlineData(null, "A")]
        [InlineData("A", "B")]
        [InlineData("H", "J")]
        [InlineData("N", "P")]
        [InlineData("Z", "AA")]
        [InlineData("AZ", "BA")]
        [InlineData("3", "4")]
        public void RevisionCodesSkipIAndO(string? last, string expected)
        {
            Assert.Equal(expected, RevisionCodes.Next(last));
        }
    }
}
