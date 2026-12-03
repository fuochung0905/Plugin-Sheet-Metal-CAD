using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCAD.Shared.Events
{
    public sealed class FlushSummary
    {
        public string CommandName { get; init; } = string.Empty;
        public int AppendedCount { get; init; }
        public int ModifiedCount { get; init; }
        public int ErasedCount { get; init; }
        public bool HasChanges => AppendedCount > 0 || ModifiedCount > 0 || ErasedCount > 0;
        public IReadOnlyCollection<long> AppendedHandles { get; init; } = Array.Empty<long>();
        public IReadOnlyCollection<long> ModifiedHandles { get; init; } = Array.Empty<long>();
        public IReadOnlyCollection<long> ErasedHandles { get; init; } = Array.Empty<long>();
    }

    /// <summary>
    /// Queues database object handles during AutoCAD commands and flushes only on CommandEnded
    /// to avoid re-entrant cascade mutations (inspired by NewCad's AssemblyTracking queue).
    /// </summary>
    public sealed class ObjectChangeQueue
    {
        private readonly HashSet<long> _appendedHandles = new();
        private readonly HashSet<long> _modifiedHandles = new();
        private readonly HashSet<long> _erasedHandles = new();
        private Database? _attachedDb;

        public void Attach(Database? db)
        {
            if (ReferenceEquals(_attachedDb, db)) return;
            Detach();

            if (db == null) return;
            try
            {
                if (db.IsDisposed) return;

                _attachedDb = db;
                _attachedDb.ObjectAppended += OnObjectAppended;
                _attachedDb.ObjectModified += OnObjectModified;
                _attachedDb.ObjectErased += OnObjectErased;
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("ObjectChangeQueue", swallowedException);
                Detach();
            }
        }

        public void Detach()
        {
            var db = _attachedDb;
            _attachedDb = null;

            if (db != null)
            {
                try
                {
                    if (!db.IsDisposed)
                    {
                        db.ObjectAppended -= OnObjectAppended;
                        db.ObjectModified -= OnObjectModified;
                        db.ObjectErased -= OnObjectErased;
                    }
                }
                catch (System.Exception swallowedException)
                {
                    AutoCAD.Shared.Utils.ErrorLog.Write("ObjectChangeQueue", swallowedException);
                    // Database đã bị giải phóng khi đóng bản vẽ / thoát AutoCAD
                }
            }

            Clear();
        }

        public void Clear()
        {
            _appendedHandles.Clear();
            _modifiedHandles.Clear();
            _erasedHandles.Clear();
        }

        public FlushSummary Drain(string commandName)
        {
            var modifiedOnly = new HashSet<long>(_modifiedHandles);
            modifiedOnly.ExceptWith(_appendedHandles);
            modifiedOnly.ExceptWith(_erasedHandles);

            var summary = new FlushSummary
            {
                CommandName = commandName,
                AppendedCount = _appendedHandles.Count,
                ModifiedCount = _modifiedHandles.Count,
                ErasedCount = _erasedHandles.Count,
                AppendedHandles = new List<long>(_appendedHandles),
                ModifiedHandles = new List<long>(modifiedOnly),
                ErasedHandles = new List<long>(_erasedHandles)
            };
            Clear();
            return summary;
        }

        private void OnObjectAppended(object sender, ObjectEventArgs e)
        {
            if (e.DBObject is Entity ent)
            {
                _appendedHandles.Add(ent.Handle.Value);
            }
        }

        private void OnObjectModified(object sender, ObjectEventArgs e)
        {
            if (e.DBObject is Entity ent)
            {
                _modifiedHandles.Add(ent.Handle.Value);
            }
        }

        private void OnObjectErased(object sender, ObjectErasedEventArgs e)
        {
            if (e.DBObject is Entity ent)
            {
                if (e.Erased)
                    _erasedHandles.Add(ent.Handle.Value);
                else
                    _appendedHandles.Add(ent.Handle.Value);
            }
        }
    }
}
