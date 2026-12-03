using System;
using System.Collections.Generic;
using System.Linq;

namespace Cad.Geometry.Mechanical
{
    /// <summary>Kết quả chung của một bộ tính: các dòng kết quả, kết luận đạt/không, ghi chú.</summary>
    public sealed class DesignCheckResult
    {
        public string Title { get; init; } = string.Empty;
        public List<(string Label, string Value)> Lines { get; } = new();
        public List<string> Notes { get; } = new();
        public bool Passed { get; set; } = true;
        public void Add(string label, string value) => Lines.Add((label, value));
    }

    // =====================================================================
    // 1. CHỌN ĐỘNG CƠ: băng tải, vít me bi, bàn xoay
    // =====================================================================
    public sealed class MotorSizingResult
    {
        /// <summary>Mô-men tại trục tải (sau hộp số), N·m.</summary>
        public double LoadTorqueNewtonMeters { get; init; }
        public double AccelerationTorqueNewtonMeters { get; init; }
        public double PeakTorqueNewtonMeters => LoadTorqueNewtonMeters + AccelerationTorqueNewtonMeters;
        /// <summary>Tốc độ trục tải, vòng/phút.</summary>
        public double OutputSpeedRpm { get; init; }
        /// <summary>Công suất cần (đã chia hiệu suất), kW.</summary>
        public double RequiredPowerKilowatts { get; init; }
        /// <summary>Công suất động cơ đề xuất (nhân hệ số dịch vụ, làm tròn lên dãy chuẩn IEC), kW.</summary>
        public double RecommendedMotorKilowatts { get; init; }
        /// <summary>Tỉ số truyền đề xuất với động cơ 4 cực ~1400 vòng/phút (0 = truyền động trực tiếp/servo).</summary>
        public double SuggestedGearRatio { get; init; }
        public List<string> Notes { get; } = new();
    }

    public static class MotorSizingCalculator
    {
        private const double Gravity = 9.81;
        public static readonly double[] StandardMotorKilowatts = { 0.06, 0.09, 0.12, 0.18, 0.25, 0.37, 0.55, 0.75, 1.1, 1.5, 2.2, 3, 4, 5.5, 7.5, 11, 15, 18.5, 22, 30, 37, 45, 55, 75 };

        public static double RoundUpToStandardMotor(double kilowatts) =>
            StandardMotorKilowatts.FirstOrDefault(standard => standard >= kilowatts - 1e-9) is double found && found > 0 ? found : Math.Ceiling(kilowatts);

        /// <summary>Băng tải: tải trên băng + khối lượng băng, ma sát băng–mặt trượt, góc nghiêng.</summary>
        /// <param name="frictionCoefficient">0.25–0.35 băng trượt trên tấm; 0.03–0.05 băng chạy trên con lăn.</param>
        public static MotorSizingResult Conveyor(double loadMassKg, double beltMassKg, double frictionCoefficient, double speedMetersPerSecond,
            double pulleyDiameterMillimeters, double inclineDegrees, double accelerationTimeSeconds, double drivetrainEfficiency = 0.85, double serviceFactor = 1.5)
        {
            double movingMass = loadMassKg + beltMassKg;
            double inclineRadians = inclineDegrees * Math.PI / 180;
            double resistanceForce = movingMass * Gravity * (frictionCoefficient * Math.Cos(inclineRadians) + Math.Sin(inclineRadians));
            double pulleyRadiusMeters = pulleyDiameterMillimeters / 2000.0;
            double loadTorque = resistanceForce * pulleyRadiusMeters;
            double outputSpeedRpm = speedMetersPerSecond * 60 / (Math.PI * pulleyDiameterMillimeters / 1000.0);
            double accelerationForce = movingMass * speedMetersPerSecond / Math.Max(0.05, accelerationTimeSeconds);
            double accelerationTorque = accelerationForce * pulleyRadiusMeters;
            double powerKilowatts = (resistanceForce + accelerationForce) * speedMetersPerSecond / Math.Max(0.1, drivetrainEfficiency) / 1000.0;

            var result = new MotorSizingResult
            {
                LoadTorqueNewtonMeters = loadTorque / drivetrainEfficiency,
                AccelerationTorqueNewtonMeters = accelerationTorque / drivetrainEfficiency,
                OutputSpeedRpm = outputSpeedRpm,
                RequiredPowerKilowatts = powerKilowatts,
                RecommendedMotorKilowatts = RoundUpToStandardMotor(powerKilowatts * serviceFactor),
                SuggestedGearRatio = outputSpeedRpm > 0 ? 1400.0 / outputSpeedRpm : 0
            };
            if (frictionCoefficient < 0.1 && inclineDegrees > 0.5)
                result.Notes.Add("Băng nghiêng chạy trên con lăn: cần phanh/giữ tải hoặc hộp số trục vít tự hãm để băng không trôi ngược.");
            result.Notes.Add("Chưa tính lực căng băng và ma sát ổ puly — hệ số dịch vụ đã bù phần này.");
            return result;
        }

        /// <summary>Vít me bi: tải trượt trên ray dẫn hướng (ngang hoặc thẳng đứng).</summary>
        public static MotorSizingResult BallScrew(double loadMassKg, double externalForceNewtons, double guideFriction, double leadMillimeters,
            double screwDiameterMillimeters, double screwLengthMillimeters, double speedMillimetersPerSecond, double accelerationTimeSeconds,
            bool vertical, double screwEfficiency = 0.9, double serviceFactor = 1.5)
        {
            double axialForce = externalForceNewtons + (vertical ? loadMassKg * Gravity : loadMassKg * Gravity * guideFriction);
            double leadMeters = leadMillimeters / 1000.0;
            double loadTorque = axialForce * leadMeters / (2 * Math.PI * screwEfficiency);
            double screwInertia = Math.PI * 7850 * (screwLengthMillimeters / 1000.0) * Math.Pow(screwDiameterMillimeters / 1000.0, 4) / 32;
            double loadInertia = loadMassKg * Math.Pow(leadMeters / (2 * Math.PI), 2);
            double screwSpeedRpm = speedMillimetersPerSecond / leadMillimeters * 60;
            double angularAcceleration = screwSpeedRpm * 2 * Math.PI / 60 / Math.Max(0.02, accelerationTimeSeconds);
            double accelerationTorque = (screwInertia + loadInertia) * angularAcceleration / screwEfficiency;
            double powerKilowatts = (loadTorque + accelerationTorque) * screwSpeedRpm * 2 * Math.PI / 60 / 1000.0;

            var result = new MotorSizingResult
            {
                LoadTorqueNewtonMeters = loadTorque,
                AccelerationTorqueNewtonMeters = accelerationTorque,
                OutputSpeedRpm = screwSpeedRpm,
                RequiredPowerKilowatts = powerKilowatts,
                RecommendedMotorKilowatts = RoundUpToStandardMotor(powerKilowatts * serviceFactor),
                SuggestedGearRatio = 0
            };
            result.Notes.Add($"Quán tính quy về trục vít: {(screwInertia + loadInertia) * 1e4:0.###} kg·cm² — chọn servo có tỉ số quán tính tải/rotor ≤ 10.");
            if (vertical) result.Notes.Add("Trục đứng: dùng động cơ có phanh giữ.");
            // Tốc độ tới hạn (gối cố định–tựa): n_c ≈ 1.21e8 · d_r / L² (d_r ≈ 0.8 d)
            double criticalSpeedRpm = 1.21e8 * 0.8 * screwDiameterMillimeters / Math.Pow(Math.Max(1, screwLengthMillimeters), 2) * 0.8;
            if (screwSpeedRpm > criticalSpeedRpm)
                result.Notes.Add($"Tốc độ trục vít {screwSpeedRpm:0} vòng/phút vượt 80% tốc độ tới hạn (~{criticalSpeedRpm:0}) — tăng đường kính/bước vít hoặc rút ngắn chiều dài.");
            return result;
        }

        /// <summary>Bàn xoay: đĩa đặc + tải lệch tâm, quay góc θ trong thời gian t (biên dạng tam giác: nửa tăng tốc, nửa giảm tốc).</summary>
        public static MotorSizingResult RotaryTable(double tableMassKg, double tableDiameterMillimeters, double loadMassKg, double loadRadiusMillimeters,
            double indexAngleDegrees, double indexTimeSeconds, double frictionTorqueNewtonMeters, double gearEfficiency = 0.85, double serviceFactor = 1.5)
        {
            double tableRadiusMeters = tableDiameterMillimeters / 2000.0;
            double inertia = tableMassKg * tableRadiusMeters * tableRadiusMeters / 2 + loadMassKg * Math.Pow(loadRadiusMillimeters / 1000.0, 2);
            double angleRadians = indexAngleDegrees * Math.PI / 180;
            double time = Math.Max(0.05, indexTimeSeconds);
            double angularAcceleration = 4 * angleRadians / (time * time);
            double peakAngularSpeed = 2 * angleRadians / time;
            double accelerationTorque = inertia * angularAcceleration;
            double powerKilowatts = (accelerationTorque + frictionTorqueNewtonMeters) * peakAngularSpeed / gearEfficiency / 1000.0;
            double outputSpeedRpm = peakAngularSpeed * 60 / (2 * Math.PI);
            return new MotorSizingResult
            {
                LoadTorqueNewtonMeters = frictionTorqueNewtonMeters / gearEfficiency,
                AccelerationTorqueNewtonMeters = accelerationTorque / gearEfficiency,
                OutputSpeedRpm = outputSpeedRpm,
                RequiredPowerKilowatts = powerKilowatts,
                RecommendedMotorKilowatts = RoundUpToStandardMotor(powerKilowatts * serviceFactor),
                SuggestedGearRatio = outputSpeedRpm > 0 ? 1400.0 / outputSpeedRpm : 0,
                Notes = { $"Quán tính bàn + tải: {inertia:0.####} kg·m²; tốc độ đỉnh {outputSpeedRpm:0.#} vòng/phút." }
            };
        }
    }

    // =====================================================================
    // 2. TUỔI THỌ Ổ LĂN (ISO 281, ổ bi đỡ một dãy)
    // =====================================================================
    public static class BearingLifeCalculator
    {
        /// <summary>Tải động C, tải tĩnh C0 (kN) và hệ số f0 — giá trị tham khảo catalog SKF, đối chiếu catalog hãng.</summary>
        public static readonly IReadOnlyDictionary<string, (double DynamicKilonewtons, double StaticKilonewtons, double F0)> LoadRatings =
            new Dictionary<string, (double, double, double)>(StringComparer.OrdinalIgnoreCase)
            {
                ["6000"] = (4.75, 1.96, 14), ["6001"] = (5.4, 2.36, 14), ["6002"] = (5.85, 2.85, 14), ["6003"] = (6.37, 3.25, 14),
                ["6004"] = (9.95, 5.0, 14), ["6005"] = (11.9, 6.55, 14), ["6006"] = (13.8, 8.3, 15), ["6007"] = (16.8, 10.2, 15),
                ["6008"] = (17.8, 11.6, 15), ["6009"] = (22.1, 14.6, 15), ["6010"] = (22.9, 16.0, 15),
                ["6200"] = (5.4, 2.36, 13), ["6201"] = (7.28, 3.1, 12), ["6202"] = (8.06, 3.75, 13), ["6203"] = (9.95, 4.75, 13),
                ["6204"] = (13.5, 6.55, 13), ["6205"] = (14.8, 7.8, 14), ["6206"] = (20.3, 11.2, 14), ["6207"] = (27.0, 15.3, 14),
                ["6208"] = (32.5, 19.0, 14), ["6209"] = (35.1, 21.6, 14), ["6210"] = (37.1, 23.2, 14), ["6211"] = (46.2, 29.0, 14),
                ["6212"] = (55.3, 36.0, 14),
                ["6300"] = (8.52, 3.4, 11), ["6301"] = (9.75, 4.15, 11), ["6302"] = (11.9, 5.4, 12), ["6303"] = (14.3, 6.55, 12),
                ["6304"] = (16.8, 7.8, 12), ["6305"] = (23.4, 11.6, 12), ["6306"] = (29.6, 16.0, 13), ["6307"] = (35.1, 19.0, 13),
                ["6308"] = (42.3, 24.0, 13), ["6309"] = (55.3, 31.5, 13), ["6310"] = (65.0, 38.0, 13),
            };

        // Bảng e/Y theo f0·Fa/C0 (ổ bi đỡ, khe hở thường)
        private static readonly double[] RelativeAxialLoad = { 0.172, 0.345, 0.689, 1.03, 1.38, 2.07, 3.45, 5.17, 6.89 };
        private static readonly double[] LimitE = { 0.19, 0.22, 0.26, 0.28, 0.30, 0.34, 0.38, 0.42, 0.44 };
        private static readonly double[] AxialFactorY = { 2.30, 1.99, 1.71, 1.55, 1.45, 1.31, 1.15, 1.04, 1.00 };

        /// <summary>Tải tương đương P = X·Fr + Y·Fa (N).</summary>
        public static double EquivalentLoad(double radialNewtons, double axialNewtons, double staticRatingKilonewtons, double f0)
        {
            if (axialNewtons <= 0 || radialNewtons <= 0 && axialNewtons <= 0) return radialNewtons;
            double relative = f0 * axialNewtons / (staticRatingKilonewtons * 1000);
            double limitE = Interpolate(RelativeAxialLoad, LimitE, relative);
            if (radialNewtons > 0 && axialNewtons / radialNewtons <= limitE) return radialNewtons;
            return 0.56 * radialNewtons + Interpolate(RelativeAxialLoad, AxialFactorY, relative) * axialNewtons;
        }

        /// <summary>Tuổi thọ danh nghĩa L10h (giờ) và đánh giá theo tuổi thọ yêu cầu.</summary>
        public static DesignCheckResult Check(string bearingCode, double radialNewtons, double axialNewtons, double speedRpm,
            double requiredHours, double loadFactor = 1.2)
        {
            var result = new DesignCheckResult { Title = $"Tuổi thọ ổ {bearingCode} (ISO 281)" };
            if (!LoadRatings.TryGetValue(bearingCode.Trim(), out var rating))
            {
                result.Passed = false;
                result.Notes.Add($"Chưa có tải định mức của ổ {bearingCode} trong bảng — nhập C, C0 theo catalog hãng.");
                return result;
            }
            double equivalentLoad = EquivalentLoad(radialNewtons, axialNewtons, rating.StaticKilonewtons, rating.F0) * loadFactor;
            double lifeMillionRevolutions = Math.Pow(rating.DynamicKilonewtons * 1000 / Math.Max(1, equivalentLoad), 3);
            double lifeHours = lifeMillionRevolutions * 1e6 / (60 * Math.Max(1, speedRpm));
            double staticSafety = rating.StaticKilonewtons * 1000 / Math.Max(1, Math.Max(radialNewtons, 0.6 * radialNewtons + 0.5 * axialNewtons) * loadFactor);

            result.Add("C / C0", $"{rating.DynamicKilonewtons:0.##} / {rating.StaticKilonewtons:0.##} kN");
            result.Add("Tải tương đương P (×fd)", $"{equivalentLoad:0} N");
            result.Add("L10", $"{lifeMillionRevolutions:0.#} triệu vòng");
            result.Add("L10h", $"{lifeHours:0} giờ (yêu cầu {requiredHours:0} giờ)");
            result.Add("Hệ số an toàn tĩnh s0", $"{staticSafety:0.##}");
            result.Passed = lifeHours >= requiredHours && staticSafety >= 1.0;
            if (lifeHours < requiredHours) result.Notes.Add("Tuổi thọ chưa đạt — chọn ổ dãy nặng hơn (60xx → 62xx → 63xx) hoặc trục lớn hơn.");
            result.Notes.Add("Tham khảo tuổi thọ yêu cầu: máy chạy 8 giờ/ngày 20 000 h; chạy liên tục 24/7 40 000–50 000 h.");
            return result;
        }

        private static double Interpolate(double[] keys, double[] values, double key)
        {
            if (key <= keys[0]) return values[0];
            if (key >= keys[keys.Length - 1]) return values[values.Length - 1];
            for (int index = 1; index < keys.Length; index++)
                if (key <= keys[index])
                    return values[index - 1] + (values[index] - values[index - 1]) * (key - keys[index - 1]) / (keys[index] - keys[index - 1]);
            return values[values.Length - 1];
        }
    }

    // =====================================================================
    // 3. LỰC XIẾT & MÔ-MEN SIẾT BU LÔNG (VDI 2230, rút gọn)
    // =====================================================================
    public sealed class BoltTighteningResult
    {
        public double PreloadNewtons { get; init; }
        public double TighteningTorqueNewtonMeters { get; init; }
        public double StressAreaSquareMillimeters { get; init; }
        /// <summary>Lực cắt truyền được qua ma sát mỗi bu lông (mối ghép chịu cắt bằng ma sát), N.</summary>
        public double SlipResistanceNewtons { get; init; }
        /// <summary>Lực kéo làm việc cho phép mỗi bu lông, ước lượng với hệ số tải Φ = 0.2: không vượt 10% giới hạn chảy cộng thêm, không tách mối ghép (N).</summary>
        public double AllowableWorkingTensionNewtons { get; init; }
    }

    public static class BoltTighteningCalculator
    {
        /// <summary>Hệ số tải (phần lực làm việc truyền vào bu lông) — mối ghép thép cứng điển hình 0.1–0.3.</summary>
        public const double LoadFactorPhi = 0.2;

        public static double YieldStrength(string grade, int size) => grade.Trim() switch
        {
            "8.8" => size <= 16 ? 640 : 660,
            "10.9" => 940,
            "12.9" => 1100,
            "A2-70" => 450,
            "A4-70" => 450,
            "A4-80" => 600,
            _ => 640
        };

        /// <summary>
        /// Lực xiết cho phép F_M (90% giới hạn chảy theo ứng suất tương đương) và mô-men siết M_A:
        /// M_A = F_M·(0.16P + 0.58·d2·μG + μK·D_Km/2). Mặc định μG = μK = 0.12 (bu lông mạ kẽm, có dầu nhẹ).
        /// </summary>
        public static BoltTighteningResult Calculate(MetricThreadSpec thread, string grade, double threadFriction = 0.12, double headFriction = 0.12,
            double utilization = 0.9, bool socketHead = false, double tighteningFactor = 1.6, double interfaceFriction = 0.15)
        {
            double nominal = thread.Size, pitch = thread.Pitch;
            double pitchDiameter = nominal - 0.649519 * pitch;
            double minorDiameter = nominal - 1.226869 * pitch;
            double stressDiameter = (pitchDiameter + minorDiameter) / 2;
            double stressArea = Math.PI / 4 * stressDiameter * stressDiameter;
            double yield = YieldStrength(grade, thread.Size);

            double torsionTerm = 1.5 * pitchDiameter / stressDiameter * (pitch / (Math.PI * pitchDiameter) + 1.155 * threadFriction);
            double preload = stressArea * utilization * yield / Math.Sqrt(1 + 3 * torsionTerm * torsionTerm);

            double bearingOuter = socketHead ? thread.SocketDk : thread.HexS;
            double effectiveHeadDiameter = (bearingOuter + thread.HoleMedium) / 2;
            double torqueNewtonMillimeters = preload * (0.16 * pitch + 0.58 * pitchDiameter * threadFriction + headFriction * effectiveHeadDiameter / 2);

            double minimumPreload = preload / tighteningFactor;
            return new BoltTighteningResult
            {
                PreloadNewtons = preload,
                TighteningTorqueNewtonMeters = torqueNewtonMillimeters / 1000,
                StressAreaSquareMillimeters = stressArea,
                SlipResistanceNewtons = interfaceFriction * minimumPreload / 1.25,
                AllowableWorkingTensionNewtons = Math.Min(0.1 * yield * stressArea / LoadFactorPhi, minimumPreload / (1 - LoadFactorPhi))
            };
        }
    }

    // =====================================================================
    // 4. TRỤC & THEN
    // =====================================================================
    public static class ShaftCalculator
    {
        /// <summary>
        /// Trục chịu uốn + xoắn: σ_tđ = √(σ² + 3τ²) (thuyết năng lượng biến dạng); tiết diện có rãnh then tính theo đường kính đáy rãnh.
        /// Hệ số an toàn tĩnh S = σ_ch / σ_tđ; mỏi dùng σ_-1 ≈ 0.45 σ_b chia hệ số tập trung ứng suất Kf.
        /// </summary>
        public static DesignCheckResult Check(double diameterMillimeters, double bendingMomentNewtonMeters, double torqueNewtonMeters,
            double yieldStrengthMpa, double tensileStrengthMpa, double keywayDepthMillimeters, double stressConcentration = 2.0, double requiredSafety = 2.0)
        {
            var result = new DesignCheckResult { Title = $"Kiểm tra trục Ø{diameterMillimeters:0.#}" };
            double effectiveDiameter = Math.Max(1, diameterMillimeters - keywayDepthMillimeters);
            double bendingStress = 32 * bendingMomentNewtonMeters * 1000 / (Math.PI * Math.Pow(effectiveDiameter, 3));
            double torsionStress = 16 * torqueNewtonMeters * 1000 / (Math.PI * Math.Pow(effectiveDiameter, 3));
            double equivalentStress = Math.Sqrt(bendingStress * bendingStress + 3 * torsionStress * torsionStress);
            double staticSafety = yieldStrengthMpa / Math.Max(1e-6, equivalentStress);
            double enduranceLimit = 0.45 * tensileStrengthMpa;
            double fatigueSafety = enduranceLimit / Math.Max(1e-6, Math.Sqrt(Math.Pow(bendingStress * stressConcentration, 2) + 3 * Math.Pow(torsionStress * stressConcentration * 0.6, 2)));

            result.Add("Đường kính tính toán", $"{effectiveDiameter:0.#} mm{(keywayDepthMillimeters > 0 ? " (trừ rãnh then)" : "")}");
            result.Add("σ uốn / τ xoắn", $"{bendingStress:0.#} / {torsionStress:0.#} MPa");
            result.Add("σ tương đương", $"{equivalentStress:0.#} MPa");
            result.Add("An toàn tĩnh", $"{staticSafety:0.##}");
            result.Add("An toàn mỏi (ước lượng)", $"{fatigueSafety:0.##}");
            result.Passed = staticSafety >= requiredSafety && fatigueSafety >= 1.5;
            double requiredDiameter = Math.Pow(32 * requiredSafety * Math.Sqrt(Math.Pow(bendingMomentNewtonMeters, 2) + 0.75 * Math.Pow(torqueNewtonMeters, 2)) * 1000
                                               / (Math.PI * yieldStrengthMpa), 1.0 / 3) + keywayDepthMillimeters;
            result.Add("Đường kính tối thiểu (tĩnh)", $"{requiredDiameter:0.#} mm");
            if (fatigueSafety < 1.5) result.Notes.Add("Trục quay chịu uốn đổi chiều: an toàn mỏi < 1.5 — tăng đường kính hoặc giảm tập trung ứng suất (bo góc, rãnh then đầu tròn).");
            return result;
        }

        /// <summary>Then bằng DIN 6885-A: áp suất dập p = 2T / (d·(h − t1)·l_tt), l_tt = l − b. Cho phép: moay ơ thép 100 MPa, gang 50 MPa (tải va đập giảm 30%).</summary>
        public static DesignCheckResult CheckKey(double shaftDiameterMillimeters, double torqueNewtonMeters, double keyLengthMillimeters, bool castIronHub, bool shockLoad)
        {
            var key = MechanicalStandardsCatalog.FindKeyForShaft(shaftDiameterMillimeters);
            var result = new DesignCheckResult { Title = $"Kiểm tra then trục Ø{shaftDiameterMillimeters:0.#}" };
            if (key == null)
            {
                result.Passed = false;
                result.Notes.Add("Không có then DIN 6885 cho đường kính này trong bảng.");
                return result;
            }
            double effectiveLength = Math.Max(1, keyLengthMillimeters - key.B);
            double contactHeight = key.H - key.T1Shaft;
            double pressure = 2 * torqueNewtonMeters * 1000 / (shaftDiameterMillimeters * contactHeight * effectiveLength);
            double allowable = (castIronHub ? 50 : 100) * (shockLoad ? 0.7 : 1.0);
            double requiredLength = 2 * torqueNewtonMeters * 1000 / (shaftDiameterMillimeters * contactHeight * allowable) + key.B;
            result.Add("Then", $"{key.B:0}×{key.H:0} (t1 = {key.T1Shaft:0.#})");
            result.Add("Áp suất dập", $"{pressure:0.#} MPa (cho phép {allowable:0} MPa)");
            result.Add("Chiều dài then tối thiểu", $"{requiredLength:0} mm");
            result.Passed = pressure <= allowable;
            if (!result.Passed) result.Notes.Add("Then không đủ: tăng chiều dài (≤ 1.5d), dùng 2 then lệch 180° (tính 75% cho then thứ hai) hoặc lắp ép/khóa côn.");
            return result;
        }
    }

    // =====================================================================
    // 5. XI LANH KHÍ NÉN
    // =====================================================================
    public static class PneumaticCylinderCalculator
    {
        /// <summary>Dãy lòng xi lanh chuẩn (ISO 6432 / ISO 15552) và đường kính cần tương ứng.</summary>
        public static readonly IReadOnlyList<(double Bore, double Rod)> StandardBores = new[]
        {
            (10.0, 4.0), (12.0, 6.0), (16.0, 6.0), (20.0, 8.0), (25.0, 10.0), (32.0, 12.0), (40.0, 16.0), (50.0, 20.0),
            (63.0, 20.0), (80.0, 25.0), (100.0, 25.0), (125.0, 32.0), (160.0, 40.0), (200.0, 40.0)
        };

        public static DesignCheckResult Size(double requiredForceNewtons, bool forceOnRetract, double pressureBar, double strokeMillimeters,
            double cyclesPerMinute, double loadRatio = 0.6)
        {
            var result = new DesignCheckResult { Title = "Chọn xi lanh khí nén" };
            double pressureMpa = pressureBar / 10.0;
            var chosen = StandardBores.FirstOrDefault(candidate =>
            {
                double area = Math.PI / 4 * (candidate.Bore * candidate.Bore - (forceOnRetract ? candidate.Rod * candidate.Rod : 0));
                return area * pressureMpa * loadRatio >= requiredForceNewtons;
            });
            if (chosen.Bore <= 0)
            {
                result.Passed = false;
                result.Notes.Add("Lực yêu cầu vượt xi lanh Ø200 — dùng xi lanh thuỷ lực hoặc cơ cấu tăng lực (đòn bẩy, chêm).");
                return result;
            }
            double pushArea = Math.PI / 4 * chosen.Bore * chosen.Bore;
            double pullArea = Math.PI / 4 * (chosen.Bore * chosen.Bore - chosen.Rod * chosen.Rod);
            double compressionRatio = (pressureBar + 1.013) / 1.013;
            double freeAirPerCycleLiters = (pushArea + pullArea) * strokeMillimeters * compressionRatio / 1e6;

            result.Add("Xi lanh đề xuất", $"Ø{chosen.Bore:0} / cần Ø{chosen.Rod:0}");
            result.Add("Lực đẩy lý thuyết", $"{pushArea * pressureMpa:0} N");
            result.Add("Lực kéo lý thuyết", $"{pullArea * pressureMpa:0} N");
            result.Add("Tỉ số tải", $"{requiredForceNewtons / ((forceOnRetract ? pullArea : pushArea) * pressureMpa):P0} (nên ≤ {loadRatio:P0})");
            result.Add("Khí tự do mỗi chu kỳ", $"{freeAirPerCycleLiters:0.###} Nl");
            result.Add("Lưu lượng khí", $"{freeAirPerCycleLiters * cyclesPerMinute:0.#} Nl/phút");
            if (strokeMillimeters > 10 * chosen.Rod)
                result.Notes.Add("Hành trình dài so với cần: kiểm tra mất ổn định cần (buckling) khi đẩy, cân nhắc dẫn hướng ngoài.");
            result.Notes.Add("Tỉ số tải 0.5–0.7 cho chuyển động; kẹp giữ tĩnh có thể tới 0.8.");
            return result;
        }
    }

    // =====================================================================
    // 6. MỐI HÀN GÓC
    // =====================================================================
    public static class FilletWeldCalculator
    {
        /// <summary>
        /// Mối hàn góc chịu lực F (N) chia đều trên tổng chiều dài hàn: τ = F / (a·Σl) ≤ f_vw = f_u / (√3·β_w·γ_M2) (EN 1993-1-8, phương pháp đơn giản).
        /// Kèm khối lượng kim loại đắp và que hàn ước tính để đưa vào báo giá.
        /// </summary>
        public static DesignCheckResult Check(double throatMillimeters, double totalWeldLengthMillimeters, double forceNewtons, string baseMaterial)
        {
            bool highStrength = baseMaterial.Contains("S355") || baseMaterial.Contains("Q345") || baseMaterial.Contains("SM490");
            double ultimateStrength = highStrength ? 490 : 360;
            double correlationFactor = highStrength ? 0.9 : 0.8;
            double designShear = ultimateStrength / (Math.Sqrt(3) * correlationFactor * 1.25);
            double effectiveLength = Math.Max(1, totalWeldLengthMillimeters - 2 * throatMillimeters);   // trừ hai đầu mối hàn
            double shearStress = forceNewtons / (throatMillimeters * effectiveLength);
            double depositedMassKg = throatMillimeters * throatMillimeters * totalWeldLengthMillimeters * 7850e-9 * 1.1;

            var result = new DesignCheckResult { Title = $"Mối hàn góc a{throatMillimeters:0.#}" };
            result.Add("Chân hàn z ≈", $"{throatMillimeters * Math.Sqrt(2):0.#} mm");
            result.Add("Ứng suất cắt", $"{shearStress:0.#} MPa (cho phép {designShear:0} MPa)");
            result.Add("Lực tối đa", $"{designShear * throatMillimeters * effectiveLength / 1000:0.#} kN");
            result.Add("Kim loại đắp", $"{depositedMassKg:0.###} kg");
            result.Add("Que/dây hàn ước tính", $"{depositedMassKg / 0.6:0.###} kg (hiệu suất đắp 60%)");
            result.Passed = shearStress <= designShear;
            if (throatMillimeters < 3) result.Notes.Add("a < 3 mm: dưới mức tối thiểu thông dụng của mối hàn chịu lực.");
            return result;
        }
    }
}
