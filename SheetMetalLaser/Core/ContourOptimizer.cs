using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using Cad.Contracts.Common;
using Cad.Contracts.SheetMetal;
using Cad.Geometry.SheetMetal;

namespace SheetMetalLaser.Core
{
    public class CleanResult
    {
        public int CleanedCount { get; set; }
        public int JoinedPolylineCount { get; set; }
        public int OpenContourWarnings { get; set; }
        public List<PartProfile> ExtractedParts { get; set; } = new();
    }

    public class PartProfile
    {
        public string Name { get; set; } = "Part";
        public Polyline OuterLoop { get; set; } = null!;
        public List<Polyline> InnerHoles { get; set; } = new();
        public double Area { get; set; }
        public double TotalCutLength { get; set; }
        public int PierceCount { get; set; }
        /// <summary>Số đường chấn nằm trong biên ngoài (layer chấn).</summary>
        public int BendCount { get; set; }
        public Extents3d BoundingBox { get; set; }
        public double Width => BoundingBox.GetWidth();
        public double Height => BoundingBox.GetHeight();
        public int Quantity { get; set; } = 1;

        public PartBoundsDto ToBoundsDto(int sourceIndex) => new()
        {
            SourceIndex = sourceIndex,
            Name = Name,
            Width = Width,
            Height = Height,
            Area = Area,
            TotalCutLength = TotalCutLength,
            PierceCount = PierceCount,
            BendCount = BendCount,
            Quantity = Quantity
        };
    }

    public static class ContourOptimizer
    {
        /// <summary>Layer chứa đường chấn (không phải nét cắt) — được đếm thành số nhát chấn.</summary>
        public static bool IsBendLayer(string layer) =>
            layer.IndexOf("BEND", StringComparison.OrdinalIgnoreCase) >= 0 ||
            layer.IndexOf("CHAN", StringComparison.OrdinalIgnoreCase) >= 0 ||
            layer.IndexOf("CHẤN", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Layer chữ/ghi chú — bỏ qua khi bóc nét cắt.</summary>
        private static bool IsAnnotationLayer(string layer) =>
            layer.IndexOf("TEXT", StringComparison.OrdinalIgnoreCase) >= 0 ||
            layer.IndexOf("DIM", StringComparison.OrdinalIgnoreCase) >= 0;

        public static CleanResult CleanAndExtractProfiles(Database db, Transaction tr, IEnumerable<ObjectId> selectedIds, double joinTolerance = 0.05)
        {
            var result = new CleanResult();
            var polylines = new List<Polyline>();
            var bendMidpoints = new List<Point2d>();

            foreach (var id in selectedIds)
            {
                var ent = tr.GetForRead<Entity>(id);
                if (ent == null) continue;

                if (IsBendLayer(ent.Layer))
                {
                    // Đường chấn: không phải nét cắt, chỉ đếm theo trung điểm
                    if (ent is Line bl)
                        bendMidpoints.Add(new Point2d((bl.StartPoint.X + bl.EndPoint.X) / 2, (bl.StartPoint.Y + bl.EndPoint.Y) / 2));
                    else if (ent is Polyline bp && bp.NumberOfVertices >= 2)
                    {
                        var p0 = bp.GetPoint2dAt(0); var p1 = bp.GetPoint2dAt(bp.NumberOfVertices - 1);
                        bendMidpoints.Add(new Point2d((p0.X + p1.X) / 2, (p0.Y + p1.Y) / 2));
                    }
                    continue;
                }
                if (IsAnnotationLayer(ent.Layer) || ent is DBText || ent is MText || ent is Dimension) continue;

                if (ent is Polyline pline)
                {
                    polylines.Add((Polyline)pline.Clone());
                }
                else if (ent is Circle circle)
                {
                    var circlePline = new Polyline();
                    var center = circle.Center;
                    var r = circle.Radius;
                    circlePline.AddVertexAt(0, new Point2d(center.X - r, center.Y), 1.0, 0, 0);
                    circlePline.AddVertexAt(1, new Point2d(center.X + r, center.Y), 1.0, 0, 0);
                    circlePline.Closed = true;
                    polylines.Add(circlePline);
                }
                else if (ent is Line line)
                {
                    var linePline = new Polyline();
                    linePline.AddVertexAt(0, line.StartPoint.ToPoint2d(), 0, 0, 0);
                    linePline.AddVertexAt(1, line.EndPoint.ToPoint2d(), 0, 0, 0);
                    polylines.Add(linePline);
                }
                else if (ent is Arc arc)
                {
                    var arcPline = new Polyline();
                    double startAngle = arc.StartAngle;
                    double endAngle = arc.EndAngle;
                    if (endAngle < startAngle) endAngle += 2.0 * Math.PI;
                    double angleDelta = endAngle - startAngle;
                    double bulge = Math.Tan(angleDelta * 0.25);

                    arcPline.AddVertexAt(0, arc.StartPoint.ToPoint2d(), bulge, 0, 0);
                    arcPline.AddVertexAt(1, arc.EndPoint.ToPoint2d(), 0, 0, 0);
                    polylines.Add(arcPline);
                }
            }

            var joinedLoops = JoinPolylines(polylines, joinTolerance);
            result.CleanedCount = polylines.Count;

            var closedLoops = new List<Polyline>();
            foreach (var loop in joinedLoops)
            {
                if (loop.Closed || loop.StartPoint.DistanceTo(loop.EndPoint) <= joinTolerance)
                {
                    loop.Closed = true;
                    closedLoops.Add(loop);
                }
                else
                {
                    result.OpenContourWarnings++;
                }
            }

            result.JoinedPolylineCount = closedLoops.Count;
            closedLoops = closedLoops.OrderByDescending(p => Math.Abs(p.Area)).ToList();

            var unassignedHoles = new List<Polyline>();
            var outerLoops = new List<Polyline>();

            foreach (var loop in closedLoops)
            {
                var parent = outerLoops.FirstOrDefault(outer => IsInside(loop.StartPoint.ToPoint2d(), outer));
                if (parent == null)
                    outerLoops.Add(loop);
                else
                    unassignedHoles.Add(loop);
            }

            int partIndex = 1;
            foreach (var outer in outerLoops)
            {
                var profile = new PartProfile
                {
                    Name = $"Part_{partIndex++}",
                    OuterLoop = outer,
                    Area = Math.Abs(outer.Area),
                    BoundingBox = outer.GeometricExtents
                };

                foreach (var hole in unassignedHoles)
                {
                    if (IsInside(hole.StartPoint.ToPoint2d(), outer))
                    {
                        profile.InnerHoles.Add(hole);
                        profile.Area -= Math.Abs(hole.Area);
                    }
                }

                double cutLength = outer.Length;
                int pierces = 1;
                foreach (var hole in profile.InnerHoles)
                {
                    cutLength += hole.Length;
                    pierces++;
                }

                profile.TotalCutLength = cutLength;
                profile.PierceCount = pierces;
                profile.BendCount = bendMidpoints.Count(m => IsInside(m, outer) && !profile.InnerHoles.Any(h => IsInside(m, h)));
                result.ExtractedParts.Add(profile);
            }

            return result;
        }

        private static List<Polyline> JoinPolylines(List<Polyline> input, double tol)
        {
            var remaining = new List<Polyline>(input);
            var results = new List<Polyline>();

            while (remaining.Count > 0)
            {
                var current = remaining[0];
                remaining.RemoveAt(0);

                if (current.Closed)
                {
                    results.Add(current);
                    continue;
                }

                bool joinedAny;
                do
                {
                    joinedAny = false;
                    for (int i = 0; i < remaining.Count; i++)
                    {
                        var candidate = remaining[i];
                        if (TryConnect(current, candidate, tol))
                        {
                            remaining.RemoveAt(i);
                            joinedAny = true;
                            break;
                        }
                    }
                } while (joinedAny && !current.Closed);

                results.Add(current);
            }

            return results;
        }

        private static bool TryConnect(Polyline p1, Polyline p2, double tol)
        {
            var p1End = p1.EndPoint.ToPoint2d();
            var p2Start = p2.StartPoint.ToPoint2d();
            var p2End = p2.EndPoint.ToPoint2d();

            if (p1End.GetDistanceTo(p2Start) <= tol)
            {
                AppendVertices(p1, p2, false);
                return true;
            }
            if (p1End.GetDistanceTo(p2End) <= tol)
            {
                AppendVertices(p1, p2, true);
                return true;
            }
            return false;
        }

        private static void AppendVertices(Polyline dest, Polyline src, bool reverse)
        {
            int count = src.NumberOfVertices;
            int destCount = dest.NumberOfVertices;

            if (!reverse)
            {
                for (int i = 1; i < count; i++)
                {
                    dest.AddVertexAt(destCount++, src.GetPoint2dAt(i), src.GetBulgeAt(i - 1), 0, 0);
                }
            }
            else
            {
                for (int i = count - 2; i >= 0; i--)
                {
                    dest.AddVertexAt(destCount++, src.GetPoint2dAt(i), -src.GetBulgeAt(i), 0, 0);
                }
            }
        }

        public static bool IsInside(Point2d pt, Polyline pline)
        {
            int n = pline.NumberOfVertices;
            var polygon = new List<Point2Data>(n);
            for (int i = 0; i < n; i++)
            {
                polygon.Add(pline.GetPoint2dAt(i).ToData());
            }
            return Polygon2DMath.IsPointInPolygon(pt.ToData(), polygon);
        }
    }
}
