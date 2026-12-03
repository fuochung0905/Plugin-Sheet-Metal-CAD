using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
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
using Cad.Geometry.Mechanical;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>An toàn máy: khoảng cách an toàn qua lỗ tấm che (ISO 13857), vùng quét của bộ phận chuyển động.</summary>
    public class SafetyCommands
    {
        private const string EnvelopeLayer = "MECH_ENVELOPE";

        // ============================================================ GUARD_CHECK
        [CommandMethod("GUARD_CHECK")]
        public void GuardCheck()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            var dialog = ComponentParamsDialog.Prompt("GUARD_CHECK", "Khoảng Cách An Toàn Tấm Che (ISO 13857)",
                "Bảng 4 ISO 13857:2019 — với tới qua lỗ mở đều (người ≥ 14 tuổi). e = bề rộng khe / cạnh lỗ vuông / đường kính lỗ tròn.",
                ParamFieldSpec.Num("opening", "Kích thước lỗ mở e", 20),
                ParamFieldSpec.Combo("shape", "Hình dạng lỗ", new[] { "Lỗ vuông (lưới)", "Lỗ tròn (tôn đột lỗ)", "Khe dài" }, "Lỗ vuông (lưới)"),
                ParamFieldSpec.Num("slotLength", "Chiều dài khe (chỉ với khe)", 0),
                ParamFieldSpec.Check("measure", "Đo khoảng cách thực tế trên bản vẽ (2 điểm)", true));
            if (dialog == null) return;

            double opening = dialog.GetDouble("opening", 20);
            string shapeText = dialog.GetString("shape");
            var shape = shapeText.StartsWith("Lỗ tròn") ? GuardOpeningShape.Round : shapeText.StartsWith("Khe") ? GuardOpeningShape.Slot : GuardOpeningShape.Square;
            double actualDistance = -1;
            if (dialog.GetBool("measure", true))
            {
                var guardPoint = editor.GetPointWcs("\nĐiểm trên mặt tấm che (tại lỗ mở): ");
                if (guardPoint.Status == PromptStatus.OK)
                {
                    var hazardPoint = editor.GetPointWcs(new PromptPointOptions("\nĐiểm GẦN NHẤT của bộ phận nguy hiểm (dao, bánh răng, puly, vùng kẹp): ") { UseBasePoint = true, BasePoint = guardPoint.UcsValue });
                    if (hazardPoint.Status == PromptStatus.OK) actualDistance = guardPoint.Value.DistanceTo(hazardPoint.Value);
                }
            }

            var result = MachineSafetyCalculator.CheckOpening(opening, shape, actualDistance, dialog.GetDouble("slotLength", 0));
            string verdict = result.Passed == null ? "" : result.Passed.Value ? " — ĐẠT" : " — KHÔNG ĐẠT";
            editor.WriteMessage($"\n[GUARD_CHECK] Lỗ e = {opening:0.#} mm ({shapeText}): với tới {result.BodyPart}" +
                                (result.RequiredDistanceMillimeters.HasValue ? $", khoảng cách an toàn ≥ {result.RequiredDistanceMillimeters:0} mm" : string.Empty) +
                                (actualDistance >= 0 ? $", thực tế {actualDistance:0} mm" : string.Empty) + verdict);
            foreach (var note in result.Notes) editor.WriteMessage($"\n   · {note}");
            if (actualDistance >= 0)
            {
                double maximumOpening = MachineSafetyCalculator.MaximumOpeningForDistance(actualDistance, shape);
                editor.WriteMessage($"\n   Với khoảng cách {actualDistance:0} mm, lỗ {(shape == GuardOpeningShape.Slot ? "khe" : shape == GuardOpeningShape.Round ? "tròn" : "vuông")} lớn nhất cho phép: {(maximumOpening > 0 ? $"e ≤ {maximumOpening:0} mm" : "phải che kín")}.");
            }
            if (result.Passed == false)
                WarningCenter.Add("GUARD_CHECK", $"Tấm che lỗ {opening:0} mm cách vùng nguy hiểm {Math.Max(0, actualDistance):0} mm — chưa đạt ISO 13857.");
        }

        // ============================================================ SWEEP_ENVELOPE
        [CommandMethod("SWEEP_ENVELOPE", CommandFlags.UsePickSet)]
        public void SweepEnvelope()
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
                var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn bộ phận chuyển động (khối 3D/block — chi tiết con đi kèm): " });
                if (selection.Status != PromptStatus.OK) return;
                selectedIds = selection.Value.GetObjectIds();
            }

            var modeOptions = new PromptKeywordOptions("\nChuyển động [TinhTien/Quay] <TinhTien>: ") { AllowNone = true };
            modeOptions.Keywords.Add("TinhTien");
            modeOptions.Keywords.Add("Quay");
            modeOptions.Keywords.Default = "TinhTien";
            var mode = editor.GetKeywords(modeOptions);
            if (mode.Status == PromptStatus.Cancel) return;
            bool rotary = mode.Status == PromptStatus.OK && mode.StringResult == "Quay";

            List<double[]> steps;
            if (rotary)
            {
                var axisStart = editor.GetPointWcs("\nĐiểm thứ nhất trên trục quay: ");
                if (axisStart.Status != PromptStatus.OK) return;
                var axisEnd = editor.GetPointWcs(new PromptPointOptions("\nĐiểm thứ hai trên trục quay: ") { UseBasePoint = true, BasePoint = axisStart.UcsValue });
                if (axisEnd.Status != PromptStatus.OK) return;
                var angleAnswer = editor.GetDouble(new PromptDoubleOptions("\nGóc quay (độ, âm = ngược chiều) <90>: ") { AllowNone = true, DefaultValue = 90, UseDefaultValue = true });
                if (angleAnswer.Status == PromptStatus.Cancel) return;
                double angle = angleAnswer.Status == PromptStatus.OK ? angleAnswer.Value : 90;
                var axis = (axisEnd.Value - axisStart.Value);
                if (axis.Length < 1e-9) return;
                steps = MachineSafetyCalculator.RotarySweepSteps(new RoutePoint(axisStart.Value.X, axisStart.Value.Y, axisStart.Value.Z),
                    new RoutePoint(axis.X, axis.Y, axis.Z).Normalized(), angle, 10);
            }
            else
            {
                var start = editor.GetPointWcs("\nĐiểm đầu hành trình: ");
                if (start.Status != PromptStatus.OK) return;
                var end = editor.GetPointWcs(new PromptPointOptions("\nĐiểm cuối hành trình: ") { UseBasePoint = true, BasePoint = start.UcsValue });
                if (end.Status != PromptStatus.OK) return;
                var travel = end.Value - start.Value;
                steps = MachineSafetyCalculator.LinearSweepSteps(new RoutePoint(travel.X, travel.Y, travel.Z), 8);
            }

            int clashCount = 0;
            using (document.LockDocument())
            using (var transaction = database.TransactionManager.StartTransaction())
            {
                // Bộ phận chuyển động + chi tiết con
                var tree = PartTreeService.ScanDrawing(database, transaction);
                var movingIds = new HashSet<ObjectId>(selectedIds);
                foreach (var node in tree.All.Where(node => selectedIds.Contains(node.Ref)).ToList())
                    foreach (var child in tree.GetDescendants(node.Meta.PartId)) movingIds.Add(child.Ref);

                var baseSolids = new List<Solid3d>();
                foreach (var entityId in movingIds) CollectSolids(transaction, entityId, Matrix3d.Identity, baseSolids, 0);
                if (baseSolids.Count == 0)
                {
                    editor.WriteMessage("\n[SWEEP_ENVELOPE] Không có khối 3D trong bộ phận chuyển động.");
                    return;
                }

                Solid3d? envelope = null;
                try
                {
                    foreach (var solid in baseSolids)
                    {
                        if (envelope == null) envelope = (Solid3d)solid.Clone();
                        else using (var copy = (Solid3d)solid.Clone()) envelope.BooleanOperation(BooleanOperationType.BoolUnite, copy);
                        foreach (var step in steps)
                        {
                            using var moved = (Solid3d)solid.Clone();
                            moved.TransformBy(new Matrix3d(step));
                            try { envelope.BooleanOperation(BooleanOperationType.BoolUnite, moved); }
                            catch (Autodesk.AutoCAD.Runtime.Exception exception) { ErrorLog.Write("SWEEP_ENVELOPE", exception); }
                        }
                    }
                }
                finally
                {
                    foreach (var solid in baseSolids) solid.Dispose();
                }
                if (envelope == null) return;

                LayerHelper.EnsureLayer(database, transaction, EnvelopeLayer, 1);
                envelope.Layer = EnvelopeLayer;
                envelope.Color = Color.FromColorIndex(ColorMethod.ByAci, 1);
                envelope.Transparency = new Transparency((byte)76);   // alpha 76 ≈ trong suốt 70%
                var envelopeId = database.AppendToModelSpace(transaction, envelope);

                // Va chạm vùng quét với các khối khác (trừ chính bộ phận chuyển động)
                var envelopeBounds = envelope.GeometricExtents;
                var modelSpace = (BlockTableRecord)transaction.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(database), OpenMode.ForRead);
                foreach (ObjectId entityId in modelSpace)
                {
                    if (entityId == envelopeId || movingIds.Contains(entityId)) continue;
                    if (transaction.GetObject(entityId, OpenMode.ForRead) is not Solid3d other) continue;
                    if (other.Layer == EnvelopeLayer) continue;
                    try
                    {
                        var otherBounds = other.GeometricExtents;
                        if (otherBounds.MinPoint.X > envelopeBounds.MaxPoint.X || otherBounds.MaxPoint.X < envelopeBounds.MinPoint.X ||
                            otherBounds.MinPoint.Y > envelopeBounds.MaxPoint.Y || otherBounds.MaxPoint.Y < envelopeBounds.MinPoint.Y ||
                            otherBounds.MinPoint.Z > envelopeBounds.MaxPoint.Z || otherBounds.MaxPoint.Z < envelopeBounds.MinPoint.Z) continue;
                        envelope.CheckInterference(other, false, out bool interferes, out Solid3d _);
                        if (!interferes) continue;
                        clashCount++;
                        MechanicalMetadataService.TryReadPartMeta(transaction, entityId, out var otherMeta);
                        string label = otherMeta != null ? otherMeta.Spec : $"khối {entityId.Handle}";
                        editor.WriteMessage($"\n  ! Vùng quét chạm {label}");
                        WarningCenter.Add("SWEEP_ENVELOPE", $"Vùng quét bộ phận chuyển động chạm {label}", entityId);
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception exception) { ErrorLog.Write("SWEEP_ENVELOPE", exception); }
                }
                transaction.Commit();
            }
            editor.WriteMessage($"\n[SWEEP_ENVELOPE] Đã dựng vùng quét ({steps.Count + 1} vị trí) trên layer {EnvelopeLayer}. " +
                                (clashCount == 0 ? "Không chạm chi tiết nào." : $"{clashCount} chi tiết nằm trong vùng quét — kiểm tra va chạm/vùng kẹp, bố trí tấm che (GUARD_CHECK)."));
            DrawingEventHub.NotifyManualChange("SWEEP_ENVELOPE");
        }

        private static void CollectSolids(Transaction transaction, ObjectId entityId, Matrix3d transform, List<Solid3d> solids, int depth)
        {
            if (depth > 3 || entityId.IsErased) return;
            var entity = transaction.GetObject(entityId, OpenMode.ForRead);
            if (entity is Solid3d solid)
            {
                var clone = (Solid3d)solid.Clone();
                if (!transform.IsEqualTo(Matrix3d.Identity)) clone.TransformBy(transform);
                solids.Add(clone);
            }
            else if (entity is BlockReference reference)
            {
                var definition = (BlockTableRecord)transaction.GetObject(reference.BlockTableRecord, OpenMode.ForRead);
                foreach (ObjectId childId in definition) CollectSolids(transaction, childId, transform * reference.BlockTransform, solids, depth + 1);
            }
        }
    }
}
