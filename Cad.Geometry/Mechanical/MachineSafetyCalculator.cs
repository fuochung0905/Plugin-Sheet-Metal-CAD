using System;
using System.Collections.Generic;

namespace Cad.Geometry.Mechanical
{
    public enum GuardOpeningShape { Slot, Square, Round }

    public sealed class GuardOpeningResult
    {
        /// <summary>Khoảng cách an toàn tối thiểu từ lỗ mở tới vùng nguy hiểm (mm); null = lỗ quá lớn, cơ thể chui lọt.</summary>
        public double? RequiredDistanceMillimeters { get; init; }
        public string BodyPart { get; init; } = string.Empty;
        public bool? Passed { get; init; }
        public List<string> Notes { get; } = new();
    }

    /// <summary>
    /// Khoảng cách an toàn qua lỗ mở đều của tấm che/lưới (ISO 13857:2019, bảng 4 — người từ 14 tuổi):
    /// e = bề rộng khe / cạnh lỗ vuông / đường kính lỗ tròn.
    /// </summary>
    public static class MachineSafetyCalculator
    {
        // (e tối đa, bộ phận cơ thể, khe, vuông, tròn)
        private static readonly (double MaximumOpening, string BodyPart, double Slot, double Square, double Round)[] Iso13857Table4 =
        {
            (4, "Đầu ngón tay", 2, 2, 2),
            (6, "Đầu ngón tay", 10, 5, 5),
            (8, "Ngón tay tới đốt gốc", 20, 15, 5),
            (10, "Ngón tay tới đốt gốc", 80, 25, 20),
            (12, "Ngón tay tới đốt gốc", 100, 80, 80),
            (20, "Bàn tay tới cổ tay", 120, 120, 120),
            (30, "Bàn tay tới cổ tay", 850, 120, 120),
            (40, "Cánh tay tới vai", 850, 200, 120),
            (120, "Cánh tay tới vai", 850, 850, 850),
        };

        public static GuardOpeningResult CheckOpening(double openingMillimeters, GuardOpeningShape shape, double actualDistanceMillimeters = -1, double slotLengthMillimeters = 0)
        {
            foreach (var row in Iso13857Table4)
            {
                if (openingMillimeters > row.MaximumOpening) continue;
                double required = shape switch { GuardOpeningShape.Slot => row.Slot, GuardOpeningShape.Square => row.Square, _ => row.Round };
                var result = new GuardOpeningResult
                {
                    RequiredDistanceMillimeters = required,
                    BodyPart = row.BodyPart,
                    Passed = actualDistanceMillimeters < 0 ? null : actualDistanceMillimeters >= required
                };
                if (shape == GuardOpeningShape.Slot && openingMillimeters > 20 && openingMillimeters <= 30 && slotLengthMillimeters > 0 && slotLengthMillimeters <= 65)
                {
                    result = new GuardOpeningResult
                    {
                        RequiredDistanceMillimeters = 200, BodyPart = row.BodyPart,
                        Passed = actualDistanceMillimeters < 0 ? null : actualDistanceMillimeters >= 200
                    };
                    result.Notes.Add("Khe dài ≤ 65 mm: ngón cái chặn lại nên cho phép giảm còn 200 mm.");
                }
                return result;
            }
            var tooLarge = new GuardOpeningResult { BodyPart = "Cả cơ thể", Passed = false };
            tooLarge.Notes.Add("Lỗ mở > 120 mm: người có thể chui qua — không dùng khoảng cách an toàn mà phải che kín/khóa liên động.");
            return tooLarge;
        }

        /// <summary>Lỗ lớn nhất cho phép với khoảng cách sẵn có (để chọn lưới che).</summary>
        public static double MaximumOpeningForDistance(double availableDistanceMillimeters, GuardOpeningShape shape)
        {
            double allowed = 0;
            foreach (var row in Iso13857Table4)
            {
                double required = shape switch { GuardOpeningShape.Slot => row.Slot, GuardOpeningShape.Square => row.Square, _ => row.Round };
                if (required <= availableDistanceMillimeters) allowed = row.MaximumOpening;
            }
            return allowed;
        }

        /// <summary>Các phép biến đổi lấy mẫu chuyển động: tịnh tiến theo vector, hoặc quay quanh trục — dùng dựng vùng quét.</summary>
        public static List<double[]> LinearSweepSteps(RoutePoint travel, int stepCount)
        {
            var steps = new List<double[]>();
            int count = Math.Max(1, stepCount);
            for (int index = 1; index <= count; index++)
            {
                var matrix = AssemblyTransforms.Identity();
                matrix[3] = travel.X * index / count; matrix[7] = travel.Y * index / count; matrix[11] = travel.Z * index / count;
                steps.Add(matrix);
            }
            return steps;
        }

        public static List<double[]> RotarySweepSteps(RoutePoint pointOnAxis, RoutePoint unitAxis, double totalAngleDegrees, double maximumStepDegrees = 10)
        {
            int count = Math.Max(1, (int)Math.Ceiling(Math.Abs(totalAngleDegrees) / Math.Max(1, maximumStepDegrees)));
            var steps = new List<double[]>();
            for (int index = 1; index <= count; index++)
                steps.Add(AssemblyTransforms.RotationAboutAxis(pointOnAxis, unitAxis, totalAngleDegrees * index / count * Math.PI / 180));
            return steps;
        }
    }
}
