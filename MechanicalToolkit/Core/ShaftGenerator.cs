using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class ShaftGenerator
    {
        public static ObjectId GenerateShaft(Database db, Transaction tr, List<ShaftSegment> segments, Point3d startPt, bool is3D = true)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_SHAFT", 7);
            LayerHelper.EnsureLayer(db, tr, "MECH_CENTERLINE", 1);

            double totalLength = 0;
            foreach (var seg in segments) totalLength += seg.Length;

            if (is3D)
            {
                Solid3d? masterSolid = null;
                double currentOffset = 0;

                foreach (var seg in segments)
                {
                    var cylinder = new Solid3d();
                    cylinder.CreateFrustum(seg.Length, seg.Diameter * 0.5, seg.Diameter * 0.5, seg.Diameter * 0.5);

                    var rot = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.YAxis, Point3d.Origin);
                    var pos = Matrix3d.Displacement(new Vector3d(currentOffset + (seg.Length * 0.5), 0, 0));
                    cylinder.TransformBy(pos * rot);

                    if (masterSolid == null)
                        masterSolid = cylinder;
                    else
                        masterSolid.BooleanOperation(BooleanOperationType.BoolUnite, cylinder);

                    currentOffset += seg.Length;
                }

                if (masterSolid != null)
                {
                    masterSolid.TransformBy(Matrix3d.Displacement(startPt.GetAsVector()));
                    masterSolid.Layer = "MECH_SHAFT";
                    var id = db.AppendToModelSpace(tr, masterSolid);
                    XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, "SteppedShaft3D", $"Trục bậc {segments.Count} đoạn (L={totalLength:F0})", "MECH_SHAFT", segments);
                    return id;
                }
                return ObjectId.Null;
            }
            else
            {
                var pline = new Polyline();
                double x0 = startPt.X;
                double y0 = startPt.Y;
                int vIdx = 0;

                double curX = x0;
                foreach (var seg in segments)
                {
                    pline.AddVertexAt(vIdx++, new Point2d(curX, y0 + (seg.Diameter * 0.5)), 0, 0, 0);
                    curX += seg.Length;
                    pline.AddVertexAt(vIdx++, new Point2d(curX, y0 + (seg.Diameter * 0.5)), 0, 0, 0);
                }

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
                XRecordMetadataHelper.AttachMetadata(db, tr, plineId, CadModuleKind.Mechanical, "SteppedShaft2D", $"Trục bậc 2D {segments.Count} đoạn", "MECH_SHAFT", segments);

                var cl = new Line(new Point3d(x0 - 10, y0, startPt.Z), new Point3d(x0 + totalLength + 10, y0, startPt.Z)) { Layer = "MECH_CENTERLINE" };
                db.AppendToModelSpace(tr, cl);

                return plineId;
            }
        }
    }
}
