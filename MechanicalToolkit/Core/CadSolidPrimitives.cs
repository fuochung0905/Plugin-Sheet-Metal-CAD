using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    internal static class CadSolidPrimitives
    {
        public static Solid3d MakeBox(double dx, double dy, double dz, Point3d center)
        {
            var s = new Solid3d();
            s.CreateBox(Math.Max(0.1, dx), Math.Max(0.1, dy), Math.Max(0.1, dz));
            if (center != Point3d.Origin)
            {
                s.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
            }
            return s;
        }

        public static Solid3d MakeCylinder(double radius, double height, Point3d center, ExtrudeAxis axis = ExtrudeAxis.Z)
        {
            var s = new Solid3d();
            double r = Math.Max(0.1, radius);
            s.CreateFrustum(Math.Max(0.1, height), r, r, r);
            OrientZToAxis(s, axis);
            if (center != Point3d.Origin)
            {
                s.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
            }
            return s;
        }

        public static void OrientZToAxis(Entity ent, ExtrudeAxis axis)
        {
            switch (axis)
            {
                case ExtrudeAxis.X:
                    ent.TransformBy(Matrix3d.Rotation(Math.PI * 0.5, Vector3d.YAxis, Point3d.Origin));
                    break;
                case ExtrudeAxis.Y:
                    ent.TransformBy(Matrix3d.Rotation(-Math.PI * 0.5, Vector3d.XAxis, Point3d.Origin));
                    break;
            }
        }

        public static Solid3d? ExtrudePolyline(Polyline pline, double length)
        {
            var curves = new DBObjectCollection { pline };
            var regions = Region.CreateFromCurves(curves);
            if (regions.Count == 0) return null;

            var region = (Region)regions[0];
            var solid = new Solid3d();
            solid.Extrude(region, length, 0);
            for (int i = 0; i < regions.Count; i++)
            {
                regions[i].Dispose();
            }
            return solid;
        }

        public static void Unite(Solid3d target, Solid3d part)
        {
            try
            {
                target.BooleanOperation(BooleanOperationType.BoolUnite, part);
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("CadSolidPrimitives", swallowedException);
                part.Dispose();
            }
        }

        public static void Subtract(Solid3d target, Solid3d cutter)
        {
            try
            {
                target.BooleanOperation(BooleanOperationType.BoolSubtract, cutter);
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("CadSolidPrimitives", swallowedException);
                cutter.Dispose();
            }
        }

        public static ObjectId SavePart<TParams>(
            Database db,
            Transaction tr,
            Entity entity,
            string layerName,
            short colorIndex,
            string entityType,
            string displayName,
            TParams parameters,
            string groupTag = "")
        {
            LayerHelper.EnsureLayer(db, tr, layerName, colorIndex);
            entity.Layer = layerName;
            var id = db.AppendToModelSpace(tr, entity);
            XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, entityType, displayName, layerName, parameters, groupTag);
            return id;
        }

        public static ObjectId SavePartWithContext<TParams>(
            Database db,
            Transaction tr,
            Entity entity,
            string layerName,
            short colorIndex,
            string entityType,
            string displayName,
            TParams parameters,
            MechanicalPartMeta contextMeta,
            string groupTag = "")
        {
            var id = SavePart(db, tr, entity, layerName, colorIndex, entityType, displayName, parameters, groupTag);
            MechanicalMetadataService.WritePartMeta(db, tr, id, contextMeta);
            return id;
        }
    }
}
