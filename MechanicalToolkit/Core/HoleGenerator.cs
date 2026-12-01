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
    public static class HoleGenerator
    {
        public static ObjectId GenerateHole(Database db, Transaction tr, HoleParameters p, Point3d center)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_HOLE", 4);
            LayerHelper.EnsureLayer(db, tr, "MECH_CENTERLINE", 1);

            if (p.Is3D)
            {
                var holeSolid = new Solid3d();
                double mainDepth = Math.Max(p.Depth, 1.0);
                holeSolid.CreateFrustum(mainDepth, p.Diameter * 0.5, p.Diameter * 0.5, p.Diameter * 0.5);

                if (p.Type == HoleType.Counterbore)
                {
                    var cboreSolid = new Solid3d();
                    cboreSolid.CreateFrustum(p.CboreDepth, p.CboreDiameter * 0.5, p.CboreDiameter * 0.5, p.CboreDiameter * 0.5);
                    cboreSolid.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, (mainDepth * 0.5) - (p.CboreDepth * 0.5))));
                    holeSolid.BooleanOperation(BooleanOperationType.BoolUnite, cboreSolid);
                }

                holeSolid.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
                holeSolid.Layer = "MECH_HOLE";
                var id = db.AppendToModelSpace(tr, holeSolid);
                XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, $"Hole_{p.Type}", $"Lỗ Ø{p.Diameter:F1}x{p.Depth:F0}", "MECH_HOLE", p);
                return id;
            }
            else
            {
                var circle = new Circle(center, Vector3d.ZAxis, p.Diameter * 0.5) { Layer = "MECH_HOLE" };
                var holeId = db.AppendToModelSpace(tr, circle);
                XRecordMetadataHelper.AttachMetadata(db, tr, holeId, CadModuleKind.Mechanical, $"Hole2D_{p.Type}", $"Lỗ 2D Ø{p.Diameter:F1}", "MECH_HOLE", p);

                if (p.Type == HoleType.Counterbore || p.Type == HoleType.Countersink)
                {
                    var outerCircle = new Circle(center, Vector3d.ZAxis, p.CboreDiameter * 0.5) { Layer = "MECH_HOLE" };
                    db.AppendToModelSpace(tr, outerCircle);
                }

                double rExt = (p.Type == HoleType.Counterbore ? p.CboreDiameter : p.Diameter) * 0.5 + 4.0;
                var lineH = new Line(new Point3d(center.X - rExt, center.Y, center.Z), new Point3d(center.X + rExt, center.Y, center.Z)) { Layer = "MECH_CENTERLINE" };
                var lineV = new Line(new Point3d(center.X, center.Y - rExt, center.Z), new Point3d(center.X, center.Y + rExt, center.Z)) { Layer = "MECH_CENTERLINE" };
                db.AppendToModelSpace(tr, lineH);
                db.AppendToModelSpace(tr, lineV);
                return holeId;
            }
        }
    }
}
