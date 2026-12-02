using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Common;

namespace AutoCAD.Shared.Events
{
    public static class PartDirtyTracker
    {
        public static bool Suspended { get; set; }

        public static int Process(Document? doc, FlushSummary summary)
        {
            if (Suspended || doc == null || doc.IsDisposed) return 0;
            if (summary.ModifiedHandles.Count == 0 && summary.ErasedHandles.Count == 0) return 0;

            var db = doc.Database;
            using var docLock = doc.LockDocument();
            using var tr = db.TransactionManager.StartTransaction();

            var modifiedIds = ToIds(db, summary.ModifiedHandles);
            var erasedIds = ToIds(db, summary.ErasedHandles);
            var touched = new HashSet<ObjectId>(modifiedIds);
            touched.UnionWith(ToIds(db, summary.AppendedHandles));

            var changedParents = new List<MechanicalPartMeta>();
            foreach (var id in modifiedIds)
            {
                if (id.IsErased) continue;
                if (MechanicalMetadataService.TryReadPartMeta(tr, id, out var meta) && meta != null)
                    changedParents.Add(meta);
            }

            var erasedParents = new List<MechanicalPartMeta>();
            foreach (var id in erasedIds)
            {
                if (MechanicalMetadataService.TryReadPartMetaIncludingErased(tr, id, out var meta) && meta != null)
                    erasedParents.Add(meta);
            }

            if (changedParents.Count == 0 && erasedParents.Count == 0)
            {
                tr.Commit();
                return 0;
            }

            // Chỉ quét bản vẽ khi thật sự có cấu kiện cha liên quan
            var tree = PartTreeService.ScanDrawing(db, tr);
            int marked = 0;
            string cmd = string.IsNullOrEmpty(summary.CommandName) ? "?" : summary.CommandName;

            foreach (var p in changedParents)
            {
                if (tree.GetDirectChildren(p.PartId).Count == 0) continue;
                marked += PartTreeService.MarkDescendantsDirty(db, tr, p.PartId,
                    $"{cmd}: cha '{Label(p)}' đã thay đổi", tree: tree, skip: touched);
            }

            foreach (var p in erasedParents)
            {
                // Entity bị xóa rồi tạo lại với cùng PartId (vd EDIT_PART_PARAMS dựng lại hình) = cha đã thay đổi
                if (tree.TryGet(p.PartId, out _))
                {
                    marked += PartTreeService.MarkDescendantsDirty(db, tr, p.PartId,
                        $"{cmd}: cha '{Label(p)}' đã được dựng lại", tree: tree, skip: touched);
                    continue;
                }

                // Cha đã xóa hẳn nên không còn trong cây: duyệt từ các con trỏ ParentId tới nó
                foreach (var orphan in tree.Orphans.Where(o => o.Meta.ParentId == p.PartId))
                {
                    marked += PartTreeService.MarkDescendantsDirty(db, tr, orphan.Meta.PartId,
                        $"{cmd}: cha '{Label(p)}' đã bị xóa", includeSelf: true, tree: tree, skip: touched);
                }
            }

            tr.Commit();
            return marked;
        }

        private static string Label(MechanicalPartMeta m) =>
            string.IsNullOrWhiteSpace(m.Spec) ? m.Category : $"{m.Category} {m.Spec}";

        private static List<ObjectId> ToIds(Database db, IEnumerable<long> handles)
        {
            var list = new List<ObjectId>();
            foreach (long h in handles)
            {
                try
                {
                    if (db.TryGetObjectId(new Handle(h), out var id) && !id.IsNull)
                        list.Add(id);
                }
                catch
                {
                    // handle không còn hợp lệ
                }
            }
            return list;
        }
    }
}
