using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Utils;
using Cad.Contracts.PressureVessel;

namespace PressureVessel.Core
{
    public static class BomGenerator
    {
        public static ObjectId InsertBomTable(
            Database db,
            Transaction tr,
            Point3d insertPoint,
            GeneratedVesselModel model)
        {
            var p = model.Params;
            var calc = model.CalcResult;

            string title = $"BẢNG TỔNG HỢP VẬT TƯ & BÓC TÁCH KHỐI LƯỢNG (BOM) - BỒN {p.TargetVolumeM3:F0}m³ ({p.DesignPressureBar:F1} BAR)";
            string[] headers = { "STT", "Tên chi tiết / Vật tư", "Vật liệu", "Quy cách phôi chế tạo", "SL", "Khối lượng (kg)" };

            double meanDia = p.InnerDiameter + calc.NominalShellThickness;
            double shellBlankLength = Math.PI * meanDia;
            double headBlankDia = p.InnerDiameter * 1.22;

            var rows = new List<string[]>
            {
                new[] { "1", "Tôn cuộn thân bồn (Shell Plate)", "SA-516 Gr.70", $"Khổ {shellBlankLength:F0} x {p.ShellLength:F0} x {calc.NominalShellThickness:F0} mm", "1 tấm", calc.ShellWeightKg.ToString("N0") },
                new[] { "2", "Chỏm cầu 2 đầu (Dished Heads)", "SA-516 Gr.70", $"Phôi dập %%c{headBlankDia:F0} x {calc.NominalHeadThickness:F0} mm (Elip 2:1)", "2 cái", calc.HeadsWeightKg.ToString("N0") },
                new[] { "3", "Cửa người chui (Manhole DN500)", "A105 / A106B", "Ống %%c508 + Bích ANSI Cl.150 + Nắp mù", p.HasManhole ? "1 bộ" : "0", (p.HasManhole ? 180.0 : 0.0).ToString("N0") },
                new[] { "4", "Ống nhánh quá trình (Nozzles N1-N4)", "A106B / A105", "DN100 / DN50 SCH40 + Mặt bích WNRF", $"{p.ProcessNozzleCount} bộ", (p.ProcessNozzleCount * 45.0).ToString("N0") },
                new[] { "5", "Chân đỡ bồn (Saddle / Legs)", "SS400 / Q235B", "Bản mã t=20mm, gân t=16mm, đệm lót t=12mm", p.Type == VesselType.Horizontal ? "2 bộ" : "4 chân", calc.SupportsWeightKg.ToString("N0") },
                new[] { "6", "Tai cẩu nâng hạ (Lifting Lugs)", "SS400", "Thép tấm t=25mm gia cường góc", "2 bộ", "35" },
                new[] { "7", "Bu lông, đai ốc, gioăng đệm", "A193-B7 / PTFE", "Trọn bộ cho các mặt bích và cửa người", "1 lô", "25" },
                new[] { "-", "TỔNG TRỌNG LƯỢNG KHÔNG TẢI (EMPTY WEIGHT)", "-", "-", "-", calc.EmptyWeightKg.ToString("N0") },
                new[] { "-", "TRỌNG LƯỢNG KHI THỬ NƯỚC ÁP LỰC (HYDRO TEST)", "-", "Thử áp 1.3 x P_design", "-", calc.HydroTestWeightKg.ToString("N0") },
                new[] { "-", "TRỌNG LƯỢNG LÀM VIỆC TIÊU CHUẨN (OPERATING)", "-", "Chứa đầy môi chất công tác", "-", calc.OperatingWeightKg.ToString("N0") }
            };

            return TableHelper.CreateTable(db, tr, insertPoint, title, headers, rows, 3.5, 9.0, 50.0);
        }

        public static void ExportToCsv(string filePath, GeneratedVesselModel model)
        {
            var p = model.Params;
            var calc = model.CalcResult;

            string title = $"BẢNG DỰ TOÁN & BÓC TÁCH VẬT TƯ BỒN ÁP LỰC {p.TargetVolumeM3}m3";
            string[] headers = { "STT", "Hạng mục", "Vật liệu", "Quy cách phôi", "Đơn vị", "Số lượng", "Khối lượng (kg)" };

            double meanDia = p.InnerDiameter + calc.NominalShellThickness;
            double shellBlankLength = Math.PI * meanDia;
            double headBlankDia = p.InnerDiameter * 1.22;

            var rows = new List<string[]>
            {
                new[] { "1", "Tôn cuộn thân bồn", "SA-516 Gr.70", $"{shellBlankLength:F0} x {p.ShellLength:F0} x {calc.NominalShellThickness:F0} mm", "Tấm", "1", calc.ShellWeightKg.ToString("F0") },
                new[] { "2", "Chỏm cầu 2:1", "SA-516 Gr.70", $"Phôi dập Phi {headBlankDia:F0} x {calc.NominalHeadThickness:F0} mm", "Cái", "2", calc.HeadsWeightKg.ToString("F0") },
                new[] { "3", "Cửa người chui DN500", "A105 / A106B", "Ống Phi 508 + Mặt bích + Nắp mù", "Bộ", p.HasManhole ? "1" : "0", (p.HasManhole ? 180.0 : 0.0).ToString("F0") },
                new[] { "4", "Các ống nhánh Nozzles", "A106B / A105", "DN100 / DN50 WNRF Class 150", "Bộ", p.ProcessNozzleCount.ToString(), (p.ProcessNozzleCount * 45.0).ToString("F0") },
                new[] { "5", "Chân đỡ yên ngựa", "SS400", "Bản mã t=20mm, đệm lót t=12mm", "Bộ", "2", calc.SupportsWeightKg.ToString("F0") },
                new[] { "6", "Tai cẩu bốc xếp", "SS400", "Thép tấm t=25mm", "Bộ", "2", "35" },
                new[] { "", "TỔNG KHỐI LƯỢNG BỒN KHÔ (KG)", "", "", "", "", calc.EmptyWeightKg.ToString("F0") },
                new[] { "", "KHỐI LƯỢNG THỬ ÁP LỰC NƯỚC (KG)", "", "", "", "", calc.HydroTestWeightKg.ToString("F0") },
                new[] { "", "KHỐI LƯỢNG VẬN HÀNH (KG)", "", "", "", "", calc.OperatingWeightKg.ToString("F0") }
            };

            CsvExporter.Export(filePath, title, headers, rows);
        }
    }
}
