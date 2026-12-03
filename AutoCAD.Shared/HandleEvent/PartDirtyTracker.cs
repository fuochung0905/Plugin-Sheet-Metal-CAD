using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using System.Runtime.CompilerServices;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Common;

namespace AutoCAD.Shared.Events
{
    /// <summary>
    /// Theo dõi thay đổi cấu kiện cha sau mỗi lệnh. CHỈ ĐỌC: trạng thái "cần cập nhật" được suy ra từ dấu vị trí
    /// (PartTreeService.ScanDrawing) nên không ghi gì vào bản vẽ → UNDO một lần là đủ, UNDO việc dời cha tự xoá viền đỏ.
    /// </summary>
    public static class PartDirtyTracker
    {
        public static bool Suspended { get; set; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Database, StrongBox<int>> LastDirtyCount = new();

        /// <summary>Trả về số chi tiết MỚI chuyển sang "cần cập nhật" do lệnh vừa xong.</summary>
        public static int Process(Document? doc, FlushSummary summary)
        {
            if (Suspended || doc == null || doc.IsDisposed) return 0;
            if (summary.ModifiedHandles.Count == 0 && summary.ErasedHandles.Count == 0) return 0;

            var db = doc.Database;
            using var tr = db.TransactionManager.StartOpenCloseTransaction();
            bool touchesPart = false;
            int releasedModified = 0;
            foreach (var id in ToIds(db, summary.ModifiedHandles))
            {
                if (id.IsErased || !MechanicalMetadataService.TryReadPartMeta(tr, id, out var meta) || meta == null) continue;
                touchesPart = true;
                if (meta.Released) releasedModified++;
            }
            if (releasedModified > 0 && !string.Equals(summary.CommandName, "PART_RELEASE", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(summary.CommandName, "PART_NUMBER", StringComparison.OrdinalIgnoreCase))
                doc.Editor.WriteMessage($"\n[MasterCAD] ! {releasedModified} chi tiết thuộc cụm ĐÃ PHÁT HÀNH vừa bị sửa — UNDO nếu không chủ ý, hoặc mở khoá (PART_RELEASE) và lên revision.");
            if (!touchesPart)
                foreach (var id in ToIds(db, summary.ErasedHandles))
                    if (MechanicalMetadataService.TryReadPartMetaIncludingErased(tr, id, out var meta) && meta != null) { touchesPart = true; break; }

            var lastCount = LastDirtyCount.GetOrCreateValue(db);
            if (!touchesPart)
            {
                tr.Commit();
                return 0;
            }
            int dirtyCount = PartTreeService.GetDirtyParts(db, tr).Count;
            tr.Commit();
            int newlyDirty = Math.Max(0, dirtyCount - lastCount.Value);
            lastCount.Value = dirtyCount;
            return newlyDirty;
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
                catch (System.Exception swallowedException)
                {
                    AutoCAD.Shared.Utils.ErrorLog.Write("PartDirtyTracker", swallowedException);
                    // handle không còn hợp lệ
                }
            }
            return list;
        }
    }
}
