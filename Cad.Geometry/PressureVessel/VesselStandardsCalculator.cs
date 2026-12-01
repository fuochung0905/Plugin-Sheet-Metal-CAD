using System;
using Cad.Contracts.PressureVessel;

namespace Cad.Geometry.PressureVessel
{
    public static class VesselStandardsCalculator
    {
        private static readonly double[] StandardPlateThicknesses =
            { 6.0, 8.0, 10.0, 12.0, 14.0, 16.0, 18.0, 20.0, 22.0, 25.0, 30.0, 35.0, 40.0 };

        public static VesselCalculationResult Calculate(VesselInputParams p)
        {
            var res = new VesselCalculationResult();

            double P = p.DesignPressureBar * 0.1; // Bar -> MPa
            double S = p.AllowableStressMPa;
            double E = p.JointEfficiency;
            double CA = p.CorrosionAllowance;
            double Di = p.InnerDiameter;
            double Ri = Di * 0.5;

            // 1. Shell Thickness ASME Sec VIII Div 1 (UG-27)
            double denom = (S * E) - (0.6 * P);
            if (denom <= 0) denom = 1.0;
            double tShellCalc = (P * Ri) / denom + CA;
            res.RequiredShellThickness = Math.Max(tShellCalc, 4.0);
            res.NominalShellThickness = RoundUpToStandardThickness(res.RequiredShellThickness);

            // 2. Head Thickness ASME Sec VIII Div 1 (UG-32)
            double tHeadCalc;
            switch (p.Head)
            {
                case HeadType.Ellipsoidal21:
                    res.HeadDepth = Di * 0.25;
                    tHeadCalc = (P * Di * 1.0) / (2.0 * S * E - 0.2 * P) + CA;
                    break;
                case HeadType.Hemispherical:
                    res.HeadDepth = Ri;
                    tHeadCalc = (P * Ri) / (2.0 * S * E - 0.2 * P) + CA;
                    break;
                case HeadType.ConicalHopper:
                    double alphaRad = 30.0 * Math.PI / 180.0;
                    res.HeadDepth = Ri / Math.Tan(alphaRad);
                    tHeadCalc = (P * Di) / (2.0 * Math.Cos(alphaRad) * (S * E - 0.6 * P)) + CA;
                    break;
                case HeadType.Torispherical:
                default:
                    res.HeadDepth = Di * 0.194;
                    double M = 1.54;
                    tHeadCalc = (P * Di * M) / (2.0 * S * E - 0.2 * P) + CA;
                    break;
            }

            res.RequiredHeadThickness = Math.Max(tHeadCalc, 4.0);
            res.NominalHeadThickness = RoundUpToStandardThickness(res.RequiredHeadThickness);

            // 3. Length & Volume
            double headVolM3 = 2.0 * (Math.PI / 6.0) * Math.Pow(Di / 1000.0, 2) * (res.HeadDepth / 1000.0);
            double shellCylAreaM2 = Math.PI * Math.Pow(Di / 2000.0, 2);

            if (p.TargetVolumeM3 > 0)
            {
                double requiredShellVol = Math.Max(p.TargetVolumeM3 - headVolM3, 1.0);
                p.ShellLength = (requiredShellVol / shellCylAreaM2) * 1000.0;
            }

            res.OverallLength = p.ShellLength + (2.0 * res.HeadDepth);
            res.ActualVolumeM3 = (shellCylAreaM2 * (p.ShellLength / 1000.0)) + headVolM3;

            // 4. Weight Breakdown
            double meanDia = Di + res.NominalShellThickness;
            double shellPlateAreaM2 = (Math.PI * meanDia * p.ShellLength) * 1e-6;
            res.ShellWeightKg = shellPlateAreaM2 * (res.NominalShellThickness / 1000.0) * p.SteelDensity;

            double blankDia = Di * 1.22;
            double headBlankAreaM2 = Math.PI * Math.Pow(blankDia / 2000.0, 2);
            res.HeadsWeightKg = 2.0 * headBlankAreaM2 * (res.NominalHeadThickness / 1000.0) * p.SteelDensity;

            res.NozzlesWeightKg = (p.HasManhole ? 180.0 : 0.0) + (p.ProcessNozzleCount * 45.0);
            res.SupportsWeightKg = (res.ShellWeightKg + res.HeadsWeightKg) * 0.15;

            res.EmptyWeightKg = res.ShellWeightKg + res.HeadsWeightKg + res.NozzlesWeightKg + res.SupportsWeightKg;
            res.HydroTestWeightKg = res.EmptyWeightKg + (res.ActualVolumeM3 * 1000.0);
            res.OperatingWeightKg = res.EmptyWeightKg + (res.ActualVolumeM3 * 850.0);

            return res;
        }

        private static double RoundUpToStandardThickness(double req)
        {
            foreach (var t in StandardPlateThicknesses)
            {
                if (t >= req) return t;
            }
            return Math.Ceiling(req);
        }
    }
}
