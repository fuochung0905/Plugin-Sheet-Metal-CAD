using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Common;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class PartInspectorEngine
    {
        /// <summary>
        /// Updates MechanicalPartMeta (and CadEntityMetadata) on an entity, and regenerates
        /// supported parametric 3D geometry in-place when dimensions change.
        /// </summary>
        public static ObjectId UpdateAndRegeneratePart(
            Database db,
            Transaction tr,
            ObjectId oldEntityId,
            MechanicalPartMeta updatedMeta)
        {
            if (oldEntityId.IsNull || oldEntityId.IsErased) return ObjectId.Null;

            var oldEnt = tr.GetObject(oldEntityId, OpenMode.ForWrite) as Entity;
            if (oldEnt == null) return oldEntityId;

            string layer = oldEnt.Layer;
            XRecordMetadataHelper.TryReadMetadata(tr, oldEntityId, out var legacyMeta);

            var origin = MechanicalMetadataService.GetAxisOrigin(updatedMeta);
            var dir = MechanicalMetadataService.GetAxisDir(updatedMeta);

            // Attempt parametric geometry regeneration for core structural/pipe/shaft/hole/fastener categories
            ObjectId newId = TryRegenerateGeometry(db, tr, updatedMeta, origin, dir, layer);

            if (!newId.IsNull && newId != oldEntityId)
            {
                // Preserve original PartId, ParentId and updated metadata on the new entity
                MechanicalMetadataService.WritePartMeta(db, tr, newId, updatedMeta);
                if (legacyMeta != null)
                {
                    legacyMeta.DisplayName = updatedMeta.Spec;
                    XRecordMetadataHelper.AttachMetadata(db, tr, newId, legacyMeta);
                }

                oldEnt.Erase();
                return newId;
            }

            // Fallback: update metadata in-place on the existing entity
            MechanicalMetadataService.WritePartMeta(db, tr, oldEntityId, updatedMeta);
            if (legacyMeta != null)
            {
                legacyMeta.DisplayName = updatedMeta.Spec;
                XRecordMetadataHelper.AttachMetadata(db, tr, oldEntityId, legacyMeta);
            }

            return oldEntityId;
        }

        private static ObjectId TryRegenerateGeometry(
            Database db,
            Transaction tr,
            MechanicalPartMeta meta,
            Point3d origin,
            Vector3d dir,
            string layer)
        {
            string cat = (meta.Category ?? string.Empty).ToLowerInvariant();
            string spec = (meta.Spec ?? string.Empty).ToUpperInvariant();

            // 1. Aluminum Profile / FrameMember
            if (cat.Contains("framemember") || spec.Contains("2020") || spec.Contains("3030") || spec.Contains("4040") || spec.Contains("4080"))
            {
                if (meta.LengthMm > 1.0)
                {
                    bool isAlu = meta.Material.Contains("Nhôm", StringComparison.OrdinalIgnoreCase)
                                 || spec.Contains("2020") || spec.Contains("3030") || spec.Contains("4040") || spec.Contains("4080");

                    if (isAlu)
                    {
                        var series = meta.SectionSizeMm switch
                        {
                            <= 22 and > 0 => AluminumProfileSeries.Profile2020,
                            <= 32 and > 22 => AluminumProfileSeries.Profile3030,
                            _ => spec.Contains("4080") ? AluminumProfileSeries.Profile4080 : AluminumProfileSeries.Profile4040
                        };

                        var axis = VectorToExtrudeAxis(dir);
                        return MachineFrameEngine.GenerateAluminumProfile(db, tr, new AluminumProfileParams
                        {
                            Series = series,
                            Length = meta.LengthMm,
                            Axis = axis,
                            Is3D = true
                        }, origin);
                    }
                    else
                    {
                        double sec = meta.SectionSizeMm > 0 ? meta.SectionSizeMm : 50.0;
                        return StructuralSteelEngine.GenerateSteelBeam(db, tr, new SteelSectionParams
                        {
                            Type = SteelSectionType.BoxSection,
                            StandardName = meta.Spec ?? string.Empty,
                            Width = sec,
                            Height = sec,
                            Length = meta.LengthMm,
                            Is3D = true
                        }, origin);
                    }
                }
            }

            // 2. Pipe
            if (cat == "pipe" && meta.LengthMm > 1.0)
            {
                string dn = spec.Split(' ')[0];
                if (!dn.StartsWith("DN")) dn = "DN100";
                return PipingEngine.GeneratePipeSegment(db, tr, dn, meta.LengthMm, origin, true);
            }

            // 3. Bearing
            if (cat == "bearing" && meta.DiameterMm > 0)
            {
                bool isPillow = spec.StartsWith("UCP");
                double d = meta.DiameterMm;
                double w = meta.LengthMm > 0 ? meta.LengthMm : 34.0;
                return LinearMotionEngine.GenerateBearing(db, tr, new BearingParams
                {
                    IsPillowBlock = isPillow,
                    Designation = meta.Spec ?? string.Empty,
                    BoreDiameter = d,
                    OuterDiameter = Math.Max(d * 2.0, 47.0),
                    Width = w,
                    Is3D = true
                }, origin);
            }

            // 4. Hole
            if (cat == "hole" && meta.DiameterMm > 0)
            {
                return HoleGenerator.GenerateHole(db, tr, new HoleParameters
                {
                    Type = HoleType.StandardThrough,
                    Diameter = meta.DiameterMm,
                    Depth = meta.LengthMm > 0 ? meta.LengthMm : 25.0,
                    Is3D = true
                }, origin);
            }

            return ObjectId.Null;
        }

        private static ExtrudeAxis VectorToExtrudeAxis(Vector3d dir)
        {
            if (Math.Abs(dir.Y) > Math.Abs(dir.X) && Math.Abs(dir.Y) > Math.Abs(dir.Z))
                return ExtrudeAxis.Y;
            if (Math.Abs(dir.Z) > Math.Abs(dir.X) && Math.Abs(dir.Z) > Math.Abs(dir.Y))
                return ExtrudeAxis.Z;
            return ExtrudeAxis.X;
        }
    }
}
