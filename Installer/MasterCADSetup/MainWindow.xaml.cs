using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;

namespace MasterCADSetup
{
    public partial class MainWindow : Window
    {
        private const string AcadExePath = @"C:\Program Files\Autodesk\AutoCAD 2025\acad.exe";
        private static string BundleDestDir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Autodesk", "ApplicationPlugins", "MasterCADSuite.bundle");

        private static string ShortcutPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            "AutoCAD 2025 - Master CAD Suite.lnk");

        private readonly System.Threading.CancellationTokenSource _bridgeCts = new();

        public MainWindow()
        {
            InitializeComponent();
            bool hasAcad = File.Exists(AcadExePath);
            TxtAcadStatus.Text = hasAcad
                ? "✓ Đã phát hiện AutoCAD 2025 trên máy"
                : "! Chưa thấy AutoCAD 2025 tại C:\\Program Files\\Autodesk\\AutoCAD 2025";
            if (!hasAcad) ChkLaunchAfter.IsChecked = false;

            var existing = Cad.Contracts.Common.AccountLicenseService.LoadLocalLicense();
            if (existing != null)
            {
                TxtUsername.Text = existing.Username;
                TxtLicenseKey.Text = existing.LicenseKey;
            }

            var supa = Cad.Contracts.Common.SupabaseLicenseClient.LoadSession();
            if (supa != null && !string.IsNullOrEmpty(supa.Email))
            {
                TxtEmail.Text = supa.Email;
                TxtGoogleAccount.Text = $"✓ Đã đăng nhập: {supa.Email} (HSD: {(string.IsNullOrEmpty(supa.LicenseExpiresAt) ? "Đang kiểm tra" : supa.LicenseExpiresAt)})";
            }

            Loaded += (_, _) =>
            {
                Cad.Contracts.Common.SupabaseLicenseClient.StartLocalWebBridge(status =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        TxtEmail.Text = status.Email;
                        TxtGoogleAccount.Text = $"✓ Đã đồng bộ từ Web: {status.Email} | HSD: {status.ExpiryDisplay} (1 máy)";
                        TxtStatus.Text = status.Message;
                    });
                }, _bridgeCts.Token);
            };
            Closed += (_, _) => _bridgeCts.Cancel();
        }

        private async void BtnSignIn_Click(object sender, RoutedEventArgs e)
        {
            BtnSignIn.IsEnabled = false;
            BtnInstall.IsEnabled = false;
            TxtStatus.Text = "Đang xác thực tài khoản...";
            try
            {
                var status = await Cad.Contracts.Common.SupabaseLicenseClient.SignInWithPasswordAsync(TxtEmail.Text, TxtPassword.Password);
                if (status.IsValid)
                {
                    TxtGoogleAccount.Text = $"✓ Đã kích hoạt: {status.Email} | HSD: {status.ExpiryDisplay} (1 máy)";
                    TxtStatus.Text = status.Message;
                }
                else
                {
                    TxtGoogleAccount.Text = $"✗ {status.Message}";
                    TxtStatus.Text = status.Message;
                    MessageBox.Show(status.Message, "Đăng nhập tài khoản", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            catch (Exception ex)
            {
                TxtStatus.Text = "Lỗi đăng nhập: " + ex.Message;
                MessageBox.Show($"Lỗi đăng nhập:\n{ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                BtnSignIn.IsEnabled = true;
                BtnInstall.IsEnabled = true;
            }
        }

        private async void BtnGoogleLogout_Click(object sender, RoutedEventArgs e)
        {
            BtnGoogleLogout.IsEnabled = false;
            try
            {
                await Cad.Contracts.Common.SupabaseLicenseClient.LogoutAndReleaseAsync();
                TxtGoogleAccount.Text = "Đã đăng xuất thiết bị này. Có thể đăng nhập trên máy khác.";
                TxtStatus.Text = "Đã giải phóng phiên thiết bị.";
            }
            finally
            {
                BtnGoogleLogout.IsEnabled = true;
            }
        }

        private void BtnOpenWeb_Click(object sender, RoutedEventArgs e)
        {
            Cad.Contracts.Common.SupabaseLicenseClient.OpenWebPortal();
        }

        private async void BtnInstall_Click(object sender, RoutedEventArgs e)
        {
            string user = TxtUsername.Text.Trim();
            string key = TxtLicenseKey.Text.Trim();
            var offlineCheck = !string.IsNullOrEmpty(user) && !string.IsNullOrEmpty(key)
                ? Cad.Contracts.Common.AccountLicenseService.ValidateKey(user, key)
                : null;

            bool useOffline = offlineCheck != null && offlineCheck.IsValid;
            Cad.Contracts.Common.SupabaseLicenseStatus? supaCheck = null;
            if (!useOffline)
            {
                TxtStatus.Text = "Đang kiểm tra phiên Google (1 máy)...";
                supaCheck = await Cad.Contracts.Common.SupabaseLicenseClient.VerifySessionAsync();
                if (!supaCheck.IsValid)
                {
                    string msg = offlineCheck != null ? offlineCheck.Message : supaCheck.Message;
                    TxtStatus.Text = msg;
                    MessageBox.Show($"{msg}\n\nVui lòng bấm 'Đăng nhập bằng Google' trước khi cài đặt.", "Chưa kích hoạt tài khoản", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            BtnInstall.IsEnabled = false;
            BtnUninstall.IsEnabled = false;
            bool createShortcut = ChkDesktopShortcut.IsChecked == true;
            bool launchAfter = ChkLaunchAfter.IsChecked == true;

            try
            {
                if (useOffline)
                {
                    SetStep(15, $"Đang lưu tài khoản {offlineCheck!.Username} (HSD: {offlineCheck.ExpiryDisplay})...");
                    Cad.Contracts.Common.AccountLicenseService.SaveLocalLicense(user, key);
                }
                else
                {
                    SetStep(15, $"Đã xác thực Google: {supaCheck!.Email} (HSD: {supaCheck.ExpiryDisplay})");
                }

                SetStep(35, "Đang giải nén bộ plugin MasterCADSuite.bundle...");
                await Task.Run(() => ExtractBundle());

                SetStep(60, "Đang cấu hình TRUSTEDPATHS cho AutoCAD 2025...");
                await Task.Run(() => ConfigureTrustedPaths(Path.Combine(BundleDestDir, "Contents", "2025")));

                if (createShortcut && File.Exists(AcadExePath))
                {
                    SetStep(85, "Đang tạo Shortcut ngoài Desktop...");
                    await Task.Run(() => CreateDesktopShortcut());
                }

                SetStep(100, "Cài đặt hoàn tất! Hãy mở AutoCAD 2025 để sử dụng Master CAD Suite.");
                MessageBox.Show("Đã cài đặt Master CAD Suite 2025 thành công!", "Hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);

                if (launchAfter && File.Exists(AcadExePath))
                {
                    Process.Start(new ProcessStartInfo(AcadExePath, "/nologo") { UseShellExecute = true });
                    Close();
                }
            }
            catch (Exception ex)
            {
                TxtStatus.Text = "Lỗi: " + ex.Message;
                MessageBox.Show($"Cài đặt gặp lỗi:\n{ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                BtnInstall.IsEnabled = true;
                BtnUninstall.IsEnabled = true;
            }
        }

        private void BtnUninstall_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (Directory.Exists(BundleDestDir))
                    Directory.Delete(BundleDestDir, true);
                if (File.Exists(ShortcutPath))
                    File.Delete(ShortcutPath);
                SetStep(0, "Đã gỡ cài đặt Master CAD Suite và xóa Shortcut Desktop.");
                MessageBox.Show("Đã gỡ cài đặt thành công.", "Gỡ cài đặt", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Không thể gỡ hoàn toàn (hãy đóng AutoCAD trước):\n{ex.Message}", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

        private void SetStep(int pct, string msg)
        {
            Progress.Value = pct;
            TxtStatus.Text = msg;
        }

        private static void ExtractBundle()
        {
            if (Directory.Exists(BundleDestDir))
                Directory.Delete(BundleDestDir, true);
            Directory.CreateDirectory(BundleDestDir);

            var asm = Assembly.GetExecutingAssembly();
            using (var stream = asm.GetManifestResourceStream("MasterCADSuite.bundle.zip")
                ?? throw new InvalidOperationException("Không tìm thấy gói dữ liệu nhúng."))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                archive.ExtractToDirectory(BundleDestDir, overwriteFiles: true);
            }

            using var icoStream = asm.GetManifestResourceStream("MasterCAD.ico");
            if (icoStream != null)
            {
                using var fs = File.Create(Path.Combine(BundleDestDir, "MasterCAD.ico"));
                icoStream.CopyTo(fs);
            }
        }

        private static void ConfigureTrustedPaths(string trustedDir)
        {
            using var baseKey = Registry.CurrentUser.OpenSubKey(@"Software\Autodesk\AutoCAD\R25.0", writable: false);
            if (baseKey == null) return;

            foreach (var releaseName in baseKey.GetSubKeyNames())
            {
                using var profilesKey = baseKey.OpenSubKey($@"{releaseName}\Profiles", writable: false);
                if (profilesKey == null) continue;

                foreach (var profileName in profilesKey.GetSubKeyNames())
                {
                    using var varsKey = profilesKey.OpenSubKey($@"{profileName}\Variables", writable: true);
                    if (varsKey == null) continue;

                    string cur = varsKey.GetValue("TRUSTEDPATHS")?.ToString() ?? string.Empty;
                    var parts = cur.Split(';', StringSplitOptions.RemoveEmptyEntries)
                                   .Select(p => p.Trim())
                                   .Where(p => p.Length > 0)
                                   .ToList();

                    if (!parts.Any(p => p.Equals(trustedDir, StringComparison.OrdinalIgnoreCase)))
                    {
                        parts.Add(trustedDir);
                        varsKey.SetValue("TRUSTEDPATHS", string.Join(";", parts) + ";");
                    }
                }
            }
        }

        private static void CreateDesktopShortcut()
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell")
                ?? throw new InvalidOperationException("Không khởi tạo được WScript.Shell.");
            dynamic shell = Activator.CreateInstance(shellType)!;
            try
            {
                dynamic shortcut = shell.CreateShortcut(ShortcutPath);
                shortcut.TargetPath = AcadExePath;
                shortcut.Arguments = "/nologo";
                string icoPath = Path.Combine(BundleDestDir, "MasterCAD.ico");
                shortcut.IconLocation = File.Exists(icoPath) ? $"{icoPath}, 0" : $"{AcadExePath}, 0";
                shortcut.Description = "AutoCAD 2025 - Master CAD Suite";
                shortcut.Save();
            }
            finally
            {
                Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
