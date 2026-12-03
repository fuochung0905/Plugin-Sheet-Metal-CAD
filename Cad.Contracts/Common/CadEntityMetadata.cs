using System;
using System.Text.Json.Serialization;

namespace Cad.Contracts.Common
{
    public enum CadModuleKind
    {
        SheetMetal,
        Mechanical,
        ScanToCad,
        PressureVessel
    }

    public sealed class CadEntityMetadata
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public CadModuleKind Module { get; set; }
        public string EntityType { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Layer { get; set; } = string.Empty;
        public string GroupTag { get; set; } = string.Empty;
        public string ParametersJson { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Metadata cơ khí dùng chung cho toàn hệ thống, lưu trong ExtensionDictionary/Xrecord (JSON).
    /// Mọi trường mới đều có giá trị mặc định nên DWG cũ vẫn đọc được.
    ///   Định danh & phân cấp : PartId, ParentId, AssemblyId, RootAssemblyId
    ///   Phân loại & nguồn tạo: Module, Category (Role chi tiết), Role, CommandName
    ///   Quy cách & vật liệu  : Spec (= SpecCode), Standard, Material, DensityKgM3, CutLengthMm, DiameterMm, StationMm, Qty
    ///   Không gian & trạng thái: AxisOrigin (= AnchorOrigin), AxisDir, IsDirty
    /// </summary>
    public sealed class MechanicalPartMeta
    {
        /// <summary>Phiên bản schema metadata (tăng khi đổi cấu trúc).</summary>
        public int SchemaVersion { get; set; } = 2;

        // ---------- Định danh & phân cấp ----------
        public string PartId { get; set; } = Guid.NewGuid().ToString("N");
        /// <summary>PartId của cấu kiện cha trực tiếp (rỗng nếu là gốc).</summary>
        public string ParentId { get; set; } = string.Empty;
        /// <summary>Cụm (assembly) chứa cấu kiện, ví dụ một khung máy (FrameId).</summary>
        public string AssemblyId { get; set; } = string.Empty;
        /// <summary>Cụm gốc cao nhất của cây (máy hoàn chỉnh).</summary>
        public string RootAssemblyId { get; set; } = string.Empty;

        // ---------- Phân loại & nguồn tạo ----------
        /// <summary>Phân hệ: xem <see cref="MechModule"/>.</summary>
        public string Module { get; set; } = string.Empty;
        /// <summary>Loại cấu kiện: Shaft, Rail, BallScrew, Flange, Plate, Pipe, FrameMember, Bearing, Fastener...</summary>
        public string Category { get; set; } = string.Empty;
        /// <summary>Vai trò trong cụm: xem <see cref="PartRole"/>.</summary>
        public string Role { get; set; } = string.Empty;
        /// <summary>Lệnh AutoCAD đã sinh ra cấu kiện (FRAME_GEN, BOLT_GEN...).</summary>
        public string CommandName { get; set; } = string.Empty;

        // ---------- Quy cách & vật liệu ----------
        /// <summary>Mã quy cách (SpecCode): HGR20, SFU2005, DN50 SCH40, 4040, SHS 100x100x4...</summary>
        public string Spec { get; set; } = string.Empty;
        /// <summary>Tiêu chuẩn: DIN, ISO, ASME, TCVN, JIS...</summary>
        public string Standard { get; set; } = string.Empty;
        public string Material { get; set; } = "Tiêu chuẩn";      // e.g. Nhôm 6063-T5, Thép SS400, Thép 45#, Inox 304
        /// <summary>Khối lượng riêng (kg/m³). 0 = tra theo Material.</summary>
        public double DensityKgM3 { get; set; }

        public double DiameterMm { get; set; }
        public double SectionSizeMm { get; set; }
        public double LengthMm { get; set; }
        /// <summary>Chiều dài cắt thực tế (sau lùi đầu/cắt vát + khe hở). 0 = dùng LengthMm.</summary>
        public double CutLengthMm { get; set; }
        /// <summary>Vị trí dọc trục cha (mm) — dùng cho ổ bi/then/phe trên trục, nozzle trên thân bồn...</summary>
        public double StationMm { get; set; }
        public double UnitMassKg { get; set; }
        /// <summary>Kiểu cắt hai đầu cho phiếu cắt: "0°/0°", "45°/45°", "45°/0°"... (rỗng = cắt thẳng).</summary>
        public string EndCuts { get; set; } = string.Empty;
        /// <summary>Số nhát chấn (chi tiết tôn chấn).</summary>
        public int BendCount { get; set; }
        /// <summary>Số lượng mà entity này đại diện (mặc định 1).</summary>
        public int Qty { get; set; } = 1;

        // ---------- Phát hành ----------
        /// <summary>Cụm đã phát hành cho xưởng: không cho dời/sửa bằng lệnh thường (PART_RELEASE để mở khoá).</summary>
        public bool Released { get; set; }
        public string ReleasedRevision { get; set; } = string.Empty;

        // ---------- Mã chi tiết ----------
        /// <summary>Mã chi tiết theo quy tắc công ty (PART_NUMBER) — dùng chung cho BOM, balloon, khung tên, tên file DXF.</summary>
        public string PartNumber { get; set; } = string.Empty;

        // ---------- Dung sai / mua ngoài ----------
        /// <summary>Kiểu lắp ISO 286 gắn bởi FIT_ASSIGN, vd "Ø30 H7/k6".</summary>
        public string FitCode { get; set; } = string.Empty;
        /// <summary>Sai lệch & ghi chú lắp ghép để in lên bản vẽ chi tiết.</summary>
        public string FitNote { get; set; } = string.Empty;
        /// <summary>Nhà cung cấp (hàng mua ngoài) — PART_TAG_VENDOR.</summary>
        public string Vendor { get; set; } = string.Empty;
        /// <summary>Mã hàng của nhà cung cấp.</summary>
        public string VendorPartNumber { get; set; } = string.Empty;
        /// <summary>Đơn giá mua (VNĐ) nếu có — MACHINE_QUOTE ưu tiên giá này.</summary>
        public double UnitPrice { get; set; }

        // ---------- Không gian ----------
        public double AxisOriginX { get; set; }
        public double AxisOriginY { get; set; }
        public double AxisOriginZ { get; set; }

        public double AxisDirX { get; set; } = 1.0;
        public double AxisDirY { get; set; }
        public double AxisDirZ { get; set; }

        // ---------- Trạng thái ----------
        /// <summary>true khi cấu kiện cha đã bị sửa và cấu kiện này cần cập nhật lại.</summary>
        public bool IsDirty { get; set; }
        /// <summary>Lý do đánh dấu dirty (lệnh/cấu kiện cha đã thay đổi).</summary>
        public string DirtyReason { get; set; } = string.Empty;

        /// <summary>Tham số lệnh sinh ra cụm (JSON) để dựng lại khi thay quy cách (PART_REPLACE).</summary>
        public string RebuildJson { get; set; } = string.Empty;
        /// <summary>Thứ tự cấu kiện trong phương án dựng — dùng giữ PartId khi dựng lại.</summary>
        public int RebuildIndex { get; set; } = -1;
        /// <summary>Ma trận đặt (16 số, hàng trước) từ toạ độ cục bộ khi dựng sang WCS.</summary>
        public double[] PlacementMatrix { get; set; } = Array.Empty<double>();
        /// <summary>Dấu vị trí lúc ghi metadata lần cuối (16 số): block/đường tròn = ma trận đầy đủ, solid = dời tâm bao.</summary>
        public double[] GeometryFrame { get; set; } = Array.Empty<double>();
        /// <summary>Kích thước bao (X, Y, Z) lúc ghi lần cuối — phân biệt "dời chỗ" với "đổi kích thước".</summary>
        public double[] GeometrySize { get; set; } = Array.Empty<double>();
        /// <summary>Dấu vị trí của cấu kiện CHA tại lần đồng bộ cuối (16 số). Khác GeometryFrame hiện tại của cha ⇒ con cần cập nhật.</summary>
        public double[] ParentFrameAtSync { get; set; } = Array.Empty<double>();
        /// <summary>Kích thước bao của cha tại lần đồng bộ cuối.</summary>
        public double[] ParentSizeAtSync { get; set; } = Array.Empty<double>();
        /// <summary>Dấu vị trí của CHÍNH chi tiết này tại lần đồng bộ cuối (đi cặp với ParentFrameAtSync).</summary>
        public double[] OwnFrameAtSync { get; set; } = Array.Empty<double>();

        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
        public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>Trạng thái "cần cập nhật" suy ra lúc quét bản vẽ (so dấu vị trí với cha) — chỉ trong bộ nhớ, không lưu.</summary>
        [JsonIgnore]
        public bool DerivedDirty { get; set; }
        [JsonIgnore]
        public string DerivedDirtyReason { get; set; } = string.Empty;
        /// <summary>Chi tiết cần cập nhật: cờ cũ lưu trong DWG (dữ liệu trước đây) hoặc suy ra từ dấu vị trí.</summary>
        [JsonIgnore]
        public bool NeedsUpdate => IsDirty || DerivedDirty;
        [JsonIgnore]
        public string UpdateReason => IsDirty && !string.IsNullOrEmpty(DirtyReason) ? DirtyReason : DerivedDirtyReason;

        /// <summary>Chiều dài dùng cho BOM/cắt: CutLengthMm nếu có, ngược lại LengthMm.</summary>
        [JsonIgnore]
        public double EffectiveCutLengthMm => CutLengthMm > 0 ? CutLengthMm : LengthMm;

        public MechanicalPartMeta Clone() => (MechanicalPartMeta)MemberwiseClone();
    }

    /// <summary>Hằng số phân hệ cho <see cref="MechanicalPartMeta.Module"/>.</summary>
    public static class MechModule
    {
        public const string Frame = "Frame";
        public const string MechPart = "MechPart";
        public const string Motion = "Motion";
        public const string Piping = "Piping";
        public const string Pneumatic = "Pneumatic";
        public const string DraftingBom = "DraftingBom";
        public const string SheetMetal = "SheetMetal";
        public const string ScanToCad = "ScanToCad";
        public const string PressureVessel = "PressureVessel";

        /// <summary>Suy ra phân hệ từ Category khi lệnh cũ chưa ghi Module.</summary>
        public static string FromCategory(string? category)
        {
            switch ((category ?? string.Empty).Trim())
            {
                case "FrameMember": case "FrameFoot": case "FrameAccessory": case "Bracket":
                case "Plate": case "Guard": case "Caster": case "Weld":
                    return Frame;
                case "Shaft": case "Bearing": case "Key": case "Circlip": case "Gear": case "Pulley":
                case "Sprocket": case "Coupling": case "Gearbox": case "Motor":
                case "Rail": case "BallScrew": case "Conveyor":
                    return Motion;
                case "Pipe": case "PipeFitting": case "Elbow":
                    return Piping;
                case "SheetPart":
                    return SheetMetal;
                case "Valve": case "Cylinder": case "Frl": case "Sensor": case "ControlBox":
                    return Pneumatic;
                case "Fastener": case "Hole": case "Flange": case "Gusset":
                    return MechPart;
                default:
                    return string.Empty;
            }
        }
    }

    /// <summary>Hằng số vai trò cho <see cref="MechanicalPartMeta.Role"/>.</summary>
    public static class PartRole
    {
        public const string Assembly = "Assembly";     // nút cụm (không phải vật thể sản xuất)
        public const string Member = "Member";         // thanh khung, trục, ống...
        public const string Accessory = "Accessory";   // ke góc, nắp bịt, chân tăng chỉnh...
        public const string Fastener = "Fastener";     // bu lông, đai ốc, vòng đệm
        public const string Feature = "Feature";       // lỗ, rãnh (không tính BOM)
        public const string Purchased = "Purchased";   // linh kiện mua sẵn: ổ bi, motor, van...
        public const string Fabricated = "Fabricated"; // chi tiết gia công: bản mã, mặt bích...

        public static bool IsBomItem(string? role) => role is not (Assembly or Feature);

        /// <summary>Suy ra vai trò mặc định từ Category khi lệnh chưa ghi Role.</summary>
        public static string FromCategory(string? category)
        {
            switch ((category ?? string.Empty).Trim())
            {
                case "Assembly": return Assembly;
                case "Fastener": return Fastener;
                case "Hole": return Feature;
                case "FrameMember": case "Shaft": case "Pipe": case "Rail": case "BallScrew":
                    return Member;
                case "FrameAccessory": case "FrameFoot": case "Caster": case "Guard":
                    return Accessory;
                case "Bearing": case "Motor": case "Gearbox": case "Coupling": case "Key": case "Circlip":
                case "Valve": case "Cylinder": case "Frl": case "Sensor": case "ControlBox": case "PipeFitting":
                    return Purchased;
                case "Plate": case "Bracket": case "Flange": case "Gusset": case "Gear": case "Pulley": case "Sprocket":
                case "SheetPart":
                    return Fabricated;
                default:
                    return string.Empty;
            }
        }
    }
}
