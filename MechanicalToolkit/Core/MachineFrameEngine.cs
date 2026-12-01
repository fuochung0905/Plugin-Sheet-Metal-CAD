using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Common;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class MachineFrameEngine
    {
        private const string FrameLayer = "MECH_FRAME";
        private const string FootLayer = "MECH_FOOT";

        public static (double W, double H, double SlotW, double BoreD) GetProfileDims(AluminumProfileSeries series) => series switch
        {
            AluminumProfileSeries.Profile2020 => (20.0, 20.0, 6.0, 5.0),
            AluminumProfileSeries.Profile3030 => (30.0, 30.0, 8.0, 6.8),
            AluminumProfileSeries.Profile4080 => (40.0, 80.0, 8.0, 6.8),
            _ => (40.0, 40.0, 8.0, 6.8)
        };

        public static ObjectId GenerateAluminumProfile(
            Database db, Transaction tr, AluminumProfileParams p, Point3d insertPt, string groupTag = "")
        {
            var (w, h, slotW, boreD) = GetProfileDims(p.Series);
            var pline = new Polyline();
            double hw = w * 0.5;
            double hh = h * 0.5;
            double hs = slotW * 0.5;
            double dSlot = Math.Min(w, h) * 0.22;

            // T-slot outer contour (4 sides with T-slot openings)
            int v = 0;
            // Bottom edge (left to right)
            pline.AddVertexAt(v++, new Point2d(-hw, -hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hs, -hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hs, -hh + dSlot), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hs, -hh + dSlot), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hs, -hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw, -hh), 0, 0, 0);
            // Right edge (bottom to top)
            pline.AddVertexAt(v++, new Point2d(hw, -hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw - dSlot, -hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw - dSlot, hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw, hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hw, hh), 0, 0, 0);
            // Top edge (right to left)
            pline.AddVertexAt(v++, new Point2d(hs, hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(hs, hh - dSlot), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hs, hh - dSlot), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hs, hh), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hw, hh), 0, 0, 0);
            // Left edge (top to bottom)
            pline.AddVertexAt(v++, new Point2d(-hw, hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hw + dSlot, hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hw + dSlot, -hs), 0, 0, 0);
            pline.AddVertexAt(v++, new Point2d(-hw, -hs), 0, 0, 0);
            pline.Closed = true;

            if (p.Is3D)
            {
                var solid = CadSolidPrimitives.ExtrudePolyline(pline, p.Length)
                    ?? CadSolidPrimitives.MakeBox(w, h, p.Length, new Point3d(0, 0, p.Length * 0.5));
                pline.Dispose();

                var bore = CadSolidPrimitives.MakeCylinder(boreD * 0.5, p.Length + 4, new Point3d(0, 0, p.Length * 0.5));
                CadSolidPrimitives.Subtract(solid, bore);

                CadSolidPrimitives.OrientZToAxis(solid, p.Axis);
                solid.TransformBy(Matrix3d.Displacement(insertPt.GetAsVector()));

                return CadSolidPrimitives.SavePart(
                    db, tr, solid, FrameLayer, 253,
                    $"AluProfile_{p.Series}",
                    $"Nhôm định hình {w:F0}x{h:F0} L={p.Length:F0}",
                    p, groupTag);
            }

            pline.TransformBy(Matrix3d.Displacement(insertPt.GetAsVector()));
            return CadSolidPrimitives.SavePart(
                db, tr, pline, FrameLayer, 253,
                $"AluProfile2D_{p.Series}",
                $"Mặt cắt nhôm {w:F0}x{h:F0}",
                p, groupTag);
        }

        public static ObjectId GenerateMachineFoot(
            Database db, Transaction tr, MachineFootParams p, Point3d basePt, string groupTag = "")
        {
            if (p.Is3D)
            {
                var pad = CadSolidPrimitives.MakeCylinder(p.PadDiameter * 0.5, p.PadHeight, new Point3d(0, 0, p.PadHeight * 0.5));
                var stem = CadSolidPrimitives.MakeCylinder(p.StemDiameter * 0.5, p.StemLength, new Point3d(0, 0, p.PadHeight + p.StemLength * 0.5));
                CadSolidPrimitives.Unite(pad, stem);

                var lockNut = CadSolidPrimitives.MakeCylinder(p.StemDiameter * 0.95, p.StemDiameter * 0.6, new Point3d(0, 0, p.PadHeight + p.StemLength * 0.35));
                CadSolidPrimitives.Unite(pad, lockNut);

                var plate = CadSolidPrimitives.MakeBox(p.PlateSize, p.PlateSize, 8.0, new Point3d(0, 0, p.PadHeight + p.StemLength + 4.0));
                CadSolidPrimitives.Unite(pad, plate);

                pad.TransformBy(Matrix3d.Displacement(basePt.GetAsVector()));
                return CadSolidPrimitives.SavePart(
                    db, tr, pad, FootLayer, 8,
                    "MachineFoot",
                    $"Chân đế tăng chỉnh D{p.PadDiameter:F0} M{p.StemDiameter:F0}",
                    p, groupTag);
            }

            var circle = new Circle(basePt, Vector3d.ZAxis, p.PadDiameter * 0.5);
            return CadSolidPrimitives.SavePart(
                db, tr, circle, FootLayer, 8,
                "MachineFoot2D",
                $"Chân đế 2D D{p.PadDiameter:F0}",
                p, groupTag);
        }

        public static List<ObjectId> GenerateMachineFrame(
            Database db, Transaction tr, MachineFrameParams p, Point3d origin, string groupTag = "FRAME")
        {
            var ids = new List<ObjectId>();
            double s = p.SectionSize;
            double footH = p.IncludeFeet ? 80.0 : 0.0;
            double legH = Math.Max(100.0, p.Height - footH);
            double spanX = Math.Max(s * 2, p.Length - s);
            double spanY = Math.Max(s * 2, p.Width - s);

            var series = s <= 22 ? AluminumProfileSeries.Profile2020
                       : s <= 32 ? AluminumProfileSeries.Profile3030
                       : AluminumProfileSeries.Profile4040;

            // 4 legs + optional 4 leveling feet
            double[,] legOffsets =
            {
                { s * 0.5, s * 0.5 },
                { s * 0.5 + spanX, s * 0.5 },
                { s * 0.5, s * 0.5 + spanY },
                { s * 0.5 + spanX, s * 0.5 + spanY }
            };

            for (int i = 0; i < 4; i++)
            {
                double lx = origin.X + legOffsets[i, 0];
                double ly = origin.Y + legOffsets[i, 1];
                if (p.IncludeFeet)
                {
                    ids.Add(GenerateMachineFoot(db, tr, new MachineFootParams
                    {
                        PadDiameter = s * 1.8,
                        PadHeight = 18.0,
                        StemLength = footH - 26.0,
                        PlateSize = s * 1.4
                    }, new Point3d(lx, ly, origin.Z), groupTag));
                }

                ids.Add(AddMember(db, tr, p.UseAluminumProfile, series, s, legH, ExtrudeAxis.Z,
                    new Point3d(lx, ly, origin.Z + footH), groupTag));
            }

            // 4 longitudinal beams (top & bottom along X)
            double beamLenX = Math.Max(50.0, p.Length - 2 * s);
            double[] zLevels = { origin.Z + footH + s * 2.5, origin.Z + footH + legH - s * 0.5 };
            double[] yCoords = { origin.Y + s * 0.5, origin.Y + s * 0.5 + spanY };

            foreach (double z in zLevels)
            {
                foreach (double y in yCoords)
                {
                    ids.Add(AddMember(db, tr, p.UseAluminumProfile, series, s, beamLenX, ExtrudeAxis.X,
                        new Point3d(origin.X + s, y, z), groupTag));
                }
            }

            // 4 transverse beams (top & bottom along Y)
            double beamLenY = Math.Max(50.0, p.Width - 2 * s);
            double[] xCoords = { origin.X + s * 0.5, origin.X + s * 0.5 + spanX };
            foreach (double z in zLevels)
            {
                foreach (double x in xCoords)
                {
                    ids.Add(AddMember(db, tr, p.UseAluminumProfile, series, s, beamLenY, ExtrudeAxis.Y,
                        new Point3d(x, origin.Y + s, z), groupTag));
                }
            }

            if (p.IncludeTopPlate)
            {
                var plate = CadSolidPrimitives.MakeBox(p.Length, p.Width, 12.0,
                    new Point3d(origin.X + p.Length * 0.5, origin.Y + p.Width * 0.5, origin.Z + p.Height + 6.0));
                ids.Add(CadSolidPrimitives.SavePart(
                    db, tr, plate, FrameLayer, 9,
                    "MachineTablePlate",
                    $"Mặt bàn máy {p.Length:F0}x{p.Width:F0}x12",
                    p, groupTag));
            }

            return ids;
        }

        private static ObjectId AddMember(
            Database db, Transaction tr, bool useAlu, AluminumProfileSeries series, double section, double length,
            ExtrudeAxis axis, Point3d startPt, string groupTag)
        {
            if (useAlu)
            {
                return GenerateAluminumProfile(db, tr, new AluminumProfileParams
                {
                    Series = series,
                    Length = length,
                    Axis = axis,
                    Is3D = true
                }, startPt, groupTag);
            }

            var box = axis switch
            {
                ExtrudeAxis.X => CadSolidPrimitives.MakeBox(length, section, section, new Point3d(startPt.X + length * 0.5, startPt.Y, startPt.Z)),
                ExtrudeAxis.Y => CadSolidPrimitives.MakeBox(section, length, section, new Point3d(startPt.X, startPt.Y + length * 0.5, startPt.Z)),
                _ => CadSolidPrimitives.MakeBox(section, section, length, new Point3d(startPt.X, startPt.Y, startPt.Z + length * 0.5))
            };

            return CadSolidPrimitives.SavePart(
                db, tr, box, FrameLayer, 3,
                "SteelBoxFrame",
                $"Thép hộp {section:F0}x{section:F0} L={length:F0}",
                new { section, length, axis = axis.ToString() }, groupTag);
        }

        /// <summary>
        /// Entity/Xrecord generation layer consuming pure FrameCutPlan.
        /// Supports Miter 45° (slicing ends at 45°) and Butt/Trim cut-back, saving FrameId, SpecCode, Material, CutLengthMm, UnitMassKg.
        /// </summary>
        public static List<ObjectId> GenerateParametricCutFrame(
            Database db, Transaction tr, FrameCutPlan plan, Point3d origin)
        {
            var ids = new List<ObjectId>();
            string frameTag = $"FRAME_{plan.FrameId[..6]}";

            // 1. Optional 4 leveling feet at corner legs
            if (plan.IncludeFeet)
            {
                var legs = plan.Members.FindAll(m => m.Axis == ExtrudeAxis.Z);
                foreach (var leg in legs)
                {
                    var footId = GenerateMachineFoot(db, tr, new MachineFootParams
                    {
                        PadDiameter = leg.SectionWidthMm * 1.8,
                        PadHeight = 18.0,
                        StemLength = Math.Max(20.0, plan.FootHeightMm - 26.0),
                        PlateSize = leg.SectionWidthMm * 1.4
                    }, new Point3d(leg.OriginX, leg.OriginY, origin.Z), frameTag);

                    MechanicalMetadataService.WritePartMeta(db, tr, footId, new MechanicalPartMeta
                    {
                        Category = "FrameFoot",
                        Spec = $"Chân đế D{leg.SectionWidthMm * 1.8:F0}",
                        Material = "Thép mạ Cr / Cao su",
                        ParentId = plan.FrameId,
                        LengthMm = plan.FootHeightMm,
                        UnitMassKg = 0.45,
                        AxisOriginX = leg.OriginX,
                        AxisOriginY = leg.OriginY,
                        AxisOriginZ = origin.Z
                    });
                    ids.Add(footId);
                }
            }

            // 2. Generate all cut members from plan
            foreach (var m in plan.Members)
            {
                var startPt = new Point3d(m.OriginX, m.OriginY, m.OriginZ);
                ObjectId id;

                if (m.IsAluminum)
                {
                    id = GenerateAluminumProfile(db, tr, new AluminumProfileParams
                    {
                        Series = m.AluSeries,
                        Length = m.CutLengthMm,
                        Axis = m.Axis,
                        Is3D = true
                    }, startPt, frameTag);
                }
                else
                {
                    var box = m.Axis switch
                    {
                        ExtrudeAxis.X => CadSolidPrimitives.MakeBox(m.CutLengthMm, m.SectionWidthMm, m.SectionHeightMm,
                            new Point3d(startPt.X + m.CutLengthMm * 0.5, startPt.Y, startPt.Z)),
                        ExtrudeAxis.Y => CadSolidPrimitives.MakeBox(m.SectionWidthMm, m.CutLengthMm, m.SectionHeightMm,
                            new Point3d(startPt.X, startPt.Y + m.CutLengthMm * 0.5, startPt.Z)),
                        _ => CadSolidPrimitives.MakeBox(m.SectionWidthMm, m.SectionHeightMm, m.CutLengthMm,
                            new Point3d(startPt.X, startPt.Y, startPt.Z + m.CutLengthMm * 0.5))
                    };

                    if (m.JointStyle == FrameJointStyle.Miter45 && (m.Axis == ExtrudeAxis.X || m.Axis == ExtrudeAxis.Y))
                    {
                        ApplyMiter45Cuts(box, startPt, m.CutLengthMm, m.Axis);
                    }

                    id = CadSolidPrimitives.SavePart(
                        db, tr, box, FrameLayer, 3,
                        "FrameMember",
                        $"{m.SpecCode} L={m.CutLengthMm:F0}",
                        m, frameTag);
                }

                // Persist structured Xrecord metadata (FrameId, SpecCode, Material, CutLengthMm, UnitMassKg)
                var dirVec = m.Axis switch
                {
                    ExtrudeAxis.Y => Vector3d.YAxis,
                    ExtrudeAxis.Z => Vector3d.ZAxis,
                    _ => Vector3d.XAxis
                };

                MechanicalMetadataService.WritePartMeta(db, tr, id, new MechanicalPartMeta
                {
                    Category = "FrameMember",
                    Spec = m.SpecCode,
                    Material = m.Material,
                    ParentId = m.FrameId,
                    LengthMm = m.CutLengthMm,
                    SectionSizeMm = Math.Max(m.SectionWidthMm, m.SectionHeightMm),
                    UnitMassKg = m.UnitMassKg,
                    AxisOriginX = startPt.X,
                    AxisOriginY = startPt.Y,
                    AxisOriginZ = startPt.Z,
                    AxisDirX = dirVec.X,
                    AxisDirY = dirVec.Y,
                    AxisDirZ = dirVec.Z
                });

                ids.Add(id);
            }

            // 3. Optional Top Plate
            if (plan.IncludeTopPlate)
            {
                var plate = CadSolidPrimitives.MakeBox(plan.OverallL, plan.OverallW, 12.0,
                    new Point3d(origin.X + plan.OverallL * 0.5, origin.Y + plan.OverallW * 0.5, origin.Z + plan.OverallH + 6.0));
                var plateId = CadSolidPrimitives.SavePart(
                    db, tr, plate, FrameLayer, 9,
                    "MachineTablePlate",
                    $"Mặt bàn {plan.OverallL:F0}x{plan.OverallW:F0}x12",
                    plan, frameTag);

                double plateMass = Math.Round((plan.OverallL / 1000.0) * (plan.OverallW / 1000.0) * 0.012 * 7850.0, 2);
                MechanicalMetadataService.WritePartMeta(db, tr, plateId, new MechanicalPartMeta
                {
                    Category = "Plate",
                    Spec = $"Tấm mặt bàn {plan.OverallL:F0}x{plan.OverallW:F0}x12",
                    Material = "Thép SS400",
                    ParentId = plan.FrameId,
                    LengthMm = plan.OverallL,
                    SectionSizeMm = plan.OverallW,
                    UnitMassKg = plateMass
                });
                ids.Add(plateId);
            }

            return ids;
        }

        private static void ApplyMiter45Cuts(Solid3d solid, Point3d startPt, double len, ExtrudeAxis axis)
        {
            try
            {
                if (axis == ExtrudeAxis.X)
                {
                    var pStart = new Plane(startPt, new Vector3d(-1, 1, 0).GetNormal());
                    solid.Slice(pStart, false);
                    var pEnd = new Plane(new Point3d(startPt.X + len, startPt.Y, startPt.Z), new Vector3d(1, 1, 0).GetNormal());
                    solid.Slice(pEnd, false);
                }
                else if (axis == ExtrudeAxis.Y)
                {
                    var pStart = new Plane(startPt, new Vector3d(1, -1, 0).GetNormal());
                    solid.Slice(pStart, false);
                    var pEnd = new Plane(new Point3d(startPt.X, startPt.Y + len, startPt.Z), new Vector3d(1, 1, 0).GetNormal());
                    solid.Slice(pEnd, false);
                }
            }
            catch
            {
                // Keep uncut solid if slice plane fails
            }
        }
    }
}
