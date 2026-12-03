using System;
using System.Collections.Generic;
using System.Linq;

namespace Cad.Geometry.SheetMetal
{
    /// <summary>Đoạn của biên mặt cắt: thẳng (Bulge = 0) hoặc cung (Bulge = tan(góc quét/4), dương = ngược kim đồng hồ).</summary>
    public readonly record struct LoopSegment(double StartX, double StartY, double EndX, double EndY, double Bulge = 0)
    {
        public LoopSegment Reversed() => new(EndX, EndY, StartX, StartY, -Bulge);
        public double ChordLength => Math.Sqrt((EndX - StartX) * (EndX - StartX) + (EndY - StartY) * (EndY - StartY));
        public double Sweep => 4 * Math.Atan(Bulge);
        public double Radius => Math.Abs(Bulge) < 1e-12 ? 0 : ChordLength / (2 * Math.Sin(Math.Abs(Sweep) / 2));
        public double Length => Math.Abs(Bulge) < 1e-12 ? ChordLength : Radius * Math.Abs(Sweep);
    }

    public sealed class SectionProfileResult
    {
        /// <summary>Đường tâm chiều dày (polyline mở, có bulge) — đưa vào MultiBendUnfoldCalculator với Reference = Centerline.</summary>
        public List<ProfileVertex> Centerline { get; } = new();
        public double Thickness { get; set; }
        public List<string> Warnings { get; } = new();
        public bool Success => Centerline.Count >= 2;
    }

    /// <summary>
    /// Từ mặt cắt kín của chi tiết tôn chấn (khối 3D đùn theo bề rộng) suy ra đường tâm chiều dày:
    /// nối các đoạn thành vòng kín → tìm hai "nắp" (đoạn thẳng dài ≈ chiều dày ở hai đầu dải) → lấy một mép và dời vào giữa t/2.
    /// </summary>
    public static class SectionProfileExtractor
    {
        public static SectionProfileResult ExtractCenterline(IReadOnlyList<LoopSegment> segments, double tolerance = 0.01)
        {
            var result = new SectionProfileResult();
            var loop = JoinLoop(segments, tolerance, result.Warnings);
            if (loop == null) return result;

            // Chiều dày ước lượng từ diện tích & chu vi của dải mỏng: t² − (P/2)·t + A = 0
            double area = Math.Abs(SignedArea(loop)), perimeter = loop.Sum(segment => segment.Length);
            double discriminant = perimeter * perimeter / 4 - 4 * area;
            double estimatedThickness = discriminant > 0 ? (perimeter / 2 - Math.Sqrt(discriminant)) / 2 : 0;
            if (estimatedThickness <= 0)
            {
                result.Warnings.Add("Mặt cắt không phải dải tôn mỏng (không tìm được chiều dày).");
                return result;
            }

            // Hai nắp: đoạn thẳng dài ≈ t; chọn cặp chia vòng thành hai mép dài gần bằng nhau
            var capCandidates = Enumerable.Range(0, loop.Count)
                .Where(index => Math.Abs(loop[index].Bulge) < 1e-12 && Math.Abs(loop[index].ChordLength - estimatedThickness) <= 0.25 * estimatedThickness + tolerance)
                .ToList();
            (int First, int Second, double Score)? best = null;
            for (int firstIndex = 0; firstIndex < capCandidates.Count; firstIndex++)
                for (int secondIndex = firstIndex + 1; secondIndex < capCandidates.Count; secondIndex++)
                {
                    int capFirst = capCandidates[firstIndex], capSecond = capCandidates[secondIndex];
                    if (capSecond - capFirst < 2 || loop.Count - (capSecond - capFirst) < 2) continue;
                    double edgeLengthFirst = Enumerable.Range(capFirst + 1, capSecond - capFirst - 1).Sum(index => loop[index].Length);
                    double edgeLengthSecond = perimeter - edgeLengthFirst - loop[capFirst].Length - loop[capSecond].Length;
                    double score = Math.Abs(edgeLengthFirst - edgeLengthSecond) / Math.Max(edgeLengthFirst, edgeLengthSecond);
                    if (best == null || score < best.Value.Score) best = (capFirst, capSecond, score);
                }
            if (best == null || best.Value.Score > 0.35)
            {
                result.Warnings.Add("Không xác định được hai đầu dải tôn — mặt cắt có thể có cánh gấp mép kín hoặc không phải chi tiết chấn từ tấm.");
                return result;
            }

            var firstCap = loop[best.Value.First];
            var secondCap = loop[best.Value.Second];
            result.Thickness = (firstCap.ChordLength + secondCap.ChordLength) / 2;
            var edge = loop.Skip(best.Value.First + 1).Take(best.Value.Second - best.Value.First - 1).ToList();

            // Phía dời: từ đầu mép về đầu kia của nắp thứ nhất
            double towardOtherX = firstCap.StartX - firstCap.EndX, towardOtherY = firstCap.StartY - firstCap.EndY;
            var (tangentX, tangentY) = StartTangent(edge[0]);
            double side = (-tangentY * towardOtherX + tangentX * towardOtherY) >= 0 ? 1 : -1;   // pháp tuyến trái · hướng sang mép kia
            BuildOffsetChain(edge, side * result.Thickness / 2, tolerance, result);
            return result;
        }

        /// <summary>Nối các đoạn rời (thứ tự & chiều bất kỳ) thành một vòng kín.</summary>
        public static List<LoopSegment>? JoinLoop(IReadOnlyList<LoopSegment> segments, double tolerance, List<string> warnings)
        {
            var remaining = segments.Where(segment => segment.ChordLength > tolerance).ToList();
            if (remaining.Count < 3)
            {
                warnings.Add("Mặt cắt quá ít đoạn.");
                return null;
            }
            var loop = new List<LoopSegment> { remaining[0] };
            remaining.RemoveAt(0);
            while (remaining.Count > 0)
            {
                var tail = loop[loop.Count - 1];
                int nextIndex = remaining.FindIndex(segment => Near(segment.StartX, segment.StartY, tail.EndX, tail.EndY, tolerance));
                bool reverse = false;
                if (nextIndex < 0)
                {
                    nextIndex = remaining.FindIndex(segment => Near(segment.EndX, segment.EndY, tail.EndX, tail.EndY, tolerance));
                    reverse = true;
                }
                if (nextIndex < 0)
                {
                    warnings.Add($"Mặt cắt hở hoặc có nhiều vòng (còn {remaining.Count} đoạn không nối được) — chi tiết có lỗ khoét tại vị trí cắt?");
                    return null;
                }
                loop.Add(reverse ? remaining[nextIndex].Reversed() : remaining[nextIndex]);
                remaining.RemoveAt(nextIndex);
            }
            if (!Near(loop[0].StartX, loop[0].StartY, loop[loop.Count - 1].EndX, loop[loop.Count - 1].EndY, tolerance))
            {
                warnings.Add("Mặt cắt không khép kín.");
                return null;
            }
            return loop;
        }

        public static double SignedArea(IReadOnlyList<LoopSegment> loop)
        {
            double area = 0;
            foreach (var segment in loop)
            {
                area += (segment.StartX * segment.EndY - segment.EndX * segment.StartY) / 2;
                if (Math.Abs(segment.Bulge) > 1e-12)
                {
                    double sweep = segment.Sweep, radius = segment.Radius;
                    area += radius * radius / 2 * (sweep - Math.Sin(sweep));
                }
            }
            return area;
        }

        private static void BuildOffsetChain(List<LoopSegment> edge, double offset, double tolerance, SectionProfileResult result)
        {
            var offsetSegments = edge.Select(segment => OffsetSegment(segment, offset)).ToList();
            var first = offsetSegments[0];
            result.Centerline.Add(new ProfileVertex(first.StartX, first.StartY, first.Bulge));
            for (int index = 0; index < offsetSegments.Count - 1; index++)
            {
                var current = offsetSegments[index];
                var next = offsetSegments[index + 1];
                double jointX, jointY;
                if (Near(current.EndX, current.EndY, next.StartX, next.StartY, tolerance * 10))
                {
                    jointX = (current.EndX + next.StartX) / 2; jointY = (current.EndY + next.StartY) / 2;
                }
                else if (Math.Abs(current.Bulge) < 1e-12 && Math.Abs(next.Bulge) < 1e-12 &&
                         TryIntersectLines(current, next, out jointX, out jointY))
                {
                    // góc nhọn: giao hai đường đã dời
                }
                else
                {
                    jointX = (current.EndX + next.StartX) / 2; jointY = (current.EndY + next.StartY) / 2;
                    result.Warnings.Add("Góc nối thẳng–cung không tiếp tuyến — lấy điểm giữa (sai số nhỏ).");
                }
                result.Centerline.Add(new ProfileVertex(jointX, jointY, next.Bulge));
            }
            var last = offsetSegments[offsetSegments.Count - 1];
            result.Centerline.Add(new ProfileVertex(last.EndX, last.EndY, 0));
        }

        /// <summary>Dời đoạn sang trái một khoảng <paramref name="offset"/> (âm = sang phải).</summary>
        private static LoopSegment OffsetSegment(LoopSegment segment, double offset)
        {
            if (Math.Abs(segment.Bulge) < 1e-12)
            {
                double length = segment.ChordLength;
                double normalX = -(segment.EndY - segment.StartY) / length, normalY = (segment.EndX - segment.StartX) / length;
                return new LoopSegment(segment.StartX + normalX * offset, segment.StartY + normalY * offset,
                                       segment.EndX + normalX * offset, segment.EndY + normalY * offset, 0);
            }
            var (centerX, centerY) = ArcCenter(segment);
            double radius = segment.Radius;
            double newRadius = radius - Math.Sign(segment.Sweep) * offset;   // cung rẽ trái có tâm bên trái
            double scale = newRadius / radius;
            return new LoopSegment(centerX + (segment.StartX - centerX) * scale, centerY + (segment.StartY - centerY) * scale,
                                   centerX + (segment.EndX - centerX) * scale, centerY + (segment.EndY - centerY) * scale, segment.Bulge);
        }

        public static (double X, double Y) ArcCenter(LoopSegment segment)
        {
            double chordX = segment.EndX - segment.StartX, chordY = segment.EndY - segment.StartY;
            double chord = segment.ChordLength, sweep = segment.Sweep;
            double radius = segment.Radius;
            double midX = (segment.StartX + segment.EndX) / 2, midY = (segment.StartY + segment.EndY) / 2;
            double distanceToCenter = Math.Sqrt(Math.Max(0, radius * radius - chord * chord / 4));
            // Tâm nằm bên trái dây cung khi cung ngược kim đồng hồ (góc quét < 180°)
            double leftX = -chordY / chord, leftY = chordX / chord;
            double direction = Math.Sign(sweep) * (Math.Abs(sweep) <= Math.PI ? 1 : -1);
            return (midX + leftX * distanceToCenter * direction, midY + leftY * distanceToCenter * direction);
        }

        private static (double X, double Y) StartTangent(LoopSegment segment)
        {
            double length = segment.ChordLength;
            double directionX = (segment.EndX - segment.StartX) / length, directionY = (segment.EndY - segment.StartY) / length;
            if (Math.Abs(segment.Bulge) < 1e-12) return (directionX, directionY);
            double rotation = -segment.Sweep / 2;
            return (directionX * Math.Cos(rotation) - directionY * Math.Sin(rotation), directionX * Math.Sin(rotation) + directionY * Math.Cos(rotation));
        }

        private static bool TryIntersectLines(LoopSegment first, LoopSegment second, out double x, out double y)
        {
            double firstDirectionX = first.EndX - first.StartX, firstDirectionY = first.EndY - first.StartY;
            double secondDirectionX = second.EndX - second.StartX, secondDirectionY = second.EndY - second.StartY;
            double denominator = firstDirectionX * secondDirectionY - firstDirectionY * secondDirectionX;
            x = y = 0;
            if (Math.Abs(denominator) < 1e-12) return false;
            double parameter = ((second.StartX - first.StartX) * secondDirectionY - (second.StartY - first.StartY) * secondDirectionX) / denominator;
            x = first.StartX + firstDirectionX * parameter;
            y = first.StartY + firstDirectionY * parameter;
            return true;
        }

        private static bool Near(double firstX, double firstY, double secondX, double secondY, double tolerance) =>
            Math.Abs(firstX - secondX) <= tolerance && Math.Abs(firstY - secondY) <= tolerance;
    }
}
