#if !MYCAD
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

        /// <summary>Xem thông tin tài khoản & hạn sử dụng Master CAD Suite đang kích hoạt.</summary>
        [CommandMethod("ACCOUNT_INFO")]
        public void ShowAccountInfo()
        {
            var supa = Cad.Contracts.Common.SupabaseLicenseClient.VerifySessionBlocking();
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            if (supa.IsValid)
            {
                ed?.WriteMessage($"\n[ACCOUNT_INFO] Google: {supa.Email} | Hạn sử dụng: {supa.ExpiryDisplay} (Giới hạn 1 máy)");
                return;
            }
            var res = Cad.Contracts.Common.AccountLicenseService.LoadAndValidate();
            if (res.IsValid)
                ed?.WriteMessage($"\n[ACCOUNT_INFO] Tài khoản: {res.Username} | Hạn sử dụng: {res.ExpiryDisplay}");
            else
                ed?.WriteMessage($"\n[ACCOUNT_INFO] {supa.Message}");
        }

        /// <summary>Mở hộp thoại đăng nhập tài khoản Google / kích hoạt bản quyền.</summary>
        [CommandMethod("ACCOUNT_LOGIN")]
        public void LoginAccount()
        {
            var win = new AccountLoginWindow();
            Application.ShowModalWindow(win);
        }

        /// <summary>Đăng xuất thiết bị hiện tại khỏi Supabase để chuyển sang máy khác.</summary>
        [CommandMethod("ACCOUNT_LOGOUT")]
        public void LogoutAccount()
        {
            Cad.Contracts.Common.SupabaseLicenseClient.LogoutAndReleaseAsync().GetAwaiter().GetResult();
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage("\n[ACCOUNT_LOGOUT] Đã đăng xuất thiết bị này khỏi Supabase. Bạn có thể đăng nhập trên máy khác.");
        }
    }
}
#else
using Cad.Host;

namespace MasterCAD.Commands
{
    public class MasterCadCmd
    {
        [CadCommand("MASTERCAD")]
        public void ShowMasterPalette()
        {
            CadHost.Current.Ui.Palettes.ShowTab("ProjectBrowser");
        }

        [CadCommand("ACCOUNT_INFO")]
        public void ShowAccountInfo()
        {
            var ed = CadHost.ActiveDocument?.Editor;
            var supa = Cad.Contracts.Common.SupabaseLicenseClient.VerifySessionBlocking();
            if (supa.IsValid)
            {
                ed?.WriteMessage($"\n[ACCOUNT_INFO] Google: {supa.Email} | Hạn sử dụng: {supa.ExpiryDisplay} (Giới hạn 1 máy)");
                return;
            }
            var res = Cad.Contracts.Common.AccountLicenseService.LoadAndValidate();
            if (res.IsValid)
                ed?.WriteMessage($"\n[ACCOUNT_INFO] Tài khoản: {res.Username} | Hạn sử dụng: {res.ExpiryDisplay}");
            else
                ed?.WriteMessage($"\n[ACCOUNT_INFO] {supa.Message}");
        }
    }
}
#endif
