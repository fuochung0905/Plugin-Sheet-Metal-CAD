using System;
using System.Collections.Generic;

namespace Cad.Host
{
    /// <summary>
    /// Định danh một đối tượng trong bản vẽ, độc lập phần mềm CAD.
    /// <see cref="Native"/> là định danh gốc của nền (vd ObjectId của AutoCAD) — chỉ project cài đặt (Cad.Host.*) được đọc.
    /// </summary>
    public readonly struct CadEntityId : IEquatable<CadEntityId>
    {
        public CadEntityId(object? native, long handle)
        {
            Native = native;
            Handle = handle;
        }

        public object? Native { get; }
        /// <summary>Handle cố định trong file DWG (lưu được, tìm lại được qua ICadTransaction.FindByHandle).</summary>
        public long Handle { get; }
        public bool IsNull => Native == null;
        public static CadEntityId Null => default;

        public bool Equals(CadEntityId other) => Equals(Native, other.Native);
        public override bool Equals(object? obj) => obj is CadEntityId other && Equals(other);
        public override int GetHashCode() => Native?.GetHashCode() ?? 0;
        public static bool operator ==(CadEntityId first, CadEntityId second) => first.Equals(second);
        public static bool operator !=(CadEntityId first, CadEntityId second) => !first.Equals(second);
        public override string ToString() => IsNull ? "(null)" : Handle.ToString("X");
    }

    public enum CadEntityKind
    {
        Unknown, Line, Circle, Arc, Polyline, Polyline3d, Spline, Ellipse, Text, MText, BlockReference,
        Solid3d, Region, Surface, Mesh, Dimension, Table, Hatch, Leader, Point, Other
    }

    /// <summary>Thuộc tính hiển thị khi tạo/sửa entity. Giá trị null = giữ mặc định/ByLayer.</summary>
    public sealed record EntityStyle
    {
        public string? Layer { get; init; }
        /// <summary>Mã màu ACI (1..255); 256 = ByLayer, 0 = ByBlock; null = mặc định.</summary>
        public int? ColorIndex { get; init; }
        public string? Linetype { get; init; }
        /// <summary>Độ dày nét theo 1/100 mm (vd 25 = 0.25 mm); −1 = ByLayer.</summary>
        public int? LineWeight { get; init; }
        /// <summary>Độ trong suốt 0..90 (%).</summary>
        public int? TransparencyPercent { get; init; }

        public static EntityStyle OnLayer(string layer) => new() { Layer = layer };
        public static EntityStyle OnLayer(string layer, int colorIndex) => new() { Layer = layer, ColorIndex = colorIndex };
    }

    /// <summary>Đỉnh polyline 2D: điểm + bulge (tan(góc quét/4), dương = ngược kim đồng hồ) của đoạn bắt đầu tại đỉnh này.</summary>
    public readonly record struct PolylineVertex(double X, double Y, double Bulge = 0)
    {
        public Point2 Point => new(X, Y);
    }

    public enum TextJustify { Left, Center, Right, MiddleCenter, MiddleLeft, TopLeft }

    /// <summary>Dữ liệu đọc được của một entity (chỉ đọc, chụp tại thời điểm đọc).</summary>
    public sealed class EntityInfo
    {
        public CadEntityId Id { get; init; }
        public CadEntityKind Kind { get; init; }
        /// <summary>Tên lớp gốc của nền CAD (để ghi log/chẩn đoán).</summary>
        public string NativeTypeName { get; init; } = string.Empty;
        public string Layer { get; init; } = string.Empty;
        public int ColorIndex { get; init; } = 256;
        public string Linetype { get; init; } = string.Empty;
        public Extents3? Bounds { get; init; }
        public bool IsErased { get; init; }

        // ---- Đường cong ----
        public bool IsCurve { get; init; }
        public bool IsClosed { get; init; }
        public Point3 StartPoint { get; init; }
        public Point3 EndPoint { get; init; }
        public double Length { get; init; }

        // ---- Tròn / cung ----
        public Point3 Center { get; init; }
        public double Radius { get; init; }
        public Vector3 Normal { get; init; } = Vector3.ZAxis;
        /// <summary>Góc đầu/cuối (radian) trong hệ OCS của cung (ngược kim đồng hồ quanh Normal).</summary>
        public double StartAngle { get; init; }
        public double EndAngle { get; init; }

        // ---- Polyline ----
        /// <summary>Đỉnh polyline 2D trong hệ OCS (bulge theo đỉnh) — rỗng nếu không phải polyline 2D.</summary>
        public IReadOnlyList<PolylineVertex> Vertices { get; init; } = Array.Empty<PolylineVertex>();
        public double Elevation { get; init; }
        /// <summary>Đỉnh dạng 3D (WCS) — polyline 2D lẫn 3D.</summary>
        public IReadOnlyList<Point3> Points { get; init; } = Array.Empty<Point3>();

        // ---- Chữ ----
        public string Text { get; init; } = string.Empty;
        public double TextHeight { get; init; }
        public Point3 Position { get; init; }

        // ---- Block ----
        public string BlockName { get; init; } = string.Empty;
        public Matrix4 BlockTransform { get; init; } = Matrix4.Identity;

        // ---- Bảng ----
        /// <summary>Ô [0,0] của bảng (thường là tiêu đề).</summary>
        public string TableTitle { get; init; } = string.Empty;
    }

    public sealed class LayerDefinition
    {
        public string Name { get; init; } = "0";
        public int ColorIndex { get; init; } = 7;
        public string? Linetype { get; init; }
        public int? LineWeight { get; init; }
        public bool Plottable { get; init; } = true;
        public string Description { get; init; } = string.Empty;
    }

    /// <summary>Định dạng kích thước dùng chung cho các hàm AddDimension.</summary>
    public sealed record DimensionAppearance
    {
        public double? TextHeight { get; init; }
        public double? ArrowSize { get; init; }
        public int? Decimals { get; init; }
        public bool SuppressTrailingZeros { get; init; } = true;
        public double? ExtensionOffset { get; init; }
        public double? ExtensionExtend { get; init; }
    }

    /// <summary>Bảng (Table) cần tạo.</summary>
    public sealed class TableDefinition
    {
        public Point3 Position { get; init; }
        public string Title { get; init; } = string.Empty;
        public IReadOnlyList<string> Headers { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string[]> Rows { get; init; } = Array.Empty<string[]>();
        public double TextHeight { get; init; } = 3.5;
        public double RowHeight { get; init; } = 8;
        public double ColumnWidth { get; init; } = 40;
    }

    /// <summary>Vòng biên khép kín cho tạo vùng/khối: polyline trong một mặt phẳng hoặc một đường tròn.</summary>
    public sealed class ProfileLoop
    {
        /// <summary>Hệ mặt phẳng của vòng: gốc + trục X + pháp tuyến (Z).</summary>
        public Point3 PlaneOrigin { get; init; }
        public Vector3 PlaneXAxis { get; init; } = Vector3.XAxis;
        public Vector3 PlaneNormal { get; init; } = Vector3.ZAxis;
        public IReadOnlyList<PolylineVertex> Vertices { get; init; } = Array.Empty<PolylineVertex>();
        public double CircleRadius { get; init; }
        public bool IsCircle => CircleRadius > 0;

        public static ProfileLoop Circle(Point3 center, Vector3 normal, double radius) => new()
        {
            PlaneOrigin = center, PlaneNormal = normal.Normalized(), PlaneXAxis = Matrix4.ArbitraryXAxis(normal), CircleRadius = radius
        };

        public static ProfileLoop Polygon(IReadOnlyList<PolylineVertex> vertices, Point3 planeOrigin, Vector3 planeXAxis, Vector3 planeNormal) => new()
        {
            Vertices = vertices, PlaneOrigin = planeOrigin, PlaneXAxis = planeXAxis.Normalized(), PlaneNormal = planeNormal.Normalized()
        };

        /// <summary>Vòng trong mặt XY thế giới tại cao độ z.</summary>
        public static ProfileLoop InXYPlane(IReadOnlyList<PolylineVertex> vertices, double elevation = 0) =>
            Polygon(vertices, new Point3(0, 0, elevation), Vector3.XAxis, Vector3.ZAxis);
    }

    /// <summary>Lỗi khi nền CAD không thực hiện được thao tác hình học (boolean thất bại, khối rỗng…).</summary>
    public sealed class CadOperationException : Exception
    {
        public CadOperationException(string message, Exception? inner = null) : base(message, inner) { }
    }
}
