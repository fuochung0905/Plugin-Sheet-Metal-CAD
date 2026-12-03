using System;
using System.Collections.Generic;
using System.Text.Json;
using Autodesk.AutoCAD.DatabaseServices;
using Cad.Contracts.Common;

namespace AutoCAD.Shared.Persistence
{
    public sealed class TrackedEntityRecord
    {
        public ObjectId ObjectId { get; init; }
        public string Handle { get; init; } = string.Empty;
        public CadEntityMetadata Metadata { get; init; } = new();
    }

    /// <summary>
    /// Persists pure C# DTO metadata into AutoCAD ExtensionDictionary (Xrecord) and RegApp XData,
    /// replacing C++/ODA custom entities while keeping DWG files self-describing.
    /// </summary>
    public static class XRecordMetadataHelper
    {
        public const string RegAppName = "MASTER_CAD_TAG";
        public const string DictRecordKey = "MASTER_CAD_META";

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = false
        };

        public static void AttachMetadata<TParams>(
            Database db,
            Transaction tr,
            ObjectId entityId,
            CadModuleKind module,
            string entityType,
            string displayName,
            string layer,
            TParams parameters,
            string groupTag = "")
        {
            if (entityId.IsNull || entityId.IsErased) return;

            var meta = new CadEntityMetadata
            {
                Module = module,
                EntityType = entityType,
                DisplayName = displayName,
                Layer = layer,
                GroupTag = groupTag,
                ParametersJson = JsonSerializer.Serialize(parameters, JsonOptions),
                CreatedUtc = DateTime.UtcNow
            };

            AttachMetadata(db, tr, entityId, meta);
        }

        public static void AttachMetadata(Database db, Transaction tr, ObjectId entityId, CadEntityMetadata metadata)
        {
            if (entityId.IsNull || entityId.IsErased) return;
            if (tr.GetObject(entityId, OpenMode.ForWrite) is not Entity ent) return;

            EnsureRegApp(db, tr, RegAppName);

            using (var rbTag = new ResultBuffer(
                new TypedValue((int)DxfCode.ExtendedDataRegAppName, RegAppName),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, $"{metadata.Module}:{metadata.EntityType}")))
            {
                ent.XData = rbTag;
            }

            if (ent.ExtensionDictionary.IsNull)
            {
                ent.CreateExtensionDictionary();
            }

            var extDict = (DBDictionary)tr.GetObject(ent.ExtensionDictionary, OpenMode.ForWrite);
            string json = JsonSerializer.Serialize(metadata, JsonOptions);

            if (extDict.Contains(DictRecordKey))
            {
                var existing = (Xrecord)tr.GetObject(extDict.GetAt(DictRecordKey), OpenMode.ForWrite);
                existing.Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json));
            }
            else
            {
                var xrec = new Xrecord
                {
                    Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json))
                };
                extDict.SetAt(DictRecordKey, xrec);
                tr.AddNewlyCreatedDBObject(xrec, true);
            }
        }

        public static bool TryReadMetadata(Transaction tr, ObjectId entityId, out CadEntityMetadata? metadata)
        {
            metadata = null;
            if (entityId.IsNull || entityId.IsErased) return false;

            if (tr.GetObject(entityId, OpenMode.ForRead) is not Entity ent) return false;
            if (ent.ExtensionDictionary.IsNull) return false;

            if (tr.GetObject(ent.ExtensionDictionary, OpenMode.ForRead) is not DBDictionary extDict) return false;
            if (!extDict.Contains(DictRecordKey)) return false;

            if (tr.GetObject(extDict.GetAt(DictRecordKey), OpenMode.ForRead) is not Xrecord xrec || xrec.Data == null)
                return false;

            foreach (TypedValue tv in xrec.Data)
            {
                if (tv.TypeCode == (int)DxfCode.Text && tv.Value is string json && !string.IsNullOrWhiteSpace(json))
                {
                    try
                    {
                        metadata = JsonSerializer.Deserialize<CadEntityMetadata>(json, JsonOptions);
                        return metadata != null;
                    }
                    catch (System.Exception swallowedException)
                    {
                        AutoCAD.Shared.Utils.ErrorLog.Write("XRecordMetadataHelper", swallowedException);
                        return false;
                    }
                }
            }

            return false;
        }

        public static List<TrackedEntityRecord> ScanModelSpaceMetadata(Database db, Transaction tr)
        {
            var list = new List<TrackedEntityRecord>();
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

            foreach (ObjectId id in ms)
            {
                if (TryReadMetadata(tr, id, out var meta) && meta != null)
                {
                    list.Add(new TrackedEntityRecord
                    {
                        ObjectId = id,
                        Handle = id.Handle.ToString(),
                        Metadata = meta
                    });
                }
            }

            return list;
        }

        private static void EnsureRegApp(Database db, Transaction tr, string appName)
        {
            var regTable = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (regTable.Has(appName)) return;

            regTable.UpgradeOpen();
            var rec = new RegAppTableRecord { Name = appName };
            regTable.Add(rec);
            tr.AddNewlyCreatedDBObject(rec, true);
        }
    }
}
