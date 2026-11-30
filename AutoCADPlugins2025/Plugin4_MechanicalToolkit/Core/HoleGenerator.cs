using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace MechanicalToolkit.Core
{
    public enum HoleType
    {
        StandardThrough, // Lỗ thông tiêu chuẩn
        StandardBlind,   // Lỗ tịt có đáy
        Counterbore,     // Lỗ bậc (Socket Head)
        Countersink,     // Lỗ chìm (Countersunk Screw)
        Tapped           // Lỗ taro ren
    }

    public class HoleParameters
    {
        public HoleType Type { get; set; } = HoleType.Counterbore;
        public double Diameter { get; set; } = 12.0;       // mm (d)
        public double Depth { get; set; } = 30.0;          // mm (L)
        public double CboreDiameter { get; set; } = 20.0;  // mm (D)
        public double CboreDepth { get; set; } = 10.0;     // mm (H)
        public double CsinkAngleDeg { get; set; } = 90.0;  // Degrees
        public bool Is3D { get; set; } = true;
    }

    public static class HoleGenerator
    {
        public static ObjectId GenerateHole(Database db, Transaction tr, HoleParameters p, Point3d center)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_HOLE", 4);       // Cyan
            LayerHelper.EnsureLayer(db, tr, "MECH_CENTERLINE", 1); // Red

            if (p.Is3D)
            {
                // Create 3D Solid Hole Tool (Can be subtracted from plates)
                var holeSolid = new Solid3d();
                double mainDepth = Math.Max(p.Depth, 1.0);
                holeSolid.CreateFrustum(mainDepth, p.Diameter * 0.5, p.Diameter * 0.5, p.Diameter * 0.5);

                if (p.Type == HoleType.Counterbore)
                {
                    var cboreSolid = new Solid3d();
                    cboreSolid.CreateFrustum(p.CboreDepth, p.CboreDiameter * 0.5, p.CboreDiameter * 0.5, p.CboreDiameter * 0.5);
                    var cboreTrans = Matrix3d.Displacement(new Vector3d(0, 0, (mainDepth * 0.5) - (p.CboreDepth * 0.5)));
                    cboreSolid.TransformBy(cboreTrans);
                    holeSolid.BooleanOperation(BooleanOperationType.BoolUnite, cboreSolid);
                }

                var trans = Matrix3d.Displacement(center.GetAsVector());
                holeSolid.TransformBy(trans);
                holeSolid.Layer = "MECH_HOLE";
                return db.AppendToModelSpace(tr, holeSolid);
            }
            else
            {
                // Create 2D Plan View with Centerlines
                var circle = new Circle(center, Vector3d.ZAxis, p.Diameter * 0.5)
                {
                    Layer = "MECH_HOLE"
                };
                db.AppendToModelSpace(tr, circle);

                if (p.Type == HoleType.Counterbore || p.Type == HoleType.Countersink)
                {
                    var outerCircle = new Circle(center, Vector3d.ZAxis, p.CboreDiameter * 0.5)
                    {
                        Layer = "MECH_HOLE"
                    };
                    db.AppendToModelSpace(tr, outerCircle);
                }

                // Crossing Centerlines
                double rExt = (p.Type == HoleType.Counterbore ? p.CboreDiameter : p.Diameter) * 0.5 + 4.0;
                var lineH = new Line(new Point3d(center.X - rExt, center.Y, center.Z), new Point3d(center.X + rExt, center.Y, center.Z))
                {
                    Layer = "MECH_CENTERLINE"
                };
                var lineV = new Line(new Point3d(center.X, center.Y - rExt, center.Z), new Point3d(center.X, center.Y + rExt, center.Z))
                {
                    Layer = "MECH_CENTERLINE"
                };
                db.AppendToModelSpace(tr, lineH);
                return db.AppendToModelSpace(tr, lineV);
            }
        }
    }
}
