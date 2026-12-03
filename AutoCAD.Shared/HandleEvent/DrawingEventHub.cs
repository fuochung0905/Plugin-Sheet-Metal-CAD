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
            try { AutoCAD.Shared.Overrules.ReleasedPartOverrule.Enable(); }
            catch (System.Exception exception) { AutoCAD.Shared.Utils.ErrorLog.Write("DrawingEventHub", exception); }
            docMgr.DocumentActivated += OnDocumentActivated;
            docMgr.DocumentToBeDestroyed += OnDocumentToBeDestroyed;
            docMgr.DocumentDestroyed += OnDocumentDestroyed;
            AttachDocument(docMgr.MdiActiveDocument);
            // Module viết bằng Cad.Host báo thay đổi qua CadHost.Current.NotifyModelChanged → chuyển tiếp vào hub cũ.
            if (Cad.Host.CadHost.IsInitialized) Cad.Host.CadHost.Current.ModelChanged += OnHostModelChanged;
        }

        private static void OnHostModelChanged(object? sender, string sourceName) => NotifyManualChange(sourceName);

        public static void Shutdown()
        {
            if (!_isInitialized) return;
            _isInitialized = false;
            if (Cad.Host.CadHost.IsInitialized) Cad.Host.CadHost.Current.ModelChanged -= OnHostModelChanged;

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
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("DrawingEventHub", swallowedException);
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
            try { isDisposed = _activeDoc.IsDisposed; } catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("DrawingEventHub", swallowedException); isDisposed = true; }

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
                AutoCAD.Shared.UI.DirtyHighlighter.Refresh(_activeDoc);
                AutoCAD.Shared.UI.DrawingUnitsGuard.Notify(_activeDoc);
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("DrawingEventHub", swallowedException);
                DetachDocument();
            }
        }

        private static void DetachDocument()
        {
            AutoCAD.Shared.UI.DirtyHighlighter.Clear();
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
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("DrawingEventHub", swallowedException);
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
                if (AutoCAD.Shared.UI.DirtyHighlighter.HasMarkers) AutoCAD.Shared.UI.DirtyHighlighter.Refresh(_activeDoc);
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
                        _activeDoc?.Editor.WriteMessage($"\n[MasterCAD] {marked} cấu kiện con cần cập nhật (viền đỏ). Chạy PART_UPDATE để cập nhật theo cấu kiện cha.");
                    if (marked > 0 || AutoCAD.Shared.UI.DirtyHighlighter.HasMarkers)
                        AutoCAD.Shared.UI.DirtyHighlighter.Refresh(_activeDoc);
                }
                catch (System.Exception swallowedException)
                {
                    AutoCAD.Shared.Utils.ErrorLog.Write("DrawingEventHub", swallowedException);
                   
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
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("DrawingEventHub", swallowedException);
                // Ignore if editor is busy or document is closing
            }
        }
    }
}
