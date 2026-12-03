using Cad.Geometry.Mechanical;
using Xunit;

namespace MasterCAD.Tests
{
    public class ChangeManagementTests
    {
        private static BomSnapshotRow Row(string partNumber, string spec, int quantity, double length = 0, string material = "Thép SS400") =>
            new() { PartNumber = partNumber, Spec = spec, Material = material, Qty = quantity, CutLengthMm = length, Procurement = BomBuilder.Fabricated };

        [Fact]
        public void CompareFindsAllChangeKinds()
        {
            var oldRows = new List<BomSnapshotRow>
            {
                Row("KH-001", "SHS 40x40x2", 4, 760), Row("KH-002", "SHS 40x40x2", 2, 1919),
                Row("", "Chân tăng chỉnh M12", 4), Row("TON-001", "Tôn t2 phôi 300x200", 1), Row("CT-009", "Trục Ø30", 1)
            };
            var newRows = new List<BomSnapshotRow>
            {
                Row("KH-001", "SHS 40x40x2", 6, 760),                     // đổi SL
                Row("KH-002", "SHS 50x50x3", 2, 1919),                    // đổi quy cách cùng mã
                Row("", "Chân tăng chỉnh M12", 4),                        // không đổi (ghép theo nội dung)
                Row("TON-001", "Tôn t2 phôi 300x200", 1),                 // không đổi
                Row("CT-010", "Bạc đồng Ø30", 2)                          // thêm
            };
            var differences = BomComparer.Compare(oldRows, newRows);
            Assert.Equal(4, differences.Count);
            Assert.Contains(differences, d => d.Kind == BomChangeKind.QuantityChanged && d.QuantityDelta == 2);
            Assert.Contains(differences, d => d.Kind == BomChangeKind.Modified && d.New!.Spec == "SHS 50x50x3");
            Assert.Contains(differences, d => d.Kind == BomChangeKind.Added && d.New!.PartNumber == "CT-010");
            Assert.Contains(differences, d => d.Kind == BomChangeKind.Removed && d.Old!.PartNumber == "CT-009");
        }

        [Fact]
        public void RemnantInventoryRoundTripAndApply()
        {
            const string csv = "Quy cách;Vật liệu;Chiều dài (mm);Số lượng;Vị trí\nSHS 40x40x2;Thép SS400;2500;2;Kệ A\nSHS 40 x 40 x 2;Thép SS400;1200,5;1;\nALU-4040;Nhôm 6063-T5;900;3;";
            var items = RemnantInventory.Parse(csv);
            Assert.Equal(3, items.Count);
            Assert.Equal(1200.5, items[1].LengthMm);
            var bars = RemnantInventory.ToStockBars(items, "SHS 40X40X2", "Thép SS400");
            Assert.Equal(2, bars.Count);
            Assert.All(bars, bar => Assert.True(bar.IsRemnant));

            var stock = new List<StockBar> { new() { LengthMm = 6000 } };
            stock.AddRange(bars);
            var plan = CutStockOptimizer.Optimize(new[] { new CutPiece { Label = "A", LengthMm = 2400, Qty = 1 } }, stock, new CutOptions { KerfMm = 3, TrimStartMm = 10, MinUsefulRemnantMm = 300 });
            Assert.Equal(1, plan.RemnantsUsed);
            var updated = RemnantInventory.ApplyPlan(items, "SHS 40x40x2", "Thép SS400", plan);
            Assert.Equal(1, updated.Where(item => item.LengthMm == 2500).Sum(item => item.Quantity));   // dùng 1 thanh 2500
            Assert.Equal(3, RemnantInventory.Parse(RemnantInventory.Format(updated)).Count);
        }
    }
}
