using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Cad.Geometry.Drafting
{
    public readonly record struct DimensionHole(double CenterX, double CenterY, double Diameter, string Label = "");
    public readonly record struct DimensionLine(double StartX, double StartY, double EndX, double EndY);

    public enum OrdinateSource { Edge, Hole, Bend, Feature }

    /// <summary>Một kích thước toạ độ (ordinate) tính từ góc chuẩn.</summary>
    public sealed class OrdinateValue
    {
        public double Value { get; init; }
        /// <summary>Toạ độ tuyệt đối của điểm được ghi (để đặt kích thước).</summary>
        public double FeatureX { get; init; }
        public double FeatureY { get; init; }
        public OrdinateSource Source { get; init; }
        /// <summary>Bậc so le của chân kích thước (0, 1, 2…) để chữ không đè nhau.</summary>
        public int StaggerLevel { get; set; }
    }

    /// <summary>Nhóm lỗ cùng đường kính: ký hiệu A, B, C… và số lượng.</summary>
    public sealed class HoleGroup
    {
        public string Tag { get; init; } = "A";
        public double Diameter { get; init; }
        public string Label { get; init; } = string.Empty;
        public List<DimensionHole> Holes { get; } = new();
        public string Callout => $"{Holes.Count}×Ø{Diameter.ToString("0.##", CultureInfo.InvariantCulture)}" +
                                 (string.IsNullOrEmpty(Label) ? string.Empty : $" ({Label})");
    }

    public sealed class FlatPatternDimensionPlan
    {
        public double DatumX { get; init; }
        public double DatumY { get; init; }
        public double Width { get; init; }
        public double Height { get; init; }
        public List<OrdinateValue> HorizontalOrdinates { get; } = new();
        public List<OrdinateValue> VerticalOrdinates { get; } = new();
        public List<HoleGroup> HoleGroups { get; } = new();
        /// <summary>Đường chấn xiên (không song song trục) — ghi chú riêng.</summary>
        public List<DimensionLine> SkewedBendLines { get; } = new();
        public List<string> Warnings { get; } = new();
    }

    /// <summary>
    /// Lập phương án ghi kích thước toạ độ cho phôi phẳng (tôn/laser): gốc chuẩn = góc dưới-trái biên ngoài,
    /// kích thước toạ độ theo X/Y cho tâm lỗ, đường chấn và mép; gộp toạ độ trùng; so le chữ khi quá sát; nhóm lỗ theo đường kính.
    /// </summary>
    public static class FlatPatternDimensionPlanner
    {
        public static FlatPatternDimensionPlan Plan(
            double minX, double minY, double maxX, double maxY,
            IReadOnlyList<DimensionHole> holes,
            IReadOnlyList<DimensionLine> bendLines,
            double mergeTolerance = 0.05,
            double minimumTextSpacing = 6.0)
        {
            var plan = new FlatPatternDimensionPlan { DatumX = minX, DatumY = minY, Width = maxX - minX, Height = maxY - minY };

            var horizontal = new List<OrdinateValue>
            {
                new() { Value = 0, FeatureX = minX, FeatureY = minY, Source = OrdinateSource.Edge },
                new() { Value = maxX - minX, FeatureX = maxX, FeatureY = minY, Source = OrdinateSource.Edge }
            };
            var vertical = new List<OrdinateValue>
            {
                new() { Value = 0, FeatureX = minX, FeatureY = minY, Source = OrdinateSource.Edge },
                new() { Value = maxY - minY, FeatureX = minX, FeatureY = maxY, Source = OrdinateSource.Edge }
            };

            foreach (var hole in holes)
            {
                horizontal.Add(new OrdinateValue { Value = hole.CenterX - minX, FeatureX = hole.CenterX, FeatureY = hole.CenterY, Source = OrdinateSource.Hole });
                vertical.Add(new OrdinateValue { Value = hole.CenterY - minY, FeatureX = hole.CenterX, FeatureY = hole.CenterY, Source = OrdinateSource.Hole });
            }

            foreach (var bend in bendLines)
            {
                double deltaX = bend.EndX - bend.StartX, deltaY = bend.EndY - bend.StartY;
                double length = Math.Sqrt(deltaX * deltaX + deltaY * deltaY);
                if (length < 1e-6) continue;
                if (Math.Abs(deltaX) / length < 1e-3)        // đường chấn đứng → toạ độ X
                    horizontal.Add(new OrdinateValue { Value = bend.StartX - minX, FeatureX = bend.StartX, FeatureY = Math.Min(bend.StartY, bend.EndY), Source = OrdinateSource.Bend });
                else if (Math.Abs(deltaY) / length < 1e-3)   // đường chấn ngang → toạ độ Y
                    vertical.Add(new OrdinateValue { Value = bend.StartY - minY, FeatureX = Math.Min(bend.StartX, bend.EndX), FeatureY = bend.StartY, Source = OrdinateSource.Bend });
                else
                    plan.SkewedBendLines.Add(bend);
            }

            plan.HorizontalOrdinates.AddRange(MergeAndStagger(horizontal, mergeTolerance, minimumTextSpacing));
            plan.VerticalOrdinates.AddRange(MergeAndStagger(vertical, mergeTolerance, minimumTextSpacing));

            // Nhóm lỗ theo đường kính (lớn trước): A, B, C…
            int groupIndex = 0;
            foreach (var group in holes.GroupBy(hole => (Math.Round(hole.Diameter / mergeTolerance) * mergeTolerance, hole.Label))
                                       .OrderByDescending(group => group.Key.Item1))
            {
                var holeGroup = new HoleGroup { Tag = TagFor(groupIndex++), Diameter = Math.Round(group.Key.Item1, 3), Label = group.Key.Label };
                holeGroup.Holes.AddRange(group.OrderBy(hole => hole.CenterY).ThenBy(hole => hole.CenterX));
                plan.HoleGroups.Add(holeGroup);
            }

            foreach (var hole in holes)
            {
                double clearance = Math.Min(Math.Min(hole.CenterX - minX, maxX - hole.CenterX), Math.Min(hole.CenterY - minY, maxY - hole.CenterY)) - hole.Diameter / 2;
                if (clearance < 0) plan.Warnings.Add($"Lỗ Ø{hole.Diameter:0.##} tại ({hole.CenterX - minX:0.#}; {hole.CenterY - minY:0.#}) cắt ra ngoài biên.");
            }
            return plan;
        }

        /// <summary>Gộp các toạ độ trùng (giữ ưu tiên Mép &gt; Chấn &gt; Lỗ), rồi so le khi hai giá trị liền nhau gần hơn khoảng cách chữ tối thiểu.</summary>
        private static IEnumerable<OrdinateValue> MergeAndStagger(List<OrdinateValue> values, double mergeTolerance, double minimumTextSpacing)
        {
            var merged = new List<OrdinateValue>();
            foreach (var value in values.OrderBy(value => value.Value).ThenBy(value => (int)value.Source))
            {
                if (merged.Count > 0 && Math.Abs(merged[merged.Count - 1].Value - value.Value) <= mergeTolerance) continue;
                merged.Add(value);
            }
            for (int index = 1; index < merged.Count; index++)
            {
                bool tooClose = merged[index].Value - merged[index - 1].Value < minimumTextSpacing;
                merged[index].StaggerLevel = tooClose ? (merged[index - 1].StaggerLevel + 1) % 3 : 0;
            }
            return merged;
        }

        private static string TagFor(int index)
        {
            string tag = string.Empty;
            index++;
            while (index > 0)
            {
                index--;
                tag = (char)('A' + index % 26) + tag;
                index /= 26;
            }
            return tag;
        }
    }
}
