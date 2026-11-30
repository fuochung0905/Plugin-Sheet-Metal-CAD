using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace SheetMetalLaser.Core
{
    public class BendParameter
    {
        public double Thickness { get; set; } = 2.0;       // mm
        public double BendRadius { get; set; } = 2.0;      // mm (Internal radius)
        public double BendAngleDeg { get; set; } = 90.0;    // Degrees
        public double KFactor { get; set; } = 0.44;         // Neutral axis factor (0.33 to 0.50)
        public double Flange1Length { get; set; } = 100.0;  // mm (Outside dimension)
        public double Flange2Length { get; set; } = 80.0;   // mm (Outside dimension)
        public double Width { get; set; } = 150.0;          // mm (Bend length)
    }

    public class UnfoldResult
    {
        public double BendAllowance { get; set; }
        public double Setback { get; set; }
        public double BendDeduction { get; set; }
        public double DevelopedLength { get; set; }
        public double Width { get; set; }
        public ObjectId BlankId { get; set; }
        public ObjectId BendLineId { get; set; }
    }

    public static class SheetMetalUnfolder
    {
        public static UnfoldResult CalculateAndGenerateBlank(Database db, Transaction tr, BendParameter param, Point3d insertPoint)
        {
            double T = param.Thickness;
            double R = param.BendRadius;
            double angleRad = param.BendAngleDeg * Math.PI / 180.0;
            double K = param.KFactor;

            // DIN 6935 Bend Allowance: BA = (pi/180) * (R + K * T) * Angle
            double BA = angleRad * (R + K * T);

            // Outside Setback: OSSB = (R + T) * tan(Angle / 2)
            double OSSB = (R + T) * Math.Tan(angleRad * 0.5);

            // Bend Deduction: BD = 2 * OSSB - BA
            double BD = 2.0 * OSSB - BA;

            // Total Developed Flat Blank Length:
            // L_flat = Flange1_outside + Flange2_outside - BD
            double developedLength = param.Flange1Length + param.Flange2Length - BD;
            double bendPos = param.Flange1Length - OSSB + (BA * 0.5);

            var result = new UnfoldResult
            {
                BendAllowance = BA,
                Setback = OSSB,
                BendDeduction = BD,
                DevelopedLength = developedLength,
                Width = param.Width
            };

            // Create AutoCAD Entities
            string partLayer = LayerHelper.EnsureLayer(db, tr, "LASER_PARTS", 3).ToString(); // Green
            string bendLayer = LayerHelper.EnsureLayer(db, tr, "LASER_BEND_LINES", 6).ToString(); // Magenta

            // 1. Outer flat blank rectangle polyline
            var blank = new Polyline();
            double x0 = insertPoint.X;
            double y0 = insertPoint.Y;
            double x1 = x0 + developedLength;
            double y1 = y0 + param.Width;

            blank.AddVertexAt(0, new Point2d(x0, y0), 0, 0, 0);
            blank.AddVertexAt(1, new Point2d(x1, y0), 0, 0, 0);
            blank.AddVertexAt(2, new Point2d(x1, y1), 0, 0, 0);
            blank.AddVertexAt(3, new Point2d(x0, y1), 0, 0, 0);
            blank.Closed = true;
            blank.Layer = "LASER_PARTS";

            result.BlankId = db.AppendToModelSpace(tr, blank);

            // 2. Bend centerline
            var bendLine = new Line(new Point3d(x0 + bendPos, y0, 0), new Point3d(x0 + bendPos, y1, 0))
            {
                Layer = "LASER_BEND_LINES"
            };
            result.BendLineId = db.AppendToModelSpace(tr, bendLine);

            // 3. Annotation MText
            var note = new MText
            {
                Contents = $"BEND UP {param.BendAngleDeg:F0}° R={R:F1} (K={K:F2})\\PBA={BA:F2}mm | Flat L={developedLength:F2}mm",
                Location = new Point3d(x0 + bendPos + 5, y0 + (param.Width * 0.5), 0),
                TextHeight = 3.5,
                Color = Color.FromColorIndex(ColorMethod.ByAci, 2) // Yellow
            };
            db.AppendToModelSpace(tr, note);

            return result;
        }
    }
}
