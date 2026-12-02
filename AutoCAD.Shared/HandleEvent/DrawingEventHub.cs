using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

namespace AutoCAD.Shared.Events
{
    public static class DrawingEventHub
    {
        private static readonly ObjectChangeQueue Queue = new();
        private static Document? _activeDoc;
        private static string? _activeDocName;
        private static bool _isInitialized;

        public static event EventHandler<FlushSummary>? ModelChanged;
        public static event EventHandler? ActiveDocumentChanged;
        public static event EventHandler<ObjectId>? ImpliedEntitySelected;

        public static void Initialize()
        {
            if (_isInitialized) return;
            var docMgr = Application.DocumentManager;
            if (docMgr == null) return;

            _isInitialized = true;
            docMgr.DocumentActivated += OnDocumentActivated;
            docMgr.DocumentToBeDestroyed += OnDocumentToBeDestroyed;
            docMgr.DocumentDestroyed += OnDocumentDestroyed;
            AttachDocument(docMgr.MdiActiveDocument);
        }

        public static void Shutdown()
        {
            if (!_isInitialized) return;
            _isInitialized = false;

            try
            {
                var docMgr = Application.DocumentManager;
                if (docMgr != null)
                {
                    docMgr.DocumentActivated -= OnDocumentActivated;
                    docMgr.DocumentToBeDestroyed -= OnDocumentToBeDestroyed;
                    docMgr.DocumentDestroyed -= OnDocumentDestroyed;
                }
            }
            catch
            {
                // AutoCAD đang đóng, DocumentManager có thể đã giải phóng
            }

            DetachDocument();
        }

        public static void NotifyManualChange(string sourceName)
        {
            ModelChanged?.Invoke(null, new FlushSummary
            {
                CommandName = sourceName,
                AppendedCount = 1
            });
        }

        private static void OnDocumentActivated(object sender, DocumentCollectionEventArgs e)
        {
            AttachDocument(e?.Document);
            ActiveDocumentChanged?.Invoke(null, EventArgs.Empty);
        }

        private static void OnDocumentToBeDestroyed(object sender, DocumentCollectionEventArgs e)
        {
            if (_activeDoc != null && ReferenceEquals(_activeDoc, e?.Document))
            {
                DetachDocument();
                ActiveDocumentChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        private static void OnDocumentDestroyed(object sender, DocumentDestroyedEventArgs e)
        {
            // Ở bước DocumentDestroyed, native AcApDocument có thể đã bị hủy nên tuyệt đối không đọc _activeDoc.Name.
            if (_activeDoc == null) return;

            bool isDisposed = false;
            try { isDisposed = _activeDoc.IsDisposed; } catch { isDisposed = true; }

            if (isDisposed ||
                string.IsNullOrEmpty(_activeDocName) ||
                string.Equals(_activeDocName, e?.FileName, StringComparison.OrdinalIgnoreCase))
            {
                DetachDocument();
                ActiveDocumentChanged?.Invoke(null, EventArgs.Empty);
            }
        }

        private static void AttachDocument(Document? doc)
        {
            if (ReferenceEquals(_activeDoc, doc)) return;
            DetachDocument();

            if (doc == null) return;
            try
            {
                if (doc.IsDisposed) return;

                _activeDoc = doc;
                _activeDocName = doc.Name;
                _activeDoc.CommandWillStart += OnCommandWillStart;
                _activeDoc.CommandEnded += OnCommandEnded;
                _activeDoc.CommandCancelled += OnCommandAborted;
                _activeDoc.CommandFailed += OnCommandAborted;
                _activeDoc.ImpliedSelectionChanged += OnImpliedSelectionChanged;
                Queue.Attach(_activeDoc.Database);
            }
            catch
            {
                DetachDocument();
            }
        }

        private static void DetachDocument()
        {
            Queue.Detach();
            var doc = _activeDoc;
            _activeDoc = null;
            _activeDocName = null;

            if (doc == null) return;

            try
            {
                if (!doc.IsDisposed)
                {
                    doc.CommandWillStart -= OnCommandWillStart;
                    doc.CommandEnded -= OnCommandEnded;
                    doc.CommandCancelled -= OnCommandAborted;
                    doc.CommandFailed -= OnCommandAborted;
                    doc.ImpliedSelectionChanged -= OnImpliedSelectionChanged;
                }
            }
            catch
            {
                // Bỏ qua khi native Document đã bị hủy trong lúc đóng bản vẽ / thoát AutoCAD
            }
        }

        private static void OnCommandWillStart(object sender, CommandEventArgs e)
        {
            if (IsUndoOrRedo(e.GlobalCommandName))
            {
                Queue.Clear();
            }
        }

        private static void OnCommandEnded(object sender, CommandEventArgs e)
        {
            if (IsUndoOrRedo(e.GlobalCommandName))
            {
                Queue.Clear();
                ModelChanged?.Invoke(null, new FlushSummary { CommandName = e.GlobalCommandName, ModifiedCount = 1 });
                return;
            }

            var summary = Queue.Drain(e.GlobalCommandName);
            if (summary.HasChanges)
            {
                try
                {
                    var marked = PartDirtyTracker.Process(_activeDoc, summary);
                    if (marked > 0)
                        _activeDoc?.Editor.WriteMessage($"\n[MasterCAD] {marked} cấu kiện con cần cập nhật (IsDirty) do cấu kiện cha thay đổi. Dùng EDIT_PART_PARAMS để xem.");
                }
                catch
                {
                   
                }

                ModelChanged?.Invoke(null, summary);
            }
        }

        private static void OnCommandAborted(object sender, CommandEventArgs e)
        {
            Queue.Clear();
        }

        private static bool IsUndoOrRedo(string? cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return false;
            string upper = cmd.TrimStart('_', '.').ToUpperInvariant();
            return upper is "U" or "UNDO" or "REDO" or "MREDO";
        }

        private static void OnImpliedSelectionChanged(object? sender, EventArgs e)
        {
            if (_activeDoc == null || _activeDoc.IsDisposed) return;
            try
            {
                var res = _activeDoc.Editor.SelectImplied();
                if (res.Status == PromptStatus.OK && res.Value != null && res.Value.Count > 0)
                {
                    var id = res.Value[res.Value.Count - 1].ObjectId;
                    if (!id.IsNull && !id.IsErased)
                    {
                        ImpliedEntitySelected?.Invoke(null, id);
                    }
                }
            }
            catch
            {
                // Ignore if editor is busy or document is closing
            }
        }
    }
}
