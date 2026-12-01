using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AutoCAD.Shared.Events;
using AutoCAD.Shared.UI;
using Cad.Contracts.PressureVessel;
using PressureVessel.Core;
using PressureVessel.UI;

namespace PressureVessel
{
    public static class PressureVesselModule
    {
        public static void RegisterUi()
        {
            PaletteSetManager.RegisterTab("PressureVessel", "Pressure Vessel", () => new VesselDesignerControl());
        }
    }

    public class Commands
    {
        [CommandMethod("VESSEL_APP")]
        public void ShowVesselApp()
        {
            PressureVesselModule.RegisterUi();
            PaletteSetManager.ShowTab("PressureVessel");
        }

        [CommandMethod("VESSEL_PANEL")]
        public void ShowVesselPanel() => ShowVesselApp();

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
                Solid3dGenerator.Generate3DModel(doc.Database, tr, p, calc, ptPrompt.Value);
                tr.Commit();

                ed.WriteMessage($"\n[VESSEL_GEN3D] Đã dựng bồn 3D Solid thành công: V={calc.ActualVolumeM3:F1} m3, Khối lượng khô={calc.EmptyWeightKg:N0} kg.");
            }
            DrawingEventHub.NotifyManualChange("VESSEL_GEN3D");
        }
    }
}
