using System;
using System.Collections.Generic;
using System.Linq;

namespace Cad.Geometry.SheetMetal
{
    /// <summary>Biên dạng được vẽ/ghi kích thước theo mặt nào của tôn.</summary>
    public enum DimensionReference
    {
        /// <summary>Kích thước ngoài (phổ biến trên bản vẽ xưởng).</summary>
        Outside,
        /// <summary>Kích thước trong.</summary>
        Inside,
        /// <summary>Đường tâm chiều dày.</summary>
        Centerline
    }

    public readonly record struct ProfileVertex(double X, double Y, double Bulge = 0);

    public sealed class UnfoldInput
    {
        /// <summary>Đỉnh polyline biên dạng (mở). Bulge ≠ 0 trên đỉnh i nghĩa là đoạn i→i+1 là cung (góc bo thật).</summary>
        public IReadOnlyList<ProfileVertex> Vertices { get; init; } = Array.Empty<ProfileVertex>();
        public double Thickness { get; init; } = 2.0;
        /// <summary>Bán kính chấn trong (dùng cho góc nhọn; góc bo cung lấy theo bán kính cung).</summary>
        public double InnerRadius { get; init; } = 2.0;
        public DimensionReference Reference { get; init; } = DimensionReference.Outside;
        /// <summary>null = tính theo DIN 6935 từ R/T.</summary>
        public double? KFactor { get; init; }
        /// <summary>Bề rộng khuôn V (mm) để kiểm tra cánh tối thiểu; 0 = tự lấy 8·T.</summary>
        public double DieOpeningV { get; init; }
    }

    public sealed class BendInfo
    {
        public int Index { get; init; }
        /// <summary>Góc chấn (góc lệch, 0..180), dấu + = chấn lên (trái chiều kim đồng hồ), − = xuống.</summary>
        public double AngleDeg { get; init; }
        public double InnerRadius { get; init; }
        public double KFactor { get; init; }
        public double BendAllowance { get; init; }
        public double BendDeduction { get; init; }
        /// <summary>Vị trí đường chấn (giữa vùng uốn) tính từ đầu phôi.</summary>
        public double LinePosition { get; init; }
        public double ZoneStart { get; init; }
        public double ZoneEnd { get; init; }
        public bool FromArc { get; init; }
        public string Direction => AngleDeg >= 0 ? "LÊN" : "XUỐNG";
        /// <summary>Góc trong giữa hai cánh sau khi chấn (90° chấn → 90°; 135° lệch → 45°).</summary>
        public double IncludedAngleDeg => 180.0 - Math.Abs(AngleDeg);
    }

    public sealed class UnfoldOutput
    {
        public double FlatLength { get; set; }
        public List<BendInfo> Bends { get; } = new();
        /// <summary>Phần phẳng của từng cánh (sau khi trừ vùng uốn).</summary>
        public List<double> FlatFlanges { get; } = new();
        public List<string> Warnings { get; } = new();
        public int BendCount => Bends.Count;
    }

    /// <summary>
    /// Trải phẳng chi tiết chấn nhiều đường chấn (thuần .NET).
    /// BA = θ·(Ri + K·T); góc nhọn: trừ setback theo mặt ghi kích thước; góc bo cung: đoạn thẳng tiếp tuyến giữ nguyên.
    /// K theo DIN 6935: k = 0.65 + 0.5·log10(R/T) (R/T &lt; 5), K-factor = k/2; R/T ≥ 5 → K = 0.5.
    /// </summary>
    public static class MultiBendUnfoldCalculator
    {
        private const double MinBendDeg = 0.5;

        public static double KFactorDin6935(double innerRadius, double thickness)
        {
            if (thickness <= 0) return 0.44;
            double ratio = Math.Max(0.1, innerRadius / thickness);
            if (ratio >= 5.0) return 0.5;
            double k = 0.65 + 0.5 * Math.Log10(ratio);
            return Math.Clamp(k / 2.0, 0.2, 0.5);
        }

        public static UnfoldOutput Unfold(UnfoldInput input)
        {
            var output = new UnfoldOutput();
            double T = input.Thickness;
            if (T <= 0) { output.Warnings.Add("Chiều dày phải > 0."); return output; }

            var v = RemoveDuplicates(input.Vertices);
            if (v.Count < 2) { output.Warnings.Add("Biên dạng cần ít nhất 2 đỉnh."); return output; }

            // --- 1. Tách thành chuỗi phần tử: đoạn thẳng (độ dài, hướng) và cung (bán kính, góc có dấu)
            var elements = new List<Element>();
            for (int i = 0; i < v.Count - 1; i++)
            {
                var a = v[i]; var b = v[i + 1];
                double dx = b.X - a.X, dy = b.Y - a.Y, chord = Math.Sqrt(dx * dx + dy * dy);
                if (chord < 1e-9) continue;
                if (Math.Abs(a.Bulge) > 1e-9)
                {
                    double sweep = 4.0 * Math.Atan(a.Bulge); // có dấu: + ngược kim đồng hồ
                    double radius = chord / (2.0 * Math.Sin(Math.Abs(sweep) / 2.0));
                    elements.Add(Element.Arc(radius, sweep));
                }
                else
                {
                    elements.Add(Element.Line(chord, Math.Atan2(dy, dx)));
                }
            }

            // --- 2. Duyệt: thẳng–thẳng liền nhau = góc nhọn (chấn với R mặc định); cung = chấn với bán kính cung
            double refOffset = input.Reference switch
            {
                DimensionReference.Outside => T,
                DimensionReference.Centerline => T / 2.0,
                _ => 0.0
            };

            // Mỗi cánh: tổng chiều dài thẳng (theo mặt ghi kích thước) + setback phải trừ ở hai đầu
            var straight = new List<double> { 0 };
            var cuts = new List<(double Left, double Right)> { (0, 0) };
            var bends = new List<(double AngleRad, double Ri, bool Arc)>();
            double? lastDir = null;

            foreach (var el in elements)
            {
                if (el.IsArc)
                {
                    double ri = el.Radius - refOffset; // bán kính trong
                    if (ri < 0)
                    {
                        output.Warnings.Add($"Cung R{el.Radius:0.##} nhỏ hơn chiều dày theo mặt ghi kích thước — lấy R trong = 0.");
                        ri = 0;
                    }
                    bends.Add((el.Sweep, ri, true));
                    straight.Add(0);
                    cuts.Add((0, 0));
                    lastDir = null; // đoạn thẳng kế tiếp tiếp tuyến với cung
                    continue;
                }

                if (lastDir.HasValue)
                {
                    double turn = NormalizeAngle(el.Direction - lastDir.Value);
                    if (Math.Abs(turn) * 180 / Math.PI >= MinBendDeg)
                    {
                        if (Math.Abs(turn) > Math.PI - 1e-3)
                            output.Warnings.Add("Gấp mép 180° (hem) chưa hỗ trợ với góc nhọn — hãy vẽ mép gấp bằng cung bo.");
                        double sb = (input.InnerRadius + refOffset) * Math.Tan(Math.Min(Math.Abs(turn), Math.PI * 0.999) / 2.0);
                        cuts[^1] = (cuts[^1].Left, sb);
                        bends.Add((turn, input.InnerRadius, false));
                        straight.Add(0);
                        cuts.Add((sb, 0));
                    }
                }
                straight[^1] += el.Length; // đoạn thẳng hàng (< 0.5°) được gộp vào cùng cánh
                lastDir = el.Direction;
            }

            // --- 3. Tính vùng uốn & vị trí đường chấn
            double pos = 0;
            for (int i = 0; i < straight.Count; i++)
            {
                double flat = straight[i] - cuts[i].Left - cuts[i].Right;
                output.FlatFlanges.Add(Math.Round(flat, 3));
                if (flat < -1e-6) output.Warnings.Add($"Cánh #{i + 1} âm ({flat:0.##} mm): góc/bán kính quá lớn so với cánh.");
                pos += Math.Max(0, flat);

                if (i < bends.Count)
                {
                    var (ang, ri, isArc) = bends[i];
                    double K = input.KFactor ?? KFactorDin6935(ri, T);
                    double theta = Math.Abs(ang);
                    double ba = theta * (ri + K * T);
                    double ossb = (ri + T) * Math.Tan(Math.Min(theta, Math.PI * 0.999) / 2.0);
                    output.Bends.Add(new BendInfo
                    {
                        Index = i + 1,
                        AngleDeg = Math.Round(ang * 180 / Math.PI, 3),
                        InnerRadius = ri,
                        KFactor = Math.Round(K, 4),
                        BendAllowance = Math.Round(ba, 4),
                        BendDeduction = Math.Round(2 * ossb - ba, 4),
                        ZoneStart = Math.Round(pos, 4),
                        LinePosition = Math.Round(pos + ba / 2, 4),
                        ZoneEnd = Math.Round(pos + ba, 4),
                        FromArc = isArc
                    });
                    pos += ba;
                }
            }
            output.FlatLength = Math.Round(pos, 3);

            // --- 4. Kiểm tra cánh tối thiểu (khuôn V)
            double V = input.DieOpeningV > 0 ? input.DieOpeningV : 8 * T;
            for (int i = 0; i < output.FlatFlanges.Count; i++)
            {
                bool hasBend = i > 0 || output.Bends.Count > 0;
                double minFlange = V / 2.0 + T; // phần phẳng cần đặt trên vai khuôn
                if (hasBend && output.FlatFlanges[i] > 0 && output.FlatFlanges[i] < minFlange * 0.7)
                    output.Warnings.Add($"Cánh #{i + 1} phẳng {output.FlatFlanges[i]:0.#} mm < ~{minFlange * 0.7:0.#} mm (khuôn V{V:0}) — có thể không chấn được.");
            }
            return output;
        }

        private static List<ProfileVertex> RemoveDuplicates(IReadOnlyList<ProfileVertex> src)
        {
            var list = new List<ProfileVertex>();
            foreach (var p in src)
            {
                if (list.Count > 0)
                {
                    var q = list[^1];
                    if (Math.Abs(p.X - q.X) < 1e-9 && Math.Abs(p.Y - q.Y) < 1e-9) { list[^1] = q with { Bulge = p.Bulge }; continue; }
                }
                list.Add(p);
            }
            return list;
        }

        private static double NormalizeAngle(double a)
        {
            while (a > Math.PI) a -= 2 * Math.PI;
            while (a < -Math.PI) a += 2 * Math.PI;
            return a;
        }

        private readonly struct Element
        {
            public bool IsArc { get; }
            public double Length { get; }
            public double Direction { get; }
            public double Radius { get; }
            public double Sweep { get; }
            private Element(bool arc, double len, double dir, double r, double sw) { IsArc = arc; Length = len; Direction = dir; Radius = r; Sweep = sw; }
            public static Element Line(double len, double dir) => new(false, len, dir, 0, 0);
            public static Element Arc(double r, double sweep) => new(true, 0, 0, r, sweep);
        }
    }
}
