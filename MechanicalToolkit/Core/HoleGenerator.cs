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

            double outerDia = p.Type switch
            {
                HoleType.Counterbore or HoleType.Countersink => Math.Max(p.CboreDiameter, p.Diameter + 2.0),
                HoleType.Tapped => p.Diameter * 1.15,
                _ => p.Diameter
            };

            if (p.Is3D)
            {
                var holeSolid = new Solid3d();
                double mainDepth = Math.Max(p.Depth, 1.0);
                holeSolid.CreateFrustum(mainDepth, p.Diameter * 0.5, p.Diameter * 0.5, p.Diameter * 0.5);

                if (p.Type == HoleType.Counterbore)
                {
                    var cboreSolid = new Solid3d();
                    cboreSolid.CreateFrustum(p.CboreDepth, outerDia * 0.5, outerDia * 0.5, outerDia * 0.5);
                    cboreSolid.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, (mainDepth * 0.5) - (p.CboreDepth * 0.5))));
                    holeSolid.BooleanOperation(BooleanOperationType.BoolUnite, cboreSolid);
                }
                else if (p.Type == HoleType.Countersink)
                {
                    double halfAngleRad = Math.Clamp(p.CsinkAngleDeg, 30.0, 150.0) * 0.5 * Math.PI / 180.0;
                    double coneHeight = Math.Max(1.0, ((outerDia - p.Diameter) * 0.5) / Math.Tan(halfAngleRad));
                    var cone = new Solid3d();
                    cone.CreateFrustum(coneHeight, p.Diameter * 0.5, p.Diameter * 0.5, outerDia * 0.5);
                    cone.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, (mainDepth * 0.5) - (coneHeight * 0.5))));
                    holeSolid.BooleanOperation(BooleanOperationType.BoolUnite, cone);
                }
                else if (p.Type == HoleType.Tapped)
                {
                    // Pitch collar + lead-in chamfer at top of tapped hole
                    var chamfer = new Solid3d();
                    chamfer.CreateFrustum(1.5, p.Diameter * 0.5, p.Diameter * 0.5, outerDia * 0.5);
                    chamfer.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, (mainDepth * 0.5) - 0.75)));
                    holeSolid.BooleanOperation(BooleanOperationType.BoolUnite, chamfer);
                }

                holeSolid.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
                holeSolid.Layer = "MECH_HOLE";
                var id = db.AppendToModelSpace(tr, holeSolid);
                AddCenterCrosshair(db, tr, center, outerDia * 0.5 + 4.0);
                XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, $"Hole_{p.Type}", $"Lỗ {p.Type} Ø{p.Diameter:F1}x{p.Depth:F0}", "MECH_HOLE", p);
                return id;
            }

            var circle = new Circle(center, Vector3d.ZAxis, p.Diameter * 0.5) { Layer = "MECH_HOLE" };
            var holeId = db.AppendToModelSpace(tr, circle);
            XRecordMetadataHelper.AttachMetadata(db, tr, holeId, CadModuleKind.Mechanical, $"Hole2D_{p.Type}", $"Lỗ 2D {p.Type} Ø{p.Diameter:F1}", "MECH_HOLE", p);

            if (p.Type == HoleType.Counterbore || p.Type == HoleType.Countersink)
            {
                db.AppendToModelSpace(tr, new Circle(center, Vector3d.ZAxis, outerDia * 0.5) { Layer = "MECH_HOLE" });
            }
            else if (p.Type == HoleType.Tapped)
            {
                // ISO standard 270-degree outer thread pitch arc
                db.AppendToModelSpace(tr, new Arc(center, outerDia * 0.5, 0.0, Math.PI * 1.5) { Layer = "MECH_HOLE" });
            }

            AddCenterCrosshair(db, tr, center, outerDia * 0.5 + 4.0);
            return holeId;
        }

        private static void AddCenterCrosshair(Database db, Transaction tr, Point3d center, double ext)
        {
            db.AppendToModelSpace(tr, new Line(new Point3d(center.X - ext, center.Y, center.Z), new Point3d(center.X + ext, center.Y, center.Z)) { Layer = "MECH_CENTERLINE" });
            db.AppendToModelSpace(tr, new Line(new Point3d(center.X, center.Y - ext, center.Z), new Point3d(center.X, center.Y + ext, center.Z)) { Layer = "MECH_CENTERLINE" });
        }
    }
}
