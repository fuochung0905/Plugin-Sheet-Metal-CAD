using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cad.Geometry.Mechanical
{
    /// <summary>Kiểu hình dựng đơn giản (khối bao) cho linh kiện mua ngoài — đủ để bố trí, kiểm tra va chạm, BOM.</summary>
    public enum VendorGeometryKind { Box, Cylinder, PneumaticCylinder, LinearBlock, Rail, LevelingFoot, Caster }

    /// <summary>Một mã hàng của nhà cung cấp.</summary>
    public sealed class VendorItem
    {
        public string Vendor { get; set; } = string.Empty;
        public string PartNumber { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        /// <summary>Nhóm hiển thị: Xi lanh khí, Ray dẫn hướng, Con trượt, Động cơ, Chân tăng chỉnh, Bánh xe, Bản lề, Tay nắm, Cảm biến…</summary>
        public string Category { get; set; } = string.Empty;
        [JsonConverter(typeof(JsonStringEnumConverter))]
        public VendorGeometryKind Geometry { get; set; } = VendorGeometryKind.Box;
        /// <summary>Kích thước dựng hình (mm), khóa theo kiểu hình: L/W/H, D/L, Bore/Rod/Body/Stroke/Square…</summary>
        public Dictionary<string, double> Dimensions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public double MassKg { get; set; }
        public double UnitPrice { get; set; }
        public string Note { get; set; } = string.Empty;
        /// <summary>true = sinh từ quy tắc mã của dòng sản phẩm (kích thước/khối lượng tham khảo); false = khai báo trong file của công ty.</summary>
        [JsonIgnore]
        public bool Generated { get; set; }

        public string DisplayName => $"{Vendor} {PartNumber} — {Name}";
        public double Dimension(string key, double fallback = 0) => Dimensions.TryGetValue(key, out double value) ? value : fallback;
    }

    public sealed class VendorCatalogFile
    {
        public List<VendorItem> Items { get; set; } = new();
    }

    /// <summary>
    /// Thư viện linh kiện mua ngoài: dòng sản phẩm có quy tắc mã (Airtac SC, Hiwin HG…) sinh tự động + mã hàng công ty khai báo
    /// trong %AppData%\MasterCAD\vendor-catalog.json (ưu tiên khi trùng mã). Kích thước sinh tự động là khối bao tham khảo.
    /// </summary>
    public static class VendorCatalog
    {
        public static readonly int[] StandardCylinderStrokes = { 25, 50, 75, 100, 125, 150, 200, 250, 300, 400, 500 };

        // ISO 15552 (thân vuông định hình): bore → (cạnh vuông, chiều dài thân không gồm hành trình, Ø cần, khối lượng 0 hành trình kg, kg/100 mm hành trình)
        private static readonly (int Bore, double Square, double BodyLength, double Rod, double BaseMassKg, double MassPer100MmKg)[] Iso15552 =
        {
            (32, 45, 94, 12, 0.45, 0.12), (40, 52, 105, 16, 0.65, 0.17), (50, 64, 106, 20, 0.95, 0.24),
            (63, 75, 121, 20, 1.35, 0.27), (80, 94, 128, 25, 2.20, 0.39), (100, 112, 138, 25, 3.10, 0.45),
        };

        // Hiwin HG (con trượt mặt bích-ngắn CA / ray HGR): size → (W khối, H tổng, L khối, W ray, H ray, kg khối, kg/m ray)
        private static readonly (int Size, double BlockWidth, double TotalHeight, double BlockLength, double RailWidth, double RailHeight, double BlockMassKg, double RailMassPerMeter)[] HiwinHg =
        {
            (15, 34, 28, 61.4, 15, 15, 0.18, 1.45), (20, 44, 30, 77.5, 20, 17.5, 0.30, 2.21),
            (25, 48, 40, 84.0, 23, 22, 0.51, 3.21), (30, 60, 45, 97.4, 28, 26, 0.88, 4.47),
        };

        public static readonly int[] StandardRailLengths = { 300, 400, 500, 600, 800, 1000, 1200, 1500, 2000 };

        /// <summary>Mọi mã sinh từ quy tắc dòng sản phẩm.</summary>
        public static List<VendorItem> BuiltInItems()
        {
            var items = new List<VendorItem>();
            foreach (var cylinder in Iso15552)
                foreach (int stroke in StandardCylinderStrokes)
                    items.Add(new VendorItem
                    {
                        Vendor = "Airtac", PartNumber = $"SC{cylinder.Bore}X{stroke}", Category = "Xi lanh khí",
                        Name = $"Xi lanh ISO 15552 Ø{cylinder.Bore} hành trình {stroke}",
                        Geometry = VendorGeometryKind.PneumaticCylinder,
                        Dimensions = new(StringComparer.OrdinalIgnoreCase)
                        {
                            ["Bore"] = cylinder.Bore, ["Square"] = cylinder.Square, ["Body"] = cylinder.BodyLength, ["Rod"] = cylinder.Rod, ["Stroke"] = stroke
                        },
                        MassKg = Math.Round(cylinder.BaseMassKg + cylinder.MassPer100MmKg * stroke / 100.0, 2),
                        Note = "Khối bao theo ISO 15552 — kích thước lắp tham khảo, đối chiếu catalog Airtac SC.",
                        Generated = true
                    });

            foreach (var guide in HiwinHg)
            {
                items.Add(new VendorItem
                {
                    Vendor = "Hiwin", PartNumber = $"HGH{guide.Size}CA", Category = "Con trượt", Name = $"Con trượt HG{guide.Size} mặt bích hẹp",
                    Geometry = VendorGeometryKind.LinearBlock,
                    Dimensions = new(StringComparer.OrdinalIgnoreCase) { ["W"] = guide.BlockWidth, ["H"] = guide.TotalHeight, ["L"] = guide.BlockLength, ["RailH"] = guide.RailHeight },
                    MassKg = guide.BlockMassKg, Note = "Kích thước tham khảo catalog Hiwin HG.", Generated = true
                });
                foreach (int length in StandardRailLengths)
                    items.Add(new VendorItem
                    {
                        Vendor = "Hiwin", PartNumber = $"HGR{guide.Size}R{length}", Category = "Ray dẫn hướng", Name = $"Ray HG{guide.Size} dài {length}",
                        Geometry = VendorGeometryKind.Rail,
                        Dimensions = new(StringComparer.OrdinalIgnoreCase) { ["W"] = guide.RailWidth, ["H"] = guide.RailHeight, ["L"] = length },
                        MassKg = Math.Round(guide.RailMassPerMeter * length / 1000.0, 2), Note = "Kích thước tham khảo catalog Hiwin HGR.", Generated = true
                    });
            }

            foreach (int thread in new[] { 10, 12, 16, 20 })
            {
                double baseDiameter = thread switch { 10 => 60, 12 => 80, 16 => 100, _ => 120 };
                items.Add(new VendorItem
                {
                    Vendor = "Thông dụng", PartNumber = $"LF-M{thread}-D{baseDiameter:0}", Category = "Chân tăng chỉnh",
                    Name = $"Chân tăng chỉnh M{thread} đế Ø{baseDiameter:0}", Geometry = VendorGeometryKind.LevelingFoot,
                    Dimensions = new(StringComparer.OrdinalIgnoreCase) { ["Thread"] = thread, ["BaseD"] = baseDiameter, ["H"] = 80 + thread * 2, ["BaseH"] = 18 },
                    MassKg = Math.Round(0.15 + baseDiameter * 0.004, 2), Note = "Kiểu chân xoay đế cao su — đối chiếu nhà cung cấp.", Generated = true
                });
            }

            foreach (int wheel in new[] { 50, 75, 100, 125 })
                items.Add(new VendorItem
                {
                    Vendor = "Thông dụng", PartNumber = $"CST-{wheel}-B", Category = "Bánh xe", Name = $"Bánh xe xoay có khóa Ø{wheel}",
                    Geometry = VendorGeometryKind.Caster,
                    Dimensions = new(StringComparer.OrdinalIgnoreCase) { ["WheelD"] = wheel, ["WheelW"] = wheel * 0.32, ["H"] = wheel * 1.28, ["Plate"] = wheel * 0.9 },
                    MassKg = Math.Round(wheel * 0.006, 2), Note = "Tải định mức tham khảo ~" + (wheel * 0.8).ToString("0", CultureInfo.InvariantCulture) + " kg/bánh.", Generated = true
                });
            return items;
        }

        /// <summary>Gộp mã của công ty (file JSON) lên trên mã sinh tự động; trùng (Vendor + PartNumber) thì lấy của công ty.</summary>
        public static List<VendorItem> Merge(IEnumerable<VendorItem> builtIn, IEnumerable<VendorItem> company)
        {
            var merged = new Dictionary<string, VendorItem>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in builtIn) merged[$"{item.Vendor}|{item.PartNumber}"] = item;
            foreach (var item in company.Where(item => !string.IsNullOrWhiteSpace(item.PartNumber))) merged[$"{item.Vendor}|{item.PartNumber}"] = item;
            return merged.Values.OrderBy(item => item.Category).ThenBy(item => item.Vendor).ThenBy(item => item.PartNumber, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static VendorCatalogFile ParseFile(string json) =>
            JsonSerializer.Deserialize<VendorCatalogFile>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
            ?? new VendorCatalogFile();

        /// <summary>File mẫu cho công ty: vài mã minh hoạ để sửa theo nhà cung cấp thật.</summary>
        public static string SampleFileJson() => JsonSerializer.Serialize(new VendorCatalogFile
        {
            Items =
            {
                new VendorItem
                {
                    Vendor = "NCC-Mẫu", PartNumber = "MOTOR-0.4KW-I20", Name = "Động cơ giảm tốc 0.4 kW i=20 (mẫu — sửa theo NCC)", Category = "Động cơ",
                    Geometry = VendorGeometryKind.Box, Dimensions = new() { ["L"] = 330, ["W"] = 140, ["H"] = 180 }, MassKg = 12, UnitPrice = 3500000
                },
                new VendorItem
                {
                    Vendor = "NCC-Mẫu", PartNumber = "SENSOR-M12-PNP", Name = "Cảm biến tiệm cận M12 PNP (mẫu)", Category = "Cảm biến",
                    Geometry = VendorGeometryKind.Cylinder, Dimensions = new() { ["D"] = 12, ["L"] = 60 }, MassKg = 0.05, UnitPrice = 250000
                }
            }
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
