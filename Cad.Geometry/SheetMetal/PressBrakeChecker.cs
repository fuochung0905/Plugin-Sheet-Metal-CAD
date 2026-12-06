using System;
using System.Collections.Generic;
using System.Linq;
using Cad.Geometry.Drafting;
using Cad.Geometry.Mechanical;

namespace Cad.Geometry.SheetMetal
{
    public sealed class PressBrakeCheckInput
    {
        public double Thickness { get; init; }
        /// <summary>Giới hạn bền kéo Rm (MPa); 0 = suy từ tên vật liệu.</summary>
        public double TensileStrengthMpa { get; init; }
        public string Material { get; init; } = "Thép SS400";
        public double InnerRadius { get; init; }
        /// <summary>Bề rộng khuôn V (mm); 0 = chọn theo chiều dày.</summary>
        public double DieOpening { get; init; }
        /// <summary>Đường chấn trên phôi phẳng (toạ độ phôi).</summary>
        public IReadOnlyList<DimensionLine> BendLines { get; init; } = Array.Empty<DimensionLine>();
        public IReadOnlyList<DimensionHole> Holes { get; init; } = Array.Empty<DimensionHole>();
        /// <summary>Phần phẳng của từng cánh (từ trải phẳng), nếu có.</summary>
        public IReadOnlyList<double> FlatFlanges { get; init; } = Array.Empty<double>();
        public double PressCapacityTons { get; init; } = 100;
        public double PressMaximumLengthMillimeters { get; init; } = 3200;
    }

    public sealed class BendLineCheck
    {
        public int Index { get; init; }
        public double LengthMillimeters { get; init; }
        public double ForceTons { get; init; }
    }

    public sealed class PressBrakeCheckResult
    {
        public double DieOpening { get; init; }
        public double TensileStrengthMpa { get; init; }
        /// <summary>Bán kính trong tự nhiên khi chấn tự do ≈ 0.16·V (thép).</summary>
        public double NaturalInnerRadius { get; init; }
        public double MinimumFlange { get; init; }
        public double MinimumHoleDistance { get; init; }
        public List<BendLineCheck> Bends { get; } = new();
        public List<string> Warnings { get; } = new();
        public bool Passed => Warnings.Count == 0;
    }

    /// <summary>
    /// Kiểm tra khả năng chấn trên máy chấn (chấn tự do – air bending):
    /// chọn khuôn V theo chiều dày, lực chấn F[kN] = 1.42·Rm·t²·L / (V·1000), cánh tối thiểu ≈ 0.7·V,
    /// khoảng cách mép lỗ tới đường chấn ≥ 2.5·t + R (lỗ không bị kéo méo).
    /// </summary>
    public static class PressBrakeChecker
    {
        public static double ResolveTensileStrength(string material)
        {
            string text = material ?? string.Empty;
            if (text.Contains("Nhôm", StringComparison.OrdinalIgnoreCase)) return text.Contains("5052") ? 230 : text.Contains("6061") ? 310 : 200;
            if (text.Contains("304") || text.Contains("316") || text.Contains("Inox", StringComparison.OrdinalIgnoreCase)) return 600;
            if (text.Contains("S355") || text.Contains("SM490") || text.Contains("Q345")) return 510;
            if (text.Contains("SPCC") || text.Contains("cán nguội", StringComparison.OrdinalIgnoreCase)) return 300;
            return 450;   // SS400 / S235
        }

        public static double RecommendedDieOpening(double thickness)
        {
            double factor = thickness <= 3 ? 6 : thickness <= 10 ? 8 : 10;
            double[] standardOpenings = { 4, 6, 8, 10, 12, 16, 20, 25, 32, 40, 50, 63, 80, 100, 125, 160, 200 };
            double ideal = factor * thickness;
            return standardOpenings.OrderBy(opening => Math.Abs(opening - ideal)).First();
        }

        public static PressBrakeCheckResult Check(PressBrakeCheckInput input)
        {
            double thickness = input.Thickness;
            double tensile = input.TensileStrengthMpa > 0 ? input.TensileStrengthMpa : ResolveTensileStrength(input.Material);
            double dieOpening = input.DieOpening > 0 ? input.DieOpening : RecommendedDieOpening(thickness);
            bool stainless = tensile >= 550;
            var smRule = MechanicalStandardsCatalog.ResolveSheetMetalRule(input.Material);
            double innerRadius = input.InnerRadius > 0 ? input.InnerRadius : thickness;
            double minBendRadius = Math.Round(smRule.MinBendRadiusFactor * thickness, 2);
            var result = new PressBrakeCheckResult
            {
                DieOpening = dieOpening,
                TensileStrengthMpa = tensile,
                NaturalInnerRadius = Math.Round(dieOpening * (stainless ? 0.20 : 0.16), 2),
                MinimumFlange = Math.Round(0.7 * dieOpening, 1),
                MinimumHoleDistance = Math.Round(smRule.MinHoleToBendFactor * thickness + innerRadius, 1)
            };

            if (input.InnerRadius > 0 && input.InnerRadius < minBendRadius * 0.95)
                result.Warnings.Add($"Bán kính chấn trong R{input.InnerRadius:0.#} < Rmin {minBendRadius:0.#} mm cho {smRule.MaterialCode} — dễ nứt mép ngoài khi chấn.");

            if (dieOpening < 6 * thickness * 0.95)
                result.Warnings.Add($"Khuôn V{dieOpening:0} < 6·t — lực chấn tăng mạnh, dễ nứt vật liệu.");
            if (input.InnerRadius > 0 && Math.Abs(input.InnerRadius - result.NaturalInnerRadius) > Math.Max(0.5, 0.5 * result.NaturalInnerRadius))
                result.Warnings.Add($"Bán kính trong thiết kế R{input.InnerRadius:0.#} khác bán kính chấn tự do với V{dieOpening:0} (≈R{result.NaturalInnerRadius:0.#}) — trải phẳng sẽ lệch; chỉnh R theo khuôn thực tế.");

            int bendIndex = 0;
            foreach (var bend in input.BendLines)
            {
                bendIndex++;
                double length = Math.Sqrt(Math.Pow(bend.EndX - bend.StartX, 2) + Math.Pow(bend.EndY - bend.StartY, 2));
                double forceKilonewtons = 1.42 * tensile * thickness * thickness * length / (dieOpening * 1000);
                double forceTons = forceKilonewtons / 9.81;
                result.Bends.Add(new BendLineCheck { Index = bendIndex, LengthMillimeters = Math.Round(length, 1), ForceTons = Math.Round(forceTons, 2) });
                if (forceTons > input.PressCapacityTons * 0.8)
                    result.Warnings.Add($"Đường chấn {bendIndex}: cần {forceTons:0.#} tấn > 80% công suất máy {input.PressCapacityTons:0} tấn.");
                if (length > input.PressMaximumLengthMillimeters)
                    result.Warnings.Add($"Đường chấn {bendIndex} dài {length:0} mm > chiều dài máy chấn {input.PressMaximumLengthMillimeters:0} mm.");

                foreach (var hole in input.Holes)
                {
                    double distanceToLine = DistanceToSegment(hole.CenterX, hole.CenterY, bend, out bool projectsInside);
                    double edgeDistance = distanceToLine - hole.Diameter / 2;
                    if (projectsInside && edgeDistance < result.MinimumHoleDistance)
                        result.Warnings.Add($"Lỗ Ø{hole.Diameter:0.#} cách đường chấn {bendIndex} chỉ {Math.Max(0, edgeDistance):0.#} mm (cần ≥ {result.MinimumHoleDistance:0.#}) — lỗ sẽ bị méo; dời lỗ hoặc khoét rãnh giảm biến dạng.");
                }
            }

            for (int flangeIndex = 0; flangeIndex < input.FlatFlanges.Count; flangeIndex++)
            {
                double flange = input.FlatFlanges[flangeIndex];
                if (input.FlatFlanges.Count > 1 && flange > 0 && flange < result.MinimumFlange)
                    result.Warnings.Add($"Cánh #{flangeIndex + 1} phẳng {flange:0.#} mm < cánh tối thiểu {result.MinimumFlange:0.#} mm với khuôn V{dieOpening:0}.");
            }
            return result;
        }

        private static double DistanceToSegment(double pointX, double pointY, DimensionLine line, out bool projectsInside)
        {
            double directionX = line.EndX - line.StartX, directionY = line.EndY - line.StartY;
            double lengthSquared = directionX * directionX + directionY * directionY;
            double parameter = lengthSquared < 1e-12 ? 0 : ((pointX - line.StartX) * directionX + (pointY - line.StartY) * directionY) / lengthSquared;
            projectsInside = parameter >= 0 && parameter <= 1;
            double clamped = Math.Max(0, Math.Min(1, parameter));
            double nearestX = line.StartX + directionX * clamped, nearestY = line.StartY + directionY * clamped;
            return Math.Sqrt(Math.Pow(pointX - nearestX, 2) + Math.Pow(pointY - nearestY, 2));
        }
    }
}
