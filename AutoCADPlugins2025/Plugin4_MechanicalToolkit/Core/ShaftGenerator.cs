using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace MechanicalToolkit.Core
{
    public class ShaftSegment
    {
        public double Diameter { get; set; } // mm
        public double Length { get; set; }   // mm
        public double Chamfer { get; set; } = 1.0; // mm
    }

    public static class ShaftGenerator
    {
        public static ObjectId GenerateShaft(Database db, Transaction tr, List<ShaftSegment> segments, Point3d startPt, bool is3D = true)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_SHAFT", 7);      // White/Gray
            LayerHelper.EnsureLayer(db, tr, "MECH_CENTERLINE", 1); // Red

            double totalLength = 0;
            foreach (var seg in segments) totalLength += seg.Length;

            if (is3D)
            {
                // Create multi-segment 3D Solid stepped shaft
                Solid3d? masterSolid = null;
                double currentOffset = 0;

                foreach (var seg in segments)
                {
                    var cylinder = new Solid3d();
                    cylinder.CreateFrustum(seg.Length, seg.Diameter * 0.5, seg.Diameter * 0.5, seg.Diameter * 0.5);

                    // Revolve cylinder is aligned along Z-axis by default, rotate to X-axis (horizontal shaft)
                    var rot = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.YAxis, Point3d.Origin);
                    var pos = Matrix3d.Displacement(new Vector3d(currentOffset + (seg.Length * 0.5), 0, 0));
                    cylinder.TransformBy(pos * rot);

                    if (masterSolid == null)
                    {
                        masterSolid = cylinder;
                    }
                    else
                    {
                        masterSolid.BooleanOperation(BooleanOperationType.BoolUnite, cylinder);
                    }

                    currentOffset += seg.Length;
                }

                if (masterSolid != null)
                {
                    var finalTrans = Matrix3d.Displacement(startPt.GetAsVector());
                    masterSolid.TransformBy(finalTrans);
                    masterSolid.Layer = "MECH_SHAFT";
                    return db.AppendToModelSpace(tr, masterSolid);
                }
                return ObjectId.Null;
            }
            else
            {
                // 2D Profile with Centerline
                var pline = new Polyline();
                double x0 = startPt.X;
                double y0 = startPt.Y;
                int vIdx = 0;

                // Upper profile (left to right)
                double curX = x0;
                foreach (var seg in segments)
                {
                    pline.AddVertexAt(vIdx++, new Point2d(curX, y0 + (seg.Diameter * 0.5)), 0, 0, 0);
                    curX += seg.Length;
                    pline.AddVertexAt(vIdx++, new Point2d(curX, y0 + (seg.Diameter * 0.5)), 0, 0, 0);
                }

                // Lower profile (right to left)
                for (int i = segments.Count - 1; i >= 0; i--)
                {
                    var seg = segments[i];
                    pline.AddVertexAt(vIdx++, new Point2d(curX, y0 - (seg.Diameter * 0.5)), 0, 0, 0);
                    curX -= seg.Length;
                    pline.AddVertexAt(vIdx++, new Point2d(curX, y0 - (seg.Diameter * 0.5)), 0, 0, 0);
                }

                pline.Closed = true;
                pline.Layer = "MECH_SHAFT";
                var plineId = db.AppendToModelSpace(tr, pline);

                // Centerline
                var cl = new Line(new Point3d(x0 - 10, y0, startPt.Z), new Point3d(x0 + totalLength + 10, y0, startPt.Z))
                {
                    Layer = "MECH_CENTERLINE"
                };
                db.AppendToModelSpace(tr, cl);

                return plineId;
            }
        }
    }
}
