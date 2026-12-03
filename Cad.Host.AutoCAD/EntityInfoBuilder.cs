using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;

namespace Cad.Host.AutoCAD
{
    /// <summary>Chuyển một Entity AutoCAD thành EntityInfo trung lập.</summary>
    internal static class EntityInfoBuilder
    {
        public static EntityInfo Build(Entity entity, CadEntityId id, Transaction? transaction = null)
        {
            Extents3? bounds = null;
            try { bounds = entity.GeometricExtents.ToHost(); } catch { /* entity rỗng không có extents */ }

            var kind = Conversions.KindOf(entity);
            bool isCurve = entity is Curve;
            bool isClosed = false;
            Point3 startPoint = default, endPoint = default;
            double length = 0;
            if (entity is Curve curve)
            {
                try
                {
                    isClosed = curve.Closed;
                    startPoint = curve.StartPoint.ToHost();
                    endPoint = curve.EndPoint.ToHost();
                    length = curve.GetDistanceAtParameter(curve.EndParam) - curve.GetDistanceAtParameter(curve.StartParam);
                }
                catch { /* đường cong suy biến */ }
            }

            Point3 center = default;
            double radius = 0, startAngle = 0, endAngle = 0;
            Vector3 normal = Vector3.ZAxis;
            var vertices = new List<PolylineVertex>();
            var points = new List<Point3>();
            double elevation = 0;
            string text = string.Empty;
            double textHeight = 0;
            Point3 position = default;
            string blockName = string.Empty;
            Matrix4 blockTransform = Matrix4.Identity;
            string tableTitle = string.Empty;

            switch (entity)
            {
                case Circle circle:
                    center = circle.Center.ToHost(); radius = circle.Radius; normal = circle.Normal.ToHost();
                    break;
                case Arc arc:
                    center = arc.Center.ToHost(); radius = arc.Radius; normal = arc.Normal.ToHost();
                    startAngle = arc.StartAngle; endAngle = arc.EndAngle;
                    break;
                case Polyline polyline:
                    for (int index = 0; index < polyline.NumberOfVertices; index++)
                    {
                        var point = polyline.GetPoint2dAt(index);
                        vertices.Add(new PolylineVertex(point.X, point.Y, polyline.GetBulgeAt(index)));
                        points.Add(polyline.GetPoint3dAt(index).ToHost());
                    }
                    elevation = polyline.Elevation; normal = polyline.Normal.ToHost();
                    break;
                case Polyline3d polyline3d when transaction != null:
                    foreach (ObjectId vertexId in polyline3d)
                        if (transaction.GetObject(vertexId, OpenMode.ForRead) is PolylineVertex3d vertex)
                            points.Add(vertex.Position.ToHost());
                    break;
                case Line line:
                    points.Add(line.StartPoint.ToHost()); points.Add(line.EndPoint.ToHost());
                    normal = line.Normal.ToHost();
                    break;
                case DBText dbText:
                    text = dbText.TextString; textHeight = dbText.Height; position = dbText.Position.ToHost();
                    normal = dbText.Normal.ToHost();
                    break;
                case MText multilineText:
                    text = multilineText.Text; textHeight = multilineText.TextHeight; position = multilineText.Location.ToHost();
                    normal = multilineText.Normal.ToHost();
                    break;
                case Table table:
                    try { tableTitle = table.Cells[0, 0].TextString ?? string.Empty; } catch { }
                    position = table.Position.ToHost();
                    break;
                case BlockReference reference:
                    blockName = BlockNameOf(reference, transaction);
                    blockTransform = reference.BlockTransform.ToHost();
                    position = reference.Position.ToHost();
                    normal = reference.Normal.ToHost();
                    break;
                case DBPoint dbPoint:
                    position = dbPoint.Position.ToHost();
                    points.Add(position);
                    break;
                case Spline spline:
                    for (int index = 0; index < spline.NumFitPoints; index++) points.Add(spline.GetFitPointAt(index).ToHost());
                    if (points.Count == 0)
                        for (int index = 0; index < spline.NumControlPoints; index++) points.Add(spline.GetControlPointAt(index).ToHost());
                    break;
                case Ellipse ellipse:
                    center = ellipse.Center.ToHost(); normal = ellipse.Normal.ToHost();
                    radius = ellipse.MajorRadius; startAngle = ellipse.StartAngle; endAngle = ellipse.EndAngle;
                    break;
            }

            return new EntityInfo
            {
                Id = id,
                Kind = kind,
                NativeTypeName = entity.GetRXClass().DxfName ?? entity.GetType().Name,
                Layer = entity.Layer,
                ColorIndex = entity.Color.IsByLayer ? 256 : entity.Color.IsByBlock ? 0 : entity.ColorIndex,
                Linetype = entity.Linetype,
                Bounds = bounds,
                IsErased = entity.IsErased,
                IsCurve = isCurve,
                IsClosed = isClosed,
                StartPoint = startPoint,
                EndPoint = endPoint,
                Length = length,
                Center = center,
                Radius = radius,
                Normal = normal,
                StartAngle = startAngle,
                EndAngle = endAngle,
                Vertices = vertices,
                Elevation = elevation,
                Points = points,
                Text = text,
                TextHeight = textHeight,
                Position = position,
                BlockName = blockName,
                BlockTransform = blockTransform,
                TableTitle = tableTitle
            };
        }

        private static string BlockNameOf(BlockReference reference, Transaction? transaction)
        {
            try
            {
                var blockId = reference.IsDynamicBlock ? reference.DynamicBlockTableRecord : reference.BlockTableRecord;
                if (transaction != null && transaction.GetObject(blockId, OpenMode.ForRead) is BlockTableRecord record) return record.Name;
                return reference.Name;
            }
            catch { return reference.Name; }
        }

        /// <summary>Thông tin cho entity tạm (chưa nằm trong bản vẽ), ví dụ cạnh của mặt cắt.</summary>
        public static IReadOnlyList<EntityInfo> BuildTransient(IEnumerable<Entity> entities) =>
            entities.Select(entity => Build(entity, CadEntityId.Null)).ToList();
    }
}
