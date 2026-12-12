using AutoCAD.Shared.Localization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using Cad.Contracts.Common;
using AcadApplication = Autodesk.AutoCAD.ApplicationServices.Application;

namespace AutoCAD.Shared.UI
{
    /// <summary>
    /// Palette trung tâm: cây Cụm → Chi tiết (dấu ⚠ khi cần cập nhật), bấm để chọn & zoom,
    /// nút hành động ghim đáy (Cập nhật, Thay quy cách, Sửa thông số, Cô lập cụm, BOM cụm) và danh sách cảnh báo.
    /// Dựng hoàn toàn bằng code (không XAML) theo giao diện tối của AutoCAD.
    /// </summary>
    public sealed class PartTreeControl : UserControl
    {
        private static readonly Brush BackgroundBrush = new SolidColorBrush(Color.FromRgb(37, 41, 48));
        private static readonly Brush PanelBrush = new SolidColorBrush(Color.FromRgb(45, 50, 58));
        private static readonly Brush TextBrush = new SolidColorBrush(Color.FromRgb(220, 224, 230));
        private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(150, 158, 170));
        private static readonly Brush DirtyBrush = new SolidColorBrush(Color.FromRgb(235, 110, 90));
        private static readonly Brush AccentBrush = new SolidColorBrush(Color.FromRgb(38, 120, 190));

        private readonly TreeView _tree = new();
        private readonly ListBox _warnings = new();
        private readonly TextBox _search = new();
        private readonly CheckBox _onlyDirty = new();
        private readonly TextBlock _summary = new();

        public PartTreeControl()
        {
            Background = BackgroundBrush;
            Content = BuildLayout();
            DrawingEventHub.ModelChanged += (_, _) => Dispatcher.BeginInvoke(new Action(Reload));
            DrawingEventHub.ActiveDocumentChanged += (_, _) => Dispatcher.BeginInvoke(new Action(Reload));
            WarningCenter.Changed += (_, _) => Dispatcher.BeginInvoke(new Action(ReloadWarnings));
            Loaded += (_, _) => { Reload(); ReloadWarnings(); };
        }

        // ------------------------------------------------------------------ BỐ CỤC
        private UIElement BuildLayout()
        {
            var root = new Grid { Margin = new Thickness(6) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });      // thanh công cụ
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) }); // cây
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });      // tiêu đề cảnh báo
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // cảnh báo
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });      // nút hành động (ghim đáy)

            var toolbar = new DockPanel { Margin = new Thickness(0, 0, 0, 6), LastChildFill = true };
            var refresh = MakeButton("Làm mới", (_, _) => Reload(), primary: false);
            DockPanel.SetDock(refresh, Dock.Right);
            toolbar.Children.Add(refresh);
            _onlyDirty.Content = new TextBlock { Text = EnglishPresentation.Display("Chỉ cần cập nhật"), Foreground = TextBrush };
            _onlyDirty.Margin = new Thickness(6, 0, 6, 0);
            _onlyDirty.VerticalAlignment = VerticalAlignment.Center;
            _onlyDirty.Checked += (_, _) => Reload();
            _onlyDirty.Unchecked += (_, _) => Reload();
            DockPanel.SetDock(_onlyDirty, Dock.Right);
            toolbar.Children.Add(_onlyDirty);
            _search.Background = PanelBrush;
            _search.Foreground = TextBrush;
            _search.BorderBrush = MutedBrush;
            _search.Padding = new Thickness(4, 2, 4, 2);
            _search.ToolTip = EnglishPresentation.Display("Lọc theo quy cách / loại / vật liệu");
            _search.TextChanged += (_, _) => Reload();
            toolbar.Children.Add(_search);
            Grid.SetRow(toolbar, 0);
            root.Children.Add(toolbar);

            _tree.Background = PanelBrush;
            _tree.Foreground = TextBrush;
            _tree.BorderBrush = PanelBrush;
            _tree.SelectedItemChanged += (_, _) => SelectInDrawing(zoom: false);
            _tree.MouseDoubleClick += (_, _) => SelectInDrawing(zoom: true);
            _tree.ContextMenu = BuildContextMenu();
            Grid.SetRow(_tree, 1);
            root.Children.Add(_tree);

            var warningHeader = new DockPanel { Margin = new Thickness(0, 6, 0, 2) };
            var clearWarnings = MakeButton("Xóa", (_, _) => WarningCenter.Clear(), primary: false);
            DockPanel.SetDock(clearWarnings, Dock.Right);
            warningHeader.Children.Add(clearWarnings);
            _summary.Foreground = MutedBrush;
            _summary.VerticalAlignment = VerticalAlignment.Center;
            warningHeader.Children.Add(_summary);
            Grid.SetRow(warningHeader, 2);
            root.Children.Add(warningHeader);

            _warnings.Background = PanelBrush;
            _warnings.Foreground = DirtyBrush;
            _warnings.BorderBrush = PanelBrush;
            _warnings.MouseDoubleClick += (_, _) =>
            {
                if (_warnings.SelectedItem is ListBoxItem { Tag: EngineeringWarning warning } && !warning.EntityId.IsNull)
                    SelectEntities(new[] { warning.EntityId }, zoom: true);
            };
            Grid.SetRow(_warnings, 3);
            root.Children.Add(_warnings);

            // Nút hành động chính ghim ở đáy; chữ đầy đủ, không cắt "..."
            var actions = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            actions.Children.Add(MakeButton("Cập nhật theo cha", (_, _) => RunOnSelection("PART_UPDATE"), primary: true));
            actions.Children.Add(MakeButton("Thay quy cách", (_, _) => RunOnSelection("PART_REPLACE"), primary: false));
            actions.Children.Add(MakeButton("Sửa thông số", (_, _) => RunOnSelection("EDIT_PART_PARAMS"), primary: false));
            actions.Children.Add(MakeButton("Cô lập cụm", (_, _) => RunOnAssembly("_.ISOLATEOBJECTS"), primary: false));
            actions.Children.Add(MakeButton("Hiện tất cả", (_, _) => SendCommand("_.UNISOLATEOBJECTS"), primary: false));
            actions.Children.Add(MakeButton("BOM cụm", (_, _) => RunOnAssembly("MACHINE_BOM"), primary: false));
            Grid.SetRow(actions, 4);
            root.Children.Add(actions);
            return root;
        }

        private ContextMenu BuildContextMenu()
        {
            var menu = new ContextMenu();
            void Add(string header, Action action)
            {
                var item = new MenuItem { Header = EnglishPresentation.Display(header) };
                item.Click += (_, _) => action();
                menu.Items.Add(item);
            }
            Add("Chọn & zoom", () => SelectInDrawing(zoom: true));
            Add("Chọn cả cụm", () => SelectAssembly(zoom: true));
            Add("Cập nhật theo cha (PART_UPDATE)", () => RunOnSelection("PART_UPDATE"));
            Add("Thay quy cách (PART_REPLACE)", () => RunOnSelection("PART_REPLACE"));
            Add("Sửa thông số (EDIT_PART_PARAMS)", () => RunOnSelection("EDIT_PART_PARAMS"));
            Add("Cô lập cụm", () => RunOnAssembly("_.ISOLATEOBJECTS"));
            Add("BOM riêng cụm", () => RunOnAssembly("MACHINE_BOM"));
            Add("Khối lượng cụm (MASS_CALC)", () => RunOnAssembly("MASS_CALC"));
            return menu;
        }

        private static Button MakeButton(string text, RoutedEventHandler onClick, bool primary)
        {
            var button = new Button
            {
                Content = new TextBlock { Text = EnglishPresentation.Display(text), TextTrimming = TextTrimming.None },
                Margin = new Thickness(0, 0, 4, 4),
                Padding = new Thickness(8, 3, 8, 3),
                Background = primary ? AccentBrush : PanelBrush,
                Foreground = TextBrush,
                BorderBrush = primary ? AccentBrush : MutedBrush
            };
            button.Click += onClick;
            return button;
        }

        // ------------------------------------------------------------------ DỮ LIỆU
        private void Reload()
        {
            _tree.Items.Clear();
            var document = AcadApplication.DocumentManager.MdiActiveDocument;
            if (document == null || document.IsDisposed) return;

            PartTree<ObjectId> tree;
            try
            {
                using var transaction = document.Database.TransactionManager.StartOpenCloseTransaction();
                tree = PartTreeService.ScanDrawing(document.Database, transaction);
                transaction.Commit();
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("PartTreeControl", swallowedException);
                return;
            }

            string filter = _search.Text.Trim();
            bool onlyDirty = _onlyDirty.IsChecked == true;
            bool Matches(MechanicalPartMeta meta) =>
                (!onlyDirty || meta.NeedsUpdate) &&
                (filter.Length == 0 || $"{meta.Category} {meta.Spec} {meta.Material}".Contains(filter, StringComparison.OrdinalIgnoreCase));

            int dirtyCount = tree.All.Count(node => node.Meta.NeedsUpdate);
            foreach (var rootGroup in tree.GetRoots().GroupBy(node => node.Meta.RootAssemblyId).OrderBy(group => group.Key))
            {
                var assemblyItem = new TreeViewItem
                {
                    Header = EnglishPresentation.Display(MakeHeader(string.IsNullOrEmpty(rootGroup.Key) ? "(chưa thuộc cụm)" : $"Cụm {rootGroup.Key}", isDirty: false, bold: true)),
                    Tag = rootGroup.Key,
                    IsExpanded = true,
                    Foreground = TextBrush
                };
                foreach (var node in rootGroup.Take(500))
                {
                    var item = BuildNode(tree, node, Matches, depth: 0);
                    if (item != null) assemblyItem.Items.Add(item);
                }
                if (assemblyItem.Items.Count > 0) _tree.Items.Add(assemblyItem);
            }
            _summary.Text = $"{tree.All.Count} chi tiết · {dirtyCount} cần cập nhật · {WarningCenter.All.Count} cảnh báo";
        }

        private TreeViewItem? BuildNode(PartTree<ObjectId> tree, PartTree<ObjectId>.Node node, Func<MechanicalPartMeta, bool> matches, int depth)
        {
            if (depth > 12) return null;
            var item = new TreeViewItem
            {
                Header = EnglishPresentation.Display(MakeHeader(Label(node.Meta), node.Meta.NeedsUpdate, bold: false)),
                Tag = node,
                IsExpanded = node.Meta.NeedsUpdate,
                Foreground = TextBrush,
                ToolTip = EnglishPresentation.Display(node.Meta.NeedsUpdate ? node.Meta.UpdateReason : $"{node.Meta.Material} · {node.Meta.Standard}")
            };
            foreach (var child in tree.GetDirectChildren(node.Meta.PartId))
            {
                var childItem = BuildNode(tree, child, matches, depth + 1);
                if (childItem != null) item.Items.Add(childItem);
            }
            return matches(node.Meta) || item.Items.Count > 0 ? item : null;
        }

        private static UIElement MakeHeader(string text, bool isDirty, bool bold) => new TextBlock
        {
            Text = EnglishPresentation.Display((isDirty ? "⚠ " : string.Empty) + text),
            Foreground = isDirty ? DirtyBrush : TextBrush,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        };

        private static string Label(MechanicalPartMeta meta)
        {
            string text = $"{BomCategory(meta.Category)} {meta.Spec}".Trim();
            if (meta.Qty > 1) text += $" ×{meta.Qty}";
            return string.IsNullOrEmpty(text) ? "(không tên)" : text;
        }

        private static string BomCategory(string category) => category switch
        {
            "FrameMember" => "Thanh", "FrameFoot" => "Chân", "Fastener" => "", "Hole" => "Lỗ", "Shaft" => "Trục",
            "Bearing" => "Ổ bi", "Plate" => "Tấm", "SheetPart" => "Tôn", _ => category
        };

        private void ReloadWarnings()
        {
            _warnings.Items.Clear();
            foreach (var warning in WarningCenter.All)
                _warnings.Items.Add(new ListBoxItem { Content = warning.Display, Tag = warning, Foreground = DirtyBrush, ToolTip = EnglishPresentation.Display(warning.Message) });
            var document = AcadApplication.DocumentManager.MdiActiveDocument;
            if (_summary.Text.Length == 0 || document == null) return;
            int separator = _summary.Text.LastIndexOf('·');
            _summary.Text = (separator > 0 ? _summary.Text.Substring(0, separator) : _summary.Text + " ") + $"· {WarningCenter.All.Count} cảnh báo";
        }

        // ------------------------------------------------------------------ TƯƠNG TÁC AUTOCAD
        private PartTree<ObjectId>.Node? SelectedNode() => (_tree.SelectedItem as TreeViewItem)?.Tag as PartTree<ObjectId>.Node;

        private void SelectInDrawing(bool zoom)
        {
            var node = SelectedNode();
            if (node != null) SelectEntities(new[] { node.Ref }, zoom);
            else if (zoom) SelectAssembly(zoom: true);
        }

        private void SelectAssembly(bool zoom)
        {
            var ids = AssemblyEntityIds();
            if (ids.Count > 0) SelectEntities(ids, zoom);
        }

        private List<ObjectId> AssemblyEntityIds()
        {
            var document = AcadApplication.DocumentManager.MdiActiveDocument;
            if (document == null) return new List<ObjectId>();
            string rootAssembly = SelectedNode()?.Meta.RootAssemblyId
                                  ?? ((_tree.SelectedItem as TreeViewItem)?.Tag as string) ?? string.Empty;
            using var transaction = document.Database.TransactionManager.StartOpenCloseTransaction();
            var tree = PartTreeService.ScanDrawing(document.Database, transaction);
            transaction.Commit();
            return tree.All.Where(node => node.Meta.RootAssemblyId == rootAssembly && !node.Ref.IsErased).Select(node => node.Ref).ToList();
        }

        private static void SelectEntities(IReadOnlyList<ObjectId> ids, bool zoom)
        {
            var document = AcadApplication.DocumentManager.MdiActiveDocument;
            if (document == null || ids.Count == 0) return;
            try
            {
                document.Editor.SetImpliedSelection(ids.Where(id => !id.IsErased).ToArray());
                if (zoom) document.SendStringToExecute("_.ZOOM _OBJECT ", true, false, false);
            }
            catch (System.Exception swallowedException)
            {
                AutoCAD.Shared.Utils.ErrorLog.Write("PartTreeControl", swallowedException);
            }
        }

        private void RunOnSelection(string command)
        {
            var node = SelectedNode();
            if (node != null) SelectEntities(new[] { node.Ref }, zoom: false);
            SendCommand(command);
        }

        private void RunOnAssembly(string command)
        {
            var ids = AssemblyEntityIds();
            if (ids.Count == 0) return;
            SelectEntities(ids, zoom: false);
            SendCommand(command);
        }

        private static void SendCommand(string command) =>
            AcadApplication.DocumentManager.MdiActiveDocument?.SendStringToExecute(command + " ", true, false, false);
    }
}
