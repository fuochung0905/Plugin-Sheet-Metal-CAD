using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;

namespace AutoCAD.Shared.Overrules
{
    /// <summary>
    /// Chặn MOVE/ROTATE/SCALE/MIRROR (TransformBy) trên chi tiết thuộc cụm đã phát hành (meta.Released).
    /// Chỉ áp cho entity có metadata cơ khí; các lệnh của plugin đặt PartDirtyTracker.Suspended để tự xử lý khoá.
    /// </summary>
    public sealed class ReleasedPartOverrule : TransformOverrule
    {
        private static ReleasedPartOverrule? _instance;
        private static DateTime _lastMessageUtc = DateTime.MinValue;

        public static void Enable()
        {
            if (_instance != null) return;
            _instance = new ReleasedPartOverrule();
            _instance.SetExtensionDictionaryEntryFilter(MechanicalMetadataService.MechMetaKey);
            AddOverrule(RXObject.GetClass(typeof(Entity)), _instance, false);
            Overruling = true;
        }

        public static void Disable()
        {
            if (_instance == null) return;
            RemoveOverrule(RXObject.GetClass(typeof(Entity)), _instance);
            _instance = null;
        }

        /// <summary>Đọc nhanh cờ Released mà không giải mã toàn bộ JSON.</summary>
        public static bool IsReleased(Entity entity)
        {
            try
            {
                if (entity.ExtensionDictionary.IsNull || entity.Database == null) return false;
                using var transaction = entity.Database.TransactionManager.StartOpenCloseTransaction();
                var dictionary = (DBDictionary)transaction.GetObject(entity.ExtensionDictionary, OpenMode.ForRead);
                if (!dictionary.Contains(MechanicalMetadataService.MechMetaKey)) return false;
                var record = (Xrecord)transaction.GetObject(dictionary.GetAt(MechanicalMetadataService.MechMetaKey), OpenMode.ForRead);
                bool released = false;
                if (record.Data != null)
                    foreach (TypedValue value in record.Data)
                        if (value.Value is string json && json.Contains("\"Released\":true", StringComparison.Ordinal)) released = true;
                transaction.Commit();
                return released;
            }
            catch (System.Exception exception)
            {
                ErrorLog.Write("ReleasedPartOverrule", exception);
                return false;
            }
        }

        public override void TransformBy(Entity entity, Matrix3d transform)
        {
            if (!PartDirtyTracker.Suspended && IsReleased(entity))
            {
                if ((DateTime.UtcNow - _lastMessageUtc).TotalSeconds > 2)
                {
                    _lastMessageUtc = DateTime.UtcNow;
                    Application.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(
                        "\n[MasterCAD] Chi tiết thuộc cụm đã PHÁT HÀNH — không dời/xoay được. Dùng PART_RELEASE → MoKhoa nếu cần sửa (sẽ phải lên revision).");
                }
                return;
            }
            base.TransformBy(entity, transform);
        }
    }
}
