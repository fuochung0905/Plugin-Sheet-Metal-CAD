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
        public static ObjectId GenerateShaft(
            Database db,
            Transaction tr,
            List<ShaftSegment> segments,
            Point3d startPt,
            bool is3D = true,
            bool includeKeyway = true)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_SHAFT", 7);
            LayerHelper.EnsureLayer(db, tr, "MECH_CENTERLINE", 1);

            double totalLength = 0;
            double maxDia = 0;
            double maxDiaStartX = 0;
            double maxDiaLen = 0;
            foreach (var seg in segments)
            {
                if (seg.Diameter > maxDia)
                {
                    maxDia = seg.Diameter;
                    maxDiaStartX = totalLength;
                    maxDiaLen = seg.Length;
                }
                totalLength += seg.Length;
            }

            if (is3D)
            {
                Solid3d? masterSolid = null;
                double currentOffset = 0;
                var rotY = Matrix3d.Rotation(Math.PI * 0.5, Vector3d.YAxis, Point3d.Origin);

                for (int i = 0; i < segments.Count; i++)
                {
                    var seg = segments[i];
                    double r = seg.Diameter * 0.5;
                    double c = Math.Min(Math.Max(0.0, seg.Chamfer), Math.Min(r * 0.3, seg.Length * 0.2));
                    double bodyLen = Math.Max(0.5, seg.Length - (c > 0 ? 2 * c : 0));

                    var body = new Solid3d();
                    body.CreateFrustum(bodyLen, r, r, r);
                    body.TransformBy(Matrix3d.Displacement(new Vector3d(currentOffset + (seg.Length * 0.5), 0, 0)) * rotY);

                    if (c > 0)
                    {
                        double rSmall = Math.Max(0.5, r - c);
                        var leftCone = new Solid3d();
                        leftCone.CreateFrustum(c, rSmall, rSmall, r);
                        leftCone.TransformBy(Matrix3d.Displacement(new Vector3d(currentOffset + c * 0.5, 0, 0)) * rotY);
                        CadSolidPrimitives.Unite(body, leftCone);

                        var rightCone = new Solid3d();
                        rightCone.CreateFrustum(c, r, r, rSmall);
                        rightCone.TransformBy(Matrix3d.Displacement(new Vector3d(currentOffset + seg.Length - c * 0.5, 0, 0)) * rotY);
                        CadSolidPrimitives.Unite(body, rightCone);
                    }

                    if (masterSolid == null)
                        masterSolid = body;
                    else
                        masterSolid.BooleanOperation(BooleanOperationType.BoolUnite, body);

                    currentOffset += seg.Length;
                }

                if (masterSolid != null)
                {
                    if (includeKeyway && maxDiaLen > 16.0 && maxDia >= 12.0)
                    {
                        double kwLen = maxDiaLen * 0.6;
                        double kwW = Math.Max(4.0, maxDia * 0.22);
                        double kwDepth = Math.Max(2.5, maxDia * 0.1);
                        var keyCutter = CadSolidPrimitives.MakeBox(
                            kwLen, kwW, kwDepth * 2.0,
                            new Point3d(maxDiaStartX + maxDiaLen * 0.5, 0, maxDia * 0.5));
                        CadSolidPrimitives.Subtract(masterSolid, keyCutter);
                    }

                    masterSolid.TransformBy(Matrix3d.Displacement(startPt.GetAsVector()));
                    masterSolid.Layer = "MECH_SHAFT";
                    var id = db.AppendToModelSpace(tr, masterSolid);

                    db.AppendToModelSpace(tr, new Line(
                        new Point3d(startPt.X - 12, startPt.Y, startPt.Z),
                        new Point3d(startPt.X + totalLength + 12, startPt.Y, startPt.Z)) { Layer = "MECH_CENTERLINE" });

                    XRecordMetadataHelper.AttachMetadata(db, tr, id, CadModuleKind.Mechanical, "SteppedShaft3D", $"Trục bậc {segments.Count} đoạn (L={totalLength:F0})", "MECH_SHAFT", segments);
                    return id;
                }
                return ObjectId.Null;
            }

            var pline = new Polyline();
            double x0 = startPt.X;
            double y0 = startPt.Y;
            int vIdx = 0;

            double curX = x0;
            foreach (var seg in segments)
            {
                double r = seg.Diameter * 0.5;
                double c = Math.Min(Math.Max(0.0, seg.Chamfer), Math.Min(r * 0.25, seg.Length * 0.15));
                pline.AddVertexAt(vIdx++, new Point2d(curX, y0 + r - c), 0, 0, 0);
                if (c > 0) pline.AddVertexAt(vIdx++, new Point2d(curX + c, y0 + r), 0, 0, 0);
                curX += seg.Length;
                if (c > 0) pline.AddVertexAt(vIdx++, new Point2d(curX - c, y0 + r), 0, 0, 0);
                pline.AddVertexAt(vIdx++, new Point2d(curX, y0 + r - c), 0, 0, 0);
            }

            for (int i = segments.Count - 1; i >= 0; i--)
            {
                var seg = segments[i];
                double r = seg.Diameter * 0.5;
                double c = Math.Min(Math.Max(0.0, seg.Chamfer), Math.Min(r * 0.25, seg.Length * 0.15));
                pline.AddVertexAt(vIdx++, new Point2d(curX, y0 - r + c), 0, 0, 0);
                if (c > 0) pline.AddVertexAt(vIdx++, new Point2d(curX - c, y0 - r), 0, 0, 0);
                curX -= seg.Length;
                if (c > 0) pline.AddVertexAt(vIdx++, new Point2d(curX + c, y0 - r), 0, 0, 0);
                pline.AddVertexAt(vIdx++, new Point2d(curX, y0 - r + c), 0, 0, 0);
            }

            pline.Closed = true;
            pline.Layer = "MECH_SHAFT";
            var plineId = db.AppendToModelSpace(tr, pline);
            XRecordMetadataHelper.AttachMetadata(db, tr, plineId, CadModuleKind.Mechanical, "SteppedShaft2D", $"Trục bậc 2D {segments.Count} đoạn", "MECH_SHAFT", segments);

            if (includeKeyway && maxDiaLen > 16.0)
            {
                double kwLen = maxDiaLen * 0.6;
                double kwW = Math.Max(4.0, maxDia * 0.22);
                double kx0 = x0 + maxDiaStartX + (maxDiaLen - kwLen) * 0.5;
                var kwRect = new Polyline();
                kwRect.AddVertexAt(0, new Point2d(kx0, y0 - kwW * 0.5), 0, 0, 0);
                kwRect.AddVertexAt(1, new Point2d(kx0 + kwLen, y0 - kwW * 0.5), 0, 0, 0);
                kwRect.AddVertexAt(2, new Point2d(kx0 + kwLen, y0 + kwW * 0.5), 0, 0, 0);
                kwRect.AddVertexAt(3, new Point2d(kx0, y0 + kwW * 0.5), 0, 0, 0);
                kwRect.Closed = true;
                kwRect.Layer = "MECH_SHAFT";
                db.AppendToModelSpace(tr, kwRect);
            }

            var cl = new Line(new Point3d(x0 - 12, y0, startPt.Z), new Point3d(x0 + totalLength + 12, y0, startPt.Z)) { Layer = "MECH_CENTERLINE" };
            db.AppendToModelSpace(tr, cl);

            return plineId;
        }
    }
}
