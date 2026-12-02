using System;
using System.Collections.Generic;
using System.Linq;

namespace Cad.Geometry.Mechanical
{
    public enum BoltHeadKind { Hex, Socket }
    public enum FastenerKind { Bolt, Nut, Washer }
    public enum HoleKind { Clearance, Tapped, Counterbore }

    /// <summary>Thông số khoan một lỗ theo cỡ ren.</summary>
    public sealed class HoleSpec
    {
        public MetricThreadSpec Thread { get; init; } = null!;
        public HoleKind Kind { get; init; }
        public double DrillDiameter { get; init; }
        public double CounterboreDiameter { get; init; }
        public double CounterboreDepth { get; init; }
        public string Label { get; init; } = string.Empty;
    }

    /// <summary>Một chi tiết trong cụm bu lông, vị trí theo trục lỗ (t = 0 tại mặt vào, t &gt; 0 hướng ra ngoài phía đầu bu lông).</summary>
    public sealed class FastenerComponent
    {
        public FastenerKind Kind { get; init; }
        public string Spec { get; init; } = string.Empty;
        public string Standard { get; init; } = string.Empty;
        public string Material { get; init; } = string.Empty;
        public double TStart { get; init; }   // đầu thấp (âm = trong vật liệu)
        public double TEnd { get; init; }     // đầu cao
        // Kích thước hình học
        public double HexAcrossFlats { get; init; }   // s (đầu/đai ốc lục giác), 0 nếu tròn
        public double OuterDiameter { get; init; }    // đầu trụ (DIN 912) hoặc vòng đệm d2
        public double InnerDiameter { get; init; }    // lỗ đai ốc / vòng đệm d1
        public double HeadHeight { get; init; }       // k
        public double ShankDiameter { get; init; }
        public double ShankLength { get; init; }
        public double MassKg { get; init; }
    }

    public sealed class FastenerStack
    {
        public MetricThreadSpec Thread { get; init; } = null!;
        public BoltLengthResult Length { get; init; } = new();
        public List<FastenerComponent> Components { get; } = new();
        public List<string> Warnings { get; } = new();
        public string Summary => string.Join(" + ", Components.Select(c => c.Spec));
    }

    public sealed class FastenerOptions
    {
        public BoltHeadKind Head { get; init; } = BoltHeadKind.Hex;
        /// <summary>true: lỗ taro (không đai ốc, ăn ren vào chi tiết dưới).</summary>
        public bool Tapped { get; init; }
        public bool WasherUnderHead { get; init; } = true;
        public bool WasherUnderNut { get; init; } = true;
        /// <summary>Cấp bền: "8.8", "10.9", "12.9", "A2-70", "A4-80".</summary>
        public string Grade { get; init; } = "8.8";
        /// <summary>Hệ số chiều dài ăn ren (×d) khi bắt vào lỗ taro: thép 1.0, gang 1.25, nhôm 1.5–2.0.</summary>
        public double TappedEngagementFactor { get; init; } = 1.0;
        /// <summary>Chiều dài bu lông chỉ định (0 = tự tính theo chiều dày kẹp).</summary>
        public double ForcedLengthMm { get; init; }
    }

    /// <summary>Tính cụm bu lông – vòng đệm – đai ốc theo DIN (thuần .NET).</summary>
    public static class FastenerStackPlanner
    {
        /// <summary>Lỗ bậc cho bu lông lục giác chìm ISO 4762 (DIN 974-1, dãy trung bình).</summary>
        private static readonly Dictionary<int, double> CounterboreDiameters = new()
        {
            [3] = 6.5, [4] = 8, [5] = 10, [6] = 11, [8] = 15, [10] = 18, [12] = 20, [14] = 24, [16] = 26, [20] = 33, [24] = 40, [30] = 48
        };

        public static HoleSpec PlanHole(MetricThreadSpec t, HoleKind kind, HoleFit fit = HoleFit.Medium)
        {
            return kind switch
            {
                HoleKind.Tapped => new HoleSpec
                {
                    Thread = t, Kind = kind, DrillDiameter = t.TapDrill,
                    Label = $"Lỗ taro {t.Code} (khoan Ø{t.TapDrill:0.##})"
                },
                HoleKind.Counterbore => new HoleSpec
                {
                    Thread = t, Kind = kind, DrillDiameter = MechanicalStandardsCatalog.ClearanceHole(t, fit),
                    CounterboreDiameter = CounterboreDiameters.TryGetValue(t.Size, out double d) ? d : Math.Round(t.SocketDk + 2),
                    CounterboreDepth = Math.Round(t.SocketK + 0.5, 1),
                    Label = $"Lỗ bậc {t.Code} DIN 974 (Ø{MechanicalStandardsCatalog.ClearanceHole(t, fit):0.#}/Ø{(CounterboreDiameters.TryGetValue(t.Size, out double d2) ? d2 : t.SocketDk + 2):0.#}×{t.SocketK + 0.5:0.#})"
                },
                _ => new HoleSpec
                {
                    Thread = t, Kind = HoleKind.Clearance, DrillDiameter = MechanicalStandardsCatalog.ClearanceHole(t, fit),
                    Label = $"Lỗ thông {t.Code} ISO 273 {FitName(fit)} (Ø{MechanicalStandardsCatalog.ClearanceHole(t, fit):0.#})"
                }
            };
        }

        public static string FitName(HoleFit f) => f switch { HoleFit.Fine => "tinh", HoleFit.Coarse => "thô", _ => "trung bình" };

        /// <param name="gripMm">Chiều dày kẹp (tổng các tấm bị kẹp). Với lỗ taro: chiều dày chi tiết bị kẹp phía trên.</param>
        public static FastenerStack Plan(MetricThreadSpec t, double gripMm, FastenerOptions opt)
        {
            bool withNut = !opt.Tapped;
            bool wHead = opt.WasherUnderHead;
            bool wNut = withNut && opt.WasherUnderNut;
            int washers = (wHead ? 1 : 0) + (wNut ? 1 : 0);
            var len = CalculateLength(t, gripMm, washers, withNut, opt);

            string mat = opt.Grade.StartsWith("A", StringComparison.OrdinalIgnoreCase) ? $"Inox {opt.Grade}" : $"Thép {opt.Grade}";
            double density = opt.Grade.StartsWith("A", StringComparison.OrdinalIgnoreCase) ? 7930 : 7850;
            var stack = new FastenerStack { Thread = t, Length = len };

            if (gripMm <= 0) stack.Warnings.Add("Chiều dày kẹp = 0: chiều dài bu lông chỉ là tối thiểu, hãy nhập chiều dày kẹp.");
            if (len.ExceedsCatalog) stack.Warnings.Add($"Chiều dài {len.RequiredMm:0} vượt dãy chuẩn — làm tròn lên {len.StandardLengthMm:0} (hàng đặt riêng).");

            double tz = 0; // vị trí mặt dưới đầu bu lông
            if (wHead)
            {
                stack.Components.Add(Washer(t, 0, mat, density, "dưới đầu"));
                tz = t.WasherH;
            }

            double L = len.StandardLengthMm;
            if (opt.Head == BoltHeadKind.Hex)
            {
                double headVol = HexArea(t.HexS) * t.HexK;
                double shankVol = Math.PI / 4 * t.Size * t.Size * L;
                stack.Components.Add(new FastenerComponent
                {
                    Kind = FastenerKind.Bolt,
                    Spec = $"Bu lông lục giác {t.Code}x{L:0} {opt.Grade}",
                    Standard = "DIN 933 / ISO 4017",
                    Material = mat,
                    TStart = tz - L, TEnd = tz + t.HexK,
                    HexAcrossFlats = t.HexS, HeadHeight = t.HexK,
                    ShankDiameter = t.Size, ShankLength = L,
                    MassKg = Math.Round((headVol + shankVol) * 1e-9 * density, 4)
                });
            }
            else
            {
                double headVol = Math.PI / 4 * t.SocketDk * t.SocketDk * t.SocketK - HexArea(t.SocketS) * t.SocketS * 0.6;
                double shankVol = Math.PI / 4 * t.Size * t.Size * L;
                stack.Components.Add(new FastenerComponent
                {
                    Kind = FastenerKind.Bolt,
                    Spec = $"Bu lông lục giác chìm {t.Code}x{L:0} {opt.Grade}",
                    Standard = "DIN 912 / ISO 4762",
                    Material = mat,
                    TStart = tz - L, TEnd = tz + t.SocketK,
                    OuterDiameter = t.SocketDk, HeadHeight = t.SocketK,
                    ShankDiameter = t.Size, ShankLength = L,
                    MassKg = Math.Round((headVol + shankVol) * 1e-9 * density, 4)
                });
            }

            if (withNut)
            {
                double exit = -gripMm;
                if (wNut)
                {
                    stack.Components.Add(Washer(t, exit - t.WasherH, mat, density, "dưới đai ốc"));
                    exit -= t.WasherH;
                }
                double nutVol = (HexArea(t.HexS) - Math.PI / 4 * t.Size * t.Size) * t.NutM;
                stack.Components.Add(new FastenerComponent
                {
                    Kind = FastenerKind.Nut,
                    Spec = $"Đai ốc lục giác {t.Code} cấp {NutGrade(opt.Grade)}",
                    Standard = "DIN 934 / ISO 4032",
                    Material = mat,
                    TStart = exit - t.NutM, TEnd = exit,
                    HexAcrossFlats = t.HexS, HeadHeight = t.NutM, InnerDiameter = t.Size,
                    MassKg = Math.Round(nutVol * 1e-9 * density, 4)
                });

                double protrusion = (tz - L) - (exit - t.NutM);
                if (protrusion > 0.01)
                    stack.Warnings.Add($"Bu lông ngắn: thiếu {protrusion:0.#} mm ren qua đai ốc.");
            }
            else
            {
                double engage = -(tz - L) - gripMm; // phần ren ăn vào chi tiết dưới
                if (engage < 0.8 * t.Size)
                    stack.Warnings.Add($"Chiều dài ăn ren {engage:0.#} mm < 0.8d — kiểm tra lại.");
            }

            return stack;
        }

        private static BoltLengthResult CalculateLength(MetricThreadSpec t, double grip, int washers, bool withNut, FastenerOptions opt)
        {
            if (opt.ForcedLengthMm > 0)
            {
                return new BoltLengthResult
                {
                    GripMm = grip, RequiredMm = opt.ForcedLengthMm, StandardLengthMm = opt.ForcedLengthMm,
                    Note = "Chiều dài do người dùng chỉ định"
                };
            }
            return MechanicalStandardsCatalog.CalculateBoltLength(t, Math.Max(0, grip), washers, withNut, opt.TappedEngagementFactor);
        }

        private static FastenerComponent Washer(MetricThreadSpec t, double tStart, string mat, double density, string where) => new()
        {
            Kind = FastenerKind.Washer,
            Spec = $"Vòng đệm phẳng {t.Code}",
            Standard = "DIN 125-A / ISO 7089",
            Material = mat,
            TStart = tStart, TEnd = tStart + t.WasherH,
            OuterDiameter = t.WasherD2, InnerDiameter = t.WasherD1, HeadHeight = t.WasherH,
            MassKg = Math.Round(Math.PI / 4 * (t.WasherD2 * t.WasherD2 - t.WasherD1 * t.WasherD1) * t.WasherH * 1e-9 * density, 5)
        };

        /// <summary>Diện tích lục giác đều theo khoảng cách hai cạnh song song s.</summary>
        public static double HexArea(double s) => Math.Sqrt(3) / 2 * s * s;

        private static string NutGrade(string boltGrade) => boltGrade switch
        {
            "10.9" => "10",
            "12.9" => "12",
            "A2-70" => "A2-70",
            "A4-80" => "A4-80",
            _ => "8"
        };
    }
}
