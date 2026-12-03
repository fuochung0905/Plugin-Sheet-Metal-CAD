using System;
using System.Collections.Generic;
using Cad.Contracts.Common;

namespace Cad.Geometry.Mechanical
{
    /// <summary>
    /// Phép biến đổi cho lắp ráp (ma trận 4×4 hàng trước, 16 số — cùng quy ước Matrix3d.ToArray()):
    /// áp mặt vào mặt, đồng trục, đối xứng, mảng tròn/chữ nhật.
    /// </summary>
    public static class AssemblyTransforms
    {
        public static double[] Identity() => new double[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

        public static double[] FromFrame(RoutePoint origin, RoutePoint xAxis, RoutePoint yAxis, RoutePoint zAxis) => new[]
        {
            xAxis.X, yAxis.X, zAxis.X, origin.X,
            xAxis.Y, yAxis.Y, zAxis.Y, origin.Y,
            xAxis.Z, yAxis.Z, zAxis.Z, origin.Z,
            0, 0, 0, 1
        };

        public static RoutePoint Apply(double[] matrix, RoutePoint point) => new(
            matrix[0] * point.X + matrix[1] * point.Y + matrix[2] * point.Z + matrix[3],
            matrix[4] * point.X + matrix[5] * point.Y + matrix[6] * point.Z + matrix[7],
            matrix[8] * point.X + matrix[9] * point.Y + matrix[10] * point.Z + matrix[11]);

        public static RoutePoint ApplyToVector(double[] matrix, RoutePoint vector) => new(
            matrix[0] * vector.X + matrix[1] * vector.Y + matrix[2] * vector.Z,
            matrix[4] * vector.X + matrix[5] * vector.Y + matrix[6] * vector.Z,
            matrix[8] * vector.X + matrix[9] * vector.Y + matrix[10] * vector.Z);

        /// <summary>
        /// Áp mặt vào mặt: mặt của chi tiết di chuyển (3 điểm P) áp lên mặt đích (3 điểm Q), pháp tuyến ngược chiều nhau,
        /// cạnh P1→P2 song song cạnh Q1→Q2, cách mặt đích <paramref name="offset"/> theo pháp tuyến đích.
        /// <paramref name="flipMovingNormal"/> đảo phía khi 3 điểm chọn cho pháp tuyến hướng vào trong vật.
        /// </summary>
        public static double[] FaceToFace(RoutePoint movingFirst, RoutePoint movingSecond, RoutePoint movingThird,
            RoutePoint targetFirst, RoutePoint targetSecond, RoutePoint targetThird, double offset = 0, bool flipMovingNormal = false)
        {
            var movingX = (movingSecond - movingFirst).Normalized();
            var movingNormal = (movingSecond - movingFirst).Cross(movingThird - movingFirst).Normalized();
            if (movingNormal.Length < 0.5) throw new ArgumentException("Ba điểm trên mặt chi tiết di chuyển thẳng hàng.");
            if (flipMovingNormal) movingNormal = movingNormal * -1;
            var movingY = movingNormal.Cross(movingX);

            var targetX = (targetSecond - targetFirst).Normalized();
            var targetNormal = (targetSecond - targetFirst).Cross(targetThird - targetFirst).Normalized();
            if (targetNormal.Length < 0.5) throw new ArgumentException("Ba điểm trên mặt đích thẳng hàng.");
            var placedNormal = targetNormal * -1;
            var placedY = placedNormal.Cross(targetX);

            var movingFrame = FromFrame(movingFirst, movingX, movingY, movingNormal);
            var placedFrame = FromFrame(targetFirst + targetNormal * offset, targetX, placedY, placedNormal);
            return PartSyncEvaluator.Multiply(placedFrame, PartSyncEvaluator.InvertAffine(movingFrame));
        }

        /// <summary>Đồng trục: trục A1→A2 của chi tiết di chuyển trùng trục B1→B2 của đích, A1 tới B1 (+ dời dọc trục).</summary>
        public static double[] Coaxial(RoutePoint movingFirst, RoutePoint movingSecond, RoutePoint targetFirst, RoutePoint targetSecond,
            double axialOffset = 0, bool reverse = false)
        {
            var movingAxis = (movingSecond - movingFirst).Normalized();
            var targetAxis = (targetSecond - targetFirst).Normalized();
            if (movingAxis.Length < 0.5 || targetAxis.Length < 0.5) throw new ArgumentException("Hai điểm trục trùng nhau.");
            if (reverse) targetAxis = targetAxis * -1;
            var rotation = RotationBetween(movingAxis, targetAxis);
            var rotatedStart = Apply(rotation, movingFirst);
            var destination = targetFirst + targetAxis * axialOffset;
            var translation = destination - rotatedStart;
            rotation[3] += translation.X; rotation[7] += translation.Y; rotation[11] += translation.Z;
            return rotation;
        }

        /// <summary>Phép quay nhỏ nhất đưa hướng <paramref name="from"/> về <paramref name="to"/> (Rodrigues), quanh gốc toạ độ.</summary>
        public static double[] RotationBetween(RoutePoint from, RoutePoint to)
        {
            var axis = from.Cross(to);
            double sine = axis.Length, cosine = Math.Max(-1, Math.Min(1, from.Dot(to)));
            if (sine < 1e-12)
            {
                if (cosine > 0) return Identity();
                // ngược chiều: quay 180° quanh một trục vuông góc bất kỳ
                var perpendicular = Math.Abs(from.X) < 0.9 ? new RoutePoint(1, 0, 0).Cross(from) : new RoutePoint(0, 1, 0).Cross(from);
                return RotationAboutAxis(new RoutePoint(0, 0, 0), perpendicular.Normalized(), Math.PI);
            }
            return RotationAboutAxis(new RoutePoint(0, 0, 0), axis * (1 / sine), Math.Atan2(sine, cosine));
        }

        public static double[] RotationAboutAxis(RoutePoint pointOnAxis, RoutePoint unitAxis, double angleRadians)
        {
            double cosine = Math.Cos(angleRadians), sine = Math.Sin(angleRadians), oneMinusCosine = 1 - cosine;
            double x = unitAxis.X, y = unitAxis.Y, z = unitAxis.Z;
            var matrix = new[]
            {
                cosine + x * x * oneMinusCosine, x * y * oneMinusCosine - z * sine, x * z * oneMinusCosine + y * sine, 0,
                y * x * oneMinusCosine + z * sine, cosine + y * y * oneMinusCosine, y * z * oneMinusCosine - x * sine, 0,
                z * x * oneMinusCosine - y * sine, z * y * oneMinusCosine + x * sine, cosine + z * z * oneMinusCosine, 0,
                0, 0, 0, 1
            };
            var rotatedPoint = Apply(matrix, pointOnAxis);
            matrix[3] = pointOnAxis.X - rotatedPoint.X; matrix[7] = pointOnAxis.Y - rotatedPoint.Y; matrix[11] = pointOnAxis.Z - rotatedPoint.Z;
            return matrix;
        }

        /// <summary>Phép đối xứng qua mặt phẳng (điểm, pháp tuyến đơn vị) — định thức −1.</summary>
        public static double[] Reflection(RoutePoint pointOnPlane, RoutePoint unitNormal)
        {
            double x = unitNormal.X, y = unitNormal.Y, z = unitNormal.Z;
            var matrix = new[]
            {
                1 - 2 * x * x, -2 * x * y, -2 * x * z, 0,
                -2 * y * x, 1 - 2 * y * y, -2 * y * z, 0,
                -2 * z * x, -2 * z * y, 1 - 2 * z * z, 0,
                0, 0, 0, 1
            };
            double distance = 2 * pointOnPlane.Dot(unitNormal);
            matrix[3] = x * distance; matrix[7] = y * distance; matrix[11] = z * distance;
            return matrix;
        }

        /// <summary>
        /// Đối xứng chi tiết dạng block mà KHÔNG lật ren: R · M · S, S = đối xứng trục Y cục bộ của block
        /// (bu lông/linh kiện tròn xoay quanh trục X hoặc Z của block nên hình không đổi) → định thức +1, vẫn là ren phải.
        /// </summary>
        public static double[] MirrorKeepingHandedness(double[] reflection, double[] blockTransform)
        {
            var localFlip = new double[] { 1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
            return PartSyncEvaluator.Multiply(PartSyncEvaluator.Multiply(reflection, blockTransform), localFlip);
        }

        /// <summary>Mảng tròn: n vị trí quanh trục, chia đều góc tổng (360° = khép kín, không trùng vị trí đầu).</summary>
        public static List<double[]> PolarArray(RoutePoint center, RoutePoint unitAxis, int count, double totalAngleDegrees)
        {
            var transforms = new List<double[]>();
            if (count < 2) return transforms;
            bool fullCircle = Math.Abs(Math.Abs(totalAngleDegrees) - 360) < 1e-6;
            double step = totalAngleDegrees / (fullCircle ? count : count - 1) * Math.PI / 180;
            for (int index = 1; index < count; index++) transforms.Add(RotationAboutAxis(center, unitAxis, step * index));
            return transforms;
        }

        /// <summary>Mảng chữ nhật theo hai hướng (bỏ vị trí gốc 0,0).</summary>
        public static List<double[]> RectangularArray(RoutePoint firstDirection, int firstCount, double firstSpacing,
            RoutePoint secondDirection, int secondCount, double secondSpacing)
        {
            var transforms = new List<double[]>();
            for (int row = 0; row < Math.Max(1, secondCount); row++)
                for (int column = 0; column < Math.Max(1, firstCount); column++)
                {
                    if (row == 0 && column == 0) continue;
                    var shift = firstDirection.Normalized() * (column * firstSpacing) + secondDirection.Normalized() * (row * secondSpacing);
                    var matrix = Identity();
                    matrix[3] = shift.X; matrix[7] = shift.Y; matrix[11] = shift.Z;
                    transforms.Add(matrix);
                }
            return transforms;
        }
    }
}
