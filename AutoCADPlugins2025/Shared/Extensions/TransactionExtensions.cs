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
