using System;
using System.Windows;
using System.Windows.Threading;
using AutoCAD.Shared.Localization;

namespace AutoCAD.Shared.UI
{
    /// <summary>
    /// Hộp thoại loading tối màu hiển thị phần trăm (%) khi nạp bộ plugin Master CAD Suite.
    /// </summary>
    public partial class LoadingSplashWindow : Window
    {
        public LoadingSplashWindow()
        {
            InitializeComponent();
            LocalizationService.ApplyTo(this);
            TxtStatus.Text = EnglishPresentation.Display(LocalizationService.Get("SplashInit", TxtStatus.Text));
            TxtModules.Text = LocalizationService.T(TxtModules.Text, "Mechanical, sheet metal, scan-to-CAD and vessels");
            TxtDetail.Text = LocalizationService.T(TxtDetail.Text, "Preparing the workspace...");
#if MYCAD
            TxtHost.Text = "MyCAD";
#endif
        }

        /// <summary>
        /// Cập nhật tiến độ phần trăm (0..100), tiêu đề trạng thái và chi tiết bước hiện tại,
        /// đồng thời ép WPF render lại ngay trên UI thread trong quá trình AutoCAD nạp plugin.
        /// </summary>
        public void UpdateProgress(int percent, string status, string? detail = null)
        {
            int clamped = Math.Clamp(percent, 0, 100);

            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => ApplyProgress(clamped, status, detail));
                return;
            }

            ApplyProgress(clamped, status, detail);
            PumpUi();
        }

        private void ApplyProgress(int percent, string status, string? detail)
        {
            ProgressBar.Value = percent;
            TxtPercent.Text = $"{percent}%";
            TxtStatus.Text = EnglishPresentation.Display(status);
            if (!string.IsNullOrWhiteSpace(detail))
            {
                TxtDetail.Text = EnglishPresentation.Display(detail);
            }
        }

        /// <summary>
        /// Cho phép WPF xử lý hàng đợi Render/Loaded trong khi khối khởi tạo đồng bộ đang chạy.
        /// </summary>
        public void PumpUi()
        {
            try
            {
                DispatcherFrame frame = new();
                Dispatcher.CurrentDispatcher.BeginInvoke(
                    DispatcherPriority.Background,
                    new DispatcherOperationCallback(_ =>
                    {
                        frame.Continue = false;
                        return null;
                    }),
                    null);
                Dispatcher.PushFrame(frame);
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("LoadingSplashWindow.xaml", swallowedException);
                // Bỏ qua nếu Dispatcher đang tắt.
            }
        }

        /// <summary>Đóng splash an toàn (không ném ngoại lệ nếu cửa sổ đã đóng).</summary>
        public void CloseSafely()
        {
            try
            {
                if (!Dispatcher.CheckAccess())
                {
                    Dispatcher.BeginInvoke(new Action(CloseSafely));
                    return;
                }

                if (IsVisible)
                {
                    Close();
                }
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("LoadingSplashWindow.xaml", swallowedException);
                // AutoCAD đang đóng hoặc cửa sổ đã dispose.
            }
        }
    }
}
