using System;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;
using static AutoCAD.Shared.Localization.LocalizationService;

[assembly: ExtensionApplication(typeof(MasterCAD.ExtensionApplications.ExtensionApp))]
[assembly: CommandClass(typeof(MasterCAD.Commands.MasterCadCmd))]

namespace MasterCAD.ExtensionApplications
{
    /// <summary>
    /// Điểm khởi tạo DUY NHẤT của toàn bộ suite (giống NewCad\ExtensionApplications\ExtensionApp).
    /// AutoCAD chỉ cần NETLOAD MasterCAD.dll; mọi plugin còn lại được nạp và khởi tạo tại đây.
    /// </summary>
    public class ExtensionApp : IExtensionApplication
    {
        public void Initialize()
        {
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage("\n=======================================================");
            ed?.WriteMessage(T("\n[MASTER CAD] Đang khởi động hệ sinh thái plugin...", "\n[MASTER CAD] Starting MasterCAD Suite..."));

            LoadingSplashWindow? splash = null;
            bool scheduledClose = false;
            try
            {
                splash = new LoadingSplashWindow();
                splash.Show();
                splash.UpdateProgress(5, T("Đang khởi động Master CAD...", "Starting MasterCAD Suite..."),
                    T("Kiểm tra cấu hình Trusted Paths & môi trường AutoCAD", "Checking the CAD host configuration."));

#if !MYCAD
                try { DesktopShortcutHelper.EnsureTrustedPaths(); } catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ExtensionApp", swallowedException); /* Không chặn khởi động nếu Registry bị hạn chế */ }
#endif

                var supaLicense = Cad.Contracts.Common.SupabaseLicenseClient.VerifySessionBlocking();
                var offlineLicense = Cad.Contracts.Common.AccountLicenseService.LoadAndValidate();
                if (supaLicense.IsValid)
                {
                    string modeNote = supaLicense.IsOfflineMode
                        ? T($" | {supaLicense.Message}", " | Offline")
                        : T(" | 1 máy", " | One device");
                    ed?.WriteMessage(T($"\n[MASTER CAD] Google: {supaLicense.Email} (HSD: {supaLicense.ExpiryDisplay}{modeNote})",
                        $"\n[MASTER CAD] Google: {supaLicense.Email} (expires {supaLicense.ExpiryDisplay}{modeNote})"));
                }
                else if (offlineLicense.IsValid)
                {
                    ed?.WriteMessage(T($"\n[MASTER CAD] Tài khoản: {offlineLicense.Username} (HSD: {offlineLicense.ExpiryDisplay})",
                        $"\n[MASTER CAD] Account: {offlineLicense.Username} (expires {offlineLicense.ExpiryDisplay})"));
                }
                else
                {
                    string reason = !string.IsNullOrEmpty(supaLicense.Email) ? supaLicense.Message : offlineLicense.Message;
                    ed?.WriteMessage($"\n[MASTER CAD] {reason}");
                    splash.Hide();
                    var loginWin = new AccountLoginWindow(reason);
                    bool? loggedIn = Application.ShowModalWindow(loginWin);
                    if (loggedIn != true)
                    {
                        splash.Close();
                        return;
                    }
                    splash.Show();
                }

                // 0. Nền CAD: gán CadHost.Current = AutoCAD hoặc MyCAD.
#if !MYCAD
                Cad.Host.AutoCAD.AutoCadHost.Initialize();
#else
                // Khi chạy in-process trong MyCAD C# (không có RPC bridge 18450), bỏ qua lỗi kết nối TCP để tiếp tục nạp Ribbon & [CommandMethod].
                Run(ed, "MyCAD RPC Host", () => Cad.Host.MyCAD.MyCadHost.Initialize());
#endif

                // 1. Nạp các assembly plugin để AutoCAD đăng ký [CommandMethod] của chúng.
                LoadApp.LoadPluginAssemblies(ed, (pct, status, detail) =>
                    splash.UpdateProgress(pct, status, detail));

                // 2. Hạ tầng dùng chung: event hub theo dõi thay đổi bản vẽ.
                splash.UpdateProgress(65, T("Đang khởi tạo Event Hub...", "Registering drawing events..."),
                    T("Đăng ký sự kiện Document & Selection", "Connecting document and selection events."));
                Run(ed, "Event hub", DrawingEventHub.Initialize);

                // 3. Đăng ký các tab giao diện vào PaletteSet chung và mở mặc định bên trái.
                splash.UpdateProgress(78, T("Đang khởi tạo giao diện PaletteSet...", "Preparing plug-in panels..."),
                    T("AI Hub, Laser, Cơ khí, Scan 3D, Bồn bể, DWG Tree", "Loading engineering and drawing panels."));
                Run(ed, "Palette", () =>
                {
                    LoadApp.RegisterPaletteTabs();
                    PaletteSetManager.ShowOnStartup("AiAssistant");
                });

                // 4. Ribbon (tự chờ nếu Ribbon chưa sẵn sàng).
                splash.UpdateProgress(92, T("Đang tạo thanh Ribbon Master CAD...", "Building the MasterCAD ribbon..."),
                    T("Cơ khí • Khung máy • Truyền động & BOM • Hệ thống & 3D", "Organizing engineering commands."));
                Run(ed, "Ribbon", () =>
                {
                    RibbonBuilder.InitializeRibbon();
#if !MYCAD
                    Cad.Host.AutoCAD.AutoCadHost.Instance?.BuildModuleRibbons();
#endif
                });

                splash.UpdateProgress(100, T("Sẵn sàng làm việc!", "Ready"),
                    T("Đã nạp hoàn tất Master CAD Suite 2025", "MasterCAD Suite is loaded."));

                // Đóng splash mượt sau 350ms để người dùng thấy rõ trạng thái 100%.
                var closeTimer = new DispatcherTimer(DispatcherPriority.Background, splash.Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(350)
                };
                closeTimer.Tick += (_, _) =>
                {
                    closeTimer.Stop();
                    splash.CloseSafely();
                };
                closeTimer.Start();
                scheduledClose = true;
            }
            finally
            {
                if (!scheduledClose)
                {
                    splash?.CloseSafely();
                }
            }

            ed?.WriteMessage(T("\nLệnh: CADMASTER (Trợ lý AI), MASTERCAD (bảng điều khiển), INITRIBBON (làm mới Ribbon)",
                "\nCommands: CADMASTER (command finder), MASTERCAD (dashboard), INITRIBBON (refresh ribbon)."));
            ed?.WriteMessage("\n=======================================================\n");
        }

        public void Terminate()
        {
#if !MYCAD
            try { Cad.Host.AutoCAD.AutoCadHost.Terminate(); } catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ExtensionApp", swallowedException); }
#else
            try { Cad.Host.MyCAD.MyCadHost.Terminate(); } catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ExtensionApp", swallowedException); }
#endif
            try { DrawingEventHub.Shutdown(); } catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ExtensionApp", swallowedException); /* AutoCAD đang đóng */ }
        }

        private static void Run(Autodesk.AutoCAD.EditorInput.Editor? ed, string step, Action action)
        {
            try
            {
                action();
                ed?.WriteMessage($"\n  [OK] {step}");
            }
            catch (System.Exception ex)
            {
                ed?.WriteMessage(T($"\n  [LỖI] {step}: {ex.Message}", $"\n  [ERROR] {step}: {ex.Message}"));
            }
        }
    }
}
