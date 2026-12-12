using System;
using System.IO;
using System.Reflection;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.UI;
using static AutoCAD.Shared.Localization.LocalizationService;
#if MYCAD
using Cad.Host;
using Cad.Host.MyCAD;
#endif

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

        /// <summary>Assembly đã nạp — dùng để tìm [assembly: CadModule] và [CadCommand] của module viết bằng Cad.Host.</summary>
        internal static readonly System.Collections.Generic.List<Assembly> LoadedAssemblies = new();

        internal static void LoadPluginAssemblies(Editor? ed, Action<int, string, string>? onProgress = null)
        {
            string dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;
            int total = PluginAssemblies.Length;

            for (int i = 0; i < total; i++)
            {
                string name = PluginAssemblies[i];
                int percent = 10 + (int)Math.Round((i + 1) * 45.0 / total);
                onProgress?.Invoke(percent, T($"Đang nạp module {name}...", $"Loading {name}..."), $"Loading {name}.dll ({i + 1}/{total})");

                string path = Path.Combine(dir, name + ".dll");
                try
                {
                    if (!File.Exists(path))
                    {
                        ed?.WriteMessage(T($"\n  [THIẾU] {name}.dll", $"\n  [MISSING] {name}.dll"));
                        continue;
                    }

#if !MYCAD
                    // Tương đương lệnh NETLOAD: đăng ký command của assembly với AutoCAD.
                    ExtensionLoader.Load(path);
#endif
                    var loadedAssembly = Assembly.LoadFrom(path);
                    if (!LoadedAssemblies.Contains(loadedAssembly)) LoadedAssemblies.Add(loadedAssembly);
                    ed?.WriteMessage($"\n  [OK] {name}");
                }
                catch (System.Exception ex)
                {
                    ed?.WriteMessage(T($"\n  [LỖI] {name}: {ex.Message}", $"\n  [ERROR] {name}: {ex.Message}"));
                }
            }
        }

        internal static void RegisterPaletteTabs()
        {
#if !MYCAD
            PaletteSetManager.RegisterTab("AiAssistant", "AI Hub", () => new AiAssistantControl());

            SheetMetalLaser.SheetMetalModule.RegisterUi();
            MechanicalToolkit.MechanicalModule.RegisterUi();
            MeshToSolid.ScanToCadModule.RegisterUi();

            // Module viết bằng Cad.Host: tạo ICadModule (đăng ký tab palette) + đăng ký lệnh [CadCommand].
            var host = Cad.Host.AutoCAD.AutoCadHost.Instance;
            if (host != null)
                foreach (var assembly in LoadedAssemblies) host.LoadModule(assembly);

            PaletteSetManager.RegisterTab("PartTree", "Cây cấu kiện", () => new PartTreeControl());
            PaletteSetManager.RegisterTab("ProjectBrowser", "DWG Tree", () => new ProjectBrowserControl());
#else
            var host = MyCadHost.Instance;
            if (host != null)
                foreach (var assembly in LoadedAssemblies) host.LoadModule(assembly);
#endif
        }
    }
}
