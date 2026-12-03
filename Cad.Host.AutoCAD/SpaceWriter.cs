using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace Cad.Host.AutoCAD
{
    /// <summary>Tạo entity vào một BlockTableRecord (Model Space, Layout hoặc định nghĩa block).</summary>
    internal class SpaceWriter : IBlockBuilder
    {
        protected readonly Database Database;
        protected readonly Transaction Transaction;
        private readonly Func<ObjectId> _spaceIdProvider;

        public SpaceWriter(Database database, Transaction transaction, Func<ObjectId> spaceIdProvider, string name)
        {
            Database = database;
            Transaction = transaction;
            _spaceIdProvider = spaceIdProvider;
            Name = name;
        }

        public string Name { get; }

        protected CadEntityId Append(Entity entity, EntityStyle? style)
        {
            Conversions.ApplyStyle(entity, style);
            var space = (BlockTableRecord)Transaction.GetObject(_spaceIdProvider(), OpenMode.ForWrite);
            var id = space.AppendEntity(entity);
            Transaction.AddNewlyCreatedDBObject(entity, true);
            return id.ToHost();
        }

        public CadEntityId AddLine(Point3 start, Point3 end, EntityStyle? style = null) =>
            Append(new Line(start.ToAcad(), end.ToAcad()), style);

        public CadEntityId AddCircle(Point3 center, double radius, Vector3? normal = null, EntityStyle? style = null) =>
            Append(new Circle(center.ToAcad(), (normal ?? Vector3.ZAxis).ToAcad(), radius), style);

        public CadEntityId AddArc(Point3 center, double radius, double startAngle, double endAngle, Vector3? normal = null, EntityStyle? style = null) =>
            Append(new Arc(center.ToAcad(), (normal ?? Vector3.ZAxis).ToAcad(), radius, startAngle, endAngle), style);

        public CadEntityId AddPolyline(IReadOnlyList<PolylineVertex> vertices, bool closed, double elevation = 0, Vector3? normal = null, EntityStyle? style = null)
        {
            var polyline = new Polyline();
            for (int index = 0; index < vertices.Count; index++)
                polyline.AddVertexAt(index, new Point2d(vertices[index].X, vertices[index].Y), vertices[index].Bulge, 0, 0);
            polyline.Closed = closed;
            if (normal.HasValue) polyline.Normal = normal.Value.Normalized().ToAcad();
            polyline.Elevation = elevation;
            return Append(polyline, style);
        }

        public CadEntityId AddPolyline3d(IReadOnlyList<Point3> points, bool closed, EntityStyle? style = null) =>
            Append(new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection(points.Select(point => point.ToAcad()).ToArray()), closed), style);

        public CadEntityId AddText(Point3 position, string text, double height, double rotation = 0, TextJustify justify = TextJustify.Left, EntityStyle? style = null)
        {
            var dbText = new DBText { Position = position.ToAcad(), TextString = text, Height = height, Rotation = rotation };
            if (justify != TextJustify.Left)
            {
                (dbText.HorizontalMode, dbText.VerticalMode) = justify switch
                {
                    TextJustify.Center => (TextHorizontalMode.TextCenter, TextVerticalMode.TextBase),
                    TextJustify.Right => (TextHorizontalMode.TextRight, TextVerticalMode.TextBase),
                    TextJustify.MiddleCenter => (TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid),
                    TextJustify.MiddleLeft => (TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid),
                    TextJustify.TopLeft => (TextHorizontalMode.TextLeft, TextVerticalMode.TextTop),
                    _ => (TextHorizontalMode.TextLeft, TextVerticalMode.TextBase)
                };
                dbText.AlignmentPoint = position.ToAcad();
            }
            var id = Append(dbText, style);
            if (justify != TextJustify.Left) dbText.AdjustAlignment(Database);
            return id;
        }

        public CadEntityId AddMText(Point3 location, string contents, double height, double width = 0, Vector3? normal = null, EntityStyle? style = null)
        {
            var multilineText = new MText { Location = location.ToAcad(), Contents = contents, TextHeight = height };
            if (width > 0) multilineText.Width = width;
            if (normal.HasValue) multilineText.Normal = normal.Value.Normalized().ToAcad();
            return Append(multilineText, style);
        }

        public CadEntityId AddSolid(ICadSolid solid, EntityStyle? style = null)
        {
            if (solid is not AutoCadSolid autoCadSolid) throw new ArgumentException("Khối không phải của nền AutoCAD.", nameof(solid));
            if (autoCadSolid.IsInDrawing) return autoCadSolid.Id;
            var id = Append(autoCadSolid.Native, style);
            autoCadSolid.MarkInDrawing();
            return id;
        }

        public CadEntityId AddBlockReference(string blockName, Matrix4 transform, EntityStyle? style = null)
        {
            var blockTable = (BlockTable)Transaction.GetObject(Database.BlockTableId, OpenMode.ForRead);
            if (!blockTable.Has(blockName)) throw new CadOperationException($"Chưa có định nghĩa block '{blockName}'.");
            var reference = new BlockReference(Point3d.Origin, blockTable[blockName]);
            reference.TransformBy(transform.ToAcad());
            return Append(reference, style);
        }

        private CadEntityId AppendDimension(Dimension dimension, DimensionAppearance? appearance, EntityStyle? style)
        {
            if (appearance != null)
            {
                if (appearance.TextHeight.HasValue) dimension.Dimtxt = appearance.TextHeight.Value;
                if (appearance.ArrowSize.HasValue) dimension.Dimasz = appearance.ArrowSize.Value;
                if (appearance.Decimals.HasValue) dimension.Dimdec = appearance.Decimals.Value;
                if (appearance.SuppressTrailingZeros) dimension.Dimzin = 8;
                if (appearance.ExtensionOffset.HasValue) dimension.Dimexo = appearance.ExtensionOffset.Value;
                if (appearance.ExtensionExtend.HasValue) dimension.Dimexe = appearance.ExtensionExtend.Value;
            }
            return Append(dimension, style);
        }

        public CadEntityId AddRotatedDimension(double angle, Point3 firstPoint, Point3 secondPoint, Point3 dimensionLinePoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) =>
            AppendDimension(new RotatedDimension(angle, firstPoint.ToAcad(), secondPoint.ToAcad(), dimensionLinePoint.ToAcad(), text, Database.Dimstyle), appearance, style);

        public CadEntityId AddAlignedDimension(Point3 firstPoint, Point3 secondPoint, Point3 dimensionLinePoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) =>
            AppendDimension(new AlignedDimension(firstPoint.ToAcad(), secondPoint.ToAcad(), dimensionLinePoint.ToAcad(), text, Database.Dimstyle), appearance, style);

        public CadEntityId AddOrdinateDimension(bool alongX, Point3 origin, Point3 featurePoint, Point3 leaderEndPoint, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) =>
            AppendDimension(new OrdinateDimension(alongX, featurePoint.ToAcad(), leaderEndPoint.ToAcad(), text, Database.Dimstyle) { Origin = origin.ToAcad() }, appearance, style);

        public CadEntityId AddDiametricDimension(Point3 chordPoint, Point3 farChordPoint, double leaderLength, string text = "", DimensionAppearance? appearance = null, EntityStyle? style = null) =>
            AppendDimension(new DiametricDimension(chordPoint.ToAcad(), farChordPoint.ToAcad(), leaderLength, text, Database.Dimstyle), appearance, style);

        public CadEntityId AddTable(TableDefinition definition, EntityStyle? style = null)
        {
            int columnCount = Math.Max(1, definition.Headers.Count);
            var table = new Table();
            table.SetDatabaseDefaults(Database);
            table.TableStyle = Database.Tablestyle;
            table.Position = definition.Position.ToAcad();
            table.SetSize(definition.Rows.Count + 2, columnCount);
            table.SetRowHeight(definition.RowHeight);
            table.SetColumnWidth(definition.ColumnWidth);

            table.Cells[0, 0].TextString = definition.Title;
            table.Cells[0, 0].TextHeight = definition.TextHeight * 1.4;
            table.Cells[0, 0].Alignment = CellAlignment.MiddleCenter;
            for (int column = 0; column < definition.Headers.Count; column++)
            {
                var cell = table.Cells[1, column];
                cell.TextString = definition.Headers[column];
                cell.TextHeight = definition.TextHeight * 1.1;
                cell.Alignment = CellAlignment.MiddleCenter;
            }
            for (int row = 0; row < definition.Rows.Count; row++)
            {
                var rowData = definition.Rows[row];
                for (int column = 0; column < columnCount && column < rowData.Length; column++)
                {
                    var cell = table.Cells[row + 2, column];
                    cell.TextString = rowData[column];
                    cell.TextHeight = definition.TextHeight;
                    cell.Alignment = column <= 1 ? CellAlignment.MiddleLeft : CellAlignment.MiddleRight;
                }
            }
            table.GenerateLayout();
            return Append(table, style);
        }
    }
}
