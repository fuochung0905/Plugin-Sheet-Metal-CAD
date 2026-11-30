using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace PressureVessel.Core
{
    public class GeneratedVesselModel
    {
        public ObjectId ShellSolidId { get; set; }
        public List<ObjectId> NozzleIds { get; set; } = new();
        public List<ObjectId> SupportIds { get; set; } = new();
        public Point3d Origin { get; set; }
        public VesselInputParams Params { get; set; } = null!;
        public VesselCalculationResult CalcResult { get; set; } = null!;
    }

    public static class Solid3dGenerator
    {
        public static GeneratedVesselModel Generate3DModel(
            Database db,
            Transaction tr,
            VesselInputParams p,
            VesselCalculationResult calc,
            Point3d origin)
        {
            var model = new GeneratedVesselModel
            {
                Origin = origin,
                Params = p,
                CalcResult = calc
            };

            LayerHelper.EnsureLayer(db, tr, "VESSEL_SHELL", 3);    // Green
            LayerHelper.EnsureLayer(db, tr, "VESSEL_NOZZLES", 4);  // Cyan
            LayerHelper.EnsureLayer(db, tr, "VESSEL_SUPPORTS", 2); // Yellow

            double Ri = p.InnerDiameter * 0.5;
            double Ro = Ri + calc.NominalShellThickness;
            double L = p.ShellLength;

            // 1. Generate Cylindrical Shell
            // AutoCAD CreateFrustum builds cylinder along Z-axis centered at origin
            var shellOuter = new Solid3d();
            shellOuter.CreateFrustum(L, Ro, Ro, Ro);

            var shellInner = new Solid3d();
            shellInner.CreateFrustum(L + 20.0, Ri, Ri, Ri); // Slightly longer for clean punch
            shellOuter.BooleanOperation(BooleanOperationType.BoolSubtract, shellInner);

            // 2. Generate Heads (Left & Right ends)
            // Head thickness Th
            double Th = calc.NominalHeadThickness;
            double headDepth = calc.HeadDepth;

            // Outer head solid
            var head1Outer = new Solid3d();
            head1Outer.CreateFrustum(headDepth, Ro, Ro, 0.0); // Conical/frustum approx for B-Rep
            var head1Inner = new Solid3d();
            head1Inner.CreateFrustum(headDepth, Ri, Ri, 0.0);
            head1Outer.BooleanOperation(BooleanOperationType.BoolSubtract, head1Inner);

            // Position Head 1 at +L/2
            var head1Trans = Matrix3d.Displacement(new Vector3d(0, 0, (L * 0.5) + (headDepth * 0.5)));
            head1Outer.TransformBy(head1Trans);

            // Outer head 2 at -L/2
            var head2Outer = new Solid3d();
            head2Outer.CreateFrustum(headDepth, Ro, Ro, 0.0);
            var head2Inner = new Solid3d();
            head2Inner.CreateFrustum(headDepth, Ri, Ri, 0.0);
            head2Outer.BooleanOperation(BooleanOperationType.BoolSubtract, head2Inner);

            var head2Rot = Matrix3d.Rotation(Math.PI, Vector3d.XAxis, Point3d.Origin);
            var head2Trans = Matrix3d.Displacement(new Vector3d(0, 0, -(L * 0.5) - (headDepth * 0.5)));
            head2Outer.TransformBy(head2Trans * head2Rot);

            // Unite Shell and Heads
            try
            {
                shellOuter.BooleanOperation(BooleanOperationType.BoolUnite, head1Outer);
                shellOuter.BooleanOperation(BooleanOperationType.BoolUnite, head2Outer);
            }
            catch
            {
                // In case of slight boundary coincidence, append separately
                head1Outer.Layer = "VESSEL_SHELL";
                db.AppendToModelSpace(tr, head1Outer);
                head2Outer.Layer = "VESSEL_SHELL";
                db.AppendToModelSpace(tr, head2Outer);
            }

            // Orient vessel according to VesselType
            if (p.Type == VesselType.Horizontal)
            {
                // Rotate from Z-axis to X-axis (horizontal)
                var rotToX = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.YAxis, Point3d.Origin);
                shellOuter.TransformBy(rotToX);
            }

            // Move to user origin
            var moveToOrigin = Matrix3d.Displacement(origin.GetAsVector());
            shellOuter.TransformBy(moveToOrigin);
            shellOuter.Layer = "VESSEL_SHELL";
            model.ShellSolidId = db.AppendToModelSpace(tr, shellOuter);

            // 3. Generate Nozzles
            GenerateNozzles(db, tr, model, origin, p, Ro, L);

            // 4. Generate Supports (Saddles for horizontal or Legs for vertical)
            if (p.Type == VesselType.Horizontal)
            {
                GenerateSaddleSupports(db, tr, model, origin, Ro, L);
            }
            else
            {
                GenerateVerticalLegs(db, tr, model, origin, Ro, L);
            }

            return model;
        }

        private static void GenerateNozzles(
            Database db,
            Transaction tr,
            GeneratedVesselModel model,
            Point3d origin,
            VesselInputParams p,
            double Ro,
            double L)
        {
            // N1: Inlet Nozzle (Top, DN100 / 4 inch)
            // Pipe OD = 114.3mm, wall = 6.0mm, Flange OD = 220mm, thickness = 24mm
            double pipeOD = 114.3;
            double pipeID = 102.3;
            double nozzleHeight = 250.0;
            double flangeOD = 220.0;
            double flangeThick = 24.0;

            var n1Pipe = new Solid3d();
            n1Pipe.CreateFrustum(nozzleHeight, pipeOD * 0.5, pipeOD * 0.5, pipeOD * 0.5);

            var n1Inner = new Solid3d();
            n1Inner.CreateFrustum(nozzleHeight + 20, pipeID * 0.5, pipeID * 0.5, pipeID * 0.5);
            n1Pipe.BooleanOperation(BooleanOperationType.BoolSubtract, n1Inner);

            var n1Flange = new Solid3d();
            n1Flange.CreateFrustum(flangeThick, flangeOD * 0.5, flangeOD * 0.5, flangeOD * 0.5);
            var flangeInner = new Solid3d();
            flangeInner.CreateFrustum(flangeThick + 5, pipeID * 0.5, pipeID * 0.5, pipeID * 0.5);
            n1Flange.BooleanOperation(BooleanOperationType.BoolSubtract, flangeInner);

            // Place flange at top of nozzle pipe
            var flangeTrans = Matrix3d.Displacement(new Vector3d(0, 0, (nozzleHeight * 0.5) - (flangeThick * 0.5)));
            n1Flange.TransformBy(flangeTrans);
            n1Pipe.BooleanOperation(BooleanOperationType.BoolUnite, n1Flange);

            // Rotate pipe so its length is along Y-axis (top nozzle)
            var rotY = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.XAxis, Point3d.Origin);
            n1Pipe.TransformBy(rotY);

            // Position at top of vessel shell: X = L * 0.25, Y = Ro + (nozzleHeight / 2)
            var n1Pos = Matrix3d.Displacement(new Vector3d(
                origin.X + (L * 0.25),
                origin.Y + Ro + (nozzleHeight * 0.5) - 20,
                origin.Z));
            n1Pipe.TransformBy(n1Pos);
            n1Pipe.Layer = "VESSEL_NOZZLES";

            model.NozzleIds.Add(db.AppendToModelSpace(tr, n1Pipe));

            // Manhole (DN500 / 20 inch) at Center Top
            if (p.HasManhole)
            {
                double mhOD = 508.0;
                double mhID = 488.0;
                double mhHeight = 300.0;
                double mhFlangeOD = 675.0;
                double mhFlangeThick = 40.0;

                var mhPipe = new Solid3d();
                mhPipe.CreateFrustum(mhHeight, mhOD * 0.5, mhOD * 0.5, mhOD * 0.5);
                var mhInner = new Solid3d();
                mhInner.CreateFrustum(mhHeight + 20, mhID * 0.5, mhID * 0.5, mhID * 0.5);
                mhPipe.BooleanOperation(BooleanOperationType.BoolSubtract, mhInner);

                var mhFlange = new Solid3d();
                mhFlange.CreateFrustum(mhFlangeThick, mhFlangeOD * 0.5, mhFlangeOD * 0.5, mhFlangeOD * 0.5);

                var mhFlangeTrans = Matrix3d.Displacement(new Vector3d(0, 0, (mhHeight * 0.5) - (mhFlangeThick * 0.5)));
                mhFlange.TransformBy(mhFlangeTrans);
                mhPipe.BooleanOperation(BooleanOperationType.BoolUnite, mhFlange);

                mhPipe.TransformBy(rotY);

                var mhPos = Matrix3d.Displacement(new Vector3d(
                    origin.X,
                    origin.Y + Ro + (mhHeight * 0.5) - 20,
                    origin.Z));
                mhPipe.TransformBy(mhPos);
                mhPipe.Layer = "VESSEL_NOZZLES";

                model.NozzleIds.Add(db.AppendToModelSpace(tr, mhPipe));
            }
        }

        private static void GenerateSaddleSupports(
            Database db,
            Transaction tr,
            GeneratedVesselModel model,
            Point3d origin,
            double Ro,
            double L)
        {
            // Standard ASME Saddle Support (Chân yên ngựa)
            // Distance between saddles ~ 0.6 * L
            double saddleDist = L * 0.6;
            double saddleWidth = Ro * 1.8;
            double saddleThick = 20.0;
            double saddleHeight = Ro * 0.8;

            var saddlePositions = new[] { origin.X - (saddleDist * 0.5), origin.X + (saddleDist * 0.5) };

            foreach (var posX in saddlePositions)
            {
                // Web plate
                var web = new Solid3d();
                web.CreateBox(saddleThick, saddleWidth, saddleHeight);

                // Base plate
                var basePlate = new Solid3d();
                basePlate.CreateBox(saddleThick * 4.0, saddleWidth * 1.2, 25.0);
                var baseTrans = Matrix3d.Displacement(new Vector3d(0, 0, -(saddleHeight * 0.5) - 12.5));
                basePlate.TransformBy(baseTrans);

                web.BooleanOperation(BooleanOperationType.BoolUnite, basePlate);

                // Position saddle under shell
                var saddlePos = Matrix3d.Displacement(new Vector3d(
                    posX,
                    origin.Y,
                    origin.Z - Ro - (saddleHeight * 0.5) + 30));
                web.TransformBy(saddlePos);
                web.Layer = "VESSEL_SUPPORTS";

                model.SupportIds.Add(db.AppendToModelSpace(tr, web));
            }
        }

        private static void GenerateVerticalLegs(
            Database db,
            Transaction tr,
            GeneratedVesselModel model,
            Point3d origin,
            double Ro,
            double L)
        {
            // 4 Structural Pipe Legs for Vertical Vessel / Silo
            double legRadius = 60.0; // 114mm OD pipe
            double legHeight = 1500.0;
            double boltCircleR = Ro + 150.0;

            for (int i = 0; i < 4; i++)
            {
                double angle = i * (Math.PI * 0.5) + (Math.PI * 0.25);
                double legX = origin.X + (boltCircleR * Math.Cos(angle));
                double legY = origin.Y + (boltCircleR * Math.Sin(angle));

                var leg = new Solid3d();
                leg.CreateFrustum(legHeight, legRadius, legRadius, legRadius);

                // Base foot plate
                var foot = new Solid3d();
                foot.CreateBox(250.0, 250.0, 25.0);
                var footTrans = Matrix3d.Displacement(new Vector3d(0, 0, -(legHeight * 0.5) - 12.5));
                foot.TransformBy(footTrans);
                leg.BooleanOperation(BooleanOperationType.BoolUnite, foot);

                var legPos = Matrix3d.Displacement(new Vector3d(legX, legY, origin.Z - (L * 0.5) - (legHeight * 0.5) + 200));
                leg.TransformBy(legPos);
                leg.Layer = "VESSEL_SUPPORTS";

                model.SupportIds.Add(db.AppendToModelSpace(tr, leg));
            }
        }
    }
}
