using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Autodesk.AutoCAD.DatabaseServices;
using AutoCAD.Shared.Localization;
using AutoCAD.Shared.UI;
using Cad.Contracts.ScanToCad;
using MeshToSolid.Core;
using Microsoft.Win32;

namespace MeshToSolid.UI
{
    public partial class MeshToSolidControl : UserControl
    {
        private TriangleMeshData? _currentMesh;
        private PrimitiveExtractionData? _detectedPrimitives;

        public MeshToSolidControl()
        {
            InitializeComponent();
            LocalizationService.Attach(this);
        }

        private void BtnSelectMesh_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!CadInteractionHelper.PromptEntity("\nChọn đối tượng Mesh / SubDMesh trên bản vẽ: ", out var entId))
                    return;

                bool isValid = false;
                CadInteractionHelper.RunInTransaction((db, tr) =>
                {
                    if (tr.GetObject(entId, OpenMode.ForRead) is SubDMesh subDMesh)
                    {
                        _currentMesh = MeshAdapter.FromSubDMesh(subDMesh);
                        isValid = true;
                    }
                });

                if (!isValid || _currentMesh == null)
                {
                    MessageBox.Show(EnglishPresentation.Display("Đối tượng được chọn không phải là SubDMesh!"), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                TxtLog.Text = EnglishPresentation.Display($"=== ĐÃ NẠP MESH TỪ AUTOCAD ===\n" +
                              $"- Số lượng tam giác: {_currentMesh.Faces.Count}\n" +
                              $"- Bounding Box: {_currentMesh.BoundingBox.Width:F1} x {_currentMesh.BoundingBox.Height:F1} x {_currentMesh.BoundingBox.Depth:F1} mm\n");
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi: {ex.Message}");
            }
        }

        private void BtnImportStl_Click(object sender, RoutedEventArgs e)
        {
            var ofd = new OpenFileDialog
            {
                Filter = "Stereolithography (*.stl)|*.stl|All Files (*.*)|*.*",
                Title = EnglishPresentation.Display("Chọn file 3D Scan (STL)")
            };

            if (ofd.ShowDialog() == true)
            {
                try
                {
                    _currentMesh = MeshAdapter.FromStlFile(ofd.FileName);
                    TxtLog.Text = EnglishPresentation.Display($"=== ĐÃ IMPORT FILE STL THÀNH CÔNG ===\n" +
                                  $"- Đường dẫn: {ofd.FileName}\n" +
                                  $"- Tổng số mặt tam giác: {_currentMesh.Faces.Count:N0}\n" +
                                  $"- Kích thước: {_currentMesh.BoundingBox.Width:F2} x {_currentMesh.BoundingBox.Height:F2} x {_currentMesh.BoundingBox.Depth:F2} mm\n");
                }
                catch (Exception ex)
                {
                    TxtLog.Text = EnglishPresentation.Display($"Lỗi khi đọc file STL: {ex.Message}");
                }
            }
        }

        private void BtnDetectPrimitives_Click(object sender, RoutedEventArgs e)
        {
            if (_currentMesh == null || _currentMesh.Faces.Count == 0)
            {
                MessageBox.Show(EnglishPresentation.Display("Vui lòng nạp Mesh hoặc file STL trước!"), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var settings = new DetectionSettings
                {
                    AngleToleranceDeg = double.Parse(TxtAngleTol.Text, CultureInfo.InvariantCulture),
                    DistanceTolerance = double.Parse(TxtDistTol.Text, CultureInfo.InvariantCulture),
                    MinFacesPerPrimitive = int.Parse(TxtMinFaces.Text, CultureInfo.InvariantCulture)
                };

                _detectedPrimitives = PrimitiveDetector.DetectPrimitives(_currentMesh, settings);

                TxtLog.Text += $"\n=== KẾT QUẢ NHẬN DIỆN HÌNH HỌC ===\n" +
                              $"- Mặt Phẳng (Planes): {_detectedPrimitives.Planes.Count}\n" +
                              $"- Mặt Trụ / Lỗ Khoan (Cylinders): {_detectedPrimitives.Cylinders.Count}\n";

                int cIdx = 1;
                foreach (var cyl in _detectedPrimitives.Cylinders)
                {
                    string type = cyl.IsHole ? "Lỗ rỗng (Hole)" : "Trục lồi (Boss)";
                    TxtLog.Text += $"  {cIdx++}. {type}: D={cyl.Radius * 2.0:F2} mm, L={cyl.Height:F2} mm\n";
                }
                TxtLog.Text += $"- Tam giác tự do: {_detectedPrimitives.UnclassifiedFaceCount}\n";
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi phân tích: {ex.Message}");
            }
        }

        private void BtnBuildSolid_Click(object sender, RoutedEventArgs e)
        {
            if (_currentMesh == null || _detectedPrimitives == null)
            {
                MessageBox.Show(EnglishPresentation.Display("Vui lòng nhận diện hình học trước khi dựng Solid!"), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var res = CadInteractionHelper.RunInTransaction((db, tr) =>
                {
                    var r = SolidReconstructor.ReconstructSolid(db, tr, _currentMesh, _detectedPrimitives);
                    SolidReconstructor.GeneratePrimitiveWireframes(db, tr, _detectedPrimitives);
                    return r;
                }, "MESHTOSOLID");

                if (res == null) return;

                TxtLog.Text += $"\n=== ĐÃ KHÂU THÀNH KHỐI SOLID3D ===\n" +
                              $"- Boolean Subtract: {res.BooleanSubtractions} | Unite: {res.BooleanUnions}\n" +
                              $"- Thể tích Solid: {res.FinalVolume:N1} mm³\n" +
                              $"- Trọng tâm: [{res.Centroid.X:F1}, {res.Centroid.Y:F1}, {res.Centroid.Z:F1}]\n";
            }
            catch (Exception ex)
            {
                TxtLog.Text = EnglishPresentation.Display($"Lỗi dựng Solid: {ex.Message}");
            }
        }
    }
}
