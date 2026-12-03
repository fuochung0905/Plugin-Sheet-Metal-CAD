using System;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>PROJECT_SETTINGS — cấu hình chung của máy lưu ngay trong DWG (vật liệu, cấp bền, cây phôi, mạch cưa…).</summary>
    public class ProjectCommands
    {
        private const string CacheKey = "PROJECT_SETTINGS";

        /// <summary>Các ô của lệnh khác lấy mặc định từ cấu hình dự án — xoá giá trị nhớ để mặc định mới có hiệu lực.</summary>
        private static readonly (string CommandKey, string FieldKey)[] DependentFields =
        {
            ("BOLT_GEN", "grade"),
            ("MACHINE_BOM", "stock"), ("MACHINE_BOM", "kerf"), ("MACHINE_BOM", "trim"),
            ("CUT_OPTIMIZE", "stock"), ("CUT_OPTIMIZE", "kerf"), ("CUT_OPTIMIZE", "trim"),
            ("BEAM_CHECK", "limit"),
        };

        [CommandMethod("PROJECT_SETTINGS")]
        public void ProjectSettingsCommand()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;

            var current = ProjectSettingsService.Read(document.Database);
            foreach (var fieldKey in new[] { "name", "customer", "designer", "steel", "alu", "sheet", "sheetT", "grade", "stock", "kerf", "trim", "limit", "remnantPath" })
                ComponentParamsDialog.ForgetCachedField(CacheKey, fieldKey);

            var materialNames = MechanicalStandardsCatalog.Materials.Select(material => material.Name).ToArray();
            string[] WithCurrent(string currentValue) =>
                materialNames.Contains(currentValue) ? materialNames : new[] { currentValue }.Concat(materialNames).ToArray();

            var dialog = ComponentParamsDialog.Prompt(
                CacheKey,
                "Cấu Hình Dự Án (PROJECT_SETTINGS)",
                "Lưu trong bản vẽ này. Các lệnh FRAME_GEN, BOLT_GEN, MACHINE_BOM, CUT_OPTIMIZE, BEAM_CHECK lấy làm giá trị mặc định.",
                ParamFieldSpec.Str("name", "Tên dự án / máy", current.ProjectName),
                ParamFieldSpec.Str("customer", "Khách hàng", current.Customer),
                ParamFieldSpec.Str("designer", "Người thiết kế", current.Designer),
                ParamFieldSpec.Combo("steel", "Vật liệu thép hộp khung", WithCurrent(current.StructuralSteelMaterial), current.StructuralSteelMaterial),
                ParamFieldSpec.Combo("alu", "Vật liệu nhôm định hình", WithCurrent(current.AluminumMaterial), current.AluminumMaterial),
                ParamFieldSpec.Combo("sheet", "Vật liệu tôn mặc định", WithCurrent(current.SheetMaterial), current.SheetMaterial),
                ParamFieldSpec.Num("sheetT", "Chiều dày tôn mặc định", current.SheetThicknessMillimeters),
                ParamFieldSpec.Combo("grade", "Cấp bền bu lông", new[] { "8.8", "10.9", "12.9", "A2-70", "A4-80" }, current.FastenerGrade),
                ParamFieldSpec.Str("stock", "Cây phôi mua (mm, vd 6000,5800)", current.StockBarLengths),
                ParamFieldSpec.Num("kerf", "Mạch cưa", current.SawKerfMillimeters),
                ParamFieldSpec.Num("trim", "Bỏ đầu thanh", current.TrimStartMillimeters),
                ParamFieldSpec.Num("limit", "Độ võng cho phép L/…", current.DeflectionLimitRatio, ""),
                ParamFieldSpec.Str("remnantPath", "File kho phôi dư chung (trống = máy này)", current.RemnantInventoryPath));
            if (dialog == null) return;

            var updated = new ProjectSettings
            {
                ProjectName = dialog.GetString("name", current.ProjectName).Trim(),
                Customer = dialog.GetString("customer", current.Customer).Trim(),
                Designer = dialog.GetString("designer", current.Designer).Trim(),
                StructuralSteelMaterial = dialog.GetString("steel", current.StructuralSteelMaterial),
                AluminumMaterial = dialog.GetString("alu", current.AluminumMaterial),
                SheetMaterial = dialog.GetString("sheet", current.SheetMaterial),
                SheetThicknessMillimeters = Math.Max(0.1, dialog.GetDouble("sheetT", current.SheetThicknessMillimeters)),
                FastenerGrade = dialog.GetString("grade", current.FastenerGrade),
                StockBarLengths = dialog.GetString("stock", current.StockBarLengths).Trim(),
                SawKerfMillimeters = Math.Max(0, dialog.GetDouble("kerf", current.SawKerfMillimeters)),
                TrimStartMillimeters = Math.Max(0, dialog.GetDouble("trim", current.TrimStartMillimeters)),
                DeflectionLimitRatio = Math.Max(50, dialog.GetDouble("limit", current.DeflectionLimitRatio)),
                RemnantInventoryPath = dialog.GetString("remnantPath", current.RemnantInventoryPath).Trim().Trim('"'),
                ProjectCode = current.ProjectCode,
                PartNumberPattern = current.PartNumberPattern,
                NumberStandardParts = current.NumberStandardParts,
                Revisions = current.Revisions,
            };

            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                ProjectSettingsService.Write(document.Database, transaction, updated);
                transaction.Commit();
            }

            foreach (var (commandKey, fieldKey) in DependentFields)
                ComponentParamsDialog.ForgetCachedField(commandKey, fieldKey);

            document.Editor.WriteMessage($"\n[PROJECT_SETTINGS] Đã lưu cấu hình dự án \"{updated.ProjectName}\" vào bản vẽ. " +
                                         $"Thép: {updated.StructuralSteelMaterial}, nhôm: {updated.AluminumMaterial}, bu lông {updated.FastenerGrade}, " +
                                         $"phôi {updated.StockBarLengths} mm, mạch cưa {updated.SawKerfMillimeters:0.#} mm.");
        }
    }
}
