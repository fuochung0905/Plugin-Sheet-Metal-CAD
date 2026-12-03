using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCAD.Shared.Utils
{
    /// <summary>Quy định một layer trong chuẩn công ty: màu, kiểu nét, độ dày nét, mô tả.</summary>
    public sealed class LayerStandardEntry
    {
        public short Color { get; set; } = 7;
        public string Linetype { get; set; } = "Continuous";
        /// <summary>Độ dày nét theo 1/100 mm (25 = 0.25 mm). -3 = mặc định.</summary>
        public int Lineweight { get; set; } = -3;
        public string Description { get; set; } = string.Empty;
        public bool Plot { get; set; } = true;
    }

    public static class LayerHelper
    {
        private static Dictionary<string, LayerStandardEntry>? _standard;

        /// <summary>File chuẩn layer của công ty: %AppData%\MasterCAD\layer-standard.json (tự tạo bản mặc định).</summary>
        public static string StandardFilePath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MasterCAD", "layer-standard.json");

        public static ObjectId EnsureLayer(Database db, Transaction tr, string layerName, short colorIndex = 7)
        {
            var layerTable = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (layerTable.Has(layerName))
            {
                return layerTable[layerName];
            }

            var standard = LoadStandard();
            standard.TryGetValue(layerName, out var entry);

            layerTable.UpgradeOpen();
            var layerRecord = new LayerTableRecord
            {
                Name = layerName,
                Color = Color.FromColorIndex(ColorMethod.ByAci, entry?.Color ?? colorIndex),
                IsPlottable = entry?.Plot ?? true
            };
            if (entry != null)
            {
                if (!string.IsNullOrEmpty(entry.Description)) layerRecord.Description = entry.Description;
                if (entry.Lineweight != -3 && Enum.IsDefined(typeof(LineWeight), entry.Lineweight)) layerRecord.LineWeight = (LineWeight)entry.Lineweight;
                var linetypeId = EnsureLinetype(db, tr, entry.Linetype);
                if (!linetypeId.IsNull) layerRecord.LinetypeObjectId = linetypeId;
            }

            var layerId = layerTable.Add(layerRecord);
            tr.AddNewlyCreatedDBObject(layerRecord, true);
            return layerId;
        }

        /// <summary>Áp chuẩn layer cho các layer đã có trong bản vẽ. Trả về số layer đã chỉnh.</summary>
        public static int ApplyStandardToDrawing(Database db, Transaction tr)
        {
            _standard = null; // đọc lại file mới nhất
            var standard = LoadStandard();
            var layerTable = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            int updatedCount = 0;
            foreach (var pair in standard)
            {
                if (!layerTable.Has(pair.Key)) continue;
                var layerRecord = (LayerTableRecord)tr.GetObject(layerTable[pair.Key], OpenMode.ForWrite);
                layerRecord.Color = Color.FromColorIndex(ColorMethod.ByAci, pair.Value.Color);
                layerRecord.IsPlottable = pair.Value.Plot;
                if (!string.IsNullOrEmpty(pair.Value.Description)) layerRecord.Description = pair.Value.Description;
                if (pair.Value.Lineweight != -3 && Enum.IsDefined(typeof(LineWeight), pair.Value.Lineweight)) layerRecord.LineWeight = (LineWeight)pair.Value.Lineweight;
                var linetypeId = EnsureLinetype(db, tr, pair.Value.Linetype);
                if (!linetypeId.IsNull) layerRecord.LinetypeObjectId = linetypeId;
                updatedCount++;
            }
            return updatedCount;
        }

        public static Dictionary<string, LayerStandardEntry> LoadStandard()
        {
            if (_standard != null) return _standard;
            try
            {
                if (!File.Exists(StandardFilePath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(StandardFilePath)!);
                    File.WriteAllText(StandardFilePath, JsonSerializer.Serialize(DefaultStandard(),
                        new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
                }
                _standard = JsonSerializer.Deserialize<Dictionary<string, LayerStandardEntry>>(File.ReadAllText(StandardFilePath))
                            ?? DefaultStandard();
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("LayerHelper", swallowedException);
                _standard = DefaultStandard();
            }
            _standard = new Dictionary<string, LayerStandardEntry>(_standard, StringComparer.OrdinalIgnoreCase);
            return _standard;
        }

        private static ObjectId EnsureLinetype(Database db, Transaction tr, string linetypeName)
        {
            if (string.IsNullOrWhiteSpace(linetypeName)) return ObjectId.Null;
            try
            {
                var linetypeTable = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
                if (!linetypeTable.Has(linetypeName))
                {
                    try { db.LoadLineTypeFile(linetypeName, "acadiso.lin"); }
                    catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("LayerHelper", swallowedException); db.LoadLineTypeFile(linetypeName, "acad.lin"); }
                }
                return linetypeTable.Has(linetypeName) ? linetypeTable[linetypeName] : ObjectId.Null;
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("LayerHelper", swallowedException);
                return ObjectId.Null;
            }
        }

        /// <summary>Chuẩn mặc định theo thói quen bản vẽ cơ khí (ISO 128): nét thấy dày 0.5, nét khuất/tâm mảnh.</summary>
        private static Dictionary<string, LayerStandardEntry> DefaultStandard() => new(StringComparer.OrdinalIgnoreCase)
        {
            ["MECH_FRAME"] = new() { Color = 3, Lineweight = 50, Description = "Thanh khung" },
            ["MECH_FASTENER"] = new() { Color = 7, Lineweight = 35, Description = "Bu lông, đai ốc, vòng đệm" },
            ["MECH_HOLE"] = new() { Color = 4, Lineweight = 25, Description = "Dấu lỗ (tâm & đường kính khoan)" },
            ["MECH_HOLE_CB"] = new() { Color = 8, Lineweight = 18, Description = "Vòng bậc lỗ" },
            ["MECH_CENTERLINE"] = new() { Color = 1, Linetype = "CENTER", Lineweight = 18, Description = "Đường tâm" },
            ["ISO_CENTER"] = new() { Color = 1, Linetype = "CENTER", Lineweight = 18, Description = "Đường tâm / dấu trọng tâm" },
            ["ISO_TEXT"] = new() { Color = 2, Lineweight = 25, Description = "Chữ ghi chú" },
            ["LASER_PARTS"] = new() { Color = 3, Lineweight = 25, Description = "Nét cắt laser (biên ngoài & lỗ)" },
            ["LASER_BEND_LINES"] = new() { Color = 6, Linetype = "DASHED", Lineweight = 18, Description = "Đường chấn (không cắt)" },
            ["LASER_TEXT"] = new() { Color = 2, Lineweight = 18, Description = "Ghi chú phôi (không cắt)", Plot = true }
        };
    }
}
