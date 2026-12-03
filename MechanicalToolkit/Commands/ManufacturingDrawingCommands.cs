using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Geometry.Drafting;
using Cad.Geometry.Mechanical;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>Bản vẽ chế tạo: ghi kích thước phôi phẳng, bảng toạ độ lỗ, phiếu thanh khung, đánh mã chi tiết.</summary>
    public class ManufacturingDrawingCommands
    {
        private const string DimensionLayer = "MECH_DIMENSION";
        private const string TagLayer = "MECH_HOLE_TAG";

        // ============================================================
        // FLAT_DIM — kích thước toạ độ cho phôi phẳng tôn/laser
        // ============================================================
        [CommandMethod("FLAT_DIM", CommandFlags.UsePickSet)]
        public void FlatDimension()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            var selectedIds = SelectOrImplied(editor, "\nChọn phôi phẳng (biên ngoài, lỗ tròn, đường chấn): ");
            if (selectedIds == null) return;

            var dialog = ComponentParamsDialog.Prompt(
                "FLAT_DIM",
                "Ghi Kích Thước Phôi Phẳng (FLAT_DIM)",
                "Gốc chuẩn = góc dưới-trái phôi. Kích thước toạ độ cho mép, tâm lỗ, đường chấn; lỗ gom theo đường kính (A, B, C…).",
                ParamFieldSpec.Combo("style", "Kiểu ghi", new[] { "Toạ độ (ordinate)", "Chỉ kích thước bao + ghi chú lỗ" }, "Toạ độ (ordinate)"),
                ParamFieldSpec.Check("tags", "Ghi ký hiệu nhóm lỗ cạnh từng lỗ", true),
                ParamFieldSpec.Check("table", "Bảng nhóm lỗ (ký hiệu, Ø, SL)", true),
                ParamFieldSpec.Num("gap", "Khoảng cách kích thước tới phôi", 0.0, "mm (0 = tự động)"));
            if (dialog == null) return;
            bool ordinateStyle = dialog.GetString("style").StartsWith("Toạ độ");

            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                if (!TryReadFlatPattern(transaction, selectedIds, out var outline, out var holes, out var bendLines, out int skippedInnerContours))
                {
                    editor.WriteMessage("\n[FLAT_DIM] Không tìm thấy biên ngoài kín (polyline kín). Dùng LASER_CLEAN để nối biên.");
                    return;
                }

                var plan = FlatPatternDimensionPlanner.Plan(outline.MinPoint.X, outline.MinPoint.Y, outline.MaxPoint.X, outline.MaxPoint.Y, holes, bendLines);
                double textHeight = Math.Clamp(Math.Max(plan.Width, plan.Height) / 70.0, 2.5, 10.0);
                double gap = dialog.GetDouble("gap", 0) > 0 ? dialog.GetDouble("gap", 0) : textHeight * 4;
                double staggerStep = textHeight * 2.2;
                LayerHelper.EnsureLayer(database, transaction, DimensionLayer, 2);
                LayerHelper.EnsureLayer(database, transaction, TagLayer, 3);
                var datum = new Point3d(plan.DatumX, plan.DatumY, 0);
                int dimensionCount = 0;

                if (ordinateStyle)
                {
                    foreach (var ordinate in plan.HorizontalOrdinates)
                    {
                        var leaderEnd = new Point3d(ordinate.FeatureX, plan.DatumY - gap - ordinate.StaggerLevel * staggerStep, 0);
                        AppendDimension(database, transaction, new OrdinateDimension(true, new Point3d(ordinate.FeatureX, ordinate.FeatureY, 0), leaderEnd, string.Empty, database.Dimstyle) { Origin = datum }, textHeight);
                        dimensionCount++;
                    }
                    foreach (var ordinate in plan.VerticalOrdinates)
                    {
                        var leaderEnd = new Point3d(plan.DatumX - gap - ordinate.StaggerLevel * staggerStep * 1.6, ordinate.FeatureY, 0);
                        AppendDimension(database, transaction, new OrdinateDimension(false, new Point3d(ordinate.FeatureX, ordinate.FeatureY, 0), leaderEnd, string.Empty, database.Dimstyle) { Origin = datum }, textHeight);
                        dimensionCount++;
                    }
                }
                else
                {
                    var bottomLeft = new Point3d(plan.DatumX, plan.DatumY, 0);
                    AppendDimension(database, transaction, new RotatedDimension(0, bottomLeft, new Point3d(plan.DatumX + plan.Width, plan.DatumY, 0),
                        new Point3d(plan.DatumX, plan.DatumY - gap, 0), string.Empty, database.Dimstyle), textHeight);
                    AppendDimension(database, transaction, new RotatedDimension(Math.PI / 2, bottomLeft, new Point3d(plan.DatumX, plan.DatumY + plan.Height, 0),
                        new Point3d(plan.DatumX - gap, plan.DatumY, 0), string.Empty, database.Dimstyle), textHeight);
                    dimensionCount += 2;
                }

                // Ghi chú nhóm lỗ: 1 lần cho mỗi nhóm + ký hiệu cạnh từng lỗ
                foreach (var group in plan.HoleGroups)
                {
                    var firstHole = group.Holes[0];
                    database.AppendToModelSpace(transaction, new MText
                    {
                        Location = new Point3d(firstHole.CenterX + firstHole.Diameter / 2 + textHeight, firstHole.CenterY + firstHole.Diameter / 2 + textHeight * 1.5, 0),
                        Contents = $"{group.Tag}: {group.Callout}",
                        TextHeight = textHeight,
                        Layer = TagLayer
                    });
                    if (!dialog.GetBool("tags", true)) continue;
                    foreach (var hole in group.Holes.Skip(1))
                        database.AppendToModelSpace(transaction, new DBText
                        {
                            Position = new Point3d(hole.CenterX + hole.Diameter / 2 + textHeight * 0.3, hole.CenterY + hole.Diameter / 2, 0),
                            TextString = group.Tag,
                            Height = textHeight * 0.8,
                            Layer = TagLayer
                        });
                }

                foreach (var skewed in plan.SkewedBendLines)
                {
                    AppendDimension(database, transaction, new AlignedDimension(new Point3d(skewed.StartX, skewed.StartY, 0), new Point3d(skewed.EndX, skewed.EndY, 0),
                        new Point3d((skewed.StartX + skewed.EndX) / 2 + gap / 2, (skewed.StartY + skewed.EndY) / 2 + gap / 2, 0), string.Empty, database.Dimstyle), textHeight);
                    dimensionCount++;
                }

                if (dialog.GetBool("table", true) && plan.HoleGroups.Count > 0)
                {
                    var rows = plan.HoleGroups.Select(group => new[]
                    {
                        group.Tag,
                        "%%c" + group.Diameter.ToString("0.##", CultureInfo.InvariantCulture),
                        group.Holes.Count.ToString(CultureInfo.InvariantCulture),
                        string.IsNullOrEmpty(group.Label) ? "Lỗ thông" : group.Label
                    }).ToList();
                    TableHelper.CreateTable(database, transaction, new Point3d(plan.DatumX + plan.Width + gap, plan.DatumY + plan.Height, 0),
                        "BẢNG LỖ", new[] { "Ký hiệu", "Đường kính", "SL", "Ghi chú" }, rows, textHeight, textHeight * 2.2, textHeight * 9);
                }
                transaction.Commit();

                editor.WriteMessage($"\n[FLAT_DIM] Phôi {plan.Width:0.#} × {plan.Height:0.#} mm: {dimensionCount} kích thước, {plan.HoleGroups.Sum(group => group.Holes.Count)} lỗ / {plan.HoleGroups.Count} nhóm" +
                                    $"{(bendLines.Count > 0 ? $", {bendLines.Count} đường chấn" : "")}.");
                if (skippedInnerContours > 0)
                    editor.WriteMessage($"\n   ! {skippedInnerContours} lỗ khoét không tròn chỉ được ghi theo kích thước bao — bổ sung kích thước tay nếu cần.");
                foreach (var warning in plan.Warnings)
                {
                    editor.WriteMessage($"\n   ! {warning}");
                    WarningCenter.Add("FLAT_DIM", warning);
                }
            }
        }

        private static void AppendDimension(Database database, Transaction transaction, Dimension dimension, double textHeight)
        {
            dimension.Layer = DimensionLayer;
            dimension.Dimtxt = textHeight;
            dimension.Dimasz = textHeight * 0.8;
            dimension.Dimexo = textHeight * 0.3;
            dimension.Dimexe = textHeight * 0.4;
            dimension.Dimdec = 1;
            dimension.Dimzin = 8;               // bỏ số 0 thừa sau dấu thập phân
            database.AppendToModelSpace(transaction, dimension);
        }

        /// <summary>Tách biên ngoài (đường cong kín lớn nhất), lỗ tròn bên trong và đường chấn (layer chấn) từ vùng chọn.</summary>
        private static bool TryReadFlatPattern(Transaction transaction, IEnumerable<ObjectId> selectedIds, out Extents3d outline,
            out List<DimensionHole> holes, out List<DimensionLine> bendLines, out int skippedInnerContours)
        {
            outline = new Extents3d();
            holes = new List<DimensionHole>();
            bendLines = new List<DimensionLine>();
            skippedInnerContours = 0;
            var closedCurves = new List<(Curve Curve, Extents3d Bounds, double Area)>();

            foreach (var entityId in selectedIds)
            {
                if (transaction.GetObject(entityId, OpenMode.ForRead) is not Curve curve) continue;
                string layerName = curve.Layer;
                bool isBendLayer = layerName.IndexOf("BEND", StringComparison.OrdinalIgnoreCase) >= 0 || layerName.IndexOf("CHAN", StringComparison.OrdinalIgnoreCase) >= 0
                                   || layerName.IndexOf("CHẤN", StringComparison.OrdinalIgnoreCase) >= 0;
                if (isBendLayer)
                {
                    bendLines.Add(new DimensionLine(curve.StartPoint.X, curve.StartPoint.Y, curve.EndPoint.X, curve.EndPoint.Y));
                    continue;
                }
                bool isClosed = curve.Closed || curve.StartPoint.DistanceTo(curve.EndPoint) < 0.01;
                if (!isClosed) continue;
                try
                {
                    var bounds = curve.GeometricExtents;
                    closedCurves.Add((curve, bounds, (bounds.MaxPoint.X - bounds.MinPoint.X) * (bounds.MaxPoint.Y - bounds.MinPoint.Y)));
                }
                catch (Autodesk.AutoCAD.Runtime.Exception) { }
            }
            if (closedCurves.Count == 0) return false;

            var outer = closedCurves.OrderByDescending(entry => entry.Area).First();
            outline = outer.Bounds;
            foreach (var entry in closedCurves.Where(entry => !ReferenceEquals(entry.Curve, outer.Curve)))
            {
                if (entry.Curve is Circle circle)
                {
                    string label = MechanicalMetadataService.TryReadPartMeta(transaction, circle.ObjectId, out var meta) && meta != null && System.Text.RegularExpressions.Regex.IsMatch(meta.Spec, @"M\d")
                        ? meta.Spec : string.Empty;
                    holes.Add(new DimensionHole(circle.Center.X, circle.Center.Y, circle.Radius * 2, label));
                }
                else
                {
                    skippedInnerContours++;
                }
            }
            return true;
        }

        // ============================================================
        // HOLE_CHART — bảng toạ độ lỗ, gom theo đường kính (A1, A2… B1…)
        // ============================================================
        [CommandMethod("HOLE_CHART")]
        public void HoleChart()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            var originResult = editor.GetPointWcs("\nChọn gốc toạ độ (0,0) của bảng lỗ: ");
            if (originResult.Status != PromptStatus.OK) return;
            var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các lỗ (đường tròn): " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE") }));
            if (selection.Status != PromptStatus.OK) return;
            var tableResult = editor.GetPointWcs("\nChọn vị trí đặt bảng: ");
            if (tableResult.Status != PromptStatus.OK) return;

            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                var holes = new List<DimensionHole>();
                foreach (var circleId in selection.Value.GetObjectIds())
                {
                    if (transaction.GetObject(circleId, OpenMode.ForRead) is not Circle circle) continue;
                    string label = MechanicalMetadataService.TryReadPartMeta(transaction, circleId, out var meta) && meta != null && System.Text.RegularExpressions.Regex.IsMatch(meta.Spec, @"M\d") ? meta.Spec : string.Empty;
                    holes.Add(new DimensionHole(circle.Center.X, circle.Center.Y, circle.Radius * 2, label));
                }
                var origin = originResult.Value;
                var plan = FlatPatternDimensionPlanner.Plan(origin.X, origin.Y, origin.X + 1, origin.Y + 1, holes, Array.Empty<DimensionLine>());
                double textHeight = ProductionReportService.SuggestTextHeight(database);
                LayerHelper.EnsureLayer(database, transaction, TagLayer, 3);

                var rows = new List<string[]>();
                foreach (var group in plan.HoleGroups)
                {
                    int holeIndex = 1;
                    foreach (var hole in group.Holes)
                    {
                        string tag = $"{group.Tag}{holeIndex++}";
                        database.AppendToModelSpace(transaction, new DBText
                        {
                            Position = new Point3d(hole.CenterX + hole.Diameter / 2 + textHeight * 0.3, hole.CenterY + hole.Diameter / 2, origin.Z),
                            TextString = tag, Height = textHeight, Layer = TagLayer
                        });
                        rows.Add(new[]
                        {
                            tag,
                            (hole.CenterX - origin.X).ToString("0.##", CultureInfo.InvariantCulture),
                            (hole.CenterY - origin.Y).ToString("0.##", CultureInfo.InvariantCulture),
                            "%%c" + hole.Diameter.ToString("0.##", CultureInfo.InvariantCulture),
                            string.IsNullOrEmpty(group.Label) ? "Lỗ thông" : group.Label
                        });
                    }
                }
                TableHelper.CreateTable(database, transaction, tableResult.Value, "BẢNG TOẠ ĐỘ LỖ",
                    new[] { "Ký hiệu", "X", "Y", "Đường kính", "Ghi chú" }, rows, textHeight, textHeight * 2.2, textHeight * 9);
                transaction.Commit();
                editor.WriteMessage($"\n[HOLE_CHART] {holes.Count} lỗ, {plan.HoleGroups.Count} nhóm đường kính: " +
                                    string.Join(", ", plan.HoleGroups.Select(group => $"{group.Tag} = {group.Callout}")));
            }
        }

        // ============================================================
        // FRAME_CUT_SHEET — phiếu thanh khung (hình phác + chiều dài cắt + góc vát + SL)
        // ============================================================
        [CommandMethod("FRAME_CUT_SHEET", CommandFlags.UsePickSet)]
        public void FrameCutSheet()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            ObjectId[]? selectedIds = null;
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0) selectedIds = implied.Value.GetObjectIds();
            if (selectedIds == null)
            {
                var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn khung/thanh <Enter = mọi thanh trong bản vẽ>: " });
                if (selection.Status == PromptStatus.OK) selectedIds = selection.Value.GetObjectIds();
                else if (selection.Status == PromptStatus.Cancel) return;
            }

            BomResult bom;
            using (var readTransaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                var parts = ProductionReportService.CollectParts(database, readTransaction, selectedIds, out _)
                    .Where(part => part.Category is "FrameMember" or "Pipe" || (part.Role == PartRole.Member && part.EffectiveCutLengthMm > 0)).ToList();
                readTransaction.Commit();
                bom = BomBuilder.Build(parts);
            }
            var bars = bom.Rows.Where(row => row.CutLengthMm > 0).OrderBy(row => row.Spec).ThenByDescending(row => row.CutLengthMm).ToList();
            if (bars.Count == 0)
            {
                editor.WriteMessage("\n[FRAME_CUT_SHEET] Không có thanh nào mang chiều dài cắt.");
                return;
            }

            var placement = editor.GetPointWcs("\nĐiểm đặt phiếu thanh (góc trên-trái): ");
            if (placement.Status != PromptStatus.OK) return;

            double longestBar = bars.Max(row => row.CutLengthMm);
            double textHeight = Math.Clamp(longestBar / 120.0, 3.5, 20.0);
            double sectionHeight = Math.Max(textHeight * 2, longestBar / 60.0);   // vẽ phác, không theo tỷ lệ tiết diện
            double rowPitch = sectionHeight + textHeight * 6;

            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                LayerHelper.EnsureLayer(database, transaction, DimensionLayer, 2);
                LayerHelper.EnsureLayer(database, transaction, "MECH_CUTSHEET", 7);
                database.AppendToModelSpace(transaction, new DBText
                {
                    Position = placement.Value + new Vector3d(0, textHeight * 2, 0),
                    TextString = $"PHIẾU CẮT THANH — {bars.Sum(row => row.Qty)} thanh / {bars.Count} loại",
                    Height = textHeight * 1.4, Layer = "MECH_CUTSHEET"
                });

                for (int barIndex = 0; barIndex < bars.Count; barIndex++)
                {
                    var row = bars[barIndex];
                    double length = row.CutLengthMm;
                    var bottomLeft = placement.Value + new Vector3d(0, -barIndex * rowPitch - sectionHeight, 0);
                    var endCutParts = (row.EndCuts ?? string.Empty).Split('/');
                    bool miterStart = endCutParts[0].Trim().StartsWith("45");
                    bool miterEnd = endCutParts.Length > 1 && endCutParts[1].Trim().StartsWith("45");
                    double startInset = miterStart ? sectionHeight : 0, endInset = miterEnd ? sectionHeight : 0;

                    // Thanh vát: mũi nhọn ở cạnh dưới (chiều dài cắt = chiều dài mũi nhọn)
                    var outline = new Polyline();
                    outline.AddVertexAt(0, new Point2d(bottomLeft.X, bottomLeft.Y), 0, 0, 0);
                    outline.AddVertexAt(1, new Point2d(bottomLeft.X + length, bottomLeft.Y), 0, 0, 0);
                    outline.AddVertexAt(2, new Point2d(bottomLeft.X + length - endInset, bottomLeft.Y + sectionHeight), 0, 0, 0);
                    outline.AddVertexAt(3, new Point2d(bottomLeft.X + startInset, bottomLeft.Y + sectionHeight), 0, 0, 0);
                    outline.Closed = true;
                    outline.Elevation = bottomLeft.Z;
                    outline.Layer = "MECH_CUTSHEET";
                    database.AppendToModelSpace(transaction, outline);

                    AppendDimension(database, transaction, new RotatedDimension(0, bottomLeft, bottomLeft + new Vector3d(length, 0, 0),
                        bottomLeft + new Vector3d(0, -textHeight * 2.2, 0), string.Empty, database.Dimstyle), textHeight);

                    string label = $"{(string.IsNullOrEmpty(row.PartNumber) ? $"#{row.ItemNo}" : row.PartNumber)}   {row.Spec}   {row.Material}   " +
                                   $"L = {length:0.#}   cắt {(string.IsNullOrEmpty(row.EndCuts) ? "0°/0°" : row.EndCuts)}   SL = {row.Qty}";
                    database.AppendToModelSpace(transaction, new DBText
                    {
                        Position = bottomLeft + new Vector3d(0, sectionHeight + textHeight * 0.6, 0),
                        TextString = label, Height = textHeight, Layer = "MECH_CUTSHEET"
                    });
                }
                transaction.Commit();
            }
            editor.WriteMessage($"\n[FRAME_CUT_SHEET] Đã vẽ phiếu {bars.Count} loại thanh. Chạy PART_NUMBER trước để phiếu mang mã chi tiết.");
        }

        // ============================================================
        // PART_NUMBER — cấp mã chi tiết theo quy tắc công ty
        // ============================================================
        [CommandMethod("PART_NUMBER")]
        public void PartNumber()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;
            var settings = ProjectSettingsService.Read(database);
            foreach (var fieldKey in new[] { "code", "pattern", "standard" }) ComponentParamsDialog.ForgetCachedField("PART_NUMBER", fieldKey);

            var dialog = ComponentParamsDialog.Prompt(
                "PART_NUMBER",
                "Đánh Mã Chi Tiết (PART_NUMBER)",
                "Cùng quy cách = cùng mã. Nhóm: KH khung, TON tôn chấn, ONG ống, TAM tấm, CT chi tiết máy, MN mua ngoài, TC tiêu chuẩn. Mã cũ được giữ, chỉ cấp mã cho vật tư mới.",
                ParamFieldSpec.Str("code", "Mã dự án {DuAn}", settings.ProjectCode),
                ParamFieldSpec.Str("pattern", "Mẫu mã ({DuAn} {Nhom} {STT})", settings.PartNumberPattern),
                ParamFieldSpec.Check("standard", "Đánh mã cả bu lông/đai ốc tiêu chuẩn", settings.NumberStandardParts),
                ParamFieldSpec.Check("renumber", "Đánh lại TOÀN BỘ (bỏ mã cũ)", false));
            if (dialog == null) return;

            var options = new PartNumberingOptions
            {
                ProjectCode = dialog.GetString("code", settings.ProjectCode).Trim(),
                Pattern = dialog.GetString("pattern", settings.PartNumberPattern).Trim(),
                NumberStandardParts = dialog.GetBool("standard", settings.NumberStandardParts),
                Renumber = dialog.GetBool("renumber", false)
            };
            if (!options.Pattern.Contains("{STT}"))
            {
                editor.WriteMessage("\n[PART_NUMBER] Mẫu mã phải có {STT}.");
                return;
            }
            if (options.Renumber)
            {
                var confirm = new PromptKeywordOptions("\nĐánh lại toàn bộ sẽ đổi mã đã in trên bản vẽ cũ. Tiếp tục? [Co/Khong] <Khong>: ") { AllowNone = true };
                confirm.Keywords.Add("Co");
                confirm.Keywords.Add("Khong");
                confirm.Keywords.Default = "Khong";
                var answer = editor.GetKeywords(confirm);
                if (answer.Status != PromptStatus.OK || answer.StringResult != "Co") return;
            }

            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                var tracked = MechanicalMetadataService.ScanAllPartMeta(database, transaction);
                var result = PartNumberingPlanner.Assign(tracked.Select(part => part.Meta).ToList(), options);
                int written = 0;
                foreach (var part in tracked)
                {
                    if (!result.NumberByPartId.TryGetValue(part.Meta.PartId, out var number)) continue;
                    if (MechanicalMetadataService.UpdatePartMeta(database, transaction, part.ObjectId, meta => meta.PartNumber = number)) written++;
                }
                settings.ProjectCode = options.ProjectCode;
                settings.PartNumberPattern = options.Pattern;
                settings.NumberStandardParts = options.NumberStandardParts;
                ProjectSettingsService.Write(database, transaction, settings);
                transaction.Commit();

                editor.WriteMessage($"\n[PART_NUMBER] Mã mới: {result.NewNumberCount} | giữ nguyên: {result.KeptNumberCount} | ghi vào {written} cấu kiện.");
                foreach (var warning in result.Warnings)
                {
                    editor.WriteMessage($"\n   ! {warning}");
                    WarningCenter.Add("PART_NUMBER", warning);
                }
            }
            DrawingEventHub.NotifyManualChange("PART_NUMBER");
        }

        private static ObjectId[]? SelectOrImplied(Editor editor, string message)
        {
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0) return implied.Value.GetObjectIds();
            var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = message });
            return selection.Status == PromptStatus.OK ? selection.Value.GetObjectIds() : null;
        }
    }
}
