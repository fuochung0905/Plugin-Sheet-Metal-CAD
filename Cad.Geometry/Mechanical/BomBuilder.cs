using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cad.Contracts.Common;

namespace Cad.Geometry.Mechanical
{
    public sealed class BomRow
    {
        public int ItemNo { get; set; }
        /// <summary>"Gia công" / "Mua ngoài" / "Khác".</summary>
        public string Procurement { get; init; } = string.Empty;
        public string Category { get; init; } = string.Empty;
        public string Spec { get; init; } = string.Empty;
        public string Material { get; init; } = string.Empty;
        public string Standard { get; init; } = string.Empty;
        /// <summary>Chiều dài cắt (chỉ với thanh/ống/trục), 0 nếu không áp dụng.</summary>
        public double CutLengthMm { get; init; }
        public string EndCuts { get; init; } = string.Empty;
        public int Qty { get; set; }
        public double UnitMassKg { get; init; }
        public double TotalMassKg => Math.Round(UnitMassKg * Qty, 3);
        public double TotalLengthM => Math.Round(CutLengthMm * Qty / 1000.0, 3);
        /// <summary>true nếu khối lượng được ước tính từ bảng tra (không có trong metadata).</summary>
        public bool MassEstimated { get; init; }
        /// <summary>Danh sách cụm chứa vật tư này.</summary>
        public string Assemblies { get; set; } = string.Empty;
        /// <summary>Nhà cung cấp & mã hàng (hàng mua ngoài gắn bởi PART_TAG_VENDOR).</summary>
        public string Vendor { get; init; } = string.Empty;
        public string VendorPartNumber { get; init; } = string.Empty;
        /// <summary>Đơn giá khai báo trong metadata (0 = chưa có).</summary>
        public double UnitPrice { get; init; }
        /// <summary>Kiểu lắp ISO 286 đã gắn (FIT_ASSIGN), nếu có.</summary>
        public string FitCode { get; init; } = string.Empty;
        /// <summary>Mã chi tiết (PART_NUMBER).</summary>
        public string PartNumber { get; init; } = string.Empty;
    }

    public sealed class BomOptions
    {
        /// <summary>Tách dòng theo cụm (AssemblyId) thay vì gộp toàn bản vẽ.</summary>
        public bool SplitByAssembly { get; init; }
        /// <summary>Chỉ lấy các cấu kiện thuộc cụm gốc này (rỗng = tất cả).</summary>
        public string RootAssemblyFilter { get; init; } = string.Empty;
    }

    public sealed class BomResult
    {
        public List<BomRow> Rows { get; } = new();
        public int SkippedFeatures { get; set; }
        public int UnknownMassRows => Rows.Count(r => r.UnitMassKg <= 0);
        public double TotalMassKg => Math.Round(Rows.Sum(r => r.TotalMassKg), 2);
        public int TotalQty => Rows.Sum(r => r.Qty);
    }

    /// <summary>Lập BOM chuẩn xưởng từ metadata cơ khí (thuần .NET).</summary>
    public static class BomBuilder
    {
        public const string Fabricated = "Gia công";
        public const string Purchased = "Mua ngoài";
        public const string Other = "Khác";

        public static BomResult Build(IEnumerable<MechanicalPartMeta> parts, BomOptions? options = null)
        {
            options ??= new BomOptions();
            var result = new BomResult();

            var items = new List<(MechanicalPartMeta Meta, string Proc, double Len, double UnitMass, bool Est)>();
            foreach (var m in parts)
            {
                if (m == null) continue;
                if (!string.IsNullOrEmpty(options.RootAssemblyFilter) && m.RootAssemblyId != options.RootAssemblyFilter) continue;

                string role = string.IsNullOrEmpty(m.Role) ? PartRole.FromCategory(m.Category) : m.Role;
                if (!PartRole.IsBomItem(role)) { result.SkippedFeatures++; continue; }

                bool lengthItem = IsLengthItem(m.Category, role);
                double len = lengthItem ? Math.Round(m.EffectiveCutLengthMm, 1) : 0;
                var (unitMass, est) = ResolveUnitMass(m);
                items.Add((m, Procurement(role, m.Category), len, unitMass, est));
            }

            var groups = items.GroupBy(i => new
            {
                i.Proc,
                Category = Norm(i.Meta.Category, "Khác"),
                Spec = Norm(i.Meta.Spec, "-"),
                Material = Norm(i.Meta.Material, "-"),
                i.Len,
                VendorCode = i.Meta.VendorPartNumber ?? string.Empty,
                Asm = options.SplitByAssembly ? i.Meta.AssemblyId ?? string.Empty : string.Empty
            });

            foreach (var g in groups)
            {
                var first = g.First();
                var row = new BomRow
                {
                    Procurement = g.Key.Proc,
                    Category = CategoryLabel(g.Key.Category),
                    Spec = g.Key.Spec,
                    Material = g.Key.Material,
                    Standard = g.Select(x => x.Meta.Standard).FirstOrDefault(s => !string.IsNullOrEmpty(s)) ?? string.Empty,
                    CutLengthMm = g.Key.Len,
                    EndCuts = g.Select(x => x.Meta.EndCuts).FirstOrDefault(s => !string.IsNullOrEmpty(s)) ?? string.Empty,
                    Qty = g.Sum(x => Math.Max(1, x.Meta.Qty)),
                    UnitMassKg = Math.Round(g.Average(x => x.UnitMass), 3),
                    MassEstimated = g.Any(x => x.Est),
                    Assemblies = string.Join(", ", g.Select(x => x.Meta.AssemblyId).Where(a => !string.IsNullOrEmpty(a)).Distinct().OrderBy(a => a)),
                    Vendor = g.Select(x => x.Meta.Vendor).FirstOrDefault(s => !string.IsNullOrEmpty(s)) ?? string.Empty,
                    VendorPartNumber = g.Key.VendorCode,
                    UnitPrice = g.Select(x => x.Meta.UnitPrice).FirstOrDefault(price => price > 0),
                    FitCode = string.Join(", ", g.Select(x => x.Meta.FitCode).Where(s => !string.IsNullOrEmpty(s)).Distinct()),
                    PartNumber = g.Select(x => x.Meta.PartNumber).FirstOrDefault(s => !string.IsNullOrEmpty(s)) ?? string.Empty
                };
                result.Rows.Add(row);
            }

            // Sắp xếp: Gia công trước, rồi Mua ngoài; trong nhóm theo loại, quy cách, chiều dài giảm dần
            var sorted = result.Rows
                .OrderBy(r => r.Procurement == Fabricated ? 0 : r.Procurement == Purchased ? 1 : 2)
                .ThenBy(r => r.Category, StringComparer.CurrentCulture)
                .ThenBy(r => r.Spec, StringComparer.CurrentCulture)
                .ThenByDescending(r => r.CutLengthMm)
                .ToList();
            result.Rows.Clear();
            int no = 1;
            foreach (var r in sorted) { r.ItemNo = no++; result.Rows.Add(r); }
            return result;
        }

        /// <summary>
        /// Số thứ tự dòng BOM chứa cấu kiện này (dùng cho balloon) — cùng khóa gom nhóm với <see cref="Build"/>.
        /// 0 nếu cấu kiện không phải vật tư (lỗ, nút cụm) hoặc không có trong BOM.
        /// </summary>
        public static int FindItemNumber(BomResult bom, MechanicalPartMeta part)
        {
            string role = string.IsNullOrEmpty(part.Role) ? PartRole.FromCategory(part.Category) : part.Role;
            if (!PartRole.IsBomItem(role)) return 0;
            string procurement = Procurement(role, part.Category);
            string category = CategoryLabel(Norm(part.Category, "Khác"));
            string spec = Norm(part.Spec, "-");
            string material = Norm(part.Material, "-");
            double length = IsLengthItem(part.Category, role) ? Math.Round(part.EffectiveCutLengthMm, 1) : 0;
            var row = bom.Rows.FirstOrDefault(candidate =>
                candidate.Procurement == procurement && candidate.Category == category && candidate.Spec == spec &&
                candidate.Material == material && Math.Abs(candidate.CutLengthMm - length) < 0.05 &&
                candidate.VendorPartNumber == (part.VendorPartNumber ?? string.Empty));
            return row?.ItemNo ?? 0;
        }

        /// <summary>Khối lượng 1 chiếc: metadata → kg/m từ bảng tra × chiều dài cắt → 0 (chưa biết).</summary>
        public static (double Kg, bool Estimated) ResolveUnitMass(MechanicalPartMeta m)
        {
            if (m.UnitMassKg > 0) return (m.UnitMassKg, false);
            double kgPerM = ResolveKgPerMeter(m);
            if (kgPerM > 0 && m.EffectiveCutLengthMm > 0)
                return (Math.Round(kgPerM * m.EffectiveCutLengthMm / 1000.0, 3), true);
            return (0, false);
        }

        /// <summary>kg/m cho thanh/ống theo quy cách & vật liệu (0 nếu không phải vật tư dạng thanh hoặc không nhận ra).</summary>
        public static double ResolveKgPerMeter(MechanicalPartMeta m)
        {
            double density = m.DensityKgM3 > 0 ? m.DensityKgM3 : MechanicalStandardsCatalog.ResolveDensity(m.Material);
            var alu = MechanicalStandardsCatalog.FindAluProfile(m.Spec);
            if (alu != null && (m.Material.Contains("Nhôm", StringComparison.OrdinalIgnoreCase) || m.Spec.Contains("ALU", StringComparison.OrdinalIgnoreCase)))
                return alu.MassKgPerM;
            var hs = MechanicalStandardsCatalog.ParseHollowSection(m.Spec);
            if (hs != null && (m.Spec.Contains("SHS", StringComparison.OrdinalIgnoreCase) || m.Spec.Contains("RHS", StringComparison.OrdinalIgnoreCase)
                               || m.Spec.Contains("hộp", StringComparison.OrdinalIgnoreCase)))
                return hs.MassKgPerM(density);
            var pipe = MechanicalStandardsCatalog.ParsePipe(m.Spec);
            if (pipe != null) return pipe.MassKgPerM(density);
            if (m.Category == "Shaft" && m.DiameterMm > 0)
                return Math.PI / 4 * m.DiameterMm * m.DiameterMm * 1e-6 * density;
            return 0;
        }

        public static bool IsLengthItem(string? category, string? role) =>
            category is "FrameMember" or "Pipe" or "Shaft" or "Rail" or "BallScrew" || role == PartRole.Member;

        public static string Procurement(string role, string? category) => role switch
        {
            PartRole.Purchased or PartRole.Fastener => Purchased,
            PartRole.Accessory => category is "Bracket" or "Plate" ? Fabricated : Purchased,
            PartRole.Member or PartRole.Fabricated => Fabricated,
            _ => Other
        };

        private static string Norm(string? s, string fallback) => string.IsNullOrWhiteSpace(s) ? fallback : s.Trim();

        private static readonly Dictionary<string, string> CategoryNames = new(StringComparer.OrdinalIgnoreCase)
        {
            ["FrameMember"] = "Thanh khung", ["FrameFoot"] = "Chân/bánh xe", ["FrameAccessory"] = "Phụ kiện khung",
            ["Plate"] = "Tấm/bản mã", ["Bracket"] = "Gá đỡ", ["Fastener"] = "Bu lông/đai ốc", ["Shaft"] = "Trục",
            ["Bearing"] = "Ổ bi", ["Pipe"] = "Ống", ["PipeFitting"] = "Phụ kiện ống", ["Flange"] = "Mặt bích",
            ["Gear"] = "Bánh răng", ["Pulley"] = "Puly", ["Sprocket"] = "Đĩa xích", ["Coupling"] = "Khớp nối",
            ["Rail"] = "Ray dẫn hướng", ["BallScrew"] = "Vít me", ["Key"] = "Then", ["Circlip"] = "Phe gài",
            ["SheetPart"] = "Tôn chấn"
        };

        public static string CategoryLabel(string category) =>
            CategoryNames.TryGetValue(category, out var n) ? n : category;
    }

    /// <summary>Gom các thanh cần cắt theo quy cách để đưa vào <see cref="CutStockOptimizer"/>.</summary>
    public static class CutListBuilder
    {
        public sealed class SpecGroup
        {
            public string Spec { get; init; } = string.Empty;
            public string Material { get; init; } = string.Empty;
            public double KgPerM { get; init; }
            public List<CutPiece> Pieces { get; } = new();
            public int PieceCount => Pieces.Sum(p => p.Qty);
            public double TotalLengthMm => Pieces.Sum(p => p.LengthMm * p.Qty);
        }

        public static List<SpecGroup> Build(IEnumerable<MechanicalPartMeta> parts)
        {
            var result = new List<SpecGroup>();
            var bars = parts.Where(m => m != null
                                        && (m.Category is "FrameMember" or "Pipe" || m.Role == PartRole.Member && m.Category != "Shaft")
                                        && m.EffectiveCutLengthMm > 0);
            foreach (var g in bars.GroupBy(m => (Spec: (m.Spec ?? "").Trim(), Mat: (m.Material ?? "").Trim())).OrderBy(g => g.Key.Spec))
            {
                var grp = new SpecGroup
                {
                    Spec = g.Key.Spec,
                    Material = g.Key.Mat,
                    KgPerM = BomBuilder.ResolveKgPerMeter(g.First())
                };
                foreach (var lg in g.GroupBy(m => (Len: Math.Round(m.EffectiveCutLengthMm, 1), Ends: string.IsNullOrEmpty(m.EndCuts) ? "0°/0°" : m.EndCuts))
                                    .OrderByDescending(x => x.Key.Len))
                {
                    grp.Pieces.Add(new CutPiece
                    {
                        Label = $"{g.Key.Spec} L{lg.Key.Len.ToString("0.#", CultureInfo.InvariantCulture)}",
                        LengthMm = lg.Key.Len,
                        Qty = lg.Sum(m => Math.Max(1, m.Qty)),
                        EndCuts = lg.Key.Ends
                    });
                }
                result.Add(grp);
            }
            return result;
        }
    }
}
