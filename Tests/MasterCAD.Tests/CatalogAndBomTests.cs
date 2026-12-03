using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;
using Xunit;

namespace MasterCAD.Tests
{
    public class CatalogAndBomTests
    {
        [Fact]
        public void HollowSectionMassMatchesEn10219()
        {
            Assert.InRange(MechanicalStandardsCatalog.ParseHollowSection("Thép hộp SHS 40x40x2.5")!.MassKgPerM(), 2.74, 2.90);
            Assert.InRange(MechanicalStandardsCatalog.ParseHollowSection("RHS 100x50x4")!.MassKgPerM(), 8.44, 8.74);
        }

        [Fact]
        public void MaterialsAndThreads()
        {
            Assert.Equal(7980, MechanicalStandardsCatalog.ResolveDensity("Inox 316"));
            Assert.Equal(2700, MechanicalStandardsCatalog.ResolveDensity("Nhôm 6063-T5"));
            var thread = MechanicalStandardsCatalog.ParseThread("Bu lông M10x40")!;
            Assert.Equal(10, thread.Size);
            Assert.Equal(35, MechanicalStandardsCatalog.CalculateBoltLength(thread, 20).StandardLengthMm);
            Assert.Equal(8, MechanicalStandardsCatalog.MatchThreadFromHole(9.0, out bool tappedClearance)!.Size);
            Assert.False(tappedClearance);
            Assert.Equal(8, MechanicalStandardsCatalog.MatchThreadFromHole(6.8, out bool tapped, preferTapped: true)!.Size);
            Assert.True(tapped);
        }

        [Fact]
        public void MachineElementLookups()
        {
            Assert.Equal(8, MechanicalStandardsCatalog.FindKeyForShaft(25)!.B);
            Assert.Equal(23.9, MechanicalStandardsCatalog.FindShaftCirclip(25)!.GrooveD);
            Assert.Equal("6205", MechanicalStandardsCatalog.FindBearingForShaft(25)!.Code);
            Assert.Equal(60.3, MechanicalStandardsCatalog.ParsePipe("DN50 SCH40")!.OuterD);
            Assert.Equal(8, MechanicalStandardsCatalog.FindAluProfile("Nhôm 4040")!.SlotWidth);
        }

        [Fact]
        public void RolesAndModules()
        {
            Assert.Equal(PartRole.Fastener, PartRole.FromCategory("Fastener"));
            Assert.Equal(MechModule.Motion, MechModule.FromCategory("Shaft"));
            Assert.False(PartRole.IsBomItem(PartRole.FromCategory("Hole")));
        }

        [Fact]
        public void BomGroupsAndFindsItemNumber()
        {
            var parts = new List<MechanicalPartMeta>
            {
                new() { PartId = "1", Category = "FrameMember", Spec = "SHS 40x40x2", Material = "Thép SS400", CutLengthMm = 760, Role = PartRole.Member },
                new() { PartId = "2", Category = "FrameMember", Spec = "SHS 40x40x2", Material = "Thép SS400", CutLengthMm = 760, Role = PartRole.Member },
                new() { PartId = "3", Category = "PurchasedPart", Spec = "Động cơ giảm tốc", Material = "Thép", Role = PartRole.Purchased, Vendor = "SEW", VendorPartNumber = "R37", UnitMassKg = 12 },
                new() { PartId = "4", Category = "Hole", Spec = "Lỗ Ø9", Role = PartRole.Feature },
            };
            var bom = BomBuilder.Build(parts);
            Assert.Equal(2, bom.Rows.Count);
            Assert.Equal(1, bom.SkippedFeatures);
            var frameRow = bom.Rows.Single(row => row.Spec.StartsWith("SHS"));
            Assert.Equal(2, frameRow.Qty);
            Assert.True(frameRow.MassEstimated);
            Assert.Equal("SEW", bom.Rows.Single(row => row.Procurement == BomBuilder.Purchased).Vendor);
            Assert.Equal(frameRow.ItemNo, BomBuilder.FindItemNumber(bom, parts[0]));
            Assert.Equal(0, BomBuilder.FindItemNumber(bom, parts[3]));
        }
    }
}
