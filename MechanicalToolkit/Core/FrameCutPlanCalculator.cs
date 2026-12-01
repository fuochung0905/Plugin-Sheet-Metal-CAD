using System;
using System.Collections.Generic;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public enum FrameJointStyle
    {
        Miter45,
        ButtTrim
    }

    public sealed class FrameProfileSpec
    {
        public string SpecCode { get; init; } = string.Empty;
        public string Material { get; init; } = string.Empty;
        public bool IsAluminum { get; init; }
        public AluminumProfileSeries AluSeries { get; init; } = AluminumProfileSeries.Profile4040;
        public double WidthMm { get; init; }
        public double HeightMm { get; init; }
        public double WallMm { get; init; }
        public double UnitWeightKgPerM { get; init; }
    }

    public sealed class FrameMemberPlan
    {
        public string FrameId { get; init; } = string.Empty;
        public string Role { get; init; } = string.Empty;
        public string SpecCode { get; init; } = string.Empty;
        public string Material { get; init; } = string.Empty;
        public bool IsAluminum { get; init; }
        public AluminumProfileSeries AluSeries { get; init; }
        public double SectionWidthMm { get; init; }
        public double SectionHeightMm { get; init; }
        public double CutLengthMm { get; init; }
        public int Qty { get; init; } = 1;
        public double UnitMassKg { get; init; }
        public double OriginX { get; init; }
        public double OriginY { get; init; }
        public double OriginZ { get; init; }
        public ExtrudeAxis Axis { get; init; }
        public FrameJointStyle JointStyle { get; init; }
    }

    public sealed class FrameCutPlan
    {
        public string FrameId { get; init; } = Guid.NewGuid().ToString("N");
        public FrameProfileSpec Profile { get; init; } = new();
        public FrameJointStyle JointStyle { get; init; }
        public double GapMm { get; init; }
        public bool IncludeFeet { get; init; }
        public bool IncludeTopPlate { get; init; }
        public double FootHeightMm { get; init; }
        public double OverallL { get; init; }
        public double OverallW { get; init; }
        public double OverallH { get; init; }
        public List<FrameMemberPlan> Members { get; } = new();
    }

    /// <summary>
    /// Pure calculation layer for parametric machine frames (cut lengths, miter 45° vs butt-trim + gap, unit weights).
    /// Completely decoupled from AutoCAD Database/Entity creation.
    /// </summary>
    public static class FrameCutPlanCalculator
    {
        public static readonly Dictionary<string, FrameProfileSpec> Catalog = new(StringComparer.OrdinalIgnoreCase)
        {
            { "Nhôm 2020", new FrameProfileSpec { SpecCode = "ALU-2020", Material = "Nhôm 6063-T5", IsAluminum = true, AluSeries = AluminumProfileSeries.Profile2020, WidthMm = 20, HeightMm = 20, WallMm = 1.8, UnitWeightKgPerM = 0.52 } },
            { "Nhôm 3030", new FrameProfileSpec { SpecCode = "ALU-3030", Material = "Nhôm 6063-T5", IsAluminum = true, AluSeries = AluminumProfileSeries.Profile3030, WidthMm = 30, HeightMm = 30, WallMm = 2.0, UnitWeightKgPerM = 0.96 } },
            { "Nhôm 4040", new FrameProfileSpec { SpecCode = "ALU-4040", Material = "Nhôm 6063-T5", IsAluminum = true, AluSeries = AluminumProfileSeries.Profile4040, WidthMm = 40, HeightMm = 40, WallMm = 2.2, UnitWeightKgPerM = 1.65 } },
            { "Nhôm 4080", new FrameProfileSpec { SpecCode = "ALU-4080", Material = "Nhôm 6063-T5", IsAluminum = true, AluSeries = AluminumProfileSeries.Profile4080, WidthMm = 40, HeightMm = 80, WallMm = 2.5, UnitWeightKgPerM = 3.15 } },
            { "Thép hộp SHS 40x40x2.5", new FrameProfileSpec { SpecCode = "SHS 40x40x2.5", Material = "Thép SS400", IsAluminum = false, WidthMm = 40, HeightMm = 40, WallMm = 2.5, UnitWeightKgPerM = 2.87 } },
            { "Thép hộp SHS 50x50x3", new FrameProfileSpec { SpecCode = "SHS 50x50x3", Material = "Thép SS400", IsAluminum = false, WidthMm = 50, HeightMm = 50, WallMm = 3.0, UnitWeightKgPerM = 4.35 } },
            { "Thép hộp RHS 80x40x3", new FrameProfileSpec { SpecCode = "RHS 80x40x3", Material = "Thép SS400", IsAluminum = false, WidthMm = 40, HeightMm = 80, WallMm = 3.0, UnitWeightKgPerM = 5.30 } },
            { "Thép hộp RHS 100x50x4", new FrameProfileSpec { SpecCode = "RHS 100x50x4", Material = "Thép SS400", IsAluminum = false, WidthMm = 50, HeightMm = 100, WallMm = 4.0, UnitWeightKgPerM = 8.75 } }
        };

        public static FrameCutPlan CalculatePlan(
            double L,
            double W,
            double H,
            string profileKey,
            FrameJointStyle jointStyle,
            double gapMm,
            bool includeFeet,
            bool includeTopPlate,
            double originX = 0,
            double originY = 0,
            double originZ = 0)
        {
            if (!Catalog.TryGetValue(profileKey, out var profile))
            {
                profile = Catalog["Nhôm 4040"];
            }

            double secW = profile.WidthMm;
            double secH = profile.HeightMm;
            double footH = includeFeet ? 80.0 : 0.0;
            double legCutLen = Math.Max(80.0, H - footH);

            double spanX = Math.Max(secW * 2.0, L - secW);
            double spanY = Math.Max(secW * 2.0, W - secW);

            // Cut length calculation based on Joint Style:
            // - Miter 45°: outer-to-outer length (L, W)
            // - Butt/Trim: subtracted by 2 * sectionWidth + 2 * gapMm
            double cutLenX = jointStyle == FrameJointStyle.Miter45
                ? Math.Max(50.0, L)
                : Math.Max(50.0, L - 2.0 * secW - 2.0 * gapMm);

            double cutLenY = jointStyle == FrameJointStyle.Miter45
                ? Math.Max(50.0, W)
                : Math.Max(50.0, W - 2.0 * secW - 2.0 * gapMm);

            var plan = new FrameCutPlan
            {
                Profile = profile,
                JointStyle = jointStyle,
                GapMm = gapMm,
                IncludeFeet = includeFeet,
                IncludeTopPlate = includeTopPlate,
                FootHeightMm = footH,
                OverallL = L,
                OverallW = W,
                OverallH = H
            };

            // 1. 4 Vertical Legs (Z axis)
            double[,] legOffsets =
            {
                { secW * 0.5, secW * 0.5 },
                { secW * 0.5 + spanX, secW * 0.5 },
                { secW * 0.5, secW * 0.5 + spanY },
                { secW * 0.5 + spanX, secW * 0.5 + spanY }
            };

            for (int i = 0; i < 4; i++)
            {
                AddMember(plan, "Cột đứng", legOffsets[i, 0], legOffsets[i, 1], footH, legCutLen, ExtrudeAxis.Z, originX, originY, originZ);
            }

            // 2. 4 Longitudinal Beams (X axis: Top & Bottom)
            double[] zLevels = { footH + secH * 2.0, footH + legCutLen - secH * 0.5 };
            double[] yCoords = { secW * 0.5, secW * 0.5 + spanY };
            double startX = jointStyle == FrameJointStyle.Miter45 ? 0.0 : secW + gapMm;

            foreach (double z in zLevels)
            {
                foreach (double y in yCoords)
                {
                    AddMember(plan, "Thanh dọc X", startX, y, z, cutLenX, ExtrudeAxis.X, originX, originY, originZ);
                }
            }

            // 3. 4 Transverse Beams (Y axis: Top & Bottom)
            double[] xCoords = { secW * 0.5, secW * 0.5 + spanX };
            double startY = jointStyle == FrameJointStyle.Miter45 ? 0.0 : secW + gapMm;

            foreach (double z in zLevels)
            {
                foreach (double x in xCoords)
                {
                    AddMember(plan, "Thanh ngang Y", x, startY, z, cutLenY, ExtrudeAxis.Y, originX, originY, originZ);
                }
            }

            return plan;
        }

        private static void AddMember(
            FrameCutPlan plan,
            string role,
            double localX,
            double localY,
            double localZ,
            double cutLengthMm,
            ExtrudeAxis axis,
            double originX,
            double originY,
            double originZ)
        {
            double massKg = Math.Round((cutLengthMm / 1000.0) * plan.Profile.UnitWeightKgPerM, 3);
            plan.Members.Add(new FrameMemberPlan
            {
                FrameId = plan.FrameId,
                Role = role,
                SpecCode = plan.Profile.SpecCode,
                Material = plan.Profile.Material,
                IsAluminum = plan.Profile.IsAluminum,
                AluSeries = plan.Profile.AluSeries,
                SectionWidthMm = plan.Profile.WidthMm,
                SectionHeightMm = plan.Profile.HeightMm,
                CutLengthMm = Math.Round(cutLengthMm, 1),
                Qty = 1,
                UnitMassKg = massKg,
                OriginX = originX + localX,
                OriginY = originY + localY,
                OriginZ = originZ + localZ,
                Axis = axis,
                JointStyle = plan.JointStyle
            });
        }
    }
}
