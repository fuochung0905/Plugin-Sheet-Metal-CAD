using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AutoCAD.Shared.Localization;
using AutoCAD.Shared.UI;
using Cad.Contracts.SheetMetal;
using SheetMetalLaser.Core;

namespace SheetMetalLaser.UI
{
    public partial class LaserNestingControl : UserControl
    {
        private List<PartProfile> _extractedParts = new();
        private NestingResult? _nestingResult;

        public LaserNestingControl()
        {
            InitializeComponent();
            LocalizationService.Attach(this);
        }

        private void CmbSheetPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TxtSheetW == null || TxtSheetH == null) return;
            switch (CmbSheetPreset.SelectedIndex)
            {
                case 0:
                    TxtSheetW.Text = "2400";
                    TxtSheetH.Text = "1200";
                    break;
                case 1:
                    TxtSheetW.Text = "3000";
                    TxtSheetH.Text = "1500";
                    break;
                case 2:
                    TxtSheetW.Text = "2500";
                    TxtSheetH.Text = "1250";
                    break;
            }
        }

        private void BtnClean_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptSelection("\nChọn các đối tượng hình học cần bóc tách (Lines, Arcs, Polylines, Circles): ", out var ids))
                {
                    TxtLog.Text = EnglishPresentation.Display("Hủy thao tác chọn đối tượng.");
                    return;
                }

                var cleanRes = CadInteractionHelper.RunInTransaction(
                    (db, tr) => ContourOptimizer.CleanAndExtractProfiles(db, tr, ids),
                    "LASER_CLEAN");

                if (cleanRes == null) return;
                _extractedParts = cleanRes.ExtractedParts;

                TxtLog.Text = EnglishPresentation.Display($"=== KẾT QUẢ DỌN NÉT VÀ BÓC TÁCH BẢN VẼ ===\n" +
                              $"- Tổng số đối tượng rà soát: {cleanRes.CleanedCount}\n" +
                              $"- Số vòng cắt khép kín hợp lệ: {cleanRes.JoinedPolylineCount}\n" +
                              $"- Số chi tiết (Parts) tách được: {_extractedParts.Count}\n" +
                              $"- Cảnh báo nét hở (Open contour): {cleanRes.OpenContourWarnings}\n\n" +
                              $"Danh sách chi tiết:\n");

                int i = 1;
                foreach (var p in _extractedParts)
                {
                    TxtLog.Text += $" {i++}. {p.Name}: {p.Width:F0}x{p.Height:F0} mm | Mét cắt: {p.TotalCutLength / 1000.0:F2} m | Lỗ mồi: {p.PierceCount}\n";
                }
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnNest_Click(object sender, RoutedEventArgs e)
        {
            if (_extractedParts.Count == 0)
            {
                MessageBox.Show(EnglishPresentation.Display("Vui lòng quét chọn chi tiết trước khi xếp phôi!"), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn điểm gốc đặt tấm phôi xếp hình (Sheet Origin): ", out var origin))
                    return;

                var config = new SheetConfig
                {
                    SheetWidth = double.Parse(TxtSheetW.Text, CultureInfo.InvariantCulture),
                    SheetHeight = double.Parse(TxtSheetH.Text, CultureInfo.InvariantCulture),
                    Margin = double.Parse(TxtMargin.Text, CultureInfo.InvariantCulture),
                    PartSpacing = double.Parse(TxtSpacing.Text, CultureInfo.InvariantCulture),
                    AllowRotation = true
                };

                _nestingResult = CadInteractionHelper.RunInTransaction(
                    (db, tr) => NestingEngine.NestParts(db, tr, _extractedParts, config, origin),
                    "LASER_NEST");

                if (_nestingResult == null) return;

                TxtLog.Text += $"\n=== KẾT QUẢ XẾP PHÔI NESTING ===\n" +
                              $"- Số lượng tấm tôn: {_nestingResult.TotalSheetsUsed} tấm\n" +
                              $"- Tổng phôi đã xếp: {_nestingResult.TotalPartsPlaced} chi tiết\n" +
                              $"- Diện tích phôi: {_nestingResult.PartsAreaTotal:F2} m² | Tôn: {_nestingResult.SheetAreaTotal:F2} m²\n" +
                              $"- Hiệu suất sử dụng tôn: {_nestingResult.UtilizationRate:F1}%\n";
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnQuote_Click(object sender, RoutedEventArgs e)
        {
            if (_extractedParts.Count == 0)
            {
                MessageBox.Show(EnglishPresentation.Display("Vui lòng bóc tách bản vẽ trước khi xuất báo giá!"), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn điểm đặt Bảng Báo Giá trên bản vẽ: ", out var pt))
                    return;

                var param = new QuotationParameters
                {
                    MaterialName = ((ComboBoxItem)CmbMaterial.SelectedItem).Content.ToString()!,
                    Thickness = double.Parse(TxtThickness.Text, CultureInfo.InvariantCulture),
                    MetalPricePerKg = double.Parse(TxtPriceKg.Text, CultureInfo.InvariantCulture),
                    CutPricePerMeter = double.Parse(TxtPriceCut.Text, CultureInfo.InvariantCulture),
                    PiercePrice = double.Parse(TxtPricePierce.Text, CultureInfo.InvariantCulture),
                    BendPricePerBend = double.TryParse(TxtPriceBend.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double bendPrice) ? bendPrice : 5000.0,
                    PaintPricePerM2 = double.Parse(TxtPricePaint.Text, CultureInfo.InvariantCulture),
                    IncludePainting = ChkPaint.IsChecked == true
                };

                if (param.MaterialName.Contains("Nhôm")) param.Density = 2700;
                else if (param.MaterialName.Contains("Inox")) param.Density = 7930;
                else param.Density = 7850;

                var report = LaserQuotationEngine.CalculateQuotation(_extractedParts, _nestingResult, param);

                CadInteractionHelper.RunInTransaction(
                    (db, tr) => LaserQuotationEngine.InsertQuotationTable(db, tr, pt, report, param, _extractedParts),
                    "LASER_QUOTE");

                string exportFolder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string csvPath = Path.Combine(exportFolder, $"BaoGia_Laser_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                LaserQuotationEngine.ExportToCsv(csvPath, report, param, _extractedParts);

                TxtLog.Text += $"\n=== BÁO GIÁ ĐÃ XUẤT THÀNH CÔNG ===\n" +
                              $"- Tổng mét cắt: {report.TotalCutLengthMeters:F2} m | Mồi lỗ: {report.TotalPierces}\n" +
                              $"- Khối lượng thô: {report.GrossWeightKg:F1} kg | Tổng cộng: {report.TotalCost:N0} VNĐ\n" +
                              $"- CSV: {csvPath}\n";
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnUnfold_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn điểm đặt hình trải phẳng chi tiết chấn: ", out var pt))
                    return;

                var param = new BendParameter
                {
                    Thickness = double.Parse(TxtThickness.Text, CultureInfo.InvariantCulture),
                    BendRadius = 2.0,
                    BendAngleDeg = 90.0,
                    KFactor = double.Parse(TxtKFactor.Text, CultureInfo.InvariantCulture),
                    Flange1Length = 100.0,
                    Flange2Length = 80.0,
                    Width = 150.0
                };

                var res = CadInteractionHelper.RunInTransaction(
                    (db, tr) => SheetMetalUnfolder.CalculateAndGenerateBlank(db, tr, param, pt),
                    "LASER_UNFOLD");

                if (res == null) return;

                TxtLog.Text += $"\n=== KẾT QUẢ TRẢI PHẲNG CHẤN GẤP ===\n" +
                              $"- T={param.Thickness:F1} mm | R={param.BendRadius:F1} mm | K={param.KFactor:F2}\n" +
                              $"- BA={res.BendAllowance:F2} mm | Flat L={res.DevelopedLength:F2} mm\n";
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }
    }
}
