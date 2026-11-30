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
            }

            return count;
        }
    }
}
