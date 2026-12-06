using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using AutoCAD.Shared.Persistence;

namespace AutoCAD.Shared.UI
{
    /// <summary>Jig xem trước: vẽ bản sao các chi tiết đã dựng tại gốc, bám theo con trỏ, xoay 90° bằng từ khóa.</summary>
    internal sealed class PreviewPlacementJig : DrawJig
    {
        private readonly List<Entity> _preview;
        private readonly Matrix3d _ucs;
        private readonly string _prompt;
        private readonly bool _lockToUcsPlane;
        private Point3d _cursor;

        public double Angle { get; set; }
        public bool IsFlipped { get; set; }
        public Point3d Cursor => _cursor;

        public PreviewPlacementJig(List<Entity> preview, Matrix3d ucs, string prompt, bool lockToUcsPlane = false)
        {
            _preview = preview;
            _ucs = ucs;
            _prompt = prompt;
            _lockToUcsPlane = lockToUcsPlane;
            _cursor = Point3d.Origin.TransformBy(ucs);
        }

        /// <summary>Ma trận đặt: toạ độ cục bộ (đã dựng tại gốc, trục theo UCS) → vị trí con trỏ, xoay quanh Z và lật mặt quanh X của UCS.</summary>
        public Matrix3d PlacementTransform()
        {
            var local = _cursor.TransformBy(_ucs.Inverse());
            if (_lockToUcsPlane) local = new Point3d(local.X, local.Y, 0);
            var flip = IsFlipped ? Matrix3d.Rotation(Math.PI, Vector3d.XAxis, Point3d.Origin) : Matrix3d.Identity;
            return _ucs * Matrix3d.Displacement(local.GetAsVector()) * Matrix3d.Rotation(Angle, Vector3d.ZAxis, Point3d.Origin) * flip;
        }

        protected override SamplerStatus Sampler(JigPrompts prompts)
        {
            string flipState = IsFlipped ? ", lật 180°" : string.Empty;
            var opt = new JigPromptPointOptions($"{_prompt} [Xoay90/LatMat] (góc {Angle * 180 / Math.PI:0}°{flipState}): ")
            {
                UserInputControls = UserInputControls.Accept3dCoordinates | UserInputControls.NullResponseAccepted
            };
            opt.Keywords.Add("Xoay90");
            opt.Keywords.Add("LatMat");
            var r = prompts.AcquirePoint(opt);
            if (r.Status == PromptStatus.Keyword)
            {
                if (string.Equals(r.StringResult, "LatMat", StringComparison.OrdinalIgnoreCase))
                    IsFlipped = !IsFlipped;
                else
                    Angle = (Angle + Math.PI / 2) % (2 * Math.PI);
                return SamplerStatus.OK;
            }
            if (r.Status != PromptStatus.OK) return SamplerStatus.Cancel;
            if (r.Value.DistanceTo(_cursor) < 1e-6) return SamplerStatus.NoChange;
            _cursor = r.Value;
            return SamplerStatus.OK;
        }

        protected override bool WorldDraw(WorldDraw draw)
        {
            var geo = draw.Geometry;
            if (geo == null) return true;
            geo.PushModelTransform(PlacementTransform());
            foreach (var e in _preview) geo.Draw(e);
            geo.PopModelTransform();
            return true;
        }
    }

    /// <summary>Ghi lại các entity được thêm vào bản vẽ trong phạm vi using.</summary>
    public sealed class AppendTracker : IDisposable
    {
        private readonly Database _db;
        private readonly HashSet<ObjectId> _initialModelSpaceIds = new();
        private bool _stopped;
        public List<ObjectId> Ids { get; } = new();

        public AppendTracker(Database db)
        {
            _db = db;
            SnapshotModelSpace();
            _db.ObjectAppended += OnAppended;
        }

        private void SnapshotModelSpace()
        {
            var topTr = _db.TransactionManager.TopTransaction;
            if (topTr != null)
            {
                var ms = (BlockTableRecord)topTr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(_db), OpenMode.ForRead);
                foreach (ObjectId id in ms) _initialModelSpaceIds.Add(id);
                return;
            }
            using var tr = _db.TransactionManager.StartOpenCloseTransaction();
            var msRead = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(_db), OpenMode.ForRead);
            foreach (ObjectId id in msRead) _initialModelSpaceIds.Add(id);
            tr.Commit();
        }

        /// <summary>Bổ sung các entity mới thêm vào ModelSpace trong transaction chưa commit (vì ObjectAppended có thể chỉ bắn khi Commit).</summary>
        public void CollectFromTransaction(Transaction tr)
        {
            var seen = new HashSet<ObjectId>(Ids);
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(_db), OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                if (!_initialModelSpaceIds.Contains(id) && seen.Add(id))
                    Ids.Add(id);
            }
        }

        private void OnAppended(object s, ObjectEventArgs e)
        {
            if (e.DBObject is Entity) Ids.Add(e.DBObject.ObjectId);
        }

        public void Stop()
        {
            if (_stopped) return;
            _stopped = true;
            _db.ObjectAppended -= OnAppended;
        }

        public void Dispose() => Stop();
    }

    /// <summary>
    /// Dựng chi tiết tại gốc (trong transaction chưa commit) → kéo thả xem trước → biến đổi vào vị trí chọn.
    /// Hủy (Esc) = không commit transaction → không để lại gì trên bản vẽ.
    /// </summary>
    public static class PreviewPlacement
    {
        /// <param name="build">Hàm dựng chi tiết tại gốc toạ độ (0,0,0), trục theo X/Y/Z.</param>
        /// <returns>true nếu người dùng chọn vị trí (gọi tr.Commit sau đó), false nếu hủy.</returns>
        public static bool BuildAndPlace(Document doc, Transaction tr, string prompt, Action build, out Point3d placedAt)
        {
            using var tracker = new AppendTracker(doc.Database);
            build();
            return Place(doc, tr, tracker, prompt, out placedAt);
        }

        /// <summary>Áp một ma trận đặt cho các entity vừa dựng tại gốc (không hỏi người dùng) — dùng khi dựng lại cụm.</summary>
        public static void ApplyPlacement(Database database, Transaction transaction, IEnumerable<ObjectId> entityIds, Matrix3d placement)
        {
            foreach (var entityId in entityIds)
            {
                if (entityId.IsErased || transaction.GetObject(entityId, OpenMode.ForWrite) is not Entity entity) continue;
                entity.TransformBy(placement);
                UpdateMetaAfterPlacement(database, transaction, entityId, placement);
            }
        }

        private static void UpdateMetaAfterPlacement(Database database, Transaction transaction, ObjectId entityId, Matrix3d placement)
        {
            MechanicalMetadataService.UpdatePartMeta(database, transaction, entityId, meta =>
            {
                var origin = new Point3d(meta.AxisOriginX, meta.AxisOriginY, meta.AxisOriginZ).TransformBy(placement);
                var direction = new Vector3d(meta.AxisDirX, meta.AxisDirY, meta.AxisDirZ).TransformBy(placement);
                meta.AxisOriginX = origin.X; meta.AxisOriginY = origin.Y; meta.AxisOriginZ = origin.Z;
                if (direction.Length > 1e-9)
                {
                    direction = direction.GetNormal();
                    meta.AxisDirX = direction.X; meta.AxisDirY = direction.Y; meta.AxisDirZ = direction.Z;
                }
                meta.PlacementMatrix = placement.ToArray();
            });
        }

        /// <summary>Kéo thả các entity đã dựng tại gốc, khóa trên mặt phẳng UCS chỉ định (ví dụ mặt trên của entity đích).</summary>
        public static bool PlaceOnPlane(Document doc, Transaction tr, AppendTracker tracker, Matrix3d planeUcs, string prompt, out Point3d placedAt)
        {
            return PlaceInternal(doc, tr, tracker, planeUcs, true, prompt, out placedAt);
        }

        /// <summary>Kéo thả các entity mà <paramref name="tracker"/> đã ghi nhận (đã dựng tại gốc).</summary>
        public static bool Place(Document doc, Transaction tr, AppendTracker tracker, string prompt, out Point3d placedAt)
        {
            return PlaceInternal(doc, tr, tracker, doc.Editor.CurrentUserCoordinateSystem, false, prompt, out placedAt);
        }

        private static bool PlaceInternal(Document doc, Transaction tr, AppendTracker tracker, Matrix3d ucs, bool lockToPlane, string prompt, out Point3d placedAt)
        {
            tracker.Stop();
            tracker.CollectFromTransaction(tr);
            placedAt = Point3d.Origin;
            var db = doc.Database;
            var ed = doc.Editor;

            var msId = SymbolUtilityServices.GetBlockModelSpaceId(db);
            var ents = tracker.Ids.Where(id => !id.IsErased)
                              .Select(id => tr.GetObject(id, OpenMode.ForRead) as Entity)
                              .Where(e => e != null && e.OwnerId == msId)
                              .Cast<Entity>()
                              .ToList();
            if (ents.Count == 0) return true; // không có gì để đặt

            var preview = new List<Entity>();
            foreach (var e in ents)
            {
                try { if (e.Clone() is Entity c) preview.Add(c); }
                catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("PlacementJig", swallowedException); /* bỏ qua entity không clone được trong bản xem trước */ }
            }

            var prevUcs = ed.CurrentUserCoordinateSystem;
            if (lockToPlane) ed.CurrentUserCoordinateSystem = ucs;
            var jig = new PreviewPlacementJig(preview, ucs, prompt.TrimStart('\n').TrimEnd(':', ' '), lockToPlane);
            bool placed = false;
            try
            {
                while (true)
                {
                    var r = ed.Drag(jig);
                    if (r.Status == PromptStatus.Keyword)
                    {
                        // Sampler đã cập nhật Angle / IsFlipped
                        continue;
                    }
                    placed = r.Status == PromptStatus.OK;
                    break;
                }
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("PlacementJig", swallowedException);
                placed = false;
            }
            finally
            {
                if (lockToPlane) ed.CurrentUserCoordinateSystem = prevUcs;
                foreach (var pv in preview) pv.Dispose();
            }

            if (!placed) return false;

            var m = jig.PlacementTransform();
            placedAt = jig.Cursor;
            foreach (var e in ents)
            {
                e.UpgradeOpen();
                e.TransformBy(m);
                UpdateMetaAfterPlacement(db, tr, e.ObjectId, m);
            }
            return true;
        }
    }
}
