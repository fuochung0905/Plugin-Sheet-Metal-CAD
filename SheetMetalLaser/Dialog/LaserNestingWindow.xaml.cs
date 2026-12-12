using AutoCAD.Shared.Localization;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.SheetMetal;
using SheetMetalLaser.Core;
using AutoCAD.Shared.UI;

namespace SheetMetalLaser.UI
{
    public partial class LaserNestingWindow : Window
    {
        private List<PartProfile> _extractedParts = new();
        private NestingResult? _nestingResult;

        public LaserNestingWindow()
        {
            InitializeComponent();
        }

        private void CmbSheetPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TxtSheetW == null || TxtSheetH == null) return;
            switch (CmbSheetPreset.SelectedIndex)
            {
                case 0: // 1200 x 2400
                    TxtSheetW.Text = "2400";
                    TxtSheetH.Text = "1200";
                    break;
                case 1: // 1500 x 3000
                    TxtSheetW.Text = "3000";
                    TxtSheetH.Text = "1500";
                    break;
                case 2: // 1250 x 2500
                    TxtSheetW.Text = "2500";
                    TxtSheetH.Text = "1250";
                    break;
            }
        }

        private void BtnClean_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var selPrompt = ed.GetSelection(new PromptSelectionOptions
                {
                    MessageForAdding = "\nChọn các đối tượng hình học cần bóc tách (Lines, Arcs, Polylines, Circles): "
                });

                if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null)
                {
                    this.Show();
                    TxtLog.Text = EnglishPresentation.Display("Hủy thao tác chọn đối tượng.");
                    return;
                }

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var cleanRes = ContourOptimizer.CleanAndExtractProfiles(doc.Database, tr, selPrompt.Value.GetObjectIds());
                    _extractedParts = cleanRes.ExtractedParts;

                    tr.Commit();

                    this.Show();
                    TxtLog.Text = EnglishPresentation.Display($"=== KẾT QUẢ DỌN NÉT VÀ BÓC TÁCH BẢN VẼ ===\n" +
                                  $"- Tổng số đối tượng rà soát: {cleanRes.CleanedCount}\n" +
                                  $"- Số vòng cắt khép kín hợp lệ: {cleanRes.JoinedPolylineCount}\n" +
                                  $"- Số chi tiết (Parts) tách được: {_extractedParts.Count}\n" +
                                  $"- Cảnh báo nét hở (Open contour): {cleanRes.OpenContourWarnings}\n\n" +
                                  $"Danh sách chi tiết:\n");

                    int i = 1;
                    foreach (var p in _extractedParts)
                    {
                        TxtLog.Text += $" {i++}. {p.Name}: Kích thước {p.Width:F0}x{p.Height:F0} mm | Mét cắt: {p.TotalCutLength / 1000.0:F2} m | Số lỗ mồi: {p.PierceCount}\n";
                    }
                }
            }
            catch (Exception ex)
            {
                this.Show();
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

            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn điểm gốc đặt tấm phôi xếp hình (Sheet Origin): ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

                double sheetW = double.Parse(TxtSheetW.Text, CultureInfo.InvariantCulture);
                double sheetH = double.Parse(TxtSheetH.Text, CultureInfo.InvariantCulture);
                double margin = double.Parse(TxtMargin.Text, CultureInfo.InvariantCulture);
                double spacing = double.Parse(TxtSpacing.Text, CultureInfo.InvariantCulture);

                var config = new SheetConfig
                {
                    SheetWidth = sheetW,
                    SheetHeight = sheetH,
                    Margin = margin,
                    PartSpacing = spacing,
                    AllowRotation = true
                };

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    _nestingResult = NestingEngine.NestParts(doc.Database, tr, _extractedParts, config, ptPrompt.Value);
                    tr.Commit();
                }

                this.Show();
                TxtLog.Text += $"\n=== KẾT QUẢ XẾP PHÔI NESTING ===\n" +
                              $"- Số lượng tấm tôn cần dùng: {_nestingResult.TotalSheetsUsed} tấm\n" +
                              $"- Tổng số phôi đã xếp: {_nestingResult.TotalPartsPlaced} chi tiết\n" +
                              $"- Diện tích phôi thực tế: {_nestingResult.PartsAreaTotal:F2} m²\n" +
                              $"- Tổng diện tích tôn sử dụng: {_nestingResult.SheetAreaTotal:F2} m²\n" +
                              $"- Hiệu suất sử dụng tôn (Nesting Yield): {_nestingResult.UtilizationRate:F1}%\n" +
                              $"- Tỷ lệ phế liệu (Scrap Rate): {100.0 - _nestingResult.UtilizationRate:F1}%\n";
            }
            catch (Exception ex)
            {
                this.Show();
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

            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn điểm đặt Bảng Báo Giá trên bản vẽ: ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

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

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    LaserQuotationEngine.InsertQuotationTable(doc.Database, tr, ptPrompt.Value, report, param, _extractedParts);
                    tr.Commit();
                }

                // Export to CSV file on Desktop or Document folder
                string exportFolder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string csvPath = Path.Combine(exportFolder, $"BaoGia_Laser_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                LaserQuotationEngine.ExportToCsv(csvPath, report, param, _extractedParts);

                this.Show();
                TxtLog.Text += $"\n=== BÁO GIÁ ĐÃ XUẤT THÀNH CÔNG ===\n" +
                              $"- Tổng mét cắt Laser: {report.TotalCutLengthMeters:F2} m\n" +
                              $"- Số lần đâm thủng: {report.TotalPierces} lỗ\n" +
                              $"- Khối lượng tôn thô: {report.GrossWeightKg:F1} kg\n" +
                              $"- Tiền tôn phôi: {report.MaterialCost:N0} VNĐ\n" +
                              $"- Tiền cắt Laser: {report.CuttingCost:N0} VNĐ\n" +
                              $"- Tiền mồi đâm thủng: {report.PiercingCost:N0} VNĐ\n" +
                              (param.IncludePainting ? $"- Tiền sơn tĩnh điện: {report.PaintingCost:N0} VNĐ\n" : "") +
                              $"==> TỔNG CỘNG: {report.TotalCost:N0} VNĐ\n" +
                              $"- Đã chèn AutoCAD Table vào bản vẽ!\n" +
                              $"- Đã xuất file Excel/CSV: {csvPath}\n";
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnUnfold_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn điểm đặt hình trải phẳng chi tiết chấn: ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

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

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var res = SheetMetalUnfolder.CalculateAndGenerateBlank(doc.Database, tr, param, ptPrompt.Value);
                    tr.Commit();

                    this.Show();
                    TxtLog.Text += $"\n=== KẾT QUẢ TRẢI PHẲNG CHẤN GẤP ===\n" +
                                  $"- Chiều dày T: {param.Thickness:F1} mm | Bán kính R: {param.BendRadius:F1} mm\n" +
                                  $"- Góc chấn: {param.BendAngleDeg:F0}° | Hệ số K: {param.KFactor:F2}\n" +
                                  $"- Độ giãn dài chấn (Bend Allowance): {res.BendAllowance:F2} mm\n" +
                                  $"- Chiều dài phôi phẳng khai triển: {res.DevelopedLength:F2} mm\n" +
                                  $"- Đã vẽ biên dạng phôi + đường tim chấn trên layer LASER_BEND_LINES!\n";
                }
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }
    }
}
