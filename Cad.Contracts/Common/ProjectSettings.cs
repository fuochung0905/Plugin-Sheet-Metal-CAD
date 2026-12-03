namespace Cad.Contracts.Common
{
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
    }
}
