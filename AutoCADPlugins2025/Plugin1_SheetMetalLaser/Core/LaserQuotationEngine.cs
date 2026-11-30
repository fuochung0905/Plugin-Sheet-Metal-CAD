using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Utils;

namespace SheetMetalLaser.Core
{
    public class QuotationParameters
    {
        public string MaterialName { get; set; } = "Thép tấm SS400";
        public double Density { get; set; } = 7850.0;           // kg/m3 (7.85 g/cm3)
        public double Thickness { get; set; } = 3.0;            // mm
        public double MetalPricePerKg { get; set; } = 22000.0;  // VNĐ/kg
        public double CutPricePerMeter { get; set; } = 8000.0;  // VNĐ/m (dựa trên chiều dày)
        public double PiercePrice { get; set; } = 500.0;        // VNĐ/lỗ đâm thủng
        public double PaintPricePerM2 { get; set; } = 65000.0;  // VNĐ/m2 sơn tĩnh điện
        public bool IncludePainting { get; set; } = true;
    }

    public class QuotationReport
    {
        public double TotalCutLengthMeters { get; set; }
        public int TotalPierces { get; set; }
        public double NetPartAreaM2 { get; set; }
        public double PaintAreaM2 { get; set; }
        public double NetWeightKg { get; set; }
        public double GrossWeightKg { get; set; }
        public double ScrapRatePercent { get; set; }

        public double MaterialCost { get; set; }
        public double CuttingCost { get; set; }
        public double PiercingCost { get; set; }
        public double PaintingCost { get; set; }
        public double TotalCost { get; set; }
    }

    public static class LaserQuotationEngine
    {
        public static QuotationReport CalculateQuotation(
            List<PartProfile> parts,
            NestingResult? nesting,
            QuotationParameters param)
        {
            var report = new QuotationReport();

            // Total cut length and pierces
            double totalCutMm = 0;
            int totalPierces = 0;
            double netAreaMm2 = 0;

            foreach (var p in parts)
            {
                totalCutMm += p.TotalCutLength * p.Quantity;
                totalPierces += p.PierceCount * p.Quantity;
                netAreaMm2 += p.Area * p.Quantity;
            }

            report.TotalCutLengthMeters = totalCutMm / 1000.0;
            report.TotalPierces = totalPierces;
            report.NetPartAreaM2 = netAreaMm2 * 1e-6;
            report.PaintAreaM2 = report.NetPartAreaM2 * 2.0; // Two sides

            // Weight calculation
            double volumeM3 = report.NetPartAreaM2 * (param.Thickness / 1000.0);
            report.NetWeightKg = volumeM3 * param.Density;

            if (nesting != null && nesting.TotalSheetsUsed > 0)
            {
                double grossVolumeM3 = nesting.SheetAreaTotal * (param.Thickness / 1000.0);
                report.GrossWeightKg = grossVolumeM3 * param.Density;
                report.ScrapRatePercent = report.GrossWeightKg > 0 ? (1.0 - (report.NetWeightKg / report.GrossWeightKg)) * 100.0 : 0;
            }
            else
            {
                report.GrossWeightKg = report.NetWeightKg * 1.15; // Estimate 15% scrap
                report.ScrapRatePercent = 15.0;
            }

            // Cost calculation
            report.MaterialCost = report.GrossWeightKg * param.MetalPricePerKg;
            report.CuttingCost = report.TotalCutLengthMeters * param.CutPricePerMeter;
            report.PiercingCost = report.TotalPierces * param.PiercePrice;
            report.PaintingCost = param.IncludePainting ? report.PaintAreaM2 * param.PaintPricePerM2 : 0;

            report.TotalCost = report.MaterialCost + report.CuttingCost + report.PiercingCost + report.PaintingCost;

            return report;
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
            string[] headers = new[] { "STT", "Hạng mục / Chi tiết", "Quy cách / Đơn vị", "Số lượng", "Đơn giá (VNĐ)", "Thành tiền (VNĐ)" };

            var rows = new List<string[]>();
            int stt = 1;

            // Parts breakdown
            foreach (var p in parts)
            {
                rows.Add(new[]
                {
                    (stt++).ToString(),
                    p.Name,
                    $"{p.Width:F0}x{p.Height:F0} mm (L_cut={p.TotalCutLength/1000.0:F2}m)",
                    p.Quantity.ToString(),
                    "-",
                    "-"
                });
            }

            // Summary rows
            rows.Add(new[] { (stt++).ToString(), "Khối lượng tôn phôi (Gross)", "kg", report.GrossWeightKg.ToString("N1"), param.MetalPricePerKg.ToString("N0"), report.MaterialCost.ToString("N0") });
            rows.Add(new[] { (stt++).ToString(), "Tổng mét cắt Laser", "m", report.TotalCutLengthMeters.ToString("N2"), param.CutPricePerMeter.ToString("N0"), report.CuttingCost.ToString("N0") });
            rows.Add(new[] { (stt++).ToString(), "Số lần đâm thủng (Mồi lửa)", "lỗ", report.TotalPierces.ToString("N0"), param.PiercePrice.ToString("N0"), report.PiercingCost.ToString("N0") });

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
            string[] headers = new[] { "STT", "Hạng mục / Tên chi tiết", "Quy cách / Kích thước", "Số lượng", "Đơn vị", "Đơn giá (VNĐ)", "Thành tiền (VNĐ)" };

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
            if (param.IncludePainting)
            {
                rows.Add(new[] { (idx++).ToString(), "Sơn tĩnh điện 2 mặt", $"{report.PaintAreaM2:F2} m²", "1", "Gói", report.PaintingCost.ToString("F0"), report.PaintingCost.ToString("F0") });
            }
            rows.Add(new[] { "", "TỔNG CỘNG (VNĐ)", "", "", "", "", report.TotalCost.ToString("F0") });

            CsvExporter.Export(filePath, title, headers, rows);
        }
    }
}
