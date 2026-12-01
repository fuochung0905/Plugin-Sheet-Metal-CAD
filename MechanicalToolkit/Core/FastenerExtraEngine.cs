using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class FastenerExtraEngine
    {
        private const string FastenerLayer = "MECH_FASTENER";

        public static ObjectId GenerateCirclip(
            Database db, Transaction tr, CirclipParams p, Point3d center, string groupTag = "")
        {
            double innerR = p.NominalDiameter * 0.47;
            double outerR = p.NominalDiameter * (p.IsInternal ? 0.56 : 0.60);
            double gapAngle = 0.35; // radians open gap

            var pline = new Polyline();
            const int segs = 24;
            double startA = gapAngle * 0.5;
            double endA = Math.PI * 2.0 - gapAngle * 0.5;
            int idx = 0;

            for (int i = 0; i <= segs; i++)
            {
                double a = startA + (endA - startA) * i / segs;
                pline.AddVertexAt(idx++, new Point2d(outerR * Math.Cos(a), outerR * Math.Sin(a)), 0, 0, 0);
            }
            for (int i = segs; i >= 0; i--)
            {
                double a = startA + (endA - startA) * i / segs;
                pline.AddVertexAt(idx++, new Point2d(innerR * Math.Cos(a), innerR * Math.Sin(a)), 0, 0, 0);
            }
            pline.Closed = true;

            if (p.Is3D)
            {
                var clip = CadSolidPrimitives.ExtrudePolyline(pline, p.Thickness)
                    ?? CadSolidPrimitives.MakeCylinder(outerR, p.Thickness, new Point3d(0, 0, p.Thickness * 0.5));
                pline.Dispose();
                clip.TransformBy(Matrix3d.Displacement(center.GetAsVector()));

                return CadSolidPrimitives.SavePart(
                    db, tr, clip, FastenerLayer, 7,
                    p.IsInternal ? "InternalCirclip" : "ExternalCirclip",
                    $"Vòng phe {(p.IsInternal ? "lỗ" : "trục")} D{p.NominalDiameter:F0}",
                    p, groupTag);
            }

            pline.TransformBy(Matrix3d.Displacement(center.GetAsVector()));
            return CadSolidPrimitives.SavePart(
                db, tr, pline, FastenerLayer, 7,
                "Circlip2D",
                $"Vòng phe 2D D{p.NominalDiameter:F0}",
                p, groupTag);
        }

        public static ObjectId GenerateKeyOrPin(
            Database db, Transaction tr, KeyPinParams p, Point3d insertPt, string groupTag = "")
        {
            if (p.Is3D)
            {
                Solid3d ent = p.IsDowelPin
                    ? CadSolidPrimitives.MakeCylinder(p.WidthOrDiameter * 0.5, p.Length, new Point3d(0, 0, p.Length * 0.5))
                    : CadSolidPrimitives.MakeBox(p.Length, p.WidthOrDiameter, p.Height, new Point3d(p.Length * 0.5, 0, p.Height * 0.5));

                ent.TransformBy(Matrix3d.Displacement(insertPt.GetAsVector()));
                string type = p.IsDowelPin ? "DowelPin" : "ParallelKey";
                string name = p.IsDowelPin
                    ? $"Chốt định vị D{p.WidthOrDiameter:F0}x{p.Length:F0}"
                    : $"Then bằng {p.WidthOrDiameter:F0}x{p.Height:F0}x{p.Length:F0}";

                return CadSolidPrimitives.SavePart(db, tr, ent, FastenerLayer, 7, type, name, p, groupTag);
            }

            var pl = new Polyline();
            double hw = p.WidthOrDiameter * 0.5;
            pl.AddVertexAt(0, new Point2d(insertPt.X, insertPt.Y - hw), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(insertPt.X + p.Length, insertPt.Y - hw), 0, 0, 0);
            pl.AddVertexAt(2, new Point2d(insertPt.X + p.Length, insertPt.Y + hw), 0, 0, 0);
            pl.AddVertexAt(3, new Point2d(insertPt.X, insertPt.Y + hw), 0, 0, 0);
            pl.Closed = true;
            return CadSolidPrimitives.SavePart(
                db, tr, pl, FastenerLayer, 7,
                p.IsDowelPin ? "DowelPin2D" : "ParallelKey2D",
                $"Then/Chốt 2D {p.WidthOrDiameter:F0}x{p.Length:F0}",
                p, groupTag);
        }
    }
}
