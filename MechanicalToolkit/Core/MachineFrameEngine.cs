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
            Database db, Transaction tr, FrameCutPlan plan, Point3d origin,
            string rebuildJson = "", string? reuseAssemblyId = null, IReadOnlyDictionary<int, string>? reusePartIds = null)
        {
            var ids = new List<ObjectId>();
            string frameTag = $"FRAME_{plan.FrameId[..6]}";
            // Mã cụm khung: mọi thanh/chân/tấm cùng AssemblyId để BOM, tối ưu cắt, cây cấu kiện gom đúng
            string assemblyId = string.IsNullOrEmpty(reuseAssemblyId) ? $"FRM-{plan.FrameId[..12]}" : reuseAssemblyId;
            void StampRebuild(MechanicalPartMeta partMeta, int rebuildIndex)
            {
                partMeta.RebuildJson = rebuildJson;
                partMeta.RebuildIndex = rebuildIndex;
                if (reusePartIds != null && reusePartIds.TryGetValue(rebuildIndex, out var existingPartId))
                    partMeta.PartId = existingPartId;
            }
            int memberIndex = 0;
            var legMetas = new List<(FrameMemberPlan Plan, MechanicalPartMeta Meta)>();

            // 1. Các thanh theo phương án cắt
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

                    if (m.MiterStart.HasValue) ApplyMiterCut(box, m.MiterStart.Value, startPt.Z);
                    if (m.MiterEnd.HasValue) ApplyMiterCut(box, m.MiterEnd.Value, startPt.Z);

                    id = CadSolidPrimitives.SavePart(
                        db, tr, box, FrameLayer, 3,
                        "FrameMember",
                        $"{m.SpecCode} L={m.CutLengthMm:F0}",
                        m, frameTag);
                }

                var dirVec = m.Axis switch
                {
                    ExtrudeAxis.Y => Vector3d.YAxis,
                    ExtrudeAxis.Z => Vector3d.ZAxis,
                    _ => Vector3d.XAxis
                };

                var meta = MechanicalMetadataService.CreateMeta("FrameMember", m.SpecCode, m.Material,
                    ownAssemblyId: assemblyId, module: MechModule.Frame, role: PartRole.Member,
                    standard: m.IsAluminum ? "Nhôm định hình hệ EU" : "EN 10219");
                meta.LengthMm = m.CutLengthMm;
                meta.CutLengthMm = m.CutLengthMm;
                meta.EndCuts = m.EndCuts;
                StampRebuild(meta, memberIndex++);
                meta.SectionSizeMm = Math.Max(m.SectionWidthMm, m.SectionHeightMm);
                meta.UnitMassKg = m.UnitMassKg;
                meta.AxisOriginX = startPt.X;
                meta.AxisOriginY = startPt.Y;
                meta.AxisOriginZ = startPt.Z;
                meta.AxisDirX = dirVec.X;
                meta.AxisDirY = dirVec.Y;
                meta.AxisDirZ = dirVec.Z;
                MechanicalMetadataService.WritePartMeta(db, tr, id, meta);
                if (m.Axis == ExtrudeAxis.Z) legMetas.Add((m, meta));

                ids.Add(id);
            }

            // 2. Chân tăng chỉnh dưới mỗi cột (cấu kiện con của cột)
            if (plan.IncludeFeet)
            {
                foreach (var (leg, legMeta) in legMetas)
                {
                    double pad = Math.Round(Math.Min(leg.SectionWidthMm, leg.SectionHeightMm) * 1.8);
                    var footId = GenerateMachineFoot(db, tr, new MachineFootParams
                    {
                        PadDiameter = pad,
                        PadHeight = 18.0,
                        StemLength = Math.Max(20.0, plan.FootHeightMm - 26.0),
                        PlateSize = Math.Max(leg.SectionWidthMm, leg.SectionHeightMm) * 1.4
                    }, new Point3d(leg.OriginX, leg.OriginY, origin.Z), frameTag);

                    var footMeta = MechanicalMetadataService.CreateMeta("FrameFoot", $"Chân tăng chỉnh D{pad:F0}", "Thép mạ / Cao su",
                        parent: legMeta, role: PartRole.Purchased);
                    footMeta.LengthMm = plan.FootHeightMm;
                    footMeta.UnitMassKg = 0.45;
                    footMeta.AxisOriginX = leg.OriginX;
                    footMeta.AxisOriginY = leg.OriginY;
                    footMeta.AxisOriginZ = origin.Z;
                    footMeta.AxisDirX = 0; footMeta.AxisDirY = 0; footMeta.AxisDirZ = 1;
                    StampRebuild(footMeta, 1000 + legMetas.IndexOf((leg, legMeta)));
                    MechanicalMetadataService.WritePartMeta(db, tr, footId, footMeta);
                    ids.Add(footId);
                }
            }

            // 3. Tấm mặt bàn (tùy chọn)
            if (plan.IncludeTopPlate)
            {
                const double t = 12.0;
                var plate = CadSolidPrimitives.MakeBox(plan.OverallL, plan.OverallW, t,
                    new Point3d(origin.X + plan.OverallL * 0.5, origin.Y + plan.OverallW * 0.5, origin.Z + plan.OverallH + t / 2));
                var plateId = CadSolidPrimitives.SavePart(
                    db, tr, plate, FrameLayer, 9,
                    "MachineTablePlate",
                    $"Mặt bàn {plan.OverallL:F0}x{plan.OverallW:F0}x{t:F0}",
                    plan, frameTag);

                var plateMeta = MechanicalMetadataService.CreateMeta("Plate", $"Tấm {plan.OverallL:F0}x{plan.OverallW:F0}x{t:F0}", "Thép SS400",
                    ownAssemblyId: assemblyId, module: MechModule.Frame, role: PartRole.Fabricated);
                plateMeta.LengthMm = plan.OverallL;
                plateMeta.SectionSizeMm = plan.OverallW;
                plateMeta.UnitMassKg = Math.Round(plan.OverallL / 1000.0 * (plan.OverallW / 1000.0) * (t / 1000.0) * 7850.0, 2);
                StampRebuild(plateMeta, 2000);
                MechanicalMetadataService.WritePartMeta(db, tr, plateId, plateMeta);
                ids.Add(plateId);
            }

            return ids;
        }

        /// <summary>
        /// Cắt vát theo đường cắt trên mặt bằng: mặt phẳng đứng chứa đường cắt,
        /// giữ lại nửa chứa thân thanh (pháp tuyến hướng về tâm thanh).
        /// </summary>
        private static void ApplyMiterCut(Solid3d solid, CutLine2d cut, double z)
        {
            try
            {
                var a = new Point3d(cut.Ax, cut.Ay, z);
                var dir = new Vector3d(cut.Bx - cut.Ax, cut.By - cut.Ay, 0);
                if (dir.Length < 1e-6) return;
                var normal = dir.GetNormal().CrossProduct(Vector3d.ZAxis).GetNormal();

                var ext = solid.GeometricExtents;
                var center = new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2, z);
                if ((center - a).DotProduct(normal) < 0) normal = normal.Negate();

                // Lấy cả hai nửa; thân thanh luôn lớn hơn nêm bị vát -> giữ nửa lớn
                // (không phụ thuộc quy ước nửa nào Slice giữ lại).
                using var other = solid.Slice(new Plane(a, normal), true);
                if (other != null && other.MassProperties.Volume > solid.MassProperties.Volume)
                {
                    solid.BooleanOperation(BooleanOperationType.BoolUnite, other);
                    using var wedge = solid.Slice(new Plane(a, normal.Negate()), true);
                    if (wedge != null && wedge.MassProperties.Volume > solid.MassProperties.Volume)
                    {
                        // Cả hai chiều đều cho nửa nhỏ -> khôi phục thanh nguyên
                        solid.BooleanOperation(BooleanOperationType.BoolUnite, wedge);
                    }
                }
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("MachineFrameEngine", swallowedException);
                // Giữ thanh chưa vát nếu mặt cắt lỗi
            }
        }

    }
}
