using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AutoCAD.Shared.Localization;
using AutoCAD.Shared.UI;
using Cad.Contracts.PressureVessel;
using PressureVessel.Core;

namespace PressureVessel.UI
{
    public partial class VesselDesignerControl : UserControl
    {
        private GeneratedVesselModel? _currentModel;

        public VesselDesignerControl()
        {
            InitializeComponent();
            LocalizationService.Attach(this);
        }

        private VesselInputParams BuildParamsFromUi()
        {
            return new VesselInputParams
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
        }

        private void BtnGen3D_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn điểm đặt bồn áp lực 3D (Insertion Point): ", out var origin))
                    return;

                var p = BuildParamsFromUi();
                var calc = VesselStandards.CalculateVessel(p);

                _currentModel = CadInteractionHelper.RunInTransaction(
                    (db, tr) => Solid3dGenerator.Generate3DModel(db, tr, p, calc, origin),
                    "VESSEL_GEN3D");

                if (_currentModel == null) return;

                TxtLog.Text = EnglishPresentation.Display($"=== KẾT QUẢ ASME VIII & MÔ HÌNH 3D SOLID ===\n" +
                              $"- Kiểu: {p.Type} | Chỏm: {p.Head}\n" +
                              $"- Thể tích: {calc.ActualVolumeM3:F2} m³ (Di={p.InnerDiameter:F0} mm, L={p.ShellLength:F0} mm)\n" +
                              $"- Vỏ t_req={calc.RequiredShellThickness:F2} => t_nom={calc.NominalShellThickness:F0} mm\n" +
                              $"- Chỏm t_req={calc.RequiredHeadThickness:F2} => t_nom={calc.NominalHeadThickness:F0} mm\n" +
                              $"- Khối lượng khô: {calc.EmptyWeightKg:N0} kg | Thử thủy lực: {calc.HydroTestWeightKg:N0} kg\n");
            }
            catch (Exception ex)
            {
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

            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn điểm đặt Bản vẽ 2D (Front View & Dimensions): ", out var pt))
                    return;

                CadInteractionHelper.RunInTransaction(
                    (db, tr) => Drafting2dEngine.Generate2DDrawing(db, tr, _currentModel, pt),
                    "VESSEL_DRAW2D");

                TxtLog.Text += $"\n=== ĐÃ SINH BẢN VẼ 2D & KÍCH THƯỚC ===\n";
            }
            catch (Exception ex)
            {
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

            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn điểm đặt Bảng Bóc Tách Vật Tư (BOM Table) trong CAD: ", out var pt))
                    return;

                CadInteractionHelper.RunInTransaction(
                    (db, tr) => BomGenerator.InsertBomTable(db, tr, pt, _currentModel),
                    "VESSEL_BOM");

                string exportFolder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string csvPath = Path.Combine(exportFolder, $"BOM_BonApLuc_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                BomGenerator.ExportToCsv(csvPath, _currentModel);

                TxtLog.Text += $"\n=== ĐÃ XUẤT BOM VẬT TƯ ===\n- CSV: {csvPath}\n";
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi xuất BOM: {ex.Message}");
            }
        }
    }
}
