using System;
using Autodesk.AutoCAD.ApplicationServices;

namespace AutoCAD.Shared.Events
{
    /// <summary>
    /// Central AutoCAD document/command event hub that flushes ObjectChangeQueue at CommandEnded
    /// and notifies dockable UI (e.g., ProjectBrowser) without keeping fragile in-memory model state.
    /// </summary>
    public static class DrawingEventHub
    {
        private static readonly ObjectChangeQueue Queue = new();
        private static Document? _activeDoc;
        private static bool _isInitialized;

        public static event EventHandler<FlushSummary>? ModelChanged;
        public static event EventHandler? ActiveDocumentChanged;

        public static void Initialize()
        {
            if (_isInitialized) return;
            _isInitialized = true;

            Application.DocumentManager.DocumentActivated += OnDocumentActivated;
            Application.DocumentManager.DocumentDestroyed += OnDocumentDestroyed;
            AttachDocument(Application.DocumentManager.MdiActiveDocument);
        }

        public static void Shutdown()
        {
            if (!_isInitialized) return;
            _isInitialized = false;

            Application.DocumentManager.DocumentActivated -= OnDocumentActivated;
            Application.DocumentManager.DocumentDestroyed -= OnDocumentDestroyed;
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
            AttachDocument(e.Document);
            ActiveDocumentChanged?.Invoke(null, EventArgs.Empty);
        }

        private static void OnDocumentDestroyed(object sender, DocumentDestroyedEventArgs e)
        {
            if (_activeDoc != null && string.Equals(_activeDoc.Name, e.FileName, StringComparison.OrdinalIgnoreCase))
            {
                DetachDocument();
            }
        }

        private static void AttachDocument(Document? doc)
        {
            if (_activeDoc == doc) return;
            DetachDocument();

            _activeDoc = doc;
            if (_activeDoc == null) return;

            _activeDoc.CommandWillStart += OnCommandWillStart;
            _activeDoc.CommandEnded += OnCommandEnded;
            _activeDoc.CommandCancelled += OnCommandAborted;
            _activeDoc.CommandFailed += OnCommandAborted;
            Queue.Attach(_activeDoc.Database);
        }

        private static void DetachDocument()
        {
            Queue.Detach();
            if (_activeDoc == null) return;

            _activeDoc.CommandWillStart -= OnCommandWillStart;
            _activeDoc.CommandEnded -= OnCommandEnded;
            _activeDoc.CommandCancelled -= OnCommandAborted;
            _activeDoc.CommandFailed -= OnCommandAborted;
            _activeDoc = null;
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
    }
}
