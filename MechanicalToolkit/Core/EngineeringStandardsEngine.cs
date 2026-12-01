using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace MechanicalToolkit.Core
{
    public sealed class IsoFitResult
    {
        public string FitCode { get; init; } = string.Empty;
        public double NominalDia { get; init; }
        public double HoleUpperUm { get; init; }
        public double HoleLowerUm { get; init; }
        public double ShaftUpperUm { get; init; }
        public double ShaftLowerUm { get; init; }
        public double MaxClearanceUm => HoleUpperUm - ShaftLowerUm;
        public double MinClearanceUm => HoleLowerUm - ShaftUpperUm;
        public string FitType => MinClearanceUm >= 0 ? "Lắp lỏng (Clearance)"
                               : MaxClearanceUm <= 0 ? "Lắp chặt (Interference)"
                               : "Lắp trung gian (Transition)";
    }

    public sealed class MassCalculationResult
    {
        public int SolidCount { get; init; }
        public double TotalVolumeCm3 { get; init; }
        public double DensityGPerCm3 { get; init; }
        public double TotalMassKg { get; init; }
        public Point3d CombinedCg { get; init; }
    }

    public static class EngineeringStandardsEngine
    {
        public static readonly Dictionary<string, double> MaterialDensities = new(StringComparer.OrdinalIgnoreCase)
        {
            { "Thép SS400 / C45 (7.85 g/cm³)", 7.85 },
            { "Inox 304 / 316 (7.93 g/cm³)", 7.93 },
            { "Nhôm 6063-T5 / A5052 (2.70 g/cm³)", 2.70 },
            { "Đồng thau / Đỏ (8.90 g/cm³)", 8.90 },
            { "Nhựa POM / Mica (1.20 g/cm³)", 1.20 }
        };

        public static IsoFitResult LookupIso286Fit(double nominalDia, string fitCode)
        {
            // Standard IT7 & IT6 fundamental deviations (micrometers) by ISO 286 diameter step
            double it7 = nominalDia switch
            {
                <= 6 => 12,
                <= 10 => 15,
                <= 18 => 18,
                <= 30 => 21,
                <= 50 => 25,
                <= 80 => 30,
                <= 120 => 35,
                <= 180 => 40,
                _ => 46
            };
            double it6 = nominalDia switch
            {
                <= 6 => 8,
                <= 10 => 9,
                <= 18 => 11,
                <= 30 => 13,
                <= 50 => 16,
                <= 80 => 19,
                <= 120 => 22,
                <= 180 => 25,
                _ => 29
            };

            // Shaft upper/lower deviations (um)
            (double es, double ei) = fitCode.ToUpperInvariant() switch
            {
                "H7/G6" => (-7, -7 - it6),
                "H7/H6" => (0, -it6),
                "H7/JS6" => (it6 * 0.5, -it6 * 0.5),
                "H7/K6" => (2 + it6, 2),
                "H7/P6" => (22 + it6, 22),
                "H8/F7" => (-20, -20 - it7),
                _ => (-7, -7 - it6)
            };

            double holeUpper = fitCode.StartsWith("H8", StringComparison.OrdinalIgnoreCase) ? it7 * 1.5 : it7;
            return new IsoFitResult
            {
                FitCode = fitCode,
                NominalDia = nominalDia,
                HoleUpperUm = Math.Round(holeUpper, 1),
                HoleLowerUm = 0.0,
                ShaftUpperUm = Math.Round(es, 1),
                ShaftLowerUm = Math.Round(ei, 1)
            };
        }

        public static (double WorstPlus, double WorstMinus, double RssTol) CalculateToleranceStack(
            double[] plusTols, double[] minusTols)
        {
            double wPlus = 0, wMinus = 0, rssSq = 0;
            for (int i = 0; i < plusTols.Length && i < minusTols.Length; i++)
            {
                wPlus += plusTols[i];
                wMinus += minusTols[i];
                double halfRange = (plusTols[i] - minusTols[i]) * 0.5;
                rssSq += halfRange * halfRange;
            }
            return (Math.Round(wPlus, 4), Math.Round(wMinus, 4), Math.Round(Math.Sqrt(rssSq), 4));
        }

        public static int EnsureIsoMechanicalLayers(Database db, Transaction tr)
        {
            var layers = new (string Name, short Color)[]
            {
                ("ISO_VISIBLE", 7),   // White - Nét bao thấy
                ("ISO_HIDDEN", 4),    // Cyan - Nét khuất
                ("ISO_CENTER", 1),    // Red - Đường tâm
                ("ISO_DIM", 2),       // Yellow - Kích thước
                ("ISO_HATCH", 8),     // Gray - Mặt cắt
                ("ISO_TEXT", 3),      // Green - Chữ & Ký hiệu
                ("ISO_BORDER", 7),    // White - Khung bản vẽ & Khung tên
                ("LASER_CUT", 3),     // Green - Đường cắt Laser
                ("LASER_BEND", 6)     // Magenta - Đường chấn gấp
            };

            foreach (var (name, color) in layers)
            {
                LayerHelper.EnsureLayer(db, tr, name, color);
            }
            return layers.Length;
        }

        public static ObjectId GenerateTitleBlock(
            Database db,
            Transaction tr,
            string paperSize,
            string drawingNo,
            string partName,
            string material,
            string scale,
            string author,
            Point3d origin)
        {
            EnsureIsoMechanicalLayers(db, tr);

            (double w, double h) = paperSize.ToUpperInvariant() switch
            {
                "A0" => (1189.0, 841.0),
                "A1" => (841.0, 594.0),
                "A2" => (594.0, 420.0),
                "A4" => (297.0, 210.0),
                _ => (420.0, 297.0) // A3
            };

            // Outer paper boundary
            var outer = new Polyline();
            outer.AddVertexAt(0, new Point2d(origin.X, origin.Y), 0, 0, 0);
            outer.AddVertexAt(1, new Point2d(origin.X + w, origin.Y), 0, 0, 0);
            outer.AddVertexAt(2, new Point2d(origin.X + w, origin.Y + h), 0, 0, 0);
            outer.AddVertexAt(3, new Point2d(origin.X, origin.Y + h), 0, 0, 0);
            outer.Closed = true;
            outer.Layer = "ISO_BORDER";
            var outerId = db.AppendToModelSpace(tr, outer);

            // Inner drawing frame (ISO 5457: 20mm left margin, 10mm others)
            double mLeft = 20.0, mOther = 10.0;
            var inner = new Polyline();
            inner.AddVertexAt(0, new Point2d(origin.X + mLeft, origin.Y + mOther), 0, 0, 0);
            inner.AddVertexAt(1, new Point2d(origin.X + w - mOther, origin.Y + mOther), 0, 0, 0);
            inner.AddVertexAt(2, new Point2d(origin.X + w - mOther, origin.Y + h - mOther), 0, 0, 0);
            inner.AddVertexAt(3, new Point2d(origin.X + mLeft, origin.Y + h - mOther), 0, 0, 0);
            inner.Closed = true;
            inner.Layer = "ISO_BORDER";
            db.AppendToModelSpace(tr, inner);

            // ISO 7200 Title Block (180x54 mm at bottom-right inside frame)
            double tbW = Math.Min(180.0, w - mLeft - mOther - 10.0);
            double tbH = 54.0;
            double tbX = origin.X + w - mOther - tbW;
            double tbY = origin.Y + mOther;

            var tbBox = new Polyline();
            tbBox.AddVertexAt(0, new Point2d(tbX, tbY), 0, 0, 0);
            tbBox.AddVertexAt(1, new Point2d(tbX + tbW, tbY), 0, 0, 0);
            tbBox.AddVertexAt(2, new Point2d(tbX + tbW, tbY + tbH), 0, 0, 0);
            tbBox.AddVertexAt(3, new Point2d(tbX, tbY + tbH), 0, 0, 0);
            tbBox.Closed = true;
            tbBox.Layer = "ISO_BORDER";
            db.AppendToModelSpace(tr, tbBox);

            // Horizontal dividers
            foreach (double dy in new[] { 18.0, 36.0 })
            {
                var hl = new Line(new Point3d(tbX, tbY + dy, 0), new Point3d(tbX + tbW, tbY + dy, 0)) { Layer = "ISO_BORDER" };
                db.AppendToModelSpace(tr, hl);
            }
            var vl = new Line(new Point3d(tbX + tbW * 0.55, tbY, 0), new Point3d(tbX + tbW * 0.55, tbY + 36.0, 0)) { Layer = "ISO_BORDER" };
            db.AppendToModelSpace(tr, vl);

            // Text entries
            AddText(db, tr, new Point3d(tbX + 4, tbY + 41, 0), $"TÊN CHI TIẾT: {partName}", 4.2, "ISO_TEXT");
            AddText(db, tr, new Point3d(tbX + 4, tbY + 23, 0), $"MÃ BẢN VẼ: {drawingNo}", 3.5, "ISO_TEXT");
            AddText(db, tr, new Point3d(tbX + 4, tbY + 5, 0), $"VẬT LIỆU: {material}", 3.2, "ISO_TEXT");
            AddText(db, tr, new Point3d(tbX + tbW * 0.55 + 4, tbY + 23, 0), $"TỶ LỆ: {scale}", 3.2, "ISO_TEXT");
            AddText(db, tr, new Point3d(tbX + tbW * 0.55 + 4, tbY + 5, 0), $"THIẾT KẾ: {author}", 3.0, "ISO_TEXT");

            return outerId;
        }

        public static ObjectId CreateSurfaceFinishSymbol(Database db, Transaction tr, Point3d insertPt, string raValue = "Ra 1.6")
        {
            EnsureIsoMechanicalLayers(db, tr);

            // Standard ISO 21920-1 checkmark symbol
            var sym = new Polyline();
            sym.AddVertexAt(0, new Point2d(insertPt.X - 3, insertPt.Y + 5), 0, 0, 0);
            sym.AddVertexAt(1, new Point2d(insertPt.X, insertPt.Y), 0, 0, 0);
            sym.AddVertexAt(2, new Point2d(insertPt.X + 6, insertPt.Y + 10), 0, 0, 0);
            sym.AddVertexAt(3, new Point2d(insertPt.X + 18, insertPt.Y + 10), 0, 0, 0);
            sym.Layer = "ISO_TEXT";
            var id = db.AppendToModelSpace(tr, sym);

            AddText(db, tr, new Point3d(insertPt.X + 6, insertPt.Y + 11.5, insertPt.Z), raValue, 3.2, "ISO_TEXT");
            return id;
        }

        public static ObjectId CreateGdtFrame(Database db, Transaction tr, Point3d insertPt, string symbol, string tolValue, string datum = "A")
        {
            EnsureIsoMechanicalLayers(db, tr);

            double h = 8.0, w1 = 10.0, w2 = 18.0, w3 = 10.0;
            double totalW = w1 + w2 + w3;
            var box = new Polyline();
            box.AddVertexAt(0, new Point2d(insertPt.X, insertPt.Y), 0, 0, 0);
            box.AddVertexAt(1, new Point2d(insertPt.X + totalW, insertPt.Y), 0, 0, 0);
            box.AddVertexAt(2, new Point2d(insertPt.X + totalW, insertPt.Y + h), 0, 0, 0);
            box.AddVertexAt(3, new Point2d(insertPt.X, insertPt.Y + h), 0, 0, 0);
            box.Closed = true;
            box.Layer = "ISO_TEXT";
            var id = db.AppendToModelSpace(tr, box);

            db.AppendToModelSpace(tr, new Line(new Point3d(insertPt.X + w1, insertPt.Y, 0), new Point3d(insertPt.X + w1, insertPt.Y + h, 0)) { Layer = "ISO_TEXT" });
            db.AppendToModelSpace(tr, new Line(new Point3d(insertPt.X + w1 + w2, insertPt.Y, 0), new Point3d(insertPt.X + w1 + w2, insertPt.Y + h, 0)) { Layer = "ISO_TEXT" });

            AddText(db, tr, new Point3d(insertPt.X + 2.5, insertPt.Y + 2, 0), symbol, 3.5, "ISO_TEXT");
            AddText(db, tr, new Point3d(insertPt.X + w1 + 2, insertPt.Y + 2, 0), tolValue, 3.5, "ISO_TEXT");
            AddText(db, tr, new Point3d(insertPt.X + w1 + w2 + 3, insertPt.Y + 2, 0), datum, 3.5, "ISO_TEXT");
            return id;
        }

        public static MassCalculationResult CalculateMassAndCg(
            Database db, Transaction tr, IEnumerable<ObjectId> selectedIds, double densityGPerCm3, Point3d? markCg = null)
        {
            int count = 0;
            double totalVolMm3 = 0;
            double sumWx = 0, sumWy = 0, sumWz = 0;

            foreach (var id in selectedIds)
            {
                if (id.IsNull || id.IsErased) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is Solid3d solid)
                {
                    try
                    {
                        var mp = solid.MassProperties;
                        double v = mp.Volume;
                        if (v > 0)
                        {
                            count++;
                            totalVolMm3 += v;
                            sumWx += v * mp.Centroid.X;
                            sumWy += v * mp.Centroid.Y;
                            sumWz += v * mp.Centroid.Z;
                        }
                    }
                    catch { }
                }
            }

            double totalVolCm3 = totalVolMm3 * 0.001; // 1 cm3 = 1000 mm3
            double totalMassKg = (totalVolCm3 * densityGPerCm3) * 0.001;
            var cg = totalVolMm3 > 0
                ? new Point3d(sumWx / totalVolMm3, sumWy / totalVolMm3, sumWz / totalVolMm3)
                : Point3d.Origin;

            if (count > 0)
            {
                EnsureIsoMechanicalLayers(db, tr);
                // Place CG cross marker in drawing
                double r = 15.0;
                db.AppendToModelSpace(tr, new Circle(cg, Vector3d.ZAxis, r) { Layer = "ISO_CENTER" });
                db.AppendToModelSpace(tr, new Line(new Point3d(cg.X - r * 1.4, cg.Y, cg.Z), new Point3d(cg.X + r * 1.4, cg.Y, cg.Z)) { Layer = "ISO_CENTER" });
                db.AppendToModelSpace(tr, new Line(new Point3d(cg.X, cg.Y - r * 1.4, cg.Z), new Point3d(cg.X, cg.Y + r * 1.4, cg.Z)) { Layer = "ISO_CENTER" });
                AddText(db, tr, new Point3d(cg.X + r + 4, cg.Y + 4, cg.Z), $"CG ({totalMassKg:F2} kg)", 6.0, "ISO_TEXT");
            }

            return new MassCalculationResult
            {
                SolidCount = count,
                TotalVolumeCm3 = Math.Round(totalVolCm3, 2),
                DensityGPerCm3 = densityGPerCm3,
                TotalMassKg = Math.Round(totalMassKg, 3),
                CombinedCg = cg
            };
        }

        private static void AddText(Database db, Transaction tr, Point3d pos, string content, double height, string layer)
        {
            var txt = new DBText
            {
                TextString = content,
                Position = pos,
                Height = height,
                Layer = layer
            };
            db.AppendToModelSpace(tr, txt);
        }
    }
}
