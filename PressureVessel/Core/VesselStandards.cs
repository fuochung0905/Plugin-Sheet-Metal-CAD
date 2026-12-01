using Cad.Contracts.PressureVessel;
using Cad.Geometry.PressureVessel;

namespace PressureVessel.Core
{
    public static class VesselStandards
    {
        public static VesselCalculationResult CalculateVessel(VesselInputParams p)
            => VesselStandardsCalculator.Calculate(p);
    }
}
