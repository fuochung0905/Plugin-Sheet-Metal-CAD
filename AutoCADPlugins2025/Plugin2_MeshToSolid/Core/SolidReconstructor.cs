using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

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
            TriangleMesh mesh,
            PrimitiveExtractionResult primitives)
        {
            var result = new ReconstructionResult();

            // 1. Create Base Solid from Bounding Box of the Mesh
            var ext = mesh.BoundingBox;
            double w = Math.Max(ext.GetWidth(), 1.0);
            double h = Math.Max(ext.GetHeight(), 1.0);
            double d = Math.Max(Math.Abs(ext.MaxPoint.Z - ext.MinPoint.Z), 1.0);
            var center = ext.GetCenter();

            var baseSolid = new Solid3d();
            baseSolid.CreateBox(w, h, d);

            // Move box center to mesh bounding box center
            var moveMatrix = Matrix3d.Displacement(center.GetAsVector());
            baseSolid.TransformBy(moveMatrix);

            // 2. Perform Boolean operations with detected Cylinder primitives (Holes and Bosses)
            foreach (var cyl in primitives.Cylinders)
            {
                try
                {
                    var cylSolid = new Solid3d();
                    // AutoCAD CreateFrustum(height, xRadius, yRadius, topXRadius)
                    double cylHeight = cyl.Height * 1.2; // slight margin to ensure clean through-hole
                    cylSolid.CreateFrustum(cylHeight, cyl.Radius, cyl.Radius, cyl.Radius);

                    // Orient cylinder: default CreateFrustum is aligned with Z-axis and centered at origin
                    var rotation = Matrix3d.Rotation(0, Vector3d.ZAxis, Point3d.Origin);
                    if (!cyl.Axis.IsEqualTo(Vector3d.ZAxis))
                    {
                        var rotVec = Vector3d.ZAxis.CrossProduct(cyl.Axis);
                        if (rotVec.Length > 1e-6)
                        {
                            double angle = Vector3d.ZAxis.GetAngleTo(cyl.Axis);
                            rotation = Matrix3d.Rotation(angle, rotVec.GetNormal(), Point3d.Origin);
                        }
                        else if (cyl.Axis.IsEqualTo(-Vector3d.ZAxis))
                        {
                            rotation = Matrix3d.Rotation(Math.PI, Vector3d.XAxis, Point3d.Origin);
                        }
                    }

                    var pos = cyl.BaseCenter + (cyl.Axis * (cyl.Height * 0.5));
                    var transform = Matrix3d.Displacement(pos.GetAsVector()) * rotation;
                    cylSolid.TransformBy(transform);

                    if (cyl.IsHole)
                    {
                        // Subtract hole from base solid
                        baseSolid.BooleanOperation(BooleanOperationType.BoolSubtract, cylSolid);
                        result.BooleanSubtractions++;
                    }
                    else
                    {
                        // Unite boss to base solid
                        baseSolid.BooleanOperation(BooleanOperationType.BoolUnite, cylSolid);
                        result.BooleanUnions++;
                    }
                }
                catch
                {
                    // If boolean fails due to degenerate overlap, skip gracefully
                }
            }

            // Assign layer
            string solidLayer = LayerHelper.EnsureLayer(db, tr, "SCAN_TO_SOLID_BREP", 1).ToString(); // Red/Custom
            baseSolid.Layer = "SCAN_TO_SOLID_BREP";

            try
            {
                result.FinalVolume = baseSolid.MassProperties.Volume;
                result.Centroid = baseSolid.MassProperties.Centroid;
            }
            catch
            {
                result.FinalVolume = w * h * d;
                result.Centroid = center;
            }

            result.SolidId = db.AppendToModelSpace(tr, baseSolid);
            return result;
        }

        public static void GeneratePrimitiveWireframes(
            Database db,
            Transaction tr,
            PrimitiveExtractionResult primitives)
        {
            LayerHelper.EnsureLayer(db, tr, "PRIMITIVES_CYLINDERS", 3); // Green
            LayerHelper.EnsureLayer(db, tr, "PRIMITIVES_PLANES", 4);    // Cyan

            foreach (var cyl in primitives.Cylinders)
            {
                var circle = new Circle(cyl.BaseCenter, cyl.Axis, cyl.Radius)
                {
                    Layer = "PRIMITIVES_CYLINDERS"
                };
                db.AppendToModelSpace(tr, circle);

                var axisLine = new Line(cyl.BaseCenter, cyl.BaseCenter + (cyl.Axis * cyl.Height))
                {
                    Layer = "PRIMITIVES_CYLINDERS"
                };
                db.AppendToModelSpace(tr, axisLine);
            }
        }
    }
}
