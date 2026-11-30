using System;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;

[assembly: ExtensionApplication(typeof(AutoCAD.Shared.Commands))]

namespace AutoCAD.Shared
{
    public class Commands : IExtensionApplication
    {
        public void Initialize()
        {
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage("\n=======================================================");
            ed?.WriteMessage("\n[MASTER CAD 2025] Hệ sinh thái Plugin AutoCAD 2025 đã khởi động!");
            ed?.WriteMessage("\nĐang tự động nạp thanh công cụ Ribbon 'MASTER CAD 2025'...");

            try
            {
                // Auto build and register Ribbon Tab
                RibbonBuilder.InitializeRibbon();
                ed?.WriteMessage("\nĐã kích hoạt Ribbon Tab thành công!");
            }
            catch (System.Exception ex)
            {
                ed?.WriteMessage($"\nLỗi nạp Ribbon: {ex.Message}");
            }

            ed?.WriteMessage("\nLệnh mở Trợ lý AI WPF: CADMASTER hoặc AIWPF");
            ed?.WriteMessage("\nLệnh tạo Lối tắt Desktop: MAKESHORTCUT");
            ed?.WriteMessage("\n=======================================================\n");
        }

        public void Terminate()
        {
        }

        [CommandMethod("CADMASTER")]
        public void ShowMasterSuiteApp()
        {
            var win = new AiAssistantWindow();
            Application.ShowModalWindow(win);
        }

        [CommandMethod("AIWPF")]
        public void ShowAiWpfApp()
        {
            ShowMasterSuiteApp();
        }

        [CommandMethod("INITRIBBON")]
        public void RebuildRibbon()
        {
            RibbonBuilder.BuildRibbonTabs();
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage("\n[INITRIBBON] Đã làm mới Ribbon Bar thành công!");
        }

        [CommandMethod("MAKESHORTCUT")]
        public void MakeShortcutCommand()
        {
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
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

                    ed?.WriteMessage($"\n[MAKESHORTCUT] Đã tạo thành công lối tắt ngoài Desktop: {shortcutPath}");
                }
            }
            catch (System.Exception ex)
            {
                ed?.WriteMessage($"\n[MAKESHORTCUT] Lỗi tạo lối tắt: {ex.Message}");
            }
        }
    }
}
