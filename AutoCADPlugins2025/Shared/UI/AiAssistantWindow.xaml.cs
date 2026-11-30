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
            TxtStatus.Text = $"Bản vẽ hiện tại: [{docName}] | Thanh Ribbon 'MASTER CAD 2025' đang hoạt động.";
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
                MessageBox.Show($"AI Assistant: Đã nhận diện yêu cầu '{prompt}'. Bạn có thể chọn mở trực tiếp một trong 3 module bên dưới!", "AI Assistant", MessageBoxButton.OK, MessageBoxImage.Information);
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
            MessageBox.Show("Đã làm mới và kích hoạt Ribbon 'MASTER CAD 2025' trên thanh công cụ AutoCAD!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void BtnCreateDesktopShortcut_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                string shortcutPath = Path.Combine(desktop, "AutoCAD 2025 - Master CAD Suite.lnk");
                string acadPath = @"C:\Program Files\Autodesk\AutoCAD 2025\acad.exe";
                string solutionDir = @"D:\Admin\Projects\AutoCAD\AutoCADPlugins2025";
                string scriptPath = Path.Combine(solutionDir, "LoadAllPlugins2025.scr");

                Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType != null)
                {
                    dynamic shell = Activator.CreateInstance(shellType)!;
                    dynamic shortcut = shell.CreateShortcut(shortcutPath);
                    shortcut.TargetPath = acadPath;
                    shortcut.Arguments = $"/b \"{scriptPath}\"";
                    shortcut.WorkingDirectory = solutionDir;
                    shortcut.IconLocation = $"{acadPath}, 0";
                    shortcut.Description = "Khởi chạy AutoCAD 2025 với bộ 3 Plugin & Ribbon Bar";
                    shortcut.Save();

                    MessageBox.Show($"Đã tạo thành công lối tắt ngoài Desktop:\n{shortcutPath}\n\nKhi nhấp đúp vào biểu tượng này, AutoCAD 2025 sẽ khởi động và tự động nạp toàn bộ Plugin cùng thanh Ribbon!", "Tạo Lối Tắt Thành Công", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi tạo shortcut: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
