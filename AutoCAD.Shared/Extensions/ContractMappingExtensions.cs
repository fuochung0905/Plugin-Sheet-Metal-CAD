using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Common;

namespace AutoCAD.Shared.Extensions
{
    public static class ContractMappingExtensions
    {
        public static Point2Data ToData(this Point2d pt) => new(pt.X, pt.Y);

        public static Point2d ToAcadPoint2d(this Point2Data pt) => new(pt.X, pt.Y);

        public static Point3Data ToData(this Point3d pt) => new(pt.X, pt.Y, pt.Z);

        public static Point3d ToAcadPoint3d(this Point3Data pt) => new(pt.X, pt.Y, pt.Z);

        public static Vector3Data ToData(this Vector3d vec) => new(vec.X, vec.Y, vec.Z);

        public static Vector3d ToAcadVector3d(this Vector3Data vec) => new(vec.X, vec.Y, vec.Z);

        public static BoundingBox3Data ToData(this Extents3d ext) =>
            new(ext.MinPoint.ToData(), ext.MaxPoint.ToData());

        public static Extents3d ToAcadExtents3d(this BoundingBox3Data box) =>
            new(box.MinPoint.ToAcadPoint3d(), box.MaxPoint.ToAcadPoint3d());
    }
}
