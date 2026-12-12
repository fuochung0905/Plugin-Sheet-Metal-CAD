using System;
using System.Threading;
using System.Windows;
using Cad.Contracts.Common;
using AutoCAD.Shared.Localization;
using static AutoCAD.Shared.Localization.LocalizationService;

namespace AutoCAD.Shared.UI
{
    public partial class AccountLoginWindow : Window
    {
        private readonly CancellationTokenSource _bridgeCts = new();

        public AccountLoginWindow(string? initialReason = null)
        {
            InitializeComponent();
            LocalizationService.ApplyTo(this);
            if (!string.IsNullOrWhiteSpace(initialReason))
                TxtReason.Text = EnglishPresentation.Display(initialReason);

            Loaded += (_, _) =>
            {
                SupabaseLicenseClient.StartLocalWebBridge(status =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        TxtStatus.Text = T($"Đã nhận phiên từ Web: {status.Email}", $"Signed in through the account portal: {status.Email}");
                        DialogResult = true;
                        Close();
                    });
                }, _bridgeCts.Token);
            };
            Closed += (_, _) => _bridgeCts.Cancel();
        }

        private async void BtnPasswordSignIn_Click(object sender, RoutedEventArgs e)
        {
            BtnPasswordSignIn.IsEnabled = false;
            TxtStatus.Text = T("Đang xác thực tài khoản...", "Verifying your account...");
            try
            {
                var status = await SupabaseLicenseClient.SignInWithPasswordAsync(TxtEmail.Text, TxtPassword.Password);
                if (status.IsValid)
                {
                    TxtStatus.Text = T($"Đã đăng nhập: {status.Email} (HSD: {status.ExpiryDisplay})",
                        $"Signed in: {status.Email} (expires {status.ExpiryDisplay}).");
                    DialogResult = true;
                    Close();
                    return;
                }
                TxtReason.Text = EnglishPresentation.Display(status.Message);
                TxtStatus.Text = T("Đăng nhập không thành công.", "Sign-in failed.");
            }
            catch (Exception ex)
            {
                TxtReason.Text = EnglishPresentation.Display(ex.Message);
                TxtStatus.Text = T("Lỗi kết nối.", "Connection failed.");
            }
            finally
            {
                BtnPasswordSignIn.IsEnabled = true;
            }
        }

        private void BtnOpenPortal_Click(object sender, RoutedEventArgs e)
        {
            SupabaseLicenseClient.OpenWebPortal();
        }

        private void BtnOfflineActivate_Click(object sender, RoutedEventArgs e)
        {
            string user = TxtOfflineUser.Text.Trim();
            string key = TxtOfflineKey.Text.Trim();
            var check = AccountLicenseService.ValidateKey(user, key);
            if (!check.IsValid)
            {
                TxtReason.Text = EnglishPresentation.Display(check.Message);
                return;
            }
            AccountLicenseService.SaveLocalLicense(user, key);
            DialogResult = true;
            Close();
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
