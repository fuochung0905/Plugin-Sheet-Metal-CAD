using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using Cad.Geometry.Export;
using Cad.Geometry.Mechanical;
using MechanicalToolkit.Core;

namespace MechanicalToolkit
{
    /// <summary>MACHINE_QUOTE — báo giá máy từ BOM + bảng giá xưởng (vật tư, hàng mua, công cắt/hàn/sơn, lắp ráp, quản lý, lợi nhuận, VAT).</summary>
    public class QuoteCommands
    {
        public static string PriceListPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MasterCAD", "price-list.json");

        [CommandMethod("MACHINE_QUOTE", CommandFlags.UsePickSet)]
        public void MachineQuote()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            var priceList = LoadOrCreatePriceList(editor);
            if (priceList == null) return;

            ObjectId[]? selectedIds = null;
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0) selectedIds = implied.Value.GetObjectIds();
            if (selectedIds == null)
            {
                var options = new PromptSelectionOptions { MessageForAdding = "\nChọn cụm cần báo giá <Enter = toàn bản vẽ> hoặc [MoBangGia]: " };
                options.Keywords.Add("MoBangGia");
                options.KeywordInput += (sender, eventArguments) =>
                {
                    if (eventArguments.Input == "MoBangGia") ProductionReportService.TryOpenFile(PriceListPath);
                };
                var selection = editor.GetSelection(options);
                if (selection.Status == PromptStatus.OK) selectedIds = selection.Value.GetObjectIds();
                else if (selection.Status == PromptStatus.Cancel) return;
            }

            BomResult bom;
            using (var transaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                var parts = ProductionReportService.CollectParts(database, transaction, selectedIds, out _);
                transaction.Commit();
                if (parts.Count == 0)
                {
                    editor.WriteMessage("\n[MACHINE_QUOTE] Không có cấu kiện mang metadata cơ khí.");
                    return;
                }
                bom = BomBuilder.Build(parts);
            }

            var quote = QuoteBuilder.Build(bom, priceList);
            string currency = priceList.Currency;
            string Money(double amount) => amount.ToString("#,##0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " " + currency;

            editor.WriteMessage($"\n[MACHINE_QUOTE] {bom.Rows.Count} dòng vật tư, {bom.TotalMassKg:0.#} kg");
            editor.WriteMessage($"\n   Vật tư gia công     : {Money(quote.FabricatedMaterialCost)}");
            editor.WriteMessage($"\n   Hàng mua ngoài      : {Money(quote.PurchasedPartsCost)}");
            editor.WriteMessage($"\n   Công cắt ({quote.CutCount} nhát) : {Money(quote.CuttingCost)}");
            editor.WriteMessage($"\n   Công gia công/hàn   : {Money(quote.FabricationCost)}");
            editor.WriteMessage($"\n   Sơn / xử lý bề mặt  : {Money(quote.SurfaceTreatmentCost)}");
            editor.WriteMessage($"\n   Lắp ráp ({priceList.AssemblyLaborPercent:0.#}%)       : {Money(quote.AssemblyLaborCost)}");
            editor.WriteMessage($"\n   Quản lý ({priceList.OverheadPercent:0.#}%) + lợi nhuận ({priceList.ProfitPercent:0.#}%): {Money(quote.OverheadCost + quote.ProfitAmount)}");
            editor.WriteMessage($"\n   GIÁ CHƯA VAT        : {Money(quote.PriceBeforeVat)}");
            editor.WriteMessage($"\n   TỔNG (VAT {priceList.VatPercent:0.#}%)      : {Money(quote.TotalPrice)}");

            var missing = quote.MissingPrices.ToList();
            if (missing.Count > 0)
            {
                editor.WriteMessage($"\n   ! {missing.Count} dòng chưa có giá (tính 0) — bổ sung vào {PriceListPath} hoặc gắn đơn giá bằng PART_TAG_VENDOR:");
                foreach (var line in missing.Take(15))
                {
                    editor.WriteMessage($"\n     - {line.Bom.Category} {line.Bom.Spec} ({line.Bom.Material}) × {line.Bom.Qty}");
                    WarningCenter.Add("MACHINE_QUOTE", $"Chưa có giá: {line.Bom.Spec} ({line.Bom.Material})");
                }
            }

            string? excelPath = ProductionReportService.AskSavePath(ProductionReportService.DefaultExcelPath(database, "BaoGia"));
            if (excelPath == null) return;
            var projectSettings = ProjectSettingsService.Read(database);
            try
            {
                XlsxWriter.Write(excelPath, new List<XlsxSheet>
                {
                    BuildQuoteSheet(quote, $"BÁO GIÁ — {(string.IsNullOrWhiteSpace(projectSettings.ProjectName) ? Path.GetFileNameWithoutExtension(document.Name) : projectSettings.ProjectName)}" +
                                           $"{(string.IsNullOrWhiteSpace(projectSettings.Customer) ? "" : " — " + projectSettings.Customer)} — {DateTime.Now:dd/MM/yyyy}"),
                    ProductionReportService.BomSheet(bom, "BẢNG KÊ VẬT TƯ (kèm báo giá)")
                });
                editor.WriteMessage($"\n  → Đã xuất báo giá: {excelPath}");
                ProductionReportService.TryOpenFile(excelPath);
            }
            catch (IOException exception)
            {
                editor.WriteMessage($"\n  ! Không ghi được file (đang mở trong Excel?): {exception.Message}");
            }
        }

        private static XlsxSheet BuildQuoteSheet(QuoteResult quote, string title)
        {
            var sheet = new XlsxSheet
            {
                Name = "Báo giá",
                Title = title,
                Headers = new[] { "STT", "Nhóm", "Loại", "Quy cách", "Vật liệu", "Mã hàng", "SL", "Đơn giá", "Thành tiền", "Nguồn giá" },
                ColumnWidths = new double[] { 6, 11, 16, 32, 18, 16, 6, 14, 16, 18 }
            };
            foreach (var line in quote.Lines)
            {
                sheet.Rows.Add(new object?[]
                {
                    line.Bom.ItemNo, line.Bom.Procurement, line.Bom.Category, line.Bom.Spec, line.Bom.Material, line.Bom.VendorPartNumber,
                    line.Bom.Qty, line.UnitPrice > 0 ? line.UnitPrice : null, line.UnitPrice > 0 ? line.Amount : null,
                    string.IsNullOrEmpty(line.PriceSource) ? "CHƯA CÓ GIÁ" : line.PriceSource
                });
            }
            void Footer(string label, double amount) => sheet.FooterRows.Add(new object?[] { "", "", "", label, "", "", "", "", amount, "" });
            Footer("Vật tư gia công", quote.FabricatedMaterialCost);
            Footer("Hàng mua ngoài", quote.PurchasedPartsCost);
            Footer($"Công cắt ({quote.CutCount} nhát)", quote.CuttingCost);
            Footer("Công gia công / hàn", quote.FabricationCost);
            Footer("Sơn / xử lý bề mặt", quote.SurfaceTreatmentCost);
            Footer($"Lắp ráp ({quote.Prices.AssemblyLaborPercent:0.#}%)", quote.AssemblyLaborCost);
            Footer($"Chi phí quản lý ({quote.Prices.OverheadPercent:0.#}%)", quote.OverheadCost);
            Footer($"Lợi nhuận ({quote.Prices.ProfitPercent:0.#}%)", quote.ProfitAmount);
            Footer("GIÁ CHƯA VAT", quote.PriceBeforeVat);
            Footer($"VAT ({quote.Prices.VatPercent:0.#}%)", quote.VatAmount);
            Footer("TỔNG CỘNG", quote.TotalPrice);
            return sheet;
        }

        private static PriceList? LoadOrCreatePriceList(Editor editor)
        {
            try
            {
                if (!File.Exists(PriceListPath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(PriceListPath)!);
                    File.WriteAllText(PriceListPath, new PriceList().ToJson(), new UTF8Encoding(false));
                    editor.WriteMessage($"\n[MACHINE_QUOTE] Đã tạo bảng giá mẫu: {PriceListPath} — sửa giá theo xưởng rồi chạy lại (từ khóa MoBangGia để mở).");
                }
                return PriceList.FromJson(File.ReadAllText(PriceListPath));
            }
            catch (System.Exception exception) when (exception is IOException || exception is System.Text.Json.JsonException || exception is UnauthorizedAccessException)
            {
                editor.WriteMessage($"\n[MACHINE_QUOTE] Lỗi đọc bảng giá {PriceListPath}: {exception.Message}");
                return null;
            }
        }
    }
}
