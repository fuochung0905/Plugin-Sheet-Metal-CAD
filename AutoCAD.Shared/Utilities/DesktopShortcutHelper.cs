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
#if ACAD2024
        private const string AcadVersion = "2024";
#elif ACAD2025
        private const string AcadVersion = "2025";
#else
        private const string AcadVersion = "2026";
#endif

        public static string CreateDesktopShortcut()
        {
            const string acadVersion = AcadVersion;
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
            solutionDir ??= ResolveSolutionDir($"LoadAllPlugins_{AcadVersion}.scr");
            string[] desired =
            {
                Path.Combine(solutionDir, "..."),
                Path.Combine(solutionDir, $@"MasterCAD\bin\x64\Acad{AcadVersion}_Debug"),
                Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty
            };

            // R25.0 = AutoCAD 2025, R25.1 = AutoCAD 2026, R26.0 = AutoCAD 2027
            string[] acadRoots = { @"Software\Autodesk\AutoCAD\R25.0", @"Software\Autodesk\AutoCAD\R25.1", @"Software\Autodesk\AutoCAD\R26.0" };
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

            // Không tìm thấy solution (chạy từ bundle): dùng thư mục chứa DLL.
            return Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppContext.BaseDirectory;
        }
    }
}
