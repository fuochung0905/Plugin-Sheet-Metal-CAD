using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.ScanToCad;

namespace MeshToSolid.Core
{
    public class ReconstructionResult
    {
        public ObjectId SolidId { get; set; }
        public int BooleanSubtractions { get; set; }
        public int BooleanUnions { get; set; }
        public double FinalVolume { get; set; }
        public Point3d Centroid { get; set; }
    }

    public static class SolidReconstructor
    {
        public static ReconstructionResult ReconstructSolid(
            Database db,
            Transaction tr,
            TriangleMeshData mesh,
            PrimitiveExtractionData primitives)
        {
            var result = new ReconstructionResult();

            var ext = mesh.BoundingBox;
            double w = Math.Max(ext.Width, 1.0);
            double h = Math.Max(ext.Height, 1.0);
            double d = Math.Max(ext.Depth, 1.0);
            var center = ext.Center.ToAcadPoint3d();

            var baseSolid = new Solid3d();
            baseSolid.CreateBox(w, h, d);
            baseSolid.TransformBy(Matrix3d.Displacement(center.GetAsVector()));

            foreach (var cyl in primitives.Cylinders)
            {
                try
                {
                    var cylSolid = new Solid3d();
                    double cylHeight = cyl.Height * 1.2;
                    cylSolid.CreateFrustum(cylHeight, cyl.Radius, cyl.Radius, cyl.Radius);

                    var cylAxis = cyl.Axis.ToAcadVector3d();
                    var rotation = Matrix3d.Rotation(0, Vector3d.ZAxis, Point3d.Origin);
                    if (!cylAxis.IsEqualTo(Vector3d.ZAxis))
                    {
                        var rotVec = Vector3d.ZAxis.CrossProduct(cylAxis);
                        if (rotVec.Length > 1e-6)
                        {
                            double angle = Vector3d.ZAxis.GetAngleTo(cylAxis);
                            rotation = Matrix3d.Rotation(angle, rotVec.GetNormal(), Point3d.Origin);
                        }
                        else if (cylAxis.IsEqualTo(-Vector3d.ZAxis))
                        {
                            rotation = Matrix3d.Rotation(Math.PI, Vector3d.XAxis, Point3d.Origin);
                        }
                    }

                    var pos = cyl.BaseCenter.ToAcadPoint3d() + (cylAxis * (cyl.Height * 0.5));
                    var transform = Matrix3d.Displacement(pos.GetAsVector()) * rotation;
                    cylSolid.TransformBy(transform);

                    if (cyl.IsHole)
                    {
                        baseSolid.BooleanOperation(BooleanOperationType.BoolSubtract, cylSolid);
                        result.BooleanSubtractions++;
                    }
                    else
                    {
                        baseSolid.BooleanOperation(BooleanOperationType.BoolUnite, cylSolid);
                        result.BooleanUnions++;
                    }
                }
                catch (System.Exception swallowedException)
                {
                    AutoCAD.Shared.Utils.ErrorLog.Write("SolidReconstructor", swallowedException);
                    // Skip degenerate overlap
                }
            }

            LayerHelper.EnsureLayer(db, tr, "SCAN_TO_SOLID_BREP", 1);
            baseSolid.Layer = "SCAN_TO_SOLID_BREP";

            try
            {
                result.FinalVolume = baseSolid.MassProperties.Volume;
                result.Centroid = baseSolid.MassProperties.Centroid;
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("SolidReconstructor", swallowedException);
                result.FinalVolume = w * h * d;
                result.Centroid = center;
            }

            result.SolidId = db.AppendToModelSpace(tr, baseSolid);
            XRecordMetadataHelper.AttachMetadata(
                db, tr, result.SolidId,
                CadModuleKind.ScanToCad,
                "ReconstructedSolid3d",
                $"Solid3d ({primitives.Planes.Count}P/{primitives.Cylinders.Count}C)",
                "SCAN_TO_SOLID_BREP",
                new { planes = primitives.Planes.Count, cylinders = primitives.Cylinders.Count, volume = result.FinalVolume });

            return result;
        }

        public static void GeneratePrimitiveWireframes(
            Database db,
            Transaction tr,
            PrimitiveExtractionData primitives)
        {
            LayerHelper.EnsureLayer(db, tr, "PRIMITIVES_CYLINDERS", 3);
            LayerHelper.EnsureLayer(db, tr, "PRIMITIVES_PLANES", 4);

            foreach (var cyl in primitives.Cylinders)
            {
                var basePt = cyl.BaseCenter.ToAcadPoint3d();
                var axisVec = cyl.Axis.ToAcadVector3d();

                var circle = new Circle(basePt, axisVec, cyl.Radius)
                {
                    Layer = "PRIMITIVES_CYLINDERS"
                };
                db.AppendToModelSpace(tr, circle);

                var axisLine = new Line(basePt, basePt + (axisVec * cyl.Height))
                {
                    Layer = "PRIMITIVES_CYLINDERS"
                };
                db.AppendToModelSpace(tr, axisLine);
            }
        }
    }
}
