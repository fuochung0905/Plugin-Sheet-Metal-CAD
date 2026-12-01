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
            { "DN50", new PipeStandardSpec { Name = "DN50 (2 inch)", OD = 60.3, WallThickness = 3.91 } },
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
                XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, "Pipe3D", $"Ống {sizeCode} L={length:F0}", "PIPING_PIPE", spec);
                return id;
            }
            else
            {
                double x0 = startPt.X;
                double y0 = startPt.Y;
                double x1 = x0 + length;

                db.AppendToModelSpace(tr, new Line(new Point3d(x0, y0 + Ro, startPt.Z), new Point3d(x1, y0 + Ro, startPt.Z)) { Layer = "PIPING_PIPE" });
                db.AppendToModelSpace(tr, new Line(new Point3d(x0, y0 - Ro, startPt.Z), new Point3d(x1, y0 - Ro, startPt.Z)) { Layer = "PIPING_PIPE" });
                return db.AppendToModelSpace(tr, new Line(new Point3d(x0 - 5, y0, startPt.Z), new Point3d(x1 + 5, y0, startPt.Z)) { Layer = "PIPING_CENTERLINE" });
            }
        }

        public static ObjectId GenerateElbow90(Database db, Transaction tr, string sizeCode, Point3d cornerPt, bool is3D = true)
        {
            if (!StandardPipes.TryGetValue(sizeCode, out var spec))
                spec = StandardPipes["DN100"];

            LayerHelper.EnsureLayer(db, tr, "PIPING_FITTINGS", 3);

            double rCenter = spec.OD * 1.5;
            double Ro = spec.OD * 0.5;

            db.AppendToModelSpace(tr, new Arc(cornerPt, rCenter + Ro, 0, Math.PI * 0.5) { Layer = "PIPING_FITTINGS" });
            db.AppendToModelSpace(tr, new Arc(cornerPt, rCenter - Ro, 0, Math.PI * 0.5) { Layer = "PIPING_FITTINGS" });
            return db.AppendToModelSpace(tr, new Arc(cornerPt, rCenter, 0, Math.PI * 0.5) { Layer = "PIPING_CENTERLINE" });
        }
    }
}
