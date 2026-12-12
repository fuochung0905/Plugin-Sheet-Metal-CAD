using System;
using System.Windows.Markup;

namespace AutoCAD.Shared.Localization
{
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class UiStringExtension : MarkupExtension
    {
        public UiStringExtension(string key) => Key = key;

        public string Key { get; }

        public override object ProvideValue(IServiceProvider serviceProvider) => LocalizationService.Get(Key);
    }
}
