using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace MechanicalToolkit.UI
{
    public enum ParamFieldKind
    {
        Number,
        Text,
        Combo,
        Bool
    }

    public sealed class ParamFieldSpec
    {
        public string Key { get; init; } = string.Empty;
        public string Label { get; init; } = string.Empty;
        public ParamFieldKind Kind { get; init; } = ParamFieldKind.Number;
        public string DefaultValue { get; init; } = string.Empty;
        public bool DefaultBool { get; init; } = true;
        public string[] Options { get; init; } = Array.Empty<string>();
        public string Unit { get; init; } = string.Empty;

        public static ParamFieldSpec Num(string key, string label, double defaultVal, string unit = "mm") => new()
        {
            Key = key,
            Label = label,
            Kind = ParamFieldKind.Number,
            DefaultValue = defaultVal.ToString("G", CultureInfo.InvariantCulture),
            Unit = unit
        };

        public static ParamFieldSpec Str(string key, string label, string defaultVal) => new()
        {
            Key = key,
            Label = label,
            Kind = ParamFieldKind.Text,
            DefaultValue = defaultVal
        };

        public static ParamFieldSpec Combo(string key, string label, string[] options, string? defaultOption = null) => new()
        {
            Key = key,
            Label = label,
            Kind = ParamFieldKind.Combo,
            Options = options,
            DefaultValue = defaultOption ?? (options.Length > 0 ? options[0] : string.Empty)
        };

        public static ParamFieldSpec Check(string key, string label, bool defaultVal = true) => new()
        {
            Key = key,
            Label = label,
            Kind = ParamFieldKind.Bool,
            DefaultBool = defaultVal
        };
    }

    public partial class ComponentParamsDialog : Window
    {
        private static readonly Dictionary<string, Dictionary<string, string>> MemoryCache = new(StringComparer.OrdinalIgnoreCase);

        private readonly string _cacheKey;
        private readonly List<ParamFieldSpec> _specs;
        private readonly Dictionary<string, FrameworkElement> _controls = new();
        private readonly Dictionary<string, FrameworkElement> _rows = new();
        private readonly Dictionary<string, string> _values = new();

        public ComponentParamsDialog(string cacheKey, string title, string subtitle, List<ParamFieldSpec> fields)
        {
            InitializeComponent();
            _cacheKey = cacheKey;
            _specs = fields;

            Title = title;
            TxtTitle.Text = title;
            TxtSubtitle.Text = subtitle;

            MemoryCache.TryGetValue(cacheKey, out var cached);
            BuildFieldRows(cached);
        }

        /// <summary>true: khi lệnh đã có thông số lần trước, hỏi trên dòng lệnh [LanTruoc/HopThoai] thay vì mở hộp thoại ngay.</summary>
        public static bool QuickRepeatEnabled { get; set; } = false;

        public static ComponentParamsDialog? Prompt(string cacheKey, string title, string subtitle, params ParamFieldSpec[] fields)
        {
            EnsureCacheLoaded();
            var dialog = new ComponentParamsDialog(cacheKey, title, subtitle, new List<ParamFieldSpec>(fields));

            if (QuickRepeatEnabled && MemoryCache.TryGetValue(cacheKey, out var cachedValues) && cachedValues.Count > 0)
            {
                var editor = AcadApp.DocumentManager.MdiActiveDocument?.Editor;
                if (editor != null)
                {
                    var options = new Autodesk.AutoCAD.EditorInput.PromptKeywordOptions(
                        $"\n{title} — lần trước: {dialog.SummarizeCachedValues(cachedValues)}\nDùng thông số: ")
                    {
                        AllowNone = true
                    };
                    options.Keywords.Add("LanTruoc");
                    options.Keywords.Add("HopThoai");
                    options.Keywords.Default = "LanTruoc";
                    var answer = editor.GetKeywords(options);
                    if (answer.Status == Autodesk.AutoCAD.EditorInput.PromptStatus.Cancel) return null;
                    bool reuse = answer.Status == Autodesk.AutoCAD.EditorInput.PromptStatus.None
                                 || (answer.Status == Autodesk.AutoCAD.EditorInput.PromptStatus.OK && answer.StringResult == "LanTruoc");
                    if (reuse)
                    {
                        dialog.LoadValuesFromCache(cachedValues);
                        dialog.Close();
                        return dialog;
                    }
                }
            }

            bool? confirmed = AcadApp.ShowModalWindow(dialog);
            return confirmed == true ? dialog : null;
        }

        /// <summary>Quên giá trị nhớ của một ô (để giá trị mặc định mới — vd từ cấu hình dự án — có hiệu lực).</summary>
        public static void ForgetCachedField(string cacheKey, string fieldKey)
        {
            EnsureCacheLoaded();
            if (MemoryCache.TryGetValue(cacheKey, out var cachedValues) && cachedValues.Remove(fieldKey)) SaveCache();
        }

        private void LoadValuesFromCache(Dictionary<string, string> cachedValues)
        {
            foreach (var spec in _specs)
            {
                if (cachedValues.TryGetValue(spec.Key, out var cachedValue))
                {
                    if (spec.Kind == ParamFieldKind.Combo && spec.Options.Length > 0 && Array.IndexOf(spec.Options, cachedValue) < 0)
                        cachedValue = spec.DefaultValue; // danh sách lựa chọn đã đổi
                    _values[spec.Key] = cachedValue;
                }
                else
                {
                    _values[spec.Key] = spec.Kind == ParamFieldKind.Bool ? spec.DefaultBool.ToString() : spec.DefaultValue;
                }
            }
        }

        private string SummarizeCachedValues(Dictionary<string, string> cachedValues)
        {
            var parts = new List<string>();
            foreach (var spec in _specs)
            {
                if (!cachedValues.TryGetValue(spec.Key, out var value)) continue;
                string shown = spec.Kind == ParamFieldKind.Bool ? (value == bool.TrueString ? "có" : "không") : value + (spec.Kind == ParamFieldKind.Number ? spec.Unit : string.Empty);
                parts.Add($"{spec.Label}={shown}");
                if (parts.Count >= 5) break;
            }
            string summary = string.Join("; ", parts);
            return summary.Length > 160 ? summary.Substring(0, 157) + "..." : summary;
        }

        // ---------- Lưu thông số giữa các phiên AutoCAD (%AppData%\MasterCAD\component-params.json)
        private static bool _cacheLoaded;

        private static string CacheFilePath =>
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MasterCAD", "component-params.json");

        private static void EnsureCacheLoaded()
        {
            if (_cacheLoaded) return;
            _cacheLoaded = true;
            try
            {
                if (!System.IO.File.Exists(CacheFilePath)) return;
                var loaded = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(System.IO.File.ReadAllText(CacheFilePath));
                if (loaded == null) return;
                foreach (var pair in loaded)
                    MemoryCache[pair.Key] = new Dictionary<string, string>(pair.Value, StringComparer.OrdinalIgnoreCase);
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("ComponentParamsDialog.xaml", swallowedException);
                // file hỏng → bỏ qua, dùng mặc định
            }
        }

        private static void SaveCache()
        {
            try
            {
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(CacheFilePath)!);
                System.IO.File.WriteAllText(CacheFilePath, System.Text.Json.JsonSerializer.Serialize(MemoryCache,
                    new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("ComponentParamsDialog.xaml", swallowedException);
                // không ghi được → chỉ nhớ trong phiên
            }
        }

        public double GetDouble(string key, double fallback = 0.0)
        {
            if (_values.TryGetValue(key, out var raw) &&
                double.TryParse(raw.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                return val;
            }
            return fallback;
        }

        public int GetInt(string key, int fallback = 1)
        {
            if (_values.TryGetValue(key, out var raw) &&
                int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val))
            {
                return val;
            }
            return fallback;
        }

        public string GetString(string key, string fallback = "") =>
            _values.TryGetValue(key, out var raw) ? raw : fallback;

        public bool GetBool(string key, bool fallback = true) =>
            _values.TryGetValue(key, out var raw) && bool.TryParse(raw, out bool val) ? val : fallback;

        private void BuildFieldRows(Dictionary<string, string>? cached)
        {
            var labelBrush = new SolidColorBrush(Color.FromRgb(155, 166, 184));
            var unitBrush = new SolidColorBrush(Color.FromRgb(110, 120, 138));

            for (int i = 0; i < _specs.Count; i++)
            {
                var spec = _specs[i];
                var margin = i == _specs.Count - 1 ? new Thickness(0) : new Thickness(0, 0, 0, 9);

                if (spec.Kind == ParamFieldKind.Bool)
                {
                    bool checkedVal = spec.DefaultBool;
                    if (cached != null && cached.TryGetValue(spec.Key, out var cBool) && bool.TryParse(cBool, out bool parsed))
                    {
                        checkedVal = parsed;
                    }

                    var chk = new CheckBox
                    {
                        Content = spec.Label,
                        IsChecked = checkedVal,
                        Margin = margin
                    };
                    FieldsHost.Children.Add(chk);
                    _controls[spec.Key] = chk;
                    _rows[spec.Key] = chk;
                    continue;
                }

                var row = new StackPanel { Margin = margin };
                row.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(spec.Unit) ? spec.Label : $"{spec.Label} ({spec.Unit})",
                    Foreground = labelBrush,
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 0, 3)
                });

                string initVal = cached != null && cached.TryGetValue(spec.Key, out var cVal) ? cVal : spec.DefaultValue;

                if (spec.Kind == ParamFieldKind.Combo)
                {
                    var cmb = new ComboBox();
                    int selIdx = 0;
                    for (int o = 0; o < spec.Options.Length; o++)
                    {
                        cmb.Items.Add(spec.Options[o]);
                        if (string.Equals(spec.Options[o], initVal, StringComparison.OrdinalIgnoreCase))
                        {
                            selIdx = o;
                        }
                    }
                    if (cmb.Items.Count > 0) cmb.SelectedIndex = selIdx;
                    row.Children.Add(cmb);
                    _controls[spec.Key] = cmb;
                }
                else
                {
                    var grid = new Grid();
                    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    if (!string.IsNullOrEmpty(spec.Unit))
                    {
                        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    }

                    var tb = new TextBox { Text = initVal };
                    Grid.SetColumn(tb, 0);
                    grid.Children.Add(tb);

                    if (!string.IsNullOrEmpty(spec.Unit))
                    {
                        var u = new TextBlock
                        {
                            Text = spec.Unit,
                            Foreground = unitBrush,
                            FontSize = 11,
                            VerticalAlignment = VerticalAlignment.Center,
                            Margin = new Thickness(8, 0, 0, 0)
                        };
                        Grid.SetColumn(u, 1);
                        grid.Children.Add(u);
                    }

                    row.Children.Add(grid);
                    _controls[spec.Key] = tb;
                }

                FieldsHost.Children.Add(row);
                _rows[spec.Key] = row;
            }

            if (_controls.TryGetValue("sourceMode", out var srcElem) && srcElem is ComboBox srcCmb)
            {
                void ApplySourceVisibility()
                {
                    bool gridMode = (srcCmb.SelectedItem?.ToString() ?? "").StartsWith("Quét");
                    var vis = gridMode ? Visibility.Collapsed : Visibility.Visible;
                    foreach (var k in new[] { "l", "w", "span", "postSpan" })
                        if (_rows.TryGetValue(k, out var r)) r.Visibility = vis;
                }
                srcCmb.SelectionChanged += (_, _) => ApplySourceVisibility();
                ApplySourceVisibility();
            }
        }

        private void BtnConfirm_Click(object sender, RoutedEventArgs e)
        {
            var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var spec in _specs)
            {
                if (!_controls.TryGetValue(spec.Key, out var ctrl)) continue;

                string val = string.Empty;
                switch (ctrl)
                {
                    case CheckBox chk:
                        val = (chk.IsChecked == true).ToString();
                        break;
                    case ComboBox cmb:
                        val = cmb.SelectedItem?.ToString() ?? spec.DefaultValue;
                        break;
                    case TextBox tb:
                        val = tb.Text.Trim();
                        if (spec.Kind == ParamFieldKind.Number &&
                            !double.TryParse(val.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                        {
                            MessageBox.Show($"Giá trị '{spec.Label}' phải là số hợp lệ.", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                            tb.Focus();
                            tb.SelectAll();
                            return;
                        }
                        break;
                }

                _values[spec.Key] = val;
                saved[spec.Key] = val;
            }

            MemoryCache[_cacheKey] = saved;
            SaveCache();
            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
