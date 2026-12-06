using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Cad.Geometry.Mechanical
{
    // =====================================================================
    //  BẢNG TRA TIÊU CHUẨN CƠ KHÍ (thuần .NET, không phụ thuộc AutoCAD)
    //  Nguồn: ISO 4017/DIN 933, ISO 4762/DIN 912, ISO 4032/DIN 934, ISO 7089/DIN 125,
    //         ISO 273, DIN 6885-1, DIN 471/472, ISO 15 (ổ bi 60/62/63), ASME B36.10M,
    //         EN 10219 (thép hộp tạo hình nguội).
    //  Giá trị nhôm định hình là trung bình catalogue phổ biến — đối chiếu nhà cung cấp.
    // =====================================================================

    public sealed record MaterialSpec(string Code, string Name, double DensityKgM3, string[] Aliases);

    public sealed record HollowSectionSpec(string Code, double B, double H, double T)
    {
        /// <summary>Bán kính góc ngoài theo EN 10219 (t ≤ 6: 2t; t ≤ 10: 2.5t; lớn hơn: 3t).</summary>
        public double OuterRadius => T <= 6 ? 2.0 * T : T <= 10 ? 2.5 * T : 3.0 * T;
        public double InnerRadius => OuterRadius - T;
        /// <summary>Diện tích mặt cắt (mm²).</summary>
        public double AreaMm2 => 2.0 * T * (B + H - 2.0 * T) - (4.0 - Math.PI) * (OuterRadius * OuterRadius - InnerRadius * InnerRadius);
        public double MassKgPerM(double densityKgM3 = 7850.0) => AreaMm2 * 1e-6 * densityKgM3;
        public bool IsSquare => Math.Abs(B - H) < 1e-6;
    }

    public sealed record AluProfileSpec(string Code, double Width, double Height, int SlotWidth, double MassKgPerM, string TNut, string EndCap, string CornerBracket);

    public sealed record MetricThreadSpec(
        int Size, double Pitch,
        double HexS, double HexK,           // DIN 933 (giác ngoài)
        double SocketDk, double SocketK, double SocketS, // DIN 912 (lục giác chìm)
        double NutM,                         // DIN 934
        double WasherD1, double WasherD2, double WasherH, // DIN 125-A
        double HoleFine, double HoleMedium, double HoleCoarse) // ISO 273
    {
        public string Code => $"M{Size}";
        public double TapDrill => Math.Round(Size - Pitch, 1);
    }

    public sealed record KeySpec(double ShaftOver, double ShaftUpTo, double B, double H, double T1Shaft, double T2Hub);
    public sealed record CirclipSpec(string Standard, double NominalD, double GrooveD, double GrooveWidth, double Thickness);
    public sealed record BearingSpec(string Code, double D, double OuterD, double Width);
    public sealed record PipeSpec(int Dn, string Nps, double OuterD, double WallSch40)
    {
        public double InnerD => OuterD - 2.0 * WallSch40;
        public double MassKgPerM(double densityKgM3 = 7850.0) => Math.PI / 4.0 * (OuterD * OuterD - InnerD * InnerD) * 1e-6 * densityKgM3;
    }

    public sealed record SheetMetalRulesSpec(
        string MaterialCode,
        double MinBendRadiusFactor,
        double DefaultKFactor,
        double MinHoleToBendFactor,
        double CornerSeamGapMm);

    public sealed record SmacnaGaugeSpec(int Gauge, double NominalThicknessMm, double MaxDuctSideMm);

    public sealed record BendReliefSpec(double WidthMm, double DepthMm, double CornerSeamGapMm);

    public enum HoleFit { Fine, Medium, Coarse }

    public sealed class BoltLengthResult
    {
        public double GripMm { get; init; }
        public double RequiredMm { get; init; }
        public double StandardLengthMm { get; init; }
        public bool ExceedsCatalog { get; init; }
        public string Note { get; init; } = string.Empty;
    }

    public static class MechanicalStandardsCatalog
    {
        // ---------------------------------------------------------------
        // VẬT LIỆU & KHỐI LƯỢNG RIÊNG
        // ---------------------------------------------------------------
        public static readonly IReadOnlyList<MaterialSpec> Materials = new[]
        {
            new MaterialSpec("SS400",     "Thép SS400",          7850, new[] { "SS400", "CT3", "S235", "Q235", "thép chế tạo", "thép tấm", "thép hộp" }),
            new MaterialSpec("S355",      "Thép S355",           7850, new[] { "S355", "Q345", "SM490" }),
            new MaterialSpec("C45",       "Thép C45",            7850, new[] { "C45", "S45C", "45#", "thép 45" }),
            new MaterialSpec("SCM440",    "Thép SCM440",         7850, new[] { "SCM440", "42CrMo4", "40Cr" }),
            new MaterialSpec("SUS304",    "Inox 304",            7930, new[] { "SUS304", "304", "inox 304", "inox" }),
            new MaterialSpec("SUS316",    "Inox 316",            7980, new[] { "SUS316", "316", "inox 316" }),
            new MaterialSpec("AL6063-T5", "Nhôm 6063-T5",        2700, new[] { "6063", "AL6063", "nhôm định hình", "nhôm 6063" }),
            new MaterialSpec("AL6061-T6", "Nhôm 6061-T6",        2700, new[] { "6061", "AL6061", "nhôm 6061" }),
            new MaterialSpec("AL5052",    "Nhôm 5052",           2680, new[] { "5052", "A5052", "AL5052", "nhôm tấm" }),
            new MaterialSpec("FC250",     "Gang xám FC250",      7200, new[] { "FC250", "GG25", "gang" }),
            new MaterialSpec("C3604",     "Đồng thau C3604",     8500, new[] { "C3604", "brass", "đồng thau" }),
            new MaterialSpec("CU",        "Đồng đỏ",             8960, new[] { "C1100", "copper", "đồng đỏ" }),
            new MaterialSpec("POM",       "Nhựa POM",            1410, new[] { "POM", "acetal" }),
            new MaterialSpec("PA6",       "Nhựa PA6 (Nylon)",    1140, new[] { "PA6", "nylon", "MC nylon" }),
            new MaterialSpec("UHMW-PE",   "Nhựa UHMW-PE",         940, new[] { "UHMW", "PE1000" }),
            new MaterialSpec("PMMA",      "Mica PMMA",           1190, new[] { "PMMA", "mica", "acrylic" }),
            new MaterialSpec("PC",        "Polycarbonate",       1200, new[] { "PC", "polycarbonate" }),
        };

        /// <summary>Tra vật liệu theo mã/tên/alias (không phân biệt hoa thường, tìm chuỗi con).</summary>
        public static MaterialSpec? FindMaterial(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            string q = text.Trim();
            var exact = Materials.FirstOrDefault(m =>
                m.Code.Equals(q, StringComparison.OrdinalIgnoreCase) || m.Name.Equals(q, StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;

            // Ưu tiên alias dài nhất khớp (tránh "304" khớp nhầm khi chuỗi là "inox 316")
            return Materials
                .SelectMany(m => m.Aliases.Append(m.Code).Append(m.Name).Select(a => (m, a)))
                .Where(x => q.IndexOf(x.a, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(x => x.a.Length)
                .Select(x => x.m)
                .FirstOrDefault();
        }

        /// <summary>Khối lượng riêng kg/m³; mặc định thép 7850 nếu không nhận ra vật liệu.</summary>
        public static double ResolveDensity(string? material, double fallback = 7850.0) =>
            FindMaterial(material)?.DensityKgM3 ?? fallback;

        // ---------------------------------------------------------------
        // THÉP HỘP SHS / RHS (EN 10219)
        // ---------------------------------------------------------------
        public static readonly IReadOnlyList<HollowSectionSpec> HollowSections = new[]
        {
            Shs(20, 1.4), Shs(25, 1.4), Shs(30, 1.4), Shs(30, 2), Shs(40, 1.4), Shs(40, 2), Shs(40, 2.5), Shs(40, 3),
            Shs(50, 2), Shs(50, 2.5), Shs(50, 3), Shs(60, 2), Shs(60, 3), Shs(75, 3), Shs(80, 3), Shs(80, 4),
            Shs(100, 3), Shs(100, 4), Shs(100, 5), Shs(120, 4), Shs(120, 5), Shs(150, 5), Shs(150, 6),
            Rhs(40, 20, 1.4), Rhs(50, 25, 1.4), Rhs(50, 25, 2), Rhs(60, 30, 2), Rhs(60, 40, 2), Rhs(60, 40, 3),
            Rhs(80, 40, 2), Rhs(80, 40, 3), Rhs(100, 50, 2), Rhs(100, 50, 3), Rhs(100, 50, 4), Rhs(120, 60, 3),
            Rhs(120, 60, 4), Rhs(150, 100, 4), Rhs(150, 100, 5), Rhs(200, 100, 5), Rhs(200, 100, 6),
        };

        private static HollowSectionSpec Shs(double b, double t) =>
            new($"SHS {b:0.##}x{b:0.##}x{t.ToString("0.##", CultureInfo.InvariantCulture)}", b, b, t);
        private static HollowSectionSpec Rhs(double h, double b, double t) =>
            new($"RHS {h:0.##}x{b:0.##}x{t.ToString("0.##", CultureInfo.InvariantCulture)}", b, h, t);

        /// <summary>Nhận "SHS 40x40x2.5", "Thép hộp RHS 80x40x3", "40x40x2" ... → quy cách (tự tính nếu không có trong bảng).</summary>
        public static HollowSectionSpec? ParseHollowSection(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var nums = ExtractNumbers(text);
            if (nums.Count < 2) return null;
            double a, b, t;
            if (nums.Count >= 3) { a = nums[0]; b = nums[1]; t = nums[2]; }
            else { a = nums[0]; b = nums[0]; t = nums[1]; }
            if (t <= 0 || t * 2 >= Math.Min(a, b)) return null;

            var hit = HollowSections.FirstOrDefault(s =>
                Math.Abs(s.H - a) < 0.01 && Math.Abs(s.B - b) < 0.01 && Math.Abs(s.T - t) < 0.01);
            if (hit != null) return hit;
            bool square = Math.Abs(a - b) < 1e-6;
            string code = $"{(square ? "SHS" : "RHS")} {a:0.##}x{b:0.##}x{t.ToString("0.##", CultureInfo.InvariantCulture)}";
            return new HollowSectionSpec(code, b, a, t);
        }

        // ---------------------------------------------------------------
        // NHÔM ĐỊNH HÌNH (hệ châu Âu)
        // ---------------------------------------------------------------
        public static readonly IReadOnlyList<AluProfileSpec> AluProfiles = new[]
        {
            new AluProfileSpec("2020", 20, 20, 6,  0.50, "T-nut M5 rãnh 6",  "Nắp bịt 20x20", "Ke góc 2020"),
            new AluProfileSpec("3030", 30, 30, 8,  0.90, "T-nut M6 rãnh 8",  "Nắp bịt 30x30", "Ke góc 3030"),
            new AluProfileSpec("4040", 40, 40, 8,  1.50, "T-nut M8 rãnh 8",  "Nắp bịt 40x40", "Ke góc 4040"),
            new AluProfileSpec("4080", 40, 80, 8,  2.80, "T-nut M8 rãnh 8",  "Nắp bịt 40x80", "Ke góc 4080"),
            new AluProfileSpec("4545", 45, 45, 10, 1.90, "T-nut M8 rãnh 10", "Nắp bịt 45x45", "Ke góc 4545"),
        };

        public static AluProfileSpec? FindAluProfile(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            return AluProfiles.FirstOrDefault(p => text.IndexOf(p.Code, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // ---------------------------------------------------------------
        // REN HỆ MÉT: BU LÔNG / ĐAI ỐC / VÒNG ĐỆM / LỖ THÔNG
        // ---------------------------------------------------------------
        public static readonly IReadOnlyList<MetricThreadSpec> MetricThreads = new[]
        {
            //                 d   P     s    k     dk    k912 s912 m     d1    d2  h    fine medium coarse
            new MetricThreadSpec(3,  0.5,  5.5, 2.0,  5.5,  3,   2.5, 2.4,  3.2,  7,  0.5, 3.2, 3.4,  3.6),
            new MetricThreadSpec(4,  0.7,  7,   2.8,  7,    4,   3,   3.2,  4.3,  9,  0.8, 4.3, 4.5,  4.8),
            new MetricThreadSpec(5,  0.8,  8,   3.5,  8.5,  5,   4,   4.0,  5.3,  10, 1.0, 5.3, 5.5,  5.8),
            new MetricThreadSpec(6,  1.0,  10,  4.0,  10,   6,   5,   5.0,  6.4,  12, 1.6, 6.4, 6.6,  7.0),
            new MetricThreadSpec(8,  1.25, 13,  5.3,  13,   8,   6,   6.5,  8.4,  16, 1.6, 8.4, 9.0,  10.0),
            new MetricThreadSpec(10, 1.5,  17,  6.4,  16,   10,  8,   8.0,  10.5, 20, 2.0, 10.5, 11.0, 12.0),
            new MetricThreadSpec(12, 1.75, 19,  7.5,  18,   12,  10,  10.0, 13.0, 24, 2.5, 13.0, 13.5, 14.5),
            new MetricThreadSpec(14, 2.0,  22,  8.8,  21,   14,  12,  11.0, 15.0, 28, 2.5, 15.0, 15.5, 16.5),
            new MetricThreadSpec(16, 2.0,  24,  10.0, 24,   16,  14,  13.0, 17.0, 30, 3.0, 17.0, 17.5, 18.5),
            new MetricThreadSpec(20, 2.5,  30,  12.5, 30,   20,  17,  16.0, 21.0, 37, 3.0, 21.0, 22.0, 24.0),
            new MetricThreadSpec(24, 3.0,  36,  15.0, 36,   24,  19,  19.0, 25.0, 44, 4.0, 25.0, 26.0, 28.0),
            new MetricThreadSpec(30, 3.5,  46,  18.7, 45,   30,  22,  24.0, 31.0, 56, 4.0, 31.0, 33.0, 35.0),
        };

        public static readonly IReadOnlyList<double> StandardBoltLengths = new double[]
        {
            6, 8, 10, 12, 16, 20, 25, 30, 35, 40, 45, 50, 55, 60, 65, 70, 75, 80, 90, 100,
            110, 120, 130, 140, 150, 160, 180, 200, 220, 240, 260, 280, 300
        };

        public static MetricThreadSpec? FindThread(int size) => MetricThreads.FirstOrDefault(t => t.Size == size);

        /// <summary>Nhận "M8", "M10x1.5", "Bu lông M12x40" → M size.</summary>
        public static MetricThreadSpec? ParseThread(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            int idx = text.IndexOf('M');
            if (idx < 0) idx = text.IndexOf('m');
            if (idx < 0) return null;
            var nums = ExtractNumbers(text.Substring(idx + 1));
            return nums.Count == 0 ? null : FindThread((int)Math.Round(nums[0]));
        }

        public static double ClearanceHole(MetricThreadSpec t, HoleFit fit = HoleFit.Medium) => fit switch
        {
            HoleFit.Fine => t.HoleFine,
            HoleFit.Coarse => t.HoleCoarse,
            _ => t.HoleMedium
        };

        /// <summary>
        /// Nhận diện cỡ ren từ đường kính lỗ đo được trên bản vẽ:
        /// khớp lỗ thông (ISO 273 fine..coarse) hoặc lỗ khoan taro (d − P).
        /// Một số đường kính trùng cả hai (vd Ø6.8 = lỗ thông M6 / mũi taro M8):
        /// mặc định ưu tiên lỗ thông, đặt <paramref name="preferTapped"/> = true khi biết là lỗ ren.
        /// </summary>
        public static MetricThreadSpec? MatchThreadFromHole(double holeDiaMm, out bool isTapped, bool preferTapped = false)
        {
            const double tol = 0.15;
            var clearance = MetricThreads.FirstOrDefault(t => holeDiaMm >= t.HoleFine - tol && holeDiaMm <= t.HoleCoarse + tol);
            var tapped = MetricThreads.FirstOrDefault(t => Math.Abs(holeDiaMm - t.TapDrill) <= 0.25);

            if (tapped != null && (preferTapped || clearance == null))
            {
                isTapped = true;
                return tapped;
            }

            isTapped = false;
            if (clearance != null) return clearance;
            // Lỗ vẽ bằng đúng đường kính danh nghĩa (M8 vẽ Ø8)
            return MetricThreads.FirstOrDefault(t => Math.Abs(holeDiaMm - t.Size) <= tol);
        }

        /// <summary>
        /// Chiều dài bu lông theo chiều dày kẹp (grip).
        /// Bu lông xuyên + đai ốc: L ≥ grip + vòng đệm + chiều cao đai ốc + 2 bước ren (phần ren lòi).
        /// Bắt vào lỗ taro (nutOnBlindThread=false, tappedDepth>0): L = grip + vòng đệm + chiều dài ăn ren.
        /// </summary>
        public static BoltLengthResult CalculateBoltLength(
            MetricThreadSpec t, double gripMm, int washerCount = 2, bool withNut = true,
            double tappedEngagementFactor = 1.0)
        {
            double washers = Math.Max(0, washerCount) * t.WasherH;
            double required = withNut
                ? gripMm + washers + t.NutM + 2.0 * t.Pitch
                : gripMm + washers + Math.Max(0.8, tappedEngagementFactor) * t.Size;

            double std = StandardBoltLengths.FirstOrDefault(l => l >= required - 1e-6);
            bool exceeds = std <= 0;
            if (exceeds) std = Math.Ceiling(required / 10.0) * 10.0;

            return new BoltLengthResult
            {
                GripMm = gripMm,
                RequiredMm = Math.Round(required, 2),
                StandardLengthMm = std,
                ExceedsCatalog = exceeds,
                Note = withNut
                    ? $"Kẹp {gripMm:0.#} + đệm {washers:0.#} + đai ốc {t.NutM:0.#} + lòi ren {2 * t.Pitch:0.#}"
                    : $"Kẹp {gripMm:0.#} + đệm {washers:0.#} + ăn ren {Math.Max(0.8, tappedEngagementFactor) * t.Size:0.#}"
            };
        }

        // ---------------------------------------------------------------
        // THEN BẰNG DIN 6885-1 (dạng A)
        // ---------------------------------------------------------------
        public static readonly IReadOnlyList<KeySpec> ParallelKeys = new[]
        {
            new KeySpec(6, 8, 2, 2, 1.2, 1.0),     new KeySpec(8, 10, 3, 3, 1.8, 1.4),
            new KeySpec(10, 12, 4, 4, 2.5, 1.8),   new KeySpec(12, 17, 5, 5, 3.0, 2.3),
            new KeySpec(17, 22, 6, 6, 3.5, 2.8),   new KeySpec(22, 30, 8, 7, 4.0, 3.3),
            new KeySpec(30, 38, 10, 8, 5.0, 3.3),  new KeySpec(38, 44, 12, 8, 5.0, 3.3),
            new KeySpec(44, 50, 14, 9, 5.5, 3.8),  new KeySpec(50, 58, 16, 10, 6.0, 4.3),
            new KeySpec(58, 65, 18, 11, 7.0, 4.4), new KeySpec(65, 75, 20, 12, 7.5, 4.9),
            new KeySpec(75, 85, 22, 14, 9.0, 5.4), new KeySpec(85, 95, 25, 14, 9.0, 5.4),
            new KeySpec(95, 110, 28, 16, 10.0, 6.4), new KeySpec(110, 130, 32, 18, 11.0, 7.4),
        };

        public static readonly IReadOnlyList<double> StandardKeyLengths = new double[]
        {
            6, 8, 10, 12, 14, 16, 18, 20, 22, 25, 28, 32, 36, 40, 45, 50, 56, 63, 70, 80, 90, 100, 110, 125, 140, 160, 180, 200
        };

        public static KeySpec? FindKeyForShaft(double shaftDia) =>
            ParallelKeys.FirstOrDefault(k => shaftDia > k.ShaftOver && shaftDia <= k.ShaftUpTo);

        /// <summary>Chiều dài then chuẩn ≤ chiều dài moay ơ − 2·b/2 (chừa hai đầu bo).</summary>
        public static double StandardKeyLength(double hubLengthMm)
        {
            double best = StandardKeyLengths[0];
            foreach (var l in StandardKeyLengths) if (l <= hubLengthMm) best = l;
            return best;
        }

        // ---------------------------------------------------------------
        // VÒNG PHE DIN 471 (trục) / DIN 472 (lỗ)
        // ---------------------------------------------------------------
        public static readonly IReadOnlyList<CirclipSpec> Circlips = new[]
        {
            new CirclipSpec("DIN 471", 10, 9.6, 1.1, 1.0),   new CirclipSpec("DIN 471", 12, 11.5, 1.1, 1.0),
            new CirclipSpec("DIN 471", 15, 14.3, 1.1, 1.0),  new CirclipSpec("DIN 471", 17, 16.2, 1.1, 1.0),
            new CirclipSpec("DIN 471", 20, 19.0, 1.3, 1.2),  new CirclipSpec("DIN 471", 25, 23.9, 1.3, 1.2),
            new CirclipSpec("DIN 471", 30, 28.6, 1.6, 1.5),  new CirclipSpec("DIN 471", 35, 33.0, 1.6, 1.5),
            new CirclipSpec("DIN 471", 40, 37.5, 1.85, 1.75), new CirclipSpec("DIN 471", 45, 42.5, 1.85, 1.75),
            new CirclipSpec("DIN 471", 50, 47.0, 2.15, 2.0), new CirclipSpec("DIN 471", 55, 52.0, 2.15, 2.0),
            new CirclipSpec("DIN 471", 60, 57.0, 2.15, 2.0),
            new CirclipSpec("DIN 472", 22, 23.0, 1.1, 1.0),  new CirclipSpec("DIN 472", 26, 27.2, 1.3, 1.2),
            new CirclipSpec("DIN 472", 28, 29.4, 1.3, 1.2),  new CirclipSpec("DIN 472", 32, 33.7, 1.3, 1.2),
            new CirclipSpec("DIN 472", 35, 37.0, 1.6, 1.5),  new CirclipSpec("DIN 472", 40, 42.5, 1.85, 1.75),
            new CirclipSpec("DIN 472", 42, 44.5, 1.85, 1.75), new CirclipSpec("DIN 472", 47, 49.5, 1.85, 1.75),
            new CirclipSpec("DIN 472", 52, 55.0, 2.15, 2.0), new CirclipSpec("DIN 472", 62, 65.0, 2.15, 2.0),
            new CirclipSpec("DIN 472", 72, 75.0, 2.65, 2.5), new CirclipSpec("DIN 472", 80, 83.5, 2.65, 2.5),
            new CirclipSpec("DIN 472", 90, 93.5, 3.15, 3.0),
        };

        /// <summary>Phe trục: chọn cỡ danh nghĩa gần nhất ≤ đường kính trục (cho phép lệch 0.5mm).</summary>
        public static CirclipSpec? FindShaftCirclip(double shaftDia) =>
            Circlips.Where(c => c.Standard == "DIN 471" && c.NominalD <= shaftDia + 0.5)
                    .OrderByDescending(c => c.NominalD).FirstOrDefault();

        public static CirclipSpec? FindBoreCirclip(double boreDia) =>
            Circlips.Where(c => c.Standard == "DIN 472" && c.NominalD >= boreDia - 0.5)
                    .OrderBy(c => c.NominalD).FirstOrDefault();

        // ---------------------------------------------------------------
        // Ổ BI CẦU 1 DÃY (ISO 15) — dãy 60xx / 62xx / 63xx
        // ---------------------------------------------------------------
        public static readonly IReadOnlyList<BearingSpec> Bearings = new[]
        {
            new BearingSpec("6000", 10, 26, 8),  new BearingSpec("6001", 12, 28, 8),  new BearingSpec("6002", 15, 32, 9),
            new BearingSpec("6003", 17, 35, 10), new BearingSpec("6004", 20, 42, 12), new BearingSpec("6005", 25, 47, 12),
            new BearingSpec("6006", 30, 55, 13), new BearingSpec("6007", 35, 62, 14), new BearingSpec("6008", 40, 68, 15),
            new BearingSpec("6009", 45, 75, 16), new BearingSpec("6010", 50, 80, 16),
            new BearingSpec("6200", 10, 30, 9),  new BearingSpec("6201", 12, 32, 10), new BearingSpec("6202", 15, 35, 11),
            new BearingSpec("6203", 17, 40, 12), new BearingSpec("6204", 20, 47, 14), new BearingSpec("6205", 25, 52, 15),
            new BearingSpec("6206", 30, 62, 16), new BearingSpec("6207", 35, 72, 17), new BearingSpec("6208", 40, 80, 18),
            new BearingSpec("6209", 45, 85, 19), new BearingSpec("6210", 50, 90, 20), new BearingSpec("6211", 55, 100, 21),
            new BearingSpec("6212", 60, 110, 22),
            new BearingSpec("6300", 10, 35, 11), new BearingSpec("6301", 12, 37, 12), new BearingSpec("6302", 15, 42, 13),
            new BearingSpec("6303", 17, 47, 14), new BearingSpec("6304", 20, 52, 15), new BearingSpec("6305", 25, 62, 17),
            new BearingSpec("6306", 30, 72, 19), new BearingSpec("6307", 35, 80, 21), new BearingSpec("6308", 40, 90, 23),
            new BearingSpec("6309", 45, 100, 25), new BearingSpec("6310", 50, 110, 27),
        };

        /// <summary>Chọn ổ bi theo đường kính ngõng trục; series "62" mặc định.</summary>
        public static BearingSpec? FindBearingForShaft(double shaftDia, string series = "62") =>
            Bearings.Where(b => b.Code.StartsWith(series, StringComparison.Ordinal) && Math.Abs(b.D - shaftDia) < 0.01).FirstOrDefault()
            ?? Bearings.Where(b => b.Code.StartsWith(series, StringComparison.Ordinal) && b.D <= shaftDia + 0.01)
                       .OrderByDescending(b => b.D).FirstOrDefault();

        public static BearingSpec? FindBearing(string? code) =>
            string.IsNullOrWhiteSpace(code) ? null :
            Bearings.FirstOrDefault(b => code.IndexOf(b.Code, StringComparison.OrdinalIgnoreCase) >= 0);

        // ---------------------------------------------------------------
        // ỐNG THÉP ASME B36.10M — SCH40
        // ---------------------------------------------------------------
        public static readonly IReadOnlyList<PipeSpec> Pipes = new[]
        {
            new PipeSpec(15, "1/2\"", 21.3, 2.77),   new PipeSpec(20, "3/4\"", 26.7, 2.87),
            new PipeSpec(25, "1\"", 33.4, 3.38),     new PipeSpec(32, "1-1/4\"", 42.2, 3.56),
            new PipeSpec(40, "1-1/2\"", 48.3, 3.68), new PipeSpec(50, "2\"", 60.3, 3.91),
            new PipeSpec(65, "2-1/2\"", 73.0, 5.16), new PipeSpec(80, "3\"", 88.9, 5.49),
            new PipeSpec(100, "4\"", 114.3, 6.02),   new PipeSpec(125, "5\"", 141.3, 6.55),
            new PipeSpec(150, "6\"", 168.3, 7.11),   new PipeSpec(200, "8\"", 219.1, 8.18),
            new PipeSpec(250, "10\"", 273.0, 9.27),  new PipeSpec(300, "12\"", 323.8, 10.31),
        };

        public static PipeSpec? FindPipe(int dn) => Pipes.FirstOrDefault(p => p.Dn == dn);

        /// <summary>Nhận "DN50", "DN 50 SCH40" → ống; hoặc đường kính ngoài đo được (±1mm).</summary>
        public static PipeSpec? ParsePipe(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            int idx = text.IndexOf("DN", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;
            var nums = ExtractNumbers(text.Substring(idx + 2));
            return nums.Count == 0 ? null : FindPipe((int)Math.Round(nums[0]));
        }

        public static PipeSpec? MatchPipeFromOuterDiameter(double od) =>
            Pipes.Where(p => Math.Abs(p.OuterD - od) <= 1.0).OrderBy(p => Math.Abs(p.OuterD - od)).FirstOrDefault();

        // ---------------------------------------------------------------
        // KIM LOẠI TẤM (DIN 6935 / INVENTOR SHEET METAL / SMACNA / ISO 2768-m)
        // ---------------------------------------------------------------
        public static readonly IReadOnlyList<SheetMetalRulesSpec> SheetMetalRules = new[]
        {
            new SheetMetalRulesSpec("SPCC",      0.8, 0.42, 2.5, 0.5),
            new SheetMetalRulesSpec("SS400",     1.0, 0.44, 2.5, 0.5),
            new SheetMetalRulesSpec("SUS304",    1.2, 0.45, 3.0, 0.6),
            new SheetMetalRulesSpec("SUS316",    1.3, 0.45, 3.0, 0.6),
            new SheetMetalRulesSpec("AL5052",    1.0, 0.43, 2.5, 0.5),
            new SheetMetalRulesSpec("AL6061-T6", 2.0, 0.44, 3.0, 0.8),
        };

        /// <summary>Bảng tôn mạ kẽm theo SMACNA (Section 1.2 Sheet Metal Work).</summary>
        public static readonly IReadOnlyList<SmacnaGaugeSpec> SmacnaGauges = new[]
        {
            new SmacnaGaugeSpec(26, 0.55, 300),
            new SmacnaGaugeSpec(24, 0.70, 750),
            new SmacnaGaugeSpec(22, 0.85, 1050),
            new SmacnaGaugeSpec(20, 1.00, 1350),
            new SmacnaGaugeSpec(18, 1.30, 2100),
            new SmacnaGaugeSpec(16, 1.60, 3000),
        };

        public static SheetMetalRulesSpec ResolveSheetMetalRule(string? material)
        {
            var mat = FindMaterial(material);
            string code = mat?.Code ?? "SS400";
            return SheetMetalRules.FirstOrDefault(r => r.MaterialCode.Equals(code, StringComparison.OrdinalIgnoreCase))
                   ?? SheetMetalRules[1]; // SS400
        }

        /// <summary>Tính rãnh thoát góc chấn (Bend Relief) & khe hở góc (Corner Seam) theo chuẩn Sheet Metal Inventor/DIN.</summary>
        public static BendReliefSpec CalculateBendRelief(double thicknessMm, double innerRadiusMm = 0)
        {
            double t = Math.Max(0.4, thicknessMm);
            double r = innerRadiusMm > 0 ? innerRadiusMm : t;
            double width = Math.Max(1.5, Math.Round(t, 2));
            double depth = Math.Round(t + r + 0.5, 2);
            double gap = t <= 2.0 ? 0.5 : t <= 4.0 ? 0.8 : 1.0;
            return new BendReliefSpec(width, depth, gap);
        }

        /// <summary>Dung sai chung kích thước dài theo ISO 2768-m (±mm).</summary>
        public static double Iso2768MediumLinearTolerance(double nominalMm) => nominalMm switch
        {
            <= 3.0 => 0.1,
            <= 6.0 => 0.1,
            <= 30.0 => 0.2,
            <= 120.0 => 0.3,
            <= 400.0 => 0.5,
            <= 1000.0 => 0.8,
            <= 2000.0 => 1.2,
            <= 4000.0 => 2.0,
            _ => 3.0
        };

        // ---------------------------------------------------------------
        private static List<double> ExtractNumbers(string text)
        {
            var list = new List<double>();
            var sb = new System.Text.StringBuilder();
            void Flush()
            {
                if (sb.Length == 0) return;
                if (double.TryParse(sb.ToString().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                    list.Add(v);
                sb.Clear();
            }
            foreach (char c in text)
            {
                if (char.IsDigit(c) || ((c == '.' || c == ',') && sb.Length > 0)) sb.Append(c);
                else Flush();
            }
            Flush();
            return list;
        }
    }
}
