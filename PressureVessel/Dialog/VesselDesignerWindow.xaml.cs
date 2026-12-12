using AutoCAD.Shared.Localization;
using System;
using System.Globalization;
using System.IO;
using System.Windows;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.PressureVessel;
using PressureVessel.Core;
using AutoCAD.Shared.UI;

namespace PressureVessel.UI
{
    public partial class VesselDesignerWindow : Window
    {
        private GeneratedVesselModel? _currentModel;

        public VesselDesignerWindow()
        {
            InitializeComponent();
        }

        private VesselInputParams BuildParamsFromUi()
        {
            var p = new VesselInputParams
            {
                Type = (VesselType)CmbVesselType.SelectedIndex,
                Head = (HeadType)CmbHeadType.SelectedIndex,
                TargetVolumeM3 = double.Parse(TxtVolume.Text, CultureInfo.InvariantCulture),
                InnerDiameter = double.Parse(TxtDiameter.Text, CultureInfo.InvariantCulture),
                DesignPressureBar = double.Parse(TxtPressure.Text, CultureInfo.InvariantCulture),
                DesignTempC = double.Parse(TxtTemp.Text, CultureInfo.InvariantCulture),
                AllowableStressMPa = double.Parse(TxtStress.Text, CultureInfo.InvariantCulture),
                JointEfficiency = double.Parse(TxtJointE.Text, CultureInfo.InvariantCulture),
                CorrosionAllowance = double.Parse(TxtCA.Text, CultureInfo.InvariantCulture),
                ProcessNozzleCount = int.Parse(TxtNozzles.Text, CultureInfo.InvariantCulture),
                HasManhole = ChkManhole.IsChecked == true
            };
            return p;
        }

        private void BtnGen3D_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn điểm đặt bồn áp lực 3D (Insertion Point): ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

                var p = BuildParamsFromUi();
                var calc = VesselStandards.CalculateVessel(p);

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    _currentModel = Solid3dGenerator.Generate3DModel(doc.Database, tr, p, calc, ptPrompt.Value);
                    tr.Commit();
                }

                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"=== KẾT QUẢ TÍNH TOÁN ASME VIII & MÔ HÌNH 3D SOLID ===\n" +
                              $"- Kiểu bồn: {p.Type} | Kiểu chỏm: {p.Head}\n" +
                              $"- Thể tích thiết kế: {calc.ActualVolumeM3:F2} m³ (Đường kính trong Di = {p.InnerDiameter:F0} mm)\n" +
                              $"- Chiều dài thân trụ Shell L = {p.ShellLength:F0} mm | Chiều dài toàn bộ = {calc.OverallLength:F0} mm\n" +
                              $"- Áp suất tính toán P = {p.DesignPressureBar:F1} bar ({p.DesignPressureBar * 0.1:F2} MPa)\n" +
                              $"- Chiều dày thân yêu cầu: t_req = {calc.RequiredShellThickness:F2} mm => Chọn tôn danh nghĩa t_shell = {calc.NominalShellThickness:F0} mm\n" +
                              $"- Chiều dày chỏm yêu cầu: t_req = {calc.RequiredHeadThickness:F2} mm => Chọn chỏm dập t_head = {calc.NominalHeadThickness:F0} mm\n" +
                              $"\nBÓC TÁCH KHỐI LƯỢNG:\n" +
                              $"- Khối lượng thân bồn: {calc.ShellWeightKg:N0} kg\n" +
                              $"- Khối lượng 2 chỏm cầu: {calc.HeadsWeightKg:N0} kg\n" +
                              $"- Khối lượng ống nhánh & bích: {calc.NozzlesWeightKg:N0} kg\n" +
                              $"- Khối lượng chân đỡ: {calc.SupportsWeightKg:N0} kg\n" +
                              $"==> TỔNG KHỐI LƯỢNG KHÔ (EMPTY): {calc.EmptyWeightKg:N0} kg\n" +
                              $"==> KHỐI LƯỢNG THỬ ÁP THỦY LỰC: {calc.HydroTestWeightKg:N0} kg\n" +
                              $"\nĐã tạo thực thể Solid3d hoàn chỉnh trong ModelSpace!");
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi sinh mô hình: {ex.Message}");
            }
        }

        private void BtnDraw2D_Click(object sender, RoutedEventArgs e)
        {
            if (_currentModel == null)
            {
                MessageBox.Show(EnglishPresentation.Display("Vui lòng tính toán và dựng 3D Solid trước!"), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn điểm đặt Bản vẽ 2D (Front View & Dimensions): ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    Drafting2dEngine.Generate2DDrawing(doc.Database, tr, _currentModel, ptPrompt.Value);
                    tr.Commit();
                }

                this.Show();
                TxtLog.Text += $"\n\n=== ĐÃ TỰ ĐỘNG SINH BẢN VẼ 2D & GHI KÍCH THƯỚC ===\n" +
                              $"- Đã vẽ đường bao thân bồn, chỏm cầu, nozzles, chân đỡ yên ngựa.\n" +
                              $"- Đã tự động đo kích thước chiều dài thân bồn, chiều dài tổng thể, đường kính, khoảng cách chân đỡ.\n" +
                              $"- Đã gắn chú thích tiêu chuẩn kỹ thuật thiết kế.\n";
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi sinh 2D: {ex.Message}");
            }
        }

        private void BtnExportBOM_Click(object sender, RoutedEventArgs e)
        {
            if (_currentModel == null)
            {
                MessageBox.Show(EnglishPresentation.Display("Vui lòng dựng mô hình trước khi xuất BOM!"), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn điểm đặt Bảng Bóc Tách Vật Tư (BOM Table) trong CAD: ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    BomGenerator.InsertBomTable(doc.Database, tr, ptPrompt.Value, _currentModel);
                    tr.Commit();
                }

                string exportFolder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string csvPath = Path.Combine(exportFolder, $"BOM_BonApLuc_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                BomGenerator.ExportToCsv(csvPath, _currentModel);

                this.Show();
                TxtLog.Text += $"\n\n=== ĐÃ XUẤT BOM VẬT TƯ THÀNH CÔNG ===\n" +
                              $"- Đã chèn AutoCAD Table vào bản vẽ ModelSpace!\n" +
                              $"- Đã xuất file Excel/CSV: {csvPath}\n" +
                              $"- Bao gồm kích thước khai triển tôn cuộn thân, quy cách phôi chỏm, danh mục bích và bu lông.\n";
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi xuất BOM: {ex.Message}");
            }
        }
    }
}
