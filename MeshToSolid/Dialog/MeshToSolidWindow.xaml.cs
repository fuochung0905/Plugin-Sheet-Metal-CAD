using AutoCAD.Shared.Localization;
using System;
using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Cad.Contracts.ScanToCad;
using MeshToSolid.Core;

namespace MeshToSolid.UI
{
    public partial class MeshToSolidWindow : Window
    {
        private TriangleMeshData? _currentMesh;
        private PrimitiveExtractionData? _detectedPrimitives;

        public MeshToSolidWindow()
        {
            InitializeComponent();
        }

        private void BtnSelectMesh_Click(object sender, RoutedEventArgs e)
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            this.Hide();
            try
            {
                var prompt = ed.GetEntity("\nChọn đối tượng Mesh / SubDMesh trên bản vẽ: ");
                if (prompt.Status != PromptStatus.OK)
                {
                    this.Show();
                    return;
                }

                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var ent = tr.GetObject(prompt.ObjectId, OpenMode.ForRead) as Entity;
                    if (ent is SubDMesh subDMesh)
                    {
                        _currentMesh = MeshAdapter.FromSubDMesh(subDMesh);
                    }
                    else
                    {
                        this.Show();
                        MessageBox.Show(EnglishPresentation.Display("Đối tượng được chọn không phải là SubDMesh!"), EnglishPresentation.Display("Thông báo"), MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    tr.Commit();
                }

                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"=== ĐÃ NẠP MESH TỪ AUTOCAD ===\n" +
                              $"- Số lượng tam giác (Triangles): {_currentMesh.Faces.Count}\n" +
                              $"- Kích thước Bounding Box:\n" +
                              $"  X: {_currentMesh.BoundingBox.MinPoint.X:F1} -> {_currentMesh.BoundingBox.MaxPoint.X:F1}\n" +
                              $"  Y: {_currentMesh.BoundingBox.MinPoint.Y:F1} -> {_currentMesh.BoundingBox.MaxPoint.Y:F1}\n" +
                              $"  Z: {_currentMesh.BoundingBox.MinPoint.Z:F1} -> {_currentMesh.BoundingBox.MaxPoint.Z:F1}\n" +
                              $"\nBấm [3. Nhận diện Mặt] để tách các mặt phẳng & lỗ khoan trụ.");
            }
            catch (Exception ex)
            {
                this.Show();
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
                                  $"- Chiều dài: {_currentMesh.BoundingBox.MaxPoint.X - _currentMesh.BoundingBox.MinPoint.X:F2} mm\n" +
                                  $"- Chiều rộng: {_currentMesh.BoundingBox.MaxPoint.Y - _currentMesh.BoundingBox.MinPoint.Y:F2} mm\n" +
                                  $"- Chiều cao: {_currentMesh.BoundingBox.MaxPoint.Z - _currentMesh.BoundingBox.MinPoint.Z:F2} mm\n" +
                                  $"\nBấm [3. Nhận diện Mặt] để fit các mặt chuẩn cơ khí.");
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

                TxtLog.Text += $"\n\n=== KẾT QUẢ NHẬN DIỆN HÌNH HỌC (PRIMITIVES) ===\n" +
                              $"- Số Mặt Phẳng (Planes) phát hiện: {_detectedPrimitives.Planes.Count}\n" +
                              $"- Số Mặt Trụ / Lỗ Khoan (Cylinders) phát hiện: {_detectedPrimitives.Cylinders.Count}\n";

                int cIdx = 1;
                foreach (var cyl in _detectedPrimitives.Cylinders)
                {
                    string type = cyl.IsHole ? "Lỗ rỗng (Hole)" : "Trục lồi (Boss/Shaft)";
                    TxtLog.Text += $"  {cIdx++}. {type}: Đường kính D = {cyl.Radius * 2.0:F2} mm, Chiều sâu L = {cyl.Height:F2} mm, Hướng trục: [{cyl.Axis.X:F0},{cyl.Axis.Y:F0},{cyl.Axis.Z:F0}]\n";
                }

                TxtLog.Text += $"- Số tam giác tự do (Freeform): {_detectedPrimitives.UnclassifiedFaceCount}\n" +
                              $"\nBấm [4. Tạo AcDb3dSolid] để khâu thành khối 3D Solid cơ khí!";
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

            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            this.Hide();
            try
            {
                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var res = SolidReconstructor.ReconstructSolid(doc.Database, tr, _currentMesh, _detectedPrimitives);
                    SolidReconstructor.GeneratePrimitiveWireframes(doc.Database, tr, _detectedPrimitives);

                    tr.Commit();

                    this.Show();
                    TxtLog.Text += $"\n=== ĐÃ KHÂU THÀNH KHỐI ACDB3DSOLID THÀNH CÔNG! ===\n" +
                                  $"- Loại đối tượng: Autodesk.AutoCAD.DatabaseServices.Solid3d (B-Rep STEP)\n" +
                                  $"- Đã khoét {res.BooleanSubtractions} lỗ trụ tự động (Boolean Subtract)\n" +
                                  $"- Đã hợp nhất {res.BooleanUnions} chi tiết lồi (Boolean Unite)\n" +
                                  $"- Thể tích khối Solid: {res.FinalVolume:N1} mm³\n" +
                                  $"- Tọa độ trọng tâm: [{res.Centroid.X:F1}, {res.Centroid.Y:F1}, {res.Centroid.Z:F1}]\n" +
                                  $"- Layer: SCAN_TO_SOLID_BREP\n" +
                                  $"=> Khối Solid giờ đây có thể đo kiểm, khoan lỗ, vát mép và gia công CNC bình thường!\n";
                }
            }
            catch (Exception ex)
            {
                this.Show();
                TxtLog.Text = EnglishPresentation.Display($"Lỗi dựng Solid: {ex.Message}");
            }
        }
    }
}
