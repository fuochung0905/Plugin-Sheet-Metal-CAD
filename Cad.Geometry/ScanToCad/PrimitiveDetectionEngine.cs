using System;
using System.Collections.Generic;
using System.Linq;
using Cad.Contracts.Common;
using Cad.Contracts.ScanToCad;

namespace Cad.Geometry.ScanToCad
{
    public static class PrimitiveDetectionEngine
    {
        public static PrimitiveExtractionData DetectPrimitives(TriangleMeshData mesh, DetectionSettings settings)
        {
            var result = new PrimitiveExtractionData();
            var remainingFaces = new HashSet<int>(Enumerable.Range(0, mesh.Faces.Count));
            double cosAngleTol = Math.Cos(settings.AngleToleranceDeg * Math.PI / 180.0);

            DetectCylinders(mesh, remainingFaces, settings, result);
            DetectPlanes(mesh, remainingFaces, settings, result, cosAngleTol);

            result.UnclassifiedFaceCount = remainingFaces.Count;
            return result;
        }

        private static void DetectPlanes(
            TriangleMeshData mesh,
            HashSet<int> remainingFaces,
            DetectionSettings settings,
            PrimitiveExtractionData result,
            double cosAngleTol)
        {
            while (remainingFaces.Count >= settings.MinFacesPerPrimitive)
            {
                int seedIdx = remainingFaces.First();
                var seedFace = mesh.Faces[seedIdx];
                var candidateIndices = new List<int> { seedIdx };

                var normal = seedFace.Normal;
                var origin = seedFace.Centroid;

                foreach (var idx in remainingFaces)
                {
                    if (idx == seedIdx) continue;
                    var f = mesh.Faces[idx];

                    double dot = normal.Dot(f.Normal);
                    if (dot >= cosAngleTol)
                    {
                        double dist = Math.Abs(normal.Dot(f.Centroid.Subtract(origin)));
                        if (dist <= settings.DistanceTolerance)
                        {
                            candidateIndices.Add(idx);
                        }
                    }
                }

                if (candidateIndices.Count >= settings.MinFacesPerPrimitive)
                {
                    var plane = new PlanePrimitiveData();
                    double avgX = 0, avgY = 0, avgZ = 0;
                    double totalArea = 0;
                    var avgNormal = Vector3Data.ZAxis;
                    var ext = new BoundingBox3Data();
                    bool hasExt = false;

                    foreach (var idx in candidateIndices)
                    {
                        var f = mesh.Faces[idx];
                        plane.MemberFaces.Add(f);
                        remainingFaces.Remove(idx);

                        avgX += f.Centroid.X;
                        avgY += f.Centroid.Y;
                        avgZ += f.Centroid.Z;
                        avgNormal = avgNormal.Add(f.Normal.Scale(f.Area));
                        totalArea += f.Area;

                        if (!hasExt)
                        {
                            ext = new BoundingBox3Data(f.V1, f.V1);
                            hasExt = true;
                        }
                        ext = ext.Expand(f.V1).Expand(f.V2).Expand(f.V3);
                    }

                    int count = candidateIndices.Count;
                    plane.Center = new Point3Data(avgX / count, avgY / count, avgZ / count);
                    plane.Normal = avgNormal.Normalize();
                    plane.Area = totalArea;
                    plane.BoundingBox = ext;

                    result.Planes.Add(plane);
                }
                else
                {
                    remainingFaces.Remove(seedIdx);
                }
            }
        }

        private static void DetectCylinders(
            TriangleMeshData mesh,
            HashSet<int> remainingFaces,
            DetectionSettings settings,
            PrimitiveExtractionData result)
        {
            var candidateAxes = new[] { Vector3Data.XAxis, Vector3Data.YAxis, Vector3Data.ZAxis };

            foreach (var axis in candidateAxes)
            {
                var candidateFaces = new List<int>();
                double sinTol = Math.Sin(settings.AngleToleranceDeg * Math.PI / 180.0);

                foreach (var idx in remainingFaces)
                {
                    var f = mesh.Faces[idx];
                    double dotAxis = Math.Abs(f.Normal.Dot(axis));
                    if (dotAxis <= sinTol)
                    {
                        candidateFaces.Add(idx);
                    }
                }

                if (candidateFaces.Count >= settings.MinFacesPerPrimitive)
                {
                    ClusterCylinderCandidates(mesh, candidateFaces, axis, remainingFaces, settings, result);
                }
            }
        }

        private static void ClusterCylinderCandidates(
            TriangleMeshData mesh,
            List<int> candidateFaces,
            Vector3Data axis,
            HashSet<int> remainingFaces,
            DetectionSettings settings,
            PrimitiveExtractionData result)
        {
            var (uIdx, vIdx) = GetPerpendicularIndices(axis);

            double sumU = 0, sumV = 0;
            foreach (var idx in candidateFaces)
            {
                var c = mesh.Faces[idx].Centroid;
                sumU += GetCoord(c, uIdx);
                sumV += GetCoord(c, vIdx);
            }
            double centerU = sumU / candidateFaces.Count;
            double centerV = sumV / candidateFaces.Count;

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

            if (radiusVariance <= settings.DistanceTolerance * 3.0 && avgRadius > 1.0)
            {
                var cyl = new CylinderPrimitiveData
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

                    double h = new Vector3Data(f.Centroid.X, f.Centroid.Y, f.Centroid.Z).Dot(axis);
                    if (h < minH) minH = h;
                    if (h > maxH) maxH = h;

                    var axisPt = CreatePoint(centerU, centerV, h, axis);
                    var radialVec = f.Centroid.Subtract(axisPt).Normalize();
                    if (f.Normal.Dot(radialVec) < 0)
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

        private static (int, int) GetPerpendicularIndices(Vector3Data axis)
        {
            if (Math.Abs(axis.Z) > 0.9) return (0, 1);
            if (Math.Abs(axis.Y) > 0.9) return (0, 2);
            return (1, 2);
        }

        private static double GetCoord(Point3Data pt, int idx)
        {
            return idx == 0 ? pt.X : (idx == 1 ? pt.Y : pt.Z);
        }

        private static Point3Data CreatePoint(double u, double v, double h, Vector3Data axis)
        {
            if (Math.Abs(axis.Z) > 0.9) return new Point3Data(u, v, h);
            if (Math.Abs(axis.Y) > 0.9) return new Point3Data(u, h, v);
            return new Point3Data(h, u, v);
        }
    }
}
