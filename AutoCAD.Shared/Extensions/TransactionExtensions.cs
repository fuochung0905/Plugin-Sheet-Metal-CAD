using System;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCAD.Shared.Extensions
{
    public static class TransactionExtensions
    {
        public static T GetForRead<T>(this Transaction tr, ObjectId id) where T : DBObject
        {
            if (id.IsNull || id.IsErased) return null!;
            return (T)tr.GetObject(id, OpenMode.ForRead);
        }

        public static T GetForWrite<T>(this Transaction tr, ObjectId id) where T : DBObject
        {
            if (id.IsNull || id.IsErased) return null!;
            return (T)tr.GetObject(id, OpenMode.ForWrite);
        }

        /// <summary>Thêm vào không gian đang làm việc (Model hoặc Layout hiện hành) — dùng cho bảng/ghi chú trên khung bản vẽ.</summary>
        public static ObjectId AppendToCurrentSpace(this Database db, Transaction tr, Entity ent)
        {
            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var id = space.AppendEntity(ent);
            tr.AddNewlyCreatedDBObject(ent, true);
            return id;
        }

        public static ObjectId AppendToModelSpace(this Database db, Transaction tr, Entity ent)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var id = ms.AppendEntity(ent);
            tr.AddNewlyCreatedDBObject(ent, true);
            return id;
        }
    }
}
