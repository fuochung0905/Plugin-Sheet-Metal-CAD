using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Mechanical;

namespace MechanicalToolkit.Core
{
    public static class MachineAssemblyEngine
    {
        private const string AssyLayer = "MECH_CONVEYOR";

        /// <summary>
        /// Dựng cụm máy băng tải hoàn chỉnh bằng cách kết hợp 6 nhóm linh kiện:
        /// Khung máy (nhôm 4040 + chân đế) -> Con lăn & Trục -> Gối đỡ UCP -> Motor & Hộp giảm tốc -> Puly & Dây đai -> Cảm biến & Tủ nút nhấn.
        /// </summary>
        public static List<ObjectId> GenerateConveyorAssembly(
            Database db, Transaction tr, ConveyorAssemblyParams p, Point3d origin, bool includeFrame = true)
        {
            const string tag = "CONVEYOR";
            var ids = new List<ObjectId>();

            if (includeFrame)
            {
                // 1. Khung máy nhôm định hình + chân đế tăng chỉnh
                ids.AddRange(MachineFrameEngine.GenerateMachineFrame(db, tr, new MachineFrameParams
                {
                    Length = p.Length,
                    Width = p.Width,
                    Height = p.Height,
                    SectionSize = 40.0,
                    UseAluminumProfile = true,
                    IncludeTopPlate = false,
                    IncludeFeet = true
                }, origin, tag));
            }

            // 2. Trục và con lăn dọc theo chiều X
            double baseZ = includeFrame ? origin.Z + p.Height : origin.Z;
            double rollerZ = baseZ + p.RollerDiameter * 0.5 + 10.0;
            double rollerSpanY = p.Width - 60.0;
            double centerY = origin.Y + p.Width * 0.5;
            int count = Math.Max(3, p.RollerCount);
            double xStart = origin.X + 80.0;
            double xEnd = origin.X + p.Length - 80.0;

            for (int i = 0; i < count; i++)
            {
                double x = xStart + (xEnd - xStart) * i / (count - 1);
                var roller = CadSolidPrimitives.MakeCylinder(p.RollerDiameter * 0.5, rollerSpanY,
                    new Point3d(x, centerY, rollerZ), ExtrudeAxis.Y);
                var shaft = CadSolidPrimitives.MakeCylinder(12.5, p.Width + 50.0,
                    new Point3d(x, centerY, rollerZ), ExtrudeAxis.Y);
                CadSolidPrimitives.Unite(roller, shaft);

                ids.Add(CadSolidPrimitives.SavePart(
                    db, tr, roller, AssyLayer, 4,
                    "ConveyorRoller",
                    $"Con lăn + trục D{p.RollerDiameter:F0}x{rollerSpanY:F0}",
                    new { p.RollerDiameter, rollerSpanY }, tag));

                // 3. Bố trí gối đỡ vòng bi UCP205 tại đầu chủ động & bị động
                if (i == 0 || i == count - 1)
                {
                    var bearingSpec = new BearingParams { Designation = "UCP205", IsPillowBlock = true, BoreDiameter = 25.0, OuterDiameter = 52.0, Width = 34.0 };
                    ids.Add(LinearMotionEngine.GenerateBearing(db, tr, bearingSpec, new Point3d(x, origin.Y + 20.0, rollerZ), tag));
                    ids.Add(LinearMotionEngine.GenerateBearing(db, tr, bearingSpec, new Point3d(x, origin.Y + p.Width - 20.0, rollerZ), tag));
                }
            }

            // Băng tải trên bề mặt con lăn
            double beltLen = xEnd - xStart + p.RollerDiameter;
            var belt = CadSolidPrimitives.MakeBox(beltLen, rollerSpanY - 20.0, p.BeltThickness,
                new Point3d((xStart + xEnd) * 0.5, centerY, rollerZ + p.RollerDiameter * 0.5 + p.BeltThickness * 0.5));
            ids.Add(CadSolidPrimitives.SavePart(
                db, tr, belt, AssyLayer, 8,
                "ConveyorBelt",
                $"Dây băng tải PVC {beltLen:F0}x{rollerSpanY - 20.0:F0}",
                p, tag));

            // 4. Cụm Motor & Hộp giảm tốc đặt bên hông đầu truyền động
            var gearboxPt = new Point3d(xStart, origin.Y - 120.0, rollerZ - 260.0);
            ids.Add(TransmissionEngine.GenerateGearbox(db, tr, new GearboxParams
            {
                BodyLength = 150.0,
                BodyWidth = 120.0,
                BodyHeight = 130.0,
                Ratio = 20.0
            }, gearboxPt, tag));

            ids.Add(MotorControlEngine.GenerateMotor(db, tr, new MotorParams
            {
                Type = MotorType.AcInduction,
                SpecName = "Motor 0.75kW (Frame 80)",
                FrameSize = 120.0,
                BodyLength = 190.0,
                ShaftDiameter = 22.0,
                ShaftLength = 40.0
            }, new Point3d(gearboxPt.X - 240.0, gearboxPt.Y, gearboxPt.Z), tag));

            // 5. Puly & Dây đai truyền từ hộp giảm tốc lên trục con lăn chủ động
            ids.AddRange(TransmissionEngine.GeneratePulleyAndBelt(db, tr, new PulleyBeltParams
            {
                Diameter1 = 90.0,
                Diameter2 = 130.0,
                Width = 30.0,
                BoreDiameter = 25.0,
                CenterDistance = 175.0,
                CreateBeltPair = true,
                Is3D = true
            }, new Point3d(xStart, origin.Y - 40.0, rollerZ - 175.0), tag));

            // 6. Cảm biến tiệm cận đầu ra & Tủ nút nhấn Start/Stop/E-Stop
            ids.Add(MotorControlEngine.GenerateSensor(db, tr, new SensorParams
            {
                IsLimitSwitch = false,
                SpecName = "M18 Proximity Sensor",
                Diameter = 18.0,
                Length = 55.0
            }, new Point3d(xEnd, origin.Y + p.Width + 15.0, rollerZ + 20.0), tag));

            ids.Add(MotorControlEngine.GenerateControlModule(db, tr, new ControlModuleParams
            {
                IsPushButtonBox = true,
                SpecName = "Hộp nút nhấn Start/Stop/E-Stop",
                Width = 160.0,
                Height = 70.0,
                Depth = 80.0,
                ButtonCount = 3
            }, new Point3d(origin.X + 120.0, origin.Y - 85.0, baseZ - 120.0), tag));

            return ids;
        }

        public static List<MachineBomRow> BuildBomFromDrawing(Database db, Transaction tr)
        {
            var records = MechanicalMetadataService.ScanAllPartMeta(db, tr);
            var grouped = records
                .GroupBy(r => new
                {
                    Category = string.IsNullOrWhiteSpace(r.Meta.Category) ? "Khác" : r.Meta.Category,
                    SpecCode = string.IsNullOrWhiteSpace(r.Meta.Spec) ? "-" : r.Meta.Spec,
                    Material = string.IsNullOrWhiteSpace(r.Meta.Material) ? "Tiêu chuẩn" : r.Meta.Material,
                    CutLengthMm = Math.Round(r.Meta.LengthMm, 1)
                })
                .OrderBy(g => g.Key.Category)
                .ThenBy(g => g.Key.SpecCode)
                .ThenBy(g => g.Key.Material)
                .ThenByDescending(g => g.Key.CutLengthMm)
                .ToList();

            var rows = new List<MachineBomRow>(grouped.Count);
            int idx = 1;
            foreach (var g in grouped)
            {
                int qty = g.Count();
                double totalLenMm = g.Key.CutLengthMm * qty;
                double totalMassKg = g.Sum(x => x.Meta.UnitMassKg);

                rows.Add(new MachineBomRow
                {
                    ItemNo = idx++,
                    Module = "Mechanical",
                    ComponentType = g.Key.Category,
                    Description = g.Key.SpecCode,
                    Layer = g.Key.Material,
                    Quantity = qty,
                    CutLengthMm = g.Key.CutLengthMm,
                    TotalLengthMm = Math.Round(totalLenMm, 1),
                    TotalMassKg = Math.Round(totalMassKg, 2)
                });
            }
            return rows;
        }

        public static ObjectId InsertBomTableAndCsv(
            Database db, Transaction tr, Point3d tablePt, string csvPath, out List<MachineBomRow> bomRows)
        {
            bomRows = BuildBomFromDrawing(db, tr);
            string[] headers = { "STT", "Mã / Quy cách (SpecCode)", "Vật liệu", "Dài cắt (mm)", "SL", "Tổng dài (m)", "Khối lượng (kg)" };
            var rows = bomRows.Select(r =>
            {
                double totalM = r.TotalLengthMm / 1000.0;
                return new[]
                {
                    r.ItemNo.ToString(),
                    r.Description,
                    r.Layer,
                    r.CutLengthMm > 0 ? r.CutLengthMm.ToString("N1") : "-",
                    r.Quantity.ToString(),
                    totalM > 0 ? totalM.ToString("N2") : "-",
                    r.TotalMassKg > 0 ? r.TotalMassKg.ToString("N2") : "-"
                };
            }).ToList();

            if (!string.IsNullOrEmpty(csvPath))
            {
                CsvExporter.Export(csvPath, "BẢNG THỐNG KÊ VẬT TƯ & CẮT KHUNG (MACHINE BOM)", headers, rows);
            }

            return TableHelper.CreateTable(
                db, tr, tablePt,
                "BẢNG VẬT TƯ & CẮT KHUNG (MACHINE BOM)",
                headers, rows,
                textHeight: 14.0, rowHeight: 32.0, columnWidth: 155.0);
        }

        private static string ResolveProcurementType(string category)
        {
            return category switch
            {
                "FrameMember" or "Plate" or "Shaft" or "Pipe" or "Flange" or "Hole" => "Gia công / Cắt phôi",
                "Bearing" or "Fastener" or "Rail" or "BallScrew" or "Gear" or "Pulley" or "Sprocket" or "Coupling" or "PipeFitting" => "Mua ngoài tiêu chuẩn",
                _ => "Tiêu chuẩn / Khác"
            };
        }

        private static string ResolveMaterialNote(string layer, string componentType)
        {
            if (componentType.Contains("Alu", StringComparison.OrdinalIgnoreCase)) return "Nhôm định hình 6063-T5";
            if (componentType.Contains("Belt", StringComparison.OrdinalIgnoreCase)) return "PVC / Cao su tổng hợp";
            if (componentType.Contains("Window", StringComparison.OrdinalIgnoreCase)) return "Polycarbonate / Mica";
            if (layer.Contains("FRAME") || layer.Contains("STEEL")) return $"Thép CT3 / SS400 ({layer})";
            if (layer.Contains("FASTENER")) return "Thép hợp kim 8.8 / Inox 304";
            if (layer.Contains("PNEUMATIC")) return "Hợp kim nhôm / Thép mạ Cr";
            return $"Tiêu chuẩn ({layer})";
        }
    }
}
