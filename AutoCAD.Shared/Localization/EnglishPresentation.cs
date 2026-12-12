using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
#if MYCAD
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using MyCAD.AutoCAD.Compat;
#endif

namespace AutoCAD.Shared.Localization
{
    public static class EnglishPresentation
    {
        public static string Text(string value)
        {
#if MYCAD
            return string.IsNullOrEmpty(value) ? value : Catalog.Value.Translate(value);
#else
            return value;
#endif
        }

        public static T Display<T>(T value) =>
            value is string text ? (T)(object)Text(text) : value;

#if MYCAD
        private static readonly Lazy<TranslationCatalog> Catalog = new(TranslationCatalog.Load);

        [ModuleInitializer]
        internal static void InitializeMyCadPresentation() => MyCadCompatRuntime.PresentText = Text;

        private sealed class TranslationCatalog
        {
            private static readonly Regex Placeholder = new(@"⟦(\d+)⟧", RegexOptions.CultureInvariant);
            private static readonly Regex Vietnamese = new("[ÀÁÂÃÈÉÊÌÍÒÓÔÕÙÚÝàáâãèéêìíòóôõùúýĂăĐđĨĩŨũƠơƯưẠ-ỹ]", RegexOptions.CultureInvariant);
            private readonly Dictionary<string, string> _exact = new(StringComparer.Ordinal);
            private readonly Dictionary<char, List<Entry>> _groupedTemplates = new();
            private readonly List<Entry> _variablePrefix = new();

            private TranslationCatalog(Dictionary<string, string> source)
            {
                foreach (var pair in source.OrderByDescending(pair => Placeholder.Replace(pair.Key, "").Length))
                {
                    var placeholders = Placeholder.Matches(pair.Key).Cast<Match>().ToArray();
                    if (placeholders.Length == 0)
                    {
                        _exact[pair.Key] = pair.Value;
                        continue;
                    }

                    int cursor = 0;
                    var pattern = new System.Text.StringBuilder(@"\A");
                    foreach (var hole in placeholders)
                    {
                        pattern.Append(Regex.Escape(pair.Key.Substring(cursor, hole.Index - cursor)));
                        pattern.Append("(?<p").Append(hole.Groups[1].Value).Append(">[^\r\n]*?)");
                        cursor = hole.Index + hole.Length;
                    }
                    pattern.Append(Regex.Escape(pair.Key.Substring(cursor))).Append(@"\z");
                    var entry = new Entry(pair.Key[..placeholders[0].Index], pair.Value,
                        new Regex(pattern.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50)));
                    if (entry.Prefix.Length == 0)
                        _variablePrefix.Add(entry);
                    else
                    {
                        if (!_groupedTemplates.TryGetValue(entry.Prefix[0], out var entries))
                            _groupedTemplates.Add(entry.Prefix[0], entries = new List<Entry>());
                        entries.Add(entry);
                    }
                }
            }

            internal static TranslationCatalog Load()
            {
                using Stream resource = typeof(EnglishPresentation).Assembly.GetManifestResourceStream(
                    "MasterCAD.Localization.LegacyText.en.json") ??
                    throw new InvalidOperationException("The MyCAD English text catalog is missing.");
                var entries = JsonSerializer.Deserialize<Dictionary<string, string>>(resource) ??
                    throw new InvalidOperationException("The MyCAD English text catalog is empty.");
                return new TranslationCatalog(entries);
            }

            internal string Translate(string source)
            {
                if (!Vietnamese.IsMatch(source)) return source;
                if (TranslateWhole(source) is { } whole) return whole;
                if (!source.Contains('\n')) return source;
                return string.Join("\n", source.Split('\n').Select(line => TranslateWhole(line) ?? line));
            }

            private string? TranslateWhole(string source)
            {
                string core = source.Trim();
                if (core.Length == 0 || !Vietnamese.IsMatch(core)) return null;
                string? result = _exact.GetValueOrDefault(core);
                if (result == null && _groupedTemplates.TryGetValue(core[0], out var candidates))
                    result = Match(core, candidates);
                result ??= Match(core, _variablePrefix);
                if (result == null) return null;
                int start = source.IndexOf(core, StringComparison.Ordinal);
                return source[..start] + result + source[(start + core.Length)..];
            }

            private string? Match(string text, IEnumerable<Entry> entries)
            {
                foreach (var entry in entries)
                {
                    if (!text.StartsWith(entry.Prefix, StringComparison.Ordinal)) continue;
                    try
                    {
                        var match = entry.Pattern.Match(text);
                        if (match.Success)
                            return Placeholder.Replace(entry.Translation, placeholder =>
                            {
                                string value = match.Groups["p" + placeholder.Groups[1].Value].Value;
                                return _exact.GetValueOrDefault(value, value);
                            });
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        // A long file name or diagnostic must still reach the user.
                    }
                }
                return null;
            }

            private sealed record Entry(string Prefix, string Translation, Regex Pattern);
        }
#endif
    }

    public sealed class EnglishChoiceLabels
    {
        public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
            "Enabled", typeof(bool), typeof(EnglishChoiceLabels), new PropertyMetadata(false, OnEnabled));

        public static void SetEnabled(DependencyObject element, bool value) => element.SetValue(EnabledProperty, value);
        public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

        private static void OnEnabled(DependencyObject element, DependencyPropertyChangedEventArgs args)
        {
#if MYCAD
            if (!(bool)args.NewValue) return;
            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetBinding(TextBlock.TextProperty, new Binding { Converter = LabelConverter.Instance, Mode = BindingMode.OneWay });
            var template = new DataTemplate { VisualTree = label };
            if (element is ComboBox { IsEditable: false, ItemTemplate: null } combo &&
                string.IsNullOrEmpty(combo.DisplayMemberPath))
                combo.ItemTemplate = template;
            if (element is ComboBoxItem { ContentTemplate: null } item)
                item.ContentTemplate = template;
#endif
        }

        private sealed class LabelConverter : IValueConverter
        {
            internal static readonly LabelConverter Instance = new();

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
                value is string text ? EnglishPresentation.Text(text) : value;

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
                Binding.DoNothing;
        }
    }
}
