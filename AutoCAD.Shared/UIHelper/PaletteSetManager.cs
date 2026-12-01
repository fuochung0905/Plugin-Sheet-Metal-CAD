using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows;
using Autodesk.AutoCAD.Windows;

namespace AutoCAD.Shared.UI
{
    /// <summary>
    /// Manages a single dockable AutoCAD PaletteSet hosting all suite UserControls
    /// (Project Browser, AI Assistant, Sheet Metal, Mechanical, Scan-to-CAD, Pressure Vessel).
    /// </summary>
    public static class PaletteSetManager
    {
        private static readonly Guid SuitePaletteGuid = new("A8D4E2F1-4B6C-4D8E-9F0A-1B2C3D4E5F60");
        private static PaletteSet? _paletteSet;

        private sealed class RegisteredTab
        {
            public string Key { get; init; } = string.Empty;
            public string Title { get; init; } = string.Empty;
            public Func<UIElement> Factory { get; init; } = null!;
            public int PaletteIndex { get; set; } = -1;
        }

        private static readonly List<RegisteredTab> Tabs = new();
        private static readonly Dictionary<string, RegisteredTab> TabMap = new(StringComparer.OrdinalIgnoreCase);

        public static void RegisterTab(string key, string title, Func<UIElement> factory)
        {
            if (TabMap.ContainsKey(key)) return;

            var entry = new RegisteredTab
            {
                Key = key,
                Title = title,
                Factory = factory
            };

            Tabs.Add(entry);
            TabMap[key] = entry;

            if (_paletteSet != null)
            {
                AttachTabToPaletteSet(_paletteSet, entry);
            }
        }

        public static void ShowTab(string key)
        {
            EnsurePaletteSet();
            if (_paletteSet == null) return;

            if (TabMap.TryGetValue(key, out var tab) && tab.PaletteIndex >= 0)
            {
                _paletteSet.Visible = true;
                _paletteSet.Activate(tab.PaletteIndex);
            }
            else
            {
                _paletteSet.Visible = true;
            }
        }

        public static void EnsurePaletteSet()
        {
            if (_paletteSet != null) return;

            _paletteSet = new PaletteSet("MASTER CAD SUITE 2025", SuitePaletteGuid)
            {
                Style = PaletteSetStyles.ShowPropertiesMenu
                      | PaletteSetStyles.ShowAutoHideButton
                      | PaletteSetStyles.ShowCloseButton,
                MinimumSize = new System.Drawing.Size(420, 520),
                Size = new System.Drawing.Size(560, 720),
                DockEnabled = DockSides.Left | DockSides.Right | DockSides.None
            };

            foreach (var tab in Tabs)
            {
                AttachTabToPaletteSet(_paletteSet, tab);
            }
        }

        private static void AttachTabToPaletteSet(PaletteSet paletteSet, RegisteredTab tab)
        {
            var visual = tab.Factory();
            paletteSet.AddVisual(tab.Title, visual);
            tab.PaletteIndex = paletteSet.Count - 1;
        }
    }
}
