using System;

namespace Cad.Contracts.Common
{
    /// <summary>
    /// Suy ra trạng thái "cần cập nhật" của chi tiết con từ dấu vị trí, KHÔNG ghi gì vào bản vẽ
    /// (nhờ vậy UNDO một lần là đủ, và UNDO việc dời cha tự động làm con hết "dirty").
    /// Con cần cập nhật khi: cha đã dời/xoay/đổi kích thước kể từ lần đồng bộ VÀ vị trí tương đối con–cha đã đổi
    /// (dời cả cha lẫn con cùng nhau thì không tính). Ma trận 4×4 dạng mảng 16 số, hàng trước (Matrix3d.ToArray()).
    /// </summary>
    public static class PartSyncEvaluator
    {
        public const double PositionTolerance = 0.01;      // mm
        public const double RotationTolerance = 1e-6;
        public const double SizeTolerance = 0.01;          // mm

        /// <summary>Trả về lý do cần cập nhật, hoặc null nếu con vẫn khớp cha (hoặc thiếu dữ liệu đồng bộ).</summary>
        public static string? Evaluate(
            double[] parentLiveFrame, double[] parentLiveSize,
            double[] parentFrameAtSync, double[] parentSizeAtSync,
            double[] childLiveFrame, double[] childFrameAtSync)
        {
            if (!IsMatrix(parentLiveFrame) || !IsMatrix(parentFrameAtSync) || !IsMatrix(childLiveFrame) || !IsMatrix(childFrameAtSync)) return null;

            bool parentMoved = !MatricesEqual(parentLiveFrame, parentFrameAtSync);
            bool parentResized = parentLiveSize.Length == 3 && parentSizeAtSync.Length == 3 &&
                                 (Math.Abs(parentLiveSize[0] - parentSizeAtSync[0]) > SizeTolerance ||
                                  Math.Abs(parentLiveSize[1] - parentSizeAtSync[1]) > SizeTolerance ||
                                  Math.Abs(parentLiveSize[2] - parentSizeAtSync[2]) > SizeTolerance);
            if (!parentMoved && !parentResized) return null;   // con tự dời = chủ ý của người dùng

            if (parentMoved)
            {
                // Con phải ở vị trí: (cha hiện tại · cha lúc đồng bộ⁻¹) · con lúc đồng bộ
                var expectedChild = Multiply(Multiply(parentLiveFrame, InvertAffine(parentFrameAtSync)), childFrameAtSync);
                if (!MatricesEqual(expectedChild, childLiveFrame)) return "cấu kiện cha đã dời/xoay";
            }
            return parentResized ? "cấu kiện cha đã đổi kích thước" : null;
        }

        public static bool IsMatrix(double[]? values) => values != null && values.Length == 16;

        public static bool MatricesEqual(double[] first, double[] second)
        {
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                    if (Math.Abs(first[row * 4 + column] - second[row * 4 + column]) > RotationTolerance) return false;
                if (Math.Abs(first[row * 4 + 3] - second[row * 4 + 3]) > PositionTolerance) return false;
            }
            return true;
        }

        public static double[] Multiply(double[] first, double[] second)
        {
            var result = new double[16];
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                {
                    double sum = 0;
                    for (int index = 0; index < 4; index++) sum += first[row * 4 + index] * second[index * 4 + column];
                    result[row * 4 + column] = sum;
                }
            return result;
        }

        /// <summary>Nghịch đảo ma trận affine (3×3 tổng quát + tịnh tiến).</summary>
        public static double[] InvertAffine(double[] matrix)
        {
            double a = matrix[0], b = matrix[1], c = matrix[2];
            double d = matrix[4], e = matrix[5], f = matrix[6];
            double g = matrix[8], h = matrix[9], i = matrix[10];
            double determinant = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
            if (Math.Abs(determinant) < 1e-12) throw new ArgumentException("Ma trận suy biến.");
            double inverseDeterminant = 1.0 / determinant;
            var linear = new[]
            {
                (e * i - f * h) * inverseDeterminant, (c * h - b * i) * inverseDeterminant, (b * f - c * e) * inverseDeterminant,
                (f * g - d * i) * inverseDeterminant, (a * i - c * g) * inverseDeterminant, (c * d - a * f) * inverseDeterminant,
                (d * h - e * g) * inverseDeterminant, (b * g - a * h) * inverseDeterminant, (a * e - b * d) * inverseDeterminant,
            };
            double translationX = matrix[3], translationY = matrix[7], translationZ = matrix[11];
            return new[]
            {
                linear[0], linear[1], linear[2], -(linear[0] * translationX + linear[1] * translationY + linear[2] * translationZ),
                linear[3], linear[4], linear[5], -(linear[3] * translationX + linear[4] * translationY + linear[5] * translationZ),
                linear[6], linear[7], linear[8], -(linear[6] * translationX + linear[7] * translationY + linear[8] * translationZ),
                0, 0, 0, 1
            };
        }
    }
}
