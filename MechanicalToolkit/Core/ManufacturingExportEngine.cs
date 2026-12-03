using System;
using System.IO;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;

namespace MechanicalToolkit.Core
{
    public static class ManufacturingExportEngine
    {
        public static string ExportCleanDxf(Database sourceDb, Transaction tr, ObjectIdCollection ids, string targetFolder, string baseName)
        {
            if (!Directory.Exists(targetFolder))
            {
                Directory.CreateDirectory(targetFolder);
            }

            string exportPath = Path.Combine(targetFolder, $"{baseName}_{DateTime.Now:yyyyMMdd_HHmmss}.dxf");

            // Create clean target database
            using var targetDb = new Database(true, true);
            using (var targetTr = targetDb.TransactionManager.StartTransaction())
            {
                var mapping = new IdMapping();
                sourceDb.Wblock(targetDb, ids, Point3d.Origin, DuplicateRecordCloning.Replace);
                targetTr.Commit();
            }

            // Export to DXF (version 2018/2025 compatible)
            targetDb.DxfOut(exportPath, 16, true);
            return exportPath;
        }

        public static int DeepPurgeDrawing(Database db, Transaction tr)
        {
            int purgedCount = 0;
            ObjectIdCollection idsToPurge = new ObjectIdCollection();

            // Collect purgeable blocks
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var blockIds = new ObjectIdCollection();
            foreach (var bId in bt) blockIds.Add(bId);
            db.Purge(blockIds);
            foreach (ObjectId id in blockIds) idsToPurge.Add(id);

            // Collect purgeable layers
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var layerIds = new ObjectIdCollection();
            foreach (var lId in lt)
            {
                if (lId != db.Clayer && lId != lt["0"]) layerIds.Add(lId);
            }
            db.Purge(layerIds);
            foreach (ObjectId id in layerIds) idsToPurge.Add(id);

            // Erase all unreferenced items
            foreach (ObjectId id in idsToPurge)
            {
                try
                {
                    var obj = tr.GetObject(id, OpenMode.ForWrite);
                    obj.Erase();
                    purgedCount++;
                }
                catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ManufacturingExportEngine", swallowedException); }
            }

            return purgedCount;
        }
    }
}
