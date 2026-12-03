using System;
using System.Windows;
using Cad.Host;

namespace AutoCAD.Shared.UI
{
    /// <summary>
    /// Giữ API cũ cho các module chưa chuyển sang Cad.Host — mọi lời gọi chuyển tiếp sang
    /// <see cref="CadHost.Current"/>.Ui.Palettes (Cad.Host.AutoCAD dựng PaletteSet thật, cùng GUID cũ).
    /// Module mới: gọi thẳng CadHost.Current.Ui.Palettes.
    /// </summary>
    public static class PaletteSetManager
    {
        private static IPaletteService Palettes => CadHost.Current.Ui.Palettes;

        public static void RegisterTab(string key, string title, Func<UIElement> factory) =>
            Palettes.RegisterTab(key, title, () => factory(), PaletteSide.Left);

        public static void ShowOnStartup(string defaultTabKey = "AiAssistant") => Palettes.ShowOnStartup(defaultTabKey);

        public static void ShowTab(string key) => Palettes.ShowTab(key);

        public static bool IsRightPaletteVisible => CadHost.IsInitialized && Palettes.IsVisible(PaletteSide.Right);

        public static void RegisterRightTab(string key, string title, Func<UIElement> factory) =>
            Palettes.RegisterTab(key, title, () => factory(), PaletteSide.Right);

        public static void ShowRightTab(string key) => Palettes.ShowTab(key);
    }
}
