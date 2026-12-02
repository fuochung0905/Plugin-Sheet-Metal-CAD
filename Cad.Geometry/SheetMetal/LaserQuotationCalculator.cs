using System.Collections.Generic;
using Cad.Contracts.SheetMetal;

namespace Cad.Geometry.SheetMetal
{
    public static class LaserQuotationCalculator
    {
        public static QuotationReport Calculate(
            IEnumerable<PartBoundsDto> parts,
            NestingMetrics? nesting,
            QuotationParameters param)
        {
            var report = new QuotationReport();

            double totalCutMm = 0;
            int totalPierces = 0;
            int totalBends = 0;
            double netAreaMm2 = 0;

            foreach (var p in parts)
            {
                totalCutMm += p.TotalCutLength * p.Quantity;
                totalPierces += p.PierceCount * p.Quantity;
                totalBends += p.BendCount * p.Quantity;
                netAreaMm2 += p.Area * p.Quantity;
            }

            report.TotalCutLengthMeters = totalCutMm / 1000.0;
            report.TotalPierces = totalPierces;
            report.TotalBends = totalBends;
            report.NetPartAreaM2 = netAreaMm2 * 1e-6;
            report.PaintAreaM2 = report.NetPartAreaM2 * 2.0;

            double volumeM3 = report.NetPartAreaM2 * (param.Thickness / 1000.0);
            report.NetWeightKg = volumeM3 * param.Density;

            if (nesting != null && nesting.TotalSheetsUsed > 0)
            {
                double grossVolumeM3 = nesting.SheetAreaTotal * (param.Thickness / 1000.0);
                report.GrossWeightKg = grossVolumeM3 * param.Density;
                report.ScrapRatePercent = report.GrossWeightKg > 0
                    ? (1.0 - (report.NetWeightKg / report.GrossWeightKg)) * 100.0
                    : 0.0;
            }
            else
            {
                report.GrossWeightKg = report.NetWeightKg * 1.15;
                report.ScrapRatePercent = 15.0;
            }

            report.MaterialCost = report.GrossWeightKg * param.MetalPricePerKg;
            report.CuttingCost = report.TotalCutLengthMeters * param.CutPricePerMeter;
            report.PiercingCost = report.TotalPierces * param.PiercePrice;
            report.PaintingCost = param.IncludePainting ? report.PaintAreaM2 * param.PaintPricePerM2 : 0.0;
            report.BendingCost = report.TotalBends * param.BendPricePerBend;
            report.TotalCost = report.MaterialCost + report.CuttingCost + report.PiercingCost + report.BendingCost + report.PaintingCost;

            return report;
        }
    }
}
