using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public class GridFootBoltParams
    {
        public int Rows { get; set; } = 2;
        public int Cols { get; set; } = 3;
        public double SpacingX { get; set; } = 600.0;
        public double SpacingY { get; set; } = 400.0;
        public double PadDiameter { get; set; } = 70.0;
        public double FootHeight { get; set; } = 80.0;
        public double BoltDiameter { get; set; } = 12.0;
        public bool IncludeBolt { get; set; } = true;
        public bool Is3D { get; set; } = true;
    }

    public class MemberConnectParams
    {
        internal const string FullGridMode = "Lưới đầy đủ (Hàng + Cột)";
        public string ProfileType { get; set; } = "Nhôm 40x40";
        public string ConnectMode { get; set; } = FullGridMode;
        public double ElevationOffsetZ { get; set; } = 20.0;
        public double CutbackEachEndMm { get; set; } = 0.0;
        public bool Is3D { get; set; } = true;
    }

    public static class GridConnectorEngine
    {
        private const string GridLayer = "MECH_GRID_NODE";
        private const string FrameLayer = "MECH_FRAME";

        public static List<ObjectId> GenerateGridFootBolts(
            Database db, Transaction tr, GridFootBoltParams p, Point3d origin, string groupTag = "GRID_BASE")
        {
            var ids = new List<ObjectId>();
            int rows = Math.Max(1, p.Rows);
            int cols = Math.Max(1, p.Cols);

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    var pt = new Point3d(
                        origin.X + c * p.SpacingX,
                        origin.Y + r * p.SpacingY,
                        origin.Z);

                    // 1. Chân đế tăng chỉnh
                    var footParams = new MachineFootParams
                    {
                        PadDiameter = p.PadDiameter,
                        PadHeight = 18.0,
                        StemDiameter = Math.Max(10.0, p.BoltDiameter),
                        StemLength = Math.Max(20.0, p.FootHeight - 26.0),
                        PlateSize = Math.Max(50.0, p.PadDiameter * 0.9),
                        Is3D = p.Is3D
                    };
                    ids.Add(MachineFrameEngine.GenerateMachineFoot(db, tr, footParams, pt, groupTag));

                    // 2. Bu lông neo / liên kết tại đỉnh mặt bích chân đế
                    if (p.IncludeBolt)
                    {
                        var boltPt = new Point3d(pt.X, pt.Y, pt.Z + p.FootHeight);
                        ids.Add(FastenerGenerator.GenerateBoltAssembly(db, tr, new BoltParameters
                        {
                            Type = BoltType.HexBolt,
                            NominalDiameter = p.BoltDiameter,
                            Length = 35.0,
                            IncludeNut = true,
                            IncludeWasher = true,
                            Is3D = p.Is3D
                        }, boltPt));
                    }

                    // 3. Điểm mốc Node (dễ bắt điểm Center/Node khi nối thanh)
                    var nodeCircle = new Circle(
                        new Point3d(pt.X, pt.Y, pt.Z + (p.Is3D ? p.FootHeight : 0.0)),
                        Vector3d.ZAxis,
                        4.0);
                    ids.Add(CadSolidPrimitives.SavePart(
                        db, tr, nodeCircle, GridLayer, 2,
                        "GridAnchorNode",
                        $"Nút lưới ({r + 1},{c + 1})",
                        new { Row = r + 1, Col = c + 1 }, groupTag));
                }
            }

            return ids;
        }

        public static List<Point3d> ExtractNodesFromSelection(Transaction tr, IEnumerable<ObjectId> selectedIds)
        {
            var rawPoints = new List<Point3d>();

            foreach (var id in selectedIds)
            {
                if (id.IsNull || id.IsErased) continue;
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;

                Point3d pt;
                if (ent is DBPoint dbPt)
                {
                    pt = dbPt.Position;
                }
                else if (ent is Circle circle)
                {
                    pt = circle.Center;
                }
                else if (ent is Polyline { NumberOfVertices: 8 } bolt &&
                    string.Equals(ent.Layer, "MECH_FASTENER", StringComparison.OrdinalIgnoreCase) &&
                    XRecordMetadataHelper.TryReadMetadata(tr, id, out var meta) &&
                    meta?.EntityType.StartsWith("Bolt2D_", StringComparison.OrdinalIgnoreCase) == true)
                {
                    // The shank starts between these vertices in FastenerGenerator's side profile.
                    var left = bolt.GetPoint3dAt(0);
                    var right = bolt.GetPoint3dAt(3);
                    pt = left + (right - left) * 0.5;
                }
                else
                {
                    try
                    {
                        var ext = ent.GeometricExtents;
                        pt = new Point3d(
                            (ext.MinPoint.X + ext.MaxPoint.X) * 0.5,
                            (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5,
                            ext.MaxPoint.Z);
                    }
                    catch (System.Exception swallowedException)
                    {
                        AutoCAD.Shared.Utils.ErrorLog.Write("GridConnectorEngine", swallowedException);
                        continue;
                    }
                }

                // Deduplicate points at the same XY (within 2.0 mm) keeping highest Z
                int existingIdx = rawPoints.FindIndex(q =>
                    Math.Abs(q.X - pt.X) <= 2.0 && Math.Abs(q.Y - pt.Y) <= 2.0);
                if (existingIdx >= 0)
                {
                    if (pt.Z > rawPoints[existingIdx].Z)
                        rawPoints[existingIdx] = pt;
                }
                else
                {
                    rawPoints.Add(pt);
                }
            }

            return rawPoints;
        }

        public static List<(Point3d Start, Point3d End)> BuildSegments(List<Point3d> nodes, string connectMode)
        {
            var segments = new List<(Point3d Start, Point3d End)>();
            if (nodes.Count < 2) return segments;

            // Khi chỉ chọn đúng 2 chân/nút (thẳng hàng hoặc nằm chéo): luôn nối trực tiếp 2 điểm đó.
            if (nodes.Count == 2)
            {
                segments.Add((nodes[0], nodes[1]));
                return segments;
            }

            if (connectMode == "Bao lồi (Convex Hull)")
            {
                return BuildConvexHullSegments(nodes);
            }

            if (connectMode == "Nối tuần tự")
            {
                ConnectChain(nodes, segments);
                return segments;
            }

            // Group by rows (same Y within 5mm) and columns (same X within 5mm)
            var rowGroups = GroupByCoord(nodes, byY: true, tol: 5.0);
            var colGroups = GroupByCoord(nodes, byY: false, tol: 5.0);

            if (connectMode == "Chu vi ngoài")
            {
                if (rowGroups.Count > 0)
                {
                    ConnectChain(rowGroups.First(), segments);
                    if (rowGroups.Count > 1) ConnectChain(rowGroups.Last(), segments);
                }
                if (colGroups.Count > 0)
                {
                    ConnectChain(colGroups.First(), segments);
                    if (colGroups.Count > 1) ConnectChain(colGroups.Last(), segments);
                }
            }
            else
            {
                // Default: "Lưới đầy đủ (Hàng + Cột)"
                foreach (var row in rowGroups) ConnectChain(row, segments);
                foreach (var col in colGroups) ConnectChain(col, segments);
            }

            if (segments.Count == 0 && connectMode == "Chu vi ngoài")
            {
                return BuildConvexHullSegments(nodes);
            }

            return segments;
        }

        /// <summary>
        /// Tính bao lồi (Convex Hull) trên mặt phẳng XY bằng thuật toán Andrew's Monotone Chain
        /// và trả về các đoạn nối khép kín chu vi bao lồi (hoặc 1 đoạn nếu các điểm thẳng hàng).
        /// </summary>
        public static List<(Point3d Start, Point3d End)> BuildConvexHullSegments(List<Point3d> nodes)
        {
            var segments = new List<(Point3d Start, Point3d End)>();
            if (nodes.Count < 2) return segments;

            var sorted = nodes
                .OrderBy(p => p.X)
                .ThenBy(p => p.Y)
                .ToList();

            var lower = new List<Point3d>();
            foreach (var p in sorted)
            {
                while (lower.Count >= 2 && Cross2D(lower[lower.Count - 2], lower[lower.Count - 1], p) <= 1e-6)
                {
                    lower.RemoveAt(lower.Count - 1);
                }
                lower.Add(p);
            }

            var upper = new List<Point3d>();
            for (int i = sorted.Count - 1; i >= 0; i--)
            {
                var p = sorted[i];
                while (upper.Count >= 2 && Cross2D(upper[upper.Count - 2], upper[upper.Count - 1], p) <= 1e-6)
                {
                    upper.RemoveAt(upper.Count - 1);
                }
                upper.Add(p);
            }

            // Bỏ điểm cuối của mỗi nửa vì trùng với điểm đầu của nửa kia
            if (lower.Count > 0) lower.RemoveAt(lower.Count - 1);
            if (upper.Count > 0) upper.RemoveAt(upper.Count - 1);

            var hull = new List<Point3d>(lower.Count + upper.Count);
            hull.AddRange(lower);
            hull.AddRange(upper);

            if (hull.Count < 2)
            {
                // Trường hợp toàn bộ điểm thẳng hàng: nối từ điểm đầu đến điểm cuối
                segments.Add((sorted.First(), sorted.Last()));
                return segments;
            }

            if (hull.Count == 2)
            {
                segments.Add((hull[0], hull[1]));
                return segments;
            }

            for (int i = 0; i < hull.Count; i++)
            {
                var a = hull[i];
                var b = hull[(i + 1) % hull.Count];
                segments.Add((a, b));
            }

            return segments;
        }

        private static double Cross2D(Point3d o, Point3d a, Point3d b)
        {
            return (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
        }

        private static List<List<Point3d>> GroupByCoord(List<Point3d> nodes, bool byY, double tol)
        {
            var sorted = byY
                ? nodes.OrderBy(p => p.Y).ThenBy(p => p.X).ToList()
                : nodes.OrderBy(p => p.X).ThenBy(p => p.Y).ToList();

            var groups = new List<List<Point3d>>();
            foreach (var pt in sorted)
            {
                double val = byY ? pt.Y : pt.X;
                var group = groups.FirstOrDefault(g =>
                {
                    double refVal = byY ? g[0].Y : g[0].X;
                    return Math.Abs(val - refVal) <= tol;
                });

                if (group == null)
                {
                    group = new List<Point3d>();
                    groups.Add(group);
                }
                group.Add(pt);
            }

            foreach (var group in groups)
                group.Sort((a, b) => byY ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            return groups;
        }

        private static void ConnectChain(List<Point3d> chain, List<(Point3d, Point3d)> segments)
        {
            for (int i = 0; i < chain.Count - 1; i++)
            {
                segments.Add((chain[i], chain[i + 1]));
            }
        }

        public static List<ObjectId> ConnectSegments(
            Database db, Transaction tr, List<(Point3d Start, Point3d End)> segments, MemberConnectParams p, string groupTag = "FRAME_CONN")
        {
            var ids = new List<ObjectId>();

            foreach (var (rawStart, rawEnd) in segments)
            {
                var p1 = new Point3d(rawStart.X, rawStart.Y, rawStart.Z + p.ElevationOffsetZ);
                var p2 = new Point3d(rawEnd.X, rawEnd.Y, rawEnd.Z + p.ElevationOffsetZ);

                var vec = p2 - p1;
                double len = vec.Length;
                if (len < 1.0) continue;

                if (p.CutbackEachEndMm > 0 && len > (2.0 * p.CutbackEachEndMm + 5.0))
                {
                    var dir = vec.GetNormal();
                    p1 += dir * p.CutbackEachEndMm;
                    p2 -= dir * p.CutbackEachEndMm;
                }

                ids.Add(CreateMemberBetweenPoints(db, tr, p1, p2, p.ProfileType, p.Is3D, groupTag));
            }

            return ids;
        }

        private static ObjectId CreateMemberBetweenPoints(
            Database db, Transaction tr, Point3d p1, Point3d p2, string profileType, bool is3D, string groupTag)
        {
            var dir = (p2 - p1).GetNormal();
            double len = p1.DistanceTo(p2);

            (double sizeW, double sizeH, bool isAlu, AluminumProfileSeries series) = profileType switch
            {
                "Nhôm 20x20" => (20.0, 20.0, true, AluminumProfileSeries.Profile2020),
                "Nhôm 30x30" => (30.0, 30.0, true, AluminumProfileSeries.Profile3030),
                "Thép hộp 40x40" => (40.0, 40.0, false, AluminumProfileSeries.Profile4040),
                "Thép hộp 50x50" => (50.0, 50.0, false, AluminumProfileSeries.Profile4040),
                _ => (40.0, 40.0, true, AluminumProfileSeries.Profile4040)
            };

            if (!is3D)
            {
                var line = new Line(p1, p2);
                return CadSolidPrimitives.SavePart(
                    db, tr, line, FrameLayer, 3,
                    "FrameMember2D",
                    $"Thanh nối {profileType} L={len:F0}",
                    new { profileType, len }, groupTag);
            }

            Solid3d solid;
            if (isAlu)
            {
                // Build T-slot cross-section and extrude along +Z
                var pline = BuildAluProfileCrossSection(series);
                solid = CadSolidPrimitives.ExtrudePolyline(pline, len)
                    ?? CadSolidPrimitives.MakeBox(sizeW, sizeH, len, new Point3d(0, 0, len * 0.5));
                pline.Dispose();
            }
            else
            {
                solid = CadSolidPrimitives.MakeBox(sizeW, sizeH, len, new Point3d(0, 0, len * 0.5));
            }

            // Rotate Z-axis to dir and move to p1
            var rot = GetRotationFromZToVector(dir);
            solid.TransformBy(Matrix3d.Displacement(p1.GetAsVector()) * rot);

            return CadSolidPrimitives.SavePart(
                db, tr, solid, FrameLayer, isAlu ? (short)253 : (short)3,
                isAlu ? $"AluMember_{series}" : "SteelMember",
                $"Thanh nối {profileType} L={len:F0}",
                new { profileType, Length = Math.Round(len, 1) }, groupTag);
        }

        private static Matrix3d GetRotationFromZToVector(Vector3d targetDir)
        {
            if (targetDir.IsEqualTo(Vector3d.ZAxis, new Tolerance(1e-6, 1e-6)))
                return Matrix3d.Identity;
            if (targetDir.IsEqualTo(-Vector3d.ZAxis, new Tolerance(1e-6, 1e-6)))
                return Matrix3d.Rotation(Math.PI, Vector3d.XAxis, Point3d.Origin);

            var axis = Vector3d.ZAxis.CrossProduct(targetDir).GetNormal();
            double angle = Vector3d.ZAxis.GetAngleTo(targetDir);
            return Matrix3d.Rotation(angle, axis, Point3d.Origin);
        }

        private static Polyline BuildAluProfileCrossSection(AluminumProfileSeries series)
        {
            var (w, h, slotW, _) = MachineFrameEngine.GetProfileDims(series);
            var pline = new Polyline();
            double hw = w * 0.5, hh = h * 0.5, hs = slotW * 0.5;
            double dSlot = Math.Min(w, h) * 0.22;

            int v = 0;
            pline.AddVertexAt(v++, new Point2d(-hw, -hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hs, -hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hs, -hh + dSlot), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hs, -hh + dSlot), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hs, -hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw, -hh), 0, 0, 0);

            pline.AddVertexAt(v++, new Point2d(hw, -hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw - dSlot, -hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw - dSlot, hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw, hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw, hh), 0, 0, 0);

            pline.AddVertexAt(v++, new Point2d(hs, hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hs, hh - dSlot), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hs, hh - dSlot), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hs, hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hw, hh), 0, 0, 0);

            pline.AddVertexAt(v++, new Point2d(-hw, hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hw + dSlot, hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hw + dSlot, -hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hw, -hs), 0, 0, 0);
            pline.Closed = true;
            return pline;
        }
    }
}
