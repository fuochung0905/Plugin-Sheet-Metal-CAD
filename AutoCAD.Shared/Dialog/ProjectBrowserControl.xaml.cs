using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Localization;
using AutoCAD.Shared.Persistence;

namespace AutoCAD.Shared.UI
{
    public sealed class ProjectBrowserRow
    {
        public ObjectId ObjectId { get; init; }
        public string Handle { get; init; } = string.Empty;
        public string ModuleName { get; init; } = string.Empty;
        public string EntityType { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public string Layer { get; init; } = string.Empty;
        public string ParametersJson { get; init; } = string.Empty;
    }

    public partial class ProjectBrowserControl : UserControl
    {
        private List<ProjectBrowserRow> _allRows = new();

        public ProjectBrowserControl()
        {
            InitializeComponent();
            LocalizationService.Attach(this);
            DrawingEventHub.ModelChanged += OnModelChanged;
            DrawingEventHub.ActiveDocumentChanged += OnActiveDocumentChanged;
            Loaded += (_, _) => RefreshTree();
        }

        private void OnModelChanged(object? sender, FlushSummary e)
        {
            Dispatcher.BeginInvoke(new Action(RefreshTree));
        }

        private void OnActiveDocumentChanged(object? sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(RefreshTree));
        }

        public void RefreshTree()
        {
            var doc = CadInteractionHelper.ActiveDocument;
            if (doc == null)
            {
                _allRows = new List<ProjectBrowserRow>();
                LstEntities.ItemsSource = null;
                TxtSummary.Text = EnglishPresentation.Display("Chưa có bản vẽ đang mở.");
                return;
            }

            try
            {
                var records = CadInteractionHelper.ReadInTransaction((db, tr) =>
                    XRecordMetadataHelper.ScanModelSpaceMetadata(db, tr));

                _allRows = (records ?? new List<TrackedEntityRecord>())
                    .Select(r => new ProjectBrowserRow
                    {
                        ObjectId = r.ObjectId,
                        Handle = r.Handle,
                        ModuleName = r.Metadata.Module.ToString(),
                        EntityType = r.Metadata.EntityType,
                        DisplayName = r.Metadata.DisplayName,
                        Layer = r.Metadata.Layer,
                        ParametersJson = r.Metadata.ParametersJson
                    })
                    .ToList();

                ApplyFilter();
                TxtSummary.Text = EnglishPresentation.Display($"Tìm thấy {_allRows.Count} đối tượng có Xrecord trong DWG hiện tại.");
            }
            catch (Exception ex)
            {
                TxtSummary.Text = EnglishPresentation.Display($"Không thể quét bản vẽ: {ex.Message}");
            }
        }

        private void ApplyFilter()
        {
            if (LstEntities == null || CmbFilter == null) return;

            string? filter = (CmbFilter.SelectedItem as ComboBoxItem)?.Content?.ToString();
            if (string.IsNullOrEmpty(filter) || filter.StartsWith("Tất cả"))
            {
                LstEntities.ItemsSource = _allRows;
            }
            else
            {
                LstEntities.ItemsSource = _allRows
                    .Where(r => string.Equals(r.ModuleName, filter, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
        }

        private void BtnRefresh_Click(object sender, RoutedEventArgs e) => RefreshTree();

        private void CmbFilter_SelectionChanged(object sender, SelectionChangedEventArgs e) => ApplyFilter();

        private void LstEntities_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LstEntities.SelectedItem is ProjectBrowserRow row)
            {
                TxtMetadataJson.Text = row.ParametersJson;
            }
        }

        private void LstEntities_MouseDoubleClick(object sender, MouseButtonEventArgs e) => SelectCurrentRow();

        private void BtnSelectOnDrawing_Click(object sender, RoutedEventArgs e) => SelectCurrentRow();

        private void SelectCurrentRow()
        {
            if (LstEntities.SelectedItem is ProjectBrowserRow row)
            {
                CadInteractionHelper.SelectEntity(row.ObjectId);
            }
        }
    }
}
