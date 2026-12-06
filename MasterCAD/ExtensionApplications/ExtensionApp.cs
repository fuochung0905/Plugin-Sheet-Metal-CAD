#if !MYCAD
using System;
using System.Windows.Threading;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.UI;
using AutoCAD.Shared.Utils;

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
            ed?.WriteMessage("\n[MASTER CAD] Đang khởi động hệ sinh thái plugin...");

            LoadingSplashWindow? splash = null;
            bool scheduledClose = false;
            try
            {
                splash = new LoadingSplashWindow();
                splash.Show();
                splash.UpdateProgress(5, "Đang khởi động Master CAD...", "Kiểm tra cấu hình Trusted Paths & môi trường AutoCAD");

                try { DesktopShortcutHelper.EnsureTrustedPaths(); } catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ExtensionApp", swallowedException); /* Không chặn khởi động nếu Registry bị hạn chế */ }

                var supaLicense = Cad.Contracts.Common.SupabaseLicenseClient.VerifySessionBlocking();
                var offlineLicense = Cad.Contracts.Common.AccountLicenseService.LoadAndValidate();
                if (supaLicense.IsValid)
                {
                    string modeNote = supaLicense.IsOfflineMode ? $" | {supaLicense.Message}" : " | 1 máy";
                    ed?.WriteMessage($"\n[MASTER CAD] Google: {supaLicense.Email} (HSD: {supaLicense.ExpiryDisplay}{modeNote})");
                }
                else if (offlineLicense.IsValid)
                {
                    ed?.WriteMessage($"\n[MASTER CAD] Tài khoản: {offlineLicense.Username} (HSD: {offlineLicense.ExpiryDisplay})");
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

                // 0. Nền CAD: gán CadHost.Current = AutoCAD. Đổi phần mềm CAD chỉ cần thay dòng này + project Cad.Host.<Nền>.
                Cad.Host.AutoCAD.AutoCadHost.Initialize();

                // 1. Nạp các assembly plugin để AutoCAD đăng ký [CommandMethod] của chúng.
                LoadApp.LoadPluginAssemblies(ed, (pct, status, detail) =>
                    splash.UpdateProgress(pct, status, detail));

                // 2. Hạ tầng dùng chung: event hub theo dõi thay đổi bản vẽ.
                splash.UpdateProgress(65, "Đang khởi tạo Event Hub...", "Đăng ký sự kiện Document & Selection");
                Run(ed, "Event hub", DrawingEventHub.Initialize);

                // 3. Đăng ký các tab giao diện vào PaletteSet chung và mở mặc định bên trái.
                splash.UpdateProgress(78, "Đang khởi tạo giao diện PaletteSet...", "AI Hub, Laser, Cơ khí, Scan 3D, Bồn bể, DWG Tree");
                Run(ed, "Palette", () =>
                {
                    LoadApp.RegisterPaletteTabs();
                    PaletteSetManager.ShowOnStartup("AiAssistant");
                });

                // 4. Ribbon (tự chờ nếu Ribbon chưa sẵn sàng).
                splash.UpdateProgress(92, "Đang tạo thanh Ribbon Master CAD...", "Cơ khí • Khung máy • Truyền động & BOM • Hệ thống & 3D");
                Run(ed, "Ribbon", () =>
                {
                    RibbonBuilder.InitializeRibbon();
                    Cad.Host.AutoCAD.AutoCadHost.Instance?.BuildModuleRibbons();
                });

                splash.UpdateProgress(100, "Sẵn sàng làm việc!", "Đã nạp hoàn tất Master CAD Suite 2025");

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

            ed?.WriteMessage("\nLệnh: CADMASTER (Trợ lý AI), MASTERCAD (bảng điều khiển), INITRIBBON (làm mới Ribbon)");
            ed?.WriteMessage("\n=======================================================\n");
        }

        public void Terminate()
        {
            try { Cad.Host.AutoCAD.AutoCadHost.Terminate(); } catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("ExtensionApp", swallowedException); }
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
                ed?.WriteMessage($"\n  [LỖI] {step}: {ex.Message}");
            }
        }
    }
}
#else
using System;
using System.Reflection;
using Cad.Host;
using Cad.Host.MyCAD;

namespace MasterCAD.ExtensionApplications
{
    /// <summary>
    /// Điểm khởi tạo của MasterCAD khi chạy trên nền MyCAD (#if MYCAD).
    /// </summary>
    public class ExtensionApp
    {
        public void Initialize(string host = "127.0.0.1", int port = MyCadHost.DefaultPort)
        {
            var cadHost = MyCadHost.Initialize(host, port);
            cadHost.ActiveDocument?.Editor.WriteMessage("\n[MASTER CAD] Đang khởi động trên nền MyCAD...");
            LoadApp.LoadPluginAssemblies(cadHost.ActiveDocument?.Editor);
            LoadApp.RegisterPaletteTabs();
            if (cadHost is MyCadHost myCad)
            {
                myCad.RegisterCommandsFromAssembly(typeof(ExtensionApp).Assembly);
            }
        }

        public void Terminate()
        {
            MyCadHost.Terminate();
        }
    }
}
#endif
