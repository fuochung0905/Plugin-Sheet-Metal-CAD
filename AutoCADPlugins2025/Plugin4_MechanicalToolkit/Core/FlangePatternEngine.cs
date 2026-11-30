using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace MechanicalToolkit.Core
{
    public class FlangePatternParams
    {
        public double OuterDiameter { get; set; } = 200.0; // mm (OD)
        public double InnerDiameter { get; set; } = 100.0; // mm (ID)
        public double PCD { get; set; } = 160.0;           // mm (Pitch Circle Diameter)
        public int HoleCount { get; set; } = 8;            // Số lượng lỗ
        public double HoleDiameter { get; set; } = 14.0;   // mm
        public double StartAngleDeg { get; set; } = 0.0;   // Độ
        public double Thickness { get; set; } = 20.0;      // mm (Chiều dày bích)
        public bool Is3D { get; set; } = true;
    }

    public static class FlangePatternEngine
    {
        public static List<ObjectId> GenerateFlangeWithHoles(Database db, Transaction tr, FlangePatternParams p, Point3d center)
        {
            var createdIds = new List<ObjectId>();

            LayerHelper.EnsureLayer(db, tr, "MECH_FLANGE", 3);     // Green
            LayerHelper.EnsureLayer(db, tr, "MECH_HOLE", 4);       // Cyan
            LayerHelper.EnsureLayer(db, tr, "MECH_CENTERLINE", 1); // Red
            LayerHelper.EnsureLayer(db, tr, "MECH_PCD", 6);        // Magenta

            if (p.Is3D)
            {
                // 1. Create Base Hollow Flange Disc Solid
                var flangeSolid = new Solid3d();
                flangeSolid.CreateFrustum(p.Thickness, p.OuterDiameter * 0.5, p.OuterDiameter * 0.5, p.OuterDiameter * 0.5);

                if (p.InnerDiameter > 0)
                {
                    var innerHole = new Solid3d();
                    innerHole.CreateFrustum(p.Thickness + 10.0, p.InnerDiameter * 0.5, p.InnerDiameter * 0.5, p.InnerDiameter * 0.5);
                    flangeSolid.BooleanOperation(BooleanOperationType.BoolSubtract, innerHole);
                }

                // 2. Subtract Circular Pattern of Bolt Holes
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
                    var holeTrans = Matrix3d.Displacement(new Vector3d(hX, hY, 0));
                    holeCyl.TransformBy(holeTrans);

                    flangeSolid.BooleanOperation(BooleanOperationType.BoolSubtract, holeCyl);
                }

                var finalTrans = Matrix3d.Displacement(center.GetAsVector());
                flangeSolid.TransformBy(finalTrans);
                flangeSolid.Layer = "MECH_FLANGE";
                createdIds.Add(db.AppendToModelSpace(tr, flangeSolid));
            }
            else
            {
                // 2D Plan View
                // Outer circle
                var outer = new Circle(center, Vector3d.ZAxis, p.OuterDiameter * 0.5) { Layer = "MECH_FLANGE" };
                createdIds.Add(db.AppendToModelSpace(tr, outer));

                // Inner circle
                if (p.InnerDiameter > 0)
                {
                    var inner = new Circle(center, Vector3d.ZAxis, p.InnerDiameter * 0.5) { Layer = "MECH_FLANGE" };
                    createdIds.Add(db.AppendToModelSpace(tr, inner));
                }

                // PCD Circle (Phantom circle)
                var pcdCircle = new Circle(center, Vector3d.ZAxis, p.PCD * 0.5) { Layer = "MECH_PCD" };
                createdIds.Add(db.AppendToModelSpace(tr, pcdCircle));

                // Bolt Holes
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

                // Centerlines
                double ext = (p.OuterDiameter * 0.5) + 5.0;
                var clH = new Line(new Point3d(center.X - ext, center.Y, center.Z), new Point3d(center.X + ext, center.Y, center.Z)) { Layer = "MECH_CENTERLINE" };
                var clV = new Line(new Point3d(center.X, center.Y - ext, center.Z), new Point3d(center.X, center.Y + ext, center.Z)) { Layer = "MECH_CENTERLINE" };
                createdIds.Add(db.AppendToModelSpace(tr, clH));
                createdIds.Add(db.AppendToModelSpace(tr, clV));
            }

            return createdIds;
        }
    }
}
