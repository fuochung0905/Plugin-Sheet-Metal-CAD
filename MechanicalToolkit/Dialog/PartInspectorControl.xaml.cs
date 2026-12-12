using AutoCAD.Shared.Localization;
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.Persistence;
using AutoCAD.Shared.UI;
using Cad.Contracts.Common;
using MechanicalToolkit.Core;

namespace MechanicalToolkit.UI
{
    public partial class PartInspectorControl : UserControl
    {
        private ObjectId _currentEntityId = ObjectId.Null;
        private MechanicalPartMeta? _currentMeta;

        public PartInspectorControl()
        {
            InitializeComponent();
            DrawingEventHub.ImpliedEntitySelected += OnImpliedEntitySelected;
        }

        private void OnImpliedEntitySelected(object? sender, ObjectId entityId)
        {
            if (!PaletteSetManager.IsRightPaletteVisible) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!entityId.IsNull && !entityId.IsErased && entityId != _currentEntityId)
                {
                    LoadEntity(entityId);
                }
            }));
        }

        public void LoadEntity(ObjectId entityId)
        {
            if (entityId.IsNull || entityId.IsErased)
            {
                TxtStatus.Text = EnglishPresentation.Display("Đối tượng không hợp lệ hoặc đã bị xóa.");
                return;
            }

            var meta = CadInteractionHelper.ReadInTransaction((db, tr) =>
            {
                if (MechanicalMetadataService.TryReadPartMeta(tr, entityId, out var m) && m != null)
                {
                    return m;
                }

                var ent = tr.GetObject(entityId, OpenMode.ForRead) as Entity;
                Point3d origin = Point3d.Origin;
                double estLen = 0;
                if (ent != null)
                {
                    try
                    {
                        var ext = ent.GeometricExtents;
                        origin = ext.MinPoint;
                        estLen = Math.Max(ext.MaxPoint.X - ext.MinPoint.X,
                            Math.Max(ext.MaxPoint.Y - ext.MinPoint.Y, ext.MaxPoint.Z - ext.MinPoint.Z));
                    }
                    catch (System.Exception swallowedException) { AutoCAD.Shared.Utils.ErrorLog.Write("PartInspectorControl.xaml", swallowedException); }
                }

                return new MechanicalPartMeta
                {
                    Category = ent?.GetType().Name ?? "CustomPart",
                    Spec = ent?.Layer ?? "Custom",
                    Material = "Thép SS400",
                    LengthMm = Math.Round(estLen, 1),
                    AxisOriginX = origin.X,
                    AxisOriginY = origin.Y,
                    AxisOriginZ = origin.Z
                };
            });

            if (meta == null) return;

            _currentEntityId = entityId;
            _currentMeta = meta;

            string partIdShort = meta.PartId.Length > 8 ? meta.PartId[..8] : meta.PartId;
            string parentInfo = string.IsNullOrWhiteSpace(meta.ParentId)
                ? "Độc lập"
                : (meta.ParentId.Length > 8 ? meta.ParentId[..8] : meta.ParentId);

            TxtSubInfo.Text = EnglishPresentation.Display($"PartId: {partIdShort} | Parent: {parentInfo} | Gốc: ({meta.AxisOriginX:F0}, {meta.AxisOriginY:F0}, {meta.AxisOriginZ:F0})");
            TxtCategory.Text = meta.Category;
            TxtSpec.Text = meta.Spec;
            TxtMaterial.Text = meta.Material;
            TxtLength.Text = meta.LengthMm.ToString("0.##", CultureInfo.InvariantCulture);
            TxtDiameter.Text = meta.DiameterMm.ToString("0.##", CultureInfo.InvariantCulture);
            TxtSection.Text = meta.SectionSizeMm.ToString("0.##", CultureInfo.InvariantCulture);
            TxtStatus.Text = EnglishPresentation.Display($"Đã nạp thông số: {meta.Category} ({meta.Spec}).");
        }

        private void BtnPickEntity_Click(object sender, RoutedEventArgs e)
        {
            var doc = CadInteractionHelper.ActiveDocument;
            if (doc == null) return;

            CadInteractionHelper.FocusEditor();
            var res = doc.Editor.GetEntity(new PromptEntityOptions("\nChọn cấu kiện cần xem & sửa thông số: "));
            if (res.Status != PromptStatus.OK) return;

            LoadEntity(res.ObjectId);
            CadInteractionHelper.SelectEntity(res.ObjectId);
        }

        private void BtnApply_Click(object sender, RoutedEventArgs e)
        {
            if (_currentEntityId.IsNull || _currentEntityId.IsErased || _currentMeta == null)
            {
                TxtStatus.Text = EnglishPresentation.Display("Vui lòng chọn một cấu kiện trước khi cập nhật.");
                return;
            }

            _currentMeta.Category = TxtCategory.Text.Trim();
            _currentMeta.Spec = TxtSpec.Text.Trim();
            _currentMeta.Material = TxtMaterial.Text.Trim();

            if (double.TryParse(TxtLength.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double len))
                _currentMeta.LengthMm = len;
            if (double.TryParse(TxtDiameter.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double dia))
                _currentMeta.DiameterMm = dia;
            if (double.TryParse(TxtSection.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double sec))
                _currentMeta.SectionSizeMm = sec;

            bool regen = ChkRegen3D.IsChecked == true;

            try
            {
                var updatedId = CadInteractionHelper.RunInTransaction((db, tr) =>
                {
                    if (regen)
                    {
                        return PartInspectorEngine.UpdateAndRegeneratePart(db, tr, _currentEntityId, _currentMeta);
                    }

                    MechanicalMetadataService.WritePartMeta(db, tr, _currentEntityId, _currentMeta);
                    return _currentEntityId;
                }, "EDIT_PART_PARAMS");

                if (!updatedId.IsNull)
                {
                    _currentEntityId = updatedId;
                    CadInteractionHelper.SelectEntity(updatedId);
                }

                TxtStatus.Text = EnglishPresentation.Display($"Đã cập nhật: {_currentMeta.Category} | {_currentMeta.Spec} | L={_currentMeta.LengthMm:F1}mm.");
            }
            catch (Exception ex)
            {
                TxtStatus.Text = EnglishPresentation.Display($"Lỗi cập nhật: {ex.Message}");
            }
        }
    }
}
