using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

namespace AutoCAD.Shared.UI
{
    /// <summary>
    /// Plugin dựng & tính theo milimét. Bản vẽ có INSUNITS khác mm (inch, cm, m...) sẽ cho kích thước,
    /// khối lượng, chiều dài cắt sai hàng chục–hàng nghìn lần → hỏi xác nhận một lần cho mỗi bản vẽ.
    /// </summary>
    public static class DrawingUnitsGuard
    {
        private static readonly HashSet<string> Acknowledged = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Số mm của 1 đơn vị bản vẽ (0 nếu không xác định được).</summary>
        public static double MillimetersPerUnit(UnitsValue u) => u switch
        {
            UnitsValue.Millimeters => 1.0,
            UnitsValue.Undefined => 1.0,
            UnitsValue.Centimeters => 10.0,
            UnitsValue.Decimeters => 100.0,
            UnitsValue.Meters => 1000.0,
            UnitsValue.Inches => 25.4,
            UnitsValue.Feet => 304.8,
            UnitsValue.Microns => 0.001,
            _ => 0.0
        };

        public static string UnitName(UnitsValue u) => u switch
        {
            UnitsValue.Millimeters => "mm",
            UnitsValue.Centimeters => "cm",
            UnitsValue.Decimeters => "dm",
            UnitsValue.Meters => "m",
            UnitsValue.Inches => "inch",
            UnitsValue.Feet => "feet",
            UnitsValue.Undefined => "không khai báo",
            _ => u.ToString()
        };

        /// <summary>
        /// true = tiếp tục lệnh. Bản vẽ mm hoặc không khai báo: luôn tiếp tục.
        /// Đơn vị khác: hỏi [TiepTuc/DatMm/Huy] một lần cho mỗi bản vẽ.
        /// </summary>
        public static bool Confirm(Document? doc)
        {
            if (doc == null) return false;
            var u = doc.Database.Insunits;
            if (u == UnitsValue.Millimeters || u == UnitsValue.Undefined) return true;
            string key = doc.Name ?? string.Empty;
            if (Acknowledged.Contains(key)) return true;

            var ed = doc.Editor;
            double k = MillimetersPerUnit(u);
            ed.WriteMessage($"\n[Đơn vị] Bản vẽ khai báo INSUNITS = {UnitName(u)}" +
                            (k > 0 ? $" (1 đơn vị = {k:0.###} mm)." : ".") +
                            " Plugin dựng chi tiết, tính chiều dài cắt & khối lượng theo MILIMÉT.");
            var opt = new PromptKeywordOptions("\nTiếp tục dựng theo mm? [TiepTuc/DatMm/Huy] <Huy>: ") { AllowNone = true };
            opt.Keywords.Add("TiepTuc");
            opt.Keywords.Add("DatMm");
            opt.Keywords.Add("Huy");
            opt.Keywords.Default = "Huy";
            var r = ed.GetKeywords(opt);
            string pick = r.Status == PromptStatus.OK ? r.StringResult : "Huy";

            if (pick == "DatMm")
            {
                // Chỉ đổi khai báo đơn vị — KHÔNG co giãn hình đã có
                using (doc.LockDocument())
                    doc.Database.Insunits = UnitsValue.Millimeters;
                ed.WriteMessage("\n[Đơn vị] Đã đặt INSUNITS = mm (hình có sẵn không bị co giãn; dùng SCALE nếu bản vẽ gốc vẽ theo đơn vị khác).");
                return true;
            }
            if (pick == "TiepTuc")
            {
                Acknowledged.Add(key);
                return true;
            }
            ed.WriteMessage("\n[Đơn vị] Đã hủy lệnh.");
            return false;
        }

        /// <summary>Nhắc nhẹ khi mở/kích hoạt bản vẽ (không chặn).</summary>
        public static void Notify(Document? doc)
        {
            try
            {
                if (doc == null || doc.IsDisposed) return;
                var u = doc.Database.Insunits;
                if (u == UnitsValue.Millimeters) return;
                doc.Editor.WriteMessage(u == UnitsValue.Undefined
                    ? "\n[MasterCAD] Bản vẽ chưa khai báo đơn vị (INSUNITS) — plugin giả định milimét."
                    : $"\n[MasterCAD] Cảnh báo: bản vẽ dùng đơn vị {UnitName(u)}, plugin tính theo milimét.");
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("DrawingUnitsGuard", swallowedException);
                // Editor chưa sẵn sàng
            }
        }
    }
}
