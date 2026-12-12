using System.Linq;
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Localization;

namespace AutoCAD.Shared.UI
{
    public partial class AiAssistantControl : UserControl
    {
        public AiAssistantControl()
        {
            InitializeComponent();
            LocalizationService.Attach(this);
            LocalizationService.LanguageChanged += _ => Dispatcher.BeginInvoke(new Action(UpdateStatus));
            DrawingEventHub.ActiveDocumentChanged += (_, _) => Dispatcher.BeginInvoke(new Action(UpdateStatus));
            Loaded += (_, _) => UpdateStatus();
        }

        private void UpdateStatus()
        {
            try
            {
                var doc = CadInteractionHelper.ActiveDocument;
                string docName = doc != null && !string.IsNullOrEmpty(doc.Name)
                    ? Path.GetFileName(doc.Name)
                    : LocalizationService.T("Chưa mở bản vẽ", "No drawing open");
                TxtStatus.Text = LocalizationService.T(
                    $"Bản vẽ hiện tại: [{docName}] | PaletteSet & EventHub đang hoạt động.",
                    $"Active drawing: [{docName}] | PaletteSet & EventHub active.");

                var supa = Cad.Contracts.Common.SupabaseLicenseClient.LoadSession();
                if (supa != null && !string.IsNullOrEmpty(supa.Email))
                {
                    TxtAccountBanner.Text = EnglishPresentation.Display($"Google: {supa.Email}");
                }
                else
                {
                    var off = Cad.Contracts.Common.AccountLicenseService.LoadLocalLicense();
                    TxtAccountBanner.Text = EnglishPresentation.Display(off != null
                        ? $"Tài khoản: {off.Username} ({off.Expiry})"
                        : "Chưa kích hoạt tài khoản");
                }
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("AiAssistantControl.xaml", swallowedException);
                TxtStatus.Text = LocalizationService.T("Chưa mở bản vẽ", "No drawing open");
            }
        }

        private void BtnOpenWebPortal_Click(object sender, RoutedEventArgs e)
        {
            Cad.Contracts.Common.SupabaseLicenseClient.OpenWebPortal();
        }

        private void BtnLogoutDevice_Click(object sender, RoutedEventArgs e)
        {
            SendAutoCadCommand("ACCOUNT_LOGOUT");
            TxtAccountBanner.Text = EnglishPresentation.Display("Đã đăng xuất thiết bị này");
        }

        private static void SendAutoCadCommand(string command)
        {
            var doc = CadInteractionHelper.ActiveDocument;
            doc?.SendStringToExecute(command + " ", true, false, false);
        }

        private void BtnExecuteAiPrompt_Click(object sender, RoutedEventArgs e)
        {
            string prompt = TxtAiPrompt.Text.Trim().ToLowerInvariant();

            // Lệnh cụ thể trước (khớp từ khóa), nhóm chung sau
            string? direct = MatchDirectCommand(prompt);
            if (direct != null)
            {
                SendAutoCadCommand(direct);
                return;
            }

            if (prompt.Contains("dọn") || prompt.Contains("clean") || prompt.Contains("rác"))
            {
                SendAutoCadCommand("LASER_CLEAN");
            }
            else if (prompt.Contains("chấn") || prompt.Contains("unfold") || prompt.Contains("k-factor") || prompt.Contains("trải"))
            {
                SendAutoCadCommand("LASER_UNFOLD");
            }
            else if (prompt.Contains("laser") || prompt.Contains("cắt") || prompt.Contains("xếp phôi") || prompt.Contains("nesting") || prompt.Contains("tôn"))
            {
                PaletteSetManager.ShowTab("SheetMetal");
            }
            else if (prompt.Contains("lỗ") || prompt.Contains("bu lông") || prompt.Contains("bích") || prompt.Contains("trục") || prompt.Contains("thép") || prompt.Contains("ống"))
            {
                PaletteSetManager.ShowTab("Mechanical");
            }
            else if (prompt.Contains("cylinder") || prompt.Contains("primitive"))
            {
                SendAutoCadCommand("MESH_FITPRIMITIVES");
            }
            else if (prompt.Contains("mesh") || prompt.Contains("stl") || prompt.Contains("scan") || prompt.Contains("solid"))
            {
                PaletteSetManager.ShowTab("ScanToCad");
            }
            else if (prompt.Contains("bồn") || prompt.Contains("vessel") || prompt.Contains("silo") || prompt.Contains("áp lực") || prompt.Contains("asme"))
            {
                PaletteSetManager.ShowTab("PressureVessel");
            }
            else if (prompt.Contains("browser") || prompt.Contains("cây") || prompt.Contains("duyệt"))
            {
                PaletteSetManager.ShowTab("ProjectBrowser");
            }
            else if (prompt.Contains("shortcut") || prompt.Contains("lối tắt"))
            {
                SendAutoCadCommand("MAKESHORTCUT");
            }
            else
            {
                MessageBox.Show(EnglishPresentation.Display($"Đã nhận yêu cầu '{prompt}'. Bạn có thể chọn mở trực tiếp các tab bên dưới."), "Master CAD Suite", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BtnOpenLaser_Click(object sender, RoutedEventArgs e) => PaletteSetManager.ShowTab("SheetMetal");
        private void BtnCleanLaser_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("LASER_CLEAN");

        private void BtnOpenMech_Click(object sender, RoutedEventArgs e) => PaletteSetManager.ShowTab("Mechanical");

        private void BtnOpenMesh_Click(object sender, RoutedEventArgs e) => PaletteSetManager.ShowTab("ScanToCad");
        private void BtnFitPrimitives_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("MESH_FITPRIMITIVES");

        private void BtnOpenVessel_Click(object sender, RoutedEventArgs e) => PaletteSetManager.ShowTab("PressureVessel");
        private void BtnGenVessel3D_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("VESSEL_GEN3D");

        private void BtnOpenBrowser_Click(object sender, RoutedEventArgs e) => PaletteSetManager.ShowTab("ProjectBrowser");
        private void BtnRefreshRibbon_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("INITRIBBON");
        private void BtnCreateDesktopShortcut_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("MAKESHORTCUT");
        /// <summary>Tìm lệnh theo từ khóa tiếng Việt (không phải AI): trả về tên lệnh hoặc null.</summary>
        private static string? MatchDirectCommand(string prompt)
        {
            bool Has(params string[] keys) => keys.Any(k => prompt.Contains(k));
            if (Has("tối ưu", "toi uu", "cây 6", "cắt thanh", "phiếu cắt", "cut list")) return "CUT_OPTIMIZE";
            if (Has("bom", "vật tư", "bảng kê", "boc tach vat tu")) return "MACHINE_BOM";
            if (Has("khối lượng", "trọng tâm", "trong luong", "cg")) return "MASS_CALC";
            if (Has("bu lông", "bulong", "bolt")) return "BOLT_GEN";
            if (Has("khoan", "lỗ ren", "lỗ bậc", "taro")) return "HOLE_GEN";
            if (Has("khung", "frame")) return "FRAME_GEN";
            if (Has("cây cấu kiện", "part tree")) return "PART_TREE";
            return null;
        }
    }
}
