using AutoCAD.Shared.Localization;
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

    public sealed class ParamPreset
    {
        public string Label { get; init; } = string.Empty;
        public Dictionary<string, string> Values { get; init; } = new(StringComparer.OrdinalIgnoreCase);

        public static ParamPreset Create(string label, params (string Key, string Value)[] pairs)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in pairs) dict[k] = v;
            return new ParamPreset { Label = label, Values = dict };
        }
    }

    public partial class ComponentParamsDialog : Window
    {
        private static readonly Dictionary<string, Dictionary<string, string>> MemoryCache = new(StringComparer.OrdinalIgnoreCase);

        private readonly string _cacheKey;
        private readonly List<ParamFieldSpec> _specs;
        private readonly Dictionary<string, FrameworkElement> _controls = new();
        private readonly Dictionary<string, FrameworkElement> _rows = new();
        private readonly Dictionary<string, string> _values = new();

        public ComponentParamsDialog(string cacheKey, string title, string subtitle, List<ParamFieldSpec> fields, ParamPreset[]? presets = null)
        {
            InitializeComponent();
            _cacheKey = cacheKey;
            _specs = fields;

            Title = title;
            TxtTitle.Text = EnglishPresentation.Display(title);
            TxtSubtitle.Text = EnglishPresentation.Display(subtitle);

            MemoryCache.TryGetValue(cacheKey, out var cached);
            BuildPresetsBar(presets);
            BuildFieldRows(cached);
            Loaded += (_, _) =>
            {
                if (Owner == null) WindowStartupLocation = WindowStartupLocation.CenterScreen;
                UpdatePreview();
            };
        }

        public static ComponentParamsDialog? Prompt(string cacheKey, string title, string subtitle, params ParamFieldSpec[] fields)
            => PromptWithPresets(cacheKey, title, subtitle, null, fields);

        public static ComponentParamsDialog? PromptWithPresets(string cacheKey, string title, string subtitle, ParamPreset[]? presets, params ParamFieldSpec[] fields)
        {
            EnsureCacheLoaded();
            var dialog = new ComponentParamsDialog(cacheKey, title, subtitle, new List<ParamFieldSpec>(fields), presets);

            bool? confirmed = AcadApp.ShowModalWindow(dialog);
            return confirmed == true ? dialog : null;
        }

        /// <summary>Quên giá trị nhớ của một ô (để giá trị mặc định mới — vd từ cấu hình dự án — có hiệu lực).</summary>
        public static void ForgetCachedField(string cacheKey, string fieldKey)
        {
            EnsureCacheLoaded();
            if (MemoryCache.TryGetValue(cacheKey, out var cachedValues) && cachedValues.Remove(fieldKey)) SaveCache();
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

        private void BuildPresetsBar(ParamPreset[]? presets)
        {
            if (presets == null || presets.Length == 0) return;
            PresetsHost.Visibility = Visibility.Visible;
            var btnStyle = TryFindResource("CadSecondaryBtn") as Style;
            foreach (var preset in presets)
            {
                var btn = new Button
                {
                    Content = preset.Label,
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(0, 0, 6, 4),
                    FontSize = 11.5
                };
                if (btnStyle != null) btn.Style = btnStyle;
                btn.Click += (_, _) => ApplyPreset(preset);
                PresetsHost.Children.Add(btn);
            }
        }

        private void ApplyPreset(ParamPreset preset)
        {
            foreach (var (key, val) in preset.Values)
            {
                if (!_controls.TryGetValue(key, out var ctrl)) continue;
                switch (ctrl)
                {
                    case TextBox tb:
                        tb.Text = val;
                        break;
                    case CheckBox chk:
                        if (bool.TryParse(val, out bool b)) chk.IsChecked = b;
                        break;
                    case ComboBox cmb:
                        for (int i = 0; i < cmb.Items.Count; i++)
                        {
                            if (string.Equals(cmb.Items[i]?.ToString(), val, StringComparison.OrdinalIgnoreCase))
                            {
                                cmb.SelectedIndex = i;
                                break;
                            }
                        }
                        break;
                }
            }
        }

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
                    chk.Checked += (_, _) => UpdatePreview();
                    chk.Unchecked += (_, _) => UpdatePreview();
                    FieldsHost.Children.Add(chk);
                    _controls[spec.Key] = chk;
                    _rows[spec.Key] = chk;
                    continue;
                }

                var row = new StackPanel { Margin = margin };
                row.Children.Add(new TextBlock
                {
                    Text = EnglishPresentation.Display(string.IsNullOrEmpty(spec.Unit) ? spec.Label : $"{spec.Label} ({spec.Unit})"),
                    Foreground = labelBrush,
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 0, 3)
                });

                string initVal = cached != null && cached.TryGetValue(spec.Key, out var cVal) ? cVal : spec.DefaultValue;

                if (spec.Kind == ParamFieldKind.Combo)
                {
                    var cmb = new ComboBox();
                    AutoCAD.Shared.Localization.EnglishChoiceLabels.SetEnabled(cmb, true);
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
                    cmb.SelectionChanged += (_, _) => UpdatePreview();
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
                    tb.TextChanged += (_, _) => UpdatePreview();
                    Grid.SetColumn(tb, 0);
                    grid.Children.Add(tb);

                    if (!string.IsNullOrEmpty(spec.Unit))
                    {
                        var u = new TextBlock
                        {
                            Text = EnglishPresentation.Display(spec.Unit),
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

            if (_controls.TryGetValue("placeMode", out var placeElem) && placeElem is ComboBox placeCmb)
            {
                void ApplyPlaceVisibility()
                {
                    bool pickFrameMode = (placeCmb.SelectedItem?.ToString() ?? "").StartsWith("Chọn 4");
                    var vis = pickFrameMode ? Visibility.Collapsed : Visibility.Visible;
                    if (_cacheKey == "CONVEYOR_ASSY")
                    {
                        foreach (var k in new[] { "l", "w" })
                            if (_rows.TryGetValue(k, out var r)) r.Visibility = vis;
                    }
                }
                placeCmb.SelectionChanged += (_, _) => ApplyPlaceVisibility();
                ApplyPlaceVisibility();
            }

            if (_controls.TryGetValue("driveType", out var driveElem) && driveElem is ComboBox driveCmb)
            {
                void ApplyDriveVisibility()
                {
                    string sel = driveCmb.SelectedItem?.ToString() ?? "";
                    bool isScrew = sel.Contains("Vít me");
                    bool isRotary = sel.Contains("Bàn xoay");
                    bool isConveyor = !isScrew && !isRotary;

                    SetRowVisibility(isConveyor, "load", "belt", "convSpeed", "pulley", "incline");
                    SetRowVisibility(isScrew, "mass", "force", "lead", "diameter", "length", "screwSpeed", "vertical");
                    SetRowVisibility(isRotary, "tableMass", "tableDiameter", "loadMass", "loadRadius", "angle", "time");
                    SetRowVisibility(isConveyor || isScrew, "friction", "accel");
                    SetRowVisibility(isRotary, "rotaryFriction");
                }
                driveCmb.SelectionChanged += (_, _) => ApplyDriveVisibility();
                ApplyDriveVisibility();
            }

            if (_controls.TryGetValue("arrayMode", out var arrElem) && arrElem is ComboBox arrCmb)
            {
                void ApplyArrayVisibility()
                {
                    bool isRect = (arrCmb.SelectedItem?.ToString() ?? "").Contains("chữ nhật");
                    SetRowVisibility(isRect, "cols", "rows", "colSpacing", "rowSpacing");
                    SetRowVisibility(!isRect, "count", "totalAngle");
                }
                arrCmb.SelectionChanged += (_, _) => ApplyArrayVisibility();
                ApplyArrayVisibility();
            }
        }

        private void SetRowVisibility(bool visible, params string[] keys)
        {
            var vis = visible ? Visibility.Visible : Visibility.Collapsed;
            foreach (var k in keys)
                if (_rows.TryGetValue(k, out var r)) r.Visibility = vis;
        }

        private void UpdatePreview()
        {
            if (PreviewCanvas == null) return;
            var current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var spec in _specs)
            {
                if (!_controls.TryGetValue(spec.Key, out var ctrl)) continue;
                current[spec.Key] = ctrl switch
                {
                    CheckBox chk => (chk.IsChecked == true).ToString(),
                    ComboBox cmb => cmb.SelectedItem?.ToString() ?? spec.DefaultValue,
                    TextBox tb => tb.Text.Trim(),
                    _ => spec.DefaultValue
                };
            }
            TxtPreviewDims.Text = EnglishPresentation.Display(ComponentPreviewRenderer.Render(PreviewCanvas, _cacheKey, current, _specs));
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
                            MessageBox.Show(EnglishPresentation.Display($"Giá trị '{spec.Label}' phải là số hợp lệ."), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Warning);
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
