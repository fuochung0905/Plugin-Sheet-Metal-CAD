using System.Collections.Generic;

namespace Cad.Contracts.Mechanical
{
    public enum HoleType
    {
        StandardThrough,
        StandardBlind,
        Counterbore,
        Countersink,
        Tapped
    }

    public class HoleParameters
    {
        public HoleType Type { get; set; } = HoleType.Counterbore;
        public double Diameter { get; set; } = 12.0;
        public double Depth { get; set; } = 30.0;
        public double CboreDiameter { get; set; } = 20.0;
        public double CboreDepth { get; set; } = 10.0;
        public double CsinkAngleDeg { get; set; } = 90.0;
        public bool Is3D { get; set; } = true;
    }

    public enum BoltType
    {
        HexBolt,
        SocketHeadCap,
        StudBolt
    }

    public class BoltParameters
    {
        public BoltType Type { get; set; } = BoltType.HexBolt;
        public string SizeName { get; set; } = "M12";
        public double NominalDiameter { get; set; } = 12.0;
        public double Length { get; set; } = 50.0;
        public double ThreadLength { get; set; } = 30.0;
        public bool IncludeNut { get; set; } = true;
        public bool IncludeWasher { get; set; } = true;
        public bool Is3D { get; set; } = true;
    }

    public class FlangePatternParams
    {
        public double OuterDiameter { get; set; } = 200.0;
        public double InnerDiameter { get; set; } = 100.0;
        public double PCD { get; set; } = 160.0;
        public int HoleCount { get; set; } = 8;
        public double HoleDiameter { get; set; } = 14.0;
        public double StartAngleDeg { get; set; } = 0.0;
        public double Thickness { get; set; } = 20.0;
        public bool HasRaisedFace { get; set; } = true;
        public double RaisedFaceDiameter { get; set; } = 138.0;
        public double RaisedFaceHeight { get; set; } = 2.0;
        public bool Is3D { get; set; } = true;
    }

    public class ShaftSegment
    {
        public double Diameter { get; set; }
        public double Length { get; set; }
        public double Chamfer { get; set; } = 1.0;
    }

    public enum SteelSectionType
    {
        HBeam,
        CChannel,
        AngleL,
        BoxSection
    }

    public class SteelSectionParams
    {
        public SteelSectionType Type { get; set; } = SteelSectionType.HBeam;
        public string StandardName { get; set; } = "H200x200x8x12";
        public double Height { get; set; } = 200.0;
        public double Width { get; set; } = 200.0;
        public double WebThick { get; set; } = 8.0;
        public double FlangeThick { get; set; } = 12.0;
        public double Length { get; set; } = 3000.0;
        public bool Is3D { get; set; } = true;
    }

    public class GussetPlateParams
    {
        public double Width { get; set; } = 300.0;
        public double Height { get; set; } = 250.0;
        public double Thickness { get; set; } = 16.0;
        public double CornerCut { get; set; } = 50.0;
        public int BoltRows { get; set; } = 3;
        public int BoltCols { get; set; } = 2;
        public double HoleDia { get; set; } = 18.0;
        public double SpacingX { get; set; } = 80.0;
        public double SpacingY { get; set; } = 70.0;
        public bool Is3D { get; set; } = true;
    }

    public class PipeStandardSpec
    {
        public string Name { get; set; } = "DN100 (4 inch)";
        public double OD { get; set; } = 114.3;
        public double WallThickness { get; set; } = 6.02;
    }

    public class HoleChartEntry
    {
        public string Tag { get; set; } = "H1";
        public double X { get; set; }
        public double Y { get; set; }
        public double Diameter { get; set; }
    }

    public class QualityReport
    {
        public int TotalInspected { get; set; }
        public int DuplicateCount { get; set; }
        public int OpenProfileCount { get; set; }
        public int ZeroLayerCount { get; set; }
        public List<string> Findings { get; set; } = new();
    }
}
