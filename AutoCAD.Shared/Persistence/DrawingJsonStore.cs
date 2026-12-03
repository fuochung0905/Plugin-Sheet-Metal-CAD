using System;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD.Shared.Utils;

namespace AutoCAD.Shared.Persistence
{
    /// <summary>Lưu/đọc một đối tượng JSON trong Named Objects Dictionary của DWG (chia nhỏ chuỗi dài thành nhiều TypedValue).</summary>
    public static class DrawingJsonStore
    {
        private const int ChunkLength = 2000;

        public static T? Read<T>(Database database, string key) where T : class
        {
            try
            {
                using var transaction = database.TransactionManager.StartOpenCloseTransaction();
                var namedObjects = (DBDictionary)transaction.GetObject(database.NamedObjectsDictionaryId, OpenMode.ForRead);
                if (!namedObjects.Contains(key)) return null;
                var record = (Xrecord)transaction.GetObject(namedObjects.GetAt(key), OpenMode.ForRead);
                var builder = new System.Text.StringBuilder();
                if (record.Data != null)
                    foreach (TypedValue value in record.Data)
                        if (value.Value is string chunk) builder.Append(chunk);
                transaction.Commit();
                return builder.Length == 0 ? null : JsonSerializer.Deserialize<T>(builder.ToString());
            }
            catch (System.Exception exception)
            {
                ErrorLog.Write("DrawingJsonStore", exception);
                return null;
            }
        }

        public static void Write<T>(Database database, Transaction transaction, string key, T value)
        {
            string json = JsonSerializer.Serialize(value);
            var data = new ResultBuffer();
            for (int start = 0; start < json.Length; start += ChunkLength)
                data.Add(new TypedValue((int)DxfCode.Text, json.Substring(start, Math.Min(ChunkLength, json.Length - start))));
            if (json.Length == 0) data.Add(new TypedValue((int)DxfCode.Text, string.Empty));

            var namedObjects = (DBDictionary)transaction.GetObject(database.NamedObjectsDictionaryId, OpenMode.ForRead);
            if (namedObjects.Contains(key))
            {
                var record = (Xrecord)transaction.GetObject(namedObjects.GetAt(key), OpenMode.ForWrite);
                record.Data = data;
            }
            else
            {
                namedObjects.UpgradeOpen();
                var record = new Xrecord { Data = data };
                namedObjects.SetAt(key, record);
                transaction.AddNewlyCreatedDBObject(record, true);
            }
        }
    }
}
