using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace MechanicalToolkit.Core
{
    public class HoleChartEntry
    {
        public string Tag { get; set; } = "H1";
        public double X { get; set; }
        public double Y { get; set; }
        public double Diameter { get; set; }
    }

    public static class SymbolDraftingEngine
    {
        public static ObjectId GenerateHoleChart(
            Database db,
            Transaction tr,
            IEnumerable<ObjectId> circleIds,
            Point3d datumOrigin,
            Point3d tableInsertPt)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_HOLE_TAG", 2); // Yellow

            var entries = new List<HoleChartEntry>();
            int tagIdx = 1;

            foreach (var id in circleIds)
            {
                var ent = tr.GetForRead<Entity>(id);
                if (ent is Circle circle)
                {
                    var c = circle.Center;
                    string tag = $"H{tagIdx++}";

                    entries.Add(new HoleChartEntry
                    {
                        Tag = tag,
                        X = c.X - datumOrigin.X,
                        Y = c.Y - datumOrigin.Y,
                        Diameter = circle.Radius * 2.0
                    });

                    // Place text tag near hole
                    var text = new DBText
                    {
                        TextString = tag,
                        Position = new Point3d(c.X + circle.Radius + 2.0, c.Y + 2.0, c.Z),
                        Height = 3.5,
                        Layer = "MECH_HOLE_TAG"
                    };
                    db.AppendToModelSpace(tr, text);
                }
            }

            // Group identical holes by diameter and coordinates
            string title = "BẢNG TỌA ĐỘ LỖ KHOAN / HOLE TABLE";
            string[] headers = new[] { "Ký hiệu (Tag)", "Tọa độ X (mm)", "Tọa độ Y (mm)", "Đường kính (%%cD)", "Số lượng (Qty)" };

            var rows = new List<string[]>();
            foreach (var e in entries)
            {
                rows.Add(new[]
                {
                    e.Tag,
                    e.X.ToString("F2"),
                    e.Y.ToString("F2"),
                    $"%%c{e.Diameter:F1}",
                    "1"
                });
            }

            return TableHelper.CreateTable(db, tr, tableInsertPt, title, headers, rows, 3.5, 8.5, 42.0);
        }

        public static ObjectId CreateBalloon(
            Database db,
            Transaction tr,
            Point3d targetPt,
            Point3d balloonPt,
            string itemNumber)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_BALLOON", 4); // Cyan

            // 1. Balloon Circle (Radius 6mm)
            double r = 6.0;
            var circle = new Circle(balloonPt, Vector3d.ZAxis, r)
            {
                Layer = "MECH_BALLOON"
            };
            db.AppendToModelSpace(tr, circle);

            // 2. Leader Line from target to balloon edge
            var dir = (balloonPt - targetPt).GetNormal();
            var edgePt = balloonPt - (dir * r);
            var leaderLine = new Line(targetPt, edgePt)
            {
                Layer = "MECH_BALLOON"
            };
            db.AppendToModelSpace(tr, leaderLine);

            // 3. Arrowhead at target point (small circle/dot)
            var dot = new Circle(targetPt, Vector3d.ZAxis, 1.0)
            {
                Layer = "MECH_BALLOON"
            };
            db.AppendToModelSpace(tr, dot);

            // 4. Item Number Text centered inside balloon
            var text = new DBText
            {
                TextString = itemNumber,
                Height = 4.5,
                HorizontalMode = TextHorizontalMode.TextCenter,
                VerticalMode = TextVerticalMode.TextVerticalMid,
                AlignmentPoint = balloonPt,
                Position = balloonPt,
                Layer = "MECH_BALLOON"
            };
            return db.AppendToModelSpace(tr, text);
        }

        public static ObjectId CreateWeldSymbol(
            Database db,
            Transaction tr,
            Point3d arrowPt,
            Point3d refLineStart,
            double legSize = 6.0)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_WELD_SYMBOL", 7); // White

            // 1. Leader arrow line
            var leader = new Line(arrowPt, refLineStart) { Layer = "MECH_WELD_SYMBOL" };
            db.AppendToModelSpace(tr, leader);

            // 2. Horizontal reference line (length 35mm)
            var refLineEnd = new Point3d(refLineStart.X + 35.0, refLineStart.Y, refLineStart.Z);
            var refLine = new Line(refLineStart, refLineEnd) { Layer = "MECH_WELD_SYMBOL" };
            db.AppendToModelSpace(tr, refLine);

            // 3. Fillet weld triangle symbol on reference line
            double symX = refLineStart.X + 15.0;
            double symY = refLineStart.Y;
            var triangle = new Polyline();
            triangle.AddVertexAt(0, new Point2d(symX, symY), 0, 0, 0);
            triangle.AddVertexAt(1, new Point2d(symX, symY + 6.0), 0, 0, 0);
            triangle.AddVertexAt(2, new Point2d(symX + 6.0, symY), 0, 0, 0);
            triangle.Closed = true;
            triangle.Layer = "MECH_WELD_SYMBOL";
            db.AppendToModelSpace(tr, triangle);

            // 4. Weld size text
            var text = new DBText
            {
                TextString = $"w={legSize:F0}",
                Position = new Point3d(symX - 10.0, symY + 1.0, refLineStart.Z),
                Height = 3.5,
                Layer = "MECH_WELD_SYMBOL"
            };
            return db.AppendToModelSpace(tr, text);
        }
    }
}
