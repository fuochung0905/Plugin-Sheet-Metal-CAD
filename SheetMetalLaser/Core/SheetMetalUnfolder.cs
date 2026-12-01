using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.SheetMetal;
using Cad.Geometry.SheetMetal;

namespace SheetMetalLaser.Core
{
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
        public static UnfoldResult CalculateAndGenerateBlank(
            Database db,
            Transaction tr,
            BendParameter param,
            Point3d insertPoint,
            bool bendUp = true)
        {
            var metrics = SheetMetalUnfoldCalculator.Calculate(param);

            var result = new UnfoldResult
            {
                BendAllowance = metrics.BendAllowance,
                Setback = metrics.Setback,
                BendDeduction = metrics.BendDeduction,
                DevelopedLength = metrics.DevelopedLength,
                Width = metrics.Width
            };

            LayerHelper.EnsureLayer(db, tr, "LASER_PARTS", 3);
            LayerHelper.EnsureLayer(db, tr, "LASER_BEND_LINES", 6);

            double x0 = insertPoint.X;
            double y0 = insertPoint.Y;
            double x1 = x0 + metrics.DevelopedLength;
            double y1 = y0 + param.Width;

            var blank = new Polyline();
            blank.AddVertexAt(0, new Point2d(x0, y0), 0, 0, 0);
            blank.AddVertexAt(1, new Point2d(x1, y0), 0, 0, 0);
            blank.AddVertexAt(2, new Point2d(x1, y1), 0, 0, 0);
            blank.AddVertexAt(3, new Point2d(x0, y1), 0, 0, 0);
            blank.Closed = true;
            blank.Layer = "LASER_PARTS";

            result.BlankId = db.AppendToModelSpace(tr, blank);
            XRecordMetadataHelper.AttachMetadata(
                db, tr, result.BlankId,
                CadModuleKind.SheetMetal,
                "UnfoldedBlank",
                $"Phôi chấn {metrics.DevelopedLength:F1}x{param.Width:F0} t={param.Thickness:F1}",
                "LASER_PARTS",
                param);

            var bendLine = new Line(new Point3d(x0 + metrics.BendLineOffset, y0, 0), new Point3d(x0 + metrics.BendLineOffset, y1, 0))
            {
                Layer = "LASER_BEND_LINES"
            };
            result.BendLineId = db.AppendToModelSpace(tr, bendLine);

            string dirLabel = bendUp ? "BEND UP" : "BEND DOWN";
            var note = new MText
            {
                Contents = $"{dirLabel} {param.BendAngleDeg:F0}° R={param.BendRadius:F1} (K={param.KFactor:F2})\\PBA={metrics.BendAllowance:F2}mm | Flat L={metrics.DevelopedLength:F2}mm",
                Location = new Point3d(x0 + metrics.BendLineOffset + 5, y0 + (param.Width * 0.5), 0),
                TextHeight = 3.5,
                Color = Color.FromColorIndex(ColorMethod.ByAci, bendUp ? (short)2 : (short)6)
            };
            db.AppendToModelSpace(tr, note);

            return result;
        }
    }
}
