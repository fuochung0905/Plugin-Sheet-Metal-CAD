using System;
using System.IO;
using System.Reflection;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.UI;

namespace MasterCAD.ExtensionApplications
{
    /// <summary>
    /// Nạp và đăng ký các module plugin. Thêm plugin mới: thêm ProjectReference trong MasterCAD.csproj,
    /// thêm tên DLL vào <see cref="PluginAssemblies"/> và gọi RegisterUi() của module trong <see cref="RegisterPaletteTabs"/>.
    /// </summary>
    internal static class LoadApp
    {
        /// <summary>Thứ tự nạp: thư viện dùng chung trước, rồi tới các plugin.</summary>
        internal static readonly string[] PluginAssemblies =
        {
            "AutoCAD.Shared",
            "SheetMetalLaser",
            "MechanicalToolkit",
            "MeshToSolid",
            "PressureVessel",
        };

        internal static void LoadPluginAssemblies(Editor? ed)
        {
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;

            foreach (var name in PluginAssemblies)
            {
                string path = Path.Combine(dir, name + ".dll");
                try
                {
                    if (!File.Exists(path))
                    {
                        ed?.WriteMessage($"\n  [THIẾU] {name}.dll");
                        continue;
                    }

                    // Tương đương lệnh NETLOAD: đăng ký command của assembly với AutoCAD.
                    ExtensionLoader.Load(path);
                    ed?.WriteMessage($"\n  [OK] {name}");
                }
                catch (System.Exception ex)
                {
                    ed?.WriteMessage($"\n  [LỖI] {name}: {ex.Message}");
                }
            }
        }

        internal static void RegisterPaletteTabs()
        {
            PaletteSetManager.RegisterTab("ProjectBrowser", "Project Browser", () => new ProjectBrowserControl());
            PaletteSetManager.RegisterTab("AiAssistant", "AI Assistant", () => new AiAssistantControl());

            SheetMetalLaser.SheetMetalModule.RegisterUi();
            MechanicalToolkit.MechanicalModule.RegisterUi();
            MeshToSolid.ScanToCadModule.RegisterUi();
            PressureVessel.PressureVesselModule.RegisterUi();
        }
    }
}
