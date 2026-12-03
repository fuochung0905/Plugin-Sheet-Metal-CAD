using System;
using System.Collections.Generic;
using System.Globalization;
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
using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>Lệnh kiểm tra kỹ thuật: gắn dung sai lắp ghép, kiểm tra dầm, kiểm tra va chạm.</summary>
    public class EngineeringCommands
    {
        // ============================================================
        // FIT_ASSIGN — gắn kiểu lắp ISO 286 vào chi tiết + ghi chú
        // ============================================================
        [CommandMethod("FIT_ASSIGN", CommandFlags.UsePickSet)]
        public void FitAssign()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            var selection = editor.GetEntity(new PromptEntityOptions("\nChọn chi tiết lắp ghép (trục, lỗ, ổ bi, chốt…) <Enter = chỉ tra cứu>: ") { AllowNone = true });
            if (selection.Status == PromptStatus.Cancel) return;
            ObjectId targetId = selection.Status == PromptStatus.OK ? selection.ObjectId : ObjectId.Null;

            double defaultDiameter = 30.0;
            if (!targetId.IsNull)
            {
                using var readTransaction = document.Database.TransactionManager.StartOpenCloseTransaction();
                if (MechanicalMetadataService.TryReadPartMeta(readTransaction, targetId, out var existingMeta) && existingMeta != null && existingMeta.DiameterMm > 0)
                    defaultDiameter = existingMeta.DiameterMm;
                else if (readTransaction.GetObject(targetId, OpenMode.ForRead) is Circle circle)
                    defaultDiameter = Math.Round(circle.Radius * 2, 3);
                readTransaction.Commit();
            }
            ComponentParamsDialog.ForgetCachedField("FIT_ASSIGN", "dia");

            const string CustomChoice = "Tự nhập kiểu lắp…";
            var applicationChoices = Iso286FitCalculator.Recommendations
                .Select(recommendation => $"{recommendation.Application} — {recommendation.FitCode}")
                .Concat(new[] { CustomChoice }).ToArray();

            var dialog = ComponentParamsDialog.Prompt(
                "FIT_ASSIGN",
                "Gắn Dung Sai Lắp Ghép ISO 286 (FIT_ASSIGN)",
                "Chọn theo ứng dụng hoặc tự nhập (vd H7/k6). Kết quả lưu vào metadata chi tiết và có thể ghi chú lên bản vẽ.",
                ParamFieldSpec.Num("dia", "Đường kính danh nghĩa D", defaultDiameter),
                ParamFieldSpec.Combo("app", "Ứng dụng", applicationChoices, applicationChoices[0]),
                ParamFieldSpec.Str("custom", "Kiểu lắp tự nhập (Lỗ/Trục)", "H7/g6"),
                ParamFieldSpec.Check("note", "Ghi chú lên bản vẽ", true));
            if (dialog == null) return;

            double nominalDiameter = dialog.GetDouble("dia", defaultDiameter);
            string applicationText = dialog.GetString("app", applicationChoices[0]);
            var chosenRecommendation = Iso286FitCalculator.Recommendations.FirstOrDefault(recommendation => applicationText.StartsWith(recommendation.Application));
            string fitCode = chosenRecommendation?.FitCode ?? dialog.GetString("custom", "H7/g6").Trim();

            FitCalculationResult fit;
            try { fit = Iso286FitCalculator.Calculate(nominalDiameter, fitCode); }
            catch (System.Exception exception)
            {
                editor.WriteMessage($"\n[FIT_ASSIGN] {exception.Message}");
                return;
            }

            editor.WriteMessage($"\n[FIT_ASSIGN] {fit.Summary}");
            if (chosenRecommendation != null) editor.WriteMessage($"\n   Ghi chú: {chosenRecommendation.Note}");

            string fitLabel = $"Ø{nominalDiameter.ToString("0.###", CultureInfo.InvariantCulture)} {fit.FitCode}";
            string noteText = $"{fitLabel}\\PLỗ {fit.Hole.Code} {fit.Hole.Format()} | Trục {fit.Shaft.Code} {fit.Shaft.Format()}\\P{fit.FitType}";

            Point3d? notePoint = null;
            if (dialog.GetBool("note", true))
            {
                var pointResult = editor.GetPointWcs("\nChọn vị trí ghi chú dung sai <Enter = bỏ qua>: ");
                if (pointResult.Status == PromptStatus.OK) notePoint = pointResult.Value;
            }

            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                if (!targetId.IsNull)
                {
                    bool written = MechanicalMetadataService.UpdatePartMeta(document.Database, transaction, targetId, meta =>
                    {
                        meta.FitCode = fitLabel;
                        meta.FitNote = fit.Summary;
                        if (meta.DiameterMm <= 0) meta.DiameterMm = nominalDiameter;
                    });
                    editor.WriteMessage(written
                        ? "\n   Đã lưu kiểu lắp vào metadata chi tiết (xuất hiện trong BOM/bản vẽ chi tiết)."
                        : "\n   ! Đối tượng chưa có metadata cơ khí — chỉ ghi chú, không lưu được vào chi tiết.");
                }

                if (notePoint.HasValue)
                {
                    AutoCAD.Shared.Utils.LayerHelper.EnsureLayer(document.Database, transaction, "MECH_NOTE", 3);
                    double textHeight = ProductionReportService.SuggestTextHeight(document.Database);
                    document.Database.AppendToModelSpace(transaction, new MText
                    {
                        Location = notePoint.Value,
                        Contents = noteText,
                        TextHeight = textHeight,
                        Layer = "MECH_NOTE",
                        Normal = editor.CurrentUserCoordinateSystem.CoordinateSystem3d.Zaxis
                    });
                }
                transaction.Commit();
            }
            DrawingEventHub.NotifyManualChange("FIT_ASSIGN");
        }

        // ============================================================
        // BEAM_CHECK — độ võng & ứng suất thanh ngang chịu tải
        // ============================================================
        [CommandMethod("BEAM_CHECK", CommandFlags.UsePickSet)]
        public void BeamCheck()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            var selection = editor.GetEntity(new PromptEntityOptions("\nChọn thanh khung cần kiểm tra <Enter = nhập tay quy cách>: ") { AllowNone = true });
            if (selection.Status == PromptStatus.Cancel) return;

            string defaultSpecification = "SHS 40x40x2", defaultMaterial = "";
            double defaultSpan = 1000.0;
            if (selection.Status == PromptStatus.OK)
            {
                using var readTransaction = document.Database.TransactionManager.StartOpenCloseTransaction();
                if (MechanicalMetadataService.TryReadPartMeta(readTransaction, selection.ObjectId, out var memberMeta) && memberMeta != null)
                {
                    defaultSpecification = memberMeta.Spec;
                    defaultMaterial = memberMeta.Material;
                    if (memberMeta.EffectiveCutLengthMm > 0) defaultSpan = memberMeta.EffectiveCutLengthMm;
                    if (Math.Abs(memberMeta.AxisDirZ) > 0.9)
                        editor.WriteMessage("\n   ! Thanh đứng (cột) — lệnh này kiểm tra uốn của thanh ngang; cột cần kiểm tra ổn định nén riêng.");
                }
                readTransaction.Commit();
            }
            foreach (var fieldKey in new[] { "spec", "mat", "span" }) ComponentParamsDialog.ForgetCachedField("BEAM_CHECK", fieldKey);
            var projectSettings = ProjectSettingsService.Read(document.Database);

            var dialog = ComponentParamsDialog.Prompt(
                "BEAM_CHECK",
                "Kiểm Tra Dầm Khung (BEAM_CHECK)",
                "Uốn do tải thẳng đứng: độ võng ≤ L/giới hạn và ứng suất ≤ σch/hệ số an toàn. Khung nhôm/bắt bu lông nên chọn gối khớp.",
                ParamFieldSpec.Str("spec", "Quy cách (vd SHS 40x40x2, ALU-4040)", defaultSpecification),
                ParamFieldSpec.Str("mat", "Vật liệu (trống = theo quy cách)", defaultMaterial),
                ParamFieldSpec.Num("span", "Nhịp tính toán L", defaultSpan),
                ParamFieldSpec.Combo("support", "Liên kết hai đầu", new[] { "Khớp (bu lông/ke góc)", "Ngàm (hàn kín)", "Công-xôn" }, "Khớp (bu lông/ke góc)"),
                ParamFieldSpec.Num("q", "Tải phân bố trên thanh (tổng)", 50.0, "kg"),
                ParamFieldSpec.Num("p", "Tải tập trung giữa nhịp / đầu công-xôn", 0.0, "kg"),
                ParamFieldSpec.Check("self", "Kể tự trọng thanh", true),
                ParamFieldSpec.Num("limit", "Độ võng cho phép L/…", projectSettings.DeflectionLimitRatio, ""),
                ParamFieldSpec.Num("sf", "Hệ số an toàn ứng suất", 1.5, ""));
            if (dialog == null) return;

            string specification = dialog.GetString("spec", defaultSpecification);
            string material = dialog.GetString("mat", defaultMaterial).Trim();
            var section = BeamCalculator.ResolveSection(specification, material);
            if (section == null)
            {
                editor.WriteMessage($"\n[BEAM_CHECK] Không nhận dạng được quy cách '{specification}'. Dùng dạng SHS 40x40x2, RHS 80x40x3 hoặc ALU-4040.");
                return;
            }

            string supportText = dialog.GetString("support");
            var loadCase = new BeamLoadCase
            {
                SpanMillimeters = Math.Max(1, dialog.GetDouble("span", defaultSpan)),
                Support = supportText.StartsWith("Ngàm") ? BeamSupportKind.FixedBothEnds
                        : supportText.StartsWith("Công") ? BeamSupportKind.Cantilever
                        : BeamSupportKind.SimplySupported,
                DistributedLoadKg = Math.Max(0, dialog.GetDouble("q", 50)),
                PointLoadKg = Math.Max(0, dialog.GetDouble("p", 0)),
                IncludeSelfWeight = dialog.GetBool("self", true),
                DeflectionLimitRatio = Math.Max(50, dialog.GetDouble("limit", projectSettings.DeflectionLimitRatio)),
                SafetyFactor = Math.Max(1, dialog.GetDouble("sf", 1.5))
            };
            var result = BeamCalculator.Check(section, loadCase);

            editor.WriteMessage($"\n[BEAM_CHECK] {section.Code} ({section.Material}) L={loadCase.SpanMillimeters:0} mm, I={section.SecondMomentMm4 / 1e4:0.##} cm⁴, W={section.SectionModulusMm3 / 1e3:0.##} cm³");
            editor.WriteMessage($"\n   Độ võng: {result.MaximumDeflectionMillimeters:0.###} mm / cho phép {result.AllowedDeflectionMillimeters:0.###} mm (L/{loadCase.DeflectionLimitRatio:0}) → {result.DeflectionUtilization:P0}");
            editor.WriteMessage($"\n   Ứng suất uốn: {result.BendingStressMpa:0.#} MPa / cho phép {result.AllowedStressMpa:0.#} MPa → {result.StressUtilization:P0}");
            editor.WriteMessage($"\n   Tải phân bố tối đa còn đạt: ≈ {result.MaximumDistributedLoadKg:0.#} kg   ⇒ {(result.Passed ? "ĐẠT" : "KHÔNG ĐẠT")}");
            foreach (var note in result.Notes) editor.WriteMessage($"\n   · {note}");

            if (!result.Passed)
            {
                WarningCenter.Add("BEAM_CHECK",
                    $"{section.Code} L={loadCase.SpanMillimeters:0}: võng {result.DeflectionUtilization:P0}, ứng suất {result.StressUtilization:P0} — tăng tiết diện hoặc thêm giằng/cột giữa.",
                    selection.Status == PromptStatus.OK ? selection.ObjectId : default);
            }
        }

        // ============================================================
        // CLASH_CHECK — kiểm tra va chạm giữa các khối 3D (kể cả trong block)
        // ============================================================
        private sealed class ClashCandidate
        {
            public Solid3d Solid = null!;
            public bool IsTemporaryClone;
            public ObjectId OwnerId;
            public Extents3d Bounds;
            public MechanicalPartMeta? Meta;
            public string Label = string.Empty;
        }

        [CommandMethod("CLASH_CHECK", CommandFlags.UsePickSet)]
        public void ClashCheck()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            ObjectId[]? selectedIds = null;
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0) selectedIds = implied.Value.GetObjectIds();

            var dialog = ComponentParamsDialog.Prompt(
                "CLASH_CHECK",
                "Kiểm Tra Va Chạm 3D (CLASH_CHECK)",
                "Lọc thô bằng hộp bao, sau đó giao khối thật. Bỏ qua tiếp xúc mặt (thể tích giao ≈ 0).",
                ParamFieldSpec.Num("minVolume", "Thể tích giao tối thiểu để báo", 1.0, "mm³"),
                ParamFieldSpec.Check("skipParent", "Bỏ qua cặp cha–con (bu lông trong lỗ taro, chân trong cột…)", true),
                ParamFieldSpec.Check("skipFastener", "Bỏ qua bu lông/đai ốc/vòng đệm", false),
                ParamFieldSpec.Check("mark", "Vẽ khối giao (layer MECH_CLASH, màu đỏ)", true));
            if (dialog == null) return;

            if (selectedIds == null)
            {
                var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn vùng cần kiểm tra <Enter = toàn bản vẽ>: " });
                if (selection.Status == PromptStatus.OK) selectedIds = selection.Value.GetObjectIds();
                else if (selection.Status == PromptStatus.Cancel) return;
            }

            double minimumVolume = Math.Max(0, dialog.GetDouble("minVolume", 1.0));
            bool skipParentChild = dialog.GetBool("skipParent", true);
            bool skipFasteners = dialog.GetBool("skipFastener", false);
            bool markIntersections = dialog.GetBool("mark", true);

            var candidates = new List<ClashCandidate>();
            int clashCount = 0, testedPairCount = 0;
            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                try
                {
                    if (selectedIds == null)
                    {
                        var blockTable = (BlockTable)transaction.GetObject(document.Database.BlockTableId, OpenMode.ForRead);
                        var modelSpace = (BlockTableRecord)transaction.GetObject(blockTable[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                        selectedIds = modelSpace.Cast<ObjectId>().ToArray();
                    }

                    foreach (var entityId in selectedIds)
                    {
                        if (entityId.IsErased || transaction.GetObject(entityId, OpenMode.ForRead) is not Entity entity) continue;
                        MechanicalMetadataService.TryReadPartMeta(transaction, entityId, out var ownerMeta);
                        if (skipFasteners && ownerMeta?.Role == PartRole.Fastener) continue;
                        if (ownerMeta?.Role == PartRole.Feature) continue;
                        string label = ownerMeta != null ? $"{ownerMeta.Spec}" : entity.GetType().Name;

                        if (entity is Solid3d solid)
                        {
                            try { candidates.Add(new ClashCandidate { Solid = solid, OwnerId = entityId, Bounds = solid.GeometricExtents, Meta = ownerMeta, Label = label }); }
                            catch (Autodesk.AutoCAD.Runtime.Exception) { }
                        }
                        else if (entity is BlockReference blockReference)
                        {
                            CollectBlockSolids(transaction, blockReference.BlockTableRecord, blockReference.BlockTransform, entityId, ownerMeta, label, candidates, 0);
                        }
                    }

                    if (candidates.Count < 2)
                    {
                        editor.WriteMessage("\n[CLASH_CHECK] Cần ít nhất 2 khối 3D để kiểm tra.");
                        transaction.Commit();
                        return;
                    }

                    if (markIntersections) AutoCAD.Shared.Utils.LayerHelper.EnsureLayer(document.Database, transaction, "MECH_CLASH", 1);
                    var sortedCandidates = candidates.OrderBy(candidate => candidate.Bounds.MinPoint.X).ToList();
                    const double BoundsTolerance = 0.01;

                    for (int firstIndex = 0; firstIndex < sortedCandidates.Count; firstIndex++)
                    {
                        var first = sortedCandidates[firstIndex];
                        for (int secondIndex = firstIndex + 1; secondIndex < sortedCandidates.Count; secondIndex++)
                        {
                            var second = sortedCandidates[secondIndex];
                            if (second.Bounds.MinPoint.X > first.Bounds.MaxPoint.X - BoundsTolerance) break; // sweep theo X
                            if (first.OwnerId == second.OwnerId) continue;                                    // cùng một block
                            if (!BoundsOverlap(first.Bounds, second.Bounds, BoundsTolerance)) continue;
                            if (skipParentChild && IsParentChildPair(first.Meta, second.Meta)) continue;

                            testedPairCount++;
                            Solid3d? commonSolid = null;
                            try
                            {
                                bool interferes = first.Solid.CheckInterference(second.Solid);
                                if (!interferes) continue;
                                commonSolid = (Solid3d)first.Solid.Clone();
                                using (var secondCopy = (Solid3d)second.Solid.Clone())
                                    commonSolid.BooleanOperation(BooleanOperationType.BoolIntersect, secondCopy);
                                double commonVolume = 0;
                                try { commonVolume = commonSolid.MassProperties.Volume; } catch (Autodesk.AutoCAD.Runtime.Exception) { }
                                if (commonVolume < minimumVolume) continue;

                                clashCount++;
                                string message = $"Va chạm: {first.Label} ↔ {second.Label} (giao {commonVolume:0.#} mm³)";
                                editor.WriteMessage($"\n  ! {message}");
                                WarningCenter.Add("CLASH_CHECK", message, first.OwnerId);
                                if (markIntersections)
                                {
                                    commonSolid.Layer = "MECH_CLASH";
                                    commonSolid.Color = Color.FromColorIndex(ColorMethod.ByAci, 1);
                                    document.Database.AppendToModelSpace(transaction, commonSolid);
                                    commonSolid = null; // đã thuộc bản vẽ
                                }
                            }
                            catch (Autodesk.AutoCAD.Runtime.Exception exception)
                            {
                                editor.WriteMessage($"\n  ? Không giao được {first.Label} ↔ {second.Label}: {exception.ErrorStatus}");
                            }
                            finally
                            {
                                commonSolid?.Dispose();
                            }
                        }
                    }
                    transaction.Commit();
                }
                finally
                {
                    foreach (var candidate in candidates.Where(candidate => candidate.IsTemporaryClone)) candidate.Solid.Dispose();
                }
            }

            editor.WriteMessage(clashCount == 0
                ? $"\n[CLASH_CHECK] {candidates.Count} khối, {testedPairCount} cặp giao hộp bao — KHÔNG có va chạm."
                : $"\n[CLASH_CHECK] {candidates.Count} khối, {testedPairCount} cặp giao hộp bao — {clashCount} VA CHẠM (xem bảng cảnh báo / layer MECH_CLASH).");
            if (clashCount > 0) DrawingEventHub.NotifyManualChange("CLASH_CHECK");
        }

        private static void CollectBlockSolids(Transaction transaction, ObjectId blockDefinitionId, Matrix3d transform, ObjectId ownerId,
            MechanicalPartMeta? ownerMeta, string label, List<ClashCandidate> candidates, int depth)
        {
            if (depth > 3) return;
            var blockDefinition = (BlockTableRecord)transaction.GetObject(blockDefinitionId, OpenMode.ForRead);
            foreach (ObjectId childId in blockDefinition)
            {
                var child = transaction.GetObject(childId, OpenMode.ForRead);
                if (child is Solid3d childSolid)
                {
                    var clone = (Solid3d)childSolid.Clone();
                    clone.TransformBy(transform);
                    try { candidates.Add(new ClashCandidate { Solid = clone, IsTemporaryClone = true, OwnerId = ownerId, Bounds = clone.GeometricExtents, Meta = ownerMeta, Label = label }); }
                    catch (Autodesk.AutoCAD.Runtime.Exception) { clone.Dispose(); }
                }
                else if (child is BlockReference nestedReference)
                {
                    CollectBlockSolids(transaction, nestedReference.BlockTableRecord, transform * nestedReference.BlockTransform, ownerId, ownerMeta, label, candidates, depth + 1);
                }
            }
        }

        private static bool BoundsOverlap(Extents3d first, Extents3d second, double tolerance) =>
            first.MinPoint.X < second.MaxPoint.X - tolerance && second.MinPoint.X < first.MaxPoint.X - tolerance &&
            first.MinPoint.Y < second.MaxPoint.Y - tolerance && second.MinPoint.Y < first.MaxPoint.Y - tolerance &&
            first.MinPoint.Z < second.MaxPoint.Z - tolerance && second.MinPoint.Z < first.MaxPoint.Z - tolerance;

        private static bool IsParentChildPair(MechanicalPartMeta? first, MechanicalPartMeta? second)
        {
            if (first == null || second == null) return false;
            if (!string.IsNullOrEmpty(first.ParentId) && first.ParentId == second.PartId) return true;
            if (!string.IsNullOrEmpty(second.ParentId) && second.ParentId == first.PartId) return true;
            // Bu lông/vòng đệm/đai ốc cùng một cụm lắp (anh em cùng cha)
            return first.Role == PartRole.Fastener && second.Role == PartRole.Fastener &&
                   !string.IsNullOrEmpty(first.ParentId) && first.ParentId == second.ParentId;
        }
    }
}
