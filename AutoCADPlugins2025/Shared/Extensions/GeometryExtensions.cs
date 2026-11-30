using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AutoCAD.Shared.Extensions
{
    public static class GeometryExtensions
    {
        public static double GetArea(this Extents3d ext)
        {
            double width = Math.Abs(ext.MaxPoint.X - ext.MinPoint.X);
            double height = Math.Abs(ext.MaxPoint.Y - ext.MinPoint.Y);
            return width * height;
        }

        public static double GetWidth(this Extents3d ext)
        {
            return Math.Abs(ext.MaxPoint.X - ext.MinPoint.X);
        }

        public static double GetHeight(this Extents3d ext)
        {
            return Math.Abs(ext.MaxPoint.Y - ext.MinPoint.Y);
        }

        public static Point3d GetCenter(this Extents3d ext)
        {
            return new Point3d(
                (ext.MinPoint.X + ext.MaxPoint.X) * 0.5,
                (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5,
                (ext.MinPoint.Z + ext.MaxPoint.Z) * 0.5
            );
        }

        public static Point2d ToPoint2d(this Point3d pt)
        {
            return new Point2d(pt.X, pt.Y);
        }

        public static Point3d ToPoint3d(this Point2d pt, double z = 0.0)
        {
            return new Point3d(pt.X, pt.Y, z);
        }
    }
}
