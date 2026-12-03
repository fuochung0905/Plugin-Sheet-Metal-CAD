using System;
using System.Collections.Generic;
using System.Linq;

namespace Cad.Geometry.Mechanical
{
    /// <summary>Vector 3D tối giản cho tính toán thuần .NET.</summary>
    public readonly record struct RoutePoint(double X, double Y, double Z)
    {
        public static RoutePoint operator +(RoutePoint first, RoutePoint second) => new(first.X + second.X, first.Y + second.Y, first.Z + second.Z);
        public static RoutePoint operator -(RoutePoint first, RoutePoint second) => new(first.X - second.X, first.Y - second.Y, first.Z - second.Z);
        public static RoutePoint operator *(RoutePoint point, double factor) => new(point.X * factor, point.Y * factor, point.Z * factor);
        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public RoutePoint Normalized() { double length = Length; return length < 1e-12 ? this : this * (1.0 / length); }
        public double Dot(RoutePoint other) => X * other.X + Y * other.Y + Z * other.Z;
        public RoutePoint Cross(RoutePoint other) => new(Y * other.Z - Z * other.Y, Z * other.X - X * other.Z, X * other.Y - Y * other.X);
    }

    public sealed class PipeStraightSegment
    {
        public int Index { get; init; }
        public RoutePoint Start { get; init; }
        public RoutePoint End { get; init; }
        /// <summary>Chiều dài cắt ống (đã trừ khoảng tâm-đầu co và khe hàn).</summary>
        public double CutLengthMillimeters { get; init; }
    }

    public sealed class PipeElbowPlacement
    {
        public int Index { get; init; }
        public RoutePoint Corner { get; init; }
        public RoutePoint BendCenter { get; init; }
        public RoutePoint StartTangentPoint { get; init; }
        public RoutePoint EndTangentPoint { get; init; }
        public RoutePoint IncomingDirection { get; init; }
        /// <summary>Pháp tuyến mặt uốn (quay quanh trục này, theo chiều dương, từ điểm tiếp đầu tới điểm tiếp cuối).</summary>
        public RoutePoint BendAxis { get; init; }
        public double AngleDegrees { get; init; }
        public double BendRadiusMillimeters { get; init; }
        /// <summary>Khoảng tâm-đầu co (từ góc tuyến tới mặt hàn).</summary>
        public double CenterToEndMillimeters { get; init; }
        /// <summary>Co mua theo tiêu chuẩn: 90° hoặc 45°; góc khác phải cắt từ co 90°.</summary>
        public bool IsStandardAngle => Math.Abs(AngleDegrees - 90) < 0.5 || Math.Abs(AngleDegrees - 45) < 0.5;
    }

    public sealed class PipeRoutePlan
    {
        public PipeSpec Pipe { get; init; } = null!;
        public List<PipeStraightSegment> Segments { get; } = new();
        public List<PipeElbowPlacement> Elbows { get; } = new();
        public List<string> Warnings { get; } = new();
        public double TotalPipeLengthMillimeters => Segments.Sum(segment => segment.CutLengthMillimeters);
        public double TotalPipeMassKg => TotalPipeLengthMillimeters / 1000.0 * Pipe.MassKgPerM();
    }

    /// <summary>
    /// Tuyến ống hàn: đoạn thẳng + co hàn bán kính lớn (LR, ASME B16.9 — R = 1.5×NPS).
    /// Chiều dài cắt ống = khoảng cách hai góc tuyến − khoảng tâm-đầu co hai phía − khe hàn.
    /// </summary>
    public static class PipeRoutePlanner
    {
        // ASME B16.9 co LR 90°: khoảng tâm-đầu A (mm) theo DN
        private static readonly Dictionary<int, double> LongRadiusCenterToEnd = new()
        {
            [15] = 38.1, [20] = 38.1, [25] = 38.1, [32] = 47.8, [40] = 57.2, [50] = 76.2, [65] = 95.3,
            [80] = 114.3, [100] = 152.4, [125] = 190.5, [150] = 228.6, [200] = 304.8, [250] = 381.0, [300] = 457.2,
        };

        public static double LongRadiusBendRadius(PipeSpec pipe) =>
            LongRadiusCenterToEnd.TryGetValue(pipe.Dn, out double centerToEnd) ? centerToEnd : 1.5 * pipe.OuterD;

        public static PipeRoutePlan Plan(IReadOnlyList<RoutePoint> routePoints, PipeSpec pipe, double weldGapMillimeters = 0.0, double minimumStraightMillimeters = 50.0)
        {
            var plan = new PipeRoutePlan { Pipe = pipe };
            // Bỏ các điểm trùng nhau
            var points = new List<RoutePoint>();
            foreach (var point in routePoints)
                if (points.Count == 0 || (point - points[points.Count - 1]).Length > 1e-6) points.Add(point);
            if (points.Count < 2)
            {
                plan.Warnings.Add("Tuyến ống cần ít nhất 2 điểm khác nhau.");
                return plan;
            }

            double bendRadius = LongRadiusBendRadius(pipe);
            var centerToEndAtVertex = new double[points.Count];
            var elbowAtVertex = new PipeElbowPlacement?[points.Count];

            for (int vertexIndex = 1; vertexIndex < points.Count - 1; vertexIndex++)
            {
                var incoming = (points[vertexIndex] - points[vertexIndex - 1]).Normalized();
                var outgoing = (points[vertexIndex + 1] - points[vertexIndex]).Normalized();
                double cosine = Math.Max(-1.0, Math.Min(1.0, incoming.Dot(outgoing)));
                double angleRadians = Math.Acos(cosine);
                double angleDegrees = angleRadians * 180.0 / Math.PI;
                if (angleDegrees < 0.5) continue; // thẳng hàng — không cần co
                if (angleDegrees > 90.5)
                    plan.Warnings.Add($"Góc tại điểm {vertexIndex} là {angleDegrees:0.#}° > 90°: cần 2 co hoặc co 180° — kiểm tra lại tuyến.");

                double centerToEnd = bendRadius * Math.Tan(angleRadians / 2.0);
                var towardCenter = (outgoing - incoming * cosine).Normalized();
                var startTangentPoint = points[vertexIndex] - incoming * centerToEnd;
                var bendCenter = startTangentPoint + towardCenter * bendRadius;
                var elbow = new PipeElbowPlacement
                {
                    Index = plan.Elbows.Count + 1,
                    Corner = points[vertexIndex],
                    BendCenter = bendCenter,
                    StartTangentPoint = startTangentPoint,
                    EndTangentPoint = points[vertexIndex] + outgoing * centerToEnd,
                    IncomingDirection = incoming,
                    BendAxis = incoming.Cross(outgoing).Normalized(),
                    AngleDegrees = Math.Round(angleDegrees, 2),
                    BendRadiusMillimeters = bendRadius,
                    CenterToEndMillimeters = centerToEnd
                };
                if (!elbow.IsStandardAngle)
                    plan.Warnings.Add($"Co {elbow.Index}: {angleDegrees:0.#}° không phải góc tiêu chuẩn — cắt từ co 90° LR.");
                plan.Elbows.Add(elbow);
                elbowAtVertex[vertexIndex] = elbow;
                centerToEndAtVertex[vertexIndex] = centerToEnd;
            }

            for (int segmentIndex = 0; segmentIndex < points.Count - 1; segmentIndex++)
            {
                var direction = (points[segmentIndex + 1] - points[segmentIndex]).Normalized();
                var start = points[segmentIndex] + direction * centerToEndAtVertex[segmentIndex];
                var end = points[segmentIndex + 1] - direction * centerToEndAtVertex[segmentIndex + 1];
                int weldCount = (elbowAtVertex[segmentIndex] != null ? 1 : 0) + (elbowAtVertex[segmentIndex + 1] != null ? 1 : 0);
                double cutLength = (end - start).Length * Math.Sign((end - start).Dot(direction)) - weldCount * Math.Max(0, weldGapMillimeters);
                if (cutLength <= 0)
                {
                    plan.Warnings.Add($"Đoạn {segmentIndex + 1}: hai co chồng lên nhau (thiếu {-cutLength:0} mm) — kéo dài đoạn hoặc dùng co R nhỏ.");
                    continue;
                }
                if (cutLength < minimumStraightMillimeters && weldCount > 0)
                    plan.Warnings.Add($"Đoạn {segmentIndex + 1}: chỉ còn {cutLength:0} mm ống thẳng — khó hàn, cân nhắc hàn co trực tiếp vào co.");
                plan.Segments.Add(new PipeStraightSegment
                {
                    Index = plan.Segments.Count + 1,
                    Start = start,
                    End = end,
                    CutLengthMillimeters = Math.Round(cutLength, 1)
                });
            }
            return plan;
        }
    }
}
