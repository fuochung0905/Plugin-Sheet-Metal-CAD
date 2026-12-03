using Cad.Contracts.Mechanical;
using Cad.Geometry.Mechanical;
using Cad.Geometry.SheetMetal;
using MechanicalToolkit.Core;
using Xunit;

namespace MasterCAD.Tests
{
    public class ProductionPlanningTests
    {
        [Fact]
        public void CutOptimizerPlacesAllPiecesWithinStock()
        {
            var pieces = new[] { new CutPiece { Label = "A", LengthMm = 1919, Qty = 4 }, new CutPiece { Label = "B", LengthMm = 719, Qty = 6 }, new CutPiece { Label = "C", LengthMm = 770, Qty = 4 } };
            var plan = CutStockOptimizer.Optimize(pieces, new[] { new StockBar { LengthMm = 6000 } }, new CutOptions { KerfMm = 3, TrimStartMm = 10 });
            Assert.Empty(plan.Unplaced);
            Assert.Equal(14, plan.Bars.Sum(bar => bar.Pieces.Count));
            Assert.All(plan.Bars, bar => Assert.True(bar.UsedMm <= bar.StockLengthMm + 1e-6));
            double totalNeeded = 4 * 1919 + 6 * 719 + 4 * 770;
            Assert.True(plan.NewBarsUsed <= Math.Ceiling(totalNeeded / 5900.0) + 1);
        }

        [Fact]
        public void UnfoldNinetyDegreeBracket()
        {
            var output = MultiBendUnfoldCalculator.Unfold(new UnfoldInput
            {
                Vertices = new[] { new ProfileVertex(0, 50), new ProfileVertex(0, 0), new ProfileVertex(50, 0) },
                Thickness = 2, InnerRadius = 2, KFactor = 0.5, Reference = DimensionReference.Outside
            });
            Assert.Equal(1, output.BendCount);
            Assert.Equal(46 + 46 + Math.PI / 2 * 3, output.FlatLength, 2);
        }

        [Fact]
        public void PipeRouteSubtractsElbowCenterToEnd()
        {
            var pipe = MechanicalStandardsCatalog.FindPipe(50)!;
            var plan = PipeRoutePlanner.Plan(new List<RoutePoint> { new(0, 0, 0), new(1000, 0, 0), new(1000, 1000, 0), new(1000, 1000, 800) }, pipe, 2);
            Assert.Equal(2, plan.Elbows.Count);
            Assert.Equal(1000 - 76.2 - 2, plan.Segments[0].CutLengthMillimeters, 1);
            Assert.Equal(1000 - 2 * 76.2 - 4, plan.Segments[1].CutLengthMillimeters, 1);

            // Quay (điểm tiếp đầu − tâm uốn) quanh trục uốn +90° phải tới điểm tiếp cuối
            var elbow = plan.Elbows[0];
            var rotated = elbow.BendCenter + elbow.BendAxis.Cross(elbow.StartTangentPoint - elbow.BendCenter);
            Assert.True((rotated - elbow.EndTangentPoint).Length < 1e-6);

            var tooShort = PipeRoutePlanner.Plan(new List<RoutePoint> { new(0, 0, 0), new(100, 0, 0), new(100, 100, 0) }, pipe, 0);
            Assert.NotEmpty(tooShort.Warnings);
        }

        [Fact]
        public void FramePlanAddsMiddlePostsTiersAndMaterial()
        {
            var plan = FrameCutPlanCalculator.CalculatePlan(3000, 800, 900, "Thép hộp SHS 40x40x2", FrameJointStyle.ButtTrim, 0.5, true, false,
                0, 0, 0, 1000, 0, "Thép S355", null, 1, 1200);
            Assert.Equal(4, plan.Members.Count(member => member.Role == "Cột giữa"));
            Assert.All(plan.Members, member => Assert.Equal("Thép S355", member.Material));
            Assert.Equal(6, plan.Members.Count(member => member.Role == "Giằng tầng 1 dọc X"));
            Assert.All(plan.Members.Where(member => member.Role.EndsWith("dọc X")), member => Assert.Equal(945.7, member.CutLengthMm, 1));

            var simple = FrameCutPlanCalculator.CalculatePlan(2000, 800, 850, "Nhôm 4040", FrameJointStyle.ButtTrim, 0.5, true, false);
            Assert.Equal(4, simple.Members.Count(member => member.Role == "Cột đứng"));
            Assert.Equal(0, simple.Members.Count(member => member.Role == "Cột giữa"));
            Assert.Equal(770, simple.Members.First().CutLengthMm);
        }

        [Fact]
        public void QuotePricesRowsAndTotals()
        {
            var bom = new BomResult();
            bom.Rows.Add(new BomRow { ItemNo = 1, Procurement = BomBuilder.Fabricated, Spec = "ALU-4040", Material = "Nhôm 6063-T5", CutLengthMm = 1000, Qty = 4, UnitMassKg = 1.5 });
            bom.Rows.Add(new BomRow { ItemNo = 2, Procurement = BomBuilder.Fabricated, Spec = "SHS 40x40x2", Material = "Thép SS400", CutLengthMm = 500, Qty = 2, UnitMassKg = 1.2 });
            bom.Rows.Add(new BomRow { ItemNo = 3, Procurement = BomBuilder.Purchased, Spec = "Động cơ", Material = "Thép", Qty = 1, UnitMassKg = 10, UnitPrice = 3_000_000 });
            bom.Rows.Add(new BomRow { ItemNo = 4, Procurement = BomBuilder.Purchased, Spec = "Cảm biến lạ", Material = "Nhựa", Qty = 2 });
            var prices = new PriceList { AssemblyLaborPercent = 0, OverheadPercent = 0, ProfitPercent = 0, VatPercent = 10 };

            var quote = QuoteBuilder.Build(bom, prices);
            Assert.Equal(120000, quote.Lines[0].UnitPrice);                  // giá/m
            Assert.Equal(Math.Round(22000 * 1.2), quote.Lines[1].UnitPrice);  // giá/kg
            Assert.Equal("Metadata", quote.Lines[2].PriceSource);
            Assert.Single(quote.MissingPrices);
            Assert.Equal(6, quote.CutCount);
            Assert.Equal(Math.Round(2.4 * prices.SurfaceTreatmentPricePerKg), quote.SurfaceTreatmentCost);
            Assert.Equal(quote.PriceBeforeVat * 1.1, quote.TotalPrice, 0);
        }
    }
}
