using Cad.Geometry.Mechanical;
using Xunit;

namespace MasterCAD.Tests
{
    public class DesignCalculatorTests
    {
        [Fact]
        public void ConveyorMatchesHandCalculation()
        {
            // 100 kg + 15 kg, μ 0.3, 0.3 m/s, puly Ø100: F = 115·9.81·0.3 = 338.4 N; T = 16.9 N·m; n = 57.3 vòng/phút
            var motor = MotorSizingCalculator.Conveyor(100, 15, 0.3, 0.3, 100, 0, 1.0);
            Assert.Equal(338.4 * 0.05 / 0.85, motor.LoadTorqueNewtonMeters, 1);
            Assert.Equal(57.3, motor.OutputSpeedRpm, 1);
            Assert.Equal(0.25, motor.RecommendedMotorKilowatts);   // 0.16 kW × 1.5 → 0.25 kW chuẩn IEC
            Assert.InRange(motor.SuggestedGearRatio, 24, 25);
        }

        [Fact]
        public void BallScrewVerticalLoadTorque()
        {
            // 50 kg đứng, bước 10: T = 490.5·0.01/(2π·0.9) = 0.867 N·m
            var motor = MotorSizingCalculator.BallScrew(50, 0, 0.01, 10, 20, 800, 250, 0.2, vertical: true);
            Assert.Equal(0.867, motor.LoadTorqueNewtonMeters, 2);
            Assert.Equal(1500, motor.OutputSpeedRpm, 3);
            Assert.Contains(motor.Notes, note => note.Contains("phanh"));
        }

        [Fact]
        public void StandardMotorRounding()
        {
            Assert.Equal(0.37, MotorSizingCalculator.RoundUpToStandardMotor(0.30));
            Assert.Equal(1.1, MotorSizingCalculator.RoundUpToStandardMotor(0.76));
        }

        [Fact]
        public void BearingLifeIso281()
        {
            // 6205, C = 14.8 kN, P = 1500·1.2 = 1800 N, 300 vòng/phút: L10 = (14800/1800)³ = 555.8 triệu vòng → 30 881 h
            var result = BearingLifeCalculator.Check("6205", 1500, 0, 300, 20000);
            Assert.True(result.Passed);
            Assert.Contains(result.Lines, line => line.Label == "L10h" && line.Value.StartsWith("3088"));
            Assert.Equal(1500, BearingLifeCalculator.EquivalentLoad(1500, 100, 7.8, 14));            // Fa/Fr nhỏ → P = Fr
            Assert.True(BearingLifeCalculator.EquivalentLoad(1000, 800, 7.8, 14) > 1000);
            Assert.False(BearingLifeCalculator.Check("9999", 1, 0, 1, 1).Passed);
        }

        [Fact]
        public void BoltTorqueMatchesVdiTable()
        {
            var thread = MechanicalStandardsCatalog.ParseThread("M8")!;
            var bolt = BoltTighteningCalculator.Calculate(thread, "8.8");
            Assert.InRange(bolt.StressAreaSquareMillimeters, 36.4, 36.8);
            Assert.InRange(bolt.PreloadNewtons, 17000, 19500);           // VDI 2230: ~17–19 kN
            Assert.InRange(bolt.TighteningTorqueNewtonMeters, 23, 27);   // bảng thông dụng: 24–25 N·m
            var strongBolt = BoltTighteningCalculator.Calculate(thread, "12.9");
            Assert.True(strongBolt.TighteningTorqueNewtonMeters > bolt.TighteningTorqueNewtonMeters * 1.6);
        }

        [Fact]
        public void ShaftAndKey()
        {
            var shaft = ShaftCalculator.Check(30, 50, 80, 355, 600, 4.0);
            Assert.True(shaft.Passed);
            var thin = ShaftCalculator.Check(12, 50, 80, 355, 600, 0);
            Assert.False(thin.Passed);
            var key = ShaftCalculator.CheckKey(30, 80, 40, false, false);   // then 8×7, t1 4: p = 2·80000/(30·3·32) = 55.6 MPa
            Assert.True(key.Passed);
            Assert.Contains(key.Lines, line => line.Value.StartsWith("55.6"));
        }

        [Fact]
        public void CylinderSizingPicksSmallestStandardBore()
        {
            // 500 N, 5 bar, tỉ số 0.6: cần A ≥ 1667 mm² → Ø50 (1963 mm²)
            var result = PneumaticCylinderCalculator.Size(500, false, 5, 100, 20);
            Assert.Contains(result.Lines, line => line.Value.StartsWith("Ø50"));
            Assert.False(PneumaticCylinderCalculator.Size(1e6, false, 6, 100, 1).Passed);
        }

        [Fact]
        public void FilletWeldCapacity()
        {
            // S235: f_vw = 360/(√3·0.8·1.25) = 207.8 MPa; a4, l 200 (hiệu dụng 192): τ = 20000/768 = 26 MPa
            var result = FilletWeldCalculator.Check(4, 200, 20000, "Thép SS400");
            Assert.True(result.Passed);
            Assert.Contains(result.Lines, line => line.Value.StartsWith("26 MPa (cho phép 208"));
            Assert.False(FilletWeldCalculator.Check(3, 50, 50000, "Thép SS400").Passed);
        }
    }
}
