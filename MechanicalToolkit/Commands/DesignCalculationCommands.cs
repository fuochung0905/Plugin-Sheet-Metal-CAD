using System;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Extensions;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Common;
using Cad.Geometry.Mechanical;
using MechanicalToolkit.Core;
using MechanicalToolkit.UI;
using ParamFieldSpec = MechanicalToolkit.UI.ParamFieldSpec;

namespace MechanicalToolkit
{
    /// <summary>Tính toán chọn linh kiện: động cơ, ổ lăn, bu lông, trục–then, xi lanh khí nén, mối hàn.</summary>
    public class DesignCalculationCommands
    {
        // ============================================================ CALC_MOTOR
        [CommandMethod("CALC_MOTOR")]
        public void CalculateMotor()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;

            var kindOptions = new PromptKeywordOptions("\nLoại truyền động [BangTai/VitMe/BanXoay] <BangTai>: ") { AllowNone = true };
            foreach (var keyword in new[] { "BangTai", "VitMe", "BanXoay" }) kindOptions.Keywords.Add(keyword);
            kindOptions.Keywords.Default = "BangTai";
            var kind = editor.GetKeywords(kindOptions);
            if (kind.Status == PromptStatus.Cancel) return;
            string kindName = kind.Status == PromptStatus.OK ? kind.StringResult : "BangTai";

            MotorSizingResult? motor = null;
            string title;
            if (kindName == "VitMe")
            {
                title = "Chọn động cơ — vít me bi";
                var dialog = ComponentParamsDialog.Prompt("CALC_MOTOR_SCREW", title, "Tải trượt trên ray dẫn hướng. Trục đứng: lực = trọng lượng tải.",
                    ParamFieldSpec.Num("mass", "Khối lượng di chuyển", 50, "kg"),
                    ParamFieldSpec.Num("force", "Lực ngoài (gia công, ép)", 0, "N"),
                    ParamFieldSpec.Num("friction", "Hệ số ma sát ray", 0.01, ""),
                    ParamFieldSpec.Num("lead", "Bước vít", 10),
                    ParamFieldSpec.Num("diameter", "Đường kính vít", 20),
                    ParamFieldSpec.Num("length", "Chiều dài vít", 800),
                    ParamFieldSpec.Num("speed", "Tốc độ", 250, "mm/s"),
                    ParamFieldSpec.Num("accel", "Thời gian tăng tốc", 0.2, "s"),
                    ParamFieldSpec.Check("vertical", "Trục đứng", false));
                if (dialog == null) return;
                motor = MotorSizingCalculator.BallScrew(dialog.GetDouble("mass", 50), dialog.GetDouble("force", 0), dialog.GetDouble("friction", 0.01),
                    dialog.GetDouble("lead", 10), dialog.GetDouble("diameter", 20), dialog.GetDouble("length", 800), dialog.GetDouble("speed", 250),
                    dialog.GetDouble("accel", 0.2), dialog.GetBool("vertical", false));
            }
            else if (kindName == "BanXoay")
            {
                title = "Chọn động cơ — bàn xoay chia độ";
                var dialog = ComponentParamsDialog.Prompt("CALC_MOTOR_ROTARY", title, "Biên dạng tam giác: nửa thời gian tăng tốc, nửa giảm tốc.",
                    ParamFieldSpec.Num("tableMass", "Khối lượng bàn (đĩa đặc)", 30, "kg"),
                    ParamFieldSpec.Num("tableDiameter", "Đường kính bàn", 500),
                    ParamFieldSpec.Num("loadMass", "Khối lượng tải/đồ gá", 20, "kg"),
                    ParamFieldSpec.Num("loadRadius", "Bán kính trọng tâm tải", 180),
                    ParamFieldSpec.Num("angle", "Góc chia mỗi bước", 90, "°"),
                    ParamFieldSpec.Num("time", "Thời gian mỗi bước", 1.0, "s"),
                    ParamFieldSpec.Num("friction", "Mô-men ma sát ổ/phớt", 2, "N·m"));
                if (dialog == null) return;
                motor = MotorSizingCalculator.RotaryTable(dialog.GetDouble("tableMass", 30), dialog.GetDouble("tableDiameter", 500), dialog.GetDouble("loadMass", 20),
                    dialog.GetDouble("loadRadius", 180), dialog.GetDouble("angle", 90), dialog.GetDouble("time", 1), dialog.GetDouble("friction", 2));
            }
            else
            {
                title = "Chọn động cơ — băng tải";
                var dialog = ComponentParamsDialog.Prompt("CALC_MOTOR_CONVEYOR", title, "Hệ số ma sát: băng trượt trên tấm 0.3; băng chạy trên con lăn 0.04.",
                    ParamFieldSpec.Num("load", "Tải trên băng (tổng cùng lúc)", 100, "kg"),
                    ParamFieldSpec.Num("belt", "Khối lượng băng + con lăn quay", 15, "kg"),
                    ParamFieldSpec.Num("friction", "Hệ số ma sát", 0.3, ""),
                    ParamFieldSpec.Num("speed", "Tốc độ băng", 0.3, "m/s"),
                    ParamFieldSpec.Num("pulley", "Đường kính puly chủ động", 100),
                    ParamFieldSpec.Num("incline", "Góc nghiêng", 0, "°"),
                    ParamFieldSpec.Num("accel", "Thời gian khởi động", 1.0, "s"));
                if (dialog == null) return;
                motor = MotorSizingCalculator.Conveyor(dialog.GetDouble("load", 100), dialog.GetDouble("belt", 15), dialog.GetDouble("friction", 0.3),
                    dialog.GetDouble("speed", 0.3), dialog.GetDouble("pulley", 100), dialog.GetDouble("incline", 0), dialog.GetDouble("accel", 1));
            }

            var result = new DesignCheckResult { Title = title };
            result.Add("Mô-men tải", $"{motor.LoadTorqueNewtonMeters:0.##} N·m");
            result.Add("Mô-men tăng tốc", $"{motor.AccelerationTorqueNewtonMeters:0.##} N·m");
            result.Add("Mô-men đỉnh (trục ra)", $"{motor.PeakTorqueNewtonMeters:0.##} N·m");
            result.Add("Tốc độ trục ra", $"{motor.OutputSpeedRpm:0.#} vòng/phút");
            result.Add("Công suất cần", $"{motor.RequiredPowerKilowatts:0.###} kW");
            result.Add("Động cơ đề xuất (×1.5)", $"{motor.RecommendedMotorKilowatts:0.##} kW");
            if (motor.SuggestedGearRatio > 1) result.Add("Tỉ số truyền (động cơ 4 cực)", $"i ≈ {motor.SuggestedGearRatio:0.#}");
            result.Notes.AddRange(motor.Notes);
            Report(document, "CALC_MOTOR", result);
        }

        // ============================================================ CALC_BEARING
        [CommandMethod("CALC_BEARING", CommandFlags.UsePickSet)]
        public void CalculateBearing()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var pickedMeta = PickPartMeta(document, "\nChọn ổ lăn <Enter = nhập mã>: ");
            string defaultCode = MechanicalStandardsCatalog.FindBearing(pickedMeta?.Spec)?.Code ?? "6205";
            ComponentParamsDialog.ForgetCachedField("CALC_BEARING", "code");

            var dialog = ComponentParamsDialog.Prompt("CALC_BEARING", "Tuổi Thọ Ổ Lăn (CALC_BEARING)",
                "ISO 281 — ổ bi đỡ một dãy. Hệ số tải fd: êm 1.0–1.2, va đập nhẹ 1.2–1.5, va đập mạnh 1.5–3.",
                ParamFieldSpec.Combo("code", "Mã ổ", BearingLifeCalculator.LoadRatings.Keys.ToArray(), defaultCode),
                ParamFieldSpec.Num("radial", "Lực hướng tâm Fr", 1500, "N"),
                ParamFieldSpec.Num("axial", "Lực dọc trục Fa", 0, "N"),
                ParamFieldSpec.Num("speed", "Tốc độ", 300, "vòng/phút"),
                ParamFieldSpec.Num("hours", "Tuổi thọ yêu cầu", 20000, "giờ"),
                ParamFieldSpec.Num("factor", "Hệ số tải fd", 1.2, ""));
            if (dialog == null) return;
            var result = BearingLifeCalculator.Check(dialog.GetString("code", defaultCode), dialog.GetDouble("radial", 1500), dialog.GetDouble("axial", 0),
                dialog.GetDouble("speed", 300), dialog.GetDouble("hours", 20000), dialog.GetDouble("factor", 1.2));
            Report(document, "CALC_BEARING", result);
        }

        // ============================================================ CALC_BOLT
        [CommandMethod("CALC_BOLT", CommandFlags.UsePickSet)]
        public void CalculateBolt()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var editor = document.Editor;
            var pickedId = ObjectId.Null;
            var pick = editor.GetEntity(new PromptEntityOptions("\nChọn bu lông (để ghi mô-men siết vào BOM) <Enter = chỉ tính>: ") { AllowNone = true });
            if (pick.Status == PromptStatus.Cancel) return;
            MechanicalPartMeta? boltMeta = null;
            if (pick.Status == PromptStatus.OK)
            {
                pickedId = pick.ObjectId;
                using var readTransaction = document.Database.TransactionManager.StartOpenCloseTransaction();
                MechanicalMetadataService.TryReadPartMeta(readTransaction, pickedId, out boltMeta);
                readTransaction.Commit();
            }
            var settings = ProjectSettingsService.Read(document.Database);
            var pickedThread = MechanicalStandardsCatalog.ParseThread(boltMeta?.Spec);
            string defaultGrade = new[] { "12.9", "10.9", "8.8", "A4-80", "A2-70" }.FirstOrDefault(grade => boltMeta?.Spec.Contains(grade) == true) ?? settings.FastenerGrade;
            foreach (var fieldKey in new[] { "size", "grade" }) ComponentParamsDialog.ForgetCachedField("CALC_BOLT", fieldKey);

            var sizes = MechanicalStandardsCatalog.MetricThreads.Select(thread => thread.Code).ToArray();
            var dialog = ComponentParamsDialog.Prompt("CALC_BOLT", "Lực Xiết & Mô-men Siết Bu Lông (CALC_BOLT)",
                "VDI 2230 rút gọn: siết tới 90% giới hạn chảy. Ma sát 0.12 = mạ kẽm có dầu nhẹ; 0.14–0.16 = khô/đen; 0.08–0.10 = có mỡ MoS2.",
                ParamFieldSpec.Combo("size", "Cỡ ren", sizes, pickedThread?.Code ?? "M8"),
                ParamFieldSpec.Combo("grade", "Cấp bền", new[] { "8.8", "10.9", "12.9", "A2-70", "A4-80" }, defaultGrade),
                ParamFieldSpec.Num("threadFriction", "Hệ số ma sát ren μG", 0.12, ""),
                ParamFieldSpec.Num("headFriction", "Hệ số ma sát mặt tựa μK", 0.12, ""),
                ParamFieldSpec.Check("socket", "Lục giác chìm (DIN 912)", boltMeta?.Spec.Contains("912") == true),
                ParamFieldSpec.Num("shear", "Lực cắt trên mối ghép (0 = bỏ qua)", 0, "N"),
                ParamFieldSpec.Num("count", "Số bu lông chịu lực", 4, "cái"));
            if (dialog == null) return;

            var thread = MechanicalStandardsCatalog.ParseThread(dialog.GetString("size", "M8"))!;
            string gradeText = dialog.GetString("grade", defaultGrade);
            var tightening = BoltTighteningCalculator.Calculate(thread, gradeText, dialog.GetDouble("threadFriction", 0.12),
                dialog.GetDouble("headFriction", 0.12), socketHead: dialog.GetBool("socket", false));
            var result = new DesignCheckResult { Title = $"Bu lông {thread.Code} cấp {gradeText}" };
            result.Add("Tiết diện chịu lực As", $"{tightening.StressAreaSquareMillimeters:0.#} mm²");
            result.Add("Lực xiết F_M", $"{tightening.PreloadNewtons / 1000:0.##} kN");
            result.Add("Mô-men siết M_A", $"{tightening.TighteningTorqueNewtonMeters:0.#} N·m");
            result.Add("Lực cắt qua ma sát / bu lông", $"{tightening.SlipResistanceNewtons:0} N");
            result.Add("Lực kéo làm việc cho phép / bu lông", $"≈ {tightening.AllowableWorkingTensionNewtons:0} N");
            double shearForce = dialog.GetDouble("shear", 0);
            int boltCount = Math.Max(1, dialog.GetInt("count", 4));
            if (shearForce > 0)
            {
                double capacity = tightening.SlipResistanceNewtons * boltCount;
                result.Add("Khả năng chịu cắt mối ghép", $"{capacity:0} N (yêu cầu {shearForce:0} N)");
                result.Passed = capacity >= shearForce;
                if (!result.Passed) result.Notes.Add("Mối ghép trượt: tăng cỡ/cấp bền/số bu lông, hoặc dùng chốt định vị nhận lực cắt.");
            }
            result.Notes.Add("Siết bằng cờ lê lực (sai số ±20%); dùng súng hơi phải hiệu chỉnh lại.");
            Report(document, "CALC_BOLT", result);

            if (!pickedId.IsNull && boltMeta != null)
            {
                using (document.LockDocument())
                using (var transaction = document.Database.TransactionManager.StartTransaction())
                {
                    MechanicalMetadataService.UpdatePartMeta(document.Database, transaction, pickedId, meta =>
                    {
                        meta.FitCode = $"MA {tightening.TighteningTorqueNewtonMeters:0} N·m";
                        meta.FitNote = $"Siết {tightening.TighteningTorqueNewtonMeters:0.#} N·m (μ={dialog.GetDouble("threadFriction", 0.12):0.00}), F_M {tightening.PreloadNewtons / 1000:0.#} kN";
                    });
                    transaction.Commit();
                }
                editor.WriteMessage("\n   Đã ghi mô-men siết vào bu lông (cột 'Lắp ghép' trong BOM).");
            }
        }

        // ============================================================ CALC_SHAFT
        [CommandMethod("CALC_SHAFT", CommandFlags.UsePickSet)]
        public void CalculateShaft()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var pickedMeta = PickPartMeta(document, "\nChọn trục <Enter = nhập tay>: ");
            ComponentParamsDialog.ForgetCachedField("CALC_SHAFT", "diameter");
            var dialog = ComponentParamsDialog.Prompt("CALC_SHAFT", "Kiểm Tra Trục & Then (CALC_SHAFT)",
                "Uốn + xoắn (σ_tđ = √(σ² + 3τ²)), mỏi ước lượng; then DIN 6885-A theo áp suất dập.",
                ParamFieldSpec.Num("diameter", "Đường kính trục tại tiết diện nguy hiểm", pickedMeta?.DiameterMm > 0 ? pickedMeta.DiameterMm : 30),
                ParamFieldSpec.Num("moment", "Mô-men uốn", 50, "N·m"),
                ParamFieldSpec.Num("torque", "Mô-men xoắn", 80, "N·m"),
                ParamFieldSpec.Combo("material", "Vật liệu trục", new[] { "C45 thường hoá (σch 355, σb 600)", "C45 tôi cải thiện (σch 490, σb 700)", "SS400 (σch 245, σb 400)", "40Cr tôi cải thiện (σch 785, σb 980)" }, "C45 thường hoá (σch 355, σb 600)"),
                ParamFieldSpec.Check("key", "Có rãnh then tại tiết diện này", true),
                ParamFieldSpec.Num("keyLength", "Chiều dài then", 40),
                ParamFieldSpec.Check("castHub", "Moay ơ bằng gang", false),
                ParamFieldSpec.Check("shock", "Tải va đập", false));
            if (dialog == null) return;

            string materialText = dialog.GetString("material");
            (double yieldStrength, double tensileStrength) = materialText.StartsWith("C45 tôi") ? (490.0, 700.0)
                : materialText.StartsWith("SS400") ? (245.0, 400.0)
                : materialText.StartsWith("40Cr") ? (785.0, 980.0) : (355.0, 600.0);
            double diameter = dialog.GetDouble("diameter", 30);
            bool hasKey = dialog.GetBool("key", true);
            double keywayDepth = hasKey ? MechanicalStandardsCatalog.FindKeyForShaft(diameter)?.T1Shaft ?? 0 : 0;
            Report(document, "CALC_SHAFT", ShaftCalculator.Check(diameter, dialog.GetDouble("moment", 50), dialog.GetDouble("torque", 80),
                yieldStrength, tensileStrength, keywayDepth, hasKey ? 2.0 : 1.7));
            if (hasKey)
                Report(document, "CALC_SHAFT", ShaftCalculator.CheckKey(diameter, dialog.GetDouble("torque", 80), dialog.GetDouble("keyLength", 40),
                    dialog.GetBool("castHub", false), dialog.GetBool("shock", false)), askNote: false);
        }

        // ============================================================ CALC_CYLINDER
        [CommandMethod("CALC_CYLINDER")]
        public void CalculateCylinder()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var dialog = ComponentParamsDialog.Prompt("CALC_CYLINDER", "Chọn Xi Lanh Khí Nén (CALC_CYLINDER)",
                "Chọn lòng xi lanh chuẩn nhỏ nhất đạt lực với tỉ số tải cho phép; tính lưu lượng khí để chọn máy nén/van.",
                ParamFieldSpec.Num("force", "Lực cần", 500, "N"),
                ParamFieldSpec.Check("retract", "Lực cần ở chiều kéo (rút cần)", false),
                ParamFieldSpec.Num("pressure", "Áp suất làm việc", 5, "bar"),
                ParamFieldSpec.Num("stroke", "Hành trình", 100),
                ParamFieldSpec.Num("cycles", "Số chu kỳ / phút", 20, ""),
                ParamFieldSpec.Num("ratio", "Tỉ số tải cho phép", 0.6, ""));
            if (dialog == null) return;
            Report(document, "CALC_CYLINDER", PneumaticCylinderCalculator.Size(dialog.GetDouble("force", 500), dialog.GetBool("retract", false),
                dialog.GetDouble("pressure", 5), dialog.GetDouble("stroke", 100), dialog.GetDouble("cycles", 20), dialog.GetDouble("ratio", 0.6)));
        }

        // ============================================================ CALC_WELD
        [CommandMethod("CALC_WELD")]
        public void CalculateWeld()
        {
            var document = Application.DocumentManager.MdiActiveDocument;
            if (document == null) return;
            var settings = ProjectSettingsService.Read(document.Database);
            var dialog = ComponentParamsDialog.Prompt("CALC_WELD", "Mối Hàn Góc (CALC_WELD)",
                "EN 1993-1-8 phương pháp đơn giản. Chiều cao tính toán a ≈ 0.7 × cạnh hàn z.",
                ParamFieldSpec.Num("throat", "Chiều cao tính toán a", 4),
                ParamFieldSpec.Num("length", "Tổng chiều dài đường hàn", 200),
                ParamFieldSpec.Num("force", "Lực truyền qua mối hàn", 20000, "N"),
                ParamFieldSpec.Str("material", "Vật liệu cơ bản", settings.StructuralSteelMaterial));
            if (dialog == null) return;
            Report(document, "CALC_WELD", FilletWeldCalculator.Check(dialog.GetDouble("throat", 4), dialog.GetDouble("length", 200),
                dialog.GetDouble("force", 20000), dialog.GetString("material", settings.StructuralSteelMaterial)));
        }

        // ------------------------------------------------------------ chung
        private static MechanicalPartMeta? PickPartMeta(Document document, string message)
        {
            var pick = document.Editor.GetEntity(new PromptEntityOptions(message) { AllowNone = true });
            if (pick.Status != PromptStatus.OK) return null;
            using var readTransaction = document.Database.TransactionManager.StartOpenCloseTransaction();
            MechanicalMetadataService.TryReadPartMeta(readTransaction, pick.ObjectId, out var meta);
            readTransaction.Commit();
            return meta;
        }

        /// <summary>In kết quả ra dòng lệnh, cảnh báo nếu không đạt, và (tuỳ chọn) đặt bảng ghi chú kết quả lên bản vẽ.</summary>
        private static void Report(Document document, string source, DesignCheckResult result, bool askNote = true)
        {
            var editor = document.Editor;
            editor.WriteMessage($"\n[{source}] {result.Title} — {(result.Passed ? "ĐẠT" : "KHÔNG ĐẠT")}");
            foreach (var (label, value) in result.Lines) editor.WriteMessage($"\n   {label,-34}: {value}");
            foreach (var note in result.Notes) editor.WriteMessage($"\n   · {note}");
            if (!result.Passed) WarningCenter.Add(source, $"{result.Title}: không đạt — {result.Notes.FirstOrDefault() ?? "xem dòng lệnh"}");
            if (!askNote) return;

            var point = editor.GetPointWcs(new PromptPointOptions("\nĐiểm đặt ghi chú tính toán <Enter = không ghi>: ") { AllowNone = true });
            if (point.Status != PromptStatus.OK) return;
            var contents = new StringBuilder($"\\L{result.Title} — {(result.Passed ? "ĐẠT" : "KHÔNG ĐẠT")}\\l");
            foreach (var (label, value) in result.Lines) contents.Append($"\\P{label}: {value}");
            using (document.LockDocument())
            using (var transaction = document.Database.TransactionManager.StartTransaction())
            {
                LayerHelper.EnsureLayer(document.Database, transaction, "MECH_NOTE", 3);
                document.Database.AppendToCurrentSpace(transaction, new MText
                {
                    Location = point.Value,
                    Contents = contents.ToString(),
                    TextHeight = ProductionReportService.SuggestTextHeight(document.Database),
                    Layer = "MECH_NOTE"
                });
                transaction.Commit();
            }
        }
    }
}
