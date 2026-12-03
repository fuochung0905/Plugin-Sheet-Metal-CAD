using System;
using System.Collections.Generic;
using System.Text.Json;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;

namespace AutoCAD.Shared.Persistence
{
    public sealed class TrackedMechanicalPart
    {
        public ObjectId ObjectId { get; init; }
        public MechanicalPartMeta Meta { get; init; } = new();
    }

    public static class MechanicalMetadataService
    {
        public const string MechMetaKey = "MASTER_CAD_MECH_META";

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = false
        };

        // Chỉ mục PartId → ObjectId theo từng bản vẽ (tìm cha nhanh khi ghi dấu đồng bộ)
        private sealed class PartIndex
        {
            public readonly Dictionary<string, ObjectId> EntityByPartId = new(StringComparer.Ordinal);
            public DateTime LastFullScanUtc = DateTime.MinValue;
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Database, PartIndex> PartIndexes = new();

        /// <summary>
        /// Ghi metadata. Đồng thời ghi dấu đồng bộ với cha (ParentFrameAtSync/OwnFrameAtSync) khi:
        /// <paramref name="resyncParent"/> = true (lệnh vừa đặt/căn chỉnh chi tiết theo cha), chưa có dấu, hoặc chi tiết đang khớp cha.
        /// Chi tiết đang lệch cha (cần cập nhật) giữ dấu cũ để PART_UPDATE tính được độ dời.
        /// </summary>
        public static void WritePartMeta(Database db, Transaction tr, ObjectId entityId, MechanicalPartMeta meta, bool resyncParent = false)
        {
            if (entityId.IsNull || entityId.IsErased || meta == null) return;
            if (tr.GetObject(entityId, OpenMode.ForRead) is not Entity ent) return;

            NormalizeBeforeWrite(meta);
            var (geometryFrame, geometrySize) = ComputeGeometryFrame(ent);
            meta.GeometryFrame = geometryFrame.ToArray();
            meta.GeometrySize = new[] { geometrySize.X, geometrySize.Y, geometrySize.Z };
            CaptureParentSync(db, tr, meta, meta.GeometryFrame, resyncParent);
            PartIndexes.GetOrCreateValue(db).EntityByPartId[meta.PartId] = entityId;

            if (ent.ExtensionDictionary.IsNull)
            {
                ent.UpgradeOpen();
                ent.CreateExtensionDictionary();
            }

            var extDict = (DBDictionary)tr.GetObject(ent.ExtensionDictionary, OpenMode.ForRead);
            string json = JsonSerializer.Serialize(meta, JsonOptions);

            if (extDict.Contains(MechMetaKey))
            {
                var existing = (Xrecord)tr.GetObject(extDict.GetAt(MechMetaKey), OpenMode.ForWrite);
                existing.Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json));
            }
            else
            {
                extDict.UpgradeOpen();
                var xrec = new Xrecord
                {
                    Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, json))
                };
                extDict.SetAt(MechMetaKey, xrec);
                tr.AddNewlyCreatedDBObject(xrec, true);
            }
        }

        private static void CaptureParentSync(Database db, Transaction tr, MechanicalPartMeta meta, double[] ownFrame, bool resyncParent)
        {
            if (string.IsNullOrEmpty(meta.ParentId) || meta.ParentId == meta.PartId)
            {
                meta.ParentFrameAtSync = Array.Empty<double>();
                meta.ParentSizeAtSync = Array.Empty<double>();
                meta.OwnFrameAtSync = Array.Empty<double>();
                return;
            }
            var parentId = FindPartEntity(db, tr, meta.ParentId);
            if (parentId.IsNull || tr.GetObject(parentId, OpenMode.ForRead) is not Entity parentEntity) return;

            var (parentFrame, parentSize) = ComputeGeometryFrame(parentEntity);
            double[] parentFrameValues = parentFrame.ToArray();
            double[] parentSizeValues = { parentSize.X, parentSize.Y, parentSize.Z };
            bool hasSync = PartSyncEvaluator.IsMatrix(meta.ParentFrameAtSync) && PartSyncEvaluator.IsMatrix(meta.OwnFrameAtSync);
            bool stillInSync = !hasSync || PartSyncEvaluator.Evaluate(parentFrameValues, parentSizeValues,
                meta.ParentFrameAtSync, meta.ParentSizeAtSync, ownFrame, meta.OwnFrameAtSync) == null;
            if (!resyncParent && !stillInSync) return;

            meta.ParentFrameAtSync = parentFrameValues;
            meta.ParentSizeAtSync = parentSizeValues;
            meta.OwnFrameAtSync = (double[])ownFrame.Clone();
        }

        /// <summary>Tìm entity mang PartId (chỉ mục trong bộ nhớ; thiếu thì quét lại bản vẽ, tối đa 1 lần / 5 giây).</summary>
        public static ObjectId FindPartEntity(Database db, Transaction tr, string partId)
        {
            if (string.IsNullOrEmpty(partId)) return ObjectId.Null;
            var index = PartIndexes.GetOrCreateValue(db);
            if (index.EntityByPartId.TryGetValue(partId, out var cachedId) && !cachedId.IsNull && !cachedId.IsErased && cachedId.Database == db)
                return cachedId;
            if ((DateTime.UtcNow - index.LastFullScanUtc).TotalSeconds < 5) return ObjectId.Null;

            index.EntityByPartId.Clear();
            foreach (var part in ScanAllPartMeta(db, tr))
                if (!string.IsNullOrEmpty(part.Meta.PartId)) index.EntityByPartId[part.Meta.PartId] = part.ObjectId;
            index.LastFullScanUtc = DateTime.UtcNow;
            return index.EntityByPartId.TryGetValue(partId, out var foundId) ? foundId : ObjectId.Null;
        }

        /// <summary>
        /// Dấu vị trí của entity: BlockReference → BlockTransform; Circle → hệ trục tại tâm theo pháp tuyến;
        /// entity khác → phép dời tới tâm hộp bao (không chứa góc xoay). Kèm kích thước hộp bao.
        /// </summary>
        public static (Matrix3d Frame, Vector3d Size) ComputeGeometryFrame(Entity entity)
        {
            var size = new Vector3d();
            Point3d center = Point3d.Origin;
            try
            {
                var extents = entity.GeometricExtents;
                size = extents.MaxPoint - extents.MinPoint;
                center = extents.MinPoint + size * 0.5;
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("MechanicalMetadataService", swallowedException);
            }

            switch (entity)
            {
                case BlockReference reference:
                    return (reference.BlockTransform, size);
                case Circle circle:
                {
                    var zAxis = circle.Normal.GetNormal();
                    var xAxis = zAxis.GetPerpendicularVector().GetNormal();
                    var yAxis = zAxis.CrossProduct(xAxis).GetNormal();
                    return (Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis,
                        circle.Center, xAxis, yAxis, zAxis), size);
                }
                default:
                    return (Matrix3d.Displacement(center.GetAsVector()), size);
            }
        }

        /// <summary>Đọc - sửa - ghi metadata trong một bước. Trả về false nếu entity chưa có metadata.</summary>
        public static bool UpdatePartMeta(Database db, Transaction tr, ObjectId entityId, Action<MechanicalPartMeta> mutate, bool resyncParent = false)
        {
            if (!TryReadPartMeta(tr, entityId, out var meta) || meta == null) return false;
            mutate(meta);
            WritePartMeta(db, tr, entityId, meta, resyncParent);
            return true;
        }
        public static MechanicalPartMeta CreateMeta(
            string category,
            string spec,
            string material,
            MechanicalPartMeta? parent = null,
            string? ownAssemblyId = null,
            string? module = null,
            string? role = null,
            string? standard = null)
        {
            var meta = new MechanicalPartMeta
            {
                Category = category ?? string.Empty,
                Spec = spec ?? string.Empty,
                Material = string.IsNullOrWhiteSpace(material) ? "Tiêu chuẩn" : material,
                Module = module ?? string.Empty,
                Role = role ?? string.Empty,
                Standard = standard ?? string.Empty
            };
            PartHierarchy.Inherit(meta, parent, ownAssemblyId);
            return meta;
        }

        private static void NormalizeBeforeWrite(MechanicalPartMeta meta)
        {
            if (string.IsNullOrWhiteSpace(meta.PartId))
                meta.PartId = Guid.NewGuid().ToString("N");
            if (string.IsNullOrEmpty(meta.Module))
                meta.Module = MechModule.FromCategory(meta.Category);
            if (string.IsNullOrEmpty(meta.Role))
                meta.Role = PartRole.FromCategory(meta.Category);
            if (string.IsNullOrEmpty(meta.CommandName))
                meta.CommandName = TryGetActiveCommandName();
            if (meta.DensityKgM3 <= 0)
            {
                var mat = MechanicalStandardsCatalog.FindMaterial(meta.Material);
                if (mat != null) meta.DensityKgM3 = mat.DensityKgM3;
            }
            if (meta.Qty <= 0) meta.Qty = 1;
            if (string.IsNullOrEmpty(meta.RootAssemblyId) && !string.IsNullOrEmpty(meta.AssemblyId))
                meta.RootAssemblyId = meta.AssemblyId;
            meta.SchemaVersion = Math.Max(meta.SchemaVersion, 2);
            meta.ModifiedUtc = DateTime.UtcNow;
        }

        private static string TryGetActiveCommandName()
        {
            try
            {
                string cmds = Application.DocumentManager.MdiActiveDocument?.CommandInProgress ?? string.Empty;
                int idx = cmds.IndexOfAny(new[] { '\'', ' ' });
                return (idx > 0 ? cmds.Substring(0, idx) : cmds).Trim();
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("MechanicalMetadataService", swallowedException);
                return string.Empty;
            }
        }

        public static bool TryReadPartMeta(Transaction tr, ObjectId entityId, out MechanicalPartMeta? meta)
        {
            meta = null;
            if (entityId.IsNull || entityId.IsErased) return false;
            if (tr.GetObject(entityId, OpenMode.ForRead) is not Entity ent) return false;
            if (ent.ExtensionDictionary.IsNull) return false;
            if (tr.GetObject(ent.ExtensionDictionary, OpenMode.ForRead) is not DBDictionary extDict) return false;

            if (extDict.Contains(MechMetaKey))
            {
                if (tr.GetObject(extDict.GetAt(MechMetaKey), OpenMode.ForRead) is Xrecord xrec && xrec.Data != null)
                {
                    foreach (TypedValue tv in xrec.Data)
                    {
                        if (tv.TypeCode == (int)DxfCode.Text && tv.Value is string json && !string.IsNullOrWhiteSpace(json))
                        {
                            try
                            {
                                meta = JsonSerializer.Deserialize<MechanicalPartMeta>(json, JsonOptions);
                                if (meta != null) return true;
                            }
                            catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("MechanicalMetadataService", swallowedException); }
                        }
                    }
                }
            }
            if (XRecordMetadataHelper.TryReadMetadata(tr, entityId, out var legacy) && legacy != null)
            {
                meta = InferFromLegacy(legacy, ent);
                return true;
            }

            return false;
        }

        public static bool TryReadPartMetaIncludingErased(Transaction tr, ObjectId entityId, out MechanicalPartMeta? meta)
        {
            meta = null;
            if (entityId.IsNull) return false;
            if (!entityId.IsErased) return TryReadPartMeta(tr, entityId, out meta);
            try
            {
                if (tr.GetObject(entityId, OpenMode.ForRead, true) is not Entity ent || ent.ExtensionDictionary.IsNull) return false;
                if (tr.GetObject(ent.ExtensionDictionary, OpenMode.ForRead, true) is not DBDictionary extDict) return false;
                if (!extDict.Contains(MechMetaKey)) return false;
                if (tr.GetObject(extDict.GetAt(MechMetaKey), OpenMode.ForRead, true) is not Xrecord xrec || xrec.Data == null) return false;
                foreach (TypedValue tv in xrec.Data)
                {
                    if (tv.TypeCode == (int)DxfCode.Text && tv.Value is string json && !string.IsNullOrWhiteSpace(json))
                    {
                        meta = JsonSerializer.Deserialize<MechanicalPartMeta>(json, JsonOptions);
                        return meta != null;
                    }
                }
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("MechanicalMetadataService", swallowedException);
            }
            return false;
        }

        public static List<TrackedMechanicalPart> ScanAllPartMeta(Database db, Transaction tr)
        {
            var list = new List<TrackedMechanicalPart>();
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

            foreach (ObjectId id in ms)
            {
                if (TryReadPartMeta(tr, id, out var meta) && meta != null)
                {
                    list.Add(new TrackedMechanicalPart { ObjectId = id, Meta = meta });
                }
            }
            return list;
        }

        public static bool PromptOptionalParent(
            Editor ed,
            Transaction tr,
            string promptMsg,
            out ObjectId parentId,
            out MechanicalPartMeta? parentMeta)
        {
            parentId = ObjectId.Null;
            parentMeta = null;

            var opts = new PromptEntityOptions(promptMsg)
            {
                AllowNone = true
            };
            var res = ed.GetEntity(opts);
            if (res.Status != PromptStatus.OK) return false;

            parentId = res.ObjectId;
            return TryReadPartMeta(tr, parentId, out parentMeta) && parentMeta != null;
        }

        public static Point3d GetAxisOrigin(MechanicalPartMeta meta) =>
            new(meta.AxisOriginX, meta.AxisOriginY, meta.AxisOriginZ);

        public static Vector3d GetAxisDir(MechanicalPartMeta meta)
        {
            var v = new Vector3d(meta.AxisDirX, meta.AxisDirY, meta.AxisDirZ);
            return v.Length > 1e-6 ? v.GetNormal() : Vector3d.XAxis;
        }

        public static Point3d GetAxisEndPoint(MechanicalPartMeta meta) =>
            GetAxisOrigin(meta) + GetAxisDir(meta) * meta.LengthMm;

        public static Point3d ProjectPointOntoAxis(Point3d pt, MechanicalPartMeta meta)
        {
            var origin = GetAxisOrigin(meta);
            var dir = GetAxisDir(meta);
            double t = (pt - origin).DotProduct(dir);
            return origin + dir * t;
        }

        private static MechanicalPartMeta InferFromLegacy(CadEntityMetadata legacy, Entity ent)
        {
            Point3d origin = Point3d.Origin;
            double len = 0;
            try
            {
                var ext = ent.GeometricExtents;
                origin = new Point3d(
                    (ext.MinPoint.X + ext.MaxPoint.X) * 0.5,
                    (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5,
                    (ext.MinPoint.Z + ext.MaxPoint.Z) * 0.5);
                len = Math.Max(ext.MaxPoint.X - ext.MinPoint.X, Math.Max(ext.MaxPoint.Y - ext.MinPoint.Y, ext.MaxPoint.Z - ext.MinPoint.Z));
            }
            catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("MechanicalMetadataService", swallowedException); }

            return new MechanicalPartMeta
            {
                PartId = legacy.Id,
                Category = legacy.EntityType,
                Spec = legacy.DisplayName,
                Material = ResolveDefaultMaterial(legacy.Layer, legacy.EntityType),
                LengthMm = len,
                AxisOriginX = origin.X,
                AxisOriginY = origin.Y,
                AxisOriginZ = origin.Z,
                AxisDirX = 1.0,
                AxisDirY = 0.0,
                AxisDirZ = 0.0
            };
        }

        public static string ResolveDefaultMaterial(string layer, string entityType)
        {
            if (entityType.Contains("Alu", StringComparison.OrdinalIgnoreCase)) return "Nhôm 6063-T5";
            if (entityType.Contains("Belt", StringComparison.OrdinalIgnoreCase)) return "PVC / Cao su";
            if (entityType.Contains("Window", StringComparison.OrdinalIgnoreCase)) return "Polycarbonate / Mica";
            if (layer.Contains("STEEL") || entityType.Contains("Steel", StringComparison.OrdinalIgnoreCase)) return "Thép SS400";
            if (layer.Contains("FRAME")) return "Nhôm 6063-T5 / SS400";
            if (layer.Contains("FASTENER")) return "Thép 8.8 / Inox 304";
            if (layer.Contains("PIPE") || layer.Contains("PIPING")) return "Thép A106B / Inox";
            if (layer.Contains("PNEUMATIC")) return "Hợp kim nhôm";
            return "Thép chế tạo";
        }
    }
}
