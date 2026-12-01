using System;
using System.Collections.Generic;
using System.Linq;
using Cad.Contracts.SheetMetal;

namespace Cad.Geometry.SheetMetal
{
    public static class NestingCalculator
    {
        public static NestingMetrics CalculateLayout(IReadOnlyList<PartBoundsDto> parts, SheetConfig config)
        {
            var result = new NestingMetrics();
            var expanded = new List<(int SourceIndex, PartBoundsDto Part)>();

            for (int idx = 0; idx < parts.Count; idx++)
            {
                var p = parts[idx];
                int srcIdx = p.SourceIndex >= 0 ? p.SourceIndex : idx;
                for (int q = 0; q < p.Quantity; q++)
                {
                    expanded.Add((srcIdx, p));
                }
            }

            if (expanded.Count == 0)
            {
                return result;
            }

            expanded = expanded
                .OrderByDescending(item => Math.Max(item.Part.Width, item.Part.Height))
                .ThenByDescending(item => item.Part.Area)
                .ToList();

            double usableW = config.SheetWidth - (2.0 * config.Margin);
            double usableH = config.SheetHeight - (2.0 * config.Margin);

            int sheetCount = 1;
            int sheetIdx = 0;
            double currentX = 0.0;
            double currentY = 0.0;
            double rowHeight = 0.0;
            double partsAreaMm2 = 0.0;

            foreach (var (srcIdx, part) in expanded)
            {
                double pw = part.Width;
                double ph = part.Height;
                bool rotated = false;

                if (config.AllowRotation && pw > ph && (currentX + ph <= usableW) && (currentY + pw <= usableH))
                {
                    (pw, ph) = (ph, pw);
                    rotated = true;
                }

                if (currentX + pw > usableW)
                {
                    currentX = 0.0;
                    currentY += rowHeight + config.PartSpacing;
                    rowHeight = 0.0;
                }

                if (currentY + ph > usableH)
                {
                    sheetCount++;
                    sheetIdx++;
                    currentX = 0.0;
                    currentY = 0.0;
                    rowHeight = 0.0;
                }

                result.PlacedParts.Add(new PlacedPartDto
                {
                    SourceIndex = srcIdx,
                    Name = part.Name,
                    X = currentX,
                    Y = currentY,
                    Width = pw,
                    Height = ph,
                    Rotated = rotated,
                    SheetIndex = sheetIdx
                });

                partsAreaMm2 += part.Area;
                currentX += pw + config.PartSpacing;
                if (ph > rowHeight) rowHeight = ph;
            }

            result.TotalSheetsUsed = sheetCount;
            result.TotalPartsPlaced = result.PlacedParts.Count;
            result.SheetAreaTotal = sheetCount * (config.SheetWidth * config.SheetHeight) * 1e-6;
            result.PartsAreaTotal = partsAreaMm2 * 1e-6;
            result.UtilizationRate = result.SheetAreaTotal > 0.0
                ? (result.PartsAreaTotal / result.SheetAreaTotal) * 100.0
                : 0.0;

            return result;
        }
    }
}
