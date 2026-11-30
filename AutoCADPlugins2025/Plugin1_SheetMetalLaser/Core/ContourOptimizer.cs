using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;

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
        public Extents3d BoundingBox { get; set; }
        public double Width => BoundingBox.GetWidth();
        public double Height => BoundingBox.GetHeight();
        public int Quantity { get; set; } = 1;
    }

    public static class ContourOptimizer
    {
        public static CleanResult CleanAndExtractProfiles(Database db, Transaction tr, IEnumerable<ObjectId> selectedIds, double joinTolerance = 0.05)
        {
            var result = new CleanResult();
            var polylines = new List<Polyline>();

            foreach (var id in selectedIds)
            {
                var ent = tr.GetForRead<Entity>(id);
                if (ent == null) continue;

                if (ent is Polyline pline)
                {
                    polylines.Add((Polyline)pline.Clone());
                }
                else if (ent is Circle circle)
                {
                    // Convert circle to a closed 2-vertex polyline with bulge = 1.0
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

            // Step 1: Join open polylines into closed polylines
            var joinedLoops = JoinPolylines(polylines, joinTolerance);
            result.CleanedCount = polylines.Count;

            // Separate closed loops vs open warnings
            var closedLoops = new List<Polyline>();
            foreach (var loop in joinedLoops)
            {
                if (loop.Closed || IsPointsCoincident(loop.StartPoint, loop.EndPoint, joinTolerance))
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

            // Step 2: Classify Outer Loops vs Inner Holes
            // Sort by descending absolute area
            closedLoops = closedLoops.OrderByDescending(p => Math.Abs(p.Area)).ToList();

            var unassignedHoles = new List<Polyline>();
            var outerLoops = new List<Polyline>();

            foreach (var loop in closedLoops)
            {
                // Check if loop is inside any previously assigned outer loop
                var parent = outerLoops.FirstOrDefault(outer => IsInside(loop.StartPoint.ToPoint2d(), outer));
                if (parent == null)
                {
                    outerLoops.Add(loop);
                }
                else
                {
                    unassignedHoles.Add(loop);
                }
            }

            // Build PartProfiles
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

                // Find holes inside this outer
                foreach (var hole in unassignedHoles)
                {
                    if (IsInside(hole.StartPoint.ToPoint2d(), outer))
                    {
                        profile.InnerHoles.Add(hole);
                        profile.Area -= Math.Abs(hole.Area);
                    }
                }

                // Compute Cut Length & Pierce Count
                double cutLength = outer.Length;
                int pierces = 1;

                foreach (var hole in profile.InnerHoles)
                {
                    cutLength += hole.Length;
                    pierces++;
                }

                profile.TotalCutLength = cutLength;
                profile.PierceCount = pierces;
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
            var p1Start = p1.StartPoint.ToPoint2d();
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

        private static bool IsPointsCoincident(Point3d p1, Point3d p2, double tol)
        {
            return p1.DistanceTo(p2) <= tol;
        }

        public static bool IsInside(Point2d pt, Polyline pline)
        {
            // Ray-casting point-in-polygon algorithm
            int n = pline.NumberOfVertices;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                var vi = pline.GetPoint2dAt(i);
                var vj = pline.GetPoint2dAt(j);

                if (((vi.Y > pt.Y) != (vj.Y > pt.Y)) &&
                    (pt.X < (vj.X - vi.X) * (pt.Y - vi.Y) / (vj.Y - vi.Y + 1e-12) + vi.X))
                {
                    inside = !inside;
                }
            }
            return inside;
        }
    }
}
