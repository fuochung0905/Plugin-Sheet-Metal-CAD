using System;

namespace PressureVessel.Core
{
    public enum VesselType
    {
        Horizontal, // Bồn nằm ngang (chân yên ngựa)
        Vertical,   // Bồn đứng (chân cột / váy đỡ)
        Silo        // Silo đáy côn
    }

    public enum HeadType
    {
        Ellipsoidal21,   // Chỏm cầu Elip 2:1
        Torispherical,   // Chỏm cầu Klöpper
        Hemispherical,   // Chỏm bán cầu
        ConicalHopper    // Đáy côn xả (Silo)
    }

    public class VesselInputParams
    {
        public VesselType Type { get; set; } = VesselType.Horizontal;
        public HeadType Head { get; set; } = HeadType.Ellipsoidal21;

        public double TargetVolumeM3 { get; set; } = 20.0;     // m3
        public double InnerDiameter { get; set; } = 2000.0;     // mm (Di)
        public double ShellLength { get; set; } = 6000.0;       // mm (L)
        public double DesignPressureBar { get; set; } = 10.0;   // Bar (1.0 MPa)
        public double DesignTempC { get; set; } = 50.0;         // C
        public double AllowableStressMPa { get; set; } = 138.0; // MPa (e.g., SA-516 Gr.70 or SS400)
        public double JointEfficiency { get; set; } = 0.85;     // E (Spot RT = 0.85, Full RT = 1.0)
        public double CorrosionAllowance { get; set; } = 2.0;   // mm (CA)
        public double SteelDensity { get; set; } = 7850.0;      // kg/m3

        // Nozzles Configuration
        public bool HasManhole { get; set; } = true;            // DN500 (20 inch)
        public int ProcessNozzleCount { get; set; } = 4;        // N1 (Inlet), N2 (Outlet), N3 (Vent), N4 (Drain)
    }

    public class VesselCalculationResult
    {
        public double ActualVolumeM3 { get; set; }
        public double RequiredShellThickness { get; set; }
        public double NominalShellThickness { get; set; }
        public double RequiredHeadThickness { get; set; }
        public double NominalHeadThickness { get; set; }
        public double HeadDepth { get; set; }
        public double OverallLength { get; set; }

        public double ShellWeightKg { get; set; }
        public double HeadsWeightKg { get; set; }
        public double NozzlesWeightKg { get; set; }
        public double SupportsWeightKg { get; set; }

        public double EmptyWeightKg { get; set; }
        public double HydroTestWeightKg { get; set; }
        public double OperatingWeightKg { get; set; }
    }

    public static class VesselStandards
    {
        private static readonly double[] StandardPlateThicknesses = new[] { 6.0, 8.0, 10.0, 12.0, 14.0, 16.0, 18.0, 20.0, 22.0, 25.0, 30.0, 35.0, 40.0 };

        public static VesselCalculationResult CalculateVessel(VesselInputParams p)
        {
            var res = new VesselCalculationResult();

            // Convert pressure from Bar to MPa: 1 Bar = 0.1 MPa
            double P = p.DesignPressureBar * 0.1;
            double S = p.AllowableStressMPa;
            double E = p.JointEfficiency;
            double CA = p.CorrosionAllowance;
            double Di = p.InnerDiameter;
            double Ri = Di * 0.5;

            // 1. Shell Thickness ASME Sec VIII Div 1 (UG-27)
            // t = (P * Ri) / (S * E - 0.6 * P) + CA
            double denom = (S * E) - (0.6 * P);
            if (denom <= 0) denom = 1.0;
            double t_shell_calc = (P * Ri) / denom + CA;
            res.RequiredShellThickness = Math.Max(t_shell_calc, 4.0);
            res.NominalShellThickness = RoundUpToStandardThickness(res.RequiredShellThickness);

            // 2. Head Thickness ASME Sec VIII Div 1 (UG-32)
            double t_head_calc;
            switch (p.Head)
            {
                case HeadType.Ellipsoidal21:
                    // 2:1 Ellipsoidal Head: K = 1.0, depth = Di / 4
                    res.HeadDepth = Di * 0.25;
                    t_head_calc = (P * Di * 1.0) / (2.0 * S * E - 0.2 * P) + CA;
                    break;
                case HeadType.Hemispherical:
                    res.HeadDepth = Ri;
                    t_head_calc = (P * Ri) / (2.0 * S * E - 0.2 * P) + CA;
                    break;
                case HeadType.ConicalHopper:
                    // 60-degree included cone (half apex angle = 30 deg)
                    double alphaRad = 30.0 * Math.PI / 180.0;
                    res.HeadDepth = (Ri / Math.Tan(alphaRad));
                    t_head_calc = (P * Di) / (2.0 * Math.Cos(alphaRad) * (S * E - 0.6 * P)) + CA;
                    break;
                case HeadType.Torispherical:
                default:
                    // Klöpper: Crown R = Di, Knuckle r = 0.1 Di, M = 1.54
                    res.HeadDepth = Di * 0.194;
                    double M = 1.54;
                    t_head_calc = (P * Di * M) / (2.0 * S * E - 0.2 * P) + CA;
                    break;
            }

            res.RequiredHeadThickness = Math.Max(t_head_calc, 4.0);
            res.NominalHeadThickness = RoundUpToStandardThickness(res.RequiredHeadThickness);

            // 3. Length & Volume
            // If target volume specified and ShellLength not locked, adjust length
            double headVolM3 = 2.0 * (Math.PI / 6.0) * Math.Pow(Di / 1000.0, 2) * (res.HeadDepth / 1000.0);
            double shellCylAreaM2 = Math.PI * Math.Pow(Di / 2000.0, 2);

            if (p.TargetVolumeM3 > 0)
            {
                double requiredShellVol = Math.Max(p.TargetVolumeM3 - headVolM3, 1.0);
                p.ShellLength = (requiredShellVol / shellCylAreaM2) * 1000.0; // mm
            }

            res.OverallLength = p.ShellLength + (2.0 * res.HeadDepth);
            res.ActualVolumeM3 = (shellCylAreaM2 * (p.ShellLength / 1000.0)) + headVolM3;

            // 4. Weight Breakdown
            // Shell plate weight: pi * (Di + t) * L * t * density
            double meanDia = Di + res.NominalShellThickness;
            double shellPlateAreaM2 = (Math.PI * meanDia * p.ShellLength) * 1e-6;
            res.ShellWeightKg = shellPlateAreaM2 * (res.NominalShellThickness / 1000.0) * p.SteelDensity;

            // Heads weight (Blank diameter ~ 1.22 * Di for 2:1 ellipsoidal head)
            double blankDia = Di * 1.22;
            double headBlankAreaM2 = Math.PI * Math.Pow(blankDia / 2000.0, 2);
            res.HeadsWeightKg = 2.0 * headBlankAreaM2 * (res.NominalHeadThickness / 1000.0) * p.SteelDensity;

            // Nozzles & Flanges weight estimation
            res.NozzlesWeightKg = (p.HasManhole ? 180.0 : 0.0) + (p.ProcessNozzleCount * 45.0);

            // Supports weight (Saddles or Legs)
            res.SupportsWeightKg = (res.ShellWeightKg + res.HeadsWeightKg) * 0.15; // ~15% of vessel body

            // Totals
            res.EmptyWeightKg = res.ShellWeightKg + res.HeadsWeightKg + res.NozzlesWeightKg + res.SupportsWeightKg;
            res.HydroTestWeightKg = res.EmptyWeightKg + (res.ActualVolumeM3 * 1000.0); // Water density = 1000 kg/m3
            res.OperatingWeightKg = res.EmptyWeightKg + (res.ActualVolumeM3 * 850.0);  // e.g. Oil/chemical density = 850 kg/m3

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
