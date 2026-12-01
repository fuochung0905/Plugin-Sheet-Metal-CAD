using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.UI;
using Cad.Contracts.ScanToCad;
using MeshToSolid.Core;
using MeshToSolid.UI;

namespace MeshToSolid
{
    public static class ScanToCadModule
    {
        public static void RegisterUi()
        {
            PaletteSetManager.RegisterTab("ScanToCad", "Scan-to-CAD (Mesh)", () => new MeshToSolidControl());
        }
    }

    public class Commands
    {
        [CommandMethod("MESHTOSOLID")]
        public void ShowMeshToSolidApp()
        {
            ScanToCadModule.RegisterUi();
            PaletteSetManager.ShowTab("ScanToCad");
        }

        [CommandMethod("SCAN2CAD")]
        public void ShowScan2CadApp() => ShowMeshToSolidApp();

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

                var mesh = MeshAdapter.FromSubDMesh(ent);
                var prims = PrimitiveDetector.DetectPrimitives(mesh, new DetectionSettings());
                SolidReconstructor.GeneratePrimitiveWireframes(doc.Database, tr, prims);
                tr.Commit();

                ed.WriteMessage($"\n[MESH_FITPRIMITIVES] Tìm thấy {prims.Planes.Count} mặt phẳng, {prims.Cylinders.Count} mặt trụ / lỗ trục.");
            }
            DrawingEventHub.NotifyManualChange("MESH_FITPRIMITIVES");
        }
    }
}
