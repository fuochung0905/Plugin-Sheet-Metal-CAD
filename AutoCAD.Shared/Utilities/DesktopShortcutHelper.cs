using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Win32;

namespace AutoCAD.Shared.Utils
{
    /// <summary>Tạo shortcut Desktop khởi chạy đúng phiên bản AutoCAD và script LoadAllPlugins.</summary>
    public static class DesktopShortcutHelper
    {
        public static string CreateDesktopShortcut()
        {
#if ACAD2025
            const string acadVersion = "2025";
#else
            const string acadVersion = "2026";
#endif
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            string shortcutPath = Path.Combine(desktop, $"AutoCAD {acadVersion} - Master CAD Suite.lnk");
            string acadPath = ResolveAcadExePath(acadVersion);
            string scriptFileName = $"LoadAllPlugins_{acadVersion}.scr";
            string solutionDir = ResolveSolutionDir(scriptFileName);
            string scriptPath = Path.Combine(solutionDir, scriptFileName);

            Type? shellType = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("Không khởi tạo được WScript.Shell.");

            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = acadPath;
            shortcut.Arguments = $"/b \"{scriptPath}\"";
            shortcut.WorkingDirectory = solutionDir;
            shortcut.IconLocation = $"{acadPath}, 0";
            shortcut.Description = $"Khởi chạy AutoCAD {acadVersion} với bộ Plugin & Ribbon Bar";
            shortcut.Save();

            EnsureTrustedPaths(solutionDir);

            return shortcutPath;
        }

        /// <summary>
        /// Bổ sung thư mục solution (đệ quy `\...`) và thư mục bin vào TRUSTEDPATHS trong Registry
        /// của AutoCAD để bỏ qua hộp thoại "Security - Unsigned Executable File -> Always Load".
        /// </summary>
        public static void EnsureTrustedPaths(string? solutionDir = null)
        {
            solutionDir ??= ResolveSolutionDir("LoadAllPlugins_2025.scr");
            string[] desired =
            {
                Path.Combine(solutionDir, "..."),
                Path.Combine(solutionDir, @"MasterCAD\bin\x64\Acad2025_Debug"),
                Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty
            };

            string[] acadRoots = { @"Software\Autodesk\AutoCAD\R25.0", @"Software\Autodesk\AutoCAD\R26.0" };
            foreach (string rootPath in acadRoots)
            {
                using RegistryKey? root = Registry.CurrentUser.OpenSubKey(rootPath, writable: false);
                if (root == null) continue;

                foreach (string releaseName in root.GetSubKeyNames())
                {
                    using RegistryKey? profilesKey = root.OpenSubKey($@"{releaseName}\Profiles", writable: false);
                    if (profilesKey == null) continue;

                    foreach (string profileName in profilesKey.GetSubKeyNames())
                    {
                        using RegistryKey? varsKey = profilesKey.OpenSubKey($@"{profileName}\Variables", writable: true);
                        if (varsKey == null) continue;

                        string current = varsKey.GetValue("TRUSTEDPATHS") as string ?? string.Empty;
                        var parts = current
                            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToList();

                        bool changed = false;
                        foreach (string entry in desired)
                        {
                            if (string.IsNullOrWhiteSpace(entry)) continue;
                            if (!parts.Contains(entry, StringComparer.OrdinalIgnoreCase))
                            {
                                parts.Add(entry);
                                changed = true;
                            }
                        }

                        if (changed)
                        {
                            varsKey.SetValue("TRUSTEDPATHS", string.Join(";", parts), RegistryValueKind.String);
                        }
                    }
                }
            }
        }

        private static string ResolveAcadExePath(string acadVersion)
        {
            string? currentExe = Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(currentExe) &&
                string.Equals(Path.GetFileName(currentExe), "acad.exe", StringComparison.OrdinalIgnoreCase))
            {
                return currentExe;
            }

            return $@"C:\Program Files\Autodesk\AutoCAD {acadVersion}\acad.exe";
        }

        private static string ResolveSolutionDir(string scriptFileName)
        {
            string? dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            while (!string.IsNullOrEmpty(dir))
            {
                if (File.Exists(Path.Combine(dir, scriptFileName)) ||
                    File.Exists(Path.Combine(dir, "AutoCADPlugins2025.sln")))
                {
                    return dir;
                }

                dir = Directory.GetParent(dir)?.FullName;
            }

            return @"D:\Admin\Projects\AutoCAD\Plugin-Sheet-Metal-CAD";
        }
    }
}
