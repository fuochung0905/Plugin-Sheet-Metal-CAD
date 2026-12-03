using System;
using System.Globalization;

namespace Cad.Host
{
    /// <summary>Điểm 3D (toạ độ thế giới WCS trừ khi ghi khác).</summary>
    public readonly record struct Point3(double X, double Y, double Z)
    {
        public static readonly Point3 Origin = new(0, 0, 0);
        public static Point3 operator +(Point3 point, Vector3 vector) => new(point.X + vector.X, point.Y + vector.Y, point.Z + vector.Z);
        public static Point3 operator -(Point3 point, Vector3 vector) => new(point.X - vector.X, point.Y - vector.Y, point.Z - vector.Z);
        public static Vector3 operator -(Point3 first, Point3 second) => new(first.X - second.X, first.Y - second.Y, first.Z - second.Z);
        public double DistanceTo(Point3 other) => (this - other).Length;
        public Point3 TransformBy(Matrix4 matrix) => matrix.Apply(this);
        public Vector3 AsVector() => new(X, Y, Z);
        public Point2 To2D() => new(X, Y);
        public bool IsEqualTo(Point3 other, double tolerance = 1e-9) => DistanceTo(other) <= tolerance;
        public static Point3 Midpoint(Point3 first, Point3 second) => new((first.X + second.X) / 2, (first.Y + second.Y) / 2, (first.Z + second.Z) / 2);
        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "({0:0.###}, {1:0.###}, {2:0.###})", X, Y, Z);
    }

    public readonly record struct Point2(double X, double Y)
    {
        public static Point2 operator +(Point2 point, Vector2 vector) => new(point.X + vector.X, point.Y + vector.Y);
        public static Vector2 operator -(Point2 first, Point2 second) => new(first.X - second.X, first.Y - second.Y);
        public double DistanceTo(Point2 other) => Math.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y));
        public Point3 To3D(double z = 0) => new(X, Y, z);
    }

    public readonly record struct Vector2(double X, double Y)
    {
        public double Length => Math.Sqrt(X * X + Y * Y);
        public double Angle => Math.Atan2(Y, X);
    }

    public readonly record struct Vector3(double X, double Y, double Z)
    {
        public static readonly Vector3 XAxis = new(1, 0, 0);
        public static readonly Vector3 YAxis = new(0, 1, 0);
        public static readonly Vector3 ZAxis = new(0, 0, 1);
        public static readonly Vector3 Zero = new(0, 0, 0);

        public static Vector3 operator +(Vector3 first, Vector3 second) => new(first.X + second.X, first.Y + second.Y, first.Z + second.Z);
        public static Vector3 operator -(Vector3 first, Vector3 second) => new(first.X - second.X, first.Y - second.Y, first.Z - second.Z);
        public static Vector3 operator -(Vector3 vector) => new(-vector.X, -vector.Y, -vector.Z);
        public static Vector3 operator *(Vector3 vector, double factor) => new(vector.X * factor, vector.Y * factor, vector.Z * factor);
        public static Vector3 operator *(double factor, Vector3 vector) => vector * factor;

        public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
        public Vector3 Normalized()
        {
            double length = Length;
            return length < 1e-12 ? this : this * (1.0 / length);
        }
        public double Dot(Vector3 other) => X * other.X + Y * other.Y + Z * other.Z;
        public Vector3 Cross(Vector3 other) => new(Y * other.Z - Z * other.Y, Z * other.X - X * other.Z, X * other.Y - Y * other.X);
        public Vector3 TransformBy(Matrix4 matrix) => matrix.ApplyToVector(this);
        public Point3 AsPoint() => new(X, Y, Z);
        public double AngleTo(Vector3 other) => Math.Acos(Math.Max(-1, Math.Min(1, Normalized().Dot(other.Normalized()))));
        /// <summary>Một vector vuông góc bất kỳ (ổn định số).</summary>
        public Vector3 Perpendicular() => Math.Abs(X) < 0.9 ? XAxis.Cross(this).Normalized() : YAxis.Cross(this).Normalized();
        public bool IsParallelTo(Vector3 other, double tolerance = 1e-9) => Cross(other).Length <= tolerance * Math.Max(1, Length * other.Length);
    }

    /// <summary>Mặt phẳng: điểm gốc + pháp tuyến (đơn vị).</summary>
    public readonly record struct Plane3(Point3 Origin, Vector3 Normal)
    {
        public double SignedDistanceTo(Point3 point) => (point - Origin).Dot(Normal.Normalized());
    }

    /// <summary>Hộp bao thẳng trục.</summary>
    public readonly record struct Extents3(Point3 Min, Point3 Max)
    {
        public Point3 Center => Point3.Midpoint(Min, Max);
        public Vector3 Size => Max - Min;
        public double Width => Max.X - Min.X;
        public double Height => Max.Y - Min.Y;
        public double Depth => Max.Z - Min.Z;
        public Extents3 Union(Extents3 other) => new(
            new Point3(Math.Min(Min.X, other.Min.X), Math.Min(Min.Y, other.Min.Y), Math.Min(Min.Z, other.Min.Z)),
            new Point3(Math.Max(Max.X, other.Max.X), Math.Max(Max.Y, other.Max.Y), Math.Max(Max.Z, other.Max.Z)));
        public bool Contains(Point3 point, double tolerance = 0) =>
            point.X >= Min.X - tolerance && point.X <= Max.X + tolerance &&
            point.Y >= Min.Y - tolerance && point.Y <= Max.Y + tolerance &&
            point.Z >= Min.Z - tolerance && point.Z <= Max.Z + tolerance;
        public bool Overlaps(Extents3 other, double tolerance = 0) =>
            Min.X < other.Max.X - tolerance && other.Min.X < Max.X - tolerance &&
            Min.Y < other.Max.Y - tolerance && other.Min.Y < Max.Y - tolerance &&
            Min.Z < other.Max.Z - tolerance && other.Min.Z < Max.Z - tolerance;
    }

    /// <summary>
    /// Ma trận biến đổi 4×4 (affine), lưu 16 số theo HÀNG (cùng quy ước Matrix3d.ToArray() của AutoCAD và metadata cũ).
    /// </summary>
    public readonly struct Matrix4 : IEquatable<Matrix4>
    {
        private readonly double[]? _values;

        public Matrix4(double[] values)
        {
            if (values == null || values.Length != 16) throw new ArgumentException("Ma trận cần đúng 16 số.", nameof(values));
            _values = (double[])values.Clone();
        }

        private double[] Values => _values ?? IdentityValues;
        private static readonly double[] IdentityValues = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

        public static Matrix4 Identity => new(IdentityValues);
        public double this[int row, int column] => Values[row * 4 + column];
        public double[] ToArray() => (double[])Values.Clone();
        public Vector3 Translation => new(Values[3], Values[7], Values[11]);
        public Vector3 XAxis => new(Values[0], Values[4], Values[8]);
        public Vector3 YAxis => new(Values[1], Values[5], Values[9]);
        public Vector3 ZAxis => new(Values[2], Values[6], Values[10]);
        public bool IsIdentity => IsEqualTo(Identity);

        public static Matrix4 operator *(Matrix4 first, Matrix4 second)
        {
            var left = first.Values;
            var right = second.Values;
            var result = new double[16];
            for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                {
                    double sum = 0;
                    for (int index = 0; index < 4; index++) sum += left[row * 4 + index] * right[index * 4 + column];
                    result[row * 4 + column] = sum;
                }
            return new Matrix4(result);
        }

        public Point3 Apply(Point3 point)
        {
            var values = Values;
            return new Point3(
                values[0] * point.X + values[1] * point.Y + values[2] * point.Z + values[3],
                values[4] * point.X + values[5] * point.Y + values[6] * point.Z + values[7],
                values[8] * point.X + values[9] * point.Y + values[10] * point.Z + values[11]);
        }

        public Vector3 ApplyToVector(Vector3 vector)
        {
            var values = Values;
            return new Vector3(
                values[0] * vector.X + values[1] * vector.Y + values[2] * vector.Z,
                values[4] * vector.X + values[5] * vector.Y + values[6] * vector.Z,
                values[8] * vector.X + values[9] * vector.Y + values[10] * vector.Z);
        }

        public double Determinant3
        {
            get
            {
                var values = Values;
                return values[0] * (values[5] * values[10] - values[6] * values[9])
                     - values[1] * (values[4] * values[10] - values[6] * values[8])
                     + values[2] * (values[4] * values[9] - values[5] * values[8]);
            }
        }

        /// <summary>Nghịch đảo affine (phần 3×3 tổng quát + tịnh tiến).</summary>
        public Matrix4 Inverse()
        {
            var values = Values;
            double a = values[0], b = values[1], c = values[2], d = values[4], e = values[5], f = values[6], g = values[8], h = values[9], i = values[10];
            double determinant = Determinant3;
            if (Math.Abs(determinant) < 1e-15) throw new InvalidOperationException("Ma trận suy biến, không nghịch đảo được.");
            double inverse = 1.0 / determinant;
            double[] linear =
            {
                (e * i - f * h) * inverse, (c * h - b * i) * inverse, (b * f - c * e) * inverse,
                (f * g - d * i) * inverse, (a * i - c * g) * inverse, (c * d - a * f) * inverse,
                (d * h - e * g) * inverse, (b * g - a * h) * inverse, (a * e - b * d) * inverse,
            };
            double translationX = values[3], translationY = values[7], translationZ = values[11];
            return new Matrix4(new[]
            {
                linear[0], linear[1], linear[2], -(linear[0] * translationX + linear[1] * translationY + linear[2] * translationZ),
                linear[3], linear[4], linear[5], -(linear[3] * translationX + linear[4] * translationY + linear[5] * translationZ),
                linear[6], linear[7], linear[8], -(linear[6] * translationX + linear[7] * translationY + linear[8] * translationZ),
                0, 0, 0, 1
            });
        }

        public bool IsEqualTo(Matrix4 other, double rotationTolerance = 1e-9, double positionTolerance = 1e-6)
        {
            var left = Values;
            var right = other.Values;
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                    if (Math.Abs(left[row * 4 + column] - right[row * 4 + column]) > rotationTolerance) return false;
                if (Math.Abs(left[row * 4 + 3] - right[row * 4 + 3]) > positionTolerance) return false;
            }
            return true;
        }

        public static Matrix4 Displacement(Vector3 vector)
        {
            var values = (double[])IdentityValues.Clone();
            values[3] = vector.X; values[7] = vector.Y; values[11] = vector.Z;
            return new Matrix4(values);
        }

        /// <summary>Quay góc (radian, theo chiều dương quanh trục) quanh trục đi qua <paramref name="center"/>.</summary>
        public static Matrix4 Rotation(double angleRadians, Vector3 axis, Point3 center)
        {
            var unit = axis.Normalized();
            double cosine = Math.Cos(angleRadians), sine = Math.Sin(angleRadians), oneMinusCosine = 1 - cosine;
            double x = unit.X, y = unit.Y, z = unit.Z;
            var values = new[]
            {
                cosine + x * x * oneMinusCosine, x * y * oneMinusCosine - z * sine, x * z * oneMinusCosine + y * sine, 0,
                y * x * oneMinusCosine + z * sine, cosine + y * y * oneMinusCosine, y * z * oneMinusCosine - x * sine, 0,
                z * x * oneMinusCosine - y * sine, z * y * oneMinusCosine + x * sine, cosine + z * z * oneMinusCosine, 0,
                0, 0, 0, 1
            };
            var rotation = new Matrix4(values);
            var moved = rotation.Apply(center);
            values[3] = center.X - moved.X; values[7] = center.Y - moved.Y; values[11] = center.Z - moved.Z;
            return new Matrix4(values);
        }

        public static Matrix4 Scaling(double factor, Point3 center)
        {
            var values = new[] { factor, 0, 0, center.X * (1 - factor), 0, factor, 0, center.Y * (1 - factor), 0, 0, factor, center.Z * (1 - factor), 0, 0, 0, 1 };
            return new Matrix4(values);
        }

        /// <summary>Đối xứng qua mặt phẳng.</summary>
        public static Matrix4 Mirroring(Plane3 plane)
        {
            var normal = plane.Normal.Normalized();
            double x = normal.X, y = normal.Y, z = normal.Z;
            double distance = 2 * plane.Origin.AsVector().Dot(normal);
            return new Matrix4(new[]
            {
                1 - 2 * x * x, -2 * x * y, -2 * x * z, x * distance,
                -2 * y * x, 1 - 2 * y * y, -2 * y * z, y * distance,
                -2 * z * x, -2 * z * y, 1 - 2 * z * z, z * distance,
                0, 0, 0, 1
            });
        }

        /// <summary>Hệ trục (gốc + 3 trục) → ma trận đặt từ hệ toạ độ cục bộ sang thế giới.</summary>
        public static Matrix4 FromCoordinateSystem(Point3 origin, Vector3 xAxis, Vector3 yAxis, Vector3 zAxis) => new(new[]
        {
            xAxis.X, yAxis.X, zAxis.X, origin.X,
            xAxis.Y, yAxis.Y, zAxis.Y, origin.Y,
            xAxis.Z, yAxis.Z, zAxis.Z, origin.Z,
            0, 0, 0, 1
        });

        /// <summary>Đưa hệ trục nguồn trùng hệ trục đích.</summary>
        public static Matrix4 AlignCoordinateSystem(Point3 fromOrigin, Vector3 fromX, Vector3 fromY, Vector3 fromZ,
                                                    Point3 toOrigin, Vector3 toX, Vector3 toY, Vector3 toZ) =>
            FromCoordinateSystem(toOrigin, toX, toY, toZ) * FromCoordinateSystem(fromOrigin, fromX, fromY, fromZ).Inverse();

        /// <summary>Mặt phẳng XY cục bộ (Z = pháp tuyến) → thế giới, giống Matrix3d.PlaneToWorld.</summary>
        public static Matrix4 PlaneToWorld(Point3 origin, Vector3 normal)
        {
            var zAxis = normal.Normalized();
            var xAxis = ArbitraryXAxis(zAxis);
            var yAxis = zAxis.Cross(xAxis).Normalized();
            return FromCoordinateSystem(origin, xAxis, yAxis, zAxis);
        }

        /// <summary>Thuật toán trục X tuỳ ý (Arbitrary Axis Algorithm của DXF) — cùng kết quả với hệ OCS của AutoCAD.</summary>
        public static Vector3 ArbitraryXAxis(Vector3 normal)
        {
            var unit = normal.Normalized();
            var xAxis = Math.Abs(unit.X) < 1.0 / 64 && Math.Abs(unit.Y) < 1.0 / 64 ? Vector3.YAxis.Cross(unit) : Vector3.ZAxis.Cross(unit);
            return xAxis.Normalized();
        }

        public bool Equals(Matrix4 other) => IsEqualTo(other, 0, 0);
        public override bool Equals(object? obj) => obj is Matrix4 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Values[0], Values[3], Values[7], Values[11]);
    }
}
