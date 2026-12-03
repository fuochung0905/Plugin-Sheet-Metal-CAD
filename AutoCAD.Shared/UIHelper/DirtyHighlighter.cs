using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.GraphicsInterface;
using AutoCAD.Shared.Persistence;

namespace AutoCAD.Shared.UI
{
    /// <summary>
    /// Viền đỏ tạm thời (transient — không lưu vào DWG, không vào UNDO) quanh các chi tiết IsDirty
    /// để kỹ sư thấy ngay chi tiết nào cần cập nhật theo cấu kiện cha.
    /// </summary>
    public static class DirtyHighlighter
    {
        private const int MaximumHighlightedParts = 500;
        private static readonly List<Entity> Markers = new();

        public static bool Enabled { get; set; } = true;
        public static bool HasMarkers => Markers.Count > 0;

        public static int Refresh(Document? document)
        {
            Clear();
            if (!Enabled || document == null || document.IsDisposed) return 0;

            var boxes = new List<(Point3d Minimum, Point3d Maximum)>();
            try
            {
                using var transaction = document.Database.TransactionManager.StartOpenCloseTransaction();
                foreach (var part in PartTreeService.GetDirtyParts(document.Database, transaction).Take(MaximumHighlightedParts))
                {
                    if (transaction.GetObject(part.ObjectId, OpenMode.ForRead) is not Entity entity) continue;
                    try
                    {
                        var extents = entity.GeometricExtents;
                        double padding = Math.Max(2.0, (extents.MaxPoint - extents.MinPoint).Length * 0.03);
                        var paddingVector = new Vector3d(padding, padding, padding);
                        boxes.Add((extents.MinPoint - paddingVector, extents.MaxPoint + paddingVector));
                    }
                    catch (System.Exception swallowedException)
                    {
                        AutoCAD.Shared.Utils.ErrorLog.Write("DirtyHighlighter", swallowedException);
                    }
                }
                transaction.Commit();
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("DirtyHighlighter", swallowedException);
                return 0;
            }

            var transientManager = TransientManager.CurrentTransientManager;
            foreach (var (minimum, maximum) in boxes)
            {
                foreach (var edge in BoxEdges(minimum, maximum))
                {
                    edge.ColorIndex = 1;
                    transientManager.AddTransient(edge, TransientDrawingMode.DirectTopmost, 128, new IntegerCollection());
                    Markers.Add(edge);
                }
            }
            return boxes.Count;
        }

        public static void Clear()
        {
            if (Markers.Count == 0) return;
            var transientManager = TransientManager.CurrentTransientManager;
            foreach (var marker in Markers)
            {
                try { transientManager.EraseTransient(marker, new IntegerCollection()); }
                catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("DirtyHighlighter", swallowedException); }
                marker.Dispose();
            }
            Markers.Clear();
        }

        private static IEnumerable<Line> BoxEdges(Point3d minimum, Point3d maximum)
        {
            var corners = new[]
            {
                new Point3d(minimum.X, minimum.Y, minimum.Z), new Point3d(maximum.X, minimum.Y, minimum.Z),
                new Point3d(maximum.X, maximum.Y, minimum.Z), new Point3d(minimum.X, maximum.Y, minimum.Z),
                new Point3d(minimum.X, minimum.Y, maximum.Z), new Point3d(maximum.X, minimum.Y, maximum.Z),
                new Point3d(maximum.X, maximum.Y, maximum.Z), new Point3d(minimum.X, maximum.Y, maximum.Z)
            };
            int[,] edgeIndices = { { 0, 1 }, { 1, 2 }, { 2, 3 }, { 3, 0 }, { 4, 5 }, { 5, 6 }, { 6, 7 }, { 7, 4 }, { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 } };
            for (int index = 0; index < edgeIndices.GetLength(0); index++)
            {
                var start = corners[edgeIndices[index, 0]];
                var end = corners[edgeIndices[index, 1]];
                if (start.DistanceTo(end) > 1e-9) yield return new Line(start, end);
            }
        }
    }
}
