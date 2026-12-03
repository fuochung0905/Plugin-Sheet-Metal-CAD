using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace Cad.Host.AutoCAD
{
    /// <summary>Transaction trên một Database AutoCAD. Mặc định ghi vào Model Space;
    /// CurrentSpace ghi vào không gian hiện hành (Model hoặc Layout).</summary>
    internal sealed class AutoCadTransaction : SpaceWriter, ICadTransaction
    {
        private const int DocumentDataChunkLength = 2000;
        private readonly IDisposable? _ownedLock;
        private readonly bool _readOnly;
        private bool _committed;
        private SpaceWriter? _currentSpaceWriter;

        public AutoCadTransaction(Database database, bool readOnly = false, IDisposable? ownedLock = null)
            : base(database,
                   readOnly ? database.TransactionManager.StartOpenCloseTransaction() : database.TransactionManager.StartTransaction(),
                   () => SymbolUtilityServices.GetBlockModelSpaceId(database),
                   BlockTableRecord.ModelSpace)
        {
            _readOnly = readOnly;
            _ownedLock = ownedLock;
        }

        public void Commit()
        {
            Transaction.Commit();
            _committed = true;
        }

        public void Dispose()
        {
            try
            {
                if (!_committed && _readOnly) Transaction.Commit();   // OpenClose: commit để đóng nhanh, không có thay đổi
            }
            catch { }
            Transaction.Dispose();
            _ownedLock?.Dispose();
        }

        public IEntityWriter CurrentSpace =>
            _currentSpaceWriter ??= new SpaceWriter(Database, Transaction, () => Database.CurrentSpaceId, "*Current");

        public bool IsModelSpaceCurrent => Database.CurrentSpaceId == SymbolUtilityServices.GetBlockModelSpaceId(Database);

        // ================= Đọc =================

        private IEnumerable<CadEntityId> EntitiesOf(ObjectId spaceId)
        {
            var space = (BlockTableRecord)Transaction.GetObject(spaceId, OpenMode.ForRead);
            foreach (ObjectId id in space)
                if (!id.IsErased) yield return id.ToHost();
        }

        public IEnumerable<CadEntityId> ModelSpaceEntities() => EntitiesOf(SymbolUtilityServices.GetBlockModelSpaceId(Database)).ToList();
        public IEnumerable<CadEntityId> CurrentSpaceEntities() => EntitiesOf(Database.CurrentSpaceId).ToList();

        private Entity? OpenEntity(CadEntityId id, OpenMode mode)
        {
            var objectId = id.ToAcad();
            if (objectId.IsNull || objectId.IsErased || objectId.Database != Database) return null;
            return Transaction.GetObject(objectId, mode, false, true) as Entity;
        }

        private Entity RequireEntity(CadEntityId id, OpenMode mode) =>
            OpenEntity(id, mode) ?? throw new CadOperationException($"Không mở được đối tượng {id}.");

        public EntityInfo GetInfo(CadEntityId id) => EntityInfoBuilder.Build(RequireEntity(id, OpenMode.ForRead), id, Transaction);

        public bool Exists(CadEntityId id)
        {
            var objectId = id.ToAcad();
            return !objectId.IsNull && !objectId.IsErased && objectId.IsValid && objectId.Database == Database;
        }

        public Extents3? GetBounds(CadEntityId id)
        {
            var entity = OpenEntity(id, OpenMode.ForRead);
            if (entity == null) return null;
            try { return entity.GeometricExtents.ToHost(); } catch { return null; }
        }

        public CadEntityId FindByHandle(long handle)
        {
            try
            {
                if (Database.TryGetObjectId(new Handle(handle), out ObjectId id) && !id.IsErased) return id.ToHost();
            }
            catch { }
            return CadEntityId.Null;
        }

        public IReadOnlyList<EntityInfo> Explode(CadEntityId id)
        {
            var entity = RequireEntity(id, OpenMode.ForRead);
            var pieces = new DBObjectCollection();
            entity.Explode(pieces);
            var entities = pieces.Cast<DBObject>().OfType<Entity>().ToList();
            try { return EntityInfoBuilder.BuildTransient(entities); }
            finally { foreach (DBObject piece in pieces) piece.Dispose(); }
        }

        // ================= Sửa =================

        public void Transform(CadEntityId id, Matrix4 transform) => RequireEntity(id, OpenMode.ForWrite).TransformBy(transform.ToAcad());

        public void Erase(CadEntityId id)
        {
            var entity = OpenEntity(id, OpenMode.ForWrite);
            if (entity != null && !entity.IsErased) entity.Erase();
        }

        public void SetStyle(CadEntityId id, EntityStyle style) => Conversions.ApplyStyle(RequireEntity(id, OpenMode.ForWrite), style);

        public IReadOnlyDictionary<CadEntityId, CadEntityId> DeepClone(IReadOnlyList<CadEntityId> ids)
        {
            var result = new Dictionary<CadEntityId, CadEntityId>();
            var sourceIds = ids.Select(id => id.ToAcad()).Where(id => !id.IsNull && !id.IsErased).ToArray();
            if (sourceIds.Length == 0) return result;

            var ownerId = ((Entity)Transaction.GetObject(sourceIds[0], OpenMode.ForRead)).OwnerId;
            var mapping = new IdMapping();
            Database.DeepCloneObjects(new ObjectIdCollection(sourceIds), ownerId, mapping, false);
            foreach (var sourceId in sourceIds)
            {
                if (!mapping.Contains(sourceId)) continue;
                var pair = mapping[sourceId];
                if (pair.IsCloned && pair.IsPrimary) result[sourceId.ToHost()] = pair.Value.ToHost();
            }
            return result;
        }

        public CadEntityId GroupIntoBlock(IReadOnlyList<CadEntityId> ids, string blockName, Point3 basePoint)
        {
            var sourceIds = ids.Select(id => id.ToAcad()).Where(id => !id.IsNull && !id.IsErased).ToArray();
            if (sourceIds.Length == 0) throw new CadOperationException("Không có đối tượng để gom block.");

            var blockTable = (BlockTable)Transaction.GetObject(Database.BlockTableId, OpenMode.ForWrite);
            if (blockTable.Has(blockName)) throw new CadOperationException($"Block '{blockName}' đã tồn tại.");
            var ownerId = ((Entity)Transaction.GetObject(sourceIds[0], OpenMode.ForRead)).OwnerId;

            var record = new BlockTableRecord { Name = blockName, Origin = basePoint.ToAcad() };
            var recordId = blockTable.Add(record);
            Transaction.AddNewlyCreatedDBObject(record, true);

            Database.DeepCloneObjects(new ObjectIdCollection(sourceIds), recordId, new IdMapping(), false);
            foreach (var sourceId in sourceIds) ((Entity)Transaction.GetObject(sourceId, OpenMode.ForWrite)).Erase();

            var reference = new BlockReference(basePoint.ToAcad(), recordId);
            var owner = (BlockTableRecord)Transaction.GetObject(ownerId, OpenMode.ForWrite);
            var referenceId = owner.AppendEntity(reference);
            Transaction.AddNewlyCreatedDBObject(reference, true);
            return referenceId.ToHost();
        }

        // ================= Block & layer =================

        public bool HasBlock(string name) => ((BlockTable)Transaction.GetObject(Database.BlockTableId, OpenMode.ForRead)).Has(name);

        public void DefineBlock(string name, Action<IBlockBuilder> build, string description = "")
        {
            var blockTable = (BlockTable)Transaction.GetObject(Database.BlockTableId, OpenMode.ForRead);
            ObjectId recordId;
            if (blockTable.Has(name))
            {
                recordId = blockTable[name];
                var existing = (BlockTableRecord)Transaction.GetObject(recordId, OpenMode.ForWrite);
                foreach (ObjectId entityId in existing)
                    if (!entityId.IsErased) Transaction.GetObject(entityId, OpenMode.ForWrite).Erase();
                if (!string.IsNullOrEmpty(description)) existing.Comments = description;
            }
            else
            {
                blockTable.UpgradeOpen();
                var record = new BlockTableRecord { Name = name, Origin = Point3d.Origin, Comments = description };
                recordId = blockTable.Add(record);
                Transaction.AddNewlyCreatedDBObject(record, true);
            }
            build(new SpaceWriter(Database, Transaction, () => recordId, name));
        }

        public IEnumerable<CadEntityId> BlockContents(string name)
        {
            var blockTable = (BlockTable)Transaction.GetObject(Database.BlockTableId, OpenMode.ForRead);
            if (!blockTable.Has(name)) return Array.Empty<CadEntityId>();
            return EntitiesOf(blockTable[name]).ToList();
        }

        public void EnsureLayer(LayerDefinition layer)
        {
            var layerTable = (LayerTable)Transaction.GetObject(Database.LayerTableId, OpenMode.ForRead);
            if (layerTable.Has(layer.Name)) return;
            layerTable.UpgradeOpen();
            var record = new LayerTableRecord
            {
                Name = layer.Name,
                Color = Color.FromColorIndex(ColorMethod.ByAci, (short)layer.ColorIndex),
                IsPlottable = layer.Plottable
            };
            if (!string.IsNullOrEmpty(layer.Description)) record.Description = layer.Description;
            if (layer.LineWeight.HasValue) record.LineWeight = (LineWeight)layer.LineWeight.Value;
            if (!string.IsNullOrEmpty(layer.Linetype))
            {
                string linetype = LoadLinetype(layer.Linetype!);
                var linetypeTable = (LinetypeTable)Transaction.GetObject(Database.LinetypeTableId, OpenMode.ForRead);
                if (linetypeTable.Has(linetype)) record.LinetypeObjectId = linetypeTable[linetype];
            }
            layerTable.Add(record);
            Transaction.AddNewlyCreatedDBObject(record, true);
        }

        public void EnsureLayer(string name, int colorIndex) => EnsureLayer(new LayerDefinition { Name = name, ColorIndex = colorIndex });

        public string LoadLinetype(string name)
        {
            var linetypeTable = (LinetypeTable)Transaction.GetObject(Database.LinetypeTableId, OpenMode.ForRead);
            if (linetypeTable.Has(name)) return name;
            foreach (var file in new[] { "acadiso.lin", "acad.lin" })
            {
                try
                {
                    Database.LoadLineTypeFile(name, file);
                    if (linetypeTable.Has(name)) return name;
                }
                catch { }
            }
            return "Continuous";
        }

        public IReadOnlyList<LayerDefinition> GetLayers()
        {
            var layers = new List<LayerDefinition>();
            var layerTable = (LayerTable)Transaction.GetObject(Database.LayerTableId, OpenMode.ForRead);
            foreach (ObjectId layerId in layerTable)
            {
                if (Transaction.GetObject(layerId, OpenMode.ForRead) is not LayerTableRecord record) continue;
                string linetype = string.Empty;
                try { linetype = ((LinetypeTableRecord)Transaction.GetObject(record.LinetypeObjectId, OpenMode.ForRead)).Name; } catch { }
                layers.Add(new LayerDefinition
                {
                    Name = record.Name,
                    ColorIndex = record.Color.ColorIndex,
                    Linetype = linetype,
                    LineWeight = (int)record.LineWeight,
                    Plottable = record.IsPlottable,
                    Description = record.Description ?? string.Empty
                });
            }
            return layers;
        }

        // ================= Dữ liệu đính kèm =================

        private DBDictionary? ExtensionDictionaryOf(Entity entity, bool create)
        {
            if (entity.ExtensionDictionary.IsNull)
            {
                if (!create) return null;
                if (!entity.IsWriteEnabled) entity.UpgradeOpen();
                entity.CreateExtensionDictionary();
            }
            return (DBDictionary)Transaction.GetObject(entity.ExtensionDictionary, create ? OpenMode.ForWrite : OpenMode.ForRead);
        }

        private static string ConcatenateText(ResultBuffer? data)
        {
            if (data == null) return string.Empty;
            var builder = new StringBuilder();
            foreach (TypedValue value in data)
                if (value.Value is string text) builder.Append(text);
            return builder.ToString();
        }

        public string? ReadEntityData(CadEntityId id, string key)
        {
            var entity = OpenEntity(id, OpenMode.ForRead);
            if (entity == null) return null;
            var dictionary = ExtensionDictionaryOf(entity, false);
            if (dictionary == null || !dictionary.Contains(key)) return null;
            if (Transaction.GetObject(dictionary.GetAt(key), OpenMode.ForRead) is not Xrecord record) return null;
            string text = ConcatenateText(record.Data);
            return text.Length == 0 ? null : text;
        }

        /// <summary>Ghi một TypedValue Text duy nhất — giữ tương thích định dạng cũ (MASTER_CAD_META, MASTER_CAD_MECH_META).</summary>
        public void WriteEntityData(CadEntityId id, string key, string value)
        {
            var entity = RequireEntity(id, OpenMode.ForWrite);
            var dictionary = ExtensionDictionaryOf(entity, true)!;
            var data = new ResultBuffer(new TypedValue((int)DxfCode.Text, value));
            if (dictionary.Contains(key))
            {
                var record = (Xrecord)Transaction.GetObject(dictionary.GetAt(key), OpenMode.ForWrite);
                record.Data = data;
            }
            else
            {
                var record = new Xrecord { Data = data };
                dictionary.SetAt(key, record);
                Transaction.AddNewlyCreatedDBObject(record, true);
            }
        }

        public void RemoveEntityData(CadEntityId id, string key)
        {
            var entity = OpenEntity(id, OpenMode.ForRead);
            if (entity == null || entity.ExtensionDictionary.IsNull) return;
            var dictionary = (DBDictionary)Transaction.GetObject(entity.ExtensionDictionary, OpenMode.ForWrite);
            if (!dictionary.Contains(key)) return;
            var recordId = dictionary.GetAt(key);
            dictionary.Remove(key);
            Transaction.GetObject(recordId, OpenMode.ForWrite).Erase();
        }

        public IReadOnlyList<string> GetEntityDataKeys(CadEntityId id)
        {
            var entity = OpenEntity(id, OpenMode.ForRead);
            var dictionary = entity == null ? null : ExtensionDictionaryOf(entity, false);
            if (dictionary == null) return Array.Empty<string>();
            var keys = new List<string>();
            foreach (DBDictionaryEntry entry in dictionary) keys.Add(entry.Key);
            return keys;
        }

        public string? ReadEntityTag(CadEntityId id, string applicationName)
        {
            var entity = OpenEntity(id, OpenMode.ForRead);
            using var data = entity?.GetXDataForApplication(applicationName);
            if (data == null) return null;
            foreach (TypedValue value in data)
                if (value.TypeCode == (int)DxfCode.ExtendedDataAsciiString && value.Value is string text) return text;
            return null;
        }

        public void WriteEntityTag(CadEntityId id, string applicationName, string value)
        {
            var entity = RequireEntity(id, OpenMode.ForWrite);
            var regAppTable = (RegAppTable)Transaction.GetObject(Database.RegAppTableId, OpenMode.ForRead);
            if (!regAppTable.Has(applicationName))
            {
                regAppTable.UpgradeOpen();
                var record = new RegAppTableRecord { Name = applicationName };
                regAppTable.Add(record);
                Transaction.AddNewlyCreatedDBObject(record, true);
            }
            using var data = new ResultBuffer(
                new TypedValue((int)DxfCode.ExtendedDataRegAppName, applicationName),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, value));
            entity.XData = data;
        }

        public string? ReadDocumentData(string key)
        {
            var namedObjects = (DBDictionary)Transaction.GetObject(Database.NamedObjectsDictionaryId, OpenMode.ForRead);
            if (!namedObjects.Contains(key)) return null;
            if (Transaction.GetObject(namedObjects.GetAt(key), OpenMode.ForRead) is not Xrecord record) return null;
            string text = ConcatenateText(record.Data);
            return text.Length == 0 ? null : text;
        }

        /// <summary>Chia chuỗi dài thành nhiều TypedValue 2000 ký tự (giống DrawingJsonStore) — đọc thì nối lại.</summary>
        public void WriteDocumentData(string key, string value)
        {
            var data = new ResultBuffer();
            for (int start = 0; start < value.Length; start += DocumentDataChunkLength)
                data.Add(new TypedValue((int)DxfCode.Text, value.Substring(start, Math.Min(DocumentDataChunkLength, value.Length - start))));
            if (value.Length == 0) data.Add(new TypedValue((int)DxfCode.Text, string.Empty));

            var namedObjects = (DBDictionary)Transaction.GetObject(Database.NamedObjectsDictionaryId, OpenMode.ForRead);
            if (namedObjects.Contains(key))
            {
                var record = (Xrecord)Transaction.GetObject(namedObjects.GetAt(key), OpenMode.ForWrite);
                record.Data = data;
            }
            else
            {
                namedObjects.UpgradeOpen();
                var record = new Xrecord { Data = data };
                namedObjects.SetAt(key, record);
                Transaction.AddNewlyCreatedDBObject(record, true);
            }
        }

        // ================= Khối 3D =================

        public ICadSolid OpenSolid(CadEntityId id)
        {
            if (RequireEntity(id, OpenMode.ForRead) is not Solid3d solid)
                throw new CadOperationException($"Đối tượng {id} không phải khối 3D.");
            return new AutoCadSolid(solid, id);
        }

        public IReadOnlyList<ICadSolid> CollectSolidCopies(CadEntityId id)
        {
            var result = new List<ICadSolid>();
            var entity = OpenEntity(id, OpenMode.ForRead);
            if (entity != null) CollectSolids(entity, result, 0);
            return result;
        }

        private static void CollectSolids(Entity entity, List<ICadSolid> result, int depth)
        {
            if (entity is Solid3d solid)
            {
                result.Add(new AutoCadSolid((Solid3d)solid.Clone()));
                return;
            }
            if (entity is not BlockReference || depth > 8) return;
            var pieces = new DBObjectCollection();
            try { entity.Explode(pieces); } catch { return; }
            foreach (DBObject piece in pieces)
            {
                if (piece is Solid3d pieceSolid) { result.Add(new AutoCadSolid(pieceSolid)); continue; }
                if (piece is Entity pieceEntity) CollectSolids(pieceEntity, result, depth + 1);
                piece.Dispose();
            }
        }

        // ================= Xuất DXF =================

        public void ExportDxf(DxfExportRequest request)
        {
            var sourceIds = request.LayerOfEntity.Keys.Select(id => id.ToAcad()).Where(id => !id.IsNull && !id.IsErased).ToArray();
            using var targetDatabase = new Database(true, true);
            ObjectId targetModelSpaceId;
            using (var targetTransaction = targetDatabase.TransactionManager.StartTransaction())
            {
                var layerTable = (LayerTable)targetTransaction.GetObject(targetDatabase.LayerTableId, OpenMode.ForWrite);
                foreach (var (layerName, colorIndex) in request.TargetLayers)
                {
                    if (layerTable.Has(layerName)) continue;
                    var layer = new LayerTableRecord { Name = layerName, Color = Color.FromColorIndex(ColorMethod.ByAci, (short)colorIndex) };
                    if (request.NonPlottableLayers.Contains(layerName)) layer.IsPlottable = false;
                    layerTable.Add(layer);
                    targetTransaction.AddNewlyCreatedDBObject(layer, true);
                }
                targetModelSpaceId = SymbolUtilityServices.GetBlockModelSpaceId(targetDatabase);
                targetTransaction.Commit();
            }

            var mapping = new IdMapping();
            if (sourceIds.Length > 0)
                Database.WblockCloneObjects(new ObjectIdCollection(sourceIds), targetModelSpaceId, mapping, DuplicateRecordCloning.Ignore, false);

            using (var targetTransaction = targetDatabase.TransactionManager.StartTransaction())
            {
                var transform = request.Transform.ToAcad();
                bool applyTransform = !request.Transform.IsIdentity;
                foreach (var (sourceHostId, layerName) in request.LayerOfEntity)
                {
                    var sourceId = sourceHostId.ToAcad();
                    if (sourceId.IsNull || !mapping.Contains(sourceId)) continue;
                    var pair = mapping[sourceId];
                    if (!pair.IsCloned) continue;
                    var clonedEntity = (Entity)targetTransaction.GetObject(pair.Value, OpenMode.ForWrite);
                    if (!string.IsNullOrEmpty(layerName))
                    {
                        clonedEntity.Layer = layerName;
                        clonedEntity.ColorIndex = 256;
                        clonedEntity.Linetype = "ByLayer";
                    }
                    if (applyTransform) clonedEntity.TransformBy(transform);
                    if (request.StripEntityData && !clonedEntity.ExtensionDictionary.IsNull)
                    {
                        try { clonedEntity.ReleaseExtensionDictionary(); }
                        catch (Autodesk.AutoCAD.Runtime.Exception) { }
                    }
                }
                targetTransaction.Commit();
            }
            targetDatabase.DxfOut(request.FilePath, 16, Conversions.DxfVersion(request.Version));
        }
    }
}
