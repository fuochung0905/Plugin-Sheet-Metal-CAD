using System;
using System.Collections.Generic;
using System.Linq;

namespace Cad.Geometry.Mechanical
{
    public enum BeamSupportKind
    {
        /// <summary>Hai đầu khớp (bắt bu lông/ke góc nhôm) — an toàn cho khung lắp ghép.</summary>
        SimplySupported,
        /// <summary>Hai đầu ngàm (hàn kín cả chu vi).</summary>
        FixedBothEnds,
        /// <summary>Công-xôn: ngàm một đầu, tải ở đầu tự do.</summary>
        Cantilever
    }

    /// <summary>Đặc trưng tiết diện quanh trục uốn nằm ngang (tải thẳng đứng).</summary>
    public sealed class BeamSection
    {
        public string Code { get; init; } = string.Empty;
        public string Material { get; init; } = string.Empty;
        public double DepthMillimeters { get; init; }
        /// <summary>Mômen quán tính quanh trục uốn (mm⁴).</summary>
        public double SecondMomentMm4 { get; init; }
        /// <summary>Mômen kháng uốn (mm³).</summary>
        public double SectionModulusMm3 => SecondMomentMm4 / (DepthMillimeters / 2.0);
        public double MassKgPerMeter { get; init; }
        public double ElasticModulusMpa { get; init; }
        public double YieldStrengthMpa { get; init; }
        /// <summary>true khi I lấy từ catalog tham khảo (nhôm định hình) — nên đối chiếu catalog nhà cung cấp.</summary>
        public bool FromReferenceCatalog { get; init; }
    }

    public sealed class BeamLoadCase
    {
        public double SpanMillimeters { get; init; }
        public BeamSupportKind Support { get; init; } = BeamSupportKind.SimplySupported;
        /// <summary>Tổng tải phân bố đều trên thanh (kg), chưa kể tự trọng.</summary>
        public double DistributedLoadKg { get; init; }
        /// <summary>Tải tập trung (kg) giữa nhịp — hoặc đầu tự do với công-xôn.</summary>
        public double PointLoadKg { get; init; }
        public bool IncludeSelfWeight { get; init; } = true;
        /// <summary>Độ võng cho phép L/giá trị này.</summary>
        public double DeflectionLimitRatio { get; init; } = 500.0;
        /// <summary>Hệ số an toàn với giới hạn chảy.</summary>
        public double SafetyFactor { get; init; } = 1.5;
    }

    public sealed class BeamCheckResult
    {
        public double MaximumDeflectionMillimeters { get; init; }
        public double AllowedDeflectionMillimeters { get; init; }
        public double MaximumMomentNewtonMillimeters { get; init; }
        public double BendingStressMpa { get; init; }
        public double AllowedStressMpa { get; init; }
        public double DeflectionUtilization => AllowedDeflectionMillimeters > 0 ? MaximumDeflectionMillimeters / AllowedDeflectionMillimeters : 0;
        public double StressUtilization => AllowedStressMpa > 0 ? BendingStressMpa / AllowedStressMpa : 0;
        public bool Passed => DeflectionUtilization <= 1.0 && StressUtilization <= 1.0;
        /// <summary>Tải phân bố tối đa (kg, chưa kể tự trọng) để còn đạt cả độ võng và ứng suất.</summary>
        public double MaximumDistributedLoadKg { get; init; }
        public List<string> Notes { get; } = new();
    }

    /// <summary>Phản lực tại một điểm đỡ (chân, bánh xe).</summary>
    public sealed record SupportReaction(double X, double Y, double LoadKg);

    /// <summary>Kiểm tra độ võng/ứng suất thanh khung chịu tải thẳng đứng (lý thuyết dầm Euler–Bernoulli).</summary>
    public static class BeamCalculator
    {
        private const double GravityMetersPerSecondSquared = 9.81;

        // I tham khảo nhôm định hình hệ EU (cm⁴, trục uốn theo cạnh đứng) — giá trị điển hình, đối chiếu catalog nhà cung cấp.
        private static readonly Dictionary<string, (double SecondMomentCm4, double DepthMillimeters)> AluminumReference = new(StringComparer.OrdinalIgnoreCase)
        {
            ["2020"] = (0.69, 20),
            ["3030"] = (2.80, 30),
            ["4040"] = (10.40, 40),
            ["4080"] = (60.0, 80),
            ["4545"] = (15.40, 45),
        };

        /// <summary>Lấy tiết diện từ quy cách: "ALU-4040"/"Nhôm 4040", "SHS 50x50x3", "RHS 100x50x3" (cạnh thứ hai là chiều đứng).</summary>
        public static BeamSection? ResolveSection(string? specification, string? material)
        {
            if (string.IsNullOrWhiteSpace(specification)) return null;
            var aluminumProfile = MechanicalStandardsCatalog.FindAluProfile(specification);
            bool looksAluminum = aluminumProfile != null &&
                                 (specification!.IndexOf("ALU", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  specification.IndexOf("Nhôm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  (material ?? string.Empty).IndexOf("Nhôm", StringComparison.OrdinalIgnoreCase) >= 0);
            if (looksAluminum && AluminumReference.TryGetValue(aluminumProfile!.Code, out var reference))
            {
                return new BeamSection
                {
                    Code = $"ALU-{aluminumProfile.Code}",
                    Material = string.IsNullOrWhiteSpace(material) ? "Nhôm 6063-T5" : material!,
                    DepthMillimeters = reference.DepthMillimeters,
                    SecondMomentMm4 = reference.SecondMomentCm4 * 1e4,
                    MassKgPerMeter = aluminumProfile.MassKgPerM,
                    ElasticModulusMpa = 69500,
                    YieldStrengthMpa = ResolveYieldStrength(material, true),
                    FromReferenceCatalog = true
                };
            }

            var hollowSection = MechanicalStandardsCatalog.ParseHollowSection(specification);
            if (hollowSection == null) return null;
            bool isAluminumTube = (material ?? string.Empty).IndexOf("Nhôm", StringComparison.OrdinalIgnoreCase) >= 0;
            double width = hollowSection.B, depth = hollowSection.H, wall = hollowSection.T;
            // Hộp chữ nhật mỏng, bỏ qua bo góc (thiên an toàn ~2–4 %)
            double secondMoment = (width * Math.Pow(depth, 3) - (width - 2 * wall) * Math.Pow(depth - 2 * wall, 3)) / 12.0;
            double density = MechanicalStandardsCatalog.ResolveDensity(material, isAluminumTube ? 2700 : 7850);
            return new BeamSection
            {
                Code = hollowSection.Code,
                Material = string.IsNullOrWhiteSpace(material) ? "Thép SS400" : material!,
                DepthMillimeters = depth,
                SecondMomentMm4 = secondMoment,
                MassKgPerMeter = hollowSection.MassKgPerM(density),
                ElasticModulusMpa = isAluminumTube ? 69500 : 210000,
                YieldStrengthMpa = ResolveYieldStrength(material, isAluminumTube)
            };
        }

        public static double ResolveYieldStrength(string? material, bool isAluminum)
        {
            string text = material ?? string.Empty;
            if (isAluminum) return text.Contains("T6") ? 170 : 110;              // 6063-T5 ≈ 110 MPa, 6061/6063-T6 ≈ 170
            if (text.Contains("S355") || text.Contains("Q345") || text.Contains("SM490")) return 355;
            if (text.Contains("304") || text.Contains("316") || text.Contains("Inox", StringComparison.OrdinalIgnoreCase)) return 205;
            if (text.Contains("C45")) return 355;
            return 235;                                                          // SS400 / S235 / CT3
        }

        public static BeamCheckResult Check(BeamSection section, BeamLoadCase loadCase)
        {
            double span = loadCase.SpanMillimeters;
            if (span <= 0) throw new ArgumentException("Nhịp phải > 0.");
            double flexuralRigidity = section.ElasticModulusMpa * section.SecondMomentMm4;               // N·mm²
            double selfWeightKg = loadCase.IncludeSelfWeight ? section.MassKgPerMeter * span / 1000.0 : 0;
            double distributedNewton = (loadCase.DistributedLoadKg + selfWeightKg) * GravityMetersPerSecondSquared;
            double lineLoad = distributedNewton / span;                                                  // N/mm
            double pointNewton = loadCase.PointLoadKg * GravityMetersPerSecondSquared;

            (double deflection, double moment) = Evaluate(loadCase.Support, lineLoad, pointNewton, span, flexuralRigidity);

            double allowedDeflection = span / Math.Max(1.0, loadCase.DeflectionLimitRatio);
            double allowedStress = section.YieldStrengthMpa / Math.Max(1.0, loadCase.SafetyFactor);
            double stress = moment / section.SectionModulusMm3;

            // Tải phân bố lớn nhất: cả độ võng và mômen tỷ lệ tuyến tính với tải → nghiệm trực tiếp
            (double deflectionPerKg, double momentPerKg) = Evaluate(loadCase.Support, GravityMetersPerSecondSquared / span, 0, span, flexuralRigidity);
            (double fixedDeflection, double fixedMoment) = Evaluate(loadCase.Support, selfWeightKg * GravityMetersPerSecondSquared / span, pointNewton, span, flexuralRigidity);
            double limitByDeflection = (allowedDeflection - fixedDeflection) / deflectionPerKg;
            double limitByStress = (allowedStress * section.SectionModulusMm3 - fixedMoment) / momentPerKg;

            var result = new BeamCheckResult
            {
                MaximumDeflectionMillimeters = deflection,
                AllowedDeflectionMillimeters = allowedDeflection,
                MaximumMomentNewtonMillimeters = moment,
                BendingStressMpa = stress,
                AllowedStressMpa = allowedStress,
                MaximumDistributedLoadKg = Math.Max(0, Math.Min(limitByDeflection, limitByStress))
            };
            if (section.FromReferenceCatalog)
                result.Notes.Add("I của nhôm định hình lấy theo catalog tham khảo — đối chiếu catalog nhà cung cấp.");
            if (loadCase.Support == BeamSupportKind.FixedBothEnds)
                result.Notes.Add("Ngàm hai đầu chỉ đúng khi hàn kín; khung bắt bu lông/ke góc nên chọn khớp.");
            if (section.ElasticModulusMpa < 100000 && result.DeflectionUtilization > result.StressUtilization)
                result.Notes.Add("Nhôm có E ≈ 1/3 thép: độ võng thường quyết định — cân nhắc 4080 đặt đứng hoặc thêm giằng giữa.");
            return result;
        }

        private static (double Deflection, double Moment) Evaluate(BeamSupportKind support, double lineLoad, double pointLoad, double span, double flexuralRigidity)
        {
            double spanToFourth = Math.Pow(span, 4), spanCubed = Math.Pow(span, 3), spanSquared = span * span;
            return support switch
            {
                BeamSupportKind.FixedBothEnds => (
                    lineLoad * spanToFourth / (384 * flexuralRigidity) + pointLoad * spanCubed / (192 * flexuralRigidity),
                    lineLoad * spanSquared / 12 + pointLoad * span / 8),
                BeamSupportKind.Cantilever => (
                    lineLoad * spanToFourth / (8 * flexuralRigidity) + pointLoad * spanCubed / (3 * flexuralRigidity),
                    lineLoad * spanSquared / 2 + pointLoad * span),
                _ => (
                    5 * lineLoad * spanToFourth / (384 * flexuralRigidity) + pointLoad * spanCubed / (48 * flexuralRigidity),
                    lineLoad * spanSquared / 8 + pointLoad * span / 4),
            };
        }

        /// <summary>
        /// Phân bố trọng lượng lên các chân theo trọng tâm (mô hình tấm cứng trên các lò xo cùng độ cứng):
        /// Rᵢ = W/n + b·(xᵢ−x̄) + c·(yᵢ−ȳ), với b, c giải từ cân bằng mômen. Rᵢ &lt; 0 ⇒ chân bị nhấc (máy có nguy cơ lật/cập kênh).
        /// </summary>
        public static List<SupportReaction> DistributeToSupports(IReadOnlyList<(double X, double Y)> supportPoints, double totalMassKg, double centerX, double centerY)
        {
            int supportCount = supportPoints.Count;
            var reactions = new List<SupportReaction>();
            if (supportCount == 0) return reactions;
            double meanX = supportPoints.Average(point => point.X), meanY = supportPoints.Average(point => point.Y);
            double sumXX = 0, sumYY = 0, sumXY = 0;
            foreach (var point in supportPoints)
            {
                double offsetX = point.X - meanX, offsetY = point.Y - meanY;
                sumXX += offsetX * offsetX; sumYY += offsetY * offsetY; sumXY += offsetX * offsetY;
            }
            double eccentricityX = centerX - meanX, eccentricityY = centerY - meanY;
            double determinant = sumXX * sumYY - sumXY * sumXY;
            double coefficientX = 0, coefficientY = 0;
            if (Math.Abs(determinant) > 1e-9)
            {
                coefficientX = totalMassKg * (eccentricityX * sumYY - eccentricityY * sumXY) / determinant;
                coefficientY = totalMassKg * (eccentricityY * sumXX - eccentricityX * sumXY) / determinant;
            }
            else if (sumXX > 1e-9) coefficientX = totalMassKg * eccentricityX / sumXX;     // các chân thẳng hàng theo X
            else if (sumYY > 1e-9) coefficientY = totalMassKg * eccentricityY / sumYY;

            foreach (var point in supportPoints)
                reactions.Add(new SupportReaction(point.X, point.Y,
                    totalMassKg / supportCount + coefficientX * (point.X - meanX) + coefficientY * (point.Y - meanY)));
            return reactions;
        }
    }
}
