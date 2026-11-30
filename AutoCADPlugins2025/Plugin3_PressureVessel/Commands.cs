using System;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using PressureVessel.Core;
using PressureVessel.UI;

[assembly: ExtensionApplication(typeof(PressureVessel.Commands))]

namespace PressureVessel
{
    public class Commands : IExtensionApplication
    {
        public void Initialize()
        {
            var ed = Application.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage("\n=======================================================");
            ed?.WriteMessage("\n[PRESSURE VESSEL & SILO 2025] Plugin đã tải thành công!");
            ed?.WriteMessage("\nLệnh khởi chạy giao diện: VESSEL_APP hoặc VESSEL_PANEL");
            ed?.WriteMessage("\nCác lệnh nhanh: VESSEL_GEN3D | VESSEL_DRAW2D | VESSEL_BOM");
            ed?.WriteMessage("\n=======================================================\n");
        }

        public void Terminate()
        {
        }

        [CommandMethod("VESSEL_APP")]
        public void ShowVesselApp()
        {
            var win = new VesselDesignerWindow();
            Application.ShowModalWindow(win);
        }

        [CommandMethod("VESSEL_PANEL")]
        public void ShowVesselPanel()
        {
            ShowVesselApp();
        }

        [CommandMethod("VESSEL_GEN3D")]
        public void Gen3DCommand()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var ptPrompt = ed.GetPoint("\nChọn điểm đặt bồn áp lực 3D: ");
            if (ptPrompt.Status != PromptStatus.OK) return;

            var p = new VesselInputParams();
            var calc = VesselStandards.CalculateVessel(p);

            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                var model = Solid3dGenerator.Generate3DModel(doc.Database, tr, p, calc, ptPrompt.Value);
                tr.Commit();

                ed.WriteMessage($"\n[VESSEL_GEN3D] Đã dựng bồn 3D Solid thành công: V={calc.ActualVolumeM3:F1} m3, Khối lượng khô={calc.EmptyWeightKg:N0} kg.");
            }
        }
    }
}
