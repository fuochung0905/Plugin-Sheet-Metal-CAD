using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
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
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>Thay quy cách hàng loạt: khung FRAME_GEN (đổi thanh/kiểu cắt) và cụm bu lông (đổi cỡ/kiểu đầu/cấp bền).</summary>
    public class ReplaceCommands
    {
        private const string KeepValue = "Giữ nguyên";

        [CommandMethod("PART_REPLACE", CommandFlags.UsePickSet)]
        public void PartReplace()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            if (!DrawingUnitsGuard.Confirm(document)) return;

            ObjectId pickedId = ObjectId.Null;
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0)
                pickedId = implied.Value[0].ObjectId;
            if (pickedId.IsNull)
            {
                var pickResult = editor.GetEntity("\nChọn một thanh khung (FRAME_GEN) hoặc bu lông/đai ốc/vòng đệm cần thay quy cách: ");
                if (pickResult.Status != PromptStatus.OK) return;
                pickedId = pickResult.ObjectId;
            }

            MechanicalPartMeta? pickedMeta;
            using (var readTransaction = document.Database.TransactionManager.StartOpenCloseTransaction())
            {
                MechanicalMetadataService.TryReadPartMeta(readTransaction, pickedId, out pickedMeta);
                readTransaction.Commit();
            }
            if (pickedMeta == null)
            {
                editor.WriteMessage("\n[PART_REPLACE] Đối tượng chưa có metadata cơ khí.");
                return;
            }
            if (pickedMeta.Released)
            {
                editor.WriteMessage($"\n[PART_REPLACE] Cụm đã phát hành (rev {pickedMeta.ReleasedRevision}) — mở khoá bằng PART_RELEASE trước khi thay quy cách.");
                return;
            }

            if (!string.IsNullOrEmpty(pickedMeta.RebuildJson) && pickedMeta.CommandName.StartsWith("FRAME_GEN", StringComparison.OrdinalIgnoreCase))
                ReplaceFrame(document, pickedMeta);
            else if (pickedMeta.Category == "Fastener")
                ReplaceFasteners(document, pickedMeta);
            else
                editor.WriteMessage($"\n[PART_REPLACE] Chưa hỗ trợ thay quy cách cho loại '{pickedMeta.Category}' (hỗ trợ: khung FRAME_GEN, bu lông).");
        }

        /// <summary>Bật/tắt hỏi nhanh [LanTruoc/HopThoai] trước khi mở hộp thoại thông số.</summary>
        [CommandMethod("PARAM_MODE")]
        public void ToggleParameterMode()
        {
            ComponentParamsDialog.QuickRepeatEnabled = !ComponentParamsDialog.QuickRepeatEnabled;
            Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(ComponentParamsDialog.QuickRepeatEnabled
                ? "\n[PARAM_MODE] Bật: lệnh đã có thông số lần trước sẽ hỏi [LanTruoc/HopThoai] — Enter để chạy ngay."
                : "\n[PARAM_MODE] Tắt: luôn mở hộp thoại thông số.");
        }

        // ------------------------------------------------------------------ KHUNG
        private static void ReplaceFrame(Document document, MechanicalPartMeta pickedMeta)
        {
            var editor = document.Editor;
            FrameRebuildParameters? parameters;
            try { parameters = JsonSerializer.Deserialize<FrameRebuildParameters>(pickedMeta.RebuildJson); }
            catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ReplaceCommands", swallowedException); parameters = null; }
            if (parameters == null)
            {
                editor.WriteMessage("\n[PART_REPLACE] Không đọc được tham số dựng khung.");
                return;
            }

            var profileNames = FrameCutPlanCalculator.ProfileNames.ToArray();
            var dialog = ComponentParamsDialog.Prompt(
                "PART_REPLACE_FRAME",
                "Thay Quy Cách Khung (PART_REPLACE)",
                $"Khung {parameters.Length:0}x{parameters.Width:0}x{parameters.Height:0} — hiện tại: {parameters.ProfileKey}, {parameters.JointStyle}. Khung được dựng lại đúng vị trí, giữ mã cấu kiện.",
                ParamFieldSpec.Combo("profile", "Quy cách thanh mới", profileNames, profileNames.Contains(parameters.ProfileKey) ? parameters.ProfileKey : profileNames[0]),
                ParamFieldSpec.Combo("joint", "Kiểu cắt góc", new[] { "Butt/Trim (lùi đầu + gap)", "Miter 45° (khung trên)" },
                    parameters.JointStyle == FrameJointStyle.Miter45 ? "Miter 45° (khung trên)" : "Butt/Trim (lùi đầu + gap)"),
                ParamFieldSpec.Num("gap", "Khe hở lắp ghép mỗi đầu", parameters.GapMillimeters),
                ParamFieldSpec.Num("span", "Nhịp tối đa (giằng giữa), 0 = không", parameters.MaxSpanMillimeters));
            if (dialog == null) return;

            parameters.ProfileKey = dialog.GetString("profile", parameters.ProfileKey);
            parameters.JointStyle = dialog.GetString("joint").StartsWith("Miter") ? FrameJointStyle.Miter45 : FrameJointStyle.ButtTrim;
            parameters.GapMillimeters = dialog.GetDouble("gap", parameters.GapMillimeters);
            parameters.MaxSpanMillimeters = dialog.GetDouble("span", parameters.MaxSpanMillimeters);

            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                var tree = PartTreeService.ScanDrawing(document.Database, transaction);
                var frameNodes = tree.All
                    .Where(node => node.Meta.AssemblyId == pickedMeta.AssemblyId && !string.IsNullOrEmpty(node.Meta.RebuildJson))
                    .ToList();
                var reusePartIds = new Dictionary<int, string>();
                foreach (var node in frameNodes)
                    if (node.Meta.RebuildIndex >= 0) reusePartIds[node.Meta.RebuildIndex] = node.Meta.PartId;

                var placement = pickedMeta.PlacementMatrix.Length == 16 ? new Matrix3d(pickedMeta.PlacementMatrix) : Matrix3d.Identity;

                foreach (var node in frameNodes)
                    if (transaction.GetObject(node.Ref, OpenMode.ForWrite) is Entity oldEntity) oldEntity.Erase();

                var plan = FrameCutPlanCalculator.CalculatePlan(parameters.Length, parameters.Width, parameters.Height,
                    parameters.ProfileKey, parameters.JointStyle, parameters.GapMillimeters, parameters.IncludeFeet,
                    parameters.IncludeTopPlate, 0, 0, 0, parameters.MaxSpanMillimeters, parameters.BottomBeamHeightMillimeters,
                    parameters.SteelMaterial, parameters.AluminumMaterial, parameters.IntermediateTierCount, parameters.MaxPostSpanMillimeters);

                using var tracker = new AppendTracker(document.Database);
                MachineFrameEngine.GenerateParametricCutFrame(document.Database, transaction, plan, Point3d.Origin,
                    JsonSerializer.Serialize(parameters), pickedMeta.AssemblyId, reusePartIds);
                tracker.Stop();
                PreviewPlacement.ApplyPlacement(document.Database, transaction, tracker.Ids, placement);
                transaction.Commit();

                foreach (var warning in plan.Warnings)
                {
                    editor.WriteMessage($"\n  ! {warning}");
                    AutoCAD.Shared.UI.WarningCenter.Add("PART_REPLACE", warning.ToString() ?? string.Empty);
                }
                editor.WriteMessage($"\n[PART_REPLACE] Đã dựng lại khung {plan.Profile.SpecCode} ({parameters.JointStyle}): {frameNodes.Count} cấu kiện cũ → {tracker.Ids.Count} cấu kiện mới, " +
                                    $"tổng dài {plan.TotalCutLengthM:0.00} m. Chi tiết con gắn trên khung được đánh dấu cần cập nhật.");
            }
            DrawingEventHub.NotifyManualChange("PART_REPLACE");
        }

        // ------------------------------------------------------------------ BU LÔNG
        private static void ReplaceFasteners(Document document, MechanicalPartMeta pickedMeta)
        {
            var editor = document.Editor;
            var threadSizes = MechanicalStandardsCatalog.MetricThreads.Select(thread => thread.Code).ToArray();
            var dialog = ComponentParamsDialog.Prompt(
                "PART_REPLACE_BOLT",
                "Thay Quy Cách Bu Lông (PART_REPLACE)",
                $"Đang chọn: {pickedMeta.Spec}. Chiều dài được tính lại theo chiều dày kẹp.",
                ParamFieldSpec.Combo("scope", "Phạm vi", new[] { "Mọi cụm cùng quy cách trong bản vẽ", "Chỉ cụm đã chọn" }, "Mọi cụm cùng quy cách trong bản vẽ"),
                ParamFieldSpec.Combo("size", "Cỡ ren mới", new[] { KeepValue }.Concat(threadSizes).ToArray(), KeepValue),
                ParamFieldSpec.Combo("head", "Kiểu bu lông", new[] { KeepValue, "Lục giác ngoài DIN 933", "Lục giác chìm DIN 912" }, KeepValue),
                ParamFieldSpec.Combo("grade", "Cấp bền / vật liệu", new[] { KeepValue, "8.8", "10.9", "12.9", "A2-70", "A4-80" }, KeepValue));
            if (dialog == null) return;

            string sizeChoice = dialog.GetString("size", KeepValue);
            string headChoice = dialog.GetString("head", KeepValue);
            string gradeChoice = dialog.GetString("grade", KeepValue);
            bool allSameSpec = dialog.GetString("scope").StartsWith("Mọi");

            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                var tree = PartTreeService.ScanDrawing(document.Database, transaction);

                // Nếu chọn đai ốc/vòng đệm → lấy bu lông cha
                var pickedBolt = tree.All.FirstOrDefault(node => node.Meta.PartId == pickedMeta.PartId);
                if (pickedBolt != null && !IsBolt(pickedBolt.Meta) && tree.TryGet(pickedBolt.Meta.ParentId, out var boltParent))
                    pickedBolt = boltParent;
                if (pickedBolt == null || !IsBolt(pickedBolt.Meta))
                {
                    editor.WriteMessage("\n[PART_REPLACE] Không tìm thấy bu lông của cụm đã chọn.");
                    return;
                }

                var targetBolts = allSameSpec
                    ? tree.All.Where(node => IsBolt(node.Meta) && node.Meta.Spec == pickedBolt.Meta.Spec).ToList()
                    : new List<PartTree<ObjectId>.Node> { pickedBolt };

                int replacedCount = 0;
                var warnings = new List<string>();
                var newSpecs = new Dictionary<string, int>();
                foreach (var boltNode in targetBolts)
                {
                    var bolt = boltNode.Meta;
                    var children = tree.GetDirectChildren(bolt.PartId).Where(node => node.Meta.Category == "Fastener").ToList();
                    var nut = children.FirstOrDefault(node => node.Meta.Spec.Contains("Đai ốc", StringComparison.OrdinalIgnoreCase));
                    var washerUnderHead = children.FirstOrDefault(node => node.Meta.Spec.Contains("Vòng đệm", StringComparison.OrdinalIgnoreCase) && node.Meta.StationMm >= -1e-6);
                    var washerUnderNut = children.FirstOrDefault(node => node.Meta.Spec.Contains("Vòng đệm", StringComparison.OrdinalIgnoreCase) && node.Meta.StationMm < -1e-6);
                    tree.TryGet(bolt.ParentId, out var holeNode);
                    var holeMeta = holeNode != null && holeNode.Meta.Category == "Hole" ? holeNode.Meta : null;

                    var currentThread = MechanicalStandardsCatalog.FindThread((int)Math.Round(bolt.DiameterMm));
                    var newThread = sizeChoice == KeepValue ? currentThread : MechanicalStandardsCatalog.ParseThread(sizeChoice);
                    if (newThread == null) { warnings.Add($"Bu lông {bolt.Spec}: không xác định được cỡ ren."); continue; }

                    bool tapped = nut == null;
                    double grip = holeMeta != null && holeMeta.LengthMm > 0
                        ? holeMeta.LengthMm
                        : nut != null
                            ? -(nut.Meta.StationMm + nut.Meta.LengthMm) - (washerUnderNut?.Meta.LengthMm ?? 0)
                            : Math.Max(0, bolt.LengthMm - newThread.Size - (washerUnderHead?.Meta.LengthMm ?? 0));

                    var headKind = headChoice == KeepValue
                        ? (bolt.Spec.Contains("chìm", StringComparison.OrdinalIgnoreCase) ? BoltHeadKind.Socket : BoltHeadKind.Hex)
                        : headChoice.Contains("912") ? BoltHeadKind.Socket : BoltHeadKind.Hex;
                    string grade = gradeChoice == KeepValue ? ExtractGrade(bolt.Spec) : gradeChoice;

                    var stack = FastenerStackPlanner.Plan(newThread, grip, new FastenerOptions
                    {
                        Head = headKind,
                        Tapped = tapped,
                        Grade = grade,
                        WasherUnderHead = washerUnderHead != null,
                        WasherUnderNut = washerUnderNut != null
                    });

                    if (holeMeta != null && newThread.Size != currentThread?.Size)
                    {
                        bool holeIsTapped = holeMeta.Spec.Contains("taro", StringComparison.OrdinalIgnoreCase);
                        double neededDiameter = holeIsTapped ? newThread.TapDrill : MechanicalStandardsCatalog.ClearanceHole(newThread, HoleFit.Fine);
                        if (Math.Abs(holeMeta.DiameterMm - neededDiameter) > 0.3)
                            warnings.Add($"Lỗ Ø{holeMeta.DiameterMm:0.##} không khớp {newThread.Code} (cần Ø{neededDiameter:0.##}) — khoan lại bằng HOLE_GEN.");
                    }

                    var seat = new Point3d(bolt.AxisOriginX, bolt.AxisOriginY, bolt.AxisOriginZ);
                    var axis = new Vector3d(bolt.AxisDirX, bolt.AxisDirY, bolt.AxisDirZ);
                    foreach (var oldNode in children.Append(boltNode))
                        if (!oldNode.Ref.IsErased && transaction.GetObject(oldNode.Ref, OpenMode.ForWrite) is Entity oldEntity) oldEntity.Erase();

                    HoleBoltEngine.InsertStack(document.Database, transaction, stack, seat, axis, holeMeta);
                    warnings.AddRange(stack.Warnings);
                    foreach (var component in stack.Components)
                        newSpecs[component.Spec] = newSpecs.TryGetValue(component.Spec, out int count) ? count + 1 : 1;
                    replacedCount++;
                }
                transaction.Commit();

                editor.WriteMessage($"\n[PART_REPLACE] Đã thay {replacedCount} cụm bu lông:");
                foreach (var pair in newSpecs.OrderBy(pair => pair.Key)) editor.WriteMessage($"\n   {pair.Value,3} × {pair.Key}");
                foreach (var warning in warnings.Distinct())
                {
                    editor.WriteMessage($"\n   ! {warning}");
                    AutoCAD.Shared.UI.WarningCenter.Add("PART_REPLACE", warning.ToString() ?? string.Empty);
                }
            }
            DrawingEventHub.NotifyManualChange("PART_REPLACE");
        }

        private static bool IsBolt(MechanicalPartMeta meta) =>
            meta.Category == "Fastener" && meta.Spec.StartsWith("Bu lông", StringComparison.OrdinalIgnoreCase);

        private static string ExtractGrade(string spec)
        {
            foreach (var grade in new[] { "12.9", "10.9", "8.8", "A4-80", "A2-70" })
                if (spec.Contains(grade, StringComparison.OrdinalIgnoreCase)) return grade;
            return "8.8";
        }
    }
}
