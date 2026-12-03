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

    /// <summary>Tham số FRAME_GEN lưu trong metadata để PART_REPLACE dựng lại khung với quy cách khác.</summary>
    public sealed class FrameRebuildParameters
    {
        public double Length { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public string ProfileKey { get; set; } = "Nhôm 4040";
        public FrameJointStyle JointStyle { get; set; } = FrameJointStyle.ButtTrim;
        public double GapMillimeters { get; set; }
        public double MaxSpanMillimeters { get; set; } = 1000.0;
        public double BottomBeamHeightMillimeters { get; set; }
        public bool IncludeFeet { get; set; } = true;
        public bool IncludeTopPlate { get; set; }
        public string? SteelMaterial { get; set; }
        public string? AluminumMaterial { get; set; }
        /// <summary>Số tầng giằng trung gian giữa giằng đáy và khung trên.</summary>
        public int IntermediateTierCount { get; set; }
        /// <summary>Khoảng cách cột tối đa theo chiều dài L; vượt quá thì thêm cột giữa (0 = chỉ 4 cột góc).</summary>
        public double MaxPostSpanMillimeters { get; set; }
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
            double bottomBeamHeightMm = 0.0,
            string? steelMaterial = null,
            string? aluminumMaterial = null,
            int intermediateTierCount = 0,
            double maxPostSpanMm = 0.0,
            IReadOnlyList<double>? gridSpansX = null,
            IReadOnlyList<double>? gridSpansY = null)
        {
            var profile = ResolveProfile(profileKey);
            string? materialOverride = profile.IsAluminum ? aluminumMaterial : steelMaterial;
            if (!string.IsNullOrWhiteSpace(materialOverride) && materialOverride != profile.Material)
            {
                profile = new FrameProfileSpec
                {
                    SpecCode = profile.SpecCode, Material = materialOverride!, IsAluminum = profile.IsAluminum, AluSeries = profile.AluSeries,
                    WidthMm = profile.WidthMm, HeightMm = profile.HeightMm, WallMm = profile.WallMm,
                    UnitWeightKgPerM = profile.IsAluminum
                        ? profile.UnitWeightKgPerM
                        : Math.Round(profile.UnitWeightKgPerM / 7850.0 * MechanicalStandardsCatalog.ResolveDensity(materialOverride), 3)
                };
            }
            double b = profile.WidthMm;   // cạnh ngang
            double h = profile.HeightMm;  // cạnh đứng
            double gap = Math.Max(0.0, gapMm);
            double footH = includeFeet ? DefaultFootHeightMm : 0.0;

            if (gridSpansX != null && gridSpansX.Count > 0)
                L = gridSpansX.Sum() + b;
            if (gridSpansY != null && gridSpansY.Count > 0)
                W = gridSpansY.Sum() + h;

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

            // ---------------- 1. CỘT ĐỨNG (4 cột góc + cột giữa khi khung dài) ----------------
            // Cột tiết diện b (X) × h (Y), tâm tại (b/2, h/2) các góc.
            double legTopZ = jointStyle == FrameJointStyle.Miter45 ? topRingBottomZ - gap : H;
            double legLen = legTopZ - footH;
            var cornerCenters = new[]
            {
                (b / 2, h / 2), (L - b / 2, h / 2), (b / 2, W - h / 2), (L - b / 2, W - h / 2)
            };
            foreach (var (centerX, centerY) in cornerCenters)
                AddMember(plan, "Cột đứng", centerX, centerY, footH, legLen, ExtrudeAxis.Z, b, h, originX, originY, originZ, "0°/0°");

            // Tâm X của mọi cột theo chiều dài (góc trái → cột giữa → góc phải)
            var postCentersX = new List<double> { b / 2 };
            if (gridSpansX != null && gridSpansX.Count > 0)
            {
                double acc = b / 2;
                foreach (double sp in gridSpansX)
                {
                    acc += sp;
                    postCentersX.Add(acc);
                }
            }
            else
            {
                if (maxPostSpanMm > 0)
                {
                    int postBayCount = (int)Math.Ceiling((L - b) / maxPostSpanMm);
                    for (int bayIndex = 1; bayIndex < postBayCount; bayIndex++)
                        postCentersX.Add(b / 2 + (L - b) * bayIndex / postBayCount);
                }
                postCentersX.Add(L - b / 2);
            }
            var middlePostCentersX = postCentersX.Skip(1).Take(postCentersX.Count - 2).ToList();
            // Các đường lưới Y trung gian (nếu người dùng nhập lưới hàng dọc Y)
            var middleGridY = new List<double>();
            if (gridSpansY != null && gridSpansY.Count > 1)
            {
                double accY = h / 2;
                for (int yi = 0; yi < gridSpansY.Count - 1; yi++)
                {
                    accY += gridSpansY[yi];
                    middleGridY.Add(accY);
                }
            }
            // Dựng cột giữa tại các nút giao lưới (cả biên lẫn nút giao trong lòng lưới Y)
            foreach (double postCenterX in middlePostCentersX)
                foreach (double postCenterY in new[] { h / 2, W - h / 2 })
                    AddMember(plan, "Cột giữa", postCenterX, postCenterY, footH, legLen, ExtrudeAxis.Z, b, h, originX, originY, originZ, "0°/0°");
            foreach (double midY in middleGridY)
                foreach (double postCenterX in postCentersX)
                    AddMember(plan, "Cột giữa", postCenterX, midY, footH, legLen, ExtrudeAxis.Z, b, h, originX, originY, originZ, "0°/0°");

            // ---------------- 2. GIẰNG ĐÁY (luôn cắt thẳng giữa cột) ----------------
            double zBottom = bottomZ + h / 2;
            AddButtRing(plan, "Giằng đáy", zBottom, postCentersX, W, b, h, gap, originX, originY, originZ);

            // ---------------- 3. KHUNG VÀNH TRÊN ----------------
            double zTop = H - h / 2;
            if (jointStyle == FrameJointStyle.Miter45)
                AddMiterRing(plan, "Khung trên", zTop, L, W, b, h, gap, originX, originY, originZ);
            else
                AddButtRing(plan, "Khung trên", zTop, postCentersX, W, b, h, gap, originX, originY, originZ);

            // Thanh dọc X trung gian theo lưới Y (tại đáy và đỉnh)
            foreach (double midY in middleGridY)
            {
                foreach (double zLevel in new[] { zBottom, zTop })
                {
                    for (int pi = 0; pi < postCentersX.Count - 1; pi++)
                    {
                        double xStart = postCentersX[pi] + b / 2 + gap;
                        double xLen = (postCentersX[pi + 1] - b / 2 - gap) - xStart;
                        if (xLen > 10.0)
                            AddMember(plan, "Thanh lưới Y", xStart, midY, zLevel, xLen, ExtrudeAxis.X, b, h, originX, originY, originZ, "0°/0°");
                    }
                }
            }

            // ---------------- 3b. TẦNG GIẰNG TRUNG GIAN ----------------
            var tierLevels = new List<double>();
            if (intermediateTierCount > 0)
            {
                double tierPitch = (zTop - zBottom) / (intermediateTierCount + 1);
                if (tierPitch < h + 100.0)
                    plan.Warnings.Add($"Không đủ chiều cao cho {intermediateTierCount} tầng giằng trung gian (bước tầng {tierPitch:0} mm) — bỏ qua.");
                else
                    for (int tierIndex = 1; tierIndex <= intermediateTierCount; tierIndex++)
                    {
                        double tierZ = zBottom + tierPitch * tierIndex;
                        tierLevels.Add(tierZ);
                        AddButtRing(plan, $"Giằng tầng {tierIndex}", tierZ, postCentersX, W, b, h, gap, originX, originY, originZ);
                    }
            }

            // ---------------- 4. THANH GIẰNG NGANG Y (tại cột giữa + chia nhịp) ----------------
            var crossPositionsX = new List<double>(middlePostCentersX);
            if (maxSpanMm > 0)
            {
                for (int postIndex = 0; postIndex < postCentersX.Count - 1; postIndex++)
                {
                    double bayStartX = postCentersX[postIndex] + b / 2, bayEndX = postCentersX[postIndex + 1] - b / 2;
                    int subBayCount = (int)Math.Ceiling((bayEndX - bayStartX) / maxSpanMm);
                    for (int subIndex = 1; subIndex < subBayCount; subIndex++)
                        crossPositionsX.Add(bayStartX + (bayEndX - bayStartX) * subIndex / subBayCount);
                }
            }
            crossPositionsX.Sort();
            // Thanh X của vành butt: chiếm y∈[h/2-b/2, h/2+b/2]; vành miter: y∈[0,b]
            double yInnerBottom = h / 2 + b / 2;
            double yInnerTop = jointStyle == FrameJointStyle.Miter45 ? b : h / 2 + b / 2;
            foreach (double crossX in crossPositionsX)
            {
                // Tại cột giữa: thanh Y lọt giữa mặt trong hai cột (cột sâu h theo Y, có thể lồi hơn thanh X)
                bool atMiddlePost = middlePostCentersX.Contains(crossX);
                double yStartBottom = atMiddlePost ? Math.Max(yInnerBottom, h) : yInnerBottom;
                double yStartTop = atMiddlePost && jointStyle != FrameJointStyle.Miter45 ? Math.Max(yInnerTop, h) : yInnerTop;
                AddCross(plan, "Giằng giữa đáy", crossX, zBottom, yStartBottom, W - yStartBottom, b, h, gap, originX, originY, originZ);
                AddCross(plan, "Giằng giữa trên", crossX, zTop, yStartTop, W - yStartTop, b, h, gap, originX, originY, originZ);
                if (atMiddlePost)
                    foreach (double tierZ in tierLevels)
                        AddCross(plan, "Giằng giữa tầng", crossX, tierZ, yStartBottom, W - yStartBottom, b, h, gap, originX, originY, originZ);
            }

            return plan;
        }

        /// <summary>Vành thanh cắt thẳng lọt giữa các cột: thanh X chia đoạn giữa từng cặp cột liền kề, thanh Y ở hai đầu.</summary>
        private static void AddButtRing(FrameCutPlan plan, string role, double z, IReadOnlyList<double> postCentersX, double W, double b, double h, double gap,
            double ox, double oy, double oz)
        {
            for (int postIndex = 0; postIndex < postCentersX.Count - 1; postIndex++)
            {
                double segmentStartX = postCentersX[postIndex] + b / 2 + gap;
                double segmentLength = postCentersX[postIndex + 1] - b / 2 - gap - segmentStartX;
                foreach (double centerY in new[] { h / 2, W - h / 2 })
                    AddMember(plan, $"{role} dọc X", segmentStartX, centerY, z, segmentLength, ExtrudeAxis.X, b, h, ox, oy, oz, "0°/0°");
            }

            // Thanh Y: lọt giữa 2 cột góc (cột chiếm y∈[0,h] và [W-h,W]); tâm X trùng tâm cột (b/2)
            double lengthY = W - 2 * h - 2 * gap;
            foreach (double centerX in new[] { postCentersX[0], postCentersX[postCentersX.Count - 1] })
                AddMember(plan, $"{role} ngang Y", centerX, h + gap, z, lengthY, ExtrudeAxis.Y, b, h, ox, oy, oz, "0°/0°");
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
