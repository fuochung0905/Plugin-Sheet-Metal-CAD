using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Cad.Geometry.Mechanical
{
    /// <summary>Miền dung sai của một chi tiết (µm, so với kích thước danh nghĩa).</summary>
    public sealed class ToleranceZone
    {
        public string Code { get; init; } = string.Empty;
        public double UpperDeviationMicrometers { get; init; }
        public double LowerDeviationMicrometers { get; init; }
        public string Format() =>
            $"{FormatDeviation(UpperDeviationMicrometers)}/{FormatDeviation(LowerDeviationMicrometers)}";

        private static string FormatDeviation(double micrometers) =>
            micrometers == 0 ? "0" : (micrometers / 1000.0).ToString("+0.000;-0.000", CultureInfo.InvariantCulture);
    }

    /// <summary>Kết quả tra kiểu lắp ISO 286 (hệ lỗ cơ bản).</summary>
    public sealed class FitCalculationResult
    {
        public string FitCode { get; init; } = string.Empty;
        public double NominalDiameterMillimeters { get; init; }
        public ToleranceZone Hole { get; init; } = new();
        public ToleranceZone Shaft { get; init; } = new();
        public double MaximumClearanceMicrometers => Hole.UpperDeviationMicrometers - Shaft.LowerDeviationMicrometers;
        /// <summary>Âm = độ dôi lớn nhất.</summary>
        public double MinimumClearanceMicrometers => Hole.LowerDeviationMicrometers - Shaft.UpperDeviationMicrometers;
        public string FitType => MinimumClearanceMicrometers >= 0 ? "Lắp lỏng"
                               : MaximumClearanceMicrometers <= 0 ? "Lắp chặt"
                               : "Lắp trung gian";
        public string Summary =>
            $"Ø{NominalDiameterMillimeters.ToString("0.###", CultureInfo.InvariantCulture)} {FitCode} — {FitType}: " +
            $"lỗ {Hole.Format()}, trục {Shaft.Format()} mm; khe hở {MinimumClearanceMicrometers:+0;-0;0}…{MaximumClearanceMicrometers:+0;-0;0} µm";
    }

    /// <summary>Gợi ý kiểu lắp theo ứng dụng thực tế trong chế tạo máy.</summary>
    public sealed record FitRecommendation(string Application, string FitCode, string Note);

    /// <summary>
    /// Tra dung sai ISO 286-1/-2 (kích thước 1–500 mm): cấp IT5–IT11, sai lệch cơ bản trục d e f g h js k m n p r s,
    /// lỗ F G H JS. Thuần .NET — dùng được ở mọi project.
    /// </summary>
    public static class Iso286FitCalculator
    {
        // Mốc kích thước chính (cận trên, mm)
        private static readonly double[] MainSizeSteps = { 3, 6, 10, 18, 30, 50, 80, 120, 180, 250, 315, 400, 500 };

        private static readonly Dictionary<int, double[]> StandardToleranceGrades = new()
        {
            [5] = new double[] { 4, 5, 6, 8, 9, 11, 13, 15, 18, 20, 23, 25, 27 },
            [6] = new double[] { 6, 8, 9, 11, 13, 16, 19, 22, 25, 29, 32, 36, 40 },
            [7] = new double[] { 10, 12, 15, 18, 21, 25, 30, 35, 40, 46, 52, 57, 63 },
            [8] = new double[] { 14, 18, 22, 27, 33, 39, 46, 54, 63, 72, 81, 89, 97 },
            [9] = new double[] { 25, 30, 36, 43, 52, 62, 74, 87, 100, 115, 130, 140, 155 },
            [10] = new double[] { 40, 48, 58, 70, 84, 100, 120, 140, 160, 185, 210, 230, 250 },
            [11] = new double[] { 60, 75, 90, 110, 130, 160, 190, 220, 250, 290, 320, 360, 400 },
        };

        // Sai lệch trên es của trục d…h (µm, âm)
        private static readonly Dictionary<char, double[]> ShaftUpperDeviations = new()
        {
            ['d'] = new double[] { -20, -30, -40, -50, -65, -80, -100, -120, -145, -170, -190, -210, -230 },
            ['e'] = new double[] { -14, -20, -25, -32, -40, -50, -60, -72, -85, -100, -110, -125, -135 },
            ['f'] = new double[] { -6, -10, -13, -16, -20, -25, -30, -36, -43, -50, -56, -62, -68 },
            ['g'] = new double[] { -2, -4, -5, -6, -7, -9, -10, -12, -14, -15, -17, -18, -20 },
            ['h'] = new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
        };

        // Sai lệch dưới ei của trục k…p (µm)
        private static readonly Dictionary<char, double[]> ShaftLowerDeviations = new()
        {
            ['k'] = new double[] { 0, 1, 1, 1, 2, 2, 2, 3, 3, 4, 4, 4, 5 },
            ['m'] = new double[] { 2, 4, 6, 7, 8, 9, 11, 13, 15, 17, 20, 21, 23 },
            ['n'] = new double[] { 4, 8, 10, 12, 15, 17, 20, 23, 27, 31, 34, 37, 40 },
            ['p'] = new double[] { 6, 12, 15, 18, 22, 26, 32, 37, 43, 50, 56, 62, 68 },
        };

        // r, s đổi theo mốc kích thước phụ
        private static readonly double[] SubSizeSteps = { 3, 6, 10, 18, 30, 50, 65, 80, 100, 120, 140, 160, 180, 200, 225, 250, 280, 315, 355, 400, 450, 500 };
        private static readonly double[] ShaftRLower = { 10, 15, 19, 23, 28, 34, 41, 43, 51, 54, 63, 65, 68, 77, 80, 84, 94, 98, 108, 114, 126, 132 };
        private static readonly double[] ShaftSLower = { 14, 19, 23, 28, 35, 43, 53, 59, 71, 79, 92, 100, 108, 122, 130, 140, 158, 170, 190, 208, 232, 252 };

        public static readonly IReadOnlyList<FitRecommendation> Recommendations = new[]
        {
            new FitRecommendation("Ổ lăn – trục quay, tải thường", "H7/k6", "Vòng trong quay cùng trục; gối đỡ H7 (vỏ cố định)."),
            new FitRecommendation("Ổ lăn – trục quay, tải nặng/va đập", "H7/m6", "Vòng trong chịu tải xoay; lắp ép nhẹ hoặc gia nhiệt ổ."),
            new FitRecommendation("Bánh răng/puly/khớp nối có then", "H7/k6", "Định tâm tốt, tháo được bằng cảo; mômen truyền qua then."),
            new FitRecommendation("Chốt định vị (dowel)", "H7/m6", "Ép vào một chi tiết, chi tiết kia dùng H7/h6 để tháo."),
            new FitRecommendation("Bạc ép vào thân", "H7/p6", "Lắp ép, không cần then; kiểm tra ứng suất thành mỏng."),
            new FitRecommendation("Mayơ ép truyền mômen không then", "H7/s6", "Ép nóng/ép nguội; tính độ dôi theo mômen."),
            new FitRecommendation("Trục quay chính xác trong bạc", "H7/g6", "Khe hở nhỏ, cần bôi trơn; dẫn hướng chính xác."),
            new FitRecommendation("Trục quay thông thường trong bạc", "H8/f7", "Khe hở bôi trơn thủy động, tốc độ trung bình."),
            new FitRecommendation("Lắp trượt định tâm, dễ tháo", "H7/h6", "Định tâm, trượt bằng tay khi có dầu."),
            new FitRecommendation("Lắp lỏng thô, kết cấu hàn/chốt bản lề", "H11/h11", "Khe hở lớn, chịu bẩn, không cần chính xác."),
        };

        /// <summary>Tra kiểu lắp dạng "H7/k6" hoặc "H8/f7".</summary>
        public static FitCalculationResult Calculate(double nominalDiameterMillimeters, string fitCode)
        {
            var parts = (fitCode ?? string.Empty).Replace(" ", string.Empty).Split('/');
            if (parts.Length != 2) throw new ArgumentException($"Kiểu lắp '{fitCode}' không đúng dạng Lỗ/Trục (vd H7/k6).");
            return new FitCalculationResult
            {
                FitCode = $"{parts[0]}/{parts[1]}",
                NominalDiameterMillimeters = nominalDiameterMillimeters,
                Hole = CalculateZone(nominalDiameterMillimeters, parts[0]),
                Shaft = CalculateZone(nominalDiameterMillimeters, parts[1])
            };
        }

        /// <summary>Miền dung sai một phía: chữ hoa = lỗ (F G H JS), chữ thường = trục (d…s).</summary>
        public static ToleranceZone CalculateZone(double nominalDiameterMillimeters, string zoneCode)
        {
            if (nominalDiameterMillimeters <= 0 || nominalDiameterMillimeters > 500)
                throw new ArgumentOutOfRangeException(nameof(nominalDiameterMillimeters), "ISO 286 trong bảng này: 0 < D ≤ 500 mm.");
            var match = Regex.Match(zoneCode ?? string.Empty, @"^([A-Za-z]{1,2})(\d{1,2})$");
            if (!match.Success) throw new ArgumentException($"Miền dung sai '{zoneCode}' không hợp lệ.");
            string letters = match.Groups[1].Value;
            int grade = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
            if (!StandardToleranceGrades.TryGetValue(grade, out var gradeTable))
                throw new ArgumentException($"Cấp IT{grade} chưa hỗ trợ (IT5–IT11).");

            int sizeIndex = FindSizeIndex(MainSizeSteps, nominalDiameterMillimeters);
            double toleranceWidth = gradeTable[sizeIndex];
            bool isHole = char.IsUpper(letters[0]);
            string lowerLetters = letters.ToLowerInvariant();

            double shaftUpper, shaftLower;
            if (lowerLetters == "js")
            {
                shaftUpper = toleranceWidth / 2; shaftLower = -toleranceWidth / 2;
            }
            else if (lowerLetters.Length == 1 && ShaftUpperDeviations.TryGetValue(lowerLetters[0], out var upperTable))
            {
                shaftUpper = upperTable[sizeIndex]; shaftLower = shaftUpper - toleranceWidth;
            }
            else if (!isHole && lowerLetters.Length == 1 && ShaftLowerDeviations.TryGetValue(lowerLetters[0], out var lowerTable))
            {
                double lowerDeviation = lowerTable[sizeIndex];
                if (lowerLetters[0] == 'k' && (grade < 4 || grade > 7)) lowerDeviation = 0; // k chỉ có ei > 0 với IT4–IT7
                shaftLower = lowerDeviation; shaftUpper = lowerDeviation + toleranceWidth;
            }
            else if (!isHole && (lowerLetters == "r" || lowerLetters == "s"))
            {
                int subIndex = FindSizeIndex(SubSizeSteps, nominalDiameterMillimeters);
                double lowerDeviation = lowerLetters == "r" ? ShaftRLower[subIndex] : ShaftSLower[subIndex];
                shaftLower = lowerDeviation; shaftUpper = lowerDeviation + toleranceWidth;
            }
            else
            {
                throw new ArgumentException($"Miền dung sai '{zoneCode}' chưa có trong bảng (lỗ: F G H JS; trục: d e f g h js k m n p r s).");
            }

            if (!isHole)
                return new ToleranceZone { Code = letters + grade, UpperDeviationMicrometers = shaftUpper, LowerDeviationMicrometers = shaftLower };

            // Lỗ F/G/H/JS: đối xứng qua đường không với trục cùng chữ (ES = -ei, EI = -es)
            return new ToleranceZone { Code = letters + grade, UpperDeviationMicrometers = -shaftLower, LowerDeviationMicrometers = -shaftUpper };
        }

        private static int FindSizeIndex(double[] sizeSteps, double nominalDiameterMillimeters)
        {
            for (int index = 0; index < sizeSteps.Length; index++)
                if (nominalDiameterMillimeters <= sizeSteps[index]) return index;
            return sizeSteps.Length - 1;
        }
    }
}
