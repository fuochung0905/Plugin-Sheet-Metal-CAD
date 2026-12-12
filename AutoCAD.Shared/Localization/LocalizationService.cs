using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using Microsoft.Win32;

namespace AutoCAD.Shared.Localization
{
    /// <summary>
    /// Quản lý tài nguyên đa ngôn ngữ (Tiếng Việt / English) cho WPF Palette, Dialog và Ribbon.
    /// Lưu lựa chọn ngôn ngữ vào Registry và cập nhật trực tiếp ResourceDictionary không cần khởi động lại AutoCAD.
    /// </summary>
    public static class LocalizationService
    {
        private const string RegKeyPath = @"Software\MasterCADSuite";
        private const string RegValueName = "Language";
        private const string DictMarker = "/Localization/Strings.";

        private static string _currentLanguage = LoadSavedLanguage();
        private static ResourceDictionary? _activeDict;

        public static string CurrentLanguage => _currentLanguage;

        public static event Action<string>? LanguageChanged;

        public static void SetLanguage(string langCode)
        {
#if MYCAD
            const string normalized = "en";
#else
            string normalized = string.Equals(langCode, "en", StringComparison.OrdinalIgnoreCase)
                ? "en"
                : "vi";
#endif

            if (string.Equals(_currentLanguage, normalized, StringComparison.OrdinalIgnoreCase) && _activeDict != null)
            {
                return;
            }

            _currentLanguage = normalized;
#if !MYCAD
            SaveLanguage(normalized);
#endif

            try
            {
                CultureInfo.CurrentUICulture = new CultureInfo(normalized == "en" ? "en-US" : "vi-VN");
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("LocalizationService", swallowedException);
                // Ignore culture fallback errors
            }

            _activeDict = LoadDictionary(normalized);
            LanguageChanged?.Invoke(normalized);
        }

        public static string Get(string key, string fallback = "")
        {
            _activeDict ??= LoadDictionary(_currentLanguage);
            if (_activeDict != null && _activeDict.Contains(key) && _activeDict[key] is string s)
            {
                return s;
            }
            return string.IsNullOrEmpty(fallback) ? key : fallback;
        }

        /// <summary>Trả về chuỗi theo ngôn ngữ hiện tại (tiện cho Ribbon, Tooltip và thông báo C#).</summary>
        public static string T(string vi, string en)
            => string.Equals(_currentLanguage, "en", StringComparison.OrdinalIgnoreCase) ? en : vi;

        /// <summary>
        /// Gắn hoặc thay thế ResourceDictionary ngôn ngữ vào một WPF Control/Window.
        /// Tự động đăng ký cập nhật khi người dùng đổi ngôn ngữ.
        /// </summary>
        public static void Attach(FrameworkElement element)
        {
            ApplyTo(element);

            void OnChanged(string _) => element.Dispatcher.BeginInvoke(new Action(() => ApplyTo(element)));
            LanguageChanged += OnChanged;
            element.Unloaded += (_, _) => LanguageChanged -= OnChanged;
        }

        public static void ApplyTo(FrameworkElement element)
        {
            var dict = LoadDictionary(_currentLanguage);
            if (dict == null) return;

            var merged = element.Resources.MergedDictionaries;
            var existing = merged.FirstOrDefault(d =>
                d.Source != null && d.Source.OriginalString.Contains(DictMarker, StringComparison.OrdinalIgnoreCase));
            if (existing != null)
            {
                merged.Remove(existing);
            }
            merged.Add(dict);
        }

        private static ResourceDictionary? LoadDictionary(string lang)
        {
            try
            {
                var uri = new Uri($"/AutoCAD.Shared;component/Localization/Strings.{lang}.xaml", UriKind.Relative);
                return new ResourceDictionary { Source = uri };
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("LocalizationService", swallowedException);
                return null;
            }
        }

        private static string LoadSavedLanguage()
        {
#if MYCAD
            return "en";
#else
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(RegKeyPath, writable: false);
                string? val = key?.GetValue(RegValueName) as string;
                return string.Equals(val, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "vi";
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("LocalizationService", swallowedException);
                return "vi";
            }
#endif
        }

        private static void SaveLanguage(string lang)
        {
            try
            {
                using var key = Registry.CurrentUser.CreateSubKey(RegKeyPath, writable: true);
                key?.SetValue(RegValueName, lang, RegistryValueKind.String);
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("LocalizationService", swallowedException);
                // Ignore Registry write failure
            }
        }
    }
}
