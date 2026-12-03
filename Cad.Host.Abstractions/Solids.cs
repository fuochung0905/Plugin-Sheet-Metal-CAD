using System;
using System.Collections.Generic;

namespace Cad.Host
{
    public readonly record struct InterferenceResult(bool Interferes, ICadSolid? CommonSolid);

    /// <summary>Mặt cắt khối bằng mặt phẳng: diện tích và các cạnh biên (đoạn thẳng/cung) trong WCS.</summary>
    public sealed class SectionResult
    {
        public double Area { get; init; }
        public IReadOnlyList<EntityInfo> Edges { get; init; } = Array.Empty<EntityInfo>();
    }

    /// <summary>
    /// Khối đặc 3D. Có thể ở bộ nhớ (tạo bằng ISolidFactory, phải Dispose hoặc AddSolid vào bản vẽ)
    /// hoặc là khối trong bản vẽ (mở bằng ICadTransaction.OpenSolid, Dispose không xoá).
    /// Các phép boolean làm RỖNG khối công cụ (giống AutoCAD) — vẫn phải Dispose công cụ.
    /// </summary>
    public interface ICadSolid : IDisposable
    {
        bool IsInDrawing { get; }
        CadEntityId Id { get; }
        bool IsEmpty { get; }
        double Volume { get; }
        Point3 Centroid { get; }
        Extents3 Bounds { get; }

        void Transform(Matrix4 transform);
        void Unite(ICadSolid tool);
        void Subtract(ICadSolid tool);
        void Intersect(ICadSolid tool);
        ICadSolid Clone();
        /// <summary>Cắt bằng mặt phẳng: giữ phía pháp tuyến hướng tới; trả về nửa kia nếu <paramref name="returnOtherHalf"/>.</summary>
        ICadSolid? Slice(Plane3 plane, bool returnOtherHalf);
        SectionResult Section(Plane3 plane);
        InterferenceResult CheckInterference(ICadSolid other, bool createCommonSolid);
    }

    /// <summary>Tạo khối 3D trong bộ nhớ.</summary>
    public interface ISolidFactory
    {
        /// <summary>Hộp tâm tại gốc, cạnh dọc trục X/Y/Z.</summary>
        ICadSolid CreateBox(double lengthX, double widthY, double heightZ);
        /// <summary>Hình nón cụt / trụ, tâm tại gốc, trục Z, chiều cao <paramref name="height"/> (giống Solid3d.CreateFrustum).</summary>
        ICadSolid CreateFrustum(double height, double bottomRadius, double topRadius);
        ICadSolid CreateCylinder(double radius, double height);
        ICadSolid CreateSphere(double radius);
        /// <summary>Đùn vùng (vòng đầu là biên ngoài, các vòng sau là lỗ) theo pháp tuyến mặt phẳng.</summary>
        ICadSolid CreateExtruded(IReadOnlyList<ProfileLoop> loops, double height, double taperAngle = 0);
        /// <summary>Quay vùng quanh trục (góc radian, chiều dương quanh hướng trục).</summary>
        ICadSolid CreateRevolved(IReadOnlyList<ProfileLoop> loops, Point3 axisPoint, Vector3 axisDirection, double angle);
        /// <summary>Lưới tam giác → khối (null nếu lưới hở, không đổi được).</summary>
        ICadSolid? CreateFromMesh(IReadOnlyList<Point3> vertices, IReadOnlyList<int[]> faces, bool smooth = false);
    }
}
