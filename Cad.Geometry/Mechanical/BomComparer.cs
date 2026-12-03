using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Cad.Geometry.Mechanical
{
    /// <summary>Dòng BOM rút gọn lưu trong ảnh chụp (snapshot) để so sánh giữa các phiên bản.</summary>
    public sealed class BomSnapshotRow
    {
        public string PartNumber { get; set; } = string.Empty;
        public string Procurement { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Spec { get; set; } = string.Empty;
        public string Material { get; set; } = string.Empty;
        public double CutLengthMm { get; set; }
        public int Qty { get; set; }
        public double UnitMassKg { get; set; }
        public string VendorPartNumber { get; set; } = string.Empty;

        public static BomSnapshotRow FromRow(BomRow row) => new()
        {
            PartNumber = row.PartNumber, Procurement = row.Procurement, Category = row.Category, Spec = row.Spec, Material = row.Material,
            CutLengthMm = row.CutLengthMm, Qty = row.Qty, UnitMassKg = row.UnitMassKg, VendorPartNumber = row.VendorPartNumber
        };

        public string Describe() =>
            $"{(string.IsNullOrEmpty(PartNumber) ? "" : PartNumber + " ")}{Spec} ({Material})" +
            (CutLengthMm > 0 ? $" L={CutLengthMm.ToString("0.#", CultureInfo.InvariantCulture)}" : string.Empty);
    }

    public sealed class BomSnapshot
    {
        public string Label { get; set; } = string.Empty;
        public string Date { get; set; } = string.Empty;
        public List<BomSnapshotRow> Rows { get; set; } = new();
    }

    public enum BomChangeKind { Added, Removed, QuantityChanged, Modified }

    public sealed class BomDifference
    {
        public BomChangeKind Kind { get; init; }
        public BomSnapshotRow? Old { get; init; }
        public BomSnapshotRow? New { get; init; }
        public int QuantityDelta => (New?.Qty ?? 0) - (Old?.Qty ?? 0);
        public string KindLabel => Kind switch
        {
            BomChangeKind.Added => "THÊM",
            BomChangeKind.Removed => "BỎ",
            BomChangeKind.QuantityChanged => "ĐỔI SL",
            _ => "ĐỔI QUY CÁCH"
        };
        public string Description => Kind switch
        {
            BomChangeKind.Added => $"{New!.Describe()} × {New.Qty}",
            BomChangeKind.Removed => $"{Old!.Describe()} × {Old.Qty}",
            BomChangeKind.QuantityChanged => $"{New!.Describe()}: {Old!.Qty} → {New.Qty} ({QuantityDelta:+0;-0})",
            _ => $"{Old!.Describe()} → {New!.Describe()} (SL {Old.Qty} → {New.Qty})"
        };
    }

    /// <summary>
    /// So sánh hai BOM (phiên bản cũ → mới) cho bộ phận mua hàng/kế hoạch:
    /// ghép theo mã chi tiết trước (đổi quy cách cùng mã = ĐỔI QUY CÁCH), phần còn lại ghép theo quy cách + vật liệu + chiều dài.
    /// </summary>
    public static class BomComparer
    {
        public static List<BomDifference> Compare(IReadOnlyList<BomSnapshotRow> oldRows, IReadOnlyList<BomSnapshotRow> newRows)
        {
            var differences = new List<BomDifference>();
            var remainingOld = oldRows.ToList();
            var remainingNew = newRows.ToList();

            // 1) Cùng mã chi tiết
            foreach (var newRow in newRows.Where(row => !string.IsNullOrWhiteSpace(row.PartNumber)))
            {
                var oldRow = remainingOld.FirstOrDefault(candidate => string.Equals(candidate.PartNumber, newRow.PartNumber, StringComparison.OrdinalIgnoreCase));
                if (oldRow == null) continue;
                remainingOld.Remove(oldRow);
                remainingNew.Remove(newRow);
                if (!SameContent(oldRow, newRow))
                    differences.Add(new BomDifference { Kind = BomChangeKind.Modified, Old = oldRow, New = newRow });
                else if (oldRow.Qty != newRow.Qty)
                    differences.Add(new BomDifference { Kind = BomChangeKind.QuantityChanged, Old = oldRow, New = newRow });
            }

            // 2) Cùng nội dung (chưa đánh mã, hoặc đánh mã khác)
            foreach (var newRow in remainingNew.ToList())
            {
                var oldRow = remainingOld.FirstOrDefault(candidate => SameContent(candidate, newRow));
                if (oldRow == null) continue;
                remainingOld.Remove(oldRow);
                remainingNew.Remove(newRow);
                if (oldRow.Qty != newRow.Qty)
                    differences.Add(new BomDifference { Kind = BomChangeKind.QuantityChanged, Old = oldRow, New = newRow });
            }

            differences.AddRange(remainingNew.Select(row => new BomDifference { Kind = BomChangeKind.Added, New = row }));
            differences.AddRange(remainingOld.Select(row => new BomDifference { Kind = BomChangeKind.Removed, Old = row }));
            return differences.OrderBy(difference => difference.Kind).ThenBy(difference => (difference.New ?? difference.Old)!.Spec).ToList();
        }

        private static bool SameContent(BomSnapshotRow first, BomSnapshotRow second) =>
            string.Equals(first.Spec, second.Spec, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(first.Material, second.Material, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(first.VendorPartNumber ?? string.Empty, second.VendorPartNumber ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
            Math.Abs(first.CutLengthMm - second.CutLengthMm) < 0.05;
    }
}
