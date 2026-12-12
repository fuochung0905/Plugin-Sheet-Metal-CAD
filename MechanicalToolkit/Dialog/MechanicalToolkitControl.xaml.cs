using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AutoCAD.Shared.Localization;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;
using Cad.Contracts.Mechanical;
using MechanicalToolkit.Core;

namespace MechanicalToolkit.UI
{
    public partial class MechanicalToolkitControl : UserControl
    {
        private bool _initializingLang;

        public MechanicalToolkitControl()
        {
            InitializeComponent();
            LocalizationService.Attach(this);
            _initializingLang = true;
            if (CmbLanguage != null)
            {
                CmbLanguage.SelectedIndex = LocalizationService.CurrentLanguage == "en" ? 1 : 0;
            }
            _initializingLang = false;
        }

        private void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_initializingLang || CmbLanguage == null) return;
            string lang = CmbLanguage.SelectedIndex == 1 ? "en" : "vi";
            LocalizationService.SetLanguage(lang);
            RibbonBuilder.BuildRibbonTabs();
        }

        private void CmbBoltSize_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TxtBoltDia == null) return;
            double[] dias = { 6.0, 8.0, 10.0, 12.0, 16.0, 20.0, 24.0 };
            int idx = CmbBoltSize.SelectedIndex;
            if (idx >= 0 && idx < dias.Length)
            {
                TxtBoltDia.Text = dias[idx].ToString("F1", CultureInfo.InvariantCulture);
            }
        }

        private void BtnInsertHole_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn tâm đặt lỗ (Pick hole center point): ", out var pt))
                    return;

                var p = new HoleParameters
                {
                    Type = (HoleType)CmbHoleType.SelectedIndex,
                    Diameter = double.Parse(TxtHoleDia.Text, CultureInfo.InvariantCulture),
                    Depth = double.Parse(TxtHoleDepth.Text, CultureInfo.InvariantCulture),
                    CboreDiameter = double.Parse(TxtCboreDia.Text, CultureInfo.InvariantCulture),
                    CboreDepth = double.Parse(TxtCboreDepth.Text, CultureInfo.InvariantCulture),
                    Is3D = ChkHole3D.IsChecked == true
                };

                CadInteractionHelper.RunInTransaction(
                    (db, tr) => HoleGenerator.GenerateHole(db, tr, p, pt),
                    "HOLE_GEN");

                TxtLog.Text = EnglishPresentation.Display($"[HOLE_GEN] Đã chèn lỗ {p.Type}: d={p.Diameter}mm, L={p.Depth}mm tại ({pt.X:F1}, {pt.Y:F1}).");
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnInsertBolt_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn điểm chèn cụm bu lông (Pick bolt insertion point): ", out var pt))
                    return;

                var p = new BoltParameters
                {
                    NominalDiameter = double.Parse(TxtBoltDia.Text, CultureInfo.InvariantCulture),
                    Length = double.Parse(TxtBoltLength.Text, CultureInfo.InvariantCulture),
                    IncludeNut = ChkNut.IsChecked == true,
                    IncludeWasher = ChkWasher.IsChecked == true,
                    Is3D = ChkBolt3D.IsChecked == true
                };

                CadInteractionHelper.RunInTransaction(
                    (db, tr) => FastenerGenerator.GenerateBoltAssembly(db, tr, p, pt),
                    "BOLT_GEN");

                TxtLog.Text = EnglishPresentation.Display($"[BOLT_GEN] Đã chèn bu lông M{p.NominalDiameter:F0}x{p.Length:F0}mm.");
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnCreateFlange_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn tâm đặt mặt bích (Pick flange center point): ", out var pt))
                    return;

                var p = new FlangePatternParams
                {
                    OuterDiameter = double.Parse(TxtFlangeOD.Text, CultureInfo.InvariantCulture),
                    InnerDiameter = double.Parse(TxtFlangeID.Text, CultureInfo.InvariantCulture),
                    PCD = double.Parse(TxtFlangePCD.Text, CultureInfo.InvariantCulture),
                    HoleCount = int.Parse(TxtHoleCount.Text, CultureInfo.InvariantCulture),
                    HoleDiameter = double.Parse(TxtFlangeHoleDia.Text, CultureInfo.InvariantCulture),
                    Thickness = double.Parse(TxtFlangeThick.Text, CultureInfo.InvariantCulture),
                    Is3D = ChkFlange3D.IsChecked == true
                };

                CadInteractionHelper.RunInTransaction(
                    (db, tr) => FlangePatternEngine.GenerateFlangeWithHoles(db, tr, p, pt),
                    "FLANGE_GEN");

                TxtLog.Text = EnglishPresentation.Display($"[FLANGE_GEN] Đã tạo mặt bích OD={p.OuterDiameter:F0}, PCD={p.PCD:F0} ({p.HoleCount} lỗ).");
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnGenerateShaft_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptPoint("\nChọn điểm đầu trục bậc (Pick shaft starting point): ", out var pt))
                    return;

                var segments = ParseShaftSegments(TxtShaftConfig.Text);
                CadInteractionHelper.RunInTransaction(
                    (db, tr) => ShaftGenerator.GenerateShaft(db, tr, segments, pt, ChkShaft3D.IsChecked == true),
                    "SHAFT_GEN");

                TxtLog.Text = EnglishPresentation.Display($"[SHAFT_GEN] Đã tạo trục bậc {segments.Count} đoạn.");
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private static List<ShaftSegment> ParseShaftSegments(string config)
        {
            var segments = new List<ShaftSegment>();
            var parts = config.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);

            foreach (var p in parts)
            {
                string clean = p.Trim().ToUpperInvariant();
                int dIdx = clean.IndexOf('D');
                int xIdx = clean.IndexOf('X');
                int lIdx = clean.IndexOf('L');

                if (dIdx >= 0 && xIdx > dIdx)
                {
                    string dStr = clean.Substring(dIdx + 1, xIdx - dIdx - 1);
                    string lStr = lIdx > xIdx ? clean.Substring(lIdx + 1) : clean.Substring(xIdx + 1);

                    if (double.TryParse(dStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double dia) &&
                        double.TryParse(lStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double len))
                    {
                        segments.Add(new ShaftSegment { Diameter = dia, Length = len });
                    }
                }
            }

            if (segments.Count == 0)
            {
                segments.Add(new ShaftSegment { Diameter = 30, Length = 40 });
                segments.Add(new ShaftSegment { Diameter = 40, Length = 60 });
                segments.Add(new ShaftSegment { Diameter = 50, Length = 80 });
                segments.Add(new ShaftSegment { Diameter = 35, Length = 30 });
            }

            return segments;
        }

        private void BtnAutoCenterline_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptSelection("\nChọn các đường tròn/cung tròn để vẽ đường tâm tự động: ", out var ids))
                    return;

                int count = CadInteractionHelper.RunInTransaction(
                    (db, tr) => AutoDraftingEngine.GenerateCenterlines(db, tr, ids),
                    "AUTO_CENTERLINE");

                TxtLog.Text = EnglishPresentation.Display($"[AUTO_CENTERLINE] Đã vẽ đường tâm cho {count} đường tròn/cung tròn.");
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnAutoDim_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptSelection("\nChọn các biên dạng chi tiết để tự động ghi kích thước: ", out var ids))
                    return;

                int count = CadInteractionHelper.RunInTransaction(
                    (db, tr) => AutoDraftingEngine.GenerateDimensions(db, tr, ids),
                    "AUTO_DIM");

                TxtLog.Text = EnglishPresentation.Display($"[AUTO_DIM] Đã gắn {count} đường kích thước.");
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnQualityCheck_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptSelection("\nChọn vùng bản vẽ cần kiểm tra chất lượng: ", out var ids))
                    return;

                var report = CadInteractionHelper.RunInTransaction(
                    (db, tr) => DrawingQualityChecker.InspectDrawing(db, tr, ids));

                if (report == null) return;

                TxtLog.Text = EnglishPresentation.Display($"=== KẾT QUẢ KIỂM TRA BẢN VẼ ===\n" +
                              $"- Tổng đối tượng: {report.TotalInspected}\n" +
                              $"- Nét trùng: {report.DuplicateCount} | Nét hở: {report.OpenProfileCount} | Layer '0': {report.ZeroLayerCount}\n\n" +
                              string.Join("\n", report.Findings));
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnRunComponentCmd_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string cmd && !string.IsNullOrWhiteSpace(cmd))
            {
                CadInteractionHelper.FocusEditor();
                CadInteractionHelper.ActiveDocument?.SendStringToExecute(cmd + " ", true, false, false);
            }
        }
    }
}
