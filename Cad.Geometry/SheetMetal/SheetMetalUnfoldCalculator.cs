using System;
using Cad.Contracts.SheetMetal;

namespace Cad.Geometry.SheetMetal
{
    public static class SheetMetalUnfoldCalculator
    {
        public static UnfoldMetrics Calculate(BendParameter param)
        {
            double t = param.Thickness;
            double r = param.BendRadius;
            double angleRad = param.BendAngleDeg * Math.PI / 180.0;
            double k = param.KFactor;

            // DIN 6935 Bend Allowance: BA = (pi/180) * (R + K * T) * Angle
            double bendAllowance = angleRad * (r + k * t);

            // Outside Setback: OSSB = (R + T) * tan(Angle / 2)
            double setback = (r + t) * Math.Tan(angleRad * 0.5);

            // Bend Deduction: BD = 2 * OSSB - BA
            double bendDeduction = (2.0 * setback) - bendAllowance;

            // Total Developed Flat Blank Length: L_flat = Flange1_outside + Flange2_outside - BD
            double developedLength = param.Flange1Length + param.Flange2Length - bendDeduction;
            double bendLineOffset = param.Flange1Length - setback + (bendAllowance * 0.5);

            return new UnfoldMetrics
            {
                BendAllowance = bendAllowance,
                Setback = setback,
                BendDeduction = bendDeduction,
                DevelopedLength = developedLength,
                BendLineOffset = bendLineOffset,
                Width = param.Width
            };
        }
    }
}
