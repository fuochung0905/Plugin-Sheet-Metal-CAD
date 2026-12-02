using System;
using System.Collections.Generic;
using System.Linq;

namespace Cad.Geometry.Mechanical
{
    /// <summary>Một chi tiết đóng góp khối lượng: thể tích + khối lượng riêng (hoặc khối lượng cho sẵn) + trọng tâm.</summary>
    public sealed class MassItem
    {
        public string Label { get; init; } = string.Empty;
        public string Material { get; init; } = string.Empty;
        /// <summary>Thể tích mm³ (0 nếu chỉ có khối lượng cho sẵn).</summary>
        public double VolumeMm3 { get; init; }
        public double DensityKgM3 { get; init; }
        /// <summary>Khối lượng cho sẵn (linh kiện mua ngoài không có khối 3D chính xác). Ưu tiên nếu &gt; 0.</summary>
        public double GivenMassKg { get; init; }
        public double Cx { get; init; }
        public double Cy { get; init; }
        public double Cz { get; init; }
        /// <summary>true nếu khối lượng riêng là giá trị mặc định (chi tiết chưa khai báo vật liệu).</summary>
        public bool DensityAssumed { get; init; }

        public double MassKg => GivenMassKg > 0 ? GivenMassKg : VolumeMm3 * 1e-9 * DensityKgM3;
    }

    public sealed class MaterialMassRow
    {
        public string Material { get; init; } = string.Empty;
        public int Count { get; init; }
        public double VolumeCm3 { get; init; }
        public double DensityKgM3 { get; init; }
        public double MassKg { get; init; }
        public double Percent { get; init; }
    }

    public sealed class MassSummary
    {
        public double TotalMassKg { get; init; }
        public double Cx { get; init; }
        public double Cy { get; init; }
        public double Cz { get; init; }
        public int ItemCount { get; init; }
        public int AssumedDensityCount { get; init; }
        public List<MaterialMassRow> ByMaterial { get; } = new();
        /// <summary>Tải trung bình mỗi điểm đỡ (kg) khi chia đều cho n chân/bánh xe — chỉ để ước lượng chọn chân/bánh xe.</summary>
        public double LoadPerSupportKg(int supports, double safetyFactor = 1.0) =>
            supports <= 0 ? 0 : TotalMassKg / supports * safetyFactor;
    }

    /// <summary>Cộng khối lượng & trọng tâm tổ hợp: CG = Σ mᵢ·cᵢ / Σ mᵢ (thuần .NET).</summary>
    public static class MassAggregator
    {
        public static MassSummary Aggregate(IEnumerable<MassItem> items)
        {
            var list = items.Where(i => i.MassKg > 0 && !double.IsNaN(i.MassKg)).ToList();
            double total = list.Sum(i => i.MassKg);
            double cx = 0, cy = 0, cz = 0;
            if (total > 0)
            {
                cx = list.Sum(i => i.MassKg * i.Cx) / total;
                cy = list.Sum(i => i.MassKg * i.Cy) / total;
                cz = list.Sum(i => i.MassKg * i.Cz) / total;
            }

            var summary = new MassSummary
            {
                TotalMassKg = Math.Round(total, 3),
                Cx = cx, Cy = cy, Cz = cz,
                ItemCount = list.Count,
                AssumedDensityCount = list.Count(i => i.DensityAssumed && i.GivenMassKg <= 0)
            };

            foreach (var g in list.GroupBy(i => string.IsNullOrWhiteSpace(i.Material) ? "(chưa khai báo)" : i.Material)
                                  .OrderByDescending(g => g.Sum(i => i.MassKg)))
            {
                double m = g.Sum(i => i.MassKg);
                summary.ByMaterial.Add(new MaterialMassRow
                {
                    Material = g.Key,
                    Count = g.Count(),
                    VolumeCm3 = Math.Round(g.Sum(i => i.VolumeMm3) / 1000.0, 2),
                    DensityKgM3 = g.Select(i => i.DensityKgM3).FirstOrDefault(d => d > 0),
                    MassKg = Math.Round(m, 3),
                    Percent = total > 0 ? Math.Round(m / total * 100.0, 1) : 0
                });
            }
            return summary;
        }
    }
}
