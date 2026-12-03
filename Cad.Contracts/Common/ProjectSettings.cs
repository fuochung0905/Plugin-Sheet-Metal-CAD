using System.Collections.Generic;

namespace Cad.Contracts.Common
{
    /// <summary>Một lần sửa đổi bản vẽ (bảng revision).</summary>
    public sealed class RevisionEntry
    {
        public string Revision { get; set; } = "A";
        public string Date { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public string Approver { get; set; } = string.Empty;
    }

    /// <summary>Cấu hình chung của dự án/máy, lưu trong DWG — các lệnh dùng làm giá trị mặc định để cả máy thống nhất.</summary>
    public sealed class ProjectSettings
    {
        public string ProjectName { get; set; } = string.Empty;
        public string Customer { get; set; } = string.Empty;
        public string Designer { get; set; } = string.Empty;

        public string StructuralSteelMaterial { get; set; } = "Thép SS400";
        public string AluminumMaterial { get; set; } = "Nhôm 6063-T5";
        public string SheetMaterial { get; set; } = "Thép SS400";
        public double SheetThicknessMillimeters { get; set; } = 2.0;
        /// <summary>Cấp bền bu lông: 8.8, 10.9, 12.9, A2-70, A4-80.</summary>
        public string FastenerGrade { get; set; } = "8.8";

        /// <summary>Chiều dài cây phôi mua (mm), nhiều loại cách nhau dấu phẩy.</summary>
        public string StockBarLengths { get; set; } = "6000";
        public double SawKerfMillimeters { get; set; } = 3.0;
        public double TrimStartMillimeters { get; set; } = 10.0;

        /// <summary>Độ võng cho phép của thanh ngang: L / giá trị này (máy thường 500).</summary>
        public double DeflectionLimitRatio { get; set; } = 500.0;

        // ---------- Đánh mã ----------
        /// <summary>Mã dự án ngắn dùng trong mã chi tiết, vd "DA01".</summary>
        public string ProjectCode { get; set; } = "DA01";
        /// <summary>Mẫu mã chi tiết: {DuAn} {Nhom} {STT} (STT 3 chữ số), vd "{DuAn}-{Nhom}-{STT}".</summary>
        public string PartNumberPattern { get; set; } = "{DuAn}-{Nhom}-{STT}";
        /// <summary>Đánh mã cả bu lông/đai ốc/vòng đệm tiêu chuẩn (thường không cần).</summary>
        public bool NumberStandardParts { get; set; }
        /// <summary>File kho phôi dư dùng chung (CSV, nên đặt trên ổ mạng). Trống = %AppData%\MasterCAD\phoi-du.csv.</summary>
        public string RemnantInventoryPath { get; set; } = string.Empty;
        /// <summary>Lịch sử sửa đổi bản vẽ (mới nhất ở cuối).</summary>
        public List<RevisionEntry> Revisions { get; set; } = new();
    }
}
