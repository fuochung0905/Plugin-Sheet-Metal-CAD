using AutoCAD.Shared.Localization;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD.Shared.UI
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

    public partial class CadParamsDialog : Window
    {
        private static readonly Dictionary<string, Dictionary<string, string>> MemoryCache = new(StringComparer.OrdinalIgnoreCase);

        private readonly string _cacheKey;
        private readonly List<ParamFieldSpec> _specs;
        private readonly Dictionary<string, FrameworkElement> _controls = new();
        private readonly Dictionary<string, string> _values = new();

        public CadParamsDialog(string cacheKey, string title, string subtitle, List<ParamFieldSpec> fields)
        {
            InitializeComponent();
            _cacheKey = cacheKey;
            _specs = fields;

            Title = title;
            TxtTitle.Text = EnglishPresentation.Display(title);
            TxtSubtitle.Text = EnglishPresentation.Display(subtitle);

            MemoryCache.TryGetValue(cacheKey, out var cached);
            BuildFieldRows(cached);
        }

        public static CadParamsDialog? Prompt(string cacheKey, string title, string subtitle, params ParamFieldSpec[] fields)
        {
            var dlg = new CadParamsDialog(cacheKey, title, subtitle, new List<ParamFieldSpec>(fields));
            bool? ok = AcadApp.ShowModalWindow(dlg);
            return ok == true ? dlg : null;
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
