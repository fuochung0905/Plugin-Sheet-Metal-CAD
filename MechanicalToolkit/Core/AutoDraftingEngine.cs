using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Utils;

namespace MechanicalToolkit.Core
{
    public static class AutoDraftingEngine
    {
        public static int GenerateCenterlines(Database db, Transaction tr, IEnumerable<ObjectId> entityIds, double overshoot = 3.0)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_CENTERLINE", 1); // Red
            int count = 0;

            foreach (var id in entityIds)
            {
                var ent = tr.GetForRead<Entity>(id);
                if (ent == null) continue;

                if (ent is Circle circle)
                {
                    var center = circle.Center;
                    double r = circle.Radius + overshoot;

                    var lineH = new Line(new Point3d(center.X - r, center.Y, center.Z), new Point3d(center.X + r, center.Y, center.Z))
                    {
                        Layer = "MECH_CENTERLINE"
                    };
                    var lineV = new Line(new Point3d(center.X, center.Y - r, center.Z), new Point3d(center.X, center.Y + r, center.Z))
                    {
                        Layer = "MECH_CENTERLINE"
                    };

                    db.AppendToModelSpace(tr, lineH);
                    db.AppendToModelSpace(tr, lineV);
                    count++;
                }
                else if (ent is Arc arc)
                {
                    var center = arc.Center;
                    double r = arc.Radius + overshoot;

                    var lineH = new Line(new Point3d(center.X - r, center.Y, center.Z), new Point3d(center.X + r, center.Y, center.Z))
                    {
                        Layer = "MECH_CENTERLINE"
                    };
                    var lineV = new Line(new Point3d(center.X, center.Y - r, center.Z), new Point3d(center.X, center.Y + r, center.Z))
                    {
                        Layer = "MECH_CENTERLINE"
                    };

                    db.AppendToModelSpace(tr, lineH);
                    db.AppendToModelSpace(tr, lineV);
                    count++;
                }
            }

            return count;
        }

        public static int GenerateDimensions(Database db, Transaction tr, IEnumerable<ObjectId> entityIds, double offsetDistance = 25.0)
        {
            LayerHelper.EnsureLayer(db, tr, "MECH_DIMENSION", 2); // Yellow
            int count = 0;

            foreach (var id in entityIds)
            {
                var ent = tr.GetForRead<Entity>(id);
                if (ent == null) continue;

                if (ent is Polyline pline && pline.Closed)
                {
                    var ext = pline.GeometricExtents;
                    double w = ext.GetWidth();
                    double h = ext.GetHeight();

                    if (w > 1.0 && h > 1.0)
                    {
                        // Horizontal width dimension (Bottom)
                        var dimW = new RotatedDimension(
                            0.0,
                            new Point3d(ext.MinPoint.X, ext.MinPoint.Y, 0),
                            new Point3d(ext.MaxPoint.X, ext.MinPoint.Y, 0),
                            new Point3d(ext.GetCenter().X, ext.MinPoint.Y - offsetDistance, 0),
                            $"{w:F1}",
                            db.Dimstyle
                        )
                        {
                            Layer = "MECH_DIMENSION"
                        };
                        db.AppendToModelSpace(tr, dimW);

                        // Vertical height dimension (Left)
                        var dimH = new RotatedDimension(
                            Math.PI * 0.5,
                            new Point3d(ext.MinPoint.X, ext.MinPoint.Y, 0),
                            new Point3d(ext.MinPoint.X, ext.MaxPoint.Y, 0),
                            new Point3d(ext.MinPoint.X - offsetDistance, ext.GetCenter().Y, 0),
                            $"{h:F1}",
                            db.Dimstyle
                        )
                        {
                            Layer = "MECH_DIMENSION"
                        };
                        db.AppendToModelSpace(tr, dimH);

                        count += 2;
                    }
                }
                else if (ent is Circle circle)
                {
                    var center = circle.Center;
                    double r = circle.Radius;

                    var diamDim = new DiametricDimension(
                        new Point3d(center.X + r * Math.Cos(Math.PI * 0.25), center.Y + r * Math.Sin(Math.PI * 0.25), center.Z),
                        new Point3d(center.X - r * Math.Cos(Math.PI * 0.25), center.Y - r * Math.Sin(Math.PI * 0.25), center.Z),
                        0,
                        $"%%c{r * 2.0:F1}",
                        db.Dimstyle
                    )
                    {
                        Layer = "MECH_DIMENSION"
                    };
                    db.AppendToModelSpace(tr, diamDim);
                    count++;
                }
                else if (ent is Line line && line.Length > 0.5)
                {
                    var p1 = line.StartPoint;
                    var p2 = line.EndPoint;
                    var dir = (p2 - p1).GetNormal();
                    var perp = new Vector3d(-dir.Y, dir.X, 0);
                    var mid = new Point3d((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5, (p1.Z + p2.Z) * 0.5);
                    var aligned = new AlignedDimension(
                        p1, p2,
                        mid + perp * offsetDistance,
                        $"{line.Length:F1}",
                        db.Dimstyle) { Layer = "MECH_DIMENSION" };
                    db.AppendToModelSpace(tr, aligned);
                    count++;
                }
                else if (ent is Arc arc && arc.Radius > 0.5)
                {
                    double midA = (arc.StartAngle + arc.EndAngle) * 0.5;
                    var chordPt = new Point3d(
                        arc.Center.X + arc.Radius * Math.Cos(midA),
                        arc.Center.Y + arc.Radius * Math.Sin(midA),
                        arc.Center.Z);
                    var radDim = new RadialDimension(
                        arc.Center, chordPt, 12.0, $"R{arc.Radius:F1}", db.Dimstyle) { Layer = "MECH_DIMENSION" };
                    db.AppendToModelSpace(tr, radDim);
                    count++;
                }
            }

            return count;
        }
    }
}
