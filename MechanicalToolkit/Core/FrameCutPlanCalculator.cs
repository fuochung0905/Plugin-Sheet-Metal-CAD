using System;
using System.Collections.Generic;
using System.Linq;
using Cad.Contracts.Mechanical;
using Cad.Geometry.Mechanical;

namespace MechanicalToolkit.Core
{
    public enum FrameJointStyle
    {
        /// <summary>Khung vành TRÊN cắt vát 45° (đặt lên đầu cột); giằng đáy cắt thẳng giữa các cột.</summary>
        Miter45,
        /// <summary>Cột chạy suốt, mọi thanh ngang cắt thẳng lọt giữa cột (lùi đầu + khe hở).</summary>
        ButtTrim
    }

    public sealed class FrameProfileSpec
    {
        public string SpecCode { get; init; } = string.Empty;
        public string Material { get; init; } = string.Empty;
        public bool IsAluminum { get; init; }
        public AluminumProfileSeries AluSeries { get; init; } = AluminumProfileSeries.Profile4040;
        /// <summary>Cạnh b (nằm ngang khi làm thanh ngang).</summary>
        public double WidthMm { get; init; }
        /// <summary>Cạnh h (đứng khi làm thanh ngang).</summary>
        public double HeightMm { get; init; }
        public double WallMm { get; init; }
        public double UnitWeightKgPerM { get; init; }
    }

    /// <summary>Đường cắt vát trên mặt bằng XY (hai điểm, toạ độ tuyệt đối).</summary>
    public readonly record struct CutLine2d(double Ax, double Ay, double Bx, double By);

    public sealed class FrameMemberPlan
    {
        public string FrameId { get; init; } = string.Empty;
        public string Role { get; init; } = string.Empty;
        public string SpecCode { get; init; } = string.Empty;
        public string Material { get; init; } = string.Empty;
        public bool IsAluminum { get; init; }
        public AluminumProfileSeries AluSeries { get; init; }
        /// <summary>Kích thước tiết diện theo phương vuông góc trục: X-beam (Y,Z), Y-beam (X,Z), cột (X,Y).</summary>
        public double SectionWidthMm { get; init; }
        public double SectionHeightMm { get; init; }
        /// <summary>Chiều dài cắt. Với thanh vát 45° là chiều dài MŨI NHỌN (long point).</summary>
        public double CutLengthMm { get; init; }
        public int Qty { get; init; } = 1;
        public double UnitMassKg { get; init; }
        /// <summary>Tâm tiết diện tại đầu thanh.</summary>
        public double OriginX { get; init; }
        public double OriginY { get; init; }
        public double OriginZ { get; init; }
        public ExtrudeAxis Axis { get; init; }
        public FrameJointStyle JointStyle { get; init; }
        /// <summary>Kiểu cắt hai đầu để in phiếu cắt: "0°/0°" hoặc "45°/45°".</summary>
        public string EndCuts { get; init; } = "0°/0°";
        public CutLine2d? MiterStart { get; init; }
        public CutLine2d? MiterEnd { get; init; }
    }

    public sealed class FrameCutPlan
    {
        public string FrameId { get; init; } = Guid.NewGuid().ToString("N");
        public FrameProfileSpec Profile { get; init; } = new();
        public FrameJointStyle JointStyle { get; init; }
        public double GapMm { get; init; }
        public bool IncludeFeet { get; init; }
        public bool IncludeTopPlate { get; init; }
        public double FootHeightMm { get; init; }
        public double OverallL { get; init; }
        public double OverallW { get; init; }
        public double OverallH { get; init; }
        public List<FrameMemberPlan> Members { get; } = new();
        public List<string> Warnings { get; } = new();

        public double TotalCutLengthM => Members.Sum(m => m.CutLengthMm * m.Qty) / 1000.0;
        public double TotalMassKg => Members.Sum(m => m.UnitMassKg * m.Qty);
    }

    /// <summary>
    /// Tính phương án cắt khung hộp chữ nhật 4 cột (thuần .NET, không phụ thuộc AutoCAD).
    /// Hệ toạ độ: khung chiếm [0,L]×[0,W]×[0,H] tính từ gốc; chân tăng chỉnh (nếu có) nằm dưới cột.
    /// Tiết diện: b = cạnh ngang (WidthMm), h = cạnh đứng (HeightMm). Cột đặt tiết diện b (X) × h (Y).
    /// </summary>
    public static class FrameCutPlanCalculator
    {
        public const double DefaultFootHeightMm = 80.0;

        /// <summary>Danh mục quy cách hiển thị trong hộp thoại (khối lượng/m lấy từ MechanicalStandardsCatalog).</summary>
        public static readonly Dictionary<string, FrameProfileSpec> Catalog = BuildCatalog();

        public static IReadOnlyList<string> ProfileNames => Catalog.Keys.ToList();

        private static Dictionary<string, FrameProfileSpec> BuildCatalog()
        {
            var dict = new Dictionary<string, FrameProfileSpec>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in MechanicalStandardsCatalog.AluProfiles)
            {
                AluminumProfileSeries? series = a.Code switch
                {
                    "2020" => AluminumProfileSeries.Profile2020,
                    "3030" => AluminumProfileSeries.Profile3030,
                    "4040" => AluminumProfileSeries.Profile4040,
                    "4080" => AluminumProfileSeries.Profile4080,
                    _ => null
                };
                if (series == null) continue; // chưa có hình dựng 3D cho hệ này
                dict[$"Nhôm {a.Code}"] = new FrameProfileSpec
                {
                    SpecCode = $"ALU-{a.Code}", Material = "Nhôm 6063-T5", IsAluminum = true, AluSeries = series.Value,
                    WidthMm = a.Width, HeightMm = a.Height, WallMm = 2.0, UnitWeightKgPerM = a.MassKgPerM
                };
            }

            string[] steel =
            {
                "SHS 30x30x2", "SHS 40x40x2", "SHS 40x40x2.5", "SHS 50x50x2.5", "SHS 50x50x3", "SHS 60x60x3",
                "SHS 80x80x3", "SHS 100x100x4", "RHS 60x40x2", "RHS 80x40x3", "RHS 100x50x3", "RHS 100x50x4", "RHS 120x60x4"
            };
            foreach (var code in steel)
            {
                var hs = MechanicalStandardsCatalog.ParseHollowSection(code);
                if (hs == null) continue;
                dict[$"Thép hộp {hs.Code}"] = new FrameProfileSpec
                {
                    SpecCode = hs.Code, Material = "Thép SS400", IsAluminum = false,
                    WidthMm = hs.B, HeightMm = hs.H, WallMm = hs.T,
                    UnitWeightKgPerM = Math.Round(hs.MassKgPerM(7850), 3)
                };
            }
            return dict;
        }

        public static FrameProfileSpec ResolveProfile(string profileKey)
        {
            if (Catalog.TryGetValue(profileKey ?? string.Empty, out var p)) return p;
            // Chấp nhận nhập tự do "Thép hộp 50x30x2" / "SHS 45x45x2"
            var hs = MechanicalStandardsCatalog.ParseHollowSection(profileKey);
            if (hs != null)
            {
                return new FrameProfileSpec
                {
                    SpecCode = hs.Code, Material = "Thép SS400", WidthMm = hs.B, HeightMm = hs.H, WallMm = hs.T,
                    UnitWeightKgPerM = Math.Round(hs.MassKgPerM(7850), 3)
                };
            }
            return Catalog["Nhôm 4040"];
        }

        /// <param name="maxSpanMm">Nhịp tối đa giữa hai thanh ngang Y; vượt quá thì thêm thanh giằng giữa (0 = không thêm).</param>
        /// <param name="bottomBeamHeightMm">Cao độ mặt dưới giằng đáy tính từ sàn (0 = tự động: ngay trên chân đế + 50).</param>
        public static FrameCutPlan CalculatePlan(
            double L,
            double W,
            double H,
            string profileKey,
            FrameJointStyle jointStyle,
            double gapMm,
            bool includeFeet,
            bool includeTopPlate,
            double originX = 0,
            double originY = 0,
            double originZ = 0,
            double maxSpanMm = 1000.0,
            double bottomBeamHeightMm = 0.0)
        {
            var profile = ResolveProfile(profileKey);
            double b = profile.WidthMm;   // cạnh ngang
            double h = profile.HeightMm;  // cạnh đứng
            double gap = Math.Max(0.0, gapMm);
            double footH = includeFeet ? DefaultFootHeightMm : 0.0;

            var plan = new FrameCutPlan
            {
                Profile = profile,
                JointStyle = jointStyle,
                GapMm = gap,
                IncludeFeet = includeFeet,
                IncludeTopPlate = includeTopPlate,
                FootHeightMm = footH,
                OverallL = L,
                OverallW = W,
                OverallH = H
            };

            // --- Kiểm tra kích thước hợp lệ ---
            double minL = 2.0 * Math.Max(b, h) + 50.0;
            if (L < minL || W < minL)
            {
                plan.Warnings.Add($"Kích thước L/W quá nhỏ so với tiết diện ({minL:0} mm tối thiểu).");
                L = Math.Max(L, minL);
                W = Math.Max(W, minL);
            }

            double bottomZ = bottomBeamHeightMm > 0 ? bottomBeamHeightMm : footH + 50.0; // mặt dưới giằng đáy
            double topRingBottomZ = H - h;                                              // mặt dưới khung vành trên
            if (topRingBottomZ - (bottomZ + h) < 100.0)
                plan.Warnings.Add("Khoảng hở giữa giằng đáy và khung trên < 100 mm — kiểm tra lại chiều cao H.");

            // ---------------- 1. CỘT ĐỨNG ----------------
            // Cột tiết diện b (X) × h (Y), tâm tại (b/2, h/2) các góc.
            double legTopZ = jointStyle == FrameJointStyle.Miter45 ? topRingBottomZ - gap : H;
            double legLen = legTopZ - footH;
            var legCenters = new[]
            {
                (b / 2, h / 2), (L - b / 2, h / 2), (b / 2, W - h / 2), (L - b / 2, W - h / 2)
            };
            foreach (var (cx, cy) in legCenters)
                AddMember(plan, "Cột đứng", cx, cy, footH, legLen, ExtrudeAxis.Z, b, h, originX, originY, originZ, "0°/0°");

            // ---------------- 2. GIẰNG ĐÁY (luôn cắt thẳng giữa cột) ----------------
            double zBottom = bottomZ + h / 2;
            AddButtRing(plan, "Giằng đáy", zBottom, L, W, b, h, gap, originX, originY, originZ);

            // ---------------- 3. KHUNG VÀNH TRÊN ----------------
            double zTop = H - h / 2;
            if (jointStyle == FrameJointStyle.Miter45)
                AddMiterRing(plan, "Khung trên", zTop, L, W, b, h, gap, originX, originY, originZ);
            else
                AddButtRing(plan, "Khung trên", zTop, L, W, b, h, gap, originX, originY, originZ);

            // ---------------- 4. THANH GIẰNG GIỮA (theo Y) ----------------
            if (maxSpanMm > 0)
            {
                // Mép trong của thanh X (theo Y) và mép trong của cột/khung theo X
                double innerX0 = b, innerX1 = L - b;
                int bays = (int)Math.Ceiling((innerX1 - innerX0) / maxSpanMm);
                if (bays > 1)
                {
                    // Thanh X của vành butt: chiếm y∈[h/2-b/2, h/2+b/2]; vành miter: y∈[0,b]
                    double yInnerBottom = h / 2 + b / 2;
                    double yInnerTop = jointStyle == FrameJointStyle.Miter45 ? b : h / 2 + b / 2;
                    for (int i = 1; i < bays; i++)
                    {
                        double x = innerX0 + (innerX1 - innerX0) * i / bays;
                        AddCross(plan, "Giằng giữa đáy", x, zBottom, yInnerBottom, W - yInnerBottom, b, h, gap, originX, originY, originZ);
                        AddCross(plan, "Giằng giữa trên", x, zTop, yInnerTop, W - yInnerTop, b, h, gap, originX, originY, originZ);
                    }
                }
            }

            return plan;
        }

        /// <summary>Vành 4 thanh cắt thẳng lọt giữa 4 cột.</summary>
        private static void AddButtRing(FrameCutPlan plan, string role, double z, double L, double W, double b, double h, double gap,
            double ox, double oy, double oz)
        {
            // Thanh X: lọt giữa 2 cột (cột chiếm x∈[0,b] và [L-b,L]); tâm Y trùng tâm cột (h/2)
            double lenX = L - 2 * b - 2 * gap;
            foreach (double yc in new[] { h / 2, W - h / 2 })
                AddMember(plan, $"{role} dọc X", b + gap, yc, z, lenX, ExtrudeAxis.X, b, h, ox, oy, oz, "0°/0°");

            // Thanh Y: lọt giữa 2 cột (cột chiếm y∈[0,h] và [W-h,W]); tâm X trùng tâm cột (b/2)
            double lenY = W - 2 * h - 2 * gap;
            foreach (double xc in new[] { b / 2, L - b / 2 })
                AddMember(plan, $"{role} ngang Y", xc, h + gap, z, lenY, ExtrudeAxis.Y, b, h, ox, oy, oz, "0°/0°");
        }

        /// <summary>Vành 4 thanh cắt vát 45° (khung hình chữ nhật bao ngoài L×W), chiều dài theo mũi nhọn.</summary>
        private static void AddMiterRing(FrameCutPlan plan, string role, double z, double L, double W, double b, double h, double gap,
            double ox, double oy, double oz)
        {
            double g = gap / 2; // mỗi mối ghép chia đôi khe hở cho hai thanh

            // Thanh X trước (y∈[0,b]) và sau (y∈[W-b,W])
            foreach (bool front in new[] { true, false })
            {
                double yOut = front ? 0 : W, yIn = front ? b : W - b, yc = (yOut + yIn) / 2;
                double x0 = g, x1 = L - g;
                AddMember(plan, $"{role} dọc X", x0, yc, z, x1 - x0, ExtrudeAxis.X, b, h, ox, oy, oz, "45°/45°",
                    new CutLine2d(ox + x0, oy + yOut, ox + x0 + b, oy + yIn),
                    new CutLine2d(ox + x1, oy + yOut, ox + x1 - b, oy + yIn));
            }

            // Thanh Y trái (x∈[0,b]) và phải (x∈[L-b,L])
            foreach (bool left in new[] { true, false })
            {
                double xOut = left ? 0 : L, xIn = left ? b : L - b, xc = (xOut + xIn) / 2;
                double y0 = g, y1 = W - g;
                AddMember(plan, $"{role} ngang Y", xc, y0, z, y1 - y0, ExtrudeAxis.Y, b, h, ox, oy, oz, "45°/45°",
                    new CutLine2d(ox + xOut, oy + y0, ox + xIn, oy + y0 + b),
                    new CutLine2d(ox + xOut, oy + y1, ox + xIn, oy + y1 - b));
            }
        }

        private static void AddCross(FrameCutPlan plan, string role, double x, double z, double y0, double y1, double b, double h, double gap,
            double ox, double oy, double oz)
        {
            double start = y0 + gap, len = (y1 - gap) - start;
            if (len <= 10) return;
            AddMember(plan, role, x, start, z, len, ExtrudeAxis.Y, b, h, ox, oy, oz, "0°/0°");
        }

        private static void AddMember(
            FrameCutPlan plan, string role,
            double localX, double localY, double localZ,
            double cutLengthMm, ExtrudeAxis axis,
            double secA, double secB,
            double originX, double originY, double originZ,
            string endCuts,
            CutLine2d? miterStart = null, CutLine2d? miterEnd = null)
        {
            if (cutLengthMm <= 0)
            {
                plan.Warnings.Add($"{role}: chiều dài cắt ≤ 0 — bỏ qua.");
                return;
            }

            double massKg = Math.Round(cutLengthMm / 1000.0 * plan.Profile.UnitWeightKgPerM, 3);
            plan.Members.Add(new FrameMemberPlan
            {
                FrameId = plan.FrameId,
                Role = role,
                SpecCode = plan.Profile.SpecCode,
                Material = plan.Profile.Material,
                IsAluminum = plan.Profile.IsAluminum,
                AluSeries = plan.Profile.AluSeries,
                SectionWidthMm = secA,
                SectionHeightMm = secB,
                CutLengthMm = Math.Round(cutLengthMm, 1),
                Qty = 1,
                UnitMassKg = massKg,
                OriginX = originX + localX,
                OriginY = originY + localY,
                OriginZ = originZ + localZ,
                Axis = axis,
                JointStyle = plan.JointStyle,
                EndCuts = endCuts,
                MiterStart = miterStart,
                MiterEnd = miterEnd
            });
        }
    }
}
