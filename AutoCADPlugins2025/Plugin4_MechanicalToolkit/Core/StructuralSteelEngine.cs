using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace MechanicalToolkit.Core
{
    public enum SteelSectionType
    {
        HBeam,      // Thép chữ H / I (Dầm, Cột)
        CChannel,   // Thép chữ U / C
        AngleL,     // Thép góc chữ V / L
        BoxSection  // Thép hộp vuông / chữ nhật
    }

    public class SteelSectionParams
    {
        public SteelSectionType Type { get; set; } = SteelSectionType.HBeam;
        public string StandardName { get; set; } = "H200x200x8x12";
        public double Height { get; set; } = 200.0;    // mm (H)
        public double Width { get; set; } = 200.0;     // mm (B)
        public double WebThick { get; set; } = 8.0;    // mm (tw)
        public double FlangeThick { get; set; } = 12.0; // mm (tf)
        public double Length { get; set; } = 3000.0;   // mm (L)
        public bool Is3D { get; set; } = true;
    }

    public class GussetPlateParams
    {
        public double Width { get; set; } = 300.0;     // mm (W)
        public double Height { get; set; } = 250.0;    // mm (H)
        public double Thickness { get; set; } = 16.0;  // mm (T)
        public double CornerCut { get; set; } = 50.0;  // mm (Chamfer góc)
        public int BoltRows { get; set; } = 3;         // Hàng bu lông (Y)
        public int BoltCols { get; set; } = 2;         // Cột bu lông (X)
        public double HoleDia { get; set; } = 18.0;    // mm (cho M16)
        public double SpacingX { get; set; } = 80.0;   // mm
        public double SpacingY { get; set; } = 70.0;   // mm
        public bool Is3D { get; set; } = true;
    }

    public static class StructuralSteelEngine
    {
        public static ObjectId GenerateSteelBeam(Database db, Transaction tr, SteelSectionParams p, Point3d startPt)
        {
            LayerHelper.EnsureLayer(db, tr, "STEEL_STRUCTURAL", 3); // Green

            double H = p.Height;
            double B = p.Width;
            double tw = p.WebThick;
            double tf = p.FlangeThick;
            double L = p.Length;

            // Generate closed polyline profile of cross section
            var pline = new Polyline();
            int v = 0;

            if (p.Type == SteelSectionType.HBeam)
            {
                // I / H beam 12 vertices
                double w2 = B * 0.5;
                double h2 = H * 0.5;
                double tw2 = tw * 0.5;

                pline.AddVertexAt(v++, new Point2d(-w2, -h2), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w2, -h2), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w2, -h2 + tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw2, -h2 + tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw2, h2 - tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w2, h2 - tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w2, h2), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(-w2, h2), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(-w2, h2 - tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(-tw2, h2 - tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(-tw2, -h2 + tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(-w2, -h2 + tf), 0, 0, 0);
            }
            else if (p.Type == SteelSectionType.CChannel)
            {
                // C / U channel 8 vertices
                double w = B;
                double h = H;
                pline.AddVertexAt(v++, new Point2d(0, 0), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w, 0), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w, tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw, tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw, h - tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w, h - tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w, h), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(0, h), 0, 0, 0);
            }
            else if (p.Type == SteelSectionType.AngleL)
            {
                // Angle V / L 6 vertices
                double w = B;
                double h = H;
                pline.AddVertexAt(v++, new Point2d(0, 0), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w, 0), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w, tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw, tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw, h), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(0, h), 0, 0, 0);
            }
            else // BoxSection
            {
                // Outer rectangle
                double w2 = B * 0.5;
                double h2 = H * 0.5;
                pline.AddVertexAt(v++, new Point2d(-w2, -h2), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w2, -h2), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(w2, h2), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(-w2, h2), 0, 0, 0);
            }

            pline.Closed = true;
            pline.Layer = "STEEL_STRUCTURAL";

            if (p.Is3D)
            {
                // Create Region from profile and extrude along Z or X
                var curves = new DBObjectCollection { pline };
                var regions = Region.CreateFromCurves(curves);
                if (regions.Count > 0)
                {
                    var region = (Region)regions[0];
                    var solid = new Solid3d();
                    solid.Extrude(region, L, 0);

                    // Move to start point
                    var trans = Matrix3d.Displacement(startPt.GetAsVector());
                    solid.TransformBy(trans);
                    solid.Layer = "STEEL_STRUCTURAL";
                    region.Dispose();
                    return db.AppendToModelSpace(tr, solid);
                }
            }

            // 2D Profile representation
            var trans2D = Matrix3d.Displacement(startPt.GetAsVector());
            pline.TransformBy(trans2D);
            return db.AppendToModelSpace(tr, pline);
        }

        public static ObjectId GenerateGussetPlate(Database db, Transaction tr, GussetPlateParams p, Point3d startPt)
        {
            LayerHelper.EnsureLayer(db, tr, "STEEL_GUSSET", 4);     // Cyan
            LayerHelper.EnsureLayer(db, tr, "STEEL_BOLT_HOLE", 1);  // Red

            double W = p.Width;
            double H = p.Height;
            double C = p.CornerCut;

            // Plate profile with top-right corner cut
            var plate = new Polyline();
            plate.AddVertexAt(0, new Point2d(0, 0), 0, 0, 0);
            plate.AddVertexAt(1, new Point2d(W, 0), 0, 0, 0);
            plate.AddVertexAt(2, new Point2d(W, H - C), 0, 0, 0);
            plate.AddVertexAt(3, new Point2d(W - C, H), 0, 0, 0);
            plate.AddVertexAt(4, new Point2d(0, H), 0, 0, 0);
            plate.Closed = true;
            plate.Layer = "STEEL_GUSSET";

            if (p.Is3D)
            {
                var curves = new DBObjectCollection { plate };
                var regions = Region.CreateFromCurves(curves);
                if (regions.Count > 0)
                {
                    var region = (Region)regions[0];
                    var plateSolid = new Solid3d();
                    plateSolid.Extrude(region, p.Thickness, 0);

                    // Punch Bolt Holes
                    double startX = (W - ((p.BoltCols - 1) * p.SpacingX)) * 0.5;
                    double startY = (H - ((p.BoltRows - 1) * p.SpacingY)) * 0.4;

                    for (int r = 0; r < p.BoltRows; r++)
                    {
                        for (int c = 0; c < p.BoltCols; c++)
                        {
                            double hX = startX + (c * p.SpacingX);
                            double hY = startY + (r * p.SpacingY);

                            var hole = new Solid3d();
                            hole.CreateFrustum(p.Thickness + 10.0, p.HoleDia * 0.5, p.HoleDia * 0.5, p.HoleDia * 0.5);
                            var holeTrans = Matrix3d.Displacement(new Vector3d(hX, hY, p.Thickness * 0.5));
                            hole.TransformBy(holeTrans);

                            plateSolid.BooleanOperation(BooleanOperationType.BoolSubtract, hole);
                        }
                    }

                    var trans = Matrix3d.Displacement(startPt.GetAsVector());
                    plateSolid.TransformBy(trans);
                    plateSolid.Layer = "STEEL_GUSSET";
                    region.Dispose();
                    return db.AppendToModelSpace(tr, plateSolid);
                }
            }

            // 2D Drawing
            var trans2D = Matrix3d.Displacement(startPt.GetAsVector());
            plate.TransformBy(trans2D);
            var plateId = db.AppendToModelSpace(tr, plate);

            // Add 2D bolt circles
            double sX = startPt.X + ((W - ((p.BoltCols - 1) * p.SpacingX)) * 0.5);
            double sY = startPt.Y + ((H - ((p.BoltRows - 1) * p.SpacingY)) * 0.4);

            for (int r = 0; r < p.BoltRows; r++)
            {
                for (int c = 0; c < p.BoltCols; c++)
                {
                    var center = new Point3d(sX + (c * p.SpacingX), sY + (r * p.SpacingY), startPt.Z);
                    var circle = new Circle(center, Vector3d.ZAxis, p.HoleDia * 0.5)
                    {
                        Layer = "STEEL_BOLT_HOLE"
                    };
                    db.AppendToModelSpace(tr, circle);
                }
            }

            return plateId;
        }
    }
}
