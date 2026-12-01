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
    public static class FlangePatternEngine
    {
        public static List<ObjectId> GenerateFlangeWithHoles(Database db, Transaction tr, FlangePatternParams p, Point3d center)
        {
            var createdIds = new List<ObjectId>();

            LayerHelper.EnsureLayer(db, tr, "MECH_FLANGE", 3);
            LayerHelper.EnsureLayer(db, tr, "MECH_HOLE", 4);
            LayerHelper.EnsureLayer(db, tr, "MECH_CENTERLINE", 1);
            LayerHelper.EnsureLayer(db, tr, "MECH_PCD", 6);

            if (p.Is3D)
            {
                var flangeSolid = new Solid3d();
                flangeSolid.CreateFrustum(p.Thickness, p.OuterDiameter * 0.5, p.OuterDiameter * 0.5, p.OuterDiameter * 0.5);

                if (p.InnerDiameter > 0)
                {
                    var innerHole = new Solid3d();
                    innerHole.CreateFrustum(p.Thickness + 10.0, p.InnerDiameter * 0.5, p.InnerDiameter * 0.5, p.InnerDiameter * 0.5);
                    flangeSolid.BooleanOperation(BooleanOperationType.BoolSubtract, innerHole);
                }

                double angleStep = 2.0 * Math.PI / p.HoleCount;
                double startRad = p.StartAngleDeg * Math.PI / 180.0;
                double pcdRadius = p.PCD * 0.5;

                for (int i = 0; i < p.HoleCount; i++)
                {
                    double angle = startRad + (i * angleStep);
                    double hX = pcdRadius * Math.Cos(angle);
                    double hY = pcdRadius * Math.Sin(angle);

                    var holeCyl = new Solid3d();
                    holeCyl.CreateFrustum(p.Thickness + 10.0, p.HoleDiameter * 0.5, p.HoleDiameter * 0.5, p.HoleDiameter * 0.5);
                    holeCyl.TransformBy(Matrix3d.Displacement(new Vector3d(hX, hY, 0)));
                    flangeSolid.BooleanOperation(BooleanOperationType.BoolSubtract, holeCyl);
                }

                if (p.HasRaisedFace && p.RaisedFaceDiameter > p.InnerDiameter && p.RaisedFaceDiameter < p.OuterDiameter)
                {
                    var rf = new Solid3d();
                    rf.CreateFrustum(p.RaisedFaceHeight, p.RaisedFaceDiameter * 0.5, p.RaisedFaceDiameter * 0.5, p.RaisedFaceDiameter * 0.5);
                    if (p.InnerDiameter > 0)
                    {
                        var rfHole = new Solid3d();
                        rfHole.CreateFrustum(p.RaisedFaceHeight + 4.0, p.InnerDiameter * 0.5, p.InnerDiameter * 0.5, p.InnerDiameter * 0.5);
                        rf.BooleanOperation(BooleanOperationType.BoolSubtract, rfHole);
                    }
                    rf.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, (p.Thickness + p.RaisedFaceHeight) * 0.5)));
                    flangeSolid.BooleanOperation(BooleanOperationType.BoolUnite, rf);
                }

                flangeSolid.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
                flangeSolid.Layer = "MECH_FLANGE";
                var flangeId = db.AppendToModelSpace(tr, flangeSolid);
                string faceTag = p.HasRaisedFace ? "RF" : "FF";
                XRecordMetadataHelper.AttachMetadata(db, tr, flangeId, CadModuleKind.Mechanical, "Flange3D", $"Mặt bích {faceTag} OD{p.OuterDiameter:F0}/PCD{p.PCD:F0} ({p.HoleCount} lỗ)", "MECH_FLANGE", p);
                createdIds.Add(flangeId);
            }
            else
            {
                var outer = new Circle(center, Vector3d.ZAxis, p.OuterDiameter * 0.5) { Layer = "MECH_FLANGE" };
                var outerId = db.AppendToModelSpace(tr, outer);
                XRecordMetadataHelper.AttachMetadata(db, tr, outerId, CadModuleKind.Mechanical, "Flange2D", $"Mặt bích 2D {(p.HasRaisedFace ? "RF" : "FF")} OD{p.OuterDiameter:F0}/PCD{p.PCD:F0}", "MECH_FLANGE", p);
                createdIds.Add(outerId);

                if (p.HasRaisedFace && p.RaisedFaceDiameter > p.InnerDiameter && p.RaisedFaceDiameter < p.OuterDiameter)
                {
                    createdIds.Add(db.AppendToModelSpace(tr, new Circle(center, Vector3d.ZAxis, p.RaisedFaceDiameter * 0.5) { Layer = "MECH_FLANGE" }));
                }

                if (p.InnerDiameter > 0)
                {
                    var inner = new Circle(center, Vector3d.ZAxis, p.InnerDiameter * 0.5) { Layer = "MECH_FLANGE" };
                    createdIds.Add(db.AppendToModelSpace(tr, inner));
                }

                var pcdCircle = new Circle(center, Vector3d.ZAxis, p.PCD * 0.5) { Layer = "MECH_PCD" };
                createdIds.Add(db.AppendToModelSpace(tr, pcdCircle));

                double angleStep = 2.0 * Math.PI / p.HoleCount;
                double startRad = p.StartAngleDeg * Math.PI / 180.0;
                double pcdRadius = p.PCD * 0.5;

                for (int i = 0; i < p.HoleCount; i++)
                {
                    double angle = startRad + (i * angleStep);
                    var holeCenter = new Point3d(center.X + pcdRadius * Math.Cos(angle), center.Y + pcdRadius * Math.Sin(angle), center.Z);
                    var holeCircle = new Circle(holeCenter, Vector3d.ZAxis, p.HoleDiameter * 0.5) { Layer = "MECH_HOLE" };
                    createdIds.Add(db.AppendToModelSpace(tr, holeCircle));
                }

                double ext = (p.OuterDiameter * 0.5) + 5.0;
                createdIds.Add(db.AppendToModelSpace(tr, new Line(new Point3d(center.X - ext, center.Y, center.Z), new Point3d(center.X + ext, center.Y, center.Z)) { Layer = "MECH_CENTERLINE" }));
                createdIds.Add(db.AppendToModelSpace(tr, new Line(new Point3d(center.X, center.Y - ext, center.Z), new Point3d(center.X, center.Y + ext, center.Z)) { Layer = "MECH_CENTERLINE" }));
            }

            return createdIds;
        }
    }
}
