using AutoCAD.Shared.Localization;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Cad.Contracts.Mechanical;
using MechanicalToolkit.Core;
using AutoCAD.Shared.UI;

namespace MechanicalToolkit.UI
{
    public partial class MechanicalToolkitWindow : Window
    {
        public MechanicalToolkitWindow()
        {
            InitializeComponent();
        }

        private void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Language selection (VI / EN)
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
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn tâm đặt lỗ (Pick hole center point): ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

                var p = new HoleParameters
                {
                    Type = (HoleType)CmbHoleType.SelectedIndex,
                    Diameter = double.Parse(TxtHoleDia.Text, CultureInfo.InvariantCulture),
                    Depth = double.Parse(TxtHoleDepth.Text, CultureInfo.InvariantCulture),
                    CboreDiameter = double.Parse(TxtCboreDia.Text, CultureInfo.InvariantCulture),
                    CboreDepth = double.Parse(TxtCboreDepth.Text, CultureInfo.InvariantCulture),
                    Is3D = ChkHole3D.IsChecked == true
                };

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    HoleGenerator.GenerateHole(doc.Database, tr, p, ptPrompt.Value);
                    tr.Commit();
                }

                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"[HOLE_GEN] Đã chèn lỗ {p.Type}: d={p.Diameter}mm, L={p.Depth}mm tại ({ptPrompt.Value.X:F1}, {ptPrompt.Value.Y:F1}).");
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnInsertBolt_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn điểm chèn cụm bu lông (Pick bolt insertion point): ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

                var p = new BoltParameters
                {
                    NominalDiameter = double.Parse(TxtBoltDia.Text, CultureInfo.InvariantCulture),
                    Length = double.Parse(TxtBoltLength.Text, CultureInfo.InvariantCulture),
                    IncludeNut = ChkNut.IsChecked == true,
                    IncludeWasher = ChkWasher.IsChecked == true,
                    Is3D = ChkBolt3D.IsChecked == true
                };

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    FastenerGenerator.GenerateBoltAssembly(doc.Database, tr, p, ptPrompt.Value);
                    tr.Commit();
                }

                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"[BOLT_GEN] Đã chèn bu lông M{p.NominalDiameter:F0}x{p.Length:F0}mm (Nut={p.IncludeNut}, Washer={p.IncludeWasher}).");
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnCreateFlange_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn tâm đặt mặt bích (Pick flange center point): ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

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

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    FlangePatternEngine.GenerateFlangeWithHoles(doc.Database, tr, p, ptPrompt.Value);
                    tr.Commit();
                }

                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"[FLANGE_GEN] Đã tạo mặt bích OD={p.OuterDiameter:F0}, ID={p.InnerDiameter:F0}, PCD={p.PCD:F0} với {p.HoleCount} lỗ phi {p.HoleDiameter:F0}mm.");
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnGenerateShaft_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var ptPrompt = ed.GetPointWcs("\nChọn điểm đầu trục bậc (Pick shaft starting point): ");
                if (ptPrompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

                // Parse segment string e.g. "D30xL40, D40xL60, D50xL80, D35xL30"
                string config = TxtShaftConfig.Text;
                var segments = new List<ShaftSegment>();
                var parts = config.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);

                foreach (var p in parts)
                {
                    string clean = p.Trim().ToUpperInvariant();
                    // Extract D and L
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
                    // Fallback default
                    segments.Add(new ShaftSegment { Diameter = 30, Length = 40 });
                    segments.Add(new ShaftSegment { Diameter = 40, Length = 60 });
                    segments.Add(new ShaftSegment { Diameter = 50, Length = 80 });
                    segments.Add(new ShaftSegment { Diameter = 35, Length = 30 });
                }

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    ShaftGenerator.GenerateShaft(doc.Database, tr, segments, ptPrompt.Value, ChkShaft3D.IsChecked == true);
                    tr.Commit();
                }

                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"[SHAFT_GEN] Đã tạo trục bậc gồm {segments.Count} đoạn trục thành công!");
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnAutoCenterline_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các đường tròn/cung tròn để vẽ đường tâm tự động: " });
                if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null)
                {
                    this.Show();
                    return;
                }

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    int count = AutoDraftingEngine.GenerateCenterlines(doc.Database, tr, selPrompt.Value.GetObjectIds());
                    tr.Commit();

                    this.Show();
                    TxtLog.Text = EnglishPresentation.Display($"[AUTO_CENTERLINE] Đã tự động vẽ đường tâm cho {count} đường tròn/cung tròn trên layer MECH_CENTERLINE!");
                }
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnAutoDim_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn các biên dạng chi tiết để tự động ghi kích thước: " });
                if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null)
                {
                    this.Show();
                    return;
                }

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    int count = AutoDraftingEngine.GenerateDimensions(doc.Database, tr, selPrompt.Value.GetObjectIds());
                    tr.Commit();

                    this.Show();
                    TxtLog.Text = EnglishPresentation.Display($"[AUTO_DIM] Đã tự động gắn {count} đường kích thước trên layer MECH_DIMENSION!");
                }
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnQualityCheck_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var selPrompt = ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nChọn vùng bản vẽ cần kiểm tra chất lượng (Drawing Inspection): " });
                if (selPrompt.Status != PromptStatus.OK || selPrompt.Value == null)
                {
                    this.Show();
                    return;
                }

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var report = DrawingQualityChecker.InspectDrawing(doc.Database, tr, selPrompt.Value.GetObjectIds());
                    tr.Commit();

                    this.Show();
                    TxtLog.Text = EnglishPresentation.Display($"=== KẾT QUẢ KIỂM TRA CHẤT LƯỢNG BẢN VẼ ===\n" +
                                  $"- Tổng số đối tượng rà soát: {report.TotalInspected}\n" +
                                  $"- Số nét trùng đè phát hiện: {report.DuplicateCount}\n" +
                                  $"- Số biên dạng hở (Open profiles): {report.OpenProfileCount}\n" +
                                  $"- Số đối tượng nằm trên Layer '0': {report.ZeroLayerCount}\n\n" +
                                  $"Chi tiết phát hiện:\n" + string.Join("\n", report.Findings));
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
