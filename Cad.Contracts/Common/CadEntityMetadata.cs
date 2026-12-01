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
}
