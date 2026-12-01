using System;

namespace Cad.Contracts.Common
{
    public readonly record struct Point2Data(double X, double Y)
    {
        public double DistanceTo(Point2Data other)
        {
            double dx = X - other.X;
            double dy = Y - other.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    public readonly record struct Point3Data(double X, double Y, double Z)
    {
        public static Point3Data Origin => new(0, 0, 0);

        public Vector3Data Subtract(Point3Data other) => new(X - other.X, Y - other.Y, Z - other.Z);

        public Point3Data Add(Vector3Data v) => new(X + v.X, Y + v.Y, Z + v.Z);

        public double DistanceTo(Point3Data other)
        {
            double dx = X - other.X;
            double dy = Y - other.Y;
            double dz = Z - other.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }

    public readonly record struct Vector3Data(double X, double Y, double Z)
    {
        public static Vector3Data XAxis => new(1, 0, 0);
        public static Vector3Data YAxis => new(0, 1, 0);
        public static Vector3Data ZAxis => new(0, 0, 1);

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

        public double Dot(Vector3Data other) => X * other.X + Y * other.Y + Z * other.Z;

        public Vector3Data Cross(Vector3Data other) => new(
            Y * other.Z - Z * other.Y,
            Z * other.X - X * other.Z,
            X * other.Y - Y * other.X);

        public Vector3Data Scale(double s) => new(X * s, Y * s, Z * s);

        public Vector3Data Add(Vector3Data other) => new(X + other.X, Y + other.Y, Z + other.Z);

        public Vector3Data Normalize()
        {
            double len = Length;
            return len > 1e-12 ? new Vector3Data(X / len, Y / len, Z / len) : ZAxis;
        }
    }

    public readonly record struct BoundingBox3Data(Point3Data MinPoint, Point3Data MaxPoint)
    {
        public double Width => Math.Abs(MaxPoint.X - MinPoint.X);
        public double Height => Math.Abs(MaxPoint.Y - MinPoint.Y);
        public double Depth => Math.Abs(MaxPoint.Z - MinPoint.Z);

        public Point3Data Center => new(
            (MinPoint.X + MaxPoint.X) * 0.5,
            (MinPoint.Y + MaxPoint.Y) * 0.5,
            (MinPoint.Z + MaxPoint.Z) * 0.5);

        public BoundingBox3Data Expand(Point3Data pt) => new(
            new Point3Data(Math.Min(MinPoint.X, pt.X), Math.Min(MinPoint.Y, pt.Y), Math.Min(MinPoint.Z, pt.Z)),
            new Point3Data(Math.Max(MaxPoint.X, pt.X), Math.Max(MaxPoint.Y, pt.Y), Math.Max(MaxPoint.Z, pt.Z)));
    }
}
