using System;
using System.Collections.Generic;
using System.Windows;
using Autodesk.AutoCAD.Windows;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD.Shared.UI
{
    /// <summary>
    /// Manages a single dockable AutoCAD PaletteSet hosting all suite UserControls
    /// (Project Browser, AI Assistant, Sheet Metal, Mechanical, Scan-to-CAD, Pressure Vessel).
    /// </summary>
    public static class PaletteSetManager
    {
        private static readonly Guid SuitePaletteGuid = new("A8D4E2F1-4B6C-4D8E-9F0A-1B2C3D4E5F60");
        private static readonly Guid RightInspectorGuid = new("B9E5F3A2-5C7D-4E9F-8A1B-2C3D4E5F6071");
        private static PaletteSet? _paletteSet;
        private static PaletteSet? _rightPaletteSet;

        private sealed class RegisteredTab
        {
            public string Key { get; init; } = string.Empty;
            public string Title { get; init; } = string.Empty;
            public Func<UIElement> Factory { get; init; } = null!;
            public int PaletteIndex { get; set; } = -1;
        }

        private static readonly List<RegisteredTab> Tabs = new();
        private static readonly Dictionary<string, RegisteredTab> TabMap = new(StringComparer.OrdinalIgnoreCase);

        private static readonly List<RegisteredTab> RightTabs = new();
        private static readonly Dictionary<string, RegisteredTab> RightTabMap = new(StringComparer.OrdinalIgnoreCase);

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

        public static void ShowOnStartup(string defaultTabKey = "AiAssistant")
        {
            ShowTab(defaultTabKey, forceDockLeft: true);

            // Đảm bảo giữ vị trí dock bên trái sau khi AutoCAD hoàn tất bố cục khởi động
            void OnFirstIdle(object? sender, EventArgs e)
            {
                AcadApp.Idle -= OnFirstIdle;
                if (_paletteSet == null) return;
                try
                {
                    _paletteSet.Visible = true;
                    if (_paletteSet.Dock != DockSides.Left)
                    {
                        _paletteSet.Dock = DockSides.Left;
                    }
                    if (TabMap.TryGetValue(defaultTabKey, out var tab) && tab.PaletteIndex >= 0)
                    {
                        _paletteSet.Activate(tab.PaletteIndex);
                    }
                }
                catch (System.Exception swallowedException)
                {
                    AutoCAD.Shared.Utils.ErrorLog.Write("PaletteSetManager", swallowedException);
                    // Bỏ qua nếu host chưa sẵn sàng
                }
            }

            AcadApp.Idle -= OnFirstIdle;
            AcadApp.Idle += OnFirstIdle;
        }

        public static void ShowTab(string key) => ShowTab(key, forceDockLeft: false);

        private static void ShowTab(string key, bool forceDockLeft)
        {
            EnsurePaletteSet();
            if (_paletteSet == null) return;

            _paletteSet.Visible = true;
            try
            {
                if (forceDockLeft || _paletteSet.Dock == DockSides.None)
                {
                    _paletteSet.Dock = DockSides.Left;
                }
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("PaletteSetManager", swallowedException);
                // Best-effort dock
            }

            if (TabMap.TryGetValue(key, out var tab) && tab.PaletteIndex >= 0)
            {
                _paletteSet.Activate(tab.PaletteIndex);
            }
        }

        public static void EnsurePaletteSet()
        {
            if (_paletteSet != null) return;

            _paletteSet = new PaletteSet("MASTER CAD 2025", SuitePaletteGuid)
            {
                Style = PaletteSetStyles.ShowPropertiesMenu
                      | PaletteSetStyles.ShowAutoHideButton
                      | PaletteSetStyles.ShowCloseButton,
                MinimumSize = new System.Drawing.Size(390, 520),
                Size = new System.Drawing.Size(430, 760),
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

        // ============================================================
        // RIGHT-DOCKED PALETTESET (THUỘC TÍNH & THÔNG SỐ CẤU KIỆN)
        // ============================================================
        public static bool IsRightPaletteVisible => _rightPaletteSet != null && _rightPaletteSet.Visible;

        public static void RegisterRightTab(string key, string title, Func<UIElement> factory)
        {
            if (RightTabMap.ContainsKey(key)) return;

            var entry = new RegisteredTab
            {
                Key = key,
                Title = title,
                Factory = factory
            };

            RightTabs.Add(entry);
            RightTabMap[key] = entry;

            if (_rightPaletteSet != null)
            {
                AttachTabToPaletteSet(_rightPaletteSet, entry);
            }
        }

        public static void ShowRightTab(string key)
        {
            EnsureRightPaletteSet();
            if (_rightPaletteSet == null) return;

            _rightPaletteSet.Visible = true;
            try
            {
                if (_rightPaletteSet.Dock != DockSides.Right)
                {
                    _rightPaletteSet.Dock = DockSides.Right;
                }
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("PaletteSetManager", swallowedException);
                // Best-effort dock
            }

            if (RightTabMap.TryGetValue(key, out var tab) && tab.PaletteIndex >= 0)
            {
                _rightPaletteSet.Activate(tab.PaletteIndex);
            }
        }

        public static void EnsureRightPaletteSet()
        {
            if (_rightPaletteSet != null) return;

            _rightPaletteSet = new PaletteSet("THÔNG SỐ CẤU KIỆN", RightInspectorGuid)
            {
                Style = PaletteSetStyles.ShowPropertiesMenu
                      | PaletteSetStyles.ShowAutoHideButton
                      | PaletteSetStyles.ShowCloseButton,
                MinimumSize = new System.Drawing.Size(320, 420),
                Size = new System.Drawing.Size(360, 620),
                DockEnabled = DockSides.Right | DockSides.Left | DockSides.None
            };

            foreach (var tab in RightTabs)
            {
                AttachTabToPaletteSet(_rightPaletteSet, tab);
            }
        }
    }
}
