using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Geometry.Export;
using Cad.Geometry.Mechanical;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>Quản lý thay đổi: ảnh chụp & so sánh BOM giữa phiên bản, khoá cụm đã phát hành, kho phôi dư dùng chung.</summary>
    public class ChangeManagementCommands
    {
        private const string SnapshotKey = "MASTERCAD_BOM_SNAPSHOTS";

        // ============================================================ BOM_SNAPSHOT
        [CommandMethod("BOM_SNAPSHOT")]
        public void BomSnapshotCommand()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var settings = ProjectSettingsService.Read(document.Database);
            string defaultLabel = settings.Revisions.Count > 0 ? $"Rev {settings.Revisions.Last().Revision}" : "Phát hành lần đầu";
            var labelAnswer = document.Editor.GetString(new PromptStringOptions($"\nTên ảnh chụp BOM <{defaultLabel}>: ") { AllowSpaces = true });
            if (labelAnswer.Status == PromptStatus.Cancel) return;
            string label = string.IsNullOrWhiteSpace(labelAnswer.StringResult) ? defaultLabel : labelAnswer.StringResult.Trim();
            int rowCount = SaveSnapshot(document, label, null);
            document.Editor.WriteMessage($"\n[BOM_SNAPSHOT] Đã lưu ảnh chụp BOM \"{label}\" ({rowCount} dòng) trong bản vẽ — dùng BOM_COMPARE để so với bản hiện tại.");
        }

        private static int SaveSnapshot(Document document, string label, IEnumerable<ObjectId>? only)
        {
            var database = document.Database;
            var bom = BuildBom(database, only);
            var snapshots = DrawingJsonStore.Read<List<BomSnapshot>>(database, SnapshotKey) ?? new List<BomSnapshot>();
            snapshots.RemoveAll(snapshot => snapshot.Label.Equals(label, StringComparison.OrdinalIgnoreCase));
            snapshots.Add(new BomSnapshot { Label = label, Date = DateTime.Now.ToString("dd/MM/yyyy HH:mm"), Rows = bom.Rows.Select(BomSnapshotRow.FromRow).ToList() });
            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                DrawingJsonStore.Write(database, transaction, SnapshotKey, snapshots);
                transaction.Commit();
            }
            return bom.Rows.Count;
        }

        private static BomResult BuildBom(Database database, IEnumerable<ObjectId>? only)
        {
            using var transaction = database.TransactionManager.StartOpenCloseTransaction();
            var parts = ProductionReportService.CollectParts(database, transaction, only, out _);
            transaction.Commit();
            return BomBuilder.Build(parts);
        }

        // ============================================================ BOM_COMPARE
        [CommandMethod("BOM_COMPARE")]
        public void BomCompare()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            var snapshots = DrawingJsonStore.Read<List<BomSnapshot>>(database, SnapshotKey) ?? new List<BomSnapshot>();
            const string OtherDrawing = "‹ So với file DWG khác… ›";
            var choices = snapshots.AsEnumerable().Reverse().Select(snapshot => $"{snapshot.Label} ({snapshot.Date})").Concat(new[] { OtherDrawing }).ToArray();
            var dialog = ComponentParamsDialog.Prompt("BOM_COMPARE", "So Sánh BOM (BOM_COMPARE)",
                snapshots.Count == 0 ? "Bản vẽ chưa có ảnh chụp BOM — so với file DWG phiên bản cũ, hoặc chạy BOM_SNAPSHOT khi phát hành." : "Phiên bản CŨ để so với BOM hiện tại.",
                ParamFieldSpec.Combo("source", "Phiên bản cũ", choices, choices[0]),
                ParamFieldSpec.Check("excel", "Xuất Excel danh sách thay đổi", true));
            if (dialog == null) return;
            string sourceChoice = dialog.GetString("source", choices[0]);

            List<BomSnapshotRow> oldRows;
            string oldLabel;
            if (sourceChoice == OtherDrawing)
            {
                var openDialog = new Microsoft.Win32.OpenFileDialog { Title = "Chọn bản vẽ phiên bản cũ", Filter = "AutoCAD (*.dwg)|*.dwg" };
                if (openDialog.ShowDialog() != true) return;
                try
                {
                    using var sideDatabase = new Database(false, true);
                    sideDatabase.ReadDwgFile(openDialog.FileName, FileOpenMode.OpenForReadAndAllShare, true, string.Empty);
                    sideDatabase.CloseInput(true);
                    oldRows = BuildBom(sideDatabase, null).Rows.Select(BomSnapshotRow.FromRow).ToList();
                }
                catch (System.Exception exception)
                {
                    ErrorLog.Write("BOM_COMPARE", exception);
                    editor.WriteMessage($"\n[BOM_COMPARE] Không đọc được {openDialog.FileName}: {exception.Message}");
                    return;
                }
                oldLabel = Path.GetFileName(openDialog.FileName);
            }
            else
            {
                var snapshot = snapshots.FirstOrDefault(candidate => sourceChoice.StartsWith(candidate.Label + " ("));
                if (snapshot == null) return;
                oldRows = snapshot.Rows;
                oldLabel = snapshot.Label;
            }

            var newRows = BuildBom(database, null).Rows.Select(BomSnapshotRow.FromRow).ToList();
            var differences = BomComparer.Compare(oldRows, newRows);
            editor.WriteMessage($"\n[BOM_COMPARE] {oldLabel} → hiện tại: {differences.Count} thay đổi " +
                                $"(thêm {differences.Count(d => d.Kind == BomChangeKind.Added)}, bỏ {differences.Count(d => d.Kind == BomChangeKind.Removed)}, " +
                                $"đổi SL {differences.Count(d => d.Kind == BomChangeKind.QuantityChanged)}, đổi quy cách {differences.Count(d => d.Kind == BomChangeKind.Modified)}).");
            foreach (var difference in differences.Take(60)) editor.WriteMessage($"\n   [{difference.KindLabel}] {difference.Description}");
            if (differences.Count > 60) editor.WriteMessage($"\n   … còn {differences.Count - 60} dòng — xem Excel.");
            if (differences.Count == 0 || !dialog.GetBool("excel", true)) return;

            var sheet = new XlsxSheet
            {
                Name = "Thay đổi BOM",
                Title = $"THAY ĐỔI BOM: {oldLabel} → hiện tại ({DateTime.Now:dd/MM/yyyy})",
                Headers = new[] { "Thay đổi", "Mã CT", "Loại", "Quy cách", "Vật liệu", "Dài cắt", "SL cũ", "SL mới", "Chênh lệch", "Ghi chú" },
                ColumnWidths = new double[] { 14, 16, 16, 32, 18, 10, 8, 8, 10, 40 }
            };
            foreach (var difference in differences)
            {
                var row = difference.New ?? difference.Old!;
                sheet.Rows.Add(new object?[]
                {
                    difference.KindLabel, row.PartNumber, row.Category, row.Spec, row.Material, row.CutLengthMm > 0 ? row.CutLengthMm : null,
                    difference.Old?.Qty, difference.New?.Qty, difference.QuantityDelta,
                    difference.Kind == BomChangeKind.Modified ? $"Trước: {difference.Old!.Describe()}" : string.Empty
                });
            }
            string? path = ProductionReportService.AskSavePath(ProductionReportService.DefaultExcelPath(database, "ThayDoiBOM"));
            if (path == null) return;
            try
            {
                XlsxWriter.Write(path, new[] { sheet });
                editor.WriteMessage($"\n  → {path}");
                ProductionReportService.TryOpenFile(path);
            }
            catch (IOException exception) { editor.WriteMessage($"\n  ! Không ghi được file: {exception.Message}"); }
        }

        // ============================================================ PART_RELEASE
        [CommandMethod("PART_RELEASE")]
        public void PartRelease()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            var modeOptions = new PromptKeywordOptions("\n[KhoA/MoKhoa] cụm <KhoA>: ") { AllowNone = true };
            modeOptions.Keywords.Add("KhoA");
            modeOptions.Keywords.Add("MoKhoa");
            modeOptions.Keywords.Default = "KhoA";
            var mode = editor.GetKeywords(modeOptions);
            if (mode.Status == PromptStatus.Cancel) return;
            bool lockAssembly = mode.Status != PromptStatus.OK || mode.StringResult == "KhoA";

            var pick = editor.GetEntity("\nChọn một chi tiết thuộc cụm (cả cụm gốc được áp dụng): ");
            if (pick.Status != PromptStatus.OK) return;
            var settings = ProjectSettingsService.Read(database);
            string revision = settings.Revisions.Count > 0 ? settings.Revisions.Last().Revision : "0";

            int changedCount = 0;
            var clusterIds = new List<ObjectId>();
            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                var tree = PartTreeService.ScanDrawing(database, transaction);
                var pickedNode = tree.All.FirstOrDefault(node => node.Ref == pick.ObjectId);
                if (pickedNode == null)
                {
                    editor.WriteMessage("\n[PART_RELEASE] Đối tượng chưa có metadata cơ khí.");
                    return;
                }
                var ancestors = tree.GetAncestors(pickedNode.Meta.PartId);
                var root = ancestors.Count > 0 ? ancestors[ancestors.Count - 1] : pickedNode;
                var members = new List<PartTree<ObjectId>.Node> { root };
                members.AddRange(tree.GetDescendants(root.Meta.PartId));
                foreach (var member in members.Where(member => !member.Ref.IsErased))
                {
                    clusterIds.Add(member.Ref);
                    if (MechanicalMetadataService.UpdatePartMeta(database, transaction, member.Ref, meta =>
                        {
                            meta.Released = lockAssembly;
                            meta.ReleasedRevision = lockAssembly ? revision : string.Empty;
                        })) changedCount++;
                }
                transaction.Commit();
            }

            if (lockAssembly)
            {
                string label = $"Phát hành rev {revision} — {DateTime.Now:dd/MM/yyyy}";
                SaveSnapshot(document, label, clusterIds);
                editor.WriteMessage($"\n[PART_RELEASE] Đã KHOÁ {changedCount} cấu kiện (rev {revision}) và lưu ảnh chụp BOM \"{label}\". MOVE/ROTATE và PART_UPDATE/PART_REPLACE/MATE sẽ bị chặn.");
            }
            else
            {
                editor.WriteMessage($"\n[PART_RELEASE] Đã MỞ KHOÁ {changedCount} cấu kiện. Sau khi sửa: REV_ADD ghi sửa đổi, BOM_COMPARE gửi danh sách thay đổi cho mua hàng, rồi khoá lại.");
                WarningCenter.Add("PART_RELEASE", $"Mở khoá cụm đã phát hành rev {revision} — nhớ lên revision và khoá lại.");
            }
            DrawingEventHub.NotifyManualChange("PART_RELEASE");
        }

        // ============================================================ kho phôi dư dùng chung
        public static string ResolveRemnantInventoryPath(ProjectSettings settings) =>
            !string.IsNullOrWhiteSpace(settings.RemnantInventoryPath)
                ? settings.RemnantInventoryPath
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MasterCAD", "phoi-du.csv");

        public static List<RemnantItem> LoadRemnantInventory(string path, Editor editor)
        {
            try
            {
                if (!File.Exists(path)) return new List<RemnantItem>();
                var items = RemnantInventory.Parse(File.ReadAllText(path, Encoding.UTF8));
                editor.WriteMessage($"\n[CUT_OPTIMIZE] Kho phôi dư: {items.Sum(item => item.Quantity)} thanh từ {path}");
                return items;
            }
            catch (IOException exception)
            {
                ErrorLog.Write("RemnantInventory", exception);
                editor.WriteMessage($"\n  ! Không đọc được kho phôi dư {path}: {exception.Message}");
                return new List<RemnantItem>();
            }
        }

        public static void OfferInventoryUpdate(Editor editor, string path, List<RemnantItem> inventory, IReadOnlyList<SpecCutResult> cuts)
        {
            var updated = inventory;
            foreach (var cut in cuts) updated = RemnantInventory.ApplyPlan(updated, cut.Group.Spec, cut.Group.Material, cut.Plan);
            int usedCount = cuts.Sum(cut => cut.Plan.RemnantsUsed);
            int newCount = cuts.Sum(cut => cut.Plan.Bars.Count(bar => bar.RemainderIsUseful));
            if (usedCount == 0 && newCount == 0) return;

            var options = new PromptKeywordOptions($"\nCập nhật kho phôi dư (dùng {usedCount}, thêm {newCount} đuôi) khi ĐÃ CẮT xong? [Co/Khong] <Khong>: ") { AllowNone = true };
            options.Keywords.Add("Co");
            options.Keywords.Add("Khong");
            options.Keywords.Default = "Khong";
            var answer = editor.GetKeywords(options);
            if (answer.Status != PromptStatus.OK || answer.StringResult != "Co") return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path)) File.Copy(path, path + ".bak", true);
                File.WriteAllText(path, RemnantInventory.Format(updated), new UTF8Encoding(true));
                editor.WriteMessage($"\n  → Đã cập nhật kho phôi dư ({updated.Sum(item => item.Quantity)} thanh), bản cũ lưu {Path.GetFileName(path)}.bak");
            }
            catch (System.Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                ErrorLog.Write("RemnantInventory", exception);
                editor.WriteMessage($"\n  ! Không ghi được kho phôi dư: {exception.Message}");
            }
        }
    }
}
