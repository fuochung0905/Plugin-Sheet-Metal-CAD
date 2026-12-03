using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Persistence;

namespace AutoCAD.Shared.UI
{
    /// <summary>Kết quả chọn điểm đã quy về WCS (Editor.GetPoint trả về toạ độ UCS).</summary>
    public readonly struct WcsPointResult
    {
        public PromptStatus Status { get; init; }
        /// <summary>Điểm trong WCS.</summary>
        public Point3d Value { get; init; }
        /// <summary>Điểm gốc trong UCS (dùng cho BasePoint của lần hỏi tiếp theo).</summary>
        public Point3d UcsValue { get; init; }
        public string StringResult { get; init; }
    }

    public static class UcsHelper
    {
        public static bool IsWorld(Editor ed) => ed.CurrentUserCoordinateSystem.IsEqualTo(Matrix3d.Identity);

        /// <summary>Chọn điểm và trả về toạ độ WCS (đúng cả khi người dùng đang xoay UCS lên mặt chi tiết).</summary>
        public static WcsPointResult GetPointWcs(this Editor ed, string message) =>
            ed.GetPointWcs(new PromptPointOptions(message));

        public static WcsPointResult GetPointWcs(this Editor ed, PromptPointOptions options)
        {
            var r = ed.GetPoint(options);
            var ucs = ed.CurrentUserCoordinateSystem;
            return new WcsPointResult
            {
                Status = r.Status,
                UcsValue = r.Value,
                Value = r.Status == PromptStatus.OK ? r.Value.TransformBy(ucs) : r.Value,
                StringResult = r.StringResult
            };
        }

        /// <summary>Trục Z của UCS hiện tại trong WCS (hướng mặc định khi đặt chi tiết lên mặt).</summary>
        public static Vector3d UcsZ(Editor ed) => Vector3d.ZAxis.TransformBy(ed.CurrentUserCoordinateSystem).GetNormal();
    }

    /// <summary>
    /// Phạm vi đặt chi tiết theo UCS: lệnh dựng hình như thể UCS = WCS (dùng điểm toạ độ UCS),
    /// khi <see cref="Apply"/> mọi entity vừa tạo trong ModelSpace được biến đổi theo ma trận UCS,
    /// kèm cập nhật gốc/hướng trục trong metadata. UCS = WCS thì không làm gì.
    /// </summary>
    public sealed class UcsPlacementScope : IDisposable
    {
        private readonly Database _db;
        private readonly Matrix3d _ucs;
        private readonly bool _active;
        private readonly List<ObjectId> _appended = new();
        private bool _applied;

        public UcsPlacementScope(Database db, Editor ed)
        {
            _db = db;
            _ucs = ed.CurrentUserCoordinateSystem;
            _active = !_ucs.IsEqualTo(Matrix3d.Identity);
            if (_active) _db.ObjectAppended += OnAppended;
        }

        public bool IsActive => _active;

        private void OnAppended(object sender, ObjectEventArgs e)
        {
            if (e.DBObject is Entity) _appended.Add(e.DBObject.ObjectId);
        }

        /// <summary>Biến đổi các entity vừa tạo theo UCS. Gọi trước tr.Commit().</summary>
        public int Apply(Transaction tr)
        {
            if (!_active || _applied) return 0;
            _applied = true;
            _db.ObjectAppended -= OnAppended;

            var msId = SymbolUtilityServices.GetBlockModelSpaceId(_db);
            int n = 0;
            foreach (var id in _appended)
            {
                if (id.IsNull || id.IsErased) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent || ent.OwnerId != msId) continue;
                try
                {
                    ent.UpgradeOpen();
                    ent.TransformBy(_ucs);
                    n++;
                }
                catch (System.Exception swallowedException)
                {
                    AutoCAD.Shared.Utils.ErrorLog.Write("UcsHelper", swallowedException);
                    continue;
                }

                MechanicalMetadataService.UpdatePartMeta(_db, tr, id, m =>
                {
                    var o = new Point3d(m.AxisOriginX, m.AxisOriginY, m.AxisOriginZ).TransformBy(_ucs);
                    var d = new Vector3d(m.AxisDirX, m.AxisDirY, m.AxisDirZ).TransformBy(_ucs);
                    m.AxisOriginX = o.X; m.AxisOriginY = o.Y; m.AxisOriginZ = o.Z;
                    if (d.Length > 1e-9) { d = d.GetNormal(); m.AxisDirX = d.X; m.AxisDirY = d.Y; m.AxisDirZ = d.Z; }
                });
            }
            return n;
        }

        public void Dispose()
        {
            if (_active && !_applied) _db.ObjectAppended -= OnAppended;
        }
    }
}
