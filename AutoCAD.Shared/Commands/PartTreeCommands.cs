using System;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Common;

namespace AutoCAD.Shared
{
    public class PartTreeCommands
    {
        [CommandMethod("PART_TREE")]
        public void PrintPartTree()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            using var tr = doc.Database.TransactionManager.StartTransaction();
            var tree = PartTreeService.ScanDrawing(doc.Database, tr);
            var sb = new StringBuilder();
            sb.Append($"\n===== CÂY CẤU KIỆN: {tree.All.Count} cấu kiện có metadata =====");

            foreach (var rootGroup in tree.GetRoots().GroupBy(r => r.Meta.RootAssemblyId).OrderBy(g => g.Key))
            {
                sb.Append($"\n[Cụm gốc] {(string.IsNullOrEmpty(rootGroup.Key) ? "(chưa thuộc cụm)" : rootGroup.Key)}");
                foreach (var root in rootGroup.Take(200))
                    AppendNode(sb, tree, root, 1);
            }

            var dirty = tree.All.Where(n => n.Meta.NeedsUpdate).ToList();
            sb.Append($"\n----- IsDirty: {dirty.Count} -----");
            foreach (var n in dirty.Take(50))
                sb.Append($"\n  ! {Label(n.Meta)} [{n.Ref.Handle}] — {n.Meta.UpdateReason}");

            if (tree.Orphans.Count > 0)
            {
                sb.Append($"\n----- Mồ côi (cha không còn): {tree.Orphans.Count} -----");
                foreach (var n in tree.Orphans.Take(30))
                    sb.Append($"\n  ? {Label(n.Meta)} [{n.Ref.Handle}] → ParentId {Short(n.Meta.ParentId)}");
            }

            if (tree.DuplicatePartIds.Count > 0)
                sb.Append($"\n----- PartId trùng (thường do COPY): {tree.DuplicatePartIds.Count} — chạy PART_FIXIDS để cấp mã mới -----");

            ed.WriteMessage(sb.ToString());
            tr.Commit();
        }

        /// <summary>Gán cấu kiện con vào cha (Enter ở bước chọn cha = tách thành gốc).</summary>
        [CommandMethod("PART_SETPARENT")]
        public void SetParent()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var childRes = ed.GetEntity("\nChọn cấu kiện CON: ");
            if (childRes.Status != PromptStatus.OK) return;
            var parentRes = ed.GetEntity(new PromptEntityOptions("\nChọn cấu kiện CHA <Enter = tách thành gốc>: ") { AllowNone = true });
            if (parentRes.Status != PromptStatus.OK && parentRes.Status != PromptStatus.None) return;

            using var tr = doc.Database.TransactionManager.StartTransaction();
            var parentId = parentRes.Status == PromptStatus.OK ? parentRes.ObjectId : ObjectId.Null;
            bool ok = PartTreeService.AssignParent(doc.Database, tr, childRes.ObjectId, parentId, out string msg);
            ed.WriteMessage($"\n[PART_SETPARENT] {msg}");
            if (ok) tr.Commit();
        }

        /// <summary>Xóa cờ IsDirty cho các cấu kiện được chọn (hoặc toàn bản vẽ nếu Enter).</summary>
        [CommandMethod("PART_CLEARDIRTY", CommandFlags.UsePickSet)]
        public void ClearDirty()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var sel = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn cấu kiện cần xóa cờ dirty <Enter = tất cả>: " });
            using var tr = doc.Database.TransactionManager.StartTransaction();
            var ids = sel.Status == PromptStatus.OK
                ? sel.Value.GetObjectIds()
                : PartTreeService.GetDirtyParts(doc.Database, tr).Select(p => p.ObjectId).ToArray();

            PartDirtyTracker.Suspended = true;
            try
            {
                int n = PartTreeService.ClearDirty(doc.Database, tr, ids);
                ed.WriteMessage($"\n[PART_CLEARDIRTY] Đã xóa cờ dirty cho {n} cấu kiện.");
                tr.Commit();
                AutoCAD.Shared.UI.DirtyHighlighter.Refresh(doc);
            }
            finally
            {
                PartDirtyTracker.Suspended = false;
            }
        }

        /// <summary>Mở palette "Cây cấu kiện": cây cụm → chi tiết, trạng thái cần cập nhật, cảnh báo, nút hành động.</summary>
        [CommandMethod("PART_BROWSER")]
        public void ShowPartBrowser()
        {
            AutoCAD.Shared.UI.PaletteSetManager.RegisterTab("PartTree", "Cây cấu kiện", () => new AutoCAD.Shared.UI.PartTreeControl());
            AutoCAD.Shared.UI.PaletteSetManager.ShowTab("PartTree");
        }

        /// <summary>Bật/tắt viền đỏ quanh chi tiết cần cập nhật.</summary>
        [CommandMethod("PART_DIRTY_SHOW")]
        public void ToggleDirtyHighlight()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            AutoCAD.Shared.UI.DirtyHighlighter.Enabled = !AutoCAD.Shared.UI.DirtyHighlighter.Enabled;
            int count = AutoCAD.Shared.UI.DirtyHighlighter.Refresh(document);
            document.Editor.WriteMessage(AutoCAD.Shared.UI.DirtyHighlighter.Enabled
                ? $"\n[PART_DIRTY_SHOW] Bật viền đỏ: {count} chi tiết cần cập nhật."
                : "\n[PART_DIRTY_SHOW] Tắt viền đỏ.");
        }

        /// <summary>Cấp PartId mới cho các bản sao trùng mã (sau COPY/ARRAY), giữ nguyên bản gốc.</summary>
        [CommandMethod("PART_FIXIDS")]
        public void FixDuplicateIds()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            using var tr = doc.Database.TransactionManager.StartTransaction();
            var tree = PartTreeService.ScanDrawing(doc.Database, tr);
            int n = 0;
            foreach (var dup in tree.DuplicatePartIds)
            {
                if (dup.Ref.IsErased) continue;
                dup.Meta.PartId = Guid.NewGuid().ToString("N");
                MechanicalMetadataService.WritePartMeta(doc.Database, tr, dup.Ref, dup.Meta);
                n++;
            }
            doc.Editor.WriteMessage($"\n[PART_FIXIDS] Đã cấp mã mới cho {n} cấu kiện trùng PartId.");
            tr.Commit();
        }

        private static void AppendNode(StringBuilder sb, PartTree<ObjectId> tree, PartTree<ObjectId>.Node node, int depth)
        {
            if (depth > 12) return;
            sb.Append('\n').Append(new string(' ', depth * 2))
              .Append(node.Meta.NeedsUpdate ? "! " : "- ")
              .Append(Label(node.Meta))
              .Append($" [{node.Ref.Handle}]");
            if (!string.IsNullOrEmpty(node.Meta.AssemblyId)) sb.Append($" asm={Short(node.Meta.AssemblyId)}");
            foreach (var child in tree.GetDirectChildren(node.Meta.PartId))
                AppendNode(sb, tree, child, depth + 1);
        }

        private static string Label(MechanicalPartMeta m)
        {
            string s = $"{m.Category} {m.Spec}".Trim();
            if (m.Qty > 1) s += $" x{m.Qty}";
            return string.IsNullOrEmpty(s) ? "(không tên)" : s;
        }

        private static string Short(string id) => string.IsNullOrEmpty(id) ? "-" : (id.Length > 16 ? id.Substring(0, 16) : id);
    }
}
