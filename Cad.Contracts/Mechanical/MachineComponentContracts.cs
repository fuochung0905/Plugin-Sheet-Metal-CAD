using System.Collections.Generic;

namespace Cad.Contracts.Mechanical
{
    // ============================================================
    // 1. KHUNG MÁY (MACHINE FRAME)
    // ============================================================
    public enum AluminumProfileSeries
    {
        Profile2020,
        Profile3030,
        Profile4040,
        Profile4080
    }

    public enum ExtrudeAxis
    {
        X,
        Y,
        Z
    }

    public class AluminumProfileParams
    {
        public AluminumProfileSeries Series { get; set; } = AluminumProfileSeries.Profile4040;
        public double Length { get; set; } = 1000.0;
        public ExtrudeAxis Axis { get; set; } = ExtrudeAxis.Z;
        public bool Is3D { get; set; } = true;
    }

    public class MachineFootParams
    {
        public double PadDiameter { get; set; } = 80.0;
        public double PadHeight { get; set; } = 20.0;
        public double StemDiameter { get; set; } = 16.0;
        public double StemLength { get; set; } = 80.0;
        public double PlateSize { get; set; } = 90.0;
        public bool Is3D { get; set; } = true;
    }

    public class MachineFrameParams
    {
        public double Length { get; set; } = 2000.0;
        public double Width { get; set; } = 800.0;
        public double Height { get; set; } = 850.0;
        public double SectionSize { get; set; } = 40.0;
        public bool UseAluminumProfile { get; set; } = true;
        public bool IncludeTopPlate { get; set; } = false;
        public bool IncludeFeet { get; set; } = true;
    }

    // ============================================================
    // 2. TRUYỀN ĐỘNG (TRANSMISSION)
    // ============================================================
    public class SpurGearParams
    {
        public double Module { get; set; } = 3.0;
        public int TeethCount { get; set; } = 24;
        public double Thickness { get; set; } = 25.0;
        public double BoreDiameter { get; set; } = 25.0;
        public double HubDiameter { get; set; } = 45.0;
        public double HubLength { get; set; } = 15.0;
        public bool Is3D { get; set; } = true;
    }

    public class PulleyBeltParams
    {
        public double Diameter1 { get; set; } = 100.0;
        public double Diameter2 { get; set; } = 160.0;
        public double Width { get; set; } = 36.0;
        public double BoreDiameter { get; set; } = 24.0;
        public double CenterDistance { get; set; } = 350.0;
        public bool CreateBeltPair { get; set; } = true;
        public bool Is3D { get; set; } = true;
    }

    public class SprocketParams
    {
        public double Pitch { get; set; } = 12.7; // ANSI #40 / 08B
        public int TeethCount { get; set; } = 18;
        public double Thickness { get; set; } = 8.0;
        public double BoreDiameter { get; set; } = 25.0;
        public bool Is3D { get; set; } = true;
    }

    public class CouplingParams
    {
        public double OuterDiameter { get; set; } = 65.0;
        public double Length { get; set; } = 90.0;
        public double BoreDiameter { get; set; } = 24.0;
        public bool Is3D { get; set; } = true;
    }

    public class GearboxParams
    {
        public double BodyLength { get; set; } = 180.0;
        public double BodyWidth { get; set; } = 140.0;
        public double BodyHeight { get; set; } = 150.0;
        public double InputShaftDia { get; set; } = 24.0;
        public double OutputShaftDia { get; set; } = 32.0;
        public double Ratio { get; set; } = 20.0;
        public bool Is3D { get; set; } = true;
    }

    // ============================================================
    // 3. DẪN HƯỚNG & CHUYỂN ĐỘNG (LINEAR MOTION & BEARINGS)
    // ============================================================
    public class LinearGuideParams
    {
        public string Series { get; set; } = "HGR20";
        public double RailWidth { get; set; } = 20.0;
        public double RailHeight { get; set; } = 17.5;
        public double RailLength { get; set; } = 1000.0;
        public double BlockLength { get; set; } = 77.5;
        public double BlockWidth { get; set; } = 44.0;
        public int BlockCount { get; set; } = 2;
        public bool Is3D { get; set; } = true;
    }

    public class BallScrewParams
    {
        public string SpecName { get; set; } = "SFU2005";
        public double ScrewDiameter { get; set; } = 20.0;
        public double Lead { get; set; } = 5.0;
        public double Length { get; set; } = 800.0;
        public double NutDiameter { get; set; } = 36.0;
        public double NutFlangeDiameter { get; set; } = 58.0;
        public bool IncludeEndSupports { get; set; } = true;
        public bool Is3D { get; set; } = true;
    }

    public class BearingParams
    {
        public string Designation { get; set; } = "UCP205";
        public bool IsPillowBlock { get; set; } = true;
        public double BoreDiameter { get; set; } = 25.0;
        public double OuterDiameter { get; set; } = 52.0;
        public double Width { get; set; } = 34.0;
        public bool Is3D { get; set; } = true;
    }

    // ============================================================
    // 4. KHÍ NÉN & THỦY LỰC (PNEUMATICS & HYDRAULICS)
    // ============================================================
    public class PneumaticCylinderParams
    {
        public bool IsHydraulic { get; set; } = false;
        public double BoreDiameter { get; set; } = 50.0;
        public double Stroke { get; set; } = 150.0;
        public double RodDiameter { get; set; } = 20.0;
        public double ExtendedRatio { get; set; } = 0.5;
        public bool Is3D { get; set; } = true;
    }

    public class SolenoidValveParams
    {
        public string SpecName { get; set; } = "4V210-08 (5/2)";
        public double BodyLength { get; set; } = 118.0;
        public double BodyWidth { get; set; } = 22.0;
        public double BodyHeight { get; set; } = 35.0;
        public bool DualCoil { get; set; } = false;
        public bool Is3D { get; set; } = true;
    }

    public class FrlUnitParams
    {
        public string SpecName { get; set; } = "AC3010-03";
        public double Width { get; set; } = 120.0;
        public double Height { get; set; } = 190.0;
        public bool IncludeGauge { get; set; } = true;
        public bool Is3D { get; set; } = true;
    }

    // ============================================================
    // 5. ĐỘNG CƠ & ĐIỀU KHIỂN (MOTORS & CONTROL)
    // ============================================================
    public enum MotorType
    {
        AcInduction,
        StepperNema,
        ServoMotor
    }

    public class MotorParams
    {
        public MotorType Type { get; set; } = MotorType.AcInduction;
        public string SpecName { get; set; } = "AC 0.75kW (Frame 80)";
        public double FrameSize { get; set; } = 130.0;
        public double BodyLength { get; set; } = 210.0;
        public double ShaftDiameter { get; set; } = 24.0;
        public double ShaftLength { get; set; } = 50.0;
        public bool Is3D { get; set; } = true;
    }

    public class SensorParams
    {
        public bool IsLimitSwitch { get; set; } = false;
        public string SpecName { get; set; } = "M18 Proximity";
        public double Diameter { get; set; } = 18.0;
        public double Length { get; set; } = 60.0;
        public bool IncludeBracket { get; set; } = true;
        public bool Is3D { get; set; } = true;
    }

    public class ControlModuleParams
    {
        public bool IsPushButtonBox { get; set; } = false;
        public string SpecName { get; set; } = "PLC FX3U-32M";
        public double Width { get; set; } = 150.0;
        public double Height { get; set; } = 90.0;
        public double Depth { get; set; } = 86.0;
        public int ButtonCount { get; set; } = 3;
        public bool Is3D { get; set; } = true;
    }

    // ============================================================
    // 6. CHI TIẾT LẮP GHÉP BỔ SUNG (RETAINING & KEYS)
    // ============================================================
    public class CirclipParams
    {
        public bool IsInternal { get; set; } = false;
        public double NominalDiameter { get; set; } = 25.0;
        public double Thickness { get; set; } = 1.5;
        public bool Is3D { get; set; } = true;
    }

    public class KeyPinParams
    {
        public bool IsDowelPin { get; set; } = false;
        public double WidthOrDiameter { get; set; } = 8.0;
        public double Height { get; set; } = 7.0;
        public double Length { get; set; } = 40.0;
        public bool Is3D { get; set; } = true;
    }

    // ============================================================
    // 7. CỤM MÁY LẮP GHÉP & BOM (MACHINE ASSEMBLY & BOM)
    // ============================================================
    public class ConveyorAssemblyParams
    {
        public double Length { get; set; } = 2400.0;
        public double Width { get; set; } = 600.0;
        public double Height { get; set; } = 800.0;
        public int RollerCount { get; set; } = 8;
        public double RollerDiameter { get; set; } = 60.0;
        public double BeltThickness { get; set; } = 6.0;
    }

    public class MachineBomRow
    {
        public int ItemNo { get; set; }
        public string Module { get; set; } = string.Empty;
        public string ComponentType { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Layer { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public double CutLengthMm { get; set; }
        public double TotalLengthMm { get; set; }
        public double TotalMassKg { get; set; }
    }
}
