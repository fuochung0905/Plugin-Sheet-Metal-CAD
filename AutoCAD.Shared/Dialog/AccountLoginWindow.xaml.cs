using System;
using System.Threading;
using System.Windows;
using Cad.Contracts.Common;

namespace AutoCAD.Shared.UI
{
    public partial class AccountLoginWindow : Window
    {
        private readonly CancellationTokenSource _bridgeCts = new();

        public AccountLoginWindow(string? initialReason = null)
        {
            InitializeComponent();
            if (!string.IsNullOrWhiteSpace(initialReason))
                TxtReason.Text = initialReason;

            Loaded += (_, _) =>
            {
                SupabaseLicenseClient.StartLocalWebBridge(status =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        TxtStatus.Text = $"Đã nhận phiên từ Web: {status.Email}";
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
            TxtStatus.Text = "Đang xác thực tài khoản...";
            try
            {
                var status = await SupabaseLicenseClient.SignInWithPasswordAsync(TxtEmail.Text, TxtPassword.Password);
                if (status.IsValid)
                {
                    TxtStatus.Text = $"Đã đăng nhập: {status.Email} (HSD: {status.ExpiryDisplay})";
                    DialogResult = true;
                    Close();
                    return;
                }
                TxtReason.Text = status.Message;
                TxtStatus.Text = "Đăng nhập không thành công.";
            }
            catch (Exception ex)
            {
                TxtReason.Text = ex.Message;
                TxtStatus.Text = "Lỗi kết nối.";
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
                TxtReason.Text = check.Message;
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
