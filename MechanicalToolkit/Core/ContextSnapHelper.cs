using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Common;

namespace MechanicalToolkit.Core
{
    internal enum TargetZAnchor
    {
        Center,
        Bottom,
        Top
    }

    internal static class ContextSnapHelper
    {
        public static MechanicalPartMeta? TryPickParent(Editor ed, Database db, string promptMsg)
        {
            using var tr = db.TransactionManager.StartTransaction();
            bool found = MechanicalMetadataService.PromptOptionalParent(ed, tr, promptMsg, out _, out var meta);
            tr.Commit();
            return found ? meta : null;
        }

        /// <summary>
        /// Ghi metadata cho một entity vừa sinh.
        /// - <paramref name="parentMeta"/>: cấu kiện cha (kế thừa ParentId/AssemblyId/RootAssemblyId).
        /// - <paramref name="parentId"/>: chỉ PartId cha (lệnh cũ) — AssemblyId sẽ được suy ra khi quét cây.
        /// - <paramref name="assemblyId"/>: mã cụm do lệnh tự sinh (vd FrameId) khi cấu kiện mở cụm mới.
        /// </summary>
        public static MechanicalPartMeta? AttachMeta(
            Database db,
            Transaction tr,
            ObjectId id,
            string category,
            string spec,
            string material,
            Point3d axisOrigin,
            Vector3d axisDir,
            double lengthMm = 0.0,
            double diameterMm = 0.0,
            double sectionSizeMm = 0.0,
            string parentId = "",
            MechanicalPartMeta? parentMeta = null,
            string? assemblyId = null,
            string? role = null,
            string? standard = null,
            double cutLengthMm = 0.0,
            double stationMm = 0.0,
            int qty = 1)
        {
            if (id.IsNull || id.IsErased) return null;
            var dir = axisDir.Length > 1e-6 ? axisDir.GetNormal() : Vector3d.XAxis;

            var meta = MechanicalMetadataService.CreateMeta(category, spec, material, parentMeta, assemblyId, role: role, standard: standard);
            if (parentMeta == null && !string.IsNullOrEmpty(parentId)) meta.ParentId = parentId;

            meta.LengthMm = lengthMm;
            meta.DiameterMm = diameterMm;
            meta.SectionSizeMm = sectionSizeMm;
            meta.CutLengthMm = cutLengthMm;
            meta.StationMm = stationMm;
            meta.Qty = qty <= 0 ? 1 : qty;
            meta.AxisOriginX = axisOrigin.X;
            meta.AxisOriginY = axisOrigin.Y;
            meta.AxisOriginZ = axisOrigin.Z;
            meta.AxisDirX = dir.X;
            meta.AxisDirY = dir.Y;
            meta.AxisDirZ = dir.Z;

            MechanicalMetadataService.WritePartMeta(db, tr, id, meta);
            return meta;
        }

        public static void AttachMetaToList(
            Database db,
            Transaction tr,
            IEnumerable<ObjectId> ids,
            string category,
            string spec,
            string material,
            Point3d axisOrigin,
            Vector3d axisDir,
            double lengthMm = 0.0,
            double diameterMm = 0.0,
            double sectionSizeMm = 0.0,
            string parentId = "",
            MechanicalPartMeta? parentMeta = null,
            string? assemblyId = null,
            string? role = null,
            string? standard = null)
        {
            foreach (var id in ids)
            {
                AttachMeta(db, tr, id, category, spec, material, axisOrigin, axisDir, lengthMm, diameterMm, sectionSizeMm,
                    parentId, parentMeta, assemblyId, role, standard);
            }
        }

        public static Vector3d AxisEnumToVector(Cad.Contracts.Mechanical.ExtrudeAxis axis) => axis switch
        {
            Cad.Contracts.Mechanical.ExtrudeAxis.Y => Vector3d.YAxis,
            Cad.Contracts.Mechanical.ExtrudeAxis.Z => Vector3d.ZAxis,
            _ => Vector3d.XAxis
        };

        /// <summary>
        /// Extracts deduplicated anchor points and parent metadata from a window/crossing selection
        /// of existing components (bolts, holes, feet, shafts, aluminum profiles, plates).
        /// </summary>
        public static List<(Point3d Point, MechanicalPartMeta? Meta)> ExtractTargetsFromSelection(
            Transaction tr,
            IEnumerable<ObjectId> selectedIds,
            bool useAxisEndPointsForProfiles = false,
            TargetZAnchor zAnchor = TargetZAnchor.Center)
        {
            var results = new List<(Point3d Point, MechanicalPartMeta? Meta)>();

            foreach (var id in selectedIds)
            {
                if (id.IsNull || id.IsErased) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is not Entity ent) continue;

                MechanicalMetadataService.TryReadPartMeta(tr, id, out var meta);

                if (useAxisEndPointsForProfiles && meta != null && meta.LengthMm > 1.0)
                {
                    var pStart = MechanicalMetadataService.GetAxisOrigin(meta);
                    var pEnd = MechanicalMetadataService.GetAxisEndPoint(meta);
                    AddUniqueTarget(results, pStart, meta);
                    AddUniqueTarget(results, pEnd, meta);
                    continue;
                }

                Point3d pt;
                if (ent is DBPoint dbPt)
                {
                    pt = dbPt.Position;
                }
                else if (ent is Circle circle)
                {
                    pt = circle.Center;
                }
                else
                {
                    try
                    {
                        var ext = ent.GeometricExtents;
                        double z = zAnchor switch
                        {
                            TargetZAnchor.Bottom => ext.MinPoint.Z,
                            TargetZAnchor.Top => ext.MaxPoint.Z,
                            _ => (ext.MinPoint.Z + ext.MaxPoint.Z) * 0.5
                        };
                        pt = new Point3d(
                            (ext.MinPoint.X + ext.MaxPoint.X) * 0.5,
                            (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5,
                            z);
                    }
                    catch (System.Exception swallowedException)
                    {
                        AutoCAD.Shared.Utils.ErrorLog.Write("ContextSnapHelper", swallowedException);
                        continue;
                    }
                }

                AddUniqueTarget(results, pt, meta);
            }

            return results;
        }

        private static void AddUniqueTarget(
            List<(Point3d Point, MechanicalPartMeta? Meta)> list,
            Point3d pt,
            MechanicalPartMeta? meta)
        {
            bool exists = false;
            foreach (var item in list)
            {
                if (item.Point.DistanceTo(pt) <= 2.0)
                {
                    exists = true;
                    break;
                }
            }
            if (!exists) list.Add((pt, meta));
        }
    }
}
