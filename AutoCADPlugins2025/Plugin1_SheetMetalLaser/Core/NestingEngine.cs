using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace SheetMetalLaser.Core
{
    public class SheetConfig
    {
        public double SheetWidth { get; set; } = 2400.0;   // mm (X length)
        public double SheetHeight { get; set; } = 1200.0;  // mm (Y length)
        public double Margin { get; set; } = 10.0;         // mm border
        public double PartSpacing { get; set; } = 5.0;     // mm distance between parts
        public bool AllowRotation { get; set; } = true;
    }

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
            var result = new NestingResult();
            var flattenedParts = new List<PartProfile>();

            // Expand by quantity
            foreach (var p in parts)
            {
                for (int i = 0; i < p.Quantity; i++)
                {
                    flattenedParts.Add(p);
                }
            }

            // Sort by descending height, then area
            flattenedParts = flattenedParts.OrderByDescending(p => Math.Max(p.Width, p.Height))
                                           .ThenByDescending(p => p.Area).ToList();

            double usableW = config.SheetWidth - 2 * config.Margin;
            double usableH = config.SheetHeight - 2 * config.Margin;

            var sheets = new List<List<PlacedPart>>();
            var currentSheet = new List<PlacedPart>();
            sheets.Add(currentSheet);

            double currentX = 0;
            double currentY = 0;
            double rowHeight = 0;
            int sheetIdx = 0;

            foreach (var part in flattenedParts)
            {
                double pw = part.Width;
                double ph = part.Height;
                bool rotated = false;

                // Check rotation preference
                if (config.AllowRotation && pw > ph && (currentX + ph <= usableW) && (currentY + pw <= usableH))
                {
                    // Rotate 90 deg if it fits better in width
                    double temp = pw;
                    pw = ph;
                    ph = temp;
                    rotated = true;
                }

                // Check if part fits in current row
                if (currentX + pw > usableW)
                {
                    // Move to next row
                    currentX = 0;
                    currentY += rowHeight + config.PartSpacing;
                    rowHeight = 0;
                }

                // Check if part fits in current sheet
                if (currentY + ph > usableH)
                {
                    // Start new sheet
                    currentSheet = new List<PlacedPart>();
                    sheets.Add(currentSheet);
                    sheetIdx++;
                    currentX = 0;
                    currentY = 0;
                    rowHeight = 0;
                }

                var placed = new PlacedPart
                {
                    Profile = part,
                    X = currentX,
                    Y = currentY,
                    Width = pw,
                    Height = ph,
                    Rotated = rotated,
                    SheetIndex = sheetIdx
                };

                currentSheet.Add(placed);
                result.PlacedParts.Add(placed);

                currentX += pw + config.PartSpacing;
                if (ph > rowHeight) rowHeight = ph;
            }

            result.TotalSheetsUsed = sheets.Count;
            result.TotalPartsPlaced = result.PlacedParts.Count;
            result.SheetAreaTotal = result.TotalSheetsUsed * (config.SheetWidth * config.SheetHeight) * 1e-6; // m2
            result.PartsAreaTotal = result.PlacedParts.Sum(p => p.Profile.Area) * 1e-6; // m2
            result.UtilizationRate = result.SheetAreaTotal > 0 ? (result.PartsAreaTotal / result.SheetAreaTotal) * 100.0 : 0;

            // Render Sheets and Placed Parts in AutoCAD ModelSpace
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
            LayerHelper.EnsureLayer(db, tr, "LASER_SHEET_BORDER", 4); // Cyan
            LayerHelper.EnsureLayer(db, tr, "LASER_NESTED_PARTS", 2); // Yellow
            LayerHelper.EnsureLayer(db, tr, "LASER_TEXT", 7);         // White

            double sheetSpacing = 300.0; // Spacing between multiple sheets

            for (int s = 0; s < result.TotalSheetsUsed; s++)
            {
                double sheetX0 = startOrigin.X;
                double sheetY0 = startOrigin.Y + s * (config.SheetHeight + sheetSpacing);

                // 1. Draw Sheet Border
                var sheetBorder = new Polyline();
                sheetBorder.AddVertexAt(0, new Point2d(sheetX0, sheetY0), 0, 0, 0);
                sheetBorder.AddVertexAt(1, new Point2d(sheetX0 + config.SheetWidth, sheetY0), 0, 0, 0);
                sheetBorder.AddVertexAt(2, new Point2d(sheetX0 + config.SheetWidth, sheetY0 + config.SheetHeight), 0, 0, 0);
                sheetBorder.AddVertexAt(3, new Point2d(sheetX0, sheetY0 + config.SheetHeight), 0, 0, 0);
                sheetBorder.Closed = true;
                sheetBorder.Layer = "LASER_SHEET_BORDER";
                db.AppendToModelSpace(tr, sheetBorder);

                // Sheet Header Text
                var headerText = new MText
                {
                    Contents = $"SHEET #{s + 1} | Size: {config.SheetWidth:F0}x{config.SheetHeight:F0}mm | Parts: {result.PlacedParts.Count(p => p.SheetIndex == s)}",
                    Location = new Point3d(sheetX0, sheetY0 + config.SheetHeight + 25, 0),
                    TextHeight = 15.0,
                    Layer = "LASER_TEXT"
                };
                db.AppendToModelSpace(tr, headerText);

                // 2. Draw Nested Parts on this Sheet
                var sheetParts = result.PlacedParts.Where(p => p.SheetIndex == s).ToList();
                foreach (var placed in sheetParts)
                {
                    double targetX = sheetX0 + config.Margin + placed.X;
                    double targetY = sheetY0 + config.Margin + placed.Y;

                    var originalExtents = placed.Profile.BoundingBox;
                    var origCenter = originalExtents.GetCenter();

                    // Clone outer loop
                    var clonedOuter = (Polyline)placed.Profile.OuterLoop.Clone();
                    clonedOuter.Layer = "LASER_NESTED_PARTS";

                    // Translation matrix: from original bounding box min to (targetX, targetY)
                    var transform = Matrix3d.Displacement(new Vector3d(
                        targetX - originalExtents.MinPoint.X,
                        targetY - originalExtents.MinPoint.Y,
                        0));

                    clonedOuter.TransformBy(transform);

                    if (placed.Rotated)
                    {
                        var rotCenter = new Point3d(targetX, targetY, 0);
                        var rot = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.ZAxis, rotCenter);
                        clonedOuter.TransformBy(rot);
                    }

                    db.AppendToModelSpace(tr, clonedOuter);

                    // Clone and transform inner holes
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

                    // Part ID Label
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
