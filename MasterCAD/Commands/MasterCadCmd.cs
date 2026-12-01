using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Localization;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;

namespace MasterCAD.Commands
{
    public class MasterCadCmd
    {
        /// <summary>Mở bảng điều khiển chung (PaletteSet) của suite.</summary>
        [CommandMethod("MASTERCAD")]
        public void ShowMasterPalette()
        {
            PaletteSetManager.ShowTab("ProjectBrowser");
        }

        /// <summary>Đổi ngôn ngữ giao diện toàn hệ thống (Tiếng Việt / English).</summary>
        [CommandMethod("CAD_LANG")]
        public void ChangeLanguage()
        {
            string current = LocalizationService.CurrentLanguage == "en" ? "English" : "Tiếng Việt";
            var dlg = CadParamsDialog.Prompt(
                "CAD_LANG",
                LocalizationService.Get("LangDialogTitle", "Ngôn ngữ / Language"),
                LocalizationService.Get("LangDialogSub", "Chọn ngôn ngữ hiển thị cho Ribbon & Palette"),
                ParamFieldSpec.Combo("lang", LocalizationService.Get("LangFieldLabel", "Ngôn ngữ (Language)"),
                    new[] { "Tiếng Việt", "English" }, current));
            if (dlg == null) return;

            string lang = dlg.GetString("lang") == "English" ? "en" : "vi";
            LocalizationService.SetLanguage(lang);
            RibbonBuilder.BuildRibbonTabs();

            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage($"\n[CAD_LANG] {(lang == "en" ? "Switched UI language to English." : "Đã chuyển ngôn ngữ giao diện sang Tiếng Việt.")}");
        }
    }
}
