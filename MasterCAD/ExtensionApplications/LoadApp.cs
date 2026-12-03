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

        internal static void LoadPluginAssemblies(Editor? ed, Action<int, string, string>? onProgress = null)
        {
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;
            int total = PluginAssemblies.Length;

            for (int i = 0; i < total; i++)
            {
                string name = PluginAssemblies[i];
                int percent = 10 + (int)Math.Round((i + 1) * 45.0 / total);
                onProgress?.Invoke(percent, $"Đang nạp module {name}...", $"Loading {name}.dll ({i + 1}/{total})");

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
            PaletteSetManager.RegisterTab("AiAssistant", "AI Hub", () => new AiAssistantControl());

            SheetMetalLaser.SheetMetalModule.RegisterUi();
            MechanicalToolkit.MechanicalModule.RegisterUi();
            MeshToSolid.ScanToCadModule.RegisterUi();
            PressureVessel.PressureVesselModule.RegisterUi();

            PaletteSetManager.RegisterTab("PartTree", "Cây cấu kiện", () => new PartTreeControl());
            PaletteSetManager.RegisterTab("ProjectBrowser", "DWG Tree", () => new ProjectBrowserControl());
        }
    }
}
