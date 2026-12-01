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

        public static void AttachMeta(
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
            string parentId = "")
        {
            if (id.IsNull || id.IsErased) return;
            var dir = axisDir.Length > 1e-6 ? axisDir.GetNormal() : Vector3d.XAxis;

            MechanicalMetadataService.WritePartMeta(db, tr, id, new MechanicalPartMeta
            {
                PartId = Guid.NewGuid().ToString("N"),
                Category = category,
                Spec = spec,
                Material = material,
                ParentId = parentId,
                LengthMm = lengthMm,
                DiameterMm = diameterMm,
                SectionSizeMm = sectionSizeMm,
                AxisOriginX = axisOrigin.X,
                AxisOriginY = axisOrigin.Y,
                AxisOriginZ = axisOrigin.Z,
                AxisDirX = dir.X,
                AxisDirY = dir.Y,
                AxisDirZ = dir.Z
            });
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
            string parentId = "")
        {
            foreach (var id in ids)
            {
                AttachMeta(db, tr, id, category, spec, material, axisOrigin, axisDir, lengthMm, diameterMm, sectionSizeMm, parentId);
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
                    catch
                    {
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
