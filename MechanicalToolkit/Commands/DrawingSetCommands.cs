using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.PlottingServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>Bộ bản vẽ: lịch sử sửa đổi (revision) và in toàn bộ layout ra một file PDF.</summary>
    public class DrawingSetCommands
    {
        private const string RevisionLayer = "MECH_REVISION";
        private const string RevisionTableTitle = "BẢNG SỬA ĐỔI";

        // ============================================================
        // REV_ADD — thêm lần sửa đổi, đánh dấu tam giác, làm mới bảng
        // ============================================================
        [CommandMethod("REV_ADD")]
        public void RevisionAdd()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;
            var settings = ProjectSettingsService.Read(database);
            string nextRevision = Cad.Geometry.Drafting.RevisionCodes.Next(settings.Revisions.LastOrDefault()?.Revision);
            foreach (var fieldKey in new[] { "rev", "date", "desc" }) ComponentParamsDialog.ForgetCachedField("REV_ADD", fieldKey);

            var dialog = ComponentParamsDialog.Prompt(
                "REV_ADD",
                "Thêm Lần Sửa Đổi (REV_ADD)",
                settings.Revisions.Count == 0
                    ? "Bản vẽ chưa có lần sửa đổi nào."
                    : $"Lần gần nhất: {settings.Revisions.Last().Revision} — {settings.Revisions.Last().Description} ({settings.Revisions.Last().Date})",
                ParamFieldSpec.Str("rev", "Ký hiệu sửa đổi", nextRevision),
                ParamFieldSpec.Str("date", "Ngày", DateTime.Now.ToString("dd/MM/yyyy")),
                ParamFieldSpec.Str("desc", "Nội dung sửa đổi", string.Empty),
                ParamFieldSpec.Str("author", "Người sửa", settings.Designer),
                ParamFieldSpec.Str("approver", "Người duyệt", string.Empty),
                ParamFieldSpec.Check("marker", "Đặt ký hiệu tam giác tại vị trí sửa", true),
                ParamFieldSpec.Check("table", "Làm mới bảng sửa đổi", true));
            if (dialog == null) return;

            var entry = new RevisionEntry
            {
                Revision = dialog.GetString("rev", nextRevision).Trim().ToUpperInvariant(),
                Date = dialog.GetString("date", DateTime.Now.ToString("dd/MM/yyyy")).Trim(),
                Description = dialog.GetString("desc", string.Empty).Trim(),
                Author = dialog.GetString("author", settings.Designer).Trim(),
                Approver = dialog.GetString("approver", string.Empty).Trim()
            };
            if (string.IsNullOrEmpty(entry.Description))
            {
                editor.WriteMessage("\n[REV_ADD] Cần ghi nội dung sửa đổi.");
                return;
            }
            if (settings.Revisions.Any(existing => existing.Revision.Equals(entry.Revision, StringComparison.OrdinalIgnoreCase)))
            {
                editor.WriteMessage($"\n[REV_ADD] Ký hiệu {entry.Revision} đã có — chọn ký hiệu khác.");
                return;
            }

            var markerPoints = new List<Point3d>();
            if (dialog.GetBool("marker", true))
            {
                while (true)
                {
                    var point = editor.GetPointWcs(new PromptPointOptions(markerPoints.Count == 0
                        ? $"\nĐiểm đặt ký hiệu △{entry.Revision} <Enter = bỏ qua>: "
                        : $"\nĐiểm đặt ký hiệu △{entry.Revision} tiếp theo <Enter = xong>: ") { AllowNone = true });
                    if (point.Status != PromptStatus.OK) break;
                    markerPoints.Add(point.Value);
                }
            }

            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                settings.Revisions.Add(entry);
                ProjectSettingsService.Write(database, transaction, settings);
                LayerHelper.EnsureLayer(database, transaction, RevisionLayer, 1);
                double markerSize = ProductionReportService.SuggestTextHeight(database) * 2.5;
                foreach (var point in markerPoints) AppendRevisionMarker(database, transaction, point, entry.Revision, markerSize);
                transaction.Commit();
            }
            editor.WriteMessage($"\n[REV_ADD] Đã thêm sửa đổi {entry.Revision}: {entry.Description}.");
            if (dialog.GetBool("table", true)) RefreshRevisionTable(document, settings);
        }

        [CommandMethod("REV_TABLE")]
        public void RevisionTable()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var settings = ProjectSettingsService.Read(document.Database);
            if (settings.Revisions.Count == 0)
            {
                document.Editor.WriteMessage("\n[REV_TABLE] Chưa có lần sửa đổi nào — dùng REV_ADD.");
                return;
            }
            RefreshRevisionTable(document, settings);
        }

        /// <summary>Xoá bảng sửa đổi cũ trong không gian hiện hành (nếu có) và dựng lại tại đúng vị trí đó; chưa có thì hỏi điểm đặt.</summary>
        private static void RefreshRevisionTable(Document document, ProjectSettings settings)
        {
            var editor = document.Editor;
            var database = document.Database;
            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                Point3d? position = null;
                var currentSpace = (BlockTableRecord)transaction.GetObject(database.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId entityId in currentSpace)
                {
                    if (transaction.GetObject(entityId, OpenMode.ForRead) is not Table table || table.Rows.Count == 0) continue;
                    if (!string.Equals(table.Cells[0, 0].TextString, RevisionTableTitle, StringComparison.OrdinalIgnoreCase)) continue;
                    position ??= table.Position;
                    table.UpgradeOpen();
                    table.Erase();
                }
                if (position == null)
                {
                    var point = editor.GetPointWcs("\nĐiểm đặt bảng sửa đổi (góc trên-trái): ");
                    if (point.Status != PromptStatus.OK) return;
                    position = point.Value;
                }

                double textHeight = database.TileMode ? ProductionReportService.SuggestTextHeight(database) : 2.5;
                var rows = settings.Revisions.AsEnumerable().Reverse()
                    .Select(revision => new[] { revision.Revision, revision.Date, revision.Description, revision.Author, revision.Approver }).ToList();
                TableHelper.CreateTable(database, transaction, position.Value, RevisionTableTitle,
                    new[] { "Ký hiệu", "Ngày", "Nội dung sửa đổi", "Người sửa", "Duyệt" }, rows,
                    textHeight, textHeight * 2.2, textHeight * 12, inCurrentSpace: true);
                transaction.Commit();
            }
            editor.WriteMessage($"\n[REV_TABLE] Đã cập nhật bảng sửa đổi ({settings.Revisions.Count} lần).");
        }

        private static void AppendRevisionMarker(Database database, Transaction transaction, Point3d center, string revision, double size)
        {
            double halfBase = size / Math.Sqrt(3);
            var triangle = new Polyline();
            triangle.AddVertexAt(0, new Point2d(center.X - halfBase, center.Y - size / 3), 0, 0, 0);
            triangle.AddVertexAt(1, new Point2d(center.X + halfBase, center.Y - size / 3), 0, 0, 0);
            triangle.AddVertexAt(2, new Point2d(center.X, center.Y + size * 2 / 3), 0, 0, 0);
            triangle.Closed = true;
            triangle.Elevation = center.Z;
            triangle.Layer = RevisionLayer;
            database.AppendToCurrentSpace(transaction, triangle);
            database.AppendToCurrentSpace(transaction, new DBText
            {
                TextString = revision,
                Height = size * 0.38,
                Position = center,
                HorizontalMode = TextHorizontalMode.TextCenter,
                VerticalMode = TextVerticalMode.TextVerticalMid,
                AlignmentPoint = center,
                Layer = RevisionLayer
            });
        }

        // ============================================================
        // PLOT_SET — in mọi layout (theo thứ tự tab) ra MỘT file PDF nhiều trang
        // ============================================================
        [CommandMethod("PLOT_SET")]
        public void PlotSet()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            if (PlotFactory.ProcessPlotState != ProcessPlotState.NotPlotting)
            {
                editor.WriteMessage("\n[PLOT_SET] AutoCAD đang in một lệnh khác — thử lại sau.");
                return;
            }

            var layouts = new List<(string Name, ObjectId Id, int TabOrder)>();
            using (var readTransaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                var layoutDictionary = (DBDictionary)readTransaction.GetObject(database.LayoutDictionaryId, OpenMode.ForRead);
                foreach (DBDictionaryEntry dictionaryEntry in layoutDictionary)
                {
                    var layout = (Layout)readTransaction.GetObject(dictionaryEntry.Value, OpenMode.ForRead);
                    if (!layout.ModelType) layouts.Add((layout.LayoutName, layout.ObjectId, layout.TabOrder));
                }
                readTransaction.Commit();
            }
            layouts = layouts.OrderBy(layout => layout.TabOrder).ToList();
            if (layouts.Count == 0)
            {
                editor.WriteMessage("\n[PLOT_SET] Bản vẽ chưa có layout nào — tạo bằng DETAIL_SHEET/DRAWING_VIEWS.");
                return;
            }
            editor.WriteMessage($"\n[PLOT_SET] {layouts.Count} layout theo thứ tự tab: {string.Join(" → ", layouts.Select(layout => layout.Name))}");
            editor.WriteMessage("\n   (Sắp thứ tự tab: lắp ráp → cụm → chi tiết trước khi in.)");

            string defaultPath = DefaultPdfPath(database);
            var pathAnswer = editor.GetString(new PromptStringOptions($"\nFile PDF <{defaultPath}>: ") { AllowSpaces = true });
            if (pathAnswer.Status == PromptStatus.Cancel) return;
            string outputPath = string.IsNullOrWhiteSpace(pathAnswer.StringResult) ? defaultPath : pathAnswer.StringResult.Trim().Trim('"');
            if (!outputPath.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) outputPath += ".pdf";

            object previousBackgroundPlot = Application.GetSystemVariable("BACKGROUNDPLOT");
            string previousLayout = LayoutManager.Current.CurrentLayout;
            int plottedCount = 0;
            try
            {
                Application.SetSystemVariable("BACKGROUNDPLOT", 0);
                using (document.LockDocument())
                using (var transaction = database.TransactionManager.StartTransaction())
                using (var plotEngine = PlotFactory.CreatePublishEngine())
                using (var progressDialog = new PlotProgressDialog(false, layouts.Count, true))
                {
                    progressDialog.set_PlotMsgString(PlotMessageIndex.DialogTitle, "MasterCAD — In bộ bản vẽ");
                    progressDialog.set_PlotMsgString(PlotMessageIndex.CancelJobButtonMessage, "Huỷ");
                    progressDialog.set_PlotMsgString(PlotMessageIndex.CancelSheetButtonMessage, "Huỷ trang");
                    progressDialog.set_PlotMsgString(PlotMessageIndex.SheetSetProgressCaption, "Bộ bản vẽ");
                    progressDialog.set_PlotMsgString(PlotMessageIndex.SheetProgressCaption, "Trang");
                    progressDialog.LowerPlotProgressRange = 0;
                    progressDialog.UpperPlotProgressRange = 100;
                    progressDialog.PlotProgressPos = 0;
                    progressDialog.OnBeginPlot();
                    progressDialog.IsVisible = true;
                    plotEngine.BeginPlot(progressDialog, null);

                    for (int sheetIndex = 0; sheetIndex < layouts.Count; sheetIndex++)
                    {
                        LayoutManager.Current.CurrentLayout = layouts[sheetIndex].Name;
                        var layout = (Layout)transaction.GetObject(layouts[sheetIndex].Id, OpenMode.ForRead);
                        var plotSettings = new PlotSettings(layout.ModelType);
                        plotSettings.CopyFrom(layout);
                        ApplyPdfDevice(plotSettings, layout, editor);

                        var plotInfo = new PlotInfo { Layout = layout.ObjectId, OverrideSettings = plotSettings };
                        new PlotInfoValidator { MediaMatchingPolicy = MatchingPolicy.MatchEnabled }.Validate(plotInfo);

                        if (sheetIndex == 0)
                            plotEngine.BeginDocument(plotInfo, Path.GetFileNameWithoutExtension(document.Name), null, 1, true, outputPath);

                        progressDialog.StatusMsgString = $"Đang in {layout.LayoutName} ({sheetIndex + 1}/{layouts.Count})";
                        progressDialog.OnBeginSheet();
                        progressDialog.LowerSheetProgressRange = 0;
                        progressDialog.UpperSheetProgressRange = 100;
                        progressDialog.SheetProgressPos = 0;

                        plotEngine.BeginPage(new PlotPageInfo(), plotInfo, sheetIndex == layouts.Count - 1, null);
                        plotEngine.BeginGenerateGraphics(null);
                        plotEngine.EndGenerateGraphics(null);
                        plotEngine.EndPage(null);
                        progressDialog.SheetProgressPos = 100;
                        progressDialog.OnEndSheet();
                        progressDialog.PlotProgressPos = (sheetIndex + 1) * 100 / layouts.Count;
                        plottedCount++;
                        if (progressDialog.IsPlotCancelled) break;
                    }

                    plotEngine.EndDocument(null);
                    progressDialog.PlotProgressPos = 100;
                    progressDialog.OnEndPlot();
                    plotEngine.EndPlot(null);
                    transaction.Commit();
                }
            }
            catch (System.Exception exception)
            {
                ErrorLog.Write("PLOT_SET", exception);
                editor.WriteMessage($"\n[PLOT_SET] Lỗi khi in: {exception.Message}");
                WarningCenter.Add("PLOT_SET", $"In PDF lỗi: {exception.Message}");
                return;
            }
            finally
            {
                Application.SetSystemVariable("BACKGROUNDPLOT", previousBackgroundPlot);
                try { LayoutManager.Current.CurrentLayout = previousLayout; }
                catch (Autodesk.AutoCAD.Runtime.Exception exception) { ErrorLog.Write("PLOT_SET", exception); }
            }

            editor.WriteMessage($"\n[PLOT_SET] Đã in {plottedCount} trang → {outputPath}");
            ProductionReportService.TryOpenFile(outputPath);
        }

        /// <summary>Đặt máy in "DWG To PDF.pc3", giữ khổ giấy của layout nếu PDF có khổ đó; không có thì chọn khổ ISO gần nhất theo kích thước giấy.</summary>
        private static void ApplyPdfDevice(PlotSettings plotSettings, Layout layout, Editor editor)
        {
            const string PdfDevice = "DWG To PDF.pc3";
            var validator = PlotSettingsValidator.Current;
            if (string.Equals(layout.PlotConfigurationName, PdfDevice, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(layout.CanonicalMediaName)) return;

            validator.SetPlotConfigurationName(plotSettings, PdfDevice, null);
            validator.RefreshLists(plotSettings);
            var mediaNames = validator.GetCanonicalMediaNameList(plotSettings).Cast<string>().ToList();
            string? media = mediaNames.FirstOrDefault(name => name.Equals(layout.CanonicalMediaName, StringComparison.OrdinalIgnoreCase));
            if (media == null)
            {
                // Chọn khổ ISO theo kích thước giấy của layout
                var paperSize = layout.PlotPaperSize;
                double longSide = Math.Max(paperSize.X, paperSize.Y);
                string isoName = longSide > 1000 ? "A0" : longSide > 700 ? "A1" : longSide > 500 ? "A2" : longSide > 350 ? "A3" : "A4";
                media = mediaNames.FirstOrDefault(name => name.StartsWith($"ISO_full_bleed_{isoName}_", StringComparison.OrdinalIgnoreCase))
                        ?? mediaNames.FirstOrDefault(name => name.Contains(isoName))
                        ?? mediaNames.FirstOrDefault();
                editor.WriteMessage($"\n   ! Layout {layout.LayoutName}: khổ giấy cũ không có trên máy in PDF → dùng {media}.");
            }
            if (media != null) validator.SetCanonicalMediaName(plotSettings, media);
        }

        private static string DefaultPdfPath(Database database)
        {
            string excelLikePath = ProductionReportService.DefaultExcelPath(database, "BoBanVe");
            return Path.ChangeExtension(excelLikePath, ".pdf");
        }
    }
}
