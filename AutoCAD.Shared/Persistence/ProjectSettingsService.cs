using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using Cad.Contracts.Common;

namespace AutoCAD.Shared.Persistence
{
    /// <summary>Đọc/ghi <see cref="ProjectSettings"/> trong Named Objects Dictionary của DWG.</summary>
    public static class ProjectSettingsService
    {
        private const string DictionaryKey = "MASTERCAD_PROJECT";

        public static ProjectSettings Read(Database database)
        {
            try
            {
                using var transaction = database.TransactionManager.StartOpenCloseTransaction();
                var namedObjects = (DBDictionary)transaction.GetObject(database.NamedObjectsDictionaryId, OpenMode.ForRead);
                if (namedObjects.Contains(DictionaryKey) &&
                    transaction.GetObject(namedObjects.GetAt(DictionaryKey), OpenMode.ForRead) is Xrecord record && record.Data != null)
                {
                    foreach (TypedValue value in record.Data)
                    {
                        if (value.TypeCode == (int)DxfCode.Text && value.Value is string json)
                        {
                            var settings = JsonSerializer.Deserialize<ProjectSettings>(json);
                            transaction.Commit();
                            if (settings != null) return settings;
                        }
                    }
                }
                transaction.Commit();
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("ProjectSettingsService", swallowedException);
            }
            return new ProjectSettings();
        }

        public static void Write(Database database, Transaction transaction, ProjectSettings settings)
        {
            var namedObjects = (DBDictionary)transaction.GetObject(database.NamedObjectsDictionaryId, OpenMode.ForRead);
            string json = JsonSerializer.Serialize(settings);
            if (namedObjects.Contains(DictionaryKey))
            {
                var record = (Xrecord)transaction.GetObject(namedObjects.GetAt(DictionaryKey), OpenMode.ForWrite);
                record.Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json));
            }
            else
            {
                namedObjects.UpgradeOpen();
                var record = new Xrecord { Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json)) };
                namedObjects.SetAt(DictionaryKey, record);
                transaction.AddNewlyCreatedDBObject(record, true);
            }
        }
    }
}
