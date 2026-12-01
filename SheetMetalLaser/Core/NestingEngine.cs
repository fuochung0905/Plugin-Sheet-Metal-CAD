using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.SheetMetal;
using Cad.Geometry.SheetMetal;

namespace SheetMetalLaser.Core
{
    public class PlacedPart
    {
        public PartProfile Profile { get; set; } = null!;
        public double X { get; set; }
        public double Y { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public bool Rotated { get; set; }
        public int SheetIndex { get; set; }
    }

    public class NestingResult
    {
        public int TotalSheetsUsed { get; set; }
        public int TotalPartsPlaced { get; set; }
        public double SheetAreaTotal { get; set; }
        public double PartsAreaTotal { get; set; }
        public double UtilizationRate { get; set; }
        public List<PlacedPart> PlacedParts { get; set; } = new();
        public NestingMetrics Metrics { get; set; } = new();
    }

    public static class NestingEngine
    {
        public static NestingResult NestParts(
            Database db,
            Transaction tr,
            List<PartProfile> parts,
            SheetConfig config,
            Point3d startOrigin)
        {
            var dtoList = parts.Select((p, idx) => p.ToBoundsDto(idx)).ToList();
            var metrics = NestingCalculator.CalculateLayout(dtoList, config);

            var result = new NestingResult
            {
                TotalSheetsUsed = metrics.TotalSheetsUsed,
                TotalPartsPlaced = metrics.TotalPartsPlaced,
                SheetAreaTotal = metrics.SheetAreaTotal,
                PartsAreaTotal = metrics.PartsAreaTotal,
                UtilizationRate = metrics.UtilizationRate,
                Metrics = metrics
            };

            foreach (var placedDto in metrics.PlacedParts)
            {
                result.PlacedParts.Add(new PlacedPart
                {
                    Profile = parts[placedDto.SourceIndex],
                    X = placedDto.X,
                    Y = placedDto.Y,
                    Width = placedDto.Width,
                    Height = placedDto.Height,
                    Rotated = placedDto.Rotated,
                    SheetIndex = placedDto.SheetIndex
                });
            }

            RenderNestingLayout(db, tr, result, config, startOrigin);
            return result;
        }

        private static void RenderNestingLayout(
            Database db,
            Transaction tr,
            NestingResult result,
            SheetConfig config,
            Point3d startOrigin)
        {
            LayerHelper.EnsureLayer(db, tr, "LASER_SHEET_BORDER", 4);
            LayerHelper.EnsureLayer(db, tr, "LASER_NESTED_PARTS", 2);
            LayerHelper.EnsureLayer(db, tr, "LASER_TEXT", 7);

            const double sheetSpacing = 300.0;

            for (int s = 0; s < result.TotalSheetsUsed; s++)
            {
                double sheetX0 = startOrigin.X;
                double sheetY0 = startOrigin.Y + s * (config.SheetHeight + sheetSpacing);

                var sheetBorder = new Polyline();
                sheetBorder.AddVertexAt(0, new Point2d(sheetX0, sheetY0), 0, 0, 0);
                sheetBorder.AddVertexAt(1, new Point2d(sheetX0 + config.SheetWidth, sheetY0), 0, 0, 0);
                sheetBorder.AddVertexAt(2, new Point2d(sheetX0 + config.SheetWidth, sheetY0 + config.SheetHeight), 0, 0, 0);
                sheetBorder.AddVertexAt(3, new Point2d(sheetX0, sheetY0 + config.SheetHeight), 0, 0, 0);
                sheetBorder.Closed = true;
                sheetBorder.Layer = "LASER_SHEET_BORDER";
                var sheetId = db.AppendToModelSpace(tr, sheetBorder);

                XRecordMetadataHelper.AttachMetadata(
                    db, tr, sheetId,
                    CadModuleKind.SheetMetal,
                    "NestingSheet",
                    $"Tấm tôn #{s + 1} ({config.SheetWidth:F0}x{config.SheetHeight:F0})",
                    "LASER_SHEET_BORDER",
                    config);

                var headerText = new MText
                {
                    Contents = $"SHEET #{s + 1} | Size: {config.SheetWidth:F0}x{config.SheetHeight:F0}mm | Parts: {result.PlacedParts.Count(p => p.SheetIndex == s)}",
                    Location = new Point3d(sheetX0, sheetY0 + config.SheetHeight + 25, 0),
                    TextHeight = 15.0,
                    Layer = "LASER_TEXT"
                };
                db.AppendToModelSpace(tr, headerText);

                foreach (var placed in result.PlacedParts.Where(p => p.SheetIndex == s))
                {
                    double targetX = sheetX0 + config.Margin + placed.X;
                    double targetY = sheetY0 + config.Margin + placed.Y;
                    var originalExtents = placed.Profile.BoundingBox;

                    var transform = Matrix3d.Displacement(new Vector3d(
                        targetX - originalExtents.MinPoint.X,
                        targetY - originalExtents.MinPoint.Y,
                        0));

                    var clonedOuter = (Polyline)placed.Profile.OuterLoop.Clone();
                    clonedOuter.Layer = "LASER_NESTED_PARTS";
                    clonedOuter.TransformBy(transform);

                    if (placed.Rotated)
                    {
                        var rot = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.ZAxis, new Point3d(targetX, targetY, 0));
                        clonedOuter.TransformBy(rot);
                    }

                    var placedId = db.AppendToModelSpace(tr, clonedOuter);
                    XRecordMetadataHelper.AttachMetadata(
                        db, tr, placedId,
                        CadModuleKind.SheetMetal,
                        "NestedPart",
                        $"{placed.Profile.Name} (Sheet #{s + 1})",
                        "LASER_NESTED_PARTS",
                        placed.Profile.ToBoundsDto(0));

                    foreach (var hole in placed.Profile.InnerHoles)
                    {
                        var clonedHole = (Polyline)hole.Clone();
                        clonedHole.Layer = "LASER_NESTED_PARTS";
                        clonedHole.TransformBy(transform);
                        if (placed.Rotated)
                        {
                            var rot = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.ZAxis, new Point3d(targetX, targetY, 0));
                            clonedHole.TransformBy(rot);
                        }
                        db.AppendToModelSpace(tr, clonedHole);
                    }

                    var partLabel = new DBText
                    {
                        TextString = placed.Profile.Name,
                        Position = new Point3d(targetX + placed.Width * 0.5, targetY + placed.Height * 0.5, 0),
                        Height = 5.0,
                        HorizontalMode = TextHorizontalMode.TextCenter,
                        VerticalMode = TextVerticalMode.TextVerticalMid,
                        AlignmentPoint = new Point3d(targetX + placed.Width * 0.5, targetY + placed.Height * 0.5, 0),
                        Layer = "LASER_TEXT"
                    };
                    db.AppendToModelSpace(tr, partLabel);
                }
            }
        }
    }
}
