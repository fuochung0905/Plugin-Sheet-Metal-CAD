using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Cad.Contracts.Common;

namespace AutoCAD.Shared.Persistence
{
    public static class PartTreeService
    {
        public static PartTree<ObjectId> ScanDrawing(Database db, Transaction tr)
        {
            var parts = MechanicalMetadataService.ScanAllPartMeta(db, tr);
            return new PartTree<ObjectId>(parts.Select(p => (p.ObjectId, p.Meta)));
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
            MechanicalMetadataService.ScanAllPartMeta(db, tr).Where(p => p.Meta.IsDirty).ToList();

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
                }))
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
            MechanicalMetadataService.WritePartMeta(db, tr, childId, child);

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
