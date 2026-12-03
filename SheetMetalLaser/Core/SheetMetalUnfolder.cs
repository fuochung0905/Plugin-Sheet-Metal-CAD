using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.SheetMetal;
using Cad.Geometry.SheetMetal;
using Cad.Geometry.Mechanical;
using System;
using System.Collections.Generic;
using System.Linq;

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

        public const string PartLayer = "LASER_PARTS";
        public const string BendLayer = "LASER_BEND_LINES";
        public const string TextLayer = "LASER_TEXT";

        /// <summary>
        /// Dựng phôi phẳng nhiều đường chấn: biên cắt (LASER_PARTS), đường chấn nét đứt (LASER_BEND_LINES),
        /// ghi chú chiều/góc/bán kính từng nhát chấn (LASER_TEXT) và metadata SheetPart cho BOM/báo giá.
        /// </summary>
        public static List<ObjectId> GenerateFlatPattern(
            Database db, Transaction tr, UnfoldOutput res, double width, double thickness,
            string material, Point3d insertPoint, string partName, bool kFromDin)
        {
            var ids = new List<ObjectId>();
            LayerHelper.EnsureLayer(db, tr, PartLayer, 3);
            LayerHelper.EnsureLayer(db, tr, BendLayer, 6);
            LayerHelper.EnsureLayer(db, tr, TextLayer, 2);
            string dashed = TryLoadLinetype(db, tr, "DASHED");

            double L = res.FlatLength, W = width;
            double x0 = insertPoint.X, y0 = insertPoint.Y, z0 = insertPoint.Z;

            var blank = new Polyline();
            blank.AddVertexAt(0, new Point2d(x0, y0), 0, 0, 0);
            blank.AddVertexAt(1, new Point2d(x0 + L, y0), 0, 0, 0);
            blank.AddVertexAt(2, new Point2d(x0 + L, y0 + W), 0, 0, 0);
            blank.AddVertexAt(3, new Point2d(x0, y0 + W), 0, 0, 0);
            blank.Closed = true;
            blank.Elevation = z0;
            blank.Layer = PartLayer;
            var blankId = db.AppendToModelSpace(tr, blank);
            ids.Add(blankId);

            double th = Math.Clamp(Math.Min(W, L) / 20.0, 2.5, 12.0);
            foreach (var b in res.Bends)
            {
                double x = x0 + b.LinePosition;
                var line = new Line(new Point3d(x, y0, z0), new Point3d(x, y0 + W, z0)) { Layer = BendLayer };
                if (!string.IsNullOrEmpty(dashed)) line.Linetype = dashed;
                ids.Add(db.AppendToModelSpace(tr, line));

                var note = new MText
                {
                    Contents = $"{b.Index}. {b.Direction} {Math.Abs(b.AngleDeg):0.#}° R{b.InnerRadius:0.#}",
                    Location = new Point3d(x - th * 0.6, y0 + W / 2, z0),
                    TextHeight = th,
                    Rotation = Math.PI / 2,
                    Attachment = AttachmentPoint.BottomCenter,
                    Layer = TextLayer,
                    Color = Color.FromColorIndex(ColorMethod.ByAci, b.AngleDeg >= 0 ? (short)2 : (short)6)
                };
                ids.Add(db.AppendToModelSpace(tr, note));
            }

            double kShow = res.Bends.Count > 0 ? res.Bends[0].KFactor : 0;
            var title = new MText
            {
                Contents = $"{partName}: PHÔI {L:0.##} x {W:0.##} x t{thickness:0.##} {material} | {res.BendCount} chấn | K={kShow:0.###}{(kFromDin ? " (DIN 6935)" : "")}",
                Location = new Point3d(x0, y0 - th * 1.8, z0),
                TextHeight = th,
                Attachment = AttachmentPoint.TopLeft,
                Layer = TextLayer
            };
            ids.Add(db.AppendToModelSpace(tr, title));

            double density = MechanicalStandardsCatalog.ResolveDensity(material);
            var meta = MechanicalMetadataService.CreateMeta("SheetPart",
                $"Tôn t{thickness:0.##} phôi {L:0.#}x{W:0.#} – {res.BendCount} chấn", material,
                module: MechModule.SheetMetal, role: PartRole.Fabricated,
                standard: kFromDin ? "DIN 6935" : $"K={kShow:0.###}");
            meta.LengthMm = L;
            meta.SectionSizeMm = W;
            meta.DiameterMm = thickness;
            meta.BendCount = res.BendCount;
            meta.UnitMassKg = Math.Round(L * W * thickness * 1e-9 * density, 3);
            meta.AxisOriginX = x0; meta.AxisOriginY = y0; meta.AxisOriginZ = z0;
            MechanicalMetadataService.WritePartMeta(db, tr, blankId, meta);
            return ids;
        }

        private static string TryLoadLinetype(Database db, Transaction tr, string name)
        {
            try
            {
                var lt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
                if (!lt.Has(name))
                {
                    try { db.LoadLineTypeFile(name, "acadiso.lin"); }
                    catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("SheetMetalUnfolder", swallowedException); db.LoadLineTypeFile(name, "acad.lin"); }
                }
                return lt.Has(name) ? name : string.Empty;
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("SheetMetalUnfolder", swallowedException);
                return string.Empty;
            }
        }
    }
}
