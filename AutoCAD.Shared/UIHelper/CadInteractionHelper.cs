using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Events;

namespace AutoCAD.Shared.UI
{
    /// <summary>
    /// Helper for modeless PaletteSet WPF controls to interact safely with the active AutoCAD document.
    /// </summary>
    public static class CadInteractionHelper
    {
        public static Document? ActiveDocument
        {
            get
            {
                try
                {
                    var doc = Application.DocumentManager?.MdiActiveDocument;
                    return doc != null && !doc.IsDisposed ? doc : null;
                }
                catch (System.Exception swallowedException)
                {
                    AutoCAD.Shared.Utils.ErrorLog.Write("CadInteractionHelper", swallowedException);
                    return null;
                }
            }
        }

        public static void FocusEditor()
        {
            try
            {
                Application.MainWindow?.Focus();
                ActiveDocument?.Window?.Focus();
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("CadInteractionHelper", swallowedException);
                // Best-effort focus handoff
            }
        }

        public static bool PromptPoint(string message, out Point3d point)
        {
            point = Point3d.Origin;
            var doc = ActiveDocument;
            if (doc == null) return false;

            FocusEditor();
            var res = doc.Editor.GetPoint(message);
            if (res.Status != PromptStatus.OK) return false;

            point = res.Value.TransformBy(doc.Editor.CurrentUserCoordinateSystem); // UCS → WCS
            return true;
        }

        public static bool PromptEntity(string message, out ObjectId entityId)
        {
            entityId = ObjectId.Null;
            var doc = ActiveDocument;
            if (doc == null) return false;

            FocusEditor();
            var res = doc.Editor.GetEntity(message);
            if (res.Status != PromptStatus.OK) return false;

            entityId = res.ObjectId;
            return true;
        }

        public static bool PromptSelection(string message, out ObjectId[] objectIds)
        {
            objectIds = Array.Empty<ObjectId>();
            var doc = ActiveDocument;
            if (doc == null) return false;

            FocusEditor();
            var res = doc.Editor.GetSelection(new PromptSelectionOptions { MessageForAdding = message });
            if (res.Status != PromptStatus.OK || res.Value == null) return false;

            objectIds = res.Value.GetObjectIds();
            return true;
        }

        public static TResult? RunInTransaction<TResult>(
            Func<Database, Transaction, TResult> work,
            string? changeSource = null)
        {
            var doc = ActiveDocument;
            if (doc == null) return default;

            TResult? result;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                result = work(doc.Database, tr);
                tr.Commit();
            }

            if (!string.IsNullOrEmpty(changeSource))
            {
                DrawingEventHub.NotifyManualChange(changeSource);
            }

            return result;
        }

        /// <summary>
        /// Read-only transaction using OpenCloseTransaction without LockDocument/Commit
        /// so UI refreshes (like ProjectBrowser after UNDO) NEVER clear AutoCAD's REDO stack.
        /// </summary>
        public static TResult? ReadInTransaction<TResult>(Func<Database, Transaction, TResult> work)
        {
            var doc = ActiveDocument;
            if (doc == null) return default;

            using var tr = doc.Database.TransactionManager.StartOpenCloseTransaction();
            return work(doc.Database, tr);
        }

        public static void RunInTransaction(
            Action<Database, Transaction> work,
            string? changeSource = null)
        {
            RunInTransaction<object?>((db, tr) =>
            {
                work(db, tr);
                return null;
            }, changeSource);
        }

        public static void SelectEntity(ObjectId entityId)
        {
            var doc = ActiveDocument;
            if (doc == null || entityId.IsNull || entityId.IsErased) return;

            FocusEditor();
            doc.Editor.SetImpliedSelection(new[] { entityId });
            doc.Editor.UpdateScreen();
        }
    }
}
