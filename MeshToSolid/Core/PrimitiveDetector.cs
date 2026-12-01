using Cad.Contracts.ScanToCad;
using Cad.Geometry.ScanToCad;

namespace MeshToSolid.Core
{
    public static class PrimitiveDetector
    {
        public static PrimitiveExtractionData DetectPrimitives(TriangleMeshData mesh, DetectionSettings settings)
            => PrimitiveDetectionEngine.DetectPrimitives(mesh, settings);
    }
}
