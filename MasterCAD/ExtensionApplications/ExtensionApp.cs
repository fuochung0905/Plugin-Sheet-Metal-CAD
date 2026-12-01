using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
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

            // 1. Nạp các assembly plugin để AutoCAD đăng ký [CommandMethod] của chúng.
            LoadApp.LoadPluginAssemblies(ed);

            // 2. Hạ tầng dùng chung: event hub theo dõi thay đổi bản vẽ.
            Run(ed, "Event hub", DrawingEventHub.Initialize);

            // 3. Đăng ký các tab giao diện vào PaletteSet chung.
            Run(ed, "Palette", LoadApp.RegisterPaletteTabs);

            // 4. Ribbon (tự chờ nếu Ribbon chưa sẵn sàng).
            Run(ed, "Ribbon", RibbonBuilder.InitializeRibbon);

            ed?.WriteMessage("\nLệnh: CADMASTER (Trợ lý AI), MASTERCAD (bảng điều khiển), INITRIBBON (làm mới Ribbon)");
            ed?.WriteMessage("\n=======================================================\n");
        }

        public void Terminate()
        {
            try { DrawingEventHub.Shutdown(); } catch { /* AutoCAD đang đóng */ }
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
