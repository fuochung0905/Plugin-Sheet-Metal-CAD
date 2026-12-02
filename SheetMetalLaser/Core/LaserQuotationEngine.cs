using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Utils;
using Cad.Contracts.SheetMetal;
using Cad.Geometry.SheetMetal;

namespace SheetMetalLaser.Core
{
    public static class LaserQuotationEngine
    {
        public static QuotationReport CalculateQuotation(
            List<PartProfile> parts,
            NestingResult? nesting,
            QuotationParameters param)
        {
            var dtoParts = parts.Select((p, idx) => p.ToBoundsDto(idx)).ToList();
            return LaserQuotationCalculator.Calculate(dtoParts, nesting?.Metrics, param);
        }

        public static ObjectId InsertQuotationTable(
            Database db,
            Transaction tr,
            Point3d insertPt,
            QuotationReport report,
            QuotationParameters param,
            List<PartProfile> parts)
        {
            string title = $"BẢNG BÁO GIÁ GIA CÔNG CẮT LASER & PHÔI TÔN - {param.MaterialName.ToUpper()} (d={param.Thickness:F1}mm)";
            string[] headers = { "STT", "Hạng mục / Chi tiết", "Quy cách / Đơn vị", "Số lượng", "Đơn giá (VNĐ)", "Thành tiền (VNĐ)" };

            var rows = new List<string[]>();
            int stt = 1;

            foreach (var p in parts)
            {
                rows.Add(new[]
                {
                    (stt++).ToString(),
                    p.Name,
                    $"{p.Width:F0}x{p.Height:F0} mm (L_cut={p.TotalCutLength / 1000.0:F2}m{(p.BendCount > 0 ? $", {p.BendCount} chấn" : "")})",
                    p.Quantity.ToString(),
                    "-",
                    "-"
                });
            }

            rows.Add(new[] { (stt++).ToString(), "Khối lượng tôn phôi (Gross)", "kg", report.GrossWeightKg.ToString("N1"), param.MetalPricePerKg.ToString("N0"), report.MaterialCost.ToString("N0") });
            rows.Add(new[] { (stt++).ToString(), "Tổng mét cắt Laser", "m", report.TotalCutLengthMeters.ToString("N2"), param.CutPricePerMeter.ToString("N0"), report.CuttingCost.ToString("N0") });
            rows.Add(new[] { (stt++).ToString(), "Số lần đâm thủng (Mồi lửa)", "lỗ", report.TotalPierces.ToString("N0"), param.PiercePrice.ToString("N0"), report.PiercingCost.ToString("N0") });
            if (report.TotalBends > 0)
                rows.Add(new[] { (stt++).ToString(), "Chấn gấp (theo nhát chấn)", "nhát", report.TotalBends.ToString("N0"), param.BendPricePerBend.ToString("N0"), report.BendingCost.ToString("N0") });

            if (param.IncludePainting)
            {
                rows.Add(new[] { (stt++).ToString(), "Sơn tĩnh điện (2 mặt)", "m²", report.PaintAreaM2.ToString("N2"), param.PaintPricePerM2.ToString("N0"), report.PaintingCost.ToString("N0") });
            }

            rows.Add(new[] { "TỔNG", "TỔNG CỘNG TIỀN GIA CÔNG & VẬT TƯ (Chưa VAT)", "VNĐ", "-", "-", report.TotalCost.ToString("N0") });

            return TableHelper.CreateTable(db, tr, insertPt, title, headers, rows, 3.5, 9.0, 48.0);
        }

        public static void ExportToCsv(string filePath, QuotationReport report, QuotationParameters param, List<PartProfile> parts)
        {
            string title = $"BÁO GIÁ GIA CÔNG CNC LASER - {param.MaterialName} {param.Thickness}mm";
            string[] headers = { "STT", "Hạng mục / Tên chi tiết", "Quy cách / Kích thước", "Số lượng", "Đơn vị", "Đơn giá (VNĐ)", "Thành tiền (VNĐ)" };

            var rows = new List<string[]>();
            int idx = 1;
            foreach (var p in parts)
            {
                rows.Add(new[]
                {
                    (idx++).ToString(),
                    p.Name,
                    $"{p.Width:F1} x {p.Height:F1} mm",
                    p.Quantity.ToString(),
                    "Chi tiết",
                    "-",
                    "-"
                });
            }

            rows.Add(new[] { (idx++).ToString(), "Tiền vật tư phôi tấm", $"{report.GrossWeightKg:F1} kg", "1", "Gói", report.MaterialCost.ToString("F0"), report.MaterialCost.ToString("F0") });
            rows.Add(new[] { (idx++).ToString(), "Gia công cắt Laser Fiber", $"{report.TotalCutLengthMeters:F2} m", "1", "Gói", report.CuttingCost.ToString("F0"), report.CuttingCost.ToString("F0") });
            rows.Add(new[] { (idx++).ToString(), "Đâm thủng mồi tia (Pierce)", $"{report.TotalPierces} lần", "1", "Gói", report.PiercingCost.ToString("F0"), report.PiercingCost.ToString("F0") });
            if (report.TotalBends > 0)
                rows.Add(new[] { (idx++).ToString(), "Chấn gấp", $"{report.TotalBends} nhát", "1", "Gói", report.BendingCost.ToString("F0"), report.BendingCost.ToString("F0") });
            if (param.IncludePainting)
            {
                rows.Add(new[] { (idx++).ToString(), "Sơn tĩnh điện 2 mặt", $"{report.PaintAreaM2:F2} m²", "1", "Gói", report.PaintingCost.ToString("F0"), report.PaintingCost.ToString("F0") });
            }
            rows.Add(new[] { "", "TỔNG CỘNG (VNĐ)", "", "", "", "", report.TotalCost.ToString("F0") });

            CsvExporter.Export(filePath, title, headers, rows);
        }
    }
}
