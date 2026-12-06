using System;
using System.Collections.Generic;
using System.Windows;

namespace Cad.Host.MyCAD
{
    internal sealed class MyCadPaletteService : IPaletteService
    {
        private readonly Dictionary<string, (string Title, Func<object> Factory, PaletteSide Side)> _tabs = new();

        public void RegisterTab(string key, string title, Func<object> createControl, PaletteSide side = PaletteSide.Left)
        {
            _tabs[key] = (title, createControl, side);
        }

        public void ShowTab(string key) { }
        public bool IsVisible(PaletteSide side) => false;
        public void ShowOnStartup(string defaultTabKey) { }
    }

    internal sealed class MyCadRibbonService : IRibbonService
    {
        private readonly Dictionary<string, RibbonTabDefinition> _tabs = new();

        public void AddOrReplaceTab(RibbonTabDefinition tab) => _tabs[tab.Id] = tab;
        public void RemoveTab(string id) => _tabs.Remove(id);
        public void ActivateTab(string id) { }
    }

    internal sealed class MyCadUiService : IUiService
    {
        public IPaletteService Palettes { get; } = new MyCadPaletteService();
        public IRibbonService Ribbon { get; } = new MyCadRibbonService();

        public bool? ShowModal(object window) => window is Window w ? w.ShowDialog() : null;
        public void ShowModeless(object window) { if (window is Window w) w.Show(); }
        public void Alert(string message) => MessageBox.Show(message, "MyCAD - MasterCAD");
        public void FocusDrawing() { }
    }
}
