using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Autodesk.AutoCAD.Windows;
using Autodesk.Windows;
using AcadApplication = Autodesk.AutoCAD.ApplicationServices.Application;

namespace Cad.Host.AutoCAD
{
    internal sealed class UiService : IUiService
    {
        public IPaletteService Palettes { get; } = new PaletteService();
        public IRibbonService Ribbon { get; } = new RibbonService();

        public bool? ShowModal(object window) => window switch
        {
            System.Windows.Window wpfWindow => AcadApplication.ShowModalWindow(wpfWindow),
            System.Windows.Forms.Form form => AcadApplication.ShowModalDialog(form) == System.Windows.Forms.DialogResult.OK,
            _ => throw new ArgumentException("Cửa sổ phải là System.Windows.Window hoặc Form.", nameof(window))
        };

        public void ShowModeless(object window)
        {
            switch (window)
            {
                case System.Windows.Window wpfWindow: AcadApplication.ShowModelessWindow(wpfWindow); break;
                case System.Windows.Forms.Form form: AcadApplication.ShowModelessDialog(form); break;
                default: throw new ArgumentException("Cửa sổ phải là System.Windows.Window hoặc Form.", nameof(window));
            }
        }

        public void Alert(string message) => AcadApplication.ShowAlertDialog(message);

        public void FocusDrawing()
        {
            try
            {
                AcadApplication.MainWindow?.Focus();
                AcadApplication.DocumentManager.MdiActiveDocument?.Window?.Focus();
            }
            catch (System.Exception exception) { Diagnostics.ErrorLog.Write("FocusDrawing", exception); }
        }
    }

    // ===================================================================
    // Palette: hai PaletteSet (trái: bộ công cụ, phải: thông số cấu kiện)
    // GUID giữ nguyên như PaletteSetManager cũ để AutoCAD nhớ vị trí dock.
    // ===================================================================
    internal sealed class PaletteService : IPaletteService
    {
        private sealed class RegisteredTab
        {
            public string Key { get; init; } = string.Empty;
            public string Title { get; init; } = string.Empty;
            public Func<object> Factory { get; init; } = null!;
            public int PaletteIndex { get; set; } = -1;
        }

        private sealed class Side
        {
            public Side(string title, Guid guid, DockSides dock, System.Drawing.Size minimumSize, System.Drawing.Size size)
            {
                Title = title; Guid = guid; Dock = dock; MinimumSize = minimumSize; Size = size;
            }

            public string Title { get; }
            public Guid Guid { get; }
            public DockSides Dock { get; }
            public System.Drawing.Size MinimumSize { get; }
            public System.Drawing.Size Size { get; }
            public PaletteSet? Set { get; set; }
            public List<RegisteredTab> Tabs { get; } = new();
        }

        private readonly Side _left = new("MASTER CAD 2025", new Guid("A8D4E2F1-4B6C-4D8E-9F0A-1B2C3D4E5F60"), DockSides.Left,
                                          new System.Drawing.Size(390, 520), new System.Drawing.Size(430, 760));
        private readonly Side _right = new("THÔNG SỐ CẤU KIỆN", new Guid("B9E5F3A2-5C7D-4E9F-8A1B-2C3D4E5F6071"), DockSides.Right,
                                           new System.Drawing.Size(320, 420), new System.Drawing.Size(360, 620));
        private readonly Dictionary<string, (Side Side, RegisteredTab Tab)> _tabs = new(StringComparer.OrdinalIgnoreCase);

        private Side SideOf(PaletteSide side) => side == PaletteSide.Right ? _right : _left;

        public void RegisterTab(string key, string title, Func<object> createControl, PaletteSide side = PaletteSide.Left)
        {
            if (_tabs.ContainsKey(key)) return;
            var target = SideOf(side);
            var tab = new RegisteredTab { Key = key, Title = title, Factory = createControl };
            target.Tabs.Add(tab);
            _tabs[key] = (target, tab);
            if (target.Set != null) Attach(target.Set, tab);
        }

        private static void Attach(PaletteSet paletteSet, RegisteredTab tab)
        {
            object control = tab.Factory();
            switch (control)
            {
                case UIElement element: paletteSet.AddVisual(tab.Title, element); break;
                case System.Windows.Forms.Control winFormsControl: paletteSet.Add(tab.Title, winFormsControl); break;
                default: throw new ArgumentException($"Tab '{tab.Key}': control phải là WPF UIElement hoặc WinForms Control.");
            }
            tab.PaletteIndex = paletteSet.Count - 1;
        }

        private PaletteSet Ensure(Side side)
        {
            if (side.Set != null) return side.Set;
            side.Set = new PaletteSet(side.Title, side.Guid)
            {
                Style = PaletteSetStyles.ShowPropertiesMenu | PaletteSetStyles.ShowAutoHideButton | PaletteSetStyles.ShowCloseButton,
                MinimumSize = side.MinimumSize,
                Size = side.Size,
                DockEnabled = DockSides.Left | DockSides.Right | DockSides.None
            };
            foreach (var tab in side.Tabs) Attach(side.Set, tab);
            return side.Set;
        }

        private void Show(Side side, RegisteredTab? tab, bool forceDock)
        {
            var paletteSet = Ensure(side);
            paletteSet.Visible = true;
            try
            {
                if (forceDock || paletteSet.Dock == DockSides.None || (side == _right && paletteSet.Dock != DockSides.Right))
                    paletteSet.Dock = side.Dock;
            }
            catch (System.Exception exception) { Diagnostics.ErrorLog.Write("PaletteService", exception); }
            if (tab != null && tab.PaletteIndex >= 0) paletteSet.Activate(tab.PaletteIndex);
        }

        public void ShowTab(string key)
        {
            if (_tabs.TryGetValue(key, out var entry)) Show(entry.Side, entry.Tab, forceDock: false);
            else Show(_left, null, forceDock: false);
        }

        public bool IsVisible(PaletteSide side) => SideOf(side).Set is { } paletteSet && paletteSet.Visible;

        public void ShowOnStartup(string defaultTabKey)
        {
            _tabs.TryGetValue(defaultTabKey, out var entry);
            Show(_left, entry.Side == _left ? entry.Tab : null, forceDock: true);

            // Giữ dock trái sau khi AutoCAD xong bố cục khởi động.
            void OnFirstIdle(object? sender, EventArgs arguments)
            {
                AcadApplication.Idle -= OnFirstIdle;
                if (_left.Set == null) return;
                try
                {
                    _left.Set.Visible = true;
                    if (_left.Set.Dock != DockSides.Left) _left.Set.Dock = DockSides.Left;
                    if (entry.Tab != null && entry.Side == _left && entry.Tab.PaletteIndex >= 0) _left.Set.Activate(entry.Tab.PaletteIndex);
                }
                catch (System.Exception exception) { Diagnostics.ErrorLog.Write("PaletteService", exception); }
            }
            AcadApplication.Idle -= OnFirstIdle;
            AcadApplication.Idle += OnFirstIdle;
        }
    }

    // ===================================================================
    // Ribbon: dựng từ RibbonTabDefinition. Nếu ribbon chưa sẵn sàng thì xếp hàng chờ.
    // ===================================================================
    internal sealed class RibbonService : IRibbonService
    {
        private readonly List<RibbonTabDefinition> _pending = new();
        private readonly CommandHandler _commandHandler = new();
        private string? _pendingActivation;
        private bool _waiting;

        private sealed class CommandHandler : ICommand
        {
            public bool CanExecute(object? parameter) => true;
            public event EventHandler? CanExecuteChanged { add { } remove { } }

            public void Execute(object? parameter)
            {
                if (parameter is not RibbonButton button || button.CommandParameter is not string command || command.Length == 0) return;
                var document = AcadApplication.DocumentManager.MdiActiveDocument;
                document?.SendStringToExecute("\x03\x03" + command + " ", true, false, false);
            }
        }

        public void AddOrReplaceTab(RibbonTabDefinition tab)
        {
            var ribbon = ComponentManager.Ribbon;
            if (ribbon == null)
            {
                _pending.RemoveAll(item => item.Id == tab.Id);
                _pending.Add(tab);
                WaitForRibbon();
                return;
            }
            Build(ribbon, tab);
        }

        public void RemoveTab(string id)
        {
            _pending.RemoveAll(item => item.Id == id);
            var ribbon = ComponentManager.Ribbon;
            if (ribbon == null) return;
            foreach (var existing in ribbon.Tabs.Where(item => item.Id == id).ToList()) ribbon.Tabs.Remove(existing);
        }

        public void ActivateTab(string id)
        {
            var ribbon = ComponentManager.Ribbon;
            var tab = ribbon?.Tabs.FirstOrDefault(item => item.Id == id);
            if (tab == null) { _pendingActivation = id; return; }
            try { tab.IsActive = true; } catch (System.Exception exception) { Diagnostics.ErrorLog.Write("RibbonService", exception); }
        }

        private void WaitForRibbon()
        {
            if (_waiting) return;
            _waiting = true;
            ComponentManager.ItemInitialized += OnItemInitialized;
        }

        private void OnItemInitialized(object? sender, RibbonItemEventArgs arguments)
        {
            var ribbon = ComponentManager.Ribbon;
            if (ribbon == null) return;
            ComponentManager.ItemInitialized -= OnItemInitialized;
            _waiting = false;
            foreach (var tab in _pending.ToList()) Build(ribbon, tab);
            _pending.Clear();
            if (_pendingActivation != null) { ActivateTab(_pendingActivation); _pendingActivation = null; }
        }

        private void Build(RibbonControl ribbon, RibbonTabDefinition definition)
        {
            foreach (var existing in ribbon.Tabs.Where(item => item.Id == definition.Id).ToList()) ribbon.Tabs.Remove(existing);
            var tab = new RibbonTab { Title = definition.Title, Id = definition.Id };
            foreach (var panel in definition.Panels) tab.Panels.Add(BuildPanel(panel));
            ribbon.Tabs.Add(tab);
        }

        private RibbonPanel BuildPanel(RibbonPanelDefinition definition)
        {
            var source = new RibbonPanelSource { Title = definition.Title, Id = definition.Id };
            if (definition.LargeButton != null) source.Items.Add(BuildButton(definition.LargeButton, large: true));
            foreach (var stack in definition.Stacks)
            {
                if (stack.Count == 0) continue;
                var rowPanel = new RibbonRowPanel { ResizeStyle = RibbonItemResizeStyles.NoResize };
                for (int index = 0; index < stack.Count; index++)
                {
                    if (index > 0) rowPanel.Items.Add(new RibbonRowBreak());
                    rowPanel.Items.Add(BuildButton(stack[index], stack[index].Large));
                }
                source.Items.Add(rowPanel);
            }
            return new RibbonPanel { Source = source, ResizeStyle = (RibbonResizeStyles)0 };
        }

        private RibbonButton BuildButton(RibbonButtonDefinition definition, bool large)
        {
            var smallImage = definition.SmallImage as ImageSource ?? definition.LargeImage as ImageSource;
            var largeImage = definition.LargeImage as ImageSource ?? smallImage;
            return new RibbonButton
            {
                Text = definition.Text,
                ShowText = true,
                ShowImage = smallImage != null || largeImage != null,
                Size = large ? RibbonItemSize.Large : RibbonItemSize.Standard,
                Orientation = large ? Orientation.Vertical : Orientation.Horizontal,
                CommandParameter = definition.Command,
                CommandHandler = _commandHandler,
                Image = large ? largeImage : smallImage,
                LargeImage = largeImage,
                ResizeStyle = RibbonItemResizeStyles.NoResize,
                ToolTip = new RibbonToolTip { Title = $"{definition.Text.Replace("\n", " ")} ({definition.Command})", Content = definition.Tooltip }
            };
        }
    }
}
