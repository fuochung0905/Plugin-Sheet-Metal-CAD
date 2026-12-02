using System.Collections.Generic;

namespace Cad.Contracts.SheetMetal
{
    public class BendParameter
    {
        public double Thickness { get; set; } = 2.0;       // mm
        public double BendRadius { get; set; } = 2.0;      // mm (Internal radius)
        public double BendAngleDeg { get; set; } = 90.0;   // Degrees
        public double KFactor { get; set; } = 0.44;        // Neutral axis factor (0.33 to 0.50)
        public double Flange1Length { get; set; } = 100.0; // mm (Outside dimension)
        public double Flange2Length { get; set; } = 80.0;  // mm (Outside dimension)
        public double Width { get; set; } = 150.0;         // mm (Bend length)
    }

    public class UnfoldMetrics
    {
        public double BendAllowance { get; set; }
        public double Setback { get; set; }
        public double BendDeduction { get; set; }
        public double DevelopedLength { get; set; }
        public double BendLineOffset { get; set; }
        public double Width { get; set; }
    }

    public class SheetConfig
    {
        public double SheetWidth { get; set; } = 2400.0;   // mm (X length)
        public double SheetHeight { get; set; } = 1200.0;  // mm (Y length)
        public double Margin { get; set; } = 10.0;         // mm border
        public double PartSpacing { get; set; } = 5.0;     // mm distance between parts
        public bool AllowRotation { get; set; } = true;
    }

    public class PartBoundsDto
    {
        public int SourceIndex { get; set; }
        public string Name { get; set; } = "Part";
        public double Width { get; set; }
        public double Height { get; set; }
        public double Area { get; set; }
        public double TotalCutLength { get; set; }
        public int PierceCount { get; set; } = 1;
        /// <summary>Số nhát chấn trên một chi tiết (đếm đường trên layer chấn).</summary>
        public int BendCount { get; set; }
        public int Quantity { get; set; } = 1;
    }

    public class PlacedPartDto
    {
        public int SourceIndex { get; set; }
        public string Name { get; set; } = "Part";
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public bool Rotated { get; set; }
        public int SheetIndex { get; set; }
    }

    public class NestingMetrics
    {
        public int TotalSheetsUsed { get; set; }
        public int TotalPartsPlaced { get; set; }
        public double SheetAreaTotal { get; set; }
        public double PartsAreaTotal { get; set; }
        public double UtilizationRate { get; set; }
        public List<PlacedPartDto> PlacedParts { get; set; } = new();
    }

    public class QuotationParameters
    {
        public string MaterialName { get; set; } = "Thép tấm SS400";
        public double Density { get; set; } = 7850.0;           // kg/m3
        public double Thickness { get; set; } = 3.0;            // mm
        public double MetalPricePerKg { get; set; } = 22000.0;  // VND/kg
        public double CutPricePerMeter { get; set; } = 8000.0;  // VND/m
        public double PiercePrice { get; set; } = 500.0;        // VND/pierce
        public double BendPricePerBend { get; set; } = 5000.0;  // VND/nhát chấn
        public double PaintPricePerM2 { get; set; } = 65000.0;  // VND/m2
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
        public int TotalBends { get; set; }
        public double BendingCost { get; set; }
        public double TotalCost { get; set; }
    }
}
