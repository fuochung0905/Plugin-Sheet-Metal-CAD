using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace MechanicalToolkit.Core
{
    public enum BoltType
    {
        HexBolt,        // Bu lông lục giác ngoài (DIN 933)
        SocketHeadCap,  // Bu lông lục giác chìm (DIN 912)
        StudBolt        // Gu-giông ren 2 đầu
    }

    public class BoltParameters
    {
        public BoltType Type { get; set; } = BoltType.HexBolt;
        public string SizeName { get; set; } = "M12";
        public double NominalDiameter { get; set; } = 12.0; // mm
        public double Length { get; set; } = 50.0;          // mm
        public double ThreadLength { get; set; } = 30.0;    // mm
        public bool IncludeNut { get; set; } = true;
        public bool IncludeWasher { get; set; } = true;
        public bool Is3D { get; set; } = true;
    }

    public static class FastenerGenerator
    {
        public static ObjectId GenerateBoltAssembly(Database db, Transaction tr, BoltParameters p, Point3d insertPt)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_FASTENER", 7); // White/Gray

            double d = p.NominalDiameter;
            double s = d * 1.6; // Hex width across flats ~ 1.6d
            double k = d * 0.7; // Head height ~ 0.7d
            double l = p.Length;

            if (p.Is3D)
            {
                // Shank cylinder
                var shank = new Solid3d();
                shank.CreateFrustum(l, d * 0.5, d * 0.5, d * 0.5);

                // Head
                var head = new Solid3d();
                if (p.Type == BoltType.HexBolt)
                {
                    // Hex head approximated as cylinder/frustum of diameter s * 1.15
                    head.CreateFrustum(k, s * 0.55, s * 0.55, s * 0.55);
                }
                else
                {
                    // Cylindrical socket head
                    head.CreateFrustum(d, d * 0.75, d * 0.75, d * 0.75);
                }

                // Unite head at top of shank
                var headTrans = Matrix3d.Displacement(new Vector3d(0, 0, (l * 0.5) + (k * 0.5)));
                head.TransformBy(headTrans);
                shank.BooleanOperation(BooleanOperationType.BoolUnite, head);

                // Add Washer if requested
                if (p.IncludeWasher)
                {
                    double wThick = d * 0.2;
                    double wDia = d * 2.0;
                    var washer = new Solid3d();
                    washer.CreateFrustum(wThick, wDia * 0.5, wDia * 0.5, wDia * 0.5);
                    var wInner = new Solid3d();
                    wInner.CreateFrustum(wThick + 5, (d + 1) * 0.5, (d + 1) * 0.5, (d + 1) * 0.5);
                    washer.BooleanOperation(BooleanOperationType.BoolSubtract, wInner);

                    var wTrans = Matrix3d.Displacement(new Vector3d(0, 0, -(l * 0.3)));
                    washer.TransformBy(wTrans);
                    shank.BooleanOperation(BooleanOperationType.BoolUnite, washer);
                }

                // Add Nut if requested
                if (p.IncludeNut)
                {
                    double nutH = d * 0.8;
                    var nut = new Solid3d();
                    nut.CreateFrustum(nutH, s * 0.55, s * 0.55, s * 0.55);
                    var nutInner = new Solid3d();
                    nutInner.CreateFrustum(nutH + 5, d * 0.5, d * 0.5, d * 0.5);
                    nut.BooleanOperation(BooleanOperationType.BoolSubtract, nutInner);

                    var nutTrans = Matrix3d.Displacement(new Vector3d(0, 0, -(l * 0.4)));
                    nut.TransformBy(nutTrans);
                    shank.BooleanOperation(BooleanOperationType.BoolUnite, nut);
                }

                var finalTrans = Matrix3d.Displacement(insertPt.GetAsVector());
                shank.TransformBy(finalTrans);
                shank.Layer = "MECH_FASTENER";
                return db.AppendToModelSpace(tr, shank);
            }
            else
            {
                // 2D Profile Representation
                var pline = new Polyline();
                double x0 = insertPt.X;
                double y0 = insertPt.Y;

                // Shank
                pline.AddVertexAt(0, new Point2d(x0 - d * 0.5, y0), 0, 0, 0);
                pline.AddVertexAt(1, new Point2d(x0 - d * 0.5, y0 - l), 0, 0, 0);
                pline.AddVertexAt(2, new Point2d(x0 + d * 0.5, y0 - l), 0, 0, 0);
                pline.AddVertexAt(3, new Point2d(x0 + d * 0.5, y0), 0, 0, 0);
                // Head
                pline.AddVertexAt(4, new Point2d(x0 + s * 0.5, y0), 0, 0, 0);
                pline.AddVertexAt(5, new Point2d(x0 + s * 0.5, y0 + k), 0, 0, 0);
                pline.AddVertexAt(6, new Point2d(x0 - s * 0.5, y0 + k), 0, 0, 0);
                pline.AddVertexAt(7, new Point2d(x0 - s * 0.5, y0), 0, 0, 0);
                pline.Closed = true;
                pline.Layer = "MECH_FASTENER";

                return db.AppendToModelSpace(tr, pline);
            }
        }
    }
}
