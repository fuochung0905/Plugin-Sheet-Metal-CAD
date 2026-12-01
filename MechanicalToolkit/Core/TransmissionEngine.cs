using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class TransmissionEngine
    {
        private const string TransLayer = "MECH_TRANSMISSION";

        public static ObjectId GenerateSpurGear(
            Database db, Transaction tr, SpurGearParams p, Point3d center, string groupTag = "")
        {
            double pitchR = p.Module * p.TeethCount * 0.5;
            double outerR = pitchR + p.Module;
            double rootR = Math.Max(p.BoreDiameter * 0.6, pitchR - 1.25 * p.Module);

            var pline = BuildGearOutline(p.TeethCount, rootR, outerR, 0.42);

            if (p.Is3D)
            {
                var gear = CadSolidPrimitives.ExtrudePolyline(pline, p.Thickness)
                    ?? CadSolidPrimitives.MakeCylinder(outerR, p.Thickness, new Point3d(0, 0, p.Thickness * 0.5));
                pline.Dispose();

                if (p.HubDiameter > p.BoreDiameter && p.HubLength > 0)
                {
                    var hub = CadSolidPrimitives.MakeCylinder(p.HubDiameter * 0.5, p.HubLength,
                        new Point3d(0, 0, p.Thickness + p.HubLength * 0.5));
                    CadSolidPrimitives.Unite(gear, hub);
                }

                var bore = CadSolidPrimitives.MakeCylinder(p.BoreDiameter * 0.5, p.Thickness + p.HubLength + 6.0,
                    new Point3d(0, 0, (p.Thickness + p.HubLength) * 0.5));
                CadSolidPrimitives.Subtract(gear, bore);

                gear.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, gear, TransLayer, 4,
                    "SpurGear",
                    $"Bánh răng thẳng m={p.Module:F1} Z={p.TeethCount} B={p.Thickness:F0}",
                    p, groupTag);
            }

            pline.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
            return CadSolidPrimitives.SavePart(
                db, tr, pline, TransLayer, 4,
                "SpurGear2D",
                $"Bánh răng 2D m={p.Module:F1} Z={p.TeethCount}",
                p, groupTag);
        }

        public static List<ObjectId> GeneratePulleyAndBelt(
            Database db, Transaction tr, PulleyBeltParams p, Point3d center1, string groupTag = "")
        {
            var ids = new List<ObjectId>();
            ids.Add(CreateSinglePulley(db, tr, p.Diameter1, p.Width, p.BoreDiameter, center1, p, groupTag));

            if (p.CreateBeltPair)
            {
                var center2 = new Point3d(center1.X + p.CenterDistance, center1.Y, center1.Z);
                ids.Add(CreateSinglePulley(db, tr, p.Diameter2, p.Width, p.BoreDiameter, center2, p, groupTag));

                double r1 = p.Diameter1 * 0.5 + 3.0;
                double r2 = p.Diameter2 * 0.5 + 3.0;
                var beltOuter = BuildBeltLoop(center1, center2, r1 + 4.0, r2 + 4.0);
                var beltInner = BuildBeltLoop(center1, center2, r1, r2);

                if (p.Is3D)
                {
                    var bOut = CadSolidPrimitives.ExtrudePolyline(beltOuter, p.Width * 0.65);
                    var bIn = CadSolidPrimitives.ExtrudePolyline(beltInner, p.Width * 0.65 + 4.0);
                    beltOuter.Dispose();
                    beltInner.Dispose();
                    if (bOut != null)
                    {
                        if (bIn != null) CadSolidPrimitives.Subtract(bOut, bIn);
                        bOut.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, center1.Z + p.Width * 0.175)));
                        ids.Add(CadSolidPrimitives.SavePart(
                            db, tr, bOut, TransLayer, 8,
                            "DriveBelt",
                            $"Dây đai L_center={p.CenterDistance:F0}",
                            p, groupTag));
                    }
                }
                else
                {
                    beltInner.Dispose();
                    ids.Add(CadSolidPrimitives.SavePart(db, tr, beltOuter, TransLayer, 8, "DriveBelt2D", "Dây đai 2D", p, groupTag));
                }
            }

            return ids;
        }

        private static ObjectId CreateSinglePulley(
            Database db, Transaction tr, double diameter, double width, double boreDia, Point3d center, PulleyBeltParams p, string groupTag)
        {
            if (p.Is3D)
            {
                double r = diameter * 0.5;
                var body = CadSolidPrimitives.MakeCylinder(r, width, new Point3d(0, 0, width * 0.5));
                var flange1 = CadSolidPrimitives.MakeCylinder(r + 5.0, 4.0, new Point3d(0, 0, 2.0));
                var flange2 = CadSolidPrimitives.MakeCylinder(r + 5.0, 4.0, new Point3d(0, 0, width - 2.0));
                CadSolidPrimitives.Unite(body, flange1);
                CadSolidPrimitives.Unite(body, flange2);

                var bore = CadSolidPrimitives.MakeCylinder(boreDia * 0.5, width + 6.0, new Point3d(0, 0, width * 0.5));
                CadSolidPrimitives.Subtract(body, bore);
                body.TransformBy(Matrix3d.Displacement(center.GetAsVector()));

                return CadSolidPrimitives.SavePart(
                    db, tr, body, TransLayer, 5,
                    "Pulley",
                    $"Puly D{diameter:F0}x{width:F0} d={boreDia:F0}",
                    p, groupTag);
            }

            var c = new Circle(center, Vector3d.ZAxis, diameter * 0.5);
            return CadSolidPrimitives.SavePart(db, tr, c, TransLayer, 5, "Pulley2D", $"Puly 2D D{diameter:F0}", p, groupTag);
        }

        public static ObjectId GenerateSprocket(
            Database db, Transaction tr, SprocketParams p, Point3d center, string groupTag = "")
        {
            double pitchR = p.Pitch / (2.0 * Math.Sin(Math.PI / p.TeethCount));
            double outerR = pitchR + 0.3 * p.Pitch;
            double rootR = Math.Max(p.BoreDiameter * 0.6, pitchR - 0.35 * p.Pitch);
            var pline = BuildGearOutline(p.TeethCount, rootR, outerR, 0.32);

            if (p.Is3D)
            {
                var sprocket = CadSolidPrimitives.ExtrudePolyline(pline, p.Thickness)
                    ?? CadSolidPrimitives.MakeCylinder(outerR, p.Thickness, new Point3d(0, 0, p.Thickness * 0.5));
                pline.Dispose();

                var hub = CadSolidPrimitives.MakeCylinder(p.BoreDiameter * 0.9, p.Thickness * 2.2,
                    new Point3d(0, 0, p.Thickness * 1.1));
                CadSolidPrimitives.Unite(sprocket, hub);

                var bore = CadSolidPrimitives.MakeCylinder(p.BoreDiameter * 0.5, p.Thickness * 3.0,
                    new Point3d(0, 0, p.Thickness));
                CadSolidPrimitives.Subtract(sprocket, bore);

                sprocket.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, sprocket, TransLayer, 30,
                    "Sprocket",
                    $"Đĩa xích P={p.Pitch:F1} Z={p.TeethCount} d={p.BoreDiameter:F0}",
                    p, groupTag);
            }

            pline.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
            return CadSolidPrimitives.SavePart(db, tr, pline, TransLayer, 30, "Sprocket2D", $"Đĩa xích 2D Z={p.TeethCount}", p, groupTag);
        }

        public static ObjectId GenerateCoupling(
            Database db, Transaction tr, CouplingParams p, Point3d center, string groupTag = "")
        {
            if (p.Is3D)
            {
                double r = p.OuterDiameter * 0.5;
                double hubLen = p.Length * 0.36;
                var h1 = CadSolidPrimitives.MakeCylinder(r, hubLen, new Point3d(0, 0, hubLen * 0.5), ExtrudeAxis.X);
                var spider = CadSolidPrimitives.MakeCylinder(r * 0.92, p.Length * 0.28, new Point3d(p.Length * 0.5, 0, 0), ExtrudeAxis.X);
                var h2 = CadSolidPrimitives.MakeCylinder(r, hubLen, new Point3d(p.Length - hubLen * 0.5, 0, 0), ExtrudeAxis.X);
                CadSolidPrimitives.Unite(h1, spider);
                CadSolidPrimitives.Unite(h1, h2);

                var bore = CadSolidPrimitives.MakeCylinder(p.BoreDiameter * 0.5, p.Length + 6.0, new Point3d(p.Length * 0.5, 0, 0), ExtrudeAxis.X);
                CadSolidPrimitives.Subtract(h1, bore);
                h1.TransformBy(Matrix3d.Displacement(center.GetAsVector()));

                return CadSolidPrimitives.SavePart(
                    db, tr, h1, TransLayer, 6,
                    "Coupling",
                    $"Khớp nối trục D{p.OuterDiameter:F0}xL{p.Length:F0} d={p.BoreDiameter:F0}",
                    p, groupTag);
            }

            var rect = CadSolidPrimitives.MakeBox(p.Length, p.OuterDiameter, 1.0, new Point3d(center.X + p.Length * 0.5, center.Y, center.Z));
            return CadSolidPrimitives.SavePart(db, tr, rect, TransLayer, 6, "Coupling2D", $"Khớp nối D{p.OuterDiameter:F0}", p, groupTag);
        }

        public static ObjectId GenerateGearbox(
            Database db, Transaction tr, GearboxParams p, Point3d baseCenter, string groupTag = "")
        {
            if (p.Is3D)
            {
                var body = CadSolidPrimitives.MakeBox(p.BodyLength, p.BodyWidth, p.BodyHeight,
                    new Point3d(0, 0, p.BodyHeight * 0.5));
                var flangeBase = CadSolidPrimitives.MakeBox(p.BodyLength + 36, p.BodyWidth + 36, 14.0,
                    new Point3d(0, 0, 7.0));
                CadSolidPrimitives.Unite(body, flangeBase);

                // Input shaft (+X) & Output shaft (+Y)
                var inShaft = CadSolidPrimitives.MakeCylinder(p.InputShaftDia * 0.5, 50.0,
                    new Point3d(p.BodyLength * 0.5 + 25.0, 0, p.BodyHeight * 0.4), ExtrudeAxis.X);
                var outShaft = CadSolidPrimitives.MakeCylinder(p.OutputShaftDia * 0.5, 65.0,
                    new Point3d(0, p.BodyWidth * 0.5 + 32.5, p.BodyHeight * 0.65), ExtrudeAxis.Y);
                CadSolidPrimitives.Unite(body, inShaft);
                CadSolidPrimitives.Unite(body, outShaft);

                body.TransformBy(Matrix3d.Displacement(baseCenter.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, body, TransLayer, 140,
                    "Gearbox",
                    $"Hộp giảm tốc i={p.Ratio:F0} ({p.BodyLength:F0}x{p.BodyWidth:F0}x{p.BodyHeight:F0})",
                    p, groupTag);
            }

            var c = new Circle(baseCenter, Vector3d.ZAxis, p.BodyWidth * 0.5);
            return CadSolidPrimitives.SavePart(db, tr, c, TransLayer, 140, "Gearbox2D", $"Hộp giảm tốc i={p.Ratio:F0}", p, groupTag);
        }

        private static Polyline BuildGearOutline(int teeth, double rootR, double outerR, double toothRatio)
        {
            var pline = new Polyline();
            double step = 2.0 * Math.PI / teeth;
            int idx = 0;
            for (int i = 0; i < teeth; i++)
            {
                double a0 = i * step;
                double a1 = a0 + step * (0.5 - toothRatio * 0.5);
                double a2 = a0 + step * (0.5 - toothRatio * 0.28);
                double a3 = a0 + step * (0.5 + toothRatio * 0.28);
                double a4 = a0 + step * (0.5 + toothRatio * 0.5);

                pline.AddVertexAt(idx++, new Point2d(rootR * Math.Cos(a0), rootR * Math.Sin(a0)), 0, 0, 0);
                pline.AddVertexAt(idx++, new Point2d(rootR * Math.Cos(a1), rootR * Math.Sin(a1)), 0, 0, 0);
                pline.AddVertexAt(idx++, new Point2d(outerR * Math.Cos(a2), outerR * Math.Sin(a2)), 0, 0, 0);
                pline.AddVertexAt(idx++, new Point2d(outerR * Math.Cos(a3), outerR * Math.Sin(a3)), 0, 0, 0);
                pline.AddVertexAt(idx++, new Point2d(rootR * Math.Cos(a4), rootR * Math.Sin(a4)), 0, 0, 0);
            }
            pline.Closed = true;
            return pline;
        }

        private static Polyline BuildBeltLoop(Point3d c1, Point3d c2, double r1, double r2)
        {
            double dx = c2.X - c1.X;
            double dy = c2.Y - c1.Y;
            double dist = Math.Max(1.0, Math.Sqrt(dx * dx + dy * dy));
            double baseAngle = Math.Atan2(dy, dx);
            double alpha = Math.Asin(Math.Clamp((r1 - r2) / dist, -0.95, 0.95));

            double t1Top = baseAngle + Math.PI * 0.5 - alpha;
            double t1Bot = baseAngle - Math.PI * 0.5 + alpha;
            double t2Top = baseAngle + Math.PI * 0.5 - alpha;
            double t2Bot = baseAngle - Math.PI * 0.5 + alpha;

            var p1Top = new Point2d(c1.X + r1 * Math.Cos(t1Top), c1.Y + r1 * Math.Sin(t1Top));
            var p2Top = new Point2d(c2.X + r2 * Math.Cos(t2Top), c2.Y + r2 * Math.Sin(t2Top));
            var p2Bot = new Point2d(c2.X + r2 * Math.Cos(t2Bot), c2.Y + r2 * Math.Sin(t2Bot));
            var p1Bot = new Point2d(c1.X + r1 * Math.Cos(t1Bot), c1.Y + r1 * Math.Sin(t1Bot));

            var pl = new Polyline();
            pl.AddVertexAt(0, p1Top, 0, 0, 0);
            pl.AddVertexAt(1, p2Top, -Math.Tan((t2Top - t2Bot) * 0.25), 0, 0);
            pl.AddVertexAt(2, p2Bot, 0, 0, 0);
            pl.AddVertexAt(3, p1Bot, -Math.Tan((Math.PI * 2 - (t1Top - t1Bot)) * 0.25), 0, 0);
            pl.Closed = true;
            return pl;
        }
    }
}
