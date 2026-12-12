using AutoCAD.Shared.Localization;
using System.Linq;
using System;
using System.IO;
using System.Windows;
using Autodesk.AutoCAD.ApplicationServices;
using AutoCAD.Shared.Utils;

namespace AutoCAD.Shared.UI
{
    public partial class AiAssistantWindow : Window
    {
        public AiAssistantWindow()
        {
            InitializeComponent();
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            string docName = doc != null ? Path.GetFileName(doc.Name) : "Chưa mở bản vẽ";
            TxtStatus.Text = EnglishPresentation.Display($"Bản vẽ hiện tại: [{docName}] | Thanh Ribbon 'MASTER CAD 2025' đang hoạt động.");
        }

        private void SendAutoCadCommand(string command)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc != null)
            {
                this.Hide();
                doc.SendStringToExecute(command + " ", true, false, false);
            }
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
                SendAutoCadCommand("LASER_APP");
            }
            else if (prompt.Contains("lỗ") || prompt.Contains("trục") || prompt.Contains("cylinder") || prompt.Contains("primitive"))
            {
                SendAutoCadCommand("MESH_FITPRIMITIVES");
            }
            else if (prompt.Contains("mesh") || prompt.Contains("stl") || prompt.Contains("scan") || prompt.Contains("solid"))
            {
                SendAutoCadCommand("MESHTOSOLID");
            }
            else if (prompt.Contains("bồn") || prompt.Contains("vessel") || prompt.Contains("silo") || prompt.Contains("áp lực") || prompt.Contains("asme"))
            {
                SendAutoCadCommand("VESSEL_APP");
            }
            else if (prompt.Contains("shortcut") || prompt.Contains("lối tắt"))
            {
                BtnCreateDesktopShortcut_Click(sender, e);
            }
            else
            {
                MessageBox.Show(EnglishPresentation.Display($"Tìm lệnh: chưa khớp từ khóa nào cho yêu cầu '{prompt}'. Bạn có thể chọn mở trực tiếp một trong 3 module bên dưới!"), EnglishPresentation.Display("Tìm lệnh"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void BtnOpenLaser_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("LASER_APP");
        private void BtnCleanLaser_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("LASER_CLEAN");

        private void BtnOpenMesh_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("MESHTOSOLID");
        private void BtnFitPrimitives_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("MESH_FITPRIMITIVES");

        private void BtnOpenVessel_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("VESSEL_APP");
        private void BtnGenVessel3D_Click(object sender, RoutedEventArgs e) => SendAutoCadCommand("VESSEL_GEN3D");

        private void BtnRefreshRibbon_Click(object sender, RoutedEventArgs e)
        {
            RibbonBuilder.BuildRibbonTabs();
            MessageBox.Show(EnglishPresentation.Display("Đã làm mới và kích hoạt Ribbon 'MASTER CAD 2025' trên thanh công cụ AutoCAD!"), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnCreateDesktopShortcut_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string shortcutPath = DesktopShortcutHelper.CreateDesktopShortcut();
                MessageBox.Show(EnglishPresentation.Display($"Đã tạo thành công lối tắt ngoài Desktop:\n{shortcutPath}\n\nKhi nhấp đúp vào biểu tượng này, AutoCAD 2025 sẽ khởi động và tự động nạp toàn bộ Plugin cùng thanh Ribbon!"), EnglishPresentation.Display("Tạo Lối Tắt Thành Công"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(EnglishPresentation.Display($"Lỗi tạo shortcut: {ex.Message}"), EnglishPresentation.Display("Lỗi"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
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
