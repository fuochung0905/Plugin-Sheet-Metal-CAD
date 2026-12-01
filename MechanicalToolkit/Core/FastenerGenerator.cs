using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class FastenerGenerator
    {
        public static ObjectId GenerateBoltAssembly(Database db, Transaction tr, BoltParameters p, Point3d insertPt)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_FASTENER", 7);

            double d = p.NominalDiameter;
            double s = d * 1.6;
            double k = d * 0.7;
            double l = p.Length;

            if (p.Is3D)
            {
                var shank = new Solid3d();
                shank.CreateFrustum(l, d * 0.5, d * 0.5, d * 0.5);

                var head = new Solid3d();
                if (p.Type == BoltType.HexBolt)
                    head.CreateFrustum(k, s * 0.55, s * 0.55, s * 0.55);
                else
                    head.CreateFrustum(d, d * 0.75, d * 0.75, d * 0.75);

                head.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, (l * 0.5) + (k * 0.5))));
                shank.BooleanOperation(BooleanOperationType.BoolUnite, head);

                if (p.IncludeWasher)
                {
                    double wThick = d * 0.2;
                    double wDia = d * 2.0;
                    var washer = new Solid3d();
                    washer.CreateFrustum(wThick, wDia * 0.5, wDia * 0.5, wDia * 0.5);
                    var wInner = new Solid3d();
                    wInner.CreateFrustum(wThick + 5, (d + 1) * 0.5, (d + 1) * 0.5, (d + 1) * 0.5);
                    washer.BooleanOperation(BooleanOperationType.BoolSubtract, wInner);
                    washer.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, -(l * 0.3))));
                    shank.BooleanOperation(BooleanOperationType.BoolUnite, washer);
                }

                if (p.IncludeNut)
                {
                    double nutH = d * 0.8;
                    var nut = new Solid3d();
                    nut.CreateFrustum(nutH, s * 0.55, s * 0.55, s * 0.55);
                    var nutInner = new Solid3d();
                    nutInner.CreateFrustum(nutH + 5, d * 0.5, d * 0.5, d * 0.5);
                    nut.BooleanOperation(BooleanOperationType.BoolSubtract, nutInner);
                    nut.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, -(l * 0.4))));
                    shank.BooleanOperation(BooleanOperationType.BoolUnite, nut);
                }

                shank.TransformBy(Matrix3d.Displacement(insertPt.GetAsVector()));
                shank.Layer = "MECH_FASTENER";
                var id = db.AppendToModelSpace(tr, shank);
                XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, $"Bolt_{p.Type}", $"Bu lông M{d:F0}x{l:F0}", "MECH_FASTENER", p);
                return id;
            }
            else
            {
                var pline = new Polyline();
                double x0 = insertPt.X;
                double y0 = insertPt.Y;

                pline.AddVertexAt(0, new Point2d(x0 - d * 0.5, y0), 0, 0, 0);
                pline.AddVertexAt(1, new Point2d(x0 - d * 0.5, y0 - l), 0, 0, 0);
                pline.AddVertexAt(2, new Point2d(x0 + d * 0.5, y0 - l), 0, 0, 0);
                pline.AddVertexAt(3, new Point2d(x0 + d * 0.5, y0), 0, 0, 0);
                pline.AddVertexAt(4, new Point2d(x0 + s * 0.5, y0), 0, 0, 0);
                pline.AddVertexAt(5, new Point2d(x0 + s * 0.5, y0 + k), 0, 0, 0);
                pline.AddVertexAt(6, new Point2d(x0 - s * 0.5, y0 + k), 0, 0, 0);
                pline.AddVertexAt(7, new Point2d(x0 - s * 0.5, y0), 0, 0, 0);
                pline.Closed = true;
                pline.Layer = "MECH_FASTENER";

                var id = db.AppendToModelSpace(tr, pline);
                XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, $"Bolt2D_{p.Type}", $"Bu lông 2D M{d:F0}x{l:F0}", "MECH_FASTENER", p);
                return id;
            }
        }
    }
}
