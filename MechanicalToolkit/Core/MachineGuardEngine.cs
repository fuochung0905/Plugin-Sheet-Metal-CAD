using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    /// <summary>
    /// Sinh các linh kiện phụ trợ Khung máy (MF_*): tấm thép, cắt vát 45°, ke góc nhôm, T-Nut, nắp bít,
    /// giá đỡ có gân tăng cứng, bánh xe máy, tấm che, kính quan sát, lưới bảo vệ và bản lề/khóa.
    /// </summary>
    public static class MachineGuardEngine
    {
        private const string FrameLayer = "MECH_FRAME";
        private const string GuardLayer = "MECH_GUARD";
        private const string BracketLayer = "MECH_BRACKET";
        private const string CasterLayer = "MECH_CASTER";
        private const string FastenerLayer = "MECH_FASTENER";

        public static ObjectId GenerateSteelPlate(
            Database db,
            Transaction tr,
            double width,
            double height,
            double thickness,
            Point3d basePt,
            string holeOption = "CornerBolts",
            string groupTag = "")
        {
            var plate = CadSolidPrimitives.MakeBox(width, height, thickness,
                new Point3d(basePt.X + width * 0.5, basePt.Y + height * 0.5, basePt.Z + thickness * 0.5));

            if (holeOption != "None" && width >= 80 && height >= 80)
            {
                double inset = Math.Min(25.0, Math.Min(width, height) * 0.15);
                double[,] corners =
                {
                    { basePt.X + inset, basePt.Y + inset },
                    { basePt.X + width - inset, basePt.Y + inset },
                    { basePt.X + inset, basePt.Y + height - inset },
                    { basePt.X + width - inset, basePt.Y + height - inset }
                };
                for (int i = 0; i < 4; i++)
                {
                    var boltHole = CadSolidPrimitives.MakeCylinder(4.5, thickness + 6.0,
                        new Point3d(corners[i, 0], corners[i, 1], basePt.Z + thickness * 0.5));
                    CadSolidPrimitives.Subtract(plate, boltHole);
                }

                if (holeOption == "VentAndCable" && width >= 160 && height >= 160)
                {
                    // Cable pass-through hole
                    var cableHole = CadSolidPrimitives.MakeCylinder(20.0, thickness + 6.0,
                        new Point3d(basePt.X + width * 0.25, basePt.Y + height * 0.5, basePt.Z + thickness * 0.5));
                    CadSolidPrimitives.Subtract(plate, cableHole);

                    // 3 ventilation slots
                    for (int s = -1; s <= 1; s++)
                    {
                        var slot = CadSolidPrimitives.MakeBox(width * 0.28, 12.0, thickness + 6.0,
                            new Point3d(basePt.X + width * 0.68, basePt.Y + height * 0.5 + s * 28.0, basePt.Z + thickness * 0.5));
                        CadSolidPrimitives.Subtract(plate, slot);
                    }
                }
            }

            return CadSolidPrimitives.SavePart(
                db, tr, plate, FrameLayer, 252,
                "SteelPlate",
                $"Thép tấm {width:F0}x{height:F0}xt={thickness:F0} ({holeOption})",
                new { width, height, thickness, holeOption }, groupTag);
        }

        public static ObjectId GenerateMiteredTube(
            Database db, Transaction tr, double width, double height, double length, Point3d startPt, string groupTag = "")
        {
            // Extrude side profile with 45-deg mitered ends along X, thickness = height along Y
            double miter = Math.Min(width, length * 0.25);
            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(0, 0), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(length, 0), 0, 0, 0);
            pl.AddVertexAt(2, new Point2d(length - miter, width), 0, 0, 0);
            pl.AddVertexAt(3, new Point2d(miter, width), 0, 0, 0);
            pl.Closed = true;

            var solid = CadSolidPrimitives.ExtrudePolyline(pl, height)
                ?? CadSolidPrimitives.MakeBox(length, height, width, new Point3d(length * 0.5, height * 0.5, width * 0.5));
            pl.Dispose();

            // Rotate so profile lies in X-Z plane
            solid.TransformBy(Matrix3d.Rotation(Math.PI * 0.5, Vector3d.XAxis, Point3d.Origin));
            solid.TransformBy(Matrix3d.Displacement(startPt.GetAsVector()));

            return CadSolidPrimitives.SavePart(
                db, tr, solid, FrameLayer, 3,
                "MiteredTube45",
                $"Thép hộp vát 45° {width:F0}x{height:F0} L={length:F0}",
                new { width, height, length }, groupTag);
        }

        public static ObjectId GenerateAluCornerBracket(
            Database db, Transaction tr, double size, Point3d basePt, string groupTag = "")
        {
            double t = 5.0;
            var leg1 = CadSolidPrimitives.MakeBox(size, size * 0.9, t, new Point3d(size * 0.5, 0, t * 0.5));
            var leg2 = CadSolidPrimitives.MakeBox(t, size * 0.9, size, new Point3d(t * 0.5, 0, size * 0.5));
            var rib = CadSolidPrimitives.MakeBox(size * 0.55, 6.0, size * 0.55, new Point3d(size * 0.35, 0, size * 0.35));
            CadSolidPrimitives.Unite(leg1, leg2);
            CadSolidPrimitives.Unite(leg1, rib);
            leg1.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));

            return CadSolidPrimitives.SavePart(
                db, tr, leg1, BracketLayer, 254,
                "AluCornerBracket",
                $"Ke góc nhôm {size:F0}x{size:F0}",
                new { size }, groupTag);
        }

        public static ObjectId GenerateTNutBolt(
            Database db, Transaction tr, double threadDia, Point3d basePt, string groupTag = "")
        {
            var tHead = CadSolidPrimitives.MakeBox(18.0, 10.0, 5.0, new Point3d(0, 0, 2.5));
            var neck = CadSolidPrimitives.MakeBox(8.0, 8.0, 4.0, new Point3d(0, 0, 6.0));
            var bolt = CadSolidPrimitives.MakeCylinder(threadDia * 0.5, 16.0, new Point3d(0, 0, 14.0));
            var cap = CadSolidPrimitives.MakeCylinder(threadDia * 0.85, 6.0, new Point3d(0, 0, 25.0));
            CadSolidPrimitives.Unite(tHead, neck);
            CadSolidPrimitives.Unite(tHead, bolt);
            CadSolidPrimitives.Unite(tHead, cap);
            tHead.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));

            return CadSolidPrimitives.SavePart(
                db, tr, tHead, FastenerLayer, 4,
                "TNutAssembly",
                $"T-Nut + Bulong M{threadDia:F0}",
                new { threadDia }, groupTag);
        }

        public static ObjectId GenerateAluEndCap(
            Database db, Transaction tr, double size, Point3d basePt, string groupTag = "")
        {
            var cap = CadSolidPrimitives.MakeBox(size, size, 4.0, new Point3d(0, 0, 2.0));
            var plug = CadSolidPrimitives.MakeCylinder(3.4, 8.0, new Point3d(0, 0, -4.0));
            CadSolidPrimitives.Unite(cap, plug);
            cap.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));

            return CadSolidPrimitives.SavePart(
                db, tr, cap, FrameLayer, 8,
                "AluEndCap",
                $"Nắp bít đầu nhôm {size:F0}x{size:F0}",
                new { size }, groupTag);
        }

        public static ObjectId GenerateSupportBracket(
            Database db, Transaction tr, double length, double height, double width, Point3d basePt, string groupTag = "")
        {
            double t = 8.0;
            var basePlate = CadSolidPrimitives.MakeBox(length, width, t, new Point3d(length * 0.5, 0, t * 0.5));
            var vertPlate = CadSolidPrimitives.MakeBox(t, width, height, new Point3d(t * 0.5, 0, height * 0.5));
            CadSolidPrimitives.Unite(basePlate, vertPlate);

            // Triangular rib
            var ribPl = new Polyline();
            ribPl.AddVertexAt(0, new Point2d(t, t), 0, 0, 0);
            ribPl.AddVertexAt(1, new Point2d(length * 0.85, t), 0, 0, 0);
            ribPl.AddVertexAt(2, new Point2d(t, height * 0.85), 0, 0, 0);
            ribPl.Closed = true;
            var rib = CadSolidPrimitives.ExtrudePolyline(ribPl, 8.0);
            ribPl.Dispose();
            if (rib != null)
            {
                rib.TransformBy(Matrix3d.Rotation(Math.PI * 0.5, Vector3d.XAxis, Point3d.Origin));
                rib.TransformBy(Matrix3d.Displacement(new Vector3d(0, 4.0, 0)));
                CadSolidPrimitives.Unite(basePlate, rib);
            }

            basePlate.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));
            return CadSolidPrimitives.SavePart(
                db, tr, basePlate, BracketLayer, 4,
                "SupportBracket",
                $"Giá đỡ tăng cứng {length:F0}x{width:F0}x{height:F0}",
                new { length, height, width }, groupTag);
        }

        public static ObjectId GenerateCasterWheel(
            Database db, Transaction tr, double wheelDia, double wheelWidth, Point3d basePt, string groupTag = "")
        {
            double r = wheelDia * 0.5;
            double zCenter = r;
            var wheel = CadSolidPrimitives.MakeCylinder(r, wheelWidth, new Point3d(0, 0, zCenter), ExtrudeAxis.Y);
            var fork = CadSolidPrimitives.MakeBox(wheelDia * 0.7, wheelWidth + 14.0, r + 18.0,
                new Point3d(0, 0, zCenter + (r + 18.0) * 0.5));
            var topPlate = CadSolidPrimitives.MakeBox(wheelDia * 1.05, wheelDia * 0.85, 8.0,
                new Point3d(0, 0, wheelDia + 22.0));
            CadSolidPrimitives.Unite(wheel, fork);
            CadSolidPrimitives.Unite(wheel, topPlate);
            wheel.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));

            return CadSolidPrimitives.SavePart(
                db, tr, wheel, CasterLayer, 8,
                "CasterWheel",
                $"Bánh xe chịu tải D{wheelDia:F0}x{wheelWidth:F0}",
                new { wheelDia, wheelWidth }, groupTag);
        }

        public static ObjectId GenerateSafetyGuard(
            Database db, Transaction tr, string guardKind, double width, double height, Point3d basePt, string groupTag = "")
        {
            double frameT = 25.0;
            var frame = CadSolidPrimitives.MakeBox(width, frameT, height, new Point3d(width * 0.5, 0, height * 0.5));
            var opening = CadSolidPrimitives.MakeBox(width - 50.0, frameT + 6.0, height - 50.0, new Point3d(width * 0.5, 0, height * 0.5));
            CadSolidPrimitives.Subtract(frame, opening);

            if (guardKind == "Mesh")
            {
                int cols = Math.Max(3, (int)(width / 80.0));
                int rows = Math.Max(3, (int)(height / 80.0));
                for (int c = 1; c < cols; c++)
                {
                    double x = width * c / cols;
                    var bar = CadSolidPrimitives.MakeBox(4.0, 4.0, height - 50.0, new Point3d(x, 0, height * 0.5));
                    CadSolidPrimitives.Unite(frame, bar);
                }
                for (int r = 1; r < rows; r++)
                {
                    double z = height * r / rows;
                    var bar = CadSolidPrimitives.MakeBox(width - 50.0, 4.0, 4.0, new Point3d(width * 0.5, 0, z));
                    CadSolidPrimitives.Unite(frame, bar);
                }
            }
            else
            {
                double paneThick = guardKind == "Window" ? 5.0 : 3.0;
                var pane = CadSolidPrimitives.MakeBox(width - 46.0, paneThick, height - 46.0, new Point3d(width * 0.5, 0, height * 0.5));
                CadSolidPrimitives.Unite(frame, pane);
            }

            frame.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));
            short color = guardKind == "Window" ? (short)4 : (short)40;
            string label = guardKind switch
            {
                "Window" => $"Kính quan sát {width:F0}x{height:F0}",
                "Mesh" => $"Lưới bảo vệ {width:F0}x{height:F0}",
                _ => $"Tấm che bảo vệ {width:F0}x{height:F0}"
            };

            return CadSolidPrimitives.SavePart(
                db, tr, frame, GuardLayer, color,
                $"SafetyGuard_{guardKind}", label,
                new { guardKind, width, height }, groupTag);
        }

        public static ObjectId GenerateHingeLatch(
            Database db, Transaction tr, double length, Point3d basePt, string groupTag = "")
        {
            var leaf1 = CadSolidPrimitives.MakeBox(length, 24.0, 4.0, new Point3d(-length * 0.5 - 3, 0, 2.0));
            var leaf2 = CadSolidPrimitives.MakeBox(length, 24.0, 4.0, new Point3d(length * 0.5 + 3, 0, 2.0));
            var pin = CadSolidPrimitives.MakeCylinder(5.0, 28.0, new Point3d(0, 0, 3.0), ExtrudeAxis.Y);
            CadSolidPrimitives.Unite(leaf1, leaf2);
            CadSolidPrimitives.Unite(leaf1, pin);
            leaf1.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));

            return CadSolidPrimitives.SavePart(
                db, tr, leaf1, GuardLayer, 40,
                "HingeLatch",
                $"Bản lề / Khóa cửa che L={length:F0}",
                new { length }, groupTag);
        }
    }
}
