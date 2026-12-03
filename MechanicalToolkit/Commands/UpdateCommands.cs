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
using Cad.Geometry.Mechanical;
using MechanicalToolkit.Core;

namespace MechanicalToolkit
{
    /// <summary>
    /// PART_UPDATE: cập nhật chi tiết con đang IsDirty theo cấu kiện cha.
    /// 1) Cha chỉ bị dời (hoặc xoay, với block/đường tròn lỗ) → cả nhánh con đi theo đúng phép biến đổi.
    /// 2) Bu lông trên lỗ đổi cỡ/chiều dày kẹp → đề xuất bu lông mới, hỏi xác nhận.
    /// 3) Ổ bi trên trục đổi đường kính → gợi ý mã ổ.
    /// Còn lại → liệt kê để kiểm tra thủ công.
    /// </summary>
    public class UpdateCommands
    {
        [CommandMethod("PART_UPDATE", CommandFlags.UsePickSet)]
        public void PartUpdate()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            HashSet<ObjectId>? selectedIds = null;
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0)
            {
                selectedIds = new HashSet<ObjectId>(implied.Value.GetObjectIds());
            }
            else
            {
                var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn chi tiết cần cập nhật <Enter = mọi chi tiết đang viền đỏ>: " });
                if (selection.Status == PromptStatus.OK) selectedIds = new HashSet<ObjectId>(selection.Value.GetObjectIds());
                else if (selection.Status == PromptStatus.Cancel) return;
            }

            int movedCount = 0, rebuiltBoltCount = 0;
            var manualList = new List<string>();
            var suggestions = new List<string>();
            bool acceptAllBolts = false;

            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                PartDirtyTracker.Suspended = true;
                try
                {
                    var tree = PartTreeService.ScanDrawing(document.Database, transaction);
                    var dirtyNodes = tree.All.Where(node => node.Meta.NeedsUpdate && !node.Ref.IsErased && (selectedIds == null || selectedIds.Contains(node.Ref))).ToList();
                    int lockedCount = dirtyNodes.RemoveAll(node => node.Meta.Released);
                    if (lockedCount > 0)
                        editor.WriteMessage($"\n[PART_UPDATE] Bỏ qua {lockedCount} chi tiết thuộc cụm đã phát hành (PART_RELEASE để mở khoá).");
                    if (dirtyNodes.Count == 0)
                    {
                        editor.WriteMessage("\n[PART_UPDATE] Không có chi tiết nào cần cập nhật.");
                        transaction.Commit();
                        return;
                    }
                    var dirtyPartIds = new HashSet<string>(dirtyNodes.Select(node => node.Meta.PartId));
                    var handledPartIds = new HashSet<string>();
                    var parentsToResync = new Dictionary<string, PartTree<ObjectId>.Node>();

                    // Gốc của mỗi vùng dirty: cha không dirty (hoặc không nằm trong tập xử lý)
                    var regionRoots = dirtyNodes.Where(node => !dirtyPartIds.Contains(node.Meta.ParentId)).ToList();

                    foreach (var root in regionRoots)
                    {
                        if (!tree.TryGet(root.Meta.ParentId, out var parentNode) || parentNode.Ref.IsErased)
                        {
                            manualList.Add($"{Label(root.Meta)}: cấu kiện cha không còn — gắn lại bằng PART_SETPARENT hoặc xóa.");
                            continue;
                        }

                        var subtree = new List<PartTree<ObjectId>.Node> { root };
                        subtree.AddRange(tree.GetDescendants(root.Meta.PartId));

                        // 1) Dời/xoay theo cha
                        var delta = ComputeParentDelta(transaction, parentNode, root.Meta, out string deltaNote);
                        if (delta.HasValue && !delta.Value.IsEqualTo(Matrix3d.Identity))
                        {
                            foreach (var node in subtree)
                                TransformPart(document.Database, transaction, node, delta.Value);
                            movedCount += subtree.Count;
                            foreach (var node in subtree) handledPartIds.Add(node.Meta.PartId);
                        }
                        else if (!string.IsNullOrEmpty(deltaNote))
                        {
                            // Cha đổi kích thước: thử quy tắc theo loại chi tiết bên dưới
                        }
                        parentsToResync[parentNode.Meta.PartId] = parentNode;

                        // 2) & 3) Quy tắc theo loại chi tiết trong vùng
                        foreach (var node in subtree.ToList())
                        {
                            if (node.Ref.IsErased) continue;
                            tree.TryGet(node.Meta.ParentId, out var nodeParent);
                            if (nodeParent == null) continue;

                            if (IsBolt(node.Meta) && nodeParent.Meta.Category == "Hole")
                            {
                                var outcome = TryReplanBolt(document, transaction, tree, node, nodeParent.Meta, ref acceptAllBolts);
                                if (outcome == BoltOutcome.Rebuilt) { rebuiltBoltCount++; handledPartIds.Add(node.Meta.PartId); }
                                else if (outcome == BoltOutcome.UpToDate) handledPartIds.Add(node.Meta.PartId);
                            }
                            else if (node.Meta.Category == "Bearing" && nodeParent.Meta.Category == "Shaft" && nodeParent.Meta.DiameterMm > 0
                                     && Math.Abs(nodeParent.Meta.DiameterMm - node.Meta.DiameterMm) > 0.01)
                            {
                                var bearing = MechanicalStandardsCatalog.FindBearingForShaft(nodeParent.Meta.DiameterMm);
                                suggestions.Add($"{Label(node.Meta)}: trục nay Ø{nodeParent.Meta.DiameterMm:0.##}" +
                                                (bearing != null ? $" → đề xuất ổ {bearing.Code} ({bearing.D:0}x{bearing.OuterD:0}x{bearing.Width:0}), thay bằng BEARING_GEN." : " — chưa có ổ chuẩn phù hợp."));
                            }
                        }

                        foreach (var node in subtree.Where(node => !handledPartIds.Contains(node.Meta.PartId) && node.Meta.NeedsUpdate))
                            manualList.Add($"{Label(node.Meta)}: {(string.IsNullOrEmpty(deltaNote) ? node.Meta.UpdateReason : deltaNote)}");
                    }

                    // Xóa cờ dirty cho chi tiết đã xử lý; làm mới dấu vị trí của cha
                    foreach (var node in dirtyNodes.Where(node => handledPartIds.Contains(node.Meta.PartId) && !node.Ref.IsErased))
                    {
                        MechanicalMetadataService.UpdatePartMeta(document.Database, transaction, node.Ref, meta =>
                        {
                            meta.IsDirty = false;
                            meta.DirtyReason = string.Empty;
                        }, resyncParent: true);
                    }
                    foreach (var parentNode in parentsToResync.Values)
                        if (!parentNode.Ref.IsErased) MechanicalMetadataService.WritePartMeta(document.Database, transaction, parentNode.Ref, parentNode.Meta);

                    transaction.Commit();
                }
                finally
                {
                    PartDirtyTracker.Suspended = false;
                }
            }

            editor.WriteMessage($"\n[PART_UPDATE] Dời theo cha: {movedCount} chi tiết | bu lông tính lại: {rebuiltBoltCount}.");
            foreach (var suggestion in suggestions) editor.WriteMessage($"\n   → {suggestion}");
            if (manualList.Count > 0)
            {
                editor.WriteMessage($"\n   Cần kiểm tra thủ công ({manualList.Count}):");
                foreach (var item in manualList.Take(40))
                {
                    editor.WriteMessage($"\n   ! {item}");
                    AutoCAD.Shared.UI.WarningCenter.Add("PART_UPDATE", item.ToString() ?? string.Empty);
                }
            }
            DirtyHighlighter.Refresh(document);
            DrawingEventHub.NotifyManualChange("PART_UPDATE");
        }

        /// <summary>Phép biến đổi cha đã trải qua kể từ lần ghi dấu vị trí. null = cha đổi kích thước (không phải dời thuần).</summary>
        private static Matrix3d? ComputeParentDelta(Transaction transaction, PartTree<ObjectId>.Node parentNode, MechanicalPartMeta childMeta, out string note)
        {
            note = string.Empty;
            var parentMeta = parentNode.Meta;
            // Ưu tiên dấu vị trí cha mà CHÍNH chi tiết con đã ghi lúc đồng bộ; dữ liệu cũ dùng dấu lưu trên cha
            bool childHasSync = childMeta.ParentFrameAtSync.Length == 16;
            double[] frameAtSync = childHasSync ? childMeta.ParentFrameAtSync : parentMeta.GeometryFrame;
            double[] sizeAtSync = childHasSync ? childMeta.ParentSizeAtSync : parentMeta.GeometrySize;
            if (frameAtSync.Length != 16)
            {
                note = "cấu kiện cha là dữ liệu cũ (chưa có dấu vị trí)";
                return null;
            }
            if (transaction.GetObject(parentNode.Ref, OpenMode.ForRead) is not Entity parentEntity) return null;

            var (currentFrame, currentSize) = MechanicalMetadataService.ComputeGeometryFrame(parentEntity);
            var storedFrame = new Matrix3d(frameAtSync);
            bool hasFullFrame = parentEntity is BlockReference || parentEntity is Circle;
            bool sameSize = sizeAtSync.Length == 3
                            && Math.Abs(currentSize.X - sizeAtSync[0]) < 0.01
                            && Math.Abs(currentSize.Y - sizeAtSync[1]) < 0.01
                            && Math.Abs(currentSize.Z - sizeAtSync[2]) < 0.01;

            if (!hasFullFrame && !sameSize)
            {
                note = "cấu kiện cha đã đổi kích thước hoặc bị xoay — kiểm tra vị trí/kích thước chi tiết con";
                return null;
            }
            return currentFrame * storedFrame.Inverse();
        }

        private static void TransformPart(Database database, Transaction transaction, PartTree<ObjectId>.Node node, Matrix3d delta)
        {
            if (node.Ref.IsErased || transaction.GetObject(node.Ref, OpenMode.ForWrite) is not Entity entity) return;
            entity.TransformBy(delta);
            var meta = node.Meta;
            var origin = new Point3d(meta.AxisOriginX, meta.AxisOriginY, meta.AxisOriginZ).TransformBy(delta);
            var direction = new Vector3d(meta.AxisDirX, meta.AxisDirY, meta.AxisDirZ).TransformBy(delta);
            meta.AxisOriginX = origin.X; meta.AxisOriginY = origin.Y; meta.AxisOriginZ = origin.Z;
            if (direction.Length > 1e-9)
            {
                direction = direction.GetNormal();
                meta.AxisDirX = direction.X; meta.AxisDirY = direction.Y; meta.AxisDirZ = direction.Z;
            }
            MechanicalMetadataService.WritePartMeta(database, transaction, node.Ref, meta);
        }

        private enum BoltOutcome { UpToDate, Rebuilt, Skipped }

        /// <summary>So bu lông với lỗ (cỡ ren, chiều dày kẹp); khác thì hỏi xác nhận và dựng lại cụm.</summary>
        private static BoltOutcome TryReplanBolt(Document document, Transaction transaction, PartTree<ObjectId> tree,
            PartTree<ObjectId>.Node boltNode, MechanicalPartMeta holeMeta, ref bool acceptAll)
        {
            var editor = document.Editor;
            var bolt = boltNode.Meta;
            var thread = MechanicalStandardsCatalog.FindThread((int)Math.Round(holeMeta.SectionSizeMm))
                         ?? MechanicalStandardsCatalog.MatchThreadFromHole(holeMeta.DiameterMm, out _);
            if (thread == null) return BoltOutcome.Skipped;

            var children = tree.GetDirectChildren(bolt.PartId).Where(node => node.Meta.Category == "Fastener").ToList();
            bool hasNut = children.Any(node => node.Meta.Spec.Contains("Đai ốc", StringComparison.OrdinalIgnoreCase));
            bool washerUnderHead = children.Any(node => node.Meta.Spec.Contains("Vòng đệm", StringComparison.OrdinalIgnoreCase) && node.Meta.StationMm >= -1e-6);
            bool washerUnderNut = children.Any(node => node.Meta.Spec.Contains("Vòng đệm", StringComparison.OrdinalIgnoreCase) && node.Meta.StationMm < -1e-6);
            string grade = new[] { "12.9", "10.9", "8.8", "A4-80", "A2-70" }.FirstOrDefault(code => bolt.Spec.Contains(code)) ?? "8.8";

            var stack = FastenerStackPlanner.Plan(thread, holeMeta.LengthMm, new FastenerOptions
            {
                Head = bolt.Spec.Contains("chìm", StringComparison.OrdinalIgnoreCase) ? BoltHeadKind.Socket : BoltHeadKind.Hex,
                Tapped = !hasNut,
                Grade = grade,
                WasherUnderHead = washerUnderHead,
                WasherUnderNut = washerUnderNut
            });

            bool sameSize = Math.Abs(bolt.DiameterMm - thread.Size) < 0.01;
            bool sameLength = Math.Abs(bolt.LengthMm - stack.Length.StandardLengthMm) < 0.01;
            if (sameSize && sameLength) return BoltOutcome.UpToDate;

            string proposal = $"{bolt.Spec} → {stack.Components.First(component => component.Kind == FastenerKind.Bolt).Spec} (kẹp {holeMeta.LengthMm:0.#} mm)";
            if (!acceptAll)
            {
                var options = new PromptKeywordOptions($"\n[PART_UPDATE] {proposal}. Thay? [Co/Khong/TatCa] <Co>: ") { AllowNone = true };
                options.Keywords.Add("Co");
                options.Keywords.Add("Khong");
                options.Keywords.Add("TatCa");
                options.Keywords.Default = "Co";
                var answer = editor.GetKeywords(options);
                string choice = answer.Status == PromptStatus.OK ? answer.StringResult : answer.Status == PromptStatus.None ? "Co" : "Khong";
                if (choice == "Khong") return BoltOutcome.Skipped;
                if (choice == "TatCa") acceptAll = true;
            }

            var seat = new Point3d(holeMeta.AxisOriginX, holeMeta.AxisOriginY, holeMeta.AxisOriginZ);
            var axis = new Vector3d(holeMeta.AxisDirX, holeMeta.AxisDirY, holeMeta.AxisDirZ);
            if (axis.Length < 1e-9) return BoltOutcome.Skipped;
            seat -= axis.GetNormal() * holeMeta.StationMm;

            foreach (var oldNode in children.Append(boltNode))
                if (!oldNode.Ref.IsErased && transaction.GetObject(oldNode.Ref, OpenMode.ForWrite) is Entity oldEntity) oldEntity.Erase();
            HoleBoltEngine.InsertStack(document.Database, transaction, stack, seat, axis, holeMeta);
            return BoltOutcome.Rebuilt;
        }

        private static bool IsBolt(MechanicalPartMeta meta) =>
            meta.Category == "Fastener" && meta.Spec.StartsWith("Bu lông", StringComparison.OrdinalIgnoreCase);

        private static string Label(MechanicalPartMeta meta)
        {
            string text = $"{meta.Category} {meta.Spec}".Trim();
            return string.IsNullOrEmpty(text) ? "(không tên)" : text;
        }
    }
}
