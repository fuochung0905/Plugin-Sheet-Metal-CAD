using System;

namespace Cad.Contracts.Common
{
    public enum CadModuleKind
    {
        SheetMetal,
        Mechanical,
        ScanToCad,
        PressureVessel
    }

    /// <summary>
    /// Serializable metadata stored in AutoCAD ExtensionDictionary (Xrecord)
    /// so Project Browser and event handlers can restore domain context directly from DWG.
    /// </summary>
    public sealed class CadEntityMetadata
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public CadModuleKind Module { get; set; }
        public string EntityType { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Layer { get; set; } = string.Empty;
        public string GroupTag { get; set; } = string.Empty;
        public string ParametersJson { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Context-aware mechanical metadata persisted alongside Xrecord for seamless
    /// parent-child snapping, spec inheritance, axis alignment, and aggregated BOM.
    /// </summary>
    public sealed class MechanicalPartMeta
    {
        public string PartId { get; set; } = Guid.NewGuid().ToString("N");
        public string Category { get; set; } = string.Empty;      // Shaft, Rail, BallScrew, Flange, Plate, Pipe, FrameMember, Bearing, Fastener, Assembly...
        public string Spec { get; set; } = string.Empty;          // e.g. HGR20, SFU2005, DN50 SCH40, 4040, SHS 100x100x4
        public string Material { get; set; } = "Tiêu chuẩn";      // e.g. Nhôm 6063-T5, Thép SS400, Thép 45#, Inox 304
        public string ParentId { get; set; } = string.Empty;      // PartId of parent component if attached

        public double DiameterMm { get; set; }
        public double SectionSizeMm { get; set; }
        public double LengthMm { get; set; }
        public double UnitMassKg { get; set; }

        public double AxisOriginX { get; set; }
        public double AxisOriginY { get; set; }
        public double AxisOriginZ { get; set; }

        public double AxisDirX { get; set; } = 1.0;
        public double AxisDirY { get; set; }
        public double AxisDirZ { get; set; }
    }
}
