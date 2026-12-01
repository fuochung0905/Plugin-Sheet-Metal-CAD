using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class PipingEngine
    {
        public static readonly Dictionary<string, PipeStandardSpec> StandardPipes = new()
        {
            { "DN25", new PipeStandardSpec { Name = "DN25 (1 inch)", OD = 33.4, WallThickness = 3.38 } },
            { "DN40", new PipeStandardSpec { Name = "DN40 (1.5 inch)", OD = 48.3, WallThickness = 3.68 } },
            { "DN50", new PipeStandardSpec { Name = "DN50 (2 inch)", OD = 60.3, WallThickness = 3.91 } },
            { "DN65", new PipeStandardSpec { Name = "DN65 (2.5 inch)", OD = 73.0, WallThickness = 5.16 } },
            { "DN80", new PipeStandardSpec { Name = "DN80 (3 inch)", OD = 88.9, WallThickness = 5.49 } },
            { "DN100", new PipeStandardSpec { Name = "DN100 (4 inch)", OD = 114.3, WallThickness = 6.02 } },
            { "DN150", new PipeStandardSpec { Name = "DN150 (6 inch)", OD = 168.3, WallThickness = 7.11 } },
            { "DN200", new PipeStandardSpec { Name = "DN200 (8 inch)", OD = 219.1, WallThickness = 8.18 } }
        };

        public static ObjectId GeneratePipeSegment(Database db, Transaction tr, string sizeCode, double length, Point3d startPt, bool is3D = true)
        {
            if (!StandardPipes.TryGetValue(sizeCode, out var spec))
                spec = StandardPipes["DN100"];

            LayerHelper.EnsureLayer(db, tr, "PIPING_PIPE", 4);
            LayerHelper.EnsureLayer(db, tr, "PIPING_CENTERLINE", 1);

            double Ro = spec.OD * 0.5;
            double Ri = Ro - spec.WallThickness;

            if (is3D)
            {
                var outer = new Solid3d();
                outer.CreateFrustum(length, Ro, Ro, Ro);
                var inner = new Solid3d();
                inner.CreateFrustum(length + 10.0, Ri, Ri, Ri);
                outer.BooleanOperation(BooleanOperationType.BoolSubtract, inner);

                var rot = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.YAxis, Point3d.Origin);
                var trans = Matrix3d.Displacement(new Vector3d(startPt.X + length * 0.5, startPt.Y, startPt.Z));
                outer.TransformBy(trans * rot);
                outer.Layer = "PIPING_PIPE";

                var id = db.AppendToModelSpace(tr, outer);
                db.AppendToModelSpace(tr, new Line(
                    new Point3d(startPt.X - 8, startPt.Y, startPt.Z),
                    new Point3d(startPt.X + length + 8, startPt.Y, startPt.Z)) { Layer = "PIPING_CENTERLINE" });
                XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, "Pipe3D", $"Ống {sizeCode} L={length:F0}", "PIPING_PIPE", spec);
                return id;
            }

            double x0 = startPt.X;
            double y0 = startPt.Y;
            double x1 = x0 + length;

            var top = new Line(new Point3d(x0, y0 + Ro, startPt.Z), new Point3d(x1, y0 + Ro, startPt.Z)) { Layer = "PIPING_PIPE" };
            var bot = new Line(new Point3d(x0, y0 - Ro, startPt.Z), new Point3d(x1, y0 - Ro, startPt.Z)) { Layer = "PIPING_PIPE" };
            db.AppendToModelSpace(tr, top);
            db.AppendToModelSpace(tr, bot);
            var clId = db.AppendToModelSpace(tr, new Line(new Point3d(x0 - 5, y0, startPt.Z), new Point3d(x1 + 5, y0, startPt.Z)) { Layer = "PIPING_CENTERLINE" });
            XRecordMetadataHelper.AttachMetadata(db, tr, clId, CadModuleKind.Mechanical, "Pipe2D", $"Ống 2D {sizeCode} L={length:F0}", "PIPING_CENTERLINE", spec);
            return clId;
        }

        public static ObjectId GenerateElbow90(
            Database db,
            Transaction tr,
            string sizeCode,
            Point3d cornerPt,
            bool is3D = true,
            double angleDeg = 90.0,
            double radiusFactor = 1.5)
        {
            if (!StandardPipes.TryGetValue(sizeCode, out var spec))
                spec = StandardPipes["DN100"];

            LayerHelper.EnsureLayer(db, tr, "PIPING_FITTINGS", 3);
            LayerHelper.EnsureLayer(db, tr, "PIPING_CENTERLINE", 1);

            double rCenter = spec.OD * Math.Max(1.0, radiusFactor);
            double Ro = spec.OD * 0.5;
            double Ri = Math.Max(1.0, Ro - spec.WallThickness);
            double angleRad = Math.Clamp(angleDeg, 15.0, 180.0) * Math.PI / 180.0;

            if (is3D)
            {
                // Revolving annular cross-section in XZ plane around Z axis sweeps a real hollow elbow in XY plane
                var outerCircle = new Circle(new Point3d(rCenter, 0, 0), Vector3d.YAxis, Ro);
                var innerCircle = new Circle(new Point3d(rCenter, 0, 0), Vector3d.YAxis, Ri);
                var outerRegs = Region.CreateFromCurves(new DBObjectCollection { outerCircle });
                var innerRegs = Region.CreateFromCurves(new DBObjectCollection { innerCircle });
                outerCircle.Dispose();
                innerCircle.Dispose();

                if (outerRegs.Count > 0)
                {
                    var elbowReg = (Region)outerRegs[0];
                    if (innerRegs.Count > 0)
                    {
                        var innerReg = (Region)innerRegs[0];
                        elbowReg.BooleanOperation(BooleanOperationType.BoolSubtract, innerReg);
                    }

                    var solid = new Solid3d();
                    solid.Revolve(elbowReg, Point3d.Origin, Vector3d.ZAxis, angleRad);
                    elbowReg.Dispose();
                    solid.TransformBy(Matrix3d.Displacement(cornerPt.GetAsVector()));
                    solid.Layer = "PIPING_FITTINGS";

                    var id = db.AppendToModelSpace(tr, solid);
                    db.AppendToModelSpace(tr, new Arc(cornerPt, rCenter, 0, angleRad) { Layer = "PIPING_CENTERLINE" });
                    XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, "Elbow3D", $"Co hàn {angleDeg:F0}° {sizeCode} R={radiusFactor:F1}D", "PIPING_FITTINGS", new { sizeCode, angleDeg, radiusFactor });
                    return id;
                }
            }

            db.AppendToModelSpace(tr, new Arc(cornerPt, rCenter + Ro, 0, angleRad) { Layer = "PIPING_FITTINGS" });
            db.AppendToModelSpace(tr, new Arc(cornerPt, rCenter - Ro, 0, angleRad) { Layer = "PIPING_FITTINGS" });
            db.AppendToModelSpace(tr, new Line(
                new Point3d(cornerPt.X + rCenter - Ro, cornerPt.Y, cornerPt.Z),
                new Point3d(cornerPt.X + rCenter + Ro, cornerPt.Y, cornerPt.Z)) { Layer = "PIPING_FITTINGS" });
            db.AppendToModelSpace(tr, new Line(
                new Point3d(cornerPt.X + (rCenter - Ro) * Math.Cos(angleRad), cornerPt.Y + (rCenter - Ro) * Math.Sin(angleRad), cornerPt.Z),
                new Point3d(cornerPt.X + (rCenter + Ro) * Math.Cos(angleRad), cornerPt.Y + (rCenter + Ro) * Math.Sin(angleRad), cornerPt.Z)) { Layer = "PIPING_FITTINGS" });

            var arcId = db.AppendToModelSpace(tr, new Arc(cornerPt, rCenter, 0, angleRad) { Layer = "PIPING_CENTERLINE" });
            XRecordMetadataHelper.AttachMetadata(db, tr, arcId, CadModuleKind.Mechanical, "Elbow2D", $"Co hàn 2D {angleDeg:F0}° {sizeCode}", "PIPING_CENTERLINE", new { sizeCode, angleDeg, radiusFactor });
            return arcId;
        }
    }
}
