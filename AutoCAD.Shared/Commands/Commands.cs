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
                string shortcutPath = DesktopShortcutHelper.CreateDesktopShortcut();
                ed?.WriteMessage($"\n[MAKESHORTCUT] Đã tạo thành công lối tắt ngoài Desktop: {shortcutPath}");
            }
            catch (System.Exception ex)
            {
                ed?.WriteMessage($"\n[MAKESHORTCUT] Lỗi tạo lối tắt: {ex.Message}");
            }
        }
    }
}
