using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using Cad.Contracts.Common;
using SheetMetalLaser.Core;

namespace SheetMetalLaser
{
    /// <summary>
    /// LASER_DXF_EXPORT — xuất mỗi phôi một file DXF sạch cho máy laser/CAM:
    /// layer CUT_OUTER (biên ngoài), CUT_INNER (lỗ/nét cắt trong), BEND (đường chấn — không cắt), ENGRAVE (khắc).
    /// Tên file: Mã_VậtLiệu_tChiềuDày_SLSốLượng.dxf; gốc toạ độ dời về góc dưới-trái phôi.
    /// </summary>
    public class DxfExportCommands
    {
        private const string OuterLayer = "CUT_OUTER";
        private const string InnerLayer = "CUT_INNER";
        private const string BendLayer = "BEND";
        private const string EngraveLayer = "ENGRAVE";

        private sealed class ExportContour
        {
            public ObjectId Id;
            public Curve Curve = null!;
            public Extents3d Bounds;
            public bool IsClosed;
            public int Depth;
            public ExportContour? Container;
        }

        [CommandMethod("LASER_DXF_EXPORT", CommandFlags.UsePickSet)]
        public void LaserDxfExport()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var database = document.Database;

            ObjectId[]? selectedIds = null;
            var implied = editor.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value != null && implied.Value.Count > 0) selectedIds = implied.Value.GetObjectIds();
            if (selectedIds == null)
            {
                var selection = editor.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các phôi phẳng cần xuất DXF (biên, lỗ, đường chấn, chữ khắc): " });
                if (selection.Status != PromptStatus.OK) return;
                selectedIds = selection.Value.GetObjectIds();
            }

            var projectSettings = ProjectSettingsService.Read(database);
            string defaultFolder = DefaultExportFolder(database);
            var folderAnswer = editor.GetString(new PromptStringOptions($"\nThư mục xuất <{defaultFolder}>: ") { AllowSpaces = true });
            if (folderAnswer.Status == PromptStatus.Cancel) return;
            string exportFolder = string.IsNullOrWhiteSpace(folderAnswer.StringResult) ? defaultFolder : folderAnswer.StringResult.Trim().Trim('"');
            string defaultPrefix = string.IsNullOrWhiteSpace(projectSettings.ProjectName) ? "P" : SanitizeFileName(projectSettings.ProjectName) + "-P";
            var prefixAnswer = editor.GetString(new PromptStringOptions($"\nTiền tố mã chi tiết <{defaultPrefix}>: ") { AllowSpaces = false });
            if (prefixAnswer.Status == PromptStatus.Cancel) return;
            string partPrefix = string.IsNullOrWhiteSpace(prefixAnswer.StringResult) ? defaultPrefix : SanitizeFileName(prefixAnswer.StringResult.Trim());

            try { Directory.CreateDirectory(exportFolder); }
            catch (System.Exception exception)
            {
                editor.WriteMessage($"\n[LASER_DXF_EXPORT] Không tạo được thư mục: {exception.Message}");
                return;
            }

            var exportedFiles = new List<string>();
            var summaryLines = new List<string> { "File;Mã;Vật liệu;Chiều dày (mm);Số lượng;Kích thước phôi (mm);Số lỗ;Số nhát chấn" };
            int openContourCount = 0;

            using (var transaction = database.TransactionManager.StartOpenCloseTransaction())
            {
                var contours = new List<ExportContour>();
                var bendIds = new List<(ObjectId Id, Point3d Midpoint)>();
                var engraveIds = new List<(ObjectId Id, Point3d Position)>();

                foreach (var entityId in selectedIds)
                {
                    if (transaction.GetObject(entityId, OpenMode.ForRead) is not Entity entity) continue;
                    string layerName = entity.Layer;
                    if (IsEngraveLayer(layerName))
                    {
                        engraveIds.Add((entityId, ReferencePoint(entity)));
                        continue;
                    }
                    if (entity is DBText || entity is MText || entity is Dimension || entity is Leader || entity is MLeader || entity is Hatch) continue;
                    if (ContourOptimizer.IsBendLayer(layerName))
                    {
                        if (entity is Curve bendCurve)
                            bendIds.Add((entityId, bendCurve.GetPointAtDist(bendCurve.GetDistanceAtParameter(bendCurve.EndParam) / 2)));
                        continue;
                    }
                    if (layerName.IndexOf("TEXT", StringComparison.OrdinalIgnoreCase) >= 0 || layerName.IndexOf("DIM", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (entity is not Curve curve) continue;
                    Extents3d bounds;
                    try { bounds = curve.GeometricExtents; } catch (Autodesk.AutoCAD.Runtime.Exception) { continue; }
                    bool isClosed = curve.Closed || curve.StartPoint.DistanceTo(curve.EndPoint) < 0.01;
                    contours.Add(new ExportContour { Id = entityId, Curve = curve, Bounds = bounds, IsClosed = isClosed });
                }

                // Độ sâu lồng nhau: số biên kín chứa nó. Chẵn = biên ngoài phôi, lẻ = lỗ.
                var closedContours = contours.Where(contour => contour.IsClosed).OrderByDescending(contour => BoundsArea(contour.Bounds)).ToList();
                foreach (var contour in contours)
                {
                    var containers = closedContours.Where(candidate => !ReferenceEquals(candidate, contour) && Contains(candidate, contour)).ToList();
                    contour.Depth = containers.Count;
                    contour.Container = containers.OrderBy(candidate => BoundsArea(candidate.Bounds)).FirstOrDefault();
                }

                var outerContours = closedContours.Where(contour => contour.Depth % 2 == 0)
                    .OrderBy(contour => contour.Bounds.MinPoint.Y).ThenBy(contour => contour.Bounds.MinPoint.X).ToList();
                if (outerContours.Count == 0)
                {
                    editor.WriteMessage("\n[LASER_DXF_EXPORT] Không tìm thấy biên kín nào. Dùng LASER_CLEAN hoặc PEDIT → Join để nối biên.");
                    return;
                }

                int partNumber = 0;
                foreach (var outer in outerContours)
                {
                    partNumber++;
                    var innerContours = contours.Where(contour => !ReferenceEquals(contour, outer) && ReferenceEquals(OuterOf(contour), outer)).ToList();
                    openContourCount += innerContours.Count(contour => !contour.IsClosed);
                    var bendsInside = bendIds.Where(bend => IsInsideBounds(bend.Midpoint, outer.Bounds)).Select(bend => bend.Id).ToList();
                    var engravesInside = engraveIds.Where(engrave => IsInsideBounds(engrave.Position, outer.Bounds)).Select(engrave => engrave.Id).ToList();

                    MechanicalMetadataService.TryReadPartMeta(transaction, outer.Id, out var outerMeta);
                    string material = !string.IsNullOrWhiteSpace(outerMeta?.Material) && outerMeta!.Material != "Tiêu chuẩn" ? outerMeta.Material : projectSettings.SheetMaterial;
                    double thickness = outerMeta?.Category == "SheetPart" && outerMeta.DiameterMm > 0 ? outerMeta.DiameterMm : projectSettings.SheetThicknessMillimeters;
                    int quantity = Math.Max(1, outerMeta?.Qty ?? 1);
                    string partCode = !string.IsNullOrWhiteSpace(outerMeta?.PartNumber) ? SanitizeFileName(outerMeta!.PartNumber) : $"{partPrefix}{partNumber:00}";   // ưu tiên mã chi tiết (PART_NUMBER)
                    string fileName = $"{partCode}_{SanitizeFileName(material)}_t{thickness.ToString("0.##", CultureInfo.InvariantCulture)}_SL{quantity}.dxf";
                    string filePath = Path.Combine(exportFolder, fileName);

                    var layerOfSource = new Dictionary<ObjectId, string> { [outer.Id] = OuterLayer };
                    foreach (var inner in innerContours) layerOfSource[inner.Id] = InnerLayer;
                    foreach (var bendId in bendsInside) layerOfSource[bendId] = BendLayer;
                    foreach (var engraveId in engravesInside) layerOfSource[engraveId] = EngraveLayer;

                    try
                    {
                        WritePartDxf(database, layerOfSource, outer.Bounds.MinPoint, filePath);
                        exportedFiles.Add(filePath);
                        double width = outer.Bounds.MaxPoint.X - outer.Bounds.MinPoint.X, height = outer.Bounds.MaxPoint.Y - outer.Bounds.MinPoint.Y;
                        summaryLines.Add($"{fileName};{partCode};{material};{thickness.ToString("0.##", CultureInfo.InvariantCulture)};{quantity};" +
                                         $"{width.ToString("0.#", CultureInfo.InvariantCulture)} x {height.ToString("0.#", CultureInfo.InvariantCulture)};{innerContours.Count};{bendsInside.Count}");
                    }
                    catch (System.Exception exception)
                    {
                        editor.WriteMessage($"\n  ! {fileName}: {exception.Message}");
                        WarningCenter.Add("LASER_DXF_EXPORT", $"{fileName}: {exception.Message}", outer.Id);
                    }
                }
                transaction.Commit();
            }

            if (exportedFiles.Count > 0)
            {
                string summaryPath = Path.Combine(exportFolder, $"{partPrefix}_DanhSachPhoi.csv");
                try { File.WriteAllLines(summaryPath, summaryLines, new UTF8Encoding(true)); } catch (IOException) { }
            }
            editor.WriteMessage($"\n[LASER_DXF_EXPORT] Đã xuất {exportedFiles.Count} file DXF (R2000) vào {exportFolder}");
            foreach (var path in exportedFiles) editor.WriteMessage($"\n   {Path.GetFileName(path)}");
            if (openContourCount > 0)
            {
                editor.WriteMessage($"\n   ! {openContourCount} nét cắt trong bị hở — kiểm tra trước khi cắt.");
                WarningCenter.Add("LASER_DXF_EXPORT", $"{openContourCount} nét cắt trong bị hở trong các phôi vừa xuất.");
            }
        }

        private static void WritePartDxf(Database sourceDatabase, Dictionary<ObjectId, string> layerOfSource, Point3d partOrigin, string filePath)
        {
            using var targetDatabase = new Database(true, true);
            ObjectId targetModelSpaceId;
            using (var targetTransaction = targetDatabase.TransactionManager.StartTransaction())
            {
                var layerTable = (LayerTable)targetTransaction.GetObject(targetDatabase.LayerTableId, OpenMode.ForWrite);
                foreach (var (layerName, colorIndex) in new[] { (OuterLayer, (short)7), (InnerLayer, (short)1), (BendLayer, (short)3), (EngraveLayer, (short)5) })
                {
                    if (layerTable.Has(layerName)) continue;
                    var layer = new LayerTableRecord { Name = layerName, Color = Color.FromColorIndex(ColorMethod.ByAci, colorIndex) };
                    if (layerName == BendLayer) layer.IsPlottable = false;
                    layerTable.Add(layer);
                    targetTransaction.AddNewlyCreatedDBObject(layer, true);
                }
                targetModelSpaceId = SymbolUtilityServices.GetBlockModelSpaceId(targetDatabase);
                targetTransaction.Commit();
            }

            var mapping = new IdMapping();
            sourceDatabase.WblockCloneObjects(new ObjectIdCollection(layerOfSource.Keys.ToArray()), targetModelSpaceId, mapping, DuplicateRecordCloning.Ignore, false);

            using (var targetTransaction = targetDatabase.TransactionManager.StartTransaction())
            {
                var toOrigin = Matrix3d.Displacement(Point3d.Origin - new Point3d(partOrigin.X, partOrigin.Y, partOrigin.Z));
                foreach (var (sourceId, layerName) in layerOfSource)
                {
                    if (!mapping.Contains(sourceId)) continue;
                    var idPair = mapping[sourceId];
                    if (!idPair.IsCloned) continue;
                    var clonedEntity = (Entity)targetTransaction.GetObject(idPair.Value, OpenMode.ForWrite);
                    clonedEntity.Layer = layerName;
                    clonedEntity.ColorIndex = 256;                      // ByLayer
                    clonedEntity.Linetype = "ByLayer";
                    clonedEntity.TransformBy(toOrigin);
                    // Bỏ metadata (Extension Dictionary) để file DXF gọn cho CAM
                    if (!clonedEntity.ExtensionDictionary.IsNull)
                    {
                        try { clonedEntity.ReleaseExtensionDictionary(); }
                        catch (Autodesk.AutoCAD.Runtime.Exception) { }
                    }
                }
                targetTransaction.Commit();
            }
            targetDatabase.DxfOut(filePath, 16, DwgVersion.AC1015);
        }

        private static ExportContour? OuterOf(ExportContour contour)
        {
            // Lỗ: biên chứa gần nhất có độ sâu chẵn; nét hở: biên ngoài gần nhất có độ sâu chẵn.
            var current = contour.Container;
            while (current != null && current.Depth % 2 != 0) current = current.Container;
            return current;
        }

        private static bool Contains(ExportContour container, ExportContour candidate)
        {
            if (!container.IsClosed) return false;
            var outerBounds = container.Bounds;
            var innerBounds = candidate.Bounds;
            const double Tolerance = 1e-6;
            bool boundsInside = innerBounds.MinPoint.X >= outerBounds.MinPoint.X - Tolerance && innerBounds.MinPoint.Y >= outerBounds.MinPoint.Y - Tolerance &&
                                innerBounds.MaxPoint.X <= outerBounds.MaxPoint.X + Tolerance && innerBounds.MaxPoint.Y <= outerBounds.MaxPoint.Y + Tolerance;
            if (!boundsInside || BoundsArea(innerBounds) >= BoundsArea(outerBounds) - Tolerance) return false;
            if (container.Curve is Polyline containerPolyline && containerPolyline.NumberOfVertices >= 3)
            {
                var probe = candidate.Curve is Circle circle ? circle.Center + new Vector3d(circle.Radius, 0, 0) : candidate.Curve.StartPoint;
                return ContourOptimizer.IsInside(new Point2d(probe.X, probe.Y), containerPolyline);
            }
            return true;
        }

        private static bool IsInsideBounds(Point3d point, Extents3d bounds) =>
            point.X >= bounds.MinPoint.X && point.X <= bounds.MaxPoint.X && point.Y >= bounds.MinPoint.Y && point.Y <= bounds.MaxPoint.Y;

        private static double BoundsArea(Extents3d bounds) =>
            (bounds.MaxPoint.X - bounds.MinPoint.X) * (bounds.MaxPoint.Y - bounds.MinPoint.Y);

        private static bool IsEngraveLayer(string layerName) =>
            layerName.IndexOf("ENGRAVE", StringComparison.OrdinalIgnoreCase) >= 0 ||
            layerName.IndexOf("KHAC", StringComparison.OrdinalIgnoreCase) >= 0 ||
            layerName.IndexOf("KHẮC", StringComparison.OrdinalIgnoreCase) >= 0 ||
            layerName.IndexOf("MARK", StringComparison.OrdinalIgnoreCase) >= 0;

        private static Point3d ReferencePoint(Entity entity) => entity switch
        {
            DBText text => text.Position,
            MText multilineText => multilineText.Location,
            Curve curve => curve.StartPoint,
            _ => Point3d.Origin
        };

        private static string SanitizeFileName(string text)
        {
            var builder = new StringBuilder();
            foreach (char character in text.Trim())
                builder.Append(Path.GetInvalidFileNameChars().Contains(character) || char.IsWhiteSpace(character) ? '-' : character);
            return builder.ToString();
        }

        private static string DefaultExportFolder(Database database)
        {
            try
            {
                string drawingPath = database.Filename;
                if (!string.IsNullOrEmpty(drawingPath) && File.Exists(drawingPath) && !drawingPath.EndsWith(".dwt", StringComparison.OrdinalIgnoreCase))
                    return Path.Combine(Path.GetDirectoryName(drawingPath)!, Path.GetFileNameWithoutExtension(drawingPath) + "_DXF_Laser");
            }
            catch (IOException) { }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MasterCAD_DXF_Laser");
        }
    }
}
