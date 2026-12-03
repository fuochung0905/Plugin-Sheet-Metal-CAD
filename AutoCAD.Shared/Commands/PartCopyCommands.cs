using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using Cad.Contracts.Common;

namespace AutoCAD.Shared
{
    /// <summary>
    /// PART_COPY — sao chép cả cụm cấu kiện (khung, cụm bu lông, tuyến ống…) và CẤP LẠI toàn bộ PartId/AssemblyId
    /// theo cùng một ánh xạ. COPY thường của AutoCAD chép nguyên metadata ⇒ trùng PartId, BOM/cây cấu kiện bị rối.
    /// </summary>
    public class PartCopyCommands
    {
        private static string _lastScope = "CaCum";

        [CommandMethod("PART_COPY", CommandFlags.UsePickSet)]
        public void PartCopy()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            ObjectId pickedId = ObjectId.Null;
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count == 1) pickedId = implied.Value[0].ObjectId;
            if (pickedId.IsNull)
            {
                var pick = editor.GetEntity("\nChọn một cấu kiện thuộc cụm cần sao chép: ");
                if (pick.Status != PromptStatus.OK) return;
                pickedId = pick.ObjectId;
            }

            var scopeOptions = new PromptKeywordOptions($"\nSao chép [CaCum/NhanhNay] <{_lastScope}>: ") { AllowNone = true };
            scopeOptions.Keywords.Add("CaCum");
            scopeOptions.Keywords.Add("NhanhNay");
            scopeOptions.Keywords.Default = _lastScope;
            var scopeAnswer = editor.GetKeywords(scopeOptions);
            if (scopeAnswer.Status == PromptStatus.Cancel) return;
            if (scopeAnswer.Status == PromptStatus.OK) _lastScope = scopeAnswer.StringResult;

            var sourceIds = new List<ObjectId>();
            var sourceMetas = new List<MechanicalPartMeta>();
            string copiedRootPartId;
            using (var readTransaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                if (!MechanicalMetadataService.TryReadPartMeta(readTransaction, pickedId, out var pickedMeta) || pickedMeta == null)
                {
                    editor.WriteMessage("\n[PART_COPY] Đối tượng không có metadata cơ khí — dùng lệnh COPY thường.");
                    return;
                }
                var tree = PartTreeService.ScanDrawing(database, readTransaction);
                var rootNode = tree.TryGet(pickedMeta.PartId, out var pickedNode) ? pickedNode : null;
                if (rootNode == null)
                {
                    editor.WriteMessage("\n[PART_COPY] Không tìm thấy cấu kiện trong cây — chạy PART_FIXIDS trước.");
                    return;
                }
                if (_lastScope == "CaCum")
                {
                    var ancestors = tree.GetAncestors(pickedMeta.PartId);
                    if (ancestors.Count > 0) rootNode = ancestors[ancestors.Count - 1];
                }
                copiedRootPartId = rootNode.Meta.PartId;

                var members = new List<PartTree<ObjectId>.Node> { rootNode };
                members.AddRange(tree.GetDescendants(rootNode.Meta.PartId));
                if (_lastScope == "CaCum" && !string.IsNullOrEmpty(rootNode.Meta.AssemblyId))
                    members.AddRange(tree.GetAssemblyMembers(rootNode.Meta.AssemblyId));
                foreach (var member in members.GroupBy(member => member.Ref).Select(group => group.First()))
                {
                    if (member.Ref.IsErased) continue;
                    sourceIds.Add(member.Ref);
                    sourceMetas.Add(member.Meta);
                }
                readTransaction.Commit();
            }

            editor.WriteMessage($"\n[PART_COPY] Cụm gồm {sourceIds.Count} cấu kiện.");
            var basePoint = editor.GetPointWcs("\nĐiểm gốc: ");
            if (basePoint.Status != PromptStatus.OK) return;

            int copyCount = 0;
            bool previousSuspended = PartDirtyTracker.Suspended;
            PartDirtyTracker.Suspended = true;
            try
            {
                while (true)
                {
                    var destinationOptions = new PromptPointOptions(copyCount == 0 ? "\nĐiểm đặt bản sao: " : "\nĐiểm đặt bản sao tiếp theo <Enter = kết thúc>: ")
                    {
                        UseBasePoint = true,
                        BasePoint = basePoint.UcsValue,
                        AllowNone = copyCount > 0
                    };
                    var destination = editor.GetPointWcs(destinationOptions);
                    if (destination.Status != PromptStatus.OK) break;

                    var displacement = destination.Value - basePoint.Value;
                    var copies = PartHierarchy.RemapForCopy(sourceMetas, copiedRootPartId);

                    using (document.LockDocument())
                    using (var transaction = database.TransactionManager.StartTransaction())
                    {
                        var modelSpaceId = SymbolUtilityServices.GetBlockModelSpaceId(database);
                        var mapping = new IdMapping();
                        database.DeepCloneObjects(new ObjectIdCollection(sourceIds.ToArray()), modelSpaceId, mapping, false);
                        var transform = Matrix3d.Displacement(displacement);

                        for (int index = 0; index < sourceIds.Count; index++)
                        {
                            if (!mapping.Contains(sourceIds[index])) continue;
                            var idPair = mapping[sourceIds[index]];
                            if (!idPair.IsCloned) continue;
                            var clonedEntity = (Entity)transaction.GetObject(idPair.Value, OpenMode.ForWrite);
                            clonedEntity.TransformBy(transform);

                            var copyMeta = copies[index];
                            copyMeta.AxisOriginX += displacement.X;
                            copyMeta.AxisOriginY += displacement.Y;
                            copyMeta.AxisOriginZ += displacement.Z;
                            if (copyMeta.PlacementMatrix.Length == 16)
                            {
                                var placement = (double[])copyMeta.PlacementMatrix.Clone();
                                placement[3] += displacement.X;
                                placement[7] += displacement.Y;
                                placement[11] += displacement.Z;
                                copyMeta.PlacementMatrix = placement;
                            }
                            MechanicalMetadataService.WritePartMeta(database, transaction, idPair.Value, copyMeta);
                        }
                        transaction.Commit();
                    }
                    copyCount++;
                }
            }
            finally
            {
                PartDirtyTracker.Suspended = previousSuspended;
            }

            if (copyCount > 0)
            {
                editor.WriteMessage($"\n[PART_COPY] Đã tạo {copyCount} bản sao × {sourceIds.Count} cấu kiện, mỗi bản sao là một cụm mới (PartId/AssemblyId riêng).");
                DrawingEventHub.NotifyManualChange("PART_COPY");
            }
        }
    }
}
