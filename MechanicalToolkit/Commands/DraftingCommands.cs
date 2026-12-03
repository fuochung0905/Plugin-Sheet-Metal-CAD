using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;
using MechanicalToolkit.Core;

namespace MechanicalToolkit
{
    /// <summary>Lệnh ra bản vẽ: balloon theo BOM, hình chiếu từ 3D (VIEWBASE), bản vẽ chi tiết tự động.</summary>
    public class DraftingCommands
    {
        private static readonly double[] StandardScales = { 10, 5, 2, 1, 0.5, 0.2, 0.1, 0.05, 0.02, 0.01 };

        // ============================================================
        // AUTO_BALLOON — số balloon = số dòng BOM của chi tiết được chọn
        // ============================================================
        [CommandMethod("AUTO_BALLOON")]
        public void AutoBalloon()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            BomResult bom;
            using (var readTransaction = document.Database.TransactionManager.StartTransaction())
            {
                bom = BomBuilder.Build(ProductionReportService.CollectParts(document.Database, readTransaction, null, out _));
                readTransaction.Commit();
            }
            editor.WriteMessage($"\n[AUTO_BALLOON] BOM hiện có {bom.Rows.Count} dòng — số balloon lấy theo số dòng BOM (chạy MACHINE_BOM để in bảng cùng số).");

            int placedCount = 0;
            while (true)
            {
                var pickOptions = new PromptEntityOptions("\nChọn chi tiết cần đánh số <Enter = xong>: ") { AllowNone = true };
                var pick = editor.GetEntity(pickOptions);
                if (pick.Status != PromptStatus.OK) break;
                var targetPoint = pick.PickedPoint.TransformBy(editor.CurrentUserCoordinateSystem);

                string itemNumber;
                string description = string.Empty;
                using (var readTransaction = document.Database.TransactionManager.StartOpenCloseTransaction())
                {
                    MechanicalMetadataService.TryReadPartMeta(readTransaction, pick.ObjectId, out var partMeta);
                    int number = partMeta != null ? BomBuilder.FindItemNumber(bom, partMeta) : 0;
                    if (number > 0)
                    {
                        var row = bom.Rows.First(candidate => candidate.ItemNo == number);
                        itemNumber = number.ToString(CultureInfo.InvariantCulture);
                        description = $"{row.Spec} ×{row.Qty}";
                    }
                    else
                    {
                        var manual = editor.GetString(new PromptStringOptions("\nChi tiết không có trong BOM — nhập số thủ công <bỏ qua>: ") { AllowSpaces = false });
                        if (manual.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(manual.StringResult)) continue;
                        itemNumber = manual.StringResult.Trim();
                    }
                    readTransaction.Commit();
                }

                var balloonPoint = editor.GetPointWcs(new PromptPointOptions($"\nVị trí bóng số [{itemNumber}] {description}: ")
                {
                    UseBasePoint = true,
                    BasePoint = pick.PickedPoint
                });
                if (balloonPoint.Status != PromptStatus.OK) break;

                using (document.LockDocument())
                using (var transaction = document.Database.TransactionManager.StartTransaction())
                {
                    SymbolDraftingEngine.CreateBalloon(document.Database, transaction, targetPoint, balloonPoint.Value, itemNumber);
                    transaction.Commit();
                }
                placedCount++;
            }
            editor.WriteMessage($"\n[AUTO_BALLOON] Đã đặt {placedCount} balloon.");
        }

        // ============================================================
        // DRAWING_VIEWS — hình chiếu liên kết từ 3D (VIEWBASE) cho chi tiết / cụm đã chọn
        // ============================================================
        [CommandMethod("DRAWING_VIEWS", CommandFlags.UsePickSet)]
        public void DrawingViews()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            var objectIds = CollectSolidsForViews(document);
            if (objectIds.Count == 0) return;
            double scale = SuggestScale(document, objectIds, 120.0);
            editor.WriteMessage($"\n[DRAWING_VIEWS] {objectIds.Count} đối tượng 3D — tỷ lệ gợi ý {ScaleText(scale)} (khổ A3, mỗi hình ≤ 120 mm).");
            editor.WriteMessage("\n  VIEWBASE: chọn layout, đặt hình chiếu đứng rồi kéo sang phải / xuống dưới để tạo hình chiếu cạnh / bằng.");
            LaunchViewBase(document, objectIds, layoutName: null, scale);
        }

        // ============================================================
        // DETAIL_SHEET — bản vẽ chi tiết: layout mới + khung tên A3 + VIEWBASE theo tỷ lệ chuẩn
        // ============================================================
        private static int _sheetCounter = 1;

        [CommandMethod("DETAIL_SHEET", CommandFlags.UsePickSet)]
        public void DetailSheet()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            if (!DrawingUnitsGuard.Confirm(document)) return;

            var objectIds = CollectSolidsForViews(document);
            if (objectIds.Count == 0) return;

            MechanicalPartMeta? partMeta = null;
            using (var readTransaction = document.Database.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (var objectId in objectIds)
                    if (MechanicalMetadataService.TryReadPartMeta(readTransaction, objectId, out partMeta) && partMeta != null) break;
                readTransaction.Commit();
            }

            double scale = SuggestScale(document, objectIds, 120.0);
            string partName = partMeta == null ? "Chi tiết" : $"{BomBuilder.CategoryLabel(partMeta.Category)} {partMeta.Spec}".Trim();
            string material = partMeta?.Material ?? "-";
            string drawingNumber = $"CT-{_sheetCounter:00}";
            string layoutName = MakeLayoutName($"{drawingNumber} {partMeta?.Spec ?? "Chi tiet"}");

            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                var layoutManager = LayoutManager.Current;
                var layoutId = layoutManager.GetLayoutId(layoutName);
                if (layoutId.IsNull) layoutId = layoutManager.CreateLayout(layoutName);
                var layout = (Layout)transaction.GetObject(layoutId, OpenMode.ForRead);

                // Dựng khung tên ở model space rồi chuyển sang paper space của layout mới
                using (var tracker = new AppendTracker(document.Database))
                {
                    EngineeringStandardsEngine.GenerateTitleBlock(document.Database, transaction, "A3", drawingNumber, partName,
                        material, ScaleText(scale), Environment.UserName, Point3d.Origin);
                    tracker.Stop();
                    var created = new ObjectIdCollection(tracker.Ids.Where(id => !id.IsErased).ToArray());
                    if (created.Count > 0)
                    {
                        var mapping = new IdMapping();
                        document.Database.DeepCloneObjects(created, layout.BlockTableRecordId, mapping, false);
                        foreach (ObjectId originalId in created)
                            if (transaction.GetObject(originalId, OpenMode.ForWrite) is Entity original) original.Erase();
                    }
                }
                transaction.Commit();
            }
            _sheetCounter++;
            editor.WriteMessage($"\n[DETAIL_SHEET] Đã tạo layout '{layoutName}' với khung tên A3, tỷ lệ {ScaleText(scale)}.");
            editor.WriteMessage("\n  VIEWBASE: đặt hình chiếu đứng trong khung (bên trái), kéo sang phải / xuống dưới cho hình chiếu cạnh / bằng; dùng DIMLINEAR để ghi kích thước bao.");
            LaunchViewBase(document, objectIds, layoutName, scale);
        }

        // ------------------------------------------------------------------ HỖ TRỢ
        /// <summary>Lấy solid/block đã chọn sẵn hoặc hỏi chọn; chọn 1 chi tiết rồi Enter tiếp = lấy cả cụm gốc của nó.</summary>
        private static List<ObjectId> CollectSolidsForViews(Document document)
        {
            var editor = document.Editor;
            var picked = new List<ObjectId>();
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null) picked.AddRange(implied.Value.GetObjectIds());
            if (picked.Count == 0)
            {
                var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn chi tiết / cụm 3D cần lên bản vẽ: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "3DSOLID,INSERT,SURFACE,REGION") }));
                if (selection.Status != PromptStatus.OK) return picked;
                picked.AddRange(selection.Value.GetObjectIds());
            }

            if (picked.Count == 1)
            {
                var options = new PromptKeywordOptions("\nLên bản vẽ [ChiTiet/CaCum] <ChiTiet>: ") { AllowNone = true };
                options.Keywords.Add("ChiTiet");
                options.Keywords.Add("CaCum");
                options.Keywords.Default = "ChiTiet";
                var answer = editor.GetKeywords(options);
                if (answer.Status == PromptStatus.OK && answer.StringResult == "CaCum")
                {
                    using var transaction = document.Database.TransactionManager.StartOpenCloseTransaction();
                    if (MechanicalMetadataService.TryReadPartMeta(transaction, picked[0], out var meta) && meta != null)
                    {
                        var tree = PartTreeService.ScanDrawing(document.Database, transaction);
                        string rootAssembly = tree.TryGet(meta.PartId, out var node) ? node.Meta.RootAssemblyId : meta.RootAssemblyId;
                        if (!string.IsNullOrEmpty(rootAssembly))
                            picked = tree.All.Where(candidate => candidate.Meta.RootAssemblyId == rootAssembly && candidate.Meta.Category != "Hole" && !candidate.Ref.IsErased)
                                             .Select(candidate => candidate.Ref).ToList();
                    }
                    transaction.Commit();
                }
            }
            return picked;
        }

        private static double SuggestScale(Document document, IReadOnlyList<ObjectId> objectIds, double targetViewSizeMm)
        {
            double maximumSize = 0;
            using (var transaction = document.Database.TransactionManager.StartOpenCloseTransaction())
            {
                Extents3d? total = null;
                foreach (var objectId in objectIds)
                {
                    if (transaction.GetObject(objectId, OpenMode.ForRead) is not Entity entity) continue;
                    try
                    {
                        var extents = entity.GeometricExtents;
                        if (total == null) total = extents;
                        else { var combined = total.Value; combined.AddExtents(extents); total = combined; }
                    }
                    catch (System.Exception swallowedException)
                    {
                        AutoCAD.Shared.Utils.ErrorLog.Write("DraftingCommands", swallowedException);
                    }
                }
                if (total != null)
                {
                    var size = total.Value.MaxPoint - total.Value.MinPoint;
                    maximumSize = Math.Max(size.X, Math.Max(size.Y, size.Z));
                }
                transaction.Commit();
            }
            if (maximumSize <= 0) return 1;
            return StandardScales.FirstOrDefault(scale => maximumSize * scale <= targetViewSizeMm, StandardScales[^1]);
        }

        private static string ScaleText(double scale) =>
            scale >= 1 ? $"{scale:0}:1" : $"1:{1 / scale:0}";

        private static string MakeLayoutName(string raw)
        {
            var builder = new StringBuilder();
            foreach (char character in raw)
                builder.Append("<>/\\\":;?*|,=`".IndexOf(character) >= 0 ? '_' : character);
            string name = builder.ToString().Trim();
            return name.Length > 250 ? name.Substring(0, 250) : name;
        }

        /// <summary>
        /// Gọi VIEWBASE với đối tượng truyền bằng (handent "…") — không phụ thuộc pickfirst;
        /// điền sẵn tên layout và tỷ lệ, người dùng đặt vị trí các hình chiếu.
        /// </summary>
        private static void LaunchViewBase(Document document, IReadOnlyList<ObjectId> objectIds, string? layoutName, double scale)
        {
            var script = new StringBuilder("_.VIEWBASE ");
            if (objectIds.Count <= 300)
            {
                foreach (var objectId in objectIds) script.Append($"(handent \"{objectId.Handle}\") ");
                script.Append('\n');
            }
            else
            {
                script.Append("_E "); // quá nhiều đối tượng → toàn bộ mô hình
            }
            script.Append(string.IsNullOrEmpty(layoutName) ? "\n" : $"\"{layoutName}\"\n");
            script.Append($"_S {scale.ToString(CultureInfo.InvariantCulture)}\n");
            try
            {
                document.Editor.SetImpliedSelection(Array.Empty<ObjectId>());
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("DraftingCommands", swallowedException);
            }
            document.SendStringToExecute(script.ToString(), true, false, true);
            DrawingEventHub.NotifyManualChange("VIEWBASE");
        }
    }
}
