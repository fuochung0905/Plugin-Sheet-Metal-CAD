using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Cad.Geometry.Mechanical
{
    /// <summary>Giá theo quy cách (khớp chuỗi con trong Spec, không phân biệt hoa thường) — bu lông, ổ bi, động cơ…</summary>
    public sealed class SpecPriceEntry
    {
        public string Match { get; set; } = string.Empty;
        public double UnitPrice { get; set; }
    }

    /// <summary>Bảng giá xưởng, lưu JSON (%AppData%\MasterCAD\price-list.json) — sửa bằng Notepad/Excel → JSON.</summary>
    public sealed class PriceList
    {
        public string Currency { get; set; } = "VNĐ";
        /// <summary>Giá vật liệu theo kg (khóa = tên vật liệu hoặc chuỗi con của nó).</summary>
        public Dictionary<string, double> MaterialPricePerKg { get; set; } = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SS400"] = 22000, ["S355"] = 25000, ["C45"] = 28000, ["304"] = 75000, ["316"] = 110000,
            ["Nhôm"] = 95000, ["A106"] = 30000, ["Đồng"] = 250000, ["POM"] = 120000
        };
        /// <summary>Giá theo mét cho thanh định hình (khóa = chuỗi con của Spec, vd "ALU-4040").</summary>
        public Dictionary<string, double> ProfilePricePerMeter { get; set; } = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ALU-2020"] = 45000, ["ALU-3030"] = 75000, ["ALU-4040"] = 120000, ["ALU-4080"] = 220000, ["ALU-4545"] = 150000
        };
        public List<SpecPriceEntry> SpecPrices { get; set; } = new()
        {
            new SpecPriceEntry { Match = "Chân tăng chỉnh", UnitPrice = 85000 },
            new SpecPriceEntry { Match = "DIN 933 M8", UnitPrice = 1500 },
            new SpecPriceEntry { Match = "DIN 933 M10", UnitPrice = 2500 },
            new SpecPriceEntry { Match = "DIN 912 M6", UnitPrice = 1200 },
        };
        /// <summary>Công cắt mỗi nhát (thanh/ống).</summary>
        public double CuttingPricePerCut { get; set; } = 5000;
        /// <summary>Công gia công/hàn theo kg chi tiết gia công bằng thép.</summary>
        public double FabricationPricePerKg { get; set; } = 8000;
        /// <summary>Sơn tĩnh điện / xử lý bề mặt theo kg thép đen (không tính nhôm, inox).</summary>
        public double SurfaceTreatmentPricePerKg { get; set; } = 6000;
        public double AssemblyLaborPercent { get; set; } = 10;
        public double OverheadPercent { get; set; } = 15;
        public double ProfitPercent { get; set; } = 20;
        public double VatPercent { get; set; } = 8;

        public static PriceList FromJson(string json) =>
            JsonSerializer.Deserialize<PriceList>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) ?? new PriceList();

        public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }

    public sealed class QuoteLine
    {
        public BomRow Bom { get; init; } = null!;
        public double UnitPrice { get; init; }
        public double Amount => Math.Round(UnitPrice * Bom.Qty, 0);
        /// <summary>Nguồn giá: "Metadata", "Bảng giá quy cách", "Giá/m", "Giá/kg", "" (thiếu).</summary>
        public string PriceSource { get; init; } = string.Empty;
    }

    public sealed class QuoteResult
    {
        public List<QuoteLine> Lines { get; } = new();
        public PriceList Prices { get; init; } = new();
        public double FabricatedMaterialCost => Lines.Where(line => line.Bom.Procurement != BomBuilder.Purchased).Sum(line => line.Amount);
        public double PurchasedPartsCost => Lines.Where(line => line.Bom.Procurement == BomBuilder.Purchased).Sum(line => line.Amount);
        public int CutCount { get; init; }
        public double CuttingCost { get; init; }
        public double FabricationCost { get; init; }
        public double SurfaceTreatmentCost { get; init; }
        public double AssemblyLaborCost => Math.Round((FabricatedMaterialCost + PurchasedPartsCost) * Prices.AssemblyLaborPercent / 100.0, 0);
        public double DirectCost => FabricatedMaterialCost + PurchasedPartsCost + CuttingCost + FabricationCost + SurfaceTreatmentCost + AssemblyLaborCost;
        public double OverheadCost => Math.Round(DirectCost * Prices.OverheadPercent / 100.0, 0);
        public double ProfitAmount => Math.Round((DirectCost + OverheadCost) * Prices.ProfitPercent / 100.0, 0);
        public double PriceBeforeVat => DirectCost + OverheadCost + ProfitAmount;
        public double VatAmount => Math.Round(PriceBeforeVat * Prices.VatPercent / 100.0, 0);
        public double TotalPrice => PriceBeforeVat + VatAmount;
        public IEnumerable<QuoteLine> MissingPrices => Lines.Where(line => line.UnitPrice <= 0);
    }

    /// <summary>Lập báo giá máy từ BOM + bảng giá (thuần .NET).</summary>
    public static class QuoteBuilder
    {
        public static QuoteResult Build(BomResult bom, PriceList prices)
        {
            var lines = new List<QuoteLine>();
            int cutCount = 0;
            double fabricatedSteelMassKg = 0, blackSteelMassKg = 0;

            foreach (var row in bom.Rows)
            {
                var (unitPrice, source) = ResolveUnitPrice(row, prices);
                lines.Add(new QuoteLine { Bom = row, UnitPrice = Math.Round(unitPrice, 0), PriceSource = source });

                if (row.Procurement == BomBuilder.Purchased) continue;
                if (row.CutLengthMm > 0) cutCount += row.Qty * (row.EndCuts.Contains("45") ? 2 : 1);
                bool isAluminum = row.Material.IndexOf("Nhôm", StringComparison.OrdinalIgnoreCase) >= 0 || row.Spec.IndexOf("ALU", StringComparison.OrdinalIgnoreCase) >= 0;
                bool isStainless = row.Material.IndexOf("Inox", StringComparison.OrdinalIgnoreCase) >= 0 || row.Material.Contains("304") || row.Material.Contains("316");
                if (!isAluminum) fabricatedSteelMassKg += row.TotalMassKg;
                if (!isAluminum && !isStainless) blackSteelMassKg += row.TotalMassKg;
            }

            var result = new QuoteResult
            {
                Prices = prices,
                CutCount = cutCount,
                CuttingCost = Math.Round(cutCount * prices.CuttingPricePerCut, 0),
                FabricationCost = Math.Round(fabricatedSteelMassKg * prices.FabricationPricePerKg, 0),
                SurfaceTreatmentCost = Math.Round(blackSteelMassKg * prices.SurfaceTreatmentPricePerKg, 0)
            };
            result.Lines.AddRange(lines);
            return result;
        }

        /// <summary>Thứ tự ưu tiên: giá trong metadata → bảng giá theo quy cách → giá/m định hình → giá/kg vật liệu.</summary>
        public static (double UnitPrice, string Source) ResolveUnitPrice(BomRow row, PriceList prices)
        {
            if (row.UnitPrice > 0) return (row.UnitPrice, "Metadata");

            var specMatch = prices.SpecPrices
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Match) && entry.UnitPrice > 0 &&
                                (row.Spec.IndexOf(entry.Match, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 (!string.IsNullOrEmpty(row.VendorPartNumber) && row.VendorPartNumber.Equals(entry.Match, StringComparison.OrdinalIgnoreCase))))
                .OrderByDescending(entry => entry.Match.Length)                    // khớp cụ thể nhất
                .FirstOrDefault();
            if (specMatch != null) return (specMatch.UnitPrice, "Bảng giá quy cách");

            if (row.CutLengthMm > 0)
            {
                var profileMatch = prices.ProfilePricePerMeter
                    .Where(pair => row.Spec.IndexOf(pair.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderByDescending(pair => pair.Key.Length).FirstOrDefault();
                if (profileMatch.Value > 0) return (profileMatch.Value * row.CutLengthMm / 1000.0, "Giá/m");
            }

            if (row.UnitMassKg > 0 && row.Procurement != BomBuilder.Purchased)  // hàng mua ngoài không tính theo kg vật liệu
            {
                var materialMatch = prices.MaterialPricePerKg
                    .Where(pair => row.Material.IndexOf(pair.Key, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderByDescending(pair => pair.Key.Length).FirstOrDefault();
                if (materialMatch.Value > 0) return (materialMatch.Value * row.UnitMassKg, "Giá/kg");
            }
            return (0, string.Empty);
        }
    }
}
