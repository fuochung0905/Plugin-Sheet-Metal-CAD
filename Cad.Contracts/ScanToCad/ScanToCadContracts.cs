using System.Collections.Generic;
using Cad.Contracts.Common;

namespace Cad.Contracts.ScanToCad
{
    public struct TriangleFaceData
    {
        public Point3Data V1;
        public Point3Data V2;
        public Point3Data V3;
        public Vector3Data Normal;
        public Point3Data Centroid;
        public double Area;

        public TriangleFaceData(Point3Data v1, Point3Data v2, Point3Data v3)
        {
            V1 = v1;
            V2 = v2;
            V3 = v3;
            Centroid = new Point3Data((v1.X + v2.X + v3.X) / 3.0, (v1.Y + v2.Y + v3.Y) / 3.0, (v1.Z + v2.Z + v3.Z) / 3.0);

            var edge1 = v2.Subtract(v1);
            var edge2 = v3.Subtract(v1);
            var cross = edge1.Cross(edge2);
            double length = cross.Length;
            Area = 0.5 * length;
            Normal = length > 1e-9 ? cross.Normalize() : Vector3Data.ZAxis;
        }
    }

    public class TriangleMeshData
    {
        public List<Point3Data> Vertices { get; set; } = new();
        public List<TriangleFaceData> Faces { get; set; } = new();
        public BoundingBox3Data BoundingBox { get; set; }
    }

    public class DetectionSettings
    {
        public double AngleToleranceDeg { get; set; } = 12.0;
        public double DistanceTolerance { get; set; } = 0.5;
        public int MinFacesPerPrimitive { get; set; } = 15;
    }

    public class PlanePrimitiveData
    {
        public Vector3Data Normal { get; set; }
        public Point3Data Center { get; set; }
        public double Area { get; set; }
        public List<TriangleFaceData> MemberFaces { get; set; } = new();
        public BoundingBox3Data BoundingBox { get; set; }
    }

    public class CylinderPrimitiveData
    {
        public Point3Data BaseCenter { get; set; }
        public Vector3Data Axis { get; set; }
        public double Radius { get; set; }
        public double Height { get; set; }
        public bool IsHole { get; set; }
        public List<TriangleFaceData> MemberFaces { get; set; } = new();
    }

    public class SpherePrimitiveData
    {
        public Point3Data Center { get; set; }
        public double Radius { get; set; }
        public List<TriangleFaceData> MemberFaces { get; set; } = new();
    }

    public class PrimitiveExtractionData
    {
        public List<PlanePrimitiveData> Planes { get; set; } = new();
        public List<CylinderPrimitiveData> Cylinders { get; set; } = new();
        public List<SpherePrimitiveData> Spheres { get; set; } = new();
        public int UnclassifiedFaceCount { get; set; }
    }
}
