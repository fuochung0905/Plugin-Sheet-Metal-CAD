using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class StructuralSteelEngine
    {
        public static ObjectId GenerateSteelBeam(Database db, Transaction tr, SteelSectionParams p, Point3d startPt)
        {
            LayerHelper.EnsureLayer(db, tr, "STEEL_STRUCTURAL", 3);

            double H = p.Height;
            double B = p.Width;
            double tw = p.WebThick;
            double tf = p.FlangeThick;
            double L = p.Length;

            var pline = new Polyline();
            int v = 0;

            if (p.Type == SteelSectionType.HBeam)
            {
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
                pline.AddVertexAt(v++, new Point2d(0, 0), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(B, 0), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(B, tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw, tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw, H - tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(B, H - tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(B, H), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(0, H), 0, 0, 0);
            }
            else if (p.Type == SteelSectionType.AngleL)
            {
                pline.AddVertexAt(v++, new Point2d(0, 0), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(B, 0), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(B, tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw, tf), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(tw, H), 0, 0, 0);
                pline.AddVertexAt(v++, new Point2d(0, H), 0, 0, 0);
            }
            else
            {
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
                var curves = new DBObjectCollection { pline };
                var regions = Region.CreateFromCurves(curves);
                if (regions.Count > 0)
                {
                    var region = (Region)regions[0];
                    var solid = new Solid3d();
                    solid.Extrude(region, L, 0);
                    solid.TransformBy(Matrix3d.Displacement(startPt.GetAsVector()));
                    solid.Layer = "STEEL_STRUCTURAL";
                    region.Dispose();
                    var id = db.AppendToModelSpace(tr, solid);
                    XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, $"Steel_{p.Type}", $"{p.StandardName} L={L:F0}", "STEEL_STRUCTURAL", p);
                    return id;
                }
            }

            pline.TransformBy(Matrix3d.Displacement(startPt.GetAsVector()));
            var id2d = db.AppendToModelSpace(tr, pline);
            XRecordMetadataHelper.AttachMetadata(db, tr, id2d, CadModuleKind.Mechanical, $"Steel2D_{p.Type}", $"{p.StandardName} 2D", "STEEL_STRUCTURAL", p);
            return id2d;
        }

        public static ObjectId GenerateGussetPlate(Database db, Transaction tr, GussetPlateParams p, Point3d startPt)
        {
            LayerHelper.EnsureLayer(db, tr, "STEEL_GUSSET", 4);
            LayerHelper.EnsureLayer(db, tr, "STEEL_BOLT_HOLE", 1);

            double W = p.Width;
            double H = p.Height;
            double C = p.CornerCut;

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
                            hole.TransformBy(Matrix3d.Displacement(new Vector3d(hX, hY, p.Thickness * 0.5)));
                            plateSolid.BooleanOperation(BooleanOperationType.BoolSubtract, hole);
                        }
                    }

                    plateSolid.TransformBy(Matrix3d.Displacement(startPt.GetAsVector()));
                    plateSolid.Layer = "STEEL_GUSSET";
                    region.Dispose();
                    var id = db.AppendToModelSpace(tr, plateSolid);
                    XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, "GussetPlate3D", $"Bản mã {W:F0}x{H:F0}xt{p.Thickness:F0}", "STEEL_GUSSET", p);
                    return id;
                }
            }

            plate.TransformBy(Matrix3d.Displacement(startPt.GetAsVector()));
            var plateId = db.AppendToModelSpace(tr, plate);
            XRecordMetadataHelper.AttachMetadata(db, tr, plateId, CadModuleKind.Mechanical, "GussetPlate2D", $"Bản mã 2D {W:F0}x{H:F0}", "STEEL_GUSSET", p);

            double sX = startPt.X + ((W - ((p.BoltCols - 1) * p.SpacingX)) * 0.5);
            double sY = startPt.Y + ((H - ((p.BoltRows - 1) * p.SpacingY)) * 0.4);

            for (int r = 0; r < p.BoltRows; r++)
            {
                for (int c = 0; c < p.BoltCols; c++)
                {
                    var center = new Point3d(sX + (c * p.SpacingX), sY + (r * p.SpacingY), startPt.Z);
                    db.AppendToModelSpace(tr, new Circle(center, Vector3d.ZAxis, p.HoleDia * 0.5) { Layer = "STEEL_BOLT_HOLE" });
                }
            }

            return plateId;
        }
    }
}
