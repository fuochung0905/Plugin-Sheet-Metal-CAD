using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using MeshToSolid.Core;
using MeshToSolid.UI;

[assembly: ExtensionApplication(typeof(MeshToSolid.Commands))]

namespace MeshToSolid
{
    public class Commands : IExtensionApplication
    {
        public void Initialize()
        {
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage("\n=======================================================");
            ed?.WriteMessage("\n[MESH-TO-SOLID 2025] Plugin Scan-to-CAD đã tải thành công!");
            ed?.WriteMessage("\nLệnh khởi chạy giao diện: MESHTOSOLID hoặc SCAN2CAD");
            ed?.WriteMessage("\nCác lệnh nhanh: MESH_IMPORT_STL | MESH_FITPRIMITIVES");
            ed?.WriteMessage("\n=======================================================\n");
        }

        public void Terminate()
        {
        }

        [CommandMethod("MESHTOSOLID")]
        public void ShowMeshToSolidApp()
        {
            var win = new MeshToSolidWindow();
            Application.ShowModalWindow(win);
        }

        [CommandMethod("SCAN2CAD")]
        public void ShowScan2CadApp()
        {
            ShowMeshToSolidApp();
        }

        [CommandMethod("MESH_FITPRIMITIVES")]
        public void FitPrimitivesCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var prompt = ed.GetEntity("\nChọn đối tượng SubDMesh để nhận diện mặt trụ và mặt phẳng: ");
            if (prompt.Status != PromptStatus.OK) return;

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(prompt.ObjectId, OpenMode.ForRead) as SubDMesh;
                if (ent == null)
                {
                    ed.WriteMessage("\nĐối tượng được chọn không phải là SubDMesh!");
                    return;
                }

                var mesh = TriangleMesh.FromSubDMesh(ent);
                var settings = new DetectionSettings();
                var prims = PrimitiveDetector.DetectPrimitives(mesh, settings);

                SolidReconstructor.GeneratePrimitiveWireframes(doc.Database, tr, prims);
                tr.Commit();

                ed.WriteMessage($"\n[MESH_FITPRIMITIVES] Tìm thấy {prims.Planes.Count} mặt phẳng, {prims.Cylinders.Count} mặt trụ / lỗ trục.");
            }
        }
    }
}
