using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class PneumaticEngine
    {
        private const string PneuLayer = "MECH_PNEUMATIC";

        public static ObjectId GenerateCylinder(
            Database db, Transaction tr, PneumaticCylinderParams p, Point3d basePt, string groupTag = "")
        {
            double bodyDia = p.BoreDiameter * (p.IsHydraulic ? 1.32 : 1.24);
            double bodyLen = p.Stroke + (p.IsHydraulic ? 90.0 : 68.0);
            double capThick = p.IsHydraulic ? 22.0 : 16.0;
            double rodExt = Math.Max(25.0, p.Stroke * Math.Clamp(p.ExtendedRatio, 0.1, 1.0) + 30.0);

            if (p.Is3D)
            {
                var barrel = p.IsHydraulic
                    ? CadSolidPrimitives.MakeCylinder(bodyDia * 0.5, bodyLen, new Point3d(bodyLen * 0.5, 0, 0), ExtrudeAxis.X)
                    : CadSolidPrimitives.MakeBox(bodyLen, bodyDia, bodyDia, new Point3d(bodyLen * 0.5, 0, 0));

                var frontCap = CadSolidPrimitives.MakeBox(capThick, bodyDia * 1.1, bodyDia * 1.1,
                    new Point3d(bodyLen - capThick * 0.5, 0, 0));
                var rearCap = CadSolidPrimitives.MakeBox(capThick, bodyDia * 1.1, bodyDia * 1.1,
                    new Point3d(capThick * 0.5, 0, 0));
                CadSolidPrimitives.Unite(barrel, frontCap);
                CadSolidPrimitives.Unite(barrel, rearCap);

                var rod = CadSolidPrimitives.MakeCylinder(p.RodDiameter * 0.5, rodExt,
                    new Point3d(bodyLen + rodExt * 0.5, 0, 0), ExtrudeAxis.X);
                CadSolidPrimitives.Unite(barrel, rod);

                // Thread tip
                var tip = CadSolidPrimitives.MakeCylinder(p.RodDiameter * 0.38, 18.0,
                    new Point3d(bodyLen + rodExt + 9.0, 0, 0), ExtrudeAxis.X);
                CadSolidPrimitives.Unite(barrel, tip);

                barrel.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));
                string kind = p.IsHydraulic ? "HydraulicCylinder" : "PneumaticCylinder";
                string label = p.IsHydraulic
                    ? $"Xi lanh thủy lực D{p.BoreDiameter:F0}x{p.Stroke:F0}"
                    : $"Xi lanh khí nén D{p.BoreDiameter:F0}x{p.Stroke:F0}";

                return CadSolidPrimitives.SavePart(
                    db, tr, barrel, PneuLayer, p.IsHydraulic ? (short)30 : (short)140,
                    kind, label, p, groupTag);
            }

            var rect = new Polyline();
            rect.AddVertexAt(0, new Point2d(basePt.X, basePt.Y - bodyDia * 0.5), 0, 0, 0);
            rect.AddVertexAt(1, new Point2d(basePt.X + bodyLen, basePt.Y - bodyDia * 0.5), 0, 0, 0);
            rect.AddVertexAt(2, new Point2d(basePt.X + bodyLen, basePt.Y + bodyDia * 0.5), 0, 0, 0);
            rect.AddVertexAt(3, new Point2d(basePt.X, basePt.Y + bodyDia * 0.5), 0, 0, 0);
            rect.Closed = true;
            return CadSolidPrimitives.SavePart(db, tr, rect, PneuLayer, 140, "Cylinder2D", $"Xi lanh 2D D{p.BoreDiameter:F0}x{p.Stroke:F0}", p, groupTag);
        }

        public static ObjectId GenerateSolenoidValve(
            Database db, Transaction tr, SolenoidValveParams p, Point3d basePt, string groupTag = "")
        {
            if (p.Is3D)
            {
                var body = CadSolidPrimitives.MakeBox(p.BodyLength, p.BodyWidth, p.BodyHeight,
                    new Point3d(0, 0, p.BodyHeight * 0.5));
                var coil1 = CadSolidPrimitives.MakeBox(28.0, p.BodyWidth * 1.15, p.BodyHeight * 1.05,
                    new Point3d(-p.BodyLength * 0.5 - 14.0, 0, p.BodyHeight * 0.52));
                CadSolidPrimitives.Unite(body, coil1);

                if (p.DualCoil)
                {
                    var coil2 = CadSolidPrimitives.MakeBox(28.0, p.BodyWidth * 1.15, p.BodyHeight * 1.05,
                        new Point3d(p.BodyLength * 0.5 + 14.0, 0, p.BodyHeight * 0.52));
                    CadSolidPrimitives.Unite(body, coil2);
                }

                body.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, body, PneuLayer, 5,
                    "SolenoidValve",
                    $"Van điện từ {p.SpecName}",
                    p, groupTag);
            }

            var pl = CadSolidPrimitives.MakeBox(p.BodyLength, p.BodyWidth, 1.0, basePt);
            return CadSolidPrimitives.SavePart(db, tr, pl, PneuLayer, 5, "SolenoidValve2D", $"Van điện từ 2D {p.SpecName}", p, groupTag);
        }

        public static ObjectId GenerateFrlUnit(
            Database db, Transaction tr, FrlUnitParams p, Point3d basePt, string groupTag = "")
        {
            if (p.Is3D)
            {
                var manifold = CadSolidPrimitives.MakeBox(p.Width, 48.0, 42.0,
                    new Point3d(0, 0, p.Height * 0.78));
                var filterBowl = CadSolidPrimitives.MakeCylinder(22.0, p.Height * 0.55,
                    new Point3d(-p.Width * 0.25, 0, p.Height * 0.42));
                var lubBowl = CadSolidPrimitives.MakeCylinder(22.0, p.Height * 0.55,
                    new Point3d(p.Width * 0.25, 0, p.Height * 0.42));
                var knob = CadSolidPrimitives.MakeCylinder(14.0, 26.0,
                    new Point3d(0, 0, p.Height * 0.94));
                CadSolidPrimitives.Unite(manifold, filterBowl);
                CadSolidPrimitives.Unite(manifold, lubBowl);
                CadSolidPrimitives.Unite(manifold, knob);

                if (p.IncludeGauge)
                {
                    var gauge = CadSolidPrimitives.MakeCylinder(18.0, 14.0,
                        new Point3d(0, -30.0, p.Height * 0.78), ExtrudeAxis.Y);
                    CadSolidPrimitives.Unite(manifold, gauge);
                }

                manifold.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, manifold, PneuLayer, 4,
                    "FRLUnit",
                    $"Bộ lọc điều áp {p.SpecName}",
                    p, groupTag);
            }

            var box = CadSolidPrimitives.MakeBox(p.Width, 48.0, 1.0, basePt);
            return CadSolidPrimitives.SavePart(db, tr, box, PneuLayer, 4, "FRLUnit2D", $"Bộ FRL 2D {p.SpecName}", p, groupTag);
        }
    }
}
