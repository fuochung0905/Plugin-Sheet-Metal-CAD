namespace Cad.Contracts.PressureVessel
{
    public enum VesselType
    {
        Horizontal,
        Vertical,
        Silo
    }

    public enum HeadType
    {
        Ellipsoidal21,
        Torispherical,
        Hemispherical,
        ConicalHopper
    }

    public class VesselInputParams
    {
        public VesselType Type { get; set; } = VesselType.Horizontal;
        public HeadType Head { get; set; } = HeadType.Ellipsoidal21;

        public double TargetVolumeM3 { get; set; } = 20.0;
        public double InnerDiameter { get; set; } = 2000.0;
        public double ShellLength { get; set; } = 6000.0;
        public double DesignPressureBar { get; set; } = 10.0;
        public double DesignTempC { get; set; } = 50.0;
        public double AllowableStressMPa { get; set; } = 138.0;
        public double JointEfficiency { get; set; } = 0.85;
        public double CorrosionAllowance { get; set; } = 2.0;
        public double SteelDensity { get; set; } = 7850.0;

        public bool HasManhole { get; set; } = true;
        public int ProcessNozzleCount { get; set; } = 4;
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
}
