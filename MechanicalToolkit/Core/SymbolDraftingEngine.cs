using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class SymbolDraftingEngine
    {
        public static ObjectId GenerateHoleChart(
            Database db,
            Transaction tr,
            IEnumerable<ObjectId> circleIds,
            Point3d datumOrigin,
            Point3d tableInsertPt)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_HOLE_TAG", 2);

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

            string title = "BẢNG TỌA ĐỘ LỖ KHOAN / HOLE TABLE";
            string[] headers = { "Ký hiệu (Tag)", "Tọa độ X (mm)", "Tọa độ Y (mm)", "Đường kính (%%cD)", "Số lượng (Qty)" };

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
            LayerHelper.EnsureLayer(db, tr, "MECH_BALLOON", 4);

            const double r = 6.0;
            db.AppendToModelSpace(tr, new Circle(balloonPt, Vector3d.ZAxis, r) { Layer = "MECH_BALLOON" });

            var dir = (balloonPt - targetPt).GetNormal();
            var edgePt = balloonPt - (dir * r);
            db.AppendToModelSpace(tr, new Line(targetPt, edgePt) { Layer = "MECH_BALLOON" });
            db.AppendToModelSpace(tr, new Circle(targetPt, Vector3d.ZAxis, 1.0) { Layer = "MECH_BALLOON" });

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
            double legSize = 6.0,
            string weldType = "Fillet",
            double weldLength = 0.0)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_WELD_SYMBOL", 7);

            db.AppendToModelSpace(tr, new Line(arrowPt, refLineStart) { Layer = "MECH_WELD_SYMBOL" });

            var refLineEnd = new Point3d(refLineStart.X + 40.0, refLineStart.Y, refLineStart.Z);
            db.AppendToModelSpace(tr, new Line(refLineStart, refLineEnd) { Layer = "MECH_WELD_SYMBOL" });
            db.AppendToModelSpace(tr, new Line(refLineEnd, new Point3d(refLineEnd.X + 5.0, refLineEnd.Y + 5.0, refLineEnd.Z)) { Layer = "MECH_WELD_SYMBOL" });
            db.AppendToModelSpace(tr, new Line(refLineEnd, new Point3d(refLineEnd.X + 5.0, refLineEnd.Y - 5.0, refLineEnd.Z)) { Layer = "MECH_WELD_SYMBOL" });

            double symX = refLineStart.X + 18.0;
            double symY = refLineStart.Y;
            if (weldType == "VGroove")
            {
                var v = new Polyline();
                v.AddVertexAt(0, new Point2d(symX - 4.0, symY + 6.0), 0, 0, 0);
                v.AddVertexAt(1, new Point2d(symX, symY), 0, 0, 0);
                v.AddVertexAt(2, new Point2d(symX + 4.0, symY + 6.0), 0, 0, 0);
                v.Layer = "MECH_WELD_SYMBOL";
                db.AppendToModelSpace(tr, v);
            }
            else if (weldType == "SquareButt")
            {
                db.AppendToModelSpace(tr, new Line(new Point3d(symX - 1.8, symY, refLineStart.Z), new Point3d(symX - 1.8, symY + 6.0, refLineStart.Z)) { Layer = "MECH_WELD_SYMBOL" });
                db.AppendToModelSpace(tr, new Line(new Point3d(symX + 1.8, symY, refLineStart.Z), new Point3d(symX + 1.8, symY + 6.0, refLineStart.Z)) { Layer = "MECH_WELD_SYMBOL" });
            }
            else
            {
                var triangle = new Polyline();
                triangle.AddVertexAt(0, new Point2d(symX, symY), 0, 0, 0);
                triangle.AddVertexAt(1, new Point2d(symX, symY + 6.0), 0, 0, 0);
                triangle.AddVertexAt(2, new Point2d(symX + 6.0, symY), 0, 0, 0);
                triangle.Closed = true;
                triangle.Layer = "MECH_WELD_SYMBOL";
                db.AppendToModelSpace(tr, triangle);
            }

            var text = new DBText
            {
                TextString = $"w={legSize:F0}",
                Position = new Point3d(symX - 11.0, symY + 1.0, refLineStart.Z),
                Height = 3.5,
                Layer = "MECH_WELD_SYMBOL"
            };
            var id = db.AppendToModelSpace(tr, text);

            if (weldLength > 0)
            {
                db.AppendToModelSpace(tr, new DBText
                {
                    TextString = $"L={weldLength:F0}",
                    Position = new Point3d(symX + 8.0, symY + 1.0, refLineStart.Z),
                    Height = 3.5,
                    Layer = "MECH_WELD_SYMBOL"
                });
            }

            return id;
        }
    }
}
