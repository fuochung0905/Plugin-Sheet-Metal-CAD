using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Cad.Contracts.Common;

namespace AutoCAD.Shared.Persistence
{
    public static class PartTreeService
    {
        /// <summary>Dựng cây cấu kiện và SUY RA trạng thái cần cập nhật (Meta.DerivedDirty) từ dấu vị trí — không ghi gì vào bản vẽ.</summary>
        public static PartTree<ObjectId> ScanDrawing(Database db, Transaction tr)
        {
            var parts = MechanicalMetadataService.ScanAllPartMeta(db, tr);
            var tree = new PartTree<ObjectId>(parts.Select(p => (p.ObjectId, p.Meta)));
            ApplyDerivedDirtyState(tr, tree);
            return tree;
        }

        private static void ApplyDerivedDirtyState(Transaction tr, PartTree<ObjectId> tree)
        {
            var liveFrames = new Dictionary<ObjectId, (double[] Frame, double[] Size)?>();
            (double[] Frame, double[] Size)? LiveFrame(ObjectId entityId)
            {
                if (liveFrames.TryGetValue(entityId, out var cached)) return cached;
                (double[] Frame, double[] Size)? computed = null;
                if (!entityId.IsErased && tr.GetObject(entityId, OpenMode.ForRead) is Entity entity)
                {
                    var (frame, size) = MechanicalMetadataService.ComputeGeometryFrame(entity);
                    computed = (frame.ToArray(), new[] { size.X, size.Y, size.Z });
                }
                liveFrames[entityId] = computed;
                return computed;
            }

            foreach (var node in tree.All)
            {
                var meta = node.Meta;
                meta.DerivedDirty = false;
                meta.DerivedDirtyReason = string.Empty;
                if (string.IsNullOrEmpty(meta.ParentId) || meta.ParentId == meta.PartId) continue;
                if (!tree.TryGet(meta.ParentId, out var parentNode) || parentNode.Ref.IsErased)
                {
                    meta.DerivedDirty = true;
                    meta.DerivedDirtyReason = "cấu kiện cha không còn trong bản vẽ";
                    continue;
                }
                if (!PartSyncEvaluator.IsMatrix(meta.ParentFrameAtSync) || !PartSyncEvaluator.IsMatrix(meta.OwnFrameAtSync)) continue; // dữ liệu cũ
                var parentLive = LiveFrame(parentNode.Ref);
                var childLive = LiveFrame(node.Ref);
                if (parentLive == null || childLive == null) continue;
                string? reason = PartSyncEvaluator.Evaluate(parentLive.Value.Frame, parentLive.Value.Size,
                    meta.ParentFrameAtSync, meta.ParentSizeAtSync, childLive.Value.Frame, meta.OwnFrameAtSync);
                if (reason == null) continue;
                meta.DerivedDirty = true;
                string parentLabel = string.IsNullOrWhiteSpace(parentNode.Meta.Spec) ? parentNode.Meta.Category : parentNode.Meta.Spec;
                meta.DerivedDirtyReason = $"{reason} ('{parentLabel}')";
            }
        }

        public static List<TrackedMechanicalPart> GetDirectChildren(Database db, Transaction tr, string partId, PartTree<ObjectId>? tree = null)
        {
            tree ??= ScanDrawing(db, tr);
            return tree.GetDirectChildren(partId).Select(ToTracked).ToList();
        }

        public static List<TrackedMechanicalPart> GetDescendants(Database db, Transaction tr, string partId, PartTree<ObjectId>? tree = null)
        {
            tree ??= ScanDrawing(db, tr);
            return tree.GetDescendants(partId).Select(ToTracked).ToList();
        }

        public static List<TrackedMechanicalPart> GetDirtyParts(Database db, Transaction tr) =>
            ScanDrawing(db, tr).All.Where(node => node.Meta.NeedsUpdate && !node.Ref.IsErased).Select(ToTracked).ToList();

        public static int MarkDescendantsDirty(
            Database db,
            Transaction tr,
            string partId,
            string reason,
            bool includeSelf = false,
            PartTree<ObjectId>? tree = null,
            ISet<ObjectId>? skip = null)
        {
            if (string.IsNullOrEmpty(partId)) return 0;
            tree ??= ScanDrawing(db, tr);

            var targets = tree.GetDescendants(partId);
            if (includeSelf && tree.TryGet(partId, out var self)) targets.Insert(0, self);

            int count = 0;
            foreach (var node in targets)
            {
                if (skip != null && skip.Contains(node.Ref)) continue;
                if (node.Ref.IsNull || node.Ref.IsErased) continue;
                if (node.Meta.IsDirty && node.Meta.DirtyReason == reason) continue;

                node.Meta.IsDirty = true;
                node.Meta.DirtyReason = reason ?? string.Empty;
                MechanicalMetadataService.WritePartMeta(db, tr, node.Ref, node.Meta);
                count++;
            }
            return count;
        }

        public static int ClearDirty(Database db, Transaction tr, IEnumerable<ObjectId> ids)
        {
            int count = 0;
            foreach (var id in ids)
            {
                if (MechanicalMetadataService.UpdatePartMeta(db, tr, id, m =>
                {
                    m.IsDirty = false;
                    m.DirtyReason = string.Empty;
                }, resyncParent: true))
                {
                    count++;
                }
            }
            return count;
        }

        public static bool AssignParent(Database db, Transaction tr, ObjectId childId, ObjectId parentId, out string message)
        {
            message = string.Empty;
            if (!MechanicalMetadataService.TryReadPartMeta(tr, childId, out var child) || child == null)
            {
                message = "Đối tượng con chưa có metadata cơ khí.";
                return false;
            }

            MechanicalPartMeta? parent = null;
            if (!parentId.IsNull)
            {
                if (!MechanicalMetadataService.TryReadPartMeta(tr, parentId, out parent) || parent == null)
                {
                    message = "Đối tượng cha chưa có metadata cơ khí.";
                    return false;
                }
                if (parent.PartId == child.PartId)
                {
                    message = "Không thể gắn cấu kiện vào chính nó.";
                    return false;
                }
            }

            var tree = ScanDrawing(db, tr);
            if (parent != null && tree.GetDescendants(child.PartId).Any(n => n.Meta.PartId == parent.PartId))
            {
                message = "Cấu kiện cha đang là con cháu của cấu kiện này (vòng lặp).";
                return false;
            }

            string oldRoot = child.RootAssemblyId;
            PartHierarchy.Inherit(child, parent, parent == null ? child.AssemblyId : null);
            MechanicalMetadataService.WritePartMeta(db, tr, childId, child, resyncParent: true);

            foreach (var node in tree.GetDescendants(child.PartId))
            {
                if (node.Ref.IsErased) continue;
                if (node.Meta.RootAssemblyId == child.RootAssemblyId) continue;
                if (!string.IsNullOrEmpty(oldRoot) && node.Meta.RootAssemblyId != oldRoot) continue;
                node.Meta.RootAssemblyId = child.RootAssemblyId;
                MechanicalMetadataService.WritePartMeta(db, tr, node.Ref, node.Meta);
            }

            message = parent == null ? "Đã tách thành cấu kiện gốc." : $"Đã gắn vào '{parent.Spec}'.";
            return true;
        }

        private static TrackedMechanicalPart ToTracked(PartTree<ObjectId>.Node n) =>
            new() { ObjectId = n.Ref, Meta = n.Meta };
    }
}
