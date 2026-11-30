using System;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace PressureVessel.Core
{
    public static class Drafting2dEngine
    {
        public static void Generate2DDrawing(
            Database db,
            Transaction tr,
            GeneratedVesselModel model,
            Point3d insertPoint)
        {
            var p = model.Params;
            var calc = model.CalcResult;

            LayerHelper.EnsureLayer(db, tr, "VESSEL_2D_CONTOUR", 7); // White
            LayerHelper.EnsureLayer(db, tr, "VESSEL_2D_CENTER", 1);  // Red
            LayerHelper.EnsureLayer(db, tr, "VESSEL_2D_DIM", 2);     // Yellow
            LayerHelper.EnsureLayer(db, tr, "VESSEL_2D_TEXT", 3);    // Green

            double x0 = insertPoint.X;
            double y0 = insertPoint.Y;

            double Di = p.InnerDiameter;
            double Ro = (Di * 0.5) + calc.NominalShellThickness;
            double L = p.ShellLength;
            double hd = calc.HeadDepth;

            // 1. Centerline
            var centerLine = new Line(new Point3d(x0 - hd - 100, y0, 0), new Point3d(x0 + L + hd + 100, y0, 0))
            {
                Layer = "VESSEL_2D_CENTER"
            };
            db.AppendToModelSpace(tr, centerLine);

            // 2. Shell 2D Rectangle Contour
            var shellRect = new Polyline();
            shellRect.AddVertexAt(0, new Point2d(x0, y0 - Ro), 0, 0, 0);
            shellRect.AddVertexAt(1, new Point2d(x0 + L, y0 - Ro), 0, 0, 0);
            shellRect.AddVertexAt(2, new Point2d(x0 + L, y0 + Ro), 0, 0, 0);
            shellRect.AddVertexAt(3, new Point2d(x0, y0 + Ro), 0, 0, 0);
            shellRect.Closed = true;
            shellRect.Layer = "VESSEL_2D_CONTOUR";
            db.AppendToModelSpace(tr, shellRect);

            // 3. Dished Heads (Arcs on left and right)
            // Left Head Arc (convex towards left)
            var leftHead = new Arc(new Point3d(x0, y0, 0), Ro, Math.PI * 0.5, Math.PI * 1.5)
            {
                Layer = "VESSEL_2D_CONTOUR"
            };
            db.AppendToModelSpace(tr, leftHead);

            // Right Head Arc (convex towards right)
            var rightHead = new Arc(new Point3d(x0 + L, y0, 0), Ro, -Math.PI * 0.5, Math.PI * 0.5)
            {
                Layer = "VESSEL_2D_CONTOUR"
            };
            db.AppendToModelSpace(tr, rightHead);

            // 4. Nozzle N1 Contour (Top Left)
            double n1X = x0 + (L * 0.25);
            var n1Pline = new Polyline();
            n1Pline.AddVertexAt(0, new Point2d(n1X - 57, y0 + Ro), 0, 0, 0);
            n1Pline.AddVertexAt(1, new Point2d(n1X - 57, y0 + Ro + 250), 0, 0, 0);
            n1Pline.AddVertexAt(2, new Point2d(n1X + 57, y0 + Ro + 250), 0, 0, 0);
            n1Pline.AddVertexAt(3, new Point2d(n1X + 57, y0 + Ro), 0, 0, 0);
            n1Pline.Closed = true;
            n1Pline.Layer = "VESSEL_2D_CONTOUR";
            db.AppendToModelSpace(tr, n1Pline);

            // 5. Manhole Contour (Top Center)
            if (p.HasManhole)
            {
                double mhX = x0 + (L * 0.5);
                var mhPline = new Polyline();
                mhPline.AddVertexAt(0, new Point2d(mhX - 250, y0 + Ro), 0, 0, 0);
                mhPline.AddVertexAt(1, new Point2d(mhX - 250, y0 + Ro + 300), 0, 0, 0);
                mhPline.AddVertexAt(2, new Point2d(mhX + 250, y0 + Ro + 300), 0, 0, 0);
                mhPline.AddVertexAt(3, new Point2d(mhX + 250, y0 + Ro), 0, 0, 0);
                mhPline.Closed = true;
                mhPline.Layer = "VESSEL_2D_CONTOUR";
                db.AppendToModelSpace(tr, mhPline);
            }

            // 6. Saddle Supports Contour (Bottom)
            double saddleDist = L * 0.6;
            double s1X = x0 + (L * 0.2);
            double s2X = x0 + (L * 0.8);
            foreach (var sx in new[] { s1X, s2X })
            {
                var saddlePline = new Polyline();
                saddlePline.AddVertexAt(0, new Point2d(sx - 100, y0 - Ro), 0, 0, 0);
                saddlePline.AddVertexAt(1, new Point2d(sx - 150, y0 - Ro - (Ro * 0.8)), 0, 0, 0);
                saddlePline.AddVertexAt(2, new Point2d(sx + 150, y0 - Ro - (Ro * 0.8)), 0, 0, 0);
                saddlePline.AddVertexAt(3, new Point2d(sx + 100, y0 - Ro), 0, 0, 0);
                saddlePline.Closed = true;
                saddlePline.Layer = "VESSEL_2D_CONTOUR";
                db.AppendToModelSpace(tr, saddlePline);
            }

            // 7. Automated Dimensions
            // Shell Length Dim (Top)
            var dimShellL = new RotatedDimension(
                0.0,
                new Point3d(x0, y0 + Ro, 0),
                new Point3d(x0 + L, y0 + Ro, 0),
                new Point3d(x0 + (L * 0.5), y0 + Ro + 400, 0),
                $"L={L:F0} (Shell)",
                db.Dimstyle
            )
            {
                Layer = "VESSEL_2D_DIM"
            };
            db.AppendToModelSpace(tr, dimShellL);

            // Overall Length Dim (Top Higher)
            var dimOverall = new RotatedDimension(
                0.0,
                new Point3d(x0 - hd, y0, 0),
                new Point3d(x0 + L + hd, y0, 0),
                new Point3d(x0 + (L * 0.5), y0 + Ro + 600, 0),
                $"TOTAL L={calc.OverallLength:F0}",
                db.Dimstyle
            )
            {
                Layer = "VESSEL_2D_DIM"
            };
            db.AppendToModelSpace(tr, dimOverall);

            // Diameter Dim (Left)
            var dimDia = new RotatedDimension(
                Math.PI * 0.5,
                new Point3d(x0, y0 - Ro, 0),
                new Point3d(x0, y0 + Ro, 0),
                new Point3d(x0 - hd - 250, y0, 0),
                $"%%cOD={Ro * 2.0:F0} (ID={Di:F0}, t={calc.NominalShellThickness:F0})",
                db.Dimstyle
            )
            {
                Layer = "VESSEL_2D_DIM"
            };
            db.AppendToModelSpace(tr, dimDia);

            // Saddle Spacing Dim (Bottom)
            var dimSaddle = new RotatedDimension(
                0.0,
                new Point3d(s1X, y0 - Ro - (Ro * 0.8), 0),
                new Point3d(s2X, y0 - Ro - (Ro * 0.8), 0),
                new Point3d(x0 + (L * 0.5), y0 - Ro - (Ro * 0.8) - 200, 0),
                $"SADDLE SPAN={saddleDist:F0}",
                db.Dimstyle
            )
            {
                Layer = "VESSEL_2D_DIM"
            };
            db.AppendToModelSpace(tr, dimSaddle);

            // 8. Callout Title Text
            var title = new MText
            {
                Contents = $"BẢN VẼ CHẾ TẠO BỒN ÁP LỰC (ASME SEC VIII DIV 1 / TCVN 8366)\\PV={calc.ActualVolumeM3:F1} m³ | P_design={p.DesignPressureBar:F1} bar | Vỏ t={calc.NominalShellThickness:F0}mm | Chỏm t={calc.NominalHeadThickness:F0}mm",
                Location = new Point3d(x0, y0 - Ro - (Ro * 0.8) - 450, 0),
                TextHeight = 18.0,
                Layer = "VESSEL_2D_TEXT"
            };
            db.AppendToModelSpace(tr, title);
        }
    }
}
