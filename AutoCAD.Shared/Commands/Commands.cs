using System;
using System.IO;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;

namespace AutoCAD.Shared
{
    /// <summary>Lệnh dùng chung. Khởi tạo (Ribbon, event hub, palette) nằm ở MasterCAD\ExtensionApplications\ExtensionApp.</summary>
    public class Commands
    {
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
                string acadPath = @"C:\Program Files\Autodesk\AutoCAD 2026\acad.exe";
                string solutionDir = @"D:\CAD\Plugin-Sheet-Metal-CAD";
                string scriptPath = Path.Combine(solutionDir, "LoadAllPlugins_2026.scr");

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
