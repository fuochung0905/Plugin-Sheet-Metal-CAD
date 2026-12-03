using System;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace Cad.Host.AutoCAD
{
    /// <summary>Đổi kiểu giữa API riêng và AutoCAD.</summary>
    internal static class Conversions
    {
        public static Point3d ToAcad(this Point3 point) => new(point.X, point.Y, point.Z);
        public static Point3 ToHost(this Point3d point) => new(point.X, point.Y, point.Z);
        public static Point2d ToAcad(this Point2 point) => new(point.X, point.Y);
        public static Vector3d ToAcad(this Vector3 vector) => new(vector.X, vector.Y, vector.Z);
        public static Vector3 ToHost(this Vector3d vector) => new(vector.X, vector.Y, vector.Z);
        public static Matrix3d ToAcad(this Matrix4 matrix) => new(matrix.ToArray());
        public static Matrix4 ToHost(this Matrix3d matrix) => new(matrix.ToArray());
        public static Extents3 ToHost(this Extents3d extents) => new(extents.MinPoint.ToHost(), extents.MaxPoint.ToHost());
        public static Plane ToAcad(this Plane3 plane) => new(plane.Origin.ToAcad(), plane.Normal.ToAcad());

        public static CadEntityId ToHost(this ObjectId id) => id.IsNull ? CadEntityId.Null : new CadEntityId(id, id.Handle.Value);

        public static ObjectId ToAcad(this CadEntityId id) => id.Native is ObjectId objectId ? objectId : ObjectId.Null;

        public static CadEntityKind KindOf(DBObject entity) => entity switch
        {
            Line => CadEntityKind.Line,
            Circle => CadEntityKind.Circle,
            Arc => CadEntityKind.Arc,
            Polyline or Polyline2d => CadEntityKind.Polyline,
            Polyline3d => CadEntityKind.Polyline3d,
            Spline => CadEntityKind.Spline,
            Ellipse => CadEntityKind.Ellipse,
            DBText => CadEntityKind.Text,
            MText => CadEntityKind.MText,
            Table => CadEntityKind.Table,
            BlockReference => CadEntityKind.BlockReference,
            Solid3d => CadEntityKind.Solid3d,
            Region => CadEntityKind.Region,
            Autodesk.AutoCAD.DatabaseServices.Surface => CadEntityKind.Surface,
            SubDMesh or PolyFaceMesh or PolygonMesh => CadEntityKind.Mesh,
            Dimension => CadEntityKind.Dimension,
            Hatch => CadEntityKind.Hatch,
            Leader or MLeader => CadEntityKind.Leader,
            DBPoint => CadEntityKind.Point,
            Entity => CadEntityKind.Other,
            _ => CadEntityKind.Unknown
        };

        /// <summary>Tên DXF dùng cho bộ lọc chọn đối tượng.</summary>
        public static string DxfName(CadEntityKind kind) => kind switch
        {
            CadEntityKind.Line => "LINE",
            CadEntityKind.Circle => "CIRCLE",
            CadEntityKind.Arc => "ARC",
            CadEntityKind.Polyline => "LWPOLYLINE,POLYLINE",
            CadEntityKind.Polyline3d => "POLYLINE",
            CadEntityKind.Spline => "SPLINE",
            CadEntityKind.Ellipse => "ELLIPSE",
            CadEntityKind.Text => "TEXT",
            CadEntityKind.MText => "MTEXT",
            CadEntityKind.BlockReference => "INSERT",
            CadEntityKind.Solid3d => "3DSOLID",
            CadEntityKind.Region => "REGION",
            CadEntityKind.Mesh => "MESH,POLYLINE",
            CadEntityKind.Dimension => "DIMENSION",
            CadEntityKind.Table => "ACAD_TABLE",
            CadEntityKind.Hatch => "HATCH",
            CadEntityKind.Point => "POINT",
            _ => "*"
        };

        public static Type? AcadClassOf(CadEntityKind kind) => kind switch
        {
            CadEntityKind.Line => typeof(Line),
            CadEntityKind.Circle => typeof(Circle),
            CadEntityKind.Arc => typeof(Arc),
            CadEntityKind.Polyline => typeof(Polyline),
            CadEntityKind.Polyline3d => typeof(Polyline3d),
            CadEntityKind.Spline => typeof(Spline),
            CadEntityKind.Text => typeof(DBText),
            CadEntityKind.MText => typeof(MText),
            CadEntityKind.BlockReference => typeof(BlockReference),
            CadEntityKind.Solid3d => typeof(Solid3d),
            CadEntityKind.Region => typeof(Region),
            _ => null
        };

        /// <summary>Áp style lên entity (chỉ các thuộc tính khác null).</summary>
        public static void ApplyStyle(Entity entity, EntityStyle? style)
        {
            if (style == null) return;
            if (!string.IsNullOrEmpty(style.Layer)) entity.Layer = style.Layer;
            if (style.ColorIndex.HasValue)
                entity.Color = style.ColorIndex.Value == 256 ? Color.FromColorIndex(ColorMethod.ByLayer, 256)
                             : style.ColorIndex.Value == 0 ? Color.FromColorIndex(ColorMethod.ByBlock, 0)
                             : Color.FromColorIndex(ColorMethod.ByAci, (short)style.ColorIndex.Value);
            if (!string.IsNullOrEmpty(style.Linetype)) entity.Linetype = style.Linetype;
            if (style.LineWeight.HasValue) entity.LineWeight = style.LineWeight.Value < 0 ? LineWeight.ByLayer : (LineWeight)style.LineWeight.Value;
            if (style.TransparencyPercent.HasValue)
                entity.Transparency = new Transparency((byte)Math.Round(255 * (100 - Math.Clamp(style.TransparencyPercent.Value, 0, 90)) / 100.0));
        }

        public static DwgVersion DxfVersion(string version) => version.ToUpperInvariant() switch
        {
            "R12" => DwgVersion.AC1009,
            "R2004" => DwgVersion.AC1800,
            "R2007" => DwgVersion.AC1021,
            "R2010" => DwgVersion.AC1024,
            "R2013" => DwgVersion.AC1027,
            "R2018" => DwgVersion.AC1032,
            _ => DwgVersion.AC1015
        };
    }
}
