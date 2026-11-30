using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace MeshToSolid.Core
{
    public class PlanePrimitive
    {
        public Vector3d Normal { get; set; }
        public Point3d Center { get; set; }
        public double Area { get; set; }
        public List<TriangleFace> MemberFaces { get; set; } = new();
        public Extents3d BoundingBox { get; set; }
    }

    public class CylinderPrimitive
    {
        public Point3d BaseCenter { get; set; }
        public Vector3d Axis { get; set; }
        public double Radius { get; set; }
        public double Height { get; set; }
        public bool IsHole { get; set; } // True if normals point inward (hole/bore)
        public List<TriangleFace> MemberFaces { get; set; } = new();
    }

    public class SpherePrimitive
    {
        public Point3d Center { get; set; }
        public double Radius { get; set; }
        public List<TriangleFace> MemberFaces { get; set; } = new();
    }

    public class DetectionSettings
    {
        public double AngleToleranceDeg { get; set; } = 12.0;    // Degrees
        public double DistanceTolerance { get; set; } = 0.5;     // mm
        public int MinFacesPerPrimitive { get; set; } = 15;     // Minimum triangles to qualify
    }

    public class PrimitiveExtractionResult
    {
        public List<PlanePrimitive> Planes { get; set; } = new();
        public List<CylinderPrimitive> Cylinders { get; set; } = new();
        public List<SpherePrimitive> Spheres { get; set; } = new();
        public int UnclassifiedFaceCount { get; set; }
    }

    public static class PrimitiveDetector
    {
        public static PrimitiveExtractionResult DetectPrimitives(TriangleMesh mesh, DetectionSettings settings)
        {
            var result = new PrimitiveExtractionResult();
            var remainingFaces = new HashSet<int>(Enumerable.Range(0, mesh.Faces.Count));
            double cosAngleTol = Math.Cos(settings.AngleToleranceDeg * Math.PI / 180.0);

            // Step 1: Detect Cylinders (Mechanical Holes and Shafts)
            // Group faces by curvature: faces whose normals are perpendicular to a common axis
            DetectCylinders(mesh, remainingFaces, settings, result);

            // Step 2: Detect Planes (Flat surfaces)
            DetectPlanes(mesh, remainingFaces, settings, result, cosAngleTol);

            result.UnclassifiedFaceCount = remainingFaces.Count;
            return result;
        }

        private static void DetectPlanes(
            TriangleMesh mesh,
            HashSet<int> remainingFaces,
            DetectionSettings settings,
            PrimitiveExtractionResult result,
            double cosAngleTol)
        {
            while (remainingFaces.Count >= settings.MinFacesPerPrimitive)
            {
                int seedIdx = remainingFaces.First();
                var seedFace = mesh.Faces[seedIdx];
                var candidateIndices = new List<int> { seedIdx };

                // Plane equation: n . (p - p0) = 0 => n.x*x + n.y*y + n.z*z + D = 0
                var normal = seedFace.Normal;
                var origin = seedFace.Centroid;

                foreach (var idx in remainingFaces)
                {
                    if (idx == seedIdx) continue;
                    var f = mesh.Faces[idx];

                    // Check normal alignment
                    double dot = normal.DotProduct(f.Normal);
                    if (dot >= cosAngleTol)
                    {
                        // Check distance of centroid to seed plane
                        double dist = Math.Abs(normal.DotProduct(f.Centroid - origin));
                        if (dist <= settings.DistanceTolerance)
                        {
                            candidateIndices.Add(idx);
                        }
                    }
                }

                if (candidateIndices.Count >= settings.MinFacesPerPrimitive)
                {
                    // Fit refined plane using average
                    var plane = new PlanePrimitive();
                    double avgX = 0, avgY = 0, avgZ = 0;
                    double totalArea = 0;
                    Vector3d avgNormal = Vector3d.ZAxis;
                    var ext = new Extents3d();
                    bool hasExt = false;

                    foreach (var idx in candidateIndices)
                    {
                        var f = mesh.Faces[idx];
                        plane.MemberFaces.Add(f);
                        remainingFaces.Remove(idx);

                        avgX += f.Centroid.X;
                        avgY += f.Centroid.Y;
                        avgZ += f.Centroid.Z;
                        avgNormal += f.Normal * f.Area;
                        totalArea += f.Area;

                        if (!hasExt)
                        {
                            ext = new Extents3d(f.V1, f.V1);
                            hasExt = true;
                        }
                        ext.AddPoint(f.V1);
                        ext.AddPoint(f.V2);
                        ext.AddPoint(f.V3);
                    }

                    int count = candidateIndices.Count;
                    plane.Center = new Point3d(avgX / count, avgY / count, avgZ / count);
                    plane.Normal = avgNormal.GetNormal();
                    plane.Area = totalArea;
                    plane.BoundingBox = ext;

                    result.Planes.Add(plane);
                }
                else
                {
                    // Could not form a plane with seed, remove seed to avoid infinite loop
                    remainingFaces.Remove(seedIdx);
                }
            }
        }

        private static void DetectCylinders(
            TriangleMesh mesh,
            HashSet<int> remainingFaces,
            DetectionSettings settings,
            PrimitiveExtractionResult result)
        {
            // Standard principal axes for mechanical parts: X, Y, Z
            var candidateAxes = new[] { Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis };

            foreach (var axis in candidateAxes)
            {
                var candidateFaces = new List<int>();

                foreach (var idx in remainingFaces)
                {
                    var f = mesh.Faces[idx];
                    // Cylinder face normals must be perpendicular to cylinder axis: n . axis ~ 0
                    double dotAxis = Math.Abs(f.Normal.DotProduct(axis));
                    if (dotAxis <= Math.Sin(settings.AngleToleranceDeg * Math.PI / 180.0))
                    {
                        candidateFaces.Add(idx);
                    }
                }

                if (candidateFaces.Count >= settings.MinFacesPerPrimitive)
                {
                    // Cluster faces into individual cylinders by radial distance & center
                    ClusterCylinderCandidates(mesh, candidateFaces, axis, remainingFaces, settings, result);
                }
            }
        }

        private static void ClusterCylinderCandidates(
            TriangleMesh mesh,
            List<int> candidateFaces,
            Vector3d axis,
            HashSet<int> remainingFaces,
            DetectionSettings settings,
            PrimitiveExtractionResult result)
        {
            // Project centroids onto plane perpendicular to axis
            // For ZAxis: X, Y coordinates
            var (uIdx, vIdx) = GetPerpendicularIndices(axis);

            // Compute center of gravity in 2D
            double sumU = 0, sumV = 0;
            foreach (var idx in candidateFaces)
            {
                var c = mesh.Faces[idx].Centroid;
                sumU += GetCoord(c, uIdx);
                sumV += GetCoord(c, vIdx);
            }
            double centerU = sumU / candidateFaces.Count;
            double centerV = sumV / candidateFaces.Count;

            // Compute radii to center
            var radii = new List<double>();
            foreach (var idx in candidateFaces)
            {
                var c = mesh.Faces[idx].Centroid;
                double du = GetCoord(c, uIdx) - centerU;
                double dv = GetCoord(c, vIdx) - centerV;
                radii.Add(Math.Sqrt(du * du + dv * dv));
            }

            double avgRadius = radii.Average();
            double radiusVariance = radii.Select(r => Math.Abs(r - avgRadius)).Average();

            // If radius is sufficiently consistent, we found a cylinder!
            if (radiusVariance <= settings.DistanceTolerance * 3.0 && avgRadius > 1.0)
            {
                var cyl = new CylinderPrimitive
                {
                    Axis = axis,
                    Radius = avgRadius
                };

                double minH = double.MaxValue;
                double maxH = double.MinValue;
                int inwardNormals = 0;

                foreach (var idx in candidateFaces)
                {
                    var f = mesh.Faces[idx];
                    cyl.MemberFaces.Add(f);
                    remainingFaces.Remove(idx);

                    double h = f.Centroid.GetAsVector().DotProduct(axis);
                    if (h < minH) minH = h;
                    if (h > maxH) maxH = h;

                    // Check if normals point inward (hole) or outward (boss)
                    var radialVec = (f.Centroid - CreatePoint(centerU, centerV, h, axis)).GetNormal();
                    if (f.Normal.DotProduct(radialVec) < 0)
                    {
                        inwardNormals++;
                    }
                }

                cyl.Height = Math.Max(maxH - minH, 1.0);
                cyl.IsHole = inwardNormals > (candidateFaces.Count * 0.5);
                cyl.BaseCenter = CreatePoint(centerU, centerV, minH, axis);

                result.Cylinders.Add(cyl);
            }
        }

        private static (int, int) GetPerpendicularIndices(Vector3d axis)
        {
            if (Math.Abs(axis.Z) > 0.9) return (0, 1); // X, Y
            if (Math.Abs(axis.Y) > 0.9) return (0, 2); // X, Z
            return (1, 2);                             // Y, Z
        }

        private static double GetCoord(Point3d pt, int idx)
        {
            return idx == 0 ? pt.X : (idx == 1 ? pt.Y : pt.Z);
        }

        private static Point3d CreatePoint(double u, double v, double h, Vector3d axis)
        {
            if (Math.Abs(axis.Z) > 0.9) return new Point3d(u, v, h);
            if (Math.Abs(axis.Y) > 0.9) return new Point3d(u, h, v);
            return new Point3d(h, u, v);
        }
    }
}
