using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class LinearMotionEngine
    {
        private const string LinearLayer = "MECH_LINEAR_MOTION";

        public static List<ObjectId> GenerateLinearGuide(
            Database db, Transaction tr, LinearGuideParams p, Point3d startPt, string groupTag = "")
        {
            var ids = new List<ObjectId>();

            if (p.Is3D)
            {
                var rail = CadSolidPrimitives.MakeBox(p.RailLength, p.RailWidth, p.RailHeight,
                    new Point3d(startPt.X + p.RailLength * 0.5, startPt.Y, startPt.Z + p.RailHeight * 0.5));

                // Groove along sides
                var g1 = CadSolidPrimitives.MakeBox(p.RailLength + 2, 3.0, 4.0,
                    new Point3d(startPt.X + p.RailLength * 0.5, startPt.Y + p.RailWidth * 0.5, startPt.Z + p.RailHeight * 0.6));
                var g2 = CadSolidPrimitives.MakeBox(p.RailLength + 2, 3.0, 4.0,
                    new Point3d(startPt.X + p.RailLength * 0.5, startPt.Y - p.RailWidth * 0.5, startPt.Z + p.RailHeight * 0.6));
                CadSolidPrimitives.Subtract(rail, g1);
                CadSolidPrimitives.Subtract(rail, g2);

                ids.Add(CadSolidPrimitives.SavePart(
                    db, tr, rail, LinearLayer, 252,
                    $"LinearRail_{p.Series}",
                    $"Ray trượt {p.Series} L={p.RailLength:F0}",
                    p, groupTag));

                int blocks = Math.Max(1, p.BlockCount);
                for (int i = 0; i < blocks; i++)
                {
                    double bx = startPt.X + (p.RailLength / (blocks + 1)) * (i + 1);
                    double bh = p.RailHeight * 1.4;
                    var block = CadSolidPrimitives.MakeBox(p.BlockLength, p.BlockWidth, bh,
                        new Point3d(bx, startPt.Y, startPt.Z + p.RailHeight * 0.4 + bh * 0.5));
                    ids.Add(CadSolidPrimitives.SavePart(
                        db, tr, block, LinearLayer, 10,
                        $"LinearBlock_{p.Series}",
                        $"Con trượt {p.Series} ({p.BlockLength:F0}x{p.BlockWidth:F0})",
                        p, groupTag));
                }
            }
            else
            {
                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(startPt.X, startPt.Y - p.RailWidth * 0.5), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(startPt.X + p.RailLength, startPt.Y - p.RailWidth * 0.5), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(startPt.X + p.RailLength, startPt.Y + p.RailWidth * 0.5), 0, 0, 0);
                pl.AddVertexAt(3, new Point2d(startPt.X, startPt.Y + p.RailWidth * 0.5), 0, 0, 0);
                pl.Closed = true;
                ids.Add(CadSolidPrimitives.SavePart(db, tr, pl, LinearLayer, 252, $"LinearRail2D_{p.Series}", $"Ray trượt 2D {p.Series}", p, groupTag));
            }

            return ids;
        }

        public static List<ObjectId> GenerateBallScrew(
            Database db, Transaction tr, BallScrewParams p, Point3d startPt, string groupTag = "")
        {
            var ids = new List<ObjectId>();

            if (p.Is3D)
            {
                var screw = CadSolidPrimitives.MakeCylinder(p.ScrewDiameter * 0.5, p.Length,
                    new Point3d(startPt.X + p.Length * 0.5, startPt.Y, startPt.Z), ExtrudeAxis.X);
                ids.Add(CadSolidPrimitives.SavePart(
                    db, tr, screw, LinearLayer, 7,
                    $"BallScrew_{p.SpecName}",
                    $"Vít me bi {p.SpecName} L={p.Length:F0}",
                    p, groupTag));

                double nutX = startPt.X + p.Length * 0.45;
                var nutBody = CadSolidPrimitives.MakeCylinder(p.NutDiameter * 0.5, 45.0,
                    new Point3d(nutX, startPt.Y, startPt.Z), ExtrudeAxis.X);
                var nutFlange = CadSolidPrimitives.MakeCylinder(p.NutFlangeDiameter * 0.5, 10.0,
                    new Point3d(nutX - 22.5, startPt.Y, startPt.Z), ExtrudeAxis.X);
                CadSolidPrimitives.Unite(nutBody, nutFlange);
                ids.Add(CadSolidPrimitives.SavePart(
                    db, tr, nutBody, LinearLayer, 1,
                    $"BallNut_{p.SpecName}",
                    $"Đai ốc vít me {p.SpecName}",
                    p, groupTag));

                if (p.IncludeEndSupports)
                {
                    var bk = CadSolidPrimitives.MakeBox(28.0, p.NutFlangeDiameter, p.NutFlangeDiameter * 0.9,
                        new Point3d(startPt.X + 20.0, startPt.Y, startPt.Z));
                    var bf = CadSolidPrimitives.MakeBox(22.0, p.NutFlangeDiameter, p.NutFlangeDiameter * 0.9,
                        new Point3d(startPt.X + p.Length - 18.0, startPt.Y, startPt.Z));
                    ids.Add(CadSolidPrimitives.SavePart(db, tr, bk, LinearLayer, 250, "SupportBK", "Gối đỡ cố định BK", p, groupTag));
                    ids.Add(CadSolidPrimitives.SavePart(db, tr, bf, LinearLayer, 250, "SupportBF", "Gối đỡ tự do BF", p, groupTag));
                }
            }
            else
            {
                var line = new Line(startPt, new Point3d(startPt.X + p.Length, startPt.Y, startPt.Z));
                ids.Add(CadSolidPrimitives.SavePart(db, tr, line, LinearLayer, 7, $"BallScrew2D_{p.SpecName}", $"Vít me 2D {p.SpecName}", p, groupTag));
            }

            return ids;
        }

        public static ObjectId GenerateBearing(
            Database db, Transaction tr, BearingParams p, Point3d center, string groupTag = "")
        {
            if (p.Is3D)
            {
                var outer = CadSolidPrimitives.MakeCylinder(p.OuterDiameter * 0.5, p.Width,
                    new Point3d(0, 0, 0), ExtrudeAxis.Y);
                var bore = CadSolidPrimitives.MakeCylinder(p.BoreDiameter * 0.5, p.Width + 10.0,
                    new Point3d(0, 0, 0), ExtrudeAxis.Y);

                if (p.IsPillowBlock)
                {
                    double housingW = p.OuterDiameter * 1.35;
                    double baseLen = p.OuterDiameter * 2.5;
                    var housing = CadSolidPrimitives.MakeCylinder(housingW * 0.5, p.Width * 0.85, Point3d.Origin, ExtrudeAxis.Y);
                    var foot = CadSolidPrimitives.MakeBox(baseLen, p.Width * 1.1, p.OuterDiameter * 0.35,
                        new Point3d(0, 0, -p.OuterDiameter * 0.55));
                    CadSolidPrimitives.Unite(housing, foot);
                    CadSolidPrimitives.Unite(housing, outer);
                    CadSolidPrimitives.Subtract(housing, bore);

                    // 2 lỗ bắt bu lông trên chân đế gối đỡ
                    double boltOffsetX = baseLen * 0.36;
                    double boltHoleR = System.Math.Max(4.5, p.BoreDiameter * 0.22);
                    double footZ = -p.OuterDiameter * 0.55;
                    double footH = p.OuterDiameter * 0.45;
                    CadSolidPrimitives.Subtract(housing, CadSolidPrimitives.MakeCylinder(boltHoleR, footH, new Point3d(-boltOffsetX, 0, footZ)));
                    CadSolidPrimitives.Subtract(housing, CadSolidPrimitives.MakeCylinder(boltHoleR, footH, new Point3d(boltOffsetX, 0, footZ)));

                    housing.TransformBy(Matrix3d.Displacement(center.GetAsVector()));

                    return CadSolidPrimitives.SavePart(
                        db, tr, housing, LinearLayer, 3,
                        $"PillowBlock_{p.Designation}",
                        $"Gối đỡ vòng bi {p.Designation} d={p.BoreDiameter:F0}",
                        p, groupTag);
                }

                CadSolidPrimitives.Subtract(outer, bore);
                outer.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, outer, LinearLayer, 3,
                    $"Bearing_{p.Designation}",
                    $"Vòng bi {p.Designation} d={p.BoreDiameter:F0}/D={p.OuterDiameter:F0}",
                    p, groupTag);
            }

            var c = new Circle(center, Vector3d.ZAxis, p.OuterDiameter * 0.5);
            return CadSolidPrimitives.SavePart(db, tr, c, LinearLayer, 3, $"Bearing2D_{p.Designation}", $"Vòng bi 2D {p.Designation}", p, groupTag);
        }
    }
}
